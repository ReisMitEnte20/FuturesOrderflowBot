# Studie 22 — NY-Opening-Range-Breakout mit Volumenprofil, gefiltertem Orderflow und Tages-Trend (Walk-Forward)

Vorab registriert und vor dem ersten Lauf eingefroren (`STUDY22_PROTOKOLL.lock.json`, Version STUDY22-v1).
Runner: `research/genesis-engine/study22.py`, Tests: `test_study22.py`.

Auftrag des Nutzers vom 25.12.2026:
- Strategie nach einer Video-Zusammenfassung bauen: Opening-Range-Breakout im New-York-Handel, Volumenprofil als Rahmen,
  Orderflow-Bestätigung (Aggression/Absorption), statistisch abgeleitete Kursziele („Schutzlevel“).
- Rauschen filtern: nur große Bubbles, Delta nur ab einer Schwelle.
- **Tages-Trend** statt 30-Minuten-Trend.

Vorwissen: Crabel 1990 (ORB; enge Opening Ranges brechen besser) und Zarattini/Aziz 2023 (ORB auf QQQ/TQQQ). Die Regeln
stammen aus diesen Quellen und der Video-Zusammenfassung, nicht aus DEV-Daten.

## Strategie (je Tag, MNQ, Zeiten ET)

1. **Opening Range:** OR15 = 09:30–09:45, OR30 = 09:30–10:00. ORH/ORL aus den Einzeltrades. Volumenprofil des OR-Fensters
   liefert POC, VAH und VAL (70 %, `profile1d.value_area`).
2. **Bruch:** Die erste Minute nach der OR, deren Schlusskurs (letzter Trade der Minute) über ORH oder unter ORL liegt, bis
   12:00. Die Bruchseite legt die Richtung fest. Je Tag und OR-Länge gibt es höchstens einen Trade pro Einstiegsart.
3. **Einstiegsarten:**
   - **BRK:** Marktorder am Schluss der Bruchminute.
   - **AGR (Aggression, hoher Aufwand, hohes Ergebnis):** in der Bruchminute oder den 2 folgenden Minuten, solange der
     Schlusskurs außerhalb der OR bleibt. Bedingung: Minutendelta in Richtung ≥ Delta-Schwelle **und** mindestens eine
     gefilterte große Marktorder (Bubble) in Richtung.
   - **RET (Nachladezone):** Innerhalb von 60 Minuten nach dem Bruch berührt ein Trade die OR-Kante. Eingestiegen wird bei
     der ersten Minute danach (einschließlich der Berührungsminute), die außerhalb schließt und ein Minutendelta in Richtung
     ≥ Delta-Schwelle hat. Das bildet „Absorption an der Kante, dann Aggression“ ab. Schließt eine Minute vorher hinter dem
     OR-POC, wird das Ereignis abgebrochen. Eingestiegen wird mit Marktorder; das ist konservativer als ein Limit an der Kante.
4. **Rauschfilter (kausal, nur Vortage):**
   - Delta-Schwelle = Mittel der letzten 20 Vortage des 90-%-Quantils von |Minutendelta| im RTH-Handel.
   - Bubble = aufeinanderfolgende Trades mit gleichem Zeitstempel und gleicher Seite (`study14.bubbles`). Groß heißt
     ≥ Mittel der 20 Vortage des 99,97-%-Quantils.
   - Kleinere Bubbles und Deltas werden ignoriert.
5. **Stops:**
   - S_POC: 1 Tick hinter dem OR-POC.
   - S_VA: 1 Tick hinter VAL (Long) bzw. VAH (Short) des OR-Profils.
   - Stopabstand 8–800 Ticks, sonst kein Trade.
6. **Ausstiege:**
   - PT (Schutzlevel): Ziel = Kante ± k × OR-Range.
     - Für jedes Ereignis wird k ∈ {0,25; 0,5; 0,75; 1,0; 1,5; 2,0} ausgeführt.
     - Im Report wählt jeder Fold k **nur aus den Trainingstagen**: den Rasterwert, der dem Median bzw. dem 30-%-Quantil der
       Ausdehnung nach dem Bruch am nächsten liegt (max. side × (Preis − Kante) / Range bis 15:59, ohne Stop). Daraus
       entstehen PTmed und PTq30.
     - Liegt das Ziel bei der Entscheidung weniger als 4 Ticks vor dem Kurs, gibt es keinen Trade.
   - R2: 2 × tatsächliches Risiko.
   - EOD: Ausstieg um 15:59 (Flat-Zwang).
7. **Ausführung:**
   - fastexec, tickgenau.
   - Marktorder frühestens 100 ms nach dem Entscheidungs-Trade.
   - 1 Tick Slippage je Seite.
   - Stop vor Ziel; ein Ziel gilt erst als erreicht, wenn es um ≥ 1 Tick durchhandelt wird.
   - 1 MNQ; Kosten aus `config/`.
   - Kontrolle: Gegenrichtung mit gleichem Stopabstand und gleichem Zielabstand ab Fill.

**Grundeinstellungen:** 2 OR × 3 Einstiege × 2 Stops = 12, dazu 4 Ausstiege (PTmed, PTq30, R2, EOD) = 48 Kombinationen.

## Kontext-Merkmale (3, binär, kausal)

- **dtrend (Tages-Trend):** Vortagesschluss (RTH) gegenüber dem Mittel der letzten 20 RTH-Schlüsse; Trade in diese Richtung.
- **pdva:** Entscheidungskurs liegt außerhalb der Value Area des Vortags (RTH) in Trade-Richtung, also Annahme außerhalb des
  Vortageswerts.
- **nrw:** OR-Range kleiner als der Median der 20 Vortage (Crabel).

**Kontext-Filter:** keiner, ein Literal oder zwei Literale verschiedener Merkmale = 19. Insgesamt 19 × 48 = **912 Varianten je Fold**.

## Walk-Forward und Gate (wie Studien 17/20/21)

- **Folds:** 2021 → 2022, 2021–2022 → 2023, 2021–2023 → 2024H1. Je Tag und Grundeinstellung höchstens ein Trade, daher keine
  Überlappung.
- **Zulässig:** Trades ≥ 50 je Trainingsjahr, PF(S1G) ≥ 1,10, Netto > 0. Ausgewählt wird die höchste t-Statistik der Tages-PnL.
- **Kosten:** S1G primär (G26-Gutschrift 0,8 Tick je Round Trip), S1 als Stresstest.
- **Gate auf dem OOS-Teil:**
  - Trades ≥ 100;
  - PF(S1G) ≥ 1,15;
  - Netto S1 > 0;
  - jedes OOS-Jahr > 0;
  - Block-Bootstrap p < 0,05;
  - Zufallsregel p < 0,10;
  - Zufallsrichtung p < 0,10;
  - Beta-Überschuss > 0 mit p < 0,10.
- **Beschreibend:**
  - alle 12 Grundeinstellungen × 4 Ausstiege ohne Filter, je Jahr;
  - Quantile der Ausdehnung nach dem Bruch;
  - video-naher Standard OR15 / RET / S_POC / PTmed.

## Grenzen

- **DEV-Nutzung:** DEV 2021–2024H1 ist durch die Studien 4–21 stark genutzt. ORB ist eine neue Familie mit Vorwissen von
  außen, und die Suche ist bewusst klein (912 Varianten). Ein Bestehen ist trotzdem höchstens ein Kandidat für VAL 2H2024.
  Deren Öffnung braucht die ausdrückliche Freigabe des Nutzers.
- **Kein Nachbau des Video-Modells:** Das KI-Modell aus dem Video („IVB“, Deep Charts) ist nicht verfügbar und wird nicht
  nachgebaut. Die Schutzlevel sind hier die empirische Ausdehnungs-Verteilung aus dem Training.
- **Kein Orderbuch:** Bid/Ask, DOM und Orderbuch fehlen. Absorption wird nur über Kursverhalten an der Kante plus
  Aggressor-Delta abgebildet; Bubbles sind Marktorder-Cluster aus Einzeltrades.
- Keine Orders, kein Scharfschalten.

## Prüfungen vor dem Einfrieren

- **Unit-Tests (9):**
  - Raster;
  - Minutenstatistik (leere Minute übernimmt den Vorwert);
  - erster Bruch;
  - AGR (nur 3 Minuten, zurück in der Range = kein Trade, Bubble nötig);
  - RET (Berührung, POC-Abbruch, keine Aggression = kein Trade);
  - Ausdehnung bis Flat;
  - Kontext erst mit 20 Vortagen, Trendvorzeichen;
  - Schutzlevel nur aus Trainingstagen.
- **Synthetischer Handelstag** durch fastexec:
  - Long-Bruch nach 09:50;
  - Fill 100 ms nach der Entscheidung + 1 Tick;
  - Ziel = Kante + 1,0 × Range;
  - POC-Stop wird vom Pendel geholt (Stop POC − 1, Fill − 1 Tick);
  - Gegenrichtung (EOD) verliert;
  - ohne 20 Vortage kein Handel.
- **Synthetischer Report:**
  - eingepflanztes Muster (OR15 / RET / S_POC / EOD bei dtrend) besteht das Gate (212 Trades, alle Zufalls-p ≤ 0,0002) und
    wird in allen 3 Folds gewählt;
  - zwei Rauschläufe fallen durch (Zufallsregel-p 0,66 bzw. 0,11).
- **Probelauf** 2021-01-04..11, nur Anzahlen und Laufzeit (keine PnL angesehen):
  - 8–12 Ereignisse je Tag (alle Basen vertreten);
  - etwa 0,2 s/Tag;
  - Delta-Schwelle ≈ 270 Kontrakte/Minute, Bubble-Schwelle ≈ 47 Kontrakte.
