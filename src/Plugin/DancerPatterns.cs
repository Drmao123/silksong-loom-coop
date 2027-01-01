using System;
using System.Collections.Generic;
using System.Linq;
using HutongGames.PlayMaker;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private readonly Dictionary<string, GameObject> dancerEffects = new(StringComparer.Ordinal);
    private readonly Dictionary<GameObject, string> dancerEffectPaths = new();
    private readonly HashSet<GameObject> dancerPatternOwners = new();
    private readonly Dictionary<string, bool> dancerEffectActive = new(StringComparer.Ordinal);
    private readonly EffectDecisionWindow dancerEffectWindow = new();
    private Transform? dancerPatternRoot;
    private float nextDancerPatternScan, nextDancerEffectTick, nextDancerEffectRefresh;
    private uint dancerEffectSequence;

    private bool FindDancerPatterns()
    {
        if (dancerPatternRoot != null) return true;
        if (Time.unscaledTime < nextDancerPatternScan) return false;
        nextDancerPatternScan = Time.unscaledTime + 1;
        var actor = BossComponents().FirstOrDefault(c => DancerName(c.gameObject.name));
        var master = actor?.transform.parent;
        if (master == null || master.name != "Dancer Control" || !IsArenaObject(master.gameObject)) return false;
        var root = master.Find("Dive Patterns");
        if (root == null) return false; // Cogwork has no Clover dive pool.
        foreach (var machine in root.GetComponentsInChildren<PlayMakerFSM>(true))
        {
            if (machine.FsmName != "Control" || machine.transform.parent?.parent != root) continue;
            // Only the native pattern controllers with their known ATTACK loop.
            if (!machine.FsmStates.Any(s => s.Name == "Shuffle") || !machine.FsmStates.Any(s => s.Name == "Attack")) continue;
            dancerPatternOwners.Add(machine.gameObject);
            foreach (Transform child in machine.transform)
            {
                if (child.GetComponent(T("UnityEngine.Animator")) == null) continue;
                string? path = RelativeDecisionPath(root, child);
                if (path == null || path.Split('/').Length != 3 || dancerEffects.Count >= 256) continue;
                if (dancerEffects.ContainsKey(path)) throw new InvalidOperationException("Ambiguous dancer effect path");
                dancerEffects.Add(path, child.gameObject); dancerEffectPaths.Add(child.gameObject, path);
            }
        }
        dancerPatternRoot = root; return true;
    }
    private bool DancerPatternMachine(Fsm fsm) => fsm.Name == "Control" && fsm.GameObject != null
        && fsm.GameObject.transform.parent?.parent?.name == "Dive Patterns"
        && IsArenaObject(fsm.GameObject) && FindDancerPatterns() && dancerPatternOwners.Contains(fsm.GameObject);

    private static bool AllowDancerPatternActivation(FsmStateAction __instance)
    {
        if (!AllowDancerGeometryExit(__instance)) { __instance.Finish(); return false; }
        if (!Self.DancerRound || Self.Authority || Self.mode != Phase.Fighting || __instance.Fsm == null
            || !Self.DancerPatternMachine(__instance.Fsm)) return true;
        // Also fence an action already entered before go; SetActive from the
        // authoritative message does not run through this PlayMaker action.
        __instance.Finish(); return false;
    }
    private static bool AllowDancerGeometryExit(FsmStateAction __instance)
    {
        if (Self.FollowArenaGeometry && Self.GeometryBoss == "pinstress" && __instance.Fsm?.GameObject != null
            && Self.IsArenaObject(__instance.Fsm.GameObject))
        {
            var effectOwner = Value(__instance, "gameObject") as FsmOwnerDefault;
            var effect = effectOwner == null ? null : __instance.Fsm.GetOwnerDefaultTarget(effectOwner);
            if (effect != null && Self.GeometryObject(effect)) return false;
        }
        if (!Self.FollowArenaGeometry || !Self.DancerRound || __instance.Fsm?.GameObject == null
            || __instance.Fsm.GameObject.name != "Dancer Control") return true;
        var owner = Value(__instance, "gameObject") as FsmOwnerDefault;
        var target = owner == null ? null : __instance.Fsm.GetOwnerDefaultTarget(owner);
        return target == null || !Self.GeometryObject(target);
    }
    private static void DancerPatternActivated(FsmStateAction __instance)
    {
        if (!Self.DancerRound || !Self.Authority || Self.mode != Phase.Fighting || __instance.Fsm == null
            || !Self.DancerPatternMachine(__instance.Fsm)) return;
        var owner = Value(__instance, "gameObject") as FsmOwnerDefault;
        if (owner == null) return;
        var effect = __instance.Fsm.GetOwnerDefaultTarget(owner);
        if (effect != null && Self.dancerEffectPaths.TryGetValue(effect, out string path)) Self.PublishDancerPattern(path, effect);
    }
    private void PublishDancerPattern(string path, GameObject effect)
    {
        if (dancerEffectSequence == uint.MaxValue) { Abort("舞者招式序号用尽"); return; }
        var transform = effect.transform;
        Vector3 position = transform.position, angles = transform.eulerAngles, scale = transform.localScale;
        if (!FiniteVector(position) || !FiniteVector(angles) || !FiniteVector(scale)) return;
        Send(new JObject { ["kind"] = "dancer-pattern", ["seq"] = ++dancerEffectSequence, ["scene"] = effect.scene.name,
            ["path"] = path, ["active"] = effect.activeSelf,
            ["position"] = new JArray(position.x, position.y, position.z),
            ["angles"] = new JArray(angles.x, angles.y, angles.z), ["scale"] = new JArray(scale.x, scale.y, scale.z) });
        dancerEffectActive[path] = effect.activeSelf;
    }
    private static bool FiniteVector(Vector3 v) => FiniteDecision(v.x) && FiniteDecision(v.y) && FiniteDecision(v.z);
    private static bool ReadEffectVector(JObject packet, string key, out Vector3 vector)
    {
        vector = default;
        if (packet[key] is not JArray data || data.Count != 3 || data.Any(t => t.Type != JTokenType.Integer && t.Type != JTokenType.Float)) return false;
        vector = new Vector3(data[0].Value<float>(), data[1].Value<float>(), data[2].Value<float>());
        return FiniteVector(vector);
    }
    private void ApplyDancerPattern(JObject packet, ulong sender)
    {
        if (!DancerRound || !FindDancerPatterns() || packet.Value<string>("scene") != dancerPatternRoot!.gameObject.scene.name
            || packet["active"]?.Type != JTokenType.Boolean || !ReadEffectVector(packet, "position", out var position)
            || !ReadEffectVector(packet, "angles", out var angles) || !ReadEffectVector(packet, "scale", out var scale)) return;
        string path = packet.Value<string>("path") ?? "";
        if (!dancerEffects.TryGetValue(path, out var effect) || effect == null || !IsArenaObject(effect)) return;
        if (!dancerEffectWindow.Accept(path, packet.Value<uint>("seq"), sender, sessionHost)) return;
        bool active = packet.Value<bool>("active");
        // The host chooses the actual pooled hazard after ArrayShuffle/GetNext.
        // Do not restart an already active animation on a periodic refresh.
        if (active && !effect.activeSelf)
        {
            effect.transform.position = position; effect.transform.eulerAngles = angles; effect.transform.localScale = scale;
        }
        if (effect.activeSelf != active) effect.SetActive(active);
    }
    private void TickDancerPatterns()
    {
        if (!DancerRound || !Authority || mode != Phase.Fighting || Time.unscaledTime < nextDancerEffectTick || !FindDancerPatterns()) return;
        nextDancerEffectTick = Time.unscaledTime + 0.1f;
        bool refresh = Time.unscaledTime >= nextDancerEffectRefresh;
        if (refresh) nextDancerEffectRefresh = Time.unscaledTime + 1;
        foreach (var pair in dancerEffects)
        {
            if (pair.Value == null) continue;
            bool active = pair.Value.activeSelf;
            if (!dancerEffectActive.TryGetValue(pair.Key, out bool previous) || previous != active || (refresh && active))
                PublishDancerPattern(pair.Key, pair.Value);
        }
    }
    private void ClearDancerPatterns()
    {
        dancerEffects.Clear(); dancerEffectPaths.Clear(); dancerPatternOwners.Clear(); dancerEffectActive.Clear(); dancerEffectWindow.Clear();
        dancerPatternRoot = null; nextDancerPatternScan = nextDancerEffectTick = nextDancerEffectRefresh = 0; dancerEffectSequence = 0;
    }
}
