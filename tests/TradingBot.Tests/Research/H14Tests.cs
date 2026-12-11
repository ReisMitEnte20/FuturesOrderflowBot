using FluentAssertions;
using TradingBot.Application.Strategies.Research;
using TradingBot.DevDashboard.Services.Research;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>H14 (docs/LUCID_H14_REGISTER.md): kein Zukunftswissen, Entscheidung am Kerzenschluss, Vorpool-Quantile, Value-Area, Kompression + gehaltener Rücktest,
/// gescheiterter Gegenimpuls, fehlende Footprint-Minuten, Consistency-Abstand.</summary>
public class H14Tests
{
    private static readonly DateTimeOffset T0 = new(2026, 5, 4, 13, 30, 0, TimeSpan.Zero);
    private const decimal Tick = 0.25m;

    private static Candle C(int i, decimal o, decimal h, decimal l, decimal c) =>
        new() { Symbol = "MNQ", OpenTime = T0.AddMinutes(i), CloseTime = T0.AddMinutes(i + 1), Open = o, High = h, Low = l, Close = c, Volume = 100 };

    private static H14Session S(List<Candle> b, List<decimal?> d, decimal? vah = null, decimal? val = null) =>
        new(b, d, b.Select((x, i) => (IReadOnlyList<(decimal, decimal, decimal)>?)new List<(decimal, decimal, decimal)> { (x.Close, 50m, 50m + (d[i] ?? 0m)) }).ToList(),
            T0.AddMinutes(150), vah, val);

    private static H14Pool Pool(decimal d5 = 10, decimal p5 = 2, decimal e5 = 0.05m, decimal p30 = 5, decimal dq = 100, List<(int, decimal)>? r15 = null) =>
        new(20, d5, p5, e5, 4m, d5, p5, e5, p30, dq, dq, r15 ?? new List<(int, decimal)>());

    [Fact]
    public void Quantile_uses_nearest_rank_and_empty_is_zero()
    {
        MarketBehaviorH14.Quantile(new decimal[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 }, 0.6m).Should().Be(6m);
        MarketBehaviorH14.Quantile(new decimal[] { 5, 1, 3 }, 0.5m).Should().Be(3m);
        MarketBehaviorH14.Quantile(Array.Empty<decimal>(), 0.8m).Should().Be(0m);
    }

    [Fact]
    public void ValueArea_expands_from_poc_to_seventy_percent()
    {
        var vol = new Dictionary<decimal, decimal> { [100m] = 10, [100.25m] = 20, [100.5m] = 50, [100.75m] = 15, [101m] = 5 };
        var va = MarketBehaviorH14.ValueArea(vol)!.Value;
        va.Poc.Should().Be(100.5m);
        va.Val.Should().Be(100.25m);   // 50 + 20 (unten) = 70 % von 100
        va.Vah.Should().Be(100.5m);
        MarketBehaviorH14.ValueArea(new Dictionary<decimal, decimal>()).Should().BeNull();
    }

    [Fact]
    public void Pool_quantiles_come_only_from_given_prior_sessions()
    {
        var bars = Enumerable.Range(0, 40).Select(i => C(i, 100 + i, 101 + i, 99 + i, 100 + i)).ToList();
        var f = MarketBehaviorH14.Features(S(bars, bars.Select(_ => (decimal?)20m).ToList()));
        var p = MarketBehaviorH14.Pool(new[] { f });
        p.Sessions.Should().Be(1);
        p.D5q60.Should().Be(100m);    // 5 × 20
        p.P5q60.Should().Be(5m);      // Close(t) − Close(t−5)
        p.P30q60.Should().Be(30m);
    }

    [Fact]
    public void H1_signal_is_decided_at_bar_close_and_does_not_change_with_future_bars()
    {
        // ruhige Kerzen, dann Anstieg mit kleinem Delta = ungewöhnlich hoher Preisfortschritt je Delta
        var bars = new List<Candle>(); var d = new List<decimal?>();
        for (int i = 0; i < 20; i++) { bars.Add(C(i, 100, 100.5m, 99.5m, 100)); d.Add(0m); }
        for (int i = 20; i < 26; i++) { bars.Add(C(i, 100 + (i - 20) * 2, 102 + (i - 20) * 2, 99.75m + (i - 20) * 2, 102 + (i - 20) * 2)); d.Add(5m); }
        var full = S(bars, d);
        var sig = MarketBehaviorH14.Detect("H1a", full, Pool(), Tick, 15, TimeSpan.FromMinutes(20));
        sig.Should().NotBeEmpty();
        var first = sig[0];
        first.DecidedAt.Should().Be(bars[first.Bar].CloseTime);   // Fill frühestens zum Open der Folgekerze
        first.Long.Should().BeTrue();
        // Kerzen nach der Signalkerze verändern (Absturz) → frühere Signale bleiben identisch
        var crash = bars.Take(first.Bar + 1).Concat(Enumerable.Range(first.Bar + 1, 10).Select(i => C(i, 80, 81, 70, 71))).ToList();
        var d2 = d.Take(first.Bar + 1).Concat(Enumerable.Repeat((decimal?)-500m, 10)).ToList();
        var again = MarketBehaviorH14.Detect("H1a", S(crash, d2), Pool(), Tick, 15, TimeSpan.FromMinutes(20));
        again.Should().ContainEquivalentOf(first);
    }

    [Fact]
    public void Missing_footprint_minute_blocks_delta_signal_but_not_price_control()
    {
        var bars = new List<Candle>(); var d = new List<decimal?>();
        for (int i = 0; i < 20; i++) { bars.Add(C(i, 100, 100.5m, 99.5m, 100)); d.Add(0m); }
        for (int i = 20; i < 26; i++) { bars.Add(C(i, 100 + (i - 20) * 2, 102 + (i - 20) * 2, 99.75m + (i - 20) * 2, 102 + (i - 20) * 2)); d.Add(null); }
        MarketBehaviorH14.Detect("H1a", S(bars, d), Pool(), Tick, 15, TimeSpan.FromMinutes(20)).Should().BeEmpty();
        MarketBehaviorH14.Detect("H1c", S(bars, d), Pool(), Tick, 15, TimeSpan.FromMinutes(20)).Should().NotBeEmpty();
    }

    [Fact]
    public void H3_compression_breakout_then_held_retest_gives_entry_with_stop_below_box()
    {
        var bars = new List<Candle>(); var d = new List<decimal?>();
        for (int i = 0; i < 30; i++) { bars.Add(C(i, 100, 100.5m, 99.75m, 100.25m)); d.Add(0m); }     // enge Box 99,75–100,5
        bars.Add(C(30, 100.25m, 102, 100.25m, 101.75m)); d.Add(10m);                                     // Ausbruch: Schluss > 100,5 + 1 Tick
        bars.Add(C(31, 101.75m, 102, 100.5m, 101.5m)); d.Add(3m);                                        // Rücktest: Low ≤ 100,5 + 2 Ticks, Schluss darüber
        for (int i = 32; i < 40; i++) { bars.Add(C(i, 101.5m, 102, 101, 101.5m)); d.Add(0m); }
        var pool = Pool(r15: Enumerable.Range(14, 60).Select(i => (i, 10m)).ToList());                  // Median R15 im Vorpool 10 → 0,75 ist kompakt
        var a = MarketBehaviorH14.Detect("H3a", S(bars, d), pool, Tick, 15, TimeSpan.FromMinutes(20));
        a.Should().ContainSingle(x => x.Bar == 31 && x.Long && x.Stop == 100.25m);                        // min(100,5; 100,5) − 1 Tick
        var b = MarketBehaviorH14.Detect("H3b", S(bars, d.Select((x, i) => i == 31 ? (decimal?)-3m : x).ToList()), pool, Tick, 15, TimeSpan.FromMinutes(20));
        b.Should().BeEmpty();                                                                             // Rücktest gegen das Delta → abgelehnt
        var noCompression = Pool(r15: Enumerable.Range(14, 60).Select(i => (i, 1m)).ToList());
        MarketBehaviorH14.Detect("H3a", S(bars, d), noCompression, Tick, 15, TimeSpan.FromMinutes(20)).Should().BeEmpty();
    }

    [Fact]
    public void H4_failed_counter_impulse_triggers_on_break_of_counter_bar()
    {
        var bars = new List<Candle>(); var d = new List<decimal?>();
        for (int i = 0; i < 35; i++) { decimal p = 100 + i * 0.5m; bars.Add(C(i, p, p + 0.75m, p - 0.25m, p + 0.5m)); d.Add(10m); }
        decimal q = 117.5m;
        bars.Add(C(35, q, q + 0.5m, q - 1m, q - 0.25m)); d.Add(-300m);   // kräftiges Gegendelta, Gegenbewegung 0,25 ≤ 25 % von 1,5
        bars.Add(C(36, q - 0.25m, q + 1m, q - 0.5m, q + 0.75m)); d.Add(20m); // Schluss über dem Hoch der Gegenkerze
        for (int i = 37; i < 45; i++) { bars.Add(C(i, q + 1, q + 1.5m, q + 0.5m, q + 1)); d.Add(0m); }
        var a = MarketBehaviorH14.Detect("H4a", S(bars, d), Pool(p30: 5m, dq: 100m), Tick, 15, TimeSpan.FromMinutes(20));
        a.Should().ContainSingle(x => x.Bar == 36 && x.Long && x.Stop == q - 1m - Tick);
        MarketBehaviorH14.Detect("H4a", S(bars, d.Select((x, i) => i == 35 ? (decimal?)-50m : x).ToList()), Pool(p30: 5m, dq: 100m), Tick, 15, TimeSpan.FromMinutes(20))
            .Should().BeEmpty();                                                                         // Gegendelta zu schwach
    }

    [Fact]
    public void H2_control_and_acceptance_need_prior_value_area()
    {
        var bars = new List<Candle>(); var d = new List<decimal?>();
        for (int i = 0; i < 60; i++) { decimal p = i < 20 ? 100 : 106; bars.Add(C(i, p, p + 0.5m, p - 0.5m, p)); d.Add(0m); }
        MarketBehaviorH14.Detect("H2c", S(bars, d), Pool(), Tick, 15, TimeSpan.FromMinutes(20)).Should().BeEmpty();      // ohne Vorsession-Level kein Signal
        var c = MarketBehaviorH14.Detect("H2c", S(bars, d, vah: 104m, val: 98m), Pool(), Tick, 15, TimeSpan.FromMinutes(20));
        c.Should().ContainSingle(x => x.Bar == 30 && x.Long && x.Stop == 103.5m);                                             // t0 = 20, Signal an t0 + 10
        MarketBehaviorH14.Detect("H2a", S(bars, d, vah: 104m, val: 98m), Pool(), Tick, 15, TimeSpan.FromMinutes(20)).Should().ContainSingle(x => x.Bar == 30);
    }

    [Fact]
    public void GapToPass_uses_target_or_best_day_over_consistency()
    {
        OrderflowV2Service.GapToPass(2000m, 1500m, 3000m, 0.40m).Should().Be(1750m);   // 1.500 / 0,4 = 3.750
        OrderflowV2Service.GapToPass(-100m, 0m, 3000m, 0.40m).Should().Be(3100m);
        OrderflowV2Service.GapToPass(3500m, 1000m, 3000m, 0.40m).Should().Be(0m);
    }
}
