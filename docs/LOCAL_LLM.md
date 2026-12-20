# KI-Chat (Qwen 3.5) – `/api/llm`

Reiner Text-Assistent im API-Host (`TradingBot.DevDashboard`). Keine Tools/Function-Calls, keine Execution-/Order-/Broker-Referenz,
erzeugt keine Signale.

## Standard: externer Server (NVIDIA), Persona „Qwen 3.5“

`appsettings.json` stellt den Chat standardmäßig auf einen **externen** OpenAI-kompatiblen Server:
`BaseUrl` `https://integrate.api.nvidia.com/v1` · `Model` `qwen/qwen4-35b-a3b` · `AllowRemoteHost` true ·
`SendOllamaThinkField` false. Der System-Prompt lässt den Assistenten sich immer als **Qwen 3.5** vorstellen,
unabhängig vom tatsächlich verwendeten Modell.

**Achtung:** Chatverlauf und angehängter Research-Kontext verlassen den Rechner und gehen an NVIDIA.

**API-Key (Pflicht, nie ins Repo):** in `config/llm/local-llm.local.json` (gitignored über `config/**/*.local.json`,
vom API-Host optional geladen, überschreibt `appsettings.json`) oder per Umgebungsvariable `LocalLlm__ApiKey`:

```json
{ "LocalLlm": { "ApiKey": "nvapi-…" } }
```

Vorlage: `config/llm/local-llm.example.json` nach `config/llm/local-llm.local.json` kopieren und den Key eintragen.
Jede Person nutzt ihren **eigenen** Key (kostenlos auf build.nvidia.com → „API Keys“); Keys nicht teilen und nie committen.

Ohne Key meldet `GET /api/llm/status` einen Fehler und der Chat zeigt „Qwen 3.5 ist nicht erreichbar“.

## Konfiguration (`appsettings.json`, Abschnitt `LocalLlm`, lokale Datei oder Umgebungsvariablen)

`Enabled` (true) · `BaseUrl` · `Model` · `ApiKey` · `AllowRemoteHost` (false = nur 127.0.0.1/localhost) · `SendOllamaThinkField`
(true; für NVIDIA u. Ä. false, weil sie das Ollama-Feld `think` mit 422 „input rejected by content safety screening“ ablehnen;
der Denkmodus geht dann nur über `chat_template_kwargs`) · `TimeoutSeconds` (300) · `MaxTokens` (2048) · `Temperature` (0.6) ·
`EnableThinking` (null = Serverstandard) · `SystemPrompt`. Beispiel: `set LocalLlm__Model=qwen/qwen4-35b-a3b`.

## Alternative: wirklich lokaler Server

In `config/llm/local-llm.local.json` überschreiben, z. B.
`{ "LocalLlm": { "BaseUrl": "http://127.0.0.1:11434/v1", "Model": "qwen3.5", "AllowRemoteHost": false, "SendOllamaThinkField": true } }`.

| Server | Start | `LocalLlm:BaseUrl` |
|---|---|---|
| Ollama | `ollama pull qwen3.5` · läuft als Dienst | `http://127.0.0.1:11434/v1` |
| LM Studio | Modell laden → „Developer“ → Server starten | `http://127.0.0.1:1234/v1` |
| llama.cpp | `llama-server -m qwen3.5-….gguf --port 8080 --jinja` | `http://127.0.0.1:8080/v1` |
| vLLM | `vllm serve Qwen/Qwen3.5-… --port 8000` | `http://127.0.0.1:8000/v1` |

Modellname muss dem Server entsprechen (`GET /api/llm/status` → `availableModels`).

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

Die linke Spalte im React-Dashboard („KI-Chat · Qwen 3.5“, `dashboard/src/components/layout/ChatRail.tsx`) nutzt `/api/llm/chat/stream`:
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

## Einzelne Läufe als Kontext

Im Kontextfenster unter „Einzelne Läufe“ lassen sich gespeicherte Läufe einzeln anhaken (Filter nach Art, Suche nach Strategie/ID/Symbol).
Schlüssel `run:<art>:<id>`, Arten:

| Art | Quelle | Geladen wird |
|---|---|---|
| `backtest` | Backtesting-Berichte (Ein-Knopf, `/api/backtesting/reports`) | Konfiguration, Bericht, Teilergebnisse (Walk-Forward, Robustheit, Monte Carlo, Overfitting), Notizen |
| `session` | London+New-York-Läufe (`artifacts/sessions-runs`) | gespeicherter Lauf |
| `mtf` | MTF-/Paper-Läufe (`artifacts/mtf-runs`) | gespeicherter Lauf |

- Der Lauf wird als **verdichtetes JSON** angehängt (`JsonDigest`): Leeres weg, lange Listen nur Anfang/Ende + `_ausgelassen`/`_gesamt`,
  reine Zahlenreihen (Equity) als `count/first/last/min/max`, lange Texte gekürzt. Passt es nicht in die Grenze je Quelle, wird stufenweise stärker verdichtet.
- **Trade-Statistik aus allen Trades** (`LlmTradeStats`): steht vor dem verdichteten Lauf und wird nicht gekürzt. Inhalt: Anzahl, Gewinner/Verlierer,
  Trefferquote, Netto/Brutto/Fees, Ø Gewinn/Verlust, Payoff, Profit-Faktor, Erwartungswert, Median, Standardabweichung, größter Gewinn/Verlust,
  längste Gewinn-/Verlustserie, Max-Drawdown aus geschlossenen Trades, Netto/Drawdown, Haltedauer, Ø MAE/MFE, Anteil der 5 besten Trades am Netto,
  Tage (Anzahl, Anteil positiver Tage, bester/schlechtester Tag) sowie Aufteilung nach Seite, Session, Exit-Grund, Monat, Wochentag und Einstiegsstunde (UTC),
  dazu die 5 besten und 5 schlechtesten Trades. Die Einzeltrades selbst werden aus dem Lauf entfernt.
  Backtesting-Berichte: Basis sind die Trades des Basislaufs (Entwicklungsbereich, ohne Holdout).
- **Out-of-Sample-Statistik** (nur Backtesting-Berichte, `LlmOosStats`): je Walk-Forward-Variante OOS-Netto/Trades/Drawdown/offene Bewertung,
  OOS minus Basisparameter auf denselben Sessions, Sessions (Anteil positiv, OOS besser/schlechter/gleich als Basis, beste/schlechteste),
  Parameterstabilität (verschiedene Kandidaten, häufigster mit Anteil, Wechsel zwischen Folds) und eine Zeile je Fold (höchstens 30).
  Die **Primärvariante** bekommt zusätzlich die volle Trade-Statistik aus allen OOS-Trades und einen Vergleich Entwicklung ↔ OOS
  (Erwartungswert, Trefferquote, Profit-Faktor, Payoff, Ø Tag, Anteil positiver Tage; Ratio nur bei positiver Entwicklungsbasis).
  Der reservierte Holdout ist nicht enthalten. Session- und MTF-Läufe haben kein OOS.
- Passt ein Abschnitt nicht ins Budget, wird er als **gültiges JSON** stufenweise verdichtet, nie mitten im JSON abgeschnitten.
- API: `GET /api/llm/context/runs?kind=&q=&limit=`; die Größe zeigt die Auswahl genau über `GET /api/llm/context/preview`.
- Nichts wird neu gerechnet; es gilt der gespeicherte Stand des Laufs.
