namespace TradingBot.Backtesting.PropFirm;

// LucidFlex Adaptive Trader V3 (docs/LUCID_V3_FREEZE.md): reine Hilfsfunktionen – Gründe je Fenster (feste Priorität),
// Block-Bootstrap-Pfade, gepaarter Block-Bootstrap-Test, Holm-Korrektur, Max. Drawdown. Keine Orders, keine Daten-I/O.

/// <summary>Kennzahlen eines Kontofensters für die Grundklassifikation (alle USD bei der gewählten Kontraktzahl).</summary>
public sealed record V3WindowFacts(string Status, decimal Profit, decimal Required, int TradingDays, int MinTradingDays, decimal ProfitTarget, decimal Costs,
    decimal BlockedNet, int Signals, decimal ExpectancyPerSignal, int WinDays);

public static class LucidV3Analytics
{
    public const string Passed = "bestanden";
    public static readonly string[] ReasonOrder = { Passed, "6", "7", "4", "5", "1", "2", "3" };
    public static readonly IReadOnlyDictionary<string, string> ReasonText = new Dictionary<string, string>
    {
        [Passed] = "bestanden",
        ["1"] = "zu wenige Signale",
        ["2"] = "zu wenige Gewinntage",
        ["3"] = "Erwartung zu niedrig",
        ["4"] = "Handelskosten zu hoch",
        ["5"] = "Handelstage zu früh beendet",
        ["6"] = "Verluste zu groß",
        ["7"] = "Consistency blockiert",
        ["8"] = "fehlende historische Daten",
    };

    /// <summary>Alle zutreffenden Gründe (Mehrfach-Kennzeichen) in fester Prioritätsreihenfolge; der erste ist der Hauptgrund.</summary>
    public static List<string> Reasons(V3WindowFacts f)
    {
        var r = new List<string>();
        if (f.Status == LucidTraderEngine.Passed) { r.Add(Passed); return r; }
        if (f.Status == LucidTraderEngine.Failed) r.Add("6");
        if (f.Profit >= f.ProfitTarget && (f.Profit < f.Required || f.TradingDays < f.MinTradingDays)) r.Add("7");
        if (f.Costs > 0 && f.Profit + f.Costs >= f.Required) r.Add("4");
        if (f.BlockedNet > 0 && f.Profit + f.BlockedNet >= f.Required) r.Add("5");
        if (f.Signals * f.ExpectancyPerSignal < f.ProfitTarget) r.Add("1");
        if (f.WinDays < 3) r.Add("2");
        if (r.Count == 0 || r.All(x => x == "6")) r.Add("3");
        return r;
    }

    /// <summary>Zirkuläre Block-Ziehung: Indizes 0..n−1, Blöcke zusammenhängender Tage der Länge <paramref name="block"/>, Pfadlänge <paramref name="len"/>.</summary>
    public static int[] BlockPath(Random rng, int n, int len, int block)
    {
        var res = new int[len]; int k = 0;
        while (k < len)
        {
            int s = rng.Next(n);
            for (int j = 0; j < block && k < len; j++) res[k++] = (s + j) % n;
        }
        return res;
    }

    /// <summary>
    /// Gepaarter Block-Bootstrap, einseitig (H1: mittlere tägliche Differenz &gt; 0). Ziehung der zentrierten Differenzen in zirkulären Blöcken;
    /// p = (1 + #{Mittel* ≥ beobachtet}) / (1 + B).
    /// </summary>
    public static double BootstrapP(IReadOnlyList<decimal> diff, int resamples, int block, int seed)
    {
        int n = diff.Count;
        if (n == 0) return 1.0;
        double mean = diff.Sum(x => (double)x) / n;
        var c = diff.Select(x => (double)x - mean).ToArray();
        var rng = new Random(seed); int hits = 0;
        for (int b = 0; b < resamples; b++)
        {
            var idx = BlockPath(rng, n, n, block);
            double m = 0; foreach (var i in idx) m += c[i];
            if (m / n >= mean) hits++;
        }
        return (1.0 + hits) / (1.0 + resamples);
    }

    /// <summary>Holm-Bonferroni: angepasste p-Werte (monoton, ≤ 1) in Eingangsreihenfolge.</summary>
    public static double[] Holm(IReadOnlyList<double> p)
    {
        int m = p.Count;
        var order = Enumerable.Range(0, m).OrderBy(i => p[i]).ToArray();
        var adj = new double[m]; double run = 0;
        for (int k = 0; k < m; k++)
        {
            run = Math.Max(run, Math.Min(1.0, (m - k) * p[order[k]]));
            adj[order[k]] = run;
        }
        return adj;
    }

    /// <summary>Max. Drawdown einer Folge realisierter Netto-Ergebnisse (in Reihenfolge).</summary>
    public static decimal MaxDd(IEnumerable<decimal> nets)
    {
        decimal eq = 0, peak = 0, dd = 0;
        foreach (var x in nets) { eq += x; peak = Math.Max(peak, eq); dd = Math.Max(dd, peak - eq); }
        return dd;
    }
}
