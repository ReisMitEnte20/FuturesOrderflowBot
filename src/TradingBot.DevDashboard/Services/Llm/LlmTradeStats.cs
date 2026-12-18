namespace TradingBot.DevDashboard.Services.Llm;

/// <summary>Einheitliche Sicht auf einen abgeschlossenen Trade (aus Backtesting-Bericht, Session- oder MTF-Lauf). Zeiten UTC.</summary>
public sealed record LlmTrade(int Index, DateTimeOffset? EntryUtc, DateTimeOffset? ExitUtc, string Side, decimal Net,
    decimal? Gross = null, decimal? Fees = null, string? Session = null, string? ExitReason = null, double? Mae = null, double? Mfe = null);

public sealed record LlmGroupStat(string Key, int Trades, decimal Net, double? WinRate, double? ProfitFactor, decimal? AvgTrade);
public sealed record LlmTradeRef(int Index, string? EntryUtc, string Side, decimal Net, string? Session, string? ExitReason);
public sealed record LlmDayStats(int Days, double PositiveDayShare, decimal AvgDay, string? BestDay, decimal? BestDayNet, string? WorstDay, decimal? WorstDayNet);

/// <summary>Trade-Statistik eines Laufs, berechnet aus ALLEN Trades (nicht aus einer Stichprobe). Beträge in USD nach Fees/Slippage.</summary>
public sealed record LlmTradeStatistics
{
    public string Basis { get; init; } = "";
    public int Trades { get; init; }
    public int Wins { get; init; }
    public int Losses { get; init; }
    public int Breakeven { get; init; }
    public double? WinRate { get; init; }
    public decimal NetPnL { get; init; }
    public decimal? GrossPnL { get; init; }
    public decimal? Fees { get; init; }
    public decimal? AvgWin { get; init; }
    public decimal? AvgLoss { get; init; }
    public double? Payoff { get; init; }
    public double? ProfitFactor { get; init; }
    public decimal? Expectancy { get; init; }
    public decimal? MedianTrade { get; init; }
    public decimal? StdDevTrade { get; init; }
    public decimal? LargestWin { get; init; }
    public decimal? LargestLoss { get; init; }
    public int MaxConsecutiveWins { get; init; }
    public int MaxConsecutiveLosses { get; init; }
    /// <summary>Größter Rückgang der Kapitalkurve aus geschlossenen Trades (vom Hoch, Start 0).</summary>
    public decimal MaxDrawdown { get; init; }
    public double? NetToMaxDrawdown { get; init; }
    public double? AvgHoldingMinutes { get; init; }
    public double? MedianHoldingMinutes { get; init; }
    public double? AvgMae { get; init; }
    public double? AvgMfe { get; init; }
    /// <summary>Anteil der 5 besten Trades am Netto (nur bei positivem Netto) – hoch = Ergebnis hängt an wenigen Trades.</summary>
    public double? Top5ShareOfNet { get; init; }
    public string? FirstTradeUtc { get; init; }
    public string? LastTradeUtc { get; init; }
    public LlmDayStats? Days { get; init; }
    public IReadOnlyList<LlmGroupStat> BySide { get; init; } = Array.Empty<LlmGroupStat>();
    public IReadOnlyList<LlmGroupStat> BySession { get; init; } = Array.Empty<LlmGroupStat>();
    public IReadOnlyList<LlmGroupStat> ByExitReason { get; init; } = Array.Empty<LlmGroupStat>();
    public IReadOnlyList<LlmGroupStat> ByMonth { get; init; } = Array.Empty<LlmGroupStat>();
    public IReadOnlyList<LlmGroupStat> ByWeekdayUtc { get; init; } = Array.Empty<LlmGroupStat>();
    public IReadOnlyList<LlmGroupStat> ByEntryHourUtc { get; init; } = Array.Empty<LlmGroupStat>();
    public IReadOnlyList<LlmTradeRef> Best { get; init; } = Array.Empty<LlmTradeRef>();
    public IReadOnlyList<LlmTradeRef> Worst { get; init; } = Array.Empty<LlmTradeRef>();
    public string Note { get; init; } = "";
}

public static class LlmTradeStats
{
    private static readonly string[] WeekdaysDe = { "So", "Mo", "Di", "Mi", "Do", "Fr", "Sa" };

    public static LlmTradeStatistics Compute(IReadOnlyList<LlmTrade> trades, string basis = "", int topN = 5)
    {
        var note = "Aus allen Trades berechnet. Zeiten UTC; Tage/Monate/Wochentage nach Ausstieg (Wochentag/Stunde nach Einstieg). " +
                   "Beträge in USD nach Fees/Slippage; Drawdown aus geschlossenen Trades (ohne offene Bewertung).";
        if (trades.Count == 0) return new LlmTradeStatistics { Basis = basis, Note = note };

        var ordered = trades.OrderBy(t => t.ExitUtc ?? t.EntryUtc ?? DateTimeOffset.MinValue).ThenBy(t => t.Index).ToList();
        var nets = ordered.Select(t => t.Net).ToList();
        var wins = nets.Where(n => n > 0).ToList();
        var losses = nets.Where(n => n < 0).ToList();
        decimal net = nets.Sum();
        decimal grossWin = wins.Sum(), grossLoss = -losses.Sum();

        // Serien und Drawdown in zeitlicher Reihenfolge.
        int curW = 0, curL = 0, maxW = 0, maxL = 0;
        decimal equity = 0, peak = 0, maxDd = 0;
        foreach (var n in nets)
        {
            if (n > 0) { curW++; curL = 0; } else if (n < 0) { curL++; curW = 0; } else { curW = 0; curL = 0; }
            maxW = Math.Max(maxW, curW); maxL = Math.Max(maxL, curL);
            equity += n; peak = Math.Max(peak, equity); maxDd = Math.Max(maxDd, peak - equity);
        }

        var holds = ordered.Where(t => t.EntryUtc is not null && t.ExitUtc is not null)
            .Select(t => (t.ExitUtc!.Value - t.EntryUtc!.Value).TotalMinutes).Where(m => m >= 0).ToList();
        var sortedNets = nets.OrderBy(n => n).ToList();
        decimal mean = net / nets.Count;
        decimal? std = nets.Count > 1
            ? (decimal)Math.Sqrt(nets.Sum(n => Math.Pow((double)(n - mean), 2)) / (nets.Count - 1)) : null;

        var byDay = ordered.Where(t => (t.ExitUtc ?? t.EntryUtc) is not null)
            .GroupBy(t => (t.ExitUtc ?? t.EntryUtc)!.Value.UtcDateTime.ToString("yyyy-MM-dd"))
            .Select(g => (Day: g.Key, Net: g.Sum(x => x.Net))).ToList();
        LlmDayStats? days = byDay.Count == 0 ? null : new LlmDayStats(byDay.Count,
            Math.Round(byDay.Count(d => d.Net > 0) / (double)byDay.Count, 3), R(byDay.Average(d => d.Net)),
            byDay.MaxBy(d => d.Net).Day, R(byDay.Max(d => d.Net)), byDay.MinBy(d => d.Net).Day, R(byDay.Min(d => d.Net)));

        double? top5 = net > 0 ? Math.Round((double)(nets.OrderByDescending(n => n).Take(topN).Sum() / net), 3) : null;

        return new LlmTradeStatistics
        {
            Basis = basis,
            Trades = nets.Count,
            Wins = wins.Count,
            Losses = losses.Count,
            Breakeven = nets.Count - wins.Count - losses.Count,
            WinRate = Math.Round(wins.Count / (double)nets.Count, 3),
            NetPnL = R(net),
            GrossPnL = ordered.All(t => t.Gross is not null) ? R(ordered.Sum(t => t.Gross!.Value)) : null,
            Fees = ordered.All(t => t.Fees is not null) ? R(ordered.Sum(t => t.Fees!.Value)) : null,
            AvgWin = wins.Count > 0 ? R(wins.Average()) : null,
            AvgLoss = losses.Count > 0 ? R(losses.Average()) : null,
            Payoff = wins.Count > 0 && losses.Count > 0 ? Math.Round((double)(wins.Average() / -losses.Average()), 3) : null,
            ProfitFactor = grossLoss > 0 ? Math.Round((double)(grossWin / grossLoss), 3) : null,
            Expectancy = R(mean),
            MedianTrade = R(Median(sortedNets)),
            StdDevTrade = std is null ? null : R(std.Value),
            LargestWin = wins.Count > 0 ? R(wins.Max()) : null,
            LargestLoss = losses.Count > 0 ? R(losses.Min()) : null,
            MaxConsecutiveWins = maxW,
            MaxConsecutiveLosses = maxL,
            MaxDrawdown = R(maxDd),
            NetToMaxDrawdown = maxDd > 0 ? Math.Round((double)(net / maxDd), 3) : null,
            AvgHoldingMinutes = holds.Count > 0 ? Math.Round(holds.Average(), 1) : null,
            MedianHoldingMinutes = holds.Count > 0 ? Math.Round(MedianD(holds.OrderBy(x => x).ToList()), 1) : null,
            AvgMae = Avg(ordered.Select(t => t.Mae)),
            AvgMfe = Avg(ordered.Select(t => t.Mfe)),
            Top5ShareOfNet = top5,
            FirstTradeUtc = Iso(ordered[0].EntryUtc ?? ordered[0].ExitUtc),
            LastTradeUtc = Iso(ordered[^1].ExitUtc ?? ordered[^1].EntryUtc),
            Days = days,
            BySide = Group(ordered, t => Norm(t.Side)),
            BySession = Group(ordered.Where(t => !string.IsNullOrWhiteSpace(t.Session)).ToList(), t => t.Session!),
            ByExitReason = Group(ordered.Where(t => !string.IsNullOrWhiteSpace(t.ExitReason)).ToList(), t => t.ExitReason!),
            ByMonth = Group(ordered.Where(t => (t.ExitUtc ?? t.EntryUtc) is not null).ToList(),
                t => (t.ExitUtc ?? t.EntryUtc)!.Value.UtcDateTime.ToString("yyyy-MM"), byKey: true),
            ByWeekdayUtc = Group(ordered.Where(t => t.EntryUtc is not null).ToList(),
                t => $"{(int)t.EntryUtc!.Value.UtcDateTime.DayOfWeek}-{WeekdaysDe[(int)t.EntryUtc!.Value.UtcDateTime.DayOfWeek]}", byKey: true),
            ByEntryHourUtc = Group(ordered.Where(t => t.EntryUtc is not null).ToList(),
                t => t.EntryUtc!.Value.UtcDateTime.Hour.ToString("00"), byKey: true),
            Best = ordered.OrderByDescending(t => t.Net).Take(topN).Select(Ref).ToList(),
            Worst = ordered.OrderBy(t => t.Net).Take(topN).Select(Ref).ToList(),
            Note = note,
        };
    }

    private static IReadOnlyList<LlmGroupStat> Group(IReadOnlyList<LlmTrade> trades, Func<LlmTrade, string> key, bool byKey = false)
    {
        var g = trades.GroupBy(key).Select(x =>
        {
            var n = x.Select(t => t.Net).ToList();
            decimal w = n.Where(v => v > 0).Sum(), l = -n.Where(v => v < 0).Sum();
            return new LlmGroupStat(x.Key, n.Count, R(n.Sum()), Math.Round(n.Count(v => v > 0) / (double)n.Count, 3),
                l > 0 ? Math.Round((double)(w / l), 3) : null, R(n.Average()));
        });
        return (byKey ? g.OrderBy(x => x.Key, StringComparer.Ordinal) : g.OrderByDescending(x => x.Trades)).ToList();
    }

    private static string Norm(string side) => side.Trim().ToLowerInvariant() switch
    {
        "long" or "buy" or "kauf" => "Long",
        "short" or "sell" or "verkauf" => "Short",
        var s => s.Length == 0 ? "?" : side.Trim(),
    };

    private static LlmTradeRef Ref(LlmTrade t) => new(t.Index, Iso(t.EntryUtc), Norm(t.Side), R(t.Net), t.Session, t.ExitReason);
    private static decimal R(decimal v) => Math.Round(v, 2);
    private static string? Iso(DateTimeOffset? t) => t?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm'Z'");
    private static double? Avg(IEnumerable<double?> v) { var l = v.Where(x => x is not null).Select(x => x!.Value).ToList(); return l.Count > 0 ? Math.Round(l.Average(), 2) : null; }
    private static decimal Median(List<decimal> s) => s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
    private static double MedianD(List<double> s) => s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;

    /// <summary>Zeitangabe aus Lauf-Daten lesen (ISO-Text oder Unix-Millisekunden).</summary>
    public static DateTimeOffset? ParseTime(string? iso) =>
        DateTimeOffset.TryParse(iso, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var t) ? t : null;

    public static DateTimeOffset? FromUnixMs(long ms) => ms > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
}
