# NEXUS Blind Replay – „Mensch vs. Algorithmus“

Öffnen: `http://127.0.0.1:5899/nexus?view=blind`. Den API-Host nach dem Einspielen neu starten.

Ziel: Du spielst Sitzungen blind, also ohne zu wissen, welcher Tag es ist, und markierst Entscheidungen. Nach dem Ende
werden Tag, Bot-Entscheidungen und Kosten aufgedeckt und gegenübergestellt. Alles ist **virtuell**: keine Orders, keine
Broker-Verbindung, keine Kontodaten. Die Oberfläche hat keine Kauf- oder Verkaufsknöpfe, nur „Entscheidung markieren
(virtuell)“.

## Ablauf

1. **Start**: Der Server zieht per Kryptozufall eine noch nicht gespielte Sitzung aus dem Blind-Pool. Optional (Standard:
   an) setzt er einen zufälligen Preisversatz je Instrument. Start ist 60 min vor der RTH-Eröffnung oder am
   Globex-Sitzungsbeginn.
2. **Abspielen**: Der Browser fragt im Takt an, der Server bewegt den Cursor:
   * bis 4× eine Sekunde je Anfrage,
   * darüber alle 250 ms die angesammelten ganzen Sekunden, also 100× = 25 s je Anfrage.

   Angezeigt wird nur der gewährte Stand. Der Cursor läuft nur vorwärts, in vollen Sekunden, höchstens bis zum
   Sitzungsende.
3. **Entscheiden**: Long, Short, Kein Trade (Skip) oder Ausstieg. Bei Long und Short ist ein Stopp Pflicht, ein Ziel
   optional. Dazu kommen eine Begründung und eine Sicherheit von 1 bis 5 (Pflicht außer beim Ausstieg). Solange du im
   Formular bist, pausiert das Abspielen.
4. **Beenden**: am Sitzungsende oder vorzeitig. Ein vorzeitiges Ende wird vermerkt und zählt im Fortschritt mit.
5. **Aufdecken**: erst nach dem Ende. Dann siehst du:
   * Datum und Wochentag,
   * den Preisversatz,
   * die Kosten,
   * deine Trades mit angezeigten und echten Preisen,
   * die Bot-Trades,
   * den Vergleich,
   * die Prüfung der Hashkette.

   Danach erscheint die Sitzung auch im Lab („Im Lab ansehen“).

## Was blind bleibt

* **Nur DEV-Tage** (2021-01-01 bis 2024-06-30 laut `research/genesis-engine/research_split.json`), doppelt
  abgesichert:
  * beim Export über `research_register.check_use` plus DEV-Prüfung,
  * im Server: Der Pool enthält nur DEV-Pakete des Blind-Pools.

  Lab- und Blind-Pool sind getrennt.
* **Kein Datum, kein Wochentag**: Das Paket enthält keine absolute Zeit. Die Fenster des Servers enthalten weder
  Datum, Wochentag noch Anker. Die Uhr ist eine Sitzungsuhr („Sitzungsuhr 15:12:30“, „RTH −00:17:30“). Die Tageskerzen
  heißen „T−n“. Es gibt nur reguläre Sitzungen gleicher Länge, die Länge verrät also nichts.
* **Preisversatz**: ein ganzzahliges Vielfaches von 100 Punkten. Es ist so gewählt, dass die angezeigte Eröffnung im Band
  liegt (MNQ 9.000–21.000, ES 2.800–5.800, `config/nexus/nexus.json`). Das Tickraster bleibt erhalten. Der Versatz gilt
  für alle Preise samt Kontext (Vortag, Tageskerzen). Volumen, Delta und Zeit bleiben unverändert.
* **Nur Daten bis zum Cursor**: Jede Antwort enthält nur, was bis zum gewährten Cursor bekannt ist. Es gelten dieselben
  Regeln wie im Lab (siehe `NEXUS_DASHBOARD.md`, Abschnitt Kausalität). Nach einem Neuladen der Seite liefert
  `window` alles bis zum Cursor, die ganze Sitzung erst nach dem Ende.
* **Der Bot sieht deine Entscheidungen nie.** Seine Protokolle (`decisions/…`) erzeugt der Strategiekern unabhängig aus
  Marktdaten. Er liest `blind/runs/*` nicht.

## Protokoll (append-only, Hashkette)

Ablage: `A:\FOB-Data\_state\nexus\blind\runs\<runId>.jsonl`, eine Zeile je Datensatz.

| Typ | Inhalt |
|---|---|
| `start` | Lauf, Sitzungs-ID (opak), Start-Cursor, Preisversatz, Kosten, Block DEV |
| `decide` | Server-Cursor, Wandzeit (UTC), Aktion, Stopp/Ziel wie angezeigt und in echten Ticks, Begründung, Sicherheit, ggf. `replacesSeq` |
| `finish` | Cursor beim Ende, vorzeitig ja/nein |
| `reveal` | Zeitpunkt des Aufdeckens (einmalig) |

* **Gespeichert wird, bevor etwas weiterläuft.** Jede Entscheidung wird sofort mit `Flush(true)` geschrieben. Der Cursor
  steht zusätzlich in `<runId>.state.json` und wird vor jeder Datenantwort gespeichert.
* **Hashkette**: `hash` = SHA-256 über die kompakte JSON-Form des Datensatzes ohne `hash`. Darin steckt `prevHash` (der
  Hash des Vorgängers); der erste Datensatz hat als `prevHash` 64 Nullen. Die Prüfung ist jederzeit über
  `GET /blind/{run}/verify` möglich. Ist die Kette verletzt, gilt der Lauf als „beschädigt“ und ist gesperrt, zählt aber
  als gespielt.
* **Unveränderlich**: Eine Entscheidung lässt sich nur ersetzen, solange der Cursor noch an derselben Stelle steht. Dabei
  entsteht ein neuer Datensatz mit `replacesSeq`; der alte bleibt in der Datei. Sobald der Cursor weiterläuft, antwortet
  der Server mit 409.

## Virtuelle Ausführung und Kosten

* **Einstieg**: Eröffnung der ersten Sekunde nach dem Entscheidungs-Cursor, zuzüglich Slippage. Das ist der erste Trade
  nach der Entscheidung.
* **Stopp und Ziel** werden je Sekunde geprüft:
  * Der Stopp hat in derselben Sekunde Vorrang vor dem Ziel (vorsichtig).
  * Bei einer Lücke über den Stopp wird zur Eröffnung der Sekunde ausgestiegen.
* **Ausstieg**:
  * „Ausstieg (virtuell)“ zur nächsten Sekunde,
  * sonst am Sitzungsende zum letzten Kurs.
* **Slippage** fällt bei jeder Ausführung an. Es ist immer höchstens eine Position offen.
* **Kosten** aus `config/nexus/nexus.json`:
  * 0,50 USD Gebühr je Seite,
  * 1 Tick Slippage je Ausführung,
  * MNQ-Tickwert aus `config/instruments/mnq.example.json` (0,50 USD), 1 Kontrakt.

  Netto = Brutto − 2 × Gebühr. Fehlt die Konfiguration, ist der Blind-Modus gesperrt; es werden keine Annahmen getroffen.

## Vergleich nach dem Aufdecken

* **Netto**: Mensch (Kosten aus config) gegen Bot (Netto laut Entscheidungsprotokoll, mit dessen eigener
  Kostenannahme) und die Differenz.
* **Verpasste Gewinne und vermiedene Verluste**: Bot-Trades, während derer du keine Position hattest.
* **Timing und Stopps**: Paare gleicher Richtung innerhalb von ±30 min:
  * Einstieg Δ s,
  * Δ Ticks (> 0 = du bist ungünstiger eingestiegen),
  * Stoppabstand Mensch/Bot,
  * Netto beider.
* Dazu die Trades nur des Bots und nur des Menschen.
* Ohne Protokoll steht dort „Keine Entscheidungsdaten des Strategiekerns für diese Sitzung“. Ein fehlerhaftes Protokoll
  wird mit seinen Formfehlern abgelehnt.

## Fortschritt

Ziel sind mindestens 50 beendete Sitzungen (`blind.targetSessions`). Der Zähler steht oben in der Ansicht. Im Pool sind
derzeit 6 exportierte Blind-Sitzungen. Weitere bitte in Schritten von höchstens 8 exportieren:

```
A:\FOB-Data\venv\Scripts\python.exe -I research\nexus\session_export.py pick --pool blind --n 8 --seed <Zahl>
```

Der Befehl gibt keine Daten aus. Die Zuordnung ID → Tag steht nur in `blind/mapping.json`; diese Datei verwendet nur der
Server.

## Tests

xUnit `NexusTests` (synthetische Sitzungen, fester Takt), unter anderem:

* nie Daten jenseits des gewährten Cursors und kein Datum im Fenster,
* der Cursor läuft nur vorwärts und überlebt einen Neustart,
* Entscheidungen werden sofort mit Server-Cursor, Wandzeit und Hashkette gespeichert (inklusive Umlauten),
* Unveränderlichkeit und append-only,
* Manipulation sperrt den Lauf,
* Aufdecken nur nach dem Ende und nur einmal protokolliert,
* nur DEV im Pool,
* Kosten aus config und Bot-Vergleich mit von Hand nachgerechneten Werten,
* Preisversatz auf dem Tickraster.

## Grenzen

* Die Ausführung ist eine Näherung auf Sekundenbasis (Eröffnung, Hoch, Tief der Sekunde), keine Orderbuch- oder
  Queue-Simulation.
* Der Vergleich nutzt beim Bot dessen protokollierte Netto-Werte. Weichen die Kostenannahmen des Strategiekerns von
  `config/nexus` ab, steht das als Hinweis beim Vergleich.
* Ein sehr geübter Blick kann aus Volatilität oder Volumen auf eine Marktphase schließen. Der Preisversatz verbirgt nur
  das Preisniveau.
