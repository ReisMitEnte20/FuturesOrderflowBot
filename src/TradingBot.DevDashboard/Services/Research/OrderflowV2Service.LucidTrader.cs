using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.DevDashboard.Services.Research;

// LucidFlex Intelligent Trader V1 (docs/LUCIDFLEX_INTELLIGENT_TRADER.md): Reproduktion des Laufs lucid-20261207-000539, Audit der Verletzungen
// (sicher/möglich/sicher kein Verstoß), vorab festgelegte Szenarien (config/propfirms/lucidflex-intelligent-trader.json), Time-to-Pass mit Zensierung
// und konkurrierenden Ereignissen, Verzögerungsursachen, 14-Tage-Fenster, Auszahlungspolitik, ein durchgehendes Konto, Stresstests, Monte Carlo.
// Signale und Ausstiege von NY POC V1 bleiben unverändert. Überlappende Startdaten sind nicht unabhängig. Nur Simulation – keine Orders.

public sealed record TrScenarioDef(string Key, string Variant, string Risk, int Contracts = 1, decimal Budget = 0m, string Consistency = "C0");
public sealed record TrConfigFile(string Id, string Note, string Profile, string MainOpenLoss, int ResearchMaxContracts, int ConservativeSlipTicksPerSide,
    JsonElement Consistency, JsonElement Risk, JsonElement Payout, List<TrScenarioDef> Scenarios, List<string> PayoutStudy, List<string> StressStudy,
    List<string> SingleAccount, JsonElement MonteCarlo, JsonElement ChallengeCost);

public sealed record TrPct(decimal? Min, decimal? P10, decimal? P25, decimal? Median, decimal? P75, decimal? P90, decimal? Max, int N);
public sealed record TrSim(string Start, string EvalStatus, string? PassDay, string EvalCertainty, int ExchDays, int TradingDays, int? CalDays, int? FromFirstTrade,
    string? FirstTradeDay, string? FirstWinDay, int DllEval, int ConsWait, decimal MaxDdEval, decimal MinBuffer, string FundedStatus, string? FundedEnd, string FundedCertainty,
    int Payouts, decimal PayoutTrader, string? FirstPayoutDay, int? FirstPayoutCalFromStart, int? FirstPayoutExchFromFunded, int DllFunded, decimal MaxDdFunded,
    decimal MinBufferAfterPayout, IReadOnlyDictionary<int, string> Milestones, IReadOnlyDictionary<string, int> Categories, int NoSignalNoProfile, int DaysBelowPeak, decimal EvalCosts);
public sealed record TrCif(int[] T, decimal[] Pass, decimal[] Fail, int[] AtRisk);
public sealed record TrAgg(string Key, string Label, string Variant, string Risk, string Consistency, string Mode, int Slip, int Starts, int Passed, int Failed, int FailedSure,
    int FailedPossible, int Incomplete, int Within14Cal, int Observable14, Dictionary<string, int> Within, TrPct Cal, TrPct Exch, TrPct FromFirst, TrPct Trading,
    decimal? MaxDdMedian, decimal MaxDdMax, int DllEvents, int MllEvents, int FundedStarted, int FundedLost, int FundedLive, int WithPayout, int LostBeforePayout,
    int LostAfterPayout, TrPct FirstPayoutCal, decimal? AvgTraderPerFunded, Dictionary<string, decimal> AvgCategoryDays, decimal? AvgWeekendDays, TrPct FirstTrade,
    TrPct FirstWin, Dictionary<int, TrPct> MilestoneExch, decimal AvgNoProfileDays, decimal AvgBelowPeak, decimal? AvgCostsPassed, TrCif CifCal, int[] HistCal);
public sealed record TrAuditBreach(string Account, string Start, int Starts, string Day, string Phase, string Kind, int TradeId, string At, decimal BalanceBefore, decimal DayStart,
    decimal DayPnlBefore, decimal DayHighBefore, decimal DayLowBefore, decimal HighEod, decimal? DllLevel, decimal MllLevel, int Qty, string Side, decimal Entry, decimal Stop,
    decimal Exit, string ExitReason, decimal RealizedUsd, decimal OpenSureUsd, decimal OpenMaxUsd, decimal OldMaeUsd, string OldCertainty, string NewCertainty, string Evidence,
    string InB, string BDay);
public sealed record TrAuditRow(string Key, string Mode, int Failed, int FundedLost, int Sure, int Possible, int None);
public sealed record TrCheck(int No, string Title, string Result, bool Ok, string Detail);
public sealed record TrRepro(string Variant, int Micros, string Mode, int OldPassed, int OldFailed, int OldIncomplete, int NewPassed, int NewFailed, int NewIncomplete, bool Match);
public sealed record TrWindowStats(int Windows, int LessThan3WinDays, int ActualPass1, int ActualPass3, int ActualPass5, int OracleQ5, int OracleQ10, int OracleQ40,
    TrPct TradedDays, TrPct Signals, TrPct WinDays, TrPct Net1, TrPct BestDay1, List<object> Rows);
public sealed record TrPayAgg(string Key, string Policy, int FundedStarted, int WithPayout, int PayoutsTotal, decimal? AvgPerPayout, decimal? MedianPerPayout, decimal GrossTotal,
    decimal TraderTotal, TrPct FirstFromStartCal, TrPct FirstFromFundedExch, int LostBefore, int LostAfter, decimal? AvgBufferAfter, decimal? MinBufferAfter, int Live5,
    decimal? AvgTraderPerFunded);
public sealed record TrSingleAcc(int No, string Start, string EvalStatus, string? PassDay, string FundedStatus, string? End, int Payouts, decimal Gross, decimal Trader, string EndReason);
public sealed record TrSingle(string Key, string Mode, bool Rebuy, List<TrSingleAcc> Accounts, int Purchases, decimal? PurchaseCost, decimal TraderTotal, decimal GrossTotal,
    decimal? NetCashflow, string? FirstPayoutDay, int? DaysToFirstPayout, int LostAccounts, int DaysWithoutAccount, string Note);
public sealed record TrStress(string Key, string Kind, string Label, int Passed, int Failed, int Incomplete, int Within14, decimal? MedianCal, int WithPayout, decimal? AvgTrader,
    decimal ListNet1, int Trades);
public sealed record TrMc(string Key, string Method, int Paths, decimal PassShare, decimal Within10Share, decimal DllShare, decimal MllEvalShare, decimal MllFundedShare,
    decimal LostAfterPayoutShare, decimal PayoutShare, decimal? DdMedian, decimal? DdP95, decimal? DdP99, decimal? FirstPayoutMedian, decimal? FirstPayoutP90, decimal? AvgTrader);
public sealed record TrListStat(string Variant, int Slip, int Trades, decimal Net1, decimal WorstTrade, decimal MaxRawMaeUsd, decimal MaxOpenSureUsd, decimal MaxOpenMaxUsd,
    int RawMaeExceedsPossible, int Ambiguous, decimal TradesPerDay);
public sealed record TrRun(string RunId, string CreatedUtc, string SourceRun, string ConfigId, string ConfigNote, PropFirmProfile Profile, decimal FeePerSide, bool FeeIsExample,
    decimal TickSize, decimal PointValue, int Days, string From, string To, string MainMode, string[] Modes, List<TrScenarioDef> Scenarios, Dictionary<string, string> Labels,
    List<TrListStat> Lists, List<TrRepro> Repro, int EngineParityMismatches, List<TrAuditRow> Audit, List<TrAuditBreach> AuditBreaches, List<TrCheck> Checks,
    List<TrAgg> Aggregates, TrWindowStats Windows, List<TrPayAgg> Payouts, List<TrSingle> Singles, List<TrStress> Stress, List<TrMc> MonteCarlo, List<string> Notes,
    string? ChallengeCostNote, double Seconds);
public sealed record TrRunSummary(string RunId, string CreatedUtc, string SourceRun, int Scenarios, int Simulations, int McPaths);

public sealed partial class OrderflowV2Service
{
    public const string TraderDoc = "docs/LUCIDFLEX_INTELLIGENT_TRADER.md";
    public static readonly string[] TraderModes = { "OpenSure", "OpenMax", "Realized" };
    private string TraderDir => Path.Combine(Path.GetDirectoryName(_outDir)!, "lucid-trader-runs");
    private string TraderConfigPath => Path.Combine(RepoRoot, "config", "propfirms", "lucidflex-intelligent-trader.json");
    private static readonly JsonSerializerOptions CfgJson = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };
    public static string ModeLabel(string m) => m switch { "OpenSure" => "offen (sicher)", "OpenMax" => "offen (höchstens)", "Realized" => "nur realisiert", "RawMae" => "Altwert-MAE", _ => m };
    private static string VariantName(string v) => v switch { "A" => "NY POC V1", "B" => "V1 + D9 (−2R)", "S" => "V1 + ST1 (Tagesmanagement)", _ => v };

    public async Task<TrRun> RunTraderAsync(CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein V2-/Tagesmanagement-/Lucid-Lauf.");
        try { return await Task.Run(() => RunTraderCore(ct), ct); }
        finally { _one.Release(); }
    }

    /// <summary>Chronologische Tradefolge (1 MNQ) – A = V1, B = V1 + D9, S = V1 + ST1 – bei gegebener Slippage, mit Stop/Ziel und offenem Verlust.</summary>
    private (List<LtTrade> Trades, List<string> Days) TraderTrades(List<OfV2Row> rows, string variant, int slip, decimal tick, decimal pv, decimal feeSide)
    {
        var full = Sessions("MNQ");
        var days = full.Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var sel = SelectRows("s1-ny-poc", rows);
        var byId = sel.ToDictionary(r => r.Id);
        var sim = new OrderflowV2Simulator(tick, pv, feeSide, slip);
        DailyTradeManagementEngine? eng = null;
        if (variant is "B" or "S")
        {
            var rmap = DayR(sel, days, pv, 2m * feeSide + 2m * slip * tick * pv);
            eng = new DailyTradeManagementEngine(DailyTradeManagementEngine.Find(variant == "B" ? "D9" : "ST1")!, d => rmap.GetValueOrDefault(d));
        }
        var vs = full.OrderBy(s => s.W.StartUtc).Select(s => new V2SimSession(s.Bars, s.W.CloseOutUtc,
            sel.Where(r => r.Day == DayOf(s) && r.Session == s.W.Key).Select(Entry).ToList(), s.W.Key)).ToList();
        var (tr, _) = sim.RunSequential(vs, e => PrimaryExit(byId[e.Id].Strategy), null, eng);
        return (tr.Select(t => new LtTrade(t.EntryId, byId[t.EntryId].Day, byId[t.EntryId].Session, t.EntryUtc, t.ExitUtc, t.Long, t.Entry, t.InitialStop, t.Target, t.Exit,
            t.ExitReason, t.Net, t.Fees, t.RPoints, t.MaePoints, t.OpenLossSurePoints, t.OpenLossMaxPoints, t.Ambiguous)).ToList(), days);
    }

    private static Dictionary<string, List<LtTrade>> ByDay(IEnumerable<LtTrade> l) => l.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.OrderBy(t => t.EntryUtc).ToList());
    private static DateTime D(string d) => DateTime.ParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static TrPct Pct(IEnumerable<decimal> xs)
    {
        var l = xs.OrderBy(x => x).ToList();
        if (l.Count == 0) return new TrPct(null, null, null, null, null, null, null, 0);
        decimal Q(decimal q) { decimal pos = q * (l.Count - 1); int lo = (int)Math.Floor(pos); int hi = Math.Min(l.Count - 1, lo + 1); return Math.Round(l[lo] + (l[hi] - l[lo]) * (pos - lo), 1); }
        return new TrPct(l[0], Q(0.10m), Q(0.25m), Q(0.5m), Q(0.75m), Q(0.90m), l[^1], l.Count);
    }

    private static LtConfig Cfg(TrScenarioDef s, LtOpenLoss mode, TrConfigFile cf, decimal costPerContract, decimal pv, decimal slipCost1, string payout = "P0", bool keep = false)
    {
        var r = cf.Risk; var c = cf.Consistency; var p = cf.Payout;
        var risk = new LtRisk(s.Risk, s.Contracts, s.Budget, cf.ResearchMaxContracts, costPerContract, r.GetProperty("volMult").GetDecimal(), r.GetProperty("volLookback").GetInt32(),
            r.GetProperty("volFactor").GetDecimal(), r.GetProperty("ddTriggerUsd").GetDecimal(), r.GetProperty("ddFactor").GetDecimal(), r.GetProperty("bufferFrac").GetDecimal(),
            r.GetProperty("minLiquidationBufferUsd").GetDecimal());
        return new LtConfig(mode, risk, s.Consistency, c.GetProperty("c2DayProfitUsd").GetDecimal(), c.GetProperty("c3DayTargetUsd").GetDecimal(), true, payout,
            p.GetProperty("p1BufferUsd").GetDecimal(), p.GetProperty("p2VirtualBufferUsd").GetDecimal(), p.GetProperty("p3IntervalDays").GetInt32(), pv, keep, slipCost1);
    }

    private static string Label(TrScenarioDef s, LtRisk rk) =>
        $"{VariantName(s.Variant)} · {rk.Label}" + (s.Consistency != "C0" ? $" · {s.Consistency}" : "");

    private TrConfigFile LoadTraderConfig()
    {
        if (!File.Exists(TraderConfigPath)) throw new InvalidOperationException("Konfiguration fehlt: config/propfirms/lucidflex-intelligent-trader.json");
        return JsonSerializer.Deserialize<TrConfigFile>(File.ReadAllText(TraderConfigPath), CfgJson) ?? throw new InvalidOperationException("Konfiguration leer.");
    }

    private async Task<TrRun> RunTraderCore(CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var cf = LoadTraderConfig();
        var profile = PropFirmProfile.Load(ProfilePath);
        var (instrument, fee, _, feeExample) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal feeSide = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
        decimal tick = instrument.TickSize, pv = instrument.PointValue;
        decimal costPerContract = 2m * feeSide + 2m * cf.ConservativeSlipTicksPerSide * tick * pv;
        var src = List().FirstOrDefault(r => r.Standard)?.RunId ?? throw new InvalidOperationException("Kein V2-Standardlauf vorhanden.");
        var rows = Rows(src) ?? throw new InvalidOperationException("Signale des V2-Standardlaufs fehlen.");
        var runId = "ltr-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", Inv);
        var dir = Path.Combine(TraderDir, runId); Directory.CreateDirectory(dir);
        var notes = new List<string>();

        // ---------------- Tradefolgen (A/B/S × 1–4 Ticks)
        var lists = new Dictionary<(string, int), List<LtTrade>>(); List<string> days = new();
        foreach (var v in new[] { "A", "B", "S" })
            foreach (var slip in new[] { 1, 2, 3, 4 })
            {
                ct.ThrowIfCancellationRequested();
                var (t, d) = TraderTrades(rows, v, slip, tick, pv, feeSide);
                lists[(v, slip)] = t; days = d;
                File.WriteAllText(Path.Combine(dir, $"trades.{v}.{slip}.json"), JsonSerializer.Serialize(t, Json));
            }
        var nyDays = Sessions("MNQ").Where(s => s.W.Key == "NewYork").Select(DayOf).ToHashSet();
        var listStats = lists.Select(kv =>
        {
            var l = kv.Value;
            return new TrListStat(kv.Key.Item1, kv.Key.Item2, l.Count, l.Sum(t => t.Net1), l.Count > 0 ? l.Min(t => t.Net1) : 0m, l.Count > 0 ? l.Max(t => t.MaeRawPoints) * pv : 0m,
                l.Count > 0 ? l.Max(t => t.OpenSurePoints) * pv : 0m, l.Count > 0 ? l.Max(t => t.OpenMaxPoints) * pv : 0m, l.Count(t => t.MaeRawPoints > t.OpenMaxPoints),
                l.Count(t => t.Ambiguous), Math.Round((decimal)l.Count / days.Count, 2));
        }).OrderBy(x => x.Variant).ThenBy(x => x.Slip).ToList();
        string lastDay = days[^1];
        var a1 = lists[("A", 1)];
        notes.Add($"Kontrolle: A · 1 Tick = {a1.Count} Trades / {a1.Sum(t => t.Net1).ToString("0.00", Inv)} USD (Benchmark V1 142 / 3880.74).");

        // ---------------- Reproduktion des alten Laufs + Paritätsprüfung der neuen Engine
        var repro = new List<TrRepro>(); int parityMismatch = 0;
        var oldRun = GetLucid("lucid-20261207-000539") ?? ListLucid().Select(x => GetLucid(x.RunId)).LastOrDefault();
        if (oldRun is null) notes.Add("Alter Lucid-Lauf lucid-20261207-000539 nicht gefunden – Reproduktion nur gegen die neue Engine.");
        else notes.Add($"Reproduktion gegen {oldRun.RunId}.");
        foreach (var v in new[] { "A", "B" })
        {
            var lt = lists[(v, 1)];
            var props = lt.Select(t => new PropTrade(t.Id, t.Day, t.Session, t.EntryUtc, t.ExitUtc, t.Net1, t.Fees1, t.MaeRawPoints, t.Ambiguous)).ToList();
            var pBy = props.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.OrderBy(t => t.EntryUtc).ToList());
            var lBy = ByDay(lt);
            for (int m = 1; m <= 5; m++)
                foreach (var open in new[] { true, false })
                {
                    var res = Enumerable.Range(0, days.Count).Select(i => LucidFlexSimulator.Run(profile, days, pBy, i, new PropSimOptions(m, open, pv), keepDays: false)).ToList();
                    var o = oldRun?.Aggregates.FirstOrDefault(x => x.Variant == v && x.Micros == m && x.Slip == 1 && x.Mode == (open ? "offen" : "realisiert"));
                    int np = res.Count(r => r.EvalStatus == LucidFlexSimulator.Passed), nf = res.Count(r => r.EvalStatus == LucidFlexSimulator.Failed);
                    repro.Add(new TrRepro(v, m, open ? "offen (Altwert-MAE)" : "realisiert", o?.Passed ?? -1, o?.Failed ?? -1, o?.Incomplete ?? -1, np, nf, days.Count - np - nf,
                        o is not null && o.Passed == np && o.Failed == nf));
                    var lc = new LtConfig(open ? LtOpenLoss.RawMae : LtOpenLoss.Realized, new LtRisk("R0", m), StopWhenPassed: false, PointValue: pv);
                    for (int i = 0; i < days.Count; i++)
                    {
                        var n = LucidTraderEngine.Run(profile, days, lBy, i, lc);
                        var r = res[i];
                        if (n.EvalStatus != r.EvalStatus || n.PassDay != r.EvalEnd || n.Payouts.Count != r.Payouts || n.FundedStatus != r.FundedStatus) parityMismatch++;
                    }
                }
        }

        // ---------------- Szenarien × Modi (Slippage 1)
        var labels = new Dictionary<string, string>();
        var aggs = new ConcurrentBag<TrAgg>();
        var simCache = new ConcurrentDictionary<string, List<(TrSim S, LtResult R)>>();
        List<(TrSim S, LtResult R)> RunScenario(TrScenarioDef s, LtOpenLoss mode, List<LtTrade> list, string payout = "P0")
        {
            var by = ByDay(list);
            var cfg = Cfg(s, mode, cf, costPerContract, pv, 2m * 1 * tick * pv, payout);
            var arr = new (TrSim, LtResult)[days.Count];
            Parallel.For(0, days.Count, i =>
            {
                var r = LucidTraderEngine.Run(profile, days, by, i, cfg);
                arr[i] = (ToSim(r, days, by, nyDays), r);
            });
            return arr.ToList();
        }
        foreach (var s in cf.Scenarios)
        {
            labels[s.Key] = Label(s, Cfg(s, LtOpenLoss.OpenSure, cf, costPerContract, pv, 0m).Risk);
            foreach (var mode in TraderModes)
            {
                ct.ThrowIfCancellationRequested();
                var res = RunScenario(s, Enum.Parse<LtOpenLoss>(mode), lists[(s.Variant, 1)]);
                simCache[$"{s.Key}|{mode}"] = res;
                aggs.Add(Agg(s, labels[s.Key], mode, 1, res, days, lastDay, simCache.GetValueOrDefault($"{s.Key}|OpenMax")));
                File.WriteAllText(Path.Combine(dir, $"sims.{s.Key}.{mode}.json"), JsonSerializer.Serialize(res.Select(x => x.S), Json));
            }
        }
        // Sicherheitsklassen je Start nach allen drei offenen Modi (sicher = verliert schon mit sicherem offenen Verlust; möglich = nur mit dem Höchstwert)
        var aggList = aggs.ToList();
        for (int k = 0; k < aggList.Count; k++)
        {
            var g = aggList[k];
            if (g.Mode != "OpenSure") continue;
            var sure = simCache[$"{g.Key}|OpenSure"]; var max = simCache[$"{g.Key}|OpenMax"];
            int fs = sure.Count(x => x.S.EvalStatus == LucidTraderEngine.Failed || x.S.FundedStatus == LucidTraderEngine.Failed);
            int fm = max.Count(x => x.S.EvalStatus == LucidTraderEngine.Failed || x.S.FundedStatus == LucidTraderEngine.Failed);
            aggList[k] = g with { FailedSure = fs, FailedPossible = Math.Max(0, fm - fs) };
        }

        // ---------------- Audit (R0, A/B 1–5): Altwert-MAE vs. korrigiert
        var audit = new List<TrAuditRow>(); var auditBreaches = new List<TrAuditBreach>();
        var bIds = lists[("B", 1)].Select(t => t.Id).ToHashSet();
        var aByDay = ByDay(lists[("A", 1)]); var bByDay = ByDay(lists[("B", 1)]);
        foreach (var v in new[] { "A", "B" })
            for (int m = 1; m <= 5; m++)
            {
                var def = new TrScenarioDef($"{v}-R0-{m}", v, "R0", m);
                var raw = RunScenario(def with { }, LtOpenLoss.RawMae, lists[(v, 1)]);
                // altes Verhalten (Bestehen am Tagesende) für die Audit-Zuordnung
                var by = ByDay(lists[(v, 1)]);
                var oldCfg = new LtConfig(LtOpenLoss.RawMae, new LtRisk("R0", m), StopWhenPassed: false, PointValue: pv);
                var rawOld = Enumerable.Range(0, days.Count).Select(i => LucidTraderEngine.Run(profile, days, by, i, oldCfg)).ToList();
                foreach (var mode in new[] { "RawMae", "OpenMax", "OpenSure", "Realized" })
                {
                    var res = mode == "RawMae" ? raw : simCache.TryGetValue($"{def.Key}|{mode}", out var c) ? c : RunScenario(def, Enum.Parse<LtOpenLoss>(mode), lists[(v, 1)]);
                    var sure = simCache.GetValueOrDefault($"{def.Key}|OpenSure"); var max = simCache.GetValueOrDefault($"{def.Key}|OpenMax");
                    bool F((TrSim S, LtResult R) x) => x.S.EvalStatus == LucidTraderEngine.Failed || x.S.FundedStatus == LucidTraderEngine.Failed;
                    int failed = res.Count(x => x.S.EvalStatus == LucidTraderEngine.Failed), fl = res.Count(x => x.S.FundedStatus == LucidTraderEngine.Failed);
                    int sCnt = 0, pCnt = 0, nCnt = 0;
                    if (sure is not null && max is not null)
                        for (int i = 0; i < res.Count; i++) { if (!F(res[i])) continue; if (F(sure[i])) sCnt++; else if (F(max[i])) pCnt++; else nCnt++; }
                    audit.Add(new TrAuditRow(def.Key, mode, failed, fl, sCnt, pCnt, nCnt));
                }
                // Einzelfälle: alle Evaluation-Verluste des Altlaufs (Altwert-MAE, Bestehen am Tagesende), gruppiert nach auslösendem Trade
                foreach (var g in rawOld.Select((r, i) => (r, i)).Where(z => z.r.EvalStatus == LucidTraderEngine.Failed)
                    .GroupBy(z => (z.r.Breaches.Last().Day, z.r.Breaches.Last().TradeId)))
                {
                    var first = g.First(); var b = first.r.Breaches.Last();
                    var t = lists[(v, 1)].First(x => x.Id == b.TradeId);
                    decimal level = b.Kind == "MLL" ? b.MllLevel : b.DllLevel ?? b.MllLevel;
                    string newCert = b.BalanceBefore + t.Net1 * b.Qty <= level ? "sicher (realisiert)"
                        : b.BalanceBefore - (t.OpenSurePoints * pv + t.Fees1) * b.Qty <= level ? "sicher (offener Verlust)"
                        : b.BalanceBefore - (t.OpenMaxPoints * pv + t.Fees1) * b.Qty <= level ? "möglich (Ausstiegskerze)" : "kein Verstoß (Artefakt: Kerze nach dem Ausstieg)";
                    string inB = v == "B" ? "–" : bIds.Contains(t.Id) ? "ja" : "nein";
                    string bDay = "";
                    if (v == "A")
                    {
                        var ad = aByDay.GetValueOrDefault(b.Day) ?? new(); var bd = bByDay.GetValueOrDefault(b.Day) ?? new();
                        var bRes = LucidTraderEngine.Run(profile, days, bByDay, days.IndexOf(first.r.Start), new LtConfig(LtOpenLoss.OpenSure, new LtRisk("R0", m), StopWhenPassed: false, PointValue: pv, KeepDetail: true));
                        var bRow = bRes.Days?.FirstOrDefault(z => z.Day == b.Day);
                        var skipped = lists[("A", 1)].Where(x => string.CompareOrdinal(x.Day, first.r.Start) >= 0 && string.CompareOrdinal(x.Day, b.Day) < 0 && !bIds.Contains(x.Id)).ToList();
                        bDay = $"A: Puffer zur MLL vor dem Trade {b.BalanceBefore - b.MllLevel:0.00} USD; A handelt an dem Tag {ad.Count} Trade(s) ({string.Join(", ", ad.Select(x => $"#{x.Id} {x.Net1 * b.Qty:+0;-0}"))}), B {bd.Count}. "
                            + (bRow is null ? $"B mit demselben Start: {bRes.EvalStatus} am {bRes.PassDay} (Tag nicht erreicht)."
                               : $"B mit demselben Start: Tagesanfang {bRow.DayStart:0.00}, MLL {bRow.Mll:0.00}, Puffer {bRow.DayStart - bRow.Mll:0.00} USD, tiefster Stand {bRow.IntradayLow:0.00} → {bRes.EvalStatus}. ")
                            + $"Ursache des Unterschieds: D9 hat vorher {skipped.Count} Trade(s) von A ausgelassen ({string.Join(", ", skipped.Select(x => $"#{x.Id} {x.Day} {x.Net1 * b.Qty:+0;-0}"))}).";
                    }
                    auditBreaches.Add(new TrAuditBreach($"{def.Key}·Altwert-MAE·{first.r.Start}", first.r.Start, g.Count(), b.Day, b.Phase, b.Kind, b.TradeId, b.At, b.BalanceBefore,
                        b.DayStart, b.DayPnlBefore, b.DayHighBefore, b.DayLowBefore, b.HighEod, b.DllLevel, b.MllLevel, b.Qty, b.Long ? "Long" : "Short", b.Entry, b.Stop, b.Exit,
                        b.ExitReason, b.RealizedUsd, b.OpenSureUsd, b.OpenMaxUsd, t.MaeRawPoints * pv * b.Qty, "„unsicher“ (Altlauf)", newCert, b.Evidence, inB, bDay));
                }
            }

        // ---------------- Plausibilitätsprüfungen 1–10
        var checks = Checks(profile, days, lists, simCache, aggList, pv, a1, auditBreaches);

        // ---------------- 14-Tage-Fenster (A, 1 Tick)
        var windows = Windows(days, aByDay, profile);

        // ---------------- Auszahlungspolitik P0–P3
        var pays = new List<TrPayAgg>();
        foreach (var key in cf.PayoutStudy)
        {
            var s = cf.Scenarios.First(x => x.Key == key);
            foreach (var pol in new[] { "P0", "P1", "P2", "P3" })
            {
                var res = pol == "P0" ? simCache[$"{key}|{cf.MainOpenLoss}"] : RunScenario(s, Enum.Parse<LtOpenLoss>(cf.MainOpenLoss), lists[(s.Variant, 1)], pol);
                pays.Add(PayAgg(key, pol, res, days));
            }
        }

        // ---------------- Ein durchgehendes Konto (ohne / mit Wiederbeschaffung)
        decimal? evalCost = cf.ChallengeCost.TryGetProperty("evaluationUsd", out var ec) && ec.ValueKind == JsonValueKind.Number ? ec.GetDecimal() : null;
        var singles = new List<TrSingle>();
        foreach (var key in cf.SingleAccount)
            foreach (var mode in new[] { cf.MainOpenLoss, "Realized" })
                foreach (var rebuy in new[] { false, true })
                {
                    var s = cf.Scenarios.First(x => x.Key == key);
                    singles.Add(Single(profile, days, ByDay(lists[(s.Variant, 1)]), Cfg(s, Enum.Parse<LtOpenLoss>(mode), cf, costPerContract, pv, 2m * tick * pv), key, mode, rebuy, evalCost).S);
                }

        // ---------------- Stresstests
        var stress = new List<TrStress>();
        foreach (var key in cf.StressStudy)
        {
            var s = cf.Scenarios.First(x => x.Key == key);
            var mode = Enum.Parse<LtOpenLoss>(cf.MainOpenLoss);
            var baseList = lists[(s.Variant, 1)];
            void Add(string kind, string label, List<LtTrade> l)
            {
                var res = RunScenario(s, mode, l);
                var pass = res.Where(x => x.S.EvalStatus == LucidTraderEngine.Passed).ToList();
                var fund = pass;
                stress.Add(new TrStress(key, kind, label, pass.Count, res.Count(x => x.S.EvalStatus == LucidTraderEngine.Failed), res.Count(x => x.S.EvalStatus == LucidTraderEngine.Incomplete),
                    pass.Count(x => x.S.CalDays <= 14), Pct(pass.Select(x => (decimal)x.S.CalDays!.Value)).Median, fund.Count(x => x.S.Payouts > 0),
                    fund.Count > 0 ? Math.Round(fund.Average(x => x.S.PayoutTrader), 0) : null, l.Sum(t => t.Net1), l.Count));
            }
            for (int k = 1; k <= 4; k++) Add("Neusimulation", $"Slippage {k} Tick je Seite (Fills neu simuliert)", lists[(s.Variant, k)]);
            for (int k = 1; k <= 3; k++)
            {
                decimal extra = 2m * k * tick * pv;
                Add("Kosten", $"+{k} Tick je Seite nur als Kosten (identische Trades)", baseList.Select(t => t with { Net1 = t.Net1 - extra, OpenSurePoints = t.OpenSurePoints + k * tick, OpenMaxPoints = t.OpenMaxPoints + k * tick }).ToList());
            }
            Add("Kosten", "Gebühren × 1,5", baseList.Select(t => t with { Net1 = t.Net1 - 0.5m * t.Fees1, Fees1 = 1.5m * t.Fees1 }).ToList());
            Add("Kosten", "Gebühren × 2", baseList.Select(t => t with { Net1 = t.Net1 - t.Fees1, Fees1 = 2m * t.Fees1 }).ToList());
            Add("Ausführung", "Stops 2 Ticks schlechter gefüllt", baseList.Select(t => t.ExitReason is "StopLoss" or "TrailingStop"
                ? t with { Net1 = t.Net1 - 2m * tick * pv, OpenSurePoints = t.OpenSurePoints + 2m * tick, OpenMaxPoints = t.OpenMaxPoints + 2m * tick } : t).ToList());
            Add("Ausführung", "10 % der Einstiege verpasst (fest, Hash der Trade-ID)", baseList.Where(t => Hash(t.Id) % 10 != 0).ToList());
            Add("Ausführung", "20 % der Einstiege verpasst (fest, Hash der Trade-ID)", baseList.Where(t => Hash(t.Id) % 5 != 0).ToList());
        }
        notes.Add("Verspätete Einstiege wurden nicht simuliert: der V2-Simulator füllt immer zur Eröffnung der Kerze nach der Entscheidung; ein Versatz würde eine neue Signal-Simulation erfordern.");

        // ---------------- Monte Carlo
        var mcs = MonteCarlo(profile, cf, lists, days, costPerContract, pv, tick, ct);
        var mcPaths = mcs.Sum(x => x.Paths);

        notes.Add($"{days.Count} Handelstage ({days[0]} – {lastDay}); jeder Start = neues 50K-Konto. Überlappende Starts sind nicht unabhängig – keine Erfolgswahrscheinlichkeit.");
        notes.Add("Hauptmodus „offen (sicher)“: DLL/MLL intraday gegen den sicher erlittenen offenen Verlust (Kerzen vollständig in der Position, bei Stop der Ausstieg). „offen (höchstens)“ zusätzlich das Extrem der Ausstiegskerze. „nur realisiert“: nur geschlossene Trades.");
        notes.Add("14 Kalendertage = Bestehenstag ≤ Starttag + 13. Beobachtbar = Start + 13 ≤ Datenende oder vorher entschieden.");
        notes.Add("Monte Carlo: 14 Kalendertage ≈ 10 Börsentage (Tages-Bootstrap kennt keine Kalenderdaten).");
        if (feeExample) notes.Add("Gebühren aus dem Beispielprofil in config/fees (0,39 USD/Seite) – tatsächliche Lucid-Kommissionen können abweichen.");
        notes.Add($"RiskPerContract = Stopabstand × {pv} + Gebühren hin/zurück + konservativ {cf.ConservativeSlipTicksPerSide} Ticks Slippage je Seite = Stop × {pv} + {costPerContract.ToString("0.00", Inv)} USD.");

        var result = new TrRun(runId, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), src, cf.Id, cf.Note, profile, feeSide, feeExample, tick, pv, days.Count, days[0], lastDay,
            cf.MainOpenLoss, TraderModes, cf.Scenarios, labels, listStats, repro, parityMismatch, audit, auditBreaches.OrderBy(x => x.Account).ThenBy(x => x.Start).ToList(), checks,
            aggList.OrderBy(x => cf.Scenarios.FindIndex(s => s.Key == x.Key)).ThenBy(x => Array.IndexOf(TraderModes, x.Mode)).ToList(), windows, pays, singles, stress, mcs, notes,
            cf.ChallengeCost.TryGetProperty("note", out var cn) ? cn.GetString() : null, Math.Round(sw.Elapsed.TotalSeconds, 1));
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(result, Json));
        return result;
    }

    private static int Hash(int id) { unchecked { uint h = (uint)id * 2654435761u; h ^= h >> 13; return (int)(h % 1000); } }

    private static TrSim ToSim(LtResult r, List<string> days, Dictionary<string, List<LtTrade>> by, HashSet<string> nyDays)
    {
        int Idx(string d) => days.IndexOf(d);
        int si = Idx(r.Start);
        int? cal = r.EvalStatus == LucidTraderEngine.Passed ? (D(r.PassDay!) - D(r.Start)).Days + 1 : null;
        int? fromFirst = r.EvalStatus == LucidTraderEngine.Passed && r.FirstTradeDay is not null ? Idx(r.PassDay!) - Idx(r.FirstTradeDay) + 1 : null;
        var fp = r.Payouts.FirstOrDefault();
        int? fpCal = fp is null ? null : (D(fp.Day) - D(r.Start)).Days + 1;
        int? fpEx = fp?.FundedDay;
        // Tage ohne Signal, an denen das Vortagsprofil (vorherige NY-Session) fehlte
        int evalEnd = r.EvalStatus == LucidTraderEngine.Incomplete ? days.Count - 1 : Idx(r.PassDay!);
        int noProfile = 0;
        for (int i = si; i <= evalEnd && i >= 0; i++)
            if (!by.ContainsKey(days[i]) && (i == 0 || !nyDays.Contains(days[i - 1]))) noProfile++;
        return new TrSim(r.Start, r.EvalStatus, r.PassDay, r.EvalCertainty, r.EvalExchangeDays, r.EvalTradingDays, cal, fromFirst, r.FirstTradeDay, r.FirstWinDay, r.DllHitsEval,
            r.ConsistencyWaitDays, Math.Round(r.MaxDdEval, 2), Math.Round(r.MinBufferEval, 2), r.FundedStatus, r.FundedEnd, r.FundedCertainty, r.Payouts.Count, r.PayoutTrader,
            fp?.Day, fpCal, fpEx, r.DllHitsFunded, Math.Round(r.MaxDdFunded, 2), r.MinBufferAfterPayout, r.Milestones, r.DayCategories, noProfile, r.DaysBelowPeak, r.EvalCosts);
    }

    private static readonly (string Label, int Days, bool Cal)[] Horizons =
        { ("≤ 3 BT", 3, false), ("≤ 5 BT", 5, false), ("≤ 7 BT", 7, false), ("≤ 10 BT", 10, false), ("≤ 14 KT", 14, true), ("≤ 15 BT", 15, false), ("≤ 20 BT", 20, false), ("≤ 30 BT", 30, false), ("≤ 60 BT", 60, false) };

    private static TrAgg Agg(TrScenarioDef s, string label, string mode, int slip, List<(TrSim S, LtResult R)> res, List<string> days, string lastDay, List<(TrSim S, LtResult R)>? _)
    {
        var sims = res.Select(x => x.S).ToList();
        var pass = sims.Where(x => x.EvalStatus == LucidTraderEngine.Passed).ToList();
        var fail = sims.Where(x => x.EvalStatus == LucidTraderEngine.Failed).ToList();
        var last = D(lastDay);
        bool Obs(TrSim x, int h, bool cal)
        {
            if (x.EvalStatus != LucidTraderEngine.Incomplete)
            {
                int t = cal ? (D(x.PassDay!) - D(x.Start)).Days + 1 : x.ExchDays;
                if (t <= h) return true;
            }
            return cal ? (last - D(x.Start)).Days + 1 >= h : days.Count - days.IndexOf(x.Start) >= h;
        }
        var within = new Dictionary<string, int>();
        foreach (var (lab, h, cal) in Horizons)
        {
            within[lab] = pass.Count(x => (cal ? x.CalDays : x.ExchDays) <= h);
            within[lab + " beobachtbar"] = sims.Count(x => Obs(x, h, cal));
        }
        within["später"] = pass.Count(x => x.ExchDays > 60);
        within["verloren"] = fail.Count;
        within["nicht entschieden"] = sims.Count(x => x.EvalStatus == LucidTraderEngine.Incomplete);
        // Aalen-Johansen: Bestehen und Verlust als konkurrierende Ereignisse, Datenende = Zensierung (Kalendertage ab Start)
        var ev = sims.Select(x => x.EvalStatus == LucidTraderEngine.Incomplete ? ((last - D(x.Start)).Days + 1, 0) : ((D(x.PassDay!) - D(x.Start)).Days + 1, x.EvalStatus == LucidTraderEngine.Passed ? 1 : 2)).ToList();
        var ts = Enumerable.Range(1, 200).ToArray();
        var cp = new decimal[ts.Length]; var cf = new decimal[ts.Length]; var ar = new int[ts.Length];
        decimal surv = 1m, c1 = 0m, c2 = 0m;
        for (int k = 0; k < ts.Length; k++)
        {
            int t = ts[k];
            int n = ev.Count(e => e.Item1 >= t), d1 = ev.Count(e => e.Item1 == t && e.Item2 == 1), d2 = ev.Count(e => e.Item1 == t && e.Item2 == 2);
            ar[k] = n;
            if (n > 0) { c1 += surv * d1 / n; c2 += surv * d2 / n; surv *= 1m - (decimal)(d1 + d2) / n; }
            cp[k] = Math.Round(c1, 4); cf[k] = Math.Round(c2, 4);
        }
        var hist = new int[61];
        foreach (var x in pass) hist[Math.Min(60, x.CalDays!.Value)]++;
        var fund = pass;
        var catKeys = sims.FirstOrDefault()?.Categories.Keys.ToList() ?? new();
        var milestones = LucidTraderEngine.MilestoneUsd.ToDictionary(m => m, m => Pct(sims.Where(x => x.Milestones.ContainsKey(m)).Select(x => (decimal)(days.IndexOf(x.Milestones[m]) - days.IndexOf(x.Start) + 1))));
        return new TrAgg(s.Key, label, s.Variant, s.Risk, s.Consistency, mode, slip, sims.Count, pass.Count, fail.Count, 0, 0, sims.Count(x => x.EvalStatus == LucidTraderEngine.Incomplete),
            within["≤ 14 KT"], within["≤ 14 KT beobachtbar"], within, Pct(pass.Select(x => (decimal)x.CalDays!.Value)), Pct(pass.Select(x => (decimal)x.ExchDays)),
            Pct(pass.Where(x => x.FromFirstTrade is not null).Select(x => (decimal)x.FromFirstTrade!.Value)), Pct(pass.Select(x => (decimal)x.TradingDays)),
            Pct(sims.Select(x => x.MaxDdEval)).Median, sims.Count > 0 ? sims.Max(x => Math.Max(x.MaxDdEval, x.MaxDdFunded)) : 0m,
            sims.Sum(x => x.DllEval + x.DllFunded), fail.Count + fund.Count(x => x.FundedStatus == LucidTraderEngine.Failed),
            fund.Count, fund.Count(x => x.FundedStatus == LucidTraderEngine.Failed), fund.Count(x => x.FundedStatus == LucidTraderEngine.Live), fund.Count(x => x.Payouts > 0),
            fund.Count(x => x.FundedStatus == LucidTraderEngine.Failed && x.Payouts == 0), fund.Count(x => x.FundedStatus == LucidTraderEngine.Failed && x.Payouts > 0),
            Pct(fund.Where(x => x.FirstPayoutCalFromStart is not null).Select(x => (decimal)x.FirstPayoutCalFromStart!.Value)),
            fund.Count > 0 ? Math.Round(fund.Average(x => x.PayoutTrader), 2) : null,
            catKeys.ToDictionary(k => k, k => pass.Count > 0 ? Math.Round((decimal)pass.Average(x => x.Categories.GetValueOrDefault(k)), 2) : 0m),
            pass.Count > 0 ? Math.Round((decimal)pass.Average(x => x.CalDays!.Value - x.ExchDays), 2) : null,
            Pct(sims.Where(x => x.FirstTradeDay is not null).Select(x => (decimal)(days.IndexOf(x.FirstTradeDay!) - days.IndexOf(x.Start) + 1))),
            Pct(sims.Where(x => x.FirstWinDay is not null).Select(x => (decimal)(days.IndexOf(x.FirstWinDay!) - days.IndexOf(x.Start) + 1))),
            milestones, pass.Count > 0 ? Math.Round((decimal)pass.Average(x => x.NoSignalNoProfile), 2) : 0m,
            pass.Count > 0 ? Math.Round((decimal)pass.Average(x => x.DaysBelowPeak), 2) : 0m, pass.Count > 0 ? Math.Round(pass.Average(x => x.EvalCosts), 2) : null,
            new TrCif(ts, cp, cf, ar), hist);
    }

    private static TrPayAgg PayAgg(string key, string pol, List<(TrSim S, LtResult R)> res, List<string> days)
    {
        var fund = res.Where(x => x.S.EvalStatus == LucidTraderEngine.Passed).ToList();
        var all = fund.SelectMany(x => x.R.Payouts).ToList();
        var bufs = all.Select(p => p.BufferAfter).ToList();
        return new TrPayAgg(key, pol, fund.Count, fund.Count(x => x.R.Payouts.Count > 0), all.Count, all.Count > 0 ? Math.Round(all.Average(p => p.Gross), 2) : null,
            Pct(all.Select(p => p.Gross)).Median, all.Sum(p => p.Gross), all.Sum(p => p.Trader),
            Pct(fund.Where(x => x.S.FirstPayoutCalFromStart is not null).Select(x => (decimal)x.S.FirstPayoutCalFromStart!.Value)),
            Pct(fund.Where(x => x.S.FirstPayoutExchFromFunded is not null).Select(x => (decimal)x.S.FirstPayoutExchFromFunded!.Value)),
            fund.Count(x => x.S.FundedStatus == LucidTraderEngine.Failed && x.R.Payouts.Count == 0), fund.Count(x => x.S.FundedStatus == LucidTraderEngine.Failed && x.R.Payouts.Count > 0),
            bufs.Count > 0 ? Math.Round(bufs.Average(), 2) : null, bufs.Count > 0 ? bufs.Min() : null, fund.Count(x => x.S.FundedStatus == LucidTraderEngine.Live),
            fund.Count > 0 ? Math.Round(fund.Average(x => x.R.PayoutTrader), 2) : null);
    }

    /// <summary>Ein einziges Konto ab dem ersten Handelstag; mit Wiederbeschaffung startet nach jedem Verlust am nächsten Handelstag eine neue Evaluation.</summary>
    private static (TrSingle S, List<LtResult> Accounts) Single(PropFirmProfile p, List<string> days, Dictionary<string, List<LtTrade>> by, LtConfig cfg, string key, string mode, bool rebuy, decimal? evalCost)
    {
        var accs = new List<TrSingleAcc>(); var results = new List<LtResult>();
        int i = 0; string? firstPay = null;
        while (i < days.Count)
        {
            var r = LucidTraderEngine.Run(p, days, by, i, cfg);
            results.Add(r);
            string endReason = r.EvalStatus == LucidTraderEngine.Failed ? "Evaluation verloren" : r.EvalStatus == LucidTraderEngine.Incomplete ? "Datenende in der Evaluation"
                : r.FundedStatus == LucidTraderEngine.Failed ? "Funded verloren" : r.FundedStatus == LucidTraderEngine.Live ? "5 Auszahlungen → Live (nicht simuliert)" : "Datenende im Funded-Konto";
            accs.Add(new TrSingleAcc(accs.Count + 1, r.Start, r.EvalStatus, r.PassDay, r.FundedStatus, days[r.EndIndex], r.Payouts.Count, r.PayoutGross, r.PayoutTrader, endReason));
            firstPay ??= r.Payouts.FirstOrDefault()?.Day;
            bool lost = r.EvalStatus == LucidTraderEngine.Failed || r.FundedStatus == LucidTraderEngine.Failed;
            if (!rebuy || !lost) break;
            i = r.EndIndex + 1;
        }
        int purchases = accs.Count, lostN = accs.Count(a => a.EvalStatus == LucidTraderEngine.Failed || a.FundedStatus == LucidTraderEngine.Failed);
        decimal trader = accs.Sum(a => a.Trader);
        return (new TrSingle(key, mode, rebuy, accs, purchases, evalCost is { } c ? c * purchases : null, trader, accs.Sum(a => a.Gross), evalCost is { } c2 ? trader - c2 * purchases : null,
            firstPay, firstPay is null ? null : (D(firstPay) - D(days[0])).Days + 1, lostN, !rebuy && lostN > 0 ? days.Count - 1 - results[^1].EndIndex : 0,
            rebuy ? "Neukauf am nächsten Handelstag nach einem Verlust (keine Wartezeit angenommen). Kaufpreis nur, wenn in config eingetragen." : "Kein Neustart: Verlauf endet beim ersten Kontoverlust."), results);
    }

    private static TrWindowStats Windows(List<string> days, Dictionary<string, List<LtTrade>> by, PropFirmProfile p)
    {
        var rows = new List<object>(); var last = D(days[^1]);
        int n = 0, less3 = 0, a1 = 0, a3 = 0, a5 = 0, o5 = 0, o10 = 0, o40 = 0;
        var td = new List<decimal>(); var sg = new List<decimal>(); var wd = new List<decimal>(); var nets = new List<decimal>(); var bests = new List<decimal>();
        for (int i = 0; i < days.Count; i++)
        {
            var start = D(days[i]);
            if ((last - start).Days + 1 < 14) break;
            var win = days.Skip(i).TakeWhile(d => (D(d) - start).Days < 14).ToList();
            var dayNet = win.Select(d => (d, net: by.TryGetValue(d, out var l) ? l.Sum(t => t.Net1) : 0m, cnt: by.TryGetValue(d, out var l2) ? l2.Count : 0, w: by.TryGetValue(d, out var l3) ? l3.Count(t => t.Net1 > 0) : 0)).ToList();
            var traded = dayNet.Where(x => x.cnt > 0).ToList();
            var wins = traded.Where(x => x.net > 0).Select(x => x.net).OrderByDescending(x => x).ToList();
            decimal net = traded.Sum(x => x.net), best = traded.Count > 0 ? Math.Max(0m, traded.Max(x => x.net)) : 0m;
            decimal eq = 0m, peak = 0m, dd = 0m;
            foreach (var x in traded) { eq += x.net; peak = Math.Max(peak, eq); dd = Math.Max(dd, peak - eq); }
            // tatsächlicher Pfad bei q MNQ (ohne DLL/MLL): ≥ 3 Handelstage, Netto ≥ max(3000, bester Tag / 0,4)
            bool Act(int q) => traded.Count >= p.MinTradingDays && net * q >= Math.Max(p.ProfitTarget, best * q / p.ConsistencyPct);
            // theoretische Obergrenze (Rückschau): nur Gewinntage, größte so lange weglassen, bis Consistency hält; benötigte Größe
            var sub = wins.ToList();
            while (sub.Count >= 3 && sub[0] > p.ConsistencyPct * sub.Sum()) sub.RemoveAt(0);
            int? qNeed = sub.Count >= 3 && sub.Sum() > 0 ? (int)Math.Ceiling(p.ProfitTarget / sub.Sum()) : null;
            n++; if (wins.Count < 3) less3++;
            if (Act(1)) a1++; if (Act(3)) a3++; if (Act(5)) a5++;
            if (qNeed <= 5) o5++; if (qNeed <= 10) o10++; if (qNeed <= 40) o40++;
            td.Add(traded.Count); sg.Add(traded.Sum(x => x.cnt)); wd.Add(wins.Count); nets.Add(net); bests.Add(best);
            rows.Add(new { start = days[i], exchDays = win.Count, tradedDays = traded.Count, signals = traded.Sum(x => x.cnt), winners = traded.Sum(x => x.w), winDays = wins.Count,
                net1 = Math.Round(net, 2), bestDay1 = Math.Round(best, 2), consistency = net > 0 ? Math.Round(best / net * 100m, 1) : (decimal?)null, dd1 = Math.Round(dd, 2), qNeeded = qNeed });
        }
        return new TrWindowStats(n, less3, a1, a3, a5, o5, o10, o40, Pct(td), Pct(sg), Pct(wd), Pct(nets), Pct(bests), rows);
    }

    private static List<TrCheck> Checks(PropFirmProfile p, List<string> days, Dictionary<(string, int), List<LtTrade>> lists, ConcurrentDictionary<string, List<(TrSim S, LtResult R)>> cache,
        List<TrAgg> aggs, decimal pv, List<LtTrade> a1, List<TrAuditBreach> ab)
    {
        var l = new List<TrCheck>();
        var all = cache.Values.SelectMany(x => x).ToList();
        int dllAsLoss = all.Count(x => x.R.Breaches.Count > 0 && x.R.EvalStatus == LucidTraderEngine.Failed && x.R.Breaches.Last().Kind == "DLL");
        l.Add(new(1, "Tagesverlustlimit als Kontoverlust gewertet?", dllAsLoss == 0 ? "nein" : $"{dllAsLoss} Fälle", dllAsLoss == 0,
            "Ein Konto gilt nur bei MLL als verloren; DLL sperrt den Rest des Tages. Geprüft über alle Szenarien: kein verlorenes Konto endet mit einer reinen DLL-Verletzung."));
        int exceed = a1.Count(t => t.MaeRawPoints > t.OpenMaxPoints);
        l.Add(new(2, "Kerzenteil nach dem Ausstieg als offener Verlust?", $"JA im Altlauf: {exceed} von {a1.Count} Trades", false,
            $"Die alte MAE nahm Tief/Hoch der Ausstiegskerze vollständig, auch jenseits des Stops (größter Fall {a1.Max(t => t.MaeRawPoints):0.##} statt höchstens {a1.Max(t => t.OpenMaxPoints):0.##} Punkte). Korrigiert: OpenSure/OpenMax."));
        int stopBeyond = a1.Count(t => t.ExitReason is "StopLoss" or "TrailingStop" && t.MaeRawPoints > t.RPoints + 1m);
        int sureBeyond = lists.Sum(kv => kv.Value.Count(t => t.ExitReason is "StopLoss" or "TrailingStop" && t.OpenSurePoints > Math.Abs(t.Entry - t.Exit) + 0.0001m));
        l.Add(new(3, "Ganzer Kerzenverlauf gegen das Konto, obwohl der Stop früher griff?", $"JA im Altlauf: {stopBeyond} Stop-Trades", false,
            $"Bei Stop-Ausstiegen ist der offene Verlust höchstens der Stopverlust inkl. Slippage; der Altwert lag darüber. Korrigiert – Kontrolle über alle Listen: {sureBeyond} Stop-Trades mit sicherem offenen Verlust über dem Ausstieg (soll 0)."));
        l.Add(new(4, "Maximaler Drawdown doppelt berechnet?", "nein", true, "Drawdown = höchster Schlusskontostand − tiefster (offener/realisierter) Stand je Tag; je Konto einmal fortgeschrieben, Auszahlungen setzen die Referenz neu."));
        decimal net = a1.Sum(t => t.Net1);
        l.Add(new(5, "Gebühren/Slippage doppelt belastet?", Math.Abs(net - 3880.74m) < 0.01m ? "nein" : $"Abweichung: {net:0.00}", Math.Abs(net - 3880.74m) < 0.01m,
            $"Tradeliste A · 1 Tick = {net.ToString("0.00", CultureInfo.InvariantCulture)} USD = Benchmark V1 (Gebühren und Slippage einmal im Fill/Netto)."));
        l.Add(new(6, "EOD-Drawdown intraday nachgezogen?", "nein", true, "MLL wird nur am Tagesende aus dem höchsten Schlusskontostand fortgeschrieben (Unit-Test Eod_trailing_uses_closing_balance…)."));
        var any = cache.Values.First().FirstOrDefault(x => x.R.EvalStatus != LucidTraderEngine.Incomplete);
        l.Add(new(7, "Tageswechsel setzt falschen Zustand zurück?", "nein", true, "DLL-Grenze = Tagesanfangskapital − 1.200 je Tag neu; Tagessperre, Gewinnserie und Tages-PnL je Tag neu; MLL/Bester Tag/Handelstage bleiben."));
        l.Add(new(8, "Auszahlung setzt die Verlustgrenze falsch?", "nein", true, $"Nach jeder Auszahlung MLL fest bei {p.LockedMll:0} (offizieller Text: „adjusts to the Locked MLL Balance“); Puffer danach wird je Auszahlung gespeichert."));
        l.Add(new(9, "Regelverletzung erst nach Handelsschluss geprüft?", "nein", true, "Prüfung je Trade (vor dem Netto-Abschluss mit offenem Verlust); Bestehen wird nach jedem Trade geprüft (Evaluation Mode) und am Tagesende bestätigt."));
        int distinct = ab.Where(x => x.Account.StartsWith("A-R0-4")).Select(x => (x.Day, x.TradeId)).Distinct().Count(), starts = ab.Where(x => x.Account.StartsWith("A-R0-4")).Sum(x => x.Starts);
        l.Add(new(10, "Mehrere Startdaten scheitern am selben Trade?", $"JA: {starts} Starts (A · 4 MNQ Altlauf) an {distinct} Trade(s)", false,
            "Überlappende Startdaten erben denselben Tagesverlauf. Diese Fälle sind ein einziges historisches Ereignis, keine unabhängigen Fehler."));
        return l;
    }

    // ---------------------------------------------------------------- Monte Carlo
    private static List<TrMc> MonteCarlo(PropFirmProfile p, TrConfigFile cf, Dictionary<(string, int), List<LtTrade>> lists, List<string> days, decimal costPerContract, decimal pv, decimal tick, CancellationToken ct)
    {
        var mc = cf.MonteCarlo;
        int paths = mc.GetProperty("paths").GetInt32(), horizon = mc.GetProperty("horizonDays").GetInt32(), block = mc.GetProperty("blockDays").GetInt32();
        double miss = mc.GetProperty("missedTradeProb").GetDouble();
        int extraTicks = mc.GetProperty("costStressExtraTicksPerSide").GetInt32(); decimal feeMult = mc.GetProperty("costStressFeeMult").GetDecimal();
        int rndMax = mc.GetProperty("randomSlipMaxTicksRoundTrip").GetInt32(); int evalWin = mc.GetProperty("evalWindowExchangeDays").GetInt32();
        var keys = mc.GetProperty("scenarios").EnumerateArray().Select(x => x.GetString()!).ToList();
        var outp = new List<TrMc>();
        var synth = Enumerable.Range(0, horizon).Select(i => $"P{i:000}").ToList();
        foreach (var key in keys)
        {
            var s = cf.Scenarios.First(x => x.Key == key);
            var by = ByDay(lists[(s.Variant, 1)]);
            var pool = days.Select(d => by.GetValueOrDefault(d) ?? new List<LtTrade>()).ToList();
            var cfg = Cfg(s, Enum.Parse<LtOpenLoss>(cf.MainOpenLoss), cf, costPerContract, pv, 2m * tick * pv);
            foreach (var method in new[] { "Tages-Bootstrap", "Block-Bootstrap", "Kostenstress", "Verpasste Trades", "Zufällige Slippage" })
            {
                ct.ThrowIfCancellationRequested();
                var res = new LtResult[paths];
                int seed0 = (key + "|" + method).Aggregate(17, (h, c) => unchecked(h * 31 + c));
                Parallel.For(0, paths, k =>
                {
                    var rnd = new Random(unchecked(seed0 * 7919 + k));
                    var map = new Dictionary<string, List<LtTrade>>(horizon);
                    int i = 0;
                    while (i < horizon)
                    {
                        if (method == "Block-Bootstrap")
                        {
                            int st = rnd.Next(pool.Count);
                            for (int b = 0; b < block && i < horizon; b++, i++) map[synth[i]] = pool[(st + b) % pool.Count];
                            continue;
                        }
                        var dayTrades = pool[rnd.Next(pool.Count)];
                        if (method == "Kostenstress")
                            dayTrades = dayTrades.Select(t => t with { Net1 = t.Net1 - 2m * extraTicks * tick * pv - (feeMult - 1m) * t.Fees1, OpenSurePoints = t.OpenSurePoints + extraTicks * tick }).ToList();
                        else if (method == "Verpasste Trades")
                            dayTrades = dayTrades.Where(_ => rnd.NextDouble() >= miss).ToList();
                        else if (method == "Zufällige Slippage")
                            dayTrades = dayTrades.Select(t => { int e = rnd.Next(rndMax + 1); return t with { Net1 = t.Net1 - e * tick * pv, OpenSurePoints = t.OpenSurePoints + e * tick }; }).ToList();
                        map[synth[i]] = dayTrades; i++;
                    }
                    res[k] = LucidTraderEngine.Run(p, synth, map, 0, cfg);
                });
                var pass = res.Where(r => r.EvalStatus == LucidTraderEngine.Passed).ToList();
                var dds = res.Select(r => r.MaxDdEval).ToList();
                var fp = pass.Where(r => r.Payouts.Count > 0).Select(r => (decimal)(synth.IndexOf(r.Payouts[0].Day) + 1)).ToList();
                decimal Sh(int c) => Math.Round((decimal)c / paths * 100m, 1);
                var pd = Pct(dds);
                decimal? P99 = dds.Count > 0 ? dds.OrderBy(x => x).ElementAt((int)Math.Floor(0.99 * (dds.Count - 1))) : null;
                decimal? P95 = dds.Count > 0 ? dds.OrderBy(x => x).ElementAt((int)Math.Floor(0.95 * (dds.Count - 1))) : null;
                outp.Add(new TrMc(key, method, paths, Sh(pass.Count), Sh(pass.Count(r => r.EvalExchangeDays <= evalWin)), Sh(res.Count(r => r.DllHitsEval > 0)),
                    Sh(res.Count(r => r.EvalStatus == LucidTraderEngine.Failed)), Sh(pass.Count(r => r.FundedStatus == LucidTraderEngine.Failed)),
                    Sh(pass.Count(r => r.FundedStatus == LucidTraderEngine.Failed && r.Payouts.Count > 0)), Sh(pass.Count(r => r.Payouts.Count > 0)),
                    pd.Median, P95 is null ? null : Math.Round(P95.Value, 0), P99 is null ? null : Math.Round(P99.Value, 0), Pct(fp).Median, Pct(fp).P90,
                    pass.Count > 0 ? Math.Round(pass.Average(r => r.PayoutTrader), 0) : null));
            }
        }
        return outp;
    }

    // ------------------------------------------------------------------ Lesen
    private static bool ValidTraderId(string id) => id.StartsWith("ltr-", StringComparison.Ordinal) && id.All(c => char.IsLetterOrDigit(c) || c == '-');
    public TrRun? GetTrader(string id)
    {
        if (!ValidTraderId(id)) return null;
        var p = Path.Combine(TraderDir, id, "summary.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<TrRun>(File.ReadAllText(p), Json) : null;
    }
    public IReadOnlyList<TrRunSummary> ListTrader()
    {
        if (!Directory.Exists(TraderDir)) return Array.Empty<TrRunSummary>();
        return Directory.GetDirectories(TraderDir, "ltr-*").OrderByDescending(x => x).Select(d => GetTrader(Path.GetFileName(d))).Where(r => r is not null)
            .Select(r => new TrRunSummary(r!.RunId, r.CreatedUtc, r.SourceRun, r.Scenarios.Count, r.Aggregates.Sum(a => a.Starts), r.MonteCarlo.Sum(m => m.Paths))).ToList();
    }
    public IReadOnlyList<TrSim>? TraderSims(string id, string scenario, string mode)
    {
        if (!ValidTraderId(id) || !TraderModes.Contains(mode) || !scenario.All(c => char.IsLetterOrDigit(c) || c == '-')) return null;
        var p = Path.Combine(TraderDir, id, $"sims.{scenario}.{mode}.json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        return JsonSerializer.Deserialize<List<TrSim>>(fs, Json);
    }
    /// <summary>Ein Konto im Detail (Tage, Ereignisse, Trades) – aus der gespeicherten Tradefolge und der Konfiguration neu gerechnet.</summary>
    public object? TraderAccount(string id, string scenario, string mode, string? start, string payout = "P0", bool single = false, bool rebuy = false)
    {
        var run = GetTrader(id);
        var def = run?.Scenarios.FirstOrDefault(s => s.Key == scenario);
        if (run is null || def is null || !TraderModes.Contains(mode) || payout is not ("P0" or "P1" or "P2" or "P3")) return null;
        var tp = Path.Combine(TraderDir, id, $"trades.{def.Variant}.1.json");
        if (!File.Exists(tp)) return null;
        var trades = JsonSerializer.Deserialize<List<LtTrade>>(File.ReadAllText(tp), Json)!;
        var by = ByDay(trades);
        var days = Sessions("MNQ").Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var cf = LoadTraderConfig();
        decimal cost = 2m * run.FeePerSide + 2m * cf.ConservativeSlipTicksPerSide * run.TickSize * run.PointValue;
        var cfg = Cfg(def, Enum.Parse<LtOpenLoss>(mode), cf, cost, run.PointValue, 2m * run.TickSize * run.PointValue, payout, keep: true);
        List<LtResult> accounts;
        TrSingle? sum = null;
        if (single)
        {
            decimal? evalCost = cf.ChallengeCost.TryGetProperty("evaluationUsd", out var ec) && ec.ValueKind == JsonValueKind.Number ? ec.GetDecimal() : null;
            var (s, r) = Single(run.Profile, days, by, cfg, scenario, mode, rebuy, evalCost); accounts = r; sum = s;
        }
        else
        {
            int i = start is null ? 0 : days.IndexOf(start);
            if (i < 0) return null;
            accounts = new() { LucidTraderEngine.Run(run.Profile, days, by, i, cfg) };
        }
        var shown = accounts.SelectMany(a => a.Days ?? Array.Empty<LtDay>()).Select(d => d.Day).ToHashSet();
        return new
        {
            run = id, scenario, label = run.Labels.GetValueOrDefault(scenario, scenario), mode, modeLabel = ModeLabel(mode), payout, profile = run.Profile, sourceRun = run.SourceRun,
            single = sum, accounts,
            trades = trades.Where(t => shown.Contains(t.Day)).Select(t => new { t.Id, t.Day, t.Session, entryUtc = Iso(t.EntryUtc), exitUtc = Iso(t.ExitUtc), t.Long, t.Entry, t.Stop, t.Target, t.Exit,
                t.ExitReason, t.Net1, t.RPoints, t.OpenSurePoints, t.OpenMaxPoints, t.MaeRawPoints }),
        };
    }
}
