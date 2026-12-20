# ALPHA IV – Evaluationsergebnisse (Lucid, Stand 2026-12-16)

> **Nachtrag Phase 2 (20.12.2026):** P1 ist korrigiert: 86 Trades / 4.553 USD, chronologisch neu simuliert, nicht aus P0 gefiltert. fair60 (Flex, 3 MNQ): P0 59/51/51 PASSED bei 1/2/3 Ticks, P1 61/61/61, jeweils 0 FAILED; nur P0 3 T konservativ hat 3 FAILED. Vollständige Tabelle in `ALPHA4_PHASE2_RESULTS.md` §2.

**Simulator:** `research/alpha4/prop/sim.py`, unabhängig von der C#-Engine nachgebaut.
- Kontostatus: PASSED / FAILED / ACTIVE / RISK_BLOCKED / INSUFFICIENT_DATA / RULE_UNCERTAIN.
- Regeln und Unklarheiten: `ALPHA4_PROP_RULES.md` (Quellen abgerufen am 15.12.2026; Abweichungen K1–K12 zur C#-Engine dokumentiert).
- Kosten: 0,50 USD je Seite und MNQ (von Lucid bestätigt), Slippage 1/2 Ticks je Seite.
- Startfenster: jeder Sessiontag, Horizont in Kalendertagen.
- Fenster mit einem NY-Datenlückentag werden ausgeschlossen (fair60 = 129 Starts).
- Überlappende Starts sind **nicht unabhängig**. Maßgeblich ist zusätzlich die Zahl verschiedener entscheidender Markttage.

## 1. P0-Reproduktion (Python gegen C#-Referenz vom 13.12.2026)

| Größe | Referenz | ALPHA IV | Übereinstimmung |
|---|---|---|---|
| Trades / Netto 1 Tick | 172 / 4.386,00 | 172 / 4.386,00 | exakt |
| Netto 2 Ticks | 4.232,00 | 4.232,00 | exakt |
| V1 allein 1 Tick | 142 / 3.849,50 | 142 / 3.849,50 | exakt |
| LucidFlex 3 MNQ, bestanden bis Tag 30 (165 Starts) | 15 | 15 | exakt |
| fair60 PASSED 1 Tick | 59/129 | 59/129 | exakt |
| fair60 PASSED 2 Ticks | 51/129 | 51/129 | exakt |
| fair60 FAILED | 0 | 0 | exakt |
| fair60 offen | 69 offen + 1 blockiert | 70 ACTIVE + 0 RISK_BLOCKED | Definitionsunterschied (ein Start an der Sperrgrenze) |

**Effektive Stichprobe:** Die 59 Pässe fallen auf nur **9 verschiedene Markttage** (2 Ticks: 8). Median bis zum Pass: 48 Tage.

## 2. Kandidaten im Vergleich (LucidFlex 50K Evaluation, 3 MNQ)

| Strategie | Klasse | Starts | PASSED bis 60 | FAILED | ACTIVE | RISK_BLOCKED | Entscheidende Tage |
|---|---|---|---|---|---|---|---|
| P0 1 Tick | B/F | 129 | 59 | 0 | 70 | 0 | 9 |
| P0 2 Ticks | B/F | 129 | 51 | 0 | 78 | 0 | 8 |
| P1 (Short-only) 1 Tick | B/F | 129 | 61 | 0 | 68 | 0 | 10 |
| H4-D05R (1/2/3 MNQ, Monatsstarts 1999–2026) | D | 332 | 0 | 0 | 330 | 0 | 0 (2 INSUFFICIENT_DATA) |
| P0 + H4-D05R (gleiches Konto, 2026) | B/F + D | 129 | 45 | **6** | 67 | 11 | 10 |
| H4-P01 (P0 ohne Event-Tage) 1 / 2 Ticks | B/F | 129 | 59 / 53 | 0 | – | – | – |
| H4-P02 (Tagesstopp nach 1 / 2 Verlusten) 1 Tick | B/F | 129 | 42 / 50 | 0 | – | – | – |

**Lesart:**
- Kein neuer Kandidat erreicht in der Evaluation mehr PASSED als P0 bei gleichen oder weniger FAILED, und zwar bei 1 **und** 2 Ticks.
- Damit ist die Endauswahlregel (Protokoll Abschnitt 8) nicht erfüllt: **P0 bleibt Referenz, „nichts Besseres gefunden“.**
- H4-D05R handelt ca. 10-mal pro Jahr und erreicht das Profitziel in keinem Fenster.
- H4-P01 hebt die Pass-Zahl bei 2 Ticks um 2 (53 statt 51), senkt aber das Netto um 1.052 USD und entfernt nur 25 Trades. Das Kriterium ist verfehlt; 2 Pässe auf überlappenden Fenstern sind kein Beleg.

## 3. Regelvarianten (RULE_UNCERTAIN)

Die Lucid-Regeln sind in mehreren Punkten widersprüchlich dokumentiert (Details in `ALPHA4_PROP_RULES.md`).
Die Geldsimulation rechnet deshalb jede Variante getrennt:
- Flex: Auszahlungsbasis Gesamtgewinn oder Zyklus
- Pro: mit oder ohne Auszahlungsgrenzen, Consistency auf Zyklus- oder Kontogewinn

Für die Evaluation selbst sind Flex und Pro bei P0 nahezu gleich (Flex 59, Pro 63 PASSED bis Tag 60, 1 Tick; Pro ohne Consistency in der Evaluation).

## 4. Grenzen

- Die 2026-Sessions (Klasse B/F: generierte Ticks, originale Minuten-Bid/Ask) sind intensiv beforscht. Es gibt **keinen** Holdout, und alle P0-Pass-Raten sind optimistisch (DSR mit Altlast 0,048).
- Kontoweite Sperren erzeugen übersprungene Signale nicht neu (dokumentierte Simulatorgrenze).
- Die tatsächliche Fill-Qualität einer Evaluation ist unbekannt. Die 2-Tick-Zeile ist die vorsichtigere.
