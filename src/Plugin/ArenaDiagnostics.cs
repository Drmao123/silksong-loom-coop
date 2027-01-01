using System;
using System.Linq;
using HutongGames.PlayMaker;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private string diagnosticAttempt = "";
    private float arenaDiagnosticAt;
    private int arenaDiagnosticCount;
    private void TickArenaDiagnostics()
    {
        string boss = command?.Value<string>("boss") ?? "";
        if (!Round || (boss != "last_judge" && boss != "bell_beast")) return;
        if (diagnosticAttempt != attempt)
        { diagnosticAttempt = attempt; arenaDiagnosticCount = 0; arenaDiagnosticAt = Time.unscaledTime + 5; }
        if (arenaDiagnosticCount >= 3 || Time.unscaledTime < arenaDiagnosticAt || Scene != arenaScene) return;
        arenaDiagnosticCount++; arenaDiagnosticAt = Time.unscaledTime + 10;
        Logger.LogInfo("ARENA DIAG boss=" + boss + "; attempt=" + attempt + "; authority=" + Authority
            + "; mode=" + mode + "; native=" + State + "; scene=" + Scene);
        foreach (var health in BossComponents().Take(8))
        {
            var go = health.gameObject;
            var avatar = go.GetComponent(T("SilksongMultiplayer.EnemyAvatar"));
            Logger.LogInfo("ARENA DIAG health=" + go.name + "; active=" + go.activeInHierarchy
                + "; local=" + go.activeSelf + "; hp=" + Value(health, "hp") + "; position=" + go.transform.position
                + "; avatar=" + (avatar == null ? "none" : Value(avatar, "isOwner") + "/" + Value(avatar, "disConnect"))
                + "; renderers=" + string.Join(",", go.GetComponentsInChildren<Renderer>(true).Take(8).Select(r => r.enabled.ToString())));
        }
        foreach (var fsm in UnityEngine.Object.FindObjectsByType<PlayMakerFSM>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(f => f != null && IsArenaObject(f.gameObject))
            .Where(f => f.transform.root.name.IndexOf("Boss", StringComparison.OrdinalIgnoreCase) >= 0
                || f.transform.root.name.IndexOf("Judge", StringComparison.OrdinalIgnoreCase) >= 0
                || f.gameObject.GetComponent<HealthManager>() != null).Take(40))
            Logger.LogInfo("ARENA DIAG fsm=" + fsm.transform.root.name + "/" + fsm.gameObject.name + "::" + fsm.FsmName
                + "; state=" + fsm.ActiveStateName + "; enabled=" + fsm.enabled + "; active=" + fsm.gameObject.activeInHierarchy);
    }
}
