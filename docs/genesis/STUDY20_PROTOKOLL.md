# Studie 20 — POI-Absorption mit frühem Einstieg im Kerzen-Delta, Zeit-Ausstieg und Tagestrend (Walk-Forward)

Vorab registriert und vor dem ersten Lauf eingefroren (`STUDY20_PROTOKOLL.lock.json`, Version STUDY20-v1).
Runner: `research/genesis-engine/study20.py`, Tests: `test_study20.py`. Idee des Nutzers vom 24.12.2026 nach Sichtung der
Studie-17-Beispielcharts: „Man hätte früher einsteigen können, gerade als in der Kerze das Delta geflippt ist“, dazu
Zeit-Ausstieg und Tageskontext.

## Strategie

1. **POIs, Range-Kerzen, Berührung, Absorption:** unverändert wie Studie 17 (PDHL, PDC, PDVA, PWVA, ON; kein VPOC; R ∈ {12, 20, 32};
   k ∈ {2,0; 2,5}; Fenster 09:35–15:45 ET; höchstens 2 Ereignisse je POI und Tag). Bausteine werden aus `study17.py` importiert.
2. **Früher Einstieg (neu):** In den 3 Kerzen nach der Absorptions-Kerze wird Trade für Trade das laufende Delta der aktuellen
   Kerze verfolgt. Einstieg am **ersten Trade**, an dem
   - das laufende Kerzen-Delta in Fade-Richtung ≥ a × mittleres |Delta| der 50 vorherigen Kerzen ist (a ∈ {1,5; 2,5}) und
   - der Kurs auf der Fade-Seite der Eröffnung dieser Kerze liegt.

   Wird vorher (oder am selben Trade) der Docht der Absorptions-Kerze durchhandelt → Ereignis verworfen. Nur Trades bis zum
   Einstiegs-Trade werden benutzt (kein Vorgriff, per Test geprüft). Der Einstiegs-Trade muss im Fenster liegen.
3. **Ausführung:** Marktorder 100 ms nach dem Einstiegs-Trade (fastexec tickgenau, 1 Tick Slippage je Seite). Stop 1 Tick hinter
   dem Docht der Absorptions-Kerze (4–60 Ticks, sonst kein Trade).
4. **Ausstiege:** R1, R2 (je maximal 30 Minuten) oder **T15** (Zeit-Ausstieg nach 15 Minuten, Stop am Docht bleibt).

**Grundeinstellungen:** 3 R × 2 k × 2 a = 12, dazu 3 Ausstiege = 36 Kombinationen.

## Kontext-Merkmale (14, binär, nur bis zum Einstiegs-Trade)

- Die 13 Merkmale aus Studie 17 (c_pdhl, c_pdc, c_pdva, c_pwva, c_on, multi, cvd_div, vwap_f, hvn, bub_att, bub_agg, trend_f, open90).
  bub_agg zählt nur große Orders bis zum Einstiegs-Trade.
- **day_f (neu):** Kurs beim Einstieg auf der Fade-Seite der RTH-Eröffnung (09:30 ET), also Tagestrend in Trade-Richtung.

**Kontext-Filter:** keiner, ein Literal oder zwei Literale = 393 Filter. Insgesamt 393 × 36 = **14.148 Varianten je Fold**.

## Walk-Forward und Gate

Unverändert wie Studie 17 (Code der Auswertung aus `study17.py` übernommen, nur Namen geändert):

- Folds 2021 → 2022, 2021–2022 → 2023, 2021–2023 → 2024H1; Nicht-Überlappung in Training und Test.
- Zulässig: Trades ≥ 50 je Trainingsjahr, PF(S1G) ≥ 1,10, Netto > 0. Auswahl = höchste t-Statistik der Tages-PnL.
- Kosten: S1G primär, S1 als Stresstest.
- Gate auf dem OOS-Teil: Trades ≥ 100; PF(S1G) ≥ 1,15; Netto S1 > 0; jedes OOS-Jahr > 0; Block-Bootstrap p < 0,05;
  Zufallsregel p < 0,10; Zufallsrichtung p < 0,10; Beta-Überschuss > 0 mit p < 0,10.
- Beschreibend: R20, k 2,0, a 1,5, R2, ohne Filter, je Jahr; zusätzlich der Vergleich zu Studie 17 (gleiche Ereignisbasis, später Einstieg).

## Grenzen

- DEV 2021–2024H1 ist durch die Studien 4–19 stark genutzt; die Idee entstand nach Sichtung von zwei DEV-Beispielen (2023).
  Ein Bestehen ist deshalb höchstens ein Kandidat für VAL 2H2024; deren Öffnung braucht die ausdrückliche Freigabe des Nutzers.
- Trailing-Stop wird nicht getestet (fastexec ist eingefroren und kennt ihn nicht); der Zeit-Ausstieg T15 ist der Ersatz.
- Keine Orders, kein Scharfschalten.

## Prüfungen vor dem Einfrieren

- **Unit-Tests (5):** Raster/Regeln; Einstieg am ersten Schwellen-Trade; Trades nach dem Einstieg ändern nichts (kein Vorgriff);
  Kurs muss auf der Fade-Seite der Kerzeneröffnung liegen; gebrochener Docht verwirft; Short-Seite; fehlendes Delta-Mittel.
- **Synthetischer End-to-End-Test:** eingebautes Muster (Grundeinstellung 2, R2, day_f) besteht das Gate (152 Trades, alle
  Zufalls-p < 0,10); Rauschen fällt durch.
- **Probelauf** 2021-02-01..08, nur Anzahlen und Laufzeit, keine PnL angesehen: 9 POIs/Tag, 0–7 Ereignisse je Grundeinstellung und Tag, etwa 0,8–1,2 s/Tag.
