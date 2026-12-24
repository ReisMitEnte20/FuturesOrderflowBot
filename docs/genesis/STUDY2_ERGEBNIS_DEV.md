# GENESIS Studie 2 – Ergebnis DEV (01.01.2021–30.06.2024)

**Protokoll:** `STUDY2_PROTOKOLL.md` (Lock `STUDY2_PROTOKOLL.lock.json`, eingefroren 24.12.2026 00:08 UTC, vor dem Lauf).
**Bericht (maschinenlesbar):** `A:/FOB-Data/_state/research/study2/study2_report_DEV.json` (nicht im Repo, enthält keine Rohdaten).
**Experimentlog:** 5 Einträge (`STUDY2/G05/OVR`, `/INV`, `/ALL`, `STUDY2/G08`, `STUDY2/G01`), Log jetzt 26 Zeilen.
**Umfang:** 886 gültige DEV-Tage (2021-01-04 … 2024-06-28), davon 846 gehandelt (40 Aufwärmtage).
Primär: 1 MNQ, Slippage 1 Tick, Latenz 250 ms, Gebühren aus `config/fees/amp-rithmic-mnq.example.json`.

## Kurzfassung

**Kein Überlebender.** Kein Kandidat besteht das Gate. VAL und FINAL bleiben geschlossen. Es gibt keine Nachoptimierung von G05 oder G08.

| Test | Ergebnis | Gate |
|---|---|---|
| G05/OVR (Primär 1) | 15 Trades, netto +119,80 USD, PF 2,08; Kontrolle p 0,20; Block-Bootstrap p 0,122; Holm 0,244 | **nicht bestanden** (< 200 Trades, Kontrolle, Holm) |
| G08 (Primär 2) | γ = +0,046 (t 1,07; einseitig p(γ<0) = 0,858); Holm 0,858 | **nicht bestanden** (falsches Vorzeichen) |
| G05/INV (Kontrast) | 1.073 Trades, M0 +185,56 USD (PF 1,02), S2 −784,44 USD | Kontrast, nicht handelbar |
| G05/ALL (Kontrast) | 1.187 Trades, M0 +490,14 USD (PF 1,05), S2 −595,86 USD | Kontrast, nicht handelbar |

## G05 – Extrem-Minuten-Umkehr nach Orderfluss

- **Ereignisse nach der Aufwärmphase:** INV 1.076, MID 100, OVR 16. Extreme Minuten sind fast immer **flussgedeckt**.
  Die Überreaktionsklasse, die die Hypothese braucht, kommt im MNQ praktisch nicht vor.
- **G05/OVR:** 15 Trades (2021: 1, 2022: 11, 2023: 2, 2024: 1).
  - Ohne die 5 besten Tage: −49,80 USD.
  - Zufallskontrolle: Mittel +53,5 USD je Seed, p = 0,20.
  - Welch OVR > INV: +7,81 USD je Trade, t 1,09, p 0,138.
  - Ergebnis: statistisch nichts, die Stichprobe ist zu klein.
- **G05/INV und G05/ALL:** Die Zufallsrichtung verliert deutlich mehr als die echte Umkehr. Mittel je Seed: INV −1.714 USD,
  ALL −1.892 USD; Kontroll-p in beiden Fällen 0,00.
  - **Deutung:** Nach Extrem-Minuten gibt es eine kleine echte Rückbewegung von rund 3 Ticks brutto je Trade. Sie reicht für Slippage 1
    knapp, aber nicht für Slippage 2.
  - Kill-Kriterium erreicht: netto negativ in 2021 und 2023.
  - Long +654 USD, Short −469 USD (INV): Das ist ein Drift-Effekt der Periode und keine Hypothese.
  - Daraus wird **nichts** abgeleitet, auch kein Long-Filter: Das wäre eine nachträgliche Auswahl.

## G08 – Tägliche Aggressor-Imbalance-Umkehr

- Regression über n = 866 Tagespaare, Newey-West (5 Lags):
  - α = 0,00042;
  - β = −0,063 (SE 0,056);
  - **γ = +0,046 (SE 0,043)**.
- Das Vorzeichen ist **entgegen** der Hypothese. Ein hoher Kaufüberhang heute sagt morgen keine Umkehr voraus.
- **Beschreibender Handel:** 70 Trades.
  - M0 −146,60 USD, PF 0,99.
  - Netto negativ in allen Sensitivitäten.
  - Ohne die 5 besten Tage: −4.483 USD.

## G01 – Kosten-/Machbarkeitshülle

Kosten: `C_RT` = 3,56 Ticks (2 × 0,39 USD / 0,50 USD + 2 × 1 Tick). Ein Horizont ist gesperrt, wenn mittleres |Δp| < 3·`C_RT` = 10,7 Ticks.

| Horizont | RTH Mittel / Median (Ticks) | Nacht Mittel / Median (Ticks) |
|---|---|---|
| 10 s | 10,6 / 7 – **gesperrt** | 5,6 / 3 – **gesperrt** |
| 30 s | 17,9 / 12 | 9,2 / 6 – **gesperrt** |
| 1 min | 25,1 / 17 | 12,6 / 8 |
| 2 min | 35,0 / 24 | 17,2 / 11 |
| 5 min | 54,7 / 38 | 26,0 / 16 |
| 15 min | 92,3 / 65 | 43,2 / 28 |
| 60 min | 175,8 / 128 | 78,4 / 52 |

Je Zelle rund 141.000–177.000 Stichproben.

## Folgerung für die nächsten Hypothesen

1. **Haltedauer:** Künftige Alpha-Tests brauchen Haltedauern von **mindestens 1–5 min**, nachts eher ≥ 5 min. Ziele müssen klar über
   `C_RT` liegen: mindestens 3·`C_RT` ≈ 11 Ticks, besser ein Vielfaches davon.
2. **G05:** Die Minuten-Umkehr ist echt, aber kleiner als die Kosten. Sie bleibt verworfen und wird nicht mit anderen Parametern
   wiederholt.
3. **Nächste Studie:** Sie wird neu registriert (Studie 3). Sie zählt mit den Studien 1–2 in die Mehrfachtest-Bilanz des Experimentlogs.
