using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace LoomCoop.Core;

public sealed class ClearRecord
{
    public int Attempts { get; set; }
    public int Clears { get; set; }
    public float BestTime { get; set; } = -1;
    public string? FirstClearUtc { get; set; }
    public int[] TierClears { get; set; } = new int[3];
    public float[] TierBest { get; set; } = { -1, -1, -1 };
}
public sealed class AttemptReceipt
{
    public string Id { get; set; } = "";
    public string Boss { get; set; } = "";
    public int Tier { get; set; }
    public ulong[] Players { get; set; } = Array.Empty<ulong>();
    public bool Cleared { get; set; }
    public bool Assisted { get; set; }
}
public sealed class WorldRecords
{
    public int Schema { get; set; } = 2;
    public string World { get; set; } = "";
    public long Revision { get; set; }
    public Dictionary<string, ClearRecord> Bosses { get; set; } = new();
    public Dictionary<string, AttemptReceipt> Receipts { get; set; } = new();
}

// Atomic per-world file. The in-memory revision changes only after a durable
// write succeeds. A backup is recoverable and corrupt pairs are not overwritten.
public sealed class WorldRecordStore
{
    private readonly string file;
    private bool recoveredFromBackup;
    public WorldRecords Data { get; private set; }
    public WorldRecordStore(string directory, string world)
    {
        if (!Guid.TryParseExact(world, "N", out _)) throw new ArgumentException("World must be a GUID");
        Directory.CreateDirectory(directory);
        file = Path.Combine(directory, world + ".json");
        Data = Load(file, world, out recoveredFromBackup);
    }
    public static WorldRecords Clone(WorldRecords data) => JsonConvert.DeserializeObject<WorldRecords>(JsonConvert.SerializeObject(data))!;
    public bool Begin(string attempt, string boss, int tier, ulong[] players, bool assisted)
    {
        ValidateAttempt(attempt, boss, tier, players);
        if (Data.Receipts.ContainsKey(attempt)) return false;
        var next = Clone(Data);
        next.Receipts.Add(attempt, new AttemptReceipt { Id = attempt, Boss = boss, Tier = tier, Players = players.ToArray(), Assisted = assisted });
        if (!assisted)
        {
            if (!next.Bosses.TryGetValue(boss, out var record)) next.Bosses[boss] = record = new ClearRecord();
            record.Attempts++;
        }
        Commit(next); return true;
    }
    public bool Clear(string attempt, float seconds, bool assisted)
    {
        if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0) throw new ArgumentException("Invalid duration");
        if (!Data.Receipts.TryGetValue(attempt, out var receipt) || receipt.Cleared || receipt.Assisted) return false;
        if (assisted)
        { var flagged = Clone(Data); flagged.Receipts[attempt].Assisted = true; Commit(flagged); return false; }
        var next = Clone(Data); var r = next.Receipts[attempt]; r.Cleared = true;
        var record = next.Bosses[r.Boss];
        record.Clears++; record.TierClears[r.Tier]++;
        if (record.BestTime < 0 || seconds < record.BestTime) record.BestTime = seconds;
        if (record.TierBest[r.Tier] < 0 || seconds < record.TierBest[r.Tier]) record.TierBest[r.Tier] = seconds;
        record.FirstClearUtc ??= DateTime.UtcNow.ToString("o");
        Commit(next); return true;
    }
    public bool Adopt(WorldRecords snapshot)
    {
        Validate(snapshot, Data.World);
        if (snapshot.Revision < Data.Revision) return false;
        if (snapshot.Revision == Data.Revision)
        {
            if (JsonConvert.SerializeObject(snapshot.Bosses) != JsonConvert.SerializeObject(Data.Bosses))
                throw new InvalidDataException("Conflicting records at the same revision");
            return false;
        }
        Write(Clone(snapshot)); Data = Clone(snapshot); return true;
    }
    public WorldRecords Snapshot()
    {
        // Receipts can grow to many thousands of attempts. Peers only need
        // statistics; don't clone the entire private history just to clear it.
        return new WorldRecords { Schema = Data.Schema, World = Data.World, Revision = Data.Revision,
            Bosses = JsonConvert.DeserializeObject<Dictionary<string, ClearRecord>>(JsonConvert.SerializeObject(Data.Bosses))! };
    }
    private void Commit(WorldRecords next) { next.Revision++; Write(next); Data = next; }
    private void Write(WorldRecords data)
    {
        string temp = file + ".tmp";
        byte[] bytes = new UTF8Encoding(false).GetBytes(JsonConvert.SerializeObject(data, Formatting.Indented));
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
        if (File.Exists(file)) File.Replace(temp, file, file + (recoveredFromBackup ? ".corrupt" : ".bak")); else File.Move(temp, file);
        recoveredFromBackup = false;
    }
    private static WorldRecords Load(string file, string world, out bool recovered)
    {
        recovered = false;
        bool existing = File.Exists(file) || File.Exists(file + ".bak");
        foreach (string path in new[] { file, file + ".bak" })
        {
            if (!File.Exists(path)) continue;
            try
            {
                var data = JsonConvert.DeserializeObject<WorldRecords>(File.ReadAllText(path))!;
                Validate(data, world); recovered = path != file; return data;
            }
            catch (Exception e) when (e is JsonException || e is InvalidDataException || e is ArgumentException) { }
        }
        if (existing) throw new InvalidDataException("Both world record files are invalid");
        return new WorldRecords { World = world };
    }
    private static void ValidateAttempt(string id, string boss, int tier, ulong[] players)
    {
        if (!Guid.TryParseExact(id, "N", out _) || string.IsNullOrWhiteSpace(boss) || boss.Length > 128 || tier < 0 || tier > 2
            || players == null || players.Length < 1 || players.Length > PartyHealth.MaxPlayers || players.Contains(0UL) || players.Distinct().Count() != players.Length)
            throw new ArgumentException("Invalid attempt");
    }
    private static void Validate(WorldRecords data, string world)
    {
        if (data == null || data.Schema != 2 || data.World != world || data.Revision < 0 || data.Bosses == null || data.Receipts == null
            || data.Bosses.Count > 512 || data.Receipts.Count > 100000) throw new InvalidDataException("Invalid world records");
        foreach (var pair in data.Bosses)
        {
            var r = pair.Value;
            if (string.IsNullOrWhiteSpace(pair.Key) || r == null || r.Attempts < r.Clears || r.Clears < 0
                || r.TierClears == null || r.TierClears.Length != 3 || r.TierClears.Any(n => n < 0)
                || r.TierClears.Sum() != r.Clears || r.TierBest == null || r.TierBest.Length != 3
                || float.IsNaN(r.BestTime) || float.IsInfinity(r.BestTime) || r.BestTime < -1
                || r.TierBest.Any(n => float.IsNaN(n) || float.IsInfinity(n) || n < -1)) throw new InvalidDataException("Invalid boss record");
        }
        foreach (var pair in data.Receipts)
        {
            var r = pair.Value;
            if (r == null || pair.Key != r.Id) throw new InvalidDataException("Invalid receipt identity");
            ValidateAttempt(r.Id, r.Boss, r.Tier, r.Players);
            if (r.Cleared && (r.Assisted || !data.Bosses.ContainsKey(r.Boss))) throw new InvalidDataException("Invalid clear receipt");
        }
    }
}
