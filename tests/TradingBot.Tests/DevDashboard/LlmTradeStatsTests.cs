using FluentAssertions;
using TradingBot.DevDashboard.Services.Llm;

namespace TradingBot.Tests.DevDashboard;

public class LlmTradeStatsTests
{
    // Handbeispiel (Reihenfolge nach Ausstieg): +100 L, −50 S, +30 L, −20 S, −40 L, +80 S; je 30 Minuten; Tage 01./01./02./02./03./03.12.
    private static IReadOnlyList<LlmTrade> Hand()
    {
        decimal[] nets = { 100, -50, 30, -20, -40, 80 };
        return nets.Select((n, i) =>
        {
            var entry = new DateTimeOffset(2026, 12, 1 + i / 2, 15, 0, 0, TimeSpan.Zero).AddMinutes(i % 2 * 60);
            return new LlmTrade(i + 1, entry, entry.AddMinutes(30), i % 2 == 0 ? "Long" : "Short", n, n + 1, 1, "New York", n > 0 ? "Target" : "Stop");
        }).Reverse().ToList();   // absichtlich unsortiert übergeben
    }

    [Fact]
    public void Hand_example_matches_manual_calculation()
    {
        var s = LlmTradeStats.Compute(Hand(), "Basislauf");
        s.Trades.Should().Be(6);
        s.Wins.Should().Be(3);
        s.Losses.Should().Be(3);
        s.WinRate.Should().Be(0.5);
        s.NetPnL.Should().Be(100m);
        s.GrossPnL.Should().Be(106m);
        s.Fees.Should().Be(6m);
        s.ProfitFactor.Should().Be(1.909);      // 210 / 110
        s.AvgWin.Should().Be(70m);
        s.AvgLoss.Should().Be(-36.67m);
        s.Payoff.Should().Be(1.909);            // 70 / 36,67
        s.Expectancy.Should().Be(16.67m);
        s.MedianTrade.Should().Be(5m);          // (−20 + 30) / 2
        s.MaxConsecutiveWins.Should().Be(1);
        s.MaxConsecutiveLosses.Should().Be(2);  // −20, −40
        s.MaxDrawdown.Should().Be(80m);         // Kurve 100, 50, 80, 60, 20, 100 → 100 − 20
        s.NetToMaxDrawdown.Should().Be(1.25);
        s.LargestWin.Should().Be(100m);
        s.LargestLoss.Should().Be(-50m);
        s.AvgHoldingMinutes.Should().Be(30);
        s.Top5ShareOfNet.Should().Be(1.5);      // 100 + 80 + 30 − 20 − 40 = 150 → 150 / 100
        s.FirstTradeUtc.Should().Be("2026-12-01T15:00Z");
        s.LastTradeUtc.Should().Be("2026-12-03T16:30Z");
    }

    [Fact]
    public void Groups_by_side_day_month_and_exit_reason()
    {
        var s = LlmTradeStats.Compute(Hand());
        var longs = s.BySide.Single(g => g.Key == "Long");
        longs.Trades.Should().Be(3); longs.Net.Should().Be(90m); longs.WinRate.Should().Be(0.667); longs.ProfitFactor.Should().Be(3.25);
        var shorts = s.BySide.Single(g => g.Key == "Short");
        shorts.Net.Should().Be(10m); shorts.ProfitFactor.Should().Be(1.143);

        s.Days!.Days.Should().Be(3);
        s.Days.PositiveDayShare.Should().Be(1);
        s.Days.BestDay.Should().Be("2026-12-01"); s.Days.BestDayNet.Should().Be(50m);
        s.Days.WorstDay.Should().Be("2026-12-02"); s.Days.WorstDayNet.Should().Be(10m);

        s.ByMonth.Single().Should().Be(new LlmGroupStat("2026-12", 6, 100m, 0.5, 1.909, 16.67m));
        s.ByExitReason.Select(g => (g.Key, g.Trades)).Should().BeEquivalentTo(new[] { ("Target", 3), ("Stop", 3) });
        s.ByEntryHourUtc.Select(g => g.Key).Should().Equal("15", "16");
        s.Best.Select(t => t.Net).Should().Equal(100m, 80m, 30m, -20m, -40m);
        s.Worst.First().Should().Be(new LlmTradeRef(2, "2026-12-01T16:00Z", "Short", -50m, "New York", "Stop"));
    }

    [Fact]
    public void Edge_cases_no_trades_only_wins_missing_times()
    {
        LlmTradeStats.Compute(Array.Empty<LlmTrade>()).Trades.Should().Be(0);

        var onlyWins = LlmTradeStats.Compute(new[] { new LlmTrade(1, null, null, "buy", 10), new LlmTrade(2, null, null, "BUY", 20) });
        onlyWins.ProfitFactor.Should().BeNull();      // ohne Verluste nicht definiert
        onlyWins.MaxDrawdown.Should().Be(0m);
        onlyWins.NetToMaxDrawdown.Should().BeNull();
        onlyWins.Days.Should().BeNull();
        onlyWins.GrossPnL.Should().BeNull();          // nicht für alle Trades bekannt → nicht erfinden
        onlyWins.BySide.Single().Key.Should().Be("Long");
    }

    [Fact]
    public void Time_parsing_accepts_iso_and_unix_ms()
    {
        LlmTradeStats.ParseTime("2026-12-01T15:00:00Z").Should().Be(new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero));
        LlmTradeStats.ParseTime("2026-12-01T15:00:00").Should().Be(new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero));
        LlmTradeStats.ParseTime(null).Should().BeNull();
        LlmTradeStats.ParseTime("kein Datum").Should().BeNull();
        LlmTradeStats.FromUnixMs(1_764_601_200_000).Should().Be(DateTimeOffset.FromUnixTimeMilliseconds(1_764_601_200_000));
        LlmTradeStats.FromUnixMs(0).Should().BeNull();
    }

    [Fact]
    public async Task Context_contains_full_statistics_from_all_trades_and_no_trade_sample()
    {
        var trades = Enumerable.Range(1, 5_000).Select(i =>
            new LlmTrade(i, new DateTimeOffset(2026, 1, 1, 15, 0, 0, TimeSpan.Zero).AddHours(i), null, i % 2 == 0 ? "Long" : "Short", i % 3 == 0 ? -10 : 12)).ToList();
        var svc = new LlmContextService(Array.Empty<LlmContextSource>(), 16_000, 40_000, new[]
        {
            new LlmRunProvider("mtf", "MTF-/Paper-Lauf",
                _ => Task.FromResult<IEnumerable<(string, string, string?, string?)>>(Array.Empty<(string, string, string?, string?)>()),
                (id, _) => Task.FromResult<LlmRunData?>(new LlmRunData(new { RunId = id, Strategy = "X", Trades = Array.Empty<object>() }, trades, "gesamter Lauf"))),
        });
        var b = await svc.BuildAsync(new[] { "run:mtf:m1" });
        b.Used.Should().Equal("run:mtf:m1");
        b.Text.Should().Contain("aus allen 5000 Trades berechnet");
        b.Text.Should().Contain("\"trades\":5000");
        b.Text.Should().Contain("\"netPnL\":" + (trades.Sum(t => t.Net)).ToString(System.Globalization.CultureInfo.InvariantCulture));
        b.Text.Should().Contain("Lauf ohne Einzeltrades");
        b.Text.Should().NotContain("\"_gesamt\"");   // keine gekürzte Trade-Liste im Lauf
        b.Truncated.Should().BeEmpty();
    }
}
