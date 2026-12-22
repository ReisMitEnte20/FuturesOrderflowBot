namespace TradingBot.Pulse24;

public sealed record BacktestOptions(
    DateOnly EntryFrom, DateOnly EntryTo, ExitPlan Exit, int DelayBars = 0, bool TargetFirstOnAmbiguous = false,
    int? MaxEntriesOverride = null, DateTime? EmitFromUtc = null);

public sealed record BacktestRun(IReadOnlyList<TradeResult> Trades, IReadOnlyDictionary<string, int> Rejections, IReadOnlyList<DateOnly> TradingDays,
    IReadOnlyList<(Pulse24Signal Signal, int EntryIdx)> Entries);

/// <summary>
/// Ereignisgetriebener Backtest: Bar für Bar → Kern (kausal) → Signal → Gate beim Fill-Zeitpunkt (Open des nächsten Bars) → konservative Simulation.
/// Eine Familie oder ein Portfolio (alle übergebenen Familien, feste Priorität, max. 1 Position).
/// </summary>
public static class Pulse24Backtest
{
    public static readonly Pulse24Family[] Priority =
    {
        Pulse24Family.S4LiquiditySweep, Pulse24Family.S6DirectionalChange, Pulse24Family.S1MomentumExpansion,
        Pulse24Family.S2MomentumPullback, Pulse24Family.S5TransientImpactReversal, Pulse24Family.S3AbsorptionReversal,
    };

    public static BacktestRun Run(IReadOnlyList<Bar1m> bars, CmeEquityCalendar cal, Pulse24Config cfg, IEnumerable<Pulse24Family> families,
        BacktestOptions o, Pulse24Parameters? p = null)
    {
        var fam = families.ToHashSet();
        var core = new Pulse24Core(cal, p, fam) { EmitFromUtc = o.EmitFromUtc };
        var risk = o.MaxEntriesOverride is { } m ? cfg.Risk with { MaxEntriesPerTradingDay = m } : cfg.Risk;
        var gate = new Pulse24RiskGate(cal, risk, cfg.Costs);
        var trades = new List<TradeResult>();
        var entries = new List<(Pulse24Signal, int)>();
        var rej = new Dictionary<string, int>();
        var days = new SortedSet<DateOnly>();
        DateTime busyUntil = DateTime.MinValue;
        Pulse24Signal? pending = null; int pendingIdx = -1;

        for (var i = 0; i < bars.Count; i++)
        {
            var b = bars[i];
            var tday = cal.TradingDay(b.StartUtc);
            if (tday >= o.EntryFrom && tday <= o.EntryTo && cal.IsOpen(b.StartUtc)) days.Add(tday);

            if (pending is not null && i == pendingIdx)
            {
                var sig = pending; pending = null;
                // Kontinuität: Fill nur, wenn kein Datenloch zwischen Signal und Fill (≤ 2 min + Verzögerung)
                if ((b.StartUtc - sig.BarCloseUtc).TotalMinutes > 1 + o.DelayBars) Count(rej, "Datenlücke nach Signal");
                else if (cal.TradingDay(b.StartUtc) is var fd && (fd < o.EntryFrom || fd > o.EntryTo)) { }
                else
                {
                    var d = gate.Check(sig.Family, sig.Direction, b.StartUtc, b.StartUtc < busyUntil);
                    if (!d.Approved) Count(rej, d.Reason);
                    else
                    {
                        gate.OnEntry(b.StartUtc);
                        var flatten = cal.NextCloseUtc(b.StartUtc).AddMinutes(-cfg.Risk.FlattenBeforeCloseMinutes);
                        var plan = sig.Family == Pulse24Family.S6DirectionalChange && o.Exit.Name == "E3" && o.Exit.Management == Management.None
                            ? o.Exit with { Kind = ExitKind.Native, Name = "native" } : o.Exit;
                        var t = Pulse24Simulator.Simulate(bars, i, sig, plan, cfg.Costs, flatten, cal.Segment(b.StartUtc), cal.TradingDay(b.StartUtc), o.TargetFirstOnAmbiguous);
                        trades.Add(t); entries.Add((sig, i));
                        busyUntil = t.ExitUtc;
                        gate.OnExit(sig.Family, sig.Direction, t.EntryUtc, t.ExitUtc, t.NetUsd);
                    }
                }
            }

            var sigs = core.OnBarClosed(b);
            if (sigs.Count > 0 && pending is null)
            {
                var chosen = sigs.OrderBy(s => Array.IndexOf(Priority, s.Family)).First();
                var sday = cal.TradingDay(b.StartUtc);
                if (sday >= o.EntryFrom.AddDays(-1) && sday <= o.EntryTo) { pending = chosen; pendingIdx = i + 1 + o.DelayBars; }
                if (sigs.Count > 1) Count(rej, "gleichzeitiges Signal einer niedriger priorisierten Familie");
            }
        }
        return new BacktestRun(trades, rej, days.ToList(), entries);
    }

    /// <summary>Gleiche Einstiege, anderer Exit: jeder Trade unabhängig neu simuliert (Register §4, explorativ).</summary>
    public static List<TradeResult> Resimulate(IReadOnlyList<Bar1m> bars, CmeEquityCalendar cal, Pulse24Config cfg,
        IReadOnlyList<(Pulse24Signal Signal, int EntryIdx)> entries, ExitPlan plan, Pulse24Costs? costs = null, bool targetFirst = false)
    {
        var list = new List<TradeResult>(entries.Count);
        foreach (var (sig, idx) in entries)
        {
            var b = bars[idx];
            var flatten = cal.NextCloseUtc(b.StartUtc).AddMinutes(-cfg.Risk.FlattenBeforeCloseMinutes);
            list.Add(Pulse24Simulator.Simulate(bars, idx, sig, plan, costs ?? cfg.Costs, flatten, cal.Segment(b.StartUtc), cal.TradingDay(b.StartUtc), targetFirst));
        }
        return list;
    }

    /// <summary>Zufallskontrolle K0: gleiche Anzahl je Tag und Segment, zufällige Minute und Richtung, gleicher Exit, fester Seed.</summary>
    public static double RandomControlNet(IReadOnlyList<Bar1m> bars, CmeEquityCalendar cal, Pulse24Config cfg, IReadOnlyList<TradeResult> trades,
        ExitPlan plan, Dictionary<(DateOnly, MarketSegment), List<int>> index, int seed)
    {
        var rng = new Random(seed);
        double sum = 0;
        foreach (var t in trades)
        {
            if (!index.TryGetValue((t.TradingDay, t.Segment), out var pool) || pool.Count == 0) continue;
            var idx = pool[rng.Next(pool.Count)];
            var dir = rng.Next(2) == 0 ? 1 : -1;
            var b = bars[idx];
            var flatten = cal.NextCloseUtc(b.StartUtc).AddMinutes(-cfg.Risk.FlattenBeforeCloseMinutes);
            if ((flatten - b.StartUtc).TotalMinutes < cfg.Risk.NoNewEntriesBeforeCloseMinutes - cfg.Risk.FlattenBeforeCloseMinutes) continue;
            var sig = new Pulse24Signal(t.Family, dir, b.StartUtc.AddMinutes(-1), b.Open, b.High, b.Low, double.NaN, t.StopTicks, t.TargetTicks, "K0");
            var p = plan.Kind == ExitKind.Native ? plan with { Kind = ExitKind.Fixed, StopTicks = t.StopTicks, TargetTicks = t.TargetTicks } : plan;
            sum += Pulse24Simulator.Simulate(bars, idx, sig, p, cfg.Costs, flatten, t.Segment, t.TradingDay).NetUsd;
        }
        return sum;
    }

    public static Dictionary<(DateOnly, MarketSegment), List<int>> SegmentIndex(IReadOnlyList<Bar1m> bars, CmeEquityCalendar cal, DateOnly from, DateOnly to)
    {
        var d = new Dictionary<(DateOnly, MarketSegment), List<int>>();
        for (var i = 0; i < bars.Count - 1; i++)
        {
            var t = bars[i].StartUtc;
            var day = cal.TradingDay(t);
            if (day < from || day > to) continue;
            var seg = cal.Segment(t);
            if (seg == MarketSegment.Closed) continue;
            if (!d.TryGetValue((day, seg), out var l)) d[(day, seg)] = l = new();
            l.Add(i);
        }
        return d;
    }

    private static void Count(Dictionary<string, int> d, string reason)
    {
        var k = reason.Split(" bis ")[0]; // Uhrzeiten aus Gründen entfernen, damit die Ablehnungen zählbar bleiben
        d[k] = d.TryGetValue(k, out var v) ? v + 1 : 1;
    }
}
