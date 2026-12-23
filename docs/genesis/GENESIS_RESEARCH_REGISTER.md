# GENESIS Forschungsregister

**Version:** 1.0 · **eingefroren:** 23.12.2026, vor jedem Strategieergebnis
**Entscheidung über die Aufteilung:** Astra, Direktive 04
**Instrument:** MNQ, Endloskontrakt, Einzeltrades (ATAS-API)
**Maschinenlesbar:** [research/genesis-engine/research_split.json](../../research/genesis-engine/research_split.json)
**Durchsetzung:** [research/genesis-engine/research_register.py](../../research/genesis-engine/research_register.py)
**Einfrier-Nachweis:** `GENESIS_RESEARCH_REGISTER.lock.json` (SHA-256 beider Dateien)

> Regel: Änderungen nur als **neue Version** mit Begründung. Kein Zeitraum wird nachträglich umetikettiert.
> Bereits gesehene Daten heißen nie „unberührter Holdout“.

## 1. Aufteilung

| Block | Zeitraum | Zweck | erlaubte Nutzung | Tick-Ebene bisher |
|---|---|---|---|---|
| Y2019 | 06.05.2019 – 31.12.2019 | Liquiditäts- und Robustheitstest | QA, beschreibend, Robustheit | unberührt (nur QA) |
| Y2020 | 01.01.2020 – 31.12.2020 | Krisen-Stresstest | QA, beschreibend, Stresstest | unberührt (nur QA) |
| DEV | 01.01.2021 – 30.06.2024 | Strategieentwicklung | QA, beschreibend, Entwicklung, **Optimierung** | unberührt (nur QA) |
| VAL | 01.07.2024 – 31.12.2024 | Validierung, **nicht unberührt** | QA, beschreibend, Validierung | unberührt |
| FINAL | 01.01.2025 – 31.12.2025 | reservierter finaler Tickdaten-Test, **reserviert, nicht vollkommen unberührt** | QA, **einmalige** Finalauswertung | unberührt |
| CMP | 01.01.2026 – 11.12.2026 | Vergleich mit bisherigen Ergebnissen | QA, beschreibend, Vergleich | einzelne Tage berührt |
| FWD | ab 14.12.2026 | Forward-Reservierung | nur QA (Live-Recorder) | laufender Forward-Test |

**Technisch durchgesetzt:**
- `check_use()` verweigert „optimization“ außerhalb von DEV.
- `check_use()` verweigert eine zweite Finalauswertung von FINAL.
- Jede getestete Konfiguration wird im Experiment-Protokoll `docs/genesis/register/EXPERIMENT_LOG.jsonl` festgehalten, auch Fehlschläge.
- **Technische QA** (Vollständigkeit, Kalender, Kompression, 4RxV-Parität) ist auf allen Blöcken erlaubt. Sie liefert keine Strategieergebnisse.

## 2. Bisherige Nutzung (Kontaminationsnachweis)

**Quelle:**
- Prüfung aller Projektdokumente und vorhandenen Laufausgaben in allen Worktrees, 23.12.2026, nur lesend.
- Ausgangspunkt der Prüfung: Astras Hinweis auf `ALPHA4_PHASE2_RESULTS.md`.

| Studie | Daten / Auflösung | Zeitraum | Rolle | Ergebnisse gesehen |
|---|---|---|---|---|
| ALPHA4 Charge 1 | QQQ täglich | 1999-03-30 – 2016-12-31 | Entwicklung | ja |
| ALPHA4 Charge 1 | QQQ täglich | 2017 – 2021 | Validierung | **ja** (D05, D06, D07, D05R) |
| D05R Siegelöffnung | QQQ täglich | 2022-01-01 – 2026-12-11 | versiegelt/final | **ja**, geöffnet 15.12.2026 |
| H4-I01 | QQQ 1h | 2024-01-19 – 2025-10-16 | Entwicklung | ja |
| H4-I01 NQ-Replikation | NQ=F 1h | 2024-07-25 – 2026-12-11 | Entwicklung + Validierung | **ja, beide** |
| ALPHA4 Charge 2 / Gruppe N | NQ 1m (Kaggle) | Entwicklung 2022-12-27 – **2024-10-02**; Validierung 2024-10-03 – 2025-12-11 | Entw./Val. | Entwicklung ja; Validierung **nie ausgewertet** |
| H4-O01 OIP-P | NQ 1m, London + NY | 2022-12-27 – 2025-12-11, ohne Split | unabhängiger Test | **ja, inkl. Jahresergebnis 2025** |
| PULSE24 R1 | NQ 1m, 24h | DEV 2023-01-03 – 2024-06-28; VAL 2024-07 – 2025-03; HO 2025-04 – 2025-12 | Entw./Val./Holdout | DEV ja; VAL/HO versiegelt, ungeöffnet |
| Strategy V2, ALPHA I–III, ALPHA-004 (~18.530 Konfigurationen) | MNQ 1m + Minuten-Footprint | 2026-01-02 – 2026-08-31 / 09-01 – 11-24 | Entwicklung + Final | **ja, beide verbraucht** |
| P0/P1/B-R0, PULSE R5 | MNQ 1m/Footprint | Jan – Nov 2026 | explorativ | ja |
| GENESIS QA | MNQ Ticks | Stichproben 2019 – 2026 | nur technische QA | keine Strategieergebnisse |

### Einordnung je Block

- **2019, 2020, 2021:**
  - Tick- und 1m-Ebene unberührt.
  - Tagesbasis berührt: QQQ/SPY-Validierung 2017–2021 eingesehen. Das gilt für ein anderes Instrument und eine andere Auflösung; für Intraday-Orderflow ist die Kontamination gering, aber nicht null.
- **2022:**
  - Tick unberührt.
  - 1m nur 27.–30.12.
  - **Tagesbasis geöffnet** (D05R-Siegelöffnung).
- **2023 – 06/2024:**
  - 1m stark genutzt.
  - Für die Entwicklung unkritisch, darf aber nie als Testzeitraum gelten.
- **07 – 12/2024 (VAL):**
  - 1m **berührt**: 01.07.–02.10.2024 lag in der Charge-2/N-Entwicklung, und das Jahresergebnis 2024 von O01 wurde eingesehen.
  - 1h ebenfalls berührt (I01).
  - **Folge:** Ein Validierungsergebnis auf Tickdaten ist schwächer als ein echter Holdout-Beweis.
  - Es gilt nur zusammen mit FINAL und den Kontrollen aus §3.
- **2025 (FINAL):**
  - 1m **berührt**: O01-Jahresergebnis 2025 eingesehen.
  - 1h berührt (I01).
  - Reserviert, aber nicht vollkommen unberührt; Astras Kennzeichnung ist bestätigt.
- **2026 (CMP):**
  - 1m/Footprint 02.01.–24.11. verbraucht. Nur Vergleich, keine Entdeckung.

**Unsicher:**
- Ob die 14 Tage im ATAS-Cache und die MES-Ticks je für Forschung genutzt wurden, ist nicht belegt (vermutlich nein).
- Bei I01 auf NQ=F ist das genaue Trenndatum zwischen Entwicklung und Validierung nicht gespeichert.

## 3. Forschungsprotokoll (gilt ab sofort)

1. **Vorregistrierung:**
   - Jedes Modul wird vor der Auswertung vollständig definiert (`PULSE_GLOBAL_SPEC.md`).
   - Dazu gehören Bedingungen, Ausstiege, Risiko, negative Kontrolle, Forschungsbudget und Verwerfungskriterien.
2. **Was zählt als Konfiguration:**
   - Jede Kombination aus Modul und Parametern, die auf Daten mit Ergebnis gelaufen ist.
   - Sie wird im Protokoll mit ID erfasst.
   - Die Zahl dient der Mehrfachtest-Korrektur (Deflated Sharpe / Reality Check).
3. **Optimierung nur in DEV:**
   - VAL wird je Modul **einmal** mit der eingefrorenen Konfiguration gerechnet.
   - FINAL wird **einmal** am Ende für die überlebenden Kandidaten gerechnet.
4. **Netto:**
   - Gebühren und Slippage kommen aus `config/`.
   - Brutto-Ergebnisse zählen nicht.
5. **Negative Ergebnisse** werden genauso protokolliert und berichtet.
6. **Stress- und Robustheitsblöcke:**
   - 2019 und 2020 zeigen, ob ein Kandidat unter dünner Liquidität bzw. in der Krise zusammenbricht.
   - Sie dienen nicht der Parameterwahl.
7. **Ressourcen:** Alle Läufe laufen über den Research Resource Guard (`research/data-engine/resource_guard.py`).

## 4. Stand bei Einfrieren

- Getestete Strategien: **0**
- Getestete Konfigurationen: **0**
- Strategieergebnisse auf GENESIS-Tickdaten: **keine**
