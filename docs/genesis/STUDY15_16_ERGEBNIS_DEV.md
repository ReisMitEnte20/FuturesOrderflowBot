# Studien 15 und 16 — Ergebnis auf DEV (Orderflow im Kontext)

Beide Studien wurden vorab registriert und vor dem Lauf eingefroren (`3b784b2b`, `f46d25c9`). Studie 16 wurde eingefroren, bevor ein Ergebnis von Studie 15 angesehen wurde.
Daten: DEV 2021–2024H1. VAL/FINAL/CMP/FWD wurden nicht berührt. Register: 91 → 99 Einträge.

## Studie 15: Zone × Absorption × Bubble, Zonen-Überlappung, Ausbruch/Retest (1.216 Konfigurationen)

Auswahl auf DEV-A (2021–22), Bestätigung auf DEV-B (2023–24H1). Kosten primär S1G (S1 abzüglich G26-Gutschrift 0,8 Tick je Rundreise).

| Familie | Auswahl (DEV-A) | DEV-A S1G | DEV-B S1G | DEV-B S1 / S2 | Ergebnis |
|---|---|---|---|---|---|
| ZABS: Zone + Absorption | keine | – | – | – | – |
| BUBA: absorbierte große Order | ZZ, q 0,999, Stop 4, T60 | +456, PF 1,18 | −535, PF 0,80 | −617 / −824 | durchgefallen |
| BUBI: initiative große Order | HVN240, q 0,9997, Stop 10, T60 | +736, PF 1,52 | −485, PF 0,50 | −526 / −629 | durchgefallen |
| **ABUB: Zone + Absorption + Bubble** | HVN1440, q 0,999, Stop 4, T60 | +352, PF 1,16 | **+496, PF 1,35** | **+446 / +320** | durchgefallen (siehe unten) |
| BRKB: Ausbruch + große Order | HVN60, q 0,9997, Stop 4, T60 | +476, PF 1,11 | −89, PF 0,98 | −262 / −693 | durchgefallen |
| BRKR: Ausbruch → Retest → weiter | HVN60, q 0,9997, Stop 4, T60 | +854, PF 1,23 | +137, PF 1,04 | −14 / −390 | durchgefallen |
| ABSF: mit der Absorption (kontaminiert) | keine | – | – | – | – |

**ABUB** ist die volle Kombination: Tages-HVN-Zone, eine Absorptions-Kerze und eine große Order, die in die Zone drückt, alles in derselben Kerze. Auf DEV-B war das als einziger Kandidat auch mit doppelter Slippage positiv. Durchgefallen ist er trotzdem:

- 2024H1 −260 USD; Long −401 USD, Short +897 USD.
- Zufallsrichtung pDir 0,35; Beta p 0,19; Holm 1,0.
- Ohne die besten 5 Tage −713 USD.

Weitere Befunde:

- Alle ausgewählten Konfigurationen nutzen T60 und haben eine sehr niedrige Trefferquote (6–16 %). Ihr Ergebnis hängt an wenigen großen Bewegungen; so stammt der beste DEV-A-Trade von BUBI vom FOMC-Tag 26.01.2022.
- Overfit-Diagnose: Unter den besten 10 aus A sind auf B 0–20 % positiv, bei BRKB 50 %.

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

## Schluss

- Auch im Kontext kombiniert trägt Orderflow mit Marktorders auf MNQ 2021–2024H1 nach Kosten keinen robusten Vorteil. Geprüft wurden Zone, Absorption, Bubble, Delta, Trend, VWAP, Tageszeit und Volatilität, als feste Kombinationen und per Walk-Forward-Regelsuche.
- Die stärksten Spuren liefern Kombinationen mit Zonen-Überlappung plus großer Order (ABUB, z_multi & bub_att). Sie sind aber zu schwach, zu selten und hängen an wenigen großen Tagen.
- DEV-B wurde in den Studien 14 und 15 als Bestätigung genutzt; jede weitere Nutzung verliert an Aussagekraft.
