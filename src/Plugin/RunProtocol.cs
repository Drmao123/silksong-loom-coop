using System;
using System.Linq;
using GlobalEnums;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private void NormalizeRunCocoon()
    {
        var hero = HeroController.SilentInstance;
        if (hero != null && !hero.cState.dead && (bool)Api("KnockedDown"))
        {
            Call("SilksongMultiplayer.BossRevives", "StandUp");
            hero.RefillSilkToMaxSilent();
        }
    }
    private bool RestArrivalReady()
    {
        var gm = GameManager.SilentInstance; var hero = HeroController.SilentInstance;
        if (State != "Rest" || Scene != arenaScene || gm == null || gm.IsInSceneTransition || gm.GameState != GameState.PLAYING
            || hero == null || !hero.isHeroInPosition || hero.cState.dead) return false;
        NormalizeRunCocoon(); return true;
    }
    private void StartRunStageRecord()
    {
        var run = coopRun!;
        if (NativeRun == null || Convert.ToInt32(Value(NativeRun, "Index")) != RunIndex)
            throw new InvalidOperationException("Native run stage mismatch at load barrier");
        Set(NativeRun, "Elapsed", run.Elapsed);
        if (!runRecordStore!.Data.Receipts.ContainsKey(run.Id))
            runRecordStore.Begin(run.Id, run.Pantheon, run.Bosses, run.Players, run.Bindings, localHarness);
        if (run.Barrier?.StartStage(RunIndex, attempt) != true) throw new InvalidOperationException("Run stage barrier rejected the new attempt");
    }
    private bool HandleRunMessage(JObject p, ulong sender)
    {
        string kind = p.Value<string>("kind") ?? "";
        if (kind != "run-won" && kind != "run-rest-ready" && kind != "run-finish") return false;
        if (coopRun == null || p.Value<string>("runId") != coopRun.Id) return true;
        if (kind == "run-won" && Authority && mode == Phase.Fighting && State == "Won")
            coopRun.Barrier?.Won(sender, attempt, p.Value<bool>("damaged"), p.Value<bool>("assisted"));
        else if (kind == "run-rest-ready" && Authority && mode == Phase.Rest && State == "Rest")
            coopRun.Barrier?.RestReady(sender);
        else if (kind == "run-finish" && !Authority && sender == sessionHost && mode == Phase.Fighting && State == "Won")
        {
            float seconds = p.Value<float>("seconds");
            if (!float.IsNaN(seconds) && !float.IsInfinity(seconds) && seconds >= 0) FinishNativeRunReturn(seconds, p.Value<bool>("damaged"), p.Value<bool>("assisted"));
        }
        return true;
    }
    private void TickRunProtocol()
    {
        var run = coopRun;
        if (run == null || run.Finalizing || !Round) return;
        if (Authority && mode == Phase.Fighting && (State == "Fight" || State == "Won") && NativeRun != null)
        {
            // Loading barriers and rest time are not fighting time. Use the
            // native capped battle-clock delta only after this stage's go.
            run.Clock.Tick(Convert.ToSingle(Prop("Godhome.ModeController", "SteadyDelta")), goReceived, State == "Fight");
            Set(NativeRun, "Elapsed", run.Elapsed);
        }
        if (mode == Phase.Fighting && State == "Won" && wonAnnounced && NativeRun != null)
        {
            if (run.WonUntil == 0) { run.WonUntil = Time.unscaledTime + 90; run.EarliestAdvance = Time.unscaledTime + 3; }
            if (Time.unscaledTime >= run.NextWonAck)
            {
                run.NextWonAck = Time.unscaledTime + 0.5f;
                bool damaged = (bool)Value(NativeRun, "Damaged")!;
                bool assisted = localHarness || (bool)Value(NativeRun, "Assisted")! || (bool)Value(Controller!, "fightAssisted")!;
                if (Authority)
                {
                    run.Barrier?.Won(Me, attempt, damaged, assisted);
                    if (localHarness) foreach (ulong player in roster.Where(p => p != Me)) run.Barrier?.Won(player, attempt, damaged, true);
                }
                else Send(new JObject { ["kind"] = "run-won", ["runId"] = run.Id, ["damaged"] = damaged, ["assisted"] = assisted });
            }
            if (Authority && run.ContinueRequested && run.Barrier?.AllWon == true && Time.unscaledTime >= run.EarliestAdvance)
            {
                int completedIndex = RunIndex;
                if (!runRecordStore!.Stage(run.Id, completedIndex, attempt, run.Barrier.Damaged, run.Barrier.Assisted)
                    || !run.Barrier.SealStage()) throw new InvalidOperationException("Run stage could not commit exactly once");
                if (run.Barrier.Completed == run.Bosses.Length)
                {
                    float seconds = run.Elapsed;
                    runRecordStore.Clear(run.Id, seconds, run.Barrier.Damaged, run.Barrier.Assisted);
                    RebuildRecords(); PublishRecords();
                    Send(new JObject { ["kind"] = "run-finish", ["runId"] = run.Id, ["seconds"] = seconds,
                        ["damaged"] = run.Barrier.Damaged, ["assisted"] = run.Barrier.Assisted });
                    FinishNativeRunReturn(seconds, run.Barrier.Damaged, run.Barrier.Assisted);
                }
                else
                {
                    bool rest = (bool)Method(run.Definition.GetType(), "RestAfter").Invoke(run.Definition, new object[] { completedIndex })!;
                    PrepareRunRound(run.Barrier.Completed, "Won", rest);
                }
            }
            else if (Authority && Time.unscaledTime > run.WonUntil)
            {
                ulong[] missing = run.Barrier?.MissingWon ?? Array.Empty<ulong>();
                if (missing.Length == 0 || missing.Contains(Me)) Abort("连战判胜确认超时，已取消本轮");
                else LosePlayers(missing, "队友判胜确认超时");
            }
        }
        else if (mode == Phase.Rest && State == "Rest")
        {
            if (localHarness && Authority && run.RestReady) foreach (ulong player in roster) run.Barrier?.RestReady(player);
            if (Authority && run.Barrier?.AllRestReady == true) PrepareRunRound(run.Barrier.Completed, "Rest", false);
        }
    }
    private void FinishNativeRunReturn(float seconds, bool damaged, bool assisted)
    {
        var run = coopRun!;
        if (run.Finalizing) return;
        run.Finalizing = true;
        if (NativeRun != null)
        {
            Set(NativeRun, "Elapsed", seconds); Set(NativeRun, "Damaged", damaged); Set(NativeRun, "Assisted", assisted);
        }
        if (Authority) { challenge?.Finish(attempt, true); if (challenge?.Phase != Phase.Returning) challenge?.Abort(); }
        mode = Phase.Returning; returnStarted = true; deadline = Time.unscaledTime + 90;
        ReleaseIntro(); ReleaseArena();
        Applying(() => RunCall("ContinueRun", (object?)null));
        Logger.LogInfo("RUN FINISH authoritative full sequence; run=" + run.Id + "; seconds=" + seconds + "; assisted=" + assisted);
    }
}
