using FluentAssertions;
using TradingBot.Backtesting.PropFirm;
using TradingBot.DevDashboard.Services.Research;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>Eval30 (docs/LUCID_EVAL30_FREEZE.md): Größenwahl aus der Stopweite zum Entscheidungszeitpunkt (abrunden, max. 30, Puffer strikt, Grund bei 0),
/// LucidPro-Regeln (Evaluation ohne Consistency ab 1 Tag, Auszahlung mit Puffer/Consistency je Zyklus, LucidScale-DLL), Ziel-zuerst-Variante, Paarung.</summary>
public class Eval30Tests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 2, 15, 0, 0, TimeSpan.Zero);
    private const decimal Cost = 2.0m;   // 2 × 0,50 Gebühr + 2 × 1 Tick (0,50 USD)

    private static LtTrade Tr(int id, string day, decimal net1, decimal decisionPts = 10m, decimal rPts = 12m, bool amb = false, string kind = "V1", int minute = 0) =>
        new(id, day, "NewYork", DateTime.Parse(day + "T15:00:00Z").AddMinutes(minute), DateTime.Parse(day + "T15:00:00Z").AddMinutes(minute + 10), true, 100m, 100m - rPts, 100m + 2 * rPts,
            amb ? 100m - rPts : 100m + 2 * rPts, amb ? "StopLoss" : "Target", net1, 1.0m, rPts, 0m, 0m, 0m, amb, kind, decisionPts);

    private static PropFirmProfile Flex() => new("flex", "LucidFlex 50K", "t", 50000m, 3000m, 2000m, 100m, 1200m, true, 0.40m, 3, 40, 0.90m, 5, 150m, 500m, 0.50m, 2000m, 5,
        new[] { new PropScalingTier(-1_000_000m, 20), new PropScalingTier(1000m, 30), new PropScalingTier(2000m, 40) });

    private static PropFirmProfile Pro() => new("pro", "LucidPro 50K", "t", 50000m, 3000m, 2000m, 100m, 1200m, true, 0.40m, 1, 40, 0.90m, 0, 0m, 500m, 1.0m, 2000m, 99,
        new[] { new PropScalingTier(-1_000_000m, 40) })
    { Product = "Pro", EvalConsistency = false, ScaleDllPct = 0.60m, PayoutBufferBalance = 52100m, MinCycleProfit = 500m, PayoutCaps = new[] { 2000m, 2500m } };

    private static readonly E30ModelDef R1 = new("A-R1", "A", "R1", 0, 300m);

    [Fact]
    public void Size_uses_decision_stop_distance_and_rounds_down()
    {
        var rk = OrderflowV2Service.E30Risk(R1, Cost, 30);
        // 10 Punkte = 40 Ticks × 0,50 = 20 USD + 2 Kosten = 22 USD je Kontrakt → 300 / 22 = 13,6 → 13 (RPoints 12 ab Fill bleibt unbenutzt)
        LucidTraderEngine.Size(rk, Tr(1, "2026-03-02", 0m, 10m, 12m), 50000m, 48000m, 48800m, 0m, null, 40, 2m, out var risk, out var why).Should().Be(13);
        risk.Should().Be(13 * 22m); why.Should().BeNull();
    }

    [Fact]
    public void Size_caps_tight_stops_at_30_and_the_account_limit()
    {
        var rk = OrderflowV2Service.E30Risk(R1, Cost, 30);
        LucidTraderEngine.Size(rk, Tr(1, "2026-03-02", 0m, 2m), 50000m, 48000m, 48800m, 0m, null, 40, 2m, out _, out _).Should().Be(30);   // 300 / 6 = 50 → 30
        LucidTraderEngine.Size(rk, Tr(1, "2026-03-02", 0m, 2m), 50000m, 48000m, 48800m, 0m, null, 20, 2m, out _, out _).Should().Be(20);   // Flex-Funded-Stufe 20
    }

    [Fact]
    public void Size_stays_strictly_below_the_loss_buffer_and_skips_with_reason()
    {
        var rk = OrderflowV2Service.E30Risk(R1, Cost, 30);
        // Puffer bis zur DLL-Grenze genau 88 USD: 4 × 22 = 88 wäre gleich → 3
        LucidTraderEngine.Size(rk, Tr(1, "2026-03-02", 0m), 50000m, 48000m, 49912m, 0m, null, 40, 2m, out _, out _).Should().Be(3);
        // Stop 200 Punkte: 1 Kontrakt = 802 USD > Budget 300 → auslassen
        LucidTraderEngine.Size(rk, Tr(1, "2026-03-02", 0m, 200m), 50000m, 48000m, 48800m, 0m, null, 40, 2m, out _, out var why).Should().Be(0);
        why.Should().Contain("Risikobudget");
        // R0 bleibt fest 3 MNQ (Puffer prüft das Konto-Veto der Tagessteuerung)
        LucidTraderEngine.Size(OrderflowV2Service.E30Risk(new("A-R0", "A", "R0", 3, 0m), Cost, 30), Tr(1, "2026-03-02", 0m, 2m), 50000m, 48000m, 48800m, 0m, null, 40, 2m, out _, out _)
            .Should().Be(3);
    }

    private static Dictionary<string, List<LtTrade>> By(params LtTrade[] ts) => ts.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
    private static LtConfig Cfg(int qty = 1) => new(LtOpenLoss.Realized, new LtRisk("R0", qty, CostPerContract: Cost), StopWhenPassed: true, Payout: "P0", PointValue: 2m,
        Control: new LtControlRules(int.MaxValue, null, new Dictionary<string, decimal?>(), true, Cost));

    [Fact]
    public void Pro_passes_in_one_day_without_consistency_flex_does_not()
    {
        var days = new List<string> { "2026-03-02", "2026-03-03", "2026-03-04" };
        var by = By(Tr(1, "2026-03-02", 3100m, 5m));
        LucidTraderEngine.Run(Pro(), days, by, 0, Cfg()).EvalStatus.Should().Be(LucidTraderEngine.Passed);
        var f = LucidTraderEngine.Run(Flex(), days, by, 0, Cfg());
        f.EvalStatus.Should().Be(LucidTraderEngine.Incomplete);
        f.ConsistencyBlocked.Should().BeTrue();
    }

    [Fact]
    public void Pro_payout_needs_cycle_consistency_and_buffer()
    {
        // Evaluation am 1. Tag bestanden; Funded: 4 × +700 → Zyklus 2.800, bester Tag 25 % ≤ 40 %, Kontostand 52.800 → Auszahlung min(2.000; 52.800 − 52.100) = 700
        var days = Enumerable.Range(0, 8).Select(k => new DateTime(2026, 3, 2).AddDays(k).ToString("yyyy-MM-dd")).ToList();
        var ts = new List<LtTrade> { Tr(1, days[0], 3100m, 5m) };
        for (int k = 1; k <= 4; k++) ts.Add(Tr(10 + k, days[k], 700m, 5m));
        var r = LucidTraderEngine.Run(Pro(), days, By(ts.ToArray()), 0, Cfg());
        r.FundedStatus.Should().NotBe(LucidTraderEngine.NotStarted);
        r.Payouts.Should().HaveCount(1);
        r.Payouts[0].Gross.Should().Be(700m);
        r.Payouts[0].Day.Should().Be(days[4]);   // nach Tag 3: Zyklus 2.100, Kontostand 52.100 → 0 über Puffer
        // Ein einzelner großer Tag verletzt die Zyklus-Consistency: kein Payout
        var big = LucidTraderEngine.Run(Pro(), days, By(Tr(1, days[0], 3100m, 5m), Tr(2, days[1], 2800m, 5m)), 0, Cfg());
        big.Payouts.Should().BeEmpty();
    }

    [Fact]
    public void Target_first_variant_changes_only_ambiguous_trades()
    {
        var amb = Tr(1, "2026-03-02", -25m, amb: true);
        var alt = OrderflowV2Service.TargetFirst(amb, 2m);
        alt.Net1.Should().Be(2 * 12m * 2m - 1.0m);
        alt.Exit.Should().Be(amb.Target!.Value);
        var clean = Tr(2, "2026-03-02", 47m);
        OrderflowV2Service.TargetFirst(clean, 2m).Should().Be(clean);
    }

    private static E30Outcome O(string start, string eval, string? decisive = null, bool blocked = false) =>
        new(start, eval, eval, eval, null, null, blocked, null, 0m, 0m, 0, 0, 0, 0, 0, false, decisive, 0m, "–", null);

    [Fact]
    public void Pairing_counts_transitions_and_concentration()
    {
        const string P = LucidTraderEngine.Passed, L = LucidTraderEngine.Failed, Op = LucidTraderEngine.Incomplete;
        var a = new List<E30Outcome> { O("s1", Op), O("s2", Op), O("s3", P), O("s4", Op), O("s5", Op), O("s6", L) };
        var b = new List<E30Outcome> { O("s1", P, "d1"), O("s2", P, "d1"), O("s3", L), O("s4", L), O("s5", Op, blocked: true), O("s6", P, "d2") };
        var p = OrderflowV2Service.E30PairOf("Flex", "B-R2", 1, a, b);
        p.AddPass.Should().Be(3); p.LostToPass.Should().Be(1);
        p.PassToLost.Should().Be(1); p.OpenToLost.Should().Be(1); p.AddLost.Should().Be(2);
        p.AddBlocked.Should().Be(1); p.AddUnable.Should().Be(3);
        p.TopDays[0].Should().Be(new E30DayCount("d1", 2));
        p.DistinctDecisiveDays.Should().Be(2);
        p.TopShare.Should().Be(1m);
    }
}
