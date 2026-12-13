# Research-Inventar – „Was haben wir tatsächlich schon getestet?“

Stand 13.12.2026. Maschinenlesbar: [`research/alpha/inventory/strategies.json`](../../research/alpha/inventory/strategies.json) (120 Einträge)
und [`gaps.json`](../../research/alpha/inventory/gaps.json). Lücken und offene Felder: [RESEARCH_GAPS.md](RESEARCH_GAPS.md).

Grundlage sind nur `docs/*.md` und `config/*`. Keine Zahl ist geschätzt; fehlt ein Wert im Dokument, steht `–` bzw. `null`.
Alle Läufe außer den wenigen Tick-Läufen nutzen dieselben **448 Session-Tage** (London 228, New York 220, 02.01.–24.11.2026,
1m-Kerzen + 1m-Footprint). Diese Tage sind vielfach wiederverwendete Forschungshistorie, **kein unberührter Holdout**.
Der einzige echte zeitliche Split (Strategiesuche V2: Schluss 01.09.–24.11.) ist verbraucht.

## Prüfung der Referenzangaben

| Angabe | Gespeicherter Wert | Datei | Ergebnis |
|---|---|---|---|
| NY POC V1: 142 Trades | 142 Trades | NY_POC_REACTION_V1.md | **stimmt** |
| NY POC V1: +3.880,74 USD (ursprüngliches Gebührenprofil) | +3.880,74 bei 0,39 USD/Seite, 1 Tick, 1 MNQ | NY_POC_REACTION_V1.md, SMART_ORDERFLOW_V2_RESULTS.md | **stimmt** |
| NY POC V1: +3.849,50 USD bei 0,50 USD/Seite | +3.849,50 (= 3.880,74 − 142 × 2 × 0,11) | LUCID_21D_RESULTS.md, LUCID_EVAL30_RESULTS.md, LUCID_LIMIT_RESULTS.md, LUCID_H14_RESULTS.md | **stimmt** |
| NY POC V1: PF ~1,87 | 1,87 bei 0,39 USD/Seite; bei 0,50 USD/Seite 1,86 | NY_POC_REACTION_V1.md; LUCID_LIMIT_RESULTS.md | **stimmt** (für das 0,39-Profil; 0,50-Profil: 1,86) |
| B/R0: 15 von 165 bis Tag 30 | 15 / 165, 0 verloren, 0 blockiert (1 und 2 Ticks) | LUCID_EVAL30_RESULTS.md, LUCID_E60_RESULTS.md, LUCID_H14_RESULTS.md | **stimmt** |
| B/R0: 81 von 165 beobachteten Starts bis Tag 60 | 81 von „alle 165“, davon 14 mit vorzeitigem Datenende (0 verloren, 1 zuletzt risikoblockiert) | LUCID_E60_RESULTS.md, LUCID_MONEY_RESULTS.md, AMT_IDEAS_RESULTS.md | **stimmt** – Nenner sind alle 165 Starts, nicht nur bis Tag 60 beobachtete |
| B/R0: 59 von 129 vollständig vergleichbaren Starts bis Tag 60 | 59 / 129 (fair60) | LUCID_E60_RESULTS.md, LUCID_MONEY_RESULTS.md | **stimmt** |

Alle B/R0-Werte gelten für 3 MNQ fest, 1 Tick, LucidFlex 50K, 0,50 USD/Seite. Bei 2 Ticks: 15 / 73 / 51.

## Kurzfassung

- **Referenzen:** NY POC REACTION V1 (`ny-poc-reaction-v1`) und B/R0 = V1 + OIP-P, 3 MNQ fest (`b-r0`). A/R0 (V1 mit 3 MNQ) ist die
  schwächere Kontoreferenz. Beide Referenzen wurden auf denselben Daten ausgewählt bzw. gebaut; V1 besteht die Mehrfachtest-Korrektur
  über die Gesamthistorie **nicht** (Bonferroni/Holm 1,0; Reality Check p 0,74 im Quelllauf).
- **Verworfen:** 98 von 120 Einträgen. Kein anderer Mechanismus ist nach Kosten, Mehrfachtest und „ohne beste Tage“ positiv.
- **Status-Verteilung:** reference 5 · rejected 98 · open 6 · blocked_by_data 6 · no_trades 3 · candidate 2.
- **Echte Ticks:** nur London 03.12.2026 (eine Session, 1–13 Trades je Variante).

## Gesamttabelle

Netto/PF = Hauptlauf laut Dokument (meist 1 MNQ, 1 Tick; Gebühr je Familie siehe JSON `cost_profile`). Eval-Ergebnis: LucidFlex 50K,
Tn = bis Kalendertag n, x/N = bestanden von Starts. Smart-POI-Zahlen stehen je Variante im JSON (`rejection_reason`).

| Strategie-ID | Familie | Status | Trades | Netto USD | PF | Eval-Ergebnis | Quelle |
|---|---|---|---:|---:|---:|---|---|
| `ny-poc-reaction-v1` | NY POC Reaction | reference | 142 | 3.880,74 | 1,87 | A/R0 3 MNQ: T14 0, T30 9/165, T60 60/165 (fair 40/129) | NY_POC_REACTION_V1, SMART_ORDERFLOW_V2_RESULTS … |
| `ny-poc-v1-exit-trailing` | NY POC Reaction | open | – | 4.423 | – | – | SMART_ORDERFLOW_V2_RESULTS, SMART_ORDERFLOW_V2_RULES |
| `ny-poc-v1-exit-time-opp` | NY POC Reaction | rejected | – | – | – | – | SMART_ORDERFLOW_V2_RESULTS |
| `ny-poc-v1-atr-stop` | NY POC Reaction | rejected | – | 1.612 | – | – | SMART_ORDERFLOW_V2_RESULTS |
| `ny-poc-v1-limit-entry` | NY POC Reaction | rejected | 103 | 940,50 | 1,35 | T30 0/165 | LUCID_LIMIT_REGISTER, LUCID_LIMIT_RESULTS |
| `s1-ny-vah` | NY POC Reaction (andere Profil-Level) | rejected | 145 | -214 | 0,96 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `s1-ny-val` | NY POC Reaction (andere Profil-Level) | rejected | 149 | -373 | 0,94 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `s1-london-poc` | NY POC Reaction (andere Profil-Level) | rejected | 118 | -980 | 0,82 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `s1-london-vah` | NY POC Reaction (andere Profil-Level) | rejected | 122 | -1.564 | 0,71 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `s1-london-val` | NY POC Reaction (andere Profil-Level) | rejected | 106 | -886 | 0,80 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `ny-poc-v1-regime-sideways` | NY POC Reaction | rejected | 19 | -46 | 0,93 | – | SMART_ORDERFLOW_V2_RESULTS |
| `dtm-d1-on-v1` | Tagesmanagement (DTM) | rejected | 112 | 3.280,14 | – | – | DAILY_TRADE_MANAGEMENT_RULES, DAILY_TRADE_MANAGEMENT_RESULTS |
| `dtm-d2-on-v1` | Tagesmanagement (DTM) | rejected | 132 | 3.658,54 | – | – | DAILY_TRADE_MANAGEMENT_RULES, DAILY_TRADE_MANAGEMENT_RESULTS |
| `dtm-d3-on-v1` | Tagesmanagement (DTM) | rejected | 125 | 3.522,50 | – | – | DAILY_TRADE_MANAGEMENT_RULES, DAILY_TRADE_MANAGEMENT_RESULTS |
| `dtm-d4-on-v1` | Tagesmanagement (DTM) | rejected | 136 | 3.815,42 | – | – | DAILY_TRADE_MANAGEMENT_RULES, DAILY_TRADE_MANAGEMENT_RESULTS |
| `dtm-d5-on-v1` | Tagesmanagement (DTM) | rejected | 136 | 3.877,42 | – | – | DAILY_TRADE_MANAGEMENT_RULES, DAILY_TRADE_MANAGEMENT_RESULTS |
| `dtm-d6-on-v1` | Tagesmanagement (DTM) | rejected | 132 | 3.813,04 | – | – | DAILY_TRADE_MANAGEMENT_RULES, DAILY_TRADE_MANAGEMENT_RESULTS |
| `dtm-d7-on-v1` | Tagesmanagement (DTM) | rejected | 135 | 3.828,70 | – | – | DAILY_TRADE_MANAGEMENT_RULES, DAILY_TRADE_MANAGEMENT_RESULTS |
| `dtm-d8-on-v1` | Tagesmanagement (DTM) | rejected | 130 | 3.712,10 | – | – | DAILY_TRADE_MANAGEMENT_RULES, DAILY_TRADE_MANAGEMENT_RESULTS |
| `dtm-d9-on-v1` | Tagesmanagement (DTM) | open | 136 | 4.040,42 | – | – | DAILY_TRADE_MANAGEMENT_RULES, DAILY_TRADE_MANAGEMENT_RESULTS |
| `dtm-d10-on-v1` | Tagesmanagement (DTM) | rejected | 140 | 3.942,30 | – | – | DAILY_TRADE_MANAGEMENT_RULES, DAILY_TRADE_MANAGEMENT_RESULTS |
| `dtm-st1-on-v1` | Tagesmanagement (DTM) | rejected | 120 | 3.872,90 | – | – | DAILY_TRADE_MANAGEMENT_RULES, DAILY_TRADE_MANAGEMENT_RESULTS |
| `lucidflex50k-a-v1-fixed` | Lucid-Kontosimulation | rejected | 142 | 3.880,74 | – | bis Datenende 1/3 MNQ 128/184 von 231 | LUCIDFLEX_50K_RULES, LUCIDFLEX_50K_RESULTS |
| `lucidflex50k-b-v1-d9` | Lucid-Kontosimulation | rejected | 136 | 4.040,42 | – | bis Datenende 4 MNQ 206/231 | LUCIDFLEX_50K_RESULTS, LUCIDFLEX_INTELLIGENT_TRADER |
| `lucid-itv1-consistency-c1-c4` | Lucid-Kontosimulation | rejected | – | – | – | 3 MNQ C4 127 (46 verloren) | LUCIDFLEX_INTELLIGENT_TRADER |
| `lucid-itv1-risk-r1-r4` | Lucid-Kontosimulation | rejected | – | – | – | 0 Kontoverluste, langsamer | LUCIDFLEX_INTELLIGENT_TRADER |
| `lucid-itv1-payout-p0-p3` | Lucid-Kontosimulation | rejected | – | – | – | – | LUCIDFLEX_INTELLIGENT_TRADER |
| `oip-d-standalone` | Opening-Impulse-Pullback (OIP) | rejected | 13 | 855 | 2,68 | T21 0/183, T30 0/165 | LUCID_21D_FREEZE, LUCID_21D_RESULTS |
| `v1-plus-oip-p-m3` | Opening-Impulse-Pullback (OIP) | rejected | 138 | 3.678 | 1,78 | T21 4/183, T30 13/165 | LUCID_21D_RESULTS, LUCID_V3_RESULTS |
| `v1-plus-oip-d-m4` | Opening-Impulse-Pullback (OIP) | rejected | 123 | 3.728,50 | 1,94 | T21 0/183, T30 8/165 | LUCID_21D_RESULTS, LUCID_V3_RESULTS |
| `v1-daycontrol-alt` | NY POC Reaction | rejected | 111 | 3.340,50 | 1,97 | T21 0, T30 0, T60 33/129 | LUCID_21D_RESULTS, LUCID_V3_RESULTS |
| `lucid-v3-a-v1-d0-d5` | Lucid V3 Tagessteuerung | rejected | 142 | 3.849,50 | – | A-D0 2/9/40 (T21/30/60) | LUCID_V3_FREEZE, LUCID_V3_RESULTS |
| `lucid-v3-b-v1-oipp-d0-d5` | Lucid V3 Tagessteuerung | rejected | – | 4.777 | – | B-D5 10/21/56 | LUCID_V3_FREEZE, LUCID_V3_RESULTS |
| `lucid-v3-c-v1-oipd-d0-d5` | Lucid V3 Tagessteuerung | rejected | – | 4.865,50 | – | C-D5 9/18/57 | LUCID_V3_FREEZE, LUCID_V3_RESULTS |
| `eval30-a-r0` | Lucid Eval30/E60 | reference | – | 11.548,50 | – | T30 9/165, T60 60/165, fair 40/129 | LUCID_EVAL30_FREEZE, LUCID_EVAL30_RESULTS … |
| `eval30-a-r1-300usd` | Lucid Eval30/E60 | rejected | – | – | – | T30 16/165, 27 blockiert | LUCID_EVAL30_FREEZE, LUCID_EVAL30_RESULTS … |
| `eval30-a-r2-450usd` | Lucid Eval30/E60 | rejected | – | – | – | T30 40/165, 17 verloren | LUCID_EVAL30_FREEZE, LUCID_EVAL30_RESULTS … |
| `b-r0` | NY POC + Eröffnungs-Pullback (B/R0) | reference | – | – | – | T14 0, T30 15/165, T60 81/165, fair 59/129 | LUCID_EVAL30_FREEZE, LUCID_EVAL30_RESULTS … |
| `eval30-b-r1-300usd` | Lucid Eval30/E60 | rejected | – | – | – | T30 28, T60 64 (55 blockiert) | LUCID_EVAL30_FREEZE, LUCID_EVAL30_RESULTS … |
| `eval30-b-r2-450usd` | Lucid Eval30/E60 | rejected | – | – | – | T30 47, T60 74 (54 blockiert; 2T 33 verloren) | LUCID_EVAL30_FREEZE, LUCID_EVAL30_RESULTS … |
| `x30-a-e0-r450-d600` | Lucid X30 Variantengitter | rejected | – | – | – | Prüfung T30: 19 (1T) / 7 (2T) vs. B/R0 13 | LUCID_X30_REGISTER, LUCID_X30_RESULTS |
| `x30-b-r2-personal-daystop` | Lucid X30 Variantengitter | open | – | – | – | D600: 48/0/28 (1T), 34/0/28 (2T) | LUCID_X30_REGISTER, LUCID_X30_RESULTS |
| `x30-exit-grid-e1-e2` | Lucid X30 Variantengitter | rejected | – | – | – | kein Kandidat | LUCID_X30_REGISTER, LUCID_X30_RESULTS |
| `h1-efficiency-per-delta` | H14 Marktverhalten | rejected | – | – | – | Walk-Forward 0/8 Monate | LUCID_H14_REGISTER, LUCID_H14_RESULTS |
| `h2-acceptance-outside-va` | H14 Marktverhalten | rejected | – | – | – | Walk-Forward 0/8 Monate | LUCID_H14_REGISTER, LUCID_H14_RESULTS |
| `h3-compression-retest` | H14 Marktverhalten | rejected | – | – | – | Walk-Forward 0/8 Monate | LUCID_H14_REGISTER, LUCID_H14_RESULTS |
| `h4-failed-counter-impulse` | H14 Marktverhalten | rejected | – | – | – | Walk-Forward 0/8 Monate | LUCID_H14_REGISTER, LUCID_H14_RESULTS |
| `amt-m1-london-inventory` | AMT-Mechanismen | no_trades | 0 | – | – | – | AMT_IDEAS_REGISTER, AMT_IDEAS_RESULTS |
| `amt-m2-vwap-band-return` | AMT-Mechanismen | rejected | 739 | -2.251 | – | B/R0+M2 T60 61 (statt 81) | AMT_IDEAS_REGISTER, AMT_IDEAS_RESULTS |
| `amt-m3-poc-migration` | AMT-Mechanismen | rejected | 487 | -3.319 | – | B/R0+M3 T60 59 | AMT_IDEAS_REGISTER, AMT_IDEAS_RESULTS |
| `noise-area-na` | Rauschband (Zarattini/Aziz/Barbon 2024) | rejected | 161 | 1.741,50 | – | B/R0+NA T60 86, 37 verloren | LUCID_E60_REGISTER, LUCID_E60_RESULTS |
| `b-r0-money-p0` | NY POC + Eröffnungs-Pullback (B/R0) | reference | – | – | – | Median an dich T90 0 USD | LUCID_MONEY_REGISTER, LUCID_MONEY_RESULTS |
| `b-r0-cashflow-abc` | NY POC + Eröffnungs-Pullback (B/R0) | reference | – | – | – | Funded-Cashflow, kein Eval | LUCID_CASHFLOW_REGISTER, LUCID_CASHFLOW_RESULTS … |
| `b-r0-forward-test` | NY POC + Eröffnungs-Pullback (B/R0) | blocked_by_data | 0 | – | – | 0 neue Sessions | LUCID_FORWARD_REGISTER, HANDOFF_CURRENT_STATE |
| `poi-mom-preis-2r` | POI-Momentum | rejected | 2.626 | -5.727,28 | 0,94 | – | POI_MOMENTUM_RULES |
| `poi-mom-preis-trailing` | POI-Momentum | rejected | 2.626 | -6.883,28 | 0,93 | – | POI_MOMENTUM_RULES |
| `poi-mom-momentum` | POI-Momentum | rejected | 2.151 | -5.657,28 | – | – | POI_MOMENTUM_RULES |
| `poi-mom-momentum-vol` | POI-Momentum | rejected | 1.084 | 709,48 | 1,01 | – | POI_MOMENTUM_RULES |
| `poi-mom-vwap` | POI-Momentum | rejected | 1.915 | -2.069,20 | – | – | POI_MOMENTUM_RULES |
| `poi-mom-momentum-vwap` | POI-Momentum | rejected | 1.560 | -1.209,30 | – | – | POI_MOMENTUM_RULES |
| `poi-mom-cell-ny-poc` | POI-Momentum | candidate | 146 | 4.117,12 | – | – | POI_MOMENTUM_RULES, NY_POC_REACTION_V1 |
| `poi-mom-cells-other-levels` | POI-Momentum | rejected | – | – | – | – | POI_MOMENTUM_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `poi-mom-4rxv-ticks-london-0312` | POI-Momentum | blocked_by_data | 3 | – | – | – | POI_MOMENTUM_RULES |
| `spoi-a-absorption-reversal` | Smart POI Orderflow Scalper | rejected | – | – | – | – | SMART_POI_RULES |
| `spoi-b-liquidity-sweep` | Smart POI Orderflow Scalper | rejected | – | – | – | – | SMART_POI_RULES |
| `spoi-c-trend-pullback` | Smart POI Orderflow Scalper | rejected | – | – | – | – | SMART_POI_RULES |
| `spoi-d-breakout-retest` | Smart POI Orderflow Scalper | rejected | – | – | – | – | SMART_POI_RULES |
| `spoi-e-lvn-acceleration` | Smart POI Orderflow Scalper | rejected | – | – | – | – | SMART_POI_RULES |
| `spoi-quality-score-filter` | Smart POI Orderflow Scalper | rejected | – | – | – | – | SMART_POI_RULES |
| `v2-s2-absorption-trap-voll` | Smart Orderflow V2 | rejected | 195 | -438 | 0,81 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `v2-s2-nur-ha` | Smart Orderflow V2 | rejected | 445 | -864 | 0,84 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `v2-s2-nur-divergenz` | Smart Orderflow V2 | rejected | 1.688 | -1.705 | 0,92 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `v2-s3-any` | Smart Orderflow V2 | rejected | 1.000 | -1.456 | 0,93 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `v2-s3-vwap` | Smart Orderflow V2 | rejected | 308 | -1.222 | 0,81 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `v2-s3-hvn` | Smart Orderflow V2 | rejected | 503 | -1.232 | 0,88 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `v2-s3-retest` | Smart Orderflow V2 | rejected | 641 | 547 | 1,04 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `v2-s4-breakout-acceptance-voll` | Smart Orderflow V2 | rejected | 384 | -1.386 | 0,78 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `v2-s4-ohne-volumen` | Smart Orderflow V2 | rejected | 2.371 | -4.713 | 0,88 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `v2-s4-ohne-delta` | Smart Orderflow V2 | rejected | 393 | -1.267 | 0,80 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `v2-s2-voll-seitwaerts` | Smart Orderflow V2 | rejected | 29 | 1 | 1 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `v2-s3-trend-direction` | Smart Orderflow V2 | rejected | 325 | -1.200 | 0,83 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `v2-s4-trend-volbreakout` | Smart Orderflow V2 | rejected | 133 | -318 | 0,87 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `v2-router` | Smart Orderflow V2 | rejected | 473 | -1.237 | 0,87 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `v2-portfolio-no-regime` | Smart Orderflow V2 | rejected | 1.508 | 1.619 | 1,06 | – | SMART_ORDERFLOW_V2_RULES, SMART_ORDERFLOW_V2_RESULTS |
| `scalp-s1-sweep` | MNQ Orderflow Scalper | rejected | 26 | -8 | 0,95 | – | SCALPER_RULES |
| `scalp-s2-momentum` | MNQ Orderflow Scalper | rejected | 1.418 | -3.419 | 0,87 | – | SCALPER_RULES |
| `scalp-s3-vwap-pullback` | MNQ Orderflow Scalper | rejected | 441 | -1.037 | 0,85 | – | SCALPER_RULES |
| `scalp-s4-hvn-ha` | MNQ Orderflow Scalper | rejected | 105 | -147 | 0,88 | – | SCALPER_RULES |
| `scalp-s5-lvn-delta` | MNQ Orderflow Scalper | rejected | 157 | -634 | 0,79 | – | SCALPER_RULES |
| `scalp-s6-range5m-retest` | MNQ Orderflow Scalper | rejected | 2.342 | -4.069 | 0,87 | – | SCALPER_RULES |
| `scalp-sc-combo` | MNQ Orderflow Scalper | rejected | 3.765 | -7.917 | 0,87 | – | SCALPER_RULES |
| `confluence-h2` | Confluence Scalper | rejected | 597 | -991 | – | 10–30 MNQ: T21 max. 7/183 | CONFLUENCE_SCALPER_V1_FREEZE, CONFLUENCE_SCALPER_V1_RESULTS |
| `confluence-h3-and-ticks` | Confluence Scalper | rejected | 7 | 53,50 | – | – | CONFLUENCE_SCALPER_V1_FREEZE, CONFLUENCE_SCALPER_V1_RESULTS |
| `pp1-baseline` | POI-Pullback (PP1) | rejected | 6.614 | -14.725,92 | – | – | POI_PULLBACK_V1_RULES, POI_PULLBACK_V1_RESULTS … |
| `pp1-main-absorption-delta` | POI-Pullback (PP1) | rejected | 189 | -1.190,92 | – | – | POI_PULLBACK_V1_RULES, POI_PULLBACK_V1_RESULTS … |
| `fehlausbruch-delta-v1` | Fehlausbruch Delta (Ticks) | candidate | 10 | 149,20 | 2,02 | – | STRATEGY_V1_FREEZE, STRATEGY_V1_RESULTS … |
| `fehlausbruch-delta-v1-hvn-ha` | Fehlausbruch Delta (Ticks) | blocked_by_data | 1 | 44,72 | – | – | STRATEGY_V1_FREEZE, STRATEGY_V1_RESULTS … |
| `fehlausbruch-delta-v1-hvn` | Fehlausbruch Delta (Ticks) | blocked_by_data | 1 | 44,72 | – | – | STRATEGY_V1_FREEZE, STRATEGY_V1_RESULTS … |
| `fehlausbruch-delta-v1-ha` | Fehlausbruch Delta (Ticks) | blocked_by_data | 4 | -39,12 | 0,53 | – | STRATEGY_V1_FREEZE, STRATEGY_V1_RESULTS … |
| `fehlausbruch-v1-ohne-orderflow` | Fehlausbruch Delta (Ticks) | blocked_by_data | 11 | 129,42 | – | – | STRATEGY_RESEARCH_V2_RESULTS |
| `kerzen-a-fehlausbruch-1r` | Strategiesuche V2 (Kerzen) | rejected | 4.176 | -9.045,78 | 0,83 | – | STRATEGY_RESEARCH_V2_FREEZE, STRATEGY_RESEARCH_V2_RESULTS |
| `kerzen-a-fehlausbruch-2r` | Strategiesuche V2 (Kerzen) | rejected | 3.800 | -1.770 | 0,97 | – | STRATEGY_RESEARCH_V2_FREEZE, STRATEGY_RESEARCH_V2_RESULTS |
| `kerzen-b-ruecktest-1r` | Strategiesuche V2 (Kerzen) | rejected | 961 | -2.829,58 | 0,76 | – | STRATEGY_RESEARCH_V2_FREEZE, STRATEGY_RESEARCH_V2_RESULTS |
| `kerzen-b-ruecktest-2r` | Strategiesuche V2 (Kerzen) | rejected | 922 | -2.175,16 | 0,84 | – | STRATEGY_RESEARCH_V2_FREEZE, STRATEGY_RESEARCH_V2_RESULTS |
| `kerzen-c-pullback-1r` | Strategiesuche V2 (Kerzen) | rejected | 1.652 | 484,44 | 1,01 | – | STRATEGY_RESEARCH_V2_FREEZE, STRATEGY_RESEARCH_V2_RESULTS |
| `kerzen-c-pullback-2r` | Strategiesuche V2 (Kerzen) | rejected | 1.235 | -1.353,80 | 0,96 | – | STRATEGY_RESEARCH_V2_FREEZE, STRATEGY_RESEARCH_V2_RESULTS |
| `ofv-l5-delta` | Fehlausbruch am 1m-Schluss (OFV) | rejected | 1.514 | -2.538,42 | 0,92 | – | ORDERFLOW_1M_VARIANTS, OR15_FRESH_DAYS_FREEZE … |
| `ofv-l5-hvn` | Fehlausbruch am 1m-Schluss (OFV) | rejected | 722 | -2.469,16 | 0,77 | – | ORDERFLOW_1M_VARIANTS, OR15_FRESH_DAYS_FREEZE … |
| `ofv-l5-ha` | Fehlausbruch am 1m-Schluss (OFV) | rejected | 611 | -1.043,58 | 0,88 | – | ORDERFLOW_1M_VARIANTS, OR15_FRESH_DAYS_FREEZE … |
| `ofv-l5-kombi` | Fehlausbruch am 1m-Schluss (OFV) | rejected | 6 | -51,68 | – | – | ORDERFLOW_1M_VARIANTS, OR15_FRESH_DAYS_FREEZE … |
| `or15-preis` | Fehlausbruch am 1m-Schluss (OFV) | rejected | 300 | 608,50 | 1,11 | – | ORDERFLOW_1M_VARIANTS, OR15_FRESH_DAYS_FREEZE … |
| `or15-delta` | Fehlausbruch am 1m-Schluss (OFV) | rejected | 46 | -582,88 | 0,61 | – | ORDERFLOW_1M_VARIANTS, OR15_FRESH_DAYS_FREEZE … |
| `or15-hvn` | Fehlausbruch am 1m-Schluss (OFV) | no_trades | 1 | 24,22 | – | – | ORDERFLOW_1M_VARIANTS, OR15_FRESH_DAYS_FREEZE … |
| `or15-ha` | Fehlausbruch am 1m-Schluss (OFV) | rejected | 14 | -91,42 | – | – | ORDERFLOW_1M_VARIANTS, OR15_FRESH_DAYS_FREEZE … |
| `or15-kombi` | Fehlausbruch am 1m-Schluss (OFV) | no_trades | 0 | 0 | – | – | ORDERFLOW_1M_VARIANTS, OR15_FRESH_DAYS_FREEZE … |
| `proof-momentum-price` | Proof-Strategien auf generierten Ticks | rejected | 3.731 | -45.565,18 | – | – | MNQ_NEWYORK_20261026_30_RUNS, HANDOFF_CURRENT_STATE … |
| `proof-deltaflow-of` | Proof-Strategien auf generierten Ticks | rejected | 1.875 | -15.336,50 | – | – | MNQ_NEWYORK_20261026_30_RUNS, HANDOFF_CURRENT_STATE … |
| `proof-fade-price` | Proof-Strategien auf generierten Ticks | open | 3.731 | 32.282,82 | – | – | MNQ_NEWYORK_20261026_30_RUNS, HANDOFF_CURRENT_STATE … |
| `sma-crossover-reference` | Engine-Referenz | open | 51 | -524,78 | – | – | HANDOFF_CURRENT_STATE, QUANT_RESEARCH |
| `donchian-breakout-reference` | Engine-Referenz | open | – | – | – | – | HANDOFF_CURRENT_STATE |

## Familien

**NY POC Reaction (Referenz).** Reaktion am POC des NY-Fensters 09:30–12:00 ET des Vortags, Setup A/B, Strukturstop, 2R. 142 Trades,
+3.880,74, PF 1,87, MaxDD 476,44; alle 11 Monate positiv, ohne die 10 besten Tage nur +713. Aus 1.628 Zellen des POI-Momentum-Laufs
ausgewählt – nach Mehrfachtest kein belegter Edge. Varianten verworfen: Limit-Einstieg (−19,85 USD je Signal), ATR-Stop, Regime-Filter,
Pauschallimit 2 Trades (−594). Trailing (+4.423, DD 890) ist nur als Hypothese für neue Daten notiert.
Quellen: NY_POC_REACTION_V1.md, SMART_ORDERFLOW_V2_RESULTS.md, LUCID_LIMIT_RESULTS.md, LUCID_V3_RESULTS.md.

**Andere Profil-Level (S1 an NY-VAH/VAL, London-POC/VAH/VAL).** Gleiche V1-Logik an anderen Leveln: alle negativ (−214 bis −1.564).
Der Vorteil hängt an genau einem Level. Quelle: SMART_ORDERFLOW_V2_RESULTS.md.

**B/R0 = V1 + OIP-P, 3 MNQ fest (Referenz).** Bestes 60-Tage-Kontomodell: 15/165 bis Tag 30, 81/165 bis Tag 60 (fair 59/129), 0 verloren.
Die Zusatzpässe gegen A/R0 stammen von 2–3 Markttagen (20.10., 31.07., 25.06.). Geldlauf: Median an den Trader bis Tag 90 = 0 USD.
Vorwärtstest und ATAS-Demo: 0 Trades. Quellen: LUCID_EVAL30_RESULTS.md, LUCID_E60_RESULTS.md, LUCID_MONEY_RESULTS.md.

**OIP (Opening-Impulse-Pullback) und Lucid V3.** OIP-P 34, OIP-D 13 Signale in 448 Sessions. Als Ergänzung zu V1 mehr Pässe, aber nicht
signifikant (kleinstes p 0,069, Holm 1) und am November hängend. Tagesregeln D0–D5 in V3: keine robust besser als V1 original.
Quellen: LUCID_21D_RESULTS.md, LUCID_V3_RESULTS.md.

**Tagesmanagement D1–D10, ST1.** 0 von 77 Vergleichen signifikant. Nur D9 (−2R-Tagesstopp) mit Netto-Plus (+159,68, DD −93), Holm 1;
D9 lebt in der Tagessteuerung weiter. Quelle: DAILY_TRADE_MANAGEMENT_RESULTS.md.

**Lucid-Konten (LucidFlex 50K, Intelligent Trader, Eval30, E60, X30).** Größe, Risikobudget, Consistency-Bremsen, Auszahlungspolitik
und persönlicher Tagesstopp verschieben nur Tempo gegen Verluste. Budgetmodelle R1/R2 bestehen bis Tag 30 schneller, bis Tag 60
nicht öfter und mit 54–55 blockierten Konten. X30-Auswahl scheitert bei 2 Ticks. Kein Signal bestand je in 14 Tagen.
Quellen: LUCIDFLEX_50K_RESULTS.md, LUCIDFLEX_INTELLIGENT_TRADER.md, LUCID_EVAL30_RESULTS.md, LUCID_X30_RESULTS.md.

**Neue Mechanismen (H14 H1–H4, AMT M1–M3, Rauschband).** H14: im Walk-Forward 0 von 8 Monaten freigegeben. M1: 0 Trades (alle Stops
> 25 Punkte), M2/M3 negativ und nicht besser als ihre Kontrollen. Rauschband +1.741,50, aber ohne 3 beste Tage −847,50; im Konto
37 verlorene Konten. Alle verworfen. Quellen: LUCID_H14_RESULTS.md, AMT_IDEAS_RESULTS.md, LUCID_E60_RESULTS.md.

**POI-Momentum und Smart POI.** Preisreaktion an allen POIs vor Kosten ≈ 0 (2.626 Trades, −5.727,28). Momentum+Volumen knapp positiv
(+709,48), bei +1 Tick negativ. Smart POI A–E: 35 von 260 Zellen positiv, alle mit wenigen Trades; beste Zelle ohne 5 beste Tage −253.
Score-Filter verworfen (ρ 0,002). Quellen: POI_MOMENTUM_RULES.md, SMART_POI_RULES.md.

**Smart Orderflow V2 (S2–S4, Regime, Router, Portfolio).** S2/S3/S4 brutto kaum Vorteil; nur S3-Retest +547 bei 1 Tick, −259 bei 2 Ticks.
Regime-Hypothese widerlegt (Router −1.237). Portfolio +1.619 lebt von den V1-Trades. Quelle: SMART_ORDERFLOW_V2_RESULTS.md.

**Scalper (S1–S6, Kombi) und Confluence Scalper.** Alle 35 Scalper-Zellen negativ, Kombi 3.765 Trades −7.917. Confluence H2
(597 Trades, −991) trifft 40/50/60 Ticks vor −40 seltener als die Gewinnschwelle, schon vor Kosten. Quellen: SCALPER_RULES.md,
CONFLUENCE_SCALPER_V1_RESULTS.md.

**POI-Pullback PP1.** Baseline 6.614 Trades −14.725,92; Hauptmodell mit Absorption und Delta 189 Trades −1.190,92 (je Trade schlechter).
Stop im Median 65 bzw. 88 Ticks gegen ein Ziel von 50 Ticks. Quellen: POI_PULLBACK_V1_RESULTS.md, POI_PULLBACK_V1_DIAGNOSE.md.

**Fehlausbruch (Ticks, Kerzen, 1m-Orderflow) und Strategiesuche V2.** Tick-Regel `fehlausbruch-delta-v1`: 10 Trades +149,20 auf einer
Session – Paper-Beobachtung beschlossen, nie fortgesetzt. Kerzen A/B/C (1R/2R): Auswahlregel verfehlt, Schlusszeitraum negativ bzw.
nahe null. OR15-Preisregel +608,50 in-sample, ohne 3 beste Tage negativ. Quellen: STRATEGY_V1_RESULTS.md,
STRATEGY_RESEARCH_V2_RESULTS.md, ORDERFLOW_1M_VARIANTS.md, OR15_FRESH_DAYS_FREEZE.md.

**Proof-Läufe auf generierten Ticks, Engine-Referenzen.** Momentum/DeltaFlow/Fade auf 500-Tick-Bars aus generierten Ticks (NY 26.–30.10.)
sind technische Läufe, kein Edge-Nachweis; Fade (+32.282,82 Summe) wurde nie auf echten Daten nachgeprüft. SMA-Crossover (MES, −524,78)
und Donchian dienen nur der Engine-Prüfung. Quellen: MNQ_NEWYORK_20261026_30_RUNS.md, HANDOFF_CURRENT_STATE.md, QUANT_RESEARCH.md.

## Widersprüche und Unschärfen in den Dokumenten

- **Gebühren in Kontoläufen uneinheitlich:** LucidFlex 50K und Intelligent Trader rechnen mit 0,39 USD/Seite, alle späteren Lucid-Läufe
  mit 0,50 USD/Seite (LUCIDFLEX_50K_RESULTS.md vs. LUCID_EVAL30_FREEZE.md).
- **Gleiche Konfiguration, andere Passzahl:** A · 3 MNQ bis Datenende 184/231 (LUCIDFLEX_50K_RESULTS.md) gegenüber 204/231
  (LUCIDFLEX_INTELLIGENT_TRADER.md, Bestehen nach jedem Trade statt am Tagesende geprüft). Die Ursache ist eine Modelländerung, keine Datenänderung.
- **DLL:** Confluence Scalper: „DLL ist bei LucidFlex aus (0 Treffer)“; alle anderen Kontoläufe: DLL 1.200 an.
- **Namenskollision D3–D5:** DTM-D3 = max. 2 Trades je Session; V3-D3 = ≥ 2 Trades und +2R. „V3“ heißt in ORDERFLOW_1M_VARIANTS.md
  zusätzlich der OR15-Vergleich.
- **Monte-Carlo-Verlustwahrscheinlichkeit V1:** 0,11 % (NY_POC_REACTION_V1.md), 0,2 % (SMART_ORDERFLOW_V2_RESULTS.md), 0,1 % (SCALPER_RULES.md):
  verschiedene Läufe und Methoden, nicht gekennzeichnet.
- **Mehrfachtest V1:** V2-Tabelle „erfüllt alle 7 Kriterien“ (Holm 0,048 über 22 Konfigurationen, Reality Check 0,053), während
  NY_POC_REACTION_V1.md für den Quelllauf Holm 1,0 / Reality Check 0,74 nennt. Beide stimmen, beziehen sich aber auf verschiedene Familien.
- **Research-Zahl vs. V1:** 146 / +4.117,12 (paarweise, POI_MOMENTUM_RULES.md) gegenüber 142 / +3.880,74 (ausführbar). Die Differenz ist
  in NY_POC_REACTION_V1.md vollständig erklärt.
- **Auszahlungs-Lesart:** LUCID_FLEX_VS_PRO.md nannte am 11.12. Szenario B; am 13.12. korrigiert: Geldlauf nutzt Szenario A.
