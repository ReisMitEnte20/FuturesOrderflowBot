using FluentAssertions;
using TradingBot.Backtesting.PropFirm;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>LucidFlex 50K (docs/LUCIDFLEX_50K_RULES.md): EOD-Trailing ≠ Intraday, Lock bei 50.100, DLL Soft / MLL Hard, Consistency 40 %,
/// 3 Handelstage, Funded-Auszahlungen (5 Tage ≥ 150, 50 % bis 2.000, Minimum 500, Reset, MLL fest), max. 5 Auszahlungen. Synthetische Werte.</summary>
public class LucidFlexTests
{
    private static readonly PropFirmProfile P = new("t", "LucidFlex 50K", "test", 50000m, 3000m, 2000m, 100m, 1200m, true, 0.40m, 3, 40, 0.90m, 5, 150m, 500m, 0.50m, 2000m, 5,
        new[] { new PropScalingTier(-1_000_000m, 20), new PropScalingTier(1000m, 30), new PropScalingTier(2000m, 40) });
    private static readonly DateTimeOffset T0 = new(2026, 3, 2, 14, 0, 0, TimeSpan.Zero);

    /// <summary>Tage d00, d01, … mit je einem Trade (Netto für 1 Kontrakt; MAE in Punkten, pv = 2).</summary>
    private static (List<string> Days, Dictionary<string, List<PropTrade>> By) Seq(params (decimal Net, decimal Mae)[] xs)
    {
        var days = xs.Select((_, i) => $"d{i:00}").ToList();
        var by = xs.Select((x, i) => new PropTrade(i + 1, days[i], "NewYork", T0.AddDays(i), T0.AddDays(i).AddMinutes(10), x.Net, 1m, x.Mae, false))
            .Where(t => t.Net1 != 0 || t.MaePoints != 0).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.ToList());
        return (days, by);
    }
    private static PropSimResult Run((List<string> Days, Dictionary<string, List<PropTrade>> By) s, int micros = 1, bool open = true, int start = 0) =>
        LucidFlexSimulator.Run(P, s.Days, s.By, start, new PropSimOptions(micros, open, 2m));

    [Fact]
    public void Profile_from_config_matches_the_documented_50k_values()
    {
        var path = Path.Combine(FindRoot(), "config", "propfirms", "lucidflex-50k.json");
        var p = PropFirmProfile.Load(path);
        p.Should().Match<PropFirmProfile>(x => x.StartBalance == 50000m && x.ProfitTarget == 3000m && x.MaxLossLimit == 2000m && x.LockedMll == 50100m
            && x.InitialTrailBalance == 52100m && x.DailyLossLimit == 1200m && x.ConsistencyPct == 0.40m && x.MinTradingDays == 3 && x.MaxMicrosEval == 40
            && x.QualifyingDays == 5 && x.MinDayProfit == 150m && x.MinPayout == 500m && x.MaxPayout == 2000m && x.MaxPayouts == 5 && x.ProfitSplit == 0.90m);
        p.FundedMaxMicros(0).Should().Be(20); p.FundedMaxMicros(1500).Should().Be(30); p.FundedMaxMicros(2500).Should().Be(40); p.FundedMaxMicros(-300).Should().Be(20);
    }

    [Fact]
    public void Consistency_view_handles_zero_and_negative_profit()
    {
        var a = ConsistencyView.Of(2000m, 1500m, 2, 3000m, 0.40m);
        a.Pct.Should().Be(75m); a.RequiredProfit.Should().Be(3750m); a.ExtraForConsistency.Should().Be(750m); a.MissingToTarget.Should().Be(1000m);
        ConsistencyView.Of(0m, 0m, 0, 3000m, 0.40m).Should().Match<ConsistencyView>(x => x.Pct == null && x.RequiredProfit == 3000m && x.MissingToTarget == 3000m);
        ConsistencyView.Of(-400m, 300m, 3, 3000m, 0.40m).Should().Match<ConsistencyView>(x => x.Pct == null && x.RequiredProfit == 3000m && x.MissingToTarget == 3400m);
        ConsistencyView.Of(3200m, 1000m, 4, 3000m, 0.40m).RequiredProfit.Should().Be(3000m, "1.000 / 0,4 = 2.500 < 3.000");
    }

    [Fact]
    public void Eod_trailing_uses_closing_balance_not_intraday_peak_and_locks_at_50100()
    {
        // Tag 1: +900 → Tagesschluss 50.900 → MLL am Tag 2 = 48.900 (nicht vom Intraday-Hoch)
        var r = Run(Seq((900m, 0m), (-100m, 0m), (1400m, 0m), (-10m, 0m)), open: false);
        r.Days[1].Mll.Should().Be(48900m);
        r.Days[3].Mll.Should().Be(50100m, "Tagesschluss 52.200 ≥ 52.100 → MLL gesperrt bei 50.100");
        // gesperrt bleibt gesperrt, auch wenn der Kontostand fällt
        var s = Run(Seq((2200m, 0m), (-500m, 0m), (-10m, 0m)), open: false);
        s.Days[2].Mll.Should().Be(50100m);
    }

    [Fact]
    public void Dll_is_soft_and_mll_is_hard()
    {
        // Tag 1: −1.300 realisiert → DLL (50.000 − 1.200) – Tag gesperrt, Konto lebt weiter
        var (days, by) = Seq((-1300m, 0m), (100m, 0m));
        by["d00"].Add(new PropTrade(99, "d00", "NewYork", T0.AddMinutes(30), T0.AddMinutes(40), 500m, 1m, 0m, false));
        var r = LucidFlexSimulator.Run(P, days, by, 0, new PropSimOptions(1, false, 2m));
        r.Days[0].Breach.Should().Be("DLL"); r.Days[0].Skipped.Should().Be(1, "zweiter Trade am DLL-Tag entfällt");
        r.EvalStatus.Should().Be(LucidFlexSimulator.Incomplete); r.DllHitsEval.Should().Be(1);
        // offen: MAE 700 Punkte × 2 = 1.400 > 1.200 → Liquidation an der DLL-Grenze, obwohl der Trade realisiert +50 wäre
        var o = Run(Seq((50m, 700m)));
        o.Days[0].Balance.Should().Be(48800m); o.Breaches.Single().Uncertain.Should().BeTrue("nur der offene Verlust löst aus");
        // MLL: nach 2 Tagen mit −1.100 liegt der Kontostand bei 47.800 ≤ 48.000 → verloren
        var h = Run(Seq((-1100m, 0m), (-1100m, 0m), (500m, 0m)), open: false);
        h.EvalStatus.Should().Be(LucidFlexSimulator.Failed); h.EvalEnd.Should().Be("d01");
    }

    [Fact]
    public void Pass_needs_target_three_trading_days_and_40_percent_consistency()
    {
        Run(Seq((3100m, 0m), (10m, 0m), (10m, 0m))).EvalStatus.Should().Be(LucidFlexSimulator.Incomplete, "3.120 < 3.100/0,4 = 7.750");
        var r = Run(Seq((1000m, 0m), (1000m, 0m), (1100m, 0m)));
        r.EvalStatus.Should().Be(LucidFlexSimulator.Passed); r.EvalTradingDays.Should().Be(3);
        var c = Run(Seq((1600m, 0m), (900m, 0m), (600m, 0m), (900m, 0m)));
        c.EvalStatus.Should().Be(LucidFlexSimulator.Passed); c.ConsistencyBlocked.Should().BeTrue("bei 3.100 ist 1.600/3.100 = 52 %"); c.EvalTradingDays.Should().Be(4);
        var m = Run(Seq((1000m, 0m), (2100m, 0m), (100m, 0m)));
        m.MinDaysBlocked.Should().BeTrue();
        Run(Seq((1000m, 0m), (0m, 0m), (1000m, 0m), (1100m, 0m))).EvalTradingDays.Should().Be(3, "Tage ohne Trade zählen nicht");
    }

    [Fact]
    public void Funded_payouts_follow_cycle_rules_and_stop_after_five()
    {
        var xs = new List<(decimal, decimal)> { (1000m, 0m), (1000m, 0m), (1100m, 0m) };          // Evaluation bestanden (Tag 3)
        xs.AddRange(Enumerable.Repeat((200m, 0m), 5));                                              // Funded: 5 × 200 → Gewinn 1.000 → 50 % = 500
        xs.AddRange(Enumerable.Repeat((149m, 0m), 6));                                              // < 150: keine qualifizierenden Tage
        var r = Run(Seq(xs.ToArray()));
        r.EvalStatus.Should().Be(LucidFlexSimulator.Passed);
        r.Payouts.Should().Be(1); r.PayoutGross.Should().Be(500m); r.PayoutTrader.Should().Be(450m);
        var pay = r.Days.Single(d => d.Payout > 0);
        pay.Balance.Should().Be(50500m);
        r.Days.Last().Mll.Should().Be(50100m, "nach der Auszahlung fest bei der Locked-MLL");
        r.Days.Last().QualDays.Should().Be(0);
        // Minimum 500: 5 × 150 = 750 → 50 % = 375 < 500 → keine Auszahlung
        var lo = Run(Seq(new[] { (1000m, 0m), (1000m, 0m), (1100m, 0m) }.Concat(Enumerable.Repeat((150m, 0m), 5)).ToArray()));
        lo.Payouts.Should().Be(0);
        // höchstens 2.000 je Auszahlung, höchstens 5 Auszahlungen → Live (nicht simuliert)
        var big = Run(Seq(new[] { (1000m, 0m), (1000m, 0m), (1100m, 0m) }.Concat(Enumerable.Repeat((900m, 0m), 60)).ToArray()), micros: 1);
        big.Payouts.Should().Be(5); big.FundedStatus.Should().Be(LucidFlexSimulator.Live);
        big.Days.Where(d => d.Payout > 0).Should().OnlyContain(d => d.Payout <= 2000m);
    }

    [Fact]
    public void Funded_scaling_caps_size_and_never_grows_after_losses()
    {
        var r = Run(Seq((40m, 0m), (40m, 0m), (44m, 0m), (0.4m, 0m)), micros: 25);   // × 25 = 1.000 / 1.000 / 1.100 → bestanden
        r.Days.Last().MaxMicros.Should().Be(20, "Funded-Start: Gewinn < 1.000 → max. 20 Micros");
        r.Days.First().MaxMicros.Should().Be(25, "Evaluation: max. 40 Micros");
    }

    private static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "config", "propfirms"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("Repo-Wurzel mit config/propfirms nicht gefunden");
    }
}
