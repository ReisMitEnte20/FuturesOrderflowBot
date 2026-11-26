# Handoff — Aktueller Projektstand

> Stand: **2026-09-27**. Ersetzt den veralteten Stand (`ab032ea`, 347 Tests). Historische Phasen siehe unten.

## Integration in die drei Ansichten (2026-11-26) — Branch `integrate/backtesting-three-views` (lokal, nicht gepusht)

**Basis:** `feature/backtesting-cleanup` (`3b9c9493` Cleanup, `3f31888b` Bericht).

**Aufbau des Branches:**
- **Merge #25** (`407abe2b`, Cache-Fix).
- **Merge #24** (`b7ac0741`); das enthält #22 und #23, nichts doppelt übernommen.
- **Eigener Commit:** 4RxV-Sperre.
- Kein Merge in `main`. Offene PRs bleiben offen.

**Navigation:**
- Weiterhin eine Leiste **Backtest | Ergebnisse | Replay**.
- #24s Aufgaben- und Unterreihe sowie die Berichtstabs wurden **nicht** übernommen.

**Funktionen aus #24, eingeordnet:**
- **Backtest:** Strategie „MTF-Funktionstest“ (`data=mtf`), Lauf konfigurieren und starten.
- **Ergebnisse:**
  - MTF-Läufe stehen in der Liste; `mrun` öffnet sie mit Kennzahlen, Datenprüfung, Entscheidungsspur, Journal und
    Beinahe-Einstiegen.
  - Im Bericht sind „Kennzahlen kompakt“ (Profit Factor, Sharpe, Sortino, Calmar, Kurven) und „Ergebnis je Session“ neue
    Abschnitte.
- **Replay:** `mrun` + `trade` öffnet den Trade-Rewind mit Markern zur passenden Zeit.
- **Altlinks:** `?view=mtf…` werden umgeschrieben.

**Aus #23 und #25 erhalten:**
- Herkunftsbanner (#23).
- `DayReplay` und `useTickReplay` für Marktdaten → Aufzeichnung.
- Cache-Fix (#25).

**4RxV:**
- `RangeXvBarBuilder.VerifiedAgainstAtas = false`.
- Die Datenprüfung sperrt Strategien, die `rangeXV` brauchen, auf Aufnahmen und nennt den Grund.
- Synthetischer Funktionstest:
  - Er bleibt lauffähig.
  - Die Bars heißen dort „Range-Modell (vorläufig)“, nicht „4RxV“.
- Im Replay der Aufnahmen bleibt Range gesperrt.
- Benötigter Referenzexport: siehe [MTF_BACKTEST.md](MTF_BACKTEST.md#4rxv).

**Geprüft im Browser** (Produktionsbuild, Chromium):
- **London + New York über den Startknopf.**
  - Isoliertes Backend mit zwei synthetischen Aufnahmen vom 17.11.2026; eigener Datenordner, `artifacts/` im Worktree.
  - Ein Klick ergibt genau einen Lauf mit beiden Sessions: London 3, New York 4 Trades.
  - Übergang: Konto flach, 10.066,16 → 10.066,16; 0 Trades in der Pause.
  - Lauf unter Ergebnisse sichtbar und im Replay geöffnet.
  - Wechsel 1 Min/5 Min bei gleicher Uhr; der gespeicherte Lauf bleibt identisch.
  - Haupt-Ergebnisliste unverändert: 5 Session-Läufe, 23 Berichte.
- **Verlusttrade-Rückweg mit vorhandenem Bericht** (nur lesend):
  - Filter „Nur Verlusttrades“, Replay bei 17:10 vor dem Einstieg.
  - Zurück: gleicher Filter, gleiche Zeile, 0 px Abweichung.
- **MTF-Weg in den drei Ansichten:** auf Aufnahme gesperrt, synthetisch Start → Ergebnis → Replay → zurück.

**Tests auf dem integrierten Stand:**
- `dotnet test` 857/857.
- `npm test` 96/96.
- `npm run build` ok.

**Offen:**
- 4RxV-Referenzexport fehlt.
- Für MTF-Läufe sind keine Robustheitsprüfungen angebunden.
- Pytest des Audit-Skripts (#22) nicht ausgeführt.
- Push, Review und Merge-Reihenfolge brauchen deine Freigabe.

## Bericht bedienbar + 4RxV-Bestandsaufnahme (2026-11-26) — Branch `feature/backtesting-cleanup`, Commit über `3b9c9493` (lokal)

- **Berichtskopf:** Strategie, Instrument, Zeitraum, Sessions; Netto nach Kosten, max. Drawdown, Trades (bei Berichten zusätzlich
  Netto auf Walk-forward-Testdaten). Jeder Wert nennt seine Basis („Entwicklung · ohne Holdout“, „Walk-forward-OOS“, „gesamter Zeitraum“).
  Werte 1:1 aus der gespeicherten Übersicht – keine Kennzahlenberechnung geändert.
- **„Zum Journal“** im Kopf, im Journal **„Nur Verlusttrades (n)“**; „Im Replay“ öffnet kurz vor dem Einstieg (Berichte: 3 Kerzen,
  Session-Läufe: 15 s). Zurück (Knopf oder Browser) stellt Filter, markierte Zeile und Scrollposition wieder her (`lib/reportState.ts`, sessionStorage).
- **„Zum Abschnitt“** (Auswahlliste) ersetzt die Chip-Reihe; Übersicht und große Detailtabellen (06, 07, 08, 09) starten eingeklappt. Keine neue Tab-Reihe.
- **Fix:** Bericht-Replay startete bei langsam ladenden Kerzen bei Kerze 1 statt vor dem Einstieg (`SavedRunChart`).
- **Nachweis:** zwei gespeicherte Berichte vorher (Commit `3b9c9493`) / nachher vollständig ausgelesen: 8.732 bzw. 1.527 Zahlen, keine fehlt;
  Journal-Start lag 10.788 px tief, „Zum Journal“ jetzt im ersten Bildschirm. Klickweg im Browser geprüft (Abweichung beim Zurück 0 px).
- **Startknopf:** synthetischer Lauf (DeltaFlow, „SYNTHETISCH: MNQ-Ticks, 1 Handelstag“) gegen ein isoliertes Zweit-Backend (:5035, eigener
  artifacts-Ordner, leere Aufnahme-Ordner) – Lauf startet, landet im Bericht; Haupt-Berichtsliste unverändert (23).
- **4RxV:** Die Aufnahmen enthalten **keine** rangeXV-Bars. `bars.ndjson` = abgeschlossene 5-Minuten-Kerzen (Abstand immer 300 s, je Bar
  genau ein Eintrag, `cbAtFlush = bar + 2`); meta.json hat kein Chart-/Period-Feld (Recorder `proto-2c-sharedroot`). Range bleibt gesperrt.
  Nötig: eine kurze lesende Aufnahme bzw. ein CSV-Export des 4RxV-Charts für 17.11. London ab 08:00 UTC (≥ 200 Bars).
- **PRs:** #25 und #22/#23 lassen sich mit dem Cleanup kombinieren (Probe-Branch lokal `probe/kombi-pr22-23-25-cleanup`; `DayReplay` bleibt
  dort für Marktdaten → Aufzeichnung): `dotnet test` 846/846, `npm test` 89/89. #24 kollidiert in `Backtesting.tsx` (zweite Aufgaben-/Unterreihe)
  und `ReportView.tsx` (Berichts-Tabs) – vor dem Merge auf die drei Ansichten bringen, MTF-Funktionen (Lauf, Trade-Rewind) dabei erhalten.
- **Tests:** `npm test` 88/88, `npm run build` ok; `dotnet test` (Cleanup-Commit) 832/832.

## Backtesting aufgeräumt (2026-11-26) — Branch `feature/backtesting-cleanup` (von `main` b8890bc2), lokaler Commit, nicht gepusht

Backtesting hat genau drei Hauptansichten: **Backtest | Ergebnisse | Replay** (eine Tab-Leiste, kein zweiter Reiter-Satz).

- **Backtest:** Strategie, Daten, Zeitraum. Der London+New-York-Lauf ist als Datenquelle „ATAS-Aufnahmen · London + New York“
  wählbar (nur bei DeltaFlow; bestehende Engine `/api/backtest/sessions/run`), dann nur seine Einstellungen. Eine Aktion: „Backtest starten“.
- **Ergebnisse:** eine Liste für Berichte und Session-Läufe (Datum, Strategie, Instrument, Sessions, Netto, Status). Klick → Bericht
  mit Kennzahlen und Journal (alle 12 Abschnitte unverändert). Zwei fertige Berichte ankreuzen → „Vergleichen“. Expertenansicht (Holdout,
  klassische Läufe) unter Ergebnisse.
- **Replay:** Datum, Session **London | New York | Beide**, Chart **1 Min | 5 Min | Range**. Player unverändert `useSessionsReplay`;
  1 Min ist eine zweite Engine auf demselben Tick-Speicher (`followPosition`). **Range gesperrt:** die ATAS-Regel „rangeXV Period 4“ ist
  nicht belegt.
- **Trade nachvollziehen:** Journal → „Im Replay“ öffnet 15 s vor dem Einstieg (Session-Läufe, Tick für Tick) bzw. 3 Kerzen vor der
  Einstiegskerze (Berichte, nur deren eigene Auflösung). „Zurück zum Bericht“ markiert dieselbe Journalzeile.
- **Entfernt (UI):** Chart & Replay mit Orderflow-Lauf-Dateien und Schnelltest, `DayReplay`, `useTickReplay`, `pages/Backtest.tsx`,
  `ResearchWorkspace`, `TickReplayPanel` und deren nur dort genutzte Bausteine. Bibliotheken (`lib/workspace`, `tradeReplay`, `chartReplay`) und
  alle gespeicherten Läufe/Daten bleiben. Alte Links werden in `lib/backtestingNav.ts` umgeschrieben.
- **Backend:** `SessionRunIndexEntry` + `Symbol`, `Sessions` (nur lesend).
- **Geprüft:**
  - Tests: `dotnet test` 832/832, `npm test` 86/86, `npm run build` ok.
  - Browser-Abnahme A–D am laufenden Dashboard (17.11.): Chartwechsel bei gleichem Tick, Volumen und Delta gleich; Übergang
    London → New York; Trade #6 Einstieg/Ausstieg; Offline- und Kein-Tag-Meldung.
  - Screenshots lokal unter `artifacts/ui-review/2026-11-26/` (nicht im Repo).
- **Offen:** 4RxV-Regel (ATAS-Einstellung bzw. Referenzbars nötig); Konflikt mit PR #24 (Backtesting-Tab) beim späteren Zusammenführen.
- **Nächster Schritt:** Review und Commit-Freigabe; danach PR #24 auf die neue Struktur bringen.

## Multi-Timeframe-Backtest + Trade-Rewind + Backtesting-Tab (2026-11-26) — Branch `feature/mtf-replay-backtest` (auf PR #23)

- **Strategie-Sichten:** Die Strategie sieht 5m, 1m und rangeXV (vorläufig, Period 4) gleichzeitig aus einer Ereignisfolge
  (`Application/MarketState`). Das läuft über die bestehende Engine; die Entscheidungsspur wird beim Entscheiden gespeichert.
- **Rewind:** Er wiederholt deterministisch ab Sessionbeginn. Details: [MTF_BACKTEST.md](MTF_BACKTEST.md).
- **Backtesting-Tab:**
  - drei Aufgaben (Lauf starten / Ergebnis ansehen / Trade nachspielen),
  - Bericht mit Kernkennzahlen und drei Ansichten plus „Alle Abschnitte“,
  - Inventar in [BACKTEST_REPORT_INVENTORY.md](BACKTEST_REPORT_INVENTORY.md).
- **Vorher/Nachher-Abgleich:** OHLC-, Tick- und London+NY-Bericht zeigen dieselben Werte.
- **Offen:**
  - Die rangeXV-Gleichheit mit ATAS ist unbestätigt.
  - Für MTF-Läufe sind keine Robustheitsprüfungen angebunden.

## Marktdaten Live | Aufzeichnung + ATAS-Live-Bridge (2026-11-25) — Branch `feature/marktdaten-atas-live` (auf `feature/data-quality-audit`)

- **Startseite** `/` = Marktdaten (Live | Aufzeichnung), ohne Orders, Strategie oder Training.
  - Der Paper-Desk liegt unter `/desk`, Rithmic unter `/market`.
  - Bestehende Direktlinks funktionieren weiter. Details: [MARKTDATEN.md](MARKTDATEN.md).
- **Live:** ATAS-Indikator `research/atas-live-bridge` (nur lesend, TCP 127.0.0.1:5036) → `Services/Live/AtasLiveFeed` →
  `/api/marketdata/live/state`.
  - Herkunft und Wertzustände je Wert.
  - Buch wird bei Trennung verworfen; Neuaufbau aus Snapshot.
  - Zähler für empfangen, verarbeitet und verworfen.
  - Vergleich ATAS-Chartkerze ↔ Dashboard.
- **Aufzeichnung:** `DayReplay` ohne Lauf, mit Herkunftsbanner aus dem Audit („ATAS-Minutenhistorie · Tickfolge im Replay
  generiert“). Ereignisse werden nicht als Börsentrades beschriftet.
- **Offen:** Die Bridge-DLL ist gebaut, aber nicht in ATAS installiert; die Live-Abnahme mit echtem MNQ-Feed fehlt.

## Datenqualität / Herkunft der Aufnahmen (2026-11-25) — Branch `feature/data-quality-audit`

- **Werkzeug:** `research/data-bridge/atas_data_audit.py` (nur lesend; Tests synthetisch).
  - Erzeugt lokal eine Tabelle je Handelstag × Session × Aufnahme.
  - Bewertet die Stufen A (Trades/Delta/VWAP), B (+Tape), C (+historisches BBO) und D (+historisches DOM).
  - Details: `research/data-bridge/README.md`.
- **Befund zur Herkunft:**
  - Die Collector-Läufe nutzen den ATAS-Replay-Typ `CandlesAndGeneratedBestPrices`. ATAS lädt dabei nur 1-Minuten-Kerzen.
  - Die Tick-Zeitstempel liegen je Minute exakt gleichverteilt (60 s / n). Ablauf, Zeit und Einzelgröße innerhalb der
    Minute sind also generiert.
  - BBO und DOM sind generiert; das DOM hat nur 1 Level je Seite.
  - Damit sind nur Minutenaggregate belastbar. Strategien auf N-Tick-Bars (z. B. DeltaFlow mit 500 Ticks) testen einen
    generierten Ablauf und sind kein Edge-Nachweis.
- **Ergebnisse:** Zahlen und Tabelle liegen nur lokal unter `artifacts/data-audit/` (gitignored).

## London + New York (2026-11-25) — PR #21 (Draft), Branch `feature/london-newyork-combined` (von `main` 666783d6)

Gemeinsamer Modus für Backtesting und Chart & Replay: ein Start, eine Strategieinstanz, ein Konto. Der Lauf geht über die bestehende
Tick-Engine durch London und New York und dann durch den Datumsbereich. Die Pause wird ohne Wartezeit übersprungen.
Details, Regeln und Grenzen: [LONDON_NEW_YORK.md](LONDON_NEW_YORK.md).

- **Neu:**
  - `Application/Sessions/TradingSessionSchedule.cs`: Sommerzeit-Plan und `StateAt` für Paper später.
  - `Application/Sessions/SessionGateStrategy.cs`: Reset, Close-Out, Sessiongrenzen-Guard `BeforeTick`.
  - `DevDashboard/Services/Sessions/SessionPlanService.cs` und `SessionRunService.cs`.
  - `config/sessions/london-newyork.example.json`.
  - Frontend `SessionsBacktest.tsx`, `SessionsReplay.tsx`, `useSessionsReplay.ts`, `lib/sessionReplay.ts`, `lib/sessionsApi.ts`.
  - Tests: `tests/.../Sessions/*` (16) und `dashboard/tests/sessionReplay.test.mjs` (6).
- **Geändert:**
  - Importer akzeptiert London.
  - `TickReplayService`: mehrere Datenordner, Sessions laut Plan, Kontrakt im Cache-Kopf `TRPL-3`. Alte Caches werden einmalig neu aufgebaut.
  - Bar-Aggregator `ISessionAware`.
  - DayReplay mit Sessionwahl und Zeitzone je Session.
- **Echte Abnahme:**
  - 17.11. (1,88 Mio. Ticks): Sprung 10:59:59.612 → 14:30:00.000 (3 h 30 min), Konto 9.878,86 vor = nach, 0 Trades im Sprung.
  - 17.–18.11. am Stück: 3 Übergänge ohne PnL.
  - Tageslimit 100 USD: London erreicht es um 09:47 → New York 0 Trades.
- **Sessiongrenze (Korrektur):**
  - Offene Position oder Order ohne ausführbaren Tick vor Sessionende → der Lauf stoppt als „unvollständig – Position vor
    Sessionende nicht glattstellbar“, und zwar VOR dem ersten Tick der nächsten Session.
  - Engine: optionaler `TickGuard`, Status `Stopped`.
  - Kein Fill nach der Pause. Der Bericht trennt letzten Preis, offene Bewertung und realisiertes Ergebnis.
  - Regressionstest: Ein anderer erster NY-Preis ändert das London-Ergebnis nicht.
- **Journal:**
  - Signal-, Order- und Fill-IDs, Ein-/Ausstiegsgründe, ID-Prüfung.
  - „Kontraktidentität ungeprüft“ bei „unknown“.
- **Nachrechnung 17.11.:** Das unabhängige Skript aus den Original-Ticks bestätigt alle 667 Trades ohne Abweichung und das
  Endkonto 1.325,74 (siehe LONDON_NEW_YORK.md).

## Mehrstrategie-Vergleich + Holdout-Härtung (2026-09-30) — uncommittet, Branch `feature/unified-research`, wartet auf Commit-Freigabe

Aufbauend auf dem Unified-Research-Umbau; **kein Commit/Push/Merge**, Rithmic deaktiviert.

- **Referenzstrategie (neu):** `DonchianBreakoutStrategy` (deterministischer OHLC-Kanalausbruch, Param `Channel`), registriert als `donchian`, klar als Referenz gekennzeichnet — keine Edge-Behauptung.
- **Gepaarter Vergleich:** `PairedBootstrap` (TradingBot.Quant) — ein Index-/Blockpfad je Replikation auf alle Reihen; pro Reihe Verteilungen + gepaarte Differenzen; ordnungsinvariant (Paare nach Name kanonisiert), seed-reproduzierbar. `ResearchComparisonBuilder` rekonstruiert OOS-Reihen aus `WalkForward.OosT/OosStartT/OosEquity`, richtet **intervallgleich** aus (gleicher Start UND gleiches Ende; kein stiller Null-Fill) und ruft den gepaarten Bootstrap.
- **Mehrfamilien-Kampagne:** `ResearchOrchestrator.StartCampaignAsync/GetCampaignAsync/ListCampaignsAsync` — je Familie eigene eindeutige Kampagne (kein geteiltes Budget), Gruppen-Mehrfachstartschutz über `GroupKey`; Endpunkte unter `/api/quant/research/campaign`.
- **Holdout-Härtung (Befund A / Gruppen):**
  - **Gruppensperre** (`ResearchGroupStore`, atomar): der EINE finale Holdout einer Vergleichsgruppe bindet genau eine Familie + Kandidat; keine zweite (auch parallele) Auswertung, kein Kandidatenwechsel; überlebt Neustart. Endpunkt `POST /api/quant/research/campaign/{groupId}/holdout/evaluate`.
  - **Kein Umgehen:** der rohe `/campaigns/{id}/holdout/evaluate`-Endpunkt lehnt gruppengebundene Kampagnen mit `GROUP_GOVERNED` ab.
  - **Gruppenübergreifende Wiederverwendung (neu):** `QuantApiService.EvaluateHoldoutAsync` prüft vor der finalen Reservierung — unter prozessweiter Sperre (`_holdoutReserveGate`, atomar gegen parallele Starts) — ob **derselbe Datenbestand** (SHA-256-Fingerabdruck der Kerzen+Symbol+TF+Quelle) mit **überlappendem Holdout-Zeitfenster** in einer ANDEREN Kampagne bereits reserviert/ausgewertet ist; wenn ja → `HOLDOUT_REUSE`. **Identität = Fingerabdruck + Zeitfenster, NICHT Pfad/Gruppen-Id** → neue IDs umgehen die Prüfung nicht. Gespeicherte Ergebnisse bleiben lesbar.
  - **Abgedeckter Schutzbereich (bewusst begrenzt):** nur im DIESEM persistenten Register bekannte Reservierungen/Auswertungen; keine Aussage über unbekannte externe Experimente, keine Erkennung reiner „Offenlegung" außerhalb einer gespeicherten Holdout-Reservierung/-Auswertung; ohne Fingerabdruck wird nicht geblockt.
- **Kleine Stichprobe:** Vergleich weist echte gemeinsame Periodenzahl, Zeitraum, Frequenz, Blocklänge und Simulationszahl direkt aus; unter der Konvention `MinComparisonObservations` (Default 20, konfigurierbar) → `Sufficient=false`, **kein Sieger / keine Erfolgswahrscheinlichkeit**, „Links > Rechts" als n. b. markiert. Trennung technische Berechenbarkeit vs. fachliche Belastbarkeit.
- **Interval-Anker:** `WalkForwardRunner` führt `OutOfSampleStartTimes` (Startanker je OOS-Punkt: Fold-Start bzw. vorheriges Ende), gemappt nach `QuantWalkForwardResponse.OosStartT`.
- **Teststand:** **.NET 682/682 grün** (u. a. `PairedBootstrapTests`, `ResearchComparisonBuilderTests`, Gruppensperre + zwei Wiederverwendungs-Integrationstests über den echten Service-Pfad: parallel → genau eine Auswertung/gesperrt nach Neustart; neue Gruppe auf demselben Holdout → `HOLDOUT_REUSE`). Frontend `tsc + vite build` grün; Browser-Abnahme 1440×720+ (Vergleichstabelle, gemeinsame OOS-Equity, gepaarte Differenzen, Stichproben-Banner, Gruppen-Governance-Guard). **Kein echter Holdout verbraucht.**
- **Neue Dateien:** `Application/Strategies/DonchianBreakoutStrategy.cs`, `Quant/MonteCarlo/PairedBootstrap.cs`, `Services/Quant/ResearchComparisonBuilder.cs`, `Services/Quant/ResearchGroupStore.cs`, Tests `PairedBootstrapTests.cs`, `DonchianBreakoutStrategyTests.cs`, `ResearchComparisonBuilderTests.cs`. **Geändert:** `WalkForwardRunner.cs`, `QuantApiModels.cs`, `QuantApiService.cs`, `ResearchModels.cs`, `ResearchOrchestrator.cs`, `BacktestApiService.cs`, `Program.cs`, `SierraOrderFlowBarBuilderTests.cs`, `ResearchOrchestratorTests.cs`, `dashboard/src/lib/quantApi.ts`, `dashboard/src/pages/Research.tsx`.

## Unified-Research-Umbau (2026-09-29) — uncommittet, Branch `feature/unified-research`

**Ziel:** Die Research-Oberfläche zu EINER zentralen, automatisch arbeitenden Seite umgebaut (keine Methoden-Tabs mehr): einmal konfigurieren → „Research starten" → alle passenden Prüfungen laufen automatisch und erscheinen untereinander/nebeneinander.

- **Branch:** `feature/unified-research` von `origin/main` (`5b24c4af`). **Kein Commit/Push/Merge** (auf Nutzerfreigabe wartend). PR #7 ist bereits in `main` gemergt; dieser Ausbau baut darauf auf.
- **Backend-Ablaufsteuerung (neu):** `ResearchOrchestrator` + `ResearchRunStore` (persistiert unter `artifacts/quant/registry/research/<id>.json`, gitignoriert). Ein Lauf = eindeutige Run-Id + eingefrorene Konfiguration; Schrittkette Daten/Backtest/Benchmark → Walk-forward → Robustheit → Monte Carlo → Overfitting → Holdout-Vorbereitung, jeder Schritt mit dauerhaftem Status (Pending/Running/Completed/NotComputable/Failed/Cancelled/Skipped). Endpunkte: `POST /api/quant/research/start`, `GET /api/quant/research/{id}`, `GET /api/quant/research?campaignId=`, `POST /api/quant/research/{id}/cancel`.
- **Walk-forward läuft genau einmal je Lauf:** `OverfittingAsync` wurde in `ComputeOverfittingFromWalkForwardAsync(wf, …)` aufgeteilt; der Orchestrator reicht das vorhandene WF-Ergebnis hinein → **keine doppelten Trials, kein doppeltes Budget** (per Test belegt: Trials == Kandidaten).
- **Monte-Carlo-Pfade:** `MonteCarloEngine` zeichnet jetzt (bei `RecordedPaths>0`) Band (P5/Median/P95 aus ALLEN Läufen) + eine begrenzte Auswahl echter Kapitalpfade auf; neues animiertes Fächerchart im Frontend (Play/Pause/„Vollständig anzeigen", Darstellungsgrenze gekennzeichnet, Band als simulierter Bereich beschriftet).
- **Holdout:** wird vom Lauf nur VORBEREITET (Kandidat + Auswahlgrund + reservierter Zeitraum), **nie automatisch verbraucht**. Auswertung erst nach ausdrücklicher Bestätigung über den bestehenden geschützten Pfad (`/holdout/evaluate`, Confirm-Pflicht). Effektive SL/TP werden eingefroren.
- **Neustart-Ehrlichkeit:** ein als „Running" gespeicherter Lauf, den der aktuelle Prozess nicht kennt, wird beim Laden als unterbrochen (Cancelled) dargestellt — kein heimliches Wiederholen.
- **Geänderte/neue Dateien:** Backend — `MonteCarlo/MonteCarloEngine.cs`, `Services/Quant/QuantApiService.cs`, `QuantApiModels.cs`, `ResearchModels.cs` (neu), `ResearchRunStore.cs` (neu), `ResearchOrchestrator.cs` (neu), `Program.cs`. Frontend — `dashboard/src/lib/quantApi.ts`, `dashboard/src/pages/Research.tsx` (neu geschrieben). Tests — `tests/…/DevDashboard/ResearchOrchestratorTests.cs` (neu, 7 Tests).
- **Teststand:** **.NET 659/659** grün (zweimal, deterministisch; Orchestrator-Tests serialisiert), `dotnet build` 0 Fehler. **Frontend 14/14** (`node --test`), `tsc + vite build` erfolgreich.
- **Browser-Abnahme:** Demo-Kampagne `demo-abnahme-*` mit Sierra-Daten über die neue Seite: alle Blöcke auf EINER Seite (Übersicht, Backtest-Kerzen mit Trade-Navigation, Walk-forward, Robustheit, Monte-Carlo-Fächer, Overfitting, Benchmark „nicht berechenbar" sichtbar übersprungen, Register), Holdout-Bestätigungs-Gating → Ergebnis (Completed, Netto −29,84), 0 Konsolenfehler. **Kein echter Forschungs-Holdout verbraucht.**
- **Grenzen:** Sierra-Datensatz kurz (~882 5-Min-Bars) → kleine WF-Fenster nötig; PBO/DSR mit wenigen Kandidaten teils nicht/kaum belastbar (wird ausgewiesen). MC-Fächer zeigt max. 60 Pfade (Kennzahlen/Band aus allen). Ein Prozessausfall mitten im Lauf hinterlässt einen als unterbrochen markierten Lauf (bewusst kein Auto-Resume).

## Projektstand

- **Repository:** https://github.com/ReisMitEnte20/FuturesOrderflowBot.git · lokal `A:\Projects\FuturesOrderflowBot`
- **Branch:** `integrate/dashboard-backtest`, HEAD `c026d0aa`, gepusht (**kein Merge nach `main`** ohne Nutzerfreigabe)
- **`main`:** remote **`6c9cc5f1`** — **PR #6 wurde gemergt**, die OHLC-Engine und das chartzentrierte React-Dashboard sind damit in `main`. Lokales `main` (`a18599f7`) ist **veraltet** und sollte vor weiterer Arbeit aktualisiert werden.
- **Offener PR:** **#7** https://github.com/ReisMitEnte20/FuturesOrderflowBot/pull/7 (Quant-Research-Plattform, kein Draft, base `main`, MERGEABLE/CLEAN, keine CI-Checks — das Repo hat keine `.github/workflows`)
- **Commits des Quant-Ausbaus (2026-09-27, gepusht):**
  - `606bc938` feat(quant): Quant-Research-Bibliothek (neues Projekt `TradingBot.Quant`)
  - `9558adc5` test(quant): unabhängige Referenzwerte, Nullfälle und Randfälle
  - `ad70f39d` feat(devdashboard): Quant-API mit Fortschritt, Abbruch, Laufzeitgrenze
  - `e7035e97` feat(dashboard): Research-Bereich `/research`
  - `c026d0aa` docs(quant): Methoden, Konventionen, Grenzen und Handoff
- **Frühere Commits auf dem Branch (inzwischen über PR #6 in `main`):**
  - `4f3c059f` feat(dashboard): chartzentrierte Backtest-Seite mit Bar-Replay und Trade-Navigation
  - `03ac0461` feat(devdashboard): OHLC-Kerzen ohne Strategielauf laden (`/api/backtest/candles`)
  - `a8f053e2` feat(backtesting): SL/TP je Trade und Mark-to-Market je Bar
  - `a10581b5` docs(claude): Arbeitsablauf pro Prompt (Hindsight + CodeMunch)
  - `00a85e1d` / `de2d8fee` / `f938cc6c` OHLC-Engine, Backend-API, erste React-Backtest-Seite · `559f48cb` Merge `origin/dashboard` (Kollege)
  - `54adb9e1` docs(handoff): Übergabe React-Dashboard
  - `c32ab819` feat(backtesting): Gap-Stop-Slippage (Long Open−Slip, Short Open+Slip; TP/Limit unverändert) + unabhängige Referenztests `OhlcEngineReferenceCasesTests.cs`
  - `32e56457` docs(handoff): diese Datei (fachliche OHLC-Prüfrunde)

## Review-Fix-Runde PR #7 (2026-09-28) — uncommittet, wartet auf Freigabe

Sieben Code-Review-Befunde zu PR #7 (Basis `7ca36f58`) geprüft. **Alle sieben bestätigt und behoben.**
Kein Commit/Push/Merge in dieser Runde. Build grün, **.NET 599/599** (vorher 581; +18 Regressionstests),
Frontend **10/10**, `tsc`/Produktionsbuild sauber. Backend+React gestartet, Research und
Backtest/Trade-Navigation im Browser geprüft (0 Konsolenfehler); Pipeline zusätzlich per API end-to-end
belegt.

1. **Erste Periodenrendite** (`ReturnSeriesBuilder`): Nach Aggregation ging die Bewegung vom Startkapital
   zum ersten Periodenschluss verloren. Neu: expliziter **zeitbasierter** Startanker (`QuantEquityCurve.StartTime`
   aus den Engine-Metadaten) — **nicht** über Kapitalgleichheit (derselbe Wert kann nach Trades erneut auftreten).
   Erste Teilperiode wird ausgewiesen (`FirstPeriodFromStartCapital` + Hinweis). Sichtbar: Analyze zeigt nun
   **5 statt 4** Renditeperioden. Tests: `First_aggregated_period_is_measured_from_the_start_capital`,
   `First_period_is_not_dropped_just_because_it_ends_at_the_start_capital` (Round-Turn endet bei Startkapital →
   Rendite 0 bleibt erhalten), `Bar_frequency_keeps_the_first_bar_as_baseline`, `Daily_aggregation_via_builder_...`.
2. **Versuchsbudget & unveränderliche Historie** (`QuantApiService`, `JsonExperimentStore`): Kampagne wird gegen
   gesperrte Angaben geprüft (`CAMPAIGN_LOCKED_MISMATCH`); Versuche werden **vor** der Ausführung **atomar**
   reserviert (`ReserveTrialsAsync`, Budget alles-oder-nichts, parallel-sicher); eindeutige Run-Id ⇒ abgeschlossene
   Ergebnisse werden nicht überschrieben; Abbruch/Failed dauerhaft erfasst; Registerfehler sichtbar gemeldet.
   Per API belegt: Re-Run ⇒ 8 Versuche, zwei Run-Ids; Auswahlkriterium-Änderung ⇒ Ablehnung.
3. **Warmup ohne Wirkung** (`WarmupGuardStrategy`, neu): Dekorator reicht jede Kerze an die Strategie weiter
   (Indikator-Anlauf mit verfügbaren Daten), sperrt aber die **Ausführung** während des Warmups. Nachweis mit
   früh signalisierender Teststrategie (Engine: Entry Bar 1 ohne Warmup → Bar 4 mit Warmup 3).
4. **Doppelte OOS-Perioden** (`WalkForwardPlanner`): Bei `StepBars < TestBars` überlappen Testfenster; die
   Aufteilung wird jetzt nachvollziehbar **abgelehnt** (kein Doppelzählen, keine rückwärts laufenden Zeitstempel).
5. **Teilkerzen-Flags auf Teilausschnitten** (`BacktestApiService.RunEngine`): Leading/Trailing-Flags werden nur
   noch übernommen, wenn der Ausschnitt am echten Datenanfang/-ende anliegt; innenliegende Fenster behalten ihre
   vollständigen Randkerzen. Tests am `Data.EvaluatedBars`/`*PartialExcluded`.
6. **PBO-Zeitausrichtung & DSR-Grundlage** (`CandidateMatrixAligner`, neu; `QuantApiService`): Matrix wird je Fold
   **zeitstempelbasiert** (Schnittmenge) statt positional gekürzt; vorzeitige Abbrüche fallen sichtbar weg. DSR
   nutzt die **volle Kampagnenhistorie** aus dem Register; effektive Versuchszahl wird nur reduziert, wenn die
   Korrelationsbasis vollständig vorliegt, sonst konservativ. Per API belegt: „DSR-Versuchsgrundlage: 4 von 4 …
   der Kampagne …".
7. **Holdout-Schutz** (`JsonExperimentStore`, Endpoint `POST /api/quant/campaigns/{id}/holdout/consume`):
   Prüfen+Reservieren atomar unter einer Sperre (TOCTOU behoben, auch in `AddTrialAsync`); Verbrauch ist
   **einmalig** und an Kandidat/Konfiguration **gebunden**; kein „Nachsehen ohne Verbrauch". **Ehrliche Grenze:**
   der technische Schutz besteht aus reserviertem Holdout-Zeitraum + Leakage-Guard + einmaligem Verbrauch-Flag —
   keine umfassende organisatorische Garantie. Per API belegt: zweiter Verbrauch ⇒ `HOLDOUT_CONSUMED`.

Offene Punkte dieser Runde: Freigabe für Commit/Push von PR #7 steht aus; lokales `main` (`a18599f7`) weiter
veraltet ggü. `origin/main` (`6c9cc5f1`); Hindsight-Sync des Fix-Stands ausstehend (siehe unten).

## Nachprüfungsrunde PR #7 (2026-09-28, Team-Workspace-Übernahme) — uncommittet, wartet auf Freigabe

Übernahme vom bisherigen privaten Claude in den Team-Workspace. Repo, Branch `integrate/dashboard-backtest`,
HEAD `7ca36f58` und der uncommittete Working Tree (15 geändert + 4 neu) wurden gegen Git, Code und Tests
abgeglichen — deckungsgleich mit dem oben gemeldeten Fix-Stand. Kein Commit/Push/Merge. Drei offene
Nachprüfpunkte (A/B/C) bearbeitet:

**A. PBO — bei vorzeitigem Abbruch NICHT stillschweigend verkürzen (Code geändert):**
Bestätigt, dass die Zeitstempel-Schnittmenge des `CandidateMatrixAligner` bei einem vorzeitig abbrechenden
Kandidaten (Kapital ≤ 0 ⇒ `ReturnSeriesBuilder.ToReturnSeries` bricht die Reihe ab) die betroffenen Perioden
aus ALLEN Reihen entfernt. Der vorherige Stand berechnete PBO danach dennoch auf der gekürzten Basis (nur ein
Hinweis). **Neu:** `CandidateMatrixAligner.AlignByCommonTimestamps` liefert zusätzlich die Zahl verworfener
Perioden; neue Politik `CandidateMatrixAligner.PboBlockedReason(droppedPeriods, candidateErrors)`;
`QuantApiService.RebuildCandidateMatrixAsync` erfasst je Kandidat/Fold Abbrüche (Kapital ≤ 0) UND Fehler
(try/catch), `OverfittingAsync` meldet PBO dann **nachvollziehbar als nicht berechenbar** (`PboUnavailableReason`)
statt auf verkürzter Basis zu rechnen. PSR/DSR-Verhalten unverändert. Regressionstests in
`QuantValidationTests.cs`: `..._reports_dropped_periods...` (dropped=1) sowie drei `Pbo_is_(computable|blocked)_...`.

**B. Holdout — Reservierung vs. echte Auswertung (verifiziert; Grenze bleibt offen):**
`ConsumeHoldoutAsync` (Store + Service) prüft und reserviert atomar unter einer Sperre, ist einmalig und
parallel-sicher — getestet (`Parallel_holdout_consumption_succeeds_exactly_once` ⇒ genau 1 Erfolg;
`Holdout_consumption_is_one_shot_and_bound_to_a_reference`; Leakage-Guard). **Ehrliche, weiterhin OFFENE
Grenze:** Der Endpoint `POST /api/quant/campaigns/{id}/holdout/consume` setzt nur das gebundene
Reservierungs-Flag; es gibt **keine an diese Reservierung gebundene finale Holdout-Metrikberechnung**. „Zwingend
durch die Reservierung laufende Auswertung" ist damit technisch nicht gegeben, weil es (bewusst, kein neues
Feature ohne Auftrag) keinen Berechnungspfad gibt. Kein umfassender Schutz behauptet.

**C. Research-UI-Rücksprung — nicht reproduzierbar:**
Code geprüft (`Research.tsx`, `router.tsx`, `Layout.tsx`): Tab ist lokaler `useState`, keine `<form>`, kein
`navigate`/`window.location` bei Interaktion. Browser-Abnahme am laufenden Dev-Server (Prod-Build zusätzlich
grün): Direktnavigation `/research`, Tabwechsel (u. a. Overfitting hin/zurück), Job-Start bis Ergebnis
(**PBO 41,4 %**, 9 Kandidaten, 70/70 Kombinationen), Weg-/Rücknavigation `/backtest`↔`/research` — alles stabil,
kein Rücksprung, kein Tab-Reset, **0 Konsolenfehler**. Der frühere Effekt war vermutlich ein transientes
Vite-HMR-Artefakt (Windows) einer langlaufenden Dev-Session. Kein Codeänderungsbedarf.

Teststand dieser Runde: `dotnet build TradingBot.sln` grün; **.NET 602/602** (vorher 599; +3 PBO-Regressionstests);
Frontend **10/10** (`node --test`); `tsc -b && vite build` erfolgreich. Backend `:5034` und React `:5899` frisch
gestartet und geprüft. Working Tree unverändert im Dateiumfang (nur Inhalte in bereits geänderten/neuen Dateien:
`CandidateMatrixAligner.cs`, `QuantApiService.cs`, `QuantValidationTests.cs`).

## Finaler Holdout-Auswertungspfad implementiert (2026-09-29) — uncommittet, wartet auf Freigabe

Der zuvor als OFFEN gekennzeichnete finale Holdout-Auswertungspfad ist jetzt umgesetzt (Scope streng auf
diesen Pfad begrenzt, keine neuen Quant-Verfahren). **Kein Commit/Push/Merge** (Freigabe steht aus).

- **Dauerhafter Zustand + Zustandsmaschine:** neues Modell `HoldoutEvaluationRecord` (Registry) mit
  `HoldoutEvaluationStatus` Reserved→Running→Completed/Failed/Cancelled, eingefrorener Konfiguration
  (`HoldoutFrozenConfig`: Kampagne, Kandidat/Trial-Referenz, Strategie+Parameter, Instrument/Timeframe/
  Kapital/Menge/SL/TP, Kostenschnappschuss, Datenfingerabdruck, exakte Holdout-Grenzen, Warmup,
  Codeversion), Kennzahlen, Equity, Drawdown, Trade-Journal, Hinweise, Fehler-/Abbruchgrund.
- **Store (`IExperimentStore`/`JsonExperimentStore`):** `ReserveHoldoutEvaluationAsync` (atomar unter einer
  Sperre: prüft „nicht verbraucht", setzt den Verbrauch-Flag der Kampagne gebunden an die eingefrorene
  Konfiguration UND schreibt den Reserved-Satz), `GetHoldoutEvaluationAsync`, `UpdateHoldoutEvaluationAsync`
  (setzt den Verbrauch nie zurück). Persistiert unter `artifacts/quant/holdout/<campaignId>.json`
  (gitignoriert) → **neustartsicher**. Der frühere `store.ConsumeHoldoutAsync` bleibt inkl. seiner Tests.
- **Service (`QuantApiService`):** `EvaluateHoldoutAsync` friert die Konfiguration ein, validiert VOR der
  Reservierung (Confirm, Kandidat vorhanden, Strategie/Parameter vollständig, Datenfingerabdruck == gesperrter
  Kampagnen-Datenbezug, Holdout-Fenster in den Daten lokalisierbar, Kandidat gehört zur Kampagne), reserviert
  atomar und startet den Lauf als `QuantJobManager`-Job (Fortschritt/Abbruch/Laufzeitgrenze). Wiederholter/
  paralleler Request ⇒ vorhandener Zustand, KEIN neuer Lauf. `RunHoldoutEvaluationAsync` bewertet
  ausschließlich den Holdout-Zeitraum, nutzt Warmup nur aus früheren Daten (WarmupGuard blockt Trades im
  Warmup, keine Warmup-Perioden in den Kennzahlen), speichert Ergebnis dauerhaft; Fehler/Abbruch ⇒
  Failed/Cancelled, **keine automatische Freigabe**. `GetHoldoutAsync` liefert Available/Reserved/Running/
  Completed/Failed/Cancelled/ConsumedNoResult/NoHoldout (Alt-Verbrauch ohne Ergebnis wird ausdrücklich
  angezeigt, nicht zurückgesetzt).
- **Endpunkte:** `GET /api/quant/campaigns/{id}/holdout`, `POST …/holdout/evaluate`. Der frühere reine
  `POST …/holdout/consume` ist **deaktiviert** (`HOLDOUT_CONSUME_DISABLED`) → kein zweiter, widersprüchlicher
  Verbrauchspfad. Holdout-Ergebnisse werden als SEPARATER Satz geführt (kein Trial) → gelangen NICHT in
  Trainingsauswahl, PBO-Kandidatenmatrix oder DSR-Versuchsgrundlage.
- **Dashboard (`/research` → Tab „Holdout"):** Kampagnen-/Kandidatenauswahl, reservierter Zeitraum,
  ausdrückliche Verbrauchs-Bestätigung vor der Erstauswertung, Fortschritt/Status, dauerhaft abrufbares
  Ergebnis mit Equity-/Drawdown-Chart (wiederverwendet) und Trade-Journal, deutlich von Training/OOS
  getrennt; nach Reservierung/Verbrauch keine erneute Startmöglichkeit (Backend erzwingt das unabhängig).

**Tests:** neue `HoldoutEvaluationTests` (8) — echter Servicepfad mit deterministischen synthetischen
OHLC-Daten bis zum gespeicherten Ergebnis (unabhängige Gegenrechnung NetProfit == Σ Trade-NetPnL), zwei
parallele Starts ⇒ genau ein Lauf, Wiederholung/Reload nach „Neustart" ⇒ keine Neuberechnung, Fehlschlag
nach Reservierung ⇒ dauerhaft, keine Freigabe, abweichender Datenfingerabdruck/Kandidat/Confirm ⇒ Ablehnung,
kein Look-ahead/keine Vermischung, Holdout bleibt aus dem Versuchsregister. **.NET 617/617 grün**
(609→617), Frontend **10/10**, `tsc + vite build` erfolgreich, `dotnet build` 0 Fehler.

**Browser-Abnahme (synthetische Demo-Kampagne `holdout-ui-demo`, Sierra-Daten):** Kandidatenwahl →
Bestätigung → Auswertung → Ergebnis (Completed, Net −314,36, Max-DD 314,36, 12 Trades, 176 Holdout-Bars,
Warmup 50), Equity/Drawdown-Chart + Journal gerendert, **0 Konsolenfehler**; nach Verbrauch keine
Start-Controls mehr; erneuter Request ⇒ AlreadyExisted (kein neuer Lauf); alter Consume-Endpunkt
abgelehnt; Trial-Register unverändert (nur `walkforward`).

**Verbleibende Grenzen:** Der Live-Fortschritt nutzt den In-Memory-`QuantJobManager`; nach einem Neustart
mitten im Lauf bleibt ein Satz im Zustand `Running` (bewusst KEINE automatische Freigabe/Wiederholung) —
maßgeblich ist der dauerhaft gespeicherte Satz. Die Browser-Abnahme lief mit einer synthetischen
Demo-Kampagne (kein echter Forschungs-Holdout verbraucht). Datenquelle der Auswertung muss dem gesperrten
Kampagnen-Datenbezug entsprechen (per Fingerabdruck erzwungen).

## Aktuelle Nutzerentscheidung (Vorrang vor älteren Notizen)

- **Tick-Replay-Weiterentwicklung pausiert.** Priorität: **OHLCV-Backtesting im React-Dashboard `dashboard/`**, bestehende Engine-Funktionen wiederverwenden.
- Die chartzentrierte Backtest-Oberfläche wurde vom Nutzer geprüft und für diesen Arbeitsschritt **freigegeben**.
- **Nächster Schritt:** fachliche Prüfung der OHLC-Backtests (keine Strategieoptimierung ohne Auftrag).
- Keine echten Orders, keine Broker-/Marktdaten-Calls; **Rithmic bleibt deaktiviert** (`Rithmic:Enabled=false`, `/api/rithmic/connect` → 503).

## Vorhanden

- **OHLC-Engine** `src/TradingBot.Backtesting/Ohlc/` (Execution-frei): bar-basiert, deterministisch; Trades mit `StopLossPrice`/`TakeProfitPrice`; Equity je Bar realisiert, `OpenPnL` nur als Mark-to-Market-Anzeige.
- **Backend-API** (DevDashboard, `http://localhost:5034/api/backtest`): `strategies`, `instruments`, `data-sources` (mit Standard-Ausschnitt), `POST candles` (nur Kerzen, Von/Bis), `POST run` (Backtest + CostProfile).
- **React-Backtest-Seite** (`http://127.0.0.1:5899/backtest`): großer Chart im ersten Bildschirm, Werkzeugleiste, einklappbare Einstellungen, Journal neben dem Chart, Übersicht vs. Bar-Replay (ohne Zukunftsdaten), Trade-Navigation mit Entry/Exit + SL/TP, Auswertung in Tabs. Session-Spalte auf `/backtest` standardmäßig eingeklappt.
- Datenquelle lokal: Sierra-Tickdatei `A:\Projects\MARKET DATA\MESM26-CME.txt` → einmalige Aggregation echter Zeitkerzen aus **Last**-Preisen (High/Low der Datei sind Ask/Bid, nicht Handelsextreme). Standard-Ausschnitt ab 2026-06-12 13:30 UTC, 1,5 Mio. Rohzeilen ≈ 884 5-Min-Bars (~2 s).

## Ausführungsannahmen (OHLC-Engine)

- Kein Look-ahead: Signal am Bar-Schluss → Ausführung am OPEN des Folge-Bars.
- Gap-Fills nach Ordertyp: Stop → Market zum OPEN mit nachteiliger Slippage (Long Open − Slip, Short Open + Slip); Take-Profit = Limit, Preisverbesserung zum OPEN, nie schlechter als die Grenze (keine adverse Slippage auf Limit).
- SL und TP in derselben Kerze → konservativ Stop-Loss, als mehrdeutig markiert.
- **Simulationsannahme „OppositeSignal vor Schutzorder am OPEN":** ein am Vorabend erzeugtes Gegensignal wird am nächsten OPEN vor den intrabar-Schutzorders ausgeführt. Das ist eine gesetzte, deterministische Modellkonvention. Sie ist für die geprüften Fälle preisneutral — namentlich, wenn Gegensignal und ein am selben OPEN greifender Gap-Stop dieselbe Position schließen (beide füllen am OPEN ± Slippage). Das gilt **nicht pauschal** für jede Schutzorder-/Gap-Konstellation (z. B. Stop, der erst intrabar griffe) — dort ist die Priorisierung eine bewusste Modellwahl mit möglichem Ergebnisunterschied. Folge in beiden Fällen: jede Position wird genau EINMAL geschlossen; beim Drehen werden Entry/SL/TP der neuen Position neu gesetzt (keine Alt-Order-Leiche).
- Slippage nur im Fill-Preis von Market-Orders (kein Doppelabzug); Gebühren aus Profilen.
- Offene Position am Datenende → Zwangsschluss `EndOfData`. Unvollständige Randkerzen standardmäßig ausgeschlossen.

## Teststand (dem geprüften Stand zugeordnet)

Committeter Stand `5a36d952` (Engine/Dashboard): **.NET 477/477**, `npm test` 6/6.
Mit dem uncommitteten Quant-Ausbau (2026-09-27): **.NET 581/581 grün**, `npm test` **10/10 grün**,
`tsc --noEmit` fehlerfrei, `dotnet build TradingBot.sln` erfolgreich.

- **.NET:** 477/477 grün (`dotnet test tests/TradingBot.Tests/TradingBot.Tests.csproj`), Stand 2026-09-26 inkl. Gap-Stop-Slippage + Referenzfälle
- **React:** Build `tsc -b && vite build` erfolgreich; `npm test` (node --test) 6/6 grün
- **Browser-Abnahme** nach vollem Reload bei 1366×768 und 1920×1080: alle Schritte bestanden, 0 Konsolenfehler (Chart sofort sichtbar, echte Kerzen ohne Strategielauf, Replay vor/zurück/Play/Reset/Regler, Backtest 51 Trades = API, Trade-Auswahl Entry/Exit/SL/TP = API, Replay-Kennzahlen = Engine)

### Fachliche OHLC-Prüfung (2026-09-26)

- **Unabhängige Referenzfälle** (MES-artige Werte, Sollwerte HAND berechnet) in `OhlcEngineReferenceCasesTests.cs`: Long/Short inkl. PointValue×Menge/Gebühren/Slippage, Stop-Gap (beide Richtungen, jetzt mit Slippage), TP-Limit-Gap, SL&TP in einer Kerze, Entry+Exit in einer Kerze, OppositeSignal-Vorrang + Einmal-Schließung, Aggregat-Abstimmung mit separater Nachrechnung.
- **Referenzlauf MES 2026-06-12→06-17** (884 Bars, 51 Trades) unabhängig gegengerechnet: 0 Abweichungen je Trade (Entry/SL/TP/Exit/Gross/Fees/Net); Σ Net = NetProfit = **−524,78**; Initial+Net = FinalEquity **9475,22**; Gebühren 39,78 = 51×0,78; Slippage nicht doppelt; **Max-Drawdown 536,22**; PF 0,5659; realisiert vs. offen (MtM) sauber getrennt. API = Journal = CSV.
- **Gap-Stop-Slippage-Fix** ändert diesen Lauf NICHT (0 Gap-Stops im Fenster) — NetPnL/Drawdown unverändert; Wirkung durch RC4/RC4S getestet.
- **Trade #6 ExitBar = 90** (nicht 98): EntryBar 83 = Fr 2026-06-12 20:25, dann 6 Freitags-Bars (84–89 bis 20:55), Wochenend-Lücke (keine leeren Bars), ExitBar 90 = So 2026-06-14 22:00 (Globex-Reopen, TP-Gap). Der Sierra-Ladepfad ist für eine Anfrage ohne „Bis" seit `00a85e1d` unverändert (`BuildFileFrom(..., toUtc: null)`), die Bar-Indizes also identisch; das frühere „Bar 98" war ein Formulierungsfehler im Prosatext (die Daten/Automatikprüfung zeigten durchgehend 90).
- **.NET: 477/477 grün** (inkl. der neuen Referenzfälle). Kein Fehler nachgewiesen außer der bewusst umgesetzten Gap-Stop-Slippage-Erweiterung.

## Quant-Research-Plattform (2026-09-27, uncommittet)

Details und Methodenfestlegungen: **`docs/QUANT_RESEARCH.md`**.

- **Neues Projekt `src/TradingBot.Quant`** (referenziert Domain/Core/Backtesting, **nicht** Execution):
  Renditereihen + Kapitalbasen (realisiert vs. gesamt inkl. Mark-to-Market abzüglich Glattstellungskosten),
  Datenqualitätsprüfung, persistentes Versuchs-/Kampagnenregister mit Datenfingerabdruck (SHA-256),
  Kennzahlen mit Methode/Eingaben/Grenzen, Benchmarkadapter mit Beta/Alpha/IR samt Standardfehlern,
  Walk-forward (rollend/verankert) mit Purging/Embargo/Warmup/Holdout, Monte Carlo (Permutation,
  Moving-Block-, stationärer Bootstrap, gemeinsames Resampling), Stresstests, PBO über CSCV, PSR, DSR,
  Paper-Einträge sowie getrennte Generator-/Evaluator-Schnittstellen.
- **Backend-API** `http://localhost:5034/api/quant`: `status`, `benchmarks`, `analyze`,
  `jobs/{walkforward|montecarlo|robustness|overfitting}` (Fortschritt, Abbruch, Laufzeitgrenze 10 min),
  `campaigns`, `trials`, `papers`.
- **React-Seite** `http://127.0.0.1:5899/research` mit den Bereichen Übersicht · Benchmark ·
  Walk-forward · Monte Carlo · Robustheit · Overfitting · Experimente. Session-Spalte dort (wie auf
  `/backtest`) standardmäßig eingeklappt.
- **Ablage:** Register unter `artifacts/quant/` (gitignoriert), Benchmark-CSV unter
  `data/benchmarks/` (gitignoriert, README vorhanden).
- **Querprüfung gegen die verifizierte Engine:** realisierter Max-Drawdown **536,22** und
  Netto-PnL **−524,78** des Referenzlaufs werden über die neue Auswertungsschicht exakt reproduziert.
- **Erzwungene Regeln:** Kampagne (Budget, Suchraum, Kriterium) wird VOR der Suche gespeichert und
  gesperrt; Holdout ist gegen Leakage geschützt und nach einmaliger Auswertung verbraucht;
  Holdout-Kennzahlen erreichen den Generator nicht; negative/fehlgeschlagene/verworfene Versuche
  bleiben erfasst.

## Grenzen / offene Punkte

- Nur SMA-Crossover als Referenz-/Teststrategie (keine Edge); Kostenprofile nur `*.example.json`.
- **Datenbestand zu kurz für belastbare Quant-Aussagen:** der lokale Ausschnitt umfasst ~5 Tage
  (884 5-Min-Bars). Auf Tagesbasis entstehen dadurch 4 Renditeperioden — die Plattform meldet das
  und rechnet nichts schön, aber Sharpe/CAGR/PBO sind damit nicht belastbar.
- **Kein Benchmark hinterlegt:** ohne Datei in `data/benchmarks/` gibt es keinen S&P-500-Vergleich —
  es wird bewusst keine Ersatzkurve erzeugt.
- **SPA/Reality Check und CPCV** sind bewusst noch nicht implementiert (eigene Bausteine).
- Effektive Versuchszahl für DSR wird heuristisch aus Kandidatenkorrelationen geschätzt — als
  Annahme gekennzeichnet, nicht Teil der PSR/DSR-Originalquellen.
- Replay-Wert „Offen (MtM)“ ist brutto ohne Exit-Kosten; Wochenend-Lücken werden auf der Kategorie-Zeitachse gestaucht.
- Gap-Stop nimmt über den Open hinaus genau 1 konfigurierte Slippage-Distanz an (keine tiefenabhängige Modellierung).
- Orderflow-Features (Footprint, Delta, Imbalance) mit reinem OHLC bewusst nicht verfügbar.
- Push/Merge nach `main` offen (Freigabe nötig).
- Vite-Dev-Server kann unter Windows Dateiänderungen verpassen → bei Zweifel neu starten.

## Hindsight / CodeMunch

- **Hindsight (2026-09-26):** Die Prüfrunden-Übergabe ist in der Bank `FuturesOrderflowBot` gespeichert — Dokument **`4b94247d-ccf5-4163-bac0-849a4ba6b22a`** (context `project-handoff-current`, `state: valid`). Dieses Dokument entstand VOR den Commits und nennt daher noch „uncommitted / HEAD 54adb9e1".
- **AUSSTEHENDE Hindsight-Synchronisierung:** Das Nachtragen der Commit-Hashes (c32ab819, 32e56457, 4c928eb2; HEAD 4c928eb2) in Hindsight scheiterte am 2026-09-26 an einem Kontingentfehler (HTTP 429, Tageslimit). Keine Retry-Schleife. Maßgeblich sind bis dahin diese Datei und die Git-Historie; die Hashes bei nächster Gelegenheit in Hindsight nachtragen. Frühere Übergaben: 2026-09-26 02:00 (`4b94247d…`), 2026-09-25 (`fe88dde9…`).
- **Hindsight (2026-09-26, später am Tag):** Übergabe nach dem Push gespeichert — Dokument **`1aba4910-6788-40f9-b396-7c466a086cc5`** (Branch gepusht, Draft-PR #6, Teststand 477).
- **Hindsight (2026-09-27, erster Versuch):** Das Speichern meldete HTTP 429, hat aber **teilweise** funktioniert — Dokument **`f63ee306-db35-48a3-8cbc-5b58e236ae62`** existiert und beschreibt den Quant-Ausbau als *uncommittet*. Diese Angabe ist seit den Commits **überholt**.
- **AUSSTEHENDE Hindsight-Synchronisierung (2026-09-27):** Das Nachtragen von **Commit-Hashes, PR #7 und dem gemergten PR #6 / neuen `origin/main`** scheiterte erneut an HTTP 429 (Tageslimit der Gemini-Free-Tier-Extraktion). **Keine Retry-Schleife.** Maßgeblich sind bis dahin diese Datei, `docs/QUANT_RESEARCH.md` und die Git-Historie; bei nächster Gelegenheit in Hindsight nachtragen.
- **AUSSTEHENDE Hindsight-Synchronisierung (2026-09-28):** Das Speichern der **Review-Fix-Runde zu PR #7** (sieben behobene Befunde) scheiterte erneut an HTTP 429 (Tageslimit der Gemini-Free-Tier-Extraktion, Limit 20/Tag). **Keine Retry-Schleife.** Maßgeblich sind bis dahin diese Datei und `docs/QUANT_RESEARCH.md`; bei nächster Gelegenheit nachtragen.
- **AUSSTEHENDE Hindsight-Synchronisierung (2026-09-28, Nachprüfungsrunde / Team-Workspace):** Recall der Bank `FuturesOrderflowBot` gelang (letzter Schreibstand dort 2026-09-26; die Fix-Runde 2026-09-27/28 fehlt weiterhin — Hindsight ist also veraltet, wie erwartet). Der kompakte `sync_retain` der Nachprüfungsrunde scheiterte erneut an **HTTP 429** (Gemini Free-Tier, 20/Tag). **Speicherversuch, NICHT bestätigt.** Keine Retry-Schleife. Maßgeblich bleiben diese Datei, `docs/QUANT_RESEARCH.md` und die Git-Historie.
- **Speicherstatus-Prüfung (2026-09-28, ausdrücklicher Nachtrag): Speicherung fehlgeschlagen; bei anschließender Lesekontrolle keine neue Übergabe abrufbar. Interne Teilverarbeitung nicht abschließend nachgewiesen.** `list_documents` zeigt unverändert 15 Dokumente, neuestes `a229ed0d` (2026-09-26 22:09, event 2026-09-27, committeter PR-#7-Stand, 581 Tests). Weder die Fix-Runde noch die Nachprüfungsrunde sind als Dokument abrufbar; auch nach dem erneut fehlgeschlagenen `sync_retain` ist keine neue Übergabe/keine neue memory_unit lesbar. Ob serverintern eine Teilverarbeitung stattfand, lässt sich von außen nicht abschließend belegen — „keine neuen Dokumente sichtbar" beweist das nicht. Der Fehler betrifft die Gemini-Fakten-Extraktion. Fehlerdetails laut API-Antwort: Anbieter Google `generativelanguage.googleapis.com`, Modell `gemini-3.8-flash`, Metrik `generate_content_free_tier_requests` / quotaId `GenerateRequestsPerDayPerProjectPerModel-FreeTier`, quotaValue **20** (pro Tag/Projekt/Modell, Free-Tier, location „global"); `RetryInfo.retryDelay` ~13 s = generischer Backoff-Hinweis, **kein** bestätigter Tages-Reset. Konkrete Ursache laut Meldung: das Free-Tier-Tageslimit der Gemini-Anbindung ist erreicht — Quota/Abrechnung des verwendeten Google-Projekts prüfen. Keine Anbieter-/Modell-/Key-/Billing-Änderungen vorgenommen. Nachtragen nach Quota-Reset.
- **CodeMunch (2026-09-28, Nachprüfungsrunde):** `jcodemunch_guide` + `resolve_repo` genutzt; nach den Änderungen `index_folder` neu aufgebaut: **409 Dateien, 6118 Symbole** (vorher 405/6037) — `CandidateMatrixAligner`, `WarmupGuardStrategy` und die neuen Tests sind jetzt enthalten.
- **CodeMunch (2026-09-28):** Session-Statistik gelesen (persistiert 3139 gesparte Tokens, 15 Task-Runs). Der Index vom 2026-09-27 ist maßgeblich; die neuen Dateien (`WarmupGuardStrategy`, `CandidateMatrixAligner`) sind noch nicht indiziert (Re-Index bei nächster Gelegenheit).
- **CodeMunch-Index** am 2026-09-27 per `index_folder` neu aufgebaut: **405 Dateien, 6037 Symbole** (vorher 363/4964) — `TradingBot.Quant` und die Research-Seite sind jetzt enthalten.

## Betrieb (lokal, Simulation-only)

```bash
dotnet run --project src/TradingBot.DevDashboard/TradingBot.DevDashboard.csproj --launch-profile http   # Backend :5034
npm --prefix dashboard run dev                                                                          # React :5899
```

## Was auf keinen Fall geändert werden darf

- Keine Broker-API / Live-Execution ohne explizite Freigabe; keine Secrets committen.
- Strategy erzeugt nur `TradeSignal`; RiskManager fail-closed ohne Execution-Referenz; Dashboard/Research referenzieren `TradingBot.Execution` nicht (per Test abgesichert).
- Kein Fake-Orderflow; keine erfundenen Kurse/Trades; keine hardcoded Fees/TickValues.
- Keine Order-/Buy-/Sell-Buttons im Dashboard; keine Roh-Marktdaten committen.

## Historie (abgeschlossen)

Phasen 1–12C (Core, MarketData, Tick-Backtest, Exit-aware Risk, Paper Trading, Strategy Framework, Orderflow-Template, Data Import, Research Analytics), Research Dashboard, Sierra-Streaming-Import, Tick→OrderFlow-Aggregation und Blazor-Replay-Visualizer (Tick-/Intrabar-Replay, jetzt pausiert).

## Nächster Prompt für eine neue Session

> Lies CLAUDE.md, diese Datei und `docs/QUANT_RESEARCH.md`. Prüfe Branch, HEAD und Working Tree.
> Der Quant-Ausbau (Projekt `TradingBot.Quant`, `/api/quant`, Seite `/research`) ist uncommittet und
> wartet auf Freigabe. Danach sinnvoll: längere Datenhistorie bereitstellen, echte Kostenprofile
> hinterlegen, S&P-500-Total-Return-CSV nach `data/benchmarks/` legen; erst dann SPA/Reality Check
> und CPCV als eigene Bausteine. Kein Push/Merge ohne Freigabe, Rithmic bleibt deaktiviert.
