using System.Globalization;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.Backtesting.Ohlc;

// Ausführung des Smart POI Orderflow Scalpers (docs/SMART_POI_RULES.md, Abschnitt 6). Fills über OhlcFillRules.
// Signal am 1m-Schluss → Market zum Open der nächsten Kerze ± Slippage. Berührt eine Kerze Stop und Ziel: Stop zuerst (mehrdeutig).
// Haltedauer ab Einstiegskerze; Zeitausstieg zum Schluss der letzten erlaubten Kerze. Stops werden nur enger, ab der nächsten Kerze.
// 1 Kontrakt, max. 1 Position je Konto, kein Nachkaufen, keine Martingale. Nur Simulation – keine Orders.

public enum SpExit { A, B, C, D }

public sealed record SpSimEntry(int Id, bool Long, decimal Stop, decimal? TargetC, DateTimeOffset DecidedAt, string DayKey);
public sealed record SpSimSession(IReadOnlyList<Candle> Bars, DateTimeOffset CloseOutUtc, IReadOnlyList<SpSimEntry> Entries);
public sealed record SpStopChange(DateTimeOffset At, DateTimeOffset EffectiveFrom, decimal From, decimal To, string Text);
public sealed record SpSimTrade(int EntryId, bool Long, int Qty, DateTimeOffset EntryUtc, decimal Entry, decimal InitialStop, decimal? Target, DateTimeOffset ExitUtc,
    decimal Exit, string ExitReason, bool Ambiguous, decimal Gross, decimal Fees, decimal Net, decimal RPoints, decimal MfePoints, decimal MaePoints, int Bars,
    decimal FinalStop, IReadOnlyList<SpStopChange> StopChanges);
public sealed record SpSimSkip(int EntryId, string Reason);

public sealed class SmartPoiSimulator
{
    public const decimal MinRiskPoints = 1.0m, MaxRiskPoints = 25m;
    private readonly decimal _tick, _pv, _fee, _slip;
    private readonly int _qty;
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string N(decimal d) => d.ToString("0.##", De);
    private static string Hm(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static (decimal? R, int MaxBars, string Label) Spec(SpExit x) => x switch
    {
        SpExit.A => (1.5m, 3, "A: Ziel 1,5 R, max. 3 min"),
        SpExit.B => (2m, 5, "B: Ziel 2 R, max. 5 min"),
        SpExit.C => (null, 5, "C: Ziel nächste Gegenzone (≥ 1 R), max. 5 min"),
        _ => (null, 5, "D: Struktur-Trailing ab +1 R, max. 5 min"),
    };

    public SmartPoiSimulator(decimal tickSize, decimal pointValue, decimal feePerSide, decimal slippageTicks, int contracts = 1)
    {
        if (tickSize <= 0 || pointValue <= 0 || contracts < 1) throw new ArgumentOutOfRangeException(nameof(tickSize));
        _tick = tickSize; _pv = pointValue; _fee = feePerSide; _slip = slippageTicks * tickSize; _qty = contracts;
    }

    private decimal Rt(decimal p) => Math.Round(p / _tick, MidpointRounding.AwayFromZero) * _tick;

    /// <summary>Ein Konto, max. 1 Position: Einstiege in Zeitreihenfolge; während einer offenen Position verworfen.</summary>
    public (List<SpSimTrade> Trades, List<SpSimSkip> Skips) RunSequential(IEnumerable<SpSimSession> sessions, SpExit exit)
    {
        var trades = new List<SpSimTrade>(); var skips = new List<SpSimSkip>();
        DateTimeOffset busyUntil = DateTimeOffset.MinValue;
        foreach (var s in sessions)
        {
            Dictionary<DateTimeOffset, int>? idx = null;
            foreach (var e in s.Entries.OrderBy(x => x.DecidedAt).ThenBy(x => x.Id))
            {
                if (e.DecidedAt < busyUntil) { skips.Add(new(e.Id, "Position offen")); continue; }
                idx ??= Index(s.Bars);
                var t = Simulate(s, idx.TryGetValue(e.DecidedAt, out var k) ? k : -1, e, exit, out var why);
                if (t is null) { skips.Add(new(e.Id, why ?? "kein Trade")); continue; }
                trades.Add(t);
                busyUntil = t.ExitUtc;
            }
        }
        return (trades, skips);
    }

    public static Dictionary<DateTimeOffset, int> Index(IReadOnlyList<Candle> bars)
    {
        var d = new Dictionary<DateTimeOffset, int>(bars.Count);
        for (int k = 0; k < bars.Count; k++) d[bars[k].OpenTime] = k;
        return d;
    }

    public SpSimTrade? Simulate(SpSimSession s, int k0, SpSimEntry e, SpExit exit, out string? skip)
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
        if (r < MinRiskPoints) { skip = "R < 1 Punkt"; return null; }
        if (r > MaxRiskPoints) { skip = "R > 25 Punkte"; return null; }
        var (rm, maxBars, _) = Spec(exit);
        decimal? target = rm is { } m ? Rt(e.Long ? fill + m * r : fill - m * r) : null;
        if (exit == SpExit.C)
        {
            if (e.TargetC is not { } tc) { skip = "Ziel C: keine Gegenzone bekannt"; return null; }
            decimal dist = e.Long ? tc - fill : fill - tc;
            if (dist < r) { skip = "Ziel C: Gegenzone < 1 R"; return null; }
            target = Rt(tc);
        }
        decimal initial = stop, mfe = 0m, mae = 0m;
        decimal? next = null;
        bool armed = false;
        var changes = new List<SpStopChange>();
        for (int k = k0; k < bars.Count; k++)
        {
            var b = bars[k];
            if (next is { } ns) { stop = ns; next = null; }
            var x = OhlcFillRules.CheckStopTarget(b, side, stop, target, _slip);
            mfe = Math.Max(mfe, e.Long ? b.High - fill : fill - b.Low);
            mae = Math.Max(mae, e.Long ? fill - b.Low : b.High - fill);
            int held = k - k0 + 1;
            if (x.Hit)
            {
                string reason = x.Reason == OhlcExitReason.StopLoss && stop != initial ? "TrailingStop" : x.Reason.ToString();
                return Done(x.Price, x.Time(b), reason, x.Ambiguous, held);
            }
            if (b.CloseTime >= s.CloseOutUtc) return Done(e.Long ? b.Close - _slip : b.Close + _slip, b.CloseTime, "SessionClose", false, held);
            if (held >= maxBars) return Done(e.Long ? b.Close - _slip : b.Close + _slip, b.CloseTime, "TimeExit", false, held);
            if (exit != SpExit.D || k + 1 >= bars.Count) continue;
            decimal open = e.Long ? b.Close - fill : fill - b.Close;
            if (!armed && open >= r) armed = true;
            if (!armed) continue;
            decimal cand = e.Long ? b.Low - _tick : b.High + _tick;
            if (e.Long ? cand <= stop : cand >= stop) continue;
            changes.Add(new(b.CloseTime, bars[k + 1].OpenTime, stop, cand,
                $"{Hm(b.CloseTime)} – {(e.Long ? "Tief" : "Hoch")} der Kerze {N(e.Long ? b.Low : b.High)} {(e.Long ? "−" : "+")} 1 Tick: Stop {N(cand)} ab {Hm(bars[k + 1].OpenTime)}"));
            next = cand;
        }
        var last = bars[^1];
        return Done(e.Long ? last.Close - _slip : last.Close + _slip, last.CloseTime, "EndOfData", false, bars.Count - k0);

        SpSimTrade Done(decimal px, DateTimeOffset at, string reason, bool amb, int held)
        {
            decimal gross = (px - fill) * (e.Long ? 1m : -1m) * _pv * _qty, fees = 2m * _fee * _qty;
            return new SpSimTrade(e.Id, e.Long, _qty, b0.OpenTime, fill, initial, target, at, px, reason, amb, gross, fees, gross - fees, r, mfe, mae, held, stop, changes);
        }
    }
}
