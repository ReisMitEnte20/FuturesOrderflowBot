using System.Globalization;
using System.Text.Json;
using TradingBot.Application.Strategies.Research;
using TradingBot.Application.Strategies.Research.OrderflowV2;
using TradingBot.Backtesting.Ohlc;
using TradingBot.DevDashboard.Services;

namespace TradingBot.DevDashboard.Services.Research;

// Tagesmanagement & Selective Trader V1 (docs/DAILY_TRADE_MANAGEMENT_RULES.md): Tradeanzahl, Reihenfolge, Tagesregeln D0–D10 + ST1, Giveback,
// Zerlegung „Unklarer Markt“ + Market Regime V2, Setup-Qualität. Gleiche Signale/Fills wie Smart Orderflow V2 – nur die Einstiegsentscheidung ändert sich.
// Nur Simulation – keine Orders, keine Broker.

public sealed record DtmRequest(decimal? SlippageTicks = null);
public sealed record DtmFunnelRow(string Strategy, int Zones, int Touches, int Candidates, int Confirmed, string Note);
public sealed record DtmCountRow(string Config, string Label, int Signals, int Trades, int Blocked, IReadOnlyDictionary<string, int> BlockedBy, decimal PerDay, decimal PerLondon,
    decimal PerNy, decimal MedianDay, int MaxDay, int Days0, int Days1, int Days2, int Days3to5, int DaysOver5, IReadOnlyList<int> Histogram);
public sealed record DtmOrderRow(string Config, string Scope, string Group, int N, decimal? WinRate, decimal Net, decimal? Expectancy, decimal? ProfitFactor, decimal? AvgRisk, decimal? AvgR, decimal Fees);
public sealed record DtmCondRow(string Config, string Condition, int N, decimal? WinRate, decimal Net, decimal? Expectancy, decimal? ProfitFactor, decimal? AvgR);
public sealed record DtmRuleCell(string Config, string Rule, string Label, int Trades, decimal Net, decimal? ProfitFactor, decimal MaxDrawdown, decimal? WinRate, decimal? Expectancy,
    decimal DeltaNet, decimal DeltaDd, int DeltaTrades, decimal PreventedLosses, int PreventedLossTrades, decimal MissedWinners, int MissedWinnerTrades, decimal SavedFees,
    decimal AddedNet, int AddedTrades, decimal KeptDayProfit, decimal LostDayProfit, int AffectedDays, int TriggerDays, int DaysWith2, int DaysWith3, decimal CiLow, decimal CiHigh,
    decimal P, decimal HolmP, decimal HistoryBonferroniP, IReadOnlyList<decimal> ThirdsDelta, bool Improves, bool ReducesDd, string? Note, IReadOnlyList<NyPocDayRow> Daily);
public sealed record DtmGiveDay(string Day, int Trades, decimal High, decimal Final, decimal Giveback, decimal? Share, int? FromTrade, decimal? London, decimal? NewYork, int BestStopAfter, decimal BestStopNet);
public sealed record DtmGiveSummary(string Config, int Days, int DaysWithTrades, int DaysWithHigh, int DaysGiveback, decimal TotalGiveback, decimal AvgGivebackPerDay, decimal AvgGivebackOnDays,
    decimal? MedianShare, int Share50, int FullGiveback, int LondonPos, int NyDestroyed, int NyPartly, int NyImprovedAfterPos, int LondonNeg, int NyRescued, int NyWorsenedAfterNeg,
    decimal NyNetAfterLondonPos, decimal NyNetAfterLondonNeg, decimal ActualNet, decimal HindsightBestNet, decimal SkipNyAfterLondonPosNet, IReadOnlyList<DtmGiveDay> DayRows);
public sealed record DtmRegimeRow(string Group, string Key, int Minutes, decimal Share, int LondonMinutes, int NyMinutes, int V1Trades, decimal V1Net, decimal? V1Expectancy, int PfTrades, decimal PfNet, string Example);
public sealed record DtmFeatureRow(string Strategy, string Feature, string High, string Low, int NHigh, int NLow, decimal? ExpHigh, decimal? ExpLow, decimal? Diff,
    IReadOnlyList<decimal?> ThirdDiffs, decimal? LondonDiff, decimal? NyDiff, decimal P, decimal HolmP, bool Stable, string Note);
public sealed record DtmRunResult(string RunId, string CreatedUtc, string SourceRun, bool IdsMatch, string RulesDoc, string FrozenAt, decimal FeePerSide, int SlippageTicks,
    decimal TickSize, decimal PointValue, int Days, int LondonSessions, int NySessions, int Signals, string D0Check, IReadOnlyList<DtmFunnelRow> Funnel, IReadOnlyList<DtmCountRow> Counts,
    IReadOnlyList<DtmOrderRow> Order, IReadOnlyList<DtmCondRow> Conditions, IReadOnlyList<DtmRules> Rules, IReadOnlyList<string> RuleConfigs, IReadOnlyList<DtmRuleCell> Cells,
    IReadOnlyList<DtmGiveSummary> Giveback, IReadOnlyList<DtmRegimeRow> Regime, IReadOnlyList<DtmFeatureRow> Features, bool AnyStableFeature, int HistoryCells, IReadOnlyList<string> Notes);
public sealed record DtmRunSummary(string RunId, string CreatedUtc, string SourceRun, int Comparisons, int Improves, int ReducesDd, decimal V1Net, decimal V1St1Net, decimal PfNet, decimal PfSt1Net);

public sealed partial class OrderflowV2Service
{
    public const string DtmRulesDoc = "docs/DAILY_TRADE_MANAGEMENT_RULES.md", DtmFrozenAt = "2026-12-07";
    public static readonly string[] DtmConfigs = { "s1-ny-poc", "portfolio", "router", "s2-voll", "s3-any", "s3-retest", "s4-voll" };
    private static readonly string[] FeatureStrategies = { "s1-ny-poc", "s2-voll", "s3-any", "s4-voll" };
    private sealed record SigX(int? Structure, decimal? RelVol, decimal? RelVolume, decimal? Dist, int MinFromStart, int MinToClose, string V2State, string? Unclear);
    private (string Id, DtmRunResult R)? _dtmCache;
    private (string Id, List<OfV2Row> Rows)? _dtmRows;
    private static readonly HashSet<int> Empty = new();
    private string DtmDir => Path.Combine(Path.GetDirectoryName(_outDir)!, "dtm-runs");

    public async Task<DtmRunResult> RunDailyAsync(DtmRequest req, CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein Smart-Orderflow-V2-/Tagesmanagement-Lauf.");
        try { return await Task.Run(() => RunDailyCore(req, ct), ct); }
        finally { _one.Release(); }
    }

    private static List<OfV2Row> SelectRows(string config, IEnumerable<OfV2Row> src)
    {
        var xs = src.Where(r => InConfig(config, r)).ToList();
        return config is "router" or "portfolio" ? Prioritize(xs) : xs;
    }

    /// <summary>Tages-R je Tag: Median des geplanten Risikos (1 MNQ, inkl. Kostenpuffer) der letzten 50 Signale vor dem Tag; &lt; 10 → null.</summary>
    private static Dictionary<string, decimal?> DayR(IReadOnlyList<OfV2Row> sel, IEnumerable<string> days, decimal pv, decimal buffer)
    {
        var sorted = sel.OrderBy(r => r.DecidedAt, StringComparer.Ordinal).ToList();
        var res = new Dictionary<string, decimal?>();
        foreach (var d in days.OrderBy(x => x, StringComparer.Ordinal))
        {
            var prior = sorted.Where(r => string.CompareOrdinal(r.Day, d) < 0).TakeLast(50).Select(r => Math.Abs(r.RefPrice - r.Stop) * pv + buffer).ToList();
            res[d] = prior.Count >= 10 ? Math.Round(Median(prior)!.Value, 2) : null;
        }
        return res;
    }

    private async Task<DtmRunResult> RunDailyCore(DtmRequest req, CancellationToken ct)
    {
        var (instrument, fee, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal feeSide = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
        decimal tick = instrument.TickSize, pv = instrument.PointValue;
        int slip = (int)Math.Round(req.SlippageTicks ?? fee.EstimatedSlippageTicks);
        decimal buffer = 2m * feeSide + 2m * slip * tick * pv;
        var full = Sessions(instrument.Symbol);
        var byKey = full.ToDictionary(s => (s.W.Key, s.W.Day));
        var hist = new Dictionary<string, List<IReadOnlyList<FiveBar>>>();
        var rows = new List<OfV2Row>();
        var sx = new Dictionary<int, SigX>();
        var counts = new Dictionary<string, int>();
        var minutes = new Dictionary<(string G, string K, string S), int>();
        var example = new Dictionary<(string, string), string>();
        var sim1 = new OrderflowV2Simulator(tick, pv, feeSide, slip);
        int id = 1;
        foreach (var (s, idx) in full.Select((s, i) => (s, i)))
        {
            ct.ThrowIfCancellationRequested();
            var map = Footprint(s);
            _vol[s.W.Id] = VolumeOf(map);
            var prior = Prior(hist, s.W.Key);
            var (ctx, sig) = Evaluate(idx, full, byKey, tick, map, prior, ref id, null, null, null, counts);
            var reasons = MarketRegimeV2.ReasonsFor(ctx.Regimes);
            var v2 = ctx.Regimes.Select(MarketRegimeV2.Classify).ToArray();
            for (int i = 0; i < ctx.Regimes.Length; i++)
            {
                if (reasons[i] is { } u) { minutes[("unklar", u, s.W.Key)] = minutes.GetValueOrDefault(("unklar", u, s.W.Key)) + 1; }
                minutes[("v2", v2[i].State, s.W.Key)] = minutes.GetValueOrDefault(("v2", v2[i].State, s.W.Key)) + 1;
                minutes[("v1", ctx.Regimes[i].Regime, s.W.Key)] = minutes.GetValueOrDefault(("v1", ctx.Regimes[i].Regime, s.W.Key)) + 1;
                example.TryAdd(("v2", v2[i].State), v2[i].Reason);
            }
            var ix = OrderflowV2Simulator.Index(s.Bars);
            foreach (var g in sig)
            {
                rows.Add(Row(g, s, ix, sim1));
                var st = ctx.Regimes[g.Bar];
                sx[g.Id] = new SigX(st.Structure, st.RelVol, st.RelVolume, st.Dist, g.Bar + 1, (int)Math.Round((s.W.CloseOutUtc - g.DecidedAt).TotalMinutes), v2[g.Bar].State, reasons[g.Bar]);
            }
            var fives = MarketRegimeEngine.FiveBars(s.Bars, s.Bars.Select(b => map.TryGetValue(b.OpenTime, out var m) ? (decimal?)(m.Ask + m.Bid) : null).ToList(), s.W.StartUtc);
            if (!hist.TryGetValue(s.W.Key, out var hl)) hist[s.W.Key] = hl = new();
            hl.Add(fives);
        }
        var sessions = full;
        var days = sessions.Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        int nLon = sessions.Count(s => s.W.Key == "London"), nNy = sessions.Count(s => s.W.Key == "NewYork");
        var notes = new List<string>();

        // ---- Abgleich mit dem Standardlauf V2 (gleiche Signale → Replay nutzbar)
        var src = List().FirstOrDefault(r => r.Standard)?.RunId ?? "";
        var srcRows = src != "" ? Rows(src) : null;
        bool idsMatch = srcRows is not null && srcRows.Count == rows.Count && srcRows.Zip(rows).All(z => z.First.Id == z.Second.Id && z.First.DecidedAt == z.Second.DecidedAt && z.First.Strategy == z.Second.Strategy);
        notes.Add(idsMatch ? $"Signale identisch mit dem V2-Standardlauf {src} ({rows.Count} Signale) – Replay nutzt dessen Sitzungsdaten."
            : $"ACHTUNG: Signale weichen vom V2-Standardlauf {src} ab ({srcRows?.Count ?? 0} vs. {rows.Count}).");

        // ---- Sequenz mit Tagesmanagement
        var sim = new OrderflowV2Simulator(tick, pv, feeSide, slip);
        (List<NyPocTrade> T, List<V2SimSkip> S, IReadOnlyList<DtmEvent> E) Seq(List<OfV2Row> sel, DtmRules? rules, Func<string, decimal?> rOf)
        {
            var byId = sel.ToDictionary(r => r.Id);
            var bySess = sel.GroupBy(r => $"{r.Session}:{r.Day}").ToDictionary(g => g.Key, g => g.ToList());
            var ss = sessions.Select(s => new V2SimSession(s.Bars, s.W.CloseOutUtc, (bySess.GetValueOrDefault(s.W.Id) ?? new()).Select(Entry).ToList(), s.W.Key));
            var eng = rules is null ? null : new DailyTradeManagementEngine(rules, rOf);
            var (tr, sk) = sim.RunSequential(ss, e => PrimaryExit(byId[e.Id].Strategy), null, eng);
            return (tr.Select(t => ToTrade(byId[t.EntryId], t)).ToList(), sk, eng?.Log ?? (IReadOnlyList<DtmEvent>)Array.Empty<DtmEvent>());
        }
        Func<string, decimal?> NoR = _ => null;

        // ---- Phase 1: Trichter + Tradeanzahl je Konfiguration (D0)
        int C(string k) => counts.GetValueOrDefault(k);
        var funnel = new List<DtmFunnelRow>
        {
            new("S1 (6 Vorsession-Level)", S1Levels.Sum(l => C($"zone:S1-{l}")), S1Levels.Sum(l => C($"touch:S1-{l}")), S1Levels.Sum(l => C($"cand:S1-{l}")), S1Levels.Sum(l => C($"conf:S1-{l}")),
                "Zonen = Level je Session; Kandidaten = alle V1-Reaktionen (auch widersprüchlich/Close-Out)"),
        };
        foreach (var l in S1Levels) funnel.Add(new($"S1 {l}", C($"zone:S1-{l}"), C($"touch:S1-{l}"), C($"cand:S1-{l}"), C($"conf:S1-{l}"), ""));
        foreach (var (sid, vs) in new[] { ("S2", OrderflowV2Engine.S2Variants), ("S3", OrderflowV2Engine.S3Variants), ("S4", OrderflowV2Engine.S4Variants) })
            foreach (var v in vs) funnel.Add(new($"{sid} {v}", C("zone:SmartPoi"), C("touch:SmartPoi"), C($"cand:{sid}-{v}"), C($"conf:{sid}-{v}"), "Zonen/Berührungen: gemeinsame Smart-POI-Zonen aller Sessions"));
        var d0 = new Dictionary<string, (List<NyPocTrade> T, List<V2SimSkip> S)>();
        var countRows = new List<DtmCountRow>();
        foreach (var c in Configs)
        {
            ct.ThrowIfCancellationRequested();
            var sel = SelectRows(c.Id, rows);
            var (t, sk, _) = Seq(sel, null, NoR);
            d0[c.Id] = (t, sk);
            var perDay = days.Select(d => t.Count(x => x.Day == d)).ToList();
            var hist11 = Enumerable.Range(0, 11).Select(k => k < 10 ? perDay.Count(n => n == k) : perDay.Count(n => n >= 10)).ToList();
            countRows.Add(new DtmCountRow(c.Id, c.Label, sel.Count, t.Count, sel.Count - t.Count, sk.GroupBy(x => x.Reason).ToDictionary(g => g.Key, g => g.Count()),
                Math.Round(t.Count / (decimal)days.Count, 2), Math.Round(t.Count(x => x.Session == "London") / (decimal)Math.Max(1, nLon), 2),
                Math.Round(t.Count(x => x.Session == "NewYork") / (decimal)Math.Max(1, nNy), 2), Median(perDay.Select(x => (decimal)x).ToList()) ?? 0, perDay.Max(),
                perDay.Count(n => n == 0), perDay.Count(n => n == 1), perDay.Count(n => n == 2), perDay.Count(n => n is >= 3 and <= 5), perDay.Count(n => n > 5), hist11));
        }
        var v1 = d0["s1-ny-poc"].T;
        string d0Check = $"D0 V1: {v1.Count} Trades, {Math.Round(v1.Sum(x => x.Net), 2).ToString("0.00", Inv)} USD (Benchmark 142 / 3880.74 USD)";
        notes.Add(d0Check);

        // ---- Phase 2: Reihenfolge + Bedingungen (D0, 7 Konfigurationen)
        var order = new List<DtmOrderRow>(); var conds = new List<DtmCondRow>();
        decimal Risk(NyPocTrade t) => t.RPoints * pv * t.Qty;
        DtmOrderRow ORow(string cfg, string scope, string grp, List<NyPocTrade> xs)
        {
            var sd = Side(xs.Select(x => x.Net).ToList());
            var rs = xs.Where(x => Risk(x) > 0).ToList();
            return new(cfg, scope, grp, xs.Count, sd.WinRate, Math.Round(sd.Net, 2), sd.Expectancy, sd.ProfitFactor, xs.Count > 0 ? Math.Round(xs.Average(Risk), 2) : null,
                rs.Count > 0 ? Math.Round(rs.Average(x => x.Net / Risk(x)), 3) : null, Math.Round(xs.Sum(x => x.Fees), 2));
        }
        string Grp(int n) => n >= 6 ? "≥ 6" : n.ToString(Inv);
        foreach (var cfg in DtmConfigs)
        {
            var t = d0[cfg].T.OrderBy(x => x.EntryUtc, StringComparer.Ordinal).ToList();
            foreach (var (scope, key) in new[] { ("Tag", (Func<NyPocTrade, string>)(x => x.Day)), ("London", x => x.Session == "London" ? x.Day : ""), ("New York", x => x.Session == "NewYork" ? x.Day : "") })
            {
                var numbered = t.Where(x => key(x) != "").GroupBy(key).SelectMany(g => g.Select((x, i) => (x, n: i + 1))).ToList();
                foreach (var grp in new[] { "1", "2", "3", "4", "5", "≥ 6" }) order.Add(ORow(cfg, scope, grp, numbered.Where(q => Grp(q.n) == grp).Select(q => q.x).ToList()));
            }
            var bucket = new Dictionary<string, List<NyPocTrade>>();
            void Add(string k, NyPocTrade x) { if (!bucket.TryGetValue(k, out var l)) bucket[k] = l = new(); l.Add(x); }
            foreach (var g in t.GroupBy(x => x.Day))
            {
                decimal net = 0, high = 0; int cw = 0, cl = 0; bool newHigh = false;
                foreach (var x in g)
                {
                    Add("alle Trades", x);
                    if (cw == 1) Add("nach 1 Gewinner", x);
                    if (cw >= 2) Add("nach ≥ 2 Gewinnern in Folge", x);
                    if (cl == 1) Add("nach 1 Verlust", x);
                    if (cl >= 2) Add("nach ≥ 2 Verlusten in Folge", x);
                    if (cw + cl > 0 && net > 0) Add("Tagesergebnis positiv", x);
                    if (cw + cl > 0 && net < 0) Add("Tagesergebnis negativ", x);
                    if (newHigh) Add("nach neuem Tageshoch", x);
                    if (high > 0 && net < high) Add("nach Rückgabe eines Tagesgewinns", x);
                    if (cw + cl == 0) Add("erster Trade des Tages", x);
                    net += x.Net; newHigh = net > high; high = Math.Max(high, net);
                    if (x.Net > 0) { cw++; cl = 0; } else { cl++; cw = 0; }
                }
            }
            foreach (var k in new[] { "alle Trades", "erster Trade des Tages", "nach 1 Gewinner", "nach ≥ 2 Gewinnern in Folge", "nach 1 Verlust", "nach ≥ 2 Verlusten in Folge",
                         "Tagesergebnis positiv", "Tagesergebnis negativ", "nach neuem Tageshoch", "nach Rückgabe eines Tagesgewinns" })
            {
                var xs = bucket.GetValueOrDefault(k) ?? new();
                var o = ORow(cfg, "", k, xs);
                conds.Add(new DtmCondRow(cfg, k, o.N, o.WinRate, o.Net, o.Expectancy, o.ProfitFactor, o.AvgR));
            }
        }

        // ---- Phase 4 + 8: Tagesregeln je Konfiguration
        var dir = Path.Combine(DtmDir, $"dtm-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}");
        var runId = Path.GetFileName(dir);
        Directory.CreateDirectory(dir);
        var cells = new List<DtmRuleCell>();
        var rnd = new Random(20261207);
        var dsorted = days;
        var thirds = Enumerable.Range(0, 3).Select(q => dsorted.Skip(q * dsorted.Count / 3).Take((q + 1) * dsorted.Count / 3 - q * dsorted.Count / 3).ToHashSet()).ToList();
        foreach (var cfg in DtmConfigs)
        {
            ct.ThrowIfCancellationRequested();
            var sel = SelectRows(cfg, rows);
            var rmap = DayR(sel, days, pv, buffer);
            Func<string, decimal?> rOf = d => rmap.GetValueOrDefault(d);
            var baseRes = Seq(sel, DailyTradeManagementEngine.D0, rOf);
            var baseT = baseRes.T;
            var baseDay = days.ToDictionary(d => d, _ => 0m);
            foreach (var x in baseT) baseDay[x.Day] += x.Net;
            var baseIds = baseT.Select(x => x.ReactionId).ToHashSet();
            var perDayCount = baseT.GroupBy(x => x.Day).ToDictionary(g => g.Key, g => g.Count());
            var baseByDay = baseT.GroupBy(x => x.Day).ToDictionary(g => g.Key, g => g.Select(x => x.ReactionId).ToHashSet());
            decimal baseNet = baseT.Sum(x => x.Net), baseDd = NyPocAnalytics.ClosedDd(baseT.OrderBy(x => x.ExitUtc, StringComparer.Ordinal).Select(x => x.Net));
            foreach (var rule in DailyTradeManagementEngine.Presets)
            {
                var (t, _, ev) = rule.Id == "D0" ? baseRes : Seq(sel, rule, rOf);
                await using (var fs = File.Create(Path.Combine(dir, $"{cfg}.{rule.Id}.json"))) await JsonSerializer.SerializeAsync(fs, t, Json, ct);
                var m = NyPocAnalytics.Metrics(t, days, pv);
                var ids = t.Select(x => x.ReactionId).ToHashSet();
                var removed = baseT.Where(x => !ids.Contains(x.ReactionId)).ToList();
                var added = t.Where(x => !baseIds.Contains(x.ReactionId)).ToList();
                var dayNet = days.ToDictionary(d => d, _ => 0m);
                foreach (var x in t) dayNet[x.Day] += x.Net;
                var delta = days.Select(d => dayNet[d] - baseDay[d]).ToList();
                decimal dd = NyPocAnalytics.ClosedDd(t.OrderBy(x => x.ExitUtc, StringComparer.Ordinal).Select(x => x.Net));
                // gepaarter Tages-Bootstrap
                decimal lo = 0, hi = 0, p = 1m;
                if (rule.Id != "D0" && delta.Any(x => x != 0))
                {
                    var arr = delta.Select(x => (double)x).ToArray();
                    var boot = new double[5000];
                    for (int b = 0; b < boot.Length; b++) { double sum = 0; for (int k = 0; k < arr.Length; k++) sum += arr[rnd.Next(arr.Length)]; boot[b] = sum; }
                    Array.Sort(boot);
                    lo = (decimal)boot[(int)(0.025 * boot.Length)]; hi = (decimal)boot[(int)(0.975 * boot.Length) - 1];
                    p = (decimal)((boot.Count(x => x <= 0) + 1.0) / (boot.Length + 1.0));
                }
                int trig = ev.Where(e => e.Action is DtmAction.StopDay or DtmAction.StopSession).Select(e => e.State.Day).Distinct().Count();
                var thirdDelta = thirds.Select(h => Math.Round(days.Where(h.Contains).Sum(d => dayNet[d] - baseDay[d]), 2)).ToList();
                string? note = null;
                int with2 = perDayCount.Count(kv => kv.Value >= 2), with3 = perDayCount.Count(kv => kv.Value >= 3);
                if (rule.Id != "D0" && trig < Math.Max(1, perDayCount.Count) * 0.1m)
                    note = $"greift kaum: nur an {trig} von {perDayCount.Count} Handelstagen mit Trades ausgelöst ({with2} Tage mit ≥ 2 Trades)";
                if (rule.UsesR) { int nr = days.Count(d => rmap[d] is null); if (nr > 0) note = (note is null ? "" : note + "; ") + $"Tages-R an {nr} frühen Tagen nicht bestimmbar (R-Teile inaktiv)"; }
                cells.Add(new DtmRuleCell(cfg, rule.Id, rule.Label, t.Count, Math.Round(t.Sum(x => x.Net), 2), m.ProfitFactor, Math.Round(dd, 2), m.WinRate, m.Expectancy,
                    Math.Round(t.Sum(x => x.Net) - baseNet, 2), Math.Round(dd - baseDd, 2), t.Count - baseT.Count,
                    Math.Round(-removed.Where(x => x.Net < 0).Sum(x => x.Net), 2), removed.Count(x => x.Net < 0), Math.Round(removed.Where(x => x.Net > 0).Sum(x => x.Net), 2), removed.Count(x => x.Net > 0),
                    Math.Round(removed.Sum(x => x.Fees) - added.Sum(x => x.Fees), 2), Math.Round(added.Sum(x => x.Net), 2), added.Count,
                    Math.Round(delta.Where(x => x > 0).Sum(), 2), Math.Round(-delta.Where(x => x < 0).Sum(), 2), days.Count(d => !(baseByDay.GetValueOrDefault(d) ?? Empty).SetEquals(t.Where(x => x.Day == d).Select(x => x.ReactionId))),
                    trig, with2, with3, Math.Round(lo, 2), Math.Round(hi, 2), Math.Round(p, 5), 1m, 1m, thirdDelta, false, false, note,
                    days.Select(d => new NyPocDayRow(d, t.Count(x => x.Day == d), Math.Round(dayNet[d], 2))).Where(r => r.Trades > 0 || baseDay[r.Day] != 0).ToList()));
            }
        }
        // Holm über die 77 Vergleiche, Bonferroni Historie
        int histRules = PriorHistoryCells + Configs.Length + 77;
        var cmp = cells.Where(c => c.Rule != "D0").ToList();
        var ord = cmp.Select((c, i) => (c, i)).OrderBy(q => q.c.P).ToList();
        var holm = new decimal[cmp.Count]; decimal run = 0;
        for (int q = 0; q < ord.Count; q++) { run = Math.Max(run, Math.Min(1m, ord[q].c.P * (cmp.Count - q))); holm[ord[q].i] = Math.Round(run, 5); }
        for (int i = 0; i < cmp.Count; i++)
        {
            var c = cmp[i];
            var baseC = cells.First(x => x.Config == c.Config && x.Rule == "D0");
            bool improves = c.DeltaNet > 0 && holm[i] < 0.05m && c.DeltaDd <= 0 && c.ThirdsDelta.Count(x => x > 0) >= 2;
            bool reduces = c.DeltaDd < 0 && c.DeltaNet >= -0.1m * Math.Abs(baseC.Net);
            cells[cells.IndexOf(c)] = c with { HolmP = holm[i], HistoryBonferroniP = Math.Min(1m, Math.Round(c.P * histRules, 5)), Improves = improves, ReducesDd = reduces };
        }

        // ---- Phase 5: Giveback (D0, rückblickend)
        var give = new List<DtmGiveSummary>();
        foreach (var cfg in DtmConfigs)
        {
            var t = d0[cfg].T;
            var gdays = new List<DtmGiveDay>();
            foreach (var g in t.GroupBy(x => x.Day).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var xs = g.OrderBy(x => x.ExitUtc, StringComparer.Ordinal).ToList();
                decimal cum = 0, high = 0, best = 0; int hiIdx = 0, bestK = 0;
                for (int k = 0; k < xs.Count; k++) { cum += xs[k].Net; if (cum > high) { high = cum; hiIdx = k + 1; } if (cum > best) { best = cum; bestK = k + 1; } }
                decimal fin = cum, gb = high > 0 ? high - fin : 0;
                var lon = xs.Where(x => x.Session == "London").ToList(); var ny = xs.Where(x => x.Session == "NewYork").ToList();
                gdays.Add(new DtmGiveDay(g.Key, xs.Count, Math.Round(high, 2), Math.Round(fin, 2), Math.Round(gb, 2), high > 0 ? Math.Round(gb / high, 3) : null,
                    gb > 0 && hiIdx < xs.Count ? hiIdx + 1 : null, lon.Count > 0 ? Math.Round(lon.Sum(x => x.Net), 2) : null, ny.Count > 0 ? Math.Round(ny.Sum(x => x.Net), 2) : null, bestK, Math.Round(best, 2)));
            }
            var withHigh = gdays.Where(d => d.High > 0).ToList(); var gbDays = gdays.Where(d => d.Giveback > 0).ToList();
            var both = gdays.Where(d => d.London is not null && d.NewYork is not null).ToList();
            var lonPos = gdays.Where(d => d.London > 0).ToList(); var lonNeg = gdays.Where(d => d.London < 0).ToList();
            give.Add(new DtmGiveSummary(cfg, days.Count, gdays.Count, withHigh.Count, gbDays.Count, Math.Round(gbDays.Sum(d => d.Giveback), 2),
                Math.Round(gbDays.Sum(d => d.Giveback) / days.Count, 2), gbDays.Count > 0 ? Math.Round(gbDays.Average(d => d.Giveback), 2) : 0,
                Median(withHigh.Where(d => d.Share is not null).Select(d => d.Share!.Value).ToList()), withHigh.Count(d => d.Share >= 0.5m), withHigh.Count(d => d.Final <= 0),
                lonPos.Count, lonPos.Count(d => d.NewYork is not null && d.Final <= 0), lonPos.Count(d => d.NewYork < 0 && d.Final > 0), lonPos.Count(d => d.NewYork > 0),
                lonNeg.Count, lonNeg.Count(d => d.Final > 0), lonNeg.Count(d => d.NewYork < 0),
                Math.Round(lonPos.Sum(d => d.NewYork ?? 0), 2), Math.Round(lonNeg.Sum(d => d.NewYork ?? 0), 2), Math.Round(gdays.Sum(d => d.Final), 2),
                Math.Round(gdays.Sum(d => d.BestStopNet), 2), Math.Round(gdays.Sum(d => d.London > 0 ? d.London!.Value : d.Final), 2), gdays));
        }

        // ---- Phase 6: Unklar-Zerlegung + Regime V2 (beschreibend, V1 ohne Filter)
        var rowById = rows.ToDictionary(r => r.Id);
        int totalMin = minutes.Where(kv => kv.Key.G == "v1").Sum(kv => kv.Value);
        var pf = d0["portfolio"].T;
        var regime = new List<DtmRegimeRow>();
        foreach (var (grp, keys, keyOf) in new (string, string[], Func<SigX, string?>)[]
                 { ("unklar", MarketRegimeV2.UnclearReasons, x => x.Unclear), ("v2", MarketRegimeV2.All, x => x.V2State), ("v1", MarketRegimeEngine.All, _ => null) })
            foreach (var k in keys)
            {
                int lm = minutes.GetValueOrDefault((grp, k, "London")), nm = minutes.GetValueOrDefault((grp, k, "NewYork"));
                var vt = grp == "v1" ? v1.Where(x => rowById[x.ReactionId].Regime == k).ToList() : v1.Where(x => sx.TryGetValue(x.ReactionId, out var q) && keyOf(q) == k).ToList();
                var pt = grp == "v1" ? pf.Where(x => rowById[x.ReactionId].Regime == k).ToList() : pf.Where(x => sx.TryGetValue(x.ReactionId, out var q) && keyOf(q) == k).ToList();
                regime.Add(new DtmRegimeRow(grp, k, lm + nm, totalMin > 0 ? Math.Round(100m * (lm + nm) / totalMin, 2) : 0, lm, nm, vt.Count, Math.Round(vt.Sum(x => x.Net), 2),
                    vt.Count > 0 ? Math.Round(vt.Average(x => x.Net), 2) : null, pt.Count, Math.Round(pt.Sum(x => x.Net), 2), example.GetValueOrDefault((grp, k)) ?? ""));
            }

        // ---- Phase 7: Setup-Qualität (unabhängig, Primärausstieg) – kein Score
        var feats = new List<DtmFeatureRow>();
        decimal? IndNet(OfV2Row r) => r.Ind.Count == AllExits.Length ? r.Ind[Array.IndexOf(AllExits, PrimaryExit(r.Strategy))] : null;
        var featureDefs = new (string Name, string Hi, string Lo, Func<OfV2Row, SigX, bool?> F)[]
        {
            ("POI-Qualität", "≥ 3 unabhängige Quellen", "≤ 2", (r, x) => r.Zone.Sources.Count >= 3),
            ("POI-Herkunft", "Priorität P1", "P2/P3", (r, x) => r.Zone.Priority == 1),
            ("Marktstruktur", "in Signalrichtung", "nicht", (r, x) => x.Structure is { } st ? st == (r.Long ? 1 : -1) : null),
            ("Heavy Absorption", "ja", "nein", (r, x) => r.Of[0] == 'j' ? true : r.Of[0] == 'n' ? false : null),
            ("Delta-Divergenz", "ja", "nein", (r, x) => r.Of[4] == 'j' ? true : r.Of[4] == 'n' ? false : null),
            ("CVD-Divergenz", "ja", "nein", (r, x) => r.Of[5] == 'j' ? true : r.Of[5] == 'n' ? false : null),
            ("relative Volatilität", "relVol ≥ 1,0", "< 1,0", (r, x) => x.RelVol is { } v ? v >= 1m : null),
            ("relativer Volumenanstieg", "relVolumen ≥ 1,0", "< 1,0", (r, x) => x.RelVolume is { } v ? v >= 1m : null),
            ("Momentum", "Momentum-Shift ja", "nein", (r, x) => r.Of[10] == 'j' ? true : r.Of[10] == 'n' ? false : null),
            ("Abstand Hindernis", "Gegenzone ≥ 2R", "< 2R oder keine", (r, x) => r.OppTarget is { } o && Math.Abs(r.RefPrice - r.Stop) > 0 && Math.Abs(o - r.RefPrice) >= 2m * Math.Abs(r.RefPrice - r.Stop)),
            ("Chance-Risiko", "Gegenzone/Risiko ≥ 1,5", "< 1,5", (r, x) => r.OppTarget is { } o && Math.Abs(r.RefPrice - r.Stop) > 0 ? Math.Abs(o - r.RefPrice) / Math.Abs(r.RefPrice - r.Stop) >= 1.5m : null),
            ("Zustand der Session", "erste 60 min", "später", (r, x) => x.MinFromStart <= 60),
            ("frühere Reaktionen", "≥ 1 frühere Reaktion", "keine", (r, x) => r.Zone.PriorReactions >= 1),
            ("Entfernung VWAP", "|Abstand| ≤ 1 ATR", "> 1 ATR", (r, x) => x.Dist is { } d ? Math.Abs(d) <= 1m : null),
            ("verbleibende Sessionzeit", "≥ 60 min", "< 60 min", (r, x) => x.MinToClose >= 60),
        };
        var pvals = new List<decimal>();
        var frnd = new Random(7);
        DtmFeatureRow Test(string strat, string name, string hiL, string loL, List<(decimal Net, bool Hi, string Day, string Sess)> xs)
        {
            var h = xs.Where(q => q.Hi).Select(q => q.Net).ToList(); var l = xs.Where(q => !q.Hi).Select(q => q.Net).ToList();
            decimal? eh = h.Count > 0 ? Math.Round(h.Average(), 2) : null, el = l.Count > 0 ? Math.Round(l.Average(), 2) : null;
            decimal? diff = eh is { } a && el is { } b ? a - b : null;
            decimal p = 1m;
            if (diff is { } dobs && h.Count > 0 && l.Count > 0)
            {
                var all = xs.Select(q => (double)q.Net).ToArray(); int nh = h.Count, ext = 0;
                for (int it = 0; it < 2000; it++)
                {
                    var perm = all.OrderBy(_ => frnd.Next()).ToArray();
                    double dh = perm.Take(nh).Average(), dl = perm.Skip(nh).Average();
                    if (Math.Abs(dh - dl) >= Math.Abs((double)dobs) - 1e-9) ext++;
                }
                p = (decimal)((ext + 1.0) / 2001.0);
            }
            decimal? D(Func<(decimal Net, bool Hi, string Day, string Sess), bool> f, int min)
            {
                var ys = xs.Where(f).ToList(); var hh = ys.Where(q => q.Hi).ToList(); var ll = ys.Where(q => !q.Hi).ToList();
                return hh.Count >= min && ll.Count >= min ? Math.Round(hh.Average(q => q.Net) - ll.Average(q => q.Net), 2) : null;
            }
            var td = thirds.Select(th => D(q => th.Contains(q.Day), 1)).ToList();
            decimal? ld = D(q => q.Sess == "London", 10), nd = D(q => q.Sess == "NewYork", 10);
            pvals.Add(p);
            return new DtmFeatureRow(strat, name, hiL, loL, h.Count, l.Count, eh, el, diff, td, ld, nd, Math.Round(p, 5), 1m, false, "");
        }
        foreach (var strat in FeatureStrategies)
        {
            var sel = rows.Where(r => InConfig(strat, r) && IndNet(r) is not null && sx.ContainsKey(r.Id)).ToList();
            foreach (var (name, hiL, loL, f) in featureDefs)
                feats.Add(Test(strat, name, hiL, loL, sel.Select(r => (r, v: f(r, sx[r.Id]))).Where(q => q.v is not null).Select(q => (IndNet(q.r)!.Value, q.v!.Value, q.r.Day, q.r.Session)).ToList()));
            // bisheriges Tagesergebnis: nur ausgeführte D0-Trades (tatsächliches Netto)
            var tt = d0[strat].T.OrderBy(x => x.EntryUtc, StringComparer.Ordinal).ToList();
            var dayPos = new List<(decimal, bool, string, string)>(); var acc = new Dictionary<string, decimal>();
            foreach (var x in tt) { decimal before = acc.GetValueOrDefault(x.Day); dayPos.Add((x.Net, before > 0, x.Day, x.Session)); acc[x.Day] = before + x.Net; }
            feats.Add(Test(strat, "bisheriges Tagesergebnis", "Tagesnetto > 0", "≤ 0", dayPos));
        }
        var ordF = feats.Select((f, i) => (f, i)).OrderBy(q => q.f.P).ToList();
        var holmF = new decimal[feats.Count]; decimal runF = 0;
        for (int q = 0; q < ordF.Count; q++) { runF = Math.Max(runF, Math.Min(1m, ordF[q].f.P * (feats.Count - q))); holmF[ordF[q].i] = Math.Round(runF, 5); }
        for (int i = 0; i < feats.Count; i++)
        {
            var f = feats[i];
            int sign = Math.Sign(f.Diff ?? 0);
            bool signs = sign != 0 && f.ThirdDiffs.All(x => x is { } v && Math.Sign(v) == sign) && (f.LondonDiff is null || Math.Sign(f.LondonDiff.Value) == sign) && (f.NyDiff is null || Math.Sign(f.NyDiff.Value) == sign);
            bool stable = signs && f.NHigh >= 30 && f.NLow >= 30 && holmF[i] < 0.05m;
            string note = stable ? "stabil" : f.NHigh < 30 || f.NLow < 30 ? "zu wenige Signale (< 30 je Gruppe)" : !signs ? "Vorzeichen nicht stabil (Drittel/Sessions)" : "nicht signifikant nach Holm";
            feats[i] = f with { HolmP = holmF[i], Stable = stable, Note = note };
        }
        bool anyStable = feats.Any(f => f.Stable);
        notes.Add(anyStable ? "Mindestens ein Merkmal ist stabil – siehe Tabelle; trotzdem kein Holdout." : "Kein Merkmal ist stabil – es gibt keine belastbare Qualitätsstufe (keine A+-Bewertung).");
        notes.Add("Rückblickende Giveback- und Schlusspunkt-Analysen sind keine handelbaren Regeln.");
        notes.Add("Tages-R = Median des geplanten Risikos der letzten 50 Signale vor dem Tag (≥ 10 nötig); innerhalb des Tages fest.");

        int historyCells = PriorHistoryCells + Configs.Length + 77 + feats.Count;
        var res = new DtmRunResult(runId, Iso(DateTimeOffset.UtcNow), src, idsMatch, DtmRulesDoc, DtmFrozenAt, feeSide, slip, tick, pv, days.Count, nLon, nNy, rows.Count, d0Check,
            funnel, countRows, order, conds, DailyTradeManagementEngine.Presets, DtmConfigs, cells, give, regime, feats, anyStable, historyCells, notes);
        await using (var fs = File.Create(Path.Combine(dir, "signals.json"))) await JsonSerializer.SerializeAsync(fs, rows, Json, ct);
        await using (var fs = File.Create(Path.Combine(dir, "summary.json"))) await JsonSerializer.SerializeAsync(fs, res, Json, ct);
        _dtmCache = (runId, res); _dtmRows = (runId, rows);
        return res;
    }

    // ------------------------------------------------------------------ Lesen
    public DtmRunResult? GetDaily(string id)
    {
        if (!ValidDtmId(id)) return null;
        if (_dtmCache is { } c && c.Id == id) return c.R;
        var p = Path.Combine(DtmDir, id, "summary.json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        var r = JsonSerializer.Deserialize<DtmRunResult>(fs, Json);
        if (r is not null) _dtmCache = (id, r);
        return r;
    }

    private static bool ValidDtmId(string id) => id.StartsWith("dtm-", StringComparison.Ordinal) && id.Length < 40 && id.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '-');

    public IReadOnlyList<DtmRunSummary> ListDaily()
    {
        if (!Directory.Exists(DtmDir)) return Array.Empty<DtmRunSummary>();
        return Directory.GetDirectories(DtmDir, "dtm-*").OrderByDescending(x => x).Select(d => GetDaily(Path.GetFileName(d))).Where(r => r is not null).Select(r =>
        {
            decimal N(string c, string rule) => r!.Cells.FirstOrDefault(x => x.Config == c && x.Rule == rule)?.Net ?? 0;
            return new DtmRunSummary(r!.RunId, r.CreatedUtc, r.SourceRun, r.Cells.Count(c => c.Rule != "D0"), r.Cells.Count(c => c.Improves), r.Cells.Count(c => c.ReducesDd),
                N("s1-ny-poc", "D0"), N("s1-ny-poc", "ST1"), N("portfolio", "D0"), N("portfolio", "ST1"));
        }).ToList();
    }

    public IReadOnlyList<NyPocTrade>? DailyTrades(string id, string config, string rule)
    {
        if (!ValidDtmId(id) || !DtmConfigs.Contains(config) || DailyTradeManagementEngine.Find(rule) is null) return null;
        var p = Path.Combine(DtmDir, id, $"{config}.{rule}.json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        return JsonSerializer.Deserialize<List<NyPocTrade>>(fs, Json);
    }

    private List<OfV2Row>? DailyRows(string id)
    {
        if (!ValidDtmId(id)) return null;
        if (_dtmRows is { } c && c.Id == id) return c.Rows;
        var p = Path.Combine(DtmDir, id, "signals.json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        var rows = JsonSerializer.Deserialize<List<OfV2Row>>(fs, Json) ?? new();
        _dtmRows = (id, rows);
        return rows;
    }

    /// <summary>
    /// Ein Handelstag unter einer Regel, neu gerechnet (frische Engine je Tag ist exakt: Positionen enden vor Sessionende, Tageszustand startet bei 0):
    /// Ereignisse (Entscheidungen + Abschlüsse mit Zustand), ausgeführte Trades, blockierte Signale mit „wäre“-Trade (unabhängig simuliert), Session-Fenster.
    /// </summary>
    public async Task<object?> DailyDay(string id, string config, string rule, string day, CancellationToken ct)
    {
        var run = GetDaily(id); var rows = DailyRows(id); var rules = DailyTradeManagementEngine.Find(rule);
        if (run is null || rows is null || rules is null || !DtmConfigs.Contains(config) || !DateOnly.TryParseExact(day, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var d)) return null;
        var (instrument, _, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        var ss = Sessions(instrument.Symbol).Where(s => s.W.Day == d).OrderBy(s => s.W.StartUtc).ToList();
        var sel = SelectRows(config, rows);
        decimal buffer = 2m * run.FeePerSide + 2m * run.SlippageTicks * run.TickSize * run.PointValue;
        var rmap = DayR(sel, new[] { day }, run.PointValue, buffer);
        var dayRows = sel.Where(r => r.Day == day).ToList();
        var byId = dayRows.ToDictionary(r => r.Id);
        var sim = new OrderflowV2Simulator(run.TickSize, run.PointValue, run.FeePerSide, run.SlippageTicks);
        var eng = new DailyTradeManagementEngine(rules, x => rmap.GetValueOrDefault(x));
        var vs = ss.Select(s => new V2SimSession(s.Bars, s.W.CloseOutUtc, dayRows.Where(r => r.Session == s.W.Key).Select(Entry).ToList(), s.W.Key)).ToList();
        var (tr, sk) = sim.RunSequential(vs, e => PrimaryExit(byId[e.Id].Strategy), null, eng);
        var trades = tr.Select(t => new
        {
            id = t.EntryId, session = byId[t.EntryId].Session, strategy = $"{byId[t.EntryId].Strategy} {byId[t.EntryId].Variant}", side = t.Long ? "Long" : "Short",
            entryUtc = Iso(t.EntryUtc), entry = t.Entry, exitUtc = Iso(t.ExitUtc), exit = t.Exit, exitReason = t.ExitReason, net = t.Net, fees = t.Fees, stop = t.InitialStop, target = t.Target,
        }).ToList();
        var blocked = sk.Select(x =>
        {
            var r = byId[x.EntryId];
            var s = ss.First(q => q.W.Key == r.Session);
            var e = Entry(r);
            var ix = OrderflowV2Simulator.Index(s.Bars);
            var w = sim.Simulate(s.Bars, ix.TryGetValue(e.DecidedAt, out var k) ? k : -1, s.W.CloseOutUtc, e, PrimaryExit(r.Strategy), 1, out _);
            string kind = x.Reason.StartsWith("Tagesmanagement", StringComparison.Ordinal) ? "dtm" : x.Reason == "Position offen" ? "position" : "other";
            return new
            {
                id = x.EntryId, session = r.Session, strategy = $"{r.Strategy} {r.Variant}", side = r.Long ? "Long" : "Short", decidedAt = r.DecidedAt, reason = x.Reason, kind,
                wouldBe = w is null ? null : new { entryUtc = Iso(w.EntryUtc), entry = w.Entry, exitUtc = Iso(w.ExitUtc), exit = w.Exit, net = w.Net, exitReason = w.ExitReason, stop = w.InitialStop, target = w.Target },
            };
        }).ToList();
        var stored = DailyTrades(id, config, rule)?.Where(t => t.Day == day).Sum(t => t.Net);
        return new
        {
            run = id, config, rule, label = rules.Label, day, rUsd = rmap.GetValueOrDefault(day), maxTrades = rules.MaxTradesPerDay, lossLimitR = rules.StopAtLossR,
            consistent = stored is null || Math.Round(stored.Value, 2) == Math.Round(tr.Sum(t => t.Net), 2),
            sessions = ss.Select(s => new { key = s.W.Key, startUtc = Iso(s.W.StartUtc), endUtc = Iso(s.W.EndUtc), closeOutUtc = Iso(s.W.CloseOutUtc) }),
            events = eng.Log.Select(e => new
            {
                at = Iso(e.At), kind = e.Kind, entryId = e.EntryId, session = e.Session, action = e.Action?.ToString(), reason = e.Reason, net = e.Net,
                state = new { e.State.Trades, e.State.SessionTrades, e.State.Wins, e.State.Losses, e.State.ConsecWins, e.State.ConsecLosses, e.State.DayNet, e.State.DayHigh, e.State.Giveback,
                    e.State.RUsd, e.State.RemainingBudget, stop = e.State.Stop?.ToString(), e.State.StopReason, e.State.StopKind },
            }),
            trades, blocked,
        };
    }
}
