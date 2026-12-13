using System.Globalization;
using TradingBot.Alpha;

namespace TradingBot.AlphaLab;

/// <summary>
/// Breite Suche über den Gesamtraum (Phase 7). Sampler: Latin Hypercube (Standard) oder Zufall – deterministisch über den Seed.
/// Die Suche ist eine registrierte Studie wie jede andere: gleiche Registry, Deduplizierung über den Hash, PAUSE/STOP/Fortsetzen, Statusdatei.
/// Auswahl nur auf der Trainingshälfte (Pareto-Front), danach unverändert Prüfung; Reality Check und PBO über ALLE Versuche der Suche.
/// </summary>
public static class Optimizer
{
    public const int Trials = 10000, Seed = 8008;

    private static readonly string[] Fam = { "v1", "oipp", "br0" }, Ses = { "both", "London", "NewYork" }, Dir = { "both", "long", "short" };

    /// <summary>Latin Hypercube: je Dimension N gleich große Schichten, jede genau einmal belegt (zufällig permutiert).</summary>
    public static double[][] Lhs(int n, int dims, int seed)
    {
        var rng = new Random(seed); var u = new double[n][];
        for (int i = 0; i < n; i++) u[i] = new double[dims];
        for (int d = 0; d < dims; d++)
        {
            var perm = Enumerable.Range(0, n).OrderBy(_ => rng.Next()).ToArray();
            for (int i = 0; i < n; i++) u[i][d] = (perm[i] + rng.NextDouble()) / n;
        }
        return u;
    }

    public static double[][] RandomU(int n, int dims, int seed)
    {
        var rng = new Random(seed); return Enumerable.Range(0, n).Select(_ => Enumerable.Range(0, dims).Select(_ => rng.NextDouble()).ToArray()).ToArray();
    }

    private static T Pick<T>(T[] a, double u) => a[Math.Min(a.Length - 1, (int)(u * a.Length))];
    private static decimal Lin(double u, decimal lo, decimal hi, decimal step) => Math.Round((lo + (hi - lo) * (decimal)u) / step) * step;

    /// <summary>Abbildung eines Punkts im Einheitswürfel (10 Dimensionen) auf eine AlphaSpec.</summary>
    public static AlphaSpec Map(AlphaRunner r, double[] u)
    {
        var s = Studies.Base(r, Pick(Fam, u[0])) with { Sessions = Pick(Ses, u[1]), Direction = Pick(Dir, u[2]) };
        var stop = Pick(new[] { "structural", "fixed", "atr" }, u[3]) switch
        {
            "fixed" => new AlphaStop("fixed", Lin(u[4], 12, 200, 1)),
            "atr" => new AlphaStop("atr", Lin(u[4], 0.5m, 3m, 0.05m)),
            _ => new AlphaStop("structural"),
        };
        var tgt = Pick(new[] { "r", "fixed", "none" }, u[5]) switch
        {
            "fixed" => new AlphaTarget("fixed", Lin(u[6], 20, 300, 1)),
            "none" => new AlphaTarget("none", 0),
            _ => new AlphaTarget("r", Lin(u[6], 0.5m, 5m, 0.05m)),
        };
        decimal? be = u[7] < 0.5 ? null : Lin((u[7] - 0.5) * 2, 0.5m, 2m, 0.25m);
        int? tl = u[8] < 0.5 ? null : (int)Lin((u[8] - 0.5) * 2, 10, 150, 5);
        int? mx = Pick(new int?[] { null, 1, 2 }, u[9]);
        return s with { Stop = stop, Target = tgt, BreakEvenR = be, TimeLimitBars = tl, MaxTradesPerDay = mx };
    }

    public static readonly StudyDef Alpha008 = new(
        "ALPHA-008", "Breite Suche (Latin Hypercube, 10.000 Konfigurationen) über Familie, Session, Richtung, Stop, Ziel, Break-even, Zeitlimit und Tageslimit",
        "H8: Im Gesamtraum der bestehenden Signalfamilien gibt es Konfigurationen, die im Training auf der Pareto-Front liegen und in der Prüfhälfte die Referenz " +
        "B/R0 (struktureller Stop, 2R) übertreffen – auch nach Korrektur für 10.000 Versuche. H0: Der beste Fund erklärt sich durch Suchbreite (Data Snooping).",
        "Latin Hypercube, Seed 8008, 10.000 Punkte in 10 Dimensionen: Familie {V1, OIP-P, B/R0} · Session {beide, London, NY} · Richtung {beide, Long, Short} · " +
        "Stop {strukturell; fest 12–200 Ticks; ATR14 × 0,5–3} · Ziel {R 0,5–5; fest 20–300 Ticks; ohne} · Break-even {aus (50 %); 0,5–2R} · Zeitlimit {aus (50 %); " +
        "10–150 min} · max. Trades/Tag {unbegrenzt, 1, 2}; 1 MNQ, 0,50 USD/Seite, 1 Tick.",
        Trials, "< 10 min CPU", "STOP-Datei oder < 10 GB frei; sonst vollständig",
        "Nur Training (bis 31.08.): zulässig sind Konfigurationen mit ≥ 40 Trainingstrades und Trainingsnetto > 0. Pareto-Front über (Trainingsnetto ↑, " +
        "Trainings-MaxDD ↓, Trainingsnetto ohne beste 5 Trades ↑). Gewählt wird das Front-Mitglied mit dem höchsten Verhältnis Trainingsnetto / Trainings-MaxDD. " +
        "Forschungskandidat nur, wenn es in der Prüfhälfte (ab 01.09.) Netto > 0 und > Referenz B/R0 erzielt und das Gesamtnetto bei 2 Ticks und bei +50 % Gebühr > 0 bleibt. " +
        "„Statistisch belastbar“ zusätzlich nur bei White-Reality-Check-p < 0,05 über alle 10.000 Versuche.",
        "Reality Check (stationärer Block-Bootstrap der Tagesreihen, 1.000 Wiederholungen, Blocklänge 5) und PBO (CSCV über 10 Monatsblöcke) über alle Versuche; " +
        "Deflated Sharpe des besten Versuchs mit N = 10.000. Prüfhälfte nur berichtet. Kein echter Holdout.",
        r => Lhs(Trials, 10, Seed).Select((u, i) => { var s = Map(r, u); return new StudyArm(s.Strategy, $"lhs{i:00000}", s); }).ToList(),
        Analyze);

    private static bool Dev(string day) => string.CompareOrdinal(day, Studies.TestFrom) < 0;

    private static (decimal Net, decimal Dd, decimal NoBest5, int N) DevStats(AlphaResult r)
    {
        var nets = r.Trades.Where(t => Dev(t.Day)).Select(t => t.Net).ToList();
        decimal eq = 0, pk = 0, dd = 0; foreach (var x in nets) { eq += x; pk = Math.Max(pk, eq); dd = Math.Max(dd, pk - eq); }
        decimal net = nets.Sum();
        return (net, dd, net - nets.OrderByDescending(x => x).Take(5).Where(x => x > 0).Sum(), nets.Count);
    }

    public static StudyAnalysis Analyze(StudyContext ctx)
    {
        var res = ctx.Results; var days = ctx.Runner.Data.Days; var summary = new List<string>(); var cands = new List<StudyCandidate>();
        var dev = res.Select(x => (x.Arm, x.Res, S: DevStats(x.Res))).ToList();
        var ok = dev.Where(x => x.S.N >= 40 && x.S.Net > 0).ToList();
        // Pareto-Front (nicht dominiert in Netto↑, DD↓, ohne beste 5↑)
        var front = ok.Where(a => !ok.Any(b => b.S.Net >= a.S.Net && b.S.Dd <= a.S.Dd && b.S.NoBest5 >= a.S.NoBest5 &&
                                               (b.S.Net > a.S.Net || b.S.Dd < a.S.Dd || b.S.NoBest5 > a.S.NoBest5))).ToList();
        var refR = ctx.RunExtra(Studies.Base(ctx.Runner, "br0"));
        decimal refTest = refR.Trades.Where(t => !Dev(t.Day)).Sum(t => t.Net);
        object? chosenOut = null;
        if (front.Count > 0)
        {
            var ch = front.OrderByDescending(x => x.S.Dd > 0 ? x.S.Net / x.S.Dd : x.S.Net).ThenBy(x => x.Arm.Cell, StringComparer.Ordinal).First();
            decimal test = ch.Res.Trades.Where(t => !Dev(t.Day)).Sum(t => t.Net);
            var s2 = ctx.RunExtra(ch.Res.Spec with { SlipTicks = 2 });
            var f15 = ctx.RunExtra(ch.Res.Spec with { FeePerSide = ch.Res.Spec.FeePerSide * 1.5m });
            var checks = new List<(string, bool, string)>
            {
                ("Prüfhälfte Netto > 0", test > 0, $"{test:0.00}"),
                ("Prüfhälfte > Referenz B/R0", test > refTest, $"{test:0.00} vs. {refTest:0.00}"),
                ("Netto bei 2 Ticks > 0", s2.Stats.Net > 0, $"{s2.Stats.Net:0.00}"),
                ("Netto bei +50 % Gebühr > 0", f15.Stats.Net > 0, $"{f15.Stats.Net:0.00}"),
            };
            bool cand = checks.All(c => c.Item2);
            if (cand) cands.Add(new StudyCandidate(ch.Res.Hash, ch.Res.Label, ch.Arm.Group, string.Join("; ", checks.Select(c => $"{c.Item1} {c.Item3}"))));
            chosenOut = new
            {
                hash = ch.Res.Hash, label = ch.Res.Label, devNet = ch.S.Net, devDd = ch.S.Dd, devNoBest5 = ch.S.NoBest5, devTrades = ch.S.N, testNet = test, refTestNet = refTest,
                net = ch.Res.Stats.Net, trades = ch.Res.Stats.Trades, pf = ch.Res.Stats.ProfitFactor, candidate = cand,
                checks = checks.Select(c => new { name = c.Item1, ok = c.Item2, detail = c.Item3 }).ToList(),
            };
            summary.Add($"Gewählt (Training, Pareto + Netto/DD): {ch.Res.Label} – Training {ch.S.Net:0} USD / DD {ch.S.Dd:0}, Prüfung {test:0} USD (Referenz {refTest:0}) → " +
                        (cand ? "Forschungskandidat" : "verworfen: " + string.Join(", ", checks.Where(c => !c.Item2).Select(c => c.Item1))));
        }
        else summary.Add("Keine zulässige Konfiguration im Training (≥ 40 Trades, Netto > 0).");

        // Familie: alle Versuche
        var daily = res.Select(x => StudyAnalyses.Daily(x.Res, days)).ToArray();
        double rcP = AlphaStatsTests.RealityCheck(daily, 1000, 5, 9) ?? 1.0;
        var months = days.Select(d => d[..7]).Distinct().OrderBy(x => x).ToList();
        var pm = months.Skip(Math.Max(0, months.Count - 10)).ToList();
        double? pbo = AlphaStatsTests.Pbo(res.Select(x => StudyAnalyses.Monthly(x.Res, pm)).ToArray())?.Pbo;
        var srs = daily.Select(d => { double m = d.Average(); double sd = Math.Sqrt(d.Sum(x => (x - m) * (x - m)) / Math.Max(1, d.Length - 1)); return sd > 0 ? m / sd : 0; }).ToArray();
        int bi = Array.IndexOf(srs, srs.Max());
        double srVar = srs.Length > 1 ? srs.Sum(x => Math.Pow(x - srs.Average(), 2)) / (srs.Length - 1) : 0;
        double? dsr = AlphaStatsTests.DeflatedSharpe(daily[bi], res.Count, srVar);
        bool robust = cands.Count > 0 && rcP < 0.05;
        summary.Add($"Familie über {res.Count} Versuche: Reality-Check p {rcP.ToString("0.000", CultureInfo.InvariantCulture)}, PBO {pbo?.ToString("0.00", CultureInfo.InvariantCulture) ?? "–"}, " +
                    $"Deflated Sharpe des besten Versuchs {dsr?.ToString("0.00", CultureInfo.InvariantCulture) ?? "–"}; positive Gesamtnetto-Versuche {res.Count(x => x.Res.Stats.Net > 0)}; " +
                    $"zulässig im Training {ok.Count}; Pareto-Front {front.Count}.");
        var top = res.OrderByDescending(x => x.Res.Stats.Net).Take(25).Select(x => new
        {
            hash = x.Res.Hash, label = x.Res.Label, net = x.Res.Stats.Net, trades = x.Res.Stats.Trades, pf = x.Res.Stats.ProfitFactor, maxDd = x.Res.Stats.MaxDrawdown,
            noBest5 = x.Res.Robust.NetNoBest5, devNet = DevStats(x.Res).Net, testNet = x.Res.Trades.Where(t => !Dev(t.Day)).Sum(t => t.Net),
        }).ToList();
        var dist = res.GroupBy(x => x.Res.Stats.Net switch { < -2000 => "< −2.000", < 0 => "−2.000…0", < 2000 => "0…2.000", < 4000 => "2.000…4.000", _ => "≥ 4.000" })
            .ToDictionary(g => g.Key, g => g.Count());
        string verdict = cands.Count == 0 ? "Kein Forschungskandidat aus der breiten Suche."
            : robust ? $"Statistisch belastbarer Kandidat: {cands[0].Label}" : $"Forschungskandidat (nicht belastbar, Reality-Check p {rcP:0.000}): {cands[0].Label}";
        return new StudyAnalysis(verdict, summary, new Dictionary<string, object>
        {
            ["chosen"] = chosenOut ?? new { }, ["front"] = front.OrderByDescending(x => x.S.Net).Take(50).Select(x => new { hash = x.Res.Hash, label = x.Res.Label, devNet = x.S.Net, devDd = x.S.Dd, devNoBest5 = x.S.NoBest5, devTrades = x.S.N, testNet = x.Res.Trades.Where(t => !Dev(t.Day)).Sum(t => t.Net) }).ToList(),
            ["family"] = new { trials = res.Count, rcP, pbo, dsr, admissible = ok.Count, frontSize = front.Count }, ["topByNet"] = top, ["netDistribution"] = dist,
        }, cands);
    }
}
