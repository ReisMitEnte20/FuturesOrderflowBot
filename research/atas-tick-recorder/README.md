# FOB Tick-Recorder (nur lesend)

ATAS-Indikator, der eine lokale Nasdaq-Tickdatenbank aufbaut. Pro Trade werden gespeichert: Zeit (UTC), Preis, Menge und Aggressor.
Der Indikator sendet keine Orders, greift auf kein Konto zu und macht keine Netzwerkaufrufe. Den ATAS-Cache liest er nicht.
Die Daten gehören **nie** ins Repo.

**Version 1.3.3 (Korrektur):** Startete der Recorder in der Tagespause und brach die Verbindung vor dem ersten Live-Trade ab,
erkannte 1.3.2 die Lücke nicht (kein vorheriger Live-Trade als Bezug). Nachweis: 22./23.12.2026, Start 22:22Z, Abbruch 22:29Z,
erster Live-Trade 03:35Z, Lücke 23:00–03:35Z ohne Nachladen. Jetzt gilt der Startzeitpunkt des Nachladens als Bezug. Zusätzlich
plant das Nachladen beim Start bei einem noch offenen Tag ohne Tagesdatei den fehlenden Anfang vor dem ersten gespeicherten Trade.

**Lückenlos nach Neustart und Feed-Ausfall (Version 1.3.2):**

- **Beim Start:** Der Recorder lädt bis zu 5 Handelstage nach. Das entspricht der vollen Feed-Tiefe von 168 h. Angefragt werden nur
  fehlende Bereiche, also Tage ohne Bestand, Lücken in der Tagesdatei und der Zeitraum nach dem letzten Trade. Ohne Lücken kostet das
  nichts.
- **Einstellungsname:** Die Einstellung heißt jetzt „Historie nachladen: Handelstage“ (`HistoryTradingDays`). Bestehende Arbeitsbereiche
  bekommen deshalb automatisch den neuen Standard.
- **Im laufenden Betrieb:** Kommt während der Handelszeit länger als 120 s kein Trade (Feed-Ausfall, Verbindungsabbruch), lädt der
  Recorder genau diesen Bereich aus der ATAS-Historie nach. Danach führt er den laufenden Tag zusammen; die offene Live-Datei bleibt
  dabei erhalten (Fix 1.3.1).
- **Nicht betroffen:** Die tägliche Pause und das Wochenende zählen nicht als Lücke.
- **Status und Prüfung:** Der Status meldet `hist.liveGaps` und `hist.lastLiveGap`. Das Dashboard zeigt unter System Health
  „Nachladen“ und den Bestand je Handelstag (Lücken, Abdeckung London/NY).
- **Nachweis 22.12.2026:** Nachladen nach dem Neustart verglichen mit dem Bridge-Mitschnitt: 266.661 gegen 266.660 Ticks. Je Minute
  stimmen Preis, Menge und Seite zu 100 %. Die ms-Zeitstempel der Historie weichen um ca. 1 ms ab.
- **Grenze:** Was älter ist als die Feed-Tiefe (7 Tage), kann nicht nachgeladen werden.

**CME-Rollkalender (Version 1.3.0):** Der Recorder bettet beim Build `config/calendars/cme-equity-rolls.json` ein (dieselbe Datei wie Adapter, Startskript und Dashboard). Der Status meldet `frontContract` und `rollCalendarUntil`. Nimmt der Chart einen Nicht-Front-Kontrakt auf, bleiben die Daten in dessen eigenem Ordner.

**Ein Ordner je Monatskontrakt (Version 1.2.0):**
- `MNQZ6` und `MNQH7` werden nie gemischt.
- Meldet ATAS keinen Monatskontrakt (Endloskontrakt „MNQ“), schreibt der Recorder nach `MNQ_endlos`. Im Status steht dann `contractNote`.

**Speicherordner (Version 1.1.0):** Recorder und Backend lösen ihn gleich auf (`TickRoot.Resolve`):
1. Feld „Speicherordner“ im Indikator (leer lassen!),
2. Umgebungsvariable `FOB_TICKS`,
3. `%APPDATA%\FOB\fob-local.json` → `ticksRoot` (legt `START-TRADING-DEMO.cmd` an; auf diesem PC `D:\FOB-Ticks`),
4. sonst `%USERPROFILE%\FOB-Ticks`.

Schreibt der Recorder woanders hin, als das Dashboard liest, zeigt `/demo` das rot an.

**Speicherschutz:**
- Unter 20 GB frei: Warnung.
- Unter 5 GB frei: Der Recorder pausiert. Er schreibt nichts, lädt nichts nach und führt nichts zusammen.
- Pausierte Trades werden gezählt (`space.droppedLive`). Die fehlende Zeit erscheint beim Zusammenführen als Lücke.
- Weiter geht es erst ab 6 GB frei.
- Gelöscht wird nie etwas.

| Weg | ATAS-API (öffentlich) | Was gespeichert wird |
|---|---|---|
| Live | `OnNewTrade` (nur `DataType = Trade`) | jeder Print |
| Historie | `RequestForCumulativeTrades` → `OnCumulativeTradesResponse` | die Einzelticks aus `CumulativeTrade.Ticks`. Fehlen sie, wird nur gezählt (`withoutTicks`), nichts erfunden. |
| Feed-Tiefe | `DataProvider.OnlineDataProvider.GetCumulativeTradesMaxDepth/SessionLimit` | im Status `feed` sichtbar. Der Nachlade-Plan endet an dieser Tiefe. |
| Wiedergabe | `IMarketDataModeProvider.IsReplay` | Wiedergabe oder unbekannter Modus geht in einen eigenen Ordner `<Instrument>_replay`. Es wird dann nichts nachgeladen. |

Den Kern liefert `src/TradingBot.TickStore` (11 Tests):
- **Teil-Dateien**: `parts/<tag>/<quelle>-<start>.jsonl`, nur vorwärts geschrieben.
- **Wiederaufnahme**: Nachgeladen wird ab dem letzten gespeicherten Trade, dazu werden Lücken nachgeholt.
- **Duplikate**: Je Zeitstempel bleibt pro Kombination aus Preis, Menge und Seite das Maximum über alle Quellen.
  - Wird ein Trade von Live und Historie doppelt geliefert, wird er einmal gespeichert.
  - Echte gleiche Trades bleiben erhalten.
  - Passen Zeitstempel zweier Quellen nie zusammen, wird das als `Conflicts` gemeldet.
- **Lücken**: Mehr als 60 s ohne Trade, außerdem Lücken am Anfang und Ende des Tages.
- **Status**: `complete` / `partial` / `laufend` / `leer`.
- **Abdeckung**: je Abschnitt Asien, London, New York und Spät.
- **Speicherübersicht**: Tage, Bytes, offene Teile, freier Platz. Sichtbar unter `/api/demo/ticks` und im Dashboard „Demo-Bot“.
- **Tagesdatei**: `<Instrument>/<tag>.jsonl.gz` plus `.meta.json` (SHA-256, Quellen, Lücken).
  - Sie wird erst geprüft (neu gelesen), dann atomar ersetzt.
  - Die Teil-Dateien werden erst danach gelöscht.

## Installation (ATAS vorher schließen)
```powershell
powershell -ExecutionPolicy Bypass -File research\atas-tick-recorder\build.ps1
Copy-Item research\atas-tick-recorder\out\FobTickRecorder.dll "$env:APPDATA\ATAS\Indicators\"
```
Danach in ATAS einen MNQ-Chart öffnen (beliebiger Zeitrahmen, live) → Indikatoren → „FOB Tick-Recorder (nur lesend)“.
Pro Instrument schreibt nur eine Instanz. Eine zweite Instanz meldet `secondInstance: true` und schreibt nichts.

## Grenzen (ehrlich)
- **Erster Lauf: mit einem vollständigen Handelstag beginnen.** Standard ist „Historie nachladen“ = 2 (letzter vollständiger Handelstag + heute; am Montag also Freitag + Montag). Danach in `/demo` bzw. `recorder-status.json` prüfen:
  - `feed.<Modus>.maxDepthHours`: so viele Stunden liefert der Feed laut API. Geteilt durch 24 ergibt das die abrufbaren Tage.
  - je Tag: Status, Ticks, Lücken, Abdeckung Asien/London/NY/Spät, Bytes (`/api/demo/ticks`)
  - `hist.withoutTicks` > 0 bedeutet: Der Feed liefert keine Einzelprints.
  - `Conflicts` > 0 bedeutet: Die Zeitstempel von Live und Historie sind unterschiedlich genau.
  - Erst dann „Historie nachladen“ auf die gemessene Tiefe erhöhen. Kostenlos: Es wird nur der bestehende Feed abgefragt.
- **Praktisch noch nicht bestätigt.** Der Indikator ist gegen ATAS 8.0.16 gebaut, lief aber noch nicht in ATAS: ATAS war geschlossen und der Markt war zu.
- Offen bis zum ersten Lauf (alles steht im Status):
  - wie tief der Datenfeed Historie liefert
  - ob `CumulativeTrade.Ticks` die Einzelprints enthält
  - ob die Zeitstempel von Live und Historie gleich genau sind (sonst erscheinen `Conflicts`)
- Die Anfrage nutzt `CumulativeTradesRequest(von, bis, 0, 0)`, also keinen Volumenfilter. Liefert der Feed damit nichts, sieht man das an `emptyResponses`.
- Der Ordner ist das Instrument laut ATAS (`InstrumentInfo.Instrument`). Bei einem Endloskontrakt sind die Rolls von ATAS darin enthalten. Für saubere Kontrakte einen Chart auf den Monatskontrakt legen.
- CME-Feiertage und verkürzte Tage kennt der Kalender nicht. Solche Tage erscheinen als `partial` mit einer Lücke am Ende.
