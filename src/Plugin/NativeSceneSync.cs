using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LoomCoop;

public sealed partial class Bridge
{
    private readonly Dictionary<string, PlayMakerFSM> nativeSceneMachines = new(StringComparer.Ordinal);
    private readonly Dictionary<Fsm, string> nativeSceneKeys = new();
    private readonly Dictionary<Fsm, string> nativeSceneDeferred = new();
    private readonly NativeSceneWindow nativeSceneWindow = new();
    private uint nativeSceneSequence;
    private float nextNativeSceneScan, nextNativeSceneFrame;
    private Fsm? nativeSceneApplying;
    private string nativeSceneEntry = "";
    private bool nativeSceneEntryPending;
    private bool nativeTerminalVerified, bellKillHit;
    private bool NativeSceneRound => Round && NativeSceneFlow.Keys(GeometryBoss).Length > 0;

    private bool FindNativeScene()
    {
        if (!NativeSceneRound) return false;
        var keys = NativeSceneFlow.Keys(GeometryBoss);
        if (nativeSceneMachines.Count == keys.Length && nativeSceneMachines.Values.All(f => f != null)) return true;
        if (Time.unscaledTime < nextNativeSceneScan) return false;
        nextNativeSceneScan = Time.unscaledTime + 0.5f;
        string[] path = NativeSceneFlow.Root(GeometryBoss).Split('/');
        var scene = SceneManager.GetSceneByName(NativeSceneFlow.Scene(GeometryBoss));
        if (!scene.IsValid() || !scene.isLoaded) return false;
        var top = scene.GetRootGameObjects().SingleOrDefault(g => g.name == path[0]);
        var root = path.Length == 1 ? top?.transform : top?.transform.Find(string.Join("/", path.Skip(1)));
        if (root == null) return false;
        var found = new Dictionary<string, PlayMakerFSM>();
        foreach (string key in keys)
        {
            string[] parts = key.Split(new[] { "::" }, StringSplitOptions.None);
            var node = parts[0].Length == 0 ? root : root.Find(parts[0]);
            var machine = node?.GetComponents<PlayMakerFSM>().SingleOrDefault(f => f.FsmName == parts[1]);
            if (machine == null) return false;
            found.Add(key, machine);
        }
        nativeSceneMachines.Clear(); nativeSceneKeys.Clear();
        foreach (var item in found) { nativeSceneMachines.Add(item.Key, item.Value); nativeSceneKeys.Add(item.Value.Fsm, item.Key); }
        Logger.LogInfo("NATIVE SCENE cached boss=" + GeometryBoss + "; machines=" + found.Count);
        return true;
    }
    private bool NativeSceneMachine(Fsm fsm) => NativeSceneRound && FindNativeScene() && nativeSceneKeys.ContainsKey(fsm);
    private bool NativeSceneTransition(Fsm fsm, FsmState? next)
    {
        if (mode == Phase.Loading && loadedSent)
        {
            if (next != null && !nativeSceneDeferred.ContainsKey(fsm)) nativeSceneDeferred.Add(fsm, next.Name);
            return RejectLocalTransition(fsm);
        }
        if (mode != Phase.Fighting) return true;
        if (wonAnnounced && State == "Won") return RejectLocalTransition(fsm);
        if (Authority)
        {
            // Fenced also covers the lethal hit before Bell Eater's terminal:
            // the endpoint that took it may have moved on by the time both left.
            if (next != null && NativeSceneFlow.Fenced(GeometryBoss, next.Name))
                nativeTerminalVerified = VerifySpecialTerminal(next.Name);
            if (next != null) PublishNativeScene(nativeSceneKeys[fsm], fsm, next.Name, true);
            return true;
        }
        return AllowNativeSceneEntry(fsm, next);
    }
    private bool AllowNativeSceneEntry(Fsm fsm, FsmState? next)
    {
        if (ReferenceEquals(fsm, nativeSceneApplying) && nativeSceneEntryPending && next?.Name == nativeSceneEntry)
        { nativeSceneEntryPending = false; return true; }
        return RejectLocalTransition(fsm);
    }
    private void ReleaseNativeScene()
    {
        var pending = nativeSceneDeferred.ToArray(); nativeSceneDeferred.Clear();
        if (Authority) foreach (var item in pending) if (item.Key.GameObject != null) item.Key.SetState(item.Value);
        nextNativeSceneFrame = 0;
    }
    private void PublishNativeScene(string key, Fsm fsm, string state, bool transition)
    {
        if (nativeSceneSequence == uint.MaxValue) { Abort("场景控制器同步序号用尽"); return; }
        var vars = fsm.Variables; var numbers = new JObject(); var flags = new JObject(); var strings = new JObject(); var vectors = new JObject();
        foreach (var v in vars.FloatVariables.Take(128)) if (FiniteDecision(v.Value)) numbers[v.Name] = v.Value;
        foreach (var v in vars.IntVariables.Take(128)) numbers["#" + v.Name] = v.Value;
        foreach (var v in vars.BoolVariables.Take(128)) flags[v.Name] = v.Value;
        foreach (var v in vars.StringVariables.Take(128)) if (v.Value != null && v.Value.Length <= 256) strings[v.Name] = v.Value;
        foreach (var v in vars.Vector3Variables.Take(32))
            if (FiniteDecision(v.Value.x) && FiniteDecision(v.Value.y) && FiniteDecision(v.Value.z)) vectors[v.Name] = new JArray(v.Value.x, v.Value.y, v.Value.z);
        var p = fsm.GameObject.transform.position; var scale = fsm.GameObject.transform.localScale;
        Send(new JObject { ["kind"] = "native-scene", ["key"] = key, ["seq"] = ++nativeSceneSequence,
            ["state"] = state, ["transition"] = transition, ["numbers"] = numbers, ["flags"] = flags, ["strings"] = strings,
            ["vectors"] = vectors, ["position"] = new JArray(p.x, p.y, p.z), ["scale"] = new JArray(scale.x, scale.y, scale.z) });
    }
    private void ReceiveNativeScene(JObject packet, ulong sender)
    {
        string key = packet.Value<string>("key") ?? "", state = packet.Value<string>("state") ?? "";
        if (!FindNativeScene() || !nativeSceneMachines.TryGetValue(key, out var machine) || state.Length > 128
            || !machine.FsmStates.Any(s => s.Name == state) || packet["transition"]?.Type != JTokenType.Boolean
            || packet["numbers"] is not JObject numbers || numbers.Count > 256 || packet["flags"] is not JObject flags || flags.Count > 128
            || packet["strings"] is not JObject strings || strings.Count > 128 || packet["vectors"] is not JObject vectors || vectors.Count > 32
            || !ReadEffectVector(packet, "position", out var position) || !ReadEffectVector(packet, "scale", out var scale)) return;
        if (numbers.Properties().Any(p => p.Name.Length > 128 || (p.Value.Type != JTokenType.Float && p.Value.Type != JTokenType.Integer) || !FiniteDecision(p.Value.Value<float>()))
            || flags.Properties().Any(p => p.Name.Length > 128 || p.Value.Type != JTokenType.Boolean)
            || strings.Properties().Any(p => p.Name.Length > 128 || p.Value.Type != JTokenType.String || p.Value.Value<string>()!.Length > 256)) return;
        var resolved = new Dictionary<string, Vector3>();
        foreach (var p in vectors.Properties())
        { if (p.Name.Length > 128 || !ReadEffectVector(vectors, p.Name, out var vector)) return; resolved.Add(p.Name, vector); }
        if (!nativeSceneWindow.Accept(GeometryBoss, key, packet.Value<uint>("seq"), sender, sessionHost)) return;
        // Victory is a separate authoritative receipt. Never execute a client
        // GetEventSender/InstaDeath/story transition from a synthetic KILL HIT.
        if (NativeSceneFlow.Fenced(GeometryBoss, state)) { EndBellIntroRoar(); return; }
        if (!packet.Value<bool>("transition") && machine.ActiveStateName == state) return;
        if (GeometryBoss == "bell_eater" && NativeSceneFlow.BellAfterIntro(state)) EndBellIntroRoar();
        if (NativeSceneFlow.Actor(key))
        {
            machine.transform.position = position; machine.transform.localScale = scale;
            var avatar = machine.GetComponent(T("SilksongMultiplayer.EnemyAvatar"));
            if (avatar != null) Method(avatar.GetType(), "UpdatePosition").Invoke(avatar, new object[] { position });
        }
        foreach (var p in numbers.Properties())
        {
            if (p.Name.StartsWith("#", StringComparison.Ordinal)) { var v = machine.FsmVariables.FindFsmInt(p.Name.Substring(1)); if (v != null) v.Value = p.Value.Value<int>(); }
            else { var v = machine.FsmVariables.FindFsmFloat(p.Name); if (v != null) v.Value = p.Value.Value<float>(); }
        }
        foreach (var p in flags.Properties()) { var v = machine.FsmVariables.FindFsmBool(p.Name); if (v != null) v.Value = p.Value.Value<bool>(); }
        foreach (var p in strings.Properties()) { var v = machine.FsmVariables.FindFsmString(p.Name); if (v != null) v.Value = p.Value.Value<string>(); }
        foreach (var p in resolved) { var v = machine.FsmVariables.FindFsmVector3(p.Key); if (v != null) v.Value = p.Value; }
        nativeSceneApplying = machine.Fsm; nativeSceneEntry = state; nativeSceneEntryPending = true;
        try { machine.Fsm.SetState(state); }
        finally { nativeSceneApplying = null; nativeSceneEntry = ""; nativeSceneEntryPending = false; }
    }
    private void TickNativeScene()
    {
        if (!NativeSceneRound || !FindNativeScene() || mode != Phase.Fighting || wonAnnounced) return;
        if (Authority && Time.unscaledTime >= nextNativeSceneFrame)
        {
            nextNativeSceneFrame = Time.unscaledTime + 0.5f;
            foreach (var item in nativeSceneMachines) PublishNativeScene(item.Key, item.Value.Fsm, item.Value.ActiveStateName, false);
        }
    }
    private void EndBellIntroRoar()
    {
        if (!nativeSceneMachines.TryGetValue("Centipede Control::Control", out var master) || master == null) return;
        foreach (var action in master.FsmStates.Where(s => s.Name == "Body R Up" || s.Name == "Intro Roar")
            .SelectMany(s => s.Actions).OfType<StartRoarEmitter>())
        {
            var emitter = Value(action, "roarEmitter") as GameObject;
            if (emitter == null) continue;
            FSMUtility.SendEventToGameObject(emitter, "END");
            if (HeroController.SilentInstance != null) FSMUtility.SendEventToGameObject(HeroController.SilentInstance.gameObject, "ROAR EXIT");
            Set(action, "roarEmitter", null);
            Logger.LogInfo("BELL native intro roar exited on authoritative phase advance");
        }
    }
    private void ClearNativeScene()
    {
        if (!Authority) EndBellIntroRoar();
        nativeSceneMachines.Clear(); nativeSceneKeys.Clear(); nativeSceneDeferred.Clear(); nativeSceneWindow.Clear();
        nativeSceneSequence = 0; nextNativeSceneScan = nextNativeSceneFrame = 0;
        nativeTerminalVerified = bellKillHit = nativeExtraction = false;
        nativeSceneApplying = null; nativeSceneEntry = ""; nativeSceneEntryPending = false;
    }
}
