using System;
using System.Collections.Generic;

namespace LoomCoop.Core;

public sealed class PlayerPresenceWindow
{
    private readonly Dictionary<ulong, (string Token, uint Sequence)> latest = new();
    public bool Accept(ulong sender, string token, string expectedToken, uint sequence, string scene)
    {
        if (sender == 0 || !Guid.TryParseExact(token, "N", out _) || token != expectedToken || sequence == 0
            || string.IsNullOrEmpty(scene) || scene.Length > 96 || scene.IndexOfAny(new[] { '/', '\\', '\r', '\n' }) >= 0) return false;
        if (latest.TryGetValue(sender, out var old) && old.Token == token && sequence <= old.Sequence) return false;
        latest[sender] = (token, sequence); return true;
    }
    public void Clear() => latest.Clear();
}
