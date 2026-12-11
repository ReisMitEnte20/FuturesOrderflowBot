using System.Globalization;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.Backtesting.Ohlc;

// Ausführung Smart Orderflow V2 (docs/SMART_ORDERFLOW_V2_RULES.md, Abschnitte 7–8). Fills über OhlcFillRules (wie alle OHLC-Simulatoren).
// Signal am 1m-Schluss → Market zum Open der nächsten Kerze ± Slippage. Berührt eine Kerze Stop und Ziel: Stop zuerst (mehrdeutig).
// Stops werden nur enger und gelten ab der nächsten Kerze. Keine Martingale, kein Nachkaufen, keine Größenerhöhung nach Verlusten. Nur Simulation.

public enum V2Exit { V1, T5, T10, T15, T30, R2T30, Opp, Trail, Free }

/// <summary>Einstiegswunsch. RBounds: R &lt; 1 oder &gt; 25 Punkte → kein Trade (S2–S4; S1/V1 ohne Grenzen). Gap = Datenlücke am Signal.</summary>
public sealed record V2SimEntry(int Id, bool Long, decimal Stop, decimal? OppTarget, DateTimeOffset DecidedAt, decimal RefPrice, string DayKey, bool RBounds,
    string Strategy, decimal? Atr = null, bool Gap = false);
public sealed record V2SimSession(IReadOnlyList<Candle> Bars, DateTimeOffset CloseOutUtc, IReadOnlyList<V2SimEntry> Entries, string Key = "");
public sealed record V2StopChange(DateTimeOffset At, DateTimeOffset EffectiveFrom, decimal From, decimal To, string Text);
public sealed record V2SimTrade(int EntryId, string Strategy, bool Long, int Qty, DateTimeOffset EntryUtc, decimal Entry, decimal InitialStop, decimal? Target,
    DateTimeOffset ExitUtc, decimal Exit, string ExitReason, bool Ambiguous, decimal Gross, decimal Fees, decimal Net, decimal RPoints, decimal MfePoints, decimal MaePoints,
    int Bars, decimal FinalStop, IReadOnlyList<V2StopChange> StopChanges, IReadOnlyList<int?> MinutesToR, decimal PlannedRisk,
    decimal OpenLossSurePoints = 0m, decimal OpenLossMaxPoints = 0m);
// MaePoints = Kerzen-MAE inkl. Ausstiegskerze (Analysewert, NICHT als offener Verlust verwendbar: der Teil der Stop-Kerze jenseits des Stops lag nach dem Ausstieg).
// OpenLossSurePoints = sicher erlittener offener Verlust (Kerzen vollständig in der Position; bei Stop der realisierte Ausstieg).
// OpenLossMaxPoints = höchstens möglicher offener Verlust (zusätzlich das Extrem der Ausstiegskerze, wenn die Reihenfolge Ziel/Extrem in der Kerze unbekannt ist).
public sealed record V2SimSkip(int EntryId, string Reason);

/// <summary>Ergebnis eines Limit-Einstiegs: gefüllt (Kerze, Preis, im Kerzeninneren = Reihenfolge zum Ziel unbekannt) oder verfallen (bis wann der Platz belegt war).</summary>
public sealed record V2LimitFill(bool Filled, int FillIndex, decimal FillPrice, bool Intrabar, DateTimeOffset BusyUntil, string? Reason);

/// <summary>
/// Risikomodell (Simulation). Standard = 1 MNQ ohne Grenzen (Hauptvergleich). Alle Werte in USD. Größe hängt nur von Budget und Stopabstand ab,
/// optional reduziert im Drawdown – nie größer nach Verlusten. AtrStop: Stop = Signalkurs ∓ AtrMult × ATR14(1m) statt Strukturstop.
/// </summary>
public sealed record V2RiskModel(int Contracts = 1, decimal? RiskPerTrade = null, int MaxContracts = 1, bool AtrStop = false, decimal AtrMult = 1.5m,
    decimal? DailyLossLimit = null, decimal? DrawdownLimit = null, int? MaxTradesPerDay = null, int? PauseAfterLosses = null, decimal? ReduceAtDrawdown = null,
    decimal ReduceFactor = 0.5m, bool LockOnGap = false, decimal ExtraCostPerTrade = 0m);

public sealed class OrderflowV2Simulator
{
    public const decimal MinRiskPoints = 1.0m, MaxRiskPoints = 25m;
    public static readonly decimal[] RLevels = { 0.5m, 1m, 1.5m, 2m, 3m };
    private readonly decimal _tick, _pv, _fee, _slipTicks, _slip;
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string N(decimal d) => d.ToString("0.##", De);
    private static string Hm(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string Label(V2Exit x) => x switch
    {
        V2Exit.V1 => "V1: Ziel 2R bis Close-Out", V2Exit.T5 => "Zeit 5 min", V2Exit.T10 => "Zeit 10 min", V2Exit.T15 => "Zeit 15 min", V2Exit.T30 => "Zeit 30 min",
        V2Exit.R2T30 => "Ziel 2R, max. 30 min", V2Exit.Opp => "Ziel nächste Gegenzone (≥ 1R)", V2Exit.Trail => "Struktur-Trailing ab +1R", _ => "frei (nur Initialstop)",
    };

    public OrderflowV2Simulator(decimal tickSize, decimal pointValue, decimal feePerSide, decimal slippageTicks)
    {
        if (tickSize <= 0 || pointValue <= 0) throw new ArgumentOutOfRangeException(nameof(tickSize));
        _tick = tickSize; _pv = pointValue; _fee = feePerSide; _slipTicks = slippageTicks; _slip = slippageTicks * tickSize;
    }

    public decimal CostBufferPerContract => 2m * _fee + 2m * _slipTicks * _tick * _pv;

    public static Dictionary<DateTimeOffset, int> Index(IReadOnlyList<Candle> bars)
    {
        var d = new Dictionary<DateTimeOffset, int>(bars.Count);
        for (int k = 0; k < bars.Count; k++) d[bars[k].OpenTime] = k;
        return d;
    }

    private decimal Rt(decimal p) => Math.Round(p / _tick, MidpointRounding.AwayFromZero) * _tick;

    /// <summary>Höchstens eine Position über alle Sessions in Zeitfolge; Ausstieg je Einstieg (z. B. je Strategie), Risikomodell optional.</summary>
    /// <param name="dtm">Optional: Tagesmanagement entscheidet vor jedem neuen Einstieg (docs/DAILY_TRADE_MANAGEMENT_RULES.md); ohne Engine unverändert.</param>
    public (List<V2SimTrade> Trades, List<V2SimSkip> Skips) RunSequential(IEnumerable<V2SimSession> sessions, Func<V2SimEntry, V2Exit> exitOf, V2RiskModel? risk = null,
        DailyTradeManagementEngine? dtm = null)
    {
        risk ??= new V2RiskModel();
        var trades = new List<V2SimTrade>(); var skips = new List<V2SimSkip>();
        var dayNet = new Dictionary<string, decimal>(); var dayCount = new Dictionary<string, int>(); var dayStreak = new Dictionary<string, int>();
        DateTimeOffset busyUntil = DateTimeOffset.MinValue;
        decimal equity = 0m, peak = 0m;
        bool halted = false;
        foreach (var s in sessions)
        {
            Dictionary<DateTimeOffset, int>? idx = null;
            foreach (var e0 in s.Entries.OrderBy(x => x.DecidedAt).ThenBy(x => x.Id))
            {
                var e = e0;
                if (e.DecidedAt < busyUntil) { skips.Add(new(e.Id, "Position offen")); dtm?.PositionOpen(e.DayKey, s.Key, e.DecidedAt, e.Id); continue; }
                if (halted) { skips.Add(new(e.Id, "Gesamt-Drawdown-Limit erreicht")); continue; }
                if (risk.LockOnGap && e.Gap) { skips.Add(new(e.Id, "Sperre: Datenlücke am Signal")); continue; }
                if (risk.DailyLossLimit is { } lim && dayNet.GetValueOrDefault(e.DayKey) <= -lim) { skips.Add(new(e.Id, "Tagesverlustlimit erreicht")); continue; }
                if (risk.MaxTradesPerDay is { } mt && dayCount.GetValueOrDefault(e.DayKey) >= mt) { skips.Add(new(e.Id, "max. Trades pro Tag erreicht")); continue; }
                if (risk.PauseAfterLosses is { } pl && dayStreak.GetValueOrDefault(e.DayKey) >= pl) { skips.Add(new(e.Id, $"Pause nach {pl} Verlusten in Folge")); continue; }
                if (risk.AtrStop)
                {
                    if (e.Atr is not { } atr || atr <= 0) { skips.Add(new(e.Id, "Sperre: ATR nicht verfügbar")); continue; }
                    e = e with { Stop = e.Long ? e.RefPrice - risk.AtrMult * atr : e.RefPrice + risk.AtrMult * atr };
                }
                decimal planned = Math.Abs(e.RefPrice - e.Stop) * _pv + CostBufferPerContract;
                int qty = Math.Max(1, risk.Contracts);
                if (dtm is not null)
                {
                    var d = dtm.Decide(e.DayKey, s.Key, e.DecidedAt, e.Id, planned * qty);
                    if (d.Action is DtmAction.StopDay or DtmAction.StopSession or DtmAction.Wait) { skips.Add(new(e.Id, "Tagesmanagement: " + d.Reason)); continue; }
                    if (d.Action == DtmAction.ReducedRisk) qty = Math.Max(1, (int)Math.Floor(qty * dtm.Rules.ReduceFactor));
                }
                if (risk.RiskPerTrade is { } budget)
                {
                    qty = Math.Min(risk.MaxContracts, (int)Math.Floor(budget / planned));
                    if (qty < 1) { skips.Add(new(e.Id, "1 MNQ passt nicht ins Risikobudget")); continue; }
                }
                if (risk.ReduceAtDrawdown is { } rd && peak - equity >= rd) qty = Math.Max(1, (int)Math.Floor(qty * risk.ReduceFactor));
                idx ??= Index(s.Bars);
                var t = Simulate(s.Bars, idx.TryGetValue(e.DecidedAt, out var k) ? k : -1, s.CloseOutUtc, e, exitOf(e), qty, out var why);
                if (t is null) { skips.Add(new(e.Id, why ?? "kein Trade")); dtm?.NotTradable(e.DayKey, s.Key, e.DecidedAt, e.Id, why ?? "kein Trade"); continue; }
                if (risk.ExtraCostPerTrade != 0) t = t with { Fees = t.Fees + risk.ExtraCostPerTrade * qty, Net = t.Net - risk.ExtraCostPerTrade * qty };
                trades.Add(t);
                busyUntil = t.ExitUtc;
                dtm?.OnClosed(e.DayKey, s.Key, t.ExitUtc, e.Id, t.Net);
                dayNet[e.DayKey] = dayNet.GetValueOrDefault(e.DayKey) + t.Net;
                dayCount[e.DayKey] = dayCount.GetValueOrDefault(e.DayKey) + 1;
                dayStreak[e.DayKey] = t.Net < 0 ? dayStreak.GetValueOrDefault(e.DayKey) + 1 : 0;
                equity += t.Net; peak = Math.Max(peak, equity);
                if (risk.DrawdownLimit is { } ddl && peak - equity >= ddl) halted = true;
            }
        }
        return (trades, skips);
    }

    /// <summary>Genau ein Einstieg mit genau einem Ausstieg, unabhängig von anderen Positionen (gleiche Einstiege je Ausstieg vergleichen).</summary>
    public V2SimTrade? Simulate(IReadOnlyList<Candle> bars, int k0, DateTimeOffset closeOut, V2SimEntry e, V2Exit exit, int qty, out string? skip)
    {
        skip = null;
        if (k0 < 0) { skip = "Einstiegskerze fehlt (Lücke oder Sessionende)"; return null; }
        var b0 = bars[k0];
        if (b0.OpenTime >= closeOut) { skip = "Close-Out – keine Einstiege"; return null; }
        return Core(bars, k0, closeOut, e, exit, qty, e.Long ? b0.Open + _slip : b0.Open - _slip, 0, out skip);
    }

    /// <summary>
    /// Limit-Einstieg (docs/LUCID_LIMIT_REGISTER.md): aktiv ab Kerze k0 (erste Kerze nach dem Signal) für <paramref name="validBars"/> Kerzen, nie ab Close-Out.
    /// Fill nur bei Durchhandel um <paramref name="throughTicks"/> Ticks (Long: Tief ≤ Limit − n Ticks), zum Limit ohne Slippage; öffnet die Kerze bereits
    /// so weit jenseits, zum Open. Fill im Kerzeninneren: Stop in derselben Kerze sicher danach, Ziel unbekannt → <paramref name="targetInFillBar"/> false = Ziel
    /// in der Fill-Kerze nicht werten (Hauptregel), true = werten (Gegenprobe). Danach Ausstieg wie <see cref="Simulate"/>.
    /// </summary>
    public V2SimTrade? SimulateLimit(IReadOnlyList<Candle> bars, int k0, DateTimeOffset closeOut, V2SimEntry e, decimal limit, int validBars, int throughTicks,
        bool targetInFillBar, V2Exit exit, int qty, out V2LimitFill fill, out string? skip)
    {
        skip = null;
        fill = new V2LimitFill(false, -1, 0m, false, e.DecidedAt, null);
        if (k0 < 0) { skip = "Einstiegskerze fehlt (Lücke oder Sessionende)"; fill = fill with { Reason = skip }; return null; }
        if (bars[k0].OpenTime >= closeOut) { skip = "Close-Out – keine Einstiege"; fill = fill with { Reason = skip }; return null; }
        decimal lim = Rt(limit), thr = throughTicks * _tick;
        DateTimeOffset busy = e.DecidedAt;
        for (int k = k0; k < bars.Count && k < k0 + validBars; k++)
        {
            var b = bars[k];
            if (b.OpenTime >= closeOut) break;
            busy = b.CloseTime;
            bool hit = e.Long ? b.Low <= lim - thr : b.High >= lim + thr;
            if (!hit) continue;
            bool atOpen = e.Long ? b.Open <= lim - thr : b.Open >= lim + thr;
            decimal px = atOpen ? b.Open : lim;
            fill = new V2LimitFill(true, k, px, !atOpen, b.CloseTime, null);
            var t = Core(bars, k, closeOut, e, exit, qty, px, atOpen ? 0 : targetInFillBar ? 2 : 1, out skip);
            if (t is null) fill = fill with { Reason = skip };
            else fill = fill with { BusyUntil = t.ExitUtc };
            return t;
        }
        skip = "Limit nicht gefüllt";
        fill = fill with { BusyUntil = busy, Reason = skip };
        return null;
    }

    /// <param name="firstBar">0 = Fill zum Open (ganze Kerze in der Position), 1 = Fill im Kerzeninneren, Ziel in der Fill-Kerze nicht werten,
    /// 2 = Fill im Kerzeninneren, Ziel werten (zum Zielpreis, nie zum Open – der Open lag vor dem Fill).</param>
    private V2SimTrade? Core(IReadOnlyList<Candle> bars, int k0, DateTimeOffset closeOut, V2SimEntry e, V2Exit exit, int qty, decimal fill, int firstBar, out string? skip)
    {
        skip = null;
        var b0 = bars[k0];
        var side = e.Long ? PositionSide.Long : PositionSide.Short;
        decimal stop = Rt(e.Stop);
        if (e.Long ? stop >= fill : stop <= fill) { skip = "Stop nach Gap nicht auf der Verlustseite des Fills"; return null; }
        decimal r = Math.Abs(fill - stop);
        if (e.RBounds && r < MinRiskPoints) { skip = "R < 1 Punkt"; return null; }
        if (e.RBounds && r > MaxRiskPoints) { skip = "R > 25 Punkte"; return null; }
        decimal? target = exit is V2Exit.V1 or V2Exit.R2T30 ? Rt(e.Long ? fill + 2m * r : fill - 2m * r) : null;
        if (exit == V2Exit.Opp)
        {
            if (e.OppTarget is { } tc)
            {
                decimal dist = e.Long ? tc - fill : fill - tc;
                if (dist < r) { skip = "Gegenzone < 1R"; return null; }
                target = Rt(tc);
            }
            else target = Rt(e.Long ? fill + 2m * r : fill - 2m * r);
        }
        int maxBars = exit switch { V2Exit.T5 => 5, V2Exit.T10 => 10, V2Exit.T15 => 15, V2Exit.T30 or V2Exit.R2T30 => 30, _ => int.MaxValue };
        decimal initial = stop, mfe = 0m, mae = 0m, sure = 0m, maxOpen = 0m;
        decimal? next = null;
        bool armed = false;
        var toR = new int?[RLevels.Length];
        var changes = new List<V2StopChange>();
        for (int k = k0; k < bars.Count; k++)
        {
            var b = bars[k];
            if (next is { } ns) { stop = ns; next = null; }
            var x = OhlcFillRules.CheckStopTarget(b, side, stop, firstBar == 1 && k == k0 ? null : target, _slip);
            if (firstBar == 2 && k == k0 && x.Hit && x.AtOpen && x.Reason == OhlcExitReason.TakeProfit) x = x with { Price = target!.Value, AtOpen = false };
            int held = k - k0 + 1;
            mfe = Math.Max(mfe, e.Long ? b.High - fill : fill - b.Low);
            mae = Math.Max(mae, e.Long ? fill - b.Low : b.High - fill);
            decimal adv = Math.Max(0m, e.Long ? fill - b.Low : b.High - fill);
            for (int q = 0; q < RLevels.Length; q++) if (toR[q] is null && mfe >= RLevels[q] * r) toR[q] = held;
            if (x.Hit)
            {
                // Ausstieg innerhalb der Kerze: Stop → realisierter Ausstieg ist der offene Verlust; Ziel → Extrem der Kerze nur möglicherweise vor dem Ziel.
                decimal exitAdv = Math.Max(0m, e.Long ? fill - x.Price : x.Price - fill);
                if (x.Reason == OhlcExitReason.StopLoss) { sure = Math.Max(sure, exitAdv); maxOpen = Math.Max(maxOpen, Math.Max(sure, exitAdv)); }
                else maxOpen = Math.Max(maxOpen, Math.Max(sure, adv));
                string reason = x.Reason == OhlcExitReason.StopLoss && stop != initial ? "TrailingStop" : x.Reason.ToString();
                return Done(x.Price, x.Time(b), reason, x.Ambiguous, held);
            }
            sure = Math.Max(sure, adv); maxOpen = Math.Max(maxOpen, sure);   // Kerze vollständig in der Position
            if (b.CloseTime >= closeOut) return Done(e.Long ? b.Close - _slip : b.Close + _slip, b.CloseTime, "SessionClose", false, held);
            if (held >= maxBars) return Done(e.Long ? b.Close - _slip : b.Close + _slip, b.CloseTime, "TimeExit", false, held);
            if (exit != V2Exit.Trail || k + 1 >= bars.Count) continue;
            if (!armed && mfe >= r) armed = true;
            if (!armed) continue;
            int j = k - 2;                                          // Swing (2/2) an j, bestätigt am Schluss von k
            if (j < k0 || j - 2 < 0) continue;
            bool swing = e.Long
                ? bars[j].Low < bars[j - 1].Low && bars[j].Low < bars[j - 2].Low && bars[j].Low <= bars[j + 1].Low && bars[j].Low <= bars[j + 2].Low
                : bars[j].High > bars[j - 1].High && bars[j].High > bars[j - 2].High && bars[j].High >= bars[j + 1].High && bars[j].High >= bars[j + 2].High;
            if (!swing) continue;
            decimal cand = e.Long ? bars[j].Low - _tick : bars[j].High + _tick;
            if (e.Long ? cand <= stop : cand >= stop) continue;   // nur enger
            changes.Add(new(b.CloseTime, bars[k + 1].OpenTime, stop, cand,
                $"{Hm(b.CloseTime)} – {(e.Long ? "höheres Tief" : "tieferes Hoch")} {N(e.Long ? bars[j].Low : bars[j].High)} ({Hm(bars[j].OpenTime)}) bestätigt: Stop {N(stop)} → {N(cand)} ab {Hm(bars[k + 1].OpenTime)}"));
            next = cand;
        }
        var last = bars[^1];
        return Done(e.Long ? last.Close - _slip : last.Close + _slip, last.CloseTime, "EndOfData", false, bars.Count - k0);

        V2SimTrade Done(decimal px, DateTimeOffset at, string reason, bool amb, int held)
        {
            decimal gross = (px - fill) * (e.Long ? 1m : -1m) * _pv * qty, fees = 2m * _fee * qty;
            return new V2SimTrade(e.Id, e.Strategy, e.Long, qty, b0.OpenTime, fill, initial, target, at, px, reason, amb, gross, fees, gross - fees, r, mfe, mae, held, stop,
                changes, toR, Math.Round((r * _pv + CostBufferPerContract) * qty, 2), sure, Math.Max(maxOpen, sure));
        }
    }
}
