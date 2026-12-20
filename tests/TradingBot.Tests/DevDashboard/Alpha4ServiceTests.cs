using FluentAssertions;
using TradingBot.DevDashboard.Services.Alpha;
using Xunit;

namespace TradingBot.Tests.DevDashboard;

/// <summary>ALPHA IV (/api/alpha/alpha4/*): nur lesend; fehlende Dateien → wohlgeformte leere Antwort mit Hinweis; Paper-Filter und Seiten.</summary>
public sealed class Alpha4ServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fob-alpha4-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    [Fact]
    public void Missing_files_give_hint_not_exception()
    {
        var s = new AlphaLabService(Path.Combine(_root, "fehlt"), null);
        var r = s.Alpha4("summary");
        r.Exists.Should().BeFalse();
        r.Hint.Should().Contain("dashboard_export.py");
        var p = s.Alpha4Papers(new(null, null, null, null, null, null, 1, 50));
        p.Exists.Should().BeFalse();
        p.Rows.Should().BeEmpty();
    }

    [Fact]
    public void Invalid_json_says_invalid_not_missing()
    {
        var dir = Path.Combine(_root, "alpha4", "dashboard");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "papers.json"), "{\"rows\":[{\"id\":\"a\",\"venue\":NaN}]}");
        var p = new AlphaLabService(_root, null).Alpha4Papers(new(null, null, null, null, null, null, 1, 50));
        p.Exists.Should().BeFalse();
        p.Hint.Should().Contain("kein gültiges JSON").And.NotContain("fehlt");
    }

    [Fact]
    public void Unknown_section_is_rejected()
    {
        var s = new AlphaLabService(_root, null);
        var act = () => s.Alpha4("../../etc");
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Papers_filter_search_and_page()
    {
        var dir = Path.Combine(_root, "alpha4", "dashboard");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "summary.json"), "{\"papers_found\": 3}");
        File.WriteAllText(Path.Combine(dir, "papers.json"),
            "{\"levels\":{\"1\":3,\"3\":1},\"rows\":[" +
            "{\"id\":\"a\",\"title\":\"Intraday momentum in index futures\",\"authors\":[\"X\"],\"year\":2018,\"access\":3,\"reviewed\":true,\"family\":[\"momentum\"]}," +
            "{\"id\":\"b\",\"title\":\"Order flow imbalance\",\"authors\":[\"Y\"],\"year\":2014,\"access\":2,\"reviewed\":false,\"score\":0.9,\"family\":[\"microstructure\"]}," +
            "{\"id\":\"c\",\"title\":\"Turn of the month\",\"authors\":[\"Z\"],\"year\":null,\"access\":1,\"reviewed\":false,\"family\":[\"calendar\"]}]}");
        var s = new AlphaLabService(_root, null);

        s.Alpha4("summary").Data!["papers_found"]!.GetValue<int>().Should().Be(3);
        var all = s.Alpha4Papers(new(null, null, null, null, null, null, 1, 50));
        all.Total.Should().Be(3);
        all.Rows[0]["id"]!.GetValue<string>().Should().Be("a");          // reviewed first
        s.Alpha4Papers(new("momentum", null, null, null, null, null, 1, 50)).Total.Should().Be(1);
        s.Alpha4Papers(new(null, false, null, null, null, null, 1, 50)).Total.Should().Be(2);
        s.Alpha4Papers(new(null, null, "calendar", null, null, null, 1, 50)).Total.Should().Be(1);
        s.Alpha4Papers(new(null, null, null, 2, null, null, 1, 50)).Total.Should().Be(2);
        s.Alpha4Papers(new(null, null, null, null, 2015, null, 1, 50)).Total.Should().Be(1);
        var page2 = s.Alpha4Papers(new(null, null, null, null, null, null, 2, 10));
        page2.Rows.Should().BeEmpty();
        page2.PageSize.Should().Be(10);
    }
}
