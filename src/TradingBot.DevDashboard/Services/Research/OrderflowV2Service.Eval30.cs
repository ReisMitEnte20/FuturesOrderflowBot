using System.Globalization;
using System.Text.Json;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.DevDashboard.Services.Research;

// Eval30 (docs/LUCID_EVAL30_FREEZE.md): sechs vorab festgelegte Kombinationen (Signal A = NY POC V1, B = V1 + OIP-P; Risiko R0 = 3 MNQ fest,
// R1/R2 = 300/450 USD geplantes Risiko je Trade) auf identischen 30-Kalendertage-Startfenstern, LucidFlex 50K (primär) und LucidPro 50K (separat).
// Wiederverwendet: Kandidaten/OIP (21-Tage-Studie), feste Startfenster, LucidTraderEngine. Nur Simulation – keine Orders.

public sealed record E30ModelDef(string Key, string Signal, string Risk, int Contracts, decimal Budget);
public sealed record E30ConfigFile(string Id, string FrozenAt, string Note, decimal FeePerSideUsd, string FeeSource, decimal OldFeePerSideUsd, int PlannedSlipTicks,
    int[] SlipTicks, int Horizon, int[] Milestones, int MaxContracts, int FundedObsDays, List<string> Profiles, List<E30ModelDef> Models, List<L21Gap> DataGaps);
public sealed record E30Outcome(string Start, string Eval, string EvalBest, string EvalWorst, string? PassDay, int? PassCal, bool Blocked, string? BlockReason, decimal Net,
    decimal MaxDd, int DllDays, int Trades, int Supplement, int MaxQty, int RiskSkips, bool ConsistencyPending, string? DecisiveDay, decimal DecisiveNet, string Funded,
    string? FirstPayoutDay, string? LostDay = null);
public sealed record E30Row(string Product, string Model, int Slip, int N, Dictionary<string, int> PassBy, int Lost, int OpenTradable, int Blocked, decimal? MedianPassCal,
    decimal NetMedian, decimal MaxDdMedian, decimal MaxDdMax, int DllDays, int StartsWithDll, int TargetNoConsistency, int Uncertain, int PassBest, int PassWorst,
    int LostBest, int LostWorst, int Trades, int MaxQty, decimal? MedianQty, int RiskSkips, Dictionary<string, int> SkipCodes, int FundedObservable, int PayoutReached,
    int FundedLostBefore, int FundedOpen, int FundedNotObserved, string? ExamplePass, string? ExampleFail, string? ExampleFailKind, List<E30DayCount> PassDays,
    List<E30DayCount> LostDays, List<E30DayCount> PassMonths);
public sealed record E30DayCount(string Day, int Count);
public sealed record E30Pair(string Product, string Model, int Slip, int N, int AddPass, int LostToPass, int PassToLost, int OpenToLost, int StillOpen, int PassToOpen,
    int LostToOpen, int SamePass, int SameLost, int AddLost, int AddBlocked, int AddUnable, List<string> AddPassStarts, List<string> AddLostStarts, List<E30DayCount> TopDays,
    int DistinctDecisiveDays, decimal TopShare, List<E30DayCount> AddLostDays);
public sealed record E30Answer(string Product, string? Candidate, string Model, int AddPass1, int AddLost1, int AddUnable1, int AddPass2, int AddLost2, int AddUnable2,
    string Driver, string Text, string Conflict);
public sealed record E30Run(string RunId, string CreatedUtc, string SourceRun, E30ConfigFile Config, Dictionary<string, PropFirmProfile> Profiles, decimal TickSize,
    decimal PointValue, int Days, string FirstDay, string LastDay, int PossibleStarts, int Observable, Dictionary<string, int> Excluded, List<L21Check> Checks,
    List<string> Limitations, Dictionary<string, int> Coverage, List<E30Row> Rows, List<E30Pair> Pairs, List<E30Answer> Answers, List<string> Notes, double Seconds);
public sealed record E30RunSummary(string RunId, string CreatedUtc, string Headline);

public sealed partial class OrderflowV2Service
{
    public const string E30Doc = "docs/LUCID_EVAL30_FREEZE.md";
    public static readonly string[] E30Products = { "Flex", "Pro" };
    private string E30Dir => Path.Combine(Path.GetDirectoryName(_outDir)!, "lucid-eval30-runs");
    private string E30ConfigPath => Path.Combine(RepoRoot, "config", "propfirms", "lucid-eval30.json");
    private static bool ValidE30Id(string id) => id.StartsWith("e30-", StringComparison.Ordinal) && id.All(c => char.IsLetterOrDigit(c) || c == '-');
    private static readonly HashSet<string> RiskCodes = new() { "WAITING_FOR_SETUP", "ACCOUNT_VETO" };

    public async Task<E30Run> RunE30Async(CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein V2-/Lucid-Lauf.");
        try { return await Task.Run(() => RunE30Core(ct), ct); }
        finally { _one.Release(); }
    }

    private E30ConfigFile LoadE30Config()
    {
        if (!File.Exists(E30ConfigPath)) throw new InvalidOperationException("Konfiguration fehlt: config/propfirms/lucid-eval30.json");
        return JsonSerializer.Deserialize<E30ConfigFile>(File.ReadAllText(E30ConfigPath), CfgJson) ?? throw new InvalidOperationException("Konfiguration leer.");
    }

    /// <summary>Günstigster Intrabar-Fall: Stop und Ziel in derselben Minute → Ziel zuerst (Limit genau am Ziel).</summary>
    public static LtTrade TargetFirst(LtTrade t, decimal pv) => !t.Ambiguous || t.Target is not { } tg ? t
        : t with { Exit = tg, ExitReason = "Target (Ziel zuerst angenommen)", Net1 = (t.Long ? 1m : -1m) * (tg - t.Entry) * pv - t.Fees1 };

    /// <summary>Risikomodell der Kombination: R0 = feste Kontraktzahl; R1/R2 = Budget je Trade aus der Stopweite zum Entscheidungszeitpunkt, Puffer strikt, max. Kontrakte.</summary>
    public static LtRisk E30Risk(E30ModelDef m, decimal plannedCost, int maxContracts) => m.Risk == "R0"
        ? new LtRisk("R0", m.Contracts, CostPerContract: plannedCost, MaxContracts: maxContracts)
        : new LtRisk("R1", 0, Budget: m.Budget, MaxContracts: maxContracts, CostPerContract: plannedCost, MinLiqBuffer: 0m, SizeOnDecision: true);

    private static LtConfig E30Cfg(LtOpenLoss mode, LtRisk risk, decimal plannedCost, decimal pv, int slip, decimal tick, bool keep = false) =>
        new(mode, risk, "C0", StopWhenPassed: true, Payout: "P0", PointValue: pv, KeepDetail: keep, SlipCost1: 2m * slip * tick * pv,
            Control: new LtControlRules(int.MaxValue, null, new Dictionary<string, decimal?>(), true, plannedCost, SupplementOnlyBeforeV1: true));

    private static string[] E30Kinds(E30ModelDef m) => m.Signal == "A" ? new[] { "V1" } : new[] { "V1", "OIP-P" };

    private static Dictionary<string, List<LtTrade>> E30By(Dictionary<string, List<LtTrade>> cands, E30ModelDef m, Func<LtTrade, LtTrade>? map = null) =>
        E30Kinds(m).SelectMany(k => cands[k]).Select(t => map is null ? t : map(t)).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));

    private async Task<E30Run> RunE30Core(CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var cf = LoadE30Config();
        var profiles = cf.Profiles.Select(f => PropFirmProfile.Load(Path.Combine(RepoRoot, "config", "propfirms", f))).ToDictionary(p => p.Product);
        var (instrument, oldFee, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal feeOldSide = oldFee.CommissionPerSide + oldFee.ExchangeFeePerSide + oldFee.ClearingFeePerSide + oldFee.RoutingFeePerSide + oldFee.NfaFeePerSide + oldFee.OtherFeePerSide;
        decimal tick = instrument.TickSize, pv = instrument.PointValue, fee = cf.FeePerSideUsd;
        decimal plannedCost = 2m * fee + 2m * cf.PlannedSlipTicks * tick * pv;
        var src = List().FirstOrDefault(r => r.Standard)?.RunId ?? throw new InvalidOperationException("Kein V2-Standardlauf vorhanden.");
        var rows0 = Rows(src) ?? throw new InvalidOperationException("Signale des V2-Standardlaufs fehlen.");
        var sel = SelectRows("s1-ny-poc", rows0);
        var all = Sessions("MNQ");
        var days = all.Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var runId = "e30-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", Inv);
        var dir = Path.Combine(E30Dir, runId); Directory.CreateDirectory(dir);
        File.Copy(E30ConfigPath, Path.Combine(dir, "config.frozen.json"));
        var checks = new List<L21Check>(); var notes = new List<string>(); var limits = new List<string>();

        // ---------------- Kontrolle: Originallauf V1 (RunSequential, ohne Konto)
        var vs = all.OrderBy(s => s.W.StartUtc).Select(s => new V2SimSession(s.Bars, s.W.CloseOutUtc,
            sel.Where(r => r.Day == DayOf(s) && r.Session == s.W.Key).Select(Entry).ToList(), s.W.Key)).ToList();
        var byId = sel.ToDictionary(r => r.Id);
        var (oldT, _) = new OrderflowV2Simulator(tick, pv, feeOldSide, 1).RunSequential(vs, e => PrimaryExit(byId[e.Id].Strategy));
        var (newT, _) = new OrderflowV2Simulator(tick, pv, fee, 1).RunSequential(vs, e => PrimaryExit(byId[e.Id].Strategy));
        checks.Add(new("V1 Originallauf: 1 MNQ, " + feeOldSide.ToString("0.00", Inv) + " USD/Seite, 1 Tick, ohne Konto", "142 Trades / +3.880,74",
            $"{oldT.Count} Trades / {oldT.Sum(t => t.Net):N2}", oldT.Count == 142 && oldT.Sum(t => t.Net) == 3880.74m));
        decimal expect = 3880.74m - 142 * 2m * (fee - 0.39m);
        checks.Add(new("Nur Gebühr " + fee.ToString("0.00", Inv) + " statt 0,39 USD/Seite (142 × 2 × 0,11 = 31,24)", $"{expect:N2}",
            $"{newT.Count} Trades / {newT.Sum(t => t.Net):N2}", newT.Count == 142 && newT.Sum(t => t.Net) == expect));

        // ---------------- Kandidaten (OIP-P unverändert aus der 21-Tage-Studie)
        var oip = new List<(OipResult R, Sess S)>();
        foreach (var s in all) { ct.ThrowIfCancellationRequested(); oip.Add(DetectOip(s, tick)); }
        var cands = new Dictionary<int, Dictionary<string, List<LtTrade>>>();
        foreach (var slip in cf.SlipTicks)
        {
            var (c, _, _) = L21Candidates(sel, all, oip, tick, pv, fee, slip);
            cands[slip] = c;
            File.WriteAllText(Path.Combine(dir, $"cands.{slip}.json"), JsonSerializer.Serialize(new Dictionary<string, List<LtTrade>> { ["V1"] = c["V1"], ["OIP-P"] = c["OIP-P"] }, Json));
        }
        {
            var free = new LtControlRules(int.MaxValue, null, new Dictionary<string, decimal?>(), false, 0m);
            var byA = cands[1]["V1"].GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
            var (tk, _) = LtDayControl.Continuous(days, byA, free);
            checks.Add(new("Einzelsimulation + eine Position = Sequenzlauf (V1, 0,50, 1 Tick)", $"{newT.Count} / {newT.Sum(t => t.Net):N2}",
                $"{tk.Count} / {tk.Sum(t => t.Net1):N2}", tk.Count == newT.Count && tk.Sum(t => t.Net1) == newT.Sum(t => t.Net)));
            checks.Add(new("3 MNQ fortlaufend ohne Kontoregeln (Referenz für die Kontorechnung)", $"{3 * expect:N2}", $"{3 * tk.Sum(t => t.Net1):N2}", 3 * tk.Sum(t => t.Net1) == 3 * expect));
        }

        // ---------------- Startfenster (ergebnisunabhängig, für alle Läufe identisch)
        var gapDays = cf.DataGaps.Select(g => g.Day).Distinct().ToList();
        var starts = L21Starts(days, cf.Horizon, gapDays);
        var lastD = D(days[^1]);
        int endCut = days.Count(d => D(d).AddDays(cf.Horizon - 1) > lastD);
        var excluded = new Dictionary<string, int>
        {
            ["Datenende vor Tag " + cf.Horizon] = endCut,
            ["Datenlücke im Fenster"] = days.Count - endCut - starts.Count,
        };
        File.WriteAllText(Path.Combine(dir, "starts.json"), JsonSerializer.Serialize(starts.Select(i => days[i]), Json));

        // ---------------- Einschränkungen
        var nyDays = all.Where(s => s.W.Key == "NewYork").Select(DayOf).ToHashSet();
        static DateTime PrevWeekday(DateTime d) { var p = d.AddDays(-1); while (p.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) p = p.AddDays(-1); return p; }
        var noProfile = days.Where(d => !nyDays.Contains(PrevWeekday(D(d)).ToString("yyyy-MM-dd", Inv))).ToList();
        limits.Add($"Fehlendes NY-Vortagsprofil (kein V1-Level, kein Rückgriff auf ältere Tage): {noProfile.Count} von {days.Count} Börsentagen – " + string.Join(", ", noProfile) + ".");
        limits.Add("Datenlücken (fehlende Aufzeichnung ≠ kein Signal; Fenster damit nicht beobachtbar): " + string.Join(", ", cf.DataGaps.Select(g => $"{g.Session} {g.Day}")) + ".");
        foreach (var slip in cf.SlipTicks)
            limits.Add($"Unklare Minuten ({slip} Tick): Stop und Ziel in derselben 1m-Kerze bei V1 {cands[slip]["V1"].Count(t => t.Ambiguous)} von {cands[slip]["V1"].Count}, " +
                $"OIP-P {cands[slip]["OIP-P"].Count(t => t.Ambiguous)} von {cands[slip]["OIP-P"].Count} – Hauptwert Stop zuerst, Spanne mit Ziel zuerst.");
        var oipGap = oip.Where(o => o.R.Price is null && o.R.PriceBlock is { } b && (b.Contains("Datenlücke") || b.Contains("nicht verfügbar") || b.Contains("unvollständig")))
            .GroupBy(o => o.R.PriceBlock!).ToDictionary(g => g.Key, g => g.Count());
        if (oipGap.Count > 0) limits.Add("OIP-P wegen Daten gesperrt (Sessions): " + string.Join(" · ", oipGap.Select(kv => $"{kv.Key} {kv.Value}")) + ".");
        limits.Add($"Nicht vollständig beobachtbare Starts: {excluded.Sum(kv => kv.Value)} von {days.Count} (" + string.Join(", ", excluded.Select(kv => $"{kv.Key} {kv.Value}")) + ").");
        limits.Add("Alle 448 Sessions sind Entwicklungsdaten (V1 wurde darauf entworfen) – kein Holdout, kein Einkommensversprechen.");

        var coverage = new Dictionary<string, int>
        {
            ["Sessions"] = all.Count, ["Börsentage"] = days.Count, ["V1-Kandidaten (1 Tick)"] = cands[1]["V1"].Count, ["OIP-P-Kandidaten (1 Tick)"] = cands[1]["OIP-P"].Count,
            ["Tage mit V1-Kandidat"] = cands[1]["V1"].Select(t => t.Day).Distinct().Count(),
            ["Tage nur mit OIP-P-Kandidat"] = cands[1]["OIP-P"].Select(t => t.Day).Distinct().Count(d => !cands[1]["V1"].Any(v => v.Day == d)),
        };

        // ---------------- Konten
        var outcomes = new Dictionary<(string P, string M, int S), List<E30Outcome>>();
        var rows = new List<E30Row>();
        foreach (var (prod, profile) in profiles)
            foreach (var m in cf.Models)
                foreach (var slip in cf.SlipTicks)
                {
                    ct.ThrowIfCancellationRequested();
                    var by = E30By(cands[slip], m); var byAlt = E30By(cands[slip], m, t => TargetFirst(t, pv));
                    var risk = E30Risk(m, plannedCost, cf.MaxContracts);
                    var cSure = E30Cfg(LtOpenLoss.OpenSure, risk, plannedCost, pv, slip, tick);
                    var cBest = E30Cfg(LtOpenLoss.Realized, risk, plannedCost, pv, slip, tick);
                    var cWorst = E30Cfg(LtOpenLoss.OpenMax, risk, plannedCost, pv, slip, tick);
                    var byIdC = by.Values.SelectMany(x => x).ToDictionary(t => t.Id);
                    var list = new List<E30Outcome>(); var qtys = new List<decimal>(); var codes = new Dictionary<string, int>();
                    foreach (var i in starts)
                    {
                        int end = L21End(days, i, cf.Horizon);
                        var r = LucidTraderEngine.Run(profile, days, by, i, cSure, end);
                        var rb = LucidTraderEngine.Run(profile, days, byAlt, i, cBest, end);
                        var rw = LucidTraderEngine.Run(profile, days, by, i, cWorst, end);
                        var evTaken = r.Taken.Where(t => t.Phase == "Evaluation").ToList();
                        var evSkips = r.Skips.Where(t => t.Phase == "Evaluation").ToList();
                        foreach (var sk in evSkips) codes[sk.Code] = codes.GetValueOrDefault(sk.Code) + 1;
                        qtys.AddRange(evTaken.Select(t => (decimal)t.Qty));
                        bool blocked = false; string? blockWhy = null;
                        if (r.EvalStatus == LucidTraderEngine.Incomplete)
                        {
                            var lastCand = Enumerable.Range(i, end - i).SelectMany(k => by.GetValueOrDefault(days[k]) ?? new()).OrderBy(t => t.EntryUtc).LastOrDefault();
                            if (lastCand is not null && evSkips.LastOrDefault(s => s.Id == lastCand.Id) is { } ls && RiskCodes.Contains(ls.Code))
                            { blocked = true; blockWhy = $"{lastCand.Day}: {ls.Reason ?? ls.Code}"; }
                        }
                        var dayNet = evTaken.GroupBy(t => t.Day).Select(g => (Day: g.Key, Net: g.Sum(t => t.Net))).OrderByDescending(x => x.Net).ThenBy(x => x.Day).FirstOrDefault();
                        int? cal = r.PassDay is { } pd && r.EvalStatus == LucidTraderEngine.Passed ? (D(pd) - D(days[i])).Days + 1 : null;
                        // Funded: nur spätere Daten, festes Beobachtungsfenster
                        string funded = "–"; string? firstPay = null;
                        if (r.EvalStatus == LucidTraderEngine.Passed)
                        {
                            int fs = days.IndexOf(r.PassDay!) + 1;
                            var fEnd = fs < days.Count ? D(days[fs]).AddDays(cf.FundedObsDays - 1) : DateTime.MaxValue;
                            bool obs = fs < days.Count && fEnd <= lastD && !gapDays.Select(D).Any(g => g > D(r.PassDay!) && g <= fEnd);
                            if (!obs) funded = "nicht lang genug beobachtet";
                            else
                            {
                                var rf = LucidTraderEngine.Run(profile, days, by, i, cSure, L21End(days, fs, cf.FundedObsDays));
                                if (rf.Payouts.Count > 0) { funded = "Auszahlung erreicht"; firstPay = rf.Payouts[0].Day; }
                                else funded = rf.FundedStatus == LucidTraderEngine.Failed ? "vorher verloren" : "noch offen";
                            }
                        }
                        list.Add(new E30Outcome(days[i], r.EvalStatus, rb.EvalStatus, rw.EvalStatus, cal is null ? null : r.PassDay, cal, blocked, blockWhy,
                            Math.Round(r.EvalFinalBalance - profile.StartBalance, 2), Math.Round(r.MaxDdEval, 2), r.DllHitsEval, evTaken.Count, evTaken.Count(t => t.Kind != "V1"),
                            evTaken.Count > 0 ? evTaken.Max(t => t.Qty) : 0, evSkips.Count(s => RiskCodes.Contains(s.Code)), r.ConsistencyBlocked, dayNet.Day,
                            Math.Round(dayNet.Net, 2), funded, firstPay, r.EvalStatus == LucidTraderEngine.Failed ? r.PassDay : null));
                    }
                    outcomes[(prod, m.Key, slip)] = list;
                    File.WriteAllText(Path.Combine(dir, $"outcomes.{prod}.{m.Key}.{slip}.json"), JsonSerializer.Serialize(list, Json));
                    rows.Add(E30Agg(prod, m.Key, slip, list, cf.Milestones, qtys, codes));
                }

        // ---------------- Paarung gegen A/R0 (gleiches Produkt, gleiche Slippage)
        var pairs = new List<E30Pair>();
        foreach (var prod in profiles.Keys)
            foreach (var m in cf.Models.Where(x => x.Key != "A-R0"))
                foreach (var slip in cf.SlipTicks)
                    pairs.Add(E30PairOf(prod, m.Key, slip, outcomes[(prod, "A-R0", slip)], outcomes[(prod, m.Key, slip)]));

        // ---------------- Vorab festgelegte Auswahl (Freeze Abschnitt 6) und Antwortsatz
        var answers = profiles.Keys.Select(prod => E30AnswerFor(prod, cf, rows, pairs)).ToList();

        notes.Add($"{days.Count} Börsentage ({days[0]} – {days[^1]}), {all.Count} Sessions; {starts.Count} vollständig beobachtbare 30-Kalendertage-Starts, identisch für alle 24 Läufe.");
        notes.Add($"Gebühr {fee.ToString("0.00", Inv)} USD/Seite; Größenwahl mit geplanten {cf.PlannedSlipTicks} Tick Slippage (Risiko je Kontrakt = Stopweite ab Signalkurs + {plannedCost.ToString("0.00", Inv)} USD Kosten); Stress {string.Join("/", cf.SlipTicks)} Ticks nur in den Fills.");
        notes.Add("Hauptwert „offen (sicher)“, Stop zuerst; Spanne: günstigster Fall (nur realisiert, Ziel zuerst) bis ungünstigster (Extrem der Ausstiegskerze). Unsichere Fenster werden nicht als sicherer Pass gezählt.");
        notes.Add($"Funded: neues Konto ab dem nächsten Börsentag, {cf.FundedObsDays} Kalendertage Beobachtung, nur spätere Daten; Fenster über das Datenende oder mit Lücke = „nicht lang genug beobachtet“.");

        var run = new E30Run(runId, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), src, cf, profiles, tick, pv, days.Count, days[0], days[^1], days.Count, starts.Count,
            excluded, checks, limits, coverage, rows, pairs, answers, notes, Math.Round(sw.Elapsed.TotalSeconds, 1));
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(run, Json));
        return run;
    }

    private static E30Row E30Agg(string prod, string model, int slip, List<E30Outcome> l, int[] miles, List<decimal> qtys, Dictionary<string, int> codes)
    {
        var pass = l.Where(x => x.Eval == LucidTraderEngine.Passed).ToList();
        var passBy = miles.ToDictionary(h => h.ToString(Inv), h => pass.Count(x => x.PassCal <= h));
        var cals = pass.Select(x => (decimal)x.PassCal!.Value).ToList();
        var dds = l.Select(x => x.MaxDd).ToList();
        string? exPass = pass.FirstOrDefault()?.Start;
        var fail = l.FirstOrDefault(x => x.Eval == LucidTraderEngine.Failed) ?? l.FirstOrDefault(x => x.Blocked);
        return new E30Row(prod, model, slip, l.Count, passBy, l.Count(x => x.Eval == LucidTraderEngine.Failed), l.Count(x => x.Eval == LucidTraderEngine.Incomplete && !x.Blocked),
            l.Count(x => x.Blocked), cals.Count > 0 ? Median(cals) : null, Median(l.Select(x => x.Net).ToList()) ?? 0m, Median(dds) ?? 0m, dds.Count > 0 ? dds.Max() : 0m,
            l.Sum(x => x.DllDays), l.Count(x => x.DllDays > 0), l.Count(x => x.ConsistencyPending), l.Count(x => x.EvalBest != x.EvalWorst),
            l.Count(x => x.EvalBest == LucidTraderEngine.Passed), l.Count(x => x.EvalWorst == LucidTraderEngine.Passed),
            l.Count(x => x.EvalBest == LucidTraderEngine.Failed), l.Count(x => x.EvalWorst == LucidTraderEngine.Failed),
            l.Sum(x => x.Trades), qtys.Count > 0 ? (int)qtys.Max() : 0, qtys.Count > 0 ? Median(qtys) : null, l.Sum(x => x.RiskSkips), codes,
            pass.Count(x => x.Funded != "nicht lang genug beobachtet"), pass.Count(x => x.Funded == "Auszahlung erreicht"), pass.Count(x => x.Funded == "vorher verloren"),
            pass.Count(x => x.Funded == "noch offen"), pass.Count(x => x.Funded == "nicht lang genug beobachtet"), exPass, fail?.Start,
            fail is null ? null : fail.Eval == LucidTraderEngine.Failed ? "verloren" : "blockiert",
            Count(pass.Select(x => x.DecisiveDay)), Count(l.Where(x => x.Eval == LucidTraderEngine.Failed).Select(x => x.LostDay)),
            Count(pass.Select(x => x.PassDay?[..7])));
    }

    private static List<E30DayCount> Count(IEnumerable<string?> xs) =>
        xs.Where(x => x is not null).GroupBy(x => x!).Select(g => new E30DayCount(g.Key, g.Count())).OrderByDescending(x => x.Count).ThenBy(x => x.Day).ToList();

    public static E30Pair E30PairOf(string prod, string model, int slip, List<E30Outcome> a, List<E30Outcome> b)
    {
        const string P = LucidTraderEngine.Passed, L = LucidTraderEngine.Failed;
        int addPass = 0, lostToPass = 0, passToLost = 0, openToLost = 0, stillOpen = 0, passToOpen = 0, lostToOpen = 0, samePass = 0, sameLost = 0, addLost = 0, addBlocked = 0, addUnable = 0;
        var addPassStarts = new List<string>(); var addLostStarts = new List<string>(); var decisive = new List<string>();
        for (int k = 0; k < a.Count; k++)
        {
            var x = a[k]; var y = b[k];
            if (x.Start != y.Start) throw new InvalidOperationException("Startlisten weichen ab.");
            bool xp = x.Eval == P, yp = y.Eval == P, xl = x.Eval == L, yl = y.Eval == L;
            if (yp && !xp) { addPass++; addPassStarts.Add(y.Start); if (y.DecisiveDay is { } dd) decisive.Add(dd); if (xl) lostToPass++; }
            else if (xp && yp) samePass++;
            else if (xp && yl) passToLost++;
            else if (xp) passToOpen++;
            else if (xl && yl) sameLost++;
            else if (xl) lostToOpen++;
            else if (yl) openToLost++;
            else stillOpen++;
            if (yl && !xl) { addLost++; addLostStarts.Add(y.Start); }
            if (y.Blocked && !x.Blocked) addBlocked++;
            if ((yl || y.Blocked) && !(xl || x.Blocked)) addUnable++;
        }
        var top = decisive.GroupBy(d => d).Select(g => new E30DayCount(g.Key, g.Count())).OrderByDescending(x => x.Count).ThenBy(x => x.Day).ToList();
        decimal share = addPass > 0 ? Math.Round((decimal)top.Take(3).Sum(x => x.Count) / addPass, 3) : 0m;
        return new E30Pair(prod, model, slip, a.Count, addPass, lostToPass, passToLost, openToLost, stillOpen, passToOpen, lostToOpen, samePass, sameLost, addLost, addBlocked, addUnable,
            addPassStarts, addLostStarts, top.Take(5).ToList(), top.Count, share,
            Count(b.Where((y, k) => y.Eval == L && a[k].Eval != L).Select(y => y.LostDay)));
    }

    private static readonly string[] RiskOrder = { "R0", "R1", "R2" };

    private static E30Answer E30AnswerFor(string prod, E30ConfigFile cf, List<E30Row> rows, List<E30Pair> pairs)
    {
        int s1 = cf.SlipTicks[0], s2 = cf.SlipTicks.Length > 1 ? cf.SlipTicks[1] : cf.SlipTicks[0];
        E30Row R(string m, int s) => rows.First(r => r.Product == prod && r.Model == m && r.Slip == s);
        E30Pair? Pp(string m, int s) => pairs.FirstOrDefault(p => p.Product == prod && p.Model == m && p.Slip == s);
        int Unable(string m, int s) => R(m, s).Lost + R(m, s).Blocked;
        var others = cf.Models.Where(m => m.Key != "A-R0").ToList();
        var ok = others.Where(m => R(m.Key, s1).PassBy["30"] > R("A-R0", s1).PassBy["30"] && Unable(m.Key, s1) <= Unable("A-R0", s1) && Unable(m.Key, s2) <= Unable("A-R0", s2))
            .OrderByDescending(m => R(m.Key, s1).PassBy["30"]).ThenBy(m => Array.IndexOf(RiskOrder, m.Risk)).ThenBy(m => m.Signal).ToList();
        var cand = ok.FirstOrDefault();
        // Ohne Kandidat: die Kombination mit den meisten Pässen zeigen (Zielkonflikt), nicht zum Sieger erklären
        var show = cand ?? others.OrderByDescending(m => R(m.Key, s1).PassBy["30"]).ThenBy(m => Array.IndexOf(RiskOrder, m.Risk)).ThenBy(m => m.Signal).First();
        var p1 = Pp(show.Key, s1)!; var p2 = Pp(show.Key, s2)!;
        // Treiber: Signal-Effekt (B-R0 gegen A-R0) gegen Größen-Effekt (A-Rx gegen A-R0); Ballung auf wenigen Markttagen hat Vorrang
        int sig = show.Signal == "B" ? Pp("B-R0", s1)!.AddPass : 0;
        int size = show.Risk != "R0" ? Pp($"A-{show.Risk}", s1)!.AddPass : 0;
        string driver = p1.AddPass >= 3 && p1.TopShare >= 0.5m ? "einzelnen Markttagen"
            : sig == 0 && size == 0 ? "–" : sig >= size ? "mehr Signaltagen" : "Größenwahl";
        string name = $"{show.Signal}/{show.Risk}";
        string text = $"Gegen V1 mit 3 MNQ brachte {name} auf identischen 30-Tage-Fenstern {p1.AddPass} zusätzliche Pässe und {p1.AddLost} zusätzliche Kontoverluste " +
            $"({p1.AddUnable} zusätzlich verloren oder blockiert). Bei {s2} Ticks Slippage waren es {p2.AddPass} und {p2.AddLost} ({p2.AddUnable}). " +
            $"Der größte Teil des Unterschieds kam von {driver}.";
        string conflict = cand is not null ? $"Kandidat für weitere Beobachtung: {name} (vorab festgelegte Regel erfüllt)."
            : $"Keine Kombination besteht häufiger ohne zusätzliche verlorene oder blockierte Fenster. Meiste Pässe: {name} mit {R(show.Key, s1).PassBy["30"]} gegen {R("A-R0", s1).PassBy["30"]}, " +
              $"dafür verloren/blockiert {Unable(show.Key, s1)} gegen {Unable("A-R0", s1)} ({s1} Tick) bzw. {Unable(show.Key, s2)} gegen {Unable("A-R0", s2)} ({s2} Ticks). Kein Kandidat.";
        return new E30Answer(prod, cand is null ? null : name, show.Key, p1.AddPass, p1.AddLost, p1.AddUnable, p2.AddPass, p2.AddLost, p2.AddUnable, driver, text, conflict);
    }

    // ------------------------------------------------------------------ Leser
    public E30Run? GetE30(string id)
    {
        if (!ValidE30Id(id)) return null;
        var p = Path.Combine(E30Dir, id, "summary.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<E30Run>(File.ReadAllText(p), Json) : null;
    }

    public IReadOnlyList<E30RunSummary> ListE30()
    {
        if (!Directory.Exists(E30Dir)) return Array.Empty<E30RunSummary>();
        return Directory.GetDirectories(E30Dir, "e30-*").OrderByDescending(x => x).Select(d => GetE30(Path.GetFileName(d))).Where(r => r is not null)
            .Select(r => new E30RunSummary(r!.RunId, r.CreatedUtc, r.Answers.FirstOrDefault(a => a.Product == "Flex")?.Candidate is { } c ? $"Kandidat {c}" : "kein Kandidat")).ToList();
    }

    public IReadOnlyList<E30Outcome>? E30Outcomes(string id, string product, string model, int slip)
    {
        if (!ValidE30Id(id) || !E30Products.Contains(product) || model.Any(c => !(char.IsLetterOrDigit(c) || c == '-'))) return null;
        var p = Path.Combine(E30Dir, id, $"outcomes.{product}.{model}.{slip}.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<List<E30Outcome>>(File.ReadAllText(p), Json) : null;
    }

    /// <summary>Ein Konto im Detail bis Tag 30 (Kalender, Ereignisse, Trades) – aus den gespeicherten Kandidaten neu gerechnet, Form wie der 21-Tage-Bericht.</summary>
    public object? E30Account(string id, string product, string model, string start, int slip, string mode)
    {
        var run = GetE30(id);
        if (run is null || !run.Profiles.TryGetValue(product, out var profile) || run.Config.Models.FirstOrDefault(m => m.Key == model) is not { } m
            || !run.Config.SlipTicks.Contains(slip) || !L21Modes.Contains(mode)) return null;
        var p = Path.Combine(E30Dir, id, $"cands.{slip}.json");
        if (!File.Exists(p)) return null;
        var cands = JsonSerializer.Deserialize<Dictionary<string, List<LtTrade>>>(File.ReadAllText(p), Json)!;
        var days = Sessions("MNQ").Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        int i = days.IndexOf(start);
        if (i < 0) return null;
        decimal plannedCost = 2m * run.Config.FeePerSideUsd + 2m * run.Config.PlannedSlipTicks * run.TickSize * run.PointValue;
        var by = E30By(cands, m);
        var cfg = E30Cfg(Enum.Parse<LtOpenLoss>(mode), E30Risk(m, plannedCost, run.Config.MaxContracts), plannedCost, run.PointValue, slip, run.TickSize, keep: true);
        int h = run.Config.Horizon;
        var full = LucidTraderEngine.Run(profile, days, by, i, cfg, L21End(days, i, h));
        // Kalender zeigt nur die Evaluation (Funded wird getrennt mit späteren Daten beurteilt)
        var r = full with
        {
            Days = full.Days?.Where(d => d.Phase == "Evaluation").ToList(), Events = full.Events?.Where(e => e.Phase == "Evaluation").ToList(),
            Taken = full.Taken.Where(t => t.Phase == "Evaluation").ToList(), Skips = full.Skips.Where(t => t.Phase == "Evaluation").ToList(),
        };
        var ids = r.Taken.Select(t => t.Id).ToHashSet();
        var trades = by.Values.SelectMany(x => x).Where(t => ids.Contains(t.Id)).OrderBy(t => t.EntryUtc).ToList();
        var calendar = Enumerable.Range(0, h).Select(k => D(start).AddDays(k).ToString("yyyy-MM-dd", Inv)).ToList();
        return new
        {
            model, product, start, qty = 0, slip, mode, h, cutoff = D(start).AddDays(h - 1).ToString("yyyy-MM-dd", Inv), result = r, trades, calendar,
            dayR = calendar.ToDictionary(d => d, _ => (decimal?)null),
        };
    }
}
