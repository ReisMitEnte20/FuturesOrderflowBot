# Studie 16 — Ergebnis auf DEV (Kontext-Regelsuche an Zonen, Walk-Forward)

Beide Studien wurden vorab registriert und vor dem Lauf eingefroren (`3b784b2b`, `f46d25c9`). Studie 16 wurde eingefroren, bevor ein Ergebnis von Studie 15 angesehen wurde.
Daten: DEV 2021–2024H1. VAL/FINAL/CMP/FWD wurden nicht berührt. Register: 91 → 99 Einträge.

## Studie 16: Kontext-Regelsuche an Zonen (Walk-Forward)

- **Datensatz:** 81.820 Zonenereignisse mit 17 Merkmalen (Zone, Orderflow, Markt-Kontext) und je 6 tickgenauen Ergebnissen.
- **Suche:** 36.108 Regeln je Fold.

| Test | Gewählte Regel (nur aus der Vergangenheit) | Training | Test (ungesehen) |
|---|---|---|---|
| 2022 | B, R2: z_multi & !bub_att & open90 | t 2,33, PF 1,87 | 63 Trades, −148 USD |
| 2023 | F, R3: z_multi & bub_att & trend_f | t 3,08, PF 1,78 | 147 Trades, +389 USD, PF 1,28 |
| 2024H1 | F, R3: z_multi & bub_att & trend_f | t 3,44, PF 1,67 | 79 Trades, −37 USD |

**OOS gesamt:** 289 Trades, +204 USD S1G (S1 +88), PF 1,08.

- Bootstrap p 0,30; Zufallsregel p 0,22; Zufallsrichtung p 0,18.
- Beta-Überschuss +608 USD bei p 0,08.
- **Nicht bestanden:** PF, Jahre, Bootstrap, Zufallsregel, Zufallsrichtung.

Beschreibend:

- Die Kombination „Überlappung mehrerer Zonen + große Order greift an + Fade in Trendrichtung“ ist in beiden späteren Folds die beste Trainingsregel.
- Im Test bleibt sie schwach: 2023 positiv, 2024H1 etwa null.
- Nachträglich beobachtet und nur ein Hinweis: „B|T60|z_hvn & !bub_att & open90“ war in allen 3 Testjahren positiv (+780 / +180 / +136 USD).

## Schluss (Studien 15 und 16)

- Auch im Kontext kombiniert trägt Orderflow mit Marktorders auf MNQ 2021–2024H1 nach Kosten keinen robusten Vorteil. Geprüft wurden Zone, Absorption, Bubble, Delta, Trend, VWAP, Tageszeit und Volatilität, als feste Kombinationen und per Walk-Forward-Regelsuche.
- Die stärksten Spuren liefern Kombinationen mit Zonen-Überlappung plus großer Order (ABUB, z_multi & bub_att). Sie sind aber zu schwach, zu selten und hängen an wenigen großen Tagen.
- DEV-B wurde in den Studien 14 und 15 als Bestätigung genutzt; jede weitere Nutzung verliert an Aussagekraft.
