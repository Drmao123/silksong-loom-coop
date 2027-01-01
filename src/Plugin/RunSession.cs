using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private sealed class CoopRunSession
    {
        public string Id = "", Pantheon = "";
        public string[] Bosses = Array.Empty<string>();
        // Players is the original party and identifies the run. Active is who
        // is still in it; the difference may rejoin at a later fight stage.
        public ulong[] Players = Array.Empty<ulong>(), Active = Array.Empty<ulong>();
        public readonly Dictionary<ulong, int> RejoinFailures = new();
        public int Bindings;
        public float HealthScale;
        public object Definition = null!;
        public RunBarrier? Barrier;
        public bool ContinueRequested, Finalizing, RestReady;
        public float NextWonAck, WonUntil, EarliestAdvance;
        public readonly RunBattleClock Clock = new();
        public float Elapsed => Clock.Seconds;
    }
    private CoopRunSession? coopRun;
    private RunRecordStore? runRecordStore;
    private static object? NativeRun => Controller == null ? null : Value(Controller, "Run");
    private static object? RunCall(string method, params object?[] args) => Method(T("Godhome.ModeController"), method).Invoke(Controller, args);
    private bool RunRest => coopRun != null && command?.Value<bool>("runRest") == true;
    private int RunIndex => command?.Value<int>("runIndex") ?? 0;
    private void PatchRuns()
    {
        Patch("Godhome.ModeController", "ContinueRun", nameof(DeferRunAdvance));
        Patch("Godhome.ModeController", "LeaveRest", nameof(DeferRestAdvance));
        Patch("Godhome.GodhomeSaveData", "Pantheon", nameof(ScratchRunRecord));
        harmony.Patch(AccessTools.Method(typeof(GameManager), "BeginSceneTransition", new[] { typeof(GameManager.SceneLoadInfo) }),
            prefix: new HarmonyMethod(typeof(Bridge), nameof(RestTransition)) { priority = Priority.First, before = new[] { "local.silksong.godhome" } });
    }
    private static bool StartRun(object[] __args)
    {
        if (!Self.Active || Self.applying) return true;
        try { Self.PrepareRun(__args[0], Convert.ToInt32(__args[1])); }
        catch (Exception e)
        {
            Self.Logger.LogError(e);
            if (Self.Round) Self.Abort("连战初始化失败，已取消本轮");
            else { Self.ResetRound(); Self.status = "连战初始化失败，请保留日志"; }
        }
        return false;
    }
    private static bool DeferRunAdvance()
    {
        if (!Self.Active || Self.coopRun == null || Self.applying) return true;
        Self.coopRun.ContinueRequested = true; return false;
    }
    private static bool DeferRestAdvance()
    {
        if (!Self.Active || Self.coopRun == null || Self.applying) return true;
        Self.RequestRestReady(); return false;
    }
    private static bool RestTransition(GameManager __instance)
    {
        if (!Self.Active || Self.coopRun == null || Self.applying || State != "Rest") return true;
        Self.RequestRestReady();
        // A native TransitionPoint may relinquish before requesting the scene.
        // Release that normal control flag, never another plugin's blockers.
        if (!__instance.IsInSceneTransition && __instance.GameState == GlobalEnums.GameState.PLAYING)
            HeroController.SilentInstance?.RegainControl();
        return false;
    }
    private static bool ScratchRunRecord(string __0, ref object __result)
    {
        if (!Self.Active || Self.coopRun == null) return true;
        // Native FinishRun/FailRun may build their UI result, but only the host's
        // durable all-stage receipt may mutate the projected world statistics.
        var stats = Self.runRecordStore != null && Self.runRecordStore.Data.Pantheons.TryGetValue(__0, out var existing) ? existing : new RunStatistics();
        __result = JObject.FromObject(stats).ToObject(T("Godhome.PantheonRecord"))!; return false;
    }
    private void PrepareRun(object definition, int bindings)
    {
        if (!Authority) { status = "请由房主选择连战门"; return; }
        if (mode != Phase.Lobby || State != "Lobby" || coopRun != null) return;
        if ((bool)Value(AccessTools.Field(T("Godhome.GodhomeConfig"), "Hk1Enabled").GetValue(null), "Value")!)
        { status = "联机连战目前使用织忆圣所原大厅，请关闭前作神居实验选项"; return; }
        var bosses = ((IEnumerable)Value(definition, "Bosses")!).Cast<object>().ToArray();
        ulong[] players = localHarness ? Enumerable.Range(0, simulationPlayers.Value).Select(i => Me + (ulong)i).ToArray() : Members;
        if (!PartyHealth.ValidRoster(players, sessionHost) || bindings < 0 || bindings > 15 || bosses.Length == 0
            || bosses.Any(b => !(bool)Value(b, "ArenaReady")!)) { status = "连战数据或参战人数无效"; return; }
        if (!(bool)RunCall("PantheonUnlocked", definition)!) { status = "这扇连战门尚未解锁"; return; }
        if (!localHarness && players.Any(p => p != Me && (!peers.TryGetValue(p, out var peer) || Time.unscaledTime - peer.Seen > 15
            || peer.Signature != Signature || peer.State != "Lobby" || peer.Phase != "Lobby")))
        { status = "请等当前1～200名队员都进入同版本大厅"; return; }
        float scale;
        try { scale = RoomBossScale(players.Length); }
        catch (ArgumentException) { status = "房间 Boss 血量加成无效，应为 0～2000%"; return; }
        string id = Guid.NewGuid().ToString("N");
        coopRun = new CoopRunSession { Id = id, Pantheon = (string)Value(definition, "Id")!, Definition = definition,
            Bosses = bosses.Select(b => (string)Value(b, "Id")!).ToArray(), Players = players, Active = players, Bindings = bindings, HealthScale = scale,
            Barrier = new RunBarrier(id, players, bosses.Length) };
        PrepareRunRound(0, "Lobby", false);
    }
    private JObject RunDescriptor()
    {
        var run = coopRun!;
        return new JObject { ["id"] = run.Id, ["pantheon"] = run.Pantheon, ["bosses"] = JArray.FromObject(run.Bosses),
            ["players"] = JArray.FromObject(run.Players) };
    }
    private bool AcceptRunDescriptor(JObject p, ulong[] players, string origin, bool rejoin)
    {
        if (p["run"] is not JObject info) return coopRun == null && !rejoin;
        string id = info.Value<string>("id") ?? "", pantheon = info.Value<string>("pantheon") ?? "";
        if (!Guid.TryParseExact(id, "N", out _) || info["bosses"] is not JArray list || list.Count < 1 || list.Count > 128
            || info["players"] is not JArray party || party.Count > PartyHealth.MaxPlayers
            || p["rejoin"] is not JArray returning || returning.Count > PartyHealth.MaxPlayers) return false;
        var definition = Call("Godhome.PantheonCatalog", "Find", pantheon);
        if (definition == null) return false;
        string[] expected = ((IEnumerable)Value(definition, "Bosses")!).Cast<object>().Select(b => (string)Value(b, "Id")!).ToArray();
        string[] incoming = list.ToObject<string[]>()!;
        ulong[] original = party.ToObject<ulong[]>()!;
        int index = p.Value<int>("runIndex");
        if (!expected.SequenceEqual(incoming) || index < 0 || index >= expected.Length || p.Value<string>("boss") != expected[index]
            || !RunRejoin.ValidStage(original, players, returning.ToObject<ulong[]>()!, sessionHost, index, p.Value<bool>("runRest"))) return false;
        if (coopRun == null)
        {
            if (origin != "Lobby" || rejoin != index > 0 || p.Value<bool>("runRest")) return false;
            coopRun = new CoopRunSession { Id = id, Pantheon = pantheon, Bosses = expected, Definition = definition,
                Players = original, Bindings = p.Value<int>("bindings"), HealthScale = p.Value<float>("healthScale") };
        }
        else if (rejoin || coopRun.Id != id || coopRun.Pantheon != pantheon || !coopRun.Players.SequenceEqual(original)
            || coopRun.Bindings != p.Value<int>("bindings")) return false;
        if (origin == "Won" && (NativeRun == null || Convert.ToInt32(Value(NativeRun, "Index")) + 1 != index)) return false;
        if (origin == "Rest" && (NativeRun == null || Convert.ToInt32(Value(NativeRun, "Index")) != index || p.Value<bool>("runRest"))) return false;
        if (origin != State) return false;
        coopRun.HealthScale = p.Value<float>("healthScale"); coopRun.Active = players;
        return true;
    }
    private void PrepareRunRound(int index, string origin, bool rest)
    {
        var run = coopRun!;
        ulong[] returning = ReadmitPlayers(index, rest);
        // The roster is fixed for one stage. Party size and a host setting saved
        // during the preceding fight/rest are snapshotted at its loading barrier.
        run.HealthScale = RoomBossScale(run.Active.Length);
        NormalizeRunCocoon();
        ResetRound(true);
        roster = run.Active.ToArray(); challenge = new Challenge(roster, roster.Length); rejoining.UnionWith(returning);
        foreach (ulong player in roster.Where(p => p != Me)) if (peers.TryGetValue(player, out var peer)) roundSessions[player] = peer.Token;
        attempt = challenge.Prepare(); mode = Phase.Preparing;
        var boss = Call("Godhome.BossCatalog", "Find", run.Bosses[index])!;
        arenaScene = rest ? (string)Prop("Godhome.PantheonCatalog", "RestScene")! : (string)Value(boss, "EntryScene")!;
        command = new JObject { ["kind"] = "prepare", ["boss"] = run.Bosses[index], ["tier"] = 0, ["statue"] = null,
            ["scene"] = arenaScene, ["signature"] = Signature, ["players"] = JArray.FromObject(roster), ["bindings"] = run.Bindings,
            ["healthScale"] = run.HealthScale, ["healthBonus"] = RoomBossBonus, ["origin"] = origin, ["run"] = RunDescriptor(), ["runIndex"] = index, ["runRest"] = rest,
            ["rejoin"] = JArray.FromObject(returning) };
        run.ContinueRequested = run.RestReady = false; run.NextWonAck = 0; run.WonUntil = run.EarliestAdvance = 0;
        deadline = Time.unscaledTime + 90; rejoinDeadline = Time.unscaledTime + 20; Send(command);
        status = rest ? "等待队友进入休息点" : "连战：等待全员进入第" + (index + 1) + "场";
        if (challenge.Ready(Me, attempt)) StartLoading();
        if (localHarness) foreach (ulong player in roster.Where(p => p != Me)) if (challenge.Ready(player, attempt)) StartLoading();
    }
    private void EnterRunArena()
    {
        var run = coopRun!; string origin = command!.Value<string>("origin")!;
        Applying(() =>
        {
            if (origin == "Lobby")
            {
                resumeStage = RunIndex; // zero for a normal start; see ResumeRunStage
                try { RunCall("StartPantheon", run.Definition, Enum.ToObject(T("Godhome.Binding"), run.Bindings), null, false); }
                finally { resumeStage = 0; }
            }
            else if (origin == "Won") RunCall("ContinueRun", (object?)null);
            else if (origin == "Rest") RunCall("LeaveRest", (object?)null);
        });
    }
    private bool ReleaseRunRest()
    {
        if (!RunRest) return false;
        if (!goReceived || State != "Rest" || Scene != arenaScene) return true;
        mode = Phase.Rest; ReleaseIntro(); ReleaseArena();
        status = "连战休息点：补给后各自点击准备继续，等全员到齐";
        return true;
    }
    private void RequestRestReady()
    {
        if (coopRun == null || mode != Phase.Rest || State != "Rest") return;
        coopRun.RestReady = true;
        if (Authority) coopRun.Barrier?.RestReady(Me);
        else Send(new JObject { ["kind"] = "run-rest-ready", ["runId"] = coopRun.Id });
        status = "已准备，等待本轮所有队员继续";
    }
}
