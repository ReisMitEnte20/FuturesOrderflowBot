# PULSE GLOBAL – Datenlage für einen All-Session-Orderflow-Scalper (Stand 2026-12-22)

Research-only. Diese Notiz bereitet die Datenbasis vor. Es wurde **kein** Jahresdownload gestartet, keine Handelsregel
geändert und nichts gelöscht. „Belegt“ heißt: mit Datei, Log oder Messung nachgewiesen. „Offen“ heißt: nicht geprüft.

## 1. Sind die 7 Tage nur eine Grenze der ATAS-History-API?

**Ja, nach allen Belegen.**
- ATAS-API-Doku zu `CumulativeTradesRequest`: „It mustn't be more than 7 days.“
  (https://docs.atas.net/api/ATAS.Indicators.CumulativeTradesRequest.html)
- `recorder-status.json` → `feed`: `maxDepthHours = 168` in allen Modi (Strong, Medium, Weak, Filter, FilterLimited).
  Das frühestmögliche Nachladen lag nach dem Start am 22.12. um 20:27Z bei 15.12. 20:27:36Z, also genau 168 h zurück.
- Die ATAS-Server haben ältere echte Einzeltrades. Belegt durch den ATAS-Cache
  `%APPDATA%\ATAS\Cache_v2\MNQ@CME_Ind\<UTC-Tag>\trades.dat`: Es gibt 16 Tage aus 2026, darunter der 01.01.2026
  (also Beginn Handelstag 02.01., 25,6 MB, geschrieben während eines Tick-Replays am 15.12. um 04:12), der 01. und 02.03. sowie Tage im September, Oktober und November.

**Offen:** Wir haben nicht selbst ausprobiert, ob die API Bereiche, die älter als 7 Tage sind, aktiv ablehnt. Der Recorder fragt ohnehin nur 168 h ab.

## 2. Wie weit reicht ATAS Market Replay im Tick-Modus bei 100×?

- **Modus:** Tick-Modus („Ticks“ = `TradesAndGeneratedBestPrices`). Gemessen sind maximal 100×, bei Ticks+L2 maximal 10×
  (Data Engine V2, 15.12.). Die ATAS-Seite nennt allgemein „up to x1000“, aber ohne Angabe je Modus.
- **Tiefe:** Laut ATAS „a depth of a week or more“; ein Monats- oder Jahreslimit wird nicht genannt (https://atas.net/modules/market-replay/).
  - Belegt: Das Replay für Handelstag 02.01.2026 hat echte Trades geliefert (Cache-Datei, ATAS-Log „Playing from 01.01.2026 23:00:00 … type TradesAndGeneratedBestPrices“, die Kerzenzahl wuchs).
  - Belegt: Der 01.03., 02.03. und mehrere Herbsttage liegen als `trades.dat` vor.
  - Daten vor 2026 wurden nicht geprüft.
- **Dauer:** Ein ganzer Tag bei 100× brauchte 818 s Wiedergabe (03.12.). Der Download-Manager plant 1800 s je Tag inklusive Laden.
- **Qualität:** Am 03.12. waren Replay 1×, 10×, 100× und Ticks+L2 identisch untereinander und gleich dem Live-Mitschnitt. Jeder Live-Trade war enthalten, die Reihenfolge stimmte auf die Millisekunde.

## 3. Lassen sich alle vollständigen MNQ-Handelstage von Januar bis Dezember 2026 erfassen?

**Technisch wahrscheinlich, aber nicht bewiesen.** Vorher sind diese Punkte zu klären:

| # | Punkt | Stand |
|---|---|---|
| a | **Kontrakt:** Bisher lief das Replay auf dem Endloskontrakt `MNQ@CME_Ind`. Ob ATAS abgelaufene Monatskontrakte (MNQH6/M6/U6) zur Auswahl anbietet, ist offen. Das Kontrakt-Gate der Probe (`expectContract`) stoppt bei Abweichung. | offen → Probetag nötig |
| b | **Zeit:** 245 fehlende Tage × 15–30 min ergeben etwa 60–120 h ATAS-Replay. Läuft nur außerhalb der Live-Fenster (`liveGuard`), weil B/R0 und PULSE dieselbe ATAS-Instanz nutzen. | planbar |
| c | **Speicher Ziel (F:):** Parquet etwa 26 MB/Tag, zusammen ca. 6,5 GB. Die Rohaufnahme hat etwa 4 GB/Tag, deshalb ist `rawRetention: parquet_only` Pflicht. | ok (F: 203 GB frei) |
| d | **Speicher ATAS-Cache (C:):** Jeder abgespielte Tag legt 30–70 MB `trades.dat` in `%APPDATA%\ATAS\Cache_v2` ab, für das Jahr ca. 10–17 GB. Auf C: sind nur noch 4,2 GB frei. Der Download-Manager prüft freien Platz nur am Ziel (`tickdbRoot`), nicht auf C:. | **Blocker**: Cache zuerst nach D: verlegen |
| e | **Recorder 1.3.2 auf dem Replay-Chart:** Er nimmt den Lock vor dem `_replay`-Zusatz und schreibt dieselbe `recorder-status.json` wie der Live-Recorder. Ein zweiter Recorder auf einem Replay-Chart mit anderem Kontrakt würde den Live-Status überschreiben und die Watchdog-Anzeige verfälschen. | Recorder **nicht** auf den Replay-Chart legen |
| f | **Feiertagskalender:** In `globex.py` nicht amtlich geprüft. | Statusbewertung, keine Datenfälschung |

Empfohlener nächster Schritt (erst nach Freigabe): einen Probetag im Januar (z. B. 05.01.2026, MNQH6) mit dem Download-Manager laden.
Dabei prüfen: Kontrakt, Datentyp, Laufzeit, Cache-Wachstum auf C: bzw. D:.

## 4. Data Engine V2 und Download-Manager vs. Recorder 1.3.2

- **Getrennte Pfade, keine gemeinsamen Dateien.**
  - Data Engine V2: Collector/Probe → `ticks.ndjson` → `F:\ATAS_Data\TickDB\MNQ\<Kontrakt>\<Jahr>\<Tag>.parquet` plus Manifest und `catalog.json`.
  - Recorder 1.3.2: `D:\FOB-Ticks\<Kontrakt>\<Tag>.jsonl.gz` plus `.meta.json`.
- 1.3.2 lädt im Replay **nicht** nach und erkennt dort keine Live-Lücken (`_replay != false`). Replay-Daten landen getrennt in `<Kontrakt>_replay`. Ein Replay mischt sich also nie in die Live-Daten.
- Die Umbenennung `BackfillDays` → `HistoryTradingDays` betrifft nur die Indikator-Einstellung. Weder der Download-Manager noch der Collector lesen sie.
- Neue Statusfelder (`hist.liveGaps`, `lastLiveGap`, `historyTradingDays`, `liveGapSeconds`) sind rein additiv.
- Lücken, die zu beachten sind: (4d) Platzprüfung für C: und (4e) Status-Datei je Root statt je Kontrakt.
- Zustand des Download-Managers (`F:\ATAS_Data\TickDB\_state\download_state.json`): Plan 02.01.–14.12.2026 mit 247 Tagen. Davon 245 MISSING, 1 PARTIAL (03.12.), 1 MARKET_CLOSED. Kein Lauf aktiv, nicht pausiert.

## 5. Journale, Forschungsdateien und Artefakte nicht mehr auf C:

Gemessen am 22.12.:

| Ort | Größe | Bemerkung |
|---|---:|---|
| `%APPDATA%\ATAS\Cache_v2` | 18,9 GB | 15,4 GB `MNQ@CME_Ind`, mit `marketdepth.dat` bis 2 GB/Tag. Größter Posten. |
| `%LOCALAPPDATA%\Temp` | 2,7 GB | Testläufe, Browser-Profile |
| `%APPDATA%\npm`, `ms-playwright`, `.cache`, NuGet | ca. 6 GB | Werkzeug-Caches |
| `%APPDATA%\FOB` (Journale, Locks, Status) | 85 MB | klein, Pfade fest in den installierten Strategie-DLLs |
| Repos und Artefakte (`A:\Projects`) | 29,8 GB | **nicht auf C:**, A: ist ein eigenes Laufwerk mit 160 GB frei |
| Tickdaten | – | bereits auf D: (`D:\FOB-Ticks`) und F: (`TickDB`, `ATAS_Data`) |

Die Umsetzung folgt im nächsten Schritt. Vorgesehen ist ein Verzeichnis-Junction mit ATAS geschlossen, sodass die Strategie-DLLs nicht neu gebaut werden müssen. Für neue Werkzeug-Caches dienen Umgebungsvariablen.

## 6. Übersicht vorhandener und fehlender Tickdaten je Handelstag

Skript: `research/tick-inventory/tick_inventory.py`. Es liest nur und schreibt ausschließlich in `--out`.
Quellen sind nur echte Einzeltrades: TickStore, TickDB, Bridge-Mitschnitte von Kontrakt-Charts mit 0,25 Tick. Der ATAS-Cache dient nur als Hinweis und wird nicht dekodiert.
Volltabelle: `D:\FOB-Forward\reports\tick-inventory-20261222\tick-inventory.{md,csv,json}`.

Ergebnis 02.01.–22.12.2026: 252 Handelstage. **2 vollständig, 5 teilweise, 245 fehlen.**

| Tag | Kontrakt | Urteil | Asien | London | New York | Spät | Quelle |
|---|---|---|---:|---:|---:|---:|---|
| 25.11. | MNQZ6 | teilweise | 2,8 | 10,3 | 0 | 0 | Bridge (Wiedergabe) |
| 27.11. | MNQZ6 | teilweise | 0 | 0 | 6,2 | – | Bridge live |
| 03.12. | MNQZ6 | teilweise | 100 | 100 | 100 | 58,3 | TickDB (Replay 100×) + Bridge |
| 04.12. | MNQZ6 | teilweise | 21,3 | 0 | 0 | 0 | Bridge live |
| 18.12. | MNQH7 | **vollständig** | 100 | 100 | 100 | 100 | Tick-Recorder |
| 21.12. | MNQH7 | **vollständig** | 100 | 100 | 100 | 100 | Tick-Recorder + Bridge |
| 22.12. | MNQH7 | laufend | 100 | 100 | 100 | 28,3 | Tick-Recorder (ATAS seit 21:16Z zu) |

Sitzungsabschnitte in ET: Asien 18:00–03:00, London 03:00–09:30, New York 09:30–16:00, Spät 16:00–17:00.
„Overnight“ in der Volltabelle ist der Mittelwert aus Asien, London und Spät.
Die Collector-Aufnahmen 2026 im Modus CandlesAndGeneratedBestPrices sind generierte Ticks und zählen bewusst **nicht**.

**Für PULSE GLOBAL heißt das:** Eine echte All-Session-Tickhistorie gibt es derzeit nur für 2 vollständige Tage. Ohne den
Jahreslauf (Punkt 3) lässt sich keine Strategie belastbar auswerten. Ab 2026-12-14 gelten die Daten ohnehin nur als Forward-Daten.
