# Studie 23 — Ergebnis (NY-ORB mit korrigiertem Retest, harten Filtern und Trailing-Stop, MNQ)

Protokoll: `STUDY23_PROTOKOLL.md` (eingefroren STUDY23-v1, experimentRunsAtFreeze 106). Register-Einträge 107 (DEV, development),
108 (Y2019, robustness) und 109 (Y2020, stress). Lauf am 25.12.2026: 886 DEV-Tage (2021-01-04..2024-06-28) und 418 Tage
2019-05-06..2020-12-31. Rohbericht (lokal): `A:/FOB-Data/_state/research/study23/study23_report.json`.

Anlass: Der Nutzer hat in den Studie-22-GIFs drei Fehler gefunden. (1) Ein Retest wurde auch dann akzeptiert, wenn der Preis
nach dem Bruch sofort zurück in die Range lief und die Kante von der falschen Seite berührte. (2) Es gab weder Momentum- noch
Absorptions-Bedingung. (3) Bubbles und Delta waren ungefiltert. Studie 23 behebt das: Halte-Regel (jede Minute muss jenseits der
Kante schließen), Retest nur von außen in eine Zone [Kante, Kante + 10 % Range], Absorption in der Zone ≥ q90 und Momentum
(Minutendelta ≥ q90, bei DB zusätzlich eine 1-Sekunden-Delta-Bubble ≥ q99,9). Dazu kommen strukturelle Trailing-Stops nach dem
Break-even: Rücksetzer, Absorption oder neue Value Area.

## Ergebnis: Gate nicht bestanden

**Walk-Forward (3 Folds, 1.320 Regeln je Fold, Auswahl nur auf Training):**

| Fold (Test) | Auswahl | Training | Test (OOS) |
|---|---|---|---|
| 2022 | OR15 / D / OR25 / BE_ABS / pre_agg & hvn_clear | 52 Trades, +904 USD, PF 1,58 | 51 Trades, **−427 USD**, PF 0,85 |
| 2023 | OR15 / DB / RLOW / EOD / ohne Filter | 122 Trades, +3.072 USD, PF 1,56 | 51 Trades, **+1.675 USD**, PF 1,80 |
| 2024 H1 | OR15 / D / RLOW / EOD / ohne Filter | 245 Trades, +5.089 USD, PF 1,62 | 48 Trades, **−385 USD**, PF 0,77 |

| OOS gesamt | Wert | Gate |
|---|---|---|
| Trades | 150 | ≥ 100 ✔ |
| Netto S1G / S1 | +863 / +803 USD | S1 > 0 ✔ |
| PF S1G | 1,13 | ≥ 1,15 ✘ |
| Jahre | 2022 −427 · 2023 +1.675 · 2024 H1 −385 | jedes Jahr > 0 ✘ |
| Ohne die 5 besten Tage | −1.248 USD | (beschreibend) |
| Max. Drawdown | 1.525 USD | |
| Bootstrap p / Zufallsregel p / Zufallsrichtung p | 0,28 / 0,44 / 0,27 | < 0,05 / < 0,10 / < 0,10 ✘ |

**Robustheit (Auswahl aus Fold 3 auf 2019/2020):** OR15 / D / RLOW / EOD: 115 Trades, **−1.418 USD**, PF 0,55
(2019 −456, 2020 −962). Die vorab festgelegte Standardvariante OR15 / DB / RLOW / BE_SW: 74 Trades, **−430 USD**, PF 0,73
(2019 −296, 2020 −134). Alle vier Robustheitsbedingungen außer der Mindestzahl der Trades sind verfehlt.

## Was die Trade-Prüfung zeigt

Die Ausführung stimmt. Drei Trades der Standardvariante wurden unabhängig Tick für Tick nachgerechnet; Fill, Stop-Verlauf,
Ausstieg und Netto sind identisch mit der Engine:

- 2021-01-12 Short: erster Verlierer, −38,28 USD;
- 2021-01-13 Long: Break-even rettet den Trade, +0,22 USD statt eines Verlusts von rund 27 Ticks;
- 2021-03-01 Long: erster Trailing-Gewinner, +119,22 USD.

Dazu kommen über 300 Zufallssignale im Test gegen `fastexec`. Die Einstiegslogik weist den Fehlerfall aus Studie 22 nachweislich
ab: Bruch, dann sofort zurück, dann Retest von der falschen Seite ergibt kein Signal (Test
`Retest.test_rejected_breakout` in `test_study23.py`).

Bekannte Schwäche der Rücksetzer-Regel: Ein Doppelboden mit exakt gleichem Tief wird nicht erkannt, weil die Regel ein Tief
streng kleiner als beide Nachbarkerzen verlangt. Am 01.03.2021 (11:25/11:30, beide 13 177,25) blieb der Stop deshalb rund 75 Minuten
auf Break-even. Das ist eingefrorenes Regelverhalten und kein Rechenfehler. Eine Änderung gehört in eine neue Version.

## Beschreibend (kein Gate, nicht für Entscheidungen)

- **Halten bis 15:59 schlägt jedes Trailing in DEV.**

  | Variante | DEV 2021–24 H1 | 2019/2020 |
  |---|---|---|
  | OR15 / D / RLOW / EOD | +4.704 USD | −1.418 USD |
  | OR15 / D / RLOW / BE_SW | +1.580 USD | −883 USD |

  Break-even bei 1R plus strukturelles Trailing schneidet die wenigen großen Trendtage ab, und genau die tragen das
  DEV-Ergebnis (2022/2023).
- **Keine Variante ist in allen DEV-Jahren und in 2019/2020 positiv.** Am nächsten kommt OR30 / DB / RLOW / EOD:
  - DEV +1.731 USD, 3 von 4 Jahren positiv, aber 2024 H1 −660 USD;
  - 2019/2020 +584 USD (PF 1,27).

  Das ist eine von 40 Kombinationen und nachträglich ausgesucht, also kein Kandidat.
- **Tagestrend:** Die Aufteilung in Trades mit und gegen den Tagestrend (Vortage) ist nicht stabil:

  | Variante | mit Trend | gegen Trend |
  |---|---|---|
  | OR15 / DB / RLOW / EOD, DEV | +1.508 USD | +2.810 USD |
  | OR15 / D / RLOW / EOD, DEV | +2.651 USD | +2.053 USD |
  | 2019/2020 | negativ | negativ |

  Als Filter stand der Tagestrend ohnehin in der Regelsuche und wurde in keinem Fold gewählt.
- **Ereignisse:** 1.864 Ereignisse in DEV (176–293 je Basis), also ungefähr ein Setup alle 3 bis 5 Handelstage je Variante.
  Die harten Filter wirken wie gewollt: ein bis zwei Bubbles pro Minute statt Hunderte pro Tag.

## Einordnung

Studie 23 ist der dritte ORB-Versuch auf MNQ nach 22 und 22B. Die Daten 2021–2024 H1 und 2019/2020 waren aus den
Vorstudien bekannt; der Befund ist deshalb schwache Evidenz in beide Richtungen. Er bestätigt aber 22B: Die ORB-Familie liefert
auch mit korrektem Retest, harten Orderflow-Filtern und Trailing keinen robusten Vorteil. Das DEV-Plus hängt an wenigen
Trendtagen (ohne die 5 besten OOS-Tage −1.248 USD) und kehrt sich 2019/2020 um. Die Familie bleibt geschlossen. VAL 2H2024 wird
nicht geöffnet.
