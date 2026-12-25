# Studie 25 — Strenge Multi-Chart-Abfolge: Retest → Absorption in der Zone → Aggression (4RxV + 1 min + 5 min + HVN-Perioden)

Vorab registriert. Eingefroren vor dem ersten Lauf (`STUDY25_PROTOKOLL.lock.json` mit Protokoll, Runner und Tests). Änderungen nur als
neue Version.

## Einordnung

- **Anlass:** Der Nutzer hat im GIF zu Studie 23 (2021-01-12) gezeigt, dass am POI-Retest **keine** Absorption stattfand. Ursache im
  Code: `study23.ret2_entry` hat nur Gegen-Aggressor-Volumen in der Zone aufsummiert; das ist keine Absorption. Heavy Absorption war
  im GIF nur eingezeichnet, nie Bedingung.
- **Forderungen des Nutzers (2026-12-25), hier umgesetzt:**
  1. strenge Abfolge im Kontext: erst Retest der POI-Zone, **dann** Absorption genau an dieser Zone, **dann** Aggression mit Delta;
  2. Min- und Max-Delta je Kerze wie in ATAS;
  3. Trailing an der nächsten gebrochenen Struktur oder an der nächsten Orderflow-Zone;
  4. 24-Stunden-Bot gegen nur relevante Sessions;
  5. Volumen und Delta beim Ausbruch hoch, Absorption davor;
  6. mehrere Chartansichten gleichzeitig (4RxV + 1 min + 5 min usw.).
- **Abgrenzung zu Studie 17** (POI + Heavy Absorption auf Range-Kerze + Aggressionskerze; OOS −880 $, PF 0,73): Dort feste Range-Kerzen
  (12/20/32 Ticks), keine Pflicht-Reihenfolge Retest → Absorption in **derselben** Zone → Aggression, kein Bruch der Absorptionskerze,
  keine Delta-Erholung, kein Trailing an Struktur/Orderflow, nur NY. Hier: echte 4RxV-Kerzen wie im Nutzer-Chart.
- **Klasse A** (Nutzer-These, nicht aus DEV abgeleitet). DEV ist durch 24 Studien verbraucht; ein Bestehen wäre ein schwacher Kandidat.

## Daten

- MNQ, kontinuierliche Tick-DB, nur Tage mit geprüftem Manifest (`xmarket.good_days`). Genutzt: Zeit, Preis, Menge, Aggressorseite.
- DEV 2021-01-01..2024-06-30. Robustheit 2019-05-06..2019-12-31 (robustness) und 2020 (stress).
- Vorlauf je Teilstück: 21 Handelstage (Vortagesprofil, Bubble-Historie, Heavy-Absorption-Übertrag), keine Trades.
- Keine reservierten Daten (VAL 2H2024, FINAL 2025, CMP 2026, FWD). Speicherregel: nur Tagesdateien über den Resource-Guard.

## Chartansichten (alle aus demselben Tickstrom, kausal)

- **4RxV** (Einstiegschart): `rangexv.build_session(..., scale=4)` über die ganze Tagesdatei (Session-Reset 18:00 ET). Preise auf
  1-Punkt-Raster (4 Ticks), R = 16 Ticks. Kerzenschluss ist erst mit dem brechenden Trade bekannt (= erster Trade der Folgekerze);
  die letzte Kerze der Session wird nie für Entscheidungen genutzt.
  - je Kerze: Volumen, Delta (Käufer − Verkäufer), **Min-/Max-Delta** = Minimum/Maximum des laufenden Kerzendeltas nach jedem Trade der
    Kerze, Footprint-Zellen (Preis 1-Punkt-Raster × Seite), rohes Tief/Hoch der eigenen Trades.
- **1 min:** Bubbles = aufeinanderfolgende Trades mit gleichem Zeitstempel und gleicher Seite = eine Marktorder (`study14.bubbles`).
- **5 min:** SuperTrend (ATR 14 nach Wilder, Faktor 1,7) auf 5-Minuten-Kerzen ab 18:00 ET; Richtung der letzten abgeschlossenen Kerze.
- **HVN-Perioden 15/30/60 min:** Profile auf dem Tickraster, Perioden an vollen UTC-Minuten, Zonen mit `study14.hvn_zones` (Schwelle
  70 %, Abfall 80 %, Mindestbreite 5, Lücke 3), scharf ab Periodenende + 5 min, gültig bis Sessionende.

## POI-Zonen (Intervalle in Ticks)

- **Vortag (PD):** RTH 09:30–16:00 des vorherigen Handelstags: Hoch, Tief, Schluss, VAH, VAL (70 %, `profile1d.value_area`); kein POC
  (Nutzer: „VPOC avoiden wir"). Zone = Level ± 4 Ticks, gültig ab 18:00. Nur wenn der Vortag laut Kalender der vorherige Handelstag
  ist und laut `rollguard.same_contract` im selben Kontrakt liegt; sonst keine PD-Zonen (fail closed).
- **Overnight (ON):** Hoch/Tief 18:00–09:30 ET; Zone ± 4 Ticks, gültig ab 09:30 (nur NY).
- **HVN m15/m30/h1:** wie oben; Zone = [unten, oben] der HVN-Zone.
- **Placebo (nur Kontrolle):** jede echte Zone um +48 und −48 Ticks verschoben, gleiche Zeiten. Placebo-Ereignisse, die mit einem echten
  Ereignis zusammenfallen, werden verworfen.

## Strenge Abfolge (Long; Short gespiegelt)

1. **Retest von außen:** Nach Gültigkeitsbeginn gilt die Zone als „von oben angelaufen", sobald eine 4RxV-Kerze ganz mindestens 8 Ticks
   über der Oberkante liegt (Tief > oben + 8). Retest = erste spätere Kerze j mit Tief ≤ oben. HVN-Zonen: nur ein Retest. Level-Zonen:
   danach erst wieder scharf, wenn eine Kerze ganz ≥ 40 Ticks entfernt liegt. Nur Kerzen, deren erster Trade nach Gültigkeitsbeginn liegt.
2. **Heavy Absorption genau in der Zone:** erste abgeschlossene Kerze a ∈ {j, j+1, j+2} mit
   - einer Bid-Zelle (Verkäufer-Aggression) im unteren Docht (Preis < min(Open, Close)) mit Volumen ≥ max(Schwelle_a, 100);
     Schwelle_a = Mittelwert + 3,0 · σ (Grundgesamtheit) aller Footprint-Zellen der letzten 100 4RxV-Kerzen inklusive a (Übertrag vom
     vorherigen Handelstag; < 2 Zellen → unendlich), wie der Heavy-Absorption-Indikator;
   - Zellpreis in [unten − 4, oben + 4];
   - **Delta-Erholung:** Min-Delta_a < 0 und Delta_a − Min-Delta_a ≥ 0,5 · |Min-Delta_a|;
   - Schluss_a ≥ unten − 4 (Zone hält zum Schluss).
3. **Aggression:** erste Kerze g ∈ {a+1, a+2, a+3} mit Schluss_g > Hoch_a (Bruch der Absorptionskerze) **und** Delta_g ≥ 80-%-Quantil
   von |Delta| der 100 vorherigen 4RxV-Kerzen (mindestens 20 Kerzen Historie, sonst kein Ereignis). Bricht vorher eine Kerze in
   (a, g] das Tief_a um ≥ 4 Ticks, ist das Setup ungültig.
4. **Entscheidung:** brechender Trade k von g (erster Trade von g+1). Dieser muss im Einstiegsfenster eines Blocks liegen.

Fallen mehrere Zonen auf dieselbe Entscheidung (gleiche g und Seite), zählt sie einmal (Zonenarten als Bits). Retest-Kerze,
Absorptionskerze (und damit der Stop) kommen dann von der Zone mit der höchsten Priorität: PD > ON > H60 > H30 > H15 (bei gleicher
Art die zuerst gefundene).

## Sessions (ET)

- **ASIA:** Einstieg 19:00–02:30, flat 02:55. **LONDON:** Einstieg 03:00–09:00, flat 09:25.
- **NY:** Einstieg 09:35 bis flat − 25 min, flat = min(15:55, Sessionende − 5 min).
- Session-Sätze (Variante): **ALL** = ASIA + LONDON + NY (24-Stunden-Bot), **NY**, **LN** = LONDON + NY.

## Ausführung (Positionsmanager v2)

- Markt: Fill = erster Trade mit Zeit ≥ t_k + 100 ms und Index > k, 1 Tick Slippage.
- **Stop:** rohes Tief der Absorptionskerze − 1 Tick. Abstand am Entscheidungspreis d = Preis_k − Stop; d < 8 oder d > 160 Ticks → keine
  Order (der Fill-Preis ist beim Absenden unbekannt). Begründung der Spanne: Bei RangeXV schließt eine Umkehrkerze erst über der
  vorherigen Eröffnung + R, und die Aggressionskerze muss darüber hinaus über dem Hoch der Absorptionskerze schließen; der Einstieg liegt
  daher weit über dem Absorptionstief. Abstandsprobe vor dem Einfrieren (nur Anzahlen, siehe unten): Minimum 71, Median 92, 97 % ≤ 160
  Ticks. Die Grenze 160 (40 Punkte, rund 80 $ je MNQ) schließt nur Extremfälle aus; die Untergrenze 8 bindet praktisch nie.
- **v2-Regeln** (Kopie von `study23.manage` mit drei Änderungen):
  1. Fill schon jenseits des Stops → sofortiger Ausstieg am Fill-Trade nach Stopregel (Verlust), nicht verwerfen;
  2. Stop sweep-bewusst: auslösender Trade j; Fill = schlechtester Preis aus Stop und allen Trades mit demselben Zeitstempel ab j, dann
     1 Tick Slippage;
  3. keine Gutschrift (S1 ist primär).
- Ziel: ≥ 1 Tick durch, Fill zum Ziel. Flat: erster Trade ≥ Flat-Zeit, Trade − 1 Tick. Stop-Änderungen wirken ab dem ersten Trade
  ≥ Anforderung + 100 ms.
- **Break-even** bei MFE ≥ 1 R auf Fill ± (ceil(2 · Gebühr / Tickwert) + 1) für alle Ausstiege.
- **Ausstiege** (je eigene Variante):
  - **X1 Struktur:** nach dem Break-even Trailing an gebrochener Struktur der 4RxV-Kerzen. Bestätigtes Swing-Tief = Kerze m mit
    Tief_m < Tief_{m−1} und < Tief_{m+1}, bekannt mit dem Schluss von m+1 (Swing-Hoch gespiegelt). Schließt eine Kerze über dem
    letzten bestätigten Swing-Hoch, geht der Stop auf letztes bestätigtes Swing-Tief − 1 Tick (Anforderung = brechender Trade).
  - **X2 Orderflow-Zone:** nach dem Break-even Stop auf (a) Tief − 1 Tick jeder neuen 4RxV-Kerze mit Heavy-Absorption-Bid-Zelle im unteren
    Docht, (b) Unterkante − 1 Tick jeder neu scharfen HVN-m15-Zone, die ganz unter dem letzten Preis liegt.
  - **X3 Referenz:** Ziel 2 R.
  - Nur Verbesserungen; flat zum Blockende.
- 1 MNQ. Je Variante keine Überschneidung (nächster Trade erst ab Ausstieg des vorherigen), höchstens 5 Trades je Tag.
- **Kosten:** Tickwert/Gebühr aus der Konfiguration (`batch1m._cost()`), netto S1. Gebühren-Empfindlichkeit 0,50 und 0,87 $/Seite.
- **Kontrolle:** Gegenrichtung, gleicher Stopabstand ab Fill, gleicher Ausstieg (Trailing der Gegenseite).

## Merkmale (Filter, kausal zum Entscheidungszeitpunkt)

- **st5:** 5-min-SuperTrend in Trade-Richtung (Aufwärmphase → falsch).
- **dayt:** Seite · (letzter Preis − Eröffnung 18:00) > 0 (Tagestrend, nicht 30 min).
- **vol:** Volumen_g ≥ 80-%-Quantil des Volumens der 100 vorherigen 4RxV-Kerzen.
- **bub:** Bubble in Trade-Richtung in Kerze g mit Größe ≥ Schwelle des Blocks. Schwelle = Median der täglichen 99,9-%-Quantile der
  Bubble-Größen desselben Blocks (ASIA 18:00–03:00, LONDON 03:00–09:30, NY 09:30–16:00) der 20 vorherigen Handelstage; ein Tag zählt
  nur mit ≥ 1000 Bubbles im Block; mindestens 10 Tage, sonst falsch.
- **d300:** |Delta_g| ≥ 300 in Richtung (Delta-Filter 300 aus dem Nutzer-Chart).

## Varianten

- Ausstieg {X1, X2, X3} × Session-Satz {ALL, NY, LN} = 9.
- Filter: keiner, ein Merkmal oder zwei Merkmale, **nur positiv** = 16.
- **144 Varianten je Fold.** Grundeinstellung (beschreibend): X1 | ALL | ohne Filter.

## Auswertung und Gate

- **DEV-Walk-Forward:** Folds 2021→2022, 2021–22→2023, 2021–23→2024H1.
  - Zulässig im Training: ≥ 50 Trades je Trainingsjahr, PF(S1) ≥ 1,10, Netto > 0.
  - Auswahl: höchstes t der Tagessummen.
- **Gate DEV:**
  - Trades ≥ 100;
  - PF(S1) ≥ 1,15;
  - Netto bei 0,87 $/Seite > 0;
  - jedes OOS-Jahr > 0;
  - Bootstrap p < 0,05;
  - Zufallsregel p < 0,10;
  - Zufallsrichtung p < 0,10.
- **Robustheit 2019/2020:** Regel aus Fold 3 unverändert. Gate:
  - Netto S1 > 0;
  - Netto bei 0,87 $/Seite > 0;
  - PF ≥ 1,10;
  - Trades ≥ 40.
- **Bestanden heißt:** DEV-Gate **und** Robustheits-Gate. Erst dann käme ein eigenes Protokoll für VAL 2H2024, nur mit Freigabe.
- **Beschreibend:**
  - Placebo-Zonen mit denselben gewählten Regeln je Fold;
  - 24 h gegen NY gegen LN;
  - Zonenarten;
  - Gebühren 0,39/0,50/0,87;
  - alle 9 Kombinationen ohne Filter auf DEV und 2019/2020.

## Teststärke

- Laut Probe (nur Anzahlen) rund 0,5 echte Abfolgen je Tag, also etwa 130 je Jahr ohne Filter. Ein-Merkmal-Filter liegen bei grob
  50–90 je Jahr, Zwei-Merkmal-Filter meist unter der Zulässigkeitsgrenze von 50 Trades je Trainingsjahr (fallen dann aus der Auswahl).
- Bei rund 0,5 Trades je Tag ergibt selbst ein echter Effekt mit Jahres-Sharpe 1 kein p < 0,05. Ein Bestehen hieße einen deutlich
  stärkeren Effekt. Die strenge Abfolge ist so gewollt (Nutzer: „viel strenger sein mit den Setups"); geringe Teststärke ist die Folge.
- Das Gate „Zufallsregel p < 0,10" zählt Gleichstand gegen die Auswahl: Gibt es je Fold nur wenige zulässige Regeln, kann es selbst bei
  echtem Effekt nicht bestehen (fail closed, wie in den Studien 23/24).

## Grenzen

- Diskretion des Nutzers (welche Absorption er nimmt, ES/Market Pressure) ist nicht abbildbar.
- Kein Orderbuch (DOM/MBO): Absorption nur aus Trades (Aggressorseite), kein Iceberg-Nachweis.
- Heavy-Absorption-Parameter (k = 3, L = 100, Minimum 100) wie im Indikator der früheren Studien; die genauen Nutzer-Einstellungen
  sind nicht bekannt.
- Heavy-Absorption-Übertrag: Ein Teilstück startet mit dem Übertrag aus dem letzten Vorlauftag allein; hatte dieser weniger als 100
  4RxV-Kerzen (verkürzter Tag), weicht die Schwelle der ersten Kerzen minimal von einem durchgehenden Lauf ab (deterministisch).
- Keine Orders, kein Scharfschalten.

## Prüfungen vor dem Einfrieren

- **Unit-Tests** `test_study25.py` (27, nur synthetische Daten), alle grün:
  - 4RxV-Kerzen gegen unabhängige Nachrechnung (Delta, Min-/Max-Delta, Volumen, rohe Extreme, Footprint-Zellen, Heavy-Absorption-Schwelle
    mit Übertrag vom Vortag, Docht-Regel, 80-%-Quantile); brechender Trade = erster Trade der Folgekerze;
  - Retest von außen, Re-Arm erst nach ≥ 40 Ticks, HVN-Zonen einmalig, Zonenpriorität und Zonen-Bits;
  - synthetischer Tag mit genau einer Long-Abfolge: Entscheidung am brechenden Trade, Fill erster Trade ≥ +100 ms, Stop = rohes Tief
    der Absorptionskerze − 1, X1/X2/X3 und Kontrolle nachgerechnet;
  - Strenge (je ein Negativfall): keine Delta-Erholung, Aggressions-Delta unter dem Quantil, Absorptionstief gebrochen, Absorption außerhalb
    der retesteten Zone, Retest nicht von außen, außerhalb der Einstiegsfenster, Stopabstand, ohne Vortag keine PD-Zone;
  - Positionsmanager v2 identisch mit `study23.manage` bei eindeutigen Zeitstempeln (400 Zufallsfälle), Sweep-Stop, Fill jenseits des Stops;
  - Trailing X1/X2, SuperTrend gegen eine unabhängige Pine-Referenz (kausal), Bubble-Schwellen, Fenster (auch verkürzter Tag 2023-11-24),
    Vortag nur bei Kalender + gleichem Kontrakt, Auswahl ohne Überschneidung mit höchstens 5 je Tag;
  - synthetischer Report: ein eingepflanztes Merkmal wird in allen drei Folds gewählt, reines Rauschen fällt durch.
- **Änderungen nach den Tests, vor dem Einfrieren** (keine Ergebnisse gesehen): SuperTrend an der ersten gültigen Kerze exakt wie Pine;
  Zähler für Placebo-Ablehnungen getrennt; Stop-Obergrenze 100 → 160 Ticks (Abstandsprobe unten).
- **Probelauf** (nur Anzahlen, `study25.py probe`, 2021-01-04..2021-02-05, Obergrenze noch 100): 25 Tage, 1,3 s je Tag ohne Trades;
  10 echte Abfolgen (0,4 je Tag; ASIA 2, LONDON 1, NY 7; Zonen PD 2, ON 1, H60 2, H30 3, H15 2), 9 Placebo; abgelehnt außerhalb der Fenster 7
  und wegen Stopabstand 9 (beide Zähler damals echt + Placebo gemischt).
- **Abstandsprobe** (nur Anzahlen, ohne Abstandsgrenze, 2021-01-04..2021-03-31): 35 echte Abfolgen im Fenster (0,56 je Tag); d in Ticks:
  Minimum 71, 25 % 89, Median 92, 75 % 97, 90 % 112, 95 % 120, Maximum 197; Anteil ≤ 100: 83 %, ≤ 160: 97 %. Abstand Absorption → Aggression
  (g − a): 1 Kerze 15-mal, 2 Kerzen 8-mal, 3 Kerzen 12-mal.
- Vor dem Einfrieren wurde **kein** Netto-, Gewinn- oder PF-Wert berechnet oder angesehen.
