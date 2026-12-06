using System.Globalization;
using TradingBot.Domain.Models;

namespace TradingBot.Application.MarketState.Setups;

/// <summary>Ein Schritt eines Setup-Kandidaten, gespeichert im Moment, in dem der Host ihn kannte (Ereignis + Marktzeit).</summary>
public sealed record SetupStep(string Kind, long Event, DateTimeOffset Time, string Text, decimal? Level = null, decimal? RawPrice = null, decimal? DisplayedPrice = null,
    string? View = null, int? Bar = null);

/// <summary>Ein Kandidat der Regel „Gescheiterter Ausbruch mit Delta-Bestätigung“ (Version 1) für eine Richtung.</summary>
public sealed class SetupCandidate
{
    public int Id { get; set; }
    public string Direction { get; set; } = "";
    public string Session { get; set; } = "";
    /// <summary>Kandidat | bestätigt | Triggerkerze | ausgelöst | beendet</summary>
    public string Status { get; set; } = "Kandidat";
    // 1. Level (5m, angezeigter Chartwert, fixiert)
    public decimal Level { get; set; }
    public int LevelBar5 { get; set; }
    public DateTimeOffset LevelBarStart { get; set; }
    public long LevelKnownAtEvent { get; set; }
    public long BreakEvent { get; set; }
    public DateTimeOffset BreakTime { get; set; }
    public decimal BreakRawPrice { get; set; }
    public decimal BreakDisplayed5m { get; set; }
    // 2. Bestätigung (1m)
    public int ConfirmBar1 { get; set; }
    public DateTimeOffset ConfirmBar1Start { get; set; }
    public long? ConfirmEvent { get; set; }
    public DateTimeOffset? ConfirmTime { get; set; }
    public decimal? Confirm1mExtreme { get; set; }
    public decimal? Confirm1mClose { get; set; }
    /// <summary>Tiefster/höchster TATSÄCHLICH gehandelter Rohpreis der bestätigenden 1m-Kerze (nicht das gruppierte Charttief/-hoch).</summary>
    public decimal? ConfirmRawLow { get; set; }
    public decimal? ConfirmRawHigh { get; set; }
    // 3. Trigger (4RxV)
    public int? TriggerBarIndex { get; set; }
    public long? TriggerBarFirstEvent { get; set; }
    public long? TriggerBarClosedEvent { get; set; }
    public DateTimeOffset? TriggerBarClosedTime { get; set; }
    public decimal? TriggerBarDelta { get; set; }
    public decimal? TriggerLevel { get; set; }
    public long? TriggerEvent { get; set; }
    public DateTimeOffset? TriggerTime { get; set; }
    public decimal? TriggerRawPrice { get; set; }
    public decimal? TriggerDisplayed { get; set; }
    // 4. Ende
    public string? EndReason { get; set; }
    public long? EndEvent { get; set; }
    public DateTimeOffset? EndTime { get; set; }
    public List<SetupStep> Steps { get; set; } = new();
    /// <summary>Nur in der Variante mit Filtern: Urteil HVN + Heavy Absorption (getrennt von den Regelschritten).</summary>
    public SetupFilterVerdict? Filter { get; set; }
    /// <summary>Nur im Backtest: was aus dem Signal wurde (Fill, Stop/Ziel, Ausstieg oder Grund, warum kein Einstieg).</summary>
    public SetupTradeRecord? Trade { get; set; }
    /// <summary>Letzter erreichter Schritt (für „Setup ansehen“: 15 s davor).</summary>
    public long AnchorEvent => TriggerEvent ?? Steps.LastOrDefault()?.Event ?? BreakEvent;
    public DateTimeOffset AnchorTime => TriggerTime ?? Steps.LastOrDefault()?.Time ?? BreakTime;
}

/// <summary>Gültiges 5m-Level (abgeschlossene, vollständig aufgezeichnete Kerze) und ob es durchbrochen wurde.</summary>
public sealed record SetupLevel(int Bar5, DateTimeOffset Start, decimal Low, decimal High, long KnownAtEvent, DateTimeOffset KnownAt)
{
    public long? LongBreakEvent { get; set; }
    public long? ShortBreakEvent { get; set; }
    public decimal? LowestRawUntilNext { get; set; }
    public decimal? HighestRawUntilNext { get; set; }
    /// <summary>Ende der Gültigkeit (nächste 5m-Kerze, Datenlücke oder Datenende) – erst ab diesem Ereignis ist die Bilanz bekannt.</summary>
    public long? ValidUntilEvent { get; set; }
    public DateTimeOffset? ValidUntil { get; set; }
    public string? Outcome { get; set; }
}

/// <summary>
/// Regel „Gescheiterter Ausbruch mit Delta-Bestätigung“, Version 1 (Arbeitshypothese). EINE Implementierung für Beobachter und spätere Strategie.
/// Entscheidet ausschließlich über den Zustand des <see cref="MultiTimeframeHost"/> NACH dem jeweiligen Ereignis; nichts wird rückwirkend gesetzt.
/// Preisvergleiche: Bar-Bedingungen mit den angezeigten Chartwerten der jeweiligen Sicht (5m Scale 6, 1m Scale 4, 4RxV Session-Scale);
/// Ausbruch und Trigger mit dem tatsächlichen Rohpreis des Trades gegen das angezeigte Level; beides wird gespeichert.
/// </summary>
public sealed class FailedBreakoutDeltaSetup
{
    public const string RuleName = "Gescheiterter Ausbruch mit Delta-Bestätigung";
    public const string RuleVersion = "1";
    private readonly TimeSpan _expiry;
    private readonly int _maxStepsPerCandidate;
    private readonly List<SetupCandidate> _all = new();
    private readonly Dictionary<string, SetupCandidate> _active = new();
    private readonly HashSet<(string Dir, int Bar)> _usedLevels = new();
    private readonly List<SetupLevel> _levels = new();
    private DateTimeOffset? _segmentStart;
    private string _session = "";
    private long _lastEvent; private DateTimeOffset _lastTime;
    private bool _historyReported;
    private SetupLevel? _open;
    // Rohpreis-Extreme der laufenden und der zuletzt abgeschlossenen 1m-Kerze (für den Stop des Testmodells).
    private int _m1Idx = int.MinValue; private decimal _m1Lo, _m1Hi; private (int Idx, decimal Lo, decimal Hi)? _m1Prev;
    private readonly List<SetupCandidate> _created = new(), _confirmed = new(), _triggered = new();
    /// <summary>Auf DIESEM Ereignis entstanden / bestätigt / ausgelöst (für Filter und Backtest-Strategie).</summary>
    public IReadOnlyList<SetupCandidate> CreatedThisEvent => _created;
    public IReadOnlyList<SetupCandidate> ConfirmedThisEvent => _confirmed;
    public IReadOnlyList<SetupCandidate> TriggeredThisEvent => _triggered;
    public bool IsActive(SetupCandidate c) => _active.TryGetValue(c.Direction, out var a) && ReferenceEquals(a, c);
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public FailedBreakoutDeltaSetup(TimeSpan? expiry = null, int maxStepsPerCandidate = 40, bool withoutOrderflowTrigger = false)
    { _expiry = expiry ?? TimeSpan.FromMinutes(5); _maxStepsPerCandidate = maxStepsPerCandidate; WithoutOrderflowTrigger = withoutOrderflowTrigger; }

    /// <summary>Vergleichsvariante „ohne Orderflow-Bestätigung“: dieselben Kandidaten (5m-Level, 1m-Rückkehr), aber das Signal fällt direkt
    /// beim bestätigenden 1m-Schluss (Ereignis, mit dem der Schluss bekannt wird) – ohne 4RxV-Triggerkerze und ohne Delta.</summary>
    public bool WithoutOrderflowTrigger { get; }

    public IReadOnlyList<SetupCandidate> Candidates => _all;
    public IReadOnlyList<SetupLevel> Levels => _levels;
    /// <summary>Gültiges 5m-Level im Moment (null = noch keine vollständige 5m-Kerze im Datensegment). Nur lesend (Paper-Status).</summary>
    public SetupLevel? CurrentLevel => _open;
    /// <summary>Laufende Kandidaten (je Richtung höchstens einer). Nur lesend.</summary>
    public IReadOnlyCollection<SetupCandidate> ActiveCandidates => _active.Values;
    /// <summary>Wurde das Level dieser 5m-Kerze in dieser Richtung schon für einen Ausbruch verwendet?</summary>
    public bool LevelUsed(string direction, int bar5) => _usedLevels.Contains((direction, bar5));
    /// <summary>Frist nach der 1m-Bestätigung (Standard 5 Marktminuten).</summary>
    public TimeSpan Expiry => _expiry;
    /// <summary>Hinweise ohne Kandidat (z. B. „5m-Vorgeschichte fehlt“) mit Ereignis.</summary>
    public List<SetupStep> Notes { get; } = new();

    public void OnSegmentStart(string sessionKey, DateTimeOffset start, bool afterData, long lastEvent)
    {
        FormattableString why = afterData ? (FormattableString)$"ungültig: Datenlücke (neues Datensegment ab {T(start)}) vor dem Trigger" : (FormattableString)$"ungültig: Segmentwechsel";
        foreach (var c in _active.Values.ToList()) End(c, lastEvent + 1, start, why);
        if (_open is not null) CloseLevel(_open, lastEvent + 1, start, afterData ? "Datenlücke" : "Segmentwechsel");
        _open = null;
        _segmentStart = start; _session = sessionKey; _historyReported = false;
    }

    /// <summary>Datenende/Sessionende: laufende Kandidaten mit Grund beenden.</summary>
    public void Finish(string reason = "Sessionende/Datenende ohne Trigger")
    {
        foreach (var c in _active.Values.ToList()) End(c, _lastEvent, _lastTime, $"{reason}");
        if (_open is not null) CloseLevel(_open, _lastEvent, _lastTime, "Datenende");
        _open = null;
    }

    /// <summary>Bilanz eines Levels am Ende seiner Gültigkeit (gespeichert mit dem Ereignis, ab dem sie feststeht).</summary>
    private void CloseLevel(SetupLevel l, long ev, DateTimeOffset t, string end)
    {
        l.ValidUntilEvent = ev; l.ValidUntil = t;
        string lo = l.LongBreakEvent is { } lb ? F($"Long-Ausbruch bei Ereignis {lb}") : l.LowestRawUntilNext is { } mn ? F($"kein Long-Ausbruch (tiefster Rohtrade {mn}, nötig < {l.Low})") : "kein Trade";
        string hi = l.ShortBreakEvent is { } sb ? F($"Short-Ausbruch bei Ereignis {sb}") : l.HighestRawUntilNext is { } mx ? F($"kein Short-Ausbruch (höchster Rohtrade {mx}, nötig > {l.High})") : "kein Trade";
        l.Outcome = F($"5m-Kerze {T(l.Start)[..5]} (Tief {l.Low} / Hoch {l.High}), gültig {T(l.KnownAt)}–{T(t)} ({end}): {lo}; {hi}.");
        Notes.Add(new SetupStep("Level-Bilanz", ev, t, l.Outcome, null, null, null, "5m", l.Bar5));
    }

    public void OnEvent(MarketSnapshot s)
    {
        long ev = s.EventIndex; var now = s.MarketTime; decimal raw = s.Price;
        _segmentStart ??= now; _lastEvent = ev; _lastTime = now;
        if (_session.Length == 0) _session = s.Session;
        var seg = _segmentStart.Value;
        _created.Clear(); _confirmed.Clear(); _triggered.Clear();
        if (s.M1.Current is { } cur1)
        {
            if (cur1.Index != _m1Idx)
            {
                if (_m1Idx != int.MinValue) _m1Prev = (_m1Idx, _m1Lo, _m1Hi);
                _m1Idx = cur1.Index; _m1Lo = raw; _m1Hi = raw;
            }
            else { _m1Lo = Math.Min(_m1Lo, raw); _m1Hi = Math.Max(_m1Hi, raw); }
        }

        // Gültige Levels protokollieren (jede neu geschlossene, vollständig aufgezeichnete 5m-Kerze).
        if (s.M5.ClosedOnThisEvent && s.M5.LastClosed is { } c5 && c5.Start >= seg)
        {
            if (_open is not null) CloseLevel(_open, ev, now, F($"abgelöst durch 5m-Kerze {T(c5.Start)[..5]}"));
            _open = new SetupLevel(c5.Index, c5.Start, c5.Low, c5.High, ev, now);
            _levels.Add(_open);
            Notes.Add(new SetupStep("Level gültig", ev, now, F($"5m-Kerze {T(c5.Start)[..5]} geschlossen: Long-Level Tief {c5.Low}, Short-Level Hoch {c5.High}. Ein Ausbruch zählt ab dem nächsten Trade."),
                null, null, null, "5m", c5.Index));
        }
        var lv = _open;
        if (lv is not null && lv.KnownAtEvent < ev)
        {
            lv.LowestRawUntilNext = lv.LowestRawUntilNext is { } l ? Math.Min(l, raw) : raw;
            lv.HighestRawUntilNext = lv.HighestRawUntilNext is { } h ? Math.Max(h, raw) : raw;
        }

        foreach (var dir in new[] { "Long", "Short" })
        {
            if (_active.TryGetValue(dir, out var c)) { Advance(c, s, ev, now, raw); continue; }
            // 1. Level: letzte abgeschlossene, vollständige 5m-Kerze; Ausbruch erst durch einen Trade NACH ihrem bekannten Abschluss.
            if (lv is null)
            {
                if (!_historyReported)
                {
                    _historyReported = true;
                    Notes.Add(new SetupStep("5m-Vorgeschichte fehlt", ev, now, F($"5m-Vorgeschichte fehlt: Datenbeginn {T(seg)}, erste vollständige 5m-Kerze ist noch nicht abgeschlossen.")));
                }
                continue;
            }
            if (lv.KnownAtEvent >= ev || _usedLevels.Contains((dir, lv.Bar5))) continue;
            bool brk = dir == "Long" ? raw < lv.Low : raw > lv.High;
            if (!brk) continue;
            decimal level = dir == "Long" ? lv.Low : lv.High;
            if (dir == "Long") lv.LongBreakEvent = ev; else lv.ShortBreakEvent = ev;
            _usedLevels.Add((dir, lv.Bar5));
            var m1 = s.M1.Current!;
            var nc = new SetupCandidate
            {
                Id = _all.Count + 1, Direction = dir, Session = _session, Level = level, LevelBar5 = lv.Bar5, LevelBarStart = lv.Start, LevelKnownAtEvent = lv.KnownAtEvent,
                BreakEvent = ev, BreakTime = now, BreakRawPrice = raw, BreakDisplayed5m = s.M5.Displayed(raw), ConfirmBar1 = m1.Index, ConfirmBar1Start = m1.Start,
            };
            Step(nc, "Ausbruch", ev, now, $"{dir}: Trade {raw} (5m-Chart {s.M5.Displayed(raw)}) durchbricht das {(dir == "Long" ? "Tief" : "Hoch")} {level} der 5m-Kerze {T(lv.Start)}. Level fixiert. Warte auf Schluss der 1m-Kerze {T(m1.Start)}.",
                level, raw, s.M5.Displayed(raw), "5m", lv.Bar5);
            _all.Add(nc); _active[dir] = nc; _created.Add(nc);
        }
    }

    private void Advance(SetupCandidate c, MarketSnapshot s, long ev, DateTimeOffset now, decimal raw)
    {
        bool longDir = c.Direction == "Long";
        // Frist: fünf Marktminuten nach der 1m-Bestätigung (vor jeder Trigger-Prüfung dieses Ereignisses).
        if (c.ConfirmTime is { } ct && c.TriggerEvent is null && now > ct + _expiry)
        { End(c, ev, now, $"verfallen: kein Trigger bis {T(ct + _expiry)} (5 Marktminuten nach der 1m-Bestätigung)"); return; }

        // 2. 1m-Bestätigung: erst wenn der Host den Schluss der Ausbruchs-1m-Kerze kennt.
        if (c.ConfirmEvent is null)
        {
            if (!(s.M1.ClosedOnThisEvent && s.M1.LastClosed is { } b && b.Index == c.ConfirmBar1)) return;
            decimal ext = longDir ? b.Low : b.High;
            bool traded = longDir ? b.Low < c.Level : b.High > c.Level;
            bool back = longDir ? b.Close > c.Level : b.Close < c.Level;
            c.Confirm1mExtreme = ext; c.Confirm1mClose = b.Close;
            if (!traded) { End(c, ev, now, $"abgebrochen: 1m-Kerze {T(b.Start)} handelte im 1m-Chart nicht {(longDir ? "unter" : "über")} {c.Level} ({(longDir ? "Low" : "High")} {ext})"); return; }
            if (!back) { End(c, ev, now, $"abgebrochen: 1m-Kerze {T(b.Start)} schloss bei {b.Close}, nicht strikt {(longDir ? "über" : "unter")} {c.Level} – kein Rücklauf"); return; }
            c.ConfirmEvent = ev; c.ConfirmTime = now; c.Status = "bestätigt"; _confirmed.Add(c);
            if (_m1Prev is { } pv && pv.Idx == b.Index) { c.ConfirmRawLow = pv.Lo; c.ConfirmRawHigh = pv.Hi; }
            if (WithoutOrderflowTrigger)
            {
                Step(c, "1m-Bestätigung", ev, now, $"{c.Direction}: 1m-Kerze {T(b.Start)} handelte bis {ext} und schloss bei {b.Close} wieder {(longDir ? "über" : "unter")} {c.Level}. Variante ohne Orderflow: Signal sofort (kein 4RxV, kein Delta).",
                    c.Level, null, b.Close, "1m", b.Index);
                c.TriggerEvent = ev; c.TriggerTime = now; c.TriggerRawPrice = raw; c.TriggerDisplayed = raw; c.Status = "ausgelöst"; _triggered.Add(c);
                Step(c, "Trigger", ev, now, $"{c.Direction} ausgelöst ohne Orderflow: erster Trade {raw} nach dem 1m-Schluss. Signal, noch kein Fill.", c.Level, raw, raw, "1m", b.Index);
                Close(c, ev, now, "ausgelöst");
                return;
            }
            Step(c, "1m-Bestätigung", ev, now, $"{c.Direction}: 1m-Kerze {T(b.Start)} handelte bis {ext} und schloss bei {b.Close} wieder {(longDir ? "über" : "unter")} {c.Level}. Warte auf eine danach beginnende 4RxV-Kerze mit {(longDir ? "positivem" : "negativem")} Delta.",
                c.Level, null, b.Close, "1m", b.Index);
            return;
        }

        var rv = s.R4; var chain = rv.Range;
        // 3a. Triggerkerze: erste danach beginnende, vollständig beobachtete, geschlossene 4RxV-Kerze mit passendem Delta.
        if (c.TriggerLevel is null)
        {
            if (!(rv.ClosedOnThisEvent && rv.LastClosed is { } r)) return;
            if (r.FirstEvent <= c.ConfirmEvent) return;   // begann nicht NACH der Bestätigung (auch nicht mit demselben Trade)
            if (chain is null || !chain.Settled || r.Seed is not null || r.FirstEvent < (chain.SettledAtEvent ?? long.MaxValue))
            { Step(c, "4RxV nicht synchron", ev, now, $"4RxV-Kerze #{r.Index} nicht verwendbar: Kette (Scale {chain?.Scale}) nicht synchron oder Kerze nicht vollständig beobachtet.", null, null, null, "rangeXV", r.Index); return; }
            bool ok = longDir ? r.Delta > 0 : r.Delta < 0;
            if (!ok)
            { Step(c, "4RxV-Kerze falsches Delta", ev, now, $"4RxV-Kerze #{r.Index} ({T(r.Start)}) schloss mit Δ {r.Delta} – {(r.Delta == 0 ? "null" : "falsches Vorzeichen")}, warte weiter.", null, null, null, "rangeXV", r.Index); return; }
            c.TriggerBarIndex = r.Index; c.TriggerBarFirstEvent = r.FirstEvent; c.TriggerBarClosedEvent = ev; c.TriggerBarClosedTime = now; c.TriggerBarDelta = r.Delta;
            c.TriggerLevel = longDir ? r.High : r.Low; c.Status = "Triggerkerze";
            Step(c, "4RxV-Triggerkerze", ev, now, $"{c.Direction}: 4RxV-Kerze #{r.Index} ({T(r.Start)}–{T(now)}) hat Δ {r.Delta}. Triggerlevel {(longDir ? "Hoch" : "Tief")} {c.TriggerLevel} fixiert. Es fehlt ein Trade {(longDir ? "über" : "unter")} {c.TriggerLevel}.",
                c.TriggerLevel, null, null, "rangeXV", r.Index);
            return;
        }

        // 3b. Trigger: erster Rohtrade NACH dem Abschluss der Triggerkerze strikt jenseits des Triggerlevels (Signal, kein Fill).
        if (ev <= c.TriggerBarClosedEvent) return;
        if (chain is null || !chain.Settled) { End(c, ev, now, $"ungültig: 4RxV-Kette nicht mehr synchron"); return; }
        bool hit = longDir ? raw > c.TriggerLevel : raw < c.TriggerLevel;
        if (!hit) return;
        c.TriggerEvent = ev; c.TriggerTime = now; c.TriggerRawPrice = raw; c.TriggerDisplayed = rv.Displayed(raw); c.Status = "ausgelöst"; _triggered.Add(c);
        Step(c, "Trigger", ev, now, $"{c.Direction} ausgelöst: Rohtrade {raw} (4RxV-Chart {rv.Displayed(raw)}) {(longDir ? "über" : "unter")} {c.TriggerLevel}. Signal, noch kein Fill.",
            c.TriggerLevel, raw, rv.Displayed(raw), "rangeXV", c.TriggerBarIndex);
        Close(c, ev, now, "ausgelöst");
    }

    private void Step(SetupCandidate c, string kind, long ev, DateTimeOffset t, FormattableString text, decimal? level = null, decimal? raw = null, decimal? shown = null, string? view = null, int? bar = null)
    {
        if (c.Steps.Count >= _maxStepsPerCandidate && kind is "4RxV-Kerze falsches Delta" or "4RxV nicht synchron") return;
        c.Steps.Add(new SetupStep(kind, ev, t, F(text), level, raw, shown, view, bar));
    }

    private void End(SetupCandidate c, long ev, DateTimeOffset t, FormattableString why)
    {
        string reason = F(why);
        c.Status = "beendet"; c.EndReason = reason; c.EndEvent = ev; c.EndTime = t;
        c.Steps.Add(new SetupStep("Ende", ev, t, $"{c.Direction} beendet: {reason}."));
        _active.Remove(c.Direction);
    }

    private void Close(SetupCandidate c, long ev, DateTimeOffset t, string reason)
    { c.EndReason = reason; c.EndEvent = ev; c.EndTime = t; _active.Remove(c.Direction); }

    internal static string F(FormattableString f) => f.ToString(Fmt.Instance);

    /// <summary>Deutsches Zahlenformat, Preise ohne nachlaufende Nullen (20103,5 statt 20103,50) – unabhängig von der Systemkultur.</summary>
    private sealed class Fmt : IFormatProvider, ICustomFormatter
    {
        public static readonly Fmt Instance = new();
        public object? GetFormat(Type? t) => t == typeof(ICustomFormatter) ? this : De.GetFormat(t);
        public string Format(string? format, object? arg, IFormatProvider? p) =>
            arg is decimal d && format is null ? d.ToString("0.####", De) : arg is IFormattable f ? f.ToString(format, De) : arg?.ToString() ?? "";
    }
    internal static string T(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " UTC";
}

/// <summary>Beobachter: wertet die Regel bei jedem Ereignis aus, erzeugt nie ein Signal, keine Orders, keine Fills.</summary>
public sealed class SetupObserverStrategy : IMultiTimeframeStrategy, ISegmentAwareStrategy
{
    public const string Id = "setup-beobachter";
    private long _lastEvent;
    public FailedBreakoutDeltaSetup Rule { get; } = new();
    public string Name => $"Setup-Beobachter: {FailedBreakoutDeltaSetup.RuleName}";
    public string Version => FailedBreakoutDeltaSetup.RuleVersion;
    public IReadOnlyDictionary<string, string> Parameters => new Dictionary<string, string>
    { ["Level"] = "5m Tief/Hoch der letzten abgeschlossenen Kerze", ["Bestätigung"] = "1m Schluss strikt zurück", ["Trigger"] = "4RxV Δ-Kerze nach Bestätigung, Rohtrade strikt jenseits", ["Frist"] = "5 Marktminuten" };
    public IReadOnlyList<string> Requires => new[] { "trades", "aggressor", "rangeXV" };
    public StrategyEvaluation? Evaluate(MarketSnapshot s) { _lastEvent = s.EventIndex; Rule.OnEvent(s); return null; }
    public void OnSegmentStart(string sessionKey, DateTimeOffset start, bool afterData) => Rule.OnSegmentStart(sessionKey, start, afterData, _lastEvent);
    public void Finish() => Rule.Finish();
    public void Reset() { }
}
