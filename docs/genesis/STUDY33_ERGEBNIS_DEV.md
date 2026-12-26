# Studie 33 – Ergebnis (DEV, beschreibend): Regime-Atlas, Trendtage gegen Rücklauftage

Protokoll `STUDY33_PROTOKOLL.md` (STUDY33-v1, eingefroren 26.12.2026 00:20 UTC, Commit `8da76d8a`), gelaufen am 26.12.2026. Nur DEV, nur Beschreibung, keine Regel.

## Kurz

- **Tage:** 856 DEV-Tage mit Typ. 30 Tage ohne Typ, das sind Feiertage und Halbtage mit weniger als 300 RTH-Minuten.
- **Verteilung:** Trendtage 48 % (2021–22) bzw. 40 % (2023–06/24), Rücklauftage 12 % bzw. 10 %, Rangetage 40 % bzw. 50 %.
  - Der Anteil der Trendtage fiel von 52 % (2022) auf 37 % (2024).
  - Trendtage sind volatiler: Spanne etwa 1,0–1,1 × ATR20 gegen etwa 0,8.
- **Keine Beharrlichkeit:** Der Vortagstyp sagt den Tagestyp kaum voraus. Nach einem Trendtag folgt in 46 % bzw. 43 % wieder einer, bei einem Grundanteil von 48 % bzw. 40 %.
- **Orakel (nicht handelbar):**
  - An Trendtagen lagen Setups **mit** der späteren Tagesrichtung klar im Plus, **gegen** sie klar im Minus.
  - An Rücklauftagen verloren Setups in beide Richtungen.
  - An Rangetagen kippte das Bild: 2023–24 gewann eher die Gegenrichtung.
- **Früherkennung bis 10:30:** Eine effiziente erste Stunde kündigt mehr Trendtage (+14 bis +17 Prozentpunkte) und deutlich weniger Rücklauftage (etwa −10 Prozentpunkte) an. Das gilt stabil in beiden Hälften, aber nur mäßig stark.
- **Setup-Merkmale gegen Tagesrichtung:**
  - VWAP-Anteil, IB-Ausbruch, Tagesbewegung, Abstand zum VWAP und die ES-Lage zeigen sehr zuverlässig, ob ein Setup mit dem Tag läuft (bis 80–90 % gegen 15–35 %, stabil).
  - Effizienz 60 min, ES-Effizienz und ES-2RxV-Kerze zeigen es **nicht**.
- **Der Haken:** Zum Setup-Zeitpunkt ist ein großer Teil der Tagesbewegung schon gelaufen. Die Merkmale erkennen also die Richtung des Tages, für den Trade bleibt aber nur ein kleiner Vorteil (Studie 30: +0,4 bis +0,7 R bei T60, nicht gesichert). Das passt genau zu deiner Kritik an Bild 59 („Move schon gelaufen“).

## Definitionen

Siehe Protokoll. Gemessen wird im RTH (09:30–16:00 ET) aus den eingefrorenen MNQ-1-min-Balken.

| Tagestyp | Bedingung (in dieser Reihenfolge geprüft) |
|---|---|
| **Trendtag** | \|Schluss − Eröffnung\| ≥ 0,5 × Spanne **und** Schluss im äußeren Viertel der Spanne in Tagesrichtung |
| **Rücklauftag** | erste Stunde in die eine Richtung, Schluss auf der anderen Seite der Eröffnung, \|Schluss − Eröffnung\| ≥ 0,25 × Spanne |
| **Rangetag** | alles andere |

## O1 – Häufigkeit, Volatilität, Beharrlichkeit

| Tagestyp | DEV-A Anteil (n) | DEV-B Anteil (n) | Volatilität Median A / B (Spanne/ATR20) | Gerichtetheit Median A / B |
|---|---|---|---|---|
| Trendtag | 48 % (235) | 40 % (148) | 1,03 / 1,13 | 0,74 / 0,73 |
| Rücklauftag | 12 % (56) | 10 % (35) | 0,82 / 0,80 | 0,38 / 0,36 |
| Rangetag | 40 % (198) | 50 % (184) | 0,85 / 0,81 | 0,26 / 0,25 |

| Jahr | Trendtag | Rücklauftag | Rangetag |
|---|---|---|---|
| 2021 | 44 % | 12 % | 44 % |
| 2022 | 52 % | 11 % | 37 % |
| 2023 | 42 % | 10 % | 48 % |
| 2024 (bis 30.06.) | 37 % | 9 % | 54 % |

**Übergänge Vortag → Tag:**

| Vortag | Tag danach DEV-A: Trend / Rücklauf / Range | Tag danach DEV-B: Trend / Rücklauf / Range |
|---|---|---|
| Trendtag | 46 % / 13 % / 42 % (n 234) | 43 % / 8 % / 49 % (n 148) |
| Rücklauftag | 57 % / 12 % / 30 % (n 56) | 35 % / 12 % / 53 % (n 34) |
| Rangetag | 48 % / 10 % / 42 % (n 198) | 40 % / 10 % / 50 % (n 184) |

Die Zeilen unterscheiden sich kaum vom Grundanteil. Das einzige auffällige Feld (Trend nach Rücklauftag in DEV-A: 57 %) beruht auf 56 Tagen und dreht in DEV-B.

## O2 – Orakel: Was wäre Regime-Wissen wert? (nicht handelbar)

Gezeigt werden die S26-Setups aus Studie 30 (Hauptvariante, 550 mit Tagestyp), jeweils mittleres R (n).

| Tagestyp | Richtung zum Tag | DEV-A T60 | DEV-B T60 | DEV-A R2 | DEV-B R2 |
|---|---|---|---|---|---|
| Trendtag | mit | **+0,56** (85) | **+1,81** (55) | +0,22 (85) | +0,29 (55) |
| Trendtag | gegen | **−0,78** (89) | **−1,04** (35) | −0,25 (89) | −0,51 (35) |
| Rücklauftag | mit | −0,60 (20) | −0,62 (12) | −0,15 (20) | −0,27 (12) |
| Rücklauftag | gegen | −0,82 (20) | −0,72 (8) | −0,27 (20) | −0,66 (8) |
| Rangetag | mit | +0,36 (66) | −0,03 (42) | +0,13 (66) | −0,15 (42) |
| Rangetag | gegen | −0,72 (69) | +0,41 (48) | −0,30 (69) | +0,26 (48) |

- **Trendtage:** Hier liegt das Potenzial. Mit der Tagesrichtung lag der PF bei 1,70 (DEV-A) und 3,77 (DEV-B), dagegen bei 0,25 bzw. 0,00.
- **Rücklauftage:** In beiden Richtungen negativ. Die Abfolge (Absorption, dann Flip) wird an solchen Tagen in beide Richtungen ausgestoppt.
- **Rangetage:** nicht stabil. 2021–22 gewann „mit“, 2023–24 „gegen“. Das passt zum Anstieg der Rangetage 2023/24 und zur Umkehr der Grundlinie in Studie 30.
- **Achtung:** Das ist eine Obergrenze. Die Tagesrichtung steht erst um 16:00 fest, und der Trade bewegt sie selbst mit.

## O3 – Früherkennung bis 10:30 ET

Anteil Trend- / Rücklauf- / Rangetage je Terzil (Grenzen aus DEV-A):

| Frühe Größe | Terzil | DEV-A | DEV-B |
|---|---|---|---|
| IB-Effizienz (erste Stunde gerichtet) | niedrig | 41 / 15 / 44 % | 32 / 16 / 51 % |
| | hoch | **58 / 4 / 38 %** | **46 / 5 / 49 %** |
| IB-Spanne / ATR20 | niedrig | 44 / 18 / 38 % | 40 / 12 / 48 % |
| | hoch | 53 / 8 / 39 % | 43 / 3 / 55 % |
| Eröffnungslücke / ATR20 | niedrig | 46 / 13 / 40 % | 35 / 14 / 51 % |
| | hoch | 49 / 13 / 38 % | 39 / 8 / 52 % |

- Die **IB-Effizienz** ist die nützlichste frühe Größe. Ist die erste Stunde gerichtet, kommen mehr Trendtage und kaum Rücklauftage. Das gilt in beiden Hälften, Trennschärfe aber nur mäßig.
- **Breiter IB** heißt weniger Rücklauftage, der Effekt auf Trendtage ist klein.
- Die **Lücke** sagt wenig.

## O4 – Erkennen die Setup-Merkmale die Tagesrichtung?

Anteil der Setups, die *mit* der späteren Tagesrichtung liefen:

| Merkmal | DEV-A unterste → oberste Klasse | DEV-B unterste → oberste Klasse | stabil |
|---|---|---|---|
| IB-Ausbruch in Richtung (`ib_al`) | 17 % → 89 % | 28 % → 86 % | ja |
| Tagesbewegung in ATR (`day_move_atr`) | 13 % → 90 % | 15 % → 78 % | ja |
| Abstand zum VWAP in ATR (`vwap_ext_atr`) | 19 % → 85 % | 21 % → 78 % | ja |
| VWAP-Anteil in Richtung (`share_al`) | 17 % → 82 % | 35 % → 80 % | ja |
| S26-Trendtag (`trend`) | 33 % → 82 % | 43 % → 82 % | ja |
| ES-VWAP-Anteil (`es_share_al`) | 26 % → 73 % | 38 % → 78 % | ja |
| ES auf derselben VWAP-Seite (`es_vwap_al`) | 32 % → 69 % | 39 % → 68 % | ja |
| SuperTrend 5 min (`st5_al`) | 35 % → 67 % | 43 % → 67 % | ja |
| NQ/ES uneinig am Extrem (`smt30_al`) | 54 % → 39 % | 57 % → 44 % | ja (uneinig = seltener mit dem Tag) |
| Effizienz 60 min (`er60`), ES-Effizienz, ES-2RxV-Kerze | um 50 % | um 50–60 % | kein Unterschied |

**Warum wird daraus kein starker Filter?** Studie 30 zeigt für dieselben Merkmale nur kleine, nicht gesicherte Vorteile beim Ergebnis. Zum Beispiel VWAP-Anteil oberstes gegen unterstes Terzil, T60: +0,43 R (DEV-A) und +0,72 R (DEV-B). Dafür gibt es drei Gründe:

1. Was die Merkmale erkennen, ist zum großen Teil **schon passiert**: Tagesbewegung, Abstand zum VWAP. Der Rest der Bewegung nach dem Einstieg ist kleiner.
2. Etwa 10 % der Tage sind Rücklauftage. Dort verliert die Abfolge in beide Richtungen.
3. An Rangetagen kippte 2023/24 der Vorteil zur Gegenrichtung.

## Was daraus folgt

1. **Das Regime ist wichtig, und es ist messbar.** Die Obergrenze an Trendtagen ist groß. Die Trendrichtung ist zum Setup-Zeitpunkt gut erkennbar, der Trendtag selbst ab 10:30 mäßig.
2. **Die heutige Abfolge nutzt das kaum.** Ihr Einstieg kommt oft spät, nach einem großen Teil der Bewegung. Das ist deine Kritik an Bild 59, jetzt mit Zahlen belegt.
3. **Mögliche Hypothese für später** (nicht getestet, braucht eigenes Protokoll):
   - Nur in Trendrichtung handeln, an Tagen mit gerichteter erster Stunde.
   - Früh einsteigen, also wenig Ausdehnung seit dem Beginn der Bewegung.
   - Rücklauf-Gefahr meiden.

   Das sind voraussichtlich nur etwa 60–100 Setups in DEV. Das reicht nicht für einen trennscharfen Test, ohne NQ und ES zu poolen und weitere Jahre normiert einzubeziehen.
4. Kein Antrag auf VAL.

## Grenzen

- Der Tagestyp wird nur auf MNQ gemessen. ES geht über die S30-Merkmale ein.
- Die Schwellen sind gesetzt (0,5 / 0,75 / 0,25). Andere Schwellen verschieben die Anteile.
- Die Zellen in O2 sind klein (8–89 Setups).
- Alles stammt aus DEV, es gibt keinen Test außerhalb.
- Die Übergänge zählen nur aufeinanderfolgende Tage mit Typ. Feiertage werden übersprungen.

## Gegenprüfung (26.12.2026, ~02:55 MEZ)

Mit eigenem Code nachgerechnet, nur lesend. Grundlage waren die Definitionen im Protokoll, nicht `study33.py`:

- **Tage:** 80 zufällig gezogene DEV-Tage wurden direkt aus den 1-min-Balken nachgerechnet.
  - Tagestyp 80 von 80 gleich.
  - O, H, L, C, Spanne, Richtung, Richtung der ersten Stunde, IB-Spanne, RTH-Minuten, DE und CLV sind exakt gleich.
  - Die IB-Effizienz ist exakt gleich, gerechnet als Weg von Schluss zu Schluss ab der Eröffnung.
- **Kausalität:** Die ATR20 ist bei allen geprüften Tagen das Mittel der 20 vorherigen Tage mit Typ, nie der Tag selbst. Die Eröffnungslücke ist exakt gleich.
  - Bezug der Lücke ist der Schluss des vorigen Tages mit Typ. Nach einem Feiertags-Halbtag ist das also der Tag davor. Das betrifft nur den ersten Tag nach jedem der 30 Tage ohne Typ.
- **Tage ohne Typ:** 10 Stichproben, alle Halbtage mit 210–225 RTH-Minuten.
- **Auswertung:** Die O3-Terzilgrenzen und Typ-Anteile für IB-Effizienz, IB-Spanne und Lücke sind identisch. Die O2-Tabelle ist in jeder Zelle identisch (n und mittleres R; Population 554, davon 550 an Tagen mit Typ).
- **Nachtrag aus Studie 32:** NQ und ES zusammenzulegen bringt weniger als erhofft. ES liefert nur 201 Setups, und die Merkmale wirken auf beiden Instrumenten nicht gleich (`STUDY32_ERGEBNIS_DEV.md`).
