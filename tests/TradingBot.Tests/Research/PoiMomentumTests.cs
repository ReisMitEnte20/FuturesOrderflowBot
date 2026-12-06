using FluentAssertions;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>Regeln aus docs/POI_MOMENTUM_RULES.md: Trailing nie rückwirkend und nur enger, Positionsgröße/Tageslimit, Setups A/B, Katalog.</summary>
public class PoiMomentumTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 2, 8, 0, 0, TimeSpan.Zero);

    private static Candle C(int i, decimal o, decimal h, decimal l, decimal c) =>
        new() { Symbol = "MNQ", OpenTime = T0.AddMinutes(i), CloseTime = T0.AddMinutes(i + 1), Open = o, High = h, Low = l, Close = c, Volume = 100 };

    private static List<Candle> TrailBars() => new()
    {
        C(0, 99.5m, 100m, 99m, 100m),       // vor dem Einstieg
        C(1, 100m, 101m, 99.75m, 101m),     // Einstieg: Fill 100, Stop 98, R = 2
        C(2, 101m, 102.5m, 100.5m, 102m),   // MFE 2,5 ≥ 1R → Trailing aktiv ab diesem Schluss
        C(3, 102m, 102m, 99.5m, 100m),      // Tief 99,5 < Tiefs der zwei Kerzen davor
        C(4, 100m, 101m, 99.75m, 100.75m),
        C(5, 100.75m, 102m, 100m, 101.75m), // bestätigt das höhere Tief 99,5 am Schluss → Stop 99,25 ab Kerze 6
        C(6, 99m, 99.5m, 98.75m, 99m),      // Gap unter den neuen Stop → Ausstieg am Open
    };

    [Fact]
    public void Trailing_stop_from_a_confirmed_swing_applies_only_from_the_next_bar()
    {
        var sim = new PoiTradeSimulator(0.25m, 2m, 0m, 0m);
        var e = new PoiSimEntry(1, true, 98m, T0.AddMinutes(1), 100m, "2026-03-02");
        var t = sim.RunOne(TrailBars(), T0.AddHours(3), e, PoiExitPlan.TrailingSwing, out var skip)!;
        skip.Should().BeNull();
        t.Entry.Should().Be(100m);
        t.Target.Should().BeNull("beim Trailing-Test entfällt das 2R-Ziel");
        t.StopChanges.Should().ContainSingle();
        var ch = t.StopChanges[0];
        ch.From.Should().Be(98m); ch.To.Should().Be(99.25m);
        ch.At.Should().Be(T0.AddMinutes(6), "berechnet am Schluss der Kerze 5");
        ch.EffectiveFrom.Should().Be(T0.AddMinutes(6), "gilt erst ab der nächsten Kerze");
        t.ExitReason.Should().Be("TrailingStop");
        t.Exit.Should().Be(99m, "Gap unter den Stop → Fill am OPEN");
        t.ExitUtc.Should().Be(T0.AddMinutes(6));
        t.Net.Should().Be(-2m);
    }

    [Fact]
    public void Fixed_2R_keeps_initial_stop_and_target()
    {
        var sim = new PoiTradeSimulator(0.25m, 2m, 0m, 0m);
        var t = sim.RunOne(TrailBars(), T0.AddHours(3), new PoiSimEntry(1, true, 98m, T0.AddMinutes(1), 100m, "d"), PoiExitPlan.Fixed2R, out _)!;
        t.Target.Should().Be(104m);
        t.StopChanges.Should().BeEmpty();
        t.FinalStop.Should().Be(98m);
    }

    [Fact]
    public void A_stop_never_loosens()
    {
        // Short: Stop 102; ein späteres „tieferes Hoch“ über dem aktuellen Stop darf ihn nicht nach oben ziehen.
        var bars = new List<Candle>
        {
            C(0, 100.5m, 101m, 100m, 100m), C(1, 100m, 100.25m, 99m, 99m), C(2, 99m, 99.5m, 97.5m, 97.75m),
            C(3, 97.75m, 101.75m, 97.5m, 101.5m), C(4, 101.5m, 101.5m, 100m, 100.25m), C(5, 100.25m, 101m, 99m, 99.25m), C(6, 99.25m, 99.5m, 98m, 98.25m),
        };
        var t = new PoiTradeSimulator(0.25m, 2m, 0m, 0m).RunOne(bars, T0.AddHours(3), new PoiSimEntry(2, false, 102m, T0.AddMinutes(1), 100m, "d"), PoiExitPlan.TrailingSwing, out _)!;
        t.StopChanges.Should().OnlyContain(c => c.To < c.From, "ein Stop wird nur enger");
    }

    [Fact]
    public void Sizing_rounds_down_caps_and_skips_when_one_contract_does_not_fit()
    {
        var sim = new PoiTradeSimulator(0.25m, 2m, 0m, 0m);
        var bars = TrailBars();
        var s = new PoiSimSession(bars, T0.AddHours(3), new[] { new PoiSimEntry(1, true, 98m, T0.AddMinutes(1), 100m, "d") });
        sim.PlannedRiskPerContract(s.Entries[0]).Should().Be(4m);
        sim.RunSequential(new[] { s }, PoiExitPlan.Fixed2R, new PoiSizing(50m, 5, null)).Trades.Single().Qty.Should().Be(5, "floor(50/4)=12, begrenzt auf 5");
        sim.RunSequential(new[] { s }, PoiExitPlan.Fixed2R, new PoiSizing(9m, 5, null)).Trades.Single().Qty.Should().Be(2);
        var (tr, sk) = sim.RunSequential(new[] { s }, PoiExitPlan.Fixed2R, new PoiSizing(3m, 5, null));
        tr.Should().BeEmpty(); sk.Single().Reason.Should().StartWith("1 MNQ passt nicht");
    }

    [Fact]
    public void Daily_loss_limit_is_shared_by_london_and_new_york_of_the_same_day()
    {
        var sim = new PoiTradeSimulator(0.25m, 2m, 0m, 0m);
        var lon = new List<Candle> { C(0, 100m, 100m, 100m, 100m), C(1, 100m, 100m, 97m, 97m), C(2, 97m, 97m, 97m, 97m) };
        var ny = new List<Candle> { C(300, 100m, 100m, 100m, 100m), C(301, 100m, 101m, 99.5m, 100m), C(302, 100m, 100m, 100m, 100m) };
        var a = new PoiSimSession(lon, T0.AddHours(3), new[] { new PoiSimEntry(1, true, 98m, T0.AddMinutes(1), 100m, "2026-03-02") });
        var b = new PoiSimSession(ny, T0.AddHours(8), new[] { new PoiSimEntry(2, true, 98m, T0.AddMinutes(301), 100m, "2026-03-02") });
        var (tr, sk) = sim.RunSequential(new[] { a, b }, PoiExitPlan.Fixed2R, new PoiSizing(100m, 1, 3m));
        tr.Should().ContainSingle().Which.Net.Should().Be(-4m, "Stop 98 erreicht");
        sk.Single().Reason.Should().Be("Tagesverlustlimit erreicht", "kein Reset in der Mittagspause");
    }

    private static PlannedSessionWindow W() => new("London", "London", DateOnly.FromDateTime(T0.UtcDateTime), T0, T0.AddHours(3), T0.AddHours(3).AddMinutes(-5));

    private static PoiLevel Line100() => PoiCatalog.Line("london-hoch", "london-hoch", 100m, 0.25m, "London 27.02.", "Test", T0.AddHours(-20));

    [Fact]
    public void Setup_A_pullback_from_above_reclaims_and_triggers_above_the_reclaim_high()
    {
        var bars = new List<Candle>();
        for (int i = 0; i < 35; i++) bars.Add(C(i, 102m, 102.5m, 101.5m, 102m));
        bars.Add(C(35, 102m, 102m, 99.75m, 100.75m));     // Berührung (Tief ≤ 100,25) und Rückeroberung (Schluss > 100,25)
        bars.Add(C(36, 100.75m, 101m, 100.5m, 100.75m));  // kein Trigger
        bars.Add(C(37, 100.75m, 102.5m, 100.5m, 102.25m)); // Schluss > Hoch der Rückeroberungskerze 102 → Trigger
        bars.Add(C(38, 102.25m, 103m, 102m, 102.5m));
        var rx = new PoiReactionDetector(0.25m, 1m).Run(W(), bars, _ => null, new[] { Line100() });
        rx.Should().ContainSingle();
        var r = rx[0];
        r.Setup.Should().Be("A"); r.Direction.Should().Be("Long"); r.Status.Should().Be("bestätigt");
        r.Stop.Should().Be(99.5m, "tiefstes Tief seit der Berührung 99,75 − 1 Tick");
        r.DecidedAt.Should().Be(T0.AddMinutes(38));
        r.Variants["momentum"].Should().Be("daten-fehlen", "ohne Footprint kein Delta");
        r.Steps.Select(s => s.Kind).Should().ContainInOrder("Level", "Annäherung", "Berührung", "Rückeroberung", "Trigger", "Kerze", "Delta", "Volumen", "VWAP", "Supertrend", "Heavy Absorption", "Signal");
        r.Steps.Single(s => s.Kind == "Supertrend").Result.Should().Be("nicht auswertbar");
    }

    [Fact]
    public void Setup_B_breakout_from_below_holds_the_retest_and_is_never_also_A()
    {
        var bars = new List<Candle>();
        for (int i = 0; i < 20; i++) bars.Add(C(i, 99m, 99.5m, 98.5m, 99m));
        bars.Add(C(20, 99m, 101.25m, 99m, 101m));         // Durchbruch: Schluss > 100,25
        bars.Add(C(21, 101m, 101.75m, 100.75m, 101.5m));
        bars.Add(C(22, 101.5m, 101.5m, 100.25m, 100.75m)); // Rücktest: Tief ≤ 100,25, kein Schluss < 99,75
        bars.Add(C(23, 100.75m, 102m, 100.5m, 101.75m));   // Schluss > Hoch der Rücktestkerze 101,5 → Trigger
        bars.Add(C(24, 101.75m, 102m, 101.5m, 101.75m));
        var det = new PoiReactionDetector(0.25m, 1m);
        var rx = det.Run(W(), bars, _ => null, new[] { Line100() });
        rx.Should().ContainSingle();
        rx[0].Setup.Should().Be("B");
        rx[0].Stop.Should().Be(100m, "tiefstes Tief seit dem Rücktest 100,25 − 1 Tick");
        det.AbConflicts.Should().Be(0);
    }

    [Fact]
    public void Session_levels_are_never_labelled_as_previous_day_and_missing_history_blocks_only_that_type()
    {
        var lon = new PoiSessionData("London", new DateOnly(2026, 3, 2), T0, T0.AddHours(3), 105m, 95m, null);
        var (levels, missing) = PoiCatalog.StaticLevels(lon, null, 0.25m, 1m);
        levels.Select(l => l.Type).Should().BeEquivalentTo(new[] { "london-hoch", "london-tief" });
        levels.Single(l => l.Type == "london-hoch").Label.Should().StartWith("vorheriges London-Hoch");
        missing.Keys.Should().Contain(new[] { "vortag-hoch", "vortag-vah", "ny-hoch", "london-poc" });
        levels.Should().OnlyContain(l => l.KnownAt == T0.AddHours(3), "bekannt erst ab Sessionende");
    }

    [Fact]
    public void Lvn_is_a_valley_between_two_volume_areas_not_a_thin_tail()
    {
        var vol = new Dictionary<decimal, decimal>
        {
            [100m] = 5, [101m] = 100, [102m] = 90, [103m] = 10, [104m] = 8, [105m] = 80, [106m] = 60, [107m] = 4, [108m] = 3,
        };
        PoiCatalog.Lvn(vol, 1m).Should().Equal(new[] { (103m, 104m) }, "Tal 103–104 zwischen 101/102 und 105; Ränder 100 und 107–108 sind keine LVN");
    }
}
