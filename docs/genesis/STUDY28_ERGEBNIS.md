# GENESIS Studie 28 – Ergebnis (durchgefallen)

Protokoll: [STUDY28_PROTOKOLL.md](STUDY28_PROTOKOLL.md) (eingefroren als STUDY28-v1, Commit `9f076e91`, vor der Gleichheitsprüfung
und vor dem Lauf). Forschung, nur lesen, keine Orders. MNQ, 1 Kontrakt, Kosten aus `config/`. Gelesen wurden nur Y2019/Y2020 und
für die Gleichheitsprüfung 8 DEV-Tage.

## Kurzfassung

- Geprüft wurde die Studie-26-Regel `ANY|TREND|0.4|POS|T60`, die nach den Ergebnissen auf 2023/24 aufgefallen war (PF 1,81).
  Der Test lief unverändert auf 2019/2020 (418 Tage), die mit diesen Bausteinen nie gerechnet wurden.
- **Ergebnis:** 72 Trades, PF 0,98, Erwartung −0,22 USD, Netto **−15,86 USD** (S1G). 8 von 10 Kriterien verfehlt:
  **durchgefallen.**
- Damit ist die Auffälligkeit auf 2023/24 als Zufall bzw. Regime-Effekt einzuordnen. Die Regel ist verworfen, die
  Studie-26-Familie bleibt geschlossen. Es gibt keinen Antrag auf VAL.
- **Gleichheitsprüfung vor dem Lauf:** 8 DEV-Tage, 6 Trades, alle identisch mit den gespeicherten Studie-26-Trades.
- Register: 2 Einträge `STUDY28/ANY-TREND-T60` (Y2019 `robustness`, Y2020 `stress`), Läufe 126 → 128.

## Gate der Hauptregel (2019-05-06..2020-12-31)

| Kriterium | Wert | erfüllt |
|---|---|---|
| Trades ≥ 50 | 72 | ja |
| PF(S1G) ≥ 1,10 | 0,98 | nein |
| Erwartung(S1G) > 0 | −0,22 USD | nein |
| Netto S1 > 0 (Stress) | −44,66 USD | nein |
| Zufallsrichtung p < 0,10 | 0,10 | nein |
| Timing-Placebo p < 0,10 | 0,85 | nein |
| Block-Bootstrap p ≤ 0,20 | 0,51 | nein |
| kein negatives Jahr | 2019: +77,12 · 2020: −92,98 | nein |
| Beta-Überschuss > 0, p < 0,10 | −47,41 USD, p 0,56 | nein |
| Short nicht signifikant negativ | 21 Shorts, −37,98 USD, p 0,39 | ja |

Weitere Kennzahlen:
- S2 (2 Ticks Slippage): −116,66 USD.
- Trefferquote 28 %. Ausstiege: 49 Stop, 20 nach 60 min, 3 zum Sessionende.
- Long 51 Trades, +22,12 USD; Short 21 Trades, −37,98 USD.
- Die Zufallsrichtung mit gleichem Einstieg verliert im Mittel −257,63 USD, die Richtung ist also nicht wertlos. Das
  Timing-Placebo (gleiche Richtung, 1–30 min später) gewinnt aber im Mittel +89,08 USD. Der Einstiegszeitpunkt nach dem Flip
  bringt also keinen Vorteil.

## Nur beschreibend: `ANY|TREND|0.4|POS|R2`

| Block | Trades | PF (S1G) | Netto S1G |
|---|---:|---:|---:|
| 2019/2020 (hier) | 73 | 1,20 | +119,26 USD |
| DEV-A 2021–2022 (Studie 26) | 116 | 1,30 | +355,92 USD |
| DEV-B 2023–06/2024 (Studie 26) | 57 | 0,84 | −131,66 USD |

- Über alle drei Blöcke sind das etwa +344 USD in 3,5 Jahren, rund 8 USD pro Monat und Kontrakt. Das ist wirtschaftlich
  bedeutungslos, und 2023/24 war negativ.
- Laut Protokoll war diese Regel nur beschreibend; eine Entscheidung darauf ist nicht zulässig.

## Einordnung

- Die Studien 26, 27 und 28 prüfen zusammen 57 Varianten der Idee „Kontext-Retest + Heavy Absorption + Live-Delta-Flip“. Keine
  hält über zwei unabhängige Zeitblöcke.
- Muster wie in den Studien 21–25: Ein Block sieht gut aus, der nächste nicht.
- Mehrfachtests: mindestens 141 bekannte Konfigurationen (Studie 27: 140, plus diese eine Hypothese), konservativ 171. Das Register
  führt Studie 26 und 27 nur je Familie und zählt daher weniger (121).
