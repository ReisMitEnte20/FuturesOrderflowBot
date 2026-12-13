# ALPHA-004 – Literatur-Mechanismen auf MNQ (Informationsgehalt zuerst)

Stand: Lauf `2026-12-13T05:26:16Z` · Daten `a43d6e8dba26ad30` · Engine `python-infocontent-1` · Vorregistrierung `2026-12-13T05:14:06Z` (SpecHash `f0bab04681c1230a7e60`, `F:\FOB-Alpha\runs\ALPHA-004\prereg.json`). Code: `research/alpha/infocontent/alpha004_spec.py` (eingefrorene Operationalisierung), `alpha004_mechanisms.py`.

## Ergebnis

**Kein Literatur-Mechanismus überlebt Holm mit erfülltem Kriterium.**

- 37 Mechanismen: Hinweis (nur roh): 2, blocked_by_data: 12, nicht_getestet: 7, verworfen: 16. Familie: 21 Tests (Holm + BH), Versuche insgesamt 27.
- Kein Mechanismus nach Holm bestätigt.
- Nur roh auffällig: M22 (Effekt 76.4941, p roh 0.030588, Holm 0.642352)
- M15 DSR (B/R0, In-Sample): N=15826: 0.0535, N=120: 0.5299 – PBO-Teil blocked_by_data.
- dev (< 2026-09-01) und test (≥ 2026-09-01) sind beide bekannte Forschungshistorie (kein echtes Out-of-Sample).

## Methode (kompakt)

- **Costs:** 1 MNQ; 0,50 USD je Seite (reference/strategy_params.json lucid_fee_per_side_usd) + 1 Tick Slippage je Seite (planned_slippage_ticks) = 2,00 USD = 1,00 Punkt Round Trip; Tick 0,25, Punktwert 2,00 (config/instruments).
- **Causality:** Entscheidung am Schluss einer 1m-Kerze t; Einstieg/Forward-Rendite ab Open der Kerze t+1; Zielkerze muss in derselben Session liegen (sonst verworfen). Sessionweite Werte (Range, POC, Rendite) nur für spätere Sessions. Perzentile/Terzile/Medianwerte nur aus VORHERIGEN Sessions (expandierend bzw. rollierend 20).
- **Inference:** Day-Block-Bootstrap (Tage mit Zurücklegen), B = 10.000, Seed 4004 (+ Testindex). p = Normalapproximation mit Bootstrap-SE, einseitig in der Hypothesenrichtung (t = Effekt / Bootstrap-SE). Exakter Binomialtest nur bei M36 (n sehr klein).
- **Family:** Holm über ALLE 21 Mechanismus-Tests (Liste Tests), zusätzlich Benjamini-Hochberg q berichtet.
- **Split:** dev = Tag < 2026-09-01, test = Tag ≥ 2026-09-01. BEIDE Hälften sind bekannte Forschungshistorie (V1/B/R0 wurden auf allen 448 Sessions entworfen) – der test-Teil ist KEIN echtes Out-of-Sample.
- **Urteile:** bestätigt = alle Pflichttests Holm p < 0,05 und alle Punktkriterien erfüllt; Hinweis = nur roh p < 0,05 in Hypothesenrichtung (bzw. Kriterium ohne inferenziellen Test erfüllt); verworfen = sonst; blocked_by_data = Daten fehlen; nicht_getestet = keine neue prüfbare Regel / unterbestimmt.
- **M13 und M31 formulieren eine erwartete Nullhypothese. Getestet wird der Effekt (Verbesserung); 'verworfen' heißt dort: kein Effekt nachweisbar = konsistent mit der erwarteten Null.**

## Übersicht je Mechanismus

| Id | Mechanismus | n | Effekt (Einheit) | t | p roh | p Holm | q BH | Effekt dev / test | Urteil |
|---|---|---|---|---|---|---|---|---|---|
| M01 | Round-number stop-loss cascade (continuation after crossing) | 668 | -1,1843 (Punkte netto (100er − Kontrolle)) | -0,40 | 0,656 | 1,000 | 1,000 | -0,7522 / -2,3544 | verworfen |
| M02 | Round-number take-profit reversal (approach without cross) | 324 | -6,3396 (Punkte netto (100er − Kontrolle)) | -1,47 | 0,930 | 1,000 | 1,000 | -7,9311 / -1,1000 | verworfen |
| M03 | Illiquidity-conditioned early-session momentum | 79 | -0,0696 (Trefferquote − 0,5 (oberes λ-Terzil)) | -1,25 | 0,894 | 1,000 | 1,000 | -0,0968 / 0,0294 | verworfen |
| M04 | European-open drift in index futures | 228 | 3,4836 (Punkte (London 08:00→09:30)) | 0,63 | 0,265 | 1,000 | 1,000 | 4,3338 / 1,1557 | verworfen |
| M05 | Cross-session momentum London -> New York | 215 | -0,0395 (Trefferquote − 0,5) | -1,17 | 0,878 | 1,000 | 1,000 | -0,0750 / 0,0636 | verworfen |
| M06 | Flow toxicity (VPIN) as short-term volatility predictor | 25047 | -8,7833 (Punkte zusätzliche 30-min-Range (oberes VPIN-Quintil, kontrolliert)) | -4,63 | 1,000 | 1,000 | 1,000 | -7,6087 / -11,4706 | verworfen |
| M07 | Price-impact residual: thin-liquidity continuation | 324 | -4,3318 (Punkte netto je Ereignis (5 min)) | -2,01 | 0,978 | 1,000 | 1,000 | -3,8041 / -5,9684 | verworfen |
| M08 | Post-release price-pressure reversal (10:00 ET releases) | – | – | – | – | – | – | – | blocked_by_data |
| M09 | Relative-volume regime for opening trend persistence | 2 | 0,0000 (Trefferquote − 0,5 (RVOL ≥ 1,5)) | 0,00 | 0,500 | 1,000 | 1,000 | – / 0,0000 | verworfen |
| M10 | Same-slot periodicity of returns | 2248 | -0,5214 (Steigung (bp heute je bp 20-Tage-Slotmittel)) | -2,93 | 0,998 | 1,000 | 1,000 | -0,4249 / -0,7821 | verworfen |
| M11 | Time-of-day volatility normalization | 169 | 0,0187 (Varianz der Stop-out-Quoten (fest − skaliert)) | 1,25 | 0,105 | 1,000 | 0,761 | 0,0541 / -0,0079 | verworfen |
| M12 | Drawdown-floor proportional sizing | – | – | – | – | – | – | – | Hinweis (nur roh) |
| M13 | Volatility-managed position sizing | 201 | -0,2697 (Sharpe-Differenz (annualisiert, skaliert − fest)) | -0,68 | 0,751 | 1,000 | 1,000 | -0,6952 / 0,5594 | verworfen |
| M14 | Stop-loss value requires momentum | 172 | 0,0799 (USD je Trade in vorhergesagter Richtung) | 0,03 | 0,490 | 1,000 | 1,000 | 1,3430 / -2,9167 | verworfen |
| M15 | Multiple-testing control of our strategy search (PBO/DSR/SPA) | – | – | – | – | – | – | – | blocked_by_data |
| M16 | Post-publication decay of anomalies | – | – | – | – | – | – | – | blocked_by_data |
| M17 | Opening range breakout / opening drive | – | – | – | – | – | – | – | nicht_getestet |
| M18 | Noise-band intraday momentum | – | – | – | – | – | – | – | nicht_getestet |
| M19 | VWAP trend state | – | – | – | – | – | – | – | nicht_getestet |
| M20 | Dealer gamma hedging momentum/reversal | – | – | – | – | – | – | – | blocked_by_data |
| M21 | FOMC-cycle and pre-FOMC equity returns | – | – | – | – | – | – | – | blocked_by_data |
| M22 | Turn-of-month / dash-for-cash | 220 | 76,4941 (Punkte NY-Morgen (TOM − übrige)) | 1,87 | 0,031 | 0,642 | 0,642 | 72,6983 / 85,0692 | Hinweis (nur roh) |
| M23 | End-of-day momentum and reversal | – | – | – | – | – | – | – | blocked_by_data |
| M24 | High open reverses in the first hour | – | – | – | – | – | – | – | nicht_getestet |
| M25 | Liquidity-void revisits | 1010 | -0,0178 (Revisit-Quote Leere − Kontrolle (Anteil)) | -1,14 | 0,872 | 1,000 | 1,000 | -0,0223 / -0,0069 | verworfen |
| M26 | Hidden liquidity / absorption | – | – | – | – | – | – | – | nicht_getestet |
| M27 | Support/resistance as liquidity depth | – | – | – | – | – | – | – | nicht_getestet |
| M28 | Probability of informed trading | – | – | – | – | – | – | – | blocked_by_data |
| M29 | Macro-release volatility window as risk filter | – | – | – | – | – | – | – | blocked_by_data |
| M30 | Monthly time-series momentum | – | – | – | – | – | – | – | blocked_by_data |
| M31 | Meta-labeling of primary signals | 142 | 0,0606 (OOS-AUC − 0,5) | – | 0,109 | 1,000 | 0,761 | 0,0215 / 0,1005 | verworfen |
| M32 | Optimal exits from OU calibration | – | – | – | – | – | – | – | nicht_getestet |
| M33 | Futures lead price discovery | – | – | – | – | – | – | – | blocked_by_data |
| M34 | Implied-volatility band reversion | 41 | -34,2561 (Punkte netto je Fade (30 min)) | -1,79 | 0,963 | 1,000 | 1,000 | -19,3125 / -55,3529 | verworfen |
| M35 | Passive vs aggressive entry | – | – | – | – | – | – | – | blocked_by_data |
| M36 | Gap/volume/volatility day classifier with peak giveback | 1 | -0,5000 (Giveback-Quote − 0,5) | – | 1,000 | 1,000 | 1,000 | – / -0,5000 | verworfen |
| M37 | Event-free Friday ORB | – | – | – | – | – | – | – | blocked_by_data |

## Alle Tests der Familie

| Test | Pflicht | n | Effekt | t | p roh | p Holm | q BH | n dev / test | Kriterien | Details |
|---|---|---|---|---|---|---|---|---|---|---|
| M01.T1 | ja | 668 | -1,1843 | -0,40 | 0,656 | 1,000 | 1,000 | 489 / 179 | Effekt ≥ 3.0 Pkt: ✗; t ≥ 3: ✗ | nTreat=192, nControl=476, meanNetTreat=-1.035, meanNetControl=0.149, netUsdPerTradeTreat=-2.07 |
| M02.T1 | ja | 324 | -6,3396 | -1,47 | 0,930 | 1,000 | 1,000 | 244 / 80 | Effekt ≥ 2.0 Pkt: ✗ | nTreat=69, nControl=255, meanNetTreat=-10.174, meanNetControl=-3.834, netUsdPerTradeTreat=-20.35 |
| M03.T1 | ja | 79 | -0,0696 | -1,25 | 0,894 | 1,000 | 1,000 | 62 / 17 | Treffer oben ≥ 56 %: ✗; Netto-Mittel oben > 0: ✗; unten 47–53 %: ✗ | nTop=79, hitTop=0.4304, netTopPts=-19.538, nBottom=62, hitBottom=0.5484, netBottomPts=-5.06 |
| M04.T1 | ja | 228 | 3,4836 | 0,63 | 0,265 | 1,000 | 1,000 | 167 / 61 | t > 2: ✗ | n=228, meanPts=3.484 |
| M04.T2 | ja | 139 | -16,5652 | -1,15 | 0,875 | 1,000 | 1,000 | 93 / 46 | Effekt > 0: ✗ | nBottom=74, nTop=65, meanAfterBottom=-10.696, meanAfterTop=5.869 |
| M05.T1 | ja | 215 | -0,0395 | -1,17 | 0,878 | 1,000 | 1,000 | 160 / 55 | Treffer ≥ 55 %: ✗; Netto-Mittel > 0: ✗ | n=215, hit=0.4605, netPts=-9.044 |
| M05.T2 | Zusatz | 197 | -0,0437 | -0,61 | 0,728 | 1,000 | 1,000 | 142 / 55 | Differenz > 0: ✗ | nHigh=103, nLow=94, hitHigh=0.4563, hitLow=0.5 |
| M06.T1 | ja | 25047 | -8,7833 | -4,63 | 1,000 | 1,000 | 1,000 | 17666 / 7381 | t(b) > 3: ✗ | nMinutes=25047, shareTop=0.1646, meanRangeTop=49.741, meanRangeOther=65.502 |
| M06.T2 | ja | 18006 | -9,3770 | -2,49 | 0,994 | 1,000 | 1,000 | 12910 / 5096 | t(b) > 3: ✗ | nMinutes=18006, shareTop=0.1695, meanRangeTop=97.669, meanRangeOther=134.847 |
| M07.T1 | ja | 324 | -4,3318 | -2,01 | 0,978 | 1,000 | 1,000 | 245 / 79 | Netto-Mittel > 0: ✗ | nEvents=324, netUsdPerTrade=-8.66 |
| M09.T1 | ja | 2 | 0,0000 | 0,00 | 0,500 | 1,000 | 1,000 | 0 / 2 | Treffer RVOL≥1,5 ≥ 56 %: ✗; Treffer RVOL≤0,8 ≤ 52 %: ✓ | nHigh=2, hitHigh=0.5, netHighPts=37.875, nLow=20, hitLow=0.35, netLowPts=-57.487 |
| M09.T2 | Zusatz | 22 | 0,1500 | 0,38 | 0,352 | 1,000 | 1,000 | 12 / 10 | Differenz > 0: ✓ | nHigh=2, hitHigh=0.5, netHighPts=37.875, nLow=20, hitLow=0.35, netLowPts=-57.487 |
| M10.T1 | ja | 2248 | -0,5214 | -2,93 | 0,998 | 1,000 | 1,000 | 1602 / 646 | b > 0: ✗; t > 3: ✗ | nSlots=2248 |
| M11.T1 | ja | 169 | 0,0187 | 1,25 | 0,105 | 1,000 | 0,761 | 114 / 55 | Var(skaliert) < Var(fest): ✓ | nTrades=169, fixedStopPts=33.235, netUsdFixed=6.99, netUsdScaled=23.98 |
| M13.T1 | ja | 201 | -0,2697 | -0,68 | 0,751 | 1,000 | 1,000 | 140 / 61 | (erwartete Null) keine Verbesserung: ✓ | days=201, sharpeFixed=2.711, sharpeScaled=2.441, meanWeight=1.207 |
| M14.T1 | ja | 172 | 0,0799 | 0,03 | 0,490 | 1,000 | 1,000 | 121 / 51 | Vorzeichen(ΔErwartung) = Vorzeichen(ACF): ✓ | nTrades=172, acfMean=0.0179, netOrigUsd=25.5, netTightUsd=25.58, reproducedVsReference=172 |
| M22.T1 | ja | 220 | 76,4941 | 1,87 | 0,031 | 0,642 | 0,642 | 164 / 56 | Effekt > 0: ✓ | nTOM=39, nOther=181 |
| M25.T1 | ja | 1010 | -0,0178 | -1,14 | 0,872 | 1,000 | 1,000 | 719 / 291 | Effekt ≥ 10 pp: ✗ | nVoids=1010, revisitVoid=0.8792, revisitControl=0.897, medianVoidTicks=11.0 |
| M31.T1 | ja | 142 | 0,0606 | – | 0,109 | 1,000 | 0,761 | 87 / 55 | (erwartete Null) AUC ≤ 0,55: ✗ | nOOS=142, auc=0.5606, baseRate=0.4577 |
| M34.T1 | ja | 41 | -34,2561 | -1,79 | 0,963 | 1,000 | 1,000 | 24 / 17 | Rückkehr ≥ 60 %: ✗; Netto-Fade > 0: ✗ | nBreaches=41, revertRate=0.0488, netUsdPerTrade=-68.51 |
| M36.T1 | ja | 1 | -0,5000 | – | 1,000 | 1,000 | 1,000 | 0 / 1 | Quote ≥ 70 %: ✗ | nDays=1, hits=0 |

## Regeln und Anmerkungen je Mechanismus

Regeltext = `proposed_mnq_hypothesis` aus `research/alpha/papers/mechanisms.json` (wörtlich, englisch; als Daten behandelt). Operationalisierung: siehe `prereg.json` → `Mechanisms[].Tests[].test`.

**M01 – Round-number stop-loss cascade (continuation after crossing)** · Urteil: *verworfen*  
Regel: NY 09:45-11:40 ET and London 08:15-10:45: at the first 1-min close beyond an MNQ 100-point multiple in the session, with ask share of that minute's volume >= 0.60 (long) or <= 0.40 (short), the 10-min forward return in the crossing direction exceeds that of first crosses of control levels offset by 25/50 points by >= 3 points net of 1 tick slippage per side and configured fees; rejected if the difference is <= 0 or t < 3.  
Ergebnis: M01.T1: n 668, Effekt -1,1843, p roh 0,656, Holm 1,000, Kriterien Effekt ≥ 3.0 Pkt ✗, t ≥ 3 ✗

**M02 – Round-number take-profit reversal (approach without cross)** · Urteil: *verworfen*  
Regel: Same windows: first touch of a 100-point multiple (high/low within 2 ticks, no 1-min close beyond) is followed within 10 min by a move away from the level whose mean exceeds that of matched control levels by >= 2 points net; rejected otherwise.  
Ergebnis: M02.T1: n 324, Effekt -6,3396, p roh 0,930, Holm 1,000, Kriterien Effekt ≥ 2.0 Pkt ✗

**M03 – Illiquidity-conditioned early-session momentum** · Urteil: *verworfen*  
Regel: Estimate lambda = slope of 1-min price change on 1-min footprint delta over 09:30-10:00 ET. On days in the top tercile of lambda (terciles from prior days only), sign(10:00 price - 09:30 open) predicts sign(12:00 - 10:00) with hit rate >= 56% and positive net mean; bottom tercile shows no predictability (50 +/- 3%). Partly overlaps our opening-impulse work.  
Ergebnis: M03.T1: n 79, Effekt -0,0696, p roh 0,894, Holm 1,000, Kriterien Treffer oben ≥ 56 % ✗, Netto-Mittel oben > 0 ✗, unten 47–53 % ✗

**M04 – European-open drift in index futures** · Urteil: *verworfen*  
Regel: Mean MNQ return 08:00->09:30 London time is > 0 over the 2026 sessions (t > 2), and is larger after a prior-day NY 09:30-12:00 return in the bottom tercile than after the top tercile (asymmetric reversal).  
Ergebnis: M04.T1: n 228, Effekt 3,4836, p roh 0,265, Holm 1,000, Kriterien t > 2 ✗ · M04.T2: n 139, Effekt -16,5652, p roh 0,875, Holm 1,000, Kriterien Effekt > 0 ✗

**M05 – Cross-session momentum London -> New York** · Urteil: *verworfen*  
Regel: sign(London 08:00-11:00 return) predicts sign(NY 09:30-10:30 ET return) with hit rate >= 55% and positive net mean; stronger when London range > 20-session median. Note: our M1 London-inventory reversal variant was already rejected.  
Ergebnis: M05.T1: n 215, Effekt -0,0395, p roh 0,878, Holm 1,000, Kriterien Treffer ≥ 55 % ✗, Netto-Mittel > 0 ✗ · M05.T2: n 197, Effekt -0,0437, p roh 0,728, Holm 1,000, Kriterien Differenz > 0 ✗

**M06 – Flow toxicity (VPIN) as short-term volatility predictor** · Urteil: *verworfen*  
Regel: VPIN (volume buckets of 1/50 of trailing 20-session window volume, 50-bucket window) in its top quintile predicts higher next-30-min high-low range in both windows, with the coefficient significant (t > 3) after controlling for trailing 30-min volume and range; if not, treat VPIN as mechanical (Andersen-Bondarenko).  
Ergebnis: M06.T1: n 25047, Effekt -8,7833, p roh 1,000, Holm 1,000, Kriterien t(b) > 3 ✗ · M06.T2: n 18006, Effekt -9,3770, p roh 0,994, Holm 1,000, Kriterien t(b) > 3 ✗

**M07 – Price-impact residual: thin-liquidity continuation** · Urteil: *verworfen*  
Regel: NY 09:45-11:40: regress 1-min price change on 1-min delta over the trailing 60 min; minutes with standardized residual > +2 in the direction of delta show positive mean 5-min continuation net of 1 tick per side; residual < -2 (absorption) is excluded as already studied.  
Ergebnis: M07.T1: n 324, Effekt -4,3318, p roh 0,978, Holm 1,000, Kriterien Netto-Mittel > 0 ✗

**M08 – Post-release price-pressure reversal (10:00 ET releases)** · Urteil: *blocked_by_data*  
Regel: On 10:00 ET scheduled-release days, if \|10:00-10:05 return\| > 2x its 20-day median and the 10:00-10:05 delta has the same sign, the 10:05-11:00 return is opposite in sign with mean retracement >= 25% of the initial move; rejected if mean retracement <= 0.  
Ergebnis: Kein Kalender der 10:00-ET-Veröffentlichungen im Export.

**M09 – Relative-volume regime for opening trend persistence** · Urteil: *verworfen*  
Regel: RVOL = volume 09:30-09:45 / median of the same window over prior 20 sessions. On RVOL >= 1.5 days sign(09:45 - 09:30) predicts sign(12:00 - 09:45) with hit rate >= 56%; on RVOL <= 0.8 days <= 52%. Overlaps opening-impulse work; test only as a filter.  
Ergebnis: M09.T1: n 2, Effekt 0,0000, p roh 0,500, Holm 1,000, Kriterien Treffer RVOL≥1,5 ≥ 56 % ✗, Treffer RVOL≤0,8 ≤ 52 % ✓ · M09.T2: n 22, Effekt 0,1500, p roh 0,352, Holm 1,000, Kriterien Differenz > 0 ✓

**M10 – Same-slot periodicity of returns** · Urteil: *verworfen*  
Regel: Pooled over NY 09:30-12:00 and London 08:00-11:00 30-min slots, today's slot return regresses positively on the slot's mean return over the prior 20 sessions (slope > 0, t > 3).  
Ergebnis: M10.T1: n 2248, Effekt -0,5214, p roh 0,998, Holm 1,000, Kriterien b > 0 ✗, t > 3 ✗

**M11 – Time-of-day volatility normalization** · Urteil: *verworfen*  
Regel: Stops scaled by the median 1-min range for that minute of session (prior 20 sessions) reduce variance of stop-out frequency across the morning vs fixed-point stops at equal average risk on existing strategy trades.  
Ergebnis: M11.T1: n 169, Effekt 0,0187, p roh 0,105, Holm 1,000, Kriterien Var(skaliert) < Var(fest) ✓

**M12 – Drawdown-floor proportional sizing** · Urteil: *Hinweis (nur roh)*  
Regel: For B/R0 over 448 sessions with a trailing-drawdown account, sizing proportional to (equity - floor) lowers block-bootstrap probability of breaching the floor vs fixed 3 MNQ at equal mean P&L.  
Ergebnis: P(Floor-Bruch) fest 3 MNQ 0,0876 vs. proportional 0,0000 bei gleichem mittleren End-PnL 12362,7 USD (k = 0,4318). Fraktionale Größe ∝ (Equity − Floor) kann den Floor konstruktionsbedingt kaum brechen (Größe → 0 am Floor); mechanisch, kein Alpha. Tages-EOD-Sicht, keine Intraday-Drawdowns. · Kein inferenzieller Test (Simulationseigenschaft), nicht in Holm-Familie; mechanisch.

**M13 – Volatility-managed position sizing** · Urteil: *verworfen*  
Regel: Scaling B/R0 size by inverse trailing 20-session morning variance does not improve walk-forward Sharpe (expected null).  
Ergebnis: M13.T1: n 201, Effekt -0,2697, p roh 0,751, Holm 1,000, Kriterien (erwartete Null) keine Verbesserung ✓ · Erwartete Null: 'verworfen' = kein Effekt nachweisbar (konsistent mit mechanisms.json).

**M14 – Stop-loss value requires momentum** · Urteil: *verworfen*  
Regel: If lag-1..5 autocorrelation of post-entry 1-min returns is <= 0 for a strategy, tightening its stop lowers expectancy; if > 0, it raises it.  
Ergebnis: M14.T1: n 172, Effekt 0,0799, p roh 0,490, Holm 1,000, Kriterien Vorzeichen(ΔErwartung) = Vorzeichen(ACF) ✓

**M15 – Multiple-testing control of our strategy search (PBO/DSR/SPA)** · Urteil: *blocked_by_data*  
Regel: Applying CSCV to all logged variants yields PBO > 0.5 for the rejected families (ORB, noise band) and gives B/R0 a deflated Sharpe that must exceed 0.95 given the real trial count; otherwise treat B/R0 as unconfirmed.  
Ergebnis: B/R0 Tages-Sharpe 0,1747 (annualisiert 2,77), Schiefe 2,56, Kurtosis 15,47; DSR N=15826: 0,0535, N=120: 0,5299 (Schwelle 0,95 nicht erreicht). B/R0 wurde auf genau diesen Daten entworfen → In-Sample-DSR, optimistisch. PBO/CSCV: blocked_by_data. · PBO/CSCV blocked_by_data; DSR-Teil berechnet (siehe details).

**M16 – Post-publication decay of anomalies** · Urteil: *blocked_by_data*  
Regel: Any published intraday effect replicated on MNQ 2026 data should show at most ~40-75% of the originally reported effect; larger replications warrant suspicion of lookahead.  
Ergebnis: Keine strukturierten, einheitengleichen Literatur-Effektgrößen im Export (library.jsonl enthält keine vergleichbaren Zahlen).

**M17 – Opening range breakout / opening drive** · Urteil: *nicht_getestet*  
Regel: Already studied (OIP, V2 breakout, OR15 failure): no ORB variant on 448 sessions clears a deflated Sharpe of 0.95.  
Ergebnis: Regel verweist auf abgeschlossene ORB-Studien (OIP, V2 breakout, OR15 failure); keine neue prüfbare Regel.

**M18 – Noise-band intraday momentum** · Urteil: *nicht_getestet*  
Regel: Already studied and rejected (noise band, adaptive breakout).  
Ergebnis: Verweis auf abgeschlossene Noise-Band-Studie.

**M19 – VWAP trend state** · Urteil: *nicht_getestet*  
Regel: Already studied (VWAP POIs, M2 VWAP band rejected).  
Ergebnis: Verweis auf abgeschlossene VWAP-Studien.

**M20 – Dealer gamma hedging momentum/reversal** · Urteil: *blocked_by_data*  
Regel: Not testable without options data; a proxy via 0DTE-era subperiods is confounded.  
Ergebnis: Keine Optionsdaten (Open Interest/Gamma je Strike).

**M21 – FOMC-cycle and pre-FOMC equity returns** · Urteil: *blocked_by_data*  
Regel: NY 09:30-12:00 mean return in even FOMC-cycle weeks exceeds odd weeks (low power with ~8 cycles; exploratory only).  
Ergebnis: Kein FOMC-Kalender im Export.

**M22 – Turn-of-month / dash-for-cash** · Urteil: *Hinweis (nur roh)*  
Regel: NY-morning returns from the last trading day of the month to day +3 exceed other days (very low power, exploratory).  
Ergebnis: M22.T1: n 220, Effekt 76,4941, p roh 0,031, Holm 0,642, Kriterien Effekt > 0 ✓

**M23 – End-of-day momentum and reversal** · Urteil: *blocked_by_data*  
Regel: Not testable: our NY window ends 12:00 ET.  
Ergebnis: NY-Fenster endet 12:00 ET, letzte 30 min RTH fehlen.

**M24 – High open reverses in the first hour** · Urteil: *nicht_getestet*  
Regel: Related to our rejected M1 (London-inventory correction); not repeated.  
Ergebnis: Verweis auf verworfene M1-Studie; ausdrücklich 'not repeated'.

**M25 – Liquidity-void revisits** · Urteil: *verworfen*  
Regel: After a 1-3 min NY-morning impulse leaving >= 8 consecutive price levels with < 10% of session median volume per level, price revisits the void midpoint within 60 min at a rate >= 10 percentage points above matched random levels at equal distance.  
Ergebnis: M25.T1: n 1010, Effekt -0,0178, p roh 0,872, Holm 1,000, Kriterien Effekt ≥ 10 pp ✗

**M26 – Hidden liquidity / absorption** · Urteil: *nicht_getestet*  
Regel: Already studied (absorption, delta-flip pullbacks).  
Ergebnis: Verweis auf abgeschlossene Absorptionsstudien.

**M27 – Support/resistance as liquidity depth** · Urteil: *nicht_getestet*  
Regel: Volume-node/POC proxies already studied (NY POC reaction, Smart POI).  
Ergebnis: Verweis auf abgeschlossene POC-/Volumenknoten-Studien.

**M28 – Probability of informed trading** · Urteil: *blocked_by_data*  
Regel: PIN on MNQ minute data is exploratory; low expected value.  
Ergebnis: Keine vorzeichenbehafteten Trade-Anzahlen (Footprint: Trades je Preis ohne Seite; nur Volumen ist signiert).

**M29 – Macro-release volatility window as risk filter** · Urteil: *blocked_by_data*  
Regel: Skipping entries 09:58-10:15 ET on 10:00-release days reduces B/R0 loss-tail (5% worst trades) without reducing mean P&L.  
Ergebnis: Kein Kalender der Makro-Veröffentlichungen im Export.

**M30 – Monthly time-series momentum** · Urteil: *blocked_by_data*  
Regel: Not testable with 11 months of partial sessions.  
Ergebnis: Keine lange Tageshistorie (11 Monate, nur zwei Session-Fenster).

**M31 – Meta-labeling of primary signals** · Urteil: *verworfen*  
Regel: A purged walk-forward meta-label model on B/R0 signals does not exceed AUC 0.55 out of sample (expected null).  
Ergebnis: M31.T1: n 142, Effekt 0,0606, p roh 0,109, Holm 1,000, Kriterien (erwartete Null) AUC ≤ 0,55 ✗ · Erwartete Null: 'verworfen' = kein Effekt nachweisbar (konsistent mit mechanisms.json).

**M32 – Optimal exits from OU calibration** · Urteil: *nicht_getestet*  
Regel: If 1-min MNQ deviations from session VWAP have OU half-life < 30 min, OTR-derived exits match or beat grid-searched exits out of sample.  
Ergebnis: Halbwertszeit beschreibend (London 54.2 min, NewYork 54.4 min); Prämisse 'Halbwertszeit < 30 min' NICHT erfüllt. Exit-Vergleich ohne Einstiegsregel unterbestimmt.

**M33 – Futures lead price discovery** · Urteil: *blocked_by_data*  
Regel: Not testable (no ETF data); supports focusing on futures order flow.  
Ergebnis: Keine ETF-/Kassaindex-Daten.

**M34 – Implied-volatility band reversion** · Urteil: *verworfen*  
Regel: Using a band = open +/- 1x trailing 20-session median NY-morning range, breaches before 11:00 ET revert to the open by 12:00 in >= 60% of cases with positive net 30-min fade P&L (related to rejected M2).  
Ergebnis: M34.T1: n 41, Effekt -34,2561, p roh 0,963, Holm 1,000, Kriterien Rückkehr ≥ 60 % ✗, Netto-Fade > 0 ✗

**M35 – Passive vs aggressive entry** · Urteil: *blocked_by_data*  
Regel: Limit entries at signal price (fill only if footprint shows >= 2x queue-size proxy traded through) raise B/R0 net expectancy vs market entries after accounting for missed trades.  
Ergebnis: Keine Orderbuch-/Queue-Daten; 'queue-size proxy' ohne Buch nicht definierbar.

**M36 – Gap/volume/volatility day classifier with peak giveback** · Urteil: *verworfen*  
Regel: Days with \|NY open - London close\|, \|09:30-10:00 return\| and first-minute RVOL all in their top decile (expanding) show giveback from the 09:30-12:00 extreme of > 50% of the morning range in >= 70% of cases.  
Ergebnis: M36.T1: n 1, Effekt -0,5000, p roh 1,000, Holm 1,000, Kriterien Quote ≥ 70 % ✗

**M37 – Event-free Friday ORB** · Urteil: *blocked_by_data*  
Regel: ORB family already studied; Friday subset has too few trades (~40) in 2026 for a meaningful test.  
Ergebnis: Kein Ereigniskalender; laut mechanisms.json ohnehin zu wenige Trades.

## Auffällig in Gegenrichtung (nur explorativ, nicht Teil einer Hypothese)

Diese Effekte gehen deutlich **gegen** die vorregistrierte Richtung. Sie sind keine Bestätigung von irgendetwas; eine Umkehr-Hypothese bräuchte eine eigene Vorregistrierung und neue Daten.

- M06.T1: Effekt -8,7833 (Punkte zusätzliche 30-min-Range (oberes VPIN-Quintil, kontrolliert)), t = -4,63, dev -7,6087 / test -11,4706.
- M06.T2: Effekt -9,3770 (Punkte zusätzliche 30-min-Range (oberes VPIN-Quintil, kontrolliert)), t = -2,49, dev -10,4023 / test -11,7837.
- M07.T1: Effekt -4,3318 (Punkte netto je Ereignis (5 min)), t = -2,01, dev -3,8041 / test -5,9684.
- M10.T1: Effekt -0,5214 (Steigung (bp heute je bp 20-Tage-Slotmittel)), t = -2,93, dev -0,4249 / test -0,7821.

## Grenzen

- Nur 1m-Kerzen + 1m-Footprint, zwei Session-Fenster, 11 Monate (448 Sessions); NY fehlt an 6 Lückentagen.
- dev/test sind beide bekannte Forschungshistorie; B/R0 (M11–M15, M31) wurde auf genau diesen Daten entworfen.
- Kleine n: M09 (RVOL ≥ 1,5: n = 2), M36 (n = 1), M34 (n = 41) – dort ist kein Urteil mit Power möglich; die Kriterien bleiben trotzdem unverändert wie vorregistriert.
- Kalenderabhängige Mechanismen (M08, M21, M29, M37) sind blockiert, weil kein Kalender im Export liegt; ein Kalender wurde bewusst nicht aus dem Gedächtnis ergänzt.
