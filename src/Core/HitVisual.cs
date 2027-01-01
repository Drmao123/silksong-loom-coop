using System;
using System.Collections.Generic;
using System.Linq;

namespace LoomCoop.Core;

// Presentation only: deliberately no health, silk, death or progression fields.
public sealed class HitVisual
{
    public uint Sequence { get; set; }
    public ulong Attacker { get; set; }
    public string Target { get; set; } = "";
    public int Attack { get; set; }
    public int Element { get; set; }
    public int Effects { get; set; }
    public int Damage { get; set; }
    public float Direction { get; set; }
    public float Multiplier { get; set; } = 1;
    public float Magnitude { get; set; } = 1;
    public bool Critical { get; set; }
    public bool Rage { get; set; }
    public bool ForceNotWeak { get; set; }
    public bool Valid() => Sequence > 0 && Attacker != 0 && !string.IsNullOrEmpty(Target) && Target.Length <= 256
        && Attack >= 0 && Attack <= 255 && Element >= 0 && Effects >= 0 && Effects <= 255
        && Damage >= 0 && Damage <= 10000000 && Finite(Direction) && Math.Abs(Direction) <= 100000
        && Finite(Multiplier) && Multiplier >= 0 && Multiplier <= 10000
        && Finite(Magnitude) && Magnitude >= 0 && Magnitude <= 10000;
    private static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
}
public sealed class HitVisualWindow
{
    private uint latest;
    public bool Accept(HitVisual visual, ulong sender, ulong host, ulong local, IEnumerable<ulong> roster)
    {
        if (sender != host || !visual.Valid() || visual.Sequence <= latest || !roster.Contains(sender) || !roster.Contains(visual.Attacker)) return false;
        latest = visual.Sequence;
        // The attacking client already ran the game's original presentation.
        return visual.Attacker != local;
    }
    public void Clear() => latest = 0;
}
