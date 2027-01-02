using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using LoomCoop.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SilksongMultiplayer;
using Steamworks;
using UnityEngine;

namespace LoomCoop;

[BepInPlugin(Id, "Loom Coop Experimental", Version)]
[BepInDependency("com.XvX")]
[BepInDependency("local.silksong.godhome")]
[BepInDependency("local.loomcoop.wardrobe")]
public sealed partial class Bridge : BaseUnityPlugin
{
    public const string Id = "local.loomcoop.experimental", Version = "0.4.6";
    internal static Bridge Self = null!;
    internal const string Marker = "loomcoop-prototype-v2";
    private const string ProfileMarker = "LoomCoop-test-profile.txt";
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private Harmony harmony = null!;
    private bool runtimeAllowed, localHarness, autoHarness, loadingCoop, newCoop, applying;
    private ConfigEntry<int> simulationPlayers = null!;
    private string coopRoot = "", worldKey = "", status = "创建或选择联机圣所世界后开始游戏";
    private ulong sessionHost;
    private object? retainedRecords, oldRecords;
    private WorldRecordStore? recordStore;
    private float nextDiagnostic;
    private static readonly Dictionary<string, Type> types = new();
    private static readonly Dictionary<(Type, string), MemberInfo> members = new();
    private static readonly Dictionary<(Type, string), MethodInfo> methods = new();
    private static ulong Me => SteamUser.GetSteamID().m_SteamID;
    private bool Authority => localHarness || Me == sessionHost;
    private static bool Session => (bool)(Prop("SilksongMultiplayer.MpSession", "Active") ?? false);
    private bool Active => runtimeAllowed && loadingCoop && !quittingToMenu && Session;
    private static Type T(string name)
    { if (!types.TryGetValue(name, out var type)) types[name] = type = AccessTools.TypeByName(name) ?? throw new TypeLoadException(name); return type; }
    private static MemberInfo Member(Type type, string name)
    {
        if (!members.TryGetValue((type, name), out var member))
            members[(type, name)] = member = (MemberInfo?)type.GetProperty(name, Flags) ?? AccessTools.Field(type, name) ?? throw new MissingMemberException(type.FullName, name);
        return member;
    }
    private static object? Read(MemberInfo member, object? obj) => member is PropertyInfo property ? property.GetValue(obj) : ((FieldInfo)member).GetValue(obj);
    private static object? Prop(string type, string name) => Read(Member(T(type), name), null);
    private static object? Value(object obj, string name) => Read(Member(obj.GetType(), name), obj);
    private static void Set(object obj, string name, object? value)
    {
        var member = Member(obj.GetType(), name);
        if (member is PropertyInfo property) property.SetValue(obj, value); else ((FieldInfo)member).SetValue(obj, value);
    }
    private static MethodInfo Method(Type type, string name)
    { if (!methods.TryGetValue((type, name), out var method)) methods[(type, name)] = method = AccessTools.Method(type, name) ?? throw new MissingMethodException(type.FullName, name); return method; }
    private static object? Call(string type, string name, params object?[] args) => Method(T(type), name).Invoke(null, args);
    private static object? Controller => Prop("Godhome.ModeController", "Instance");
    private static string State => Controller == null ? "Off" : Value(Controller, "State")!.ToString()!;
    private static string Scene => GameManager.SilentInstance == null ? "" : GameManager.SilentInstance.GetSceneNameString();
    private static object? InvokeController(string name, params object?[] args) =>
        AccessTools.Method(T("Godhome.ModeController"), name, args.Select(a => a?.GetType() ?? typeof(string)).ToArray()).Invoke(Controller, args);
    private static object Api(string field) => Prop("SilksongMultiplayer.SilksongMultiplayerAPI", field)!;
    private static void ApiSet(string field, object value) => ((FieldInfo)Member(T("SilksongMultiplayer.SilksongMultiplayerAPI"), field)).SetValue(null, value);
    private static CSteamID Room => (CSteamID)Value(Api("RoomManager"), "currentRoomID")!;
    private static ulong Owner => RoomRoster.OwnerForSession(SteamMatchmaking.GetLobbyOwner(Room).m_SteamID, Me,
        Self.Active && (bool)Prop("SilksongMultiplayer.MpSession", "IsHost")!,
        (bool)Value(Api("RoomManager"), "enterRoom")!, Room.m_SteamID);
    private static ulong[] Members => RoomRoster.ForSession(
        ((List<CSteamID>)Call("SilksongMultiplayer.SilksongMultiplayerAPI", "GetRoomMembers")!).Select(p => p.m_SteamID).ToArray(),
        Me, Self.Active && Self.Authority && (bool)Prop("SilksongMultiplayer.MpSession", "IsHost")!,
        (bool)Value(Api("RoomManager"), "enterRoom")!, Room.m_SteamID);
    private void Awake()
    {
        Self = this;
        runtimeAllowed = Config.Bind("Development", "EnableExperimentalRuntime", false).Value;
        localHarness = Config.Bind("Development", "LocalFlowSimulation", false).Value;
        autoHarness = Config.Bind("Development", "AutoFlowSimulation", false).Value;
        simulationPlayers = Config.Bind("Development", "SimulationPlayers", 3, new ConfigDescription("Synthetic participants, used ONLY with LocalFlowSimulation=true.", new AcceptableValueRange<int>(1, PartyHealth.MaxPlayers)));
        coopRoot = Path.Combine(Paths.GameRootPath, "LoomCoopTestData");
        if (!runtimeAllowed) return;
        if (!File.Exists(Path.Combine(Paths.GameRootPath, ProfileMarker)))
        { runtimeAllowed = false; Logger.LogError("Test-profile marker missing. Runtime remains disabled."); return; }
        performanceLog = Config.Bind("Diagnostics", "PerformanceLog", true, "Log aggregate frame timing every 10 seconds; no per-frame disk writes.").Value;
        Logger.LogInfo("Frame settings preserved: target=" + Application.targetFrameRate + "; vsync=" + QualitySettings.vSyncCount);
        harmony = new Harmony(Id);
        try
        {
            Patch("SilksongMultiplayer.MpSaveStore", "get_Root", nameof(StoreRoot));
            Patch("SilksongMultiplayer.MpSaveStore", "CreateWorld", null, nameof(CreatedWorld));
            Patch("SilksongMultiplayer.MpSession", "Start", nameof(SessionStart));
            Patch("GameManager", "LoadGameFromUI", nameof(LoadGame), null, new[] { typeof(int), T("SaveGameData") });
            Patch("SilksongMultiplayer.MpSession", "WriteSave", nameof(AllowCharacterSave));
            Patch("SilksongMultiplayer.MpSession", "SaveCharacterFile", nameof(AllowCharacterSave));
            Patch("SilksongMultiplayer.MpSession", "End", nameof(SessionEnd));
            Patch("Godhome.GodhomePlugin", "get_Records", nameof(GetRecords));
            Patch("Godhome.ModeController", "CommitSingleWin", nameof(AllowOriginalRecord));
            Patch("Godhome.ModeController", "CountAttempt", nameof(AllowOriginalRecord));
            Patch("Godhome.ModeController", "StartFight", nameof(StartFight), null, new[] { T("Godhome.BossDef"), typeof(int), typeof(string) });
            Patch("Godhome.ModeController", "OnWin", nameof(Win), nameof(Won));
            Patch("Godhome.ModeController", "ReturnToLobby", nameof(ReturnLobby));
            Patch("Godhome.ModeController", "StartPantheon", nameof(StartRun));
            Patch("SilksongMultiplayer.NetworkDataReceiver", "ProcessPacket", nameof(Receive));
            Patch("SilksongMultiplayer.NetworkDataSender", "Broadcast", nameof(SendNative));
            Patch("SilksongMultiplayer.NetworkDataSender", "SendTo", nameof(SendNativeTo));
            Patch("SilksongMultiplayer.EnemyAvatar", "Update", nameof(EnemyUpdate));
            Patch("SilksongMultiplayer.EnemyAvatar", "ApplyHpMultiplier", nameof(ApplyNativeHpMultiplier));
            Patch("HealthManager", "AddHP", nameof(ScaleBossHealing), null, new[] { typeof(int), typeof(int) });
            Patch("HealthManager", "OnEnable", null, nameof(BossEnabled));
            Patch("GameManager", "PauseGameToggle", nameof(RealtimePause), null, new[] { typeof(bool) });
            Patch("GameManager", "SetPausedState", nameof(NativeWorldPause), null, new[] { typeof(bool) });
            Patch("InputHandler", "SetCursorVisible", nameof(RealtimeMenuCursor), null, new[] { typeof(bool) });
            Patch("Godhome.ModeController", "OnLobbyArrive", null, nameof(QueueLobbyRecovery));
            Patch("GameManager", "ReturnToMainMenu", nameof(PrepareMenuQuit), null,
                new[] { typeof(bool), typeof(Action<bool>), typeof(bool), typeof(bool) });
            Patch("Godhome.ModeController", "Update", nameof(AllowControllerDuringQuit));
            Patch("Godhome.ModeController", "OnUnitySceneLoaded", nameof(AllowSceneDuringQuit));
            Patch("SilksongMultiplayer.StuckDiagnostics", "Update", nameof(StuckDiagnostic));
            quietCombatLogs = Config.Bind("Diagnostics", "QuietRepetitiveCombatLogs", true, "Suppress known repetitive XvX informational hit/FSM messages only; warnings and errors remain enabled.").Value;
            Patch("UnityEngine.Debug", "Log", nameof(CombatLog), null, new[] { typeof(object) });
            var takeDamage = AccessTools.Method(T("HealthManager"), "TakeDamage");
            harmony.Patch(takeDamage, new HarmonyMethod(typeof(Bridge), nameof(EnemyDamage)) { priority = Priority.First },
                new HarmonyMethod(typeof(Bridge), nameof(EnemyDamagePresented)),
                new HarmonyMethod(typeof(Bridge), nameof(KeepClientPresentation)));
            PatchOwnHitFeedback();
            PatchDancerDecisions();
            Patch("HutongGames.PlayMaker.Actions.ReceivedDamageBase", "Hit", nameof(EffigyDamage), null, new[] { typeof(HitInstance) });
            Patch("HutongGames.PlayMaker.Actions.RandomFloatEither", "OnEnter", nameof(EffigyCurve));
            PatchCageDecisions();
            PatchMother();
            PatchPhaseHealth();
            PatchRoomSettings(); PatchRequestAndStats(); PatchDeathAndEffects(); PatchLocalWardrobe();
            Patch("SilkSnare","OnGroundTriggerEntered",nameof(SnareEnemyOnly));
            Patch("SilksongMultiplayer.Patch_ChaseObjectGround", "Prefix", nameof(AllowDistanceRedirect));
            Patch("HutongGames.PlayMaker.Actions.GetHeroCStateEvent", "OnEnter", nameof(ConchTeamDeathCheck));
            Patch("HutongGames.PlayMaker.Actions.ApplyMusicCue", "OnEnter", nameof(NativeAudioAction));
            Patch("HutongGames.PlayMaker.Actions.TransitionToAudioSnapshot", "OnEnter", nameof(NativeAudioAction));
            Patch("AmbientSway", "OnUpdate", nameof(AllowGeometrySway));
            Patch("tk2dSpriteAnimator", "UpdateAnimation", nameof(AllowGeometryAnimation), null, new[] { typeof(float) });
            PatchRuns();
            PatchCocoonChat();
            PatchLostLace();
            Patch("Godhome.ModeController", "BeginBoss", nameof(ResumeRunStage));
            PatchGodhomeCompat();
            Patch("SilksongMultiplayer.MultiplayerMenu", "Build", null, nameof(AddSanctumWorldButton));
            _ = Member(T("SilksongMultiplayer.MultiplayerMenu"), "worldButtons");
            _ = Method(T("SilksongMultiplayer.MultiplayerMenu"), "AskName");
            Patch("HealthManager", "Hit", nameof(AllowRemoteCocoonHit), null, new[] { typeof(HitInstance) });
            Patch("SilksongMultiplayer.Dummy", "Hit", nameof(AllowRemoteCocoonHit), null, new[] { typeof(HitInstance) });
            Patch("SilksongMultiplayer.NetworkDataSender", "PlayerKnockDown", null, nameof(NoteKnockdown));
            Patch("HeroController", "FixedUpdate", nameof(CocoonPhysics));
            Patch("HealthManager", "Die", null, nameof(BossDied), new[] { typeof(float?), T("AttackTypes"), T("NailElements"), typeof(GameObject), typeof(bool), typeof(float), typeof(bool), typeof(bool) });
            Patch("HutongGames.PlayMaker.Fsm", "SwitchState", nameof(SwitchBossState), null, new[] { T("HutongGames.PlayMaker.FsmState") });
            Patch("HutongGames.PlayMaker.Fsm", "Update", nameof(LoadingFsmTick));
            Patch("HutongGames.PlayMaker.Fsm", "FixedUpdate", nameof(LoadingFsmTick));
            Patch("HutongGames.PlayMaker.Fsm", "LateUpdate", nameof(LoadingFsmTick));
            Patch("SilksongMultiplayer.SilksongMultiplayerAPI", "ExecuteTeamWipe", nameof(TeamWipe));
            Patch("SilksongMultiplayer.ControlRescue", "Tick", nameof(AllowControlRescue));
            Patch("SilksongMultiplayer.ControlRescue", "Manual", nameof(AllowControlRescue));
            VerifyIntroBindings();
            // Fail at startup rather than discovering a changed PlayMaker field
            // inside its non-yielding state-change loop.
            _ = Member(T("HutongGames.PlayMaker.Fsm"), "switchToState");
            runHitRegression = Config.Bind("Diagnostics", "RunHitPresentationRegression", false, "Run native TakeDamage presentation checks on a temporary target after entering the lobby. Development only.").Value;
            runMenuRegression = Config.Bind("Diagnostics", "RunRealtimeMenuRegression", false, "Run bounded native menu open/close checks in a solo lobby; no combat or records are modified.").Value;
            if (Config.Bind("Diagnostics", "RunFsmTransitionRegression", false, "Run bounded, ownerless PlayMaker transition regression at startup; no gameplay or network state is used.").Value)
            {
                RunFsmTransitionRegression();
                RunIntroEventRegression();
                RunLoadingFreezeRegression();
                RunNativeSceneRegression();
                RunRoomHpRegression();
                RunPhaseHealthRegression();
                RunCocoonRegression();
                RunLostLaceRegression();
                RunSanctumButtonRegression();
            }
            Logger.LogInfo("Loom Coop " + Version + " active in independent test profile; participants=dynamic(1-200); simulation=" + localHarness);
        }
        catch (Exception e)
        { harmony.UnpatchSelf(); RestoreNativeKnockPatch(); runtimeAllowed = false; Logger.LogError(e); }
    }
    private void Patch(string type, string name, string? prefix = null, string? postfix = null, Type[]? args = null)
    {
        var target = AccessTools.Method(T(type), name, args) ?? throw new MissingMethodException(type, name);
        var pre = prefix == null ? null : new HarmonyMethod(typeof(Bridge), prefix) { priority = Priority.First };
        harmony.Patch(target, pre, postfix == null ? null : new HarmonyMethod(typeof(Bridge), postfix));
    }
    private static bool StoreRoot(ref string __result)
    { __result = Path.Combine(Self.coopRoot, "XvX", Me.ToString()); return false; }
    private static void CreatedWorld(object __result)
    {
        if (!Self.newCoop) return;
        ((JObject)Value(__result, "PlayerData")!)["bossRushMode"] = true;
        Set(__result, "Origin", Marker); Set(__result, "Name", "[联机圣所] " + Value(__result, "Name"));
        AccessTools.Method(T("SilksongMultiplayer.MpSaveStore"), "Save", new[] { typeof(MpWorld) }).Invoke(null, new[] { __result });
    }
    private static void SessionStart(object[] __args)
    {
        Self.quittingToMenu = false;
        Self.ResetPresence(); Self.lobbyRecoveryPending=false; Self.bossRequests.Clear(); Self.selectedBossRequest=0;
        Self.ResetRound();
        Self.loadingCoop = ((JObject)__args[2]).Value<bool?>("bossRushMode") == true;
        Self.worldKey = (string)__args[5];
        Self.sessionHost = __args[1] != null ? Me : Owner;
        Self.recordStore = null; Self.runRecordStore = null;
        Self.peers.Clear();
        Self.sessionToken = Guid.NewGuid().ToString("N"); Self.nextHello = 0;
        if (!Self.loadingCoop) return;
        if (!Guid.TryParseExact(Self.worldKey, "N", out _)) throw new InvalidDataException("Unsupported world identity");
        Self.recordStore = new WorldRecordStore(Path.Combine(Self.coopRoot, "records", Self.sessionHost.ToString()), Self.worldKey);
        Self.runRecordStore = new RunRecordStore(Path.Combine(Self.coopRoot, "records", Self.sessionHost.ToString()), Self.worldKey);
        Self.RebuildRecords();
    }
    private static void LoadGame(object[] __args)
    {
        Self.quittingToMenu = false;
        if (!Self.loadingCoop) return;
        Call("Godhome.GodhomeSave", "SetupNew", Value(__args[1], "playerData"));
        var plugin = Prop("Godhome.GodhomePlugin", "Instance")!;
        Self.oldRecords = Value(plugin, "SaveData"); Set(plugin, "SaveData", Self.retainedRecords);
    }
    private static bool GetRecords(ref object __result)
    { if (!Self.Active || Self.retainedRecords == null) return true; __result = Self.retainedRecords; return false; }
    private static bool AllowCharacterSave() => !Self.Active;
    private static bool AllowOriginalRecord() => !Self.Active;
    private static void SessionEnd()
    {
        Self.ClearRealtimeMenu();
        Self.ReleaseArena();
        if (Self.loadingCoop && Self.oldRecords != null) Set(Prop("Godhome.GodhomePlugin", "Instance")!, "SaveData", Self.oldRecords);
        Self.CloseCocoonChat();
        Self.loadingCoop = false; Self.recordStore = null; Self.runRecordStore = null; Self.retainedRecords = null; Self.ResetRound(); Self.ResetPresence(); Self.lobbyRecoveryPending=false; Self.bossRequests.Clear(); Self.selectedBossRequest=0;
    }
    private void RebuildRecords()
    {
        if (recordStore == null) return;
        var json = new JObject { ["Version"] = 1, ["Bosses"] = JObject.FromObject(recordStore.Data.Bosses),
            ["Pantheons"] = runRecordStore == null ? new JObject() : JObject.FromObject(runRecordStore.Data.Pantheons) };
        retainedRecords = json.ToObject(T("Godhome.GodhomeSaveData"));
    }
    private void PublishRecords()
    {
        if (recordStore == null || !Authority) return;
        Send(new JObject { ["kind"] = "records", ["data"] = JObject.FromObject(recordStore.Snapshot()),
            ["runData"] = runRecordStore == null ? null : JObject.FromObject(runRecordStore.Snapshot()) });
    }
    private void Applying(Action action) { applying = true; try { action(); } finally { applying = false; } }
    private void Update()
    {
        TickRealtimeMenu();
        TickPerformance();
        if (!Active) return;
        try
        {
            TickBossRequests(); TickLobbyRecovery(); TickProtocol(); TickPlayerPresence(); TickRunProtocol(); TickBossSync(); TickLostLaceAudit(); TickNativeScene(); TickNativeBossFlow(); TickEffigy(); TickNativeAudio(); TickArenaGeometry(); TickMother(); TickPhantomGuard(); TickDancerDecisions(); TickCloverVisibility(); TickIntro(); TickArenaDiagnostics(); TickHarness(); TickHitRegression(); TickMenuRegression();
            if (Time.unscaledTime >= nextDiagnostic)
            {
                nextDiagnostic = Time.unscaledTime + 10;
                Logger.LogInfo("Coop mode=" + mode + " state=" + State + " scene=" + Scene + " records=" + recordStore?.Data.Revision);
            }
        }
        catch (Exception e) { Logger.LogError(e); if (Authority) Abort("适配执行出错，已取消本场"); else status = "适配出错，请退出测试房间"; }
    }
    private void OnDestroy()
    {
        CloseCocoonChat(); ClearRealtimeMenu(); ReleaseIntro(); ReleaseArena(); ClearArenaGeometry(); ClearEffigy(); ClearCloverVisibility(); ClearMother(); ResetPresence(); harmony?.UnpatchSelf(); RestoreNativeKnockPatch();
    }
}
