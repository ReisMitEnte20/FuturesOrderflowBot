# P0 REFERENCE MAP – woher die Referenzzahlen kommen und wie man sie reproduziert

Stand 2026-12-15. Nur gelesen. Alle Zahlen in diesem Dokument habe ich **selbst aus den gespeicherten Ledgern nachgerechnet**
(Python über `F:\FOB-Alpha\export-staging\reference\*.csv` und `F:\FOB-Alpha\runs\ALPHA2-PAIR-01\summary.csv`). Letzter gespeicherter
`repro`-Lauf: `F:\FOB-Alpha\runs\repro-latest.json` (2026-12-13T03:08:44Z, `AllOk = true`, 8 Checks). Neu ausgeführt habe ich nichts.
Forschungsordner: `F:\FOB-Alpha` (gesetzt in `%APPDATA%\FOB\alpha-local.json` → `{"home":"F:\\FOB-Alpha"}`; Vorrang hat die Umgebungsvariable
`FOB_ALPHA_HOME`, Auflösung in `src/TradingBot.Alpha/AlphaHome.cs`).

## 1. Übersicht

| Referenzzahl | Wert (geprüft) | Ursprungslauf (Engine) | Reproduktion heute | Ledger |
|---|---|---|---|---|
| **V1** 1 MNQ, 1 Tick, 0,39 USD/Seite | 142 Tr, +3.880,74, PF 1,87, DD 476,44 | `nypoc-20261206-060156/-060341` (`F:\FOB-Alpha\reference\nypoc-runs\`), DevDashboard `POST /api/backtest/nypoc/run` | AlphaLab `repro` | `trades_v1_fee039_slip1.csv` (142 Zeilen) |
| **V1** 1 MNQ, 1 Tick, **0,50 USD/Seite** | **142 Tr, +3.849,50**, PF 1,86, DD 482,00 | Eval30-Kandidaten `e30-20261210-192233` (`cands.1.json`) | AlphaLab `repro` / `export` | `trades_v1_fee050_slip1.csv` (142) |
| **P0 = B/R0** 1 MNQ, 1 Tick, 0,50 | **172 Tr (142 V1 + 30 OIP-P), +4.386,00**, PF 1,758, DD 785,50 | `e30-20261210-192233` (`cands.1.json`), Positions-/Tagesregel in der Alpha-Engine | `repro`, `export`, `pair` | `trades_br0_fee050_slip1.csv` (172) |
| **P0** 1 MNQ, **2 Ticks**, 0,50 | **172 Tr, +4.232,00**, PF 1,715 | `e30-20261210-192233` (`cands.2.json`) | `export`, `pair` | `trades_br0_fee050_slip2.csv` (172) |
| **P0 LucidFlex 50K, 3 MNQ**, Tag 30 | **15/165** bestanden (150 offen, 0 verloren) | `e30-20261210-192233` (`outcomes.Flex.B-R0.1.json`) | `repro` (Konten je Start = `e60`) | `lucid_accounts_flex_3mnq.csv` (330 = 2 Modelle × 165) |
| P0 3 MNQ, Tag 60 alle Starts | **81/165** (1 Tick), 73/165 (2 Ticks) | `e60-20261211-011303` | `repro`, `pair` | wie oben; `ALPHA2-PAIR-01\accounts.csv` |
| P0 3 MNQ, fair60 | **59/129** (1 Tick), **51/129** (2 Ticks) | `e60-20261211-011303` | `pair` | `ALPHA2-PAIR-01\summary.csv`, `accounts.csv` |
| **P1** (P0 nur Short) fair60 | **61/129** bei 1 **und** 2 Ticks; 86 Tr, +4.553 (1 T) / +4.429 (2 T) | `ALPHA2-PAIR-01` (13.12.2026) | `pair` | `ALPHA2-PAIR-01\decisions.csv`, `accounts.csv`, `summary.csv` |

Hinweis P1: P1 ist **nicht** „die Shorts aus P0“ (85 Tr, +4.086), sondern P0 mit Richtungsfilter **vor** Tagesregel und Positionslogik
(`AlphaSpec.Direction="short"`, `src/TradingBot.AlphaLab/Pair.cs` Z. 35/65). Dadurch kann ein OIP-P-Short an Tagen feuern, an denen sonst
ein V1-Long die Ergänzung gesperrt hätte → 86 Trades (+1 hinzugefügt, +467 USD; Spalten `added_*_vs_p0` in `summary.csv`).

## 2. Definitionen

### Strategie
- **V1** = NY POC Reaction V1 (`docs/NY_POC_REACTION_V1.md`): POC des Vortags-NY-Fensters 09:30–12:00 ET (Footprint-Volumen, Raster 0,25),
  Setup A/B, Struktur-Stop, Ziel 2R, max. 1 Position, Close-out am Sessionende.
- **OIP-P** = Opening-Impulse-Pullback ohne Delta (`src/TradingBot.Application/Strategies/Research/OpeningImpulsePullback.cs`, `docs/LUCID_21D_FREEZE.md`).
- **B/R0 = P0**: Signal B = V1 + OIP-P, **OIP-P nur solange am Kontotag noch kein V1-Einstieg ausgeführt wurde**; R0 = 3 MNQ fest (bzw. 1 MNQ in der
  Trade-Sicht); keine Einstiegsgrenze je Tag, kein D9, kein Gewinnstopp, Consistency C0, Auszahlungsregel „P0“ (frühestmöglich – Namenskollision!).
  Quellen: `docs/LUCID_EVAL30_FREEZE.md` Z. 19–40, `docs/alpha/ALPHA2_PAIR_REGISTER.md` Z. 21–22; Code `OrderflowV2Service.Eval30.cs` Z. 62–68 (`E30Cfg`),
  `src/TradingBot.Application/Strategies/Research/Br0Core.cs`, `src/TradingBot.AlphaLab/Pair.cs` Z. 32–38.
- Kandidaten vor Positionslogik: **180 Signale = 146 V1 + 34 OIP-P** (`signals_reference.csv`, 180 Zeilen). Davon 172 genommen, 8 übersprungen
  (V1 bei offener Position bzw. OIP-P nach V1-Einstieg; je Variante/Slippage in `ALPHA2-PAIR-01\decisions.csv`).

### Kosten (pro Seite, nicht pro Trade)
- **Gebühr 0,50 USD je Seite und Kontrakt** (`config/propfirms/lucidflex-21d.json`, `lucid-eval30.json`; frozen in `e30-…\config.frozen.json`
  `feePerSideUsd: 0.50`). Altwert **0,39 USD/Seite** = 0,25 + 0,10 + 0,02 + 0,02 aus `config/fees/amp-rithmic-mnq.example.json` (Beispielprofil).
- **Slippage 1 Tick je Market-Fill** (Einstieg, Stop, Close-out). **Ziel-Limit ohne Slippage.** 1 Tick = 0,25 Pkt × 2 USD = 0,50 USD.
- Round Trip je MNQ bei 1 Tick (Market rein, Market raus): 2 × 0,50 Gebühr + 2 × 0,50 Slippage = **2,00 USD = 1,0 Pkt**; bei Ziel-Treffer 1,50 USD.
- Im Ledger: `fees_usd_1c` = 1,00 (nur Gebühr beider Seiten); **Slippage steckt in `entry`/`exit`** (Fill-Preise), `net_usd_1c` ist netto.
- Kontrolle: 3.880,74 − 142 × 2 × (0,50 − 0,39) = **3.849,50** ✓ (`OrderflowV2Service.Eval30.cs` Z. 102).
- Planung im Code: `plannedCost = 2·fee + 2·plannedSlipTicks·tick·pv` (Eval30.cs Z. 83). Abweichung nur im Intelligent Trader:
  Risiko je Kontrakt mit 2 Ticks je Seite (`conservativeSlipTicksPerSide: 2`).
- Stop und Ziel in derselben 1m-Kerze → Stop zuerst (konservativ, Spalte `ambiguous`).

### Konten (LucidFlex 50K, 3 MNQ, DLL 1.200)
- **165 Starts** = feste Tag-30-Startliste `L21Starts(days, 30, gaps)`: 231 Börsentage − 21 (Fenster läuft übers Datenende) − 45 (NY-Datenlücke im
  Fenster) = 165 (`docs/LUCID_EVAL30_RESULTS.md` Z. 21–23; Code `OrderflowV2Service.Lucid21.cs` Z. 141–154, `Eval60.cs` Z. 105).
- **fair60 = 129** = Starts mit vollständig beobachtbarem 60-Tage-Fenster ohne Lücke, gleiche ergebnisunabhängige Regel `L21Starts(days, 60, gaps)`,
  Starts 20.03.–18.09.2026 (`docs/LUCID_E60_REGISTER.md` Z. 30–31, `LUCID_E60_RESULTS.md` Z. 11; `Eval60.cs` Z. 109, `src/TradingBot.Alpha/AlphaLucid.cs` Z. 33).
- Datenlücken (`dataGaps` in `e30-…\config.frozen.json`): NY 20.02., 19.03., 19.11., 20.11., 23.11., 24.11.
- Status je Stichtag (`docs/LUCID_E60_REGISTER.md` Z. 18–25): bestanden / verloren / „zuletzt risikoblockiert“ (letzter Kandidat bis Stichtag mit
  `WAITING_FOR_SETUP` oder `ACCOUNT_VETO` gesperrt, `Eval60.cs` Z. 182) / offen / „Daten fehlen“ (Beobachtungsgrenze `E60ObsLimit`, Z. 52).
- E60 führt **dieselben** 165 Eval30-Konten bis Tag 60 fort, kein neues Konto an Tag 31 (`e60-…\config.frozen.json`: `sourceRun e30-20261210-192233`,
  `control30 B-R0 [15,150,0,0]`).

### Wie „66 bestanden / 0 / 1 / 69 / 14“ zu „15/165 bis Tag 30“ passt
Kein Widerspruch, verschiedene Grundgesamtheiten desselben Laufs `e60-20261211-011303` (1 Tick):
- Tag 30: 165 Starts → **15 bestanden**, 150 offen.
- Die **150 an Tag 30 offenen** Konten an Tag 60: **66 bestanden, 0 verloren, 1 zuletzt risikoblockiert, 69 offen, 14 Daten fehlen** (Summe 150).
- Bis Tag 60 also 15 + 66 = **81/165**. Die 36 Nicht-fair60-Starts sind 14 „Daten fehlen“ + 22 bestandene (13 davon schon bis Tag 30;
  von den 15 Tag-30-Pässen liegen nur 2 in fair60). fair60 (129 Starts): **59 bestanden, 69 offen, 1 blockiert**.
- Geprüft in `lucid_accounts_flex_3mnq.csv`: B-R0 `status_d30` {bestanden 15, offen 150}; `status_d60` {bestanden 81, offen 69, Daten fehlen 14,
  zuletzt risikoblockiert 1}; fair60 {bestanden 59, offen 69, blockiert 1}. 2 Ticks: 58/0/4/74/14 der 150 → 73/165, fair60 51/129.
  A/R0 (V1): Tag 30 9/165, Tag 60 60/165, fair60 40/129.

## 3. Sessions: 450 vs. 448, 228/220, 231

Manifest `F:\FOB-Alpha\data\v1\candles\days.json` (created 2026-12-04, `jobsSeen 455`, `duplicatesDropped 5`, `minCoverage 0.95`;
Quelle: ATAS Collections London + NY, „CandlesAndGeneratedBestPrices“). Footprint: `F:\FOB-Alpha\data\v1\footprint1m\index.json` (448 Sessions,
`London_YYYY-MM-DD.json.gz` …). Extraktion: `research/strategy-search/extract_candles.py`, `extract_footprint.py`. Doku `docs/SESSION_DATA_INVENTORY.md` Z. 9–12.

- 455 Jobs − 5 Doppelaufnahmen = **450 Session-Einträge**; **448 genutzt** (London 228, NY 220); **231 Kalendertage**.
- **Die 2 fehlenden Sessions:** NewYork **2026-02-20** (130/150 Minuten = 87 %) und NewYork **2026-03-19** (119/150 = 79 %) – unter `minCoverage` 95 %,
  `used: false`.
- London 228 = 231 − 3 UK-Feiertage ohne London-Session (06.04. Ostermontag, 04.05., 31.08. Bank Holidays; dort nur NY).
- NY 220 = 231 − 5 US-Feiertage (19.01., 16.02., 19.06., 03.07., 07.09.) − 4 Tage nach Ende der NY-Collection (19., 20., 23., 24.11.; NY endet 18.11.)
  − 2 verworfene (20.02., 19.03.) = 220.
- Datenversion (SHA-256 über alle Datendateien, 16 Zeichen): `a43d6e8dba26ad30` (in `repro-latest.json`, Export-`manifest.json`).

## 4. Befehle zur Neuerzeugung

Vorbedingung: Worktree `A:\Projects\FOB-alpha4`, Forschungsordner `F:\FOB-Alpha` (Daten `data\v1\…`, Referenzläufe `reference\…`).

```powershell
cd A:\Projects\FOB-alpha4
$env:FOB_ALPHA_HOME = 'F:\FOB-Alpha'      # optional, alpha-local.json zeigt bereits dorthin
# 1) Alle Referenzwerte prüfen (V1 0,39/0,50, B/R0 172/4.386, Kandidaten 146+34 je Tick, Konten 15/165, 81/165, 59/129, A/R0 9/165)
dotnet run --project src/TradingBot.AlphaLab -c Release -- repro     # → F:\FOB-Alpha\runs\repro-latest.json, Exit 0 = "alle Referenzwerte exakt"
# 2) Trade-Ledger neu schreiben (trades_*.csv/parquet, candidates_*, signals_reference, lucid_accounts_flex_3mnq)
dotnet run --project src/TradingBot.AlphaLab -c Release -- export    # Standard-Ziel F:\FOB-Alpha\export-staging\reference (--out DIR)
# 3) P0–P5 × 1/2 Ticks × base/drop_nov13/drop_three inkl. fair60/P1
dotnet run --project src/TradingBot.AlphaLab -c Release -- pair      # Standard-Ziel F:\FOB-Alpha\export-staging\ALPHA2_PAIR_CLAUDE (--out DIR)
```

- `repro` vergleicht Kandidaten Trade für Trade mit `F:\FOB-Alpha\reference\lucid-eval30-runs\e30-20261210-192233` und Konten je Start mit
  `…\lucid-eval60-runs\e60-20261211-011303` (`src/TradingBot.AlphaLab/Program.cs` Z. 66–71; `Repro.Run`).
- Unabhängige Python-Nachrechnung (Ausführung/Tagesregel/Summen, Signale als Eingabe; Kontoengine nicht portiert):
  `python -I F:\FOB-Alpha\export-staging\ALPHA_RESEARCH_EXPORT\python\reference_run.py --root F:\FOB-Alpha\export-staging\ALPHA_RESEARCH_EXPORT`
  → „ALL IDENTICAL“ (Quelle im Repo: `research/alpha/export/package/python/reference_run.py`, Anleitung `research/alpha/export/package/REPRODUCE.md`).
- Ursprungsweg über das DevDashboard (API-Host :5034, **nicht nötig** für Reproduktion): `POST /api/backtest/nypoc/run` (V1-Originallauf),
  `POST /api/backtest/ofv2/e30/run` (Eval30, Config `config/propfirms/lucid-eval30.json`), `POST /api/backtest/ofv2/e60/run` (Config `lucid-e60.json`);
  Routen `src/TradingBot.DevDashboard/Program.cs` Z. 650–672, 840, 915. Diese Läufe schreiben neue Run-IDs; die gespeicherten Referenzläufe bleiben maßgeblich.

## 5. Gespeicherte Artefakte und Ledger

| Pfad | Inhalt | Zeilen (ohne Kopf) |
|---|---|---:|
| `F:\FOB-Alpha\export-staging\reference\trades_br0_fee050_slip1.csv` | P0 1 Tick, je Trade (signal_id, kind, session, day, long, entry/exit UTC, entry, stop, target, exit, exit_reason, net_usd_1c, fees_usd_1c, r/mfe/mae, ambiguous) | 172 (Σ 4.386,00) |
| `…\trades_br0_fee050_slip2.csv` | P0 2 Ticks | 172 (Σ 4.232,00) |
| `…\trades_v1_fee050_slip1.csv` / `trades_v1_fee039_slip1.csv` | V1 0,50 / 0,39 | 142 / 142 (Σ 3.849,50 / 3.880,74) |
| `…\candidates_br0_fee050_slip1.csv` / `_slip2.csv` | 180 Kandidaten vor Positionslogik | 180 / 180 |
| `…\signals_reference.csv` | 180 Signale mit Entscheidungszeit, Ref-Preis, Struktur-Stop, ATR | 180 |
| `…\sessions_levels.csv` | Levels je Session | 448 |
| `…\lucid_accounts_flex_3mnq.csv` | A-R0/B-R0 je Start: fair60, Status Tag 7/14/21/30/45/60/90, Pass-/Lost-Tag, Funded, Auszahlung | 330 |
| `…\reference_summary.json`, `strategy_params.json` | Spezifikationen (FeePerSide, SlipTicks, Hash) + Summen | – |
| `F:\FOB-Alpha\export-staging\ALPHA_RESEARCH_EXPORT\` | Vollpaket inkl. `data`, `reference` (parquet), `python`, `manifest.json`, `REPRODUCE.md` | – |
| `F:\FOB-Alpha\runs\ALPHA2-PAIR-01\` | `register-v1.json`, `decisions.csv` (2.160 = 6 Var × 2 Slip × 180), `accounts.csv` (≈ 35.640), `summary.csv` (36), `result.json`, `starts.json`, `report.md` | – |
| `F:\FOB-Alpha\reference\lucid-eval30-runs\e30-20261210-192233\` | `config.frozen.json`, `cands.1/2.json`, `starts.json` (165), `outcomes.{Flex,Pro}.{A,B}-R{0,1,2}.{1,2}.json`, `summary.json` | – |
| `F:\FOB-Alpha\reference\lucid-eval60-runs\e60-20261211-011303\` | maßgeblicher E60-Lauf (+ Rauschband); identisch mit `e60-20261211-010934`; `e60-20261211-010405` nur Fortführung | – |
| `F:\FOB-Alpha\runs\ALPHA3-ROBUST-01\robustness.csv` | Zeile `P0|1|base|ref` = 172 / 4.386 / 59 | 170 |
| `F:\FOB-Alpha\alpha3\inbox\codex\ledger.csv` | unabhängige Codex-Nachrechnung (Abgleich `runs\ALPHA3-XVAL-01`: 2.160/2.160 Entscheidungen identisch) | 4.001 |

Kopien der Ursprungsläufe auch in `A:\Projects\FOB-alpha\artifacts\strategy-research\lucid-eval60-runs\` und im Worktree FOB-atas-bridge.

## 6. Grenzen

- Alle 448 Sessions sind mehrfach verwendete Forschungshistorie (V1/OIP-P wurden darauf entworfen) – **kein Holdout**; Entwicklung/Prüfhälfte
  (bis 31.08./ab 01.09.) sind beide verbraucht.
- Überlappende Kontostarts teilen Markttage → 165/129 sind keine unabhängigen Versuche; 66 Nachpässe hängen an 20.10., 31.07., 25.06.
- Minutenlogik: Reihenfolge innerhalb der Minute unbekannt (Daten generiert), Doppelberührung konservativ als Stop.

## Nachtrag Phase 2 (20.12.2026)
- **3 Ticks:** P0 172 Trades / 4.194 USD, P1 86 / 4.421 USD, neu simuliert mit AlphaLab `slipgrid`.
- **Zielkonvention der Engine:** Das Ziel liegt 2R vom tatsächlichen Fill entfernt; mehr Slippage vergrößert auch das Ziel. Konservativ mit festem 1-Tick-Ziel: P0 3 T 3.993, P1 3 T 4.304 USD.
- **Python-Simulator:** `experiments/p0sim.py` reproduziert P0 bei 1 T und 2 T mit 172/172 identischen Trades.
