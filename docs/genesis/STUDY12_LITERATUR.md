# GENESIS Studie 12 – Literatur zum Scalping (Recherche 24.12.2026, vor jedem DEV-Ergebnis)

Gesucht wurde per Websuche (SSRN, arXiv, Fachjournale) und in Hindsight (Bank FuturesOrderflowBot: „scalping“, „order flow
imbalance“, „Hawkes“, „VPIN“, „stop run“, „news“, „trade intensity“). Unten steht nur, was in die Hypothesenwahl eingeht.

## 1. Kosten und Ausführung (Rahmen)

- **Eigene Befunde:** G01 hat eine Kostenhülle C_RT ≈ 3,56 Ticks bei Markt ein/aus. PULSE P1 (19 Scalp-Varianten) war negativ.
  Studie 4 zeigte: Limit-Einstiege mit Trade-Through-Fill leiden unter starker adverser Selektion.
- **DeLise 2024, „The Negative Drift of a Limit Order Fill“:** Fills fallen mit adversen Bewegungen zusammen.
  [arXiv 2407.16527](https://arxiv.org/pdf/2407.16527)
- **Lalor/Swishchuk, „Market Simulation under Adverse Selection“ (CME-Futures):** Fill-Wahrscheinlichkeiten und adverse Fills ändern
  Backtests deutlich. [arXiv 2409.12721](https://arxiv.org/abs/2409.12721v2)
- **Albers et al. 2025:** Die Fill-Wahrscheinlichkeit einer Maker-Order ist negativ mit der Rendite nach dem Fill korreliert.
  [arXiv 2502.18625](https://arxiv.org/pdf/2502.18625v2)
- **Fill-Modelle in Backtest-Software:** Queue-Position ist ohne L2/MBO nicht ehrlich modellierbar.
  [hftbacktest: Order Fill](https://hftbacktest.readthedocs.io/en/latest/order_fill.html)
- **Folgerung:** Diese Studie nutzt **nur Markt-Ein- und -Ausstiege** (tickgenau, Latenz 100 ms wie in der PULSE-Spezifikation).
  - Limit-Einstiege werden **nicht** gerechnet. Mit Trade-Through-Regel wären sie adversen selektiert (Studie 4); mit
    Queue-Annahmen bräuchte es Bid/Ask-Daten, die wir nicht erfinden.
  - Ein Scalp muss deshalb **seltene, starke Ereignisse** mit großer Bewegung je Trade (≥ 12–20 Ticks in 1–5 min) treffen.

## 2. Makro-Veröffentlichungen (erste Minuten)

- **Xiao, Yin, Zhao 2020, „Jumps, News, and Subsequent Return Dynamics: An Intraday Study“ (Journal of Financial Research):**
  - Etwa ⅓ der Intraday-Sprünge im E-mini S&P lassen sich Makronachrichten zuordnen.
  - **Positive Nachrichtensprünge setzen sich fort; Sprünge ohne Nachricht kehren um**, stärker als nach normalen 15-min-Intervallen.
  - [vLex-Abstract](https://law-journals-books.vlex.com/vid/jumps-news-and-subsequent-855590156)
- **Miao, Ramchander, Zumwalt:** Enge Kopplung von Makroankündigungen und Sprüngen in S&P-Futures (Sprung-Timing).
  [Working Paper](https://mountainscholar.org/bitstreams/d3310179-d7e5-4bbd-9827-adafb974b9c9/download)
- **Kurov, Sancetta, Strasser, Wolfe:** Drift vor Makronachrichten im E-mini, rund 40 % der Anpassung vor der Veröffentlichung.
  [Preannouncement-Paper](https://pages.stern.nyu.edu/~jh4/SternMicroMtg/Old/SternMicroMtg2015/Papers/Preannouncement_042015Strasser.pdf),
  [KSSW 2017](https://www.skidmore.edu/economics/documents/KSSW2017-PriceDriftBeforeUSMacroeconomicNews.pdf)
  - **Nicht testbar ohne Veröffentlichungskalender.** Ein Einstieg vor 08:30 müsste wissen, ob eine Veröffentlichung kommt.
- **Takahashi 2025:** Makronachrichten verändern die Preis-Fluss-Dynamik im E-mini (Impact steigt, Volatilität springt).
  [arXiv 2508.06788](https://arxiv.org/abs/2508.06788v2)
- **Andersen, Bollerslev, Diebold, Vega 2003, „Micro Effects of Macro Announcements“ (AER):** Schnelle Sprung-Anpassung, danach
  Volatilitätsclustering (klassische Referenz).
- **Eigene Vorbefunde:** Studie 6 H04/H05 (08:30/10:00-Reaktion → **Umkehr** über 30–55 min, 1m) ohne Überlebenden. Das ist bekannt;
  X01/X02 prüfen die **Fortsetzung über 5 min** tickgenau.

## 3. Stop-Kaskaden und Liquiditätskaskaden

- **Osler 2005, „Stop-loss orders and price cascades in currency markets“ (JIMF 24(2)):**
  - Stop-Orders sammeln sich jenseits von Marken.
  - Kursbewegungen werden dort ungewöhnlich schnell; Reaktionen auf Stop-Orders sind größer und länger als auf Take-Profit-Orders.
  - [NY Fed SR 150](https://www.newyorkfed.org/research/staff_reports/sr150.html), [RePEc](https://ideas.repec.org/p/fip/fednsr/150.html)
- **Osler 2003** (runde Zahlen, Take-Profit-Umkehr): im Projekt **verworfen** (ALPHA-004 M01/M02). Nicht erneut getestet.
- **Übertragung:** Marken mit Stop-Häufung im Index-Future sind das Vortages-RTH-Hoch/-Tief und das Overnight-Hoch/-Tief. Ein Bruch
  mit Volumen-Burst sollte kurzfristig nachlaufen.

## 4. Orderfluss-Imbalance und Intensität

- **Cont, Kukanov, Stoikov 2014:** Preisänderungen sind linear in der L1-OFI, kontemporär. Trade-Imbalance erklärt danach wenig;
  echte OFI braucht L1-Quotes (L4-M27, nicht testbar). Quelle: Hindsight.
- **Chordia, Roll, Subrahmanyam 2002/2005; Boehmer, Wu:** Imbalance ist persistent, die Rendite passt sich schnell an. Positive
  Beziehung zwischen Rendite und verzögerter Imbalance.
  [CEPR DP14462](https://repec.cepr.org/repec/cpr/ceprdp/DP14462.pdf), [Boehmer/Wu](https://www.cis.upenn.edu/~mkearns/finread/ssrn.pdf)
- **Baltussen et al. 2021 (JFE):** Intraday-Momentum über Gamma-Absicherung; Händler mit negativem Gamma handeln mit der Bewegung.
  [Da, intramom](https://www3.nd.edu/~zda/intramom.pdf)
- **„Push-Response“ 2025:** Auf große Fluss- oder Preis-„Pushes“ folgt Momentum bei manchen Lags und Umkehr bei anderen.
  [arXiv 2511.06177](https://arxiv.org/pdf/2511.06177v1)
- **Intensitäts-Bursts:** Selbsterregter Handel geht mit Volatilität und Drift-Bursts einher, als Zustand und nicht als
  Richtungsprognose. [arXiv 2408.06519](https://pdf.arxiv.org/pdf/2408.06519)
- **Drift-Bursts kehren meist um.** [arXiv 2601.08974](https://arxiv.org/pdf/2601.08974)
- **Hawkes-OFI im BANKNIFTY:** gemischte Richtungsassoziation. [arXiv 2507.22712](https://arxiv.org/html/2507.22712v2)
- **Eigene Vorbefunde:**
  - Hawkes-Proxy (S3 G11, 30 min): getestet.
  - Intensitäts-Burst (S6 H09, 30 min): getestet.
  - Drift-Burst-Umkehr (S6 H11, 60 min) und Extrem-Minuten (S2 G05): getestet.
  - PULSE IMPULSE/SWEEP/FLOW/ABSORB/RETEST: verworfen.
  - VPIN: verworfen (ALPHA-004 M06; Andersen/Bondarenko, Hindsight).

## 5. Großorders

- **Chan/Fong 2000; Kyle 1985:** Großorders tragen Information.
- **Eigener Vorbefund:** S6 H08 (Großorder-Imbalance 60/60 min) getestet. Ein **einzelner** Groß-Print als Sekunden- bis
  Minutenereignis wurde nicht getestet.

## 6. Ausgeschlossen (verworfen oder nicht testbar)

| Konzept | Grund |
|---|---|
| Runde Zahlen (Kaskade/TP-Umkehr) | ALPHA-004 M01/M02 |
| VPIN | ALPHA-004 M06 |
| Absorption/Iceberg | PULSE ABSORB, L4-M36 |
| Sweep-Umkehr | PULSE SWEEP, L4-M74 |
| L1-OFI | L4-M27, keine Quotes |
| Pre-Release-Drift | kein Veröffentlichungskalender |
| FOMC 14:00 erste Minuten | ≈ 28 Ereignisse in DEV, Gate (≥ 200 Trades) strukturell unerreichbar |
| News-Sentiment | L4-M88 |
| Limit-Scalps | siehe Abschnitt 1 |
