# Multi-Timeframe-Orderflow-Backtest (5m · 1m · Range-Modell) mit Entscheidungsspur und Trade-Rewind

**Klickweg** (dieselben drei Ansichten wie alle Läufe, keine eigene Leiste):

1. **Backtest** → Strategie „MTF-Funktionstest (5m · 1m · Range-Modell, technisch)“ (`?view=backtest&data=mtf`).
2. Daten wählen: synthetisch oder ATAS-Aufnahme mit Tag und Sessions (London, New York oder beide).
3. Datenprüfung lesen → **Backtest starten**.
4. **Ergebnisse** öffnet den Lauf (`?view=results&mrun=<Lauf>`): Kennzahlen, Datenprüfung, Journal mit Entscheidungsspur,
   Beinahe-Einstiege.
5. Journal → **Im Replay** öffnet den Trade-Rewind unter **Replay** (`?view=replay&mrun=<Lauf>&trade=<Index>`);
   „← Ergebnis“ führt zur markierten Zeile zurück.

Alte Direktlinks `/backtesting?view=mtf&mrun=<Lauf>&mtrade=<Index>` werden auf diese Ansichten umgeschrieben.

**Gesperrt:** Auf ATAS-Aufnahmen ist der Start gesperrt (siehe „4RxV“ unten). Lauffähig ist nur der technische
Funktionstest auf synthetischen Ereignissen; dort heißen die Range-Bars „Range-Modell (vorläufig)“, nicht „4RxV“.

## Wo die Strategie Marktereignisse verarbeitet

| Pfad | Was die Strategie bisher sah | Was das Frontend zeichnete |
|---|---|---|
| Tick-Bericht (DeltaFlow) | `OrderFlowBarAggregatorStrategy`: eine N-Tick-Sicht | 5-Minuten-Kerzen im Browser (`tickReplay.ts`), nur Anzeige |
| London + New York | dieselbe N-Tick-Sicht hinter `SessionGateStrategy` | wie oben |
| **neu: Multi-Timeframe** | `MultiTimeframeHost`: 5m, 1m und rangeXV **gleichzeitig** aus einer Ereignisfolge | Rewind zeigt den vom Server aufgezeichneten Zustand |

**Die Lücke:** Die Strategie kannte nur eine Sicht. Mehrere sichtbare Charts entstanden nur im Browser.

**Die Lösung:** `MultiTimeframeHost` ist ein normales `IStrategy` auf der **bestehenden** `BacktestEngine`, die Kette
RiskManager → OrderManager → PositionManager bleibt dieselbe. Er schreibt alle Sichten bei jedem Ereignis fort, auch ohne
Browser. Es gibt keine zweite Engine.

## Verarbeitungsreihenfolge je Ereignis (verbindlich für Schnelllauf, Replay und Rewind)

1. Die Engine füllt offene Orders mit diesem Ereignis.
2. Barabschlüsse werden erkannt:
   - Eine Zeitbar gilt als geschlossen mit dem **ersten Ereignis ab ihrem Ende**.
   - Eine rangeXV-Bar schließt, wenn das Ereignis ihre Spanne überschreiten würde.
3. Das Ereignis fließt in alle Sichten und in den Sessionkontext.
4. Die Strategie entscheidet auf diesem Zustand.
5. Die Order ist frühestens beim **nächsten** Ereignis füllbar.

**Gleiche Zeitstempel:** Es gilt die Reihenfolge der Quelldatei. Die Reihenfolge zu BBO- und DOM-Strömen wird nicht
behauptet; diese Ströme sind hier nicht beteiligt.

## 4RxV

- **Dein Chart:** laut `%APPDATA%\ATAS\Workspaces_v3\Trading321.ws` ist es der ATAS-Charttyp `rangeXV` mit Period 4
  (MNQ); der ES-Chart ist rangeXV 2.
- **Unsere Umsetzung ist vorläufig:**
  - Die Spanne beträgt 4 × TickSize.
  - Der auslösende Trade eröffnet die neue Bar zu seinem Preis.
  - Bei Preissprüngen entstehen keine Zwischenbars.
  - Zum Sessionbeginn startet eine neue Bar.
- **ATAS-Gleichheit ist nicht bestätigt.** Oberfläche und Bericht zeigen das an jeder Stelle.
- **Startsperre:** `RangeXvBarBuilder.VerifiedAgainstAtas` ist `false`. Solange das gilt, meldet die Datenprüfung für jede
  Strategie, die `rangeXV` braucht, auf Aufnahmen „blockiert“ mit Grund. Es wird nicht ersatzweise mit gewöhnlichen
  Range-Bars oder einem anderen Zeitrahmen gerechnet. Im Replay der Aufnahmen bleibt Range gesperrt.
- **Bestandsaufnahme (2026-11-26):**
  - Untersucht wurde die London-Aufnahme `MNQ_20261125_091459Z` (17.11.2026), Recorder `proto-2c-sharedroot`.
  - `bars.ndjson` enthält 35 abgeschlossene **5-Minuten**-Kerzen, Abstand immer 300 s, je Bar genau ein Eintrag. Es gibt
    keine Aktualisierungen während der Kerzenbildung.
  - `meta.json` hat kein Chart- oder Period-Feld. In den Aufnahmen liegen keine rangeXV-Bars.
  - 5-Minuten-Bars und übereinstimmendes Tagesvolumen sind **kein** Beleg für identische Range-Bars.
- **Noch benötigt – genau ein Referenzexport** aus dem ATAS-4RxV-Chart (rangeXV, Period 4, MNQ):
  - **Zeitraum:** 17.11.2026, London ab 08:00 UTC, mindestens 200 aufeinanderfolgende Bars.
  - **Felder:** Startzeit, Open, High, Low, Close, Volumen, Trade-Anzahl, Delta.
  - **Form:** CSV-Export oder eine kurze lesende Aufnahme mit dem bestehenden Recorder.
  - Damit wird das Modell offline gegen die Ticks desselben Tages verglichen. Erst danach darf
    `VerifiedAgainstAtas` umgestellt werden.

## Kontext (Sessionreset; Konto und Tagesrisiko laufen weiter)

| Wert | Definition |
|---|---|
| Session-VWAP | Σ(Tradepreis × Volumen) / Σ Volumen ab Sessionbeginn – eigene Berechnung, keine ATAS-Linie |
| CVD | Σ(Käufer- − Verkäuferaggressor) ab Sessionbeginn |
| Volumenprofil | sich entwickelnder POC (bei Gleichstand der niedrigere Preis); VAH/VAL 70 %, jeweils die größere Nachbarstufe hinzunehmen |
| TPO | 30-Minuten-Perioden ab Sessionbeginn, jede gehandelte Preisstufe zählt einmal je Periode; eigener POC/VAH/VAL, getrennt vom Volumenprofil |
| Swings | 5m-Fraktal mit Stärke 2: Extrempunkt (Bar/Zeit) und Bestätigung (Ereignis bei Abschluss der zweiten Folgebar) getrennt |
| Absorption | Fenster 30 s, aggressives Volumen ≥ 150, Fortschritt ≤ 2 Ticks – nur Beobachtung, keine Behauptung über Limitorders |

## Entscheidungsspur und Rewind

- **Spur:** Sie wird beim Entscheiden gespeichert (`DecisionTrace`). Sie enthält:
  - Ereignis, Marktzeit, Session, Strategieversion und Parameter;
  - die 5m-, 1m- und rangeXV-Bars (offen und geschlossen);
  - den Kontext;
  - je Regel Rolle, Istwert, Sollwert und Ergebnis (erfüllt / verletzt / nicht prüfbar);
  - die von der Regel benutzten Werte, getrennt von nur sichtbaren.
- **Beinahe-Einstiege:** Der Trigger war erfüllt, der Einstieg wurde abgelehnt; der tatsächliche Grund wird mitgespeichert.
- **Zuordnung:** Jeder Trade ist über die IDs verknüpft: Signal → Order → Fill.
- **Rewind:**
  - Der Server wiederholt den Lauf ab Sessionbeginn, damit VWAP, CVD, Profile und Strategie am Fensterbeginn exakt ihren
    damaligen Zustand haben. Es wird keine Kopie der Session pro Trade angelegt.
  - Er prüft per Fingerabdruck, ob die Wiederholung dem gespeicherten Lauf entspricht.
  - Er liefert je Ereignis den Zustand aller drei Sichten.
  - Der Browser zeigt nur, was bei der Cursorposition bekannt war.
- **Alte Läufe:** Ohne Spur erscheint „damals nicht aufgezeichnet“.

## Datenprüfung vor dem Start

Der Lauf zeigt, was der gewählte Datensatz erlaubt. Er unterscheidet:
- ATAS-Minutenwerte,
- generierte Replay-Ereignisse,
- eigene Berechnungen,
- fehlende Daten,
- vorläufige Annahmen (rangeXV).

Drops und Quellenkonflikte blockieren den Start. Eine Aufnahme mit generierter Tickfolge startet nur als ausdrücklich
gewählter **Demonstrationslauf**, und der Bericht bleibt so beschriftet.

## Grenzen

- **Die ATAS-Semantik von rangeXV ist unbestätigt.** Es fehlt ein Vergleich mehrerer aufeinanderfolgender Bars gegen
  deinen ATAS-Chart (über die Live-Bridge auf dem 4RxV-Chart).
- **Nur der technische MTF-Funktionstest ist verfügbar**, keine Handelsstrategie.
- **Robustheitsprüfungen für MTF-Läufe** (Walk-forward, Monte Carlo, Kostenstress, PBO) sind nicht angebunden. Die
  Kennzahlen im Bericht stammen nur aus dem Basislauf.
- **Ungeprüfte Daten:** BBO, DOM und Tape stehen in den vorhandenen Aufnahmen nur generiert zur Verfügung.
