using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Domain.Models;

namespace TradingBot.Alpha;

/// <summary>Eine Forschungssession (London oder New York eines Tages) mit ihren 1m-Kerzen.</summary>
public sealed class AlphaSession
{
    public required PlannedSessionWindow W { get; init; }
    public required List<Candle> Bars { get; init; }
    public string Day => W.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string Key => W.Key;
    private Dictionary<DateTimeOffset, int>? _ix;
    public Dictionary<DateTimeOffset, int> Index => _ix ??= OrderflowV2Simulator.Index(Bars);
}

/// <summary>Instrument- und Kostenwerte ausschließlich aus config/ (keine hartkodierten Tickwerte).</summary>
public sealed record AlphaInstrument(string Symbol, decimal TickSize, decimal PointValue, decimal BrokerFeePerSide, decimal LucidFeePerSide)
{
    public decimal TickValue => TickSize * PointValue;

    public static AlphaInstrument Load(string repoRoot, string symbol = "MNQ")
    {
        string cfg = Path.Combine(repoRoot, "config");
        string lower = symbol.ToLowerInvariant();
        var inst = First(Path.Combine(cfg, "instruments"), $"{lower}.local.json", $"{lower}.json", $"{lower}.example.json");
        using var id = JsonDocument.Parse(File.ReadAllText(inst));
        decimal tick = id.RootElement.GetProperty("tickSize").GetDecimal(), pv = id.RootElement.GetProperty("pointValue").GetDecimal();
        var fee = First(Path.Combine(cfg, "fees"), $"amp-rithmic-{lower}.local.json", $"amp-rithmic-{lower}.json", $"amp-rithmic-{lower}.example.json");
        using var fd = JsonDocument.Parse(File.ReadAllText(fee));
        decimal side = 0m;
        foreach (var k in new[] { "commissionPerSide", "exchangeFeePerSide", "clearingFeePerSide", "routingFeePerSide", "nfaFeePerSide", "otherFeePerSide" })
            if (fd.RootElement.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number) side += v.GetDecimal();
        using var ld = JsonDocument.Parse(File.ReadAllText(Path.Combine(cfg, "propfirms", "lucid-eval30.json")));
        decimal lucid = ld.RootElement.GetProperty("feePerSideUsd").GetDecimal();
        return new AlphaInstrument(symbol, tick, pv, side, lucid);
    }

    private static string First(string dir, params string[] names) =>
        names.Select(n => Path.Combine(dir, n)).FirstOrDefault(File.Exists) ?? throw new FileNotFoundException($"Konfiguration fehlt in {dir}: {string.Join(" | ", names)}");
}

/// <summary>
/// Gespeicherter Forschungsdatensatz (1m-Kerzen je Session + 1m-Footprints). Nur lesend. Die Datenversion ist ein SHA-256 über alle Dateien –
/// sie geht in jeden Versuchs-Hash ein, damit Ergebnisse nie mit anderen Daten verwechselt werden.
/// </summary>
public sealed class AlphaDataSet
{
    public string DataDir { get; }
    public string Version { get; }
    public IReadOnlyList<AlphaSession> Sessions { get; }
    public IReadOnlyList<string> Days { get; }
    public TradingSessionSchedule Plan { get; }
    public IReadOnlyList<string> GapDays { get; }
    private readonly string _fpDir;

    private AlphaDataSet(string dir, string version, List<AlphaSession> sessions, TradingSessionSchedule plan, IReadOnlyList<string> gapDays)
    {
        DataDir = dir; Version = version; Sessions = sessions; Plan = plan; GapDays = gapDays;
        Days = sessions.Select(s => s.Day).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        _fpDir = Path.Combine(dir, "footprint1m");
    }

    public static TradingSessionSchedule LoadPlan(string repoRoot)
    {
        string dir = Path.Combine(repoRoot, "config", "sessions");
        var path = new[] { "london-newyork.local.json", "london-newyork.json", "london-newyork.example.json" }.Select(n => Path.Combine(dir, n)).First(File.Exists);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var r = doc.RootElement;
        int co = r.TryGetProperty("closeOutMinutesBeforeEnd", out var c) ? c.GetInt32() : 5;
        var defs = r.GetProperty("sessions").EnumerateArray().Select(s => new SessionDefinition(s.GetProperty("key").GetString()!, s.GetProperty("label").GetString()!,
            s.GetProperty("timeZone").GetString()!, TimeOnly.ParseExact(s.GetProperty("start").GetString()!, "HH:mm", CultureInfo.InvariantCulture),
            TimeOnly.ParseExact(s.GetProperty("end").GetString()!, "HH:mm", CultureInfo.InvariantCulture))).ToList();
        return new TradingSessionSchedule(defs, TimeSpan.FromMinutes(co));
    }

    /// <summary>Lädt den Datensatz (Kerzen sofort, Footprints bei Bedarf). Datenlücken aus config/propfirms/lucid-eval30.json (vorab festgelegt).</summary>
    public static AlphaDataSet Load(string dataDir, string repoRoot, string symbol = "MNQ")
    {
        var plan = LoadPlan(repoRoot);
        var res = new List<AlphaSession>();
        foreach (var key in new[] { "London", "NewYork" })
        {
            var path = Path.Combine(dataDir, "candles", $"MNQ_1m_{key}.csv");
            if (!File.Exists(path)) continue;
            var candles = new OhlcCsvImporter().ImportFile(path, symbol, 1).Candles;
            foreach (var g in candles.GroupBy(c => DateOnly.FromDateTime(c.OpenTime.UtcDateTime)))
            {
                var w = plan.WindowsFor(g.Key).FirstOrDefault(x => x.Key == key);
                if (w is null) continue;
                var bars = g.Where(c => c.OpenTime >= w.StartUtc && c.OpenTime < w.EndUtc).OrderBy(c => c.OpenTime).ToList();
                if (bars.Count > 0) res.Add(new AlphaSession { W = w, Bars = bars });
            }
        }
        res.Sort((a, b) => a.W.StartUtc.CompareTo(b.W.StartUtc));
        using var gd = JsonDocument.Parse(File.ReadAllText(Path.Combine(repoRoot, "config", "propfirms", "lucid-eval30.json")));
        var gaps = gd.RootElement.GetProperty("dataGaps").EnumerateArray().Select(x => x.GetProperty("day").GetString()!).Distinct().ToList();
        return new AlphaDataSet(dataDir, HashDir(dataDir), res, plan, gaps);
    }

    /// <summary>SHA-256 über relative Pfade und Inhalte aller Datendateien (sortiert), gekürzt auf 16 Hex-Zeichen.</summary>
    public static string HashDir(string dir)
    {
        using var sha = SHA256.Create();
        foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
        {
            var rel = Encoding.UTF8.GetBytes(Path.GetRelativePath(dir, f).Replace('\\', '/'));
            sha.TransformBlock(rel, 0, rel.Length, null, 0);
            var bytes = File.ReadAllBytes(f);
            sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
        }
        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha.Hash!)[..16].ToLowerInvariant();
    }

    /// <summary>1m-Footprint einer Session (Bid/Ask je Preis und Minute) – Format wie die Forschungsartefakte.</summary>
    public Dictionary<DateTimeOffset, MinuteFootprint> Footprint(AlphaSession s)
    {
        var path = Path.Combine(_fpDir, $"{s.Key}_{s.Day}.json.gz");
        var map = new Dictionary<DateTimeOffset, MinuteFootprint>();
        if (!File.Exists(path)) return map;
        using var fs = File.OpenRead(path);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var doc = JsonDocument.Parse(gz);
        foreach (var m in doc.RootElement.GetProperty("minutes").EnumerateArray())
        {
            var t = DateTimeOffset.Parse(m.GetProperty("t").GetString()!, CultureInfo.InvariantCulture);
            var lv = new List<(decimal, decimal, decimal, int)>();
            foreach (var l in m.GetProperty("lv").EnumerateArray())
                lv.Add((l[0].GetDecimal(), l[1].GetDecimal(), l[2].GetDecimal(), l[3].GetInt32()));
            map[t] = new MinuteFootprint(m.GetProperty("ask").GetDecimal(), m.GetProperty("bid").GetDecimal(), lv);
        }
        return map;
    }
}
