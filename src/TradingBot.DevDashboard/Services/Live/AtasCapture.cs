using System.Globalization;
using System.Text;
using System.Text.Json;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Live;

/// <summary>
/// Referenzmitschnitt (Weg A): jede Bridge-Zeile unverändert je Quelle in artifacts/atas-capture/&lt;Start&gt;/source-&lt;n&gt;.ndjson
/// (gitignored, nur lokal). Nichts wird umgerechnet – die Auswertung liest die Rohzeilen.
/// </summary>
public sealed class AtasCaptureWriter : IDisposable
{
    private readonly string _root;
    private readonly object _lock = new();
    private readonly Dictionary<int, StreamWriter> _w = new();
    private string? _dir;

    public AtasCaptureWriter(string root) { _root = root; }
    public string? CurrentId => _dir is null ? null : Path.GetFileName(_dir);

    public void Write(int source, string line)
    {
        lock (_lock)
        {
            if (_dir is null) { _dir = Path.Combine(_root, DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)); Directory.CreateDirectory(_dir); }
            if (!_w.TryGetValue(source, out var w))
            {
                w = new StreamWriter(new FileStream(Path.Combine(_dir, $"source-{source}.ndjson"), FileMode.Append, FileAccess.Write, FileShare.Read), new UTF8Encoding(false)) { AutoFlush = false };
                _w[source] = w;
            }
            w.Write(line); w.Write('\n');
            if (line.Contains("\"type\":\"hb\"", StringComparison.Ordinal) || line.Contains("\"type\":\"bar\"", StringComparison.Ordinal)) w.Flush();
        }
    }

    public void Flush() { lock (_lock) foreach (var w in _w.Values) w.Flush(); }
    public void Dispose() { lock (_lock) { foreach (var w in _w.Values) w.Dispose(); _w.Clear(); } }
}

/// <summary>Referenzbar einer ATAS-Chartinstanz aus dem Mitschnitt (geschlossen, mit Footprint).</summary>
public sealed record CaptureBar(int AtasBar, DateTimeOffset Start, DateTimeOffset LastTime, DateTimeOffset KnownAt, bool NewSession, decimal Open, decimal High,
    decimal Low, decimal Close, decimal Volume, decimal Delta, decimal MaxDelta, decimal MinDelta, decimal Bid, decimal Ask, decimal Ticks,
    IReadOnlyDictionary<decimal, (decimal Bid, decimal Ask)> Footprint, IReadOnlyDictionary<string, string> Values);

public sealed record CaptureSource(int Source, string? ChartKey, string? Instrument, string? ChartType, string? TimeFrame, string? Bridge, string? SourceKind,
    long Lines, long SeqMissing, long Trades, long Resets, IReadOnlyList<CaptureBar> ClosedBars, string View)
{
    /// <summary>Tickgröße, wie sie der Indikator in diesem Chart sieht (Instrument-Tick × Scale des Charts).</summary>
    public decimal? TickSize { get; init; }
    /// <summary>Zwischenstände der jeweils offenen Bar (Bridge sendet sie periodisch; ohne Footprint).</summary>
    public IReadOnlyList<CaptureOpenBar> OpenBars { get; init; } = Array.Empty<CaptureOpenBar>();
    /// <summary>Empfangszeit minus Marktzeit am ersten/letzten Trade (s). ≈ 0 = Live-Mitschnitt, groß = Replay.</summary>
    public double? RecvLagFirstSec { get; init; }
    public double? RecvLagLastSec { get; init; }
    public DateTimeOffset? FirstTradeUtc { get; init; }
    public DateTimeOffset? LastTradeUtc { get; init; }
    /// <summary>Verbindungszeit der Bridge-Instanz (hello.startedUtc) – ab hier wurden Trades und Footprints dieses Charts empfangen.</summary>
    public DateTimeOffset? ConnectedUtc { get; init; }
    /// <summary>Erste/letzte historische Kerze, die die Bridge beim Verbinden mitschickte (= im ATAS-Chart geladene Kerzen; ohne Footprint).</summary>
    public DateTimeOffset? HistStartUtc { get; init; }
    public DateTimeOffset? HistEndUtc { get; init; }
    public int HistBars { get; init; }
}

/// <summary>Zwischenstand einer noch offenen ATAS-Bar (was ATAS zu diesem Zeitpunkt zeigte).</summary>
public sealed record CaptureOpenBar(int AtasBar, DateTimeOffset Start, DateTimeOffset LastTime, decimal Open, decimal High, decimal Low, decimal Close,
    decimal Volume, decimal Delta);

/// <summary>Prüfung des Rohdatenstroms (vor jedem Barbau).</summary>
public sealed record CaptureStreamCheck(int MarketSource, long Trades, long SeqMissing, long OutOfOrder, long UnknownAggressor, long SameTimestampGroups,
    long MaxSameTimestamp, string TimeResolution, IReadOnlyList<string> OtherSourcesTradeCounts, IReadOnlyList<string> Notes)
{
    /// <summary>Quellen mit identischem Tradestrom (Zeit, Preis, Volumen, Seite) – je Gruppe ein Strom.</summary>
    public IReadOnlyList<IReadOnlyList<int>> StreamGroups { get; init; } = Array.Empty<IReadOnlyList<int>>();
}

public sealed record AtasCapture(string Id, string Dir, IReadOnlyList<CaptureSource> Sources, CaptureStreamCheck Stream, IReadOnlyList<MarketTick> Ticks,
    DateTimeOffset? FirstTrade, DateTimeOffset? LastTrade);

public static class AtasCaptureReader
{
    public static IReadOnlyList<string> List(string root) => !Directory.Exists(root) ? Array.Empty<string>()
        : Directory.EnumerateDirectories(root).Select(Path.GetFileName).OfType<string>().OrderByDescending(x => x, StringComparer.Ordinal).ToList();

    /// <summary>Ansichtsname im Bot zu einer ATAS-Chartinstanz (Charttyp/Zeitrahmen aus hello).</summary>
    public static string ViewOf(string? chartType, string? timeFrame)
    {
        string ct = (chartType ?? "").ToLowerInvariant(), tf = (timeFrame ?? "").ToLowerInvariant();
        if (ct.Contains("range")) return "rangeXV";
        bool Has(string d) => System.Text.RegularExpressions.Regex.IsMatch(tf, $"(^|\\D){d}(\\D|$)");
        return Has("5") ? "5m" : Has("1") ? "1m" : "?";
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Stamp, AtasCapture Cap)> Cache = new();

    /// <summary>Lädt einen Mitschnitt (zwischengespeichert, solange sich die Dateien nicht ändern).</summary>
    public static AtasCapture Load(string root, string id, string symbol, int? marketSource = null)
    {
        var dir = Path.Combine(root, id);
        if (!Directory.Exists(dir)) throw new DirectoryNotFoundException($"Mitschnitt {id} nicht gefunden.");
        var files = Directory.EnumerateFiles(dir, "source-*.ndjson").Select(f => new FileInfo(f)).ToList();
        string stamp = string.Join("|", files.Select(f => $"{f.Name}:{f.Length}:{f.LastWriteTimeUtc.Ticks}")) + "|" + symbol + "|" + marketSource;
        if (Cache.TryGetValue(dir + "|" + marketSource, out var c) && c.Stamp == stamp) return c.Cap;
        var cap = LoadUncached(dir, id, symbol, marketSource);
        Cache[dir + "|" + marketSource] = (stamp, cap);
        return cap;
    }

    private static AtasCapture LoadUncached(string dir, string id, string symbol, int? marketSourceOverride)
    {
        var sources = new List<CaptureSource>();
        var tradesBySource = new Dictionary<int, List<(long Seq, MarketTick T)>>();
        var firstHelloOrder = new List<(int Src, string Instr)>();
        foreach (var f in Directory.EnumerateFiles(dir, "source-*.ndjson").OrderBy(x => x, StringComparer.Ordinal))
        {
            int src = int.Parse(Path.GetFileNameWithoutExtension(f)["source-".Length..], CultureInfo.InvariantCulture);
            string? key = null, instr = null, ct = null, tf = null, bridge = null, kind = null;
            decimal? tickSize = null; double? lagFirst = null, lagLast = null;
            DateTimeOffset? connected = null, histStart = null, histEnd = null; int histBars = 0;
            var openBars = new List<CaptureOpenBar>();
            long lines = 0, lastSeq = -1, missing = 0, resets = 0;
            var trades = new List<(long, MarketTick)>();
            var bars = new Dictionary<int, CaptureBar>();
            var vals = new Dictionary<int, Dictionary<string, string>>();
            using var sr = new StreamReader(f);
            long drops = 0; long? dropsAtFirstHb = null;
            while (sr.ReadLine() is { } line)
            {
                lines++;
                // Markttiefe/BBO/kumulierte Trades werden für den Abgleich nicht gebraucht: ohne JSON-Parsing überspringen.
                if (line.StartsWith("{\"type\":\"dom", StringComparison.Ordinal) || line.StartsWith("{\"type\":\"bbo", StringComparison.Ordinal)
                    || line.StartsWith("{\"type\":\"cum", StringComparison.Ordinal)) continue;
                JsonElement e;
                try { using var d = JsonDocument.Parse(line); e = d.RootElement.Clone(); } catch (JsonException) { continue; }
                string type = S(e, "type") ?? "";
                long seq = L(e, "seq");
                // seq wird VOR dem Einreihen vergeben (Trades und Kerzen auf verschiedenen ATAS-Threads) -> Lücken in der Dateireihenfolge
                // sind kein Verlust. Maßgeblich sind die Drop-Zähler der Bridge im Heartbeat.
                if (type == "hb" && e.TryGetProperty("drops", out var dr) && dr.ValueKind == JsonValueKind.Object)
                { long sum = 0; foreach (var p in dr.EnumerateObject()) if (p.Value.TryGetInt64(out var n)) sum += n; drops = sum; dropsAtFirstHb ??= sum; }
                switch (type)
                {
                    case "hello":
                        if (connected is null && S(e, "startedUtc") is { } su) connected = AtasLiveFeed.ParseTime(su);
                        key = S(e, "chartKey"); instr = S(e, "instrument"); ct = S(e, "chartType"); tf = S(e, "timeFrame"); bridge = S(e, "bridge"); kind = S(e, "source"); tickSize = D(e, "tickSize"); lastSeq = -1;
                        if (instr is not null && firstHelloOrder.All(x => x.Src != src)) firstHelloOrder.Add((src, instr));
                        break;
                    case "reset": resets++; break;
                    case "trade":
                        if (S(e, "r") is { } rs && S(e, "t") is { } tsx
                            && DateTimeOffset.TryParse(rs, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var rv)
                            && DateTimeOffset.TryParse(tsx, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var tv))
                        {
                            double lag = (rv - tv).TotalSeconds;   // Empfang − Marktzeit (nur Herkunftsbeleg, keine Rechenbasis)
                            lagFirst ??= lag; lagLast = lag;
                        }
                        trades.Add((seq, new MarketTick
                        {
                            Symbol = symbol, Timestamp = AtasLiveFeed.ParseTime(S(e, "t") ?? ""), Price = D(e, "p") ?? 0, Volume = D(e, "v") ?? 0,
                            Aggressor = S(e, "d") switch { "Buy" => AggressorSide.Buy, "Sell" => AggressorSide.Sell, _ => AggressorSide.Unknown }
                        }));
                        break;
                    case "bar":
                        if (e.TryGetProperty("hist", out var hh) && hh.ValueKind == JsonValueKind.True && S(e, "t") is { } ht)
                        { var t0 = AtasLiveFeed.ParseTime(ht); histBars++; if (histStart is null || t0 < histStart) histStart = t0; if (histEnd is null || t0 > histEnd) histEnd = t0; }
                        if (e.TryGetProperty("closed", out var c) && c.ValueKind == JsonValueKind.True && !(e.TryGetProperty("hist", out var h) && h.ValueKind == JsonValueKind.True))
                        {
                            var fp = new SortedDictionary<decimal, (decimal, decimal)>();
                            if (e.TryGetProperty("fp", out var fa) && fa.ValueKind == JsonValueKind.Array)
                                foreach (var l in fa.EnumerateArray()) fp[D(l, "p") ?? 0] = (D(l, "b") ?? 0, D(l, "a") ?? 0);
                            int bi = (int)L(e, "bar");
                            bars[bi] = new CaptureBar(bi, AtasLiveFeed.ParseTime(S(e, "t") ?? ""), AtasLiveFeed.ParseTime(S(e, "tLast") ?? ""),
                                AtasLiveFeed.ParseTime(S(e, "tm") ?? S(e, "tLast") ?? ""), e.TryGetProperty("ns", out var ns) && ns.ValueKind == JsonValueKind.True,
                                D(e, "o") ?? 0, D(e, "h") ?? 0, D(e, "l") ?? 0, D(e, "c") ?? 0, D(e, "v") ?? 0, D(e, "delta") ?? 0, D(e, "maxDelta") ?? 0,
                                D(e, "minDelta") ?? 0, D(e, "bid") ?? 0, D(e, "ask") ?? 0, D(e, "ticks") ?? 0, fp, new Dictionary<string, string>());
                        }
                        else if (e.TryGetProperty("closed", out var c2) && c2.ValueKind == JsonValueKind.False && !(e.TryGetProperty("hist", out var h2) && h2.ValueKind == JsonValueKind.True))
                            openBars.Add(new CaptureOpenBar((int)L(e, "bar"), AtasLiveFeed.ParseTime(S(e, "t") ?? ""), AtasLiveFeed.ParseTime(S(e, "tLast") ?? ""),
                                D(e, "o") ?? 0, D(e, "h") ?? 0, D(e, "l") ?? 0, D(e, "c") ?? 0, D(e, "v") ?? 0, D(e, "delta") ?? 0));
                        break;
                    case "chartvals":
                        if (e.TryGetProperty("closed", out var cc) && cc.ValueKind == JsonValueKind.True && e.TryGetProperty("inst", out var inst) && inst.ValueKind == JsonValueKind.Array)
                        {
                            var dv = new Dictionary<string, string>();
                            foreach (var x in inst.EnumerateArray())
                            {
                                string iid = S(x, "id") ?? "?";
                                if (x.TryGetProperty("v", out var v) && v.ValueKind == JsonValueKind.Object)
                                    foreach (var p in v.EnumerateObject()) dv[$"{iid}.{p.Name}"] = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString()! : p.Value.GetRawText();
                            }
                            vals[(int)L(e, "bar")] = dv;
                        }
                        break;
                }
            }
            var closed = bars.Values.OrderBy(b => b.AtasBar).Select(b => vals.TryGetValue(b.AtasBar, out var dv) ? b with { Values = dv } : b).ToList();
            tradesBySource[src] = trades;
            // Drops, die schon beim ersten Heartbeat gezählt waren, liegen vor dem ersten gesendeten Trade (Verbindungsaufbau) – kein Loch im Strom.
            missing = drops - (dropsAtFirstHb ?? 0);
            sources.Add(new CaptureSource(src, key, instr, ct, tf, bridge, kind, lines, missing, trades.Count, resets, closed, ViewOf(ct, tf))
                { TickSize = tickSize, OpenBars = openBars, RecvLagFirstSec = lagFirst, RecvLagLastSec = lagLast,
                  FirstTradeUtc = trades.Count > 0 ? trades.Min(x => x.Item2.Timestamp) : null, LastTradeUtc = trades.Count > 0 ? trades.Max(x => x.Item2.Timestamp) : null,
                  ConnectedUtc = connected, HistStartUtc = histStart, HistEndUtc = histEnd, HistBars = histBars });
        }
        // Marktquelle: erste Quelle mit hello (wie im Live-Empfang); jeder Trade genau einmal aus dieser Quelle.
        int market = marketSourceOverride is { } ov && tradesBySource.ContainsKey(ov) ? ov : firstHelloOrder.FirstOrDefault().Src;
        var notes = new List<string>();
        var mt = tradesBySource.GetValueOrDefault(market) ?? new();
        long ooo = 0, unknown = 0, sameGroups = 0, maxGroup = 0, run = 1;
        bool subMs = false, subS = false;
        for (int i = 0; i < mt.Count; i++)
        {
            var t = mt[i].T;
            if (t.Aggressor == AggressorSide.Unknown) unknown++;
            if (t.Timestamp.Ticks % TimeSpan.TicksPerMillisecond != 0) subMs = true;
            if (t.Timestamp.Ticks % TimeSpan.TicksPerSecond != 0) subS = true;
            if (i == 0) continue;
            var prev = mt[i - 1].T.Timestamp;
            if (t.Timestamp < prev) ooo++;
            if (t.Timestamp == prev) { run++; if (run == 2) sameGroups++; maxGroup = Math.Max(maxGroup, run); } else run = 1;
        }
        // Vergleich je Quelle mit der Marktquelle: Zeit/Volumen/Seite und getrennt der Preis (ATAS-Replay erzeugt Preise je Chart).
        var others = new List<string>();
        foreach (var s in sources.Where(s => s.Source != market))
        {
            var o = tradesBySource[s.Source];
            int n = Math.Min(o.Count, mt.Count), sameTvs = 0, samePrice = 0;
            var diffs = new Dictionary<decimal, int>();
            for (int i = 0; i < n; i++)
            {
                var x = o[i].T; var m = mt[i].T;
                if (x.Timestamp == m.Timestamp && x.Volume == m.Volume && x.Aggressor == m.Aggressor) sameTvs++;
                if (x.Price == m.Price) samePrice++; else diffs[x.Price - m.Price] = diffs.GetValueOrDefault(x.Price - m.Price) + 1;
            }
            others.Add($"Quelle {s.Source} ({s.ChartKey}): {s.Trades} Trades; Zeit/Volumen/Seite gleich {sameTvs}/{n}; Preis gleich {samePrice}/{n}"
                + (diffs.Count > 0 ? $" (Preisdifferenzen: {string.Join(", ", diffs.OrderByDescending(d => d.Value).Take(4).Select(d => $"{d.Key:+0.##;-0.##} ×{d.Value}"))})" : ""));
        }
        static string Hash(List<(long Seq, MarketTick T)> l)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            var sb = new StringBuilder();
            foreach (var (_, t) in l) sb.Append(t.Timestamp.UtcTicks).Append('|').Append(t.Price).Append('|').Append(t.Volume).Append('|').Append((int)t.Aggressor).Append(';');
            return Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString())));
        }
        var groups = tradesBySource.Where(kv => kv.Value.Count > 0).GroupBy(kv => Hash(kv.Value)).Select(g => (IReadOnlyList<int>)g.Select(kv => kv.Key).OrderBy(x => x).ToList()).ToList();
        var src0 = sources.FirstOrDefault(s => s.Source == market);
        if (src0 is null) notes.Add("Keine Quelle mit hello im Mitschnitt.");
        if (sources.Any(s => s.Resets > 0)) notes.Add("ATAS hat neu gerechnet (reset) – Rücksprung/Neustart im Replay; Abschnitte getrennt prüfen.");
        if (groups.Count > 1) notes.Add($"Die Charts erhielten {groups.Count} verschiedene Tradeströme ({string.Join(" | ", groups.Select(g => string.Join("+", g.Select(x => sources.First(s => s.Source == x).ChartKey))))}) – im ATAS-Replay erzeugte Preise je Chart; geprüft wird je Strom getrennt.");
        var check = new CaptureStreamCheck(market, mt.Count, src0?.SeqMissing ?? 0, ooo, unknown, sameGroups, maxGroup,
            subMs ? "unter 1 ms" : subS ? "Millisekunden" : "Sekunden", others, notes) { StreamGroups = groups };
        var ticks = mt.Select(x => x.T).ToList();   // Reihenfolge = Empfangsreihenfolge (Datei) = Sendereihenfolge der Bridge
        return new AtasCapture(id, dir, sources, check, ticks, ticks.FirstOrDefault()?.Timestamp, ticks.LastOrDefault()?.Timestamp);
    }

    private static string? S(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static long L(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;
    private static decimal? D(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : null;
}
