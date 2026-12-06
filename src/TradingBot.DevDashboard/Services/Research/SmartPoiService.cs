using TradingBot.Application.MarketState.Parity;
using System.Globalization;
using System.Text.Json;
using TradingBot.Application.MarketState;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Application.Strategies.Research.SmartPoi;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Research;

// Smart POI Orderflow Scalper (docs/SMART_POI_RULES.md): Zonen → Annäherung → Orderflow-Reaktion → Einstieg → Ausstieg.
// 5 Strategien × 13 Varianten (Basis, Voll, Basis + je eine Bestätigung 1–9, Basis + Score ≥ 3, Voll + Score ≥ 3) × 4 Ausstiege; Konten London / NY / beide.
// Indikator-Ablation auf gleicher Datenbasis, Score-Test, POI-Reaktionen je Typ, Robustheit, Mehrfachtest, Vergleich mit NY POC V1 (unverändert, nur gelesen).
// Ergebnisse unter artifacts/strategy-research/smartpoi-runs (gitignored). Nur Simulation – keine Orders.

public sealed record SpRequest(decimal? SlippageTicks = null);
public sealed record SpAccount(string Key, string Label, int Sessions, int Trades, decimal? TradesPerSession, NyPocMetrics Metrics);
public sealed record SpCell(string Key, string Strategy, string Variant, string Exit, int Signals, IReadOnlyList<SpAccount> Accounts, decimal GrossNet,
    IReadOnlyList<NyPocCost> CostStress, IReadOnlyDictionary<int, decimal> WithoutBestDays, IReadOnlyList<NyPocPeriodRow> Monthly, IReadOnlyList<NyPocPeriodRow> Quarters,
    IReadOnlyList<NyPocPeriodRow> Halves, IReadOnlyDictionary<string, int> Skips, decimal? CorrV1, decimal? CombinedNet, decimal? CombinedMaxDd);
public sealed record SpSide(int N, decimal Net, decimal? Expectancy, decimal? WinRate);
public sealed record SpAblation(string Strategy, string Indicator, string Label, string Exit, int Signals, int Evaluable, int NotEvaluable, SpSide Base, SpSide Pass,
    SpSide Rejected, int LosersPrevented, int WinnersExcluded);
public sealed record SpScoreBucket(string Key, int N, decimal Net, decimal? Mean, decimal? WinRate, int London, decimal? LondonMean, int NewYork, decimal? NewYorkMean);
public sealed record SpScoreTest(string Exit, int N, decimal Rho, decimal P, IReadOnlyList<SpScoreBucket> Buckets, decimal? MeanHigh, decimal? MeanLow, decimal? LondonHigh,
    decimal? LondonLow, decimal? NewYorkHigh, decimal? NewYorkLow, bool Criterion1, bool Criterion2, bool Criterion3, bool Accepted, string Verdict);
public sealed record SpPoiTypeRow(string Type, string Label, string Family, int Touches, decimal? ReactionRate, decimal? AvgStrength, decimal? BreakRate, int FirstTouches,
    decimal? FirstReactionRate, int RepeatTouches, decimal? RepeatReactionRate, int Trades, decimal TradeNet, decimal? TradeExpectancy, decimal? TradeWinRate);
public sealed record SpCoverage(int Sessions, int London, int NewYork, int WithPrevLondon, int WithPrevNy, int WithComposite, int MissingFootprintMinutes, int Zones,
    int Candidates, int Touches);
public sealed record SpInfo(string Id, string Label);
public sealed record SpUnavailable(string Type, string Reason);
public sealed record SpIndResult(bool Traded, decimal Net, string Reason);
public sealed record SpCandRow(int Id, string Key, string Strategy, string Session, string Day, bool Long, int Bar, string DecidedAt, string ZoneId, bool Dynamic,
    decimal ZoneLow, decimal ZoneHigh, IReadOnlyList<string> Types, int TouchNumber, decimal Stop, decimal? TargetC, bool? Full, IReadOnlyList<bool?> Conf, int Score,
    IReadOnlyList<SpIndResult> Ind);
public sealed record SpRunResult(string RunId, string CreatedUtc, string Strategy, string RulesDoc, string FrozenAt, decimal FeePerSide, int SlippageTicks, decimal TickSize,
    decimal PointValue, int CloseOutMinutes, string From, string To, SpCoverage Coverage, IReadOnlyList<SpInfo> Strategies, IReadOnlyList<SpInfo> Variants,
    IReadOnlyList<SpInfo> Exits, IReadOnlyList<SpCell> Cells, IReadOnlyDictionary<string, NyPocMonteCarlo> MonteCarlo, IReadOnlyList<SpAblation> Ablation,
    SpScoreTest ScoreTest, IReadOnlyList<SpPoiTypeRow> PoiTypes, ScalpV1? V1, NyPocSelectionBias MultipleTesting, IReadOnlyList<NyPocCellStat> CellStats,
    IReadOnlyList<SpUnavailable> Unavailable, IReadOnlyList<string> Notes);
public sealed record SpRunSummary(string RunId, string CreatedUtc, string Period, int Cells, string Best, decimal BestNet, int Candidates);

public sealed class SmartPoiService
{
    public const string Name = "Smart POI Orderflow Scalper", RulesDoc = "docs/SMART_POI_RULES.md", FrozenAt = "2026-12-06", V1Run = ScalperService.V1Run;
    public static readonly SpInfo[] Variants =
    {
        new("basis", "Basis (Preisreaktion ohne Orderflow)"), new("voll", "Voll (Basis + vorgesehene Bestätigung)"),
        new("c1", "Basis + B1 Heavy Absorption"), new("c2", "Basis + B2 Delta-Divergenz"), new("c3", "Basis + B3 CVD-Divergenz"), new("c4", "Basis + B4 Delta-Flip"),
        new("c5", "Basis + B5 Volumen ohne Fortschritt"), new("c6", "Basis + B6 Stacked Imbalance"), new("c7", "Basis + B7 Exhaustion"), new("c8", "Basis + B8 Volumenspitze"),
        new("c9", "Basis + B9 Momentum-Shift"), new("score3", "Basis + Score ≥ 3"), new("komplett", "Vollständige Regel (Voll + Score ≥ 3)"),
    };
    public static readonly (SpExit Exit, string Id)[] Exits = { (SpExit.A, "A"), (SpExit.B, "B"), (SpExit.C, "C"), (SpExit.D, "D") };
    private static readonly (string Key, string Label)[] Accounts = { ("London", "London"), ("NewYork", "New York"), ("Beide", "London + New York") };
    private static readonly string[] McVariants = { "basis", "voll", "komplett" };

    private readonly BacktestApiService _bt;
    private readonly TradingSessionSchedule _plan;
    private readonly string _candleDir, _footprintDir, _v1Dir, _outDir;
    private readonly decimal _grid;
    private readonly SemaphoreSlim _one = new(1, 1);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private (string Id, SpRunResult R)? _cache;
    private (string Id, List<SpCandRow> C)? _candCache;
    private List<Sess>? _sessions;
    private readonly Dictionary<string, IReadOnlyDictionary<decimal, decimal>?> _vol = new();

    public SmartPoiService(BacktestApiService bt, TradingSessionSchedule plan, string candleDir, string footprintDir, string v1Dir, string outDir, int scale1m)
    {
        _bt = bt; _plan = plan; _candleDir = candleDir; _footprintDir = footprintDir; _v1Dir = v1Dir; _outDir = outDir;
        _grid = 0.25m * (scale1m > 0 ? scale1m : 4);
    }

    private sealed record Sess(PlannedSessionWindow W, List<Candle> Bars);
    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss'Z'", Inv);
    private static string DayOf(Sess s) => s.W.Day.ToString("yyyy-MM-dd", Inv);
    public static string CellKey(string strategy, string variant, string exit) => $"{strategy}-{variant}-{exit}";
    public static bool Passes(string variant, bool? full, IReadOnlyList<bool?> conf, int score) => variant switch
    {
        "basis" => true, "voll" => full == true, "score3" => score >= 3, "komplett" => full == true && score >= 3,
        _ when variant.Length == 2 && variant[0] == 'c' && variant[1] is >= '1' and <= '9' => conf[variant[1] - '1'] == true,
        _ => false,
    };

    public async Task<SpRunResult> RunAsync(SpRequest req, CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein Smart-POI-Lauf.");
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

    private Dictionary<DateTimeOffset, MinuteFootprint> Footprint(Sess s) =>
        OrderflowVariantService.Load(Path.Combine(_footprintDir, $"{s.W.Key}_{s.W.Day:yyyy-MM-dd}.json.gz"));

    private static IReadOnlyDictionary<decimal, decimal>? VolumeOf(Dictionary<DateTimeOffset, MinuteFootprint> map)
    {
        if (map.Count == 0) return null;
        var res = new Dictionary<decimal, decimal>();
        foreach (var m in map.Values) foreach (var (p, b, a, _) in m.Levels) res[p] = res.GetValueOrDefault(p) + a + b;
        return res;
    }

    private IReadOnlyDictionary<decimal, decimal>? Volume(Sess s)
    {
        if (_vol.TryGetValue(s.W.Id, out var v)) return v;
        return _vol[s.W.Id] = VolumeOf(Footprint(s));
    }

    private SpProfileSource? Source(Sess? s) =>
        s is null || Volume(s) is not { } v ? null : new SpProfileSource(s.W.Key, s.W.Day, s.W.EndUtc, s.Bars.Max(b => b.High), s.Bars.Min(b => b.Low), v);

    /// <summary>Eingabe einer Session: nur Vorsessions, die vor dem Start abgeschlossen waren.</summary>
    private SpInput Input(int idx, List<Sess> all, decimal tick, Dictionary<DateTimeOffset, MinuteFootprint> map)
    {
        var s = all[idx];
        Sess? Last(string key) { for (int k = idx - 1; k >= 0; k--) if (all[k].W.Key == key && all[k].W.EndUtc <= s.W.StartUtc) return all[k]; return null; }
        var comp = new List<SpProfileSource>();
        for (int k = idx - 1; k >= 0 && comp.Count < 5; k--)
            if (all[k].W.Key == s.W.Key && all[k].W.EndUtc <= s.W.StartUtc && Source(all[k]) is { } src) comp.Add(src);
        var fps = s.Bars.Select(b => map.TryGetValue(b.OpenTime, out var m) ? m : null).ToArray();
        return new SpInput(s.W.Key, s.W.Day, s.Bars, fps, tick, _grid, Source(Last("London")), Source(Last("NewYork")), comp);
    }

    private static NyPocTrade ToTrade(SpCandidate c, SpSimTrade t, decimal pv) => new(c.Id, c.Session, c.Day, t.Long ? "Long" : "Short", c.Strategy, t.Qty,
        Iso(t.EntryUtc), t.Entry, t.InitialStop, t.Target, Iso(t.ExitUtc), t.Exit, t.ExitReason, t.Ambiguous, t.Gross, t.Fees, t.Net, t.RPoints, t.MfePoints, t.MaePoints,
        Math.Round(t.RPoints * pv * t.Qty, 2));

    private static SpSide Side(IReadOnlyCollection<decimal> nets) => new(nets.Count, Math.Round(nets.Sum(), 2),
        nets.Count > 0 ? Math.Round(nets.Average(), 2) : null, nets.Count > 0 ? Math.Round(100m * nets.Count(x => x > 0) / nets.Count, 1) : null);

    private async Task<SpRunResult> RunCore(SpRequest req, CancellationToken ct)
    {
        var (instrument, fee, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal feeSide = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
        decimal tick = instrument.TickSize, pv = instrument.PointValue;
        int baseSlip = (int)Math.Round(req.SlippageTicks ?? fee.EstimatedSlippageTicks);
        var all = Sessions(instrument.Symbol);

        // ---- Engine je Session (einmal)
        var cands = new List<SpCandidate>();
        var touches = new List<(string Session, SpTouchOutcome T)>();
        int id = 1, zones = 0, missing = 0, withPl = 0, withPn = 0, withComp = 0;
        for (int idx = 0; idx < all.Count; idx++)
        {
            ct.ThrowIfCancellationRequested();
            var s = all[idx];
            var map = Footprint(s);
            _vol[s.W.Id] = VolumeOf(map);
            var inp = Input(idx, all, tick, map);
            missing += inp.Fps.Count(x => x is null);
            if (inp.PrevLondon is not null) withPl++;
            if (inp.PrevNy is not null) withPn++;
            if (inp.Composite.Count >= 5) withComp++;
            var r = SmartPoiEngine.Run(inp, ref id);
            cands.AddRange(r.Candidates);
            touches.AddRange(r.Touches.Select(t => (s.W.Key, t)));
            zones += r.Zones.Count;
        }
        var sessById = all.ToDictionary(s => s.W.Id);
        var candBySess = cands.GroupBy(c => $"{c.Session}:{c.Day}").ToDictionary(g => g.Key, g => g.ToList());

        List<string> DaysOf(string acc) => all.Where(s => acc == "Beide" || s.W.Key == acc).Select(DayOf).Distinct().ToList();
        int SessCount(string acc) => all.Count(s => acc == "Beide" || s.W.Key == acc);
        var daysAll = DaysOf("Beide");

        // Gemeinsames Konto; London/NY getrennt = Teilmenge (Sessions überlappen nicht, jede Position schließt vor Sessionende)
        (List<NyPocTrade> T, List<SpSimSkip> S) Run(string strategy, string variant, SpExit exit, decimal feeS, decimal slip, string acc = "Beide")
        {
            var sim = new SmartPoiSimulator(tick, pv, feeS, slip);
            var sessions = all.Where(s => acc == "Beide" || s.W.Key == acc).Select(s => new SpSimSession(s.Bars, s.W.CloseOutUtc,
                (candBySess.GetValueOrDefault(s.W.Id) ?? new()).Where(c => c.Strategy == strategy && Passes(variant, c.Full, c.Conf, c.Score))
                    .Select(c => new SpSimEntry(c.Id, c.Long, c.Stop, c.TargetC, c.DecidedAt, c.Day)).ToList()));
            var (tr, sk) = sim.RunSequential(sessions, exit);
            var byId = cands.Where(c => c.Strategy == strategy).ToDictionary(c => c.Id);
            return (tr.Select(t => ToTrade(byId[t.EntryId], t, pv)).ToList(), sk);
        }

        var runId = $"smartpoi-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}";
        var dir = Path.Combine(_outDir, runId);
        Directory.CreateDirectory(dir);
        var notes = new List<string>();

        // ---- V1 (unverändert, nur gelesen)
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
        var v1Daily = v1?.Daily.ToDictionary(d => d.Day, d => d.Net) ?? new Dictionary<string, decimal>();

        // ---- Zellen
        var cells = new List<SpCell>();
        var mtCells = new List<NyPocAnalytics.Cell>();
        var mc = new Dictionary<string, NyPocMonteCarlo>();
        foreach (var (sid, _) in SmartPoiEngine.Strategies)
            foreach (var v in Variants)
                foreach (var (exit, xid) in Exits)
                {
                    ct.ThrowIfCancellationRequested();
                    var key = CellKey(sid, v.Id, xid);
                    var (both, sk) = Run(sid, v.Id, exit, feeSide, baseSlip);
                    int signals = cands.Count(c => c.Strategy == sid && Passes(v.Id, c.Full, c.Conf, c.Score));
                    var accs = Accounts.Select(a =>
                    {
                        var tr = a.Key == "Beide" ? both : both.Where(t => t.Session == a.Key).ToList();
                        int n = SessCount(a.Key);
                        return new SpAccount(a.Key, a.Label, n, tr.Count, n > 0 ? Math.Round(tr.Count / (decimal)n, 2) : null, NyPocAnalytics.Metrics(tr, DaysOf(a.Key), pv));
                    }).ToList();
                    if (v.Id is "basis" or "voll")
                    {
                        var lon = Run(sid, v.Id, exit, feeSide, baseSlip, "London").T;
                        var ny = Run(sid, v.Id, exit, feeSide, baseSlip, "NewYork").T;
                        if (lon.Count + ny.Count != both.Count || Math.Round(lon.Sum(t => t.Net) + ny.Sum(t => t.Net), 2) != Math.Round(both.Sum(t => t.Net), 2))
                            notes.Add($"{key}: getrennte Konten weichen vom gemeinsamen Konto ab.");
                    }
                    decimal gross = Run(sid, v.Id, exit, 0m, 0m).T.Sum(t => t.Net);
                    var stress = new[] { 1, 2, 3 }.Select(sl =>
                    {
                        var tr = sl == baseSlip ? both : Run(sid, v.Id, exit, feeSide, sl).T;
                        var m = NyPocAnalytics.Metrics(tr, daysAll, pv);
                        return new NyPocCost(sl, m.Trades, m.Net, m.ProfitFactor, m.MaxDrawdown, m.Expectancy);
                    }).ToList();
                    // Ergänzung zu V1: Tageskorrelation und gemeinsames Tagesergebnis
                    decimal? corr = null, combNet = null, combDd = null;
                    if (v1 is not null)
                    {
                        var dn = both.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.Sum(t => t.Net));
                        var days = daysAll.Union(v1Daily.Keys).OrderBy(d => d, StringComparer.Ordinal).ToList();
                        var a = days.Select(d => (double)dn.GetValueOrDefault(d)).ToList();
                        var b = days.Select(d => (double)v1Daily.GetValueOrDefault(d)).ToList();
                        corr = Pearson(a, b);
                        decimal eq = 0, peak = 0, dd = 0;
                        foreach (var d in days) { eq += dn.GetValueOrDefault(d) + v1Daily.GetValueOrDefault(d); peak = Math.Max(peak, eq); dd = Math.Max(dd, peak - eq); }
                        combNet = Math.Round(eq, 2); combDd = Math.Round(dd, 2);
                    }
                    var skips = sk.GroupBy(x => x.Reason).ToDictionary(g => g.Key, g => g.Count());
                    cells.Add(new SpCell(key, sid, v.Id, xid, signals, accs, Math.Round(gross, 2), stress, NyPocAnalytics.WithoutBestDays(both, 1, 3, 5, 10),
                        NyPocAnalytics.Periods(both, t => t.Day[..7]), NyPocAnalytics.Periods(both, t => NyPocAnalytics.Quarter(t.Day)),
                        NyPocAnalytics.Periods(both, t => $"{t.Day[..4]}-H{(int.Parse(t.Day.Substring(5, 2), Inv) <= 6 ? 1 : 2)}"), skips, corr, combNet, combDd));
                    mtCells.Add(new NyPocAnalytics.Cell(key, false, both.Select(t => (t.Day, t.Net)).ToList()));
                    if (McVariants.Contains(v.Id)) mc[key] = NyPocAnalytics.MonteCarlo(both, daysAll);
                    await using (var fs = File.Create(Path.Combine(dir, $"{key}.json"))) await JsonSerializer.SerializeAsync(fs, both, Json, ct);
                    await using (var fs = File.Create(Path.Combine(dir, $"{key}.skips.json"))) await JsonSerializer.SerializeAsync(fs, sk, Json, ct);
                }

        // ---- Unabhängige Einzelsimulation je Basissignal und Ausstieg (Ablation, Score-Test, POI-Typen)
        var indSim = new SmartPoiSimulator(tick, pv, feeSide, baseSlip);
        var idxCache = new Dictionary<string, Dictionary<DateTimeOffset, int>>();
        var rows = new List<SpCandRow>(cands.Count);
        var ind = new Dictionary<int, SpIndResult[]>();
        foreach (var c in cands)
        {
            var s = sessById[$"{c.Session}:{c.Day}"];
            if (!idxCache.TryGetValue(s.W.Id, out var ix)) idxCache[s.W.Id] = ix = SmartPoiSimulator.Index(s.Bars);
            var ss = new SpSimSession(s.Bars, s.W.CloseOutUtc, Array.Empty<SpSimEntry>());
            var e = new SpSimEntry(c.Id, c.Long, c.Stop, c.TargetC, c.DecidedAt, c.Day);
            var simRes = Exits.Select(x =>
            {
                var t = indSim.Simulate(ss, ix.TryGetValue(c.DecidedAt, out var k) ? k : -1, e, x.Exit, out var why);
                return t is null ? new SpIndResult(false, 0, why ?? "kein Trade") : new SpIndResult(true, t.Net, t.ExitReason);
            }).ToArray();
            ind[c.Id] = simRes;
            rows.Add(new SpCandRow(c.Id, $"{c.Strategy}|{c.Session}|{c.Day}|{c.Bar}", c.Strategy, c.Session, c.Day, c.Long, c.Bar, Iso(c.DecidedAt), c.ZoneId, c.DynamicZone,
                c.ZoneLow, c.ZoneHigh, c.ZoneTypes, c.TouchNumber, c.Stop, c.TargetC, c.Full, c.Conf, c.Score, simRes));
        }
        await using (var fs = File.Create(Path.Combine(dir, "candidates.json"))) await JsonSerializer.SerializeAsync(fs, rows, Json, ct);

        // ---- Ablation (gleiche Datenbasis: nur Signale, bei denen der Indikator auswertbar ist)
        var abl = new List<SpAblation>();
        var indicators = Enumerable.Range(1, 9).Select(k => ($"c{k}", $"B{k} {SmartPoiEngine.ConfirmationNames[k - 1]}")).Append(("voll", "vorgesehene Bestätigung")).Append(("score3", "Score ≥ 3"));
        foreach (var (sid, _) in SmartPoiEngine.Strategies)
        {
            var sc = cands.Where(c => c.Strategy == sid).ToList();
            foreach (var (indId, label) in indicators)
                for (int xi = 0; xi < Exits.Length; xi++)
                {
                    bool? Val(SpCandidate c) => indId switch { "voll" => c.Full, "score3" => c.Score >= 3, _ => c.Conf[indId[1] - '1'] };
                    var ev = sc.Where(c => Val(c) is not null).ToList();
                    var traded = ev.Where(c => ind[c.Id][xi].Traded).ToList();
                    var pass = traded.Where(c => Val(c) == true).Select(c => ind[c.Id][xi].Net).ToList();
                    var rej = traded.Where(c => Val(c) == false).Select(c => ind[c.Id][xi].Net).ToList();
                    abl.Add(new SpAblation(sid, indId, label, Exits[xi].Id, sc.Count, ev.Count, sc.Count - ev.Count, Side(traded.Select(c => ind[c.Id][xi].Net).ToList()),
                        Side(pass), Side(rej), rej.Count(x => x < 0), rej.Count(x => x > 0)));
                }
        }

        // ---- Score-Test (vorab festgelegt): alle unabhängigen Basissignale, Ausstieg A
        var st = ScoreTest(cands.Where(c => ind[c.Id][0].Traded).Select(c => (c.Score, ind[c.Id][0].Net, c.Session)).ToList());

        // ---- POI-Typen: Berührungsreaktionen und Basissignale (Ausstieg A, unabhängig)
        var typeRows = new List<SpPoiTypeRow>();
        var allTypes = touches.SelectMany(t => t.T.Types).Concat(cands.SelectMany(c => c.ZoneTypes)).Distinct().OrderBy(x => x, StringComparer.Ordinal);
        foreach (var ty in allTypes)
        {
            var ts = touches.Where(t => t.T.Types.Contains(ty)).Select(t => t.T).ToList();
            var first = ts.Where(t => t.TouchNumber == 1).ToList();
            var rep = ts.Where(t => t.TouchNumber > 1).ToList();
            decimal? Rate(List<SpTouchOutcome> xs) => xs.Count > 0 ? Math.Round(100m * xs.Count(x => x.Reaction) / xs.Count, 1) : null;
            var tn = cands.Where(c => c.ZoneTypes.Contains(ty) && ind[c.Id][0].Traded).Select(c => ind[c.Id][0].Net).ToList();
            var side = Side(tn);
            typeRows.Add(new SpPoiTypeRow(ty, SmartPoiEngine.TypeLabel(ty), FamilyOf(ty), ts.Count, Rate(ts),
                ts.Any(x => x.Reaction) ? Math.Round(ts.Where(x => x.Reaction).Average(x => x.Strength ?? 0), 2) : null,
                ts.Count > 0 ? Math.Round(100m * ts.Count(x => x.Broke) / ts.Count, 1) : null, first.Count, Rate(first), rep.Count, Rate(rep),
                side.N, side.Net, side.Expectancy, side.WinRate));
        }

        // ---- Mehrfachtest über alle Zellen (gemeinsames Konto)
        var best = mtCells.Where(c => c.Trades.Count >= 30).OrderByDescending(TStat).FirstOrDefault()?.Key ?? mtCells[0].Key;
        var mt = NyPocAnalytics.SelectionBias(runId, mtCells, best);
        mt = mt with { Notes = new[]
        {
            $"Familie: {mtCells.Count} Zellen (5 Strategien × 13 Varianten × 4 Ausstiege, gemeinsames Konto); {mt.Cells} mit ≥ 30 Trades geprüft. Kandidat = Zelle mit der höchsten t-Statistik.",
            "Die Zellen überlappen stark (gleiche Basissignale, andere Filter/Ausstiege) – der Bootstrap zieht Handelstage für alle Zellen gemeinsam.",
            "t-Test je Trade (Normalapproximation, einseitig, H0: Erwartung ≤ 0). Bonferroni/Holm: FWER, Benjamini-Hochberg: FDR, Reality Check (White 2000, vereinfacht).",
        } };
        var cellStats = mtCells.Select(c => { var v = c.Trades.Select(t => (double)t.Net).ToList(); double mean = v.Count > 0 ? v.Average() : 0, t = TStat(c);
            return new NyPocCellStat(c.Key, v.Count, Math.Round((decimal)mean, 2), Math.Round((decimal)t, 2), Math.Round((decimal)(1 - TradingBot.Quant.Statistics.Stats.NormalCdf(t)), 5)); })
            .OrderByDescending(x => x.T).ToList();

        notes.AddRange(new[]
        {
            "Die 448 Sessions (02.01.–24.11.2026) sind bekannte Forschungsdaten – kein unabhängiger Holdout. Regeln vor dem ersten Lauf festgelegt (docs/SMART_POI_RULES.md).",
            "Signal am 1m-Schluss, Fill zum Open der nächsten 1m-Kerze ± Slippage; berührt eine Kerze Stop und Ziel, zählt der Stop. Keine Tick-Reihenfolge innerhalb der Minute.",
            "London und New York sind Teilmengen des gemeinsamen Kontos (geprüft für Basis und Voll): Sessions überlappen nicht und jede Position schließt vor Sessionende.",
            "Brutto = gleiche Signale ohne Gebühren und ohne Slippage simuliert. Kostenstress 1/2/3 Ticks je Fill.",
            "Ablation und Score-Test nutzen die unabhängige Einzelsimulation jedes Basissignals (ohne Positionssperre); Kennzahlen der Zellen sind sequenziell (max. 1 Position).",
            "Heavy Absorption braucht 100 Kerzen mit Footprint in der Session (ab Minute 100 auswertbar); fehlende Auswertbarkeit wird nie als „nein“ gezählt.",
        });
        var res = new SpRunResult(runId, Iso(DateTimeOffset.UtcNow), Name, RulesDoc, FrozenAt, feeSide, baseSlip, tick, pv, (int)_plan.CloseOutBeforeEnd.TotalMinutes,
            all.Count > 0 ? DayOf(all[0]) : "", all.Count > 0 ? DayOf(all[^1]) : "",
            new SpCoverage(all.Count, all.Count(s => s.W.Key == "London"), all.Count(s => s.W.Key == "NewYork"), withPl, withPn, withComp, missing, zones, cands.Count, touches.Count),
            SmartPoiEngine.Strategies.Select(s => new SpInfo(s.Id, s.Label)).ToList(), Variants,
            Exits.Select(x => new SpInfo(x.Id, SmartPoiSimulator.Spec(x.Exit).Label)).ToList(), cells, mc, abl, st, typeRows, v1, mt, cellStats,
            SmartPoiEngine.UnavailableTypes.Select(x => new SpUnavailable(x.Type, x.Reason))
                .Concat(AtasTwins.Available ? Array.Empty<SpUnavailable>() : new[] { new SpUnavailable("HVN-Zonen, Heavy Absorption (B1)", AtasTwins.MissingReason) })
                .ToList(), notes);
        await using (var fsw = File.Create(Path.Combine(dir, "summary.json"))) await JsonSerializer.SerializeAsync(fsw, res, Json, ct);
        _cache = (runId, res);
        _candCache = (runId, rows);
        return res;
    }

    private static double TStat(NyPocAnalytics.Cell c)
    {
        var v = c.Trades.Select(t => (double)t.Net).ToList();
        if (v.Count < 2) return 0;
        double sd = TradingBot.Quant.Statistics.Stats.StdDevSample(v) ?? 0;
        return sd > 0 ? v.Average() / (sd / Math.Sqrt(v.Count)) : 0;
    }

    private static decimal? Pearson(List<double> a, List<double> b)
    {
        if (a.Count < 3) return null;
        double ma = a.Average(), mb = b.Average(), sab = 0, saa = 0, sbb = 0;
        for (int i = 0; i < a.Count; i++) { sab += (a[i] - ma) * (b[i] - mb); saa += (a[i] - ma) * (a[i] - ma); sbb += (b[i] - mb) * (b[i] - mb); }
        return saa > 0 && sbb > 0 ? Math.Round((decimal)(sab / Math.Sqrt(saa * sbb)), 3) : null;
    }

    private static double[] Ranks(IReadOnlyList<double> xs)
    {
        var idx = Enumerable.Range(0, xs.Count).OrderBy(i => xs[i]).ToArray();
        var r = new double[xs.Count];
        int k = 0;
        while (k < idx.Length)
        {
            int j = k;
            while (j + 1 < idx.Length && xs[idx[j + 1]] == xs[idx[k]]) j++;
            double avg = (k + j) / 2.0 + 1;
            for (int m = k; m <= j; m++) r[idx[m]] = avg;
            k = j + 1;
        }
        return r;
    }

    /// <summary>Vorab festgelegter Score-Test (Regeln Abschnitt 3).</summary>
    public static SpScoreTest ScoreTest(IReadOnlyList<(int Score, decimal Net, string Session)> xs)
    {
        double rho = 0, p = 1;
        if (xs.Count >= 3)
        {
            var rs = Ranks(xs.Select(x => (double)x.Score).ToList()).ToList();
            var rn = Ranks(xs.Select(x => (double)x.Net).ToList()).ToList();
            rho = (double)(Pearson(rs, rn) ?? 0);
            double t = Math.Abs(rho) < 1 ? rho * Math.Sqrt((xs.Count - 2) / (1 - rho * rho)) : Math.Sign(rho) * 1e9;
            p = 1 - TradingBot.Quant.Statistics.Stats.NormalCdf(t);
        }
        string Bucket(int s) => s <= 0 ? "≤ 0" : s >= 4 ? "≥ 4" : s.ToString(Inv);
        decimal? Mean(IEnumerable<decimal> v) { var l = v.ToList(); return l.Count > 0 ? Math.Round(l.Average(), 2) : null; }
        var buckets = new[] { "≤ 0", "1", "2", "3", "≥ 4" }.Select(k =>
        {
            var g = xs.Where(x => Bucket(x.Score) == k).ToList();
            var l = g.Where(x => x.Session == "London").Select(x => x.Net).ToList();
            var n = g.Where(x => x.Session == "NewYork").Select(x => x.Net).ToList();
            return new SpScoreBucket(k, g.Count, Math.Round(g.Sum(x => x.Net), 2), Mean(g.Select(x => x.Net)),
                g.Count > 0 ? Math.Round(100m * g.Count(x => x.Net > 0) / g.Count, 1) : null, l.Count, Mean(l), n.Count, Mean(n));
        }).ToList();
        decimal? hi = Mean(xs.Where(x => x.Score >= 3).Select(x => x.Net)), lo = Mean(xs.Where(x => x.Score < 3).Select(x => x.Net));
        decimal? lh = Mean(xs.Where(x => x.Score >= 3 && x.Session == "London").Select(x => x.Net)), ll = Mean(xs.Where(x => x.Score < 3 && x.Session == "London").Select(x => x.Net));
        decimal? nh = Mean(xs.Where(x => x.Score >= 3 && x.Session == "NewYork").Select(x => x.Net)), nl = Mean(xs.Where(x => x.Score < 3 && x.Session == "NewYork").Select(x => x.Net));
        bool c1 = rho > 0 && p < 0.05;
        bool c2 = hi is > 0 && lo is { } l0 && hi > l0;
        bool c3 = lh is { } a && ll is { } b && nh is { } c && nl is { } d && a > 0 && a > b && c > 0 && c > d;
        bool ok = c1 && c2 && c3;
        var why = new List<string>();
        if (!c1) why.Add($"Spearman ρ = {rho:0.000} (p = {p:0.0000}) – nicht signifikant positiv");
        if (!c2) why.Add("Score ≥ 3 im Mittel nicht netto positiv bzw. nicht besser als Score < 3");
        if (!c3) why.Add("Score ≥ 3 nicht in London UND New York netto positiv und besser als Score < 3");
        return new SpScoreTest("A", xs.Count, Math.Round((decimal)rho, 3), Math.Round((decimal)p, 5), buckets, hi, lo, lh, ll, nh, nl, c1, c2, c3, ok,
            ok ? "Score als Einstiegsfilter angenommen (alle drei Kriterien erfüllt)." : "Score als Einstiegsfilter verworfen: " + string.Join("; ", why) + ". Er bleibt nur Anzeige.");
    }

    private static string FamilyOf(string type) => type switch
    {
        _ when type.StartsWith("prev-london-", StringComparison.Ordinal) && (type.EndsWith("-high", StringComparison.Ordinal) || type.EndsWith("-low", StringComparison.Ordinal)) => "prev-extremes",
        _ when type.StartsWith("prev-ny-", StringComparison.Ordinal) && (type.EndsWith("-high", StringComparison.Ordinal) || type.EndsWith("-low", StringComparison.Ordinal)) => "prev-extremes",
        _ when type.StartsWith("prev-london-", StringComparison.Ordinal) => "prev-london",
        _ when type.StartsWith("prev-ny-", StringComparison.Ordinal) => "prev-ny",
        _ when type.StartsWith("composite-", StringComparison.Ordinal) => "composite",
        "hvn" or "dev-poc" or "dev-vah" or "dev-val" => "dev-profile",
        "ha-sell" or "ha-buy" or "delta-reaction" or "vol-no-progress" => "orderflow",
        _ when type.StartsWith("vwap", StringComparison.Ordinal) || type.StartsWith("avwap", StringComparison.Ordinal) => "vwap",
        _ => "structure",
    };

    // ------------------------------------------------------------------ Lesen
    private static bool ValidId(string id) => id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && id.StartsWith("smartpoi-", StringComparison.Ordinal);

    public SpRunResult? Get(string id)
    {
        if (!ValidId(id)) return null;
        if (_cache is { } c && c.Id == id) return c.R;
        var p = Path.Combine(_outDir, id, "summary.json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        var r = JsonSerializer.Deserialize<SpRunResult>(fs, Json);
        if (r is not null) _cache = (id, r);
        return r;
    }

    public IReadOnlyList<SpRunSummary> List()
    {
        if (!Directory.Exists(_outDir)) return Array.Empty<SpRunSummary>();
        return Directory.GetDirectories(_outDir, "smartpoi-*").OrderByDescending(x => x).Select(d => Get(Path.GetFileName(d))).Where(r => r is not null).Select(r =>
        {
            var best = r!.Cells.OrderByDescending(c => c.Accounts.First(a => a.Key == "Beide").Metrics.Net).First();
            return new SpRunSummary(r.RunId, r.CreatedUtc, $"{De(r.From)} – {De(r.To)}", r.Cells.Count, best.Key, best.Accounts.First(a => a.Key == "Beide").Metrics.Net, r.Coverage.Candidates);
        }).ToList();
        static string De(string d) => d.Length == 10 ? $"{d[8..10]}.{d[5..7]}.{d[..4]}" : d;
    }

    private static bool CellOk(string strategy, string variant, string exit) =>
        SmartPoiEngine.Strategies.Any(s => s.Id == strategy) && Variants.Any(v => v.Id == variant) && Exits.Any(x => x.Id == exit);

    public IReadOnlyList<NyPocTrade>? Trades(string id, string strategy, string variant, string exit)
    {
        if (!ValidId(id) || !CellOk(strategy, variant, exit)) return null;
        var p = Path.Combine(_outDir, id, $"{CellKey(strategy, variant, exit)}.json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        return JsonSerializer.Deserialize<List<NyPocTrade>>(fs, Json);
    }

    public IReadOnlyList<SpSimSkip>? Skips(string id, string strategy, string variant, string exit)
    {
        if (!ValidId(id) || !CellOk(strategy, variant, exit)) return null;
        var p = Path.Combine(_outDir, id, $"{CellKey(strategy, variant, exit)}.skips.json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        return JsonSerializer.Deserialize<List<SpSimSkip>>(fs, Json);
    }

    public IReadOnlyList<SpCandRow>? Candidates(string id, string? strategy)
    {
        if (!ValidId(id)) return null;
        List<SpCandRow>? rows = _candCache is { } c && c.Id == id ? c.C : null;
        if (rows is null)
        {
            var p = Path.Combine(_outDir, id, "candidates.json");
            if (!File.Exists(p)) return null;
            using var fs = File.OpenRead(p);
            rows = JsonSerializer.Deserialize<List<SpCandRow>>(fs, Json) ?? new();
            _candCache = (id, rows);
        }
        return strategy is null ? rows : rows.Where(r => r.Strategy == strategy).ToList();
    }

    /// <summary>
    /// Journal einer Zelle: jedes Basissignal der Strategie mit Entscheidung (gehandelt / abgelehnt / nicht auswertbar / verworfen) und Grund,
    /// dazu das Ergebnis der unabhängigen Einzelsimulation („was wäre passiert“). kind: all | traded | rejected | skipped | na. key = genau ein Signal.
    /// </summary>
    public object? Journal(string id, string strategy, string variant, string exit, string? kind, string? key, int offset, int limit)
    {
        if (!CellOk(strategy, variant, exit)) return null;
        var cands = Candidates(id, strategy);
        var trades = Trades(id, strategy, variant, exit);
        var skips = Skips(id, strategy, variant, exit);
        if (cands is null || trades is null || skips is null) return null;
        var tr = trades.ToDictionary(t => t.ReactionId);
        var sk = skips.GroupBy(x => x.EntryId).ToDictionary(g => g.Key, g => g.First().Reason);
        int xi = Array.FindIndex(Exits, x => x.Id == exit);
        string IndName() => variant switch
        {
            "voll" or "komplett" => "vorgesehene Bestätigung", "score3" => "Score ≥ 3", "basis" => "",
            _ => $"B{variant[1]} {SmartPoiEngine.ConfirmationNames[variant[1] - '1']}",
        };
        (string D, string R) Decide(SpCandRow c)
        {
            if (Passes(variant, c.Full, c.Conf, c.Score))
                return tr.ContainsKey(c.Id) ? ("gehandelt", "") : ("verworfen", sk.GetValueOrDefault(c.Id) ?? "kein Trade");
            if (variant == "score3") return ("abgelehnt", $"Score {c.Score} < 3");
            bool? v = variant is "voll" or "komplett" ? c.Full : c.Conf[variant[1] - '1'];
            if (v is null) return ("nicht auswertbar", $"{IndName()}: Daten reichen nicht");
            if (variant == "komplett" && v == true) return ("abgelehnt", $"Score {c.Score} < 3");
            return ("abgelehnt", $"{IndName()}: nein");
        }
        var rows = cands.Select(c => { var (d, r) = Decide(c); return (c, d, r); }).ToList();
        var counts = rows.GroupBy(x => x.d).ToDictionary(g => g.Key, g => g.Count());
        string? want = kind switch { "traded" => "gehandelt", "rejected" => "abgelehnt", "skipped" => "verworfen", "na" => "nicht auswertbar", _ => null };
        var sel = rows.Where(x => (key is null || x.c.Key == key) && (want is null || x.d == want)).OrderBy(x => x.c.DecidedAt, StringComparer.Ordinal).ToList();
        return new
        {
            total = sel.Count, counts, offset, indicator = IndName(),
            rows = sel.Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 500)).Select(x => new
            {
                id = x.c.Id, key = x.c.Key, session = x.c.Session, day = x.c.Day, side = x.c.Long ? "Long" : "Short", decidedAt = x.c.DecidedAt, bar = x.c.Bar,
                zoneId = x.c.ZoneId, types = x.c.Types, score = x.c.Score, full = x.c.Full, conf = x.c.Conf, touchNumber = x.c.TouchNumber, stop = x.c.Stop,
                decision = x.d, reason = x.r, net = tr.TryGetValue(x.c.Id, out var t) ? t.Net : (decimal?)null,
                whatIf = xi >= 0 && xi < x.c.Ind.Count ? x.c.Ind[xi] : null,
            }),
        };
    }

    /// <summary>Trade einer Zelle mit Stopänderungen (Einzeltrade neu simuliert – identisch, weil die Ausführung eines Einstiegs nicht von der Reihenfolge abhängt).</summary>
    public async Task<object?> Trade(string id, string strategy, string variant, string exit, int rid, CancellationToken ct)
    {
        var run = Get(id);
        var tr = Trades(id, strategy, variant, exit)?.FirstOrDefault(t => t.ReactionId == rid);
        var cand = Candidates(id, strategy)?.FirstOrDefault(c => c.Id == rid);
        if (run is null || tr is null || cand is null) return null;
        var (instrument, _, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        var all = Sessions(instrument.Symbol);
        var s = all.FirstOrDefault(x => x.W.Key == tr.Session && DayOf(x) == tr.Day);
        if (s is null) return null;
        var ex = Exits.First(x => x.Id == exit).Exit;
        var ix = SmartPoiSimulator.Index(s.Bars);
        var sim = new SmartPoiSimulator(run.TickSize, run.PointValue, run.FeePerSide, run.SlippageTicks).Simulate(new SpSimSession(s.Bars, s.W.CloseOutUtc, Array.Empty<SpSimEntry>()),
            ix.TryGetValue(DateTimeOffset.Parse(cand.DecidedAt, Inv), out var k) ? k : -1,
            new SpSimEntry(cand.Id, cand.Long, cand.Stop, cand.TargetC, DateTimeOffset.Parse(cand.DecidedAt, Inv), cand.Day), ex, out _);
        return new
        {
            trade = tr, candidate = cand, exitLabel = SmartPoiSimulator.Spec(ex).Label,
            stopChanges = sim?.StopChanges.Select(x => new { at = Iso(x.At), effectiveFrom = Iso(x.EffectiveFrom), x.From, x.To, x.Text }) ?? Enumerable.Empty<object>(),
            consistent = sim is not null && sim.Net == tr.Net && Iso(sim.ExitUtc) == tr.ExitUtc,
        };
    }

    /// <summary>Replay-Daten einer Session: Kerzen + Merkmale, Swings, HA, Divergenzen, Zonen mit Ereignissen, alle Kandidaten mit Entscheidungsspur.</summary>
    public async Task<object?> Session(string session, string day, CancellationToken ct)
    {
        if (session is not ("London" or "NewYork") || !DateOnly.TryParseExact(day, "yyyy-MM-dd", Inv, DateTimeStyles.None, out _)) return null;
        var (instrument, _, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        var all = Sessions(instrument.Symbol);
        int idx = all.FindIndex(x => x.W.Key == session && DayOf(x) == day);
        if (idx < 0) return null;
        var s = all[idx];
        var map = Footprint(s);
        int cid = 0;
        var r = SmartPoiEngine.Run(Input(idx, all, instrument.TickSize, map), ref cid);
        var f = r.F;
        decimal G(decimal x) => Math.Floor(x / _grid) * _grid;
        decimal? R2(decimal? x) => x is { } v ? Math.Round(v, 2) : null;
        var divs = new List<object>();
        for (int i = 0; i < s.Bars.Count; i++)
        {
            if (f.DeltaDivLong[i]) divs.Add(new { bar = i, kind = "delta", side = "Long" });
            if (f.DeltaDivShort[i]) divs.Add(new { bar = i, kind = "delta", side = "Short" });
            if (f.CvdDivLong[i]) divs.Add(new { bar = i, kind = "cvd", side = "Long" });
            if (f.CvdDivShort[i]) divs.Add(new { bar = i, kind = "cvd", side = "Short" });
        }
        return new
        {
            session, day, grid = _grid, rawTick = instrument.TickSize, startUtc = Iso(s.W.StartUtc), endUtc = Iso(s.W.EndUtc), closeOutUtc = Iso(s.W.CloseOutUtc),
            note = "1m-OHLC und Original-Footprint; alle Werte je Kerze am Schluss bekannt. Zonen nur über Ereignisse bis zur Uhr. Reihenfolge innerhalb der Minute nicht belegt.",
            unavailable = r.Unavailable,
            bars = s.Bars.Select((b, i) => new
            {
                t = Iso(b.OpenTime), open = b.Open, high = b.High, low = b.Low, close = b.Close, volume = f.Volume[i], delta = f.Delta[i], cvd = f.Cvd[i], vwap = R2(f.Vwap[i]),
                sd = R2(f.Sd[i]), devPoc = f.DevPoc[i], devVah = f.DevVah[i], devVal = f.DevVal[i], avwapHigh = R2(f.AvwapHigh[i]), avwapLow = R2(f.AvwapLow[i]),
                atrz = Math.Round(f.Atrz[i], 2), trend5 = f.Trend5[i], haEvaluable = f.HaEvaluable[i],
                rows = map.TryGetValue(b.OpenTime, out var fp) ? fp.Levels.GroupBy(x => G(x.Price)).OrderBy(g => g.Key).Select(g => new[] { g.Key, g.Sum(x => x.Bid), g.Sum(x => x.Ask) }).ToList() : null,
            }),
            swings = r.Swings.Select(x => new { bar = x.Bar, high = x.High, price = x.Price, confirmBar = x.ConfirmBar }),
            ha = f.Ha.SelectMany(x => x).Select(m => new { bar = m.Bar, side = m.Side, price = m.Price, volume = m.Volume, threshold = Math.Round(m.Threshold, 1) }),
            divergences = divs,
            zones = r.Zones.Select(z => new
            {
                id = z.Id, createdBar = z.CreatedBar, createdAt = Iso(z.CreatedAt), low = z.Low, high = z.High, status = z.Status, invalidReason = z.InvalidReason, invalidBar = z.InvalidBar,
                members = z.Members.Select(m => new { type = m.Type, family = m.Family, label = m.Label, low = m.Low, high = m.High, knownBar = m.KnownBar, knownAt = Iso(m.KnownAt), ageDays = m.AgeDays }),
                events = z.Events.Select(e => new { bar = e.Bar, kind = e.Kind, status = e.Status, text = e.Text, low = e.Low, high = e.High, strength = e.Strength, touch = e.Touch }),
            }),
            candidates = r.Candidates.Select(c => new
            {
                key = $"{c.Strategy}|{c.Session}|{c.Day}|{c.Bar}", strategy = c.Strategy, side = c.Long ? "Long" : "Short", bar = c.Bar, decidedAt = Iso(c.DecidedAt), zoneId = c.ZoneId,
                dynamic = c.DynamicZone, zoneLow = c.ZoneLow, zoneHigh = c.ZoneHigh, types = c.ZoneTypes, families = c.ZoneFamilies, touchNumber = c.TouchNumber, stop = c.Stop,
                targetC = c.TargetC, full = c.Full, fullText = c.FullText, conf = c.Conf, score = c.Score, scoreParts = c.ScoreParts, facts = c.Facts,
            }),
        };
    }
}
