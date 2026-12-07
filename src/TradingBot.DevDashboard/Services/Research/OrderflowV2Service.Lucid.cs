using System.Globalization;
using System.Text.Json;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.DevDashboard.Services.Research;

// LucidFlex 50K – historische Challenge-Simulation (docs/LUCIDFLEX_50K_RULES.md): NY POC Reaction V1 unverändert (A) und mit −2R-Tageslimit (B, = D9),
// jeder historische Handelstag als Start eines neuen 50.000-USD-Kontos, 1–5 MNQ, Slippage 1–3 Ticks, offene Verluste intraday (MAE) oder nur realisiert.
// Überlappende Starttermine sind nicht unabhängig – keine Erfolgswahrscheinlichkeit. Nur Simulation – keine Orders, keine Verbindung zu einem Konto.

public sealed record LucidRequest(int[]? Sizes = null, int[]? Slippages = null);
public sealed record LucidTradeStat(string Variant, int Slip, int Trades, decimal Net, decimal WorstTrade, decimal MaxMaeUsd, int Ambiguous, decimal MaxDayLoss, decimal BestDay);
public sealed record LucidAgg(string Variant, int Micros, int Slip, string Mode, int Starts, int Passed, int Failed, int Incomplete, decimal? AvgTradingDays, decimal? MedianTradingDays,
    decimal? AvgCalendarDays, int? MinTradingDays, int? MaxTradingDays, int ConsistencyBlockedPassed, int ConsistencyBlockedOpen, int MinDaysBlocked, int FailedUncertain,
    int FailedByDllPath, decimal AvgDllHits, decimal? MedianMinBuffer, int FundedStarted, int FundedLost, int FundedLive, int FundedIncomplete, int WithPayout, decimal? AvgPayouts,
    decimal? AvgTraderPayout, decimal? MedianDaysToFirstPayout, int FundedUncertain);
public sealed record LucidSim(string Variant, int Micros, int Slip, string Mode, string Start, string EvalStatus, string? EvalEnd, int EvalTradingDays, int EvalCalendarDays, int EvalTrades,
    int DllHitsEval, bool ConsistencyBlocked, int ConsistencyBlockedDays, bool MinDaysBlocked, decimal MaxProfitEval, decimal MinBufferEval, bool EvalUncertain, string? EvalNote,
    string FundedStatus, string? FundedEnd, int FundedDays, int FundedTrades, int Payouts, decimal PayoutGross, decimal PayoutTrader, string? FirstPayoutDay, int DllHitsFunded,
    bool FundedUncertain, decimal FundedFinalBalance);
public sealed record LucidRunResult(string RunId, string CreatedUtc, string SourceRun, PropFirmProfile Profile, string RulesDoc, decimal FeePerSide, bool FeeIsExample, decimal TickSize,
    decimal PointValue, int Days, string From, string To, string[] Variants, int[] Sizes, int[] Slippages, string[] Modes, IReadOnlyList<LucidTradeStat> TradeStats,
    IReadOnlyList<LucidAgg> Aggregates, string Check, IReadOnlyList<string> Notes);
public sealed record LucidRunSummary(string RunId, string CreatedUtc, string SourceRun, int Simulations, int PassedA1, int StartsA1, int PassedB1);

public sealed partial class OrderflowV2Service
{
    public const string LucidRulesDoc = "docs/LUCIDFLEX_50K_RULES.md";
    public static readonly string[] LucidVariants = { "A", "B" };
    public static readonly string[] LucidModes = { "offen", "realisiert" };
    public static string LucidVariantLabel(string v) => v == "A" ? "NY POC V1 unverändert" : "NY POC V1 + Tagesverlustlimit −2R (D9)";
    private string LucidDir => Path.Combine(Path.GetDirectoryName(_outDir)!, "lucid-runs");
    private string RepoRoot => Path.GetFullPath(Path.Combine(_outDir, "..", "..", ".."));
    private string ProfilePath => Path.Combine(RepoRoot, "config", "propfirms", "lucidflex-50k.json");

    public async Task<LucidRunResult> RunLucidAsync(LucidRequest req, CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein V2-/Tagesmanagement-/Lucid-Lauf.");
        try { return await Task.Run(() => RunLucidCore(req, ct), ct); }
        finally { _one.Release(); }
    }

    /// <summary>Chronologische Tradefolge NY POC V1 (1 MNQ) – unverändert oder mit −2R-Tageslimit – bei gegebener Slippage.</summary>
    private (List<PropTrade> Trades, List<string> Days) LucidTrades(List<OfV2Row> rows, string variant, int slip, decimal tick, decimal pv, decimal feeSide)
    {
        var full = Sessions("MNQ");
        var days = full.Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var sel = SelectRows("s1-ny-poc", rows);
        var byId = sel.ToDictionary(r => r.Id);
        var sim = new OrderflowV2Simulator(tick, pv, feeSide, slip);
        DailyTradeManagementEngine? eng = null;
        if (variant == "B")
        {
            var rmap = DayR(sel, days, pv, 2m * feeSide + 2m * slip * tick * pv);
            eng = new DailyTradeManagementEngine(DailyTradeManagementEngine.Find("D9")!, d => rmap.GetValueOrDefault(d));
        }
        var vs = full.OrderBy(s => s.W.StartUtc).Select(s => new V2SimSession(s.Bars, s.W.CloseOutUtc,
            sel.Where(r => r.Day == DayOf(s) && r.Session == s.W.Key).Select(Entry).ToList(), s.W.Key)).ToList();
        var (tr, _) = sim.RunSequential(vs, e => PrimaryExit(byId[e.Id].Strategy), null, eng);
        return (tr.Select(t => new PropTrade(t.EntryId, byId[t.EntryId].Day, byId[t.EntryId].Session, t.EntryUtc, t.ExitUtc, t.Net, t.Fees, t.MaePoints, t.Ambiguous)).ToList(), days);
    }

    private async Task<LucidRunResult> RunLucidCore(LucidRequest req, CancellationToken ct)
    {
        if (!File.Exists(ProfilePath)) throw new InvalidOperationException($"Profil fehlt: config/propfirms/lucidflex-50k.json");
        var profile = PropFirmProfile.Load(ProfilePath);
        var (instrument, fee, _, feeExample) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal feeSide = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
        decimal tick = instrument.TickSize, pv = instrument.PointValue;
        var sizes = (req.Sizes is { Length: > 0 } s0 ? s0 : new[] { 1, 2, 3, 4, 5 }).Where(x => x is >= 1 and <= 40).Distinct().OrderBy(x => x).ToArray();
        var slips = (req.Slippages is { Length: > 0 } p0 ? p0 : new[] { 1, 2, 3 }).Where(x => x is >= 0 and <= 10).Distinct().OrderBy(x => x).ToArray();
        var src = List().FirstOrDefault(r => r.Standard)?.RunId ?? throw new InvalidOperationException("Kein V2-Standardlauf vorhanden.");
        var rows = Rows(src) ?? throw new InvalidOperationException("Signale des V2-Standardlaufs fehlen.");
        var runId = "lucid-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", Inv);
        var dir = Path.Combine(LucidDir, runId); Directory.CreateDirectory(dir);
        var stats = new List<LucidTradeStat>(); var aggs = new List<LucidAgg>(); var sims = new List<LucidSim>(); var notes = new List<string>();
        List<string> days = new(); string check = "";
        foreach (var v in LucidVariants)
            foreach (var slip in slips)
            {
                ct.ThrowIfCancellationRequested();
                var (trades, d) = LucidTrades(rows, v, slip, tick, pv, feeSide);
                days = d;
                File.WriteAllText(Path.Combine(dir, $"trades.{v}.{slip}.json"), JsonSerializer.Serialize(trades, Json));
                var byDay = trades.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.OrderBy(t => t.EntryUtc).ToList());
                var dayNet = byDay.Values.Select(l => l.Sum(t => t.Net1)).ToList();
                stats.Add(new LucidTradeStat(v, slip, trades.Count, trades.Sum(t => t.Net1), trades.Count > 0 ? trades.Min(t => t.Net1) : 0m,
                    trades.Count > 0 ? trades.Max(t => t.MaePoints) * pv : 0m, trades.Count(t => t.Ambiguous), dayNet.Count > 0 ? dayNet.Min() : 0m, dayNet.Count > 0 ? dayNet.Max() : 0m));
                if (v == "A" && slip == 1) check = $"A, 1 Tick: {trades.Count} Trades, {trades.Sum(t => t.Net1).ToString("0.00", Inv)} USD (Benchmark V1 142 / 3880.74)";
                foreach (var size in sizes)
                    foreach (var mode in LucidModes)
                    {
                        var opt = new PropSimOptions(size, mode == "offen", pv);
                        var res = Enumerable.Range(0, days.Count).Select(i => LucidFlexSimulator.Run(profile, days, byDay, i, opt, keepDays: false)).ToList();
                        var ls = res.Select(r => new LucidSim(v, size, slip, mode, r.Start, r.EvalStatus, r.EvalEnd, r.EvalTradingDays, r.EvalCalendarDays, r.EvalTrades, r.DllHitsEval,
                            r.ConsistencyBlocked, r.ConsistencyBlockedDays, r.MinDaysBlocked, r.MaxProfitEval, r.MinBufferEval, r.EvalUncertain, r.EvalNote, r.FundedStatus, r.FundedEnd,
                            r.FundedDays, r.FundedTrades, r.Payouts, r.PayoutGross, r.PayoutTrader, r.FirstPayoutDay, r.DllHitsFunded, r.FundedUncertain, r.FundedFinalBalance)).ToList();
                        sims.AddRange(ls);
                        aggs.Add(Agg(v, size, slip, mode, ls, days));
                    }
            }
        notes.Add(check);
        notes.Add($"{days.Count} Handelstage ({days.First()} – {days.Last()}) → je Variante/Größe/Slippage/Modus {days.Count} Startdaten, je Start ein neues {profile.StartBalance:0}-USD-Konto.");
        notes.Add("Überlappende Startdaten teilen sich dieselben Trades – die Ergebnisse sind nicht unabhängig und keine Erfolgswahrscheinlichkeit.");
        notes.Add("„offen“ = Grenzen intraday inkl. offenem Verlust (MAE des Trades, konservativ); „realisiert“ = nur geschlossene Trades. Die Dokumentation legt das nicht fest.");
        notes.Add("Handelstag = Tag mit mindestens einem Trade (Definition in der Dokumentation nicht genannt). Tage ohne Signal zählen nicht für die 3 Mindesttage.");
        notes.Add($"DLL {profile.DailyLossLimit:0} USD = Ihre aktivierte Konfiguration (Betrag in den Artikeln nicht genannt); in Funded ebenfalls angewendet.");
        if (feeExample) notes.Add("Gebühren aus dem Beispielprofil in config/fees – tatsächliche Lucid-Kommissionen können abweichen.");
        File.WriteAllText(Path.Combine(dir, "sims.json"), JsonSerializer.Serialize(sims, Json));
        var result = new LucidRunResult(runId, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), src, profile, LucidRulesDoc, feeSide, feeExample, tick, pv, days.Count,
            days.First(), days.Last(), LucidVariants, sizes, slips, LucidModes, stats, aggs, check, notes);
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(result, Json));
        return result;
    }

    private static decimal? Med(IEnumerable<decimal> xs) { var l = xs.OrderBy(x => x).ToList(); return l.Count == 0 ? null : l.Count % 2 == 1 ? l[l.Count / 2] : (l[l.Count / 2 - 1] + l[l.Count / 2]) / 2m; }

    private static LucidAgg Agg(string v, int size, int slip, string mode, List<LucidSim> ls, List<string> days)
    {
        var pass = ls.Where(x => x.EvalStatus == LucidFlexSimulator.Passed).ToList();
        var fail = ls.Where(x => x.EvalStatus == LucidFlexSimulator.Failed).ToList();
        var fund = pass;
        int Idx(string d) => days.IndexOf(d);
        var firstPay = fund.Where(x => x.FirstPayoutDay is not null).Select(x => (decimal)(Idx(x.FirstPayoutDay!) - Idx(x.EvalEnd!))).ToList();
        return new LucidAgg(v, size, slip, mode, ls.Count, pass.Count, fail.Count, ls.Count(x => x.EvalStatus == LucidFlexSimulator.Incomplete),
            pass.Count > 0 ? Math.Round((decimal)pass.Average(x => x.EvalTradingDays), 1) : null, Med(pass.Select(x => (decimal)x.EvalTradingDays)),
            pass.Count > 0 ? Math.Round((decimal)pass.Average(x => x.EvalCalendarDays), 1) : null, pass.Count > 0 ? pass.Min(x => x.EvalTradingDays) : null,
            pass.Count > 0 ? pass.Max(x => x.EvalTradingDays) : null, pass.Count(x => x.ConsistencyBlocked), ls.Count(x => x.EvalStatus != LucidFlexSimulator.Passed && x.ConsistencyBlocked),
            ls.Count(x => x.MinDaysBlocked), fail.Count(x => x.EvalUncertain), fail.Count(x => x.DllHitsEval > 0),
            ls.Count > 0 ? Math.Round((decimal)ls.Average(x => x.DllHitsEval), 2) : 0m, Med(ls.Select(x => x.MinBufferEval)),
            fund.Count, fund.Count(x => x.FundedStatus == LucidFlexSimulator.Failed), fund.Count(x => x.FundedStatus == LucidFlexSimulator.Live),
            fund.Count(x => x.FundedStatus == LucidFlexSimulator.Incomplete), fund.Count(x => x.Payouts > 0), fund.Count > 0 ? Math.Round((decimal)fund.Average(x => x.Payouts), 2) : null,
            fund.Count > 0 ? Math.Round(fund.Average(x => x.PayoutTrader), 2) : null, Med(firstPay), fund.Count(x => x.FundedUncertain));
    }

    // ------------------------------------------------------------------ Lesen
    private static bool ValidLucidId(string id) => id.StartsWith("lucid-", StringComparison.Ordinal) && id.All(c => char.IsLetterOrDigit(c) || c == '-');
    public LucidRunResult? GetLucid(string id)
    {
        if (!ValidLucidId(id)) return null;
        var p = Path.Combine(LucidDir, id, "summary.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<LucidRunResult>(File.ReadAllText(p), Json) : null;
    }
    public IReadOnlyList<LucidRunSummary> ListLucid()
    {
        if (!Directory.Exists(LucidDir)) return Array.Empty<LucidRunSummary>();
        return Directory.GetDirectories(LucidDir, "lucid-*").OrderByDescending(x => x).Select(d => GetLucid(Path.GetFileName(d))).Where(r => r is not null).Select(r =>
        {
            var a = r!.Aggregates.FirstOrDefault(x => x.Variant == "A" && x.Micros == 1 && x.Slip == 1 && x.Mode == "offen");
            var b = r.Aggregates.FirstOrDefault(x => x.Variant == "B" && x.Micros == 1 && x.Slip == 1 && x.Mode == "offen");
            return new LucidRunSummary(r.RunId, r.CreatedUtc, r.SourceRun, r.Aggregates.Sum(x => x.Starts), a?.Passed ?? 0, a?.Starts ?? 0, b?.Passed ?? 0);
        }).ToList();
    }
    public IReadOnlyList<LucidSim>? LucidSims(string id, string variant, int micros, int slip, string mode)
    {
        if (!ValidLucidId(id)) return null;
        var p = Path.Combine(LucidDir, id, "sims.json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        return JsonSerializer.Deserialize<List<LucidSim>>(fs, Json)!.Where(x => x.Variant == variant && x.Micros == micros && x.Slip == slip && x.Mode == mode).ToList();
    }
    /// <summary>Ein Konto im Detail (Tage, Grenzen, Ereignisse, Trades) – aus der gespeicherten Tradefolge neu gerechnet.</summary>
    public object? LucidAccount(string id, string variant, int micros, int slip, string mode, string start)
    {
        var run = GetLucid(id);
        if (run is null || !LucidVariants.Contains(variant) || !LucidModes.Contains(mode) || micros is < 1 or > 40) return null;
        var tp = Path.Combine(LucidDir, id, $"trades.{variant}.{slip}.json");
        if (!File.Exists(tp)) return null;
        var trades = JsonSerializer.Deserialize<List<PropTrade>>(File.ReadAllText(tp), Json)!;
        var byDay = trades.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.OrderBy(t => t.EntryUtc).ToList());
        var days = Sessions("MNQ").Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        int i = days.IndexOf(start);
        if (i < 0) return null;
        var r = LucidFlexSimulator.Run(run.Profile, days, byDay, i, new PropSimOptions(micros, mode == "offen", run.PointValue));
        var shown = r.Days.Select(d => d.Day).ToHashSet();
        return new
        {
            run = id, variant, label = LucidVariantLabel(variant), micros, slip, mode, profile = run.Profile, result = r,
            trades = trades.Where(t => shown.Contains(t.Day)).Select(t => new { t.Id, t.Day, t.Session, entryUtc = Iso(t.EntryUtc), exitUtc = Iso(t.ExitUtc), net = t.Net1 * micros, t.MaePoints, t.Ambiguous }),
        };
    }
}
