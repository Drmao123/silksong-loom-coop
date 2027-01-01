using System;
using System.Collections.Generic;
using System.Linq;
using HutongGames.PlayMaker;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LoomCoop;

public sealed partial class Bridge
{
    private uint cageSequence;
    private readonly Dictionary<string, uint> cageApplied = new();
    private readonly Dictionary<string, float> cageX = new();
    private bool CageRound => Round && command?.Value<string>("boss") == "savage_beastfly";
    private void PatchCageDecisions()
    {
        Patch("HutongGames.PlayMaker.Actions.RandomFloat", "OnEnter", null, nameof(CageRandomPosition));
        Patch("HutongGames.PlayMaker.Actions.GetRandomChild", "OnEnter", null, nameof(CageEnemySelected));
    }
    private static void CageRandomPosition(FsmStateAction __instance)
    {
        if (!Self.CageRound || Self.mode != Phase.Fighting || __instance.Fsm?.GameObject == null) return;
        var obj = __instance.Fsm.GameObject;
        var result = Value(__instance, "storeResult") as FsmFloat;
        if (!Self.IsArenaObject(obj) || !obj.name.StartsWith("Enemy Summon Cage (", StringComparison.Ordinal) || result?.Name != "X Pos") return;
        string? path = RelativeDecisionPath(obj.transform.root, obj.transform);
        if (path == null) return;
        if (Self.Authority)
        {
            if (!Self.NextCageSequence()) return;
            Self.Send(new JObject { ["kind"] = "cage-plan", ["seq"] = Self.cageSequence,
                ["scene"] = obj.scene.name, ["root"] = obj.transform.root.name, ["path"] = path, ["x"] = result.Value });
        }
        else if (Self.cageX.TryGetValue(path, out float x)) result.Value = x;
    }
    private static void CageEnemySelected(FsmStateAction __instance)
    {
        if (!Self.CageRound || !Self.Authority || Self.mode != Phase.Fighting || __instance.Fsm?.GameObject == null
            || __instance.Fsm.GameObject.name != "Summon Enemies" || !Self.IsArenaObject(__instance.Fsm.GameObject)) return;
        var enemy = (Value(__instance, "storeResult") as FsmGameObject)?.Value;
        var point = __instance.Fsm.Variables.FindFsmGameObject("Summon Point")?.Value;
        if (enemy == null || point == null || enemy.transform.parent?.name != "Summon Enemies") return;
        string? path = RelativeDecisionPath(enemy.transform.root, enemy.transform);
        if (path == null || !Self.NextCageSequence()) return;
        Vector3 p = point.transform.position;
        Self.Send(new JObject { ["kind"] = "cage-summon", ["seq"] = Self.cageSequence,
            ["scene"] = enemy.scene.name, ["root"] = enemy.transform.root.name, ["path"] = path,
            ["position"] = new JArray(p.x, p.y, p.z) });
    }
    private bool NextCageSequence()
    {
        if (cageSequence == uint.MaxValue) { Abort("召唤序号用尽"); return false; }
        cageSequence++; return true;
    }
    private bool IsLocalCageSummoner(Fsm fsm) => CageRound && fsm.Name == "Control" && fsm.GameObject != null
        && fsm.GameObject.name == "Summon Enemies" && IsArenaObject(fsm.GameObject);
    private void ApplyCageDecision(JObject packet, bool summon)
    {
        if (!CageRound) return;
        string scene = packet.Value<string>("scene") ?? "", rootName = packet.Value<string>("root") ?? "", path = packet.Value<string>("path") ?? "";
        if (!arenaScenes.Contains(scene) || rootName.Length > 128 || path.Length == 0 || path.Length > 512
            || path.Split('/').Any(s => s.Length == 0 || s == "." || s == "..")) return;
        var loaded = SceneManager.GetSceneByName(scene);
        if (!loaded.IsValid() || !loaded.isLoaded) return;
        var roots = loaded.GetRootGameObjects().Where(g => g.name == rootName).Take(2).ToArray();
        if (roots.Length != 1) return;
        var node = roots[0].transform.Find(path);
        if (node == null || !IsArenaObject(node.gameObject)) return;
        if (summon ? node.parent?.name != "Summon Enemies" : !node.name.StartsWith("Enemy Summon Cage (", StringComparison.Ordinal)) return;
        Vector3 point = node.position;
        float x = packet.Value<float>("x");
        if (summon)
        {
            if (packet["position"] is not JArray p || p.Count != 3 || p.Any(t => t.Type != JTokenType.Float && t.Type != JTokenType.Integer)) return;
            point = new Vector3(p[0].Value<float>(), p[1].Value<float>(), p[2].Value<float>());
            if (!FiniteDecision(point.x) || !FiniteDecision(point.y) || !FiniteDecision(point.z) || node.GetComponent<HealthManager>() == null) return;
        }
        else if (!FiniteDecision(x)) return;
        uint sequence = packet.Value<uint>("seq"); string key = (summon ? "s:" : "p:") + path;
        if (sequence == 0 || cageApplied.TryGetValue(key, out uint previous) && sequence <= previous) return;
        cageApplied[key] = sequence;
        var machine = node.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "Control");
        if (machine == null) return;
        if (!summon)
        {
            cageX[path] = x;
            var variable = machine.FsmVariables.FindFsmFloat("X Pos"); if (variable != null) variable.Value = x;
            if (machine.ActiveStateName == "Pause" || machine.ActiveStateName == "Antic" || machine.ActiveStateName == "Fall")
                node.position = new Vector3(x, node.position.y, node.position.z);
            return;
        }
        node.position = point;
        var avatar = node.GetComponent(T("SilksongMultiplayer.EnemyAvatar"));
        if (avatar != null) Method(avatar.GetType(), "UpdatePosition").Invoke(avatar, new object[] { point });
        bool priorSync = (bool)Api("SyncState");
        ApiSet("SyncState", true);
        try { machine.SendEvent("SUMMON"); }
        finally { ApiSet("SyncState", priorSync); }
    }
    private void ClearCageDecisions() { cageSequence = 0; cageApplied.Clear(); cageX.Clear(); }
}
