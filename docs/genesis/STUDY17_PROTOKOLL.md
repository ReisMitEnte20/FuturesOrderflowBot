# Studie 17 — POI → Absorption → Aggression auf Range-Kerzen, alles im Kontext (Walk-Forward)

Vorab registriert und vor dem ersten Lauf eingefroren (`STUDY17_PROTOKOLL.lock.json`, Version STUDY17-v1).
Runner: `research/genesis-engine/study17.py`, Tests: `test_study17.py`. Strategie nach Vorgabe des Nutzers vom 24.12.2026.

## Strategie

1. **POIs** (Points of Interest), die Arten werden unterschieden:

   | Klasse | Niveaus |
   |---|---|
   | PDHL | Vortageshoch und -tief (RTH) |
   | PDC | Vortagesschluss (RTH) |
   | PDVA | VAH und VAL des Vortages (RTH) |
   | PWVA | VAH und VAL der Vorwoche (RTH) |
   | ON | Overnight-Hoch und -Tief (Sitzungsbeginn bis 09:30 ET) |

   **Kein VPOC.**
2. **Range-Kerzen** R ∈ {12, 20, 32} Ticks, Footprint aus der Aggressorseite.
3. **Berührung:** Eine Kerze überlappt [POI − 2, POI + 2], nachdem eine ganze Kerze ≥ 8 Ticks entfernt lag; danach ≥ 16 Ticks. Höchstens 2 Ereignisse je POI und Tag. Nur Kerzen mit Entscheidung im Fenster 09:35–15:45 ET zählen.
4. **Absorption:** In der Berührungskerze oder einer der 2 folgenden, im Bereich POI ± 4, gibt es eine Heavy-Absorption-Kerze auf der Anlaufseite. Bei Anlauf von oben sind das große Verkaufszellen im unteren Docht → Long.
   - Schwelle: Mittel + k · Standardabweichung der Footprint-Zellen der letzten 100 Kerzen, k ∈ {2,0; 2,5}.
5. **Aggression:** In den 3 folgenden Kerzen eine Kerze mit Delta in Fade-Richtung ≥ a × mittleres |Delta| der 50 vorherigen Kerzen (a ∈ {1,5; 2,5}), die in Fade-Richtung schließt.
   - Wird vorher der Docht der Absorptions-Kerze unterschritten, ist die Absorption gescheitert.
6. **Einstieg** am Ende der Aggressions-Kerze (Fill 100 ms danach, fastexec tickgenau). Stop 1 Tick hinter dem Docht der Absorptions-Kerze (4–60 Ticks, sonst kein Trade). Ausstieg R1, R2 (maximal 30 Minuten) oder R3 (maximal 60 Minuten).

**Grundeinstellungen:** 3 R × 2 k × 2 a = 12, dazu 3 Ausstiege = 36 Kombinationen.

## Kontext-Merkmale (13, binär, nur bis zur Entscheidung)

- **POI-Klasse:** c_pdhl, c_pdc, c_pdva, c_pwva, c_on (POIs dieser Klasse ≤ 4 Ticks entfernt); **multi** = ≥ 2 Klassen (Überlappung).
- **cvd_div:** Delta-Divergenz. Die Absorptions-Kerze macht ein neues Extrem der letzten 20 Kerzen, der CVD (Kerzen-Delta kumuliert) aber nicht.
- **vwap_f:** Fade-Richtung auf der VWAP-Seite (Long über dem Sitzungs-VWAP).
- **hvn:** POI ≤ 4 Ticks an einer HVN-Zone des Vortagesprofils (HVN-Nachbau, Schwelle 70 %).
- **bub_att:** große Order (≥ q 0,999, Mittel der letzten 20 Tage) in Angriffsrichtung **in der Absorptions-Kerze**, also absorbiert.
- **bub_agg:** große Order in Fade-Richtung in der Aggressions-Kerze.
- **trend_f:** 30-Minuten-Veränderung in Fade-Richtung. **open90:** vor 11:00 ET.

**Kontext-Filter:** keiner, ein Literal oder zwei Literale (Merkmal = 1 oder = 0) = 339 Filter. Insgesamt 339 × 36 = **12.204 Varianten je Fold**.

## Walk-Forward und Gate

- **Folds:**

  | Fold | Training | Test (ungesehen) |
  |---|---|---|
  | 1 | 2021 | 2022 |
  | 2 | 2021–2022 | 2023 |
  | 3 | 2021–2023 | 2024H1 |

- **Training und Test:** höchstens eine offene Position (Nicht-Überlappung).
- **Zulässig:** Trades ≥ 50 je Trainingsjahr, PF(S1G) ≥ 1,10, Netto > 0. Auswahl = höchste t-Statistik der Tages-PnL.
- **Kosten:** S1G (S1 abzüglich G26-Gutschrift 0,8 Tick je Rundreise) primär; S1 als Stresstest.
- **Gate** auf dem zusammengesetzten OOS-Teil:
  1. Trades ≥ 100; PF(S1G) ≥ 1,15; Netto S1 > 0.
  2. Jedes OOS-Jahr > 0.
  3. Block-Bootstrap p < 0,05.
  4. Zufallsregel p < 0,10.
  5. Zufallsrichtung p < 0,10: Gegenrichtung mit gleichem Stopabstand und Ausstieg, je Trade tickgenau ausgeführt.
  6. Beta-Überschuss > 0 mit p < 0,10.
- **Beschreibend:** Die nutzer-nahe Standardeinstellung (R20, k 2,0, a 1,5, R2, ohne Filter) wird je Jahr berichtet.

## Grenzen

- DEV 2021–2024H1 wurde in früheren Studien gesehen, nie aber von dieser Prozedur.
- Ein Bestehen ist ein Kandidat für VAL 2H2024; deren Öffnung braucht die ausdrückliche Freigabe des Nutzers.
- Keine Orders, kein Scharfschalten.

## Prüfungen vor dem Einfrieren

- **Unit-Tests:** Long-/Short-Ablauf, fehlende Aggression, gebrochener Docht, falsche Seite, nicht armiert, Berührung außerhalb des Fensters, Klassen/Regeln, gleitendes Delta-Mittel ohne aktuelle Kerze.
- **Synthetischer End-to-End-Test** mit Zufallsdaten:
  - Ein eingebautes Muster (R12, k 2,5, a 1,5, R2 mit cvd_div) wird in allen Folds in der richtigen Grundeinstellung gefunden, das Gate besteht.
  - Rauschen fällt durch.
- **Probelauf** 2021-02-01..08, nur Anzahlen und Laufzeit, keine PnL angesehen: 9 POIs/Tag, 0–6 Ereignisse je Grundeinstellung und Tag, etwa 0,7 s/Tag.
