using System;
using System.Collections.Generic;

namespace LoomCoop.Core;

// A delayed update for one scene effect must not undo a newer update for it,
// or prevent an independent effect from receiving its own update.
public sealed class EffectDecisionWindow
{
    private readonly Dictionary<string, uint> latest = new(StringComparer.Ordinal);
    public bool Accept(string path, uint sequence, ulong sender, ulong host)
    {
        if (sender == 0 || sender != host || sequence == 0 || string.IsNullOrEmpty(path) || path.Length > 512) return false;
        string[] parts = path.Split('/');
        if (parts.Length != 3 || Array.Exists(parts, p => p.Length == 0 || p == "." || p == "..")) return false;
        if (latest.TryGetValue(path, out uint prior) ? sequence <= prior : latest.Count >= 256) return false;
        latest[path] = sequence; return true;
    }
    public void Clear() => latest.Clear();
}
