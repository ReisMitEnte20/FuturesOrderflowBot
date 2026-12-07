using System.Globalization;
using System.Text.Json;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.DevDashboard.Services.Research;

// LucidFlex 50K – 21 Kalendertage (docs/LUCID_21D_FREEZE.md): Ergänzung OIP (erster Pullback nach Eröffnungsimpuls) zu NY POC V1,
// vier vorab festgelegte Modelle mit gemeinsamer Tagessteuerung, feste Startfenster je Horizont, Kontosimulation, fortlaufende Strategie,
// Mehrwert-Zerlegung, Entscheidung nach vorab festgelegten Kriterien. Überlappende Fenster sind nicht unabhängig. Nur Simulation – keine Orders.

public sealed record L21Gap(string Day, string Session);
public sealed record L21ConfigFile(string Id, string Note, decimal FeePerSideUsd, string FeeSource, decimal OldFeePerSideUsd, int[] Contracts, int[] SlipTicks, int[] Horizons,
    int MainHorizon, int MaxEntriesPerDay, decimal DayLossR, int DayRLookback, int DayRMinSignals, int PullbackBars, int OpeningRangeMinutes, List<L21Gap> DataGaps);
public sealed record L21Model(string Key, string Label, string[] Kinds);
public sealed record L21Session(string Day, string Session, string StartUtc, decimal? RangeHigh, decimal? RangeLow, string? Activation, bool? Long, string? Pullback,
    string? Confirm, bool PriceSignal, string? PriceBlock, bool DeltaSignal, string? DeltaBlock, string? TradeSkip);
public sealed record L21Check(string Name, string Expected, string Actual, bool Ok);
public sealed record L21Agg(string Model, int Qty, int Slip, string Mode, int H, int N, int Passed, int Lost, int Open, int FundedLost, int FundedOpen, int Payout,
    decimal? MedianPassCal, int Vetoes, int GapOverruns, int StartsWithVeto);
public sealed record L21Outcome(string Start, string Eval, string? EvalDay, int? EvalCal, string Funded, string? FirstPayoutDay, int Trades, int Supplement, decimal Profit);
public sealed record L21Transition(string Model, string Base, int H, int N, int NewlyPassed, int PassMissed, int NewlyLost, int LossPrevented, int Unchanged,
    int DistinctDays, List<string> NewlyPassedStarts, List<string> PassMissedStarts, List<string> NewlyLostStarts, List<string> LossPreventedStarts);
public sealed record L21Cont(string Model, int Slip, int Trades, int Supplement, decimal Net, decimal? Pf, decimal WinRate, decimal MaxDd, int LossStreak, int ActiveDays,
    int GreenDays, int RedDays, int NoSignalDays, decimal NetLondon, decimal NetNy, decimal NetWithoutBest5, Dictionary<string, decimal> Months, int Ambiguous,
    Dictionary<string, int> Blocks);
public sealed record L21Added(string Model, string Base, int Slip, decimal NetDiff, int SuppTrades, decimal SuppNet, int DisplacedV1, decimal DisplacedV1Net, int ExtraV1,
    decimal ExtraV1Net, int ExtraGreenDays, decimal ExtraGreenNet, int ExtraRedDays, decimal ExtraRedNet, int ShiftDays, decimal ShiftNet, int V1FreeDays, int V1FreeSuppDays,
    decimal V1FreeSuppNet);
public sealed record L21Window(string Start, string End, Dictionary<string, string> Eval);
public sealed record L21Criterion(string Text, string Value, bool Ok);
public sealed record L21Example(string Kind, string Start, string Text, string? Day, string? Session, int? TradeId);
public sealed record L21Run(string RunId, string CreatedUtc, string SourceRun, L21ConfigFile Config, PropFirmProfile Profile, decimal TickSize, decimal PointValue,
    int Days, string FirstDay, string LastDay, List<L21Model> Models, List<L21Check> Checks, Dictionary<string, int> StartsPerH, Dictionary<string, int> Coverage,
    Dictionary<string, int> PriceBlocks, Dictionary<string, int> DeltaBlocks, List<L21Agg> Aggregates, List<L21Transition> Transitions, List<L21Cont> Continuous,
    List<L21Added> Added, List<L21Window> NonOverlap, List<L21Criterion> Decision, string Verdict, string VerdictText, List<L21Example> Examples, List<string> Notes,
    List<L21Session> Sessions, double Seconds);
public sealed record L21RunSummary(string RunId, string CreatedUtc, string SourceRun, string Verdict);

public sealed partial class OrderflowV2Service
{
    public const string L21Doc = "docs/LUCID_21D_FREEZE.md";
    public static readonly string[] L21Modes = { "OpenSure", "OpenMax", "Realized" };
    public static readonly L21Model[] L21Models =
    {
        new("M1", "V1 allein", new[] { "V1" }),
        new("M2", "Ergänzung allein (mit Delta)", new[] { "OIP-D" }),
        new("M3", "V1 + Ergänzung ohne Delta", new[] { "V1", "OIP-P" }),
        new("M4", "V1 + Ergänzung mit Delta", new[] { "V1", "OIP-D" }),
    };
    private string L21Dir => Path.Combine(Path.GetDirectoryName(_outDir)!, "lucid-21d-runs");
    private string L21ConfigPath => Path.Combine(RepoRoot, "config", "propfirms", "lucidflex-21d.json");
    private static bool ValidL21Id(string id) => id.StartsWith("l21-", StringComparison.Ordinal) && id.All(c => char.IsLetterOrDigit(c) || c == '-');

    public async Task<L21Run> RunL21Async(CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein V2-/Lucid-Lauf.");
        try { return await Task.Run(() => RunL21Core(ct), ct); }
        finally { _one.Release(); }
    }

    private L21ConfigFile LoadL21Config()
    {
        if (!File.Exists(L21ConfigPath)) throw new InvalidOperationException("Konfiguration fehlt: config/propfirms/lucidflex-21d.json");
        return JsonSerializer.Deserialize<L21ConfigFile>(File.ReadAllText(L21ConfigPath), CfgJson) ?? throw new InvalidOperationException("Konfiguration leer.");
    }

    /// <summary>OIP je Session (Spur + Signal je Variante). Nur Kerzen bis zum jeweiligen Schluss.</summary>
    private (OipResult R, Sess S) DetectOip(Sess s, decimal tick)
    {
        var map = Footprint(s);
        var fps = s.Bars.Select(b => map.TryGetValue(b.OpenTime, out var m) ? m : null).ToArray();
        return (OpeningImpulsePullback.Detect(s.W, s.Bars, fps, tick), s);
    }

    private static LtTrade ToLt(V2SimTrade t, string day, string session, string kind, decimal refPrice, decimal stop) =>
        new(t.EntryId, day, session, t.EntryUtc, t.ExitUtc, t.Long, t.Entry, t.InitialStop, t.Target, t.Exit, t.ExitReason, t.Net, t.Fees, t.RPoints, t.MaePoints,
            t.OpenLossSurePoints, t.OpenLossMaxPoints, t.Ambiguous, kind, Math.Abs(refPrice - stop));

    /// <summary>Kandidaten (je einzeln simuliert, 1 MNQ) für V1, OIP-P und OIP-D bei gegebener Gebühr/Slippage, plus Signalrisiken für R_Tag.</summary>
    private (Dictionary<string, List<LtTrade>> Cands, Dictionary<string, List<(string Day, DateTimeOffset At, decimal RiskPts)>> Signals, Dictionary<int, string> Skips)
        L21Candidates(List<OfV2Row> sel, List<Sess> all, List<(OipResult R, Sess S)> oip, decimal tick, decimal pv, decimal fee, int slip)
    {
        var sim = new OrderflowV2Simulator(tick, pv, fee, slip);
        var bySess = all.ToDictionary(s => (DayOf(s), s.W.Key));
        var cands = new Dictionary<string, List<LtTrade>> { ["V1"] = new(), ["OIP-P"] = new(), ["OIP-D"] = new() };
        var sigs = new Dictionary<string, List<(string, DateTimeOffset, decimal)>> { ["V1"] = new(), ["OIP-P"] = new(), ["OIP-D"] = new() };
        var skips = new Dictionary<int, string>();
        foreach (var r in sel)
        {
            var e = Entry(r);
            sigs["V1"].Add((r.Day, e.DecidedAt, Math.Abs(r.RefPrice - r.Stop)));
            if (!bySess.TryGetValue((r.Day, r.Session), out var s)) { skips[r.Id] = "Session fehlt"; continue; }
            var ix = OrderflowV2Simulator.Index(s.Bars);
            var t = sim.Simulate(s.Bars, ix.TryGetValue(e.DecidedAt, out var k) ? k : -1, s.W.CloseOutUtc, e, PrimaryExit(r.Strategy), 1, out var why);
            if (t is null) { skips[r.Id] = why ?? "kein Trade"; continue; }
            cands["V1"].Add(ToLt(t, r.Day, r.Session, "V1", r.RefPrice, r.Stop));
        }
        for (int q = 0; q < oip.Count; q++)
        {
            var (res, s) = oip[q];
            foreach (var (kind, sig, baseId) in new[] { ("OIP-P", res.Price, 500000), ("OIP-D", res.Delta, 600000) })
            {
                if (sig is null) continue;
                int id = baseId + q;
                sigs[kind].Add((res.Day, sig.DecidedAt, Math.Abs(sig.RefPrice - sig.Stop)));
                var e = new V2SimEntry(id, sig.Long, sig.Stop, null, sig.DecidedAt, sig.RefPrice, res.Day, false, "OIP");
                var ix = OrderflowV2Simulator.Index(s.Bars);
                var t = sim.Simulate(s.Bars, ix.TryGetValue(e.DecidedAt, out var k) ? k : -1, s.W.CloseOutUtc, e, V2Exit.V1, 1, out var why);
                if (t is null) { skips[id] = why ?? "kein Trade"; continue; }
                cands[kind].Add(ToLt(t, res.Day, res.Session, kind, sig.RefPrice, sig.Stop));
            }
        }
        return (cands, sigs, skips);
    }

    /// <summary>R_Tag je Tag: Median (|Signalkurs − Stop| × PV + Puffer) der letzten n Signale der Konfiguration vor dem Tag; &lt; min → null.</summary>
    private static Dictionary<string, decimal?> DayRFor(IEnumerable<(string Day, DateTimeOffset At, decimal RiskPts)> signals, IReadOnlyList<string> days, decimal pv, decimal buffer,
        int lookback, int min)
    {
        var sorted = signals.OrderBy(x => x.At).ToList();
        var res = new Dictionary<string, decimal?>();
        foreach (var d in days)
        {
            var prior = sorted.Where(x => string.CompareOrdinal(x.Day, d) < 0).TakeLast(lookback).Select(x => x.RiskPts * pv + buffer).ToList();
            res[d] = prior.Count >= min ? Math.Round(Median(prior)!.Value, 2) : null;
        }
        return res;
    }

    /// <summary>Kandidaten eines Modells je Tag (Entscheidungszeit, V1 zuerst) und R_Tag.</summary>
    private static (Dictionary<string, List<LtTrade>> ByDay, Dictionary<string, decimal?> DayR) L21ModelInput(L21Model m, Dictionary<string, List<LtTrade>> cands,
        Dictionary<string, List<(string Day, DateTimeOffset At, decimal RiskPts)>> sigs, IReadOnlyList<string> days, decimal pv, decimal buffer, L21ConfigFile cf)
    {
        var by = m.Kinds.SelectMany(k => cands[k]).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
        var dayR = DayRFor(m.Kinds.SelectMany(k => sigs[k]), days, pv, buffer, cf.DayRLookback, cf.DayRMinSignals);
        return (by, dayR);
    }

    /// <summary>Feste Startliste je Horizont: Fenster liegt vollständig in den Daten und enthält keine Datenlücke (ergebnisunabhängig).</summary>
    public static List<int> L21Starts(IReadOnlyList<string> days, int h, IEnumerable<string> gapDays)
    {
        var gaps = gapDays.Select(D).ToList();
        var last = D(days[^1]);
        var res = new List<int>();
        for (int i = 0; i < days.Count; i++)
        {
            var s = D(days[i]); var end = s.AddDays(h - 1);
            if (end > last) continue;
            if (gaps.Any(g => g >= s && g <= end)) continue;
            res.Add(i);
        }
        return res;
    }

    /// <summary>Exklusiver Endindex: erster Tag nach Start + (h − 1) Kalendertagen.</summary>
    public static int L21End(IReadOnlyList<string> days, int start, int h)
    {
        var cut = D(days[start]).AddDays(h - 1);
        int j = start;
        while (j < days.Count && D(days[j]) <= cut) j++;
        return j;
    }

    private static LtConfig L21Cfg(LtOpenLoss mode, int qty, decimal cost, decimal pv, int slip, decimal tick, LtControlRules rules, bool keep = false) =>
        new(mode, new LtRisk("R0", qty, CostPerContract: cost), "C0", StopWhenPassed: true, Payout: "P0", PointValue: pv, KeepDetail: keep,
            SlipCost1: 2m * slip * tick * pv, Control: rules);

    private static L21Outcome Outcome(LtResult r, string start)
    {
        int? cal = r.PassDay is { } pd ? (D(pd) - D(start)).Days + 1 : null;
        string? firstPay = r.Payouts.Count > 0 ? r.Payouts[0].Day : null;
        var ev = r.Taken.Where(t => t.Phase == "Evaluation").ToList();
        return new L21Outcome(start, r.EvalStatus, r.PassDay, cal, r.FundedStatus, firstPay, ev.Count, ev.Count(t => t.Kind != "V1"), Math.Round(r.MaxProfitEval, 2));
    }

    private async Task<L21Run> RunL21Core(CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var cf = LoadL21Config();
        var profile = PropFirmProfile.Load(ProfilePath);
        var (instrument, oldFee, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal feeOldSide = oldFee.CommissionPerSide + oldFee.ExchangeFeePerSide + oldFee.ClearingFeePerSide + oldFee.RoutingFeePerSide + oldFee.NfaFeePerSide + oldFee.OtherFeePerSide;
        decimal tick = instrument.TickSize, pv = instrument.PointValue, fee = cf.FeePerSideUsd;
        var src = List().FirstOrDefault(r => r.Standard)?.RunId ?? throw new InvalidOperationException("Kein V2-Standardlauf vorhanden.");
        var rows = Rows(src) ?? throw new InvalidOperationException("Signale des V2-Standardlaufs fehlen.");
        var sel = SelectRows("s1-ny-poc", rows);
        var all = Sessions("MNQ");
        var days = all.Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var runId = "l21-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", Inv);
        var dir = Path.Combine(L21Dir, runId); Directory.CreateDirectory(dir);
        var notes = new List<string>(); var checks = new List<L21Check>();

        // ---------------- Altprüfung V1 (RunSequential, ohne Tagessteuerung)
        var vs = all.OrderBy(s => s.W.StartUtc).Select(s => new V2SimSession(s.Bars, s.W.CloseOutUtc,
            sel.Where(r => r.Day == DayOf(s) && r.Session == s.W.Key).Select(Entry).ToList(), s.W.Key)).ToList();
        var byId = sel.ToDictionary(r => r.Id);
        var (oldT, _) = new OrderflowV2Simulator(tick, pv, feeOldSide, 1).RunSequential(vs, e => PrimaryExit(byId[e.Id].Strategy));
        var (newT, _) = new OrderflowV2Simulator(tick, pv, fee, 1).RunSequential(vs, e => PrimaryExit(byId[e.Id].Strategy));
        checks.Add(new("V1 alt: 1 MNQ, " + feeOldSide.ToString("0.00", Inv) + " USD/Seite, 1 Tick", "142 Trades / +3.880,74", $"{oldT.Count} Trades / {oldT.Sum(t => t.Net):N2}",
            oldT.Count == 142 && oldT.Sum(t => t.Net) == 3880.74m));
        decimal expect = 3880.74m - 142 * 2m * (fee - 0.39m);
        checks.Add(new("V1 nur Gebühr " + fee.ToString("0.00", Inv) + " USD/Seite", $"{expect:N2}", $"{newT.Count} Trades / {newT.Sum(t => t.Net):N2}",
            newT.Count == 142 && newT.Sum(t => t.Net) == expect));

        // ---------------- OIP je Session
        var oip = new List<(OipResult R, Sess S)>();
        foreach (var s in all) { ct.ThrowIfCancellationRequested(); oip.Add(DetectOip(s, tick)); }
        var priceBlocks = oip.Where(o => o.R.Price is null).GroupBy(o => Norm(o.R.PriceBlock)).ToDictionary(g => g.Key, g => g.Count());
        var deltaBlocks = oip.Where(o => o.R.Price is not null && o.R.Delta is null).GroupBy(o => Norm(o.R.DeltaBlock)).ToDictionary(g => g.Key, g => g.Count());
        int missingDeltaWithPrice = oip.Count(o => o.R.Price is not null && o.R.DeltaBlock == "Delta nicht verfügbar");
        checks.Add(new("Gleiche Datenbasis: Preis-Signal mit fehlendem Delta", "0", missingDeltaWithPrice.ToString(Inv), missingDeltaWithPrice == 0));

        // ---------------- Kandidaten je Slippage
        var gapDays = cf.DataGaps.Select(g => g.Day).Distinct().ToList();
        var inputs = new Dictionary<(string M, int Slip), (Dictionary<string, List<LtTrade>> By, Dictionary<string, decimal?> R)>();
        var candsBySlip = new Dictionary<int, Dictionary<string, List<LtTrade>>>();
        Dictionary<int, string> skips1 = new();
        foreach (var slip in cf.SlipTicks)
        {
            var (cands, sigs, skips) = L21Candidates(sel, all, oip, tick, pv, fee, slip);
            if (slip == 1) skips1 = skips;
            candsBySlip[slip] = cands;
            decimal buffer = 2m * fee + 2m * slip * tick * pv;
            foreach (var m in L21Models)
            {
                var inp = L21ModelInput(m, cands, sigs, days, pv, buffer, cf);
                inputs[(m.Key, slip)] = inp;
                File.WriteAllText(Path.Combine(dir, $"input.{m.Key}.{slip}.json"), JsonSerializer.Serialize(new { By = inp.ByDay, R = inp.DayR }, Json));
            }
        }
        // Parität: Tagessteuerung ohne Grenzen = RunSequential
        {
            var free = new LtControlRules(int.MaxValue, null, new Dictionary<string, decimal?>(), false, 0m);
            var (tk, _) = LtDayControl.Continuous(days, inputs[("M1", 1)].By, free);
            checks.Add(new("Einzelsimulation + Steuerung ohne Grenzen = Sequenzlauf (V1, 0,50, 1 Tick)", $"{newT.Count} / {newT.Sum(t => t.Net):N2}",
                $"{tk.Count} / {tk.Sum(t => t.Net1):N2}", tk.Count == newT.Count && tk.Sum(t => t.Net1) == newT.Sum(t => t.Net)));
        }
        var coverage = new Dictionary<string, int>
        {
            ["Sessions"] = all.Count, ["London"] = all.Count(s => s.W.Key == "London"), ["NewYork"] = all.Count(s => s.W.Key == "NewYork"),
            ["Aktivierungen"] = oip.Count(o => o.R.ActivationBar is not null), ["Pullback berührt"] = oip.Count(o => o.R.PullbackBar is not null),
            ["Signale ohne Delta (OIP-P)"] = oip.Count(o => o.R.Price is not null), ["Signale mit Delta (OIP-D)"] = oip.Count(o => o.R.Delta is not null),
            ["Trades OIP-P (1 Tick)"] = candsBySlip[1]["OIP-P"].Count, ["Trades OIP-D (1 Tick)"] = candsBySlip[1]["OIP-D"].Count,
            ["V1-Kandidaten (1 Tick)"] = candsBySlip[1]["V1"].Count, ["V1-Signale"] = sel.Count,
            ["mehrdeutig OIP-P"] = candsBySlip[1]["OIP-P"].Count(t => t.Ambiguous), ["mehrdeutig OIP-D"] = candsBySlip[1]["OIP-D"].Count(t => t.Ambiguous),
            ["mehrdeutig V1"] = candsBySlip[1]["V1"].Count(t => t.Ambiguous),
        };

        // ---------------- Startfenster (vor der Simulation festgelegt)
        var starts = cf.Horizons.ToDictionary(h => h, h => L21Starts(days, h, gapDays));
        var startsPerH = starts.ToDictionary(kv => kv.Key.ToString(Inv), kv => kv.Value.Count);
        startsPerH["21 (30-Tage-Starts)"] = starts[30].Count;

        // ---------------- Konten
        var aggs = new List<L21Agg>();
        var outcomes = new Dictionary<(string M, int Q, int Slip, string Mode, int H), List<(L21Outcome O, LtResult R)>>();
        foreach (var m in L21Models)
            foreach (var qty in cf.Contracts)
                foreach (var slip in cf.SlipTicks)
                    foreach (var mode in L21Modes)
                    {
                        if (mode != "OpenSure" && slip != 1) continue;
                        ct.ThrowIfCancellationRequested();
                        var (by, dayR) = inputs[(m.Key, slip)];
                        decimal cost = 2m * fee + 2m * slip * tick * pv;
                        var rules = new LtControlRules(cf.MaxEntriesPerDay, cf.DayLossR, dayR, true, cost);
                        var cfg = L21Cfg(Enum.Parse<LtOpenLoss>(mode), qty, cost, pv, slip, tick, rules);
                        foreach (var h in cf.Horizons.Append(-21))
                        {
                            int hh = Math.Abs(h);
                            var list = (h == -21 ? starts[30] : starts[h]).Select(i =>
                            {
                                var r = LucidTraderEngine.Run(profile, days, by, i, cfg, L21End(days, i, hh));
                                return (Outcome(r, days[i]), r);
                            }).ToList();
                            outcomes[(m.Key, qty, slip, mode, h)] = list;
                            var pass = list.Where(x => x.Item1.Eval == LucidTraderEngine.Passed).ToList();
                            var cals = pass.Select(x => (decimal)x.Item1.EvalCal!.Value).OrderBy(x => x).ToList();
                            aggs.Add(new L21Agg(m.Key, qty, slip, mode, h, list.Count, pass.Count, list.Count(x => x.Item1.Eval == LucidTraderEngine.Failed),
                                list.Count(x => x.Item1.Eval == LucidTraderEngine.Incomplete), list.Count(x => x.Item1.Funded == LucidTraderEngine.Failed),
                                list.Count(x => x.Item1.Funded == LucidTraderEngine.Incomplete), list.Count(x => x.Item1.FirstPayoutDay is not null),
                                cals.Count > 0 ? Median(cals) : null, list.Sum(x => x.r.Vetoes), list.Sum(x => x.r.GapOverruns), list.Count(x => x.r.Vetoes > 0)));
                        }
                    }
        int mainQ = cf.Contracts[0];
        foreach (var m in L21Models)
        {
            var l = outcomes[(m.Key, mainQ, 1, "OpenSure", cf.MainHorizon)];
            File.WriteAllText(Path.Combine(dir, $"outcomes.{m.Key}.json"), JsonSerializer.Serialize(l.Select(x => x.O), Json));
        }

        // ---------------- Übergänge je Start
        var trans = new List<L21Transition>();
        foreach (var (mk, bk) in new[] { ("M4", "M1"), ("M3", "M1"), ("M4", "M3"), ("M2", "M1") })
            foreach (var h in cf.Horizons.Append(-21))
            {
                var A = outcomes[(bk, mainQ, 1, "OpenSure", h)]; var B = outcomes[(mk, mainQ, 1, "OpenSure", h)];
                var np = new List<string>(); var pm = new List<string>(); var nl = new List<string>(); var lp = new List<string>(); int same = 0;
                var diffDays = new HashSet<string>();
                for (int k = 0; k < A.Count; k++)
                {
                    var a = A[k]; var b = B[k];
                    bool ap = a.O.Eval == LucidTraderEngine.Passed, bp = b.O.Eval == LucidTraderEngine.Passed, al = a.O.Eval == LucidTraderEngine.Failed, bl = b.O.Eval == LucidTraderEngine.Failed;
                    if (a.O.Eval == b.O.Eval) { same++; continue; }
                    if (bp && !ap) np.Add(a.O.Start);
                    if (ap && !bp) pm.Add(a.O.Start);
                    if (bl && !al) nl.Add(a.O.Start);
                    if (al && !bl) lp.Add(a.O.Start);
                    var ta = a.R.Taken.Where(t => t.Phase == "Evaluation").GroupBy(t => t.Day).ToDictionary(g => g.Key, g => string.Join(",", g.Select(t => t.Id)));
                    var tb = b.R.Taken.Where(t => t.Phase == "Evaluation").GroupBy(t => t.Day).ToDictionary(g => g.Key, g => string.Join(",", g.Select(t => t.Id)));
                    foreach (var d in ta.Keys.Union(tb.Keys)) if (ta.GetValueOrDefault(d) != tb.GetValueOrDefault(d)) diffDays.Add(d);
                }
                trans.Add(new L21Transition(mk, bk, h, A.Count, np.Count, pm.Count, nl.Count, lp.Count, same, diffDays.Count, np, pm, nl, lp));
            }

        // ---------------- Fortlaufende Strategie (1 MNQ, ohne Kontoregeln)
        var cont = new List<L21Cont>();
        var contTaken = new Dictionary<(string, int), List<LtTrade>>();
        foreach (var m in L21Models)
            foreach (var slip in cf.SlipTicks)
            {
                var (by, dayR) = inputs[(m.Key, slip)];
                var rules = new LtControlRules(cf.MaxEntriesPerDay, cf.DayLossR, dayR, false, 0m);
                var (tk, sk) = LtDayControl.Continuous(days, by, rules);
                contTaken[(m.Key, slip)] = tk;
                cont.Add(ContStats(m.Key, slip, tk, sk, by, days));
            }
        var added = new List<L21Added>();
        foreach (var mk in new[] { "M4", "M3" })
            foreach (var slip in cf.SlipTicks)
                added.Add(AddedValue(mk, "M1", slip, contTaken[(mk, slip)], contTaken[("M1", slip)], inputs[("M1", slip)].By, days));

        // ---------------- Nicht überlappende 21-Tage-Fenster
        var non = new List<L21Window>();
        {
            var st = starts[cf.MainHorizon]; DateTime next = DateTime.MinValue;
            foreach (var i in st)
            {
                if (D(days[i]) < next) continue;
                var end = D(days[i]).AddDays(cf.MainHorizon - 1);
                var ev = L21Models.ToDictionary(m => m.Key, m => outcomes[(m.Key, mainQ, 1, "OpenSure", cf.MainHorizon)].First(x => x.O.Start == days[i]).O.Eval);
                non.Add(new L21Window(days[i], end.ToString("yyyy-MM-dd", Inv), ev));
                next = end.AddDays(1);
            }
        }

        // ---------------- Entscheidung (vorab festgelegt)
        L21Agg Ag(string m, int h, int slip = 1, string mode = "OpenSure", int? q = null) => aggs.First(a => a.Model == m && a.H == h && a.Slip == slip && a.Mode == mode && a.Qty == (q ?? mainQ));
        var a1 = Ag("M1", cf.MainHorizon); var a4 = Ag("M4", cf.MainHorizon);
        var c1 = cont.First(c => c.Model == "M1" && c.Slip == 1); var c4 = cont.First(c => c.Model == "M4" && c.Slip == 1);
        var c1b = cont.First(c => c.Model == "M1" && c.Slip == 2); var c4b = cont.First(c => c.Model == "M4" && c.Slip == 2);
        var decision = new List<L21Criterion>
        {
            new("Mehr bestandene 21-Tage-Starts (M4 > M1)", $"{a4.Passed} vs {a1.Passed} von {a1.N}", a4.Passed > a1.Passed),
            new("Kein zusätzlich verlorenes Evaluationskonto bis Tag 21 (M4 ≤ M1)", $"{a4.Lost} vs {a1.Lost}", a4.Lost <= a1.Lost),
            new("Zusätzliches Netto > 0 bei 1 Tick (fortlaufend, 1 MNQ)", $"{c4.Net - c1.Net:N2}", c4.Net - c1.Net > 0),
            new("Zusätzliches Netto > 0 bei 2 Ticks", $"{c4b.Net - c1b.Net:N2}", c4b.Net - c1b.Net > 0),
            new("Max. Drawdown nicht höher (M4 ≤ M1, 1 Tick)", $"{c4.MaxDd:N2} vs {c1.MaxDd:N2}", c4.MaxDd <= c1.MaxDd),
        };
        bool go = decision.All(d => d.Ok);
        string verdict = go ? "weiter untersuchen" : "Ziel verfehlt";
        string vtext = go ? "Alle vorab festgelegten Kriterien erfüllt – nur weitere Untersuchung, keine Live-Freigabe."
            : "Nicht erfüllt: " + string.Join("; ", decision.Where(d => !d.Ok).Select(d => $"{d.Text} ({d.Value})"));

        // ---------------- Beispiele (hilfreich / schädlich) – entscheidender Ergänzungstrade
        var examples = new List<L21Example>();
        var t21 = trans.First(t => t.Model == "M4" && t.Base == "M1" && t.H == cf.MainHorizon);
        var o4 = outcomes[("M4", mainQ, 1, "OpenSure", cf.MainHorizon)];
        var allCands = candsBySlip[1].Values.SelectMany(x => x).GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
        void Ex(string kind, IEnumerable<string> list, string text)
        {
            foreach (var st in list)
            {
                var r = o4.First(x => x.O.Start == st).R;
                var supp = r.Taken.Where(t => t.Phase == "Evaluation" && t.Kind != "V1").ToList();
                var pick = kind == "hilfreich" ? supp.OrderByDescending(t => t.Net).FirstOrDefault() : supp.OrderBy(t => t.Net).FirstOrDefault();
                if (pick is null) continue;
                var c = allCands[pick.Id];
                examples.Add(new L21Example(kind, st, $"{text}; Ergänzungstrade {c.Day} {c.Session} {(c.Long ? "Long" : "Short")} {pick.Qty} MNQ {pick.Net:N2} USD", c.Day, c.Session, c.Id));
                return;
            }
        }
        Ex("hilfreich", t21.NewlyPassedStarts.Concat(t21.LossPreventedStarts), "M4 besteht/verliert nicht, M1 nicht");
        Ex("schädlich", t21.NewlyLostStarts.Concat(t21.PassMissedStarts), "M4 verliert bzw. verpasst das Bestehen, M1 nicht");
        // Ohne Kontoübergang bei Tag 21: bester und schlechtester Ergänzungstrade der fortlaufenden Strategie M4 (1 MNQ, 1 Tick)
        var supp4 = contTaken[("M4", 1)].Where(t => t.Kind != "V1").ToList();
        foreach (var (kind, pick) in new[] { ("hilfreich", supp4.MaxBy(t => t.Net1)), ("schädlich", supp4.MinBy(t => t.Net1)) })
            if (pick is not null && !examples.Any(e => e.Kind == kind))
                examples.Add(new L21Example(kind, pick.Day, $"kein Kontoübergang bei Tag {cf.MainHorizon}; {(kind == "hilfreich" ? "bester" : "schlechtester")} Ergänzungstrade M4: " +
                    $"{pick.Day} {pick.Session} {(pick.Long ? "Long" : "Short")} 1 MNQ {pick.Net1:N2} USD ({pick.ExitReason})", pick.Day, pick.Session, pick.Id));
        var t21m3 = trans.First(t => t.Model == "M3" && t.Base == "M1" && t.H == cf.MainHorizon);
        if (t21m3.NewlyPassedStarts.FirstOrDefault() is { } s3)
        {
            var r3 = outcomes[("M3", mainQ, 1, "OpenSure", cf.MainHorizon)].First(x => x.O.Start == s3);
            var best = r3.R.Taken.Where(t => t.Phase == "Evaluation" && t.Kind != "V1").MaxBy(t => t.Net);
            if (best is not null && allCands.TryGetValue(best.Id, out var c3))
                examples.Add(new L21Example("M3 hilfreich", s3, $"M3 (ohne Delta) besteht ab Start {s3} bis Tag {cf.MainHorizon}, M1 nicht; größter Ergänzungstrade {c3.Day} {c3.Session} {best.Qty} MNQ {best.Net:N2} USD",
                    c3.Day, c3.Session, c3.Id));
        }

        var sessRows = oip.Select(o =>
        {
            var r = o.R; var b = o.S.Bars;
            string? T(int? i) => i is { } k ? Iso(b[k].OpenTime) : null;
            string? skip = r.Price is not null && skips1.TryGetValue(500000 + oip.IndexOf(o), out var w) ? w : null;
            return new L21Session(r.Day, r.Session, Iso(o.S.W.StartUtc), r.RangeHigh, r.RangeLow, T(r.ActivationBar), r.Long, T(r.PullbackBar), T(r.ConfirmBar),
                r.Price is not null, r.PriceBlock, r.Delta is not null, r.DeltaBlock, skip);
        }).ToList();
        notes.Add($"{days.Count} Börsentage ({days[0]} – {days[^1]}), {all.Count} Sessions. Feste Startlisten je Horizont, ergebnisunabhängig; überlappende Fenster sind nicht unabhängig.");
        notes.Add($"Gebühr {fee.ToString("0.00", Inv)} USD/Seite aus config/propfirms/lucidflex-21d.json; Slippage 1 Tick (Haupt), 2/3 Ticks Stress. Größe {mainQ} MNQ (Haupt), 1 MNQ Kontrolle.");
        notes.Add("Modus „offen (sicher)“ = Hauptwert; Spanne der nicht dokumentierten Intrabar-Fälle: „nur realisiert“ bis „offen (höchstens)“.");
        notes.Add("Datenlücken (kein Start, dessen Fenster sie enthält): " + string.Join(", ", cf.DataGaps.Select(g => $"{g.Session} {g.Day}")) + ".");

        var run = new L21Run(runId, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), src, cf, profile, tick, pv, days.Count, days[0], days[^1], L21Models.ToList(), checks,
            startsPerH, coverage, priceBlocks, deltaBlocks, aggs, trans, cont, added, non, decision, verdict, vtext, examples, notes, sessRows, Math.Round(sw.Elapsed.TotalSeconds, 1));
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(run, Json));
        return run;
    }

    private static string Norm(string? s) => s is null ? "–" : s.StartsWith("Delta-Bedingung", StringComparison.Ordinal) ? "Delta-Bedingung nicht erfüllt" : s;

    private static L21Cont ContStats(string model, int slip, List<LtTrade> tk, List<(LtTrade T, string Code, string Reason)> sk, Dictionary<string, List<LtTrade>> by,
        List<string> days)
    {
        decimal eq = 0m, peak = 0m, dd = 0m; int streak = 0, maxStreak = 0;
        foreach (var t in tk.OrderBy(t => t.ExitUtc))
        {
            eq += t.Net1; peak = Math.Max(peak, eq); dd = Math.Max(dd, peak - eq);
            streak = t.Net1 < 0 ? streak + 1 : 0; maxStreak = Math.Max(maxStreak, streak);
        }
        var dayNet = tk.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.Sum(t => t.Net1));
        decimal gp = tk.Where(t => t.Net1 > 0).Sum(t => t.Net1), gl = -tk.Where(t => t.Net1 < 0).Sum(t => t.Net1);
        var best5 = dayNet.Values.OrderByDescending(x => x).Take(5).Where(x => x > 0).Sum();
        return new L21Cont(model, slip, tk.Count, tk.Count(t => t.Kind != "V1"), Math.Round(eq, 2), gl > 0 ? Math.Round(gp / gl, 2) : null,
            tk.Count > 0 ? Math.Round(100m * tk.Count(t => t.Net1 > 0) / tk.Count, 1) : 0m, Math.Round(dd, 2), maxStreak, dayNet.Count, dayNet.Count(x => x.Value > 0),
            dayNet.Count(x => x.Value < 0), days.Count(d => !by.ContainsKey(d)), Math.Round(tk.Where(t => t.Session == "London").Sum(t => t.Net1), 2),
            Math.Round(tk.Where(t => t.Session == "NewYork").Sum(t => t.Net1), 2), Math.Round(eq - best5, 2),
            tk.GroupBy(t => t.Day[..7]).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => Math.Round(g.Sum(t => t.Net1), 2)), tk.Count(t => t.Ambiguous),
            sk.GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.Count()));
    }

    private static L21Added AddedValue(string model, string bas, int slip, List<LtTrade> b, List<LtTrade> a, Dictionary<string, List<LtTrade>> v1By, List<string> days)
    {
        var aIds = a.Select(t => t.Id).ToHashSet(); var bIds = b.Select(t => t.Id).ToHashSet();
        var supp = b.Where(t => t.Kind != "V1").ToList();
        var displaced = a.Where(t => !bIds.Contains(t.Id)).ToList();
        var extraV1 = b.Where(t => t.Kind == "V1" && !aIds.Contains(t.Id)).ToList();
        var ad = a.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.ToList()); var bd = b.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.ToList());
        int eg = 0, er = 0, sh = 0; decimal egn = 0, ern = 0, shn = 0;
        foreach (var d in ad.Keys.Union(bd.Keys))
        {
            var la = ad.GetValueOrDefault(d) ?? new(); var lb = bd.GetValueOrDefault(d) ?? new();
            if (la.Select(t => t.Id).SequenceEqual(lb.Select(t => t.Id))) continue;
            decimal na = la.Sum(t => t.Net1), nb = lb.Sum(t => t.Net1);
            if (la.Count == 0 && nb > 0) { eg++; egn += nb; }
            else if (la.Count == 0) { er++; ern += nb; }
            else { sh++; shn += nb - na; }
        }
        var v1Free = days.Where(d => !v1By.ContainsKey(d)).ToHashSet();
        var freeSupp = supp.Where(t => v1Free.Contains(t.Day)).ToList();
        return new L21Added(model, bas, slip, Math.Round(b.Sum(t => t.Net1) - a.Sum(t => t.Net1), 2), supp.Count, Math.Round(supp.Sum(t => t.Net1), 2), displaced.Count,
            Math.Round(displaced.Sum(t => t.Net1), 2), extraV1.Count, Math.Round(extraV1.Sum(t => t.Net1), 2), eg, Math.Round(egn, 2), er, Math.Round(ern, 2), sh, Math.Round(shn, 2),
            v1Free.Count, freeSupp.Select(t => t.Day).Distinct().Count(), Math.Round(freeSupp.Sum(t => t.Net1), 2));
    }

    // ------------------------------------------------------------------ Leser
    public L21Run? GetL21(string id)
    {
        if (!ValidL21Id(id)) return null;
        var p = Path.Combine(L21Dir, id, "summary.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<L21Run>(File.ReadAllText(p), Json) : null;
    }

    public IReadOnlyList<L21RunSummary> ListL21()
    {
        if (!Directory.Exists(L21Dir)) return Array.Empty<L21RunSummary>();
        return Directory.GetDirectories(L21Dir, "l21-*").OrderByDescending(x => x).Select(d => GetL21(Path.GetFileName(d))).Where(r => r is not null)
            .Select(r => new L21RunSummary(r!.RunId, r.CreatedUtc, r.SourceRun, r.Verdict)).ToList();
    }

    public IReadOnlyList<L21Outcome>? L21Outcomes(string id, string model)
    {
        if (!ValidL21Id(id) || !L21Models.Any(m => m.Key == model)) return null;
        var p = Path.Combine(L21Dir, id, $"outcomes.{model}.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<List<L21Outcome>>(File.ReadAllText(p), Json) : null;
    }

    private sealed record L21Input(Dictionary<string, List<LtTrade>> By, Dictionary<string, decimal?> R);

    /// <summary>Ein Konto im Detail (Tage, Ereignisse, ausgeführte Trades) bis Tag h – aus gespeicherten Kandidaten neu gerechnet.</summary>
    public object? L21Account(string id, string model, string start, int qty, int slip, string mode, int h)
    {
        var run = GetL21(id);
        if (run is null || !L21Models.Any(m => m.Key == model) || !run.Config.SlipTicks.Contains(slip) || !run.Config.Contracts.Contains(qty) || !L21Modes.Contains(mode)
            || h is < 1 or > 60) return null;
        var p = Path.Combine(L21Dir, id, $"input.{model}.{slip}.json");
        if (!File.Exists(p)) return null;
        var inp = JsonSerializer.Deserialize<L21Input>(File.ReadAllText(p), Json)!;
        var days = Sessions("MNQ").Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        int i = days.IndexOf(start);
        if (i < 0) return null;
        decimal cost = 2m * run.Config.FeePerSideUsd + 2m * slip * run.TickSize * run.PointValue;
        var rules = new LtControlRules(run.Config.MaxEntriesPerDay, run.Config.DayLossR, inp.R, true, cost);
        var r = LucidTraderEngine.Run(run.Profile, days, inp.By, i, L21Cfg(Enum.Parse<LtOpenLoss>(mode), qty, cost, run.PointValue, slip, run.TickSize, rules, keep: true),
            L21End(days, i, h));
        var ids = r.Taken.Select(t => t.Id).ToHashSet();
        var trades = inp.By.Values.SelectMany(x => x).Where(t => ids.Contains(t.Id)).OrderBy(t => t.EntryUtc).ToList();
        var cut = D(start).AddDays(h - 1);
        var calendar = Enumerable.Range(0, h).Select(k => D(start).AddDays(k).ToString("yyyy-MM-dd", Inv)).ToList();
        return new { model, start, qty, slip, mode, h, cutoff = cut.ToString("yyyy-MM-dd", Inv), result = r, trades, calendar, dayR = calendar.ToDictionary(d => d, d => inp.R.GetValueOrDefault(d)) };
    }

    /// <summary>Replay einer Session: 1m mit Delta/VWAP, 5m, Eröffnungsrange, Aktivierung, Pullback, Bestätigung, Signale und Kandidaten-Trades.</summary>
    public object? L21Replay(string id, string day, string session)
    {
        var run = GetL21(id);
        if (run is null) return null;
        return ReplayCore(run.TickSize, day, session, new[] { Path.Combine(L21Dir, id, "input.M3.1.json"), Path.Combine(L21Dir, id, "input.M4.1.json") });
    }

    /// <summary>Gemeinsamer Replay-Aufbau (21 Tage, V3): Session-Daten plus Kandidaten aus den gespeicherten Eingabedateien.</summary>
    private object? ReplayCore(decimal tick, string day, string session, IEnumerable<string> inputFiles)
    {
        if (session is not ("London" or "NewYork")) return null;
        var all = Sessions("MNQ");
        var s = all.FirstOrDefault(x => DayOf(x) == day && x.W.Key == session);
        if (s is null) return null;
        var (r, _) = DetectOip(s, tick);
        var cands = new List<LtTrade>();
        foreach (var f in inputFiles)
            if (File.Exists(f)) cands.AddRange(JsonSerializer.Deserialize<L21Input>(File.ReadAllText(f), Json)!.By.GetValueOrDefault(day) ?? new());
        cands = cands.Where(t => t.Session == session).GroupBy(t => t.Id).Select(g => g.First()).OrderBy(t => t.EntryUtc).ToList();
        var b = s.Bars;
        var fives = new List<object>();
        for (var t5 = s.W.StartUtc; t5 < s.W.EndUtc; t5 = t5.AddMinutes(5))
        {
            var g = b.Where(x => x.OpenTime >= t5 && x.OpenTime < t5.AddMinutes(5)).ToList();
            if (g.Count == 0) continue;
            fives.Add(new { t = Iso(t5), close = Iso(t5.AddMinutes(5)), open = g[0].Open, high = g.Max(x => x.High), low = g.Min(x => x.Low), closePx = g[^1].Close, complete = g.Count == 5 });
        }
        string? T(int? i) => i is { } k ? Iso(b[k].OpenTime) : null;
        object? Sig(OipSignal? x) => x is null ? null : new { x.Long, decidedAt = Iso(x.DecidedAt), x.RefPrice, x.Stop };
        return new
        {
            day, session, startUtc = Iso(s.W.StartUtc), endUtc = Iso(s.W.EndUtc), closeOutUtc = Iso(s.W.CloseOutUtc), tick,
            rangeHigh = r.RangeHigh, rangeLow = r.RangeLow, rangeKnownAt = r.RangeKnownAt is { } rk ? Iso(rk) : null,
            activation = T(r.ActivationBar), activationClose = r.ActivationClose is { } ac ? Iso(ac) : null, r.Long, pullback = T(r.PullbackBar), confirm = T(r.ConfirmBar),
            price = Sig(r.Price), priceBlock = r.PriceBlock, delta = Sig(r.Delta), deltaBlock = r.DeltaBlock,
            bars = b.Select((x, i) => new { t = Iso(x.OpenTime), open = x.Open, high = x.High, low = x.Low, close = x.Close, delta = r.DeltaPerBar[i], vwap = r.Vwap[i] is { } v ? Math.Round(v, 2) : (decimal?)null }),
            fives,
            trades = cands.Select(t => new { t.Id, t.Kind, t.Long, entryUtc = Iso(t.EntryUtc), exitUtc = Iso(t.ExitUtc), t.Entry, t.Stop, t.Target, t.Exit, t.ExitReason, t.Net1, t.Ambiguous }),
        };
    }
}
