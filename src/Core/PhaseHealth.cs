using System;

namespace LoomCoop.Core;

public static class PhaseHealth
{
    // Native HP variables keep their single-player units. Only the read or
    // write boundary changes; shared FSM variables are never multiplied in place.
    public static int ReadBase(int actual, float scale)
    {
        if (!PartyHealth.ValidScale(scale)) throw new ArgumentOutOfRangeException(nameof(scale));
        // Invert the ceiling used by ScaledHp. Preserve a living sub-unit
        // remainder as one, so an HP-reading death checker cannot kill early.
        return actual <= 0 ? actual : Math.Max(1, (int)Math.Floor(actual / (double)scale));
    }
    public static int Threshold(int original, float scale) => PartyHealth.ScaledHp(original, scale);
    public static int Delta(int amount, float scale)
    {
        if (!PartyHealth.ValidScale(scale)) throw new ArgumentOutOfRangeException(nameof(scale));
        if (amount == 0) return 0;
        int magnitude = (int)Math.Min(PartyHealth.MaxHp, Math.Ceiling(Math.Abs((double)amount) * scale));
        return amount < 0 ? -magnitude : magnitude;
    }
}
