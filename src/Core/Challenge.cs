using System;
using System.Collections.Generic;
using System.Linq;

namespace LoomCoop.Core;

public enum Phase { Lobby, Preparing, Loading, Fighting, Returning, Fault, Rest }

// Host-side barrier. The quorum never shrinks by itself: the host must name each
// departed player through Drop, or abort. No gameplay or storage APIs are called here.
public sealed class Challenge
{
    private readonly HashSet<ulong> members;
    private readonly HashSet<ulong> ready = new();
    private readonly HashSet<ulong> returned = new();
    private readonly HashSet<ulong> loaded = new();
    public string Attempt { get; private set; } = "";
    public Phase Phase { get; private set; } = Phase.Lobby;
    public bool Victory { get; private set; }
    public ulong[] Members => members.ToArray();
    // Players the current ready/load barrier is still waiting for.
    public ulong[] Missing => Phase == Phase.Preparing ? members.Except(ready).ToArray()
        : Phase == Phase.Loading ? members.Except(loaded).ToArray() : Array.Empty<ulong>();
    public Challenge(IEnumerable<ulong> players, int expectedPlayers = 3)
    {
        var roster = players.ToArray();
        members = new HashSet<ulong>(roster);
        if (expectedPlayers < 1 || expectedPlayers > PartyHealth.MaxPlayers || members.Count != expectedPlayers
            || members.Count != roster.Length || members.Contains(0)) throw new ArgumentException("Distinct peers within the native room capacity required");
    }
    public string Prepare()
    {
        if (Phase != Phase.Lobby) throw new InvalidOperationException("Not in lobby");
        Attempt = Guid.NewGuid().ToString("N");
        ready.Clear(); loaded.Clear(); returned.Clear(); Victory = false;
        Phase = Phase.Preparing;
        return Attempt;
    }
    public bool Ready(ulong sender, string attempt)
    {
        if (attempt != Attempt || Phase != Phase.Preparing || !members.Contains(sender)) return false;
        ready.Add(sender);
        if (!members.SetEquals(ready)) return false;
        Phase = Phase.Loading;
        return true;
    }
    public bool Loaded(ulong sender, string attempt)
    {
        if (attempt != Attempt || Phase != Phase.Loading || !members.Contains(sender)) return false;
        loaded.Add(sender);
        if (!members.SetEquals(loaded)) return false;
        Phase = Phase.Fighting;
        return true;
    }
    // Returns true when the remaining players had already satisfied the current
    // barrier, so this removal is what advanced the phase.
    public bool Drop(IEnumerable<ulong> departed)
    {
        var gone = new HashSet<ulong>(departed);
        if (!members.Overlaps(gone)) return false;
        if (members.IsSubsetOf(gone)) throw new InvalidOperationException("The host cannot be dropped with its last participant");
        members.ExceptWith(gone); ready.ExceptWith(gone); loaded.ExceptWith(gone); returned.ExceptWith(gone);
        if (Phase == Phase.Preparing && members.SetEquals(ready)) { Phase = Phase.Loading; return true; }
        if (Phase == Phase.Loading && members.SetEquals(loaded)) { Phase = Phase.Fighting; return true; }
        return false;
    }
    public bool Finish(string attempt, bool victory)
    {
        if (attempt != Attempt || Phase != Phase.Fighting) return false;
        Victory = victory; Phase = Phase.Returning;
        return true;
    }
    public bool Returned(ulong sender, string attempt)
    {
        if (attempt != Attempt || Phase != Phase.Returning || !members.Contains(sender)) return false;
        returned.Add(sender);
        if (!members.SetEquals(returned)) return false;
        Phase = Phase.Lobby;
        return true;
    }
    public void CheckMembers(IEnumerable<ulong> current)
    {
        if (!members.SetEquals(current)) Phase = Phase.Fault;
    }
    public bool FinishReturnAfterDisconnect(string attempt, ulong host, IEnumerable<ulong> reachable)
    {
        var present = new HashSet<ulong>(reachable);
        if (Phase != Phase.Returning || attempt != Attempt || !members.Contains(host)
            || !returned.Contains(host) || !present.Contains(host) || !present.IsSubsetOf(members)
            || present.Any(player => !returned.Contains(player))) return false;
        // Only the return barrier shrinks. Victory is already decided and the
        // next Prepare still requires the original two/three-player roster.
        Phase = Phase.Lobby;
        return true;
    }
    public void Fail() { Phase = Phase.Fault; }
    public void Abort() { Victory = false; Phase = Phase.Returning; }
}
