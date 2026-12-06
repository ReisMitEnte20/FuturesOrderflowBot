using System.Globalization;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.Backtesting.Ohlc;

public enum PoiExitPlan { Fixed2R, TrailingSwing }

/// <summary>Einstiegswunsch am 1m-Schluss: Einstieg zum OPEN der Kerze, die zu <see cref="DecidedAt"/> beginnt. RefPrice = Schluss der Signalkerze (Planung).</summary>
public sealed record PoiSimEntry(int Id, bool Long, decimal Stop, DateTimeOffset DecidedAt, decimal RefPrice, string DayKey);

/// <summary>Stopänderung: berechnet am Schluss <see cref="At"/>, gültig ab <see cref="EffectiveFrom"/> (nächste Kerze).</summary>
public sealed record PoiStopChange(DateTimeOffset At, DateTimeOffset EffectiveFrom, decimal From, decimal To, DateTimeOffset SwingBar, decimal SwingPrice, string Text);

public sealed record PoiSimTrade(int EntryId, bool Long, int Qty, DateTimeOffset EntryUtc, decimal Entry, decimal InitialStop, decimal? Target, DateTimeOffset ExitUtc,
    decimal Exit, string ExitReason, bool Ambiguous, decimal Gross, decimal Fees, decimal Net, decimal RPoints, decimal MfePoints, decimal PlannedRisk,
    decimal FinalStop, DateTimeOffset? TrailActiveUtc, IReadOnlyList<PoiStopChange> StopChanges, decimal MaePoints = 0m);

public sealed record PoiSimSkip(int EntryId, string Reason);

/// <summary>Positionsgröße: Budget je Trade (USD), max. Kontrakte, Tagesverlustlimit (USD, über alle Sessions desselben Tages).</summary>
public sealed record PoiSizing(decimal RiskBudget, int MaxContracts, decimal? DailyLossLimit);

/// <summary>
/// Risikomodell für den realistischen Lauf (höchstens eine offene Position). Ohne <see cref="RiskPerTrade"/>: feste Kontraktzahl.
/// Mit Budget: Kontrakte = abgerundet Budget / geplantes Risiko je Kontrakt, begrenzt auf <see cref="MaxContracts"/>; passt 1 Kontrakt nicht → Skip.
/// Tageslimit und max. Trades pro Tag gelten je Handelstag über alle Sessions (London + NY gemeinsam, kein Reset in der Pause).
/// Drawdown-Limit: erreicht der geschlossene Drawdown vom Höchststand das Limit, werden keine weiteren Trades eröffnet.
/// Die Größe hängt nur von Budget und Stopabstand ab – nie von vorherigen Ergebnissen (keine Vergrößerung nach Verlusten, kein Martingale).
/// </summary>
public sealed record PoiRiskModel(int FixedContracts = 1, decimal? RiskPerTrade = null, int MaxContracts = 1, decimal? DailyLossLimit = null,
    int? MaxTradesPerDay = null, decimal? DrawdownLimit = null);

/// <summary>Eine Session für den Simulator: 1m-Kerzen aufsteigend, Close-Out-Zeitpunkt, Einstiegswünsche.</summary>
public sealed record PoiSimSession(IReadOnlyList<Candle> Bars, DateTimeOffset CloseOutUtc, IReadOnlyList<PoiSimEntry> Entries);

/// <summary>
/// Trade-Simulation für „Momentum am Preislevel“ (docs/POI_MOMENTUM_RULES.md, Abschnitt 4). Fills über <see cref="OhlcFillRules"/>
/// (identisch mit <see cref="OhlcBacktestEngine"/>). Fix 2R: Initialstop + Ziel 2R. Trailing: kein Ziel, ab +1R Stop hinter dem letzten
/// bestätigten höheren Tief (tieferen Hoch) − 1 Tick; berechnet am Kerzenschluss, gültig ab der nächsten Kerze; ein Stop wird nur enger.
/// Nur Simulation – keine Orders.
/// </summary>
public sealed class PoiTradeSimulator
{
    private readonly decimal _tick, _pv, _fee, _slipTicks, _slip, _rMult;
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public PoiTradeSimulator(decimal tickSize, decimal pointValue, decimal feePerSide, decimal slippageTicks, decimal rMultiple = 2m)
    {
        if (tickSize <= 0 || pointValue <= 0) throw new ArgumentOutOfRangeException(nameof(tickSize));
        _tick = tickSize; _pv = pointValue; _fee = feePerSide; _slipTicks = slippageTicks; _slip = slippageTicks * tickSize; _rMult = rMultiple;
    }

    /// <summary>Kostenpuffer je Kontrakt: Gebühren beider Seiten + Slippage beider Seiten.</summary>
    public decimal CostBufferPerContract => 2m * _fee + 2m * _slipTicks * _tick * _pv;

    /// <summary>Geplantes Risiko je Kontrakt aus Signalkurs und Initialstop (vor dem Fill bekannt).</summary>
    public decimal PlannedRiskPerContract(PoiSimEntry e) => Math.Abs(e.RefPrice - e.Stop) * _pv + CostBufferPerContract;

    /// <summary>Unabhängig: genau dieser Einstieg, ohne Rücksicht auf andere Positionen (paarweiser Vergleich).</summary>
    public PoiSimTrade? RunOne(IReadOnlyList<Candle> bars, DateTimeOffset closeOut, PoiSimEntry e, PoiExitPlan plan, out string? skip)
    {
        int idx = IndexAt(bars, e.DecidedAt);
        return Simulate(bars, idx, closeOut, e, plan, 1, PlannedRiskPerContract(e), out skip);
    }

    /// <summary>Realistisch: höchstens eine offene Position über alle Sessions in zeitlicher Folge; optional Positionsgröße und Tageslimit.</summary>
    public (List<PoiSimTrade> Trades, List<PoiSimSkip> Skips) RunSequential(IEnumerable<PoiSimSession> sessions, PoiExitPlan plan, PoiSizing? sizing = null)
        => RunSequential(sessions, plan, sizing is { } z ? new PoiRiskModel(1, z.RiskBudget, z.MaxContracts, z.DailyLossLimit) : new PoiRiskModel());

    /// <summary>Realistisch mit Risikomodell (siehe <see cref="PoiRiskModel"/>).</summary>
    public (List<PoiSimTrade> Trades, List<PoiSimSkip> Skips) RunSequential(IEnumerable<PoiSimSession> sessions, PoiExitPlan plan, PoiRiskModel risk)
    {
        var trades = new List<PoiSimTrade>(); var skips = new List<PoiSimSkip>();
        var dayNet = new Dictionary<string, decimal>();
        var dayCount = new Dictionary<string, int>();
        DateTimeOffset busyUntil = DateTimeOffset.MinValue;
        decimal equity = 0m, peak = 0m;
        bool halted = false;
        foreach (var s in sessions)
            foreach (var e in s.Entries.OrderBy(x => x.DecidedAt).ThenBy(x => x.Id))
            {
                if (e.DecidedAt < busyUntil) { skips.Add(new(e.Id, "Position offen")); continue; }
                if (halted) { skips.Add(new(e.Id, "Drawdown-Limit erreicht – keine neuen Trades")); continue; }
                if (risk.DailyLossLimit is { } lim && dayNet.GetValueOrDefault(e.DayKey) <= -lim) { skips.Add(new(e.Id, "Tagesverlustlimit erreicht")); continue; }
                if (risk.MaxTradesPerDay is { } mt && dayCount.GetValueOrDefault(e.DayKey) >= mt) { skips.Add(new(e.Id, "max. Trades pro Tag erreicht")); continue; }
                int qty = Math.Max(1, risk.FixedContracts); decimal planned = PlannedRiskPerContract(e);
                if (risk.RiskPerTrade is { } budget)
                {
                    qty = Math.Min(risk.MaxContracts, (int)Math.Floor(budget / planned));
                    if (qty < 1) { skips.Add(new(e.Id, $"1 MNQ passt nicht ins Budget (geplant {planned.ToString("0.00", CultureInfo.InvariantCulture)} USD > {budget.ToString("0.00", CultureInfo.InvariantCulture)})")); continue; }
                }
                planned *= qty;
                var t = Simulate(s.Bars, IndexAt(s.Bars, e.DecidedAt), s.CloseOutUtc, e, plan, qty, planned, out var why);
                if (t is null) { skips.Add(new(e.Id, why ?? "kein Fill")); continue; }
                trades.Add(t);
                busyUntil = t.ExitUtc;
                dayNet[e.DayKey] = dayNet.GetValueOrDefault(e.DayKey) + t.Net;
                dayCount[e.DayKey] = dayCount.GetValueOrDefault(e.DayKey) + 1;
                equity += t.Net; peak = Math.Max(peak, equity);
                if (risk.DrawdownLimit is { } ddl && peak - equity >= ddl) halted = true;
            }
        return (trades, skips);
    }

    private static int IndexAt(IReadOnlyList<Candle> bars, DateTimeOffset open)
    {
        int lo = 0, hi = bars.Count - 1;
        while (lo <= hi) { int m = (lo + hi) / 2; var t = bars[m].OpenTime; if (t == open) return m; if (t < open) lo = m + 1; else hi = m - 1; }
        return -1;
    }

    private decimal Rt(decimal p) => Math.Round(p / _tick, MidpointRounding.AwayFromZero) * _tick;
    private static string Hm(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);
    private static string N(decimal d) => d.ToString("0.00", De);

    private PoiSimTrade? Simulate(IReadOnlyList<Candle> bars, int k0, DateTimeOffset closeOut, PoiSimEntry e, PoiExitPlan plan, int qty, decimal planned, out string? skip)
    {
        skip = null;
        if (k0 < 0) { skip = "Einstiegskerze fehlt (Lücke nach dem Signal)"; return null; }
        var b0 = bars[k0];
        if (b0.OpenTime >= closeOut) { skip = "Close-Out – keine Einstiege"; return null; }
        var side = e.Long ? PositionSide.Long : PositionSide.Short;
        decimal fill = e.Long ? b0.Open + _slip : b0.Open - _slip;
        decimal stop = Rt(e.Stop);
        if (e.Long ? stop >= fill : stop <= fill) { skip = "Stop nach Gap nicht auf der Verlustseite des Fills"; return null; }
        decimal r = Math.Abs(fill - stop);
        decimal? target = plan == PoiExitPlan.Fixed2R ? Rt(e.Long ? fill + _rMult * r : fill - _rMult * r) : null;
        decimal initial = stop, mfe = 0m, mae = 0m;
        decimal? next = null;
        DateTimeOffset? active = null;
        var changes = new List<PoiStopChange>();

        for (int k = k0; k < bars.Count; k++)
        {
            var b = bars[k];
            if (next is { } ns) { stop = ns; next = null; }          // am Schluss der Vorkerze berechnet → gilt ab dieser Kerze
            var x = OhlcFillRules.CheckStopTarget(b, side, stop, target, _slip);
            mfe = Math.Max(mfe, e.Long ? b.High - fill : fill - b.Low);
            mae = Math.Max(mae, e.Long ? fill - b.Low : b.High - fill);
            if (x.Hit)
            {
                string reason = x.Reason == OhlcExitReason.StopLoss && stop != initial ? "TrailingStop" : x.Reason.ToString();
                return Done(x.Price, x.Time(b), reason, x.Ambiguous);
            }
            if (b.CloseTime >= closeOut)
                return Done(e.Long ? b.Close - _slip : b.Close + _slip, b.CloseTime, "SessionClose", false);
            if (plan != PoiExitPlan.TrailingSwing || k + 1 >= bars.Count) continue;
            if (active is null && mfe >= r) active = b.CloseTime;
            if (active is null) continue;
            int j = k - 2;
            if (j < k0 || j - 2 < 0) continue;
            bool swing = e.Long
                ? bars[j].Low < bars[j - 1].Low && bars[j].Low < bars[j - 2].Low && bars[j].Low <= bars[j + 1].Low && bars[j].Low <= bars[j + 2].Low
                : bars[j].High > bars[j - 1].High && bars[j].High > bars[j - 2].High && bars[j].High >= bars[j + 1].High && bars[j].High >= bars[j + 2].High;
            if (!swing) continue;
            decimal cand = e.Long ? bars[j].Low - _tick : bars[j].High + _tick;
            if (e.Long ? cand <= stop : cand >= stop) continue;      // nur enger
            changes.Add(new(b.CloseTime, bars[k + 1].OpenTime, stop, cand, bars[j].OpenTime, e.Long ? bars[j].Low : bars[j].High,
                $"{Hm(b.CloseTime)} – {(e.Long ? "höheres Tief" : "tieferes Hoch")} {N(e.Long ? bars[j].Low : bars[j].High)} (1m {Hm(bars[j].OpenTime)}) bestätigt – Stop von {N(stop)} auf {N(cand)}, gültig ab {Hm(bars[k + 1].OpenTime)}"));
            next = cand;
        }
        var last = bars[^1];
        return Done(e.Long ? last.Close - _slip : last.Close + _slip, last.CloseTime, "EndOfData", false);

        PoiSimTrade Done(decimal px, DateTimeOffset at, string reason, bool amb)
        {
            decimal gross = (px - fill) * (e.Long ? 1m : -1m) * _pv * qty, fees = 2m * _fee * qty;
            return new PoiSimTrade(e.Id, e.Long, qty, b0.OpenTime, fill, initial, target, at, px, reason, amb, gross, fees, gross - fees, r, mfe, planned, stop, active, changes, mae);
        }
    }
}
