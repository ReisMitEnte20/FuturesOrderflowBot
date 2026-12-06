# Strategiesuche V2 — Ergebnisse (2026-12-04)

Regeln, Varianten, Split und Auswahlregel wurden **vor** dem ersten Lauf eingefroren: [STRATEGY_RESEARCH_V2_FREEZE.md](STRATEGY_RESEARCH_V2_FREEZE.md).
Kerzenlauf `search-20261204-045146` (JSON lokal unter `artifacts/strategy-research/runs/`, nicht im Repo). 1 MNQ, Gebühr 0,39 $ je Seite
(`config/fees/amp-rithmic-mnq.example.json`), Slippage 1 Tick je Fill (Sensitivität 2 Ticks), Sessions London 08–11 Europe/London und
New York 09:30–12 America/New_York, Close-Out 5 min vor Ende.

## Entscheidung

**Keine der sechs vorab festgelegten Varianten erfüllt die Auswahlregel** (≥ 100 Entwicklungs-Trades, Netto > 0, PF ≥ 1,10).
Damit gibt es **keinen Favoriten**, und der Schlusszeitraum dient nur noch zur Kontrolle.

- **„Dieses Setup trägt auf Kerzen“: nein.** Kein Setup trägt nach Kosten über beide Zeiträume.
- **„Dieser Orderflow-Einstieg ist auf echten Ticks belegt“: nein.** Es gibt eine einzige geeignete Tick-Session (London 03.12.), und die ist schon aus V1 bekannt.

## Daten

| Datenart | Quelle | Umfang |
|---|---|---|
| Kerzenvariante (1m aus Trades, 5m aus 1m derselben Session) | ATAS-Collections London + New York | 448 Session-Tage an 231 Kalendertagen: London 228 (02.01.–24.11.), NY 220 (02.01.–18.11.). 5 Doppelaufnahmen entfernt; NY 20.02. und 19.03. ausgeschlossen (< 95 % Sessionminuten) |
| Echte Ticks (4RxV/Delta) | Live-Rohstrom Scale 1 | 1 geeignete Session: London 03.12. Keine NY-Session |

Split: Entwicklung 02.01.–31.08.2026 (London 167 / NY 164 Tage), Schluss 01.09.–24.11.2026 (London 61 / NY 56 Tage).

Prüfungen: 0 Ausstiege durch Gegensignal, 0 Abweichungen zwischen Schattenposition und Engine, 4 Signale mit ungültigem Stop und 8 verpasste Einstiege übersprungen.

## Ergebnis (Kerzenvarianten, 1 Tick Slippage)

| Strategie | Session | Datenart | Tage Entw. | Trades | Netto nach Kosten | Ø netto/Trade | PF | max. DD | Schluss: Trades / Netto / PF |
|---|---|---|---|---|---|---|---|---|---|
| A Fehlausbruch 1R | London | Kerzen | 167 | 2296 | −4144,38 | −1,81 | 0,78 | 4184,68 | 855 / −1271,90 / 0,83 |
| A Fehlausbruch 1R | NY | Kerzen | 164 | 1880 | −4901,40 | −2,61 | 0,86 | 5141,44 | 665 / −1821,20 / 0,85 |
| A Fehlausbruch 2R | London | Kerzen | 167 | 2090 | −2604,70 | −1,25 | 0,88 | 2670,46 | 761 / −1212,08 / 0,87 |
| A Fehlausbruch 2R | NY | Kerzen | 164 | 1710 | +834,70 | +0,49 | 1,02 | 2378,02 | 607 / −1187,46 / 0,92 |
| B Rücktest 1R | London | Kerzen | 167 | 513 | −1312,64 | −2,56 | 0,69 | 1464,54 | 206 / −131,68 / 0,93 |
| B Rücktest 1R | NY | Kerzen | 164 | 448 | −1516,94 | −3,39 | 0,79 | 1668,22 | 140 / +36,80 / 1,02 |
| B Rücktest 2R | London | Kerzen | 167 | 494 | −1315,82 | −2,66 | 0,75 | 1511,82 | 194 / +105,18 / 1,05 |
| B Rücktest 2R | NY | Kerzen | 164 | 428 | −859,34 | −2,01 | 0,90 | 1356,40 | 135 / +54,20 / 1,02 |
| C Pullback 1R | London | Kerzen | 167 | 964 | −1391,42 | −1,44 | 0,92 | 1795,80 | 325 / +391,50 / 1,06 |
| C Pullback 1R | NY | Kerzen | 164 | 688 | +1875,86 | +2,73 | 1,08 | 1676,88 | 250 / −549,50 / 0,94 |
| C Pullback 2R | London | Kerzen | 167 | 718 | −2340,54 | −3,26 | 0,86 | 2711,94 | 245 / +1034,90 / 1,18 |
| C Pullback 2R | NY | Kerzen | 164 | 517 | +986,74 | +1,91 | 1,05 | 1451,98 | 193 / −1060,54 / 0,88 |
| A V1 ohne Orderflow | London | echte Ticks | 1 (03.12.) | 11 | +129,42 | +11,77 | — | — | kein frischer Schluss |
| A V1 mit 4RxV/Delta | London | echte Ticks | 1 (03.12.) | 10 | +149,20 | +14,92 | 2,02 | 50,28 | kein frischer Schluss |

Auswahl auf Entwicklung, beide Sessions zusammen:

| Variante | Trades | Netto | PF | Schluss Netto |
|---|---|---|---|---|
| A-1R | 4176 | −9045,78 | 0,83 | −3093,10 |
| A-2R | 3800 | −1770,00 | 0,97 | −2399,54 |
| B-1R | 961 | −2829,58 | 0,76 | −94,88 |
| B-2R | 922 | −2175,16 | 0,84 | +159,38 |
| C-1R | 1652 | +484,44 | 1,01 | −158,00 |
| C-2R | 1235 | −1353,80 | 0,96 | −25,64 |

## Knappster Kandidat: C Pullback 1R in New York (kein Favorit)

| | Netto | ohne besten Tag | 2 Ticks je Fill |
|---|---|---|---|
| Entwicklung NY | +1875,86 (PF 1,08) | +1251,26 | +1541,92 |
| Schluss NY | −549,50 (PF 0,94) | −838,26 | −634,50 |

Der Vorsprung aus der Entwicklung (+2,73 $ je Trade) kehrt sich im Schlusszeitraum um (−2,20 $ je Trade). Auch A-2R NY
(Entwicklung +834,70, ohne besten Tag +196,40, mit 2 Ticks −397,18) verliert im Schluss (−1187,46).

## Kerzen-Mehrdeutigkeit

Treffen Stop und Ziel dieselbe Minute, nimmt die Engine den Stop an (Kennzeichen `Ambiguous`). Obergrenze: Selbst wenn **jeder**
mehrdeutige Trade das Ziel erreicht hätte, käme A-1R in der Entwicklung nur auf +316,22 (≈ +0,08 $ je Trade) und A-2R im Schluss auf −858,54.
C hat fast keine mehrdeutigen Trades (C-1R: 1, C-2R: 0), weil das Risiko im Mittel 27 Punkte beträgt. Die Entscheidung hängt also nicht an dieser Annahme.

## Orderflow-Mehrwert (echte Ticks, London 03.12.)

Basiskandidaten sind identisch. Einziger Unterschied: Bei „ohne Orderflow“ fällt das Signal schon beim bestätigenden 1m-Schluss,
bei V1 erst nach einer 4RxV-Kerze mit Delta.

- 10 gemeinsame Kandidaten: ohne Orderflow +126,20, mit 4RxV/Delta +149,20. Das sind **+23,00 gesamt bzw. +2,30 $ je Trade**.
- 4RxV war in 4 Paaren besser und in 6 Paaren schlechter. Ein Kandidat (08:00 Short) wurde nur ohne Orderflow gehandelt (+3,22), weil der 4RxV-Trigger verfiel.
- Mit 2 Ticks: +123,92 (ohne) gegen +144,70 (mit).
- Bewertung: Das ist eine Session mit 10 Paaren, und sie wurde schon in V1 angesehen. Kein Beleg, nur eine Beobachtung.
- HVN / Heavy Absorption: siehe V1. HA „Filter nicht erfüllt“ vermied 2 Verluste (−94,56) und verpasste 5 Gewinne (+250,60).
  HVN war fast nie auswertbar (braucht 2.530 1m-Kerzen Profilverlauf).

## Umsetzungsdetails nach dem Freeze

Keine dieser Regeln wurde nach Ergebnissen gewählt; sie standen vor dem ersten Lauf im Code fest.

- Brechen in einer Minute beide Seiten, gibt es kein Signal.
- C hat seinen Trend frühestens ab der 12. 5m-Kerze der Session (EMA9-Start und 3 Kerzen Steigung).
- Zeitstop und Close-Out laufen über `FlattenAtClose`. Die Engine kennzeichnet beides als `SessionClose`.
- In synthetischen Kurzszenarien sperrt das bestehende Einschwing-Gate (erste vollständige 4RxV-Kerze seit Seed) auch die Variante ohne
  Orderflow. Auf echten Sessions ist das Gate zu Sessionbeginn offen.

## Nächste sinnvolle Schritte

- Kein Paper oder Live mit A, B oder C. Neue Kerzenideen nur mit neuem Freeze; der Schlusszeitraum 01.09.–24.11. ist jetzt verbraucht.
- Orderflow-Mehrwert braucht mehr geeignete Tick-Sessions, vor allem New York. Erst ab etwa 20 Sessions ist der Paarvergleich aussagekräftig.
