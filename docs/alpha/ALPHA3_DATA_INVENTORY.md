# ALPHA-3 – Bestandsaufnahme MNQ-Tickdaten (Stand 13.12.2026, nur lesend)

Maschinenlesbar: `F:\FOB-Alpha\alpha3\data_inventory.csv` (480 Zeilen, eine je Tag und Quelle bzw. Bridge-Mitschnitt).
Nichts gelöscht, nichts an ATAS, Recorder, Demo oder Ports 5034/5899/5036 angefasst. Der ATAS-Cache wurde **nicht** gelesen
(nur Dateinamen und Größen). Große Dateien wurden nur gestreamt bzw. per Zählung, Kopf und Ende gelesen.

**Methodengrenze:** Ein vollständiger Tick-für-Tick-Scan aller 450 generierten Sessions wurde auf Anweisung abgebrochen.
Für diese Sessions stammen Tickzahl und Drops aus `summary.json` der Aufnahme, Fenster und fehlende Minuten aus
`FOB-atas-bridge/artifacts/data-audit/2026-12-04/session_inventory.json`. `first_utc`/`last_utc` sind dort die Fenstergrenzen.
Die Bridge-Mitschnitte wurden vollständig gestreamt: Zählung, Empfang minus Marktzeit, Zeitmuster und Lücken über 5 min.

## 1. Befund in Zahlen

| Kategorie | Handelstage | Abdeckung | Aggressor | Bid/Ask | 4RxV | Heavy Absorption | HVN |
|---|---|---|---|---|---|---|---|
| **GENERIERT**: ATAS-Replay `CandlesAndGeneratedBestPrices`, 450 Sessions (448 in V2 genutzt; London 228 vom 02.01. bis 24.11., NY 220 vom 02.01. bis 18.11.), 231 Kalendertage | 231 | nur London 08–11 UTC bzw. NY 14:30–17 UTC (Sommer 13:30–16), **kein Overnight** | erzeugt. Bid/Ask-Volumen je Preis und Minute sind original (5m: 275/276 gleich Serverhistorie), die Reihenfolge innerhalb der Minute ist erfunden | nur ein generierter BBO-Strom | **nein** | **nein** (nur eine Näherung über den 1m-Footprint) | **teilweise**: Fensterprofil aus dem 1m-Footprint, kein Overnight-Profil |
| **ECHT** über OF Live Bridge (Live-Feed, Empfang − Marktzeit im Median 0,10–0,30 s; 0 Minuten im Generierungsmuster) | **5**: 27.11., 30.11., 03.12., 04.12., 07.12. | Ausschnitte, siehe unten | ja (Feld `d`) | BBO/DOM als eigener Strom, **nicht je Trade** | teilweise (27.11. NY, 03.12.) | teilweise (dieselben Fenster) | nein |
| **ECHT**: Live-Recorder-Fragmente (20–40 s) | 3 (19.11., 20.11., 24.11.) | zusammen nur Minuten | ja | eigener Strom | nein | nein | nein |
| **ECHT**: ATAS-Replay `TradesAndDepths` | 1 (26.10.) | 1 Minute (08:00–08:01 UTC, 2 464 Trades) | ja | eigener Strom | nein | nein | nein |
| Replay über die Bridge, Typ unbelegt | 1 (23.11., Asien 22.11. 23:00 bis 23.11. 01:45 UTC, 432 621 Trades) | 2,8 h | ja | eigener Strom | unklar | unklar | nein |
| ATAS-Cache `trades.dat` (proprietär, **nicht gelesen**) | 14 Ordner: 01.03., 02.03., 13.09., 14.09., 20.09., 21.09., 22.09., 07.10., 15.11., 16.11., 22.11., 23.11., 24.11., 30.11. | unbekannt | unbekannt | unbekannt | nein | nein | nein |
| `D:\FOB-Ticks` (Ziel des FOB Tick-Recorders) | **0** (Ordner leer) | – | – | – | – | – | – |
| `F:\FOB-Alpha\data` | 231 Tage, abgeleitet aus GENERIERT: `v1/candles` (1m OHLCV London/NY, `days.json`) und `v1/footprint1m` (448 Dateien + index) | Sessionfenster | – | – | nein | nein | teilweise |

**Vollständige CME-Sessions inklusive Overnight: 0.** Kein einziger Handelstag hat lückenlose echte Ticks von 18:00 ET (Vortag) bis 17:00 ET.

**Echte Live-Abschnitte im Detail (UTC):**

| Handelstag | Fenster | Trades | Lücken > 5 min | Fehlende Stunden (von 23) |
|---|---|---|---|---|
| 27.11. (Black Friday, verkürzt) | 07:29–10:12, 14:02–14:04, 14:44–14:55, 15:46–16:54 | 159 927 + 1 427 + 114 688 + 6 322 + 289 440 | zwischen den Mitschnitten | ≈ 19 |
| 30.11. | 17:04–17:10, 17:48–18:23, 19:21–19:28 | 23 024 + 131 723 + 15 246 | dazwischen | ≈ 22 |
| **03.12.** | **02.12. 23:00 bis 03.12. 11:10** (Asien + London live) | 902 417 | 01:16–01:27, 01:28–01:53, 02:02–02:23 | ≈ 11,8 (NY und Spät fehlen) |
| 04.12. | 03:27–05:20 | 190 738 | keine | ≈ 21,1 |
| 07.12. | 21:23–21:59 | 13 631 | keine | ≈ 22,4 |

Das ist der beste echte Tag: **03.12.** Er hat echte Aggressor-Ticks in Preisreihenfolge über Asien und London. NY fehlt, dazu rund 57 min Lücken in Asien.
Er reicht für 4RxV und Absorption **innerhalb dieses Fensters**, nicht für ein Tages-HVN.

**Kontrakte:** Die Replay-Aufnahmen tragen `MNQ` (Endloskontrakt, Rolls durch ATAS). Die Front laut `config/calendars/cme-equity-rolls.json`:
- bis 15.03. MNQH6
- bis 14.06. MNQM6
- bis 13.09. MNQU6
- bis 13.12. MNQZ6
- **ab 14.12.2026 MNQH7** (Rolltermin morgen)

Die Bridge-Quellen melden `MNQ` bzw. `MNQZ6`.

**Widerspruch, offen:** `docs/DATA_ORIGIN_AND_START_2026-11-30.md` nennt die Bridge-Wiedergabe 22./23.11. Asien „generiert“.
Gemessen zeigen 0 von 166 Minuten das Generierungsmuster (erster Tick auf :00.0000000). Für den 22./23.11. gibt es `trades.dat` im Cache.
Vermutlich war es eine Ticks-Wiedergabe; der Typ ist nicht protokolliert. Bis zur Klärung gilt der Tag als „unklar“.

## 2. Recorder- und Bridge-Fähigkeiten (aus dem Code)

**FOB Tick-Recorder 1.3.0**: `research/atas-tick-recorder/FobTickRecorder.cs`, Kern `src/TradingBot.TickStore`.
**Installiert, aber noch nie gelaufen**; `D:\FOB-Ticks` ist leer.

- **Felder je Trade:** `{"t","p","q","a"}`.
  - `t` = Börsenzeit UTC aus ATAS `MarketDataArg.Time`, 7 Nachkommastellen (100 ns, ATAS-`DateTime`). Die tatsächliche Feed-Genauigkeit ist ungeprüft.
  - `p` = Preis, `q` = Menge.
  - `a` = Aggressor B/S/U aus `TradeDirection`. Fehlt die Seite, wird `U` geschrieben und nichts geraten.
  - **Kein Bid/Ask**, keine Order-IDs.
- **Format und Ort:**
  - Teil-Dateien `<root>/<Kontrakt>/parts/<Tag>/<live|hist>-<start>.jsonl`, danach Tagesdatei `<root>/<Kontrakt>/<yyyy-mm-dd>.jsonl.gz`.
  - Dazu `.meta.json` mit SHA-256, Quellen, Lücken, Status `complete/partial/laufend/leer` und Abdeckung Asien/London/NY/Spät.
  - Ordner je Monatskontrakt (`MNQH7`), Endloskontrakt getrennt in `MNQ_endlos`, Wiedergabe getrennt in `<Kontrakt>_replay`.
- **Root-Auflösung:** Indikatorfeld → `FOB_TICKS` (nicht gesetzt) → `%APPDATA%\FOB\fob-local.json` `ticksRoot` = **`D:\FOB-Ticks`** → `%USERPROFILE%\FOB-Ticks` (existiert nicht).
- **Live:** `OnNewTrade` (nur `DataType = Trade`).
- **Historie über die offizielle API:**
  - `RequestForCumulativeTrades(new CumulativeTradesRequest(von, bis, 0, 0))` → `OnCumulativeTradesResponse`, Einzelprints aus `CumulativeTrade.Ticks`.
  - Ohne `Ticks` wird nur gezählt (`withoutTicks`).
  - Standard: 2 Handelstage, Stücke à 60 min. Die Grenze ist `GetCumulativeTradesMaxDepth(mode)`, die der Status anzeigt.
  - Bei Wiedergabe wird nichts nachgeladen.
- **Reihenfolge:**
  - Jede Teil-Datei wird nur vorwärts geschrieben. Ein Tick, der älter ist als der letzte, wird **verworfen und gezählt** (`Older`).
  - Die Historienantwort wird stabil nach Zeit sortiert; gleiche Zeitstempel behalten die Feed-Reihenfolge.
  - Der Merge läuft als k-Wege-Merge nach Zeit. Bei gleichem Zeitstempel zählt die Reihenfolge der Quelle mit den meisten Trades. Duplikate: das Maximum je (Zeit, Preis, Menge, Seite).
  - Eine Börsensequenznummer gibt es **nicht**.
- **Sessionlücken:**
  - Handelstag 18:00–17:00 ET über die Zeitzonen-Datenbank (Sommer- und Winterzeit korrekt).
  - Lücke heißt: mehr als 60 s ohne Trade, dazu Anfang und Ende mit mehr als 120 s Toleranz.
  - Beim Neustart lädt der Recorder Lücken und den Rest nach dem letzten Trade nach.
  - Feiertage und verkürzte Tage kennt er **nicht**; sie werden `partial`.
  - Bei weniger als 5 GB frei pausiert er, die Lücke bleibt sichtbar.
- **OF Live Bridge** (`research/atas-live-bridge`):
  - Live-Trades `t/r/p/v/d`, BBO/DOM, Bars mit Footprint über TCP 127.0.0.1:5036.
  - Mitschnitte unter `<repo>/artifacts/atas-capture/` (nur in `FOB-atas-bridge`).
- **OF Replay Recorder** (`research/atas-recorder`, proto-2c):
  - Schreibt `ticks.csv/ndjson`, `cumtrades`, `bbo`, `dom`, `bars` nach `F:\ATAS_Data\ATAS_Data Collection(London)\Recordings` (laut `%APPDATA%\AtasSessionCollector\recorder-output-root.txt`).

## 3. Offizielle ATAS-Schnittstellen für historische Trades (nur Belegtes)

| Schnittstelle | Beleg | Aussage |
|---|---|---|
| `ExtendedIndicator.RequestForCumulativeTrades` / `OnCumulativeTradesResponse` | https://docs.atas.net/en/classATAS_1_1Indicators_1_1ExtendedIndicator.html | „Sends a request for cumulative trades data to the online data provider“ / „Called when a response … is received“ |
| `CumulativeTradesRequest` | https://docs.atas.net/en/classATAS_1_1Indicators_1_1CumulativeTradesRequest.html | Bereich „mustn't be more than 7 days“. Ab 8.0.15 Modus `Filter` (ohne Mengenbegrenzung je Session) bzw. `FilterLimited` (begrenzt) |
| `CumulativeTrade` | https://docs.atas.net/en/classATAS_1_1Indicators_1_1CumulativeTrade.html | `Direction` (Buy/Sell) = **Aggressor**; `Ticks` = „list of individual ticks (MarketDataArg)“; **`PreviousBid/PreviousAsk/NewBid/NewAsk`** = bestes Bid/Ask vor und nach dem Trade |
| `IOnlineDataProvider.GetCumulativeTradesMaxDepth` / `GetCumulativeTradesSessionLimit` / `RequestCumulativeTrades` / `GetTradesCache` | https://docs.atas.net/en/interfaceATAS_1_1Indicators_1_1IOnlineDataProvider-members.html | Max-Tiefe laut Server je Modus (`TimeSpan.Zero` = unbekannt). Requests sind rate-limitiert und liefern im Fehlerfall leer statt einer Exception. `GetTradesCache` = Cache für einen Zeitraum |
| ATAS Market Replay | https://atas.net/modules/market-replay/ | „Ticks + DOM: … complete historical record of real market trades“; „Generated ticks and the DOM: … no restrictions on data depth“ |
| Historientiefe je Lizenz (Blog 2022, möglicherweise veraltet) | https://atas.net/blog/atas-market-replay/ | Bezahlt „history depth = 3 months“; Demo „1 week“, abgelaufene Demo „1 day“ |

**Nicht verifiziert:** help.atas.net (Artikel 72000602247 / 72000661942 / 72000661982) war per Abruf nicht erreichbar (404).
Laut Suchauszug:
- Ticks + DOM: bis 1 Tag je Lauf.
- Ticks + generiertes DOM: bis 7 Tage.
- Generierte Ticks: Standard 30 Tage.

Diese Werte sind **nicht** als belegt übernommen.

**Typische Tiefe für `RequestForCumulativeTrades`:** Eine offizielle Zahl wurde nicht gefunden; sie hängt vom Feed ab und wird erst beim ersten Lauf über `GetCumulativeTradesMaxDepth` gemessen.

## 4. Was fehlt

1. **Kein einziger vollständiger echter MNQ-Handelstag** (Overnight + London + NY + Spät), in keinem Format.
2. Der Recorder speichert **kein Bid/Ask**, obwohl `CumulativeTrade` `Previous/NewBid/Ask` offiziell liefert. Live-BBO wird nicht mitgeschrieben.
3. Der Anfragemodus ist der 4-Argument-Konstruktor ohne Modus. Ob dabei eine Session-Obergrenze greift (`FilterLimited`), ist ungeprüft; der Status zeigt `anfrageModus` und `sessionLimit`.
4. Feed-Tiefe, ob `Ticks` gefüllt ist und ob Live- und Historienzeitstempel gleich genau sind (`Conflicts`): alles **ungemessen**.
5. Kein CME-Feiertagskalender (24./25.12., 31.12./01.01. erscheinen als `partial`).
6. Die 14 Cache-Tage sind nur über eine ATAS-Wiedergabe „Ticks + DOM“ mit laufendem Recorder offiziell zugänglich; sie landen dann in `<Kontrakt>_replay`.

## 5. Plan: vollständige MNQ-Handelstage unter `D:\FOB-Ticks` ab dem Research-Freeze 13.12.2026

**Alle Daten ab Handelstag 14.12.2026 (Beginn So 13.12. 23:00 UTC) sind RESERVIERT.** Sie sind Out-of-Sample bzw. Forward und **nicht für Optimierung, Parametersuche oder Regelauswahl**.
In der CSV ist das je Zeile markiert. Für die Datei-Ebene wird empfohlen, im Manifest bzw. in `.meta.json` ein Feld `reserved: true` zu führen (Umsetzung nicht Teil dieser Inventur).

1. **Vorbereitung (Nutzer, ATAS geschlossen bzw. vor Sessionbeginn):**
   - Energiesparen und Neustarts für die Woche aus.
   - `D:` hat 232 GB frei, genug. Grobe Schätzung aus 03.12.: rund 80 000 Trades je Stunde in Asien/London, also 1–3 Mio. Trades je Tag ≈ 0,1–0,2 GB roh, gezippt deutlich weniger.
   - `C:` hat nur 5,4 GB frei, deshalb nie dorthin schreiben.
2. **Chart:** ATAS am **Live-Feed** (keine Wiedergabe), Chart auf **MNQH7** (Front ab 14.12.), Zeitrahmen beliebig.
   - Optional bis zum letzten Handelstag 18.12. ein zweiter Chart MNQZ6; er landet getrennt in `D:\FOB-Ticks\MNQZ6`.
3. **Recorder:** „FOB Tick-Recorder (nur lesend)“ mit leerem Feld „Speicherordner“ (→ `D:\FOB-Ticks`), Live = an, „Historie nachladen“ = 2.
   - Nach dem ersten Start `recorder-status.json` prüfen: `feed.*.maxDepthHours`, `anfrageModus`, `sessionLimit`, `hist.withoutTicks`, `Conflicts`, `secondInstance` = false, Kontrakt = MNQH7.
4. **Laufzeit:** ATAS durchgehend von So 23:00 UTC bis Fr 22:00 UTC (Winterzeit; tägliche Pause 22:00–23:00 UTC).
   - Nach jedem Neustart lädt der Recorder die Lücke über `RequestForCumulativeTrades` nach, sofern sie in der Feed-Tiefe liegt.
5. **Tägliche Abnahme (nur Dateien lesen):** `D:\FOB-Ticks\MNQH7\<Tag>.meta.json`
   - `status = complete`
   - keine Lücke über 60 s außerhalb der Pause
   - Abdeckung Asien/London/NY/Spät je ≈ 100 %
   - Aggressor `U`-Anteil 0
   - Tage mit `partial` bleiben markiert und werden nicht geglättet.
6. **Nachholen vor dem Freeze (Entwicklungsdaten, nicht reserviert):**
   - Wenn `maxDepthHours` es erlaubt, mit höherem „Historie nachladen“ die letzten Tage vor dem 13.12. holen.
   - Zusätzlich die 14 Cache-Tage einzeln per ATAS-Wiedergabe „Ticks + DOM“ abspielen; das ergibt den Ordner `_replay`, je Tag das Zeitmuster prüfen.
7. **Recorder-Erweiterung (eigener Auftrag, erst nach Freigabe):**
   - `PreviousBid/Ask`, `NewBid/Ask` aus `CumulativeTrade` speichern, Live-BBO über `OnBestBidAskChanged`.
   - Expliziter Modus `CumulativeTradesMode.Filter`.
   - CME-Feiertagskalender.
8. **Eignung nach Fertigstellung:** Ein `complete`-Tag mit `U` = 0 reicht für 4RxV (echte Tickfolge), Heavy Absorption (Aggressor + Preisfolge) und HVN (volles Tagesprofil inklusive Overnight).
   - Für HVN „nicht erfüllt“ sind ≥ 2 530 lückenlose 1m-Kerzen nötig (siehe `docs/SESSION_DATA_INVENTORY.md`), also gut 2 volle Handelstage am Stück.

## Quellen im Repo

- `docs/NASDAQ_FULLDAY_TICKS.md`
- `docs/SESSION_DATA_INVENTORY.md`
- `docs/DATA_ORIGIN_AND_START_2026-11-30.md`
- `docs/ATAS_EXPORT_GUIDE.md` / `docs/MARKET_DATA_SOURCE_GUIDE.md` / `docs/ATAS_DEMO_STRATEGY.md`: identisch bzw. ohne Aussage zur ATAS-Tick-Historie
- `research/atas-tick-recorder/README.md`
- `research/atas-replay-probe` (Replay-Typen `TradesAndDepths` vs. `CandlesAndGeneratedBestPrices` im Protokoll-Parser)
