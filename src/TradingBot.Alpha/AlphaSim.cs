using TradingBot.Backtesting.Ohlc;
using TradingBot.Backtesting.PropFirm;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.Alpha;

/// <summary>Einzeltrade (1 Kontrakt) mit Analysewerten. Lt = Form für Tagessteuerung und Kontoengine.</summary>
public sealed record AlphaTrade(LtTrade Lt, AlphaSignal Signal, decimal MfePoints, decimal MaePoints, int Bars, string StopLabel, string TargetLabel);

/// <summary>
/// Ausführung eines Signals auf 1m-Kerzen. Verallgemeinert <see cref="OrderflowV2Simulator"/> (gleiche Fillregeln über <see cref="OhlcFillRules"/>):
/// Market zum Open der Kerze nach dem Signal ± Slippage; Stop und Ziel in derselben Kerze → Stop zuerst (mehrdeutig); Stopänderungen gelten ab der
/// nächsten Kerze und nur enger; Close-out zum Schluss der Kerze, die das Close-out erreicht. Mit strukturellem Stop + 2R ohne Management
/// ist das Ergebnis identisch mit <c>OrderflowV2Simulator.Simulate(…, V2Exit.V1, …)</c> (per Test geprüft).
/// </summary>
public sealed class AlphaSim
{
    private readonly decimal _tick, _pv, _fee, _slip;
    public AlphaSim(decimal tick, decimal pointValue, decimal feePerSide, int slipTicks)
    {
        _tick = tick; _pv = pointValue; _fee = feePerSide; _slip = slipTicks * tick;
    }

    private decimal Rt(decimal p) => Math.Round(p / _tick, MidpointRounding.AwayFromZero) * _tick;

    public AlphaTrade? Simulate(AlphaSession s, AlphaSignal sig, AlphaSpec spec, out string? skip)
    {
        skip = null;
        var bars = s.Bars;
        if (!s.Index.TryGetValue(sig.DecidedAt, out int k0)) { skip = "Einstiegskerze fehlt (Lücke oder Sessionende)"; return null; }
        if (spec.EntryDelayBars is > 0 and var delay)
        {
            // Stress: verspäteter Einstieg – nur innerhalb derselben lückenlosen Session (keine Verschiebung über eine Datenlücke).
            int kd = k0 + delay;
            if (kd >= bars.Count || bars[kd].OpenTime != bars[k0].OpenTime.AddMinutes(delay)) { skip = "Einstiegskerze fehlt (Lücke oder Sessionende)"; return null; }
            k0 = kd;
        }
        var b0 = bars[k0];
        var closeOut = s.W.CloseOutUtc;
        if (b0.OpenTime >= closeOut) { skip = "Close-Out – keine Einstiege"; return null; }
        bool lg = sig.Long;
        decimal fill = lg ? b0.Open + _slip : b0.Open - _slip;
        var st = spec.StopFor(lg); var tg = spec.TargetFor(lg);
        decimal stop;
        switch (st.Kind)
        {
            case "fixed": stop = Rt(lg ? fill - st.Value * _tick : fill + st.Value * _tick); break;
            case "atr":
                if (sig.Atr14 is not { } atr || atr <= 0) { skip = "ATR nicht verfügbar"; return null; }
                stop = Rt(lg ? fill - st.Value * atr : fill + st.Value * atr); break;
            default: stop = Rt(sig.StructStop); break;
        }
        if (lg ? stop >= fill : stop <= fill) { skip = "Stop nach Gap nicht auf der Verlustseite des Fills"; return null; }
        decimal r = Math.Abs(fill - stop);
        decimal? target = tg.Kind switch
        {
            "fixed" => Rt(lg ? fill + tg.Value * _tick : fill - tg.Value * _tick),
            "none" => null,
            _ => Rt(lg ? fill + tg.Value * r : fill - tg.Value * r),
        };
        var side = lg ? PositionSide.Long : PositionSide.Short;
        int maxBars = spec.TimeLimitBars ?? int.MaxValue;
        decimal initial = stop, mfe = 0m, mae = 0m, sure = 0m, maxOpen = 0m;
        decimal? next = null; bool beDone = false;
        for (int k = k0; k < bars.Count; k++)
        {
            var b = bars[k];
            if (next is { } ns) { stop = ns; next = null; }
            var x = OhlcFillRules.CheckStopTarget(b, side, stop, target, _slip);
            int held = k - k0 + 1;
            mfe = Math.Max(mfe, lg ? b.High - fill : fill - b.Low);
            mae = Math.Max(mae, lg ? fill - b.Low : b.High - fill);
            decimal adv = Math.Max(0m, lg ? fill - b.Low : b.High - fill);
            if (x.Hit)
            {
                decimal exitAdv = Math.Max(0m, lg ? fill - x.Price : x.Price - fill);
                if (x.Reason == OhlcExitReason.StopLoss) { sure = Math.Max(sure, exitAdv); maxOpen = Math.Max(maxOpen, Math.Max(sure, exitAdv)); }
                else maxOpen = Math.Max(maxOpen, Math.Max(sure, adv));
                string reason = x.Reason == OhlcExitReason.StopLoss && stop != initial ? (beDone ? "BreakEven" : "TrailingStop") : x.Reason.ToString();
                return Done(x.Price, x.Time(b), reason, x.Ambiguous, held);
            }
            sure = Math.Max(sure, adv); maxOpen = Math.Max(maxOpen, sure);
            if (b.CloseTime >= closeOut) return Done(lg ? b.Close - _slip : b.Close + _slip, b.CloseTime, "SessionClose", false, held);
            if (held >= maxBars) return Done(lg ? b.Close - _slip : b.Close + _slip, b.CloseTime, "TimeExit", false, held);
            if (spec.BreakEvenR is { } be && !beDone && mfe >= be * r && k + 1 < bars.Count)
            {
                decimal cand = Rt(lg ? fill + spec.BreakEvenOffsetTicks * _tick : fill - spec.BreakEvenOffsetTicks * _tick);
                if (lg ? cand > stop : cand < stop) { next = cand; beDone = true; }
            }
        }
        var last = bars[^1];
        return Done(lg ? last.Close - _slip : last.Close + _slip, last.CloseTime, "EndOfData", false, bars.Count - k0);

        AlphaTrade Done(decimal px, DateTimeOffset at, string reason, bool amb, int held)
        {
            decimal gross = (px - fill) * (lg ? 1m : -1m) * _pv, fees = 2m * _fee;
            var lt = new LtTrade(sig.Id, sig.Day, sig.Session, b0.OpenTime, at, lg, fill, initial, target, px, reason, gross - fees, fees, r, mae, sure, Math.Max(maxOpen, sure), amb,
                sig.Kind, Math.Abs(sig.RefPrice - sig.StructStop));
            return new AlphaTrade(lt, sig, mfe, mae, held, st.Label, tg.Label);
        }
    }
}
