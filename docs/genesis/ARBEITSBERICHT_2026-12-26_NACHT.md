# Arbeitsbericht Nacht 25./26.12.2026 – Backtest-Prüfung, Kontext-Atlas NQ + ES, Regime, Studien 30–33

> Stand: 26.12.2026, ~03:00 MEZ. Alle Zahlen stammen aus Läufen dieser Nacht oder aus dem Register. Reservierte Blöcke (VAL, FINAL, CMP, FWD) sind weiter zu.

## Kurzfassung

1. **Die Backtests rechnen richtig.** Zwei unabhängige Prüfer:
   - 1.192 Trades exakt aus den Rohticks nachgerechnet, kein Look-ahead.
   - Die Ausführung ist eher leicht zu freundlich, um etwa 0,4–0,6 USD je Trade.
   - VAL, FINAL, CMP und FWD wurden **nie** geöffnet. Keine Strategie ist dort gescheitert, keine kam so weit.
2. **Warum DEV-Gewinner sterben:**
   - Aus rund 90.950 getesteten Varianten sieht die beste immer gut aus. Das ist der Münzwurf-Effekt.
   - Unsere Stichproben (100–550 Trades) sind zu klein, um bescheidene Kanten von Glück zu trennen.
   - Dazu kommen Regimewechsel zwischen 2021/22 und 2023/24.
3. **Neue Engine NQ + ES (Studie 30):** Zu jedem Setup werden alle Charts gleichzeitig gelesen (NQ 1 min / 5 min / 4RxV, ES 1 min / 2RxV, Level, Regime).
   - Ergebnis: Kein einziges der 37 Kontextmerkmale trägt in beiden DEV-Hälften. Der Atlas ist von Zufall nicht zu unterscheiden.
   - Deine Kritik an Bild 59 und 60 stimmt für 2021/22, kehrt sich aber 2023/24 um.
4. **Studie 31:** Die vorab eingefrorene Ableitung findet keine Regel (K = 0). Darum gab es keinen Lauf und keinen neuen Registereintrag.
5. **Studie 32 (ES 2RxV, NQ mitgelesen):** Alle 882 ES-Tage gerechnet. Die Portprüfung lief vorher an 8 von 8 Tagen exakt.
   - Die Abfolge ist auf ES negativ, 2023/24 −0,31 R je Trade bei T60.
   - Kein Merkmal wirkt auf NQ und ES in dieselbe Richtung. Bei reinem Zufall wären etwa ein bis zwei zu erwarten.
6. **Studie 33 (Regime):**
   - An Trendtagen wäre „mit der Tagesrichtung“ stark (Obergrenze +0,6 bis +1,8 R je Trade). Rücklauftage verlieren in beide Richtungen.
   - Die Trendrichtung ist beim Setup gut erkennbar. Die Bewegung ist dann aber meist schon gelaufen.
7. **Kein Kandidat für VAL.** Nächster sinnvoller Schritt, deine Entscheidung:
   - mehr Ereignisse: normierte Schwellen für 2019/20 und eine breitere Setup-Familie. NQ und ES zusammenzulegen bringt laut Studie 32 wenig.
   - dann genau **eine** vorab festgelegte Hypothese, etwa „früh in Trendrichtung an Tagen mit gerichteter erster Stunde“
8. **Neue GIFs 59b und 60b** zeigen am Ende, was die Engine bei deinen zwei Verlust-Trades gemessen hat.

## 1. Deine Frage: Machen wir die Backtests richtig?

Zwei unabhängige Prüf-Agenten haben nur gelesen und selbst nachgerechnet. Sie bekamen den Code, nicht meine Vermutung. Die englischen Originalberichte liegen hier:

- `AUDIT_2026-12-26_A1_AUSFUEHRUNG.md`: Ausführung und Abrechnung
- `AUDIT_2026-12-26_A2_METHODE.md`: Look-ahead, Datenblöcke, Statistik, Teststärke

### 1a. Was VAL, FINAL, CMP und FWD sind – und warum dort nichts „durchgefallen“ ist

| Block | Zeitraum | Zweck |
|---|---|---|
| Y2019 | 06.05.–31.12.2019 | Robustheit (MNQ-Start, wenig Volumen) |
| Y2020 | 2020 | Stresstest (Corona) |
| **DEV** | 01.01.2021–30.06.2024 | Entwicklung und Optimierung |
| **VAL** | 2. Halbjahr 2024 | **Validierung**: ein einziger Blick mit der fertig eingefrorenen Regel |
| **FINAL** | 2025 | **Endtest**: einmalig, ganz am Ende |
| CMP | 01.01.–11.12.2026 | Vergleich |
| FWD | ab 14.12.2026 | Forward: echter Live-Rekorder |

**Das Register hat 130 Läufe:**

- 116 in DEV
- 7 in Y2019
- 7 in Y2020
- **keinen einzigen in VAL, FINAL, CMP oder FWD**

**Keine Strategie ist dort gescheitert.** Keine ist überhaupt so weit gekommen. Gescheitert sind sie schon vorher:

- innerhalb von DEV, von der ersten Hälfte (DEV-A, 2021–22) zur zweiten (DEV-B, 2023–06/2024): Studien 14–27
- oder von DEV auf 2019/2020: Studien 28 und 29

VAL und FINAL sind deshalb noch unberührt. Das ist gut, denn sie bleiben für einen echten Kandidaten aufgespart.

**Woher das „durchgefallen“ im Dashboard kommt:** Die Register-Ansicht (Forschungs-Ledger) stammt vom 24.12. und hat 44 Einträge.

- 42-mal steht dort „durchgefallen“ für das **DEV-Gate**.
- Einmal steht es für **2019/2020** (C02X, „Familie geschlossen“).
- VAL, FINAL oder Forward kommen dort nicht vor.
- Die Studien 14–33 fehlen in dieser Ansicht noch, sie ist veraltet.

### 1b. Rechnet die Ausführung richtig? – Ja, eher zu freundlich (Prüfer 1)

**Nachrechnung:** Der Prüfer hat **1.192 Trades** mit eigenem Code aus den Rohticks nachgerechnet, ohne Projektcode:

- alle 385 exportierten Trades der Studie 26
- alle 255 Trades aus Studie 29 (K02)
- alle 552 DEV-Trades von K02

Einstieg, Ausstieg, Grund und Netto stimmen bei **jedem** Trade.

**Strukturprüfung:** Weitere 6.034 gespeicherte Trades zeigen **0 Verstöße**. Geprüft wurde auf:

- Überlappung
- Entscheidungsfenster
- mindestens 100 ms Latenz
- Ausstieg nach der Flat-Zeit
- Gebühren
- Nettoformel

**Gefundene Schwächen:** Sie alle machen die Ergebnisse **besser**, als sie wären, keine schlechter:

| Punkt | Wirkung je Trade |
|---|---|
| Gebühr in `config/` ist ein Beispielwert (0,39 USD je Seite); die eigene Lucid-Doku nennt 0,50 | −0,22 USD |
| „S1G“-Gutschrift wird auch auf Ziel- und Stop-Ausstiege gebucht (nur für Markt-Einstiege begründet) | −0,07 bis −0,19 USD |
| Stop füllt am ersten Trade durch den Stop, nicht am schlechtesten Preis desselben Sweeps | −0,11 bis −0,23 USD (zusammen mit Latenz) |
| Mehrtages-Level (Vorwoche, HVN 240/1440) ohne Roll-Schutz | selten falsche Signale |

- **Zusammen:** etwa 0,5–0,65 USD je Trade zu optimistisch (S1G) bzw. 0,35–0,45 USD (S1).
- **Das erklärt das Muster nicht.** Die Lücke ist in allen Zeiträumen etwa gleich groß. K02 verliert durch sie in DEV 0,14 USD je Trade und 2019/20 0,23 USD. Die Strategie selbst schwankt im selben Zeitraum von +11,8 auf −15,6 USD je Trade.
- **Hinweis zum Register:** Eine Hilfsdatei (`roll_scan_DEV.json`) enthält auch Roll-Termine aus reservierten Zeiträumen. Der Prüfer hat sie beim Lesen gesehen und gemeldet. Es sind keine Ticks und keine Ergebnisse, genutzt wurde nichts. Der Scan sollte auf das erlaubte Enddatum begrenzt werden.

### 1c. Gibt es Look-ahead oder ein Leck zwischen den Blöcken? – Nein (Prüfer 2)

Kein Vorgriff in der Entscheidungskette. Geprüft wurden:

- VWAP, POC, Trendanteil
- Absorption, Live-Flip, Range-Kerzen
- Quantile, SuperTrend
- HVN/LVN
- 1-min-Merkmale, Regime
- Ausführung

Quantile und Schwellen kommen nur aus der Vergangenheit. HVN-Zonen werden erst nach Periodenende plus 5 min scharf.

Kleinere Punkte:

- DEV-B war schon sichtbar, als die Regel für Studie 28 gewählt wurde. Das steht offen im Protokoll.
- Das Lesen von Tagesdateien hat keine harte Datumssperre (Prozessrisiko, kein Verstoß im Log).
- Der Beta-Vergleich behandelt Shorts falsch.
- Die Gleichheitsprüfungen der Studien 28/29 waren schwach.

### 1d. Sind die Daten über die Jahre vergleichbar? – Nur teilweise

Gelesen wurden nur Manifeste, Mediane je Halbjahr:

| | MNQ Volumen/Tag | MNQ Tagesspanne (Ticks) | ES Volumen/Tag | ES Tagesspanne (Ticks) |
|---|---|---|---|---|
| 2019 H2 | 181 Tsd. | 404 | 1,17 Mio. | 107 |
| 2020 H2 | 728 Tsd. | 915 | 1,36 Mio. | 202 |
| 2021 H2 | 824 Tsd. | 814 | 1,23 Mio. | 176 |
| 2022 H1 | 1,45 Mio. | 1.651 | 1,67 Mio. | 369 |
| 2023 H2 | 1,09 Mio. | 888 | 1,46 Mio. | 182 |
| 2024 H1 | 1,23 Mio. | 956 | 1,33 Mio. | 200 |

- **MNQ** gibt es erst seit dem 06.05.2019. 2019 hatte er etwa ein Fünftel des Volumens von 2021–24 und halb so große Tagesspannen.
- Viele unserer Parameter sind **absolute Zahlen**: Absorption ≥ 100 Kontrakte je Zelle, Zonenpuffer 4 Ticks, Stop 4–60 Ticks, 16-Tick-Range-Kerzen. 2019 bedeuten sie etwas anderes:
  - MNQ hatte 2019 etwa 25 statt 51–103 Range-Kerzen am Tag.
  - Das Delta war im Verhältnis zum Volumen doppelt so groß.
- Zusätzlich ist die Zeitauflösung 2019 gröber (nur Millisekunden). Merkmale, die Trades mit gleichem Zeitstempel bündeln (Bubbles, Sweeps), übertragen sich darum schlechter.
- **ES** ist über alle Jahre stabil.

### 1e. Warum sterben DEV-Gewinner? – Einfach erklärt

Ein Bild: **1.000 Leute werfen je 10-mal eine Münze.** Etwa 10 von ihnen werfen 9- oder 10-mal Kopf. Sie sind keine Münzwurf-Genies. Bei 1.000 Leuten passiert das einfach. Lässt man sie nochmal werfen, kommt wieder etwa die Hälfte Kopf.

Genau das ist mit unseren DEV-Gewinnern passiert:

- **Wir haben auf DEV rund 90.950 Regel-Varianten ausgewertet** (Raster aus etwa 30 Studien). Die beste sieht immer gut aus, auch wenn keine Kante drin ist.
- **Unser bester Kandidat K02** hatte auf DEV nur t = 1,55. Schon der Beste von 9 kantenlosen Regeln erreicht im Mittel t = 1,49, der Beste von 142 erreicht t = 2,63. K02 war damit **von Glück nicht zu unterscheiden**, schon auf DEV.
- **Die Rangfolge kehrt sich sogar um:** Bei den 32 Varianten der Studie 26 ist der Zusammenhang zwischen DEV-A und DEV-B negativ (Spearman −0,67). Was in DEV-A vorne lag, lag in DEV-B eher hinten.
- **Es waren keine knappen Fehlschläge.** K02 auf 2019/2020: t = −1,94, und alle 20 Zufallsrichtungen waren besser.

**Teststärke:** Mit 100–250 Trades je Test braucht eine Regel einen Pro-Trade-Sharpe von 0,16–0,25, damit sie unsere Prüfung mit 80 % Wahrscheinlichkeit besteht. Bei T60 entspricht das etwa PF 1,9–2,9.

- Eine echte, aber bescheidene Kante (PF um 1,15) besteht nur in 10–25 % der Fälle.
- Faustregel: Benötigte Trades ≈ (2,49 / Sharpe)². Für Sharpe 0,10 sind das etwa 620 Trades.

### 1f. Was daraus folgt

1. **Die Backtests rechnen richtig.** Wenn überhaupt, sind sie leicht zu freundlich. Gebühr, S1G-Gutschrift und Sweep-Stop sollten korrigiert werden. Das ist ein offener Punkt, nichts davon ist jetzt geändert.
2. **Die Misserfolge sind echt, kein Fehler im Programm.** Sie entstehen durch Auswahl aus zehntausenden Varianten, kleine Stichproben und Regimewechsel.
3. **Mehr Filter und Gewichte allein helfen nicht.** Ohne mehr Trades vergrößern sie den Abstand zwischen DEV und Test noch. Nötig sind:
   - mehr Trades: normierte Parameter, NQ und ES zusammen, mehr Jahre
   - wenige, vorab festgelegte Hypothesen
   - ehrliches Zählen aller Versuche
   - je frischem Datenblock nur **ein** Kandidat
4. **Darum ist diese Nacht so aufgebaut:**
   - Studie 30 misst die Kontextbausteine, ohne eine Regel auszuwählen.
   - Studie 31 leitet den Score mechanisch ab. Die Regel war eingefroren, bevor Studie 30 fertig war.
   - Studie 32 prüft dieselben Bausteine auf ES, das zweite Instrument.
   - Studie 33 misst das Regime direkt: Trendtage gegen Rücklauftage, Volatilität, Früherkennung bis 10:30 Uhr.

## 2. Neue Engine: NQ und ES gleichzeitig (Studie 30, Kontext-Atlas)

**Was sie macht:** Für **jedes** Setup der Studie-26-Abfolge (Retest einer Kontextzone von außen → Heavy Absorption genau dort → Live-Delta-Flip) liest die Engine alle Charts zum Entscheidungszeitpunkt mit. Sie nimmt nur, was bis dahin passiert ist:

| Chart / Quelle | Was gemessen wird |
|---|---|
| NQ 4RxV (16 Ticks) | das Setup selbst: Absorptionsstärke (Zellvolumen / Schwelle), Min-Delta und Flip-Delta / Quantil, Wartezeit Retest → Flip, Kerzen dazwischen |
| NQ 1 min | VWAP-Seite und VWAP-Anteil, Abstand zum VWAP in ATR, Effizienzquote 60 min (Trend gegen Hin und Her), ATR 15/120 (Kompression/Ausdehnung) |
| NQ 5 min | SuperTrend 14/1,7 (wie auf deinem Chart) |
| Level (gewichtet) | VWAP und Vortag H/T (2,0); Vortag Schluss, VAH/VAL, Overnight, POC, HVN 1440 (1,5); Vorwoche, HVN 240/60 (1,0); HVN 30/15 (0,5). Gemessen werden die gewichtete Häufung an der Zone und das nächste Hindernis vor dem Einstieg (in R) |
| ES 1 min | ES-VWAP-Seite, ES-Trendanteil, ES-Effizienz, relative Stärke NQ gegen ES (30 min), SMT-Divergenz 15/30 min |
| ES 2RxV (8 Ticks) | letzte abgeschlossene Kerze: Delta-Richtung, Druck gegen die Seite (Min/Max-Delta gegen Quantil) |
| ES Orderflow | Delta der letzten 2 Minuten gegen den Session-Median; ES an eigenem Level (Vortag, Overnight, VWAP) |
| Regime | Vortages- und Overnight-Spanne gegen ATR20, Initial-Balance-Ausbruch, Tageszeit |

**Deine Kritik als Merkmal:**

| Kritik | Merkmal |
|---|---|
| Bild 59: Flip zu spät, Move schon gelaufen | `ext_R` (Einstieg in R über der Zone), `t_wait` (Sekunden seit Retest) |
| Bild 60: VWAP wenige Ticks vor dem Ziel | `vwap_front_R` (VWAP vor dem Einstieg in R), `room_strong_R` (nächstes starkes Level in R) |
| mehr Konfluenz | `stack_w` (gewichtete Level-Häufung an der Zone) |
| nicht alles gleich gewichtet | Studie 31 wählt die Merkmale aus den Daten, nicht nach Gefühl |
| Regime messen | Effizienzquote, ATR-Quote, Spannen gegen ATR20, IB-Ausbruch, dazu ES-Effizienz |
| ES gleichzeitig | 10 ES-Merkmale; Studie 32 dreht es um: ES 2RxV handeln, NQ mitlesen |

**Sauberkeit:**

- Die Setups stammen unverändert aus dem eingefrorenen Studie-26-Code. Jeder Tag wurde gegen die gespeicherten S26-Setups geprüft (Ergebnis in Abschnitt 3).
- Protokoll und Code waren eingefroren, bevor der Lauf startete (Commit `235be2c2`).
- Studie 30 wählt **keine** Regel. Sie misst nur.
- Gerechnet wurde nur auf DEV, als Ereignis-Messung: Jedes Setup zählt einzeln, ohne Tageslimit.

## 3. Ergebnis Studie 30: Kein Kontextmerkmal trägt

Details: `STUDY30_ERGEBNIS_DEV.md`.

**Daten sauber:**

- 886 von 886 DEV-Tagen
- jedes Setup identisch mit Studie 26 (0 Abweichungen)
- ES-Kontext bei 99,5 % der Setups
- 554 auswertbare Setups: 353 in 2021–22, 201 in 2023–06/24

**Grundlinie:** Mit T60 lag 2021–22 bei −0,22 R je Trade (PF 0,72), 2023–06/24 bei +0,33 R (PF 1,45). Die Abfolge selbst wechselt also schon das Vorzeichen.

**Was die 37 Merkmale zeigen:**

- **10** sind „konsistent“: Bei jedem der beiden Ausstiege zeigt die Spanne in beiden Hälften dasselbe Vorzeichen. Bei 7 davon zeigen alle vier Spannen in dieselbe Richtung. **Keines** erreicht in allen vier Kombinationen |t| ≥ 1.
- Der Bestwert ist 0,86: „NQ und ES uneinig am Extrem“. Lief in den letzten 5 Minuten nur eines der beiden Instrumente auf ein neues 30-min-Tief bzw. -Hoch, war der Trade schlechter.
- Schwach, aber gleich gerichtet ist auch die Gruppe **„mit dem Trend“**: SuperTrend 5 min, IB-Ausbruch, VWAP-Anteil, Tagesbewegung, ES-Effizienz. Bei T60 zeigt sie sich in beiden Hälften, bei R2 in 2023/24 kaum.

**Zufallsvergleich:**

- Ich habe die Ergebnisse 300-mal zufällig auf die Setups verteilt und den Atlas jedes Mal neu gerechnet.
- Im Mittel waren dann 10,5 Merkmale gleich gerichtet; beobachtet wurden 10.
- Der Bestwert 0,86 wird in 38 % der Zufallswelten erreicht.
- **Der Atlas ist von Zufall nicht zu unterscheiden.**

## 4. Studie 31: Keine Regel (K = 0), deshalb kein Lauf

- Die vorab eingefrorene Ableitung nimmt ein Merkmal nur, wenn es überall gleich gerichtet ist **und** überall mindestens t = 1 erreicht. Kein Merkmal schafft das, also K = 0.
- Laut Protokoll gibt es dann keine Regel und keinen Lauf auf 2019/2020. 2019/2020 wurden deshalb nicht erneut benutzt. Es gibt keine Registereinträge, das Register steht weiter bei 130 Läufen.
- Zur Einordnung: Selbst bei reinem Zufall hätte in 26 % der Fälle ein Merkmal die Schwelle geschafft. Die Hürde war also nicht zu hoch.

Details: `STUDY31_ERGEBNIS.md`.

## 5. Studie 32: dieselben Bausteine auf ES (2RxV)

Details: `STUDY32_ERGEBNIS_DEV.md`. Ein eigener Agent hat die Studie-26-Abfolge auf ES 2RxV (8 Ticks) übertragen, mit MES-Kosten aus `config/`. NQ läuft als Partnermarkt mit, so wie ES in Studie 30. Diagramme: `S32_atlas_T60.png` und `S32_atlas_R2.png` in der Berichtsmappe auf F:.

**Sauberkeit:**

- Protokoll und Code waren vor dem Lauf eingefroren (Commit `bb098e14`).
- **Portprüfung vor dem ES-Lauf:** Mit den originalen MNQ-Werten liefert der übertragene Code an 8 von 8 Testtagen exakt dieselben Setups, Ereigniszahlen und Merkmale wie Studie 26/30. Erst danach lief ES.
- 882 von 882 ES-Tagen in DEV. Den NQ-Partner gibt es an 878 Tagen, in der Population bei 99 % der Setups.

**Ergebnis:**

- **ES liefert weniger Ereignisse, nicht mehr:** 201 auswertbare Setups (129 in 2021–22, 72 in 2023–06/24), auf NQ waren es 554.
- **Die Abfolge ist auf ES negativ:**

  | ES (MES) | 2021–22 | 2023–06/24 |
  |---|---|---|
  | R2 | −0,17 R (PF 0,73) | −0,25 R (PF 0,58) |
  | T60 | +0,04 R (PF 1,05) | −0,31 R (PF 0,58) |

  Je Jahr bei T60: 2021 +0,32 R, 2022 −0,14 R, 2023 −0,31 R, 2024 −0,32 R. Der positive NQ-Wert 2023/24 bei T60 (+0,33 R) wiederholt sich auf ES nicht.
- **Merkmale:** Auf ES sind 11 von 37 „konsistent“, auf NQ 10. Konsistent heißt: Bei jedem Ausstieg zeigt die Spanne in beiden Hälften dasselbe Vorzeichen.
  - Auf **beiden** Instrumenten konsistent sind nur zwei, und beide laufen gegeneinander. Beispiel `st5_al` (Setup in Richtung des 5-min-SuperTrend): auf NQ besser, auf ES schlechter.
  - **Kein einziges** Merkmal zeigt auf NQ und ES in allen 8 Zellen (2 Instrumente × 2 Hälften × 2 Ausstiege) dieselbe Richtung.
- **Zufallsvergleich:** Der Agent hat die Ergebnisse 1.000-mal zufällig verteilt, ich unabhängig mit eigenem Code noch einmal 200-mal.

  | Zählung | gefunden | Zufall (Agent, 1.000×) | Zufall (meine Prüfung, 200×) |
  |---|---|---|---|
  | konsistent auf ES | 11 | 12,0 | 11,5 |
  | konsistent auf beiden Instrumenten | 2 | 3,6 | 3,4 |
  | dieselbe Richtung in allen 8 Zellen | 0 | 1,3 | 1,1 |

  Gefunden wurde also eher weniger als bei reinem Zufall.

**Deine Hypothesen auf ES:**

- **„Move schon gelaufen“:** Der Einstiegsabstand (`ext_R`) ist auf ES nicht konsistent. Mehr Kerzen zwischen Retest und Flip (`nbars`) waren durchweg schlechter, aber nur schwach (t −0,5 bis −1,8).
- **„VWAP oder Level vor dem Ziel“:** Auf ES gilt eher das Gegenteil. Mehr Raum bis zum nächsten Level war schlechter (`room_R`, t −0,8 bis −2,4).
- **„Absorption stärker gewichten“:** Auf NQ schwach positiv, auf ES nicht.
- **„NQ und ES uneinig am Extrem“** (`smt30_al`, der NQ-Bestwert): Auf ES zeigt das Merkmal in 3 von 4 Zellen ebenfalls nach unten, aber nur bei 8–12 Setups. Der große t-Wert von −4,5 entsteht, weil alle 8 Setups in 2023/24 voll verloren haben und die Streuung deshalb fast null ist. Das ist kein Beleg.

**Was das heißt:** Ein zweites Instrument bestätigt kein einziges Merkmal. Was auf NQ wie ein Muster aussah, ist auf ES nicht da. Für diese Abfolge ist der Kontext-Atlas damit abgeschlossen.

## 6. Studie 33: Regime – Trendtage gegen Rücklauftage

Details: `STUDY33_ERGEBNIS_DEV.md`. Gemessen wurde je DEV-Tag im RTH aus den 1-min-Balken. Das ist reine Beschreibung, keine Regel. Diagramm: `S33_ib_effizienz.png` in der Berichtsmappe auf F:.

**Wie oft:**

- Trendtage: 48 % (2021–22) bzw. 40 % (2023–06/24)
- Rücklauftage: 12 % bzw. 10 %
- Rangetage: 40 % bzw. 50 %

Trendtage wurden seltener: 52 % 2022, 37 % im ersten Halbjahr 2024. Die Abfolge der Vortage sagt den nächsten Tag kaum voraus.

**Was Regime-Wissen wert wäre.** Das ist ein Blick in den Tagesschluss, also nicht handelbar, aber die Obergrenze:

| Tag | mit der Tagesrichtung (T60) | gegen die Tagesrichtung (T60) |
|---|---|---|
| Trendtag | +0,56 R (2021–22), +1,81 R (2023–06/24) | −0,78 R / −1,04 R |
| Rücklauftag | −0,60 R / −0,62 R | −0,82 R / −0,72 R |
| Rangetag | +0,36 R / −0,03 R | −0,72 R / +0,41 R |

- An Trendtagen mit dem Trend zu handeln wäre stark.
- An Rücklauftagen verliert die Abfolge in beide Richtungen.
- An Rangetagen kippte 2023/24 der Vorteil zur Gegenrichtung.

**Kann man es früh erkennen?**

- **Bis 10:30:** Eine gerichtete erste Stunde (hohe IB-Effizienz) bringt +14 bis +17 Prozentpunkte mehr Trendtage und rund 10 Punkte weniger Rücklauftage. Das gilt in beiden Hälften, ist aber nur mäßig stark.
- **Beim Setup:**
  - Diese Merkmale zeigen sehr zuverlässig, ob ein Setup mit dem Tag läuft (bis 80–90 % gegen 15–35 %): VWAP-Anteil, IB-Ausbruch, Tagesbewegung, Abstand zum VWAP, ES-VWAP-Lage.
  - SuperTrend 5 min zeigt es schwächer (67 % gegen 35–43 %).
  - Effizienz 60 min und die ES-2RxV-Kerze zeigen es nicht.

**Der Haken – und deine Kritik an Bild 59:**

- Was die Merkmale erkennen, ist zum großen Teil schon gelaufen. Für den Trade bleibt deshalb nur ein kleiner Vorteil: Studie 30 zeigt +0,4 bis +0,7 R bei T60, nicht gesichert.
- Die Abfolge (Retest, Absorption, Flip) steigt oft erst spät ein.
- Das Regime ist also wichtig und messbar. Nutzen würde es eine Abfolge, die **früh in Trendrichtung** einsteigt und Rücklauftage meidet. Das ist eine Hypothese für später, mit eigenem Protokoll und genug Daten.

## 7. Deine zwei Verlust-Trades (Bild 59 und 60) im Atlas

**Neue GIFs:** 59b und 60b liegen in `GENESIS_GIFs_2026-12-25` und in der Berichtsmappe auf F:. Es sind deine beiden GIFs mit einem zusätzlichen Schlussbild „Kontext-Prüfung“. Es zeigt, was die Engine beim Einstieg gemessen hat, und was der Atlas zu genau dieser Klasse sagt.

**Bild 59** (15.03.2021, Long am Vortagesschluss):

- Der Einstieg lag 63 Ticks (2,3 R) über der Zone.
- Der Flip kam 17 min 44 s nach dem Retest.
- Der Kurs stand 2,5 ATR über dem VWAP.
- Deine Kritik „Move schon gelaufen“ ist also messbar. Die Engine misst sie jetzt als `ext_R`.
- **Was der Atlas sagt:**
  - 2021–22 waren Einstiege mit hoher Ausdehnung schlechter: −0,29 R gegen +0,05 R bei niedriger Ausdehnung.
  - 2023–06/24 waren sie besser: +0,39 R gegen +0,09 R.

**Bild 60** (12.02.2021, Short an HVN 60 min):

- Der VWAP lag 43 Ticks (1,3 R) vor dem Trade.
- Die nächste starke Zone lag nur 1,1 R entfernt.
- Ein 2R-Ziel lag damit hinter dem VWAP. Genau das hast du gesehen.
- **Was der Atlas sagt:**
  - 2021–22 waren Trades mit nahem VWAP schlechter: −0,37 R gegen +0,04 R.
  - 2023–06/24 waren sie besser: +0,28 R gegen −0,33 R.

**Was das heißt:**

- Deine Beobachtungen stimmen für 2021, die Zeit der beiden Bilder. Über alle DEV-Jahre tragen sie nicht. Ein Filter darauf hätte 2021/22 geholfen und 2023/24 geschadet.
- Das bisher stärkste Merkmal (NQ/ES uneinig) hätte keinen der beiden Trades verhindert: Beide Male waren NQ und ES einig.

## 8. Wie weiter – mein Vorschlag, du entscheidest

### 8a. Was diese Nacht für deine Wünsche bedeutet

| Dein Wunsch | Stand nach dieser Nacht |
|---|---|
| NQ und ES gleichzeitig, alle Charts offen (NQ 1 min / 5 min / 4RxV, ES 1 min / 2RxV) | **Gebaut** (Studie 30 und 32). Zu jedem Setup liest die Engine alle Charts zum Entscheidungszeitpunkt mit, kausal geprüft. |
| Move schon gelaufen / VWAP im Weg erkennen | **Gemessen** (`ext_R`, `vwap_front_R`, `room_strong_R`). Die Wirkung kehrt sich zwischen den Jahren um, darum ist es kein Filter. |
| Mehr Konfluenz, ungleiche Gewichte (Flip schwächer als Heavy Absorption) | **Gemessen** (Level-Gewichte, Absorptions- und Flip-Stärke). Die Daten stützen keine Gewichtung, die über beide Hälften trägt. |
| Mehr Abfolge-Schritte | Jeder Schritt halbiert grob die Zahl der Setups. Schon jetzt reichen 554 Setups nicht, um Wirkungen dieser Größe von Zufall zu trennen. Mehr Schritte machen das schlimmer, solange nicht mehr Daten dazukommen. |
| Regime messen (Trend gegen Rücklauf, Volatilität) | **Studie 33** misst es direkt (Abschnitt 6). |
| Viele Threads parallel | Diese Nacht liefen 4 parallele Stränge: 2 Prüfer, der ES-Agent und meine Studien. Mehr ging nicht, weil der Arbeitsspeicher knapp war (siehe 9). |

### 8b. Vorschlag

1. **Keine weiteren Filter auf dieselben Setups.** Jeder neue Filter erhöht nur die Zahl der Versuche, nicht die Beweiskraft.
2. **Erst mehr Ereignisse schaffen.** Ohne das ist keine Prüfung trennscharf. Drei Hebel:
   - NQ und ES gemeinsam auswerten. Studie 32 dämpft das allerdings: ES bringt mit 201 Setups nur gut ein Drittel dazu, und die Merkmale wirken auf beiden Instrumenten nicht gleich. Einfaches Zusammenlegen reicht also nicht.
   - Schwellen normieren statt absolut, damit 2019/2020 vergleichbar werden. Beispiele: Absorption relativ zum Volumen statt fest 100 Kontrakte, Range-Kerzen relativ zur ATR.
   - Eine breitere Setup-Familie, zum Beispiel jede Heavy Absorption an einer Kontextzone, nicht nur mit Retest von außen und Flip.
3. **Dann genau eine Hypothese vorab festlegen**, mit vorab gerechneter Teststärke (wie viele Trades nötig sind). Kandidaten aus dieser Nacht, beide nur schwach:
   - „mit dem Trend“ (SuperTrend 5 min, IB-Ausbruch, VWAP-Anteil, ES-Effizienz), am besten nur an Tagen mit gerichteter erster Stunde (Studie 33)
   - „NQ und ES einig am Extrem“

   Rechenbeispiel zur Teststärke:
   - Mit 80 % Trefferchance braucht man etwa N ≈ (2,49 / Sharpe je Trade)² Trades.
   - Ein Vorteil von +0,3 R je Trade bei T60 (Streuung etwa 2,8 R, also Sharpe ≈ 0,11) braucht rund **540 Trades**.
   - Aus NQ-DEV allein bleiben für eine solche Teilmenge eher 100–200 Trades. Ohne Pooling ist der Test also fast sicher zu schwach.
4. **Ausführung ehrlicher machen**, aus Prüfbericht A1:
   - die echte Gebühr je Seite in `config/` eintragen (0,39 oder 0,50 USD; das musst du mir sagen)
   - die S1G-Gutschrift nur auf Markt-Einstiege buchen
   - den Stop zum schlechtesten Preis desselben Sweeps füllen
   - ~~den Roll-Scan auf das erlaubte Enddatum begrenzen~~: **erledigt** (Commit `579e2778`). Die alte Datei `roll_scan_DEV.json` mit Einträgen aus reservierten Zeiträumen liegt noch lokal; löschen nur mit deiner Freigabe.

   Das ist nicht eilig, denn es verschiebt alle Strategien gleich.
5. **VAL bleibt zu.** Kein Kandidat hat bisher die Prüfungen innerhalb von DEV bestanden. VAL ist ein einziger Schuss, der aufgespart werden muss.
6. **Dashboard:** wie du sagst, später. Die Engine-Ansicht aus den GIFs ist die Vorlage. Zwei konkrete Punkte für dann:
   - den Forschungs-Ledger neu erzeugen, damit die Studien 14–33 erscheinen
   - beim Urteil immer den Block mit anzeigen, etwa „DEV-Gate nicht bestanden“ statt nur „durchgefallen“

## 9. Commits, Tests, Sicherheit

**Commits** auf `feature/project-genesis`, alle gepusht, kein Merge nach main:

| Commit | Inhalt |
|---|---|
| `235be2c2` | Studie 30 eingefroren, vor dem Lauf |
| `26b74546` | Studie 31 eingefroren, bevor Studie 30 fertig war |
| `bb098e14` | Studie 32 eingefroren, vor dem Lauf (ES-Agent) |
| `8da76d8a` | Studie 33 eingefroren, vor dem Lauf |
| `1706ed8d` | Ergebnisse Studie 30 und 31, Prüfberichte A1/A2 |
| `2099d7fd` | Ergebnis Studie 33 |
| `579e2778` | Roll-Scan liest nie über das DEV-Ende hinaus (Prüfbefund A1-F7), 3 neue Tests |
| `ef020a03` | Ergebnis Studie 32 mit Gegenprüfung, Klarstellung „gleich gerichtet“ in Studie 30, dieser Bericht, Übergabe |
| letzter Commit | Gegenprüfung Studie 33, Abschluss dieses Berichts |

**Tests:**

- `test_study30` 8/8
- `test_study31` 4/4
- `test_study33` 7/7
- `test_roll_scan` 3/3 (neu), `test_data_engine` 74/74
- `test_study32` 9/9, von mir nachgeprüft, dazu Freeze, Port-SHA, Kosten aus `config/` und ein eigener Zufallsvergleich (Abschnitt „Gegenprüfung“ in `STUDY32_ERGEBNIS_DEV.md`)

Freeze-Prüfung vor jedem Lauf: ok. Zum Schluss nochmals geprüft: Studien 30, 32 und 33 sind unverändert eingefroren, alle Tests oben grün.

**Eigene Gegenprüfungen zum Schluss:**

- **Studie 33:** 80 zufällige DEV-Tage mit eigenem Code direkt aus den 1-min-Balken nachgerechnet.
  - Tagestyp 80 von 80 gleich. Alle Tagesmaße, die kausale ATR20 und die Lücke sind exakt gleich.
  - Die Tabellen O2 (Orakel) und O3 (Früherkennung) sind Zelle für Zelle identisch.
  - Details am Ende von `STUDY33_ERGEBNIS_DEV.md`.
- **Studie 32:** Zahlen, Freeze, Port-SHA und Kosten geprüft, dazu ein eigener Zufallsvergleich (Abschnitt 5).
- **GIFs 59b/60b und Abschnitt 7:** Alle Messwerte und Atlas-Werte stimmen mit den Rohzeilen der Studie 30 überein.
  - Beispiele: 63 Ticks = 2,33 R; 17 min 44 s; 2,53 ATR; VWAP 1,34 R ≈ 43 Ticks; nächste starke Zone 1,09 R.

**Sicherheit:**

- Keine Orders, nichts scharf geschaltet.
- Keine Änderung an ATAS, PULSE, Rekorder oder eingefrorenen Dateien.
- Keine Marktdaten im Repo.
- VAL, FINAL, CMP und FWD wurden nicht geöffnet. Das Register steht bei 130 Läufen.

**Arbeitsspeicher:**

- Ein Spiel belegte etwa 6 GB, dazu mehrere doppelte MCP-Server alter Chats. Der freie Speicher lag deshalb oft knapp an der Wächtergrenze von 8,6 GB (25 %).
- Der Speicherwächter hat mehrere Läufe kontrolliert beendet. Ich habe ihn **nicht** umgangen. Die fehlenden Tage wurden mit demselben Code nachgerechnet, sobald wieder Speicher frei war.
- Dafür habe ich das Dashboard (Backend und Oberfläche) vorübergehend gestoppt. Es läuft seit 02:11 wieder; um 02:56 antworteten Oberfläche und API.
- **Warum die Läufe so langsam waren:** Im Wächter-Ordner `procs/` liegen 285 Einträge alter Läufe, keiner läuft noch.
  - Jede Wächterprüfung fragt trotzdem alle Prozess-IDs ab. Das kostet 2,2 s je Prüfung, davon 1,5 s die Windows-Abfrage.
  - Studie 33 brauchte deshalb 41 Minuten, rund 2,8 s je Tag. Ohne diesen Aufwand wären es nach meiner Schätzung nur wenige Minuten.
  - Vorschlag: die beendeten Einträge in einen Archivordner verschieben, nichts löschen. Oder der Wächter überspringt beendete Einträge, laufende prüft er weiter. Beides nur mit deiner Freigabe.
