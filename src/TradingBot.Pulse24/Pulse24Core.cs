namespace TradingBot.Pulse24;

/// <summary>Feste Parameter des Registers PULSE24-R1 §3. Nicht nach dem ersten Lauf ändern.</summary>
public sealed record Pulse24Parameters
{
    public double TickSize { get; init; } = 0.25;
    public int WarmupBars { get; init; } = 60;
    public int RelVolDays { get; init; } = 20;
    public int RelVolMinDays { get; init; } = 10;
    // S1
    public int S1Lookback { get; init; } = 30;
    public double S1RangeAtr { get; init; } = 1.5;
    public double S1Body { get; init; } = 0.6;
    public double S1RelVol { get; init; } = 2.0;
    // S2
    public int S2ExpiryBars { get; init; } = 20;
    public int S2EmaPeriod { get; init; } = 20;
    // S3
    public double S3DeltaMult { get; init; } = 2.5;
    public double S3MaxProgressAtr { get; init; } = 0.1;
    public int S3Window { get; init; } = 60;
    // S4
    public int S4SweepTicks { get; init; } = 2;
    // S5
    public double S5MoveAtr60 { get; init; } = 3.0;
    public double S5RelVol { get; init; } = 3.0;
    // S6
    public double S6ThetaAtr60 { get; init; } = 2.0;
    public int MinNativeTicks { get; init; } = 8;
}

/// <summary>
/// PULSE 24 Signal-Kern. Kausal: <see cref="OnBarClosed"/> nutzt nur Bars bis einschließlich des übergebenen Bars.
/// Deterministisch: gleiche Bar-Folge → gleiche Signale. Erzeugt nur <see cref="Pulse24Signal"/>, nie Orders.
/// Signale aus Bars vor <see cref="EmitFromUtc"/> werden unterdrückt (Status „historisch“): kein Handel historischer Signale nach einem Start.
/// </summary>
public sealed class Pulse24Core
{
    private readonly CmeEquityCalendar _cal;
    private readonly Pulse24Parameters _p;
    private readonly HashSet<Pulse24Family> _enabled;
    private readonly Dictionary<Pulse24Family, FamilyStatus> _status = new();

    // Rollende Größen
    private readonly Queue<double> _tr15 = new(), _tr60 = new();
    private double _tr15Sum, _tr60Sum;
    private readonly LinkedList<Bar1m> _last = new(); // letzte max(S1Lookback, S3Window)+1 Bars
    private readonly Queue<double> _absDelta = new();
    private double? _prevClose;
    private double? _ema;
    private int _barCount;

    // RelVol: je CT-Minute die Volumen der letzten Handelstage
    private readonly Dictionary<int, LinkedList<(DateOnly Day, double Vol)>> _volByMinute = new();

    // S2-Ereignis
    private (int Dir, double EventOpen, int BarsLeft, bool Touched)? _s2;

    // S4-Level
    private enum LevelKind { Asia, LondonEu, NyRth, PriorDay }
    private readonly Dictionary<LevelKind, (double High, double Low)> _levels = new();
    private readonly HashSet<(LevelKind, int)> _consumed = new();
    private LevelKind? _runKind; private double _runHigh, _runLow;
    private DateOnly _curDay; private double _dayHigh = double.MinValue, _dayLow = double.MaxValue;

    // S6-Zustand
    private int _dcMode; private double _dcHigh, _dcLow; private bool _dcInit;

    public DateTime? EmitFromUtc { get; set; }
    public IReadOnlyDictionary<Pulse24Family, FamilyStatus> Status => _status;
    public int BarsSeen => _barCount;

    public Pulse24Core(CmeEquityCalendar calendar, Pulse24Parameters? parameters = null, IEnumerable<Pulse24Family>? enabled = null)
    {
        _cal = calendar; _p = parameters ?? new Pulse24Parameters();
        _enabled = new HashSet<Pulse24Family>(enabled ?? Enum.GetValues<Pulse24Family>());
        foreach (var f in Enum.GetValues<Pulse24Family>()) _status[f] = new FamilyStatus(f, FamilyState.Warmup, "Vorgeschichte fehlt (Warm-up)");
    }

    public double Atr15 => _tr15.Count == 0 ? double.NaN : _tr15Sum / _tr15.Count;
    public double Atr60 => _tr60.Count == 0 ? double.NaN : _tr60Sum / _tr60.Count;

    /// <summary>Verarbeitet einen geschlossenen Bar und liefert die Signale dieses Bars (in fester Familienreihenfolge).</summary>
    public IReadOnlyList<Pulse24Signal> OnBarClosed(in Bar1m bar)
    {
        var signals = new List<Pulse24Signal>(2);
        var tick = _p.TickSize;
        var day = _cal.TradingDay(bar.StartUtc);
        var seg = _cal.Segment(bar.StartUtc);
        RollDay(day);

        // --- Größen aktualisieren (inkl. Bar t) ---
        var tr = _prevClose is null ? bar.Range : Math.Max(bar.High, _prevClose.Value) - Math.Min(bar.Low, _prevClose.Value);
        Push(_tr15, ref _tr15Sum, tr, 15); Push(_tr60, ref _tr60Sum, tr, 60);
        var k = 2.0 / (_p.S2EmaPeriod + 1);
        _ema = _ema is null ? bar.Close : _ema + k * (bar.Close - _ema.Value);
        _barCount++;
        var relVol = RelVol(bar, day);
        if (bar.Delta is { } dlt) { _absDelta.Enqueue(Math.Abs(dlt)); if (_absDelta.Count > _p.S3Window) _absDelta.Dequeue(); }

        // Vorherige Bars (ohne t) für Lookbacks
        double hiPrev = double.MinValue, loPrev = double.MaxValue; int nPrev = 0;
        foreach (var b in _last.Reverse().Take(_p.S1Lookback)) { hiPrev = Math.Max(hiPrev, b.High); loPrev = Math.Min(loPrev, b.Low); nPrev++; }
        var prevBar = _last.Last?.Value;

        var warm = _barCount >= _p.WarmupBars;
        var historical = EmitFromUtc is { } ef && bar.EndUtc <= ef;
        var atr15 = Atr15; var atr60 = Atr60;

        if (seg == MarketSegment.Closed)
        {
            foreach (var f in _enabled) _status[f] = new FamilyStatus(f, FamilyState.MarketClosed, "Markt geschlossen (CME-Kalender)");
        }
        else if (!warm)
        {
            foreach (var f in _enabled) _status[f] = new FamilyStatus(f, FamilyState.Warmup, $"Warm-up {_barCount}/{_p.WarmupBars} Bars");
        }
        else
        {
            // ---------- S1 / S2 gemeinsames Expansionsereignis ----------
            var body = Math.Abs(bar.Close - bar.Open);
            int expDir = 0;
            string relTxt = relVol is null ? "RelVol: zu wenige Vortage" : $"RelVol {relVol:0.00}";
            if (nPrev >= _p.S1Lookback && bar.Range > 0 && relVol is not null)
            {
                bool rangeOk = bar.Range >= _p.S1RangeAtr * atr15, bodyOk = body >= _p.S1Body * bar.Range, volOk = relVol >= _p.S1RelVol;
                if (rangeOk && bodyOk && volOk)
                {
                    if (bar.Close > hiPrev) expDir = 1;
                    else if (bar.Close < loPrev) expDir = -1;
                }
            }
            if (_enabled.Contains(Pulse24Family.S1MomentumExpansion))
            {
                if (relVol is null) Set(Pulse24Family.S1MomentumExpansion, FamilyState.InsufficientData, relTxt);
                else if (expDir != 0)
                    Emit(signals, historical, new Pulse24Signal(Pulse24Family.S1MomentumExpansion, expDir, bar.StartUtc, bar.Close, bar.High, bar.Low, atr15, null, null,
                        $"Ausbruch {(expDir > 0 ? "über 30-Bar-Hoch" : "unter 30-Bar-Tief")}, Range {bar.Range / atr15:0.0}×ATR15, {relTxt}"));
                else Set(Pulse24Family.S1MomentumExpansion, FamilyState.Waiting, $"kein Ausbruch mit Range ≥ {_p.S1RangeAtr}×ATR15, Körper ≥ {_p.S1Body:P0}, RelVol ≥ {_p.S1RelVol} ({relTxt})");
            }

            if (_enabled.Contains(Pulse24Family.S2MomentumPullback))
            {
                Pulse24Signal? s2sig = null;
                if (_s2 is { } ev)
                {
                    var left = ev.BarsLeft - 1;
                    bool invalid = ev.Dir > 0 ? bar.Close < ev.EventOpen : bar.Close > ev.EventOpen;
                    bool touched = ev.Touched || (ev.Dir > 0 ? bar.Low <= _ema : bar.High >= _ema);
                    if (invalid) _s2 = null;
                    else if (ev.Touched && prevBar is { } pb && (ev.Dir > 0 ? bar.Close > pb.High : bar.Close < pb.Low))
                    {
                        s2sig = new Pulse24Signal(Pulse24Family.S2MomentumPullback, ev.Dir, bar.StartUtc, bar.Close, bar.High, bar.Low, atr15, null, null,
                            "Rücksetzer an EMA20 gehalten, Schluss jenseits des Vorbar-Extrems");
                        _s2 = null;
                    }
                    else _s2 = left <= 0 ? null : (ev.Dir, ev.EventOpen, left, touched);
                }
                if (expDir != 0) _s2 = (expDir, bar.Open, _p.S2ExpiryBars, false); // neuestes Ereignis ersetzt älteres
                if (s2sig is not null) Emit(signals, historical, s2sig);
                else if (relVol is null) Set(Pulse24Family.S2MomentumPullback, FamilyState.InsufficientData, relTxt);
                else if (_s2 is { } e2) Set(Pulse24Family.S2MomentumPullback, FamilyState.SetupActive, $"Expansion {(e2.Dir > 0 ? "Long" : "Short")} aktiv, {(e2.Touched ? "EMA20 berührt – warte auf Bestätigung" : "warte auf Rücksetzer an EMA20")}, noch {e2.BarsLeft} Bars");
                else Set(Pulse24Family.S2MomentumPullback, FamilyState.Waiting, "kein aktives Expansionsereignis");
            }

            // ---------- S3 Absorption (nur mit echtem Orderflow) ----------
            if (_enabled.Contains(Pulse24Family.S3AbsorptionReversal))
            {
                if (bar.Delta is not { } d) Set(Pulse24Family.S3AbsorptionReversal, FamilyState.InsufficientData, "keine echten Aggressor-Daten (Kauf-/Verkaufsvolumen fehlt)");
                else if (_absDelta.Count < _p.S3Window) Set(Pulse24Family.S3AbsorptionReversal, FamilyState.Warmup, $"Delta-Historie {_absDelta.Count}/{_p.S3Window}");
                else
                {
                    var med = Median(_absDelta);
                    double hi60 = bar.High, lo60 = bar.Low;
                    foreach (var b in _last.Reverse().Take(_p.S3Window - 1)) { hi60 = Math.Max(hi60, b.High); lo60 = Math.Min(lo60, b.Low); }
                    var progress = (bar.Close - bar.Open) * Math.Sign(d);
                    bool big = Math.Abs(d) >= _p.S3DeltaMult * med && med > 0;
                    bool stalled = progress <= _p.S3MaxProgressAtr * atr15;
                    int dir = 0;
                    if (big && stalled && d > 0 && bar.High >= hi60 - tick) dir = -1;
                    else if (big && stalled && d < 0 && bar.Low <= lo60 + tick) dir = 1;
                    if (dir != 0)
                        Emit(signals, historical, new Pulse24Signal(Pulse24Family.S3AbsorptionReversal, dir, bar.StartUtc, bar.Close, bar.High, bar.Low, atr15, null, null,
                            $"Delta {d:0} = {Math.Abs(d) / med:0.0}×Median ohne Preisfortschritt am 60-Bar-{(dir < 0 ? "Hoch" : "Tief")}"));
                    else Set(Pulse24Family.S3AbsorptionReversal, FamilyState.Waiting, $"keine Absorption (|Delta| {Math.Abs(d):0} vs. {_p.S3DeltaMult}×Median {med:0})");
                }
            }

            // ---------- S4 Sweep über Session-Extreme ----------
            if (_enabled.Contains(Pulse24Family.S4LiquiditySweep))
            {
                Pulse24Signal? best = null;
                foreach (var (kind, lv) in _levels)
                {
                    foreach (var (level, isHigh) in new[] { (lv.High, true), (lv.Low, false) })
                    {
                        var key = (kind, (int)Math.Round(level / tick));
                        if (_consumed.Contains(key)) continue;
                        bool sweep = isHigh ? bar.High >= level + _p.S4SweepTicks * tick && bar.Close < level
                                            : bar.Low <= level - _p.S4SweepTicks * tick && bar.Close > level;
                        if (!sweep) continue;
                        _consumed.Add(key);
                        best ??= new Pulse24Signal(Pulse24Family.S4LiquiditySweep, isHigh ? -1 : 1, bar.StartUtc, bar.Close, bar.High, bar.Low, atr15, null, null,
                            $"Sweep über {(isHigh ? "Hoch" : "Tief")} {kind} {level:0.00}, Schluss zurück im Bereich");
                    }
                }
                if (best is not null) Emit(signals, historical, best);
                else if (_levels.Count == 0) Set(Pulse24Family.S4LiquiditySweep, FamilyState.Warmup, "noch kein abgeschlossenes Segment-Level");
                else Set(Pulse24Family.S4LiquiditySweep, FamilyState.Waiting, $"{_levels.Count} Level-Paare beobachtet, kein Sweep mit Rückkehr");
            }

            // ---------- S5 Transient-Impact-Reversal (nur außerhalb RTH) ----------
            if (_enabled.Contains(Pulse24Family.S5TransientImpactReversal))
            {
                var mod = _cal.MinuteOfDayCt(bar.StartUtc);
                bool thin = mod >= 17 * 60 || mod < 8 * 60 + 30;
                if (!thin) Set(Pulse24Family.S5TransientImpactReversal, FamilyState.Waiting, "nur 17:00–08:30 CT aktiv (RTH ausgeschlossen)");
                else if (relVol is null) Set(Pulse24Family.S5TransientImpactReversal, FamilyState.InsufficientData, relTxt);
                else
                {
                    var move = bar.Close - bar.Open;
                    if (Math.Abs(move) >= _p.S5MoveAtr60 * atr60 && relVol >= _p.S5RelVol)
                        Emit(signals, historical, new Pulse24Signal(Pulse24Family.S5TransientImpactReversal, -Math.Sign(move), bar.StartUtc, bar.Close, bar.High, bar.Low, atr15, null, null,
                            $"Impuls {Math.Abs(move) / atr60:0.0}×ATR60 bei {relTxt} in dünner Stunde → Gegenrichtung"));
                    else Set(Pulse24Family.S5TransientImpactReversal, FamilyState.Waiting, $"kein Impuls ≥ {_p.S5MoveAtr60}×ATR60 mit RelVol ≥ {_p.S5RelVol}");
                }
            }
        }

        // ---------- S6 Directional Change (Zustand läuft immer mit, Signale nur wenn offen + warm) ----------
        {
            var theta = _p.S6ThetaAtr60 * atr60;
            int ev = 0;
            if (!_dcInit) { _dcHigh = _dcLow = bar.Close; _dcInit = true; }
            else if (theta > 0)
            {
                if (_dcMode == 0)
                {
                    _dcHigh = Math.Max(_dcHigh, bar.Close); _dcLow = Math.Min(_dcLow, bar.Close);
                    if (bar.Close <= _dcHigh - theta) ev = -1;
                    else if (bar.Close >= _dcLow + theta) ev = 1;
                }
                else if (_dcMode == 1)
                {
                    _dcHigh = Math.Max(_dcHigh, bar.Close);
                    if (bar.Close <= _dcHigh - theta) ev = -1;
                }
                else
                {
                    _dcLow = Math.Min(_dcLow, bar.Close);
                    if (bar.Close >= _dcLow + theta) ev = 1;
                }
                if (ev == 1) { _dcMode = 1; _dcHigh = bar.Close; }
                else if (ev == -1) { _dcMode = -1; _dcLow = bar.Close; }
            }
            if (_enabled.Contains(Pulse24Family.S6DirectionalChange) && seg != MarketSegment.Closed && warm)
            {
                if (ev != 0)
                {
                    var t = Math.Max(_p.MinNativeTicks, (int)Math.Round(theta / tick));
                    Emit(signals, historical, new Pulse24Signal(Pulse24Family.S6DirectionalChange, ev, bar.StartUtc, bar.Close, bar.High, bar.Low, atr15, t, t,
                        $"Directional Change {(ev > 0 ? "aufwärts" : "abwärts")} bestätigt, θ = {theta:0.00} Pkt ({t} Ticks)"));
                }
                else Set(Pulse24Family.S6DirectionalChange, FamilyState.Waiting,
                    _dcMode == 0 ? $"Trend unbestimmt, θ = {theta:0.00}" : $"{(_dcMode > 0 ? "Aufwärts" : "Abwärts")}-Overshoot läuft, Umkehr bei {(_dcMode > 0 ? _dcHigh - theta : _dcLow + theta):0.00}");
            }
        }

        // --- Zustand nach der Auswertung fortschreiben (nur Bar t, nie Zukunft) ---
        UpdateLevels(bar, day);
        _last.AddLast(bar); while (_last.Count > Math.Max(_p.S1Lookback, _p.S3Window) + 1) _last.RemoveFirst();
        _prevClose = bar.Close;
        return signals;
    }

    private void Emit(List<Pulse24Signal> list, bool historical, Pulse24Signal s)
    {
        if (historical) { Set(s.Family, FamilyState.Historical, "Signal vor dem Scharfschalten – nicht gehandelt: " + s.Reason); return; }
        list.Add(s);
        Set(s.Family, FamilyState.Signal, s.Reason);
    }

    private void Set(Pulse24Family f, FamilyState st, string reason) => _status[f] = new FamilyStatus(f, st, reason);

    private static void Push(Queue<double> q, ref double sum, double v, int n)
    {
        q.Enqueue(v); sum += v;
        if (q.Count > n) sum -= q.Dequeue();
    }

    private double? RelVol(in Bar1m bar, DateOnly day)
    {
        var key = _cal.MinuteOfDayCt(bar.StartUtc);
        if (!_volByMinute.TryGetValue(key, out var list)) _volByMinute[key] = list = new();
        double? rel = null;
        var prior = list.Where(x => x.Day < day).Select(x => x.Vol).ToList();
        if (prior.Count >= _p.RelVolMinDays)
        {
            var med = Median(prior);
            if (med > 0) rel = bar.Volume / med;
        }
        if (list.Last is { } last && last.Value.Day == day) last.Value = (day, last.Value.Vol + bar.Volume);
        else list.AddLast((day, bar.Volume));
        while (list.Count > _p.RelVolDays + 1) list.RemoveFirst();
        return rel;
    }

    private void UpdateLevels(in Bar1m bar, DateOnly day)
    {
        var mod = _cal.MinuteOfDayCt(bar.StartUtc);
        LevelKind? kind = (mod >= 18 * 60 || mod < 2 * 60) ? LevelKind.Asia
            : (mod >= 2 * 60 && mod < 7 * 60) ? LevelKind.LondonEu
            : (mod >= 8 * 60 + 30 && mod < 15 * 60) ? LevelKind.NyRth : null;
        if (_runKind != kind)
        {
            if (_runKind is { } done) _levels[done] = (_runHigh, _runLow);
            _runKind = kind; _runHigh = double.MinValue; _runLow = double.MaxValue;
        }
        if (kind is not null) { _runHigh = Math.Max(_runHigh, bar.High); _runLow = Math.Min(_runLow, bar.Low); }
        _dayHigh = Math.Max(_dayHigh, bar.High); _dayLow = Math.Min(_dayLow, bar.Low);
    }

    private void RollDay(DateOnly day)
    {
        if (day == _curDay) return;
        if (_curDay != default && _dayHigh > double.MinValue) _levels[LevelKind.PriorDay] = (_dayHigh, _dayLow);
        _curDay = day; _dayHigh = double.MinValue; _dayLow = double.MaxValue; _consumed.Clear();
    }

    internal static double Median(IEnumerable<double> values)
    {
        var a = values.ToArray();
        if (a.Length == 0) return double.NaN;
        Array.Sort(a);
        return a.Length % 2 == 1 ? a[a.Length / 2] : 0.5 * (a[a.Length / 2 - 1] + a[a.Length / 2]);
    }
}
