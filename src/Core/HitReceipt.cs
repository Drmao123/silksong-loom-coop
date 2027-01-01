using System;
using System.Collections.Generic;

namespace LoomCoop.Core;

[Flags]
public enum HitContextFlags : uint
{
    None = 0, First = 1, NailTag = 2, Harpoon = 4, IgnoreInvulnerable = 8,
    IgnoreBlock = 16, Rage = 32, ForceNotWeak = 64
}
public static class HitContextTrailer
{
    private static readonly byte[] magic = { 76, 72, 73, 1 };
    public static byte[] Append(byte[] native, HitContextFlags flags)
    {
        if (native == null || native.Length == 0 || native[0] != 8 || ((uint)flags & ~127U) != 0)
            throw new ArgumentException("Invalid hit context");
        var result = new byte[native.Length + 8]; Array.Copy(native, result, native.Length);
        Array.Copy(magic, 0, result, native.Length, 4);
        for (int i = 0; i < 4; i++) result[native.Length + 4 + i] = (byte)((uint)flags >> (8 * i));
        return result;
    }
    public static bool Strip(byte[] packet, out byte[] native, out HitContextFlags flags)
    {
        native = packet; flags = HitContextFlags.None;
        if (packet == null || packet.Length < 9 || packet[0] != 8) return false;
        int at = packet.Length - 8;
        for (int i = 0; i < 4; i++) if (packet[at + i] != magic[i]) return false;
        uint raw = 0; for (int i = 0; i < 4; i++) raw |= (uint)packet[at + 4 + i] << (8 * i);
        if ((raw & ~127U) != 0) return false;
        native = new byte[at]; Array.Copy(packet, native, at); flags = (HitContextFlags)raw; return true;
    }
}

public enum HitConfirmation { Unknown, AlreadyPresented, Recover }
// One outstanding native damage request can yield at most one recovery. The
// attacker keeps its original local HitInstance; peers never select its silk.
public sealed class HitReceiptWindow
{
    private sealed class Pending { public string Target = ""; public double Sent; public bool Presented; }
    private readonly Dictionary<uint, Pending> pending = new();
    private readonly Queue<uint> order = new();
    private uint highest;
    public bool Register(uint sequence, string target, double now, bool presented)
    {
        if (sequence == 0 || sequence <= highest || string.IsNullOrEmpty(target) || target.Length > 256
            || double.IsNaN(now) || double.IsInfinity(now)) return false;
        highest = sequence;
        pending.Add(sequence, new Pending { Target = target, Sent = now, Presented = presented }); order.Enqueue(sequence);
        while (order.Count > 256) pending.Remove(order.Dequeue());
        return true;
    }
    public void Presented(uint sequence) { if (pending.TryGetValue(sequence, out var hit)) hit.Presented = true; }
    public HitConfirmation Confirm(uint sequence, string target, ulong sender, ulong host, double now)
    {
        if (sender == 0 || sender != host || double.IsNaN(now) || double.IsInfinity(now)
            || !pending.TryGetValue(sequence, out var hit) || hit.Target != target) return HitConfirmation.Unknown;
        if (now < hit.Sent) return HitConfirmation.Unknown;
        pending.Remove(sequence);
        if (now - hit.Sent > 10) return HitConfirmation.Unknown;
        return hit.Presented ? HitConfirmation.AlreadyPresented : HitConfirmation.Recover;
    }
    public void Clear() { pending.Clear(); order.Clear(); highest = 0; }
}
