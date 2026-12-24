# GENESIS Studie 9 – Ergebnis DEV (Market-/Volume-Profile-Familie)

**Ergebnis: kein Überlebender.** Keine Hypothese besteht das Gate, alle fünf liegen netto im Minus oder haben zu wenige Trades.
Keine VAL, keine Nachoptimierung.

- Protokoll: `STUDY9_PROTOKOLL.md`, Lock `STUDY9_PROTOKOLL.lock.json` (STUDY9-v1, eingefroren 2026-12-24T04:02:48Z, 65 Läufe beim Einfrieren)
- DEV 2021-01-04..2024-06-28: 886 Tage, davon 846 gehandelt (40 Aufwärmtage)
- Kosten aus `config/` (S1 = 1 Tick primär, S2 = 2 Ticks im Gate)
- Bericht (lokal, nicht im Repo): `A:/FOB-Data/_state/research/study9/study9_report_DEV.json`

## Profil-Cache und Validierung

- `profile1d` hat 886 DEV-Tage gebaut (Status COMPLETE*). 16 Tage mit Status PARTIAL wurden übersprungen; an diesen Tagen wird die
  Profil-Kette geleert.
- Gebaut je Tagesdatei durch den Resource-Guard, keine Abbrüche. Beim Bau wird je Tag Profilvolumen = Tick-Volumen geprüft.
- `validate --days 8` hat **8/8 Tage OK** (2021-01-04, 2021-06-30, 2021-12-28, 2022-06-24, 2023-01-04, 2023-07-04, 2024-01-02,
  2024-06-28). Geprüft wurde jeweils:
  - Volumen = Ticks = Manifest;
  - Kauf/Verkauf = Manifest;
  - RTH-Volumen je Preis = Roh-Ticks;
  - RTH-Volumen = 1m-Cache;
  - POC ist das Maximum;
  - die VA enthält den POC und ≥ 70 %.

## Gate-Tabelle (S1)

| | Q01 80-%-Regel | Q02 Naked POC | Q03 Poor High/Low | Q04 VA-Beziehung | Q05 3-Tage-Balance |
|---|---|---|---|---|---|
| Trades | 159 | 145 | **0** | 162 | 4 |
| Netto S1 / S2 (USD) | −1.061 / −1.510 | −770 / −865 | – | −466 / −627 | −70 / −73 |
| PF S1 | 0,89 | 0,84 | – | 0,97 | 0,33 |
| Erwartung/Trade | −6,67 | −5,31 | – | −2,88 | −17,53 |
| `p_dir` | 0,50 | 0,85 | – | 0,65 | 0,70 |
| `p_time` (Mittel Placebo) | 1,00 (+3.139) | 1,00 (+697) | – | 0,30 (−1.311) | 0,40 |
| Beta-Überschuss / `p_beta` | −1.771 / 0,84 | −421 / 0,68 | – | −913 / 0,63 | −92 / 0,86 |
| Long / Short netto | −1.789 / +728 | −505 / −265 | – | +616 / −1.082 | −39 / −31 |
| `p_short_neg` | 0,74 | 0,34 | – | 0,31 | – |
| Negative Jahre | 4 | 3 | – | 2 | 2 |
| Boot-p / Holm-p | 0,73 / 1,00 | 0,79 / 1,00 | – / – | 0,58 / 1,00 | 0,82 / 1,00 |
| DSR (N = 69 / 99) | 0,078 / 0,072 | 0,055 / 0,051 | – | 0,175 / 0,164 | 0,018 / 0,016 |
| max Trades/Tag | 1 | 3 | 0 | 1 | 1 |
| **Gate** | ✗ | ✗ | ✗ | ✗ | ✗ |

Je Hypothese verfehlte Kriterien:
- **Q01, Q02, Q04, Q05:** alle außer Symmetrie und Häufigkeit. Dazu gehören ≥ 200 Trades, PF, Erwartung, S2, `p_dir`, Holm,
  Beta und Timing. Kill wegen ≥ 2 negativer Jahre bei Q01, Q02, Q04 und Q05.
- **Q03:** kein einziger Trade.

### Beobachtungen (deskriptiv, keine neue Hypothese)

- **Q01 (80-%-Regel):**
  - Alle vier Jahre negativ. Der Timing-Placebo (gleiche Seite, zufällige Minute) verdient im Mittel +3.139 USD, die echte Regel −1.061.
  - Die VA-Rückkehr ist also eher ein schlechter Einstiegszeitpunkt.
  - Das deckt sich mit Febo 2026 (VA-Re-Entry auf NQ negativ), offengelegt im Protokoll.
- **Q02 (Naked POC):** 3 von 4 Jahren negativ. Ausstiegsgründe: 81-mal Zeit, 35-mal Ziel, 29-mal Stop. Der Magnet-Effekt reicht in
  60 min nicht aus.
- **Q04 (Wertbeziehung + Akzeptanz):**
  - 2021 +1.513, danach −841 / +7 / −1.145. Long +616, Short −1.082.
  - Der positive Teil ist mit der Long-Drift verträglich: Der Beta-Überschuss ist negativ (−913).
- **Q05:** Die Balance-Bedingung (3 sich schneidende VAs, Spanne ≤ 1,5 × mittlere Breite) war an nur 28 Tagen erfüllt, daraus folgten
  4 Trades. Nicht auswertbar.
- **Q03 – Definitionsproblem, offen benannt:**
  - Die vorab fixierte Poor-High-Definition auf **1-Tick-Auflösung** (TPO am Hoch ≥ 2 und TPO am Hoch − 1 Tick ≥ 2) trifft auf MNQ
    sehr selten zu: 5 Poor Highs und 2 Poor Lows in 886 Tagen.
  - Davon war 1 Poor High um 10:00 noch unrepariert, aber außerhalb 8 ≤ d ≤ `SD_60` → 0 Trades.
  - Klassische Profile nutzen gröbere Preisstufen. Das wurde vor dem Lauf nicht berücksichtigt.
  - Eine Nachbesserung wäre eine **neue Version** (neue Vorregistrierung mit gröberem Raster, zählt in N). Sie wird hier ausdrücklich
    **nicht** vorgenommen.

## Mehrfachtest

- Batch 5. Holm über die 5 Boot-p-Werte; Q03 ohne Trades ist NaN und damit nicht bestanden.
- N_bekannt = 64 geloggte Konfigurationen vor Studie 9 + 5 = **69**.
- N_konservativ = 69 + 12 (parallele Studie) + 18 (Vorauswahl Studie 5) = **99**.
- Log nach `report --log` (unter Sperrdatei, unmittelbar davor neu gelesen): **70 Einträge, 69 Konfigurationen** (`STUDY9/Q01–Q05`, configId `S9-M0`).

## Einordnung

Die Profil-Familie auf Tagesebene (VA, POC, Poor Extremes, Wertbeziehung, Balance) liefert auf MNQ-DEV 2021–2024 nach Kosten
keinen Vorteil gegenüber Zufallsrichtung, Timing-Placebo oder Long-Drift. Zusammen mit den früheren Negativbefunden spricht das
dagegen, Market-Profile-Referenzen als eigenständige Signalquelle weiter zu verfolgen:
- M37 VA-Rand → POC;
- M25 LVN;
- POC-Wanderung;
- H14 Akzeptanz.

Keine VAL-Öffnung. FINAL/CMP/FWD bleiben geschlossen.
