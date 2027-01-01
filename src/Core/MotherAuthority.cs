using System;
using System.Collections.Generic;
using System.Linq;

namespace LoomCoop.Core;

public static class MotherAuthority
{
    public static bool BodyMachine(string fsm) => fsm == "Control" || fsm == "Attack Control" || fsm == "Stun Control" || fsm == "Phase Control";
    public static bool Machine(string path, string fsm) => path == "Silk Boss" && BodyMachine(fsm)
        || path == "Rubble Fields" && fsm == "Rubble Timer"
        || (path == "Rubble Fields/Rubble Field L" || path == "Rubble Fields/Rubble Field M" || path == "Rubble Fields/Rubble Field R") && fsm == "FSM"
        || path.StartsWith("Strand Patterns/Pattern ", StringComparison.Ordinal)
            && (path.Split('/').Length == 2 && fsm == "silk_boss_pattern_control"
                || path.Split('/').Length == 3 && path.Split('/')[2].StartsWith("Silk Boss WebStrand", StringComparison.Ordinal) && fsm == "Control");
    public static bool Cinematic(string state) => state == "Catch" || state == "Fade Over" || state == "Shift Hero"
        || state == "Do Slash" || state == "Quick Slash" || state == "Slash End" || state == "Uncatch Hornet?";
    public static bool Catcher(string path) => path.StartsWith("Strand Patterns/Pattern ", StringComparison.Ordinal)
        && path.EndsWith("/web_strand_single/hair/hero_catcher", StringComparison.Ordinal) && path.Length <= 512
        && !path.Contains("..") && path.Split('/').Length == 6;
}
public sealed class MotherFrameWindow
{
    private readonly Dictionary<string, uint> latest = new(StringComparer.Ordinal);
    public bool Accept(string key, uint sequence, ulong sender, ulong host)
    {
        int split = key.IndexOf("::", StringComparison.Ordinal);
        if (sender == 0 || sender != host || sequence == 0 || key.Length > 512 || split <= 0
            || !MotherAuthority.Machine(key.Substring(0, split), key.Substring(split + 2))
            || latest.TryGetValue(key, out uint previous) && sequence <= previous || !latest.ContainsKey(key) && latest.Count >= 64) return false;
        latest[key] = sequence; return true;
    }
    public void Clear() => latest.Clear();
}
public sealed class MotherCatchWindow
{
    private readonly Dictionary<ulong, uint> latest = new();
    public ulong Victim { get; private set; }
    public bool Begin(ulong sender, uint sequence, ulong[] players, string path, bool colliderActive, bool standing,
        float colliderGap, float heroToContact, float peerPositionGap)
    {
        if (Victim != 0 || sender == 0 || !players.Contains(sender) || sequence == 0 || !MotherAuthority.Catcher(path)
            || latest.TryGetValue(sender, out uint old) && sequence <= old || !colliderActive || !standing
            || !Distance(colliderGap, 0.2f) || !Distance(heroToContact, 3) || !Distance(peerPositionGap, 5)) return false;
        latest[sender] = sequence; Victim = sender; return true;
    }
    private static bool Distance(float value, float limit) => !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0 && value <= limit;
    public void End() => Victim = 0;
    public void Clear() { latest.Clear(); Victim = 0; }
}
