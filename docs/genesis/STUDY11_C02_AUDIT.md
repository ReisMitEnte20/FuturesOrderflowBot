# Unabhängiges Audit STUDY11/C02 „Rauschband“ (nur DEV)

**Prüfer:** nicht Autor von `study11.py` (Studie 11 committet in a32c5f70).

**Umfang:**
- Code-Audit auf Lookahead und Lecks mit gezielten Mutanten;
- tickgenaue Nachrechnung aller C02-Trades;
- post-hoc-Diagnosen.

**Was dieses Audit nicht ist:**
- Kein neuer Test und keine neue Konfiguration.
- **Kein Log-Eintrag:** Es ist eine Diagnose einer bestehenden, bereits geloggten Konfiguration (`STUDY11/C02`). Es gibt keine neuen
  Kandidaten, das Budget N bleibt unverändert.
- Keine reservierten Daten, keine VAL.
- Alle Diagnosen sind **post hoc und deskriptiv**; sie ändern das eingefrorene Studie-11-Ergebnis („nicht bestanden“) nicht.

Werkzeuge:
- [`research/genesis-engine/audit_c02.py`](../../research/genesis-engine/audit_c02.py), Tests
  [`test_audit_c02.py`](../../research/genesis-engine/test_audit_c02.py);
- Ergebnisse lokal (nicht im Repo) unter `A:/FOB-Data/_state/research/audit_c02/`.

## Kurzfazit

| Frage | Antwort |
|---|---|
| Leck/Lookahead in C02 gefunden? | **Nein.** Ein Implementierungsbefund, kein Leck: Flat 16:59 statt 15:59 (siehe 1.7) |
| Nachbau reproduziert Studie 11? | **Ja.** 846 Handelstage, S1/S2/S3, 0 Abweichungen (Einstiegszeit, Seite, Ausstiegszeit, Netto) |
| Tickgenau gegen Balken | **identisch:** 739/739 Trades S1 und S2, Abweichung 0,00 USD (Mittel/Median/Max), Fills und Ausstiegspreise 100 % gleich |
| Warum scheitert das Timing-Placebo? | **Das Placebo ist für diese Regelklasse nicht kausal.** 88,5 % seines Gewinns stammen aus Einstiegen **vor** dem Bandbruch mit der erst beim Bruch bekannten Seite |
| Ernsthafter Kandidat für einen unabhängigen Test? | **Ja**, mit Vorbehalten (Konzentration, schwacher DSR, Flat-Abweichung, DEV vielfach gesehen). Begründung in Abschnitt 4 |

## 1. Code-Audit (`study11.py`)

### 1.1 Band σ(m)

- `Hist11.sigma()` mittelt die Bewegungsprofile |c(m)/O − 1| aus `Hist11.na`.
- `na` wird nur über `Hist11.add(upd)` gefüllt. In `cmd_run` passiert das **nach** `run_day`, also mit den Vortagen (maximal 14
  gültige Sitzungen mit ≥ 371 RTH-Minuten).
- **Der heutige Tag ist ausgeschlossen.** Fehlt eine Minute in einer der 14 Sitzungen, ist σ(m) NaN, und der Prüfpunkt entfällt
  (konservativ).
- Mutanten:
  - „Band inkl. heutigem Profil“ wird von der Präfix-Prüfung erkannt;
  - „Update vor dem Tag“ wird von der Ablaufprüfung erkannt.

### 1.2 Gap-Anpassung

- O = Eröffnung des 09:30-Balkens; sie ist ab 09:31 bekannt, die Prüfungen beginnen um 10:00.
- PC = `hist.pc` = RTH-Schluss des **vorherigen Cache-Tags** (letzter Preis vor 16:00 bzw. Sitzungsende), gesetzt durch dessen Update.
- **Zur Entscheidungszeit verfügbar.**
- Randbefund: An 7 Handelstagen mit Trades fehlte der unmittelbare Vortag im Cache (Status PARTIAL). PC stammt dann vom vorletzten
  Handelstag. Das ist kein Leck (älter, nicht neuer) und vernachlässigbar.
- Mutante „Gap mit heutigem RTH-Schluss“ wird erkannt.

### 1.3 Entscheidung und Einstieg

- Prüfzeit T ∈ {10:00, …, 15:30}.
- c = Schluss des letzten Balkens mit Beginn < T; σ-Index = Minute dieses Balkens; VWAP über die Balken 09:30..T − 1 min.
- Einstieg über `batch1m.simulate_one` an der **Eröffnung des ersten Balkens ≥ T** ± Slippage.
- Mutanten werden erkannt:
  - „Entscheidung mit dem offenen Balken ab T“;
  - „Einstieg am Signalbalken“.

### 1.4 Ausstieg und Drehen

- Der Ausstieg wird nur an Prüfzeiten mit demselben geschlossenen Schluss und VWAP entschieden.
- Ausgeführt wird an der Eröffnung des ersten Balkens ≥ Prüfzeit (der Trade wird ab dem Einstieg mit dem neuen Ausstieg neu simuliert;
  der Stop wird ab dem Einstiegsbalken geprüft). Gedreht wird zur selben Prüfzeit.
- **Kausal.**
- Der Katastrophen-Stop (Median 1.688 Ticks) wurde **nie** ausgelöst; alle 739 Ausstiege sind Zeit- bzw. Regel-Ausstiege.

### 1.5 Tagesauswahl und Aufwärmen

- Gehandelt wird ab dem 41. Cache-Tag (`k ≥ 40`), dazu braucht es 14 gültige Bandsitzungen und einen Katastrophen-Stop aus 20 Vortagen.
- 846 Handelstage, davon 503 mit mindestens einem C02-Trade.
- Keine Auswahl nach Ergebnis.

### 1.6 Timing-Placebo, genaue Ziehung

- Je Trade und Seed wird eine Minute T2 gleichverteilt aus 10:00..15:29 gezogen. Gehandelt wird mit **gleicher Seite** und gleichem
  Stop, Ausstieg bei T2 + (Ausstiegsplan − T), gekappt auf Flat.
- **T2 kann vor T liegen** (im Mittel 32,5 % der Placebo-Einstiege). Die Seite ist aber erst beim Bandbruch zur Zeit T bekannt.
  Liegt T2 < T, weiß das Placebo also schon, in welche Richtung der Tag bis T läuft.
- **Lookahead im Placebo, nicht in der Regel.** Der Test bestätigt, dass das Werkzeug die Ziehung exakt nachbildet: p_time
  nachgerechnet = 1,00, Mittel +29.392 wie in Studie 11.

### 1.7 Implementierungsbefund: Flat 16:59 statt 15:59 (kein Leck)

- Das Protokoll sagt für C02: „Flat 15:59 bzw. Sitzungsende − 1 min“ und „für C02/C03 gilt der Zeitausstieg ohnehin vorher“.
- `Day11.flat` ist aber für alle Hypothesen Sitzungsende − 1 min, an normalen Tagen also **16:59 ET**.
- **36,3 % der C02-Trades** laufen bis 16:59; das Paper schließt um 16:00.
- **Wirkung (deskriptiv):** Mit Flat 15:59 wären es netto +12.146 statt +13.618 (PF 1,36 statt 1,40), also −1.472 USD (−11 %).
- Die Beta-Basislinie in Studie 11 nutzt denselben Flat, ist also intern konsistent.
- Kein Leck, aber eine Abweichung von Protokolltext und Paper. Ein Folgetest muss das explizit festlegen.

### 1.8 Tests

`test_audit_c02.py`, 6 Tests, alle grün. Alle 6 gezielten Mutanten werden erkannt:
- Band mit heutigem Tag;
- Gap mit heutigem Schluss;
- Entscheidung mit offenem Balken;
- Einstieg am Signalbalken;
- Update vor dem Tag;
- „kausales“ Placebo mit Minuten vor dem Signal.

Dazu kommen der Abgleich Balken = Ticks auf synthetischen Ticks und die Prüfung der Placebo-Werkzeuge.

## 2. Tickgenaue Nachrechnung (fastexec)

- Alle C02-Trades aus DEV laufen mit **denselben Entscheidungen** einzeln durch `fastexec.run_signals`: Entscheidung am letzten Tick vor
  T, Fill am ersten Tick ≥ T ± Slippage, fester Stop ab Fill, Ausstieg am ersten Tick ≥ Ausstiegsplan.
- Die Ticks werden je Tagesdatei durch den Resource-Guard gelesen.

| | Trades | Balken netto | Tick netto | Δ Mittel / Median / Max je Trade | Fill gleich | Ausstiegspreis gleich |
|---|---|---|---|---|---|---|
| S1 | 739 | +13.618,08 | +13.618,08 | 0,00 / 0,00 / 0,00 | 100 % | 100 % |
| S2 | 739 | +12.879,08 | +12.879,08 | 0,00 / 0,00 / 0,00 | 100 % | 100 % |

**Einordnung:**
- Die Gleichheit ist erwartbar: Die Balken-Eröffnung ist der erste Tick der Minute, und kein Trade erreichte den Stop. Damit gibt es
  keine Mehrdeutigkeit innerhalb eines Balkens.
- Die Ausführungsannahme bleibt **letzter Handelspreis ± 1 bzw. 2 Ticks**, ohne Spread- und Queue-Modell (Bid/Ask werden nicht
  verwendet).
- Bei Ø |Bruttobewegung| ≈ 223 Ticks je Trade ist C02 gegen 1–3 Ticks Kosten wenig empfindlich: S3 ist laut Studie 11 ebenfalls
  positiv.

## 3. Diagnosen (post hoc, deskriptiv, kein Gate)

### (a′) Zerlegung des Original-Placebos (20 Seeds, exakt nachgezogen)

| | Mittel netto | Anteil Einstiege | Netto je Trade |
|---|---|---|---|
| Placebo-Einstiege **vor** dem Signal (T2 < T) | **+26.021** | 32,5 % | **+108,39** |
| Placebo-Einstiege **nach** dem Signal (T2 ≥ T) | +3.371 | 67,5 % | +6,73 |
| Summe (= Studie-11-Placebo) | +29.392 | | |
| C02 echt | +13.618 | | +18,43 |

- **88,5 % des Placebo-Gewinns stammen aus Einstiegen vor dem Bandbruch**, mit einer Seite, die man dann noch nicht kennen kann.
- Die Hypothese des Hauptstrangs ist damit bestätigt: Das Placebo ist für Ausbruch- und Fortsetzungsregeln nicht kausal und als
  Kontrolle ungeeignet.
- Ein Leck in C02 würde sich anders zeigen. Das Placebo wäre dann auch **nach** dem Signal stark, oder die Präfix- und Mutanten-Tests
  schlügen an. Beides ist nicht der Fall.

### (a) Kausales Timing-Placebo wie beauftragt

- Definition: Einstieg in [T, Ausstiegsplan), gleiche Seite, gleicher Ausstieg.
- Ergebnis: Mittel **−15.375** (min −18.996, max −12.642), Anteil ≥ echt 0/20.
- **Vorsicht, in die andere Richtung verzerrt:** Der Ausstiegsplan der Regel ist eine **Stoppzeit**. Die Position wird geschlossen,
  wenn der Preis unter Band oder VWAP zurückfällt. Ein später Einstieg innerhalb des Trades kauft im Mittel teurer, als der
  Regelausstieg verkauft.
- Das Ergebnis taugt also **nicht** als Beleg für C02. Es wird nur der Vollständigkeit halber berichtet.

### (a″) Kausales Placebo ohne Stoppzeit-Verzerrung (vom Prüfer ergänzt)

- Echter Einstieg T bis Flat (feste Uhrzeit) gegen einen zufälligen späteren Einstieg T2 ∈ [T, min(Flat, 15:30)) bis Flat, gleiche
  Seite und gleicher Stop.
- Echt (Einstieg T, halten bis Flat): **+23.036**.
- Placebo: Mittel **+11.069** (min +3.472, max +15.533), **0/20 ≥ echt**.
- **Lesart:**
  - Der Zeitpunkt des Bandbruchs trägt Information. Ein späterer Einstieg derselben Richtung verliert etwa die Hälfte.
  - Bemerkenswert: „Halten bis Flat“ liegt über der Regel mit Trailing-Ausstieg (+13.618). Das ist nur eine Beobachtung, **kein neuer
    Kandidat**.

### (b) Verschobenes Signal (gleiche Seite, gleicher Ausstiegsplan; entfällt, wenn der Einstieg nicht vor dem Plan liegt)

| Verschiebung | Trades | Netto S1 |
|---|---|---|
| 0 (echt) | 739 | +13.618 |
| +15 min | 739 | +10.225 |
| +30 min | 504 | +9.346 |
| +60 min | 399 | +6.592 |

Das Netto fällt monoton, bleibt aber positiv, obwohl dieselbe Stoppzeit-Verzerrung wie bei (a) dagegen wirkt. Die Fortsetzung hält
über den Bruch hinaus an.

### (c) Bandbreite (nur Stabilitätsprüfung, kein Kandidat)

| Band | Trades | PF | Netto | 2021 | 2022 | 2023 | 2024 H1 |
|---|---|---|---|---|---|---|---|
| 0,8 × σ | 879 | 1,36 | +15.334 | +3.623 | +5.326 | +5.523 | +862 |
| 1,0 × σ (C02) | 739 | 1,40 | +13.618 | +3.544 | +3.717 | +4.814 | +1.543 |
| 1,2 × σ | 593 | 1,51 | +13.151 | +3.687 | +5.335 | +2.268 | +1.861 |

Stabil: Bei ±20 % Bandbreite sind alle Jahre positiv, und PF und Netto bleiben in derselben Größenordnung.

### (d) Jahre und Seiten (S1)

| Jahr | Long netto (Trades) | Short netto (Trades) | Gesamt | PF |
|---|---|---|---|---|
| 2021 | +2.261 (101) | +1.282 (84) | +3.544 | 1,56 |
| 2022 | +2.251 (102) | +1.466 (138) | +3.717 | 1,24 |
| 2023 | +3.907 (110) | +908 (98) | +4.814 | 1,58 |
| 2024 H1 | +1.553 (53) | **−10** (53) | +1.543 | 1,34 |
| **Summe** | **+9.972 (366, PF 1,65)** | **+3.646 (373, PF 1,19)** | **+13.618** | **1,40** |

- Die Short-Seite ist schwächer und war 2024 H1 flach.
- Die Long-Seite hat den größeren Anteil. Die Beta-Kontrolle aus Studie 11 (Überschuss +12.183, p 0,001) spricht aber gegen reine
  Drift.

### (e) Konzentration

- Die 10 besten Tage bringen +5.939 = **43,6 % des Nettos**. Ohne sie bleiben +7.679.
- Die 10 schlechtesten Tage kosten −4.010.
- Weitere Kennzahlen: Max. Drawdown der Tageskurve −1.162. Schlechtester Trade −430, bester +846. 7 Tage mit 4 Trades (Drehen
  erlaubt).

## 4. Bewertung

1. **Kein Leck gefunden.** Folgende Punkte sind kausal implementiert und per Mutant abgesichert:
   - Band (nur Vortage);
   - Gap (Vortagesschluss);
   - Entscheidung (geschlossener Balken);
   - Einstieg (nächster Balken);
   - Ausstieg (Prüfzeit, nächster Balken).

   Der Nachbau reproduziert Studie 11 exakt, und die Tickrechnung ist identisch.
2. **Das Scheitern an (c) ist ein Artefakt der Kontrolle**, kein Befund gegen C02.
   - Das Original-Placebo bezieht seinen Gewinn fast vollständig aus nicht-kausalen Einstiegen vor dem Signal.
   - Ein kausales Placebo ohne Stoppzeit-Verzerrung (a″) schlägt C02 in 0 von 20 Fällen.
   - Achtung: Diese Bewertung ist post hoc. Laut eingefrorenem Protokoll bleibt C02 „nicht bestanden“.
3. **Vorbehalte:**
   - DSR nur 0,19 / 0,14 (N = 74 / 104).
   - 44 % des Gewinns aus 10 Tagen.
   - Short-Seite schwach (2024 H1 flach).
   - Flat-Abweichung 16:59 (ohne sie −11 %).
   - DEV 2021–2024 wurde von vielen Studien gesehen.
   - Die Regel stammt aus Literatur, die auf SPY 2007–2024 entwickelt wurde. Eine frühere Variante (NA auf E60-Halbtagen, WWAT #27)
     war bekannt.
4. **Einschätzung:** C02 ist der **ernsthafteste Kandidat** der GENESIS-Reihe für einen **unabhängigen** Test. Vorschlag für eine
   neue Vorregistrierung (Entscheidung beim Nutzer bzw. Hauptstrang):
   - Regel unverändert (1,0 × σ, 14 Tage, Gap, Trailing an Band/VWAP).
   - **Flat explizit festgelegt.** Empfehlung 15:59 wie im Paper; 16:59 nur, wenn ausdrücklich gewollt.
   - Timing-Kontrolle **vorab** als kausales Placebo mit fester Uhrzeit wie (a″) definiert, dazu Zufallsrichtung, Beta und Symmetrie
     wie bisher.
   - Unberührter Block (Y2019/Y2020 ≈ 330 Trades oder VAL 2H2024 ≈ 110 Trades), Budget N fortgeschrieben.

   Erst dort entscheidet sich, ob der Effekt echt ist. Auf DEV ist er nach diesem Audit **technisch sauber, aber statistisch nicht
   gesichert**.
