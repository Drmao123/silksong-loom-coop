using LoomCoop.Core;
using Newtonsoft.Json;

int passed = 0;
void Check(bool ok, string name) { if (!ok) throw new Exception(name); passed++; Console.WriteLine("PASS " + name); }
void Throws(Action action, string name) { bool thrown = false; try { action(); } catch { thrown = true; } Check(thrown, name); }
foreach (int count in new[] { 2, 3 })
{
    ulong[] members = Enumerable.Range(1, count).Select(n => (ulong)n).ToArray();
    var game = new Challenge(members, count); string id = game.Prepare();
    for (int n = 0; n < count - 1; n++) Check(!game.Ready(members[n], id), count + "p ready waits for every peer");
    Check(!game.Ready(members[0], id), count + "p duplicate ready rejected");
    Check(!game.Ready(99, id) && !game.Ready(members.Last(), "stale"), count + "p stranger/stale ready rejected");
    Check(game.Ready(members.Last(), id) && game.Phase == Phase.Loading, count + "p ready enters loading, not combat");
    Check(!game.Finish(id, true), count + "p cannot win before loaded");
    for (int n = 0; n < count - 1; n++) Check(!game.Loaded(members[n], id), count + "p loading waits for every peer");
    Check(!game.Loaded(members[0], id), count + "p duplicate load rejected");
    Check(game.Loaded(members.Last(), id) && game.Phase == Phase.Fighting, count + "p final loaded acknowledgement starts combat");
    Check(!game.Loaded(members.Last(), id), count + "p duplicate go rejected");
    Check(!game.Finish("old", true) && game.Finish(id, true), count + "p only current attempt can finish");
    Check(!game.Finish(id, true), count + "p result is idempotent");
    for (int n = 0; n < count - 1; n++) Check(!game.Returned(members[n], id), count + "p return waits for every peer");
    Check(game.Returned(members.Last(), id) && game.Phase == Phase.Lobby, count + "p all peers returned");
    string next = game.Prepare(); Check(next != id && !game.Ready(members.Last(), id), count + "p old attempt packets rejected on rematch");
    game.CheckMembers(members.Take(count - 1)); Check(game.Phase == Phase.Fault, count + "p unnamed membership change does not shrink quorum");
}
Throws(() => new Challenge(new ulong[] { 1, 1, 2 }), "duplicate roster rejected");
Throws(() => new Challenge(new ulong[] { 0, 1 }, 2), "zero peer identity rejected");
var solo = new Challenge(new ulong[] { 1 }, 1); string soloId = solo.Prepare();
Check(solo.Ready(1, soloId) && solo.Phase == Phase.Loading, "one real player immediately passes readiness barrier");
Check(solo.Loaded(1, soloId) && solo.Phase == Phase.Fighting, "one real player can enter combat without synthetic peers");
Check(solo.Finish(soloId, true) && solo.Returned(1, soloId) && solo.Phase == Phase.Lobby, "one-player win returns without waiting for nonexistent guest");
string soloAgain = solo.Prepare(); solo.Abort();
Check(solo.Returned(1, soloAgain) && !solo.Victory, "solo cancellation remains a non-clear");
var healthPolicy = new PartyHealth();
Check(healthPolicy.Scale(1) == 1f && healthPolicy.Scale(2) == 1.5f && healthPolicy.Scale(3) == 2f, "default HP scales follow actual one/two/three-player roster");
Check(PartyHealth.ValidRoster(new ulong[] { 1 }, 1) && PartyHealth.ValidRoster(new ulong[] { 1, 2 }, 1)
    && PartyHealth.ValidRoster(new ulong[] { 1, 2, 3 }, 1), "dynamic parties accept one to three real players");
Check(!PartyHealth.ValidRoster(Array.Empty<ulong>(), 1) && !PartyHealth.ValidRoster(Enumerable.Range(1, PartyHealth.MaxPlayers + 1).Select(n => (ulong)n).ToArray(), 1)
    && !PartyHealth.ValidRoster(new ulong[] { 1, 1 }, 1) && !PartyHealth.ValidRoster(new ulong[] { 2 }, 1)
    && !PartyHealth.ValidRoster(new ulong[] { 1, 0 }, 1), "invalid dynamic rosters cannot start");
Check(PartyHealth.ScaledHp(1300, 1f) == 1300 && PartyHealth.ScaledHp(1300, 1.5f) == 1950
    && PartyHealth.ScaledHp(1300, 2f) == 2600, "First Sinner HP uses selected party multiplier");
Check(PartyHealth.ScaledHp(101, 1.5f) == 152, "fractional HP rounds up");
Check(PartyHealth.ScaledHp(0, 2f) == 0 && PartyHealth.ScaledHp(-1, 2f) == -1, "HP scaling cannot revive a dead/sentinel boss");
Check(PartyHealth.ScaledHp(int.MaxValue, 20f) == PartyHealth.MaxHp, "HP scaling is capped without integer overflow");
Check(new PartyHealth(1f, 2f, 3.5f).Scale(3) == 3.5f, "host can configure per-count HP multipliers");
Throws(() => new PartyHealth(1, 3, 2), "HP scales must not decrease when player count increases");
Throws(() => new PartyHealth(float.NaN, 2, 3), "NaN HP config rejected");
Throws(() => new PartyHealth(1, float.PositiveInfinity, 3), "infinite HP config rejected");
Throws(() => new PartyHealth(1, 2, PartyHealth.MaxScale + 1), "excessive HP scale beyond three-player room maximum rejected");
Throws(() => healthPolicy.Scale(0), "zero-player HP selection rejected");
Throws(() => healthPolicy.Scale(PartyHealth.MaxPlayers + 1), "unsupported four-player HP selection rejected");
Throws(() => PartyHealth.ScaledHp(100, 0), "zero HP multiplier rejected");
var cancelled = new Challenge(new ulong[] { 1, 2 }, 2); string cancelledId = cancelled.Prepare(); cancelled.Abort();
Check(!cancelled.Victory && !cancelled.Ready(2, cancelledId), "aborted prepare cannot become victory");
Check(!cancelled.Returned(1, cancelledId) && cancelled.Returned(2, cancelledId), "aborted attempt has return barrier");

foreach (int count in new[] { 2, 3 })
{
    ulong[] players = Enumerable.Range(1, count).Select(n => (ulong)n).ToArray();
    var interrupted = new Challenge(players, count); string round = interrupted.Prepare();
    Check(!interrupted.FinishReturnAfterDisconnect(round, 1, new ulong[] { 1 }), count + "p cannot recover while preparing");
    interrupted.Abort();
    Check(!interrupted.FinishReturnAfterDisconnect(round, 1, new ulong[] { 1 }), count + "p host must arrive before recovery");
    interrupted.Returned(1, round);
    Check(!interrupted.FinishReturnAfterDisconnect(round, 1, players), count + "p reachable guest still needs return acknowledgement");
    Check(!interrupted.FinishReturnAfterDisconnect("old", 1, new ulong[] { 1 })
        && !interrupted.FinishReturnAfterDisconnect(round, 99, new ulong[] { 99 })
        && !interrupted.FinishReturnAfterDisconnect(round, 1, new ulong[] { 1, 99 }), count + "p return rejects stale attempt and outsiders");
    if (count == 3)
    {
        Check(!interrupted.FinishReturnAfterDisconnect(round, 1, new ulong[] { 1, 2 }), "3p one reachable unreturned peer still blocks return");
        interrupted.Returned(2, round);
    }
    Check(interrupted.FinishReturnAfterDisconnect(round, 1, players.Take(count - 1)) && !interrupted.Victory, count + "p departed guest does not block cancelled return");
    string rematch = interrupted.Prepare();
    foreach (ulong player in players.Take(count - 1)) interrupted.Ready(player, rematch);
    Check(interrupted.Phase == Phase.Preparing && !interrupted.Ready(players.Last(), round), count + "p rejoin needs fresh full-roster readiness");
    Check(interrupted.Ready(players.Last(), rematch), count + "p rejoined guest can start rematch without host restart");
    foreach (ulong player in players) interrupted.Loaded(player, rematch);
    interrupted.Finish(rematch, true); interrupted.Returned(1, rematch);
    Check(!interrupted.FinishReturnAfterDisconnect(rematch, 1, players), count + "p online victory retains full return barrier");
    Check(interrupted.FinishReturnAfterDisconnect(rematch, 1, new ulong[] { 1 }) && interrupted.Victory,
        count + "p disconnect after committed win ends return without changing result");
}
string introAttempt = Guid.NewGuid().ToString("N"); var intro = new IntroProgress(introAttempt, 1);
Check(!intro.CanRelease(true, false), "intro cannot release on timer/local state alone");
Check(!intro.Accept(introAttempt, 2, 1, true, true) && !intro.Accept("old", 1, 1, true, true), "intro rejects guest authority and previous attempt");
Check(!intro.Accept(introAttempt, 1, 0, true, true) && !intro.Accept(introAttempt, 1, 1, false, true), "intro rejects zero sequence and impossible milestones");
Check(intro.Accept(introAttempt, 1, 1, true, false) && intro.Landed && !intro.Finished, "host landing does not prematurely end cutscene");
Check(!intro.CanRelease(true, false) && !intro.Accept(introAttempt, 1, 1, true, true), "landing alone and duplicate packets cannot release intro");
Check(!intro.Accept(introAttempt, 1, 2, false, false), "intro milestones cannot move backwards");
Check(intro.Accept(introAttempt, 1, 2, true, true), "host confirms actual intro completion");
Check(!intro.CanRelease(false, false) && !intro.CanRelease(true, true), "client must finish native shrine cleanup and release Godhome locks");
Check(intro.CanRelease(true, false), "client resumes only after host and native cleanup complete");
Check(!intro.Accept(introAttempt, 1, 3, true, false), "late incomplete snapshot cannot reopen cutscene");
Check(!new IntroProgress(Guid.NewGuid().ToString("N"), 1).CanRelease(true, false), "rematch starts with fresh intro barrier");

string epoch = Guid.NewGuid().ToString("N"); byte[] payload = { 8, 1, 2, 3, 4 };
byte[] envelope = CombatEnvelope.Encode(epoch, 7, payload);
Check(CombatEnvelope.Decode(envelope, out string decodedId, out uint seq, out byte[] decoded) && decodedId == epoch && seq == 7 && payload.SequenceEqual(decoded), "combat payload/epoch/sequence round trip");
for (int length = 0; length < 26; length++) Check(!CombatEnvelope.Decode(envelope.Take(length).ToArray(), out _, out _, out _), "truncated combat envelope " + length);
Throws(() => CombatEnvelope.Encode(epoch, 0, payload), "zero combat sequence rejected");
Throws(() => CombatEnvelope.Encode("invalid", 1, payload), "invalid combat epoch rejected");
Check(CombatPolicy.CanSend(8, 2, 1, new ulong[] { 1, 2, 3 }), "participant can send damage request");
foreach (byte type in new byte[] { 7, 11, 12, 13, 14, 15, 18, 24, 26, 31, 42, 43, 44, 47, 48 })
    Check(!CombatPolicy.CanSend(type, 2, 1, new ulong[] { 1, 2, 3 }) && CombatPolicy.CanSend(type, 1, 1, new ulong[] { 1, 2, 3 }), "host owns combat message " + type);
Check(!CombatPolicy.CanSend(8, 99, 1, new ulong[] { 1, 2, 3 }), "outsider damage rejected");
var replay = new CombatReplayWindow();
Check(replay.Accept(2, 8, 4) && !replay.Accept(2, 8, 4) && !replay.Accept(2, 8, 3), "duplicate and reordered damage rejected");
Check(replay.Accept(2, 11, 2) && replay.Accept(3, 8, 1), "sequence windows isolated by message type and sender");
replay.Clear(); Check(replay.Accept(2, 8, 1), "sequence resets for new attempt");

string root = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine("work", "coop-dev", "record-tests"));
string directory = Path.Combine(root, Guid.NewGuid().ToString("N")); string world = Guid.NewGuid().ToString("N");
var store = new WorldRecordStore(directory, world); string attempt = Guid.NewGuid().ToString("N");
Check(store.Begin(attempt, "moss_mother", 1, new ulong[] { 1, 2, 3 }, false), "host durably begins attempt");
Check(!store.Begin(attempt, "moss_mother", 1, new ulong[] { 1, 2, 3 }, false), "duplicate start cannot add attempt");
Check(store.Clear(attempt, 18.5f, false), "host durably commits a clear");
Check(!store.Clear(attempt, 9f, false), "duplicate victory cannot add a clear or improve time");
var loaded = new WorldRecordStore(directory, world);
Check(loaded.Data.Bosses["moss_mother"].Clears == 1 && loaded.Data.Bosses["moss_mother"].Attempts == 1 && loaded.Data.Bosses["moss_mother"].TierClears[1] == 1 && loaded.Data.Bosses["moss_mother"].BestTime == 18.5f, "clear/tier/time survive store reload");
Check(!loaded.Clear(attempt, 1, false), "deduplication receipt survives process-style reload");
string soloWorld = Guid.NewGuid().ToString("N"); var soloStore = new WorldRecordStore(Path.Combine(directory, "solo"), soloWorld);
string soloClear = Guid.NewGuid().ToString("N");
Check(soloStore.Begin(soloClear, "moss_mother", 0, new ulong[] { 1 }, false) && soloStore.Clear(soloClear, 21f, false),
    "one real player's normal clear is saved without simulation flag");
var soloReload = new WorldRecordStore(Path.Combine(directory, "solo"), soloWorld);
Check(soloReload.Data.Bosses["moss_mother"].Clears == 1 && soloReload.Data.Receipts[soloClear].Players.SequenceEqual(new ulong[] { 1 }),
    "one-player record survives reload with actual roster");
var snapshotCopy = soloStore.Snapshot(); snapshotCopy.Bosses["moss_mother"].Clears = 999;
Check(soloStore.Data.Bosses["moss_mother"].Clears == 1 && snapshotCopy.Receipts.Count == 0,
    "optimized progress snapshot is isolated without copying private receipt history");
Check(CombatLogPolicy.Repetitive("已找到boss，activeInHierarchy=True, bossFsm.enabled=True")
    && CombatLogPolicy.Repetitive("SetState(Idle) 调用完毕，切换后状态=Idle")
    && CombatLogPolicy.Repetitive("发送状态: Boss=Control, Event=Idle")
    && CombatLogPolicy.Repetitive("收到Boss状态: Boss=Weaver, Fsm=Control")
    && CombatLogPolicy.Repetitive("attack type: Nail Damage: 21"), "known verbose XvX informational combat messages filtered");
Check(!CombatLogPolicy.Repetitive("SetState custom diagnostic") && !CombatLogPolicy.Repetitive("Boss exception")
    && !CombatLogPolicy.Repetitive("[Godhome] 胜利 / victory") && !CombatLogPolicy.Repetitive("REALTIME MENU open=True")
    && !CombatLogPolicy.Repetitive(null!), "unrelated logs and diagnostics preserved");
Throws(() => loaded.Clear(attempt, float.NaN, false), "NaN duration rejected");
Throws(() => loaded.Clear(attempt, float.PositiveInfinity, false), "infinite duration rejected");
string assisted = Guid.NewGuid().ToString("N");
loaded.Begin(assisted, "moss_mother", 0, new ulong[] { 1, 2 }, true);
Check(!loaded.Clear(assisted, 2, false) && loaded.Data.Bosses["moss_mother"].Clears == 1, "synthetic assisted attempt cannot become production clear");
string laterAssisted = Guid.NewGuid().ToString("N");
loaded.Begin(laterAssisted, "moss_mother", 0, new ulong[] { 1, 2 }, false);
Check(!loaded.Clear(laterAssisted, 2, true) && !loaded.Clear(laterAssisted, 2, false), "mid-fight assistance permanently prevents clear");
var other = new WorldRecordStore(directory, Guid.NewGuid().ToString("N"));
Check(other.Data.Bosses.Count == 0, "world progress is isolated");
Throws(() => new WorldRecordStore(directory, "../escape"), "record filename path traversal rejected");
var mirror = new WorldRecordStore(Path.Combine(directory, "guest"), world);
Check(mirror.Adopt(loaded.Snapshot()) && mirror.Data.Bosses["moss_mother"].Clears == 1 && mirror.Data.Receipts.Count == 0, "guest persists authoritative summary without host receipts");
Check(!mirror.Adopt(loaded.Snapshot()), "duplicate progress summary is idempotent");
var old = loaded.Snapshot(); old.Revision = 0;
Check(!mirror.Adopt(old), "old progress revision rejected");
var conflict = loaded.Snapshot(); conflict.Bosses["moss_mother"].BestTime = 1;
Throws(() => mirror.Adopt(conflict), "conflicting same-revision summary rejected");
var wrongWorld = loaded.Snapshot(); wrongWorld.World = Guid.NewGuid().ToString("N");
Throws(() => mirror.Adopt(wrongWorld), "another world's summary rejected");
var invalid = loaded.Snapshot(); invalid.Bosses["moss_mother"].TierClears = new[] { 0, 0, 0 };
Throws(() => mirror.Adopt(invalid), "inconsistent tier counts rejected");
string file = Path.Combine(directory, world + ".json");
File.WriteAllText(file + ".tmp", "interrupted write");
Check(new WorldRecordStore(directory, world).Data.Revision == loaded.Data.Revision, "interrupted temp file does not replace committed data");
File.WriteAllText(file, "corrupt primary");
var recovered = new WorldRecordStore(directory, world);
Check(recovered.Data.Revision > 0 && recovered.Data.Bosses["moss_mother"].Clears == 1, "corrupt primary recovers from backup");
recovered.Begin(Guid.NewGuid().ToString("N"), "bell_beast", 0, new ulong[] { 1, 2 }, false);
Check(File.ReadAllText(file + ".bak").Contains(world), "recovery write preserves known-good backup");
File.WriteAllText(file, "bad"); File.WriteAllText(file + ".bak", "bad");
Throws(() => new WorldRecordStore(directory, world), "corrupt primary and backup fail without overwriting data");
var visualWindow = new HitVisualWindow();
HitVisual Visual(uint sequence = 1, ulong attacker = 2) => new() { Sequence = sequence, Attacker = attacker, Target = "MossMother", Damage = 21 };
ulong[] party = { 1, 2, 3 };
Check(visualWindow.Accept(Visual(), 1, 1, 3, party), "third player sees host-confirmed teammate hit");
Check(!visualWindow.Accept(Visual(), 1, 1, 3, party), "observer effects deduplicated");
Check(!visualWindow.Accept(Visual(2), 2, 1, 3, party), "untrusted peer cannot publish confirmed effects");
Check(visualWindow.Accept(Visual(2, 1), 1, 1, 3, party), "observer sees host hit");
Check(!visualWindow.Accept(Visual(3, 3), 1, 1, 3, party), "attacker does not replay own local feedback");
Check(!visualWindow.Accept(Visual(3, 1), 1, 1, 3, party), "own-hit sequence still consumed");
Check(!visualWindow.Accept(Visual(4, 99), 1, 1, 3, party), "outsider attacker rejected");
var badVisual = Visual(4); badVisual.Direction = float.NaN;
Check(!visualWindow.Accept(badVisual, 1, 1, 3, party), "NaN effect direction rejected");
badVisual = Visual(4); badVisual.Target = null;
Check(!visualWindow.Accept(badVisual, 1, 1, 3, party), "null effect target rejected");
badVisual = Visual(4); badVisual.Magnitude = float.PositiveInfinity;
Check(!visualWindow.Accept(badVisual, 1, 1, 3, party), "infinite effect magnitude rejected");
Check(visualWindow.Accept(Visual(4), 1, 1, 3, party), "invalid effects did not consume valid sequence");
visualWindow.Clear();
Check(visualWindow.Accept(Visual(), 1, 1, 3, party), "effect window resets on new boss attempt");
var receipts = new HitReceiptWindow();
Check(receipts.Register(1, "Phantom", 10, false), "missing local hit registers a distinct native damage request");
Check(!receipts.Register(1, "Phantom", 10, false), "duplicate or reordered local registration rejected");
Check(receipts.Confirm(1, "Phantom", 2, 1, 10.2) == HitConfirmation.Unknown, "a peer cannot award local feedback/silk");
Check(receipts.Confirm(1, "Other", 1, 1, 10.2) == HitConfirmation.Unknown, "wrong-target confirmation cannot consume a request");
Check(receipts.Confirm(1, "Phantom", 1, 1, 10.2) == HitConfirmation.Recover, "host damage receipt recovers a missing local presentation once");
Check(receipts.Confirm(1, "Phantom", 1, 1, 10.3) == HitConfirmation.Unknown, "replayed confirmation cannot grant silk twice");
Check(receipts.Register(2, "Phantom", 11, true), "successful prediction registers without requesting a replay");
Check(receipts.Confirm(2, "Phantom", 1, 1, 11.2) == HitConfirmation.AlreadyPresented, "normal local hit cannot double-play or double-gain silk");
receipts.Register(3, "Phantom", 12, false); receipts.Presented(3);
Check(receipts.Confirm(3, "Phantom", 1, 1, 12.2) == HitConfirmation.AlreadyPresented, "presentation after native send is reconciled before its acknowledgement");
receipts.Register(4, "Phantom", 13, false);
Check(receipts.Confirm(4, "Phantom", 1, 1, double.NaN) == HitConfirmation.Unknown, "invalid receipt clock does not consume a valid request");
Check(receipts.Confirm(4, "Phantom", 1, 1, 24) == HitConfirmation.Unknown, "stale recovery is not applied to later gameplay");
receipts.Register(5, "Phantom", 25, false); receipts.Clear();
Check(receipts.Confirm(5, "Phantom", 1, 1, 25.1) == HitConfirmation.Unknown, "old-attempt receipts cannot affect a rematch");
Check(receipts.Register(1, "Phantom", 26, false), "new attempt restarts the local sequence window");
for (uint i = 2; i <= 258; i++) receipts.Register(i, "Phantom", 26, false);
Check(receipts.Confirm(1, "Phantom", 1, 1, 26.1) == HitConfirmation.Unknown, "pending hit recovery history is bounded");
Check(receipts.Confirm(258, "Phantom", 1, 1, 26.1) == HitConfirmation.Recover, "newest request survives history pruning");
byte[] nativeHit = { 8, 10, 20, 30 };
var contextPacket = HitContextTrailer.Append(nativeHit, HitContextFlags.First | HitContextFlags.Harpoon | HitContextFlags.IgnoreBlock);
Check(HitContextTrailer.Strip(contextPacket, out var cleanHit, out var flags) && cleanHit.SequenceEqual(nativeHit)
    && flags == (HitContextFlags.First | HitContextFlags.Harpoon | HitContextFlags.IgnoreBlock), "hit metadata round-trips without modifying XvX native damage payload");
Check(!HitContextTrailer.Strip(nativeHit, out _, out _), "legacy native hit payload remains readable without metadata");
contextPacket[contextPacket.Length-1] = 128;
Check(!HitContextTrailer.Strip(contextPacket, out _, out _), "unknown hit metadata bits rejected");
Throws(() => HitContextTrailer.Append(new byte[] { 11 }, HitContextFlags.First), "non-hit messages cannot carry attacker context");
var decisions = new DecisionWindow();
Check(!decisions.Accept("Dancer A", 1, 2, 1), "guest cannot choose authoritative dancer movement");
Check(!decisions.Accept("Unknown", 1, 1, 1), "decision window rejects unrelated scene actors");
Check(decisions.Accept("Dancer A", 2, 1, 1), "host dancer decision accepted");
Check(!decisions.Accept("Dancer A", 1, 1, 1) && !decisions.Accept("Dancer A", 2, 1, 1), "stale or replayed dancer state cannot overwrite a newer telegraph");
Check(decisions.Accept("Dancer B", 1, 1, 1), "partner dancer has an independent decision sequence");
decisions.Clear();
Check(decisions.Accept("Dancer A", 1, 1, 1), "dancer decisions reset with a new attempt");
foreach (int count in new[] { 1, 2, 3 })
{
    ulong[] runPlayers = Enumerable.Range(1, count).Select(i => (ulong)i).ToArray();
    var runBarrier = new RunBarrier(Guid.NewGuid().ToString("N"), runPlayers, 2);
    string stageOne = Guid.NewGuid().ToString("N"), stageTwo = Guid.NewGuid().ToString("N");
    Check(!runBarrier.StartStage(1, stageOne) && runBarrier.StartStage(0, stageOne), $"{count}p run starts with the first stage only");
    Check(!runBarrier.Won(99, stageOne, false, false) && !runBarrier.Won(1, stageTwo, false, false), $"{count}p run rejects outsider and stale victory reports");
    for (int i = 0; i < runPlayers.Length; i++)
        Check(runBarrier.Won(runPlayers[i], stageOne, i == count-1, false) == (i == count-1), $"{count}p stage win waits for actual participant {i+1}");
    Check(runBarrier.SealStage() && !runBarrier.SealStage() && runBarrier.Completed == 1 && runBarrier.Damaged, $"{count}p stage commits once and keeps any teammate damage");
    Check(!runBarrier.StartStage(1, stageOne), $"{count}p run cannot reuse the old stage packet epoch");
    for (int i = 0; i < runPlayers.Length; i++) Check(runBarrier.RestReady(runPlayers[i]) == (i == count-1), $"{count}p rest does not advance before participant {i+1}");
    Check(runBarrier.StartStage(1, stageTwo) && !runBarrier.RestReady(1), $"{count}p next fight resets rest readiness");
    runBarrier.Cancel();
    Check(!runBarrier.Won(1, stageTwo, false, false) && !runBarrier.SealStage() && !runBarrier.StartStage(1, Guid.NewGuid().ToString("N")), $"{count}p cancelled run cannot later become completed");
}
string runsDir = Path.Combine(directory, "gauntlet-records"), runId = Guid.NewGuid().ToString("N");
var runs = new RunRecordStore(runsDir, world);
Check(runs.Begin(runId, "p1", new[] { "moss_mother", "bell_beast" }, new ulong[] { 1, 2 }, 15, false), "real gauntlet begins durably once");
Check(!runs.Begin(runId, "p1", new[] { "moss_mother", "bell_beast" }, new ulong[] { 1, 2 }, 15, false), "duplicate run start does not add attempts");
Check(!runs.Clear(runId, 42, false, false), "partial gauntlet cannot claim full completion");
string runStage1 = Guid.NewGuid().ToString("N"), runStage2 = Guid.NewGuid().ToString("N");
Check(!runs.Stage(runId, 1, runStage2, false, false) && runs.Stage(runId, 0, runStage1, false, false), "run stages commit only in catalog order");
Check(!runs.Stage(runId, 0, runStage1, false, false) && !runs.Stage(runId, 1, runStage1, false, false), "duplicate stage cannot finish a different boss slot");
Check(runs.Stage(runId, 1, runStage2, true, false) && runs.Clear(runId, 42, false, false), "all catalog stages are required for a full clear");
Check(!runs.Clear(runId, 1, false, false), "duplicate run finish cannot improve best time or count");
var runReload = new RunRecordStore(runsDir, world);
Check(runReload.Data.Pantheons["p1"].Clears == 1 && runReload.Data.Pantheons["p1"].AllBindings && !runReload.Data.Pantheons["p1"].NoHits
    && runReload.Data.Pantheons["p1"].BestTime == 42, "run time, bindings and teammate damage survive reload");
Check(runReload.Data.Receipts[runId].Stages.Count == 2 && runReload.Data.Receipts[runId].Cleared, "durable run receipts prevent replay after process reload");
string assistedRun = Guid.NewGuid().ToString("N");
runReload.Begin(assistedRun, "p1", new[] { "moss_mother" }, new ulong[] { 1 }, 0, true);
runReload.Stage(assistedRun, 0, Guid.NewGuid().ToString("N"), false, false);
Check(!runReload.Clear(assistedRun, 1, false, false) && runReload.Data.Pantheons["p1"].Clears == 1, "synthetic or assisted run never adds a real clear");
string lateAssisted = Guid.NewGuid().ToString("N");
runReload.Begin(lateAssisted, "p2", new[] { "moss_mother" }, new ulong[] { 1, 2, 3 }, 0, false);
runReload.Stage(lateAssisted, 0, Guid.NewGuid().ToString("N"), false, true);
Check(!runReload.Clear(lateAssisted, 1, false, false), "assistance on any gauntlet stage vetoes the whole clear");
var mirrorRuns = new RunRecordStore(Path.Combine(directory, "gauntlet-guest"), world);
Check(mirrorRuns.Adopt(runReload.Snapshot()) && mirrorRuns.Data.Receipts.Count == 0 && mirrorRuns.Data.Pantheons["p1"].Clears == 1, "guest persists authoritative run stats without private receipts");
Check(!mirrorRuns.Adopt(runReload.Snapshot()), "duplicate run summary is idempotent");
var conflictRun = runReload.Snapshot(); conflictRun.Pantheons["p1"].BestTime = 1;
Throws(() => mirrorRuns.Adopt(conflictRun), "conflicting run statistics at the same revision are rejected");
var foreignRun = runReload.Snapshot(); foreignRun.World = Guid.NewGuid().ToString("N");
Throws(() => mirrorRuns.Adopt(foreignRun), "another world's gauntlet summary rejected");
Throws(() => new RunRecordStore(runsDir, "../other"), "gauntlet filename traversal rejected");
string runFile = Path.Combine(runsDir, world + ".runs.json");
File.WriteAllText(runFile, "broken");
var recoveredRun = new RunRecordStore(runsDir, world);
Check(recoveredRun.Data.Pantheons["p1"].Clears == 1, "corrupt gauntlet primary recovers committed backup");
File.WriteAllText(runFile + ".bak", "broken");
Throws(() => new RunRecordStore(runsDir, world), "invalid gauntlet file pair is not overwritten");
Check(File.Exists(file) && Path.GetFileName(runFile) != Path.GetFileName(file), "gauntlet progress uses a separate file from legacy boss records");
var effects = new EffectDecisionWindow();
const string diveOne = "Ptn Set 1/Pattern 1/clover_dancer_fast_charge";
const string diveTwo = "Ptn Set 2/Pattern 1/clover_dancer_fast_charge";
Check(!effects.Accept(diveOne, 1, 2, 1) && !effects.Accept(diveOne, 1, 0, 0), "guest and anonymous dancer hazard activations rejected");
Check(!effects.Accept(diveOne, 0, 1, 1), "zero sequence cannot trigger a dancer hazard");
Check(effects.Accept(diveOne, 3, 1, 1) && !effects.Accept(diveOne, 3, 1, 1), "duplicate hazard delivery cannot restart an attack animation");
Check(!effects.Accept(diveOne, 2, 1, 1), "late active packet cannot undo a newer dancer hazard deactivation");
Check(effects.Accept(diveTwo, 1, 1, 1), "independent pattern effects have independent replay fences");
Check(!effects.Accept("../Pattern/Effect", 10, 1, 1) && !effects.Accept("Set//Effect", 10, 1, 1)
    && !effects.Accept("Set/Pattern/Effect/Other", 10, 1, 1), "hazard paths cannot escape the fixed scene pool");
effects.Clear();
Check(effects.Accept(diveOne, 1, 1, 1), "new arena epoch resets the dancer hazard replay fence");
for (int i = 0; i < 255; i++) if (!effects.Accept("Set/Pattern/Effect" + i, 1, 1, 1)) throw new Exception("Effect capacity fixture failed");
Check(!effects.Accept("Set/Pattern/Overflow", 1, 1, 1) && effects.Accept(diveOne, 2, 1, 1), "effect replay memory is bounded without blocking existing effects");
for (int count = 1; count <= 3; count++)
{
    var runClock = new RunBattleClock();
    for (int stage = 0; stage < 3; stage++)
    {
        runClock.Tick(40 * count, false, true); // Loader reached Fight; no all-player go yet.
        runClock.Tick(0.5f, true, true); runClock.Tick(1, true, true);
        runClock.Tick(3 * count, true, false); // Won and waiting for slower peers.
        runClock.Tick(60, false, false); // Rest and next scene load.
    }
    Check(runClock.Seconds == 4.5f, $"{count}p gauntlet time excludes loading, rest and per-stage victory acknowledgement delays");
    Throws(() => runClock.Tick(float.NaN, true, true), $"{count}p invalid clock delta cannot corrupt best time");
    Check(runClock.Seconds == 4.5f, $"{count}p rejected clock update preserves accumulated battle time");
}
Check(BossCompatibility.HitRecovery("phantom") && BossCompatibility.HitRecovery("skull_tyrant")
    && BossCompatibility.HitRecovery("skull_tyrant_invasion"), "both Skull Tyrant variants use confirmed hit feedback recovery");
Check(!BossCompatibility.HitRecovery("moss_mother") && !BossCompatibility.HitRecovery(null), "unreported bosses keep the existing native hit feedback path");
ArenaPoseNode PoseNode(string path) => new() { Path = path, Position = new float[] { 0, 1, 2 }, Rotation = new float[] { 0, 0, 90 },
    Scale = new float[] { 1, 1, 1 }, Active = true, ColliderMask = 1, RendererMask = 1 };
ArenaPoseFrame PoseFrame(uint seq) => new() { Boss = "bell_eater", Scene = "Bellway_Centipede_Arena", Sequence = seq, Nodes = new[] {
    PoseNode("Coil Charge Ground/Coils/Giant Centipede Coil"), PoseNode("Coil Charge Roof/Coils/Giant Centipede Coil") } };
var poses = new ArenaPoseWindow();
Check(!poses.Accept(PoseFrame(1), "bell_eater", 2, 1), "guest cannot publish a host arena geometry frame");
Check(poses.Accept(PoseFrame(1), "bell_eater", 1, 1), "identically named roof and ground coils retain separate hierarchical identities");
Check(!poses.Accept(PoseFrame(1), "bell_eater", 1, 1), "duplicate geometry frame cannot reapply stale colliders");
Check(poses.Accept(PoseFrame(3), "bell_eater", 1, 1) && !poses.Accept(PoseFrame(2), "bell_eater", 1, 1), "out-of-order geometry packets cannot rewind the arena");
var malformedPose = PoseFrame(10); malformedPose.Nodes[1].Position[0] = float.NaN;
Check(!poses.Accept(malformedPose, "bell_eater", 1, 1) && poses.Accept(PoseFrame(4), "bell_eater", 1, 1), "invalid geometry is rejected atomically without consuming future sequence");
var duplicatePose = PoseFrame(10); duplicatePose.Nodes[1].Path = duplicatePose.Nodes[0].Path;
Check(!poses.Accept(duplicatePose, "bell_eater", 1, 1), "duplicate hierarchical nodes cannot overwrite one another within a frame");
var foreignScene = PoseFrame(10); foreignScene.Scene = "Weave_07";
Check(!poses.Accept(foreignScene, "bell_eater", 1, 1), "arena pose cannot affect the sanctum or another scene");
Check(!BossCompatibility.GeometryPath("bell_eater", "Coil Charge Roof/../Hero")
    && !BossCompatibility.GeometryPath("bell_eater", "Hero_Hornet")
    && !BossCompatibility.GeometryPath("nyleth", "Coil Charge Roof/Coils/Giant Centipede Coil"), "geometry paths cannot escape the supported boss subtree");
var maskPose = PoseFrame(10); maskPose.Nodes[0].ColliderMask = 256;
Check(!poses.Accept(maskPose, "bell_eater", 1, 1), "geometry component masks are bounded");
var spritePose = PoseFrame(10); spritePose.Nodes[0].Sprite = 1;
Check(!poses.Accept(spritePose, "bell_eater", 1, 1), "sprite frame cannot omit its scale and color metadata");
spritePose.Nodes[0].SpriteScale = new float[] { -1, 1, 1 }; spritePose.Nodes[0].Color = new float[] { 1, 1, 1, 1 };
Check(poses.Accept(spritePose, "bell_eater", 1, 1), "sprite frame and mirrored mesh scale travel with their collider pose");
var leftRightWall = new ArenaPoseFrame { Sequence = 1, Boss = "nyleth", Scene = "Shellwood_11b_Memory", Nodes = new[] {
    PoseNode("Wall Spike L/Damager"), PoseNode("Wall Spike R/Damager") } };
leftRightWall.Nodes[0].Active = true; leftRightWall.Nodes[1].Active = false;
poses.Clear();
Check(poses.Accept(leftRightWall, "nyleth", 1, 1), "Nyleth wall activation includes both sides in one authoritative frame");
leftRightWall.Sequence = 2; leftRightWall.Nodes[0].Active = false; leftRightWall.Nodes[1].Active = true;
Check(poses.Accept(leftRightWall, "nyleth", 1, 1), "Nyleth thorns can switch sides without a client-local target choice");
poses.Clear();
Check(poses.Accept(PoseFrame(1), "bell_eater", 1, 1), "new battle resets geometry epoch and sequence together");
var plasmaPose = new ArenaPoseFrame { Sequence = 1, Boss = "plasmalax", Scene = "Bay_Island_Basement_boss", Nodes = new[] {
    PoseNode("Blue Whale Boss"), PoseNode("Blue Whale Boss/Sorting Group"), PoseNode("Blue Whale Boss/Sorting Group/Head"),
    PoseNode("Blue Whale Boss/Body Collider"), PoseNode("Blue Whale Boss/Sorting Group/Head/Head Collider Idle/Head Hurt box") } };
poses.Clear();
Check(poses.Accept(plasmaPose, "plasmalax", 1, 1), "Plasmalax parent body, head local offset and native hurtbox share one atomic pose");
Check(BossCompatibility.Scene("plasmalax") == "Bay_Island_Basement_boss", "Plasmalax geometry resolves in its additive boss scene, not the host entry scene");
var plasmaBadScene = JsonConvert.DeserializeObject<ArenaPoseFrame>(JsonConvert.SerializeObject(plasmaPose))!;
plasmaBadScene.Sequence = 2; plasmaBadScene.Scene = "Bay_Island_Basement";
Check(!poses.Accept(plasmaBadScene, "plasmalax", 1, 1), "Plasmalax body pose cannot be applied to the additive host scene");
Check(!BossCompatibility.GeometryPath("plasmalax", "Blue Whale Boss/blue whale boss death effects/blue whale death pop")
    && !BossCompatibility.GeometryPath("plasmalax", "Blue Whale Boss/Sorting Group/shell _broken/Chunks/Chunk"), "ambiguous one-shot Plasmalax debris is excluded from the live rig");
Check(BossCompatibility.GeometryPath("plasmalax", "Blue Whale Boss/Body Collider/Body Damager")
    && BossCompatibility.GeometryPath("plasmalax", "Blue Whale Boss/Sorting Group/shell"), "Plasmalax body appearance and existing collision stay within their native hierarchy");
Check(!BossCompatibility.HitRecovery("plasmalax"), "Plasmalax geometry correction does not add body damage targets or override its head-only hit logic");
var packedRig = ArenaPoseCodec.Encode(plasmaPose);
var decodedRig = ArenaPoseCodec.Decode(packedRig);
poses.Clear();
Check(poses.Accept(decodedRig, "plasmalax", 1, 1) && decodedRig.Nodes[2].Path == plasmaPose.Nodes[2].Path,
    "compressed pose retains body/head hierarchy and collider metadata");
Throws(() => ArenaPoseCodec.Decode(Array.Empty<byte>()), "empty geometry payload rejected");
Throws(() => ArenaPoseCodec.Decode(new byte[ArenaPoseCodec.MaxPackedBytes + 1]), "oversized compressed payload rejected before allocation");
Throws(() => ArenaPoseCodec.Decode(new byte[] { 1, 2, 3, 4, 5 }), "malformed compressed geometry cannot be interpreted as a partial rig");
var bandwidthRig = PoseFrame(1);
bandwidthRig.Nodes = Enumerable.Range(0, 159).Select(i => PoseNode("BodyWall L/Segs/Body Seg (" + i + ")")).ToArray();
byte[] bandwidthPacked = ArenaPoseCodec.Encode(bandwidthRig);
Check(bandwidthPacked.Length < System.Text.Encoding.UTF8.GetByteCount(JsonConvert.SerializeObject(bandwidthRig)) / 2,
    "repeated arena geometry is compressed rather than flooding the movement channel with raw JSON");
Check(ArenaPoseCodec.Decode(bandwidthPacked).Nodes.Length == 159, "large rig compression preserves every collision node");
var hugeRig = PoseFrame(1); hugeRig.Nodes = Enumerable.Range(0, 2000).Select(i => PoseNode(new string('A', 300) + i)).ToArray();
Throws(() => ArenaPoseCodec.Encode(hugeRig), "expanded pose size bounded before transmission");
using (var oversizedPacked = new MemoryStream())
{
    using (var deflate = new System.IO.Compression.DeflateStream(oversizedPacked, System.IO.Compression.CompressionLevel.Fastest, true))
    {
        byte[] padding = new byte[ArenaPoseCodec.MaxDecodedBytes + 1];
        deflate.Write(padding, 0, padding.Length);
    }
    Throws(() => ArenaPoseCodec.Decode(oversizedPacked.ToArray()), "small compressed input cannot expand beyond the geometry budget");
}
Check(NativeBossFlow.DancerTerminal("cogwork_dancers", "End", 2, "Wait"), "dancer terminal proof accepts native special-death completion despite temporary 9999 HP");
Check(!NativeBossFlow.DancerTerminal("cogwork_dancers", "Death Pause", 1, "Wait")
    && !NativeBossFlow.DancerTerminal("cogwork_dancers", "End", 1, "Wait"), "one dancer and intermediate death animation cannot finish the fight");
Check(!NativeBossFlow.DancerTerminal("moss_mother", "End", 2, "Wait")
    && !NativeBossFlow.DancerTerminal("cogwork_dancers", "End", 2, "Pause"), "special-death proof requires the exact boss and native sequence endpoint");
foreach (int count in new[] { 1, 2, 3 })
{
    ulong[] players = Enumerable.Range(1, count).Select(i => (ulong)i).ToArray();
    var finish = new Challenge(players, count); string dancerEpoch = finish.Prepare();
    foreach (var p in players) finish.Ready(p, dancerEpoch);
    foreach (var p in players) finish.Loaded(p, dancerEpoch);
    Check(finish.Finish(dancerEpoch, NativeBossFlow.DancerTerminal("cogwork_dancers", "End", 2, "Wait")), $"{count}p verified native dancer ending releases return barrier");
    foreach (var p in players) finish.Returned(p, dancerEpoch);
    Check(finish.Phase == Phase.Lobby && !finish.Finish(dancerEpoch, true), $"{count}p dancer return finishes once and cannot replay victory");
}
Check(NativeBossFlow.TimedProjectileController("bell_eater", "Giant Centipede Head", "Control")
    && NativeBossFlow.TimedProjectileController("bell_eater", "Giant Centipede Butt", "Control"), "both Bell Eater endpoints keep timed projectile action updates");
Check(!NativeBossFlow.TimedProjectileController("bell_eater", "BodyWall L", "Control")
    && !NativeBossFlow.TimedProjectileController("bell_eater", "Giant Centipede Head", "Shift"), "geometry authority does not unfreeze unrelated wall movement");
Check(NativeBossFlow.DecisionActor("nyleth", "Flower Queen Boss")
    && !NativeBossFlow.DecisionActor("nyleth", "Giant Centipede Head"), "Nyleth atomic facing/angle decisions are restricted to its own actor");
var controlWindow = new DecisionWindow();
Check(controlWindow.Accept("Flower Queen Boss", 1, 1, 1)
    && !controlWindow.Accept("Flower Queen Boss", 1, 1, 1), "duplicate directional attack decision cannot spawn a second Nyleth volley");
Check(controlWindow.Accept("Giant Centipede Head", 1, 1, 1) && controlWindow.Accept("Giant Centipede Butt", 1, 1, 1), "head and tail spit states have separate sequence fences");
Check(!controlWindow.Accept("Flower Queen Boss", 2, 2, 1), "guest cannot publish authoritative spit direction");
Check(BossCompatibility.Scene("cogwork_dancers") == "Cog_Dancers_boss" && BossCompatibility.Container("cogwork_dancers") == "Dancer Control",
    "dancer telegraph resolves in the additive root rather than Boss Scene");
var telegraph = new ArenaPoseFrame { Boss = "cogwork_dancers", Scene = "Cog_Dancers_boss", Sequence = 1, Nodes = new[] { PoseNode("Join Ring"), PoseNode("Join Glow") } };
telegraph.Nodes[0].AnimatorHash = -123; telegraph.Nodes[0].AnimatorTime = 0.75f;
var telegraphWindow = new ArenaPoseWindow();
Check(telegraphWindow.Accept(ArenaPoseCodec.Decode(ArenaPoseCodec.Encode(telegraph)), "cogwork_dancers", 1, 1), "white-ring active state and animation phase survive one atomic compressed frame");
telegraph.Sequence = 2; telegraph.Nodes[0].AnimatorTime = float.NaN;
Check(!telegraphWindow.Accept(telegraph, "cogwork_dancers", 1, 1), "invalid telegraph animation clock cannot partially toggle the ring");
Check(NativeBossFlow.InitializingGurr("Init") && NativeBossFlow.InitializingGurr("Pos 1")
    && !NativeBossFlow.InitializingGurr("Hiding") && !NativeBossFlow.InitializingGurr("Charge"), "Gurr loading holds combat until native hiding initialization, not throughout the fight");
Check(BossCompatibility.Scene("tormented_trobbio") == "Library_13"
    && BossCompatibility.Container("tormented_trobbio") == "Grand Stage Scene/Boss Scene TormentedTrobbio", "Tormented Trobbio resolves its own gates rather than the unused first fight gates");
var gates = new ArenaPoseFrame { Boss = "tormented_trobbio", Scene = "Library_13", Sequence = 1,
    Nodes = new[] { PoseNode("Gates"), PoseNode("Gates/Battle Gate"), PoseNode("Gates/Battle Gate (1)") } };
gates.Nodes[1].ColliderMask = gates.Nodes[2].ColliderMask = 1;
var gatesWindow = new ArenaPoseWindow();
Check(gatesWindow.Accept(ArenaPoseCodec.Decode(ArenaPoseCodec.Encode(gates)), "tormented_trobbio", 1, 1), "both theater gate collision and presentation states survive one host frame");
gates.Sequence = 2; gates.Nodes[1].Path = "Tormented Trobbio";
Check(!gatesWindow.Accept(gates, "tormented_trobbio", 1, 1), "theater gate message cannot mutate boss health or unrelated scene geometry");
var charge = new ArenaPoseFrame { Boss = "pinstress", Scene = "Peak_07", Sequence = 1, Nodes = new[] { PoseNode("Charge Effect") } };
charge.Nodes[0].EffectState = "Charge";
var chargeWindow = new ArenaPoseWindow();
Check(chargeWindow.Accept(ArenaPoseCodec.Decode(ArenaPoseCodec.Encode(charge)), "pinstress", 1, 1), "Pinstress charging phase travels with the visible effect, not a guest timer");
charge.Sequence = 2; charge.Nodes[0].EffectState = "Charged";
Check(chargeWindow.Accept(charge, "pinstress", 1, 1) && !chargeWindow.Accept(charge, "pinstress", 1, 1), "charge-complete effect is host sequenced and duplicate frames cannot restart it");
charge.Sequence = 3; charge.Nodes[0].EffectState = "Set Defeated";
Check(!chargeWindow.Accept(charge, "pinstress", 1, 1), "a visual effect state cannot execute Pinstress defeat actions");
Check(new DecisionWindow().Accept("Pinstress Boss", 1, 1, 1) && !NativeBossFlow.DecisionActor("nyleth", "Pinstress Boss"), "Pinstress atomic attack decisions stay scoped to its own boss");
var visible = new DecisionWindow();
Check(visible.Accept("Dancer B", 2, 1, 1) && !visible.Accept("Dancer B", 1, 1, 1)
    && !visible.Accept("Dancer B", 3, 2, 1), "ghost visibility rejects late and guest-authored presentation changes");
Check(!EffigyFlow.Terminal("Flare Up", 0, true, 308, 0, 30)
    && !EffigyFlow.Terminal("Final Wait", 0, true, 308, 0, 30), "all four broken arms and an exposed core are only the first phase, not victory");
Check(!EffigyFlow.Terminal("Final Hit", 4, false, 0, 0, 30)
    && !EffigyFlow.Terminal("Final Hit", 0, true, 1, 29, 30), "effigy ending requires real core defeat, not a forced state or partial damage");
Check(EffigyFlow.Terminal("Final Hit", 0, true, 0, 10, 30)
    && EffigyFlow.Terminal("Award", 0, true, 50, 45, 45), "native core HP and scaled native hit-cap endings both count as terminal");
Check(!EffigyFlow.DamageTarget("summon") && !EffigyFlow.DamageTarget("wobble")
    && EffigyFlow.DamageTarget("core"), "one contact cannot be forwarded twice through summon and core responders");
var effigyWindow = new EffigyHitWindow();
Check(effigyWindow.Accept("arm-bl", 1, 2, new ulong[] { 1, 2, 3 }, 16, 0, 1)
    && !effigyWindow.Accept("core", 1, 2, new ulong[] { 1, 2, 3 }, 16, 0, 1), "replayed effigy hit cannot be reused against a different limb");
Check(!effigyWindow.Accept("core", 2, 9, new ulong[] { 1, 2, 3 }, 16, 0, 1)
    && !effigyWindow.Accept("core", 2, 2, new ulong[] { 1, 2, 3 }, 16, float.NaN, 1), "nonparticipant or nonfinite effigy damage is rejected");
Check(effigyWindow.Accept("core", 2, 2, new ulong[] { 1, 2, 3 }, 16, 0, 1), "invalid effigy message does not consume a later valid hit sequence");
effigyWindow.Clear();
Check(effigyWindow.Accept("core", 1, 2, new ulong[] { 1, 2 }, 16, 0, 1), "new effigy attempt resets the local hit window");
foreach (int count in new[] { 1, 2, 3 })
{
    ulong[] players = Enumerable.Range(1, count).Select(i => (ulong)i).ToArray();
    var effigyRun = new RunBarrier(Guid.NewGuid().ToString("N"), players, 2);
    string effigyStage = Guid.NewGuid().ToString("N");
    Check(effigyRun.StartStage(0, effigyStage) && !effigyRun.SealStage(), $"{count}p effigy cannot advance a door run just by loading or exposing the core");
    float scale = new PartyHealth().Scale(count);
    Check(PartyHealth.ScaledHp(123, scale) == new[] { 123, 185, 246 }[count - 1]
        && PartyHealth.ScaledHp(30, scale) == new[] { 30, 45, 60 }[count - 1],
        $"{count}p effigy limb HP and alternate hit-count cap both follow party scale");
    foreach (ulong player in players.Take(count - 1)) effigyRun.Won(player, effigyStage, true, false);
    Check(!effigyRun.SealStage(), $"{count}p effigy waits for every participant's authoritative win receipt");
    effigyRun.Won(players.Last(), effigyStage, true, false);
    Check(effigyRun.SealStage() && effigyRun.Completed == 1 && !effigyRun.SealStage(), $"{count}p true effigy terminal advances exactly one door stage");
    Check(effigyRun.StartStage(1, Guid.NewGuid().ToString("N")), $"{count}p next door boss can begin after effigy");
}
Check(BossCompatibility.Scene("clover_dancers") == "Clover_10"
    && BossCompatibility.Container("clover_dancers") == "Boss Scene/Dancer Control", "Clover white ring resolves under its own nested master, not the Cogwork additive scene");
var cloverRing = new ArenaPoseFrame { Boss = "clover_dancers", Scene = "Clover_10", Sequence = 1,
    Nodes = new[] { PoseNode("Join Ring"), PoseNode("Join Glow") } };
cloverRing.Nodes[0].AnimatorHash = 91; cloverRing.Nodes[0].AnimatorTime = 0.4f;
Check(new ArenaPoseWindow().Accept(ArenaPoseCodec.Decode(ArenaPoseCodec.Encode(cloverRing)), "clover_dancers", 1, 1), "Clover white-circle activation and progress round-trip together");
var laceRoot = new ArenaPoseFrame { Boss = "lace_2", Scene = "Song_Tower_01", Sequence = 1, Nodes = new[] { PoseNode("Lace Boss2 New") } };
laceRoot.Nodes[0].Position = new float[] { 40, 100, 0 }; laceRoot.Nodes[0].Sprite = 9;
laceRoot.Nodes[0].SpriteScale = new float[] { 1, 1, 1 }; laceRoot.Nodes[0].Color = new float[] { 1, 1, 1, 1 };
Check(new ArenaPoseWindow().Accept(ArenaPoseCodec.Decode(ArenaPoseCodec.Encode(laceRoot)), "lace_2", 1, 1), "tower Lace root refight pose, drawing frame and collider are one authoritative snapshot");
Check(!BossCompatibility.GeometryPath("lace_2", "Lace Boss2 New/Cross Slash/Hornet"), "Lace pose cannot accidentally take over a cinematic hero or all attack children");
Check(new DecisionWindow().Accept("Lace Boss2 New", 1, 1, 1)
    && NativeBossFlow.TimedProjectileController("lace_2", "Lace Boss2 New", "Control"), "Lace native attack updates continue while initial pose/state authority is enforced");
var presence = new PlayerPresenceWindow(); string ptoken = Guid.NewGuid().ToString("N"), ptoken2 = Guid.NewGuid().ToString("N");
Check(presence.Accept(2, ptoken, ptoken, 5, "Weave_07"), "own session presence can repair a missed lobby scene notification");
Check(!presence.Accept(2, ptoken, ptoken, 4, "Abyss_Cocoon"), "late prior presence cannot hide a returned teammate again");
Check(presence.Accept(2, ptoken, ptoken, 6, "Abyss_Cocoon"), "new scene heartbeat follows the actual player's newest scene");
Check(!presence.Accept(2, ptoken, ptoken2, 7, "Weave_07"), "old process presence cannot change a rejoined player's knockdown or visibility");
Check(presence.Accept(2, ptoken2, ptoken2, 1, "Weave_07"), "fresh matching session permits its own sequence restart");
Check(!presence.Accept(2, ptoken2, ptoken2, 2, "../other") && !presence.Accept(2, ptoken2, ptoken2, 2, ""), "invalid presence scene does not consume a valid sequence");
Check(presence.Accept(2, ptoken2, ptoken2, 2, "Cradle_03"), "valid presence survives rejected malformed predecessor");
var motherFrame = new MotherFrameWindow();
Check(motherFrame.Accept("Silk Boss::Attack Control", 1, 1, 1), "Mother attack controller accepts its real root key, not the unrelated three-part dive-pool schema");
Check(motherFrame.Accept("Rubble Fields/Rubble Field L::FSM", 2, 1, 1)
    && motherFrame.Accept("Rubble Fields/Rubble Field R::FSM", 1, 1, 1), "left/right rubble decisions maintain independent receive windows");
Check(!motherFrame.Accept("Rubble Fields/Rubble Field L::FSM", 2, 1, 1)
    && !motherFrame.Accept("Rubble Fields/Rubble Field L::FSM", 3, 2, 1), "duplicate/guest rubble decisions cannot restart an extra field");
Check(!motherFrame.Accept("Silk Boss::Unrelated Control", 5, 1, 1)
    && !motherFrame.Accept("Other Boss::Attack Control", 5, 1, 1), "Mother scene protocol is limited to its registered attack/hazard machines");
Check(motherFrame.Accept("Strand Patterns/Pattern 1/Silk Boss WebStrand (10)::Control", 1, 1, 1), "web strand identity is explicit even when siblings share a prefab name");
string catcherPath = "Strand Patterns/Pattern 1/Silk Boss WebStrand/web_strand_single/hair/hero_catcher";
var catches = new MotherCatchWindow(); ulong[] catchPlayers = { 1, 2, 3 };
Check(!catches.Begin(2, 1, catchPlayers, catcherPath, false, true, 0, 1, 0), "inactive visible-history strand cannot grab a participant");
Check(!catches.Begin(2, 1, catchPlayers, catcherPath, true, true, 2, 1, 0), "contact claim must lie on the real host strand collider");
Check(!catches.Begin(2, 1, catchPlayers, catcherPath, true, false, 0, 1, 0), "a down/spectating player cannot begin a new Mother grab");
Check(catches.Begin(2, 1, catchPlayers, catcherPath, true, true, 0, 1, 0) && catches.Victim == 2, "a local owner's validated strand contact selects that participant");
Check(!catches.Begin(1, 1, catchPlayers, catcherPath, true, true, 0, 1, 0) && catches.Victim == 2, "one strand grab cannot simultaneously lock the host or another observer");
catches.End();
Check(!catches.Begin(2, 1, catchPlayers, catcherPath, true, true, 0, 1, 0), "replaying a released contact cannot grab the same player twice");
Check(!catches.Begin(9, 2, catchPlayers, catcherPath, true, true, 0, 1, 0)
    && !catches.Begin(2, 2, catchPlayers, catcherPath, true, true, float.NaN, 1, 0), "unknown/nonfinite grab claims are rejected");
Check(catches.Begin(2, 2, catchPlayers, catcherPath, true, true, 0, 1, 0), "later real contact remains available after malformed packets");
catches.Clear();
Check(catches.Begin(3, 1, catchPlayers, catcherPath, true, true, 0, 1, 0), "new attempt clears old victim and contact sequences");
Check(MotherAuthority.Cinematic("Catch") && MotherAuthority.Cinematic("Uncatch Hornet?")
    && !MotherAuthority.Cinematic("Idle"), "victim-only actions include abort cleanup as well as grab damage");
var motherRig = new ArenaPoseFrame { Boss = "grand_mother_silk", Scene = "Cradle_03", Sequence = 1,
    Nodes = new[] { PoseNode("Strand Patterns"), PoseNode(catcherPath), PoseNode("Rubble Fields/Rubble Field L/Field Damager") } };
Check(new ArenaPoseWindow().Accept(ArenaPoseCodec.Decode(ArenaPoseCodec.Encode(motherRig)), "grand_mother_silk", 1, 1), "strand visible geometry and its actual catch collider share a validated frame with selected rubble hazards");
Check(!BossCompatibility.GeometryPath("grand_mother_silk", "Silk Boss/Hand L"), "Mother hazard replication leaves unrelated boss/hand rig under native control");
var sceneWindow = new NativeSceneWindow();
Check(sceneWindow.Accept("bell_eater", "Centipede Control::Control", 1, 1, 1), "Bell master is a registered authority, not a geometry controller frozen through its intro");
Check(!sceneWindow.Accept("bell_eater", "Centipede Control::Control", 1, 1, 1)
    && !sceneWindow.Accept("bell_eater", "Centipede Control::Control", 2, 2, 1), "duplicate and guest master transitions cannot replay a roar");
Check(!sceneWindow.Accept("bell_eater", "Centipede Control::Control", 0, 1, 1)
    && !sceneWindow.Accept("bell_eater", "Other Scene::Control", 2, 1, 1), "zero sequence and unregistered scene FSM are rejected");
Check(sceneWindow.Accept("great_conchflies", "Driller B::Control", 1, 1, 1)
    && sceneWindow.Accept("great_conchflies", "Driller A::Control", 1, 1, 1), "both conch actors have independent state/decision streams");
Check(sceneWindow.Accept("great_conchflies", "::Boss AI", 1, 1, 1)
    && sceneWindow.Accept("great_conchflies", "Driller A::Death Checker", 1, 1, 1), "shared conch master AI and native death checks are explicitly registered");
Check(!sceneWindow.Accept("great_conchflies", "Driller Solo::Control", 1, 1, 1), "normal-world solo conch encounter cannot be commandeered");
sceneWindow.Clear();
Check(sceneWindow.Accept("bell_eater", "Centipede Control::Control", 1, 1, 1), "new attempt resets only its own master receive history");
Check(!NativeSceneFlow.BellKillHit("Can Die", "Alive"), "Bell final-phase eligibility is not a kill receipt");
Check(NativeSceneFlow.BellKillHit("Death Hit V2", "Can Die") && NativeSceneFlow.BellKillHit("Alive", "Dying"), "Bell lethal hit is recognized on either endpoint");
Check(!NativeSceneFlow.BellTerminal("P1", true), "stale endpoint death state alone cannot win a new Bell phase");
Check(!NativeSceneFlow.BellTerminal("Wait For Both Left", true), "Bell is not won while its head or butt is still finishing an attack");
Check(!NativeSceneFlow.BellTerminal("Death Pause", false), "Bell end marker also requires an actual native lethal-hit sequence");
Check(NativeSceneFlow.BellTerminal("Death Pause", true), "Bell's real special-death event completes without Needolin/story interaction");
Check(!NativeSceneFlow.ConchTerminal("Battle Start", true, -100, -100), "conch HP depletion without final native KILL HIT cannot clear a stage");
Check(!NativeSceneFlow.ConchTerminal("Kill Final Driller", false, 0, 0), "missing conch partner is never treated as a dead partner");
Check(!NativeSceneFlow.ConchTerminal("Kill Final Driller", true, -100, 101), "remaining shared conch HP blocks premature victory");
Check(NativeSceneFlow.ConchTerminal("Kill Final Driller", true, -900, 900), "conch native sum-of-partner-HP rule permits its actual special death despite a positive partner sentinel");
Check(NativeSceneFlow.ConchTerminal("Kill Final Driller", true, 100, -101), "conch shared HP completion is symmetric between drillers");
Check(NativeSceneFlow.ConchTerminal("Kill Final Driller", true, -1, 1)
    && !NativeSceneFlow.ConchTerminal("Kill Final Driller", true, 0, 1), "actual one-HP forwarding proxy follows the native combined-HP boundary");
Check(!NativeSceneFlow.ConchTerminal("Kill Final Driller", true, int.MaxValue, int.MaxValue), "overflowing malformed positive shared HP cannot wrap into a victory");
Check(NativeSceneFlow.Terminal("bell_eater", "Death Pause") && !NativeSceneFlow.Terminal("bell_eater", "Wait For Both Left")
    && !NativeSceneFlow.Terminal("bell_eater", "Can Die"), "Bell victory boundary follows the end state registered by Godhome 0.28.4");
Check(NativeSceneFlow.Fenced("bell_eater", "Wait For Both Left") && NativeSceneFlow.Fenced("bell_eater", "Death Pause")
    && !NativeSceneFlow.Fenced("bell_eater", "Can Die"), "a client never replays Bell's lethal or terminal states from host frames");
Check(NativeSceneFlow.Fenced("great_conchflies", "Kill Final Driller") && !NativeSceneFlow.Fenced("great_conchflies", "Wait For Both Left"),
    "Bell-only fencing does not leak into the conch controller");
Check(NativeBossFlow.ExtractionKill("plasmified_zango", "Blue Assistant", "Control", "Extract Kill"), "fourth extraction is a real kill despite positive HP");
Check(!NativeBossFlow.ExtractionKill("plasmified_zango", "Blue Assistant", "Control", "Extract")
    && !NativeBossFlow.ExtractionKill("plasmified_zango", "Blue Assistant", "Dialogue", "Extract Kill")
    && !NativeBossFlow.ExtractionKill("moss_mother", "Blue Assistant", "Control", "Extract Kill"), "earlier extractions and other actors are not a kill");
Check(NativeSceneFlow.Terminal("great_conchflies", "Kill Final Driller")
    && !NativeSceneFlow.Terminal("great_conchflies", "Battle Start"), "conch first-entry and final-death boundaries cannot be confused");
Check(BossCompatibility.GeometryPath("grand_mother_silk", "Silk Boss")
    && BossCompatibility.RootPose("grand_mother_silk", "Silk Boss"), "Mother root includes pose and sprite frame so a visible renderer cannot retain a transparent/away frame");
Check(!BossCompatibility.GeometryPath("grand_mother_silk", "Silk Boss/Hand L")
    && !BossCompatibility.RootPose("grand_mother_silk", "Rubble Fields"), "Mother body pose repair cannot take ownership of hand geometry");
Check(PartyHealth.FromRoomBonus(1, 15) == 1 && PartyHealth.FromRoomBonus(2, 15) == 16
    && PartyHealth.FromRoomBonus(3, 15) == 31, "test bonus +1500 percent is read as a room setting, never hardcoded as the actual two-player multiplier");
Check(PartyHealth.FromRoomBonus(2, 0) == 1 && PartyHealth.FromRoomBonus(3, 0) == 1, "zero room bonus disables extra boss HP for all supported party sizes");
Check(PartyHealth.FromRoomBonus(2, 0.25f) == 1.25f && PartyHealth.FromRoomBonus(3, 0.75f) == 2.5f,
    "arbitrary host-selected room values retain their native per-extra-player semantics");
Check(PartyHealth.FromRoomBonus(3, 20) == 41 && PartyHealth.ValidScale(41), "full F1 slider range supports three players without silently capping the room choice");
Check(PartyHealth.ScaledHp(600, PartyHealth.FromRoomBonus(2, 15)) == 9600, "real HP is multiplied once from the host's room snapshot");
Throws(() => PartyHealth.FromRoomBonus(2, float.NaN), "NaN room bonus cannot enter a prepare packet");
Throws(() => PartyHealth.FromRoomBonus(2, float.PositiveInfinity), "infinite room bonus rejected");
Throws(() => PartyHealth.FromRoomBonus(2, -0.25f), "negative room bonus rejected");
Throws(() => PartyHealth.FromRoomBonus(2, 20.25f), "out-of-range room bonus rejected rather than silently replaced");
Throws(() => PartyHealth.FromRoomBonus(PartyHealth.MaxPlayers + 1, 1), "four-player room count remains outside this adapter's supported roster");
foreach (string bodyMachine in new[] { "Control", "Attack Control", "Stun Control", "Phase Control" })
    Check(new MotherFrameWindow().Accept("Silk Boss::" + bodyMachine, 1, 1, 1), "Mother body authority includes " + bodyMachine);
Check(!MotherAuthority.Machine("Silk Boss/Hand L", "Control"), "body FSM expansion does not claim unrelated hand controllers");
Check(NativeBossFlow.TimedProjectileController("grand_mother_silk", "Silk Boss", "Control"), "Mother native continuous movement actions can tick while root pose and state entry follow the host");
foreach (float phaseScale in new[] { 1f, 1.25f, 1.5f, 2f, 16f, 31f, 41f })
{
    int maximum = PartyHealth.ScaledHp(900, phaseScale);
    int p2 = PhaseHealth.Threshold(675, phaseScale), p3 = PhaseHealth.Threshold(270, phaseScale);
    Check(Math.Abs((maximum - p2) / (double)maximum - 0.25) <= 1d / maximum
        && Math.Abs((p2 - p3) / (double)maximum - 0.45) <= 1d / maximum
        && Math.Abs(p3 / (double)maximum - 0.30) <= 1d / maximum,
        "Last Judge phase HP budgets retain baseline 25/45/30 proportions at factor " + phaseScale);
    Check(PhaseHealth.ReadBase(maximum, phaseScale) == 900 && PhaseHealth.ReadBase(p2, phaseScale) == 675,
        "HP-derived FSM variables remain in native base units at factor " + phaseScale);
    Check(PartyHealth.ScaledHp(100, phaseScale) + PhaseHealth.Delta(192, phaseScale)
        == PartyHealth.ScaledHp(292, phaseScale), "reset-and-refill phases receive the same selected multiplier at factor " + phaseScale);
    Check(PhaseHealth.Delta(-20, phaseScale) == -PhaseHealth.Delta(20, phaseScale),
        "scripted HP subtraction and negative healing are symmetric at factor " + phaseScale);
}
Check(PhaseHealth.Threshold(0, 16) == 0 && PhaseHealth.Threshold(-1, 16) == -1
    && PhaseHealth.ReadBase(0, 16) == 0 && PhaseHealth.ReadBase(-1, 16) == -1, "death conditions keep zero/negative sentinels instead of becoming positive phase HP");
Check(PhaseHealth.ReadBase(1, 41) == 1, "a living one-HP remainder is never rounded into a false death");
Check(PhaseHealth.Delta(int.MinValue, 41) == -PartyHealth.MaxHp, "signed phase deltas cap safely without abs(int.MinValue) overflow");
Check(PhaseHealth.Threshold(675, 16) == 10800 && PhaseHealth.Threshold(270, 16) == 4320
    && PhaseHealth.Delta(192, 16) == 3072, "the former thick-first/thin-later regression has scaled 75/30 percent boundaries and later refill HP");
Throws(() => PhaseHealth.ReadBase(100, float.NaN), "nonfinite phase read scale rejected");
Throws(() => PhaseHealth.Delta(100, 0), "invalid phase write scale rejected");
Check(!CocoonRules.Visible(false, false, true), "standing teammate cannot retain a hit-enabled cocoon after lobby return");
Check(CocoonRules.Visible(true, false, true), "actual same-scene knockdown retains its normal revivable cocoon");
Check(!CocoonRules.Visible(true, true, true), "exhausted observer cannot leave a visible silk-farming cocoon");
Check(!CocoonRules.Visible(true, false, false), "different-scene cocoon cannot remain hittable in the lobby");
Check(CocoonRules.CanChat(true, true, true, true, false, false), "cocoon chat does not require movement or an available revive");
Check(!CocoonRules.CanChat(false, true, true, true, false, false), "standing player retains original native chat eligibility");
Check(!CocoonRules.CanChat(true, false, true, true, false, false), "disabled native chat is not force enabled");
Check(!CocoonRules.CanChat(true, true, false, true, false, false), "down chat requires an actual multiplayer room");
Check(!CocoonRules.CanChat(true, true, true, false, false, false), "paused or nonplaying scenes do not acquire the cocoon chat input override");
Check(!CocoonRules.CanChat(true, true, true, true, true, false), "scene transition keeps loader input ownership");
Check(!CocoonRules.CanChat(true, true, true, true, false, true), "Esc or room settings menu does not also open cocoon chat");
var warpWindow = new WarpMotionWindow();
Check(warpWindow.Accept(1, 0, 1, 1, out bool warpSnap) && warpSnap, "first Lost Lace pose snaps instead of crossing from a spawn placeholder");
Check(warpWindow.Accept(2, 0, 1, 1, out warpSnap) && !warpSnap, "ordinary Lost Lace movement retains interpolation within an epoch");
Check(warpWindow.Accept(4, 1, 1, 1, out warpSnap) && warpSnap, "warp epoch snaps even when the earlier immediate boundary packet was lost");
Check(!warpWindow.Accept(3, 0, 1, 1, out warpSnap), "delayed pre-warp position cannot rewind a completed teleport");
Check(!warpWindow.Accept(4, 1, 1, 1, out warpSnap), "duplicate reliable warp does not replay after its newer snapshot");
Check(!warpWindow.Accept(5, 0, 1, 1, out warpSnap), "higher position sequence cannot regress the authoritative warp epoch");
Check(warpWindow.Accept(5, 1, 1, 1, out warpSnap) && !warpSnap, "rejected old-epoch packet does not consume valid movement");
Check(!warpWindow.Accept(6, 2, 2, 1, out warpSnap) && !warpWindow.Accept(6, 2, 0, 1, out warpSnap), "guest/zero identity cannot author a teleport");
Check(warpWindow.Accept(6, 2, 1, 1, out warpSnap) && warpSnap, "second teleport starts a new discontinuity without disabling normal damage");
warpWindow.Clear();
Check(warpWindow.Accept(1, 0, 1, 1, out warpSnap) && warpSnap, "new fight resets only its position history");
foreach (string state in new[] { "Counter TeleIn", "Emerge Type", "Dive Out G", "Dive Out A", "CS Slam", "Set Roar Pos", "Stomp Antic" })
    Check(LostLaceMotion.WarpAction(state), "native Lost Lace discontinuity is registered: " + state);
foreach (string state in new[] { "Charge", "Charge Recover", "Idle", "RapidSlashAir Antic", "Dive Out A 2" })
    Check(!LostLaceMotion.WarpAction(state), "ordinary attack/movement does not create a fake teleport epoch: " + state);
foreach (int count in new[] { 4, 8, 16, 32, 64, 200 })
{
    var group = Enumerable.Range(1, count).Select(n => (ulong)n).ToArray();
    Check(PartyHealth.ValidRoster(group, 1), count + "p roster follows native room capacity");
    var battle = new Challenge(group, count); var id = battle.Prepare();
    foreach (var player in group) battle.Ready(player, id);
    Check(battle.Phase == Phase.Loading, count + "p readiness includes every participant");
    foreach (var player in group) battle.Loaded(player, id);
    Check(battle.Phase == Phase.Fighting && battle.Finish(id, true), count + "p load barrier and win work");
    foreach (var player in group) battle.Returned(player, id);
    Check(battle.Phase == Phase.Lobby, count + "p return barrier completes");
    var run = new RunBarrier(Guid.NewGuid().ToString("N"), group, 1);
    var stage = Guid.NewGuid().ToString("N"); run.StartStage(0, stage);
    foreach (var player in group) run.Won(player, stage, false, false);
    Check(run.SealStage(), count + "p gauntlet waits for and accepts all receipts");
    float hpScale = PartyHealth.FromRoomBonus(count, 20);
    Check(hpScale == 1 + (count - 1) * 20 && PartyHealth.ValidScale(hpScale)
        && PhaseHealth.Threshold(675, hpScale) == PartyHealth.ScaledHp(900, hpScale) * 0.75f,
        count + "p maximum room bonus retains proportional phase HP");
    var recordDir = Path.Combine(Path.GetTempPath(), "LoomCoop-expanded-roster-" + Guid.NewGuid().ToString("N"));
    string groupWorld = Guid.NewGuid().ToString("N"), attemptId = Guid.NewGuid().ToString("N");
    var groupStore = new WorldRecordStore(recordDir, groupWorld);
    Check(groupStore.Begin(attemptId, "moss", 0, group, false) && groupStore.Clear(attemptId, 10, false)
        && new WorldRecordStore(recordDir, groupWorld).Data.Receipts[attemptId].Players.Length == count,
        count + "p clear record persists with full roster");
}
var dropReady = new Challenge(new ulong[] { 1, 2, 3 }, 3); string dropReadyId = dropReady.Prepare();
dropReady.Ready(1, dropReadyId); dropReady.Ready(2, dropReadyId);
Check(dropReady.Missing.SequenceEqual(new ulong[] { 3 }), "ready barrier names the player it is waiting for");
Check(!dropReady.Drop(new ulong[] { 99 }) && dropReady.Members.Length == 3, "dropping a stranger does not change the quorum");
Check(dropReady.Drop(new ulong[] { 3 }) && dropReady.Phase == Phase.Loading, "dropping the last unready player completes the ready barrier once");
Check(!dropReady.Ready(3, dropReadyId) && !dropReady.Loaded(3, dropReadyId), "dropped player cannot acknowledge the stage they left");
Check(!dropReady.Loaded(1, dropReadyId) && dropReady.Missing.SequenceEqual(new ulong[] { 2 }), "remaining players still have to load");
Check(dropReady.Loaded(2, dropReadyId) && dropReady.Phase == Phase.Fighting, "remaining party starts the fight");
Check(!dropReady.Drop(new ulong[] { 2 }) && dropReady.Phase == Phase.Fighting && dropReady.Missing.Length == 0, "losing a player mid-fight keeps the fight running");
Check(dropReady.Finish(dropReadyId, true) && dropReady.Returned(1, dropReadyId), "return barrier waits only for who is left");
var dropLoad = new Challenge(new ulong[] { 1, 2, 3 }, 3); string dropLoadId = dropLoad.Prepare();
foreach (ulong player in new ulong[] { 1, 2, 3 }) dropLoad.Ready(player, dropLoadId);
dropLoad.Loaded(1, dropLoadId);
Check(!dropLoad.Drop(new ulong[] { 3 }) && dropLoad.Phase == Phase.Loading, "load barrier keeps waiting for the other remaining player");
Check(dropLoad.Drop(new ulong[] { 2 }) && dropLoad.Phase == Phase.Fighting, "load barrier opens when only loaded players remain");
Throws(() => dropLoad.Drop(new ulong[] { 1 }), "last participant cannot be dropped");

var dropRun = new RunBarrier(Guid.NewGuid().ToString("N"), new ulong[] { 1, 2, 3 }, 3);
string dropStage = Guid.NewGuid().ToString("N"); dropRun.StartStage(0, dropStage);
dropRun.Won(1, dropStage, false, false); dropRun.Won(2, dropStage, false, false);
Check(!dropRun.AllWon && dropRun.MissingWon.SequenceEqual(new ulong[] { 3 }), "stage names the missing victory receipt");
Check(!dropRun.Readmit(99) && !dropRun.Readmit(3), "no one joins or is counted twice while a stage is open");
dropRun.Drop(new ulong[] { 3 });
Check(dropRun.AllWon && dropRun.Damaged, "departure completes the stage but an unknown receipt forfeits the no-hit claim");
Check(!dropRun.Readmit(3), "a player who left cannot return before the stage is committed");
Check(dropRun.SealStage() && !dropRun.Readmit(99) && dropRun.Readmit(3) && !dropRun.Readmit(3), "only an original participant returns, once, between stages");
dropRun.RestReady(1); dropRun.RestReady(2);
Check(!dropRun.AllRestReady, "a returned player counts toward the next quorum again");
dropRun.Drop(new ulong[] { 3 });
Check(dropRun.AllRestReady, "leaving the rest stop does not block the players who are ready");
string cleanStage = Guid.NewGuid().ToString("N"); var cleanRun = new RunBarrier(Guid.NewGuid().ToString("N"), new ulong[] { 1, 2 }, 2);
cleanRun.StartStage(0, cleanStage); cleanRun.Won(1, cleanStage, false, false); cleanRun.Won(2, cleanStage, false, false); cleanRun.Drop(new ulong[] { 2 });
Check(cleanRun.AllWon && !cleanRun.Damaged, "leaving after an undamaged receipt keeps the no-hit claim");
Throws(() => cleanRun.Drop(new ulong[] { 1 }), "a run keeps at least one participant");
cleanRun.SealStage(); cleanRun.Cancel();
Check(!cleanRun.Readmit(2), "cancelled run cannot readmit anyone");

ulong[] fullParty = { 1, 2, 3 }, stillHere = { 1, 2 }; var rejoinFailures = new Dictionary<ulong, int>();
Check(RunRejoin.Returning(fullParty, stillHere, rejoinFailures, 1, false, _ => true).SequenceEqual(new ulong[] { 3 }), "returned player enters the next fight stage");
Check(RunRejoin.Returning(fullParty, stillHere, rejoinFailures, 1, true, _ => true).Length == 0, "rest rooms wait for the next fight before readmitting");
Check(RunRejoin.Returning(fullParty, stillHere, rejoinFailures, 1, false, _ => false).Length == 0, "a player still loading or on another version is not pulled in");
Check(RunRejoin.Returning(fullParty, fullParty, rejoinFailures, 1, false, _ => true).Length == 0, "a complete party has nobody to readmit");
rejoinFailures[3] = RunRejoin.MaxFailures;
Check(RunRejoin.Returning(fullParty, stillHere, rejoinFailures, 1, false, _ => true).Length == 0 && RunRejoin.Waiting(fullParty, stillHere, rejoinFailures).Length == 0,
    "repeated failed loads stop delaying the rest of the party");
Check(RunRejoin.ValidStage(fullParty, fullParty, Array.Empty<ulong>(), 1, 0, false) && !RunRejoin.ValidStage(fullParty, stillHere, Array.Empty<ulong>(), 1, 0, false),
    "first stage requires the complete party");
Check(RunRejoin.ValidStage(fullParty, stillHere, Array.Empty<ulong>(), 1, 1, false) && RunRejoin.ValidStage(fullParty, fullParty, new ulong[] { 3 }, 1, 1, false),
    "later stages accept a reduced party and its returning members");
Check(!RunRejoin.ValidStage(stillHere, fullParty, Array.Empty<ulong>(), 1, 1, false), "a stranger cannot appear in a running gauntlet");
Check(!RunRejoin.ValidStage(fullParty, stillHere, new ulong[] { 3 }, 1, 1, false) && !RunRejoin.ValidStage(fullParty, fullParty, new ulong[] { 1 }, 1, 1, false)
    && !RunRejoin.ValidStage(fullParty, fullParty, new ulong[] { 3 }, 1, 2, true), "malformed readmission lists are rejected");
Check(RunRejoin.CanContinue(Phase.Fighting, false, 0) && RunRejoin.CanContinue(Phase.Rest, true, 2) && RunRejoin.CanContinue(Phase.Loading, true, 1),
    "a fight in progress and later gauntlet stages survive a departure");
Check(!RunRejoin.CanContinue(Phase.Loading, false, 0) && !RunRejoin.CanContinue(Phase.Preparing, true, 0) && !RunRejoin.CanContinue(Phase.Returning, true, 3),
    "a fight that never began is still cancelled and restarted with the right party");
Check(RoomRoster.ForSession(Array.Empty<ulong>(), 1, true, false, 0).SequenceEqual(new ulong[] { 1 }), "owned world without a network room includes its single real player");
Check(RoomRoster.ForSession(Array.Empty<ulong>(), 1, true, true, 2).Length == 0, "empty joined room remains blocked rather than silently becoming solo");
Check(RoomRoster.ForSession(Array.Empty<ulong>(), 1, true, false, 2).Length == 0, "stale nonzero lobby is not interpreted as offline solo");
Check(RoomRoster.ForSession(Array.Empty<ulong>(), 1, false, false, 0).Length == 0, "inactive or guest session cannot fabricate a local participant");
Check(RoomRoster.ForSession(Array.Empty<ulong>(), 0, true, false, 0).Length == 0, "missing Steam identity remains blocked");
var joined = new ulong[] { 1, 2 };
Check(ReferenceEquals(RoomRoster.ForSession(joined, 1, true, true, 9), joined), "real room list is preserved exactly");
Check(RoomRoster.OwnerForSession(0, 1, true, false, 0) == 1, "owned session without a network lobby retains its local world authority");
Check(RoomRoster.OwnerForSession(0, 1, true, true, 9) == 0, "missing joined-room host is not hidden by a local fallback");
Check(RoomRoster.OwnerForSession(0, 1, true, false, 9) == 0, "stale lobby owner lookup still fails closed");
Check(RoomRoster.OwnerForSession(2, 1, true, true, 9) == 2, "native room owner is preserved for host migration checks");
Check(RoomRoster.OwnerForSession(0, 1, false, false, 0) == 0, "guest or ended session cannot claim offline ownership");
Check(BossCompatibility.Scene("great_conchflies") == "Coral_11" && BossCompatibility.GeometryPath("great_conchflies", "Gates/Battle Gate Conch"), "conch arena gate collider and presentation are synchronized");
Check(!BossCompatibility.GeometryPath("great_conchflies", "Driller A") && !BossCompatibility.GeometryPath("great_conchflies", "Gates/../Driller A"), "gate synchronization excludes boss actors and escaped paths");
var requests = new BossRequestQueue();
for(int n=1;n<=9;n++)Check(requests.Add(Guid.NewGuid().ToString("N"),(ulong)n,"moss_mother",0,10),"request slot "+n+" accepted");
Check(!requests.Add(Guid.NewGuid().ToString("N"),10,"moss_mother",0,10),"tenth request rejected");
Check(requests.Expire(16.999).Length==0 && requests.Expire(17).Length==9,"requests expire at exactly seven seconds");
string pending=Guid.NewGuid().ToString("N");requests.Add(pending,1,"moss_mother",2,20);
Check(!requests.Add(Guid.NewGuid().ToString("N"),1,"moss_mother",0,20),"one pending request per guest");
Check(requests.Take(pending,26.99)?.Tier==2 && requests.Take(pending,26.99)==null,"approval preserves tier and consumes request once");
Check(BossCompatibility.GeometryPath("last_judge","Chain/End Anchor") && !BossCompatibility.GeometryPath("last_judge","Chain/../Last Judge"),"judge chain anchor synchronized with path confinement");
Check(!NativeBossFlow.CloverTerminal("End", 1), "Clover first dancer death does not end the battle");
Check(!NativeBossFlow.CloverTerminal("Death Pause", 2), "Clover intermediate animation cannot prove victory even with two deaths counted");
Check(!NativeBossFlow.CloverTerminal("", 0), "missing Clover master never implies victory");
foreach(int count in new[]{1,2,3,4})
{
    ulong[] players=Enumerable.Range(1,count).Select(i=>(ulong)i).ToArray();
    var cloverRun=new RunBarrier(Guid.NewGuid().ToString("N"),players,12);
    string cloverAttempt=Guid.NewGuid().ToString("N");
    Check(cloverRun.StartStage(0,cloverAttempt) && !cloverRun.SealStage(), $"{count}p Clover story exit alone cannot clear a gauntlet stage");
    Check(NativeBossFlow.CloverTerminal("End",2), $"{count}p Clover true native ending is recognized");
    foreach(ulong player in players.Take(count-1))cloverRun.Won(player,cloverAttempt,false,false);
    Check(!cloverRun.SealStage(), $"{count}p Clover ending waits for final participant receipt");
    cloverRun.Won(players.Last(),cloverAttempt,true,false);
    Check(cloverRun.SealStage() && cloverRun.Completed==1 && cloverRun.Damaged, $"{count}p Clover ending commits once with a damaged or downed host");
    Check(!cloverRun.SealStage() && cloverRun.StartStage(1,Guid.NewGuid().ToString("N")), $"{count}p Clover gauntlet can continue to the next boss without duplicate completion");
}
foreach(LocalDressMode mode in Enum.GetValues(typeof(LocalDressMode)))
{
    Check(LocalDress.Blue(mode,true,"default")== (mode==LocalDressMode.BlueSelf), "own dress follows local mode "+mode);
    Check(LocalDress.Blue(mode,false,"DEFAULT")== (mode==LocalDressMode.BlueTeammates), "peer dress follows local mode "+mode);
    Check(!LocalDress.Blue(mode,true,"Imported Knight") && !LocalDress.Blue(mode,false,"missing-custom"), "custom skins preserved including unavailable peer skin "+mode);
}
Check(LocalDress.Blue(LocalDressMode.BlueTeammates,false,null) && LocalDress.Blue(LocalDressMode.BlueSelf,true,""), "native empty default skin aliases supported");
Check(!LocalDress.Blue((LocalDressMode)99,true,"default") && !LocalDress.Blue((LocalDressMode)99,false,"default"), "unknown appearance mode safely retains original dress");
Check(LocalDress.Blue(LocalDressMode.BlueTeammates,false,"default") && !LocalDress.Blue(LocalDressMode.Original,false,"default"), "two computers may render the same default peer differently without skin identity changes");
Check(NativeBossFlow.CloverFinalEvent("Clover_10","Boss Scene","Scene End","Exit Memory"),"native Clover final scene event confirms completion before story exit");
Check(!NativeBossFlow.CloverFinalEvent("Other","Boss Scene","Scene End","Exit Memory"),"other scenes cannot clear Clover");
Check(!NativeBossFlow.CloverFinalEvent("Clover_10","Dancer A","Control","Exit Memory"),"individual dancer transition cannot clear Clover");
Check(!NativeBossFlow.CloverFinalEvent("Clover_10","Boss Scene","Scene End","State 1"),"initial scene state cannot clear Clover");
Console.WriteLine($"{passed} checks passed. No live Unity/Steam multiplayer was exercised.");
