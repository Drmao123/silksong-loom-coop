using System;
using System.Diagnostics;
using HutongGames.PlayMaker;

namespace LoomCoop;

public sealed partial class Bridge
{
    private void RunRoomHpRegression()
    {
        float original = RoomBossBonus;
        try
        {
            ApiSet("BossHPmultiplier", 0.25f);
            float before = RoomBossScale(2);
            ApiSet("BossHPmultiplier", 15f);
            if (before != 1.25f || RoomBossScale(2) != 16 || RoomBossScale(3) != 31 || RoomBossScale(1) != 1)
                throw new InvalidOperationException("Native F1 room HP reader ignored the selected value");
            Logger.LogInfo("ROOM HP REGRESSION native F1 field reader: PASS; bonus0.25->twoPlayers1.25; bonus15->twoPlayers16/threePlayers31; originalSettingRestored=True; no room/save/health modified");
        }
        finally { ApiSet("BossHPmultiplier", original); }
    }
    private Fsm? nativeSceneProbe;
    private void RunNativeSceneRegression()
    {
        var fsm = new Fsm { Owner = this, Name = "LoomCoop isolated scene-authority regression" };
        var roar = new LandActionProbe(); var cleanup = new LandActionProbe(); var story = new LandActionProbe();
        var old = new FsmState(fsm) { Name = "Intro Roar", Actions = new FsmStateAction[] { roar } };
        var next = new FsmState(fsm) { Name = "Intro Roar End", Actions = new FsmStateAction[] { cleanup } };
        var unwanted = new FsmState(fsm) { Name = "Story", Actions = new FsmStateAction[] { story } };
        old.Transitions = Array.Empty<FsmTransition>(); unwanted.Transitions = Array.Empty<FsmTransition>();
        next.Transitions = new[] { new FsmTransition { FsmEvent = FsmEvent.GetFsmEvent("FINISHED"), ToState = unwanted.Name, ToFsmState = unwanted } };
        fsm.States = new[] { old, next, unwanted }; fsm.GlobalTransitions = Array.Empty<FsmTransition>();
        Set(fsm, "Started", true); fsm.SetState(old.Name);
        nativeSceneProbe = fsm;
        try
        {
            nativeSceneApplying = fsm; nativeSceneEntry = next.Name; nativeSceneEntryPending = true;
            fsm.SetState(next.Name);
            nativeSceneApplying = null;
            fsm.Event("FINISHED");
            if (fsm.ActiveStateName != next.Name || fsm.IsSwitchingState || roar.Exits != 1 || cleanup.Enters != 1 || story.Enters != 0)
                throw new InvalidOperationException("Authoritative scene transition replayed an entry or leaked a local story exit");
            Logger.LogInfo("NATIVE SCENE REGRESSION actual PlayMaker: PASS; previousRoarExit=1; cleanupEnter=1; unauthorizedStoryEnter=0; pending=False; no hero/music/scene flags changed");
        }
        finally { nativeSceneProbe = null; nativeSceneApplying = null; nativeSceneEntry = ""; nativeSceneEntryPending = false; }
    }
    private sealed class LandActionProbe : FsmStateAction
    {
        public int Enters, Exits;
        public override void OnEnter() { Enters++; }
        public override void OnExit() { Exits++; }
    }
    private void RunIntroEventRegression()
    {
        // Actual PlayMaker event dispatch, but no game flags, hero, scene or
        // network. The adapter component is just the FSM's required owner.
        var fsm = new Fsm { Owner = this, Name = "LoomCoop isolated LAND regression" };
        var held = new LandActionProbe(); var cleanup = new LandActionProbe();
        var shoot = new FsmState(fsm) { Name = "Shoot Down", Actions = new FsmStateAction[] { held } };
        var land = new FsmState(fsm) { Name = "Intro Land", Actions = new FsmStateAction[] { cleanup } };
        var transition = new FsmTransition { FsmEvent = FsmEvent.GetFsmEvent("LAND"), ToState = land.Name, ToFsmState = land };
        shoot.Transitions = new[] { transition }; land.Transitions = Array.Empty<FsmTransition>();
        fsm.States = new[] { shoot, land }; fsm.GlobalTransitions = Array.Empty<FsmTransition>();
        Set(fsm, "Started", true);
        fsm.SetState(shoot.Name);
        fsm.Event("LAND");
        if (fsm.ActiveStateName != land.Name || held.Exits != 1 || cleanup.Enters != 1 || fsm.IsSwitchingState)
            throw new InvalidOperationException("LAND did not exit the waiting state and enter cleanup exactly once");
        fsm.Event("LAND");
        if (held.Exits != 1 || cleanup.Enters != 1) throw new InvalidOperationException("Duplicate LAND replayed cleanup");
        Logger.LogInfo("INTRO REGRESSION actual PlayMaker LAND: PASS; oldLockExit=1; nativeCleanupEnter=1; duplicateIgnored=True; no hero/game flags changed");
    }
    private object? transitionProbe;
    private bool probeOldBehavior;
    private int probeCalls;
    private bool ProbeTransition(object fsm)
    {
        probeCalls++;
        // Reproduce the old skip-only behavior for at most three iterations.
        // The fourth call always clears it, so this diagnostic cannot hang.
        if (probeOldBehavior && probeCalls < 4) return false;
        return RejectLocalTransition(fsm);
    }
    private void RunFsmTransitionRegression()
    {
        var fsmType = T("HutongGames.PlayMaker.Fsm");
        var stateType = T("HutongGames.PlayMaker.FsmState");
        var timer = Stopwatch.StartNew();
        try
        {
            foreach (bool old in new[] { true, false })
            {
                // No GameObject, action, owner, scene, or Steam participant.
                object fsm = Activator.CreateInstance(fsmType)!;
                Set(fsm, "activeStateName", "");
                Set(fsm, "States", Array.CreateInstance(stateType, 0));
                object state = Activator.CreateInstance(stateType, new[] { fsm })!;
                transitionProbe = fsm; probeOldBehavior = old; probeCalls = 0;
                Set(fsm, "switchToState", state);
                Method(fsmType, "UpdateStateChanges").Invoke(fsm, null);
                int expected = old ? 4 : 1;
                if (probeCalls != expected || (bool)Value(fsm, "IsSwitchingState")! || Value(fsm, "ActiveState") != null)
                    throw new InvalidOperationException("PlayMaker transition regression failed; old=" + old + "; calls=" + probeCalls);
                Logger.LogInfo("FSM REGRESSION " + (old ? "bounded-old-loop" : "fixed-client-rejection")
                    + ": PASS; calls=" + probeCalls + "; pending=False; activeStateUnchanged=True");
            }
            Logger.LogInfo("FSM REGRESSION actual PlayMaker UpdateStateChanges completed in " + timer.ElapsedMilliseconds + " ms; no scene or network used");
        }
        finally { transitionProbe = null; probeOldBehavior = false; probeCalls = 0; }
    }
}
