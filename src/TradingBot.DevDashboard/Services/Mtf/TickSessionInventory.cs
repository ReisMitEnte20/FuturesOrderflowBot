using System.Globalization;
using System.Text;
using System.Text.Json;
using TradingBot.Application.MarketState;
using TradingBot.Application.Sessions;
using TradingBot.DevDashboard.Services.Live;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Mtf;

/// <summary>Eine London-/New-York-Session in einem ATAS-Mitschnitt und wofür sie taugt.</summary>
public sealed record TickSession(string Id, string Day, string Key, string Label, string StartUtc, string EndUtc, string CloseOutUtc, string CaptureId, string SourceFile,
    string Status, string Use, string Evidence, long SessionTrades, string? CoverageFromUtc, string? CoverageToUtc, double WarmupMinutes,
    IReadOnlyList<string> ReferenceCharts, string? DuplicateOf);

public sealed record TickSessionInventoryResult(string CreatedUtc, string Rule, IReadOnlyList<TickSession> Sessions, IReadOnlyList<string> Notes);

/// <summary>
/// Inventar der Sessions mit ECHTER Tick-Reihenfolge: ATAS-Live-Mitschnitt, Rohstrom Scale 1 (Instrument-Tickgröße), Empfang − Marktzeit ≤ 30 s,
/// lückenlos (keine Lücke &gt; 60 s) von Sessionbeginn bis Close-Out. Liest nur die Rohquelle (streamend, nur Trade-Zeilen), Ergebnis je Dateistand
/// zwischengespeichert. Gleiche Session in mehreren Aufnahmen zählt einmal (die mit den meisten Trades; die anderen „Doppel“).
/// </summary>
public static class TickSessionInventory
{
    public const double LiveLagSeconds = 30;
    public const string Suitable = "geeignet";

    private sealed record RawFile(string CaptureId, string Path, string Instrument, IReadOnlyList<string> Charts);
    private sealed record FileScan(string Stamp, long Trades, long NotLive, List<(DateTimeOffset From, DateTimeOffset To, long Trades)> Segments);

    [ThreadStatic] private static List<string>? _noRaw;
    private static List<string> NoRaw => _noRaw ??= new();

    public static TickSessionInventoryResult Build(string captureRoot, string cacheDir, TradingSessionSchedule schedule, decimal instrumentTick)
    {
        var notes = new List<string>();
        NoRaw.Clear();
        var sessions = new List<TickSession>();
        Directory.CreateDirectory(cacheDir);
        foreach (var raw in RawFiles(captureRoot, instrumentTick))
        {
            var scan = Scan(raw.Path, cacheDir);
            if (scan.Trades == 0 && scan.NotLive == 0) continue;
            if (scan.NotLive > scan.Trades / 10) { notes.Add($"{raw.CaptureId}/{Path.GetFileName(raw.Path)}: überwiegend nicht live (ATAS-Replay/Historie) – nicht verwendet."); continue; }
            var first = scan.Segments.Min(s => s.From); var last = scan.Segments.Max(s => s.To);
            foreach (var w in schedule.WindowsBetween(DateOnly.FromDateTime(first.UtcDateTime), DateOnly.FromDateTime(last.UtcDateTime)))
            {
                var touching = scan.Segments.Where(s => s.To > w.StartUtc && s.From < w.EndUtc).ToList();
                if (touching.Count == 0) continue;
                var fullIdx = touching.FindIndex(s => s.From <= w.StartUtc && s.To >= w.CloseOutUtc);
                (DateTimeOffset From, DateTimeOffset To, long Trades)? full = fullIdx >= 0 ? touching[fullIdx] : null;
                long n = touching.Sum(s => s.Trades);   // Trades der berührenden Abschnitte (Größenordnung)
                string status, use, ev;
                double warm = full is { } f0 ? (w.StartUtc - f0.From).TotalMinutes : 0;
                if (full is not null && warm >= 10)
                { status = Suitable; use = "Strategieergebnis (echte Tick-Reihenfolge)"; ev = $"lückenlos {full.Value.From:HH:mm:ss}–{full.Value.To:HH:mm:ss} UTC, Vorlauf {warm:0} min"; }
                else if (full is not null)
                { status = "teilweise"; use = "nicht gezählt"; ev = $"Session lückenlos, aber Vorlauf nur {warm:0} min (4RxV/5m brauchen ≥ 10 min)"; }
                else
                {
                    var cf = touching.Min(s => s.From > w.StartUtc ? s.From : w.StartUtc); var ct = touching.Max(s => s.To < w.EndUtc ? s.To : w.EndUtc);
                    status = "teilweise"; use = "nicht gezählt";
                    ev = $"nur {cf:HH:mm}–{ct:HH:mm} UTC von {w.StartUtc:HH:mm}–{w.EndUtc:HH:mm} UTC" + (touching.Count > 1 ? $" mit {touching.Count - 1} Datenlücke(n) > 60 s" : "");
                }
                sessions.Add(new TickSession(w.Id, w.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), w.Key, w.Label, Iso(w.StartUtc), Iso(w.EndUtc), Iso(w.CloseOutUtc),
                    raw.CaptureId, Path.GetFileName(raw.Path), status, use, ev, n, full is null ? null : Iso(full.Value.From), full is null ? null : Iso(full.Value.To), Math.Round(warm, 1),
                    raw.Charts, null));
            }
        }
        notes.AddRange(NoRaw);
        // Doppelte Aufnahmen derselben Session: genau eine zählt.
        var res = new List<TickSession>();
        foreach (var g in sessions.GroupBy(s => s.Id))
        {
            var best = g.OrderByDescending(s => s.Status == Suitable).ThenByDescending(s => s.SessionTrades).First();
            res.Add(best);
            foreach (var o in g.Where(s => !ReferenceEquals(s, best))) res.Add(o with { Status = "Doppel", Use = "nicht gezählt (gleiche Session wie " + best.CaptureId + ")", DuplicateOf = best.CaptureId });
        }
        return new TickSessionInventoryResult(Iso(DateTimeOffset.UtcNow),
            "geeignet = ATAS-Live-Mitschnitt, Rohstrom Scale 1, Empfang − Marktzeit ≤ 30 s, keine Lücke > 60 s von Sessionbeginn bis Close-Out, Vorlauf ≥ 10 min; "
            + "gruppierte Ströme (ohne Rohpreise), aus 1m-Kerzen generierte Ticks und Teilsessions zählen nicht.",
            res.OrderBy(s => s.StartUtc, StringComparer.Ordinal).ThenBy(s => s.CaptureId, StringComparer.Ordinal).ToList(), notes);
    }

    /// <summary>Rohtrades einer Aufnahme in [from, to] (streamend, nur Live-Trades, Reihenfolge der Datei, Marktzeit nie rückwärts).</summary>
    public static List<MarketTick> LoadTicks(string captureRoot, string captureId, string sourceFile, DateTimeOffset from, DateTimeOffset to, string symbol)
    {
        var path = Path.Combine(captureRoot, captureId, sourceFile);
        if (captureId.Any(c => !(char.IsLetterOrDigit(c) || c == '-')) || sourceFile.Any(c => !(char.IsLetterOrDigit(c) || c is '-' or '.'))) throw new ArgumentException("ungültige Aufnahme");
        var res = new List<MarketTick>();
        DateTimeOffset lastT = DateTimeOffset.MinValue;
        foreach (var (t, r, line) in Trades(path))
        {
            if (r is null || (r.Value - t).TotalSeconds > LiveLagSeconds) continue;
            if (t < from) continue;
            if (t > to) break;
            if (t < lastT) continue;
            lastT = t;
            using var d = JsonDocument.Parse(line);
            var e = d.RootElement;
            var side = e.TryGetProperty("d", out var dv) ? dv.GetString() : null;
            res.Add(new MarketTick
            {
                Symbol = symbol, Timestamp = t, Price = e.GetProperty("p").GetDecimal(), Volume = e.GetProperty("v").GetDecimal(),
                Aggressor = side == "Buy" ? AggressorSide.Buy : side == "Sell" ? AggressorSide.Sell : AggressorSide.Unknown,
            });
        }
        return res;
    }

    private static IEnumerable<RawFile> RawFiles(string root, decimal tick)
    {
        foreach (var id in AtasCaptureReader.List(root))
        {
            var dir = Path.Combine(root, id);
            var hellos = new List<(string Path, string? Instr, decimal? Tick, string? Type, string? Tf)>();
            foreach (var f in Directory.EnumerateFiles(dir, "source-*.ndjson"))
            {
                using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs);
                var l = sr.ReadLine();
                if (l is null || !l.StartsWith("{\"type\":\"hello\"", StringComparison.Ordinal)) continue;
                using var d = JsonDocument.Parse(l);
                var e = d.RootElement;
                string? S(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                hellos.Add((f, S("instrument"), e.TryGetProperty("tickSize", out var ts) && ts.ValueKind == JsonValueKind.Number ? ts.GetDecimal() : null, S("chartType"), S("timeFrame")));
            }
            var charts = hellos.Where(h => h.Tick is > 0).Select(h => $"{AtasCaptureReader.ViewOf(h.Type, h.Tf)} Scale {Math.Round(h.Tick!.Value / tick)}").Distinct().OrderBy(x => x).ToList();
            // Rohstrom = Trades eines Charts mit Instrument-Tickgröße (Scale 1), gleich welcher Charttyp; gruppierte Charts liefern gerundete Preise.
            var raws = hellos.Where(h => h.Instr is not null && h.Instr.StartsWith("MNQ", StringComparison.OrdinalIgnoreCase) && h.Tick == tick).ToList();
            if (raws.Count == 0 && hellos.Count > 0) { NoRaw.Add($"{id}: kein Rohstrom (Scale 1), nur gruppierte Preise ({string.Join(", ", charts)}) – nicht verwendet."); continue; }
            foreach (var h in raws) yield return new RawFile(id, h.Path, h.Instr!, charts);
        }
    }

    private static FileScan Scan(string path, string cacheDir)
    {
        var fi = new FileInfo(path);
        string stamp = $"{fi.Length}:{fi.LastWriteTimeUtc.Ticks}";
        string cache = Path.Combine(cacheDir, Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant())))[..16] + ".json");
        if (File.Exists(cache))
        {
            try { var c = JsonSerializer.Deserialize<CacheDto>(File.ReadAllText(cache)); if (c is not null && c.Stamp == stamp) return c.ToScan(); } catch (JsonException) { }
        }
        long trades = 0, notLive = 0;
        var segs = new List<(DateTimeOffset From, DateTimeOffset To, long Trades)>();
        DateTimeOffset? sFrom = null, last = null; long sN = 0;
        foreach (var (t, r, _) in Trades(path))
        {
            if (r is null || (r.Value - t).TotalSeconds > LiveLagSeconds) { notLive++; continue; }
            if (last is { } lt && t < lt) continue;
            trades++;
            if (sFrom is null) { sFrom = t; sN = 0; }
            else if ((t - last!.Value).TotalSeconds > DataGaps.SplitAfterSeconds) { segs.Add((sFrom.Value, last.Value, sN)); sFrom = t; sN = 0; }
            sN++; last = t;
        }
        if (sFrom is not null) segs.Add((sFrom.Value, last!.Value, sN));
        var scan = new FileScan(stamp, trades, notLive, segs);
        File.WriteAllText(cache, JsonSerializer.Serialize(CacheDto.From(scan)));
        return scan;
    }

    private sealed record CacheDto(string Stamp, long Trades, long NotLive, List<string[]> Segments)
    {
        public static CacheDto From(FileScan s) => new(s.Stamp, s.Trades, s.NotLive, s.Segments.Select(x => new[] { Iso(x.From), Iso(x.To), x.Trades.ToString(CultureInfo.InvariantCulture) }).ToList());
        public FileScan ToScan() => new(Stamp, Trades, NotLive, Segments.Select(x => (AtasLiveFeed.ParseTime(x[0]), AtasLiveFeed.ParseTime(x[1]), long.Parse(x[2], CultureInfo.InvariantCulture))).ToList());
    }

    /// <summary>Trade-Zeilen einer Bridge-Datei: Marktzeit, Empfangszeit, Rohzeile (andere Zeilentypen ohne JSON-Parsing übersprungen).</summary>
    private static IEnumerable<(DateTimeOffset T, DateTimeOffset? R, string Line)> Trades(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20);
        using var sr = new StreamReader(fs, Encoding.UTF8, false, 1 << 20);
        while (sr.ReadLine() is { } line)
        {
            if (!line.StartsWith("{\"type\":\"trade\"", StringComparison.Ordinal)) continue;
            if (Field(line, "\"t\":\"") is not { } ts || !DateTimeOffset.TryParse(ts, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t)) continue;
            DateTimeOffset? r = Field(line, "\"r\":\"") is { } rs && DateTimeOffset.TryParse(rs, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var rv) ? rv : null;
            yield return (t, r, line);
        }
    }

    private static string? Field(string line, string key)
    {
        int i = line.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return null;
        i += key.Length;
        int j = line.IndexOf('"', i);
        return j > i ? line[i..j] : null;
    }

    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
}
