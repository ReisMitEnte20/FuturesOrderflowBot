# GENESIS Studie 28 – Protokoll (vorab eingefroren)

Forschung, nur lesen, keine Orders. MNQ, 1 Kontrakt, Kosten und Tickwert aus `config/`. Code: `research/genesis-engine/study28.py`,
Tests: `test_study28.py`. Eingefroren als STUDY28-v1 vor dem ersten Lauf (Gleichheitsprüfung eingeschlossen).

## Herkunft (ehrlich)

- Studie 26 (STUDY26-v1) ist in der Auswahl auf DEV-A durchgefallen, Studie 27 (STUDY27-v1) im Gate auf DEV-B.
- Beim Trade-Export für das Dashboard, also nach beiden Ergebnissen, fiel eine Studie-26-Konfiguration auf:
  `S26|ANY|TREND|0.4|POS|T60`.
  - DEV-B (2023-01..2024-06): 57 Trades, PF 1,81, +715,84 USD (S1G).
  - DEV-A (2021–2022): 114 Trades, PF 1,03, +47,68 USD.
- Die Regel wurde also **nach Ansicht von DEV-B** herausgegriffen. Auf DEV kann sie deshalb nicht mehr bestätigt werden.
- Bis zu diesem Protokoll sind 140 Konfigurationen protokolliert, konservativ 170.

## Hypothese

Die Studie-26-Regel `ANY|TREND|0.4|POS|T60` hat einen Vorteil nach Kosten, der nicht nur in 2023/24 besteht.

## Daten

- Registerblöcke **Y2019** (2019-05-06..2019-12-31, Zweck `robustness`) und **Y2020** (2020, Zweck `stress`).
- Tage: vollständige MNQ-Tage (`COMPLETE*`), gleiche Tagesregel wie die Robustheitsblöcke von Studie 25 (`xmarket.good_days`).
- Diese Tage wurden mit den Studie-26-Bausteinen nie gerechnet. Andere Studien (22B, 23, 25) haben sie für Robustheit genutzt; sie
  sind also unbenutzt für diese Regel, aber nicht unberührt.
- DEV wird nur für die Gleichheitsprüfung gelesen (Zweck `development`). VAL, FINAL, CMP und FWD werden nicht gelesen.

## Regel (unverändert aus Studie 26)

- Abfolge, Kontextquellen, Heavy Absorption, Live-Delta-Flip (Q 0.4, Flip POS), VPOC-Meidung (≤ 8 Ticks), Stop (Flip-Kerzen-Extrem
  − 4 Ticks, Abstand 4..60), Tagestrend (Familie TREND), Ausstieg nach 60 min (T60).
- Ausführung Markt +100 ms, Slippage 1 Tick (S1) bzw. 2 Ticks (S2), fastexec, 1 Kontrakt, flach zum Sessionende.
- Code und Parameter kommen aus `study26.py` (eingefroren); Studie 28 ruft nur dessen Funktionen auf.
- Teile wie Studie 26: Teil 1 ohne Vorlauf, jeder weitere Teil mit bis zu 20 Blocktagen Vorlauf (Zustand ohne Handel).
- Nur beschreibend, ohne Entscheidung: `ANY|TREND|0.4|POS|R2` (Ziel 2R, max. 30 min).

## Gleichheitsprüfung vor dem Lauf (fail closed)

- Die ersten 8 DEV-Tage werden wie Studie-26-Teil 1 gerechnet (ohne Vorlauf).
- Die S1-Trades beider Regeln müssen exakt den gespeicherten Studie-26-Trades entsprechen: Index, Seite, Einstieg, Ausstieg,
  Netto, Grund.
- Weicht etwas ab oder gibt es keinen Trade zum Vergleichen, startet der Lauf nicht.

## Gate (alle Kriterien müssen erfüllt sein)

Basis: Trades der Hauptregel auf 2019-05-06..2020-12-31.

| Kriterium | Schwelle |
|---|---|
| Trades | ≥ 50 |
| PF (S1G) | ≥ 1,10 |
| Erwartung (S1G) | > 0 |
| Netto S1 (Stress ohne Gutschrift) | > 0 |
| Zufallsrichtung (gleicher Einstieg) | p < 0,10 |
| Timing-Placebo (kausal, +60..1800 s) | p < 0,10 |
| Block-Bootstrap der Tagesnetto | p ≤ 0,20 |
| kein negatives Jahr (2019, 2020; S1G) | erfüllt |
| Beta-Überschuss gegen Halten im gleichen Fenster | > 0 und p < 0,10 |
| Short nicht signifikant negativ | erfüllt |

- Die Trade-Schwelle 50 statt 100 (Studien 15/26/27) ergibt sich aus der Blocklänge. Erwartet werden etwa 60 Trades
  (DEV-B: 57 Trades auf 381 Tage, hier 418 Tage).
- Die Teststärke ist gering. Ein Fehlschlag beweist nicht, dass es keinen Vorteil gibt, er reicht aber zum Verwerfen. Ein
  Bestehen ist notwendig, aber nicht hinreichend.

## Entscheidung

- **Bestanden:** Antrag an den Nutzer, VAL (2. Halbjahr 2024) einmal für genau diese Regel zu öffnen. Ohne Freigabe passiert
  nichts.
- **Durchgefallen:** Die Regel ist verworfen; die Studie-26-Familie bleibt geschlossen.
- Keine Änderung an Regel, Gate oder Daten nach dem Einfrieren; jede Änderung ist eine neue Version.

## Register

- Zwei Einträge `STUDY28/ANY-TREND-T60` (Y2019 `robustness`, Y2020 `stress`), beide mit derselben Entscheidung.
- Mehrfachtests: 1 Hypothese. N bekannt = protokollierte Konfigurationen + 1, konservativ + 31.
