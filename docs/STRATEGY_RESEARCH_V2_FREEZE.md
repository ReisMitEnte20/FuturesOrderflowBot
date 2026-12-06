# Strategiesuche V2 – drei Ideen, vor dem ersten Lauf eingefroren

> Festgelegt am **2026-12-04, vor jedem Lauf dieser Suche**. Nach den Läufen werden Regeln, Varianten, Kosten, Datentrennung und
> Auswahlregel nicht mehr geändert. Neue Ideen = neue Version mit eigenem Dokument.

## Daten

| Datenart | Quelle | Was sie belegt | Verwendung |
|---|---|---|---|
| **Kerzen (1m, daraus 5m)** | Collections London 08:00–11:00 Europe/London, New York 09:30–12:00 America/New_York (ATAS-Replay `CandlesAndGeneratedBestPrices`) | NUR die ATAS-1m-Kerze (OHLC + Volumen). Die Ticks darin sind aus der Kerze generiert: **keine** Tick-Reihenfolge, **kein** Delta, **kein** 4RxV | breite Kerzenauswertung A/B/C |
| **echte Ticks** | ATAS-Live-Rohstrom (Tick-Session-Inventar, Status „geeignet“) | Tick-Reihenfolge, Aggressor/Delta, 4RxV | Paarvergleich Einstieg ohne vs. mit 4RxV/Delta (Idee A) |

- 1m-Kerze = erster/höchster/tiefster/letzter Preis und Volumen aller Zeilen einer Minute (generierte Zeilen bilden die ATAS-Kerze ab).
- Je Session und Tag genau **eine** Aufnahme (Collection-Job): bevorzugt `coverageStatus = complete`, `summary_clean`, keine Tick-Drops;
  bei mehreren gleichwertigen die zuerst angelegte Collection. Gelesen wird nur der Byte-Bereich dieses Jobs → kein Tag doppelt.
- Ein Tag zählt für eine Session nur mit ≥ 95 % der Sessionminuten.
- 5m-Kerzen werden aus den 1m-Kerzen gebildet (Raster :00/:05, nur vollständig mit 5 Minuten). Vor Sessionbeginn liegen keine Kerzen vor:
  Levels und Trend entstehen ausschließlich aus Kerzen derselben Session.

## Zeitliche Trennung (chronologisch, vor dem Lauf)

| Teil | Zeitraum (Handelstage) | Zweck |
|---|---|---|
| Entwicklung | **2026-01-02 – 2026-08-31** | alle Varianten rechnen, **eine** Favoriten-Konfiguration wählen |
| Schluss (unangetastet) | **2026-09-01 – 2026-11-24** | erst NACH der Wahl geöffnet; einmalig; keine Änderung |
| Tick-Paarvergleich | alle geeigneten echten Tick-Sessions (Stand 04.12.: London 03.12.) | Orderflow-Mehrwert, getrennt berichtet |

Hinweis zur Unabhängigkeit: Für A/B/C wurde auf Sep–Nov noch nichts gerechnet. London 03.12. wurde in V1 bereits angesehen
(Entwicklung) und ist deshalb kein frischer Schlusstest für Orderflow.

## Gemeinsame Regeln (alle Ideen, alle Varianten)

- 1 MNQ, höchstens eine Position. Gebühren `config/fees/amp-rithmic-mnq.example.json` (0,39 USD je Seite), Slippage 1 Tick je
  Markt-Fill (Einstieg, Stop, Zeit-/Session-Ausstieg); Ziel = Limit ohne Slippage. Sensitivität: 2 Ticks je Markt-Fill.
- Engine: bestehende `OhlcBacktestEngine`. **Signal am 1m-Schluss, frühester Fill = OPEN der nächsten 1m-Kerze** (fehlt sie: kein Einstieg).
  Stop als Stop-Market (Gap: zum Open ± Slippage), Ziel als Limit (Gap: Preisverbesserung). Berühren Stop und Ziel dieselbe Kerze:
  konservativ Stop (als „mehrdeutig“ gezählt). R = |Fill − Stop|, Ziel = Fill ± k·R. Liegt der Stop beim Fill auf der falschen Seite: kein Trade.
- Session: Signale nur aus 1m-Kerzen, die **vor Close-Out** (5 min vor Sessionende) schließen. Am Schluss der Kerze, die zum Close-Out endet,
  wird eine offene Position glattgestellt (Markt).
- Je Level und Richtung höchstens ein Kandidat; neue Signale nur ohne offene Position (die Strategie führt die Position exakt nach den
  Engine-Regeln mit; der Lauf muss 0 Gegensignal-Schließungen zeigen).

## Idee A – Fehlausbruch (Kerzenvariante der Regel `fehlausbruch-delta-v1`)

1. Level: Hoch/Tief der **zuletzt geschlossenen 5m-Kerze**; bekannt ab ihrem Schluss.
2. Signal Long: die erste danach beginnende 1m-Kerze mit **Tief < Level-Tief** und **Schluss > Level-Tief** (Durchbruch und Rückkehr in
   derselben 1m-Kerze; entspricht „Ausbruch + 1m schließt wieder innerhalb“). Short spiegelbildlich am Level-Hoch.
3. Einstieg: Open der nächsten 1m-Kerze (**kein 4RxV** – Kerzendaten enthalten keinen).
4. Stop: Tief der Signalkerze − 1 Tick (Short: Hoch + 1 Tick). Ziel: k·R. Zeitablauf: nur Session-Close-Out (wie V1).

## Idee B – Ausbruch mit Rücktest

1. Level: höchstes Hoch / tiefstes Tief der **letzten 6 geschlossenen 5m-Kerzen** (30 min); bekannt ab Schluss der jüngsten.
2. Ausbruch Long: eine 1m-Kerze **schließt** > Level-Hoch. Ab dann ist das Level fixiert.
3. Rücktest: innerhalb der nächsten **10** 1m-Kerzen eine Kerze mit **Tief ≤ Level** und **Schluss > Level** (getestet und gehalten) = Signal.
   Schließt vorher eine 1m-Kerze ≤ Level (Long), ist der Kandidat verworfen. Short spiegelbildlich.
4. Einstieg: Open der nächsten 1m-Kerze. Stop: Tief der Rücktestkerze − 1 Tick (Short: Hoch + 1 Tick). Ziel: k·R. Zeitablauf: **60 min**.

## Idee C – Trend-Pullback

1. 5m-Richtung: EMA(9) der Schlusskurse geschlossener 5m-Kerzen (ab der 9. Kerze der Session). Aufwärts = letzter 5m-Schluss > EMA9 und
   EMA9 > EMA9 von vor 3 Kerzen. Abwärts spiegelbildlich. Bekannt ab Schluss der 5m-Kerze.
2. Rücksetzer (1m): mindestens **2** aufeinanderfolgende 1m-Kerzen mit Schluss < Vorkerzen-Schluss (Aufwärtstrend).
3. Bestätigung: die nächste 1m-Kerze, die **über dem Hoch der Vorkerze schließt** = Signal (Abwärts spiegelbildlich).
4. Einstieg: Open der nächsten 1m-Kerze. Stop: tiefstes Tief des Rücksetzers inkl. Signalkerze − 1 Tick. Ziel: k·R. Zeitablauf: **60 min**.

## Varianten (vorab, je Idee genau zwei)

| Variante | Ziel k |
|---|---|
| `…-1r` | 1R |
| `…-2r` | 2R |

→ 6 Kerzen-Konfigurationen, jeweils London und New York getrennt ausgewiesen.

## Auswahlregel (Entwicklung) – vorab

1. Kandidat nur mit ≥ 100 Trades (London + New York) in der Entwicklung, Netto nach Kosten > 0 und Profit Factor ≥ 1,10.
2. Favorit = höchstes Netto nach Kosten (London + New York) unter den Kandidaten; Gleichstand → höherer Profit Factor.
3. Eine Session wird nur empfohlen, wenn der Favorit dort in der Entwicklung nach Kosten positiv ist.
4. Erfüllt keine Konfiguration (1), gibt es keinen Favoriten: Aussage „trägt nach Kosten nicht“. Der Schlusszeitraum wird dann trotzdem
   einmal für alle gezeigt, aber nicht zur Auswahl benutzt.
5. Schlusszeitraum: „bestanden“, wenn der Favorit dort nach Kosten positiv ist und PF ≥ 1,0 hat.

## Tick-Paarvergleich (Idee A, echte Ticks)

Gleiche Basiskandidaten (`FailedBreakoutDeltaSetup`, 5m-Level, 1m-Rückkehr), gleicher Stop (Rohextrem der 1m-Kerze ∓ 1 Tick), 2R, Close-Out:
- **ohne Orderflow:** Einstieg am ersten Trade nach dem bestätigenden 1m-Schluss (Markt),
- **mit 4RxV/Delta:** Regel V1 (Triggerkerze mit passendem Delta, Einstieg beim Bruch des Triggerlevels).
- HVN / Heavy Absorption nur dort, wo zum Signalzeitpunkt auswertbar; „nicht auswertbar“ getrennt gezählt.
