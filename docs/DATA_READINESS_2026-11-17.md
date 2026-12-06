# Was kann der Bot aus den Aufnahmen vom 17.11.2026 so auswerten, wie ATAS es zeigt? (Stand 30.11.2026)

Nur vorhandene Dateien, nur lesend. Keine neue Aufnahme, keine Änderung an Rohaufnahmen, keine Orders.

## Entscheidungstabelle

| Session | Quelle und Preisauflösung | Lücke / Vorlauf | erster zuverlässig nutzbarer Tick (Marktzeit) | was die Strategie ab dort verwenden kann |
|---|---|---|---|---|
| London 08:00–11:00 UTC | ATAS-Replay „CandlesAndGeneratedBestPrices“ (aus 1m-Kerzen generierte Ticks), Recorder in einem M5-Chart mit Scale 1 → Preise roh in 0,25 | kein Vorlauf (erster Tick 08:00:00.000) | **1m/5m:** ab Schluss der ersten Kerze 08:01:00 / 08:05:00. **4RxV (Scale 2):** Kette eingeschwungen 10:14:01.593, erste vollständige 4RxV-Kerze geschlossen **10:14:05.884 (Ereignis 169 028)** | 1m (Scale 4) und 5m (Scale 6): OHLC, Volumen, Delta, Footprint je gruppierter Stufe, Kerzengrenzen. 4RxV ab 10:14:05.884. Nicht ATAS-gleich: Max/Min-Delta, VWAP/CVD/Profile (eigene Berechnung ab 08:00) |
| New York 14:30–17:00 UTC | wie London (Recorder Scale 1, Preise 0,25, generierte Ticks) | Lücke 11:00–14:30 ohne Trades; kein Vorlauf | **1m/5m:** 14:31:00 / 14:35:00. **4RxV (Scale 4): an diesem Tag gar nicht** – bis 17:00 nicht eingeschwungen (5 Startzustände offen); alle 4 217 Einstiege gesperrt | nur 1m/5m wie oben; keine 4RxV-Entscheidung |

**Gemessen gegen ATAS** ist an diesem Tag nichts: Für den 17.11. gibt es keine unabhängige ATAS-Referenz.
- **Eindeutig aus dem aufgezeichneten Strom rekonstruierbar** sind 1m/5m und 4RxV ab dem genannten Tick.
- **Gleich zur ATAS-Anzeige** sind sie nur dann, wenn ATAS denselben Strom sieht, also im Replay dieses Typs. Für einen normalen ATAS-Chart aus echter Tick-Historie gilt das unterhalb der Minute nicht (siehe Abschnitt 1).

## 1. Datenursprung (17.11.)

| Schritt | London | New York |
|---|---|---|
| Recorder | `MNQ_20261125_091459Z` (Replay am 25.11., 19,5 s für 3 h) | `MNQ_20261125_012527Z` (Replay am 25.11., 100 s für 2,5 h) |
| `meta.json` | `tickSize: 0.25` → Recorder-Chart Scale 1 (der Indikator sieht 0,25 × Scale) | `tickSize: 0.25` |
| `summary.json` | 0 Drops, 205 935 Ticks | 0 Drops, 1 677 015 Ticks |
| Vollständigkeit | 35/35 5m-Kerzen des Recorder-Charts = Summe der Ticks (OHLC, Volumen, Delta, Footprint je 0,25) | 29/29 |
| Collection | `trades.csv`, Byte 4 602 105 810–4 641 326 223, `coverageStatus: complete` | Byte 4 464 958 073–4 791 350 920, `complete` |
| Strategieeingang | `TickReplayService.LoadMarketTicksAsync`: Preis aus dem Cache unverändert (`Price = (decimal)double`); gruppiert wird erst in der 4RxV-/1m-/5m-Sicht, also einmal | gleich |

**Beispielzeilen**

London, `ticks.csv`:

```
2026-11-17T08:00:00.0000000Z,MNQ,27360.50,1,Sell
2026-11-17T08:00:00.0276625Z,MNQ,27360.75,1,Buy
2026-11-17T08:00:00.0553250Z,MNQ,27361.00,1,Buy
```

Dieselben Trades in der Collection (`trades.csv`):

```
London,2026,London_2026_20261117T080000Z_20261117T110000Z,MNQ_20261125_091459Z,…,0,6,2026-11-17T08:00:00.000000000Z,MNQ,unknown,27360.50,1,Sell,,,0
London,2026,…,1,15,2026-11-17T08:00:00.027662500Z,MNQ,unknown,27360.75,1,Buy,,,-56
```

New York, `trades.csv`:

```
NewYork,2026,…,0,6,2026-11-17T14:30:00.000000000Z,MNQ,unknown,27339.00,1,Sell,,,0
NewYork,2026,…,1,19,2026-11-17T14:30:00.003230800Z,MNQ,unknown,27339.25,1,Sell,,,-42
```

**Preisauflösung:** Die Preise sind roh in 0,25-Schritten, nicht gruppiert. Belegt ist das so:
- In London liegen 101 347 von 205 935 Preisen auf ,25/,75, in New York 827 197 von 1 677 015. Ein Raster von 0,5 oder gröber ist damit widerlegt.
- `meta.json` meldet `tickSize` 0,25.
- Der Footprint des Recorder-Charts hat 0,25-Stufen.

**Die Ticks sind generiert, keine Börsentrades:**
- In jeder Minute beginnt der erste Tick genau auf :00.0000000 (London 180/180, New York 150/150 Minuten).
- Die Abstände sind gleichmäßig 60/N s (Beispiel London 08:00: 2 169 Ticks, Abstand 0,0276625 s).
- Fast alle Ticks haben Volumen 1.

Folge daraus:
- **Minutenwerte** (OHLC, Volumen, Bid/Ask-Volumen) stammen aus ATAS-Minutenkerzen.
- **Reihenfolge und Zeitpunkte innerhalb der Minute** sind von ATAS erzeugt. Alles, was davon abhängt (4RxV-Bildung, Zwischenstände offener Kerzen, Max/Min-Delta), gleicht dem ATAS-Replay dieses Typs, nicht einem ATAS-Chart aus echter Tick-Historie.
- **Determinismus:** Der Replay-Strom war in drei Läufen (25.11.) identisch. Dass er von der Startzeit des Replays unabhängig ist, ist plausibel (gleichmäßiges Muster je Minute), aber nicht gemessen.

## 2. Warum 224/224 NY-Bars passten, obwohl der Kaltstart nicht synchron wurde

Mitschnitt `20261127-143929`, Quelle 7 (Scale 4, echte Ticks, 14:44:50–14:55:02 UTC).

**Was der Abgleich von ATAS mitgenommen hat:**
- die Grenze der ersten verglichenen ATAS-Kerze (Kerze #13283 beginnt bei Trade 685, 14:44:53.658, Open 26325,0),
- Open und Richtung der Vorkerze #13282 (Open 26335,0, Close 26326,0, also abwärts).

Mit diesem Zustand setzt `ResumeAfter` die Kette fort. Danach stimmte jede Kerze; das prüft die Regel, nicht den eigenständigen Start.

**Was die Strategie an diesem Tick gehabt hätte:** nur die Trades seit ihrem eigenen Start, ohne den ATAS-Zustand.

**Konkret:**
- Die Kaltstart-Kette ab Trade 0 (14:44:50.191, 26335,0) trifft zufällig 224/224 Kerzenanfänge, weil Trade 0 genau auf dem Open der ATAS-Kerze #13282 lag.
- Ein Start nur einen Trade später (Trade 1, 26334,0) ergibt **0/224**. Die erste Abweichung liegt bei Trade 685: ATAS eröffnet dort #13283, der Bot nicht.
- Die Einschwing-Prüfung des Bots meldete in beiden Fällen „nicht eingeschwungen“, also richtig. Der Bot hätte nicht wissen können, dass er zufällig richtig lag.

## 3. Normaler Backtest-Einstieg am 17.11.

Lauf: `POST /api/backtest/mtf/readiness`, Datensatz `recording`, Sessions `both`, Strategie `mtf-funktionstest` (braucht 4RxV). Das Ergebnis wird nicht in den Ergebnissen abgelegt.

- **4RxV:** London Scale 2, New York Scale 4, aus dem Sessionplan.
- **Kontextcharts:** 1m Scale 4, 5m Scale 6 (Sessionplan `contextChartScales`). Die Preise werden wie im ATAS-Chart abgerundet.
  - Damit entsprechen OHLC, Footprint je gruppierter Stufe, Volumen, Delta und Kerzengrenzen dem ATAS-Chart bei gleichem Strom.
  - Ohne Scale-Eintrag kennzeichnet der Datencheck Rohpreis-Kerzen als *nicht* ATAS-gleich.
  - Dabei gefunden und behoben: Der Open einer Zeitkerze wurde noch mit dem Rohpreis gesetzt.
- **Pause:** Zwischen 11:00 und 14:30 UTC ist kein Trade aufgezeichnet; der 17.11. liegt nur in den beiden Session-Collections. Das Replay überspringt die Pause. Jede 4RxV-Kette startet beim ersten NY-Trade neu, der Synchronstatus aus London wird nicht übernommen (Test belegt das).
- **Einstiegssperre:** Ein Signal wird gesperrt (Spur „gesperrt_unbelegt“ mit Grund), solange eine dieser Bedingungen gilt:
  - Die 4RxV-Kette ist nicht eingeschwungen.
  - Es gibt noch keine vollständige 4RxV-Kerze seit dem Einschwingen.
  - Die letzte 1m- oder 5m-Kerze hat vor dem Datenbeginn angefangen.

  Ergebnis: London 663 gesperrt, New York 4 217 gesperrt, 31 simulierte Trades (alle in London nach 10:14:05.884).
- **Offene Kerze:** Nach dem Einschwingen beginnt die 4RxV-Kerze am Einschwing-Trade, ihr Volumen, Delta und Footprint sind also ab Kerzenbeginn vollständig. Freigegeben wird trotzdem erst nach der ersten danach vollständig geschlossenen Kerze.
- **Max/Min-Delta:** getrennt gekennzeichnet (bekannte Abweichung 4–8 % der Kerzen), nie als ATAS-gleich.
- **VWAP/CVD/Profile:** Der Bot rechnet sie selbst ab Sessionbeginn. Sie sind nicht die ATAS-Linien (ATAS rechnet ab 23:00 UTC); 23:00–08:00 ist nicht aufgezeichnet, also nicht rekonstruierbar.

## 4. Betroffen ist die Eröffnung, nicht die ganze Session – kleinste Ergänzung

- **London (Scale 2):** Die ersten 2 h 14 min sind für 4RxV-Entscheidungen nicht belegbar, danach ist die Kette beweisbar unabhängig vom Start.
- **New York (Scale 4):** Die ganze Session ist für 4RxV nicht belegbar. Die Kette schwingt innerhalb von 2,5 h nicht ein.
- **1m/5m:** in beiden Sessions ab der ersten vollen Kerze nutzbar.

**Kleinste Ergänzung je Session:** Der Zustand der ATAS-4RxV-Kette zum Sessionbeginn, je benötigter Scale, also drei Zahlen:
- Open der Vorkerze,
- ihre Richtung,
- Open der laufenden Kerze.

Damit gilt `ResumeAfter` ab dem ersten Tick; nur die schon laufende Kerze hat ihren Teil vor Sessionbeginn nicht. Die Bridge liefert diesen Zustand heute schon (`bar`-Nachrichten mit `hist`). Für vergangene Tage reicht ein kurzer ATAS-Replay je Tag über den Sessionbeginn mit der Bridge in einem Range-XV-Chart der jeweiligen Scale (Sekunden je Tag statt einer Neuaufnahme).

**Offen und vor einer Entscheidung zu messen:** Ob der Kettenzustand eines Replay-Charts am Sessionbeginn derselbe ist wie in deinem normalen ATAS-Chart (echte Tick-Historie). Unterhalb der Minute sind die aufgezeichneten Ticks generiert.
