using System.Globalization;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.Backtesting.Ohlc;

// Ausführung des MNQ Orderflow Scalpers (docs/SCALPER_RULES.md, Abschnitte 3–4). Fills über OhlcFillRules (wie OhlcBacktestEngine).
// Stopänderungen werden am Kerzenschluss berechnet und gelten ab der nächsten Kerze, nie rückwirkend; ein Stop wird nur enger.
// Feste Kontraktzahl – keine Vergrößerung nach Verlusten, kein Martingale. Nur Simulation – keine Orders.

public enum ScalpExitPlan { Fixed, BreakEven, StructureTrail, AtrTrail, TimeExit }

public sealed record ScalpSimEntry(int Id, bool Long, decimal Stop, DateTimeOffset DecidedAt, decimal RefPrice, string DayKey);
public sealed record ScalpSimSession(IReadOnlyList<Candle> Bars, DateTimeOffset CloseOutUtc, IReadOnlyList<decimal?> Atr, IReadOnlyList<ScalpSimEntry> Entries);
public sealed record ScalpStopChange(DateTimeOffset At, DateTimeOffset EffectiveFrom, decimal From, decimal To, string Text);
public sealed record ScalpSimTrade(int EntryId, bool Long, int Qty, DateTimeOffset EntryUtc, decimal Entry, decimal InitialStop, decimal? Target, DateTimeOffset ExitUtc,
    decimal Exit, string ExitReason, bool Ambiguous, decimal Gross, decimal Fees, decimal Net, decimal RPoints, decimal MfePoints, decimal MaePoints,
    decimal FinalStop, IReadOnlyList<ScalpStopChange> StopChanges);
public sealed record ScalpSimSkip(int EntryId, string Reason);

public sealed class ScalpTradeSimulator
{
    public const decimal TargetR = 1.5m, MinRiskPoints = 1.0m, MaxRiskPoints = 25m, AtrMult = 2m;
    public const int TimeExitBars = 10;
    private readonly decimal _tick, _pv, _fee, _slip;
    private readonly int _qty;
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string N(decimal d) => d.ToString("0.##", De);
    private static string Hm(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);

    public ScalpTradeSimulator(decimal tickSize, decimal pointValue, decimal feePerSide, decimal slippageTicks, int contracts = 1)
    {
        if (tickSize <= 0 || pointValue <= 0 || contracts < 1) throw new ArgumentOutOfRangeException(nameof(tickSize));
        _tick = tickSize; _pv = pointValue; _fee = feePerSide; _slip = slippageTicks * tickSize; _qty = contracts;
    }

    private decimal Rt(decimal p) => Math.Round(p / _tick, MidpointRounding.AwayFromZero) * _tick;

    /// <summary>Ein Konto, max. 1 Position: Einstiege in Zeitreihenfolge; während einer offenen Position verworfen.</summary>
    public (List<ScalpSimTrade> Trades, List<ScalpSimSkip> Skips) RunSequential(IEnumerable<ScalpSimSession> sessions, ScalpExitPlan plan)
    {
        var trades = new List<ScalpSimTrade>(); var skips = new List<ScalpSimSkip>();
        DateTimeOffset busyUntil = DateTimeOffset.MinValue;
        foreach (var s in sessions)
            foreach (var e in s.Entries.OrderBy(x => x.DecidedAt).ThenBy(x => x.Id))
            {
                if (e.DecidedAt < busyUntil) { skips.Add(new(e.Id, "Position offen")); continue; }
                int k0 = -1;
                for (int k = 0; k < s.Bars.Count; k++) if (s.Bars[k].OpenTime == e.DecidedAt) { k0 = k; break; }
                var t = Simulate(s, k0, e, plan, out var why);
                if (t is null) { skips.Add(new(e.Id, why ?? "kein Trade")); continue; }
                trades.Add(t);
                busyUntil = t.ExitUtc;
            }
        return (trades, skips);
    }

    public ScalpSimTrade? Simulate(ScalpSimSession s, int k0, ScalpSimEntry e, ScalpExitPlan plan, out string? skip)
    {
        skip = null;
        var bars = s.Bars;
        if (k0 < 0) { skip = "Einstiegskerze fehlt (Lücke oder Sessionende)"; return null; }
        var b0 = bars[k0];
        if (b0.OpenTime >= s.CloseOutUtc) { skip = "Close-Out – keine Einstiege"; return null; }
        var side = e.Long ? PositionSide.Long : PositionSide.Short;
        decimal fill = e.Long ? b0.Open + _slip : b0.Open - _slip;
        decimal stop = Rt(e.Stop);
        if (e.Long ? stop >= fill : stop <= fill) { skip = "Stop nach Gap nicht auf der Verlustseite des Fills"; return null; }
        decimal r = Math.Abs(fill - stop);
        if (r < MinRiskPoints) { skip = $"R {N(r)} < {N(MinRiskPoints)} Punkt"; return null; }
        if (r > MaxRiskPoints) { skip = $"R {N(r)} > {N(MaxRiskPoints)} Punkte"; return null; }
        decimal? target = plan is ScalpExitPlan.Fixed or ScalpExitPlan.BreakEven or ScalpExitPlan.TimeExit ? Rt(e.Long ? fill + TargetR * r : fill - TargetR * r) : null;
        decimal initial = stop, mfe = 0m, mae = 0m;
        decimal? next = null;
        bool armed = false;
        var changes = new List<ScalpStopChange>();
        for (int k = k0; k < bars.Count; k++)
        {
            var b = bars[k];
            if (next is { } ns) { stop = ns; next = null; }
            var x = OhlcFillRules.CheckStopTarget(b, side, stop, target, _slip);
            mfe = Math.Max(mfe, e.Long ? b.High - fill : fill - b.Low);
            mae = Math.Max(mae, e.Long ? fill - b.Low : b.High - fill);
            if (x.Hit)
            {
                string reason = x.Reason == OhlcExitReason.StopLoss && stop != initial
                    ? (plan == ScalpExitPlan.BreakEven ? "BreakEven" : "TrailingStop") : x.Reason.ToString();
                return Done(x.Price, x.Time(b), reason, x.Ambiguous);
            }
            if (b.CloseTime >= s.CloseOutUtc) return Done(e.Long ? b.Close - _slip : b.Close + _slip, b.CloseTime, "SessionClose", false);
            if (plan == ScalpExitPlan.TimeExit && k - k0 + 1 >= TimeExitBars)
                return Done(e.Long ? b.Close - _slip : b.Close + _slip, b.CloseTime, "TimeExit", false);
            if (k + 1 >= bars.Count) continue;
            decimal open = e.Long ? b.Close - fill : fill - b.Close;    // offener Gewinn am Schluss
            if (!armed && (plan == ScalpExitPlan.BreakEven ? open >= r : mfe >= r)) armed = true;
            if (!armed) continue;
            decimal? cand = null; string text = "";
            switch (plan)
            {
                case ScalpExitPlan.BreakEven:
                    cand = Rt(fill); text = $"{Hm(b.CloseTime)} – offener Gewinn ≥ 1 R am Schluss: Stop auf Einstieg {N(Rt(fill))}, gültig ab {Hm(bars[k + 1].OpenTime)}";
                    break;
                case ScalpExitPlan.StructureTrail:
                {
                    int j = k - 2;
                    if (j - 2 < k0 - 2 || j - 2 < 0) break;
                    bool sw = e.Long
                        ? bars[j].Low < bars[j - 1].Low && bars[j].Low < bars[j - 2].Low && bars[j].Low <= bars[j + 1].Low && bars[j].Low <= bars[j + 2].Low
                        : bars[j].High > bars[j - 1].High && bars[j].High > bars[j - 2].High && bars[j].High >= bars[j + 1].High && bars[j].High >= bars[j + 2].High;
                    if (!sw) break;
                    cand = e.Long ? bars[j].Low - _tick : bars[j].High + _tick;
                    text = $"{Hm(b.CloseTime)} – {(e.Long ? "höheres Tief" : "tieferes Hoch")} {N(e.Long ? bars[j].Low : bars[j].High)} (1m {Hm(bars[j].OpenTime)}) bestätigt – Stop {N(cand.Value)} ab {Hm(bars[k + 1].OpenTime)}";
                    break;
                }
                case ScalpExitPlan.AtrTrail:
                    if (k < s.Atr.Count && s.Atr[k] is { } atr)
                    {
                        cand = Rt(e.Long ? b.Close - AtrMult * atr : b.Close + AtrMult * atr);
                        text = $"{Hm(b.CloseTime)} – Schluss {N(b.Close)} {(e.Long ? "−" : "+")} 2 × ATR {N(Math.Round(atr, 2))} = {N(cand.Value)}, gültig ab {Hm(bars[k + 1].OpenTime)}";
                    }
                    break;
            }
            if (cand is not { } cv || (e.Long ? cv <= stop : cv >= stop)) continue;
            changes.Add(new(b.CloseTime, bars[k + 1].OpenTime, stop, cv, text));
            next = cv;
            if (plan == ScalpExitPlan.BreakEven) armed = false;   // nur einmal
        }
        var last = bars[^1];
        return Done(e.Long ? last.Close - _slip : last.Close + _slip, last.CloseTime, "EndOfData", false);

        ScalpSimTrade Done(decimal px, DateTimeOffset at, string reason, bool amb)
        {
            decimal gross = (px - fill) * (e.Long ? 1m : -1m) * _pv * _qty, fees = 2m * _fee * _qty;
            return new ScalpSimTrade(e.Id, e.Long, _qty, b0.OpenTime, fill, initial, target, at, px, reason, amb, gross, fees, gross - fees, r, mfe, mae, stop, changes);
        }
    }
}
