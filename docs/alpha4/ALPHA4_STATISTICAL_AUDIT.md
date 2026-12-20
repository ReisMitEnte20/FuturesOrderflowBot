# ALPHA IV – Statistisches Audit (Stand 2026-12-16)

Quelle: `research/alpha4/experiments/stats_audit.py` → `F:\FOB-Alpha\alpha4\runs\audit\stats_audit.json`.
Registry zum Zeitpunkt des Audits: 98 Konfigurationen (aktuell 122 einschließlich Charge 2/P).
Altlast aus ALPHA I–III auf den 448 Sessions: N ≈ 18.500 (`prior_tried.json`).

## 1. Deflated Sharpe Ratio (Bailey/López de Prado)

Sharpe je Beobachtung; PSR = Wahrscheinlichkeit, dass der wahre Sharpe > 0 ist. DSR = PSR gegen den erwarteten Maximal-Sharpe bei N Versuchen.

| Reihe | n | Mittel USD | Sharpe/Beob. | PSR | DSR (nur ALPHA IV, N = 98) | DSR (mit Altlast, N ≈ 18.600) |
|---|---|---|---|---|---|---|
| H4-D05R Entwicklung (2 Ticks, Klasse D) | 128 | 25,80 | 0,251 | 0,9999 | 0,65 | 0,063 |
| H4-D05R Validierung 2017–2021 | 57 | 62,06 | 0,285 | 0,983 | 0,35 | 0,032 |
| H4-D05R versiegelt 2022–2026 | 43 | 106,46 | 0,115 | 0,79 | **0,026** | 0,0002 |
| P0 je Sessiontag (1 Tick, 1 MNQ, inkl. Nulltage, B/F) | 231 | 18,99 | 0,175 | 0,9994 | 0,56 | **0,048** |

**Lesart:**
- Kein Kandidat erreicht eine DSR ≥ 0,95.
- H4-D05R fällt auf den versiegelten Daten selbst mit der kleinen ALPHA-IV-Zahl auf 0,026.
- Für P0 ist die Altlast die relevante Zahl, denn P0 lebt auf genau den 448 Sessions, auf denen ≈ 18.500 Varianten probiert wurden. Mit dieser Zahl ist P0s Sharpe statistisch **nicht** vom besten Zufallstreffer zu unterscheiden (DSR 0,048).
- Der Block-Bootstrap allein (p = 0,003, KI95 7,3–32,3 USD je Tag) überschätzt die Evidenz daher deutlich.

## 2. White Reality Check und Hansen SPA (H4-D05-Familie, 12 Konfigurationen, 2 Ticks, Tagesreihe inkl. Nulltage)

| Aufteilung | T Tage | White RC p | Hansen SPA p | Bester Index |
|---|---|---|---|---|
| Entwicklung (bis 2016) | 4.470 | 0,093 | 0,020 | 0 (k = 1,0, Umkehr, ohne Stop) |
| Validierung 2017–2021 | 1.259 | 0,018 | 0,043 | 0 |

Die Familie zeigt in der Entwicklung nach Snooping-Korrektur nur schwache Evidenz (RC 0,09). In der Validierung ist sie stärker.
Die versiegelte Prüfung von D05R war aber nicht robust (ohne die besten 5 Trades −5.202 USD, p = 0,33).

## 3. Gefundener und behobener Fehler

`stats/robust.py::hansen_spa` hat bei der Rezentrierung den Mittelwert zurückaddiert (`boot − mean + mu_c`).
Für gute Modelle enthielt die Nullverteilung dadurch deren positiven Mittelwert, und der p-Wert war zu groß (D05-Familie Entwicklung: 0,52 statt 0,02).
Korrigiert auf Hansen (2005): `Z* = d* − g_c(d̄)` mit `g_c(x) = x·1{x ≥ −A}`.
- Neuer Test `test_spa_detects_real_edge_and_is_not_more_conservative_than_rc`.
- ALPHA III (`research/alpha/robust/alpha3_stats.py::rc_spa`) war korrekt.
- Kein früheres ALPHA-IV-Ergebnis stützte sich auf SPA.

## 4. Mehrfachtests über alle ALPHA-IV-Hypothesen

- 21 Hypothesen-IDs, 122 Konfigurationen, Gesamtbudget 1.500, verbraucht ca. 8 %.
- Holm innerhalb jeder Hypothese ist im Runner umgesetzt.
- Benjamini-Hochberg über die Familie (q = 0,10) ändert nichts: Keine Hypothese hat die Validierung **und** die versiegelte Robustheit bestanden.
- Ausnahme ist D05R, formal „Netto > 0“ auf den versiegelten Daten, aber nicht robust und daher EXPLORATORY.

## 5. Weitere Pflichtprüfungen

| Prüfung | Stand |
|---|---|
| Kausalität | `test_daily_causal.py` (Tagesdaten) und `test_charge2_causal.py` (NQ 1m): Abschneiden der Zukunft ändert kein früheres Signal – grün |
| Kostenstufen 0–5 Ticks | in jedem Konfigurationsergebnis (`mean_{0..5}t`) |
| Ohne beste 5 Tage/Trades | in jedem Ergebnis (`no_best5*`) |
| Effektive Stichprobe | P0: nur 9 (1 Tick) bzw. 8 (2 Ticks) verschiedene entscheidende Pass-Tage auf 129 fair60-Starts. Die Pass-Quote beruht also auf wenigen Markttagen |
| Look-ahead in Ereignissen | FOMC: nur geplante Sitzungen (außerplanmäßige wären am Morgen unbekannt) |
| Datenfehler | NQ 1m: Tage mit 1m-Sprung > 2 % ausgeschlossen (1 Tag); Tage < 95 % RTH-Abdeckung ausgeschlossen |

## 6. Grenzen

- Die DSR-Varianz der Versuche ist konservativ als SE² unter H0 angesetzt (`1/(n−1)`). Eine empirische Varianz über die Konfigurationen würde die Schwelle eher senken. Für D05R auf den versiegelten Daten ändert das das Urteil nicht.
- PBO/CSCV ist für ALPHA IV nicht gerechnet, weil keine Familie die Validierung mit mehreren Konfigurationen bestand. Für P0 liegt PBO aus ALPHA III vor (`research/alpha`).
