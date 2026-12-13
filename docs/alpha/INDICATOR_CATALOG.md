# Indikator-Katalog und Informationsgehalt (ALPHA-007)

Stand: Lauf `2026-12-13T05:25:57Z` · Daten `a43d6e8dba26ad30` · Engine `python-infocontent-1` · Vorregistrierung `2026-12-13T05:16:06Z` (SpecHash `1692a4bdfc20777d01b0`). Code: `research/alpha/infocontent/` (`features.py`, `alpha007_indicators.py`). Ergebnis-JSON nur lokal unter `F:\FOB-Alpha\runs\ALPHA-007\`.

## Ergebnis in einem Satz

**Kein Merkmal überlebt Holm über 270 Tests.** 270 vorregistrierte Tests; roh p < 0,05: 12 (bei 270 Tests erwartet ≈ 14 durch Zufall); BH q < 0,05: 0; Holm p < 0,05: 0. Das größte |IC| liegt bei ≈ 0,05 – keiner der 46 Indikatoren hat auf unseren Daten belastbaren, korrekturfesten Informationsgehalt für 5/15/30-min-Forward-Renditen.

## Methode (kompakt)

- Merkmal zum **Schluss** der 1m-Kerze t (nur Daten bis t und frühere Sessions); Forward-Rendite ln(Schluss_t+h / **Open_t+1**), h ∈ {5, 15, 30} min, nur innerhalb derselben Session (keine Überlappung über Sessions).
- Rank-IC = Spearman gepoolt über alle Minuten einer Session-Art (London bzw. New York) und alle Tage.
- p zweiseitig aus Day-Block-Bootstrap-SE (B = 5000, Seed 7007), Tage als Blöcke (überlappende Forward-Fenster innerhalb eines Tages bleiben zusammen). Holm und BH über die **ganze Familie** (270 = Merkmale × Horizonte × Sessions).
- dev = vor 2026-09-01, test = ab 2026-09-01. **Beide Hälften sind bekannte Forschungshistorie** – kein echtes Out-of-Sample.
- Nicht verwendet, weil nicht vorhanden: Orderbuch/DOM, Optionen/Gamma, Ganztagsdaten, Tick-Reihenfolge. 11 NY-Sessions haben einzelne fehlende Minuten (Merkmale/Renditen dort NaN, nicht aufgefüllt).

## Katalog (exakte kausale Definitionen)

| Id | Name | Gruppe | Sessions | Definition (Wert zum Schluss der Kerze t) |
|---|---|---|---|---|
| F01 | `ret1` | Preis | beide | ln(Schluss_t / Schluss_t−1) |
| F02 | `ret5` | Preis | beide | ln(Schluss_t / Schluss_t−5) |
| F03 | `ret15` | Preis | beide | ln(Schluss_t / Schluss_t−15) |
| F04 | `ret30` | Preis | beide | ln(Schluss_t / Schluss_t−30) |
| F05 | `ret_sess` | Preis | beide | ln(Schluss_t / Open der ersten Sessionkerze) |
| F06 | `mom15_voladj` | Preis | beide | ret15 / rv15 |
| F07 | `clv` | Preis | beide | (Schluss−Tief)/(Hoch−Tief) − 0,5 der Kerze t (0 bei Hoch=Tief) |
| F08 | `wick_imb` | Preis | beide | [(min(O,C)−Tief) − (Hoch−max(O,C))]/(Hoch−Tief): unterer minus oberer Docht |
| F09 | `delta_norm` | Orderflow | beide | fp_delta_t / fp_volume_t (= 2·Ask-Anteil − 1) |
| F10 | `delta_raw` | Orderflow | beide | fp_delta_t (Kontrakte) |
| F11 | `delta_z30` | Orderflow | beide | (delta_t − Mittel delta t−29…t)/SD (Session, ≥ 10 Kerzen) |
| F12 | `cvd5_norm` | Orderflow | beide | Σ delta / Σ Volumen über t−4…t |
| F13 | `cvd15_norm` | Orderflow | beide | Σ delta / Σ Volumen über t−14…t |
| F14 | `cvd_slope5` | Orderflow | beide | OLS-Steigung des kumulierten Session-Deltas über t−4…t (Kontrakte/min) |
| F15 | `cvd_slope15` | Orderflow | beide | OLS-Steigung des kumulierten Session-Deltas über t−14…t |
| F16 | `cvd_sess_norm` | Orderflow | beide | kumuliertes Session-Delta / kumuliertes Session-Volumen bis t |
| F17 | `div5` | Orderflow | beide | Delta-Divergenz: sign(cvd5) falls sign(ret5) ≠ sign(cvd5) (beide ≠ 0), sonst 0 |
| F18 | `div15` | Orderflow | beide | wie div5 mit 15 Kerzen |
| F19 | `stack_net` | Footprint | beide | Anzahl Stacked-Buy- minus Stacked-Sell-Imbalances in Kerze t: ≥ 3 aufeinanderfolgende Preislevel mit Ask(p) ≥ 3·max(Bid(p−1 Tick),1) bzw. Bid(p) ≥ 3·max(Ask(p+1 Tick),1) (diagonal) |
| F20 | `stack_net5` | Footprint | beide | Σ stack_net über t−4…t |
| F21 | `absorb` | Footprint | beide | Absorptions-Proxy: Volumenanteil der 2 untersten Level · CLV01 − Volumenanteil der 2 obersten Level · (1 − CLV01), CLV01 = (C−L)/(H−L) |
| F22 | `absorb_eff` | Footprint | beide | absorb · (1 − min(Range_t/ATR14, 1)) (viel Volumen am Extrem, wenig Fortschritt) |
| F23 | `bar_poc_pos` | Footprint | beide | (Preis mit max. Volumen in Kerze t − Tief)/(Hoch−Tief) − 0,5 |
| F24 | `lambda30` | Orderflow | beide | OLS-Steigung Preisänderung auf delta über t−29…t (Punkte je 1.000 Kontrakte) |
| F25 | `avg_trade_size` | Orderflow | beide | fp_volume_t / fp_trades_t |
| F26 | `ats_z30` | Orderflow | beide | z-Score von avg_trade_size über t−29…t (Session, ≥ 10) |
| F27 | `vol_z_tod` | Volumen | beide | (Volumen_t − Mittel)/SD derselben Sessionminute der 20 vorherigen Sessions (≥ 10) |
| F28 | `trades_z_tod` | Volumen | beide | wie vol_z_tod für fp_trades |
| F29 | `range_z_tod` | Volatilität | beide | wie vol_z_tod für Hoch−Tief |
| F30 | `atr14` | Volatilität | beide | Mittel True Range über t−13…t (Session, ≥ 5 Kerzen; erste Kerze H−L) |
| F31 | `rv15` | Volatilität | beide | sqrt(Σ ret1² über t−14…t) |
| F32 | `rv_ratio` | Volatilität | beide | (Σ ret1²/5 über t−4…t) / (Σ ret1²/30 über t−29…t) |
| F33 | `vwap_dist_atr` | Level | beide | (Schluss − Session-VWAP aus Footprint bis t)/ATR14 |
| F34 | `sess_poc_dist_atr` | Level | beide | (Schluss − entwickelnder Session-POC bis t, Raster 0,25, Gleichstand tiefer)/ATR14 |
| F35 | `prev_ny_poc_dist_atr` | Level | beide | (Schluss − Mitte der Vortags-NY-POC-Zone aus sessions.parquet)/ATR14 |
| F36 | `prev_ny_hi_dist_atr` | Level | beide | (Schluss − Hoch der letzten vorherigen NY-Session)/ATR14 |
| F37 | `prev_ny_lo_dist_atr` | Level | beide | (Schluss − Tief der letzten vorherigen NY-Session)/ATR14 |
| F38 | `or_pos` | Level | beide | (Schluss − OR-Tief)/(OR-Hoch − OR-Tief), OR = erste 15 Kerzen, ab t ≥ 14 |
| F39 | `hi_dist_atr` | Level | beide | (Session-Hoch bis t − Schluss)/ATR14 |
| F40 | `lo_dist_atr` | Level | beide | (Schluss − Session-Tief bis t)/ATR14 |
| F41 | `round_dist` | Level | beide | Schluss − 100·round(Schluss/100) (Punkte, vorzeichenbehaftet) |
| F42 | `round_absdist` | Level | beide | \|round_dist\| |
| F43 | `tod` | Kontext | beide | Minuten seit Sessionbeginn (t) |
| F44 | `london_ret` | Kontext | nur NY | ln(letzter London-Schluss / erster London-Open) desselben Tages |
| F45 | `prev_ny_ret` | Kontext | beide | ln(Schluss/Open) der letzten vorherigen NY-Session |
| F46 | `gap_ln` | Kontext | nur NY | (NY-Open − letzter London-Schluss desselben Tages)/London-Schluss · 10.000 |

ATR14 im Nenner der `*_atr`-Merkmale = F30 (`atr14`). Footprint-Merkmale aus `footprint_levels.parquet` (Raster 0,25). Stacked Imbalance diagonal (Ask am Preis p gegen Bid eine Stufe tiefer).

## Top 20 nach |IC| (volle Stichprobe)

| # | Merkmal | Session | h | n | IC | IC dev | IC test | p roh | p Holm | q BH |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | `lambda30` | London | 30 | 32148 | 0,0504 | 0,0462 | 0,0490 | 0,058 | 1,000 | 0,823 |
| 2 | `rv15` | London | 30 | 31008 | 0,0471 | 0,0306 | 0,1027 | 0,067 | 1,000 | 0,829 |
| 3 | `atr14` | London | 30 | 33288 | 0,0432 | 0,0305 | 0,1098 | 0,093 | 1,000 | 0,829 |
| 4 | `gap_ln` | NewYork | 30 | 25989 | 0,0407 | 0,0164 | 0,1021 | 0,190 | 1,000 | 0,829 |
| 5 | `prev_ny_poc_dist_atr` | NewYork | 30 | 24311 | 0,0349 | 0,0458 | -0,0014 | 0,250 | 1,000 | 0,865 |
| 6 | `avg_trade_size` | London | 30 | 34200 | -0,0343 | -0,0050 | -0,0878 | 0,089 | 1,000 | 0,829 |
| 7 | `prev_ny_hi_dist_atr` | London | 30 | 33142 | 0,0330 | 0,0271 | 0,0442 | 0,214 | 1,000 | 0,829 |
| 8 | `prev_ny_hi_dist_atr` | London | 15 | 36547 | 0,0321 | 0,0308 | 0,0318 | 0,077 | 1,000 | 0,829 |
| 9 | `gap_ln` | NewYork | 15 | 29240 | 0,0316 | 0,0182 | 0,0650 | 0,144 | 1,000 | 0,829 |
| 10 | `sess_poc_dist_atr` | NewYork | 30 | 25471 | 0,0313 | 0,0322 | 0,0254 | 0,197 | 1,000 | 0,829 |
| 11 | `prev_ny_ret` | NewYork | 30 | 26229 | -0,0309 | -0,0123 | -0,0893 | 0,327 | 1,000 | 0,868 |
| 12 | `atr14` | London | 15 | 36708 | 0,0297 | 0,0202 | 0,0726 | 0,102 | 1,000 | 0,829 |
| 13 | `avg_trade_size` | London | 15 | 37620 | -0,0285 | -0,0083 | -0,0687 | 0,043 | 1,000 | 0,823 |
| 14 | `prev_ny_poc_dist_atr` | NewYork | 15 | 27458 | 0,0285 | 0,0323 | 0,0117 | 0,181 | 1,000 | 0,829 |
| 15 | `lambda30` | London | 15 | 35568 | 0,0278 | 0,0238 | 0,0346 | 0,141 | 1,000 | 0,829 |
| 16 | `rv_ratio` | NewYork | 5 | 25481 | 0,0277 | 0,0354 | 0,0045 | 0,018 | 1,000 | 0,823 |
| 17 | `trades_z_tod` | London | 30 | 32700 | 0,0276 | 0,0163 | 0,0673 | 0,156 | 1,000 | 0,829 |
| 18 | `prev_ny_lo_dist_atr` | London | 15 | 36547 | 0,0267 | 0,0207 | 0,0285 | 0,148 | 1,000 | 0,829 |
| 19 | `rv_ratio` | NewYork | 15 | 23284 | 0,0267 | 0,0377 | -0,0058 | 0,054 | 1,000 | 0,823 |
| 20 | `range_z_tod` | London | 30 | 32700 | 0,0266 | 0,0200 | 0,0528 | 0,141 | 1,000 | 0,829 |

## Kleinste rohe p-Werte (alle mit p roh < 0,05)

| Merkmal | Session | h | IC | IC dev | IC test | p roh | p Holm | q BH |
|---|---|---|---|---|---|---|---|---|
| `stack_net` | London | 5 | -0,0164 | -0,0305 | 0,0202 | 0,002 | 0,613 | 0,613 |
| `stack_net` | London | 15 | -0,0123 | -0,0170 | 1,3e-04 | 0,011 | 1,000 | 0,823 |
| `rv_ratio` | NewYork | 5 | 0,0277 | 0,0354 | 0,0045 | 0,018 | 1,000 | 0,823 |
| `delta_norm` | London | 5 | -0,0108 | -0,0167 | 0,0054 | 0,027 | 1,000 | 0,823 |
| `delta_raw` | London | 5 | -0,0120 | -0,0183 | 0,0035 | 0,028 | 1,000 | 0,823 |
| `stack_net` | NewYork | 5 | -0,0126 | -0,0164 | -6,5e-04 | 0,029 | 1,000 | 0,823 |
| `delta_z30` | London | 5 | -0,0126 | -0,0159 | -0,0037 | 0,030 | 1,000 | 0,823 |
| `ret1` | London | 5 | -0,0121 | -0,0165 | -9,8e-04 | 0,033 | 1,000 | 0,823 |
| `clv` | London | 5 | -0,0103 | -0,0125 | -0,0046 | 0,037 | 1,000 | 0,823 |
| `stack_net5` | London | 5 | -0,0185 | -0,0351 | 0,0244 | 0,037 | 1,000 | 0,823 |
| `atr14` | London | 5 | 0,0220 | 0,0169 | 0,0428 | 0,039 | 1,000 | 0,823 |
| `avg_trade_size` | London | 15 | -0,0285 | -0,0083 | -0,0687 | 0,043 | 1,000 | 0,823 |

## Je Merkmal: stärkster Test (max |IC| über 2 Sessions × 3 Horizonte)

| Merkmal | Session | h | IC | p roh | p Holm | Vorzeichen dev = test |
|---|---|---|---|---|---|---|
| `ret1` | London | 5 | -0,0121 | 0,033 | 1,000 | ja |
| `ret5` | London | 5 | -0,0144 | 0,100 | 1,000 | nein |
| `ret15` | NewYork | 30 | 0,0150 | 0,483 | 1,000 | ja |
| `ret30` | NewYork | 30 | 0,0198 | 0,483 | 1,000 | nein |
| `ret_sess` | NewYork | 15 | 0,0227 | 0,279 | 1,000 | ja |
| `mom15_voladj` | NewYork | 30 | 0,0176 | 0,395 | 1,000 | ja |
| `clv` | London | 5 | -0,0103 | 0,037 | 1,000 | ja |
| `wick_imb` | London | 30 | -0,0101 | 0,056 | 1,000 | ja |
| `delta_norm` | London | 5 | -0,0108 | 0,027 | 1,000 | nein |
| `delta_raw` | London | 5 | -0,0120 | 0,028 | 1,000 | nein |
| `delta_z30` | London | 5 | -0,0126 | 0,030 | 1,000 | ja |
| `cvd5_norm` | London | 5 | -0,0108 | 0,175 | 1,000 | nein |
| `cvd15_norm` | London | 15 | 0,0125 | 0,417 | 1,000 | ja |
| `cvd_slope5` | London | 5 | -0,0121 | 0,145 | 1,000 | nein |
| `cvd_slope15` | London | 15 | 0,0114 | 0,462 | 1,000 | ja |
| `cvd_sess_norm` | NewYork | 15 | 0,0241 | 0,224 | 1,000 | ja |
| `div5` | NewYork | 30 | -0,0131 | 0,137 | 1,000 | ja |
| `div15` | NewYork | 30 | -0,0256 | 0,087 | 1,000 | ja |
| `stack_net` | London | 5 | -0,0164 | 0,002 | 0,613 | nein |
| `stack_net5` | London | 5 | -0,0185 | 0,037 | 1,000 | nein |
| `absorb` | NewYork | 15 | 0,0042 | 0,360 | 1,000 | ja |
| `absorb_eff` | NewYork | 30 | 0,0060 | 0,307 | 1,000 | ja |
| `bar_poc_pos` | NewYork | 30 | 0,0090 | 0,178 | 1,000 | ja |
| `lambda30` | London | 30 | 0,0504 | 0,058 | 1,000 | ja |
| `avg_trade_size` | London | 30 | -0,0343 | 0,089 | 1,000 | ja |
| `ats_z30` | NewYork | 30 | 0,0217 | 0,104 | 1,000 | ja |
| `vol_z_tod` | London | 30 | 0,0247 | 0,200 | 1,000 | ja |
| `trades_z_tod` | London | 30 | 0,0276 | 0,156 | 1,000 | ja |
| `range_z_tod` | London | 30 | 0,0266 | 0,141 | 1,000 | ja |
| `atr14` | London | 30 | 0,0432 | 0,093 | 1,000 | ja |
| `rv15` | London | 30 | 0,0471 | 0,067 | 1,000 | ja |
| `rv_ratio` | NewYork | 5 | 0,0277 | 0,018 | 1,000 | ja |
| `vwap_dist_atr` | London | 30 | -0,0213 | 0,362 | 1,000 | nein |
| `sess_poc_dist_atr` | NewYork | 30 | 0,0313 | 0,197 | 1,000 | ja |
| `prev_ny_poc_dist_atr` | NewYork | 30 | 0,0349 | 0,250 | 1,000 | nein |
| `prev_ny_hi_dist_atr` | London | 30 | 0,0330 | 0,214 | 1,000 | ja |
| `prev_ny_lo_dist_atr` | London | 15 | 0,0267 | 0,148 | 1,000 | ja |
| `or_pos` | London | 30 | -0,0229 | 0,370 | 1,000 | nein |
| `hi_dist_atr` | NewYork | 5 | -0,0199 | 0,076 | 1,000 | ja |
| `lo_dist_atr` | London | 30 | -0,0143 | 0,560 | 1,000 | nein |
| `round_dist` | London | 30 | 0,0197 | 0,236 | 1,000 | ja |
| `round_absdist` | NewYork | 15 | -0,0163 | 0,165 | 1,000 | ja |
| `tod` | London | 30 | 0,0088 | 0,733 | 1,000 | nein |
| `london_ret` | NewYork | 30 | 0,0157 | 0,625 | 1,000 | nein |
| `prev_ny_ret` | NewYork | 30 | -0,0309 | 0,327 | 1,000 | ja |
| `gap_ln` | NewYork | 30 | 0,0407 | 0,190 | 1,000 | ja |

## Quintil-Spreads netto (Top 10 nach |IC|)

Quintilgrenzen nur aus dev; Regel je Minute in IC-Richtung (oberes Quintil long / unteres short bei IC > 0, sonst umgekehrt), Open t+1 → Schluss t+h, 1 MNQ, 1,00 Punkt (= 2,00 USD) Kosten je Round Trip. Überlappende Signale ohne Positionslogik – **keine Strategie**, nur Größenordnung Spread vs. Kosten. `Drift` = mittlere Forward-Bewegung aller Minuten (ein reiner Long-Bias verdient sie ohne Merkmal).

| Merkmal | Session | h | IC | Spread Q5−Q1 dev | test | netto/Signal dev (Pkt) | test | Drift dev | test |
|---|---|---|---|---|---|---|---|---|---|
| `lambda30` | London | 30 | 0,0504 | 5,74 | -1,15 | 1,87 | 1,41 | 0,35 | -2,68 |
| `rv15` | London | 30 | 0,0471 | 3,98 | 10,31 | 0,99 | 3,66 | 0,48 | -2,84 |
| `atr14` | London | 30 | 0,0432 | 3,80 | 11,96 | 0,90 | 3,80 | 0,28 | -2,51 |
| `gap_ln` | NewYork | 30 | 0,0407 | -5,95 | 9,28 | -3,94 | 3,25 | 1,31 | 1,89 |
| `prev_ny_poc_dist_atr` | NewYork | 30 | 0,0349 | 4,63 | 7,16 | 1,32 | 1,60 | 2,19 | 0,96 |
| `avg_trade_size` | London | 30 | -0,0342 | -2,10 | -9,39 | 0,05 | 4,17 | 0,31 | -2,29 |
| `prev_ny_hi_dist_atr` | London | 30 | 0,0330 | 5,24 | 4,83 | 1,62 | 1,56 | 0,23 | -2,51 |
| `prev_ny_hi_dist_atr` | London | 15 | 0,0321 | 2,74 | 2,51 | 0,37 | 0,36 | 0,11 | -1,19 |
| `gap_ln` | NewYork | 15 | 0,0316 | -2,00 | 5,63 | -1,98 | 1,52 | 0,43 | 1,33 |
| `sess_poc_dist_atr` | NewYork | 30 | 0,0313 | 8,32 | 12,32 | 3,16 | 5,13 | 1,12 | 1,40 |

## Einordnung

- Kein Test überlebt Holm; BH findet ebenfalls nichts. Die Zahl roher Treffer liegt unter dem Zufallsniveau.
- Die größten |IC| betreffen Volatilitäts-/Impact-Merkmale (`lambda30`, `rv15`, `atr14`) in London über 30 min mit positivem Vorzeichen; das ist mit einem Long-Drift in volatilen Phasen vereinbar und kein Orderflow-Signal. Die positiven Quintil-Netto-Werte sind deshalb gegen die Drift-Spalte zu lesen.
- Orderflow-Merkmale (Delta, CVD, Stacked Imbalances, Absorption) zeigen nur schwache, kurzfristig negative (Mean-Reversion-)ICs bei 5 min in London, |IC| ≈ 0,01–0,02 – nach Kosten von 1 Punkt nicht handelbar.
- Nächster sinnvoller Schritt nur mit neuen Daten (z. B. echte Tick-Reihenfolge/Orderbuch) oder als Filter auf bestehende Signale mit eigener Vorregistrierung; keine Strategie aus diesen Merkmalen ableiten.
