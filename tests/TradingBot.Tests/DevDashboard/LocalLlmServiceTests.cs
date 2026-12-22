using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using TradingBot.DevDashboard.Services.Llm;

namespace TradingBot.Tests.DevDashboard;

public class LocalLlmServiceTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, string?, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Req, string? Body)> Calls { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            Calls.Add((request, body));
            return respond(request, body);
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static (LocalLlmService Svc, FakeHandler Handler) Create(Func<HttpRequestMessage, string?, HttpResponseMessage> respond, LocalLlmOptions? o = null)
    {
        var h = new FakeHandler(respond);
        return (new LocalLlmService(new HttpClient(h), o ?? new LocalLlmOptions()), h);
    }

    private static LlmChatRequest Ask(string text, bool? think = null) => new(new[] { new LlmMessage("user", text) }, Think: think);

    [Theory]
    [InlineData("http://127.0.0.1:11434/v1", false, true)]
    [InlineData("http://localhost:1234/v1", false, true)]
    [InlineData("http://[::1]:8080/v1", false, true)]
    [InlineData("http://192.168.1.50:11434/v1", false, false)]
    [InlineData("https://api.example.com/v1", false, false)]
    [InlineData("http://192.168.1.50:11434/v1", true, true)]
    [InlineData("ftp://127.0.0.1/v1", false, false)]
    [InlineData("kein-url", false, false)]
    public void BaseUrl_is_loopback_only_by_default(string url, bool allowRemote, bool ok) =>
        (LocalLlmService.ValidateBaseUrl(url, allowRemote) is null).Should().Be(ok);

    [Fact]
    public async Task Remote_host_is_refused_without_any_network_call()
    {
        var (svc, h) = Create((_, _) => Json("{}"), new LocalLlmOptions { BaseUrl = "http://10.0.0.5:11434/v1" });
        var act = () => svc.ChatAsync(Ask("hi"), CancellationToken.None);
        await act.Should().ThrowAsync<LlmRequestException>();
        h.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Chat_sends_openai_body_with_system_prompt_and_splits_think_block()
    {
        var (svc, h) = Create((_, _) => Json("""
            {"model":"qwen3.5","choices":[{"message":{"role":"assistant","content":"<think>überlege</think>\n\nAntwort"},"finish_reason":"stop"}],
             "usage":{"prompt_tokens":12,"completion_tokens":5}}
            """));
        var r = await svc.ChatAsync(Ask("Was ist Delta?", think: false), CancellationToken.None);

        r.Success.Should().BeTrue();
        r.Content.Should().Be("Antwort");
        r.Reasoning.Should().Be("überlege");
        r.PromptTokens.Should().Be(12);
        r.FinishReason.Should().Be("stop");

        var (req, body) = h.Calls.Single();
        req.RequestUri!.ToString().Should().Be("http://127.0.0.1:11434/v1/chat/completions");
        var json = JsonNode.Parse(body!)!;
        json["model"]!.GetValue<string>().Should().Be("qwen3.5");
        json["stream"]!.GetValue<bool>().Should().BeFalse();
        json["messages"]![0]!["role"]!.GetValue<string>().Should().Be("system");
        json["messages"]![1]!["content"]!.GetValue<string>().Should().Be("Was ist Delta?");
        json["chat_template_kwargs"]!["enable_thinking"]!.GetValue<bool>().Should().BeFalse();
        json.AsObject().ContainsKey("tools").Should().BeFalse();
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Ollama_think_field_is_optional_but_chat_template_kwargs_stays(bool sendThink, bool expectThink)
    {
        var svc = new LocalLlmService(new HttpClient(), new LocalLlmOptions { SendOllamaThinkField = sendThink });
        var body = svc.BuildBody(Ask("hi", think: false), stream: false);
        body.ContainsKey("think").Should().Be(expectThink);
        body["chat_template_kwargs"]!["enable_thinking"]!.GetValue<bool>().Should().BeFalse();
    }

    [Fact]
    public async Task Chat_reports_server_error_as_failure()
    {
        var (svc, _) = Create((_, _) => Json("""{"error":"model not found"}""", HttpStatusCode.NotFound));
        var r = await svc.ChatAsync(Ask("hi"), CancellationToken.None);
        r.Success.Should().BeFalse();
        r.Error.Should().Contain("404").And.Contain("model not found");
    }

    [Fact]
    public async Task Chat_reports_unreachable_server()
    {
        var (svc, _) = Create((_, _) => throw new HttpRequestException("Connection refused"));
        var r = await svc.ChatAsync(Ask("hi"), CancellationToken.None);
        r.Success.Should().BeFalse();
        r.Error.Should().Contain("Connection refused");
    }

    [Theory]
    [InlineData("tool")]
    [InlineData("")]
    public async Task Invalid_roles_are_rejected(string role)
    {
        var (svc, h) = Create((_, _) => Json("{}"));
        var act = () => svc.ChatAsync(new LlmChatRequest(new[] { new LlmMessage(role, "x") }), CancellationToken.None);
        await act.Should().ThrowAsync<LlmRequestException>();
        h.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Status_lists_models_and_matches_ollama_tag()
    {
        var (svc, _) = Create((req, _) => req.RequestUri!.AbsolutePath.EndsWith("/models")
            ? Json("""{"data":[{"id":"qwen3.5:latest"},{"id":"llama3:8b"}]}""") : Json("{}", HttpStatusCode.NotFound));
        var s = await svc.GetStatusAsync(CancellationToken.None);
        s.Reachable.Should().BeTrue();
        s.ModelAvailable.Should().BeTrue();
        s.AvailableModels.Should().Equal("qwen3.5:latest", "llama3:8b");
    }

    [Fact]
    public async Task Stream_separates_reasoning_and_content()
    {
        const string sse =
            "data: {\"choices\":[{\"delta\":{\"content\":\"<think>a\"}}]}\n\n" +
            "data: {\"choices\":[{\"delta\":{\"content\":\"b</think>Hal\"}}]}\n\n" +
            "data: {\"choices\":[{\"delta\":{\"reasoning_content\":\"r\"}}]}\n\n" +
            "data: {\"choices\":[{\"delta\":{\"content\":\"lo\"}}]}\n\n" +
            "data: [DONE]\n\n";
        var (svc, h) = Create((_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(sse, Encoding.UTF8, "text/event-stream") });

        var chunks = new List<LlmStreamChunk>();
        await foreach (var c in svc.StreamAsync(Ask("hi"), CancellationToken.None)) chunks.Add(c);

        string.Concat(chunks.Select(c => c.Content)).Should().Be("Hallo");
        string.Concat(chunks.Select(c => c.Reasoning)).Should().Be("abr");
        JsonNode.Parse(h.Calls.Single().Body!)!["stream"]!.GetValue<bool>().Should().BeTrue();
    }

    [Theory]
    [InlineData("nur Text", null, "nur Text", null)]
    [InlineData("Gedanke</think>Antwort", null, "Antwort", "Gedanke")]
    [InlineData("Antwort", "Server-Denktext", "Antwort", "Server-Denktext")]
    public void SplitThinking_handles_variants(string content, string? reasoning, string expContent, string? expReasoning)
    {
        var (c, r) = LocalLlmService.SplitThinking(content, reasoning);
        c.Should().Be(expContent);
        r.Should().Be(expReasoning);
    }
}
