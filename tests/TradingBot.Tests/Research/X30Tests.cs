using FluentAssertions;
using TradingBot.Backtesting.PropFirm;
using TradingBot.DevDashboard.Services.Research;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>Eigener Tagesstopp (docs/LUCID_X30_REGISTER.md): Sperre nach verbrauchtem Tagesbudget, Größe passt ins Restbudget, Tagesgewinn erweitert das Budget,
/// feste Kontraktzahl wird nur verkleinert, ohne Tagesstopp unverändert.</summary>
public class X30Tests
{
    private const decimal Cost = 2.0m;
    private static LtTrade Tr(int id, string day, decimal net1, int minute, decimal decisionPts = 10m) =>
        new(id, day, "NewYork", DateTime.Parse(day + "T15:00:00Z").AddMinutes(minute), DateTime.Parse(day + "T15:00:00Z").AddMinutes(minute + 5), true, 100m, 90m, 120m,
            net1 < 0 ? 90m : 120m, net1 < 0 ? "StopLoss" : "Target", net1, 1.0m, 10m, 0m, 0m, 0m, false, "V1", decisionPts);
    private static PropFirmProfile Flex() => new("flex", "LucidFlex 50K", "t", 50000m, 3000m, 2000m, 100m, 1200m, true, 0.40m, 3, 40, 0.90m, 5, 150m, 500m, 0.50m, 2000m, 5,
        new[] { new PropScalingTier(-1_000_000m, 40) });
    private static LtConfig Cfg(LtRisk r) => new(LtOpenLoss.Realized, r, StopWhenPassed: true, Payout: "P0", PointValue: 2m,
        Control: new LtControlRules(int.MaxValue, null, new Dictionary<string, decimal?>(), false, Cost));
    private static LtRisk R450(decimal? stop) => new("R1", 0, Budget: 450m, MaxContracts: 30, CostPerContract: Cost, MinLiqBuffer: 0m, SizeOnDecision: true, DayStopUsd: stop);
    private static readonly string[] Days = { "2026-04-21", "2026-04-22", "2026-04-23" };
    private static Dictionary<string, List<LtTrade>> By(params LtTrade[] ts) => ts.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));

    [Fact]
    public void Day_stop_sizes_into_the_remaining_budget_then_blocks()
    {
        // je Kontrakt 10 Punkte × 2 + 2 Kosten = 22 USD; 450 / 22 → 20 MNQ; jeder Trade verliert den vollen Stop
        var by = By(Tr(1, Days[0], -22m, 0), Tr(2, Days[0], -22m, 10), Tr(3, Days[0], -22m, 20));
        var r = LucidTraderEngine.Run(Flex(), Days, by, 0, Cfg(R450(600m)));
        r.Taken.Select(t => t.Qty).Should().Equal(20, 7);                     // 440, dann Rest 160 → 7 × 22 = 154
        r.Taken.Sum(t => t.Net).Should().Be(-594m);
        r.Skips.Should().ContainSingle(s => s.Id == 3 && s.Code == "PERSONAL_DAY_STOP");
        r.DllHitsEval.Should().Be(0);
        var free = LucidTraderEngine.Run(Flex(), Days, by, 0, Cfg(R450(null)));
        free.Taken.Sum(t => t.Net).Should().BeLessThan(-594m);               // ohne eigenen Stopp: weiter bis an die DLL
    }

    [Fact]
    public void Day_profit_extends_the_budget_and_next_day_resets()
    {
        var by = By(Tr(1, Days[0], 10m, 0), Tr(2, Days[0], -22m, 10), Tr(3, Days[0], -22m, 20), Tr(4, Days[1], -22m, 0));
        var r = LucidTraderEngine.Run(Flex(), Days, by, 0, Cfg(R450(450m)));
        r.Taken.Select(t => t.Qty).Should().Equal(20, 20, 9, 20);           // +200 → Budget 650: 20 (440), Rest 210 → 9 × 22 = 198; neuer Tag wieder 20
    }

    [Fact]
    public void Fixed_contracts_are_only_reduced_and_unchanged_without_stop()
    {
        var by = By(Tr(1, Days[0], -22m, 0), Tr(2, Days[0], -22m, 10));
        var fixedStop = new LtRisk("R0", 5, CostPerContract: Cost, MaxContracts: 30, SizeOnDecision: true, DayStopUsd: 150m);
        LucidTraderEngine.Run(Flex(), Days, by, 0, Cfg(fixedStop)).Taken.Select(t => t.Qty).Should().Equal(5, 1);   // 110, Rest 40 → 1
        LucidTraderEngine.Run(Flex(), Days, by, 0, Cfg(fixedStop with { DayStopUsd = null })).Taken.Select(t => t.Qty).Should().Equal(5, 5);
    }

    [Fact]
    public void Variant_label_and_risk_follow_the_register()
    {
        var cf = new X30ConfigFile("x", "d", "n", new[] { "A", "B" }, new[] { "E0", "E1", "E2" }, new List<XSize> { new("F3", "R0", 3), new("R450", "R1", 0, 450m) },
            new[] { 0, 600 }, new[] { 1, 2 }, 3, new[] { 30 }, "2026-07-31", "2026-08-01", 30, 3m, 1m, 30, 60);
        OrderflowV2Service.XLabel(new XVariant("B-E1-R450-D600", "B", "E1", "R450", 600, ""), cf).Should().Be("V1 + OIP-P · Trailing ab +1R · ≤ 450 USD Risiko/Trade · Tagesstopp 600 USD");
        OrderflowV2Service.XRisk(cf.Sizes[0], 0, Cost, 30).DayStopUsd.Should().BeNull();
        OrderflowV2Service.XRisk(cf.Sizes[1], 600, Cost, 30).Should().Match<LtRisk>(r => r.Model == "R1" && r.Budget == 450m && r.DayStopUsd == 600m && r.SizeOnDecision);
    }
}
