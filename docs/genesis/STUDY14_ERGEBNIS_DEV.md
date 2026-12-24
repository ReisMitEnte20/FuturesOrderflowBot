# Studie 14 — Ergebnis auf DEV (Orderflow-Scalping, Einstellungs-Suche)

Protokoll: `STUDY14_PROTOKOLL.md` (STUDY14-v1, eingefroren 2026-12-24T11:02:37Z, Lock geprüft, unverändert).
Lauf: alle 996 Einstellungen tickgenau über 886 DEV-Tage. Auswahl auf DEV-A 2021–2022 (505 Tage), Bestätigung auf DEV-B 2023–2024H1 (381 Tage).
VAL/FINAL/CMP/FWD wurden nicht berührt. Register: 85 → 91 Einträge.

## Ergebnis: kein Überlebender

| Familie | Konfigurationen | auf DEV-A netto > 0 | Auswahl (trades ≥ 150, PF ≥ 1,10) |
|---|---|---|---|
| ABS: Heavy Absorption fade (Richtung A) | 432 | 0 | keine; bestes Ergebnis −7.118 USD, PF 0,84 |
| BUBM: Delta-Bubble, Momentum | 18 | 0 | keine; bestes Ergebnis −12.926 USD |
| BUBP: Delta-Bubble, Pullback | 18 | 0 | keine; bestes Ergebnis −5.472 USD |
| BRK: Breakout (Zeit- und Range-Bars) | 48 | 1 | keine; einziges Plus +94 USD bei 27 Trades |
| LVL: Vortag/Vorwoche VA/POC, überlappende LVN | 192 | 18 | `LVL\|PDVA\|BREAK\|12\|T15` |
| HVN: Nachbau des HVN-Profils | 288 | 4 | keine; bestes Ergebnis +154 USD bei 20 Trades |

Der ausgewählte Kandidat **`LVL|PDVA|BREAK|12|T15`** ist auf DEV-B durchgefallen.

| Kennzahl | DEV-A (Auswahl) | DEV-B S1 | DEV-B S2 |
|---|---|---|---|
| Trades | 301 | 215 | 215 |
| PF | 1,47 | 0,95 | 0,85 |
| Netto USD | +1.127 | −85 | −300 |

Weitere DEV-B-Werte:

- Nach Jahr: 2023 −235 USD, 2024H1 +149 USD.
- Nach Seite: Long −421 USD, Short +336 USD.
- Zufallskontrollen: pDir 0,10, pTime 0,20, Beta-Überschuss p 0,22.
- Bootstrap/Holm p 0,55; DSR 0,43 bei N = 1.079 bzw. 1.109.

Gate-Prüfung auf DEV-B:

- Erfüllt: Trades ≥ 100; Short-Seite nicht signifikant negativ.
- Nicht erfüllt: PF, Erwartungswert, Netto S2, pDir, pTime, Holm, kein negatives Jahr, Beta.

## Overfit-Diagnose (beschreibend)

- **ABS:** Alle 432 Einstellungen sind auf A **und** B negativ. Die besten 10 aus A liegen auf B zwischen PF 0,73 und 0,87.
  - Das Fade gegen große Docht-Orders verliert also stabil, bei etwa −1,7 Ticks brutto je Trade.
  - Die Gegenrichtung (mit der Absorption handeln) wäre rechnerisch etwa +1,7 Ticks brutto.
  - Das liegt unter den Rundreisekosten von 3,56 Ticks (S1) bzw. etwa 2,5 Ticks (G26 realistisch). Nicht getestet und nicht ausgewählt; nur ein Hinweis.
- **HVN:** Spearman A↔B 0,91. Die Rangfolge ist stabil, aber das Niveau liegt nahe null bzw. negativ, mit wenigen Trades.
- **Bubbles:** schon brutto negativ, also keine Kostenfrage.

## Schluss

- Orderflow-Scalping mit Marktorders zeigt auf dem MNQ-Tickband 2021–2024H1 keinen Vorteil, der die Kosten trägt.
- Das gilt für Absorption, Bubbles, Breakout, Volume-Profile-Level und HVN.
- Damit bestätigt sich der Befund aus den Studien 9 und 12 mit einem deutlich breiteren Einstellungsraum.
- Die Indikator-DLLs und ihre IL-Analyse liegen nur lokal und wurden nicht committet.
