# Studie 19 — POI-Durchbruch mit Fortsetzung, Orderflow-Kontext (Walk-Forward)

Vorab registriert und vor dem ersten Lauf eingefroren (`STUDY19_PROTOKOLL.lock.json`, Version STUDY19-v1).
Runner: `research/genesis-engine/study19.py`, Tests: `test_study19.py`.

## Anlass und Kontamination (ehrlich)

Mehrere frühere Befunde auf DEV deuten auf Fortsetzung nach Durchbrüchen echter Levels:

- Studie 14 wählte als einzigen Kandidaten LVL|PDVA|BREAK.
- In Studie 16 war B|T60|z_hvn in allen 3 Testjahren positiv.
- In Studie 18 setzen sich Durchhandlungen an echten POIs stärker fort als an Schatten-Niveaus.

Die **Richtung** dieser Studie ist also aus DEV abgeleitet. Ein Bestehen ist daher höchstens ein Kandidat für VAL 2H2024, und deren Öffnung braucht die ausdrückliche Freigabe des Nutzers.

## Strategie

1. **POIs** wie Studie 17/18: Vortag Hoch/Tief/Schluss, VAH/VAL von Vortag und Vorwoche, Overnight Hoch/Tief. **Kein VPOC.**
2. **Ereignis:** Armierung wie Studie 18 (≥ 8, danach ≥ 16 Ticks Abstand); Berührung im Fenster 09:35–15:45 ET; dann ein Trade, der das POI um **x ∈ {2, 4} Ticks durchhandelt**. Höchstens 2 Ereignisse je POI und Tag.
3. **Einstieg:** Marktorder in Durchbruchsrichtung an diesem Trade (fastexec, 100 ms, S1).
4. **Stop** s ∈ {6, 10} Ticks hinter dem POI. **Ausstieg** R1/R2 (maximal 30 Minuten), R3 (maximal 60 Minuten) oder T60.

**Kombinationen:** 2 × 2 × 4 = 16.

## Kontext-Merkmale (14)

- **POI-Klasse:** c_pdhl, c_pdc, c_pdva, c_pwva, c_on; **multi** = ≥ 2 Klassen.
- **vwap_b:** Durchbruchsrichtung auf der VWAP-Seite. **trend_b:** 30-Minuten-Trend in Durchbruchsrichtung. **open90:** vor 11:00.
- **hvn:** HVN-Zone des Vortages am POI.
- **bub_b:** große Order (q 0,999) in Durchbruchsrichtung in den 60 s davor. **dlt_b:** Delta der letzten 60 s in Durchbruchsrichtung.
- **fast:** schneller Anlauf.
- **abs_fail:** gescheiterte Absorption. In den 3 abgeschlossenen R12-Kerzen davor lag am POI (± 4) eine Absorptions-Kerze auf der Fade-Seite, und trotzdem bricht der Preis durch.

**Filter:** keiner, 1 oder 2 Literale = 407. Varianten je Fold: 407 × 16 = **6.512**.

## Walk-Forward, Kosten, Gate

- **Folds, Zulässigkeit und Auswahl** wie Studie 17: Trades ≥ 50 je Trainingsjahr, PF ≥ 1,10, Netto > 0, höchste t-Statistik, Nicht-Überlappung.
- **Kosten:** S1G (S1 − 0,8 Tick je Rundreise, G26) primär; S1 als Stresstest.
- **Gate (OOS gesamt):**
  1. Trades ≥ 100; PF(S1G) ≥ 1,15; Netto S1 > 0.
  2. Jedes OOS-Jahr > 0.
  3. Block-Bootstrap p < 0,05.
  4. Zufallsregel p < 0,10.
  5. POI > Schatten (gleiche Regeln an POI ± 23 Ticks).
  6. Beta-Überschuss > 0 mit p < 0,10.
- **Beschreibend:** alle 16 Kombinationen ohne Filter, POI gegen Schatten.

## Prüfungen vor dem Einfrieren

- **Unit-Tests:** Raster/Spalten, Regelanzahl, gescheiterte Absorption (Seite, Fenster).
- **Synthetischer End-to-End-Test:** Ein eingebautes Muster (x4, s10, R2, abs_fail) wird in allen 3 Folds exakt gefunden, das Gate besteht; Rauschen fällt durch.
- **Probelauf** 2021-02-01..05, nur Anzahlen, keine PnL angesehen: 2–10 POI-Ereignisse je x und Tag, etwa 0,8 s/Tag.
