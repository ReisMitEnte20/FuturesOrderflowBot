# FOB Depth-Recorder (nur lesend)

**Stand: Version 1.0.0. Gebaut und offline getestet, NICHT installiert, lief noch nie in ATAS.** Was hier über das Verhalten
von ATAS steht, stammt aus Metadaten und IL der installierten ATAS-Bibliotheken. Im laufenden ATAS ist nichts davon beobachtet.

**Nachprüfung 26.12.2026:**
- Im ATAS-Indikatorordner liegt keine `FobDepthRecorder.dll`, unter dem Tick-Ordner gibt es keinen `depth`-Ordner.
- Neu: Offline-Prüfer `research/data-engine/depth_check.py` und eine getrennte Auswertung für später genehmigte Replay-Dateien,
  `depth_replay_eval.py`. Machbarkeit und Entscheidungsvorlage: `docs/genesis/DOM_HISTORIE_MACHBARKEIT.md`.
- **Achtung:** Laut ATAS-Hilfe wirkt Market Replay auf das ganze Plattformfenster („the whole platform window works according to
  the recording time“). Ein Replay-Test darf deshalb nicht im Fenster einer laufenden Live-Aufnahme stattfinden.

Der ATAS-Indikator schreibt ab dem Start das echte L2-Orderbuch (DOM) des Chart-Instruments lokal mit. Daraus soll später ein
Warteschlangen- bzw. Limit-Fill-Modell entstehen.

- **Nur lesend:** keine Orders, kein Konto, kein Netzwerk.
- **Keine ATAS-Konfiguration:** Er liest nichts davon, auch nicht `Connectors.cnf`. Konto-, Verbindungs- und Brokernamen
  schreibt er nicht.
- **Tick-Recorder unberührt:** Der FOB Tick-Recorder (1.3.3) läuft unverändert weiter. Trades stehen hier als eigener Strom
  in den Depth-Dateien.
- **Daten gehören nie ins Repo.**

## Was gespeichert wird (eine Uhr)

Jeder Datensatz trägt zwei Zeiten:
- `recv`: lokale Empfangszeit in UTC, als 100-ns-Ticks. Es gibt eine Uhr für alle Datensätze, und sie läuft nie rückwärts. Springt
  die PC-Uhr zurück, wird der Wert angehoben und als `clockBackSteps` gezählt.
- `atas`: die Zeit laut ATAS, wo ATAS eine liefert.

| Datensatz | Inhalt | Quelle |
|---|---|---|
| DEPTH | Seite, Preis, Menge (absolut, 0 = Ebene entfernt), Änderungsart (add/update/delete/same/delete_unknown, aus dem Spiegel des Recorders), Paket-Ende | `MarketDepthsChanged` (ein ATAS-Paket = ein Aufruf) |
| SNAPSHOT | vollständiges Buch mit allen Ebenen, die ATAS liefert, Grund, Abweichung Spiegel ↔ ATAS (`mismatch`, -1 = nicht verglichen) | `MarketDepthInfo.GetMarketDepthSnapshot()` |
| TRADE | Aggressor (Kauf/Verkauf/unbekannt), Preis, Menge. Eigener Strom, abschaltbar | `OnNewTrades` (nur `DataType = Trade`, Menge > 0) |
| BBO | Seite, Preis, Menge. Abschaltbar | `OnBestBidAskChanged` |
| GAP | Grund, Beginn `since` (letztes Ereignis davor, 0 = unbekannt), Zahl verworfener Ereignisse | Recorder |
| HEARTBEAT | alle 5 s: ATAS-Zeit, Ebenen im Spiegel, Anzahl DEPTH/TRADE seit dem letzten | Recorder |

**Snapshots:**
- Wann: beim Start, an jedem Dateianfang, nach Lücke, Anbieterwechsel oder Speicherpause. Dazu alle N Minuten (Standard 5),
  jeweils mit dem ersten Orderbuch-Paket nach Ablauf.
- Reihenfolge: Ein Snapshot steht **vor** den Änderungen seines Pakets. L2-Änderungen sind absolute Mengen. Deshalb stimmt das
  Buch beim Lesen, egal ob ATAS das Paket schon in den Snapshot übernommen hat.
- Kein Buch von ATAS: Dann steht „nicht verfügbar“ im Datensatz, und der Recorder versucht es alle 10 s erneut. Ebenen werden
  nie erfunden.

**Lücken:**
- Auslöser:
  - mehr als 30 s ohne Orderbuch-Änderung (einstellbar 5–600 s)
  - Anbieterwechsel (`OnDataProviderChanged`, z. B. nach einer Wiederverbindung)
  - Speicherpause oder Schreibfehler
  - 10 min ganz ohne Daten (die Datei wird dann abgeschlossen)
- Nach jeder Lücke folgt ein neuer Snapshot.
- Die Lücke wird erst geschrieben, wenn wieder Daten kommen. `since` markiert ihren Beginn rückwirkend.

**Kopf jeder Datei (JSON):**
- Instrument, Kontrakt, Börse und TickSize, genau wie `InstrumentInfo` sie meldet
- Modus (live/replay/unknown) und Wiedergabe-Zeitraum
- Rotation, Handelstag, Snapshot-Minuten, Lücken-Schwelle
- Ebenen beim Öffnen und Qualität

Nicht im Kopf: Konto- und Verbindungsdaten, `ExchangeOrderId`. Market-by-Order (MBO) wird nicht aufgenommen.

**Einstellungen im Indikator:**

| Einstellung | Standard |
|---|---|
| Speicherordner | leer = `<Tick-Ordner>\depth` |
| Vollständiger Snapshot alle N Minuten | 5 (1–60) |
| Neue Datei jede Stunde | an (aus = eine Datei je CME-Handelstag) |
| Lücke ab Sekunden ohne Orderbuch-Änderung | 30 (5–600) |
| Trades mitschreiben | an |
| Best Bid/Ask mitschreiben | an |

## Qualität: fail closed

- **`depthQuality`** kommt nur aus ATAS-Snapshots:
  - `multi_level`: je Seite mindestens 2 Ebenen gesehen
  - `insufficient`: nach dem Anlauf (200 Änderungen oder 2 min) höchstens 1 Ebene je Seite
  - sonst `unknown`
- **`real`** gilt nur bei Modus `live` **und** `multi_level`.
- **Wiedergabe:** Wiedergabe oder ein unbekannter Modus ist nie `real`. Diese Daten landen in einem eigenen Ordner
  `<Kontrakt>_replay`.
- **Warum über die Ebenenzahl:**
  - Market Replay „CandlesAndGeneratedBestPrices“ erzeugt BBO und nur 1 DOM-Ebene je Seite. Das ist kein echtes L2.
  - „TradesAndDepths“ (Ticks + DOM) liefert echte Trades und echte Tiefe.
  - Welcher Replay-Typ läuft, verrät die Indikator-API nicht. Die Namen stehen nur in `OFT.Platform*.dll`.
  - Wiedergabe mit `multi_level` deutet deshalb auf Ticks + DOM hin. Sie bleibt trotzdem getrennt und `real = false`.

## Ablage

```
<Tick-Ordner>\depth\                       (Einstellung „Speicherordner“ leer lassen)
  depth-recorder-<Kontrakt>.lock           eine schreibende Instanz je Kontrakt
  depth-status-<Kontrakt>.json             alle 5 s atomar ersetzt (2. Instanz: …zweite-instanz.json, schreibt sonst nichts)
  <Kontrakt>\<CME-Handelstag>\
    <Kontrakt>_<yyyyMMddTHHmmss>Z_<Sitzung>_<NNN>.fobdepth.part   wird gerade geschrieben
    <Kontrakt>_<yyyyMMddTHHmmss>Z_<Sitzung>_<NNN>.fobdepth        sauber abgeschlossen (fsync, atomar umbenannt)
    <Kontrakt>_<yyyyMMddTHHmmss>Z_<Sitzung>_<NNN>.meta.json       SHA-256, Anzahlen, max. Ebenen, Qualität
```

- **Tick-Ordner:** wie beim Tick-Recorder (`TickRoot.Resolve`), in dieser Reihenfolge:
  1. Umgebungsvariable `FOB_TICKS`
  2. `%APPDATA%\FOB\fob-local.json` → `ticksRoot` (die Datei wird nur gelesen)
  3. `%USERPROFILE%\FOB-Ticks`
- **Keine Störung der Tick-Übersicht:** `<Tick-Ordner>\depth` hat auf oberster Ebene keine `*.meta.json` und kein `parts\`.
  `TickStorage.Overview` zählt den Ordner deshalb nicht als Kontrakt.
- **Kontrakt-Ordner:** wie beim Tick-Recorder.
  - Monatskontrakt, z. B. `MNQH7`
  - Endloskontrakt → `<Name>_endlos`
  - Wiedergabe oder unbekannter Modus → zusätzlich `_replay`
- **Dateiwechsel:** jede Stunde (Standard) oder je CME-Handelstag.
- **Schreiben:** Blöcke gehen jede Sekunde in die Datei (fsync erst beim Abschluss). Nach einem Absturz bleibt die
  `.part`-Datei bis zum letzten vollständigen Block lesbar.
- **Speicherschutz:** wie beim Tick-Recorder (`TickSpace`).
  - Unter 20 GB frei: Warnung.
  - Unter 5 GB frei: Pause. Verworfene Ereignisse werden gezählt und als Lücke gemeldet.
  - Weiter geht es ab 6 GB frei.
  - Gelöscht wird nie etwas.

## Format `fob-depth-1`

- Alles Little-Endian.
- Zeiten: .NET-Ticks (100 ns seit 0001-01-01, UTC).
- Preis und Menge: Ganzzahl × 1e8. Nicht exakt darstellbare Werte bekommen das Flag `inexact`; sie werden nie stillschweigend
  gerundet.

| Teil | Aufbau |
|---|---|
| Vorspann | `"FOBDEPTH"` · u16 Version = 1 · u16 Flags = 0 · u32 Kopflänge n · Kopf-JSON (UTF-8, n Bytes) · u32 CRC32(Kopf) |
| Block | `"FBLK"` · u8 Codec (0 roh, 1 Deflate RFC 1951) · u8 0 · u16 0 · u32 gespeicherte Länge · u32 Rohlänge · u32 Datensätze · u32 CRC32(Blockkopf-Bytes 4..20 + Nutzdaten) · Nutzdaten |
| Datensatz | u8 Typ · u32 Länge L · L Bytes. Unbekannte Typen werden übersprungen. Längere Datensätze sind erlaubt; neue Felder nur hinten anhängen |
| 0x01 DEPTH, 0x02 TRADE, 0x03 BBO | u8 Flags · i64 recv · i64 atas · i64 Preis · i64 Menge (33 B) |
| 0x10 SNAPSHOT | u8 Grund · u8 Flags · i64 recv · i64 atas · u32 nBid · u32 nAsk · i32 mismatch · (nBid + nAsk) × (i64 Preis, i64 Menge): Bids absteigend, danach Asks aufsteigend |
| 0x20 GAP | u8 Grund · i64 recv · i64 since · i64 verworfen (25 B) |
| 0x30 HEARTBEAT | i64 recv · i64 atas · u32 Bid-Ebenen · u32 Ask-Ebenen · u32 DEPTH seit letztem · u32 TRADE seit letztem (32 B) |

**Codes:**
- Flags in DEPTH/TRADE/BBO:
  - Bit 0 Seite (DEPTH/BBO: 0 Bid, 1 Ask); bei TRADE stattdessen Bits 0–1 Aggressor (0 unbekannt, 1 Kauf, 2 Verkauf)
  - Bits 1–3 Änderungsart (DEPTH: 1 add, 2 update, 3 delete, 4 same, 5 delete_unknown)
  - 0x10 Paket-Ende, 0x20 inexact
- Flags in SNAPSHOT: 0x01 kein Buch von ATAS, 0x02 doppelte Preise.
- Snapshot-Gründe: 1 Start, 2 periodisch, 3 nach Lücke, 4 Dateianfang, 5 Anbieterwechsel, 6 nach Pause, 7 Wiederholung.
- Lücken-Gründe: 1 Recorder-Start, 2 keine Orderbuch-Änderungen, 3 Anbieterwechsel, 4 Speicherpause, 5 Schreibfehler.

**Golden-Dateien:** `testdata/golden-v1-raw.fobdepth` und `testdata/golden-v1-deflate.fobdepth`. Sie sind synthetisch und vom
C#-Schreiber erzeugt. Sie bilden den Vertrag zwischen C#-Schreiber und Python-Leser.

## Lesen (Python, nur Standardbibliothek)

```powershell
python -I research\data-engine\depth_reader.py <Tick-Ordner>\depth\<Kontrakt>              # Zusammenfassung (JSON)
python -I research\data-engine\depth_reader.py <Ordner> --book-at 2026-12-28T14:30:00Z --levels 10
python -I research\data-engine\depth_reader.py <Datei> --events 20
```

**`DepthReader`** streamt Block für Block und prüft jede CRC. Ein beschädigter Block wird als Lücke gemeldet; danach sucht der
Leser den nächsten gültigen Block.

**`book_at`** baut das Buch zu jedem Zeitpunkt nach. Es liest die letzte Datei, die vor diesem Zeitpunkt beginnt. Fail closed:
`valid` ist False, wenn
- noch kein Snapshot kam,
- eine Lücke war und seitdem kein neuer Snapshot kam,
- t in einer erst später gemeldeten Lücke liegt (`since` < t),
- länger als `gapSeconds` kein Orderbuch-Datensatz kam (z. B. weil die Aufnahme endete),
- oder eine Folgedatei unlesbar ist.

**Mehrere Kontrakte** in einem Aufruf werden abgelehnt.

**Eigenes Streamen mit `replay`** geht nur vorwärts. Entscheidungen im Zeitraum (`since`, recv] einer Lücke muss der Aufrufer
selbst verwerfen.

## Tests und Build

- **C# (ohne ATAS):** `DepthFormat.cs` und `DepthRecorderCore.cs` enthalten keine ATAS-Typen. `tests/TradingBot.Tests` kompiliert
  sie als Link mit. 21 Tests decken ab:
  - Roundtrip roh/Deflate, Golden-Dateien, abgeschnittenes Ende, CRC, Skalierung
  - Änderungsarten, Dateiwechsel, Lücken, Anbieterwechsel, Pause
  - Qualität (Replay mit 1 Ebene = `insufficient`), fehlendes Buch, Uhr, Leerlauf
  - Quelltext-Wächter: keine Order-, Konto- oder Netzwerk-API, kein `Connectors.cnf`, Format/Kern ohne ATAS

  Befehl:
  `dotnet test tests\TradingBot.Tests --filter FullyQualifiedName~TradingBot.Tests.DepthRecorder`.
  Golden-Dateien nur bei einem bewusst geänderten Format neu erzeugen, mit `FOB_DEPTH_WRITE_GOLDEN=1`.
- **Python:** 19 Tests decken ab:
  - Snapshot, Änderungen, Löschen, Lücke, Wiederverbindung, Trade
  - Buch zu beliebigem Zeitpunkt, Dateiwechsel, Absturz, Ende der Aufnahme
  - beschädigte Blöcke, Golden-Dateien, CLI

  Befehl: `python -I research\data-engine\test_depth_reader.py`
- **Build:** `powershell -ExecutionPolicy Bypass -File research\atas-depth-recorder\build.ps1` erzeugt
  `out\FobDepthRecorder.dll` (nicht im Repo). Gebaut wird gegen die .NET-10-Laufzeit und die installierten ATAS-Bibliotheken.
  Die Quellen von `src/TradingBot.TickStore` und der CME-Rollkalender werden eingebaut.

## ATAS-API (ATAS 8.0.16.385)

**So geprüft:**
- Metadaten-Auszug (MetadataLoadContext, nur lesend) und IL-Aufrufanalyse (System.Reflection.Metadata) der installierten
  Bibliotheken.
- Die gebaute DLL danach genauso geprüft:
  - 8 Overrides
  - keine Basisaufrufe in den Strom-Methoden
  - Basis von `OnDataProviderChanged` wird aufgerufen
  - keine Order-, Konto- oder Netzwerk-Referenzen
- Die Prüfwerkzeuge liegen nicht im Repo.

| Mitglied | Verwendung |
|---|---|
| `protected virtual void MarketDepthsChanged(IEnumerable<MarketDataArg> depths)` | überschrieben, Basis **nicht** aufgerufen. Die Basis ruft je Element `MarketDepthChanged` auf, sonst käme alles doppelt |
| `protected virtual void MarketDepthChanged(MarketDataArg depth)` | überschrieben, falls ATAS den Einzelweg direkt nutzt |
| `protected virtual void OnNewTrades(IEnumerable<MarketDataArg> trades)` / `OnNewTrade(MarketDataArg trade)` | dasselbe Muster |
| `protected virtual void OnBestBidAskChanged(MarketDataArg depth)` | BBO |
| `protected override void OnDataProviderChanged(IIndicatorDataProvider oldDataProvider, IIndicatorDataProvider newDataProvider)` | Basis zuerst (sie meldet die Ereignisse an), dann Lücke und neuer Snapshot |
| `protected IMarketDepthInfoProvider MarketDepthInfo` → `IEnumerable<MarketDataArg> GetMarketDepthSnapshot()` | vollständiges Buch |
| `MarketDataArg`: `MarketDataType DataType` (Bid 0, Ask 1, Trade 2), `TradeDirection Direction` (Between 0, Buy 1, Sell 2), `decimal Price`, `decimal Volume`, `DateTime Time` | Inhalt |
| `protected IInstrumentInfo InstrumentInfo` (`Instrument`, `Exchange`, `TickSize`) | Kopf |
| `IMarketDataModeProvider` (`bool IsReplay`, `MarketDataPlaybackRange? PlaybackRange`) über `DataProvider.OnlineDataProvider` oder `DataProvider.GetService<…>()` | live/replay |
| `public DateTime UtcTime` (ExtendedIndicator, liest `OnlineDataProvider` als `IMarketTimeProvider`) | ATAS-Zeit in Snapshot und Heartbeat |

**Bestätigung der Semantik:** ATAS' eigener DOM-Indikator überschreibt beide Orderbuch-Methoden ohne Basisaufruf. Bei Menge 0
entfernt er die Ebene.

**Gefunden, aber nicht verwendet** (Kandidaten, ungeprüft):
- `IOnlineDataProvider.GetMarketDepthSnapshotsAsync(MarketDepthSnapshotRequest request, CancellationToken cancellation = default)`
  → `Task<IEnumerable<MarketDepthSnapshot>>`.
  - Anfrage: `From`, `To`, `Period`. Antwort: `Bids`, `Asks`, `StartTime`.
  - Laut offizieller Doku ist die Antwort „the end state of market depth over a specified time period“. Das sind periodische
    Snapshots, keine Folge von Änderungen.
  - Die Methode selbst ist nicht dokumentiert. Berechtigung und Historie sind ungeprüft; nie aufgerufen.
- Market-by-Order: `MarketByOrdersChanged`, `SubscribeMarketByOrdersData()`, `MarketByOrder` mit `ExchangeOrderId`, `Priority`
  und `Type` (Snapshot/New/Change/Delete).
  - Würde die echte Warteschlangenposition liefern.

## Installation: nicht ausgeführt, braucht Freigabe

ATAS muss dafür geschlossen und neu gestartet werden. Das passiert nur nach ausdrücklicher Freigabe des Nutzers.

1. Bauen: `powershell -ExecutionPolicy Bypass -File research\atas-depth-recorder\build.ps1`
2. ATAS schließen.
3. `Copy-Item research\atas-depth-recorder\out\FobDepthRecorder.dll "$env:APPDATA\ATAS\Indicators\"`
4. ATAS starten. Einen Chart auf den **Monatskontrakt** öffnen (z. B. MNQ-Front, live), dann Indikatoren →
   „FOB Depth-Recorder (nur lesend)“. Die Einstellungen auf Standard lassen; den Speicherordner leer lassen.
5. Nach 1–2 min `<Tick-Ordner>\depth\depth-status-<Kontrakt>.json` prüfen:
   - `core.depthQuality = multi_level` und `core.real = true`
   - `core.counts.depth` steigt
   - `core.book.lastSnapshotBidLevels` und `…AskLevels` > 1
   - `lastError` ist leer
6. Lesen: `python -I research\data-engine\depth_reader.py <Tick-Ordner>\depth\<Kontrakt>`. Dabei auf `depthQuality`, `gaps`
   und `problems` achten.

**Entfernen:**
1. Den Indikator vom Chart nehmen. Das schließt die Datei sauber ab.
2. Bei geschlossenem ATAS die DLL aus `%APPDATA%\ATAS\Indicators\` löschen.

## Grenzen (ehrlich)

- **Praktisch nicht bestätigt.** Gebaut gegen ATAS 8.0.16.385, nie in ATAS gelaufen.
- Offen bis zum ersten Lauf:
  - Wann feuert `OnDataProviderChanged` genau, etwa bei einer Wiederverbindung? Werden Lücken so erkannt?
  - Ist `MarketDataArg.Time` Börsen- oder Feedzeit? Der Recorder behandelt sie als UTC. Was meldet `UtcTime` in der Wiedergabe?
  - Ist `GetMarketDepthSnapshot()` aus dem Timer-Thread sicher? Snapshots kommen meist aus dem Orderbuch-Paket. Der Timer
    nimmt nur ausstehende Snapshots, und nur in ruhigen Phasen ab 2 s.
  - Übernimmt ATAS ein Paket vor oder nach dem Melden ins Buch? Das ist abgefangen: Snapshot vor den Änderungen, absolute Mengen.
  - Wie viele Ebenen liefert der MNQ-Feed, und wie viele Daten entstehen pro Tag?
  - Ruft ATAS `MarketDepthsChanged` auf oder nur den Einzelweg? Beides ist abgedeckt.
- Kein MBO und keine eigene Warteschlangenposition, nur aggregierte Mengen je Preis.
- Der Replay-Typ ist über die Indikator-API nicht erkennbar. Wiedergabe-Daten sind deshalb nie `real`.
- `recv` ist die PC-Uhr; ob sie synchronisiert ist, wurde nicht geprüft. Zeitsprünge zurück werden angehoben und gezählt.

## Historische Orderbuch-Daten (Recherche, Stand 25.12.2026, nur lesend)

- **Market Replay (offizielle Hilfe):**
  - ATAS hat drei Modi. Nur „Ticks and DOM“ liefert jeden Trade und das volle Orderbuch.
  - Die verfügbare Historie hängt von Instrument, Abo und Datentyp ab.
  - Nur abgeschlossene Sitzungen; der laufende Tag ist nicht wählbar.
  - Bei hoher Geschwindigkeit kann „Ticks and DOM“ merklich langsamer laufen.
  - Eine konkrete Tiefe für CME-Micros oder eine Obergrenze von 10× nennt die Hilfe nicht.
  - Quelle: https://help.atas.net/en/support/solutions/articles/72000602247
- **Produktseite:** „depth of a week or more“ und Geschwindigkeit „up to x1000“. Das gilt allgemein, nicht je Modus.
  Quelle: https://atas.net/modules/market-replay/
- **ATAS-Blog vom 25.10.2022** (eventuell veraltet): Historie nach Lizenz.
  - Demo: 1 Woche. Abgelaufene Demo: 1 Tag. Bezahlter Tarif: 3 Monate.
  - Quelle: https://atas.net/blog/atas-market-replay/
- **Nutzerbeitrag im ATAS-Feedback** (keine offizielle Antwort, ungeprüft):
  - „Ticks + DOM“ höchstens 1 Tag je Wiedergabe.
  - Kerzen bzw. Ticks mit generierten Bestpreisen: 7 Tage.
  - Quelle: https://feedback.atas.net/p/extend-replay-period-duration
- **Projekt:** Ticks + L2 bei 10× lieferte dieselben Trades wie live (`research/data-engine/README.md`). Dass 10× die Obergrenze
  ist, steht in keiner gefundenen ATAS-Quelle; ungeprüft.
- **Export:** Kein offizieller Export historischer Orderbuch-Daten gefunden.
  - dxFeed und ATAS bieten seit 26.06.2025 eine Heatmap-Historie im Indikator „DOM Levels“. Das ist eine Anzeige, kein Export.
  - Voraussetzung: volle dxFeed-Verbindung. Abgedeckt sind CME und EUREX; Tiefe und Auflösung sind nicht angegeben.
  - Quellen: https://atas.net/blog/atas-dxfeed-a-new-level-of-futures-analysis-with-heatmap-history-in-dom-levels/ und
    https://dxfeed.com/dxfeed-and-atas-launch-dom-heatmap-history/
- **API:** `MarketDepthSnapshotRequest` ist dokumentiert:
  https://docs.atas.net/en/classATAS_1_1Indicators_1_1MarketDepthSnapshotRequest.html. Ob und wie weit zurück
  `GetMarketDepthSnapshotsAsync` für CME-Micros liefert, ist ungeprüft.
- **Folgerung:** Echte L2-Historie entsteht verlässlich nur auf zwei Wegen:
  - eigenes Mitschreiben ab jetzt mit diesem Recorder
  - Wiedergabe mit Ticks + DOM, bei der der Recorder mitläuft. Diese Daten landen in `_replay` und sind nie `real`.
