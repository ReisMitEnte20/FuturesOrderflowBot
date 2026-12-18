using TradingBot.DevDashboard.Services.Quant.Report;

namespace TradingBot.DevDashboard.Services.Llm;

public sealed record LlmOosFoldRow(int Index, string? TestFrom, string? TestTo, int TestSessions, string? SelectedCandidate,
    IReadOnlyDictionary<string, string>? SelectedParameters, double? TrainValue, decimal? TestNet, int TestTrades, decimal BaseNet, int BaseTrades,
    decimal? TestValue, string? OpenPositionAtTestEnd, string? Note);

/// <summary>Sessions der OOS-Testfenster: eingefrorene Gewinner gegen Basisparameter auf DENSELBEN Sessions.</summary>
public sealed record LlmOosSessionStats(int Sessions, double? OosPositiveShare, double? BasePositiveShare, decimal? OosAvgPerSession,
    decimal? BaseAvgPerSession, int OosBetter, int BaseBetter, int Equal, string? WorstSession, decimal? WorstSessionNet, string? BestSession, decimal? BestSessionNet);

/// <summary>Wie stabil die Parameterwahl über die Folds ist (viele Wechsel = Auswahl folgt Rauschen).</summary>
public sealed record LlmParameterStability(int Folds, int DistinctCandidates, string? MostFrequent, double? MostFrequentShare, int Changes);

/// <summary>Kennzahl im Entwicklungsbereich (Basislauf) gegen OOS; Ratio = OOS / Entwicklung.</summary>
public sealed record LlmMetricCompare(string Metric, double? Development, double? Oos, double? Ratio);

public sealed record LlmOosVariantStats
{
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    public bool Primary { get; init; }
    public string Status { get; init; } = "";
    public string? Reason { get; init; }
    public int Folds { get; init; }
    public int TrainSessions { get; init; }
    public int TestSessions { get; init; }
    public int SessionsNeeded { get; init; }
    public int SessionsAvailable { get; init; }
    public decimal OosNet { get; init; }
    public int OosTrades { get; init; }
    public int OosSessions { get; init; }
    public double OosMaxDrawdown { get; init; }
    public decimal? OosOpenValuation { get; init; }
    public decimal? OosValue { get; init; }
    public int? OosOpenWindowEnds { get; init; }
    public decimal BaseNetSameSessions { get; init; }
    public int BaseTradesSameSessions { get; init; }
    public double BaseMaxDrawdownSameSessions { get; init; }
    public decimal? BaseValueSameSessions { get; init; }
    /// <summary>OOS-Netto minus Basisparameter auf denselben Sessions (positiv = Parameterauswahl hat geholfen).</summary>
    public decimal OosMinusBase { get; init; }
    public LlmOosSessionStats? Sessions { get; init; }
    public LlmParameterStability? ParameterStability { get; init; }
    public IReadOnlyList<LlmOosFoldRow> FoldRows { get; init; } = Array.Empty<LlmOosFoldRow>();
    public int FoldRowsOmitted { get; init; }
    /// <summary>Nur Primärvariante: Statistik aus ALLEN OOS-Trades (alle Testfenster zusammen).</summary>
    public LlmTradeStatistics? TradeStatistics { get; init; }
    /// <summary>Nur Primärvariante: Entwicklungsbereich (Basislauf) gegen OOS je Trade.</summary>
    public IReadOnlyList<LlmMetricCompare> DevelopmentVsOos { get; init; } = Array.Empty<LlmMetricCompare>();
}

public sealed record LlmOosStatistics
{
    public string? PrimaryVariant { get; init; }
    public string SelectionRule { get; init; } = "";
    public string? SelectionMetric { get; init; }
    public int MinTrainTrades { get; init; }
    public int GridSize { get; init; }
    public int DevelopmentSessions { get; init; }
    public int HoldoutSessions { get; init; }
    public string HoldoutNote { get; init; } = "";
    public string? WindowEndRule { get; init; }
    public IReadOnlyList<LlmOosVariantStats> Variants { get; init; } = Array.Empty<LlmOosVariantStats>();
    public string Note { get; init; } =
        "Out-of-Sample = Walk-Forward im Entwicklungsbereich: je Fold Parameter im Training gewählt, im folgenden Testfenster eingefroren gehandelt. " +
        "Der reservierte Holdout ist NICHT enthalten. Netto = geschlossene Trades nach Fees/Slippage; Value = inkl. offener Bewertung am Fensterende. " +
        "Ratio = OOS / Entwicklung (unter 1 = schwächer außerhalb der Stichprobe).";
}

public static class LlmOosStats
{
    public const int MaxFoldRows = 30;

    public static LlmTrade ToTrade(TradeRow t) => new(t.Index,
        LlmTradeStats.ParseTime(t.EntryTimeUtc) ?? LlmTradeStats.FromUnixMs(t.EntryT),
        LlmTradeStats.ParseTime(t.ExitTimeUtc) ?? LlmTradeStats.FromUnixMs(t.ExitT),
        t.Side, t.Net, t.Gross, t.Fees, t.Session, t.ExitReason, t.Mae, t.Mfe);

    /// <summary>OOS-Statistik aus dem gespeicherten Abschnitt; <paramref name="development"/> = Statistik des Basislaufs für den Vergleich.</summary>
    public static LlmOosStatistics? Compute(ReportOosSection? oos, LlmTradeStatistics? development)
    {
        if (oos is null || oos.Variants.Count == 0) return null;
        var primary = oos.PrimaryVariant ?? oos.Variants[0].Key;
        return new LlmOosStatistics
        {
            PrimaryVariant = primary,
            SelectionRule = oos.SelectionRule,
            SelectionMetric = oos.SelectionMetric,
            MinTrainTrades = oos.MinTrainTrades,
            GridSize = oos.Grid.Count,
            DevelopmentSessions = oos.DevelopmentSessionIds.Count,
            HoldoutSessions = oos.HoldoutSessionIds.Count,
            HoldoutNote = oos.HoldoutNote,
            WindowEndRule = oos.WindowEndRule,
            Variants = oos.Variants.Select(v => Variant(v, v.Key == primary, development)).ToList(),
        };
    }

    private static LlmOosVariantStats Variant(OosVariant v, bool primary, LlmTradeStatistics? dev)
    {
        LlmTradeStatistics? trades = null;
        var compare = new List<LlmMetricCompare>();
        if (primary)
        {
            var rows = v.Folds.SelectMany(f => f.TestTradeRows).Select(ToTrade).ToList();
            if (rows.Count > 0)
            {
                trades = LlmTradeStats.Compute(rows, $"OOS {v.Label} (alle Testfenster)");
                if (dev is { Trades: > 0 })
                {
                    compare.Add(Cmp("Erwartungswert je Trade", (double?)dev.Expectancy, (double?)trades.Expectancy));
                    compare.Add(Cmp("Trefferquote", dev.WinRate, trades.WinRate));
                    compare.Add(Cmp("Profit-Faktor", dev.ProfitFactor, trades.ProfitFactor));
                    compare.Add(Cmp("Payoff", dev.Payoff, trades.Payoff));
                    compare.Add(Cmp("Ø Tag", (double?)dev.Days?.AvgDay, (double?)trades.Days?.AvgDay));
                    compare.Add(Cmp("Anteil positiver Tage", dev.Days?.PositiveDayShare, trades.Days?.PositiveDayShare));
                }
            }
        }

        var folds = v.Folds.OrderBy(f => f.Index).ToList();
        return new LlmOosVariantStats
        {
            Key = v.Key, Label = v.Label, Primary = primary, Status = v.Status, Reason = v.Reason, Folds = folds.Count,
            TrainSessions = v.TrainSessions, TestSessions = v.TestSessions, SessionsNeeded = v.SessionsNeeded, SessionsAvailable = v.SessionsAvailable,
            OosNet = v.OosNet, OosTrades = v.OosTrades, OosSessions = v.OosSessions, OosMaxDrawdown = Math.Round(v.OosMaxDrawdown, 2),
            OosOpenValuation = v.OosOpenValuation, OosValue = v.OosValue, OosOpenWindowEnds = v.OosOpenWindowEnds,
            BaseNetSameSessions = v.BaseNetSameSessions, BaseTradesSameSessions = v.BaseTradesSameSessions,
            BaseMaxDrawdownSameSessions = Math.Round(v.BaseMaxDrawdownSameSessions, 2), BaseValueSameSessions = v.BaseValueSameSessions,
            OosMinusBase = v.OosNet - v.BaseNetSameSessions,
            Sessions = SessionStats(v.OosSessionResults, v.BaseSessionResults),
            ParameterStability = Stability(folds),
            FoldRows = folds.Take(MaxFoldRows).Select(f => new LlmOosFoldRow(f.Index, Day(f.TestFromT), Day(f.TestToT), f.TestSessions,
                f.SelectedCandidate, f.SelectedParameters, f.TrainValue is { } tv ? Math.Round(tv, 4) : null, f.TestNet, f.TestTrades,
                f.BaseNet, f.BaseTrades, f.TestValue, f.OpenPositionAtTestEnd, f.Note)).ToList(),
            FoldRowsOmitted = Math.Max(0, folds.Count - MaxFoldRows),
            TradeStatistics = trades,
            DevelopmentVsOos = compare,
        };
    }

    public static LlmOosSessionStats? SessionStats(IReadOnlyList<SessionResult> oos, IReadOnlyList<SessionResult> baseRes)
    {
        if (oos.Count == 0) return null;
        var b = baseRes.GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Sum(x => x.Net));
        int better = 0, worse = 0, equal = 0;
        foreach (var s in oos)
        {
            if (!b.TryGetValue(s.Key, out var bn)) continue;
            if (s.Net > bn) better++; else if (s.Net < bn) worse++; else equal++;
        }
        var best = oos.MaxBy(x => x.Net)!; var worst = oos.MinBy(x => x.Net)!;
        return new LlmOosSessionStats(oos.Count,
            Math.Round(oos.Count(x => x.Net > 0) / (double)oos.Count, 3),
            baseRes.Count > 0 ? Math.Round(baseRes.Count(x => x.Net > 0) / (double)baseRes.Count, 3) : null,
            Math.Round(oos.Average(x => x.Net), 2), baseRes.Count > 0 ? Math.Round(baseRes.Average(x => x.Net), 2) : null,
            better, worse, equal, worst.Key, worst.Net, best.Key, best.Net);
    }

    public static LlmParameterStability? Stability(IReadOnlyList<OosFold> folds)
    {
        var picks = folds.Select(f => f.SelectedCandidate).Where(c => !string.IsNullOrEmpty(c)).ToList();
        if (picks.Count == 0) return null;
        var top = picks.GroupBy(c => c).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First();
        int changes = 0;
        for (int i = 1; i < picks.Count; i++) if (picks[i] != picks[i - 1]) changes++;
        return new LlmParameterStability(picks.Count, picks.Distinct().Count(), top.Key, Math.Round(top.Count() / (double)picks.Count, 3), changes);
    }

    private static LlmMetricCompare Cmp(string name, double? dev, double? oos) =>
        new(name, dev is { } d ? Math.Round(d, 3) : null, oos is { } o ? Math.Round(o, 3) : null,
            dev is { } d2 && oos is { } o2 && d2 > 0 ? Math.Round(o2 / d2, 3) : null);   // nur bei positiver Entwicklungsbasis sinnvoll

    private static string? Day(long ms) => LlmTradeStats.FromUnixMs(ms)?.UtcDateTime.ToString("yyyy-MM-dd");
}
