# LucidFlex 50K – 21 Kalendertage: Ergänzung „Erster Pullback nach bestätigtem Eröffnungsimpuls“ (Freeze)

Festgelegt am 2026-12-07 **vor dem ersten Ergebnislauf**. Danach keine Schwellenoptimierung, keine weiteren Varianten. Nur lokale
Simulation auf den 448 bekannten Sessions (London 228 + New York 220, 231 Börsentage 2026-01-02 – 2026-11-24). Alle Daten gelten als
bereits untersuchte Forschungsdaten (kein Holdout). Keine Live-Freigabe, auch bei positivem Ergebnis.

Kurzname der Ergänzung: **OIP** (Opening-Impulse-Pullback). Varianten: **OIP-Δ** (mit Delta-Bestätigung) und **OIP-P** (Gegenprobe ohne Delta).

## 0. Abgrenzung zu bestehenden Regeln (keine Kopie unter neuem Namen)

| Regel | Level | Auslöser | Unterschied zu OIP |
|---|---|---|---|
| OR15-Fehlausbruch (`or15-preis`, docs/OR15_FRESH_DAYS_FREEZE.md) | 15-min-Range (3 × 5m) | 1m durchbricht die Range und schließt **wieder innerhalb** → Gegenrichtung | OIP handelt **mit** dem Ausbruch, nach 5m-Schluss **außerhalb** + VWAP und erstem Rücklauf; kein Fehlausbruch |
| Idee B Ausbruch-Rücktest (docs/STRATEGY_RESEARCH_V2_FREEZE.md) | Hoch/Tief der letzten 6 × 5m (rollierend) | 1m-Schluss > Level, Rücktest ≤ 10 × 1m | anderes Level (rollierend statt Eröffnungsrange), Ausbruch per **1m**-Schluss, kein VWAP, keine Bestätigungskerze, Stop am Rücktestbar, 60-min-Zeitausstieg, beliebig oft je Session |
| Idee C Trend-Pullback | EMA9 auf 5m | ≥ 2 fallende 1m-Schlüsse, Bestätigung Schluss > Vorkerzenhoch | kein Range-Level, kein VWAP, beliebig oft |
| S3 Trend Continuation (docs/SMART_ORDERFLOW_V2_RULES.md) | VWAP / HVN / Retest-Zone | Kontext 5m > VWAP + VWAP-Steigung; Bid(i) < Bid(i−1) und Delta(i) > 0; Schluss > Hoch(i−1) | S3 prüft Delta **der Bestätigungskerze allein** und Bid-Rückgang an beliebigen Zonen/Zeiten; OIP verlangt **Δ ≤ 0 im Pullback und Δ > 0 in der Folgekerze**, nur am Eröffnungsrange-Hoch/-Tief, einmal je Session, ein Signal nur im 10-Kerzen-Fenster nach dem ersten 5m-Ausbruch |

Keine bestehende Regel ist identisch; OIP wird neu implementiert (`OpeningImpulsePullback`), nutzt aber dieselben Bausteine:
Sessionplan, 1m-Kerzen, Footprint-Delta, Session-VWAP-Formel, Fill-/Gap-/Close-Out-Regeln (`OrderflowV2Simulator`, Ausstieg „V1: Ziel 2R bis Close-Out“).

## 1. Daten und Sessions

- Instrument MNQ, Tick 0,25, 2 USD/Punkt (`config/instruments`). 1m-Kerzen `artifacts/strategy-research/candles` (nicht im Repo),
  Footprint je Minute (Bid/Ask je Preis) aus `artifacts/strategy-research/footprint` (nicht im Repo).
- Sessions aus dem bestehenden Sessionplan (`TradingSessionSchedule`, `config/sessions`): London 08:00–11:00 Europe/London,
  New York 09:30–12:00 America/New_York, jeweils **lokale Börsenzeit, sommerzeitrichtig** in UTC umgerechnet (auch in den Wochen, in denen
  nur eine Region umgestellt hat). Close-Out 5 min vor Sessionende: ab dann keine Einstiege, offene Position am Schluss der Kerze, die zum
  Close-Out endet, Close ∓ Slippage.

## 2. OIP – Regeln (Long; Short spiegelbildlich)

1. **Eröffnungsrange:** die 15 1m-Kerzen mit Beginn Sessionstart + 0 … + 14 min. Range-Hoch = max High, Range-Tief = min Low. Bekannt ab
   Sessionstart + 15 min. Fehlt eine dieser 15 Kerzen → Setup für die Session gesperrt („Eröffnungsrange unvollständig“).
2. **VWAP** (bestehendes kausales Sessionmodell, wie `SmartPoiEngine`): ab Sessionbeginn kumuliert über die Footprint-Stufen
   `VWAP(i) = Σ_{k ≤ i} Σ_Preis p · (Bid_p + Ask_p) / Σ_{k ≤ i} Σ_Preis (Bid_p + Ask_p)`, bekannt am Schluss der Kerze i.
   Fehlt der Footprint einer Minute, ist VWAP ab dieser Minute für den Rest der Session **nicht verfügbar** (kein Auffüllen).
3. **Delta** einer 1m-Kerze = Ask-Volumen − Bid-Volumen aus dem Footprint dieser Minute. Fehlender Footprint = Delta **nicht verfügbar**
   (nie 0). Da VWAP ab der ersten Footprint-Lücke ebenfalls fehlt, sind Preis- und Delta-Bedingungen stets auf derselben Datenbasis
   prüfbar; die Läufe zählen die Sessions, in denen das Setup an fehlendem Footprint scheitert.
4. **Aktivierung (5m):** 5m-Kerzen ab Range-Ende im Raster Sessionstart + 15, + 20, … min (vollständig = alle 5 Minuten vorhanden).
   Long: die **erste** vollständige 5m-Kerze, deren Schluss > Range-Hoch **und** > VWAP am Schluss ihrer letzten Minute.
   Short: Schluss < Range-Tief und < VWAP. Die erste qualifizierende Richtung bindet die Session (keine Gegenrichtung danach).
   Ist eine 5m-Kerze vor der Aktivierung unvollständig → Setup gesperrt („Datenlücke vor Aktivierung“). Ist VWAP am Schluss nicht
   verfügbar → gesperrt („VWAP nicht verfügbar“). Endet die Kerze ab Close-Out → keine Aktivierung.
5. **Pullback:** höchstens die nächsten **10** 1m-Kerzen ab Schluss der Aktivierungskerze (lückenlos; fehlt eine Minute → Idee endet,
   „Datenlücke im Pullback-Fenster“). Die **erste** Kerze p mit Tief ≤ Range-Hoch ist die Berührung. Gültig nur, wenn Schluss(p) > Range-Hoch
   **und** Schluss(p) > VWAP(p). Sonst endet die Idee („erste Berührung hält nicht“). Keine Berührung in 10 Kerzen → Idee endet
   („kein Rücklauf in 10 Kerzen“). Die Aktivierungskerze selbst ist nie der Pullback (sie liegt vor dem Fenster).
   Short: Hoch(p) ≥ Range-Tief, Schluss(p) < Range-Tief und < VWAP(p).
6. **Bestätigungskerze c = p + 1** (unmittelbar folgende Minute; fehlt sie → Idee endet). Preis: Schluss(c) > Hoch(p) und Schluss(c) > VWAP(c)
   (Short: Schluss(c) < Tief(p) und < VWAP(c)). Darf außerhalb des 10-Kerzen-Fensters liegen, wenn p darin liegt.
7. **Delta (nur OIP-Δ):** Long Delta(p) ≤ 0 **und** Delta(c) > 0; Short Delta(p) ≥ 0 **und** Delta(c) < 0. Gedeutet als gescheiterter
   Gegendruck im Rücklauf (kein Absorptionsmarker). Delta nicht verfügbar → OIP-Δ gesperrt (nicht 0).
8. **OIP-P (Gegenprobe):** identisch 1–6 einschließlich derselben Bestätigungskerze und desselben frühesten Ausführungszeitpunkts; nur die
   beiden Delta-Bedingungen aus 7 entfallen. Je Session höchstens **ein** Versuch je Variante (der erste Pullback).
9. **Signal und Ausführung:** Entscheidung am Schluss von c (= `DecidedAt`), Market frühestens zum Open der nächsten 1m-Kerze ± Slippage
   (adverse). Stop = gemeinsames Extrem von p und c ∓ 1 Rohtick (Long: min(Tief p, Tief c) − 0,25). Ziel = 2R ab simuliertem Fill
   (R = |Fill − Stop|), Ausstieg sonst Close-Out. Stop nach Gap nicht auf der Verlustseite des Fills → kein Trade (Grund geloggt).
   Entscheidung ab Close-Out oder Einstiegskerze fehlt → kein Trade (Grund geloggt). Keine Punktgrenzen für R (wie V1);
   unzulässiges Risiko wird nur über das Konto-Veto (5.4) abgewiesen.
10. **Fills im Trade** (bestehende `OhlcFillRules`): Stop Market an Stop ∓ Slippage, bei Gap am Open; Ziel Limit genau am Ziel, bei günstigem
    Gap am Open. Berührt eine 1m-Kerze Stop und Ziel → **Stop zuerst** (konservativ), Fälle werden gezählt („mehrdeutig“).
    Kein 4RxV, keine erfundenen Intrabar-Ereignisse.

## 3. V1 (Referenz, unverändert)

NY POC REACTION V1 = Konfiguration `s1-ny-poc` des V2-Standardlaufs `ofv2-20261206-201634` (docs/NY_POC_REACTION_V1.md): Signale,
Stops und Ausstieg (2R bis Close-Out) unverändert. Jeder V1-Kandidat wird einzeln simuliert; die Auswahl übernimmt die Tagessteuerung.

**Altprüfung:** 1 MNQ, 0,39 USD/Seite, 1 Tick, ohne Tagessteuerung = 142 Trades / +3.880,74 USD (muss exakt reproduziert werden).
Nur Gebühr 0,50 USD/Seite: 3.880,74 − 142 × 2 × 0,11 = **+3.849,50 USD** (Erwartung).

## 4. Vier Modelle (vorab, keine weiteren)

| # | Modell | Kandidaten |
|---|---|---|
| M1 | V1 allein | V1 |
| M2 | Ergänzung allein mit Delta | OIP-Δ (London + NY) |
| M3 | V1 + Ergänzung ohne Delta | V1 + OIP-P |
| M4 | V1 + Ergänzung mit Delta | V1 + OIP-Δ |

Hauptvergleich: **M4 gegen M1** bei gleicher Steuerung. Delta-Effekt: **M4 gegen M3**.

### Gemeinsame Tagessteuerung (alle Modelle identisch, `LtDayControl`)

Prüfung vor jedem Einstieg in fester Reihenfolge; Kandidaten eines Tages zeitlich sortiert nach `DecidedAt`, bei Gleichstand **V1 zuerst**:

1. Konto bereits bestanden / verloren / Tagessperre (DLL) → kein Einstieg (bestehende Engine).
2. **Eine offene Position insgesamt:** Entscheidung vor dem Ausstieg der offenen Position → „Position offen“ (Signal verfällt, wird
   geloggt, nie nachgeholt oder umsortiert).
3. **Höchstens 2 ausgeführte Einstiege je Kontotag** (London + NY zusammen).
4. **D9** (docs/DAILY_TRADE_MANAGEMENT_RULES.md, unverändert): Tagesnetto ≤ −2 × R_Tag × Kontrakte → Schluss für den Tag.
   R_Tag = Median des geplanten Risikos (1 MNQ, |Signalkurs − Stop| × 2 + Kostenpuffer) der letzten 50 Signale **dieser Konfiguration**
   vor dem Tag (M1: V1-Signale, M2: OIP-Δ, M3/M4: V1 ∪ Ergänzung); < 10 frühere Signale → D9 an diesem Tag inaktiv.
5. **Ergänzung nur ohne V1:** ein OIP-Kandidat ist nur zulässig, wenn an diesem Kontotag noch **kein V1-Einstieg ausgeführt** wurde und kein
   V1-Signal zum selben Zeitpunkt ansteht (Gleichstand → V1 zuerst). Die Entscheidung nutzt nur den Stand bis zum Entscheidungszeitpunkt
   – nie das Wissen, dass V1 später am Tag kein Signal hat. Spätere V1-Signale während einer offenen OIP-Position werden als „Position
   offen“ geloggt.
6. **Konto-Veto (nur Kontosimulation):** abgelehnt, wenn das zum Entscheidungszeitpunkt berechenbare Risiko
   `Kontrakte × (|Signalkurs − Stop| × 2 + 2 × Gebühr + 2 × Slippage × 0,5)` ≥ verbleibender Abstand
   `Kontostand − max(DLL-Grenze, MLL)`. Signalkurs = Schluss der Signalkerze. Der Fill (nächstes Open) ist erst bei Ausführung bekannt;
   übersteigt das Risiko ab dem echten Fill den Abstand, wird das als **Gap-Überschreitung** gezählt (der Trade läuft, keine
   rückwirkende Auswahl).
7. Keine Größenerhöhung nach Verlusten, kein Nachkaufen, kein Zeitdruckmodus, keine Consistency-Bremse (C0).

## 5. Konto (LucidFlex 50K, `config/propfirms/lucidflex-50k.json`, offizielle Artikel 11508978, 12945805, 16226050, 12945815, 12945796)

- 50.000 Start, Ziel 3.000, Consistency 40 % (nur Evaluation): erforderlich = max(3.000, bester Gewinntag / 0,40); mindestens 3 Handelstage.
- DLL 1.200 aktiviert (Soft Breach: Rest des Tages gesperrt, **kein** Kontoverlust) – nicht zu verwechseln mit 40 % × 3.000.
- MLL 2.000 EOD-Trailing (höchster Tagesschluss), Initial Trail 52.100, danach fest 50.100. EOD-Trailing und Intraday-Prüfung getrennt:
  die MLL-Höhe wird nur am Tagesende nachgezogen, verletzt wird sie intraday.
- Offener Verlust: Hauptmodus **„offen (sicher)“** (Kerzen vollständig in der Position, bei Stop der realisierte Ausstieg). Spanne der nicht
  dokumentierten Intrabar-Fälle: „nur realisiert“ (günstigste) bis „offen (höchstens)“ (Extrem der Ausstiegskerze).
- Funded: neues Konto ab dem nächsten Handelstag; Auszahlung frühestens nach 5 Tagen ≥ 150 USD, min. 500, 50 % des Gewinns bis 2.000,
  Split 90/10 (bestehende Engine, Politik P0). „Auszahlung möglich“ = erster Tag mit erfüllter Auszahlungsbedingung.
- Größen: fest **3 MNQ** (Hauptlauf) und **1 MNQ** (Kontrolllauf), beide Seiten gleich. Keine Größensuche.
- Kosten: MNQ **0,50 USD je Seite und Kontrakt** (offiziell, `config/propfirms/lucidflex-21d.json`); Slippage 1 Tick je Fill (Haupt),
  Stress 2 und 3 Ticks.

## 6. Startfenster (vor der Simulation festgelegt, für alle Modelle identisch)

- Mögliche Starts: jeder der 231 Börsentage mit Daten. Tag 1 = Starttag (zählt auch ohne Signal). Tag H endet am Ende von
  Start + (H − 1) Kalendertagen (Tag 21 = Start + 20). Wochenenden zählen als Zeit.
- **Vollständig beobachtbar** für Horizont H: Start + (H − 1) ≤ letzter Datentag **und** im Fenster keine **Datenlücke**.
  Datenlücke = Session fehlt an einem Tag, an dem der Markt regulär handelte: New York 2026-02-20, 2026-03-19, 2026-11-19, -20, -23, -24.
  Kein Datenlücke (Feiertag, Session nicht aufgezeichnet): Karfreitag 04-03 und 05-25 (beide Sessions), NY an US-Feiertagen 01-19, 02-16,
  06-19, 07-03, 09-07, London an UK-Bankfeiertagen 04-06, 05-04, 08-31. Diese Tage zählen als Zeit ohne Handel der fehlenden Session.
- Die Startliste hängt **nicht vom Ergebnis** ab. (Der frühere Unterschied 222/223 entstand, weil ein früh entschiedenes Konto auch bei
  zu kurzem Datenrest als beobachtbar zählte – das ist hier ausgeschlossen.)
- Horizonte 3, 7, 14, 21, 30 Kalendertage; je Horizont eine eigene feste Startliste. Für den Vergleich Tag 21 ↔ Tag 30 zusätzlich dieselben
  30-Tage-Starts. Keine freien Neustarts: jedes Konto läuft vom Start bis zum Stichtag (bzw. bis bestanden/verloren).
- Ergebnis je Start und Horizont: Evaluation bestanden / verloren / offen am Stichtag; Funded (falls bestanden) verloren / offen;
  Auszahlung möglich bis zum Stichtag.
- Überlappende Fenster sind nicht unabhängig; Anteile sind keine Zukunftswahrscheinlichkeiten. Zusätzlich nicht überlappende
  21-Tage-Fenster ab dem ersten beobachtbaren Start (jeweils nächster Start ≥ vorheriger Stichtag + 1).

## 7. Messung

- Je Modell × Größe × Slippage: bestanden / verloren / offen als n/N, getrennt Evaluation und Funded; Auszahlung möglich n/N.
- Übergänge je Start (M4 gegen M1; M3 gegen M1; M4 gegen M3): neu bestanden, Bestehen verpasst, neu verloren, Verlust verhindert,
  unverändert; dazu die Zahl verschiedener Handelstage, die hinter den Übergängen stehen (Tage, an denen sich die Trades unterscheiden).
- Fortlaufende Strategie (gleiche Tagessteuerung, ohne Kontoregeln, 1 MNQ): Netto, PF, Max. Drawdown (geschlossene Trades), längste
  Verlustserie, aktive Tage, Gewinntage, Tage ohne Signal, Monate, London/NY, Netto ohne die 5 besten Tage, Kostenstress 1/2/3 Ticks.
- Mehrwert der Ergänzung (M4 − M1): Netto der Ergänzungstrades minus Netto der verpassten/verdrängten V1-Trades; Tage getrennt nach
  zusätzlichem Gewinntag, zusätzlichem Verlusttag, reiner Verschiebung. V1-freie Tage nur rückblickend beschreiben.

## 8. Vorab festgelegte Entscheidung

„**Weiter untersuchen**“ nur wenn **alle** gelten (3 MNQ, 1 Tick, Modus „offen (sicher)“, feste 21-Tage-Starts, Netto/Drawdown der
fortlaufenden Strategie bei 1 MNQ):

1. M4 hat **mehr** bestandene 21-Tage-Starts als M1;
2. M4 hat **nicht mehr** verlorene Evaluationskonten (bis Tag 21) als M1;
3. zusätzliches Gesamtnetto M4 − M1 > 0 bei **1 und 2 Ticks**;
4. Max. Drawdown M4 ≤ M1 (1 Tick).

Sonst „**Ziel verfehlt**“ mit konkreter Ursache. Auch bei Erfolg keine Live-Freigabe, keine weiteren Varianten.

## 9. Bestehen des Nutzers (3 Tage)

Im Projekt liegt kein Ausführungsbericht (Fills) des tatsächlich bestandenen Kontos. Der Abgleich entfällt; benötigtes CSV-Format siehe
docs/LUCID_21D_RESULTS.md.
