# Studie 17 — Ergebnis auf DEV (POI → Absorption → Aggression, Range-Kerzen, Kontext, Walk-Forward)

Protokoll: `STUDY17_PROTOKOLL.md` (STUDY17-v1, Commit `4a97dba8`, vor dem Lauf eingefroren). 886 DEV-Tage. VAL/FINAL unberührt. Register: 99 → 100.

## Ergebnis: nicht bestanden

| Test | Gewählte Variante (nur aus der Vergangenheit) | Training | Test (ungesehen) |
|---|---|---|---|
| 2022 | R12, k 2,5, a 2,5, R3, !c_pdhl & !c_pwva | t 2,08, PF 2,09, 57 Trades | 92 Trades, −269 USD, PF 0,77 |
| 2023 | R32, k 2,0, a 1,5, R3, !c_pdc & !bub_att | t 3,00, PF 1,94 | 59 Trades, −373 USD, PF 0,70 |
| 2024H1 | R32, k 2,5, a 1,5, R2, !c_pdc & !c_pdva | t 2,46, PF 1,42 | 46 Trades, −237 USD, PF 0,72 |

**OOS gesamt:** 197 Trades, −880 USD (S1G), −959 USD (S1), PF 0,73.

- Jedes OOS-Jahr negativ.
- Bootstrap p 0,97; Zufallsregel p 0,94; Zufallsrichtung p 0,90.

## Beschreibend (alle DEV-Jahre, ohne Nicht-Überlappung, nicht zur Auswahl)

**Standard R20, k 2,0, a 1,5, R2, ohne Filter:**

| Jahr | Trades | Netto (USD) | PF |
|---|---|---|---|
| 2021 | 449 | −560 | 0,91 |
| 2022 | 519 | −796 | 0,90 |
| 2023 | 483 | −914 | 0,88 |
| 2024H1 | 244 | −864 | 0,78 |

**Ohne Filter** liegen alle Einstellungen mit R12 und R20 unter PF 1,0. R32 kommt auf PF 1,0–1,3 bei wenigen Trades.

**Kontext beim Standard:**

- Besser als der Schnitt: Überlappung mehrerer POI-Arten (57 Ereignisse, PF 1,16), absorbierte große Order (PF 0,98), große Order in der Aggression (PF 0,98).
- Schlechter: Overnight-POIs, HVN am POI, Trend- bzw. VWAP-Richtung.
- Nichts davon ist für sich positiv nach Kosten.

## Schluss

Die systematische Fassung von „POI → Absorption → Aggression → Einstieg mit Marktorder“ verliert auf MNQ 2021–2024H1 nach Kosten stabil, mit jedem Kontext-Filter. Grund: Die Aggressions-Kerze bestätigt erst, wenn ein Teil der Bewegung schon gelaufen ist, und Stop sowie Kosten fressen den Rest.
