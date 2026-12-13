# CODEX_HANDOFF – Projektstand für einen unabhängigen zweiten Researcher

> Für ChatGPT/Codex oder jeden Menschen, der ohne Vorgespräch einsteigt. Wird nach jedem größeren Forschungsauftrag aktualisiert.
> Stand: **2026-12-13**, Branch `feature/project-alpha-research-lab` (Basis `main` 20731f02). Sprache des Projekts: Deutsch.

## 0. Neu: PROJECT ALPHA III (13.12.2026, Branch `research/alpha2-pair`)

- Paket für den Abgleich: `ALPHA3_PAIR_CLAUDE.zip` (README, REGISTER, RESULTS, CROSS_VALIDATION, CSVs mit Schlüsseln, manifest.json, SHA256SUMS).
- Ergebnisse: `docs/alpha/ALPHA3_RESULTS.md`. Vorwärtsregister ALPHA3-SHADOW-01: `docs/alpha/ALPHA3_FORWARD_REGISTER.md`.
  - P0 B/R0 läuft weiter; P1 Short-only nur virtuell. Freeze 13.12.2026 16:00 UTC.
- Euer Paket ALPHA2_PAIR_CODEX wurde abgeglichen:
  - decisions identisch.
  - accounts: 4.291 Zeilen andere Definition (D1 leer vs. weitergetragen, D2 Puffer vor/nach EOD-Trailing).
  - 0 Implementierungsfehler. Details: `docs/alpha/ALPHA3_CROSS_VALIDATION.md`.

## 1. Was ist das?

**FuturesOrderflowBot** – C#/.NET-8-Forschungsplattform für Intraday-Futures (primär **MNQ**) mit React-Dashboard. Ziel: eine nach Gebühren,
Slippage, Drawdown und Out-of-Sample robuste Orderflow-/Quant-Edge – für Prop-Firm-Evaluationen (Lucid) und Funded-Konten.
**Research/Simulation only.** Einzige Ausnahme: ein lokaler ATAS-Demo-Adapter, der ausschließlich an einen eindeutig erkannten ATAS-**Simulator**
Orders senden darf (nie Prop-/Echtgeldkonten, nie automatisch scharf).

## 2. Harte Regeln (nie brechen)

- Keine Live-Execution, keine Broker-Order-API, keine Secrets/Zugangsdaten anfassen oder committen.
- **Keine Marktdaten ins Repo** (`.txt`, `.scid`, `.csv`, Parquet, Footprints). Forschungsdaten liegen lokal (`FOB_ALPHA_HOME`).
- Gebühren, Tickwerte, Risiko: nur aus `config/` (nichts hartkodieren).
- Strategie erzeugt nur Signale; `RiskManager` entscheidet fail-closed; nur `OrderManager` baut Orders. Dashboard/Research referenzieren nie `TradingBot.Execution`.
- **Kein Fake-Orderflow:** fehlen echte Bid/Ask-Daten → `InsufficientData`, nichts erfinden.
- **B/R0 (installierte Demo-Strategie) nicht verändern.** Forschung nur in eigenen Projekten/Branches.
- Kein Commit/Push ohne Freigabe des Nutzers; kein Force-Push.

## 3. Daten

448 Sessions MNQ, 2026-01-02 … 2026-11-24: **London 08:00–11:00** (Europe/London) und **New York 09:30–12:00** (America/New_York), jeweils
1m-OHLCV + 1m-Footprint (Bid/Ask-Volumen je Preis und Minute). Keine Ganztagsdaten, keine echte Tickreihenfolge (nur 1 Session echte Ticks),
keine Optionsdaten, kein Orderbuch-Verlauf. Datenlücken: NY 2026-02-20, 03-19, 11-19, 11-20, 11-23, 11-24.
**Alle 448 Sessions sind vielfach untersuchte Forschungshistorie – kein Holdout.** Echte neue Prüfdaten entstehen nur durch neue Aufnahmen
(Tick-Recorder in ATAS, siehe `docs/NASDAQ_FULLDAY_TICKS.md`). Portables Paket: `docs/alpha/RESEARCH_EXPORT.md`.

## 4. Referenzstrategien (Benchmarks)

| Name | Regel (Kurz) | Ergebnis (1 MNQ, 1 Tick) |
|---|---|---|
| **NY POC Reaction V1** | Reaktion am Volumen-POC der NY-Session des Vortags (Berührung + Rückeroberung oder Durchbruch + gehaltener Rücktest), Entscheidung am 1m-Schluss, Market, struktureller Stop, Ziel 2R | 142 Trades, +3.880,74 USD (0,39 USD/Seite), +3.849,50 (0,50), PF 1,87 |
| **OIP-P** | Eröffnungsimpuls → Rücksetzer → Bestätigungskerze in Impulsrichtung, ohne Deltafilter | 34 Trades, +852 USD |
| **B/R0** | V1 + OIP-P (OIP-P nur vor einem V1-Einstieg am Tag), 3 MNQ fest, max. 1 Position | 172 Trades / +4.386 USD (1 MNQ); LucidFlex 50K: Tag 30 15/165, Tag 60 81/165, fair60 59/129 bestanden |

Code: `src/TradingBot.Application/Strategies/Research/Br0Core.cs` (Signale, per Paritätstest = Referenzpfad), ATAS-Adapter `research/atas-demo-strategy`.

## 5. PROJECT ALPHA – Forschungsplattform (neu)

| Baustein | Ort |
|---|---|
| Engine (Signale → Ausführung → Tagessteuerung → Kennzahlen → Lucid-Konten) | `src/TradingBot.Alpha/` |
| Konfiguration je Versuch (`AlphaSpec`: Strategie, Session, Richtung, Stop-/Zielmodell je Richtung, Break-even, Zeitlimit, Größe, Gebühr, Slippage, Lucid-Profil, Seed) + Hash aus Code-/Daten-/Konfig-/Kosten-/Simulationsversion | `AlphaSpec.cs` |
| Registry aller Versuche (SQLite, inkl. verworfener) | `AlphaRegistry.cs`, Datei `<FOB_ALPHA_HOME>/alpha.db` |
| Statistik: Permutation, Holm, BH, PBO (CSCV), White Reality Check, Deflated Sharpe | `AlphaStats.cs` |
| CLI (ohne Dashboard/LLM): `repro`, `study <ID>`, `bench`, `export`, `status`; Pause/Stopp über `control/PAUSE`, `control/STOP` | `src/TradingBot.AlphaLab/` |
| Vorab registrierte Studien (Hypothese, Suchraum, Auswahlregel – nach Registrierung unveränderlich) | `src/TradingBot.AlphaLab/Studies.cs`, `runs/<ID>/prereg.json` |
| Forschungsinventar (120 frühere Varianten) und Lücken | `docs/alpha/RESEARCH_INVENTORY.md`, `docs/alpha/RESEARCH_GAPS.md`, `research/alpha/inventory/*.json` |
| Research-Export (Parquet + Python-Referenzlauf) | `research/alpha/export/` |

**Reproduktion (Pflicht vor neuer Forschung):** `dotnet run --project src/TradingBot.AlphaLab -- repro` → alle Referenzwerte exakt
(Kandidaten Trade für Trade = Lauf e30-20261210-192233, Konten je Start = e60-20261211-011303).

## 6. Ergebnisse bisher (PROJECT ALPHA)

- **ALPHA-001 Richtungsasymmetrie** (54 Versuche): Short verdient bei allen drei Familien deutlich mehr (B/R0: Long 87 Trades +300 USD,
  Short 86 Trades +4.553 USD). Der Unterschied ist nach Holm-Korrektur **nicht signifikant** (bestes Holm-p 0,09). **Kein Kandidat** nach den
  registrierten Kriterien (u. a. schlägt keine Ein-Richtungs-Variante die beidseitige).
- **ALPHA-002 Stop-/Ziel-Fläche** (5.415 Versuche): einziger Forschungskandidat B/R0 mit 3× ATR14-Stop und Ziel 2,5R – Gesamtergebnis praktisch
  gleich wie Strukturstop/2R (4.432 vs. 4.386 USD), im Training schlechter, Reality Check p 0,064, Deflated Sharpe ≈ 0 → **keine belastbare Verbesserung**.
  Gewinner haben im Median 0,42R und im P90 0,84R Gegenbewegung; im Mittel 1,3R MFE gegenüber 0,3R realisiert.

- **ALPHA-003 Positionsgröße/Lucid** (252): V1 5 MNQ Flex und 4 MNQ Pro sind Forschungskandidaten gegenüber V1 3 MNQ, aber V1 5 MNQ Flex (60 bestanden−verloren
  bis Tag 60, fair60) ≈ installierte B/R0 3 MNQ Flex (59). Keine B/R0-Größe ist robust besser als 3 MNQ.
- **ALPHA-006 Funded-Monte-Carlo** (Block-Bootstrap ganzer Handelstage, 4.000 Pfade): B/R0 3 MNQ Flex – bestanden bis Tag 60 33,8 % (historisch 45,7 %),
  Funded-Auszahlung bis Tag 120 Median 1.935 USD (P5 0 / P95 5.984), Monate ≥ 1.400 USD 16,7 %. Evaluationsgebühr nicht abgezogen.
- **ALPHA-008 breite Suche** (10.003 LHS-Versuche): kein Kandidat; Reality Check p 0,079, PBO 0,18. Wiederkehrende Region B/R0 mit ATR-Stop 2,2–2,75× / Ziel 2–5R
  ist nur eine Hypothese für einen Vorwärtstest.
- **ALPHA-004** (37 Literatur-Mechanismen, 21 Familientests): 0 bestätigt nach Holm, 12 blockiert durch Daten. **ALPHA-007** (46 Merkmale, 270 Tests): 0 nach Holm/BH.
  Code: `research/alpha/infocontent/` (Python auf dem Research-Export).
- Lucid-Regeln am 2026-12-13 offiziell geprüft (`docs/alpha/FUNDED_RESULTS.md`); offen: Basis der LucidPro-Scale-DLL.
- Alle Details: `docs/alpha/EVALUATION_RESULTS.md`, `docs/alpha/PROJECT_ALPHA.md`.

## 6b. PROJECT ALPHA II (Branch research/alpha2-pair)

- Register `docs/alpha/ALPHA2_PAIR_REGISTER.md`, Ergebnis `docs/alpha/ALPHA2_RESULTS.md`, Literatur `docs/alpha/ALPHA2_LITERATURE.md`.
- Austauschformat ALPHA2-PAIR-01: `decisions.csv` (eine Zeile je Ursprungssignal × Variante × Ticks, Gründe direction/busy/v1_day/v1_session/v1_side/close_out/gap/invalid_stop/other),
  `accounts.csv` (Status passed/lost/blocked/open/missing am Stichtag), `summary.csv`. Team CLAUDE rechnet mit `AlphaLab pair` bzw. `cash`.
- Für den Abgleich zuerst P0 Trade für Trade gegen `trades_br0_fee050_slip{1,2}.csv` prüfen; bei Abweichung die erste abweichende Entscheidung isolieren, keine Parameter anpassen.

## 7. Wie arbeiten

1. `git status`, `git log --oneline -3`; Übergabe `docs/HANDOFF_CURRENT_STATE.md` (oberster Abschnitt) lesen.
2. `dotnet build && dotnet test`; Dashboard `cd dashboard && npm test && npm run build`.
3. Neue Hypothese = neue Studie mit neuer ID in `Studies.cs` (Hypothese, Suchraum, Maximalzahl, Auswahlregel, Validierung VOR dem Lauf).
   Auswahl nur auf Trainingsdaten; jede verworfene Variante bleibt in der Registry; nie Regeln nachträglich ändern.
4. Ergebnisse ehrlich berichten: „Forschungskandidat“ ≠ „belastbar“. Ohne neue ungesehene Daten gibt es keinen echten Holdout.

## 8. Offene Punkte

- Literaturbibliothek (`docs/alpha/PAPER_LIBRARY.md`, 1.863 Datensätze, 37 Mechanismen) – Mechanismen ALPHA-004 und Indikatoren ALPHA-007 gerechnet, ohne belastbaren Fund; blockierte Mechanismen brauchen Kalender-, Options- oder Ganztagsdaten.
- Portfolio (ALPHA-005) erst sinnvoll, wenn neue positive Familien existieren; ML (Phase 9), Hansen SPA, rollierende WFA, Bayes-/evolutionäre Suche nicht umgesetzt.
- Bestätigungsstudie auf Vorwärtsdaten (nach 24.11.2026) vorab registrieren – einzige Möglichkeit für einen echten Holdout.
- Persönliche Orderflow-Strategie (POI → Reaktion → Pullback → Absorption → Delta-Flip → Fortsetzung) braucht echte Ticks für 4RxV.
- Ganztags-Ticks aufnehmen (Asia, Power Hour, Overnight sind ohne Daten nicht untersuchbar).
