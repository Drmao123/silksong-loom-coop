using System;

namespace LoomCoop.Core;

// Host milestones, scoped to one attempt. Never infer cutscene completion
// from elapsed time: a long, legitimate intro is not a stuck-player event.
public sealed class IntroProgress
{
    private readonly string attempt;
    private readonly ulong host;
    private uint sequence;
    public bool Landed { get; private set; }
    public bool Finished { get; private set; }
    public IntroProgress(string attempt, ulong host)
    {
        if (!Guid.TryParseExact(attempt, "N", out _) || host == 0) throw new ArgumentException("Invalid intro identity");
        this.attempt = attempt; this.host = host;
    }
    public bool Accept(string id, ulong sender, uint seq, bool landed, bool finished)
    {
        if (id != attempt || sender != host || seq == 0 || seq <= sequence || (finished && !landed)
            || (Landed && !landed) || (Finished && !finished)) return false;
        sequence = seq; Landed = landed; Finished = finished; return true;
    }
    public bool CanRelease(bool localShrineDone, bool localIntroHeld) => Finished && localShrineDone && !localIntroHeld;
}
