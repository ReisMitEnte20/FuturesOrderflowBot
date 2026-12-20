# ALPHA IV – Phase 2: Research Completion (16.–20.12.2026)

Alle Zahlen: 1 MNQ, Gebühr 0,50 USD je Seite, Tick 0,25, 2 USD/Punkt, sofern nicht anders angegeben. Die 2026-Ergebnisse (P0, P1, Gruppe E) sind **Klasse B/F, explorativ, ohne Holdout**. **Keine dieser Auswertungen ist eine unabhängige Bestätigung eines zukünftigen Gewinns.** Keine Orders, keine Handelsfreigabe, installierte Strategie unverändert.

## 1. ALPHA III P1 (86 / 4.553) vs. ALPHA IV P1 (85 / 4.086) – geklärt

- **Ursache:** ALPHA IV Phase 1 hat P1 **aus dem P0-Ledger gefiltert** (nur Shorts behalten). Das ist falsch.
- **Richtig** (wie ALPHA III und `P0_REFERENCE_MAP.md`): Bei P1 wirkt der Richtungsfilter **vor** Tagesregel und Positionslogik. Die Short-Signale werden also chronologisch neu simuliert. Ergebnis: **86 Trades / 4.553 USD** (1 Tick).
- **Einzige Differenz:** Signal 176, OIP-P Short am 13.11.2026, +467 USD (1 T) bzw. +468 USD (2 T).
  - In P0 wird es wegen `v1_day` übersprungen: Am selben Tag lief bereits V1-Long-Signal 175, und OIP-P ist nur an Tagen ohne V1 erlaubt.
  - In P1 existiert dieser Long nicht, daher wird 176 gehandelt.
- **Nachweis:** C#-AlphaLab `slipgrid` simuliert P0 und P1 vollständig chronologisch neu (`SlipGrid.cs`). P0 ist bei 1 T und 2 T Trade für Trade identisch mit der Referenz.
- **Abhängige Ergebnisse neu gerechnet** (Konten, Auszahlungen, Statistik): siehe §2 und §6. Alle früheren ALPHA-IV-Angaben mit „P1 85 Trades / 4.086" sind ersetzt.
  - Falsches P1: 85 Trades, 4.086 USD, PF 2,77, pass30 20, ohne beste 5 Tage 2.195.
  - Korrektes P1: 86 Trades, 4.553 USD, PF 2,97, pass30 22, ohne beste 5 Tage 2.488.

## 2. P0 und P1 mit 1, 2 und 3 Ticks (vollständige Neusimulation)

**Konvention der Engine (laut eingefrorener Spezifikation):** Das Ziel liegt 2R vom tatsächlichen Fill entfernt, R wird ab dem Fill gemessen. Mehr Einstiegs-Slippage vergrößert deshalb auch Ziel und R. Zusätzlich gerechnet ist „c" (konservativ): Das Ziel bleibt auf dem 1-Tick-Preis, sodass jeder Zieltreffer je Zusatztick 0,50 USD verliert.

| Ledger | n | Netto | PF | maxDD | ohne beste 5 Tage | fair60 PASSED/FAILED (3 MNQ, Flex) |
|---|---|---|---|---|---|---|
| P0 1 T | 172 | 4.386 | 1,76 | 785,5 | 1.854,5 | 59 / 0 (Median 48 Tage) |
| P0 2 T | 172 | 4.232 | 1,72 | 805,5 | – | 51 / 0 |
| P0 3 T | 172 | 4.194 | 1,70 | – | – | 51 / 0 |
| P0 2 T c | 172 | 4.131,5 | – | – | – | 51 / 0 |
| P0 3 T c | 172 | 3.993 | – | – | – | 51 / 3 |
| P1 1 T | 86 | 4.553 | 2,97 | 558 | 2.488 | 61 / 0 (Median 37 Tage) |
| P1 2 T | 86 | 4.429 | 2,85 | 566 | – | 61 / 0 |
| P1 3 T | 86 | 4.421 | – | – | – | 61 / 0 |
| P1 3 T c | 86 | 4.304 | – | – | – | 61 / 0 |

- Exit-Mix P0 1 T: 68 TakeProfit, 92 StopLoss, 12 SessionClose. Trade 119 kippt von 1 T auf 2 T von TP zu SL.
- Dateien:
  - `runs/slipgrid/trades_{p0,p1}_fee050_slip{1,2,3}.csv` und `slipgrid_summary.json`
  - `runs/phase2/p0p1.json`
  - `experiments/ledgers.py`, `experiments/phase2_p0p1.py`

## 3. NQ-Minutenhistorie 2023–2025 (Kaggle, tgtanalytics) – Audit

Quelle: `research/alpha4/data/nq_kaggle_audit.py`, Ergebnis `runs/phase2/nq_kaggle_audit.json`.

- **Herkunft:** Öffentlicher Kaggle-Datensatz, kostenlos, unter der Lizenz des Datensatzes. Es sind echte CME-NQ-Front-Month-Minutenkerzen vom 26.12.2022 bis 11.12.2025.
  - Die Datei ist am Tabellenlimit abgeschnitten (1.048.575 Zeilen).
  - Daten ab dem 14.12.2026 sind darin nicht enthalten (Reserve unberührt).
- **Rolladjustierung:** Die Reihe ist rückwärts additiv adjustiert (Panama).
  - Der Abstand zu Yahoo NQ=F ist innerhalb eines Quartals konstant und springt an den Rollterminen. Am Ende beträgt er noch etwa 256 Punkte.
  - Folge: Absolute Preisniveaus sind nicht original. Prozentschwellen auf adjustierten Preisen sind leicht verzerrt; der Effekt ist für Charge 2/3 vernachlässigbar.
- **Zeitstempel:** Das Label ist das **Bar-Ende**, der Bar-Start liegt also bei Label − 1 min.
  - Der Loader setzt known_at = Label + 1 min. Das ist eine Minute zu vorsichtig, erzeugt aber keinen Lookahead.
- **Qualität:**
  - 0 Duplikate, 0 OHLC-Widersprüche, 100 % auf dem Tick-Raster, 0 NaN, keine eingefrorenen Kursserien, 737 Kerzen ohne Spanne.
  - 923 Kalendertage, davon 735 RTH-Tage mit mindestens 380 Kerzen und 29 Tage darunter. 28 ungewöhnliche Lücken über 60 min.
  - 22 Minutenbewegungen über 1 %, durchweg Makroereignisse (z. B. April 2025).
- **Abgleich mit Yahoo 1h** (Offset entfernt, Verschiebung −1):
  - Schlusskurs exakt gleich 76 %, innerhalb 1 Tick 84 %; High/Low exakt gleich ca. 84 %; Volumenverhältnis ca. 1,0.
  - Differenz der Tages-Schlussänderung: Median 4 Punkte, p95 16,5 Punkte (15 Rolltage ausgenommen).
- **Nutzbar für:** Kerzen-, VWAP- und zeitbasierte Regeln. **Nicht nutzbar für:** POC/Volumenprofil/Footprint, Bid/Ask, Aggressor. Ein POC aus OHLC wäre erfunden.

## 4. Welche bestehenden Strategien sind damit unabhängig prüfbar?

Siehe `ALPHA4_TESTABILITY_MATRIX.md`. Kurzfassung:

| Komponente | Prüfbar auf Kaggle-NQ? | Ergebnis |
|---|---|---|
| OIP-P (Eröffnungsimpuls-Pullback) | **Ja.** Paritätstor bestanden: Kerzen-VWAP liefert auf 2026 dieselben 34 Signale wie der C#-Footprint-VWAP. | **H4-O01: NICHT BESTÄTIGT** (§5) |
| V1 NY-POC-Reaktion | Nein, braucht ein echtes Volumen-at-Price-Profil | – |
| P0 / P1 gesamt | Nein (V1-Anteil) | – |
| B/R0-Familie, 4RxV, Absorption, Mikrostruktur | Nein (Footprint/Ticks) | WAITING_FOR_TICKS |

## 5. Charge 3 (vor jedem Lauf registriert, Commit `cdedfd03`)

### Gruppe O – unabhängige Prüfung
**H4-O01 – OIP-P unverändert auf Kaggle-NQ 2023–2025:** 1.527 nutzbare Sessions, 17 ausgeschlossen (8 London, 9 NY wegen Abdeckung).

| n | Netto 1/2/3 T | PF 2 T | Bootstrap p (2 T) | p_ctrl | ohne beste 5 Tage (2 T) | maxDD 2 T |
|---|---|---|---|---|---|---|
| 127 | +432 / +397 / +299 | 1,14 | 0,26 | 0,104 | −374 | 348 |

- Nach Session: London 58 Trades / +69,5 USD, NY 69 / +327,5 USD. Nach Jahr: 2023 −62, 2024 +57,5, 2025 +373,5 USD.
  - Long-Trades (65) bringen +369,5 USD, Short-Trades (62) nur +27,5 USD. Das ist das Gegenteil der 2026-Short-Stärke von P1.
- **Urteil: NICHT BESTÄTIGT.** Drei Kriterien sind verfehlt: Bootstrap p < 0,05, p_ctrl < 0,10 und Netto ohne die besten 5 Tage > 0.
- Sensitivität „Bar-Start = Label" (falsche Zeitkonvention, nur berichtet): 140 Trades, −1.326 USD. Das Ergebnis hängt also stark an der korrekten Minutenzuordnung.

### Gruppe E – P0-Ausstiege, Größe, Value-Area-Rand (explorativ, 2026, keine Beförderung möglich)
| Variante | Netto 1 T / 2 T | fair60 1 T (P/F/RB) | fair60 2 T (P/F/RB) | Flex-Cash 120 Tage Median (1 T) | Urteil |
|---|---|---|---|---|---|
| P0 Basis | 4.386 / 4.232 | 59/0/0 | 51/0/0 | 505 | – |
| E01 Zeit-Exit 30 Kerzen | 4.422,5 / 4.350,5 | 51/22/0 | 51/0/22 | 541 | formal EXPLORATORY nur bei 2 T; bei 1 T 22 FAILED, bei 2 T 22 RISK_BLOCKED → **nicht robust** |
| E01 Zeit-Exit 60 Kerzen | 4.295,5 / 4.141,5 | 63/0/0 | 56/0/0 | 505 | REJECTED (Netto sinkt) |
| E02 Range-Ziel | 4.051 / 3.891 | 57/0/0 | 54/0/0 | 524 | REJECTED (bei 2 T 41 Funded-Verluste) |
| E03 HAR-Sizing 2–4 MNQ | 4.386 / 4.232 (1 MNQ) | 53/0/0 | 48/0/0 | 636 | REJECTED (PASSED sinkt) |
| E04 VA-Rand → POC (eigenständig) | −61 / −200 | 5/62 (2 T: 5/64) | – | 0 | REJECTED (178 Trades, PF 0,98, ohne beste 5 Tage −1.659) |

- Bei P1 sind alle E-Varianten schlechter oder gleich.
- Bei E04 ist NY positiv (+817,5 USD bei 2 T) und London negativ (−1.018 USD); Shorts sind positiv, Longs negativ. Diese Aufteilung ist **nachträglich** und daher **kein** neuer Kandidat.

### Gruppe N – neue Mechanismen
Kaggle-NQ 1m, 734 nutzbare Tage (Entwicklung 440, Validierung 294). Tagesdaten: Yahoo NQ=F, Entwicklung ≤ 2016.

| ID | Mechanismus | bestes Ergebnis Entwicklung | Urteil |
|---|---|---|---|
| H4-N01 | Overnight-Drift Europa-Eröffnung (Long 02:00 ET) | Holm-p 0,98; Mittel −1,55 USD | REJECTED |
| H4-N02 | Spät-Session-Umkehr Tag→Tag | Holm-p 1,0; Mittel −4,37 USD | REJECTED |
| H4-N03 | Vola-Überraschung → Fortsetzung | θ 1,25 bis 15:59: n = 70, Mittel 1 T 63,8 USD, p 0,014, Holm-p 0,056 | **NICHT BESTANDEN**: n < 100 und Holm-p ≥ 0,025. Validierung nicht geöffnet. Kandidat für eine längere Historie. |
| H4-N04 | Kaufman Efficiency Ratio | Holm-p 0,68 | REJECTED |
| H4-N05 | Halbstunden-Persistenz | Holm-p 1,0; Mittel −5,8 USD | REJECTED |
| H4-N06 | 2-Zustands-Gauß-HMM (Long im ruhigen Zustand) | p_ctrl 0,001, aber Mittel 0,09 USD < 4 USD (2× Round-Trip) | REJECTED (wirtschaftliche Schwelle) |
| H4-N07 | Cross-Asset ZN↑ / DXY↓ / SMH−QQQ > 0 | c: p 0,001, Holm 0,003, Mittel 2,28 USD < 4 USD; a und b: p > 0,8 | REJECTED (wirtschaftliche Schwelle) |

- Grenzen von N06/N07:
  - Yahoo NQ=F ist nicht rolladjustiert, und die Kontrollen sind Nicht-Ereignistage (bei N06 meist Hochvola-Tage). Ein kleines p ist daher teils strukturell bedingt.
  - Die Schwelle in USD benachteiligt frühe Jahre mit niedrigem NQ-Niveau.
  - Die QQQ-Sensitivität bestätigt das Muster (N06 p 0,015; N07c Holm 0,009; Mittel 0,19 bzw. 2,66 USD).
- Dateien: `runs/charge3/{o01,e,e04,n}.json`, Registry-Zeilen in `state/experiments.sqlite`.

## 6. Funded-Cashflow ab tatsächlichem Funded-Start

Perspektive C startet am ersten Funded-Tag nach einem tatsächlichen Pass (60-Tage-Evaluation, ein Versuch). Die Vergleichsperspektive behandelt jeden Tag als hypothetischen Funded-Start. Produkt: Flex_total, 3 MNQ, Cash vor Gebühren. Datei: `runs/cashflow/cashflow.json`.

| Horizont | Ledger | actual: n / verschiedene Starttage / Median / Mittel / Funded-Verluste | alle Tage: Median / Mittel / Funded-Verluste |
|---|---|---|---|
| 60 | P0 1 T | 40 / 6 / 505 / 620 / 0 | 698 / 982 / 21 |
| 60 | P0 3 T | 35 / 5 / 489 / 401 / 24 | 767 / 956 / 19 |
| 60 | P1 1 T | 56 / 9 / 1.026 / 1.598 / 0 | 1.005 / 1.179 / 0 |
| 60 | P1 3 T c | 56 / 10 / 924 / 703 / 0 | 979 / 1.084 / 0 |
| 120 | P0 alle | **n = 0** (Fenster passen nicht) | 1 T: 784 / 2.156 / 40 |
| 120 | P1 1 T | 28 / **4** / 4.245 / 4.273 / 0 | 4.415 / 3.800 / 0 |
| 120 | P1 3 T c | 28 / 4 / 2.318 / 2.383 / 0 | 3.086 / 3.239 / 0 |

- **NICHT BELASTBAR.** „actual" beruht auf nur 4–10 verschiedenen Funded-Starttagen und ist nicht monoton in der Slippage. Beispiel P0 Flex, Horizont 90, actual: 1.330 / 497 / 489 / 464; alle Tage: 929 / 697 / 1.899 / 667.
- Die Aussage hängt an wenigen Marktphasen im Herbst 2026.
- Perspektive A (ab Evaluationskauf, Tag 120, Flex_total, Median/Mittel):
  - P0 → P0: 505 / 689 USD bei 1 T; 497 / 532 USD bei 2 T (17 Funded-Verluste); 489 / 521 USD bei 3 T (42 Funded-Verluste).
  - P1 → P1: 1.026 / 1.300 USD bei 1 T; 924 / 1.016 USD bei 3 T c (0 Funded-Verluste).

## 7. Literatur

| Kennzahl | Stand Phase 1 | Stand 20.12.2026 |
|---|---|---|
| Eindeutige Einträge | 51.775 | 51.775 |
| Bewertungen ≥ Abstract selbst gelesen (Stufe ≥ 3, dedupliziert) | 389 | **2.060** (1.933 eigene ALPHA-IV-Bewertungen + 127 aus ALPHA II/III) |
| Volltext gelesen (Stufe ≥ 4) | 41 | **108** (106 Stufe 4, 2 Stufe 5) |
| Mechanismen | 68 | **125** (57 neu: L4-M69–M125) |

- Volltexte nur rechtmäßig frei zugänglich (arXiv, MDPI, Zenodo, SSRN-OA, EconStor u. a.) und **nicht gespeichert**.
- 3 Abrufe sind gescheitert (403 / kein PDF); diese Paper sind nicht als gelesen gezählt.
- Titel zählen nie als gelesen, Abstracts nie als Volltext.
- Zusammenführung: `literature/merge_reviews.py`. Dabei wurden 27 Duplikate aufgelöst, die höchste Stufe gewinnt (z. B. Abstract → Volltext).
- Neue, tatsächlich andere Mechanismen (Auswahl):
  - Jump-Modell als Regimefilter (Nystrup/Shu/Mulvey)
  - Trendstärke → Folgetagsvarianz (arXiv 2606.20145)
  - kubische Trendsättigung
  - volatilitätsnormierte Tickgröße: Kurzfrist-Trend lebt bei NQ nur an ruhigen Tagen (arXiv 2607.01550)
  - Zeit-Exit in Vola-Zeit
  - NQ/ES-Divergenz-Reversion
  - Mega-Cap-Earnings-Tage
  - Options-Orderimbalance der ersten 10 min (nicht testbar)
  - Prop-Vertragsgeometrie (arXiv 2609.14859)
  - Planted-Signal-Power-Check
  - Arcsinus-Timing von Hoch/Tief
- Methodische Übernahmen für künftige Chargen:
  - Zeit-Stop-Trades zum Marktwert bewerten, nicht pauschal als −1 R.
  - Drift-Nullhypothese und Spiegeltest.
  - Wochen-Cluster-Bootstrap.
  - Test mit doppelter Friktion.
  - Teststärke-Check mit eingepflanztem Signal.
- Details: `ALPHA4_LITERATURE_REVIEW.md` (Nachtrag Phase 2), `research/alpha4/literature/mechanisms.json`.

## 8. Hindsight-Wissensdatenbank

- Gespeichert:
  - Literatur-Teile 1–8 (16.12.)
  - Mechanismenkatalog L4-M01–M68 in 16 Teilen (19./20.12.), mit Charge-3-Status
  - Literaturnotizen
  - Phase-2-Ergebnisse
- Die Speicherung ist nur teilweise geprüft:
  - Mehrere Retains meldeten HTTP 504. Stichproben per Recall bestätigen in allen geprüften Fällen eine Speicherung trotz 504; nicht jeder Teil ist einzeln geprüft.
  - Am 19.12. gab es serverseitige HTTP-500-Fehler bei Batch-Retains. Inhalte daraus sind teils trotzdem vorhanden, z. B. M06–M11.
- Warteschlange: 291 Einträge (`F:/FOB-Alpha/alpha4/lit/hindsight_queue.jsonl`), **vollständig übertragen**: 119 Basis-Einträge und 172 Kernsätze aus den Phase-2-Reviews (14 Pakete). Pakete mit Fehlern (500/502) wurden nach einer Server-Reparatur einzeln neu gesendet. Alle 14 Pakete und die Phase-2-Zusammenfassung sind per Recall bestätigt (Stichprobe je Paket).

## 9. Fazit

- Phase 2 hat **keinen** neuen robusten Kandidaten gefunden.
- Die einzige unabhängig prüfbare P0-Komponente (OIP-P) ist auf 2023–2025 **nicht bestätigt**.
- P0/P1 bleiben 2026-spezifische, explorative Ergebnisse. Ihre Robustheit gegen 3 Ticks Slippage ist gegeben, ihre zeitliche Robustheit ist unbewiesen.
- Nächste sinnvolle Schritte stehen in `ALPHA4_NEXT_STEPS.md` (Nachtrag Phase 2).
