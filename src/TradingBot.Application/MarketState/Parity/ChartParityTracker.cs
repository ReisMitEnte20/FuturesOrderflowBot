using TradingBot.Domain.Models;

namespace TradingBot.Application.MarketState.Parity;

/// <summary>Arbeitsplatz-Einstellungen je Sicht (Trading321, gespeichert 27.11.2026 06:13).</summary>
public sealed record ViewParityConfig(string View, string AtasChart, int HvnMinutes, string ProfilePeriod, bool MaxLevelByTrades)
{
    public static readonly ViewParityConfig R4 = new("rangeXV", "MNQ 4RXV", 15, "m15", true);
    public static readonly ViewParityConfig M5 = new("5m", "MNQ 5m", 60, "Woche", false);
    public static readonly ViewParityConfig M1 = new("1m", "MNQ 1m", 30, "m15 (ausgeblendet)", false);
}

/// <summary>Heavy-Absorption-Marker mit erster Sichtung (Ereignis/Zeit) und Änderungen während der offenen Bar.</summary>
public sealed record HaSighting(int Bar, DateTimeOffset BarStart, string Side, decimal FirstPrice, decimal LastPrice, decimal LastVolume, long FirstEvent,
    DateTimeOffset FirstSeen, bool AfterItsBar, bool Final, bool Disappeared, int Changes);

/// <summary>
/// Paritätszustand EINER Sicht, fortgeschrieben bei jedem Ereignis aus den Bars des Bots. Liefert die Werte, die die Strategie
/// am Entscheidungspunkt tatsächlich lesen kann – jeweils mit Status (verfügbar / vorläufig / fehlt + Grund).
/// </summary>
public sealed class ChartParityTracker
{
    public ViewParityConfig Config { get; }
    private readonly decimal _tick;
    private readonly HeavyAbsorptionRule _ha = new();
    private readonly HvnProfileModel _hvn;
    private readonly CandleSessionModel _session;
    private readonly PeriodProfileModel _profile;
    private readonly List<ParityBar> _closed = new();
    private readonly List<(int Count, decimal Sum, decimal SumSq)> _haStats = new();
    private readonly Dictionary<(int Bar, string Side), HaSighting> _haSeen = new();
    private DateTimeOffset? _dataStart;

    public ChartParityTracker(ViewParityConfig cfg, decimal tickSize, Func<DateTimeOffset, DateTimeOffset> sessionStartOf, string sessionRule)
    {
        Config = cfg; _tick = tickSize;
        _hvn = new HvnProfileModel(tickSize) { TimeFrameMinutes = cfg.HvnMinutes };
        _session = new CandleSessionModel(sessionStartOf, sessionRule);
        _profile = cfg.ProfilePeriod.StartsWith("Woche", StringComparison.Ordinal)
            ? new PeriodProfileModel("Woche (Mo 00:00 UTC, vermutet)", PeriodProfileModel.Week)
            : new PeriodProfileModel("15 min", t => PeriodProfileModel.Minutes(t, 15));
    }

    public IReadOnlyList<ParityBar> ClosedBars => _closed;
    public IReadOnlyCollection<HaSighting> HaSightings => _haSeen.Values;

    /// <summary>Nach dem Fortschreiben der Bars dieses Ereignisses aufrufen.</summary>
    public void OnEvent(BarBuilder b, long ev, MarketTick t)
    {
        _dataStart ??= t.Timestamp;
        if (b.ClosedOnLastEvent && b.LastClosed is { } lc)
        {
            var pb = ParityBar.From(lc);
            _closed.Add(pb);
            _haStats.Add(Stats(pb.Levels.Values.Select(l => (l.Bid, l.Ask))));
            _hvn.OnBarClosed(pb);
            _session.OnBarClosed(pb, _dataStart.Value);
            _profile.OnBarClosed(pb, _dataStart.Value);
            // Endgültige HA-Marker der geschlossenen Bar (exakte Regel auf der geschlossenen Bar)
            var (_, markers, _) = _ha.Evaluate(_closed, _closed.Count - 1);
            Note(markers, pb.Index, pb.Start, ev, t.Timestamp, final: true);
        }
        if (b.Current is { } cur)
        {
            _hvn.Touch(new ParityBar(cur.Index, cur.Start, cur.LastTime, false, cur.Open, cur.High, cur.Low, cur.Close, 0, 0, 0, 0,
                new Dictionary<decimal, ParityLevel>()), t.Timestamp);
            LiveHa(cur, ev, t.Timestamp);
        }
    }

    private static (int, decimal, decimal) Stats(IEnumerable<(decimal Bid, decimal Ask)> lv)
    {
        int n = 0; decimal s = 0, q = 0;
        foreach (var (bid, ask) in lv)
        {
            if (ask > 0) { n++; s += ask; q += ask * ask; }
            if (bid > 0) { n++; s += bid; q += bid * bid; }
        }
        return (n, s, q);
    }

    /// <summary>Laufende Bar: Schwelle inkrementell (Summen der letzten L−1 geschlossenen Bars + aktuelle Bar), Marker nach exakter Regel.</summary>
    private void LiveHa(FlowBar cur, long ev, DateTimeOffset at)
    {
        int i = _closed.Count;   // Index der offenen Bar in der Folge dieser Sicht
        if (i + 1 < _ha.Lookback) return;
        var (n, s, q) = Stats(cur.Footprint.Values.Select(f => (f.Bid, f.Ask)));
        for (int k = Math.Max(0, i - _ha.Lookback + 1); k < i; k++) { n += _haStats[k].Count; s += _haStats[k].Sum; q += _haStats[k].SumSq; }
        if (n < 2) return;
        decimal mean = s / n, var = Math.Max(0, q / n - mean * mean);
        decimal thr = mean + (decimal)Math.Sqrt((double)var) * _ha.StdevMultiplier;
        var lv = new SortedDictionary<decimal, ParityLevel>();
        foreach (var (p, f) in cur.Footprint) lv[p] = new ParityLevel(f.Bid, f.Ask, f.Bid + f.Ask, 0);
        var pb = new ParityBar(cur.Index, cur.Start, cur.LastTime, false, cur.Open, cur.High, cur.Low, cur.Close, cur.Volume, cur.Delta, cur.MaxDelta, cur.MinDelta, lv);
        var markers = _ha.Markers(pb, cur.Index, thr);
        Note(markers, cur.Index, cur.Start, ev, at, final: false);
        foreach (var side in new[] { "Buy", "Sell" })
            if (_haSeen.TryGetValue((cur.Index, side), out var h) && !h.Disappeared && markers.All(m => m.Side != side))
                _haSeen[(cur.Index, side)] = h with { Disappeared = true, Changes = h.Changes + 1 };
    }

    private void Note(IReadOnlyList<HaMarker> markers, int bar, DateTimeOffset barStart, long ev, DateTimeOffset at, bool final)
    {
        foreach (var m in markers)
        {
            var key = (bar, m.Side);
            if (!_haSeen.TryGetValue(key, out var h))
                _haSeen[key] = new HaSighting(bar, barStart, m.Side, m.Price, m.Price, m.Volume, ev, at, final, final, false, 0);
            else
                _haSeen[key] = h with
                {
                    LastPrice = m.Price, LastVolume = m.Volume, Final = final, Disappeared = false,
                    Changes = h.Changes + (h.LastPrice != m.Price || h.Disappeared ? 1 : 0)
                };
        }
        if (final)
            foreach (var side in new[] { "Buy", "Sell" })
                if (_haSeen.TryGetValue((bar, side), out var h) && markers.All(m => m.Side != side))
                    _haSeen[(bar, side)] = h with { Final = true, Disappeared = true };
    }

    /// <summary>Alle Ausgaben dieser Sicht, wie sie die Strategie jetzt lesen kann.</summary>
    public IReadOnlyDictionary<string, ParityValue> Values(BarBuilder b)
    {
        var v = new SortedDictionary<string, ParityValue>(StringComparer.Ordinal);
        var ds = _dataStart ?? DateTimeOffset.MinValue;
        ParityBar? open = b.Current is { } c ? ParityBar.From(c) : null;
        ParityBar? last = _closed.Count > 0 ? _closed[^1] : null;
        foreach (var (name, bar) in new[] { ("offen", open), ("geschlossen", last) })
        {
            if (bar is null) { v[$"bar.{name}"] = ParityValue.Lacks(name == "offen" ? "keine offene Bar" : "noch keine geschlossene Bar"); continue; }
            v[$"bar.{name}"] = ParityValue.Ok($"#{bar.Index} {P.T(bar.Start)}–{P.T(bar.LastTime)} O {P.N(bar.Open)} H {P.N(bar.High)} L {P.N(bar.Low)} C {P.N(bar.Close)}");
            v[$"bar.{name}.delta"] = ParityValue.Ok($"Δ {P.N(bar.Delta)} · maxΔ {P.N(bar.MaxDelta)} · minΔ {P.N(bar.MinDelta)} · Vol {P.N(bar.Volume)}");
            v[$"bar.{name}.maxlevel"] = Config.MaxLevelByTrades ? MaxLevel.ByTrades(bar) : MaxLevel.ByVolume(bar);
        }
        var (vwap, cvd, prev) = _session.Values(open, ds);
        v["vwap"] = vwap; v["cvd"] = cvd; v["daily.vortag"] = prev;
        var (vwc, cvc, _) = _session.Values(null, ds);   // Stand bis einschließlich der letzten geschlossenen Bar (Vergleich je Bar)
        v["vwap.bis_geschlossen"] = vwc; v["cvd.bis_geschlossen"] = cvc;
        v["profil"] = _profile.Values(open, ds);
        // Heavy Absorption: Marker der letzten 30 Bars + laufende Bar (mit erster Sichtung)
        int cut = (open?.Index ?? last?.Index ?? 0) - 30;
        var ha = _haSeen.Values.Where(h => h.Bar >= cut && !(h.Final && h.Disappeared)).OrderBy(h => h.Bar).ThenBy(h => h.Side).ToList();
        int need = _ha.Lookback - (_closed.Count + (open is null ? 0 : 1));
        v["ha.marker"] = !AtasTwins.Available ? ParityValue.Lacks(AtasTwins.MissingReason) : need > 0 ? ParityValue.Lacks($"Vorgeschichte unvollständig: {_ha.Lookback - need} von {_ha.Lookback} Bars dieser Sicht")
            : ParityValue.Ok(ha.Count == 0 ? "keine Marker in den letzten 30 Bars"
                : string.Join(" | ", ha.Select(h => $"#{h.Bar} {h.Side} @{P.N(h.LastPrice)} Vol {P.N(h.LastVolume)} erstmals {P.T(h.FirstSeen)}{(h.Final ? "" : " (Bar offen)")}{(h.Disappeared ? " (verschwunden)" : "")}")),
                "Nachbau (privates Modul; Lookback 100, Faktor 2,0, nur Docht)");
        var zones = _hvn.ZonesNow(open);
        int curIdx = open?.Index ?? last?.Index ?? 0;
        var shown = zones.Where(z => (z.ProfileOpen || z.EndBar >= curIdx - _hvn.MaxBarsBack) && (!z.Touched || (z.TouchBar is { } tb && tb >= cut)))
            .OrderBy(z => z.ProfileStart).ThenBy(z => z.Low).ToList();
        v["hvn.zonen"] = !_hvn.Available ? ParityValue.Lacks(AtasTwins.MissingReason) : zones.Count == 0 ? ParityValue.Lacks("noch kein Profil")
            : ParityValue.Ok(string.Join(" | ", shown.Select(z => $"{P.N(z.Low)}–{P.N(z.High)} ab {z.ProfileStart:HH:mm}{(z.ProfileOpen ? " (Profil offen)" : "")}{(z.ContainsPoc ? " POC" : "")}{(z.Touched ? $" berührt #{z.TouchBar} {P.T(z.FirstTouchTime!.Value)}" : "")}")),
                $"Nachbau (privates Modul; Profil {Config.HvnMinutes} min, HVN 70 %, Drop-off 80 %, min. 5 Ticks, Lücke 3, Berührung nach 5 Bars)");
        v["delta.absorptionspunkte"] = ParityValue.Lacks("Nachbau ausstehend (Regel des ATAS-Delta-Indikators nur teilweise ermittelt)");
        v["supertrend"] = ParityValue.Lacks("Nachbau ausstehend (ATR-Variante des ATAS-Indikators noch nicht geprüft)");
        v["imbalance"] = ParityValue.Lacks("Nachbau ausstehend (im Chart ausgeblendet)");
        return v;
    }
}

/// <summary>Paritätszustand aller drei Sichten (5m, 1m, rangeXV) – gefüttert aus EINER Ereignisfolge.</summary>
public sealed class ParityHub
{
    public ChartParityTracker M5 { get; }
    public ChartParityTracker M1 { get; }
    public ChartParityTracker R4 { get; }
    public string SessionRule { get; }

    public ParityHub(decimal tickSize, Func<DateTimeOffset, DateTimeOffset>? sessionStartOf = null, string? sessionRule = null)
    {
        var f = sessionStartOf ?? CandleSessionModel.CmeSessionStart;
        SessionRule = sessionRule ?? "Sessionbeginn angenommen 17:00 America/Chicago (CME); ATAS-Vorlage Id 7 nicht ermittelt";
        M5 = new ChartParityTracker(ViewParityConfig.M5, tickSize, f, SessionRule);
        M1 = new ChartParityTracker(ViewParityConfig.M1, tickSize, f, SessionRule);
        R4 = new ChartParityTracker(ViewParityConfig.R4, tickSize, f, SessionRule);
    }
}
