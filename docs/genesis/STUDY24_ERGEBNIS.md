# Studie 24 — Ergebnis (Intraday-Momentum der letzten halben Stunde, Retest L4-M01, MNQ)

Protokoll: `STUDY24_PROTOKOLL.md` (eingefroren STUDY24-v1, experimentRunsAtFreeze 111, vor dem Lauf committet in `06b1380f`).
Register-Einträge 112 (DEV, development), 113 (Y2019, robustness) und 114 (Y2020, stress).
Lauf am 25.12.2026: 886 DEV-Tage (2021-01-04..2024-06-28) mit 5.922 Ereignissen und 418 Tage 2019-05-06..2020-12-31.
Rohbericht (lokal): `A:/FOB-Data/_state/research/study24/study24_report.json`.

## Ergebnis: Gate nicht bestanden

**Walk-Forward (3 Folds, 72 Regeln je Fold, Auswahl nur auf Training; zulässig waren 12 / 10 / 5 Regeln):**

| Fold (Test) | Auswahl | Training | Test (OOS) |
|---|---|---|---|
| 2022 | R12 / SL400 / !hv & day_f | 71 Trades, +1.076 USD, PF 2,04 (t 2,13) | 75 Trades, **+1.567 USD**, PF 1,61 |
| 2023 | R12 / SL400 / !hv & day_f | 146 Trades, +2.643 USD, PF 1,74 (t 2,40) | 78 Trades, **−458 USD**, PF 0,79 |
| 2024 H1 | R12 / SL400 / !hv & day_f | 224 Trades, +2.185 USD, PF 1,38 (t 1,75) | 31 Trades, **−177 USD**, PF 0,79 |

Gelesen: Signal aus 15:00–15:30, Stop 400 Ticks, nur an Tagen mit ruhiger erster halber Stunde und in Richtung der Tagesbewegung.

| OOS gesamt | Wert | Gate |
|---|---|---|
| Trades | 184 | ≥ 100 ✔ |
| Netto S1G / S1 | +933 / +859 USD | S1 > 0 ✔ |
| PF S1G | 1,17 | ≥ 1,15 ✔ |
| Jahre | 2022 +1.567 · 2023 −458 · 2024 H1 −177 | jedes Jahr > 0 ✘ |
| Ohne die 5 besten Tage | −321 USD | (beschreibend) |
| Max. Drawdown | 1.292 USD | |
| Bootstrap p / Zufallsregel p / Zufallsrichtung p | 0,22 / 0,053 / 0,19 | < 0,05 ✘ / < 0,10 ✔ / < 0,10 ✘ |

**Robustheit (Auswahl aus Fold 3 auf 2019/2020):**
- R12 / SL400 / !hv & day_f: 134 Trades, +740 USD, PF 1,28 (2019 −317, 2020 +1.056), Bootstrap p 0,15.
  - Die vier Robustheitsbedingungen sind formal erfüllt.
  - Der ganze Gewinn stammt aber aus 2020; 2019 ist negativ.
- Literaturnahe Standardvariante R1 / SL400 ohne Filter: 396 Trades, +1.140 USD, PF 1,12 (2019 −188, 2020 +1.328).

**Bestanden heißt DEV-Gate und Robustheits-Gate.** Das DEV-Gate verfehlt 3 von 7 Bedingungen, damit ist die Studie durchgefallen.
VAL bleibt zu.

## Was der Lauf zeigt (beschreibend, kein Gate)

1. **Der Literatur-Effekt existiert auf MNQ 2021–2024 nicht.**
   - R1 (Gao et al.: Vortagesschluss → 10:00 sagt 15:30–16:00) ohne Filter, Stop 400: 841 Trades, **−7.126 USD**, PF 0,75.
   - In jedem Jahr negativ (2021 −2.908, 2022 −3.327, 2023 −876, 2024 H1 −14); Long −4.604, Short −2.522.
   - Ebenfalls negativ: R1RTH (nur 09:30–10:00) −5.505 und R1R12 −2.925.
2. **Das Vorzeichen kippt mit dem Regime.**
   - 2020 war R1 positiv (+1.328), ebenso R1RTH (+2.468).
   - Die Gegenrichtung von R1 (aus den Kontrolltrades, gleiche Stops) wäre in DEV positiv: +5.442 USD, t 2,3. Sie schrumpft
     aber stark (2021 +2.171, 2022 +2.637, 2023 +446, 2024 H1 +189) und verliert 2019/2020 (−1.625).
   - Das passt zur Gamma-Erklärung von Baltussen et al. (Fortsetzung, wenn Händler short Gamma sind, sonst Umkehr) und zur
     NQ=F-Replikation in ALPHA IV mit umgekehrtem Vorzeichen.
   - Ohne Historie von Options-Gamma bzw. Open Interest ist dieser Schalter nicht beobachtbar.
   - **Die Umkehr ist nachträglich gefunden und kein Kandidat.**
3. **R12 (15:00–15:30 → letzte halbe Stunde)** ist das einzige Signal mit positivem DEV-Ergebnis ohne Filter.
   - DEV: +1.035 USD, PF 1,04 (2021 +479, 2022 +2.091, 2023 −1.348, 2024 H1 −186).
   - 2019/2020: −1.310 USD.
   - Die gewählten Filter verstärken 2022, nicht 2023/24.
4. **Teststärke:** Laut Protokoll konnte die Studie einen schwachen Effekt verpassen. Hier ist aber schon das Vorzeichen des
   Literatursignals falsch, ein verpasster positiver Effekt ist daher unwahrscheinlich.

## Folgen

- **Die Familie L4-M01 (Intraday-Momentum) bleibt verworfen**, jetzt auch auf MNQ-Tickdaten mit exakten Halbstunden.
- **Empfehlung:** Die Studie-13-Kandidaten A1/A2 (gleiche Familie) nicht starten, der Prior ist weiter gesunken.
- Die Datenlücke mit dem größten Hebel bleibt die Historie von Options-Gamma bzw. Open Interest für QQQ/NDX (Regime-Schalter).
  Nichts kaufen ohne Freigabe.

## Prüfungen

- Vor dem Lauf: 7 Unit-Tests grün, synthetischer Report (Muster wird gefunden, zwei Rauschläufe fallen durch); Details im
  Protokoll.
- Tagesabdeckung identisch mit Studie 23 (886 DEV-Tage, 418 Tage 2019/2020).
- Der Report ist deterministisch (Seed 24). Er lief zweimal (ohne und mit `--log`) mit identischen Zahlen.
