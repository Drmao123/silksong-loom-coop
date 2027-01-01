using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace LoomCoop.Core;

public sealed class RunStatistics
{
    public int Attempts { get; set; }
    public int Clears { get; set; }
    public bool Completed { get; set; }
    public bool BoundNeedle { get; set; }
    public bool BoundMask { get; set; }
    public bool BoundTools { get; set; }
    public bool BoundSilk { get; set; }
    public bool AllBindings { get; set; }
    public bool NoHits { get; set; }
    public float BestTime { get; set; } = -1;
    public string? FirstClearUtc { get; set; }
}
public sealed class RunReceipt
{
    public string Id { get; set; } = "";
    public string Pantheon { get; set; } = "";
    public string[] Bosses { get; set; } = Array.Empty<string>();
    public ulong[] Players { get; set; } = Array.Empty<ulong>();
    public int Bindings { get; set; }
    public List<string> Stages { get; set; } = new();
    public bool Damaged { get; set; }
    public bool Assisted { get; set; }
    public bool Cleared { get; set; }
}
public sealed class RunRecords
{
    public int Schema { get; set; } = 1;
    public string World { get; set; } = "";
    public long Revision { get; set; }
    public Dictionary<string, RunStatistics> Pantheons { get; set; } = new();
    public Dictionary<string, RunReceipt> Receipts { get; set; } = new();
}

// Separate from the legacy boss records file: rolling back a boss-only adapter
// cannot silently discard the new gauntlet statistics when it saves a fight.
public sealed class RunRecordStore
{
    private readonly string file;
    private bool recovered;
    public RunRecords Data { get; private set; }
    public RunRecordStore(string directory, string world)
    {
        if (!Guid.TryParseExact(world, "N", out _)) throw new ArgumentException("Invalid run world identity");
        Directory.CreateDirectory(directory); file = Path.Combine(directory, world + ".runs.json");
        bool exists = File.Exists(file) || File.Exists(file + ".bak");
        foreach (string path in new[] { file, file + ".bak" })
        {
            if (!File.Exists(path)) continue;
            try
            {
                var loaded = JsonConvert.DeserializeObject<RunRecords>(File.ReadAllText(path))!;
                Validate(loaded, world); Data = loaded; recovered = path != file; return;
            }
            catch (Exception e) when (e is JsonException || e is InvalidDataException || e is ArgumentException) { }
        }
        if (exists) throw new InvalidDataException("Both run record files are invalid");
        Data = new RunRecords { World = world };
    }
    private static RunRecords Clone(RunRecords data) => JsonConvert.DeserializeObject<RunRecords>(JsonConvert.SerializeObject(data))!;
    public bool Begin(string id, string pantheon, string[] bosses, ulong[] players, int bindings, bool assisted)
    {
        var receipt = new RunReceipt { Id = id, Pantheon = pantheon, Bosses = bosses?.ToArray()!, Players = players?.ToArray()!, Bindings = bindings, Assisted = assisted };
        ValidateReceipt(receipt);
        if (Data.Receipts.ContainsKey(id)) return false;
        var next = Clone(Data); next.Receipts.Add(id, receipt);
        if (!assisted)
        {
            if (!next.Pantheons.TryGetValue(pantheon, out var stats)) next.Pantheons[pantheon] = stats = new RunStatistics();
            stats.Attempts++;
        }
        Commit(next); return true;
    }
    public bool Stage(string id, int index, string attempt, bool damaged, bool assisted)
    {
        if (!Guid.TryParseExact(attempt, "N", out _)) throw new ArgumentException("Invalid stage identity");
        if (!Data.Receipts.TryGetValue(id, out var receipt) || receipt.Cleared || index != receipt.Stages.Count
            || index >= receipt.Bosses.Length || receipt.Stages.Contains(attempt)) return false;
        var next = Clone(Data); var r = next.Receipts[id]; r.Stages.Add(attempt); r.Damaged |= damaged; r.Assisted |= assisted;
        Commit(next); return true;
    }
    public bool Clear(string id, float seconds, bool damaged, bool assisted)
    {
        if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0) throw new ArgumentException("Invalid run duration");
        if (!Data.Receipts.TryGetValue(id, out var receipt) || receipt.Cleared || receipt.Assisted || receipt.Stages.Count != receipt.Bosses.Length) return false;
        var next = Clone(Data); var r = next.Receipts[id]; r.Assisted |= assisted; r.Damaged |= damaged;
        if (r.Assisted) { Commit(next); return false; }
        r.Cleared = true;
        var stats = next.Pantheons[r.Pantheon]; stats.Clears++; stats.Completed = true;
        stats.BoundNeedle |= (r.Bindings & 1) != 0; stats.BoundMask |= (r.Bindings & 2) != 0;
        stats.BoundTools |= (r.Bindings & 4) != 0; stats.BoundSilk |= (r.Bindings & 8) != 0;
        stats.AllBindings |= r.Bindings == 15; stats.NoHits |= !r.Damaged;
        if (stats.BestTime < 0 || seconds < stats.BestTime) stats.BestTime = seconds;
        stats.FirstClearUtc ??= DateTime.UtcNow.ToString("o"); Commit(next); return true;
    }
    public RunRecords Snapshot() => new() { World = Data.World, Revision = Data.Revision,
        Pantheons = JsonConvert.DeserializeObject<Dictionary<string, RunStatistics>>(JsonConvert.SerializeObject(Data.Pantheons))! };
    public bool Adopt(RunRecords snapshot)
    {
        Validate(snapshot, Data.World);
        if (snapshot.Revision < Data.Revision) return false;
        if (snapshot.Revision == Data.Revision)
        {
            if (JsonConvert.SerializeObject(snapshot.Pantheons) != JsonConvert.SerializeObject(Data.Pantheons)) throw new InvalidDataException("Conflicting run revision");
            return false;
        }
        var next = Clone(snapshot); Write(next); Data = next; return true;
    }
    private void Commit(RunRecords next) { next.Revision++; Validate(next, Data.World); Write(next); Data = next; }
    private void Write(RunRecords next)
    {
        byte[] bytes = new UTF8Encoding(false).GetBytes(JsonConvert.SerializeObject(next, Formatting.Indented));
        using (var stream = new FileStream(file + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
        { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
        if (File.Exists(file)) File.Replace(file + ".tmp", file, file + (recovered ? ".corrupt" : ".bak")); else File.Move(file + ".tmp", file);
        recovered = false;
    }
    private static void ValidateReceipt(RunReceipt r)
    {
        if (r == null || !Guid.TryParseExact(r.Id, "N", out _) || string.IsNullOrWhiteSpace(r.Pantheon) || r.Pantheon.Length > 128
            || r.Bosses == null || r.Bosses.Length < 1 || r.Bosses.Length > 128 || r.Bosses.Any(b => string.IsNullOrWhiteSpace(b) || b.Length > 128)
            || r.Players == null || r.Players.Length < 1 || r.Players.Length > PartyHealth.MaxPlayers || r.Players.Contains(0UL) || r.Players.Distinct().Count() != r.Players.Length
            || r.Bindings < 0 || r.Bindings > 15 || r.Stages == null || r.Stages.Count > r.Bosses.Length
            || r.Stages.Any(s => !Guid.TryParseExact(s, "N", out _)) || r.Stages.Distinct().Count() != r.Stages.Count
            || (r.Cleared && (r.Assisted || r.Stages.Count != r.Bosses.Length))) throw new InvalidDataException("Invalid run receipt");
    }
    private static void Validate(RunRecords data, string world)
    {
        if (data == null || data.Schema != 1 || data.World != world || data.Revision < 0 || data.Pantheons == null || data.Receipts == null
            || data.Pantheons.Count > 128 || data.Receipts.Count > 100000) throw new InvalidDataException("Invalid run records");
        foreach (var pair in data.Pantheons)
        {
            var r = pair.Value;
            if (string.IsNullOrWhiteSpace(pair.Key) || pair.Key.Length > 128 || r == null || r.Attempts < r.Clears || r.Clears < 0
                || r.Completed != (r.Clears > 0) || float.IsNaN(r.BestTime) || float.IsInfinity(r.BestTime) || r.BestTime < -1
                || (!r.Completed && (r.BoundNeedle || r.BoundMask || r.BoundTools || r.BoundSilk || r.AllBindings || r.NoHits))) throw new InvalidDataException("Invalid run stats");
        }
        foreach (var pair in data.Receipts)
        {
            ValidateReceipt(pair.Value);
            if (pair.Key != pair.Value.Id || (pair.Value.Cleared && !data.Pantheons.ContainsKey(pair.Value.Pantheon))) throw new InvalidDataException("Invalid run receipt index");
        }
    }
}
