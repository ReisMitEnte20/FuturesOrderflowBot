# Volle Nasdaq-Ticktage – Inventur, Importplan und Recorder (Stand 13.12.2026)

Nur gelesen und gezählt. Nichts gekauft, kein kostenpflichtiger Abruf, keine Anbietergrenze umgangen.
Es liegen keine Marktdaten im Repo (`.gitignore`, `git ls-files` geprüft).

## 1. Was lokal vorhanden ist

| Quelle | Kontrakt | Zeitraum | Echte Einzeltrades? | Aggressor | Auflösung | Lücken | Speicher / Format |
|---|---|---|---|---|---|---|---|
| ATAS-Cache `Cache_v2\MNQ@CME_Ind` | MNQ, endlos (Rolls durch ATAS) | 248 Tagesordner, 28.12.2025 – 08.12.2026 | **nur an 14 Tagen** gibt es `trades.dat`: 01.03., 02.03., 13.09., 14.09., 20.09., 21.09., 22.09., 07.10., 15.11., 16.11., 22.11., 23.11., 24.11., 30.11.2026. Sonst nur Kerzen/Cluster. | in ATAS vorhanden | Tick, wo `trades.dat` liegt | 234 Tage ohne Trades-Datei | 16 GB, proprietär und undokumentiert, gehört ATAS |
| ATAS-Cache MNQZ6 / NQ | MNQ Dez 26 / NQ | NQ ab 26.11.2026 | unklar | – | – | – | 7,7 MB / 2,3 MB |
| Forschung (448 Sessions) | MNQ | 02.01. – 24.11.2026 | **nein**: ATAS-Replay „CandlesAndGeneratedBestPrices“. Die Minuten sind echt, die Reihenfolge innerhalb der Minute ist erzeugt. | erzeugt | 1 m echt, Ticks erzeugt | nur London-/NY-Fenster, kein Overnight | lokal, `docs/SESSION_DATA_INVENTORY.md` |
| Live-Recorder-Mitschnitte | MNQ | einzelne Tage, z. B. 27.11. NY | **ja** (Empfang − Marktzeit ≈ 0,1 s) | ja | Tick | nur Sessionfenster | lokal, `docs/DATA_ORIGIN_AND_START_2026-11-30.md` |
| Sierra `MESM26-CME.scid` (+ .txt) | **MES** (S&P, nicht Nasdaq) | 28.12.2025 23:00 – 18.06.2026 13:29:59 | ja | Bid-/Ask-Volumen je Trade | Tick | ganze Tage inkl. Overnight | 2,16 GB + 3,9 GB, `A:\Projects\MARKET DATA` |

**Ergebnis:**
- Einen **vollen Nasdaq-Börsentag mit echten Ticks in einem offenen Format gibt es lokal nicht.**
- Echte MNQ-Ticks liegen nur im ATAS-Cache, an 14 Tagen, in einem geschützten Format.
- Den Cache selbst zu parsen ist nicht dokumentiert und vom Anbieter nicht vorgesehen. Das wurde deshalb nicht gemacht.
- Der einzige volle Tick-Tag mit Overnight ist MES, also nicht Nasdaq.

**Rechte:**
- Die Daten kommen aus deinem Datenabo über ATAS bzw. Sierra.
- Erlaubt ist die Nutzung für dich lokal.
- Nicht erlaubt sind Weitergabe und Veröffentlichung, also auch kein Repo.
- Ein Test-Import eines vollen Tages wurde **nicht** gemacht. Es gibt keinen solchen Tag in offenem Format.

## 2. Nächster sinnvoller Import (ohne Kauf)

1. **Ab jetzt volle MNQ-Tage selbst mitschneiden.**
   - Der vorhandene Recorder läuft auf einem MNQ-Chart in ATAS (live, nicht Replay) über die ganze CME-Globex-Session: So–Fr 18:00–17:00 ET, Pause 17:00–18:00 ET.
   - Zusätzlich schreibt der neue Demo-Adapter Echtzeit-Trades ins Journal, aber nur rund um die Handelsfenster.
2. **ATAS-Wiedergabe der 14 Cache-Tage** über die dokumentierte ATAS-Funktion (Market Replay, Modus mit echten Ticks, falls deine Version ihn für diese Tage anbietet). Der Recorder schreibt dabei mit. Der Cache wird nicht direkt gelesen.

**Definition „voller Tag“:**
- Ein Handelstag läuft von 18:00 ET am Vortag bis 17:00 ET.
- Zeitzone America/New_York; Sommer- und Winterzeit über die Zeitzonen-Datenbank, nie als fester UTC-Versatz.
- CME-Feiertage und verkürzte Tage (Halbtag 13:00 ET) laut CME-Kalender.
- Kontraktroll: der Front-Monat wechselt am CME-Rolltermin laut `config/calendars/cme-equity-rolls.json` (Montag vor dem dritten Freitag, Mar/Jun/Sep/Dec). Am Rolltag wird je Kontrakt getrennt gespeichert und nie zusammengeklebt.

**Fortsetzbar und ohne Duplikate:**
- Eine Datei pro Kontrakt und Handelstag: `<root>/MNQ<Monat><Jahr>/<yyyy-mm-dd>.jsonl.gz`.
- Eine Manifestzeile pro Tag: erster/letzter Zeitstempel, Anzahl, SHA256, Quelle (`live` / `replay`), Lückenliste (> 60 s ohne Trade außerhalb der Pause).
- Schlüssel je Trade: (Börsenzeit, Preis, Menge, Aggressor, laufende Nummer innerhalb gleicher Zeitstempel).
- Abgebrochene Tage bekommen den Status `partial` und werden ab dem letzten Zeitstempel fortgesetzt. Überlappungen werden per Schlüssel verworfen.
- Ein Tag gilt nur als `complete`, wenn Session-Anfang und -Ende abgedeckt sind und keine Lücke ungeklärt ist.
- Speicher: lokal außerhalb des Repos (gleiche Regel wie heute für Recordings).

## 3. Stand 13.12.2026: offizielle Wege geprüft, Recorder gebaut

**Geprüft**: öffentliche ATAS-Indikator-API in ATAS 8.0.16, per Reflexion der installierten Bibliotheken. Es wurde nichts dekompiliert und kein Cache gelesen.

| Frage | Ergebnis |
|---|---|
| Kann ein eigener Indikator historische Einzeltrades holen? | **Ja, über die API vorgesehen.** `RequestForCumulativeTrades(new CumulativeTradesRequest(von, bis, …))` liefert `CumulativeTrade`. Jeder enthält `Ticks` (Liste von `MarketDataArg`: `Time`, `Price`, `Volume`, `Direction` = Buy/Sell/Between). |
| Wie weit zurück? | Das bestimmt der Datenfeed. Die API meldet es selbst: `GetCumulativeTradesMaxDepth(mode)` und `GetCumulativeTradesSessionLimit(mode)`. Der Recorder schreibt beide Werte in seinen Status. **Noch nicht gemessen**, weil ATAS geschlossen war. |
| Live-Ticks? | `OnNewTrade(MarketDataArg)` mit `DataType = Trade`. Der vorhandene Recorder und die Bridge nutzen das schon. |
| Gibt es weitere Wege in der API? | `GetTradesCache(TimeSpan)`: ein rollender Live-Puffer, keine Historie. Im Kern gibt es `GetTradesAsync` / `GetTradesRangeAsync` (OFT.Core), aber nicht als Indikator-API. Deshalb **nicht benutzt**. |
| Die 14 Cache-Tage mit `trades.dat` | Offiziell erreichbar sind sie nur so: (1) über `RequestForCumulativeTrades`, falls die Tage innerhalb der Feed-Tiefe liegen (für März bis Oktober eher unwahrscheinlich, noch nicht gemessen), oder (2) über die **ATAS-Wiedergabe** dieser Tage mit laufendem Recorder. Wiedergabe-Ticks landen getrennt in `<Instrument>_replay`. Ob die Wiedergabe echte Ticks liefert oder nur erzeugte (siehe Forschungsdaten „CandlesAndGeneratedBestPrices“), muss man je Tag prüfen. `trades.dat` direkt lesen: **nein**, das Format ist geschützt. |
| Dein Datenfeed | In ATAS sind mehrere Verbindungen eingerichtet (Rithmic über die Prop-Konten, dazu ein weiterer Broker-Feed). Welcher Feed wie viel Tick-Historie liefert, zeigt nur der Lauf (`feed` im Status). Herstellerangaben wurden nicht übernommen. |

**Gebaut** (`src/TradingBot.TickStore` und `research/atas-tick-recorder`, Details im README dort):
- Live-Aufnahme und Nachladen der letzten Handelstage. Standard (ab 1.1.0) sind 2: der letzte vollständige Tag + heute. Die Grenze ist die vom Feed gemeldete Tiefe.
- Gemeinsamer Speicherordner mit dem Backend (`TickRoot`, auf diesem PC `D:\FOB-Ticks`) und Speicherschutz (Warnung unter 20 GB, Pause unter 5 GB, nie löschen).
- Wiederaufnahme ab dem letzten gespeicherten Trade. Lücken werden nachgeholt.
- Duplikaterkennung über Quellen hinweg, ohne echte gleiche Trades zu verlieren.
- Lückenerkennung (über 60 s, Anfang und Ende des Tages).
- Status je Tag `complete` / `partial` / `laufend`.
- Abdeckung je Abschnitt: Asien 18–03, London 03–09:30, New York 09:30–16, Spät 16–17 ET.
- Speicherübersicht: Bytes, freier Platz, offene Teile.
- Tagesdatei `<Instrument>/<tag>.jsonl.gz` mit `.meta.json` (SHA-256).
- Abfrage im Dashboard: `GET /api/demo/ticks`.

**Ziel „Nasdaq-DB über Overnight, Asien, London und NY“**: Dafür muss ATAS über die volle Globex-Session laufen, mit dem Recorder auf einem MNQ-Chart. Es gibt keinen Weg ohne laufendes ATAS und ohne Kauf.

**Offen**:
- Erster echter Lauf: Feed-Tiefe, ob `Ticks` gefüllt ist, ob die Zeitstempel von Live und Historie übereinstimmen.
- Wiedergabe der 14 Cache-Tage.
- CME-Feiertagskalender.
