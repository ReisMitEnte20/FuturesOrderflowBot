using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research;

// Forschungsregister H14 (docs/LUCID_H14_REGISTER.md): vier Marktverhalten × Basis a / Alternative b / Preis-Zeit-Kontrolle c.
// Entscheidung nur am Schluss der Signalkerze t mit Kerzen ≤ t. δ = Ask − Bid der Minute (Footprint), null = Minute fehlt → kein Delta-Signal.
// Normalisierung ausschließlich aus dem Vorpool (frühere Sessions desselben Schlüssels). Nur Simulation – erzeugt keine Orders.

public sealed record H14Signal(string Cfg, int Bar, DateTimeOffset DecidedAt, bool Long, decimal RefPrice, decimal Stop, string Why);

/// <summary>Eine Session als Eingabe. Levels[i] = Footprint-Preisstufen der Minute i (Preis, Bid, Ask) oder null. Vah/Val = Value-Area der Vorsession oder null.</summary>
public sealed record H14Session(IReadOnlyList<Candle> Bars, IReadOnlyList<decimal?> Delta, IReadOnlyList<IReadOnlyList<(decimal Price, decimal Bid, decimal Ask)>?> Levels,
    DateTimeOffset CloseOutUtc, decimal? Vah, decimal? Val);

/// <summary>Merkmalswerte einer Session für spätere Vorpools (nur vollständige Fenster).</summary>
public sealed record H14Features(List<(decimal AbsD, decimal AbsP)> W5, List<(decimal AbsD, decimal AbsP)> W10, List<(int Index, decimal R15)> R15, List<decimal> AbsP30,
    List<decimal> AbsDelta, List<decimal> AbsSum3);

/// <summary>Schwellen aus dem Vorpool (Einheiten: Punkte bzw. Kontrakte; Effizienz = Punkte je Kontrakt).</summary>
public sealed record H14Pool(int Sessions, decimal D5q60, decimal P5q60, decimal E5q80, decimal P5q80, decimal D10q60, decimal P10q60, decimal E10q80, decimal P30q60,
    decimal Dq85, decimal S3q85, IReadOnlyList<(int Index, decimal R15)> R15)
{
    /// <summary>Median R15 im Vorpool an ähnlicher Sessionzeit (Index ±10); null ohne Werte.</summary>
    public decimal? R15Median(int index)
    {
        if (_med.TryGetValue(index, out var m)) return m;
        var l = R15.Where(x => Math.Abs(x.Index - index) <= 10).Select(x => x.R15).ToList();
        return _med[index] = l.Count == 0 ? null : MarketBehaviorH14.Quantile(l, 0.5m);
    }
    private readonly Dictionary<int, decimal?> _med = new();
}

public static class MarketBehaviorH14
{
    public static readonly string[] Configs = { "H1a", "H1b", "H1c", "H2a", "H2b", "H2c", "H3a", "H3b", "H3c", "H4a", "H4b", "H4c" };
    public static readonly string[] Ideas = { "H1", "H2", "H3", "H4" };
    public const decimal CompressFactor = 0.6m, AcceptShare = 0.60m, CounterMaxShare = 0.25m, ValueAreaShare = 0.70m;

    /// <summary>Nearest-Rank-Quantil (q in [0,1]) einer Liste; leere Liste → 0.</summary>
    public static decimal Quantile(IReadOnlyCollection<decimal> v, decimal q)
    {
        if (v.Count == 0) return 0m;
        var s = v.OrderBy(x => x).ToList();
        int k = (int)Math.Ceiling(q * s.Count) - 1;
        return s[Math.Clamp(k, 0, s.Count - 1)];
    }

    private static decimal? SumDelta(IReadOnlyList<decimal?> d, int from, int to)
    {
        decimal s = 0m;
        for (int i = from; i <= to; i++) { if (d[i] is not { } x) return null; s += x; }
        return s;
    }

    /// <summary>Merkmale einer abgeschlossenen Session (für Vorpools späterer Sessions).</summary>
    public static H14Features Features(H14Session s)
    {
        var b = s.Bars; var d = s.Delta;
        var w5 = new List<(decimal, decimal)>(); var w10 = new List<(decimal, decimal)>(); var r15 = new List<(int, decimal)>();
        var p30 = new List<decimal>(); var ad = new List<decimal>(); var s3 = new List<decimal>();
        for (int t = 0; t < b.Count; t++)
        {
            if (d[t] is { } x) ad.Add(Math.Abs(x));
            if (t >= 2 && SumDelta(d, t - 2, t) is { } y) s3.Add(Math.Abs(y));
            if (t >= 5 && SumDelta(d, t - 4, t) is { } d5) w5.Add((Math.Abs(d5), Math.Abs(b[t].Close - b[t - 5].Close)));
            if (t >= 10 && SumDelta(d, t - 9, t) is { } d10) w10.Add((Math.Abs(d10), Math.Abs(b[t].Close - b[t - 10].Close)));
            if (t >= 14) r15.Add((t, Range(b, t - 14, t).Hi - Range(b, t - 14, t).Lo));
            if (t >= 30) p30.Add(Math.Abs(b[t].Close - b[t - 30].Close));
        }
        return new H14Features(w5, w10, r15, p30, ad, s3);
    }

    /// <summary>Vorpool aus Merkmalen früherer Sessions (Reihenfolge egal).</summary>
    public static H14Pool Pool(IReadOnlyList<H14Features> prior)
    {
        var w5 = prior.SelectMany(f => f.W5).ToList(); var w10 = prior.SelectMany(f => f.W10).ToList();
        decimal d5 = Quantile(w5.Select(x => x.AbsD).ToList(), 0.6m), d10 = Quantile(w10.Select(x => x.AbsD).ToList(), 0.6m);
        static decimal E(decimal ad, decimal ap) => ap / Math.Max(ad, 1m);
        return new H14Pool(prior.Count, d5, Quantile(w5.Select(x => x.AbsP).ToList(), 0.6m), Quantile(w5.Where(x => x.AbsD >= d5).Select(x => E(x.AbsD, x.AbsP)).ToList(), 0.8m),
            Quantile(w5.Select(x => x.AbsP).ToList(), 0.8m), d10, Quantile(w10.Select(x => x.AbsP).ToList(), 0.6m),
            Quantile(w10.Where(x => x.AbsD >= d10).Select(x => E(x.AbsD, x.AbsP)).ToList(), 0.8m), Quantile(prior.SelectMany(f => f.AbsP30).ToList(), 0.6m),
            Quantile(prior.SelectMany(f => f.AbsDelta).ToList(), 0.85m), Quantile(prior.SelectMany(f => f.AbsSum3).ToList(), 0.85m), prior.SelectMany(f => f.R15).ToList());
    }

    private static (decimal Hi, decimal Lo) Range(IReadOnlyList<Candle> b, int from, int to)
    {
        decimal hi = decimal.MinValue, lo = decimal.MaxValue;
        for (int i = from; i <= to; i++) { hi = Math.Max(hi, b[i].High); lo = Math.Min(lo, b[i].Low); }
        return (hi, lo);
    }

    /// <summary>Value-Area (Anteil share um den POC) aus Volumen je Preis; null ohne Volumen.</summary>
    public static (decimal Poc, decimal Vah, decimal Val)? ValueArea(IReadOnlyDictionary<decimal, decimal> vol, decimal share = ValueAreaShare)
    {
        var px = vol.Where(kv => kv.Value > 0).OrderBy(kv => kv.Key).ToList();
        if (px.Count == 0) return null;
        decimal total = px.Sum(kv => kv.Value);
        int poc = 0;
        for (int i = 1; i < px.Count; i++) if (px[i].Value > px[poc].Value) poc = i;
        int lo = poc, hi = poc; decimal acc = px[poc].Value;
        while (acc < share * total && (lo > 0 || hi < px.Count - 1))
        {
            decimal up = hi < px.Count - 1 ? px[hi + 1].Value : -1m, dn = lo > 0 ? px[lo - 1].Value : -1m;
            if (up >= dn) { hi++; acc += up; } else { lo--; acc += dn; }
        }
        return (px[poc].Key, px[hi].Key, px[lo].Key);
    }

    /// <summary>Alle Rohsignale einer Konfiguration (vor Positions-/Anzahlregeln). Nur Kerzen ≤ Signalkerze werden gelesen.</summary>
    public static List<H14Signal> Detect(string cfg, H14Session s, H14Pool pool, decimal tick, int minIndex, TimeSpan lastEntryBeforeCloseOut)
    {
        var res = new List<H14Signal>();
        var b = s.Bars; var d = s.Delta;
        bool Ok(int t) => t >= minIndex && b[t].CloseTime <= s.CloseOutUtc - lastEntryBeforeCloseOut;
        void Add(int t, bool lng, decimal stop, string why) { if (Ok(t)) res.Add(new H14Signal(cfg, t, b[t].CloseTime, lng, b[t].Close, stop, why)); }
        switch (cfg[..2])
        {
            case "H1":
                for (int t = 10; t < b.Count; t++)
                {
                    if (!Ok(t)) continue;
                    var (hi5, lo5) = Range(b, t - 4, t);
                    decimal p5 = b[t].Close - b[t - 5].Close;
                    if (cfg == "H1c")
                    {
                        if (p5 != 0 && Math.Abs(p5) >= pool.P5q80) Add(t, p5 > 0, p5 > 0 ? lo5 - tick : hi5 + tick, $"|P5| {Math.Abs(p5)} ≥ P80 {pool.P5q80}");
                        continue;
                    }
                    int n = cfg == "H1a" ? 5 : 10;
                    if (SumDelta(d, t - n + 1, t) is not { } dn) continue;
                    decimal pn = b[t].Close - b[t - n].Close;
                    decimal qd = n == 5 ? pool.D5q60 : pool.D10q60, qp = n == 5 ? pool.P5q60 : pool.P10q60, qe = n == 5 ? pool.E5q80 : pool.E10q80;
                    decimal e = Math.Abs(pn) / Math.Max(Math.Abs(dn), 1m);
                    if (pn == 0 || Math.Sign(pn) != Math.Sign(dn) || Math.Abs(dn) < qd || Math.Abs(pn) < qp || e < qe) continue;
                    Add(t, pn > 0, pn > 0 ? lo5 - tick : hi5 + tick, $"D{n} {dn:0} P{n} {pn} e {e:0.####} ≥ {qe:0.####}");
                }
                break;
            case "H2":
                if (s.Vah is not { } vah || s.Val is not { } val) break;
                foreach (bool lng in new[] { true, false })
                {
                    decimal edge = lng ? vah : val;
                    int t0 = -1;
                    for (int t = 0; t < b.Count; t++) if (lng ? b[t].Close > edge : b[t].Close < edge) { t0 = t; break; }
                    if (t0 < 0) continue;
                    decimal stop = lng ? edge - 2 * tick : edge + 2 * tick;
                    for (int t = t0 + 10; t <= Math.Min(b.Count - 1, t0 + 45); t++)
                    {
                        if (!Ok(t) || (lng ? b[t].Close <= edge : b[t].Close >= edge)) continue;
                        if (cfg == "H2c") { if (t == t0 + 10) Add(t, lng, stop, $"Schluss t0+10 jenseits {edge}"); break; }
                        decimal beyond = 0m, all = 0m; var dev = new Dictionary<decimal, decimal>(); bool miss = false;
                        for (int i = t0; i <= t; i++)
                        {
                            if (s.Levels[i] is not { } lv) { miss = true; break; }
                            foreach (var (p, bid, ask) in lv) { all += bid + ask; if (lng ? p > edge : p < edge) beyond += bid + ask; dev[p] = dev.GetValueOrDefault(p) + bid + ask; }
                        }
                        if (miss || all <= 0) continue;
                        bool acc = cfg == "H2a" ? beyond / all >= AcceptShare
                            : dev.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First().Key is var poc && (lng ? poc > edge : poc < edge);
                        if (acc) { Add(t, lng, stop, cfg == "H2a" ? $"Akzeptanz {beyond / all:P0} jenseits {edge}" : $"Entwicklungs-POC jenseits {edge}"); break; }
                    }
                }
                break;
            case "H3":
                {
                    int lastC = -1; decimal bh = 0, bl = 0;
                    for (int t = 15; t < b.Count; t++)
                    {
                        // Box bestimmen (nur Kerzen bis t−1), dann Ausbruch an t prüfen
                        int c = t - 1;
                        if (cfg == "H3c") { var r = Range(b, t - 15, t - 1); lastC = c; bh = r.Hi; bl = r.Lo; }
                        else if (c >= 14 && pool.R15Median(c) is { } med && med > 0)
                        { var r = Range(b, c - 14, c); if (r.Hi - r.Lo <= CompressFactor * med) { lastC = c; bh = r.Hi; bl = r.Lo; } }
                        if (lastC < 0 || t - lastC > 20) continue;
                        bool up = b[t].Close > bh + tick, dn = b[t].Close < bl - tick;
                        if (!up && !dn) continue;
                        decimal lvl = up ? bh : bl;
                        int used = t;
                        for (int k = t + 1; k <= Math.Min(b.Count - 1, t + 10); k++)
                        {
                            used = k;
                            if (up ? b[k].Close <= lvl : b[k].Close >= lvl) break;               // zurück in die Box → gescheitert
                            bool touch = up ? b[k].Low <= lvl + 2 * tick : b[k].High >= lvl - 2 * tick;
                            if (!touch) continue;
                            if (cfg == "H3b" && (d[k] is not { } dk || (up ? dk < 0 : dk > 0))) break;
                            Add(k, up, up ? Math.Min(b[k].Low, lvl) - tick : Math.Max(b[k].High, lvl) + tick, $"Box {bl}–{bh}, Ausbruch {b[t].OpenTime:HH:mm}, Rücktest gehalten");
                            break;
                        }
                        lastC = -1; t = used;                                                     // neue Box erst nach dem aufgelösten Ausbruch
                    }
                }
                break;
            case "H4":
                for (int c = 30; c < b.Count; c++)
                {
                    decimal p30 = b[c].Close - b[c - 30].Close;
                    if (p30 == 0 || Math.Abs(p30) < pool.P30q60) continue;
                    bool lng = p30 > 0;
                    int from = cfg == "H4b" ? c - 2 : c;
                    var (hi, lo) = Range(b, from, c);
                    decimal counter = lng ? b[from].Open - b[c].Close : b[c].Close - b[from].Open;      // Gegenbewegung in Punkten
                    bool ok = cfg switch
                    {
                        "H4c" => lng ? b[c].Close < b[c].Open : b[c].Close > b[c].Open,
                        "H4a" => d[c] is { } dc && (lng ? dc <= -pool.Dq85 : dc >= pool.Dq85) && pool.Dq85 > 0 && counter <= CounterMaxShare * Math.Max(hi - lo, tick),
                        _ => SumDelta(d, c - 2, c) is { } s3 && (lng ? s3 <= -pool.S3q85 : s3 >= pool.S3q85) && pool.S3q85 > 0 && counter <= CounterMaxShare * Math.Max(hi - lo, tick),
                    };
                    if (!ok) continue;
                    for (int j = c + 1; j <= Math.Min(b.Count - 1, c + 5); j++)
                    {
                        if (lng ? b[j].Close < lo : b[j].Close > hi) break;
                        if (lng ? b[j].Close > hi : b[j].Close < lo) { Add(j, lng, lng ? lo - tick : hi + tick, $"Gegenimpuls {b[c].OpenTime:HH:mm} gescheitert"); break; }
                    }
                }
                break;
        }
        return res.GroupBy(x => x.Bar).Select(g => g.First()).OrderBy(x => x.Bar).ToList();
    }
}
