# Trailing-Check auf den Einstiegen der Studien 17 und 20 — Ergebnis (beschreibend, kein Gate)

Skript: `research/genesis-engine/trail1720.py`. Register-Einträge 110 und 111, beschreibend, `pass` = false.
Lauf am 25.12.2026 über 886 DEV-Tage (2021-01-04..2024-06-28). Rohbericht (lokal):
`A:/FOB-Data/_state/research/trail1720/trail1720_report.json`.

**Frage des Nutzers nach Studie 23:** Hätten die Absorptions-Einstiege der Studien 17/20 mit Break-even und einem nachgezogenen
Stop ein anderes Ergebnis gebracht als mit festen Zielen?

## Vorgehen (vorab festgelegt, alles berichtet)

- Einstiege: alle gespeicherten Ereignisse der Studien 17 (9.091) und 20 (14.478) mit identischem Fill und Anfangsstop. Die
  Fill-Zeit wird je Ereignis gegen das Original geprüft; der Lauf bricht bei Abweichung ab, und es gab keine.
- Ausstiege mit dem geprüften Positionsmanager aus Studie 23 (= fastexec-Regeln):
  - **EOD:** Anfangsstop, flat um 15:59;
  - **BE:** Break-even bei 1R;
  - **BE_SW / BE_ABS / BE_VA:** Break-even plus Trailing auf Rücksetzer, Absorption oder neue Value Area.

  Zum Vergleich das Original (R2, höchstens 30 Minuten).
- Keine überlappenden Positionen. Kosten S1G, S1 als Stress.

## Ergebnis: Kein Ausstieg macht die Einstiege profitabel

**Standard-Grundeinstellung** (Range 20, k 2,0, Aggression 1,5), netto S1G in USD:

| Ausstieg | Studie 17 | PF | Studie 20 | PF |
|---|---|---|---|---|
| Original R2 | −3.133 (1.695 Trades) | 0,88 | −5.195 (2.364) | 0,84 |
| EOD | −1.310 | 0,96 | −4.863 | 0,87 |
| BE | −1.412 | 0,93 | −4.643 | 0,81 |
| BE + Rücksetzer | −3.954 | 0,80 | −6.943 | 0,72 |
| BE + Absorption | −2.625 | 0,87 | −5.301 | 0,79 |
| BE + Value Area | −3.480 | 0,82 | −6.288 | 0,74 |

- Break-even hebt die Trefferquote von rund 32 % auf 47 %. Der Durchschnitt je Trade bleibt aber negativ: −0,87 USD bei
  Studie 17, −2,06 USD bei Studie 20.
- Strukturelles Trailing ist in beiden Studien schlechter als reiner Break-even. Mit Trailing halten kaum noch Trades bis
  zum Tagesende: 12–27 statt 85–96 bei reinem Break-even.
- Am wenigsten verlieren EOD und reiner Break-even. Auch sie bleiben in fast jedem Jahr negativ. Die Einstiege haben also
  keine Richtung, die ein anderer Ausstieg herausholen könnte.
- **Über alle 12 Grundeinstellungen** ist bei Studie 17 nur EOD knapp positiv (+2.827 USD S1G, PF 1,02). Mit S1 ist es negativ
  (−473 USD), und 2023/2024 liegen bei −6.370 / −7.105 USD. Positiv sind vor allem die Grundeinstellungen mit Range 32. Sie
  standen schon in der Walk-Forward-Suche von Studie 17 zur Wahl, und die Auswahl ist dort OOS durchgefallen. Ein Kandidat ist
  das nicht.

## Einordnung

Der Befund bestätigt Studie 20: Vor Slippage bringen die Absorptions-Einstiege an POIs ungefähr 0 Ticks. Ein besseres
Trade-Management kann keine Richtung erzeugen, die die Einstiege nicht haben. Die Studien 17/20 bleiben geschlossen.
