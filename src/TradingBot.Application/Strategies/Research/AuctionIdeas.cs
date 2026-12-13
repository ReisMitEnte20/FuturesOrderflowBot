using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research;

// Vorab-Register docs/AMT_IDEAS_REGISTER.md (config/propfirms/lucid-amt.json): M1 London-Inventar-Korrektur, M2 Rückkehr ins adaptive VWAP-Band,
// M3 POC-Wanderung – je a (Haupt), b (ohne Orderflow), c (Kontrolle ohne Volumen/Inventar). Entscheidung am Schluss der Kerze t nur mit Kerzen ≤ t.
// Eigene Indikatoren: Session-VWAP + volumengewichtete σ, sich entwickelnder POC (Raster), London-Inventar. Nur Simulation – erzeugt keine Orders.

public sealed record AmtSignal(string Cfg, int Bar, DateTimeOffset DecidedAt, bool Long, decimal RefPrice, decimal Stop, string Why);

/// <summary>Eine Session. Levels[i] = Footprint-Preisstufen der Minute i (Preis, Bid, Ask) oder null; Delta[i] = Ask − Bid oder null.
/// LondonVwap/LondonRange nur für New York (Londoner Session desselben Tages), sonst null.</summary>
public sealed record AmtSession(IReadOnlyList<Candle> Bars, IReadOnlyList<decimal?> Delta, IReadOnlyList<IReadOnlyList<(decimal Price, decimal Bid, decimal Ask)>?> Levels,
    DateTimeOffset CloseOutUtc, bool IsNewYork, decimal? LondonVwap, decimal? LondonRange);

public sealed record AmtOptions(int MinBarIndex = 15, int LastEntryBeforeCloseOutMin = 20, decimal InventoryMin = 0.5m, int M1FirstBars = 5, int M1LastBar = 30,
    decimal BandSigma = 2.0m, int MaxBarsOutside = 10, int M3Lookback = 20, int M3RangeBars = 15, decimal M3RangeFactor = 0.5m, int M3MaxBarsAfter = 15, int GridTicks = 4);

public static class AuctionIdeas
{
    public static readonly string[] Configs = { "M1a", "M1b", "M1c", "M2a", "M2b", "M2c", "M3a", "M3b", "M3c" };
    public static readonly string[] Ideas = { "M1", "M2", "M3" };

    /// <summary>Kumulativer Session-VWAP und volumengewichtete Standardabweichung je Kerze aus den Footprint-Preisstufen.
    /// Ab der ersten fehlenden Footprint-Minute null (nichts wird ergänzt).</summary>
    public static (decimal? Vwap, decimal? Sigma)[] VwapBands(IReadOnlyList<IReadOnlyList<(decimal Price, decimal Bid, decimal Ask)>?> levels)
    {
        var res = new (decimal?, decimal?)[levels.Count];
        decimal v = 0m, pv = 0m, p2v = 0m; bool broken = false;
        for (int i = 0; i < levels.Count; i++)
        {
            if (levels[i] is not { } lv) broken = true;
            else foreach (var (p, b, a) in lv) { var q = a + b; v += q; pv += p * q; p2v += p * p * q; }
            if (broken || v <= 0) { res[i] = (null, null); continue; }
            var m = pv / v;
            var var_ = Math.Max(0m, p2v / v - m * m);
            res[i] = (m, (decimal)Math.Sqrt((double)var_));
        }
        return res;
    }

    /// <summary>Sich entwickelnder POC je Kerze auf einem Raster (grid in Punkten): Stufe mit dem meisten Volumen seit Sessionbeginn, Gleichstand → tiefere Stufe.
    /// Ab der ersten fehlenden Footprint-Minute null.</summary>
    public static decimal?[] DevelopingPoc(IReadOnlyList<IReadOnlyList<(decimal Price, decimal Bid, decimal Ask)>?> levels, decimal grid)
    {
        var res = new decimal?[levels.Count];
        var vol = new Dictionary<decimal, decimal>();
        decimal? poc = null; decimal best = -1m; bool broken = false;
        for (int i = 0; i < levels.Count; i++)
        {
            var lv = levels[i];
            if (lv is null) broken = true;
            if (broken || lv is null) { res[i] = null; continue; }
            foreach (var (p, b, a) in lv)
            {
                var k = Math.Floor(p / grid) * grid;
                var n = vol[k] = vol.GetValueOrDefault(k) + a + b;
                if (n > best || (n == best && poc is { } c && k < c)) { best = n; poc = k; }
            }
            res[i] = poc;
        }
        return res;
    }

    /// <summary>London-VWAP und -Range einer abgeschlossenen Londoner Session (für das NY-Inventar). Fehlt eine Footprint-Minute: null.</summary>
    public static (decimal Vwap, decimal Range)? LondonValue(IReadOnlyList<Candle> bars, IReadOnlyList<IReadOnlyList<(decimal Price, decimal Bid, decimal Ask)>?> levels)
    {
        if (bars.Count == 0) return null;
        var vb = VwapBands(levels);
        if (vb[^1].Vwap is not { } vw) return null;
        decimal r = bars.Max(b => b.High) - bars.Min(b => b.Low);
        return r > 0 ? (vw, r) : null;
    }

    public static List<AmtSignal> Detect(string cfg, AmtSession s, decimal tick, AmtOptions o)
    {
        var b = s.Bars; var d = s.Delta;
        var res = new List<AmtSignal>();
        var lastOk = s.CloseOutUtc - TimeSpan.FromMinutes(o.LastEntryBeforeCloseOutMin);
        bool Ok(int t, int minIndex) => t >= minIndex && b[t].CloseTime <= lastOk;
        void Add(int t, bool lng, decimal stop, string why) => res.Add(new AmtSignal(cfg, t, b[t].CloseTime, lng, b[t].Close, stop, why));
        decimal? Sum(int from, int to) { decimal x = 0; for (int i = from; i <= to; i++) { if (i < 0 || d[i] is not { } v) return null; x += v; } return x; }
        bool useDelta = cfg.EndsWith('a');
        string idea = cfg[..2];

        if (idea == "M1")
        {
            if (!s.IsNewYork || b.Count <= o.M1FirstBars) return res;
            int dir = 0;   // −1 = Inventar long → Short-Korrektur, +1 = Inventar short → Long-Korrektur, 0 = Kontrolle (beide Seiten)
            if (cfg != "M1c")
            {
                if (s.LondonVwap is not { } lv || s.LondonRange is not { } lr || lr <= 0) return res;
                var inv = (b[0].Open - lv) / lr;
                if (inv >= o.InventoryMin) dir = -1; else if (inv <= -o.InventoryMin) dir = 1; else return res;
            }
            decimal lo = b.Take(o.M1FirstBars).Min(x => x.Low), hi = b.Take(o.M1FirstBars).Max(x => x.High);
            for (int t = o.M1FirstBars; t <= Math.Min(o.M1LastBar, b.Count - 1); t++)
            {
                if (!Ok(t, o.M1FirstBars)) continue;
                bool shortT = dir <= 0 && b[t].Close < lo, longT = dir >= 0 && b[t].Close > hi;
                if (!shortT && !longT) continue;
                if (useDelta && (Sum(t - 2, t) is not { } sd || (shortT ? sd >= 0 : sd <= 0))) continue;
                decimal stop = shortT ? b.Take(t + 1).Max(x => x.High) + tick : b.Take(t + 1).Min(x => x.Low) - tick;
                Add(t, longT && !shortT, stop, shortT ? "Inventar long, Eröffnungstief gebrochen" : "Inventar short, Eröffnungshoch gebrochen");
                break;   // höchstens ein M1-Signal je Session
            }
            return res;
        }

        if (idea == "M2")
        {
            var center = new decimal?[b.Count]; var sig = new decimal?[b.Count];
            if (cfg == "M2c")
            {
                decimal sx = 0, sx2 = 0;
                for (int i = 0; i < b.Count; i++)
                {
                    sx += b[i].Close; sx2 += b[i].Close * b[i].Close; int n = i + 1;
                    center[i] = sx / n; sig[i] = (decimal)Math.Sqrt((double)Math.Max(0m, sx2 / n - (sx / n) * (sx / n)));
                }
            }
            else { var vb = VwapBands(s.Levels); for (int i = 0; i < b.Count; i++) { center[i] = vb[i].Vwap; sig[i] = vb[i].Sigma; } }
            for (int t = 1; t < b.Count; t++)
            {
                if (!Ok(t, o.MinBarIndex) || center[t] is not { } c || sig[t] is not { } sd || sd <= 0) continue;
                decimal up = c + o.BandSigma * sd, dn = c - o.BandSigma * sd;
                // Ausflug: höchstens MaxBarsOutside Kerzen direkt vor t schlossen außerhalb (jeweils am eigenen Band), t schließt wieder innen.
                foreach (var above in new[] { true, false })
                {
                    if (above ? b[t].Close >= up : b[t].Close <= dn) continue;
                    int k = t - 1, outside = 0;
                    while (k >= 0 && outside <= o.MaxBarsOutside && center[k] is { } ck && sig[k] is { } sk
                           && (above ? b[k].Close > ck + o.BandSigma * sk : b[k].Close < ck - o.BandSigma * sk)) { outside++; k--; }
                    if (outside < 1 || outside > o.MaxBarsOutside) continue;
                    if (useDelta && (d[t] is not { } dt || (above ? dt >= 0 : dt <= 0))) continue;
                    var span = b.Skip(k + 1).Take(t - k);
                    decimal stop = above ? span.Max(x => x.High) + tick : span.Min(x => x.Low) - tick;
                    Add(t, !above, stop, above ? "Ausflug über das obere Band gescheitert" : "Ausflug unter das untere Band gescheitert");
                }
            }
            return res;
        }

        if (idea == "M3")
        {
            int need = Math.Max(o.M3Lookback + o.M3RangeBars, o.MinBarIndex);
            if (b.Count <= need) return res;
            decimal or = b.Take(o.M3RangeBars).Max(x => x.High) - b.Take(o.M3RangeBars).Min(x => x.Low);
            if (or <= 0) return res;
            decimal move = o.M3RangeFactor * or;
            var level = new decimal?[b.Count];
            if (cfg == "M3c") { for (int i = o.M3Lookback - 1; i < b.Count; i++) level[i] = b.Skip(i - o.M3Lookback + 1).Take(o.M3Lookback).Average(x => x.Close); }
            else level = DevelopingPoc(s.Levels, o.GridTicks * tick);
            int migBar = -1; bool migUp = false;
            for (int t = need; t < b.Count; t++)
            {
                decimal? shift = cfg == "M3c" ? b[t].Close - b[t - o.M3Lookback].Close
                    : level[t] is { } p1 && level[t - o.M3Lookback] is { } p0 ? p1 - p0 : null;
                if (shift is { } sh && Math.Abs(sh) >= move) { migBar = t; migUp = sh > 0; }
                if (migBar < 0 || t - migBar > o.M3MaxBarsAfter) continue;
                if (!Ok(t, o.MinBarIndex) || level[t] is not { } lvl) continue;
                bool hit = migUp ? b[t].Low <= lvl + tick && b[t].Close > lvl : b[t].High >= lvl - tick && b[t].Close < lvl;
                if (!hit) continue;
                if (useDelta && (d[t] is not { } dt || (migUp ? dt < 0 : dt > 0))) continue;
                decimal stop = migUp ? Math.Min(b[t].Low, lvl) - tick : Math.Max(b[t].High, lvl) + tick;
                Add(t, migUp, stop, migUp ? "Wert wandert nach oben, Rücklauf zum POC gehalten" : "Wert wandert nach unten, Rücklauf zum POC gehalten");
                migBar = -1;   // nächster Einstieg erst nach neuer Wanderung
            }
            return res;
        }
        throw new ArgumentException("Unbekannte Konfiguration " + cfg);
    }
}
