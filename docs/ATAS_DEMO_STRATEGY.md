# ATAS-Demo-Strategie B/R0 – „FOB · NY-POC + Eröffnungs-Pullback · DEMO“ (Stand 11.12.2026)

Orders gehen **nur** an ein Portfolio, das ATAS selbst als **Simulator** meldet **und** das du ausdrücklich freigegeben hast.
Keine Echtgeld-, Prop-Eval- oder Funded-Orders. Die „OF Live Bridge (read-only)“ bleibt unverändert lesend.

## Kurzanleitung (ein Bildschirm)

**Gleichzeitig laufen:** ATAS (verbunden mit **ATAS Sim**) mit einem **MNQ-1-Minuten-Chart**. Für die Anzeige zusätzlich das Backend (`:5034`) und das Dashboard (`:5899`, Seite **Demo-Bot**).

1. **Einmalig installieren:**
   ```
   powershell -ExecutionPolicy Bypass -File research\atas-demo-strategy\build.ps1
   powershell -ExecutionPolicy Bypass -File research\atas-demo-strategy\install.ps1
   ```
   Das Skript schreibt in `%APPDATA%\ATAS\Strategies`. Es beendet nichts. Läuft ATAS mit einer alten Version, bricht es ab.
2. **ATAS starten** (nicht während einer laufenden Aufnahme neu starten). Verbindung **ATAS Sim** herstellen.
3. **Chart öffnen:** MNQ (Front-Monat), Zeitrahmen **1 Minute**. Mindestens die **letzten 3 Handelstage** laden, sonst fehlt das Vortagsprofil.
4. **Strategie hinzufügen:** im Chart **Strategien** öffnen und **„FOB · NY-POC + Eröffnungs-Pullback · DEMO“** wählen.
5. In der Strategie als **Portfolio** dein ATAS-Sim-Konto wählen. Dieselbe Kennung bei **„Freigegebenes Sim-Portfolio (exakte Kennung)“** eintragen.
6. Strategie in ATAS **starten** (Start-Schalter der Strategie).
7. Unter **„Aktionen“** das Häkchen **„Neue Einstiege erlauben (scharf schalten)“** setzen. Es springt danach wieder zurück; das ist eine Einmal-Aktion.
8. Kontrolle: Dashboard **Demo-Bot → Jetzt**. Dort steht „WARTET · FEED LEBT“, oder es steht da, warum der Bot gesperrt ist.

| Aktion in ATAS (Gruppe „Aktionen“) | Wirkung |
|---|---|
| **Neue Einstiege erlauben (scharf schalten)** | Nur möglich, wenn ATAS „Simulator“ meldet und das Portfolio freigegeben ist. Sonst ist der Grund im Journal. |
| **Neue Einstiege stoppen** | Keine neuen Einstiege. Eine offene Position behält Stop und Ziel. |
| **Eigene Demo-Orders stornieren und eigene Demo-Position glattstellen** | Storniert nur Orders mit Bot-Kennung `FOB:`. Glattgestellt wird nur, wenn die gemeldete Position genau der eigenen entspricht, sonst gesperrt. |
| **Sperre nach Abgleich aufheben** | Nur, wenn die gemeldete Position der eigenen entspricht und keine eigenen Orders offen sind. |

**Deinstallieren:** `powershell -ExecutionPolicy Bypass -File research\atas-demo-strategy\uninstall.ps1`.
Vorher die Strategie aus den Charts entfernen. Das Journal `%APPDATA%\FOB\atas-demo` bleibt erhalten.

## 1. Welche Strategie läuft wo (geprüft am Code, 11.12.2026)

| Bereich | Strategie heute | Quelle |
|---|---|---|
| Backtest / Forschung (B/R0, Eval60, Geld, Vorwärtstest) | **B/R0** = NY-POC V1 + OIP-P (ohne Deltafilter), 3 MNQ fest, Market | `OrderflowV2Service` (`FwdCandidates`, `Evaluate` + `DetectOip`) |
| Paper-Desk | **`fehlausbruch-delta-v1`** (nicht B/R0, unverändert) | `PaperService` → `SetupBacktestStrategy` |
| Dashboard | zeigt Forschungsläufe; neu **Demo-Bot** (liest das Journal) | `dashboard/src/pages/DemoBot.tsx` |
| ATAS | vorher nur Lese-Indikatoren (OF Live Bridge, Recorder). Neu: **„FOB · NY-POC + Eröffnungs-Pullback · DEMO“** (ChartStrategy) | `research/atas-demo-strategy/` |

**Gemeinsamer Kern:**
- `Br0Core` (`src/TradingBot.Application/Strategies/Research/Br0Core.cs`) setzt die vorhandenen Detektoren zusammen.
- `Br0LiveEngine` (`src/TradingBot.AtasDemo`) speist diesen Kern Kerze für Kerze.

**Beleg** (`GET /api/backtest/ofv2/br0/parity?causal=true&live=true`, alle 448 Forschungssessions):

| Prüfung | Ergebnis |
|---|---|
| Referenzpfad gegen Kern | **180 / 180 Signale gleich** (Art, Zeit, Richtung, Signalkurs, Stop) |
| Kausalität | **74 016 Präfix-Läufe, 0 Abweichungen**: Signale bis Minute k hängen nur von Kerzen bis k ab |
| Live-Klasse | **`Br0LiveEngine` Kerze für Kerze: 180 / 180 gleich** |

**Ausführung** (nur für Signale, die in Echtzeit entstehen):
- Market-Order, 3 MNQ.
- Stop = Signalstop.
- Ziel = 2 R ab dem **tatsächlichen** Durchschnittsfill, als OCO-Paar.
- Close-out 5 min vor Sessionende.
- Eine Position. OIP-P nur vor dem ersten V1-Einstieg des Tages.

Konfiguration wie `e60-20261211-011303`:
- Sessionfenster: London 08:00–11:00 Europe/London, New York 09:30–12:00 America/New_York, aus `config/sessions/london-newyork.example.json`.
- NY-POC: aus der NY-Session des vorherigen Wochentags, Raster 4 Ticks.
- Nicht übernommen (wie verlangt): kein 4RxV-Wechsel, kein Tagesstopp, kein Rauschband, kein Limit.

### Die Handelsregel in fünf Sätzen
1. Gehandelt wird nur in London (08:00–11:00 Londoner Zeit) und New York (09:30–12:00 New Yorker Zeit). Kurz vor Sessionende wird glattgestellt und nicht mehr eingestiegen.
2. Hauptsignal V1: Der Preis reagiert am Volumen-POC der New-York-Session des vorherigen Wochentags. Das heißt Berührung und Rückeroberung, oder Durchbruch mit gehaltenem Rücktest. Entschieden wird erst am Schluss der 1-Minuten-Kerze.
3. Zusatzsignal OIP-P: Nach dem Eröffnungsimpuls der Session kommt ein Rücksetzer, dessen Bestätigungskerze in Impulsrichtung schließt. Das gilt ohne Deltafilter und nur, solange heute noch kein V1-Einstieg ausgeführt wurde.
4. Der Einstieg erfolgt sofort per Market-Order mit 3 MNQ. Der Stop liegt am Signalstop hinter der Struktur, das Ziel bei 2 R vom tatsächlichen Einstiegspreis.
5. Es gibt immer höchstens eine Position; Signale während einer offenen Position verfallen. Fehlt das Vortagsprofil, gibt es kein V1 und kein Ersatzlevel.

**Tag ohne Einstieg:** New York, 01.10.2026. Der NY-POC des Vortags war vorhanden. Es gab aber keine bestätigte Reaktion daran (Berührung ohne Rückeroberung bzw. Durchbruch ohne gehaltenen Rücktest) und keinen bestätigten Eröffnungs-Pullback. Deshalb kein Einstieg. Quelle: Paritätslauf, Feld `noEntryExample`.

## 2. ATAS-Adapter

**Entscheidung (drei Sätze):**
- Der Kern läuft **in der ATAS-DLL**, nicht in einem lokalen Dienst. So gibt es zwischen Kerze, Entscheidung und Order keine Netzwerkstrecke, die ausfallen oder doppelt senden kann.
- Die getesteten net8-Bibliotheken (`TradingBot.AtasDemo` samt Application/Domain/Core/Backtesting, ohne privates Modul) laden in den .NET-10-Prozess von ATAS aus `Strategies\FOB-Demo-lib`.
- Der Adapter übersetzt nur ATAS-Ereignisse in Kern-Ereignisse und Kern-Kommandos in ATAS-Orders. Regeln, Gate und Zustandsmaschine sind ohne ATAS getestet.

**API-Grundlage** (per Reflection aus der installierten Version 8.0.16 ausgelesen, nicht geraten):
- Basisklasse: `ChartStrategy`, darin `OpenOrder`, `ModifyOrder`, `CancelOrder`, `State`.
- Order-Rückmeldungen: `ExtendedIndicator.OnOrderChanged` / `OnOrderRegisterFailed` / `OnNewMyTrade`.
- Kontoart: `Portfolio.AccountKind` mit den Werten `Unknown | Live | Demo | Prop | Simulator`, dazu `Portfolio.IsRealAccount` und `Extensions.IsReplay(Portfolio)`.
- Connector: `IsSupportedStopOrders`, `IsSupportedServerOCO`.
- Lokal konfiguriert ist ein eigener Connector-Typ `AtasSimConnectorSettings` („ATAS Sim“).
- Build gegen diese Version: grün. Ladetest in .NET 10: Instanz erzeugt, Standard „nicht scharf“, ATAS-Zustand `Stopped`.

**Sicherheitsregeln (fail-closed, `DemoGate`):**

| Regel | Umsetzung |
|---|---|
| Nur positiv erkannter Simulator | `AccountKind == Simulator`, kein Echtgeldkonto, keine Wiedergabe. Kontonamen zählen nie: „Demo“/„Sim“ im Namen ist wirkungslos (Test `Blocks_every_account_kind_except_simulator_regardless_of_name`). |
| Freigabe | exakt die eingetragene Portfolio-Kennung. Ein Portfolio-Wechsel schaltet sofort ab. |
| Standard aus | nach Installation, ATAS-Neustart, Chart-Neuberechnung und Portfolio-Wechsel. Aktionen werden in den ersten 5 s nach dem Laden ignoriert, damit gespeicherte Vorlagen nichts scharf schalten. |
| Nie aus Historie, Replay, Warm-up oder Reconnect | Signal höchstens 90 s nach Kerzenschluss. Trades zählen nur als Echtzeit, wenn ihre Zeit höchstens 120 s von der Uhr abweicht. Das Gate verlangt einen Echtzeit-Trade in den letzten 30 s. Historische Signale werden nur als `history-signal` protokolliert. |
| Genau eine orderfähige Instanz | benannter Mutex je Simulator-Portfolio (über alle Charts). Eine zweite Instanz bleibt Shadow. |
| Keine Doppel-Sendung | Signal-Id (Art, Session, Minute) wird vor dem Senden atomar als Datei beansprucht (`claims\<id>.claim`). Das gilt über Charts und Neustarts hinweg. |
| Keine fremden Orders | Bot-Orders tragen den Kommentar `FOB:<signal>:E/S/T/X`. Fremde aktive Orders auf Instrument und Portfolio blockieren neue Einstiege und werden nie angefasst. |
| Position unklar | Weicht die gemeldete Netto-Position länger als 5 s von den eigenen Fills ab, wird gesperrt. Nichts wird angefasst. Bei netted Positionen also ein eigenes Sim-Portfolio verwenden. |
| Neustart | Abgleich `open-position.json` ↔ gemeldete Position ↔ aktive `FOB:`-Orders. Gleich: übernehmen, fehlender Schutz wird neu gesetzt. Flach: Rest-Orders stornieren. Sonst: Sperre. |

**Order-Lebenslauf (`DemoOrderController`, getestet):**
- Annahme (`order-ack`).
- Ablehnung: Signal ist verbraucht, kein neuer Versuch.
- Teilfill: Stop und Ziel sofort in Höhe der gefüllten Menge, dann angepasst.
- Vollfill: Schutz für die ganze Menge.
- Storno ohne Fill: kein Trade.
- Teil-Ausstieg: Gegenseite auf die Restmenge.
- Ausstieg: Gegenseite stornieren, auch wenn OCO serverseitig fehlt.
- Schutz abgelehnt oder außerhalb des Bots entfernt: eigene Position glattstellen und sperren.
- Stop nach dem Fill nicht auf der Verlustseite: sofort glattstellen.

**Verbindungsabbruch, was gilt und was nicht garantiert ist:**
- Bei getrennter Verbindung sendet der Bot keine neuen Einstiege. Nach Wiederverbindung erst wieder nach Abgleich.
- Stop und Ziel liegen als Orders beim Connector (ATAS Sim). Ob ATAS Sim sie während einer Client-Trennung weiter ausführt, ist **nicht** dokumentiert und **nicht** geprüft.
- Ob OCO serverseitig läuft, meldet ATAS zur Laufzeit (`IsSupportedServerOCO`); das steht im Journal beim Scharfschalten. Ohne Server-OCO storniert der Bot die Gegenseite selbst. Zwischen Fill und Storno kann kurz eine zweite Order aktiv sein.
- Close-out braucht eine laufende ATAS-Instanz (Uhr alle 5 s plus Trades). Ist ATAS zu, gibt es keinen Close-out.
- Nicht garantiert: Fill-Qualität des Simulators, Reihenfolge von ATAS-Ereignissen (Position vor/nach Fill; daher 5 s Karenz), Verhalten bei ATAS-Absturz mitten im Senden. In diesem Fall verhindert der Claim einen zweiten Versuch; der Abgleich danach sperrt bei Unklarheit.

## 3. Journal und Replay

**Ort:** `%APPDATA%\FOB\atas-demo` (Einstellung „Journal-Ordner“, Backend: `FOB_DEMO_JOURNAL`).

| Datei | Inhalt |
|---|---|
| `runs\<runId>\run.json` | Strategie-/Adapterversion, Kontrakt, Tick, Datenquelle, Sessionplan, **gehashte** Simulator-Kennung (keine Kontonummer) |
| `events.jsonl` | Signal; Entscheidung (`entry-send` / `signal-blocked` mit Gründen / `history-signal`); `order-send`, `order-ack`, `order-reject`, `order-cancel`; `fill` (**ATAS-Demo-Fill**, mit Gebühr und Gebührenquelle); `protect-send` / `protect-change`; `exit` mit Grund; `model-fill` / `model-exit` / `model-skip` (**Modell-Fill**); `gate`, `halt`, `action`. Je Zeile Wanduhr `t` und Marktzeit `mt`. |
| `bars.jsonl` / `ticks.jsonl` | Geschlossene 1m-Kerzen mit Footprint, Echtzeit-Trades mit Aggressor (Sessionfenster −30 min). Das ist die Datenreferenz fürs Replay. |
| `claims\`, `open-position.json`, `status.json` | Dedupe, Neustart-Abgleich, Anzeige „Jetzt“ |

**Drei Namen, nie vermischt:**
- **ATAS-Demo-Fill**: vom Simulator bestätigt, wird nie überschrieben.
- **Modell-Fill**: Shadow-Engine (`Br0ShadowModel`), dieselbe `OrderflowV2Simulator.Simulate`-Regel wie Forschung, 1 Tick Slippage.
- **Lucid-Kontosimulation**: Kontoregeln, reine Rechnung.

**Dashboard „Demo-Bot“** (`/demo`):
- **Jetzt**: „Feed lebt, kein Signal“ ist blau, „Feed unterbrochen“ gelb.
- **Trades**: Tagesjournal, **Abspielen**.
- **Replay**: startet 2 min vor dem Signal, pausiert, 1×. Tick-Schritt oder Minuten-Schritt, Play/Pause, „zum Signal“, „zurück zur Journalzeile“.
- Fills, Stop/Ziel und Ausstieg erscheinen zu ihrer Marktzeit und verschwinden beim Zurückspulen.
- Ohne vollständige Ticks steht offen „Nur Minutendaten“.

**Nachweisstand (ehrlich):**

| Kettenglied | Stand |
|---|---|
| Signal → Kern | geprüft (Parität, Kausalität, Live-Klasse) |
| Kern → Kommandos → Journal → Leser nach Neustart → Replay | geprüft mit Unit-Tests auf künstlichen Fills (`DemoJournalServiceTests`, `AtasDemoControllerTests`). **Kein Strategie-Trade.** |
| DLL gegen ATAS 8.0.16 | gebaut, geladen, installiert |
| **ATAS-Demo-Order → bestätigter Demo-Fill** | **noch nicht nachgewiesen.** ATAS lief in dieser Sitzung nicht, eine Bedienung der ATAS-Oberfläche war nicht möglich. Es gibt **keinen** ATAS-Demo-Trade und keinen technischen Testlauf. |
| Historisches Beispiel | `historisch-newyork-2026-11-13`: Live-Engine und Shadow auf gespeicherten Daten. OIP-P Short 09:56 NY, Modell 28 082,25 → 27 848,25 (Ziel). Getrennter Ordner `historisch`, gekennzeichnet, ohne Demo-Fill. |
