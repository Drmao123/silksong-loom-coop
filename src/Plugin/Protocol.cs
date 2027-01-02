using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using SilksongMultiplayer;
using Steamworks;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private static readonly byte[] Header = { 250, 76, 67, 80, 50 };
    private sealed class Peer { public float Seen; public string Signature = "", State = "", Token = "", Phase = ""; }
    private readonly Dictionary<ulong, Peer> peers = new();
    private readonly Dictionary<ulong, string> roundSessions = new();
    private string sessionToken = Guid.NewGuid().ToString("N");
    private Challenge? challenge;
    private JObject? command;
    private Phase mode = Phase.Lobby;
    private string attempt = "", arenaScene = "", lastReturned = "";
    private ulong[] roster = Array.Empty<ulong>();
    private bool loadedSent, wonAnnounced, returnStarted, goReceived;
    private float deadline, nextHello, finishAt, snapshotAt;
    private string compatibility = "";
    private bool Round => attempt.Length != 0 && mode != Phase.Lobby && mode != Phase.Fault && Active;
    private string Signature => compatibility.Length == 0 ? compatibility = BuildSignature() : compatibility;

    private void ResetRound(bool keepRun = false)
    {
        if (!keepRun) { coopRun?.Barrier?.Cancel(); coopRun = null; }
        else if (coopRun != null)
        {
            coopRun.ContinueRequested = coopRun.RestReady = false;
            coopRun.NextWonAck = coopRun.WonUntil = coopRun.EarliestAdvance = 0;
        }
        ReleaseIntro(); ReleaseArena(); challenge = null; command = null; mode = Phase.Lobby;
        attempt = ""; arenaScene = ""; roster = Array.Empty<ulong>(); lastReturned = "";
        loadedSent = wonAnnounced = returnStarted = goReceived = false;
        finishAt = 0; sentSequences.Clear(); replay.Clear(); pendingCombat.Clear();
        statsHitSequence = 0; hitVisualSequence = 0; hitVisuals.Clear(); damageSender = 0;
        roundSessions.Clear(); nextHello = 0;
        ClearLostLace();
        ClearReconnect();
        scaledHealth.Clear(); phaseHealthScales.Clear();
        lobbyRecoveryPending = false;
        arenaScenes.Clear();
        ClearHitReconciliation();
        ClearDancerDecisions();
        ClearCageDecisions();
        ClearArenaGeometry();
        gurrPrepared.Clear();
        ClearEffigy(); ClearCloverVisibility();
        ClearMother();
        ClearNativeScene(); ClearNativeAudio();
    }
    private void Send(JObject payload, EP2PSend transport = EP2PSend.k_EP2PSendReliable)
    {
        if (localHarness) return;
        payload["world"] = worldKey; payload["protocol"] = 2; payload["version"] = Version;
        if (payload["attempt"] == null) payload["attempt"] = attempt;
        byte[] body = Encoding.UTF8.GetBytes(payload.ToString(Newtonsoft.Json.Formatting.None));
        if (body.Length > 262144) throw new InvalidOperationException("Control message too large");
        NetworkDataSender.Broadcast(Header.Concat(body).ToArray(), transport);
    }
    private static bool Receive(object __instance, byte[] __0, CSteamID __1)
    {
        if (Self.rawDispatch) return true;
        if (CombatEnvelope.IsEnvelope(__0)) { Self.ReceiveCombat(__instance, __0, __1); return false; }
        if (__0.Length < Header.Length || !__0.Take(Header.Length).SequenceEqual(Header))
            return !(Self.Round && __0.Length > 0 && CombatPolicy.Scoped(__0[0]));
        if (!Self.Active || __0.Length > 262149 || !Members.Contains(__1.m_SteamID)) return false;
        try
        {
            var p = JObject.Parse(Encoding.UTF8.GetString(__0, Header.Length, __0.Length - Header.Length));
            if (p.Value<int>("protocol") != 2 || p.Value<string>("version") != Version || p.Value<string>("world") != Self.worldKey) return false;
            Self.Handle(p, __1.m_SteamID);
        }
        catch (Exception e) { Self.Logger.LogWarning("Rejected coop control message: " + e.Message); }
        return false;
    }
    private void Handle(JObject p, ulong sender)
    {
        string kind = p.Value<string>("kind") ?? "";
        if (HandleBossRequest(p,sender)) return;
        if (kind == "hello")
        {
            string token = p.Value<string>("session") ?? "";
            if (!Guid.TryParseExact(token, "N", out _)) return;
            var peer = new Peer { Seen = Time.unscaledTime, Signature = p.Value<string>("signature") ?? "", State = p.Value<string>("state") ?? "",
                Token = token, Phase = p.Value<string>("phase") ?? "" };
            peers[sender] = peer;
            string peerAttempt = p.Value<string>("attempt") ?? "";
            if (!Authority && sender == sessionHost) NoteHostRound(p, peer, peerAttempt);
            if (Authority) NoteGuestReturn(sender, peer, peerAttempt);
            // A rejoined process cannot acknowledge its previous incarnation's
            // return packet, but a fresh matching lobby handshake proves arrival.
            if (Authority && mode == Phase.Returning && roster.Contains(sender) && peer.Signature == Signature
                && peer.State == "Lobby" && peer.Phase == "Lobby"
                && string.IsNullOrEmpty(p.Value<string>("attempt"))) challenge?.Returned(sender, attempt);
            if (!Authority && sender == sessionHost && Round && mode != Phase.Returning
                && peer.State == "Lobby" && peer.Phase == "Lobby" && string.IsNullOrEmpty(p.Value<string>("attempt")))
                BeginReturn("房主已结束旧场，正在返回大厅重新同步");
            if (Authority) PublishRecords(); return;
        }
        if (kind == "records" && sender == sessionHost && !Authority && recordStore != null)
        {
            bool changed = recordStore.Adopt(p["data"]!.ToObject<WorldRecords>()!);
            if (runRecordStore != null && p["runData"] is JObject runData) changed |= runRecordStore.Adopt(runData.ToObject<RunRecords>()!);
            if (changed) RebuildRecords(); return;
        }
        if (kind == "player-presence") { ReceivePlayerPresence(p, sender); return; }
        if (kind == "drop") { if (sender == sessionHost && !Authority) ReceiveDrop(p); return; }
        string id = p.Value<string>("attempt") ?? "";
        if (kind == "prepare" && sender == sessionHost && !Authority)
        {
            if (!Guid.TryParseExact(id, "N", out _) || p.Value<string>("signature") != Signature) return;
            ulong[] incoming = p["players"]!.ToObject<ulong[]>()!;
            if (!PartyHealth.ValidRoster(incoming, sessionHost) || !incoming.Contains(Me)
                || incoming.Except(Members).Any()) return;
            if (mode == Phase.Preparing && id == attempt) { Send(new JObject { ["kind"] = "ready" }); return; }
            // A readmitted player enters this stage straight from the lobby.
            bool rejoin = p["rejoin"] is JArray returning && returning.ToObject<ulong[]>()!.Contains(Me);
            string origin = rejoin ? "Lobby" : p.Value<string>("origin") ?? "Lobby";
            if (State != origin || (origin == "Lobby" ? mode != Phase.Lobby : coopRun == null
                || (origin == "Won" ? mode != Phase.Fighting : origin != "Rest" || mode != Phase.Rest))) return;
            if (!ValidateBoss(p) || !AcceptRunDescriptor(p, incoming, origin, rejoin)) { status = "Boss或连战数据不匹配"; return; }
            p["origin"] = origin;
            ResetRound(p["run"] != null); attempt = id; command = p; roster = incoming; arenaScene = p.Value<string>("scene")!;
            mode = Phase.Preparing; deadline = Time.unscaledTime + 90;
            if (p["run"] != null) NormalizeRunCocoon();
            Send(new JObject { ["kind"] = "ready" });
            status = rejoin ? "正在归队，从第" + (RunIndex + 1) + "场继续连战" : "已就绪，等待房主"; return;
        }
        if (id != attempt || attempt.Length == 0 || !roster.Contains(sender)) return;
        if (HandleRunMessage(p, sender)) return;
        if (kind == "ready" && Authority && challenge?.Ready(sender, id) == true) StartLoading();
        else if (kind == "load" && sender == sessionHost && mode == Phase.Preparing) BeginArena();
        else if (kind == "loaded" && Authority && mode == Phase.Loading && p.Value<string>("scene") == arenaScene
            && challenge?.Loaded(sender, id) == true) StartCombat();
        else if (kind == "go" && sender == sessionHost && mode == Phase.Loading) { goReceived = true; TryReleaseCombat(); }
        else if (kind == "victory" && sender == sessionHost && !Authority && mode == Phase.Fighting && State == "Fight")
        {
            wonAnnounced = true;
            Applying(() => InvokeController("OnWin", "coop authoritative result"));
        }
        else if (kind == "return" && sender == sessionHost && !Authority) BeginReturn(p.Value<string>("reason") ?? "coop return");
        else if (kind == "returned" && Authority && mode == Phase.Returning) challenge?.Returned(sender, id);
        else if (kind == "abort-request" && Authority)
        {
            // Only a failed load is the sender's own problem. The cancel button still ends the fight for everyone.
            if (p.Value<bool>("failed") && CanContinueWithout) LosePlayers(new[] { sender }, "队友加载失败");
            else Abort("队友请求取消挑战");
        }
        else if (kind == "boss-state" && sender == sessionHost && !Authority && mode == Phase.Fighting) ApplyBossSnapshot(p);
        else if (kind == "native-scene" && sender == sessionHost && !Authority && mode == Phase.Fighting) ReceiveNativeScene(p, sender);
        else if (kind == "native-audio" && sender == sessionHost && !Authority && (mode == Phase.Loading || mode == Phase.Fighting)) ReceiveNativeAudio(p);
        else if (kind == "hit-feedback" && sender == sessionHost && !Authority && mode == Phase.Fighting) ApplyHitVisual(p, sender);
        else if (kind == "phantom-guard" && sender == sessionHost && !Authority && (mode == Phase.Loading || mode == Phase.Fighting)) ReceivePhantomGuard(p);
        else if (kind == "dancer-decision" && sender == sessionHost && !Authority && mode == Phase.Fighting) ApplyDancerDecision(p, sender);
        else if (kind == "boss-decision" && sender == sessionHost && !Authority && mode == Phase.Fighting) ApplyDancerDecision(p, sender);
        else if (kind == "dancer-pattern" && sender == sessionHost && !Authority && mode == Phase.Fighting) ApplyDancerPattern(p, sender);
        else if (kind == "clover-visibility" && sender == sessionHost && !Authority && mode == Phase.Fighting) ReceiveCloverVisibility(p, sender);
        else if (kind == "effigy-fsm" && sender == sessionHost && !Authority && mode == Phase.Fighting) ReceiveEffigyFsm(p);
        else if (kind == "effigy-hit" && Authority && mode == Phase.Fighting) ReceiveEffigyHit(p, sender);
        else if (kind == "mother-fsm" && sender == sessionHost && !Authority && mode == Phase.Fighting) ReceiveMotherFrame(p, sender);
        else if (kind == "mother-contact" && Authority && mode == Phase.Fighting) ReceiveMotherContact(p, sender);
        else if (kind == "arena-pose" && sender == sessionHost && !Authority && mode == Phase.Fighting) ReceiveArenaPose(p, sender);
        else if (kind == "lost-lace-motion" && sender == sessionHost && !Authority && mode == Phase.Fighting) ReceiveLostLaceMotion(p, sender);
        else if ((kind == "cage-plan" || kind == "cage-summon") && sender == sessionHost && !Authority && mode == Phase.Fighting) ApplyCageDecision(p, kind == "cage-summon");
        else if (kind == "intro" && sender == sessionHost && !Authority && mode == Phase.Fighting
            && p.Value<string>("scene") == arenaScene)
            introProgress?.Accept(id, sender, p.Value<uint>("seq"), p.Value<bool>("landed"), p.Value<bool>("finished"));
    }
    private static bool StartFight(object[] __args)
    {
        if (!Self.Active || Self.applying) return true;
        Self.Prepare(__args[0], (int)__args[1], __args[2] as string); return false;
    }
    private void Prepare(object boss, int tier, string? statue)
    {
        if (coopRun != null) { status = "请先完成或取消当前连战"; return; }
        if (!Authority) { GuestSelectBoss(boss,tier,statue); return; }
        if (mode != Phase.Lobby || State != "Lobby") return;
        ulong[] players = localHarness ? Enumerable.Range(0, simulationPlayers.Value).Select(i => Me + (ulong)i).ToArray() : Members;
        if (!PartyHealth.ValidRoster(players, Me) || (!localHarness && players.Any(p => p != Me && (!peers.TryGetValue(p, out var peer)
            || Time.unscaledTime - peer.Seen > 15 || peer.Signature != Signature || peer.State != "Lobby" || peer.Phase != "Lobby"))))
        { status = "支持 1～200 人，请等当前队员全部进入同版本大厅"; return; }
        float healthScale;
        try { healthScale = RoomBossScale(players.Length); }
        catch (ArgumentException) { status = "房间 Boss 血量加成无效，应为 0～2000%"; return; }
        ResetRound(); roster = players; challenge = new Challenge(players, players.Length);
        foreach (ulong player in players.Where(player => player != Me))
            if (peers.TryGetValue(player, out var peer)) roundSessions[player] = peer.Token;
        attempt = challenge.Prepare(); mode = Phase.Preparing;
        arenaScene = (string)Value(boss, "EntryScene")!;
        command = new JObject { ["kind"] = "prepare", ["boss"] = (string)Value(boss, "Id")!, ["tier"] = tier,
            ["statue"] = statue, ["scene"] = arenaScene, ["signature"] = Signature, ["players"] = JArray.FromObject(players),
            ["bindings"] = Convert.ToInt32(Value(Controller!, "WorkshopBindings")), ["healthScale"] = healthScale, ["healthBonus"] = RoomBossBonus };
        deadline = Time.unscaledTime + 60; Send(command);
        status = "等待当前 " + players.Length + " 名玩家就绪，Boss 血量 ×" + healthScale;
        if (challenge.Ready(Me, attempt)) StartLoading();
        if (localHarness) foreach (ulong p in players.Where(p => p != Me)) if (challenge.Ready(p, attempt)) StartLoading();
    }
    private bool ValidateBoss(JObject p)
    {
        object? boss = Call("Godhome.BossCatalog", "Find", p.Value<string>("boss"));
        string expected = p.Value<bool>("runRest") && p["run"] is JObject ? (string)Prop("Godhome.PantheonCatalog", "RestScene")! : boss == null ? "" : (string)Value(boss, "EntryScene")!;
        return boss != null && expected == p.Value<string>("scene") && (bool)Value(boss, "ArenaReady")!
            && p.Value<int>("tier") >= 0 && p.Value<int>("tier") <= 2 && p.Value<int>("bindings") >= 0 && p.Value<int>("bindings") <= 15
            && PartyHealth.ValidScale(p.Value<float>("healthScale")) && PartyHealth.ValidRoomBonus(p.Value<float>("healthBonus"))
            && p["players"] is JArray party && party.Count >= 1 && party.Count <= PartyHealth.MaxPlayers
            && Math.Abs(p.Value<float>("healthScale") - PartyHealth.FromRoomBonus(party.Count, p.Value<float>("healthBonus"))) < 0.001f;
    }
    private void StartLoading() { Send(new JObject { ["kind"] = "load" }); BeginArena(); }
    private void BeginArena()
    {
        if (command == null || State != (command.Value<string>("origin") ?? "Lobby")) { if (Authority) Abort("战场初始化状态不一致"); return; }
        object boss = Call("Godhome.BossCatalog", "Find", command.Value<string>("boss"))!;
        arenaScenes.Clear(); arenaScenes.Add(arenaScene); if (!RunRest) arenaScenes.Add((string)Value(boss, "Scene")!);
        ClearArenaCaches(); mode = Phase.Loading; deadline = Time.unscaledTime + 90; rejoinDeadline = Time.unscaledTime + 45;
        if (!RunRest) BeginIntro();
        if (coopRun != null) EnterRunArena();
        else Applying(() =>
        {
            var bindings = AccessTools.Property(T("Godhome.ModeController"), "WorkshopBindings");
            bindings.SetValue(Controller, Enum.ToObject(bindings.PropertyType, command.Value<int>("bindings")));
            AccessTools.Method(T("Godhome.ModeController"), "StartFight", new[] { T("Godhome.BossDef"), typeof(int), typeof(string) })
                .Invoke(Controller, new object?[] { boss, command.Value<int>("tier"), command.Value<string>("statue") });
        });
        if (RunRest ? State != "ToRest" && State != "Rest" : State != "ToFight" && State != "Fight")
        { if (Authority) Abort("圣所拒绝开始挑战"); else Send(new JObject { ["kind"] = "abort-request", ["failed"] = true }); }
        status = "正在进入战场，等待所有玩家加载";
    }
    private void StartCombat()
    {
        if (challenge?.Phase != Phase.Fighting || command == null || recordStore == null) return;
        if (coopRun != null)
        {
            if (!RunRest) StartRunStageRecord();
        }
        else recordStore.Begin(attempt, command.Value<string>("boss")!, command.Value<int>("tier"), roster, localHarness);
        RebuildRecords(); PublishRecords();
        TickPhantomGuard(true); rejoining.Clear();
        Send(new JObject { ["kind"] = "go" }); goReceived = true; TryReleaseCombat();
        Logger.LogInfo("All " + roster.Length + " players loaded; authoritative combat started, attempt=" + attempt);
    }
    private void TryReleaseCombat()
    {
        if (ReleaseRunRest()) return;
        if (!goReceived || State != "Fight" || Scene != arenaScene) return;
        mode = Phase.Fighting; ReleaseArena(); ReleaseEffigy(); ReleaseNativeScene(); DrainCombat();
        if (!Authority) NetworkDataSender.SendEnemyCatchupRequest(arenaScene);
        status = "合作挑战中，房主同步 Boss";
    }
    private static bool Win()
    {
        if (!Self.Active || Self.applying) return true;
        if (!Self.Authority || Self.mode != Phase.Fighting || Self.wonAnnounced) return false;
        if (!Self.localHarness && !(Self.EffigyRound ? Self.EffigyEndEvidence()
            : Self.NativeSceneRound ? Self.SpecialNativeEndEvidence() : Self.AllBossesDead() || Self.DancerEndEvidence() || Self.nativeExtraction))
        { Self.status = "等待 Boss 死亡状态确认"; return false; }
        return true;
    }
    private static void Won()
    {
        if (!Self.Active || !Self.Authority || Self.mode != Phase.Fighting || State != "Won" || Self.wonAnnounced) return;
        Self.wonAnnounced = true; Self.finishAt = Time.unscaledTime + 3;
        Self.Send(new JObject { ["kind"] = "victory" });
    }
    private static bool ReturnLobby(object[] __args)
    {
        if (!Self.Active || Self.applying) return true;
        if (!Self.Authority) return false;
        if (!Self.Round) return true;
        if (!Self.returnStarted)
        {
            bool victory = State == "Won" && Self.wonAnnounced && (Self.coopRun == null || Self.coopRun.Finalizing);
            if (Self.coopRun != null && !Self.coopRun.Finalizing) Self.coopRun.Barrier?.Cancel();
            if (victory && Self.coopRun == null)
            {
                bool assisted = Self.localHarness || (bool)Value(Controller!, "fightAssisted")!;
                Self.recordStore!.Clear(Self.attempt, Convert.ToSingle(Value(Controller!, "FightElapsed")), assisted);
                Self.RebuildRecords(); Self.PublishRecords();
            }
            Self.challenge?.Finish(Self.attempt, victory);
            if (Self.challenge?.Phase != Phase.Returning) Self.challenge?.Abort();
            Self.returnStarted = true; Self.mode = Phase.Returning; Self.ReleaseIntro(); Self.ReleaseArena(); Self.deadline = Time.unscaledTime + 90;
            Self.Send(new JObject { ["kind"] = "return", ["reason"] = (string)__args[0] });
        }
        return true;
    }
    private void BeginReturn(string reason)
    {
        coopRun?.Barrier?.Cancel();
        if (Authority && challenge?.Phase != Phase.Returning) challenge?.Abort();
        mode = Phase.Returning; returnStarted = true; ReleaseIntro(); ReleaseArena(); deadline = Time.unscaledTime + 90;
        if (coopRun != null && (State == "Rest" || State == "ToRest"))
        {
            Applying(() => { RunCall("FailRun", reason, false); RunCall("LeaveForLobby", null, reason); }); return;
        }
        if (State == "Fight" || State == "Won" || State == "ToFight") Applying(() => InvokeController("ReturnToLobby", reason, false));
    }
    private void Abort(string reason)
    {
        status = reason;
        if (attempt.Length == 0 || mode == Phase.Returning || mode == Phase.Fault) return;
        challenge?.Abort();
        Send(new JObject { ["kind"] = "return", ["reason"] = reason }); BeginReturn(reason);
    }
    private void TickProtocol()
    {
        IgnoreLocalStall();
        if (Time.unscaledTime >= nextHello)
        {
            nextHello = Time.unscaledTime + 3;
            Send(new JObject { ["kind"] = "hello", ["signature"] = Signature, ["state"] = State,
                ["session"] = sessionToken, ["phase"] = mode.ToString(), ["runId"] = coopRun?.Id,
                ["waiting"] = Authority && coopRun != null ? JArray.FromObject(RunRejoin.Waiting(coopRun.Players, coopRun.Active, coopRun.RejoinFailures)) : null });
        }
        // A timed-out acknowledgement must not permanently poison an otherwise
        // healthy lobby. Actual scene-transition faults remain visible.
        if (mode == Phase.Fault && State == "Lobby") { ResetRound(); status = "已恢复大厅，请等队友就绪后重新选择 Boss"; }
        if (!Round) return;
        // Native solo death and arena faults can enter ToLobby without calling
        // ReturnToLobby. Bring the network barrier into the same failure path.
        if (mode != Phase.Returning && mode != Phase.Fault && (State == "ToLobby" || (State == "Lobby" && mode == Phase.Fighting)))
        {
            if (Authority) Abort("原生挑战已结束，正在返回大厅（不记通关）");
            else BeginReturn("本地挑战已结束，正在返回大厅");
            return;
        }
        if (!localHarness && Owner != sessionHost && mode != Phase.Returning)
        { BeginReturn("房主变化，本场取消"); status = "房主变化，正在安全返回大厅"; return; }
        if (!Authority && mode != Phase.Returning && peers.TryGetValue(sessionHost, out var hostPeer) && Time.unscaledTime - hostPeer.Seen > 20)
        { BeginReturn("房主连接中断，本场取消且不记通关"); status = "房主连接中断，正在安全返回大厅"; return; }
        if (Authority && mode != Phase.Returning && !localHarness) CheckPeers();
        if (mode == Phase.Preparing || mode == Phase.Loading) CheckBarrierDeadline();
        CheckTeamDown();
        if (mode == Phase.Loading && (RunRest ? RestArrivalReady() : State == "Fight" && Scene == arenaScene && BossHealthReady()) && !loadedSent)
        {
            loadedSent = true; if (!RunRest) FreezeArena();
            if (Authority)
            {
                bool all = challenge!.Loaded(Me, attempt);
                if (localHarness) foreach (ulong p in roster.Where(p => p != Me)) all |= challenge.Loaded(p, attempt);
                if (all) StartCombat();
            }
            else Send(new JObject { ["kind"] = "loaded", ["scene"] = Scene });
        }
        if (mode == Phase.Loading) { if (!RunRest) FreezeArena(); TryReleaseCombat(); }
        if (Authority && mode == Phase.Fighting && wonAnnounced && State == "Won" && Time.unscaledTime >= finishAt)
        { finishAt = float.PositiveInfinity; InvokeController("OnArenaComplete"); }
        if (mode == Phase.Returning && State == "Lobby" && !lobbyRecoveryPending && lastReturned != attempt)
        {
            lastReturned = attempt;
            if (Authority)
            {
                challenge?.Returned(Me, attempt);
                if (localHarness) foreach (ulong p in roster.Where(p => p != Me)) challenge?.Returned(p, attempt);
            }
            else Send(new JObject { ["kind"] = "returned" });
            Logger.LogInfo("Returned to lobby; world records revision=" + recordStore?.Data.Revision);
        }
        if (Authority && !localHarness && mode == Phase.Returning && State == "Lobby" && lastReturned == attempt)
        {
            ulong[] roomMembers = Members;
            var reachable = roster.Where(player => player == Me || (roomMembers.Contains(player)
                && peers.TryGetValue(player, out var peer) && Time.unscaledTime - peer.Seen <= 20)).ToArray();
            if (challenge?.FinishReturnAfterDisconnect(attempt, Me, reachable) == true)
                Logger.LogInfo("Return barrier complete for reachable participants; departed peers do not block the next challenge");
        }
        if (mode == Phase.Returning && (Authority ? challenge?.Phase == Phase.Lobby : lastReturned == attempt))
        { ResetRound(); status = localHarness ? "模拟流程完成，未增加通关记录" : "已返回大厅，通关记录以房主确认结果为准"; }
        else if (mode == Phase.Returning && Time.unscaledTime > deadline)
        {
            ReleaseIntro(); ReleaseArena();
            if (State == "Lobby") { ResetRound(); status = "已回大厅；旧场返回确认已结束，请等待队友重新就绪"; }
            else { mode = Phase.Fault; status = "本地场景返回超时，请保留日志并退出测试房间"; }
        }
        if (Authority && mode == Phase.Fighting && Time.unscaledTime >= snapshotAt)
        { snapshotAt = Time.unscaledTime + 1; SendBossSnapshot(); }
    }
}
