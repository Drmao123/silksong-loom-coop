using System;
using System.Collections.Generic;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private readonly HashSet<Component> scaledHealth = new();
    private float RoundHealthScale => command?.Value<float>("healthScale") ?? 1f;
    private static float RoomBossBonus => Convert.ToSingle(Api("BossHPmultiplier"));
    private static float RoomBossScale(int count) => PartyHealth.FromRoomBonus(count, RoomBossBonus);
    private static void NeutralizeNativeScaling(GameObject obj)
    {
        var dummy = obj.GetComponent(T("SilksongMultiplayer.Dummy"));
        if (dummy == null) return;
        if (Convert.ToSingle(Value(dummy, "damageMultiplier")) != 1f) Set(dummy, "OverflowDamage", 0f);
        Set(dummy, "damageMultiplier", 1f);
    }
    private static bool ApplyNativeHpMultiplier(Component __instance)
    {
        if (!Self.Round || !Self.IsArenaObject(__instance.gameObject)) return true;
        // XvX normally increases effective HP by dividing incoming damage.
        // This round changes actual HP, so applying both would scale twice.
        NeutralizeNativeScaling(__instance.gameObject); return false;
    }
    private void ScaleBossHealth(Component health)
    {
        if (!Round || (mode != Phase.Loading && mode != Phase.Fighting) || State != "Fight" || scaledHealth.Contains(health)) return;
        if (GeometryBoss == "great_conchflies" && health.gameObject.name == "Driller B"
            && Value(health, "sendDamageTo") is Component receiver && receiver != null)
        {
            // B is a one-HP native proxy forwarding damage into A. Scale the
            // real receiver once; keep this sentinel for their sum-HP checker.
            NeutralizeNativeScaling(health.gameObject); scaledHealth.Add(health);
            Logger.LogInfo("PARTY HP native proxy=Driller B; receiver=" + receiver.gameObject.name + "; sentinel preserved");
            return;
        }
        int hp = Convert.ToInt32(Value(health, "hp"));
        if (hp <= 0) return;
        int initial = Convert.ToInt32(Value(health, "initHp"));
        int scaled = PartyHealth.ScaledHp(hp, RoundHealthScale);
        Set(health, "hp", scaled);
        Set(health, "initHp", PartyHealth.ScaledHp(initial > 0 ? initial : hp, RoundHealthScale));
        phaseHealthScales[health] = RoundHealthScale;
        NeutralizeNativeScaling(health.gameObject); scaledHealth.Add(health);
        Logger.LogInfo("PARTY HP players=" + roster.Length + "; factor=" + RoundHealthScale + "; boss=" + health.gameObject.name
            + "; base=" + hp + "; scaled=" + scaled + "; attempt=" + attempt);
    }
    private static void ScaleBossHealing(Component __instance, ref int __0, ref int __1)
    {
        float scale = Self.PhaseScale(__instance);
        if (scale == 1) return;
        __0 = PhaseHealth.Delta(__0, scale);
        __1 = PhaseHealth.Threshold(__1, scale);
    }
}
