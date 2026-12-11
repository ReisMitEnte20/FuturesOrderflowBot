using System.Globalization;
using System.Text.Json;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Backtesting.PropFirm;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Research;

// Forschungsregister H14 (docs/LUCID_H14_REGISTER.md, config/propfirms/lucid-h14.json): neues Marktverhalten für LucidFlex 50K in 14 Kalendertagen.
// Stufe A (1 MNQ, Signal gegen Preis-/Zeit-Kontrolle, Walk-Forward je Monat) → Stufe B/C (Konten 7/14/21/30, 1/2/3 Ticks). Nur Simulation.

public sealed record H14Gate(int MinPriorTrades, decimal MinPf, int MinTrades, int MinDays, int DropBestDays);
public sealed record H14Select(int MinDecisiveDays, decimal MaxDayShare);
public sealed record H14Size(string Key, string Risk, decimal Budget = 0m, int Contracts = 0);
public sealed record H14ConfigFile(string Id, string FrozenAt, string Note, string FeeFromConfig, int[] SlipTicks, int[] Horizons, string EvalStart, int PriorSessions,
    int MinPriorSessions, int MinBarIndex, int LastEntryBeforeCloseOutMin, int MaxEntriesPerSession, H14Gate Gate, H14Select Select, List<H14Size> Sizes, int MaxContracts, int FundedObsDays);
public sealed record H14Stat(string Key, int Slip, string Scope, int Trades, int Days, decimal Net, decimal? Pf, decimal PerTrade, decimal WinRate, decimal MaxDd, decimal NetNoBest,
    decimal MaxOpenUsd, int ProfitDaysNoV1, Dictionary<string, decimal> BySession, Dictionary<string, decimal> ByTime, Dictionary<string, decimal> ByMonth);
public sealed record H14Decomp(string Cfg, string Control, int Slip, int Shared, decimal SharedPerTrade, int OnlyCfg, decimal OnlyCfgPerTrade, int OnlyControl, decimal OnlyControlPerTrade);
public sealed record H14Wf(string Idea, string Month, string? Chosen, bool Active, string Why);
public sealed record H14GateRow(string Idea, int Slip, bool Pass, List<L21Criterion> Criteria);
public sealed record H14Row(string Model, string Label, int Slip, int H, int N, int NotObservable, int Passed, int Lost, int Blocked, int Open, int ExtraVsA, int DroppedVsA,
    int ExtraVsB, int DroppedVsB, int UniqueDecisiveDays, List<E30DayCount> DecisiveDays, decimal? GapMedian, decimal? MedianPassCal, decimal NetMedian, int Uncertain,
    int Trades, int FundedObservable, int Payout, int FundedLost, int FundedOpen, int FundedNotObservable);
public sealed record H14Link(string Kind, string Day, string Session, string Text);
public sealed record H14Run(string RunId, string CreatedUtc, H14ConfigFile Config, decimal FeePerSide, PropFirmProfile Profile, decimal TickSize, decimal PointValue, int Sessions,
    string FirstDay, string LastDay, List<L21Check> Checks, List<string> Limits, List<string> Notes, Dictionary<string, int> Coverage, List<H14Stat> Fixed, List<H14Decomp> Decomp,
    List<H14Wf> Wf, List<H14Stat> Streams, List<H14GateRow> Gates, List<string> AccountIdeas, bool AnyQualified, string BestModel, List<H14Row> Rows, List<H14Row> SizeRows,
    List<L21Criterion> Selection, bool Candidate, string Verdict, List<string> Removal, List<L21Example> Pairs, List<H14Link> Links, List<string> Sentences, double Seconds);
public sealed record H14RunSummary(string RunId, string CreatedUtc, string Verdict);

public sealed partial class OrderflowV2Service
{
    private string H14Dir => Path.Combine(Path.GetDirectoryName(_outDir)!, "lucid-h14-runs");
    private string H14ConfigPath => Path.Combine(RepoRoot, "config", "propfirms", "lucid-h14.json");
    private static bool ValidH14Id(string id) => id.StartsWith("h14-", StringComparison.Ordinal) && id.All(c => char.IsLetterOrDigit(c) || c == '-');
    private static readonly string[] H14Times = { "0–59 min", "60–119 min", "120+ min" };

    public async Task<H14Run> RunH14Async(CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein V2-/Lucid-Lauf.");
        try { return await Task.Run(() => RunH14Core(ct), ct); }
        finally { _one.Release(); }
    }

    private static string PrevWeekdayOf(string day)
    {
        var p = D(day).AddDays(-1);
        while (p.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) p = p.AddDays(-1);
        return p.ToString("yyyy-MM-dd", Inv);
    }

    /// <summary>Kennzahlen einer Trade-Liste (1 MNQ, Netto nach Kosten).</summary>
    private static H14Stat H14StatOf(string key, int slip, string scope, List<LtTrade> l, Dictionary<string, decimal> v1DayNet, decimal pv, int dropBest, Dictionary<string, Sess> sessOf)
    {
        l = l.OrderBy(t => t.EntryUtc).ToList();
        decimal net = l.Sum(t => t.Net1), win = l.Where(t => t.Net1 > 0).Sum(t => t.Net1), loss = -l.Where(t => t.Net1 < 0).Sum(t => t.Net1);
        decimal eq = 0, peak = 0, dd = 0;
        foreach (var t in l) { eq += t.Net1; peak = Math.Max(peak, eq); dd = Math.Max(dd, peak - eq); }
        var byDay = l.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.Sum(t => t.Net1));
        decimal noBest = net - byDay.Values.OrderByDescending(x => x).Take(dropBest).Where(x => x > 0).Sum();
        string TimeOf(LtTrade t) { var s = sessOf.GetValueOrDefault(t.Day + "|" + t.Session); var m = s is null ? 0 : (t.EntryUtc - s.W.StartUtc).TotalMinutes; return m < 60 ? H14Times[0] : m < 120 ? H14Times[1] : H14Times[2]; }
        return new H14Stat(key, slip, scope, l.Count, byDay.Count, Math.Round(net, 2), loss > 0 ? Math.Round(win / loss, 2) : null, l.Count > 0 ? Math.Round(net / l.Count, 2) : 0m,
            l.Count > 0 ? Math.Round(100m * l.Count(t => t.Net1 > 0) / l.Count, 1) : 0m, Math.Round(dd, 2), Math.Round(noBest, 2),
            l.Count > 0 ? Math.Round(l.Max(t => t.OpenMaxPoints) * pv, 2) : 0m, byDay.Count(kv => kv.Value > 0 && v1DayNet.GetValueOrDefault(kv.Key) <= 0),
            l.GroupBy(t => t.Session).ToDictionary(g => g.Key, g => Math.Round(g.Sum(t => t.Net1), 2)),
            l.GroupBy(TimeOf).ToDictionary(g => g.Key, g => Math.Round(g.Sum(t => t.Net1), 2)),
            l.GroupBy(t => t.Day[..7]).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => Math.Round(g.Sum(t => t.Net1), 2)));
    }

    /// <summary>Kontofenster wie Eval30 (Hauptwert offen-sicher, Spanne realisiert/Ziel zuerst bis offen-max, Funded nur auf späteren Daten).</summary>
    private static List<E30Outcome> H14Accounts(PropFirmProfile profile, List<string> days, Dictionary<string, List<LtTrade>> by, Dictionary<string, List<LtTrade>> byAlt,
        List<int> starts, int h, LtRisk risk, decimal plannedCost, decimal pv, int slip, decimal tick, List<string> gapDays, int fundedObs)
    {
        var cSure = E30Cfg(LtOpenLoss.OpenSure, risk, plannedCost, pv, slip, tick);
        var cBest = E30Cfg(LtOpenLoss.Realized, risk, plannedCost, pv, slip, tick);
        var cWorst = E30Cfg(LtOpenLoss.OpenMax, risk, plannedCost, pv, slip, tick);
        var lastD = D(days[^1]); var gaps = gapDays.Select(D).ToList();
        var list = new List<E30Outcome>();
        foreach (var i in starts)
        {
            int end = L21End(days, i, h);
            var r = LucidTraderEngine.Run(profile, days, by, i, cSure, end);
            var rb = LucidTraderEngine.Run(profile, days, byAlt, i, cBest, end);
            var rw = LucidTraderEngine.Run(profile, days, by, i, cWorst, end);
            var evTaken = r.Taken.Where(t => t.Phase == "Evaluation").ToList();
            var evSkips = r.Skips.Where(t => t.Phase == "Evaluation").ToList();
            bool blocked = false; string? why = null;
            if (r.EvalStatus == LucidTraderEngine.Incomplete)
            {
                var lastCand = Enumerable.Range(i, end - i).SelectMany(k => by.GetValueOrDefault(days[k]) ?? new()).OrderBy(t => t.EntryUtc).LastOrDefault();
                if (lastCand is not null && evSkips.LastOrDefault(s => s.Id == lastCand.Id) is { } ls && RiskCodes.Contains(ls.Code)) { blocked = true; why = $"{lastCand.Day}: {ls.Reason ?? ls.Code}"; }
            }
            var best = evTaken.GroupBy(t => t.Day).Select(g => (Day: g.Key, Net: g.Sum(t => t.Net))).OrderByDescending(x => x.Net).ThenBy(x => x.Day).FirstOrDefault();
            int? cal = r.PassDay is { } pd && r.EvalStatus == LucidTraderEngine.Passed ? (D(pd) - D(days[i])).Days + 1 : null;
            string funded = "–"; string? firstPay = null;
            if (r.EvalStatus == LucidTraderEngine.Passed)
            {
                int fs = days.IndexOf(r.PassDay!) + 1;
                var fEnd = fs < days.Count ? D(days[fs]).AddDays(fundedObs - 1) : DateTime.MaxValue;
                bool obs = fs < days.Count && fEnd <= lastD && !gaps.Any(g => g > D(r.PassDay!) && g <= fEnd);
                if (!obs) funded = "nicht lang genug beobachtet";
                else
                {
                    var rf = LucidTraderEngine.Run(profile, days, by, i, cSure, L21End(days, fs, fundedObs));
                    if (rf.Payouts.Count > 0) { funded = "Auszahlung erreicht"; firstPay = rf.Payouts[0].Day; }
                    else funded = rf.FundedStatus == LucidTraderEngine.Failed ? "vorher verloren" : "noch offen";
                }
            }
            list.Add(new E30Outcome(days[i], r.EvalStatus, rb.EvalStatus, rw.EvalStatus, cal is null ? null : r.PassDay, cal, blocked, why,
                Math.Round(r.EvalFinalBalance - profile.StartBalance, 2), Math.Round(r.MaxDdEval, 2), r.DllHitsEval, evTaken.Count, evTaken.Count(t => t.Kind != "V1"),
                evTaken.Count > 0 ? evTaken.Max(t => t.Qty) : 0, evSkips.Count(s => RiskCodes.Contains(s.Code)), r.ConsistencyBlocked, best.Day, Math.Round(best.Net, 2),
                funded, firstPay, r.EvalStatus == LucidTraderEngine.Failed ? r.PassDay : null));
        }
        return list;
    }

    private static bool Open30(E30Outcome x) => x.Eval == LucidTraderEngine.Incomplete && !x.Blocked;

    /// <summary>Fehlender Betrag zum regelkonformen Bestehen: max(Ziel, bester Tag ÷ Consistency) − Netto (≥ 0).</summary>
    public static decimal GapToPass(decimal net, decimal bestDay, decimal target, decimal pct) => Math.Max(0m, Math.Max(target, bestDay > 0 ? Math.Round(bestDay / pct, 2) : 0m) - net);

    private static H14Row H14RowOf(string model, string label, int slip, int h, int observable, List<E30Outcome> l, List<E30Outcome> a, List<E30Outcome> b, PropFirmProfile p)
    {
        bool P(E30Outcome x) => x.Eval == LucidTraderEngine.Passed;
        var aS = a.ToDictionary(x => x.Start); var bS = b.ToDictionary(x => x.Start);
        var extraB = l.Where(x => P(x) && !P(bS[x.Start])).ToList();
        var dec = extraB.GroupBy(x => x.DecisiveDay ?? "–").Select(g => new E30DayCount(g.Key, g.Count())).OrderByDescending(x => x.Count).ThenBy(x => x.Day).ToList();
        var open = l.Where(Open30).ToList();
        var pass = l.Where(P).ToList();
        return new H14Row(model, label, slip, h, l.Count, observable - l.Count, pass.Count, l.Count(x => x.Eval == LucidTraderEngine.Failed), l.Count(x => x.Blocked), open.Count,
            l.Count(x => P(x) && !P(aS[x.Start])), l.Count(x => !P(x) && P(aS[x.Start])), extraB.Count, l.Count(x => !P(x) && P(bS[x.Start])), dec.Count, dec,
            open.Count > 0 ? Median(open.Select(x => GapToPass(x.Net, x.DecisiveNet, p.ProfitTarget, p.EvalConsistencyPct)).ToList()) : null,
            pass.Count > 0 ? Median(pass.Select(x => (decimal)x.PassCal!.Value).ToList()) : null, Median(l.Select(x => x.Net).ToList()) ?? 0m,
            l.Count(x => x.EvalBest != x.EvalWorst), l.Sum(x => x.Trades),
            pass.Count(x => x.Funded != "nicht lang genug beobachtet"), pass.Count(x => x.Funded == "Auszahlung erreicht"), pass.Count(x => x.Funded == "vorher verloren"),
            pass.Count(x => x.Funded == "noch offen"), pass.Count(x => x.Funded == "nicht lang genug beobachtet"));
    }

    private async Task<H14Run> RunH14Core(CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var cf = JsonSerializer.Deserialize<H14ConfigFile>(File.ReadAllText(H14ConfigPath), CfgJson) ?? throw new InvalidOperationException("Konfiguration leer.");
        var e30 = LoadE30Config();
        var profile = PropFirmProfile.Load(Path.Combine(RepoRoot, "config", "propfirms", "lucidflex-50k.json"));
        var (instrument, _, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal tick = instrument.TickSize, pv = instrument.PointValue, fee = e30.FeePerSideUsd;
        decimal plannedCost = 2m * fee + 2m * e30.PlannedSlipTicks * tick * pv;
        var src = List().FirstOrDefault(r => r.Standard)?.RunId ?? throw new InvalidOperationException("Kein V2-Standardlauf vorhanden.");
        var sel = SelectRows("s1-ny-poc", Rows(src) ?? throw new InvalidOperationException("Signale des V2-Standardlaufs fehlen."));
        var all = Sessions("MNQ");
        var days = all.Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var gapDays = e30.DataGaps.Select(g => g.Day).Distinct().ToList();
        var runId = "h14-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", Inv);
        var dir = Path.Combine(H14Dir, runId); Directory.CreateDirectory(dir);
        File.Copy(H14ConfigPath, Path.Combine(dir, "config.frozen.json"));
        var regPath = Path.Combine(RepoRoot, "docs", "LUCID_H14_REGISTER.md");
        if (File.Exists(regPath)) File.Copy(regPath, Path.Combine(dir, "register.frozen.md"));
        var checks = new List<L21Check>(); var limits = new List<string>(); var notes = new List<string>();
        var sessOf = all.ToDictionary(s => DayOf(s) + "|" + s.W.Key);
        var lastEntry = TimeSpan.FromMinutes(cf.LastEntryBeforeCloseOutMin);

        // ---------------- Footprints, Sessions, Value-Areas, Merkmale
        var maps = all.Select(Footprint).ToList();
        var hs = new H14Session[all.Count]; var feats = new H14Features[all.Count]; var fpOk = new bool[all.Count];
        int noVa = 0, missMin = 0, totMin = 0;
        for (int i = 0; i < all.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var s = all[i]; var m = maps[i];
            fpOk[i] = m.Count > 0;
            var delta = s.Bars.Select(b => m.TryGetValue(b.OpenTime, out var f) ? f.Ask - f.Bid : (decimal?)null).ToList();
            var lv = s.Bars.Select(b => m.TryGetValue(b.OpenTime, out var f) ? (IReadOnlyList<(decimal, decimal, decimal)>)f.Levels.Select(x => (x.Price, x.Bid, x.Ask)).ToList() : null).ToList();
            totMin += s.Bars.Count; missMin += delta.Count(x => x is null);
            decimal? vah = null, val = null;
            int pj = all.FindIndex(x => x.W.Key == s.W.Key && DayOf(x) == PrevWeekdayOf(DayOf(s)));
            if (pj >= 0 && VolumeOf(maps[pj]) is { } vol && MarketBehaviorH14.ValueArea(vol) is { } va) { vah = va.Vah; val = va.Val; } else noVa++;
            hs[i] = new H14Session(s.Bars, delta, lv, s.W.CloseOutUtc, vah, val);
            feats[i] = MarketBehaviorH14.Features(hs[i]);
        }

        // ---------------- Rohsignale je Konfiguration (Vorpool = frühere Sessions desselben Schlüssels)
        var raw = MarketBehaviorH14.Configs.ToDictionary(c => c, _ => new List<(int S, H14Signal G)>());
        int warm = 0, lookAheadChecked = 0, lookAheadBad = 0;
        for (int i = 0; i < all.Count; i++)
        {
            if (!fpOk[i]) continue;
            var key = all[i].W.Key; var day = DayOf(all[i]);
            var prior = Enumerable.Range(0, i).Where(j => all[j].W.Key == key && fpOk[j] && string.CompareOrdinal(DayOf(all[j]), day) < 0).TakeLast(cf.PriorSessions).ToList();
            if (prior.Count < cf.MinPriorSessions) { warm++; continue; }
            var pool = MarketBehaviorH14.Pool(prior.Select(j => feats[j]).ToList());
            foreach (var c in MarketBehaviorH14.Configs)
                foreach (var g in MarketBehaviorH14.Detect(c, hs[i], pool, tick, cf.MinBarIndex, lastEntry))
                {
                    raw[c].Add((i, g));
                    // Zukunftswissen: dieselbe Entscheidung mit Kerzen nur bis zur Signalkerze
                    int n = g.Bar + 1;
                    var cut = hs[i] with { Bars = hs[i].Bars.Take(n).ToList(), Delta = hs[i].Delta.Take(n).ToList(), Levels = hs[i].Levels.Take(n).ToList() };
                    lookAheadChecked++;
                    if (!MarketBehaviorH14.Detect(c, cut, pool, tick, cf.MinBarIndex, lastEntry).Any(x => x.Bar == g.Bar && x.Long == g.Long && x.Stop == g.Stop)) lookAheadBad++;
                }
        }
        checks.Add(new("Kein Zukunftswissen: jedes Signal entsteht identisch mit Kerzen nur bis zur Signalkerze", $"{lookAheadChecked} von {lookAheadChecked}",
            $"{lookAheadChecked - lookAheadBad} von {lookAheadChecked}", lookAheadBad == 0));

        // ---------------- Kandidaten je Slippage (V1, OIP-P bestehend; H14 je Konfiguration einzeln simuliert, eine Position, max. n je Session)
        var oip = all.Select(s => DetectOip(s, tick)).ToList();
        var cands = new Dictionary<int, Dictionary<string, List<LtTrade>>>();
        var skipWhy = new Dictionary<string, int>();
        foreach (var slip in cf.SlipTicks)
        {
            var (c0, _, _) = L21Candidates(sel, all, oip, tick, pv, fee, slip);
            var c = new Dictionary<string, List<LtTrade>> { ["V1"] = c0["V1"], ["OIP-P"] = c0["OIP-P"] };
            var sim = new OrderflowV2Simulator(tick, pv, fee, slip);
            for (int q = 0; q < MarketBehaviorH14.Configs.Length; q++)
            {
                var cfg = MarketBehaviorH14.Configs[q]; var l = new List<LtTrade>();
                foreach (var grp in raw[cfg].GroupBy(x => x.S))
                {
                    var s = all[grp.Key]; var ix = OrderflowV2Simulator.Index(s.Bars);
                    DateTimeOffset busy = DateTimeOffset.MinValue; int n = 0, k = 0;
                    foreach (var (_, g) in grp.OrderBy(x => x.G.Bar))
                    {
                        k++;
                        if (n >= cf.MaxEntriesPerSession) break;
                        if (g.DecidedAt < busy) continue;
                        int id = 1_000_000 + q * 100_000 + grp.Key * 100 + Math.Min(k, 99);
                        var e = new V2SimEntry(id, g.Long, g.Stop, null, g.DecidedAt, g.RefPrice, DayOf(s), true, cfg);
                        var t = sim.Simulate(s.Bars, ix.TryGetValue(e.DecidedAt, out var kk) ? kk : -1, s.W.CloseOutUtc, e, V2Exit.R2T30, 1, out var why);
                        if (t is null) { if (slip == 1) skipWhy[cfg + ": " + (why ?? "kein Trade")] = skipWhy.GetValueOrDefault(cfg + ": " + (why ?? "kein Trade")) + 1; continue; }
                        l.Add(ToLt(t, DayOf(s), s.W.Key, cfg, g.RefPrice, g.Stop)); busy = t.ExitUtc; n++;
                    }
                }
                c[cfg] = l;
            }
            cands[slip] = c;
            foreach (var (k2, v) in c) File.WriteAllText(Path.Combine(dir, $"input.{k2}.{slip}.json"),
                JsonSerializer.Serialize(new L21Input(v.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g)), new()), Json));
        }
        {
            var free = new LtControlRules(int.MaxValue, null, new Dictionary<string, decimal?>(), false, 0m);
            var (tk, _) = LtDayControl.Continuous(days, cands[1]["V1"].GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g)), free);
            decimal expect = 3880.74m - 142 * 2m * (fee - 0.39m);
            checks.Add(new("V1 fortlaufend, 1 MNQ, " + fee.ToString("0.00", Inv) + " USD/Seite, 1 Tick", $"142 / {expect:N2}", $"{tk.Count} / {tk.Sum(t => t.Net1):N2}",
                tk.Count == 142 && tk.Sum(t => t.Net1) == expect));
        }

        // ---------------- Stufe A: feste Konfigurationen (Auswertungszeitraum) und Zerlegung gegen die Kontrolle
        var evalDays = days.Where(d => string.CompareOrdinal(d, cf.EvalStart) >= 0).ToList();
        bool InEval(LtTrade t) => string.CompareOrdinal(t.Day, cf.EvalStart) >= 0;
        var v1Net = cf.SlipTicks.ToDictionary(s => s, s => cands[s]["V1"].GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.Sum(t => t.Net1)));
        var fixedStats = new List<H14Stat>(); var decomp = new List<H14Decomp>();
        foreach (var slip in cf.SlipTicks)
            foreach (var cfg in MarketBehaviorH14.Configs)
            {
                fixedStats.Add(H14StatOf(cfg, slip, "fest, Apr–Nov", cands[slip][cfg].Where(InEval).ToList(), v1Net[slip], pv, cf.Gate.DropBestDays, sessOf));
                if (cfg.EndsWith('c')) continue;
                var ctl = cfg[..2] + "c";
                var a = cands[slip][cfg].Where(InEval).ToList(); var c = cands[slip][ctl].Where(InEval).ToList();
                var cKeys = c.ToDictionary(t => (t.EntryUtc, t.Long), t => t); var aKeys = a.Select(t => (t.EntryUtc, t.Long)).ToHashSet();
                var shared = a.Where(t => cKeys.ContainsKey((t.EntryUtc, t.Long))).ToList(); var onlyA = a.Where(t => !cKeys.ContainsKey((t.EntryUtc, t.Long))).ToList();
                var onlyC = c.Where(t => !aKeys.Contains((t.EntryUtc, t.Long))).ToList();
                static decimal Pt(List<LtTrade> x) => x.Count > 0 ? Math.Round(x.Sum(t => t.Net1) / x.Count, 2) : 0m;
                decomp.Add(new H14Decomp(cfg, ctl, slip, shared.Count, Pt(shared), onlyA.Count, Pt(onlyA), onlyC.Count, Pt(onlyC)));
            }

        // ---------------- Walk-Forward je Monat (nur Trades an Tagen vor Blockbeginn, 1 MNQ, 1 Tick)
        var months = evalDays.Select(d => d[..7]).Distinct().ToList();
        var wf = new List<H14Wf>();
        var streams = cf.SlipTicks.ToDictionary(s => s, _ => MarketBehaviorH14.Ideas.ToDictionary(i => i, _ => new List<LtTrade>()));
        var ctlStreams = cf.SlipTicks.ToDictionary(s => s, _ => MarketBehaviorH14.Ideas.ToDictionary(i => i, _ => new List<LtTrade>()));
        foreach (var idea in MarketBehaviorH14.Ideas)
            foreach (var mo in months)
            {
                string bs = mo + "-01";
                (int N, decimal Net, decimal? Pf, decimal Pt) Pr(string cfg)
                {
                    var l = cands[1][cfg].Where(t => string.CompareOrdinal(t.Day, bs) < 0).ToList();
                    decimal w = l.Where(t => t.Net1 > 0).Sum(t => t.Net1), lo = -l.Where(t => t.Net1 < 0).Sum(t => t.Net1);
                    return (l.Count, l.Sum(t => t.Net1), lo > 0 ? w / lo : null, l.Count > 0 ? l.Sum(t => t.Net1) / l.Count : 0m);
                }
                var pa = Pr(idea + "a"); var pb = Pr(idea + "b"); var pc = Pr(idea + "c");
                var (chosen, pr) = pb.N > 0 && pb.Pt > pa.Pt ? (idea + "b", pb) : (idea + "a", pa);
                bool act = pr.N >= cf.Gate.MinPriorTrades && pr.Net > 0 && (pr.Pf ?? 99m) >= cf.Gate.MinPf && pr.Pt > pc.Pt;
                wf.Add(new H14Wf(idea, mo, chosen, act, $"{chosen}: {pr.N} Vor-Trades, Netto {pr.Net:N2}, PF {(pr.Pf is { } f ? f.ToString("0.00", Inv) : "–")}, je Trade {pr.Pt:N2} vs. Kontrolle {pc.Pt:N2}"));
                if (!act) continue;
                foreach (var slip in cf.SlipTicks)
                {
                    streams[slip][idea].AddRange(cands[slip][chosen].Where(t => t.Day.StartsWith(mo, StringComparison.Ordinal)));
                    ctlStreams[slip][idea].AddRange(cands[slip][idea + "c"].Where(t => t.Day.StartsWith(mo, StringComparison.Ordinal)));
                }
            }
        var streamStats = new List<H14Stat>(); var gates = new List<H14GateRow>();
        foreach (var slip in cf.SlipTicks)
            foreach (var idea in MarketBehaviorH14.Ideas)
            {
                var st = H14StatOf(idea, slip, "Walk-Forward", streams[slip][idea], v1Net[slip], pv, cf.Gate.DropBestDays, sessOf);
                var cs = H14StatOf(idea + "c", slip, "Kontrolle, gleiche Blöcke", ctlStreams[slip][idea], v1Net[slip], pv, cf.Gate.DropBestDays, sessOf);
                streamStats.Add(st); streamStats.Add(cs);
                if (slip > 2) continue;
                var crit = new List<L21Criterion>
                {
                    new($"Netto > 0", $"{st.Net:N2}", st.Net > 0),
                    new($"PF ≥ {cf.Gate.MinPf.ToString("0.00", Inv)}", st.Pf is { } f ? f.ToString("0.00", Inv) : "–", (st.Pf ?? 0m) >= cf.Gate.MinPf),
                    new($"≥ {cf.Gate.MinTrades} Trades", $"{st.Trades}", st.Trades >= cf.Gate.MinTrades),
                    new($"≥ {cf.Gate.MinDays} Handelstage", $"{st.Days}", st.Days >= cf.Gate.MinDays),
                    new($"Netto ohne die {cf.Gate.DropBestDays} besten Tage > 0", $"{st.NetNoBest:N2}", st.NetNoBest > 0),
                    new("je Trade besser als die Kontrolle (gleiche Blöcke)", $"{st.PerTrade:N2} vs. {cs.PerTrade:N2}", st.Trades > 0 && st.PerTrade > cs.PerTrade),
                };
                gates.Add(new H14GateRow(idea, slip, crit.All(x => x.Ok), crit));
            }
        var qualified = MarketBehaviorH14.Ideas.Where(i => gates.Where(g => g.Idea == i).All(g => g.Pass)).ToList();
        bool anyQ = qualified.Count > 0;
        // Ohne qualifizierte Idee: höchster Walk-Forward-Netto (1 Tick) nur zur Einordnung; ist kein Strom aktiv, die beste feste a/b-Konfiguration (ausgewiesen).
        var accIdeas = new List<(string Key, List<LtTrade>[] BySlip, bool Q)>();
        if (anyQ) foreach (var i in qualified) accIdeas.Add((i, cf.SlipTicks.Select(s => streams[s][i]).ToArray(), true));
        else
        {
            var bestI = MarketBehaviorH14.Ideas.OrderByDescending(i => streams[1][i].Sum(t => t.Net1)).First();
            if (streams[1][bestI].Count > 0) accIdeas.Add((bestI, cf.SlipTicks.Select(s => streams[s][bestI]).ToArray(), false));
            else
            {
                var bc = MarketBehaviorH14.Configs.Where(c => !c.EndsWith('c')).OrderByDescending(c => cands[1][c].Where(InEval).Sum(t => t.Net1)).First();
                accIdeas.Add((bc, cf.SlipTicks.Select(s => cands[s][bc].Where(InEval).ToList()).ToArray(), false));
                notes.Add($"Kein Walk-Forward-Strom war in irgendeinem Monat freigegeben; zur Einordnung wurde die feste Konfiguration {bc} (höchstes Netto Apr–Nov, 1 Tick) gerechnet – nicht qualifiziert.");
            }
        }
        foreach (var (k, l, _) in accIdeas) File.WriteAllText(Path.Combine(dir, $"input.N-{k}.1.json"),
            JsonSerializer.Serialize(new L21Input(l[0].GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g)), new()), Json));

        // ---------------- Kontrollen: Reproduktion Eval30 (alle 30-Tage-Starts, 1 Tick)
        var r0 = new LtRisk("R0", 3, CostPerContract: plannedCost, MaxContracts: cf.MaxContracts);
        Dictionary<string, List<LtTrade>> ByOf(Dictionary<string, List<LtTrade>> c, IEnumerable<string> kinds, IEnumerable<LtTrade>? extra = null, Func<LtTrade, LtTrade>? map = null) =>
            kinds.SelectMany(k => c[k]).Concat(extra ?? Enumerable.Empty<LtTrade>()).Select(t => map is null ? t : map(t)).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
        {
            var st30 = L21Starts(days, 30, gapDays);
            var a = H14Accounts(profile, days, ByOf(cands[1], new[] { "V1" }), ByOf(cands[1], new[] { "V1" }, null, t => TargetFirst(t, pv)), st30, 30, r0, plannedCost, pv, 1, tick, gapDays, cf.FundedObsDays);
            var b = H14Accounts(profile, days, ByOf(cands[1], new[] { "V1", "OIP-P" }), ByOf(cands[1], new[] { "V1", "OIP-P" }, null, t => TargetFirst(t, pv)), st30, 30, r0, plannedCost, pv, 1, tick, gapDays, cf.FundedObsDays);
            int pa = a.Count(x => x.Eval == LucidTraderEngine.Passed), pb = b.Count(x => x.Eval == LucidTraderEngine.Passed);
            checks.Add(new("Eval30-Kontrolle A/R0 (30 Tage, 1 Tick)", "9 von 165", $"{pa} von {a.Count}", pa == 9 && a.Count == 165));
            checks.Add(new("Eval30-Kontrolle B/R0 (30 Tage, 1 Tick), verloren/blockiert", "15 von 165, 0/0", $"{pb} von {b.Count}, {b.Count(x => x.Eval == LucidTraderEngine.Failed)}/{b.Count(x => x.Blocked)}",
                pb == 15 && b.Count == 165 && !b.Any(x => x.Eval == LucidTraderEngine.Failed || x.Blocked)));
            var gap = Median(b.Where(Open30).Select(x => GapToPass(x.Net, x.DecisiveNet, profile.ProfitTarget, profile.EvalConsistencyPct)).ToList());
            checks.Add(new("B/R0 offene Fenster: Median fehlender Betrag inkl. Consistency", "2.406,75", $"{gap:N2}", gap == 2406.75m));
            var extra = a.Zip(b).Where(z => z.Second.Eval == LucidTraderEngine.Passed && z.First.Eval != LucidTraderEngine.Passed).Select(z => z.Second.DecisiveDay).Distinct().Count();
            checks.Add(new("Zusätzliche B-Pässe: entscheidende Markttage", "2", $"{extra}", extra == 2));
        }

        // ---------------- Konten 7/14/21/30
        var models = new List<(string Key, string Label, Func<int, Dictionary<string, List<LtTrade>>> By)>
        {
            ("A-R0", "V1 · 3 MNQ", s => ByOf(cands[s], new[] { "V1" })),
            ("B-R0", "V1 + OIP-P · 3 MNQ", s => ByOf(cands[s], new[] { "V1", "OIP-P" })),
        };
        foreach (var (k, l, q) in accIdeas)
        {
            string tag = q ? "" : " (nicht qualifiziert)";
            models.Add(($"N-{k}", $"{k} allein · 3 MNQ{tag}", s => ByOf(cands[s], Array.Empty<string>(), l[Array.IndexOf(cf.SlipTicks, s)])));
            models.Add(($"VN-{k}", $"V1 + {k} · 3 MNQ{tag}", s => ByOf(cands[s], new[] { "V1" }, l[Array.IndexOf(cf.SlipTicks, s)])));
        }
        var outs = new Dictionary<(string M, int S, int H), List<E30Outcome>>();
        var rows = new List<H14Row>();
        var startsH = cf.Horizons.ToDictionary(h => h, h => L21Starts(days, h, gapDays).Where(i => string.CompareOrdinal(days[i], cf.EvalStart) >= 0).ToList());
        int observable = evalDays.Count;
        foreach (var slip in cf.SlipTicks)
            foreach (var h in cf.Horizons)
                foreach (var (mk, _, byF) in models)
                {
                    ct.ThrowIfCancellationRequested();
                    var by = byF(slip); var alt = by.ToDictionary(kv => kv.Key, kv => kv.Value.Select(t => TargetFirst(t, pv)).ToList());
                    outs[(mk, slip, h)] = H14Accounts(profile, days, by, alt, startsH[h], h, r0, plannedCost, pv, slip, tick, gapDays, cf.FundedObsDays);
                    File.WriteAllText(Path.Combine(dir, $"outcomes.{mk}.{slip}.{h}.json"), JsonSerializer.Serialize(outs[(mk, slip, h)], Json));
                }
        foreach (var slip in cf.SlipTicks)
            foreach (var h in cf.Horizons)
                foreach (var (mk, lab, _) in models)
                    rows.Add(H14RowOf(mk, lab, slip, h, observable, outs[(mk, slip, h)], outs[("A-R0", slip, h)], outs[("B-R0", slip, h)], profile));
        H14Row Row(string m, int s, int h) => rows.First(r => r.Model == m && r.Slip == s && r.H == h);
        var nModels = models.Skip(2).Select(m => m.Key).ToList();
        var best = nModels.OrderByDescending(m => Row(m, 1, 14).Passed).ThenBy(m => Row(m, 1, 14).Lost + Row(m, 1, 14).Blocked).First();
        bool bestQ = accIdeas.First(x => best.EndsWith(x.Key, StringComparison.Ordinal)).Q;

        // ---------------- Auswahlregel (14 Tage, 1 und 2 Ticks)
        var selection = new List<L21Criterion>();
        foreach (var s in new[] { 1, 2 })
        {
            var r = Row(best, s, 14); var a = Row("A-R0", s, 14); var b = Row("B-R0", s, 14);
            selection.Add(new($"{s} Tick: mehr 14-Tage-Pässe als A/R0 und B/R0", $"{r.Passed} vs. {a.Passed} / {b.Passed}", r.Passed > a.Passed && r.Passed > b.Passed));
            selection.Add(new($"{s} Tick: nicht mehr verloren/blockiert als jede Referenz", $"{r.Lost}/{r.Blocked} vs. {a.Lost}/{a.Blocked} und {b.Lost}/{b.Blocked}",
                r.Lost <= Math.Min(a.Lost, b.Lost) && r.Blocked <= Math.Min(a.Blocked, b.Blocked)));
            int top = r.DecisiveDays.Count > 0 ? r.DecisiveDays[0].Count : 0;
            selection.Add(new($"{s} Tick: Zusatzpässe ggü. B/R0 an ≥ {cf.Select.MinDecisiveDays} Markttagen, keiner > {cf.Select.MaxDayShare:P0}",
                $"{r.ExtraVsB} Pässe an {r.UniqueDecisiveDays} Tagen, größter Anteil {(r.ExtraVsB > 0 ? (decimal)top / r.ExtraVsB : 0m):P0}",
                r.ExtraVsB > 0 && r.UniqueDecisiveDays >= cf.Select.MinDecisiveDays && top <= cf.Select.MaxDayShare * r.ExtraVsB));
        }
        selection.Add(new("Stufe A bestanden (Walk-Forward, 1 und 2 Ticks)", bestQ ? "ja" : "nein", bestQ));
        bool candidate = selection.All(x => x.Ok);

        // ---------------- Größenmodelle (nur bestes N-Modell)
        var sizeRows = new List<H14Row>();
        var bestBy = models.First(m => m.Key == best).By;
        foreach (var sz in cf.Sizes)
        {
            var risk = sz.Risk == "R0" ? new LtRisk("R0", sz.Contracts, CostPerContract: plannedCost, MaxContracts: cf.MaxContracts)
                : new LtRisk("R1", 0, Budget: sz.Budget, MaxContracts: cf.MaxContracts, CostPerContract: plannedCost, MinLiqBuffer: 0m, SizeOnDecision: true);
            foreach (var slip in cf.SlipTicks)
                foreach (var h in cf.Horizons)
                {
                    var by = bestBy(slip); var alt = by.ToDictionary(kv => kv.Key, kv => kv.Value.Select(t => TargetFirst(t, pv)).ToList());
                    var o = H14Accounts(profile, days, by, alt, startsH[h], h, risk, plannedCost, pv, slip, tick, gapDays, cf.FundedObsDays);
                    sizeRows.Add(H14RowOf($"{best}-{sz.Key}", $"{best} · {(sz.Risk == "R0" ? $"{sz.Contracts} MNQ fest" : $"Risiko {sz.Budget:0} USD")}", slip, h, observable, o,
                        outs[("A-R0", slip, h)], outs[("B-R0", slip, h)], profile));
                }
        }

        // ---------------- Ohne die entscheidenden Tage neu gerechnet (14 Tage, 1 Tick)
        var removal = new List<string>();
        {
            var r = Row(best, 1, 14);
            var top = r.DecisiveDays.Where(x => x.Day != "–").Take(2).Select(x => x.Day).ToHashSet();
            if (top.Count > 0)
            {
                var by = bestBy(1).ToDictionary(kv => kv.Key, kv => kv.Value.Where(t => t.Kind is "V1" or "OIP-P" || !top.Contains(t.Day)).ToList());
                var alt = by.ToDictionary(kv => kv.Key, kv => kv.Value.Select(t => TargetFirst(t, pv)).ToList());
                var o = H14Accounts(profile, days, by, alt, startsH[14], 14, r0, plannedCost, pv, 1, tick, gapDays, cf.FundedObsDays);
                var rr = H14RowOf(best, "ohne Tage", 1, 14, observable, o, outs[("A-R0", 1, 14)], outs[("B-R0", 1, 14)], profile);
                removal.Add($"{best} ohne die eigenen Trades an {string.Join(", ", top)} (Kontopfade neu gerechnet, 14 Tage, 1 Tick): {rr.Passed} Pässe statt {r.Passed}, " +
                    $"{rr.ExtraVsB} statt {r.ExtraVsB} zusätzliche gegenüber B/R0, verloren {rr.Lost}, blockiert {rr.Blocked}.");
            }
            else removal.Add($"{best}: keine zusätzlichen Pässe gegenüber B/R0 bei 14 Tagen und 1 Tick – nichts herauszurechnen.");
        }

        // ---------------- Paarvergleiche und Replay-Verweise (14 Tage, 1 Tick)
        var pairs = new List<L21Example>(); var links = new List<H14Link>();
        {
            var cSure = E30Cfg(LtOpenLoss.OpenSure, r0, plannedCost, pv, 1, tick);
            var byN = bestBy(1); var byB = ByOf(cands[1], new[] { "V1", "OIP-P" });
            var allT = byN.Values.SelectMany(x => x).Concat(byB.Values.SelectMany(x => x)).GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
            var oN = outs[(best, 1, 14)]; var oB = outs[("B-R0", 1, 14)];
            foreach (var (kind, pick) in new (string, Func<int, bool>)[]
            {
                ("gewonnen", k => oN[k].Eval == LucidTraderEngine.Passed && oB[k].Eval != LucidTraderEngine.Passed),
                ("verloren", k => (oB[k].Eval == LucidTraderEngine.Passed && oN[k].Eval != LucidTraderEngine.Passed) || (oN[k].Eval == LucidTraderEngine.Failed && oB[k].Eval != LucidTraderEngine.Failed)),
            })
            {
                int k = Enumerable.Range(0, oN.Count).FirstOrDefault(pick, -1);
                if (k < 0) { pairs.Add(new L21Example(kind, "–", "kein solcher Start", null, null, null)); continue; }
                int si = days.IndexOf(oN[k].Start), end = L21End(days, si, 14);
                var rn = LucidTraderEngine.Run(profile, days, byN, si, cSure, end); var rb = LucidTraderEngine.Run(profile, days, byB, si, cSure, end);
                var idsB = rb.Taken.Where(t => t.Phase == "Evaluation").Select(t => t.Id).ToHashSet();
                var idsN = rn.Taken.Where(t => t.Phase == "Evaluation").Select(t => t.Id).ToHashSet();
                var diff = rn.Taken.Where(t => t.Phase == "Evaluation" && !idsB.Contains(t.Id)).Select(t => (t, side: best))
                    .Concat(rb.Taken.Where(t => t.Phase == "Evaluation" && !idsN.Contains(t.Id)).Select(t => (t, side: "B/R0")))
                    .OrderBy(x => allT[x.t.Id].EntryUtc).FirstOrDefault();
                string txt = $"Start {oN[k].Start}: {best} {oN[k].Eval}, B/R0 {oB[k].Eval}. " + (diff.t is { } dt
                    ? $"Erster abweichender Trade: {diff.side} {dt.Kind} am {dt.Day} ({allT[dt.Id].Session}, {allT[dt.Id].EntryUtc.UtcDateTime:HH:mm} UTC), {dt.Qty} MNQ, netto {dt.Net:N2} USD."
                    : "Gleiche Trades, Unterschied nur durch Reihenfolge/Größe.");
                pairs.Add(new L21Example(kind, oN[k].Start, txt, diff.t?.Day, diff.t is { } d2 ? allT[d2.Id].Session : null, diff.t?.Id));
                if (diff.t is { } d3) links.Add(new H14Link(kind == "gewonnen" ? "Gewinner" : "Verlierer", d3.Day, allT[d3.Id].Session, txt));
                if (kind == "gewonnen" && rn.Skips.FirstOrDefault(s => s.Phase == "Evaluation" && allT.ContainsKey(s.Id) && allT[s.Id].Kind is not ("V1" or "OIP-P")) is { } sk)
                    links.Add(new H14Link("abgelehnt", sk.Day, allT[sk.Id].Session, $"Abgelehnter {allT[sk.Id].Kind}-Einstieg {allT[sk.Id].EntryUtc.UtcDateTime:HH:mm} UTC: {sk.Reason ?? sk.Code}"));
            }
            // Ohne abweichende Paare: bester/schlechtester Trade des Ideen-Stroms (Apr–Nov, 1 Tick) und ein Preis-Signal der Kontrolle, das die Delta-/Volumenbedingung ablehnte.
            var idea = accIdeas[0].Key[..2];
            var str = accIdeas[0].BySlip[0].Where(InEval).ToList();
            if (!links.Any(l => l.Kind == "Gewinner") && str.OrderByDescending(t => t.Net1).FirstOrDefault() is { } w && w.Net1 > 0)
                links.Add(new H14Link("Gewinner", w.Day, w.Session, $"{w.Kind} {(w.Long ? "Long" : "Short")} {w.EntryUtc.UtcDateTime:HH:mm} UTC, 1 MNQ netto {w.Net1:N2} USD ({w.ExitReason})"));
            if (!links.Any(l => l.Kind == "Verlierer") && str.OrderBy(t => t.Net1).FirstOrDefault() is { } lo && lo.Net1 < 0)
                links.Add(new H14Link("Verlierer", lo.Day, lo.Session, $"{lo.Kind} {(lo.Long ? "Long" : "Short")} {lo.EntryUtc.UtcDateTime:HH:mm} UTC, 1 MNQ netto {lo.Net1:N2} USD ({lo.ExitReason})"));
            var mine = cands[1][idea + "a"].Concat(cands[1][idea + "b"]).Select(t => t.EntryUtc).ToHashSet();
            var rej = cands[1][idea + "c"].Where(t => InEval(t) && !mine.Contains(t.EntryUtc)).ToList();
            File.WriteAllText(Path.Combine(dir, $"input.N-{idea}c.1.json"),
                JsonSerializer.Serialize(new L21Input(rej.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g)), new()), Json));
            if (!links.Any(l => l.Kind == "abgelehnt") && (rej.FirstOrDefault(t => str.Any(x => x.Day == t.Day && x.Session == t.Session)) ?? rej.FirstOrDefault()) is { } rj)
                links.Add(new H14Link("abgelehnt", rj.Day, rj.Session, $"{idea}c-Preissignal {(rj.Long ? "Long" : "Short")} {rj.EntryUtc.UtcDateTime:HH:mm} UTC von {idea}a/{idea}b abgelehnt " +
                    $"(Delta-/Volumenbedingung nicht erfüllt) – die Kontrolle hätte netto {rj.Net1:N2} USD gebracht"));
        }

        // ---------------- Grenzen, Abdeckung, Antwort
        int fpMissing = fpOk.Count(x => !x);
        limits.Add("Alle 448 Sessions sind bekannte Forschungshistorie; Auswertung April–November ist rollierend (Regeln vor jedem Monat nur aus früheren Daten), aber kein unberührter Holdout.");
        limits.Add("V1 und OIP-P wurden auf allen Daten entworfen – die Referenzen haben einen In-Sample-Vorteil gegenüber den neuen Ideen.");
        limits.Add($"Datenauflösung: 1m-Kerzen + 1m-Footprint (Minutensummen, keine Tickreihenfolge). Sessions ohne Footprint: {fpMissing}; fehlende Footprint-Minuten {missMin} von {totMin}; " +
            $"Sessions ohne Vorsession-Value-Area (H2 nicht auswertbar): {noVa}; Anlauf ohne ausreichenden Vorpool: {warm} Sessions.");
        limits.Add("Offene Verluste während des Tages sind in den Lucid-Artikeln nicht geregelt: Hauptwert „offen sicher“, Spanne „realisiert, Ziel zuerst“ bis „offen maximal“.");
        limits.Add("Stop und Ziel in derselben Minute: Stop zuerst (Hauptwert); Spanne mit Ziel zuerst.");
        if (skipWhy.Count > 0) limits.Add("Übersprungene Rohsignale (1 Tick): " + string.Join(" · ", skipWhy.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key} {kv.Value}")) + ".");
        notes.Add($"{days.Count} Börsentage ({days[0]} – {days[^1]}), {all.Count} Sessions; Auswertung ab {cf.EvalStart}: {evalDays.Count} Börsentage, Monate {string.Join(", ", months)}.");
        notes.Add($"Gebühr {fee.ToString("0.00", Inv)} USD/Seite, Slippage {string.Join("/", cf.SlipTicks)} Ticks (3 = Stress), Größe 3 MNQ fest; Ausstieg aller Ideen 2R / 30 min / Close-Out.");

        var r14 = Row(best, 1, 14); var a14 = Row("A-R0", 1, 14); var b14 = Row("B-R0", 1, 14); var r14b = Row(best, 2, 14);
        string verdict = candidate ? $"Forschungskandidat {best} (eingefroren)" : $"Kein Kandidat – {best} erfüllt die Auswahlregel nicht";
        var sentences = new List<string>
        {
            $"In 14 Kalendertagen bestanden {r14.Passed} von {r14.N} Starts; V1 schaffte {a14.Passed} und B/R0 {b14.Passed}.",
            $"Dafür wurden {r14.Lost} Konten verloren und {r14.Blocked} blockiert.",
            $"Die zusätzlichen Pässe verteilen sich auf {r14.UniqueDecisiveDays} unterschiedliche entscheidende Markttage; bei 2 Ticks bleiben {r14b.ExtraVsB - r14b.DroppedVsB} zusätzliche Pässe gegenüber B/R0.",
            candidate ? $"Meine Entscheidung: unverändert weiter beobachten, weil {best} alle vorab festgelegten Kriterien bei 1 und 2 Ticks erfüllt – auf bekannten Daten, ohne Garantie."
                : $"Meine Entscheidung: verwerfen, weil " + string.Join("; ", selection.Where(x => !x.Ok).Select(x => $"{x.Text} nicht erfüllt ({x.Value})")) + ".",
        };
        var run = new H14Run(runId, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), cf, fee, profile, tick, pv, all.Count, days[0], days[^1], checks, limits, notes,
            new Dictionary<string, int>
            {
                ["Sessions"] = all.Count, ["Sessions mit Footprint"] = fpOk.Count(x => x), ["Börsentage Auswertung"] = evalDays.Count,
                ["V1-Kandidaten (1 Tick)"] = cands[1]["V1"].Count, ["OIP-P-Kandidaten (1 Tick)"] = cands[1]["OIP-P"].Count,
            }.Concat(MarketBehaviorH14.Configs.Select(c => new KeyValuePair<string, int>($"{c}-Trades (1 Tick, alle Monate)", cands[1][c].Count))).ToDictionary(kv => kv.Key, kv => kv.Value),
            fixedStats, decomp, wf, streamStats, gates, accIdeas.Select(x => x.Key + (x.Q ? "" : " (nicht qualifiziert)")).ToList(), anyQ, best, rows, sizeRows, selection, candidate,
            verdict, removal, pairs, links, sentences, Math.Round(sw.Elapsed.TotalSeconds, 1));
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(run, Json));
        return run;
    }

    public H14Run? GetH14(string id)
    {
        if (!ValidH14Id(id)) return null;
        var p = Path.Combine(H14Dir, id, "summary.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<H14Run>(File.ReadAllText(p), Json) : null;
    }

    public IReadOnlyList<H14RunSummary> ListH14() => !Directory.Exists(H14Dir) ? Array.Empty<H14RunSummary>()
        : Directory.GetDirectories(H14Dir).Select(d => GetH14(Path.GetFileName(d))).Where(r => r is not null)
            .Select(r => new H14RunSummary(r!.RunId, r.CreatedUtc, r.Verdict)).OrderByDescending(x => x.CreatedUtc, StringComparer.Ordinal).ToList();

    /// <summary>Replay einer Session mit V1, OIP-P und dem Strom der neuen Idee (gespeicherte Kandidaten des Laufs, 1 Tick).</summary>
    public object? H14Replay(string id, string day, string session)
    {
        var run = GetH14(id);
        if (run is null) return null;
        var d = Path.Combine(H14Dir, id);
        var files = new[] { $"input.V1.1.json", $"input.OIP-P.1.json" }.Concat(Directory.GetFiles(d, "input.N-*.1.json").Select(Path.GetFileName)!).Select(f => Path.Combine(d, f!));
        return ReplayCore(run.TickSize, day, session, files);
    }
}
