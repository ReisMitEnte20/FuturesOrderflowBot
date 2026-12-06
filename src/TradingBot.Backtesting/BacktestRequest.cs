using TradingBot.Core.Interfaces;
using TradingBot.Domain.Models;

namespace TradingBot.Backtesting;

/// <summary>
/// Eingaben für einen Backtest-Lauf. Marktdaten kommen über einen <see cref="IMarketDataProvider"/>
/// (z. B. ReplayMarketDataProvider aus CSV) – keine Live-Anbindung. Alle Tick-/Fee-Werte stammen
/// aus den übergebenen Profilen (nichts hardcoded).
/// </summary>
public sealed record BacktestRequest
{
    public required IMarketDataProvider MarketData { get; init; }
    public required string Symbol { get; init; }
    public required IStrategy Strategy { get; init; }

    public required InstrumentProfile Instrument { get; init; }
    public required FeeProfile Fee { get; init; }
    public required BrokerProfile Broker { get; init; }
    public required RiskConfig Risk { get; init; }
    public required TradingAccount Account { get; init; }

    public BacktestConfiguration Config { get; init; } = new();

    /// <summary>Optional: eigener KillSwitch (Standard: inaktiv). Ermöglicht Blockade-Szenarien.</summary>
    public IKillSwitchService? KillSwitch { get; init; }

    /// <summary>Optional: eigener SafetyMonitor (Standard: gesund/verbunden).</summary>
    public ISafetyMonitor? Safety { get; init; }

    /// <summary>Optional deterministisches Reject-Kriterium (simuliert abgelehnte Orders).</summary>
    public Func<OrderRequest, bool>? RejectOrder { get; init; }

    /// <summary>Optional: Prüfung im Moment des MÖGLICHEN Fills (Order, berechneter Fillpreis inkl. Slippage). Liefert sie einen Grund,
    /// wird die Order ungefüllt verworfen (z. B. „Stop läge beim Fill auf der falschen Seite“). Ohne Wächter unverändert.</summary>
    public Func<OrderRequest, decimal, string?>? FillGuard { get; init; }

    /// <summary>
    /// Optional: wird VOR jedem Tick aufgerufen – vor Uhr, Fills und Strategie. Gibt der Guard einen Grund zurück, stoppt der
    /// Lauf vor diesem Tick (<see cref="BacktestRunStatus.Stopped"/>): der Tick füllt keine offene Order und erreicht die
    /// Strategie nicht. Genutzt z. B. an Sessiongrenzen (keine Position/Order über eine unbeobachtete Pause).
    /// </summary>
    public Func<BacktestTickGuardContext, string?>? TickGuard { get; init; }
}

/// <summary>Zustand VOR dem nächsten Tick (nach allen Fills und Signalen des vorherigen Ticks).</summary>
public sealed record BacktestTickGuardContext(MarketTick NextTick, int PendingOrders, Domain.Enums.PositionSide PositionSide, int PositionQuantity);
