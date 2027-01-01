using System;
using System.Collections.Generic;
using System.Linq;

namespace LoomCoop.Core;

// Whole-run membership stays fixed; neither a late join nor a departure can
// silently reduce a stage victory or rest quorum.
public sealed class RunBarrier
{
    private readonly HashSet<ulong> members;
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
    public RunBarrier(string id, ulong[] players, int stages)
    {
        if (!Guid.TryParseExact(id, "N", out _) || stages < 1 || stages > 128 || players == null || players.Length < 1 || players.Length > PartyHealth.MaxPlayers
            || players.Contains(0UL) || players.Distinct().Count() != players.Length) throw new ArgumentException("Invalid run");
        Id = id; Count = stages; members = new HashSet<ulong>(players);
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
    public void Cancel() { Cancelled = true; StageOpen = false; won.Clear(); rest.Clear(); }
}
