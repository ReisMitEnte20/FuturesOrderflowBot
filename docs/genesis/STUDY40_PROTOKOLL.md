# Studie 40 – Kontext-Modell: Orderflow- und POI-Ereignisse auf NQ und ES im Tageskontext (genau eine Hypothese)

Version STUDY40-v1. Vor dem ersten Lauf mit Renditen eingefroren, zusammen mit `research/genesis-engine/study40.py`, `test_study40.py` und `gbm40.py` (Gradient Boosting in numpy, kein Fremdpaket). Kosten und Statistik kommen aus der eingefrorenen Studie 35, das 1-s-Raster und die sieben Orderflow-Familien aus der eingefrorenen Studie 38 (nur Import).

## Anlass

- **Auftrag des Nutzers (26.12.2026):** alle Indikatoren und das Orderflow-Wissen zusammennehmen und im Kontext handeln. Beispiel: „Ist die POI-Zone wirklich gültig, wenn wir heute bärisch sind?" Orderflow-Signale sind nicht gleichwertig; ihr Wert hängt vom Kontext ab.
- **Studie 38:** Einzelne Orderflow-Signale bringen 0,6–3 Ticks vor Kosten, die Kosten liegen bei 4 Ticks (MNQ) und 2,8 Ticks (MES). Ein Vorteil kann nur aus der **Kombination** von Signal und Kontext entstehen, nicht aus einem Signal allein.
- **Daher ein Modell statt Regeln:** Ein vorab festgelegtes Gradient-Boosting-Modell lernt aus Ereignis plus Kontext, wie weit sich der Preis in Ereignisrichtung bewegt. Es wird nur gehandelt, wenn die vorhergesagte Bewegung die Kosten übersteigt. Es gibt keine Suche nach Modellparametern.
- **Ergänzungen aus einem Recherche-Prompt des Nutzers (übernommen, wo neu):** Zufalls-Benchmark, doppelte Kosten, Volumenprofil des Vortags, gescheiterte Auktion, VWAP-2σ-Ausdehnung, Volumen relativ zur Tageszeit, Relativstärke NQ/ES, Diagnose nach Vorhersage-Dezilen.
- **Ergänzung aus der Grünauer-Recherche (öffentliche Quellen):** Absorption am Kerzenextrem („Delta oben in der Kerze positiv, Kerze schließt rot"), ES als Signal- und NQ als Ausführungsmarkt. Belege schwach; hier nur als Ereignisfamilie und Merkmal.

## Abgrenzung

- **Eine Hypothese:** das Modell mit festen Ereignissen, Merkmalen, Parametern und Handelsregel. Vorab festgelegte Alternativen sind nur die drei Haltedauern (5, 15, 30 min); gewählt wird nach der Regel unten.
- **Entwicklung:** nur DEV (01.01.2021–30.06.2024), Walk-forward.
- **VAL** (01.07.2024–31.12.2024): vom Nutzer am 26.12.2026 freigegeben („val öffnen"). Genutzt wird VAL einmal und nur, wenn das Walk-forward-Gate bestanden ist (`validation`).
- FINAL, CMP und FWD bleiben zu. Y2019/Y2020 werden nicht benutzt. Keine Orders, keine Broker-Anbindung.

## Daten und Raster

- MNQ auf NQ-Preisen, MES auf ES-Preisen, Tick-DB mit echten Aggressor-Kennungen (ATAS). Nur Tage, an denen beide vorliegen.
- 1-s-Raster ab 09:30 ET (Studie 38). Entscheidungen 09:35 bis 15:30 ET, höchstens 60 s vor der Glattstellzeit.
- **Vorlauf:** 20 Handelstage je Instrument (Schwellen, ATR20, Tageszeit-Volumen). VAL nutzt als Vorlauf die letzten 20 gemeinsamen DEV-Tage.

## Ereignisse (je Instrument)

- **Sieben Orderflow-Familien aus Studie 38:** BURST, ABSORB, DIVERGE, SMT, LAG, IBX, VWAPX (dort definiert, unverändert).
- **LEVEL – Berührung eines POI nach Annäherung.**
  - POI sind: Vortageshoch/-tief/-schluss, Overnight-Hoch/-tief, Eröffnung, IB-Hoch/-tief (erst ab 10:00), VWAP, Vortages-POC/-VAH/-VAL und Overnight-POC.
  - Vortageswerte gelten nur, wenn der Vortag der vorherige Handelstag im selben Kontrakt ist (kein Rollwechsel).
  - Bedingung: Der Preis war in den letzten 300 s mindestens max(4 Ticks, 0,05 × ATR20) auf einer Seite und erreicht dann das Level.
  - Richtung = Annäherungsrichtung. Je Level höchstens ein Ereignis alle 300 s.
- **Volumenprofil:** Tickauflösung, Trades von 09:30 bis 16:00 ET. Value Area = 70 % des Volumens, vom POC aus tickweise zur volumenstärkeren Nachbarseite erweitert. Overnight-POC aus den Trades der Nacht bis 09:30.
- **RECLAIM – gescheiterte Auktion an einem statischen Level.**
  - Ablauf: Annäherung wie bei LEVEL, dann Durchbruch um 2 Ticks bis max(2 Ticks, 0,1 × ATR20), dann binnen 300 s Rückeroberung um mindestens 1 Tick.
  - Das Ereignis liegt in der Sekunde der Rückeroberung. Richtung = Richtung der Rückeroberung.
  - IB-Level nur mit Durchbruch nach 10:00.
- **VWEXT:** ab 10:00 erstes erneutes Erreichen von |Preis − VWAP| ≥ 2 σ. σ ist die volumengewichtete Streuung um den VWAP seit 09:30. Richtung = Ausdehnung. Je Seite höchstens ein Ereignis alle 300 s.
- **ABSTOP – Absorption am Kerzenextrem**, zum Schluss einer 1-min-Kerze.
  - **Short-Signal (−1):** Die Kerze markiert ein 30-min-Hoch, das Aggressor-Delta der Trades an den obersten zwei Ticks ist > 0 (Käufer oben), und die Kerze schließt rot.
  - **Long-Signal (+1):** spiegelbildlich (30-min-Tief, Delta der untersten zwei Ticks < 0, grün).

## Merkmale (76, kausal)

Alle Merkmale nutzen nur Trades bis zur Entscheidungssekunde. Gerichtete Größen werden mit der Ereignisrichtung multipliziert, Preisabstände in ATR20 gemessen. Fehlende Information wird auf 0 gesetzt.

- **Ereignis:** Familie (11), Level-Typ (13), Instrument, Richtung.
- **Zeit:** Uhrzeit, Wochentag.
- **Tagesrichtung:**
  - Preis gegen Eröffnung, VWAP und Vortagesschluss
  - Momentum 5, 30 und 60 min
  - kumuliertes Delta
  - Gap
  - Eröffnung gegen die Vortages-Value-Area
  - IB-Richtung und IB-Effizienz (ab 10:00)
- **Partnermarkt (NQ↔ES):**
  - Lage zu Eröffnung und VWAP
  - Momentum 30 min
  - kumuliertes Delta
  - Übereinstimmung der VWAP-Seite
  - Relativstärke (eigene minus Partner-Abweichung von der Eröffnung; Momentum-Differenz)
- **Orderflow jetzt:**
  - Delta 30/60 s, Preisänderung 60 s
  - Volumen 60 s gegen die Schwelle, gegen den Tageszeit-Median der letzten 20 Tage und gegen das eigene 10-min-Hoch (Erschöpfung)
  - VWAP-Abstand in σ
- **Letzte geschlossene 1-min-Kerze:** Delta an den obersten und untersten zwei Ticks, Kerzenkörper; die beiden Deltas auch für den Partnermarkt.
- **Lage:** Position in der Tagesspanne, Tagesspanne/ATR20, ATR20/Preis, Abstand zum nächsten Level voraus und dahinter (gedeckelt bei 5 ATR20).
- **Abfolge:**
  - wievieltes Ereignis dieser Familie und dieses Levels heute (gedeckelt bei 10)
  - je Familie die Summe gleichgerichteter (+1) und gegengerichteter (−1) Ereignisse desselben Instruments in den letzten 180 s (Confluence)

## Modell (vorab fest, keine Parametersuche)

- **Ziel:** Bewegung in Ereignisrichtung von Einstieg bis Ausstieg, in ATR20. Im Training winsorisiert auf das 1.- bis 99.-Perzentil des Trainingsteils.
- **gbm40:** 200 Bäume, Lernrate 0,05, Tiefe 3, mindestens 400 Zeilen je Blatt, 32 Quantil-Bins, L2 = 1.
- **Walk-forward (expandierend):** Testhalbjahre 2022H1, 2022H2, 2023H1, 2023H2, 2024H1. Trainiert wird jeweils auf allen DEV-Tagen ab 01.01.2021 vor dem Halbjahr. Die Ziele enden am selben Tag, daher gibt es keine Überlappung zwischen Training und Test.
- Ein Modell für alle Familien und beide Instrumente.

## Handel

- **Einstieg:** Vorhersage × ATR20 > Kosten → mit der Ereignisrichtung. Vorhersage × ATR20 < −Kosten → dagegen. Sonst kein Trade.
- **Kosten** in Ticks = 2 × 1 Tick Slippage + 2 × 0,50 USD / Tickwert, also MNQ 4 und MES 2,8.
  - Tickwerte aus `config/instruments`.
  - 0,50 USD je Seite laut Lucid, wie vom Nutzer am 26.12.2026 bestätigt.
- **Ablauf:**
  - Je Instrument höchstens eine Position.
  - Ereignisse in Zeitfolge; ist die Position besetzt, wird das Ereignis übersprungen.
  - Einstieg: erster Trade ab Ereignissekunde + 100 ms.
  - Ausstieg: erster Trade ab Einstieg + Haltedauer + 100 ms, spätestens zur Glattstellzeit. Kein Stop.
- **Tages-Netto-USD** = Summe über beide Instrumente (1 MNQ + 1 MES). Tages-t = Mittel / (Standardabweichung / √Tage).

## Gate je Haltedauer (Walk-forward, alle Kriterien müssen gelten)

1. Mindestens 150 Trades.
2. Tages-t ≥ 2,0.
3. Netto-USD > 0 auf MNQ **und** auf MES.
4. Mindestens 4 von 5 Testhalbjahren netto positiv.
5. **Doppelte Kosten:** Dieselben Trades sind mit 2 Ticks Slippage je Seite und 1,00 USD je Seite netto positiv.
6. **Zufalls-Benchmark geschlagen (p ≤ 0,05):**
   - Konstruktion: Je Modell-Trade wird ein zufälliges Ereignis desselben Instruments und Halbjahres gezogen, mit gleicher Seite, Dauer und Kosten; 1000 Wiederholungen, Startwert 40.
   - p = Anteil der Wiederholungen mit einem Mittel je Trade mindestens so hoch wie das des Modells.
   - Damit gilt ein reiner Long- oder Short-Überhang im Trendmarkt nicht als Vorteil.

**Auswahl:** die Haltedauer mit bestandenem Gate und dem höchsten Tages-t (Gleichstand: kürzere Dauer). Besteht keine, endet die Studie ohne VAL. Alle drei Dauern kommen ins Register (`development`).

**Nur beschreibend (kein Gate):**

- Lineares Vergleichsmodell (Ridge, λ = 0,01 · n), ebenfalls im Register als `benchmarkOnly`.
- Netto je Dezil der Vorhersage (bei echtem Können steigend).
- Merkmalswichtigkeit je Halbjahr (Stabilität).
- 90-%-Bootstrap-Intervall des Tagesmittels.
- Aufteilung Long/Short, CONT/REV und hohe/niedrige Volatilität.

## VAL (einmal, nur nach bestandenem Gate)

- Das Modell wird auf allen DEV-Tagen trainiert und sagt VAL voraus; Handel und Kosten wie oben, Haltedauer wie ausgewählt.
- **Bestanden, wenn alle gelten:**
  - Tagesmittel > 0
  - Tages-t ≥ 1,65
  - Netto-USD > 0 auf MNQ und MES
  - Netto > 0 mit doppelten Kosten
- Benchmark, Dezile und Aufteilungen sind hier nur beschreibend.
- Das Ergebnis kommt ins Register (`validation`). Ein zweiter VAL-Lauf ist gesperrt (fail closed).
- **Danach:** Nur bei bestandenem VAL wird ein Antrag an den Nutzer gestellt (Paper/Forward). FINAL bleibt zu, bis der Nutzer entscheidet.

## Machbarkeitszählung vor dem Einfrieren (nur Zahlen, keine Renditen)

DEV, 12 Handelstage im Februar 2021 nach 20 Tagen Vorlauf:

- **Umfang:** im Mittel 138 Ereignisse je Tag und Instrument; Laufzeit 0,57 s je Tag. Der volle DEV-Lauf dauert in 4 Teilen etwa 3 min je Teil.
- **MNQ:**
  - LEVEL 472, RECLAIM 321, ABSTOP 200, BURST 182, LAG 121, VWAPX 106, VWEXT 93
  - ABSORB 68, SMT 46, IBX 16, DIVERGE 7
- **ES:**
  - LEVEL 422, LAG 242, ABSTOP 212, RECLAIM 208, ABSORB 199, BURST 121
  - VWAPX 93, VWEXT 79, SMT 56, IBX 14, DIVERGE 26
- Die Merkmale liegen in plausiblen Bereichen, Vortagsprofile sind geordnet (VAL ≤ POC ≤ VAH).

## Grenzen

- **Mehrfachtests:** drei Haltedauern und ein beschreibendes Vergleichsmodell. Das Gate ist streng (t ≥ 2,0, Halbjahre, beide Instrumente, doppelte Kosten, Benchmark), und VAL bleibt als unabhängige Prüfung.
- **Kein Stop:** nur Zeitausstieg. Für ein Prop-Konto wären Stop und Tagesverlustgrenze zusätzlich zu prüfen.
- **Kosten:** 1 Tick Slippage je Seite ist eine Annahme. Doppelte Kosten sind daher Teil des Gates.
- **Grünauer:** Seine Regeln für den Tageskontext sind nicht öffentlich. ABSTOP bildet nur seine eine konkrete Absorptionsdefinition nach. Sein London-Fenster (03:00–04:10 ET) liegt außerhalb des RTH-Rasters und ist nicht Teil dieser Studie.
- **Kein Orderbuch:** Bid/Ask-Tiefe fehlt in der Tick-DB. OFI und Microprice sind nicht baubar; nichts davon wird erfunden.
