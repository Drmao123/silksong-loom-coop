using System;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using LoomCoop.Core;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private void RunPhaseHealthRegression()
    {
        var target = new GameObject("LoomCoop_inactive_phase_HP_probe"); target.SetActive(false);
        try
        {
            var health = target.AddComponent<HealthManager>();
            var fsm = new Fsm { Owner = this, Name = "LoomCoop isolated native phase HP regression" };
            var owner = new FsmOwnerDefault { OwnerOption = OwnerDefaultOption.SpecifyGameObject, GameObject = new FsmGameObject { Value = target } };
            var hp = new FsmInt(); var watchHp = new FsmInt();
            var get = new GetHP { target = owner, storeValue = hp };
            var watch = new GetHPEveryFrame { target = owner, storeValue = watchHp };
            var p2 = new FsmInt { Value = 675 }; var p3 = new FsmInt { Value = 270 };
            var compare = new CompareHP { enemy = new FsmGameObject { Value = target }, integer2 = p2,
                equal = FsmEvent.GetFsmEvent(""), lessThan = FsmEvent.GetFsmEvent("NEXT PHASE"), greaterThan = FsmEvent.GetFsmEvent(""), everyFrame = false };
            var compareBool = new CompareHPBool { enemy = new FsmGameObject { Value = target }, compareTo = p3,
                equalBool = new FsmBool(), lessThanBool = new FsmBool(), greaterThanBool = new FsmBool() };
            var setAmount = new FsmInt { Value = 100 }; var addAmount = new FsmInt { Value = 192 }; var subtractAmount = new FsmInt { Value = 20 };
            var set = new SetHP { target = owner, hp = setAmount };
            var add = new AddHP { target = owner, amount = addAmount, healToMax = new FsmBool { Value = false } };
            var subtract = new SubtractHP { target = owner, amount = subtractAmount };
            var refill = new AddHP { target = owner, amount = new FsmInt(), healToMax = new FsmBool { Value = true } };
            FsmState StateFor(string name, params FsmStateAction[] actions) => new(fsm) { Name = name, Actions = actions, Transitions = Array.Empty<FsmTransition>() };
            var idle = StateFor("Reset"); var check = StateFor("Check P2", compare); var phase2 = StateFor("Phase 2");
            check.Transitions = new[] { new FsmTransition { FsmEvent = FsmEvent.GetFsmEvent("NEXT PHASE"), ToState = phase2.Name, ToFsmState = phase2 } };
            fsm.States = new[] { idle, StateFor("Get", get), StateFor("Watch", watch), check, phase2, StateFor("Bool", compareBool),
                StateFor("Set", set), StateFor("Add", add), StateFor("Subtract", subtract), StateFor("Refill", refill) };
            fsm.GlobalTransitions = Array.Empty<FsmTransition>(); Set(fsm, "Started", true);
            void Enter(string state) { fsm.SetState(idle.Name); fsm.SetState(state); }
            phaseHealthProbe = health;
            foreach (float scale in new[] { 1f, 1.25f, 1.5f, 16f, 31f, 41f, PartyHealth.MaxScale })
            {
                phaseHealthProbeScale = scale;
                int maximum = PartyHealth.ScaledHp(900, scale); health.hp = maximum; Set(health, "initHp", maximum);
                Enter("Get"); Enter("Watch"); watch.OnUpdate();
                if (hp.Value != 900 || watchHp.Value != 900 || health.hp != maximum) throw new InvalidOperationException("Native base HP read changed real HP or retained multiplayer units");
                int threshold = PhaseHealth.Threshold(675, scale);
                health.hp = threshold; Enter("Check P2");
                if (fsm.ActiveStateName != check.Name) throw new InvalidOperationException("Native strict phase comparison fired at equality");
                health.hp = threshold - 1; Enter("Check P2");
                if (fsm.ActiveStateName != phase2.Name || p2.Value != 675) throw new InvalidOperationException("Native P2 event did not fire at the proportional threshold");
                health.hp = PhaseHealth.Threshold(270, scale); Enter("Bool");
                if (!compareBool.equalBool.Value || compareBool.lessThanBool.Value) throw new InvalidOperationException("Native CompareHPBool boundary incorrect");
                health.hp--; Enter("Bool");
                if (!compareBool.lessThanBool.Value || p3.Value != 270) throw new InvalidOperationException("Native P3 bool did not follow the proportional threshold");
                Enter("Set"); if (health.hp != PartyHealth.ScaledHp(100, scale) || setAmount.Value != 100) throw new InvalidOperationException("Native SetHP bypassed scale or rewrote its shared input");
                health.hp = 0; Enter("Add");
                if (health.hp != PhaseHealth.Delta(192, scale) || addAmount.Value != 192) throw new InvalidOperationException("Native AddHP phase refill is thin or double-scaled");
                Enter("Set"); Enter("Subtract");
                if (health.hp != PartyHealth.ScaledHp(100, scale) - PhaseHealth.Delta(20, scale)) throw new InvalidOperationException("Native scripted HP subtraction changed its phase proportion");
                Enter("Refill"); if (health.hp != maximum) throw new InvalidOperationException("Native heal-to-max lost the scaled maximum");
                health.hp = 0; health.AddHP(192, int.MaxValue);
                if (health.hp != PhaseHealth.Delta(192, scale)) throw new InvalidOperationException("C# AddHP was double-scaled or missed");
                Logger.LogInfo("PHASE HP REGRESSION native PlayMaker: PASS; factor=" + scale + "; base=900; P2=" + threshold
                    + "; P3=" + PhaseHealth.Threshold(270, scale) + "; phaseRefill=" + PhaseHealth.Delta(192, scale)
                    + "; strictComparison=True; sharedInputsUnchanged=True; no player/world/records touched");
            }
            health.hp = -1; Enter("Get");
            if (hp.Value != -1) throw new InvalidOperationException("Native death sentinel was projected into a live HP value");
            phaseHealthProbe = null; health.hp = 900; Enter("Get");
            if (hp.Value != 900) throw new InvalidOperationException("Out-of-round HP read was modified");
        }
        finally { phaseHealthProbe = null; phaseHealthProbeScale = 1; UnityEngine.Object.Destroy(target); }
    }
}
