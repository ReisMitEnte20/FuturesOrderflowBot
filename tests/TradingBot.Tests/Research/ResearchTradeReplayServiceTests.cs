using System.Text.Json.Nodes;
using FluentAssertions;
using TradingBot.DevDashboard.Services.Research;
using Xunit;

namespace TradingBot.Tests.Research;

public sealed class ResearchTradeReplayServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "trade_replay_test_" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private void Seed()
    {
        var s = Path.Combine(_dir, "STUDY24");
        Directory.CreateDirectory(s);
        File.WriteAllText(Path.Combine(s, "_index.json"),
            """{"study":"STUDY24","title":"Studie 24","count":1,"checkedOk":1,"createdUtc":"2026-12-25T07:00:00Z","note":"x","trades":[{"id":"2022-01-03_R12_SL400","checkOk":true}]}""");
        File.WriteAllText(Path.Combine(s, "2022-01-03_R12_SL400.json"), """{"id":"2022-01-03_R12_SL400","check":{"ok":true}}""");
        Directory.CreateDirectory(Path.Combine(_dir, "bad name"));                       // ungültiger Ordnername wird ignoriert
        File.WriteAllText(Path.Combine(_dir, "bad name", "_index.json"), "{}");
    }

    [Fact]
    public void Lists_only_valid_studies_with_header_and_serves_index_and_trade_read_only()
    {
        Seed();
        var svc = new ResearchTradeReplayService(null, _dir);
        var st = svc.Studies();
        st["configured"]!.GetValue<bool>().Should().BeTrue();
        var items = st["items"]!.AsArray();
        items.Should().HaveCount(1);
        items[0]!["study"]!.GetValue<string>().Should().Be("STUDY24");
        items[0]!["checkedOk"]!.GetValue<int>().Should().Be(1);
        items[0]!.AsObject().ContainsKey("trades").Should().BeFalse();                     // Kopfdaten ohne Trade-Liste

        JsonNode.Parse(svc.Index("STUDY24")!)!["count"]!.GetValue<int>().Should().Be(1);
        JsonNode.Parse(svc.Trade("STUDY24", "2022-01-03_R12_SL400")!)!["check"]!["ok"]!.GetValue<bool>().Should().BeTrue();
        svc.Trade("STUDY24", "2022-01-04_R12_SL400").Should().BeNull();
        svc.Index("STUDY23").Should().BeNull();
    }

    [Theory]
    [InlineData("STUDY24", "..\\..\\secret")]
    [InlineData("STUDY24", "../x")]
    [InlineData("STUDY24", "2022-01-03_R12/../../x")]
    [InlineData("../STUDY24", "2022-01-03_R12_SL400")]
    [InlineData("study24", "2022-01-03_R12_SL400")]
    public void Rejects_names_that_could_become_paths(string study, string id)
    {
        Seed();
        var svc = new ResearchTradeReplayService(null, _dir);
        var act = () => svc.Trade(study, id);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Without_export_folder_reports_not_configured()
    {
        var svc = new ResearchTradeReplayService(null, Path.Combine(_dir, "missing"));
        var st = svc.Studies();
        st["configured"]!.GetValue<bool>().Should().BeFalse();
        st["items"]!.AsArray().Should().BeEmpty();
    }
}
