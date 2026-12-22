# Command Center – gemeinsame Kommandozentrale (read-only)

Stand 22.12.2026 · Branch `feature/pulse-command-center`.

Die Kommandozentrale zeigt vier Strategien nebeneinander. Jede ist **getrennt beobachtbar**, und jede Zahl trägt ihre Quelle.
Das Dashboard sendet **keine Orders**: Es hat keine Order-Endpunkte und keine Buy-, Sell- oder Flatten-Knöpfe. Scharf geschaltet wird
ausschließlich bewusst in ATAS (Simulator).

| Id | Strategie | Modus | Datenquelle der Anzeige |
|---|---|---|---|
| `br0` | B/R0 – NY-POC + Opening Pullback (Referenz) | `atas-sim` | Adapter-`status.json` (`%APPDATA%\FOB\atas-demo`), Tages-Trace, Journal-Trades |
| `pulse-r5-guard-125` | PULSE R5 Guard 125 (Codex, technisch korrigiert 1.1.0) | `atas-sim` | Adapter-`status.json` bzw. `run-*.json` (`%APPDATA%\FOB\pulse-guard`), Beobachtungsjournal, Kontojournal; zusätzlich **Backend-Shadow** |
| `p1-short-shadow` | P1 Short Only (eingefrorener Shadow) | `shadow` | OrderflowV2-Shadow-Diagnose (Forward-Register, nur lesend) |
| `pulse24` | PULSE 24 (Claude, Research) | `research` | Registry-Eintrag; Tranche 1 ohne Edge → deaktiviert |

Die Registry liegt unter `config/strategies/command-center.json`. Sie enthält nur Beschreibung und Logiktexte; die Texte müssen zum Code
passen, die Quellen stehen je Eintrag. Sie ist **keine** Handelsfreigabe und enthält keine Handelsparameter.

## Gemeinsame Marktdaten (MarketHub)

`src/TradingBot.DevDashboard/Services/CommandCenter/MarketHub.cs` ist **ein** Leser für die Recorder-Ticks (`D:\FOB-Ticks`, Root über
`TickRoot`). Alle Strategien und der Chart nutzen ihn, statt dieselben Ticks mehrfach zu lesen.

- **Start:** Zuerst wird die zusammengeführte Tagesdatei `<Kontrakt>/<Tag>.jsonl.gz` gelesen, danach die wachsenden Teile
  `parts/<Tag>/live-*.jsonl` inkrementell (Offset je Datei, halbe Zeilen warten).
- **Kontrakt und Tag:** Der Front-Kontrakt kommt aus dem CME-Rollkalender, der Handelstag aus `CmeCalendar`. Bei einem Wechsel wird
  zurückgesetzt, und die Clients bekommen ein Resync.
- **Duplikate:** Gleicher Zeitstempel, Preis, Menge und Seite aus einer *anderen* Datei innerhalb von 120 s gilt als Duplikat.
  Gleiche Trades innerhalb einer Datei bleiben erhalten, weil es echte Teilausführungen sind.
- **Verspätete Ticks:** Ticks vor der sich bildenden Minute werden verworfen und gezählt (`late`), nie nachträglich eingerechnet.
- **Lücken:** Pausen über 60 s erscheinen als Datenlücke in `/api/cc/market/stats` und in der Infrastruktur.
- **Kerzen:** M1 mit Footprint (Preis → Verkäufer, Käufer, unbekannt). Delta ist `null`, sobald eine Seite unbekannt ist.
- **Speicher:** Ein Ringpuffer hält 300 000 Ticks.
- **Datei-Freigaben:** Dateien werden mit `FileShare.ReadWrite | Delete` geöffnet. Der Hub blockiert nie den Merge des Recorders.
- **Gelöschte Teile:** Vom Recorder bereits zusammengeführte (gelöschte) Teile stören nicht.
- **SSE `/api/cc/stream`:**
  - Ablauf: zuerst `snapshot`, danach `ticks` mit `{seq, from, ticks:[[ms,p,q,"B|S|U"]]}`, `bar` (geschlossen) und `ping` alle 5 s.
  - Gegendruck: Jeder Client hat einen begrenzten Kanal mit 512 Nachrichten. Ist er voll, gibt es `resync` statt Blockieren.

Bereiche wie 1m/5m/15m, Range und 4RxV bildet der Client aus Ticks bzw. M1. Was nicht aus echten Ticks gebildet ist, wird als
**Näherung** beschriftet.

## PULSE-Shadow im Backend

`PulseGuardShadow.cs` verlinkt den ATAS-Kern (`research/atas-pulse-guard/Core/{Anchor,Levels,Guard,Telemetry,Journal,RollCalendar,FuturesContract}.cs`,
**ohne** `Controller.cs`) und speist ihn aus dem Hub.

- **Vortagsprofil:** Für das NY-Vortagsprofil wird die Tagesdatei des vorigen Wochentags gelesen.
- **Einstieg im Modell:** Erster Trade nach Kerzenschluss, höchstens 5 s später, sonst verworfen und nicht nachgeholt. Modell-Fill
  mit ±2 Ticks.
- **Ausstieg im Modell:** Stop vor Ziel, Close-out bei Fensterende.
- **Tagesbuch:** `Risk.Apply` wie im Adapter.

Der Shadow sendet nie Orders. Seine Zahlen heißen ausdrücklich „Shadow-Modell“ und werden nie mit ATAS-Sim-Fills zusammengerechnet.

## Endpunkte (alle GET, read-only)

| Pfad | Inhalt |
|---|---|
| `/api/cc/overview` | Infrastruktur (ATAS, Bridge, Recorder, Backend, Konto, Kontrakt, Session, Speicher, ggf. Datenlücken/Marktdaten lesbar), Session, Markt, Bot-Zähler, PnL-Blöcke je Quelle, Strategieliste |
| `/api/cc/strategies` | Strategieliste mit Status, Schichten, Orderfähigkeit |
| `/api/cc/strategies/{id}` | Detail: Logik, Bedingungen, Levels, Risiko, Entscheidungen, Trades, Konfiguration, Diagnose, nächster Schritt, „warum kein Einstieg“ |
| `/api/cc/feed?since=&strategy=` | Entscheidungs-Feed (neueste zuerst, max. 500) |
| `/api/cc/market?ticks=` | Snapshot (Kerzen, Footprint der letzten 180 Minuten, Ticks, Lücken) |
| `/api/cc/market/stats` | Zähler des Hubs (Ticks, Duplikate, verspätet, defekte Zeilen, Lücken, Rate) |
| `/api/cc/stream` | SSE wie oben |

Der TypeScript-Vertrag steht in `dashboard/src/lib/ccApi.ts`. Abschalten lässt sich alles mit `CommandCenter:Enabled=false`.

## Grundsätze

- **Veraltet = nicht aktiv.** Telemetrie älter als 10 s ist `stale`, die Schichten sind `unknown`, und `orderCapable` ist `false`.
- **Orderfähig nur nach Vollprüfung.** `orderCapable` ist nur `true`, wenn gilt: frischer Status, gestartet, scharf, keine Sperre,
  Simulator bestätigt und für B/R0 eine Orderinstanz (Lock). Pro Simulator-Konto kann wegen der gemeinsamen Sperrdatei
  `order-instance-<sim-hash>.lock` nur **eine** Strategie Orders senden.
- **Geplant ≠ bestätigt.** Schutzorder-Zustände kommen nur aus Adapter-Meldungen. B/R0 1.3.x meldet sie nicht, daher steht dort „-“
  mit Hinweis.
- **Keine erfundenen Werte.** Es gibt keine Gewinnwahrscheinlichkeiten und keine „KI-Gedanken“. Bedingungen haben den Zustand
  PASSED, FAILED, WAITING, UNKNOWN, NOT_APPLICABLE, EXPIRED oder BLOCKED, jeweils mit Ist-Wert, Sollwert, Quelle und Grund.
- **Jede Quelle für sich.** Fällt eine Quelle aus, zeigt nur dieser Eintrag `ERROR`; die anderen bleiben sichtbar.

## Start (Entwicklung, getrennt von der laufenden Demo)

```
dotnet build
set AtasLive__Port=5137 & set ForwardAutoIngest__Enabled=false
src\TradingBot.DevDashboard\bin\Debug\net8.0\TradingBot.DevDashboard.exe --urls http://127.0.0.1:5134
```

Eine **zweite** Backend-Instanz muss den Forward-Auto-Import abschalten und einen anderen Bridge-Port verwenden. Sonst importiert sie
doppelt bzw. belegt 5036.
