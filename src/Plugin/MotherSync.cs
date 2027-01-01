using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LoomCoop;

public sealed partial class Bridge
{
    private readonly Dictionary<string, PlayMakerFSM> motherMachines = new(StringComparer.Ordinal);
    private readonly Dictionary<Fsm, string> motherKeys = new();
    private readonly Dictionary<string, Collider2D> motherCatchers = new(StringComparer.Ordinal);
    private readonly MotherFrameWindow motherFrames = new();
    private readonly MotherCatchWindow motherContacts = new();
    private readonly List<(Action<GameObject> Bind, Action Restore)> motherHeroBindings = new();
    private Transform? motherRoot;
    private Fsm? motherApplying;
    private string motherEntry = "";
    private bool motherEntryPending;
    private uint motherSequence, motherHitSequence;
    private ulong motherVictim;
    private float nextMotherScan, nextMotherFrame, nextMotherContact, motherVictimSince;
    private bool motherOwnLock, motherOldInvincible, motherOldRenderer;
    private float motherOldGravity;
    private bool MotherRound => Round && GeometryBoss == "grand_mother_silk";

    private bool FindMother()
    {
        if (!MotherRound) return false;
        if (motherRoot != null && motherMachines.Count > 0) return true;
        if (Time.unscaledTime < nextMotherScan) return false;
        nextMotherScan = Time.unscaledTime + 0.5f;
        var scene = SceneManager.GetSceneByName("Cradle_03");
        if (!scene.IsValid() || !scene.isLoaded) return false;
        var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Boss Scene")?.transform;
        if (root == null || !IsArenaObject(root.gameObject)) return false;
        motherMachines.Clear(); motherKeys.Clear(); motherCatchers.Clear();
        foreach (var machine in root.GetComponentsInChildren<PlayMakerFSM>(true))
        {
            string? path = RelativeDecisionPath(root, machine.transform);
            if (path == null || !MotherAuthority.Machine(path, machine.FsmName)) continue;
            string key = path + "::" + machine.FsmName;
            if (motherMachines.ContainsKey(key)) throw new InvalidOperationException("Ambiguous Silk Mother FSM path");
            motherMachines.Add(key, machine); motherKeys.Add(machine.Fsm, key);
        }
        foreach (var collider in root.GetComponentsInChildren<Collider2D>(true))
        {
            string? path = RelativeDecisionPath(root, collider.transform);
            if (path != null && MotherAuthority.Catcher(path)) motherCatchers.Add(path, collider);
        }
        if (new[] { "Control", "Attack Control", "Stun Control", "Phase Control" }.Any(name => !motherMachines.ContainsKey("Silk Boss::" + name))
            || motherCatchers.Count == 0 || motherMachines.Count > 64)
            throw new InvalidOperationException("Unsupported Silk Mother scene layout");
        motherRoot = root;
        PrepareMotherHeroBindings();
        Logger.LogInfo("MOTHER native scene cached; FSMs=" + motherMachines.Count + "; catchers=" + motherCatchers.Count);
        return true;
    }
    private bool MotherMachine(Fsm fsm) => MotherRound && FindMother() && motherKeys.ContainsKey(fsm);
    private PlayMakerFSM MotherAttack => motherMachines["Silk Boss::Attack Control"];
    private bool MotherTransition(Fsm fsm, FsmState? next)
    {
        if (mode == Phase.Loading && next != null && MotherAuthority.Cinematic(next.Name)) return RejectLocalTransition(fsm);
        if (mode != Phase.Fighting) return true;
        if (!Authority && (fsm.ActiveStateName.Length == 0 || fsm.ActiveStateName == "Init")
            && (next?.Name == "Init" || next?.Name == "Idle" || next?.Name == "Inactive")) return true;
        if (Authority)
        {
            if (next != null)
            {
                if (fsm == MotherAttack.Fsm && (next.Name == "Idle" || next.Name == "Attack Stop") && motherVictim != 0) AssignMotherVictim(0);
                PublishMotherFrame(motherKeys[fsm], fsm, next.Name, true);
            }
            return true;
        }
        if (ReferenceEquals(motherApplying, fsm) && motherEntryPending && next?.Name == motherEntry)
        { motherEntryPending = false; return true; }
        return RejectLocalTransition(fsm);
    }
    private void PublishMotherFrame(string key, Fsm fsm, string state, bool transition)
    {
        if (motherSequence == uint.MaxValue) { Abort("丝母场地序号用尽"); return; }
        var numbers = new JObject(); var booleans = new JObject();
        foreach (var v in fsm.Variables.FloatVariables.Take(128)) if (FiniteDecision(v.Value)) numbers[v.Name] = v.Value;
        foreach (var v in fsm.Variables.IntVariables.Take(128)) numbers["#" + v.Name] = v.Value;
        foreach (var v in fsm.Variables.BoolVariables.Take(128)) booleans[v.Name] = v.Value;
        Send(new JObject { ["kind"] = "mother-fsm", ["seq"] = ++motherSequence, ["key"] = key, ["state"] = state,
            ["transition"] = transition, ["victim"] = motherVictim, ["numbers"] = numbers, ["booleans"] = booleans });
    }
    private void ReceiveMotherFrame(JObject packet, ulong sender)
    {
        if (!MotherRound || !FindMother()) return;
        string key = packet.Value<string>("key") ?? "", state = packet.Value<string>("state") ?? "";
        ulong victim = packet.Value<ulong>("victim");
        if (!motherMachines.TryGetValue(key, out var machine) || state.Length > 128 || !machine.FsmStates.Any(s => s.Name == state)
            || victim != 0 && !roster.Contains(victim) || packet["transition"]?.Type != JTokenType.Boolean
            || packet["numbers"] is not JObject numbers || packet["booleans"] is not JObject booleans || numbers.Count > 256 || booleans.Count > 128
            || numbers.Properties().Any(p => p.Name.Length > 128 || (p.Value.Type != JTokenType.Integer && p.Value.Type != JTokenType.Float) || !FiniteDecision(p.Value.Value<float>()))
            || booleans.Properties().Any(p => p.Name.Length > 128 || p.Value.Type != JTokenType.Boolean)
            || !motherFrames.Accept(key, packet.Value<uint>("seq"), sender, sessionHost)) return;
        AssignMotherVictim(victim);
        if (machine.ActiveStateName.Length == 0 && machine.FsmStates.Any(s => s.Name == "Init")) machine.Fsm.SetState("Init");
        if (!packet.Value<bool>("transition") && machine.ActiveStateName == state) return;
        foreach (var p in numbers.Properties())
        {
            if (p.Name.StartsWith("#", StringComparison.Ordinal)) { var v = machine.FsmVariables.FindFsmInt(p.Name.Substring(1)); if (v != null) v.Value = p.Value.Value<int>(); }
            else { var v = machine.FsmVariables.FindFsmFloat(p.Name); if (v != null) v.Value = p.Value.Value<float>(); }
        }
        foreach (var p in booleans.Properties()) { var v = machine.FsmVariables.FindFsmBool(p.Name); if (v != null) v.Value = p.Value.Value<bool>(); }
        BindMotherHero();
        motherApplying = machine.Fsm; motherEntry = state; motherEntryPending = true;
        try { machine.Fsm.SetState(state); }
        finally { motherApplying = null; motherEntry = ""; motherEntryPending = false; }
    }
    private void TickMother()
    {
        if (!MotherRound || mode != Phase.Fighting || !FindMother()) return;
        if (Authority && motherVictim != 0 && Time.unscaledTime - motherVictimSince > 12)
        { Abort("丝母投技确认超时，安全取消本场"); return; }
        if (Authority && Time.unscaledTime >= nextMotherFrame)
        {
            nextMotherFrame = Time.unscaledTime + 0.5f;
            foreach (var pair in motherMachines) if (pair.Value != null && pair.Value.ActiveStateName.Length > 0)
                PublishMotherFrame(pair.Key, pair.Value.Fsm, pair.Value.ActiveStateName, false);
        }
        if (Time.unscaledTime < nextMotherContact || motherVictim != 0 || (bool)Api("KnockedDown")
            || HeroController.SilentInstance is not HeroController hero || hero == null || !hero.CanTakeDamage() || !Authority && !geometryReceived) return;
        nextMotherContact = Time.unscaledTime + 0.05f;
        var box = Call("SilksongMultiplayer.SilksongMultiplayerAPI", "GetHeroBoxCollider") as Collider2D;
        if (box == null || !box.isActiveAndEnabled) return;
        foreach (var pair in motherCatchers)
        {
            var catcher = pair.Value;
            if (catcher == null || !catcher.isActiveAndEnabled || !Physics2D.Distance(box, catcher).isOverlapped) continue;
            Vector2 contact = catcher.ClosestPoint(box.bounds.center);
            if (motherHitSequence == uint.MaxValue) return;
            var packet = new JObject { ["kind"] = "mother-contact", ["seq"] = ++motherHitSequence, ["path"] = pair.Key,
                ["position"] = new JArray(hero.transform.position.x, hero.transform.position.y, hero.transform.position.z),
                ["contact"] = new JArray(contact.x, contact.y, 0) };
            nextMotherContact = Time.unscaledTime + 0.5f;
            if (Authority) ReceiveMotherContact(packet, Me); else Send(packet);
            break;
        }
    }
    private void ReceiveMotherContact(JObject packet, ulong sender)
    {
        string path = packet.Value<string>("path") ?? "";
        uint sequence = packet.Value<uint>("seq");
        if (!MotherRound || !FindMother() || motherVictim != 0 || !roster.Contains(sender) || sequence == 0
            || !motherCatchers.TryGetValue(path, out var catcher) || catcher == null || !catcher.isActiveAndEnabled
            || !ReadEffectVector(packet, "position", out var position) || !ReadEffectVector(packet, "contact", out var contact)
            || Vector2.Distance(catcher.ClosestPoint(contact), contact) > 0.2f || Vector2.Distance(position, contact) > 3) return;
        GameObject? source = sender == Me ? HeroController.SilentInstance?.gameObject : RemoteAvatar(sender)?.gameObject;
        if (source == null || Vector2.Distance(source.transform.position, position) > 5
            || (sender == Me ? (bool)Api("KnockedDown") : (bool)(Value(RemoteAvatar(sender)!, "KnockedDown") ?? true))) return;
        if (!motherContacts.Begin(sender, sequence, roster, path, catcher.isActiveAndEnabled, true,
            Vector2.Distance(catcher.ClosestPoint(contact), contact), Vector2.Distance(position, contact), Vector2.Distance(source.transform.position, position))) return;
        AssignMotherVictim(sender); BindMotherHero();
        MotherAttack.Fsm.Event("HORNET CAUGHT");
        Logger.LogInfo("MOTHER strand contact accepted for one participant; path=" + path + "; localVictim=" + (sender == Me));
    }
    private Component? RemoteAvatar(ulong id) => (Api("remotePlayers") as IDictionary)?[new CSteamID(id)] as Component;
    private void AssignMotherVictim(ulong victim)
    {
        if (motherVictim == victim) return;
        if (motherVictim == Me) ReleaseMotherLocal();
        motherVictim = victim; motherVictimSince = Time.unscaledTime;
        if (victim == 0) motherContacts.End();
        if (victim == Me && HeroController.SilentInstance is HeroController hero && hero != null)
        {
            motherOwnLock = true; motherOldInvincible = hero.playerData.isInvincible;
            motherOldRenderer = hero.GetComponent<MeshRenderer>()?.enabled ?? true;
            motherOldGravity = hero.GetComponent<Rigidbody2D>()?.gravityScale ?? 1;
        }
        var avatar = MotherAttack.GetComponent(T("SilksongMultiplayer.EnemyAvatar"));
        if (avatar != null) { Set(avatar, "GrabVictimId", victim); Set(avatar, "GrabVictimSince", Time.time); Set(avatar, "GrabSeenGrabbed", false); }
        BindMotherHero();
    }
    private void BindMotherHero()
    {
        var target = motherVictim == 0 || motherVictim == Me ? HeroController.SilentInstance?.gameObject : RemoteAvatar(motherVictim)?.gameObject;
        if (target != null) foreach (var slot in motherHeroBindings) slot.Bind(target);
    }
    private void PrepareMotherHeroBindings()
    {
        // $Hero is a GLOBAL PlayMaker variable in this scene. Never point that
        // global at a remote avatar: give only this cinematic's action fields
        // their own literal reference, and restore those references on exit.
        var owners = new HashSet<FsmOwnerDefault>();
        foreach (var action in MotherAttack.FsmStates.Where(s => MotherAuthority.Cinematic(s.Name)).SelectMany(s => s.Actions))
        foreach (var field in action.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (field.GetValue(action) is FsmGameObject value && value.Name == "Hero")
            {
                var local = new FsmGameObject();
                motherHeroBindings.Add((target => { local.Value = target; field.SetValue(action, local); }, () => field.SetValue(action, value)));
            }
            var owner = field.GetValue(action) as FsmOwnerDefault;
            if (field.GetValue(action) is FsmEventTarget eventTarget) owner = eventTarget.gameObject;
            if (owner?.GameObject?.Name != "Hero" || !owners.Add(owner)) continue;
            var saved = owner.GameObject; var literal = new FsmGameObject();
            motherHeroBindings.Add((target => { literal.Value = target; owner.GameObject = literal; }, () => owner.GameObject = saved));
        }
        BindMotherHero();
    }
    private static bool AllowMotherRegister(SendEventToRegister __instance)
    {
        if (!Self.MotherRound || __instance.eventName?.Value != "HORNET CAUGHT"
            || __instance.Fsm?.GameObject == null || !Self.IsArenaObject(__instance.Fsm.GameObject)) return true;
        // Native trigger events cannot distinguish local/remote avatars. The
        // actual owner's collider-contact request selects exactly one victim.
        __instance.Finish(); return false;
    }
    private static bool AllowMotherHeroAction(FsmStateAction __instance)
    {
        if (!Self.MotherRound || !Self.FindMother() || __instance.Fsm != Self.MotherAttack.Fsm || Self.motherVictim == Me
            || !MotherAuthority.Cinematic(__instance.Fsm.ActiveStateName) && Self.motherVictim == 0) return true;
        string type = __instance.GetType().Name;
        bool skip = type == "DamageHeroDirectly" || type == "CallMethodProper" && (Value(__instance, "behaviour") as FsmString)?.Value == "HeroController"
            || type == "SetPlayerDataBool" && (Value(__instance, "boolName") as FsmString)?.Value == "isInvincible";
        if (!skip)
        {
            var owner = __instance is SendEventByName send ? send.eventTarget.gameObject
                : AccessTools.Field(__instance.GetType(), "gameObject")?.GetValue(__instance) as FsmOwnerDefault;
            var target = owner == null ? null : __instance.Fsm.GetOwnerDefaultTarget(owner);
            skip = target != null && target == HeroController.SilentInstance?.gameObject;
        }
        if (skip) __instance.Finish();
        return !skip;
    }
    private static bool AllowMotherGrabTick(Component __0) => !(Self.MotherRound && Self.motherVictim != 0 && __0 != null && Self.IsArenaObject(__0.gameObject));
    private void ReleaseMotherLocal()
    {
        if (!motherOwnLock || HeroController.SilentInstance is not HeroController hero || hero == null) return;
        motherOwnLock = false;
        foreach (var slot in motherHeroBindings) slot.Restore(); motherHeroBindings.Clear();
        hero.playerData.isInvincible = motherOldInvincible;
        var renderer = hero.GetComponent<MeshRenderer>(); if (renderer != null) renderer.enabled = motherOldRenderer;
        hero.AffectedByGravity(true);
        var body = hero.GetComponent<Rigidbody2D>(); if (body != null && body.bodyType != RigidbodyType2D.Static) body.gravityScale = motherOldGravity;
        if (!(bool)Api("KnockedDown") && !hero.cState.dead && !hero.IsInputBlocked()) { hero.RegainControl(); hero.StartAnimationControl(); }
    }
    private void ClearMother()
    {
        ReleaseMotherLocal();
        motherOwnLock = false;
        if (motherMachines.TryGetValue("Silk Boss::Attack Control", out var attack) && attack != null)
        {
            var avatar = attack.GetComponent(T("SilksongMultiplayer.EnemyAvatar"));
            if (avatar != null) Set(avatar, "GrabVictimId", 0UL);
        }
        motherVictim = 0; motherRoot = null; motherApplying = null; motherEntry = ""; motherEntryPending = false;
        motherMachines.Clear(); motherKeys.Clear(); motherCatchers.Clear(); motherFrames.Clear(); motherContacts.Clear();
        motherSequence = motherHitSequence = 0; nextMotherScan = nextMotherFrame = nextMotherContact = motherVictimSince = 0;
    }
    private static bool AllowDistanceRedirect(FsmStateAction __0)
    {
        if (!Self.Round) return true;
        // Replace only XvX's unsafe redirection prefix, leaving the original
        // action and its null handling intact. Never write global $Hero.
        var field = AccessTools.Field(__0.GetType(), "target");
        var target = field?.GetValue(__0) as FsmGameObject;
        var obj = __0.Fsm?.GameObject;
        if (obj == null || target?.Value == null) return false;
        var avatar = obj.GetComponentInParent(T("SilksongMultiplayer.EnemyAvatar"));
        if (avatar != null && (target.Value.name == "Hero_Hornet(Clone)" || target.Value.name == "Player_Clone(Clone)"))
        {
            var chosen = Call("SilksongMultiplayer.EnemyGrabSync", "TargetOf", avatar) as GameObject;
            if (chosen != null) field!.SetValue(__0, new FsmGameObject { Value = chosen });
        }
        return false;
    }
    private void PatchMother()
    {
        Patch("HutongGames.PlayMaker.Actions.SetHP", "OnEnter", nameof(AllowMotherHealthWrite));
        Patch("HutongGames.PlayMaker.Actions.AddHP", "OnEnter", nameof(AllowMotherHealthWrite));
        Patch("HutongGames.PlayMaker.Actions.SendEventToRegister", "OnEnter", nameof(AllowMotherRegister));
        Patch("SilksongMultiplayer.EnemyGrabSync", "Tick", nameof(AllowMotherGrabTick));
        Patch("SilksongMultiplayer.Patch_GetXDistance", "Prefix", nameof(AllowDistanceRedirect));
        foreach (string type in new[] { "CallMethodProper", "SetPlayerDataBool", "DamageHeroDirectly", "SetMeshRenderer", "SetPosition", "SetVelocity2d", "SendEventByName" })
            Patch("HutongGames.PlayMaker.Actions." + type, "OnEnter", nameof(AllowMotherHeroAction));
    }
    private static bool AllowMotherHealthWrite(FsmStateAction __instance)
    {
        if (!Self.MotherRound || Self.Authority || Self.mode != Phase.Fighting || __instance.Fsm?.GameObjectName != "Silk Boss"
            || __instance.Fsm.Name != "Phase Control" || !Self.MotherMachine(__instance.Fsm)) return true;
        // The client replays phase presentation, not the host's HP mutations.
        // Boss snapshots carry actual HP, including scaled native phase heals.
        __instance.Finish(); return false;
    }
}
