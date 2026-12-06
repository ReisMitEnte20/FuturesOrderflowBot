using System.Globalization;
using TradingBot.Quant.MonteCarlo;
using TradingBot.Quant.Statistics;

namespace TradingBot.DevDashboard.Services.Research;

// Kennzahlen, Monte Carlo, Stabilität und Auswahlbias für NY POC REACTION V1 (docs/NY_POC_REACTION_V1.md).
// Rein rechnend auf gespeicherten Simulations-Trades – keine Orders. Resampling über TradingBot.Quant (DeterministicRng, Resampling, Stats).

/// <summary>Ein simulierter Trade (USD nach Kosten). Day = Handelstag (UTC-Datum der Session, London + NY gemeinsam).</summary>
public sealed record NyPocTrade(int ReactionId, string Session, string Day, string Side, string Setup, int Qty, string EntryUtc, decimal Entry, decimal InitialStop,
    decimal? Target, string ExitUtc, decimal Exit, string ExitReason, bool Ambiguous, decimal Gross, decimal Fees, decimal Net, decimal RPoints, decimal MfePoints,
    decimal MaePoints, decimal PlannedRisk);

public sealed record NyPocMetrics(
    int Trades, int Days, int DaysWithTrades, decimal Net, decimal GrossProfit, decimal GrossLoss, decimal? ProfitFactor, int Wins, int Losses, decimal? WinRate,
    decimal? Expectancy, decimal? AvgWin, decimal? AvgLoss, decimal? WinLossRatio, decimal? AvgR, decimal? LargestWin, decimal? LargestLoss, decimal? AvgHoldMinutes,
    decimal? TradesPerDay, decimal MaxDrawdown, string? MaxDrawdownFrom, string? MaxDrawdownTo, decimal IntradayMaxDrawdown, int DrawdownDurationDays,
    int DrawdownDurationCalendarDays, decimal? RecoveryFactor, decimal? Sharpe, decimal? Sortino, decimal? Calmar, int MaxLosingStreak, int MaxWinningStreak,
    decimal? AvgMaeUsd, decimal? AvgMfeUsd, decimal? TimeUnderWaterPct, int Ambiguous, IReadOnlyDictionary<string, int> ExitReasons);

public sealed record NyPocPeriodRow(string Key, int Trades, decimal Net, decimal? ProfitFactor, decimal? WinRate, decimal MaxDrawdown);
public sealed record NyPocDayRow(string Day, int Trades, decimal Net);
public sealed record NyPocDist(decimal P5, decimal P25, decimal P50, decimal P75, decimal P95, decimal P99, decimal Mean);
public sealed record NyPocHistBin(decimal From, decimal To, int Count);
public sealed record NyPocMcMethod(string Key, string Label, string Unit, int Iterations, int Steps, NyPocDist FinalNet, NyPocDist MaxDrawdown, decimal LossProbability,
    decimal ProbDdAboveObserved, IReadOnlyList<int> FanX, IReadOnlyList<decimal> FanP5, IReadOnlyList<decimal> FanP25, IReadOnlyList<decimal> FanP50,
    IReadOnlyList<decimal> FanP75, IReadOnlyList<decimal> FanP95, IReadOnlyList<NyPocHistBin> DdHistogram, IReadOnlyList<NyPocHistBin> NetHistogram, string Note);
public sealed record NyPocMonteCarlo(int Seed, int Iterations, decimal ObservedNet, decimal ObservedMaxDrawdown, IReadOnlyList<NyPocMcMethod> Methods, IReadOnlyList<string> Assumptions);

public sealed record NyPocCellStat(string Key, int N, decimal Mean, decimal T, decimal P);
public sealed record NyPocSelectionBias(string SourceRun, int Cells, int CellsPairwise, int MinTrades, string Candidate, int CandidateN, decimal CandidateMean, decimal CandidateT,
    decimal RawP, decimal Bonferroni, decimal Holm, decimal BhQ, int Rank, int CellsP05, decimal ExpectedP05, int BootstrapIterations, decimal RealityCheckP,
    decimal MaxTP95, decimal MaxTP99, IReadOnlyList<NyPocCellStat> Top, IReadOnlyList<string> Notes);

public static class NyPocAnalytics
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static decimal R2(decimal d) => Math.Round(d, 2);
    private static decimal R2(double d) => double.IsFinite(d) ? Math.Round((decimal)d, 2) : 0m;

    /// <summary>Vollständige Kennzahlen. <paramref name="days"/> = alle auswertbaren Handelstage der Stichprobe (auch ohne Trade).</summary>
    public static NyPocMetrics Metrics(IReadOnlyList<NyPocTrade> trades, IReadOnlyCollection<string> days, decimal pointValue)
    {
        var xs = trades.OrderBy(t => t.ExitUtc, StringComparer.Ordinal).ToList();
        var wins = xs.Where(t => t.Net > 0).ToList(); var losses = xs.Where(t => t.Net < 0).ToList();
        decimal gp = wins.Sum(t => t.Net), gl = losses.Sum(t => t.Net), net = xs.Sum(t => t.Net);
        // geschlossener und offener (MAE) Drawdown
        decimal eq = 0, peak = 0, dd = 0, idd = 0; string? ddFrom = null, ddTo = null, peakDay = null;
        int ls = 0, ws = 0, mls = 0, mws = 0;
        foreach (var t in xs)
        {
            decimal low = eq - t.MaePoints * pointValue * t.Qty - t.Fees;
            idd = Math.Max(idd, peak - low);
            eq += t.Net;
            if (eq > peak) { peak = eq; peakDay = t.Day; }
            if (peak - eq > dd) { dd = peak - eq; ddFrom = peakDay; ddTo = t.Day; }
            if (t.Net < 0) { ls++; ws = 0; mls = Math.Max(mls, ls); } else if (t.Net > 0) { ws++; ls = 0; mws = Math.Max(mws, ws); } else { ls = 0; ws = 0; }
        }
        idd = Math.Max(idd, dd);
        // Tagesreihe über alle auswertbaren Tage
        var dayList = days.OrderBy(d => d, StringComparer.Ordinal).ToList();
        var byDay = xs.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.Sum(t => t.Net));
        var daily = dayList.Select(d => (double)byDay.GetValueOrDefault(d)).ToList();
        decimal? sharpe = null, sortino = null, calmar = null;
        if (daily.Count >= 20)
        {
            double mean = Stats.Mean(daily);
            var sd = Stats.StdDevSample(daily);
            if (sd is > 0) sharpe = R2(mean / sd.Value * Math.Sqrt(252));
            double down = Math.Sqrt(daily.Select(x => Math.Min(0, x) * Math.Min(0, x)).Average());
            if (down > 0) sortino = R2(mean / down * Math.Sqrt(252));
            if (dd > 0) calmar = R2(mean * 252 / (double)dd);
        }
        // Unterwasser auf Tagesbasis
        decimal deq = 0, dpeak = 0; int under = 0, run = 0, maxRun = 0, maxCal = 0; string? runStart = null;
        string lastPeakDay = dayList.FirstOrDefault() ?? "";
        foreach (var d in dayList)
        {
            deq += byDay.GetValueOrDefault(d);
            if (deq >= dpeak) { if (run > 0) { maxCal = Math.Max(maxCal, CalDays(runStart!, d)); } dpeak = deq; run = 0; lastPeakDay = d; runStart = null; }
            else { under++; run++; runStart ??= lastPeakDay; maxRun = Math.Max(maxRun, run); }
        }
        if (run > 0 && runStart is not null && dayList.Count > 0) maxCal = Math.Max(maxCal, CalDays(runStart, dayList[^1]));
        int n = xs.Count;
        decimal? Avg(IEnumerable<decimal> v) { var l = v.ToList(); return l.Count == 0 ? null : R2(l.Average()); }
        return new NyPocMetrics(n, dayList.Count, byDay.Count, R2(net), R2(gp), R2(gl), gl < 0 ? R2(gp / -gl) : null, wins.Count, losses.Count,
            n > 0 ? Math.Round(wins.Count * 100m / n, 1) : null, n > 0 ? R2(net / n) : null, Avg(wins.Select(t => t.Net)), Avg(losses.Select(t => t.Net)),
            wins.Count > 0 && losses.Count > 0 ? R2(wins.Average(t => t.Net) / -losses.Average(t => t.Net)) : null,
            Avg(xs.Where(t => t.RPoints > 0).Select(t => t.Net / (t.RPoints * pointValue * t.Qty))),
            n > 0 ? R2(xs.Max(t => t.Net)) : null, n > 0 ? R2(xs.Min(t => t.Net)) : null,
            Avg(xs.Select(t => (decimal)(DateTimeOffset.Parse(t.ExitUtc, Inv) - DateTimeOffset.Parse(t.EntryUtc, Inv)).TotalMinutes)),
            dayList.Count > 0 ? Math.Round((decimal)n / dayList.Count, 3) : null, R2(dd), ddFrom, ddTo, R2(idd), maxRun, maxCal, dd > 0 ? R2(net / dd) : null,
            sharpe, sortino, calmar, mls, mws, Avg(xs.Select(t => t.MaePoints * pointValue * t.Qty)), Avg(xs.Select(t => t.MfePoints * pointValue * t.Qty)),
            dayList.Count > 0 ? Math.Round(under * 100m / dayList.Count, 1) : null, xs.Count(t => t.Ambiguous),
            xs.GroupBy(t => t.ExitReason).ToDictionary(g => g.Key, g => g.Count()));
    }

    private static int CalDays(string a, string b) => (DateOnly.ParseExact(b, "yyyy-MM-dd", Inv).DayNumber - DateOnly.ParseExact(a, "yyyy-MM-dd", Inv).DayNumber);

    public static List<NyPocPeriodRow> Periods(IReadOnlyList<NyPocTrade> trades, Func<NyPocTrade, string> key)
        => trades.GroupBy(key).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g =>
        {
            var l = g.OrderBy(t => t.ExitUtc, StringComparer.Ordinal).ToList();
            decimal gp = l.Where(t => t.Net > 0).Sum(t => t.Net), gl = l.Where(t => t.Net < 0).Sum(t => t.Net);
            return new NyPocPeriodRow(g.Key, l.Count, R2(l.Sum(t => t.Net)), gl < 0 ? R2(gp / -gl) : null, Math.Round(l.Count(t => t.Net > 0) * 100m / l.Count, 1), R2(ClosedDd(l.Select(t => t.Net))));
        }).ToList();

    public static string Quarter(string day) => $"{day[..4]}-Q{(int.Parse(day.Substring(5, 2), Inv) - 1) / 3 + 1}";

    public static decimal ClosedDd(IEnumerable<decimal> nets) { decimal eq = 0, pk = 0, dd = 0; foreach (var x in nets) { eq += x; pk = Math.Max(pk, eq); dd = Math.Max(dd, pk - eq); } return dd; }

    /// <summary>Netto ohne die besten N Tage (nach Tagesnetto).</summary>
    public static Dictionary<int, decimal> WithoutBestDays(IReadOnlyList<NyPocTrade> trades, params int[] ns)
    {
        var days = trades.GroupBy(t => t.Day).Select(g => g.Sum(t => t.Net)).OrderByDescending(x => x).ToList();
        decimal total = days.Sum();
        return ns.ToDictionary(n => n, n => R2(total - days.Take(n).Sum()));
    }

    // ------------------------------------------------------------------ Monte Carlo
    /// <summary>
    /// 10 000 Läufe je Verfahren: Reihenfolge (Permutation, Summe fix), Bootstrap der Trades (mit Zurücklegen, Blocklänge 1),
    /// Block-Bootstrap auf Handelstagsebene (ganze Tage inkl. Tage ohne Trade, mit Zurücklegen). Drawdown in USD (geschlossene Equity).
    /// </summary>
    public static NyPocMonteCarlo MonteCarlo(IReadOnlyList<NyPocTrade> trades, IReadOnlyCollection<string> days, int iterations = 10_000, int seed = 20261206)
    {
        var xs = trades.OrderBy(t => t.ExitUtc, StringComparer.Ordinal).ToList();
        var nets = xs.Select(t => (double)t.Net).ToArray();
        var dayList = days.OrderBy(d => d, StringComparer.Ordinal).ToList();
        var dayNets = dayList.Select(d => xs.Where(t => t.Day == d).Select(t => (double)t.Net).ToArray()).ToArray();
        decimal obsNet = R2(xs.Sum(t => t.Net)), obsDd = R2(ClosedDd(xs.Select(t => t.Net)));
        var methods = new List<NyPocMcMethod>();
        if (nets.Length > 0)
        {
            methods.Add(Run("perm", "Reihenfolge zufällig (Permutation)", "Trade", nets.Length, rng => Expand(nets, Resampling.BuildIndexPath(ResamplingMethod.Permutation, nets.Length, rng)),
                "Gleiche Trades, andere Reihenfolge: Endnetto unverändert, nur Pfad und Drawdown variieren."));
            methods.Add(Run("boot", "Bootstrap (Trades mit Zurücklegen)", "Trade", nets.Length, rng => Expand(nets, Resampling.BuildIndexPath(ResamplingMethod.MovingBlock, nets.Length, rng, nets.Length, 1)),
                "Trades unabhängig gezogen; zerstört Abhängigkeiten innerhalb eines Tages."));
            methods.Add(Run("dayblock", "Block-Bootstrap (Handelstage)", "Handelstag", dayNets.Length, rng =>
            {
                var path = Resampling.BuildIndexPath(ResamplingMethod.MovingBlock, dayNets.Length, rng, dayNets.Length, 1);
                return path.Select(i => dayNets[i].Sum()).ToArray();
            }, "Ganze Handelstage (auch ohne Trade) gezogen; erhält Abhängigkeiten zwischen London und NY desselben Tages."));
        }
        return new NyPocMonteCarlo(seed, iterations, obsNet, obsDd, methods, new[]
        {
            $"{iterations:N0} Läufe je Verfahren, Seed {seed} (deterministisch, TradingBot.Quant.DeterministicRng).",
            "Grundlage: die Trades des 1-MNQ-Basislaufs (max. 1 Position) nach Kosten; Drawdown = geschlossene Equity in USD.",
            "Resampling ersetzt keine neuen Daten: Verteilungen beschreiben die Streuung DIESER Stichprobe, nicht die Zukunft.",
            "Auswahlbias (ny-poc aus vielen Kombinationen gewählt) ist im Monte Carlo nicht enthalten – siehe Auswahlbias-Prüfung.",
        });

        NyPocMcMethod Run(string key, string label, string unit, int steps, Func<DeterministicRng, double[]> draw, string note)
        {
            var rng = new DeterministicRng(seed + key switch { "perm" => 1, "boot" => 2, _ => 3 });   // fest je Verfahren (string.GetHashCode ist je Prozess zufällig)
            var finals = new double[iterations]; var dds = new double[iterations];
            int fanN = Math.Min(steps, 120);
            var fanX = Enumerable.Range(0, fanN + 1).Select(k => (int)Math.Round(k * (double)steps / fanN)).Distinct().ToArray();
            var cols = fanX.Select(_ => new double[iterations]).ToArray();
            for (int it = 0; it < iterations; it++)
            {
                var s = draw(rng);
                double eq = 0, pk = 0, d = 0; int fi = 0;
                if (fanX[0] == 0) cols[fi++][it] = 0;
                for (int k = 0; k < s.Length; k++)
                {
                    eq += s[k]; if (eq > pk) pk = eq; if (pk - eq > d) d = pk - eq;
                    while (fi < fanX.Length && fanX[fi] == k + 1) cols[fi++][it] = eq;
                }
                while (fi < fanX.Length) cols[fi++][it] = eq;
                finals[it] = eq; dds[it] = d;
            }
            NyPocDist Dist(double[] v) => new(R2(Stats.Percentile(v, 0.05)), R2(Stats.Percentile(v, 0.25)), R2(Stats.Percentile(v, 0.50)), R2(Stats.Percentile(v, 0.75)),
                R2(Stats.Percentile(v, 0.95)), R2(Stats.Percentile(v, 0.99)), R2(v.Average()));
            return new NyPocMcMethod(key, label, unit, iterations, steps, Dist(finals), Dist(dds), Math.Round((decimal)finals.Count(x => x < 0) * 100m / iterations, 2),
                Math.Round((decimal)dds.Count(x => x > (double)obsDd) * 100m / iterations, 2), fanX,
                cols.Select(c => R2(Stats.Percentile(c, 0.05))).ToList(), cols.Select(c => R2(Stats.Percentile(c, 0.25))).ToList(), cols.Select(c => R2(Stats.Percentile(c, 0.50))).ToList(),
                cols.Select(c => R2(Stats.Percentile(c, 0.75))).ToList(), cols.Select(c => R2(Stats.Percentile(c, 0.95))).ToList(), Hist(dds, 30), Hist(finals, 30), note);
        }
    }

    private static double[] Expand(double[] src, int[] path) { var r = new double[path.Length]; for (int i = 0; i < path.Length; i++) r[i] = src[path[i]]; return r; }

    private static List<NyPocHistBin> Hist(double[] v, int bins)
    {
        double lo = v.Min(), hi = v.Max();
        if (hi - lo < 1e-9) return new() { new(R2(lo), R2(hi), v.Length) };
        double w = (hi - lo) / bins; var c = new int[bins];
        foreach (var x in v) c[Math.Min(bins - 1, (int)((x - lo) / w))]++;
        return Enumerable.Range(0, bins).Select(i => new NyPocHistBin(R2(lo + i * w), R2(lo + (i + 1) * w), c[i])).ToList();
    }

    // ------------------------------------------------------------------ Auswahlbias
    /// <summary>Eine Kandidatenzelle des Auswahl-Laufs: Trades (Netto) mit Handelstag.</summary>
    public sealed record Cell(string Key, bool Pairwise, IReadOnlyList<(string Day, decimal Net)> Trades);

    /// <summary>
    /// Auswahlbias über alle Zellen mit mindestens <paramref name="minTrades"/> Trades: einseitiger t-Test je Zelle (H0: Erwartungswert ≤ 0),
    /// Bonferroni, Holm, Benjamini-Hochberg und ein White-Reality-Check-Bootstrap (Handelstage mit Zurücklegen, alle Zellen gemeinsam,
    /// zentrierte Statistik) für die Frage: Wie oft wäre die beste Zelle unter H0 mindestens so gut wie der Kandidat?
    /// </summary>
    public static NyPocSelectionBias SelectionBias(string sourceRun, IReadOnlyList<Cell> all, string candidate, int minTrades = 30, int iterations = 5000, int seed = 20261206)
    {
        var cells = all.Where(c => c.Trades.Count >= minTrades).ToList();
        var days = cells.SelectMany(c => c.Trades.Select(t => t.Day)).Distinct().OrderBy(d => d, StringComparer.Ordinal).ToList();
        var dIdx = days.Select((d, i) => (d, i)).ToDictionary(x => x.d, x => x.i);
        int K = cells.Count, D = days.Count;
        var sum = new double[K][]; var cnt = new int[K][]; var mean = new double[K]; var se = new double[K]; var tStat = new double[K];
        for (int k = 0; k < K; k++)
        {
            sum[k] = new double[D]; cnt[k] = new int[D];
            var v = cells[k].Trades.Select(t => (double)t.Net).ToList();
            foreach (var (d, nt) in cells[k].Trades) { sum[k][dIdx[d]] += (double)nt; cnt[k][dIdx[d]]++; }
            mean[k] = v.Average();
            double sd = Stats.StdDevSample(v) ?? 0;
            se[k] = sd > 0 ? sd / Math.Sqrt(v.Count) : double.PositiveInfinity;
            tStat[k] = se[k] > 0 && double.IsFinite(se[k]) ? mean[k] / se[k] : 0;
        }
        var p = tStat.Select(t => 1 - Stats.NormalCdf(t)).ToArray();
        int ci = cells.FindIndex(c => c.Key == candidate);
        var notes = new List<string>();
        if (ci < 0) return new NyPocSelectionBias(sourceRun, K, cells.Count(c => c.Pairwise), minTrades, candidate, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 0, 1, 0, 0,
            Array.Empty<NyPocCellStat>(), new[] { "Kandidatenzelle nicht gefunden." });
        // Holm / BH für den Kandidaten
        var order = Enumerable.Range(0, K).OrderBy(k => p[k]).ToList();
        int rank = order.IndexOf(ci) + 1;
        double holm = 0; for (int j = 0; j < rank; j++) holm = Math.Max(holm, Math.Min(1, (K - j) * p[order[j]]));
        double bh = 1; for (int j = K - 1; j >= rank - 1; j--) bh = Math.Min(bh, Math.Min(1, p[order[j]] * K / (j + 1)));
        // Reality Check: Tage gemeinsam ziehen, zentrierte t* je Zelle, Maximum
        var rng = new DeterministicRng(seed);
        var maxT = new double[iterations];
        var bs = new double[K]; var bc = new int[K];
        for (int it = 0; it < iterations; it++)
        {
            Array.Clear(bs); Array.Clear(bc);
            var path = Resampling.BuildIndexPath(ResamplingMethod.MovingBlock, D, rng, D, 1);
            foreach (var d in path) for (int k = 0; k < K; k++) { if (cnt[k][d] == 0) continue; bs[k] += sum[k][d]; bc[k] += cnt[k][d]; }
            double mx = double.NegativeInfinity;
            for (int k = 0; k < K; k++)
            {
                if (bc[k] == 0 || !double.IsFinite(se[k])) continue;
                double tk = (bs[k] / bc[k] - mean[k]) / se[k];
                if (tk > mx) mx = tk;
            }
            maxT[it] = mx;
        }
        double rc = maxT.Count(x => x >= tStat[ci]) / (double)iterations;
        notes.Add($"Familie: alle Zellen des Laufs {sourceRun} mit ≥ {minTrades} Trades (Variante × Exit × Modus × Session × Setup × POI-Typ, inkl. „alle“). Viele Zellen überlappen (verschachtelt) – der Bootstrap zieht deshalb Handelstage für alle Zellen gemeinsam.");
        notes.Add("t-Test mit Normalapproximation, einseitig. Bonferroni/Holm kontrollieren die Fehlerrate für mindestens einen Fehlalarm (FWER), Benjamini-Hochberg die Falschentdeckungsrate (FDR).");
        notes.Add("Reality Check (White 2000) in vereinfachter Form: Anteil der Bootstrap-Läufe, in denen die BESTE zentrierte Zelle die t-Statistik des Kandidaten erreicht.");
        return new NyPocSelectionBias(sourceRun, K, cells.Count(c => c.Pairwise), minTrades, candidate, cells[ci].Trades.Count, R2(mean[ci]), R2(tStat[ci]),
            Math.Round((decimal)p[ci], 5), Math.Round((decimal)Math.Min(1, p[ci] * K), 4), Math.Round((decimal)holm, 4), Math.Round((decimal)bh, 4), rank,
            p.Count(x => x < 0.05), Math.Round(0.05m * K, 1), iterations, Math.Round((decimal)rc, 4), R2(Stats.Percentile(maxT, 0.95)), R2(Stats.Percentile(maxT, 0.99)),
            order.Take(10).Select(k => new NyPocCellStat(cells[k].Key, cells[k].Trades.Count, R2(mean[k]), R2(tStat[k]), Math.Round((decimal)p[k], 5))).ToList(), notes);
    }
}
