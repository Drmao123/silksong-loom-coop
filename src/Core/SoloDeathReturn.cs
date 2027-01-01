namespace LoomCoop.Core;

public static class SoloDeathReturn
{
    public static bool Eligible(bool active, int participants, bool fighting, string? spot, bool inRun, bool alternateLobby) =>
        active && participants == 1 && fighting && !inRun && !alternateLobby && !string.IsNullOrEmpty(spot)
        && !spot!.StartsWith("door:", System.StringComparison.Ordinal);
}
