# Grünauer: neue Information oder Wiederholung? (Auswertung der lokalen Beitragstexte, 26.12.2026)

## Ergebnis

**Die Beitragstexte enthalten keine neue, vor dem Einstieg messbare Regel.** Was sich vorab messen lässt, wurde schon getestet und ist
durchgefallen:
- Kontext, Ort, Absorption mit großen Footprint-Zellen;
- Rückkehr in die Value Area;
- ES als Signal, Ausführung im NQ;
- erste 5-Minuten-Kerze.

Neu wäre zum Beispiel eine Reihenfolge mehrerer Preisstufen oder ein ES-Ereignis als Ausstieg. Dafür gibt es **keinen Textbeleg**. Der Rest
braucht die sichtbare Markttiefe (L2) oder bleibt Ermessen. Für das London-Fenster gibt die Quelle keine vollständige Regel. Eine
neue Uhrzeit allein ist kein Mechanismus. **Keine neue Studie, kein Lauf.**

## Grundlage und Grenzen

**Nur lokale Texte, keine Marktdaten.**
- **Quelle:** gesicherte Beitragstexte unter `A:/FOB-Data/_state/research/gruenauer/` (nicht im Repo). Ausgewertet in zwei lokalen
  Agentenläufen (`ANALYSE.md`, `ANALYSE_V2.md`, `trades.csv`, `local_ids.csv`, Skripte in `_skripte/`).
- **Belege nur als lokale IDs G-0001 … G-0853**, chronologisch. Die Zuordnung zur Plattform liegt nur lokal. Keine Zitate, Links oder
  Konten im Repo.
- **Ausgeschlossen:**
  - Bilder und Charts wurden nicht ausgewertet.
  - Keine Inhalte gingen an externe Dienste, es gab keine neue Erfassung.
  - Die FWD-Beispiele ab 14.12.2026 (frühere Bildauswertung) bleiben gesperrt und wurden nicht verwendet.
- **Bestand:**
  - 853 Beiträge (2020-03-26 … 2026-09-25), davon 781 mit Text.
  - Das Profil nennt 925. Die übrigen 72 sind vermutlich die neuesten (nicht geprüft).
  - FWD: 0 Beiträge im Bestand.
- **Zählweise:**
  - Regeln auf dem Text, dazu dokumentierte Einzelentscheidungen.
  - Treffer wurden stichprobenartig gelesen (Beispiel „ausbleibender Fortschritt“: 16 Treffer, 15 bestätigt).
  - 27 Zitate der lokalen Analyse wurden per Skript gegen den Text geprüft: 0 Fehler.
  - Die Situationstabelle habe ich unabhängig nachgezählt (190 Zeilen, Blöcke, Ergebnisse, Instrumente, Richtungen stimmen).
- **Uhrzeiten im Text sind Wiener Ortszeit.** 15:30 Wien entspricht 09:30 ET.
- **Kuratierte Beiträge erlauben keine Trefferquote.** Ergebnisse stehen meist nur im Bild.

## 1 Kategorien je Beitrag

Die Regel wurde vor dem Zählen festgelegt. Es zählt die erste zutreffende Stufe:
1. Wiederholung;
2. konkrete Situation (Marktmoment mit Ort **und** Auslöser im Text);
3. Werbung bzw. Community;
4. Ergebnis ohne vorab genannte Regel;
5. Ausbildung ohne konkrete Situation;
6. Sonstiges.

| Jahr | Situation | Werbung | Ergebnis | Ausbildung | Wiederholung | Moment unvollständig | ohne Moment | ohne Text | Summe |
|---|---|---|---|---|---|---|---|---|---|
| 2020 | 1 | 0 | 0 | 1 | 0 | 2 | 2 | 43 | 49 |
| 2021 | 19 | 1 | 10 | 9 | 3 | 66 | 14 | 0 | 122 |
| 2022 | 29 | 2 | 7 | 1 | 0 | 37 | 7 | 0 | 83 |
| 2023 | 29 | 2 | 16 | 8 | 0 | 39 | 8 | 2 | 104 |
| 2024 | 62 | 9 | 20 | 14 | 5 | 52 | 9 | 15 | 186 |
| 2025 | 28 | 27 | 84 | 1 | 0 | 17 | 1 | 8 | 166 |
| 2026 | 21 | 54 | 44 | 2 | 1 | 17 | 0 | 4 | 143 |
| **Summe** | **189** | **95** | **181** | **36** | **9** | **230** | **41** | **72** | **853** |

- **Moment unvollständig (230):** 51 nennen einen Auslöser ohne Ort, 56 einen Ort ohne Auslöser, 123 keins von beiden.
- **Empfindlichkeit:**
  - Hätte Werbung Vorrang, blieben 171 Situationen.
  - Wäre ein benannter Ort Pflicht, blieben 161.
- **Ab 2025 überwiegen Ergebnis- und Werbebeiträge.**

## 2 Eindeutige Situationen

**192 Situationsbeiträge ergeben 190 eindeutige Situationen.** Zusammengelegt wurde bei:
- gleichem Markttag, gleicher Instrumentfamilie (ES und NQ zählen als eine) und gleichem Setup bzw. gleicher Uhrzeit;
- ausdrücklichen Verweisen (Plan und Auflösung, Nachtrag).

30 Kandidatenpaare (±1 Tag) wurden geprüft.

**Markttag und Veröffentlichung sind getrennt:**
- Markttag bekannt bei 168 Situationen, unbekannt bei 22.
- Bei unbekanntem Markttag dient der Veröffentlichungstag zur Blockzuordnung (getrennt ausgewiesen). Kein Fall liegt nahe einer
  Blockgrenze.
- 18 Beiträge wurden erst nach dem Markttag veröffentlicht.

| Block | Situationen | Markttag bekannt | nur über Veröffentlichung | Gewinn | Verlust | neutral/BE | ausgelassen | unbekannt |
|---|---|---|---|---|---|---|---|---|
| vor 2019, Y2019 | 0 (keine Daten) | – | – | – | – | – | – | – |
| Y2020 | 1 | 0 | 1 | 0 | 0 | 0 | 0 | 1 |
| DEV 2021-01 … 2024-06 | 119 | 107 | 12 | 13 | 0 | 0 | 0 | 106 |
| VAL 2024-07 … 12 | 21 | 20 | 1 | 6 | 0 | 0 | 0 | 15 |
| FINAL 2025 | 28 | 21 | 7 | 18 | 0 | 0 | 0 | 10 |
| CMP 2026 vor 12-14 | 21 | 20 | 1 | 11 | 0 | 1 | 0 | 9 |
| FWD ab 2026-12-14 | 0 (nicht im Bestand) | – | – | – | – | – | – | – |
| **Summe** | **190** | **168** | **22** | **48** | **0** | **1** | **0** | **141** |

- **Instrument:** ES/NQ 145, CL 11, GC 7, HG 3, mehrere 1, unbekannt 23.
- **Richtung:** short 91, long 72, unbekannt 27.
- **Ort:** benannt 160, nur generisch 29, interpretiert 1.
- **Ergebnis:** bei 141 von 190 unbekannt (74 %). Unbekannt zählt nie als 0. 34 von 36 Beiträgen mit Verlust stehen außerhalb der
  Situationen: Es sind Ergebnisbeiträge ohne Ort und Auslöser. Keine gezeigte Situation endet im Text mit Verlust.

## 3 Regelmatrix

Spalte „Anzahl“: Beiträge mit dem Merkmal / eindeutige Situationen mit dem Merkmal (von 190).

| Regelteil | Was beschrieben wird | Status | Anzahl | Gegenbeispiele |
|---|---|---|---|---|
| Information vor Einstieg | Kontext-Etikett vor dem Trade; selten eine Vorab-Analyse; ab 2026 Ankündigung im Community-Chat (Inhalt nicht im Bestand) | Etikett ausdrücklich beschrieben; Herleitung interpretiert; Chat nicht messbar | Vorab-Info 40/12; Etikett 281/109 | 7 (G-0431, G-0477 ohne Voranalyse; G-0368, G-0438, G-0445, G-0483, G-0820 Kontext erst im Verlauf) |
| Markt | ES als Signal, Einstieg im NQ (ab Mitte 2021) | ausdrücklich beschrieben | 124/36 | 9 NQ-Situationen ohne ES-Bezug; 63 ES-Situationen ab 2023 ohne NQ |
| Session | US-Kassahandel ab 15:30 Wien; Vormittag/London 2021–22 und 2025–26 | ausdrücklich beschrieben | 561/165 | 80 Situationen außerhalb 15:30–16:30 Wien; 48 ohne Uhrzeit |
| Ort | Value Area (2022 auch der letzten 2 Stunden), Volumenbergkante, Tages-/Vortageshoch/-tief, Single Print, Balance-Zone, POC, VWAP, erste M5-Kerze | Typ ausdrücklich beschrieben; **Preisgrenzen fast nie im Text** | 316/189 (benannt 221/161) | 29 Situationen nur generisch |
| Trend-/Range-Kontext | Trend-/Rangetag, Profilform | Etikett selten ausdrücklich; Kriterien interpretiert | 24/15 | 5 Kontextwechsel im Verlauf |
| Richtung | meist mit dem Tageskontext | ausdrücklich beschrieben | 437/163 | 12 Situationen gegen den Kontext |
| Initiator | aggressive Käufer/Verkäufer, passive Seite nimmt auf | interpretiert (aus Delta/Footprint geschlossen) | 70/43 | 48 Situationen folgen dem Aggressor statt einer Absorption |
| Ausbleibender Fortschritt | Kaufdruck ohne Anstieg, Markt wird langsamer | selten ausdrücklich; **keine Dauer oder Schwelle**: nicht messbar | 18/6 | 46 Ausbruchs-Situationen ohne Stillstand |
| Footprint-Zelle/Preisstufe | einzelner Preis mit Delta; Delta-Sprung mit Zahlen; absorbierte Kontrakte gegen durchschnittliche Limit-Order-Größe | ausdrücklich in wenigen; **Reihenfolge mehrerer Zellen nie** | 15/12 | 31 Situationen mit Absorption ohne Preis/Zelle |
| Gegenreaktion | Ablehnung, Rückkehr in Value Area bzw. Zone, Fehlausbruch | ausdrücklich beschrieben; Stärke nicht messbar | 122/82 | 29 Ausbruchs-Situationen ohne Reaktion |
| Zeitliche Reihenfolge | allgemein Kontext → Ort → Setup; einzelne Chronologien | allgemein ausdrücklich; konkret selten | 22/13 | 11 Beiträge mit zu frühem Einstieg |
| Einstieg | Rücksetzer abwarten; je einmal wenige Ticks unter dem M5-Schluss (G-0340) bzw. unter der 2-h-VAL (G-0221) | Ort teils ausdrücklich; **Market oder Limit nie genannt** | 16/10 | 6 direkt in die Bewegung |
| Ungültigkeit | nur allgemein („bei Irrtum raus“) | nicht messbar (kein Preis) | 10/0 | 9 gedreht, laufen gelassen oder aufgestockt |
| Stop | selten vorab in Ticks (G-0056, G-0147); sonst Break-even nachziehen, Tagesverlustgrenze | meist nicht messbar | 56/14 | 25 Verlustbeiträge ohne Stop-Angabe |
| Ziel | feste Ticks; je einmal Tages-POC (G-0199) und 2-h-VAH (G-0242); sonst realisierte Ticks | überwiegend erst nach dem Ergebnis bekannt | 43/11 | 9 laufen gelassen bzw. Ziel überschritten |
| Auslassgründe | nicht in laufende Bewegungen springen, zu volatil, kein Signal, Delta gegen Kontext | ausdrücklich beschrieben | 46/17 | 8 trotzdem gehandelt |

## 4 Antworten auf die Einzelfragen

| Frage | Befund | Folgerung |
|---|---|---|
| a) Entscheidet die Reihenfolge mehrerer Footprint-Zellen? | **0 Beiträge.** Absorption steht in 44 Beiträgen, nur an einem Ort (19 mit Ort im selben Satz). Konkreter Preis 5, Delta-Sprung mit Zahlen 2, Menge gegen Ø Limit-Größe 4, Ereignisfolge an einem Ort bzw. ES → NQ 8 | keine neue Information über die Zellgröße hinaus (getestet in S17/S25/S26) |
| b) Wird ein ES-Ereignis als NQ-Ausstieg beschrieben? | **Kein klarer Fall.** Einmal (G-0565) führte eine ES-Situation zum Drehen einer NQ-Position; das Ereignis steht nur im Bild. ES-POC bzw. 2-h-VAH als Ziel je einmal, jeweils ES im ES | ein ES-Ziel ist kein MNQ-Preis; nicht spezifiziert |
| c) Ausbleibender Fortschritt mit Dauer? | **0.** Ohne Dauer 15 bestätigte Beiträge | die Stillstands-Regel von S34 (60 s) ist eine eigene Festlegung, keine Quellenangabe |
| d) „Delta oben positiv, Kerze rot“ | 3 Beiträge und 1 spiegelbildlicher (G-0185, G-0221, G-0521; G-0220). **Kerzentyp und Zeiteinheit in 0 von 4** | entspricht S40 ABSTOP bzw. S20, ohne genauere Definition |
| e) Beobachtbar oder Absicht? | aggressive Trades 76/41 (messbar); aggregierte Tiefe 23/12 (Orderbuch 14, Heatmap 3, Ø Limit-Größe 5, Mauer 5: braucht L2); nicht beobachtete Absicht 43/21 (u. a. Iceberg 5); Spoofing/Queue 0. Ab 2024-08 dreimal ausdrücklich ohne Orderbuch (G-0484, G-0518, G-0525) | Tiefen-Teil: Daten fehlen; Absicht: auch mit L2 nicht beobachtbar |
| f) Tageskontext vorab messbar? | 108 Situationsbeiträge mit Etikett, nur 19 begründet. Vor Sessionbeginn messbar 30/23, VA heute gegen Vortag 5/3, Profilform 10/7, erst intraday 14/10, Wechsel im Verlauf 5/5 | der vorab messbare Teil ist in S16/S30/S40 abgedeckt |

## 5 Vergleich mit den bisherigen Studien

| Baustein bei Grünauer | Nächste getestete Regel | Ergebnis dort | Neu? |
|---|---|---|---|
| Ablauf Kontext → Ort → Setup (Absorption, dann Aggression) | S17 (POI → Absorption → Aggression, Range-Kerzen, WF); S25 (strenge Abfolge Retest → Absorption in der Zone → Aggression); S26 (Level-Konfluenz → Heavy Absorption → Delta- und Kerzen-Flip) | alle durchgefallen | nein |
| Tageskontext aus Vortag und Value Area | S16 (Kontext-Regelsuche, WF); S30 (Kontext-Atlas NQ+ES, 37 Merkmale); S40 (76 Merkmale inkl. Vortages-VA) | kein Merkmal trägt | nein, soweit vorab messbar |
| ES als Signal-, NQ als Ausführungsmarkt | S21 (Divergenz/SMT); S32 (S26 auf ES, NQ als Partner); S34 (ES-Hoch über PDH scheitert → MNQ); S40 (SMT, DIVERGE); S41 (Spread) | durchgefallen | nein |
| Uhrzeit nach der Kassaeröffnung (Median 32 min danach) | S34 09:35–10:30 ET; S40 ab 09:35 ET | durchgefallen | nein |
| Orte VAL/VAH, HVN/LVN, Tages- und Vortageshoch/-tief | S40 LEVEL (13 POI-Arten); S17–S19 (POI); S25 (Zonen PD/ON/H60/H30/H15); S14 (HVN) | durchgefallen; POI halten so oft wie Zufall (Nachtrag S40) | nein |
| Footprint-Zellen (große Zahlen in einzelnen Zellen) | S17, S25, S26 (dazu S27/S28/S32): Heavy-Absorption-Zelle im Docht genau am POI, Schwelle Mittel + k·σ der Zellen der letzten 100 Kerzen (S25/S26: k = 3, ≥ 100 Kontrakte), danach Aggression bzw. Live-Delta-Flip. S34 hat Zellen bewusst nicht nachgebaut | durchgefallen | nein; eine Reihenfolge mehrerer Preisstufen beschreibt die Quelle nicht (a) |
| Absorption „Delta oben positiv, Kerze rot“ | S40 ABSTOP (Kerzenfarbe und Delta am Extrem); S20 (Delta kippt in der Kerze); S26 (Live-Delta-Flip); S14 FADE_DELTA/ABS | brutto ohne Richtung | nein |
| Stop-Run unter VAL bzw. über VAH, anschließend Rückkehr in die VA | S40 RECLAIM (Durchbruch ≥ 2 Ticks, binnen 300 s zurück; Levels inkl. Vortages-VAH/-VAL); Inventar L4-M74 und G07 (Sweep-Umkehr) | durchgefallen bzw. verworfen | nein |
| Einstieg nach Rücksetzer und Bestätigung | S25 (Retest); S22/S22B (Einstieg RET nach Ausbruch); S23 (ORB-Retest mit Trailing); S17 | durchgefallen | nein |
| Richtung der ersten 5-min-Kerze nach Kassaeröffnung | S37 (5-min-ORB nach Zarattini/Aziz); S22 | DEV-Gate durchgefallen | nein |
| Ziel ES-POC bzw. feste Ticks; früher Break-even | S34 R2 statt ES-POC; S12 (Scalping 1–5 min); TRAIL1720 (Break-even- und Trailing-Varianten auf S17/S20, beschreibend) | durchgefallen bzw. kein Vorteil | ES-POC als Ziel nur einmal belegt (b) |
| Europa-Vormittag („9 Uhr“, London Open) | S8 S02 (London-Eröffnungsfluss bis 08:30 ET); S8 C10 (03:00-ET-Spannenausbruch ausgeschlossen, ORB-Familie verworfen); S25 Block LONDON (03:00–09:00 ET, feste ET-Uhr) | S02 negativ (−2.433,56 USD, PF 0,82). S25 insgesamt durchgefallen; London-Block nur beschreibend in-sample +316 USD gegen Placebo −386 USD, eine Folgeidee „nur London“ wäre nachträglich gefunden | siehe Abschnitt 6 |

**Antwort auf die Kernfrage:** Neue Information könnte nur in zwei Dingen liegen:
- in einer vorab beobachtbaren Reihenfolge einzelner Preisstufen;
- in einem ES-Ereignis als Ausstieg für die NQ-Position.

Die Texte beschreiben keines von beiden (a: 0 Belege; b: nur ein Bildfall). Alles andere ist eine andere Beschreibung derselben, schon
getesteten Signale.

## 6 London-Fenster

**Uhr, festgelegt vor jeder Auswertung:**
- Grünauer schreibt in Wiener Ortszeit. „9 Uhr“ bzw. „London Open“ ist 09:00 Wien = 08:00 London.
- Großbritannien und die EU stellen am selben Tag um. London ist deshalb immer Wien − 1 h.
- In den Wochen mit versetzter Umstellung (USA früher im Frühjahr, später im Herbst) ist 09:00 Wien = **04:00 ET**, sonst 03:00 ET.
  Das betrifft 4 von 98 Zeitangaben.
- Festgelegt wird die **europäische Ortszeit**. Beide Uhren werden nicht getestet, um die bessere auszuwählen.

**Das Fensterende „04:10 ET“ steht in keinem Text.**
- Übergabe und S40-Protokoll nennen „03:00–04:10 ET“. Laut Projektgedächtnis stammt das aus der Bildauswertung der Beiträge vom
  14./15.12.2026, also aus dem gesperrten FWD-Block. Es ist eine Inferenz.
- Die einzige „4:10“ im Textbestand ist 16:10 Wien (G-0418).
- Die Texte zeigen 09:00–10:00 Wien (03:00–04:00 ET), Einstiege bis etwa 11:00 Wien.

**Belege:**
- London-Kern: 81 Beiträge (2020: 1, 2021: 21, 2022: 31, 2023: 5, 2024: 4, 2025: 8, 2026: 11). Erweitert: 109.
- Daraus 25 eindeutige Situationen.

**Was die Texte im Fenster nennen** (Mehrfachnennung):

| Merkmal | Zählung |
|---|---|
| Level | Tages-Value-Area/POC/VWAP 14, Volumenberg/Kante 9, Value Area der letzten 2 Stunden 8 (alle 2022), Balance-Zone 8, Tages- bzw. Uhrzeit-Hoch/-Tief 6, Single Print 3, abgeschlossene Vorsession (Vortageshoch, POC bzw. Zone der Vorsession) 4, Asia-Stopps 1, erste M5-Kerze nach London Open 1, **Overnight-Range ausdrücklich 0**, nur generisch 26, kein Level 39 |
| Auslöser | Ablehnung 9, Kerzenschluss 8, Absorption 8, Ausbruch 7, Delta 7, Orderbuch/Iceberg/Heatmap 6, Rücksetzer 6, Fehlausbruch/Stopps 3, **kein Auslöser 47** |
| Ziel | Ticks in 21 Beiträgen (NQ meist 60–100+, ES 10–34), Level-Ziel 1, **ES-Ereignis als NQ-Ziel 0** |
| Instrument | ES 35, NQ 15 (davon 7 mit ES-Signal), ES+NQ 2, GC 9, CL 7, HG 2, mehrere 1, unbekannt 10 |

**Drei Abweichungen von S34, getrennt:**

| Stellschraube | S34 (eingefroren) | London laut Quelle | Befund |
|---|---|---|---|
| 1. Level | neues RTH-Hoch seit 09:30 ET über dem RTH-Vortageshoch | um 03:00 ET gibt es noch kein heutiges RTH-Hoch. Genannt werden vor allem laufende Tages-VA/POC/VWAP, Volumenberg, 2-h-VA (nur 2022), Balance-Zone. Abgeschlossene Vorsession nur 4-mal, Overnight-Range 0 | **kein einheitliches Level festgelegt** |
| 2. Abfolge in der Zelle | Stillstand ≤ 60 s (kein Trade über H + 2), Übernahme binnen 180 s (Preis ≤ Hoch − 4, negatives Delta); keine Zellbeobachtung | Absorption 8-mal, Ablehnung 9-mal, Kerzenschluss 8-mal; Reihenfolge mehrerer Zellen 0; 47 ohne Auslöser | **kein messbarer Auslöser festgelegt** |
| 3. Ziel | 2R im MNQ, höchstens 30 min | feste Ticks, Größe schwankt; ES-Ereignis als NQ-Ziel 0 | feste Ticks, aber keine feste Größe |

**Zeitleiste der vor dem Signal bekannten Werte** (Wien, ET für normale Wochen):

| Zeit Wien | ET | Was bekannt ist | S34 | London laut Quelle |
|---|---|---|---|---|
| Vortag 22:00 | 16:00 | Schluss der US-Kassasitzung: RTH-Vortageshoch/-tief und Vortages-VA (VAH/VAL/POC) aus abgeschlossenen Prints | Vortageshoch bekannt | bekannt; als Level 4-mal genannt |
| 00:00–09:00 | 18:00–03:00 | Overnight-Spanne bis jetzt; laufender POC und laufende VA nur aus schon eingegangenen Prints | – | bekannt; Overnight-Range als Level 0-mal genannt |
| **09:00** | **03:00** | Europa-/London-Eröffnung, erste M5-Kerze | inaktiv | Fenster beginnt |
| **09:00–10:00** | **03:00–04:00** | **Erster Abweichungspunkt (Level):** S34 verlangt ein neues Hoch seit 09:30 ET über dem Vortageshoch, das es hier nicht gibt. Die London-Regel bräuchte ein vorab festgelegtes Level, und die Quelle legt keins fest | – | Einstiege laut Text bis etwa 11:00 Wien |
| danach | | zweiter Abweichungspunkt: Auslöser (Absorption, Ablehnung oder Kerzenschluss statt Stillstand und Übernahme); dritter: Ziel (Ticks statt 2R) | | |
| 15:30 | 09:30 | US-Kassaeröffnung | ab 09:35 ET aktiv | – |

**Urteil: nicht spezifiziert.**
- Die Quelle gibt keine vollständige, vorab beobachtbare Entscheidungsregel für das London-Fenster.
- Am nächsten kommen vier Beiträge. Bei ihnen ist das Level vorab bestimmbar, der Auslöser bleibt Ermessen:
  - G-0222: Balance-Zone am Morgen, Fehlausbruch zurück in die Zone, dann bestätigter Gegenausbruch;
  - G-0242: 2-h-VAL, Absorption weit über der durchschnittlichen Limit-Größe, Ziel 2-h-VAH; braucht L2;
  - G-0830: erste M5-Kerze nach London Open als Kanal;
  - G-0630: ES am POC der Vorsession, Ablehnung, NQ short.
- Eine Regel daraus zu formen, hieße, den Auslöser selbst zu erfinden. Das wäre eine Variante von S40 RECLAIM/LEVEL bzw. S25 zu
  einer neuen Uhrzeit, und **eine neue Uhrzeit allein ist kein Mechanismus**.
- Deshalb wurde keine Regel formuliert und kein Lauf gemacht.

## 7 Neuheitsentscheidung (§6, festgelegt vor jedem Marktergebnis)

Für diese Entscheidung wurden keine Marktdaten gelesen.

| Baustein | Entscheidung | Beleg |
|---|---|---|
| Kontext → Ort → Absorption/Aggression, große Footprint-Zellen | 1: schon getestet | S17, S25, S26 (+ S27/S28/S32), S40 ABSTOP |
| Tageskontext, soweit vorab messbar | 1: schon getestet | S16, S30, S40, POI-Nachtrag |
| Stop-Run und Rückkehr in die Value Area | 1: schon getestet | S40 RECLAIM, L4-M74, G07 |
| ES-Signal, NQ-Ausführung | 1: schon getestet | S21, S32, S34, S40, S41 |
| Erste M5-Kerze, Einstieg nach Rücksetzer | 1: schon getestet | S37, S22/S22B, S23, S25 |
| Ausbleibender Fortschritt | 1: als S34 getestet; die Quelle nennt keine Dauer (c) | S34 |
| Reihenfolge mehrerer Preisstufen | entfällt: kein Beleg in der Quelle (a) | – |
| ES-Ereignis als NQ-Ausstieg | entfällt: kein Textbeleg (b) | – |
| Sichtbare Tiefe (Orderbuch, Heatmap, Ø Limit-Größe, Mauer; 23/12) | 2: neu, aber Daten fehlen (Spezifikation unten) | – |
| Iceberg, Absicht großer Teilnehmer, Queue | nicht messbar, auch mit L2 nicht | – |
| London-Fenster | nicht spezifiziert; neue Uhrzeit allein ist kein Mechanismus | Abschnitt 6 |
| Management (früher Break-even, Nachlegen, Tagesverlustgrenze) | kein Einstiegsvorteil. Break-even-Varianten waren in TRAIL1720 beschreibend ohne Vorteil. Nachlegen und Tagesgrenze verändern nur die Verteilung eines Einstiegs ohne Vorteil | TRAIL1720 |

**Ergebnis: Fall 3 tritt nicht ein. Keine neue Studie, kein Lauf, kein neuer Registereintrag.**

## 8 Was mit L2 messbar wäre (Spezifikation für später)

- **Messgröße für „absorbierte Menge weit über der durchschnittlichen Limit-Größe“** (G-0242, G-0252, G-0258, G-0279):
  - An der Preisstufe p im Zeitraum [t0, t1] wird verglichen: aggressiv gehandeltes Volumen bei p gegen die bei t0 sichtbar
    angezeigte Menge bei p.
  - **Nachfüllquote** = gehandelt bei p / größte sichtbare Menge bei p vor t0.
  - Die **Ø Limit-Größe** ist die mittlere sichtbare Menge je Stufe im Buch der letzten N Minuten.
  - Iceberg-Absicht bleibt auch so nur ein Verdacht.
- **Daten:**
  - aggregierte Tiefe je Preis über die Zeit (mindestens 10 Stufen), zeitlich mit den Trades abgeglichen;
  - im Format `fob-depth-1`: Snapshots plus jede Änderung.
- **Verfügbarkeit:**
  - Historisch gibt es nichts für DEV.
  - Möglich ist nur ATAS Market Replay im Modus „Ticks und Orderbuch“ mit dem gebauten, nicht installierten Recorder.
  - Die erreichbaren Tage liegen vermutlich in CMP/FWD und bräuchten eine eigene Registeraufteilung.
  - Siehe `DOM_HISTORIE_MACHBARKEIT.md`.
- **Nicht beobachtbar, auch mit L2 nicht:**
  - Stornierungsabsicht, Iceberg-Absicht und die eigene Position in der Warteschlange.
  - Für die Warteschlange bräuchte es Market-by-Order-Daten und echte Füllungen.
