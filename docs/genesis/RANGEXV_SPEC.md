# RANGEXV_SPEC – ATAS „Range XV“ (4RxV) für MNQ: Regel, Belege, vorhandener Code, Paritätstestplan

Stand: 23.12.2026 · Worktree `A:\Projects\FOB-genesis` (Branch `feature/project-genesis`, HEAD `e2cf85e8`) · reine Leseuntersuchung,
kein Code geändert, ATAS nicht berührt. Quellen: offizielle ATAS-Seiten (abgerufen am 23.12.2026), Repo-Code und -Tests,
Bridge-Mitschnitte in `A:\Projects\FOB-atas-bridge\artifacts\atas-capture\` (gitignored), TickDB-Parquet auf `F:\ATAS_Data\`.

Statusbegriffe in diesem Dokument:
**DOKUMENTIERT** = steht in offizieller ATAS-Quelle · **ABGELEITET** = aus Daten/Code geschlossen, nicht offiziell ·
**GETESTET** = gegen native ATAS-Bars nachgerechnet (Umfang genannt) · **UNBEWIESEN** = weder dokumentiert noch getestet.

---

## 0. Kurzfassung

1. **ATAS legt den Algorithmus nicht offen.** Die Hilfe sagt wörtlich, die Bauregeln von RangeX/RangeXV/RangeUS/RangeZ seien
   „according to our company policy and the agreement with the author“ nicht veröffentlicht. Alles unten außer der
   allgemeinen Range-Idee und der Scale-Funktion ist also aus Daten **abgeleitet**, nicht dokumentiert.
2. **Die Kettenregel (Grenzen aus eigenem Open und Open der Vorkerze) ist belegt.** Belegt sind auch: Close an der Grenze,
   Docht bis zum Bruchpreis, und dass der Bruchtrade die neue Kerze eröffnet. Geprüft wurde das gegen native ATAS-Bars für Scale 1, 2 und 4.
3. **Neu in dieser Untersuchung: ATAS setzt die Kette am Sessionbeginn zurück, und zwar für die ersten ZWEI Kerzen.**
   Gemeint ist der ATAS-Sessionbeginn (`ns`, 17:00 Chicago, im Winter 23:00 UTC). Ab der dritten Kerze gilt die Kettenregel.
   Das Sessionende schließt die offene Kerze am letzten Trade.
   - **Beleg:** Ab dem Anker 02.12. 23:00 UTC, ohne jeden ATAS-Zustand, stimmen **4 026 von 4 026** Scale-2-Kerzen bis 03.12. 11:10 UTC.
     Verglichen wurden Start, OHLC, Volumen, Bid, Ask, Trades und Footprint. Mit der Reset-Regel des heutigen C#-Codes
     (nur die erste Kerze) weicht schon die zweite Kerze ab.
   - **Folge:** Die Kette ist ab jedem Sessionbeginn deterministisch. Die bisherige Einschätzung „Kaltstart nie synchron“ galt nur
     für Starts mitten in der Session.
4. **Der vorhandene Code** (`RangeXvBarBuilder`, gemergt in `main` und in `feature/project-genesis`) **bildet diesen Sessionreset nicht ab.**
   - Er startet die Kette bei Bot-Segmenten bzw. Datenlücken neu und hält danach nur EINE Kerze ±R.
   - Für Mid-Session-Starts nutzt er eine Kandidatenmenge, die nachweislich unvollständig ist (siehe §6.3).
5. **Unbewiesen:**
   - Scale 4 ab Anker mit eigenen Rohticks (Scale 4 ist bisher nur per `ResumeAfter` und per OHLC-Konsistenz geprüft);
   - Sommerzeit-Session (22:00 UTC), Feiertage und verkürzte Sessions;
   - Verhalten bei `ScaleByLowerValue=false` und bei Scale „Auto“;
   - Max/Min-Delta-Regel;
   - Parität über viele Tage aus dem Parquet-Bestand.

---

## 1. Offizielle Quellenlage (abgerufen 23.12.2026)

| Quelle | Inhalt zu Range XV | Wörtlich / sinngemäß |
|---|---|---|
| ATAS Help Center „Chart Periods and Types“ – https://help.atas.net/en/support/solutions/articles/72000602350 | RangeX, RangeXV, RangeUS, RangeZ sind „different modifications of the classic Range chart“ und unterscheiden sich v. a. in den Parametern. | „According to our company policy and the agreement with the author, we cannot disclose the exact algorithms used to build these chart types.“ Zu Range: „build a new bar whenever price moves a specified distance“. Zu Reversal: Parameter *Probe* und *Value*. |
| ATAS-Blog „The nuances and benefits of using Range XV“, 20.02.2020 – https://atas.net/blog/specific-of-the-range-xv-chart/ (auch https://atas.net/?p=66447) | nur allgemein: Kerzen aus „number of points the price passes after the opening or closing the previous candle“; bei Bewegung ohne Gegenwehr Kerzen in Reihe, Gegenfarbe bei Gegenwehr | „The principle of candle building in the Range XV format is closed in accordance with the agreement with its developer“. Keine Aussagen zu Open, Umkehr, Dochten, Gaps. |
| ATAS-Blog „Types of frames … Part 2“, 16.07.2018 – https://atas.net/blog/types-of-frames-in-the-atas-platform-and-their-application-part-2/ | RangeX/XV/US/Z „aimed at the elimination of some shortcomings of the classical range chart“ | „we cannot disclose the algorithms of their formation by agreement with the developer.“ |
| ATAS-Blog „Types of frames … Part 1“, 01.07.2018 – https://atas.net/blog/types-of-frames-in-the-atas-platform-and-their-application-part-1/ | klassischer Range-Chart: neue Bar erst nach Bewegung um den Sollwert; Bar „is always closed at the high or low“ | nichts zu Range XV |
| ATAS Help „Scale function“ – https://help.atas.net/en/support/solutions/articles/72000602462-scale-function | „Scale – defines the number of price levels that will be combined into a single level“; „Scale by Lower Level – determines how price levels are grouped when compression is applied“; „Auto“ wählt selbst | Die Rundungsrichtung und die Wirkung auf Range-Charts sind **nicht** dokumentiert. |
| docs.atas.net `IOnlineDataProvider.IsNewSession(prevTime, newTime)` – https://docs.atas.net/en/interfaceATAS_1_1Indicators_1_1IOnlineDataProvider-members.html | API-Methode für Sessionwechsel | nur als Suchtreffer gesehen, Seite nicht abgerufen; keine Range-XV-Aussage |

**Fazit:**
- Dokumentiert sind nur zwei Dinge: Range XV ist eine preisbasierte Range-Variante, und Scale fasst Preisstufen zusammen.
- **Alle konkreten Regeln unten sind ABGELEITET.** Sie gelten nur so weit, wie die Tests in §5 und §7 reichen.

---

## 2. Parameter

| Größe | Bedeutung | MNQ |
|---|---|---|
| `Period` P | Parameter des Charttyps „RangeXV“ (Bridge-Hello: `"chartType":"RangeXV","timeFrame":"4"`, ATAS 8.0.15.306) | 4 |
| `ChartScale` S | Chart-Scale (Preisstufen-Bündelung), Workspace `Trading321.ws`, `ScaleByLowerValue: true` | 1, 2 oder 4 (Sessionplan: London 2, New York 4) |
| Instrument-Tick | | 0,25 |
| Raster G | G = Tick × S (Bridge-Hello meldet `tickSize` = 0,25 × S) | S1 = 0,25 · S2 = 0,50 · S4 = 1,00 |
| Spanne R | R = P × G | S1 = 1,00 · S2 = 2,00 · S4 = 4,00 Punkte |

**Wichtig:** Ändert man die Scale, rechnet ATAS den ganzen Chart neu. „4RxV Scale 2“ und „4RxV Scale 4“ sind also zwei verschiedene Kerzenfolgen.
Scale „Auto“ ist für reproduzierbare Tests ungeeignet, weil die gewählte Scale nicht dokumentiert ist.

---

## 3. Spezifikation (Regelwerk)

Zustand je Kette: offene Kerze (O, H, L, C, Volumen, Bid, Ask, Trades, Footprint), `Oprev` (Open der Vorkerze),
`dir` (+1/−1/0 = Richtung der Vorkerze) und `nSess` (Zahl der in dieser Session schon geschlossenen Kerzen).

| # | Regel | Status |
|---|---|---|
| R1 | **Preisraster:** Für jeden Trade gilt `p' = floor(p / G) × G`, also auf die Stufe abgerundet (`ScaleByLowerValue=true`). Alle Kerzenwerte und der Footprint laufen auf `p'`. | ABGELEITET + GETESTET: 100 % der Trades in jedem Mitschnitt (z. B. 111 432/111 432 Scale 4 live); Ankertest §7 aus Scale-1-Rohtrades. `ScaleByLowerValue=false` ist UNBEWIESEN. |
| R2 | **Grenzen der offenen Kerze:** dir = +1 (Vorkerze aufwärts): oben = O + R, unten = Oprev − R. dir = −1: oben = Oprev + R, unten = O − R. Kettenstart (dir = 0): oben = O + R, unten = O − R. Gleichwertig: oben = max(O, Oprev) + R, unten = min(O, Oprev) − R. | ABGELEITET + GETESTET (§5) |
| R3 | **Range-/Fortsetzungsbedingung:** Die Kerze schließt, sobald ein Trade **strikt** jenseits einer Grenze liegt (`p' > oben` oder `p' < unten`). Ein Trade **auf** der Grenze schließt nicht. In Richtung der Vorkerze sind dafür R + 1 Stufe ab Open nötig. | GETESTET (Unit-Test #101002, Ankertest) |
| R4 | **Umkehrbedingung:** Gegen die Richtung der Vorkerze ist die Grenze `Oprev ∓ R`. Normalfall: Open = Oprev + R + 1 Stufe. Umkehr dann erst nach **2R + 2 Stufen** unter Open (Scale 4: 10 Punkte; Scale 2: 5 Punkte). | GETESTET (Unit-Test #97645, Ankertest) |
| R5 | **Close beim Abschluss** = überschrittene Grenze. Das gilt auch, wenn an der Grenze nie gehandelt wurde. Solange die Kerze offen ist, zeigt ATAS Close = letzter Trade. | GETESTET (geschlossene und offene Zwischenstände, §5) |
| R6 | **Docht:** High bzw. Low der schließenden Kerze reicht bis zum Preis des Bruchtrades. Dessen Volumen zählt NICHT zur schließenden Kerze. Auf der Bruchseite gilt immer: Docht-Extrem = Open der Folgekerze. | GETESTET: 306 555/306 555 Bar-Übergänge (OHLC der nativen Bars, alle Mitschnitte, mit Mehrfachzählung über Quellen) |
| R7 | **Open der nächsten Kerze** = gruppierter Preis des Bruchtrades (nicht Grenze + 1 Stufe). Startzeit = Zeitstempel des Bruchtrades. Danach: `Oprev ← O(alt)`, `dir ← Vorzeichen(Close − O)`. | GETESTET (Ankertest: Startzeit und Open 4 026/4 026) |
| R8 | **Gaps / Preissprünge** über mehrere Stufen zwischen zwei Trades: genau EIN Abschluss, keine Zwischenkerzen. Das neue Open liegt beliebig weit hinter der Grenze. Beobachtet: 86,5 % der Übergänge 1 Stufe, 9,3 % 2 Stufen, 2,6 % 3 Stufen, 0,7 % mehr als 4 Stufen, maximal 119 Stufen. | GETESTET (Unit-Test Sprung, OHLC-Analyse §5) |
| R9 | **Mehrere Preisstufen in einem Trade:** Ein Trade hat genau einen Preis. Ein Sweep über mehrere Stufen kommt als mehrere Einzeltrades (gleicher Zeitstempel, Feed-Reihenfolge) und wird Trade für Trade abgearbeitet. Liegt ein Teil eines Sweeps jenseits der Grenze, schließt der erste solche Trade die Kerze. Die restlichen Teiltrades gehören zur neuen Kerze und können dort ihrerseits Grenzen brechen. | ABGELEITET (Bridge-`trade`-Zeilen sind Einzeltrades; `cum`-Zeilen mit `p0/p1` werden NICHT für Kerzen benutzt). GETESTET indirekt durch Trades- und Footprint-Gleichheit im Ankertest. |
| R10 | **Zuordnung beim Bruchtrade:** Volumen, Bid- (Verkäufer-Aggressor) bzw. Ask-Volumen (Käufer-Aggressor), Delta, Trade-Zähler (`ticks`) und Footprint-Zelle des Bruchtrades gehören vollständig zur NEUEN Kerze. Die alte Kerze bekommt nur den Docht (R6). | GETESTET (Unit-Test #101002; Ankertest: v/bid/ask/ticks/fp 4 026/4 026) |
| R11 | **Gleiche Zeitstempel:** Es gilt die Reihenfolge des Datenstroms (ATAS `OnNewTrade` bzw. `recorder_sequence`). Zeitstempel allein reichen nicht (bis 189 Trades je Zeitstempel). | ABGELEITET + GETESTET (Ankertest in Feed-Reihenfolge) |
| R12 | **Sessionende:** Der letzte Trade vor der Pause schließt nichts. Die offene Kerze wird am Sessionende geschlossen, Close = letzter Trade (keine Grenze). Beispiel: Bar #37267 vom 02.12., Close 27376,5 bei Grenzen 27378,5/27372. | ABGELEITET (1 Fall direkt beobachtet; implizit im Ankertest) |
| R13 | **Sessionbeginn (ATAS `ns`):** Der erste Trade der neuen ATAS-Session eröffnet eine neue Kerze mit dir = 0. **Auch die zweite Kerze der Session** bekommt Grenzen ±R um ihr EIGENES Open (die Session-Erstkerze zählt nicht als Vorkerze). Ab der dritten Kerze gilt R2. | ABGELEITET + GETESTET: Ankertest 4 026/4 026 nur mit dieser Variante; native Sessionstarts 7/7 eindeutige Fälle passen nur zum Reset, 4 weitere passen zu beidem, 0 nur zur Kette. Die Ursache in ATAS ist unbekannt. |
| R14 | **Datenlücken innerhalb einer Session** (beobachtet: ATAS-Live-Feed 11, 25, 22 min ohne Trades am 03.12. nachts) setzen die Kette **nicht** zurück. | GETESTET (Ankertest läuft ohne Reset über diese Lücken: 4 026/4 026) |
| R15 | **Max/Min-Delta** je Kerze: weicht in 4–8 % der Kerzen ab, sobald das laufende Delta 0 berührt bzw. kreuzt. Die ATAS-Regel ist nicht bestimmt. Gehört nicht zum Barbau. | UNBEWIESEN / offen |
| R16 | **Sessiondefinition:** `ns` kam in allen Mitschnitten um 23:00:00 UTC (17:00 CST), auch sonntags (29.11.). Sommerzeit (17:00 CDT = 22:00 UTC), Feiertage und verkürzte Sessions sind nicht beobachtet. Der Sessionbeginn folgt den ATAS-Sessioneinstellungen des Instruments. | ABGELEITET (Nov./Dez.); Rest UNBEWIESEN |

### 3.1 Pseudocode (Referenz für einen deterministischen Builder)

```
G = 0.25 * scale ; R = 4 * G
for trade in session_trades_in_feed_order:                 # Session = ATAS ns-Fenster (Winter 23:00–22:00 UTC)
    p = floor(trade.price / G) * G
    if cur is not None:
        if dir == 0 or nSess < 2:   up, dn = cur.O + R, cur.O - R          # R13: erste ZWEI Kerzen der Session
        elif dir > 0:               up, dn = cur.O + R, Oprev - R          # R2
        else:                       up, dn = Oprev + R, cur.O - R
        if p > up or p < dn:                                               # R3/R4
            cur.C = up if p > up else dn                                   # R5
            cur.H = max(cur.H, p); cur.L = min(cur.L, p)                   # R6 (ohne Volumen)
            dir = sign(cur.C - cur.O); Oprev = cur.O; nSess += 1; emit(cur); cur = None
    if cur is None: cur = new_bar(start=trade.time, O=p)                   # R7/R8
    cur.add(p, trade.volume, trade.side)                                   # R10: H/L/C, V, Bid/Ask, ticks, Footprint[p]
at session end: if cur: cur.C = letzter Trade; emit(cur); reset(dir=0, Oprev=None, nSess=0)   # R12
```

---

## 4. Abhängigkeit vom Chartstart und Ankerregel

- **Bisheriger Projektstand:**
  - Die Kette hängt vom Start ab. Ein Kaltstart wird „nie synchron“.
  - Bei Scale 4 dauert das Einschwingen über 1 h (London-Replay 53 min, Asia-Replay 90 % nach 54 min, max. 77 min).
  - Beispiel 27.11. NY: Ein Kaltstart ab Trade 0 traf zufällig 224/224 Kerzen, ab Trade 1 dagegen 0/224.
  - Das gilt weiterhin **für Starts mitten in der Session** ohne ATAS-Zustand.
- **Neu (R13 und R14):** ATAS beginnt die Kette an jedem Sessionbeginn neu (beobachtet bei allen 11 Sessionstarts in den
  Mitschnitten) und setzt innerhalb der Session nicht zurück. Daraus folgt:
  - **Ankerregel:** Eine 4RxV-Kette wird immer ab dem ersten Trade des ATAS-Sessionbeginns gebaut (Winter 23:00 UTC,
    Sommer voraussichtlich 22:00 UTC, noch nicht geprüft). Benutzt werden alle Trades der Session lückenlos in Feed-Reihenfolge,
    mit R13 für die ersten zwei Kerzen.
  - **Ergebnis:** Die Kette ist dann unabhängig davon, wie viele Tage der ATAS-Chart geladen hat. Sie ist ohne ATAS-Zustand reproduzierbar.
    Belegt für Scale 2 über 12 h 10 min (§7).
  - **Bedingung:** Die Session muss **vollständig** vorliegen. Fehlt ein einziger Trade vor dem Auswertungszeitpunkt, kann die Kette
    abweichen. Tage mit Lücken (TickDB-Status `PARTIAL`) sind für 4RxV erst ab dem Ende der Lücke unsicher, und dort ist die Kette
    nur per Einschwingen wiederherstellbar. Solche Tage sind zu kennzeichnen.
  - **ATAS-Live-Chart:** Bei Feed-Ausfällen fehlen dem Live-Chart Trades, die das Server-Archiv hat (Beleg §7.3). Ein später
    neu geladener Chart hat dann andere Kerzen als der Live-Chart. Referenz ist deshalb immer ein **aus der Historie neu geladener** Chart.
- **Zeitzonen/Sessions im Bot:**
  - Die Sessionfenster London 08:00–11:00 und NY 09:30–12:00 sind **Handelsfenster**, keine 4RxV-Ankerpunkte.
  - Die Kette muss durch die ganze CME-Session (ab 17:00 CT) laufen. Der Wechsel zwischen Scale 2 und Scale 4 heißt dann nur: andere Kette anzeigen.
  - Beide Ketten laufen ab demselben Anker.
- **Kontrakt:**
  - Die Kette ist je Monatskontrakt zu bauen (z. B. MNQZ6).
  - `MNQ.CONT` (Endlos) springt am Rolltag um den Kalenderspread (270–330 Punkte). Ein Chart auf dem Monatskontrakt sieht diesen Sprung nicht.

---

## 5. Evidenztabelle

| Aussage | Dokumentiert | Abgeleitet | Getestet (womit, Umfang) | Ort des Belegs |
|---|---|---|---|---|
| Range XV ist preisbasiert, Algorithmus unter NDA | ja (§1) | – | – | ATAS Help/Blog |
| Scale bündelt Preisstufen | ja | – | – | ATAS Help „Scale function“ |
| Bündelung = abrunden (`ScaleByLowerValue=true`) | nein | ja | 100 % der Trades je Mitschnitt; Ankertest | `docs/ATAS_PARITY.md` §4RxV; `RangeXvParity` Stream-Prüfung |
| Kettenregel R2–R7, R10 (ab bekanntem ATAS-Zustand per `ResumeAfter`) | nein | ja | **Scale 1:** 2 753/2 753 (London-Replay 25.11.) und 3 156/3 156 (live NY 27.11.). **Scale 2:** 861/861 und 910/910. **Scale 4:** 263/263 und 224/224. Offene Zwischenstände 287–617 je Lauf, alle gleich. Felder: erster/letzter Trade, OHLC, V, Delta, Footprint. | `A:\Projects\FOB-atas-bridge\artifacts\atas-parity\rangexv-20261127-143929-6_8_7.json` und `…-30_34_9.json` (gitignored); Endpunkt `GET /api/backtest/mtf/parity/range-xv` |
| Scale 2, 5 907/5 907 Asia-Replay | nein | ja | Python-Nachbau | nur in `docs/ATAS_PARITY.md` genannt; **Skript nicht im Repo gefunden** |
| OHLC-Konsistenz der Kettenregel über alle nativen Bars | nein | ja | 306 785 Kerzenpaare (Mehrfachzählung über 62 RangeXV-Quellen; 138 011 eindeutige Kerzen; S1/S2/S4), davon 306 762 kettenkonform. Die 23 übrigen (11 verschiedene Kerzen): 7 zweite Sessionkerzen, 1 Session-Erstkerze, 1 Session-Schlusskerze, 2 letzte Kerzen am Mitschnittende. | diese Untersuchung, §7.1 |
| Docht-Extrem = Open der Folgekerze | nein | ja | 306 555/306 555 | §7.1 |
| Sessionreset, erste zwei Kerzen ±R (R13) | nein | ja | 7/7 eindeutige native Sessionstarts; Ankertest 4 026/4 026 (Variante A: Abweichung ab Kerze 2) | §7.2 |
| Kein Reset bei Datenlücken in der Session (R14) | nein | ja | Ankertest über 4 Lücken von 0,4 bis 25 min | §7.2 |
| Sessionende: Close = letzter Trade (R12) | nein | ja | 1 Fall (#37267, 02.12.) | §7.1 |
| Start C (ATAS-Zwischenstand der offenen Kerze übernehmen, dann nur Rohtrades) | nein | ja | 27.11. NY Scale 4: 588/602 Zwischenstände zur Laufzeit eindeutig, 14 gesperrt; 37 Starts mit 574/574 ATAS-Vergleichen gleich | `docs/START_C_2026-11-30.md` Z. 55, `docs/HANDOFF_CURRENT_STATE.md` Z. 1103; Unit-Tests `StartCTests.cs`; **kein gespeicherter Bericht** für 574/574 gefunden (nur in der Doku) |
| Kaltstart mitten in der Session nie sicher synchron | nein | ja | 27.11. NY: Trade 0 → 224/224 (Zufall), Trade 1 → 0/224 | `docs/DATA_READINESS_2026-11-17.md` §2 |
| Parquet-TickDB (Replay-Aufnahme) erzeugt ATAS-gleiche 4RxV-Kerzen | nein | ja | 894/894 Kerzen voll gleich bis zum ersten Feed-Ausfall des Live-Charts (01:16:29 UTC) | §7.3 |
| API-Parquet ≡ Replay-Aufnahme Tick für Tick | nein | ja | 357 661 = 357 661 Trades (03.12. 14:30–15:00), Zeitstempel ±ms | `docs/ASTRA_BERICHT_2026-12-23.md` §6.4 |
| Scale 4 ab Session-Anker | – | – | **nicht getestet** (es fehlen Rohticks ab 23:00 an einem Tag mit nativem Scale-4-Live-Chart) | – |
| Max/Min-Delta | – | – | weicht in 4–8 % der Kerzen ab | `docs/ATAS_PARITY.md` |

---

## 6. Vorhandener Code: Ort, Branch, Merge-Status, Abweichungen

### 6.1 Fundorte (alle Worktrees unter `A:\Projects\` geprüft)

| Komponente | Datei (Genesis-Worktree) | Inhalt |
|---|---|---|
| `RangeXvBarBuilder` | `src/TradingBot.Application/MarketState/FlowBars.cs` Z. 190–336 | R1–R10; `VerifiedAgainstAtas => true` (Z. 210); Einschwingen über Kandidatenmenge `Settled` (Z. 249–274); `OnGap` Z. 293; `ResumeAfter` Z. 297; `ResumeInBar` (Start C) Z. 308 |
| `MultiTimeframeHost` | `src/TradingBot.Application/MarketState/MultiTimeframeHost.cs` | eine Kette je Scale (Z. 167–169); `OnSessionStart` → `CloseOpenBar` = Neustart je Bot-Segment (Z. 220–228); `SwitchSession` ohne Lücke (Z. 240); Start C (Z. 198, 281); Signalsperre, solange nicht eingeschwungen (Z. 334–337) |
| `RangeXvParity` | `src/TradingBot.DevDashboard/Services/Mtf/RangeXvParity.cs` | Abgleich gegen native Bars eines Bridge-Mitschnitts (ResumeAfter + Kaltstart) |
| `RangeXvStartC` | `src/TradingBot.DevDashboard/Services/Mtf/RangeXvStartC.cs` | Übergabe aus ATAS-Zwischenstand |
| Endpunkte | `src/TradingBot.DevDashboard/Program.cs` Z. 690, 696, 703 | `/api/backtest/mtf/parity/start-c`, `/start-c/summary`, `/range-xv` |
| Sessionplan | `config/sessions/london-newyork.example.json` | `rangeXvScale` London 2 / NewYork 4 |
| Tests | `tests/TradingBot.Tests/MarketState/MultiTimeframeTests.cs` Z. 40–100, 344 | Fortsetzung (#101002), Umkehr/Gruppierung (#97645), Sprung, Einschwingen/Lücke, `VerifiedAgainstAtas` |
| | `tests/TradingBot.Tests/DevDashboard/StartCTests.cs` | 5 Tests Start C |
| | `tests/TradingBot.Tests/MarketState/AtasParityTests.cs` Z. 125 | Builder in der Paritätsabnahme |
| JS (PULSE 24) | `dashboard/public/pulse24/engine.js` (`Bars`, mode 4) + `dashboard/tests/pulse24.test.mjs` | gleiche Regel; Neustart nach Lücke (`t.gaps`) |
| TS (Command Center) | `dashboard/src/lib/cc/bars.ts` `RxvBuilder` (Z. 236 ff.) | Portierung von engine.js, **Scale fest 1**, Neustart nach 60 s ohne Trade; im Code als „Näherung, nicht gegen ATAS bestätigt“ markiert |
| Python | `research/atas-live-bridge/check_capture.py`, `check_sources.py` | nur Quellenprüfung (welche Bridge-Quelle welche Scale hat), **kein** Barbau. Die Python-Nachbauten (Asia 5 907, Start A/B/C) sind nicht im Repo. |
| Doku | `docs/ATAS_PARITY.md`, `docs/DATA_READINESS_2026-11-17.md`, `docs/DATA_ORIGIN_AND_START_2026-11-30.md`, `docs/START_C_2026-11-30.md` | Herleitung und Ergebnisse. **Veraltet:** `docs/MTF_BACKTEST.md` Z. 55 nennt noch `VerifiedAgainstAtas = false`. |

### 6.2 Branch- und Merge-Status (git geprüft)

- **Git-Historie** (`git log --all -S RangeXv`):
  - `9fb376de` (26.11., vorläufiges Modell)
  - `e46be89f` (26.11., Sperre)
  - `a288a2b1` (06.12., „feat(mtf): RangeXV/multi-timeframe engine …“)
  - `14f2abf8` (Doku)
  - `f23b3d90` (Tests)
  - Die Notizen von Hindsight („Branch feature/atas-workspace-bridge, uncommitted“) sind **überholt**: Der Code ist committet.
- **`a288a2b1`** ist Vorfahre von `main`, `origin/main` und `feature/project-genesis` (HEAD `e2cf85e8`).
- **Stand der Dateien:** `FlowBars.cs`, `RangeXvParity.cs` und `RangeXvStartC.cs` sind in `main`, `feature/atas-workspace-bridge`,
  `feature/atas-demo-strategy`, `feature/pulse-command-center` und Genesis **identisch** (`git diff` leer).
  **→ In feature/project-genesis gemergt.**
- **Belegdaten:** Mitschnitte und Paritätsberichte liegen nur in `A:\Projects\FOB-atas-bridge\artifacts\` (gitignored, ca. 6,7 GB), nicht im Genesis-Worktree.

### 6.3 Abweichungen des Codes von dieser Spezifikation

1. **Kein ATAS-Sessionreset (R13):**
   - Die Kette startet bei `OnSessionStart` der **Bot**-Segmente (London/NY, Datenlücke) neu und sonst nie.
   - ATAS dagegen startet um 23:00 UTC neu und nicht bei Lücken.
   - Bei Aufnahmen, die nur die Handelsfenster enthalten, ist damit **kein** Anker verfügbar, und der Bot muss einschwingen.
2. **Nach einem Neustart hält der Builder nur die erste Kerze ±R** (dir = 0). ATAS hält die ersten zwei. Ab Session-Anker
   ergibt das Abweichungen ab Kerze 2 (Ankertest: Variante A 1/4 026).
3. **Kandidatenmenge des Einschwingens ist unvollständig** (`FlowBars.cs` Z. 256: k ∈ [−(P+2), 5P+6], j ∈ [1, 4P+4]):
   - **Problem:** Zulässige Zustände mit tieferem Rücklauf gegen die Kerzenrichtung fehlen. Das betrifft Open bis j + P Stufen jenseits
     des Startpreises, abgedeckt sind nur P + 2.
   - **Simulation** (P = 4, synthetischer Pfad): In 228 von 1 761 Startpunkten (≈ 13 %) lag der wahre Zustand NICHT in der Menge.
   - **Folge:** `Settled = true` ist damit kein strenger Beweis der Gleichheit. In den bisherigen Abgleichen trat kein Fehler auf
     (ColdEqual = ColdCompared).
   - **Gleiche Grenzen** in `engine.js` und `cc/bars.ts` (k ∈ [−6, 26], j ∈ [1, 20]).
   - **Mit Session-Anker wird das Einschwingen überflüssig.**
4. **`cc/bars.ts` `RxvBuilder`:**
   - Scale fest 1 (passt nicht zu 4RxV Scale 2/4);
   - Neustart nach 60 s ohne Trade (ATAS setzt dort nicht zurück).
5. **Max/Min-Delta (R15):** unverändert offen.

---

## 7. Prüfungen dieser Untersuchung (23.12.2026, nur lesend)

Skripte (temporär, Scratchpad (lokales Sitzungs-Scratchpad, nicht im Repo)):
`check_bars.py`, `check_session.py`, `anchor_test.py`, `anchor_parquet.py`, `cand.py`. Der Algorithmus entspricht dem Pseudocode in §3.1.
Variante A = Reset nur für die erste Kerze (heutiger C#-Code), Variante B = R13.

### 7.1 OHLC-Konsistenz aller nativen Bars

- **Umfang:** 62 RangeXV-Quellen (Period 4) in 17 Mitschnitten, geschlossene Bars inkl. Historie.
- **Kettenregel:** 306 762 von 306 785 Kerzenpaaren kettenkonform (Aufschlüsselung der Ausnahmen siehe §5).
- **Docht = Folge-Open:** 306 555/306 555.
- **Historie im Mitschnitt:**
  - Bei Scale 2/4 liefert die Bridge die Historie jeweils ab dem ATAS-Sessionbeginn (`ns`, 23:00:00 UTC).
  - Scale-1-Quellen beginnen später (00:01, 03:03, 12:36 UTC). Vermutete Ursache: Bar-Limit, nicht geprüft.
- **Abweichungen zwischen Quellen:**
  - 7 gleiche Bar-Startzeiten mit unterschiedlichem OHLC, davon 6 innerhalb des Replay-Mitschnitts 25.11. Scale 1.
  - Ursache: Indexversatz bei gleichem Zeitstempel.
  - Kein Hinweis auf Startabhängigkeit zwischen verschieden geladenen Charts.

### 7.2 Ankertest Scale 2 (Mitschnitt `20261202-225508`)

- **Eingang:** Quelle 1, MNQ-M1-Chart mit Scale 1, also echte 0,25-Rohtrades: 902 417 Trades ab 02.12. 23:00:00 UTC.
  Kein ATAS-Zustand als Eingabe.
- **Referenz:** Quelle 5, native ATAS-„RangeXV 4“, Scale 2, Live-Kerzen #37268–#41293 (4 026 Kerzen, 23:00 – 03.12. 11:10 UTC),
  Indizes lückenlos.
- **Variante B:** **4 026/4 026** Kerzen voll gleich. Verglichen: Startzeit (exakt), O/H/L/C, Volumen, Bid, Ask, Trades,
  Footprint je Stufe. Dasselbe Ergebnis mit den gruppierten Trades der Quelle 5 (Fenster 23:00–01:00: 740/740).
- **Variante A:** erste Abweichung bei Kerze 2 (#37269). Nativ O 27365,5 · H 27368,5 · L 27364 · C 27367,5 · V 14;
  Variante A C 27363,5 · V 34.
- **Datenlücken:** Der Rohstrom hat 4 Lücken (01:16:29–01:27:39, 01:28:56–01:53:45, 02:02:04–02:23:57, 02:38:51–02:39:17 UTC).
  Dem ATAS-Live-Chart fehlten dieselben Trades (Volumen gleich), und er hat dort **nicht** zurückgesetzt (R14).

### 7.3 Parquet gegen native Bars (gleicher Tag)

- **Eingang:** `F:\ATAS_Data\TickDB\MNQ\MNQZ6\2026\2026-12-03.parquet`, eine unabhängige ATAS-Replay-Aufnahme
  (`TradesAndGeneratedBestPrices`, Ticks, 100x) vom 15.12. Reihenfolge `recorder_sequence`, Preis = `price_ticks` × 0,25.
- **Variante B:** **894/894** Kerzen voll gleich (OHLC, V, Bid, Ask, Trades, Footprint) von 23:00:00 bis 01:16:25 UTC.
  - Danach fehlen dem Live-Chart die Trades der Feed-Ausfälle, die das Parquet hat. Ab dort ist der Vergleich nicht mehr aussagekräftig.
  - Nimmt man die Ausfall-Fenster aus dem Parquet heraus, bleibt die erste Abweichung direkt an der Lückengrenze
    (nur V/Ask/Trades, Grenztrades). Nicht weiter untersucht.
- **Startzeiten:** Sie weichen zwischen Replay-Aufnahme und Live im Millisekundenbereich ab. Die Gleichheit wurde deshalb über die
  Reihenfolge der Kerzen geprüft, nicht über Zeitstempel.

---

## 8. Paritätstestplan mit unserer historischen Tickdatenbank (Parquet)

### 8.1 Vorbereitung im Code (zuerst, mit Unit-Tests)

1. `RangeXvBarBuilder` um einen **ATAS-Session-Anker** erweitern:
   - Reset am ATAS-Sessionbeginn mit „erste zwei Kerzen ±R“ (R13);
   - Sessionende schließt am letzten Trade (R12);
   - kein Reset bei Datenlücken in der Session (R14).
   Den heutigen Modus (Segment-Neustart + Einschwingen) für Mid-Session-Starts beibehalten.
2. Unit-Tests aus den Fällen in §7, mit wenigen Trades nachgestellt:
   - #37268 (Session-Erstkerze mit 1 Trade);
   - #37269 (zweite Kerze mit ±R);
   - #37267 (Sessionende).
3. Den Python-Prüfer aus §7 als `research/…/rangexv_anchor_check.py` ins Repo übernehmen: unabhängige zweite Implementierung, C# ↔ Python Bar für Bar.
4. Optional: die Kandidatenmenge auf alle zulässigen Zustände erweitern (k bis −(j + P)), damit `Settled` ein echter Beweis ist.

### 8.2 Stufe 1 – sofort möglich, ohne ATAS: vorhandene native Bars gegen Parquet

Benötigt: Tagesdateien des **Monatskontrakts MNQZ6** für diese Handelstage aus dem Genesis-Download (API).

| Handelstag (Session ab 23:00 UTC Vortag) | Native Referenz im Mitschnitt | Scale | Kerzen (ca.) | Felder |
|---|---|---|---|---|
| 25.11. (24.11. 23:00 – 25.11. 08:39) | `20261127-143929` Quellen 9/10/13/19/22/25/31 bzw. 14/20/26/34 | 4 bzw. 2 | 2 052 / 7 720 | hist: t, tLast, OHLC, V, Bid, Ask, Delta, Trades, Max/Min-Delta (ohne Footprint) |
| 27.11. (26.11. 23:00 – 27.11. 16:54) | `20261127-154739` Quelle 3 (Scale 4), `20261127-143929` Quelle 36 (Scale 2) | 4 / 2 | 3 227 / 10 944 | hist + live (live mit Footprint) |
| 30.11. (29.11. 23:00, Sonntag – 30.11. 19:28) | `20261130-192153` Quelle 3, `20261130-170426` Quelle 3 | 2 / 4 | 13 963 / 3 207 | hist + live |
| 02.12. (01.12. 23:00 – 02.12. 22:00) | `20261202-225508` Quelle 5 (hist) | 2 | ≈ 9 500 | hist |
| 03.12. (02.12. 23:00 – 03.12. 11:10) | `20261202-225508` Quelle 5 (live) | 2 | 4 026 | live, mit Footprint, Live-Feed-Lücken beachten |
| 04.12. (03.12. 23:00 – 04.12. 05:20) | `20261204-031839` Quelle 16 | 2 | 4 404 | hist + live |
| 07.12. (06.12. 23:00, Sonntag – 07.12. 21:58) | `20261207-212312` Quelle 3 | 2 | 19 510 | hist + live |

Das sind zusammen ≈ 8 500 Scale-4- und ≈ 70 000 Scale-2-Kerzen über 7 Sessions, darunter 2 Sonntagsöffnungen.

- **Vorbehalt Live-Abschnitte:** Live-Abschnitte können Feed-Ausfälle enthalten (siehe §7.3). Bewertet wird deshalb bis zum ersten Ausfall.
  Ausfälle findet man über Rohstrom-Lücken > 60 s.
- **Nebenbefund Thanksgiving:**
  - Der Handelstag 27.11. (ab 26.11. 23:00 UTC, also Thanksgiving-Abend) ist der Freitag nach Thanksgiving.
  - Die CME-Session ist verkürzt; den Schlusszeitpunkt habe ich nicht geprüft.
  - Damit liefert dieser Tag auch einen ersten Hinweis zu R16.

### 8.3 Stufe 2 – neuer Referenzexport aus ATAS (für den Nachweis über viele Tage)

Nur mit Freigabe und nur im ruhenden ATAS-Arbeitsbereich. Kein Eingriff in laufende Demo/Bridge/Recorder. Der Export ist ein
lesender Indikator auf einem **neu geladenen** Chart (kein Live-Chart).

- **Chart:** MNQ-**Monatskontrakt**, „RangeXV“, Period 4, Scale **2** und **4** (je ein Chart), `ScaleByLowerValue = true`.
  Ladetiefe so, dass alle Zieltage vollständig im Chart liegen. Die ATAS-Sessioneinstellung wird protokolliert.
- **Format:** JSON Lines, eine Zeile je Kerze. Kopfzeile mit `atasVersion`, `instrument`, `contract`, `chartType`, `period`,
  `chartScale`, `scaleByLowerValue`, `tickSize`, `sessionTemplate`, `loadedFromUtc`, `exportedUtc`.
  Je Kerze:
  - **Kennung und Zeit:** `bar` (Index), `ns` (IsNewSession), `t` (Zeit des ersten Trades), `tLast`;
  - **Preise und Mengen:** `o`, `h`, `l`, `c`, `v`, `bid`, `ask`, `delta`, `ticks` (Trades), `maxDelta`, `minDelta`;
  - **Footprint:** `fp` = Liste `{p, b, a}` je Stufe (für historische Kerzen per `GetCandle(i)` und Preisstufen des Candles,
    nicht nur live).
- **Umfang:** mindestens **20 vollständige Handelstage je Scale** (Scale 4 ≈ 3 000–3 500 Kerzen/Tag ⇒ ≥ 60 000; Scale 2 ≈ 14 000/Tag ⇒ ≥ 250 000).
  Die Tage müssen enthalten:
  - mindestens 2 Sonntagsöffnungen;
  - einen Tag vor und einen nach einer **Sommerzeitumstellung** (Session-Anker 22:00 statt 23:00 UTC);
  - einen Feiertag bzw. eine verkürzte Session;
  - einen Rolltag (Monatskontrakt!);
  - mindestens 2 Tage mit starken News-Gaps (CPI/FOMC);
  - je einen ruhigen Asia-Abschnitt.
- **Schwelle:** Nach der „Rule of Three“ belegen ≥ 3 000 fehlerfreie Kerzen eine Fehlerquote < 0,1 % (95 %).
  Ziel ist aber **100 %**: Jede einzelne Abweichung muss erklärt werden (Datenlücke, Regelfehler, Feed-Unterschied).

### 8.4 Abgleichverfahren und Akzeptanzkriterien

- **Bot-Eingang:** nur Parquet-Ticks des Handelstags (Monatskontrakt), Reihenfolge `recorder_sequence`/`source_sequence`,
  Preis `price_ticks` × 0,25. Anker = erster Trade ab ATAS-`ns`. Keine ATAS-Werte als Eingabe.
- **Ausrichtung:** Kerze n des Bots gegen Kerze n der Session in ATAS. Startzeit nur mit Toleranz ±5 ms vergleichen, weil die
  API-Zeitstempel ±ms abweichen. Gezählt wird nicht nach Zeit: Zuordnung über die Tradeanzahl seit Sessionbeginn und das Open.
- **Pflichtfelder (müssen exakt gleich sein):** O, H, L, C, V, Bid, Ask, Delta, Trades, Footprint je Stufe (wenn exportiert),
  Zahl der Kerzen je Session.
- **Getrennt berichtet (kein Abnahmekriterium):** Max/Min-Delta, Zeitstempel-Abstand.
- **Datenqualität:** Tage mit `PARTIAL`, Lücken > 60 s oder `endGapSeconds` > 0 werden nur bis zur ersten Lücke bewertet und
  getrennt ausgewiesen. Es wird nichts aufgefüllt.
- **Bericht:** je Tag und Scale Anzahl gleich / verglichen, erste Abweichung (Kerze, Trade-Index, Feld, ATAS | Bot), Verdict.
  Ablage in `artifacts/atas-parity/` (nicht in „Ergebnisse“), Rohdaten nicht committen.
- **Abnahme:** 100 % gleiche Kerzen auf allen Tagen ohne Datenlücke, für Scale 2 **und** Scale 4. Erst danach darf eine
  4RxV-Strategie auf historischen Parquet-Daten als „ATAS-gleich“ gelten.

---

## 9. Was weiterhin unbewiesen ist

1. **Scale 4 ab Session-Anker mit Rohticks:** Die Regel ist bei Scale 4 nur ab bekanntem ATAS-Zustand (224 + 263 Kerzen) und per
   OHLC-Konsistenz geprüft, nicht ab 23:00 aus Ticks. Dafür ist Stufe 1 nötig: Parquet für 25./27./30.11.
2. **Warum ATAS zwei Kerzen zurücksetzt (R13):** Das ist empirisch belegt (4 026 Kerzen, 7 eindeutige Sessionstarts), der
   Mechanismus ist aber unbekannt. Möglich sind Sonderfälle, etwa wenn die Session-Erstkerze Grenzen nur berührt.
3. **Sessionanker außerhalb von Nov./Dez. 2026:**
   - Sommerzeit (22:00 UTC);
   - Feiertage und verkürzte Sessions;
   - Wochenend-Wiedereröffnung bei abweichender ATAS-Sessionvorlage.
4. **Andere Einstellungen:** `ScaleByLowerValue = false` und Scale „Auto“.
5. **Max/Min-Delta** bei Nulldurchgang.
6. **Gleichheit über viele Tage:** API-Parquet und ATAS-Chart wurden Tick für Tick nur in Stichproben verglichen (30 min bzw. 6,5 min).
   Die Kerzengleichheit aus Parquet ist bisher nur für 894 Kerzen (Replay-Parquet) belegt.
7. **Start C (574/574):** Es gibt dafür keinen gespeicherten Bericht im Repo oder in `artifacts/atas-parity`. Die Zahl steht nur in
   der Doku und in Hindsight. Der Endpunkt kann es aus dem Mitschnitt `20261127-143929` neu erzeugen.
8. **Python-Nachbau (Asia 5 907 Kerzen) und Start-A/B/C-Analyse:** Die Skripte sind nicht im Repo auffindbar.
