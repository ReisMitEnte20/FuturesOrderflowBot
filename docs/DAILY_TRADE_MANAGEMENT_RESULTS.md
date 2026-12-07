# Tagesmanagement & SELECTIVE TRADER V1 – Ergebnisse

Lauf `dtm-20261206-233916` (2026-12-07) · Regeln: [DAILY_TRADE_MANAGEMENT_RULES.md](DAILY_TRADE_MANAGEMENT_RULES.md) (vor dem Lauf eingefroren, keine Nachoptimierung)
Daten: alle 448 Sessions (228 London, 220 New York, 231 Handelstage, 02.01.–24.11.2026), Signale identisch mit V2-Standardlauf `ofv2-20261206-201634`
(14.956 Signale). 1 MNQ, max. 1 Position, Gebühren aus `config/`, 1 Tick Slippage je Seite. Kontrolle D0 = NY POC V1: **142 Trades / 3.880,74 USD** (= Benchmark).
Statistik: gepaarter Tages-Bootstrap (5.000), Holm über 77 Vergleiche, Bonferroni über die gesamte Research-Historie (2.106 Zellen). Kein Holdout – bekannte Daten.

## Ergebnistabelle – unverändert (D0) vs. SELECTIVE TRADER V1 (ST1)

| Konfiguration | D0 Trades | D0 Netto | D0 MaxDD | ST1 Trades | ST1 Netto | Δ Netto | ST1 MaxDD | Δ DD | Holm p |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| **NY POC Reaction V1** (Benchmark) | 142 | 3.880,74 | 476 | 120 | 3.872,90 | **−7,84** | 383 | **−93** | 1 |
| Portfolio ohne Regime-Filter | 1.508 | 1.618,76 | 1.755 | 540 | −43,70 | −1.662,46 | 1.241 | −514 | 1 |
| Router (Regime) | 473 | −1.236,94 | 1.461 | 362 | −1.522,36 | −285,42 | 1.572 | +111 | 1 |
| S2 Absorption Trap voll | 195 | −438,10 | 501 | 180 | −440,40 | −2,30 | 580 | +80 | 1 |
| S3 Trend Continuation | 1.000 | −1.456,00 | 2.146 | 535 | −868,80 | +587,20 | 1.418 | −728 | 1 |
| S3 Retest | 641 | 547,02 | 735 | 447 | 295,34 | −251,68 | 719 | −16 | 1 |
| S4 Breakout Acceptance voll | 384 | −1.386,02 | 1.534 | 316 | −1.030,98 | +355,04 | 1.251 | −283 | 1 |

**Tagesmanagement bringt in diesen Daten keinen belastbaren Vorteil.** 0 von 77 Regel-Vergleichen verbessern das Netto signifikant
(kleinstes Holm-p 0,246). SELECTIVE TRADER V1 senkt bei NY POC V1 den MaxDD um 93 USD, kostet aber 7,84 USD Netto – ein reiner Glättungseffekt,
kein Ertragsgewinn. Beim Portfolio vernichtet ST1 praktisch das gesamte Netto (+1.619 → −44).

### Einzelregeln auf NY POC V1 (Benchmark)

| Regel | Trades | Netto | Δ Netto | MaxDD | Δ DD | verh. Verluste | verp. Gewinner | ausgelöst / betroffen (Tage) |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| D0 keine Begrenzung | 142 | 3.880,74 | – | 476 | – | – | – | – |
| D1 max. 2/Tag | 112 | 3.280,14 | −600,60 | 483 | +6 | 947,98 (16) | 1.548,58 (14) | 34 / 20 |
| D2 max. 3/Tag | 132 | 3.658,54 | −222,20 | 468 | −8 | 300,40 (5) | 522,60 (5) | 20 / 8 |
| D3 max. 2/Session | 125 | 3.522,50 | −358,24 | 468 | −8 | 373,02 (9) | 731,26 (8) | 32 / 14 |
| D4 2 Gewinner → Schluss | 136 | 3.815,42 | −65,32 | 476 | 0 | 233,62 (4) | 298,94 (2) | 8 / 5 |
| D5 ≥ 2 Trades und +2R | 136 | 3.877,42 | −3,32 | 476 | 0 | 295,62 (4) | 298,94 (2) | 9 / 5 |
| D6 +2R → Schluss | 132 | 3.813,04 | −67,70 | 468 | −8 | 509,68 (6) | 577,38 (4) | 25 / 7 |
| D7 +3R → Schluss | 135 | 3.828,70 | −52,04 | 476 | 0 | 436,12 (4) | 488,16 (3) | 14 / 4 |
| D8 2 Verluste → Schluss | 130 | 3.712,10 | −168,64 | 468 | −8 | 226,46 (7) | 395,10 (5) | 17 / 9 |
| D9 −2R → Schluss | 136 | 4.040,42 | +159,68 | 383 | −93 | 337,12 (4) | 177,44 (2) | 10 / 5 |
| D10 +2R Hoch, −1R Rückgang | 140 | 3.942,30 | +61,56 | 476 | 0 | 117,28 (1) | 55,72 (1) | 3 / 2 – greift kaum |
| ST1 SELECTIVE TRADER V1 | 120 | 3.872,90 | −7,84 | 383 | −93 | 797,42 (14) | 805,26 (8) | 31 / 16 |

Gebühren gespart: 1,56–23,40 USD je Regel (vernachlässigbar). Zusätzliche Trades: überall 0 (ein Tagesstopp kann keine neuen Einstiege freigeben).
Tages-R (Median des geplanten Risikos der letzten 50 Signale vor dem Tag) war an 22 frühen V1-Tagen nicht bestimmbar → R-Regeln dort inaktiv.
**V1 handelt an 153 von 231 Tagen gar nicht, an 44 Tagen einmal, nur an 34 Tagen ≥ 2-mal (Ø 0,61/Tag, Median 0, max. 5). Regeln ab dem
2. Trade greifen bei V1 daher nur an wenigen Tagen** – jede Differenz beruht auf 2–20 Tagen.

## Antworten

1. **Handelt der Bot zu oft?** NY POC V1: nein (Ø 0,61 Trades/Tag). Das Dashboard zeigt Hunderte Trades, weil ein Lauf 22 Konfigurationen als
   getrennte Konten rechnet; allein das Portfolio ohne Regime-Filter handelt 1.508 Trades (Ø 6,5/Tag, Median 6, max. 17; an 148 Tagen > 5),
   S4 ohne Volumen 2.371 (Ø 10,3/Tag). Zählstufen V1-Level NY POC: 426 Zonen → 742 Berührungen → 146 Kandidaten → 146 Signale → 142 Trades
   (4 wegen offener Position). Smart-POI-Strategien: 29.111 Zonen, 34.221 Berührungen, z. B. S2 voll 649 Kandidaten → 514 Signale → 195 Trades.
   Die Vielhandels-Konfigurationen sind zugleich die schwachen bzw. negativen.
2. **Ab welchem Trade verschlechtert sich die Erwartung?** V1: Trade 1 des Tages +42,13 USD (78 Trades, PF 2,47), Trade 2 −0,18 (34, PF 1,00),
   Trade 3 +18,92 (20), Trade 4 +10,72 (8). In New York: #1 +57,91 (54, PF 2,57), #2 −15,99 (21, PF 0,71), #3 +46,72 (8). Der Einbruch liegt
   beim **2. Trade**, aber #3/#4 sind wieder positiv (kleine n) – kein monotones Muster. Portfolio: New York #1 +18,08, ab #2 negativ bzw. schwankend;
   London ist ab Trade 2 durchgehend negativ (#2 −0,66 … ≥ #6 −4,55). Nach ≥ 2 Gewinnern in Folge: V1 +1,92 (5 Trades), Portfolio −3,78 (100).
3. **Wie viel wird täglich zurückgegeben?** V1: an 9 von 49 Tagen mit Tagesgewinn wird zurückgegeben, gesamt 750 USD (Ø 3,25 USD je Tag,
   83 USD an betroffenen Tagen; 4× ≥ 50 %, 1× komplett). Portfolio: an 113 von 165 Tagen, gesamt 7.999 USD (Ø 34,63 USD je Tag, Median-Anteil 39 %,
   72× ≥ 50 %, 41× komplett). Rückblickend „perfekt“ geschlossen wären V1 7.367 / Portfolio 17.705 USD – **nicht handelbar** (Hindsight).
4. **Nach zwei erfolgreichen Trades aufhören?** Nein. D4 kostet bei V1 65 USD (5 betroffene Tage), D5 3 USD; beim Portfolio nominell +879 / +1.280,
   aber Holm p = 1 bzw. roh p ≈ 0,05 – kein belastbarer Effekt.
5. **NY nach profitabler London-Session auslassen?** Nein. V1: London 20× profitabel, NY danach netto +513,90 (nur 1× zerstört, 8× verbessert);
   Auslassen hätte 514 USD gekostet (3.880,74 → 3.366,84). Portfolio: −1.921 USD (1.618,76 → −301,96). NY rettete einen negativen
   London-Tag bei V1 2×, beim Portfolio 33×.
6. **Welche Tagesregel reduziert den Drawdown?** Bei V1: D9 (−2R Tageslimit) und ST1, je −93 USD MaxDD (476 → 383); D2/D3/D6/D8 nur −8.
   Beim Portfolio senken D9 (−566), D3 (−419), D4/D5/D7 (−188 bis −218) den DD. 43 von 77 Zellen erfüllen das vorab definierte Kriterium
   „reduziert DD“ – bei negativen Strategien (S3 any, S4 voll) aber nur, weil weniger von einer negativen Erwartung gehandelt wird.
7. **Welche verbessert auch das Netto?** Keine signifikant. Nominell bei V1 nur D9 (+159,68, ΔDD −93; Drittel +117/+85/−42; Holm 1) und
   D10 (+61,56, nur 3 Tage). Beim Portfolio D7 (+1.458, ΔDD −194, alle drei Drittel positiv, roh p 0,029) und D5 (+1.280, roh p 0,051) –
   nach Holm über 77 Vergleiche p = 1, gegen die Research-Historie ebenfalls 1. Das ist ein Kandidat für einen echten Out-of-Sample-Test,
   kein Befund.
8. **Was steckt hinter „unklar“?** (54,1 % aller Minuten, 80 V1-Trades, +2.760,60 USD) Übergang zwischen Marktphasen 24,7 % der Minuten
   (39 V1-Trades, +705), unzureichende Vorgeschichte < 4 geschlossene 5m-Kerzen 9,1 % (13 Trades, **+1.080,86** – der NY-POC-Eröffnungsbereich),
   geringe Trendstärke 5,0 % (7, +72), unruhige Seitwärtsbewegung 5,0 % (12, +481), fehlende Klassifikationsregel 4,7 % (9, +422),
   „fehlende Daten“ 2,4 % (= noch keine geschlossene 5m-Kerze in den ersten Minuten bzw. VWAP nicht berechenbar; 0 Trades),
   widersprüchliche Indikatoren 2,2 % (0), Volatilitätskompression 1,0 % (0). Market Regime V2 lässt 21,4 % „Unclassified“ bestehen
   (40 V1-Trades, +1.367) statt eine Klasse zu erzwingen. Pauschal sperren wäre falsch: V1 verdient gerade in „unklar“ und „Insufficient Data“.
9. **Ist SELECTIVE TRADER V1 besser als die Basis?** **Nein.** Gegen NY POC V1: Netto −7,84 USD (3.880,74 → 3.872,90), MaxDD −93 USD,
   22 Trades weniger, Bootstrap-Δ 95 %: −773 … +654, Holm p = 1. Gegen das Portfolio ohne Regime-Filter: −1.662 USD. Bei schwachen
   Konfigurationen „hilft“ ST1 nur, weil weniger verlustbringende Trades stattfinden.

## Setup-Qualität

16 Merkmale × 4 Strategien = 64 Tests (Permutation 2.000, Holm). **Kein Merkmal trennt stabil** (Holm < 0,05 und gleiches Vorzeichen in allen
Dritteln und Sessions). Kleinste rohe p bei V1: Momentum-Shift (+43 USD Erwartung, p 0,028), verbleibende Sessionzeit ≥ 60 min (p 0,034),
erste 60 Minuten (p 0,037) – alle nach Holm 1. Deshalb gibt es keine A+-Bewertung und keinen Punktescore.

## Grenzen

Keine neuen Daten, kein Holdout: alle 448 Sessions sind aus früherer Research bekannt (Selektionsverzerrung). 1m-Footprint, keine echten Ticks;
Fills am nächsten 1m-Open ± Slippage. Bei V1 hängen Regelunterschiede an 2–20 Tagen. Rückblickende Giveback-/Schlusspunkt-Analysen sind keine
handelbaren Regeln. Keine Live-Orders, keine Broker-Anbindung, kein Paper-Start.

## Dashboard

- Bericht: `http://127.0.0.1:5899/backtesting?view=results&dtm=dtm-20261206-233916` (Tabs Überblick · Tradeanzahl · Reihenfolge · Tagesregeln · Giveback · Regime V2 · Setup-Qualität · Tage & Replay)
- Beispieltag mit Tagesziel-Stopp: `…&dtab=days&dday=2026-06-29` → „Replay“ beim blockierten Einstieg öffnet das V2-Replay mit Tagesmanagement-Panel
- Start: `http://127.0.0.1:5899/backtesting?view=backtest&data=dtm`
