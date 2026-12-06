using FluentAssertions;
using TradingBot.Application.MarketState;
using TradingBot.Application.MarketState.Setups;
using TradingBot.Application.Sessions;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.MarketState;

/// <summary>Regression der Lückenbehandlung im Mitschnitt (London 03.12.: drei Feed-Ausfälle). Lücke = MEHR als 60 s ohne Trade.
/// Geprüft über denselben Weg wie ein Lauf: DataGaps.Split → SessionGateStrategy → MultiTimeframeHost → Regel/Filter.</summary>
public sealed class DataGapTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 15, 14, 30, 0, TimeSpan.Zero);
    private static MarketTick Tk(DateTimeOffset t, decimal p, decimal v = 1, AggressorSide s = AggressorSide.Buy) =>
        new() { Symbol = "NQ", Timestamp = t, Price = p, Volume = v, Aggressor = s };
    private static MarketTick Tk(double sec, decimal p, decimal v = 1, AggressorSide s = AggressorSide.Buy) => Tk(T0.AddSeconds(sec), p, v, s);
    private const AggressorSide S = AggressorSide.Sell;
    private const long SixtySeconds = 600_000_000;   // in .NET-Ticks (100 ns)

    /// <summary>Long-Fall der Regeltests (5m-Tief 20103, Ausbruch 20102, 1m-Bestätigung 14:35, Triggerkerze Hoch 20110), lückenlos bis 382 s
    /// (Fülltrades 20104 alle 30 s ändern weder 5m-Tief noch 4RxV-Grenze). Der Triggertrade 20110,50 und ein Folgetrade kommen
    /// <paramref name="gapTicks"/> nach dem letzten Trade davor.</summary>
    private static List<MarketTick> LongWithGap(long gapTicks)
    {
        var t = new List<MarketTick>
        {
            Tk(0, 20103), Tk(30, 20104), Tk(60, 20104), Tk(90, 20104), Tk(120, 20104), Tk(150, 20104), Tk(180, 20104), Tk(210, 20104),
            Tk(240, 20104), Tk(270, 20104), Tk(299, 20103, 1, S), Tk(300, 20104),
            Tk(310, 20102, 1, S), Tk(320, 20101, 1, S), Tk(340, 20104), Tk(360, 20104),
            Tk(365, 20105), Tk(370, 20107, 2), Tk(380, 20110), Tk(382, 20110),
        };
        var after = t[^1].Timestamp.AddTicks(gapTicks);
        t.Add(Tk(after, 20110.50m));              // ohne Lücke der Trigger
        t.Add(Tk(after.AddSeconds(5), 20111));
        return t;
    }

    private static (SessionGateStrategy Gate, MultiTimeframeHost Host, IReadOnlyList<DataSegment> Segs) Feed(IMultiTimeframeStrategy s, List<MarketTick> ticks, bool seed = true)
    {
        var host = new MultiTimeframeHost(s, 0.25m, 4, defaultRangeScale: 4, m1Scale: 4, m5Scale: 6);
        if (seed)
            host.ResumeRange(4, 20096m, +1, new RangeBarSeed(T0, 20100m, 20100m, 20100m, 20100m, 1, 0, 1,
                new Dictionary<decimal, (decimal, decimal)> { [20100m] = (0m, 1m) }, null, null, T0, "synthetisch"));
        var segs = DataGaps.Split(ticks, ticks[0].Timestamp, ticks[^1].Timestamp.AddTicks(1));
        var gate = new SessionGateStrategy(host, segs.Select((g, k) => new SessionSegment($"s{k}", "Test", $"Abschnitt {k + 1}",
            DateOnly.FromDateTime(g.StartUtc.UtcDateTime), g.StartUtc, g.EndUtc, g.EndUtc)).ToList());
        foreach (var t in ticks) gate.OnTick(t);
        return (gate, host, segs);
    }

    [Theory]
    [InlineData(0L, 1)]          // genau 60 s: keine Lücke
    [InlineData(1L, 2)]          // 60 s + 100 ns: Lücke
    [InlineData(10_000L, 2)]     // 60,001 s: Lücke
    public void Exactly_60_seconds_is_no_gap_and_anything_above_splits_with_every_trade_exactly_once(long extra, int expected)
    {
        var ticks = LongWithGap(SixtySeconds + extra);
        int first = ticks.Count - 2;              // Index des ersten Trades nach der Lücke
        var segs = DataGaps.Split(ticks, T0, ticks[^1].Timestamp.AddTicks(1));
        segs.Should().HaveCount(expected);
        segs.SelectMany(g => Enumerable.Range(g.From, g.To - g.From)).Should().Equal(Enumerable.Range(0, ticks.Count), "jeder Trade genau einmal, in Reihenfolge");
        if (expected == 1) { segs[0].GapBefore.Should().BeNull(); return; }
        var after = segs[1];
        after.From.Should().Be(first, "der erste Trade nach der Lücke eröffnet den neuen Abschnitt");
        after.StartUtc.Should().Be(ticks[first].Timestamp);
        segs[0].EndUtc.Should().BeAfter(ticks[first - 1].Timestamp).And.BeOnOrBefore(ticks[first].Timestamp);
        after.GapBefore!.Seconds.Should().BeGreaterThan(60);
        after.GapBefore.Kind.Should().Be(GapKind.Unexplained, "14:31 UTC ist keine Börsenpause und es gibt keine Verbindungsdaten");
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(1L)]
    public void Across_a_gap_the_first_trade_counts_once_and_bar_candidate_and_chain_do_not_continue(long extra)
    {
        var ticks = LongWithGap(SixtySeconds + extra);
        int first = ticks.Count - 2; long ev = first + 1;   // Ereignisnummer des ersten Trades nach der Lücke (1-basiert)
        var obs = new SetupObserverStrategy();
        var (gate, host, segs) = Feed(obs, ticks);
        host.EventCount.Should().Be(ticks.Count, "jeder Trade erreicht den Host genau einmal");
        gate.Observations.Sum(o => o.Ticks).Should().Be(ticks.Count);
        var c = obs.Rule.Candidates.Single(x => x.Direction == "Long");
        if (extra == 0)
        {
            c.TriggerEvent.Should().Be(ev, "ohne Lücke (genau 60 s) löst der vorher festgelegte Trade aus");
            return;
        }
        gate.Observations.Should().HaveCount(2);
        gate.Observations[1].FirstTickUtc.Should().Be(ticks[first].Timestamp);
        gate.Observations[1].Ticks.Should().Be(2);
        // offener Kandidat: endet an der Lücke, der Trade danach löst nicht aus
        (c.Status, c.TriggerEvent).Should().Be(("beendet", (long?)null));
        c.EndReason.Should().Contain("Datenlücke");
        // alte 1m-Kerze 14:36 wird an der Lücke geschlossen und läuft nicht weiter
        var m1Old = host.Bars1.Single(b => b.Start == T0.AddMinutes(6));
        (m1Old.LastEvent, m1Old.ClosedAtTime).Should().Be((ev - 1, (DateTimeOffset?)segs[1].StartUtc));
        host.Bars1.Single(b => b.FirstEvent == ev).Start.Should().BeOnOrAfter(m1Old.PlannedEnd!.Value);
        // 5m: dieselbe Periode 14:35 vor und nach der Lücke → zwei getrennte Kerzen; die nach der Lücke gilt nicht als vollständig
        var m5 = host.Bars5.Where(b => b.Start == T0.AddMinutes(5)).ToList();
        m5.Should().HaveCount(2);
        (m5[0].LastEvent, m5[1].FirstEvent).Should().Be((ev - 1, ev));
        host.Readiness[^1].FirstCompleteM5Close.Should().BeNull("eine 5m-Kerze, die vor dem Datenbeginn des Abschnitts angefangen hat, ist kein Level");
        host.RangeChain(4)!.Settled.Should().BeFalse("die 4RxV-Kette startet nach der Lücke neu und muss wieder einschwingen");
    }

    [Fact]
    public void Filter_history_restarts_after_the_gap_and_indicators_become_usable_again_in_order()
    {
        // 6 min Bewegungsphasen, 61 s Lücke, 60 min Bewegungsphasen (Trade alle 0,5 s)
        var rnd = new Random(7); decimal p = 20000m; var ticks = new List<MarketTick>(); double sec = 0;
        void Phase(double until) { while (sec < until) { int dir = rnd.Next(2) == 0 ? 1 : -1, len = rnd.Next(5, 41); for (int i = 0; i < len && sec < until; i++) { p += dir * rnd.Next(0, 4) * 0.25m; ticks.Add(Tk(sec, p)); sec += 0.5; } } }
        Phase(360); sec += 61; Phase(sec + 3600);
        var strat = new SetupBacktestStrategy(true) { TickSize = 0.25m };
        var hist = new List<(DateTimeOffset T, int Bars)>();
        var host = new MultiTimeframeHost(strat, 0.25m, 4, defaultRangeScale: 2, m1Scale: 4, m5Scale: 6);   // London: 4RxV Scale 2
        host.AfterEvent = (s, t) => hist.Add((t.Timestamp, strat.Filter!.HistoryBarCount));
        var segs = DataGaps.Split(ticks, ticks[0].Timestamp, ticks[^1].Timestamp.AddTicks(1));
        segs.Should().HaveCount(2);
        var gate = new SessionGateStrategy(host, segs.Select((g, k) => new SessionSegment($"s{k}", "Test", $"A{k}", DateOnly.FromDateTime(g.StartUtc.UtcDateTime), g.StartUtc, g.EndUtc, g.EndUtc)).ToList());
        foreach (var t in ticks) gate.OnTick(t);

        var gapStart = segs[1].StartUtc;
        hist.Where(h => h.T < gapStart).Max(h => h.Bars).Should().Be(5, "vor der Lücke: 1m-Kerzen 14:30–14:34 vollständig");
        hist.First(h => h.T >= gapStart).Bars.Should().Be(0, "Filter-Vorgeschichte (HA/HVN) beginnt nach der Lücke bei 0");
        // erste 1m-Kerze, die nach dem Abschnittsbeginn anfängt, = volle Minute danach
        var m1Start = new DateTimeOffset(gapStart.UtcTicks - gapStart.UtcTicks % TimeSpan.TicksPerMinute, TimeSpan.Zero).AddMinutes(1);
        var m5Start = new DateTimeOffset(gapStart.UtcTicks - gapStart.UtcTicks % (5 * TimeSpan.TicksPerMinute), TimeSpan.Zero).AddMinutes(5);
        var rd = host.Readiness[^1];
        rd.SegmentStart.Should().Be(gapStart);
        rd.FirstCompleteM1Close.Should().BeOnOrAfter(m1Start.AddMinutes(1)).And.BeBefore(m1Start.AddMinutes(1).AddSeconds(1));
        rd.FirstCompleteM5Close.Should().BeOnOrAfter(m5Start.AddMinutes(5)).And.BeBefore(m5Start.AddMinutes(5).AddSeconds(1));
        rd.RangeSettledAt.Should().NotBeNull("die neu gestartete Kette schwingt innerhalb der 60 min wieder ein");
        rd.RangeSettledAt.Should().BeAfter(gapStart, "4RxV muss nach der Lücke neu einschwingen (ohne Start C)");
        rd.FirstReadyAt.Should().Be(new[] { rd.FirstCompleteM1Close!.Value, rd.FirstCompleteM5Close!.Value, rd.FirstCompleteRangeClose!.Value }.Max(),
            "Einstiege erst, wenn alle Sichten wieder belegt sind");
        hist[^1].Bars.Should().BeLessThan(100, "Heavy Absorption bleibt bis 100 vollständige 1m-Kerzen nach der Lücke nicht auswertbar");
    }

    [Fact]
    public void Gap_kinds_are_told_apart_exchange_pause_feed_outage_and_unexplained()
    {
        // CME-Tagespause 16:00–17:00 Chicago = 22:00–23:00 UTC im Winter
        var (k1, e1) = DataGaps.Classify(new DateTimeOffset(2026, 12, 2, 21, 59, 59, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 23, 0, 0, TimeSpan.Zero), null);
        (k1, e1).Should().Match<(GapKind, string)>(x => x.Item1 == GapKind.TradingPause && x.Item2.Contains("16:00–17:00 Chicago"));
        // Ausfall 02:16:30–02:27:39 MEZ = 01:16:30–01:27:39 UTC, belegt im ATAS-Log
        var outage = new[] { new FeedOutage(new DateTimeOffset(2026, 12, 3, 1, 16, 30, TimeSpan.Zero), new DateTimeOffset(2026, 12, 3, 1, 27, 39, TimeSpan.Zero), "ATAS-Log Zeile 296 → 330") };
        var (k2, e2) = DataGaps.Classify(new DateTimeOffset(2026, 12, 3, 1, 16, 29, TimeSpan.Zero), new DateTimeOffset(2026, 12, 3, 1, 27, 40, TimeSpan.Zero), outage);
        k2.Should().Be(GapKind.FeedOutage); e2.Should().Contain("Zeile 296");
        var (k3, _) = DataGaps.Classify(new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 3, 9, 1, 5, TimeSpan.Zero), outage);
        k3.Should().Be(GapKind.Unexplained, "ohne Beleg wird kein Feed-Ausfall behauptet");
        // Wochenende: Fr 16:00 Chicago bis So 17:00 Chicago
        DataGaps.Classify(new DateTimeOffset(2026, 12, 4, 21, 59, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 6, 23, 0, 1, TimeSpan.Zero), null).Kind.Should().Be(GapKind.TradingPause);
    }
}
