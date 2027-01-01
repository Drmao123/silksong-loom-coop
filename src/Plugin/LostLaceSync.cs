using System;
using System.Linq;
using GlobalEnums;
using HutongGames.PlayMaker;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using Steamworks;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private bool LostLaceRound => Round && GeometryBoss == "lost_lace";
    private readonly WarpMotionWindow lostLaceMotionWindow = new();
    private uint lostLaceMotionSequence, lostLaceWarpEpoch;
    private bool lostLaceApplyingMotion;
    private float nextLostLaceHurtLog, lostLaceAuditAt;
    private void PatchLostLace()
    {
        foreach (string field in new[] { "savedPosition", "targetPosition", "movingProgress" })
            _ = Member(T("SilksongMultiplayer.EnemyAvatar"), field);
        Patch("SilksongMultiplayer.NetworkDataSender", "SendEnemyPositionToAll", nameof(SendLostLacePosition), null,
            new[] { typeof(string), typeof(Vector2), typeof(int), typeof(string) });
        Patch("SilksongMultiplayer.EnemyAvatar", "UpdatePosition", nameof(AllowLostLacePosition), null, new[] { typeof(Vector3) });
        foreach (string action in new[] { "SetPosition", "SetPosition2d", "SetPositionToObject2D" })
        {
            _ = Member(T("HutongGames.PlayMaker.Actions." + action), "gameObject");
            Patch("HutongGames.PlayMaker.Actions." + action, "OnEnter", nameof(BeforeLostLaceWarp), nameof(AfterLostLaceWarp));
        }
        Patch("HeroController", "TakeDamage", nameof(BeforeLostLaceHurt), nameof(AfterLostLaceHurt),
            new[] { typeof(GameObject), typeof(CollisionSide), typeof(int), typeof(HazardType), typeof(DamagePropertyFlags), typeof(bool) });
    }
    private static bool SendLostLacePosition(string __0, Vector2 __1, int __2, string __3)
    {
        var self = Self;
        if (!self.LostLaceRound || !self.Authority || self.mode != Phase.Fighting || __0 != "Lost Lace Boss") return true;
        self.PublishLostLaceMotion(false); return false;
    }
    private static bool AllowLostLacePosition(Component __instance) => !Self.LostLaceRound || Self.Authority
        || Self.mode != Phase.Fighting || __instance.gameObject.name != "Lost Lace Boss" || Self.lostLaceApplyingMotion;
    private static bool BeforeLostLaceWarp(FsmStateAction __instance, out bool __state)
    {
        var self = Self; var fsm = __instance.Fsm;
        __state = self.LostLaceRound && self.mode == Phase.Fighting && fsm != null
            && fsm.Name == "Control" && fsm.GameObjectName == "Lost Lace Boss" && self.IsArenaObject(fsm.GameObject)
            && LostLaceMotion.WarpAction(fsm.ActiveStateName);
        if (!__state || fsm == null) return true;
        // Exclude splash/light/hero placement actions in the same state.
        var owner = Value(__instance, "gameObject") as FsmOwnerDefault;
        __state = owner != null && fsm.GetOwnerDefaultTarget(owner) == fsm.GameObject;
        if (!__state || self.Authority) return true;
        // The client must not re-evaluate Tele X against its own hero, nor
        // move before/after a reordered host pose. Consume this one action;
        // the authoritative position stream is the only teleport writer.
        __state = false;
        __instance.Finish(); return false;
    }
    private static void AfterLostLaceWarp(FsmStateAction __instance, bool __state)
    {
        if (!__state) return;
        if (Self.lostLaceWarpEpoch == uint.MaxValue) { Self.Abort("瞬移同步序号用尽"); return; }
        Self.lostLaceWarpEpoch++;
        // Reliable immediate boundary; later unreliable full positions carry
        // the same epoch, so a lost/reordered boundary can still recover.
        Self.PublishLostLaceMotion(true);
    }
    private void PublishLostLaceMotion(bool reliable)
    {
        var health = BossComponents().FirstOrDefault(c => c.gameObject.name == "Lost Lace Boss");
        if (health == null) return;
        if (lostLaceMotionSequence == uint.MaxValue) { Abort("位置同步序号用尽"); return; }
        var obj = health.gameObject; var p = obj.transform.position;
        var colliders = obj.GetComponents<Collider2D>(); var renderers = obj.GetComponents<Renderer>();
        if (colliders.Length > 8 || renderers.Length > 8) throw new InvalidOperationException("Unsupported Lost Lace root layout");
        Send(new JObject { ["kind"] = "lost-lace-motion", ["seq"] = ++lostLaceMotionSequence, ["warp"] = lostLaceWarpEpoch,
            ["position"] = new JArray(p.x, p.y, p.z), ["facing"] = Math.Sign(obj.transform.localScale.x), ["layer"] = obj.layer,
            ["colliders"] = new JArray(colliders.Select(c => c.enabled)), ["triggers"] = new JArray(colliders.Select(c => c.isTrigger)),
            ["renderers"] = new JArray(renderers.Select(r => r.enabled)), ["damage"] = obj.GetComponent<DamageHero>()?.enabled ?? false },
            reliable ? EP2PSend.k_EP2PSendReliable : EP2PSend.k_EP2PSendUnreliable);
    }
    private void ReceiveLostLaceMotion(JObject packet, ulong sender)
    {
        if (!LostLaceRound || Authority || mode != Phase.Fighting || !ReadEffectVector(packet, "position", out var position)
            || packet["seq"]?.Type != JTokenType.Integer || packet["warp"]?.Type != JTokenType.Integer
            || packet["layer"]?.Type != JTokenType.Integer || packet["facing"]?.Type != JTokenType.Integer
            || packet["damage"]?.Type != JTokenType.Boolean) return;
        int layer = packet.Value<int>("layer"), facing = packet.Value<int>("facing");
        if (layer < 0 || layer > 31 || facing < -1 || facing > 1) return;
        var health = BossComponents().FirstOrDefault(c => c.gameObject.name == "Lost Lace Boss");
        var avatar = health == null ? null : health.GetComponent(T("SilksongMultiplayer.EnemyAvatar"));
        if (avatar == null || !IsArenaObject(avatar.gameObject)) return;
        var colliders = avatar.GetComponents<Collider2D>(); var renderers = avatar.GetComponents<Renderer>();
        bool Flags(string key, int count) => count <= 8 && packet[key] is JArray a && a.Count == count && a.All(t => t.Type == JTokenType.Boolean);
        if (!Flags("colliders", colliders.Length) || !Flags("triggers", colliders.Length) || !Flags("renderers", renderers.Length)) return;
        if (!lostLaceMotionWindow.Accept(packet.Value<uint>("seq"), packet.Value<uint>("warp"), sender, sessionHost, out bool snap)) return;
        // Apply discontinuous pose first, then its collision/visibility, all
        // on this Unity thread before the next physics simulation.
        lostLaceApplyingMotion = true;
        try { ApplyLostLacePosition(avatar, position, snap); }
        finally { lostLaceApplyingMotion = false; }
        Method(avatar.GetType(), "ApplyFacing").Invoke(avatar, new object[] { facing });
        avatar.gameObject.layer = layer;
        for (int i = 0; i < colliders.Length; i++) { colliders[i].enabled = packet["colliders"]![i]!.Value<bool>(); colliders[i].isTrigger = packet["triggers"]![i]!.Value<bool>(); }
        for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = packet["renderers"]![i]!.Value<bool>();
        var damage = avatar.GetComponent<DamageHero>(); if (damage != null) damage.enabled = packet.Value<bool>("damage");
    }
    private static void ApplyLostLacePosition(Component avatar, Vector3 position, bool snap)
    {
        Method(avatar.GetType(), "UpdatePosition").Invoke(avatar, new object[] { position });
        if (!snap) return;
        avatar.transform.position = position;
        Set(avatar, "savedPosition", position); Set(avatar, "targetPosition", position); Set(avatar, "movingProgress", 1f);
    }
    private struct LaceHurtTrace
    {
        public int Health;
        public bool Parrying, Relinquished;
        public string Source;
    }
    private static void BeforeLostLaceHurt(HeroController __instance, GameObject __0, out LaceHurtTrace __state)
    {
        __state = new LaceHurtTrace { Health = __instance.playerData.health, Parrying = __instance.cState.parrying,
            Relinquished = __instance.controlReqlinquished, Source = __0 == null ? "none" : __0.name };
    }
    private static void AfterLostLaceHurt(HeroController __instance, LaceHurtTrace __state)
    {
        var self = Self;
        if (!self.LostLaceRound || self.Authority || __instance != HeroController.SilentInstance || __instance.playerData.health >= __state.Health
            || Time.unscaledTime < self.nextLostLaceHurtLog) return;
        self.nextLostLaceHurtLog = Time.unscaledTime + 1;
        self.lostLaceAuditAt = Time.unscaledTime + 1;
        self.LogLostLaceControl("damage; source=" + __state.Source + "; parryBefore=" + __state.Parrying
            + "; relinquishedBefore=" + __state.Relinquished, __instance);
    }
    private void TickLostLaceAudit()
    {
        if (lostLaceAuditAt == 0 || Time.unscaledTime < lostLaceAuditAt) return;
        lostLaceAuditAt = 0;
        var hero = HeroController.SilentInstance;
        if (LostLaceRound && !Authority && hero != null && !(bool)Api("KnockedDown") && (hero.controlReqlinquished || !hero.acceptingInput))
            LogLostLaceControl("one-second-input-lock", hero);
    }
    private void LogLostLaceControl(string reason, HeroController hero)
    {
        var boss = BossComponents().FirstOrDefault(c => c.gameObject.name == "Lost Lace Boss");
        string state = boss == null ? "missing" : boss.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "Control")?.ActiveStateName ?? "missing";
        Logger.LogInfo("LOST LACE CONTROL reason=" + reason + "; hp=" + hero.playerData.health + "; down=" + Api("KnockedDown")
            + "; relinquished=" + hero.controlReqlinquished + "; accepting=" + hero.acceptingInput + "; parrying=" + hero.cState.parrying
            + "; canTakeDamage=" + hero.CanTakeDamage() + "; bossState=" + state);
    }
    private void ClearLostLace()
    {
        lostLaceMotionWindow.Clear(); lostLaceMotionSequence = lostLaceWarpEpoch = 0;
        lostLaceApplyingMotion = false; nextLostLaceHurtLog = lostLaceAuditAt = 0;
    }
}
