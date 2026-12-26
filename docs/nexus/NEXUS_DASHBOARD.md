# NEXUS Research Lab – Dashboard

Nur Forschung. Virtuell. Keine Orders, keine Broker-Anbindung, keine Kontodaten. Das Dashboard referenziert
`TradingBot.Execution` nicht (das prüft weiterhin der Architekturtest).

## Öffnen

| Ansicht | Adresse (React, einzige Oberfläche) |
|---|---|
| LAB | `http://127.0.0.1:5899/nexus` (optional `?id=<Sitzung>`) |
| BLIND REPLAY | `http://127.0.0.1:5899/nexus?view=blind` |

Den Menüpunkt **NEXUS Lab** findest du in der Gruppe „Forschung“. Die Daten kommen vom API-Host (`:5034`) unter
`/api/research/nexus/…`. **Nach dem Einspielen muss der API-Host neu gestartet werden**, sonst antworten die Endpunkte
mit 404. Die Oberfläche meldet das dann ausdrücklich.

## Datenfluss

```
Tickdatenbank (fob-tickdb-2, ein Tag je Datei, ResearchGuard)
  └─ research/nexus/session_export.py         Export einzelner DEV-Sitzungen (höchstens 8 je Aufruf)
       └─ A:\FOB-Data\_state\nexus\sessions\<16-hex-ID>\
            meta.json  MNQ.json.gz  ES.json.gz  context.json   (SHA-256 in meta.json, < 30 MB, gemessen 1,1–1,7 MB)
  └─ research/nexus/nexus_core.py decisions    Entscheidungsprotokolle des Strategiekerns
       └─ A:\FOB-Data\_state\nexus\decisions\<ID>.json oder <Tag>.json   (Schema nexus-decisions-1)
            │
DevDashboard (API-Host) – Services/Research/Nexus/
  NexusConfig          config/nexus/nexus.json (Kosten, Preisversatz, Zeitfenster), research_split.json (DEV-Block)
  NexusSessionPackage  Paket laden, Prüfsummen prüfen, „bekannt bei Cursor T“-Regeln, Fenster als Delta-Spalten schreiben
  NexusDecisionLog     Entscheidungsprotokoll streng prüfen (fehlerhafte Protokolle werden abgelehnt, nichts wird erfunden)
  NexusLabService      Lab-Sitzungsliste, Lab-Fenster, Entscheidungsprotokoll
  NexusBlindService    Blind-Protokoll (Cursor, Hashkette, Aufdecken, virtuelle Ausführung, Vergleich)
  NexusEndpoints       /api/research/nexus/…
            │
React – dashboard/src/
  lib/nexus/nexusData.ts   Fenster dekodieren und anhängen, kausale Sicht prefixAt(T)
  lib/nexus/nexusView.ts   Kerzen, Footprint, Delta, CVD, Profil + Value Area, VWAP, POIs, 4RxV, Feed, Bot-Trades
  lib/nexus/nexusPlay.ts   Abspiellogik (Lab: Browser; Blind: Server-Takt)
  lib/nexus/nexusApi.ts    API-Client (über apiBase.ts)
  components/nexus/*       Canvas-Charts, Abspielleiste, Feed, Blind-Ansicht
  pages/NexusLab.tsx       Seite /nexus mit den Reitern Lab und Blind Replay
```

### Inhalt eines Sitzungspakets

Eine Sitzung ist eine CME-Globex-Sitzung (D−1 18:00 ET bis D 17:00 ET). Alle Zeiten sind relativ zum Sitzungsbeginn,
alle Preise in Ticks. Im Paket stehen **kein Datum und keine absolute Zeit**. Das Datum steht nur im Lab-Index
(`sessions/_lab.json`) oder in der serverseitigen Blind-Zuordnung (`blind/mapping.json`).

* **Mikrobalken je Sekunde**: OHLC, Volumen, Delta (Ask − Bid), dazu Zellen je Preis mit Volumen am Bid
  (Verkaufsaggressor) und am Ask (Kaufaggressor). Daraus entstehen alle Kerzen, der Footprint, das Profil und der VWAP.
* **4RxV** (ATAS RangeXV, Periode 4), Skala 1 (R = 4 Ticks) und Skala 4 (R = 16 Ticks, Projektstandard), unverändert aus
  `research/genesis-engine/rangexv.py`. Abgeschlossene Kerzen (mit Bruchtrade-Zeit t1) und je Sekunde der Laufzustand der
  offenen Kerze.
* **Kontext**: Vortag-RTH (Hoch, Tief, Schluss, POC/VAH/VAL nach `profile1d.value_area`, 70 %) und bis zu 20 Tageskerzen
  desselben Kontraktabschnitts (Rollregel aus `rollguard`). Beides ist vor Sitzungsbeginn bekannt.

## Kausalität (keine Zukunft, auch nicht in der Achse)

Der Cursor T läuft in vollen Sekunden. Beim Cursor T ist genau Folgendes bekannt:

| Daten | bekannt, wenn |
|---|---|
| Mikrobalken der Sekunde s (Trades in [s, s+1)) | s + 1 ≤ T |
| abgeschlossene 4RxV-Kerze | Bruchtrade t1 < T (die Kerze am Sitzungsende gilt nie als abgeschlossen) |
| Laufzustand der 4RxV-Kerze für Sekunde s | s + 1 ≤ T |
| Ereignis oder Trade-Zeitpunkt aus dem Entscheidungsprotokoll | Zeitpunkt < T |

Angezeigt wird also alles, was aus Trades vor T entsteht. Die laufende Kerze entsteht nur aus Trades vor T.
`prefixAt(session, T)` liefert dafür Sichten (`subarray`) auf genau diese Zeilen. **Jede Anzeige rechnet nur auf dieser
Sicht**: Kerzen, Footprint, Delta, CVD, VWAP, Profil, Value Area, POIs, 4RxV und auch die Autoskalierung der Preisachse.
Was später kommt, ist dort nicht erreichbar.

* **Lab**: Der Browser lädt die ganze Sitzung und schneidet am Cursor ab. Lab-Sitzungen sind nicht blind.
* **Blind**: Der Server liefert nur Daten bis zum gewährten Cursor (siehe `BLIND_REPLAY.md`).

Nachweise:

* `dashboard/tests/nexus.test.mjs`, synthetische Daten:
  * Präfix-Invarianz: ganzes Fenster am Cursor abgeschnitten = Server-Fenster [0, T) = angehängte Blind-Fenster.
  * „Andere Zukunft, gleiches Bild“: geänderte Daten ab T ändern nichts an der Anzeige bei T (inklusive Achsenbereich).
    Kurz danach unterscheiden sich die Bilder, der Test ist also nicht trivial.
  * Feed und Bot-Trades sind nur bis zum Cursor sichtbar.
* `dashboard/scripts/nexusCausality.mjs` prüft dasselbe auf den echten exportierten Paketen:
  `node scripts/nexusCausality.mjs` → 8 Sitzungen, 256 Prüfungen, 0 Abweichungen, 0 4RxV-Widersprüche.
* `tests/TradingBot.Tests/Research/NexusTests.cs` (xUnit), Server-Seite:
  * Jedes Fenster enthält genau das bei T Bekannte.
  * Die Fenster lassen sich lückenlos aneinanderhängen.
  * Der Preisversatz verschiebt nur Preise.

## LAB-Ansicht

* **Sitzungswahl**: Lab-Pool plus bereits aufgedeckte Blind-Sitzungen. Hier mit Datum und Wochentag (das Lab ist
  nicht blind).
* **Charts je Instrument (MNQ | ES)**, nebeneinander ab 1400 px Breite:
  * Kerzen der Hauptzeitebene 1 Min / 5 Min / 15 Min / 1 Std / Tag, optional eine zweite Zeitebene, darunter 4RxV
    (Skala umschaltbar).
  * Unter jedem Kerzenchart: Delta je Kerze und CVD (ab Sitzungsbeginn).
  * Rechts das Volumenprofil der Sitzung bis zum Cursor, Value Area hell, POC als gestrichelte Linie.
  * **Footprint** (Schalter): je Kerze Bid- und Ask-Volumen je Preiszeile, Zahlen ab genügend Zoom, POC der Kerze umrandet.
    Die Zeilenhöhe in Ticks richtet sich nach dem Zoom.
  * **VWAP**: Sitzung (gold) und RTH (magenta, 09:30–16:00 ET), jeweils mit Namen am Linienende. Bot-Markierungen
    (Lab) sind violett, eigene Markierungen (Blind Replay) blau. Die Farben sind so gewählt, dass die Linien und Marker
    eines Charts auch bei Farbsehschwäche unterscheidbar bleiben (geprüft mit dem Paletten-Validator).
  * **POIs** (gestrichelt, Name und Preis am Linienende): PDH/PDL/PDC, VAH−1/POC−1/VAL−1, Overnight-Hoch und -Tief
    (laufen bis RTH), Opening Range (15 min) und Initial Balance (60 min). Laufende Werte tragen „(läuft)“. POIs außerhalb
    der Achse stehen als ▲/▼-Hinweis am Rand. Die Achse wird für sie nicht gestaucht.
  * **Tabelle** (Schalter): die letzten 30 bekannten Kerzen als Tabelle.
* **Synchroner Zeit-Cursor**: Die Maus über einem Chart zeigt dieselbe Zeit in allen Charts beider Instrumente und aller
  Zeitebenen. In 4RxV wird die Kerze hervorgehoben, die zu dieser Zeit lief. Bedienung im Chart: Mausrad = Zoom,
  Ziehen = zurückblättern, Doppelklick = zurück zum Cursor.
* **Abspielen**: Play/Pause (Leertaste), ±1 s (←/→), +1 min, ±1 Kerze (Umschalt + ←/→), Tempo 1×–1000×, Sprünge
  (Sitzungsbeginn, RTH −60/−15 min, Eröffnung, Ende OR/IB, RTH +3 h, Schluss, Sitzungsende) und ein Schieberegler.
* **Entscheidungs-Feed**: nur aus dem Entscheidungsprotokoll des Strategiekerns. Je Merkmal der letzte Stand vor dem
  Cursor: Wert, Schwelle, erfüllt, letzte Aktualisierung, Quelle, gruppiert nach Ebene (Kontext, Richtung, Setup, Timing,
  Veto, Risiko, Ausführung). Ohne Protokoll steht dort genau:
  „Keine Entscheidungsdaten des Strategiekerns für diese Sitzung“. Ein fehlerhaftes Protokoll wird abgelehnt und mit
  seinen Formfehlern gezeigt. Der Tagesfilter (`skipped`) hat keinen Zeitstempel und erscheint deshalb erst am
  Sitzungsende.
* **Bot-Trades** (MNQ), bis zum Cursor gefiltert:
  * Entscheidung (Marker „B“, Stopp/Ziel ab Entscheidung) ab `tDec`.
  * Einstieg ab `entryT`.
  * Ausstieg mit Grund, Gebühren, Slippage und Netto erst ab `exitT`.

## Entscheidungsprotokoll (nexus-decisions-1)

Datei `decisions/<Sitzungs-ID>.json`, sonst `decisions/<YYYY-MM-DD>.json`. Blind-Sitzungen haben ID-Dateinamen, damit im
Ordner keine Blind-Daten stehen. Geprüft wird:

* Schema und Felder.
* `day` = Sitzungstag.
* Ebenen.
* Werttypen.
* `updated ≤ t`.
* Zeiten innerhalb der Sitzung.
* Trades: Zeitfolge, Tickraster, Stopp/Ziel auf der richtigen Seite, Gründe, Kontrakte.

Ist eine Prüfung verletzt, wird das ganze Protokoll abgelehnt.

## Endpunkte (`/api/research/nexus`)

| Methode | Pfad | Zweck |
|---|---|---|
| GET | `/lab/sessions` | Lab-Liste (plus aufgedeckte Blind-Sitzungen) |
| GET | `/lab/sessions/{id}?toMs=` | Lab-Fenster [0, toMs), Standard: ganze Sitzung |
| GET | `/lab/sessions/{id}/decisions` | Entscheidungsprotokoll (Zeiten relativ) |
| GET | `/blind/status`, `/blind/sessions` | Fortschritt, Pool (nur opake IDs) |
| POST | `/blind/start`, `/blind/{run}/advance`, `/blind/{run}/decide`, `/blind/{run}/finish` | Blind-Protokoll |
| GET | `/blind/{run}/window`, `/blind/{run}/reveal`, `/blind/{run}/verify` | Fenster bis Cursor, Aufdecken, Hashkette prüfen |

## Sitzungen exportieren

```
A:\FOB-Data\venv\Scripts\python.exe -I research\nexus\session_export.py candidates
A:\FOB-Data\venv\Scripts\python.exe -I research\nexus\session_export.py pick --pool lab   --n 1 --seed 20261226
A:\FOB-Data\venv\Scripts\python.exe -I research\nexus\session_export.py pick --pool blind --n 6 --seed 20261226
A:\FOB-Data\venv\Scripts\python.exe -I research\nexus\session_export.py verify
```

* **Erlaubte Tage**: nur DEV-Tage, die im Register (`research_register.check_use`, descriptive) zugelassen sind. Beide
  Instrumente vollständig, reguläre Sitzung, Vortag im selben Kontrakt. Kein Rolltag und nicht der Tag danach.
* **Auswahl**: reproduzierbar je (Pool, Seed). Lab- und Blind-Pool sind getrennt. Blind gibt keine Daten aus.
* **Ressourcen**: höchstens 8 Sitzungen je Aufruf. Es wird nie die ganze Tickdatenbank gelesen, sondern ein Tag nach dem
  anderen über `resource_guard`.

Aktueller Stand: 8 Sitzungen exportiert und geprüft (2 Lab, 6 Blind), dazu 8 gültige Entscheidungsprotokolle.

## Tests (Stand dieser Lieferung)

* Python `research/nexus/test_session_export.py`: 13 Tests, synthetisch.
* xUnit `NexusTests`: 20 Tests. Darunter zwei, die nur prüfen, wenn die Dateien lokal vorhanden sind (echte Pakete und
  echte Entscheidungsprotokolle). Gesamtsuite grün.
* Node `dashboard/tests/nexus.test.mjs`: 16 Tests, dazu `nav.test.mjs` angepasst (zehn Menüpunkte).
  `npm test` und `npm run build` grün.

## Grenzen

* **Auflösung 1 Sekunde**: kein Einzeltrade-Band (Tape), kein Orderbuch/DOM. Footprint und Profil sind exakt je Preis
  und Aggressorseite, aber zeitlich in ganzen Sekunden.
* Bot-Trades gibt es nur für MNQ (KOMBI-FULL handelt kein ES); ES dient als Kontext.
* Nur reguläre Sitzungen (keine verkürzten Feiertage). Das hält den Blind-Modus frei von Hinweisen über die
  Sitzungslänge.
* Die Tageskerzen im Kontext enden am letzten Rolltag (gleicher Kontraktabschnitt). Nach einem Roll gibt es deshalb
  weniger Vortage.
* Sichtprüfung am 26.12.: Die LAB-Ansicht (Sitzung 2023-07-10) und die Startseite des Blind-Modus wurden mit
  laufendem API-Host in Edge (headless, 1600×1000) gerendert und angesehen. Ein vollständiger Blind-Durchlauf wurde
  nicht im Browser gespielt, weil er eine Pool-Sitzung verbrauchen würde.
  Zusätzlich abgesichert durch den Zeichen-Rauchtest (keine ungültigen Koordinaten), den Typcheck und den Produktions-Build.
