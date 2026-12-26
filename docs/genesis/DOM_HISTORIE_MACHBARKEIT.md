# Historisches Orderbuch (DOM): Machbarkeit und Entscheidungsvorlage

**Stand 26.12.2026. Nur offline geprüft: keine Installation, kein ATAS-Neustart, kein Replay, kein API-Aufruf.**
Es geht um Machbarkeit, nicht um eine Strategie.

## 1. Stand: gebaut, offline getestet, nie in ATAS gemessen

| Teil | Stand | Beleg |
|---|---|---|
| Depth-Recorder 1.0.0 (`research/atas-depth-recorder`) | gebaut, **nicht installiert, nie in ATAS gelaufen** | Im ATAS-Indikatorordner liegen nur `FobApiProbe.dll` und `FobTickRecorder.dll` (am 26.12. nur gelesen). Unter dem Tick-Ordner gibt es keinen `depth`-Ordner. Seit `f002c1f0` hat sich der Ordner nicht geändert. |
| Python-Leser `research/data-engine/depth_reader.py` | offline getestet | 19/19 Tests grün |
| C#-Kern (Format, Recorder-Logik) | offline getestet | 21 Tests laut README; in diesem Auftrag nicht neu gelaufen (kein C# geändert) |
| **Neu:** `depth_check.py` (Offline-Prüfer) | offline getestet | Bestandteil von 36/36 Tests in `test_depth_check.py` |
| **Neu:** `depth_replay_eval.py` (Auswertung für später genehmigte Replay-Dateien) | offline getestet | ebenda |
| **Neu:** `depth_testfiles.py` (eigene Testdateien aus API-förmigen Ereignissen) | offline getestet | ebenda |
| In ATAS gemessen | **nichts** | – |

**Ältester nachgewiesener Tag mit historischer Tiefe: keiner.** Geschätzte Tage zählen nicht.

## 2. Was `GetMarketDepthSnapshotsAsync` liefert

Statische Verfügbarkeit, Berechtigung und gemessene Historie sind getrennt zu betrachten:

| Frage | Befund |
|---|---|
| Statisch vorhanden? | Ja. In den installierten ATAS-Bibliotheken (8.0.16.385) per Metadaten gefunden: `IOnlineDataProvider.GetMarketDepthSnapshotsAsync(MarketDepthSnapshotRequest, CancellationToken)` → `Task<IEnumerable<MarketDepthSnapshot>>`. Kein Code im Repo ruft sie auf. |
| Offizielle Doku | `MarketDepthSnapshotRequest`: `From`, `To`, `Period` (TimeSpan), `RequestId`. Beschreibung: „a request to retrieve a snapshot of the market depth for a specified time range“. `MarketDepthSnapshot`: `Bids`, `Asks` (je `IReadOnlyCollection<MarketDataArg>`), `StartTime`. Beschreibung: „the end state of market depth over a specified time period“. Die Methode selbst steht auf keiner lesbaren Doku-Seite. |
| Art der Daten | Laut Doku ein **Endzustand je Zeitraum**, also periodische Snapshots. Das ist **keine Folge von Änderungen**: Warteschlangen, Pakete und Wiederauffüllen lassen sich daraus nicht rekonstruieren. |
| Berechtigung | unbekannt: Abo, Feed und CME-Micros sind nicht geprüft |
| Gemessene Historie | keine |

Ein Aufruf aus einem Indikator wäre ein eigener, undokumentierter Weg. Er gehört nicht zu diesem Auftrag und bräuchte eine eigene Freigabe.

Quellen:
- https://docs.atas.net/en/classATAS_1_1Indicators_1_1MarketDepthSnapshotRequest.html
- https://docs.atas.net/en/classATAS_1_1Indicators_1_1MarketDepthSnapshot.html

## 3. Market Replay laut offizieller Hilfe

Quelle: https://help.atas.net/en/support/solutions/articles/72000602247

- **Datentypen:** „Candles“, „Ticks“, „Ticks and DOM“ („Every trade plus the full order book“).
- **Datum:** Auswahl im Kalender. Der laufende Tag ist nicht wählbar, nur abgeschlossene Sitzungen.
- **Historie:** „depends on the instrument, your subscription, and the selected data type“. Eine Zahl nennt die Hilfe nicht.
  - Die Produktseite nennt „a depth of a week or more“ und bis x1000.
  - Ein ATAS-Blog von 2022 (vielleicht veraltet) nennt für bezahlte Tarife 3 Monate.
- **Wichtig für den Betrieb:** „While Replay is enabled, the whole platform window works according to the recording time.
  Real-time quotes and your real positions are not shown in this ATAS window.“
  - Replay wirkt also auf das ganze Plattformfenster, nicht auf einen einzelnen Chart.
  - In demselben Fenster wären die laufende Tick-Aufnahme, PULSE und die Live-Bridge betroffen.
  - Ob ein zweites Fenster oder eine zweite Instanz live bleibt, sagt die Hilfe nicht.
- **Feed:** „Charts that work through dxFeed cannot be replayed.“

## 4. Lässt sich die Datumsauswahl ohne Installation klären?

**Teilweise, und nur durch den Nutzer selbst.**
- Der Replay-Kalender zeigt die wählbaren Tage. Dafür braucht es weder den Recorder noch einen Start.
- **Unklar:** Ob schon das Öffnen des Dialogs das Fenster in den Replay-Modus schaltet, ist nicht dokumentiert. Ich führe das
  deshalb nicht aus. Ein Blick in den Kalender ist nur sinnvoll, wenn keine Aufnahme, Position oder Strategie gefährdet ist.
- **Grenze:** Ein sichtbares Datum beweist nicht, dass „Ticks and DOM“ dort mehrstufige Tiefe liefert (siehe Frage c in §6).
- **Erwartung, ungeprüft:** Wählbar sind wohl nur jüngere Tage.
  - Diese liegen in CMP 2026 (bis 11.12.) oder FWD (ab 14.12.). Beide Blöcke sind für Strategieforschung gesperrt.
  - Ein technischer Test bräuchte vorher einen eigenen QA-Umfang, den der Nutzer entscheidet. Daraus folgt keine
    Forschungsfreigabe.
  - FWD bleibt der laufenden Forward-Aufnahme vorbehalten.
  - Eine eigene Aufteilung der Buchdaten wäre ein separater Entwurf zur Entscheidung des Nutzers. Der alte Split wird nicht
    überschrieben.

## 5. Entscheidungsvorlage

| Punkt | Annahme bzw. Spanne |
|---|---|
| Datentyp | Replay „Ticks and DOM“. Der Recorder schreibt nach `<Kontrakt>_replay`, immer `real = false`. |
| Zeitbedarf | Vorbereitung 15–30 min: Zustand prüfen, separaten Chart anlegen. Test: 10 min Marktzeit bei 1× ≈ 10–15 min. Rückbau 10 min. **Gesamt etwa 35–60 min.** |
| Speicher (Annahme) | 50–500 Buchänderungen/s im Kassahandel, nachts 10–100/s; je Änderung 38 Byte roh.<br>10 min ≈ 1–11 MB.<br>Voller Tag ≈ 0,07–0,7 GB roh, mit Deflate kleiner.<br>Der erste 10-min-Test misst den echten Wert. |
| Lizenz | Vorhanden: das vom Nutzer gekaufte ATAS-Abo.<br>Unbekannt: ob es „Ticks and DOM“ für CME-Micros enthält, wie weit zurück, und ob der verbundene Feed Replay erlaubt. |
| Kleinster Test | Ein genehmigter Tag, MNQ-Monatskontrakt, separater Replay-Chart, nur der Depth-Recorder.<br>Snapshot-Intervall 1 min (Minimum), Tempo 1× für die ersten 10 min Marktzeit.<br>Danach `depth_replay_eval.py` mit `--approved-day`. |
| Nötige Freigaben | (1) Installation der DLL mit ATAS-Neustart in einem ruhigen Fenster (z. B. Wochenende): keine aktive Strategie, keine Order, keine Position, keine gefährdete Aufnahme.<br>(2) Start der Wiedergabe für genau einen Tag, mit dokumentiertem QA-Umfang. |
| Abbruch | sofort bei: unbekanntem Zustand; aktiver Strategie, Order oder Position; `lastError` im Recorder-Status; weniger als 20 GB frei; Live-Fenster schaltet in die Wiedergabe, während eine Aufnahme läuft. |
| Sichere Rückkehr | 1. Wiedergabe beenden.<br>2. Indikator vom Replay-Chart nehmen (schließt die Datei sauber).<br>3. Prüfen, dass die Zählung des Tick-Recorders wieder steigt.<br>4. Bei Problemen die DLL bei geschlossenem ATAS entfernen (README „Entfernen“). |

**Warum 1× im ersten Fenster:** Der Recorder plant Snapshots und Lücken nach PC-Zeit.
- Bei 10× dauern 10 min Marktzeit nur 60 s PC-Zeit. Mit dem Standardintervall von 5 min entsteht darin kein periodischer
  Snapshot, und ohne zwei Snapshots ist keine Rekonstruktionsprüfung möglich.
- Die Lückenschwelle von 30 s PC-Zeit entspräche bei 10× 5 min Marktzeit.

## 6. Plan: drei getrennte Fragen

| Frage | Vorgehen | Beleg | Was es nicht beweist |
|---|---|---|---|
| (a) Ist ein Datum in der Auswahl sichtbar? | Der Nutzer öffnet den Replay-Kalender (Typ „Ticks and DOM“) und notiert den ältesten und jüngsten wählbaren Tag. Kein Start. | notierte Liste der Tage | Tiefe, Vollständigkeit |
| (b) Startet die Wiedergabe tatsächlich? | Nach Freigabe: Start für genau den genehmigten Tag. | Datei im `_replay`-Ordner, Modus `replay`, Marktzeiten im genehmigten CME-Handelstag. `depth_replay_eval` prüft das und bricht sonst ab. | Qualität der Tiefe |
| (c) Kommen beidseitig mehrere Preisstufen und nachvollziehbare Änderungen? | `depth_replay_eval` auf die ersten 10 min Marktzeit | Stufe „auswertbar“: ≥ 2 Ebenen je Seite in ≥ 95 % der Snapshots, Rekonstruktion Snapshot → Snapshot exakt | wie weit die Historie zurückreicht |

**Historie:** Ein Tag beantwortet nicht, wie weit die Daten zurückreichen. Dafür bräuchte es vorab festgelegte ältere
Stichproben mit eigener Freigabe. Zu berichten wären dann der „älteste belegte Erfolg“ und der „älteste geprüfte Fehlschlag mit
Ursache“: fehlendes Instrument, fehlende Berechtigung, Datenlücke oder echte Tiefengrenze.

## 7. Qualitätsstufen (umgesetzt in `depth_check.py`, fail closed)

| Stufe | Bedingung |
|---|---|
| erkannt | Kopf lesbar, mindestens ein Snapshot mit Buch und mindestens eine Orderbuch-Änderung |
| zeitlich verwendbar | zusätzlich: recv nie rückwärts; ATAS-Zeit in DEPTH/TRADE nie fehlend und je Strom nie rückwärts; keine beschädigten Blöcke; jede Lücke mit `since` ≤ recv; kein Paket unterbrochen oder offen; jede Datei beginnt mit einem Snapshot |
| auswertbar | zusätzlich: ≥ 2 Ebenen je Seite in ≥ 95 % der Snapshots; keine einseitigen, leeren, unvollständigen, unsortierten oder gekreuzten Snapshots; keine negativen Mengen; kein gekreuztes Buch nach Paketende; keine Änderung ohne gültiges Buch; keine Spiegel-Abweichung laut Recorder; mindestens eine geprüfte Strecke Snapshot → Snapshot, alle exakt |
| real | nur Modus `live` **und** auswertbar |

**Wiedergabe:** Wiedergabe oder unbekannter Modus ist **immer `real = false`**, auch bei mehrstufiger Tiefe.
`depth_replay_eval` gibt Ergebnisse nie an den Live-Leser, das Forward-Register oder den Tickbestand weiter.

**Was die Tests nachweislich erkennen:**
- falsche Sequenzen: Änderung vor dem ersten Snapshot, Snapshot mitten im Paket, Trade im Paket, offenes Paket, verlorenes Paket
- unvollständige Snapshots (behauptete Ebenen fehlen), Snapshot ohne Buch, leerer Snapshot
- rückwärts laufende recv- und ATAS-Uhr, fehlende Marktzeit
- abgebrochene Dateien (Ende im Block, Kopf abgeschnitten)
- fehlende Seite, Ein-Ebenen-Fall, gekreuzte Bücher, negative Mengen, falsche Heartbeat-Zähler

## 8. Uhren bei beschleunigter Wiedergabe

- `recv` ist die PC-Zeit, `atas` die Plattformzeit (`MarketDataArg.Time`). Bei N× gilt Δatas/Δrecv ≈ N; `depth_replay_eval`
  misst das je 10-s-Fenster.
- **Latenz:** Aus einer N×-Wiedergabe lässt sich nie eine echte Latenz berechnen. Das Werkzeug gibt keine Latenz aus.
- **Lücken:**
  - Der Recorder erkennt Lücken nach PC-Zeit. Bei 10× meldet er sie erst nach 5 min Marktzeit.
  - Eine angehaltene Wiedergabe erzeugt eine Recorder-Lücke ohne Marktlücke.
  - Die Auswertung trennt „Pause“ und „Marktlücke“ über die Marktzeit. Marktlücken, die der Recorder nicht gemeldet hat,
    zählt sie getrennt.
- **Rotation und Tagesordner** folgen der PC-Uhr. Bei Wiedergabe passen sie nicht zum Markttag; zugeordnet wird nur nach
  Marktzeit.
- **Reihenfolge:** Bei gleicher Marktzeit gilt die Wiedergabe-Reihenfolge. Daraus folgt keine Börsenfolge. Ohne verlässliche
  Marktzeit und Ereignisfolge wird keine Ausführung simuliert.
- **Offen bis zum ersten Lauf:** ob `MarketDataArg.Time` in der Wiedergabe die historische Börsenzeit trägt (README: ungeprüft).

## 9. Was L2 später beantworten kann

**Rekonstruierbar, wenn die Daten die Stufe „auswertbar“ erreichen:**
- Änderung des sichtbaren Bestands am Bestpreis
- Zu- und Abfluss über mehrere Preisstufen
- Verhältnis von aggressivem Volumen (Trades) zum Preisfortschritt
- Wiederauffüllen nach dem Abräumen einer Stufe

**Nicht rekonstruierbar:**
- die eigene Position in der Warteschlange. Aggregierte Tiefe ist kein Market-by-Order.
- Stornierung gegenüber Ausführung im Einzelfall. Die Menge sinkt aus beiden Gründen; nur mit Trades am selben Preis grob
  trennbar.
- verdeckte Absicht wie Iceberg-Orders

**Messhindernisse:**
- verlorene oder unvollständige Pakete: Die Rekonstruktion bricht, `depth_check` meldet das.
- Paketbildung durch ATAS: Die Reihenfolge innerhalb eines Pakets ist keine Börsenfolge.
- fehlende Marktzeit

**Spätere passive Simulation:** Sie muss Nichtfüllung, Teilfüllung, Abbruch, nachteilige Bewegung nach dem Fill und mehrere
Annahmen zur Warteschlange (vorn, hinten, anteilig) berichten. Berührung ist kein Fill. In diesem Auftrag gibt es keine
Limit-PnL-Kurve.

## 10. Dateien und Befehle

- `research/data-engine/depth_check.py`: `python -I depth_check.py <datei|ordner>`
- `research/data-engine/depth_replay_eval.py`: `python -I depth_replay_eval.py <ordner> --approved-day JJJJ-MM-TT [--qa-scope "..."]`
- `research/data-engine/depth_testfiles.py`: `python -I depth_testfiles.py <leerer-ordner>` (eigene Testdateien)
- Tests: `python -I research/data-engine/test_depth_check.py` (36) und `test_depth_reader.py` (19)
- Eingefroren vor dem ersten Replay-Datensatz: `docs/genesis/DOM_QA_PRUEFER.lock.json` (DOMQA-v1). Die Schwellen
  (≥ 2 Ebenen je Seite in ≥ 95 % der Snapshots, exakte Rekonstruktion) lassen sich nach einem Test nicht mehr unbemerkt
  anpassen; Änderungen nur als neue Version.
