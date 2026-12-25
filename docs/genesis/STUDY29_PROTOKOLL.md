# GENESIS Studie 29 – Protokoll (vorab eingefroren)

Forschung, nur lesen, keine Orders. MNQ, 1 Kontrakt, Kosten und Tickwert aus `config/`. Code: `research/genesis-engine/study29.py`,
Tests: `test_study29.py`. Eingefroren als STUDY29-v1 vor dem ersten Lauf, also auch vor Cache-Bau und Gleichheitsprüfung.

## Herkunft (ehrlich)

- K02 „Trendtag-Pullback an den RTH-VWAP → bis 15:59“ aus Studie 7 (eingefroren 2026-12-24) ist der bisher beste Kandidat.
  - DEV (2021-01..2024-06): 552 Trades, PF 1,18, +6.509,94 USD (S1).
  - Gate verfehlt: Zufallsrichtung p 0,15, Holm 0,40, Beta-p 0,16.
  - Nach Jahren: 2021 +2.454, 2022 +1.565, 2023 +2.975, 2024 (1. Hj.) −485 USD.
- K02 wurde nie außerhalb von DEV geprüft. DEV ist für K02 verbraucht.

## Hypothese

K02 hat einen Vorteil nach Kosten, der nicht nur in 2021–2024 besteht.

## Daten

- Registerblöcke **Y2019** (2019-05-06..2019-12-31, Zweck `robustness`) und **Y2020** (2020, Zweck `stress`).
- K02 wurde auf diesen Tagen nie gerechnet. Andere Studien (22B, 23, 25, 28) haben sie für Robustheit genutzt.
- Der 1-min-Cache für diese Tage wird neu gebaut, in einem eigenen Ordner neben dem DEV-Cache:
  - mit `bars1m.build_bars` (unverändert);
  - mit denselben Prüfungen wie `bars1m`: Status `COMPLETE*`, Aggressor-Seite ±1, Balkensummen gleich Tick-Summen (sonst Abbruch).
- DEV wird nur für die Gleichheitsprüfung gelesen (Zweck `development`). VAL, FINAL, CMP und FWD werden nicht gelesen.

## Regel (unverändert aus Studie 7)

- Merkmale, Signale, Historie, Ausführung (1-min-Balken-Engine `batch1m.simulate`, S1/S2/S3), Kontrollen und Basislinie kommen
  unverändert aus `study7.py` und `batch1m.py`; berechnet wird nur K02.
- Sequenziell mit expandierender Historie, 40 Tage Vorlauf ohne Handel (wie Studie 7). Der Vortag zählt nur, wenn er direkt davor
  liegt.

## Gleichheitsprüfung vor dem Lauf (fail closed)

- Die ersten 60 DEV-Cache-Tage werden wie Studie 7 gerechnet (40 Vorlauf, 20 Handelstage).
- Die K02-S1-Trades müssen exakt den gespeicherten Studie-7-Trades entsprechen: Signalzeit, Seite, Einstieg, Ausstieg, Netto,
  Grund. Auch der Tagesindex muss gleich sein.
- Weicht etwas ab oder gibt es keinen Trade zum Vergleichen, startet der Lauf nicht.

## Gate (alle Kriterien müssen erfüllt sein)

Basis: K02, S1, gehandelte Blocktage.

| Kriterium | Schwelle |
|---|---|
| Trades | ≥ 100 |
| PF (S1) | ≥ 1,10 |
| Erwartung (S1) | > 0 |
| Netto S2 | > 0 |
| Zufallsrichtung (gleicher Einstieg) | p < 0,10 |
| Block-Bootstrap der Tagesnetto | p ≤ 0,20 |
| kein negatives Jahr (2019, 2020) | erfüllt |
| Beta-Überschuss gegen „immer long“ zur selben Zeit | > 0 und p < 0,10 |
| Short nicht signifikant negativ | erfüllt |
| Timing-Placebo | p < 0,10 |
| Trades je Tag | höchstens 3 |

- Die Schwellen sind die von Studie 7, mit zwei Anpassungen an den kürzeren Block:
  - Trades ≥ 100 statt 200. Erwartet werden etwa 245 (0,65 je Tag auf rund 378 Handelstage).
  - kein negatives Jahr statt „weniger als 2 von 4“.
- Holm entfällt, weil es nur eine Hypothese gibt; der Block-Bootstrap-Wert ist dann der Holm-Wert.
- K02 hat auf DEV Zufallsrichtung, Holm und Beta verfehlt. Bestehen kann es hier nur, wenn es auf neuen Daten mehr zeigt als auf
  DEV.

## Entscheidung

- **Bestanden:** Antrag an den Nutzer, VAL (2. Halbjahr 2024) einmal für K02 zu öffnen. Ohne Freigabe passiert nichts.
- **Durchgefallen:** K02 ist verworfen.
- Keine Änderung an Regel, Gate oder Daten nach dem Einfrieren; jede Änderung ist eine neue Version.

## Register

- Zwei Einträge `STUDY29/K02` (Y2019 `robustness`, Y2020 `stress`), beide mit derselben Entscheidung. Mehrfachtests: 1 Hypothese.
