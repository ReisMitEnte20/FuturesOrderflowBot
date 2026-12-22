namespace TradingBot.DevDashboard.Services.CommandCenter;

// Command Center – Antwortmodelle. Spiegeln dashboard/src/lib/ccApi.ts (JSON camelCase über die Web-Defaults).
// Read-only: kein Modell hier löst eine Order aus. Jede Zahl trägt ihre Quelle.

public sealed record CcInfra(string Id, string Label, string State, string Value, string? Detail, double? AgeSeconds, string Source);

public sealed record CcLayer(string Id, string Label, string State, string? Detail, string Source, double? AgeSeconds = null);

public sealed record CcCondition(string Id, string Name, string State, string? Actual, string? Expected, string? Op, string? Unit, string? TimeUtc,
    string Source, string? Reason, string? Next, bool Required, decimal? Price);

public sealed record CcLevel(string Id, string Label, string Kind, string Category, decimal? Price, decimal? Upper, decimal? Lower, string? FromUtc, string? ToUtc, string StrategyId);

public sealed record CcDecision(string TimeUtc, string? MarketTimeUtc, string StrategyId, string Kind, string Text, string? Side, decimal? Price, int Count, string Source, string? Ref);

public sealed record CcPosition(string Side, int Qty, decimal Avg, decimal Stop, decimal Target, decimal? Last, decimal? Unrealized, decimal? CurrentR,
    string StopOrder, string TargetOrder, string? Oco, string Source);

public sealed record CcRisk(string Source, decimal? DayTarget, decimal? DayLossLimit, decimal? RiskPerTrade, int? MaxQty, decimal? Realized, decimal? Unrealized,
    decimal? LossBudgetLeft, int? TradesToday, int? TradesLeft, int? LondonLeft, decimal? PlannedRisk, decimal? ActualRiskAfterFill, decimal? StopTicks,
    string? CooldownUntilUtc, string? NextAllowedUtc, string? Locked, List<string> Notes);

public sealed record CcTrade(string Id, string StrategyId, string Source, string Day, string? Session, string Side, int Qty, string? SignalUtc, string? EntryUtc, string? ExitUtc,
    decimal? SignalPrice, decimal? ExpectedFill, decimal? Entry, decimal? Exit, decimal? Stop, decimal? Target, decimal? Fees, decimal? Gross, decimal? Net, decimal? R,
    decimal? Mae, decimal? Mfe, string? ExitReason, string? Setup, string? ReplayUrl, string? DataKind);

public sealed record CcPassed(int Passed, int Total);

public sealed record CcStrategySummary(string Id, string Name, string Version, string Instrument, string Mode, string Origin, string Status, string StatusText,
    bool Stale, double? TelemetryAgeSeconds, bool OrderCapable, List<CcLayer> Layers, CcDecision? LastDecision, CcPosition? Position, decimal? DayPnl, string? DayPnlSource,
    int? TradesToday, CcPassed? ConditionsSummary, string DetailUrl);

public sealed record CcLogic(string Summary, List<string> Pois, string Long, string Short, List<string> Invalid, string Sizing, string Stop, string Exit, List<string> Limits, List<string> Notes);

public sealed record CcDiag(string Label, string Value, string? State = null);

public sealed record CcStrategyDetail(string Id, string Name, string Version, string Instrument, string Mode, string Origin, string Status, string StatusText,
    bool Stale, double? TelemetryAgeSeconds, bool OrderCapable, List<CcLayer> Layers, CcDecision? LastDecision, CcPosition? Position, decimal? DayPnl, string? DayPnlSource,
    int? TradesToday, CcPassed? ConditionsSummary, string DetailUrl,
    CcLogic Logic, List<CcCondition> Conditions, List<CcLevel> Levels, CcRisk? Risk, List<CcDecision> Decisions, List<CcTrade> Trades,
    Dictionary<string, object?> Config, List<CcDiag> Diagnostics, string? NextStep, string? WhyNoEntry)
{
    public static CcStrategyDetail From(CcStrategySummary s, CcLogic logic, List<CcCondition> conds, List<CcLevel> levels, CcRisk? risk, List<CcDecision> decisions,
        List<CcTrade> trades, Dictionary<string, object?> config, List<CcDiag> diag, string? next, string? why) =>
        new(s.Id, s.Name, s.Version, s.Instrument, s.Mode, s.Origin, s.Status, s.StatusText, s.Stale, s.TelemetryAgeSeconds, s.OrderCapable, s.Layers, s.LastDecision,
            s.Position, s.DayPnl, s.DayPnlSource, s.TradesToday, s.ConditionsSummary, s.DetailUrl, logic, conds, levels, risk, decisions, trades, config, diag, next, why);
}

public sealed record CcPnl(string Source, string StrategyId, string Label, decimal? Realized, decimal? Unrealized, int Trades, int Winners, int Losers,
    decimal? DayTarget, decimal? LossLimit, decimal? LossBudgetLeft, decimal? MaxDrawdown, int OpenPositions, int OpenOrders, string AsOfUtc);

public sealed record CcNextSession(string Name, string StartUtc);
public sealed record CcSession(string Name, string Phase, string? StartUtc, string? EndUtc, string? CloseOutUtc, CcNextSession? Next);
public sealed record CcContract(string? Code, string Source);
public sealed record CcMarket(decimal? Last, string? LastTickUtc, double? TickAgeMs, double? TicksPerSecond, string Source);
public sealed record CcBots(int Total, int Started, int Armed, int OrderCapable);

public sealed record CcOverview(string GeneratedUtc, List<CcInfra> Infra, CcSession Session, CcContract Contract, CcMarket Market, CcBots Bots, List<CcPnl> Pnl, List<CcStrategySummary> Strategies);

public sealed record CcCompareStrategy(string Id, string Name, string Source, string DataKind, string Note, List<string> Days, List<CcTrade> Trades);
public sealed record CcCompare(string GeneratedUtc, List<CcCompareStrategy> Strategies);
