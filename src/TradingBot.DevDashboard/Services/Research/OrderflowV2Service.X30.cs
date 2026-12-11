using System.Text.Json;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.DevDashboard.Services.Research;

// Variantenstudie X30 (docs/LUCID_X30_REGISTER.md, config/propfirms/lucid-x30.json): Signal A/B × Ausstieg E0–E2 × Größe × eigener Tagesstopp = 120 Varianten,
// Auswahl nur auf Entwicklungsfenstern (bis 31.07.), Bericht einmal auf Prüfungsfenstern (ab 01.08.) gegen A/R0, B/R0, B/R2. Nur Simulation – keine Orders.

public sealed record XSize(string Key, string Risk, int Contracts = 0, decimal Budget = 0m);
public sealed record X30ConfigFile(string Id, string FrozenAt, string Note, string[] Signals, string[] Exits, List<XSize> Sizes, int[] DayStops, int[] SlipTicks, int StressSlip,
    int[] Horizons, string DevEndsBy, string TestStartsFrom, int ScoreHorizon, decimal LostWeight, decimal BlockedWeight, int MaxContracts, int FundedObsDays);
public sealed record XVariant(string Key, string Signal, string Exit, string Size, int DayStop, string Label);
public sealed record XRow(string Key, string Label, int Slip, int H, string Part, int N, int Passed, int Lost, int Blocked, int Open, decimal WorstDay, decimal NetMedian,
    decimal? MedianPassCal, int Trades, int DayStopSkips, int FundedObservable, int Payout, int FundedLost, int Uncertain);
public sealed record XScore(string Key, string Label, decimal Score, decimal Passed, decimal Lost, decimal Blocked, decimal WorstDay);
public sealed record X30Run(string RunId, string CreatedUtc, X30ConfigFile Config, int Variants, List<L21Check> Checks, List<string> Notes, List<string> Limits, int DevStarts30,
    int TestStarts30, List<XRow> Rows, List<XScore> Scores, string Selected, List<XRow> Final, List<L21Criterion> Criteria, bool Candidate, string Verdict, List<string> Sentences,
    List<string> DayStopExample, double Seconds);
public sealed record X30RunSummary(string RunId, string CreatedUtc, string Verdict, string Selected);

public sealed partial class OrderflowV2Service
{
    private string X30Dir => Path.Combine(Path.GetDirectoryName(_outDir)!, "lucid-x30-runs");
    private static bool ValidX30Id(string id) => id.StartsWith("x30-", StringComparison.Ordinal) && id.All(c => char.IsLetterOrDigit(c) || c == '-');

    public async Task<X30Run> RunX30Async(CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein V2-/Lucid-Lauf.");
        try { return await Task.Run(() => RunX30Core(ct), ct); }
        finally { _one.Release(); }
    }

    public static string XLabel(XVariant v, X30ConfigFile cf)
    {
        var sz = cf.Sizes.First(s => s.Key == v.Size);
        string sig = v.Signal == "A" ? "V1" : "V1 + OIP-P";
        string ex = v.Exit switch { "E0" => "Ziel 2R", "E1" => "Trailing ab +1R", _ => "2R max. 30 min" };
        string size = sz.Risk == "R0" ? $"{sz.Contracts} MNQ fest" : $"≤ {sz.Budget:0} USD Risiko/Trade";
        return $"{sig} · {ex} · {size} · " + (v.DayStop == 0 ? "ohne eigenen Tagesstopp" : $"Tagesstopp {v.DayStop} USD");
    }

    public static LtRisk XRisk(XSize sz, int dayStop, decimal plannedCost, int maxContracts) => sz.Risk == "R0"
        ? new LtRisk("R0", sz.Contracts, CostPerContract: plannedCost, MaxContracts: maxContracts, SizeOnDecision: true, DayStopUsd: dayStop > 0 ? dayStop : null)
        : new LtRisk("R1", 0, Budget: sz.Budget, MaxContracts: maxContracts, CostPerContract: plannedCost, MinLiqBuffer: 0m, SizeOnDecision: true, DayStopUsd: dayStop > 0 ? dayStop : null);

    /// <summary>V1/OIP-P-Kandidaten mit anderem Ausstieg (gleiche Einstiege, gleiche Fills; nur der Ausstieg ändert sich).</summary>
    private Dictionary<string, List<LtTrade>> XCands(List<OfV2Row> sel, List<Sess> all, List<(OipResult R, Sess S)> oip, decimal tick, decimal pv, decimal fee, int slip, V2Exit? ex)
    {
        if (ex is null) { var (c0, _, _) = L21Candidates(sel, all, oip, tick, pv, fee, slip); return new() { ["V1"] = c0["V1"], ["OIP-P"] = c0["OIP-P"] }; }
        var sim = new OrderflowV2Simulator(tick, pv, fee, slip);
        var bySess = all.ToDictionary(s => (DayOf(s), s.W.Key));
        var c = new Dictionary<string, List<LtTrade>> { ["V1"] = new(), ["OIP-P"] = new() };
        foreach (var r in sel)
        {
            var e = Entry(r);
            if (!bySess.TryGetValue((r.Day, r.Session), out var s)) continue;
            var ix = OrderflowV2Simulator.Index(s.Bars);
            var t = sim.Simulate(s.Bars, ix.TryGetValue(e.DecidedAt, out var k) ? k : -1, s.W.CloseOutUtc, e, ex.Value, 1, out _);
            if (t is not null) c["V1"].Add(ToLt(t, r.Day, r.Session, "V1", r.RefPrice, r.Stop));
        }
        for (int q = 0; q < oip.Count; q++)
        {
            var (res, s) = oip[q];
            if (res.Price is not { } sig) continue;
            var e = new V2SimEntry(500000 + q, sig.Long, sig.Stop, null, sig.DecidedAt, sig.RefPrice, res.Day, false, "OIP");
            var ix = OrderflowV2Simulator.Index(s.Bars);
            var t = sim.Simulate(s.Bars, ix.TryGetValue(e.DecidedAt, out var k) ? k : -1, s.W.CloseOutUtc, e, ex.Value, 1, out _);
            if (t is not null) c["OIP-P"].Add(ToLt(t, res.Day, res.Session, "OIP-P", sig.RefPrice, sig.Stop));
        }
        return c;
    }

    /// <summary>Kontofenster (Hauptwert offen-sicher) mit größtem Tagesverlust (Summe der Trades des Tages) und Zahl der Tagesstopp-Sperren.</summary>
    private static (List<E30Outcome> O, List<decimal> Worst, int Stops) XAccounts(PropFirmProfile profile, List<string> days, Dictionary<string, List<LtTrade>> by, List<int> starts,
        int h, LtRisk risk, decimal plannedCost, decimal pv, int slip, decimal tick, List<string> gapDays, int fundedObs)
    {
        var cSure = E30Cfg(LtOpenLoss.OpenSure, risk, plannedCost, pv, slip, tick);
        var lastD = D(days[^1]); var gaps = gapDays.Select(D).ToList();
        var list = new List<E30Outcome>(); var worst = new List<decimal>(); int stops = 0;
        foreach (var i in starts)
        {
            int end = L21End(days, i, h);
            var r = LucidTraderEngine.Run(profile, days, by, i, cSure, end);
            var evTaken = r.Taken.Where(t => t.Phase == "Evaluation").ToList();
            var evSkips = r.Skips.Where(t => t.Phase == "Evaluation").ToList();
            stops += evSkips.Count(s => s.Code == "PERSONAL_DAY_STOP");
            bool blocked = false; string? why = null;
            if (r.EvalStatus == LucidTraderEngine.Incomplete)
            {
                var lastCand = Enumerable.Range(i, end - i).SelectMany(k => by.GetValueOrDefault(days[k]) ?? new()).OrderBy(t => t.EntryUtc).LastOrDefault();
                if (lastCand is not null && evSkips.LastOrDefault(s => s.Id == lastCand.Id) is { } ls && RiskCodes.Contains(ls.Code)) { blocked = true; why = $"{lastCand.Day}: {ls.Reason ?? ls.Code}"; }
            }
            var dayNets = evTaken.GroupBy(t => t.Day).Select(g => (Day: g.Key, Net: g.Sum(t => t.Net))).ToList();
            worst.Add(dayNets.Count > 0 ? Math.Min(0m, dayNets.Min(x => x.Net)) : 0m);
            var best = dayNets.OrderByDescending(x => x.Net).ThenBy(x => x.Day).FirstOrDefault();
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
            list.Add(new E30Outcome(days[i], r.EvalStatus, r.EvalStatus, r.EvalStatus, cal is null ? null : r.PassDay, cal, blocked, why,
                Math.Round(r.EvalFinalBalance - profile.StartBalance, 2), Math.Round(r.MaxDdEval, 2), r.DllHitsEval, evTaken.Count, evTaken.Count(t => t.Kind != "V1"),
                evTaken.Count > 0 ? evTaken.Max(t => t.Qty) : 0, evSkips.Count(s => RiskCodes.Contains(s.Code)), r.ConsistencyBlocked, best.Day, Math.Round(best.Net, 2),
                funded, firstPay, r.EvalStatus == LucidTraderEngine.Failed ? r.PassDay : null));
        }
        return (list, worst, stops);
    }

    private static XRow XRowOf(string key, string label, int slip, int h, string part, List<E30Outcome> o, List<decimal> worst, int stops)
    {
        var pass = o.Where(x => x.Eval == LucidTraderEngine.Passed).ToList();
        return new XRow(key, label, slip, h, part, o.Count, pass.Count, o.Count(x => x.Eval == LucidTraderEngine.Failed), o.Count(x => x.Blocked),
            o.Count(x => x.Eval == LucidTraderEngine.Incomplete && !x.Blocked), worst.Count > 0 ? worst.Min() : 0m, Median(o.Select(x => x.Net).ToList()) ?? 0m,
            pass.Count > 0 ? Median(pass.Select(x => (decimal)x.PassCal!.Value).ToList()) : null, o.Sum(x => x.Trades), stops,
            pass.Count(x => x.Funded != "nicht lang genug beobachtet"), pass.Count(x => x.Funded == "Auszahlung erreicht"), pass.Count(x => x.Funded == "vorher verloren"),
            o.Count(x => x.EvalBest != x.EvalWorst));
    }

    private async Task<X30Run> RunX30Core(CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var path = Path.Combine(RepoRoot, "config", "propfirms", "lucid-x30.json");
        var cf = JsonSerializer.Deserialize<X30ConfigFile>(File.ReadAllText(path), CfgJson) ?? throw new InvalidOperationException("Konfiguration leer.");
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
        var runId = "x30-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", Inv);
        var dir = Path.Combine(X30Dir, runId); Directory.CreateDirectory(dir);
        File.Copy(path, Path.Combine(dir, "config.frozen.json"));
        var reg = Path.Combine(RepoRoot, "docs", "LUCID_X30_REGISTER.md");
        if (File.Exists(reg)) File.Copy(reg, Path.Combine(dir, "register.frozen.md"));
        var checks = new List<L21Check>(); var notes = new List<string>(); var limits = new List<string>();

        var oip = all.Select(s => DetectOip(s, tick)).ToList();
        V2Exit? ExOf(string e) => e switch { "E0" => null, "E1" => V2Exit.Trail, _ => V2Exit.R2T30 };
        var slips = cf.SlipTicks.Append(cf.StressSlip).Distinct().ToArray();
        var cands = new Dictionary<(string E, int S), Dictionary<string, List<LtTrade>>>();
        foreach (var e in cf.Exits) foreach (var s in slips) cands[(e, s)] = XCands(sel, all, oip, tick, pv, fee, s, ExOf(e));
        Dictionary<string, List<LtTrade>> By(string sig, string e, int s) => (sig == "A" ? new[] { "V1" } : new[] { "V1", "OIP-P" })
            .SelectMany(k => cands[(e, s)][k]).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));

        var variants = (from sg in cf.Signals from e in cf.Exits from sz in cf.Sizes from ds in cf.DayStops
                        select new XVariant($"{sg}-{e}-{sz.Key}-D{ds}", sg, e, sz.Key, ds, "")).Select(v => v with { Label = XLabel(v, cf) }).ToList();
        var startsAll = cf.Horizons.ToDictionary(h => h, h => L21Starts(days, h, gapDays));
        string Part(int i, int h) => D(days[i]).AddDays(h - 1) <= D(cf.DevEndsBy) ? "Entwicklung" : string.CompareOrdinal(days[i], cf.TestStartsFrom) >= 0 ? "Prüfung" : "–";

        var rows = new List<XRow>();
        var outs = new Dictionary<(string K, int S, int H), (List<E30Outcome> O, List<decimal> W)>();
        foreach (var v in variants)
            foreach (var s in cf.SlipTicks)
            {
                ct.ThrowIfCancellationRequested();
                var by = By(v.Signal, v.Exit, s);
                var risk = XRisk(cf.Sizes.First(z => z.Key == v.Size), v.DayStop, plannedCost, cf.MaxContracts);
                foreach (var h in cf.Horizons)
                {
                    var (o, w, st) = XAccounts(profile, days, by, startsAll[h], h, risk, plannedCost, pv, s, tick, gapDays, cf.FundedObsDays);
                    outs[(v.Key, s, h)] = (o, w);
                    rows.Add(XRowOf(v.Key, v.Label, s, h, "alle", o, w, st));
                    foreach (var part in new[] { "Entwicklung", "Prüfung" })
                    {
                        var ix = Enumerable.Range(0, o.Count).Where(k => Part(startsAll[h][k], h) == part).ToList();
                        rows.Add(XRowOf(v.Key, v.Label, s, h, part, ix.Select(k => o[k]).ToList(), ix.Select(k => w[k]).ToList(), 0));
                    }
                }
            }
        XRow R(string k, int s, int h, string part) => rows.First(r => r.Key == k && r.Slip == s && r.H == h && r.Part == part);

        // ---------------- Kontrollen gegen Eval30 (30 Tage, 1 Tick, alle Starts)
        foreach (var (k, name, exp) in new[] { ("A-E0-F3-D0", "A/R0", (9, 0, 0)), ("B-E0-F3-D0", "B/R0", (15, 0, 0)), ("A-E0-R450-D0", "A/R2", (40, 17, 21)), ("B-E0-R450-D0", "B/R2", (47, 0, 42)) })
        {
            var r = R(k, 1, 30, "alle");
            checks.Add(new($"Eval30-Kontrolle {name} = {k} (30 Tage, 1 Tick): bestanden/verloren/blockiert", $"{exp.Item1}/{exp.Item2}/{exp.Item3} von 165",
                $"{r.Passed}/{r.Lost}/{r.Blocked} von {r.N}", r.N == 165 && r.Passed == exp.Item1 && r.Lost == exp.Item2 && r.Blocked == exp.Item3));
        }

        // ---------------- Punktzahl (Entwicklung, 30 Tage, Mittel 1/2 Ticks) und Auswahl
        var scores = variants.Select(v =>
        {
            var l = cf.SlipTicks.Select(s => R(v.Key, s, cf.ScoreHorizon, "Entwicklung")).ToList();
            decimal p = (decimal)l.Average(x => x.Passed), lo = (decimal)l.Average(x => x.Lost), b = (decimal)l.Average(x => x.Blocked);
            return new XScore(v.Key, v.Label, Math.Round(p - cf.LostWeight * lo - cf.BlockedWeight * b, 2), p, lo, b, l.Min(x => x.WorstDay));
        }).OrderByDescending(x => x.Score).ThenBy(x => x.Lost).ThenByDescending(x => x.WorstDay).ThenBy(x => x.Key, StringComparer.Ordinal).ToList();
        var selected = scores[0].Key;
        var selV = variants.First(v => v.Key == selected);

        // ---------------- Prüfung: Auswahl gegen A/R0, B/R0, B/R2 (mit Spanne, 1/2/3 Ticks)
        var final = new List<XRow>();
        var refs = new[] { "A-E0-F3-D0", "B-E0-F3-D0", "B-E0-R450-D0", selected }.Distinct().ToList();
        foreach (var k in refs)
        {
            var v = variants.First(x => x.Key == k);
            var risk = XRisk(cf.Sizes.First(z => z.Key == v.Size), v.DayStop, plannedCost, cf.MaxContracts);
            foreach (var s in slips)
            {
                var by = By(v.Signal, v.Exit, s); var alt = by.ToDictionary(kv => kv.Key, kv => kv.Value.Select(t => TargetFirst(t, pv)).ToList());
                foreach (var h in cf.Horizons)
                {
                    var test = startsAll[h].Where(i => Part(i, h) == "Prüfung").ToList();
                    var o = H14Accounts(profile, days, by, alt, test, h, risk, plannedCost, pv, s, tick, gapDays, cf.FundedObsDays);
                    var (_, w, st) = XAccounts(profile, days, by, test, h, risk, plannedCost, pv, s, tick, gapDays, cf.FundedObsDays);
                    final.Add(XRowOf(k, v.Label, s, h, "Prüfung", o, w, st));
                }
            }
        }
        XRow F(string k, int s, int h) => final.First(r => r.Key == k && r.Slip == s && r.H == h);
        var crit = new List<L21Criterion>();
        foreach (var s in cf.SlipTicks)
        {
            var x = F(selected, s, 30); var b0 = F("B-E0-F3-D0", s, 30); var b2 = F("B-E0-R450-D0", s, 30);
            crit.Add(new($"{s} Tick: mehr Pässe als B/R0 (30 Tage, Prüfung)", $"{x.Passed} vs. {b0.Passed}", x.Passed > b0.Passed));
            crit.Add(new($"{s} Tick: nicht mehr verlorene Konten als B/R0", $"{x.Lost} vs. {b0.Lost}", x.Lost <= b0.Lost));
            crit.Add(new($"{s} Tick: weniger verloren + blockiert als B/R2", $"{x.Lost + x.Blocked} vs. {b2.Lost + b2.Blocked}", x.Lost + x.Blocked < b2.Lost + b2.Blocked));
        }
        bool candidate = crit.All(c => c.Ok);

        // ---------------- Beispiel Tagesstopp: 21.04. (Eval30 B/R2 −1.148)
        var exText = new List<string>();
        {
            int si = days.IndexOf("2026-03-23");
            if (si >= 0)
                foreach (var ds in cf.DayStops)
                {
                    var risk = XRisk(cf.Sizes.First(z => z.Key == "R450"), ds, plannedCost, cf.MaxContracts);
                    var r = LucidTraderEngine.Run(profile, days, By("B", "E0", 1), si, E30Cfg(LtOpenLoss.OpenSure, risk, plannedCost, pv, 1, tick), L21End(days, si, 30));
                    var d = r.Taken.Where(t => t.Day == "2026-04-21").ToList(); var sk = r.Skips.Where(t => t.Day == "2026-04-21" && t.Code == "PERSONAL_DAY_STOP").ToList();
                    exText.Add($"B · Ziel 2R · ≤ 450 USD · {(ds == 0 ? "ohne Tagesstopp" : $"Tagesstopp {ds}")}: 21.04. {d.Count} Trades ({string.Join(", ", d.Select(t => $"{t.Qty} MNQ {t.Net:N2}"))}) = {d.Sum(t => t.Net):N2} USD"
                        + (sk.Count > 0 ? $", {sk.Count} gesperrt ({sk[0].Reason})" : "") + $"; Fenster ab 23.03.: {r.EvalStatus}.");
                }
        }

        int dev30 = startsAll[30].Count(i => Part(i, 30) == "Entwicklung"), test30 = startsAll[30].Count(i => Part(i, 30) == "Prüfung");
        notes.Add($"{variants.Count} Varianten × {cf.SlipTicks.Length} Slippage × {cf.Horizons.Length} Horizonte auf allen vollständig beobachtbaren Starts; Entwicklung = Fenster bis {cf.DevEndsBy} ({dev30} Starts bei 30 Tagen), Prüfung = Start ab {cf.TestStartsFrom} ({test30}).");
        notes.Add($"Punktzahl = Pässe − {cf.LostWeight:0} × verloren − {cf.BlockedWeight:0} × blockiert (Entwicklung, {cf.ScoreHorizon} Tage, Mittel 1/2 Ticks). Ausgewählt: {selected} – {selV.Label}.");
        limits.Add($"Mehrfachtest: {variants.Count} Varianten auf bekannten Daten. Die Bestenliste über alle Daten ist in-sample; nur die Prüfungszeilen der ausgewählten Variante zählen.");
        limits.Add($"Prüfung = nur {test30} überlappende 30-Tage-Starts (August–Oktober) – wenige unabhängige Marktphasen. V1/OIP-P wurden auf allen Daten entworfen.");
        limits.Add("Größter Tagesverlust = Summe der ausgeführten Trades eines Tages (realisiert); der eigene Tagesstopp begrenzt das geplante Risiko, Slippage/Gaps können ihn überschreiten.");
        limits.Add("Trailing (E1) läuft auf 1m-Kerzen: neuer Stop erst ab der nächsten Kerze, Stop zuerst bei Mehrdeutigkeit; keine Tickreihenfolge.");

        var xs1 = F(selected, 1, 30); var b01 = F("B-E0-F3-D0", 1, 30); var b21 = F("B-E0-R450-D0", 1, 30); var xs2 = F(selected, 2, 30); var b02 = F("B-E0-F3-D0", 2, 30);
        string verdict = candidate ? $"Kandidat zur Beobachtung: {selected}" : $"Kein Kandidat – {selected} besteht die Prüfung nicht";
        var sentences = new List<string>
        {
            $"Aus {variants.Count} Varianten wurde vorab auf den Entwicklungsfenstern „{selV.Label}“ gewählt.",
            $"In der Prüfung (Start ab 01.08., 30 Tage, 1 Tick) bestand sie {xs1.Passed} von {xs1.N} Konten, B/R0 {b01.Passed}, B/R2 {b21.Passed}; verloren {xs1.Lost} (B/R0 {b01.Lost}, B/R2 {b21.Lost}), blockiert {xs1.Blocked} (B/R2 {b21.Blocked}).",
            $"Bei 2 Ticks: {xs2.Passed} Pässe gegenüber {b02.Passed} bei B/R0, {xs2.Lost} verloren; größter Tagesverlust {xs1.WorstDay:N2} USD (B/R2 {b21.WorstDay:N2}).",
            candidate ? "Entscheidung: als Kandidat weiter beobachten – auf bekannten Daten, keine Garantie." : "Entscheidung: kein Kandidat – " + string.Join("; ", crit.Where(c => !c.Ok).Select(c => $"{c.Text} ({c.Value})")) + ".",
        };
        var run = new X30Run(runId, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), cf, variants.Count, checks, notes, limits, dev30, test30, rows, scores, selected, final, crit,
            candidate, verdict, sentences, exText, Math.Round(sw.Elapsed.TotalSeconds, 1));
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(run, Json));
        return run;
    }

    public X30Run? GetX30(string id)
    {
        if (!ValidX30Id(id)) return null;
        var p = Path.Combine(X30Dir, id, "summary.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<X30Run>(File.ReadAllText(p), Json) : null;
    }

    public IReadOnlyList<X30RunSummary> ListX30() => !Directory.Exists(X30Dir) ? Array.Empty<X30RunSummary>()
        : Directory.GetDirectories(X30Dir).Select(d => GetX30(Path.GetFileName(d))).Where(r => r is not null)
            .Select(r => new X30RunSummary(r!.RunId, r.CreatedUtc, r.Verdict, r.Selected)).OrderByDescending(x => x.CreatedUtc, StringComparer.Ordinal).ToList();
}
