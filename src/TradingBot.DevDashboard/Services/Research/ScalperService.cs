using System.Globalization;
using System.Text.Json;
using TradingBot.Application.MarketState;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Research;

// MNQ Orderflow Scalper (docs/SCALPER_RULES.md): sechs Forschungsvarianten S1–S6 + Kombi-Scalper auf den 448 bekannten Sessions.
// Konten London / New York / gemeinsam, fünf Management-Pläne, Kennzahlen, Monte Carlo, Kostenstress, Vergleich mit NY POC V1 (unverändert,
// nur gelesen), Mehrfachtest. Ergebnisse unter artifacts/strategy-research/scalp-runs (gitignored). Nur Simulation – keine Orders.

public sealed record ScalpRequest(decimal? SlippageTicks = null);
public sealed record ScalpAccount(string Key, string Label, int Sessions, int Trades, decimal? TradesPerSession, NyPocMetrics Metrics);
public sealed record ScalpPlanResult(string Plan, string Label, IReadOnlyList<ScalpAccount> Accounts, IReadOnlyDictionary<string, int> Skips);
public sealed record ScalpVariantResult(string Id, string Label, int Signals, int SignalsLong, int SignalsShort, IReadOnlyList<ScalpPlanResult> Plans,
    IReadOnlyList<NyPocCost> CostStress, IReadOnlyDictionary<int, decimal> WithoutBestDays, IReadOnlyList<NyPocPeriodRow> Monthly, IReadOnlyList<NyPocDayRow> Daily,
    NyPocMonteCarlo MonteCarlo, NyPocMetrics Long, NyPocMetrics Short, IReadOnlyDictionary<string, int> ComboOrigin);
public sealed record ScalpV1(string RunId, int Sessions, NyPocMetrics Metrics, NyPocMetrics? London, NyPocMetrics? NewYork, IReadOnlyList<NyPocCost> CostStress,
    IReadOnlyDictionary<int, decimal> WithoutBestDays, IReadOnlyList<NyPocPeriodRow> Monthly, IReadOnlyList<NyPocDayRow> Daily, NyPocMonteCarlo MonteCarlo);
public sealed record ScalpCoverage(int Sessions, int London, int NewYork, int WithFootprint, int FootprintComplete, int HaEvaluableSessions, int WithLvn, int MissingFootprintMinutes);
public sealed record ScalpRunResult(string RunId, string CreatedUtc, string Strategy, string RulesDoc, string FrozenAt, decimal FeePerSide, int SlippageTicks, decimal TickSize,
    decimal PointValue, int CloseOutMinutes, string From, string To, ScalpCoverage Coverage, IReadOnlyList<ScalpVariantResult> Variants, ScalpV1? V1,
    NyPocSelectionBias MultipleTesting, IReadOnlyList<NyPocCellStat> Cells, IReadOnlyList<string> Notes);
public sealed record ScalpRunSummary(string RunId, string CreatedUtc, string Period, int Variants, string Best, decimal BestNet, int ComboTrades, decimal ComboNet, decimal? ComboPf);

public sealed class ScalperService
{
    public static readonly (ScalpExitPlan Plan, string Id, string Label)[] Plans =
    {
        (ScalpExitPlan.Fixed, "fixed", "Festes Ziel 1,5 R"), (ScalpExitPlan.BreakEven, "be", "Break-even ab +1 R"),
        (ScalpExitPlan.StructureTrail, "struct", "Struktur-Trailing ab +1 R"), (ScalpExitPlan.AtrTrail, "atr", "ATR-Trailing 2 × ATR ab +1 R"),
        (ScalpExitPlan.TimeExit, "time", "Zeitausstieg nach 10 Kerzen"),
    };
    public const string Name = "MNQ Orderflow Scalper", RulesDoc = "docs/SCALPER_RULES.md", FrozenAt = "2026-12-06", V1Run = "nypoc-20261206-060156";
    private static readonly (string Key, string Label)[] Accounts = { ("London", "London"), ("NewYork", "New York"), ("Beide", "London + New York") };

    private readonly BacktestApiService _bt;
    private readonly TradingSessionSchedule _plan;
    private readonly string _candleDir, _footprintDir, _v1Dir, _outDir;
    private readonly decimal _grid;
    private readonly SemaphoreSlim _one = new(1, 1);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private (string Id, ScalpRunResult R)? _cache;
    private List<Sess>? _sessions;

    public ScalperService(BacktestApiService bt, TradingSessionSchedule plan, string candleDir, string footprintDir, string v1Dir, string outDir, int scale1m)
    {
        _bt = bt; _plan = plan; _candleDir = candleDir; _footprintDir = footprintDir; _v1Dir = v1Dir; _outDir = outDir;
        _grid = 0.25m * (scale1m > 0 ? scale1m : 4);
    }

    private sealed record Sess(PlannedSessionWindow W, List<Candle> Bars);
    private sealed record Ctx(Sess S, MinuteFootprint?[] Fps, ScalpFeatures F, int MissingFp);

    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss'Z'", Inv);
    private static string DayOf(Sess s) => s.W.Day.ToString("yyyy-MM-dd", Inv);

    public async Task<ScalpRunResult> RunAsync(ScalpRequest req, CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein Scalper-Lauf.");
        try { return await Task.Run(() => RunCore(req, ct), ct); }
        finally { _one.Release(); }
    }

    private List<Sess> Sessions(string symbol)
    {
        if (_sessions is not null) return _sessions;
        var res = new List<Sess>();
        foreach (var key in new[] { "London", "NewYork" })
        {
            var path = Path.Combine(_candleDir, $"MNQ_1m_{key}.csv");
            if (!File.Exists(path)) continue;
            var candles = new OhlcCsvImporter().ImportFile(path, symbol, 1).Candles;
            foreach (var g in candles.GroupBy(c => DateOnly.FromDateTime(c.OpenTime.UtcDateTime)))
            {
                var w = _plan.WindowsFor(g.Key).FirstOrDefault(x => x.Key == key);
                if (w is null) continue;
                var bars = g.Where(c => c.OpenTime >= w.StartUtc && c.OpenTime < w.EndUtc).OrderBy(c => c.OpenTime).ToList();
                if (bars.Count > 0) res.Add(new Sess(w, bars));
            }
        }
        res.Sort((a, b) => a.W.StartUtc.CompareTo(b.W.StartUtc));
        return _sessions = res;
    }

    private IReadOnlyDictionary<decimal, decimal>? Volume(string key, DateOnly day)
    {
        var map = OrderflowVariantService.Load(Path.Combine(_footprintDir, $"{key}_{day:yyyy-MM-dd}.json.gz"));
        if (map.Count == 0) return null;
        var res = new Dictionary<decimal, decimal>();
        foreach (var m in map.Values) foreach (var (p, b, a, _) in m.Levels) res[p] = res.GetValueOrDefault(p) + a + b;
        return res;
    }

    /// <summary>Footprint + Merkmale einer Session. LVN aus dem vorherigen NY-Fenster (vor der Session abgeschlossen).</summary>
    private Ctx Build(Sess s, List<Sess> all, decimal tick, Dictionary<DateOnly, IReadOnlyDictionary<decimal, decimal>?>? volCache = null)
    {
        var map = OrderflowVariantService.Load(Path.Combine(_footprintDir, $"{s.W.Key}_{s.W.Day:yyyy-MM-dd}.json.gz"));
        var fps = s.Bars.Select(b => map.TryGetValue(b.OpenTime, out var m) ? m : null).ToArray();
        var pd = NyPocReactionV1.PreviousWeekday(s.W.Day);
        var prev = all.FirstOrDefault(x => x.W.Key == "NewYork" && x.W.Day == pd);
        IReadOnlyDictionary<decimal, decimal>? vol = null;
        if (prev is not null && prev.W.EndUtc <= s.W.StartUtc)
        {
            if (volCache is null || !volCache.TryGetValue(pd, out vol)) { vol = Volume("NewYork", pd); if (volCache is not null) volCache[pd] = vol; }
        }
        var f = ScalpDetector.Features(s.Bars, fps, tick, _grid, vol, prev?.W.EndUtc ?? s.W.StartUtc);
        return new Ctx(s, fps, f, fps.Count(x => x is null));
    }

    /// <summary>Kombi-Scalper: alle Signale einer Session; gleiche Kerze + gleiche Richtung → feste Priorität S1 &gt; … &gt; S6; gegenläufig → kein Trade.</summary>
    public static List<ScalpSignal> Combine(IEnumerable<ScalpSignal> signals)
    {
        var prio = ScalpDetector.Variants.Select((v, i) => (v.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var res = new List<ScalpSignal>();
        foreach (var g in signals.GroupBy(x => x.DecidedAt).OrderBy(g => g.Key))
        {
            if (g.Select(x => x.Long).Distinct().Count() > 1) continue;
            res.Add(g.OrderBy(x => prio[x.Variant]).First());
        }
        return res;
    }

    private static NyPocTrade ToTrade(ScalpSignal sg, ScalpSimTrade t, decimal pv) => new(sg.Id, sg.Session, sg.Day, t.Long ? "Long" : "Short", sg.Variant, t.Qty,
        Iso(t.EntryUtc), t.Entry, t.InitialStop, t.Target, Iso(t.ExitUtc), t.Exit, t.ExitReason, t.Ambiguous, t.Gross, t.Fees, t.Net, t.RPoints, t.MfePoints, t.MaePoints,
        Math.Round(t.RPoints * pv * t.Qty, 2));

    private async Task<ScalpRunResult> RunCore(ScalpRequest req, CancellationToken ct)
    {
        var (instrument, fee, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal feeSide = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
        decimal tick = instrument.TickSize, pv = instrument.PointValue;
        int baseSlip = (int)Math.Round(req.SlippageTicks ?? fee.EstimatedSlippageTicks);
        var all = Sessions(instrument.Symbol);
        var volCache = new Dictionary<DateOnly, IReadOnlyDictionary<decimal, decimal>?>();

        // ---- Merkmale + Signale je Session (einmal) ----
        var ctxs = new List<Ctx>();
        var sig = ScalpDetector.Variants.ToDictionary(v => v.Id, _ => new List<ScalpSignal>());
        sig[ScalpDetector.ComboId] = new List<ScalpSignal>();
        int id = 1;
        foreach (var s in all)
        {
            ct.ThrowIfCancellationRequested();
            var c = Build(s, all, tick, volCache);
            ctxs.Add(c);
            var sessAll = new List<ScalpSignal>();
            foreach (var (vid, _) in ScalpDetector.Variants)
            {
                var xs = ScalpDetector.Detect(vid, s.W, s.Bars, c.Fps, c.F, tick, ref id);
                sig[vid].AddRange(xs); sessAll.AddRange(xs);
            }
            sig[ScalpDetector.ComboId].AddRange(Combine(sessAll));
        }
        var sigById = sig.Where(kv => kv.Key != ScalpDetector.ComboId).SelectMany(kv => kv.Value).ToDictionary(x => x.Id);
        var ctxById = ctxs.ToDictionary(c => c.S.W.Id);
        var cov = new ScalpCoverage(all.Count, all.Count(s => s.W.Key == "London"), all.Count(s => s.W.Key == "NewYork"), ctxs.Count(c => c.MissingFp < c.S.Bars.Count),
            ctxs.Count(c => c.MissingFp == 0), ctxs.Count(c => c.F.HaEvaluable.Any(x => x)), ctxs.Count(c => c.F.Lvn.Count > 0), ctxs.Sum(c => c.MissingFp));

        List<string> DaysOf(string acc) => all.Where(s => acc == "Beide" || s.W.Key == acc).Select(DayOf).Distinct().ToList();
        int SessCount(string acc) => all.Count(s => acc == "Beide" || s.W.Key == acc);
        (List<NyPocTrade> T, List<ScalpSimSkip> S) Run(string variant, string acc, ScalpExitPlan plan, int slip)
        {
            var bySess = sig[variant].GroupBy(x => $"{x.Session}:{x.Day}").ToDictionary(g => g.Key, g => g.ToList());
            var sims = ctxs.Where(c => acc == "Beide" || c.S.W.Key == acc).Select(c => new ScalpSimSession(c.S.Bars, c.S.W.CloseOutUtc, c.F.Atr,
                (bySess.GetValueOrDefault(c.S.W.Id) ?? new()).Select(x => new ScalpSimEntry(x.Id, x.Long, x.Stop, x.DecidedAt, x.RefPrice, x.Day)).ToList()));
            var (tr, sk) = new ScalpTradeSimulator(tick, pv, feeSide, slip).RunSequential(sims, plan);
            var lookup = sig[variant].ToDictionary(x => x.Id);
            return (tr.Select(t => ToTrade(lookup[t.EntryId], t, pv)).ToList(), sk);
        }

        var runId = $"scalp-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}";
        var dir = Path.Combine(_outDir, runId);
        Directory.CreateDirectory(dir);
        var variants = new List<ScalpVariantResult>();
        var cells = new List<NyPocAnalytics.Cell>();
        var notes = new List<string>();
        var daysAll = DaysOf("Beide");
        foreach (var (vid, label) in ScalpDetector.Variants.Append((ScalpDetector.ComboId, ScalpDetector.ComboLabel)))
        {
            ct.ThrowIfCancellationRequested();
            var plans = new List<ScalpPlanResult>();
            List<NyPocTrade> baseT = new();
            foreach (var (plan, pid, plabel) in Plans)
            {
                var accs = new List<ScalpAccount>();
                IReadOnlyDictionary<string, int> skips = new Dictionary<string, int>();
                List<NyPocTrade>? both = null;
                var parts = new List<NyPocTrade>();
                foreach (var (acc, alabel) in Accounts)
                {
                    var (tr, sk) = Run(vid, acc, plan, baseSlip);
                    var m = NyPocAnalytics.Metrics(tr, DaysOf(acc), pv);
                    int n = SessCount(acc);
                    accs.Add(new ScalpAccount(acc, alabel, n, tr.Count, n > 0 ? Math.Round(tr.Count / (decimal)n, 2) : null, m));
                    if (acc == "Beide") { both = tr; skips = sk.GroupBy(x => x.Reason.StartsWith("R ", StringComparison.Ordinal) ? (x.Reason.Contains('<') ? "R < 1 Punkt" : "R > 25 Punkte") : x.Reason).ToDictionary(g => g.Key, g => g.Count()); }
                    else parts.AddRange(tr);
                }
                // Konsistenz: Sessions überlappen nicht und jede Position schließt vor Sessionende → gemeinsames Konto = Vereinigung der Einzelkonten.
                if (both!.Count != parts.Count || Math.Round(both.Sum(t => t.Net), 2) != Math.Round(parts.Sum(t => t.Net), 2))
                    notes.Add($"{vid}/{pid}: gemeinsames Konto weicht von London + New York ab ({both.Count} gegen {parts.Count} Trades).");
                plans.Add(new ScalpPlanResult(pid, plabel, accs, skips));
                await using (var fs = File.Create(Path.Combine(dir, $"{vid}-{pid}.json"))) await JsonSerializer.SerializeAsync(fs, both, Json, ct);
                cells.Add(new NyPocAnalytics.Cell($"{vid} · {pid}", false, both.Select(t => (t.Day, t.Net)).ToList()));
                if (plan == ScalpExitPlan.Fixed) baseT = both;
            }
            var cost = new[] { 1, 2, 3 }.Select(sl =>
            {
                var tr = sl == baseSlip ? baseT : Run(vid, "Beide", ScalpExitPlan.Fixed, sl).T;
                var m = NyPocAnalytics.Metrics(tr, daysAll, pv);
                return new NyPocCost(sl, m.Trades, m.Net, m.ProfitFactor, m.MaxDrawdown, m.Expectancy);
            }).ToList();
            var s0 = sig[vid];
            variants.Add(new ScalpVariantResult(vid, label, s0.Count, s0.Count(x => x.Long), s0.Count(x => !x.Long), plans, cost,
                NyPocAnalytics.WithoutBestDays(baseT, 1, 3, 5, 10), NyPocAnalytics.Periods(baseT, t => t.Day[..7]),
                daysAll.OrderBy(d => d, StringComparer.Ordinal).Select(d => new NyPocDayRow(d, baseT.Count(t => t.Day == d), Math.Round(baseT.Where(t => t.Day == d).Sum(t => t.Net), 2))).ToList(),
                NyPocAnalytics.MonteCarlo(baseT, daysAll), NyPocAnalytics.Metrics(baseT.Where(t => t.Side == "Long").ToList(), daysAll, pv),
                NyPocAnalytics.Metrics(baseT.Where(t => t.Side == "Short").ToList(), daysAll, pv),
                vid == ScalpDetector.ComboId ? baseT.GroupBy(t => t.Setup).ToDictionary(g => g.Key, g => g.Count()) : new Dictionary<string, int>()));
        }

        // ---- Mehrfachtest über 7 Varianten × 5 Pläne (gemeinsames Konto) ----
        var best = cells.Where(c => c.Trades.Count >= 30).OrderByDescending(c => TStat(c)).FirstOrDefault()?.Key ?? cells[0].Key;
        var mt = NyPocAnalytics.SelectionBias(runId, cells, best);
        mt = mt with { Notes = new[]
        {
            $"Familie: {cells.Count} Zellen (7 Varianten × 5 Management-Pläne, gemeinsames Konto); {mt.Cells} mit ≥ 30 Trades geprüft. Kandidat = Zelle mit der höchsten t-Statistik.",
            "Die Zellen überlappen stark (gleiche Einstiege, andere Ausstiege; Kombi enthält S1–S6) – der Bootstrap zieht deshalb Handelstage für alle Zellen gemeinsam.",
            "t-Test je Trade (Normalapproximation, einseitig, H0: Erwartung ≤ 0). Bonferroni/Holm: FWER, Benjamini-Hochberg: FDR, Reality Check (White 2000, vereinfacht).",
        } };
        var cellStats = cells.Select(c => { var v = c.Trades.Select(t => (double)t.Net).ToList(); double mean = v.Count > 0 ? v.Average() : 0, t = TStat(c);
            return new NyPocCellStat(c.Key, v.Count, Math.Round((decimal)mean, 2), Math.Round((decimal)t, 2), Math.Round((decimal)(1 - TradingBot.Quant.Statistics.Stats.NormalCdf(t)), 5)); })
            .OrderByDescending(x => x.T).ToList();

        // ---- NY POC V1 (unverändert, nur gelesen) ----
        ScalpV1? v1 = null;
        var v1Path = Path.Combine(_v1Dir, V1Run + ".json");
        if (File.Exists(v1Path))
        {
            NyPocRunResult? r;
            await using (var fs = File.OpenRead(v1Path)) r = await JsonSerializer.DeserializeAsync<NyPocRunResult>(fs, Json, ct);
            if (r is not null)
                v1 = new ScalpV1(r.RunId, r.SessionsEvaluable, r.Metrics, r.Splits.GetValueOrDefault("london"), r.Splits.GetValueOrDefault("newyork"), r.CostStress,
                    r.WithoutBestDays, r.Monthly, r.Daily, r.MonteCarlo);
        }
        else notes.Add($"Vergleichslauf {V1Run} nicht gefunden – kein V1-Vergleich.");

        notes.AddRange(new[]
        {
            "Die 448 Sessions (02.01.–24.11.2026) sind bekannte Forschungsdaten – kein Holdout. Regeln wurden vor dem ersten Lauf festgelegt (docs/SCALPER_RULES.md) und danach nicht verändert.",
            "Signal am 1m-Schluss, Fill zum Open der nächsten 1m-Kerze ± Slippage; berührt eine Kerze Stop und Ziel, zählt der Stop (mehrdeutig). Keine Tick-Reihenfolge innerhalb der Minute.",
            "Heavy Absorption (eigener Nachbau, gegen ATAS 8/8 bestätigt) braucht 100 Kerzen mit Footprint in der Session – S4 handelt deshalb erst ab Minute 100. HVN-Nachbau gegen ATAS nicht geprüft.",
            "Konten London und New York sind getrennt gerechnet; das gemeinsame Konto ist ein drittes, eigenständig sequenziertes Konto (max. 1 Position).",
            "Monte Carlo, Kostenstress, Monate und „ohne beste Tage“ beziehen sich auf das gemeinsame Konto mit festem Ziel 1,5 R.",
            "Sharpe/Sortino/Calmar auf Tages-PnL in USD ohne Kapitalbasis. Intraday-Drawdown aus MAE je Trade.",
        });
        var res = new ScalpRunResult(runId, Iso(DateTimeOffset.UtcNow), Name, RulesDoc, FrozenAt, feeSide, baseSlip, tick, pv, (int)_plan.CloseOutBeforeEnd.TotalMinutes,
            all.Count > 0 ? DayOf(all[0]) : "", all.Count > 0 ? DayOf(all[^1]) : "", cov, variants, v1, mt, cellStats, notes);
        await using (var fsw = File.Create(Path.Combine(dir, "summary.json"))) await JsonSerializer.SerializeAsync(fsw, res, Json, ct);
        _cache = (runId, res);
        return res;

        static double TStat(NyPocAnalytics.Cell c)
        {
            var v = c.Trades.Select(t => (double)t.Net).ToList();
            if (v.Count < 2) return 0;
            double sd = TradingBot.Quant.Statistics.Stats.StdDevSample(v) ?? 0;
            return sd > 0 ? v.Average() / (sd / Math.Sqrt(v.Count)) : 0;
        }
    }

    // ------------------------------------------------------------------ Lesen
    private static bool ValidId(string id) => id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && id.StartsWith("scalp-", StringComparison.Ordinal);

    public ScalpRunResult? Get(string id)
    {
        if (!ValidId(id)) return null;
        if (_cache is { } c && c.Id == id) return c.R;
        var p = Path.Combine(_outDir, id, "summary.json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        var r = JsonSerializer.Deserialize<ScalpRunResult>(fs, Json);
        if (r is not null) _cache = (id, r);
        return r;
    }

    public IReadOnlyList<ScalpRunSummary> List()
    {
        if (!Directory.Exists(_outDir)) return Array.Empty<ScalpRunSummary>();
        return Directory.GetDirectories(_outDir, "scalp-*").OrderByDescending(x => x).Select(d => Get(Path.GetFileName(d))).Where(r => r is not null).Select(r =>
        {
            ScalpAccount Both(ScalpVariantResult v) => v.Plans[0].Accounts.First(a => a.Key == "Beide");
            var best = r!.Variants.OrderByDescending(v => Both(v).Metrics.Net).First();
            var combo = r.Variants.First(v => v.Id == ScalpDetector.ComboId);
            return new ScalpRunSummary(r.RunId, r.CreatedUtc, $"{De(r.From)} – {De(r.To)}", r.Variants.Count, best.Label, Both(best).Metrics.Net, Both(combo).Trades,
                Both(combo).Metrics.Net, Both(combo).Metrics.ProfitFactor);
        }).ToList();
        static string De(string d) => d.Length == 10 ? $"{d[8..10]}.{d[5..7]}.{d[..4]}" : d;
    }

    private static string? PlanId(string? plan) => Plans.Any(p => p.Id == plan) ? plan : null;
    private static bool VariantOk(string? v) => v == ScalpDetector.ComboId || ScalpDetector.Variants.Any(x => x.Id == v);

    public IReadOnlyList<NyPocTrade>? Trades(string id, string variant, string plan)
    {
        if (!ValidId(id) || !VariantOk(variant) || PlanId(plan) is null) return null;
        var p = Path.Combine(_outDir, id, $"{variant}-{plan}.json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        return JsonSerializer.Deserialize<List<NyPocTrade>>(fs, Json);
    }

    /// <summary>
    /// Trade-Replay: der gespeicherte Trade, das Signal mit Entscheidungsspur (deterministisch aus denselben Daten neu erkannt) und die Stopänderungen
    /// des Plans (Einzeltrade neu simuliert – identisch, weil die Ausführung eines Einstiegs nicht von der Reihenfolge abhängt).
    /// </summary>
    public async Task<object?> Trade(string id, string variant, string plan, int rid, CancellationToken ct)
    {
        var run = Get(id);
        var tr = Trades(id, variant, plan)?.FirstOrDefault(t => t.ReactionId == rid);
        if (run is null || tr is null) return null;
        var (instrument, _, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        var all = Sessions(instrument.Symbol);
        var s = all.FirstOrDefault(x => x.W.Key == tr.Session && DayOf(x) == tr.Day);
        if (s is null) return null;
        var c = Build(s, all, run.TickSize);
        int idd = 0;
        var entry = DateTimeOffset.Parse(tr.EntryUtc, Inv);
        var sg = ScalpDetector.Detect(tr.Setup, s.W, s.Bars, c.Fps, c.F, run.TickSize, ref idd).FirstOrDefault(x => x.DecidedAt == entry && x.Long == (tr.Side == "Long"));
        int k0 = s.Bars.FindIndex(b => b.OpenTime == entry);
        var p = Plans.First(x => x.Id == plan);
        ScalpSimTrade? sim = sg is null ? null : new ScalpTradeSimulator(run.TickSize, run.PointValue, run.FeePerSide, run.SlippageTicks)
            .Simulate(new ScalpSimSession(s.Bars, s.W.CloseOutUtc, c.F.Atr, Array.Empty<ScalpSimEntry>()), k0,
                new ScalpSimEntry(sg.Id, sg.Long, sg.Stop, sg.DecidedAt, sg.RefPrice, sg.Day), p.Plan, out _);
        return new
        {
            trade = tr, variant, variantLabel = run.Variants.FirstOrDefault(v => v.Id == variant)?.Label, origin = tr.Setup,
            originLabel = ScalpDetector.Variants.FirstOrDefault(v => v.Id == tr.Setup).Label, plan, planLabel = p.Label,
            signal = sg is null ? null : new { sg.Variant, sg.Session, sg.Day, sg.Long, signalBarOpen = Iso(sg.SignalBarOpen), decidedAt = Iso(sg.DecidedAt), sg.Stop, sg.RefPrice, sg.Facts,
                levels = sg.Levels.Select(l => new { l.Label, l.Kind, l.Low, l.High, knownAt = Iso(l.KnownAt) }) },
            stopChanges = sim?.StopChanges.Select(x => new { at = Iso(x.At), effectiveFrom = Iso(x.EffectiveFrom), x.From, x.To, x.Text }) ?? Enumerable.Empty<object>(),
            consistent = sim is not null && sim.Net == tr.Net && Iso(sim.ExitUtc) == tr.ExitUtc,
            slippage = run.SlippageTicks, rMultiple = ScalpTradeSimulator.TargetR, pointValue = run.PointValue,
        };
    }

    /// <summary>1m-Kerzen der Session mit Footprint (Raster) und den am jeweiligen Schluss bekannten Merkmalen (null = nicht belegt).</summary>
    public async Task<object?> Bars(string session, string day, CancellationToken ct)
    {
        if (session is not ("London" or "NewYork") || !DateOnly.TryParseExact(day, "yyyy-MM-dd", Inv, DateTimeStyles.None, out _)) return null;
        var (instrument, _, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        var all = Sessions(instrument.Symbol);
        var s = all.FirstOrDefault(x => x.W.Key == session && DayOf(x) == day);
        if (s is null) return null;
        var c = Build(s, all, instrument.TickSize);
        var f = c.F;
        decimal G(decimal x) => Math.Floor(x / _grid) * _grid;
        decimal? R(decimal? x) => x is { } v ? Math.Round(v, 2) : null;
        // HVN-Zonen: erste und letzte Kerze, vor der sie aktiv (bekannt, unberührt) waren
        var hvn = new Dictionary<string, (ScalpLevel Z, int First, int Last)>();
        for (int i = 0; i < s.Bars.Count; i++)
            foreach (var z in f.HvnBefore[i])
            {
                var k = $"{z.Label}|{z.Low}";
                hvn[k] = hvn.TryGetValue(k, out var o) ? (o.Z, o.First, i) : (z, i, i);
            }
        return new
        {
            session, day, grid = _grid, rawTick = 0.25m, startUtc = Iso(s.W.StartUtc), endUtc = Iso(s.W.EndUtc), closeOutUtc = Iso(s.W.CloseOutUtc),
            note = "1m-OHLC und Original-Footprint je Minute; Merkmale je Kerze am Schluss bekannt. Reihenfolge innerhalb der Minute nicht belegt.",
            bars = s.Bars.Select((b, i) => new
            {
                t = Iso(b.OpenTime), open = b.Open, high = b.High, low = b.Low, close = b.Close, volume = f.Volume[i], delta = f.Delta[i], cvd = f.Cvd[i], vwap = R(f.Vwap[i]),
                atr = R(f.Atr[i]), volMean10 = R(f.VolMean10[i]), haThreshold = R(f.HaThreshold[i]), haEvaluable = f.HaEvaluable[i],
                rows = c.Fps[i] is { } fp ? fp.Levels.GroupBy(x => G(x.Price)).OrderBy(g => g.Key).Select(g => new[] { g.Key, g.Sum(x => x.Bid), g.Sum(x => x.Ask) }).ToList() : null,
            }),
            ha = f.Ha.SelectMany(x => x).Select(m => new { bar = m.Bar, side = m.Side, price = m.Price, volume = m.Volume, threshold = Math.Round(m.Threshold, 1) }),
            hvn = hvn.Values.Select(x => new { label = x.Z.Label, low = x.Z.Low, high = x.Z.High, knownAt = Iso(x.Z.KnownAt), activeFrom = x.First, activeTo = x.Last }),
            lvn = f.Lvn.Select(z => new { label = z.Label, low = z.Low, high = z.High }),
            five = f.Five.Select(x => new { close = Iso(x.Close), o = x.O, h = x.H, l = x.L, c = x.C }),
        };
    }
}
