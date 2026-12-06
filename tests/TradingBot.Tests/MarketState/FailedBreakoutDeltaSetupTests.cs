using FluentAssertions;
using TradingBot.Application.MarketState;
using TradingBot.Application.MarketState.Setups;
using TradingBot.Application.Sessions;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.MarketState;

/// <summary>Regel „Gescheiterter Ausbruch mit Delta-Bestätigung“ V1 – ausdrücklich SYNTHETISCHE Fälle mit vorher festgelegtem Trigger-Trade.
/// Raster wie die Charts: 5m Scale 6 (1,5), 1m Scale 4 (1,0), 4RxV Scale 4 (R = 4,0); Tick 0,25.</summary>
public sealed class FailedBreakoutDeltaSetupTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 15, 14, 30, 0, TimeSpan.Zero);
    private static MarketTick Tk(double sec, decimal p, decimal v = 1, AggressorSide s = AggressorSide.Buy) =>
        new() { Symbol = "NQ", Timestamp = T0.AddSeconds(sec), Price = p, Volume = v, Aggressor = s };
    private const AggressorSide B = AggressorSide.Buy, S = AggressorSide.Sell;

    // Long: 5m-Kerze 14:30 zeigt Tief 20103 (Raster 1,5). Ausbruch #5 (20102), 1m schließt 20104 → Bestätigung #8.
    // 4RxV: Seed-Kerze (Open 20100, aufwärts) bricht #9 → B1 öffnet 20105; #11 (20110) schließt B1: Hoch 20110, Δ +3.
    // #12 = 20110 (gleich, kein Trigger), ERWARTETER TRIGGER #13 = 20110,50.
    private static List<MarketTick> LongTicks() => new()
    {
        Tk(0, 20103), Tk(120, 20104), Tk(299, 20103, 1, S),
        Tk(300, 20104),                        // #4 schließt 5m
        Tk(310, 20102, 1, S), Tk(320, 20101, 1, S), Tk(340, 20104),
        Tk(360, 20104),                        // #8 schließt 1m 14:35
        Tk(365, 20105), Tk(370, 20107, 2), Tk(380, 20110),
        Tk(382, 20110),                        // #12 gleich
        Tk(385, 20110.50m),                    // #13 Trigger
        Tk(390, 20111),
    };

    // Short spiegelbildlich: 5m Hoch 20106, Ausbruch #5 (20107), 1m schließt 20105 → Bestätigung #8.
    // S1 öffnet #9 (20101), #11 (20096) schließt S1: Tief 20096, Δ −3. ERWARTETER TRIGGER #13 = 20095,75.
    private static List<MarketTick> ShortTicks() => new()
    {
        Tk(0, 20106), Tk(120, 20105, 1, S), Tk(299, 20106),
        Tk(300, 20105, 1, S),
        Tk(310, 20107), Tk(320, 20108), Tk(340, 20105, 1, S),
        Tk(360, 20105, 1, S),
        Tk(365, 20101, 1, S), Tk(370, 20099, 2, S), Tk(380, 20096, 1, S),
        Tk(382, 20096, 1, S),
        Tk(385, 20095.75m, 1, S),
        Tk(390, 20095, 1, S),
    };

    private static (MultiTimeframeHost Host, SetupObserverStrategy Obs) Host(decimal seedOpen, decimal prevOpen, int dir)
    {
        var obs = new SetupObserverStrategy();
        var host = new MultiTimeframeHost(obs, 0.25m, 4, defaultRangeScale: 4, m1Scale: 4, m5Scale: 6);
        var side = dir > 0 ? (0m, 1m) : (1m, 0m);
        host.ResumeRange(4, prevOpen, dir, new RangeBarSeed(T0, seedOpen, seedOpen, seedOpen, seedOpen, side.Item2, side.Item1, 1,
            new Dictionary<decimal, (decimal, decimal)> { [seedOpen] = side }, null, null, T0, "synthetisch"));
        return (host, obs);
    }

    private static SetupObserverStrategy Run(List<MarketTick> ticks, bool longCase, int take = int.MaxValue, bool finish = false)
    {
        var (host, obs) = longCase ? Host(20100m, 20096m, +1) : Host(20106m, 20110m, -1);
        foreach (var t in ticks.Take(take)) host.OnTick(t).Should().BeNull("der Beobachter erzeugt nie ein Signal");
        if (finish) obs.Finish();
        return obs;
    }

    private static string Fingerprint(SetupCandidate c, long upTo) =>
        string.Join("|", c.Steps.Where(s => s.Event <= upTo).Select(s => $"{s.Kind}@{s.Event}:{s.Text}"));

    [Fact]
    public void Long_triggers_exactly_on_the_predefined_trade()
    {
        var obs = Run(LongTicks(), true);
        var c = obs.Rule.Candidates.Single(x => x.Direction == "Long");
        (c.Level, c.BreakEvent, c.BreakRawPrice).Should().Be((20103m, 5L, 20102m));
        (c.ConfirmEvent, c.Confirm1mExtreme, c.Confirm1mClose).Should().Be((8L, 20101m, 20104m));
        (c.TriggerBarFirstEvent, c.TriggerBarClosedEvent, c.TriggerBarDelta, c.TriggerLevel).Should().Be((9L, 11L, 3m, 20110m));
        (c.TriggerEvent, c.TriggerRawPrice, c.TriggerDisplayed, c.Status).Should().Be((13L, 20110.50m, 20110m, "ausgelöst"));
        c.Steps.Select(s => s.Kind).Should().Equal("Ausbruch", "1m-Bestätigung", "4RxV-Triggerkerze", "Trigger");
        // paralleler Short-Kandidat (Hoch 20103 durch #7 überschritten) endet am 1m-Schluss sichtbar mit Grund
        var sh = obs.Rule.Candidates.Single(x => x.Direction == "Short");
        (sh.BreakEvent, sh.EndEvent).Should().Be((7L, 8L));
        sh.EndReason.Should().Contain("nicht strikt unter 20103");
    }

    [Fact]
    public void Short_triggers_exactly_on_the_predefined_trade()
    {
        var c = Run(ShortTicks(), false).Rule.Candidates.Single(x => x.Direction == "Short");
        (c.Level, c.BreakEvent, c.ConfirmEvent).Should().Be((20106m, 5L, 8L));
        (c.TriggerBarDelta, c.TriggerLevel).Should().Be((-3m, 20096m));
        (c.TriggerEvent, c.TriggerRawPrice, c.TriggerDisplayed).Should().Be((13L, 20095.75m, 20095m));
    }

    [Fact]
    public void Touching_the_level_is_no_breakout_and_a_close_exactly_on_the_level_is_no_return()
    {
        var touch = LongTicks(); touch[4] = Tk(310, 20103, 1, S); touch[5] = Tk(320, 20103, 1, S);
        var obs = Run(touch, true, finish: true);
        obs.Rule.Candidates.Should().NotContain(x => x.Direction == "Long");
        obs.Rule.Levels.First().LowestRawUntilNext.Should().Be(20103m);
        var bilanz = obs.Rule.Notes.Single(n => n.Kind == "Level-Bilanz");
        bilanz.Event.Should().Be(14, "die Bilanz steht erst am Datenende fest");
        bilanz.Text.Should().Contain("kein Long-Ausbruch (tiefster Rohtrade 20103, nötig < 20103)");

        var onLevel = LongTicks(); onLevel[6] = Tk(340, 20103);   // 1m schließt genau auf dem Level
        var c = Run(onLevel, true).Rule.Candidates.Single(x => x.Direction == "Long");
        (c.Status, c.EndEvent, c.TriggerEvent).Should().Be(("beendet", 8L, (long?)null));
        c.EndReason.Should().Contain("schloss bei 20103").And.Contain("kein Rücklauf");
    }

    [Fact]
    public void Session_end_before_the_trigger_ends_the_candidate_with_a_reason()
    {
        var c = Run(LongTicks(), true, take: 12, finish: true).Rule.Candidates.Single(x => x.Direction == "Long");
        (c.Status, c.TriggerEvent, c.TriggerLevel).Should().Be(("beendet", (long?)null, 20110m));
        c.EndReason.Should().Contain("Sessionende");
    }

    [Fact]
    public void A_data_gap_before_the_trigger_invalidates_the_candidate()
    {
        var (host, obs) = Host(20100m, 20096m, +1);
        var ticks = LongTicks();
        foreach (var t in ticks.Take(12)) host.OnTick(t);
        var day = DateOnly.FromDateTime(T0.UtcDateTime);
        host.OnSessionStart(new SessionSegment("gap", "Session", "nach Lücke", day, T0.AddSeconds(384), T0.AddHours(1), T0.AddHours(1)));
        host.OnTick(ticks[12]);                // der Trade, der sonst ausgelöst hätte
        var c = obs.Rule.Candidates.Single(x => x.Direction == "Long");
        (c.Status, c.TriggerEvent).Should().Be(("beendet", (long?)null));
        c.EndReason.Should().Contain("Datenlücke");
    }

    [Fact]
    public void After_a_data_gap_the_level_of_the_previous_segment_no_longer_counts()
    {
        var (host, obs) = Host(20100m, 20096m, +1);
        foreach (var t in LongTicks().Take(4)) host.OnTick(t);   // Level 20103 gültig ab #4
        var day = DateOnly.FromDateTime(T0.UtcDateTime);
        host.OnSessionStart(new SessionSegment("gap", "Session", "nach Lücke", day, T0.AddSeconds(305), T0.AddHours(1), T0.AddHours(1)));
        host.OnTick(Tk(310, 20102, 1, S));                        // wäre ohne Lücke ein Ausbruch
        obs.Rule.Candidates.Should().BeEmpty();
        obs.Rule.Notes.Should().Contain(n => n.Kind == "Level-Bilanz" && n.Text.Contains("Datenlücke"));
        obs.Rule.Notes.Last().Kind.Should().Be("5m-Vorgeschichte fehlt");
    }

    [Fact]
    public void A_run_that_ends_just_before_the_trigger_shows_exactly_the_same_up_to_that_point()
    {
        var full = Run(LongTicks(), true).Rule.Candidates;
        var cut = Run(LongTicks(), true, take: 12).Rule.Candidates;
        cut.Select(c => c.Direction).Should().Equal(full.Select(c => c.Direction));
        for (int i = 0; i < full.Count; i++) Fingerprint(cut[i], 12).Should().Be(Fingerprint(full[i], 12));
        var l = cut.Single(x => x.Direction == "Long");
        (l.Status, l.TriggerLevel, l.TriggerEvent).Should().Be(("Triggerkerze", 20110m, (long?)null));
    }

    [Fact]
    public void Without_a_trigger_the_candidate_expires_five_market_minutes_after_the_confirmation()
    {
        var late = LongTicks().Take(12).Append(Tk(660.5, 20110.50m)).ToList();   // 14:41:00.5 > 14:36:00 + 5 min
        var c = Run(late, true).Rule.Candidates.Single(x => x.Direction == "Long");
        (c.Status, c.TriggerEvent, c.EndEvent).Should().Be(("beendet", (long?)null, 13L));
        c.EndReason.Should().Contain("verfallen");
    }

    [Fact]
    public void A_rangeXV_bar_opened_by_the_trade_that_closes_the_confirmation_bar_is_not_a_trigger_bar()
    {
        var t = LongTicks(); t[7] = Tk(360, 20105);   // #8 schließt die 1m-Kerze UND öffnet die nächste 4RxV-Kerze
        var c = Run(t, true).Rule.Candidates.Single(x => x.Direction == "Long");
        c.ConfirmEvent.Should().Be(8);
        c.TriggerBarIndex.Should().BeNull("die bei #11 geschlossene Kerze begann mit demselben Trade wie die Bestätigung");
        c.TriggerEvent.Should().BeNull();
    }

    [Fact]
    public void Missing_5m_history_is_reported_until_the_first_complete_bar_closes()
    {
        var obs = Run(LongTicks(), true, take: 3);
        obs.Rule.Notes.Should().ContainSingle(n => n.Kind == "5m-Vorgeschichte fehlt");
        obs.Rule.Candidates.Should().BeEmpty();
    }
}
