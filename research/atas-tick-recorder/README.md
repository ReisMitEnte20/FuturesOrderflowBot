# FOB Tick-Recorder (nur lesend)

ATAS-Indikator, der eine lokale Nasdaq-Tickdatenbank aufbaut. Pro Trade werden gespeichert: Zeit (UTC), Preis, Menge und Aggressor.
Der Indikator sendet keine Orders, greift auf kein Konto zu und macht keine Netzwerkaufrufe. Den ATAS-Cache liest er nicht.
Die Daten landen in `%USERPROFILE%\FOB-Ticks` und gehören **nie** ins Repo.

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
- **Praktisch noch nicht bestätigt.** Der Indikator ist gegen ATAS 8.0.16 gebaut, lief aber noch nicht in ATAS: ATAS war geschlossen und der Markt war zu.
- Offen bis zum ersten Lauf (alles steht im Status):
  - wie tief der Datenfeed Historie liefert
  - ob `CumulativeTrade.Ticks` die Einzelprints enthält
  - ob die Zeitstempel von Live und Historie gleich genau sind (sonst erscheinen `Conflicts`)
- Die Anfrage nutzt `CumulativeTradesRequest(von, bis, 0, 0)`, also keinen Volumenfilter. Liefert der Feed damit nichts, sieht man das an `emptyResponses`.
- Der Ordner ist das Instrument laut ATAS (`InstrumentInfo.Instrument`). Bei einem Endloskontrakt sind die Rolls von ATAS darin enthalten. Für saubere Kontrakte einen Chart auf den Monatskontrakt legen.
- CME-Feiertage und verkürzte Tage kennt der Kalender nicht. Solche Tage erscheinen als `partial` mit einer Lücke am Ende.
