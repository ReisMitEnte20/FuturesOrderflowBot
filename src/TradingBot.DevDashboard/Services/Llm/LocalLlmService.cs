using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TradingBot.DevDashboard.Services.Llm;

public sealed record LlmMessage(string Role, string Content);

public sealed record LlmChatRequest(
    IReadOnlyList<LlmMessage> Messages,
    string? Model = null,
    double? Temperature = null,
    int? MaxTokens = null,
    bool? Think = null,
    bool UseDefaultSystemPrompt = true,
    /// <summary>Schlüssel der Research-Kontextquellen (GET /api/llm/context), die das Backend als System-Kontext anhängt.</summary>
    IReadOnlyList<string>? Context = null);

public sealed record LlmChatResult(
    bool Success,
    string? Content,
    string? Reasoning,
    string? Model,
    string? FinishReason,
    int? PromptTokens,
    int? CompletionTokens,
    long ElapsedMs,
    string? Error);

public sealed record LlmStatus(
    bool Enabled,
    string BaseUrl,
    string Model,
    bool Reachable,
    bool ModelAvailable,
    IReadOnlyList<string> AvailableModels,
    string? Error);

/// <summary>Ein Streaming-Stück: Text oder Denktext (Qwen &lt;think&gt;).</summary>
public sealed record LlmStreamChunk(string? Content, string? Reasoning);

/// <summary>Fehler bei Konfiguration oder Anfrage (wird als 400 gemeldet).</summary>
public sealed class LlmRequestException(string message) : Exception(message);

/// <summary>
/// Schnittstelle zur LOKALEN KI (Qwen 3.5 o. Ä.) über die OpenAI-kompatible Chat-API (/v1/chat/completions, /v1/models).
/// Reiner Text-Assistent: keine Tools, keine Function-Calls, keine Referenz auf Execution/Orders/Broker.
/// Standardmäßig nur Loopback-Adressen erlaubt (fail-closed).
/// </summary>
public sealed class LocalLlmService
{
    private static readonly HashSet<string> AllowedRoles = new(StringComparer.Ordinal) { "system", "user", "assistant" };
    private static readonly Regex ThinkBlock = new(@"<think>(.*?)</think>", RegexOptions.Singleline | RegexOptions.Compiled);

    private readonly HttpClient _http;
    private readonly LocalLlmOptions _options;

    public LocalLlmService(HttpClient http, LocalLlmOptions options)
    {
        _http = http;
        _options = options;
        _http.Timeout = TimeSpan.FromSeconds(Math.Clamp(options.TimeoutSeconds, 5, 3600));
    }

    public LocalLlmOptions Options => _options;

    /// <summary>Prüft, ob die Basis-URL zulässig ist; null = ok, sonst Fehlertext.</summary>
    public static string? ValidateBaseUrl(string? baseUrl, bool allowRemoteHost)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return "LocalLlm:BaseUrl ist keine gültige http(s)-Adresse.";
        if (allowRemoteHost) return null;
        if (uri.IsLoopback) return null;
        if (IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip)) return null;
        return $"LocalLlm:BaseUrl '{uri.Host}' ist keine lokale Adresse. Nur 127.0.0.1/localhost erlaubt (oder LocalLlm:AllowRemoteHost=true).";
    }

    public async Task<LlmStatus> GetStatusAsync(CancellationToken ct)
    {
        var models = new List<string>();
        string? error = ValidateBaseUrl(_options.BaseUrl, _options.AllowRemoteHost);
        bool reachable = false;
        if (error is null)
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(5));
                using var req = NewRequest(HttpMethod.Get, "models");
                using var resp = await _http.SendAsync(req, cts.Token);
                reachable = true;
                if (resp.IsSuccessStatusCode)
                {
                    var json = JsonNode.Parse(await resp.Content.ReadAsStringAsync(cts.Token));
                    if (json?["data"] is JsonArray arr)
                        foreach (var m in arr)
                            if (m?["id"]?.GetValue<string>() is { Length: > 0 } id) models.Add(id);
                }
                else error = $"Server antwortet mit {(int)resp.StatusCode} auf /models.";
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                error = $"Lokale KI nicht erreichbar unter {_options.BaseUrl}: {ex.Message}";
            }
        }
        bool available = models.Any(m => ModelMatches(m, _options.Model));
        return new LlmStatus(_options.Enabled, _options.BaseUrl, _options.Model, reachable, available, models, error);
    }

    public async Task<LlmChatResult> ChatAsync(LlmChatRequest request, CancellationToken ct, string? contextText = null)
    {
        var body = BuildBody(request, stream: false, contextText);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            using var req = NewRequest(HttpMethod.Post, "chat/completions");
            req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            using var resp = await _http.SendAsync(req, ct);
            var text = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                return Fail($"Lokale KI antwortet mit {(int)resp.StatusCode}: {Truncate(text, 500)}", sw.ElapsedMilliseconds);

            var json = JsonNode.Parse(text);
            var choice = json?["choices"]?[0];
            var msg = choice?["message"];
            var (content, reasoning) = SplitThinking(
                msg?["content"]?.GetValue<string>(),
                msg?["reasoning_content"]?.GetValue<string>() ?? msg?["reasoning"]?.GetValue<string>());
            return new LlmChatResult(true, content, reasoning,
                json?["model"]?.GetValue<string>() ?? body["model"]!.GetValue<string>(),
                choice?["finish_reason"]?.GetValue<string>(),
                json?["usage"]?["prompt_tokens"]?.GetValue<int>(),
                json?["usage"]?["completion_tokens"]?.GetValue<int>(),
                sw.ElapsedMilliseconds, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException
                                       || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return Fail($"Lokale KI nicht erreichbar oder Antwort ungültig ({_options.BaseUrl}): {ex.Message}", sw.ElapsedMilliseconds);
        }
    }

    /// <summary>Streamt die Antwort (Server-Sent Events des Servers) als Text-/Denk-Stücke.</summary>
    public async IAsyncEnumerable<LlmStreamChunk> StreamAsync(LlmChatRequest request, [EnumeratorCancellation] CancellationToken ct, string? contextText = null)
    {
        var body = BuildBody(request, stream: true, contextText);
        using var req = NewRequest(HttpMethod.Post, "chat/completions");
        req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Lokale KI antwortet mit {(int)resp.StatusCode}: {Truncate(await resp.Content.ReadAsStringAsync(ct), 500)}");

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        bool inThink = false;
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var data = line[5..].Trim();
            if (data == "[DONE]") yield break;
            JsonNode? delta;
            try { delta = JsonNode.Parse(data)?["choices"]?[0]?["delta"]; }
            catch (JsonException) { continue; }
            if (delta is null) continue;

            var reasoning = delta["reasoning_content"]?.GetValue<string>() ?? delta["reasoning"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(reasoning)) yield return new LlmStreamChunk(null, reasoning);

            var content = delta["content"]?.GetValue<string>();
            if (string.IsNullOrEmpty(content)) continue;
            // <think>…</think> kann im Inhalt mitgestreamt werden (Qwen) – getrennt weiterreichen.
            foreach (var part in SplitStreamingThink(content, ref inThink))
                yield return part;
        }
    }

    public JsonObject BuildBody(LlmChatRequest request, bool stream, string? contextText = null)
    {
        var urlError = ValidateBaseUrl(_options.BaseUrl, _options.AllowRemoteHost);
        if (urlError is not null) throw new LlmRequestException(urlError);
        if (request.Messages is null || request.Messages.Count == 0) throw new LlmRequestException("messages darf nicht leer sein.");
        if (request.Messages.Count > _options.MaxMessages) throw new LlmRequestException($"Zu viele Nachrichten (max. {_options.MaxMessages}).");
        long chars = 0;
        var messages = new JsonArray();
        bool hasSystem = request.Messages.Any(m => m.Role == "system");
        // Standard-Systemprompt und Research-Kontext (vom Backend gebaut) als EINE System-Nachricht vorne.
        var system = new List<string>();
        if (request.UseDefaultSystemPrompt && !hasSystem && !string.IsNullOrWhiteSpace(_options.SystemPrompt)) system.Add(_options.SystemPrompt.Trim());
        if (!string.IsNullOrWhiteSpace(contextText)) system.Add(contextText.Trim());
        if (system.Count > 0)
            messages.Add(new JsonObject { ["role"] = "system", ["content"] = string.Join("\n\n", system) });
        foreach (var m in request.Messages)
        {
            if (m is null || !AllowedRoles.Contains(m.Role ?? ""))
                throw new LlmRequestException("Erlaubte Rollen: system, user, assistant.");
            chars += m.Content?.Length ?? 0;
            messages.Add(new JsonObject { ["role"] = m.Role, ["content"] = m.Content ?? "" });
        }
        if (chars > _options.MaxInputChars) throw new LlmRequestException($"Eingabe zu lang (max. {_options.MaxInputChars} Zeichen).");

        var body = new JsonObject
        {
            ["model"] = string.IsNullOrWhiteSpace(request.Model) ? _options.Model : request.Model,
            ["messages"] = messages,
            ["temperature"] = Math.Clamp(request.Temperature ?? _options.Temperature, 0, 2),
            ["max_tokens"] = Math.Clamp(request.MaxTokens ?? _options.MaxTokens, 1, 32_768),
            ["stream"] = stream,
        };
        var think = request.Think ?? _options.EnableThinking;
        if (think is bool t)
        {
            // vLLM/llama.cpp/LM Studio: chat_template_kwargs; Ollama: think. Unbekannte Felder ignorieren die Server.
            body["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = t };
            // Nur Ollama kennt "think"; manche gehostete Server (z. B. NVIDIA) lehnen unbekannte Felder mit 422 ab.
            if (_options.SendOllamaThinkField) body["think"] = t;
        }
        return body;
    }

    public static (string? Content, string? Reasoning) SplitThinking(string? content, string? reasoning)
    {
        if (content is null) return (null, reasoning);
        var thoughts = new List<string>();
        if (!string.IsNullOrWhiteSpace(reasoning)) thoughts.Add(reasoning.Trim());
        var cleaned = ThinkBlock.Replace(content, m => { thoughts.Add(m.Groups[1].Value.Trim()); return ""; });
        // Manche Templates liefern nur das schließende </think> (öffnendes Tag steckt im Prompt).
        int close = cleaned.IndexOf("</think>", StringComparison.Ordinal);
        if (close >= 0) { thoughts.Add(cleaned[..close].Trim()); cleaned = cleaned[(close + 8)..]; }
        thoughts.RemoveAll(string.IsNullOrWhiteSpace);
        return (cleaned.Trim(), thoughts.Count > 0 ? string.Join("\n\n", thoughts) : null);
    }

    private static IEnumerable<LlmStreamChunk> SplitStreamingThink(string content, ref bool inThink)
    {
        var parts = new List<LlmStreamChunk>();
        var rest = content;
        while (rest.Length > 0)
        {
            var tag = inThink ? "</think>" : "<think>";
            int i = rest.IndexOf(tag, StringComparison.Ordinal);
            var piece = i < 0 ? rest : rest[..i];
            if (piece.Length > 0) parts.Add(inThink ? new LlmStreamChunk(null, piece) : new LlmStreamChunk(piece, null));
            if (i < 0) break;
            inThink = !inThink;
            rest = rest[(i + tag.Length)..];
        }
        return parts;
    }

    private HttpRequestMessage NewRequest(HttpMethod method, string path)
    {
        var req = new HttpRequestMessage(method, _options.BaseUrl.TrimEnd('/') + "/" + path);
        if (!string.IsNullOrWhiteSpace(_options.ApiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
        return req;
    }

    private static bool ModelMatches(string served, string configured) =>
        string.Equals(served, configured, StringComparison.OrdinalIgnoreCase)
        || served.StartsWith(configured + ":", StringComparison.OrdinalIgnoreCase); // Ollama: "qwen3.5" ≙ "qwen3.5:latest"

    private LlmChatResult Fail(string error, long ms) => new(false, null, null, _options.Model, null, null, null, ms, error);

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}
