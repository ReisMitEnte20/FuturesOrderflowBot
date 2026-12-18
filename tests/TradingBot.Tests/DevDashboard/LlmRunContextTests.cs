using System.Text.Json.Nodes;
using FluentAssertions;
using TradingBot.DevDashboard.Services.Llm;

namespace TradingBot.Tests.DevDashboard;

public class LlmRunContextTests
{
    private sealed record Trade(int Index, string Side, decimal Net);
    private sealed record Run(string RunId, string Strategy, decimal NetPnL, IReadOnlyList<Trade> Trades, IReadOnlyList<double> Equity, string? Empty = null);

    private static Run MakeRun(string id, int trades) => new(id, "B/R0", 1234.5m,
        Enumerable.Range(1, trades).Select(i => new Trade(i, i % 2 == 0 ? "Long" : "Short", i)).ToList(),
        Enumerable.Range(0, 200).Select(i => (double)i).ToList());

    private static LlmContextService Svc(int perSource = 16_000, Func<string, object?>? load = null) => new(
        Array.Empty<LlmContextSource>(), perSource, 40_000, new[]
        {
            new LlmRunProvider("backtest", "Backtesting-Bericht",
                _ => Task.FromResult<IEnumerable<(string, string, string?, string?)>>(new[]
                {
                    ("bt-1", "B/R0 · MNQ", (string?)"2026-12-01T10:00:00Z", (string?)"Completed · Net 100"),
                    ("bt-2", "V1 · MNQ", (string?)"2026-12-05T10:00:00Z", (string?)"Completed · Net 200"),
                }),
                (id, _) =>
                {
                    var run = load?.Invoke(id) ?? (id == "bt-1" ? MakeRun(id, 50) : null);
                    return Task.FromResult(run is null ? null : new LlmRunData(run));
                }),
            new LlmRunProvider("session", "London+New-York-Lauf",
                _ => throw new IOException("Ordner gesperrt"),
                (_, _) => Task.FromResult<LlmRunData?>(null)),
        });

    [Fact]
    public async Task ListRuns_newest_first_with_keys_filter_and_broken_kind_skipped()
    {
        var all = await Svc().ListRunsAsync(null, null, 50, CancellationToken.None);
        all.Select(r => r.Key).Should().Equal("run:backtest:bt-2", "run:backtest:bt-1");

        (await Svc().ListRunsAsync(null, "b/r0", 50, CancellationToken.None)).Single().Id.Should().Be("bt-1");
        (await Svc().ListRunsAsync("session", null, 50, CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public async Task Build_includes_selected_run_as_digested_json()
    {
        var b = await Svc().BuildAsync(new[] { "run:backtest:bt-1" });
        b.Used.Should().Equal("run:backtest:bt-1");
        b.Text.Should().Contain("### Backtesting-Bericht bt-1");
        var json = JsonNode.Parse(b.Text![b.Text.IndexOf("{\"runId\"", StringComparison.Ordinal)..].Trim())!;
        json["netPnL"]!.GetValue<decimal>().Should().Be(1234.5m);
        json["equity"]!["count"]!.GetValue<int>().Should().Be(200);
        json["equity"]!["last"]!.GetValue<double>().Should().Be(199);
        var trades = json["trades"]!.AsArray();
        trades.Should().HaveCountLessThan(15);
        trades.Any(t => t?["_gesamt"]?.GetValue<int>() == 50).Should().BeTrue();
        json.AsObject().ContainsKey("empty").Should().BeFalse();
    }

    [Theory]
    [InlineData("run:backtest:gibtsnicht")]
    [InlineData("run:unbekannt:x")]
    [InlineData("run:kaputt")]
    public async Task Unknown_or_unloadable_runs_are_reported_missing(string key)
    {
        var b = await Svc().BuildAsync(new[] { key });
        b.Missing.Should().Equal(key);
        b.Text.Should().BeNull();
    }

    [Fact]
    public async Task Run_loader_exception_does_not_break_the_chat()
    {
        var b = await Svc(load: _ => throw new InvalidDataException("kaputt")).BuildAsync(new[] { "run:backtest:bt-1" });
        b.Missing.Should().Equal("run:backtest:bt-1");
    }

    [Fact]
    public async Task Big_run_is_compacted_to_fit_the_per_source_limit()
    {
        var b = await Svc(perSource: 2_000, load: id => MakeRun(id, 5_000)).BuildAsync(new[] { "run:backtest:bt-1" });
        b.Used.Should().Equal("run:backtest:bt-1");
        b.Text.Should().Contain("\"_gesamt\":5000");
        b.Chars.Should().BeLessThan(2_800);
    }

    [Fact]
    public void Fit_gets_stricter_and_flags_truncation_when_the_limit_is_tight()
    {
        var node = System.Text.Json.JsonSerializer.SerializeToNode(MakeRun("x", 5_000))!;
        var (loose, looseCut) = JsonDigest.Fit(node, 100_000);
        looseCut.Should().BeFalse();
        var (tight, tightCut) = JsonDigest.Fit(node, 300);
        tightCut.Should().BeTrue();
        tight.Length.Should().BeLessThanOrEqualTo(300);
        tight.Length.Should().BeLessThan(loose.Length);
    }

    [Theory]
    [InlineData(5_000)]
    [InlineData(800)]
    [InlineData(120)]
    [InlineData(10)]
    public void Fit_always_returns_valid_json_within_the_limit(int limit)
    {
        var node = System.Text.Json.JsonSerializer.SerializeToNode(MakeRun("x", 5_000))!;
        var (text, _) = JsonDigest.Fit(node, limit);
        text.Length.Should().BeLessThanOrEqualTo(limit);
        var act = () => JsonNode.Parse(text);
        act.Should().NotThrow();
    }

    [Fact]
    public void Digest_keeps_short_lists_and_values_and_cuts_long_strings()
    {
        var node = JsonNode.Parse("""{"a":[1,2,3],"s":"xxxxxxxxxx","n":null,"o":{},"deep":{"x":{"y":{"z":1}}}}""");
        var d = JsonDigest.Digest(node, 10, 2, 4)!.AsObject();
        d["a"]!.AsArray().Select(x => x!.GetValue<int>()).Should().Equal(1, 2, 3);
        d["s"]!.GetValue<string>().Should().Be("xxxx…");
        d.ContainsKey("n").Should().BeFalse();
        d.ContainsKey("o").Should().BeFalse();
        d["deep"]!["x"]!.GetValue<string>().Should().Be("{…}");
    }
}
