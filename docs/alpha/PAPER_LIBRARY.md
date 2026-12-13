# Paper-Bibliothek Alpha-Research, Runde 1 (Stand 13.12.2026)

Wissenschaftliche Literatur zu Intraday-Futures, Orderflow und Backtest-Methodik für MNQ. Datenbasis bei uns:
448 Sessions, 1m-Kerzen und 1m-Footprint (Bid/Ask je Preis und Minute), London 08:00–11:00 und New York 09:30–12:00, Jan–Nov 2026.
Keine Optionen, kein ganzer Tag, keine Ticks, kein Orderbuch, **kein Holdout** (alle Tage sind bekannte Forschungshistorie).

Dateien: [library.jsonl](../../research/alpha/papers/library.jsonl) · [assessments.jsonl](../../research/alpha/papers/assessments.jsonl) ·
[mechanisms.json](../../research/alpha/papers/mechanisms.json). Rohantworten der APIs (mit Abstracts) und Skripte liegen nur außerhalb
des Repos unter `F:\FOB-Alpha\papers-raw\`. Im Repo stehen nur Metadaten und eigene Kurzfassungen.

## Zahlen (tatsächlich gezählt)

| Größe | Anzahl |
|---|---|
| Einträge nach Dublettenabgleich (erst DOI, dann Titel + Autor) | **1 863** |
| davon Journal / Working Paper / Preprint / Buch / sonstige | 616 / 570 / 428 / 102 / 147 |
| mit DOI / SSRN-ID / arXiv-ID | 1 440 / 690 / 533 |
| Quelle Crossref / arXiv / Semantic Scholar (Mehrfachnennung möglich) | 1 232 / 525 / 170 |
| bewertet (`assessed = true`) | **136**, alle nur auf Basis des Abstracts (Lesetiefe `abstract`) |
| Mechanismen | **37** (davon mit unseren Daten testbar: 22 ja, 11 teilweise, 4 nein) |

Kategorien der 136 Bewertungen:

| A (direkt reproduzierbar) | B (übertragbare Hypothese) | C (braucht andere Daten) | D (bei uns schon getestet) | E (kein Alpha-Lieferant / schwach) |
|---|---|---|---|---|
| 3 | 57 | 34 | 7 | 35 |

Hinweis zu E: Darunter fallen auch methodisch starke Arbeiten (PBO, Deflated Sharpe, McLean/Pontiff) und Widerlegungen. Sie liefern
**keine eigene Handelsidee**, sind aber für unsere Prüfregeln wichtig (Priorität 4–5). Datenverfügbarkeit bei uns: 51 ja, 48 teilweise, 37 nein.

## Top 30 der bewerteten Arbeiten (sortiert nach Priorität, dann MNQ-Relevanz)

| Titel | Autoren | Jahr | Kategorie | Relevanz MNQ | Link |
|---|---|---|---|---|---|
| Stop-loss orders and price cascades in currency markets | Osler | 2005 | A | high | [Link](https://doi.org/10.1016/j.jimonfin.2004.12.002) |
| Currency Orders and Exchange Rate Dynamics: An Explanation for the Predictive Success of Techni | Osler | 2003 | A | high | [Link](https://doi.org/10.1111/1540-6261.00588) |
| Structural Limits of OHLCV-Based Intraday Momentum Signals in MNQ Futures: A Systematic Falsifi | Mesfin | 2026 | E | high | [Link](https://arxiv.org/abs/2605.04004) |
| Opening-Range Breakout Does Not Survive Trading Costs: A Pre-Registered 225-Cell Study on Sixte | Fetna | 2026 | E | high | [Link](https://doi.org/10.2139/ssrn.7428398) |
| The probability of backtest overfitting | Bailey, Borwein, Prado et al. | 2016 | E | high | [Link](https://doi.org/10.21314/jcf.2016.322) |
| The Deflated Sharpe Ratio: Correcting for Selection Bias, Backtest Overfitting, and Non-Normali | Bailey, Prado | 2014 | E | high | [Link](https://doi.org/10.3905/jpm.2014.40.5.094) |
| Does Academic Research Destroy Stock Return Predictability? | MCLEAN, PONTIFF | 2016 | E | high | [Link](https://doi.org/10.1111/jofi.12365) |
| Replicating Anomalies | Hou, Xue, Zhang | 2018 | E | medium | [Link](https://doi.org/10.1093/rfs/hhy131) |
| Penny Wise, Dollar Foolish: Buy–Sell Imbalances On and Around Round Numbers | Bhattacharya, Holden, Jacobsen | 2012 | A | high | [Link](https://doi.org/10.1287/mnsc.1110.1364) |
| Market intraday momentum | Gao, Han, Li et al. | 2018 | B | high | [Link](https://doi.org/10.1016/j.jfineco.2018.05.009) |
| The Overnight Drift | Boyarchenko, Larsen, Whelan | 2020 | B | high | [Link](https://doi.org/10.2139/ssrn.3546173) |
| The Price Impact of Order Book Events | Cont, Kukanov, Stoikov | 2013 | B | high | [Link](https://doi.org/10.1093/jjfinec/nbt003) |
| Understanding intraday momentum strategies | Rosa | 2022 | E | high | [Link](https://doi.org/10.1002/fut.22375) |
| The Opening Gap and Intraday Breakouts in Nasdaq-100 Futures: Day Selection, Replication and Da | Marx | 2026 | E | high | [Link](https://doi.org/10.2139/ssrn.7740185) |
| VPIN and the flash crash | Andersen, Bondarenko | 2014 | E | high | [Link](https://doi.org/10.1016/j.finmar.2013.05.005) |
| Backtesting | Harvey, Liu | 2013 | E | high | [Link](https://doi.org/10.2139/ssrn.2345489) |
| Evaluating Trading Strategies | Harvey, Liu | 2019 | E | high | [Link](https://doi.org/10.2139/ssrn.2474755) |
| A Backtesting Protocol in the Era of Machine Learning | Arnott, Harvey, Markowitz | 2019 | E | high | [Link](https://doi.org/10.3905/jfds.2019.1.064) |
| Day Trading for a Living? | Chague, De-Losso, Giovannetti | 2019 | E | high | [Link](https://doi.org/10.2139/ssrn.3423101) |
| The disappearing pre-FOMC announcement drift | Kurov, Wolfe, Gilbert | 2021 | E | medium | [Link](https://doi.org/10.1016/j.frl.2020.101781) |
| Data‐Snooping, Technical Trading Rule Performance, and the Bootstrap | Sullivan, Timmermann, White | 1999 | E | medium | [Link](https://doi.org/10.1111/0022-1082.00163) |
| … and the Cross-Section of Expected Returns | Harvey, Liu, Zhu | 2015 | E | medium | [Link](https://doi.org/10.1093/rfs/hhv059) |
| Anomalies and False Rejections | Chordia, Goyal, Saretto | 2020 | E | medium | [Link](https://doi.org/10.1093/rfs/hhaa018) |
| A Reality Check for Data Snooping | White | 2000 | E | medium | [Link](https://doi.org/10.1111/1468-0262.00152) |
| A Test for Superior Predictive Ability | Hansen | 2005 | E | medium | [Link](https://doi.org/10.1198/073500105000000063) |
| Time series momentum: Is it there? | Huang, Li, Wang et al. | 2020 | E | medium | [Link](https://doi.org/10.1016/j.jfineco.2019.08.004) |
| On the performance of volatility-managed portfolios | Cederburg, O’Doherty, Wang et al. | 2020 | E | medium | [Link](https://doi.org/10.1016/j.jfineco.2020.04.015) |
| A Validated Volatility-Volume-Gap Classifier for Regime Identification in MNQ Intraday Data | Mesfin | 2026 | B | high | [Link](https://arxiv.org/abs/2605.11423) |
| Returns and Order Flow Imbalances: Intraday Dynamics and Macroeconomic News Effects | Takahashi | 2025 | B | high | [Link](https://arxiv.org/abs/2508.06788) |
| Intraday Price Formation in Us Equity Index Markets | Hasbrouck | 2001 | B | high | [Link](https://doi.org/10.2139/ssrn.252304) |

## Mechanismen und Testbarkeit

| ID | Mechanismus | Mit unseren Daten testbar | Priorität |
|---|---|---|---|
| M01 | Round-number stop-loss cascade (continuation after crossing) | ja | 5 |
| M02 | Round-number take-profit reversal (approach without cross) | ja | 4 |
| M03 | Illiquidity-conditioned early-session momentum | ja | 4 |
| M04 | European-open drift in index futures | teilweise | 4 |
| M05 | Cross-session momentum London -> New York | ja | 3 |
| M06 | Flow toxicity (VPIN) as short-term volatility predictor | ja | 3 |
| M07 | Price-impact residual: thin-liquidity continuation | ja | 3 |
| M08 | Post-release price-pressure reversal (10:00 ET releases) | teilweise | 3 |
| M09 | Relative-volume regime for opening trend persistence | ja | 3 |
| M10 | Same-slot periodicity of returns | ja | 2 |
| M11 | Time-of-day volatility normalization | ja | 2 |
| M12 | Drawdown-floor proportional sizing | ja | 3 |
| M13 | Volatility-managed position sizing | ja | 2 |
| M14 | Stop-loss value requires momentum | ja | 2 |
| M15 | Multiple-testing control of our strategy search (PBO/DSR/SPA) | ja | 5 |
| M16 | Post-publication decay of anomalies | teilweise | 4 |
| M17 | Opening range breakout / opening drive | ja | 1 |
| M18 | Noise-band intraday momentum | ja | 1 |
| M19 | VWAP trend state | ja | 1 |
| M20 | Dealer gamma hedging momentum/reversal | nein | 3 |
| M21 | FOMC-cycle and pre-FOMC equity returns | teilweise | 1 |
| M22 | Turn-of-month / dash-for-cash | ja | 1 |
| M23 | End-of-day momentum and reversal | nein | 2 |
| M24 | High open reverses in the first hour | ja | 1 |
| M25 | Liquidity-void revisits | ja | 2 |
| M26 | Hidden liquidity / absorption | teilweise | 1 |
| M27 | Support/resistance as liquidity depth | teilweise | 1 |
| M28 | Probability of informed trading | teilweise | 1 |
| M29 | Macro-release volatility window as risk filter | teilweise | 2 |
| M30 | Monthly time-series momentum | nein | 1 |
| M31 | Meta-labeling of primary signals | ja | 2 |
| M32 | Optimal exits from OU calibration | ja | 1 |
| M33 | Futures lead price discovery | nein | 1 |
| M34 | Implied-volatility band reversion | teilweise | 2 |
| M35 | Passive vs aggressive entry | teilweise | 3 |
| M36 | Gap/volume/volatility day classifier with peak giveback | teilweise | 2 |
| M37 | Event-free Friday ORB | ja | 1 |

Genaue, falsifizierbare Hypothesen mit Zeitfenster stehen je Mechanismus in `mechanisms.json` (`proposed_mnq_hypothesis`).
M17–M19, M24, M26, M27 und M37 überschneiden sich mit bereits Getestetem (OIP, V2-Ausbruch, OR15, Rauschband, VWAP-Band, POC/POI, Absorption).

## Replikationen und Widerlegungen

- **Intraday-Momentum (erste → letzte halbe Stunde):** Gao/Han/Li/Zhou (JFE 2018) und Baltussen/Da/Lammers/Martens (JFE 2021) finden den Effekt
  breit. Li/Sakkas/Urquhart (JFM 2022) bestätigen ihn in 16 Märkten auch out-of-sample. **Rosa (JFM 2022)**: Die Vorhersagekraft der
  Overnight-Variante verschwindet out-of-sample und hängt von der Signalstärke ab. Für uns liegt das Zielfenster (letzte 30 min) ohnehin außerhalb der Daten.
- **Opening-Range-Breakout:** Positive Berichte (Zarattini/Aziz 2023, Zarattini/Barbon/Aziz 2024, Tsai et al. 2019) stehen gegen
  **Fetna (SSRN 2026, vorregistriert, 225 Varianten, 9 Futures, 2010–2026): keine Variante übersteht realistische Kosten**,
  **Mesfin (arXiv 2026, MNQ, 947 Tage): 14 OHLCV-Momentum-Familien scheitern nach Kosten**, und **Marx (SSRN 2026, Nasdaq-Futures):
  Gap-Richtung kaum besser als Zufall, Tagesauswahl scheitert im Testzeitraum**. Aziz/Zarattini (2026) berichten selbst 24 % Trefferquote
  und starke Abhängigkeit von 1 Cent Slippage. Das deckt sich mit unseren eigenen negativen ORB-/Rauschband-Ergebnissen.
- **Noise-Band-Momentum auf NQ:** Chuk (SSRN 2026) meldet ein kleines Netto-Plus mit Micro-Kontrakt; 1 Indexpunkt Slippage kostet 22 % der Kante. Unser eigener Rauschband-Test war negativ.
- **Ende-des-Tages-Umkehr:** Vidovich/Zerjal (arXiv 2026, vorregistriert) finden den Effekt nach 2019 schwächer und fensterabhängig.
- **Pre-FOMC-Drift:** Lucca/Moench (JF 2015) vs. **Kurov/Wolfe/Gilbert (FRL 2021): nach 2015 praktisch verschwunden.**
- **Time-Series-Momentum:** Moskowitz/Ooi/Pedersen (JFE 2012) vs. **Huang/Li/Wang (JFE 2020): auf Einzelanlage-Ebene kaum Evidenz.**
- **Volatilitätsgesteuerte Portfolios:** Moreira/Muir vs. **Cederburg/O'Doherty/Wang (JFE 2020): in Echtzeit nicht besser.**
- **VPIN:** Easley/López de Prado/O'Hara (RFS 2012) vs. **Andersen/Bondarenko (JFM 2014): Vorhersagekraft mechanisch über Handelsintensität.**
- **Meta-Labeling:** Joubert (2022) Rahmenwerk vs. Zhang et al. (SSRN 2026): AUC nahe 0,5 bei Intraday-Futures-Trendfolge.
- **Runde Zahlen:** Osler (2003, 2005) und Bhattacharya et al. (2012) finden Effekte; Fritz (2013): Effekt schwächer mit mehr Algohandel;
  Jung/Lee (arXiv 2026): runde Levels haben mehr Liquidität, halten den Preis aber nicht länger.
- **Zerfall nach Veröffentlichung / Mehrfachtests:** McLean/Pontiff (JF 2016): −26 % out-of-sample, −58 % nach Publikation;
  Hou/Xue/Zhang (RFS): 65 % (82 % bei strengerer Hürde) der Anomalien scheitern; Chordia/Goyal/Saretto (RFS 2020): t-Hürde 3,4–3,8;
  Harvey/Liu/Zhu (RFS): t > 3; Gegenposition Jensen/Kelly/Pedersen (NBER 2021): die meisten Faktoren replizieren.
- **Basisrate Daytrading:** Chague et al. (2019): 97 % der ausdauernden Daytrader im brasilianischen Index-Future verlieren; Barber/Lee/Liu (RFS):
  Verluste stammen aus aggressiven Orders.

## Grenzen dieser Recherche

- **OpenAlex nicht nutzbar:** Jede Anfrage lieferte HTTP 429 („keyless daily budget used up", Reset Mitternacht UTC; auch nach dem Hinweis auf
  einen Reset um 04:48 UTC noch 429). Ein API-Key hätte eine Registrierung mit persönlichen Daten erfordert, das war ausgeschlossen.
  **Ersatz: Crossref-REST-API** (frei, offiziell, ohne Key, ohne E-Mail). Folge: Crossref liefert für viele Einträge keine Abstracts und
  keine Themen; die Relevanz ist schwächer gefiltert als mit OpenAlex.
- **Semantic Scholar stark gedrosselt:** Ohne Key fast nur HTTP 429; von 125 geplanten Themenabfragen kamen 8 durch. Ein einzelner
  Batch-Aufruf lieferte 15 fehlende Abstracts. arXiv (q-fin) lief vollständig.
- **Bewertungstiefe:** Alle 136 Bewertungen beruhen nur auf Abstracts (Lesetiefe `abstract`); keine Einleitung/Schlussfolgerung gelesen.
  Bei 25 ausgewählten Arbeiten (u. a. Kyle 1985, Glosten/Milgrom 1985, Holmberg et al. 2013 zu ORB, Chordia/Roll/Subrahmanyam 2002,
  Hendershott/Menkveld 2014, Nagel 2012) war kein Abstract frei abrufbar; sie stehen in der Bibliothek, sind aber **nicht** bewertet.
- **Nicht gefunden:** López de Prado „Advances in Financial Machine Learning" (Buch) kam über die genutzten APIs nicht als Datensatz;
  nur Seminarfolien, die bewusst ausgeschlossen wurden.
- **Viele ungeprüfte 2026-Arbeiten:** 290 Einträge stammen aus 2026, meist SSRN/arXiv ohne Peer Review. Gerade die MNQ-/NQ-nahen Arbeiten
  (Mesfin, Fetna, Marx, Chuk, Seeck) sind ungeprüft und mit Vorsicht zu lesen.
- **Rauschen:** Die Bibliothek ist per Stichwortfilter bereinigt, enthält aber noch einzelne Randtreffer (z. B. allgemeine Bid-Ask-Literatur).
  Themen-Tags stammen aus der Suchanfrage, nicht aus einer inhaltlichen Klassifikation.
- **Unsere Daten begrenzen die Übertragbarkeit:** Zielfenster am Sessionende (letzte 30 min), 8:30-ET-Veröffentlichungen, FOMC um 14:00 ET,
  Overnight-Rendite zum Vortagesschluss und alle Optionsdaten (Gamma, 0DTE) fehlen. Ohne Holdout muss jede neue Hypothese vor dem Lauf
  eingefroren und gegen eine Mehrfachtest-Hürde (t ≥ 3, Deflated Sharpe) geprüft werden.
