using System;
using System.Linq;

namespace LoomCoop.Core;

public sealed class PartyHealth
{
    // Matches the supplied XvX RoomManager.CreateLobby(..., 200).
    public const int MaxPlayers = 200;
    public const float MaxScale = 1 + (MaxPlayers - 1) * 20;
    public const int MaxHp = 1000000000;
    private readonly float[] scales;
    public PartyHealth(float one = 1f, float two = 1.5f, float three = 2f)
    {
        scales = new[] { one, two, three };
        if (scales.Any(value => !ValidScale(value)) || two < one || three < two)
            throw new ArgumentException("HP scales must be finite, nondecreasing and within the room capacity");
    }
    public static bool ValidRoster(ulong[] players, ulong host) => players != null && players.Length >= 1
        && players.Length <= MaxPlayers && host != 0 && players.Contains(host) && !players.Contains(0UL)
        && players.Distinct().Count() == players.Length;
    public static bool ValidScale(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && value >= 1f && value <= MaxScale;
    public static bool ValidRoomBonus(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0 && value <= 20;
    public static float FromRoomBonus(int count, float bonus)
    {
        if (count < 1 || count > MaxPlayers) throw new ArgumentOutOfRangeException(nameof(count));
        if (!ValidRoomBonus(bonus)) throw new ArgumentOutOfRangeException(nameof(bonus));
        return 1 + (count - 1) * bonus;
    }
    public float Scale(int count)
    {
        if (count < 1 || count > MaxPlayers) throw new ArgumentOutOfRangeException(nameof(count));
        return count <= 3 ? scales[count - 1] : scales[2] + (count - 3) * (scales[2] - scales[1]);
    }
    public static int ScaledHp(int baseHp, float scale)
    {
        if (!ValidScale(scale)) throw new ArgumentOutOfRangeException(nameof(scale));
        if (baseHp <= 0) return baseHp; // Dead/sentinel HP must never revive.
        return checked((int)Math.Min(MaxHp, Math.Ceiling(baseHp * (double)scale)));
    }
}
