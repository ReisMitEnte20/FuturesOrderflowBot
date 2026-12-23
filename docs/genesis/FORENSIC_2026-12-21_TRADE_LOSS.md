# Forensik: fehlende Trades MNQH7 am 21.12.2026 (14:54–14:55 UTC)

Stand: 2026-12-23 · nur lesend untersucht (keine Marktdaten verändert, ATAS nicht berührt) · Konto-/Verbindungskennungen in Zitaten geschwärzt (`***`).

## 1. Ergebnis in einem Satz

**Ursache BELEGT:** ATAS wurde um 14:54:37,8 UTC regulär geschlossen (Schließen mit Speichern-Dialog, kein Absturz) und um 14:54:44,9 UTC neu gestartet. Recorder und Bridge liefen in ATAS und hatten zwischen **14:54:41,2517895Z** (letzter Trade vor dem Schließen) und **14:55:19,4082359Z** (erster Live-Trade nach dem Neustart) keine Daten. Das sind 38,16 s ohne einen einzigen Trade, **4.167 Trades / 4.423 Kontrakte**. Dass die Lücke **dauerhaft und unsichtbar** blieb, ist ein **Code-Defekt** im Recorder/TickStore: Nach dem Start lädt der Recorder nur Lücken über 120 s nach, und der Merger meldet nur Lücken über 60 s. Die Datei steht deshalb auf `complete` mit 100 % Abdeckung. Die Duplikat-Entfernung im Merger hat damit **nichts** zu tun.

Korrektur der Ausgangsangaben (auch in Hindsight steht noch „4.193 Trades, Burst um 14:54:53Z“):

| Angabe im Auftrag | Gemessen |
|---|---|
| 4.193 Trades | 4.167 Trades (+2 Randtrades bei 14:30:00,00006, siehe §5.7; netto 4.165) |
| ~4.421 Kontrakte | 4.423 Kontrakte (Buy 2.197 / Sell 2.226) |
| „ca. 14:54:53–14:55:02“ | 14:54:41,2906136Z … 14:55:19,3806500Z, also ein durchgehender Block |
| ~1,1 % Volumen | 1,10 % des 30-Min-Fensters 14:30–15:00 (400.599). Am ganzen Tag 0,18 % (2.482.580) |
| API-Datei `…_20261223T041426Z.ndjson` | gibt es für den 21.12. nicht. Verwendet wurde `ticks_MNQ_20261221T143000Z_20261221T150000Z_20261223T041412Z.ndjson`. Die vier Abrufe 040834Z/040847Z/041339Z/041412Z sind byte-identisch (SHA-256 `805b7253…`). |

## 2. Quellen

| Quelle | Inhalt / Befund |
|---|---|
| `D:\FOB-Ticks\MNQH7\2026-12-21.jsonl.gz` + `.meta.json` | 2.276.113 Trades, Status `complete`, `Gaps: []`, Duplicates 1, Conflicts 0, Unsorted 0, BrokenLines 0. Quellen: `tagesdatei` 1.948.937 + 4 × `hist-20261222T0350…` (92.277 + 104.872 + 124.128 + 5.900). Summe der Quellen = Count + 1 Duplikat. |
| `D:\FOB-Ticks\MNQH7\parts\` | Für den 21.12. sind keine Teil-Dateien mehr vorhanden (zusammengeführt). Nur noch `2026-12-23`. |
| `recorder-status.json` | enthält nur den aktuellen Stand (23.12.), keinen Verlauf. Für den 21.12. ohne Aussagekraft. |
| API-Probe 14:30–15:00Z (`cont_check_20261223.json`) | 377.313 Ticks, 400.599 Kontrakte, `ticksInTimeOrder: true`, `cumulativeWithoutTicks: 0`, `isReplay: false` |
| ATAS-Logs `app_20261221.log`, `app_2026122120261221.log`, `app_20261222.log` (Ortszeit = UTC+1) | Schließen, Neustart, Verbindungsaufbau, Nachlade-Anfragen des Recorders |
| Bridge `D:\FOB-Forward\atas-capture\20261221-055153\source-3..7.ndjson` | Format der Trade-Zeilen: `{"type":"trade","seq","t"(Börsenzeit),"r"(Empfangszeit),"p","v","d"}`. source-4 = MNQH7 M1 vor dem Neustart, source-7 = MNQH7 M1 nach dem Neustart (`startedUtc 14:55:19.6580257Z`). source-3/5/6 = weitere MNQ-Charts, alle enden ebenfalls um 14:54:41. `A:\Projects\FOB-atas-bridge\artifacts\atas-capture\` hat keine Aufzeichnung vom 21.12. |
| Code | `FobTickRecorder.cs` (aktuell 1.3.3; am 21.12. lief laut ATAS-Log **1.3.0**), `TickStorage.cs`, `TickDayMerger.cs`, `TickPartWriter.cs`, Git-Historie (20731f02 → 49f647db) |

## 3. Zeitachse (UTC, aus den ATAS-Logs mit −1 h umgerechnet)

| UTC | Ereignis | Beleg |
|---|---|---|
| 14:53:42–14:53:47 | zwei UI-Hänger von je ~2 s (`iFreezeWatchdog`) | app_20261221.log. Die Minute 14:53 ist trotzdem 100 % identisch mit der API. |
| 14:54:37,803 | `OnClosing with ShutdownState: None`, d. h. Schließen des Programms wurde angefordert | app_20261221.log |
| 14:54:41,055 | Dialog „Arbeitsbereich speichern … 1 aktive Chartstrategie“, `User response: True` | ebd. |
| 14:54:41,40 | Chartstrategie gestoppt, „Disconnecting all connectors…“ | ebd. |
| **14:54:41,2517895** | **letzter Trade im TickStore** (Empfang ≈ 14:54:41,39) | Tagesdatei |
| 14:54:41,094 / 41,119 | letzter Trade der Bridge-Instanzen (source-4 / source-3) | Bridge |
| 14:54:41,69 | Rithmic-Verbindung getrennt | app_20261221.log |
| 14:54:44,86 | neuer ATAS-Prozess `Started v8.0.16.385` (schreibt in `app_2026122120261221.log`, weil der alte Prozess sein Log noch geöffnet hatte, letzte Zeile 14:54:44,72) | app_2026122120261221.log |
| 14:55:07,37 | Verbindungen werden aufgebaut. ATAS Sim lehnt MNQH7-Marktdaten ab („Access denied“). | ebd. |
| 14:55:13,685 / 13,964 | Rithmic verbunden / `Subscribing MNQH7@CME for Prints…` | ebd. |
| 14:55:14,009 | ATAS-intern: „missing data from 14:55:07 to 14:55:13 – Patching the gap“ (eigene Chart-Datenwiederherstellung, nicht der Recorder) | ebd. |
| **14:55:19,4082359** | **erster Live-Trade im TickStore nach dem Neustart** | Tagesdatei |
| 14:55:19,658 | neue Bridge-Sitzung `startedUtc` (erster Bridge-Trade 14:55:19,528) | source-7 |
| danach | **keine** Anfrage „cumulative trades … from FOB Tick-Recorder“ mehr am 21.12. Zum Vergleich: am 22.12. 03:50Z fragt der Recorder nach dem ATAS-Start 18:31:52→22:00 in 4 Stücken an, genau die 4 hist-Quellen in der meta.json. | app_2026122120261221.log / app_20261222.log |

## 4. Vergleich je Sekunde 14:54:30–14:55:30 UTC (Börsenzeit)

Bridge = source-4 (vor dem Neustart) + source-7 (danach), Instrument MNQH7. Δ = API − TickStore.

| Sekunde | API Trades | API Vol | TickStore Trades | TickStore Vol | Bridge Trades | Bridge Vol | Δ Trades | Δ Vol |
|---|---|---|---|---|---|---|---|---|
| 14:54:30 | 124 | 124 | 124 | 124 | 124 | 124 | 0 | 0 |
| 14:54:31 | 105 | 108 | 105 | 108 | 105 | 108 | 0 | 0 |
| 14:54:32 | 67 | 67 | 67 | 67 | 67 | 67 | 0 | 0 |
| 14:54:33 | 89 | 93 | 89 | 93 | 89 | 93 | 0 | 0 |
| 14:54:34 | 65 | 69 | 65 | 69 | 65 | 69 | 0 | 0 |
| 14:54:35 | 115 | 132 | 115 | 132 | 115 | 132 | 0 | 0 |
| 14:54:36 | 60 | 60 | 60 | 60 | 60 | 60 | 0 | 0 |
| 14:54:37 | 137 | 144 | 137 | 144 | 137 | 144 | 0 | 0 |
| 14:54:38 | 149 | 151 | 149 | 151 | 149 | 151 | 0 | 0 |
| 14:54:39 | 42 | 43 | 42 | 43 | 42 | 43 | 0 | 0 |
| 14:54:40 | 136 | 138 | 136 | 138 | 136 | 138 | 0 | 0 |
| 14:54:41 | 152 | 167 | 18 | 18 | 7 | 7 | 134 | 149 |
| 14:54:42 | 47 | 47 | 0 | 0 | 0 | 0 | 47 | 47 |
| 14:54:43 | 82 | 83 | 0 | 0 | 0 | 0 | 82 | 83 |
| 14:54:44 | 48 | 48 | 0 | 0 | 0 | 0 | 48 | 48 |
| 14:54:45 | 77 | 82 | 0 | 0 | 0 | 0 | 77 | 82 |
| 14:54:46 | 67 | 69 | 0 | 0 | 0 | 0 | 67 | 69 |
| 14:54:47 | 81 | 89 | 0 | 0 | 0 | 0 | 81 | 89 |
| 14:54:48 | 57 | 57 | 0 | 0 | 0 | 0 | 57 | 57 |
| 14:54:49 | 91 | 103 | 0 | 0 | 0 | 0 | 91 | 103 |
| 14:54:50 | 112 | 120 | 0 | 0 | 0 | 0 | 112 | 120 |
| 14:54:51 | 41 | 44 | 0 | 0 | 0 | 0 | 41 | 44 |
| 14:54:52 | 71 | 72 | 0 | 0 | 0 | 0 | 71 | 72 |
| 14:54:53 | 249 | 256 | 0 | 0 | 0 | 0 | 249 | 256 |
| 14:54:54 | 181 | 189 | 0 | 0 | 0 | 0 | 181 | 189 |
| 14:54:55 | 146 | 166 | 0 | 0 | 0 | 0 | 146 | 166 |
| 14:54:56 | 75 | 83 | 0 | 0 | 0 | 0 | 75 | 83 |
| 14:54:57 | 91 | 96 | 0 | 0 | 0 | 0 | 91 | 96 |
| 14:54:58 | 49 | 49 | 0 | 0 | 0 | 0 | 49 | 49 |
| 14:54:59 | 195 | 223 | 0 | 0 | 0 | 0 | 195 | 223 |
| 14:55:00 | 243 | 278 | 0 | 0 | 0 | 0 | 243 | 278 |
| 14:55:01 | 138 | 142 | 0 | 0 | 0 | 0 | 138 | 142 |
| 14:55:02 | 181 | 199 | 0 | 0 | 0 | 0 | 181 | 199 |
| 14:55:03 | 82 | 88 | 0 | 0 | 0 | 0 | 82 | 88 |
| 14:55:04 | 93 | 94 | 0 | 0 | 0 | 0 | 93 | 94 |
| 14:55:05 | 170 | 188 | 0 | 0 | 0 | 0 | 170 | 188 |
| 14:55:06 | 123 | 125 | 0 | 0 | 0 | 0 | 123 | 125 |
| 14:55:07 | 88 | 91 | 0 | 0 | 0 | 0 | 88 | 91 |
| 14:55:08 | 140 | 144 | 0 | 0 | 0 | 0 | 140 | 144 |
| 14:55:09 | 173 | 183 | 0 | 0 | 0 | 0 | 173 | 183 |
| 14:55:10 | 101 | 102 | 0 | 0 | 0 | 0 | 101 | 102 |
| 14:55:11 | 115 | 118 | 0 | 0 | 0 | 0 | 115 | 118 |
| 14:55:12 | 151 | 161 | 0 | 0 | 0 | 0 | 151 | 161 |
| 14:55:13 | 133 | 135 | 0 | 0 | 0 | 0 | 133 | 135 |
| 14:55:14 | 62 | 62 | 0 | 0 | 0 | 0 | 62 | 62 |
| 14:55:15 | 60 | 62 | 0 | 0 | 0 | 0 | 60 | 62 |
| 14:55:16 | 65 | 69 | 0 | 0 | 0 | 0 | 65 | 69 |
| 14:55:17 | 66 | 67 | 0 | 0 | 0 | 0 | 66 | 67 |
| 14:55:18 | 66 | 67 | 0 | 0 | 0 | 0 | 66 | 67 |
| 14:55:19 | 46 | 46 | 23 | 23 | 14 | 14 | 23 | 23 |
| 14:55:20 | 53 | 53 | 53 | 53 | 53 | 53 | 0 | 0 |
| 14:55:21 | 115 | 122 | 115 | 122 | 115 | 122 | 0 | 0 |
| 14:55:22 | 148 | 166 | 148 | 166 | 148 | 166 | 0 | 0 |
| 14:55:23 | 155 | 157 | 155 | 157 | 155 | 157 | 0 | 0 |
| 14:55:24 | 274 | 332 | 274 | 332 | 274 | 332 | 0 | 0 |
| 14:55:25 | 161 | 167 | 161 | 167 | 161 | 167 | 0 | 0 |
| 14:55:26 | 153 | 156 | 153 | 156 | 153 | 156 | 0 | 0 |
| 14:55:27 | 146 | 150 | 146 | 150 | 146 | 150 | 0 | 0 |
| 14:55:28 | 421 | 519 | 421 | 519 | 421 | 519 | 0 | 0 |
| 14:55:29 | 231 | 237 | 231 | 237 | 231 | 237 | 0 | 0 |
| **Summe** | **7.154** | **7.652** | **2.987** | **3.229** | **2.967** | **3.209** | **4.167** | **4.423** |

Aufteilung der Lücke (Börsenzeit. Die lokale Uhr liegt laut Bridge `r − t` im Median 0,14 s vor der Börsenzeit):

- **A, ATAS geschlossen bzw. noch nicht verbunden** (14:54:41,25 → ~14:55:13,82): 3.809 Trades / 4.057 Kontrakte.
- **B, verbunden und abonniert, Recorder aber noch nicht gestartet** (~14:55:13,82 → 14:55:19,41): 358 Trades / 366 Kontrakte.

## 5. Hypothesen

### 5.1 Überlast des Live-Feeds: **WIDERLEGT**
- Bridge-Latenz `r − t` für 14:53:30–14:54:41 in allen vier Instanzen: Median 0,137–0,141 s, p95 ≤ 0,164 s, Maximum ≤ 0,201 s. Kein Anstieg vor dem Abbruch.
- Bridge-Heartbeats: Warteschlange 0–3, keine Trade-Drops (nur `offline_dom/bbo`-Zähler).
- Bis 14:54:41,25 stimmen TickStore und Bridge in jeder Sekunde **exakt** mit der API überein. Überlast würde die Daten ausdünnen. Hier gibt es dagegen einen harten Block mit null Trades, der zeitgleich mit dem Programmende beginnt.
- Die UI-Hänger um 14:53:42–47 haben nichts gekostet: Die Minute 14:53 ist identisch.

### 5.2 ATAS-Neustart: **BELEGT**
- Das Schließen ist im Log belegt: OnClosing 14:54:37,8, Speichern-Dialog mit Antwort Ja um 14:54:41,06, Trennung 14:54:41,4–41,7, neuer Prozess 14:54:44,86. Der letzte und der erste gespeicherte Trade liegen exakt an diesen Ereignissen.
- Eine zweite, unabhängige Aufzeichnung zeigt dieselbe Lücke: Alle Bridge-Dateien enden um 14:54:41, und die neue Bridge-Sitzung startet um 14:55:19,658.
- Es war ein geordnetes Schließen über das Programmfenster, **kein Absturz**. Ob eine Person oder ein Skript den Dialog bestätigt hat, lässt sich aus dem Log nicht feststellen. Hindsight vermerkt „nicht durch Claude“ (ungeprüft).

### 5.3 Wiederherstellung nach dem Neustart (Recorder-Nachladen per CumulativeTradesRequest): **BELEGT als Grund, dass die Lücke blieb**
- Nach dem Neustart steht im ATAS-Log **keine einzige** Nachlade-Anfrage des Recorders. Beim Neustart am 22.12. sind solche Anfragen dagegen im Log zu sehen.
- Code (1.3.0 und unverändert 1.3.3), `TickStorage.PlanBackfill`:
  `if ((stop - lastKnown).TotalSeconds > toleranceSeconds) wanted.Add((lastKnown, stop, "nach letztem Trade"));` mit `toleranceSeconds = 120`.
  Hier ist lastKnown = 14:54:41,25 (Ende der Live-Teildatei) und stop = Startzeit ≈ 14:55:19, also 38 s < 120 s. Es wurde deshalb **nichts geplant**.
- `LiveGap` (ab 1.3.2) hätte es ebenfalls nicht erkannt. Die Schwelle liegt bei 120 s, und ab 1.3.3 wird `_lastLiveUtc = planNow` gesetzt, die Zeit vor dem Start ist also nie Teil einer Live-Lücke.
- Merger `MergeOptions.GapSeconds = 60` und `EdgeToleranceSeconds = 120`: 38 s wird nicht als Lücke geführt, daher `Gaps: []`, `complete` und 100 % Abdeckung. **Eine versteckte Datenlücke.**

### 5.4 Übergang Historie → live: **BELEGT (Teil B, 358 Trades)**
- Ab 14:55:13,96 war MNQH7 abonniert. Recorder und Bridge starten aber erst, wenn der Chart seine Historie fertig berechnet hat (`OnCalculate`, letzte Kerze). Das war ~14:55:19,4–19,7; die Bridge meldet `startedUtc 14:55:19.658`.
- `OnNewTrade` verwirft alles, solange `_live is null` ist (`if (!RecordLive || _live is null …) return;`). Trades in diesem Fenster gehören für ATAS zur Chart-Historie (ATAS hat 14:55:07–14:55:13 selbst nachgeladen). Der Recorder bekommt sie nicht live, und sein Nachlade-Plan endet bei `planNow`.

### 5.5 Fehlerhafte Duplikat-Entfernung im Merger: **WIDERLEGT (für diesen Fall)**
- `TickDayMerger.Combine` fasst nur Trades mit **identischem Zeitstempel** zusammen. Je (Preis, Menge, Aggressor) zählt jede Quelle ihre Trades, übernommen wird das Maximum über die Quellen. Echte gleiche Trades innerhalb einer Quelle bleiben dadurch erhalten (richtiges Design).
- meta: Duplicates 1, Conflicts 0, Unsorted 0, Broken 0. Quellen-Summe = Count + 1. Keine der Quellen berührt 14:54–14:55: Die hist-Teile decken laut ATAS-Log 18:31:52–22:00 ab.
- Ein Fehler beim Entfernen von Duplikaten kann keinen 38-s-Block mit null Trades erzeugen. Außerdem hat die Bridge, die keinen Merger hat, exakt dieselbe Lücke.
- **Latentes Risiko (MIT ECHTEN DATEN GEPRÜFT):** Live- und Historien-Zeitstempel sind bei ~22 % der Trades nicht identisch (siehe 5.7). Überlappen sich Live- und hist-Teile, erkennt `Combine` diese Trades **nicht** als Duplikate und zählt sie doppelt (als Conflict). Die Überlappung entsteht z. B. bei `LiveGap` [prev, t] und „nach letztem Trade“ ab lastKnown. Das betrifft diesen Fall nicht, sollte aber mitbehoben werden.

### 5.6 Zusammenführen mehrerer Dateien: **WIDERLEGT**
- Die Lücke steckt schon in der `tagesdatei`, also in der Live-Aufzeichnung. Der Merge vom 22.12. 03:50Z hat nur Daten nach 18:31:52 ergänzt.
- `Source` überspringt rückwärts laufende Zeilen. Unsorted = 0, also ist dabei nichts verloren gegangen.
- `TickPartWriter.Add` verwirft Trades, die älter als der zuletzt geschriebene sind (`Older`). Nach dem Neustart beginnt aber ein neuer Writer, deshalb nicht ursächlich.

### 5.7 Unterschiedliche Zeitbasis (Börsenzeit vs. Empfangszeit): **WIDERLEGT als Ursache**
- Gespeichert wird Börsenzeit (`trade.Time`), wie in der API.
- In den Bereichen, die zueinander passen, ist die Reihenfolge (Preis, Menge, Seite) identisch: 373.146 Trades. Beim Zeitstempel sind 289.538 exakt gleich, der Rest liegt 0,001–1,0 ms **hinter** der API (Median 0,26 ms).
- Muster: Die API gibt alle Einzelticks eines kumulierten Trades mit **einem** Zeitstempel aus (z. B. 4 × .0055078), live kommen sie einzeln (.0056516/.0056524). Eine Verschiebung von höchstens 1 ms erklärt keine 38 s.
- Randeffekt: Zwei TickStore-Trades bei 14:30:00,0000632 liegen in der API vor 14:30:00 und fehlen deshalb im API-Fenster. Ansonsten hat der TickStore im Fenster nichts zusätzlich.

### 5.8 Vergleichbarkeit API / Recorder / Bridge: **BELEGT vergleichbar**
- Recorder vs. API: identische Trade-Sequenz außerhalb der Lücke (s. o.).
- Bridge vs. API: 14:53:30–14:54:41,09 sind 9.383 von 9.383 Trades identisch, 14:55:19,53–14:56:30 sind 14.042 von 14.042 identisch. Zeitstempel exakt gleich bei 83 %, sonst Sub-Millisekunden-Abweichung.
- Die API (Endloskontrakt „MNQ“, an diesem Tag = MNQH7, unbereinigt) ist damit eine gültige Referenz für den Monatskontrakt-Store.

## 6. Weitere Lücken desselben Tages mit gleichem Muster (NICHT gegen die API geprüft, nur Indiz)

Lücken ≥ 15 s in der Tagesdatei 21.12.:

| Lücke (UTC) | Dauer | zeitgleiches ATAS-Ereignis |
|---|---|---|
| 04:44:05,83 → 04:45:00,28 | 54,5 s | ATAS geschlossen 04:44:06,6, neu gestartet 04:44:10 (Rithmic erst 04:45:29 verbunden, woher die Trades ab 04:45:00 kamen, ist OFFEN) |
| 05:21:00,18 → 05:21:52,32 | 52,1 s | ATAS geschlossen 05:21:01, Rithmic wieder verbunden 05:21:51,6 |
| 08:39:22,26 → 08:39:37,96 | 15,7 s | Wechsel des Arbeitsbereichs „BOT“ → „Trading321“ (08:39:13–24, Charts neu geladen, Indikatoren neu gestartet), **kein** Prozessneustart |
| 14:54:41,25 → 14:55:19,41 | 38,2 s | dieser Bericht |

Alle liegen unter 60 s (Merger) bzw. 120 s (Nachladen). Jeder Neustart des Recorders, ob durch ATAS-Neustart, Wechsel des Arbeitsbereichs oder Neuladen des Charts, hinterlässt eine solche unsichtbare Lücke. Ob die drei weiteren Lücken echte Verluste sind, ist erst mit einem API-Abruf dieser Fenster entschieden (**DATEN FEHLEN**).

## 7. Behebungsvorschlag (Code)

1. **Nachladen beim Start ohne Mindestdauer** (`TickStorage.PlanBackfill`): Für „nach letztem Trade“ innerhalb desselben Handelstages `toleranceSeconds` auf 0 setzen oder auf 1–2 s und nur in der Handelszeit. Der Bereich sollte mit kleiner Überlappung angefragt werden (lastKnown − 2 s), siehe Punkt 4.
2. **Lücke bis zum ersten Live-Trade schließen** (`FobTickRecorder.OnNewTrade`): Beim **ersten** Live-Trade nach `Start()` immer `BackfillRange(lastKnownVorStart, ersterLiveTrade)` einplanen. Das deckt Teil B ab, egal wie lang er ist. `_lastLiveUtc` sollte auf den letzten gespeicherten Trade gesetzt werden statt auf `planNow`.
3. **Unterbrechungen sichtbar machen** (`TickDayMerger`): Start und Ende des Recorders als Marker in die Teil-Dateien schreiben (oder aus der Teil-Dateigrenze `live-*` ableiten). Jede Unterbrechung, die nicht durch hist abgedeckt ist, kommt als Lücke `"Unterbrechung"` in `Gaps`, egal wie lang. `GapSeconds` sollte zusätzlich vom Handelsabschnitt abhängen, z. B. 5 s in London/NY statt pauschal 60 s. Ein Tag mit unbelegter Unterbrechung darf nicht `complete` sein.
4. **hist hat Vorrang statt Vereinigung**: Für den von einer hist-Antwort abgedeckten Bereich [from, to) gelten ausschließlich die hist-Trades, die Live-Trades darin werden verworfen. Nur so werden doppelte Zählungen vermieden, denn Live- und hist-Zeitstempel weichen bei ~22 % der Trades um ≤ 1 ms ab. Die Duplikat-Erkennung über identische Zeitstempel reicht dafür nicht. Die hist-Datei muss dafür ihre angefragten Grenzen mitführen, z. B. im Dateinamen oder in einer Kopfzeile.
5. **Reparatur 21.12.** (Freigabe nötig, D:\FOB-Ticks bleibt hier unberührt): Der fehlende Block 14:54:41,2906136–14:55:19,3806500 liegt vollständig und geprüft in der API-Probe vor (4.167 Trades, die Nachbar-Trades auf beiden Seiten sind identisch). Er lässt sich über einen kontrollierten Reparatur-Merge mit „hist hat Vorrang“ einfügen. Danach alle Tage auf Lücken von mindestens 5 s in London/NY prüfen, gegen die ATAS-Ereignisse aus dem Log abgleichen und die API vergleichen lassen.
6. **Regressionstests**: (a) Neustart mit 38-s-Lücke muss ein Nachladen auslösen. (b) Live-Start nach Abonnieren muss den Bereich [lastKnown, ersterLive] planen. (c) Merge aus Live-Teil und hist-Teil, deren Zeitstempel um 0,1–1 ms abweichen, darf nicht doppelt zählen. (d) Eine Unterbrechung unter 60 s erscheint in `Gaps`.

## 8. Einstufung

| Aussage | Status |
|---|---|
| Lücke 14:54:41,25–14:55:19,41, 4.167 Trades / 4.423 Kontrakte | MIT ECHTEN DATEN GEPRÜFT |
| Ursache: ATAS-Schließen und Neustart | MIT ECHTEN DATEN GEPRÜFT (Log + Bridge + TickStore) |
| Lücke blieb, weil Nachladen erst ab 120 s und Lückenmeldung erst ab 60 s greift | IMPLEMENTIERT (Codebefund in 1.3.0 und 1.3.3) + Log ohne Nachlade-Anfrage |
| Fehler im Merger beim Entfernen von Duplikaten oder beim Zusammenführen | NICHT BESTÄTIGT (widerlegt) |
| Risiko doppelter Zählung bei Überlappung von Live und hist | Zeitbasis MIT ECHTEN DATEN GEPRÜFT, Auswirkung nicht beobachtet |
| Weitere Lücken am 21.12. (04:44, 05:21, 08:39) | DATEN FEHLEN (API-Abgleich offen) |
| Auslöser des Schließens (Person oder Skript) | OFFEN |
