namespace TradingBot.Application.MarketState.Setups;

/// <summary>Setup-Strategie, die über <see cref="PaperSessionGate"/> (Paper/echte Tick-Sessions) laufen kann: Einstiegsfenster je Session,
/// wartendes Signal verwerfen, Fill-Wächter. Erzeugt nur Signale – nie Orders.</summary>
public interface IGatedSetupStrategy : IMultiTimeframeStrategy, ISegmentAwareStrategy
{
    DateTimeOffset? EntriesFromUtc { get; set; }
    DateTimeOffset? EntriesToUtc { get; set; }
    /// <summary>Ereignis des Signals, das auf seinen Fill wartet (null = keins).</summary>
    long? PendingSignalEvent { get; }
    void CancelPending(string reason);
    string? CheckFill(bool isBuy, decimal fillPrice);
    decimal TickSize { get; set; }
    void Finish();
}
