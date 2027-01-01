using System;
using System.Collections.Generic;

namespace LoomCoop.Core;

public static class NativeSceneFlow
{
    private static readonly string[] bellKeys = { "Centipede Control::Control" };
    private static readonly string[] conchKeys = { "::Control", "::Boss AI", "Driller A::Control", "Driller B::Control", "Driller A::Death Checker", "Driller B::Death Checker" };
    public static string Root(string boss) => boss == "bell_eater" ? "Boss Scene" : boss == "great_conchflies"
        ? "Black Thread States Thread Only Variant/Normal World/Boss Scene" : "";
    public static string Scene(string boss) => boss == "bell_eater" ? "Bellway_Centipede_Arena" : boss == "great_conchflies" ? "Coral_11" : "";
    public static string[] Keys(string boss) => boss == "bell_eater" ? bellKeys
        : boss == "great_conchflies" ? conchKeys
        : Array.Empty<string>();
    public static bool Actor(string key) => key == "Driller A::Control" || key == "Driller B::Control";
    public static bool Terminal(string boss, string state) => boss == "bell_eater" && state == "Wait For Both Left"
        || boss == "great_conchflies" && state == "Kill Final Driller";
    public static bool BellAfterIntro(string state) => state == "Intro Roar End" || state == "Start Pause" || state == "Battle Start"
        || state == "P1" || state == "P2" || state == "Set P3" || state == "Can Die" || state == "Wait For Both Left";
    public static bool BellTerminal(string master, string headDeath, string buttDeath) => master == "Wait For Both Left"
        && (headDeath == "Death Hit V2" || headDeath == "Dying" || buttDeath == "Death Hit V2" || buttDeath == "Dying");
    public static bool ConchTerminal(string master, bool bothSeen, int aHp, int bHp) => master == "Kill Final Driller" && bothSeen && (long)aHp + bHp <= 0;
}

public sealed class NativeSceneWindow
{
    private readonly Dictionary<string, uint> received = new(StringComparer.Ordinal);
    public bool Accept(string boss, string key, uint sequence, ulong sender, ulong host)
    {
        if (sender != host || host == 0 || sequence == 0 || Array.IndexOf(NativeSceneFlow.Keys(boss), key) < 0
            || received.TryGetValue(key, out uint previous) && sequence <= previous) return false;
        received[key] = sequence; return true;
    }
    public void Clear() => received.Clear();
}
