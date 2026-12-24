using FluentAssertions;
using TradingBot.DevDashboard.Services.Research;
using Xunit;

namespace TradingBot.Tests.Research;

public sealed class ResearchLedgerServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ledger_test_" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private ResearchLedgerService Svc() => new(null, _dir);

    private void WriteLedger()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "bars", "2022"));
        File.WriteAllText(Path.Combine(_dir, "_index.json"),
            """{"version":"ledger-1","items":[{"slug":"STUDY5__N03-HI","net":5493.02}],"candidate":{"slug":"STUDY5__N03-HI","status":"awaiting-oos"}}""");
        File.WriteAllText(Path.Combine(_dir, "STUDY5__N03-HI.json"), """
        {"meta":{"study":"STUDY5","variant":"N03/HI"},"summary":{"trades":3,"net":10.0},
         "trades":[{"n":1,"day":"2022-01-04","side":"Long","netUsd":5.0},
                   {"n":2,"day":"2022-01-05","side":"Short","netUsd":-2.0},
                   {"n":3,"day":"2023-02-01","side":"Long","netUsd":7.0}]}
        """);
        File.WriteAllText(Path.Combine(_dir, "bars", "2022", "2022-01-04.json"), """{"day":"2022-01-04","rows":[[1,1,1,1,1,1,0]]}""");
    }

    [Fact]
    public void Missing_ledger_is_not_an_error()
    {
        var s = Svc();
        s.Index()["configured"]!.GetValue<bool>().Should().BeFalse();
        s.Variant("STUDY5", "N03/HI").Should().BeNull();
        s.Trades("STUDY5", "N03-HI", 0, 10).Should().BeNull();
        s.Bars("2022-01-04").Should().BeNull();
        s.TradeDays("STUDY5", "N03/HI").Should().BeEmpty();
    }

    [Fact]
    public void Variant_omits_trades_and_counts_them()
    {
        WriteLedger();
        var v = Svc().Variant("STUDY5", "N03/HI")!;
        v.ContainsKey("trades").Should().BeFalse();
        v["tradeCount"]!.GetValue<int>().Should().Be(3);
        v["summary"]!["net"]!.GetValue<double>().Should().Be(10.0);
        Svc().Index()["candidate"]!["status"]!.GetValue<string>().Should().Be("awaiting-oos");
    }

    [Fact]
    public void Trades_are_filtered_and_paged()
    {
        WriteLedger();
        var s = Svc();
        s.Trades("STUDY5", "N03-HI", 0, 10)!["total"]!.GetValue<int>().Should().Be(3);
        s.Trades("STUDY5", "N03-HI", 0, 10, side: "Long")!["total"]!.GetValue<int>().Should().Be(2);
        s.Trades("STUDY5", "N03-HI", 0, 10, year: "2023")!["total"]!.GetValue<int>().Should().Be(1);
        s.Trades("STUDY5", "N03-HI", 0, 10, result: "loss")!["total"]!.GetValue<int>().Should().Be(1);
        var page = s.Trades("STUDY5", "N03-HI", 1, 1)!;
        page["items"]!.AsArray().Should().HaveCount(1);
        page["items"]![0]!["n"]!.GetValue<int>().Should().Be(2);
        s.TradeDays("STUDY5", "N03/HI").Should().Equal("2022-01-04", "2022-01-05", "2023-02-01");
        s.Bars("2022-01-04").Should().Contain("\"rows\"");
    }

    [Theory]
    [InlineData("study5", "N03")]
    [InlineData("STUDY5", "../x")]
    [InlineData("STUDY5", "a b")]
    [InlineData("..\\STUDY", "C02")]
    public void Rejects_invalid_keys(string study, string variant)
    {
        var act = () => Svc().Variant(study, variant);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Rejects_invalid_day() => ((Action)(() => Svc().Bars("2022-1-4"))).Should().Throw<ArgumentException>();

    [Fact]
    public void Monte_carlo_genesis_kind_uses_ledger_nets_in_exit_order()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "STUDY11__C02-F1559.json"), """
        {"meta":{"block":"DEV"},"trades":[{"n":1,"exitUtc":"2022-01-05T20:00:00Z","netUsd":-3.0},
                                           {"n":2,"exitUtc":"2022-01-04T20:00:00Z","netUsd":10.0},
                                           {"n":3,"exitUtc":"2022-01-06T20:00:00Z","netUsd":4.0}]}
        """);
        var (nets, scope, reason) = Svc().Nets("STUDY11__C02-F1559");
        reason.Should().BeNull();
        nets.Should().Equal(10.0, -3.0, 4.0);
        scope.Should().Contain("STUDY11");
        Svc().Nets("kaputt").Reason.Should().NotBeNull();
        Svc().Nets("STUDY11__FEHLT").Reason.Should().NotBeNull();

        var outDir = Path.Combine(_dir, "mc");
        var r = new RobustnessService(null, null, Path.Combine(_dir, "search"), outDir) { Ledger = Svc() };
        var (res, why) = r.Compute(new RobustnessScope("genesis", "STUDY11__C02-F1559"));
        why.Should().BeNull();
        res!.Trades.Should().Be(3);
        res.OriginalNet.Should().Be(11.0);
        res.OriginalMaxDrawdown.Should().Be(3.0);
        r.Cached(new RobustnessScope("genesis", "STUDY11__C02-F1559")).Should().NotBeNull();
        new RobustnessService(null, null, "x", outDir).Compute(new RobustnessScope("genesis", "STUDY11__C02-F1559")).Reason.Should().NotBeNull();
    }

    [Fact]
    public void Slug_matches_export() => ResearchLedgerService.Slug("STUDY5", "N03/HI").Should().Be("STUDY5__N03-HI");
}
