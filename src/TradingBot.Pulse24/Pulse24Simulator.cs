namespace TradingBot.Pulse24;

public enum ExitKind { Fixed, Volatility, Structural, Native }

public enum Management { None, Be20, Be30, Be40, BeCost30, TrailFixed30, TrailAtr, TrailStructural, Stepwise }

/// <summary>Exit-Plan aus dem Register §4. Trailing-Varianten heben das Ziel auf 120 Ticks.</summary>
public sealed record ExitPlan(string Name, ExitKind Kind, int StopTicks, int TargetTicks, int MaxHoldMinutes, Management Management = Management.None)
{
    public static ExitPlan Primary(Pulse24ExitSpec e) => new("E3", ExitKind.Fixed, e.StopTicks, e.TargetTicks, e.MaxHoldMinutes);
}

public sealed record TradeResult(
    Pulse24Family Family, int Direction, DateOnly TradingDay, MarketSegment Segment,
    DateTime SignalUtc, DateTime EntryUtc, double EntryPrice, DateTime ExitUtc, double ExitPrice,
    string ExitReason, int StopTicks, int TargetTicks, double GrossTicks, double NetUsd, double MfeTicks, double MaeTicks, bool Ambiguous,
    string SignalReason)
{
    public double HoldMinutes => (ExitUtc - EntryUtc).TotalMinutes;
}

/// <summary>
/// Konservative Trade-Simulation auf geschlossenen 1m-Bars (Register §5): Market-Einstieg zum Open + Slippage; Stop als Market mit Slippage,
/// Gap über Stop → Open; Limit-Ziel ohne Slippage, aber erst bei Durchhandeln um N Ticks; Doppelberührung → Stop zuerst (optional Ziel zuerst);
/// Stops/Trailing wirken erst ab dem nächsten Bar (nie rückwirkend); Time-Exit und Flat-Zwang zum Schluss des Bars, der die Frist erreicht.
/// </summary>
public static class Pulse24Simulator
{
    public static TradeResult Simulate(IReadOnlyList<Bar1m> bars, int entryIdx, Pulse24Signal sig, ExitPlan plan, Pulse24Costs c,
        DateTime flattenUtc, MarketSegment segment, DateOnly tradingDay, bool targetFirstOnAmbiguous = false)
    {
        var tick = c.TickSize; var dir = sig.Direction; var slip = c.SlippageTicksMarket * tick;
        var eb = bars[entryIdx];
        var entry = eb.Open + dir * slip;
        int stopT, tgtT;
        switch (plan.Kind)
        {
            case ExitKind.Volatility:
                stopT = Math.Max(8, (int)Math.Round(1.5 * sig.Atr15 / tick)); tgtT = Math.Max(8, (int)Math.Round(2.25 * sig.Atr15 / tick)); break;
            case ExitKind.Structural:
                var ext = dir > 0 ? sig.SignalBarLow - 2 * tick : sig.SignalBarHigh + 2 * tick;
                stopT = Math.Max(8, (int)Math.Round(Math.Abs(entry - ext) / tick)); tgtT = (int)Math.Round(1.5 * stopT); break;
            case ExitKind.Native:
                stopT = sig.NativeStopTicks ?? plan.StopTicks; tgtT = sig.NativeTargetTicks ?? plan.TargetTicks; break;
            default:
                stopT = plan.StopTicks; tgtT = plan.TargetTicks; break;
        }
        var trailing = plan.Management is Management.TrailFixed30 or Management.TrailAtr or Management.TrailStructural or Management.Stepwise;
        if (trailing) tgtT = 120;
        var stop = entry - dir * stopT * tick;
        var target = entry + dir * tgtT * tick;
        var through = c.TargetTradeThroughTicks * tick;
        var deadline = eb.StartUtc.AddMinutes(plan.MaxHoldMinutes);
        if (flattenUtc < deadline) deadline = flattenUtc;
        double mfe = 0, mae = 0; var best = entry; bool ambiguous = false;

        TradeResult Done(DateTime t, double px, string why)
        {
            var gross = (px - entry) * dir / tick;
            var net = gross * c.TickValue - 2 * c.FeePerSideUsd;
            return new TradeResult(sig.Family, dir, tradingDay, segment, sig.BarStartUtc, eb.StartUtc, entry, t, px, why, stopT, tgtT, gross, net, mfe, mae, ambiguous, sig.Reason);
        }

        for (var i = entryIdx; i < bars.Count; i++)
        {
            var b = bars[i];
            if (b.StartUtc >= deadline)
                return Done(b.StartUtc, b.Open - dir * slip, i == entryIdx ? "Frist vor Einstieg" : "Frist nach Datenlücke (Open)");
            // Gap über Stop / Ziel zum Open (ab dem zweiten Bar)
            if (i > entryIdx)
            {
                if (dir > 0 ? b.Open <= stop : b.Open >= stop) return Done(b.StartUtc, b.Open - dir * slip, "Stop (Gap)");
                if (dir > 0 ? b.Open >= target + through : b.Open <= target - through) return Done(b.StartUtc, target, "Ziel (Gap)");
            }
            var stopHit = dir > 0 ? b.Low <= stop : b.High >= stop;
            var tgtHit = dir > 0 ? b.High >= target + through : b.Low <= target - through;
            if (stopHit && tgtHit)
            {
                ambiguous = true;
                if (targetFirstOnAmbiguous) { Track(b); return Done(b.EndUtc, target, "Ziel (mehrdeutig, Ziel zuerst)"); }
                Track(b); return Done(b.EndUtc, stop - dir * slip, "Stop (mehrdeutig, Stop zuerst)");
            }
            if (stopHit) { Track(b); return Done(b.EndUtc, stop - dir * slip, stop == entry - dir * stopT * tick ? "Stop" : "Stop (BE/Trail)"); }
            if (tgtHit) { Track(b); return Done(b.EndUtc, target, "Ziel"); }
            Track(b);
            if (b.EndUtc >= deadline) return Done(b.EndUtc, b.Close - dir * slip, deadline == flattenUtc ? "Flat vor Handelsschluss" : "Time-Exit");
            // Management – wirkt ab dem nächsten Bar
            best = dir > 0 ? Math.Max(best, b.High) : Math.Min(best, b.Low);
            double? ns = plan.Management switch
            {
                Management.Be20 when mfe >= 20 => entry,
                Management.Be30 when mfe >= 30 => entry,
                Management.Be40 when mfe >= 40 => entry,
                Management.BeCost30 when mfe >= 30 => entry + dir * 2 * tick,
                Management.TrailFixed30 when mfe >= 30 => best - dir * 30 * tick,
                Management.TrailAtr when mfe >= 30 => Round(best - dir * 2 * sig.Atr15, tick),
                Management.TrailStructural when mfe >= 30 => Extreme3(bars, i, dir),
                Management.Stepwise when mfe >= 60 => entry + dir * 40 * tick,
                Management.Stepwise when mfe >= 40 => entry + dir * 20 * tick,
                _ => null,
            };
            if (ns is { } s && (dir > 0 ? s > stop : s < stop)) stop = s;
        }
        var lb = bars[^1];
        return Done(lb.EndUtc, lb.Close - dir * slip, "Datenende");

        void Track(in Bar1m b)
        {
            var fav = dir > 0 ? (b.High - entry) / tick : (entry - b.Low) / tick;
            var adv = dir > 0 ? (entry - b.Low) / tick : (b.High - entry) / tick;
            if (fav > mfe) mfe = fav; if (adv > mae) mae = adv;
        }
    }

    private static double Round(double px, double tick) => Math.Round(px / tick) * tick;

    private static double Extreme3(IReadOnlyList<Bar1m> bars, int i, int dir)
    {
        double v = dir > 0 ? double.MaxValue : double.MinValue;
        for (var k = Math.Max(0, i - 2); k <= i; k++) v = dir > 0 ? Math.Min(v, bars[k].Low) : Math.Max(v, bars[k].High);
        return v;
    }
}
