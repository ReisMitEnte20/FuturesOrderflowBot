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
| d | **Speicher ATAS-Cache:** Jeder abgespielte Tag legt 30–70 MB `trades.dat` in `%APPDATA%\ATAS\Cache_v2` ab, für das Jahr ca. 10–17 GB. Der Download-Manager prüft freien Platz nur am Ziel (`tickdbRoot`), nicht am Cache. | **erledigt 22.12.:** Cache liegt per Junction auf D: (209 GB frei) |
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

## 5. Journale, Forschungsdateien und Artefakte nicht mehr auf C: (umgesetzt am 22.12., ATAS dabei geschlossen)

Vorher waren auf C: 4,2 GB frei, nachher 25,0 GB. Umgesetzt per **Verzeichnis-Junction**: Der alte Pfad bleibt gültig, die Daten liegen physisch auf D:.
Deshalb musste weder eine Strategie-DLL noch das Backend neu gebaut oder neu installiert werden. Jede Kopie wurde vor dem Entfernen der Quelle geprüft
(Dateizahl und Bytes gleich, bei `FOB` zusätzlich alle SHA-256-Hashes gleich).

| Alter Pfad (bleibt als Junction) | Neuer Ort | Größe |
|---|---|---:|
| `%APPDATA%\ATAS\Cache_v2` | `D:\FOB-AppData\ATAS\Cache_v2` | 18,9 GB (1079 Dateien) |
| `%APPDATA%\FOB` (Journale B/R0 + PULSE, Locks, Status, `fob-local.json`, Register) | `D:\FOB-AppData\FOB` | 89 MB (155 Dateien) |
| `%USERPROFILE%\.nuget\packages` | `D:\FOB-AppData\nuget\packages` | 0,88 GB |
| `%LOCALAPPDATA%\NuGet` | `D:\FOB-AppData\nuget\LocalAppData-NuGet` | 0,39 GB |

Danach geprüft: Das Backend liest über die Junction (`/api/cc/*` liefert 200). `dotnet build` ist ok, C#-Tests 1412/1412,
Data-Engine-Tests 19/19.

Ohnehin nicht auf C: liegen: Tickdaten (`D:\FOB-Ticks`, `F:\ATAS_Data`), Alpha-Forschung (`F:\FOB-Alpha`), Bridge-Mitschnitte und Backups
(`D:\FOB-Forward`), Repos und Backtest-Artefakte (`A:\Projects`, eigenes Laufwerk). Alle Pfadzeiger in `fob-local.json`,
`alpha-local.json` und `forward-register.json` zeigen bereits auf D:, F: oder A:.

Bewusst nicht verschoben, weil fremd, privat oder Werkzeug:
- `Downloads`, `Documents\ATAS_backup`, `source\repos` (alte Projekte 2023)
- `%APPDATA%\npm` (darin Claude Code selbst)
- `.cache\codex-runtimes`, `ms-playwright`
- Programmordner ATAS und dotnet
- `%TEMP%` (2,7 GB, systemweit; Testläufe legen dort kurzlebige Ordner an)

**Regel für neue Komponenten:** Datenpfade nie fest auf C:. Sie laufen über `fob-local.json`, `FOB_*`-Variablen oder `%APPDATA%\FOB`
(das jetzt auf D: liegt).
**Wichtig bei einer Neuinstallation von ATAS:** Bleibt die Junction `Cache_v2` erhalten, landet der Cache weiter auf D:.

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


---

## 7. Endloskontrakt über die ATAS-API – Reichweite und Datenqualität (geprüft 2026-12-23)

Quelle: `FOB API-Probe` 1.2.0 auf dem Chart `#MNQH7` (ATAS-Endloskontrakt, Instrument `MNQ`), Live-Instanz, **kein Replay**.
Aufträge per Datei (`<ticksRoot>\_api_probe\requests`), Ergebnisse in `…\results`. Nur lesend, keine Orders.

**Reichweite (belegt):** echte Einzeltrades mit Aggressorseite (0 ohne Seite) in jedem geprüften Fenster:
08.06.2022, 07.06.2023, 21.12.2023, 15.03.2024, 17.04.2024, 05.06.2024, 23.12.2024, 04.06.2025, 23.12.2025, 2026 laufend.
Ältere Zeiträume als Juni 2022 wurden nicht geprüft. Monatskontrakte über die API: nur solange der Kontrakt gehandelt
wurde (MNQH7 vor Oktober 2026: 0); abgelaufene Kontrakte (MNQH6) liefern nichts.

**7-Tage-Grenze:** Länge einer Anfrage (ATAS kürzt auf 7 Tage), nicht Tiefe der Historie.

**Roll und Preise (belegt):** Der Endloskontrakt ist **nicht rückwärts angepasst**. Bis Fr 11.12.2026 lag MNQZ6 darunter,
ab Mo 14.12 MNQH7 (14.12: 54.033 Trades, identisch mit der MNQH7-API). Abstand zu MNQH7 vorher 270–330 Punkte
(Kalenderspread). Rolltag laut ATAS-Volumen = Rolltag laut `config/calendars/cme-equity-rolls.json` (14.12).
Folge: Am Roll springt der Preis um den Spread; Backtests müssen je Tag den Monat kennen und am Roll trennen.

**Tick für Tick gegen eigene Daten:**

| Vergleich | Ergebnis |
|---|---|
| 03.12 14:30–15:00 vs MNQZ6-Replay-Parquet (unabhängig) | 357.661 = 357.661 Trades, gleiche Folge Preis/Menge/Seite, Volumen/Delta je Minute 30/30 gleich; Zeitstempel ±ms (99,995 % in derselben Sekunde) |
| 23.12 03:48:30–03:55 vs Recorder-**Live**-Mitschnitt (unabhängig) | 4.891 = 4.891, gleiche Folge, 100 % in derselben Sekunde |
| 18.12 vs TickStore (selbst aus der API) | identisch (kein unabhängiger Nachweis) |
| 21.12 14:30–15:00 vs TickStore | TickStore fehlen 4.193 Trades (≈1,1 % Volumen) im Burst 14:54:53–14:55:02Z → die API ist hier vollständiger |

**Qualität:** Wiederholte Abrufe sind byte-gleich. Eine erste Abfrage alter Daten kann 0 liefern (23.11: 0, danach 106.498)
→ Wiederholung eingebaut. Echte Server-Lücke: 05.01.2026 235 s ohne Trade ab 14:42:53Z (09:42 ET), reproduzierbar →
neue Regel „Lücke > 60 s in der NY-Kernzeit = PARTIAL“.

**Probetag 05.01.2026:** 1.148.773 Trades, Volumen 1.333.487, Abdeckung Asien/London/Spät 100 %, NY 99,2 %,
Status PARTIAL (nur die 235-s-Lücke). Parquet 7,9 MB. 06.01 und 07.01: COMPLETE (1.189.697 / 1.213.312 Trades).

**Automatik:** `dlm.py` mit `"source": "api"` schreibt je Tag einen Auftrag, wartet und übernimmt in eine **eigene**
Datenbank `F:\ATAS_Data\TickDB-Continuous` (`MNQ.CONT`, nie gemischt). Gemessen ≈ 30 s je Tag (API 6–10 s + Import ≈ 20 s).

**Zweite ATAS-Instanz:** nicht nötig und nicht getestet; der API-Weg läuft in der Live-Instanz ohne Replay.

**Offen:** Rollkalender vor März 2023 fehlt (Monatszuordnung 2022); Data Center zeigt die Endlos-Datenbank noch nicht;
Rohdateien ≈ 105 MB je Tag bleiben liegen (keine automatische Löschung); Recorder-Lücke im Burst (21.12) klären.
