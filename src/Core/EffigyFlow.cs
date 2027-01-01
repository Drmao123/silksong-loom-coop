using System;
using System.Collections.Generic;

namespace LoomCoop.Core;

public static class EffigyFlow
{
    public static readonly string[] Keys = { "summon", "core", "wobble", "arm-bl", "arm-br", "arm-tl", "arm-tr" };
    public static bool Machine(string key) => Array.IndexOf(Keys, key) >= 0;
    public static bool DamageTarget(string key) => key == "core" || key == "arm-bl" || key == "arm-br" || key == "arm-tl" || key == "arm-tr";
    public static bool Initializing(string state) => state.Length == 0 || state == "Init" || state == "Check Side"
        || state == "Check U" || state == "Check D" || state == "Set L" || state == "Set R";
    // The four broken lanterns only expose the core; they are not a victory.
    public static bool Terminal(string state, int shells, bool exposed, int coreHp, int coreHits, int hitLimit) =>
        (state == "Final Hit" || state == "Activate Collectable" || state == "Award" || state == "End")
        && shells == 0 && exposed && (coreHp <= 0 || hitLimit > 0 && coreHits >= hitLimit);
}
public sealed class EffigyHitWindow
{
    private readonly Dictionary<ulong, uint> latest = new();
    public bool Accept(string target, uint seq, ulong sender, IReadOnlyCollection<ulong> players, int damage, float direction, float magnitude)
    {
        if (!EffigyFlow.DamageTarget(target) || sender == 0 || !System.Linq.Enumerable.Contains(players, sender)
            || seq == 0 || latest.TryGetValue(sender, out uint previous) && seq <= previous
            || damage <= 0 || damage > 10000 || float.IsNaN(direction) || float.IsInfinity(direction) || Math.Abs(direction) > 3600
            || float.IsNaN(magnitude) || float.IsInfinity(magnitude) || magnitude < 0 || magnitude > 100) return false;
        latest[sender] = seq; return true;
    }
    public void Clear() => latest.Clear();
}
