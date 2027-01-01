using System;
using System.Collections.Generic;
using System.Linq;

namespace LoomCoop.Core;

// The original roster stays fixed for the whole run. The active quorum changes only
// when the host explicitly drops a departed player, or readmits that same player
// between two stages. Anyone else joining late is never counted.
public sealed class RunBarrier
{
    private readonly HashSet<ulong> original, members;
    private readonly HashSet<ulong> won = new(), rest = new();
    private readonly HashSet<string> stageIds = new();
    public string Id { get; }
    public int Count { get; }
    public int Completed { get; private set; }
    public string Attempt { get; private set; } = "";
    public bool StageOpen { get; private set; }
    public bool Cancelled { get; private set; }
    public bool Damaged { get; private set; }
    public bool Assisted { get; private set; }
    public bool AllWon => StageOpen && won.SetEquals(members);
    public bool AllRestReady => !Cancelled && rest.SetEquals(members);
    public int RestReadyCount => rest.Count;
    public ulong[] MissingWon => StageOpen ? members.Except(won).ToArray() : Array.Empty<ulong>();
    public RunBarrier(string id, ulong[] players, int stages)
    {
        if (!Guid.TryParseExact(id, "N", out _) || stages < 1 || stages > 128 || players == null || players.Length < 1 || players.Length > PartyHealth.MaxPlayers
            || players.Contains(0UL) || players.Distinct().Count() != players.Length) throw new ArgumentException("Invalid run");
        Id = id; Count = stages; original = new HashSet<ulong>(players); members = new HashSet<ulong>(players);
    }
    public bool StartStage(int index, string attempt)
    {
        if (Cancelled || StageOpen || index != Completed || index >= Count || !Guid.TryParseExact(attempt, "N", out _) || !stageIds.Add(attempt)) return false;
        Attempt = attempt; won.Clear(); rest.Clear(); StageOpen = true; return true;
    }
    public bool Won(ulong player, string attempt, bool damaged, bool assisted)
    {
        if (Cancelled || !StageOpen || attempt != Attempt || !members.Contains(player)) return false;
        won.Add(player); Damaged |= damaged; Assisted |= assisted; return AllWon;
    }
    public bool SealStage()
    {
        if (Cancelled || !AllWon) return false;
        StageOpen = false; Completed++; rest.Clear(); return true;
    }
    public bool RestReady(ulong player)
    {
        if (Cancelled || StageOpen || Completed == 0 || Completed >= Count || !members.Contains(player)) return false;
        rest.Add(player); return AllRestReady;
    }
    public void Drop(IEnumerable<ulong> departed)
    {
        foreach (ulong player in departed.Distinct().Where(members.Contains).ToArray())
        {
            if (members.Count == 1) throw new InvalidOperationException("A run needs at least one participant");
            // No receipt for the open stage: whether this player was hit is
            // unknown, so the run must not later claim a no-hit clear.
            if (StageOpen && !won.Contains(player)) Damaged = true;
            members.Remove(player); won.Remove(player); rest.Remove(player);
        }
    }
    public bool Readmit(ulong player) => !Cancelled && !StageOpen && Completed > 0 && Completed < Count
        && original.Contains(player) && members.Add(player);
    public void Cancel() { Cancelled = true; StageOpen = false; won.Clear(); rest.Clear(); }
}
