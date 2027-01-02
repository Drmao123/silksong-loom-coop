using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using HutongGames.PlayMaker;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private uint decisionSequence;
    private readonly DecisionWindow decisionWindow = new();
    private float nextDecisionCatchup;
    private Fsm? decisionApplying;
    private string decisionState = "";
    private bool decisionEntryPending;
    private bool DancerRound => Round && (command?.Value<string>("boss") == "cogwork_dancers" || command?.Value<string>("boss") == "clover_dancers");
    private static bool DancerName(string name) => name == "Dancer A" || name == "Dancer B";
    private bool DancerMachine(Fsm fsm) => DancerRound && fsm.Name == "Control" && fsm.GameObject != null
        && IsArenaObject(fsm.GameObject) && DancerName(fsm.GameObject.name);
    private bool ControlDecisionMachine(Fsm fsm) => Round && fsm.Name == "Control" && fsm.GameObject != null
        && IsArenaObject(fsm.GameObject) && NativeBossFlow.DecisionActor(GeometryBoss, fsm.GameObject.name);
    private bool AllowControlDecisionTransition(Fsm fsm, object? next) => AllowDancerTransition(fsm, next);
    private bool DecisionRound => DancerRound || Round && (GeometryBoss == "nyleth" || GeometryBoss == "bell_eater" || GeometryBoss == "pinstress" || GeometryBoss == "lace_2");
    private void PatchDancerDecisions()
    {
        Patch("HutongGames.PlayMaker.Actions.ObjectJitter", "OnFixedUpdate", nameof(AllowDancerIntroJitter));
        Patch("HutongGames.PlayMaker.Actions.ObjectJitter", "OnExit", nameof(AllowDancerIntroJitter));
        Patch("SilksongMultiplayer.NetworkDataSender", "SendEnemyFsmStateData", nameof(SendDancerDecision));
        foreach (string kind in new[] { "GameObject", "String", "Float", "Int", "Bool", "Vector2", "Vector3" })
            Patch("HutongGames.PlayMaker.Actions.SetFsm" + kind, "DoSetFsm" + kind, nameof(AllowDancerLocalWrite));
        Patch("HutongGames.PlayMaker.Actions.ActivateGameObject", "OnEnter", nameof(AllowDancerPatternActivation), nameof(DancerPatternActivated));
        Patch("HutongGames.PlayMaker.Actions.ActivateGameObject", "OnExit", nameof(AllowDancerGeometryExit));
    }
    private static bool AllowDancerIntroJitter(FsmStateAction __instance) => !(Self.Round && !Self.Authority
        && Self.GeometryBoss == "cogwork_dancers" && Self.mode == Phase.Fighting && __instance.Fsm != null
        && Self.DancerMachine(__instance.Fsm) && __instance.State.Name.IndexOf("Windup", StringComparison.OrdinalIgnoreCase) >= 0);
    private static bool SendDancerDecision(string __0, string __1, string __2)
    {
        if (Self.NativeSceneRound && (__0 == "Driller A" || __0 == "Driller B")
            && (__1 == "Control" || __1 == "Death Checker")) return false;
        if (Self.MotherRound && __0 == "Silk Boss" && MotherAuthority.BodyMachine(__1)) return false;
        // Ground and roof coils intentionally share names. Their native
        // name-hash FSM packets cannot identify the right scene object.
        if (Self.BellGeometry && __0.StartsWith("Giant Centipede Coil", StringComparison.Ordinal)) return false;
        if (!Self.DecisionRound || !Self.Authority || Self.mode != Phase.Fighting || __1 != "Control"
            || !(Self.DancerRound && DancerName(__0) || NativeBossFlow.DecisionActor(Self.GeometryBoss, __0))) return true;
        var boss = BossComponents().FirstOrDefault(c => c.gameObject.name == __0);
        var fsm = boss == null ? null : boss.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "Control");
        if (fsm == null) return true;
        Self.PublishDancerDecision(fsm, __2, true);
        // Atomic state+decision replaces this one native state message. Native
        // catchup remains available for other actors/FSMs, and HP/positions stay native.
        return false;
    }
    private static bool AllowDancerLocalWrite(FsmStateAction __instance)
    {
        if (Self.Round && !Self.Authority && Self.mode == Phase.Fighting && Self.GeometryBoss == "pinstress"
            && __instance.Fsm?.Name == "Effect Control" && __instance.Fsm.GameObjectName == "Charge Effect"
            && Self.IsArenaObject(__instance.Fsm.GameObject)) return false;
        if (!Self.DancerRound || Self.Authority || Self.mode != Phase.Fighting || __instance.Fsm?.GameObject == null
            || __instance.Fsm.GameObject.name != "Dancer Control") return true;
        var owner = Value(__instance, "gameObject") as FsmOwnerDefault;
        var target = __instance.Fsm.GetOwnerDefaultTarget(owner);
        var fsm = Value(__instance, "fsmName") as FsmString;
        // The unsynchronised master controller also randomly chooses Next Pos
        // and Anim Num. Only the host may write a dancer's decision variables.
        return target == null || !DancerName(target.name) || fsm?.Value != "Control" || !Self.IsArenaObject(target);
    }
    private void PublishDancerDecision(PlayMakerFSM machine, string state, bool transition)
    {
        if (decisionSequence == uint.MaxValue) { Abort("舞者决策序号用尽"); return; }
        var vars = machine.FsmVariables;
        var numbers = new JObject(); var booleans = new JObject(); var strings = new JObject(); var points = new JObject();
        foreach (var v in vars.FloatVariables.Take(128)) if (FiniteDecision(v.Value)) numbers[v.Name] = v.Value;
        foreach (var v in vars.IntVariables.Take(128)) numbers["#" + v.Name] = v.Value;
        foreach (var v in vars.BoolVariables.Take(128)) booleans[v.Name] = v.Value;
        foreach (var v in vars.StringVariables.Take(128)) if (v.Value != null && v.Value.Length <= 256) strings[v.Name] = v.Value;
        foreach (string name in new[] { "Next Pos", "Current Pos", "Start Pos" })
        {
            var v = vars.FindFsmGameObject(name);
            if (v?.Value != null)
            {
                string? path = RelativeDecisionPath(machine.transform.parent, v.Value.transform);
                if (path != null) points[name] = path;
            }
        }
        Vector3 position = machine.transform.position, scale = machine.transform.localScale;
        Send(new JObject { ["kind"] = DancerName(machine.gameObject.name) ? "dancer-decision" : "boss-decision", ["seq"] = ++decisionSequence, ["actor"] = machine.gameObject.name,
            ["position"] = new JArray(position.x, position.y, position.z), ["scale"] = new JArray(scale.x, scale.y, scale.z),
            ["state"] = state, ["transition"] = transition, ["numbers"] = numbers, ["booleans"] = booleans, ["strings"] = strings, ["points"] = points });
    }
    private static bool FiniteDecision(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= 100000;
    private static string? RelativeDecisionPath(Transform root, Transform node)
    {
        var names = new List<string>();
        while (node != null && node != root && names.Count < 24) { names.Add(node.name); node = node.parent; }
        if (node != root || names.Count == 0) return null;
        names.Reverse(); return string.Join("/", names);
    }
    private void ApplyDancerDecision(JObject packet, ulong sender)
    {
        if (!DecisionRound || packet["numbers"] is not JObject numbers || packet["booleans"] is not JObject booleans
            || packet["strings"] is not JObject strings || packet["points"] is not JObject points
            || numbers.Count > 256 || booleans.Count > 128 || strings.Count > 128 || points.Count > 3) return;
        string actor = packet.Value<string>("actor") ?? "", state = packet.Value<string>("state") ?? "";
        if (!(DancerRound && DancerName(actor) || NativeBossFlow.DecisionActor(GeometryBoss, actor))) return;
        if (!ReadEffectVector(packet, "position", out var position) || !ReadEffectVector(packet, "scale", out var scale)) return;
        var health = BossComponents().FirstOrDefault(c => c.gameObject.name == actor);
        var machine = health == null ? null : health.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "Control");
        if (machine == null || state.Length > 128 || !machine.FsmStates.Any(s => s.Name == state)) return;
        // Validate the entire packet before consuming a sequence or writing any variables.
        if (numbers.Properties().Any(p => p.Name.Length > 128 || (p.Value.Type != JTokenType.Float && p.Value.Type != JTokenType.Integer)
            || !FiniteDecision(p.Value.Value<float>())) || booleans.Properties().Any(p => p.Name.Length > 128 || p.Value.Type != JTokenType.Boolean)
            || strings.Properties().Any(p => p.Name.Length > 128 || p.Value.Type != JTokenType.String || p.Value.Value<string>()!.Length > 256)) return;
        var resolved = new Dictionary<string, GameObject>();
        foreach (var p in points.Properties())
        {
            if (p.Name != "Next Pos" && p.Name != "Current Pos" && p.Name != "Start Pos") return;
            string path = p.Value.Value<string>() ?? "";
            if (path.Length > 512 || path.Split('/').Any(s => s.Length == 0 || s == ".." || s == ".")) return;
            var node = machine.transform.parent.Find(path);
            if (node == null) return;
            resolved[p.Name] = node.gameObject;
        }
        if (!decisionWindow.Accept(actor, packet.Value<uint>("seq"), sender, sessionHost)) return;
        if (!packet.Value<bool>("transition") && machine.ActiveStateName == state) return;
        // Join/To Middle must start from the same pose, not a delayed previous
        // corner's interpolation. This also repairs refight-Lie Lace startup.
        {
            machine.transform.localScale = scale; machine.transform.position = position;
            var avatar = machine.GetComponent(T("SilksongMultiplayer.EnemyAvatar"));
            if (avatar != null) ApplyLostLacePosition(avatar, position, GeometryBoss == "cogwork_dancers" && state.IndexOf("Windup", StringComparison.OrdinalIgnoreCase) >= 0);
        }
        var vars = machine.FsmVariables;
        foreach (var p in numbers.Properties())
        {
            if (p.Name.StartsWith("#", StringComparison.Ordinal)) { var v = vars.FindFsmInt(p.Name.Substring(1)); if (v != null) v.Value = p.Value.Value<int>(); }
            else { var v = vars.FindFsmFloat(p.Name); if (v != null) v.Value = p.Value.Value<float>(); }
        }
        foreach (var p in booleans.Properties()) { var v = vars.FindFsmBool(p.Name); if (v != null) v.Value = p.Value.Value<bool>(); }
        foreach (var p in strings.Properties()) { var v = vars.FindFsmString(p.Name); if (v != null) v.Value = p.Value.Value<string>(); }
        foreach (var p in resolved) { var v = vars.FindFsmGameObject(p.Key); if (v != null) v.Value = p.Value; }
        // Re-entering an identical authoritative state replays roar/phase
        // audio actions. Variables above still catch up without restarting it.
        if (DancerRound && machine.ActiveStateName == state) return;
        decisionApplying = machine.Fsm; decisionState = state; decisionEntryPending = true;
        try { machine.Fsm.SetState(state); }
        finally { decisionApplying = null; decisionState = ""; decisionEntryPending = false; }
    }
    private bool AllowDancerTransition(object fsm, object? next)
    {
        if (ReferenceEquals(fsm, decisionApplying) && decisionEntryPending && next != null && (string?)Value(next, "Name") == decisionState)
        { decisionEntryPending = false; return true; }
        return RejectLocalTransition(fsm);
    }
    private void TickDancerDecisions()
    {
        TickDancerPatterns();
        if (!DecisionRound || !Authority || mode != Phase.Fighting || Time.unscaledTime < nextDecisionCatchup) return;
        nextDecisionCatchup = Time.unscaledTime + 0.5f;
        foreach (var health in BossComponents().Where(c => DancerRound && DancerName(c.gameObject.name) || NativeBossFlow.DecisionActor(GeometryBoss, c.gameObject.name)))
        {
            var machine = health.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "Control");
            if (machine != null && machine.ActiveStateName.Length > 0) PublishDancerDecision(machine, machine.ActiveStateName, false);
        }
    }
    private void ClearDancerDecisions()
    { decisionSequence = 0; decisionWindow.Clear(); nextDecisionCatchup = 0; decisionApplying = null; decisionState = ""; decisionEntryPending = false; ClearDancerPatterns(); }
}
