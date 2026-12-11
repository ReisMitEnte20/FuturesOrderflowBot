using TradingBot.Domain.Models;

namespace TradingBot.Backtesting.Ohlc;

// Ausstiege des Confluence Scalper V1 (docs/CONFLUENCE_SCALPER_V1_FREEZE.md §6): ein voller Einstieg, ein voller Ausstieg, kein Trailing.
// 1m-Kerzen (Spur H): Stop/Ziel in derselben Minute = mehrdeutig (Hauptfall Stop zuerst, obere Schranke Ziel zuerst).
// Echte Rohtrades (Spur T): Reihenfolge belegt, Stop-Market = Trade auf/jenseits des Stops ∓ Slippage, Ziel-Limit = Ziel (keine Queue-Aussage).
// Nur Simulation – keine Orders.

public sealed record CsExitSpec(string Key, int? StopTicks, int? TargetTicks, bool Structural, decimal? RMultiple);

/// <summary>Fillannahmen: Slippage je Market-Fill in Ticks; TargetThrough = Ziel erst bei Handel ≥ Ziel + 1 Tick; TargetFirst = obere Schranke bei Mehrdeutigkeit.</summary>
public sealed record CsFillCfg(decimal Tick, decimal PointValue, decimal FeePerSide, int SlipTicks, bool TargetThrough = false, bool TargetFirst = false);

public sealed record CsSimTrade(bool Long, DateTimeOffset EntryUtc, decimal IdealEntry, decimal Entry, decimal Stop, decimal Target, DateTimeOffset ExitUtc, decimal IdealExit,
    decimal Exit, string ExitReason, bool Ambiguous, decimal Gross, decimal Fees, decimal Slippage, decimal Net, decimal RPoints, decimal MfePoints, decimal MaePoints,
    decimal HeldMinutes, decimal OpenSurePoints, decimal OpenMaxPoints);

/// <summary>Gegenprobe je Zielstufe: erster Treffer +Stufe gegen −Stop. Category: ziel | stop | mehrdeutig | keiner | daten. Minute = Minute des Treffers (1 = Fillminute).
/// Covered = beobachtbare Minuten (bis 10 oder Sessionende). Hypothetical = Treffer nach dem echten Ausstieg.</summary>
public sealed record CsProbe(int LevelTicks, string Category, int? Minute, int Covered, bool Hypothetical)
{
    /// <summary>Kategorie zum Horizont m Minuten.</summary>
    public string At(int m) => Minute is { } x && x <= m && Category is "ziel" or "stop" or "mehrdeutig" ? Category : Covered >= m ? "keiner" : "daten";
}

public static class ConfluenceExitSim
{
    public static decimal Rt(decimal p, decimal tick) => Math.Round(p / tick, MidpointRounding.AwayFromZero) * tick;

    /// <summary>Stop/Ziel aus Fill und Exit-Spezifikation; null = Strukturstop auf der falschen Seite.</summary>
    public static (decimal Stop, decimal Target)? Levels(bool lg, decimal fill, decimal? structStop, CsExitSpec x, decimal tick)
    {
        decimal dir = lg ? 1m : -1m;
        decimal stop = x.Structural ? structStop ?? throw new ArgumentException("Strukturstop fehlt") : fill - dir * (x.StopTicks ?? 40) * tick;
        if (lg ? stop >= fill : stop <= fill) return null;
        decimal r = Math.Abs(fill - stop);
        decimal target = x.RMultiple is { } m ? Rt(fill + dir * m * r, tick) : fill + dir * (x.TargetTicks ?? 50) * tick;
        return (Rt(stop, tick), target);
    }

    // ------------------------------------------------------------------------------------------ 1m-Kerzen
    public static CsSimTrade? RunBars(IReadOnlyList<Candle> bars, int k0, DateTimeOffset closeOut, bool lg, decimal? structStop, CsExitSpec x, CsFillCfg f, out string? skip)
    {
        skip = null;
        if (k0 < 0 || k0 >= bars.Count) { skip = "Einstiegskerze fehlt (Sessionende/Lücke)"; return null; }
        var b0 = bars[k0];
        if (b0.OpenTime >= closeOut) { skip = "Close-Out – kein Einstieg"; return null; }
        decimal t = f.Tick, s = f.SlipTicks * t, dir = lg ? 1m : -1m;
        decimal ideal = b0.Open, fill = ideal + dir * s;
        if (Levels(lg, fill, structStop, x, t) is not { } lv) { skip = "Strukturstop auf der falschen Seite des Fills"; return null; }
        var (stop, target) = lv;
        decimal tgtHit = f.TargetThrough ? target + dir * t : target;
        decimal mfe = 0, mae = 0, sure = 0, maxOpen = 0;
        for (int k = k0; k < bars.Count; k++)
        {
            var b = bars[k];
            decimal hiAdv = lg ? b.High - fill : fill - b.Low, loAdv = lg ? fill - b.Low : b.High - fill;
            if (k > k0)
            {
                if (lg ? b.Open <= stop : b.Open >= stop) return Done(b.OpenTime, b.Open, b.Open - dir * s, "StopLoss", false, true, k, dir * (fill - b.Open) + s, true);
                if (lg ? b.Open >= target : b.Open <= target) { mfe = Math.Max(mfe, dir * (b.Open - fill)); return Done(b.OpenTime, b.Open, b.Open, "TakeProfit", false, false, k, 0, true); }
            }
            bool sl = lg ? b.Low <= stop : b.High >= stop, tp = lg ? b.High >= tgtHit : b.Low <= tgtHit;
            if (sl && tp)
            {
                if (f.TargetFirst) { mfe = Math.Max(mfe, dir * (target - fill)); maxOpen = Math.Max(maxOpen, Math.Max(sure, Math.Max(0, loAdv))); return Done(b.CloseTime, target, target, "TakeProfit", true, false, k, 0, false); }
                mae = Math.Max(mae, dir * (fill - stop) + s); mfe = Math.Max(mfe, Math.Max(0, hiAdv));
                return Done(b.CloseTime, stop, stop - dir * s, "StopLoss", true, true, k, dir * (fill - stop) + s, false);
            }
            if (sl) { mfe = Math.Max(mfe, Math.Max(0, hiAdv)); mae = Math.Max(mae, dir * (fill - stop) + s); return Done(b.CloseTime, stop, stop - dir * s, "StopLoss", false, true, k, dir * (fill - stop) + s, false); }
            if (tp) { mfe = Math.Max(mfe, dir * (target - fill)); maxOpen = Math.Max(maxOpen, Math.Max(sure, Math.Max(0, loAdv))); mae = Math.Max(mae, 0); return Done(b.CloseTime, target, target, "TakeProfit", false, false, k, 0, false); }
            mfe = Math.Max(mfe, Math.Max(0, hiAdv)); mae = Math.Max(mae, Math.Max(0, loAdv));
            sure = Math.Max(sure, Math.Max(0, loAdv)); maxOpen = Math.Max(maxOpen, sure);
            if (b.CloseTime >= closeOut) return Done(b.CloseTime, b.Close, b.Close - dir * s, "SessionClose", false, true, k, 0, false);
        }
        var last = bars[^1];
        return Done(last.CloseTime, last.Close, last.Close - dir * s, "EndOfData", false, true, bars.Count - 1, 0, false);

        CsSimTrade Done(DateTimeOffset at, decimal idealExit, decimal px, string reason, bool amb, bool market, int k, decimal exitAdv, bool atOpen)
        {
            sure = Math.Max(sure, exitAdv); maxOpen = Math.Max(maxOpen, sure);
            if (reason == "StopLoss") mae = Math.Max(mae, exitAdv);
            decimal gross = dir * (idealExit - ideal) * f.PointValue, slip = (s + (market ? s : 0m)) * f.PointValue, fees = 2m * f.FeePerSide;
            decimal held = (decimal)((atOpen ? bars[k].OpenTime : bars[k].CloseTime) - b0.OpenTime).TotalMinutes;
            return new CsSimTrade(lg, b0.OpenTime, ideal, fill, stop, target, at, idealExit, px, reason, amb, Math.Round(gross, 2), fees, Math.Round(slip, 2),
                Math.Round(gross - slip - fees, 2), Math.Abs(fill - stop), mfe, mae, held, sure, Math.Max(maxOpen, sure));
        }
    }

    /// <summary>Gegenprobe auf 1m-Kerzen ab dem Fill (Fill = Open von k0): je Stufe erster Treffer gegen −stopTicks bis maxMinutes oder Sessionende.</summary>
    public static List<CsProbe> ProbeBars(IReadOnlyList<Candle> bars, int k0, DateTimeOffset sessionEnd, bool lg, decimal fill, IReadOnlyList<int> levels, int stopTicks,
        decimal tick, int maxMinutes, decimal? exitMinutes)
    {
        var res = new List<CsProbe>();
        decimal dir = lg ? 1m : -1m;
        int covered = 0;
        for (int m = 0; m < maxMinutes && k0 + m < bars.Count; m++)
        {
            var b = bars[k0 + m];
            if (b.OpenTime >= sessionEnd || b.OpenTime != bars[k0].OpenTime.AddMinutes(m)) break;
            covered = m + 1;
        }
        foreach (var lvl in levels)
        {
            decimal up = fill + dir * lvl * tick, dn = fill - dir * stopTicks * tick;
            string cat = "keiner"; int? minute = null;
            for (int m = 0; m < covered; m++)
            {
                var b = bars[k0 + m];
                bool u = lg ? b.High >= up : b.Low <= up, d = lg ? b.Low <= dn : b.High >= dn;
                if (!u && !d) continue;
                cat = u && d ? "mehrdeutig" : u ? "ziel" : "stop"; minute = m + 1; break;
            }
            if (minute is null && covered < maxMinutes) cat = "daten";
            res.Add(new CsProbe(lvl, cat, minute, covered, minute is { } mm && exitMinutes is { } ex && mm > Math.Ceiling(ex)));
        }
        return res;
    }

    // ------------------------------------------------------------------------------------------ echte Rohtrades
    public static CsSimTrade? RunTicks(IReadOnlyList<MarketTick> trades, int fillIdx, DateTimeOffset closeOut, bool lg, decimal? structStop, CsExitSpec x, CsFillCfg f, out string? skip)
    {
        skip = null;
        if (fillIdx < 0 || fillIdx >= trades.Count) { skip = "kein Rohtrade nach dem Trigger"; return null; }
        var t0 = trades[fillIdx];
        if (t0.Timestamp >= closeOut) { skip = "Close-Out – kein Einstieg"; return null; }
        decimal t = f.Tick, s = f.SlipTicks * t, dir = lg ? 1m : -1m, ideal = t0.Price, fill = ideal + dir * s;
        if (Levels(lg, fill, structStop, x, t) is not { } lv) { skip = "Strukturstop auf der falschen Seite des Fills"; return null; }
        var (stop, target) = lv;
        decimal mfe = 0, mae = 0;
        for (int j = fillIdx + 1; j < trades.Count; j++)
        {
            var tr = trades[j]; decimal p = tr.Price;
            if (tr.Timestamp >= closeOut) return Done(tr.Timestamp, p, p - dir * s, "SessionClose", true);
            if (lg ? p <= stop : p >= stop) { mae = Math.Max(mae, dir * (fill - p) + s); return Done(tr.Timestamp, p, p - dir * s, "StopLoss", true); }
            bool tp = f.TargetThrough ? (lg ? p > target : p < target) : (lg ? p >= target : p <= target);
            if (tp) { mfe = Math.Max(mfe, dir * (target - fill)); return Done(tr.Timestamp, target, target, "TakeProfit", false); }
            mfe = Math.Max(mfe, dir * (p - fill)); mae = Math.Max(mae, dir * (fill - p));
        }
        var last = trades[^1];
        return Done(last.Timestamp, last.Price, last.Price - dir * s, "EndOfData", true);

        CsSimTrade Done(DateTimeOffset at, decimal idealExit, decimal px, string reason, bool market)
        {
            decimal gross = dir * (idealExit - ideal) * f.PointValue, slip = (s + (market ? s : 0m)) * f.PointValue, fees = 2m * f.FeePerSide;
            return new CsSimTrade(lg, t0.Timestamp, ideal, fill, stop, target, at, idealExit, px, reason, false, Math.Round(gross, 2), fees, Math.Round(slip, 2),
                Math.Round(gross - slip - fees, 2), Math.Abs(fill - stop), Math.Max(0, mfe), Math.Max(0, mae), (decimal)(at - t0.Timestamp).TotalMinutes, Math.Max(0, mae), Math.Max(0, mae));
        }
    }

    /// <summary>Gegenprobe auf echten Trades: Reihenfolge belegt, keine Mehrdeutigkeit.</summary>
    public static List<CsProbe> ProbeTicks(IReadOnlyList<MarketTick> trades, int fillIdx, DateTimeOffset sessionEnd, bool lg, decimal fill, IReadOnlyList<int> levels, int stopTicks,
        decimal tick, int maxMinutes, decimal? exitMinutes)
    {
        var res = new List<CsProbe>();
        decimal dir = lg ? 1m : -1m;
        var t0 = trades[fillIdx].Timestamp;
        var limit = t0.AddMinutes(maxMinutes) < sessionEnd ? t0.AddMinutes(maxMinutes) : sessionEnd;
        bool full = trades.Count > 0 && trades[^1].Timestamp >= limit;
        int covered = (int)Math.Floor(((full ? limit : trades[^1].Timestamp) - t0).TotalMinutes);
        foreach (var lvl in levels)
        {
            decimal up = fill + dir * lvl * tick, dn = fill - dir * stopTicks * tick;
            string cat = covered >= maxMinutes ? "keiner" : "daten"; int? minute = null;
            for (int j = fillIdx + 1; j < trades.Count && trades[j].Timestamp < limit; j++)
            {
                decimal p = trades[j].Price;
                bool u = lg ? p >= up : p <= up, d = lg ? p <= dn : p >= dn;
                if (!u && !d) continue;
                cat = u ? "ziel" : "stop"; minute = (int)Math.Floor((trades[j].Timestamp - t0).TotalMinutes) + 1; break;
            }
            res.Add(new CsProbe(lvl, cat, minute, covered, minute is { } mm && exitMinutes is { } ex && mm > Math.Ceiling(ex)));
        }
        return res;
    }
}
