# PROJECT ALPHA – Autonome quantitative Forschungsplattform

Stand 2026-12-13 · Branch `feature/project-alpha-research-lab` · nur Simulation auf gespeicherten Forschungsdaten.

## Leitplanken (unverändert gültig)

B/R0 und der ATAS-Adapter bleiben unangetastet; keine Orders, keine Broker-/Prop-Konten, keine Installation in ATAS, keine Änderung laufender Aufnahmen oder
historischer Referenzberichte, keine Löschung, keine kostenpflichtigen Daten/APIs/Cloud. Forschungsdaten nur lokal (`FOB_ALPHA_HOME`, hier `F:\FOB-Alpha`),
nie im Repo. Vorwärtsdaten nach 24.11.2026 sind von der Optimierung ausgeschlossen. Kein Ersatz von MNQ durch ES/MES/NQ. Keine Handelsfreigabe.

## Bausteine

| Baustein | Ort |
|---|---|
| Engine (Signale → Ausführung → Tagessteuerung → Kennzahlen → Lucid) | `src/TradingBot.Alpha/` |
| CLI, Studien, Optimizer, Export | `src/TradingBot.AlphaLab/` |
| Starter | `START-ALPHA-RESEARCH.cmd`, `START-ALPHA-OPTIMIZER.cmd`, `PAUSE-…`, `RESUME-…` |
| Dashboard Research Lab | `/alpha` im React-Dashboard, API `/api/alpha` |
| Inventar früherer Forschung | `research/alpha/inventory/`, [RESEARCH_INVENTORY.md](RESEARCH_INVENTORY.md), [RESEARCH_GAPS.md](RESEARCH_GAPS.md) |
| Literatur | `research/alpha/papers/` (Metadaten, keine Volltexte), [PAPER_LIBRARY.md](PAPER_LIBRARY.md) |
| Informationsgehalt (Python) | `research/alpha/infocontent/` |
| Research-Export für Codex | `research/alpha/export/`, [RESEARCH_EXPORT.md](RESEARCH_EXPORT.md), [../CODEX_HANDOFF.md](../CODEX_HANDOFF.md) |
| Tests | `tests/TradingBot.Tests/Alpha/` |

## Stand je Phase

| Phase | Stand |
|---|---|
| 1 Audit | ✔ 120 Varianten, Lücken, Widersprüche ([RESEARCH_INVENTORY.md](RESEARCH_INVENTORY.md)) |
| 2 Literatur | ✔ 1.863 Metadatensätze (Crossref, arXiv, Semantic Scholar; OpenAlex wegen Rate-Limit nicht nutzbar), 136 bewertet (nur Abstracts), 37 Mechanismen |
| 3 Framework | ✔ versionierte `AlphaSpec`, Hash aus Code-/Daten-/Konfig-/Kosten-/Simulationsversion, Registry, Deduplizierung |
| 4 Parameterraum | ✔ Richtung, Session, Stop/Ziel je Richtung, BE, Zeitlimit, Tageslimit, Größe R0/R1; ◐ Tagesmanagement-Varianten nur über bestehende Kontoregeln |
| 5 Indikatoren | ✔ 46 kausale Merkmale, Informationsgehalt-Studie ALPHA-007 – kein Merkmal übersteht die Korrektur ([INDICATOR_CATALOG.md](INDICATOR_CATALOG.md)) |
| 6 Neue Familien | ◐ Mechanismen-Tests ALPHA-004: keiner bestanden → keine neue Familie in die Engine aufgenommen (keine Umbenennung alter Ideen) |
| 7 Optimizer | ✔ Gitter, LHS, Zufall, Pareto, Pause/Fortsetzen/Stop, Checkpoints, Status, ATAS-Rücksicht, Platzwächter, Benchmark; ✘ Bayes/evolutionär/Sobol |
| 8 Validierung | ✔ Holm, BH, Permutation, PBO, Reality Check, DSR, Kostenstress, Leave-best-out; ✘ Hansen SPA, rollierende WFA ([VALIDATION_PROTOCOL.md](VALIDATION_PROTOCOL.md)) |
| 9 ML | ✘ nicht begonnen (optional; bei ~180 Signalen kaum sinnvoll) |
| 10 Lucid | ✔ Regeln am 13.12.2026 offiziell geprüft, Horizonte 7–90, Status bestanden/verloren/offen/risikoblockiert/Daten fehlen, drei Sichten |
| 11 Funded/Geld | ✔ ALPHA-006 Monte Carlo, P5–P95, Monate über 500/1.000/1.400/2.000 ([FUNDED_RESULTS.md](FUNDED_RESULTS.md)) |
| 12 Portfolio | ◐ B/R0 ist bereits das gemeinsame Konto aus V1 + OIP-P; weitere Kombinationen erst, wenn ALPHA-004 neue positive Familien liefert |
| 13 Dashboard | ✔ Research Lab mit 12 Bereichen ([RESEARCH_LAB_DASHBOARD.md](RESEARCH_LAB_DASHBOARD.md)) |
| Persönliche Strategie | ✘ blockiert durch Daten (echte Ticks nötig) – [STRATEGY_CATALOG.md](STRATEGY_CATALOG.md) |

## Studien

| ID | Thema | Versuche | Urteil |
|---|---|---|---|
| ALPHA-001 | Long vs. Short | 54 | kein Kandidat; Short stärker, nach Holm nicht signifikant |
| ALPHA-002 | Stop-/Ziel-Fläche | 5.415 | 1 Forschungskandidat (B/R0 3× ATR / 2,5R), praktisch gleich der Referenz |
| ALPHA-003 | Positionsgröße Lucid | 252 | V1 5 MNQ Flex / 4 MNQ Pro Forschungskandidaten ggü. V1 3 MNQ; B/R0 bleibt bei 3 MNQ |
| ALPHA-004 | Literatur-Mechanismen | 21 (+6) | 0 bestätigt, 2 Hinweise roh, 16 verworfen, 12 blockiert durch Daten |
| ALPHA-006 | Funded-Geldprognose | 10 × 4.000 Pfade | beschreibend; 1.400 USD/Monat im Median nicht erreicht |
| ALPHA-007 | Indikator-Informationsgehalt | 270 | 0 nach Holm/BH; |IC| ≤ 0,05 |
| ALPHA-008 | breite Suche (LHS) | 10.003 | kein Kandidat (Reality Check p 0,079) |

Ergebnisse: [EVALUATION_RESULTS.md](EVALUATION_RESULTS.md). Bedienung: [USER_GUIDE.md](USER_GUIDE.md). Optimizer: [OPTIMIZER.md](OPTIMIZER.md).

## Nächste sinnvolle Schritte

1. Vorwärtsdaten sammeln (Demo-B/R0 läuft) und **eine** vorab registrierte Bestätigungsstudie: B/R0 Strukturstop/2R vs. B/R0 ATR ~2,5× / 2,5–3R auf Daten nach 24.11.2026.
2. Ganztags-Ticks aufnehmen → persönliche Orderflow-Strategie (4RxV/Absorption) und Asia/Overnight/Power-Hour erst dann prüfbar.
3. Datenlizenz klären, bevor das FULL-Research-Paket weitergegeben wird.
