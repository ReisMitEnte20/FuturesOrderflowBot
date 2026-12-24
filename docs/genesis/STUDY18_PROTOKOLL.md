# Studie 18 — Limit-Einstieg am POI, Orderflow-Management auf Range-Kerzen (Walk-Forward)

Vorab registriert und vor dem ersten Lauf eingefroren (`STUDY18_PROTOKOLL.lock.json`, Version STUDY18-v1).
Runner: `research/genesis-engine/study18.py`, Tests: `test_study18.py`.

## Anlass

In Studie 17 hat der Markt-Einstieg nach bestätigter Absorption + Aggression stabil verloren: Er ist spät und teuer, der Stop liegt weit weg. Scalper handeln dieses Bild mit einer **Limit-Order am Level** und steuern danach mit dem Orderflow.

## Strategie

1. **POIs** wie Studie 17: Vortageshoch/-tief, Vortagesschluss, VAH/VAL von Vortag und Vorwoche, Overnight-Hoch/-Tief. **Kein VPOC.**
2. **Armierung** tickgenau: Der Preis ist ≥ 8 Ticks vom POI entfernt, nach einem Ereignis bzw. einer Berührung außerhalb des Fensters ≥ 16 Ticks. Höchstens 2 Ereignisse je POI und Tag; Fenster 09:35–15:45 ET.
3. **Limit-Order** am POI (off = 0) bzw. 1 Tick davor auf der Anlaufseite (off = 1).
   - **Fill konservativ:** Ohne Orderbuch gilt die Order erst als gefüllt, wenn ein Trade den Limitpreis um ≥ 1 Tick durchhandelt. Gefüllt wird zum Limitpreis, ohne Slippage.
   - Prallt der Preis vorher ≥ 16 Ticks ab, ist das kein Fill; das POI wird neu armiert.
4. **Stop** s ∈ {6, 10} Ticks hinter dem Limitpreis (Marktausstieg, Fill bei min(Preis, Stop) − 1 Tick).
   - **Ziel** als Limit 1R/2R/3R: gefüllt bei Durchhandeln um 1 Tick, maximal 30/30/60 Minuten, danach Marktausstieg mit 1 Tick Slippage.
   - Die Regeln sind dieselben wie in fastexec, Gebühren aus `config/`.
5. **Management** (Range-Kerzen, Absorption L100/k2,0, Aggression a = 1,5 × mittleres |Delta| der 50 vorherigen Kerzen):
   - **NONE:** keines.
   - **OF12 / OF20:** Halten nur, wenn in den 3 Range-Kerzen (R12 bzw. R20) nach der Fill-Kerze eine Aggressions-Kerze in Fade-Richtung kommt **und** vorher seit der Fill-Kerze eine Absorptions-Kerze auf der Fade-Seite lag. Sonst Marktausstieg bei der Entscheidung der 3. Kerze (+ 100 ms).
   - **AGG12:** wie OF12, aber nur Aggression nötig.

**Kombinationen:** 2 off × 2 Stops × 4 Management × 3 Ziele = 48.

## Kontext-Merkmale (13, nur bis zum Fill)

- **POI-Klasse:** c_pdhl, c_pdc, c_pdva, c_pwva, c_on; **multi** = ≥ 2 Klassen.
- **vwap_f:** Fade auf der VWAP-Seite. **trend_f:** 30 Minuten in Fade-Richtung. **open90:** vor 11:00.
- **hvn:** HVN-Zone des Vortages am POI.
- **bub_att:** große Order (q 0,999) in Angriffsrichtung in den 60 s vor dem Fill.
- **dlt_att:** Delta der letzten 60 s in Angriffsrichtung.
- **fast:** schneller Anlauf, ≥ 0,15 × mittlere 20-Tage-Spanne in 5 Minuten.

**Filter:** keiner, 1 oder 2 Literale = 339. Varianten je Fold: 339 × 48 = **16.272**.

## Kosten

- **L1 (primär):** wie oben, d. h. Einstieg und Ziel als Limit ohne Slippage, Stop und Marktausstiege mit 1 Tick.
- **L2 (Stress):** Fill erst bei Durchhandeln um 2 Ticks, Marktausstiege mit 2 Ticks Slippage.

## Walk-Forward und Gate

- **Folds:** wie Studie 17 (2021 → 2022, 2021–22 → 2023, 2021–23 → 2024H1). Nicht-Überlappung in Training und Test.
- **Zulässig:** Trades ≥ 50 je Trainingsjahr, PF(L1) ≥ 1,10, Netto > 0. Auswahl = höchste t-Statistik der Tages-PnL.
- **Gate (OOS gesamt):**
  1. Trades ≥ 100; PF(L1) ≥ 1,15; Netto L2 > 0.
  2. Jedes OOS-Jahr > 0.
  3. Block-Bootstrap p < 0,05.
  4. Zufallsregel p < 0,10.
  5. **POI > Schatten:** Dieselben Regeln an Schatten-Niveaus (jedes POI ± 23 Ticks, ohne POI-Klasse) bringen OOS weniger. Das prüft, ob die POIs überhaupt etwas bedeuten.
  6. Beta-Überschuss > 0 mit p < 0,10.
- **Beschreibend:** alle 48 Kombinationen ohne Filter über die ganze DEV, POI gegen Schatten.

## Grenzen

- Ohne Orderbuch bleibt die Queue-Position unbekannt. Die Fill-Regel (Durchhandeln) ist konservativ, Adverse Selection bleibt aber möglich.
- DEV wurde früher gesehen, nicht aber von dieser Prozedur.
- Ein Bestehen ist ein Kandidat für VAL 2H2024 und braucht die Freigabe des Nutzers. Keine Orders.

## Prüfungen vor dem Einfrieren

- **Unit-Tests:**
  - Ziel/Stop/Prüf-/Zeitausstieg; Limit-Fill nur bei Durchhandeln; Abprall armiert neu; Fenster; Short-Seite; Management halten/aussteigen.
  - Die schnelle Simulation (laufendes Min/Max + Binärsuche) ist auf 400 Zufallspfaden identisch mit der Referenz-Simulation.
- **Synthetischer End-to-End-Test:**
  - Ein eingebautes Muster (off1, Stop 6, AGG12, R1, c_pdva) wird in allen 3 Folds exakt gefunden; der Schatten bleibt negativ, das Gate besteht.
  - Rauschen fällt durch.
- **Probelauf** 2021-02-01..05, nur Anzahlen und Ausstiegsgründe, keine PnL angesehen: 2–10 POI-Ereignisse je off und Tag, etwa 1,3 s/Tag.
  - Die Block-Suche in `limit_events` ergibt dieselben Ereignisse und Ausstiegsgründe wie die erste, langsame Fassung.
