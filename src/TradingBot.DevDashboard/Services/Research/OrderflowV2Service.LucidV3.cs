using System.Collections.Concurrent;
using System.Text.Json;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.DevDashboard.Services.Research;

// LucidFlex Adaptive Trader V3 (docs/LUCID_V3_FREEZE.md): Tagessteuerung D0–D5 (Gewinnstopp statt Pauschallimit) × Kombinationen A/B/C,
// Analyse der entfernten V1-Trades, Gründe je 21-/30-Tage-Fenster, Kontosimulation 3–60 Tage, Monte Carlo (Block-Bootstrap), gepaarte Tests
// mit Holm-Korrektur, nicht überlappende Fenster. Alles vorab festgelegt, nur Simulation – keine Orders, kein Paper-Start.

public sealed record V3Variant(string Key, string Label, int? MaxEntries, decimal? DayLossR, decimal? ProfitStopR, int ProfitStopMinTrades, bool SupplementOnlyBeforeV1);
public sealed record V3Combo(string Key, string Label, string[] Kinds);
public sealed record V3McCfg(int Paths, int BlockDays, int Seed);
public sealed record V3BootCfg(int Resamples, int BlockDays, int Seed, double Alpha);
public sealed record V3RobustCfg(decimal MaxDdFactor);
public sealed record V3ConfigFile(string Id, string Note, decimal FeePerSideUsd, int[] Contracts, int[] SlipTicks, int[] Horizons, int MainHorizon, int MonthHorizon,
    int DayRLookback, int DayRMinSignals, List<V3Variant> Variants, List<V3Combo> Combos, V3McCfg MonteCarlo, V3BootCfg Bootstrap, V3RobustCfg Robust, List<L21Gap> DataGaps);

public sealed record V3Removed(int Id, string Kind, string Day, string Session, string EntryUtc, bool Long, string Code, string Reason, decimal Net, string ExitReason,
    decimal DayNetBefore, int TradesBefore, string Regime, decimal AddDd);
public sealed record V3Effect(string Key, string Label, int Trades, decimal Net, decimal DiffToD0, int Removed, decimal RemovedNet, int Added, decimal AddedNet, decimal MaxDd,
    int GreenDays, int RedDays);
public sealed record V3Phase1(List<V3Removed> Removed, List<V3Removed> Added, List<V3Effect> Effects, decimal Interaction, Dictionary<string, int> Codes, int Winners,
    decimal WinnersNet, int Losers, decimal LosersNet, int VetoesD0, int VetoesAlt, decimal DdD0, decimal DdAlt);
public sealed record V3Cont(string Cfg, int Slip, int Trades, int Supplement, decimal Net, decimal? Pf, decimal WinRate, decimal MaxDd, int LossStreak, int ActiveDays,
    int GreenDays, int RedDays, int NoSignalDays, decimal NetLondon, decimal NetNy, decimal WithoutBest1, decimal WithoutBest5, Dictionary<string, decimal> Months,
    Dictionary<string, int> Blocks, int BlockedWin, int BlockedLoss, decimal BlockedNet);
public sealed record V3Blocked(string Cfg, int Id, string Kind, string Day, string Session, string EntryUtc, string Code, string Reason, decimal Net, decimal DayNetBefore, int TradesBefore);
public sealed record V3Agg(string Cfg, int Qty, int Slip, string Mode, int H, int N, int Passed, int Lost, int Open, int FundedLost, int Payouts, decimal? MedianPassCal,
    decimal? MeanPassCal, decimal? MedianFirstPayCal, decimal TraderMean, decimal MeanNet, decimal MaxDd, decimal MeanMaxDd, int Vetoes, int GapOverruns, int DllHits);
public sealed record V3Trans(string Cfg, int H, int N, int NewlyPassed, int PassMissed, int NewlyLost, int LossPrevented, List<string> NewlyPassedStarts, List<string> PassMissedStarts);
public sealed record V3Window(string Start, string End, int ExchDays, int Signals, int Trades, int Green, int Red, int NoSetup, decimal AvgWin, decimal AvgLoss, decimal BestDay,
    decimal? ConsPct, decimal Net, decimal Required, decimal Distance, decimal RemainingDd, string Status, string Reason, List<string> Flags, decimal Costs, decimal BlockedNet, int Blocked);
public sealed record V3ReasonAgg(string Cfg, int H, int N, Dictionary<string, int> Primary, Dictionary<string, int> Flags, int MissingData, decimal MeanSignals, decimal MeanTrades,
    decimal MeanGreen, decimal MeanRed, decimal MeanNoSetup, decimal MeanNet, decimal MeanDistance, decimal MeanAvgWin, decimal MeanAvgLoss, decimal ExpectancyPerSignal);
public sealed record V3McRow(string Cfg, int H, int Len, int Paths, int Passed, int Lost, int Open, decimal? MedianPassDay);
public sealed record V3Test(string Cfg, decimal MeanDiff, decimal TotalDiff, double P, double PHolm, bool Significant);
public sealed record V3NonOverlap(string Cfg, int H, int N, int Passed, int Lost, List<string> Starts);
public sealed record V3RobustRow(string Cfg, List<L21Criterion> Criteria, bool Robust);
public sealed record V3Freq(string Combo, int Candidates, Dictionary<string, int> PerDay, Dictionary<string, int> PerMonth, Dictionary<string, int> PerKind, Dictionary<string, int> PerSession);
public sealed record V3CfgInfo(string Key, string Combo, string Variant, string Label);
public sealed record V3Run(string RunId, string CreatedUtc, string SourceRun, V3ConfigFile Config, PropFirmProfile Profile, decimal TickSize, decimal PointValue, int Days,
    string FirstDay, string LastDay, List<V3CfgInfo> Cfgs, List<L21Check> Checks, Dictionary<string, int> StartsPerH, Dictionary<string, int> ExcludedPerH, V3Phase1 Phase1,
    List<V3Cont> Continuous, List<L21Added> Added, List<V3Blocked> Blocked, List<V3Agg> Aggregates, List<V3Trans> Transitions, List<V3ReasonAgg> Reasons, List<V3McRow> MonteCarlo,
    List<V3Test> Tests, List<V3NonOverlap> NonOverlap, List<V3RobustRow> Robust, List<V3Freq> Frequency, List<string> Notes, double Seconds);
public sealed record V3RunSummary(string RunId, string CreatedUtc, string SourceRun, int Robust);

public sealed partial class OrderflowV2Service
{
    public const string V3Doc = "docs/LUCID_V3_FREEZE.md";
    private static readonly string[] V3DayRuleCodes = { "MAX_ENTRIES", "D9_STOP", "PROFIT_STOP", "SUPPLEMENT_AFTER_V1" };
    private string V3Dir => Path.Combine(Path.GetDirectoryName(_outDir)!, "lucid-v3-runs");
    private string V3ConfigPath => Path.Combine(RepoRoot, "config", "propfirms", "lucidflex-v3.json");
    private static bool ValidV3Id(string id) => id.StartsWith("lv3-", StringComparison.Ordinal) && id.All(c => char.IsLetterOrDigit(c) || c == '-');

    public async Task<V3Run> RunV3Async(CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein V2-/Lucid-Lauf.");
        try { return await Task.Run(() => RunV3Core(ct), ct); }
        finally { _one.Release(); }
    }

    private V3ConfigFile LoadV3Config()
    {
        if (!File.Exists(V3ConfigPath)) throw new InvalidOperationException("Konfiguration fehlt: config/propfirms/lucidflex-v3.json");
        return JsonSerializer.Deserialize<V3ConfigFile>(File.ReadAllText(V3ConfigPath), CfgJson) ?? throw new InvalidOperationException("Konfiguration leer.");
    }

    /// <summary>Regeln einer Variante: R_Tag immer aus V1-Signalen (für alle Kombinationen gleich).</summary>
    public static LtControlRules V3Rules(V3Variant v, IReadOnlyDictionary<string, decimal?> dayR, bool veto, decimal cost) =>
        new(v.MaxEntries ?? int.MaxValue, v.DayLossR, dayR, veto, cost, v.ProfitStopR, v.ProfitStopMinTrades, v.SupplementOnlyBeforeV1);

    private static (Dictionary<string, decimal> DayNet, List<(LtTrade T, string Code, string Reason, decimal Before, int N)>) WithDayState(List<LtTrade> taken,
        List<(LtTrade T, string Code, string Reason)> skips)
    {
        var byDay = taken.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.ToList());
        var res = skips.Select(s =>
        {
            var prior = byDay.GetValueOrDefault(s.T.Day)?.Where(x => x.ExitUtc <= s.T.EntryUtc).ToList() ?? new();
            return (s.T, s.Code, s.Reason, prior.Sum(x => x.Net1), prior.Count);
        }).ToList();
        return (byDay.ToDictionary(kv => kv.Key, kv => kv.Value.Sum(t => t.Net1)), res);
    }

    private async Task<V3Run> RunV3Core(CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var cf = LoadV3Config();
        var profile = PropFirmProfile.Load(ProfilePath);
        var (instrument, _, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal tick = instrument.TickSize, pv = instrument.PointValue, fee = cf.FeePerSideUsd;
        var src = List().FirstOrDefault(r => r.Standard)?.RunId ?? throw new InvalidOperationException("Kein V2-Standardlauf vorhanden.");
        var rows = Rows(src) ?? throw new InvalidOperationException("Signale des V2-Standardlaufs fehlen.");
        var sel = SelectRows("s1-ny-poc", rows);
        var rowById = sel.ToDictionary(r => r.Id);
        var all = Sessions("MNQ");
        var days = all.Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var runId = "lv3-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", Inv);
        var dir = Path.Combine(V3Dir, runId); Directory.CreateDirectory(dir);
        var checks = new List<L21Check>(); var notes = new List<string>();
        var po = new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) };
        int mainQ = cf.Contracts[0];
        const string Sure = "OpenSure";

        // ---------------- Kandidaten (je einzeln simuliert) und R_Tag aus V1-Signalen
        var oip = new List<(OipResult R, Sess S)>();
        foreach (var s in all) { ct.ThrowIfCancellationRequested(); oip.Add(DetectOip(s, tick)); }
        var inputs = new Dictionary<(string Combo, int Slip), (Dictionary<string, List<LtTrade>> By, Dictionary<string, decimal?> R)>();
        var candById = new Dictionary<int, LtTrade>();
        foreach (var slip in cf.SlipTicks)
        {
            var (cands, sigs, _) = L21Candidates(sel, all, oip, tick, pv, fee, slip);
            if (slip == 1) foreach (var t in cands.Values.SelectMany(x => x)) candById[t.Id] = t;
            decimal buffer = 2m * fee + 2m * slip * tick * pv;
            var dayR = DayRFor(sigs["V1"], days, pv, buffer, cf.DayRLookback, cf.DayRMinSignals);
            foreach (var c in cf.Combos)
            {
                var by = c.Kinds.SelectMany(k => cands[k]).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
                inputs[(c.Key, slip)] = (by, dayR);
                File.WriteAllText(Path.Combine(dir, $"input.{c.Key}.{slip}.json"), JsonSerializer.Serialize(new { By = by, R = dayR }, Json));
            }
        }
        var cfgs = cf.Combos.SelectMany(c => cf.Variants.Select(v => (C: c, V: v, Key: $"{c.Key}-{v.Key}"))).ToList();
        var cfgInfo = cfgs.Select(x => new V3CfgInfo(x.Key, x.C.Key, x.V.Key, $"{x.C.Label} · {x.V.Label}")).ToList();
        var dCfgs = cfgs.Where(x => x.V.Key != "ALT").Select(x => x.Key).ToList();

        // ---------------- Fortlaufend (1 MNQ, ohne Kontoregeln)
        var contTaken = new Dictionary<(string, int), List<LtTrade>>();
        var contSkips = new Dictionary<(string, int), List<(LtTrade T, string Code, string Reason)>>();
        var cont = new List<V3Cont>(); var blocked = new List<V3Blocked>();
        foreach (var x in cfgs)
            foreach (var slip in cf.SlipTicks)
            {
                var (by, dayR) = inputs[(x.C.Key, slip)];
                var (tk, sk) = LtDayControl.Continuous(days, by, V3Rules(x.V, dayR, false, 0m));
                contTaken[(x.Key, slip)] = tk; contSkips[(x.Key, slip)] = sk;
                var b = ContStats(x.Key, slip, tk, sk, by, days);
                var dayNet = tk.GroupBy(t => t.Day).Select(g => g.Sum(t => t.Net1)).OrderByDescending(v => v).ToList();
                var ruleSk = sk.Where(s => V3DayRuleCodes.Contains(s.Code)).ToList();
                cont.Add(new V3Cont(x.Key, slip, b.Trades, b.Supplement, b.Net, b.Pf, b.WinRate, b.MaxDd, b.LossStreak, b.ActiveDays, b.GreenDays, b.RedDays, b.NoSignalDays,
                    b.NetLondon, b.NetNy, Math.Round(b.Net - dayNet.Take(1).Where(v => v > 0).Sum(), 2), b.NetWithoutBest5, b.Months, b.Blocks,
                    ruleSk.Count(s => s.T.Net1 > 0), ruleSk.Count(s => s.T.Net1 <= 0), Math.Round(ruleSk.Sum(s => s.T.Net1), 2)));
                if (slip == 1)
                    foreach (var s in WithDayState(tk, sk).Item2)
                        blocked.Add(new V3Blocked(x.Key, s.T.Id, s.T.Kind, s.T.Day, s.T.Session, Iso(s.T.EntryUtc), s.Code, s.Reason, s.T.Net1, Math.Round(s.Before, 2), s.N));
            }
        V3Cont Ct(string k, int slip = 1) => cont.First(c => c.Cfg == k && c.Slip == slip);
        checks.Add(new("V1 original A-D0 (1 MNQ, 0,50 USD/Seite, 1 Tick)", "142 / 3.849,50", $"{Ct("A-D0").Trades} / {Ct("A-D0").Net:N2}",
            Ct("A-D0").Trades == 142 && Ct("A-D0").Net == 3849.50m));
        checks.Add(new("Bisherige Steuerung A-ALT = 21-Tage-Studie M1", "111 / 3.340,50", $"{Ct("A-ALT").Trades} / {Ct("A-ALT").Net:N2}",
            Ct("A-ALT").Trades == 111 && Ct("A-ALT").Net == 3340.50m));
        int rUnknown = inputs[("A", 1)].R.Count(kv => kv.Value is null);
        notes.Add($"R_Tag unbekannt (weniger als {cf.DayRMinSignals} V1-Signale vorher) an {rUnknown} von {days.Count} Börsentagen – dort sind D9 und Gewinnstopp inaktiv.");

        // ---------------- Mehrwert der Ergänzung je Variante (B/C gegen A, 1 Tick)
        var added = new List<L21Added>();
        foreach (var v in cf.Variants)
            foreach (var c in new[] { "B", "C" })
                added.Add(AddedValue($"{c}-{v.Key}", $"A-{v.Key}", 1, contTaken[($"{c}-{v.Key}", 1)], contTaken[($"A-{v.Key}", 1)], inputs[("A", 1)].By, days));

        // ---------------- Startlisten (vor der Simulation, ergebnisunabhängig)
        var gapDays = cf.DataGaps.Select(g => g.Day).Distinct().ToList();
        var starts = cf.Horizons.ToDictionary(h => h, h => L21Starts(days, h, gapDays));
        var startsPerH = starts.ToDictionary(kv => kv.Key.ToString(Inv), kv => kv.Value.Count);
        var excludedPerH = cf.Horizons.ToDictionary(h => h.ToString(Inv), h => Enumerable.Range(0, days.Count)
            .Count(i => D(days[i]).AddDays(h - 1) <= D(days[^1]) && !starts[h].Contains(i)));

        // ---------------- Konten (alle Varianten, dieselben Starts)
        var jobs = new List<(string Key, V3Combo C, V3Variant V, int Qty, int Slip, string Mode)>();
        foreach (var x in cfgs)
            foreach (var qty in cf.Contracts)
                foreach (var slip in cf.SlipTicks)
                    foreach (var mode in L21Modes)
                        if (mode == Sure || (slip == 1 && qty == mainQ)) jobs.Add((x.Key, x.C, x.V, qty, slip, mode));
        var aggBag = new ConcurrentBag<V3Agg>();
        var keep = new ConcurrentDictionary<(string Cfg, int H), List<LtResult>>();
        Parallel.ForEach(jobs, po, j =>
        {
            var (by, dayR) = inputs[(j.C.Key, j.Slip)];
            decimal cost = 2m * fee + 2m * j.Slip * tick * pv;
            var cfgL = L21Cfg(Enum.Parse<LtOpenLoss>(j.Mode), j.Qty, cost, pv, j.Slip, tick, V3Rules(j.V, dayR, true, cost));
            foreach (var h in cf.Horizons)
            {
                var list = starts[h].Select(i => LucidTraderEngine.Run(profile, days, by, i, cfgL, L21End(days, i, h))).ToList();
                aggBag.Add(V3AggOf(j.Key, j.Qty, j.Slip, j.Mode, h, list));
                if (j.Qty == mainQ && j.Slip == 1 && j.Mode == Sure) keep[(j.Key, h)] = list;
            }
        });
        var aggs = aggBag.OrderBy(a => cfgs.FindIndex(x => x.Key == a.Cfg)).ThenBy(a => a.Qty).ThenBy(a => a.Slip).ThenBy(a => a.Mode).ThenBy(a => a.H).ToList();
        foreach (var x in cfgs)
            foreach (var h in cf.Horizons)
                File.WriteAllText(Path.Combine(dir, $"outcomes.{x.Key}.{h}.json"), JsonSerializer.Serialize(keep[(x.Key, h)].Select(r => Outcome(r, r.Start)), Json));
        var trans = new List<V3Trans>();
        foreach (var x in cfgs)
            foreach (var h in cf.Horizons)
            {
                var A = keep[("A-D0", h)]; var B = keep[(x.Key, h)];
                var np = new List<string>(); var pm = new List<string>(); int nl = 0, lp = 0;
                for (int k = 0; k < A.Count; k++)
                {
                    bool ap = A[k].EvalStatus == LucidTraderEngine.Passed, bp = B[k].EvalStatus == LucidTraderEngine.Passed;
                    bool al = A[k].EvalStatus == LucidTraderEngine.Failed, bl = B[k].EvalStatus == LucidTraderEngine.Failed;
                    if (bp && !ap) np.Add(A[k].Start); if (ap && !bp) pm.Add(A[k].Start); if (bl && !al) nl++; if (al && !bl) lp++;
                }
                trans.Add(new V3Trans(x.Key, h, A.Count, np.Count, pm.Count, nl, lp, np, pm));
            }

        // ---------------- Phase 1: entfernte V1-Trades (A-D0 gegen A-ALT, fortlaufend, 1 MNQ, 1 Tick)
        V3Phase1 phase1;
        {
            var d0 = contTaken[("A-D0", 1)]; var alt = contTaken[("A-ALT", 1)];
            var altState = WithDayState(alt, contSkips[("A-ALT", 1)]).Item2.ToDictionary(s => s.T.Id);
            var d0Ids = d0.Select(t => t.Id).ToHashSet(); var altIds = alt.Select(t => t.Id).ToHashSet();
            decimal ddAlt = LucidV3Analytics.MaxDd(alt.OrderBy(t => t.ExitUtc).Select(t => t.Net1));
            decimal ddD0 = LucidV3Analytics.MaxDd(d0.OrderBy(t => t.ExitUtc).Select(t => t.Net1));
            V3Removed Rm(LtTrade t, string code, string reason, decimal before, int n, decimal addDd) =>
                new(t.Id, t.Kind, t.Day, t.Session, Iso(t.EntryUtc), t.Long, code, reason, t.Net1, t.ExitReason, Math.Round(before, 2), n,
                    rowById.TryGetValue(t.Id, out var r) ? r.Regime : "–", Math.Round(addDd, 2));
            var removed = d0.Where(t => !altIds.Contains(t.Id)).Select(t =>
            {
                var s = altState[t.Id];
                decimal dd = LucidV3Analytics.MaxDd(alt.Append(t).OrderBy(q => q.ExitUtc).Select(q => q.Net1)) - ddAlt;
                return Rm(t, s.Code, s.Reason, s.Before, s.N, dd);
            }).ToList();
            var addedT = alt.Where(t => !d0Ids.Contains(t.Id)).Select(t =>
            {
                var prior = alt.Where(q => q.Day == t.Day && q.ExitUtc <= t.EntryUtc).ToList();
                return Rm(t, "FREED", "nur mit Steuerung möglich (vorheriger Trade gesperrt, Position frei)", prior.Sum(q => q.Net1), prior.Count, 0m);
            }).ToList();
            V3Effect Eff(string k, string label)
            {
                var tk = contTaken[($"A-{k}", 1)]; var ids = tk.Select(t => t.Id).ToHashSet();
                var rm = d0.Where(t => !ids.Contains(t.Id)).ToList(); var ad = tk.Where(t => !d0Ids.Contains(t.Id)).ToList();
                var c = Ct($"A-{k}");
                return new V3Effect(k, label, tk.Count, c.Net, Math.Round(c.Net - Ct("A-D0").Net, 2), rm.Count, Math.Round(rm.Sum(t => t.Net1), 2), ad.Count,
                    Math.Round(ad.Sum(t => t.Net1), 2), c.MaxDd, c.GreenDays, c.RedDays);
            }
            var effects = cf.Variants.Select(v => Eff(v.Key, v.Label)).ToList();
            decimal inter = Ct("A-ALT").Net - Ct("A-D1").Net - Ct("A-D2").Net + Ct("A-D0").Net;
            int Vet(string k) => keep[(k, cf.MainHorizon)].Sum(r => r.Vetoes);
            phase1 = new V3Phase1(removed, addedT, effects, Math.Round(inter, 2), removed.GroupBy(r => r.Code).ToDictionary(g => g.Key, g => g.Count()),
                removed.Count(r => r.Net > 0), removed.Where(r => r.Net > 0).Sum(r => r.Net), removed.Count(r => r.Net <= 0), removed.Where(r => r.Net <= 0).Sum(r => r.Net),
                Vet("A-D0"), Vet("A-ALT"), ddD0, ddAlt);
            notes.Add($"Konto-Vetos über alle Konfigurationen, Horizonte und Größen: {aggs.Sum(a => a.Vetoes)}; Gap-Überschreitungen: {aggs.Sum(a => a.GapOverruns)}.");
        }

        // ---------------- Phase 4: Gründe je 21-/30-Tage-Fenster (3 MNQ, 1 Tick, offen sicher)
        var reasonBag = new ConcurrentBag<V3ReasonAgg>();
        var phase4H = new[] { cf.MainHorizon, cf.MonthHorizon };
        Parallel.ForEach(cfgs, po, x =>
        {
            var (by, dayR) = inputs[(x.C.Key, 1)];
            decimal cost = 2m * fee + 2m * tick * pv;
            var cfgL = L21Cfg(LtOpenLoss.OpenSure, mainQ, cost, pv, 1, tick, V3Rules(x.V, dayR, true, cost), keep: true);
            var d0 = Ct($"{x.C.Key}-D0");
            decimal eSig = d0.Trades > 0 ? d0.Net / d0.Trades * mainQ : 0m;
            foreach (var h in phase4H)
            {
                var wins = new List<V3Window>();
                foreach (var i in starts[h])
                {
                    int end = L21End(days, i, h);
                    var r = LucidTraderEngine.Run(profile, days, by, i, cfgL, end);
                    var ev = r.Days!.Where(d => d.Phase == "Evaluation").ToList();
                    if (ev.Count == 0) continue;
                    var last = ev[^1];
                    var wd = Enumerable.Range(i, end - i).Select(k => days[k]).ToList();
                    int signals = wd.Sum(d => by.TryGetValue(d, out var l) ? l.Count : 0);
                    var tk = r.Taken.Where(t => t.Phase == "Evaluation").ToList();
                    var bl = r.Skips.Where(s => s.Phase == "Evaluation" && V3DayRuleCodes.Contains(s.Code)).ToList();
                    decimal blNet = bl.Sum(s => candById.TryGetValue(s.Id, out var c) ? c.Net1 * mainQ : 0m);
                    int green = ev.Count(d => d.Trades > 0 && d.DayPnl > 0), red = ev.Count(d => d.Trades > 0 && d.DayPnl < 0);
                    var facts = new V3WindowFacts(r.EvalStatus, last.Profit, last.Required, last.TradingDays, profile.MinTradingDays, profile.ProfitTarget, r.EvalCosts, blNet,
                        signals, eSig, green);
                    var rs = LucidV3Analytics.Reasons(facts);
                    var winsT = tk.Where(t => t.Net > 0).ToList(); var loss = tk.Where(t => t.Net < 0).ToList();
                    wins.Add(new V3Window(days[i], D(days[i]).AddDays(h - 1).ToString("yyyy-MM-dd", Inv), end - i, signals, tk.Count, green, red,
                        wd.Count(d => !by.ContainsKey(d)), winsT.Count > 0 ? Math.Round(winsT.Average(t => t.Net), 2) : 0m, loss.Count > 0 ? Math.Round(loss.Average(t => t.Net), 2) : 0m,
                        last.BestDay, last.ConsistencyPct, last.Profit, last.Required, Math.Max(0m, last.Required - last.Profit), Math.Round(last.Balance - last.Mll, 2), r.EvalStatus,
                        rs[0], rs, Math.Round(r.EvalCosts, 2), Math.Round(blNet, 2), bl.Count));
                }
                File.WriteAllText(Path.Combine(dir, $"windows.{x.Key}.{h}.json"), JsonSerializer.Serialize(wins, Json));
                decimal Avg(Func<V3Window, decimal> f) => wins.Count > 0 ? Math.Round(wins.Average(f), 2) : 0m;
                reasonBag.Add(new V3ReasonAgg(x.Key, h, wins.Count, LucidV3Analytics.ReasonOrder.ToDictionary(k => k, k => wins.Count(w => w.Reason == k)),
                    LucidV3Analytics.ReasonOrder.ToDictionary(k => k, k => wins.Count(w => w.Flags.Contains(k))), excludedPerH[h.ToString(Inv)], Avg(w => w.Signals),
                    Avg(w => w.Trades), Avg(w => w.Green), Avg(w => w.Red), Avg(w => w.NoSetup), Avg(w => w.Net), Avg(w => w.Distance), Avg(w => w.AvgWin), Avg(w => w.AvgLoss),
                    Math.Round(eSig, 2)));
            }
        });
        var reasons = reasonBag.OrderBy(r => cfgs.FindIndex(x => x.Key == r.Cfg)).ThenBy(r => r.H).ToList();

        // ---------------- Phase 6: Monte Carlo (Block-Bootstrap zusammenhängender Börsentage, gleiche Pfade für alle Konfigurationen)
        var mcBag = new ConcurrentBag<V3McRow>();
        var mcLen = phase4H.ToDictionary(h => h, h => (int)Median(starts[h].Select(i => (decimal)(L21End(days, i, h) - i)).ToList())!.Value);
        var paths = phase4H.ToDictionary(h => h, h =>
        {
            var rng = new Random(cf.MonteCarlo.Seed + h);
            return Enumerable.Range(0, cf.MonteCarlo.Paths).Select(_ => LucidV3Analytics.BlockPath(rng, days.Count, mcLen[h], cf.MonteCarlo.BlockDays)).ToList();
        });
        var synth = Enumerable.Range(0, mcLen.Values.Max()).Select(k => "x" + k.ToString("000", Inv)).ToList();
        Parallel.ForEach(cfgs, po, x =>
        {
            var (by, dayR) = inputs[(x.C.Key, 1)];
            decimal cost = 2m * fee + 2m * tick * pv;
            foreach (var h in phase4H)
            {
                int len = mcLen[h], pass = 0, lost = 0, open = 0; var pd = new List<decimal>();
                foreach (var path in paths[h])
                {
                    var map = new Dictionary<string, List<LtTrade>>(); var rr = new Dictionary<string, decimal?>();
                    for (int k = 0; k < len; k++) { var d = days[path[k]]; if (by.TryGetValue(d, out var l)) map[synth[k]] = l; rr[synth[k]] = dayR.GetValueOrDefault(d); }
                    var cfgL = L21Cfg(LtOpenLoss.OpenSure, mainQ, cost, pv, 1, tick, V3Rules(x.V, rr, true, cost));
                    var r = LucidTraderEngine.Run(profile, synth, map, 0, cfgL, len);
                    if (r.EvalStatus == LucidTraderEngine.Passed) { pass++; pd.Add(synth.IndexOf(r.PassDay!) + 1); }
                    else if (r.EvalStatus == LucidTraderEngine.Failed) lost++; else open++;
                }
                mcBag.Add(new V3McRow(x.Key, h, len, paths[h].Count, pass, lost, open, Median(pd)));
            }
        });
        var mc = mcBag.OrderBy(r => cfgs.FindIndex(x => x.Key == r.Cfg)).ThenBy(r => r.H).ToList();

        // ---------------- Phase 6: gepaarte Block-Bootstrap-Tests gegen A-D0, Holm über die 17 D-Vergleiche
        Dictionary<string, decimal> DayNet(string k) => contTaken[(k, 1)].GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.Sum(t => t.Net1));
        var baseNet = DayNet("A-D0");
        var testKeys = dCfgs.Where(k => k != "A-D0").ToList();
        var raw = testKeys.Select(k =>
        {
            var dn = DayNet(k);
            var diff = days.Select(d => dn.GetValueOrDefault(d) - baseNet.GetValueOrDefault(d)).ToList();
            return (K: k, Mean: diff.Average(), Total: diff.Sum(), P: LucidV3Analytics.BootstrapP(diff, cf.Bootstrap.Resamples, cf.Bootstrap.BlockDays, cf.Bootstrap.Seed));
        }).ToList();
        var holm = LucidV3Analytics.Holm(raw.Select(x => x.P).ToList());
        var tests = raw.Select((x, k) => new V3Test(x.K, Math.Round(x.Mean, 2), Math.Round(x.Total, 2), Math.Round(x.P, 4), Math.Round(holm[k], 4), holm[k] < cf.Bootstrap.Alpha)).ToList();

        // ---------------- Nicht überlappende Fenster
        var non = new List<V3NonOverlap>();
        foreach (var h in phase4H)
        {
            var pick = new List<int>(); DateTime next = DateTime.MinValue;
            foreach (var i in starts[h]) { if (D(days[i]) < next) continue; pick.Add(starts[h].IndexOf(i)); next = D(days[i]).AddDays(h); }
            foreach (var x in cfgs)
            {
                var l = keep[(x.Key, h)];
                non.Add(new V3NonOverlap(x.Key, h, pick.Count, pick.Count(k => l[k].EvalStatus == LucidTraderEngine.Passed), pick.Count(k => l[k].EvalStatus == LucidTraderEngine.Failed),
                    pick.Select(k => l[k].Start).ToList()));
            }
        }

        // ---------------- Robuste Verbesserung (vorab festgelegt)
        V3Agg Ag(string k, int h) => aggs.First(a => a.Cfg == k && a.H == h && a.Qty == mainQ && a.Slip == 1 && a.Mode == Sure);
        var robust = testKeys.Select(k =>
        {
            var t = tests.First(q => q.Cfg == k); var a = Ag(k, cf.MainHorizon); var a0 = Ag("A-D0", cf.MainHorizon);
            var crit = new List<L21Criterion>
            {
                new("Netto höher bei 1/2/3 Ticks", string.Join(" / ", cf.SlipTicks.Select(s => $"{Ct(k, s).Net - Ct("A-D0", s).Net:+0.00;-0.00}")),
                    cf.SlipTicks.All(s => Ct(k, s).Net > Ct("A-D0", s).Net)),
                new("Holm-korrigiert signifikant", $"p = {t.P:0.0000}, Holm {t.PHolm:0.0000}", t.Significant),
                new("Ohne 5 beste Tage höher", $"{Ct(k).WithoutBest5:N2} vs {Ct("A-D0").WithoutBest5:N2}", Ct(k).WithoutBest5 > Ct("A-D0").WithoutBest5),
                new($"Bestanden Tag {cf.MainHorizon} ≥ und verloren ≤ A-D0", $"{a.Passed}/{a.Lost} vs {a0.Passed}/{a0.Lost}", a.Passed >= a0.Passed && a.Lost <= a0.Lost),
                new($"Max. DD ≤ {cf.Robust.MaxDdFactor:0.##} × A-D0", $"{Ct(k).MaxDd:N2} vs {Ct("A-D0").MaxDd:N2}", Ct(k).MaxDd <= cf.Robust.MaxDdFactor * Ct("A-D0").MaxDd),
            };
            return new V3RobustRow(k, crit, crit.All(c => c.Ok));
        }).ToList();

        // ---------------- Signalhäufigkeit
        var freq = cf.Combos.Select(c =>
        {
            var by = inputs[(c.Key, 1)].By; var l = by.Values.SelectMany(x => x).ToList();
            return new V3Freq(c.Key, l.Count,
                new[] { "0", "1", "2", "3+" }.ToDictionary(k => k, k => days.Count(d => (by.TryGetValue(d, out var q) ? q.Count : 0) switch { 0 => k == "0", 1 => k == "1", 2 => k == "2", _ => k == "3+" })),
                l.GroupBy(t => t.Day[..7]).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Count()), l.GroupBy(t => t.Kind).ToDictionary(g => g.Key, g => g.Count()),
                l.GroupBy(t => t.Session).ToDictionary(g => g.Key, g => g.Count()));
        }).ToList();

        notes.Add($"{days.Count} Börsentage ({days[0]} – {days[^1]}), {all.Count} Sessions; mehrfach untersuchte Forschungsdaten, kein Holdout. Überlappende Fenster sind nicht unabhängig.");
        notes.Add($"Monte Carlo: {cf.MonteCarlo.Paths} Pfade, Blöcke zu {cf.MonteCarlo.BlockDays} Börsentagen, Pfadlänge {string.Join(" / ", mcLen.Select(kv => $"{kv.Key} Kalendertage ≙ {kv.Value} Börsentage"))}. Anteil der Pfade, keine Zukunftswahrscheinlichkeit.");
        notes.Add("Fortlaufend: 1 MNQ ohne Kontoregeln; Konten: Konto-Veto an, Modus „offen (sicher)“ als Hauptwert.");

        var run = new V3Run(runId, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), src, cf, profile, tick, pv, days.Count, days[0], days[^1], cfgInfo, checks, startsPerH,
            excludedPerH, phase1, cont, added, blocked, aggs, trans, reasons, mc, tests, non, robust, freq, notes, Math.Round(sw.Elapsed.TotalSeconds, 1));
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(run, Json));
        return run;
    }

    private static V3Agg V3AggOf(string cfg, int qty, int slip, string mode, int h, List<LtResult> list)
    {
        var pass = list.Where(r => r.EvalStatus == LucidTraderEngine.Passed).ToList();
        var cals = pass.Select(r => (decimal)((D(r.PassDay!) - D(r.Start)).Days + 1)).ToList();
        var pays = list.Where(r => r.Payouts.Count > 0).Select(r => (decimal)((D(r.Payouts[0].Day) - D(r.Start)).Days + 1)).ToList();
        decimal Mean(IEnumerable<decimal> xs) { var l = xs.ToList(); return l.Count > 0 ? Math.Round(l.Average(), 2) : 0m; }
        return new V3Agg(cfg, qty, slip, mode, h, list.Count, pass.Count, list.Count(r => r.EvalStatus == LucidTraderEngine.Failed),
            list.Count(r => r.EvalStatus == LucidTraderEngine.Incomplete), list.Count(r => r.FundedStatus == LucidTraderEngine.Failed), pays.Count, Median(cals),
            cals.Count > 0 ? Math.Round(cals.Average(), 1) : null, Median(pays), Mean(list.Select(r => r.PayoutTrader)),
            Mean(list.Select(r => r.Taken.Where(t => t.Phase == "Evaluation").Sum(t => t.Net))), list.Count > 0 ? list.Max(r => r.MaxDdEval) : 0m, Mean(list.Select(r => r.MaxDdEval)),
            list.Sum(r => r.Vetoes), list.Sum(r => r.GapOverruns), list.Sum(r => r.DllHitsEval + r.DllHitsFunded));
    }

    // ------------------------------------------------------------------ Leser
    public V3Run? GetV3(string id)
    {
        if (!ValidV3Id(id)) return null;
        var p = Path.Combine(V3Dir, id, "summary.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<V3Run>(File.ReadAllText(p), Json) : null;
    }

    public IReadOnlyList<V3RunSummary> ListV3()
    {
        if (!Directory.Exists(V3Dir)) return Array.Empty<V3RunSummary>();
        return Directory.GetDirectories(V3Dir, "lv3-*").OrderByDescending(x => x).Select(d => GetV3(Path.GetFileName(d))).Where(r => r is not null)
            .Select(r => new V3RunSummary(r!.RunId, r.CreatedUtc, r.SourceRun, r.Robust.Count(x => x.Robust))).ToList();
    }

    private static bool ValidCfgKey(V3Run run, string cfg) => run.Cfgs.Any(c => c.Key == cfg);

    public IReadOnlyList<L21Outcome>? V3Outcomes(string id, string cfg, int h)
    {
        var run = GetV3(id);
        if (run is null || !ValidCfgKey(run, cfg) || !run.Config.Horizons.Contains(h)) return null;
        var p = Path.Combine(V3Dir, id, $"outcomes.{cfg}.{h}.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<List<L21Outcome>>(File.ReadAllText(p), Json) : null;
    }

    public IReadOnlyList<V3Window>? V3Windows(string id, string cfg, int h)
    {
        var run = GetV3(id);
        if (run is null || !ValidCfgKey(run, cfg)) return null;
        var p = Path.Combine(V3Dir, id, $"windows.{cfg}.{h}.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<List<V3Window>>(File.ReadAllText(p), Json) : null;
    }

    /// <summary>Ein Konto im Detail (gleiche Form wie 21-Tage-Studie) – aus gespeicherten Kandidaten neu gerechnet.</summary>
    public object? V3Account(string id, string cfg, string start, int qty, int slip, string mode, int h)
    {
        var run = GetV3(id);
        if (run is null || !ValidCfgKey(run, cfg) || !run.Config.SlipTicks.Contains(slip) || !run.Config.Contracts.Contains(qty) || !L21Modes.Contains(mode) || h is < 1 or > 60) return null;
        var info = run.Cfgs.First(c => c.Key == cfg);
        var v = run.Config.Variants.First(x => x.Key == info.Variant);
        var p = Path.Combine(V3Dir, id, $"input.{info.Combo}.{slip}.json");
        if (!File.Exists(p)) return null;
        var inp = JsonSerializer.Deserialize<L21Input>(File.ReadAllText(p), Json)!;
        var days = Sessions("MNQ").Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        int i = days.IndexOf(start);
        if (i < 0) return null;
        decimal cost = 2m * run.Config.FeePerSideUsd + 2m * slip * run.TickSize * run.PointValue;
        var r = LucidTraderEngine.Run(run.Profile, days, inp.By, i, L21Cfg(Enum.Parse<LtOpenLoss>(mode), qty, cost, run.PointValue, slip, run.TickSize, V3Rules(v, inp.R, true, cost), keep: true),
            L21End(days, i, h));
        var ids = r.Taken.Select(t => t.Id).ToHashSet();
        var trades = inp.By.Values.SelectMany(x => x).Where(t => ids.Contains(t.Id)).OrderBy(t => t.EntryUtc).ToList();
        var skipIds = r.Skips.Select(s => s.Id).ToHashSet();
        var skipped = inp.By.Values.SelectMany(x => x).Where(t => skipIds.Contains(t.Id)).OrderBy(t => t.EntryUtc)
            .Select(t => new { t.Id, t.Kind, t.Day, t.Session, entryUtc = Iso(t.EntryUtc), t.Long, net1 = t.Net1, code = r.Skips.First(s => s.Id == t.Id).Code }).ToList();
        var cut = D(start).AddDays(h - 1);
        var calendar = Enumerable.Range(0, h).Select(k => D(start).AddDays(k).ToString("yyyy-MM-dd", Inv)).ToList();
        return new { model = cfg, start, qty, slip, mode, h, cutoff = cut.ToString("yyyy-MM-dd", Inv), result = r, trades, skipped, calendar,
            dayR = calendar.ToDictionary(d => d, d => inp.R.GetValueOrDefault(d)) };
    }

    /// <summary>Replay einer Session mit allen V1- und OIP-Kandidaten (gleiche Form wie 21-Tage-Studie).</summary>
    public object? V3Replay(string id, string day, string session)
    {
        var run = GetV3(id);
        if (run is null) return null;
        return ReplayCore(run.TickSize, day, session, new[] { "B", "C" }.Select(c => Path.Combine(V3Dir, id, $"input.{c}.1.json")));
    }
}
