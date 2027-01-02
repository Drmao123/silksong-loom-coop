using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace LoomCoop.Core;

public static class BossCompatibility
{
    private static readonly string[] judgeRoots = { "Chain" };
    private static readonly string[] bellRoots = { "BodyWall L", "BodyWall R", "Coil Charge Ground", "Coil Charge Roof", "Giant Centipede Head", "Giant Centipede Butt" };
    private static readonly string[] nylethRoots = { "Wall Spike L", "Wall Spike R" };
    private static readonly string[] plasmaRoots = { "Blue Whale Boss" };
    private static readonly string[] dancerRoots = { "Join Ring", "Join Glow" };
    private static readonly string[] conchRoots = { "Gates" };
    private static readonly string[] trobbioRoots = { "Gates" };
    private static readonly string[] pinstressRoots = { "Charge Effect" };
    private static readonly string[] laceRoots = { "Lace Boss2 New" };
    private static readonly string[] motherRoots = { "Strand Patterns", "Rubble Fields", "Silk Boss" };
    public static bool RootPose(string? boss, string? path) => boss == "grand_mother_silk" && path == "Silk Boss"
        || boss == "lace_2" && path == "Lace Boss2 New";
    public static string Container(string? boss) => boss == "cogwork_dancers" ? "Dancer Control"
        : boss == "last_judge" ? "Boss Scene/Last Judge" : boss == "great_conchflies" ? "Black Thread States Thread Only Variant/Normal World/Boss Scene"
        : boss == "tormented_trobbio" ? "Grand Stage Scene/Boss Scene TormentedTrobbio"
        : boss == "pinstress" ? "Pinstress Control/Pinstress Scene/Pinstress Boss"
        : boss == "clover_dancers" ? "Boss Scene/Dancer Control" : "Boss Scene";
    public static bool HitRecovery(string? boss) => boss == "phantom" || boss == "skull_tyrant" || boss == "skull_tyrant_invasion";
    public static string Scene(string? boss) => boss == "bell_eater" ? "Bellway_Centipede_Arena" : boss == "nyleth" ? "Shellwood_11b_Memory"
        : boss == "plasmalax" ? "Bay_Island_Basement_boss" : boss == "cogwork_dancers" ? "Cog_Dancers_boss"
        : boss == "tormented_trobbio" ? "Library_13" : boss == "pinstress" ? "Peak_07"
        : boss == "clover_dancers" ? "Clover_10" : boss == "lace_2" ? "Song_Tower_01"
        : boss == "last_judge" ? "Coral_Judge_Arena" : boss == "great_conchflies" ? "Coral_11" : boss == "grand_mother_silk" ? "Cradle_03" : "";
    public static string[] GeometryRoots(string? boss) => boss == "bell_eater"
        ? bellRoots : boss == "nyleth" ? nylethRoots : boss == "plasmalax" ? plasmaRoots : boss == "cogwork_dancers" ? dancerRoots
        : boss == "last_judge" ? judgeRoots : boss == "great_conchflies" ? conchRoots : boss == "tormented_trobbio" ? trobbioRoots : boss == "pinstress" ? pinstressRoots
        : boss == "clover_dancers" ? dancerRoots : boss == "lace_2" ? laceRoots
        : boss == "grand_mother_silk" ? motherRoots : Array.Empty<string>();
    public static bool GeometryPath(string? boss, string? path)
    {
        if (string.IsNullOrEmpty(path) || path!.Length > 512) return false;
        var parts = path.Split('/');
        if (parts.Length > 16 || parts.Any(p => p.Length == 0 || p == "." || p == "..") || !GeometryRoots(boss).Contains(parts[0])) return false;
        if (boss == "lace_2" || boss == "grand_mother_silk" && parts[0] == "Silk Boss") return parts.Length == 1 && RootPose(boss, path);
        // Cosmetic death debris includes repeated sibling names and is not
        // the live body/head rig. Leave those native one-shot effects alone.
        return boss != "plasmalax" || !parts.Any(p => p.StartsWith("Chunks", StringComparison.Ordinal) || p == "blue whale boss death effects");
    }
}
public sealed class ArenaPoseNode
{
    [JsonProperty("p")] public string Path { get; set; } = "";
    [JsonProperty("a")] public bool Active { get; set; }
    [JsonProperty("t")] public float[] Position { get; set; } = Array.Empty<float>();
    [JsonProperty("r")] public float[] Rotation { get; set; } = Array.Empty<float>();
    [JsonProperty("s")] public float[] Scale { get; set; } = Array.Empty<float>();
    [JsonProperty("c")] public int ColliderMask { get; set; }
    [JsonProperty("v")] public int RendererMask { get; set; }
    [JsonProperty("i")] public int Sprite { get; set; } = -1;
    [JsonProperty("k")] public float[]? SpriteScale { get; set; }
    [JsonProperty("o")] public float[]? Color { get; set; }
    [JsonProperty("h")] public int AnimatorHash { get; set; }
    [JsonProperty("n")] public float AnimatorTime { get; set; }
    [JsonProperty("f")] public string EffectState { get; set; } = "";
    public bool Valid(string boss) => BossCompatibility.GeometryPath(boss, Path) && Vector(Position, 3) && Vector(Rotation, 3) && Vector(Scale, 3)
        && ColliderMask >= 0 && ColliderMask <= 255 && RendererMask >= 0 && RendererMask <= 255 && Sprite >= -1 && Sprite < 100000
        && !float.IsNaN(AnimatorTime) && !float.IsInfinity(AnimatorTime) && AnimatorTime >= 0 && AnimatorTime <= 100000
        && (EffectState == "" || boss == "pinstress" && Path == "Charge Effect"
            && (EffectState == "Start Pause" || EffectState == "Charge" || EffectState == "Charged"))
        && (Sprite < 0 ? SpriteScale == null && Color == null : Vector(SpriteScale, 3) && Vector(Color, 4));
    private static bool Vector(float[]? value, int size) => value != null && value.Length == size
        && value.All(n => !float.IsNaN(n) && !float.IsInfinity(n) && Math.Abs(n) <= 100000);
}
public sealed class ArenaPoseFrame
{
    public uint Sequence { get; set; }
    public string Boss { get; set; } = "";
    public string Scene { get; set; } = "";
    public ArenaPoseNode[] Nodes { get; set; } = Array.Empty<ArenaPoseNode>();
}
public sealed class ArenaPoseWindow
{
    private uint sequence;
    public bool Accept(ArenaPoseFrame frame, string boss, ulong sender, ulong host)
    {
        if (frame == null || sender == 0 || sender != host || frame.Sequence == 0 || frame.Sequence <= sequence || frame.Boss != boss
            || BossCompatibility.Scene(boss).Length == 0 || frame.Scene != BossCompatibility.Scene(boss)
            || frame.Nodes == null || frame.Nodes.Length == 0 || frame.Nodes.Length > 384
            || frame.Nodes.Any(n => n == null || !n.Valid(boss)) || frame.Nodes.Select(n => n.Path).Distinct(StringComparer.Ordinal).Count() != frame.Nodes.Length) return false;
        sequence = frame.Sequence; return true;
    }
    public void Clear() => sequence = 0;
}
