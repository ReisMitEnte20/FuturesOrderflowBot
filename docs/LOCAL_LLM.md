# Lokale KI (Qwen 3.5) – `/api/llm`

Reiner Text-Assistent im API-Host (`TradingBot.DevDashboard`). Keine Tools/Function-Calls, keine Execution-/Order-/Broker-Referenz,
erzeugt keine Signale. Standardmäßig nur Loopback-Adressen (fail-closed).

## Lokalen Server starten (eine Variante wählen)

| Server | Start | `LocalLlm:BaseUrl` |
|---|---|---|
| Ollama | `ollama pull qwen3.5` · läuft als Dienst | `http://127.0.0.1:11434/v1` (Standard) |
| LM Studio | Modell laden → „Developer“ → Server starten | `http://127.0.0.1:1234/v1` |
| llama.cpp | `llama-server -m qwen3.5-….gguf --port 8080 --jinja` | `http://127.0.0.1:8080/v1` |
| vLLM | `vllm serve Qwen/Qwen3.5-… --port 8000` | `http://127.0.0.1:8000/v1` |

Modellname muss dem Server entsprechen (`ollama list` bzw. `GET /api/llm/status` → `availableModels`).

## Konfiguration (`appsettings.json`, Abschnitt `LocalLlm`, oder Umgebungsvariablen)

`Enabled` (true) · `BaseUrl` · `Model` (`qwen3.5`) · `AllowRemoteHost` (false; true erlaubt einen Rechner im LAN) ·
`TimeoutSeconds` (300) · `MaxTokens` (2048) · `Temperature` (0.6) · `EnableThinking` (null = Serverstandard) · `SystemPrompt`.
Beispiel: `set LocalLlm__Model=qwen3.5:27b`. Ein API-Schlüssel nur per `LocalLlm__ApiKey`, nie ins Repo.

## Endpunkte

- `GET /api/llm/status` – erreichbar?, verfügbare Modelle, ob das konfigurierte Modell vorhanden ist.
- `POST /api/llm/chat` – `{"messages":[{"role":"user","content":"…"}], "model"?, "temperature"?, "maxTokens"?, "think"?, "useDefaultSystemPrompt"?}`
  → `{success, content, reasoning, model, finishReason, promptTokens, completionTokens, elapsedMs, error}`.
  Qwen-Denktext (`<think>…</think>` bzw. `reasoning_content`) wird getrennt in `reasoning` geliefert. 400 bei ungültiger Anfrage, 502 wenn der Server fehlt.
- `POST /api/llm/chat/stream` – gleiche Anfrage, Antwort als Server-Sent Events: `data: {"content":"…"}` / `data: {"reasoning":"…"}`, Ende `data: [DONE]`, Fehler `data: {"error":"…"}`.

```bash
curl -s -XPOST http://localhost:5034/api/llm/chat -H "Content-Type: application/json" \
  -d "{\"messages\":[{\"role\":\"user\",\"content\":\"Erkläre kumulatives Delta.\"}],\"think\":false}"
```

Code: `src/TradingBot.DevDashboard/Services/Llm/`, Tests: `tests/TradingBot.Tests/DevDashboard/LocalLlmServiceTests.cs`.

## Chat im Dashboard

Die linke Spalte im React-Dashboard („KI-Chat · lokal“, `dashboard/src/components/layout/ChatRail.tsx`) nutzt `/api/llm/chat/stream`:
Statusampel (Server/Modell), gestreamte Antwort, aufklappbarer „Denkweg“, Abbrechen, Verlauf leeren, Schalter „Denkmodus“.
Der Verlauf liegt nur im Speicher des Browsers (nicht gespeichert). Logik ohne React: `dashboard/src/lib/llmApi.ts`, Tests `dashboard/tests/llm.test.mjs`.

## Research-Ergebnisse als Kontext

Das Backend hängt gewählte Research-Ergebnisse an den System-Prompt (`Services/Llm/LlmContextService.cs`, nur lesend, keine Ticks/Rohdaten).
Im Chat unten rechts „Kontext“ öffnen und Quellen anhaken (Standard: ALPHA-Studienergebnisse). Unter jeder Antwort steht, was tatsächlich mitging.

| Schlüssel | Quelle |
|---|---|
| `alpha-results` | `docs/alpha/EVALUATION_RESULTS.md` |
| `funded` | `docs/alpha/FUNDED_RESULTS.md` |
| `strategies` | `docs/alpha/STRATEGY_CATALOG.md` |
| `gaps` | `docs/alpha/RESEARCH_GAPS.md` |
| `alpha-studies` | Research Lab, Studienstatus live (lokaler Forschungsordner) |
| `handoff` | oberste zwei Abschnitte von `docs/HANDOFF_CURRENT_STATE.md` |
| `session-runs` | 15 neueste London+New-York-Läufe (`artifacts/sessions-runs`) |
| `mtf-runs` | 15 neueste MTF-/Paper-Läufe (`artifacts/mtf-runs`) |

- API: `GET /api/llm/context` (Quellen, Verfügbarkeit, ~Token), `GET /api/llm/context/preview?keys=a,b` (genauer Text), `context: ["alpha-results", …]` im Chat-Request.
- Grenzen: `LocalLlm:MaxContextCharsPerSource` (16.000) und `MaxContextChars` (40.000); was darüber liegt, wird gekürzt und so markiert.
- **Kontextfenster:** Ollama nutzt standardmäßig ein kleines Fenster und schneidet still ab. Für mehrere Quellen z. B. `OLLAMA_CONTEXT_LENGTH=16384` setzen. Ab ~6.000 Token warnt die Auswahl.
