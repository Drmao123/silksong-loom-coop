using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using BepInEx.Bootstrap;
using HarmonyLib;
using HutongGames.PlayMaker;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using Steamworks;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private readonly Dictionary<byte, uint> sentSequences = new();
    private readonly CombatReplayWindow replay = new();
    private readonly List<(object Receiver, byte[] Data, CSteamID Sender)> pendingCombat = new();
    private readonly Dictionary<Behaviour, bool> frozen = new();
    private readonly HashSet<Fsm> frozenMachines = new();
    private readonly Dictionary<Rigidbody2D, bool> frozenBodies = new();
    private bool rawDispatch;
    private uint bossSnapshotSequence, lastBossSnapshot;
    private float nextBossScan, nextFreezeScan;
    private readonly List<Component> healthCache = new();
    private readonly HashSet<string> knownBosses = new(), deadBosses = new();
    private readonly HashSet<string> arenaScenes = new(StringComparer.Ordinal);
    private bool IsArenaObject(GameObject obj) => obj != null && arenaScenes.Contains(obj.scene.name);
    private static List<Component> BossComponents()
    {
        if (Controller == null) return new List<Component>();
        if (Time.unscaledTime >= Self.nextBossScan)
        {
            // Godhome populates this list only when ScanBoss is requested.
            InvokeController("ScanBoss");
            Self.healthCache.Clear();
            Self.healthCache.AddRange(((IEnumerable)Value(Controller, "BossHealth")!).Cast<object>().OfType<Component>().Where(c => c != null));
            // The stock catalog lists only A. B is its native damage proxy;
            // track both for the sum-HP death check, scale only the receiver.
            if (Self.GeometryBoss == "great_conchflies" && Self.FindNativeScene())
                foreach (string actor in new[] { "Driller A", "Driller B" })
                {
                    var health = Self.nativeSceneMachines[actor + "::Control"].GetComponent<HealthManager>();
                    if (health != null && !Self.healthCache.Contains(health)) Self.healthCache.Add(health);
                }
            foreach (var boss in Self.healthCache)
                Self.knownBosses.Add(boss.gameObject.name);
            // Once all catalog targets are cached, inspect their live HP by
            // reference. Avoid a global Unity object scan every half-second.
            var current = Value(Controller, "CurrentBoss");
            var expected = current == null ? Array.Empty<string>() : (string[])Value(current, "BossObjects")!;
            bool complete = expected.Length > 0 && expected.All(name => Self.healthCache.Any(b => b.gameObject.name.Replace("(Clone)", "").Trim() == name))
                && (Self.GeometryBoss != "great_conchflies" || Self.healthCache.Count == 2);
            Self.nextBossScan = Time.unscaledTime + (complete ? 10f : 0.5f);
        }
        var live = Self.healthCache.Where(c => c != null).ToList();
        // A cache can be populated while Godhome is still ToFight, when HP
        // scaling is intentionally deferred. Do not defer scaling together
        // with the expensive rescan: the loading barrier must see scaled HP
        // before it sends go and allows anyone to attack.
        foreach (var boss in live) Self.ScaleBossHealth(boss);
        return live;
    }
    private bool BossHealthReady()
    {
        if (EffigyRound) return EffigyHealthReady();
        var bosses = BossComponents();
        if (GeometryBoss == "great_conchflies" && (bosses.Count != 2 || !FindNativeScene()
            || nativeSceneMachines.Values.Any(m => m.ActiveStateName == "Init"))) return false;
        if (command?.Value<string>("boss") == "gurr" && bosses.Any(b => b.GetComponents<PlayMakerFSM>().Any(f => GurrInitializing(f.Fsm)))) return false;
        return bosses.Count > 0 && bosses.All(boss => scaledHealth.Contains(boss));
    }
    private static void BossEnabled(Component __instance)
    {
        if (!Self.Round || Controller == null) return;
        Self.PrepareGurr(__instance);
        var current = Value(Controller, "CurrentBoss");
        if (current != null && ((string[])Value(current, "BossObjects")!).Contains(__instance.gameObject.name.Replace("(Clone)", "").Trim()))
            Self.nextBossScan = 0;
    }
    private bool AllBossesDead()
    {
        var bosses = BossComponents();
        return knownBosses.Count > 0 && knownBosses.All(name => deadBosses.Contains(name)
            || bosses.Any(b => b.gameObject.name == name && (Convert.ToInt32(Value(b, "hp")) <= 0 || (bool)(Value(b, "isDead") ?? false))));
    }
    private static void BossDied(Component __instance)
    {
        if (!Self.Round || !Self.Authority || __instance == null || !Self.IsArenaObject(__instance.gameObject)) return;
        if ((bool)(Value(__instance, "isDead") ?? false) && Self.knownBosses.Contains(__instance.gameObject.name)) Self.deadBosses.Add(__instance.gameObject.name);
    }
    private static bool SwitchBossState(object __instance, object? __0)
    {
        if (ReferenceEquals(__instance, Self.transitionProbe)) return Self.ProbeTransition(__instance);
        if (ReferenceEquals(__instance, Self.nativeSceneProbe)) return Self.AllowNativeSceneEntry((Fsm)__instance, __0 as FsmState);
        if (__instance is Fsm ending && Self.BlockCloverStory(ending,__0 as FsmState)) return RejectLocalTransition(ending);
        if (__instance is Fsm body) Self.NoteExtraction(body, __0 as FsmState);
        if (__instance is Fsm scene && Self.NativeSceneMachine(scene)) return Self.NativeSceneTransition(scene, __0 as FsmState);
        if (__instance is Fsm mother && Self.MotherMachine(mother)) return Self.MotherTransition(mother, __0 as FsmState);
        if (__instance is Fsm special && Self.EffigyMachine(special)) return Self.EffigyTransition(special, __0 as FsmState);
        if (Self.mode == Phase.Fighting && !Self.Authority && __instance is Fsm controlled && Self.ControlDecisionMachine(controlled))
            return Self.AllowControlDecisionTransition(controlled, __0);
        if (Self.FollowArenaGeometry && __instance is Fsm geometry && Self.GeometryMachine(geometry)
            && !(Self.rawDispatch && (geometry.GameObject.name == "Giant Centipede Head" || geometry.GameObject.name == "Giant Centipede Butt"
                || (Self.GeometryBoss == "plasmalax" && geometry.GameObject.name == "Head"))))
            return Self.AllowGeometryTransition(geometry, __0);
        if (Self.mode == Phase.Fighting && Self.DancerRound && !Self.Authority && __instance is Fsm pattern && Self.DancerPatternMachine(pattern))
            return RejectLocalTransition(__instance);
        if (Self.mode == Phase.Fighting && Self.DancerRound && !Self.Authority && __instance is Fsm dancer && Self.DancerMachine(dancer))
            return Self.AllowDancerTransition(__instance, __0);
        if (Self.mode == Phase.Fighting && Self.CageRound && !Self.Authority && __instance is Fsm summoner && Self.IsLocalCageSummoner(summoner))
            return RejectLocalTransition(__instance);
        if (!Self.Round || Self.Authority || Self.mode != Phase.Fighting || Self.rawDispatch || (bool)Api("SyncState")) return true;
        var obj = Value(__instance, "GameObject") as GameObject;
        if (obj == null || !Self.IsArenaObject(obj) || obj.GetComponent(T("SilksongMultiplayer.EnemyAvatar")) == null) return true;
        // Grab detection has a dedicated victim-input protocol in XvX.
        if ((string?)Value(__instance, "Name") == "Detect Grab") return true;
        return RejectLocalTransition(__instance);
    }
    private static bool RejectLocalTransition(object fsm)
    {
        // UpdateStateChanges repeatedly calls SwitchState while switchToState
        // is non-null. Skipping the original without consuming this pending
        // transition spins forever on the Unity main thread (clients only).
        Set(fsm, "switchToState", null);
        return false;
    }
    private static bool EnemyDamage(Component __instance, out int __state)
    {
        __state = Convert.ToInt32(Value(__instance, "hp"));
        if (ReferenceEquals(__instance, Self.damageProbe)) return true;
        if (!Self.Round || !Self.IsArenaObject(__instance.gameObject)) return true;
        NeutralizeNativeScaling(__instance.gameObject);
        // Clients need the original silk/recoil/hit-effects portion. A
        // transpiler returns before health/death/tag/stun mutations instead.
        return Self.mode == Phase.Fighting && (Self.Authority || !Self.rawDispatch);
    }
    private static bool EnemyUpdate(Component __instance)
    {
        if (!Self.Round || !Self.IsArenaObject(__instance.gameObject)) return true;
        if ((Self.BellGeometry && __instance.gameObject.name.StartsWith("Giant Centipede Coil", StringComparison.Ordinal))
            || (Self.RigidGeometry && Self.FollowArenaGeometry && Self.GeometryObject(__instance.gameObject)))
        {
            Set(__instance, "isOwner", Self.Authority); Set(__instance, "startCounter", 1f);
            return false;
        }
        if (Self.mode == Phase.Loading) return false;
        Set(__instance, "isOwner", Self.Authority);
        Set(__instance, "startCounter", 0f);
        return Self.mode == Phase.Fighting || Self.mode == Phase.Returning;
    }
    private static bool TeamWipe()
    {
        if (!Self.Round) return true;
        if (Self.Authority) Self.Abort("全员倒地，本场未通关");
        return false;
    }
    private void PinSceneOwner()
    {
        if (arenaScene.Length == 0) return;
        var owners = (IDictionary)Api("sceneOwnersList");
        foreach (string scene in arenaScenes) owners[scene] = new CSteamID(sessionHost);
        ApiSet("currentOwnedScene", Authority ? arenaScene : "");
    }
    private void ClearArenaCaches()
    {
        ClearLostLace();
        Call("SilksongMultiplayer.DeadEnemies", "Clear");
        foreach (string scene in arenaScenes) ((IDictionary)Api("sceneEnemyData")).Remove(scene);
        var pending = AccessTools.Field(T("SilksongMultiplayer.EnemyCatchup"), "pending").GetValue(null) as IList;
        pending?.Clear();
        pendingCombat.Clear(); replay.Clear(); sentSequences.Clear(); bossSnapshotSequence = lastBossSnapshot = 0;
        healthCache.Clear(); nextBossScan = nextFreezeScan = 0;
        knownBosses.Clear(); deadBosses.Clear();
        scaledHealth.Clear(); phaseHealthScales.Clear();
    }
    private void FreezeArena()
    {
        if (Time.unscaledTime < nextFreezeScan) return;
        nextFreezeScan = Time.unscaledTime + 0.25f;
        foreach (Component boss in BossComponents())
        {
            PrepareGurr(boss);
            foreach (Behaviour behaviour in boss.GetComponentsInChildren<Behaviour>(true))
            {
                if (behaviour is PlayMakerFSM machine)
                { frozenMachines.Add(machine.Fsm); continue; }
                if (behaviour.GetType().Name != "EnemyAvatar") continue;
                if (!frozen.ContainsKey(behaviour)) frozen.Add(behaviour, behaviour.enabled);
                behaviour.enabled = false;
            }
            foreach (var parent in boss.GetComponentsInParent<PlayMakerFSM>(true)) frozenMachines.Add(parent.Fsm);
            foreach (Rigidbody2D body in boss.GetComponentsInChildren<Rigidbody2D>(true))
            {
                if (!frozenBodies.ContainsKey(body)) frozenBodies.Add(body, body.simulated);
                body.simulated = false;
            }
        }
    }
    private void ReleaseArena()
    {
        foreach (var pair in frozen) if (pair.Key != null) pair.Key.enabled = pair.Value;
        foreach (var pair in frozenBodies) if (pair.Key != null) pair.Key.simulated = pair.Value;
        frozen.Clear(); frozenBodies.Clear();
        frozenMachines.Clear();
    }
    private static bool LoadingFsmTick(Fsm __instance)
    {
        if (ReferenceEquals(__instance, Self.loadingTickProbe)) return !Self.loadingProbeHeld;
        if (Self.mode == Phase.Loading && Self.effigyReady && Self.EffigyMachine(__instance)) return false;
        if (Self.mode == Phase.Loading && Self.GurrInitializing(__instance)) return true;
        if (Self.NativeSceneMachine(__instance))
        {
            if (Self.mode == Phase.Fighting) return !(Self.wonAnnounced && State == "Won");
            if (Self.mode == Phase.Loading && Self.loadedSent) return false;
        }
        if (Self.FollowArenaGeometry && Self.GeometryMachine(__instance)
            && !NativeBossFlow.TimedProjectileController(Self.GeometryBoss, __instance.GameObjectName, __instance.Name)) return false;
        // Disabling PlayMakerFSM invokes OnDisable/Stop and can restart its
        // state on enable. One-shot REFIGHT then gets lost, leaving a live boss
        // Dormant above the arena. Hold ticks without changing enabled/Active;
        // native event dispatch and current state remain intact.
        return Self.mode != Phase.Loading || !Self.Round || !Self.frozenMachines.Contains(__instance);
    }
    private void TickBossSync()
    {
        if (!Round || Scene != arenaScene) return;
        PinSceneOwner();
    }
    private static bool SendNative(ref byte[] __0) => Self.WrapNative(ref __0);
    private static bool SendNativeTo(ref byte[] __1) => Self.WrapNative(ref __1);
    private bool WrapNative(ref byte[] data)
    {
        if (!Round || data.Length == 0 || !CombatPolicy.Scoped(data[0])) return true;
        // A gauntlet changes its epoch before the previous scene is unloaded.
        // Do not stamp old-scene enemy packets with the new stage's identity.
        // Keep character knockdown/visibility updates so standing up at the
        // inter-stage boundary cannot leave a stale cocoon on the host.
        if (coopRun != null && (mode == Phase.Preparing || (mode == Phase.Loading && !loadedSent)) && data[0] != 9 && data[0] != 50) return false;
        // The arena's owner is fixed by the coop round, independent of which
        // player happened to finish loading the scene first.
        if (data[0] == 14) return false;
        if (!CombatPolicy.CanSend(data[0], Me, sessionHost, roster)) return false;
        byte type = data[0]; sentSequences.TryGetValue(type, out uint previous);
        if (previous == uint.MaxValue) { Abort("同步序号用尽，请重建房间"); return false; }
        sentSequences[type] = previous + 1;
        if (type == 8) data = AddHitContext(data, previous + 1);
        data = CombatEnvelope.Encode(attempt, previous + 1, data); return true;
    }
    private void ReceiveCombat(object receiver, byte[] data, CSteamID sender)
    {
        if (!Round || !CombatEnvelope.Decode(data, out string epoch, out uint seq, out byte[] inner) || epoch != attempt
            || !CombatPolicy.CanSend(inner[0], sender.m_SteamID, sessionHost, roster)) return;
        if (inner[0] == 14) return;
        // Damage requests belong to the host. Clients do not independently apply them.
        if (inner[0] == 8 && (!Authority || mode != Phase.Fighting)) return;
        if (!replay.Accept(sender.m_SteamID, inner[0], seq)) return;
        if (coopRun != null && mode == Phase.Preparing && (inner[0] == 9 || inner[0] == 50))
        { DispatchNative(receiver, inner, sender); return; }
        if (mode == Phase.Loading)
        {
            if (pendingCombat.Count < 1024 && sender.m_SteamID == sessionHost) pendingCombat.Add((receiver, inner, sender));
            return;
        }
        if (mode != Phase.Fighting && mode != Phase.Returning) return;
        DispatchNative(receiver, inner, sender, inner[0] == 8 ? seq : 0);
    }
    private void DispatchNative(object receiver, byte[] inner, CSteamID sender, uint request = 0)
    {
        rawDispatch = true;
        var previousSender = damageSender;
        var previousRequest = damageRequestSequence;
        var previousContext = receivedHitContext;
        damageRequestSequence = request; receivedHitContext = null;
        if (ReconcilePhantom && inner[0] == 8 && HitContextTrailer.Strip(inner, out var native, out var context))
        { inner = native; receivedHitContext = context; }
        damageSender = inner[0] == 8 ? sender.m_SteamID : 0;
        try { Method(receiver.GetType(), "ProcessPacket").Invoke(receiver, new object[] { inner, sender }); }
        finally { rawDispatch = false; damageSender = previousSender; damageRequestSequence = previousRequest; receivedHitContext = previousContext; }
    }
    private void DrainCombat()
    {
        foreach (var message in pendingCombat.ToArray()) DispatchNative(message.Receiver, message.Data, message.Sender);
        pendingCombat.Clear();
    }
    private void SendBossSnapshot()
    {
        if (EffigyRound) return; // Dedicated native-FSM frames carry its arm/core HP.
        if (Scene != arenaScene) return;
        var bosses = new JArray();
        foreach (var b in BossComponents().Take(32))
            bosses.Add(new JObject { ["name"] = b.gameObject.name, ["hp"] = Convert.ToInt32(Value(b, "hp")),
                ["x"] = b.transform.position.x, ["y"] = b.transform.position.y });
        Send(new JObject { ["kind"] = "boss-state", ["scene"] = arenaScene, ["seq"] = ++bossSnapshotSequence, ["bosses"] = bosses });
    }
    private void ApplyBossSnapshot(JObject packet)
    {
        if (packet.Value<string>("scene") != arenaScene || Scene != arenaScene) return;
        uint seq = packet.Value<uint>("seq");
        if (seq <= lastBossSnapshot || packet["bosses"] is not JArray bosses || bosses.Count > 32) return;
        lastBossSnapshot = seq;
        foreach (JObject state in bosses)
        {
            string name = state.Value<string>("name") ?? "";
            var health = BossComponents().FirstOrDefault(c => c.gameObject.name == name);
            if (health == null) continue;
            int hp = state.Value<int>("hp"); if (hp < -1000000 || hp > 10000000) continue;
            Set(health, "hp", hp);
            // XvX's interpolation and FSM replication remain responsible for movement.
        }
    }
    private string BuildSignature()
    {
        var godhome = Chainloader.PluginInfos["local.silksong.godhome"];
        var xvx = Chainloader.PluginInfos["com.XvX"];
        string dir = Path.GetDirectoryName(godhome.Location)!;
        var files = new[] { Info.Location, typeof(Challenge).Assembly.Location, godhome.Location, xvx.Location,
            Path.Combine(dir, "data", "bosses.json"), Path.Combine(dir, "data", "kit.json"), Path.Combine(dir, "data", "pantheons.json") };
        var hashes = new List<string>();
        foreach (string file in files)
        { using var sha = SHA256.Create(); using var stream = File.OpenRead(file); hashes.Add(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "")); }
        bool hk1 = (bool)Value(AccessTools.Field(T("Godhome.GodhomeConfig"), "Hk1Enabled").GetValue(null), "Value")!;
        return Application.version + "/" + godhome.Metadata.Version + "/" + xvx.Metadata.Version + "/" + hk1 + "/" + string.Join("/", hashes);
    }
}
