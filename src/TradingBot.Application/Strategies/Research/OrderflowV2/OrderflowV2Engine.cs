using System.Globalization;
using TradingBot.Application.MarketState.Parity;
using TradingBot.Application.Strategies.Research.SmartPoi;
using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research.OrderflowV2;

// Smart Orderflow V2 (docs/SMART_ORDERFLOW_V2_RULES.md, Abschnitte 3–5). Nutzt das Ergebnis der Smart-POI-Engine (Zonen mit Ereignissen,
// Swings, Merkmale je Kerze) und rekonstruiert den Zonenzustand an Kerze i nur aus Mitgliedern/Ereignissen mit Kerzenindex < i.
// Signale am 1m-Schluss; Einstieg erst zum Open der nächsten Kerze (Simulator). Fehlende Daten = „n. a.“, nie „nein“. Nur Signale – keine Orders.

public sealed record OfItem(string Key, string Name, string Status, string? Value, string Direction, string Origin, string KnownAt);
public sealed record V2Zone(string Id, bool Dynamic, decimal Low, decimal High, int Priority, IReadOnlyList<string> Types, IReadOnlyList<string> Sources, int Members,
    string? CreatedAt, string? FirstAvailable, int PriorTouches, int PriorReactions, decimal? BestPriorReaction, int PriorBreaks, string? InvalidatedAt, string? InvalidReason,
    decimal? OppDistance);
public sealed record V2Fact(string Name, string Text, string Result);
public sealed record V2Signal(int Id, string Strategy, string Variant, string Session, string Day, bool Long, int Bar, DateTimeOffset DecidedAt, decimal RefPrice,
    decimal Stop, decimal? OppTarget, string Regime, V2Zone Zone, IReadOnlyList<OfItem> Orderflow, IReadOnlyList<V2Fact> Facts, bool DataGap, decimal? Atr);

/// <summary>Feste Parameter (vor dem Lauf). Abweichungen nur für beschreibende Sensitivität.</summary>
public sealed record V2Params(decimal S2SwingTolAtr = 0.25m, int S2SwingLookback = 30, int S3TouchBars = 3, decimal S4VolMult = 1.5m, decimal S4RoomR = 1.5m,
    int S4MaxBarsToRetest = 5);

/// <summary>Zonenzustand an Kerze i (nur Wissen vor i).</summary>
public sealed record ZoneSnap(SpZone Z, decimal Low, decimal High, IReadOnlyList<SpMember> Members, int Touches, int Reactions, decimal? BestReaction, int Breaks, int LastBreakDir);

public static class OrderflowV2Engine
{
    public static readonly (string Id, string Label)[] Strategies =
    {
        ("S1", "S1 NY POC Reaction"), ("S2", "S2 Absorption Trap Reversal"), ("S3", "S3 Trend Continuation"), ("S4", "S4 Breakout Acceptance"),
    };
    public static readonly string[] S2Variants = { "voll", "ha", "div" };
    public static readonly string[] S3Variants = { "any", "vwap", "hvn", "retest" };
    public static readonly string[] S4Variants = { "voll", "ohne-volumen", "ohne-delta" };
    public static readonly (string Key, string Name)[] Indicators =
    {
        ("ha", "Heavy Absorption"), ("hvn", "HVN in der Zone"), ("imbalance", "Stacked Imbalance (Bid×Ask)"), ("delta", "Delta"), ("delta-div", "Delta-Divergenz"),
        ("cvd-div", "CVD-Divergenz"), ("delta-flip", "Delta-Flip"), ("vol-spike", "Volumenspitze"), ("exhaustion", "Exhaustion"),
        ("no-progress", "Aggressive Orders ohne Fortschritt"), ("momentum", "Momentum-Shift"),
    };

    private static readonly HashSet<string> P1 = new() { "prev-ny-poc", "prev-ny-vah", "prev-ny-val", "prev-london-poc", "prev-london-vah", "prev-london-val", "dev-vah", "dev-val" };
    private static readonly HashSet<string> P2 = new()
    {
        "hvn", "prev-ny-lvn", "prev-london-lvn", "composite-lvn", "vwap", "vwap+1", "vwap-1", "vwap+2", "vwap-2", "or-high", "or-low",
        "prev-ny-high", "prev-ny-low", "prev-london-high", "prev-london-low",
    };

    /// <summary>Priorität eines POI-Typs (1 = höchste).</summary>
    public static int PriorityOf(string type) => P1.Contains(type) ? 1 : P2.Contains(type) ? 2 : 3;

    /// <summary>Quelle eines POI-Typs: mehrere Typen derselben Messung zählen als eine Quelle (unabhängige Konfluenz).</summary>
    public static string SourceOf(string type) => type switch
    {
        _ when type.StartsWith("prev-ny-", StringComparison.Ordinal) || type.StartsWith("ny-", StringComparison.Ordinal) => "vor-ny",
        _ when type.StartsWith("prev-london-", StringComparison.Ordinal) || type.StartsWith("london-", StringComparison.Ordinal) => "vor-london",
        _ when type.StartsWith("composite-", StringComparison.Ordinal) => "composite",
        "dev-poc" or "dev-vah" or "dev-val" or "hvn" => "session-volumen",
        _ when type.StartsWith("vwap", StringComparison.Ordinal) || type.StartsWith("avwap", StringComparison.Ordinal) => "vwap",
        "or-high" or "or-low" => "opening-range",
        "ha-sell" or "ha-buy" or "delta-reaction" or "vol-no-progress" => "orderflow",
        _ => "struktur",
    };

    /// <summary>Alle Signale S2–S4 einer Session (ein Signal je Strategie, Variante, Zone und Episode).</summary>
    /// <param name="candidates">Optional: Setup-Kandidaten je „Strategie-Variante“ (jede erfüllte Richtung je Kerze, vor Episoden-Deduplizierung) – nur Zählung.</param>
    public static List<V2Signal> Run(V2Context ctx, ref int id, V2Params? p = null, Dictionary<string, int>? notEvaluable = null, Dictionary<string, int>? candidates = null)
        => ctx.Signals(ref id, p ?? new V2Params(), notEvaluable, candidates);
}

/// <summary>Kausale Sicht auf eine Session für V2: Zonen-Snapshots, Orderflow-Merkmale, Strategien S2–S4.</summary>
public sealed class V2Context
{
    private readonly SpInput _in;
    private readonly SpSessionResult _r;
    private readonly IReadOnlyList<Candle> _b;
    private readonly SpFeatures _f;
    private readonly decimal _tick, _grid;
    private readonly List<ZoneSnap>?[] _snaps;
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE"), Inv = CultureInfo.InvariantCulture;
    private static string N(decimal d) => d.ToString("0.##", De);
    private static string Hm(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm", Inv);
    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss'Z'", Inv);

    public RegimeState[] Regimes { get; }
    public SpSessionResult Result => _r;
    public SpInput Input => _in;

    public V2Context(SpInput inp, SpSessionResult r, RegimeState[] regimes)
    {
        _in = inp; _r = r; _b = inp.Bars; _f = r.F; _tick = inp.Tick; _grid = inp.Grid; Regimes = regimes;
        _snaps = new List<ZoneSnap>?[_b.Count + 1];
    }

    private decimal O(int i) => _b[i].Open;
    private decimal H(int i) => _b[i].High;
    private decimal L(int i) => _b[i].Low;
    private decimal C(int i) => _b[i].Close;
    private decimal PrevClose(int t) => t > 0 ? C(t - 1) : O(0);
    private bool Ov(int t, decimal lo, decimal hi) => H(t) >= lo && L(t) <= hi;

    // ------------------------------------------------------------------------------------------------ Zonen an Kerze i
    /// <summary>Zonen, die an Kerze i (vor ihrem Schluss) bekannt und gültig sind – Grenzen und Historie nur aus Wissen &lt; i.</summary>
    public List<ZoneSnap> ZonesAt(int i)
    {
        if (_snaps[i] is { } c) return c;
        var res = new List<ZoneSnap>();
        foreach (var z in _r.Zones)
        {
            if (z.CreatedBar >= i || (z.InvalidBar is { } ib && ib < i)) continue;
            var ms = z.Members.Where(m => m.KnownBar < i).ToList();
            if (ms.Count == 0) continue;
            int touches = 0, breaks = 0, lastDir = 0;
            foreach (var e in z.Events)
            {
                if (e.Bar >= i) continue;
                if (e.Kind == "Berührung") touches++;
                else if (e.Kind == "Durchbruch") { breaks++; lastDir = e.Bar >= 0 && C(e.Bar) > e.High ? 1 : -1; }
            }
            var rx = z.Reactions.Where(x => x.Bar < i).ToList();
            res.Add(new ZoneSnap(z, ms.Min(m => m.Low), ms.Max(m => m.High), ms, touches, rx.Count, rx.Count > 0 ? rx.Max(x => x.Strength) : null, breaks, lastDir));
        }
        return _snaps[i] = res;
    }

    /// <summary>Nächste bekannte Gegenzone (Kante) jenseits des Preises; null = keine bekannt.</summary>
    public decimal? NextOpposite(int i, bool lg, decimal price, string? excludeId)
    {
        decimal? best = null;
        foreach (var z in ZonesAt(i))
        {
            if (z.Z.Id == excludeId) continue;
            if (lg && z.Low > price) best = best is { } b ? Math.Min(b, z.Low) : z.Low;
            if (!lg && z.High < price) best = best is { } b2 ? Math.Max(b2, z.High) : z.High;
        }
        return best;
    }

    private IEnumerable<SpDynLevel> DynOverlapping(int i, decimal lo, decimal hi) =>
        i < _r.Dynamic.Length && _r.Dynamic[i] is { } ds ? ds.Where(d => d.Value + 2 * _tick >= lo && d.Value - 2 * _tick <= hi) : Enumerable.Empty<SpDynLevel>();

    /// <summary>Zonenbeschreibung für das Journal (Priorität, Quellen, Historie, Abstand zur Gegenzone).</summary>
    public V2Zone Describe(int i, bool lg, ZoneSnap? z, string id, decimal lo, decimal hi, IEnumerable<string> extraTypes, bool dynamic, bool overlap = false)
    {
        var types = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var t in extraTypes) types.Add(t);
        if (z is not null) foreach (var m in z.Members) types.Add(m.Type);
        foreach (var d in DynOverlapping(i, lo, hi)) types.Add(d.Type);
        if (dynamic || overlap) foreach (var o in ZonesAt(i)) if (o.High >= lo && o.Low <= hi) foreach (var m in o.Members) types.Add(m.Type);
        var sources = types.Select(OrderflowV2Engine.SourceOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        int prio = types.Count > 0 ? types.Min(OrderflowV2Engine.PriorityOf) : 3;
        decimal? opp = NextOpposite(i, lg, C(i), z?.Z.Id) is { } o2 ? Math.Abs(o2 - C(i)) : null;
        string? created = z is null ? null : z.Z.CreatedBar < 0 ? "vor Sessionbeginn" : Iso(_b[z.Z.CreatedBar].CloseTime);
        string? avail = z is null ? null : z.Z.CreatedBar < 0 ? Iso(_b[0].OpenTime) : z.Z.CreatedBar + 1 < _b.Count ? Iso(_b[z.Z.CreatedBar + 1].OpenTime) : null;
        // Invalidierung: am Signal nur die Regel – der spätere Zeitpunkt wäre Zukunftswissen (Präfix-Test)
        string? inv = z?.Z.InvalidBar is { } ib && ib < i && ib >= 0 ? Iso(_b[ib].CloseTime) : null;
        return new V2Zone(id, dynamic, lo, hi, prio, types.ToList(), sources, z?.Members.Count ?? 1, created, avail, z?.Touches ?? 0, z?.Reactions ?? 0, z?.BestReaction,
            z?.Breaks ?? 0, inv, z is null ? null : "ungültig ab 2. Durchbruch oder 5. Berührung", opp);
    }

    // ------------------------------------------------------------------------------------------------ Orderflow-Merkmale (Formeln = B1–B9)
    private SpSwing? RefSwing(int i, bool low)
    {
        for (int k = _r.Swings.Count - 1; k >= 0; k--)
        {
            var s = _r.Swings[k];
            if (s.High == low || s.ConfirmBar > i - 1) continue;
            return s.Bar >= i - 30 ? s : null;
        }
        return null;
    }

    public bool? Ha(int i, bool lg, decimal lo, decimal hi) =>
        !_f.HaEvaluable[i] ? null : _f.Ha[i].Any(m => m.Side == (lg ? "Sell" : "Buy") && m.Price >= lo - _grid && m.Price <= hi + _grid);

    public bool? DeltaDiv(int i, bool lg)
    {
        if (i < 1) return null;
        var r = RefSwing(i, lg);
        if (r is null || _f.Delta[i] is not { } d || _f.Delta[r.Bar] is not { } dr) return null;
        return lg ? L(i) < r.Price && d > dr && dr < 0 : H(i) > r.Price && d < dr && dr > 0;
    }

    public bool? CvdDiv(int i, bool lg)
    {
        if (i < 1) return null;
        var r = RefSwing(i, lg);
        if (r is null || _f.Cvd[i] is not { } c || _f.Cvd[r.Bar] is not { } cr) return null;
        return lg ? L(i) < r.Price && c > cr : H(i) > r.Price && c < cr;
    }

    private bool? Flip(int i, bool lg)
    {
        if (i < 30 || _f.Delta[i] is not { } d || _f.Delta[i - 1] is not { } dp || !Enumerable.Range(i - 30, 30).All(k => _f.Delta[k] is not null)) return null;
        var xs = Enumerable.Range(i - 30, 30).Select(k => Math.Abs(_f.Delta[k]!.Value)).OrderBy(x => x).ToList();
        decimal p60 = xs[(int)Math.Ceiling(0.6 * xs.Count) - 1];
        return (lg ? d > 0 && dp < 0 : d < 0 && dp > 0) && Math.Abs(d) >= p60;
    }

    private bool? NoProgress(int i, bool lg)
    {
        if (_f.VolMean20[i] is not { } m || _f.Volume[i] is not { } v || v <= 0) return null;
        decimal rng = H(i) - L(i), body = C(i) - O(i);
        bool side = lg ? _f.Bid[i]!.Value >= 0.55m * v && body >= -0.25m * rng : _f.Ask[i]!.Value >= 0.55m * v && body <= 0.25m * rng;
        return v >= 1.5m * m && side && rng <= _f.Atrz[i];
    }

    private bool? Stacked(int i, bool lg)
    {
        if (_in.Fps[i] is not { } fp || _f.Volume[i] is null) return null;
        var bid = new Dictionary<decimal, decimal>(); var ask = new Dictionary<decimal, decimal>();
        foreach (var (p, b, a, _) in fp.Levels) { bid[p] = bid.GetValueOrDefault(p) + b; ask[p] = ask.GetValueOrDefault(p) + a; }
        var hits = new List<decimal>();
        foreach (var p in fp.Levels.Select(x => x.Price).Distinct().OrderBy(x => x))
        {
            bool ok = lg ? ask.GetValueOrDefault(p) >= 10 && ask.GetValueOrDefault(p) >= 3 * bid.GetValueOrDefault(p - _tick)
                         : bid.GetValueOrDefault(p) >= 10 && bid.GetValueOrDefault(p) >= 3 * ask.GetValueOrDefault(p + _tick);
            if (ok) hits.Add(p);
        }
        int run = 0, best = 0;
        for (int k = 0; k < hits.Count; k++) { run = k > 0 && hits[k] - hits[k - 1] == _tick ? run + 1 : 1; best = Math.Max(best, run); }
        return best >= 3;
    }

    private bool? Exhaustion(int i, bool lg)
    {
        if (i < 3 || _f.Bid[i] is null || _f.Bid[i - 1] is null || _f.Bid[i - 2] is null) return null;
        if (lg)
            return L(i - 2) <= L(i - 3) && L(i - 1) <= L(i - 2) && L(i) <= L(i - 1) && _f.Bid[i - 2] > _f.Bid[i - 1] && _f.Bid[i - 1] > _f.Bid[i]
                && H(i) - L(i) < H(i - 2) - L(i - 2) && L(i) >= L(i - 1) - _tick;
        return H(i - 2) >= H(i - 3) && H(i - 1) >= H(i - 2) && H(i) >= H(i - 1) && _f.Ask[i - 2] > _f.Ask[i - 1] && _f.Ask[i - 1] > _f.Ask[i]
            && H(i) - L(i) < H(i - 2) - L(i - 2) && H(i) <= H(i - 1) + _tick;
    }

    private bool? Spike(int i) => _f.VolMean20[i] is { } m && _f.Volume[i] is { } v ? v >= 2m * m : null;

    private bool? Momentum(int i, bool lg)
    {
        if (i < 2 || _f.Delta[i] is not { } d) return null;
        return lg ? C(i) > Math.Max(H(i - 1), H(i - 2)) && d > 0 : C(i) < Math.Min(L(i - 1), L(i - 2)) && d < 0;
    }

    /// <summary>Alle Orderflow-Merkmale an Kerze i für Richtung lg und Zone [lo, hi] – mit Wert, Richtung, Herkunft und erstem bekannten Zeitpunkt.</summary>
    public List<OfItem> Evidence(int i, bool lg, decimal lo, decimal hi, IReadOnlyCollection<string> zoneTypes)
    {
        string at = Iso(_b[i].CloseTime), dir = lg ? "Long" : "Short";
        static string S(bool? x) => x is null ? "n. a." : x.Value ? "ja" : "nein";
        var res = new List<OfItem>();
        var ha = Ha(i, lg, lo, hi);
        var haMarks = _f.Ha[i].Where(m => m.Side == (lg ? "Sell" : "Buy")).ToList();
        res.Add(new("ha", "Heavy Absorption", S(ha), haMarks.Count > 0 ? string.Join(", ", haMarks.Select(m => $"{N(m.Volume)} @ {N(m.Price)}")) : _f.HaThreshold[i] is { } th ? $"Schwelle {N(Math.Round(th, 1))}" : null,
            dir, AtasTwins.Available ? "1m-Footprint, privates Modul" : AtasTwins.MissingReason, at));
        res.Add(new("hvn", "HVN in der Zone", AtasTwins.Available ? (zoneTypes.Contains("hvn") ? "ja" : "nein") : "n. a.", null, "neutral",
            AtasTwins.Available ? "30-min-Profil der Session, privates Modul" : AtasTwins.MissingReason, at));
        res.Add(new("imbalance", "Stacked Imbalance (Bid×Ask)", S(Stacked(i, lg)), null, dir, "1m-Footprint (≥ 3 Rohpreise 3:1 diagonal)", at));
        bool? dl = _f.Delta[i] is { } d ? (lg ? d > 0 : d < 0) : null;
        res.Add(new("delta", "Delta", S(dl), _f.Delta[i] is { } d2 ? N(d2) : null, _f.Delta[i] is { } d3 ? (d3 > 0 ? "Long" : d3 < 0 ? "Short" : "neutral") : "n. a.", "1m-Footprint (Ask − Bid)", at));
        var rs = RefSwing(i, lg);
        res.Add(new("delta-div", "Delta-Divergenz", S(DeltaDiv(i, lg)), rs is null ? null : $"Ref. {N(rs.Price)} ({Hm(_b[rs.Bar].OpenTime)})", dir, "1m-Footprint + bestätigter Swing", at));
        res.Add(new("cvd-div", "CVD-Divergenz", S(CvdDiv(i, lg)), _f.Cvd[i] is { } cv ? $"CVD {N(cv)}" : null, dir, "kumuliertes Delta der Session + bestätigter Swing", at));
        res.Add(new("delta-flip", "Delta-Flip", S(Flip(i, lg)), null, dir, "Delta i vs. i−1, ≥ 60. Perzentil der 30 Vorkerzen", at));
        res.Add(new("vol-spike", "Volumenspitze", S(Spike(i)), _f.VolMean20[i] is { } m ? $"{N(_f.Volume[i] ?? 0)} vs. Ø20 {N(Math.Round(m, 0))}" : null, "neutral", "1m-Volumen ≥ 2 × Mittel20", at));
        res.Add(new("exhaustion", "Exhaustion", S(Exhaustion(i, lg)), null, dir, "3 Kerzen, fallendes Bid/Ask-Volumen, kleinere Spanne", at));
        res.Add(new("no-progress", "Aggressive Orders ohne Fortschritt", S(NoProgress(i, lg)), null, dir, "Volumen ≥ 1,5 × Ø20, ≥ 55 % Gegenseite, Spanne ≤ ATRz", at));
        res.Add(new("momentum", "Momentum-Shift", S(Momentum(i, lg)), null, dir, "Schluss jenseits 2 Vorkerzen, Delta in Richtung", at));
        return res;
    }

    // ------------------------------------------------------------------------------------------------ Signale
    private bool DataGap(int i)
    {
        for (int k = Math.Max(0, i - 4); k <= i; k++) if (_in.Fps[k] is null) return true;
        return i > 0 && _b[i].OpenTime - _b[i - 1].OpenTime > TimeSpan.FromMinutes(1);
    }

    private sealed record Hit(string ZoneKey, int Episode, ZoneSnap? Zone, decimal Lo, decimal Hi, bool Dynamic, string[] ExtraTypes, decimal Stop, List<V2Fact> Facts);

    internal List<V2Signal> Signals(ref int id, V2Params p, Dictionary<string, int>? na, Dictionary<string, int>? candidates = null)
    {
        var res = new List<V2Signal>();
        var used = new HashSet<(string, string, string, int)>();
        void Na(string key) { if (na is not null) na[key] = na.GetValueOrDefault(key) + 1; }
        for (int i = 3; i < _b.Count; i++)
        {
            foreach (var (sid, variants) in new[] { ("S2", OrderflowV2Engine.S2Variants), ("S3", OrderflowV2Engine.S3Variants), ("S4", OrderflowV2Engine.S4Variants) })
                foreach (var v in variants)
                {
                    Hit? lh = Detect(sid, v, i, true, p, Na), sh = Detect(sid, v, i, false, p, Na);
                    if (candidates is not null) candidates[$"{sid}-{v}"] = candidates.GetValueOrDefault($"{sid}-{v}") + (lh is null ? 0 : 1) + (sh is null ? 0 : 1);
                    lh = lh is not null && used.Contains((sid, v, lh.ZoneKey, lh.Episode)) ? null : lh;
                    sh = sh is not null && used.Contains((sid, v, sh.ZoneKey, sh.Episode)) ? null : sh;
                    if (lh is null == (sh is null)) continue;   // keins oder beide Richtungen → kein Signal
                    var h = (lh ?? sh)!; bool lg = lh is not null;
                    used.Add((sid, v, h.ZoneKey, h.Episode));
                    var zone = Describe(i, lg, h.Zone, h.ZoneKey, h.Lo, h.Hi, h.ExtraTypes, h.Dynamic);
                    res.Add(new V2Signal(id++, sid, v, _in.SessionKey, _in.Day.ToString("yyyy-MM-dd", Inv), lg, i, _b[i].CloseTime, C(i), h.Stop,
                        NextOpposite(i, lg, C(i), h.Zone?.Z.Id), Regimes[i].Regime, zone, Evidence(i, lg, h.Lo, h.Hi, zone.Types), h.Facts, DataGap(i), _f.Atr14[i]));
                }
        }
        return res;
    }

    private Hit? Detect(string sid, string v, int i, bool lg, V2Params p, Action<string> na) => sid switch
    {
        "S2" => S2(v, i, lg, p, na), "S3" => S3(v, i, lg, p, na), _ => S4(v, i, lg, p, na),
    };

    private Hit? Nearest(IEnumerable<Hit> hits, int i) =>
        hits.OrderBy(h => Math.Abs(C(i) - (h.Lo + h.Hi) / 2m)).ThenBy(h => h.ZoneKey, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>S2 Absorption Trap Reversal: Zone + bestätigtes Swing, frischer Bruch, HA im Docht, Delta-Divergenz, Reclaim.</summary>
    private Hit? S2(string v, int i, bool lg, V2Params p, Action<string> na)
    {
        decimal tol = Math.Max(2 * _tick, p.S2SwingTolAtr * _f.Atrz[i]);
        decimal ext = lg ? Math.Min(L(i - 1), L(i)) : Math.Max(H(i - 1), H(i));
        var hits = new List<Hit>();
        foreach (var z in ZonesAt(i))
        {
            SpSwing? s = null;
            for (int k = _r.Swings.Count - 1; k >= 0; k--)
            {
                var x = _r.Swings[k];
                if (x.High == lg || x.ConfirmBar > i - 1) continue;
                if (x.Bar < i - p.S2SwingLookback) break;
                if (x.Price >= z.Low - tol && x.Price <= z.High + tol) { s = x; break; }
            }
            if (s is null) continue;
            bool brk = lg ? ext < s.Price - _tick : ext > s.Price + _tick;
            bool fresh = Enumerable.Range(s.Bar + 1, Math.Max(0, i - 2 - s.Bar)).All(t => lg ? L(t) >= s.Price - _tick : H(t) <= s.Price + _tick);
            bool reclaim = lg ? C(i) > Math.Max(z.Low, s.Price) : C(i) < Math.Min(z.High, s.Price);
            if (!brk || !fresh || !reclaim) continue;
            // HA im Docht an i oder i−1; Divergenz an i oder i−1
            bool? ha = null;
            foreach (var k in new[] { i, i - 1 })
            {
                if (!_f.HaEvaluable[k]) continue;
                bool hit = _f.Ha[k].Any(m => m.Side == (lg ? "Sell" : "Buy") && (lg ? m.Price < Math.Min(O(k), C(k)) : m.Price > Math.Max(O(k), C(k))));
                ha = (ha ?? false) || hit;
            }
            bool? d0 = DeltaDiv(i, lg), d1 = DeltaDiv(i - 1, lg);
            bool? div = d0 == true || d1 == true ? true : d0 is null && d1 is null ? null : false;
            bool needHa = v is "voll" or "ha", needDiv = v is "voll" or "div";
            if (needHa && ha is null) { na($"S2-{v}: HA nicht auswertbar"); continue; }
            if (needDiv && div is null) { na($"S2-{v}: Divergenz nicht auswertbar"); continue; }
            if ((needHa && ha != true) || (needDiv && div != true)) continue;
            var facts = new List<V2Fact>
            {
                new("Zone", $"bekannte {(lg ? "Unterstützung" : "Widerstand")} {N(z.Low)}–{N(z.High)}", "ja"),
                new("Swing", $"bestätigtes {(lg ? "Tief" : "Hoch")} {N(s.Price)} ({Hm(_b[s.Bar].OpenTime)}) in der Zone", "ja"),
                new("Bruch", lg ? $"Tief {N(ext)} < {N(s.Price)} − 1 Tick (erstmals)" : $"Hoch {N(ext)} > {N(s.Price)} + 1 Tick (erstmals)", "ja"),
                new("Heavy Absorption", lg ? "Bid-Marker unter dem Körper (i oder i−1)" : "Ask-Marker über dem Körper (i oder i−1)", ha is null ? "n. a." : ha.Value ? "ja" : "nein"),
                new("Delta-Divergenz", "an i oder i−1 zum letzten Swing", div is null ? "n. a." : div.Value ? "ja" : "nein"),
                new("Reclaim", lg ? $"Schluss {N(C(i))} > {N(Math.Max(z.Low, s.Price))}" : $"Schluss {N(C(i))} < {N(Math.Min(z.High, s.Price))}", "ja"),
            };
            hits.Add(new Hit(z.Z.Id, s.Bar, z, z.Low, z.High, false, Array.Empty<string>(), lg ? ext - _tick : ext + _tick, facts));
        }
        return Nearest(hits, i);
    }

    /// <summary>S3 Trend Continuation: 5m-Kontext (Schluss über VWAP, VWAP steigt), Pullback an VWAP/HVN/Retest-Zone, Druck lässt nach, Momentum.</summary>
    private Hit? S3(string v, int i, bool lg, V2Params p, Action<string> na)
    {
        var rg = Regimes[i];
        if (rg.Slope is not { } sl || rg.Dist is not { } ds) return null;
        if (lg ? !(sl > 0 && ds > 0) : !(sl < 0 && ds < 0)) return null;
        if (lg ? !(C(i) > H(i - 1)) : !(C(i) < L(i - 1))) return null;
        if (_f.Bid[i] is not { } bi || _f.Bid[i - 1] is not { } bp || _f.Ask[i] is not { } ai || _f.Ask[i - 1] is not { } ap || _f.Delta[i] is not { } dl)
        { na($"S3-{v}: Footprint fehlt"); return null; }
        bool easing = lg ? bi < bp && dl > 0 : ai < ap && dl < 0;
        if (!easing) return null;
        decimal stop = lg ? Enumerable.Range(i - 2, 3).Min(L) - _tick : Enumerable.Range(i - 2, 3).Max(H) + _tick;
        var hits = new List<Hit>();
        int from = Math.Max(1, i - (p.S3TouchBars - 1));
        Hit? Try(string key, Func<int, (decimal Lo, decimal Hi)?> bd, ZoneSnap? z, bool dyn, string[] extra, string label)
        {
            int t = -1;
            for (int k = i; k >= from; k--) if (bd(k) is { } b && Ov(k, b.Lo, b.Hi)) { t = k; break; }
            if (t < 0) return null;
            int s = t;
            while (s > 1 && bd(s - 1) is { } b0 && Ov(s - 1, b0.Lo, b0.Hi)) s--;
            if (bd(s) is not { } bs || (lg ? !(PrevClose(s) > bs.Hi) : !(PrevClose(s) < bs.Lo))) return null;
            if (z is not null && z.Z.CreatedBar >= s) return null;
            var cur = bd(i) ?? bs;
            var facts = new List<V2Fact>
            {
                new("5m-Kontext", lg ? $"5m-Schluss über VWAP (Abstand {N(ds)} ATR5), VWAP steigt ({N(sl)} ATR5)" : $"5m-Schluss unter VWAP (Abstand {N(ds)} ATR5), VWAP fällt ({N(sl)} ATR5)", "ja"),
                new("Pullback", $"{label} {N(bs.Lo)}–{N(bs.Hi)} {(lg ? "von oben" : "von unten")} berührt ({Hm(_b[t].OpenTime)})", "ja"),
                new("Druck lässt nach", lg ? $"Bid {N(bi)} < Vorkerze {N(bp)}, Delta {N(dl)} > 0" : $"Ask {N(ai)} < Vorkerze {N(ap)}, Delta {N(dl)} < 0", "ja"),
                new("Momentum", lg ? $"Schluss {N(C(i))} > Hoch Vorkerze {N(H(i - 1))}" : $"Schluss {N(C(i))} < Tief Vorkerze {N(L(i - 1))}", "ja"),
            };
            return new Hit(key, s, z, cur.Lo, cur.Hi, dyn, extra, stop, facts);
        }
        if (v is "any" or "vwap")
        {
            (decimal, decimal)? Vw(int k) => _r.Dynamic[k]?.FirstOrDefault(d => d.Type == "vwap") is { } d ? (d.Value - 2 * _tick, d.Value + 2 * _tick) : null;
            if (Try("dyn:vwap", Vw, null, true, new[] { "vwap" }, "Session-VWAP") is { } h) hits.Add(h);
        }
        foreach (var z in ZonesAt(i))
        {
            bool hvn = z.Members.Any(m => m.Type == "hvn"), retest = z.Breaks >= 1 && z.LastBreakDir == (lg ? 1 : -1);
            if (!(v == "any" && (hvn || retest)) && !(v == "hvn" && hvn) && !(v == "retest" && retest)) continue;
            var zz = z;
            if (Try(z.Z.Id, _ => (zz.Low, zz.High), z, false, Array.Empty<string>(), hvn ? "HVN-Zone" : "Ausbruch-Retest-Zone") is { } h) hits.Add(h);
        }
        return Nearest(hits, i);
    }

    /// <summary>S4 Breakout Acceptance: Ausbruch aus bekannter Zone mit Volumen und Delta, gehaltener Retest, genug Raum zur nächsten Gegenzone.</summary>
    private Hit? S4(string v, int i, bool lg, V2Params p, Action<string> na)
    {
        var hits = new List<Hit>();
        var seen = new HashSet<string>();
        for (int j = i - 1; j >= Math.Max(1, i - p.S4MaxBarsToRetest); j--)
            foreach (var z in ZonesAt(j))
            {
                if (seen.Contains(z.Z.Id)) continue;
                bool brk = lg ? C(j) >= z.High + _tick && PrevClose(j) <= z.High : C(j) <= z.Low - _tick && PrevClose(j) >= z.Low;
                if (!brk) continue;
                seen.Add(z.Z.Id);   // jüngster Ausbruch je Zone
                bool held = Enumerable.Range(j + 1, i - j).All(t => lg ? C(t) >= z.Low : C(t) <= z.High);
                bool retest = lg ? L(i) <= z.High + _tick && C(i) > z.High : H(i) >= z.Low - _tick && C(i) < z.Low;
                if (!held || !retest) continue;
                bool? vol = _f.VolMean20[j] is { } m && _f.Volume[j] is { } vj ? vj >= p.S4VolMult * m : null;
                bool? dlt = _f.Delta[j] is { } dj ? (lg ? dj > 0 : dj < 0) : null;
                decimal stop = lg ? Enumerable.Range(j, i - j + 1).Min(L) - _tick : Enumerable.Range(j, i - j + 1).Max(H) + _tick;
                decimal? opp = NextOpposite(i, lg, C(i), z.Z.Id);
                decimal risk = Math.Abs(C(i) - stop);
                bool room = opp is not { } o || Math.Abs(o - C(i)) >= p.S4RoomR * risk;
                bool needVol = v is "voll" or "ohne-delta", needDelta = v is "voll" or "ohne-volumen";
                if (needVol && vol is null) { na($"S4-{v}: Volumen-Mittel nicht auswertbar"); continue; }
                if (needDelta && dlt is null) { na($"S4-{v}: Delta fehlt"); continue; }
                if ((needVol && vol != true) || (needDelta && dlt != true) || !room) continue;
                var facts = new List<V2Fact>
                {
                    new("Ausbruch", $"1m {Hm(_b[j].OpenTime)} schloss bei {N(C(j))} {(lg ? "über" : "unter")} der Zone {N(z.Low)}–{N(z.High)}", "ja"),
                    new("Relatives Volumen", _f.VolMean20[j] is { } mm ? $"{N(_f.Volume[j] ?? 0)} vs. {N(p.S4VolMult)} × Ø20 {N(Math.Round(mm, 0))}" : "Ø20 n. a.", vol is null ? "n. a." : vol.Value ? "ja" : "nein"),
                    new("Delta in Richtung", _f.Delta[j] is { } d4 ? $"Delta der Ausbruchskerze {N(d4)}" : "n. a.", dlt is null ? "n. a." : dlt.Value ? "ja" : "nein"),
                    new("Retest gehalten", lg ? $"Tief {N(L(i))} ≤ Oberkante + 1 Tick, Schluss {N(C(i))} darüber" : $"Hoch {N(H(i))} ≥ Unterkante − 1 Tick, Schluss {N(C(i))} darunter", "ja"),
                    new("Raum", opp is { } o2 ? $"Gegenzone in {N(Math.Abs(o2 - C(i)))} Pkt ≥ {N(p.S4RoomR)} × {N(risk)}" : "keine Gegenzone bekannt", "ja"),
                };
                hits.Add(new Hit(z.Z.Id, j, z, z.Low, z.High, false, Array.Empty<string>(), stop, facts));
            }
        return Nearest(hits, i);
    }
}
