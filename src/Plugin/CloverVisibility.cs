using System;
using System.Collections.Generic;
using System.Linq;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private readonly Dictionary<string, (Renderer[] Renderers, int Mask)> cloverVisibility = new();
    private readonly DecisionWindow cloverVisualWindow = new();
    private uint cloverVisualSequence;
    private float nextCloverVisual;
    private void TickCloverVisibility()
    {
        if (!Round || GeometryBoss != "clover_dancers" || mode != Phase.Fighting || !Authority || Time.unscaledTime < nextCloverVisual) return;
        nextCloverVisual = Time.unscaledTime + 0.1f;
        if (cloverVisualSequence == uint.MaxValue) { Abort("舞者显隐序号用尽"); return; }
        foreach (var actor in BossComponents().Where(a => DancerName(a.gameObject.name)))
        {
            var renderers = actor.GetComponents<Renderer>();
            if (renderers.Length > 8) throw new InvalidOperationException("Unsupported dancer renderer layout");
            Send(new JObject { ["kind"] = "clover-visibility", ["actor"] = actor.gameObject.name, ["seq"] = ++cloverVisualSequence,
                ["mask"] = EnabledMask(renderers, r => r.enabled), ["count"] = renderers.Length });
        }
    }
    private void ReceiveCloverVisibility(JObject packet, ulong sender)
    {
        if (GeometryBoss != "clover_dancers") return;
        string name = packet.Value<string>("actor") ?? "";
        int count = packet.Value<int>("count"), mask = packet.Value<int>("mask");
        var actor = BossComponents().FirstOrDefault(a => a.gameObject.name == name && DancerName(name));
        if (actor == null || count < 1 || count > 8 || mask < 0 || mask >= 1 << count || actor.GetComponents<Renderer>().Length != count
            || !cloverVisualWindow.Accept(name, packet.Value<uint>("seq"), sender, sessionHost)) return;
        var renderers = cloverVisibility.TryGetValue(name, out var previous) && previous.Renderers.All(r => r != null)
            ? previous.Renderers : actor.GetComponents<Renderer>();
        cloverVisibility[name] = (renderers, mask);
        ApplyCloverVisibility();
    }
    private void ApplyCloverVisibility()
    {
        if (!Round || Authority || GeometryBoss != "clover_dancers" || mode != Phase.Fighting) return;
        // Root renderers only: never turn off the actor, damage collider, or
        // normal ghost shader. Native delayed intro actions cannot hide it again.
        foreach (var state in cloverVisibility.Values)
        {
            var renderers = state.Renderers;
            for (int i = 0; i < renderers.Length && i < 8; i++) if (renderers[i] != null) renderers[i].enabled = (state.Mask & 1 << i) != 0;
        }
    }
    private void ClearCloverVisibility()
    { cloverVisibility.Clear(); cloverVisualWindow.Clear(); cloverVisualSequence = 0; nextCloverVisual = 0; }
}
