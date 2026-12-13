using System.Globalization;
using TradingBot.Alpha;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.AlphaLab;

/// <summary>
/// ALPHA-006: Funded-/Geldprognose als Monte Carlo. Synthetische Kontopfade entstehen durch stationären Block-Bootstrap GANZER historischer Handelstage
/// (die Signale/Trades eines Tages sind positionsunabhängig; die Tagessteuerung läuft im Konto neu). Datenlückentage sind ausgeschlossen. Jeder Pfad läuft
/// durch dieselbe Lucid-Engine wie die Referenz (Evaluation → Funded → Auszahlungen P0). Keine Auswahl – nur Beschreibung fest vorgegebener Modelle.
/// </summary>
public static class Funded
{
    public const int Paths = 4000, Seed = 6006, CalDays = 120;
    public static readonly int[] Horizons = { 30, 60, 90, 120 };
    public static readonly decimal[] MonthThresholds = { 500, 1000, 1400, 2000 };
    public const double MeanBlock = 5.0;

    public static readonly (string Key, string Name, Func<AlphaRunner, AlphaSpec> Spec)[] Models =
    {
        ("br0-flex-3", "B/R0 · 3 MNQ · LucidFlex 50K (installierte Einstellung)", r => Studies.Base(r, "br0") with { Lucid = "Flex", Contracts = 3 }),
        ("br0-flexnodll-3", "B/R0 · 3 MNQ · LucidFlex 50K ohne DLL", r => Studies.Base(r, "br0") with { Lucid = "FlexNoDll", Contracts = 3 }),
        ("br0-pro-3", "B/R0 · 3 MNQ · LucidPro 50K", r => Studies.Base(r, "br0") with { Lucid = "Pro", Contracts = 3 }),
        ("v1-flex-5", "NY POC V1 · 5 MNQ · LucidFlex 50K (ALPHA-003-Kandidat)", r => Studies.Base(r, "v1") with { Lucid = "Flex", Contracts = 5 }),
        ("v1-pro-4", "NY POC V1 · 4 MNQ · LucidPro 50K (ALPHA-003-Kandidat)", r => Studies.Base(r, "v1") with { Lucid = "Pro", Contracts = 4 }),
    };

    public static readonly StudyDef Alpha006 = new(
        "ALPHA-006", "Funded-/Geldprognose (Monte Carlo über Handelstage) für fest vorgegebene Modelle",
        "Beschreibend, keine Auswahl: Wie verteilen sich Bestehen, Verlust und Trader-Auszahlungen 30/60/90/120 Kalendertage nach Kauf einer Evaluation bzw. nach " +
        "Funded-Start, und wie oft erreicht ein Funded-Monat 500/1.000/1.400/2.000 USD? 1.400 USD/Monat ist nur ein Forschungsziel.",
        "5 Modelle (B/R0 3 MNQ Flex / Flex ohne DLL / Pro; V1 5 MNQ Flex; V1 4 MNQ Pro) × Slippage {1, 2 Ticks} = 10 Versuche; je Versuch 4.000 synthetische Pfade " +
        "(stationärer Block-Bootstrap ganzer Handelstage, mittlere Blocklänge 5 Tage, Seed 6006), 120 Kalendertage, Werktage ohne Feiertage.",
        10, "< 5 min CPU", "keiner",
        "Keine Auswahl. Berichtet werden P5/P25/P50/P75/P95 und Mittelwert. Die Evaluationsgebühr ist unbekannt (Preisseite nicht lesbar) und wird NICHT abgezogen; " +
        "Steuern ebenfalls nicht. Mehrere Konten mit denselben Signalen sind vollständig korreliert – keine Diversifikation unterstellt.",
        "Bootstrap aus der Forschungshistorie, auf der V1/B/R0 entworfen wurden → optimistisch verzerrt; Regimewechsel und Strategiezerfall sind nicht enthalten. " +
        "Kontrolle: Bootstrap-Bestehensquote bis Tag 60 wird neben der historischen fair60-Quote berichtet.",
        r => Models.SelectMany(m => new[] { 1, 2 }.Select(s => new StudyArm(m.Key, $"slip{s}", m.Spec(r) with { SlipTicks = s }))).ToList(),
        Analyze);

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    private static List<string> Synthetic(int n)
    {
        var l = new List<string>(); var d = new DateTime(2027, 1, 4);
        while (l.Count < n) { if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) l.Add(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)); d = d.AddDays(1); }
        return l;
    }

    private static Dictionary<string, decimal> Pct(IReadOnlyList<decimal> v)
    {
        var s = v.OrderBy(x => x).ToList();
        decimal Q(double q) => s.Count == 0 ? 0m : s[(int)Math.Clamp(Math.Round(q * (s.Count - 1)), 0, s.Count - 1)];
        return new() { ["p5"] = Q(0.05), ["p25"] = Q(0.25), ["p50"] = Q(0.5), ["p75"] = Q(0.75), ["p95"] = Q(0.95), ["mean"] = s.Count == 0 ? 0m : Math.Round(s.Average(), 2),
            ["pPositive"] = s.Count == 0 ? 0m : Math.Round(100m * s.Count(x => x > 0) / s.Count, 1) };
    }

    public static StudyAnalysis Analyze(StudyContext ctx)
    {
        var run = ctx.Runner; var data = run.Data;
        var gap = data.GapDays.ToHashSet();
        var pool = data.Days.Where(d => !gap.Contains(d)).ToList();
        int bdays = (int)Math.Ceiling(CalDays * 5.0 / 7.0) + 5;
        var syn = Synthetic(bdays);
        var synStart = DateTime.ParseExact(syn[0], "yyyy-MM-dd", CultureInfo.InvariantCulture);
        int CalOf(string day) => (DateTime.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture) - synStart).Days + 1;
        var models = new List<object>(); var summary = new List<string>();
        foreach (var (arm, res) in ctx.Results)
        {
            var spec = arm.Spec;
            var cands = run.Candidates(spec).Cands.Select(c => c.Lt).ToList();
            var byHist = AlphaRunner.ByDay(cands);
            decimal planned = 2m * spec.FeePerSide + 2m * run.Instrument.TickSize * run.Instrument.PointValue;
            var cfg = AlphaLucid.Config(run, spec, planned);
            var prof = run.Profile(spec.Lucid!);
            var rng = new Random(Seed);   // gleiche Pfade für alle Modelle (gemeinsame Zufallszahlen)
            var evalPay = Horizons.ToDictionary(h => h, _ => new List<decimal>()); var passBy = Horizons.ToDictionary(h => h, _ => 0); var lostBy = Horizons.ToDictionary(h => h, _ => 0);
            var fundPay = Horizons.ToDictionary(h => h, _ => new List<decimal>()); var fundLostBy = Horizons.ToDictionary(h => h, _ => 0);
            var monthHits = MonthThresholds.ToDictionary(t => t, _ => 0); int months = 0; var monthVals = new List<decimal>();
            var firstPayCal = new List<decimal>();
            for (int p = 0; p < Paths; p++)
            {
                // stationärer Block-Bootstrap: neuer Block mit Wahrscheinlichkeit 1/MeanBlock, sonst nächster historischer Tag
                var by = new Dictionary<string, List<LtTrade>>(); int src = rng.Next(pool.Count);
                for (int k = 0; k < syn.Count; k++)
                {
                    if (k > 0) src = rng.NextDouble() < 1.0 / MeanBlock ? rng.Next(pool.Count) : (src + 1) % pool.Count;
                    if (!byHist.TryGetValue(pool[src], out var l)) continue;
                    var shift = DateTime.ParseExact(syn[k], "yyyy-MM-dd", CultureInfo.InvariantCulture) - DateTime.ParseExact(pool[src], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                    by[syn[k]] = l.Select((t, j) => t with { Id = k * 1000 + j, Day = syn[k], EntryUtc = t.EntryUtc + shift, ExitUtc = t.ExitUtc + shift }).ToList();
                }
                // Perspektive 1: ab Kauf der Evaluation
                var r = LucidTraderEngine.Run(prof, syn, by, 0, cfg, syn.Count);
                foreach (var h in Horizons)
                {
                    evalPay[h].Add(r.Payouts.Where(x => CalOf(x.Day) <= h).Sum(x => x.Trader));
                    if (r.PassDay is { } pd && r.EvalStatus == LucidTraderEngine.Passed && CalOf(pd) <= h) passBy[h]++;
                    if (r.EvalStatus == LucidTraderEngine.Failed && r.PassDay is { } ld && CalOf(ld) <= h) lostBy[h]++;
                }
                if (r.Payouts.Count > 0) firstPayCal.Add(CalOf(r.Payouts[0].Day));
                // Perspektive 2: Funded-Konto ab synthetischem Tag 1 (Tag 0 = Bestehenstag)
                var f = LucidTraderEngine.Run(prof, syn, by, 1, cfg, syn.Count, fundedOnly: true);
                foreach (var h in Horizons)
                {
                    fundPay[h].Add(f.Payouts.Where(x => CalOf(x.Day) <= h).Sum(x => x.Trader));
                    if (f.FundedStatus == LucidTraderEngine.Failed && f.FundedEnd is { } fe && CalOf(fe) <= h) fundLostBy[h]++;
                }
                for (int m = 0; m < CalDays / 30; m++)
                {
                    decimal v = f.Payouts.Where(x => CalOf(x.Day) > m * 30 && CalOf(x.Day) <= (m + 1) * 30).Sum(x => x.Trader);
                    months++; monthVals.Add(v);
                    foreach (var t in MonthThresholds) if (v >= t) monthHits[t]++;
                }
            }
            var L = res.Lucid!;
            var o = new
            {
                model = arm.Group, name = Models.First(m => m.Key == arm.Group).Name, slip = spec.SlipTicks, hash = res.Hash, paths = Paths,
                historicalFair60Pass60 = L.Counts["fair60"]["60"].Passed, historicalFair60N = L.Counts["fair60"]["60"].N,
                evaluation = Horizons.ToDictionary(h => h.ToString(CultureInfo.InvariantCulture), h => new
                {
                    passedPct = Math.Round(100m * passBy[h] / Paths, 1), lostPct = Math.Round(100m * lostBy[h] / Paths, 1), traderPayout = Pct(evalPay[h]),
                }),
                funded = Horizons.ToDictionary(h => h.ToString(CultureInfo.InvariantCulture), h => new
                {
                    lostPct = Math.Round(100m * fundLostBy[h] / Paths, 1), traderPayout = Pct(fundPay[h]),
                }),
                fundedMonths = new { n = months, overPct = MonthThresholds.ToDictionary(t => t.ToString("0", CultureInfo.InvariantCulture), t => Math.Round(100m * monthHits[t] / months, 1)), payout = Pct(monthVals) },
                firstPayoutCalDay = Pct(firstPayCal),
            };
            models.Add(o);
            if (spec.SlipTicks == 1)
            {
                var e60 = o.evaluation["60"]; var e120 = o.evaluation["120"]; var fm = o.fundedMonths;
                summary.Add($"{o.name}: bestanden bis Tag 60 {e60.passedPct.ToString("N1", De)} % (historisch fair60 {o.historicalFair60Pass60}/{o.historicalFair60N}), " +
                    $"Trader-Auszahlung bis Tag 120 ab Kauf P50 {e120.traderPayout["p50"].ToString("N0", De)} USD (P5 {e120.traderPayout["p5"].ToString("N0", De)} / P95 {e120.traderPayout["p95"].ToString("N0", De)}); " +
                    $"Funded-Monat ≥ 1.400 USD in {fm.overPct["1400"].ToString("N1", De)} % der Monate");
            }
        }
        return new StudyAnalysis("Beschreibende Prognose (keine Auswahl, keine Handelsfreigabe). Evaluationsgebühr nicht abgezogen.", summary,
            new Dictionary<string, object> { ["models"] = models, ["poolDays"] = pool.Count, ["syntheticBusinessDays"] = syn.Count }, new List<StudyCandidate>());
    }
}
