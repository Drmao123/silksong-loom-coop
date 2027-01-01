using System;
using HarmonyLib;
using LoomCoop.Core;
using UnityEngine;

namespace LoomCoop;

public sealed class HitEffectProbe : MonoBehaviour, IHitEffectReciever
{
    public int Count;
    public void ReceiveHitEffect(HitInstance hit) => Count++;
}
public sealed partial class Bridge
{
    private Component? damageProbe;
    private bool runHitRegression, hitRegressionDone;
    private float hitRegressionAt;
    private void TickHitRegression()
    {
        if (!runHitRegression || hitRegressionDone || mode != Phase.Lobby || State != "Lobby") return;
        if (hitRegressionAt == 0) hitRegressionAt = Time.unscaledTime + 10;
        if (Time.unscaledTime < hitRegressionAt) return;
        hitRegressionDone = true;
        var player = PlayerData.instance;
        var hero = HeroController.instance;
        int silk = player.silk, parts = player.silkParts;
        object hunter = Value(hero, "hunterUpgState")!;
        var target = new GameObject("LoomCoop_Presentation_Regression");
        target.SetActive(false);
        try
        {
            var probe = target.AddComponent<HitEffectProbe>();
            var health = target.AddComponent<HealthManager>();
            health.OnAwake();
            Call("SilksongMultiplayer.SilksongMultiplayerAPI", "SetDamageScalingToCustom", health);
            health.hp = 1; damageProbe = health;
            var take = AccessTools.Method(typeof(HealthManager), "TakeDamage");
            foreach (var test in new[] { (AttackTypes.Nail, HitSilkGeneration.Full, true, 1),
                (AttackTypes.Nail, HitSilkGeneration.FirstHit, false, 0),
                (AttackTypes.Nail, HitSilkGeneration.FirstHit, true, 1),
                (AttackTypes.Nail, HitSilkGeneration.None, true, 0),
                (AttackTypes.Spell, HitSilkGeneration.None, true, 0) })
            {
                player.silk = 0; player.silkParts = 0; probe.Count = 0;
                var hit = new HitInstance { Source = hero.gameObject, DamageDealt = 9999, AttackType = test.Item1,
                    Multiplier = 1, MagnitudeMultiplier = 0, DamageScalingLevel = 1, IsHeroDamage = true,
                    SilkGeneration = test.Item2, IsFirstHit = test.Item3 };
                take.Invoke(health, new object[] { hit });
                if (health.hp != 1 || health.isDead || player.silk != test.Item4 || probe.Count != 1)
                    throw new InvalidOperationException("HIT REGRESSION failed: " + test.Item1 + "/" + test.Item2
                        + "; hp=" + health.hp + "; silk=" + player.silk + "; effects=" + probe.Count);
                Logger.LogInfo("HIT REGRESSION native-client " + test.Item1 + "/" + test.Item2 + "/first=" + test.Item3
                    + ": PASS; hp=1; dead=False; silk=" + player.silk + "; effects=1");
            }
            // The observer entry point is the receiver only, never TakeDamage.
            player.silk = 0; probe.Count = 0;
            ((IHitEffectReciever)probe).ReceiveHitEffect(new HitInstance { SilkGeneration = HitSilkGeneration.None });
            if (probe.Count != 1 || health.hp != 1 || player.silk != 0) throw new InvalidOperationException("Observer feedback mutated gameplay state");
            Logger.LogInfo("HIT REGRESSION observer effects: PASS; hp=1; silk=0; no TakeDamage invoked");
        }
        finally
        {
            damageProbe = null; player.silk = silk; player.silkParts = parts;
            Set(hero, "hunterUpgState", hunter);
            GameCameras.instance.silkSpool.RefreshSilk(SilkSpool.SilkAddSource.Normal, SilkSpool.SilkTakeSource.Normal);
            UnityEngine.Object.Destroy(target);
        }
    }
}
