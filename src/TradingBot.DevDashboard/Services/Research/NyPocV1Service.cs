using System.Globalization;
using System.Text.Json;
using TradingBot.Application.MarketState;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Research;

// NY POC REACTION V1 (docs/NY_POC_REACTION_V1.md): eigenständiger Backtest mit max. 1 Position, Kennzahlen, Monte Carlo, Kostenstress,
// Rekonstruktion der Forschungszahl (poi-20261204-185534), Auswahlbias und getrennte Auswertung neuer Sessions. Nur Simulation – keine Orders.

public sealed record NyPocRequest(string? Sessions = null, string? From = null, string? To = null, decimal? SlippageTicks = null, PoiRiskModel? Risk = null);

public sealed record NyPocSessionInfo(string Id, string Session, string Day, bool Evaluable, string? Reason, decimal? Poc, string? ProfileDay);
public sealed record NyPocCost(int SlippageTicks, int Trades, decimal Net, decimal? ProfitFactor, decimal MaxDrawdown, decimal? Expectancy);
public sealed record NyPocPhase(string Group, string Note, IReadOnlyList<NyPocPeriodRow> Rows);
public sealed record NyPocDiff(string Kind, string SessionId, string DecidedAt, string Direction, decimal? NetOriginal, decimal? NetV1, string Text);
public sealed record NyPocReconstruction(int OriginalTrades, decimal OriginalNet, decimal? OriginalPlus1Tick, int OriginalOverlaps, int OriginalMultiPoi, decimal OriginalMultiPoiNet,
    int OriginalStopFromOtherLevel, int OriginalSetupA, int OriginalSetupB, int V1Pairwise, decimal V1PairwiseNet, int Matched, int OnlyOriginal, int OnlyV1, int StopDiffs,
    decimal PairwiseDiffNet, int V1Sequential, decimal V1SequentialNet, int BlockedByOpenPosition, decimal BlockedNet, IReadOnlyList<string> Steps, IReadOnlyList<NyPocDiff> Diffs);
public sealed record NyPocRiskResult(PoiRiskModel Model, NyPocMetrics Metrics, IReadOnlyList<NyPocTrade> Trades, IReadOnlyDictionary<string, int> Skips, decimal PlannedRiskSum,
    int OverPlan, decimal OverPlanSum, decimal CostBufferPerContract);
public sealed record NyPocFreshDay(string Session, string Day, bool Evaluable, string Reason, int Trades, decimal Net);

public sealed record NyPocRunResult(string RunId, string CreatedUtc, string Strategy, string StrategyId, string RulesDoc, string FrozenAt, string SourceRun,
    string Sessions, string From, string To, decimal FeePerSide, int SlippageTicks, decimal TickSize, decimal PointValue, int CloseOutMinutes, string DataNote,
    int SessionsTotal, int SessionsEvaluable, int LondonEvaluable, int NewYorkEvaluable, IReadOnlyDictionary<string, int> Unavailable, IReadOnlyList<NyPocSessionInfo> Coverage,
    int Reactions, int Confirmed, NyPocMetrics Metrics, IReadOnlyList<NyPocTrade> Trades, IReadOnlyDictionary<int, string> Skips, IReadOnlyDictionary<string, NyPocMetrics> Splits,
    IReadOnlyList<NyPocCost> CostStress, IReadOnlyDictionary<int, decimal> WithoutBestDays, IReadOnlyList<NyPocPeriodRow> Monthly, IReadOnlyList<NyPocPeriodRow> Quarterly,
    IReadOnlyList<NyPocDayRow> Daily, IReadOnlyList<NyPocPhase> Phases, NyPocMonteCarlo MonteCarlo, NyPocSelectionBias? SelectionBias, NyPocReconstruction? Reconstruction,
    NyPocRiskResult? Risk, IReadOnlyList<NyPocFreshDay> Fresh, IReadOnlyList<string> Notes, IReadOnlyList<PoiReaction> ReactionList);

public sealed record NyPocRunSummary(string RunId, string CreatedUtc, string Sessions, string Period, int Trades, decimal Net, decimal? ProfitFactor, decimal MaxDrawdown, bool Risk);

public sealed class NyPocV1Service
{
    private readonly BacktestApiService _bt;
    private readonly TradingSessionSchedule _plan;
    private readonly string _candleDir, _freshDir, _footprintDir, _poiRunDir, _outDir;
    private readonly decimal _zoneGrid;
    private readonly SemaphoreSlim _one = new(1, 1);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private (string Id, NyPocRunResult R)? _cache;

    public NyPocV1Service(BacktestApiService bt, TradingSessionSchedule plan, string candleDir, string freshDir, string footprintDir, string poiRunDir, string outDir, int scale1m)
    {
        _bt = bt; _plan = plan; _candleDir = candleDir; _freshDir = freshDir; _footprintDir = footprintDir; _poiRunDir = poiRunDir; _outDir = outDir;
        _zoneGrid = 0.25m * (scale1m > 0 ? scale1m : 4);
    }

    private sealed record Sess(PlannedSessionWindow W, List<Candle> Bars);

    public async Task<NyPocRunResult> RunAsync(NyPocRequest req, CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein NY-POC-Lauf.");
        try { return await Task.Run(() => RunCore(req, ct), ct); }
        finally { _one.Release(); }
    }

    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss'Z'", Inv);

    private List<Sess> LoadSessions(string dir, string symbol)
    {
        var res = new List<Sess>();
        foreach (var key in new[] { "London", "NewYork" })
        {
            var path = Path.Combine(dir, $"MNQ_1m_{key}.csv");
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
        return res;
    }

    private IReadOnlyDictionary<decimal, decimal>? Volume(string key, DateOnly day)
    {
        var map = OrderflowVariantService.Load(Path.Combine(_footprintDir, $"{key}_{day:yyyy-MM-dd}.json.gz"));
        if (map.Count == 0) return null;
        var res = new Dictionary<decimal, decimal>();
        foreach (var m in map.Values) foreach (var (p, b, a, _) in m.Levels) res[p] = res.GetValueOrDefault(p) + a + b;
        return res;
    }

    private static NyPocTrade ToTrade(PoiReaction r, PoiSimTrade t) => new(r.Id, r.Session, r.Day, r.Direction, r.Setup, t.Qty, Iso(t.EntryUtc), t.Entry, t.InitialStop, t.Target,
        Iso(t.ExitUtc), t.Exit, t.ExitReason, t.Ambiguous, t.Gross, t.Fees, t.Net, t.RPoints, t.MfePoints, t.MaePoints, t.PlannedRisk);

    private async Task<NyPocRunResult> RunCore(NyPocRequest req, CancellationToken ct)
    {
        var (instrument, fee, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal feeSide = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
        decimal tick = instrument.TickSize, pv = instrument.PointValue;
        int baseSlip = (int)Math.Round(req.SlippageTicks ?? fee.EstimatedSlippageTicks);
        string sel = req.Sessions is "London" or "NewYork" ? req.Sessions : "Beide";
        DateOnly? from = DateOnly.TryParseExact(req.From ?? "", "yyyy-MM-dd", Inv, DateTimeStyles.None, out var f0) ? f0 : null;
        DateOnly? to = DateOnly.TryParseExact(req.To ?? "", "yyyy-MM-dd", Inv, DateTimeStyles.None, out var t0) ? t0 : null;

        var all = LoadSessions(_candleDir, instrument.Symbol);
        var byKey = all.ToDictionary(s => (s.W.Key, s.W.Day));
        var volCache = new Dictionary<DateOnly, IReadOnlyDictionary<decimal, decimal>?>();
        PoiSessionData? PrevNy(DateOnly day)
        {
            var pd = NyPocReactionV1.PreviousWeekday(day);
            if (!byKey.TryGetValue(("NewYork", pd), out var s)) return null;
            if (!volCache.TryGetValue(pd, out var v)) volCache[pd] = v = Volume("NewYork", pd);
            return new PoiSessionData("NewYork", pd, s.W.StartUtc, s.W.EndUtc, s.Bars.Max(b => b.High), s.Bars.Min(b => b.Low), v);
        }

        // ---- Reaktionen nur am NY-POC ----
        var sessions = all.Where(s => (sel == "Beide" || s.W.Key == sel) && (from is null || s.W.Day >= from) && (to is null || s.W.Day <= to)).ToList();
        var coverage = new List<NyPocSessionInfo>();
        var reactions = new List<PoiReaction>();
        var evaluable = new List<Sess>();
        int id = 0;
        foreach (var s in sessions)
        {
            ct.ThrowIfCancellationRequested();
            var prev = PrevNy(s.W.Day);
            var level = NyPocReactionV1.Level(prev, tick, _zoneGrid, out var why);
            coverage.Add(new NyPocSessionInfo(s.W.Id, s.W.Key, s.W.Day.ToString("yyyy-MM-dd", Inv), level is not null, why, level?.Price, prev?.Day.ToString("yyyy-MM-dd", Inv)));
            if (level is null) continue;
            evaluable.Add(s);
            var fp = OrderflowVariantService.Load(Path.Combine(_footprintDir, $"{s.W.Key}_{s.W.Day:yyyy-MM-dd}.json.gz"));
            foreach (var r in NyPocReactionV1.Detect(s.W, s.Bars, t => fp.GetValueOrDefault(t), level, tick, _zoneGrid)) { r.Id = ++id; reactions.Add(r); }
        }
        var confirmed = reactions.Where(r => r.Status == "bestätigt").ToList();
        var rById = reactions.ToDictionary(r => r.Id);
        PoiSimEntry Entry(PoiReaction r) => new(r.Id, r.Direction == "Long", r.Stop, r.DecidedAt, r.BarClose, r.Day);
        IEnumerable<PoiSimSession> SimSessions(Func<Sess, bool> keep) => evaluable.Where(keep).Select(s => new PoiSimSession(s.Bars, s.W.CloseOutUtc,
            confirmed.Where(r => r.SessionId == s.W.Id).Select(Entry).ToList()));
        (List<NyPocTrade> T, List<PoiSimSkip> S) Seq(Func<Sess, bool> keep, int slip, PoiRiskModel? risk = null)
        {
            var (tr, sk) = new PoiTradeSimulator(tick, pv, feeSide, slip, NyPocReactionV1.RMultiple).RunSequential(SimSessions(keep), PoiExitPlan.Fixed2R, risk ?? new PoiRiskModel());
            return (tr.Select(t => ToTrade(rById[t.EntryId], t)).ToList(), sk);
        }
        var days = evaluable.Select(s => s.W.Day.ToString("yyyy-MM-dd", Inv)).Distinct().ToList();
        List<string> DaysOf(string key) => evaluable.Where(s => s.W.Key == key).Select(s => s.W.Day.ToString("yyyy-MM-dd", Inv)).Distinct().ToList();

        // ---- Basislauf: 1 MNQ, max. 1 Position, ein Konto über die gewählten Sessions ----
        var (baseT, baseS) = Seq(_ => true, baseSlip);
        var metrics = NyPocAnalytics.Metrics(baseT, days, pv);
        var splits = new Dictionary<string, NyPocMetrics>();
        if (sel == "Beide")
        {
            splits["london"] = NyPocAnalytics.Metrics(Seq(s => s.W.Key == "London", baseSlip).T, DaysOf("London"), pv);
            splits["newyork"] = NyPocAnalytics.Metrics(Seq(s => s.W.Key == "NewYork", baseSlip).T, DaysOf("NewYork"), pv);
        }
        splits["setup-A"] = NyPocAnalytics.Metrics(baseT.Where(t => t.Setup == "A").ToList(), days, pv);
        splits["setup-B"] = NyPocAnalytics.Metrics(baseT.Where(t => t.Setup == "B").ToList(), days, pv);
        splits["long"] = NyPocAnalytics.Metrics(baseT.Where(t => t.Side == "Long").ToList(), days, pv);
        splits["short"] = NyPocAnalytics.Metrics(baseT.Where(t => t.Side == "Short").ToList(), days, pv);

        var cost = new[] { 1, 2, 3 }.Select(sl =>
        {
            var tr = sl == baseSlip ? baseT : Seq(_ => true, sl).T;
            var m = NyPocAnalytics.Metrics(tr, days, pv);
            return new NyPocCost(sl, m.Trades, m.Net, m.ProfitFactor, m.MaxDrawdown, m.Expectancy);
        }).ToList();

        // ---- Phasen (nur Analyse, ex post klassifiziert) ----
        var sessRange = evaluable.ToDictionary(s => s.W.Id, s => s.Bars.Max(b => b.High) - s.Bars.Min(b => b.Low));
        var sessTrend = evaluable.ToDictionary(s => s.W.Id, s => { var r = sessRange[s.W.Id]; return r > 0 ? Math.Abs(s.Bars[^1].Close - s.Bars[0].Open) / r : 0; });
        var sortedRanges = sessRange.Values.OrderBy(x => x).ToList();
        decimal q1 = sortedRanges.Count > 0 ? sortedRanges[sortedRanges.Count / 3] : 0, q2 = sortedRanges.Count > 0 ? sortedRanges[2 * sortedRanges.Count / 3] : 0;
        string Sid(NyPocTrade t) => $"{t.Session}:{t.Day}";
        var phases = new List<NyPocPhase>
        {
            new("Halbjahr", "Zeitliche Stabilität", NyPocAnalytics.Periods(baseT, t => string.CompareOrdinal(t.Day, "2026-07-01") < 0 ? "H1 Jan–Jun" : "H2 Jul–Nov")),
            new("Volatilität", $"Session-Spanne in Dritteln (ex post): ruhig < {q1:0.##} Pkt ≤ mittel < {q2:0.##} Pkt ≤ lebhaft",
                NyPocAnalytics.Periods(baseT, t => sessRange.GetValueOrDefault(Sid(t)) < q1 ? "1 ruhig" : sessRange.GetValueOrDefault(Sid(t)) < q2 ? "2 mittel" : "3 lebhaft")),
            new("Tagestyp", "|Schluss − Eröffnung| / Spanne der Session (ex post): ≥ 0,5 Trend, sonst Rotation",
                NyPocAnalytics.Periods(baseT, t => sessTrend.GetValueOrDefault(Sid(t)) >= 0.5m ? "Trend-Session" : "Rotations-Session")),
        };

        var mc = NyPocAnalytics.MonteCarlo(baseT, days);

        // ---- Risikoszenario (ausdrücklich Simulation) ----
        NyPocRiskResult? risk = null;
        if (req.Risk is { } rm)
        {
            var (rt, rs) = Seq(_ => true, baseSlip, rm);
            var sim = new PoiTradeSimulator(tick, pv, feeSide, baseSlip);
            risk = new NyPocRiskResult(rm, NyPocAnalytics.Metrics(rt, days, pv), rt,
                rs.GroupBy(x => x.Reason.StartsWith("1 MNQ", StringComparison.Ordinal) ? "1 MNQ passt nicht ins Budget" : x.Reason).ToDictionary(g => g.Key, g => g.Count()),
                Math.Round(rt.Sum(t => t.PlannedRisk), 2), rt.Count(t => t.Net < 0 && -t.Net > t.PlannedRisk),
                Math.Round(rt.Where(t => t.Net < 0 && -t.Net > t.PlannedRisk).Sum(t => -t.Net - t.PlannedRisk), 2), sim.CostBufferPerContract);
        }

        // ---- Rekonstruktion + Auswahlbias (nur Gesamtzeitraum, beide Sessions, Profil-Slippage) ----
        bool fullScope = sel == "Beide" && from is null && to is null && baseSlip == (int)Math.Round(fee.EstimatedSlippageTicks);
        NyPocReconstruction? recon = null; NyPocSelectionBias? bias = null;
        var notes = new List<string>
        {
            "Jan.–Nov. 2026 ist bekannte Forschungshistorie (ny-poc wurde darauf ausgewählt) – kein Holdout, auch nicht in Teilen.",
            "„Vorheriger NY-POC“ = POC des aufgenommenen NY-Fensters 09:30–12:00 ET des vorherigen Wochentags, nicht der ganzen US-Session (RTH bis 16:00 bzw. Globex).",
            "Signal am 1m-Schluss, Fill zum Open der nächsten 1m-Kerze ± Slippage; Stop vor Ziel, wenn eine Kerze beide berührt.",
            "Sharpe/Sortino/Calmar auf Tages-PnL in USD ohne Kapitalbasis (252 Tage/Jahr, nur Tage mit auswertbarer Session) – nicht mit prozentbasierten Werten vergleichbar.",
            "Intraday-Drawdown aus 1m-Hoch/Tief je Trade (MAE); die Reihenfolge innerhalb der Minute ist unbekannt.",
        };
        var poiPath = Path.Combine(_poiRunDir, NyPocReactionV1.SourceRun + ".json");
        if (fullScope && File.Exists(poiPath))
        {
            PoiRunResult? src;
            using (var fs = File.OpenRead(poiPath)) src = JsonSerializer.Deserialize<PoiRunResult>(fs, Json);
            if (src is not null)
            {
                var pairSim = new PoiTradeSimulator(tick, pv, feeSide, baseSlip, NyPocReactionV1.RMultiple);
                var sessById = evaluable.ToDictionary(s => s.W.Id);
                var pairwise = confirmed.Select(r => (r, t: pairSim.RunOne(sessById[r.SessionId].Bars, sessById[r.SessionId].W.CloseOutUtc, Entry(r), PoiExitPlan.Fixed2R, out _)))
                    .Where(x => x.t is not null).Select(x => ToTrade(x.r, x.t!)).ToList();
                recon = Reconstruct(src, pairwise, baseT, rById, baseS);
                bias = SelectionBiasFrom(src);
            }
        }
        else if (!fullScope) notes.Add("Rekonstruktion und Auswahlbias nur im Standardlauf (Gesamtzeitraum, London + New York, Profil-Slippage).");

        var fresh = FreshDays(instrument.Symbol, tick, pv, feeSide, baseSlip);

        var res = new NyPocRunResult($"nypoc-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}", Iso(DateTimeOffset.UtcNow), NyPocReactionV1.Name, NyPocReactionV1.Id, NyPocReactionV1.RulesDoc,
            NyPocReactionV1.FrozenAt, NyPocReactionV1.SourceRun, sel, sessions.Count > 0 ? sessions.Min(s => s.W.Day).ToString("yyyy-MM-dd", Inv) : "",
            sessions.Count > 0 ? sessions.Max(s => s.W.Day).ToString("yyyy-MM-dd", Inv) : "", feeSide, baseSlip, tick, pv, (int)_plan.CloseOutBeforeEnd.TotalMinutes,
            "1m-OHLC (Collections) und Original-1m-Footprint (Bid/Ask je Rohpreis) der aufgenommenen Fenster London 08:00–11:00 UK und New York 09:30–12:00 ET.",
            sessions.Count, evaluable.Count, evaluable.Count(s => s.W.Key == "London"), evaluable.Count(s => s.W.Key == "NewYork"),
            coverage.Where(c => !c.Evaluable).GroupBy(c => c.Reason ?? "?").ToDictionary(g => g.Key, g => g.Count()), coverage,
            reactions.Count, confirmed.Count, metrics, baseT, baseS.ToDictionary(x => x.EntryId, x => x.Reason), splits, cost,
            NyPocAnalytics.WithoutBestDays(baseT, 1, 3, 5, 10), NyPocAnalytics.Periods(baseT, t => t.Day[..7]), NyPocAnalytics.Periods(baseT, t => NyPocAnalytics.Quarter(t.Day)),
            days.OrderBy(d => d, StringComparer.Ordinal).Select(d => new NyPocDayRow(d, baseT.Count(t => t.Day == d), Math.Round(baseT.Where(t => t.Day == d).Sum(t => t.Net), 2))).ToList(),
            phases, mc, bias, recon, risk, fresh, notes, reactions);
        Directory.CreateDirectory(_outDir);
        await using (var fsw = File.Create(Path.Combine(_outDir, res.RunId + ".json")))
            await JsonSerializer.SerializeAsync(fsw, res, Json, ct);
        _cache = (res.RunId, res);
        return res;
    }

    // ------------------------------------------------------------------ Rekonstruktion der Forschungszahl
    private static NyPocReconstruction Reconstruct(PoiRunResult src, List<NyPocTrade> v1Pair, List<NyPocTrade> v1Seq, Dictionary<int, PoiReaction> v1Rx, List<PoiSimSkip> v1Skips)
    {
        var srx = src.Reactions.ToDictionary(r => r.Id);
        var orig = src.Independent["fix2r"].Where(t => t.PoiTypes.Contains("ny-poc")).OrderBy(t => t.EntryUtc, StringComparer.Ordinal).ToList();
        string K(PoiReaction r) => $"{r.SessionId}|{Iso(r.DecidedAt)}|{r.Direction}";
        var oByKey = orig.ToDictionary(t => K(srx[t.ReactionId]));
        var vByKey = v1Pair.ToDictionary(t => K(v1Rx[t.ReactionId]));
        int overlaps = orig.Zip(orig.Skip(1)).Count(p => string.CompareOrdinal(p.Second.EntryUtc, p.First.ExitUtc) < 0);
        var multi = orig.Where(t => t.PoiTypes.Count > 1).ToList();
        int stopOther = orig.Count(t => srx[t.ReactionId].Hits.First(h => h.Type == "ny-poc").Stop != srx[t.ReactionId].Stop);
        var diffs = new List<NyPocDiff>();
        int stopDiffs = 0;
        foreach (var (k, o) in oByKey)
        {
            var r = srx[o.ReactionId];
            if (!vByKey.TryGetValue(k, out var v)) { diffs.Add(new("nur Forschung", r.SessionId, Iso(r.DecidedAt), r.Direction, o.Net, null, "Reaktion fehlt im eigenständigen Lauf.")); continue; }
            if (v.InitialStop != o.InitialStop || v.Net != o.Net)
            {
                stopDiffs++;
                var others = string.Join(", ", o.PoiTypes.Where(x => x != "ny-poc"));
                diffs.Add(new("anderer Stop", r.SessionId, Iso(r.DecidedAt), r.Direction, o.Net, v.Net,
                    $"Forschung: Stop {o.InitialStop:0.00} (weitester Stop der gebündelten Level {others}); V1: Stop {v.InitialStop:0.00} nur aus dem NY-POC."));
            }
        }
        foreach (var (k, v) in vByKey.Where(kv => !oByKey.ContainsKey(kv.Key)))
        {
            var r = v1Rx[v.ReactionId];
            diffs.Add(new("nur V1", r.SessionId, Iso(r.DecidedAt), r.Direction, null, v.Net, "Reaktion nur im eigenständigen Lauf (in der Forschung durch ein anderes Level an derselben Kerze widersprüchlich oder anders gebündelt)."));
        }
        var seqIds = v1Seq.Select(t => t.ReactionId).ToHashSet();
        var blocked = v1Pair.Where(t => !seqIds.Contains(t.ReactionId) && v1Skips.Any(s => s.EntryId == t.ReactionId && s.Reason == "Position offen")).ToList();
        decimal? plus1 = src.Cells.FirstOrDefault(c => c.Variant == "preis" && c.Plan == "fix2r" && c.Mode == "paarweise" && c.Session == "Beide" && c.Setup == "alle" && c.Poi == "ny-poc")?.NetPlus1Tick;
        decimal oNet = orig.Sum(t => t.Net), pNet = v1Pair.Sum(t => t.Net), sNet = v1Seq.Sum(t => t.Net);
        var steps = new List<string>
        {
            $"Forschung (paarweise, jede Reaktion mit ny-poc unabhängig, Positionen dürfen sich überlappen): {orig.Count} Trades, {oNet:0.00} USD.",
            $"Davon {multi.Count} Trades mit weiteren getroffenen POIs ({multi.Sum(t => t.Net):0.00} USD) – in der Typauswertung auch bei diesen Typen gezählt; {stopOther} mit Stop eines anderen Levels.",
            $"Eigenständig, nur NY-POC, weiterhin paarweise: {v1Pair.Count} Trades, {pNet:0.00} USD (Differenz {pNet - oNet:0.00}: {stopDiffs} anderer Stop, {diffs.Count(d => d.Kind == "nur Forschung")} nur Forschung, {diffs.Count(d => d.Kind == "nur V1")} nur V1).",
            $"Max. 1 offene Position (ausführbar): {v1Seq.Count} Trades, {sNet:0.00} USD; {blocked.Count} Signale fielen in eine offene Position ({blocked.Sum(t => t.Net):0.00} USD paarweise).",
        };
        return new NyPocReconstruction(orig.Count, Math.Round(oNet, 2), plus1, overlaps, multi.Count, Math.Round(multi.Sum(t => t.Net), 2), stopOther,
            orig.Count(t => t.Setup == "A"), orig.Count(t => t.Setup == "B"), v1Pair.Count, Math.Round(pNet, 2), oByKey.Keys.Count(vByKey.ContainsKey),
            diffs.Count(d => d.Kind == "nur Forschung"), diffs.Count(d => d.Kind == "nur V1"), stopDiffs, Math.Round(pNet - oNet, 2), v1Seq.Count, Math.Round(sNet, 2),
            blocked.Count, Math.Round(blocked.Sum(t => t.Net), 2), steps, diffs);
    }

    // ------------------------------------------------------------------ Auswahlbias aus allen Zellen des Auswahl-Laufs
    private static NyPocSelectionBias SelectionBiasFrom(PoiRunResult r)
    {
        var rx = r.Reactions.ToDictionary(x => x.Id);
        var types = PoiCatalog.Types.Where(t => t.BlockedReason is null).Select(t => t.Key).ToList();
        var cells = new List<NyPocAnalytics.Cell>();
        foreach (var v in PoiReactionDetector.VariantIds)
            foreach (var p in PoiMomentumService.Plans)
                foreach (var mode in new[] { "paarweise", "realistisch" })
                {
                    var trades = mode == "paarweise" ? r.Independent[p].Where(t => rx[t.ReactionId].Variants[v] == "ja").ToList() : r.Sequential[$"{v}|{p}"];
                    foreach (var sess in new[] { "London", "NewYork", "Beide" })
                        foreach (var setup in new[] { "alle", "A", "B" })
                            foreach (var poi in types.Prepend("alle"))
                            {
                                var tr = trades.Where(t => (sess == "Beide" || t.Session == sess) && (setup == "alle" || t.Setup == setup) && (poi == "alle" || t.PoiTypes.Contains(poi)))
                                    .Select(t => (t.Day, t.Net)).ToList();
                                cells.Add(new NyPocAnalytics.Cell($"{v}|{p}|{mode}|{sess}|{setup}|{poi}", mode == "paarweise", tr));
                            }
                }
        return NyPocAnalytics.SelectionBias(r.RunId, cells, "preis|fix2r|paarweise|Beide|alle|ny-poc");
    }

    // ------------------------------------------------------------------ Neue, ungesehene Sessions (nach dem Einfrieren)
    private List<NyPocFreshDay> FreshDays(string symbol, decimal tick, decimal pv, decimal feeSide, int slip)
    {
        var res = new List<NyPocFreshDay>();
        var days = new List<(string Session, DateOnly Day)>();
        var meta = Path.Combine(_freshDir, "days.json");
        if (File.Exists(meta))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(meta));
            foreach (var d in doc.RootElement.GetProperty("days").EnumerateArray())
                if (d.TryGetProperty("used", out var u) && u.GetBoolean())
                    days.Add((d.GetProperty("session").GetString()!, DateOnly.ParseExact(d.GetProperty("day").GetString()!, "yyyy-MM-dd", Inv)));
        }
        days.Add(("London", new DateOnly(2026, 12, 3)));   // Echt-Tick-Mitschnitt (4RxV) – Kandidat für die synchrone Tick-Ansicht
        var fresh = LoadSessions(_freshDir, symbol).ToDictionary(s => (s.W.Key, s.W.Day));
        foreach (var (key, day) in days.Distinct().OrderBy(x => x.Day))
        {
            var pd = NyPocReactionV1.PreviousWeekday(day);
            var vol = Volume("NewYork", pd);
            if (vol is null)
            {
                res.Add(new(key, day.ToString("yyyy-MM-dd", Inv), false, $"Kein NY-Profil {pd:dd.MM.} (kein Footprint mit Volumen je Preis für das NY-Fenster{(pd == new DateOnly(2026, 11, 26) ? "; 26.11. Thanksgiving" : "")}) – NY-POC nicht berechenbar.", 0, 0));
                continue;
            }
            if (!fresh.TryGetValue((key, day), out var s)) { res.Add(new(key, day.ToString("yyyy-MM-dd", Inv), false, "Keine 1m-Kerzen der Session im Bestand.", 0, 0)); continue; }
            var w = _plan.WindowsFor(pd).First(x => x.Key == "NewYork");
            var level = NyPocReactionV1.Level(new PoiSessionData("NewYork", pd, w.StartUtc, w.EndUtc, 0, 0, vol), tick, _zoneGrid, out _);
            var rx = NyPocReactionV1.Detect(s.W, s.Bars, _ => null, level, tick, _zoneGrid).Where(r => r.Status == "bestätigt").ToList();
            var (tr, _) = new PoiTradeSimulator(tick, pv, feeSide, slip, NyPocReactionV1.RMultiple).RunSequential(new[] { new PoiSimSession(s.Bars, s.W.CloseOutUtc,
                rx.Select(r => new PoiSimEntry(r.Id, r.Direction == "Long", r.Stop, r.DecidedAt, r.BarClose, r.Day)).ToList()) }, PoiExitPlan.Fixed2R, new PoiRiskModel());
            res.Add(new(key, day.ToString("yyyy-MM-dd", Inv), true, "ausgewertet nach Einfrieren", tr.Count, Math.Round(tr.Sum(t => t.Net), 2)));
        }
        return res;
    }

    // ------------------------------------------------------------------ Lesen
    public NyPocRunResult? Get(string id)
    {
        if (id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !id.StartsWith("nypoc-", StringComparison.Ordinal)) return null;
        if (_cache is { } c && c.Id == id) return c.R;
        var p = Path.Combine(_outDir, id + ".json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        var r = JsonSerializer.Deserialize<NyPocRunResult>(fs, Json);
        if (r is not null) _cache = (id, r);
        return r;
    }

    public IReadOnlyList<NyPocRunSummary> List()
    {
        if (!Directory.Exists(_outDir)) return Array.Empty<NyPocRunSummary>();
        return Directory.GetFiles(_outDir, "nypoc-*.json").OrderByDescending(x => x).Select(f => Get(Path.GetFileNameWithoutExtension(f))).Where(r => r is not null)
            // Szenario-Lauf: Kennzahlen des Szenarios (sonst sähe er aus wie der 1-MNQ-Basislauf).
            .Select(r => (r!, M: r!.Risk?.Metrics ?? r!.Metrics))
            .Select(x => new NyPocRunSummary(x.Item1.RunId, x.Item1.CreatedUtc, x.Item1.Sessions, $"{De(x.Item1.From)} – {De(x.Item1.To)}", x.M.Trades, x.M.Net, x.M.ProfitFactor,
                x.M.MaxDrawdown, x.Item1.Risk is not null)).ToList();
        static string De(string d) => d.Length == 10 ? $"{d[8..10]}.{d[5..7]}.{d[..4]}" : d;
    }

    /// <summary>Bericht ohne Reaktionsliste (die ist nur für das Replay nötig).</summary>
    public object? View(string id) => Get(id) is { } r ? r with { ReactionList = Array.Empty<PoiReaction>() } : null;

    /// <summary>Trade-Replay: Reaktion mit Entscheidungsspur, Basis-Trade (und Risiko-Trade), Skip-Grund, vorheriges NY-Profil.</summary>
    public object? Trade(string id, int rid)
    {
        var r = Get(id);
        var rx = r?.ReactionList.FirstOrDefault(x => x.Id == rid);
        if (r is null || rx is null) return null;
        var day = DateOnly.ParseExact(rx.Day, "yyyy-MM-dd", Inv);
        var pd = NyPocReactionV1.PreviousWeekday(day);
        object? profile = null;
        if (Volume("NewYork", pd) is { } vol)
        {
            var w = _plan.WindowsFor(pd).FirstOrDefault(x => x.Key == "NewYork");
            var pr = SessionContext.Profile(vol);
            var rows = vol.GroupBy(kv => Math.Floor(kv.Key / _zoneGrid) * _zoneGrid).OrderBy(g => g.Key).Select(g => new[] { g.Key, g.Sum(x => x.Value) }).ToList();
            profile = new
            {
                day = pd.ToString("yyyy-MM-dd", Inv), startUtc = w is null ? null : Iso(w.StartUtc), endUtc = w is null ? null : Iso(w.EndUtc), grid = _zoneGrid,
                poc = pr.Poc, vah = pr.Vah, val = pr.Val, total = pr.Total, rows,
                lvn = PoiCatalog.Lvn(vol, _zoneGrid).Select(z => new { low = z.Low, high = z.High + _zoneGrid - 0.25m }).ToList(),
            };
        }
        return new
        {
            reaction = rx, trade = r.Trades.FirstOrDefault(t => t.ReactionId == rid), riskTrade = r.Risk?.Trades.FirstOrDefault(t => t.ReactionId == rid),
            skip = r.Skips.TryGetValue(rid, out var s) ? s : null, profile, slippage = r.SlippageTicks, rMultiple = NyPocReactionV1.RMultiple, pointValue = r.PointValue,
        };
    }
}
