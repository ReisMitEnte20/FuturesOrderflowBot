using TradingBot.Application.MarketState.Parity;
using TradingBot.Application.Strategies.Research.PoiPullback;
using TradingBot.Domain.Enums;

namespace TradingBot.Application.MarketState.Setups;

// =====================================================================================================================
// POI-Pullback mit Absorption und Momentum V1 – Pfad „echte Ticks“ (docs/POI_PULLBACK_V1_RULES.md).
// Ausführungschart 4RxV (Scale je Session aus dem bestehenden Host), 1m für Kontakt/Footprint/Heavy Absorption, 5m für den Kontext.
// Zwei Modelle auf demselben Tradestrom: Baseline (POI + Struktur + Rücksetzer + Preisbruch) und Hauptmodell (+ Absorption + starker Deltaflip).
// Erzeugt nur Signale. Einstieg = Marktorder frühestens beim nächsten Ereignis (Fillmodell der Tick-Engine); Stop 1 Rohtick jenseits des
// Rücksetzer-Extrems; Ziel 50 Rohticks ab TATSÄCHLICHEM Fill; Stop/Ziel auf Rohtrades geprüft; Close-Out wie die Sessionregel.
// Zusätzlich ein unabhängiges Schattenprotokoll je Preisbruch (ohne Positionssperre) für den Vergleich auf identischen Kandidaten.
// =====================================================================================================================

/// <summary>Unabhängige Auswertung eines Preisbruchs (keine Positionssperre): Rohpreise, Kosten rechnet der Lauf aus dem Profil.</summary>
public sealed class PpShadow
{
    public int CaseId { get; set; }
    public string Direction { get; set; } = "";
    public long SignalEvent { get; set; }
    public DateTimeOffset SignalTime { get; set; }
    public decimal Stop { get; set; }
    public DateTimeOffset? CloseOutUtc { get; set; }
    /// <summary>offen | eingestiegen | beendet | nicht eingestiegen</summary>
    public string Status { get; set; } = "offen";
    public string? Reason { get; set; }
    public long? EntryEvent { get; set; }
    public DateTimeOffset? EntryTime { get; set; }
    public decimal? EntryRaw { get; set; }
    public decimal? Target { get; set; }
    public decimal? StopTicks { get; set; }
    public string? ExitKind { get; set; }
    public long? ExitTriggerEvent { get; set; }
    public long? ExitEvent { get; set; }
    public DateTimeOffset? ExitTime { get; set; }
    public decimal? ExitRaw { get; set; }
    internal bool ExitArmed { get; set; }
}

public sealed class PoiPullbackMtfStrategy : IGatedSetupStrategy
{
    public const string IdBase = "poi-pullback-v1-basis", IdFull = "poi-pullback-v1";
    public static bool IsId(string? id) => id is IdBase or IdFull;
    public const int TargetTicks = 50;
    public const string TestModel = "1 MNQ, höchstens eine Position, ein Versuch = höchstens ein Einstieg, kein Nachkaufen; Signal = Bruchtrade; Einstieg als Marktorder frühestens beim "
        + "nächsten Ereignis; Stop = 1 Rohtick jenseits des Rücksetzer-Extrems (tiefstes Rohtief bzw. höchstes Rohhoch aller Gegenkerzen); Ziel = 50 Rohticks ab tatsächlichem Fill; "
        + "Stop/Ziel auf Rohtrades geprüft, Ausführung beim nächsten Ereignis; Close-Out der Sessionregel; Gebühren aus dem Profil, Slippage 1 Tick je Fill (Stresstest 2).";
    public const string HaSource = "Nachbau Heavy Absorption (FuturesFlow) 1m, Lookback 100 / 2,0σ / nur Docht – ob die Marker der Screenshots aus genau diesem Indikator stammen, ist ungeprüft (Näherung).";

    private readonly HeavyAbsorptionRule _ha = new();
    private HvnProfileModel? _hvn;
    private readonly List<ParityBar> _m1 = new();
    private readonly List<PpBar> _rClosed = new();
    private readonly Dictionary<int, (decimal Hi, decimal Lo)> _rawR = new(), _rawM = new();
    private List<PpZone> _zones = new();
    private PpBar? _prevLoc;
    private DateTimeOffset? _seg;
    private long _lastEvent;
    private DateTimeOffset _lastTime;
    private decimal _lastPrice;
    private (PpCase C, SetupTradeRecord T)? _pending, _open;
    private bool _exitSent;
    private string? _fillRejected;
    private readonly List<PpShadow> _shadowOpen = new();
    private decimal _tick = 0.25m;
    private string? _rName;

    public PoiPullbackMtfStrategy(bool full) { Full = full; Engine = new PoiPullbackEngine(_tick, barTrigger: false); Engine.AbsorptionEvaluable = () => _m1.Count >= _ha.Lookback; }
    public static PoiPullbackMtfStrategy ForId(string id) => id switch { IdBase => new(false), IdFull => new(true), _ => throw new ArgumentException($"Unbekannte Variante: {id}") };

    /// <summary>true = Hauptmodell (Absorption + starker Deltaflip); false = Baseline (Preisbruch genügt).</summary>
    public bool Full { get; }
    public PoiPullbackEngine Engine { get; private set; }
    public List<PpShadow> Shadows { get; } = new();
    public decimal TickSize { get => _tick; set { _tick = value; Engine = new PoiPullbackEngine(value, barTrigger: false) { AbsorptionEvaluable = () => _m1.Count >= _ha.Lookback }; } }
    public DateTimeOffset? EntriesFromUtc { get; set; }
    public DateTimeOffset? EntriesToUtc { get; set; }
    public long? PendingSignalEvent => _pending?.T.SignalEvent;
    public string Variant => Full ? "Hauptmodell (Absorption + starker Deltaflip)" : "Baseline (POI + Struktur + Rücksetzer + Preisbruch)";
    public string Name => $"{PoiPullbackEngine.RuleName} · {Variant}";
    public string Version => $"Regel {PoiPullbackEngine.RuleVersion} · echte Ticks (4RxV)";
    public IReadOnlyDictionary<string, string> Parameters => new Dictionary<string, string>
    {
        ["Variante"] = Variant, ["Testmodell"] = TestModel, ["Heavy Absorption"] = HaSource,
        ["Zonen"] = "VWAP, POC, VAH, VAL (±1 Tick, Sessionkontext des Hosts) und HVN-Zonen abgeschlossener 30-min-Profile (unberührt); Stand beim ersten Trade der Kontaktkerze",
        ["Deltaflip"] = "Δ seit Schluss der letzten Gegenkerze bis einschließlich Bruchtrade ≥ 1,5 × Ø|Δ| der 10 4RxV-Kerzen bis zur letzten Gegenkerze (und > 0)",
    };
    public IReadOnlyList<string> Requires => new[] { "trades", "aggressor", "rangeXV" };
    public void Reset() { }

    public void CancelPending(string reason)
    {
        if (_pending is not { } p) return;
        p.T.Status = "nicht eingestiegen"; p.T.Reason = reason; _pending = null; _fillRejected = null;
    }

    public void Finish()
    {
        Engine.Finish(_lastTime, _lastEvent);
        foreach (var sh in _shadowOpen.ToList()) CloseShadow(sh, "Datenende", _lastEvent, _lastTime, _lastPrice);
    }

    public void OnSegmentStart(string sessionKey, DateTimeOffset start, bool afterData)
    {
        Engine.OnSessionStart(sessionKey, start, afterData ? _lastEvent : null, afterData ? "Datenlücke" : "Datenbeginn");
        foreach (var sh in _shadowOpen.ToList()) CloseShadow(sh, "Datenlücke", _lastEvent, _lastTime, _lastPrice);
        _m1.Clear(); _rClosed.Clear(); _rawR.Clear(); _rName = null; _rawM.Clear(); _zones = new(); _prevLoc = null; _hvn = null; _seg = start;
    }

    public string? CheckFill(bool isBuy, decimal fillPrice)
    {
        if (_pending is not { } p || _open is not null || p.T.Stop is not { } stop) return null;
        bool lg = p.C.Long;
        if (isBuy != lg) return null;
        if (lg ? fillPrice > stop : fillPrice < stop) return null;
        _fillRejected = FailedBreakoutDeltaSetup.F($"Einstieg verworfen: Stop {stop} läge beim möglichen Fill {fillPrice} {(fillPrice == stop ? "genau auf dem Einstieg" : "auf der falschen Seite")}.");
        return _fillRejected;
    }

    private static void Track(Dictionary<int, (decimal Hi, decimal Lo)> d, FlowBar? b, decimal p)
    {
        if (b is null) return;
        d[b.Index] = d.TryGetValue(b.Index, out var v) ? (Math.Max(v.Hi, p), Math.Min(v.Lo, p)) : (p, p);
    }

    private PpBar ToPp(FlowBar b, Dictionary<int, (decimal Hi, decimal Lo)> raw, long closedEvent)
    {
        var (hi, lo) = raw.TryGetValue(b.Index, out var v) ? v : (b.High, b.Low);
        return new PpBar(b.Index, b.Start, b.PlannedEnd ?? b.LastTime, b.Open, b.High, b.Low, b.Close, hi, lo, b.Delta, closedEvent);
    }

    public StrategyEvaluation? Evaluate(MarketSnapshot s)
    {
        _lastEvent = s.EventIndex; _lastTime = s.MarketTime; _lastPrice = s.Price;
        _seg ??= s.MarketTime;
        decimal grid1 = s.M1.Grid > 0 ? s.M1.Grid : _tick;
        _hvn ??= new HvnProfileModel(grid1);

        // Sessionwechsel ohne Lücke mit anderer 4RxV-Scale: andere Kette → Ausführungshistorie und laufende Kandidaten beginnen neu.
        if (_rName is not null && _rName != s.R4.Name)
        {
            Engine.OnSessionStart(s.Session, s.MarketTime, s.EventIndex, "Sessionwechsel (andere 4RxV-Scale)");
            _rClosed.Clear(); _rawR.Clear();
        }
        _rName = s.R4.Name;

        // 0) Rohpreise je Kerze (die Chartpreise sind auf die Zeilen der Scale gruppiert).
        Track(_rawR, s.R4.Current, s.Price);
        Track(_rawM, s.M1.Current, s.Price);

        // 1) Geschlossene 4RxV-Kerzen (Ausführungschart).
        if (s.R4.ClosedOnThisEvent)
        {
            var all = s.R4.Bars; var just = new List<FlowBar>();
            for (int i = all.Count - 1; i >= 0 && just.Count < 64; i--)
            {
                if (all[i].ClosedAtEvent == s.EventIndex) just.Insert(0, all[i]);
                else if (all[i].ClosedAtEvent is not null) break;
            }
            foreach (var b in just.Where(b => b.Start >= _seg))
            {
                var pb = ToPp(b, _rawR, s.EventIndex);
                _rClosed.Add(pb);
                Engine.OnExecBarClosed(pb);
                _rawR.Remove(b.Index);
            }
        }

        // 2) 1m-Schluss: Heavy Absorption (nur geschlossene Kerzen), HVN, Kontakt mit den VOR der Kerze bekannten Zonen, dann neuer Zonenstand.
        if (s.M1.ClosedOnThisEvent && s.M1.LastClosed is { } lc && lc.Start >= _seg)
        {
            var par = ParityBar.From(lc);
            _m1.Add(par);
            _hvn.OnBarClosed(par);
            if (_m1.Count >= _ha.Lookback)
            {
                var window = _m1.Skip(_m1.Count - _ha.Lookback).ToList();
                var (thr, markers, _) = _ha.Evaluate(window, window.Count - 1);
                if (thr is { } th)
                    foreach (var m in markers)
                    {
                        bool wickOk = m.Side == "Sell" ? m.Price < Math.Min(lc.Open, lc.Close) : m.Price + grid1 - _tick > Math.Max(lc.Open, lc.Close);
                        if (wickOk) Engine.OnAbsorption(new PpAbsorption(lc.Start, s.MarketTime, s.EventIndex, m.Side, m.Price, m.Volume, th, m.Price + grid1 - _tick));
                    }
            }
            var k = ToPp(lc, _rawM, s.EventIndex);
            var m5 = s.M5.Bars.Where(b => b.ClosedAtEvent is not null && b.Start >= _seg).ToList();
            int mom = m5.Count >= 4 ? Math.Sign(m5[^1].Close - m5[^4].Close) : 0;
            Engine.OnLocationBar(k, _prevLoc, _zones, mom, s.MarketTime, s.EventIndex);
            _prevLoc = k;
            _rawM.Remove(lc.Index);
            _zones = Zones(s, grid1, lc.PlannedEnd ?? s.MarketTime);
        }
        if (s.M1.Current is { } cur && cur.Start >= _seg) _hvn.Touch(ParityBar.From(cur), s.MarketTime);

        // 3) Preisbruch am Rohtrade; Delta seit Schluss der letzten Gegenkerze = geschlossene 4RxV danach + laufende 4RxV.
        Engine.OnPrice(s.MarketTime, s.EventIndex, s.Price, c =>
        {
            int last = c.Counters[^1].BarIndex;
            decimal d = _rClosed.Where(b => b.Index > last).Sum(b => b.Delta);
            if (s.R4.Current is { } rc && rc.Index > last) d += rc.Delta;
            return d;
        });

        // 4) Schatten (unabhängig, je Preisbruch).
        foreach (var sh in _shadowOpen.ToList()) StepShadow(sh, s);
        foreach (var c in Engine.BrokeNow)
        {
            var sh = new PpShadow { CaseId = c.Id, Direction = c.Direction, SignalEvent = s.EventIndex, SignalTime = s.MarketTime, Stop = c.Stop!.Value, CloseOutUtc = EntriesToUtc };
            if (!InWindow(s.MarketTime)) { sh.Status = "nicht eingestiegen"; sh.Reason = "außerhalb des Einstiegsfensters"; }
            else _shadowOpen.Add(sh);
            Shadows.Add(sh);
        }

        return Manage(s);
    }

    private bool InWindow(DateTimeOffset t) => (EntriesFromUtc is null || t >= EntriesFromUtc) && (EntriesToUtc is null || t < EntriesToUtc);

    private List<PpZone> Zones(MarketSnapshot s, decimal grid, DateTimeOffset knownAt)
    {
        var z = new List<PpZone>();
        var c = s.Context;
        void Add(string id, string label, decimal? v) { if (v is { } x) z.Add(new PpZone(id, id, label, x - _tick, x + _tick, knownAt)); }
        Add("vwap", "VWAP", c.SessionVwap is { } vw ? Math.Round(vw / _tick) * _tick : null);
        Add("poc", "POC", c.VolumeProfile.Poc); Add("vah", "VAH", c.VolumeProfile.Vah); Add("val", "VAL", c.VolumeProfile.Val);
        int curIdx = _m1.Count > 0 ? _m1[^1].Index : 0;
        foreach (var h in _hvn!.ZonesNow(null).Where(h => !h.Touched && !h.ProfileOpen && h.ProfileStart >= _seg && (h.EndBar < 0 || h.EndBar >= curIdx - 2500)))
            z.Add(new PpZone($"hvn-{h.ProfileStart:HHmm}-{h.Low}", "hvn", $"HVN {h.ProfileStart:HH:mm}", h.Low, h.High + grid - _tick, knownAt));
        return z;
    }

    private void StepShadow(PpShadow sh, MarketSnapshot s)
    {
        decimal raw = s.Price; bool lg = sh.Direction == "Long";
        if (sh.Status == "offen")
        {
            if (lg ? raw <= sh.Stop : raw >= sh.Stop) { sh.Status = "nicht eingestiegen"; sh.Reason = FailedBreakoutDeltaSetup.F($"Stop {sh.Stop} läge beim möglichen Fill {raw} auf der falschen Seite"); _shadowOpen.Remove(sh); return; }
            sh.Status = "eingestiegen"; sh.EntryEvent = s.EventIndex; sh.EntryTime = s.MarketTime; sh.EntryRaw = raw;
            sh.Target = lg ? raw + TargetTicks * _tick : raw - TargetTicks * _tick; sh.StopTicks = Math.Abs(raw - sh.Stop) / _tick;
            return;
        }
        if (sh.ExitArmed) { CloseShadow(sh, sh.ExitKind!, s.EventIndex, s.MarketTime, raw); return; }
        if (sh.CloseOutUtc is { } co && s.MarketTime >= co) { CloseShadow(sh, "Session-Close", s.EventIndex, s.MarketTime, raw); return; }
        string? kind = lg ? (raw <= sh.Stop ? "Stop" : raw >= sh.Target ? "Ziel" : null) : (raw >= sh.Stop ? "Stop" : raw <= sh.Target ? "Ziel" : null);
        if (kind is not null) { sh.ExitKind = kind; sh.ExitTriggerEvent = s.EventIndex; sh.ExitArmed = true; }
    }

    private void CloseShadow(PpShadow sh, string kind, long ev, DateTimeOffset t, decimal raw)
    {
        _shadowOpen.Remove(sh);
        if (sh.Status == "offen") { sh.Status = "nicht eingestiegen"; sh.Reason = kind; return; }
        sh.Status = "beendet"; sh.ExitKind ??= kind; sh.ExitEvent = ev; sh.ExitTime = t; sh.ExitRaw = raw; sh.ExitArmed = false;
    }

    private StrategyEvaluation? Manage(MarketSnapshot s)
    {
        var used = new List<string> { "1m-Kontakt/Heavy Absorption", "5m-Kontext", "4RxV-Gegenkerzen/Delta", "Rohtrades (Bruch/Stop/Ziel)" };
        if (_pending is { } p)
        {
            if (s.Position != PositionSide.Flat && s.PositionAvgPrice is { } fill)
            {
                var t = p.T;
                t.Status = "eingestiegen"; t.EntryEvent = s.EventIndex; t.EntryTime = s.MarketTime; t.EntryPrice = fill;
                t.R = Math.Abs(fill - t.Stop!.Value);
                t.Target = p.C.Long ? fill + TargetTicks * _tick : fill - TargetTicks * _tick;
                _open = p; _pending = null; _exitSent = false;
            }
            else if (_fillRejected is { } why) { p.T.Status = "nicht eingestiegen"; p.T.Reason = why; _pending = null; _fillRejected = null; }
        }
        if (_open is { } o)
        {
            var t = o.T;
            if (s.Position == PositionSide.Flat)
            {
                if (!_exitSent) { t.ExitKind = "Session-Close"; t.ExitTriggerEvent = null; }
                t.Status = "beendet"; t.ExitEvent = s.EventIndex; t.ExitTime = s.MarketTime;
                _open = null; _exitSent = false;
            }
            else if (!_exitSent)
            {
                decimal raw = s.Price; bool lg = o.C.Long;
                string? kind = lg ? (raw <= t.Stop ? "Stop" : raw >= t.Target ? "Ziel" : null) : (raw >= t.Stop ? "Stop" : raw <= t.Target ? "Ziel" : null);
                if (kind is not null)
                {
                    _exitSent = true; t.ExitKind = kind; t.ExitTriggerEvent = s.EventIndex; t.ExitTriggerTime = s.MarketTime; t.ExitTriggerRawPrice = raw;
                    var chk = new RuleCheck($"Ausstieg {kind}", "Ausstieg", "Rohtrade", "Ereignis", FailedBreakoutDeltaSetup.F($"Rohtrade {raw}"),
                        kind == "Stop" ? FailedBreakoutDeltaSetup.F($"{(lg ? "≤" : "≥")} Stop {t.Stop}") : FailedBreakoutDeltaSetup.F($"{(lg ? "≥" : "≤")} Ziel {t.Target}"), RuleResult.Met);
                    return new StrategyEvaluation(SignalDirection.Flat, "ausstieg", new[] { chk },
                        FailedBreakoutDeltaSetup.F($"Ausstieg {kind}: Rohtrade {raw} {(kind == "Stop" ? $"erreicht Stop {t.Stop}" : $"erreicht Ziel {t.Target}")} – Marktorder, Fill frühestens beim nächsten Ereignis"), used);
                }
            }
        }

        StrategyEvaluation? result = null;
        foreach (var c in Engine.BrokeNow)
        {
            bool lg = c.Long;
            var rec = new SetupTradeRecord { SignalEvent = s.EventIndex, SignalTime = s.MarketTime, SignalRawPrice = s.Price };
            c.Trade = rec;
            var checks = new List<RuleCheck>
            {
                new("Preisbruch", "Trigger", "Rohtrade", "Ereignis", FailedBreakoutDeltaSetup.F($"Rohtrade {s.Price}"), FailedBreakoutDeltaSetup.F($"{(lg ? "≥" : "≤")} {c.TriggerLine} {(lg ? "+" : "−")} 1 Tick"), RuleResult.Met),
                new("Deltaflip", "Filter", "4RxV", "laufend", c.DeltaAtBreak is { } d ? FailedBreakoutDeltaSetup.F($"{d}") : "–", c.DeltaRequired is { } rq ? FailedBreakoutDeltaSetup.F($"{(lg ? "≥" : "≤")} {rq}") : "Referenz fehlt",
                    c.DeltaResult == "erfüllt" ? RuleResult.Met : c.DeltaResult == "nicht auswertbar" ? RuleResult.NotTestable : RuleResult.Violated),
                new("Heavy Absorption", "Filter", "1m", "geschlossen", c.Absorption is { } a ? FailedBreakoutDeltaSetup.F($"{a.Side} {a.Volume} bei {a.Price}") : "kein Marker", "Marker der Gegenseite in der Bewegung",
                    c.AbsorptionResult == "erfüllt" ? RuleResult.Met : c.AbsorptionResult == "nicht auswertbar" ? RuleResult.NotTestable : RuleResult.Violated),
            };
            string? veto = null;
            if (!InWindow(s.MarketTime)) veto = $"Bruch {PoiPullbackEngine.T(s.MarketTime)} außerhalb des Einstiegsfensters";
            else if (Full && !c.FullSignal) veto = c.Sentence;
            else if (_pending is not null || _open is not null || s.Position != PositionSide.Flat) veto = "Position offen (höchstens eine Position)";
            if (veto is not null)
            {
                rec.Status = "nicht eingestiegen"; rec.Reason = veto;
                result ??= new StrategyEvaluation(null, "kandidat_abgelehnt", checks, $"Kandidat #{c.Id} {c.Direction} nicht eingestiegen: {veto}", used);
                continue;
            }
            rec.Stop = c.Stop;
            rec.StopBasis = FailedBreakoutDeltaSetup.F($"{(lg ? "tiefstes Rohtief" : "höchstes Rohhoch")} der Gegenkerzen {(lg ? "−" : "+")} 1 Tick = {c.Stop}");
            _pending = (c, rec); _fillRejected = null;
            result = new StrategyEvaluation(lg ? SignalDirection.Long : SignalDirection.Short, "einstieg", checks,
                FailedBreakoutDeltaSetup.F($"Signal #{c.Id} {c.Direction}: Bruchtrade {s.Price} {(lg ? "über" : "unter")} Linie {c.TriggerLine}; Stop {c.Stop}; Ziel {TargetTicks} Ticks ab Fill"), used);
        }
        return result;
    }
}
