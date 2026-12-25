namespace TradingBot.Pulse24;

public sealed record Pulse24Metrics
{
    public int TradingDays { get; init; }
    public int Trades { get; init; }
    public double TradesPerDay { get; init; }
    public int Long { get; init; }
    public int Short { get; init; }
    public double HitRate { get; init; }
    public double ProfitFactor { get; init; }
    public double NetUsd { get; init; }
    public double GrossTicksSum { get; init; }
    public double ExpectancyUsd { get; init; }
    public double MedianUsd { get; init; }
    public double AvgWinUsd { get; init; }
    public double AvgLossUsd { get; init; }
    public double MaxDrawdownUsd { get; init; }
    public double WorstIntradayDrawdownUsd { get; init; }
    public int LongestLosingStreak { get; init; }
    public double AvgMfeTicks { get; init; }
    public double AvgMaeTicks { get; init; }
    public double AvgHoldMinutes { get; init; }
    public double TimeInMarketPct { get; init; }
    public int DaysWithoutTrade { get; init; }
    public double NetWithoutBest3Days { get; init; }
    public double NetWithoutBest5Days { get; init; }
    public double NetWithoutBest10Days { get; init; }
    public int AmbiguousBars { get; init; }
    public Dictionary<string, double> NetBySegment { get; init; } = new();
    public Dictionary<string, int> CountBySegment { get; init; } = new();
    public Dictionary<string, double> NetByMonth { get; init; } = new();
    public Dictionary<string, double> NetByWeekday { get; init; } = new();
    public Dictionary<string, double> NetByHourCt { get; init; } = new();
    public Dictionary<string, int> ExitReasons { get; init; } = new();
    public double BestDayUsd { get; init; }
    public double WorstDayUsd { get; init; }
    public double BestTradeUsd { get; init; }
    public double WorstTradeUsd { get; init; }
}

public static class Pulse24Stats
{
    public static Pulse24Metrics Compute(IReadOnlyList<TradeResult> t, IReadOnlyCollection<DateOnly> tradingDays, CmeEquityCalendar cal)
    {
        var n = t.Count;
        var wins = t.Where(x => x.NetUsd > 0).ToList(); var losses = t.Where(x => x.NetUsd <= 0).ToList();
        double gp = wins.Sum(x => x.NetUsd), gl = -losses.Sum(x => x.NetUsd);
        var byDay = DayPnl(t);
        double eq = 0, peak = 0, dd = 0; int streak = 0, maxStreak = 0;
        foreach (var x in t.OrderBy(x => x.ExitUtc))
        {
            eq += x.NetUsd; peak = Math.Max(peak, eq); dd = Math.Max(dd, peak - eq);
            streak = x.NetUsd <= 0 ? streak + 1 : 0; maxStreak = Math.Max(maxStreak, streak);
        }
        double worstIntra = 0;
        foreach (var g in t.GroupBy(x => x.TradingDay))
        {
            double e = 0, pk = 0, d = 0;
            foreach (var x in g.OrderBy(x => x.ExitUtc)) { e += x.NetUsd; pk = Math.Max(pk, e); d = Math.Max(d, pk - e); }
            worstIntra = Math.Max(worstIntra, d);
        }
        var sortedDays = byDay.Values.OrderByDescending(v => v).ToList();
        double Without(int k) => sortedDays.Skip(k).Sum();
        var totalMinutes = tradingDays.Count * 23.0 * 60;
        return new Pulse24Metrics
        {
            TradingDays = tradingDays.Count,
            Trades = n,
            TradesPerDay = tradingDays.Count == 0 ? 0 : (double)n / tradingDays.Count,
            Long = t.Count(x => x.Direction > 0), Short = t.Count(x => x.Direction < 0),
            HitRate = n == 0 ? 0 : (double)wins.Count / n,
            ProfitFactor = gl == 0 ? (gp > 0 ? double.PositiveInfinity : 0) : gp / gl,
            NetUsd = t.Sum(x => x.NetUsd),
            GrossTicksSum = t.Sum(x => x.GrossTicks),
            ExpectancyUsd = n == 0 ? 0 : t.Average(x => x.NetUsd),
            MedianUsd = n == 0 ? 0 : Pulse24Core.Median(t.Select(x => x.NetUsd)),
            AvgWinUsd = wins.Count == 0 ? 0 : wins.Average(x => x.NetUsd),
            AvgLossUsd = losses.Count == 0 ? 0 : losses.Average(x => x.NetUsd),
            MaxDrawdownUsd = dd, WorstIntradayDrawdownUsd = worstIntra, LongestLosingStreak = maxStreak,
            AvgMfeTicks = n == 0 ? 0 : t.Average(x => x.MfeTicks), AvgMaeTicks = n == 0 ? 0 : t.Average(x => x.MaeTicks),
            AvgHoldMinutes = n == 0 ? 0 : t.Average(x => x.HoldMinutes),
            TimeInMarketPct = totalMinutes == 0 ? 0 : 100.0 * t.Sum(x => x.HoldMinutes) / totalMinutes,
            DaysWithoutTrade = tradingDays.Count(d => !byDay.ContainsKey(d)),
            NetWithoutBest3Days = Without(3), NetWithoutBest5Days = Without(5), NetWithoutBest10Days = Without(10),
            AmbiguousBars = t.Count(x => x.Ambiguous),
            NetBySegment = t.GroupBy(x => x.Segment.ToString()).ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.NetUsd), 2)),
            CountBySegment = t.GroupBy(x => x.Segment.ToString()).ToDictionary(g => g.Key, g => g.Count()),
            NetByMonth = t.GroupBy(x => x.TradingDay.ToString("yyyy-MM")).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.NetUsd), 2)),
            NetByWeekday = t.GroupBy(x => x.TradingDay.DayOfWeek.ToString()).ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.NetUsd), 2)),
            NetByHourCt = t.GroupBy(x => cal.ToCt(x.EntryUtc).Hour.ToString("00")).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.NetUsd), 2)),
            ExitReasons = t.GroupBy(x => x.ExitReason).ToDictionary(g => g.Key, g => g.Count()),
            BestDayUsd = byDay.Count == 0 ? 0 : byDay.Values.Max(), WorstDayUsd = byDay.Count == 0 ? 0 : byDay.Values.Min(),
            BestTradeUsd = n == 0 ? 0 : t.Max(x => x.NetUsd), WorstTradeUsd = n == 0 ? 0 : t.Min(x => x.NetUsd),
        };
    }

    public static Dictionary<DateOnly, double> DayPnl(IEnumerable<TradeResult> t) =>
        t.GroupBy(x => x.TradingDay).ToDictionary(g => g.Key, g => g.Sum(x => x.NetUsd));

    /// <summary>
    /// Einseitiger Tages-Block-Bootstrap: H0 Mittel je Handelstag = 0 (Tages-PnL zentriert), p = Anteil der Resamples mit Mittel ≥ beobachtet.
    /// Tage ohne Trade zählen mit 0.
    /// </summary>
    public static double DayBootstrapP(IReadOnlyCollection<DateOnly> days, IReadOnlyList<TradeResult> t, int b, int seed)
    {
        var map = DayPnl(t);
        var x = days.Select(d => map.TryGetValue(d, out var v) ? v : 0).ToArray();
        if (x.Length == 0) return 1;
        var mean = x.Average();
        var c = x.Select(v => v - mean).ToArray();
        var rng = new Random(seed); int ge = 0;
        for (var k = 0; k < b; k++)
        {
            double s = 0;
            for (var i = 0; i < c.Length; i++) s += c[rng.Next(c.Length)];
            if (s / c.Length >= mean) ge++;
        }
        return (ge + 1.0) / (b + 1.0);
    }

    /// <summary>Monte Carlo mit Tagesstruktur: Tages-PnL mit Zurücklegen zu Pfaden der Länge <paramref name="pathDays"/>; Quantile von Netto und Max-DD.</summary>
    public static (double P5Net, double MedianNet, double P95Net, double MedianDd, double P95Dd, double ProbLoss) MonteCarlo(
        IReadOnlyCollection<DateOnly> days, IReadOnlyList<TradeResult> t, int paths, int pathDays, int seed)
    {
        var map = DayPnl(t);
        var x = days.Select(d => map.TryGetValue(d, out var v) ? v : 0).ToArray();
        if (x.Length == 0) return (0, 0, 0, 0, 0, 0);
        var rng = new Random(seed); var nets = new double[paths]; var dds = new double[paths];
        for (var p = 0; p < paths; p++)
        {
            double e = 0, pk = 0, dd = 0;
            for (var i = 0; i < pathDays; i++) { e += x[rng.Next(x.Length)]; pk = Math.Max(pk, e); dd = Math.Max(dd, pk - e); }
            nets[p] = e; dds[p] = dd;
        }
        Array.Sort(nets); Array.Sort(dds);
        return (nets[(int)(0.05 * paths)], nets[paths / 2], nets[(int)(0.95 * paths)], dds[paths / 2], dds[(int)(0.95 * paths)], nets.Count(v => v < 0) / (double)paths);
    }

    /// <summary>Holm-Korrektur: liefert adjustierte p-Werte in Eingabereihenfolge, mit fester Testanzahl m (≥ Anzahl der Werte).</summary>
    public static double[] Holm(IReadOnlyList<double> p, int m)
    {
        var order = Enumerable.Range(0, p.Count).OrderBy(i => p[i]).ToArray();
        var adj = new double[p.Count]; double run = 0;
        for (var r = 0; r < order.Length; r++)
        {
            var v = Math.Min(1, (m - r) * p[order[r]]);
            run = Math.Max(run, v); adj[order[r]] = run;
        }
        return adj;
    }
}
