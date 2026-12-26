# Studie 33 – Regime-Atlas: Trendtage gegen Rücklauftage (MNQ, DEV, beschreibend)

Version STUDY33-v1. Eingefroren vor dem ersten Lauf, zusammen mit `research/genesis-engine/study33.py` und `test_study33.py`.

## Anlass

Der Nutzer will das Regime ausdrücklich messen: Trend gegen Rücklauf, dazu die Volatilität. Er fragt außerdem, ob man mit dem Trend handeln soll oder gezielt gegen ihn. Studie 30 misst das Regime nur *zum Setup-Zeitpunkt* (VWAP-Anteil, SuperTrend, Effizienz, IB-Ausbruch, ES-Lage). Was fehlt, ist der Tagestyp selbst. Offen ist außerdem, ob sich Regime-Wissen überhaupt lohnen würde.

## Abgrenzung

- **Nur Beschreibung.** Keine Regel, keine Auswahl, kein Handel, keine Optimierung.
- **Nur DEV** (01.01.2021–30.06.2024). VAL, FINAL, CMP und FWD bleiben zu.
- Ergebnisse dienen nur der Planung einer späteren Studie. Diese braucht ein eigenes eingefrorenes Protokoll.

## Daten

- MNQ-1-min-Balken aus dem eingefrorenen Cache `bars1m` (Build `bars1m-1`, nur DEV), gelesen je Tag mit aktivem Speicherwächter.
- Setups und Merkmale aus Studie 30: Hauptvariante 0.4|POS, Population wie dort (gültiger Kandidat, VPOC-Meidung, beide Ausstiege ausgeführt), Ergebnisse T60 und R2.
- Terzilgrenzen der S30-Merkmale: aus dem Studie-30-Bericht (DEV-A).
- Hälften wie Studie 30: DEV-A 2021–2022, DEV-B 01.01.2023–30.06.2024.

## Definitionen (fest, ohne Optimierung)

**RTH:** 09:30–16:00 ET, Balken ohne Nachtflag. Ein Tag hat nur dann einen Typ, wenn mindestens 300 RTH-Minuten vorliegen (Halbtage und Lücken fallen heraus) und die erste Stunde Daten hat.

**Tagesmaße:**

| Maß | Formel |
|---|---|
| O, H, L, C | RTH-Eröffnung, -Hoch, -Tief, -Schluss |
| Spanne | H − L |
| Richtung | Vorzeichen von C − O |
| Gerichtetheit DE | \|C − O\| / Spanne |
| Schlusslage CLV | (C − L) / Spanne |
| Richtung erste Stunde | Vorzeichen von (Schluss 10:29-Balken − O) |
| IB-Spanne | Hoch − Tief 09:30–10:30 |
| IB-Effizienz | \|Schluss 10:29 − O\| / Summe der Minutenbewegungen bis dahin |

**Tagestyp**, geprüft in dieser Reihenfolge:

1. **TREND:** DE ≥ 0,5 und Schluss am Rand in Richtung des Tages (CLV ≥ 0,75 bei Plus, ≤ 0,25 bei Minus).
2. **REVERSAL (Rücklauftag):** Die erste Stunde lief in die eine Richtung, der Schluss liegt auf der anderen Seite der Eröffnung, und DE ≥ 0,25.
3. **RANGE:** alles andere.

**Kausale Größen:**

- ATR20 = Mittel der RTH-Spannen der 20 vorherigen Tage mit Typ (nie der Tag selbst).
- Volatilität = Spanne / ATR20 (das ist eine Ex-post-Größe des Tages).
- Frühe Größen, bekannt um 10:30 ET:
  - IB-Spanne / ATR20
  - IB-Effizienz
  - Eröffnungslücke \|O − voriger RTH-Schluss\| / ATR20

## Auswertung

**O1 – Häufigkeit und Beharrlichkeit:**

- Tagestypen je Jahr und je Hälfte
- Median von Volatilität und Gerichtetheit je Typ
- Übergänge Vortagstyp → Tagestyp je Hälfte

**O2 – Orakel (nicht handelbar):**

- S30-Setups je Tagestyp und *mit / gegen / flach* zur Tagesrichtung
- Werte je Gruppe: n, mittleres R, Netto, PF, Treffer für T60 und R2, je Hälfte
- Die Tagesrichtung steht erst um 16:00 fest, und der Trade selbst bewegt sie mit. Das Ergebnis ist darum eine **Obergrenze** für den Nutzen von Regime-Wissen, keine Strategie.

**O3 – Früherkennung:**

- Für jede frühe Größe: Terzile (Grenzen aus DEV-A) und daraus der Anteil der Tagestypen je Terzil und Hälfte
- „Stabil“ heißt: T3 minus T1 hat in beiden Hälften dasselbe Vorzeichen.

**O4 – Setup-Merkmale gegen Tagesrichtung:**

- Merkmale aus Studie 30:
  - share_al, trend, st5_al, ib_al, er60, day_move_atr, vwap_ext_atr
  - es_vwap_al, es_share_al, es_er60, es_rb_al, smt30_al
- Je Klasse der Anteil der Setups, die *mit* der späteren Tagesrichtung liefen
- „Stabil“ heißt: oberste minus unterste Klasse hat in beiden Hälften dasselbe Vorzeichen.

Es gibt keine Signifikanzschwelle und keine Auswahl. Berichtet werden alle Größen.

## Vorab Gesehenes (offen gelegt)

Vor dem Schreiben dieses Protokolls war ein vorläufiger Zwischenstand des Studie-30-Atlas sichtbar (871 von 886 Tagen). Er zeigt: Trend-Merkmale gehen eher in dieselbe Richtung, sind aber schwach. Die Typ-Definitionen oben sind gängige Konventionen (Gerichtetheit, Schlusslage, erste Stunde). Ihre Schwellen sind gesetzt, nicht aus Daten gewählt.

## Grenzen

- Der Tagestyp wird nur auf MNQ gemessen. ES geht über die kausalen S30-Merkmale ein (O4).
- O2 schaut in die Zukunft (Tagesschluss) und ist nicht handelbar.
- Die Zellen sind klein: rund 550 Setups auf 3 Typen × 3 Richtungen × 2 Hälften.
- Die Schwellen 0,5 / 0,75 / 0,25 sind gesetzt. Andere Schwellen ergäben andere Anteile.
- Es gibt keinen Test außerhalb von DEV.

## Folgen

- Kein Ergebnis dieser Studie ist eine Handelsfreigabe oder ein Antrag auf VAL.
- Zeigt O2 eine große Obergrenze *und* O3 oder O4 eine stabile Früherkennung, darf eine spätere Studie einen Regime-Filter **vorab** festlegen und auf einem frischen Block prüfen. Das geht nur mit eigenem Protokoll und Freeze.
