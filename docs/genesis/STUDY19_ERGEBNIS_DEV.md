# Studie 19 — Ergebnis auf DEV (POI-Durchbruch mit Fortsetzung, Walk-Forward; Richtung kontaminiert)

Protokoll: `STUDY19_PROTOKOLL.md` (STUDY19-v1, Commit `427a24be`). 886 DEV-Tage. Register: 101 → 102.

## Ergebnis: nicht bestanden

| Test | Gewählte Variante | Training | Test (ungesehen) |
|---|---|---|---|
| 2022 | x4, s10, R2, c_on & abs_fail | t 1,53, PF 1,53, 53 Trades | 45 Trades, −106 USD, PF 0,61 |
| 2023 | x2, s10, R2, hvn & bub_b | t 2,50, PF 1,43 | 115 Trades, −149 USD, PF 0,74 |
| 2024H1 | x2, s10, T60, c_on & !dlt_b | t 1,41, PF 1,51 | 64 Trades, −394 USD, PF 0,15 |

**OOS gesamt:** 224 Trades, −649 USD S1G (S1 −739), PF 0,51.

- Jedes Jahr negativ.
- Bootstrap p 1,0; Zufallsregel p 0,53.
- Schatten mit gleichen Regeln −615 USD.

## Beschreibend (ohne Filter, ganze DEV)

- Alle 16 Kombinationen sind negativ: PF 0,58–0,86 an echten POIs, 0,55–0,79 an Schatten-Niveaus.
- Echte POIs sind leicht besser als zufällige Niveaus, aber weit unter den Kosten.

## Schluss mit Studie 18

- An den POIs verlieren **beide** Richtungen nach Kosten: Fade per Limit (Studie 18) und Durchbruch per Markt (Studie 19).
- Die Bewegung nach einer POI-Berührung ist im Mittel zu klein bzw. zu zweiseitig, um 2,5–3,5 Ticks Rundreise-Kosten zu tragen.

## Korrektur zum Protokoll

Im eingefrorenen Protokoll steht „407 Filter, 6.512 Varianten je Fold“. Das ist ein Rechenfehler im Text. Bei 14 Merkmalen sind es 1 + 28 + 364 = **393 Filter** und 393 × 16 = **6.288 Varianten**. Genau so hat der eingefrorene Code gerechnet; der Lauf ist also unverändert gültig. Das Protokoll bleibt wegen des Locks unverändert.
