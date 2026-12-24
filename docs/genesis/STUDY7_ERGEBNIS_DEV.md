# GENESIS Studie 7 – Ergebnis DEV (Fortsetzungs-/Trend-Familie, 9 Hypothesen)

**Ergebnis: keine Hypothese besteht das Gate.** VAL/FINAL bleiben geschlossen; es wird nichts nachoptimiert.

## Ablauf

| Schritt | Stand |
|---|---|
| Protokoll | `STUDY7_PROTOKOLL.md`, eingefroren 2026-12-24T03:39:36Z (`STUDY7_PROTOKOLL.lock.json`); 50 Log-Einträge beim Einfrieren. `verify_freeze` nach dem Lauf unverändert; die Locks von Studie 6 (bars1m/batch1m) sind ebenfalls unverändert |
| Tests | `test_study7.py` 8/8, alle 7 Mutanten erkannt: Lookahead im Preis, Lookahead in kumulativen Größen, Historien-Leck, Vorzeichen der Basislinie, „erstes Ereignis“, umgedrehter Seiten-Test, verschobenes Raster |
| Lauf | 1m-Cache (886 DEV-Tage, davon 846 gehandelt), Laufzeit etwa 5 min |
| Bericht | `A:/FOB-Data/_state/research/study7/study7_report_DEV.json`; Experimentlog `STUDY7/K01…K09` unter Sperrdatei angehängt (Log jetzt 59 Einträge, 58 Konfigurationen) |

## Gate-Tabelle

Alle Beträge in USD. „Basis“ = Netto minus „immer long zur selben Uhrzeit und Haltedauer“.

| ID | Trades | PF | Netto S1 | Netto S2 | p_dir | p_time | Basis-Überschuss (p) | Long / Short netto | p_short_neg | Holm | neg. J. | besteht |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| K01 IB-Erweiterung | 439 | 0,99 | −247 | −586 | 0,75 | 1,00 | −2.025 (0,73) | +1.103 / −1.350 | 0,31 | 1,00 | 2 | ✗ |
| K02 VWAP-Pullback Trendtag | 552 | **1,18** | **+6.510** | **+5.914** | 0,15 | **0,00** | +3.732 (0,16) | +4.285 / +2.225 | 0,78 | 0,40 | 1 | ✗ (p_dir, Holm, p_beta) |
| K03 Mehrskalen-Einigkeit | 1030 | 1,05 | +1.797 | +820 | 0,00 | 1,00 | −2.312 (0,78) | +3.561 / −1.764 | 0,22 | 1,00 | 2 | ✗ |
| K04 Bruch Vortages-H/T | 73 | 0,92 | −289 | −356 | 0,45 | 1,00 | −258 (0,61) | −654 / +365 | 0,67 | 1,00 | 2 | ✗ |
| K05 Trendtag 11:00 | 130 | 1,59 | +4.652 | +4.522 | 0,00 | 1,00 | +3.472 (**0,089**) | +3.011 / +1.641 | 0,82 | 0,33 | 2 | ✗ (Trades, p_time, Holm, Jahre) |
| K06 absorptionsfrei | 132 | 0,94 | −210 | −333 | 0,55 | 0,90 | +307 (0,33) | −128 / −82 | 0,44 | 1,00 | 3 | ✗ |
| K07 Effizienzquote | 173 | 1,02 | +157 | −4 | 0,45 | 1,00 | +251 (0,43) | +448 / −291 | 0,38 | 1,00 | 2 | ✗ |
| K08 Extrem + Delta | 968 | 1,00 | −23 | −938 | 0,30 | 1,00 | −474 (0,60) | +2.564 / −2.587 | **0,053** | 1,00 | 2 | ✗ (auch Symmetrie) |
| K09 Mittagsausbruch | 359 | 1,12 | +2.215 | +1.898 | 0,00 | 1,00 | +1.204 (0,33) | +2.604 / −389 | 0,42 | 1,00 | 1 | ✗ (Holm, p_beta, p_time) |

**Mehrfachtest:**
- N_bekannt = 58: 49 Konfigurationen vor dieser Studie + 9.
- N_konservativ = 88: zusätzlich 12 für die bei Berichtszeit noch nicht geloggte Studie 8 und 18 aus der Vorauswahl von Studie 5.
- Höchste DSR: K05 0,49 / 0,44 und K02 0,39 / 0,35. Alle anderen liegen ≤ 0,15.

## Einordnung (ohne Nachoptimierung)

**K02 ist der knappste und zugleich der stimmigste Fall:**
- 552 Trades, PF 1,18, netto +6.510 (S1) und +5.914 (S2).
- **Beide Seiten** sind positiv (long +4.285, short +2.225).
- 3 von 4 Jahren sind positiv; 2024-H1 liegt bei −485 aus 95 Trades.
- K02 schlägt als einzige Hypothese das Timing-Placebo deutlich (p_time 0,00, Placebo-Mittel −4.333).
- Es fällt trotzdem durch:
  - p_dir 0,15: Die Zufallsrichtung erreicht in 3 von 20 Seeds mindestens dasselbe Netto.
  - Holm 0,40, Bootstrap-p 0,045 vor der Korrektur.
  - p_beta 0,16: Der Überschuss über „immer long“ ist positiv, aber nicht signifikant.
- **Keine Schwellenänderung:** Der ⅔-Anteil, die VWAP-Definition und der Stop bleiben, wie sie sind.
- Ein späterer Test wäre nur als neue, eigens vorregistrierte Hypothese zulässig. Er würde im Budget zählen und bräuchte einen unabhängigen Datenblock.

**K05 und K09 verdienen netto, ihr Gewinn ist aber Tagesrichtung, nicht Timing:**
- Das Placebo mit gleicher Seite zu zufälliger Zeit verdient mehr (p_time 1,0). Bei Ausstieg zum Schluss erfasst ein früherer Placebo-Einstieg mehr vom Trendtag.
- Die Seitenwahl trägt den Gewinn, der Einstiegszeitpunkt nicht. Das ist dasselbe Muster wie H02 in Studie 6.
- K05 besteht zwar die Basis-Kontrolle (p 0,089), hat aber 130 Trades und 2 negative Jahre.

**Short-Seite und Drift:**
- Bei K01, K03, K08 und K09 ist die Short-Seite negativ und die Long-Seite positiv. Das ist das erwartete Drift-Muster 2021–2024.
- Bei K08 ist die Short-Seite fast signifikant negativ (p 0,053); die Basis-Kontrolle ist dort jeweils negativ.

**Zum Timing-Placebo:**
- Bei Fortsetzungsregeln mit Ausstieg zum Schluss ist das Placebo streng, weil frühere Zufallseinstiege mehr Trend mitnehmen.
- Bei den Umkehrregeln in Studie 6 war es umgekehrt mild.
- Dieser Effekt ist im Protokoll so vorab festgelegt. Er bestätigt die Lehre aus Studie 6: Der Ertrag dieser Familie kommt aus der Tagesrichtung und nicht aus dem Einstiegszeitpunkt.

## Bilanz

- Die Studien 2–7 und PULSE/ORACLE ergeben **58 Konfigurationen im Log ohne Überlebende**.
- Die Fortsetzungs-Familie zeigt zwar mehr positive Nettowerte als die Umkehr-Familie. Die Pflicht-Kontrollen (Drift, Timing, Zufallsrichtung, Holm) zeigen aber bei keiner Hypothese einen belastbaren, driftbereinigten Vorsprung.
