using System.Globalization;
using TradingBot.Application.Sessions;
using TradingBot.Core.Interfaces;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research;

/// <summary>Ergebnis einer Setup-Erkennung am Schluss einer 1m-Kerze (Kerzenvariante, keine Orders).</summary>
public sealed record CandleSetup(SignalDirection Direction, decimal StopPrice, string Reason);

/// <summary>Eine geschlossene, VOLLSTÄNDIGE 5m-Kerze aus fünf 1m-Kerzen derselben Session (bekannt ab ihrem Schluss).</summary>
public sealed record FiveMinuteBar(DateTimeOffset OpenTime, decimal Open, decimal High, decimal Low, decimal Close)
{
    public DateTimeOffset CloseTime => OpenTime.AddMinutes(5);
}

/// <summary>
/// Gemeinsamer Rahmen der Kerzenvarianten der Strategiesuche V2 (docs/STRATEGY_RESEARCH_V2_FREEZE.md) für die bestehende
/// <c>OhlcBacktestEngine</c>: 1m-Kerzen einer Session (London ODER New York laut Sessionplan), daraus 5m-Kerzen (Raster :00/:05, nur
/// vollständig), Signal am 1m-Schluss → Einstieg am OPEN der nächsten 1m-Kerze (EntryBarOpenTime), Stop als Preis, Ziel k·R ab Fill.
/// Glattstellung am Schluss der Kerze, die zum Close-Out endet, oder nach Zeitablauf. KEINE Tick-Reihenfolge, KEIN Delta, KEIN 4RxV.
///
/// Positionsnachführung: Die Engine meldet der Strategie keine Fills. Damit nie ein Gegensignal eine offene Position dreht, führt die
/// Strategie die Position mit exakt den Engine-Regeln mit (Fill = Open ± Slippage, Stop-Gap zum Open, Ziel als Limit, Stop vor Ziel bei
/// Mehrdeutigkeit) und sendet neue Signale nur ohne offene Position. Der Lauf muss 0 Gegensignal-Schließungen zeigen.
/// </summary>
public abstract class SessionCandleSetupStrategy : IStrategy
{
    private readonly TradingSessionSchedule _schedule;
    private readonly decimal _rMult;
    private readonly int? _timeStopMinutes;
    private decimal _tick = 0.25m, _slipTicks = 1m;

    protected SessionCandleSetupStrategy(TradingSessionSchedule schedule, decimal rMultiple, int? timeStopMinutes)
    {
        _schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
        if (rMultiple <= 0) throw new ArgumentOutOfRangeException(nameof(rMultiple));
        _rMult = rMultiple;
        _timeStopMinutes = timeStopMinutes;
    }

    public abstract string Name { get; }
    public decimal RewardMultiple => _rMult;
    public int? TimeStopMinutes => _timeStopMinutes;
    public decimal TickSize => _tick;

    // ---- Zustand je Session ----
    private string? _sessionId;
    private PlannedSessionWindow? _window;
    private readonly List<Candle> _bucket = new();
    private DateTimeOffset? _bucketStart;
    protected List<FiveMinuteBar> FiveMinuteBars { get; } = new();
    protected Candle? PreviousBar { get; private set; }

    // ---- Positionsnachführung (Engine-Regeln) ----
    private (SignalDirection Dir, decimal Stop, DateTimeOffset EntryOpen)? _pending;
    private (bool Long, decimal Entry, decimal Sl, decimal Tp, DateTimeOffset EntryTime)? _pos;

    /// <summary>Zähler für den Bericht.</summary>
    public int SignalsSent { get; private set; }
    public int TimeStops { get; private set; }
    public int CloseOuts { get; private set; }
    public int SkippedBothDirections { get; protected set; }

    public void Initialize(StrategyExecutionContext context)
    {
        Reset();
        if (context.Instrument?.TickSize is > 0 and var ts) _tick = ts;
        var p = context.Config?.Parameters;
        if (p is not null && p.TryGetValue("SlippageTicks", out var s) && decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var sv) && sv >= 0) _slipTicks = sv;
    }

    /// <summary>Für Läufe ohne Kontext (Tests/Runner): Tickgröße und Slippage der Engine setzen.</summary>
    public SessionCandleSetupStrategy WithExecution(decimal tickSize, decimal slippageTicks)
    {
        _tick = tickSize; _slipTicks = slippageTicks; return this;
    }

    public void Reset()
    {
        _sessionId = null; _window = null; _bucket.Clear(); _bucketStart = null; FiveMinuteBars.Clear(); PreviousBar = null;
        _pending = null; _pos = null; SignalsSent = 0; TimeStops = 0; CloseOuts = 0; SkippedBothDirections = 0;
        ResetSession();
    }

    /// <summary>Ideenspezifischer Zustand je Session zurücksetzen.</summary>
    protected abstract void ResetSession();

    /// <summary>Ideenspezifische Erkennung am Schluss von <paramref name="bar"/>; nur aufgerufen, wenn flach und Einstiege erlaubt.
    /// Darf trotzdem Zustand fortschreiben (z. B. Kandidaten verwerfen).</summary>
    protected abstract CandleSetup? Detect(Candle bar, bool entriesAllowed);

    /// <summary>Wird nach jeder neu geschlossenen, vollständigen 5m-Kerze aufgerufen.</summary>
    protected virtual void OnFiveMinuteClosed(FiveMinuteBar bar) { }

    /// <summary>Nur lesend für abgeleitete Varianten: offene (nachgeführte) Position und aktuelles Sessionfenster.</summary>
    protected bool IsPositionOpen => _pos is not null;
    protected PlannedSessionWindow? SessionWindow => _window;

    protected decimal Round(decimal px) => _tick <= 0 ? px : Math.Round(px / _tick, MidpointRounding.AwayFromZero) * _tick;

    public TradeSignal? OnCandle(Candle bar)
    {
        var st = _schedule.StateAt(bar.OpenTime);
        if (st.Current is null) return null;                         // außerhalb jeder Session dieses Plans
        if (st.Current.Id != _sessionId)
        {
            // Neue Session: alles neu (kein Übertrag von Levels, Trend, Kandidaten oder Position).
            _sessionId = st.Current.Id; _window = st.Current;
            _bucket.Clear(); _bucketStart = null; FiveMinuteBars.Clear(); PreviousBar = null; _pending = null; _pos = null;
            ResetSession();
        }
        var w = _window!;

        // (1) Positionsnachführung exakt wie die Engine: Pending am Open, dann Stop/Ziel gegen die Kerze.
        decimal slip = _slipTicks * _tick;
        if (_pending is { } p)
        {
            _pending = null;
            if (p.EntryOpen == bar.OpenTime)
            {
                bool lg = p.Dir == SignalDirection.Long;
                decimal fill = lg ? bar.Open + slip : bar.Open - slip;
                decimal stop = Round(p.Stop);
                bool valid = lg ? stop < fill : stop > fill;
                decimal r = Math.Abs(fill - stop);
                if (valid && r > 0)
                    _pos = (lg, fill, stop, Round(lg ? fill + _rMult * r : fill - _rMult * r), bar.OpenTime);
            }
        }
        if (_pos is { } q)
        {
            bool hit = q.Long
                ? bar.Open <= q.Sl || bar.Open >= q.Tp || bar.Low <= q.Sl || bar.High >= q.Tp
                : bar.Open >= q.Sl || bar.Open <= q.Tp || bar.High >= q.Sl || bar.Low <= q.Tp;
            if (hit) _pos = null;
        }

        // (2) 5m-Kerzen aus 1m bilden (Raster :00/:05; nur vollständig mit 5 Minuten).
        var b5 = new DateTimeOffset(bar.OpenTime.Year, bar.OpenTime.Month, bar.OpenTime.Day, bar.OpenTime.Hour, bar.OpenTime.Minute / 5 * 5, 0, TimeSpan.Zero);
        if (_bucketStart != b5) { _bucket.Clear(); _bucketStart = b5; }
        _bucket.Add(bar);
        if (bar.CloseTime == b5.AddMinutes(5))
        {
            if (_bucket.Count == 5)
            {
                var fb = new FiveMinuteBar(b5, _bucket[0].Open, _bucket.Max(x => x.High), _bucket.Min(x => x.Low), _bucket[^1].Close);
                FiveMinuteBars.Add(fb);
                OnFiveMinuteClosed(fb);
            }
            _bucket.Clear(); _bucketStart = null;
        }

        TradeSignal? signal = null;
        // (3) Close-Out / Zeitablauf: offene Position am Schluss dieser Kerze glattstellen.
        if (_pos is { } o)
        {
            bool closeOut = bar.CloseTime >= w.CloseOutUtc;
            bool timeUp = _timeStopMinutes is int tm && bar.CloseTime - o.EntryTime >= TimeSpan.FromMinutes(tm);
            if (closeOut || timeUp)
            {
                _pos = null;
                if (closeOut) CloseOuts++; else TimeStops++;
                signal = new TradeSignal
                {
                    StrategyName = Name, Symbol = bar.Symbol, Direction = SignalDirection.Flat, Timestamp = bar.CloseTime, ReferencePrice = bar.Close,
                    FlattenAtClose = true,
                    Reason = closeOut ? $"Close-Out {w.Label} ({w.CloseOutUtc:HH:mm} UTC)" : $"Zeitablauf {_timeStopMinutes} min",
                };
            }
        }

        // (4) Setup-Erkennung (Zustand läuft immer mit; ein Signal nur ohne Position und vor dem Close-Out).
        bool allowed = _pos is null && signal is null && bar.CloseTime < w.CloseOutUtc;
        var setup = Detect(bar, allowed);
        PreviousBar = bar;
        if (signal is not null || !allowed || setup is null) return signal;

        _pending = (setup.Direction, setup.StopPrice, bar.CloseTime);
        SignalsSent++;
        return new TradeSignal
        {
            StrategyName = Name, Symbol = bar.Symbol, Direction = setup.Direction, Timestamp = bar.CloseTime, ReferencePrice = bar.Close,
            SuggestedQuantity = 1, SuggestedStopLossPrice = setup.StopPrice, SuggestedTakeProfitRMultiple = _rMult,
            EntryBarOpenTime = bar.CloseTime, FlattenDeadline = w.CloseOutUtc,
            Reason = $"{setup.Reason}; Stop {setup.StopPrice.ToString(CultureInfo.InvariantCulture)}; Ziel {_rMult.ToString(CultureInfo.InvariantCulture)}R ab Fill; Einstieg Open der nächsten 1m-Kerze",
        };
    }
}

/// <summary>Idee A – Fehlausbruch (Kerzenvariante von fehlausbruch-delta-v1): Level = zuletzt geschlossene 5m-Kerze; die erste danach
/// beginnende 1m-Kerze, die das Tief (Hoch) unterschreitet (überschreitet), muss wieder innerhalb schließen. Stop = 1m-Extrem ∓ 1 Tick.</summary>
public sealed class FailedBreakoutCandleStrategy : SessionCandleSetupStrategy
{
    public FailedBreakoutCandleStrategy(TradingSessionSchedule schedule, decimal rMultiple) : base(schedule, rMultiple, timeStopMinutes: null) { }
    public override string Name => $"A Fehlausbruch (Kerzen) {RewardMultiple:0.#}R";

    private FiveMinuteBar? _level;
    private bool _longUsed, _shortUsed;

    protected override void ResetSession() { _level = null; _longUsed = _shortUsed = false; }

    protected override void OnFiveMinuteClosed(FiveMinuteBar bar) { _level = bar; _longUsed = _shortUsed = false; }

    protected override CandleSetup? Detect(Candle c, bool entriesAllowed)
    {
        if (_level is not { } lv || c.OpenTime < lv.CloseTime) return null;
        bool brkLow = !_longUsed && c.Low < lv.Low, brkHigh = !_shortUsed && c.High > lv.High;
        if (brkLow) _longUsed = true;      // je Level und Richtung genau ein Kandidat (die erste Kerze, die das Level bricht)
        if (brkHigh) _shortUsed = true;
        bool longOk = brkLow && c.Close > lv.Low, shortOk = brkHigh && c.Close < lv.High;
        if (longOk && shortOk) { SkippedBothDirections++; return null; }   // beide Richtungen in einer Kerze: kein eindeutiges Signal
        if (!entriesAllowed) return null;
        if (longOk) return new(SignalDirection.Long, c.Low - TickSize, $"A Long: 1m {c.OpenTime:HH:mm} Tief {c.Low} < 5m-Tief {lv.Low} ({lv.OpenTime:HH:mm}), Schluss {c.Close} wieder darüber");
        if (shortOk) return new(SignalDirection.Short, c.High + TickSize, $"A Short: 1m {c.OpenTime:HH:mm} Hoch {c.High} > 5m-Hoch {lv.High} ({lv.OpenTime:HH:mm}), Schluss {c.Close} wieder darunter");
        return null;
    }
}

/// <summary>Idee B – Ausbruch mit Rücktest: Level = Hoch/Tief der letzten 6 geschlossenen 5m-Kerzen; 1m schließt jenseits; innerhalb von
/// 10 1m-Kerzen eine Kerze, die das Level berührt und jenseits schließt = Signal. Schluss zurück hinter das Level verwirft.</summary>
public sealed class BreakoutRetestCandleStrategy : SessionCandleSetupStrategy
{
    public const int LevelBars = 6, RetestWindow = 10;
    public BreakoutRetestCandleStrategy(TradingSessionSchedule schedule, decimal rMultiple) : base(schedule, rMultiple, timeStopMinutes: 60) { }
    public override string Name => $"B Ausbruch+Rücktest (Kerzen) {RewardMultiple:0.#}R";

    private (decimal Level, int Age)? _long, _short;
    private decimal? _lastLongLevel, _lastShortLevel;

    protected override void ResetSession() { _long = _short = null; _lastLongLevel = _lastShortLevel = null; }

    protected override CandleSetup? Detect(Candle c, bool entriesAllowed)
    {
        CandleSetup? res = null;
        // laufende Kandidaten: Rücktest oder Verwerfen
        if (_long is { } L)
        {
            if (c.Low <= L.Level && c.Close > L.Level) { _long = null; if (entriesAllowed) res = new(SignalDirection.Long, c.Low - TickSize, $"B Long: Rücktest 1m {c.OpenTime:HH:mm} Tief {c.Low} ≤ Level {L.Level}, Schluss {c.Close} darüber"); }
            else if (c.Close <= L.Level || L.Age + 1 >= RetestWindow) _long = null;
            else _long = (L.Level, L.Age + 1);
        }
        if (_short is { } S)
        {
            if (c.High >= S.Level && c.Close < S.Level) { _short = null; if (entriesAllowed && res is null) res = new(SignalDirection.Short, c.High + TickSize, $"B Short: Rücktest 1m {c.OpenTime:HH:mm} Hoch {c.High} ≥ Level {S.Level}, Schluss {c.Close} darunter"); }
            else if (c.Close >= S.Level || S.Age + 1 >= RetestWindow) _short = null;
            else _short = (S.Level, S.Age + 1);
        }
        if (res is not null) return res;
        // neuer Ausbruch (Level aus den 6 zuletzt geschlossenen 5m-Kerzen, vor dieser 1m-Kerze bekannt)
        var known = FiveMinuteBars.Where(x => x.CloseTime <= c.OpenTime).ToList();
        if (known.Count >= LevelBars)
        {
            var last = known.Skip(known.Count - LevelBars).ToList();
            if (last[0].OpenTime == last[^1].OpenTime.AddMinutes(-5 * (LevelBars - 1)))
            {
                decimal hi = last.Max(x => x.High), lo = last.Min(x => x.Low);
                if (_long is null && c.Close > hi && _lastLongLevel != hi) { _long = (hi, 0); _lastLongLevel = hi; }
                if (_short is null && c.Close < lo && _lastShortLevel != lo) { _short = (lo, 0); _lastShortLevel = lo; }
            }
        }
        return null;
    }
}

/// <summary>Idee C – Trend-Pullback: 5m-EMA(9) gibt die Richtung (Schluss jenseits EMA und EMA steigt/fällt gegenüber vor 3 Kerzen);
/// ≥ 2 1m-Gegenkerzen (Schluss unter/über Vorkerzen-Schluss), Bestätigung = 1m-Schluss über Hoch (unter Tief) der Vorkerze.</summary>
public sealed class TrendPullbackCandleStrategy : SessionCandleSetupStrategy
{
    public const int EmaPeriod = 9, SlopeBars = 3, MinPullbackBars = 2;
    public TrendPullbackCandleStrategy(TradingSessionSchedule schedule, decimal rMultiple) : base(schedule, rMultiple, timeStopMinutes: 60) { }
    public override string Name => $"C Trend-Pullback (Kerzen) {RewardMultiple:0.#}R";

    private readonly List<decimal> _ema = new();
    private int _trend;                 // +1 auf, −1 ab, 0 keiner (Stand: letzte geschlossene 5m-Kerze)
    private int _pullback;              // Anzahl Gegenkerzen in Folge
    private decimal _pbExtreme;

    protected override void ResetSession() { _ema.Clear(); _trend = 0; _pullback = 0; _pbExtreme = 0; }

    protected override void OnFiveMinuteClosed(FiveMinuteBar bar)
    {
        int n = FiveMinuteBars.Count;
        if (n < EmaPeriod) { _trend = 0; return; }
        if (_ema.Count == 0) _ema.Add(FiveMinuteBars.Take(EmaPeriod).Average(x => x.Close));
        else { decimal k = 2m / (EmaPeriod + 1); _ema.Add(bar.Close * k + _ema[^1] * (1 - k)); }
        int prev = _trend;
        _trend = _ema.Count > SlopeBars
            ? (bar.Close > _ema[^1] && _ema[^1] > _ema[^(SlopeBars + 1)] ? 1 : bar.Close < _ema[^1] && _ema[^1] < _ema[^(SlopeBars + 1)] ? -1 : 0)
            : 0;
        if (_trend != prev) _pullback = 0;
    }

    protected override CandleSetup? Detect(Candle c, bool entriesAllowed)
    {
        var pb = PreviousBar;
        if (_trend == 0 || pb is null) { _pullback = 0; return null; }
        bool up = _trend > 0;
        if (_pullback >= MinPullbackBars && (up ? c.Close > pb.High : c.Close < pb.Low))
        {
            decimal ext = up ? Math.Min(_pbExtreme, c.Low) : Math.Max(_pbExtreme, c.High);
            int n = _pullback; _pullback = 0;
            if (!entriesAllowed) return null;
            return up
                ? new(SignalDirection.Long, ext - TickSize, $"C Long: 5m-Aufwärtstrend (EMA9 {_ema[^1]:0.##}), {n} 1m-Gegenkerzen, 1m {c.OpenTime:HH:mm} schließt {c.Close} > Vorkerzen-Hoch {pb.High}")
                : new(SignalDirection.Short, ext + TickSize, $"C Short: 5m-Abwärtstrend (EMA9 {_ema[^1]:0.##}), {n} 1m-Gegenkerzen, 1m {c.OpenTime:HH:mm} schließt {c.Close} < Vorkerzen-Tief {pb.Low}");
        }
        bool counter = up ? c.Close < pb.Close : c.Close > pb.Close;
        if (counter)
        {
            _pbExtreme = _pullback == 0 ? (up ? c.Low : c.High) : (up ? Math.Min(_pbExtreme, c.Low) : Math.Max(_pbExtreme, c.High));
            _pullback++;
        }
        else if (_pullback > 0) _pbExtreme = up ? Math.Min(_pbExtreme, c.Low) : Math.Max(_pbExtreme, c.High);
        return null;
    }
}
