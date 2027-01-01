using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using SilksongMultiplayer;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LoomCoop;

public sealed partial class Bridge
{
    private readonly Dictionary<string, PlayMakerFSM> effigyMachines = new(StringComparer.Ordinal);
    private readonly Dictionary<Fsm, string> effigyKeys = new();
    private readonly Dictionary<string, uint> effigyFsmReceived = new(StringComparer.Ordinal);
    private readonly Dictionary<Fsm, string> effigyDeferred = new();
    private readonly Dictionary<FsmInt, int> effigyHitCaps = new();
    private readonly EffigyHitWindow effigyHits = new();
    private uint effigyFsmSequence, effigyHitSequence;
    private float nextEffigyScan, nextEffigyFrame;
    private bool effigyReady;
    private Fsm? effigyApplying;
    private string effigyEntry = "";
    private bool effigyEntryPending;
    private bool EffigyRound => Round && GeometryBoss == "father_of_the_flame";

    private bool FindEffigy()
    {
        if (!EffigyRound) return false;
        if (effigyMachines.Count == EffigyFlow.Keys.Length && effigyMachines.Values.All(f => f != null)) return true;
        if (Time.unscaledTime < nextEffigyScan) return false;
        nextEffigyScan = Time.unscaledTime + 0.5f;
        var scene = SceneManager.GetSceneByName("Belltown_08");
        if (!scene.IsValid() || !scene.isLoaded) return false;
        var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Boss Scene")?.transform.Find("Wisp Pyre Effigy");
        if (root == null || !IsArenaObject(root.gameObject)) return false;
        var found = new Dictionary<string, PlayMakerFSM>();
        foreach (string key in EffigyFlow.Keys)
        {
            string arm = key == "arm-bl" ? "Brazier Arm BL" : key == "arm-br" ? "Brazier Arm BR" : key == "arm-tl" ? "Brazier Arm TL" : "Brazier Arm TR";
            var target = EffigyFlow.DamageTarget(key) && key != "core" ? root.Find(arm) : root;
            string name = key == "summon" ? "Summon Control" : key == "core" ? "Take Damage" : key == "wobble" ? "Wobble" : "wisp_brazier_arm";
            var machine = target?.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == name);
            if (machine == null) return false;
            found.Add(key, machine);
        }
        effigyMachines.Clear(); effigyKeys.Clear();
        foreach (var pair in found) { effigyMachines.Add(pair.Key, pair.Value); effigyKeys.Add(pair.Value.Fsm, pair.Key); }
        return true;
    }
    private bool EffigyMachine(Fsm fsm) => EffigyRound && FindEffigy() && effigyKeys.ContainsKey(fsm);
    private bool EffigyHealthReady()
    {
        if (!FindEffigy()) return false;
        if (effigyReady) return true;
        var summon = effigyMachines["summon"];
        if (EffigyFlow.Initializing(summon.ActiveStateName) || summon.FsmVariables.FindFsmGameObject("Battle Gates")?.Value == null) return false;
        foreach (var pair in effigyMachines.Where(p => EffigyFlow.DamageTarget(p.Key)))
        {
            if (pair.Key != "core" && EffigyFlow.Initializing(pair.Value.ActiveStateName)) return false;
            var hp = pair.Value.FsmVariables.FindFsmInt("HP");
            if (hp == null || hp.Value <= 0) return false;
        }
        foreach (var pair in effigyMachines.Where(p => EffigyFlow.DamageTarget(p.Key)))
        {
            var hp = pair.Value.FsmVariables.FindFsmInt("HP");
            int original = hp.Value; hp.Value = PartyHealth.ScaledHp(original, RoundHealthScale);
            foreach (var compare in pair.Value.FsmStates.SelectMany(s => s.Actions).OfType<IntCompare>())
            {
                if (compare.integer1?.Name != "Total Times Hit" || compare.integer2 == null || compare.integer2.IsNone) continue;
                if (!effigyHitCaps.ContainsKey(compare.integer2)) effigyHitCaps.Add(compare.integer2, compare.integer2.Value);
                // The native condition is strictly greater-than: 11 means 12 hits.
                compare.integer2.Value = PartyHealth.ScaledHp(effigyHitCaps[compare.integer2] + 1, RoundHealthScale) - 1;
            }
            Logger.LogInfo("EFFIGY HP target=" + pair.Key + "; base=" + original + "; scaled=" + hp.Value + "; players=" + roster.Length);
        }
        int total = effigyMachines.Where(p => p.Key.StartsWith("arm-", StringComparison.Ordinal)).Sum(p => p.Value.FsmVariables.FindFsmInt("HP").Value);
        summon.FsmVariables.FindFsmInt("Lanterns Total HP").Value = total;
        summon.FsmVariables.FindFsmInt("Lanterns Half HP").Value = total / 2;
        effigyReady = true;
        Logger.LogInfo("EFFIGY load ready via seven native FSMs; no HealthManager required; attempt=" + attempt);
        return true;
    }
    private bool EffigyEndEvidence()
    {
        if (!EffigyRound || !effigyReady || !FindEffigy()) return false;
        var summon = effigyMachines["summon"];
        var core = effigyMachines["core"];
        return EffigyFlow.Terminal(summon.ActiveStateName, summon.FsmVariables.FindFsmInt("Shell Pieces").Value,
            summon.FsmVariables.FindFsmBool("Core Exposed").Value, core.FsmVariables.FindFsmInt("HP").Value,
            core.FsmVariables.FindFsmInt("Total Times Hit").Value, PartyHealth.ScaledHp(30, RoundHealthScale));
    }
    private void TickEffigy()
    {
        if (!EffigyRound || !Authority || mode != Phase.Fighting || !FindEffigy() || Time.unscaledTime < nextEffigyFrame) return;
        nextEffigyFrame = Time.unscaledTime + 0.5f;
        foreach (var pair in effigyMachines) PublishEffigyFsm(pair.Key, pair.Value.Fsm, pair.Value.ActiveStateName, false);
    }
    private void PublishEffigyFsm(string key, Fsm fsm, string state, bool transition)
    {
        if (effigyFsmSequence == uint.MaxValue) { Abort("炽焰之父同步序号用尽"); return; }
        // Spawn Fireball chooses a clockwise/counter-clockwise curve inside
        // OnEnter. Choose once before publishing so guests use the same arc.
        if (key == "summon" && state == "Spawn Fireball" && transition)
            fsm.Variables.FindFsmFloat("Angle Shift").Value = UnityEngine.Random.value < 0.5f ? -90 : 90;
        var numbers = new JObject(); var booleans = new JObject();
        foreach (var v in fsm.Variables.FloatVariables.Take(128)) if (FiniteDecision(v.Value)) numbers[v.Name] = v.Value;
        foreach (var v in fsm.Variables.IntVariables.Take(128)) numbers["#" + v.Name] = v.Value;
        foreach (var v in fsm.Variables.BoolVariables.Take(128)) booleans[v.Name] = v.Value;
        var aimer = fsm.Variables.FindFsmGameObject("Aimer")?.Value;
        Send(new JObject { ["kind"] = "effigy-fsm", ["key"] = key, ["seq"] = ++effigyFsmSequence,
            ["state"] = state, ["transition"] = transition, ["numbers"] = numbers, ["booleans"] = booleans,
            ["aimer"] = aimer == null ? null : new JArray(aimer.transform.position.x, aimer.transform.position.y, aimer.transform.position.z) });
    }
    private void ReceiveEffigyFsm(JObject packet)
    {
        string key = packet.Value<string>("key") ?? "", state = packet.Value<string>("state") ?? "";
        uint seq = packet.Value<uint>("seq");
        if (!EffigyRound || !FindEffigy() || !effigyMachines.TryGetValue(key, out var machine) || seq == 0
            || effigyFsmReceived.TryGetValue(key, out uint previous) && seq <= previous || state.Length > 128
            || !machine.FsmStates.Any(s => s.Name == state) || packet["transition"]?.Type != JTokenType.Boolean
            || packet["numbers"] is not JObject numbers || packet["booleans"] is not JObject booleans
            || numbers.Count > 256 || booleans.Count > 128
            || numbers.Properties().Any(p => p.Name.Length > 128 || (p.Value.Type != JTokenType.Integer && p.Value.Type != JTokenType.Float) || !FiniteDecision(p.Value.Value<float>()))
            || booleans.Properties().Any(p => p.Name.Length > 128 || p.Value.Type != JTokenType.Boolean)) return;
        Vector3 aimerPosition = default;
        if (packet["aimer"]?.Type != JTokenType.Null && !ReadEffectVector(packet, "aimer", out aimerPosition)) return;
        effigyFsmReceived[key] = seq;
        bool transition = packet.Value<bool>("transition");
        if (key == "summon" && !EffigyIntro(state)) EndEffigyRoar();
        // Same-state recovery updates HP/phase flags, but never re-enters an
        // action, replays a hit, or rewinds a timed summon.
        foreach (var p in numbers.Properties())
        {
            if (p.Name.StartsWith("#", StringComparison.Ordinal)) { var v = machine.FsmVariables.FindFsmInt(p.Name.Substring(1)); if (v != null) v.Value = p.Value.Value<int>(); }
            else { var v = machine.FsmVariables.FindFsmFloat(p.Name); if (v != null) v.Value = p.Value.Value<float>(); }
        }
        foreach (var p in booleans.Properties()) { var v = machine.FsmVariables.FindFsmBool(p.Name); if (v != null) v.Value = p.Value.Value<bool>(); }
        var aimer = machine.FsmVariables.FindFsmGameObject("Aimer")?.Value;
        if (aimer != null && packet["aimer"]?.Type != JTokenType.Null) aimer.transform.position = aimerPosition;
        if (!transition && machine.ActiveStateName == state) return;
        effigyApplying = machine.Fsm; effigyEntry = state; effigyEntryPending = true;
        try { machine.Fsm.SetState(state); }
        finally { effigyApplying = null; effigyEntry = ""; effigyEntryPending = false; }
    }
    private bool EffigyTransition(Fsm fsm, FsmState? next)
    {
        if (mode == Phase.Loading && effigyReady)
        {
            // The hero may enter the start range while the peer is loading.
            // Hold that real transition instead of losing its one-shot ENTER.
            if (next != null && !effigyDeferred.ContainsKey(fsm)) effigyDeferred.Add(fsm, next.Name);
            return RejectLocalTransition(fsm);
        }
        if (mode != Phase.Fighting) return true;
        if (Authority)
        {
            if (next != null) PublishEffigyFsm(effigyKeys[fsm], fsm, next.Name, true);
            return true;
        }
        if (ReferenceEquals(fsm, effigyApplying) && effigyEntryPending && next?.Name == effigyEntry)
        { effigyEntryPending = false; return true; }
        return RejectLocalTransition(fsm);
    }
    private void ReleaseEffigy()
    {
        if (!EffigyRound) return;
        var pending = effigyDeferred.ToArray(); effigyDeferred.Clear();
        if (!Authority) return;
        foreach (var item in pending) if (item.Key.GameObject != null) item.Key.SetState(item.Value);
        nextEffigyFrame = 0;
    }
    private static bool EffigyDamage(ReceivedDamageBase __instance, HitInstance __0, ref IHitResponder.HitResponse __result)
    {
        if (!Self.EffigyRound || !Self.FindEffigy() || !Self.effigyKeys.TryGetValue(__instance.Fsm, out string key)) return true;
        __result = IHitResponder.Response.None;
        if (Self.mode != Phase.Fighting) return false;
        if (Self.Authority) return true;
        if (!EffigyFlow.DamageTarget(key)) return false;
        if (!__0.IsHeroDamage || !__instance.CanRespondToHit(__0) || Self.effigyHitSequence == uint.MaxValue) return false;
        Self.Send(new JObject { ["kind"] = "effigy-hit", ["seq"] = ++Self.effigyHitSequence, ["key"] = key,
            ["damage"] = __0.DamageDealt, ["direction"] = __0.Direction, ["magnitude"] = __0.MagnitudeMultiplier,
            ["attack"] = (int)__0.AttackType, ["first"] = __0.IsFirstHit });
        // Preserve the native contact response; only the host mutates the
        // shell/core counters and emits the subsequent phase transitions.
        __result = IHitResponder.Response.GenericHit; return false;
    }
    private void ReceiveEffigyHit(JObject packet, ulong sender)
    {
        string key = packet.Value<string>("key") ?? "";
        int damage = packet.Value<int>("damage"), attack = packet.Value<int>("attack");
        float direction = packet.Value<float>("direction"), magnitude = packet.Value<float>("magnitude");
        if (!EffigyRound || !FindEffigy() || sender == Me || !Enum.IsDefined(typeof(AttackTypes), attack)
            || packet["first"]?.Type != JTokenType.Boolean || !effigyMachines.TryGetValue(key, out var machine)
            || !effigyHits.Accept(key, packet.Value<uint>("seq"), sender, roster, damage, direction, magnitude)) return;
        var players = Api("remotePlayers") as IDictionary;
        var player = players?[new CSteamID(sender)] as Component;
        if (player == null) return;
        var collider = machine.FsmVariables.FindFsmGameObject("Collider")?.Value?.GetComponent<Collider2D>();
        if (collider == null || !collider.isActiveAndEnabled) return;
        var hit = new HitInstance { Source = player.gameObject, DamageDealt = damage, Direction = direction, MagnitudeMultiplier = magnitude,
            AttackType = (AttackTypes)attack, IsFirstHit = packet.Value<bool>("first"), IsHeroDamage = true, Multiplier = 1, SilkGeneration = HitSilkGeneration.None };
        // Use the active native responder, including first-hit restrictions
        // and its own 0.1s core recovery; never subtract HP by hand.
        foreach (var action in machine.Fsm.ActiveState.Actions.OfType<ReceivedDamageBase>().ToArray())
            if (action.Enabled && action.CanRespondToHit(hit)) action.Hit(hit);
    }
    private static bool EffigyCurve(RandomFloatEither __instance)
    {
        if (!Self.EffigyRound || Self.mode != Phase.Fighting || __instance.Fsm?.ActiveStateName != "Spawn Fireball"
            || !Self.FindEffigy() || !ReferenceEquals(__instance.Fsm, Self.effigyMachines["summon"].Fsm)
            || __instance.storeResult?.Name != "Angle Shift") return true;
        __instance.storeResult.Value = __instance.Fsm.Variables.FindFsmFloat("Angle Shift").Value;
        __instance.Finish(); return false;
    }
    private void ClearEffigy()
    {
        if (!Authority) EndEffigyRoar();
        foreach (var pair in effigyHitCaps) pair.Key.Value = pair.Value;
        effigyHitCaps.Clear(); effigyMachines.Clear(); effigyKeys.Clear(); effigyFsmReceived.Clear(); effigyDeferred.Clear(); effigyHits.Clear();
        effigyFsmSequence = effigyHitSequence = 0; nextEffigyScan = nextEffigyFrame = 0; effigyReady = false;
        effigyApplying = null; effigyEntry = ""; effigyEntryPending = false;
    }
    private static bool EffigyIntro(string state) => state == "Init" || state == "Set HP" || state == "Dormant"
        || state == "Close Gates" || state == "Intro" || state == "Intro Quick";
    private void EndEffigyRoar()
    {
        if (!effigyMachines.TryGetValue("summon", out var machine) || machine == null) return;
        // Finish the exact native START emitter, including ROAR EXIT. A
        // replicated next state may arrive before the delayed Stop action.
        foreach (var action in machine.FsmStates.Where(s => s.Name == "Intro" || s.Name == "Intro Quick")
            .SelectMany(s => s.Actions).OfType<StartRoarEmitter>())
        {
            var emitter = Value(action, "roarEmitter") as GameObject;
            if (emitter == null) continue;
            FSMUtility.SendEventToGameObject(emitter, "END");
            if (HeroController.SilentInstance != null) FSMUtility.SendEventToGameObject(HeroController.SilentInstance.gameObject, "ROAR EXIT");
            Set(action, "roarEmitter", null);
            Logger.LogInfo("EFFIGY completed native intro roar cleanup on host phase advance");
        }
    }
}
