# Smart Orderflow V2 – Adaptive POI Trader: Regeln (vor dem ersten Lauf festgelegt)

Festgeschrieben am 2026-12-06 auf `feature/smart-orderflow-v2`, **bevor** ein V2-Backtest lief. Alle Parameter unten sind fest.
Nach dem Lauf wird nichts nachjustiert; Sensitivitätsläufe dienen nur der Beschreibung, nie der Auswahl.
Nur Simulation – keine Orders, keine Broker-Anbindung, kein Paper-Start.

## 1. Ziel und Grenzen

Der Bot trifft fünf getrennte Entscheidungen: **Regime → Zone → Reaktion → bestätigter Einstieg → Risiko**.
NY POC REACTION V1 bleibt unverändert als Vergleich (Bestand: 142 Trades, +3 880,74 USD, PF 1,87, Max-DD 476, Ø 13,6 min).

- Die 448 Sessions (London 228, NY 220, 02.01.–24.11.2026) sind **bekannt** – kein Holdout. Frühere Suchen auf denselben Daten:
  POI-Momentum-Quelllauf 1 628 Zellen (≥ 30 Trades), Smart POI 260, Scalper 35, Fehlausbruch-Orderflow 20 → **≥ 1 943** frühere Zellen.
- Daten: 1m-Kerzen + 1m-Footprint (Bid/Ask je Preis). 5m nur aus geschlossenen 1m-Kerzen gebildet. Keine echten Ticks für die 448
  Sessions → **keine 4RxV-Auswertung** (wird als „nicht verfügbar“ geführt, nie simuliert).
- Gebühren, Tick, Punktwert aus `config/` (Profil MNQ), Slippage 1 Tick je Fill (Stress 2/3 Ticks + Pauschale).
- Unverfügbar ≠ negativ: Fehlt ein benötigter Wert, gibt es kein Signal und der Grund wird gezählt; als Merkmal heißt es „n. a.“.

## 2. MarketRegimeEngine (je 1m-Kerze, nur geschlossene 5m-Kerzen)

5m-Kerzen = vollständige 5er-Gruppen von 1m-Kerzen (UTC-Raster). Das Regime an der 1m-Kerze i nutzt nur 5m-Kerzen mit Schluss ≤ Schluss(i).
Weniger als 4 geschlossene 5m-Kerzen → **Unklarer Markt**.

| Größe | Definition |
|---|---|
| ATR5 | Mittel der True Range der letzten ≤ 14 geschlossenen 5m-Kerzen |
| Struktur | letzte ≤ 6 5m-Kerzen, ältere/neuere Hälfte: **bull** wenn max(High) und min(Low) der neueren Hälfte beide höher; **bear** wenn beide tiefer; sonst neutral |
| VWAP-Steigung | (VWAP am letzten 5m-Schluss − VWAP 3 5m-Kerzen davor) / ATR5 |
| VWAP-Abstand | (Schluss 5m − VWAP) / ATR5 |
| POC-Verschiebung | Developing POC am letzten 5m-Schluss vs. 3 5m-Kerzen davor: ≥ +1 Rasterzeile = hoch, ≤ −1 = tief, sonst flach |
| Opening Range | erste 3 5m-Kerzen der Session (15 min) |
| relVol | Summe TR der letzten 3 5m-Kerzen / Median derselben Zeitfenster (gleicher 5m-Index) der ≤ 20 vorherigen Sessions desselben Fensters |
| relVolumen | dasselbe mit Volumen. Unter 5 Vorsessions → nicht verfügbar (zählt nicht als „nein“) |

Klassifikation (Reihenfolge fest):
1. **Volatilitätsausbruch**: relVol ≥ 1,8 **und** relVolumen ≥ 1,5.
2. **Trend**: Bull-Punkte = {Struktur bull, Steigung ≥ 0,15, Abstand ≥ 0,3, POC hoch, Schluss 5m > OR-Hoch}; Bear spiegelbildlich.
   Bullischer Trend bei ≥ 4 Bull-Punkten und 0 Bear-Punkten (Bär analog).
3. **Seitwärtsmarkt**: Range-Punkte = {Struktur neutral, |Steigung| < 0,10, |Abstand| < 0,75, Schluss 5m innerhalb OR, POC flach};
   ≥ 4 Range-Punkte und beide Trend-Punktzahlen ≤ 2.
4. sonst **Unklarer Markt**.

Das Regime ändert sich nur an 5m-Schlüssen; es wird nie rückwirkend neu klassifiziert (Präfix-Invarianz per Test geprüft).

## 3. SmartPoiEngine V2 (Zonen)

Basis ist die bestehende Smart-POI-Engine (docs/SMART_POI_RULES.md, Zonen + Ereignisse, kausal). Der alte POI-Score wird **nicht** als
Filter verwendet. Zustand einer Zone an Kerze i: erstellt vor i, nicht vor i invalidiert, Grenzen aus Mitgliedern mit Bekanntwerden < i;
Berührungen, Reaktionen und Durchbrüche aus Ereignissen < i.

Prioritäten (Zone = beste Klasse ihrer Mitglieder bzw. überlappender dynamischer Levels an i):
- **P1**: Vor-NY POC/VAH/VAL, Vor-London POC/VAH/VAL, Developing VAL/VAH.
- **P2**: HVN, LVN (Vor-Sessions, Composite), Session-VWAP, VWAP ±1/2σ, OR-Hoch/-Tief, Vor-Session-Hoch/-Tief.
- **P3**: bestätigte Swings, Equal Highs/Lows, frühere Absorptionszonen (HA, Volumen ohne Fortschritt, Delta-Reaktion),
  Ausbruch-Retest-Zonen (Zone mit ≥ 1 Durchbruch), Sweep/Failed Auction, Composite-POC/Nodes, Shelves, AVWAP.

**Unabhängige Konfluenz** = Anzahl unterschiedlicher **Quellen**, nicht Anzahl Mitglieder. Quellen: `vor-ny` (POC/VAH/VAL/LVN/Shelf/Hoch/Tief
derselben Session = 1 Quelle), `vor-london`, `composite`, `session-volumen` (Developing POC/VAH/VAL + HVN), `vwap` (VWAP, σ-Bänder, AVWAP),
`struktur` (Swings, Equal, Sweep, Failed Auction), `opening-range`, `orderflow` (HA, Delta-Reaktion, Volumen ohne Fortschritt).
Je Trade protokolliert: Zone, Erstellung, erste Verfügbarkeit, Preisbereich, frühere Kontakte, frühere Reaktionen, Durchbrüche,
Invalidierung, Abstand zur nächsten Gegenzone, Regime. Priorität und Quellenzahl werden nur **beschrieben** (keine Filter).

## 4. Orderflow-Merkmale

Je Einstieg: Heavy Absorption, HVN in der Zone, Bid×Ask-Footprint (Stacked Imbalance), Delta, Delta-Divergenz, CVD-Divergenz,
Delta-Flip, Volumenspitze, Exhaustion, aggressive Orders ohne Fortschritt, Momentum-Shift – jeweils mit Wert, Richtung, Herkunft,
Verfügbarkeit, erstem bekannten Zeitpunkt (= Schluss der Kerze) und Status `ja` / `nein` / `n. a.`. Formeln identisch mit den
Bestätigungen B1–B9 der Smart-POI-Regeln. Heavy Absorption und HVN brauchen das private Modul (Lizenztrennung) – ohne Modul `n. a.`.
Keine simulierten Ticks, kein erfundener Orderflow.

## 5. Strategien (Signal am 1m-Schluss, Fill zum Open der nächsten Kerze ± Slippage)

Gemeinsam für S2–S4: R = |Fill − Stop|; R < 1 Punkt oder R > 25 Punkte → kein Trade. Je (Strategie, Zone, Episode) höchstens ein Signal.
Long und Short derselben Strategie an derselben Kerze → kein Signal. Mehrere Zonen → die dem Schluss nächste (dann Zonen-ID).

**S1 NY POC Reaction** – V1 unverändert (PoiReactionDetector, Setup A/B, Initialstop, Ziel 2R, Close-Out). Dieselbe Logik zusätzlich
getrennt an Vor-NY VAH, Vor-NY VAL, Vor-London POC, VAH, VAL (jeweils Session des vorherigen Wochentags, wie V1). Einstieg, Stop und
Ausstieg unverändert (keine R-Grenzen, wie V1).

**S2 Absorption Trap Reversal** (Long; Short spiegelbildlich)
1. Bekannte Zone Z und ein bestätigtes Swing-Tief s (Bestätigung ≤ i−1, Swingkerze ≥ i−30) innerhalb Z ± max(2 Ticks, 0,25·ATRz).
2. Bruch: min(Tief(i−1), Tief(i)) < s − 1 Tick.
3. HA: Bid-Marker (Heavy Absorption „Sell“) an i oder i−1 mit Preis unter dem Kerzenkörper der Markerkerze.
4. Delta-Divergenz (B2) an i oder i−1.
5. Reclaim: Schluss(i) > max(Z.Low, s).
Stop = min(Tief(i−1), Tief(i)) − 1 Tick. Ausstieg OPP. Varianten: **voll** (1–5), **nur HA** (ohne 4), **nur Divergenz** (ohne 3).

**S3 Trend Continuation** (Long; Short spiegelbildlich)
1. Kontext: letzter geschlossener 5m-Schluss > VWAP und VWAP-Steigung (3 5m) > 0.
2. Pullback: Level innerhalb der letzten 3 Kerzen berührt, von oben kommend (Vorschluss vor der Berührungsfolge > Level).
   Level: **vwap** (Session-VWAP ± 2 Ticks), **hvn** (Zone mit HVN-Mitglied), **retest** (Zone mit ≥ 1 Durchbruch, Preis jetzt darüber), **any** = eins davon.
3. Druck lässt nach: Bid(i) < Bid(i−1) und Delta(i) > 0.
4. Momentum: Schluss(i) > Hoch(i−1).
Stop = min Tief der letzten 3 Kerzen − 1 Tick. Ausstieg 2R. Nur in Trendrichtung (Kontext 1).

**S4 Breakout Acceptance** (Long; Short spiegelbildlich)
1. Ausbruchskerze j ∈ [i−5, i−1]: Schluss(j) ≥ Z.High + 1 Tick, Vorschluss ≤ Z.High; Zone vor j bekannt (Grenzen wie vor j).
2. Volumen(j) ≥ 1,5 × Mittel20(j). 3. Delta(j) > 0.
4. Retest an i: Tief(i) ≤ Z.High + 1 Tick, Schluss(i) > Z.High; kein Schluss unter Z.Low zwischen j und i.
5. Raum: nächste bekannte Gegenzone ≥ 1,5 × (Schluss(i) − Stop) entfernt (keine bekannt = erfüllt).
Stop = min Tief von j bis i − 1 Tick. Ausstieg OPP. Varianten: **voll**, **ohne Volumen** (ohne 2), **ohne Delta** (ohne 3).

## 6. StrategyRouter (Hypothese, gegen „ohne Regime“ getestet)

| Regime | erlaubt |
|---|---|
| Bullischer/Bärischer Trend | S3 (nur in Trendrichtung), S4 (nur in Trendrichtung) |
| Seitwärtsmarkt | S2, S1 |
| Volatilitätsausbruch | S4 (beide Richtungen) |
| Unklarer Markt | kein Einstieg |

Höchstens eine Strategie je Einstieg, höchstens eine offene Position. Priorität fest: **S1 > S2 > S4 > S3** (nicht optimiert).

## 7. Ausstiege

| Kürzel | Regel |
|---|---|
| V1 | Initialstop + Ziel 2R, bis Close-Out (wie V1) |
| T5/T10/T15/T30 | nur Initialstop, Zeitausstieg zum Schluss der 5./10./15./30. Kerze ab Einstiegskerze |
| 2R30 | Ziel 2R, max. 30 min |
| OPP | Ziel = nächste bekannte Gegenzone am Signal; < 1R → kein Trade; keine bekannt → Ziel 2R |
| TRAIL | kein Ziel; ab MFE ≥ 1R Stop hinter dem letzten bestätigten 1m-Swing (2/2) − 1 Tick, nur enger, gültig ab nächster Kerze |

Berührt eine Kerze Stop und Ziel → Stop zuerst. Stopänderungen nur kausal. Zuerst gleiche Einstiege unabhängig je Ausstieg verglichen,
danach Portfolio (max. 1 Position). Zusätzlich je Einstieg ein freier Lauf (nur Initialstop bis Close-Out): MFE, MAE, Zeit bis
0,5/1/1,5/2/3 R, Giveback (MFE − Ergebnis), Trailing: verlorene Gewinner und verhinderte Verluste gegenüber V1-Ausstieg.

## 8. RiskEngine (Simulation)

Bausteine: feste Kontrakte oder festes Risiko je Trade (Stopabstand strukturell oder ATR-basiert), max. Größe, Tagesverlustlimit,
Gesamt-DD-Limit, max. Trades/Tag, Pause nach Verlustserie (Rest des Tages), Größenreduktion im Drawdown, Session-Close,
Sperre bei Datenlücke (Einstiegskerze oder Signalkerze ohne Footprint) und bei fehlenden Pflichtindikatoren.
Keine Martingale, kein Nachkaufen, keine Risikoerhöhung nach Verlusten. **Hauptvergleich immer 1 MNQ.** Positionsgrößen nur in
getrennten **Beispielszenarien** (nicht die Einstellungen des Nutzers).

## 9. Versuchsplan (fest)

22 Primärkonfigurationen (≤ 40):

| # | Konfiguration | Ausstieg |
|---|---|---|
| 1 | S1 V1 Vor-NY POC (Kontrolle) | V1 |
| 2–6 | S1 Vor-NY VAH, Vor-NY VAL, Vor-London POC, VAH, VAL | V1 |
| 7–9 | S2 voll, nur HA, nur Divergenz | OPP |
| 10–13 | S3 any, vwap, hvn, retest | 2R |
| 14–16 | S4 voll, ohne Volumen, ohne Delta | OPP |
| 17 | S1 V1 + Seitwärts | V1 |
| 18 | S2 voll + Seitwärts | OPP |
| 19 | S3 any + Trend in Richtung | 2R |
| 20 | S4 voll + Trend in Richtung oder Volatilitätsausbruch | OPP |
| 21 | Router (17–20) | je Strategie |
| 22 | Portfolio ohne Regime (1, 7, 10, 14) | je Strategie |

Ausstiegsanalysen, Risiko-Beispielszenarien und Sensitivitäten sind getrennt dokumentiert und keine Primärkonfigurationen.
Konten: London, New York, beide (gemeinsames Konto, max. 1 Position).

**Auswahlkriterien (vorab):** Eine Konfiguration gilt nur als überzeugend, wenn gemeinsam: netto > 0 bei 1 und 2 Ticks Slippage,
≥ 100 Trades, PF ≥ 1,2, ohne die besten 5 Tage > 0, MC-Verlustwahrscheinlichkeit (Tagesblöcke) < 20 %, in ≥ 2 von 3 Dritteln
netto > 0, und Holm-korrigiert über die Familie dieses Laufs p < 0,05. Die Korrektur über **alle** früheren Zellen (Bonferroni ×
≥ 1 965) wird zusätzlich ausgewiesen. Erfüllt keine Konfiguration alles, lautet das Ergebnis: **keine überzeugende Strategie**.

## 10. Robustheit

Netto/Brutto, Gebühren und Slippage, PF, Erwartung, Trefferquote, Ø R, Max-DD, Intraday-DD (nur geschlossene Trades – Datengrenze),
längste Verlustserie, Trades je Session, Ø Haltedauer, Monate, Long/Short. Monte Carlo 10 000 Läufe inkl. Tagesblock-Bootstrap.
Kostenstress 1/2/3 Ticks + Pauschale 1 USD je Trade. Ohne beste 5/10 Tage. Rollende 3-Monats-Fenster. Parametersensitivität
(Schwellen ±, nur beschreibend). Mehrfachtest (Holm, BH, Reality Check) + Bonferroni über die Gesamthistorie. Gewinnkonzentration
(Anteil der besten 10 % Tage am Nettoergebnis).
