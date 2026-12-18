using System.Text.Json.Nodes;
using FluentAssertions;
using TradingBot.DevDashboard.Services.Llm;
using TradingBot.DevDashboard.Services.Quant.Report;

namespace TradingBot.Tests.DevDashboard;

public class LlmOosStatsTests
{
    private static long Ms(int day, int hour = 15) => new DateTimeOffset(2026, 11, day, hour, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static TradeRow Row(int i, int day, decimal net, string side = "Long") =>
        new(i, side, Ms(day), Ms(day, 16), 21000, 21001, 0, 1, net + 1, 1, net, net > 0 ? "Target" : "Stop", false, false,
            $"2026-11-{day:00}", null, null, false, "", 0, 0);

    private static OosFold Fold(int i, string pick, int day, params decimal[] nets) => new()
    {
        Index = i, TestFromT = Ms(day), TestToT = Ms(day + 1), TestSessions = 2, SelectedCandidate = pick,
        SelectedParameters = new Dictionary<string, string> { ["stop"] = pick == "A" ? "40" : "60" },
        TrainValue = 1.23456, TestNet = nets.Sum(), TestTrades = nets.Length, BaseNet = 5, BaseTrades = 1,
        TestTradeRows = nets.Select((n, k) => Row(i * 10 + k, day, n)).ToList(),
    };

    // Primärvariante: 4 Folds, Wahl A, A, B, A → 2 verschiedene, A in 75 %, 2 Wechsel. OOS-Trades: +20, −10 | +30 | −15 | +25 → 5 Trades, Netto 50.
    private static ReportOosSection Section() => new()
    {
        PrimaryVariant = "rolling", SelectionRule = "max Net", MinTrainTrades = 5, HoldoutNote = "Holdout reserviert",
        Grid = new[] { new Dictionary<string, string> { ["stop"] = "40" }, new Dictionary<string, string> { ["stop"] = "60" } },
        DevelopmentSessionIds = new[] { "a", "b", "c" }, HoldoutSessionIds = new[] { "h" },
        Variants = new[]
        {
            new OosVariant
            {
                Key = "rolling", Label = "Rollend", Status = "Completed",
                Folds = new[] { Fold(1, "A", 1, 20, -10), Fold(2, "A", 3, 30), Fold(3, "B", 5, -15), Fold(4, "A", 7, 25) },
                OosNet = 50, OosTrades = 5, OosSessions = 4, BaseNetSameSessions = 20, BaseTradesSameSessions = 4, OosMaxDrawdown = 15.123,
                OosSessionResults = new[] { new SessionResult("s1", 10, 2), new SessionResult("s2", 30, 1), new SessionResult("s3", -15, 1), new SessionResult("s4", 25, 1) },
                BaseSessionResults = new[] { new SessionResult("s1", 5, 1), new SessionResult("s2", 30, 1), new SessionResult("s3", -5, 1), new SessionResult("s4", -10, 1) },
            },
            new OosVariant
            {
                Key = "anchored", Label = "Verankert", Status = "Completed",
                Folds = new[] { Fold(1, "B", 1, 50) }, OosNet = 50, OosTrades = 1, BaseNetSameSessions = 60,
            },
        },
    };

    [Fact]
    public void Primary_variant_gets_full_trade_statistics_and_comparison()
    {
        // Entwicklung: Erwartungswert 20 je Trade, Trefferquote 0,75.
        var dev = LlmTradeStats.Compute(new[] { 30m, 30m, 30m, -10m }.Select((n, i) => new LlmTrade(i, null, null, "Long", n)).ToList());
        var s = LlmOosStats.Compute(Section(), dev)!;

        s.PrimaryVariant.Should().Be("rolling");
        s.GridSize.Should().Be(2);
        s.DevelopmentSessions.Should().Be(3);
        s.HoldoutSessions.Should().Be(1);

        var p = s.Variants.Single(v => v.Key == "rolling");
        p.Primary.Should().BeTrue();
        p.OosMinusBase.Should().Be(30m);
        p.OosMaxDrawdown.Should().Be(15.12);
        p.TradeStatistics!.Trades.Should().Be(5);
        p.TradeStatistics.NetPnL.Should().Be(50m);
        p.TradeStatistics.Expectancy.Should().Be(10m);

        var exp = p.DevelopmentVsOos.Single(c => c.Metric == "Erwartungswert je Trade");
        exp.Development.Should().Be(20); exp.Oos.Should().Be(10); exp.Ratio.Should().Be(0.5);
        p.DevelopmentVsOos.Single(c => c.Metric == "Trefferquote").Ratio.Should().Be(0.8);   // 0,6 / 0,75

        p.ParameterStability.Should().Be(new LlmParameterStability(4, 2, "A", 0.75, 2));
        p.Sessions!.OosBetter.Should().Be(2);   // s1, s4
        p.Sessions.BaseBetter.Should().Be(1);   // s3
        p.Sessions.Equal.Should().Be(1);        // s2
        p.Sessions.OosPositiveShare.Should().Be(0.75);
        p.Sessions.BasePositiveShare.Should().Be(0.5);
        p.Sessions.WorstSession.Should().Be("s3");

        p.FoldRows.Should().HaveCount(4);
        p.FoldRows[0].TestFrom.Should().Be("2026-11-01");
        p.FoldRows[0].TrainValue.Should().Be(1.2346);
        p.FoldRows[2].SelectedParameters!["stop"].Should().Be("60");

        var other = s.Variants.Single(v => v.Key == "anchored");
        other.Primary.Should().BeFalse();
        other.TradeStatistics.Should().BeNull();       // nur die Primärvariante bekommt die volle Statistik
        other.OosMinusBase.Should().Be(-10m);
    }

    [Fact]
    public void Ratio_is_only_given_for_a_positive_development_basis()
    {
        var losingDev = LlmTradeStats.Compute(new[] { -10m, 5m }.Select((n, i) => new LlmTrade(i, null, null, "Long", n)).ToList());
        var p = LlmOosStats.Compute(Section(), losingDev)!.Variants.Single(v => v.Primary);
        p.DevelopmentVsOos.Single(c => c.Metric == "Erwartungswert je Trade").Ratio.Should().BeNull();
    }

    [Fact]
    public void Missing_or_empty_oos_gives_null_and_many_folds_are_capped()
    {
        LlmOosStats.Compute(null, null).Should().BeNull();
        LlmOosStats.Compute(new ReportOosSection(), null).Should().BeNull();

        var many = new ReportOosSection { Variants = new[] { new OosVariant { Key = "r", Label = "R",
            Folds = Enumerable.Range(1, 45).Select(i => Fold(i, i % 2 == 0 ? "A" : "B", 1, 1)).ToList() } } };
        var v = LlmOosStats.Compute(many, null)!.Variants.Single();
        v.FoldRows.Should().HaveCount(LlmOosStats.MaxFoldRows);
        v.FoldRowsOmitted.Should().Be(15);
        v.ParameterStability!.Changes.Should().Be(44);
        v.DevelopmentVsOos.Should().BeEmpty();   // ohne Entwicklungsstatistik kein Vergleich
    }

    [Fact]
    public async Task Section_is_included_complete_or_as_valid_compacted_json()
    {
        var oos = LlmOosStats.Compute(Section(), null)!;
        LlmContextService Svc(int perSource) => new(Array.Empty<LlmContextSource>(), perSource, 40_000, new[]
        {
            new LlmRunProvider("backtest", "Backtesting-Bericht",
                _ => Task.FromResult<IEnumerable<(string, string, string?, string?)>>(Array.Empty<(string, string, string?, string?)>()),
                (id, _) => Task.FromResult<LlmRunData?>(new LlmRunData(new { RunId = id }, null, "", new[] { new LlmRunSection("Out-of-Sample-Statistik", oos) }))),
        });

        var full = await Svc(16_000).BuildAsync(new[] { "run:backtest:b1" });
        full.Truncated.Should().BeEmpty();
        full.Text.Should().Contain("Out-of-Sample-Statistik:\n{\"primaryVariant\":\"rolling\"");

        var tight = await Svc(1_500).BuildAsync(new[] { "run:backtest:b1" });
        tight.Truncated.Should().Equal("run:backtest:b1");
        var line = tight.Text!.Split('\n').SkipWhile(l => l != "Out-of-Sample-Statistik:").Skip(1).First();
        var act = () => JsonNode.Parse(line);
        act.Should().NotThrow();   // verdichtet, aber gültiges JSON
    }
}
