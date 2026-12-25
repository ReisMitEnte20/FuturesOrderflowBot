# PULSE 24 – Research (Phase 0 und Phase 2)

Stand 2026-12-22 · Branch `feature/pulse24-multistrategy` (Basis `origin/main` 5471c9ad) · Worktree `A:\Projects\FOB-pulse24`.
Research/Shadow, keine Orders. Register: [PULSE24_REGISTER.md](PULSE24_REGISTER.md). Daten: [PULSE24_DATA_AUDIT.md](PULSE24_DATA_AUDIT.md).

## 1. Bestandsaufnahme (Phase 0)

| Bereich | Befund (geprüft am 21./22.12.2026) |
|---|---|
| Lokales `main` | veraltet (0686e527). `origin/main` = 5471c9ad (Merge PR #27 ALPHA IV). PULSE 24 basiert auf 5471c9ad |
| Worktrees | FuturesOrderflowBot (feature/backtesting-cleanup), FOB-alpha, FOB-alpha4, FOB-atas-bridge, FOB-data-engine, FOB-integrate-3views, FOB-integrate-rebrand, FOB-main, **FOB-prop-ready** (feature/prop-readiness, 6abbe937: laufende Demo, nur gelesen), **FOB-pulse24** (neu) |
| Laufende Demo | B/R0 im ATAS-Simulator über FOB-prop-ready (Ports 5034/5036/5899). Nicht angefasst. PULSE 24 reserviert 5134/5999 |
| Tick-Recorder | `D:\FOB-Ticks` MNQH7: 18.12. vollständig, 21.12. laufend (Forward-Reserve). Feed-Tiefe 168 h |
| P0 / P1 | P0 = B/R0 (`Br0Core.cs`, 172 Trades / +4.386 USD auf 448 Sessions, 1 Tick). P1 = Short-only-Shadow (86 / +4.553 USD). Beide unverändert |
| Bisherige Versuche | ≈ 18.530 Konfigurationen auf den 448 Sessions (Zählung `docs/alpha4/WHAT_WE_ALREADY_TRIED.md`), dazu ALPHA IV mit 122 Konfigurationen auf Tagesdaten und Kaggle-NQ |

### Dublettenliste (für PULSE 24 relevant)

Vollständige Liste: `docs/alpha4/WHAT_WE_ALREADY_TRIED.md` (43 Richtungen, 37 Literatur-Mechanismen, Tagesregeln) und `docs/alpha4/ALPHA4_REJECTED_STRATEGIES.md`.
Hier nur die Richtungen, die eine PULSE-24-Familie berühren:

| PULSE-24-Familie | frühere Versuche (Ergebnis) | Konsequenz |
|---|---|---|
| S1 Momentum Expansion | OR15 (+608 USD, ohne 3 beste Tage negativ), Rauschband NA (Holdout-Stufe 1 verworfen), H3 Kompression (−2.667), Kerzen V2 A/B (−9.046), ALPHA-008-LHS, H4-I01 Intraday-Momentum (Holm 0,47, NQ-Vorzeichen umgekehrt) | nur als **Domänen-Erweiterung** (24h, tageszeitrelatives Volumen) zulässig; strengere Schwellen |
| S2 Momentum Pullback | OIP-P (in B/R0; auf Kaggle-NQ nicht bestätigt, H4-O01), Kerzen V2 C (OOS −549), PP1 (−1.191) | Domänen-Erweiterung |
| S3 Absorption Reversal | Smart POI A (−21.267), Scalper S1 (Schwelle tritt kaum auf), V2-S2 (−438 … −1.705), Confluence H2 (−991), H1/M07 Effort-vs-Result | auf Minutendaten **Dublette** → nur echte Ticks; in Tranche 1 nicht testbar |
| S4 Liquidity Sweep | Fehlausbruch-Delta (Tick, 10 Trades an 1 Tag), OFV-L5 (−4.170), OR15-Sweep | Domänen-Erweiterung (session-übergreifende Levels, Asien/Overnight nie getestet) |
| S5 Transient-Impact-Reversal | H4-C03 Erholung nach Abwärtsstoß (RTH, nur Long, verworfen), M25 Liquidity Void (verworfen) | nur außerhalb RTH und symmetrisch → teilweise neu |
| S6 Directional Change | nie getestet (Bibliothek und Register durchsucht) | **neu** |
| verworfen, nicht wieder aufgenommen | Intraday Momentum letzte halbe Stunde (H4-I01), Overnight-Drift Europa (H4-N01), Halbstunden-Persistenz (N05), Spät-Session-Umkehr (N02), Efficiency Ratio (N04), Limit-Einstieg (LIM), Tagesstopps DTM D1–D10 | keine PULSE-24-Familie |

## 2. Literatur (Phase 2)

Quellen-Recherche am 21.12.2026 (WebSearch/WebFetch, anonym, nur frei zugängliche Seiten). 34 Quellen geprüft, davon 4 nur Metadaten.
Zugriff: **A** = Abstract gelesen, **V** = Volltext gelesen, **M** = nur Metadaten. Viele Verlagsseiten und SSRN lieferten 403;
dann wurden IDEAS/EconPapers, arXiv, NY Fed, Kellogg oder Archive genutzt. Nichts wurde nachgerechnet (Stufe ≤ 4).
Die ALPHA-IV-Bibliothek (2.060 Bewertungen, 108 Volltexte) bleibt die Hauptbasis; hier sind die für PULSE 24 entscheidenden Quellen.

| ID | Quelle | URL | Zug. | Markt / Frequenz | Mechanismus | Ergebnis laut Quelle | Gegenstudie | MNQ 24h | Daten | Eigene Vorversuche |
|---|---|---|---|---|---|---|---|---|---|---|
| L01 | Gao, Han, Li, Zhou 2018, Market intraday momentum (JFE) | https://doi.org/10.1016/j.jfineco.2018.05.009 | A | SPY, ETFs, Index-Futures; 30 min | erste ½ h sagt letzte ½ h voraus | signifikant, stärker an volatilen Tagen | L03, L04 | mittel (RTH) | OHLC | H4-I01 verworfen |
| L02 | Baltussen, Da, Lammers, Martens 2021, Hedging demand and market intraday momentum (JFE 142) | https://econpapers.repec.org/RePEc:eee:jfinec:v:142:y:2021:i:1:p:377-403 | A | > 60 Futures | Gamma-Hedging handelt mit dem Trend | letzte ½ h vorhersagbar, Umkehr an Folgetagen | L03, L04 | hoch | OHLC | H4-I01 verworfen |
| L03 | Rosa 2022, Understanding intraday momentum strategies (J. Futures Markets) | https://ideas.repec.org/a/wly/jfutmk/v42y2022i12p2218-2234.html | A | Futures | Overnight-Rendite → letzte ½ h | **Gegenstudie:** out of sample keine Vorhersagbarkeit | – | hoch (Warnung) | OHLC | – |
| L04 | Mesfin 2026, Structural Limits of OHLCV-Based Intraday Momentum Signals in MNQ Futures (arXiv 2605.04004, Preprint) | https://arxiv.org/abs/2605.04004 | A | **MNQ** 2021–2025, 5 min | 14 OHLCV-Momentum-Familien, Walk-Forward | keine besteht alle Kriterien; 11 scheitern schon brutto an 2 Pkt Kosten | Preprint | **hoch** (direkt MNQ) | OHLC | stützt die Erwartung „S1/S2 scheitern“ |
| L05 | Lou, Polk, Skouras 2019, A tug of war (JFE) | https://doi.org/10.1016/j.jfineco.2019.03.011 | A | US-Aktien, täglich | Klientel Overnight vs. Intraday | Fortsetzung innerhalb, Umkehr zwischen den Komponenten | L07 | gering–mittel | täglich | – |
| L06 | Boyarchenko, Larsen, Whelan, The Overnight Drift (NY Fed SR 917) | https://www.newyorkfed.org/research/staff_reports/sr917 | A | US-Index-Futures 24h | Lagerrisiko der Market-Maker | positive Renditen zur Europa-Eröffnung | L07 | hoch | OHLC (+T) | H4-N01 verworfen |
| L07 | Bondarenko, Muravyev 2023, Market Return Around the Clock (JFQA) | https://doi.org/10.1017/s0022109022000783 | A+V (Appendix) | E-mini S&P 24h, 1 min | Unsicherheitsauflösung Europa | 4 h um Europa-Eröffnung tragen die Rendite; Spread fast immer 1 Tick, Tiefe zum US-Schluss ca. 3× höher | L06 | hoch (Liquiditätsmuster) | OHLC, L1/L2 | Kostenannahme 1 Tick gestützt |
| L08 | Cont, Kukanov, Stoikov 2014, The price impact of order book events | https://arxiv.org/abs/1011.6402 | A | 50 US-Aktien, Sekunden | Order Flow Imbalance (L1) | Preisänderung ≈ linear in OFI, Steigung fällt mit Tiefe | L11 | mittel (braucht L1) | L1 | **nicht testbar** (kein echtes L1) |
| L09 | Chordia, Roll, Subrahmanyam 2002, Order imbalance, liquidity, and market returns | https://doi.org/10.1016/s0304-405x(02)00136-8 | M | NYSE, täglich | marktweite Imbalance | nicht gelesen | L23 | mittel | T | – |
| L10 | Chordia, Subrahmanyam 2004, Order imbalance and individual stock returns | https://ideas.repec.org/p/cdl/anderf/qt34k8f3pv.html | A (WP) | NYSE, täglich | autokorrelierte Imbalances | verzögerte Imbalance positiv, Vorzeichen dreht bei Kontrolle | L23 | mittel | T | – |
| L11 | Tóth et al. 2011, Anomalous price impact and the critical nature of liquidity | https://arxiv.org/abs/1105.1694 | A | diverse, Tick | latentes V-Profil der Liquidität | erklärt Square-root-Impact | L08 | gering | T/L2 | Grundlage S5 (Impact teils transient) |
| L12 | Kyle 1985, Continuous auctions and insider trading | https://ideas.repec.org/a/ecm/emetrp/v53y1985i6p1315-35.html | M | Theorie | informierter Händler, λ | nicht gelesen | – | Rahmen | – | K2 (λ) verworfen |
| L13 | Hasbrouck 1991, Measuring the information content of stock trades | https://ideas.repec.org/a/bla/jfinan/v46y1991i1p179-207.html | A | NYSE, Trade für Trade | VAR Trades/Quotes | Impact verzögert, unterproportional zur Größe | – | mittel (Ticks) | T+L1 | M07 verworfen |
| L14 | Large 2007, Measuring the resiliency of an electronic limit order book | https://ideas.repec.org/a/eee/finmar/v10y2007i1p1-25.html | M | LSE, Tick | Orderbuch-Resilienz | nicht gelesen | L15 | gering ohne L2 | L2 | – |
| L15 | Obizhaeva, Wang 2013, Optimal trading strategy and supply/demand dynamics | https://ideas.repec.org/a/eee/finmar/v16y2013i1p1-32.html | A | Theorie | Resilienz nach Trade | Resilienz wichtiger als Spread/Tiefe | L14 | gering | L2 | Grundlage S5 |
| L16 | Osler 2005, Stop-loss orders and price cascades (NY Fed SR 150) | https://www.newyorkfed.org/research/staff_reports/sr150.html | A | FX, Stunden | Stop-Cluster → Kaskaden | Trends beschleunigen an Stop-Clustern | – | mittel | OHLC-Proxy | M01/M02, #1/#3 verworfen; Grundlage S4 |
| L17 | Andersen, Bollerslev 1997, Intraday periodicity and volatility persistence | https://www.kellogg.northwestern.edu/academics-research/research/detail/1997/intraday-periodicity-and-volatility-persistence-in-financial-markets/ | A | FX/Aktien, HF | Tageszeitmuster der Vola | Vola-Dynamik erst nach Saisonbereinigung sichtbar | – | hoch | OHLC | Grundlage RelVol je CT-Minute |
| L18 | Corsi 2009, HAR-RV | https://ideas.repec.org/a/oup/jfinec/v7y2009i2p174-196.html | A | RV | Kaskade von Horizonten | gute Vola-Prognose | – | hoch | OHLC | H4-E03 verworfen |
| L19 | Grant, Wolf, Yu 2005, Intraday price reversals in US stock index futures | https://digitalcommons.montclair.edu/acctg-finance-facpubs/70 | A | US-Index-Futures 1987–2002 | Überreaktion auf Eröffnung | Umkehr signifikant, nach Spread-Proxy viel schwächer | Kosten | mittel | OHLC | H4-C02/C03 verworfen |
| L20 | Easley, López de Prado, O'Hara 2012, Flow toxicity (VPIN) | https://ideas.repec.org/a/oup/rfinst/v25y2012i5p1457-1493.html | A | E-mini, Volumenzeit | VPIN | Indikator für Kurzfrist-Vola | L21 | mittel | OHLC(BVC)/T | M06 verworfen |
| L21 | Andersen, Bondarenko 2014, VPIN and the flash crash | https://ideas.repec.org/a/eee/finmar/v17y2014icp1-46.html | A | E-mini, Tick | Benchmark VPIN | **Gegenstudie:** schwacher Prädiktor, mechanisch an Intensität gekoppelt | – | hoch | T | – |
| L22 | Ané, Geman 2000, Order flow, transaction clock, and normality | https://ideas.repec.org/a/bla/jfinan/v55y2000i5p2259-2284.html | A | US-Aktien, Tick | Transaktionsuhr | Renditen in Trade-Zeit nahezu normal | – | mittel | T | – |
| L23 | Chordia, Roll, Subrahmanyam 2005, Speed of convergence to market efficiency | https://econpapers.repec.org/RePEc:cdl:anderf:qt8wb6140g | A (WP) | NYSE, 5–60 min | Arbitrage gegen Imbalances | Effizienz nach ca. 30 min | – | hoch (Horizont) | T | stützt Haltedauer ≤ 60 min |
| L24 | Bessembinder, Panayides, Venkataraman 2009, Hidden liquidity | https://ideas.repec.org/a/eee/jfinec/v94y2009i3p361-383.html | A | Euronext | versteckte Orders | ca. 44 % des Ordervolumens versteckt | – | mittel | T+L2 | Grundlage S3 |
| L25 | Zarattini, Aziz, Barbon 2024, Beat the Market (SPY) | https://ideas.repec.org/p/chf/rpseri/rp2497.html | A | SPY 2007–2024, 1 min | Noise Area + Trailing | hohe Rendite, Sharpe 1,33 (laut Abstract) | L03, L04 | hoch | OHLC | NA verworfen |
| L26 | Glattfelder, Dupuis, Olsen 2011, 12 empirical scaling laws | https://arxiv.org/abs/0809.1040 | A | 13 FX-Paare, Tick | Directional Change, intrinsische Zeit | 12 Skalierungsgesetze, u. a. Overshoot ≈ θ | L28 | mittel | OHLC (besser Tick) | **Grundlage S6** |
| L27 | Guillaume et al. 1997, From the bird's eye to the microscope | https://ideas.repec.org/a/spr/finsto/v1y1997i2p95-129.html | A | FX | Stylized Facts | Überblick | – | gering | – | – |
| L28 | Golub, Glattfelder, Olsen 2017, The Alpha Engine | https://www.smallake.kr/wp-content/uploads/2019/02/SSRN-id2951348.pdf (Spiegel) | V | 23 FX-Paare | DC-Strategie gegen den Trend mit Limit-Orders | ≈ 10 % p. a. mit Hebel 10; Kosten als „stumbling block“ genannt | Autoren-Backtest | gering–mittel | T/L1 | S6 handelt **mit** dem Overshoot, Market statt Limit |
| L29 | Kurov, Lasser 2004, Price dynamics in regular and E-mini futures | https://ideas.repec.org/a/cup/jfinqa/v39y2004i02p365-384_00.html | A | S&P- und Nasdaq-100-Futures | Locals und Orderflow | Preisfindung beginnt im E-mini | Parkett-Ära | gering | T | – |
| L30 | Bailey, López de Prado 2014, The Deflated Sharpe Ratio | https://www.davidhbailey.com/dhbpapers/deflated-sharpe.pdf | V | Methodik | Selektionsbias | DSR | – | Pflicht | – | P0 DSR 0,05 |
| L31 | Bailey, Borwein, López de Prado, Zhu, Probability of backtest overfitting | https://ideas.repec.org/a/rsk/journ0/2471206.html | A | Methodik | CSCV/PBO | Hold-out allein unzuverlässig | – | Pflicht | – | ALPHA PBO |
| L32 | Harvey, Liu, Zhu 2016, …and the cross-section of expected returns (NBER w20592) | https://econpapers.repec.org/RePEc:nbr:nberwo:20592 | A (WP) | Methodik | Mehrfachtests | Hürde t > 3 | – | Pflicht | – | – |
| L33 | White 2000, A Reality Check for Data Snooping | https://www.econometricsociety.org/publications/econometrica/2000/09/01/reality-check-data-snooping | A | Methodik | Bootstrap gegen Benchmark | – | L34 | Pflicht | – | RC in ALPHA |
| L34 | Hansen 2005, Test for Superior Predictive Ability | https://doi.org/10.1198/073500105000000063 | M | Methodik | SPA | nicht gelesen | – | Pflicht | – | SPA in ALPHA |

Nicht verifiziert bzw. Einschränkungen: L09, L12, L14, L34 nur Metadaten; L10, L23, L32 nur Working-Paper-Fassung; L31-DOI nur aus der Suche.
Eine Directional-Change-Studie mit belastbarer Netto-Auswertung **nach Kosten** wurde nicht gefunden.

### Abgleich mit den eigenen Versuchen

- Die einzige Studie direkt zu MNQ (L04) findet für OHLCV-Momentum keine Familie, die nach Kosten besteht. Das deckt sich mit allen eigenen
  Ausbruchs-/Momentum-Versuchen. S1/S2 sind deshalb nur als 24h-Domänen-Erweiterung mit strengen Schwellen registriert.
- Orderflow-Literatur (L08, L10, L13, L20–L24) braucht Trades mit Aggressor oder L1/L2. Wir haben dafür **1 Forschungstag** (03.12.).
  Diese Mechanismen bleiben bis zur Tick-Historie (ATAS-Replay-Jahreslauf) bzw. für die Forward-Validierung offen.
- Neu und mit Pfad H prüfbar ist vor allem S6 (Directional Change, L26/L28); S4 und S5 prüfen Mechanismen (L16, L11/L15) in bisher ungetesteten Stunden.
