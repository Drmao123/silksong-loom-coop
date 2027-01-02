using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using Steamworks;
using UnityEngine;

namespace LoomCoop;

// Losing a guest no longer cancels a fight that has begun. The host names the
// departed players, everyone shrinks to the same roster, and a gauntlet readmits
// them at its next fight stage. Losing the host still ends the attempt: it owns
// the boss, the run barrier and the world records.
public sealed partial class Bridge
{
    private readonly HashSet<ulong> rejoining = new();
    private int resumeStage;
    private float rejoinDeadline, teamDownAt, detachedSince, lastProtocolTick;
    private bool CanContinueWithout => Authority && !localHarness && challenge != null
        && RunRejoin.CanContinue(mode, coopRun != null, RunIndex);

    private void ClearReconnect() { rejoining.Clear(); teamDownAt = detachedSince = 0; }
    private bool FreshPeer(ulong player, float seconds) =>
        peers.TryGetValue(player, out var peer) && Time.unscaledTime - peer.Seen <= seconds;
    private void IgnoreLocalStall()
    {
        // A long local hitch also stops this process from reading heartbeats.
        // Do not mistake the time spent frozen for everybody else going silent.
        float now = Time.unscaledTime, gap = now - lastProtocolTick;
        if (lastProtocolTick > 0 && gap > 3) foreach (var peer in peers.Values) peer.Seen = Mathf.Min(now, peer.Seen + gap);
        lastProtocolTick = now;
    }
    private void CheckPeers()
    {
        ulong[] members = Members;
        // Missing from our own member list means this host lost the room.
        if (!members.Contains(Me)) { Abort("房主与房间断开，本场取消且不记通关"); return; }
        LosePlayers(roster.Where(p => p != Me && (!members.Contains(p) || !FreshPeer(p, 20))), "队友离线");
    }
    private void LosePlayers(IEnumerable<ulong> players, string reason)
    {
        if (!Authority || !Round || mode == Phase.Returning) return;
        ulong[] lost = players.Where(p => p != Me && roster.Contains(p)).ToArray();
        if (lost.Length == 0) return;
        if (!CanContinueWithout) { Abort(reason + "，本场取消且不记通关"); return; }
        var sessions = lost.Select(p => roundSessions.TryGetValue(p, out string token) ? token : "").ToArray();
        foreach (ulong player in lost)
        {
            if (rejoining.Remove(player))
            { coopRun!.RejoinFailures.TryGetValue(player, out int failures); coopRun.RejoinFailures[player] = failures + 1; }
            roundSessions.Remove(player);
        }
        roster = roster.Except(lost).ToArray();
        if (coopRun != null) { coopRun.Active = roster; coopRun.Barrier?.Drop(lost); }
        Send(new JObject { ["kind"] = "drop", ["players"] = JArray.FromObject(lost), ["sessions"] = JArray.FromObject(sessions) });
        if (motherVictim != 0 && lost.Contains(motherVictim)) AssignMotherVictim(0);
        // A silent peer leaves an avatar the boss would keep chasing. XvX creates
        // a new one as soon as that player sends a position again.
        foreach (ulong player in lost) if (!FreshPeer(player, 20))
            Call("SilksongMultiplayer.SilksongMultiplayerAPI", "RemoveRemotePlayer", new CSteamID(player));
        status = reason + "，其余 " + roster.Length + " 人继续" + (coopRun == null ? "本场" : "；重新连上后在下一场自动归队");
        Logger.LogInfo("ROSTER dropped=" + lost.Length + "; remaining=" + roster.Length + "; mode=" + mode + "; reason=" + reason + "; attempt=" + attempt);
        // The departed player may have been the last one this barrier waited for.
        if (challenge!.Drop(lost)) { if (challenge.Phase == Phase.Loading) StartLoading(); else StartCombat(); }
    }
    private void ReceiveDrop(JObject packet)
    {
        if (!Round || mode == Phase.Returning || packet["players"] is not JArray ids || packet["sessions"] is not JArray tokens
            || ids.Count != tokens.Count || ids.Count > PartyHealth.MaxPlayers) return;
        ulong[] lost = ids.ToObject<ulong[]>()!;
        int self = Array.IndexOf(lost, Me);
        if (self >= 0)
        {
            // Applies even if this client never accepted the host's newest stage,
            // but not to a later process using the same Steam account.
            if (tokens[self]!.Value<string>() != sessionToken) return;
            string text = coopRun == null ? "已脱离本场，正在返回大厅" : "已脱离本场，正在返回大厅；连战下一场开始时自动归队";
            BeginReturn("与房主的连接曾中断"); status = text; return;
        }
        if (packet.Value<string>("attempt") != attempt || lost.Contains(sessionHost)) return;
        roster = roster.Except(lost).ToArray();
        if (coopRun != null) coopRun.Active = roster;
        status = "队友离线，其余 " + roster.Length + " 人继续";
    }
    private void NoteGuestReturn(ulong sender, Peer peer, string peerAttempt)
    {
        if (!Round || mode == Phase.Returning || !roster.Contains(sender)) return;
        if (roundSessions.TryGetValue(sender, out string previous) && previous != peer.Token)
        { LosePlayers(new[] { sender }, "队友重新加入"); return; }
        // Before the ready barrier closes, a first-stage or rejoining player is
        // expected in the lobby. Afterwards the same report means they left.
        bool expected = mode == Phase.Preparing && (coopRun == null || RunIndex == 0 || rejoining.Contains(sender));
        if (!expected && peer.State == "Lobby" && peer.Phase == "Lobby" && peerAttempt.Length == 0)
            LosePlayers(new[] { sender }, "队友已返回大厅");
    }
    private void NoteHostRound(JObject packet, Peer host, string hostAttempt)
    {
        if (!Round)
        {
            if (host.Phase == "Lobby") return;
            status = string.IsNullOrEmpty(packet.Value<string>("runId")) ? "房主正在挑战，请在大厅等待下一场"
                : packet["waiting"] is JArray waiting && waiting.ToObject<ulong[]>()!.Contains(Me) ? "连战仍在继续，请留在大厅，下一场开始时自动归队"
                : "房主正在连战，新加入的玩家请在大厅等待下一轮";
            return;
        }
        if (mode == Phase.Returning || hostAttempt.Length == 0 || hostAttempt == attempt) { detachedSince = 0; return; }
        // The host moved on without this client, and its drop notice was lost.
        if (detachedSince == 0) detachedSince = Time.unscaledTime;
        else if (Time.unscaledTime - detachedSince > 10)
        { BeginReturn("已脱离房主当前场次"); status = "已脱离房主当前场次，正在返回大厅"; }
    }
    private ulong[] ReadmitPlayers(int index, bool rest)
    {
        var run = coopRun!;
        if (run.Active.Length == run.Players.Length) return Array.Empty<ulong>();
        ulong[] members = Members, active = run.Active;
        ulong[] returning = RunRejoin.Returning(run.Players, active, run.RejoinFailures, index, rest, player => members.Contains(player)
            && FreshPeer(player, 15) && peers[player].Signature == Signature && peers[player].State == "Lobby" && peers[player].Phase == "Lobby")
            .Where(player => run.Barrier!.Readmit(player)).ToArray();
        run.Active = run.Players.Where(player => active.Contains(player) || returning.Contains(player)).ToArray();
        if (returning.Length > 0) Logger.LogInfo("ROSTER readmitting=" + returning.Length + "; stage=" + (index + 1) + "; run=" + run.Id);
        return returning;
    }
    private void CheckBarrierDeadline()
    {
        if (!Authority)
        {
            // Waiting for others is the host's timeout to resolve; only our own
            // unfinished load is reported as this client's failure.
            bool ownLoad = mode == Phase.Loading && !loadedSent;
            if (Time.unscaledTime <= deadline + (ownLoad ? 0 : 30)) return;
            Send(new JObject { ["kind"] = "abort-request", ["failed"] = ownLoad }); deadline = Time.unscaledTime + 30;
            return;
        }
        if (Time.unscaledTime > deadline)
        {
            ulong[] missing = challenge?.Missing ?? Array.Empty<ulong>();
            if (!CanContinueWithout || missing.Length == 0 || missing.Contains(Me)) Abort("玩家就绪或加载超时");
            else LosePlayers(missing, "队友就绪或加载超时");
        }
        else if (rejoining.Count > 0 && Time.unscaledTime > rejoinDeadline)
            LosePlayers(challenge!.Missing.Where(rejoining.Contains), "归队加载超时");
    }
    private void CheckTeamDown()
    {
        // XvX counts every avatar in the room, so a player waiting in the lobby
        // would keep a fully cocooned party alive forever. Count the roster.
        bool Down(ulong player) => player == Me ? (bool)Api("KnockedDown")
            : RemoteAvatar(player) is Component avatar && avatar != null && (bool)(Value(avatar, "KnockedDown") ?? false);
        if (!Authority || localHarness || mode != Phase.Fighting || State != "Fight" || !roster.All(Down)) { teamDownAt = 0; return; }
        if (teamDownAt == 0) teamDownAt = Time.unscaledTime + 1;
        else if (Time.unscaledTime >= teamDownAt) Abort("全员倒地，本场未通关");
    }
    private static bool ResumeRunStage(object[] __args)
    {
        int index = Self.resumeStage;
        if (index == 0) return true;
        // StartPantheon has just taken the native snapshot and created the run.
        // Enter the party's current stage instead of its first boss.
        Self.resumeStage = 0;
        object run = NativeRun ?? throw new InvalidOperationException("Native run missing while rejoining");
        object boss = ((IEnumerable)Value(Self.coopRun!.Definition, "Bosses")!).Cast<object>().ElementAt(index);
        Set(run, "Index", index);
        RunCall("BeginBoss", boss, true, __args[2]);
        Self.Logger.LogInfo("RUN rejoined at stage=" + (index + 1) + "; run=" + Self.coopRun.Id);
        return false;
    }
}
