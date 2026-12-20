namespace TradingBot.DevDashboard.Services.Llm;

/// <summary>
/// Einstellungen für die LOKALE KI (z. B. Qwen 3.5) – Abschnitt "LocalLlm" in appsettings.json oder per Umgebungsvariable
/// (LocalLlm__BaseUrl, LocalLlm__Model, ...). Angesprochen wird jeder OpenAI-kompatible Server
/// (Ollama, LM Studio, llama.cpp-Server, vLLM). Ein API-Schlüssel gehört NICHT ins Repo: nur per Umgebungsvariable
/// LocalLlm__ApiKey (die meisten lokalen Server brauchen keinen).
/// </summary>
public sealed class LocalLlmOptions
{
    public const string Section = "LocalLlm";

    /// <summary>Schaltet /api/llm ein. Aus = kein Netzwerkaufruf möglich.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Basis-URL inkl. "/v1". Ollama: http://127.0.0.1:11434/v1 · LM Studio: http://127.0.0.1:1234/v1 · llama.cpp: http://127.0.0.1:8080/v1</summary>
    public string BaseUrl { get; set; } = "http://127.0.0.1:11434/v1";

    /// <summary>Modellname wie ihn der Server meldet (Ollama: <c>ollama list</c>).</summary>
    public string Model { get; set; } = "qwen3.5";

    /// <summary>Optional; nur per Umgebungsvariable setzen.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Standard: nur Loopback (127.0.0.1/localhost/::1). true erlaubt einen Rechner im eigenen Netz.</summary>
    public bool AllowRemoteHost { get; set; }

    public int TimeoutSeconds { get; set; } = 300;
    public int MaxTokens { get; set; } = 2048;
    public double Temperature { get; set; } = 0.6;

    /// <summary>null = Serverstandard; true/false schaltet den Denkmodus von Qwen ein/aus (sofern der Server das unterstützt).</summary>
    public bool? EnableThinking { get; set; }

    /// <summary>Zusätzlich das Ollama-Feld "think" senden. Für Server, die unbekannte Felder ablehnen (z. B. NVIDIA), auf false setzen;
    /// der Denkmodus geht dann nur über chat_template_kwargs.</summary>
    public bool SendOllamaThinkField { get; set; } = true;

    public string SystemPrompt { get; set; } =
        "Du bist ein Research-Assistent für einen Futures-Orderflow-Research-Bot. Du gibst nur Analysen und Erklärungen, " +
        "keine Handelsanweisungen und keine Orders. Antworte knapp auf Deutsch. Wenn Daten fehlen, sag das, statt etwas zu erfinden.";

    /// <summary>Grenzen gegen Fehlbedienung.</summary>
    public int MaxMessages { get; set; } = 100;
    public int MaxInputChars { get; set; } = 200_000;

    /// <summary>Research-Kontext: Obergrenze je Quelle und insgesamt (Zeichen). Achtung: das Kontextfenster des lokalen Servers
    /// muss groß genug sein (Ollama: OLLAMA_CONTEXT_LENGTH bzw. num_ctx), sonst schneidet der Server still ab.</summary>
    public int MaxContextCharsPerSource { get; set; } = 16_000;
    public int MaxContextChars { get; set; } = 40_000;
}
