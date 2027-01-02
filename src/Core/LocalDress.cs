using System;
namespace LoomCoop.Core;
public enum LocalDressMode { Original=0, BlueTeammates=1, BlueSelf=2 }
public static class LocalDress
{
    // A custom/missing custom skin stays under its owner's existing skin loader.
    public static bool Blue(LocalDressMode mode,bool own,string? skin) =>
        (string.IsNullOrEmpty(skin) || string.Equals(skin,"default",StringComparison.OrdinalIgnoreCase))
        && (mode==LocalDressMode.BlueSelf && own || mode==LocalDressMode.BlueTeammates && !own);
}
