using System;
using System.Collections.Generic;
using System.Linq;

namespace LoomCoop.Core;

// Preserve XvX's payload and transport while separating repeated arena runs.
public static class CombatEnvelope
{
    public static readonly byte[] Magic = { 251, 76, 67, 69, 50 };
    public const int MaxPayload = 512000;
    public static bool IsEnvelope(byte[] data) => data.Length >= 5 && data.Take(5).SequenceEqual(Magic);
    public static byte[] Encode(string attempt, uint sequence, byte[] payload)
    {
        if (!Guid.TryParseExact(attempt, "N", out Guid id) || payload.Length == 0 || payload.Length > MaxPayload || sequence == 0)
            throw new ArgumentException("Invalid combat envelope");
        byte[] output = new byte[25 + payload.Length];
        Array.Copy(Magic, output, 5); Array.Copy(id.ToByteArray(), 0, output, 5, 16);
        for (int i = 0; i < 4; i++) output[21 + i] = (byte)(sequence >> (8 * i));
        Array.Copy(payload, 0, output, 25, payload.Length);
        return output;
    }
    public static bool Decode(byte[] data, out string attempt, out uint sequence, out byte[] payload)
    {
        attempt = ""; sequence = 0; payload = Array.Empty<byte>();
        if (data.Length < 26 || data.Length > 25 + MaxPayload || !IsEnvelope(data)) return false;
        var id = new byte[16]; Array.Copy(data, 5, id, 0, 16); attempt = new Guid(id).ToString("N");
        for (int i = 0; i < 4; i++) sequence |= (uint)data[21 + i] << (8 * i);
        if (sequence == 0) return false;
        payload = new byte[data.Length - 25]; Array.Copy(data, 25, payload, 0, payload.Length);
        return true;
    }
}

public static class CombatPolicy
{
    private static readonly HashSet<byte> hostOnly = new() { 7, 11, 12, 13, 14, 15, 18, 24, 26, 31, 42, 43, 44, 47, 48 };
    private static readonly HashSet<byte> peerMessages = new() { 8, 9, 10, 22, 23, 25, 46, 50 };
    public static bool Scoped(byte type) => hostOnly.Contains(type) || peerMessages.Contains(type);
    public static bool CanSend(byte type, ulong sender, ulong host, IEnumerable<ulong> members) =>
        members.Contains(sender) && (hostOnly.Contains(type) ? sender == host : peerMessages.Contains(type));
}

public sealed class CombatReplayWindow
{
    private readonly Dictionary<string, uint> latest = new();
    public bool Accept(ulong sender, byte messageType, uint sequence)
    {
        string key = sender + "/" + messageType;
        if (sequence == 0 || latest.TryGetValue(key, out uint old) && sequence <= old) return false;
        latest[key] = sequence; return true;
    }
    public void Clear() => latest.Clear();
}
