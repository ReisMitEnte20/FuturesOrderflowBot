# Tagesmanagement & Selective Trader V1 – Regeln (festgelegt vor dem ersten Lauf, 2026-12-07)

Dieses Dokument wurde vor dem ersten Lauf geschrieben und wird danach nicht mehr verändert. Ergebnisse stehen in [DAILY_TRADE_MANAGEMENT_RESULTS.md](DAILY_TRADE_MANAGEMENT_RESULTS.md).

**Rahmen**

- **Benchmark:** NY POC Reaction V1 bleibt unverändert. Signale, Stops, Ziele und Fills sind identisch mit [SMART_ORDERFLOW_V2_RULES.md](SMART_ORDERFLOW_V2_RULES.md), Lauf `ofv2-20261206-201634`.
- **Was getestet wird:** Nur die Entscheidung, ob ein neuer Einstieg angenommen wird. Signale, Ausstiege und Fills bleiben unverändert.
- **Daten:** alle 448 Sessions (02.01.–24.11.2026, London + New York), 1 MNQ.
  - Gebühren aus `config/` (Beispielprofil), 1 Tick Slippage je Fill, max. 1 offene Position.
  - Bekannte Forschungshistorie, **kein Holdout**.
- **Ausgeschlossen:** Live-Orders, Broker, Paper-Start, neue Daten.

## 1 Begriffe (Zählweise, Phase 1)

Gezählt wird je Stufe; die Stufen sind nicht addierbar.

| Stufe | Definition |
|---|---|
| Erkannte Preiszone | Zone der Smart-POI-Engine (alle Prioritäten, je Session gezählt) + die 6 Vorsession-Level von S1 |
| Berührung | Zonenereignis „Berührung“. Bei S1-Leveln: erste 1m-Kerze einer Berührungsepisode, d. h. die Kerze berührt das Level, die vorige nicht. |
| Setup-Kandidat | S1: jede Reaktion des V1-Detektors, egal mit welchem Status. S2–S4: jede Kerze, an der die Setup-Regel einer Richtung erfüllt ist, vor Episoden-Deduplizierung. |
| Bestätigtes Signal | S1: Status „bestätigt“. S2–S4: ein Signal je Strategie/Variante/Zone/Episode, nur eine Richtung. |
| Ausgeführter Trade | Trade in der sequenziellen Simulation einer Konfiguration (max. 1 Position) |
| Blockierter Trade | Signal ohne Trade, mit Grund: Position offen, R-Grenzen, Close-Out, Gegenzone < 1R, Tagesmanagement |
| Forschungsvariante | Einzelne der 22 Konfigurationen. Sie sind Alternativen und überlappen; ihre Trades dürfen **nicht** addiert werden. |
| Gemeinsames Portfolio | Konfiguration `portfolio` (S1 NY POC + S2 voll + S3 alle + S4 voll, Priorität, max. 1 Position) |

**Kennzahlen je Konfiguration:**

- Trades je Handelstag, je London-Session und je New-York-Session.
- Median und Maximum der Trades pro Tag.
- Verteilung der Handelstage auf 0 / 1 / 2 / 3–5 / > 5 Trades.

Gezählt werden alle Handelstage mit mindestens einer Session im Datensatz, auch Tage ohne Trade.

## 2 Reihenfolge (Phase 2, beschreibend)

- **Trade-Nummer:**
  - „Tag“ zählt die Trades je Kalendertag über London und NY gemeinsam.
  - „London“ bzw. „New York“ zählt die Trades je Session.
  - Gruppen: 1, 2, 3, 4, 5, ≥ 6.
- **Je Gruppe:** Anzahl, Trefferquote, Netto, Erwartung, PF, Ø geplantes Risiko (|Einstieg − Stop| × Punktwert × Kontrakte), Ø R (Netto / Risiko), Gebühren.
- **Bedingungen** (Zustand vor dem Einstieg, nur abgeschlossene Trades desselben Tages):
  - nach 1 Gewinner, nach ≥ 2 Gewinnern in Folge;
  - nach 1 Verlust, nach ≥ 2 Verlusten in Folge;
  - Tagesergebnis > 0 bzw. < 0;
  - der vorherige Trade erzielte einen neuen realisierten Tageshöchststand;
  - Tagesergebnis unter einem zuvor erreichten positiven Tageshoch („nach Rückgabe“).

Gewinner heißt Netto > 0.

## 3 DailyTradeManagementEngine (Phase 3)

Die Engine ist strategieübergreifend. Sie entscheidet **vor jedem neuen Einstieg** und sieht nur realisierte Ergebnisse (Netto nach Kosten) bereits abgeschlossener Trades.

- **Zustand:** realisiertes Tagesnetto, Summe der Gewinne und Verluste, Trades (Tag/Session), Gewinner, Verlierer, Gewinn- und Verlustserie, Tageshoch, Rückgabe (Tageshoch − Tagesnetto), aktuelles Risiko, Session, Tages-R, verbleibendes Budget.
- **Handelstag** = Kalendertag des Session-Fensters (London 08:00–11:00 Europe/London und New York 09:30–12:00 America/New_York am selben Datum).
  - Ein Tagesstopp gilt bis zum nächsten Handelstag. Beim Wechsel London → New York wird nichts zurückgesetzt, nur der Session-Tradezähler.
- **Entscheidungen** (immer mit Begründungstext):
  - `ALLOW`.
  - `WAIT`: Position offen (max. 1 Position).
  - `REDUCED_RISK`: in der Engine vorhanden, in keiner getesteten Variante benutzt, da keine Risikoerhöhung oder -änderung getestet wird.
  - `STOP_SESSION`: nur D3.
  - `STOP_DAY`.
- **Offene Position:** Sie wird unverändert nach ihren Exit-Regeln zu Ende geführt. Die Engine wirkt nur auf neue Einstiege.
- **Prüfzeitpunkt:** Die Stoppbedingungen werden nach jedem abgeschlossenen Trade und vor jedem Einstieg geprüft. Ein ausgelöster Tagesstopp ist für den Rest des Tages endgültig.

### Tages-R (eindeutig, vor dem Handelstag festgelegt)

`R_Tag(Konfiguration, Tag)` = Median des geplanten Risikos in USD für 1 MNQ der **letzten 50 Signale dieser Konfiguration vor dem Handelstag**.

- Geplantes Risiko = |Signalkurs − Stop| × Punktwert + Kostenpuffer (2 × Gebühr + 2 × Slippage).
- Der Wert ist zu Tagesbeginn fest und ändert sich innerhalb des Tages nicht.
- Stopdistanzen einzelner Trades werden **nicht** zu R-Summen addiert. Tages-Netto in R = Tages-Netto (USD) / R_Tag.
- Mit weniger als 10 früheren Signalen ist R_Tag nicht bestimmbar. Die R-Regeln (D5, D6, D7, D9, D10 und die R-Teile von ST1) sind an diesem Tag dann inaktiv; das wird als Grund ausgewiesen. Zählregeln bleiben aktiv.
- Verbleibendes Budget = 2 × R_Tag + Tagesnetto. Es gilt nur für Varianten mit Verlustgrenze und wird sonst als „–“ angezeigt.

## 4 Tagesregeln (Phase 4), je einzeln gegen D0

| Regel | Entscheidung |
|---|---|
| D0 | keine zusätzliche Begrenzung (= unveränderte Strategie) |
| D1 | ≥ 2 Trades am Tag → STOP_DAY |
| D2 | ≥ 3 Trades am Tag → STOP_DAY |
| D3 | ≥ 2 Trades in der Session → STOP_SESSION (New York startet mit 0 Session-Trades, Tageszustand bleibt) |
| D4 | 2 Gewinner in Folge → STOP_DAY |
| D5 | ≥ 2 Trades **und** Tagesnetto ≥ +2R → STOP_DAY |
| D6 | Tagesnetto ≥ +2R → STOP_DAY |
| D7 | Tagesnetto ≥ +3R → STOP_DAY |
| D8 | 2 Verluste in Folge → STOP_DAY |
| D9 | Tagesnetto ≤ −2R → STOP_DAY |
| D10 | Tageshoch ≥ +2R und Tageshoch − Tagesnetto ≥ 1R → STOP_DAY |
| ST1 | SELECTIVE TRADER V1 = D2 ∪ D4 ∪ D8 ∪ D5 ∪ D9 (siehe 8) |

**Konfigurationen** (vorab, aus dem V2-Lauf): `s1-ny-poc` (V1), `portfolio`, `router`, `s2-voll`, `s3-any`, `s3-retest`, `s4-voll`.

Damit ergeben sich 7 × 11 = 77 Vergleiche gegen D0.

**Je Regel ausgewiesen** (Vergleich der Trade-Mengen D0 vs. Dx über die Einstiegs-ID):

- Verhinderte Verluste: Summe der Nettoverluste von D0-Trades, die in Dx fehlen.
- Verpasste Gewinner: Summe der Nettogewinne von D0-Trades, die in Dx fehlen.
- Eingesparte Gebühren: Gebühren der fehlenden Trades minus Gebühren zusätzlich entstandener Trades.
- Zusätzlich gehaltener Tagesgewinn: Summe über Tage von max(0, Tagesnetto_Dx − Tagesnetto_D0).
- Δ Netto, Δ maximaler Drawdown (geschlossene Trades), Δ Trades.
- Betroffene Tage (Trade-Menge verschieden) und Tage mit ausgelöster Regel.
- Tage mit ≥ 2 bzw. ≥ 3 Trades in D0. Ist diese Zahl klein, wird ausdrücklich gesagt, dass die Regel kaum greift.
- Statistik:
  - gepaarter Tages-Bootstrap (5 000 Ziehungen) für Δ Netto, mit 95-%-Intervall und einseitigem p (Δ > 0);
  - Holm über die 77 Vergleiche;
  - Bonferroni über die Gesamthistorie (1 965 frühere Zellen + 77).

**Vorab festgelegte Bewertung:** Eine Regel „verbessert“ nur, wenn alle drei Bedingungen gelten:

1. Δ Netto > 0 und Holm-p < 0,05.
2. Δ maximaler Drawdown ≤ 0.
3. Δ Netto in ≥ 2 von 3 Zeitdritteln > 0.

„Reduziert den Drawdown“ heißt Δ maximaler Drawdown < 0 **und** Δ Netto ≥ −10 % des D0-Nettos.

## 5 Giveback (Phase 5, rückblickend, keine Handelsregel)

Je Tag, D0, realisierte Tageskurve in Ausstiegsreihenfolge, Start bei 0:

- Tageshoch = max(0, Höchststand der kumulierten Summe).
- Rückgabe = Tageshoch − Endstand (nur wenn Tageshoch > 0).
- Rückgabeanteil = Rückgabe / Tageshoch.
- „ab Trade“ = erster Trade nach dem Tageshoch.

Weitere Auswertungen:

- **London vs. NY:**
  - „vernichtet“ heißt London > 0 und Tag ≤ 0.
  - „teilweise abgegeben“ heißt London > 0, NY < 0, Tag > 0.
  - „gerettet“ heißt London < 0 und Tag > 0.
  - Dazu „NY verbessert“ und „NY verschlechtert“.
- **Rückblickend bester Schlusspunkt je Tag:** Nach welchem Trade wäre der Endstand am höchsten gewesen? Das wird nur als Rückschau berichtet und nicht als Regel verwendet.

## 6 Was steckt in „Unklarer Markt“? und Market Regime V2 (Phase 6)

### Zerlegung von „Unklarer Markt“

Grundlage sind die Eingangsgrößen des unveränderten MarketRegimeEngine V1 je Minute. Es gilt die erste zutreffende Kategorie:

1. **fehlende Daten:** noch keine geschlossene 5m-Kerze, oder VWAP-Steigung oder -Abstand nicht berechenbar.
2. **unzureichende Vorgeschichte:** weniger als 4 geschlossene 5m-Kerzen in der Session (die ersten ca. 20 Minuten).
3. **widersprüchliche Indikatoren:** (Bull ≥ 4 und Bär ≥ 1), (Bär ≥ 4 und Bull ≥ 1) oder (Bull ≥ 2 und Bär ≥ 2).
4. **Übergang zwischen Marktphasen:** In den 15 Minuten davor war das V1-Regime nicht „unklar“.
5. **Volatilitätskompression:** relVol ≤ 0,6.
6. **geringe Trendstärke:** Bull = 3 und Bär = 0, oder Bär = 3 und Bull = 0.
7. **unruhige Seitwärtsbewegung:** Range = 3, oder Range ≥ 4 bei Bull bzw. Bär > 2.
8. **fehlende Klassifikationsregel:** alles Übrige.

### Market Regime V2

Grundlage sind dieselben, zur Marktzeit bekannten Größen aus geschlossenen 5m-Kerzen. Es gilt die erste zutreffende Regel; jeder Zustand trägt seinen Begründungstext.

| Zustand | Regel |
|---|---|
| Insufficient Data | < 4 geschlossene 5m-Kerzen oder VWAP-Steigung/-Abstand fehlt |
| Expansion | relVol ≥ 1,5 und (\|Abstand\| ≥ 0,75 oder \|Steigung\| ≥ 0,15) |
| Strong Uptrend | Bull ≥ 4 und Bär = 0 |
| Strong Downtrend | Bär ≥ 4 und Bull = 0 |
| Reversal Transition | Struktur = +1 und Steigung ≤ −0,15, oder Struktur = −1 und Steigung ≥ +0,15 |
| Weak Uptrend | (Bull = 3 und Bär = 0) oder (Bull ≥ 4 und Bär = 1) |
| Weak Downtrend | (Bär = 3 und Bull = 0) oder (Bär ≥ 4 und Bull = 1) |
| Compression | relVol ≤ 0,6 und \|Steigung\| < 0,10 |
| Balanced Market | Range ≥ 4 und Bull ≤ 2 und Bär ≤ 2 |
| Rotation | Struktur = 0 und Bull ≥ 1 und Bär ≥ 1 |
| Unclassified | keine Regel zutreffend (bleibt bewusst bestehen) |

Ausgewertet wird **nur beschreibend**, ohne Filter: Minutenanteile und V1-Trades je Zustand (unverändertes V1).

## 7 Setup-Qualität (Phase 7) – kein neuer Score

Je Signal (unabhängige Simulation, Primärausstieg) werden die folgenden Merkmale mit vorab festen Gruppen geprüft. Ausgewertet werden die Strategien `s1-ny-poc`, `s2-voll`, `s3-any` und `s4-voll`.

| Merkmal | Gruppen „hoch“ vs. „niedrig“ |
|---|---|
| POI-Qualität | ≥ 3 unabhängige Quellen vs. ≤ 2 |
| POI-Herkunft | Priorität P1 vs. P2/P3 |
| Marktstruktur | Struktur in Signalrichtung vs. nicht |
| Heavy Absorption | ja vs. nein (n. a. ausgeschlossen) |
| Delta-Divergenz | ja vs. nein |
| CVD-Divergenz | ja vs. nein |
| relative Volatilität | relVol ≥ 1,0 vs. < 1,0 |
| relativer Volumenanstieg | relVolumen ≥ 1,0 vs. < 1,0 |
| Momentum | Momentum-Shift ja vs. nein |
| Abstand zum nächsten Hindernis | Gegenzone ≥ 2R entfernt vs. < 2R oder keine |
| Chance-Risiko | Gegenzone / Risiko ≥ 1,5 vs. < 1,5 |
| Zustand der Session | erste 60 min vs. später |
| frühere Reaktionen an der Zone | ≥ 1 frühere Reaktion vs. keine |
| Entfernung vom VWAP | \|Abstand\| ≤ 1 ATR vs. > 1 ATR |
| verbleibende Sessionzeit | ≥ 60 min bis Close-Out vs. < 60 min |
| bisheriges Tagesergebnis | Tagesnetto vor dem Einstieg > 0 vs. ≤ 0 (nur ausgeführte D0-Trades) |

**Stabil** heißt alle drei Bedingungen:

- Das Vorzeichen der Erwartungsdifferenz ist gleich in allen 3 Zeitdritteln **und** in London und New York (wenn je ≥ 10 Signale).
- Je Gruppe ≥ 30 Signale.
- Holm-korrigiertes p < 0,05 (Permutation, zweiseitig, 2 000 Ziehungen) über alle 64 Tests.

Ist kein Merkmal stabil, gibt es **keine** Qualitätsstufe, und das Dashboard zeigt keine A+-Bewertung an.

## 8 SELECTIVE TRADER V1 (Phase 8, ein festes Profil)

- Max. 3 Trades pro Tag.
- Max. 1 offene Position.
- Nach 2 Gewinnern in Folge Schluss.
- Nach 2 Verlusten in Folge Schluss.
- Nach ≥ 2 Trades und Tagesnetto ≥ +2R keine weiteren Einstiege.
- Tagesverlustgrenze −2R.
- Kein Zurücksetzen zwischen London und New York.
- Keine Risikoerhöhung, kein Nachkaufen, kein erzwungener Einstieg.

Verglichen wird mit dem vollständig unveränderten V1 und mit dem Portfolio ohne Regimefilter. Es gibt keine nachträgliche Anpassung.

## 9 Dashboard-Status (Tagesmanagement-Panel)

Die Farbe ergibt sich aus dem Zustand zur Replay-Uhr:

| Farbe | Status | Bedeutung |
|---|---|---|
| GRÜN | Handelsbereit | Engine würde ALLOW geben, Signal liegt an |
| BLAU | Warte auf Setup | kein Signal, kein Stopp |
| GELB | Handelspause | Position offen (WAIT) oder Session-Stopp (D3) |
| GOLD | Tagesziel erreicht | Gewinn- oder Gewinnserien-Stopp |
| ROT | Tagesverlustlimit erreicht | Verlust- oder Verlustserien-Stopp |
| GRAU | Session beendet | Close-Out bzw. Sessionende, oder Tagesstopp nach Tradezahl |
