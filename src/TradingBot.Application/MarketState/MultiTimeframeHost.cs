using TradingBot.Application.MarketState.Parity;
using TradingBot.Application.Sessions;
using TradingBot.Core.Interfaces;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.Application.MarketState;

/// <summary>Eine Sicht zum Auswertungszeitpunkt (Bars nur bis einschließlich des aktuellen Ereignisses).</summary>
public sealed class MarketView
{
    private readonly Func<BarBuilder> _get;
    internal MarketView(BarBuilder b) => _get = () => b;
    /// <summary>Sicht, deren Builder je Ereignis gewählt wird (4RxV: Scale je Session).</summary>
    internal MarketView(Func<BarBuilder> get) => _get = get;
    private BarBuilder _b => _get();
    public string Name => _b.View;
    /// <summary>Nur 4RxV: Range-XV-Kette dieser Sicht (Scale, Raster, Einschwingen), sonst null.</summary>
    public RangeXvBarBuilder? Range => _b as RangeXvBarBuilder;
    /// <summary>Preisraster der Sicht (Instrument-Tick × Scale); 0 = Rohpreis. Angezeigte Werte liegen auf diesem Raster.</summary>
    public decimal Grid => _b switch { TimeBarBuilder t => t.Grid, RangeXvBarBuilder r => r.Grid, _ => 0m };
    /// <summary>Preis eines Rohtrades, wie diese Sicht ihn anzeigt (abgerundet auf das Raster).</summary>
    public decimal Displayed(decimal raw) => Grid > 0 ? Math.Floor(raw / Grid) * Grid : raw;
    /// <summary>Offene Bar (bisherige Werte, NIE endgültig).</summary>
    public FlowBar? Current => _b.Current;
    /// <summary>Zuletzt geschlossene Bar (endgültige Werte).</summary>
    public FlowBar? LastClosed => _b.LastClosed;
    public bool ClosedOnThisEvent => _b.ClosedOnLastEvent;
    public int ClosedCount => _b.ClosedCount;
    public IReadOnlyList<FlowBar> Bars => _b.All;
    internal BarBuilder Builder => _b;
    internal ChartParityTracker? Parity { get; init; }
    /// <summary>ATAS-Paritätswerte dieser Sicht am Entscheidungspunkt (nur wenn der Host mit Paritätsverfolgung läuft), sonst null.</summary>
    public IReadOnlyDictionary<string, ParityValue>? ParityValues() => Parity?.Values(_b);
}

/// <summary>Konsistenter Zustand aller drei Sichten nach Ereignis <see cref="EventIndex"/>.</summary>
public sealed class MarketSnapshot
{
    private readonly Func<ContextValues> _ctx;
    private ContextValues? _cached;
    internal MarketSnapshot(long ev, DateTimeOffset t, decimal price, string session, MarketView m5, MarketView m1, MarketView r4, Func<ContextValues> ctx,
        PositionSide position, decimal? positionAvgPrice = null)
    { EventIndex = ev; MarketTime = t; Price = price; Session = session; M5 = m5; M1 = m1; R4 = r4; _ctx = ctx; Position = position; PositionAvgPrice = positionAvgPrice; }
    public long EventIndex { get; }
    public DateTimeOffset MarketTime { get; }
    public decimal Price { get; }
    public string Session { get; }
    public MarketView M5 { get; }
    public MarketView M1 { get; }
    public MarketView R4 { get; }
    public PositionSide Position { get; }
    /// <summary>Durchschnittlicher tatsächlicher Einstiegspreis der offenen Position (null = flat).</summary>
    public decimal? PositionAvgPrice { get; }
    public ContextValues Context => _cached ??= _ctx();
}

/// <summary>
/// Ab wann eine Session verlässlich auswertbar ist (je Datensegment, d. h. nach jeder Datenlücke neu):
/// 4RxV-Kette eingeschwungen und erste danach vollständig gebildete 4RxV-Kerze geschlossen; erste 1m-/5m-Kerze, die nicht vor dem
/// Datenbeginn angefangen hat, geschlossen. Vorher sperrt der Host simulierte Einstiege.
/// </summary>
public sealed class SegmentReadiness
{
    public string Session { get; set; } = "";
    public DateTimeOffset SegmentStart { get; set; }
    public int RangeScale { get; set; }
    public long? FirstEvent { get; set; }
    public DateTimeOffset? FirstTick { get; set; }
    public long? RangeSettledEvent { get; set; }
    public DateTimeOffset? RangeSettledAt { get; set; }
    public DateTimeOffset? FirstCompleteRangeClose { get; set; }
    public DateTimeOffset? FirstCompleteM1Close { get; set; }
    public DateTimeOffset? FirstCompleteM5Close { get; set; }
    public long? FirstReadyEvent { get; set; }
    public DateTimeOffset? FirstReadyAt { get; set; }
    public int BlockedSignals { get; set; }
    public string? FirstBlockReason { get; set; }
    public long Events { get; set; }
    public DateTimeOffset? LastTick { get; set; }
}

/// <summary>Eine tatsächlich geprüfte Regel: Istwert, Sollwert, Ergebnis (erfüllt | verletzt | nicht_pruefbar).</summary>
public sealed record RuleCheck(string Rule, string Role, string View, string BarStatus, string Actual, string Expected, string Result);

public static class RuleResult { public const string Met = "erfüllt", Violated = "verletzt", NotTestable = "nicht_pruefbar"; }

/// <summary>Ergebnis einer Strategieauswertung. Signal = null mit Trigger erfüllt = abgelehnter Kandidat (Beinahe-Einstieg).</summary>
public sealed record StrategyEvaluation(SignalDirection? Signal, string Kind, IReadOnlyList<RuleCheck> Checks, string Summary,
    IReadOnlyList<string> ContextUsed);

/// <summary>Optional für Strategien/Beobachter: Beginn eines Datensegments. afterData = vorher gab es schon Daten → Lücke.</summary>
public interface ISegmentAwareStrategy
{
    void OnSegmentStart(string sessionKey, DateTimeOffset start, bool afterData);
}

public interface IMultiTimeframeStrategy
{
    string Name { get; }
    string Version { get; }
    IReadOnlyDictionary<string, string> Parameters { get; }
    /// <summary>Datenbedarf, der vor dem Start geprüft wird (z. B. „aggressor“, „dom_historisch“).</summary>
    IReadOnlyList<string> Requires { get; }
    /// <summary>Nach JEDEM Ereignis aufgerufen; null = keine Auswertung an diesem Ereignis.</summary>
    StrategyEvaluation? Evaluate(MarketSnapshot s);
    void Reset();
}

/// <summary>Entscheidungsspur – gespeichert im Moment der Entscheidung (nicht beim Öffnen des Berichts).</summary>
public sealed record DecisionTrace(
    int Id, string Kind, long EventIndex, DateTimeOffset MarketTime, decimal Price, string Session, string? Direction, Guid? SignalId,
    string Strategy, string StrategyVersion, IReadOnlyDictionary<string, string> Parameters,
    BarSnapshot? M5Open, BarSnapshot? M5Closed, BarSnapshot? M1Open, BarSnapshot? M1Closed, BarSnapshot? R4Open, BarSnapshot? R4Closed,
    ContextValues Context, IReadOnlyList<RuleCheck> Checks, string Summary, IReadOnlyList<string> ContextUsed, string Position);

/// <summary>Positionswechsel, wie er beim Ereignis beobachtet wurde (Fills laufen in der Engine VOR der Strategie).</summary>
public sealed record PositionTransition(long EventIndex, DateTimeOffset MarketTime, string From, string To, decimal AvgPrice, decimal TickPrice);

/// <summary>
/// Hängt die 5-Minuten-, 1-Minuten- und RangeXV-Sicht samt Sessionkontext an den BESTEHENDEN Tick-Pfad (BacktestEngine →
/// RiskManager → OrderManager → PositionManager). Ist selbst ein normales <see cref="IStrategy"/> – keine zweite Engine.
/// Alle Sichten werden bei jedem Ereignis fortgeschrieben, auch ohne Browser.
/// </summary>
public sealed class MultiTimeframeHost : IStrategy, IPositionManagerAware, ISessionAware
{
    private readonly IMultiTimeframeStrategy _s;
    private readonly TimeBarBuilder _m5;
    private readonly TimeBarBuilder _m1;
    private DateTimeOffset? _segmentStart;
    private readonly List<SegmentReadiness> _readiness = new();
    private readonly SortedDictionary<int, RangeXvBarBuilder> _ranges = new();
    private readonly Func<string, int> _rangeScaleOf;
    private string _sessionKey = "";
    private RangeXvBarBuilder _r4 => _ranges[_rangeScaleOf(_sessionKey)];
    private readonly SessionContext _ctx;
    private readonly ParityHub? _parity;
    private readonly MarketView _v5, _v1, _vr;
    private readonly Func<DateTimeOffset, string> _sessionOf;
    private readonly int _maxRejected;
    private IPositionManager? _positions;
    private long _ev;
    private string _session = "";
    private string _lastPos = "Flat";
    private MarketTick? _last;
    private readonly List<DecisionTrace> _traces = new();
    private readonly List<PositionTransition> _transitions = new();
    private int _rejected;

    /// <summary>Optional: wird nach jedem Ereignis aufgerufen (Rewind-Aufzeichnung). Darf den Zustand nur lesen.</summary>
    public Action<MarketSnapshot, MarketTick>? AfterEvent { get; set; }

    /// <param name="rangeScaleBySession">4RxV-Scale je Session-Schlüssel (z. B. London → 2, NewYork → 4). Alle Scales laufen als eigene
    /// Ketten über JEDES Ereignis (wie ATAS den Chart beim Umschalten über die ganze Historie neu rechnet); die Sicht zeigt die Kette
    /// der aktuellen Session.</param>
    /// <param name="defaultRangeScale">Scale für Sessions ohne Eintrag.</param>
    public MultiTimeframeHost(IMultiTimeframeStrategy strategy, decimal tickSize, int rangePeriod = 4, Func<DateTimeOffset, string>? sessionOf = null,
        SessionContext? context = null, int maxRejectedTraces = 200, ParityHub? parity = null,
        IReadOnlyDictionary<string, int>? rangeScaleBySession = null, int defaultRangeScale = 1,
        int m1Scale = 0, int m5Scale = 0)
    {
        _s = strategy ?? throw new ArgumentNullException(nameof(strategy));
        // Kontextcharts: Preisraster wie der ATAS-Chart (Scale), 0 = Rohpreis. Volumen/Delta sind davon unabhängig.
        _m5 = new TimeBarBuilder(m5Scale > 0 ? $"5m · Scale {m5Scale}" : "5m", TimeSpan.FromMinutes(5), m5Scale > 0 ? tickSize * m5Scale : 0);
        _m1 = new TimeBarBuilder(m1Scale > 0 ? $"1m · Scale {m1Scale}" : "1m", TimeSpan.FromMinutes(1), m1Scale > 0 ? tickSize * m1Scale : 0);
        var map = new Dictionary<string, int>(rangeScaleBySession ?? new Dictionary<string, int>(), StringComparer.OrdinalIgnoreCase);
        foreach (var sc in map.Values.Append(defaultRangeScale).Distinct())
            _ranges[sc] = new RangeXvBarBuilder(sc == 1 && map.Count == 0 ? $"rangeXV {rangePeriod}" : $"rangeXV {rangePeriod} · Scale {sc}", rangePeriod, tickSize, sc);
        _rangeScaleOf = key => map.TryGetValue(key, out var sc) ? sc : defaultRangeScale;
        _ctx = context ?? new SessionContext(tickSize);
        _parity = parity;
        _v5 = new MarketView(_m5) { Parity = parity?.M5 }; _v1 = new MarketView(_m1) { Parity = parity?.M1 }; _vr = new MarketView(() => _r4) { Parity = parity?.R4 };
        _sessionOf = sessionOf ?? (_ => "Session");
        _maxRejected = maxRejectedTraces;
    }

    public string Name => _s.Name;
    /// <summary>Die ausgewertete Strategie (z. B. für Beobachter, die ihre Aufzeichnung selbst führen).</summary>
    public IMultiTimeframeStrategy Strategy => _s;
    public ParityHub? Parity => _parity;
    public IReadOnlyList<DecisionTrace> Traces => _traces;
    public IReadOnlyList<PositionTransition> Transitions => _transitions;
    public long EventCount => _ev;
    public string RangeSemantics => RangeXvBarBuilder.SemanticsNote;
    public IReadOnlyList<FlowBar> Bars5 => _m5.All;
    public IReadOnlyList<FlowBar> Bars1 => _m1.All;
    public IReadOnlyList<FlowBar> BarsR => _r4.All;
    public decimal Bars1Grid => _m1.Grid;
    public decimal Bars5Grid => _m5.Grid;
    /// <summary>Range-XV-Kette einer Scale (alle laufen parallel), null wenn nicht konfiguriert.</summary>
    public RangeXvBarBuilder? RangeChain(int scale) => _ranges.GetValueOrDefault(scale);
    public IReadOnlyCollection<int> RangeScales => _ranges.Keys;
    /// <summary>Start C: die 4RxV-Kette einer Scale einmal mit dem vollständigen ATAS-Zustand (Vorkerze + offene Kerze) fortsetzen. Aufruf erst,
    /// wenn die Übergabe eindeutig ist; das nächste <see cref="OnTick"/> muss der erste Rohtrade NACH dem Zwischenstand sein.</summary>
    public void ResumeRange(int scale, decimal previousOpen, int previousDirection, RangeBarSeed seed)
    {
        var r = _ranges.GetValueOrDefault(scale) ?? throw new ArgumentException($"Keine 4RxV-Kette mit Scale {scale} konfiguriert.");
        r.ResumeInBar(previousOpen, previousDirection, seed, _ev + 1);
    }

    private (int Scale, decimal PrevOpen, int PrevDir, RangeBarSeed Seed, long AtEvent, long UsableFrom)? _pendingResume;
    /// <summary>Start C im laufenden Lauf: unmittelbar VOR Ereignis <paramref name="atEvent"/> (erster Rohtrade nach dem ATAS-Zwischenstand)
    /// wird die Kette übernommen; verwendbar erst ab <paramref name="usableFromEvent"/>.</summary>
    public void ScheduleRangeResume(int scale, decimal previousOpen, int previousDirection, RangeBarSeed seed, long atEvent, long usableFromEvent)
    {
        if (!_ranges.ContainsKey(scale)) throw new ArgumentException($"Keine 4RxV-Kette mit Scale {scale} konfiguriert.");
        _pendingResume = (scale, previousOpen, previousDirection, seed, atEvent, usableFromEvent);
    }
    /// <summary>Ergebnis der geplanten Übernahme (null = nicht geplant/noch nicht erreicht).</summary>
    public string? RangeResumeNote { get; private set; }
    /// <summary>Scale der 4RxV-Sicht für eine Session.</summary>
    public int RangeScaleOf(string sessionKey) => _rangeScaleOf(sessionKey);
    public ContextValues CurrentContext() => _ctx.Values();
    /// <summary>Bereitschaft je Datensegment (Session).</summary>
    public IReadOnlyList<SegmentReadiness> Readiness => _readiness;
    public int BlockedSignals => _readiness.Sum(r => r.BlockedSignals);

    public void UsePositionManager(IPositionManager positions) => _positions = positions;

    public int OnSessionStart(SessionSegment segment)
    {
        // Keine Bar spannt über die Pause: offene Bars werden mit dem ersten Ereignis der neuen Session als geschlossen bekannt.
        if (_last is not null)
        {
            _m5.CloseOpenBar(_ev + 1, segment.StartUtc); _m1.CloseOpenBar(_ev + 1, segment.StartUtc);
            // Range-XV: Datenlücke → jede Kette startet neu und muss wieder einschwingen (ATAS hat die Trades dazwischen gesehen).
            foreach (var r in _ranges.Values) r.CloseOpenBar(_ev + 1, segment.StartUtc);
        }
        _ctx.Reset(segment.StartUtc);
        _session = segment.Label;
        _sessionKey = segment.SessionKey;
        _segmentStart = segment.StartUtc;
        (_s as ISegmentAwareStrategy)?.OnSegmentStart(segment.SessionKey, segment.StartUtc, _last is not null);
        _readiness.Add(new SegmentReadiness { Session = segment.SessionKey, SegmentStart = segment.StartUtc, RangeScale = _rangeScaleOf(segment.SessionKey) });
        return 0;
    }

    /// <summary>Paper (durchgehender Strom): Sessionwechsel OHNE Datenlücke – nur die angezeigte 4RxV-Kette (Scale der Session) und das Sessionlabel
    /// wechseln. Bars, Ketten, Kandidaten und Filter-Vorgeschichte laufen weiter (alle Scales laufen ohnehin über jedes Ereignis, wie ATAS beim Umschalten).</summary>
    public void SwitchSession(string sessionKey, string label)
    {
        if (_sessionKey == sessionKey && _session == label) return;
        _sessionKey = sessionKey; _session = label;
        if (_readiness.Count > 0) _readiness[^1].RangeScale = _rangeScaleOf(sessionKey);
    }

    /// <summary>Aktueller Session-Schlüssel (bestimmt die 4RxV-Scale).</summary>
    public string SessionKey => _sessionKey;
    /// <summary>Beginn des aktuellen Datensegments (nach einer Datenlücke neu).</summary>
    public DateTimeOffset? SegmentStart => _segmentStart;
    /// <summary>Was am letzten Ereignis noch nicht belegt war (leer = Einstiege datenseitig möglich).</summary>
    public IReadOnlyList<string> CurrentGaps { get; private set; } = Array.Empty<string>();

    public TradeSignal? OnTick(MarketTick tick)
    {
        _ev++;
        if (_last is null && _session.Length == 0) { _session = _sessionOf(tick.Timestamp); _ctx.Reset(tick.Timestamp); }
        if (_readiness.Count == 0)
        {
            _segmentStart = tick.Timestamp;
            _readiness.Add(new SegmentReadiness { Session = _sessionKey.Length > 0 ? _sessionKey : _session, SegmentStart = tick.Timestamp, RangeScale = _rangeScaleOf(_sessionKey) });
        }
        var rd = _readiness[^1];
        rd.FirstEvent ??= _ev; rd.FirstTick ??= tick.Timestamp; rd.Events++; rd.LastTick = tick.Timestamp;
        // Position nach den Fills dieses Ereignisses (die Engine füllt offene Orders VOR der Strategie).
        var pos = _positions?.GetPosition(tick.Symbol);
        string posText = pos is null || pos.Quantity == 0 || pos.Side == PositionSide.Flat ? "Flat" : $"{pos.Side} {pos.Quantity}";
        if (posText != _lastPos)
        {
            _transitions.Add(new PositionTransition(_ev, tick.Timestamp, _lastPos, posText, pos?.AverageEntryPrice ?? 0, tick.Price));
            _lastPos = posText;
        }
        // 1. Barabschlüsse erkennen + 2. Ereignis anwenden (alle drei Sichten, immer).
        _m5.OnEvent(_ev, tick);
        if (_m5.ClosedOnLastEvent) _ctx.OnBarClosed(_m5.All, _m5.LastClosed!);
        _m1.OnEvent(_ev, tick);
        if (_pendingResume is { } pr && pr.AtEvent == _ev)
        {
            var rc = _ranges[pr.Scale];
            if (rc.Settled) RangeResumeNote = $"Start C nicht nötig: Kette Scale {pr.Scale} war bei Ereignis {_ev} schon eingeschwungen.";
            else { rc.ResumeInBar(pr.PrevOpen, pr.PrevDir, pr.Seed, _ev, pr.UsableFrom); RangeResumeNote = $"Start C: Kette Scale {pr.Scale} vor Ereignis {_ev} aus {pr.Seed.Source} übernommen, verwendbar ab Ereignis {pr.UsableFrom}."; }
            _pendingResume = null;
        }
        foreach (var r in _ranges.Values) r.OnEvent(_ev, tick);
        _ctx.OnEvent(tick);
        if (_parity is not null) { _parity.M5.OnEvent(_m5, _ev, tick); _parity.M1.OnEvent(_m1, _ev, tick); _parity.R4.OnEvent(_r4, _ev, tick); }
        _last = tick;
        var gaps = UpdateReadiness(rd, tick);
        CurrentGaps = gaps;

        // 3. Strategie wertet den Zustand NACH diesem Ereignis aus.
        var snap = new MarketSnapshot(_ev, tick.Timestamp, tick.Price, _session, _v5, _v1, _vr, _ctx.Values,
            pos?.Side is { } sd && pos.Quantity != 0 ? sd : PositionSide.Flat, pos is { Quantity: not 0 } ? pos.AverageEntryPrice : null);
        var eval = _s.Evaluate(snap);
        TradeSignal? signal = null;
        // Nur Einstiege sperren – ein Ausstieg (Flat) darf nie an fehlender Datenbasis hängen bleiben.
        if (eval is { Signal: SignalDirection.Long or SignalDirection.Short } && gaps.Count > 0)
        {
            // Einstieg gesperrt: ein benötigter Wert ist an diesem Tick nicht belegt (kein stiller Ersatz).
            rd.BlockedSignals++; rd.FirstBlockReason ??= string.Join("; ", gaps);
            eval = eval with
            {
                Signal = null, Kind = "gesperrt_unbelegt",
                Checks = eval.Checks.Concat(gaps.Select(g => new RuleCheck("Datenbasis belegt", "Sperre", "", "", g, "belegt", RuleResult.Violated))).ToList(),
                Summary = "Einstieg gesperrt – " + string.Join("; ", gaps)
            };
        }
        if (eval is not null)
        {
            if (eval.Signal is { } dir)
                signal = new TradeSignal
                {
                    StrategyName = _s.Name, Symbol = tick.Symbol, Direction = dir, Timestamp = tick.Timestamp, ReferencePrice = tick.Price,
                    SuggestedQuantity = 1, Reason = eval.Summary
                };
            bool keep = eval.Signal is not null || (_rejected < _maxRejected && eval.Kind is "kandidat_abgelehnt" or "gesperrt_unbelegt");
            if (keep)
            {
                if (eval.Signal is null) _rejected++;
                _traces.Add(new DecisionTrace(_traces.Count, eval.Kind, _ev, tick.Timestamp, tick.Price, _session, eval.Signal?.ToString(), signal?.SignalId,
                    _s.Name, _s.Version, _s.Parameters, _m5.Current?.Snapshot(), _m5.LastClosed?.Snapshot(), _m1.Current?.Snapshot(), _m1.LastClosed?.Snapshot(),
                    _r4.Current?.Snapshot(), _r4.LastClosed?.Snapshot(), snap.Context, eval.Checks, eval.Summary, eval.ContextUsed, posText));
            }
        }
        AfterEvent?.Invoke(snap, tick);
        return signal;
    }

    /// <summary>Was an diesem Tick noch nicht belegt ist (leer = alle Sichten verlässlich). Schreibt den ersten verlässlichen Tick fort.</summary>
    private List<string> UpdateReadiness(SegmentReadiness rd, MarketTick tick)
    {
        var gaps = new List<string>();
        var r = _r4; var seg = _segmentStart ?? tick.Timestamp;
        if (r.Settled && rd.RangeSettledEvent is null) { rd.RangeSettledEvent = r.SettledAtEvent ?? _ev; rd.RangeSettledAt = r.SettledAt ?? tick.Timestamp; }
        bool needR = _s.Requires.Contains("rangeXV");
        if (!r.Settled) gaps.Add($"4RxV-Kette (Scale {r.Scale}) noch nicht eingeschwungen ({r.OpenCandidates} Startzustände offen)");
        else if (r.LastClosed is not { } rc || rc.FirstEvent < (r.SettledAtEvent ?? 0)) gaps.Add($"noch keine vollständige 4RxV-Kerze seit dem Einschwingen (Scale {r.Scale})");
        else rd.FirstCompleteRangeClose ??= rc.ClosedAtTime;
        if (_m1.LastClosed is not { } m1 || m1.Start < seg) gaps.Add("noch keine vollständige 1m-Kerze seit Datenbeginn");
        else rd.FirstCompleteM1Close ??= m1.ClosedAtTime;
        if (_m5.LastClosed is not { } m5 || m5.Start < seg) gaps.Add("noch keine vollständige 5m-Kerze seit Datenbeginn");
        else rd.FirstCompleteM5Close ??= m5.ClosedAtTime;
        if (!needR) gaps.RemoveAll(g => g.StartsWith("4RxV", StringComparison.Ordinal) || g.Contains("4RxV-Kerze", StringComparison.Ordinal));
        if (gaps.Count == 0 && rd.FirstReadyEvent is null) { rd.FirstReadyEvent = _ev; rd.FirstReadyAt = tick.Timestamp; }
        return gaps;
    }

    public TradeSignal? OnCandle(Candle candle) => null;
    public TradeSignal? OnOrderFlowBar(OrderFlowBar bar) => null;
    public void Reset() => _s.Reset();
}
