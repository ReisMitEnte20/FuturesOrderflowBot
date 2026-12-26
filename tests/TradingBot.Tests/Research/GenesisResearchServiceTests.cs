using FluentAssertions;
using TradingBot.DevDashboard.Services.DataCenter;
using TradingBot.DevDashboard.Services.Research;
using Xunit;

namespace TradingBot.Tests.Research;

public sealed class GenesisResearchServiceTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "gr_test_" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_base, true); } catch (IOException) { } }

    [Fact]
    public void Groups_register_by_study_counts_survivors_and_reads_cost_envelope()
    {
        var repo = Path.Combine(_base, "repo");
        var reg = Path.Combine(repo, "docs", "genesis", "register");
        Directory.CreateDirectory(reg);
        File.WriteAllText(Path.Combine(repo, "docs", "genesis", "STUDY2_PROTOKOLL.md"), "x");
        File.WriteAllLines(Path.Combine(reg, "EXPERIMENT_LOG.jsonl"), new[]
        {
            """{"utc":"2026-12-23T21:11:01Z","strategy":"PULSE/RETEST/T1D0","configId":"P1-M0","from":"2021-01-01","to":"2024-06-30","block":"DEV","result":{"trades":100,"net":-50.5,"pf":0.8,"passP1":false}}""",
            """{"utc":"2026-12-24T00:14:56Z","strategy":"STUDY2/G05/OVR","block":"DEV","result":{"trades":15,"net":119.8,"pf":Infinity,"pass":false}}""",
            "kaputte zeile",
            """{"utc":"2026-12-24T00:15:00Z","strategy":"STUDY2/G08","block":"DEV","result":{"trades":70,"net":-146.6,"pf":0.986,"pass":true}}""",
        });
        var tick = Path.Combine(_base, "TickDB");
        Directory.CreateDirectory(tick);
        File.WriteAllText(Path.Combine(tick, "catalog.json"), """
        {"days":[{"tradingDay":"2021-01-04","contract":"MNQ.CONT","status":"COMPLETE_SINGLE_SOURCE","trades":10,"bytes":1},
                 {"tradingDay":"2021-12-24","contract":"MNQ.CONT","status":"PARTIAL","trades":3,"bytes":1},
                 {"tradingDay":"2022-01-03","contract":"MNQ.CONT","status":"COMPLETE","trades":7,"bytes":1}]}
        """);
        var research = Path.Combine(_base, "research");
        Directory.CreateDirectory(Path.Combine(research, "study2"));
        File.WriteAllText(Path.Combine(research, "study2", "study2_report_DEV.json"), """
        {"G01":{"C_RT_ticks":3.56,"horizons":{"RTH|1m":{"n":5,"median":17.0,"mean":25.05,"blocked":false},
          "RTH|10s":{"n":5,"median":7.0,"mean":10.58,"blocked":true},"NIGHT|60m":{"n":5,"median":52.0,"mean":78.37,"blocked":false}}},
         "G05":{"x":{"pf":Infinity}}}
        """);
        var svc = new GenesisResearchService(repo, new DataCenterService(tick, Path.Combine(tick, "_state")), research);
        var v = svc.Get(DateTimeOffset.UtcNow);

        v.RegisterEntries.Should().Be(3);                     // defekte Zeile übersprungen, Infinity toleriert
        v.Survivors.Should().Be(1);
        v.Studies.Select(s => s.Study).Should().Equal("PULSE", "STUDY2");
        var s2 = v.Studies.Single(s => s.Study == "STUDY2");
        s2.Variants.Should().Be(2);
        s2.BestStrategy.Should().Be("STUDY2/G05/OVR");
        s2.Experiments.Single(e => e.Strategy == "STUDY2/G05/OVR").Pf.Should().BeNull();
        s2.Protocol.Should().Be("STUDY2_PROTOKOLL.md");
        v.Coverage.CompleteDays.Should().Be(2);
        v.Coverage.Years.Select(y => (y.Year, y.Complete, y.Partial)).Should().Equal(("2021", 1, 1), ("2022", 1, 0));
        v.Cost!.CostRoundTurnTicks.Should().Be(3.56);
        v.Cost.Horizons.Select(h => h.Segment + "|" + h.Horizon).Should().Equal("NIGHT|60m", "RTH|10s", "RTH|1m");
        v.Cost.Horizons.Single(h => h.Horizon == "10s").Blocked.Should().BeTrue();
    }

    [Fact]
    public void Resolves_docs_for_suffixed_and_named_studies_but_never_patterns()
    {
        var repo = Path.Combine(_base, "repo2");
        var gen = Path.Combine(repo, "docs", "genesis");
        Directory.CreateDirectory(Path.Combine(gen, "register"));
        foreach (var f in new[] { "STUDY22_PROTOKOLL.md", "STUDY22_ERGEBNIS_DEV.md", "STUDY22B_PROTOKOLL.md", "STUDY22B_ERGEBNIS.md", "TRAIL1720_ERGEBNIS.md" })
            File.WriteAllText(Path.Combine(gen, f), "x");
        File.WriteAllLines(Path.Combine(gen, "register", "EXPERIMENT_LOG.jsonl"), new[]
        {
            """{"utc":"2026-12-25T03:05:35Z","strategy":"STUDY22/ORB","result":{"trades":1,"net":1,"pass":false}}""",
            """{"utc":"2026-12-25T03:10:09Z","strategy":"STUDY22B/ORB-BASIS","result":{"trades":1,"net":1,"pass":false}}""",
            """{"utc":"2026-12-25T04:30:00Z","strategy":"TRAIL1720/S17","result":{"trades":1,"net":1,"pass":false}}""",
            """{"utc":"2026-12-25T04:31:00Z","strategy":"STUDY2*/X","result":{"trades":1,"net":1,"pass":false}}""",
        });
        var tick = Path.Combine(_base, "TickDB2");
        Directory.CreateDirectory(tick);
        var v = new GenesisResearchService(repo, new DataCenterService(tick, Path.Combine(tick, "_state")), _base).Get(DateTimeOffset.UtcNow);

        var by = v.Studies.ToDictionary(s => s.Study);
        (by["STUDY22"].Protocol, by["STUDY22"].ResultDoc).Should().Be(("STUDY22_PROTOKOLL.md", "STUDY22_ERGEBNIS_DEV.md"));
        (by["STUDY22B"].Protocol, by["STUDY22B"].ResultDoc).Should().Be(("STUDY22B_PROTOKOLL.md", "STUDY22B_ERGEBNIS.md"));
        (by["TRAIL1720"].Protocol, by["TRAIL1720"].ResultDoc).Should().Be(((string?)null, "TRAIL1720_ERGEBNIS.md"));
        (by["STUDY2*"].Protocol, by["STUDY2*"].ResultDoc).Should().Be(((string?)null, (string?)null));   // kein Suchmuster
    }

    [Theory]
    [InlineData("S34-GRUENAUER-ES-FAILED-HIGH", "STUDY34")] [InlineData("S38-EVENT-LIBRARY", "STUDY38")]
    [InlineData("STUDY22B/ORB-BASIS", "STUDY22B")] [InlineData("ORACLE", "ORACLE")] [InlineData("SMT-X", "SMT-X")] [InlineData("S1G", "S1G")]
    public void Study_of_strategy_maps_short_study_names(string strategy, string study) => GenesisResearchService.StudyOf(strategy).Should().Be(study);

    [Fact]
    public void Short_study_names_find_protocol_and_result()
    {
        var repo = Path.Combine(_base, "repo_short");
        var gen = Path.Combine(repo, "docs", "genesis");
        Directory.CreateDirectory(Path.Combine(gen, "register"));
        foreach (var f in new[] { "STUDY38_PROTOKOLL.md", "STUDY38_ERGEBNIS_DEV.md" })
            File.WriteAllText(Path.Combine(gen, f), "x");
        File.WriteAllLines(Path.Combine(gen, "register", "EXPERIMENT_LOG.jsonl"), new[]
        {
            """{"utc":"2026-12-26T04:55:00Z","strategy":"S38-EVENT-LIBRARY","configId":"BURST|120|CONT","block":"DEV","result":{"trades":7291,"meanDayUsd":-5.1,"tDay":-1.2,"eligible":false,"selected":false}}""",
            """{"utc":"2026-12-26T04:55:01Z","strategy":"S38-EVENT-LIBRARY","configId":"LAG|1800|CONT","block":"DEV","result":{"trades":2123,"meanDayUsd":2.4,"tDay":0.28,"eligible":false,"selected":false}}""",
        });
        var tick = Path.Combine(_base, "TickDB_short");
        Directory.CreateDirectory(tick);
        var v = new GenesisResearchService(repo, new DataCenterService(tick, Path.Combine(tick, "_state")), _base).Get(DateTimeOffset.UtcNow);

        var s = v.Studies.Single();
        s.Study.Should().Be("STUDY38");
        s.Variants.Should().Be(2);
        (s.Protocol, s.ResultDoc).Should().Be(("STUDY38_PROTOKOLL.md", "STUDY38_ERGEBNIS_DEV.md"));
    }

    [Theory]
    [InlineData("10s", 10)] [InlineData("15m", 900)] [InlineData("1h", 3600)] [InlineData("x", 0)]
    public void Horizon_seconds(string h, int s) => GenesisResearchService.Seconds(h).Should().Be(s);

    [Fact]
    public void Best_net_counts_only_the_development_block_never_robustness_or_stress_years()
    {
        var repo = Path.Combine(_base, "repo_blocks");
        var reg = Path.Combine(repo, "docs", "genesis", "register");
        Directory.CreateDirectory(reg);
        File.WriteAllLines(Path.Combine(reg, "EXPERIMENT_LOG.jsonl"), new[]
        {
            """{"utc":"2026-12-25T04:44:08Z","strategy":"STUDY24/INTRADAY-MOMENTUM","configId":"WF","block":"DEV","result":{"trades":184,"net":932.58,"pf":1.168,"pass":false}}""",
            """{"utc":"2026-12-25T04:44:08Z","strategy":"STUDY24/INTRADAY-MOMENTUM","configId":"R12","block":"Y2019","result":{"net":-316.76,"pass":false}}""",
            """{"utc":"2026-12-25T04:44:08Z","strategy":"STUDY24/INTRADAY-MOMENTUM","configId":"R12","block":"Y2020","result":{"net":1056.34,"pass":false}}""",
            """{"utc":"2026-12-25T03:10:09Z","strategy":"STUDY22B/ORB-BASIS","configId":"B","block":"Y2019","result":{"trades":73,"net":485.76,"pass":false}}""",
        });
        var tick = Path.Combine(_base, "TickDB_blocks");
        Directory.CreateDirectory(tick);
        var v = new GenesisResearchService(repo, new DataCenterService(tick, Path.Combine(tick, "_state")), _base).Get(DateTimeOffset.UtcNow);

        v.Studies.Single(s => s.Study == "STUDY24").BestNet.Should().Be(932.58);   // nicht das Stressjahr 2020 (1.056,34)
        var b = v.Studies.Single(s => s.Study == "STUDY22B");
        b.BestNet.Should().BeNull();                                                // nur Prüfjahre -> kein „bestes Netto (DEV)“
        b.BestStrategy.Should().BeNull();
        b.Variants.Should().Be(1);
    }

    [Fact]
    public void Without_repo_root_register_is_empty_and_noted()
    {
        var v = new GenesisResearchService(null, new DataCenterService(Path.Combine(_base, "none"), Path.Combine(_base, "none_state")), _base).Get(DateTimeOffset.UtcNow);
        v.RegisterEntries.Should().Be(0);
        v.Note.Should().Contain("Repo-Wurzel");
    }
}
