# Neue Eval-Mechanismen M1–M3 – Vorab-Register (festgelegt 13.12.2026, vor dem ersten Lauf)

Konfiguration: `config/propfirms/lucid-amt.json`. Code: `AuctionIdeas` (Application) und `OrderflowV2Service.Amt.cs`.
Nur Simulation. B/R0 bleibt unverändert im Demo-Betrieb, unabhängig vom Ergebnis.

## Bereits getestet (nicht wiederholt)
- NY-POC V1 und OIP-P (das ist B/R0)
- Strategiesuche V2: Fehlausbruch, Ausbruch mit Rücktest, Trend-Pullback
- Confluence, POI, Smart POI
- H14: Effizienz je Delta, Akzeptanz außerhalb der Value Area, Kompression, gescheiterter Gegenimpuls
- Rauschband (adaptiver Ausbruch)

Opening Range und Opening Drive stecken schon in OIP und im V2-Ausbruch, deshalb kommen sie nicht noch einmal.

## Was die Daten erlauben
- 448 Session-Tage, London 08:00–11:00 Londoner Zeit und New York 09:30–12:00 ET.
- 1m-Kerzen und 1m-Footprint (Bid/Ask je Preis, Minutensumme).
- **Kein Overnight und kein Asien.** Der Zeitraum 06:00–09:30 ET fehlt.
- Echtes „Overnight Inventory“ lässt sich deshalb nicht messen. M1 nutzt stattdessen die Londoner Session desselben Tages und ist ausdrücklich nur ein Ersatz.
- Kein Holdout: Alle Tage sind bekannte Forschungshistorie.

## Gemeinsame Regeln (wie H14)
- Entscheidung am **Schluss** der Kerze t, nur mit Kerzen ≤ t. Fill zum Open von t+1 ± Slippage (`OrderflowV2Simulator`).
- δ = Ask − Bid der Minute. Fehlt der Footprint einer benötigten Minute, gibt es kein Signal.
- Einstieg ab Kerzenindex 15 (Ausnahme M1, siehe unten). Entscheidung ≤ Close-out − 20 min. R zwischen 1 und 25 Punkten.
- Ausstieg für alle gleich: Ziel 2R, Strukturstop, Zeitausstieg nach 30 min, spätestens Close-out (`R2T30`). Stop und Ziel in derselben Kerze: Stop zuerst.
- Je Konfiguration eine Position, höchstens 3 Einstiege je Session (M1: 1).
- Gebühr laut `lucid-eval30.json`, Slippage 1 und 2 Ticks.

## M1 – London-Inventar-Korrektur (nur New York)
- **Messung:** London-VWAP LV und London-Range LR aus der Londoner Session desselben Tages (Footprint).
- **Inventar** I = (Open der ersten NY-Kerze − LV) / LR. Fehlt London oder ist LR = 0, gibt es kein Signal.
- **Warum:** Öffnet New York weit über dem Wert, den London akzeptiert hat (I ≥ +0,5), liegt das Inventar einseitig long. Läuft der Eröffnungsimpuls dann ins Leere, folgt oft eine Korrektur Richtung Wert.
- **M1a:**
  - Auslöser: I ≥ +0,5 und eine Kerze t im Index 5–30 schließt unter dem Tief der Kerzen 0–4.
  - Zusätzlich muss Σδ(t−2..t) < 0 sein → Short.
  - Stop: höchstes Hoch der Kerzen 0..t + 1 Tick. Spiegelbildlich Long bei I ≤ −0,5.
- **M1b:** wie a, ohne Delta-Bedingung.
- **M1c (Kontrolle):** derselbe Auslöser ohne Inventar- und Delta-Bedingung, also an jedem Tag.

## M2 – Rückkehr ins adaptive VWAP-Band
- **Messung:** Session-VWAP V(t) und volumengewichtete Standardabweichung σ(t), aus allen Footprint-Preisstufen seit Sessionbeginn bis t.
- **Warum:** Ein Ausflug über V + 2σ, der innerhalb von 10 Kerzen wieder ins Band zurückfällt, ist eine gescheiterte Auktion außerhalb des Werts. Danach strebt der Preis zum VWAP zurück.
- **M2a:**
  - Kerze t schließt wieder innerhalb des Bands (Close < V + 2σ), nachdem höchstens 10 Kerzen davor (mindestens eine) über V + 2σ geschlossen haben.
  - δ(t) < 0 → Short.
  - Stop: höchstes Hoch seit Beginn des Ausflugs + 1 Tick. Spiegelbildlich unten.
- **M2b:** wie a, ohne Delta-Bedingung.
- **M2c (Kontrolle, ohne Volumen):** Mitte = einfacher Mittelwert der Schlusskurse seit Sessionbeginn, Band = ± 2 × deren Standardabweichung. Sonst identisch zu b.

## M3 – POC-Wanderung
- **Messung:** sich entwickelnder Session-POC P(t). Das ist die Preisstufe mit dem meisten Volumen seit Sessionbeginn, auf einem Raster von 4 Ticks (bei Gleichstand der tiefere Preis).
- Eröffnungsrange OR = Hoch − Tief der Kerzen 0–14.
- **Wanderung bei t:** P(t) − P(t−20) ≥ 0,5 × OR, frühestens ab t = 35.
- **Warum:** Wandert der Wert selbst (nicht nur der Preis), wird das neue Niveau angenommen. Der erste gehaltene Rücklauf zum neuen POC ist ein Einstieg mit kurzem Stop.
- **M3a:**
  - Innerhalb von 15 Kerzen nach einer Wanderung nach oben: erste Kerze mit Low ≤ P(t) + 1 Tick, Close > P(t) und δ(t) ≥ 0 → Long.
  - Stop: min(Low, P(t)) − 1 Tick. Spiegelbildlich nach unten.
- **M3b:** wie a, ohne Delta-Bedingung.
- **M3c (Kontrolle, ohne Volumen):** Wanderung = Close(t) − Close(t−20) ≥ 0,5 × OR. Niveau = Mittelwert der letzten 20 Schlusskurse. Sonst identisch zu b.

## Stufe 1 (1 MNQ, Hauptvariante a)
Weiter nur, wenn alle fünf Bedingungen gelten, bei 1 **und** 2 Ticks:
1. Netto je Trade > 0.
2. Netto > Kontrolle c.
3. Netto ohne die 3 besten Tage > 0.
4. Vor dem 01.08. > 0.
5. Ab dem 01.08. > 0.

b und c werden immer berichtet, aber nicht ausgewählt.

## Stufe 2 (Konten, 3 MNQ fest wie B/R0, dieselben 165 Starts aus E60, Tage 14/30/45/60, 1 und 2 Ticks)
- Modelle: M1, M2 und M3 jeweils allein, dazu B/R0 + M1, B/R0 + M2 und B/R0 + M3.
  - Gerechnet wird immer.
  - Verwertbar ist ein Modell nur, wenn sein Mechanismus Stufe 1 bestanden hat.
- **Angenommen** wird ein Modell nur, wenn alle drei Bedingungen gelten (alle Starts und fair60, jeweils 1 und 2 Ticks):
  1. mehr 60-Tage-Pässe als B/R0
  2. nicht mehr verlorene oder blockierte Konten
  3. die Zusatzpässe kommen von ≥ 3 verschiedenen entscheidenden Tagen
- Funded wird getrennt bewertet: erste Auszahlung innerhalb von 60 Tagen nach dem Pass (wie E60).
- Sonst gilt: **B/R0 bleibt.**
- Nach dem Lauf wird keine Schwelle mehr geändert.
