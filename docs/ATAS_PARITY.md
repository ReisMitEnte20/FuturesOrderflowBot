# ATAS-Parität: Sieht die Strategie dasselbe wie ATAS? (Stand 27.11.2026)

**Frage:** Wenn das ATAS-Replay an einem beliebigen Tick pausiert, sieht dann die Strategie im eigenen Backtesting auf MNQ 1m, 5m und
4RxV gleichzeitig dieselben Werte, Preislevel, Zonen und Signale?

**Erster echter Abgleich (27.11.2026):**
- **Ablauf:** ATAS-Market-Replay vom 22.11. 23:00 UTC bis 23.11. 01:45:39 UTC (Pause), Bridge 4 in MNQ 1m, 5m und 4RXV, Mitschnitt
  `artifacts/atas-capture/20261127-102433`, Bericht `20261127-102433-105230`.
- **Bestätigt (1m und 5m):** Bars, Delta/Volumen, Footprint, gelbe Zelle, CVD, sichtbarer 5m-VWAP sowie 8 von 8 sichtbaren
  Heavy-Absorption-Markern (1m).
- **Abweichend:** 1m Min.Delta (3 von 165 Bars, ±1), 4RxV-Barbau, Wochenprofil (Profil kommt vom ATAS-Server).
- **Replay-Eigenheit:** Die Replay-Preise sind je Chart erzeugt; 5m sah einen anderen Preisverlauf als 1m und 4RXV.
- **Details:** im Abschnitt „Ergebnis Replay-Abgleich“ am Ende.

## 4RxV (Range XV, Period 4): Regel je Scale – gegen native ATAS-Bars geprüft (27.11.2026)

**Regel (belegt, im Bot `RangeXvBarBuilder`, für Replay und Strategie derselbe Code):**
1. **Preisgruppierung:** Rohpreis auf das Raster abgerundet; Raster = Instrument-Tick × Scale (MNQ: Scale 1 = 0,25, 2 = 0,50, 4 = 1,00).
   ATAS-Workspace: `ChartScale` + `ScaleByLowerValue: true`. Der Indikator sieht schon gruppierte Preise (`tickSize` im Bridge-Hello = 0,25 × Scale).
   Belegt: in jedem Mitschnitt 100 % der Trades (z. B. 111 432/111 432 live, 69 799/69 799 Replay).
2. **Grenzen:** R = Period × Raster. Nach einer Aufwärtskerze: oben = Open + R, unten = **Open der Vorkerze** − R (abwärts gespiegelt).
   Fortsetzung schließt also ab R + 1 Stufe, Umkehr typischerweise erst nach ≈ 2R + 2 Stufen.
3. **Abschluss:** Ein Trade jenseits einer Grenze schließt die Kerze. Close = überschrittene Grenze (auch wenn dort kein Trade war),
   High/Low bis zum Preis des auslösenden Trades (ohne dessen Volumen). Der auslösende Trade eröffnet die neue Kerze mit Volumen und Delta.
   Sprünge über mehrere Stufen: keine Zwischenkerzen (z. B. Scale 1, 07:50:21.430: Bruch 4 Stufen unter der Grenze → genau ein Abschluss).
4. **Während die Kerze offen ist,** zeigt ATAS Close = letzter Trade; erst beim Abschluss wird Close auf die Grenze gesetzt.

**Prüfung (Backend `GET /api/backtest/mtf/parity/range-xv?capture=…&sources=…`, Berichte `artifacts/atas-parity/rangexv-*.json`):**

| Ausschnitt | Scale | geschlossene Bars gleich | offene Zwischenstände gleich | Kaltstart eingeschwungen nach |
|---|---|---|---|---|
| Replay 25.11. London 07:50–08:39 UTC (drei Einzelläufe, identischer Strom) | 1 | 2 753/2 753 | 287/287 | 12 s (648 Trades) |
| | 2 | 861/861 | 301/301 | 3,0 min |
| | 4 | 263/263 | 32/32 | 53 min |
| Live NY 27.11. 14:44–14:55 UTC (echte Ticks, drei Charts gleichzeitig) | 1 | 3 156/3 156 | 617/617 | 6 s |
| | 2 | 910/910 | 583/583 | 0,5 min |
| | 4 | 224/224 | 597/597 | nicht innerhalb 10 min (3 Zustände offen) |
| Replay 22./23.11. Asia (Scale 2, Ableitung) | 2 | 5 907/5 907 (Python-Nachbau) | – | – |

Gleich = erster und letzter Trade, OHLC, Volumen, Delta, Footprint je gruppierter Stufe. Max/Min-Delta weichen in 4–8 % der Bars ab
(immer wenn das laufende Delta 0 berührt/kreuzt; ATAS-Aktualisierungsregel nicht bestimmt) – nicht Teil des Barbaus, offen.

**Einschwingen:** ATAS rechnet die Kette über die ganze geladene Historie. Ab einem Kettenstart (Datenbeginn, Lücke zwischen Sessions)
laufen im Bot alle mit dem ersten Preis vereinbaren Startzustände mit; `Settled` wird wahr, wenn sie zusammengefallen sind – ab dann ist
die Kette nachweislich gleich jeder länger laufenden Kette. Bei Scale 4 kann das > 1 h dauern (Asia-Replay: 90 % der Startpunkte nach
54 min, max. 77 min). Folge: New-York-Aufnahmen (Scale 4) brauchen Vorlauf vor 14:30 UTC; vorher sind 4RxV-Entscheidungen nicht ATAS-gleich.

**Sessionwechsel:** London Scale 2, New York Scale 4 (`config/sessions/london-newyork.example.json`, `rangeXvScale`). Beide Ketten laufen über
jedes Ereignis; die 4RxV-Sicht zeigt die Kette der aktuellen Session. ATAS rechnet beim Umschalten der Scale den Chart neu – die erste
NY-Kerze ist die laufende Scale-4-Kerze (27.11.: ATAS-Bar #12820 begann 14:29:46.388, schloss 14:30:00.275; erste reine NY-Kerze #12821
ab 14:30:00.280). Der Bot zeigt dieselbe Kerze, wenn die Scale-4-Kette eingeschwungen ist; nach einer Datenlücke startet sie neu.

**Replay-Hinweise:** Der ATAS-Replay-Strom (CandlesAndGeneratedBestPrices) ist zwischen Läufen deterministisch (3 Läufe identisch).
Mit mehreren Replay-Modulen gleichzeitig meldet ATAS dem Indikator nicht alle Trades (≈ 5–25 % fehlen, auch bei 10x) – für
Abgleiche je Chart ein Modul (Modul-Liste ▾ im Transport). Auch die ATAS-1m/5m-Charts gruppieren nach ihrer Scale (1m Scale 4,
5m Scale 6); der Bot rechnet 1m/5m aus Rohpreisen.

## Zwei getrennte Wege

| | A – ATAS-Referenz | B – Bot-Berechnung |
|---|---|---|
| Quelle | Bridge 4 in jedem der drei Charts, im ATAS-Replay. Jede Rohzeile wird je Chart unverändert in `artifacts/atas-capture/<Start>/source-<n>.ndjson` mitgeschrieben (gitignored). | Nur der Marktstrom aus dem Mitschnitt: **eine** Quelle, jeder Trade genau einmal, in Empfangsreihenfolge |
| Werte | ATAS-Kerzen (OHLC, Delta, Max/Min-Delta, Volumen, Bid×Ask je Stufe, Max-Level), zweite Instanzen (VWAP#2, CVD#2, Delta#2 …), `ns` (ATAS-Sessionbeginn) | Bars und Nachbauten, die der `MultiTimeframeHost` aus genau diesem Strom baut. **Keine Referenzwerte als Eingabe.** |
| Einstieg | – | `MtfRunService` → `BacktestEngine` → `SessionGateStrategy` → `MultiTimeframeHost` mit der Diagnose-Strategie `atas-parity-observer` (keine Orders) |

**Abnahme `POST /api/backtest/mtf/parity/run`:**
- **Läufe:** Drei Läufe über denselben Einstieg:
  - zweimal vollständig, um den Fingerabdruck auf Reproduzierbarkeit zu prüfen;
  - einmal mit Daten nur bis T: Bis T müssen alle Barabschlüsse gleich sein.
- **Rohdatenstrom:** Geprüft werden fehlende `seq`, Reihenfolge, unbekannter Aggressor, gleiche Zeitstempel und Zeitauflösung; dazu, ob alle drei Quellen dieselbe Trade-Anzahl liefern.
- **Vergleich:**
  - je Chart jede geschlossene ATAS-Bar gegen die Bar, die die Strategie las;
  - 4RxV-Barbau mit der ersten abweichenden Bar und dem ersten betroffenen Tick;
  - Zeitpunkte T: ATAS-Stand bis T gegen den Strategieeingang bei T.
- **Ablage:** Die Berichte liegen in `artifacts/atas-parity/` und **nicht** in „Ergebnisse“.
- **Anzeige:** Backtesting → Replay → „ATAS-Abgleich (Diagnose)“. Dort wählst du einen Zeitpunkt oder eine Bar und siehst „Das zeigte ATAS | Das erhielt die Strategie | Das ist die Abweichung“.

## Heavy Absorption und HVN Profile (Nachbau)

Die Rechenregeln beider Nachbauten wurden aus einer statischen Prüfung der Indikator-DLLs abgeleitet. Ob sie veröffentlicht
werden dürfen, ist **nicht geklärt**. Regeldetails und Implementierung liegen deshalb **nicht in diesem Repository**, sondern
im lokalen privaten Modul (`FOB-private`), das der Build einbindet, wenn es vorhanden ist. Ohne Modul liefern beide
„fehlt“ mit Grund bzw. keine Zonen, und die davon abhängigen Tests werden übersprungen. Die sichtbaren Indikator-Einstellungen
(Lookback 100, Faktor 2,0, nur Docht; HVN 70 %/80 %/5/3, Berührung nach 5 Bars) stehen als Standardwerte in `ParityModels.cs`.

## Ausgaben ohne exakte Regel

| Ausgabe | Stand |
|---|---|
| VWAP (Close, daily) | Je Kerze Close × Kerzenvolumen seit `IsNewSession` (Eingabefelder im Code belegt). Damit hat **jeder Chart seinen eigenen VWAP**. Die Sessiongrenze der Vorlage 7 ist nicht ermittelt; der Bot nimmt 17:00 Chicago an und prüft das gegen `ns` aus dem Mitschnitt. |
| CVD (candles, defaultSession) | Σ Kerzen-Delta seit `IsNewSession`; dieselbe offene Sessiongrenze |
| Daily Lines (previousDay) | Nachbau: OHLC der Vorsession, nur bei vollständigem Vortag in den Daten |
| Volume Profile & TPO | Nachbau: POC/VAH/VAL je 15 min bzw. Woche. Die Value-Area-Regel von ATAS ist nicht ermittelt (70 % vermutet). Ohne vollständige Woche bzw. Periode lautet der Status „fehlt“. |
| gelbe Zelle | Max-Level nach Volumen (1m/5m) bzw. nach Trades (4RXV) aus dem Bot-Footprint. Bei Gleichstand werden alle Stufen genannt; die ATAS-Regel dafür ist nicht ermittelt. |
| Super Trend, Delta-Absorptionspunkte, Imbalance | Nachbau fehlt. Der Status lautet „fehlt“, nicht 0. |
| OFK Context Score | Nicht prüfbar, weil der historische Stand der Quelldatei fehlt |
| Market Pressure, ES Smart Tape | Nicht prüfbar. ES wird nicht aufgezeichnet, MNQ ist kein Ersatz. |

## Wichtige Abweichung im bestehenden Strategiekontext

Der bisherige `SessionContext` des Hosts rechnet VWAP und CVD **je Tick ab Londoner bzw. New Yorker Sessionbeginn**. Das ist nicht der
ATAS-VWAP, der je Kerze ab dem ATAS-Sessionbeginn rechnet. Die ATAS-gleichen Werte stehen der Strategie nur über
`MarketView.ParityValues()` zur Verfügung, und nur wenn der Host mit `ParityHub` läuft (Beobachter).

## Ergebnis Replay-Abgleich 27.11.2026 (Replay 22.11. 23:00 – 23.11. 01:45:39 UTC, Tempo 100x)

**Rohdatenstrom**
- 432 621 Trades je Chart, 0 Bridge-Drops, 0 außer Reihenfolge, 0 unbekannte Aggressoren, Zeitauflösung < 1 ms.
- 78 169 Gruppen mit gleichem Zeitstempel (bis 189 Trades); die Reihenfolge darin folgt der Sendereihenfolge der Bridge.
- **ATAS-Replay-Eigenheit:** Der Replay-Typ erzeugt Ticks aus 1-Minuten-Kerzen. Zeit, Volumen und Seite sind in allen Charts
  identisch, die **Preise aber je Chart erzeugt**: 1m = 4RXV, der 5m-Chart weicht bei 2/3 der Trades um +0,5 bzw. +1,0 ab.
- **Folge für die Prüfung:** je Stromgruppe ein eigener Lauf. Mit echten Börsentrades tritt das nicht auf.

**Am Strategieeingang bestätigt**
- **1m:** OHLC und Barende, Volumen, Delta, Max.Delta, Footprint und gelbe Zelle (165 Bars).
- **5m:** dieselben Felder plus Min.Delta (33 Bars).
- **CVD:** gegen die zweite Instanz (33/33) und gegen den sichtbaren Wert 3382.
- **5m-VWAP sichtbar:** ATAS 25760.43, Bot 25760.426.
- **Heavy Absorption 1m:** 8 von 8 sichtbaren Markern stimmen in Kerze, Seite, Preis und Zahl, einschließlich des Markers der offenen Kerze.
  Dieselbe Regel auf den nativen ATAS-1m-Bars ergibt dieselben Marker.
- **Prüfläufe:** Reproduzierbarkeit und Lauf bis T sind in beiden Stromgruppen bestätigt.
- **Sessionbeginn:** ATAS beginnt die Session in 1m und 5m am 22.11. um 23:00 UTC. Das entspricht der Bot-Annahme (17:00 Chicago).

**Abweichend**
- **1m Min.Delta, 3 von 165 Bars um 1:** Die Bar beginnt mit einem Kauf von 1, und das Delta fällt danach auf genau 0. ATAS meldet als
  Minimum 1, der Bot 0. Vermutet: ATAS wertet den Rückgang auf exakt 0 nicht als neues Minimum.
- **4RxV-Barbau:** Die erste Abweichung liegt bei Ereignis 12 (23:00:00.034Z, 25575.0, Buy). Die nativen Bars öffnen mit einem Sprung
  von ±0,5 zum Close der Vorbar, also einem künstlichen Open, und haben Spannen von 2,5 bis über 6,5 Punkte. Das Range-Modell bleibt gesperrt.
- **5m-Wochenprofil:** ATAS zeigt vPOC 25839.75, VAH 25894.50 und VAL 25723.50, der Bot POC 25819.5, VAH 25854.0 und VAL 25803.0. ATAS lädt
  Profile über seinen Profil-Manager vom Server (Log „Market profile request“), und den Preis .75 enthält der Replay-Chartstrom gar nicht.
  Die Quelle ist also eine andere als der Chartstrom.

**Nicht prüfbar**
- **VWAP je Bar:** Die eingebettete Zweitinstanz liefert immer 0.
- **Ohne Nachbau:** Super Trend, Delta-Absorptionspunkte, Imbalance.
- **Ohne vollständigen Vortag im Ausschnitt:** Vortageslinien.
- **HVN:** Die Zonengrenzen sind im Bild nicht tick-genau ablesbar.
- **Heavy Absorption 5m:** Es fehlen 100 Bars Vorgeschichte (34 vorhanden).
- **OFK:** Der historische Stand der Quelldatei fehlt.
- **Market Pressure:** ATAS meldet „Dieses Modul unterstützt keinen Wiedergabemodus“.
- **ES Smart Tape:** ES wird nicht aufgezeichnet.
