# Studie 23 — ORB mit korrektem Retest, harten Rauschfiltern und strukturellem Trailing-Stop

Vorab registriert und vor dem ersten Lauf eingefroren (`STUDY23_PROTOKOLL.lock.json`, Version STUDY23-v1).
Runner: `research/genesis-engine/study23.py`, Tests: `test_study23.py`.

## Anlass: Kritik des Nutzers an Studie 22 und am Trade-GIF (25.12.2026)

1. **Falscher Retest:** Am 11.01.2021 brach der Kurs über die Range, fiel sofort darunter zurück (Ablehnung) und kam dann von
   **unten** wieder an die Kante. Studie 22 wertete das als Retest und ging long. Es gab kein Momentum, kein Delta und keine
   Absorption der Verkäufer davor; der Trade lief in den Stop.
2. **Keine echte Filterung:** zu viele Bubbles (bei 47 Kontrakten 100–450 pro Tag gemessen). Jeder Indikator braucht eine harte
   Schwelle.
3. **Trailing-Stop fehlte:** erst Break-even, dann hinter den nächsten Rücksetzer, eine Absorption oder die Kante bzw. VAL des
   neuen Volumenbergs nachziehen.

Familie und Datenlage: ORB auf MNQ ist durch Studie 22 (DEV) und 22B (2019/2020) schon zweimal geprüft und durchgefallen.
Studie 23 korrigiert die Umsetzung. Sie ist trotzdem ein dritter Versuch derselben Familie auf denselben Daten; das wird bei der
Bewertung berücksichtigt (siehe Grenzen).

## Regeln (je Tag, MNQ, Zeiten ET, Minuten [t, t+1 min))

1. **Opening Range** OR15 bzw. OR30, Profil wie Studie 22 (`study22.or_levels`). Bruch = erster Minutenschluss jenseits ORH/ORL
   bis 12:00.
2. **Korrekter Retest** (Long; Short gespiegelt), Zone = [ORH, ORH + tol] mit tol = max(4 Ticks, 10 % der Range):
   - **Halten:** Jede Minute ab dem Bruch muss jenseits der Kante schließen. Ein Minutenschluss zurück in der Range bedeutet
     Ablehnung; das Ereignis wird verworfen.
   - **Retest von der Ausbruchseite:** Der Kurs war nach dem Bruch außerhalb der Zone und handelt dann in die Zone (innerhalb
     von 60 Minuten).
   - **Absorption:** Seit dem Retest muss Gegen-Aggressor-Volumen (Verkäufer) in der Zone ≥ Delta-Schwelle sein, während die
     Minuten halten.
   - **Momentum (tickgenau):** Danach steigt das laufende Minutendelta in Richtung auf ≥ Delta-Schwelle, und der Kurs liegt
     wieder außerhalb der Zone. Variante **DB** verlangt zusätzlich eine Delta-Bubble in Richtung in derselben Minute.
     **Einstieg an genau diesem Tick** (Marktorder, 100 ms Latenz, 1 Tick Slippage), nicht erst am Minutenschluss.
3. **Harte Rauschfilter** (je Indikator, kausal, Mittel der 20 Vortage, RTH):
   - Delta-Schwelle (Absorption und Momentum): 90-%-Quantil des |Minutendeltas|.
   - Momentum beim Bruch (Merkmal brk_mom): 97-%-Quantil des |Minutendeltas|.
   - **Delta-Bubble:** laufendes 1-Sekunden-Delta ≥ 99,9-%-Quantil des |1-Sekunden-Deltas|. Das ergibt etwa 10–30 Bubbles pro
     Tag (früher 100–450).
   - **Heavy Absorption** (Logik aus `study14`, Indikator des Kollegen): Zelle ≥ Mittelwert + 3,0 × Standardabweichung der
     letzten 100 Kerzen **und** ≥ 100 Kontrakte.
   - **HVN** (Indikator des Kollegen, `study14.hvn_zones`): Zonen aus dem Vortagesprofil, Schwelle 70 %.
4. **Stops:** RLOW = Extrem seit dem Retest ∓ 1 Tick; OR25 = Kante ∓ 25 % der Range. Abstand 8–600 Ticks.
5. **Ausstiege und Positionsführung:**
   - **R2:** Ziel 2 × tatsächliches Risiko.
   - **EOD:** kein Ziel, Flat 15:59.
   - **BE_SW:** bei +1R Stop auf Break-even inklusive Kosten (Gebühren + 1 Tick). Danach Trailing hinter den nächsten
     bestätigten **Rücksetzer** auf 5-Minuten-Kerzen: Tief[k−1] < Tief[k−2] und < Tief[k], bekannt am Schluss von Kerze k.
   - **BE_ABS:** Break-even wie oben, danach Trailing unter das Tief jeder 1-Minuten-Kerze mit **Heavy Absorption** der
     Gegenseite im Docht.
   - **BE_VA:** Break-even wie oben, danach Trailing unter die **VAL** (Short: VAH) jedes abgeschlossenen 30-Minuten-Abschnitts
     nach dem Einstieg, also unter die Kante des neuen Volumenbergs.
   - Für alle gilt:
     - Ein Trailing-Stop wird nur nachgezogen, nie zurückgesetzt.
     - Er wirkt ab dem ersten Trade ≥ 100 ms nach der Anforderung; angefordert wird beim ersten Trade nach dem
       Kerzen- bzw. Abschnittsende.
6. **Positionsmanager:** eigener Code mit den fastexec-Regeln. Gleichheit mit fastexec für Ziel, EOD und Break-even ist per Test
   auf mehr als 300 Zufallssignalen abgesichert.
7. **Kontrolle:** Gegenrichtung mit gleichem Stopabstand ab Fill und gleicher Ausstiegsart; Trailing aus den Ereignissen der
   Gegenrichtung.

**Grundeinstellungen:** 2 OR × 2 Auslöser × 2 Stops = 8, dazu 5 Ausstiege = 40 Kombinationen.
**Kontext-Merkmale** (4):
- dtrend: Tages-Trend wie Studie 22.
- pre_agg: in den 15 Minuten vor dem Bruch eine Delta-Bubble in Richtung nahe der Kante, also Liquidität an der Kante wird
  genommen.
- hvn_clear: keine Vortages-HVN-Zone zwischen Einstieg und Einstieg + 1 Range.
- brk_mom: Delta der Bruchminute ≥ 97-%-Schwelle.

Filter: keiner, ein oder zwei Literale = 33. Zusammen 33 × 40 = **1.320 Varianten je Fold**.

## Auswertung und Gate

- **DEV-Walk-Forward wie Studie 22** (Folds 2021→2022, 2021–22→2023, 2021–23→2024H1; Zulässigkeit, Auswahl und Kontrollen
  gleich). Gate DEV:
  - Trades ≥ 100;
  - PF(S1G) ≥ 1,15;
  - S1 > 0;
  - jedes OOS-Jahr > 0;
  - Bootstrap p < 0,05;
  - Zufallsregel p < 0,10;
  - Zufallsrichtung p < 0,10.
- **Robustheit 2019/2020** (Registerblöcke Y2019 robustness, Y2020 stress): Die **im dritten Fold gewählte Regel** wird
  unverändert auf 2019-05-06..2020-12-31 angewendet. Gate:
  - Netto S1G > 0;
  - Netto S1 > 0;
  - PF ≥ 1,10;
  - Trades ≥ 40.
- Beschreibend dazu: Standard OR15 / DB / RLOW / BE_SW ohne Filter und alle 40 Kombinationen ohne Filter.
- **Bestanden heißt:** DEV-Gate **und** Robustheits-Gate erfüllt. Erst dann käme ein eigenes Protokoll für VAL 2H2024 (nur mit
  Freigabe des Nutzers).

## Grenzen

- Dritter Versuch der ORB-Familie auf denselben Daten. DEV ist durch 22 Studien verbraucht, 2019/2020 für ORB einmal benutzt
  (22B). Ein Bestehen ist deshalb nur ein schwacher Kandidat.
- Absorption ohne Orderbuch: nur über Aggressor-Volumen in der Zone bei haltendem Kurs (kein DOM, keine Limit-Orders sichtbar).
- Keine Orders, kein Scharfschalten.

## Prüfungen vor dem Einfrieren

- **Unit-Tests (11):**
  - Raster;
  - laufende Summen je Minute/Sekunde;
  - Minutenschlüsse;
  - Gleichheit mit fastexec (Ziel/EOD/Break-even, > 300 Vergleiche);
  - Trailing zieht nach und wirkt erst nach dem Break-even;
  - Rücksetzer-Erkennung;
  - korrekter Retest → Einstieg;
  - **abgelehnter Ausbruch mit Retest von unten → kein Trade**;
  - ohne Absorption bzw. ohne Momentum → kein Trade;
  - Bubble-Pflicht bei DB;
  - End-to-End-Tag (Stop = Retest-Tief − 1, Kontextbits).
- **Synthetischer Report:** Das eingepflanzte Muster (OR15 / DB / RLOW / BE_SW bei pre_agg) wird in allen 3 Folds gewählt und
  besteht das DEV-Gate (152 Trades, alle p ≤ 0,0002). Zwei Rauschläufe fallen durch (Zufallsregel p 0,55 bzw. 0,49).
- **Probelauf** 2021-01-04..15 (nur Anzahlen):
  - 0–8 Ereignisse pro Tag, etwa 0,1–0,4 s pro Tag;
  - Delta-Schwelle ≈ 270, Bubble-Schwelle ≈ 150 Kontrakte;
  - **am 11.01.2021 (Beispiel des Nutzers) kein Ereignis mehr**.
