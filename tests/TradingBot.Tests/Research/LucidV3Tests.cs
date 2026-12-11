using FluentAssertions;
using TradingBot.Backtesting.PropFirm;
using TradingBot.DevDashboard.Services.Research;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>LucidFlex Adaptive Trader V3 (docs/LUCID_V3_FREEZE.md): Gewinnstopp (Tradezahl, R-Normierung, nur realisiert, R unbekannt), Varianten D0–D5,
/// Sperrliste im Konto, gleiche Startlisten, Gründe je Fenster (Priorität), Block-Bootstrap, Holm, Max. Drawdown. Synthetische Werte.</summary>
public class LucidV3Tests
{
    private static readonly DateTimeOffset T0 = new(2026, 6, 10, 7, 0, 0, TimeSpan.Zero);
    private static LtTrade T(int id, string day, int minute, int dur, decimal net, string kind = "V1", int dayOffset = 0) =>
        new(id, day, kind == "V1" ? "NewYork" : "London", T0.AddDays(dayOffset).AddMinutes(minute), T0.AddDays(dayOffset).AddMinutes(minute + dur), true, 100m, 90m, 120m,
            100m + net / 2m, net > 0 ? "TakeProfit" : "StopLoss", net, 1m, 10m, 5m, 5m, 5m, false, kind, 10m);
    private static V3Variant V(string key, int? max = null, decimal? loss = null, decimal? pr = null, int minT = 0) => new(key, key, max, loss, pr, minT, false);
    private static Dictionary<string, decimal?> R(decimal? r) => new() { ["d0"] = r, ["d1"] = r };
    private static Dictionary<string, List<LtTrade>> By(params LtTrade[] l) => new() { ["d0"] = LtDayControl.Order(l) };
    private static List<int> Taken(V3Variant v, Dictionary<string, List<LtTrade>> by, decimal? r = 25m, int qty = 1) =>
        LtDayControl.Continuous(new[] { "d0" }, by, OrderflowV2Service.V3Rules(v, R(r), false, 0m), qty).Taken.Select(t => t.Id).ToList();

    // Tag: +30, +30 (= +60 nach 2 Trades), dann zwei weitere Signale
    private static Dictionary<string, List<LtTrade>> Day() => By(T(1, "d0", 10, 10, 30m), T(2, "d0", 30, 10, 30m), T(3, "d0", 50, 10, -20m), T(4, "d0", 70, 10, 40m));

    [Fact]
    public void D0_takes_everything_and_D2_stops_after_two_regardless_of_result()
    {
        Taken(V("D0"), Day()).Should().Equal(1, 2, 3, 4);
        Taken(V("D2", max: 2), Day()).Should().Equal(1, 2);
        // D2 sperrt auch nach zwei Verlusten weiter – das Pauschallimit fragt nicht nach dem Ergebnis
        Taken(V("D2", max: 2), By(T(1, "d0", 10, 10, -30m), T(2, "d0", 30, 10, -30m), T(3, "d0", 50, 10, 90m))).Should().Equal(1, 2);
    }

    [Fact]
    public void D3_stops_only_after_two_trades_and_plus_two_R()
    {
        // R = 25: +2R = 50. Nach 2 Trades +60 ≥ 50 → Schluss
        Taken(V("D3", pr: 2m, minT: 2), Day()).Should().Equal(1, 2);
        // R = 35: +2R = 70 > 60 → kein Stopp, alle Trades
        Taken(V("D3", pr: 2m, minT: 2), Day(), r: 35m).Should().Equal(1, 2, 3, 4);
        // Ein einzelner großer Gewinner reicht bei D3 nicht (Tradezahl < 2), bei D5 schon
        var big = By(T(1, "d0", 10, 10, 80m), T(2, "d0", 30, 10, 10m), T(3, "d0", 50, 10, 10m));
        Taken(V("D3", pr: 2m, minT: 2), big).Should().Equal(1, 2);
        Taken(V("D5", pr: 2m), big).Should().Equal(1);
    }

    [Fact]
    public void D4_uses_one_and_a_half_R_and_threshold_scales_with_contracts()
    {
        // R = 35: +1,5R = 52,5 ≤ 60 → Stopp nach 2 Trades (D3 mit 70 hätte weitergehandelt)
        Taken(V("D4", pr: 1.5m, minT: 2), Day(), r: 35m).Should().Equal(1, 2);
        // 3 Kontrakte: Tagesnetto 180, Schwelle 1,5 × 35 × 3 = 157,5 → Stopp; Normierung in R, nicht in USD
        Taken(V("D4", pr: 1.5m, minT: 2), Day(), r: 35m, qty: 3).Should().Equal(1, 2);
        Taken(V("D4", pr: 1.5m, minT: 2), Day(), r: 45m, qty: 3).Should().Equal(new[] { 1, 2, 3, 4 }, "1,5 × 45 × 3 = 202,5 > 180");
    }

    [Fact]
    public void Profit_stop_is_inactive_without_R_and_uses_only_realised_results()
    {
        Taken(V("D5", pr: 2m), Day(), r: null).Should().Equal(1, 2, 3, 4);
        // Signal 2 kommt während Trade 1 noch läuft: kein Wissen über dessen Ausgang – Sperre nur über POSITION_OPEN, nie über einen offenen Gewinn
        var overlap = By(T(1, "d0", 10, 30, 80m), T(2, "d0", 20, 10, 10m), T(3, "d0", 60, 10, 10m));
        var (tk, sk) = LtDayControl.Continuous(new[] { "d0" }, overlap, OrderflowV2Service.V3Rules(V("D5", pr: 2m), R(25m), false, 0m));
        tk.Select(t => t.Id).Should().Equal(1);
        sk.Select(s => s.Code).Should().Equal("POSITION_OPEN", "PROFIT_STOP");
    }

    [Fact]
    public void Profit_stop_resets_each_day_and_engine_records_skips()
    {
        var days = new[] { "d0", "d1" };
        var by = new Dictionary<string, List<LtTrade>>
        {
            ["d0"] = LtDayControl.Order(new[] { T(1, "d0", 10, 10, 60m), T(2, "d0", 30, 10, 10m) }),
            ["d1"] = new() { T(3, "d1", 10, 10, 10m, dayOffset: 1) },
        };
        var rules = OrderflowV2Service.V3Rules(V("D5", pr: 2m), R(25m), true, 2.5m);
        var P = new PropFirmProfile("t", "LucidFlex 50K", "test", 50000m, 3000m, 2000m, 100m, 1200m, true, 0.40m, 3, 40, 0.90m, 5, 150m, 500m, 0.50m, 2000m, 5,
            new[] { new PropScalingTier(-1_000_000m, 20), new PropScalingTier(1000m, 30), new PropScalingTier(2000m, 40) });
        var cfg = new LtConfig(LtOpenLoss.OpenSure, new LtRisk("R0", 1, CostPerContract: 2.5m), "C0", StopWhenPassed: true, PointValue: 2m, KeepDetail: true, Control: rules);
        var r = LucidTraderEngine.Run(P, days, by, 0, cfg);
        r.Taken.Select(t => t.Id).Should().Equal(1, 3);
        r.Skips.Should().ContainSingle().Which.Should().Be(new LtSkip("d0", "Evaluation", 2, "PROFIT_STOP") with { Reason = r.Skips[0].Reason });
        r.Skips[0].Reason.Should().StartWith("Gewinnstopp");
        r.Blocks["PROFIT_STOP"].Should().Be(1);
    }

    [Fact]
    public void Fixed_start_lists_do_not_depend_on_the_variant()
    {
        var days = Enumerable.Range(0, 60).Select(i => new DateTime(2026, 1, 5).AddDays(i)).Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            .Select(d => d.ToString("yyyy-MM-dd")).ToList();
        var s21 = OrderflowV2Service.L21Starts(days, 21, new[] { "2026-02-02" });
        s21.Should().NotBeEmpty();
        s21.Select(i => days[i]).Should().NotContain(d => DateTime.Parse(d) <= new DateTime(2026, 2, 2) && DateTime.Parse(d).AddDays(20) >= new DateTime(2026, 2, 2));
        OrderflowV2Service.L21Starts(days, 21, new[] { "2026-02-02" }).Should().Equal(s21, "Startlisten sind eine reine Funktion von Daten, Horizont und Lücken");
    }

    private static V3WindowFacts Facts(string status = "Incomplete", decimal profit = 500m, decimal req = 3000m, int td = 5, decimal costs = 50m, decimal blocked = 0m,
        int signals = 10, decimal e = 80m, int win = 3) => new(status, profit, req, td, 3, 3000m, costs, blocked, signals, e, win);

    [Fact]
    public void Window_reasons_follow_the_frozen_priority()
    {
        LucidV3Analytics.Reasons(Facts(status: LucidTraderEngine.Passed))[0].Should().Be("bestanden");
        LucidV3Analytics.Reasons(Facts(status: LucidTraderEngine.Failed, profit: -2000m))[0].Should().Be("6");
        LucidV3Analytics.Reasons(Facts(profit: 3100m, req: 3500m))[0].Should().Be("7");
        LucidV3Analytics.Reasons(Facts(profit: 2950m, costs: 60m))[0].Should().Be("4");
        LucidV3Analytics.Reasons(Facts(profit: 2600m, blocked: 450m))[0].Should().Be("5");
        LucidV3Analytics.Reasons(Facts(signals: 10, e: 80m))[0].Should().Be("1", "10 × 80 = 800 < 3.000");
        LucidV3Analytics.Reasons(Facts(signals: 50, e: 80m, win: 2))[0].Should().Be("2");
        LucidV3Analytics.Reasons(Facts(signals: 50, e: 80m, win: 4))[0].Should().Be("3");
        // Mehrfach-Kennzeichen: zu wenige Signale und zu wenige Gewinntage zugleich
        LucidV3Analytics.Reasons(Facts(signals: 10, win: 1)).Should().Equal("1", "2");
    }

    [Fact]
    public void Block_path_is_deterministic_circular_and_consecutive()
    {
        var a = LucidV3Analytics.BlockPath(new Random(7), 10, 12, 5);
        var b = LucidV3Analytics.BlockPath(new Random(7), 10, 12, 5);
        a.Should().Equal(b);
        a.Should().HaveCount(12).And.OnlyContain(i => i >= 0 && i < 10);
        for (int k = 1; k < 5; k++) a[k].Should().Be((a[0] + k) % 10, "innerhalb eines Blocks folgen die Tage zusammenhängend (zirkulär)");
    }

    [Fact]
    public void Bootstrap_p_value_is_deterministic_and_reacts_to_the_mean()
    {
        var pos = Enumerable.Range(0, 200).Select(i => i % 3 == 0 ? 30m : 5m).ToList();
        var noise = Enumerable.Range(0, 200).Select(i => i % 2 == 0 ? 20m : -20m).ToList();
        LucidV3Analytics.BootstrapP(pos, 2000, 5, 1).Should().Be(LucidV3Analytics.BootstrapP(pos, 2000, 5, 1));
        LucidV3Analytics.BootstrapP(noise, 2000, 5, 1).Should().BeGreaterThan(0.2);
        var drift = noise.Select((x, i) => x + (i % 3 == 0 ? 15m : 0m)).ToList();
        LucidV3Analytics.BootstrapP(drift, 2000, 5, 1).Should().BeLessThan(0.05);
    }

    [Fact]
    public void Holm_adjusts_monotonically_and_caps_at_one()
    {
        var adj = LucidV3Analytics.Holm(new[] { 0.01, 0.04, 0.03, 0.5 });
        adj.Zip(new[] { 0.04, 0.09, 0.09, 0.5 }).Should().OnlyContain(z => Math.Abs(z.First - z.Second) < 1e-12);
        LucidV3Analytics.Holm(new[] { 0.07, 0.2 }).Zip(new[] { 0.14, 0.2 }).Should().OnlyContain(z => Math.Abs(z.First - z.Second) < 1e-12);
        LucidV3Analytics.Holm(new[] { 0.6, 0.9 }).Should().OnlyContain(x => x <= 1.0);
    }

    [Fact]
    public void Max_drawdown_of_realised_results()
    {
        LucidV3Analytics.MaxDd(new[] { 100m, -50m, -70m, 200m, -30m }).Should().Be(120m);
        LucidV3Analytics.MaxDd(Array.Empty<decimal>()).Should().Be(0m);
    }
}
