using FluentAssertions;
using TradingBot.Application.Strategies.Research.OrderflowV2;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>Tagesmanagement (docs/DAILY_TRADE_MANAGEMENT_RULES.md): feste Regeln D0–D10 + SELECTIVE TRADER V1, Tagesstopp bis zum nächsten
/// Handelstag, kein Reset London → New York, offene Positionen unberührt, Market Regime V2 nur aus Bekanntem. Synthetische Werte – keine Marktdaten.</summary>
public class DailyTradeManagementTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 3, 8, 0, 0, TimeSpan.Zero);
    private static DailyTradeManagementEngine E(string id, decimal? r = 10m) => new(DailyTradeManagementEngine.Find(id)!, _ => r);

    /// <summary>Folge realisierter Ergebnisse durchspielen; liefert die Entscheidung vor dem nächsten Einstieg.</summary>
    private static DtmDecision Play(DailyTradeManagementEngine e, string day, string session, params decimal[] nets)
    {
        int id = 1; var t = T0;
        foreach (var n in nets)
        {
            var d = e.Decide(day, session, t, id, 5m);
            d.Action.Should().BeOneOf(DtmAction.Allow, DtmAction.ReducedRisk);
            e.OnClosed(day, session, t.AddMinutes(5), id++, n);
            t = t.AddMinutes(10);
        }
        return e.Decide(day, session, t, id, 5m);
    }

    [Fact]
    public void D0_always_allows()
    {
        Play(E("D0"), "d1", "London", -50, -50, -50, 80, 80, 80, 80).Action.Should().Be(DtmAction.Allow);
    }

    [Fact]
    public void Max_trades_per_day_stops_the_day_and_persists_into_new_york()
    {
        var e = E("D1");
        Play(e, "d1", "London", 5, -3).Action.Should().Be(DtmAction.StopDay);
        e.Decide("d1", "NewYork", T0.AddHours(6), 99, 5m).Action.Should().Be(DtmAction.StopDay, "kein Reset London → New York");
        e.Decide("d2", "London", T0.AddDays(1), 100, 5m).Action.Should().Be(DtmAction.Allow, "neuer Handelstag");
        Play(E("D2"), "d1", "London", 5, -3).Action.Should().Be(DtmAction.Allow);
        Play(E("D2"), "d1", "London", 5, -3, 1).Action.Should().Be(DtmAction.StopDay);
    }

    [Fact]
    public void Max_trades_per_session_resets_only_the_session_counter()
    {
        var e = E("D3");
        var d = Play(e, "d1", "London", -5, 7);
        d.Action.Should().Be(DtmAction.StopSession);
        e.Decide("d1", "NewYork", T0.AddHours(6), 50, 5m).Action.Should().Be(DtmAction.Allow);
        e.State.Trades.Should().Be(2, "Tageszähler läuft weiter"); e.State.SessionTrades.Should().Be(0);
        e.State.DayNet.Should().Be(2m);
    }

    [Fact]
    public void Streak_rules_stop_after_two_in_a_row_and_reset_on_opposite_result()
    {
        Play(E("D4"), "d1", "London", 5, 5).Should().Match<DtmDecision>(x => x.Action == DtmAction.StopDay && x.Reason.Contains("Gewinner"));
        Play(E("D4"), "d1", "London", 5, -1, 5).Action.Should().Be(DtmAction.Allow);
        Play(E("D8"), "d1", "London", -5, -5).Should().Match<DtmDecision>(x => x.Action == DtmAction.StopDay && x.Reason.Contains("Verluste"));
        Play(E("D8"), "d1", "London", -5, 1, -5).Action.Should().Be(DtmAction.Allow);
        Play(E("D8"), "d1", "London", -5, 0).Action.Should().Be(DtmAction.StopDay, "0 nach Kosten zählt als Verlust (kein Gewinn)");
    }

    [Fact]
    public void Profit_and_loss_limits_use_the_day_r_fixed_before_the_day()
    {
        Play(E("D6"), "d1", "London", 25).Action.Should().Be(DtmAction.StopDay, "+2,5R ≥ +2R");
        Play(E("D5"), "d1", "London", 25).Action.Should().Be(DtmAction.Allow, "D5 verlangt mindestens 2 Trades");
        Play(E("D5"), "d1", "London", 25, 1).Action.Should().Be(DtmAction.StopDay);
        Play(E("D7"), "d1", "London", 25).Action.Should().Be(DtmAction.Allow);
        Play(E("D7"), "d1", "London", 25, 6).Action.Should().Be(DtmAction.StopDay);

        var l = E("D9");
        Play(l, "d1", "London", -15).Action.Should().Be(DtmAction.Allow);
        l.State.RemainingBudget.Should().Be(5m, "2 × 10 − 15");
        Play(E("D9"), "d1", "London", -15, -6).Should().Match<DtmDecision>(x => x.Action == DtmAction.StopDay && x.Reason.Contains("Tagesverlustgrenze"));
        E("D9").State.RemainingBudget.Should().BeNull("vor dem ersten Ereignis kein Tag");
    }

    [Fact]
    public void Trail_rule_needs_armed_high_and_one_r_giveback()
    {
        Play(E("D10"), "d1", "London", 25, -12).Should().Match<DtmDecision>(x => x.Action == DtmAction.StopDay && x.Reason.Contains("Gewinnschutz"));
        Play(E("D10"), "d1", "London", 25, -9).Action.Should().Be(DtmAction.Allow, "nur 0,9R zurückgegeben");
        Play(E("D10"), "d1", "London", 15, -12).Action.Should().Be(DtmAction.Allow, "Tageshoch nur +1,5R – nicht scharf");
    }

    [Fact]
    public void Without_day_r_the_r_rules_are_inactive_and_say_so()
    {
        var d = Play(E("D9", null), "d1", "London", -50, -50);
        d.Action.Should().Be(DtmAction.Allow);
        d.Reason.Should().Contain("R-Regeln heute inaktiv");
        Play(E("ST1", null), "d1", "London", -5, -5).Action.Should().Be(DtmAction.StopDay, "Zählregeln gelten ohne R weiter");
    }

    [Fact]
    public void Selective_trader_v1_combines_the_fixed_rules()
    {
        var p = DailyTradeManagementEngine.Find("ST1")!;
        p.Should().Match<DtmRules>(x => x.MaxTradesPerDay == 3 && x.StopAfterWins == 2 && x.StopAfterLosses == 2 && x.StopAtProfitR == 2m
            && x.MinTradesForProfitStop == 2 && x.StopAtLossR == 2m && x.MaxTradesPerSession == null && x.ReduceAfterLosses == null);
        Play(E("ST1"), "d1", "London", 5, -3, 5).Should().Match<DtmDecision>(x => x.Action == DtmAction.StopDay && x.Reason.Contains("max. 3"));
        Play(E("ST1"), "d1", "London", 30, -1).Action.Should().Be(DtmAction.StopDay, "2 Trades, +2,9R");
        Play(E("ST1"), "d1", "London", -21).Action.Should().Be(DtmAction.StopDay, "−2,1R");
    }

    [Fact]
    public void Open_position_is_logged_as_wait_and_the_stop_never_closes_it()
    {
        var e = E("D1");
        e.Decide("d1", "London", T0, 1, 5m);
        e.PositionOpen("d1", "London", T0.AddMinutes(1), 2);
        e.Log.Last().Action.Should().Be(DtmAction.Wait);
        e.State.OpenRisk.Should().Be(5m);
        e.OnClosed("d1", "London", T0.AddMinutes(5), 1, 4m);
        e.State.OpenRisk.Should().Be(0m);
        e.Log.Should().OnlyContain(x => x.Kind == "Entscheidung" || x.Kind == "Abschluss");
    }

    // ------------------------------------------------------------------ Simulator mit Engine
    private static Candle C(int i, decimal o, decimal h, decimal l, decimal c, DateTimeOffset t0) =>
        new() { Symbol = "MNQ", OpenTime = t0.AddMinutes(i), CloseTime = t0.AddMinutes(i + 1), Open = o, High = h, Low = l, Close = c, Volume = 100 };

    /// <summary>Je Session ein Verlust-Einstieg (Long 100, Stop 98, fällt auf 97). Tag/Session frei wählbar.</summary>
    private static List<V2SimSession> Losers(params (string Day, string Key)[] at) => at.Select((x, k) =>
    {
        var t0 = T0.AddMinutes(10 * k);
        var bars = new List<Candle> { C(0, 100, 100, 99.5m, 99.75m, t0), C(1, 99.75m, 99.75m, 97, 97.25m, t0), C(2, 97.25m, 97.5m, 97, 97.25m, t0) };
        return new V2SimSession(bars, t0.AddMinutes(3), new[] { new V2SimEntry(k + 1, true, 98m, null, t0, 100m, x.Day, true, "S2") }, x.Key);
    }).ToList();

    [Fact]
    public void Simulator_without_engine_and_with_d0_is_identical()
    {
        var sim = new OrderflowV2Simulator(0.25m, 2m, 0.5m, 0);
        var s = Losers(("d1", "London"), ("d1", "London"), ("d1", "NewYork"), ("d2", "London"));
        var a = sim.RunSequential(s, _ => V2Exit.V1);
        var b = sim.RunSequential(s, _ => V2Exit.V1, null, E("D0"));
        b.Trades.Should().BeEquivalentTo(a.Trades); b.Skips.Should().BeEquivalentTo(a.Skips);
        a.Trades.Should().HaveCount(4);
    }

    [Fact]
    public void Simulator_day_stop_persists_over_sessions_and_resets_next_day()
    {
        var sim = new OrderflowV2Simulator(0.25m, 2m, 0.5m, 0);
        var s = Losers(("d1", "London"), ("d1", "London"), ("d1", "NewYork"), ("d1", "NewYork"), ("d2", "London"));
        var e = E("D8");
        var (tr, sk) = sim.RunSequential(s, _ => V2Exit.V1, null, e);
        tr.Select(t => t.EntryId).Should().Equal(1, 2, 5);
        sk.Where(x => x.Reason.StartsWith("Tagesmanagement:")).Select(x => x.EntryId).Should().Equal(3, 4);
        e.Log.Should().Contain(x => x.Kind == "Abschluss" && x.Action == DtmAction.StopDay);

        var (t3, _) = sim.RunSequential(s, _ => V2Exit.V1, null, E("D3"));
        t3.Select(t => t.EntryId).Should().Equal(new[] { 1, 2, 3, 4, 5 }, "je Session 2 erlaubt");
        var (t1, _) = sim.RunSequential(s, _ => V2Exit.V1, null, E("D1"));
        t1.Select(t => t.EntryId).Should().Equal(1, 2, 5);
    }

    // ------------------------------------------------------------------ Market Regime V2
    private static RegimeState R(string regime = MarketRegimeEngine.Unclear, int fives = 6, int? structure = 0, decimal? slope = 0.05m, decimal? dist = 0.1m,
        decimal? relVol = 1m, int bull = 1, int bear = 1, int range = 2) =>
        new(regime, fives, T0, 2m, structure, slope, dist, 0, null, null, relVol, 1m, bull, bear, range);

    [Fact]
    public void Regime_v2_classifies_only_from_known_values_and_keeps_unclassified()
    {
        MarketRegimeV2.Classify(R(fives: 3)).State.Should().Be(MarketRegimeV2.Insufficient);
        MarketRegimeV2.Classify(R(slope: null)).State.Should().Be(MarketRegimeV2.Insufficient);
        MarketRegimeV2.Classify(R(relVol: 1.6m, dist: 0.8m)).State.Should().Be(MarketRegimeV2.Expansion);
        MarketRegimeV2.Classify(R(bull: 4, bear: 0)).State.Should().Be(MarketRegimeV2.StrongUp);
        MarketRegimeV2.Classify(R(bull: 0, bear: 5)).State.Should().Be(MarketRegimeV2.StrongDown);
        MarketRegimeV2.Classify(R(structure: 1, slope: -0.2m, bull: 2, bear: 2)).State.Should().Be(MarketRegimeV2.Reversal);
        MarketRegimeV2.Classify(R(bull: 3, bear: 0)).State.Should().Be(MarketRegimeV2.WeakUp);
        MarketRegimeV2.Classify(R(bull: 0, bear: 3)).State.Should().Be(MarketRegimeV2.WeakDown);
        MarketRegimeV2.Classify(R(relVol: 0.5m, bull: 1, bear: 1)).State.Should().Be(MarketRegimeV2.Compression);
        MarketRegimeV2.Classify(R(bull: 1, bear: 0, range: 4)).State.Should().Be(MarketRegimeV2.Balanced);
        MarketRegimeV2.Classify(R(bull: 1, bear: 1, range: 2)).State.Should().Be(MarketRegimeV2.Rotation);
        MarketRegimeV2.Classify(R(structure: 1, bull: 2, bear: 0, range: 1)).State.Should().Be(MarketRegimeV2.Unclassified, "keine Zwangsklassifikation");
        MarketRegimeV2.All.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Unclear_reasons_follow_the_fixed_order_and_transition_uses_only_earlier_bars()
    {
        MarketRegimeV2.UnclearReason(R(regime: MarketRegimeEngine.Bull), false).Should().BeNull();
        MarketRegimeV2.UnclearReason(R(fives: 0), false).Should().Be(MarketRegimeV2.UMissing);
        MarketRegimeV2.UnclearReason(R(fives: 2), false).Should().Be(MarketRegimeV2.UHistory);
        MarketRegimeV2.UnclearReason(R(bull: 2, bear: 2), true).Should().Be(MarketRegimeV2.UConflict);
        MarketRegimeV2.UnclearReason(R(bull: 1, bear: 0), true).Should().Be(MarketRegimeV2.UTransition);
        MarketRegimeV2.UnclearReason(R(relVol: 0.5m, bull: 1, bear: 0), false).Should().Be(MarketRegimeV2.UCompression);
        MarketRegimeV2.UnclearReason(R(bull: 3, bear: 0), false).Should().Be(MarketRegimeV2.UWeak);
        MarketRegimeV2.UnclearReason(R(bull: 1, bear: 0, range: 3), false).Should().Be(MarketRegimeV2.UChop);
        MarketRegimeV2.UnclearReason(R(bull: 1, bear: 0, range: 1), false).Should().Be(MarketRegimeV2.UNoRule);

        // 0–19 unklar, 20 klar, 21–40 unklar: Übergang erst NACH Kerze 20 (21–35), nie davor
        var xs = Enumerable.Range(0, 41).Select(i => i == 20 ? R(regime: MarketRegimeEngine.Bull, bull: 4, bear: 0) : R(bull: 1, bear: 0, range: 1)).ToList();
        var rs = MarketRegimeV2.ReasonsFor(xs);
        rs.Take(20).Should().OnlyContain(x => x == MarketRegimeV2.UNoRule, "spätere Kerzen dürfen frühere nicht beeinflussen");
        rs[20].Should().BeNull();
        rs.Skip(21).Take(15).Should().OnlyContain(x => x == MarketRegimeV2.UTransition);
        rs.Skip(36).Should().OnlyContain(x => x == MarketRegimeV2.UNoRule);
    }
}
