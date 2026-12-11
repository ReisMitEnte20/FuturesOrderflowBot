using System.Text.Json;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.DevDashboard.Services.Research;

// Eval60 (docs/LUCID_E60_REGISTER.md, config/propfirms/lucid-e60.json): dieselben LucidFlex-50K-Konten des gespeicherten Eval30-Laufs bis Tag 60 fortgeführt.
// Gleiche Kandidaten (aus dem Lauf geladen), gleiche Engine, gleiche Kontoregeln; kein neues Konto an Tag 31. Ein Konto wird nur so weit gerechnet, wie die Daten
// lückenlos reichen; danach „Daten fehlen“. Optional zusätzliche Modelle (neue Ideen) mit eigenen Kandidaten. Nur Simulation – keine Orders.

public sealed record E60ConfigFile(string Id, string FrozenAt, string Note, string SourceRun, string Product, int[] Stichtage, int Horizon, int[] SlipTicks, string Reference,
    int FundedObsDays, string TestFrom, Dictionary<string, int[]> Control30);
public sealed record E60Model(string Key, string Label, string Short, string[] Kinds, string Risk, int Contracts, decimal Budget, bool Extra = false);
/// <summary>Ein Konto (Start) bis Tag 60: Status je Stichtag, Stand an Tag 30, Ausgang, Beobachtungsgrenze, Funded.</summary>
public sealed record E60Acc(string Start, bool Fair60, string ObservedTo, string? ObsLimit, Dictionary<string, string> Status, string? PassDay, int? PassCal, string? LostDay,
    int? LostCal, string? BlockReason, decimal Profit30, decimal Best30, decimal Required30, decimal Gap30, int TradingDays30, decimal ProfitEnd, decimal BestEnd, int Trades,
    int TempLocks, string? DecisiveDay, string Funded, string? FirstPayoutDay, string? FundedEnd);
public sealed record E60Count(int N, int Passed, int Lost, int Blocked, int Open, int NoData);
public sealed record E60Row(string Model, int Slip, string View, int H, E60Count C);
public sealed record E60Transition(string Model, int Slip, string View, int Open30, int Passed, int Lost, int Blocked, int Open60, int NoData, int Passed3145, int Lost3145,
    int Blocked3145, int Open45, int NoData45, int Passed4660, int Lost4660, int Blocked4660, int NoData4660);
public sealed record E60Extra(string Model, int Slip, string View, int H, int AddPass, int LostPass, int AddLost, int AddBlocked, int DistinctDays, List<E30DayCount> TopDays,
    List<string> AddPassStarts, List<string> LostPassStarts);
public sealed record E60Funded(string Model, int Slip, int Passed60, int Observable, int Payout, int LostBefore, int Undecided, int NotObservable);
public sealed record E60Run(string RunId, string CreatedUtc, E60ConfigFile Config, string SourceRun, PropFirmProfile Profile, int Days, string FirstDay, string LastDay,
    string ObsLimitNote, int Starts30, int Fair60, List<E60Model> Models, List<L21Check> Checks, List<E60Row> Rows, List<E60Transition> Transitions, List<E60Extra> Extras,
    List<E60Funded> Funded, Dictionary<string, List<E60Acc>> Accounts, List<string> Sentences, List<string> Definitions, List<string> Notes, List<string> Limits, double Seconds,
    Dictionary<string, object>? Study = null);
public sealed record E60RunSummary(string RunId, string CreatedUtc, string SourceRun, string Headline);
public sealed record E60AccountView(string Model, string Label, int Slip, string Start, E60Acc Acc, IReadOnlyList<LtDay> Days, IReadOnlyList<LtTaken> Taken, string Day30, string Day60);

public sealed partial class OrderflowV2Service
{
    private string E60Dir => Path.Combine(Path.GetDirectoryName(_outDir)!, "lucid-eval60-runs");
    private static bool ValidE60Id(string id) => id.StartsWith("e60-", StringComparison.Ordinal) && id.All(c => char.IsLetterOrDigit(c) || c == '-');
    public static readonly string[] E60Views = { "alle", "fair60" };
    public const string SPassed = "bestanden", SLost = "verloren", SBlocked = "zuletzt risikoblockiert", SOpen = "offen", SNoData = "Daten fehlen";

    public static string E60Label(E30ModelDef m) => (m.Signal == "A" ? "NY-POC" : "NY-POC + Eröffnungs-Pullback") + " · " +
        (m.Risk == "R0" ? $"{m.Contracts} MNQ fest" : $"max. {m.Budget:0} USD Risiko je Trade");

    public async Task<E60Run> RunE60Async(CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein V2-/Lucid-Lauf.");
        try { return await Task.Run(() => RunE60Core(null, ct), ct); }
        finally { _one.Release(); }
    }

    private E60ConfigFile LoadE60Config() => JsonSerializer.Deserialize<E60ConfigFile>(File.ReadAllText(Path.Combine(RepoRoot, "config", "propfirms", "lucid-e60.json")), CfgJson)
        ?? throw new InvalidOperationException("Konfiguration lucid-e60.json leer.");

    /// <summary>Letztes lückenlos beobachtbares Datum ab einem Start: Tag vor der ersten Datenlücke nach dem Start, sonst letzter Datentag.</summary>
    public static (DateTime Limit, string? Why) E60ObsLimit(DateTime start, DateTime lastDay, IEnumerable<DateTime> gaps)
    {
        var g = gaps.Where(x => x > start).OrderBy(x => x).FirstOrDefault();
        if (g != default && g.AddDays(-1) < lastDay) return (g.AddDays(-1), $"Datenlücke {g:dd.MM.yyyy}");
        return (lastDay, $"Datenende {lastDay:dd.MM.yyyy}");
    }

    /// <summary>Status am Stichtag h (Kalendertage ab Start) aus dem durchgehenden Kontolauf.</summary>
    public static string E60StatusAt(DateTime start, int h, DateTime obsLimit, string? passDay, string? lostDay, bool blockedAt)
    {
        var cut = start.AddDays(h - 1);
        if (passDay is { } p && D(p) <= cut) return SPassed;
        if (lostDay is { } l && D(l) <= cut) return SLost;
        if (cut > obsLimit) return SNoData;
        return blockedAt ? SBlocked : SOpen;
    }

    private static E60Count E60CountOf(IEnumerable<E60Acc> l, int h)
    {
        var s = l.Select(a => a.Status[h.ToString(Inv)]).ToList();
        return new E60Count(s.Count, s.Count(x => x == SPassed), s.Count(x => x == SLost), s.Count(x => x == SBlocked), s.Count(x => x == SOpen), s.Count(x => x == SNoData));
    }

    internal E60Run RunE60Core((List<E60Model> Models, Dictionary<int, Dictionary<string, List<LtTrade>>> Cands, Dictionary<string, object> Study)? extra, CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var cf = LoadE60Config();
        var src = GetE30(cf.SourceRun) ?? throw new InvalidOperationException($"Gespeicherter Lauf {cf.SourceRun} fehlt.");
        var srcDir = Path.Combine(E30Dir, cf.SourceRun);
        var e30 = src.Config; var profile = src.Profiles[cf.Product];
        decimal tick = src.TickSize, pv = src.PointValue, fee = e30.FeePerSideUsd;
        decimal plannedCost = 2m * fee + 2m * e30.PlannedSlipTicks * tick * pv;
        var all = Sessions("MNQ");
        var days = all.Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var gapDays = e30.DataGaps.Select(g => g.Day).Distinct().ToList();
        var gaps = gapDays.Select(D).ToList();
        var lastD = D(days[^1]);
        var checks = new List<L21Check>(); var notes = new List<string>(); var limits = new List<string>();
        checks.Add(new("Gleiche Datenbasis wie der gespeicherte Lauf (Börsentage, erster/letzter Tag)", $"{src.Days} · {src.FirstDay} – {src.LastDay}",
            $"{days.Count} · {days[0]} – {days[^1]}", days.Count == src.Days && days[0] == src.FirstDay && days[^1] == src.LastDay));

        // ---------------- Kandidaten: aus dem gespeicherten Lauf (unverändert), plus optionale neue Modelle
        var cands = new Dictionary<int, Dictionary<string, List<LtTrade>>>();
        foreach (var slip in cf.SlipTicks)
        {
            cands[slip] = JsonSerializer.Deserialize<Dictionary<string, List<LtTrade>>>(File.ReadAllText(Path.Combine(srcDir, $"cands.{slip}.json")), Json)
                ?? throw new InvalidOperationException($"cands.{slip}.json fehlt im Quelllauf.");
            if (extra?.Cands.TryGetValue(slip, out var xc) == true) foreach (var (k, v) in xc) cands[slip][k] = v;
        }
        var models = e30.Models.Select(m => new E60Model(m.Key, E60Label(m), m.Key.Replace('-', '/'), E30Kinds(m), m.Risk, m.Contracts, m.Budget)).ToList();
        if (extra is { } ex) models.AddRange(ex.Models);

        // ---------------- Starts: dieselben 165 (30 Tage beobachtbar); fair60 = ergebnisunabhängige 60-Tage-Regel
        var starts = L21Starts(days, 30, gapDays);
        var startsSrc = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(Path.Combine(srcDir, "starts.json")), Json) ?? new();
        checks.Add(new("Dieselben Startdaten wie der gespeicherte Lauf", $"{startsSrc.Count}", $"{starts.Count} (identisch: {starts.Select(i => days[i]).SequenceEqual(startsSrc)})",
            starts.Select(i => days[i]).SequenceEqual(startsSrc)));
        var fair = L21Starts(days, cf.Horizon, gapDays).ToHashSet();

        // ---------------- Konten
        var ctx = new E60Ctx(profile, days, starts, fair, gaps, lastD, plannedCost, pv, tick, e30.MaxContracts, cf);
        var accounts = new Dictionary<string, List<E60Acc>>();
        var rows = new List<E60Row>(); var trans = new List<E60Transition>(); var fundedRows = new List<E60Funded>();
        foreach (var m in models)
            foreach (var slip in cf.SlipTicks)
            {
                ct.ThrowIfCancellationRequested();
                var list = E60Accounts(m, cands[slip], slip, ctx);
                string key = $"{m.Key}|{slip}";
                accounts[key] = list;
                foreach (var view in E60Views)
                {
                    var l = view == "alle" ? list : list.Where(a => a.Fair60).ToList();
                    foreach (var h in cf.Stichtage) rows.Add(new E60Row(m.Key, slip, view, h, E60CountOf(l, h)));
                    var o = l.Where(a => a.Status["30"] == SOpen).ToList();
                    string S(E60Acc a, int h) => a.Status[h.ToString(Inv)];
                    trans.Add(new E60Transition(m.Key, slip, view, o.Count, o.Count(a => S(a, 60) == SPassed), o.Count(a => S(a, 60) == SLost), o.Count(a => S(a, 60) == SBlocked),
                        o.Count(a => S(a, 60) == SOpen), o.Count(a => S(a, 60) == SNoData),
                        o.Count(a => S(a, 45) == SPassed), o.Count(a => S(a, 45) == SLost), o.Count(a => S(a, 45) == SBlocked), o.Count(a => S(a, 45) == SOpen), o.Count(a => S(a, 45) == SNoData),
                        o.Count(a => S(a, 45) != SPassed && S(a, 60) == SPassed), o.Count(a => S(a, 45) != SLost && S(a, 60) == SLost),
                        o.Count(a => S(a, 45) != SBlocked && S(a, 60) == SBlocked), o.Count(a => S(a, 45) != SNoData && S(a, 60) == SNoData)));
                }
                var p60 = list.Where(a => a.Status["60"] == SPassed).ToList();
                fundedRows.Add(new E60Funded(m.Key, slip, p60.Count, p60.Count(a => a.Funded != "nicht genug Daten"), p60.Count(a => a.Funded == "erste Auszahlung erreicht"),
                    p60.Count(a => a.Funded == "vorher verloren"), p60.Count(a => a.Funded == "unentschieden"), p60.Count(a => a.Funded == "nicht genug Daten")));
            }

        // ---------------- Kontrolle Tag 30 gegen den gespeicherten Lauf (je Start)
        foreach (var (mk, exp) in cf.Control30)
            foreach (var slip in cf.SlipTicks)
            {
                var c = rows.First(r => r.Model == mk && r.Slip == slip && r.View == "alle" && r.H == 30).C;
                var saved = JsonSerializer.Deserialize<List<E30Outcome>>(File.ReadAllText(Path.Combine(srcDir, $"outcomes.{cf.Product}.{mk}.{slip}.json")), Json) ?? new();
                var mine = accounts[$"{mk}|{slip}"];
                int diff = mine.Zip(saved).Count(z => z.First.Start != z.Second.Start || (z.First.Status["30"] == SPassed) != (z.Second.Eval == LucidTraderEngine.Passed)
                    || (z.First.Status["30"] == SPassed && z.First.PassDay != z.Second.PassDay) || (z.First.Status["30"] == SLost) != (z.Second.Eval == LucidTraderEngine.Failed));
                checks.Add(new($"Tag-30-Kontrolle {mk} ({slip} Tick): bestanden / offen / verloren / blockiert, je Start identisch mit dem gespeicherten Lauf",
                    $"{exp[0]} / {exp[1]} / {exp[2]} / {exp[3]} von 165, 0 Abweichungen", $"{c.Passed} / {c.Open} / {c.Lost} / {c.Blocked} von {c.N}, {diff} Abweichungen",
                    c.Passed == exp[0] && c.Open == exp[1] && c.Lost == exp[2] && c.Blocked == exp[3] && c.N == 165 && diff == 0));
            }

        // ---------------- Zusätzliche Pässe gegenüber der Referenz und ihre Markttage
        var extras = new List<E60Extra>();
        foreach (var m in models.Where(x => x.Key != cf.Reference))
            foreach (var slip in cf.SlipTicks)
                foreach (var view in E60Views)
                    foreach (var h in cf.Stichtage)
                    {
                        var a = accounts[$"{cf.Reference}|{slip}"].ToDictionary(x => x.Start);
                        var l = accounts[$"{m.Key}|{slip}"].Where(x => view == "alle" || x.Fair60).ToList();
                        string hk = h.ToString(Inv);
                        var add = l.Where(x => x.Status[hk] == SPassed && a[x.Start].Status[hk] != SPassed).ToList();
                        var lostP = l.Where(x => x.Status[hk] != SPassed && a[x.Start].Status[hk] == SPassed).ToList();
                        var top = Count(add.Select(x => x.DecisiveDay));
                        extras.Add(new E60Extra(m.Key, slip, view, h, add.Count, lostP.Count, l.Count(x => x.Status[hk] == SLost && a[x.Start].Status[hk] != SLost),
                            l.Count(x => x.Status[hk] == SBlocked && a[x.Start].Status[hk] != SBlocked), top.Count, top.Take(5).ToList(), add.Select(x => x.Start).ToList(),
                            lostP.Select(x => x.Start).ToList()));
                    }

        // ---------------- Sätze (B/R0 und A/R0, 1 Tick, alle Starts)
        string Line(string mk, int slip)
        {
            var t = trans.First(x => x.Model == mk && x.Slip == slip && x.View == "alle");
            return $"Von den {t.Open30} offenen Konten an Tag 30 bestanden bis Tag 60 nachträglich {t.Passed}; {t.Lost} gingen verloren; {t.Blocked} waren nach der vereinbarten Definition festgefahren (zuletzt risikoblockiert); {t.Open60} waren an Tag 60 weiter offen; bei {t.NoData} endete die verwertbare Beobachtung vorher.";
        }
        var sentences = new List<string> { "B/R0 (" + models.First(x => x.Key == "B-R0").Label + "): " + Line("B-R0", 1), "A/R0 (" + models.First(x => x.Key == "A-R0").Label + "): " + Line("A-R0", 1) };
        var definitions = new List<string>
        {
            "bestanden: Ziel 3.000 USD mit 40 % Consistency und ≥ 3 Handelstagen bis zum Stichtag erreicht (Lucid-Regel, Prüfung am Tagesende).",
            "verloren: Max Loss Limit (2.000 USD EOD-trailing) bis zum Stichtag verletzt.",
            "zuletzt risikoblockiert (bisher „festgefahren“): Konto am Stichtag weder bestanden noch verloren, und der letzte Kandidat bis zum Stichtag wurde vom Konto-Risiko gesperrt (Code WAITING_FOR_SETUP oder ACCOUNT_VETO). Nicht belegt, dass spätere kleinere Risiken unmöglich wären – kein endgültiges Aus.",
            "vorübergehend gesperrt: einzelnes Signal zu groß oder Tageslimit 1.200 USD (persönliche Konfiguration) erreicht, danach wieder gehandelt – bleibt „offen“.",
            "offen: am Stichtag lückenlos beobachtet und weiter handlungsfähig.",
            "Daten fehlen: Datenende oder Datenlücke vor dem Stichtag, bevor der Status entschieden war – weder offen noch Fehlschlag.",
        };
        int fair60 = starts.Count(fair.Contains);
        notes.Add($"Quelle: gespeicherter Lauf {cf.SourceRun} – Kandidaten (cands.1/2.json), Startliste und Kontoprofil {cf.Product} unverändert geladen.");
        notes.Add($"Perspektive „alle“: alle {starts.Count} ursprünglichen Starts, so weit beobachtbar. Perspektive „fair60“: nur die {fair60} Starts, deren 60-Tage-Fenster nach derselben ergebnisunabhängigen Regel lückenlos in den Daten liegt.");
        notes.Add("Ein Konto läuft ohne Neustart weiter; Entscheidungen nutzen nur Kerzen bis zum jeweiligen Zeitpunkt. Status an Tag 30 = gespeicherter 30-Tage-Lauf.");
        limits.Add($"Daten: {days.Count} Börsentage {days[0]} – {days[^1]}; Lücken {string.Join(", ", gapDays)}. Starts nach dem {lastD.AddDays(-59):dd.MM.} können Tag 60 nie erreichen; ab 19.11. fehlen NY-Daten.");
        limits.Add("Überlappende Startfenster teilen dieselben Markttage – das sind keine unabhängigen Versuche und keine persönliche Erfolgswahrscheinlichkeit.");
        limits.Add("Alle Sessions sind mehrfach verwendete Forschungshistorie (V1/OIP-P wurden darauf entworfen) – kein frischer Holdout.");

        var runId = "e60-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", Inv);
        var dir = Path.Combine(E60Dir, runId); Directory.CreateDirectory(dir);
        File.Copy(Path.Combine(RepoRoot, "config", "propfirms", "lucid-e60.json"), Path.Combine(dir, "config.frozen.json"));
        foreach (var slip in cf.SlipTicks) File.WriteAllText(Path.Combine(dir, $"cands.{slip}.json"), JsonSerializer.Serialize(cands[slip], Json));
        var run = new E60Run(runId, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), cf, cf.SourceRun, profile, days.Count, days[0], days[^1],
            $"Beobachtung je Konto bis zum Tag vor der nächsten Datenlücke bzw. bis {days[^1]}", starts.Count, fair60, models, checks, rows, trans, extras, fundedRows, accounts,
            sentences, definitions, notes, limits, Math.Round(sw.Elapsed.TotalSeconds, 1), extra?.Study);
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(run, Json));
        return run;
    }

    private sealed record E60Ctx(PropFirmProfile Profile, List<string> Days, List<int> Starts, HashSet<int> Fair, List<DateTime> Gaps, DateTime LastD,
        decimal PlannedCost, decimal Pv, decimal Tick, int MaxContracts, E60ConfigFile Cf);

    /// <summary>Alle Starts eines Modells bei einer Slippage: durchgehender Kontolauf bis zur Beobachtungsgrenze, Status je Stichtag, Stand Tag 30, Funded.</summary>
    private static List<E60Acc> E60Accounts(E60Model m, Dictionary<string, List<LtTrade>> c, int slip, E60Ctx x)
    {
        var (profile, days, starts, fair, gaps, lastD, plannedCost, pv, tick, maxC, cf) = (x.Profile, x.Days, x.Starts, x.Fair, x.Gaps, x.LastD, x.PlannedCost, x.Pv, x.Tick, x.MaxContracts, x.Cf);
        var md = new E30ModelDef(m.Key, m.Kinds.Contains("OIP-P") ? "B" : "A", m.Risk, m.Contracts, m.Budget);
        var by = m.Kinds.SelectMany(k => c.GetValueOrDefault(k) ?? new()).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
        var risk = E30Risk(md, plannedCost, maxC);
        var cSure = E30Cfg(LtOpenLoss.OpenSure, risk, plannedCost, pv, slip, tick);
        var list = new List<E60Acc>();
        foreach (var i in starts)
        {
            var st = D(days[i]);
            var (lim, why) = E60ObsLimit(st, lastD, gaps);
            var stop = st.AddDays(cf.Horizon - 1) < lim ? st.AddDays(cf.Horizon - 1) : lim;
            int end = i; while (end < days.Count && D(days[end]) <= stop) end++;
            var r = LucidTraderEngine.Run(profile, days, by, i, cSure, end);
            int end30 = L21End(days, i, 30);
            var r30 = LucidTraderEngine.Run(profile, days, by, i, cSure, end30);
            string? passDay = r.EvalStatus == LucidTraderEngine.Passed ? r.PassDay : null, lostDay = r.EvalStatus == LucidTraderEngine.Failed ? r.PassDay : null;
            var evSkips = r.Skips.Where(s => s.Phase == "Evaluation").ToList();
            var evTaken = r.Taken.Where(t => t.Phase == "Evaluation").ToList();
            bool BlockedAt(int h, out string? reason)
            {
                reason = null;
                var cut = st.AddDays(h - 1);
                var lastCand = by.Where(kv => D(kv.Key) >= st && D(kv.Key) <= cut && D(kv.Key) <= stop).SelectMany(kv => kv.Value).OrderBy(t => t.EntryUtc).LastOrDefault();
                if (lastCand is null) return false;
                var ls = evSkips.LastOrDefault(s => s.Id == lastCand.Id);
                if (ls is null || !RiskCodes.Contains(ls.Code)) return false;
                reason = $"{lastCand.Day}: {ls.Reason ?? ls.Code}";
                return true;
            }
            var status = new Dictionary<string, string>(); string? blockWhy = null;
            foreach (var h in cf.Stichtage)
            {
                bool b = BlockedAt(h, out var rw);
                status[h.ToString(Inv)] = E60StatusAt(st, h, lim, passDay, lostDay, b);
                if (b && h == cf.Horizon) blockWhy = rw;
            }
            // Stand an Tag 30 (identisch mit dem 30-Tage-Lauf)
            var t30 = r30.Taken.Where(t => t.Phase == "Evaluation").GroupBy(t => t.Day).Select(g => g.Sum(t => t.Net)).ToList();
            decimal best30 = t30.Count > 0 ? Math.Max(0m, t30.Max()) : 0m, profit30 = Math.Round(r30.EvalFinalBalance - profile.StartBalance, 2);
            decimal req30 = Math.Max(profile.ProfitTarget, best30 > 0 ? Math.Round(best30 / profile.EvalConsistencyPct, 2) : 0m);
            var tEnd = evTaken.GroupBy(t => t.Day).Select(g => (Day: g.Key, Net: g.Sum(t => t.Net))).ToList();
            var bestEnd = tEnd.OrderByDescending(x => x.Net).ThenBy(x => x.Day).FirstOrDefault();
            int tempLocks = r.Taken.Count == 0 ? 0 : evSkips.Count(s => RiskCodes.Contains(s.Code) && evTaken.Any(t => string.CompareOrdinal(t.Day, s.Day) > 0)) + r.DllHitsEval;
            // Funded: nur für Pässe bis Tag 60, feste Beobachtung auf späteren, lückenlosen Daten
            string funded = "–"; string? firstPay = null, fEndDay = null;
            if (passDay is not null)
            {
                int fs = days.IndexOf(passDay) + 1;
                var fEnd = fs < days.Count ? D(days[fs]).AddDays(cf.FundedObsDays - 1) : DateTime.MaxValue;
                bool obs = fs < days.Count && fEnd <= lastD && !gaps.Any(g => g > D(passDay) && g <= fEnd);
                if (!obs) funded = "nicht genug Daten";
                else
                {
                    var rf = LucidTraderEngine.Run(profile, days, by, i, cSure, L21End(days, fs, cf.FundedObsDays));
                    fEndDay = rf.FundedEnd;
                    if (rf.Payouts.Count > 0) { funded = "erste Auszahlung erreicht"; firstPay = rf.Payouts[0].Day; }
                    else funded = rf.FundedStatus == LucidTraderEngine.Failed ? "vorher verloren" : "unentschieden";
                }
            }
            int? Cal(string? d) => d is null ? null : (D(d) - st).Days + 1;
            list.Add(new E60Acc(days[i], fair.Contains(i), days[Math.Max(i, end - 1)], stop < st.AddDays(cf.Horizon - 1) ? why : null, status, passDay, Cal(passDay), lostDay,
                Cal(lostDay), blockWhy, profit30, best30, req30, GapToPass(profit30, best30, profile.ProfitTarget, profile.EvalConsistencyPct), r30.EvalTradingDays,
                Math.Round(r.EvalFinalBalance - profile.StartBalance, 2), Math.Round(Math.Max(0m, bestEnd.Net), 2), evTaken.Count, tempLocks, bestEnd.Day, funded, firstPay, fEndDay));
        }
        return list;
    }

    public E60Run? GetE60(string id)
    {
        if (!ValidE60Id(id)) return null;
        var p = Path.Combine(E60Dir, id, "summary.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<E60Run>(File.ReadAllText(p), Json) : null;
    }

    public IReadOnlyList<E60RunSummary> ListE60() => !Directory.Exists(E60Dir) ? Array.Empty<E60RunSummary>()
        : Directory.GetDirectories(E60Dir).Select(d => GetE60(Path.GetFileName(d))).Where(r => r is not null)
            .Select(r => new E60RunSummary(r!.RunId, r.CreatedUtc, r.SourceRun, r.Sentences.FirstOrDefault() ?? "")).OrderByDescending(x => x.CreatedUtc, StringComparer.Ordinal).ToList();

    /// <summary>Ein echter Kontoverlauf (Tageszeilen mit Kontostand, bestem Tag, Verlustgrenze, Status) aus den gespeicherten Kandidaten des Laufs.</summary>
    public E60AccountView? E60Account(string id, string model, int slip, string start)
    {
        var run = GetE60(id);
        if (run is null || !run.Accounts.TryGetValue($"{model}|{slip}", out var accs) || accs.FirstOrDefault(a => a.Start == start) is not { } acc) return null;
        var m = run.Models.First(x => x.Key == model);
        var cands = JsonSerializer.Deserialize<Dictionary<string, List<LtTrade>>>(File.ReadAllText(Path.Combine(E60Dir, id, $"cands.{slip}.json")), Json)!;
        var src = GetE30(run.SourceRun)!;
        var all = Sessions("MNQ");
        var days = all.Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        int i = days.IndexOf(start); if (i < 0) return null;
        var e30 = src.Config; decimal plannedCost = 2m * e30.FeePerSideUsd + 2m * e30.PlannedSlipTicks * src.TickSize * src.PointValue;
        var by = m.Kinds.SelectMany(k => cands[k]).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
        var md = new E30ModelDef(m.Key, m.Kinds.Contains("OIP-P") ? "B" : "A", m.Risk, m.Contracts, m.Budget);
        var cfg = E30Cfg(LtOpenLoss.OpenSure, E30Risk(md, plannedCost, e30.MaxContracts), plannedCost, src.PointValue, slip, src.TickSize, keep: true);
        int end = i; while (end < days.Count && string.CompareOrdinal(days[end], acc.ObservedTo) <= 0) end++;
        var r = LucidTraderEngine.Run(run.Profile, days, by, i, cfg, end);
        var st = D(start);
        return new E60AccountView(model, m.Label, slip, start, acc, (r.Days ?? Array.Empty<LtDay>()).Where(d => d.Phase == "Evaluation").ToList(),
            r.Taken.Where(t => t.Phase == "Evaluation").ToList(), st.AddDays(29).ToString("yyyy-MM-dd", Inv), st.AddDays(59).ToString("yyyy-MM-dd", Inv));
    }
}
