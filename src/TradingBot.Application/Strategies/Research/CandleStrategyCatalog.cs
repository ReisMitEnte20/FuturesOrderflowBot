using TradingBot.Application.Sessions;

namespace TradingBot.Application.Strategies.Research;

/// <summary>Die vorab eingefrorenen Kerzen-Konfigurationen der Strategiesuche V2 (3 Ideen × 2 Ziele). Keine weiteren Varianten.</summary>
public static class CandleStrategyCatalog
{
    public sealed record Entry(string Id, string Idea, string Label, decimal RMultiple);

    public static readonly IReadOnlyList<Entry> All = new[]
    {
        new Entry("kerzen-a-fehlausbruch-1r", "A", "A Fehlausbruch · Ziel 1R", 1m),
        new Entry("kerzen-a-fehlausbruch-2r", "A", "A Fehlausbruch · Ziel 2R", 2m),
        new Entry("kerzen-b-ruecktest-1r", "B", "B Ausbruch mit Rücktest · Ziel 1R", 1m),
        new Entry("kerzen-b-ruecktest-2r", "B", "B Ausbruch mit Rücktest · Ziel 2R", 2m),
        new Entry("kerzen-c-pullback-1r", "C", "C Trend-Pullback · Ziel 1R", 1m),
        new Entry("kerzen-c-pullback-2r", "C", "C Trend-Pullback · Ziel 2R", 2m),
    };

    public static bool IsCandleId(string? id) => All.Any(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Strategie einer Konfiguration für GENAU eine Session des Plans (London oder NewYork).</summary>
    public static SessionCandleSetupStrategy Create(string id, TradingSessionSchedule plan, string sessionKey)
    {
        var e = All.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"Unbekannte Kerzen-Konfiguration '{id}'.");
        var defs = plan.Definitions.Where(d => d.Key == sessionKey).ToList();
        if (defs.Count == 0) throw new ArgumentException($"Session '{sessionKey}' fehlt im Sessionplan.");
        var one = new TradingSessionSchedule(defs, plan.CloseOutBeforeEnd);
        return e.Idea switch
        {
            "A" => new FailedBreakoutCandleStrategy(one, e.RMultiple),
            "B" => new BreakoutRetestCandleStrategy(one, e.RMultiple),
            _ => new TrendPullbackCandleStrategy(one, e.RMultiple),
        };
    }
}
