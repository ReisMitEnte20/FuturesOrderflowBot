using FluentAssertions;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.DevDashboard.Services.Research;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>NY POC REACTION V1 (docs/NY_POC_REACTION_V1.md): nur NY-POC handelbar, Level ohne Rückgriff, Risikomodell, Kennzahlen/MC deterministisch.</summary>
public class NyPocReactionV1Tests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 2, 8, 0, 0, TimeSpan.Zero);

    private static Candle C(int i, decimal o, decimal h, decimal l, decimal c) =>
        new() { Symbol = "MNQ", OpenTime = T0.AddMinutes(i), CloseTime = T0.AddMinutes(i + 1), Open = o, High = h, Low = l, Close = c, Volume = 100 };

    private static PlannedSessionWindow W() => new("London", "London", DateOnly.FromDateTime(T0.UtcDateTime), T0, T0.AddHours(3), T0.AddHours(3).AddMinutes(-5));

    private static PoiSessionData PrevNy(IReadOnlyDictionary<decimal, decimal>? vol) =>
        new("NewYork", new DateOnly(2026, 2, 27), new DateTimeOffset(2026, 2, 27, 14, 30, 0, TimeSpan.Zero), new DateTimeOffset(2026, 2, 27, 17, 0, 0, TimeSpan.Zero), 105m, 95m, vol);

    [Fact]
    public void Previous_weekday_skips_the_weekend()
    {
        NyPocReactionV1.PreviousWeekday(new DateOnly(2026, 3, 2)).Should().Be(new DateOnly(2026, 2, 27), "Montag → Freitag");
        NyPocReactionV1.PreviousWeekday(new DateOnly(2026, 3, 4)).Should().Be(new DateOnly(2026, 3, 3));
    }

    [Fact]
    public void Level_is_the_poc_of_the_previous_ny_window_lower_price_on_ties_and_known_at_its_end()
    {
        var vol = new Dictionary<decimal, decimal> { [99.75m] = 10, [100m] = 50, [100.25m] = 50, [100.5m] = 5 };
        var l = NyPocReactionV1.Level(PrevNy(vol), 0.25m, 1m, out var why)!;
        why.Should().BeNull();
        l.Type.Should().Be("ny-poc");
        l.Price.Should().Be(100m, "Gleichstand → tieferer Preis");
        l.Lower.Should().Be(99.75m); l.Upper.Should().Be(100.25m);
        l.KnownAt.Should().Be(PrevNy(vol).EndUtc);
    }

    [Fact]
    public void No_level_without_the_previous_ny_session_or_its_footprint()
    {
        NyPocReactionV1.Level(null, 0.25m, 1m, out var a).Should().BeNull();
        a.Should().NotBeNullOrEmpty();
        NyPocReactionV1.Level(PrevNy(null), 0.25m, 1m, out var b).Should().BeNull();
        b.Should().Contain("Kein Footprint");
        NyPocReactionV1.Detect(W(), new List<Candle> { C(0, 1, 1, 1, 1) }, _ => null, null, 0.25m, 1m).Should().BeEmpty();
    }

    [Fact]
    public void Only_the_ny_poc_is_tradable_vwap_and_hvn_never_trigger()
    {
        // Setup-A-Kurs an 100; VWAP der Session liegt um 102 – im dynamischen Katalog wäre das ein eigener POI.
        var bars = new List<Candle>();
        for (int i = 0; i < 35; i++) bars.Add(C(i, 102m, 102.5m, 101.5m, 102m));
        bars.Add(C(35, 102m, 102m, 99.75m, 100.75m));
        bars.Add(C(36, 100.75m, 101m, 100.5m, 100.75m));
        bars.Add(C(37, 100.75m, 102.5m, 100.5m, 102.25m));
        bars.Add(C(38, 102.25m, 103m, 102m, 102.5m));
        var level = PoiCatalog.Line("ny-poc", "ny-poc", 100m, 0.25m, "NY 27.02.", "Test", T0.AddHours(-15));
        var rx = NyPocReactionV1.Detect(W(), bars, _ => null, level, 0.25m, 1m);
        rx.Should().ContainSingle();
        rx.SelectMany(r => r.Hits).Select(h => h.Type).Should().OnlyContain(t => t == "ny-poc");
        rx[0].Setup.Should().Be("A");
        rx[0].Stop.Should().Be(99.5m);
    }

    private static PoiSimSession Losing(int startMin, string day, int id) => new(
        new List<Candle> { C(startMin, 100m, 100m, 100m, 100m), C(startMin + 1, 100m, 100m, 97m, 97m), C(startMin + 2, 97m, 97m, 97m, 97m) },
        T0.AddMinutes(startMin + 170), new[] { new PoiSimEntry(id, true, 98m, T0.AddMinutes(startMin + 1), 100m, day) });

    [Fact]
    public void Drawdown_limit_halts_new_trades_until_the_end_of_the_run()
    {
        var sim = new PoiTradeSimulator(0.25m, 2m, 0m, 0m);
        var s = new[] { Losing(0, "2026-03-02", 1), Losing(10, "2026-03-03", 2), Losing(20, "2026-03-04", 3) };
        var (tr, sk) = sim.RunSequential(s, PoiExitPlan.Fixed2R, new PoiRiskModel(DrawdownLimit: 8m));
        tr.Should().HaveCount(2, "nach −4 −4 = DD 8 ist Schluss");
        sk.Single().Reason.Should().StartWith("Drawdown-Limit erreicht");
    }

    [Fact]
    public void Max_trades_per_day_counts_london_and_new_york_together()
    {
        var sim = new PoiTradeSimulator(0.25m, 2m, 0m, 0m);
        var s = new[] { Losing(0, "2026-03-02", 1), Losing(300, "2026-03-02", 2), Losing(600, "2026-03-03", 3) };
        var (tr, sk) = sim.RunSequential(s, PoiExitPlan.Fixed2R, new PoiRiskModel(MaxTradesPerDay: 1));
        tr.Select(t => t.EntryId).Should().Equal(1, 3);
        sk.Single().Reason.Should().Be("max. Trades pro Tag erreicht");
    }

    [Fact]
    public void Fixed_usd_risk_never_sizes_up_after_losses()
    {
        var sim = new PoiTradeSimulator(0.25m, 2m, 0m, 0m);
        var s = new[] { Losing(0, "2026-03-02", 1), Losing(10, "2026-03-03", 2), Losing(20, "2026-03-04", 3) };
        var (tr, _) = sim.RunSequential(s, PoiExitPlan.Fixed2R, new PoiRiskModel(RiskPerTrade: 8m, MaxContracts: 5));
        tr.Select(t => t.Qty).Should().OnlyContain(q => q == 2, "floor(8/4)=2 – unabhängig von Vorverlusten");
    }

    private static NyPocTrade T(string day, decimal net, decimal mae = 1m) =>
        new(1, "London", day, "Long", "A", 1, day + "T08:01:00Z", 100m, 98m, 104m, day + "T08:11:00Z", 100m + net / 2m, net > 0 ? "TakeProfit" : "StopLoss", false,
            net, 0m, net, 2m, 3m, mae, 4m);

    [Fact]
    public void Metrics_use_usd_after_costs_and_the_closed_equity_drawdown()
    {
        var days = new[] { "2026-03-02", "2026-03-03", "2026-03-04", "2026-03-05" };
        var trades = new[] { T(days[0], 8m), T(days[1], -4m), T(days[1], -4m), T(days[2], 8m) };
        var m = NyPocAnalytics.Metrics(trades, days, 2m);
        m.Net.Should().Be(8m);
        m.GrossProfit.Should().Be(16m); m.GrossLoss.Should().Be(-8m);
        m.ProfitFactor.Should().Be(2m);
        m.WinRate.Should().Be(50m);
        m.MaxDrawdown.Should().Be(8m);
        m.MaxLosingStreak.Should().Be(2);
        m.Sharpe.Should().BeNull("unter 20 Handelstagen keine annualisierte Kennzahl");
        NyPocAnalytics.ClosedDd(new[] { 5m, -3m, -4m, 10m }).Should().Be(7m);
        NyPocAnalytics.WithoutBestDays(trades, 1)[1].Should().Be(0m, "ein bester Tag (+8) weg");
    }

    [Fact]
    public void Monte_carlo_is_deterministic_and_permutation_keeps_the_final_net()
    {
        var days = Enumerable.Range(0, 40).Select(i => new DateOnly(2026, 3, 2).AddDays(i).ToString("yyyy-MM-dd")).ToArray();
        var trades = days.Select((d, i) => T(d, i % 3 == 0 ? -4m : 6m)).ToList();
        var a = NyPocAnalytics.MonteCarlo(trades, days, 500);
        var b = NyPocAnalytics.MonteCarlo(trades, days, 500);
        a.Methods.Select(m => m.MaxDrawdown.P50).Should().Equal(b.Methods.Select(m => m.MaxDrawdown.P50));
        var perm = a.Methods.Single(m => m.Key == "perm");
        perm.FinalNet.P5.Should().Be(perm.FinalNet.P95, "Umordnen ändert die Summe nicht");
        perm.FinalNet.P50.Should().Be(trades.Sum(t => t.Net));
        a.Methods.Select(m => m.Key).Should().Equal("perm", "boot", "dayblock");
    }
}
