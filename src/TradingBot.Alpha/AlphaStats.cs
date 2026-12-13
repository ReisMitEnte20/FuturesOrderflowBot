namespace TradingBot.Alpha;

/// <summary>
/// Statistische Prüfungen für die gesamte Suchfamilie (nicht nur die Besten). Alle Verfahren deterministisch über einen festen Seed.
/// Voraussetzungen werden geprüft; fehlen sie (zu wenige Trades/Blöcke), liefert die Methode null statt einer Scheingenauigkeit.
/// </summary>
public static class AlphaStatsTests
{
    /// <summary>Zweiseitiger Permutationstest auf Mittelwertdifferenz (z. B. Netto je Trade Long vs. Short). null bei &lt; 10 Werten je Gruppe.</summary>
    public static double? PermutationP(IReadOnlyList<double> a, IReadOnlyList<double> b, int n = 10000, int seed = 1)
    {
        if (a.Count < 10 || b.Count < 10) return null;
        var all = a.Concat(b).ToArray(); int na = a.Count;
        double obs = Math.Abs(a.Average() - b.Average());
        var rng = new Random(seed); int hits = 0;
        for (int it = 0; it < n; it++)
        {
            for (int i = all.Length - 1; i > 0; i--) { int j = rng.Next(i + 1); (all[i], all[j]) = (all[j], all[i]); }
            double sa = 0; for (int i = 0; i < na; i++) sa += all[i];
            double sb = 0; for (int i = na; i < all.Length; i++) sb += all[i];
            if (Math.Abs(sa / na - sb / (all.Length - na)) >= obs - 1e-12) hits++;
        }
        return (hits + 1.0) / (n + 1.0);
    }

    /// <summary>Holm-Bonferroni: bereinigte p-Werte (gleiche Reihenfolge wie Eingabe).</summary>
    public static double?[] Holm(IReadOnlyList<double?> p)
    {
        var idx = Enumerable.Range(0, p.Count).Where(i => p[i] is not null).OrderBy(i => p[i]).ToList();
        var res = new double?[p.Count]; double run = 0; int m = idx.Count;
        for (int k = 0; k < m; k++) { run = Math.Max(run, Math.Min(1.0, (m - k) * p[idx[k]]!.Value)); res[idx[k]] = run; }
        return res;
    }

    /// <summary>Benjamini-Hochberg (FDR): bereinigte p-Werte.</summary>
    public static double?[] BenjaminiHochberg(IReadOnlyList<double?> p)
    {
        var idx = Enumerable.Range(0, p.Count).Where(i => p[i] is not null).OrderByDescending(i => p[i]).ToList();
        var res = new double?[p.Count]; int m = idx.Count; double run = 1.0;
        for (int k = 0; k < m; k++) { int rank = m - k; run = Math.Min(run, Math.Min(1.0, p[idx[k]]!.Value * m / rank)); res[idx[k]] = run; }
        return res;
    }

    /// <summary>
    /// Probability of Backtest Overfitting (Bailey, Borwein, López de Prado, Zhu 2017) per CSCV: Matrix Konfigurationen × Blöcke (z. B. Monats-Netto).
    /// Für jede Aufteilung der S Blöcke in zwei Hälften wird die beste Konfiguration im Training gewählt und ihr Rang im Test bestimmt; PBO = Anteil der
    /// Aufteilungen mit Test-Logit ≤ 0. Voraussetzung: ≥ 2 Konfigurationen, gerade S ≥ 4. Leistungsmaß: Summe der Blockwerte (Netto).
    /// </summary>
    public static (double Pbo, int Splits)? Pbo(double[][] perf)
    {
        int nCfg = perf.Length; if (nCfg < 2) return null;
        int s = perf[0].Length; if (s % 2 == 1) s--; if (s < 4) return null;
        var combos = Combos(s, s / 2).ToList();
        int below = 0;
        foreach (var train in combos)
        {
            var test = Enumerable.Range(0, s).Except(train).ToArray();
            int best = 0; double bv = double.MinValue;
            for (int c = 0; c < nCfg; c++) { double v = train.Sum(k => perf[c][k]); if (v > bv) { bv = v; best = c; } }
            var testVals = Enumerable.Range(0, nCfg).Select(c => test.Sum(k => perf[c][k])).ToArray();
            double tb = testVals[best];
            int rank = testVals.Count(v => v < tb) + 1;   // 1 = schlechteste
            double w = rank / (nCfg + 1.0);
            if (Math.Log(w / (1 - w)) <= 0) below++;
        }
        return ((double)below / combos.Count, combos.Count);
    }

    private static IEnumerable<int[]> Combos(int n, int k)
    {
        var c = Enumerable.Range(0, k).ToArray();
        while (true)
        {
            yield return (int[])c.Clone();
            int i = k - 1; while (i >= 0 && c[i] == n - k + i) i--;
            if (i < 0) yield break;
            c[i]++; for (int j = i + 1; j < k; j++) c[j] = c[j - 1] + 1;
        }
    }

    /// <summary>
    /// White Reality Check (stationärer Block-Bootstrap nach Politis-Romano, mittlere Blocklänge L Tage) über die gesamte Familie: H0 = keine Konfiguration
    /// hat positiven Erwartungswert je Tag. p = Anteil Bootstrap-Maxima der zentrierten Mittelwerte ≥ beobachtetes Maximum. Tagesreihen gleicher Länge.
    /// </summary>
    public static double? RealityCheck(double[][] daily, int n = 2000, double meanBlock = 5, int seed = 7)
    {
        int nCfg = daily.Length; if (nCfg == 0) return null;
        int T = daily[0].Length; if (T < 30) return null;
        var mean = daily.Select(d => d.Average()).ToArray();
        double obs = mean.Max() * Math.Sqrt(T);
        var rng = new Random(seed); int hits = 0; var idx = new int[T];
        for (int it = 0; it < n; it++)
        {
            int t = 0;
            while (t < T)
            {
                int start = rng.Next(T);
                do { idx[t++] = start; start = (start + 1) % T; } while (t < T && rng.NextDouble() > 1.0 / meanBlock);
            }
            double mx = double.MinValue;
            for (int c = 0; c < nCfg; c++)
            {
                double s = 0; var d = daily[c];
                for (int k = 0; k < T; k++) s += d[idx[k]];
                mx = Math.Max(mx, (s / T - mean[c]) * Math.Sqrt(T));
            }
            if (mx >= obs) hits++;
        }
        return (hits + 1.0) / (n + 1.0);
    }

    /// <summary>Deflated Sharpe Ratio (Bailey &amp; López de Prado 2014) für die beste von N Konfigurationen; SR je Beobachtung (Tag). null bei T &lt; 30.</summary>
    public static double? DeflatedSharpe(double[] best, int nTrials, double varSrAcrossTrials)
    {
        int T = best.Length; if (T < 30 || nTrials < 1) return null;
        double m = best.Average(), sd = Math.Sqrt(best.Sum(x => (x - m) * (x - m)) / (T - 1)); if (sd <= 0) return null;
        double sr = m / sd;
        double skew = best.Sum(x => Math.Pow((x - m) / sd, 3)) / T, kurt = best.Sum(x => Math.Pow((x - m) / sd, 4)) / T;
        const double g = 0.5772156649;
        double sr0 = Math.Sqrt(Math.Max(varSrAcrossTrials, 0)) * ((1 - g) * InvNorm(1 - 1.0 / nTrials) + g * InvNorm(1 - 1.0 / (nTrials * Math.E)));
        double z = (sr - sr0) * Math.Sqrt(T - 1) / Math.Sqrt(Math.Max(1e-12, 1 - skew * sr + (kurt - 1) / 4 * sr * sr));
        return Norm(z);
    }

    public static double Norm(double z) => 0.5 * (1 + Erf(z / Math.Sqrt(2)));
    private static double Erf(double x)
    {
        double t = 1 / (1 + 0.3275911 * Math.Abs(x));
        double y = 1 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-x * x);
        return x >= 0 ? y : -y;
    }
    public static double InvNorm(double p)
    {
        if (p <= 0) return double.NegativeInfinity; if (p >= 1) return double.PositiveInfinity;
        double lo = -10, hi = 10;
        for (int i = 0; i < 100; i++) { double mid = (lo + hi) / 2; if (Norm(mid) < p) lo = mid; else hi = mid; }
        return (lo + hi) / 2;
    }
}
