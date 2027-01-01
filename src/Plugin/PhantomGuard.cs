using System;
using System.Collections.Generic;
using System.Linq;
using LoomCoop.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private static readonly string[] phantomGuardFields = { "invincible", "piercable", "immuneToNailAttacks", "immuneToExplosions",
        "immuneToBeams", "immuneToHunterWeapon", "immuneToCoal", "immuneToTraps", "immuneToWater", "immuneToSpikes", "immuneToLava", "doNotGiveSilk" };
    private readonly Dictionary<string, JObject> phantomGuards = new();
    private string phantomGuardSignature = "";
    private float nextPhantomGuard, phantomGuardReceived = -999;
    private void TickPhantomGuard(bool force = false)
    {
        if (!ReconcilePhantom || !Authority || (mode != Phase.Loading && mode != Phase.Fighting)
            || (!force && Time.unscaledTime < nextPhantomGuard)) return;
        nextPhantomGuard = Time.unscaledTime + 0.1f;
        var rows = new JArray();
        foreach (var boss in BossComponents().Take(8))
        {
            var row = new JObject { ["name"] = boss.gameObject.name, ["direction"] = Convert.ToInt32(Value(boss, "invincibleFromDirection")) };
            foreach (string field in phantomGuardFields) row[field] = (bool)Value(boss, field)!;
            rows.Add(row);
        }
        if (rows.Count == 0) return;
        string signature = rows.ToString(Formatting.None);
        // Constant profiles get a half-second heartbeat; changed phases are
        // sent promptly. No per-hit/per-frame logging or disk writes.
        if (!force && signature == phantomGuardSignature && Time.unscaledTime - phantomGuardReceived < 0.5f) return;
        phantomGuardSignature = signature; phantomGuardReceived = Time.unscaledTime;
        Send(new JObject { ["kind"] = "phantom-guard", ["guards"] = rows });
    }
    private void ReceivePhantomGuard(JObject packet)
    {
        if (!ReconcilePhantom || packet["guards"] is not JArray guards || guards.Count > 8) return;
        var accepted = new Dictionary<string, JObject>();
        foreach (var row in guards.OfType<JObject>())
        {
            string name = row.Value<string>("name") ?? "";
            int direction = row.Value<int>("direction");
            if (name.Length == 0 || name.Length > 256 || direction < 0 || direction > 10
                || phantomGuardFields.Any(f => row[f]?.Type != JTokenType.Boolean)) return;
            accepted[name] = (JObject)row.DeepClone();
        }
        phantomGuards.Clear(); foreach (var pair in accepted) phantomGuards[pair.Key] = pair.Value;
        phantomGuardReceived = Time.unscaledTime;
    }
    private void ApplyPhantomGuard(HealthManager health)
    {
        if (Time.unscaledTime - phantomGuardReceived > 1.5f || !phantomGuards.TryGetValue(health.gameObject.name, out var row)) return;
        // Refresh just before native Hit decides block/immune/silk eligibility.
        // Do not override genuine host invulnerability or grant client damage.
        foreach (string field in phantomGuardFields) Set(health, field, row.Value<bool>(field));
        health.InvincibleFromDirection = row.Value<int>("direction");
    }
}
