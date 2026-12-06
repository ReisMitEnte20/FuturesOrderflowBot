using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;

namespace TradingBot.DevDashboard.Services.Research;

// Fehlausbruch – „Orderflow am 1m-Schluss“ auf den 448 Session-Tagen (Regel vorab: docs/ORDERFLOW_1M_VARIANTS.md).
// Gleiche Engine, Kosten, Ausstiege wie Strategiesuche V2; Orderflow nur aus belegten 1m-Footprints. Nur Simulation, keine Orders.

public sealed record OfVariantDef(string Id, string Level, string Filter, string Label, CandleLevelMode LevelMode, CandleOrderflowFilter Filters);

public sealed record OfTrade(int Index, int CandidateId, string Session, string Day, string Side, string EntryUtc, decimal Entry, string ExitUtc, decimal Exit,
    decimal Stop, decimal Target, decimal Net, string ExitReason, bool Ambiguous);

public sealed record OfOutcomeCounts(int Candidates, int Confirmed, int Rejected, int DataMissing, int PositionOpen, int CloseOut, int Executed);

public sealed record OfCell(string Session, decimal SlippageTicks, SearchFigures Figures, OfOutcomeCounts Outcomes, IReadOnlyList<OfTrade> Trades);

public sealed record OfVariantResult(OfVariantDef Def, IReadOnlyList<OfCell> Cells, IReadOnlyDictionary<int, string> OutcomeByCandidate);

/// <summary>Vergleich Filter gegen die Preisregel desselben Levels auf denselben Kandidaten (1 Tick Slippage).</summary>
public sealed record OfComparison(string VariantId, string BaseId, string Session, decimal NetDiff, int BaseTrades, int FilterTrades,
    int AvoidedLosses, decimal AvoidedLossNet, int MissedWins, decimal MissedWinNet, int Unknown, decimal UnknownBaseNet, int ExtraTrades, decimal ExtraNet,
    IReadOnlyList<int> AvoidedLossIds, IReadOnlyList<int> MissedWinIds, IReadOnlyList<int> UnknownIds, IReadOnlyList<int> ExtraIds);

public sealed record OfLevelCandidates(string Level, IReadOnlyList<CandleOrderflowCandidate> Candidates, int OpeningRangeIncomplete, int SkippedBothDirections);

public sealed record OfRunResult(string RunId, string CreatedUtc, string RulesDoc, string InventoryDoc, string DataNote, int Sessions, int London, int NewYork,
    decimal FeePerSide, decimal BaseSlippage, decimal RMultiple, IReadOnlyList<OfVariantResult> Variants, IReadOnlyList<OfLevelCandidates> Levels,
    IReadOnlyList<OfComparison> Comparisons, IReadOnlyList<string> Control, IReadOnlyList<string> Notes, string? DataSet = null);

public sealed record OfRunSummary(string RunId, string CreatedUtc, int Sessions, IReadOnlyList<OfVariantSummary> Variants, string? DataSet = null, string? Period = null);

/// <summary>Anderer Kerzenbestand für denselben, unveränderten Regelsatz (z. B. ungenutzte Tage). Ohne Footprint: Filter „Daten fehlen“.</summary>
public sealed record OfDataSet(string Id, string CandleDir, string Label, string DataNote, string RulesDoc, IReadOnlyList<string> Notes);
public sealed record OfVariantSummary(string Id, string Label, int Trades, decimal Net);

public sealed class OrderflowVariantService
{
    public const decimal RMultiple = 2m;
    private readonly BacktestApiService _bt;
    private readonly TradingSessionSchedule _plan;
    private readonly string _candleDir, _footprintDir, _outDir, _searchDir;
    private readonly decimal _scale1m;
    private readonly SemaphoreSlim _one = new(1, 1);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public OrderflowVariantService(BacktestApiService bt, TradingSessionSchedule plan, string candleDir, string footprintDir, string outDir, string searchDir, int scale1m)
    {
        _bt = bt; _plan = plan; _candleDir = candleDir; _footprintDir = footprintDir; _outDir = outDir; _searchDir = searchDir; _scale1m = scale1m > 0 ? scale1m : 4;
    }

    public static IReadOnlyList<OfVariantDef> Catalog { get; } = Build();

    private static IReadOnlyList<OfVariantDef> Build()
    {
        var list = new List<OfVariantDef>();
        foreach (var (lk, lm) in new[] { ("l5", CandleLevelMode.LastFiveMinute), ("or15", CandleLevelMode.OpeningRange15) })
            foreach (var (fk, f) in new[] { ("preis", CandleOrderflowFilter.None), ("delta", CandleOrderflowFilter.Delta), ("hvn", CandleOrderflowFilter.Hvn),
                         ("ha", CandleOrderflowFilter.HeavyAbsorption), ("kombi", CandleOrderflowFilter.All) })
                list.Add(new OfVariantDef($"{lk}-{fk}", OrderflowFailedBreakoutCandleStrategy.LevelLabel(lm), OrderflowFailedBreakoutCandleStrategy.FilterLabel(f),
                    $"{OrderflowFailedBreakoutCandleStrategy.LevelLabel(lm)} · {OrderflowFailedBreakoutCandleStrategy.FilterLabel(f)}", lm, f));
        return list;
    }

    // ---- Footprints je Session (eine Datei je Session-Tag; immer nur eine Session im Speicher) ----
    private sealed class FootprintCache
    {
        private readonly string _dir; private string? _key; private Dictionary<DateTimeOffset, MinuteFootprint> _map = new();
        public FootprintCache(string dir) { _dir = dir; }
        public MinuteFootprint? Get(string session, DateTimeOffset t)
        {
            string key = $"{session}_{t.UtcDateTime:yyyy-MM-dd}";
            if (key != _key) { _key = key; _map = Load(Path.Combine(_dir, key + ".json.gz")); }
            return _map.GetValueOrDefault(t);
        }
    }

    internal static Dictionary<DateTimeOffset, MinuteFootprint> Load(string path)
    {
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

    public async Task<OfRunResult> RunAsync(CancellationToken ct = default, OfDataSet? dataSet = null)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein Orderflow-Variantenlauf.");
        try { return await Task.Run(() => RunCore(ct, dataSet), ct); }
        finally { _one.Release(); }
    }

    private async Task<OfRunResult> RunCore(CancellationToken ct, OfDataSet? ds)
    {
        string candleDir = ds?.CandleDir ?? _candleDir;
        var (instrument, fee, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal feeSide = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
        decimal grid = instrument.TickSize * _scale1m;
        var engine = new OhlcBacktestEngine();
        var candlesBy = new Dictionary<string, List<TradingBot.Domain.Models.Candle>>();
        foreach (var s in new[] { "London", "NewYork" })
            candlesBy[s] = new OhlcCsvImporter().ImportFile(Path.Combine(candleDir, $"MNQ_1m_{s}.csv"), instrument.Symbol, 1).Candles.ToList();
        int days(string s) => candlesBy[s].Select(c => c.OpenTime.UtcDateTime.Date).Distinct().Count();

        var variants = new List<OfVariantResult>();
        var levels = new Dictionary<string, (List<CandleOrderflowCandidate> List, int OrInc, int Both)>();
        foreach (var def in Catalog)
        {
            var cells = new List<OfCell>();
            var outcome = new Dictionary<int, string>();
            foreach (var slip in new[] { fee.EstimatedSlippageTicks, fee.EstimatedSlippageTicks + 1 })
            {
                var allCands = new List<CandleOrderflowCandidate>();
                var cellsBySession = new List<OfCell>();
                foreach (var session in new[] { "London", "NewYork" })
                {
                    ct.ThrowIfCancellationRequested();
                    var cache = new FootprintCache(_footprintDir);
                    var strat = new OrderflowFailedBreakoutCandleStrategy(_plan, RMultiple, def.LevelMode, def.Filters, t => cache.Get(session, t), grid);
                    strat.WithExecution(instrument.TickSize, slip);
                    var res = engine.Run(candlesBy[session], strat, instrument, fee, new OhlcBacktestConfig
                    {
                        Quantity = 1, InitialBalance = 10_000m, SlippageTicksOverride = slip, ApplyFees = true, ExcludePartialEdges = false,
                        StopLossTicks = 1, TakeProfitTicks = 1,
                    }, $"Collections-1m {session} + Original-1m-Footprint", 1);
                    // Kandidaten-Ids sessionübergreifend eindeutig: London 1…, New York 100000…
                    int offset = session == "London" ? 0 : 100_000;
                    var byEntry = strat.Candidates.Where(c => c.Outcome == "bestätigt").ToDictionary(c => c.DecidedAt);
                    var trades = new List<OfTrade>();
                    foreach (var (t, i) in res.Trades.Select((t, i) => (t, i)))
                    {
                        int cid = byEntry.TryGetValue(t.EntryTime, out var k) ? k.Id + offset : -1;
                        if (k is not null) k.Outcome = "ausgeführt";
                        trades.Add(new OfTrade(i, cid, session, t.EntryTime.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), t.Side.ToString(),
                            Iso(t.EntryTime), t.EntryPrice, Iso(t.ExitTime), t.ExitPrice, t.StopLossPrice, t.TakeProfitPrice, t.NetPnL, t.ExitReason.ToString(), t.Ambiguous));
                    }
                    var cands = strat.Candidates;
                    cellsBySession.Add(new OfCell(session, slip, StrategySearchService.Figures(trades.Select(ToSearch).ToList(), days(session), 0), Count(cands), trades));
                    if (slip == fee.EstimatedSlippageTicks)
                    {
                        foreach (var c in cands) outcome[c.Id + offset] = c.Outcome;
                        if (def.Filters == CandleOrderflowFilter.All)
                        {
                            // Kandidaten (identisch in allen Varianten eines Levels) einmal je Level speichern, ohne variantenabhängigen Schlussschritt.
                            var lst = levels.TryGetValue(def.Level, out var e) ? e.List : new List<CandleOrderflowCandidate>();
                            foreach (var c in cands)
                            {
                                c.Steps.RemoveAll(x => x.Kind is "Kein Einstieg" or "Verworfen" or "Daten fehlen" or "Signal");
                                lst.Add(Rebase(c, offset));
                            }
                            levels[def.Level] = (lst, (e.OrInc) + strat.OpeningRangeIncomplete, e.Both + strat.SkippedBothDirections);
                        }
                    }
                }
                var both = cellsBySession.SelectMany(c => c.Trades).ToList();
                cells.AddRange(cellsBySession);
                cells.Add(new OfCell("Beide", slip, StrategySearchService.Figures(both.Select(ToSearch).ToList(), days("London") + days("NewYork"), 0),
                    Sum(cellsBySession.Select(c => c.Outcomes)), both));
            }
            variants.Add(new OfVariantResult(def, cells, outcome));
        }

        // ---- Vergleich jedes Filters gegen die Preisregel desselben Levels (1 Tick) ----
        var comps = new List<OfComparison>();
        decimal bs = fee.EstimatedSlippageTicks;
        foreach (var v in variants.Where(v => v.Def.Filters != CandleOrderflowFilter.None))
        {
            var b = variants.Single(x => x.Def.LevelMode == v.Def.LevelMode && x.Def.Filters == CandleOrderflowFilter.None);
            foreach (var session in new[] { "London", "NewYork", "Beide" })
            {
                var bt = b.Cells.Single(c => c.Session == session && c.SlippageTicks == bs).Trades.Where(t => t.CandidateId >= 0).ToDictionary(t => t.CandidateId);
                var ft = v.Cells.Single(c => c.Session == session && c.SlippageTicks == bs).Trades.Where(t => t.CandidateId >= 0).ToDictionary(t => t.CandidateId);
                var rejected = bt.Values.Where(t => !ft.ContainsKey(t.CandidateId) && v.OutcomeByCandidate.GetValueOrDefault(t.CandidateId) == "verworfen").ToList();
                var unknown = bt.Values.Where(t => !ft.ContainsKey(t.CandidateId) && v.OutcomeByCandidate.GetValueOrDefault(t.CandidateId) == "daten-fehlen").ToList();
                var extra = ft.Values.Where(t => !bt.ContainsKey(t.CandidateId)).ToList();
                var avoided = rejected.Where(t => t.Net < 0).ToList(); var missed = rejected.Where(t => t.Net > 0).ToList();
                comps.Add(new OfComparison(v.Def.Id, b.Def.Id, session, ft.Values.Sum(t => t.Net) - bt.Values.Sum(t => t.Net), bt.Count, ft.Count,
                    avoided.Count, avoided.Sum(t => t.Net), missed.Count, missed.Sum(t => t.Net), unknown.Count, unknown.Sum(t => t.Net), extra.Count, extra.Sum(t => t.Net),
                    avoided.Select(t => t.CandidateId).ToList(), missed.Select(t => t.CandidateId).ToList(), unknown.Select(t => t.CandidateId).ToList(), extra.Select(t => t.CandidateId).ToList()));
            }
        }

        // Kontrolle gegen V2 nur auf denselben 448 Tagen sinnvoll.
        var control = ds is null ? Control(variants.Single(v => v.Def.Id == "l5-preis"), bs) : new List<string> { $"entfällt: andere Tage als V2 ({ds.Label})" };
        var res2 = new OfRunResult($"ofv-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}{(ds is null ? "" : "-" + ds.Id)}", Iso(DateTimeOffset.UtcNow), ds?.RulesDoc ?? "docs/ORDERFLOW_1M_VARIANTS.md", "docs/SESSION_DATA_INVENTORY.md",
            ds?.DataNote ?? "1m-OHLC und Original-1m-Footprint (Bid/Ask je Preis) aus CandlesAndGeneratedBestPrices; Entscheidung am 1m-Schluss, Einstieg Open der nächsten 1m-Kerze. Kein Max-/Min-Delta, kein 4RxV.",
            days("London") + days("NewYork"), days("London"), days("NewYork"), feeSide, bs, RMultiple, variants,
            levels.Select(kv => new OfLevelCandidates(kv.Key, kv.Value.List, kv.Value.OrInc, kv.Value.Both)).ToList(), comps, control,
            ds?.Notes ?? new[]
            {
                "Jan.–Nov. ist kein unabhängiger Schlusszeitraum (Sept.–Nov. in V2 bereits geöffnet).",
                "HVN: „nicht erfüllt“ ist mit Sessiondaten nie belegbar (2 530 1m-Kerzen nötig) → nur „erfüllt“ oder „nicht auswertbar“.",
                "Heavy Absorption: Zustand am 1m-Schluss; erst ab der 100. 1m-Kerze der Session auswertbar.",
                "Stop vor Ziel, wenn eine Kerze beide berührt (konservativ, wie V2).",
            }, ds?.Label);
        Directory.CreateDirectory(_outDir);
        await using (var f = File.Create(Path.Combine(_outDir, res2.RunId + ".json")))
            await JsonSerializer.SerializeAsync(f, res2, Json, ct);
        _cache = null;
        return res2;
    }

    /// <summary>Kontrolle: 5m-Level + Preisregel muss die gespeicherte V2-Zelle „A Fehlausbruch · Ziel 2R“ treffen (gleiche Trades, gleiches Netto).</summary>
    private List<string> Control(OfVariantResult basis, decimal slip)
    {
        var res = new List<string>();
        var file = Directory.Exists(_searchDir) ? Directory.GetFiles(_searchDir, "search-*.json").OrderByDescending(x => x).FirstOrDefault() : null;
        if (file is null) { res.Add("Kontrolle nicht möglich: kein gespeicherter V2-Lauf."); return res; }
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        foreach (var session in new[] { "London", "NewYork" })
        {
            var cells = doc.RootElement.GetProperty("Cells").EnumerateArray()
                .Where(c => c.GetProperty("ConfigId").GetString() == "kerzen-a-fehlausbruch-2r" && c.GetProperty("Session").GetString() == session && c.GetProperty("SlippageTicks").GetDecimal() == slip).ToList();
            int n = cells.Sum(c => c.GetProperty("Figures").GetProperty("Trades").GetInt32());
            decimal net = cells.Sum(c => c.GetProperty("Figures").GetProperty("Net").GetDecimal());
            var mine = basis.Cells.Single(c => c.Session == session && c.SlippageTicks == slip).Figures;
            bool ok = n == mine.Trades && net == mine.Net;
            res.Add($"{session}: V2 A-2R {n} Trades / {net.ToString("0.00", CultureInfo.InvariantCulture)} USD – hier {mine.Trades} / {mine.Net.ToString("0.00", CultureInfo.InvariantCulture)} → {(ok ? "identisch" : "ABWEICHUNG")} ({Path.GetFileName(file)})");
        }
        return res;
    }

    private static CandleOrderflowCandidate Rebase(CandleOrderflowCandidate c, int offset)
    {
        if (offset == 0) return c;
        var n = new CandleOrderflowCandidate
        {
            Id = c.Id + offset, SessionId = c.SessionId, Session = c.Session, Day = c.Day, Direction = c.Direction, LevelKind = c.LevelKind, Level = c.Level,
            LevelFrom = c.LevelFrom, LevelKnownAt = c.LevelKnownAt, SignalBarOpen = c.SignalBarOpen, DecidedAt = c.DecidedAt, BarOpen = c.BarOpen, BarHigh = c.BarHigh,
            BarLow = c.BarLow, BarClose = c.BarClose, Stop = c.Stop, SessionBars = c.SessionBars, DeltaResult = c.DeltaResult, Delta = c.Delta, HvnResult = c.HvnResult,
            HvnPriceRow = c.HvnPriceRow, HvnZoneLow = c.HvnZoneLow, HvnZoneHigh = c.HvnZoneHigh, HaResult = c.HaResult, HaThreshold = c.HaThreshold, HaPrice = c.HaPrice,
            HaValue = c.HaValue, Outcome = c.Outcome, OutcomeText = c.OutcomeText,
        };
        n.Steps.AddRange(c.Steps);
        return n;
    }

    private static OfOutcomeCounts Count(IReadOnlyList<CandleOrderflowCandidate> c) => new(c.Count,
        c.Count(x => x.Outcome is "bestätigt" or "ausgeführt"), c.Count(x => x.Outcome == "verworfen"), c.Count(x => x.Outcome == "daten-fehlen"),
        c.Count(x => x.Outcome == "position-offen"), c.Count(x => x.Outcome == "close-out"), c.Count(x => x.Outcome == "ausgeführt"));

    private static OfOutcomeCounts Sum(IEnumerable<OfOutcomeCounts> xs) => xs.Aggregate(new OfOutcomeCounts(0, 0, 0, 0, 0, 0, 0), (a, b) =>
        new(a.Candidates + b.Candidates, a.Confirmed + b.Confirmed, a.Rejected + b.Rejected, a.DataMissing + b.DataMissing, a.PositionOpen + b.PositionOpen, a.CloseOut + b.CloseOut, a.Executed + b.Executed));

    private static SearchTrade ToSearch(OfTrade t) => new(t.Index, t.Day, t.Side, t.EntryUtc, t.Entry, t.ExitUtc, t.Exit, t.Stop, t.Target, t.Net, t.ExitReason, t.Ambiguous);

    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    // ---- Lesen ----
    private (string Id, OfRunResult Run)? _cache;

    public IReadOnlyList<OfRunSummary> List()
    {
        if (!Directory.Exists(_outDir)) return Array.Empty<OfRunSummary>();
        return Directory.GetFiles(_outDir, "ofv-*.json").OrderByDescending(x => x).Select(f => Get(Path.GetFileNameWithoutExtension(f)))
            .Where(r => r is not null).Select(r => new OfRunSummary(r!.RunId, r.CreatedUtc, r.Sessions,
                r.Variants.Select(v => v.Cells.Single(c => c.Session == "Beide" && c.SlippageTicks == r.BaseSlippage) is var c ? new OfVariantSummary(v.Def.Id, v.Def.Label, c.Figures.Trades, c.Figures.Net) : null!).ToList(),
                r.DataSet, Period(r)))
            .ToList();
    }

    /// <summary>Zeitraum aus den Tagen der Kandidaten (erster–letzter Session-Tag).</summary>
    private static string? Period(OfRunResult r)
    {
        var days = r.Levels.SelectMany(l => l.Candidates).Select(c => c.Day).Distinct().OrderBy(d => d).ToList();
        if (days.Count == 0) return null;
        static string De(string d) => $"{d[8..10]}.{d[5..7]}.{d[..4]}";
        return days.Count == 1 ? De(days[0]) : $"{De(days[0])} – {De(days[^1])}";
    }

    public OfRunResult? Get(string id)
    {
        if (id.Any(ch => !(char.IsLetterOrDigit(ch) || ch == '-'))) return null;
        if (_cache is { } c && c.Id == id) return c.Run;
        var p = Path.Combine(_outDir, id + ".json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        var r = JsonSerializer.Deserialize<OfRunResult>(fs, Json);
        if (r is not null) _cache = (id, r);
        return r;
    }

    /// <summary>Kopfdaten und Kennzahlen ohne Trades/Kandidaten (für die Ergebnisansicht).</summary>
    public object? View(string id)
    {
        var r = Get(id);
        if (r is null) return null;
        return new
        {
            r.RunId, r.CreatedUtc, r.RulesDoc, r.InventoryDoc, r.DataNote, r.Sessions, r.London, r.NewYork, r.FeePerSide, r.BaseSlippage, r.RMultiple, r.Control, r.Notes, r.DataSet,
            Variants = r.Variants.Select(v => new { v.Def.Id, v.Def.Level, v.Def.Filter, v.Def.Label, Cells = v.Cells.Select(c => new { c.Session, c.SlippageTicks, c.Figures, c.Outcomes }) }),
            Comparisons = r.Comparisons.Select(c => c with { AvoidedLossIds = Array.Empty<int>(), MissedWinIds = Array.Empty<int>(), UnknownIds = Array.Empty<int>(), ExtraIds = Array.Empty<int>() }),
            Levels = r.Levels.Select(l => new { l.Level, Candidates = l.Candidates.Count, l.OpeningRangeIncomplete, l.SkippedBothDirections }),
        };
    }

    /// <summary>Journal: Trades einer Variante/Session (optional nur bestimmte Kandidaten aus einem Vergleich).</summary>
    public object? Journal(string id, string variant, string session, decimal? slippage, string? group)
    {
        var r = Get(id);
        var v = r?.Variants.FirstOrDefault(x => x.Def.Id == variant);
        if (r is null || v is null) return null;
        decimal slip = slippage ?? r.BaseSlippage;
        var cell = v.Cells.FirstOrDefault(c => c.Session == session && c.SlippageTicks == slip);
        if (cell is null) return null;
        if (group is null) return new { variant = v.Def.Id, session, slippage = slip, trades = cell.Trades };
        // Gruppen aus dem Vergleich: Trades der BASIS (vermiedene Verluste, verpasste Gewinne, unbekannt) bzw. zusätzliche Trades des Filters.
        var comp = r.Comparisons.FirstOrDefault(c => c.VariantId == variant && c.Session == session);
        if (comp is null) return null;
        var ids = group switch { "avoided" => comp.AvoidedLossIds, "missed" => comp.MissedWinIds, "unknown" => comp.UnknownIds, "extra" => comp.ExtraIds, _ => Array.Empty<int>() };
        var src = group == "extra" ? cell.Trades : r.Variants.Single(x => x.Def.Id == comp.BaseId).Cells.Single(c => c.Session == session && c.SlippageTicks == slip).Trades;
        var set = ids.ToHashSet();
        return new { variant = v.Def.Id, session, slippage = slip, group, fromVariant = group == "extra" ? v.Def.Id : comp.BaseId, trades = src.Where(t => set.Contains(t.CandidateId)).ToList() };
    }

    /// <summary>Ein Kandidat mit Entscheidungskette, dem Ergebnis in der gewählten Variante und – falls ausgeführt – dem Trade.</summary>
    public object? Candidate(string id, string variant, int candidateId, string? tradeVariant = null)
    {
        var r = Get(id);
        var v = r?.Variants.FirstOrDefault(x => x.Def.Id == variant);
        if (r is null || v is null) return null;
        var c = r.Levels.FirstOrDefault(l => l.Level == v.Def.Level)?.Candidates.FirstOrDefault(x => x.Id == candidateId);
        if (c is null) return null;
        // Trade aus der gewählten Variante – oder (Vergleichsgruppe) der Trade der Basis desselben Kandidaten, ausdrücklich so benannt.
        var tv = tradeVariant is null ? v : r.Variants.FirstOrDefault(x => x.Def.Id == tradeVariant && x.Def.LevelMode == v.Def.LevelMode) ?? v;
        var trade = tv.Cells.Where(x => x.Session != "Beide" && x.SlippageTicks == r.BaseSlippage).SelectMany(x => x.Trades).FirstOrDefault(t => t.CandidateId == candidateId);
        var used = new List<string> { "Level", "1m-Bestätigung" };
        if (v.Def.Filters.HasFlag(CandleOrderflowFilter.Delta)) used.Add("Delta");
        if (v.Def.Filters.HasFlag(CandleOrderflowFilter.Hvn)) used.Add("HVN");
        if (v.Def.Filters.HasFlag(CandleOrderflowFilter.HeavyAbsorption)) used.Add("Heavy Absorption");
        return new
        {
            variant = v.Def.Id, label = v.Def.Label, candidate = c, outcome = v.OutcomeByCandidate.GetValueOrDefault(candidateId, ""),
            steps = c.Steps.Where(s => used.Contains(s.Kind)).ToList(), trade, tradeVariant = tv.Def.Id, tradeLabel = tv.Def.Label, rMultiple = r.RMultiple, slippage = r.BaseSlippage,
        };
    }

    /// <summary>1m-Kerzen mit Footprint (Zeilen 1m Scale) einer Session für das Replay – aus derselben Footprint-Datei wie der Lauf.</summary>
    public object? SessionBars(string session, string day)
    {
        if (session is not ("London" or "NewYork") || !DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) return null;
        var p = Path.Combine(_footprintDir, $"{session}_{day}.json.gz");
        if (!File.Exists(p)) return null;
        decimal grid = 0.25m * _scale1m;
        decimal G(decimal x) => Math.Floor(x / grid) * grid;
        using var fs = File.OpenRead(p);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var doc = JsonDocument.Parse(gz);
        decimal cvd = 0;
        var bars = new List<object>();
        foreach (var m in doc.RootElement.GetProperty("minutes").EnumerateArray())
        {
            decimal ask = m.GetProperty("ask").GetDecimal(), bid = m.GetProperty("bid").GetDecimal();
            cvd += ask - bid;
            var rows = m.GetProperty("lv").EnumerateArray().Select(l => (P: G(l[0].GetDecimal()), B: l[1].GetDecimal(), A: l[2].GetDecimal()))
                .GroupBy(x => x.P).OrderBy(g => g.Key).Select(g => new[] { g.Key, g.Sum(x => x.B), g.Sum(x => x.A) }).ToList();
            bars.Add(new
            {
                t = m.GetProperty("t").GetString(), open = m.GetProperty("o").GetDecimal(), high = m.GetProperty("h").GetDecimal(), low = m.GetProperty("l").GetDecimal(),
                close = m.GetProperty("c").GetDecimal(), volume = ask + bid, delta = ask - bid, cvd, rows,
            });
        }
        return new { session, day, grid, rawTick = 0.25m, note = "Footprint je Minute original (Bid/Ask je Preis, Zeilen 1m Scale " + _scale1m.ToString(CultureInfo.InvariantCulture) + "); Reihenfolge in der Minute nicht belegt – kein Intrabar-Verlauf.", bars };
    }
}
