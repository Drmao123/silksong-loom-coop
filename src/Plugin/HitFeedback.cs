using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using Steamworks;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private ulong damageSender;
    private uint hitVisualSequence;
    private readonly HitVisualWindow hitVisuals = new();
    private static IEnumerable<CodeInstruction> KeepClientPresentation(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var code = instructions.ToList();
        // This interface call is the last presentation operation before the
        // damage/death tail in this exact game build. Carry incoming branch
        // labels onto the guard so attacks with no effect receiver also stop.
        var anchors = code.Select((op, i) => (op, i)).Where(x => x.op.operand is MethodInfo method
            && method.Name == "ReceiveHitEffect" && method.DeclaringType?.Name == "IHitEffectReciever").ToArray();
        if (anchors.Length != 1) throw new InvalidOperationException("Unsupported TakeDamage presentation boundary; expected one hit-effect call");
        int at = anchors[0].i + 1;
        if (at >= code.Count || !code.Skip(at).Any(op => op.opcode == OpCodes.Stfld && op.operand is FieldInfo f && f.Name == "hp"))
            throw new InvalidOperationException("Unsupported TakeDamage health-write boundary");
        var resume = generator.DefineLabel();
        var first = new CodeInstruction(OpCodes.Ldarg_0);
        first.labels.AddRange(code[at].labels); code[at].labels.Clear(); code[at].labels.Add(resume);
        code.InsertRange(at, new[] { first, new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Bridge), nameof(SkipClientDamageTail))),
            new CodeInstruction(OpCodes.Brfalse, resume), new CodeInstruction(OpCodes.Ret) });
        return code;
    }
    private static bool SkipClientDamageTail(Component health, HitInstance hit)
    {
        if (ReferenceEquals(health, Self.damageProbe)) return true;
        if (!Self.Round || Self.Authority || Self.mode != Phase.Fighting || !Self.IsArenaObject(health.gameObject)) return false;
        Self.NoteLocalPresentation(health, hit); return true;
    }
    private static void EnemyDamagePresented(Component __instance, object __0, int __state)
    {
        if (!Self.Round || !Self.Authority || Self.mode != Phase.Fighting || __instance == null
            || !Self.IsArenaObject(__instance.gameObject) || Convert.ToInt32(Value(__instance, "hp")) >= __state
            || !(bool)Value(__0, "IsHeroDamage")!) return;
        var hit = Value(__instance, "lastHitInstance")!;
        ulong attacker = Self.damageSender != 0 ? Self.damageSender : Me;
        if (!Self.roster.Contains(attacker) || Self.hitVisualSequence == uint.MaxValue) return;
        var visual = new HitVisual { Sequence = ++Self.hitVisualSequence, Attacker = attacker, Target = __instance.gameObject.name,
            Attack = Convert.ToInt32(Value(hit, "AttackType")), Element = Convert.ToInt32(Value(hit, "NailElement")),
            Effects = Convert.ToInt32(Value(hit, "HitEffectsType")), Damage = Convert.ToInt32(Value(hit, "DamageDealt")),
            Direction = Convert.ToSingle(Value(hit, "Direction")), Multiplier = Convert.ToSingle(Value(hit, "Multiplier")),
            Magnitude = Convert.ToSingle(Value(hit, "MagnitudeMultiplier")), Critical = (bool)Value(hit, "CriticalHit")!,
            Rage = (bool)Value(hit, "RageHit")!, ForceNotWeak = (bool)Value(hit, "ForceNotWeakHit")! };
        if (visual.Valid())
        {
            string type = Value(__instance, "enemyType")!.ToString()!;
            bool silk = !(bool)Value(__instance, "DoNotGiveSilk")! && type != "Shade" && type != "Armoured";
            Self.Send(new JObject { ["kind"] = "hit-feedback", ["visual"] = JObject.FromObject(visual),
                ["actualDamage"] = Math.Min(__state, __state - Convert.ToInt32(Value(__instance, "hp"))), ["killed"] = Convert.ToInt32(Value(__instance, "hp")) <= 0,
                ["request"] = Self.ReconcilePhantom ? Self.damageRequestSequence : 0, ["silkEligible"] = silk });
        }
    }
    private void ApplyHitVisual(JObject packet, ulong sender)
    {
        var visual = packet["visual"]?.ToObject<HitVisual>();
        if (visual != null && visual.Attacker == Me) RecoverOwnHit(visual, packet, sender);
        if (visual != null && visual.Valid() && visual.Attacker == Me && sender == sessionHost && visual.Sequence > statsHitSequence)
        { statsHitSequence = visual.Sequence; var stats=Prop("SilksongMultiplayer.CombatStats","Instance"); int amount=packet.Value<int>("actualDamage"); if(stats!=null && amount>0 && amount<=PartyHealth.MaxHp) Method(stats.GetType(),"OnDamageDealt").Invoke(stats,new object[]{(double)amount,packet.Value<bool>("killed")}); }
        if (visual == null || !hitVisuals.Accept(visual, sender, sessionHost, Me, roster)) return;
        if (!Enum.IsDefined(T("AttackTypes"), visual.Attack) || !Enum.IsDefined(T("EnemyHitEffectsProfile+EffectsTypes"), visual.Effects)) return;
        var target = GameObject.Find(visual.Target);
        if (target == null || !IsArenaObject(target)) return;
        var health = target.GetComponent(T("HealthManager"));
        var receiver = health == null ? null : Value(health, "hitEffectReceiver");
        var remote = (IDictionary)Api("remotePlayers");
        var avatar = remote[new CSteamID(visual.Attacker)] as Component;
        if (receiver == null || avatar == null) return;
        object hit = Activator.CreateInstance(T("HitInstance"))!;
        Set(hit, "Source", avatar.gameObject); Set(hit, "DamageDealt", visual.Damage);
        Set(hit, "AttackType", Enum.ToObject(T("AttackTypes"), visual.Attack));
        Set(hit, "NailElement", Enum.ToObject(T("NailElements"), visual.Element));
        Set(hit, "HitEffectsType", Enum.ToObject(T("EnemyHitEffectsProfile+EffectsTypes"), visual.Effects));
        Set(hit, "Direction", visual.Direction); Set(hit, "Multiplier", visual.Multiplier); Set(hit, "MagnitudeMultiplier", visual.Magnitude);
        Set(hit, "CriticalHit", visual.Critical); Set(hit, "RageHit", visual.Rage); Set(hit, "ForceNotWeakHit", visual.ForceNotWeak);
        Set(hit, "SilkGeneration", Enum.Parse(T("HitSilkGeneration"), "None")); Set(hit, "IsHeroDamage", false);
        // Never invoke Hit/TakeDamage/SilkGain on observers. Only the native
        // effect receiver runs, with explicit no-silk metadata.
        AccessTools.Method(T("IHitEffectReciever"), "ReceiveHitEffect").Invoke(receiver, new[] { hit });
    }
}
