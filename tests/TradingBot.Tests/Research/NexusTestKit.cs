using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TradingBot.DevDashboard.Services.Research.Nexus;

namespace TradingBot.Tests.Research;

/// <summary>
/// Synthetische NEXUS-Umgebung im Temp-Ordner: Mini-Repo (config/nexus, config/instruments, research_split.json) und
/// Datenordner mit Sitzungspaketen im Format von research/nexus/session_export.py (nexus-session-1, delta-kodiert).
/// Keine Marktdaten.
/// </summary>
public sealed class NexusTestKit : IDisposable
{
    public string Dir { get; } = Path.Combine(Path.GetTempPath(), "nexus_test_" + Guid.NewGuid().ToString("N"));
    public string Repo => Path.Combine(Dir, "repo");
    public string Root => Path.Combine(Dir, "data");
    private int _clockTicks;

    public NexusTestKit()
    {
        Directory.CreateDirectory(Path.Combine(Repo, "config", "nexus"));
        Directory.CreateDirectory(Path.Combine(Repo, "config", "instruments"));
        Directory.CreateDirectory(Path.Combine(Repo, "research", "genesis-engine"));
        File.WriteAllText(Path.Combine(Repo, "config", "instruments", "mnq.example.json"), """{"symbol":"MNQ","tickSize":0.25,"tickValue":0.50}""");
        File.WriteAllText(Path.Combine(Repo, "config", "instruments", "mes.example.json"), """{"symbol":"MES","tickSize":0.25,"tickValue":1.25}""");
        File.WriteAllText(Path.Combine(Repo, "config", "nexus", "nexus.json"), """
            {"instruments":{"MNQ":{"config":"config/instruments/mnq.example.json"},"ES":{"config":"config/instruments/mes.example.json"}},
             "costs":{"instrument":"MNQ","feePerSideUsd":0.50,"slippageTicksPerSide":1,"contracts":1},
             "blind":{"targetSessions":50,"preRthMinutes":60,"priceOffset":{"unitPoints":100,"bands":{"MNQ":[9000,21000],"ES":[2800,5800]}}},
             "sessionWindows":{"openingRangeMinutes":15,"initialBalanceMinutes":60}}
            """);
        File.WriteAllText(Path.Combine(Repo, "research", "genesis-engine", "research_split.json"), """
            {"blocks":[{"id":"Y2020","from":"2020-01-01","to":"2020-12-31","allowed":["qa","descriptive","stress"]},
                       {"id":"DEV","from":"2021-01-01","to":"2024-06-30","allowed":["qa","descriptive","development","optimization"]},
                       {"id":"VAL","from":"2024-07-01","to":"2024-12-31","allowed":["qa","descriptive","validation"]}]}
            """);
        Directory.CreateDirectory(Path.Combine(Root, "sessions"));
        Directory.CreateDirectory(Path.Combine(Root, "blind"));
    }

    public void Dispose() { try { Directory.Delete(Dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    public NexusConfig Config() => NexusConfig.Load(Repo, Root);
    public NexusLabService Lab() => new(Config());
    public NexusBlindService Blind(NexusLabService? lab = null) =>
        new(lab ?? Lab(), () => new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero).AddSeconds(Interlocked.Increment(ref _clockTicks)));

    public static long StartNs(string day) =>
        new DateTimeOffset(DateOnly.ParseExact(day, "yyyy-MM-dd").AddDays(-1).ToDateTime(new TimeOnly(23, 0)), TimeSpan.Zero).ToUnixTimeMilliseconds() * 1_000_000L;

    /// <summary>Preisverlauf je Sekunde (Ticks); null = Sekunde ohne Trade.</summary>
    public delegate int? PricePath(int second);

    public static PricePath RandomWalk(int seed, int start = 40000)
    {
        var rng = new Random(seed); var p = start; var cache = new Dictionary<int, int?>();
        return s =>
        {
            if (cache.TryGetValue(s, out var v)) return v;
            for (var k = cache.Count; k <= s; k++) { p += rng.Next(-3, 4); cache[k] = rng.Next(5) == 0 ? null : p; }
            return cache[s];
        };
    }

    private static List<long> Enc(IReadOnlyList<int> a)
    {
        var r = new List<long>(a.Count); long prev = 0;
        foreach (var x in a) { r.Add(x - prev); prev = x; }
        return r;
    }

    private static JsonObject Group(Dictionary<string, List<int>> cols) =>
        new(cols.Select(kv => new KeyValuePair<string, JsonNode?>(kv.Key, new JsonArray(Enc(kv.Value).Select(x => (JsonNode)x).ToArray()))));

    /// <summary>Instrument-Nutzlast wie session_export.build_instrument (Mikrobalken, Zellen, 4RxV-Kerzen alle 10 Sekunden mit Trades).</summary>
    public static JsonObject Instrument(string name, int lenS, PricePath path)
    {
        var sec = new[] { "s", "o", "h", "l", "c", "v", "d", "n" }.ToDictionary(k => k, _ => new List<int>());
        var cell = new[] { "p", "b", "a" }.ToDictionary(k => k, _ => new List<int>());
        var secs = new List<int>(); var prices = new List<int>();
        for (var s = 0; s < lenS; s++)
        {
            if (path(s) is not { } px) continue;
            var lo = px - (s % 3 == 0 ? 1 : 0); var hi = px;
            int b0 = 1 + s % 2, a0 = 2, b1 = s % 3 == 0 ? 1 : 0, a1 = 0;
            sec["s"].Add(s); sec["o"].Add(lo); sec["h"].Add(hi); sec["l"].Add(lo); sec["c"].Add(px);
            var cells = lo == hi ? new[] { (0, b0 + b1, a0 + a1) } : new[] { (0, b1, a1), (hi - lo, b0, a0) };
            sec["v"].Add(cells.Sum(c => c.Item2 + c.Item3)); sec["d"].Add(cells.Sum(c => c.Item3 - c.Item2)); sec["n"].Add(cells.Length);
            foreach (var (p, b, a) in cells) { cell["p"].Add(p); cell["b"].Add(b); cell["a"].Add(a); }
            secs.Add(s); prices.Add(px);
        }
        var rx = new[] { "t0", "t1", "o", "h", "l", "c", "v", "d", "dn", "dx" }.ToDictionary(k => k, _ => new List<int>());
        var rxl = new[] { "s", "k", "t0", "o", "h", "l", "c", "v", "d", "dn", "dx" }.ToDictionary(k => k, _ => new List<int>());
        var starts = Enumerable.Range(0, secs.Count).Where(i => i % 10 == 0).ToList();
        for (var k = 0; k < starts.Count; k++)
        {
            var i0 = starts[k]; var i1 = k + 1 < starts.Count ? starts[k + 1] : secs.Count;
            var seg = prices.GetRange(i0, i1 - i0);
            rx["t0"].Add(secs[i0] * 1000 + 250); rx["t1"].Add(k + 1 < starts.Count ? secs[starts[k + 1]] * 1000 + 250 : lenS * 1000);
            rx["o"].Add(seg[0]); rx["h"].Add(seg.Max()); rx["l"].Add(seg.Min()); rx["c"].Add(seg[^1]);
            rx["v"].Add(seg.Count * 3); rx["d"].Add(seg.Count); rx["dn"].Add(0); rx["dx"].Add(seg.Count);
        }
        for (var i = 0; i < secs.Count; i++)
        {
            var k = starts.Count(x => x <= i) - 1; var i0 = starts[k];
            var seg = prices.GetRange(i0, i - i0 + 1);
            rxl["s"].Add(secs[i]); rxl["k"].Add(k); rxl["t0"].Add(secs[i0] * 1000 + 250);
            rxl["o"].Add(seg[0]); rxl["h"].Add(seg.Max()); rxl["l"].Add(seg.Min()); rxl["c"].Add(seg[^1]);
            rxl["v"].Add(seg.Count * 3); rxl["d"].Add(seg.Count); rxl["dn"].Add(0); rxl["dx"].Add(seg.Count);
        }
        return new JsonObject
        {
            ["schema"] = "nexus-instrument-1", ["instrument"] = name, ["tickSize"] = 0.25, ["enc"] = "delta", ["sec"] = Group(sec), ["cell"] = Group(cell),
            ["rx"] = new JsonObject { ["1"] = Group(rx), ["4"] = Group(rx) }, ["rxl"] = new JsonObject { ["1"] = Group(rxl), ["4"] = Group(rxl) },
        };
    }

    private static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    /// <summary>Schreibt ein Paket und trägt es in den Index des Pools ein (Lab: _lab.json, Blind: blind/mapping.json).</summary>
    public string AddSession(string day, string pool, int lenS = 1200, int rthOpenS = 600, int rthCloseS = 1100, PricePath? mnq = null,
        PricePath? es = null, string kind = "REGULAR")
    {
        var id = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(pool + day))).ToLowerInvariant()[..16];
        var dir = Path.Combine(Root, "sessions", id);
        Directory.CreateDirectory(dir);
        var files = new JsonObject();
        foreach (var (name, path) in new[] { ("MNQ", mnq ?? RandomWalk(day.GetHashCode() & 0xffff)), ("ES", es ?? RandomWalk(7, 17000)) })
        {
            var p = Path.Combine(dir, name + ".json.gz");
            using (var fs = File.Create(p))
            using (var gz = new GZipStream(fs, CompressionLevel.Fastest))
                gz.Write(Encoding.UTF8.GetBytes(Instrument(name, lenS, path).ToJsonString()));
            files[name] = new JsonObject { ["name"] = name + ".json.gz", ["sha256"] = Sha(p), ["bytes"] = new FileInfo(p).Length };
        }
        var ctx = new JsonObject { ["schema"] = "nexus-context-1" };
        foreach (var name in new[] { "MNQ", "ES" })
            ctx[name] = new JsonObject
            {
                ["tickSize"] = 0.25,
                ["prior"] = new JsonObject { ["available"] = true, ["note"] = null, ["rthHigh"] = 40100, ["rthLow"] = 39900, ["rthClose"] = 40010, ["poc"] = 40000, ["vah"] = 40050, ["val"] = 39950 },
                ["daily"] = new JsonObject { ["n"] = 2, ["o"] = new JsonArray(39800, 39900), ["h"] = new JsonArray(40000, 40100), ["l"] = new JsonArray(39700, 39850), ["c"] = new JsonArray(39900, 40010), ["v"] = new JsonArray(10, 12), ["d"] = new JsonArray(1, -2) },
            };
        File.WriteAllText(Path.Combine(dir, "context.json"), ctx.ToJsonString());
        files["context"] = new JsonObject { ["name"] = "context.json", ["sha256"] = Sha(Path.Combine(dir, "context.json")), ["bytes"] = new FileInfo(Path.Combine(dir, "context.json")).Length };
        File.WriteAllText(Path.Combine(dir, "meta.json"), new JsonObject
        {
            ["schema"] = "nexus-session-1", ["id"] = id, ["pool"] = pool, ["instruments"] = new JsonArray("MNQ", "ES"), ["sessionLenS"] = lenS,
            ["rthOpenS"] = rthOpenS, ["rthCloseS"] = rthCloseS, ["sessionKind"] = kind, ["scales"] = new JsonArray(1, 4), ["period"] = 4, ["files"] = files,
        }.ToJsonString());
        var idx = pool == "lab" ? Path.Combine(Root, "sessions", "_lab.json") : Path.Combine(Root, "blind", "mapping.json");
        var doc = File.Exists(idx) ? (JsonObject)JsonNode.Parse(File.ReadAllText(idx))! : new JsonObject { ["sessions"] = new JsonArray() };
        doc["sessions"]!.AsArray().Add(new JsonObject { ["id"] = id, ["day"] = day, ["startNs"] = StartNs(day) });
        File.WriteAllText(idx, doc.ToJsonString());
        return id;
    }

    public void WriteDecisionLog(string day, JsonObject log)
    {
        Directory.CreateDirectory(Path.Combine(Root, "decisions"));
        File.WriteAllText(Path.Combine(Root, "decisions", day + ".json"), log.ToJsonString());
    }

    // ------------------------------------------------------------------ Fenster dekodieren (wie der Browser)
    public static int[] Col(JsonNode group, string name)
    {
        var a = group[name]!.AsArray();
        var r = new int[a.Count - 1]; long acc = a[0]!.GetValue<long>();
        for (var i = 1; i < a.Count; i++) { acc += a[i]!.GetValue<long>(); r[i - 1] = (int)acc; }
        return r;
    }

    public static JsonObject Parse(byte[] json) => (JsonObject)JsonNode.Parse(json)!;
}
