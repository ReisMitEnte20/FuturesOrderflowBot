using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.Backtesting.Ohlc;

/// <summary>Ergebnis der Schutzorder-Prüfung einer Kerze.</summary>
public readonly record struct OhlcExitCheck(bool Hit, decimal Price, OhlcExitReason Reason, bool Ambiguous, bool Market, bool AtOpen)
{
    public static readonly OhlcExitCheck None = new(false, 0m, OhlcExitReason.StopLoss, false, false, false);
    public DateTimeOffset Time(Candle bar) => AtOpen ? bar.OpenTime : bar.CloseTime;
}

/// <summary>
/// Gemeinsame Fillregeln für Stop (Stop-Order → Market) und Ziel (Limit) gegen eine OHLC-Kerze – genutzt von
/// <see cref="OhlcBacktestEngine"/> und den Forschungssimulatoren, damit beide exakt gleich füllen:
/// Stop: Gap jenseits des Stops → OPEN ∓ Slippage, sonst am Stop ∓ Slippage. Ziel: Gap über das Ziel → OPEN (Preisverbesserung),
/// sonst genau am Ziel. Berührt eine Kerze beide, wird konservativ der Stop angenommen (mehrdeutig). Ohne Ziel (<c>tp = null</c>)
/// wird nur der Stop geprüft.
/// </summary>
public static class OhlcFillRules
{
    public static OhlcExitCheck CheckStopTarget(Candle bar, PositionSide side, decimal sl, decimal? tp, decimal slip)
    {
        if (side == PositionSide.Long)
        {
            if (bar.Open <= sl) return new(true, bar.Open - slip, OhlcExitReason.StopLoss, false, true, true);
            if (tp is { } t0 && bar.Open >= t0) return new(true, bar.Open, OhlcExitReason.TakeProfit, false, false, true);
            bool slHit = bar.Low <= sl, tpHit = tp is { } t1 && bar.High >= t1;
            if (slHit && tpHit) return new(true, sl - slip, OhlcExitReason.StopLoss, true, true, false);
            if (slHit) return new(true, sl - slip, OhlcExitReason.StopLoss, false, true, false);
            if (tpHit) return new(true, tp!.Value, OhlcExitReason.TakeProfit, false, false, false);
            return OhlcExitCheck.None;
        }
        if (bar.Open >= sl) return new(true, bar.Open + slip, OhlcExitReason.StopLoss, false, true, true);
        if (tp is { } t2 && bar.Open <= t2) return new(true, bar.Open, OhlcExitReason.TakeProfit, false, false, true);
        bool sHit = bar.High >= sl, tHit = tp is { } t3 && bar.Low <= t3;
        if (sHit && tHit) return new(true, sl + slip, OhlcExitReason.StopLoss, true, true, false);
        if (sHit) return new(true, sl + slip, OhlcExitReason.StopLoss, false, true, false);
        if (tHit) return new(true, tp!.Value, OhlcExitReason.TakeProfit, false, false, false);
        return OhlcExitCheck.None;
    }
}
