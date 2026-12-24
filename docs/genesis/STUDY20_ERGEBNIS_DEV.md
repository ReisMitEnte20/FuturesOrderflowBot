# Studie 20 — Ergebnis auf DEV (2021–2024H1): durchgefallen

Protokoll: `STUDY20_PROTOKOLL.md` (eingefroren, STUDY20-v1). Register-Eintrag 103. Report:
`A:/FOB-Data/_state/research/study20/study20_report_DEV.json` (außerhalb des Repos).

## Walk-Forward (OOS zusammengesetzt)

| Fold | ausgewählt (Training) | Training | OOS |
|---|---|---|---|
| 2021 → 2022 | R20, k 2,0, a 1,5, R2, bub_agg & day_f | 54 Trades, +658 USD, PF 2,48 | 33 Trades, −176 USD, PF 0,65 |
| 2021–22 → 2023 | R32, k 2,0, a 1,5, R2, c_pdhl & !bub_agg | 109 Trades, +960 USD, PF 1,63 | 58 Trades, +12 USD, PF 1,01 |
| 2021–23 → 2024H1 | wie Fold 2 | 167 Trades, +972 USD, PF 1,39 | 38 Trades, −110 USD, PF 0,84 |

- **OOS gesamt:** 129 Trades, −274 USD (S1G), −325 USD (S1), PF 0,87.
- **Kontrollen:** Bootstrap p 0,75; Zufallsregel p 0,28; Zufallsrichtung p 0,66; Beta-Überschuss −62 USD.
- **Gate:** nicht bestanden. Bestanden ist nur „Trades ≥ 100“.

## Beschreibend

- **Standardeinstellung** (R20, k 2,0, a 1,5, R2, ohne Filter), PF je Jahr:

  | 2021 | 2022 | 2023 | 2024H1 |
  |---|---|---|---|
  | 0,97 | 0,81 | 0,82 | 0,76 |

- **Brutto je Trade** (nach Slippage, vor Gebühren, alle 12 Grundeinstellungen):

  | Ausstieg | Brutto | Stopabstand |
  |---|---|---|
  | R1 | −2,43 Ticks | 37 Ticks |
  | R2 | −2,59 Ticks | 37 Ticks |
  | T15 | −2,08 Ticks | 37 Ticks |

  Studie 17 (später Einstieg) lag bei R1 −2,53 und R2 −2,12 Ticks, mit 39 Ticks Stopabstand. Der frühe Einstieg verkürzt den Stop kaum und verbessert das Brutto nicht.
- **Ohne die etwa 1,5–2 Ticks Slippage** liegt der Vorteil bei etwa 0 Ticks je Trade. Das Absorptions-Setup hat auf MNQ also keine messbare Richtung.
- **Tagestrend (day_f):** Trades in Richtung des Tagestrends (seit 09:30) sind etwas weniger schlecht als Trades dagegen, aber ebenfalls negativ.
  - R2: −1,79 gegen −3,24 Ticks;
  - T15: −1,87 gegen −2,25 Ticks.
  - Auffällig: Beim 30-Minuten-Trend (Studie 17) war es umgekehrt.

## Folgerung

- Der frühere Einstieg und der Zeit-Ausstieg retten das Setup nicht.
- Studie 21 sollte nicht wieder dieselbe Ereignisbasis drehen, sondern eine andere Ertragsquelle prüfen.
