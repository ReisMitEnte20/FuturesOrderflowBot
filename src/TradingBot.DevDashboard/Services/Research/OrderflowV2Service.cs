using System.Globalization;
using System.Text.Json;
using TradingBot.Application.MarketState.Parity;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Application.Strategies.Research.OrderflowV2;
using TradingBot.Application.Strategies.Research.SmartPoi;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Research;

// Smart Orderflow V2 – Adaptive POI Trader (docs/SMART_ORDERFLOW_V2_RULES.md). 22 vorab festgelegte Primärkonfigurationen, Ausstiegsanalyse
// (gleiche Einstiege, dann Portfolio), Regime-/POI-/Indikator-Auswertung, Robustheit, Mehrfachtest inkl. früherer Suchen, Risiko-Beispielszenarien.
// Ergebnisse unter artifacts/strategy-research/ofv2-runs (gitignored). Nur Simulation – keine Orders, kein Broker.

public sealed record OfV2Request(string? From = null, string? To = null, string? Sessions = null, decimal? SlippageTicks = null, string? Config = null,
    string? Exit = null, string? Risk = null, int? Contracts = null);
public sealed record OfV2Side(int N, decimal Net, decimal? Expectancy, decimal? WinRate, decimal? ProfitFactor);
public sealed record OfV2Account(string Key, string Label, int Sessions, int Trades, decimal? TradesPerSession, NyPocMetrics Metrics);
public sealed record OfV2Criterion(string Name, bool Pass, string Text);
public sealed record OfV2Window(string Key, int Trades, decimal Net);
public sealed record OfV2Cell(string Id, int No, string Label, string Strategy, string Group, string Exit, int Signals, IReadOnlyList<OfV2Account> Accounts,
    decimal GrossNet, decimal FeesTotal, decimal SlippageTotal, IReadOnlyList<NyPocCost> CostStress, decimal FlatCostNet, IReadOnlyDictionary<int, decimal> WithoutBestDays,
    IReadOnlyList<NyPocPeriodRow> Monthly, IReadOnlyList<OfV2Window> Thirds, IReadOnlyList<OfV2Window> Rolling3M, OfV2Side Long, OfV2Side Short,
    IReadOnlyDictionary<string, int> Skips, decimal? ProfitConcentration, IReadOnlyDictionary<string, OfV2Side> ByRegime, IReadOnlyList<NyPocDayRow> Daily,
    decimal RawP, decimal HolmP, decimal HistoryBonferroniP, IReadOnlyList<OfV2Criterion> Criteria, bool Convincing, decimal? CorrV1);
public sealed record OfV2ExitRow(string Config, string Exit, string Label, int N, decimal Net, decimal? Expectancy, decimal? WinRate, decimal? ProfitFactor,
    decimal? AvgGivebackR, int Ambiguous, int Skipped);
public sealed record OfV2ExitSeq(string Config, string Exit, int Trades, decimal Net, decimal? ProfitFactor, decimal MaxDrawdown, decimal? Expectancy);
public sealed record OfV2Excursion(string Config, int N, decimal? AvgMfeR, decimal? AvgMaeR, decimal? MedianMfeR, IReadOnlyList<decimal?> ReachPct,
    IReadOnlyList<decimal?> MedianMinutes, int TrailLostWinners, int TrailPreventedLosses, decimal? AvgGivebackV1R);
public sealed record OfV2RegimeValue(string Base, string Filtered, OfV2Side BaseSeq, OfV2Side FilteredSeq, decimal BaseMaxDd, decimal FilteredMaxDd, OfV2Side Excluded);
public sealed record OfV2Bucket(string Group, string Key, OfV2Side Side);
public sealed record OfV2IndicatorRow(string Strategy, string Indicator, string Name, OfV2Side Yes, OfV2Side No, int NotAvailable, decimal? Difference);
public sealed record OfV2RiskRow(string Scenario, string Config, string Description, int Trades, decimal Net, decimal MaxDrawdown, decimal? ProfitFactor,
    int MaxContracts, IReadOnlyDictionary<string, int> Skips);
public sealed record OfV2Sensitivity(string Parameter, string Value, string Config, int Trades, decimal Net, decimal? ProfitFactor);
public sealed record OfV2Coverage(int Sessions, int London, int NewYork, int Signals, int MissingFootprintMinutes, int Zones, IReadOnlyDictionary<string, int> RegimeMinutes,
    IReadOnlyDictionary<string, int> NotEvaluable);
public sealed record OfV2ConfigInfo(string Id, int No, string Label, string Strategy, string Group, string Exit);
public sealed record OfV2Row(int Id, string Strategy, string Variant, string Session, string Day, bool Long, int Bar, string DecidedAt, decimal RefPrice, decimal Stop,
    decimal? OppTarget, string Regime, V2Zone Zone, string Of, bool Gap, IReadOnlyList<decimal?> Ind, IReadOnlyList<int?> ToR, decimal? MfeR, decimal? MaeR, decimal? Atr = null);
public sealed record OfV2RunResult(string RunId, string CreatedUtc, string Strategy, string RulesDoc, string FrozenAt, bool Standard, OfV2Request Request,
    decimal FeePerSide, int SlippageTicks, decimal TickSize, decimal PointValue, string From, string To, OfV2Coverage Coverage, IReadOnlyList<OfV2ConfigInfo> Configs,
    IReadOnlyList<OfV2Cell> Cells, IReadOnlyDictionary<string, NyPocMonteCarlo> MonteCarlo, IReadOnlyList<OfV2ExitRow> Exits, IReadOnlyList<OfV2ExitSeq> ExitPortfolio,
    IReadOnlyList<OfV2Excursion> Excursions, IReadOnlyList<OfV2RegimeValue> RegimeValue, IReadOnlyList<OfV2Bucket> Poi, IReadOnlyList<OfV2IndicatorRow> Indicators,
    IReadOnlyList<OfV2RiskRow> Risk, IReadOnlyList<OfV2Sensitivity> Sensitivity, NyPocSelectionBias MultipleTesting, int HistoryCells, string V1Check,
    OfV2Cell? Selected, IReadOnlyList<string> Unavailable, IReadOnlyList<string> Notes);
public sealed record OfV2RunSummary(string RunId, string CreatedUtc, string Period, bool Standard, string Best, decimal BestNet, int Signals, int Convincing);

public sealed partial class OrderflowV2Service
{
    public const string Name = "Smart Orderflow V2 – Adaptive POI Trader", RulesDoc = "docs/SMART_ORDERFLOW_V2_RULES.md", FrozenAt = "2026-12-06";
    public const int PriorHistoryCells = 1943;
    public static readonly V2Exit[] AllExits = { V2Exit.V1, V2Exit.T5, V2Exit.T10, V2Exit.T15, V2Exit.T30, V2Exit.R2T30, V2Exit.Opp, V2Exit.Trail, V2Exit.Free };
    private static readonly string[] S1Levels = { "ny-poc", "ny-vah", "ny-val", "london-poc", "london-vah", "london-val" };
    private static readonly (string Key, string Label)[] AccountKeys = { ("London", "London"), ("NewYork", "New York"), ("Beide", "London + New York") };

    /// <summary>Die 22 Primärkonfigurationen (Reihenfolge = Versuchsplan).</summary>
    public static readonly OfV2ConfigInfo[] Configs = BuildConfigs();
    private static OfV2ConfigInfo[] BuildConfigs()
    {
        var l = new List<OfV2ConfigInfo>();
        int no = 1;
        string[] s1Names = { "Vor-NY POC (V1, Kontrolle)", "Vor-NY VAH", "Vor-NY VAL", "Vor-London POC", "Vor-London VAH", "Vor-London VAL" };
        for (int k = 0; k < 6; k++) l.Add(new($"s1-{S1Levels[k]}", no++, $"S1 {s1Names[k]}", "S1", "S1 NY POC Reaction", "V1"));
        foreach (var (v, n) in new[] { ("voll", "voll"), ("ha", "nur HA"), ("div", "nur Divergenz") }) l.Add(new($"s2-{v}", no++, $"S2 {n}", "S2", "S2 Absorption Trap", "Opp"));
        foreach (var (v, n) in new[] { ("any", "alle Level"), ("vwap", "VWAP"), ("hvn", "HVN"), ("retest", "Ausbruch-Retest") }) l.Add(new($"s3-{v}", no++, $"S3 {n}", "S3", "S3 Trend Continuation", "V1"));
        foreach (var (v, n) in new[] { ("voll", "voll"), ("ohne-volumen", "ohne Volumen"), ("ohne-delta", "ohne Delta") }) l.Add(new($"s4-{v}", no++, $"S4 {n}", "S4", "S4 Breakout Acceptance", "Opp"));
        l.Add(new("r-s1", no++, "S1 V1 + Seitwärts", "S1", "Regime-Filter", "V1"));
        l.Add(new("r-s2", no++, "S2 voll + Seitwärts", "S2", "Regime-Filter", "Opp"));
        l.Add(new("r-s3", no++, "S3 alle Level + Trend in Richtung", "S3", "Regime-Filter", "V1"));
        l.Add(new("r-s4", no++, "S4 voll + Trend/Volatilitätsausbruch", "S4", "Regime-Filter", "Opp"));
        l.Add(new("router", no++, "Router (Regime → Strategie)", "Router", "Portfolio", "je Strategie"));
        l.Add(new("portfolio", no++, "Portfolio ohne Regime (1, 7, 10, 14)", "Portfolio", "Portfolio", "je Strategie"));
        return l.ToArray();
    }

    public static V2Exit PrimaryExit(string strategy) => strategy is "S2" or "S4" ? V2Exit.Opp : V2Exit.V1;
    private static int Priority(string strategy) => strategy switch { "S1" => 0, "S2" => 1, "S4" => 2, _ => 3 };

    /// <summary>Regime-Hypothese des Routers: erlaubt die Strategie in diesem Regime und in dieser Richtung?</summary>
    public static bool RegimeAllows(string strategy, string regime, bool lg) => strategy switch
    {
        "S1" or "S2" => regime == MarketRegimeEngine.Range,
        "S3" => regime == (lg ? MarketRegimeEngine.Bull : MarketRegimeEngine.Bear),
        "S4" => regime == (lg ? MarketRegimeEngine.Bull : MarketRegimeEngine.Bear) || regime == MarketRegimeEngine.Vol,
        _ => false,
    };

    /// <summary>Gehört ein Signal zur Konfiguration? (Regime aus <paramref name="regime"/>, damit Sensitivitätsläufe andere Regime einsetzen können.)</summary>
    public static bool InConfig(string config, OfV2Row r, string? regime = null)
    {
        string rg = regime ?? r.Regime;
        return config switch
        {
            _ when config.StartsWith("s1-", StringComparison.Ordinal) => r.Strategy == "S1" && r.Variant == config[3..],
            _ when config.StartsWith("s2-", StringComparison.Ordinal) => r.Strategy == "S2" && r.Variant == config[3..],
            _ when config.StartsWith("s3-", StringComparison.Ordinal) => r.Strategy == "S3" && r.Variant == config[3..],
            _ when config.StartsWith("s4-", StringComparison.Ordinal) => r.Strategy == "S4" && r.Variant == config[3..],
            "r-s1" => InConfig("s1-ny-poc", r) && RegimeAllows("S1", rg, r.Long),
            "r-s2" => InConfig("s2-voll", r) && RegimeAllows("S2", rg, r.Long),
            "r-s3" => InConfig("s3-any", r) && RegimeAllows("S3", rg, r.Long),
            "r-s4" => InConfig("s4-voll", r) && RegimeAllows("S4", rg, r.Long),
            "router" => InConfig("r-s1", r, rg) || InConfig("r-s2", r, rg) || InConfig("r-s3", r, rg) || InConfig("r-s4", r, rg),
            "portfolio" => InConfig("s1-ny-poc", r) || InConfig("s2-voll", r) || InConfig("s3-any", r) || InConfig("s4-voll", r),
            _ => false,
        };
    }

    /// <summary>Portfolio: gleichzeitige Signale → nur die höchste Priorität (S1 &gt; S2 &gt; S4 &gt; S3), dann Zeitfolge mit max. 1 Position.</summary>
    public static List<OfV2Row> Prioritize(IEnumerable<OfV2Row> rows) =>
        rows.GroupBy(r => r.DecidedAt).Select(g => g.OrderBy(r => Priority(r.Strategy)).ThenBy(r => r.Id).First()).ToList();

    private readonly BacktestApiService _bt;
    private readonly TradingSessionSchedule _plan;
    private readonly string _candleDir, _footprintDir, _outDir;
    private readonly decimal _grid;
    private readonly SemaphoreSlim _one = new(1, 1);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private (string Id, OfV2RunResult R)? _cache;
    private (string Id, List<OfV2Row> Rows)? _rowCache;
    private List<Sess>? _sessions;
    private readonly Dictionary<string, IReadOnlyDictionary<decimal, decimal>?> _vol = new();

    public OrderflowV2Service(BacktestApiService bt, TradingSessionSchedule plan, string candleDir, string footprintDir, string outDir, int scale1m)
    {
        _bt = bt; _plan = plan; _candleDir = candleDir; _footprintDir = footprintDir; _outDir = outDir;
        _grid = 0.25m * (scale1m > 0 ? scale1m : 4);
    }

    private sealed record Sess(PlannedSessionWindow W, List<Candle> Bars);
    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss'Z'", Inv);
    private static string DayOf(Sess s) => s.W.Day.ToString("yyyy-MM-dd", Inv);
    public bool Running => _one.CurrentCount == 0;

    public async Task<OfV2RunResult> RunAsync(OfV2Request req, CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein Smart-Orderflow-V2-Lauf.");
        try { return await Task.Run(() => RunCore(req, ct), ct); }
        finally { _one.Release(); }
    }

    // ------------------------------------------------------------------ Daten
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
        OrderflowVariantService.Load(_fpOverride.TryGetValue(s.W.Id, out var fo) ? fo : Path.Combine(_footprintDir, $"{s.W.Key}_{s.W.Day:yyyy-MM-dd}.json.gz"));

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

    /// <summary>Vorsession des vorherigen Wochentags (wie V1) als Profilquelle für S1.</summary>
    private PoiSessionData? PrevWeekday(Dictionary<(string, DateOnly), Sess> byKey, string key, DateOnly day)
    {
        var pd = NyPocReactionV1.PreviousWeekday(day);
        if (!byKey.TryGetValue((key, pd), out var s)) return null;
        return new PoiSessionData(key, pd, s.W.StartUtc, s.W.EndUtc, s.Bars.Max(b => b.High), s.Bars.Min(b => b.Low), Volume(s));
    }

    private static List<IReadOnlyList<FiveBar>> Prior(Dictionary<string, List<IReadOnlyList<FiveBar>>> hist, string key) =>
        hist.TryGetValue(key, out var l) ? l : new List<IReadOnlyList<FiveBar>>();

    /// <summary>Eine Session vollständig auswerten (auch für das Replay): Engine, Regime, Signale S1–S4.</summary>
    private (V2Context Ctx, List<V2Signal> Signals) Evaluate(int idx, List<Sess> all, Dictionary<(string, DateOnly), Sess> byKey, decimal tick,
        Dictionary<DateTimeOffset, MinuteFootprint> map, IReadOnlyList<IReadOnlyList<FiveBar>> prior, ref int id, V2Params? p = null, RegimeParams? rp = null,
        Dictionary<string, int>? na = null, Dictionary<string, int>? counts = null)
    {
        void Cnt(string k, int n = 1) { if (counts is not null) counts[k] = counts.GetValueOrDefault(k) + n; }
        var s = all[idx];
        var inp = Input(idx, all, tick, map);
        int cid = 0;
        var r = SmartPoiEngine.Run(inp, ref cid);
        var regimes = MarketRegimeEngine.Run(s.Bars, r.F.Volume, r.F.Vwap, r.F.DevPoc, _grid, s.W.StartUtc, prior, rp);
        var ctx = new V2Context(inp, r, regimes);
        var sig = new List<V2Signal>();
        // S1: V1-Detektor je Level (vorheriger Wochentag), unverändert
        var (levels, _) = PoiCatalog.StaticLevels(PrevWeekday(byKey, "London", s.W.Day), PrevWeekday(byKey, "NewYork", s.W.Day), tick, _grid);
        var barByClose = new Dictionary<DateTimeOffset, int>();
        for (int k = 0; k < s.Bars.Count; k++) barByClose[s.Bars[k].CloseTime] = k;
        foreach (var lt in S1Levels)
        {
            var lvl = levels.FirstOrDefault(x => x.Type == lt);
            if (lvl is null) continue;
            if (counts is not null)
            {
                Cnt($"zone:S1-{lt}");
                bool prevTouch = false;
                foreach (var b in s.Bars) { bool t = b.Low <= lvl.Upper && b.High >= lvl.Lower; if (t && !prevTouch) Cnt($"touch:S1-{lt}"); prevTouch = t; }
            }
            foreach (var rx in new PoiReactionDetector(tick, _grid, dynamicLevels: false).Run(s.W, s.Bars, t => map.GetValueOrDefault(t), new[] { lvl }))
            {
                Cnt($"cand:S1-{lt}");
                if (rx.Status != "bestätigt" || !barByClose.TryGetValue(rx.DecidedAt, out var i)) continue;
                Cnt($"conf:S1-{lt}");
                bool lg = rx.Direction == "Long";
                var zone = ctx.Describe(i, lg, null, $"lvl:{lt}", lvl.Lower, lvl.Upper, new[] { "prev-" + lt }, false, overlap: true);
                var facts = new List<V2Fact>
                {
                    new("Level", $"{lvl.Label} {lvl.Lower.ToString("0.##", Inv)}–{lvl.Upper.ToString("0.##", Inv)} ({lvl.Profile})", "ja"),
                    new("Reaktion", $"Setup {rx.Setup}: " + (rx.Setup == "A" ? "Berührung → Rückeroberung → Schluss jenseits deren Extrem" : "Durchbruch → Rücktest hält → Schluss jenseits des Rücktest-Extrems") + " (V1-Regel)", "ja"),
                };
                sig.Add(new V2Signal(id++, "S1", lt, s.W.Key, DayOf(s), lg, i, rx.DecidedAt, rx.BarClose, rx.Stop, ctx.NextOpposite(i, lg, s.Bars[i].Close, null),
                    regimes[i].Regime, zone, ctx.Evidence(i, lg, lvl.Lower, lvl.Upper, zone.Types), facts, false, r.F.Atr14[i]));
            }
        }
        Dictionary<string, int>? cand = counts is null ? null : new();
        var s24 = OrderflowV2Engine.Run(ctx, ref id, p, na, cand);
        if (counts is not null)
        {
            foreach (var (k, v) in cand!) Cnt($"cand:{k}", v);
            foreach (var g in s24) Cnt($"conf:{g.Strategy}-{g.Variant}");
            Cnt("zone:SmartPoi", r.Zones.Count);
            Cnt("touch:SmartPoi", r.Zones.Sum(z => z.Events.Count(e => e.Kind == "Berührung")));
        }
        sig.AddRange(s24);
        return (ctx, sig);
    }

    private static string OfCode(IReadOnlyList<OfItem> xs) => new(xs.Select(x => x.Status == "ja" ? 'j' : x.Status == "nein" ? 'n' : '-').ToArray());

    private static NyPocTrade ToTrade(OfV2Row r, V2SimTrade t) => new(r.Id, r.Session, r.Day, t.Long ? "Long" : "Short", $"{r.Strategy} {r.Variant}", t.Qty,
        Iso(t.EntryUtc), t.Entry, t.InitialStop, t.Target, Iso(t.ExitUtc), t.Exit, t.ExitReason, t.Ambiguous, t.Gross, t.Fees, t.Net, t.RPoints, t.MfePoints, t.MaePoints, t.PlannedRisk);

    private static OfV2Side Side(IReadOnlyCollection<decimal> nets)
    {
        decimal gp = nets.Where(x => x > 0).Sum(), gl = -nets.Where(x => x < 0).Sum();
        return new(nets.Count, Math.Round(nets.Sum(), 2), nets.Count > 0 ? Math.Round(nets.Average(), 2) : null,
            nets.Count > 0 ? Math.Round(100m * nets.Count(x => x > 0) / nets.Count, 1) : null, gl > 0 ? Math.Round(gp / gl, 2) : null);
    }

    private static decimal OneSidedP(IReadOnlyList<decimal> nets)
    {
        if (nets.Count < 2) return 1m;
        var v = nets.Select(x => (double)x).ToList();
        double sd = TradingBot.Quant.Statistics.Stats.StdDevSample(v) ?? 0;
        double t = sd > 0 ? v.Average() / (sd / Math.Sqrt(v.Count)) : 0;
        return Math.Round((decimal)(1 - TradingBot.Quant.Statistics.Stats.NormalCdf(t)), 6);
    }

    // ------------------------------------------------------------------ Lauf
    private async Task<OfV2RunResult> RunCore(OfV2Request req, CancellationToken ct)
    {
        var (instrument, fee, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal feeSide = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
        decimal tick = instrument.TickSize, pv = instrument.PointValue;
        int baseSlip = (int)Math.Round(req.SlippageTicks ?? fee.EstimatedSlippageTicks);
        string sel = req.Sessions is "London" or "NewYork" ? req.Sessions : "Beide";
        DateOnly? from = DateOnly.TryParseExact(req.From ?? "", "yyyy-MM-dd", Inv, DateTimeStyles.None, out var f0) ? f0 : null;
        DateOnly? to = DateOnly.TryParseExact(req.To ?? "", "yyyy-MM-dd", Inv, DateTimeStyles.None, out var t0) ? t0 : null;
        var full = Sessions(instrument.Symbol);
        var byKey = full.ToDictionary(s => (s.W.Key, s.W.Day));
        bool InScope(Sess s) => (sel == "Beide" || s.W.Key == sel) && (from is null || s.W.Day >= from) && (to is null || s.W.Day <= to);
        bool standard = sel == "Beide" && from is null && to is null && baseSlip == (int)Math.Round(fee.EstimatedSlippageTicks);

        // Sensitivitäts-Parameter (nur beschreibend)
        var sens = new (string Param, string Value, V2Params P, RegimeParams? R)[]
        {
            ("S2 Swing-Toleranz × ATRz", "0,15", new V2Params(S2SwingTolAtr: 0.15m), null), ("S2 Swing-Toleranz × ATRz", "0,35", new V2Params(S2SwingTolAtr: 0.35m), null),
            ("S3 Pullback-Fenster (Kerzen)", "2", new V2Params(S3TouchBars: 2), null), ("S3 Pullback-Fenster (Kerzen)", "4", new V2Params(S3TouchBars: 4), null),
            ("S4 Volumenfaktor", "1,25", new V2Params(S4VolMult: 1.25m), null), ("S4 Volumenfaktor", "1,75", new V2Params(S4VolMult: 1.75m), null),
            ("S4 Raum × R", "1,0", new V2Params(S4RoomR: 1.0m), null), ("S4 Raum × R", "2,0", new V2Params(S4RoomR: 2.0m), null),
            ("Regime Steigung Trend", "0,10", new V2Params(), new RegimeParams(SlopeTrend: 0.10m)), ("Regime Steigung Trend", "0,20", new V2Params(), new RegimeParams(SlopeTrend: 0.20m)),
            ("Regime relVol Ausbruch", "1,5", new V2Params(), new RegimeParams(RelVolBreakout: 1.5m)), ("Regime relVol Ausbruch", "2,1", new V2Params(), new RegimeParams(RelVolBreakout: 2.1m)),
        };

        // ---- Engine je Session (chronologisch; Vorsessions für relVol aus derselben Historie)
        var rows = new List<OfV2Row>();
        var sensRows = sens.Select(_ => new List<OfV2Row>()).ToArray();
        var sessions = new List<Sess>();
        var hist = new Dictionary<string, List<IReadOnlyList<FiveBar>>>();
        var regimeMinutes = MarketRegimeEngine.All.ToDictionary(x => x, _ => 0);
        var na = new Dictionary<string, int>();
        var sim1 = new OrderflowV2Simulator(tick, pv, feeSide, baseSlip);
        int id = 1, missing = 0, zones = 0;
        var sensIds = Enumerable.Repeat(1, sens.Length).ToArray();
        for (int idx = 0; idx < full.Count; idx++)
        {
            ct.ThrowIfCancellationRequested();
            var s = full[idx];
            bool scope = InScope(s);
            var map = Footprint(s);
            _vol[s.W.Id] = VolumeOf(map);
            var prior = Prior(hist, s.W.Key);
            if (scope)
            {
                var (ctx, sig) = Evaluate(idx, full, byKey, tick, map, prior, ref id, null, null, na);
                sessions.Add(s);
                missing += ctx.Input.Fps.Count(x => x is null);
                zones += ctx.Result.Zones.Count;
                foreach (var rg in ctx.Regimes) regimeMinutes[rg.Regime]++;
                var ix = OrderflowV2Simulator.Index(s.Bars);
                foreach (var g in sig) rows.Add(Row(g, s, ix, sim1));
                for (int q = 0; q < sens.Length; q++)
                {
                    if (sens[q].R is null)
                    {
                        // fortlaufende IDs je Variante über alle Sessions (Seq schlüsselt nach Id)
                        foreach (var g in OrderflowV2Engine.Run(ctx, ref sensIds[q], sens[q].P)) sensRows[q].Add(Row(g, s, ix, null));
                    }
                    else
                    {
                        var alt = MarketRegimeEngine.Run(s.Bars, ctx.Result.F.Volume, ctx.Result.F.Vwap, ctx.Result.F.DevPoc, _grid, s.W.StartUtc, prior, sens[q].R);
                        foreach (var g in sig) sensRows[q].Add(Row(g with { Regime = alt[g.Bar].Regime }, s, ix, null));
                    }
                }
            }
            var fives = MarketRegimeEngine.FiveBars(s.Bars, s.Bars.Select(b => map.TryGetValue(b.OpenTime, out var m) ? (decimal?)(m.Ask + m.Bid) : null).ToList(), s.W.StartUtc);
            if (!hist.TryGetValue(s.W.Key, out var hl)) hist[s.W.Key] = hl = new();
            hl.Add(fives);
        }
        var sessById = sessions.ToDictionary(s => s.W.Id);
        var rowsBySess = rows.GroupBy(r => $"{r.Session}:{r.Day}").ToDictionary(g => g.Key, g => g.ToList());
        List<string> DaysOf(string acc) => sessions.Where(s => acc == "Beide" || s.W.Key == acc).Select(DayOf).Distinct().ToList();
        int SessCount(string acc) => sessions.Count(s => acc == "Beide" || s.W.Key == acc);
        var daysAll = DaysOf("Beide");

        List<OfV2Row> Select(string config, IReadOnlyList<OfV2Row> src)
        {
            var xs = src.Where(r => InConfig(config, r)).ToList();
            return config is "router" or "portfolio" ? Prioritize(xs) : xs;
        }
        (List<NyPocTrade> T, List<V2SimSkip> S) Seq(IReadOnlyList<OfV2Row> sel0, Func<OfV2Row, V2Exit> exitOf, decimal feeS, decimal slip, V2RiskModel? risk = null)
        {
            var sim = new OrderflowV2Simulator(tick, pv, feeS, slip);
            var byId = sel0.ToDictionary(r => r.Id);
            var bySess = sel0.GroupBy(r => $"{r.Session}:{r.Day}").ToDictionary(g => g.Key, g => g.ToList());
            var ss = sessions.Select(s => new V2SimSession(s.Bars, s.W.CloseOutUtc, (bySess.GetValueOrDefault(s.W.Id) ?? new()).Select(Entry).ToList()));
            var (tr, sk) = sim.RunSequential(ss, e => exitOf(byId[e.Id]), risk);
            return (tr.Select(t => ToTrade(byId[t.EntryId], t)).ToList(), sk);
        }
        V2Exit Prim(OfV2Row r) => PrimaryExit(r.Strategy);

        var runId = $"ofv2-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}";
        var dir = Path.Combine(_outDir, runId);
        Directory.CreateDirectory(dir);
        var notes = new List<string>();

        // ---- V1-Gegenprobe: S1 V1 mit dem Original-Simulator (PoiTradeSimulator, Fix 2R)
        var v1Rows = Select("s1-ny-poc", rows);
        var v1Orig = new PoiTradeSimulator(tick, pv, feeSide, baseSlip, NyPocReactionV1.RMultiple).RunSequential(sessions.Select(s => new PoiSimSession(s.Bars, s.W.CloseOutUtc,
            (rowsBySess.GetValueOrDefault(s.W.Id) ?? new()).Where(r => InConfig("s1-ny-poc", r)).Select(r => new PoiSimEntry(r.Id, r.Long, r.Stop, DateTimeOffset.Parse(r.DecidedAt, Inv), r.RefPrice, r.Day)).ToList())),
            PoiExitPlan.Fixed2R, new PoiRiskModel()).Trades;
        var v1Mine = Seq(v1Rows, Prim, feeSide, baseSlip).T;
        string v1Check = $"V1 mit Original-Simulator: {v1Orig.Count} Trades, {Math.Round(v1Orig.Sum(t => t.Net), 2).ToString("0.00", Inv)} USD; V2-Simulator (Ausstieg V1): {v1Mine.Count} Trades, " +
            $"{Math.Round(v1Mine.Sum(t => t.Net), 2).ToString("0.00", Inv)} USD – {(v1Orig.Count == v1Mine.Count && Math.Round(v1Orig.Sum(t => t.Net), 2) == Math.Round(v1Mine.Sum(t => t.Net), 2) ? "identisch" : "ABWEICHUNG")}.";
        var v1Daily = v1Mine.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.Sum(t => t.Net));

        // ---- Zellen (22 Primärkonfigurationen)
        var cells = new List<OfV2Cell>();
        var mtCells = new List<NyPocAnalytics.Cell>();
        var mc = new Dictionary<string, NyPocMonteCarlo>();
        var seqCache = new Dictionary<string, List<NyPocTrade>>();
        foreach (var c in Configs)
        {
            ct.ThrowIfCancellationRequested();
            var sel0 = Select(c.Id, rows);
            var (both, sk) = Seq(sel0, Prim, feeSide, baseSlip);
            seqCache[c.Id] = both;
            cells.Add(Cell(c, sel0, both, sk));
            mtCells.Add(new NyPocAnalytics.Cell(c.Id, false, both.Select(t => (t.Day, t.Net)).ToList()));
            mc[c.Id] = NyPocAnalytics.MonteCarlo(both, daysAll);
            await using (var fs = File.Create(Path.Combine(dir, $"{c.Id}.json"))) await JsonSerializer.SerializeAsync(fs, both, Json, ct);
            await using (var fs = File.Create(Path.Combine(dir, $"{c.Id}.skips.json"))) await JsonSerializer.SerializeAsync(fs, sk, Json, ct);
        }

        OfV2Cell Cell(OfV2ConfigInfo c, List<OfV2Row> sel0, List<NyPocTrade> both, List<V2SimSkip> sk)
        {
            var accs = AccountKeys.Select(a =>
            {
                var tr = a.Key == "Beide" ? both : both.Where(t => t.Session == a.Key).ToList();
                int n = SessCount(a.Key);
                return new OfV2Account(a.Key, a.Label, n, tr.Count, n > 0 ? Math.Round(tr.Count / (decimal)n, 2) : null, NyPocAnalytics.Metrics(tr, DaysOf(a.Key), pv));
            }).ToList();
            var grossT = Seq(sel0, Prim, 0m, 0m).T;
            decimal gross = grossT.Sum(t => t.Net);
            var stress = new[] { 1, 2, 3 }.Select(sl =>
            {
                var tr = sl == baseSlip ? both : Seq(sel0, Prim, feeSide, sl).T;
                var m = NyPocAnalytics.Metrics(tr, daysAll, pv);
                return new NyPocCost(sl, m.Trades, m.Net, m.ProfitFactor, m.MaxDrawdown, m.Expectancy);
            }).ToList();
            decimal flat = Seq(sel0, Prim, feeSide, baseSlip, new V2RiskModel(ExtraCostPerTrade: 1m)).T.Sum(t => t.Net);
            decimal fees = both.Sum(t => t.Fees), slipCost = gross - both.Sum(t => t.Net) - fees;
            // Drittel und rollende 3-Monats-Fenster
            var dsorted = daysAll.OrderBy(d => d, StringComparer.Ordinal).ToList();
            var thirds = Enumerable.Range(0, 3).Select(q =>
            {
                var part = dsorted.Skip(q * dsorted.Count / 3).Take((q + 1) * dsorted.Count / 3 - q * dsorted.Count / 3).ToHashSet();
                var tr = both.Where(t => part.Contains(t.Day)).ToList();
                return new OfV2Window(part.Count > 0 ? $"{part.Min()}–{part.Max()}" : $"Drittel {q + 1}", tr.Count, Math.Round(tr.Sum(t => t.Net), 2));
            }).ToList();
            var months = dsorted.Select(d => d[..7]).Distinct().ToList();
            var rolling = Enumerable.Range(0, Math.Max(0, months.Count - 2)).Select(q =>
            {
                var ms = months.Skip(q).Take(3).ToHashSet();
                var tr = both.Where(t => ms.Contains(t.Day[..7])).ToList();
                return new OfV2Window($"{months[q]}…{months[q + 2]}", tr.Count, Math.Round(tr.Sum(t => t.Net), 2));
            }).ToList();
            var daily = both.GroupBy(t => t.Day).Select(g => new NyPocDayRow(g.Key, g.Count(), Math.Round(g.Sum(t => t.Net), 2))).OrderBy(d => d.Day, StringComparer.Ordinal).ToList();
            decimal net = both.Sum(t => t.Net);
            decimal? conc = null;
            if (net > 0 && daily.Count > 0)
            {
                int top = Math.Max(1, (int)Math.Ceiling(daily.Count * 0.1));
                conc = Math.Round(100m * daily.OrderByDescending(d => d.Net).Take(top).Sum(d => d.Net) / net, 1);
            }
            var rowById = sel0.ToDictionary(r => r.Id);
            var byRegime = MarketRegimeEngine.All.ToDictionary(r => r, r => Side(both.Where(t => rowById[t.ReactionId].Regime == r).Select(t => t.Net).ToList()));
            decimal? corr = null;
            if (c.Id != "s1-ny-poc")
            {
                var dn = both.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.Sum(t => t.Net));
                var a = daysAll.Select(d => (double)dn.GetValueOrDefault(d)).ToList();
                var b = daysAll.Select(d => (double)v1Daily.GetValueOrDefault(d)).ToList();
                corr = Pearson(a, b);
            }
            return new OfV2Cell(c.Id, c.No, c.Label, c.Strategy, c.Group, c.Exit, sel0.Count, accs, Math.Round(gross, 2), Math.Round(fees, 2), Math.Round(slipCost, 2), stress,
                Math.Round(flat, 2), NyPocAnalytics.WithoutBestDays(both, 5, 10), NyPocAnalytics.Periods(both, t => t.Day[..7]), thirds, rolling,
                Side(both.Where(t => t.Side == "Long").Select(t => t.Net).ToList()), Side(both.Where(t => t.Side == "Short").Select(t => t.Net).ToList()),
                sk.GroupBy(x => x.Reason).ToDictionary(g => g.Key, g => g.Count()), conc, byRegime, daily, 1m, 1m, 1m, Array.Empty<OfV2Criterion>(), false, corr);
        }

        // ---- Mehrfachtest: Familie dieses Laufs (Holm) + Bonferroni über die Gesamthistorie
        int historyCells = PriorHistoryCells + Configs.Length;
        var raw = cells.Select(c => OneSidedP(seqCache[c.Id].Select(t => t.Net).ToList())).ToList();
        var order = Enumerable.Range(0, raw.Count).OrderBy(k => raw[k]).ToList();
        var holm = new decimal[raw.Count];
        decimal run = 0;
        for (int q = 0; q < order.Count; q++) { run = Math.Max(run, Math.Min(1m, raw[order[q]] * (raw.Count - q))); holm[order[q]] = Math.Round(run, 6); }
        for (int k = 0; k < cells.Count; k++)
        {
            var c = cells[k];
            var m = c.Accounts.First(a => a.Key == "Beide").Metrics;
            var mcm = mc[c.Id].Methods.FirstOrDefault(x => x.Key == "dayblock") ?? mc[c.Id].Methods.LastOrDefault();
            var crit = new List<OfV2Criterion>
            {
                new("netto > 0 bei 1 und 2 Ticks", c.CostStress.Where(x => x.SlippageTicks <= 2).All(x => x.Net > 0), string.Join(" / ", c.CostStress.Where(x => x.SlippageTicks <= 2).Select(x => $"{x.SlippageTicks} T: {x.Net.ToString("0", Inv)}"))),
                new("≥ 100 Trades", m.Trades >= 100, $"{m.Trades} Trades"),
                new("PF ≥ 1,2", m.ProfitFactor >= 1.2m, m.ProfitFactor is { } pf ? $"PF {pf.ToString("0.00", Inv)}" : "PF n. a."),
                new("ohne beste 5 Tage > 0", c.WithoutBestDays.GetValueOrDefault(5) > 0, $"{c.WithoutBestDays.GetValueOrDefault(5).ToString("0", Inv)} USD"),
                new("MC-Verlustwahrscheinlichkeit < 20 %", mcm is not null && mcm.LossProbability < 20m, mcm is null ? "keine Trades" : $"{mcm.LossProbability.ToString("0.#", Inv)} % ({mcm.Label})"),
                new("≥ 2 von 3 Dritteln > 0", c.Thirds.Count(x => x.Net > 0) >= 2, string.Join(" / ", c.Thirds.Select(x => x.Net.ToString("0", Inv)))),
                new("Holm p < 0,05 (22 Konfigurationen)", holm[k] < 0.05m, $"roh p {raw[k].ToString("0.0000", Inv)}, Holm {holm[k].ToString("0.0000", Inv)}"),
            };
            decimal hb = Math.Min(1m, raw[k] * historyCells);
            cells[k] = c with { RawP = raw[k], HolmP = holm[k], HistoryBonferroniP = Math.Round(hb, 6), Criteria = crit, Convincing = crit.All(x => x.Pass) };
        }
        var best = mtCells.Where(c => c.Trades.Count >= 30).OrderBy(c => raw[mtCells.IndexOf(c)]).FirstOrDefault()?.Key ?? mtCells[0].Key;
        var mt = NyPocAnalytics.SelectionBias(runId, mtCells, best);
        mt = mt with { Notes = new[]
        {
            $"Familie: {mtCells.Count} vorab festgelegte Primärkonfigurationen (gemeinsames Konto); {mt.Cells} mit ≥ 30 Trades geprüft.",
            $"Frühere Suchen auf denselben 448 Sessions: ≥ {PriorHistoryCells} Zellen (POI-Momentum 1 628, Smart POI 260, Scalper 35, Fehlausbruch 20). Bonferroni über {historyCells} Zellen je Konfiguration ausgewiesen.",
            "Die Konfigurationen überlappen (gleiche Signale, Filter) – der Bootstrap zieht Handelstage für alle gemeinsam.",
        } };

        // ---- Unabhängige Ausstiegsanalyse (gleiche Einstiege) für die Einzelstrategie-Konfigurationen 1–16
        var exitRows = new List<OfV2ExitRow>();
        var excursions = new List<OfV2Excursion>();
        foreach (var c in Configs.Where(x => x.No <= 16))
        {
            var sel0 = Select(c.Id, rows);
            for (int xi = 0; xi < AllExits.Length - 1; xi++)
            {
                var traded = sel0.Where(r => r.Ind[xi] is not null).ToList();
                var nets = traded.Select(r => r.Ind[xi]!.Value).ToList();
                var s = Side(nets);
                var give = traded.Where(r => r.MfeR is not null).Select(r => r.MfeR!.Value - r.Ind[xi]!.Value / Math.Max(0.01m, RiskUsd(r))).ToList();
                exitRows.Add(new OfV2ExitRow(c.Id, AllExits[xi].ToString(), OrderflowV2Simulator.Label(AllExits[xi]), s.N, s.Net, s.Expectancy, s.WinRate, s.ProfitFactor,
                    give.Count > 0 ? Math.Round(give.Average(), 2) : null, 0, sel0.Count - traded.Count));
            }
            var fr = sel0.Where(r => r.MfeR is not null).ToList();
            var reach = OrderflowV2Simulator.RLevels.Select((_, q) => fr.Count > 0 ? (decimal?)Math.Round(100m * fr.Count(r => r.ToR[q] is not null) / fr.Count, 1) : null).ToList();
            var medMin = OrderflowV2Simulator.RLevels.Select((_, q) => Median(fr.Where(r => r.ToR[q] is not null).Select(r => (decimal)r.ToR[q]!.Value).ToList())).ToList();
            int xV1 = Array.IndexOf(AllExits, V2Exit.V1), xTr = Array.IndexOf(AllExits, V2Exit.Trail);
            var pair = sel0.Where(r => r.Ind[xV1] is not null && r.Ind[xTr] is not null).ToList();
            var giveV1 = fr.Where(r => r.Ind[xV1] is not null).Select(r => r.MfeR!.Value - r.Ind[xV1]!.Value / Math.Max(0.01m, RiskUsd(r))).ToList();
            excursions.Add(new OfV2Excursion(c.Id, fr.Count, fr.Count > 0 ? Math.Round(fr.Average(r => r.MfeR!.Value), 2) : null, fr.Count > 0 ? Math.Round(fr.Average(r => r.MaeR!.Value), 2) : null,
                Median(fr.Select(r => r.MfeR!.Value).ToList()), reach, medMin,
                pair.Count(r => r.Ind[xV1] > 0 && r.Ind[xTr] <= 0), pair.Count(r => r.Ind[xV1] < 0 && r.Ind[xTr] >= 0), giveV1.Count > 0 ? Math.Round(giveV1.Average(), 2) : null));
        }
        decimal RiskUsd(OfV2Row r) => Math.Abs(r.RefPrice - r.Stop) * pv;

        // ---- Portfolio je Ausstieg (max. 1 Position) für 1, 7, 10, 14, 22
        var exitSeq = new List<OfV2ExitSeq>();
        foreach (var cid in new[] { "s1-ny-poc", "s2-voll", "s3-any", "s4-voll", "portfolio", "router" })
        {
            var sel0 = Select(cid, rows);
            foreach (var x in AllExits.Where(x => x != V2Exit.Free))
            {
                var tr = Seq(sel0, _ => x, feeSide, baseSlip).T;
                var m = NyPocAnalytics.Metrics(tr, daysAll, pv);
                exitSeq.Add(new OfV2ExitSeq(cid, x.ToString(), m.Trades, m.Net, m.ProfitFactor, m.MaxDrawdown, m.Expectancy));
            }
        }

        // ---- Regime-Mehrwert: ohne vs. mit Regime (sequenziell) + ausgefilterte Trades (unabhängig, Primärausstieg)
        var regimeValue = new List<OfV2RegimeValue>();
        foreach (var (b, fl) in new[] { ("s1-ny-poc", "r-s1"), ("s2-voll", "r-s2"), ("s3-any", "r-s3"), ("s4-voll", "r-s4"), ("portfolio", "router") })
        {
            var bt = seqCache[b]; var ft = seqCache[fl];
            var inF = Select(fl, rows).Select(r => r.Id).ToHashSet();
            var excluded = Select(b, rows).Where(r => !inF.Contains(r.Id)).Select(r => r.Ind[Array.IndexOf(AllExits, PrimaryExit(r.Strategy))]).Where(x => x is not null).Select(x => x!.Value).ToList();
            regimeValue.Add(new OfV2RegimeValue(b, fl, Side(bt.Select(t => t.Net).ToList()), Side(ft.Select(t => t.Net).ToList()), NyPocAnalytics.ClosedDd(bt.Select(t => t.Net)),
                NyPocAnalytics.ClosedDd(ft.Select(t => t.Net)), Side(excluded)));
        }

        // ---- POI- und Indikator-Auswertung (unabhängig, Primärausstieg) – nur beschreibend
        decimal? IndNet(OfV2Row r) => r.Ind[Array.IndexOf(AllExits, PrimaryExit(r.Strategy))];
        var poi = new List<OfV2Bucket>();
        foreach (var (grp, ids) in new[] { ("S1", new[] { "s1-ny-poc", "s1-ny-vah", "s1-ny-val", "s1-london-poc", "s1-london-vah", "s1-london-val" }), ("S2", new[] { "s2-voll" }),
                     ("S3", new[] { "s3-any" }), ("S4", new[] { "s4-voll" }) })
        {
            var xs = rows.Where(r => ids.Any(cid => InConfig(cid, r)) && IndNet(r) is not null).ToList();
            foreach (var g in xs.GroupBy(r => r.Zone.Priority).OrderBy(g => g.Key)) poi.Add(new($"{grp} Priorität", $"P{g.Key}", Side(g.Select(r => IndNet(r)!.Value).ToList())));
            foreach (var g in xs.GroupBy(r => Math.Min(3, r.Zone.Sources.Count)).OrderBy(g => g.Key))
                poi.Add(new($"{grp} unabhängige Quellen", g.Key >= 3 ? "≥ 3" : g.Key.ToString(Inv), Side(g.Select(r => IndNet(r)!.Value).ToList())));
            foreach (var src in xs.SelectMany(r => r.Zone.Sources).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                poi.Add(new($"{grp} Quelle", src, Side(xs.Where(r => r.Zone.Sources.Contains(src)).Select(r => IndNet(r)!.Value).ToList())));
            foreach (var g in xs.GroupBy(r => r.Zone.PriorTouches == 0 ? "erste Berührung" : r.Zone.PriorTouches == 1 ? "2. Berührung" : "≥ 3. Berührung"))
                poi.Add(new($"{grp} Frische", g.Key, Side(g.Select(r => IndNet(r)!.Value).ToList())));
        }
        var inds = new List<OfV2IndicatorRow>();
        foreach (var (grp, cid) in new[] { ("S1", "s1-ny-poc"), ("S2", "s2-voll"), ("S3", "s3-any"), ("S4", "s4-voll") })
        {
            var xs = rows.Where(r => InConfig(cid, r) && IndNet(r) is not null).ToList();
            for (int q = 0; q < OrderflowV2Engine.Indicators.Length; q++)
            {
                var yes = xs.Where(r => r.Of[q] == 'j').Select(r => IndNet(r)!.Value).ToList();
                var no = xs.Where(r => r.Of[q] == 'n').Select(r => IndNet(r)!.Value).ToList();
                var sy = Side(yes); var sn = Side(no);
                inds.Add(new OfV2IndicatorRow(grp, OrderflowV2Engine.Indicators[q].Key, OrderflowV2Engine.Indicators[q].Name, sy, sn, xs.Count(r => r.Of[q] == '-'),
                    sy.Expectancy is { } ey && sn.Expectancy is { } en ? Math.Round(ey - en, 2) : null));
            }
        }

        // ---- Risiko (Simulation): 1 MNQ Basis + Beispielszenarien (keine Nutzereinstellungen)
        var scen = new (string Key, string Desc, V2RiskModel M)[]
        {
            ("1 MNQ", "Hauptvergleich: 1 MNQ, keine Grenzen", new V2RiskModel()),
            ("Beispiel A", "Beispiel (nicht Ihre Einstellung): 150 USD Risiko/Trade, max. 3 MNQ, Tageslimit 300, Gesamt-DD-Limit 1 500, max. 4 Trades/Tag, Pause nach 3 Verlusten, halbe Größe ab 750 DD, Sperre bei Datenlücke",
                new V2RiskModel(RiskPerTrade: 150m, MaxContracts: 3, DailyLossLimit: 300m, DrawdownLimit: 1500m, MaxTradesPerDay: 4, PauseAfterLosses: 3, ReduceAtDrawdown: 750m, LockOnGap: true)),
            ("Beispiel B", "Beispiel (nicht Ihre Einstellung): ATR-Stop 1,5 × ATR14(1m), 100 USD Risiko/Trade, max. 2 MNQ, Tageslimit 200",
                new V2RiskModel(RiskPerTrade: 100m, MaxContracts: 2, AtrStop: true, AtrMult: 1.5m, DailyLossLimit: 200m)),
        };
        var riskRows = new List<OfV2RiskRow>();
        foreach (var cid in new[] { "s1-ny-poc", "router", "portfolio" })
            foreach (var (key, desc, model) in scen)
            {
                var (tr, sk) = Seq(Select(cid, rows), Prim, feeSide, baseSlip, model);
                riskRows.Add(new OfV2RiskRow(key, cid, desc, tr.Count, Math.Round(tr.Sum(t => t.Net), 2), NyPocAnalytics.ClosedDd(tr.Select(t => t.Net)),
                    Side(tr.Select(t => t.Net).ToList()).ProfitFactor, tr.Count > 0 ? tr.Max(t => t.Qty) : 0, sk.GroupBy(x => x.Reason).ToDictionary(g => g.Key, g => g.Count())));
            }

        // ---- Sensitivität (beschreibend)
        var sensOut = new List<OfV2Sensitivity>();
        foreach (var (cid, label) in new[] { ("s2-voll", ""), ("s3-any", ""), ("s4-voll", ""), ("router", "") })
        {
            var tr = seqCache[cid];
            sensOut.Add(new OfV2Sensitivity("Basis (festgelegt)", "–", cid, tr.Count, Math.Round(tr.Sum(t => t.Net), 2), Side(tr.Select(t => t.Net).ToList()).ProfitFactor));
        }
        for (int q = 0; q < sens.Length; q++)
        {
            var targets = sens[q].R is not null ? new[] { "router", "r-s3", "r-s4" } : sens[q].Param.StartsWith("S2") ? new[] { "s2-voll" } : sens[q].Param.StartsWith("S3") ? new[] { "s3-any" } : new[] { "s4-voll" };
            foreach (var cid in targets)
            {
                var tr = Seq(Select(cid, sensRows[q]), Prim, feeSide, baseSlip).T;
                sensOut.Add(new OfV2Sensitivity(sens[q].Param, sens[q].Value, cid, tr.Count, Math.Round(tr.Sum(t => t.Net), 2), Side(tr.Select(t => t.Net).ToList()).ProfitFactor));
            }
        }

        // ---- Auswahl aus dem Formular (eigene Zelle; ändert die Primärkonfigurationen nicht)
        OfV2Cell? selected = null;
        if (req.Config is { } rc && Configs.FirstOrDefault(c => c.Id == rc) is { } ci && (req.Exit is not null || req.Risk is not null || req.Contracts is > 1))
        {
            V2Exit? ox = Enum.TryParse<V2Exit>(req.Exit ?? "", true, out var e0) ? e0 : null;
            var model = req.Risk switch { "beispiel-a" => scen[1].M, "beispiel-b" => scen[2].M, _ => new V2RiskModel(Contracts: Math.Clamp(req.Contracts ?? 1, 1, 10)) };
            var sel0 = Select(ci.Id, rows);
            var (tr, sk) = Seq(sel0, r => ox ?? Prim(r), feeSide, baseSlip, model);
            selected = Cell(ci with { Label = $"{ci.Label} · {(ox is { } x2 ? OrderflowV2Simulator.Label(x2) : "Primärausstieg")} · {req.Risk ?? $"{model.Contracts} MNQ"}" }, sel0, tr, sk);
        }

        notes.AddRange(new[]
        {
            "Die 448 Sessions (02.01.–24.11.2026) sind bekannte Forschungsdaten – kein Holdout. Regeln, Parameter, Versuchsplan und Auswahlkriterien vor dem ersten Lauf festgelegt (docs/SMART_ORDERFLOW_V2_RULES.md).",
            "Signal am 1m-Schluss, Fill zum Open der nächsten 1m-Kerze ± Slippage; berührt eine Kerze Stop und Ziel, zählt der Stop. Keine Tick-Reihenfolge innerhalb der Minute.",
            "Intraday-Drawdown nur aus geschlossenen Trades und Kerzen-Extremen (MAE) – kein Tick-genauer Verlauf.",
            "Ausstiegs-, POI- und Indikatorauswertung: unabhängige Einzelsimulation jedes Signals (ohne Positionssperre). Primärkennzahlen: sequenziell, max. 1 Position.",
            "Kostenstress: 1/2/3 Ticks je Fill; Pauschale = zusätzlich 1 USD je Trade bei Basis-Slippage.",
            "Nicht auswertbar wird nie als „nein“ gezählt; „n. a.“-Zähler unten sind Prüfungen (Kerze × Zone), nicht Signale.",
        });
        var unavailable = new List<string>
        {
            "4RxV-Ausführung: keine echten Ticks für die 448 Sessions – nicht simuliert.",
            "Vortageshoch/-tief und Tagesprofil: keine vollständige Globex-Historie (nur London- und NY-Fenster aufgenommen).",
        };
        if (!AtasTwins.Available) unavailable.Add($"Heavy Absorption, HVN: {AtasTwins.MissingReason}");
        var res = new OfV2RunResult(runId, Iso(DateTimeOffset.UtcNow), Name, RulesDoc, FrozenAt, standard, req, feeSide, baseSlip, tick, pv,
            sessions.Count > 0 ? DayOf(sessions[0]) : "", sessions.Count > 0 ? DayOf(sessions[^1]) : "",
            new OfV2Coverage(sessions.Count, sessions.Count(s => s.W.Key == "London"), sessions.Count(s => s.W.Key == "NewYork"), rows.Count, missing, zones, regimeMinutes, na),
            Configs, cells, mc, exitRows, exitSeq, excursions, regimeValue, poi, inds, riskRows, sensOut, mt, historyCells, v1Check, selected, unavailable, notes);
        await using (var fs = File.Create(Path.Combine(dir, "signals.json"))) await JsonSerializer.SerializeAsync(fs, rows, Json, ct);
        await using (var fsw = File.Create(Path.Combine(dir, "summary.json"))) await JsonSerializer.SerializeAsync(fsw, res, Json, ct);
        _cache = (runId, res);
        _rowCache = (runId, rows);
        return res;
    }

    private static V2SimEntry Entry(OfV2Row r) => new(r.Id, r.Long, r.Stop, r.OppTarget, DateTimeOffset.Parse(r.DecidedAt, Inv), r.RefPrice, r.Day, r.Strategy != "S1", r.Strategy, r.Atr, r.Gap);

    /// <summary>Signal → Journalzeile inkl. unabhängiger Simulation je Ausstieg (sim null: ohne Simulation, nur für Sensitivität mit Sequenzlauf).</summary>
    private static OfV2Row Row(V2Signal g, Sess s, Dictionary<DateTimeOffset, int> ix, OrderflowV2Simulator? sim)
    {
        var row = new OfV2Row(g.Id, g.Strategy, g.Variant, g.Session, g.Day, g.Long, g.Bar, Iso(g.DecidedAt), g.RefPrice, g.Stop, g.OppTarget, g.Regime, g.Zone,
            OfCode(g.Orderflow), g.DataGap, Array.Empty<decimal?>(), Array.Empty<int?>(), null, null, g.Atr is { } atr0 ? Math.Round(atr0, 4) : null);
        if (sim is null) return row;
        var e = Entry(row);
        int k = ix.TryGetValue(g.DecidedAt, out var kk) ? kk : -1;
        var nets = new decimal?[AllExits.Length];
        int?[] toR = Array.Empty<int?>(); decimal? mfeR = null, maeR = null;
        for (int q = 0; q < AllExits.Length; q++)
        {
            var t = sim.Simulate(s.Bars, k, s.W.CloseOutUtc, e, AllExits[q], 1, out _);
            nets[q] = t?.Net;
            if (AllExits[q] == V2Exit.Free && t is not null && t.RPoints > 0)
            { toR = t.MinutesToR.ToArray(); mfeR = Math.Round(t.MfePoints / t.RPoints, 2); maeR = Math.Round(t.MaePoints / t.RPoints, 2); }
        }
        return row with { Ind = nets, ToR = toR, MfeR = mfeR, MaeR = maeR };
    }

    private static decimal? Median(List<decimal> xs)
    {
        if (xs.Count == 0) return null;
        var s = xs.OrderBy(x => x).ToList();
        return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2m;
    }

    private static decimal? Pearson(List<double> a, List<double> b)
    {
        if (a.Count < 3) return null;
        double ma = a.Average(), mb = b.Average(), sab = 0, saa = 0, sbb = 0;
        for (int k = 0; k < a.Count; k++) { sab += (a[k] - ma) * (b[k] - mb); saa += (a[k] - ma) * (a[k] - ma); sbb += (b[k] - mb) * (b[k] - mb); }
        return saa > 0 && sbb > 0 ? Math.Round((decimal)(sab / Math.Sqrt(saa * sbb)), 3) : null;
    }

    // ------------------------------------------------------------------ Lesen
    private static bool ValidId(string id) => id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && id.StartsWith("ofv2-", StringComparison.Ordinal);

    public OfV2RunResult? Get(string id)
    {
        if (!ValidId(id)) return null;
        if (_cache is { } c && c.Id == id) return c.R;
        var p = Path.Combine(_outDir, id, "summary.json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        var r = JsonSerializer.Deserialize<OfV2RunResult>(fs, Json);
        if (r is not null) _cache = (id, r);
        return r;
    }

    public IReadOnlyList<OfV2RunSummary> List()
    {
        if (!Directory.Exists(_outDir)) return Array.Empty<OfV2RunSummary>();
        return Directory.GetDirectories(_outDir, "ofv2-*").OrderByDescending(x => x).Select(d => Get(Path.GetFileName(d))).Where(r => r is not null).Select(r =>
        {
            var best = r!.Cells.OrderByDescending(c => c.Accounts.First(a => a.Key == "Beide").Metrics.Net).First();
            return new OfV2RunSummary(r.RunId, r.CreatedUtc, $"{De(r.From)} – {De(r.To)}", r.Standard, best.Id, best.Accounts.First(a => a.Key == "Beide").Metrics.Net,
                r.Coverage.Signals, r.Cells.Count(c => c.Convincing));
        }).ToList();
        static string De(string d) => d.Length == 10 ? $"{d[8..10]}.{d[5..7]}.{d[..4]}" : d;
    }

    private List<OfV2Row>? Rows(string id)
    {
        if (!ValidId(id)) return null;
        if (_rowCache is { } c && c.Id == id) return c.Rows;
        var p = Path.Combine(_outDir, id, "signals.json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        var rows = JsonSerializer.Deserialize<List<OfV2Row>>(fs, Json) ?? new();
        _rowCache = (id, rows);
        return rows;
    }

    public IReadOnlyList<NyPocTrade>? Trades(string id, string config)
    {
        if (!ValidId(id) || Configs.All(c => c.Id != config)) return null;
        var p = Path.Combine(_outDir, id, $"{config}.json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        return JsonSerializer.Deserialize<List<NyPocTrade>>(fs, Json);
    }

    private IReadOnlyList<V2SimSkip>? Skips(string id, string config)
    {
        var p = Path.Combine(_outDir, id, $"{config}.skips.json");
        if (!ValidId(id) || Configs.All(c => c.Id != config) || !File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        return JsonSerializer.Deserialize<List<V2SimSkip>>(fs, Json);
    }

    /// <summary>Journal einer Konfiguration: alle Signale der Basisstrategie mit Entscheidung (gehandelt / Regime-Filter / Router-Priorität / verworfen) und Grund.</summary>
    public object? Journal(string id, string config, string? kind, string? account, int offset, int limit)
    {
        var rows = Rows(id); var trades = Trades(id, config); var skips = Skips(id, config);
        if (rows is null || trades is null || skips is null) return null;
        var tr = trades.ToDictionary(t => t.ReactionId);
        var sk = skips.GroupBy(x => x.EntryId).ToDictionary(g => g.Key, g => g.First().Reason);
        string baseId = config switch { "r-s1" => "s1-ny-poc", "r-s2" => "s2-voll", "r-s3" => "s3-any", "r-s4" => "s4-voll", "router" => "portfolio", _ => config };
        var inCfg = rows.Where(r => InConfig(config, r)).ToList();
        var kept = (config is "router" or "portfolio" ? Prioritize(inCfg) : inCfg).Select(r => r.Id).ToHashSet();
        var inCfgIds = inCfg.Select(r => r.Id).ToHashSet();
        (string D, string R) Decide(OfV2Row r)
        {
            if (tr.ContainsKey(r.Id)) return ("gehandelt", "");
            if (kept.Contains(r.Id)) return ("verworfen", sk.GetValueOrDefault(r.Id) ?? "kein Trade");
            if (inCfgIds.Contains(r.Id)) return ("Priorität", "gleichzeitiges Signal einer höher priorisierten Strategie");
            return ("Regime-Filter", $"{r.Regime}: {r.Strategy} nicht freigegeben");
        }
        var sel = rows.Where(r => InConfig(baseId, r) && (account is null or "Beide" || r.Session == account)).Select(r => { var (d, why) = Decide(r); return (r, d, why); }).ToList();
        var counts = sel.GroupBy(x => x.d).ToDictionary(g => g.Key, g => g.Count());
        string? want = kind switch { "traded" => "gehandelt", "filtered" => "Regime-Filter", "skipped" => "verworfen", "priority" => "Priorität", _ => null };
        var list = sel.Where(x => want is null || x.d == want).OrderBy(x => x.r.DecidedAt, StringComparer.Ordinal).ToList();
        return new
        {
            total = list.Count, counts, offset,
            rows = list.Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 500)).Select(x => new
            {
                id = x.r.Id, strategy = x.r.Strategy, variant = x.r.Variant, session = x.r.Session, day = x.r.Day, side = x.r.Long ? "Long" : "Short", decidedAt = x.r.DecidedAt,
                regime = x.r.Regime, priority = x.r.Zone.Priority, sources = x.r.Zone.Sources.Count, zone = x.r.Zone.Id, decision = x.d, reason = x.why,
                net = tr.TryGetValue(x.r.Id, out var t) ? t.Net : (decimal?)null, exitReason = tr.TryGetValue(x.r.Id, out var t2) ? t2.ExitReason : null,
                whatIf = x.r.Ind.Count > 0 ? x.r.Ind[Array.IndexOf(AllExits, PrimaryExit(x.r.Strategy))] : null,
            }),
        };
    }

    /// <summary>
    /// Replay eines Signals: Session neu berechnet (identische Regeln), 1m + 5m, Footprint, Delta/CVD, VWAP, Profil, HVN/LVN, HA, Struktur, Zonen,
    /// Regime je Kerze, Entscheidungsgrund, Orderflow-Merkmale, Trade mit Stopverlauf (neu simuliert und gegen den gespeicherten Trade geprüft).
    /// </summary>
    public async Task<object?> Replay(string id, string config, int signalId, CancellationToken ct)
    {
        var run = Get(id); var rows = Rows(id);
        var row = rows?.FirstOrDefault(r => r.Id == signalId);
        if (run is null || row is null) return null;
        var trade = Trades(id, config)?.FirstOrDefault(t => t.ReactionId == signalId);
        var (instrument, _, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        var all = Sessions(instrument.Symbol);
        int idx = all.FindIndex(x => x.W.Key == row.Session && DayOf(x) == row.Day);
        if (idx < 0) return null;
        var s = all[idx];
        var byKey = all.ToDictionary(x => (x.W.Key, x.W.Day));
        // Regime-Historie: dieselben Vorsessions wie im Lauf (alle früheren Sessions desselben Fensters)
        var prior = new List<IReadOnlyList<FiveBar>>();
        foreach (var o in all.Take(idx).Where(o => o.W.Key == s.W.Key).TakeLast(20))
        {
            var m = Footprint(o);
            prior.Add(MarketRegimeEngine.FiveBars(o.Bars, o.Bars.Select(b => m.TryGetValue(b.OpenTime, out var x) ? (decimal?)(x.Ask + x.Bid) : null).ToList(), o.W.StartUtc));
        }
        var map = Footprint(s);
        int sid = 0;
        var (ctx, sig) = Evaluate(idx, all, byKey, instrument.TickSize, map, prior, ref sid);
        var g = sig.FirstOrDefault(x => x.Strategy == row.Strategy && x.Variant == row.Variant && x.Bar == row.Bar && x.Long == row.Long);
        var f = ctx.Result.F;
        decimal G(decimal x) => Math.Floor(x / _grid) * _grid;
        decimal? R2(decimal? x) => x is { } v ? Math.Round(v, 2) : null;
        V2SimTrade? simT = null;
        var exit = PrimaryExit(row.Strategy);
        if (g is not null)
        {
            var e = Entry(row);
            var ix = OrderflowV2Simulator.Index(s.Bars);
            simT = new OrderflowV2Simulator(run.TickSize, run.PointValue, run.FeePerSide, run.SlippageTicks).Simulate(s.Bars, ix.TryGetValue(e.DecidedAt, out var k) ? k : -1,
                s.W.CloseOutUtc, e, exit, trade?.Qty ?? 1, out _);
        }
        var fives = MarketRegimeEngine.FiveBars(s.Bars, f.Volume, s.W.StartUtc);
        return new
        {
            config, signal = row, trade, session = s.W.Key, day = row.Day, grid = _grid, tick = instrument.TickSize,
            startUtc = Iso(s.W.StartUtc), endUtc = Iso(s.W.EndUtc), closeOutUtc = Iso(s.W.CloseOutUtc), exitLabel = OrderflowV2Simulator.Label(exit),
            consistent = g is not null && (trade is null || (simT is not null && simT.Net == trade.Net && Iso(simT.ExitUtc) == trade.ExitUtc)),
            facts = g?.Facts ?? new List<V2Fact>(), orderflow = g?.Orderflow ?? new List<OfItem>(), zone = g?.Zone ?? row.Zone,
            stopChanges = simT?.StopChanges.Select(x => new { at = Iso(x.At), effectiveFrom = Iso(x.EffectiveFrom), x.From, x.To, x.Text }) ?? Enumerable.Empty<object>(),
            ticksAvailable = false,
            bars = s.Bars.Select((b, i) => new
            {
                t = Iso(b.OpenTime), open = b.Open, high = b.High, low = b.Low, close = b.Close, volume = f.Volume[i], delta = f.Delta[i], cvd = f.Cvd[i], vwap = R2(f.Vwap[i]),
                sd = R2(f.Sd[i]), devPoc = f.DevPoc[i], devVah = f.DevVah[i], devVal = f.DevVal[i], regime = ctx.Regimes[i].Regime,
                rows = map.TryGetValue(b.OpenTime, out var fp) ? fp.Levels.GroupBy(x => G(x.Price)).OrderBy(q => q.Key).Select(q => new[] { q.Key, q.Sum(x => x.Bid), q.Sum(x => x.Ask) }).ToList() : null,
            }),
            fives = fives.Select(x => new { t = Iso(x.Open), close = Iso(x.Close), open = x.O, high = x.H, low = x.L, closePx = x.C, volume = x.Volume }),
            regimes = ctx.Regimes.Select(x => new { regime = x.Regime, asOf = x.AsOf is { } a ? Iso(a) : null, x.Atr5, x.Structure, x.Slope, x.Dist, x.PocShift, x.OrHigh, x.OrLow, x.RelVol, x.RelVolume, x.BullPoints, x.BearPoints, x.RangePoints }),
            swings = ctx.Result.Swings.Select(x => new { bar = x.Bar, high = x.High, price = x.Price, confirmBar = x.ConfirmBar }),
            ha = f.Ha.SelectMany(x => x).Select(m => new { bar = m.Bar, side = m.Side, price = m.Price, volume = m.Volume }),
            zones = ctx.Result.Zones.Select(z => new
            {
                id = z.Id, createdBar = z.CreatedBar, invalidBar = z.InvalidBar, low = z.Low, high = z.High,
                hvn = z.Members.Any(m => m.Type == "hvn"), lvn = z.Members.Any(m => m.Type.EndsWith("-lvn", StringComparison.Ordinal)),
                priority = z.Members.Min(m => OrderflowV2Engine.PriorityOf(m.Type)),
                members = z.Members.Select(m => new { type = m.Type, label = m.Label, low = m.Low, high = m.High, knownBar = m.KnownBar }),
            }),
            unavailable = run.Unavailable,
        };
    }
}
