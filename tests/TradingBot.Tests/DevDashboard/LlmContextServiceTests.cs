using System.Text.Json.Nodes;
using FluentAssertions;
using TradingBot.DevDashboard.Services.Llm;

namespace TradingBot.Tests.DevDashboard;

public class LlmContextServiceTests
{
    private static LlmContextService Svc(int perSource = 16_000, int total = 40_000) => new(new[]
    {
        new LlmContextSource("a", "Quelle A", "erste", () => "Inhalt A: PF 1,86"),
        new LlmContextSource("b", "Quelle B", "zweite", () => new string('x', 5_000)),
        new LlmContextSource("leer", "Leer", "nichts da", () => null),
        new LlmContextSource("kaputt", "Kaputt", "wirft", () => throw new IOException("gesperrt")),
    }, perSource, total);

    [Fact]
    public void List_reports_availability_size_and_errors_without_throwing()
    {
        var l = Svc().List().ToDictionary(x => x.Key);
        l["a"].Available.Should().BeTrue();
        l["a"].Chars.Should().Be("Inhalt A: PF 1,86".Length);
        l["leer"].Available.Should().BeFalse();
        l["kaputt"].Available.Should().BeFalse();
        l["kaputt"].Note.Should().Contain("gesperrt");
    }

    [Fact]
    public async Task Build_uses_selected_sources_in_offered_order_and_reports_missing()
    {
        var b = await Svc().BuildAsync(new[] { "b", "A", "leer", "kaputt", "gibtsnicht" });
        b.Used.Should().Equal("a", "b");
        b.Missing.Should().BeEquivalentTo(new[] { "leer", "kaputt", "gibtsnicht" });
        b.Text.Should().Contain("### Quelle A\nInhalt A: PF 1,86");
        b.Text!.IndexOf("Quelle A", StringComparison.Ordinal).Should().BeLessThan(b.Text.IndexOf("Quelle B", StringComparison.Ordinal));
        b.Text.Should().Contain("Kein Ergebnis ist eine Handelsfreigabe");
    }

    [Fact]
    public async Task Build_without_keys_gives_no_context()
    {
        (await Svc().BuildAsync(null)).Text.Should().BeNull();
        (await Svc().BuildAsync(Array.Empty<string>())).Text.Should().BeNull();
    }

    [Fact]
    public async Task Build_truncates_per_source_and_total()
    {
        var perSource = await Svc(perSource: 1_000).BuildAsync(new[] { "b" });
        perSource.Truncated.Should().Equal("b");
        perSource.Text.Should().Contain("[… gekürzt]");

        var total = await Svc(perSource: 1_000, total: 1_000).BuildAsync(new[] { "a", "b" });
        total.Used.Should().Contain("a");
        total.Truncated.Should().Contain("b");
        total.Chars.Should().BeLessThan(1_500);
    }

    [Fact]
    public void Top_section_reads_only_until_requested_heading()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "h.md"), "# Titel\n## Neu\nneu\n## Alt\nalt\n");
            var text = LlmContextService.RepoFileTopSection(dir.FullName, "h.md")()!;
            text.Should().Contain("neu").And.NotContain("alt");
            LlmContextService.RepoFile(dir.FullName, "fehlt.md")().Should().BeNull();
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Context_is_merged_into_one_system_message_after_default_prompt()
    {
        var svc = new LocalLlmService(new HttpClient(), new LocalLlmOptions { SystemPrompt = "SYS" });
        var body = svc.BuildBody(new LlmChatRequest(new[] { new LlmMessage("user", "Frage") }), false, "KONTEXT");
        var msgs = body["messages"]!.AsArray();
        msgs.Count.Should().Be(2);
        msgs[0]!["role"]!.GetValue<string>().Should().Be("system");
        msgs[0]!["content"]!.GetValue<string>().Should().Be("SYS\n\nKONTEXT");

        var own = svc.BuildBody(new LlmChatRequest(new[] { new LlmMessage("system", "eigen"), new LlmMessage("user", "x") }), false, "KONTEXT");
        own["messages"]!.AsArray().Select(m => m!["content"]!.GetValue<string>()).Should().Equal("KONTEXT", "eigen", "x");
    }
}
