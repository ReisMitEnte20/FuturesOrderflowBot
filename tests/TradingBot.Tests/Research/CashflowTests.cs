using FluentAssertions;
using TradingBot.Backtesting.PropFirm;
using TradingBot.DevDashboard.Services.Research;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>Funded-Cashflow (docs/LUCID_CASHFLOW_REGISTER.md): Funded-Konto direkt ab Starttag, Varianten A (P0) / B (PB) / C (P1 mit Puffer),
/// zwei Lesarten der 2. Flex-Auszahlung, MLL-Fixierung beim Antrag.</summary>
public class CashflowTests
{
    private const decimal Cost = 2.0m;

    private static LtTrade Tr(int id, string day, decimal net1) =>
        new(id, day, "NewYork", DateTime.Parse(day + "T15:00:00Z"), DateTime.Parse(day + "T15:10:00Z"), true, 100m, 88m, 124m, 124m, "Target", net1, 1.0m, 12m, 0m, 0m, 0m, false, "V1", 10m);

    private static PropFirmProfile Flex() => new("flex", "LucidFlex 50K", "t", 50000m, 3000m, 2000m, 100m, 1200m, true, 0.40m, 3, 40, 0.90m, 5, 150m, 500m, 0.50m, 2000m, 5,
        new[] { new PropScalingTier(-1_000_000m, 20), new PropScalingTier(1000m, 30), new PropScalingTier(2000m, 40) });

    private static (List<string> Days, Dictionary<string, List<LtTrade>> By) TenWinningDays()
    {
        var days = Enumerable.Range(0, 10).Select(i => new DateTime(2026, 3, 2).AddDays(i + (i >= 5 ? 2 : 0)).ToString("yyyy-MM-dd")).ToList();
        var by = days.Select((d, i) => Tr(i + 1, d, 300m)).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
        return (days, by);
    }

    private static LtConfig Cfg(string payout, string basis = "total", decimal buffer = 1000m) =>
        new(LtOpenLoss.Realized, new LtRisk("R0", 1, CostPerContract: Cost), StopWhenPassed: true, Payout: payout, PointValue: 2m, P1Buffer: buffer, KeepDetail: true,
            FlexProfitBase: basis, Control: new LtControlRules(int.MaxValue, null, new Dictionary<string, decimal?>(), true, Cost));

    [Fact]
    public void Funded_only_starts_funded_on_the_first_day_without_evaluation()
    {
        var (days, by) = TenWinningDays();
        var r = LucidTraderEngine.Run(Flex(), days, by, 0, Cfg("P0"), fundedOnly: true);
        r.EvalStatus.Should().Be(LucidTraderEngine.Passed);
        r.Days!.First().Phase.Should().Be("Funded");
        r.Days!.First().Day.Should().Be(days[0]);
    }

    [Fact]
    public void Variant_A_takes_max_B_takes_minimum_C_waits_for_buffer()
    {
        var (days, by) = TenWinningDays();
        // 5 Tage × 300 = 1.500 Gewinn → A: 50 % = 750; B: 500; C: 51.500 − 750 − 50.100 = 650 < 1.000 → wartet
        var a = LucidTraderEngine.Run(Flex(), days, by, 0, Cfg("P0"), fundedOnly: true);
        a.Payouts[0].Gross.Should().Be(750m); a.Payouts[0].Day.Should().Be(days[4]);
        a.Payouts[0].BufferAfter.Should().Be(50750m - 50100m);   // MLL beim Antrag fest bei 50.100
        var b = LucidTraderEngine.Run(Flex(), days, by, 0, Cfg("PB"), fundedOnly: true);
        b.Payouts[0].Gross.Should().Be(500m); b.Payouts[0].Day.Should().Be(days[4]);
        var c = LucidTraderEngine.Run(Flex(), days, by, 0, Cfg("P1", buffer: 1000m), fundedOnly: true);
        c.Payouts.Should().NotBeEmpty();
        c.Payouts[0].Day.Should().NotBe(days[4]);
        c.Payouts[0].BufferAfter.Should().BeGreaterThanOrEqualTo(1000m);
    }

    [Fact]
    public void Second_flex_payout_differs_between_total_and_cycle_profit()
    {
        var (days, by) = TenWinningDays();
        // nach Auszahlung 1 (750): Kontostand 50.750. Weitere 5 × 300 = 1.500.
        // gesamt: 50 % × (52.250 − 50.000) = 1.125 · zyklus: 50 % × 1.500 = 750
        var tot = LucidTraderEngine.Run(Flex(), days, by, 0, Cfg("P0", "total"), fundedOnly: true);
        var cyc = LucidTraderEngine.Run(Flex(), days, by, 0, Cfg("P0", "cycle"), fundedOnly: true);
        tot.Payouts.Should().HaveCount(2); cyc.Payouts.Should().HaveCount(2);
        tot.Payouts[1].Gross.Should().Be(1125m);
        cyc.Payouts[1].Gross.Should().Be(750m);
        tot.Payouts[0].Gross.Should().Be(cyc.Payouts[0].Gross);   // erste Auszahlung identisch
    }

    [Fact]
    public void Cashflow_row_keeps_unknown_separate_from_zero()
    {
        var cut = new MoneyCut("2026-04-01", OrderflowV2Service.MFundedNoPay, true, 0m, 0m, 0m, 0, 0m, 0m, 0m, 0m);
        var unk = new MoneyCut("2026-04-01", OrderflowV2Service.MNoData, false, 0m, 0m, 0m, 0, 0m, 0m, 0m, 0m);
        var accs = new List<CfAcc>
        {
            new("2026-03-02", 2, "2026-06-01", null, null, new(), new() { ["30"] = cut }, new() { ["30"] = 20 }, 50000m),
            new("2026-03-03", 1, "2026-03-10", null, null, new(), new() { ["30"] = unk }, new() { ["30"] = 5 }, 50000m),
        };
        var row = OrderflowV2Service.CashflowRow("Flex", "gesamt", "A", 1, "geldlauf", 30, accs);
        row.Known.Should().Be(1); row.Unknown.Should().Be(1); row.NoPay.Should().Be(1); row.WKnown.Should().Be(2);
    }
}
