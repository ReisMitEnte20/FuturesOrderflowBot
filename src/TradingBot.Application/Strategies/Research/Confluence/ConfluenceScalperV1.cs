using System.Globalization;
using TradingBot.Application.MarketState;
using TradingBot.Application.MarketState.Parity;
using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research.Confluence;

// MNQ Orderflow Confluence Scalper V1 (docs/CONFLUENCE_SCALPER_V1_FREEZE.md): Zonen nur mit damals Bekanntem, Bestätigungen A/B/D am 1m-Schluss,
// C intrabar auf echten 4RxV-Bars (nur Spur T), Gedächtnis je Reaktion mit festem 5-Minuten-Fenster, Unabhängigkeitsregel A/D.
// Liefert nur Signale (Entscheidungen) – keine Orders, keine Ausführung.

/// <summary>Vorab festgelegte Parameter (Werte aus config/strategies/confluence-scalper-v1.json).</summary>
public sealed record CsParams(int LineHalfTicks = 2, int LinkTicks = 8, int BreakTicks = 8, int ReleaseTicks = 8, int OrMinutes = 15, int ObserveBars = 10,
    int WindowMinutes = 5, int HaLookback = 100, decimal HaStdev = 2.0m, int SwingMinAge = 3, int SwingMaxAge = 30, int UndercutMinTicks = 1, int UndercutMaxTicks = 24,
    int DLookback = 30, int DMinHistory = 20, decimal DZ = 2.0m, int DProgressTicks = 8, int RxPeriod = 4);

/// <summary>Volumenprofil einer abgeschlossenen Vorsession (Rohpreis → Volumen).</summary>
public sealed record CsProfileSource(string Key, DateOnly Day, DateTimeOffset EndUtc, decimal High, decimal Low, IReadOnlyDictionary<decimal, decimal> VolumeByPrice);

/// <summary>Eingang einer Session. Bars[0..SessionStart) = Vorlauf (nur Aufbau von HA/HVN/4RxV), ausgewertet ab SessionStart.
/// Trades (nur Spur T): echte Rohtrades in Zeitfolge inkl. Vorlauf; RxScale = 4RxV-Scale der Session.
/// Injected: nur für Tests (Kontrollbeispiel) – vorgegebene Bestätigungen, die am Schluss ihrer Kerze (Bar) wie berechnete eingeordnet werden.</summary>
public sealed record CsInput(string Session, DateOnly Day, IReadOnlyList<Candle> Bars, IReadOnlyList<MinuteFootprint?> Fps, decimal Tick, decimal Grid,
    DateTimeOffset CloseOutUtc, CsProfileSource? PrevLondon, CsProfileSource? PrevNy, int SessionStart = 0, IReadOnlyList<MarketTick>? Trades = null, int RxScale = 0,
    IReadOnlyList<CsEvidence>? Injected = null);

public sealed record CsZone(int Id, string Type, string Label, string Source, decimal Lo, decimal Hi, decimal Grid, string Origin, DateTimeOffset AvailableFrom, bool Rebuild);

public sealed class CsEvidence
{
    public int Id { get; init; }
    public required string Kind { get; init; }          // A | B | C | D
    public bool Long { get; init; }
    public int Bar { get; init; }                        // 1m-Kerze, an deren Schluss (A/B/D) bzw. in der (C) das Ereignis bekannt wurde
    public int EventBar { get; init; }                   // A: Markerkerze, D: Schubkerze (für die A/D-Unabhängigkeit), B: Kerze des Tiefs/Hochs
    public DateTimeOffset KnownAt { get; init; }
    public decimal Price { get; init; }                  // Stufe/Extrem für Verknüpfung und Widerruf
    public decimal PriceHi { get; init; }
    public required string Source { get; init; }
    public required string Quality { get; init; }
    public required string Detail { get; init; }
    public decimal? Volume { get; init; }
    public decimal? Threshold { get; init; }
    public long? TradeIndex { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokeReason { get; set; }
    public bool ValidAt(DateTimeOffset t) => KnownAt <= t && (RevokedAt is null || RevokedAt > t);
}

public sealed record CsStep(DateTimeOffset At, string Kind, string Text);

public sealed class CsReaction
{
    public int Id { get; init; }
    public bool Long { get; init; }
    public decimal Lo { get; init; }
    public decimal Hi { get; init; }
    public required IReadOnlyList<int> ZoneIds { get; init; }
    public required IReadOnlyList<string> ZoneTypes { get; init; }
    public int TouchBar { get; init; }
    public DateTimeOffset TouchAt { get; init; }
    public decimal Extreme { get; set; }
    public DateTimeOffset? FirstConfAt { get; set; }
    public DateTimeOffset? WindowEnd { get; set; }
    public string State { get; set; } = "beobachtet";
    public string? EndReason { get; set; }
    public DateTimeOffset? EndAt { get; set; }
    public List<CsEvidence> Evidence { get; } = new();
    public List<CsStep> Steps { get; } = new();
    public Dictionary<int, int> SignalIds { get; } = new();
    public HashSet<string> NotEvaluable { get; } = new();
    public HashSet<int> MergeBlocked { get; } = new();
    public bool Active => EndAt is null;
}

public sealed record CsSignal(int Id, int ReactionId, int Threshold, bool Long, int Bar, DateTimeOffset DecidedAt, decimal RefPrice, decimal Extreme, int Votes, int RawKinds,
    int RawSignals, string Combo, IReadOnlyList<int> EvidenceIds, DateTimeOffset FirstConfAt, bool ByC, long? TriggerTrade, IReadOnlyList<int> ZoneIds, IReadOnlyList<string> ZoneTypes);

public sealed record CsHaMark(int Bar, string Side, decimal Price, decimal Volume, decimal Threshold, bool LowerWick, bool UpperWick);

public sealed class CsSessionResult
{
    public List<CsZone> Zones { get; } = new();
    public List<CsEvidence> Evidence { get; } = new();
    public List<CsReaction> Reactions { get; } = new();
    public List<CsSignal> Signals { get; } = new();
    public List<string> Unavailable { get; } = new();
    public decimal?[] Vwap { get; init; } = Array.Empty<decimal?>();
    public decimal?[] Delta { get; init; } = Array.Empty<decimal?>();
    public decimal?[] Cvd { get; init; } = Array.Empty<decimal?>();
    public bool[] HaEvaluable { get; init; } = Array.Empty<bool>();
    public List<CsHaMark> HaMarks { get; } = new();
    public List<(int Bar, DateTimeOffset KnownAt, string Kind, string Text)> Rejected { get; } = new();
    public int RxBars { get; set; }
    public DateTimeOffset? RxSettledAt { get; set; }
}

public sealed class ConfluenceScalperV1
{
    public const string RebuildNote = "Nachbau (privates Modul, lokal)";
    private readonly CsParams _p;
    private readonly int[] _thresholds;
    public ConfluenceScalperV1(CsParams p, IReadOnlyList<int> thresholds) { _p = p; _thresholds = thresholds.OrderBy(x => x).ToArray(); }

    public CsSessionResult Run(CsInput inp, ref int evidenceId, ref int reactionId, ref int signalId)
    {
        var s = new Session(inp, _p, _thresholds, evidenceId, reactionId, signalId);
        s.Execute();
        evidenceId = s.EvidenceId; reactionId = s.ReactionId; signalId = s.SignalId;
        return s.R;
    }

    /// <summary>Unabhängige Stimmen zum Zeitpunkt t: jede Art höchstens einmal; A und D nur dann zwei Stimmen, wenn ein A- und ein D-Ereignis aus
    /// verschiedenen Kerzen vorliegen (sonst derselbe Volumenschub = eine Stimme).</summary>
    public static (int Votes, int RawKinds, int RawSignals, string Combo) Votes(IEnumerable<CsEvidence> evidence, DateTimeOffset t, DateTimeOffset? windowEnd)
    {
        var v = evidence.Where(e => e.ValidAt(t) && (windowEnd is null || e.KnownAt <= windowEnd)).ToList();
        var a = v.Where(e => e.Kind == "A").Select(e => e.EventBar).ToHashSet();
        var d = v.Where(e => e.Kind == "D").Select(e => e.EventBar).ToHashSet();
        bool b = v.Any(e => e.Kind == "B"), c = v.Any(e => e.Kind == "C");
        int ad = a.Count == 0 && d.Count == 0 ? 0 : a.Count > 0 && d.Count > 0 && a.Any(x => d.Any(y => y != x)) ? 2 : 1;
        int raw = (a.Count > 0 ? 1 : 0) + (d.Count > 0 ? 1 : 0) + (b ? 1 : 0) + (c ? 1 : 0);
        var parts = new List<string>();
        if (a.Count > 0 && d.Count > 0) parts.Add(ad == 2 ? "A+D" : "A/D");
        else if (a.Count > 0) parts.Add("A");
        else if (d.Count > 0) parts.Add("D");
        if (b) parts.Add("B");
        if (c) parts.Add("C");
        return (ad + (b ? 1 : 0) + (c ? 1 : 0), raw, v.Count, parts.Count == 0 ? "–" : string.Join("+", parts));
    }

    private sealed class Session
    {
        public readonly CsSessionResult R;
        public int EvidenceId, ReactionId, SignalId;
        private readonly CsInput _in; private readonly CsParams _p; private readonly int[] _thr;
        private readonly IReadOnlyList<Candle> _b; private readonly int _n, _s0;
        private readonly decimal _t, _g;
        private readonly List<(int Bar, bool High, decimal Price, int Confirm)> _swings = new();
        private readonly Dictionary<(int Zone, bool Long), bool> _armed = new();
        private readonly List<CsZone> _static = new();
        private readonly CsZone? _vwapZone;
        private readonly decimal?[] _bidV, _askV;
        private readonly HashSet<int> _dFired = new();
        private readonly HashSet<int> _dFiredShort = new();
        // 4RxV (nur T)
        private RangeXvBarBuilder? _rx; private int _tradePtr;
        private readonly List<FlowBar> _rxClosed = new();
        private readonly HashSet<(int Reaction, int Candle)> _cChecked = new();   // v1.0.1: je Reaktion und Gegenkerze nur einmal C prüfen

        public Session(CsInput inp, CsParams p, int[] thr, int ev, int rx, int sig)
        {
            _in = inp; _p = p; _thr = thr; EvidenceId = ev; ReactionId = rx; SignalId = sig;
            _b = inp.Bars; _n = _b.Count; _s0 = Math.Clamp(inp.SessionStart, 0, _n); _t = inp.Tick; _g = inp.Grid;
            R = new CsSessionResult { Vwap = new decimal?[_n], Delta = new decimal?[_n], Cvd = new decimal?[_n], HaEvaluable = new bool[_n] };
            _bidV = new decimal?[_n]; _askV = new decimal?[_n];
            if (_n > _s0) _vwapZone = new CsZone(-1, "vwap", "Session-VWAP", "Footprint ab Sessionbeginn (dynamisch, Vorkerze ± 2 Ticks)", 0, 0, _t, "Session",
                _b[Math.Min(_s0 + 1, _n - 1)].OpenTime, false);
        }

        private decimal H(int i) => _b[i].High; private decimal L(int i) => _b[i].Low; private decimal C(int i) => _b[i].Close; private decimal O(int i) => _b[i].Open;
        private DateTimeOffset Known(int i) => _b[i].CloseTime;
        private static string N(decimal x) => x.ToString("0.##", CultureInfo.InvariantCulture);
        private static string Hm(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

        public void Execute()
        {
            if (_n == 0) return;
            SeedPrior();
            if (_vwapZone is not null) R.Zones.Add(_vwapZone);
            var ha = new HeavyAbsorptionRule { Lookback = _p.HaLookback, StdevMultiplier = _p.HaStdev, WickOnly = true };
            var hvn = new HvnProfileModel(_g);
            if (!AtasTwins.Available) R.Unavailable.Add($"A Heavy Absorption und HVN-Zonen: {AtasTwins.MissingReason}.");
            if (_in.Trades is null) R.Unavailable.Add("C 4RxV-Gegenreaktion: nur mit echten Rohtrades (Spur T) – hier Minutenschluss-Näherung.");
            else _rx = new RangeXvBarBuilder("4RxV", _p.RxPeriod, _t, Math.Max(1, _in.RxScale));
            var parity = new List<ParityBar>();
            var seenHvn = new HashSet<string>();
            bool chain = true;
            decimal pv = 0, vv = 0, cvd = 0;
            for (int i = 0; i < _n; i++)
            {
                bool sess = i >= _s0;
                var fp = _in.Fps[i];
                // ---- Merkmale bis einschließlich i
                if (fp is not null)
                {
                    _bidV[i] = fp.Bid; _askV[i] = fp.Ask;
                    if (sess)
                    {
                        foreach (var (p, bd, ak, _) in fp.Levels) { pv += p * (ak + bd); vv += ak + bd; }
                        cvd += fp.Delta;
                        R.Delta[i] = fp.Delta; R.Cvd[i] = cvd;
                        if (vv > 0) R.Vwap[i] = Math.Round(pv / vv, 2);
                    }
                }
                bool gap = i > 0 && (_b[i].OpenTime != _b[i - 1].OpenTime.AddMinutes(1) || fp is null);
                if (fp is null) chain = false;
                IReadOnlyList<HaMarker> marks = Array.Empty<HaMarker>();
                ParityBar? pb = null;
                if (chain && fp is not null && AtasTwins.Available)
                {
                    pb = ToParity(_b[i], fp, parity.Count);
                    parity.Add(pb);
                    var (thr, m, _) = ha.Evaluate(parity, parity.Count - 1);
                    R.HaEvaluable[i] = thr is not null && parity.Count >= _p.HaLookback;
                    if (R.HaEvaluable[i]) marks = m;
                    hvn.OnBarClosed(pb);
                }
                // ---- C intrabar (nur T) – Ereignisse dieser Minute vor ihrem Schluss
                if (_rx is not null) Intrabar(i, sess);
                if (!sess) continue;
                // Swings 2/2 (Session), bekannt am Schluss von i
                var newSwings = new List<(int, bool, decimal, int)>();
                if (i - 4 >= _s0)
                {
                    int j = i - 2;
                    if (L(j) < L(j - 1) && L(j) < L(j - 2) && L(j) < L(j + 1) && L(j) < L(j + 2)) newSwings.Add((j, false, L(j), i));
                    if (H(j) > H(j - 1) && H(j) > H(j - 2) && H(j) > H(j + 1) && H(j) > H(j + 2)) newSwings.Add((j, true, H(j), i));
                }
                // ---- Bestätigungen dieser Kerze (unabhängig von Reaktionen)
                var evNow = new List<CsEvidence>();
                if (pb is not null)
                    foreach (var m in marks)
                    {
                        decimal top = Math.Max(pb.Open, pb.Close), bot = Math.Min(pb.Open, pb.Close);
                        bool lw = m.Price < bot, uw = m.Price > top;
                        R.HaMarks.Add(new CsHaMark(i, m.Side, m.Price, m.Volume, m.Threshold, lw, uw));
                        bool lg = m.Side == "Sell" && lw, sh = m.Side == "Buy" && uw;
                        if (!lg && !sh) { R.Rejected.Add((i, Known(i), "A", $"HA-Marker {m.Side} {N(m.Price)} nicht im passenden Docht – zählt nicht")); continue; }
                        evNow.Add(Ev("A", lg, i, i, Known(i), m.Price, m.Price + _g - _t, RebuildNote, "1m-Schluss",
                            $"{(lg ? "Verkäufer (Bid)" : "Käufer (Ask)")} {N(m.Volume)} ≥ Schwelle {N(m.Threshold)} an {N(m.Price)} ({(lg ? "unterer" : "oberer")} Docht)", m.Volume, m.Threshold));
                    }
                foreach (var lg in new[] { true, false }) if (Divergence(i, lg) is { } e) evNow.Add(e);
                foreach (var lg in new[] { true, false }) if (NoProgress(i, lg) is { } e) evNow.Add(e);
                if (_in.Injected is not null) evNow.AddRange(_in.Injected.Where(e => e.Bar == i));
                R.Evidence.AddRange(evNow);

                // ---- Reaktionen (Reihenfolge laut Freeze)
                var active = R.Reactions.Where(r => r.Active).ToList();
                if (gap) foreach (var r in active) End(r, Known(i), "ungültig", "DATA_GAP", "Datenlücke (fehlende Minute/Footprint) – Reset");
                if (!gap && i > _s0) Touches(i);
                active = R.Reactions.Where(r => r.Active).ToList();
                foreach (var r in active)
                {
                    if (r.TouchBar < i) r.Extreme = r.Long ? Math.Min(r.Extreme, L(i)) : Math.Max(r.Extreme, H(i));
                    bool brk = r.Long ? C(i) <= r.Lo - _p.BreakTicks * _t : C(i) >= r.Hi + _p.BreakTicks * _t;
                    if (brk) End(r, Known(i), "ungültig", "ZONE_BREAK", $"Schluss {N(C(i))} ≥ {_p.BreakTicks} Ticks jenseits der Zone");
                }
                active = R.Reactions.Where(r => r.Active).ToList();
                foreach (var r in active)
                {
                    foreach (var e in evNow.Where(e => e.Long == r.Long && Linked(r, e)).OrderBy(e => Order(e.Kind)).ThenBy(e => e.Id)) Attach(r, e);
                    foreach (var e in r.Evidence.Where(e => e.RevokedAt is null && e.Bar < i))
                        if (r.Long ? C(i) <= e.Price - _p.BreakTicks * _t : C(i) >= e.PriceHi + _p.BreakTicks * _t)
                        {
                            e.RevokedAt = Known(i); e.RevokeReason = $"Schluss {N(C(i))} ≥ {_p.BreakTicks} Ticks jenseits von {N(r.Long ? e.Price : e.PriceHi)}";
                            r.Steps.Add(new(Known(i), "widerruf", $"{e.Kind} #{e.Id} widerrufen: {e.RevokeReason}"));
                        }
                    var counter = evNow.FirstOrDefault(e => e.Long != r.Long && Linked(r, e));
                    if (counter is not null) { End(r, Known(i), "ungültig", "COUNTER_SIGNAL", $"Gegensignal {counter.Kind} #{counter.Id} ({counter.Detail})"); continue; }
                    NotEvaluable(r, i);
                    Decide(r, Known(i), i, C(i), null, false);
                    if (!r.Active) continue;
                    if (r.WindowEnd is { } we && Known(i) >= we) End(r, Known(i), "abgelaufen", "WINDOW", "5-Minuten-Fenster abgelaufen");
                    else if (r.FirstConfAt is null && i - r.TouchBar >= _p.ObserveBars) End(r, Known(i), "abgelaufen", "NO_CONFIRMATION", $"keine Bestätigung binnen {_p.ObserveBars} Kerzen");
                }
                // ---- neue POIs am Schluss von i
                foreach (var (bar, high, price, conf) in newSwings)
                {
                    _swings.Add((bar, high, price, conf));
                    AddZone(high ? "swing-high" : "swing-low", high ? "Swing-Hoch" : "Swing-Tief", "2/2-Swing der Session", price - _p.LineHalfTicks * _t, price + _p.LineHalfTicks * _t,
                        _t, $"{Hm(_b[bar].OpenTime)}", Known(i), false);
                }
                if (i == _s0 + _p.OrMinutes - 1)
                {
                    decimal orh = Enumerable.Range(_s0, _p.OrMinutes).Max(H), orl = Enumerable.Range(_s0, _p.OrMinutes).Min(L);
                    AddZone("or-high", "OR-Hoch", $"Opening Range {_p.OrMinutes} min", orh - _p.LineHalfTicks * _t, orh + _p.LineHalfTicks * _t, _t, "Session", Known(i), false);
                    AddZone("or-low", "OR-Tief", $"Opening Range {_p.OrMinutes} min", orl - _p.LineHalfTicks * _t, orl + _p.LineHalfTicks * _t, _t, "Session", Known(i), false);
                }
                if (pb is not null)
                    foreach (var z in hvn.ZonesNow(null).Where(z => !z.ProfileOpen))
                    {
                        var key = $"{z.ProfileStart:yyyyMMddHHmm}-{z.Low.ToString(CultureInfo.InvariantCulture)}";
                        if (!seenHvn.Add(key)) continue;
                        AddZone("hvn", "HVN", $"HVN 30 min {Hm(z.ProfileStart)} · {RebuildNote}, ungeprüft", z.Low, z.High + _g - _t, _g, Hm(z.ProfileStart), Known(i), true);
                    }
            }
            foreach (var r in R.Reactions.Where(r => r.Active)) End(r, Known(_n - 1), "abgelaufen", "SESSION_END", "Sessionende");
        }

        private static int Order(string k) => k switch { "A" => 0, "B" => 1, "D" => 2, _ => 3 };

        private CsEvidence Ev(string kind, bool lg, int bar, int eventBar, DateTimeOffset at, decimal price, decimal priceHi, string src, string quality, string detail,
            decimal? vol = null, decimal? thr = null, long? trade = null) =>
            new() { Id = ++EvidenceId, Kind = kind, Long = lg, Bar = bar, EventBar = eventBar, KnownAt = at, Price = price, PriceHi = priceHi, Source = src, Quality = quality,
                Detail = detail, Volume = vol, Threshold = thr, TradeIndex = trade };

        private bool Linked(CsReaction r, CsEvidence e)
        {
            decimal lo = r.Lo - _p.LinkTicks * _t, hi = r.Hi + _p.LinkTicks * _t;
            return e.Bar >= r.TouchBar && e.PriceHi >= lo && e.Price <= hi;
        }

        private void Attach(CsReaction r, CsEvidence e)
        {
            if (r.WindowEnd is { } we && e.KnownAt > we) { r.Steps.Add(new(e.KnownAt, "spaet", $"{e.Kind} #{e.Id} nach Fensterende – zählt nicht")); return; }
            r.Evidence.Add(e);
            if (r.FirstConfAt is null)
            {
                r.FirstConfAt = e.KnownAt; r.WindowEnd = e.KnownAt.AddMinutes(_p.WindowMinutes);
                r.Steps.Add(new(e.KnownAt, "fenster", $"1. Bestätigung {e.Kind} → Fenster bis {Hm(r.WindowEnd.Value)}"));
            }
            var (v, raw, _, combo) = Votes(r.Evidence, e.KnownAt, r.WindowEnd);
            r.State = v >= 3 ? "3. Bestätigung" : v == 2 ? "2. Bestätigung" : "1. Bestätigung";
            r.Steps.Add(new(e.KnownAt, e.Kind, $"{e.Kind} #{e.Id}: {e.Detail} → {raw} Arten, {v} unabhängig ({combo})"));
        }

        private void NotEvaluable(CsReaction r, int i)
        {
            if (!R.HaEvaluable[i]) r.NotEvaluable.Add("A");
            if (_in.Trades is null || _rx is null || !_rx.Settled) r.NotEvaluable.Add("C");
            int from = Math.Max(_s0, i - _p.DLookback), hist = Enumerable.Range(from, i - from).Count(k => _bidV[k] is not null);
            if (hist < _p.DMinHistory || i - 3 < _s0) r.NotEvaluable.Add("D");
        }

        private void Decide(CsReaction r, DateTimeOffset t, int bar, decimal refPrice, long? trade, bool byC)
        {
            if (r.FirstConfAt is null || !r.Active) return;
            var (v, raw, rawN, combo) = Votes(r.Evidence, t, r.WindowEnd);
            foreach (var th in _thr)
            {
                if (r.SignalIds.ContainsKey(th)) continue;
                if (v < th) { if (raw >= th) r.MergeBlocked.Add(th); continue; }
                if (t >= _in.CloseOutUtc) { r.Steps.Add(new(t, "closeout", $"Schwelle {th} erreicht, aber Close-Out – kein Einstieg")); continue; }
                var ids = r.Evidence.Where(e => e.ValidAt(t) && e.KnownAt <= r.WindowEnd).Select(e => e.Id).ToList();
                var sig = new CsSignal(++SignalId, r.Id, th, r.Long, bar, t, refPrice, r.Extreme, v, raw, rawN, combo, ids, r.FirstConfAt.Value, byC, trade, r.ZoneIds, r.ZoneTypes);
                R.Signals.Add(sig); r.SignalIds[th] = sig.Id;
                r.State = "eingestiegen";
                r.Steps.Add(new(t, "signal", $"Signal {th} Bestätigungen ({combo}) → Einstieg {(trade is null ? "am nächsten Open" : "mit dem nächsten Rohtrade")}"));
            }
        }

        private void End(CsReaction r, DateTimeOffset t, string state, string reason, string text)
        {
            if (!r.Active) return;
            r.EndAt = t; r.EndReason = reason;
            if (r.SignalIds.Count == 0) r.State = state;
            r.Steps.Add(new(t, "ende", text));
        }

        // ------------------------------------------------------------------------------------------ Zonen
        private void AddZone(string type, string label, string src, decimal lo, decimal hi, decimal grid, string origin, DateTimeOffset avail, bool rebuild)
        {
            var z = new CsZone(R.Zones.Count(x => x.Id >= 0) + 1, type, label, src, lo, hi, grid, origin, avail, rebuild);
            R.Zones.Add(z); _static.Add(z);
        }

        private void SeedPrior()
        {
            void Profile(CsProfileSource? s, string pre, string name)
            {
                if (s is null) { R.Unavailable.Add($"{name}-Profil: keine abgeschlossene Vorsession mit Footprint."); return; }
                var rows = new Dictionary<decimal, decimal>();
                foreach (var (p, v) in s.VolumeByPrice) { var g = Math.Floor(p / _g) * _g; rows[g] = rows.GetValueOrDefault(g) + v; }
                var prof = SessionContext.Profile(rows.Where(x => x.Value > 0).ToDictionary(x => x.Key, x => x.Value));
                string day = s.Day.ToString("dd.MM.", CultureInfo.InvariantCulture);
                var at = _b[_s0 < _n ? _s0 : 0].OpenTime;
                void Z(string t, string l, decimal? v) { if (v is { } x) AddZone($"{pre}-{t}", $"{name} {l}", $"{name}-Profil {day} (abgeschlossen)", x, x + _g - _t, _g, day, at, false); }
                Z("poc", "POC", prof.Poc); Z("vah", "VAH", prof.Vah); Z("val", "VAL", prof.Val);
                AddZone($"{pre}-high", $"{name} Hoch", $"{name} {day}", s.High - _p.LineHalfTicks * _t, s.High + _p.LineHalfTicks * _t, _t, day, at, false);
                AddZone($"{pre}-low", $"{name} Tief", $"{name} {day}", s.Low - _p.LineHalfTicks * _t, s.Low + _p.LineHalfTicks * _t, _t, day, at, false);
            }
            Profile(_in.PrevLondon, "prev-london", "Vor-London");
            Profile(_in.PrevNy, "prev-ny", "Vor-NY");
        }

        private (decimal Lo, decimal Hi)? Band(CsZone z, int i)
        {
            if (z.Type != "vwap") return (z.Lo, z.Hi);
            return R.Vwap[i - 1] is { } v ? (v - _p.LineHalfTicks * _t, v + _p.LineHalfTicks * _t) : null;
        }

        private void Touches(int i)
        {
            var zones = _static.Where(z => z.AvailableFrom <= _b[i].OpenTime).ToList();
            if (_vwapZone is not null && i - 1 >= _s0) zones.Add(_vwapZone);
            foreach (var lg in new[] { true, false })
            {
                var hits = new List<(CsZone Z, decimal Lo, decimal Hi)>();
                foreach (var z in zones)
                {
                    if (Band(z, i) is not { } bd) continue;
                    // Wiederfreigabe: Schluss ≥ ReleaseTicks jenseits der Annäherungsseite
                    if (lg ? C(i - 1) >= bd.Hi + _p.ReleaseTicks * _t : C(i - 1) <= bd.Lo - _p.ReleaseTicks * _t) _armed[(z.Id, lg)] = true;
                    bool armed = _armed.GetValueOrDefault((z.Id, lg), true);
                    bool touch = lg ? L(i) <= bd.Hi && C(i - 1) > bd.Hi : H(i) >= bd.Lo && C(i - 1) < bd.Lo;
                    if (touch && armed) hits.Add((z, bd.Lo, bd.Hi));
                }
                // überlappende Zonen → ein Kandidat je Richtung
                var clusters = new List<List<(CsZone Z, decimal Lo, decimal Hi)>>();
                foreach (var h in hits.OrderBy(x => x.Lo).ThenBy(x => x.Z.Id))
                {
                    var c = clusters.LastOrDefault();
                    if (c is not null && h.Lo <= c.Max(x => x.Hi) + _p.LineHalfTicks * _t) c.Add(h); else clusters.Add(new() { h });
                }
                foreach (var c in clusters)
                {
                    decimal lo = c.Min(x => x.Lo), hi = c.Max(x => x.Hi);
                    foreach (var h in c) _armed[(h.Z.Id, lg)] = false;
                    if (R.Reactions.Any(r => r.Active && r.Long == lg && r.Lo <= hi + _p.LineHalfTicks * _t && r.Hi >= lo - _p.LineHalfTicks * _t)) continue;
                    var r = new CsReaction
                    {
                        Id = ++ReactionId, Long = lg, Lo = lo, Hi = hi, ZoneIds = c.Select(x => x.Z.Id).ToList(), ZoneTypes = c.Select(x => x.Z.Type).Distinct().ToList(),
                        TouchBar = i, TouchAt = Known(i), Extreme = lg ? L(i) : H(i),
                    };
                    r.Steps.Add(new(Known(i), "beruehrt", $"{(lg ? "Long" : "Short")}-Berührung {string.Join(", ", c.Select(x => x.Z.Label))} {N(lo)}–{N(hi)}"));
                    R.Reactions.Add(r);
                }
            }
        }

        // ------------------------------------------------------------------------------------------ B und D
        private CsEvidence? Divergence(int i, bool lg)
        {
            if (R.Delta[i] is not { } di || R.Cvd[i] is not { } ci) return null;
            (int Bar, bool High, decimal Price, int Confirm)? sw = null;
            for (int k = _swings.Count - 1; k >= 0; k--)
            {
                var x = _swings[k];
                if (x.High == lg || x.Confirm > i - 1) continue;
                if (x.Bar >= i - _p.SwingMaxAge && x.Bar <= i - _p.SwingMinAge) sw = x;
                break;
            }
            if (sw is not { } s || R.Delta[s.Bar] is not { } ds || R.Cvd[s.Bar] is not { } cs) return null;
            decimal under = lg ? s.Price - L(i) : H(i) - s.Price;
            if (under < _p.UndercutMinTicks * _t || under > _p.UndercutMaxTicks * _t) return null;
            bool dOk = lg ? di > ds : di < ds, cOk = lg ? ci > cs : ci < cs;
            if (!dOk && !cOk) return null;
            decimal px = lg ? L(i) : H(i);
            string what = dOk && cOk ? "Delta und CVD" : dOk ? "Delta" : "CVD";
            return Ev("B", lg, i, i, Known(i), px, px, "1m-Footprint (Delta = Ask − Bid, CVD ab Sessionbeginn)", "1m-Schluss",
                $"{(lg ? "tieferes Tief" : "höheres Hoch")} {N(px)} gegen Swing {N(s.Price)} ({Hm(_b[s.Bar].OpenTime)}), {what} {(lg ? "höher" : "tiefer")}: Δ {N(di)} vs {N(ds)}, CVD {N(ci)} vs {N(cs)}");
        }

        private CsEvidence? NoProgress(int i, bool lg)
        {
            foreach (var b in new[] { i - 1, i })
            {
                if (b - 3 < _s0 || (lg ? _dFired : _dFiredShort).Contains(b)) continue;
                var vol = lg ? _bidV : _askV;
                if (vol[b] is not { } vb) continue;
                var hist = Enumerable.Range(Math.Max(_s0, b - _p.DLookback), b - Math.Max(_s0, b - _p.DLookback)).Where(k => vol[k] is not null).Select(k => (double)vol[k]!.Value).ToList();
                if (hist.Count < _p.DMinHistory) continue;
                double mean = hist.Average(), sd = Math.Sqrt(hist.Sum(x => (x - mean) * (x - mean)) / hist.Count);
                if ((double)vb < mean + (double)_p.DZ * sd) continue;
                decimal prog = lg ? Math.Max(0m, Enumerable.Range(b - 3, 3).Min(L) - L(b)) : Math.Max(0m, H(b) - Enumerable.Range(b - 3, 3).Max(H));
                if (prog > _p.DProgressTicks * _t) continue;
                decimal mid = (H(b) + L(b)) / 2m;
                if (lg ? C(i) < mid : C(i) > mid) continue;
                (lg ? _dFired : _dFiredShort).Add(b);
                decimal px = lg ? L(b) : H(b);
                return Ev("D", lg, i, b, Known(i), px, px, "1m-Footprint (Aggressorvolumen je Minute)", "1m-Schluss",
                    $"{(lg ? "Verkäufer" : "Käufer")}-Schub {N(vb)} ≥ Ø {N((decimal)mean)} + {N(_p.DZ)}σ ({hist.Count} Kerzen) in {Hm(_b[b].OpenTime)}, Fortschritt {N(prog)} Pkt, Schluss {N(C(i))} {(lg ? "≥" : "≤")} Mitte {N(mid)}");
            }
            return null;
        }

        // ------------------------------------------------------------------------------------------ C intrabar (nur T)
        private void Intrabar(int i, bool sess)
        {
            var trades = _in.Trades!;
            var open = _b[i].OpenTime; var close = _b[i].CloseTime;
            while (_tradePtr < trades.Count && trades[_tradePtr].Timestamp < close)
            {
                int k = _tradePtr++;
                var tr = trades[k];
                if (_rx!.OnEvent(k, tr) is { } cb) _rxClosed.Add(cb);
                if (_rx.Settled && R.RxSettledAt is null) R.RxSettledAt = tr.Timestamp;
                if (!sess || tr.Timestamp < open || !_rx.Settled) continue;
                foreach (var r in R.Reactions.Where(r => r.Active && r.TouchAt <= tr.Timestamp).ToList())
                {
                    if (r.Evidence.Any(e => e.Kind == "C")) continue;
                    FlowBar? ref1 = null;
                    for (int q = _rxClosed.Count - 1; q >= 0; q--)
                    {
                        var fb = _rxClosed[q];
                        if (fb.ClosedAtTime is not { } ct || ct <= r.TouchAt) break;
                        if (r.Long ? fb.Close < fb.Open : fb.Close > fb.Open) { ref1 = fb; break; }
                    }
                    if (ref1 is null || ref1.ClosedAtEvent is not { } ce || ce >= k) continue;   // Gegenkerze vor dem Trigger-Trade bekannt
                    if (_cChecked.Contains((r.Id, ref1.Index))) continue;
                    var cur = _rx.Current;
                    decimal runDelta = cur?.Delta ?? 0m;
                    bool trig = r.Long ? tr.Price > ref1.High && runDelta > 0 : tr.Price < ref1.Low && runDelta < 0;
                    if (!trig) continue;
                    _cChecked.Add((r.Id, ref1.Index));
                    var e = Ev("C", r.Long, i, i, tr.Timestamp, ref1.Low, ref1.High, $"4RxV Periode {_p.RxPeriod}, Scale {_in.RxScale} (echte Rohtrades)", "intrabar",
                        $"Rohtrade #{k} {N(tr.Price)} {(r.Long ? ">" : "<")} {(r.Long ? "Hoch" : "Tief")} {N(r.Long ? ref1.High : ref1.Low)} der Gegenkerze #{ref1.Index} ({Hm(ref1.Start)}), laufendes Delta {N(runDelta)}",
                        trade: k);
                    R.Evidence.Add(e);
                    if (!Linked(r, e)) { r.Steps.Add(new(e.KnownAt, "C", $"C #{e.Id}: Gegenkerze außerhalb der Zone – zählt nicht")); continue; }
                    Attach(r, e);
                    if (r.WindowEnd is { } we && e.KnownAt > we) continue;
                    Decide(r, tr.Timestamp, i, tr.Price, k, true);
                }
            }
            R.RxBars = _rxClosed.Count;
        }

        private ParityBar ToParity(Candle c, MinuteFootprint fp, int idx)
        {
            decimal G(decimal p) => Math.Floor(p / _g) * _g;
            var lv = new SortedDictionary<decimal, ParityLevel>();
            foreach (var (p, bid, ask, k) in fp.Levels)
            {
                var g = G(p);
                var o = lv.GetValueOrDefault(g);
                lv[g] = o is null ? new ParityLevel(bid, ask, bid + ask, k) : new ParityLevel(o.Bid + bid, o.Ask + ask, o.Volume + bid + ask, o.Trades + k);
            }
            return new ParityBar(idx, c.OpenTime, c.CloseTime.AddTicks(-1), true, G(c.Open), G(c.High), G(c.Low), G(c.Close), fp.Ask + fp.Bid, fp.Delta, fp.Delta, fp.Delta, lv);
        }
    }
}
