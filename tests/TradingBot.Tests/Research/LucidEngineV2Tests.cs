using System.Text.Json;
using FluentAssertions;
using TradingBot.Backtesting.PropFirm;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>
/// LucidTraderEngine V2 (docs/genesis/LUCID_ENGINE_V2.md): je korrigierter Regel (A4, A5, A7, A8, A9, A10, A11, A12) ein handgerechnetes Beispiel mit
/// Grenzfällen (genau an der Schwelle, 1 Cent darüber/darunter, Grenztag ±1), dazu der Nachweis, dass V1 unverändert ist und V2 im V1-Modus V1 exakt
/// reproduziert. Synthetische Werte, 1 MNQ, nur realisierte Verluste, Auszahlungspolitik P0.
/// </summary>
public class LucidEngineV2Tests
{
    private static readonly PropFirmProfile Flex = new("t-flex", "LucidFlex 50K", "test", 50000m, 3000m, 2000m, 100m, 1200m, true, 0.40m, 1, 40, 0.90m, 5, 150m, 500m, 0.50m,
        2000m, 5, new[] { new PropScalingTier(-1_000_000m, 20), new PropScalingTier(1000m, 30), new PropScalingTier(2000m, 40) });
    private static readonly PropFirmProfile Pro = new("t-pro", "LucidPro 50K", "test", 50000m, 3000m, 2000m, 100m, 1200m, true, 0.40m, 1, 40, 0.90m, 0, 0m, 500m, 1.0m,
        2000m, 5, new[] { new PropScalingTier(-1_000_000m, 40) })
    { Product = "Pro", EvalConsistency = false, ScaleDllPct = 0.60m, PayoutBufferBalance = 52100m, MinCycleProfit = 500m, PayoutCaps = new[] { 2000m, 2500m } };
    private static readonly LtV2Params Prm = new(30, 1m, 5, 10, 0.50m, 0.52m);

    private static LucidV2Rules R(LtV2FlexPayoutBase s1 = LtV2FlexPayoutBase.S1a_Total, LtV2ProConsistencyDenominator s3 = LtV2ProConsistencyDenominator.S3a_Cycle,
        LtV2ScaleDllBase s4 = LtV2ScaleDllBase.S4a_PeakMinusStart, LtV2Inactivity inact = LtV2Inactivity.Off, LtV2FlexConsistencyAddOn addOn = LtV2FlexConsistencyAddOn.None) =>
        new(s1, s3, s4, inact, Prm, addOn);
    private static LtConfig Cfg(bool stopWhenPassed = true) => new(LtOpenLoss.Realized, new LtRisk("R0", 1), StopWhenPassed: stopWhenPassed, KeepDetail: true);

    /// <summary>Aufeinanderfolgende Kalendertage ab 2026-03-02, je Tag die Netto-Werte der Trades (leer = kein Trade).</summary>
    private static (List<string> Days, Dictionary<string, List<LtTrade>> By) Seq(params decimal[][] perDay) =>
        At(perDay.Select((n, i) => (new DateOnly(2026, 3, 2).AddDays(i).ToString("yyyy-MM-dd"), n)).ToArray());

    private static (List<string> Days, Dictionary<string, List<LtTrade>> By) At(params (string Day, decimal[] Nets)[] d)
    {
        var by = new Dictionary<string, List<LtTrade>>(); int id = 1;
        foreach (var (day, nets) in d)
        {
            if (nets.Length == 0) continue;
            var t0 = new DateTimeOffset(DateOnly.Parse(day).ToDateTime(new TimeOnly(14, 0)), TimeSpan.Zero);
            by[day] = nets.Select((n, k) => new LtTrade(id++, day, "NewYork", t0.AddMinutes(30 * k), t0.AddMinutes(30 * k + 10), true, 100m, 80m, 140m, 100m + n / 2m,
                "TakeProfit", n, 1m, 20m, 0m, 0m, 0m, false)).ToList();
        }
        return (d.Select(x => x.Day).ToList(), by);
    }
    private static decimal[] N(params decimal[] n) => n;
    private static decimal[][] Repeat(decimal net, int days) => Enumerable.Range(0, days).Select(_ => N(net)).ToArray();

    // ------------------------------------------------------------ A9: MLL-Lock nur bei Schluss > 52.100

    [Fact]
    public void A9_mll_locks_only_when_the_close_exceeds_the_initial_trail_balance()
    {
        var exact = Seq(N(2100m), N());                       // Schluss genau 52.100,00
        var v2 = LucidTraderEngineV2.Run(Flex, R(), exact.Days, exact.By, 0, Cfg());
        var v1c = LucidTraderEngineV2.Run(Flex, LucidV2Rules.V1Compatible(Cfg()), exact.Days, exact.By, 0, Cfg());
        v2.MllLockDayEval.Should().BeNull("„exceeds“ = strikt größer; 52.100,00 ist nicht größer als 52.100");
        v1c.MllLockDayEval.Should().Be("2026-03-02", "V1 lockt bei ≥");
        // Wirkung auf die MLL selbst: keine – min(52.100 − 2.000; 50.100) = 50.100 in beiden Lesarten.
        v2.Core.Days!.Last().Mll.Should().Be(50100m);
        v1c.Core.Days!.Last().Mll.Should().Be(50100m);

        var above = Seq(N(2100.01m), N());                    // 1 Cent darüber
        LucidTraderEngineV2.Run(Flex, R(), above.Days, above.By, 0, Cfg()).MllLockDayEval.Should().Be("2026-03-02");
        var below = Seq(N(2099.99m), N());                    // 1 Cent darunter: MLL 50.099,99
        var rb = LucidTraderEngineV2.Run(Flex, R(), below.Days, below.By, 0, Cfg());
        rb.MllLockDayEval.Should().BeNull();
        rb.Core.Days!.Last().Mll.Should().Be(50099.99m);
    }

    // ------------------------------------------------------------ A5: LucidScale-DLL (Aktivierung „closes above“, Basis-Szenarien S4a–S4d)

    [Fact]
    public void A5_scale_dll_activates_only_when_the_close_is_above_52100()
    {
        var exact = Seq(N(2100m), N());                       // Pro Funded: Schluss genau 52.100,00, kein Payout (bester Tag 2.100 > 40 % × 2.100)
        var v1 = LucidTraderEngine.Run(Pro, exact.Days, exact.By, 0, Cfg(), fundedOnly: true);
        v1.Days!.Last().DllLevel.Should().Be(52100m - 1260m, "V1 (FROZEN): ≥ aktiviert, max(1.200; 0,6 × 2.100 = 1.260)");
        LucidTraderEngineV2.Run(Pro, LucidV2Rules.V1Compatible(Cfg()), exact.Days, exact.By, 0, Cfg(), fundedOnly: true).Core.Days!.Last().DllLevel.Should().Be(50840m);
        var v2 = LucidTraderEngineV2.Run(Pro, R(), exact.Days, exact.By, 0, Cfg(), fundedOnly: true);
        v2.Core.Days!.Last().DllLevel.Should().Be(52100m - 1200m, "„closes above“: bei genau 52.100 bleibt die feste DLL 1.200");
        v2.ScaleDllActiveFrom.Should().BeNull();

        var above = Seq(N(2100.01m), N());
        var ra = LucidTraderEngineV2.Run(Pro, R(), above.Days, above.By, 0, Cfg(), fundedOnly: true);
        ra.Core.Days!.Last().DllLevel.Should().Be(52100.01m - 1260.01m, "S4a: round(0,6 × 2.100,01 = 1.260,006; 2) = 1.260,01");
        ra.ScaleDllActiveFrom.Should().Be("2026-03-03");
    }

    [Theory]
    [InlineData(LtV2ScaleDllBase.S4a_PeakMinusStart, false, 2400)]       // 0,6 × (54.000 − 50.000)
    [InlineData(LtV2ScaleDllBase.S4b_PeakMinusTrail, false, 1140)]       // 0,6 × (54.000 − 52.100)
    [InlineData(LtV2ScaleDllBase.S4b_PeakMinusTrail, true, 1200)]        // V1-Untergrenze (Repo-Annahme) hebt S4b auf 1.200
    [InlineData(LtV2ScaleDllBase.S4c_PeakBalance, false, 32400)]         // 0,6 × 54.000 – faktisch keine DLL
    [InlineData(LtV2ScaleDllBase.S4d_PeakMinusStartResetAfterPayout, false, 2400)]  // ohne Auszahlung = S4a
    public void A5_scale_dll_base_scenarios_for_peak_close_54000(LtV2ScaleDllBase s4, bool floor, int expectedDll)
    {
        var s = Seq(N(4000m), N());
        var r = R(s4: s4) with { ScaleDllFixedFloor = floor };
        LucidTraderEngineV2.Run(Pro, r, s.Days, s.By, 0, Cfg(), fundedOnly: true).Core.Days!.Last().DllLevel.Should().Be(54000m - expectedDll);
    }

    [Fact]
    public void A5_S4d_restarts_the_peak_after_a_payout()
    {
        // Pro Funded 4 × +800: Tag 3 Zyklus 3.200, bester Tag 800 ≤ 1.280, Auszahlung min(2.000; 53.200 − 52.100) = 1.100 → Stand 52.100.
        var s = Seq(N(800m), N(800m), N(800m), N(800m), N());
        var a = LucidTraderEngineV2.Run(Pro, R(s4: LtV2ScaleDllBase.S4a_PeakMinusStart), s.Days, s.By, 0, Cfg(), fundedOnly: true);
        var d = LucidTraderEngineV2.Run(Pro, R(s4: LtV2ScaleDllBase.S4d_PeakMinusStartResetAfterPayout), s.Days, s.By, 0, Cfg(), fundedOnly: true);
        a.Core.Payouts.Should().ContainSingle().Which.Gross.Should().Be(1100m);
        d.Core.Payouts.Should().ContainSingle().Which.Gross.Should().Be(1100m);
        a.Core.Days!.Last().DllLevel.Should().Be(52100m - 1920m, "S4a: 0,6 × (53.200 − 50.000)");
        d.Core.Days!.Last().DllLevel.Should().Be(52100m - 1260m, "S4d: Maximum neu ab 52.100 → 0,6 × 2.100");
    }

    // ------------------------------------------------------------ A4: Pro-Funded-Consistency-Nenner (S3a Zyklus / S3b Konto)

    [Fact]
    public void A4_cycle_one_is_identical_in_both_readings_with_boundary_at_exactly_40_percent()
    {
        // +1.200, +1.200, +600: Zyklus 3.000, bester Tag 1.200 = 0,4 × 3.000 (≤ erfüllt), Auszahlung min(2.000; 53.000 − 52.100) = 900
        var s = Seq(N(1200m), N(1200m), N(600m));
        foreach (var s3 in new[] { LtV2ProConsistencyDenominator.S3a_Cycle, LtV2ProConsistencyDenominator.S3b_Account })
            LucidTraderEngineV2.Run(Pro, R(s3: s3), s.Days, s.By, 0, Cfg(), fundedOnly: true).Core.Payouts.Should().ContainSingle()
                .Which.Should().Match<LtPayout>(p => p.Gross == 900m && p.Day == "2026-03-04");
        // 1 Cent darüber: 1.200,01 > 0,4 × 3.000,01 = 1.200,004 → keine Auszahlung
        var o = Seq(N(1200.01m), N(1200m), N(600m));
        foreach (var s3 in new[] { LtV2ProConsistencyDenominator.S3a_Cycle, LtV2ProConsistencyDenominator.S3b_Account })
            LucidTraderEngineV2.Run(Pro, R(s3: s3), o.Days, o.By, 0, Cfg(), fundedOnly: true).Core.Payouts.Should().BeEmpty();
    }

    [Fact]
    public void A4_cycle_two_account_profit_denominator_allows_an_earlier_payout()
    {
        // Zyklus 1 wie oben (Auszahlung 900, Stand 52.100, Kontogewinn 2.100). Zyklus 2: +1.400 → Stand 53.500, Kontogewinn 3.500.
        // S3b: 1.400 ≤ 0,4 × 3.500 = 1.400 → Auszahlung min(2.500; 53.500 − 52.100) = 1.400. S3a: 1.400 ≤ 0,4 × 1.400 = 560? nein.
        var s = Seq(N(1200m), N(1200m), N(600m), N(1400m));
        var a = LucidTraderEngineV2.Run(Pro, R(s3: LtV2ProConsistencyDenominator.S3a_Cycle), s.Days, s.By, 0, Cfg(), fundedOnly: true);
        var b = LucidTraderEngineV2.Run(Pro, R(s3: LtV2ProConsistencyDenominator.S3b_Account), s.Days, s.By, 0, Cfg(), fundedOnly: true);
        a.Core.Payouts.Select(p => p.Gross).Should().Equal(900m);
        b.Core.Payouts.Select(p => p.Gross).Should().Equal(900m, 1400m);
        // 1 Cent darüber: 1.400,01 > 0,4 × 3.500,01 = 1.400,004
        var o = Seq(N(1200m), N(1200m), N(600m), N(1400.01m));
        LucidTraderEngineV2.Run(Pro, R(s3: LtV2ProConsistencyDenominator.S3b_Account), o.Days, o.By, 0, Cfg(), fundedOnly: true).Core.Payouts.Select(p => p.Gross).Should().Equal(900m);
    }

    // ------------------------------------------------------------ A8: Flex-Auszahlungsbasis S1a / S1b / S1c

    [Theory]
    [InlineData(LtV2FlexPayoutBase.S1a_Total, 1500, 51500)]
    [InlineData(LtV2FlexPayoutBase.S1b_Cycle, 500, 52500)]
    [InlineData(LtV2FlexPayoutBase.S1c_Balance, 2000, 51000)]
    public void A8_flex_payout_base_matches_the_rules_document_example(LtV2FlexPayoutBase s1, int second, int balanceAfter)
    {
        // LUCID_RULES Q1: Auszahlung 1 bei 54.000 (2.000 → 52.000), Zyklus 2 = 5 × 200 → 53.000.
        var s = Seq(Repeat(800m, 5).Concat(Repeat(200m, 5)).ToArray());
        var r = LucidTraderEngineV2.Run(Flex, R(s1: s1), s.Days, s.By, 0, Cfg(), fundedOnly: true);
        r.Core.Payouts.Select(p => p.Gross).Should().Equal(2000m, second);
        r.Core.Payouts[1].BalanceAfter.Should().Be(balanceAfter);
        r.Core.Payouts[1].Day.Should().Be("2026-03-11");
    }

    [Fact]
    public void A8_V1_engine_is_unchanged_for_total_and_cycle()
    {
        var s = Seq(Repeat(800m, 5).Concat(Repeat(200m, 5)).ToArray());
        LucidTraderEngine.Run(Flex, s.Days, s.By, 0, Cfg(), fundedOnly: true).Payouts.Select(p => p.Gross).Should().Equal(2000m, 1500m);
        LucidTraderEngine.Run(Flex, s.Days, s.By, 0, Cfg() with { FlexProfitBase = "cycle" }, fundedOnly: true).Payouts.Select(p => p.Gross).Should().Equal(2000m, 500m);
    }

    [Fact]
    public void A8_S1c_payout_that_would_reach_the_locked_mll_is_not_requested()
    {
        // 5 × +420 = 52.100: S1c 2.000 → 50.100 = gelockte MLL (≤) → kein Antrag. S1a: 0,5 × 2.100 = 1.050 → 51.050.
        var exact = Seq(Repeat(420m, 5));
        var c = LucidTraderEngineV2.Run(Flex, R(s1: LtV2FlexPayoutBase.S1c_Balance), exact.Days, exact.By, 0, Cfg(), fundedOnly: true);
        c.Core.Payouts.Should().BeEmpty();
        c.Flags.Should().ContainSingle(f => f.StartsWith("PAYOUT_WOULD_BREACH_MLL"));
        LucidTraderEngineV2.Run(Flex, R(), exact.Days, exact.By, 0, Cfg(), fundedOnly: true).Core.Payouts.Single().Gross.Should().Be(1050m);
        // 5 × 420,01 = 52.100,05 → 50.100,05 > 50.100 → Auszahlung 2.000
        var above = Seq(Repeat(420.01m, 5));
        LucidTraderEngineV2.Run(Flex, R(s1: LtV2FlexPayoutBase.S1c_Balance), above.Days, above.By, 0, Cfg(), fundedOnly: true).Core.Payouts.Single()
            .Should().Match<LtPayout>(p => p.Gross == 2000m && p.BalanceAfter == 50100.05m);
    }

    // ------------------------------------------------------------ A10: Bestehen in Echtzeit

    [Fact]
    public void A10_evaluation_passes_in_real_time_after_the_trade_that_meets_the_target()
    {
        // Pro-Eval, Tag 1: +3.000, dann −500. V1 ohne StopWhenPassed prüft nur am Tagesschluss (52.500 < 53.000) → nicht bestanden.
        var s = Seq(N(3000m, -500m));
        var cfg = Cfg(stopWhenPassed: false);
        LucidTraderEngine.Run(Pro, s.Days, s.By, 0, cfg).EvalStatus.Should().Be(LucidTraderEngine.Incomplete);
        var v2 = LucidTraderEngineV2.Run(Pro, R(), s.Days, s.By, 0, cfg);
        v2.Core.EvalStatus.Should().Be(LucidTraderEngineV2.Passed);
        v2.EvalPassTradeId.Should().Be(1);
        v2.EvalPassAt.Should().Be("2026-03-02T14:10:00Z");
        v2.Core.EvalTrades.Should().Be(1);
        v2.Core.EvalFinalBalance.Should().Be(53000m);

        var below = Seq(N(2999.99m, -500m));                 // 1 Cent unter dem Ziel
        LucidTraderEngineV2.Run(Pro, R(), below.Days, below.By, 0, cfg).Core.EvalStatus.Should().Be(LucidTraderEngineV2.Incomplete);
        var second = Seq(N(2999.99m, 0.01m, -500m));        // Ziel genau mit dem 2. Trade
        var r2 = LucidTraderEngineV2.Run(Pro, R(), second.Days, second.By, 0, cfg);
        r2.EvalPassTradeId.Should().Be(2);
        r2.Core.EvalFinalBalance.Should().Be(53000m);
    }

    // ------------------------------------------------------------ A7: 50-%-Consistency-Add-on (S11a) und Cushion-Sensitivität (S11b)

    [Fact]
    public void A7_addon_50_percent_allows_passing_in_two_days()
    {
        var s = Seq(N(1500m), N(1500m));                      // Gewinn 3.000, bester Tag 1.500
        LucidTraderEngineV2.Run(Flex, R(), s.Days, s.By, 0, Cfg()).Core.EvalStatus.Should().Be(LucidTraderEngineV2.Incomplete, "40 %: erforderlich 1.500 / 0,4 = 3.750");
        var a = LucidTraderEngineV2.Run(Flex, R(addOn: LtV2FlexConsistencyAddOn.S11a_Pct50), s.Days, s.By, 0, Cfg());
        a.Core.EvalStatus.Should().Be(LucidTraderEngineV2.Passed, "50 %: 1.500 / 0,5 = 3.000");
        a.Core.PassDay.Should().Be("2026-03-03");
        var o = Seq(N(1500.01m), N(1499.99m));                // bester Tag 1 Cent darüber → erforderlich 3.000,02
        LucidTraderEngineV2.Run(Flex, R(addOn: LtV2FlexConsistencyAddOn.S11a_Pct50), o.Days, o.By, 0, Cfg()).Core.EvalStatus.Should().Be(LucidTraderEngineV2.Incomplete);
    }

    [Fact]
    public void A7_S11b_cushion_is_only_a_sensitivity_from_the_1560_example()
    {
        var s = Seq(N(1560m), N(1440m));                      // Beispiel F-CONS: 1.560 bei 3.000
        LucidTraderEngineV2.Run(Flex, R(addOn: LtV2FlexConsistencyAddOn.S11a_Pct50), s.Days, s.By, 0, Cfg()).Core.EvalStatus.Should().Be(LucidTraderEngineV2.Incomplete);
        var b = LucidTraderEngineV2.Run(Flex, R(addOn: LtV2FlexConsistencyAddOn.S11b_CushionSensitivity), s.Days, s.By, 0, Cfg());
        b.Core.EvalStatus.Should().Be(LucidTraderEngineV2.Passed, "1.560 / 0,52 = 3.000");
        b.Flags.Should().Contain(f => f.Contains("NICHT BELEGT"));
        var o = Seq(N(1560.01m), N(1439.99m));
        LucidTraderEngineV2.Run(Flex, R(addOn: LtV2FlexConsistencyAddOn.S11b_CushionSensitivity), o.Days, o.By, 0, Cfg()).Core.EvalStatus.Should().Be(LucidTraderEngineV2.Incomplete);
    }

    [Fact]
    public void A7_addon_is_rejected_for_pro_and_without_a_configured_percentage()
    {
        var s = Seq(N(100m));
        var act = () => LucidTraderEngineV2.Run(Pro, R(addOn: LtV2FlexConsistencyAddOn.S11a_Pct50), s.Days, s.By, 0, Cfg());
        act.Should().Throw<InvalidOperationException>();
        var noPct = R(addOn: LtV2FlexConsistencyAddOn.S11a_Pct50) with { Params = Prm with { ConsistencyAddOnPct = null } };
        ((Action)(() => LucidTraderEngineV2.Run(Flex, noPct, s.Days, s.By, 0, Cfg()))).Should().Throw<InvalidOperationException>();
    }

    // ------------------------------------------------------------ A11: Inaktivität 30 Kalendertage (Q14: S14a / S14b)

    [Theory]
    [InlineData("2026-03-31", LtV2Inactivity.S14a_TradeByDayNMinus1, null)]          // Abstand 29 → lebt
    [InlineData("2026-04-01", LtV2Inactivity.S14a_TradeByDayNMinus1, "2026-04-01")]  // Abstand 30 → am 30. Tag gelöscht
    [InlineData("2026-04-01", LtV2Inactivity.S14b_TradeByDayN, null)]                // Abstand 30 → Trade am 30. Tag genügt
    [InlineData("2026-04-02", LtV2Inactivity.S14b_TradeByDayN, "2026-04-02")]        // Abstand 31 → am 31. Tag gelöscht
    public void A11_inactivity_boundary_day_in_both_scenarios(string next, LtV2Inactivity scenario, string? closedOn)
    {
        var s = At(("2026-03-02", N(100m)), (next, N(100m)));
        var r = LucidTraderEngineV2.Run(Flex, R(inact: scenario), s.Days, s.By, 0, Cfg());
        r.InactiveOn.Should().Be(closedOn);
        if (closedOn is null) { r.Core.EvalTrades.Should().Be(2); r.Core.EvalStatus.Should().Be(LucidTraderEngineV2.Incomplete); }
        else { r.Core.EvalStatus.Should().Be(LucidTraderEngineV2.InactiveClosed); r.InactivePhase.Should().Be("Evaluation"); r.Core.EvalTrades.Should().Be(1); r.EvalEndIndex.Should().Be(0); }
    }

    [Theory]
    [InlineData(0.99, "2026-04-01")]     // |Netto| < 1 USD zählt nicht → Frist läuft seit 03-02
    [InlineData(1.00, null)]             // genau 1 USD zählt
    [InlineData(-1.00, null)]            // Betrag zählt, auch ein Verlust
    public void A11_only_trades_with_at_least_one_dollar_net_reset_the_clock(double mid, string? closedOn)
    {
        var s = At(("2026-03-02", N(100m)), ("2026-03-20", N((decimal)mid)), ("2026-04-01", N(100m)));
        LucidTraderEngineV2.Run(Flex, R(inact: LtV2Inactivity.S14a_TradeByDayNMinus1), s.Days, s.By, 0, Cfg()).InactiveOn.Should().Be(closedOn);
    }

    [Fact]
    public void A11_opening_day_starts_the_clock_and_funded_clock_starts_on_the_pass_day()
    {
        var open = At(("2026-03-02", N()), ("2026-04-01", N(100m)));
        LucidTraderEngineV2.Run(Flex, R(inact: LtV2Inactivity.S14a_TradeByDayNMinus1), open.Days, open.By, 0, Cfg()).InactiveOn.Should().Be("2026-04-01");
        // Pro: bestanden am 03-02 (Real-time), Funded-Trade 03-31 (Abstand 29), danach Abstand 30 bis 04-30 → Funded gelöscht
        var s = At(("2026-03-02", N(3000m)), ("2026-03-31", N(100m)), ("2026-04-30", N(100m)));
        var r = LucidTraderEngineV2.Run(Pro, R(inact: LtV2Inactivity.S14a_TradeByDayNMinus1), s.Days, s.By, 0, Cfg());
        r.Core.EvalStatus.Should().Be(LucidTraderEngineV2.Passed);
        r.Core.FundedStatus.Should().Be(LucidTraderEngineV2.InactiveClosed);
        r.InactivePhase.Should().Be("Funded");
        r.InactiveOn.Should().Be("2026-04-30");
        r.Core.FundedTrades.Should().Be(1);
        r.FundedEndIndex.Should().Be(1);
    }

    [Fact]
    public void A11_requires_parameters_and_calendar_dates()
    {
        var s = At(("2026-03-02", N(100m)));
        ((Action)(() => LucidTraderEngineV2.Run(Flex, R(inact: LtV2Inactivity.S14a_TradeByDayNMinus1) with { Params = null }, s.Days, s.By, 0, Cfg())))
            .Should().Throw<InvalidOperationException>();
        var bad = (Days: new List<string> { "d00" }, By: new Dictionary<string, List<LtTrade>>());
        ((Action)(() => LucidTraderEngineV2.Run(Flex, R(inact: LtV2Inactivity.S14a_TradeByDayNMinus1), bad.Days, bad.By, 0, Cfg()))).Should().Throw<FormatException>();
        LucidTraderEngineV2.Run(Flex, R(), bad.Days, bad.By, 0, Cfg()).InactiveOn.Should().BeNull("ohne A11 genügen beliebige Tageskennungen wie in V1");
    }

    // ------------------------------------------------------------ A12: Haushalt (5 Funded, 10 Eval+Funded, Live-Übergang schließt Sim-Konten)

    private static readonly List<string> D15 = Enumerable.Range(0, 15).Select(i => $"x{i:00}").ToList();
    private static LtPayout Pay(int no, int day, decimal gross) => new(no, $"x{day:00}", gross, gross * 0.9m, 0m, 0m, 0);

    [Theory]
    [InlineData(5, 5)]
    [InlineData(6, 5)]
    public void A12_at_most_five_funded_accounts_at_the_same_time(int accounts, int granted)
    {
        var acc = Enumerable.Range(0, accounts).Select(k => new LtHouseholdInput($"A{k}", 0, 0, 1, 5, false, Array.Empty<LtPayout>())).ToList();
        var h = LucidHouseholdV2.Apply(D15, acc, Prm);
        h.Accounts.Count(a => a.FundedGranted).Should().Be(granted);
        if (accounts > granted) h.Accounts.Last().Status.Should().Contain("Funded nicht aktiviert");
    }

    [Theory]
    [InlineData(10, 10)]
    [InlineData(11, 10)]
    public void A12_at_most_ten_eval_plus_funded_accounts_open(int accounts, int opened)
    {
        var acc = Enumerable.Range(0, accounts).Select(k => new LtHouseholdInput($"E{k}", 0, 3, -1, -1, false, Array.Empty<LtPayout>())).ToList();
        LucidHouseholdV2.Apply(D15, acc, Prm).Accounts.Count(a => a.Opened).Should().Be(opened);
    }

    [Fact]
    public void A12_live_transition_closes_all_other_sim_accounts()
    {
        var a = new LtHouseholdInput("A", 0, 1, 2, 10, true, new[] { Pay(1, 4, 1000m), Pay(2, 6, 1000m), Pay(3, 8, 1000m), Pay(4, 9, 1000m), Pay(5, 10, 1000m) });
        var b = new LtHouseholdInput("B", 0, 1, 2, 14, false, new[] { Pay(1, 5, 800m), Pay(2, 10, 800m), Pay(3, 12, 800m) });
        var c = new LtHouseholdInput("C", 11, 14, -1, -1, false, Array.Empty<LtPayout>());
        var d = new LtHouseholdInput("D", 3, 14, -1, -1, false, Array.Empty<LtPayout>());
        var h = LucidHouseholdV2.Apply(D15, new[] { a, b, c, d }, Prm);
        h.LiveDay.Should().Be("x10"); h.LiveAccountId.Should().Be("A");
        var byId = h.Accounts.ToDictionary(x => x.Id);
        byId["A"].KeptPayouts.Should().HaveCount(5);
        byId["B"].KeptPayouts.Select(p => p.Day).Should().Equal("x05");                  // Tag 10 (gleicher Tag, konservativ) und 12 entfallen
        byId["B"].DroppedPayouts.Should().Be(2); byId["B"].ClosedByLiveOn.Should().Be("x10");
        byId["C"].Opened.Should().BeFalse("nach dem Live-Übergang darf der Haushalt keine Sim-Konten handeln");
        byId["D"].ClosedByLiveOn.Should().Be("x10");
        h.KeptTrader.Should().Be(5 * 900m + 720m);
        h.Notes.Should().Contain(n => n.Contains("nicht simulierbar"));
    }

    [Fact]
    public void A12_household_input_from_an_engine_result()
    {
        var s = Seq(N(3000m), N(100m), N());
        var r = LucidTraderEngineV2.Run(Pro, R(), s.Days, s.By, 0, Cfg());
        var hi = LtHouseholdInput.From("P", r, s.Days.Count - 1);
        hi.Should().Match<LtHouseholdInput>(x => x.EvalStart == 0 && x.EvalEnd == 0 && x.FundedStart == 1 && x.FundedEnd == 2 && !x.ReachedLastSimPayout);
    }

    // ------------------------------------------------------------ V1 unverändert, V2-V1-Modus = V1

    [Fact]
    public void V2_in_V1_compatible_mode_reproduces_V1_exactly()
    {
        var rnd = new Random(11);
        var days = Enumerable.Range(0, 140).Select(i => new DateOnly(2026, 1, 5).AddDays(i).ToString("yyyy-MM-dd")).ToList();
        var by = new Dictionary<string, List<LtTrade>>(); int id = 1;
        foreach (var day in days)
        {
            int n = rnd.Next(4); if (n == 0) continue;
            var t0 = new DateTimeOffset(DateOnly.Parse(day).ToDateTime(new TimeOnly(14, 0)), TimeSpan.Zero);
            by[day] = Enumerable.Range(0, n).Select(k =>
            {
                decimal net = rnd.Next(-300, 520) + rnd.Next(100) / 100m, r = rnd.Next(8, 40), sure = rnd.Next(0, 60), max = sure + rnd.Next(0, 80);
                return new LtTrade(id++, day, "NewYork", t0.AddMinutes(30 * k), t0.AddMinutes(30 * k + 10), rnd.Next(2) == 0, 100m, 100m - r, 100m + 2 * r, 100m + net / 2m,
                    net < 0 ? "StopLoss" : "TakeProfit", net, 1.24m, r, max + rnd.Next(0, 40), sure, max, rnd.Next(9) == 0, "V1", r + 1);
            }).ToList();
        }
        var risks = new[] { new LtRisk("R0", 1), new LtRisk("R0", 3), new LtRisk("R1", Budget: 300m), new LtRisk("R4", Budget: 400m, BufferFrac: 0.3m) };
        int runs = 0;
        foreach (var p in new[] { Flex, Flex with { MinTradingDays = 3 }, Pro })
            foreach (var open in new[] { LtOpenLoss.Realized, LtOpenLoss.OpenSure, LtOpenLoss.OpenMax, LtOpenLoss.RawMae })
                foreach (var rk in risks)
                    foreach (var (pay, cons, stop, fpb) in new[] { ("P0", "C0", true, "total"), ("P1", "C2", false, "cycle"), ("P2", "C3", true, "cycle"), ("P3", "C4", false, "total"), ("PB", "C1", true, "total") })
                        foreach (var fundedOnly in new[] { false, true })
                            for (int start = 1; start < days.Count; start += 23)
                            {
                                var c = new LtConfig(open, rk, cons, 1000m, 600m, stop, pay, 1000m, 750m, 10, 2m, true, 0.25m, null, fpb);
                                var v1 = LucidTraderEngine.Run(p, days, by, start, c, fundedOnly: fundedOnly);
                                var v2 = LucidTraderEngineV2.Run(p, LucidV2Rules.V1Compatible(c), days, by, start, c, fundedOnly: fundedOnly);
                                JsonSerializer.Serialize(v2.Core).Should().Be(JsonSerializer.Serialize(v1), $"{p.Id} {open} {rk.Label} {pay} {cons} start={start} fo={fundedOnly}");
                                runs++;
                            }
        runs.Should().BeGreaterThan(1000);
    }

    [Fact]
    public void V2_default_rules_differ_from_V1_only_where_a_correction_applies()
    {
        // Ohne Grenzfall (kein Schluss genau 52.100, StopWhenPassed an, keine Inaktivität) rechnen V1 und V2-Standard (S1a/S3a/S4a) gleich.
        var s = Seq(N(700m), N(900m), N(-200m), N(1100m), N(800m), N(), N(400m), N(300m), N(250m), N(600m), N(500m), N(450m));
        var c = Cfg();
        foreach (var p in new[] { Flex, Pro })
        {
            var v1 = LucidTraderEngine.Run(p, s.Days, s.By, 0, c);
            var v2 = LucidTraderEngineV2.Run(p, R(), s.Days, s.By, 0, c);
            JsonSerializer.Serialize(v2.Core).Should().Be(JsonSerializer.Serialize(v1), p.Id);
        }
    }

    // ------------------------------------------------------------ Konfiguration

    [Fact]
    public void V2_profiles_load_unchanged_core_values_and_the_new_v2Rules_block()
    {
        string dir = Path.Combine(FindRoot(), "config", "propfirms");
        var flex = PropFirmProfile.Load(Path.Combine(dir, "lucidflex-50k.v2-2026-12-23.json"));
        var pro = PropFirmProfile.Load(Path.Combine(dir, "lucidpro-50k.v2-2026-12-23.json"));
        flex.Should().Match<PropFirmProfile>(x => x.MinTradingDays == 1 && x.ConsistencyPct == 0.40m && x.MaxPayouts == 5 && x.LockedMll == 50100m && x.InitialTrailBalance == 52100m);
        pro.Should().Match<PropFirmProfile>(x => x.Product == "Pro" && x.MaxPayouts == 5 && x.ScaleDllPct == 0.60m && x.PayoutBufferBalance == 52100m);
        LtV2Params.Load(Path.Combine(dir, "lucidflex-50k.v2-2026-12-23.json")).Should().Be(new LtV2Params(30, 1m, 5, 10, 0.50m, 0.52m));
        LtV2Params.Load(Path.Combine(dir, "lucidpro-50k.v2-2026-12-23.json")).Should().Be(new LtV2Params(30, 1m, 5, 10, null, null));
        ((Action)(() => LtV2Params.Load(Path.Combine(dir, "lucidflex-50k.json")))).Should().Throw<InvalidOperationException>("das FROZEN-Profil bleibt ohne v2-Block");
        R().Scenario.Should().Be("S1a·S3a·S4a·INACT-off·AddOn-off·lock>·scale>·nofloor·pass-rt");
        LucidV2Rules.V1Compatible(Cfg()).Scenario.Should().Be("S1a·S3a·S4a·INACT-off·AddOn-off·lock>=·scale>=·floor·pass-eod");
    }

    private static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "config", "propfirms"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("Repo-Wurzel mit config/propfirms nicht gefunden");
    }
}
