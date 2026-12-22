# Forward-Import v2 – Zusatzbewertung über mehrere Aufnahmedateien

Stand: 22.12.2026 · Version `forward-ingest-v2.0` · nur Simulation/Datenprüfung, keine Orders, keine Broker-Verbindung.

## Problem

Ein Handelstag kann aus mehreren Aufnahmedateien bestehen: Jeder Neustart von ATAS, Chart, Strategie oder Backend beginnt
eine neue Bridge-Datei (`<captureRoot>/<run>/source-<n>.ndjson`) bzw. eine neue Recorder-Teildatei
(`D:\FOB-Ticks\<Kontrakt>\parts\<Tag>\live-*.jsonl`). Der eingefrorene Import (v1, `OrderflowV2Service.Forward.cs`,
`ForwardIngest`) wertet je Session genau **eine** Quelldatei aus (die mit den meisten Trades). Deshalb galten London und
New York vom 21.12.2026 als „unvollständig (erst ab 08:39:37 / 14:55:19 UTC)“, obwohl die Daten über zwei Dateien
vorhanden sind.

## v1 und v2

| | v1 (eingefroren) | v2 (Zusatzbewertung) |
|---|---|---|
| Code | `Forward.cs` (`ForwardIngest`, `FwdCoverage`) – unverändert | `Services/Research/ForwardIngestV2.cs`, `TickStore/TickSequenceMerger.cs` |
| Quellen je Session | eine Datei | alle Rohstrom-Dateien aller Mitschnitte, die das Fenster berühren |
| Ergebnis | `ledger.json` im zentralen Register (first-close-wins) | `%APPDATA%\FOB\forward-ingest-v2.json` (eigene Datei) |
| Wirkung | **maßgeblich** für Gate T, Kontostart, Konto, P1-Shadow | keine – reine, transparent ausgewiesene Bewertung |

v2 liest das Register nur (FileShare.ReadWrite) und weist dessen SHA256 vor und nach der Berechnung aus
(`registerUnchanged`). Eine Session, die v2 anders bewertet als v1, steht als **„abweichend“** mit Begründung in der
Datei, in der API und im Dashboard. Eine Übernahme von v2-Ergebnissen in das Register ist **nicht** vorgesehen; das wäre
eine eigene, ausdrücklich freizugebende Entscheidung (neues Register/neue Version, nicht rückwirkend).

## Regeln (v2.0)

1. **Dateiauswahl** wie v1: `hello.instrument` beginnt mit `MNQ`, `hello.tickSize` = 0,25 (Rohstrom Scale 1). Gruppierte
   Charts zählen nie. Eine Datei gehört zur Session, wenn ihr erster/letzter Trade das Fenster [Start, Ende) berührt.
2. **Trades** wie v1: nur `type=trade`, nur live (Empfang `r` vorhanden und `r − t ≤ 30 s`), Marktzeit `t` als UTC.
3. **Zusammenführen**: k-Wege-Merge nach Marktzeit, streamend (keine Datei wird ganz geladen).
4. **Duplikate**: gleiche Bridge-`sessionId` und gleiche `seq` → derselbe Datensatz (z. B. Backend-Neustart, ATAS-Instanz
   schreibt in neue Datei weiter). Sonst multiset-genau nach (Zeit, Preis, Menge, Aggressor): aus einer weiteren Datei
   zählt nur, was über die Anzahl gleicher Trades in der Basis hinausgeht – legitime gleiche Trades innerhalb einer Datei
   bleiben erhalten. **Konflikt** = Zeitstempel, an dem mehrere Dateien Trades haben, aber keiner übereinstimmt
   (Duplikaterkennung dort unsicher, wird rot markiert).
5. **Unsortiert**: eine Zeile, deren Marktzeit vor der vorherigen derselben Datei liegt, wird gezählt und übersprungen (wie v1).
6. **Unlesbar/abgeschnitten**: jede Zeile ohne schließende Klammer bzw. ein Trade ohne lesbare Zeit/Preis/Menge wird
   gezählt; ist es die letzte Zeile der Datei, heißt sie „abgeschnittene letzte Zeile“ (typisch bei beendetem Prozess).
   Gezählt werden alle Zeilentypen (auch `cum`/`dom`), nicht nur Trades.
7. **Vollständig** – dieselbe Grenze wie v1 (`FwdCoverage`), nur auf dem zusammengeführten Strom: erster Trade ≤ Start + 60 s,
   letzter ≥ Ende − 60 s, keine Lücke > 60 s.
8. **Lücke** = mehr als 60 s ohne Trade im zusammengeführten Strom (von keiner Datei abgedeckt). **Übergang** = Zeit
   zwischen dem letzten Trade einer Datei und dem ersten der nächsten (ohne Überschneidung); Übergänge ≤ 60 s sind
   keine Lücke, werden aber immer mit Dauer ausgewiesen. **Überschneidung** = Zeitraum, den zwei Dateien gemeinsam abdecken.
9. **Abdeckung** = Minuten mit mindestens einem Trade / Minuten des Fensters (wie v1 `Minutes/Expected`).
10. **Fingerabdruck** wie v1 (`FwdFingerprint`). Zusätzlich rechnet v2 den v1-Fingerabdruck aus der v1-Quelldatei nach
    (`v1Reproduced`); stimmt er nicht, hat sich die Datei seit dem v1-Import verändert (rot markiert).

Sessions: alle beendeten Sessions ab Freeze (`config/propfirms/lucid-forward.json`, nur gelesen), Sessionende + 5 min
vorbei, ohne Börsenschließtage. Sessions ohne berührende Datei erscheinen als „keine Daten“.

## Bedienung

- `GET /api/forward/v2/compare` – gespeicherter Stand (read-only). Fehlt die Datei: `exists=false` mit Hinweis.
- `POST /api/forward/v2/run` – nur von localhost; rechnet und schreibt ausschließlich `forward-ingest-v2.json`
  (atomar über `.tmp`). Pfad überschreibbar mit `ForwardIngestV2:Output`. Schreiben nach `ledger.json` oder
  `forward-register.json` wird verweigert.
- Dashboard: Ergebnisse → Vorwärtstest → Tabelle **„Import v2 (Zusatzbewertung)“** (Tag, Session, v1 maßgeblich, v2,
  Unterschied, Lücken, Übergänge, Dateien; Tooltip mit Gründen) und Knopf „v2 neu berechnen“.
- Recorder-Teile: `TickPartsReader.ReadMerged(partDir | root, contract, day)` liefert denselben Merger für
  `parts/<Tag>/live-*.jsonl` (überlappende Teile, Duplikate, abgeschnittene letzte Zeile einer noch beschriebenen Datei).
  Nur lesend; Zusammenführen/Löschen der Teile bleibt `TickDayMerger`.

## Echtprüfung 21.12.2026 (Capture `D:\FOB-Forward\atas-capture`)

| Session | v1 | v2 | Dateien | Übergang | Lücken > 60 s | Trades v1 → v2 | Minuten v1 → v2 |
|---|---|---|---|---|---|---|---|
| London 08:00–11:00 | unvollständig (erst ab 08:39:37) | vollständig | `20261221-055153/source-1` + `source-4` | 08:39:22.264 → 08:39:37.964 = 15,7 s | keine | 56 769 → 76 193 | 141 → 180 / 180 |
| New York 14:30–17:00 | unvollständig (erst ab 14:55:19) | vollständig | `20261221-055153/source-4` + `source-7` | 14:54:41.094 → 14:55:19.528 = 38,4 s | keine | 658 090 → 989 483 | 125 → 150 / 150 |

Beide v1-Fingerabdrücke wurden aus den v1-Quelldateien exakt reproduziert (`179A4D47BB7616C5`, `32199757CB459CD1`).
0 Duplikate, 0 Überschneidungen, 0 unsortierte Zeilen, 0 nicht-live Trades. `source-4` endet mit einer abgeschnittenen
`cum`-Zeile (ATAS-Prozess beendet 14:54:41), kein Trade betroffen. Abgleich mit `LUECKEN-2026-12-21.md`: Lücke 3
(15,7 s) identisch; Lücke 4: Dauer 38,4 s identisch mit dem Bridge-Nachtrag dort, letzter Bridge-Trade laut Datei
14:54:41.094 (die Notiz nennt 14:54:41.119).

## Grenzen

- Duplikaterkennung über Dateien verschiedener Bridge-Sessions beruht auf exakt gleichen Zeitstempeln (100 ns). Liefert ein
  Neustart dieselben Trades mit anderen Zeitstempeln, erscheinen sie doppelt; das wird als Konflikt sichtbar, aber nicht
  automatisch aufgelöst.
- Eine Lücke < 60 s ist nach v1-Regel „lückenlos“, die Trades darin fehlen trotzdem (15,7 s bzw. 38,4 s am 21.12.).
- Die Live-Prüfung (`r − t ≤ 30 s`) gilt wie in v1 je Trade; ob ATAS-Historie Lücken nachträglich füllt, wird nicht geprüft.
- SHA256 der Quelldateien ist ein Schnappschuss; wachsende Dateien (laufende Aufnahme) ändern ihn.
- v2 bewertet nur Datenvollständigkeit, keine Signale, keine Kontowirkung.
