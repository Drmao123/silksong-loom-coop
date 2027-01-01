using System;
using HutongGames.PlayMaker;

namespace LoomCoop;

public sealed partial class Bridge
{
    private Fsm? loadingTickProbe;
    private bool loadingProbeHeld;
    private sealed class LoadingActionProbe : FsmStateAction
    {
        public int Enters, Updates, FixedUpdates, LateUpdates;
        public override void OnEnter() { Enters++; }
        public override void OnUpdate() { Updates++; }
        public override void OnFixedUpdate() { FixedUpdates++; }
        public override void OnLateUpdate() { LateUpdates++; }
    }
    private void RunLoadingFreezeRegression()
    {
        // Actual PlayMaker calls, isolated from scenes, heroes and networking.
        // The adapter remains enabled; no OnDisable/Stop/restart is involved.
        var fsm = new Fsm { Owner = this, Name = "LoomCoop loading tick regression" };
        var probe = new LoadingActionProbe();
        var waiting = new FsmState(fsm) { Name = "Dormant", Actions = Array.Empty<FsmStateAction>() };
        var intro = new FsmState(fsm) { Name = "Intro", Actions = new FsmStateAction[] { probe } };
        waiting.Transitions = new[] { new FsmTransition { FsmEvent = FsmEvent.GetFsmEvent("REFIGHT"), ToState = intro.Name, ToFsmState = intro } };
        intro.Transitions = Array.Empty<FsmTransition>();
        fsm.States = new[] { waiting, intro }; fsm.GlobalTransitions = Array.Empty<FsmTransition>();
        Set(fsm, "Started", true); fsm.SetState(waiting.Name);
        loadingTickProbe = fsm; loadingProbeHeld = true;
        try
        {
            fsm.Event("REFIGHT");
            fsm.Update(); fsm.FixedUpdate(); fsm.LateUpdate();
            if (fsm.ActiveStateName != "Intro" || probe.Enters != 1 || probe.Updates != 0
                || probe.FixedUpdates != 0 || probe.LateUpdates != 0 || !fsm.Active)
                throw new InvalidOperationException("Loading freeze lost event, ticked actions or disabled FSM");
            loadingProbeHeld = false;
            fsm.Update(); fsm.FixedUpdate(); fsm.LateUpdate();
            if (fsm.ActiveStateName != "Intro" || probe.Enters != 1 || probe.Updates != 1
                || probe.FixedUpdates != 1 || probe.LateUpdates != 1)
                throw new InvalidOperationException("Loading release restarted FSM or failed to resume actions");
            Logger.LogInfo("LOADING REGRESSION actual PlayMaker: PASS; eventPreserved=True; tickHeld=True; resumedWithoutRestart=True; no scene/hero/network modified");
        }
        finally { loadingTickProbe = null; loadingProbeHeld = false; }
    }
}
