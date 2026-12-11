using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research;

/// <summary>
/// Rauschband nach Zarattini/Aziz/Barbon (2024), auf NY 09:30–12:00 gekappt (docs/LUCID_E60_REGISTER.md).
/// Rein offline aus 1m-Kerzen: σ(m) aus den 14 vorherigen Sessions, Entscheidung nur zu den Prüfminuten mit dem Schluss der Minute davor,
/// Ausführung zum Open der Prüfminute. Keine Kenntnis späterer Kerzen. Kein Orderflow, keine Orders.
/// </summary>
public static class NoiseArea
{
    public const int Minutes = 150;

    /// <summary>Kerzen einer Session auf das Minutenraster 0…149 (null = Minute fehlt).</summary>
    public static Candle?[] Grid(IReadOnlyList<Candle> bars, DateTimeOffset start)
    {
        var g = new Candle?[Minutes];
        foreach (var b in bars)
        {
            int m = (int)Math.Round((b.OpenTime - start).TotalMinutes);
            if (m >= 0 && m < Minutes) g[m] = b;
        }
        return g;
    }

    public static int Present(Candle?[] g) => g.Count(x => x is not null);

    /// <summary>σ(m) = Mittel |Close(m)/Open(0) − 1| über die übergebenen Vortage; null, wenn weniger als <paramref name="need"/> Tage die Minute haben.</summary>
    public static decimal?[] SigmaTod(IReadOnlyList<Candle?[]> prev, int need)
    {
        var s = new decimal?[Minutes];
        for (int m = 0; m < Minutes; m++)
        {
            var v = prev.Where(d => d[0] is not null && d[m] is not null && d[0]!.Open > 0).Select(d => Math.Abs(d[m]!.Close / d[0]!.Open - 1m)).ToList();
            s[m] = v.Count >= need ? v.Average() : null;
        }
        return s;
    }

    /// <summary>Kontrolle K1: σ̄·√((m+1)/150) – gleiche Volatilitätshöhe, aber ohne Tageszeit-Profil.</summary>
    public static decimal?[] SigmaRw(IReadOnlyList<Candle?[]> prev, int need)
    {
        var v = prev.Where(d => d[0] is not null && d[Minutes - 1] is not null && d[0]!.Open > 0).Select(d => Math.Abs(d[Minutes - 1]!.Close / d[0]!.Open - 1m)).ToList();
        var s = new decimal?[Minutes];
        if (v.Count < need) return s;
        decimal bar = v.Average();
        for (int m = 0; m < Minutes; m++) s[m] = bar * (decimal)Math.Sqrt((m + 1) / (double)Minutes);
        return s;
    }

    /// <summary>VWAP aus typischem Preis der Minuten 0…upto (einschließlich); ohne Volumen Mittel der Schlusskurse.</summary>
    public static decimal? Vwap(Candle?[] g, int upto)
    {
        decimal pv = 0, v = 0, c = 0; int n = 0;
        for (int m = 0; m <= upto && m < Minutes; m++)
        {
            if (g[m] is not { } b) continue;
            decimal tp = (b.High + b.Low + b.Close) / 3m;
            pv += tp * b.Volume; v += b.Volume; c += b.Close; n++;
        }
        if (n == 0) return null;
        return v > 0 ? pv / v : c / n;
    }

    /// <summary>Eine Position: Einstieg/Ausstieg als Minutenindex (Ausführung jeweils zum Open dieser Minute).</summary>
    public sealed record NaPosition(int EntryMinute, bool Long, decimal RefPrice, decimal StopLine, decimal DeclaredRiskPoints, decimal Upper, decimal Lower, decimal? Vwap,
        int ExitMinute, string ExitReason);

    /// <summary>Entscheidung an der Prüfminute c (Schluss der Minute c−1). Liefert die Positionen des Tages.</summary>
    public static List<NaPosition> Run(Candle?[] g, decimal?[] sigma, IReadOnlyList<int> checks, int closeOutMinute, decimal vm = 1m)
    {
        var res = new List<NaPosition>();
        if (g[0] is not { } first) return res;
        decimal o = first.Open;
        (int Entry, bool Long, decimal Ref, decimal Stop, decimal Risk, decimal Up, decimal Lo, decimal? Vw)? pos = null;
        foreach (var c in checks.Where(c => c < closeOutMinute).OrderBy(c => c))
        {
            if (g[c - 1] is not { } dec || g[c] is null || sigma[c - 1] is not { } sg) continue; // nicht auswertbar
            decimal up = o * (1m + vm * sg), lo = o * (1m - vm * sg), close = dec.Close;
            var vw = Vwap(g, c - 1);
            if (pos is { } p)
            {
                bool exit = p.Long ? close < Math.Max(up, vw ?? up) : close > Math.Min(lo, vw ?? lo);
                if (!exit) continue;
                bool reverse = p.Long ? close < lo : close > up;
                res.Add(new NaPosition(p.Entry, p.Long, p.Ref, p.Stop, p.Risk, p.Up, p.Lo, p.Vw, c, reverse ? "Umkehr" : "Band/VWAP"));
                pos = null;
                if (!reverse) continue;
            }
            if (close > up || close < lo)
            {
                bool lg = close > up;
                decimal stop = lg ? Math.Max(up, vw ?? up) : Math.Min(lo, vw ?? lo);
                decimal risk = Math.Max(Math.Abs(close - stop), o * vm * sg);
                pos = (c, lg, close, stop, risk, up, lo, vw);
            }
        }
        if (pos is { } q) res.Add(new NaPosition(q.Entry, q.Long, q.Ref, q.Stop, q.Risk, q.Up, q.Lo, q.Vw, closeOutMinute, "Close-out"));
        return res;
    }

    /// <summary>Kontrolle K2: Richtung = Vorzeichen 09:30→Schluss der Minute vor der ersten Prüfminute, halten bis Close-out.</summary>
    public static List<NaPosition> RunClock(Candle?[] g, int firstCheck, int closeOutMinute, decimal? sigmaAtCheck)
    {
        var res = new List<NaPosition>();
        if (g[0] is not { } first || g[firstCheck - 1] is not { } dec || g[firstCheck] is null || dec.Close == first.Open) return res;
        bool lg = dec.Close > first.Open;
        decimal risk = Math.Max(Math.Abs(dec.Close - first.Open), first.Open * (sigmaAtCheck ?? 0m));
        res.Add(new NaPosition(firstCheck, lg, dec.Close, first.Open, risk, first.Open, first.Open, null, closeOutMinute, "Close-out"));
        return res;
    }
}
