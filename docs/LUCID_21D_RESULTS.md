# LucidFlex 50K – 21 Kalendertage: Ergebnis der Ergänzung OIP

Lauf **`l21-20261207-031238`** (Ergebnisse → „LucidFlex 50K – 21 Kalendertage“), Regeln unverändert aus
[LUCID_21D_FREEZE.md](LUCID_21D_FREEZE.md) (vor dem Lauf festgelegt). Erster Lauf `l21-20261207-030735` ist zahlengleich (nur ohne
Replay-Beispiele). Nur Simulation auf bereits untersuchten Daten; überlappende Startfenster sind nicht unabhängig – keine
Zukunftswahrscheinlichkeit. Keine Live-Freigabe.

## Entscheidung: **Ziel verfehlt**

| Kriterium (3 MNQ, 1 Tick, Tag 21; Netto/DD fortlaufend 1 MNQ) | M4 | M1 | erfüllt |
|---|---|---|---|
| mehr bestandene 21-Tage-Starts | 0 / 183 | 0 / 183 | ✗ |
| kein zusätzlich verlorenes Evaluationskonto | 0 | 0 | ✓ |
| zusätzliches Netto bei 1 Tick | +388,00 | – | ✓ |
| zusätzliches Netto bei 2 Ticks | +386,00 | – | ✓ |
| Max. Drawdown nicht höher | 604,50 | 486,50 | ✗ |

**Ursache:** Die Delta-Ergänzung ist zu selten (13 Signale in 448 Sessions, 12 ausgeführt), um ein Konto in drei Wochen auf 3.000 USD
zu bringen, und ihr Plus hängt an einem Monat (November +873 USD von insgesamt +855 USD bei M2; ohne die 5 besten Tage −437 USD). Mit
3 MNQ erreicht V1 in 21 Tagen im Median einen Höchstgewinn von 846 USD (bestes Fenster 2.964 USD, keines ≥ 3.000); M4 liegt bei
780 USD (bestes Fenster 2.980,50 USD). Im Mittel bringt V1 bei 3 MNQ rund 640 USD je 21 Kalendertage.

## Prüfungen

| Prüfung | Ergebnis |
|---|---|
| V1 alt (1 MNQ, 0,39 USD/Seite, 1 Tick) | 142 Trades / +3.880,74 ✓ |
| V1 nur Gebühr 0,50 USD/Seite | 142 Trades / +3.849,50 ✓ (= 3.880,74 − 142 × 2 × 0,11) |
| Einzelsimulation + Steuerung ohne Grenzen = Sequenzlauf | 142 / +3.849,50 ✓ |
| Preis-Signal mit fehlendem Delta (gleiche Datenbasis) | 0 ✓ |
| Mehrdeutige Kerzen (Stop und Ziel in einer 1m-Kerze) | 0 (V1, OIP-P, OIP-D) |
| Konto-Vetos / Gap-Überschreitungen (alle Modelle, 3 MNQ) | 0 / 0 |

Feste Startlisten (ergebnisunabhängig): Tag 3: 219 · Tag 7: 213 · Tag 14: 198 · **Tag 21: 183** · Tag 30: 165 (dieselben 165 auch für
Tag 21 ↔ 30). Ausgeschlossen sind Fenster über die NY-Datenlücken 20.02., 19.03., 19.–24.11. und über das Datenende.
Der frühere Unterschied 222/223 (Intelligent Trader) kam von einer ergebnisabhängigen Beobachtbarkeit – hier ausgeschlossen.

## OIP-Abdeckung (448 Sessions)

Aktivierung (5m-Schluss jenseits Range + VWAP) 442 · erster Rücklauf berührt 310 · Preissignal (OIP-P) **34** · mit Delta (OIP-D) **13**.
Ohne Signal: erste Berührung hält nicht 169 · kein Rücklauf in 10 Kerzen 131 · keine Bestätigung 107 · Datenlücken 7. Delta verwirft
21 der 34 Preissignale. Kein Signal scheiterte an fehlendem Delta (VWAP und Delta stammen aus demselben Footprint).

## Konten (3 MNQ, 1 Tick, offen sicher; Spanne der Modi identisch)

| Modell | Tag 3 | Tag 7 | Tag 14 | **Tag 21** | Tag 30 | Tag 21 auf 30-Tage-Starts | verloren (alle Tage) |
|---|---|---|---|---|---|---|---|
| M1 V1 allein | 0/219 | 0/213 | 0/198 | **0/183** | 0/165 | 0/165 | 0 |
| M2 Ergänzung allein (Delta) | 0 | 0 | 0 | **0/183** | 0/165 | 0/165 | 0 |
| M3 V1 + Ergänzung ohne Delta | 0 | 0 | 0 | **4/183** | 13/165 | 4/165 | 0 |
| M4 V1 + Ergänzung mit Delta | 0 | 0 | 0 | **0/183** | 8/165 | 0/165 | 0 |

- Funded verloren: 0. Auszahlung möglich bis zum Stichtag: 0 (bei Tag ≤ 30 kann nach dem Bestehen noch kein 5-Tage-Zyklus vergangen sein).
- 1 MNQ: in keinem Modell und keinem Horizont ein bestandenes oder verlorenes Konto. 2 und 3 Ticks: gleiche Zählungen wie 1 Tick.
- Übergänge (Tag 21): M4 gegen M1 unverändert 183/183. M3 gegen M1: 4 neu bestanden (Starts 15.07., 16.10., 19.10., 20.10.), auf
  **5 verschiedenen Handelstagen** beruhend. Tag 30: M4 gegen M1 8 neu bestanden (Starts 07.–16.10.) auf 5 Tagen; M3 gegen M1 13 auf 17 Tagen.
- Nicht überlappende 21-Tage-Fenster (14 ab 02.01.): nur M3 besteht in einem (16.10.–05.11.).

## Fortlaufende Strategie (gleiche Tagessteuerung, ohne Kontoregeln, 1 MNQ, 0,50 USD/Seite)

| Modell | Trades | Ergänzung | Netto 1 / 2 / 3 Ticks | PF | Max. DD | Verlustserie | Gewinn-/Verlusttage | ohne 5 beste Tage | London / NY |
|---|---|---|---|---|---|---|---|---|---|
| M1 | 111 | 0 | 3.340,50 / 3.201,50 / 3.178,50 | 1,97 | 486,50 | 8 | 47 / 31 | 1.543,50 | 720,50 / 2.620,00 |
| M2 | 13 | 13 | 855,00 / 854,00 / 853,00 | 2,68 | 311,00 | 3 | 5 / 7 | −437,00 | 103,00 / 752,00 |
| M3 | 138 | 30 | 3.678,00 / 3.530,00 / 3.498,00 | 1,78 | 790,00 | 9 | 53 / 46 | 1.478,50 | 792,00 / 2.886,00 |
| M4 | 123 | 12 | 3.728,50 / 3.587,50 / 3.562,50 | 1,94 | 604,50 | 8 | 51 / 38 | 1.777,50 | 823,50 / 2.905,00 |

Die gemeinsame Steuerung kostet V1 selbst 31 Trades (max. 2 Einstiege je Kontotag) und 509 USD gegenüber dem ungesteuerten Lauf
(3.849,50 → 3.340,50); das gilt für alle Modelle gleich.

**Mehrwert M4 − M1 (1 Tick):** +388,00 = 12 Ergänzungstrades (+388,00), keine verdrängten V1-Trades. **4 zusätzliche Gewinntage**
(+825,00), **7 zusätzliche Verlusttage** (−437,00), keine reinen Verschiebungen. Rückblickend: alle 12 Ergänzungstrades fielen auf
V1-freie Tage (11 von 153).
**M3 − M1:** +337,50 = 30 Ergänzungstrades (+536,50) − 3 verdrängte V1-Trades (199,00); 7 zusätzliche Gewinntage (+1.169,00),
14 zusätzliche Verlusttage (−980,50), 8 verschobene Tage (+149,00).

## Was Delta bringt (M4 gegen M3)

Delta halbiert die Ergänzung (30 → 12 Trades), hebt PF (1,78 → 1,94) und senkt den Drawdown (790 → 604,50), Netto +50,50. Es
verhindert aber genau die Trades, mit denen M3 die 4 Konten bis Tag 21 bestand (Tag 21: 0 statt 4; Tag 30: 8 statt 13). Bei 13 bzw.
34 Signalen ist keiner der Unterschiede belastbar.

## Replay-Beispiele

- hilfreich: 05.11. New York, OIP-D Short, +406 USD (1 MNQ, Ziel) –
  `/backtesting?view=results&l21=l21-20261207-031238&l21tab=replay&l21r=2026-11-05|NewYork`
- schädlich: 26.03. New York, OIP-D Long, −153 USD (Stop) –
  `/backtesting?view=results&l21=l21-20261207-031238&l21tab=replay&l21r=2026-03-26|NewYork`
- M3 hilfreich: Start 15.07., Ergänzung 31.07. New York +888 USD (3 MNQ) bringt M3 am 03.08. zum Bestehen –
  `/backtesting?view=results&l21=l21-20261207-031238&l21d=2026-07-15&l21m=M3`

## Das Bestehen des Nutzers in 3 Tagen

Im Projekt liegt kein Ausführungsbericht des tatsächlich bestandenen Kontos (gesucht: Imports, Artefakte, Journale, privates Repo;
gefunden nur Simulationsläufe). Für den Abgleich wird ein CSV-Export der Fills benötigt, eine Zeile je Fill:

`Zeit (ISO 8601 mit Zeitzone oder UTC), Instrument (z. B. MNQZ6), Seite (Buy/Sell), Menge, Preis, Order-ID, Fill-ID, Ordertyp (Market/Limit/Stop),
Gebühr je Fill (USD), Kontotag (Handelstag laut Lucid), optional: Stop-/Ziel-Order mit Preis und Zeit (für dokumentierte Stops)`

Kontokennungen, Login-Daten und Namen werden nicht benötigt und sollen nicht in den Export. Die Datei gehört nicht ins Repo
(lokal ablegen, z. B. außerhalb des Projektordners).

## Grenzen

- 448 Sessions, alle bereits untersucht; kein Holdout. OIP hat 13 bzw. 34 Signale – jedes Ergebnis ist eine Fallsammlung.
- Fills aus 1m-Kerzen; keine echten Ticks, kein 4RxV. DLL-Höhe 1.200 ist die vom Nutzer gewählte Einstellung (in den Artikeln ohne Betrag).
- Kontoregeln aus den offiziellen Artikeln (Stand 2026-12-07); Intraday-Prüfung der MLL ist nicht dokumentiert (Spanne der Modi gerechnet,
  hier ohne Unterschied).
