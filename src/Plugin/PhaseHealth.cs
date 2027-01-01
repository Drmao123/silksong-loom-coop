using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using LoomCoop.Core;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private readonly Dictionary<Component, float> phaseHealthScales = new();
    private HealthManager? phaseHealthProbe;
    private float phaseHealthProbeScale = 1;
    private void PatchPhaseHealth()
    {
        foreach (var binding in new[] { (typeof(GetHP), "OnEnter"), (typeof(GetHPEveryFrame), "OnUpdate") })
            harmony.Patch(AccessTools.Method(binding.Item1, binding.Item2), transpiler: new HarmonyMethod(typeof(Bridge), nameof(NativeBaseHpRead)));
        foreach (var binding in new[] { (typeof(CompareHP), "DoIntCompare"), (typeof(CompareHPBool), "DoCompare"),
            (typeof(SetHP), "OnEnter"), (typeof(AddHP), "OnEnter"), (typeof(SubtractHP), "OnEnter") })
            harmony.Patch(AccessTools.Method(binding.Item1, binding.Item2), transpiler: new HarmonyMethod(typeof(Bridge), nameof(NativePhaseHpValue)));
    }
    private float PhaseScale(Component health, FsmStateAction? action = null)
    {
        if (health == null) return 1;
        if (ReferenceEquals(health, phaseHealthProbe)) return phaseHealthProbeScale;
        if (!Round || !IsArenaObject(health.gameObject) || action != null && (action.Fsm?.GameObject == null || !IsArenaObject(action.Fsm.GameObject))) return 1;
        // Deliberately excludes unscaled one-HP forwarding proxies, ordinary
        // adds and unrelated scenes. The scale is the immutable fight snapshot.
        return phaseHealthScales.TryGetValue(health, out float scale) ? scale : 1;
    }
    private static int ReadNativeBaseHp(HealthManager health, FsmStateAction action) =>
        PhaseHealth.ReadBase(health.hp, Self.PhaseScale(health, action));
    private static HealthManager? PhaseActionHealth(FsmStateAction action)
    {
        if (action is CompareHP || action is CompareHPBool) return Value(action, "healthManager") as HealthManager;
        var owner = action is SetHP set ? set.target : action is AddHP add ? add.target : action is SubtractHP subtract ? subtract.target : null;
        return owner == null || action.Fsm == null ? null : action.Fsm.GetOwnerDefaultTarget(owner)?.GetComponent<HealthManager>();
    }
    private static int NativePhaseValue(int value, FsmStateAction action)
    {
        var health = PhaseActionHealth(action);
        float scale = health == null ? 1 : Self.PhaseScale(health, action);
        if (scale == 1) return value;
        return action is AddHP || action is SubtractHP ? PhaseHealth.Delta(value, scale) : PhaseHealth.Threshold(value, scale);
    }
    private static IEnumerable<CodeInstruction> NativeBaseHpRead(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var output = new List<CodeInstruction>(); int count = 0;
        var hp = AccessTools.Field(typeof(HealthManager), "hp");
        foreach (var op in instructions)
        {
            if (op.opcode == OpCodes.Ldfld && Equals(op.operand, hp))
            {
                var arg = new CodeInstruction(op) { opcode = OpCodes.Ldarg_0, operand = null };
                output.Add(arg); output.Add(new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Bridge), nameof(ReadNativeBaseHp)))); count++;
            }
            else output.Add(op);
        }
        if (count != 1) throw new InvalidOperationException("Unsupported native HP reader " + __originalMethod.DeclaringType?.Name + " count=" + count);
        return output;
    }
    private static IEnumerable<CodeInstruction> NativePhaseHpValue(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var output = new List<CodeInstruction>(); int count = 0;
        var get = AccessTools.PropertyGetter(typeof(FsmInt), "Value");
        foreach (var op in instructions)
        {
            output.Add(op);
            if ((op.opcode != OpCodes.Call && op.opcode != OpCodes.Callvirt) || !Equals(op.operand, get)) continue;
            output.Add(new CodeInstruction(OpCodes.Ldarg_0));
            output.Add(new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Bridge), nameof(NativePhaseValue)))); count++;
        }
        var type = __originalMethod.DeclaringType;
        int expected = type == typeof(SetHP) ? 2 : type == typeof(CompareHP) || type == typeof(CompareHPBool) ? 3 : 1;
        if (count != expected) throw new InvalidOperationException("Unsupported native phase HP action " + type?.Name + " count=" + count);
        return output;
    }
}
