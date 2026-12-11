using TradingBot.Application.Sessions;
using TradingBot.Core.Interfaces;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.Application.MarketState.Setups;

/// <summary>Vorfall des Paper-Gates (Datenlücke, Session-Close, unterdrückter Einstieg) – mit Marktzeit und Ereignis.</summary>
public sealed record PaperIncident(DateTimeOffset Time, long Event, string Kind, string Text);

/// <summary>
/// Sessionregel für den Paper-Modus auf einem DURCHGEHENDEN Tradestrom (auch Vorlauf und Sessionpause fließen in die Charts).
/// Erzeugt ausschließlich <see cref="TradeSignal"/>s – Fills, Kosten, Position und PnL bleiben bei der bestehenden Engine (simulierter
/// Execution-Adapter, kein Broker). Regeln (nur Marktzeit der Ticks, kein Wanduhr-Bezug → Live-Lauf und Wiederholung sind identisch):
/// <list type="bullet">
/// <item>Datenlücke (&gt; 60 s ohne Trade, <see cref="DataGaps.SplitAfterSeconds"/>) oder erster Trade: neues Datensegment über
/// <see cref="MultiTimeframeHost.OnSessionStart"/> – Bars, 4RxV-Ketten, Kandidaten und Filter-Vorgeschichte beginnen neu.</item>
/// <item>Sessionfenster aus dem Sessionplan (London 08:00–11:00 Europe/London, New York 09:30–12:00 America/New_York): die 4RxV-Sicht zeigt die
/// Kette der aktuellen bzw. nächsten Session (London Scale 2, New York Scale 4) – Wechsel ohne Zurücksetzen.</item>
/// <item>Einstiege nur in der Phase „offen“ (Sessionbeginn bis Close-Out) und erst ab dem Paper-Start; Ausbruch UND Trigger müssen darin liegen.</item>
/// <item>Ab Close-Out bzw. außerhalb der Session: offene Position erhält EIN Flat-Signal (Fill am nächsten Trade über das Fillmodell).</item>
/// <item>Datenlücke bei offener Position: Glattstellung am ersten Trade nach der Lücke (vorher gibt es keinen ausführbaren Kurs) – als Vorfall vermerkt.</item>
/// </list>
/// </summary>
public sealed class PaperSessionGate : IStrategy, IPositionManagerAware
{
    public const string SessionCloseStrategyName = "SessionClose";
    private readonly MultiTimeframeHost _host;
    private readonly IGatedSetupStrategy _strat;
    private readonly TradingSessionSchedule _schedule;
    private readonly DateTimeOffset _entriesFrom;
    private readonly double _gapSeconds;
    private IPositionManager? _positions;
    private MarketTick? _last;
    private int _segments;
    private string? _windowId = "";
    private bool _flattenSent, _flattenAfterGap;
    private readonly List<PaperIncident> _incidents = new();

    public PaperSessionGate(MultiTimeframeHost host, IGatedSetupStrategy strategy, TradingSessionSchedule schedule, DateTimeOffset entriesFromUtc,
        double gapSeconds = DataGaps.SplitAfterSeconds)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _strat = strategy ?? throw new ArgumentNullException(nameof(strategy));
        _schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
        _entriesFrom = entriesFromUtc;
        _gapSeconds = gapSeconds;
    }

    public string Name => _host.Name;
    public StrategyDataRequirements DataRequirements => ((IStrategy)_host).DataRequirements;
    public MultiTimeframeHost Host => _host;
    /// <summary>Paper live (Status/Journal): nur mit „Gescheiterter Ausbruch“ verdrahtet.</summary>
    public SetupBacktestStrategy Strategy => _strat as SetupBacktestStrategy ?? throw new InvalidOperationException("Paper-Status nur für „Gescheiterter Ausbruch“.");
    public IGatedSetupStrategy Gated => _strat;
    public IPositionManager? Positions => _positions;
    public DateTimeOffset EntriesFrom => _entriesFrom;
    /// <summary>Sessionregel am letzten Tick (Phase, aktuelles/nächstes Fenster).</summary>
    public SessionRuleState? RuleState { get; private set; }
    /// <summary>Aktuelles bzw. nächstes Sessionfenster am letzten Tick.</summary>
    public PlannedSessionWindow? Window { get; private set; }
    public int DataSegments => _segments;
    public DateTimeOffset? LastTickUtc => _last?.Timestamp;
    public MarketTick? LastTick => _last;
    public IReadOnlyList<PaperIncident> Incidents => _incidents;
    public int EntrySignalsSuppressed { get; private set; }
    private long _stopAtTicks = long.MaxValue;
    /// <summary>Paper stoppen (Marktzeit des zuletzt verarbeiteten Trades): für jeden SPÄTEREN Trade keine Einstiege mehr und eine offene Position
    /// wird glattgestellt. Marktzeitbasiert, damit die Wiederholung über die mitgeschriebenen Trades dieselbe Entscheidung trifft.</summary>
    public DateTimeOffset? StopAtUtc
    {
        get { long v = Interlocked.Read(ref _stopAtTicks); return v == long.MaxValue ? null : new DateTimeOffset(v, TimeSpan.Zero); }
        set => Interlocked.Exchange(ref _stopAtTicks, value?.UtcTicks ?? long.MaxValue);
    }

    public void Initialize(StrategyExecutionContext context) => ((IStrategy)_host).Initialize(context);

    public void UsePositionManager(IPositionManager positions)
    {
        _positions = positions;
        _host.UsePositionManager(positions);
    }

    public TradeSignal? OnTick(MarketTick tick)
    {
        var t = tick.Timestamp;
        var st = _schedule.StateAt(t);
        RuleState = st;
        bool stopped = t.UtcTicks > Interlocked.Read(ref _stopAtTicks);
        var w = st.Current ?? st.Next;

        // 1. Datensegment: erster Trade oder Lücke > 60 s → alles beginnt neu (keine Bar und kein Kandidat über die Lücke).
        bool gap = _last is not null && (t - _last.Timestamp).TotalSeconds > _gapSeconds;
        if (_last is null || gap)
        {
            _segments++;
            if (gap)
            {
                _incidents.Add(new PaperIncident(t, _host.EventCount + 1, "Datenlücke",
                    FormattableString.Invariant($"Datenlücke {(t - _last!.Timestamp).TotalSeconds:0} s ({_last.Timestamp:HH:mm:ss} → {t:HH:mm:ss} UTC): neues Datensegment, Charts/Kandidaten/Filter beginnen neu.")));
                if (OpenPosition(tick.Symbol) is not null) _flattenAfterGap = true;
            }
            _host.OnSessionStart(new SessionSegment($"paper:{_segments}", w?.Key ?? "Pause", w?.Label ?? "außerhalb der Sessions",
                DateOnly.FromDateTime(t.UtcDateTime), t, DateTimeOffset.MaxValue, DateTimeOffset.MaxValue));
        }

        // 2. Sessionfenster (aktuell oder nächstes): 4RxV-Scale der Session, Einstiegsfenster der Strategie.
        if (w?.Id != _windowId)
        {
            _windowId = w?.Id;
            Window = w;
            if (w is not null)
            {
                _host.SwitchSession(w.Key, w.Label);
                _strat.EntriesFromUtc = w.StartUtc > _entriesFrom ? w.StartUtc : _entriesFrom;
                _strat.EntriesToUtc = w.CloseOutUtc;
            }
            else { _strat.EntriesFromUtc = DateTimeOffset.MaxValue; _strat.EntriesToUtc = DateTimeOffset.MaxValue; }
        }
        _last = tick;

        var pos = OpenPosition(tick.Symbol);
        if (pos is null) { _flattenSent = false; _flattenAfterGap = false; }

        // 3. Innere Strategie sieht JEDEN Tick (Charts/Indikatoren bleiben konsistent).
        var sig = _host.OnTick(tick);
        TradeSignal? result = sig;
        bool entryAllowed = st.Phase == SessionPhase.Open && t >= _entriesFrom && !stopped;
        if (sig is not null && sig.Direction != SignalDirection.Flat && !entryAllowed)
        {
            EntrySignalsSuppressed++;
            string why = stopped ? "nach „Paper stoppen“" : t < _entriesFrom ? "vor dem Paper-Start (Vorlauf)" : st.Phase == SessionPhase.CloseOut ? "nach der Close-Out-Grenze" : "außerhalb der Session";
            _incidents.Add(new PaperIncident(t, _host.EventCount, "Einstieg unterdrückt", $"Signal {sig.Direction} {why} – kein Einstieg."));
            result = null;
        }
        // Signal gesetzt, aber nicht an die Engine weitergegeben (Sessionregel oder Datensperre des Hosts) → wartender Einstieg verfällt,
        // sonst würde „Position offen“ alle späteren Kandidaten sperren.
        if (result is null && pos is null && _strat.PendingSignalEvent == _host.EventCount)
            _strat.CancelPending(_host.Traces.LastOrDefault(x => x.EventIndex == _host.EventCount)?.Summary is { } hs && hs.StartsWith("Einstieg gesperrt", StringComparison.Ordinal)
                ? hs : "Einstieg unterdrückt: " + (stopped ? "nach „Paper stoppen“" : t < _entriesFrom ? "vor dem Paper-Start (Vorlauf)" : "außerhalb der Session bzw. nach Close-Out"));

        // 4. Glattstellen: Close-Out/außerhalb der Session oder nach einer Datenlücke – genau ein Flat-Signal.
        if (pos is not null && !_flattenSent && (st.Phase != SessionPhase.Open || _flattenAfterGap || stopped))
        {
            _flattenSent = true;
            string why = stopped ? "Paper gestoppt: offene Position wird am nächsten Trade glattgestellt" : _flattenAfterGap ? "Datenlücke bei offener Position: Glattstellung am ersten Trade danach" : "Session-Close-Regel: Close-Out-Grenze erreicht";
            _incidents.Add(new PaperIncident(t, _host.EventCount, stopped ? "Paper gestoppt" : _flattenAfterGap ? "Glattstellung nach Lücke" : "Session-Close", why));
            return new TradeSignal
            {
                StrategyName = SessionCloseStrategyName, Symbol = tick.Symbol, Direction = SignalDirection.Flat, Timestamp = t,
                ReferencePrice = tick.Price, SuggestedQuantity = pos.Quantity, Reason = why
            };
        }
        return result;
    }

    public TradeSignal? OnCandle(Candle candle) => null;
    public TradeSignal? OnOrderFlowBar(OrderFlowBar bar) => null;
    public void Reset() => _host.Reset();

    private Position? OpenPosition(string symbol)
    {
        var p = _positions?.GetPosition(symbol);
        return p is null || p.Quantity == 0 || p.Side == PositionSide.Flat ? null : p;
    }
}
