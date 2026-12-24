# Studie 15 — Orderflow im Kontext (Zone × Absorption × Bubble, Zonen-Überlappung, Ausbruch/Retest)

Vorab registriert und vor dem ersten Ergebnislauf eingefroren (`STUDY15_PROTOKOLL.lock.json`). Version STUDY15-v1.
Runner: `research/genesis-engine/study15.py`, Tests: `test_study15.py`.

## Anlass

Studie 14 hat Familien einzeln bzw. paarweise geprüft: Zone + Absorption auf 1-Minuten-Kerzen, Zone + Delta. Kein Kandidat hat bestanden.

Wunsch des Nutzers: die Indikatoren **zusammen im Kontext** testen. Gemeint sind:

- HVN bzw. Volume-Profile-Zone, an der Absorption und große Orders (Bubbles) auftreten;
- Überlappung von Zonen aus verschiedenen Quellen;
- Momentum nach großen Orders mit Rücksetzer bzw. Ausbruch und Retest.

## Daten, Ausführung, Kosten

- **Daten:** MNQ-Tickdatenbank, nur DEV. Auswahl auf **DEV-A** 2021-01-01..2022-12-31, Bestätigung auf **DEV-B** 2023-01-01..2024-06-30. VAL/FINAL/CMP/FWD bleiben unberührt.
- **Bausteine** werden unverändert aus `study14.py` (STUDY14-v1, eingefroren) importiert: Footprint/Kerzen, Absorption-Schwelle, Bubbles, LVN, statische Berührung, HVN-Nachbau, `execute`, `controls`. Der Lauf bricht ab, wenn der Lock von Studie 14 nicht passt.
- **Ausführung:**
  - Entscheidungsfenster 09:35–15:45 ET, höchstens 15 Trades je Tag und Konfiguration.
  - Fill 100 ms nach der Entscheidung (fastexec, tickgenau). 1 MNQ.
  - Stopabstand 4–60 Ticks, sonst kein Trade.
- **Kosten:**
  - **Primär S1G:** S1 (1 Tick Slippage je Seite + Gebühren aus `config/`) abzüglich einer Gutschrift von 0,8 Tick je Rundreise. Grundlage ist G26: S1 ist gemessen etwa 0,4 Tick je Seite zu teuer.
  - **Stresstest S1** ohne Gutschrift; S2 nur beschreibend.

## Zonen-Quellen (10)

| Quelle | Definition |
|---|---|
| HVN60 / HVN240 | HVN-Zonen (Schwelle 70 %) aus abgeschlossenen 60- bzw. 240-Minuten-Profilen; erste Berührung nach Armierung |
| HVN1440 | HVN-Zonen (Schwelle 80 %) aus Tagesprofilen |
| PDV / PDP | VAH/VAL bzw. POC des RTH-Profils vom Vortag; erste Berührung nach ≥ 8 Ticks Abstand |
| PWV / PWP | VAH/VAL bzw. POC der letzten abgeschlossenen Woche (RTH) |
| LVN | Preise mit ≤ 15 % des Maximums in ≥ 2 der letzten 12 Fünf-Minuten-Profile (überlappende LVN) |
| VA5 | VAH/VAL-Kanten von ≥ 2 der letzten 12 Fünf-Minuten-Profile liegen ≤ 2 Ticks auseinander |
| ZZ | Überlappung: Berührung einer Zone, während ≤ 60 s vorher eine Zone **einer anderen Quelle** (gleiche Anlaufseite, ≤ 4 Ticks Abstand) berührt wurde. Die Zone ist die Vereinigung beider; höchstens ein Ereignis je 300 s und Seite. |

## Auslöser nach der Berührung (12 Modi)

Fade = Gegenrichtung zum Anlauf (Anlauf von oben → Long). Die Stops liegen hinter der fernen Zonenkante, s ∈ {4, 10} Ticks.

- **ABS1 / ABSR:** Heavy-Absorption-Kerze (Lookback 100, Faktor 2,0, Docht) auf der Fade-Seite. Kerze auf 1 Minute bzw. Range 20 Ticks, berührt die Zone, innerhalb von 180 s.
- **BUBA q:** absorbierte große Order. Eine Bubble ≥ Quantil q (0,999 / 0,9997, Mittel der letzten 20 Tage) in Angriffsrichtung an der Zone (±2 Ticks). Danach 30 s kein Weiterlaufen über 3 Ticks, und der Preis ist ≥ 1 Tick in Fade-Richtung zurück. Einstieg am letzten Trade der 30 s.
- **BUBI q:** initiative große Order in Fade-Richtung an der Zone (±4), Einstieg an der Bubble.
- **ABUB q:** Absorptions-Kerze (1 Minute) an der Zone **und** eine Bubble in Angriffsrichtung in derselben Kerze. Das ist die volle Kombination Zone × Absorption × Bubble.
- **BRKB q:** Ausbruch durch die Zone, d. h. ≥ 4 Ticks hinter der fernen Kante innerhalb von 300 s, ohne vorher 8 Ticks Abprall. Zusätzlich eine Bubble in Ausbruchsrichtung zwischen Berührung und Ausbruch. Einstieg mit dem Ausbruch, Stop hinter der nahen Kante.
- **BRKR q:** wie BRKB, danach Rücklauf an die ferne Kante (±1, innerhalb von 600 s, ohne Rückkehr über die nahe Kante) und 2 Ticks Abprall innerhalb von 120 s. Einstieg in Ausbruchsrichtung (große Order → Momentum → Rücksetzer → weiter).

**Ausstiege (5):** R1, R2 (Ziel 1R bzw. 2R, maximal 30 Minuten), R3 (3R, maximal 60 Minuten), T15, T60 (Zeitausstieg nach 15 bzw. 60 Minuten). Die längeren Haltedauern sind Absicht: Der Vorteil pro Trade war bisher kleiner als die Kosten.

**Raster Kontext:** 10 Quellen × 12 Modi × 2 Stops × 5 Ausstiege = 1.200 Konfigurationen.

## Familie ABSF (beschreibend, kontaminiert)

- Gegenrichtung zum Absorption-Fade aus Studie 14: mit der Absorption handeln, Stop hinter der Kerze.
- Kerzen 5 Minuten bzw. Range 20, Lookback 50, Faktor {2,5; 3,0}, Ausstiege {R2, R3, T15, T60}: 16 Konfigurationen.
- Die Richtung wurde **nach** Sicht auf DEV-A und DEV-B in Studie 14 gewählt. ABSF kann deshalb **nicht bestehen**; ein vollständig erfülltes Gate wird nur als Hinweis berichtet.

**Gesamt: 1.216 Konfigurationen, 7 Familien:** ZABS (ABS1+ABSR), BUBA, BUBI, ABUB, BRKB, BRKR, ABSF.

## Auswahl (nur DEV-A)

Je Familie die Konfiguration mit dem höchsten S1G-Netto unter Trades ≥ 150 und PF(S1G) ≥ 1,10. Ohne eine solche Konfiguration hat die Familie keinen Kandidaten.

## Gate (DEV-B, alle Bedingungen)

1. Trades ≥ 100; PF(S1G) ≥ 1,10; Erwartungswert (S1G) > 0.
2. Netto S1 > 0 (Stresstest ohne Gutschrift).
3. Kontrollen mit 20 Seeds: Zufallsrichtung pDir < 0,10 und kausales Timing-Placebo (+60..1800 s) pTime < 0,10; Basis S1.
4. Block-Bootstrap der Tages-PnL (S1G), Holm über die Familien mit Kandidat: ≤ 0,20.
5. Kein negatives Jahr (2023, 2024H1; S1G).
6. Beta-Überschuss gegenüber Halten im selben Zeitraum > 0 mit p < 0,10 (Basis S1).
7. Short-Seite nicht signifikant negativ.

## Mehrfachtests

- DSR mit N_known = bisher registrierte Konfigurationen + 1.216, N_cons = N_known + 30.
- Overfit-Diagnose: Spearman A↔B je Familie; die besten 10 aus A mit ihrem B-Ergebnis.

## Bedeutung eines Bestehens

- Ein bestandener Kandidat ist nur ein Kandidat für die Reserve VAL 2H2024; deren Öffnung braucht die ausdrückliche Freigabe des Nutzers.
- Keine Orders, kein Scharfschalten, keine Änderung an PULSE/Recorder/Bridge.

## Probelauf vor dem Einfrieren

- 4 Tage (2021-02-01..04), nur Anzahl der Berührungen/Kandidaten und Laufzeit (≈ 3,5 s/Tag), **keine PnL angesehen**.
- Ergebnis: Pro Tag etwa 7–20 HVN60-Berührungen, 50–58 LVN, 18–27 VA5 und 4–10 ZZ-Überlappungen. PD/PW-Berührungen sind selten (0–2).
