# Studie 30 – Ergebnis (DEV, beschreibend): Kontext-Atlas NQ + ES

Protokoll `STUDY30_PROTOKOLL.md` (STUDY30-v1, eingefroren 25.12.2026 23:09 UTC, Commit `235be2c2`). Lauf in der Nacht 25./26.12.2026. Gerechnet wurde nur auf DEV (2021-01-01 bis 2024-06-30). Reservierte Blöcke sind weiter zu.

## Kurz

- **Daten sauber:** 886 von 886 DEV-Tagen, jedes Setup identisch mit Studie 26 (Gleichheitsprüfung je Tag, 0 Abweichungen). ES-Kontext lag bei 99,5 % der Setups vor.
- **Stichprobe:** 610 Setups der Hauptvariante 0.4|POS. Davon sind 554 auswertbar: 353 in DEV-A (2021–22), 201 in DEV-B (2023–06/2024).
- **Grundlinie:** Mit T60 lag DEV-A bei −0,22 R je Trade (PF 0,72), DEV-B bei +0,33 R (PF 1,45). Mit R2 waren beide leicht negativ.
- **Kein Merkmal trägt.** Von 37 Kontextmerkmalen sind 10 gleich gerichtet: Bei jedem der beiden Ausstiege hat die Spanne in beiden Hälften dasselbe Vorzeichen. Bei 7 davon zeigen alle vier Spannen in dieselbe Richtung. Keines erreicht in allen vier Kombinationen |t| ≥ 1. Der Bestwert ist 0,86: „NQ und ES uneinig am Extrem“.
- **Zufallsvergleich (Zusatz):** Verteilt man die Ergebnisse zufällig auf die Setups, sind im Mittel 10,5 Merkmale gleich gerichtet; beobachtet wurden 10. Der Bestwert 0,86 wird in 38 % der Zufallswelten erreicht oder übertroffen. **Der Atlas ist von Zufall nicht zu unterscheiden.**
- **Deine zwei Kritikpunkte** (Bild 59: Move schon gelaufen; Bild 60: VWAP direkt vor dem Ziel) bestätigen sich in DEV-A und kehren sich in DEV-B um.
- **Folge für Studie 31:** Die mechanische Ableitung ergibt K = 0. Das heißt: keine Regel und kein Lauf auf 2019/2020 (Protokoll Studie 31, Punkt „K = 0“).

## 1. Lauf und Prüfungen

| Prüfung | Ergebnis |
|---|---|
| Freeze vor dem Lauf | ok (`verify_freeze`, STUDY30-v1) |
| Tage | 886 / 886 (DEV-Cache), keine fehlenden, keine zusätzlichen |
| Gleichheit mit S26 je Tag, alle 4 Varianten | 886 ok, 0 Abweichungen |
| Setups Hauptvariante / Population | 610 / 554 |
| ES-Kontext vorhanden | 99,5 % |

**Ablauf:**

- Gerechnet wurde in den 4 Teilen wie bei Studie 26. Zur Beschleunigung liefen Hilfsläufe mit derselben Funktion `study30.process`: die zweiten Hälften der Teile mit 20 Aufwärmtagen, dazu Restläufe nach Abbrüchen durch den Speicherwächter.
- Jeder Tag wurde dabei gegen die gespeicherten S26-Setups geprüft. Alle 886 Tage sind gleich. Die Aufteilung der Rechnung hat also keine Setups verändert.
- Der Speicherwächter hat mehrere Läufe kontrolliert beendet, als weniger als 25 % des Arbeitsspeichers frei waren. Die fehlenden Tage wurden danach mit demselben Code nachgerechnet.

## 2. Grundlinie

| Hälfte | Ausstieg | n | mittleres R | Netto USD | PF | Treffer |
|---|---|---|---|---|---|---|
| DEV-A | R2 | 353 | −0,065 | −454 | 0,90 | 33 % |
| DEV-A | T60 | 353 | −0,223 | −1.567 | 0,72 | 13 % |
| DEV-B | R2 | 201 | −0,028 | −125 | 0,95 | 34 % |
| DEV-B | T60 | 201 | +0,334 | +1.375 | 1,45 | 21 % |

- 1 Kontrakt MNQ, Kosten aus `config/`. Ereignis-Messung: Jedes Setup zählt einzeln, ohne Tageslimit und ohne Überlappungsregel. Das ist keine Strategie-Bilanz.
- Die Grundlinie selbst wechselt das Vorzeichen zwischen den Hälften. Dieses Muster kennen wir schon aus den Studien 26–29.

## 3. Der ganze Atlas

**Lesehilfe:**

- **Spanne:** mittleres R der obersten minus der untersten Klasse. Klassen sind die Terzile aus DEV-A, bei Kategorien die Kategorie. In Klammern steht Welchs t.
- **Gleiche Richtung:** In beiden Hälften hat die Spanne bei beiden Ausstiegen jeweils dasselbe Vorzeichen. Das sagt nichts über die Größe.

| Merkmal | Grenzen (DEV-A) | A T60 | B T60 | A R2 | B R2 | gleiche Richtung |
|---|---|---|---|---|---|---|
| ext | 42,00 / 63,00 | −0,36 (−1,0) | +0,42 (+0,8) | −0,09 (−0,5) | +0,23 (+1,0) | nein |
| ext_R | 1,17 / 1,90 | −0,34 (−0,9) | +0,30 (+0,6) | −0,20 (−1,1) | +0,17 (+0,7) | nein |
| risk | 29,00 / 39,00 | −0,20 (−0,6) | +0,51 (+1,1) | +0,06 (+0,3) | +0,35 (+1,5) | nein |
| t_wait | 196,19 / 633,05 | +0,49 (+1,7) | +0,10 (+0,2) | −0,13 (−0,8) | −0,13 (−0,5) | **ja** |
| nbars | 2,00 / 3,00 | −0,53 (−1,7) | +0,01 (+0,0) | −0,05 (−0,3) | −0,23 (−1,0) | nein |
| room | 5,00 / 14,00 | −0,17 (−0,4) | +0,75 (+1,6) | −0,04 (−0,2) | +0,18 (+0,7) | nein |
| room_R | 0,18 / 0,44 | −0,05 (−0,1) | +0,34 (+0,8) | +0,00 (+0,0) | +0,10 (+0,4) | nein |
| room_mid_R | 0,35 / 1,05 | +0,22 (+0,7) | −0,42 (−0,9) | +0,00 (+0,0) | −0,39 (−1,5) | nein |
| room_strong_R | 1,28 / 3,68 | +0,21 (+0,5) | +0,33 (+0,5) | −0,16 (−0,9) | +0,02 (+0,1) | nein |
| vwap_front_R | 2,46 / 6,63 | +0,41 (+0,7) | −0,61 (−0,9) | −0,15 (−0,6) | +0,01 (+0,0) | nein |
| stack_w | 2,00 / 2,00 | +0,11 (+0,4) | −0,33 (−0,8) | +0,07 (+0,4) | +0,06 (+0,3) | nein |
| stack_n | 2,00 / 3,00 | −0,21 (−0,6) | −0,24 (−0,5) | +0,08 (+0,4) | +0,13 (+0,6) | **ja** |
| n_src | kat. | −0,92 (–) | +4,74 (–) | +1,38 (–) | +2,19 (–) | nein (Klassen zu klein) |
| cvol_rel | 1,13 / 1,37 | +0,08 (+0,2) | +0,32 (+0,6) | +0,03 (+0,2) | +0,13 (+0,5) | **ja** |
| dmin_rel | 1,49 / 2,37 | −0,28 (−0,8) | +0,75 (+1,5) | −0,10 (−0,6) | +0,41 (+1,7) | nein |
| flip_rel | 0,03 / 0,22 | +0,03 (+0,1) | −0,63 (−1,4) | +0,06 (+0,3) | −0,10 (−0,5) | nein |
| trend | kat. | +0,44 (+1,4) | +0,69 (+1,3) | +0,28 (+1,7) | −0,05 (−0,2) | nein |
| share_al | 0,29 / 0,68 | +0,43 (+1,1) | +0,72 (+1,3) | +0,47 (+2,7) | −0,06 (−0,2) | nein |
| st5_al | kat. | +0,45 (+1,5) | +0,35 (+0,8) | +0,25 (+1,7) | +0,02 (+0,1) | **ja** |
| er60 | 0,07 / 0,16 | +0,16 (+0,4) | +1,32 (+2,4) | −0,09 (−0,5) | +0,10 (+0,4) | nein |
| atr_ratio | 0,86 / 1,12 | −0,34 (−1,1) | −0,14 (−0,3) | +0,25 (+1,4) | +0,06 (+0,2) | **ja** |
| vwap_ext_atr | −1,87 / 1,57 | +0,41 (+1,0) | −0,10 (−0,2) | +0,41 (+2,3) | −0,30 (−1,1) | nein |
| day_move_atr | −0,13 / 0,11 | +0,38 (+0,9) | +0,63 (+1,2) | +0,45 (+2,4) | +0,05 (+0,2) | **ja** |
| pd_range_rel | 0,85 / 1,15 | −0,36 (−1,0) | −0,06 (−0,1) | +0,25 (+1,4) | −0,29 (−1,2) | nein |
| on_range_rel | 0,42 / 0,64 | +0,07 (+0,2) | −0,04 (−0,1) | +0,42 (+2,3) | +0,01 (+0,1) | nein |
| tod | 69,93 / 171,74 | +0,51 (+1,5) | +0,23 (+0,4) | −0,10 (−0,5) | +0,01 (+0,1) | nein |
| ib_al | kat. | +0,30 (+0,7) | +1,07 (+1,8) | +0,34 (+1,7) | +0,17 (+0,6) | **ja** |
| es_vwap_al | kat. | +0,13 (+0,5) | +0,14 (+0,3) | +0,16 (+1,1) | −0,10 (−0,5) | nein |
| es_share_al | 0,32 / 0,67 | +0,26 (+0,8) | +0,48 (+0,8) | +0,30 (+1,7) | +0,01 (+0,0) | **ja** |
| es_er60 | 0,07 / 0,16 | +0,62 (+2,0) | +0,74 (+1,4) | +0,15 (+0,8) | +0,06 (+0,2) | **ja** |
| rs30_al | −7,18 / 3,34 | −0,14 (−0,4) | +0,39 (+0,8) | +0,03 (+0,2) | +0,09 (+0,3) | nein |
| smt30_al | kat. | −0,79 (−3,7) | −0,75 (−1,8) | −0,55 (−3,8) | −0,20 (−0,9) | **ja** |
| smt15_al | kat. | −0,65 (−2,8) | −0,35 (−0,8) | −0,33 (−2,2) | +0,02 (+0,1) | nein |
| es_rb_al | kat. | +0,18 (+0,6) | +0,37 (+0,9) | −0,01 (−0,1) | +0,17 (+0,8) | nein |
| es_rb_ext_rel | 0,30 / 0,76 | −0,19 (−0,6) | +0,15 (+0,3) | −0,22 (−1,1) | +0,06 (+0,2) | nein |
| es_flow_al | −5,68 / 7,34 | +0,13 (+0,4) | −0,40 (−0,7) | +0,16 (+0,9) | −0,26 (−1,0) | nein |
| es_at_lvl | kat. | +0,41 (+1,1) | −0,15 (−0,3) | −0,18 (−1,0) | +0,10 (+0,4) | nein |

**Merkmale kurz** (alle zum Entscheidungszeitpunkt, nur Vergangenheit):

| Gruppe | Merkmale |
|---|---|
| Lage zur Zone | `ext`/`ext_R` (Einstieg über der Zone in Ticks bzw. R), `risk` (Ticks bis Stop) |
| Zeitlicher Ablauf | `t_wait` (Sekunden Retest → Flip), `nbars` (4RxV-Kerzen dazwischen) |
| Platz bis zum Hindernis | `room…` (nächstes Level vor dem Trade: jedes / Gewicht ≥ 1,0 / Gewicht ≥ 1,5), `vwap_front_R` (VWAP vor dem Trade, in R) |
| Konfluenz | `stack_w`/`stack_n` (gewichtete Level-Häufung an der Zone), `n_src` (Quellen am Setup) |
| Orderflow | `cvol_rel` (Absorption / Schwelle), `dmin_rel` (Min-Delta / Quantil), `flip_rel` (Flip-Delta / Quantil) |
| Trend und Regime NQ | `trend` (S26-Trendtag), `share_al` (VWAP-Anteil in Richtung), `st5_al` (SuperTrend 5 min), `er60` (Effizienz 60 min), `atr_ratio` (ATR 15/120), `vwap_ext_atr` (Abstand zum VWAP in ATR), `day_move_atr` (Tagesbewegung in ATR), `pd_range_rel`/`on_range_rel` (Vortages- bzw. Overnight-Spanne / ATR20), `tod` (Minuten seit 9:30), `ib_al` (IB-Ausbruch in Richtung) |
| ES | `es_vwap_al`, `es_share_al`, `es_er60` (ES-VWAP-Seite, -Anteil, -Effizienz), `rs30_al` (relative Stärke NQ/ES 30 min), `smt30_al`/`smt15_al` (NQ und ES uneinig am Extrem in den letzten 5 min, 30- bzw. 15-min-Fenster), `es_rb_al`/`es_rb_ext_rel` (letzte ES-2RxV-Kerze: Richtung, Druck gegen die Seite), `es_flow_al` (ES-Delta 2 min), `es_at_lvl` (ES an eigenem Level) |

Diagramme dazu (je Merkmal t in DEV-A gegen DEV-B, T60 und R2): `S30_atlas_T60.png` und `S30_atlas_R2.png` in der Berichtsmappe auf F: (Ordner Bilder).

## 4. Was gleich gerichtet ist – und warum es trotzdem nicht trägt

| Merkmal | min(Vorzeichen × t) über 2 Hälften × 2 Ausstiege |
|---|---|
| smt30_al (NQ/ES uneinig am Extrem) | 0,86 |
| ib_al (IB-Ausbruch in Richtung) | 0,57 |
| es_er60 (ES-Effizienz 60 min) | 0,24 |
| day_move_atr (Tagesbewegung in ATR) | 0,19 |
| cvol_rel (Absorption / Schwelle) | 0,17 |
| st5_al (SuperTrend 5 min) | 0,12 |
| es_share_al (ES-VWAP-Anteil) | 0,03 |
| stack_n, t_wait, atr_ratio | negativ (Ausstiege uneins) |

Studie 31 hätte ein Merkmal erst ab 1,0 genommen. Zwei Muster fallen trotzdem auf, beide schwach:

1. **Mit dem Trend lief es eher besser.** Das betrifft VWAP-Anteil, SuperTrend 5 min, IB-Ausbruch, Tagesbewegung, ES-Effizienz und ES-VWAP-Anteil. Die Wirkung zeigt sich bei T60 in beiden Hälften, bei R2 in DEV-B kaum. Beispiel SuperTrend 5 min:
   - in Richtung: −0,42 → +0,02 R (DEV-A) und +0,17 → +0,52 R (DEV-B), jeweils gegen die Richtung → mit der Richtung
   - Trendtage (S26-Merkmal): +0,07 gegen −0,37 R (DEV-A) und +0,83 gegen +0,14 R (DEV-B)
2. **NQ und ES uneinig am Extrem lief schlechter.** Gemessen wird: In den letzten 5 Minuten vor dem Setup macht nur eines der beiden Instrumente ein neues 30-min-Tief (Long) bzw. -Hoch (Short).

   | | uneinig | nicht uneinig |
   |---|---|---|
   | DEV-A, T60 | −0,83 R (n 104) | −0,03 R (n 246) |
   | DEV-B, T60 | −0,25 R (n 43) | +0,49 R (n 158) |

   Bei R2 ist das Bild in DEV-B kaum noch sichtbar (t −0,9). Wer von beiden das neue Extrem macht, trennt das Merkmal nicht. Das wäre eine eigene, vorab festzulegende Frage.

## 5. Deine Kritik im Atlas

| Kritik | Merkmal | DEV-A (2021–22), T60 | DEV-B (2023–06/24), T60 |
|---|---|---|---|
| Bild 59: Flip zu spät, Move schon gelaufen | `ext_R` hoch (T3) gegen niedrig (T1) | −0,29 gegen +0,05 R → **Kritik stimmt** | +0,39 gegen +0,09 R → **umgekehrt** |
| Bild 59: lange Wartezeit Retest → Flip | `t_wait` lang (T3) gegen kurz (T1) | −0,12 gegen −0,61 R | +0,34 gegen +0,25 R |
| Bild 60: VWAP direkt vor dem Ziel | `vwap_front_R` nah (T1) gegen weit (T3) | −0,37 gegen +0,04 R → **Kritik stimmt** | +0,28 gegen −0,33 R → **umgekehrt** |
| Bild 60: starke Zone im Weg | `room_strong_R` wenig (T1) gegen viel (T3) | −0,23 gegen −0,02 R | +0,17 gegen +0,49 R |
| viele Level an der Zone | `stack_w` hoch (T3) gegen niedrig (T1) | −0,14 gegen −0,26 R | +0,11 gegen +0,43 R |

Deine Beobachtungen am Chart sind richtig für die Zeit, aus der die Bilder stammen (2021). Über alle DEV-Jahre tragen sie nicht. Ein Filter „nicht zu weit von der Zone“ oder „nicht direkt vor dem VWAP“ hätte 2021/22 geholfen und 2023/24 geschadet.

## 6. Zufallsvergleich (Zusatzauswertung, nicht im Protokoll)

**Frage:** Wie sähe der Atlas aus, wenn kein Merkmal wirkt?

**Vorgehen:**

- Die Ergebnisse (R2 und T60 gemeinsam je Setup) wurden innerhalb jeder Hälfte zufällig auf die Setups verteilt. Die Merkmale blieben, wie sie sind.
- Es gab 300 Durchläufe. Jeder lief durch dieselbe Atlas-Rechnung.

| Größe | beobachtet | Zufall: Mittel | Zufall: Anteil ≥ beobachtet |
|---|---|---|---|
| gleich gerichtete Merkmale | 10 | 10,5 | 61 % |
| bester min(Vorzeichen × t) | 0,86 | 0,79 | 38 % |
| Merkmale mit allen 4 Spannen gleich gerichtet | 7 | 8,1 | 72 % |

**Grenze:** Die Vertauschung zerstört auch Abhängigkeiten zwischen Setups desselben Tages. Als Maßstab reicht sie: Der Atlas liegt mitten in der Zufallsverteilung.

**Zum Studie-31-Kriterium:** In 26 % der Zufallswelten hätte schon ein einziges Merkmal das Kriterium min(Vorzeichen × t) ≥ 1 erfüllt. Studie 31 hätte also auch bei K ≥ 1 nur einen schwachen Hinweis geliefert. Der Test auf 2019/2020 war genau dafür da.

## 7. Folgen

1. **Studie 31:** K = 0, keine Regel, kein Lauf (siehe `STUDY31_ERGEBNIS.md`).
2. **Kein Kandidat für VAL.** Nichts aus diesem Atlas rechtfertigt es, den Validierungsblock zu öffnen.
3. **Mehr Filter auf dieselben 554 Setups bringen nichts.** Die Stichprobe ist zu klein für Wirkungen dieser Größe: Bei T60 liegt die Streuung bei etwa 2,7–3,0 R, je Terzil gibt es rund 118 bzw. 67 Setups. Nötig sind mehr Ereignisse. Möglichkeiten:
   - NQ und ES zusammen (Studie 32 liefert die ES-Seite)
   - normierte statt absoluter Schwellen, damit 2019/2020 vergleichbar werden
   - eine breitere Setup-Definition
4. **Wenn weiter, dann nur so:** vorab genau **eine** Hypothese festlegen und auf einem gepoolten, frischen Datenstück prüfen. Kandidaten wären „mit dem Trend“ oder „NQ/ES einig am Extrem“. Das braucht ein eigenes Protokoll.

## 8. Grenzen

- Es gibt nur DEV, keinen Test außerhalb.
- Es ist nur die Hauptvariante 0.4|POS. Die anderen 3 Varianten sind gespeichert, wurden aber nicht ausgewertet (so im Protokoll).
- Terzilgrenzen aus DEV-A machen DEV-B-Klassen ungleich groß.
- Unendliche Werte bei „kein Level vor dem Trade“ zählen im Atlas als NA (bekannte Eigenheit, im Protokoll angelegt). In Studie 31 wären sie als oberste Klasse gezählt worden.
- Die Ausführung ist leicht zu freundlich (Prüfbericht A1: Gebühr, Sweep-Stop). Für Vergleiche zwischen Klassen spielt das kaum eine Rolle.
