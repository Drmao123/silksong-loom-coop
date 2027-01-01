namespace LoomCoop.Core;

// The sequence orders every position, not just warps. An old unreliable
// movement packet cannot drag a client back through a completed teleport.
public sealed class WarpMotionWindow
{
    private uint sequence, epoch;
    public bool Accept(uint incoming, uint warp, ulong sender, ulong host, out bool snap)
    {
        snap = false;
        if (sender == 0 || sender != host || incoming == 0 || incoming <= sequence || warp < epoch) return false;
        snap = sequence == 0 || warp != epoch;
        sequence = incoming; epoch = warp;
        return true;
    }
    public void Clear() { sequence = epoch = 0; }
}

public static class LostLaceMotion
{
    public static bool WarpAction(string state) => state == "Counter TeleIn" || state == "Emerge Type"
        || state == "Dive Out G" || state == "Dive Out A" || state == "CS Slam" || state == "Set Roar Pos"
        || state == "Stomp Antic";
}
