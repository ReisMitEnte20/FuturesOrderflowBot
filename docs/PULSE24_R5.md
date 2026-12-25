# PULSE 24 im Demo-Dashboard

Route /pulse, auch über „Demo-Bot → PULSE 24“. Nur lokale Simulation. Keine Verbindung zu einem Konto oder zu TradingBot.Execution. Keine Änderung der laufenden ATAS-Strategie, der Gates oder des Vorwärtsregisters.

## Lokal

- Code aktualisieren und Dashboard und DevDashboard mit dem gleichen Stand starten. Bei laufender Aufnahme keinen Backend-Neustart erzwingen. Vite liest den API-Port aus VITE_API_URL.
- „Recorder“ liest den TickDbService-Ordner und den Frontmonat aus dem bestehenden Rollkalender. GET /api/demo/pulse akzeptiert nur lokalen Zugriff; beim ersten Aufruf wird der Börsentag rekonstruiert. Die Modelle werden beim Abruf aktualisiert. Kein Hintergrundhandel, kein dauerhaftes Journal. Für die spätere Nachrechnung die Recorderdateien aufbewahren.
- Heutige Quelle: Monatskontrakt/parts/yyyy-MM-dd/live-*.jsonl in Namensreihenfolge. Keine überlappenden Dateien verwenden. NY-Profil: vorheriger Wochentag im selben Vertrag, zuerst die Tagesdatei .jsonl.gz, sonst Live-Teile. Keine automatische Feiertagsergänzung. Profil benötigt 150 NY-Minuten und keine Lücke >60 s. Tage mit fehlendem Profil liefern keine V-Einstiege.
- Bei Einstieg in die Aufnahme mitten im Fenster ist dieses gesperrt. Der erste Print der Startminute muss innerhalb der ersten sechs Sekunden liegen. Eine Pause >60 Sekunden bei offener Position macht das Resultat unbekannt. „Teilaufnahme“ kennzeichnet fehlende Zeitfenster; es ist keine Bescheinigung vollständiger Marktdaten.
- Chart: letzte 40.000 Prints beim Verbinden, danach fortlaufend bis maximal vier Millionen, dann neuer Ausschnitt. Die Modellrechnung verwendet die vorhandenen Tagesdateien, nicht nur den Chart-Ausschnitt. Bei Pause, Verbindungsfehler oder Rückspulen auf Status achten. Bei manuellem Rückspulen werden die aktuellen Tagesresultate ausgeblendet.
- „Tickdatei öffnen“ für Offline-Replay. Lokale CSV (Time,Instrument,Price,Volume,AggressorSide) oder JSONL / JSONL.GZ mit t,p,q,a. Ein MNQ-Kontrakt pro Datei. Die Reihenfolge bei gleichen Zeitstempeln bleibt erhalten. Der Import verändert die Modellkonten nicht.
- 4RxV: Regel wie RangeXvBarBuilder, Scale 1/2/4, Close an überschrittener Grenze, Trigger gehört zur nächsten Kerze. Gedimmte Kerzen vor dem Einschwingen können vom Chart mit längerem Vorlauf abweichen. UTC bei M1/M5. Keine synthetischen Ticks. JavaScript und C# wurden an einem Ausschnitt über alle neun Kombinationen verglichen; kein neuer Test in ATAS.

## Modelle und Ergebnisse

V ist eine Preisreaktion am Vortags-NY-POC mit M1-Bestätigung, nicht B/R0. Zusätzliche Rücktests sind nicht aktiv. NY-Profil 09:30–12:00 NY. Handelsfenster London 08:00–11:00 Ortszeit und NY 09:30–12:00 Ortszeit; fünf Minuten vor Ende schließen. Eine Position, kein Aufstocken, max. 10 Einstiege, davon 3 London. Verlustbudget 250 USD, ab +350 USD realisiert keine neuen Einstiege. Strukturstop, 2R ab Fill. Kein Prop-Firm-Kontosimulator.

Bei zwei Ticks Slippage und 1 USD Gebühr je Roundtrip und MNQ:

| Variante | Trades | Netto USD | Max. DD nach Trades | Ohne 5 beste Tage |
|---|---:|---:|---:|---:|
| V 125 |105|3612,50|875|1836|
| V 150 |110|5053|861|3032|
| Guard 125 |107|3449,50|701|1911,50|
| Guard 150 |109|4739,50|861|2718,50|

V plant 2 Ticks beim Einstieg und 3 beim Stop, Guard plant 3 + 3. Die Reserve ändert nur die Größe oder sperrt einen Einstieg. In allen vier virtuellen Konten werden 2 Ticks je Markt- bzw. Stop-Ausführung modelliert; Ziel als Limit. Historische Stressrechnung 1/2/3 Ticks separat im Größenvergleich. Bei 3 Ticks waren die größten Einzelverluste von V 125/150 jeweils 126/151 USD, bei Guard 122,50/150 USD. Gaps können weiterhin größere Verluste verursachen.

206 vollständige Tage Januar bis November 2026 mit beiden Fenstern, davon deutlich weniger aktive Tage. M1-Footprints, Stop zuerst bei unklarer Reihenfolge. Bereits verwendete Forschungsdaten; keine 4RxV-Rendite, kein unabhängiger Test, keine verlässliche Monatsprognose. Keine automatische Übernahme einer Variante.

## Prüfung und Reproduktion im Repo-Root

- dotnet run --project research/pulse-r5 -c Release
- node --test dashboard/tests/pulse24.test.mjs
- Isolierter Prüfhost: dotnet run --project research/pulse-r5 -c Release -- serve PFAD_ZUM_TICKROOT (http://127.0.0.1:5919/pulse24/index.html). Der Host nutzt die gleichen Modelle und denselben API-Handler.
- python research/pulse-r5/export.py ALPHA_DATENORDNER bars.csv (DuckDB, eigene bars_1m.parquet und footprint_levels.parquet)
- dotnet run --project research/pulse-r5 -c Release -- bars bars.csv NEUER_ORDNER
- python research/pulse-r5/compare.py NEUER_ORDNER
- Optional weitere Argumente für compare.py: ursprünglicher R4-Laufordner zum Bytevergleich und danach Ausgabe für study.js. Das Frontend enthält redaktionelle Texte für den 2026-Lauf. Lokale Läufe, Aufnahmen und Konfigurationen nicht committen.
