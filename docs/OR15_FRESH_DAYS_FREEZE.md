# Fehlausbruch an der 15-Minuten-Eröffnungsrange, nur Preis — fixierter Kandidat und Prüfung auf ungenutzten Tagen

Festgelegt am 2026-12-04, **vor** dem Lauf auf neuen Tagen. Keine Parameteroptimierung. Diese Prüfung ändert keine Regel.

## 1. Fixierter Kandidat (genau so im Lauf `ofv-20261204-174125` verwendet)

Variante `or15-preis` („15-min-Opening-Range · Preisregel allein“), Code `OrderflowFailedBreakoutCandleStrategy` mit
`CandleLevelMode.OpeningRange15` und `CandleOrderflowFilter.None` (Basis `SessionCandleSetupStrategy`), Engine `OhlcBacktestEngine`.

| Punkt | Regel |
|---|---|
| Instrument | MNQ, 1 Kontrakt, Tick 0,25, 2 USD/Punkt (`config/instruments`) |
| Sessions | London 08:00–11:00 Europe/London, New York 09:30–12:00 America/New_York (`config/sessions/london-newyork.example.json`), sommerzeitrichtig in UTC |
| Daten | 1m-OHLC der Session; 5m-Kerzen daraus (Raster :00/:05, nur vollständige mit 5 Minuten) |
| Level | Eröffnungsrange = Hoch/Tief der drei 5m-Kerzen ab Sessionbeginn (erste 15 Minuten); bekannt ab Sessionbeginn + 15 min. Fehlt eine dieser Kerzen: kein Level an diesem Tag |
| Signal | Erste 1m-Kerze (Beginn ≥ Ende der Range), die das Range-Tief unterschreitet (Long) bzw. das Hoch überschreitet (Short) und wieder **innerhalb** schließt. Je Richtung höchstens ein Kandidat pro Session. Bricht eine Kerze beide Seiten und schließt innen: kein Signal |
| Entscheidung | Am Schluss der Signalkerze, nur ohne offene Position und vor dem Close-Out |
| Einstieg | Market zum OPEN der nächsten 1m-Kerze ± 1 Tick Slippage (adverse) |
| Stop | Extrem der Signalkerze ∓ 1 Tick (Long: Tief − 0,25; Short: Hoch + 0,25); liegt er nach einem Gap nicht auf der Verlustseite des Fills: kein Trade |
| Ziel | 2R ab Fill (R = |Fill − Stop|), Limit |
| Fills im Trade | Stop: Market, an Stop ± 1 Tick, bei Gap am OPEN ± 1 Tick. Ziel: Limit genau am Ziel, bei günstigem Gap am OPEN. Berührt eine Kerze Stop und Ziel: **Stop zuerst** |
| Close-Out | Ab Sessionende − 5 min keine Einstiege; offene Position am Schluss der Kerze, die zum Close-Out endet, Close ± 1 Tick |
| Kosten | 0,39 USD je Seite (Gebührenprofil MNQ aus `config/fees`), Slippage 1 Tick; Stress 2 Ticks |
| Ergebnisgröße | Netto nach Kosten |

## 2. Zeitraum und Datenquellen für ungenutzte Tage

**Zeitraum:** alle lokal vorhandenen MNQ-Session-Tage vom 2026-01-02 bis 2026-12-04 (Stand dieser Festlegung).
Durchsucht: ATAS-Collections (London/NY, F:), Recorder-Aufnahmen (F:), Altbestand (F:), Sierra-Chart-Daten (F:), ATAS-Live-Mitschnitte
(`artifacts/atas-capture`, inklusive der beim Anhängen gesendeten 1m-Chart-Historie `hist`), CSV-Exporte im Projekt.

## 3. Ausschlussgründe (in dieser Reihenfolge geprüft)

1. **In den 448 Session-Tagen enthalten** (`artifacts/strategy-research/candles/days.json`, `used = true`) → bekannt, nie Holdout.
2. **Für die Auswahl oder Entwicklung einer Fehlausbruch-Regel benutzt:** London 03.12. (V1-Tickläufe, V2-Paarvergleich, Replays),
   New York 27.11. (Setup-Beobachter, Start C). Reine Bridge-/Parity-Diagnosen ohne Strategieauswertung schließen einen Tag nicht aus.
3. **Kerzen unvollständig:** weniger als 95 % der Sessionminuten (gleiche Schwelle wie `extract_candles.py`) oder die Quelle deckt
   Sessionbeginn bis Sessionende nicht ab.
4. **Keine Rohpreise:** 1m-Kerzen nur auf gruppiertem Raster (ATAS-Chart Scale 2 = 0,5 oder Scale 4 = 1,0). Die Regel setzt den Stop
   1 Tick (0,25) jenseits des Kerzenextrems; gruppierte Hochs/Tiefs würden Level, Stop und Fill verschieben.
5. **Mehrere Quellen für denselben Tag:** nur Rohpreis-Quellen; weichen zwei Rohpreis-Quellen in einer Minute ab → Tag ausgeschlossen.

Fehlende echte Ticks oder fehlender Footprint sind **kein** Ausschluss (die Preisregel braucht nur 1m-Kerzen).

## 4. Auswertung

Unveränderte Regel, getrennt gespeichert als eigener Lauf (Ergebnisse → „… ungenutzte Tage“). Ausgewiesen je Session: Trades, Netto,
Netto je Trade, Max. Drawdown, Netto mit 2 Ticks. Die Tage gelten als frisch, sind aber wenige: ein Ergebnis darauf ist ein Zusatzbeleg,
keine Bestätigung. Kein Teil der 448 wird nachträglich zum Holdout erklärt.

## 5. Ergebnis (nachgetragen **nach** dem Lauf, Regeln oben unverändert)

Lauf `ofv-20261204-182141-ungenutzt` (Ergebnisse → „… · Ungenutzte Tage (nicht in den 448)“), Kerzen aus
`artifacts/strategy-research/candles-fresh` (`extract_fresh_candles.py`, nicht im Repo).

Geeignet: London 27.11. (Mitschnitt 20261127-143929/source-42), London 02.12. und New York 02.12. (20261202-225508/source-1),
jeweils 1m-Rohpreise, Raster 0,25. Ausgeschlossen: NY 20.02. und 19.03. (3, 130/150 bzw. 119/150 min), NY 19.11. (3, Recorder 2–3 min),
NY 20.11. (4, nur Raster 0,5), London/NY 30.11. (4, nur Raster 1,0), NY 27.11. und London 03.12. (2, Regelauswahl).

| Session | Tage | Trades | Netto (1 Tick) | je Trade | Max. DD | Netto (2 Ticks) |
|---|---|---|---|---|---|---|
| London | 2 | 2 | −30,06 | −15,03 | 30,06 | −32,06 |
| New York | 1 | 0 | 0,00 | – | 0,00 | 0,00 |
| Beide | 3 | 2 | −30,06 | −15,03 | 30,06 | −32,06 |

Trades: London 27.11. Short, Fill 26.764,50, Stop 26.770,75 nach 1 min (−13,78); London 02.12. Long, Fill 27.283,50, Stop 27.276,00
nach 1 min (−16,28). New York 02.12.: kein Fehlausbruch an der Range. Zwei Trades sind statistisch bedeutungslos – kein Beleg in
die eine oder andere Richtung; die 448 bleiben der einzige (in-sample) Befund.
