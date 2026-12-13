# ATAS-Demo-Strategie B/R0 – „FOB · NY-POC + Eröffnungs-Pullback · DEMO“ (Stand 13.12.2026, Adapter 1.3.0)

Orders gehen **nur** an ein Portfolio, das ATAS selbst als **Simulator** meldet **und** das du ausdrücklich freigegeben hast.
Keine Echtgeld-, Prop-Eval- oder Funded-Orders. Die „OF Live Bridge (read-only)“ bleibt unverändert lesend.

## Montag: Start per Doppelklick (`START-TRADING-DEMO.cmd`)

1. **`START-TRADING-DEMO.cmd`** im Repo-Hauptordner doppelklicken. Das Skript (`scripts\start-trading-demo.ps1`) macht Folgendes:
   - Es startet Backend (`:5034`), Dashboard (`:5899`) und ATAS, aber jeweils nur, wenn sie noch nicht laufen.
   - Es legt den gemeinsamen Tick-Ordner fest: `%APPDATA%\FOB\fob-local.json`. Auf diesem PC ist das `D:\FOB-Ticks`. C: wird bei weniger als 50 GB frei nicht genommen, die Werks-Partition nie.
   - Es zeigt den freien Platz an.
   - Es prüft, ob die installierte Strategie- und Recorder-Version zum Repo passt.
   - Es öffnet **http://127.0.0.1:5899/demo**.
   - Es schaltet **nichts scharf**, ändert keine Strategie-Einstellung und löscht oder verschiebt keine Aufnahme.
   - Probelauf ohne Start: `scripts\start-trading-demo.ps1 -DryRun`
2. **In ATAS:**
   - mit dem **ATAS-Simulator** verbinden
   - Chart **MNQH7** (Monatskontrakt, nicht Endlos-„MNQ“) öffnen: **1 Minute, Scale 1**, mindestens 5 Tage laden
   - Indikator **„FOB Tick-Recorder (nur lesend)“** hinzufügen, Feld „Speicherordner“ **leer** lassen
   - Strategie **„FOB · NY-POC + Eröffnungs-Pullback · DEMO“** hinzufügen:
     - Portfolio = Simulator-Portfolio
     - dieselbe Kennung unter „Freigegebenes Sim-Portfolio“ eintragen
     - Strategie starten
3. **Kontrollzentrale oben auf `/demo`:**
   - 18 Punkte mit ✓ OK / ! PRÜFEN / ✕ FEHLT / i INFO.
   - Jeder fehlende Punkt nennt die konkrete Handlung.
   - „Nächster Schritt“ steht ganz oben.
   - Bereit ist alles bei „Alles bereit – Strategie beobachtet (nicht scharf)“.
4. **Scharf schalten nur bewusst** in ATAS: Aktion „Neue Einstiege erlauben (scharf schalten)“. Danach zeigt die Kontrollzentrale „Alles bereit – Strategie ist scharf (nur ATAS-Simulator)“.
5. **Trades:** `/demo` → **Trades** (`/demo?a=trades`). Dort stehen Signal, ATAS-Demo-Fill, Modell-Fill, Ergebnis und **Abspielen**.

### Kontraktwechsel MNQZ6 → MNQH7 (Adapter 1.3.1, Recorder 1.3.0)

**Montag, 14.12.2026: im Chart `MNQH7` wählen.** Den Endloskontrakt „MNQ“ und `MNQZ6` nicht wählen.

| Prüfung | Verhalten (fail-closed) |
|---|---|
| Monatskontrakt erkannt? | Gehandelt wird `Security.Code`. Er muss ein Monatskontrakt sein (`FuturesContract`). Der Endloskontrakt „MNQ“ wird gesperrt („Kein Monatskontrakt“), denn sein Verlauf ist über den Roll verkettet. |
| Front-Monat? | Rolltermine kommen nur aus dem **CME-Rollkalender** `config/calendars/cme-equity-rolls.json` (alle Quartale 2026/2027, Regel: Montag vor dem dritten Freitag). Startskript, Adapter (`rolls.json`), Recorder (eingebettet) und Dashboard lesen dieselbe Datei. Z6: Rolltermin **Mo 14.12.2026**, letzter Handelstag Fr 18.12.2026. Ab dem CME-Handelstag Mo 14.12. (beginnt So 18:00 ET) ist nur `MNQH7` erlaubt, `MNQZ6` wird gesperrt. Nach dem letzten Kalendereintrag (Z27, Rolltermin 13.12.2027) sperrt der Bot, bis der Kalender ergänzt ist. Weicht der Kalender des installierten Adapters oder Recorders vom Repo ab, zeigt die Kontrollzentrale „neu bauen und installieren“. |
| NY-Vortagsprofil aus anderem Kontrakt? | Nein. Die Engine ist an genau einen Kontrakt gebunden (`Br0LiveEngine.Contract`). Alle Kerzen kommen aus dem Chart dieses Kontrakts. Wechselt der Kontrakt ohne Neuberechnung, sperrt der Adapter alle Signale und entschärft. Ein Profil wird nie übertragen. Das Dashboard zeigt das Profil nur grün, wenn Profil-Kontrakt = gehandelter Kontrakt. |
| Gespeicherte Position eines anderen Kontrakts | Sie wird nie übernommen. Der Bot sperrt mit Klartext (z. B. „gehört zu MNQZ6, der Chart handelt MNQH7“). |
| Tick-Recorder | Er legt einen Ordner je Monatskontrakt an (`MNQZ6`, `MNQH7`). Ein Endloskontrakt landet getrennt in `<Name>_endlos`. Die Kontrollzentrale warnt, wenn der Recorder einen anderen Kontrakt aufnimmt als die Strategie handelt. |
| Journal und Replay | Ein Lauf hat genau einen Kontrakt (`run.json`). Trade-Zeile und Replay-Kopf zeigen ihn. Die Replay-Daten liegen im selben Lauf-Ordner. |

**Folge für Montag:**
- Das Vortagsprofil ist die NY-Session vom Fr 11.12. aus **MNQH7-Daten**.
- Liefert der Chart diese Session nicht, steht „NY-Session … fehlt“. Dann gibt es keinen V1-Trade und kein Ersatzlevel.
- Laut CME-Rollkalender ist H7 erst ab Mo 14.12. Front. Am Fr 11.12. war noch Z6 Front, das H7-Volumen kann dünner sein. Ob die H7-Session vom 11.12. trägt, zeigt erst ATAS am Montag.

### Technischer Simulator-Test (getrennt von B/R0)

Mit der Aktion **„Technischer Testtrade …“** prüfst du die Kette Signal → Order → Fill → Stop+Ziel → Ausstieg → Journal → Replay, ohne auf ein B/R0-Signal zu warten.

**Scharf schalten musst du dafür nicht von Hand.** Der Test schaltet sich mit derselben Simulatorprüfung selbst scharf.

**Nach dem Test ist die Strategie IMMER wieder NICHT scharf.** Das gilt auch, wenn sie vorher scharf war (Journal: `tech-test-refused` oder `tech-test-end`). Für B/R0 schaltest du danach bewusst neu scharf.

Jeder Abbruchpfad entschärft (`DemoTechGuard`, per Regressionstest abgesichert):
- nicht gestartet: Kern nicht bereit, Position offen, Scharfschalten abgelehnt, Order-Gate gesperrt, **kein Ask-Kurs**, Signal vom Order-Controller abgelehnt, Ausnahme beim Signal oder beim Senden, Test läuft bereits
- beendet: Position flach, Order abgelehnt oder Bot gesperrt, **Zeitgrenze 15 Minuten**

Entschärfen sperrt nur neue Einstiege. Es storniert **keine** Schutzorders. Stop, Ziel und Close-out bleiben beim Order-Controller.

**Bedingung:** Das volle Order-Gate muss frei sein, das heißt:
- Simulator positiv erkannt
- Portfolio freigegeben
- scharf geschaltet
- Echtzeitdaten
- Chart ok
- keine fremden Orders
- keine offene Position

**Ablauf:**
- 1 Order: Long **3 MNQ** Market (gleiche Kontraktzahl wie B/R0, derselbe Order-Controller).
- Stop 10 Punkte unter dem Ask, Ziel 2R (OCO).
- Close-out nach 10 Minuten, falls weder Stop noch Ziel getroffen wurde.

**Kennzeichnung:**
- Art `TECH-TEST`, Signal-Id `TECH-…`.
- Im Dashboard trägt der Trade das Etikett „TECHNISCHER TEST · zählt nicht“.
- Er zählt **nie** in „Heute“, Ergebnisse oder Statistik. Shadow-Modell und B/R0-Engine sehen ihn nicht.
- Die B/R0-Tagesregel bleibt unberührt, denn der Test hat den gleichen Session-Tag und die Art ist nicht V1.

**Abnahme (Checkliste):**
1. Journal-Ereignisse `tech-test` → `entry-send` → `order-send` → `fill` (ATAS-Demo-Fill) → `protect-send` → `fill` (Stop, Ziel oder Close-out) → `exit`.
2. In ATAS: eigene Orders mit Kommentar `FOB:TECH-…`. Nach dem Ausstieg ist keine Bot-Order mehr offen, die Position ist flach.
3. `/demo?a=trades`: Die Zeile mit Etikett zeigt Demo-Einstieg und -Ausstieg, Netto nach Gebühren und **Abspielen** (Ticks/Kerzen werden während des Tests mitgeschrieben).
4. ATAS neu starten (nur ohne offene Position): Der Trade steht weiter im Journal.
5. Die Kontrollzentrale zeigt danach „nicht scharf“. Das Journal enthält `tech-test-end`.

## Kurzanleitung (ein Bildschirm)

**Gleichzeitig laufen:** ATAS (verbunden mit **ATAS Sim**) mit einem **MNQ-1-Minuten-Chart**. Für die Anzeige zusätzlich das Backend (`:5034`) und das Dashboard (`:5899`, Seite **Demo-Bot**).

1. **Einmalig installieren:**
   ```
   powershell -ExecutionPolicy Bypass -File research\atas-demo-strategy\build.ps1
   powershell -ExecutionPolicy Bypass -File research\atas-demo-strategy\install.ps1
   ```
   Das Skript schreibt in `%APPDATA%\ATAS\Strategies`. Es beendet nichts. Läuft ATAS mit einer alten Version, bricht es ab.
2. **ATAS starten** (nicht während einer laufenden Aufnahme neu starten). Verbindung **ATAS Sim** herstellen.
3. **Chart öffnen:** Monatskontrakt (am 14.12.2026: **MNQH7**; Endloskontrakt „MNQ“ wird gesperrt), Zeitrahmen **1 Minute** (Typ „Zeitrahmen“, M1, kein Range/Tick), **Chart-Scale 1** (Preis-Gruppierung aus). Mindestens die **letzten 5 Handelstage** laden, sonst fehlt das Vortagsprofil. Bei falschem Instrument, Zeitrahmen oder Scale rechnet der Bot nicht und steht im Dashboard auf „CHART GESPERRT“ mit Grund.
4. **Strategie hinzufügen:** im Chart **Strategien** öffnen und **„FOB · NY-POC + Eröffnungs-Pullback · DEMO“** wählen.
5. In der Strategie als **Portfolio** dein ATAS-Sim-Konto wählen. Dieselbe Kennung bei **„Freigegebenes Sim-Portfolio (exakte Kennung)“** eintragen.
6. Strategie in ATAS **starten** (Start-Schalter der Strategie).
7. Unter **„Aktionen“** das Häkchen **„Neue Einstiege erlauben (scharf schalten)“** setzen. Es springt danach wieder zurück; das ist eine Einmal-Aktion.
8. Kontrolle: Dashboard **Demo-Bot → Jetzt**. Dort steht „WARTET · FEED LEBT“, oder es steht da, warum der Bot gesperrt ist. Die Kachel **„Strategie / Chart“** muss „Chart passt“ zeigen (Chart-Tick 0,25 = Kontrakt-Tick 0,25, TimeFrame M1).

| Aktion in ATAS (Gruppe „Aktionen“) | Wirkung |
|---|---|
| **Neue Einstiege erlauben (scharf schalten)** | Nur möglich, wenn ATAS „Simulator“ meldet und das Portfolio freigegeben ist. Sonst ist der Grund im Journal. |
| **Neue Einstiege stoppen** | Keine neuen Einstiege. Eine offene Position behält Stop und Ziel. |
| **Eigene Demo-Orders stornieren und eigene Demo-Position glattstellen** | Storniert nur Orders mit Bot-Kennung `FOB:`. Glattgestellt wird nur, wenn die gemeldete Position genau der eigenen entspricht, sonst gesperrt. |
| **Sperre nach Abgleich aufheben** | Nur, wenn die gemeldete Position der eigenen entspricht und keine eigenen Orders offen sind. |
| **Technischer Testtrade (nur ATAS-Simulator …)** | Nur bei freiem Order-Gate und ohne offene Position. Long 3 MNQ, getrennt als `TECH-TEST` geführt, zählt nie zu B/R0 (siehe oben). |

**Deinstallieren:** `powershell -ExecutionPolicy Bypass -File research\atas-demo-strategy\uninstall.ps1`.
Vorher die Strategie aus den Charts entfernen. Das Journal `%APPDATA%\FOB\atas-demo` bleibt erhalten.

## 1. Welche Strategie läuft wo (geprüft am Code, 11.12.2026)

| Bereich | Strategie heute | Quelle |
|---|---|---|
| Backtest / Forschung (B/R0, Eval60, Geld, Vorwärtstest) | **B/R0** = NY-POC V1 + OIP-P (ohne Deltafilter), 3 MNQ fest, Market | `OrderflowV2Service` (`FwdCandidates`, `Evaluate` + `DetectOip`) |
| Paper-Desk | **`fehlausbruch-delta-v1`** (nicht B/R0, unverändert) | `PaperService` → `SetupBacktestStrategy` |
| Dashboard | zeigt Forschungsläufe; neu **Demo-Bot** (liest das Journal) | `dashboard/src/pages/DemoBot.tsx` |
| ATAS | vorher nur Lese-Indikatoren (OF Live Bridge, Recorder). Neu: **„FOB · NY-POC + Eröffnungs-Pullback · DEMO“** (ChartStrategy) | `research/atas-demo-strategy/` |

**Gemeinsamer Kern:**
- `Br0Core` (`src/TradingBot.Application/Strategies/Research/Br0Core.cs`) setzt die vorhandenen Detektoren zusammen.
- `Br0LiveEngine` (`src/TradingBot.AtasDemo`) speist diesen Kern Kerze für Kerze.

**Beleg** (`GET /api/backtest/ofv2/br0/parity?causal=true&live=true`, alle 448 Forschungssessions):

| Prüfung | Ergebnis |
|---|---|
| Referenzpfad gegen Kern | **180 / 180 Signale gleich** (Art, Zeit, Richtung, Signalkurs, Stop) |
| Kausalität | **74 016 Präfix-Läufe, 0 Abweichungen**: Signale bis Minute k hängen nur von Kerzen bis k ab |
| Live-Klasse | **`Br0LiveEngine` Kerze für Kerze: 180 / 180 gleich** |

**Ausführung** (nur für Signale, die in Echtzeit entstehen):
- Market-Order, 3 MNQ.
- Stop = Signalstop.
- Ziel = 2 R ab dem **tatsächlichen** Durchschnittsfill, als OCO-Paar.
- Close-out 5 min vor Sessionende.
- Eine Position. OIP-P nur vor dem ersten V1-Einstieg des Tages.

Konfiguration wie `e60-20261211-011303`:
- Sessionfenster: London 08:00–11:00 Europe/London, New York 09:30–12:00 America/New_York, aus `config/sessions/london-newyork.example.json`.
- NY-POC: aus der NY-Session des vorherigen Wochentags, Raster 4 Ticks.
- Nicht übernommen (wie verlangt): kein 4RxV-Wechsel, kein Tagesstopp, kein Rauschband, kein Limit.

### Die Handelsregel in fünf Sätzen
1. Gehandelt wird nur in London (08:00–11:00 Londoner Zeit) und New York (09:30–12:00 New Yorker Zeit). Kurz vor Sessionende wird glattgestellt und nicht mehr eingestiegen.
2. Hauptsignal V1: Der Preis reagiert am Volumen-POC der New-York-Session des vorherigen Wochentags. Das heißt Berührung und Rückeroberung, oder Durchbruch mit gehaltenem Rücktest. Entschieden wird erst am Schluss der 1-Minuten-Kerze.
3. Zusatzsignal OIP-P: Nach dem Eröffnungsimpuls der Session kommt ein Rücksetzer, dessen Bestätigungskerze in Impulsrichtung schließt. Das gilt ohne Deltafilter und nur, solange heute noch kein V1-Einstieg ausgeführt wurde.
4. Der Einstieg erfolgt sofort per Market-Order mit 3 MNQ. Der Stop liegt am Signalstop hinter der Struktur, das Ziel bei 2 R vom tatsächlichen Einstiegspreis.
5. Es gibt immer höchstens eine Position; Signale während einer offenen Position verfallen. Fehlt das Vortagsprofil, gibt es kein V1 und kein Ersatzlevel.

**Tag ohne Einstieg:** New York, 01.10.2026. Der NY-POC des Vortags war vorhanden. Es gab aber keine bestätigte Reaktion daran (Berührung ohne Rückeroberung bzw. Durchbruch ohne gehaltenen Rücktest) und keinen bestätigten Eröffnungs-Pullback. Deshalb kein Einstieg. Quelle: Paritätslauf, Feld `noEntryExample`.

## 2. ATAS-Adapter

**Entscheidung (drei Sätze):**
- Der Kern läuft **in der ATAS-DLL**, nicht in einem lokalen Dienst. So gibt es zwischen Kerze, Entscheidung und Order keine Netzwerkstrecke, die ausfallen oder doppelt senden kann.
- Die getesteten net8-Bibliotheken (`TradingBot.AtasDemo` samt Application/Domain/Core/Backtesting, ohne privates Modul) laden in den .NET-10-Prozess von ATAS aus `Strategies\FOB-Demo-lib`.
- Der Adapter übersetzt nur ATAS-Ereignisse in Kern-Ereignisse und Kern-Kommandos in ATAS-Orders. Regeln, Gate und Zustandsmaschine sind ohne ATAS getestet.

**API-Grundlage** (per Reflection aus der installierten Version 8.0.16 ausgelesen, nicht geraten):
- Basisklasse: `ChartStrategy`, darin `OpenOrder`, `ModifyOrder`, `CancelOrder`, `State`.
- Order-Rückmeldungen: `ExtendedIndicator.OnOrderChanged` / `OnOrderRegisterFailed` / `OnNewMyTrade`.
- Kontoart: `Portfolio.AccountKind` mit den Werten `Unknown | Live | Demo | Prop | Simulator`, dazu `Portfolio.IsRealAccount` und `Extensions.IsReplay(Portfolio)`.
- Connector: `IsSupportedStopOrders`, `IsSupportedServerOCO`.
- Lokal konfiguriert ist ein eigener Connector-Typ `AtasSimConnectorSettings` („ATAS Sim“).
- Build gegen diese Version: grün. Ladetest in .NET 10: Instanz erzeugt, Standard „nicht scharf“, ATAS-Zustand `Stopped`.

**Sicherheitsregeln (fail-closed, `DemoGate`):**

| Regel | Umsetzung |
|---|---|
| Nur positiv erkannter Simulator | `AccountKind == Simulator`, kein Echtgeldkonto, keine Wiedergabe. Kontonamen zählen nie: „Demo“/„Sim“ im Namen ist wirkungslos (Test `Blocks_every_account_kind_except_simulator_regardless_of_name`). |
| Freigabe | exakt die eingetragene Portfolio-Kennung. Ein Portfolio-Wechsel schaltet sofort ab. |
| Standard aus | nach Installation, ATAS-Neustart, Chart-Neuberechnung und Portfolio-Wechsel. Aktionen werden in den ersten 5 s nach dem Laden ignoriert, damit gespeicherte Vorlagen nichts scharf schalten. |
| Nie aus Historie, Replay, Warm-up oder Reconnect | Signal höchstens 90 s nach Kerzenschluss. Trades zählen nur als Echtzeit, wenn ihre Zeit höchstens 120 s von der Uhr abweicht. Das Gate verlangt einen Echtzeit-Trade in den letzten 30 s. Historische Signale werden nur als `history-signal` protokolliert. |
| Genau eine orderfähige Instanz | exklusive Sperrdatei `order-instance-<sim>.lock` je Simulator-Portfolio (über alle Charts, auch im selben UI-Thread; ein Mutex war dort wiedereintrittsfähig). Eine zweite Instanz bleibt Shadow. |
| Keine Doppel-Sendung | Signal-Id (Art, Session, Minute) wird vor dem Senden atomar als Datei beansprucht (`claims\<id>.claim`). Das gilt über Charts und Neustarts hinweg. |
| Keine fremden Orders | Bot-Orders tragen den Kommentar `FOB:<signal>:E/S/T/X`. Fremde aktive Orders auf Instrument und Portfolio blockieren neue Einstiege und werden nie angefasst. |
| Position unklar | Weicht die gemeldete Netto-Position länger als 5 s von den eigenen Fills ab, wird gesperrt. Nichts wird angefasst. Bei netted Positionen also ein eigenes Sim-Portfolio verwenden. |
| Neustart | Abgleich `open-position.json` ↔ gemeldete Position ↔ aktive `FOB:`-Orders. Gleich: übernehmen, fehlender Schutz wird neu gesetzt. Flach: Rest-Orders stornieren. Sonst: Sperre. |

**Order-Lebenslauf (`DemoOrderController`, getestet):**
- Annahme (`order-ack`).
- Ablehnung: Signal ist verbraucht, kein neuer Versuch.
- Teilfill: Stop und Ziel sofort in Höhe der gefüllten Menge, dann angepasst.
- Vollfill: Schutz für die ganze Menge.
- Storno ohne Fill: kein Trade.
- Teil-Ausstieg: Gegenseite auf die Restmenge.
- Ausstieg: Gegenseite stornieren, auch wenn OCO serverseitig fehlt.
- Schutz abgelehnt oder außerhalb des Bots entfernt: eigene Position glattstellen und sperren.
- Stop nach dem Fill nicht auf der Verlustseite: sofort glattstellen.

**Verbindungsabbruch, was gilt und was nicht garantiert ist:**
- Bei getrennter Verbindung sendet der Bot keine neuen Einstiege. Nach Wiederverbindung erst wieder nach Abgleich.
- Stop und Ziel liegen als Orders beim Connector (ATAS Sim). Ob ATAS Sim sie während einer Client-Trennung weiter ausführt, ist **nicht** dokumentiert und **nicht** geprüft.
- Ob OCO serverseitig läuft, meldet ATAS zur Laufzeit (`IsSupportedServerOCO`); das steht im Journal beim Scharfschalten. Ohne Server-OCO storniert der Bot die Gegenseite selbst. Zwischen Fill und Storno kann kurz eine zweite Order aktiv sein.
- Close-out braucht eine laufende ATAS-Instanz (Uhr alle 5 s plus Trades). Ist ATAS zu, gibt es keinen Close-out.
- Nicht garantiert: Fill-Qualität des Simulators, Reihenfolge von ATAS-Ereignissen (Position vor/nach Fill; daher 5 s Karenz), Verhalten bei ATAS-Absturz mitten im Senden. In diesem Fall verhindert der Claim einen zweiten Versuch; der Abgleich danach sperrt bei Unklarheit.

## 2b. Härtung 13.12.2026 (Adapter 1.1.0)

### Tickgröße und Chart-Scale
**Problem:** `InstrumentInfo.TickSize` liefert in ATAS die **gruppierte** Chart-Tickgröße. Bei MNQ ist das 0,25 bei Scale 1, 0,50 bei Scale 2 und 1,00 bei Scale 4. Die physische Kontrakt-Tickgröße steht in `Security.TickSize`.

| Wo der Tick wirkt | Folge mit Scale 4, wenn man `InstrumentInfo.TickSize` nähme | Jetzt |
|---|---|---|
| POC-Raster (4 Ticks) | Raster 4,00 statt 1,00 Punkte. Der Vortags-POC liegt woanders, die V1-Signale ändern sich. | Raster = 4 × **Kontrakt-Tick aus `config/instruments`** |
| Kerzenpreise/Footprint | Der Chart liefert gruppierte Preisstufen, das Profil wird gröber. | Bei Scale ≠ 1 wird **keine Kerze** in Kern und Journal gegeben |
| Stop / Ziel / Slippage / Rundung | Würden auf 1,00 gerundet, Stop bis zu 3 Ticks falsch. | Rundung mit dem Kontrakt-Tick. Bei Scale ≠ 1 gibt es keine Orders. |
| Shadow-Modell, Journal-PnL | falscher Tickwert | Tickwert aus der Konfiguration, gegen `Security.TickCost` geprüft |

Der Kern und die Order-Steuerung nutzen die physische Tickgröße **nur** aus der Konfiguration. Bei Abweichung zu ATAS wird gesperrt, nicht ersetzt.

### Neue Sperren (`ChartGate`, fail-closed; der Grund steht im Dashboard und im Journal)
| Sperre | Prüfung |
|---|---|
| Konfiguration fehlt | `FOB-Demo-lib/config/instrument.json` und `sessions.json` werden von build/install kopiert |
| Falsches Instrument | Wurzel von `Security.Code` / `InstrumentInfo.Instrument` ≠ `symbol` der Konfiguration |
| Kontrakt-Tick | `Security.TickSize` ≠ Konfiguration oder nicht lesbar |
| Tickwert | `Security.TickCost` ≠ Konfiguration (fängt z. B. NQ statt MNQ) |
| Chart-Scale | Chart-Tick ≠ Kontrakt-Tick → „Chart-Scale 4 … bitte Scale 1 einstellen“ |
| Zeitrahmen | `ChartInfo.ChartType` ≠ TimeFrame oder `TimeFrame` ≠ M1 (Range, Tick, 5 min, leer) |

Wirkung: Mit einer Sperre lässt sich die Strategie nicht scharf schalten, sie sendet nichts und rechnet nicht weiter. Eine harte Prüfung direkt vor jedem Senden wiederholt das.

### Geprüfte Fälle
| Fall | Ergebnis | Beleg |
|---|---|---|
| Teilfill | Stop und Ziel sofort für die gefüllte Menge, beim Rest angepasst | Tests `DemoOrderController` |
| OCO fehlt / beide Ausstiege gefüllt (Überfüllung) | **neu:** Die Gegenposition wird mit einer Market-Order (`:R`) korrigiert, dann ist der Bot gesperrt („Überfüllung“). Das Journal rechnet die Korrektur in den Netto-PnL ein. | Test `Overfill_*` |
| Neustart mit offener Position | **neu:** automatische Wiederaufnahme. Bedingungen: ATAS-Zustand Started, verbunden, Chart passt, Konto geprüft, eigene `open-position.json` oder `FOB:`-Orders vorhanden. Dann Abgleich und Schutz übernehmen bzw. neu setzen, keine neuen Einstiege. Bei Unklarheit gilt die Sperre. | Code `AutoRestore`, Tests Abgleich |
| Verbindungsabbruch | Keine Einstiege ohne Verbindung und Echtzeit-Trade. Nach Wiederverbindung erst wieder nach dem Abgleich. Ob ATAS Sim Stop/Ziel während einer Trennung ausführt, ist **nicht** geprüft. | Gate-Tests |
| Doppelte Instanzen | Sperrdatei statt Mutex. Eine zweite Instanz im selben Prozess oder Thread bekommt keine Order-Rechte. Auch Commands ohne Sperre werden verworfen (`cmd-dropped`). | Test `Order_lock_is_exclusive_even_on_the_same_thread` |
| Bridge parallel | Die „OF Live Bridge (read-only)“ ist ein eigener Indikator ohne gemeinsame Dateien oder Orders. Sie darf auf einem anderen Chart und einer anderen Scale laufen; nur der Strategie-Chart braucht Scale 1. | Code-Durchsicht |
| Journal vollständig | Jede Zeile wird sofort geschrieben (AutoFlush). Die Claim-Datei entsteht vor dem Senden. `status.json` und `open-position.json` werden atomar ersetzt. Die Chart-Prüfung steht in jedem Status. | Tests Journal |

**Noch nicht praktisch bestätigt:** Es gab noch keine einzige Order und keinen Fill in ATAS Sim. Mit 1.1.0 wurde nur der Ladetest in .NET 10 gemacht: Konfiguration geladen, ohne Chart vier Sperren, Scharfschalten verweigert.

### Start am Montag (Kurzfassung – ersetzt durch „Montag: Start per Doppelklick“ oben)
1. ATAS schließen. Danach `build.ps1` und `install.ps1` ausführen (Version 1.2.0, kopiert auch die Konfiguration; auf diesem PC bereits installiert).
2. ATAS starten und mit **ATAS Sim** verbinden.
3. MNQ-Chart öffnen: **1 Minute, Scale 1**, mindestens 3 Tage geladen.
4. Strategie hinzufügen. Sim-Portfolio wählen und dieselbe Kennung als Freigabe eintragen. Strategie starten.
5. Dashboard **Demo-Bot**: „Strategie / Chart“ muss „Chart passt“ zeigen. Erst dann „Neue Einstiege erlauben“ setzen.
6. Handelsfenster: London 08:00–11:00 (09:00–12:00 deutscher Zeit), New York 09:30–12:00 ET (15:30–18:00 deutscher Zeit).
7. Abends: Unter „Heute“ stehen Signale, Orders und Netto. Unter „Trades“ steht ATAS-Fill neben Modell-Fill.

## 3. Journal und Replay

**Ort:** `%APPDATA%\FOB\atas-demo` (Einstellung „Journal-Ordner“, Backend: `FOB_DEMO_JOURNAL`).

| Datei | Inhalt |
|---|---|
| `runs\<runId>\run.json` | Strategie-/Adapterversion, Kontrakt, Tick, Datenquelle, Sessionplan, **gehashte** Simulator-Kennung (keine Kontonummer) |
| `events.jsonl` | Signal; Entscheidung (`entry-send` / `signal-blocked` mit Gründen / `history-signal`); `order-send`, `order-ack`, `order-reject`, `order-cancel`; `fill` (**ATAS-Demo-Fill**, mit Gebühr und Gebührenquelle); `protect-send` / `protect-change`; `exit` mit Grund; `model-fill` / `model-exit` / `model-skip` (**Modell-Fill**); `gate`, `halt`, `action`. Je Zeile Wanduhr `t` und Marktzeit `mt`. |
| `bars.jsonl` / `ticks.jsonl` | Geschlossene 1m-Kerzen mit Footprint, Echtzeit-Trades mit Aggressor (Sessionfenster −30 min). Das ist die Datenreferenz fürs Replay. |
| `claims\`, `open-position.json`, `status.json` | Dedupe, Neustart-Abgleich, Anzeige „Jetzt“ |

**Drei Namen, nie vermischt:**
- **ATAS-Demo-Fill**: vom Simulator bestätigt, wird nie überschrieben.
- **Modell-Fill**: Shadow-Engine (`Br0ShadowModel`), dieselbe `OrderflowV2Simulator.Simulate`-Regel wie Forschung, 1 Tick Slippage.
- **Lucid-Kontosimulation**: Kontoregeln, reine Rechnung.

**Dashboard „Demo-Bot“** (`/demo`):
- **Jetzt**: „Feed lebt, kein Signal“ ist blau, „Feed unterbrochen“ gelb.
- **Trades**: Tagesjournal, **Abspielen**.
- **Replay**: startet 2 min vor dem Signal, pausiert, 1×. Tick-Schritt oder Minuten-Schritt, Play/Pause, „zum Signal“, „zurück zur Journalzeile“.
- Fills, Stop/Ziel und Ausstieg erscheinen zu ihrer Marktzeit und verschwinden beim Zurückspulen.
- Ohne vollständige Ticks steht offen „Nur Minutendaten“.

**Nachweisstand (ehrlich):**

| Kettenglied | Stand |
|---|---|
| Signal → Kern | geprüft (Parität, Kausalität, Live-Klasse) |
| Kern → Kommandos → Journal → Leser nach Neustart → Replay | geprüft mit Unit-Tests auf künstlichen Fills (`DemoJournalServiceTests`, `AtasDemoControllerTests`). **Kein Strategie-Trade.** |
| DLL gegen ATAS 8.0.16 | gebaut, geladen, installiert |
| **ATAS-Demo-Order → bestätigter Demo-Fill** | **noch nicht nachgewiesen.** ATAS lief in dieser Sitzung nicht, eine Bedienung der ATAS-Oberfläche war nicht möglich. Es gibt **keinen** ATAS-Demo-Trade und keinen technischen Testlauf. |
| Historisches Beispiel | `historisch-newyork-2026-11-13`: Live-Engine und Shadow auf gespeicherten Daten. OIP-P Short 09:56 NY, Modell 28 082,25 → 27 848,25 (Ziel). Getrennter Ordner `historisch`, gekennzeichnet, ohne Demo-Fill. |
