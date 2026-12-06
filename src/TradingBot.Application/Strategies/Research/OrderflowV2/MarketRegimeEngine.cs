using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research.OrderflowV2;

// MarketRegimeEngine (docs/SMART_ORDERFLOW_V2_RULES.md, Abschnitt 2). Regime je 1m-Kerze nur aus geschlossenen 5m-Kerzen (aus 1m gebildet).
// Deterministisch, Parameter fest, keine rückwirkende Klassifikation: der Zustand an Kerze i hängt nur von Kerzen ≤ i und Vorsessions ab.

/// <summary>Geschlossene 5m-Kerze aus 5 aufeinanderfolgenden 1m-Kerzen. <see cref="Slot"/> = 5m-Index ab Sessionstart (Vergleich mit Vorsessions).</summary>
public sealed record FiveBar(int Slot, DateTimeOffset Open, DateTimeOffset Close, decimal O, decimal H, decimal L, decimal C, decimal? Volume, int LastMinute, decimal Tr);

/// <summary>Regime-Zustand mit allen Eingangsgrößen (null = nicht verfügbar, zählt für keine Seite).</summary>
public sealed record RegimeState(string Regime, int Fives, DateTimeOffset? AsOf, decimal? Atr5, int? Structure, decimal? Slope, decimal? Dist, int? PocShift,
    decimal? OrHigh, decimal? OrLow, decimal? RelVol, decimal? RelVolume, int BullPoints, int BearPoints, int RangePoints)
{
    public bool IsTrend => Regime is MarketRegimeEngine.Bull or MarketRegimeEngine.Bear;
    public int TrendDirection => Regime == MarketRegimeEngine.Bull ? 1 : Regime == MarketRegimeEngine.Bear ? -1 : 0;
}

/// <summary>Feste Schwellen (vor dem Lauf festgelegt). Abweichende Werte nur für beschreibende Sensitivitätsläufe.</summary>
public sealed record RegimeParams(decimal SlopeTrend = 0.15m, decimal DistTrend = 0.3m, decimal SlopeRange = 0.10m, decimal DistRange = 0.75m,
    decimal RelVolBreakout = 1.8m, decimal RelVolumeBreakout = 1.5m, int MinPriorSessions = 5, int MaxPriorSessions = 20);

public static class MarketRegimeEngine
{
    public const string Bull = "Bullischer Trend", Bear = "Bärischer Trend", Range = "Seitwärtsmarkt", Vol = "Volatilitätsausbruch", Unclear = "Unklarer Markt";
    public static readonly string[] All = { Bull, Bear, Range, Vol, Unclear };
    private static readonly TimeSpan Five = TimeSpan.FromMinutes(5);

    /// <summary>Vollständige 5m-Kerzen (UTC-Raster, genau 5 aufeinanderfolgende 1m-Kerzen). Volumen null, wenn eine Minute keinen Footprint hat.</summary>
    public static List<FiveBar> FiveBars(IReadOnlyList<Candle> bars, IReadOnlyList<decimal?> volume, DateTimeOffset sessionStart)
    {
        var res = new List<FiveBar>();
        int i = 0;
        decimal? prevClose = null;
        while (i < bars.Count)
        {
            var key = bars[i].OpenTime.AddTicks(-(bars[i].OpenTime.UtcTicks % Five.Ticks));
            int j = i;
            while (j + 1 < bars.Count && bars[j + 1].OpenTime < key + Five) j++;
            if (j - i + 1 == 5)
            {
                decimal h = decimal.MinValue, l = decimal.MaxValue; decimal? v = 0m;
                for (int k = i; k <= j; k++) { h = Math.Max(h, bars[k].High); l = Math.Min(l, bars[k].Low); v = v is { } acc && volume[k] is { } x ? acc + x : null; }
                decimal tr = prevClose is { } pc ? Math.Max(h - l, Math.Max(Math.Abs(h - pc), Math.Abs(l - pc))) : h - l;
                res.Add(new FiveBar((int)Math.Floor((key - sessionStart).TotalMinutes / 5), key, key + Five, bars[i].Open, h, l, bars[j].Close, v, j, tr));
                prevClose = bars[j].Close;
            }
            i = j + 1;
        }
        return res;
    }

    /// <summary>
    /// Regime je 1m-Kerze. <paramref name="prior"/> = 5m-Kerzen früherer Sessions desselben Fensters (älteste zuerst), nur für relVol/relVolumen.
    /// </summary>
    public static RegimeState[] Run(IReadOnlyList<Candle> bars, IReadOnlyList<decimal?> volume, IReadOnlyList<decimal?> vwap, IReadOnlyList<decimal?> devPoc,
        decimal grid, DateTimeOffset sessionStart, IReadOnlyList<IReadOnlyList<FiveBar>> prior, RegimeParams? p = null)
    {
        p ??= new RegimeParams();
        var fives = FiveBars(bars, volume, sessionStart);
        var states = new RegimeState[fives.Count];
        for (int k = 0; k < fives.Count; k++) states[k] = At(fives, k, vwap, devPoc, grid, prior, p);
        var res = new RegimeState[bars.Count];
        var empty = new RegimeState(Unclear, 0, null, null, null, null, null, null, null, null, null, null, 0, 0, 0);
        int f = -1;
        for (int i = 0; i < bars.Count; i++)
        {
            while (f + 1 < fives.Count && fives[f + 1].Close <= bars[i].CloseTime) f++;
            res[i] = f >= 0 ? states[f] : empty;
        }
        return res;
    }

    private static RegimeState At(List<FiveBar> fv, int k, IReadOnlyList<decimal?> vwap, IReadOnlyList<decimal?> poc, decimal grid,
        IReadOnlyList<IReadOnlyList<FiveBar>> prior, RegimeParams p)
    {
        int n = k + 1;
        var cur = fv[k];
        // Opening Range: Slots 0–2 (nur wenn alle drei geschlossen sind)
        var or = fv.Take(n).Where(x => x.Slot <= 2).ToList();
        decimal? orH = or.Count == 3 ? or.Max(x => x.H) : null, orL = or.Count == 3 ? or.Min(x => x.L) : null;
        decimal? relVol = null, relVolume = null;
        if (n >= 3)
        {
            var slots = new[] { fv[k - 2].Slot, fv[k - 1].Slot, cur.Slot };
            decimal trNow = fv[k - 2].Tr + fv[k - 1].Tr + cur.Tr;
            decimal? volNow = fv[k - 2].Volume + fv[k - 1].Volume + cur.Volume;
            var trs = new List<decimal>(); var vols = new List<decimal>();
            foreach (var s in prior.Reverse().Take(p.MaxPriorSessions))
            {
                var xs = slots.Select(sl => s.FirstOrDefault(x => x.Slot == sl)).ToList();
                if (xs.Any(x => x is null)) continue;
                trs.Add(xs.Sum(x => x!.Tr));
                if (xs.All(x => x!.Volume is not null)) vols.Add(xs.Sum(x => x!.Volume!.Value));
            }
            if (trs.Count >= p.MinPriorSessions && Median(trs) is { } mt && mt > 0) relVol = Math.Round(trNow / mt, 3);
            if (volNow is { } vn && vols.Count >= p.MinPriorSessions && Median(vols) is { } mv && mv > 0) relVolume = Math.Round(vn / mv, 3);
        }
        if (n < 4)
            return new RegimeState(Unclear, n, cur.Close, null, null, null, null, null, orH, orL, relVol, relVolume, 0, 0, 0);

        decimal atr = fv.Skip(Math.Max(0, n - 14)).Take(Math.Min(14, n)).Average(x => x.Tr);
        var last = fv.Skip(Math.Max(0, n - 6)).Take(Math.Min(6, n)).ToList();
        int half = last.Count / 2;
        var older = last.Take(half).ToList(); var newer = last.Skip(half).ToList();
        int structure = newer.Max(x => x.H) > older.Max(x => x.H) && newer.Min(x => x.L) > older.Min(x => x.L) ? 1
            : newer.Max(x => x.H) < older.Max(x => x.H) && newer.Min(x => x.L) < older.Min(x => x.L) ? -1 : 0;
        decimal? vNow = vwap[cur.LastMinute], vBack = vwap[fv[k - 3].LastMinute];
        decimal? slope = atr > 0 && vNow is { } a && vBack is { } b ? Math.Round((a - b) / atr, 3) : null;
        decimal? dist = atr > 0 && vNow is { } c ? Math.Round((cur.C - c) / atr, 3) : null;
        int? pocShift = poc[cur.LastMinute] is { } pn && poc[fv[k - 3].LastMinute] is { } pb ? (pn - pb >= grid ? 1 : pn - pb <= -grid ? -1 : 0) : null;

        int bull = (structure == 1 ? 1 : 0) + (slope >= p.SlopeTrend ? 1 : 0) + (dist >= p.DistTrend ? 1 : 0) + (pocShift == 1 ? 1 : 0) + (orH is { } oh && cur.C > oh ? 1 : 0);
        int bear = (structure == -1 ? 1 : 0) + (slope <= -p.SlopeTrend ? 1 : 0) + (dist <= -p.DistTrend ? 1 : 0) + (pocShift == -1 ? 1 : 0) + (orL is { } ol && cur.C < ol ? 1 : 0);
        int range = (structure == 0 ? 1 : 0) + (slope is { } s1 && Math.Abs(s1) < p.SlopeRange ? 1 : 0) + (dist is { } d1 && Math.Abs(d1) < p.DistRange ? 1 : 0)
            + (orH is { } h2 && orL is { } l2 && cur.C <= h2 && cur.C >= l2 ? 1 : 0) + (pocShift == 0 ? 1 : 0);

        string regime = relVol >= p.RelVolBreakout && relVolume >= p.RelVolumeBreakout ? Vol
            : bull >= 4 && bear == 0 ? Bull
            : bear >= 4 && bull == 0 ? Bear
            : range >= 4 && bull <= 2 && bear <= 2 ? Range
            : Unclear;
        return new RegimeState(regime, n, cur.Close, Math.Round(atr, 3), structure, slope, dist, pocShift, orH, orL, relVol, relVolume, bull, bear, range);
    }

    private static decimal? Median(List<decimal> xs)
    {
        if (xs.Count == 0) return null;
        var s = xs.OrderBy(x => x).ToList();
        return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2m;
    }
}
