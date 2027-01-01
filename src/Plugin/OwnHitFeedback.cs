using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private sealed class PredictedHit
    {
        public string Target = "";
        public int SourceId, Frame;
        public float Created;
        public HitInstance Hit;
        public bool HealthSeen, SendSeen, Presented;
        public uint Request;
    }
    private readonly List<PredictedHit> predictedHits = new();
    private readonly HitReceiptWindow ownHitReceipts = new();
    private PredictedHit? localHitContext, sendingHitContext;
    private uint damageRequestSequence;
    private HitContextFlags? receivedHitContext;
    private int recoveredHits;
    // Reconciliation stays limited to the reported bosses with local guard
    // FSMs; host confirmation never bypasses an actual host-side immune hit.
    private bool ReconcilePhantom => Round && BossCompatibility.HitRecovery(command?.Value<string>("boss"));
    private void PatchOwnHitFeedback()
    {
        harmony.Patch(AccessTools.Method(typeof(HealthManager), "Hit", new[] { typeof(HitInstance) }),
            prefix: new HarmonyMethod(typeof(Bridge), nameof(TrackHealthHit)) { priority = Priority.First },
            finalizer: new HarmonyMethod(typeof(Bridge), nameof(EndHealthHit)));
        harmony.Patch(AccessTools.Method(T("SilksongMultiplayer.NetworkDataSender"), "SendTargetEnemyTakeDamageData"),
            prefix: new HarmonyMethod(typeof(Bridge), nameof(TrackDamageRequest)) { priority = Priority.First },
            finalizer: new HarmonyMethod(typeof(Bridge), nameof(EndDamageRequest)));
        Patch("HeroController", "NailHitEnemy", nameof(AllowLocalNailResource), null, new[] { typeof(HealthManager), typeof(HitInstance) });
    }
    private static bool AllowLocalNailResource() => !(Self.ReconcilePhantom && Self.Authority && Self.damageSender != 0);
    private PredictedHit PairHit(string target, HitInstance hit, bool health)
    {
        int source = hit.Source == null ? 0 : hit.Source.GetInstanceID();
        predictedHits.RemoveAll(p => Time.unscaledTime - p.Created > 10);
        var pair = predictedHits.LastOrDefault(p => p.Target == target && p.SourceId == source && p.Frame == Time.frameCount
            && (health ? !p.HealthSeen : !p.SendSeen));
        if (pair == null)
        {
            if (predictedHits.Count >= 512) predictedHits.RemoveAt(0);
            pair = new PredictedHit { Target = target, SourceId = source, Frame = Time.frameCount, Created = Time.unscaledTime, Hit = hit };
            predictedHits.Add(pair);
        }
        if (health) pair.HealthSeen = true; else pair.SendSeen = true;
        return pair;
    }
    private static void TrackHealthHit(HealthManager __instance, ref HitInstance __0, out PredictedHit? __state)
    {
        __state = Self.localHitContext;
        if (!Self.ReconcilePhantom || !Self.IsArenaObject(__instance.gameObject)) return;
        if (Self.Authority && Self.rawDispatch && Self.damageSender != 0 && Self.receivedHitContext.HasValue)
        {
            var flags = Self.receivedHitContext.Value;
            __0.IsFirstHit = flags.HasFlag(HitContextFlags.First);
            __0.IsNailTag = flags.HasFlag(HitContextFlags.NailTag);
            __0.IsHarpoon = flags.HasFlag(HitContextFlags.Harpoon);
            __0.IgnoreInvulnerable = flags.HasFlag(HitContextFlags.IgnoreInvulnerable);
            __0.IgnoreBlock = flags.HasFlag(HitContextFlags.IgnoreBlock);
            __0.RageHit = flags.HasFlag(HitContextFlags.Rage);
            __0.ForceNotWeakHit = flags.HasFlag(HitContextFlags.ForceNotWeak);
            // Remote attacks never award silk to the host.
            __0.SilkGeneration = HitSilkGeneration.None;
            return;
        }
        if (!Self.Authority && !Self.rawDispatch && __0.IsHeroDamage)
        {
            Self.ApplyPhantomGuard(__instance);
            Self.localHitContext = Self.PairHit(__instance.gameObject.name, __0, true);
        }
    }
    private static void EndHealthHit(PredictedHit? __state) => Self.localHitContext = __state;
    private static void TrackDamageRequest(string __0, HitInstance __1, out PredictedHit? __state)
    {
        __state = Self.sendingHitContext;
        if (Self.ReconcilePhantom && !Self.Authority && !Self.rawDispatch && Self.mode == Phase.Fighting && __1.IsHeroDamage)
            Self.sendingHitContext = Self.PairHit(__0, __1, false);
    }
    private static void EndDamageRequest(PredictedHit? __state) => Self.sendingHitContext = __state;
    private byte[] AddHitContext(byte[] data, uint request)
    {
        var local = sendingHitContext;
        if (!ReconcilePhantom || Authority || local == null || data[0] != 8) return data;
        local.Request = request;
        ownHitReceipts.Register(request, local.Target, Time.unscaledTime, local.Presented);
        HitInstance hit = local.Hit;
        var flags = (hit.IsFirstHit ? HitContextFlags.First : 0) | (hit.IsNailTag ? HitContextFlags.NailTag : 0)
            | (hit.IsHarpoon ? HitContextFlags.Harpoon : 0) | (hit.IgnoreInvulnerable ? HitContextFlags.IgnoreInvulnerable : 0)
            | (hit.IgnoreBlock ? HitContextFlags.IgnoreBlock : 0) | (hit.RageHit ? HitContextFlags.Rage : 0)
            | (hit.ForceNotWeakHit ? HitContextFlags.ForceNotWeak : 0);
        return HitContextTrailer.Append(data, flags);
    }
    private void NoteLocalPresentation(Component health, HitInstance hit)
    {
        var local = localHitContext;
        if (!ReconcilePhantom || local == null || local.Target != health.gameObject.name) return;
        local.Presented = true;
        if (local.Request != 0) ownHitReceipts.Presented(local.Request);
        // The HP/death tail is host-only, but its notification to the attacking
        // Source is part of the player's move lifecycle (e.g. harpoon follow-up).
        // Do not drop it together with enemy HP/stun/death mutations.
        if (hit.Source != null && hit.IsHeroDamage)
            FSMUtility.SendEventToGameObject(hit.Source, "DEALT NONLETHAL DAMAGE");
    }
    private void RecoverOwnHit(HitVisual visual, JObject packet, ulong sender)
    {
        if (!ReconcilePhantom || visual.Attacker != Me || sender != sessionHost || !visual.Valid()) return;
        uint request = packet.Value<uint>("request");
        var local = predictedHits.FirstOrDefault(p => p.Request == request && request != 0 && p.Target == visual.Target);
        if (local == null || (int)local.Hit.AttackType != visual.Attack) return;
        var result = ownHitReceipts.Confirm(request, visual.Target, sender, sessionHost, Time.unscaledTime);
        if (result != HitConfirmation.Recover) return;
        var hero = HeroController.SilentInstance;
        if (hero == null || hero.cState.dead || (bool)Api("KnockedDown")) return;
        var target = GameObject.Find(local.Target);
        var health = target == null ? null : target.GetComponent<HealthManager>();
        if (health == null) return;
        HitInstance hit = local.Hit;
        bool silkEligible = packet.Value<bool>("silkEligible");
        // Replay only the missing attacker's native presentation/resource
        // segment. This preserves Reaper's normal bundle payout instead of
        // inventing a direct +silk rule; skills with SilkGeneration.None stay so.
        // TakeDamage's HP/stun/death tail is still stopped by our transpiler,
        // and Dummy.Hit is never called (no second network damage request).
        var previous = localHitContext;
        var originals = phantomGuardFields.Where(f => f.StartsWith("immuneTo", StringComparison.Ordinal) || f == "doNotGiveSilk")
            .ToDictionary(f => f, f => (bool)Value(health, f)!);
        if (hit.Source == null) hit.Source = hero.gameObject;
        try
        {
            localHitContext = local;
            foreach (string field in originals.Keys) Set(health, field, field == "doNotGiveSilk" && !silkEligible);
            AccessTools.Method(typeof(HealthManager), "TakeDamage").Invoke(health, new object[] { hit });
        }
        finally
        {
            foreach (var pair in originals) if (health != null) Set(health, pair.Key, pair.Value);
            localHitContext = previous;
        }
        local.Presented = true;
        if (++recoveredHits <= 4)
            Logger.LogInfo("HIT RECOVERY host-confirmed hit; boss=" + command?.Value<string>("boss") + "; request=" + request + "; silkEligible=" + silkEligible);
    }
    private void ClearHitReconciliation()
    {
        predictedHits.Clear(); ownHitReceipts.Clear(); localHitContext = sendingHitContext = null;
        damageRequestSequence = 0; receivedHitContext = null; recoveredHits = 0;
        phantomGuards.Clear(); phantomGuardSignature = ""; nextPhantomGuard = 0; phantomGuardReceived = -999;
    }
}
