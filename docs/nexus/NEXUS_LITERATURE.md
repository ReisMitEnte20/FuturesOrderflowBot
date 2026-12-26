# NEXUS – Literaturübersicht: ökonomisch begründete Intraday-Mechanismen für MNQ (Ausführung) mit ES (Information)

**Stand:** 26.12.2026 · **Status:** abgeschlossen (je Thema inkrementell gespeichert)
**Ablage:** `docs/nexus` (Worktree FOB-nexus, Branch feature/project-nexus) · reine Literaturarbeit: keine Projektdaten an externe
Dienste, keine Ergebnisse auf Projektdaten berechnet, keine Käufe, keine Logins.

---

## 0. Methode

**Suche (26.12.2026):**
- Werkzeuge: WebSearch (Standardmodus) und WebFetch auf Abstract- bzw. Volltextseiten (arXiv q-fin, SSRN, NBER, RePEc/IDEAS,
  EconPapers, Federal Reserve, Verlagsseiten, CME Group).
- Suchbegriffe ausschließlich generisch (Thema, Autor, Titel), z. B. „Micro E-mini price discovery“, „Hasbrouck intraday price
  formation E-mini“, „lead-lag E-mini Nasdaq-100 high frequency“, „cross-impact order flow imbalance“, „trade size information
  futures stealth trading“, „order flow imbalance trade flow imbalance“, „market intraday momentum replication“, „long memory order
  signs futures“, „HAR intraday volatility periodicity“, „Kyle lambda trades futures invariance“, „VPIN critique“, „square-root
  impact futures“, „intraday time-series momentum futures“, „trend day classification“.
- **Zugangsregel:** keine Paywall-Umgehung, keine Schattenbibliotheken, keine Login-Tricks. Wo nur ein Abstract frei war, steht
  „Abstract“.

**Zugangsklassen (Spalte „Zugang“):**

| Klasse | Bedeutung |
|---|---|
| **Volltext** | Volltext (bzw. der genannte Teil) in dieser Sitzung selbst geöffnet |
| **Abstract** | Abstract-Seite (Verlag, arXiv, IDEAS, EconPapers, Fed) in dieser Sitzung direkt geöffnet oder als Abstract-Text im Suchtreffer |
| **Zusammenfassung** | nur Suchmaschinen-Zusammenfassung, Sekundärquelle oder Querverweis auf frühere GENESIS-Literatur (dort [V]/[S]) ohne erneutes Öffnen |

**Abgleich mit dem Projektstand (nur gelesen):** `docs/genesis/MECHANISMUS_INVENTAR.md` (187 Einträge, L4-/G-/ALPHA-004-Listen),
`GENESIS_RESEARCH_REGISTER.md`, Protokolle/Ergebnisse S2–S41, `LITERATUR_HYPOTHESEN_2026-12-25.md` (K1–K9),
`STUDY12_LITERATUR.md`, `STUDY13_LITERATUR.md`, Hindsight (Bank FuturesOrderflowBot). Quellen, die dort schon ausgewertet sind,
werden nur querverwiesen („→ LIT-HYP“, „→ S12-LIT“, „→ S13-LIT“) und nicht wiederholt.

**Evidenzqualität:** **A** = stark/repliziert · **B** = Einzelstudie · **C** = schwach, anekdotisch oder reine Methodik.

**Flags in der Spalte „Übertragbarkeit“:** **[L1]** braucht Bid/Ask-Quotes · **[L2]** braucht Orderbuch · **[ms]** wirkt unterhalb
unserer Latenz (100 ms) bzw. Zeitstempelgenauigkeit · **[Opt]** braucht Optionsdaten.

### 0.1 Kostenhürde in Einheiten der Volatilität (Rechnung, Annahmen in Klammern)

Faustformel: Bei einer ±1-Position nach dem Vorzeichen eines Signals mit Korrelation ρ zur Rendite über den Horizont h gilt
brutto je Trade ≈ ρ · σ_h · √(2/π) (normalverteilte Rendite). Daraus folgt die nötige Korrelation für den Break-even.

| | MNQ | MES |
|---|---|---|
| Kosten je Rundreise (0,50 USD/Seite + 1 Tick Slippage/Seite) | 4 Ticks = 1,0 NQ-Punkt | 2,8 Ticks = 0,7 ES-Punkte |
| in bp (Annahme NQ 20.000 / ES 5.000) | ≈ 0,5 bp | ≈ 1,4 bp |
| σ über 30 min (Annahme Tagesvola RTH 1,2 % bzw. 1,0 %, 390 min) | ≈ 67 Pkt ≈ 270 Ticks | ≈ 14 Pkt ≈ 55 Ticks |
| nötiges ρ für Break-even, 30 min | ≈ 1,9 % | ≈ 6,3 % |
| nötiges ρ für Break-even, 120 min | ≈ 0,9 % | ≈ 3,2 % |

**Folgerungen (Rechnung):**
1. **MNQ ist je Volatilitätseinheit etwa 3-mal billiger als MES.** Ausführung in MNQ ist richtig; ein Signal, das nur in MES
   handelbar wäre, braucht eine etwa 3-mal stärkere Prognose.
2. **Unsere gemessenen 0,5–4 Ticks auf 2–30 min** entsprechen ρ ≈ 1–2 %. Das ist der typische Informationsgehalt von
   Mikrostruktur-Signalen; er zerfällt meist schneller, als σ mit dem Horizont wächst.
3. **Auf 60–120 min reicht rechnerisch ρ ≈ 1 % für den Break-even, aber die Teststärke fehlt:** t ≈ ρ · √N. Mit ≈ 1.900 Tagen ×
   3 nicht überlappenden 120-min-Fenstern (N ≈ 5.700) gibt ρ = 1 % nur t ≈ 0,75. Ein **nachweisbarer** Effekt (t ≥ 3) braucht
   ρ ≈ 4 %, das wären ≈ 17 Ticks brutto je Trade. Auf langen Horizonten ist also nicht die Kostenhürde der Engpass, sondern ein
   Signal mit ρ ≥ 3–4 %, das sich über 60–120 min hält.

---

## 1. Preisfindung E-mini vs. Micro E-mini; ES ↔ NQ Lead-Lag

**Kurzfazit:**
- Die Preisfindung im Index-Komplex liegt im E-mini (Hasbrouck 2003; Kurov/Lasser 2004). Micro E-minis gibt es erst seit Mai 2019.
  **Eine begutachtete Studie zum Informationsanteil der Micros wurde nicht gefunden** (Lücke). Plausibel, aber nicht belegt: MNQ ist
  ein Satellit, sein Preis folgt NQ per Arbitrage innerhalb von Millisekunden; MNQ-eigener Aggressorfluss ist überwiegend Retail.
- Lead-Lag zwischen eng verbundenen Märkten spielt sich in **Millisekunden** ab (Laughlin et al. 2014; Dobrev/Schaumburg 2026:
  Abhängigkeit nur bei Lags der Mikrowellen-Latenz, keine bei längeren Lags). Mit 100 ms Latenz ist das nicht erreichbar.
- **Zeitstempel-Vorbehalt:** Unsere MNQ- und ES-Ticks haben „millisekundenähnliche“ Zeitstempel aus einem Datenfeed. Bei asynchroner
  Beobachtung verzerren naive Korrelationen (Epps-Effekt); nötig sind Hayashi-Yoshida- bzw. Punktprozess-Schätzer (Huth/Abergel 2014;
  Shiotani/Hayashi/Koike 2026). **Jede scheinbare ES→MNQ-Führung unter ≈ 1 s gilt bis zum Gegenbeweis als Feed-Artefakt.**
- ES ↔ NQ auf Minutenebene: **keine direkte Studie gefunden.** Unsere S21 (Divergenz/SMT), S38 (LAG, SMT) und S41 (Spread-Mean-Reversion)
  sind negativ.

| Quelle | DOI/URL | Zugang | Kernaussage | Daten | Mechanismus | Gegenargument/Gegenstudie | Übertragbarkeit MNQ/ES | Ähnliche GENESIS-Studien | Umsetzung | Evidenz |
|---|---|---|---|---|---|---|---|---|---|---|
| Hasbrouck 2003, „Intraday Price Formation in U.S. Equity Index Markets“ (JF 58(6), 2375–2400) | 10.1046/j.1540-6261.2003.00609.x (laut EconPapers-Treffer); [IDEAS](https://ideas.repec.org/a/bla/jfinan/v58y2003i6p2375-2400.html), WP [NYU FIN-00-046](https://archive.nyu.edu/handle/2451/27374) | Abstract (Suchtreffer, + WP-Zusammenfassung) | Für S&P 500 und Nasdaq-100 findet der Großteil der Preisfindung im E-mini statt; E-mini führt regulären Future und ETFs. Ohne E-mini (S&P 400) teilen Future und ETF | US-Index-Futures + ETFs, VECM/Information Shares, bis 1-s-Auflösung; Zeitraum im Abstract nicht genannt (WP von 2000) | Informierte Händler wählen das billigste, gehebelte, elektronische Instrument | Vor-HFT-Ära; heute läuft die Preisfindung im ms-Bereich und verteilt sich auch auf ETF/Aktien (eine Suchtreffer-Angabe „E-mini ≈ 6,26 × wichtiger als SPY“ ließ sich keiner Quelle sicher zuordnen und wird nicht verwendet) | **gering** als Signal **[ms]**; strukturell wichtig: Information sitzt in ES/NQ, nicht in MNQ | G25 (NICHT TESTBAR, NQ-Trades fehlen); S38 LAG; S21 | Keine Regel. Höchstens beschreibend: Anteil der MNQ-15-min-Rendite, der durch ES-Fluss vs. MNQ-Fluss erklärt wird | **A** |
| Kurov, Lasser 2004, „Price Dynamics in the Regular and E-Mini Futures Markets“ (JFQA 39(2), 365–384) | DOI unklar; [IDEAS](https://ideas.repec.org/a/cup/jfinqa/v39y2004i02p365-384_00.html) | Abstract (Suchtreffer) | Preisfindung wird in den E-mini-Kontrakten (S&P 500, Nasdaq-100) angestoßen; Locals handeln informiert im E-mini um große Parkett-Trades | regulärer vs. E-mini-Future S&P 500/Nasdaq-100; Zeitraum unklar | Beobachtung des Parketts → informierter E-mini-Handel; geringere Kosten | Parkett existiert nicht mehr; Ergebnis historisch | **gering** **[ms]** | G25 | keine | **A** (zusammen mit Hasbrouck) |
| Laughlin, Aguirre, Grundfest 2014, „Information Transmission between Financial Markets in Chicago and New York“ (Financial Review 49(2), 283–312) | [arXiv 1302.5966](https://arxiv.org/abs/1302.5966v1), [IDEAS](https://ideas.repec.org/a/bla/finrev/v49y2014i2p283-312.html) | Abstract (Suchtreffer) | Einweg-Latenz Chicago–NY sank 2010–2012 um ≈ 3 ms; ≈ 20 % des SPY-Handels lassen sich als direkte Reaktion auf ES-Preisänderungen identifizieren | ES (CME, ms-Zeitstempel) vs. SPY/Aktienbücher NJ, 558 Handelstage | Latenzarbitrage: ES führt, ETF/Aktien folgen in ms | – (deskriptiv; konsistent mit Budish/Cramton/Shim, → LIT-HYP) | **gering** **[ms]**: Führung in Millisekunden; bei 100 ms und Feed-Zeitstempeln tot | S38 LAG (30 s Partner-Rendite, negativ), S21 | Nur Falsifikationscheck (→ LIT-HYP §4): MNQ-Reaktion t+100 ms…t+5 s nach ES-Extremen; < 0,5 Tick → Thema beenden | **A** |
| Huth, Abergel 2014, „High frequency lead/lag relationships – Empirical facts“ (J. Empirical Finance) | [arXiv 1111.7103](https://www.arxiv.org/pdf/1111.7103) | Zusammenfassung (→ LIT-HYP [V]) | Liquideres Instrument führt; Lead-Lag messbar mit Hayashi-Yoshida auf Tickdaten; naive Marktorder-Strategie schlägt den Spread nicht | Futures/Aktien, Tickdaten | Informations- und Liquiditätsgefälle | Profit nur mit Limit-Orders + L1 (Poutré et al. 2024, → LIT-HYP) | **gering** **[ms]** **[L1]** | S21, S38 LAG, S41 | keine; Methode (HY-Schätzer) für jede ES/MNQ-Lead-Lag-Diagnose verwenden | **A** |
| Dobrev, Schaumburg 2026 (frühere Fassungen 2015–2018), „High-Frequency Cross-Market Trading: Model-Free Measurement and Testable Implications“ (GWU WP 2026-011) | [EconPapers](https://econpapers.repec.org/RePEc:gwc:wpaper:2026-011); [Liberty Street 2015](https://libertystreeteconomics.newyorkfed.org/2015/08/high-frequency-cross-market-trading-in-us-treasury-markets.html) | Abstract | Cross-Market-Abhängigkeit (Treasury- und Aktien-Kassa/Futures 2010–2024) ist scharf bei Lags der Mikrowellen-Latenz lokalisiert; bei längeren Lags keine Ablehnung der Unabhängigkeit; Aktivität steigt in Stress und nach FOMC | US-Treasury- und Aktien-Kassa-/Futures-Transaktionen 2010–2024 | Verknüpfte Order-Ausführungen (HFT-Arbitrage) | – | **gering** **[ms]**: bestätigt, dass Cross-Market-Kopplung unter unserer Latenz endet | S38 LAG, S21 | keine | **B** |
| Shiotani, Hayashi, Koike 2026, „On lead-lag estimation of non-synchronously observed point processes“ | [arXiv 2601.01871](https://arxiv.org/abs/2601.01871) | Abstract | Lead-Lag als Lage des schärfsten Peaks der Cross-Pair-Korrelationsfunktion; Kernschätzer verbessert die Dobrev/Schaumburg-Zählmethode | Methodik + HF-Beispiel | – | – | Methode für Zeitstempel-QA (MNQ vs. ES) | – | QA-Werkzeug, kein Signal | **C** (Methodik) |
| Micro-E-mini-Preisfindung (Lücke) | [CME 2026, „Why contract size matters“](https://www.cmegroup.com/news/2026/why-contract-size-matters-in-todays-markets.html) | Zusammenfassung | Keine begutachtete Studie gefunden; CME behauptet einen Beitrag unabhängiger Händler zur Preisfindung (Werbeaussage ohne Zahlen) | – | – | Retail-Fluss in Micros ist laut CFTC (Ferko/Mixon/Onur 2024, → LIT-HYP) nur als Tagesposition belegt | – | G25 | – | **C** |

---

## 2. Cross-Market-Orderfluss (Fluss in einem Index-Future sagt einen anderen voraus)

**Kurzfazit:**
- Orderfluss hat eine starke **gemeinsame Komponente**, die etwa die Hälfte der gemeinsamen Renditebewegung erklärt (Hasbrouck/Seppi
  2001); Indexzugehörigkeit treibt korrelierten Fluss (Harford/Kaul 2005). Das ist **kontemporär**, nicht prognostisch.
- **Prognostischer Cross-Impact** existiert, aber nur über wenige Minuten und mit negativem Out-of-sample-R² (Cont/Cucuringu/Zhang:
  1-min-OOS-R² −0,37 → −0,10 mit Cross-Asset-OFI), ohne Kosten und mit L2-Buchdaten.
- Für uns: ES-Aggressorfluss → MNQ-Rendite auf 2–30 min ist durch S21/S38/S41 praktisch abgedeckt (brutto 0,6–3 Ticks).
  Ungetestet ist nur die **Flussvariante auf 60–120 min** (ES-Delta → MNQ), für die die Literatur **keine** Evidenz liefert.

| Quelle | DOI/URL | Zugang | Kernaussage | Daten | Mechanismus | Gegenargument/Gegenstudie | Übertragbarkeit MNQ/ES | Ähnliche GENESIS-Studien | Umsetzung | Evidenz |
|---|---|---|---|---|---|---|---|---|---|---|
| Hasbrouck, Seppi 2001, „Common Factors in Prices, Order Flows, and Liquidity“ (JFE 59(3), 383–411) | [IDEAS](https://ideas.repec.org/a/eee/jfinec/v59y2001i3p383-411.html); WP [NYU](https://archive.nyu.edu/handle/2451/26848) | Abstract (Suchtreffer) | Renditen und Orderflüsse haben gemeinsame Faktoren; Gemeinsamkeit im Fluss erklärt ≈ die Hälfte der gemeinsamen Renditebewegung; Liquiditäts-Gemeinsamkeit klein | 30 Dow-Aktien, Intraday-Intervalle (Details unklar) | Marktweite (Index-)Flüsse bewegen alle Preise | kontemporär, keine Prognose | **mittel** als Zerlegung: MNQ-Fluss = ES-erklärter (gemeinsamer) + idiosynkratischer Teil | K9/H-F (→ LIT-HYP), S38 SMT/LAG, S21 | Beschreibend: Anteil gemeinsamer vs. idiosynkratischer Fluss je 15 min; als Regel nur, wenn idiosynkratischer NQ-Fluss auf ≥ 60 min fortsetzt (unbelegt) | **A** (Kommunalität vielfach repliziert) |
| Harford, Kaul 2005, „Correlated Order Flow: Pervasiveness, Sources, and Pricing Effects“ (JFQA 40(1), 29–55) | 10.1017/S0022109000001733 (aus Cambridge-ID abgeleitet); [IDEAS](https://ideas.repec.org/a/cup/jfinqa/v40y2005i01p29-55_00.html) | Abstract | Für S&P-500-Aktien sind gemeinsame Effekte in Fluss und Rendite stark, bei Nicht-Indexaktien schwach; Indexeffekte dominieren; korrelierter Fluss treibt gemeinsame Renditen | US-Aktien, Indexaufnahme-Ereignisstudie | Index-Handel (Futures/ETF/Arbitrage) erzeugt korrelierten Fluss | „nicht durchgängig“ (Autoren) | **gering** (Aktien-Querschnitt) | – | keine | **B** |
| Cont, Cucuringu, Zhang 2021/2023, „Cross-Impact of Order Flow Imbalance in Equity Markets“ | [arXiv 2112.13213](https://arxiv.org/abs/2112.13213) | Volltext (HTML, ≈ 75 % gelesen) | Integrierte Mehrstufen-OFI erklärt Impact; kontemporär keine Zusatzkraft durch Cross-Terme; verzögerte Cross-Asset-OFI verbessert 1-min-Prognosen (mittleres OOS-R² −0,37 → −0,10), Nutzen nur „bis einige Minuten“, schneller Zerfall; PnL ohne Kosten | Top-100 S&P-500-Aktien, LOBSTER/Nasdaq ITCH 2017–2019, 10 Buchstufen, 1-min | Cross-Impact durch korrelierte Händler/Arbitrage | OOS-R² bleibt negativ; Kosten ignoriert; Horizont Minuten | **gering** **[L2]**; Trade-Variante (signiertes Volumen) möglich, aber Horizont < Kostenhürde | L4-M28 (NICHT TESTBAR), S38 LAG/SMT, S21 | keine Richtungsregel; allenfalls ES-Fluss als Feature eines Volatilitätsmodells | **B** |
| Pasquariello, Vega 2015, „Strategic Cross-Trading in the U.S. Stock Market“ (Review of Finance) | DOI unklar | Zusammenfassung (Suchtreffer) | Tägliche Orderimbalance einer Aktie/Branche wirkt signifikant und persistent auf Renditen anderer Aktien/Branchen | US-Aktien, täglich | Strategischer informierter Handel über mehrere Titel | Tagesfrequenz; Aktien | **gering** | S21, S41 | keine | **B** |
| Takahashi 2025, „Returns and Order Flow Imbalances: Intraday Dynamics and Macroeconomic News Effects“ | [arXiv 2508.06788](https://arxiv.org/abs/2508.06788) | Zusammenfassung (→ S12-LIT, S13-LIT, LIT-HYP [V]) | ES: Preis- und Fluss-Schocks verpuffen in ≈ 1 s; Impact schwankt über den Tag, Makro-News verändern die Dynamik | ES, 1-s, SVAR je 15 min | Liquiditätsanbieter absorbieren Fluss sofort | – | **gering** **[ms]** | S12, S38 | keine | **B** |

---

## 3. Informationsgehalt der Trade-Größe (Groß-Trades, Block/Odd-Lot, Easley/O'Hara)

**Kurzfazit:**
- Theorie: Informierte handeln größer (Easley/O'Hara 1987). Empirie in Aktien: zuerst **mittlere** Größen (Stealth Trading, Barclay/
  Warner 1993, Chakravarty 2001), später **kleine** bzw. Odd Lots (O'Hara/Yao/Ye 2014). Die Größe, in der Information steckt,
  wandert mit der Marktstruktur – schlechte Voraussetzung für eine feste Regel.
- **Futures:** Im ES enthält der einzelne Trade wegen geclusterter Größen wenig Information über Positionen; Information kommt über
  passiven Positionsaufbau in die Preise (Onur/Roberts/Tuzun 2017) – der ist im Aggressor-Tape unsichtbar. KOSPI-200-Futures: kein
  Stealth-Effekt (Zusammenfassung).
- Eigene Befunde: Großorder-Imbalance (S6 H08), Großprint (S12 X06), Bubbles (S14/S15), BURST (S38) – alle negativ.

| Quelle | DOI/URL | Zugang | Kernaussage | Daten | Mechanismus | Gegenargument/Gegenstudie | Übertragbarkeit MNQ/ES | Ähnliche GENESIS-Studien | Umsetzung | Evidenz |
|---|---|---|---|---|---|---|---|---|---|---|
| Easley, O'Hara 1987, „Price, Trade Size, and Information in Securities Markets“ (JFE 19(1), 69–90) | DOI unklar; [EconPapers](https://econpapers.repec.org/RePEc:eee:jfinec:v:19:y:1987:i:1:p:69-90) | Zusammenfassung (Suchtreffer; Volltext-Kopie existiert, nicht geöffnet) | Informierte bevorzugen größere Orders; Preise hängen von der Größe ab, große Trades zu schlechteren Preisen; Größe und Reihenfolge zählen | Theorie (sequenzielles Handelsmodell) | Adverse Selektion: Market Maker preist Größe als Informationssignal | Spätere Empirie: Muster abgeschwächt/umgekehrt (Al-Haji, Zusammenfassung); Stealth Trading | **gering**: Größe im elektronischen Futures-Markt wird gesplittet (Metaorders) | S6 H08, S12 X06, S14/S15 BUB, L4-M35 | keine neue Regel (Familie getestet) | **A** (Theorie) / **C** (heutige Empirie) |
| Barclay, Warner 1993 (JFE) und Chakravarty 2001, „Stealth-trading: Which traders' trades move stock prices?“ (JFE 61, 289–307) | [EconPapers WP](https://econpapers.repec.org/RePEc:wpa:wuwpfi:0201003) | Zusammenfassung (Suchtreffer) | Mittlere Trade-Größen tragen überproportional zur kumulierten Preisänderung bei, vor allem durch Institutionelle | NYSE-Audit-Trail (Chakravarty) | Informierte verstecken sich in mittleren Größen | EFMA 2011: Effekt verschwindet bei Berücksichtigung der Größenhäufigkeit; Alberta-Thesis 1993–2013: heute kleine Trades; KOSPI-200-Futures 2010: kein Stealth-Effekt (alles Zusammenfassung) | **gering** | S6 H08, S12 X06 | Falls überhaupt: „mittlere ES-Größen-Imbalance“ (z. B. 5–19 Kontrakte) über 30–60 min → MNQ; Prior schwach, Familie nah an S6 H08 | **B** (umstritten) |
| O'Hara, Yao, Ye 2014, „What's Not There: Odd Lots and Market Data“ (JF 69(5), 2199–2236) | 10.1111/jofi.12185 | Abstract (Suchtreffer) | Odd Lots: Median 24 % der Trades, tragen 35 % der Preisfindung; ihr Fehlen verzerrt Imbalance-Maße | US-Aktien (TAQ + Odd Lots) | Informierte splitten in kleinste Größen, um unentdeckt zu bleiben | – | **gering**: Futures haben keine Odd Lots; Analogon wären 1-Lot-Trades (Algo-Slices) | S14/S15 (Bubble-Schwellen) | keine | **B** |
| Onur, Roberts, Tuzun 2017, „Trader Positions and Marketwide Liquidity Demand“ (FEDS 2017-103) | 10.17016/FEDS.2017.103; [Fed](https://www.federalreserve.gov/econres/feds/trader-positions-and-marketwide-liquidity-demand.htm) | Abstract (Suchtreffer) | Marktweite Liquiditätsnachfrage aus Positionsänderungen; passive Nachfrage bewegt Preise (+1 σ ≈ +0,5 Tick im ES); neue Information kommt beim passiven Positionsaufbau in den Preis; geclusterte Trade-Größen → einzelner Trade sagt wenig | Regulatorische Positionsdaten ES + 10y-Treasury-Futures | Große Händler bauen mit passiven Orders auf; Aggressor-Fluss ≠ Information | – | **gering**: Positionsdaten fehlen uns; passiver Aufbau ist im Aggressor-Tape unsichtbar | S14–S20 (Absorption = passiver Fluss, negativ), PULSE ABSORB | keine; stützt die Lesart, dass Aggressor-Größe allein kaum Information trägt | **B** |

---

## 4. Signiertes Volumen / Order-Flow-Imbalance (OFI)

**Kurzfazit:**
- Die klassische OFI (Cont/Kukanov/Stoikov 2014) misst Änderungen an Bid/Ask-Mengen **[L1]**, Mehrstufen-OFI braucht das Buch **[L2]**.
  Beides haben wir nicht. Berechenbar ist nur die **Trade-Flow-Imbalance** (TFI = signiertes Aggressor-Volumen, „Delta“).
- Die Beziehung Preis ↔ Fluss ist stark **kontemporär**, prognostisch aber schwach und kurzlebig (Chordia/Subrahmanyam 2004: positive
  Beziehung zu verzögerter Imbalance, im WP nach Kontrolle der aktuellen Imbalance verschwunden; Horizont bis 2002 auf ≈ 5 min
  geschrumpft, → LIT-HYP). Im ES verpuffen Fluss-Schocks in ≈ 1 s (Takahashi 2025).
- Vorteil unserer Daten: Börsen-Aggressorflag statt Lee-Ready/Bulk-Klassifikation – keine Klassifikationsfehler.

| Quelle | DOI/URL | Zugang | Kernaussage | Daten | Mechanismus | Gegenargument/Gegenstudie | Übertragbarkeit MNQ/ES | Ähnliche GENESIS-Studien | Umsetzung | Evidenz |
|---|---|---|---|---|---|---|---|---|---|---|
| Cont, Kukanov, Stoikov 2014, „The Price Impact of Order Book Events“ (J. Financial Econometrics 12(1), 47–88) | [arXiv 1011.6402](https://arxiv.org/abs/1011.6402) | Abstract | Kurzfristige Preisänderungen linear in der OFI am besten Bid/Ask, Steigung ∝ 1/Tiefe; Preis-Volumen-Beziehung verrauschter; Wurzelgesetz folgt aus Skalierung | 50 US-Aktien, NYSE TAQ | Angebot/Nachfrage am besten Kurs bestimmt die Preisänderung | kontemporär, keine Prognose | **gering** **[L1]** | L4-M27 (NICHT TESTBAR), S38 | keine | **A** |
| Chordia, Subrahmanyam 2004, „Order Imbalance and Individual Stock Returns: Theory and Evidence“ (JFE 72(3), 485–518) | 10.1016/S0304-405X(03)00175-2 (laut Suchtreffer); [IDEAS](https://ideas.repec.org/p/cdl/anderf/qt34k8f3pv.html) | Abstract (Suchtreffer) | Imbalancen seriell korreliert → positive Beziehung zwischen Rendite und verzögerter Imbalance; Imbalance-Strategien signifikant (täglich) | ≈ 1.322 NYSE-Aktien 1988–1998, täglich | Market Maker sagt den persistenten Teil der Imbalance nur teilweise voraus | WP: verzögerter Effekt verschwindet nach Kontrolle der aktuellen Imbalance; CRS 2005: Horizont auf ≈ 5 min geschrumpft (→ LIT-HYP) | **gering**: Tagesfrequenz, Aktien; heute arbitriert | S2 G08 (tägliche Imbalance-Umkehr, falsches Vorzeichen), S5 OF1/OFN | keine neue Regel | **B** |
| Silantyev 2019, „Order flow analysis of cryptocurrency markets“ (Digital Finance 1, 191–218) | 10.1007/s42521-019-00007-w | Zusammenfassung (Suchtreffer) | Trade-Flow-Imbalance erklärt kontemporäre Preisänderungen besser als aggregierte OFI (dünnes Buch, seltene Updates) | BitMEX XBTUSD-Perpetual | In dünnen Büchern ist der Trade das dominante Ereignis | Krypto ≠ CME; nur kontemporär | **mittel** als Beleg, dass TFI ein brauchbares Impact-Maß ist; kein Prognosebeleg | S38, PULSE FLOW | TFI als **Zustandsgröße** (Impact je Kontrakt, Kyle-λ, → Thema 9), nicht als Richtungssignal | **B** |
| Takahashi 2025 (siehe Thema 2) | [arXiv 2508.06788](https://arxiv.org/abs/2508.06788) | Zusammenfassung | ES-OFI-Schocks verpuffen in ≈ 1 s | ES 1-s | – | – | **gering** **[ms]** | S12, S38 | keine | **B** |

---

## 5. Futures-Mikrostruktur (CME-Index-Futures)

**Kurzfazit:**
- Die kurzfristige, aggressorbasierte Kante im E-mini gehört den schnellsten Firmen: Umsatz in wenigen HFT-Firmen konzentriert,
  bessere Latenz → bessere Performance, aggressive HFTs verdienen mehr als passive (Baron et al. 2019). Mit 100 ms sind wir
  strukturell die Letzten in diesem Spiel – deckungsgleich mit PULSE P1, S12, S14–S20, S38.
- Im Stress halten Intermediäre ihr Muster bei und fragen Sofortigkeit nach (Kirilenko et al. 2017) – das ist der Mechanismus hinter
  Drift-Bursts (K1 in LIT-HYP, nicht wiederholt).
- **Neu und für uns relevant:** Intraday-Handelsinvarianz im ES (Andersen/Bondarenko/Kyle/Obizhaeva): Renditevarianz je Transaktion
  hängt log-linear mit Steigung −2 von der Trade-Größe ab, über den Tagesverlauf und über Tage. Das ist ein **reines Trade-Maß für
  die Bewegungsgröße** (nicht die Richtung) und mit unseren Daten direkt rechenbar.

| Quelle | DOI/URL | Zugang | Kernaussage | Daten | Mechanismus | Gegenargument/Gegenstudie | Übertragbarkeit MNQ/ES | Ähnliche GENESIS-Studien | Umsetzung | Evidenz |
|---|---|---|---|---|---|---|---|---|---|---|
| Kirilenko, Kyle, Samadi, Tuzun 2017, „The Flash Crash: High-Frequency Trading in an Electronic Market“ (JF 72(3), 967–998) | 10.1111/jofi.12498 (laut Suchtreffer); [SSRN 1686004](https://papers.ssrn.com/ab_id=1686004) | Abstract (Suchtreffer) | HFT-Handelsmuster änderte sich im Crash nicht; HFTs verursachten ihn nicht, verstärkten ihn aber durch Nachfrage nach Sofortigkeit (WP 2014) | ES-Audit-Trail 3.–6.5.2010 | Inventargrenzen schneller Intermediäre, „hot potato“ | Einzelereignis | **gering** direkt; stützt Liquiditätsschock-Mechanismus | S6 H11, S12 X03, K1 (LIT-HYP) | keine neue Regel (K1 bereits vorgeschlagen) | **B** |
| Baron, Brogaard, Hagströmer, Kirilenko 2019, „Risk and Return in High-Frequency Trading“ (JFQA 54(3), 993–1024) | 10.1017/S0022109018001096 (aus Scopus-ID abgeleitet); [IDEAS](https://ideas.repec.org/a/cup/jfinqa/v54y2019i03p993-1024_00.html); [CFTC-WP 2014](https://www.cftc.gov/idc/groups/public/@economicanalysis/documents/file/oce_riskandreturn0414.pdf) | Abstract (Suchtreffer, inkl. WP-Ausschnitte) | Bessere Latenz-Rangplätze → bessere Performance (kurzlebige Information + Risikosteuerung); im E-mini-WP: Umsatz in wenigen Firmen, aggressive HFTs deutlich profitabler als passive | E-mini 2 Jahre (WP); publizierte Fassung mit Kolokations-Upgrades | Geschwindigkeit monetarisiert kurzlebige Information | – | **gering**: belegt, dass Sekunden-/Minuten-Aggressor-Kanten an die Schnellsten gehen | PULSE P1, S12, S38 | keine; Begründung, warum NEXUS-Horizonte ≥ 15 min sein müssen | **B** |
| Clark-Joseph 2013, „Exploratory Trading“ (Harvard-WP) | [NYU-Stern-Kopie](https://pages.stern.nyu.edu/~jh4/SternMicroMtg/Old/SternMicroMtg2013/Papers/ExploratoryTrdng.pdf) | Zusammenfassung (Suchtreffer) | HFTs im E-mini setzen „explorative“ aggressive Orders, um zu erkennen, wann Handeln vor künftiger Nachfrage profitabel ist; ≈ 40 % der HFT-Gewinne aus selbst initiierten Trades; nur 8 von 30 HFTs mit Gewinn auf aggressiven Orders | E-mini-Nachrichtendaten | Lernen über Nachfrage durch kleine Probes | WP, nicht publiziert (Stand Suchtreffer) | **gering** | S12 (Kaskaden), S14/S15 | keine | **C** |
| Andersen, Bondarenko, Kyle, Obizhaeva 2018, „Intraday Trading Invariance in the E-mini S&P 500 Futures Market“ (WP: NES WP 272 / CEFIR w0229) | [IDEAS](https://ideas.repec.org/p/cfr/cefirw/w0229.html), [EconPapers](https://econpapers.repec.org/RePEc:abo:neswpt:w0272) | Abstract | Renditevarianz je Transaktion ist log-linear mit Steigung −2 an die Trade-Größe gekoppelt, über den Tagesverlauf und über Tage; weicht klar von Hypothesen ab, die Vola an Transaktionszahl oder Volumen koppeln | ES 01/2008–11/2011 | Mikrostruktur-Invarianz (Kyle/Obizhaeva) auf Transaktionsebene | WP; Stichprobe vor 2012; für MNQ ungeprüft | **mittel–hoch** für **Bewegungsgröße** (nicht Richtung): nur Trades nötig | keine direkte; L4-M34/G23 (Volumen-Uhr, KEIN SIGNAL) | Beschreibend: je 5-min-Bucket log(σ²/N) gegen log(Q̄) auf MNQ und ES; hält Steigung ≈ −2, invarianzimplizite Vola als Prädiktor der Spanne der nächsten 30–60 min gegen HAR testen (Thema 8). Kostenhürde: dient als Filter „erwartete Spanne ≥ k · 4 Ticks“ | **B** |

---

## 6. Intraday-Renditeprognose (Intraday-Momentum, Tageszeit, letzte halbe Stunde, Opening Range) inkl. Replikationsfehlschlägen

**Kurzfazit:**
- Die Literatur (bis 2013/2020) ist stark: erste halbe Stunde → letzte halbe Stunde (Gao et al. 2018; OOS-R² ≈ 1,2 %), über 60 Futures
  1974–2020 (Baltussen et al. 2021), 16 Märkte (Li/Sakkas/Urquhart 2022). Mechanismen: spät informierte Händler, seltenes
  Rebalancing, **Short-Gamma-Hedging** (Optionen, LETFs).
- **Unsere eigenen Replikationen 2021–2024 sind negativ:** S24 (Gao, MNQ: jedes Jahr negativ, PF 0,75), S36 (NQ+ES: −3,64 USD/Tag,
  t −0,80; ausgerechnet große Tage am schlechtesten), S35 (Rauschband: DEV t 2,23, Test 2019/20 t 0,49), S37 (5-min-ORB: t 0,46).
- Erklärung laut Literatur: Gamma-Regime (0DTE, Market-Maker long gamma → Umkehr; → S13-LIT #1/#2), Kleintick-Trendkollaps (Kurth et
  al. 2026, Thema 12), Post-Publikations-Verfall. Ohne Optionsdaten **[Opt]** ist das Regime nicht beobachtbar.
- Unabhängige ORB-Replikation (5 Index-CFDs 2015–2026): brutto reproduziert, **netto ≈ 0** (Zusammenfassung).

| Quelle | DOI/URL | Zugang | Kernaussage | Daten | Mechanismus | Gegenargument/Gegenstudie | Übertragbarkeit MNQ/ES | Ähnliche GENESIS-Studien | Umsetzung | Evidenz |
|---|---|---|---|---|---|---|---|---|---|---|
| Gao, Han, Li, Zhou 2018, „Market Intraday Momentum“ (JFE 129(2), 394–414) | 10.1016/j.jfineco.2018.05.009 | Abstract (Suchtreffer) | Rendite der ersten halben Stunde (ab Vortagesschluss) sagt die letzte halbe Stunde voraus; OOS-R² ≈ 1,2 % (WP: R² 1,6 %, 2,6 % mit 12. Halbstunde); stärker an volatilen, umsatzstarken und Nachrichtentagen; auch in S&P-Futures und 10 weiteren ETFs | SPY 1993–2013, 30-min | Spät informierte Händler, seltenes Rebalancing | **S24** (MNQ 2021–24 jedes Jahr negativ), **S36** (NQ+ES −3,64 USD/Tag); LIT-HYP: ONFH für ES schwach, nach 2014 brutto ≈ 0 [S] | **hoch** technisch, empirisch 2021–24 **tot** | L4-M01 (H4-I01 verworfen), S24, S36 | keine (verworfen) | **A** historisch / **C** aktuell |
| Baltussen, Da, Lammers, Martens 2021, „Hedging Demand and Market Intraday Momentum“ (JFE 142(1), 377–403) | 10.1016/j.jfineco.2021.04.029; [WP nd.edu](https://www3.nd.edu/~zda/intramom.pdf) | Abstract (Suchtreffer; → LIT-HYP [V]) | Rendite des restlichen Tages sagt die letzten 30 min positiv voraus, in > 60 Futures 1974–2020; kehrt über die Folgetage um; stärker bei negativerem Gamma | > 60 Futures (Aktien, Anleihen, Rohstoffe, FX), 1974–2020 | Short-Gamma-Hedging von Options-Market-Makern und LETFs handelt mit dem Preis | Hohes MM-Netto-Gamma → Umkehr (Adams et al., → S13-LIT); 0DTE eher dämpfend (→ LIT-HYP); eigene S36 | **mittel** **[Opt]**: ohne Gamma-Daten nicht konditionierbar | S24, S36, K3 (LIT-HYP), A1 (S13-LIT) | K3 aus LIT-HYP (größenkonditionierter Schlussfluss), hier nicht wiederholt | **A** (breit), regimeabhängig |
| Li, Sakkas, Urquhart 2022, „Intraday time series momentum: Global evidence and links to market characteristics“ (J. Financial Markets 57) | 10.1016/j.finmar.2021.100619 | Abstract | Intraday-TSMOM in den meisten von 16 entwickelten Märkten in- und out-of-sample signifikant; stärker bei niedriger Liquidität, hoher Vola und diskreter Informationsankunft | 16 Index-Märkte, Hochfrequenz; Zeitraum im Abstract nicht genannt | Mikrostruktur + Verhaltensfaktoren | Kosten im Abstract nicht erwähnt; eigene S36 | **mittel**: Konditionierung auf „hohe Vola + diskrete Information“ wäre neu, aber S36 fand große Tage am schlechtesten | S24, S36, L4-M01 | keine eigenständige Regel; höchstens Konditionierungshypothese mit Kalender (Thema 13) | **B** |
| Zarattini, Aziz, Barbon 2024, „Beat the Market: An Effective Intraday Momentum Strategy for S&P500 ETF (SPY)“ | [IDEAS rp2497](https://ideas.repec.org/p/chf/rpseri/rp2497.html) | Zusammenfassung (→ LIT-HYP [V]) | Rauschband um den Eröffnungskurs + VWAP-Trailing auf SPY profitabel | SPY, 1-min (Zeitraum hier nicht geprüft) | Ungleichgewicht von Angebot/Nachfrage, Gamma | SPY-Replikation nach Publikation schwach (→ LIT-HYP [S]); eigene S35-Testphase t 0,49 | **hoch** (getestet) | S11 C02, C02X, **S35** | keine (Familie geschlossen, nicht mehr blind) | **B** |
| Zarattini, Aziz 2023, „Can Day Trading Really Be Profitable?“ (SSRN 4416622) | [SSRN 4416622](https://papers.ssrn.com/abstract=4416622) | Abstract (Suchtreffer) | 5-min-ORB auf QQQ 2016–2023 schlägt passives QQQ deutlich | QQQ/TQQQ, 5-min | Eröffnungsungleichgewicht setzt sich fort | Replikation auf 5 Index-CFDs 2015–2026: brutto reproduziert, netto ≈ 0 ([mql5-Blog](https://www.mql5.com/en/blogs/post/776235), Zusammenfassung); eigene S22/22B/23, **S37** t 0,46 | **hoch** (getestet) | L4-M08, S22/22B/23, S37 | keine (verworfen) | **C** |
| Zhang, Hua 2024, „Market Predictability Before the Closing Bell Rings“ (Risks 12(11):180) | [IDEAS](https://ideas.repec.org/a/gam/jrisks/v12y2024i11p180-d1519783.html) | Zusammenfassung (→ S13-LIT) | Letzte 30 min von SPY/QQQ aus Overnight-Rendite und Mittags-Halbstunden prognostizierbar; bekannte Effekte schwächer geworden | SPY/QQQ, Bayes-Regression | wie oben | – | **mittel** | S24, S36, A2 (S13-LIT) | A2 aus S13-LIT, hier nicht wiederholt | **B** |

---

## 7. Persistenz des Orderflusses (Langzeitgedächtnis der Vorzeichen, Metaorder-Splitting)

**Kurzfazit:**
- Das Vorzeichen von Marktorders hat ein **Langzeitgedächtnis** (Lillo/Farmer 2004). Ursache ist überwiegend **Splitting** großer
  Metaorders, nicht Herding (Tóth et al. 2015); das Lillo-Mike-Farmer-Modell (2005) ist mit Kontodaten quantitativ bestätigt
  (Sato/Kanazawa 2023).
- Trotzdem bleiben Renditen nahezu unkorreliert: Die Liquidität passt sich asymmetrisch an, vorhersehbarer Fluss hat kleineren Impact.
  **Vorzeichen-Persistenz ist keine Renditeprognose.**
- Mit Aggressorflags ist die Vorzeichen-Autokorrelation für MNQ und ES direkt messbar – brauchbar als **Zustandsgröße**
  („Metaorder-Aktivität“), nicht als Richtung. Nahe Proxys sind getestet: S3 G11 (Hawkes), S3 G20 (Propagator-Residuum), G03/PULSE FLOW
  (Überraschung vs. vorhersagbarer Fluss) – alle negativ.

| Quelle | DOI/URL | Zugang | Kernaussage | Daten | Mechanismus | Gegenargument/Gegenstudie | Übertragbarkeit MNQ/ES | Ähnliche GENESIS-Studien | Umsetzung | Evidenz |
|---|---|---|---|---|---|---|---|---|---|---|
| Lillo, Farmer 2004, „The Long Memory of the Efficient Market“ (Studies in Nonlinear Dynamics & Econometrics) | [arXiv cond-mat/0311053](https://arxiv.org/abs/cond-mat/0311053) | Zusammenfassung (→ LIT-HYP [V]) | Vorzeichen von Marktorders sind langzeitkorreliert (Potenzgesetz); Markt bleibt effizient, weil Liquidität asymmetrisch reagiert | LSE-Aktien, Tick-Ebene | Splitting + Liquiditätsanpassung | Bouchaud et al. 2004 (→ LIT-HYP): Renditen bleiben fast unkorreliert | **mittel** messbar, **gering** als Signal | S3 G11/G20, G03, PULSE FLOW | Diagnose: Vorzeichen-ACF der Aggressor-Trades je 30 min als Zustandsvariable | **A** |
| Lillo, Mike, Farmer 2005, „Theory for long memory in supply and demand“ (Phys. Rev. E 71) | – (über Sato/Kanazawa zitiert) | Zusammenfassung (Suchtreffer) | Splitting mit potenzgesetzlich verteilten Metaorder-Größen sagt den Exponenten der Vorzeichen-Autokorrelation voraus | Theorie | Metaorder-Größenverteilung → Makro-Korrelation | – | **gering** | S3 G20 | keine | **A** (bestätigt) |
| Tóth, Palit, Lillo, Farmer 2015, „Why is equity order flow so persistent?“ (JEDC 51, 218–239) | 10.1016/j.jedc.2014.10.007; [arXiv 1108.1632](https://arxiv.org/abs/1108.1632v1) | Abstract (Suchtreffer) | Auf Skalen unter einigen Stunden ist Persistenz überwiegend Splitting, nicht Herding; auf längeren Skalen sind Händler eher antikorreliert (Preprint) | LSE mit Mitglieds-IDs | Metaorder-Ausführung über Stunden | Broker-Fluss verzerrt (Autoren) | **gering** (keine IDs im Tape) | S6 H08, PULSE FLOW | keine | **B** |
| Sato, Kanazawa 2023, „Inferring Microscopic Financial Information from the Long Memory in Market-Order Flow“ (PRL 131, 197401) | 10.1103/PhysRevLett.131.197401; [arXiv 2301.13505](https://arxiv.org/abs/2301.13505v2) | Abstract (Suchtreffer) | LMF-Vorhersage stimmt quantitativ; aus dem Vorfaktor der ACF lässt sich die Zahl splittender Händler schätzen | TSE, Kontodaten, > 9 Jahre | wie LMF | nur Aktien Japan | **gering–mittel** (nur als Zustandsmaß) | – | keine Richtungsregel | **A−** |

---

## 8. Volatilitäts-Kompression/-Expansion (Clustering, Spannen, Intraday-Volatilitätsprognose, Periodizität)

**Kurzfazit:**
- **Die Bewegungsgröße ist prognostizierbar** (stärkste Evidenz dieser Übersicht): Volatilitätsclustering und Langzeitgedächtnis (HAR,
  Corsi 2009), ausgeprägte Intraday-Periodizität (Andersen/Bollerslev 1997; Engle/Sokalska 2012: Tag × Tageszeit × Intraday-GARCH),
  Spannen-Modelle (Chou 2005: CARR schärfer als GARCH).
- **„Kompression → Ausbruch“ hat keine akademische Grundlage** (nur NR4/NR7-Praktikerliteratur nach Crabel). Was HAR stützt, ist eine
  **Größenaussage**: Liegt die aktuelle Vola weit unter dem Wochen-/Monatsniveau, steigt die erwartete Spanne gegenüber jetzt – die
  **Richtung** folgt daraus nicht. Narrow-Range-Ausbruch als Richtung ist verworfen (L4-M26/H4-D11).
- **Vorzeichen aus Volatilität** (Christoffersen/Diebold 2006) gibt es nur bei Erwartungswert ≠ 0 und auf mittleren Horizonten; intraday
  ist der Erwartungswert ≈ 0 → für uns irrelevant.

| Quelle | DOI/URL | Zugang | Kernaussage | Daten | Mechanismus | Gegenargument/Gegenstudie | Übertragbarkeit MNQ/ES | Ähnliche GENESIS-Studien | Umsetzung | Evidenz |
|---|---|---|---|---|---|---|---|---|---|---|
| Andersen, Bollerslev 1997, „Intraday Periodicity and Volatility Persistence in Financial Markets“ (J. Empirical Finance 4(2–3), 115–158) | 10.1016/S0927-5398(97)00004-2 (laut Suchtreffer); [IDEAS](https://ideas.repec.org:443/a/eee/empfin/v4y1997i2-3p115-158.html) | Abstract (Suchtreffer) | Ausgeprägte Intraday-Periodizität der Volatilität (FX, Aktienmarkt) verzerrt die Dynamik von HF-Renditen; erst nach Filterung zeigt sich die Persistenz | DM/USD 5-min + Aktienmarkt (Instrument nicht geprüft) | Eröffnung/Schluss, Nachrichtenkalender, Session-Überlappungen | – | **hoch** (nur Trades/Bars nötig) | L4-M119/G18 (OFFEN, Sekunden), ALPHA-004 M11 (Tageszeit-Normierung der Stops, verworfen) | Periodizitätsbereinigte RV je 5-min-Slot (Mittel gleicher Slots über 20–60 Tage) als Basis jeder Größenprognose | **A** |
| Corsi 2009, „A Simple Approximate Long-Memory Model of Realized Volatility“ (J. Financial Econometrics 7(2), 174–196) | DOI unklar; [SSRN 1365738](https://papers.ssrn.com/abstract=1365738) | Abstract (Suchtreffer) | HAR-RV: Kaskade aus Tages-, Wochen-, Monats-RV; reproduziert die Stilfakten trotz fehlendem echten Langzeitgedächtnis; sehr gute OOS-Prognosen; Standard-Benchmark | Hochfrequenz-RV | Heterogene Händlerhorizonte | – | **hoch** | L4-M20 (HAR-Semivarianz für Größe/Stop, verworfen H4-E03 – als Sizing, nicht als Gate) | Intraday-HAR: log RV(t, t+h) auf log RV Tag/Woche/Monat + letzte 30/60 min (periodizitätsbereinigt) + Ereignis-Dummy | **A** |
| Engle, Sokalska 2012, „Forecasting intraday volatility in the US equity market. Multiplicative component GARCH“ (JFEc 10(1), 54–83) | [IDEAS](https://ideas.repec.org/a/oup/jfinec/v10yi1p54-83.html) | Abstract (Suchtreffer) | Bedingte Varianz = Tages- × Tageszeit- × stochastische Intraday-Komponente; Pooling verbessert Prognosen | 10-min-Renditen, > 2.500 US-Aktien | wie oben | – | **hoch** | wie oben | Alternative zu HAR für 10–30-min-Buckets | **A−** |
| Chou 2005, „Forecasting Financial Volatilities with Extreme Values: The CARR Model“ (JMCB 37(3), 561–582) | [IDEAS](https://ideas.repec.org/a/mcb/jmoncb/v37y2005i3p561-82.html) | Abstract (Suchtreffer) | Dynamisches Modell der High-Low-Spanne (ACD-artig); OOS schärfer als GARCH(1,1) | S&P 500 täglich/wöchentlich | Spanne ist effizienter Vola-Schätzer (Parkinson) | nur Tages-/Wochenebene | **hoch** (Spanne direkt aus Ticks) | – | Spanne der nächsten 60/120 min direkt prognostizieren; Zielgröße für das Kosten-Gate (Thema 13) | **B** |
| Christoffersen, Diebold 2006, „Financial Asset Returns, Direction-of-Change Forecasting, and Volatility Dynamics“ (Management Science 52(8), 1273–1287) | 10.1287/mnsc.1060.0520; [NBER w10009](https://www.nber.org/papers/w10009) | Abstract (Suchtreffer; NBER-PDF verweigerte den Abruf) | Volatilitätsabhängigkeit erzeugt Vorzeichenabhängigkeit, **wenn** der Erwartungswert ≠ 0; am ehesten auf mittleren Horizonten, nicht im Hochfrequenzbereich; mit klassischen Tests kaum sichtbar | Theorie + Illustration | Verteilung verschiebt sich relativ zu 0, wenn σ fällt | – | **gering**: intraday μ ≈ 0 | – | keine (begründet, warum Größenprognose keine Richtung liefert) | **A** (Theorie) |
| Volatilitäts-„Squeeze“/NR4/NR7 (Crabel 1990 und Praktiker) | z. B. [TradingView NR7](https://www.tradingview.com/ideas/nr7) | Zusammenfassung | Behauptung: enge Spanne → größere, gerichtete Folgesitzung; keine Stichproben, keine OOS-Tests; selbst Praktikerquellen sagen, Kompression gebe weder Richtung noch Größe vor | – | – | keine akademische Studie gefunden | – | L4-M26 (H4-D11 verworfen) | keine | **C** |

---

## 9. Trade-basierte Liquiditätsmaße (Amihud, Kyle-λ aus Trades, Impact je Volumen)

**Kurzfazit:**
- Amihud-ILLIQ (|r|/Volumen) und Kyle-λ (Steigung von Δp auf signiertem Volumen) sind aus Trades rechenbar; in Rohstoff-Futures ist Amihud
  der beste Liquiditäts-Proxy (Marshall et al. 2012). Ihre belegte Rolle ist **Liquiditätsniveau und Querschnittsprämie** (Amihud 2002,
  monatlich/jährlich), **nicht** Intraday-Timing.
- Wichtig für die Kostenrechnung: Transaktionskosten in Futures **steigen mit der Volatilität** und kehren zum Mittel zurück (Marshall et al.).
  Eine feste Slippage von 1 Tick unterschätzt die Kosten gerade in den Hoch-Vola-Fenstern, die ein Größen-Gate auswählen würde.
- Llorente et al. 2002: Risikoteilungs-Handel kehrt um, spekulativer Handel setzt fort – theoretische Grundlage für „Informations- vs.
  Liquiditätsbewegung“. Im Projekt: λ-konditioniertes Früh-Momentum (ALPHA-004 M03) verworfen, Kyle-λ als Filter (G13) verworfen, CGW (S6 H01)
  negativ.

| Quelle | DOI/URL | Zugang | Kernaussage | Daten | Mechanismus | Gegenargument/Gegenstudie | Übertragbarkeit MNQ/ES | Ähnliche GENESIS-Studien | Umsetzung | Evidenz |
|---|---|---|---|---|---|---|---|---|---|---|
| Kyle 1985, „Continuous Auctions and Insider Trading“ (Econometrica 53(6)) | DOI unklar | Zusammenfassung (Standardreferenz, in dieser Sitzung nicht geöffnet) | Preis reagiert linear auf Gesamtfluss (λ); Insider handelt schrittweise | Theorie | Adverse Selektion | – | **mittel**: λ aus Trades schätzbar | G13 (KEIN SIGNAL), ALPHA-004 M03 (verworfen) | λ je 30 min als Zustandsvariable (Thema 13/Top-Liste) | **A** (Theorie) |
| Amihud 2002, „Illiquidity and Stock Returns: Cross-Section and Time-Series Effects“ (J. Financial Markets 5(1), 31–56) | DOI unklar; [WP NYU](https://archive.nyu.edu/handle/2451/27420) | Abstract (Suchtreffer) | Erwartete Illiquidität erhöht erwartete Renditen, im Querschnitt und in der Zeitreihe; ILLIQ = Mittel von \|r\|/Dollarvolumen | NYSE 1964–1997, täglich/jährlich | Liquiditätsprämie | Querschnitt, lange Horizonte | **gering** als Intraday-Signal | G13 | ILLIQ je 5–30 min nur als Zustandsmaß | **A** (für Querschnitt) |
| Marshall, Nguyen, Visaltanachoti 2012, „Commodity Liquidity Measurement and Transaction Costs“ (RFS 25(2), 599–638) | [IDEAS](https://ideas.repec.org/a/oup/rfinst/v25y2012i2p599-638.html) | Abstract (Suchtreffer) | Amihud korreliert in Rohstoff-Futures am stärksten mit Liquiditäts-Benchmarks (Amivest, Effective Tick gut); Kosten steigen mit Vola und kehren zum Mittel zurück; Verteilen über 1 h senkt Kosten deutlich | Rohstoff-Futures | – | Rohstoffe ≠ Index-Futures | **mittel** (Kostenmodell) | G26 Kostenmodell | Slippage im Backtest vola-abhängig modellieren (z. B. 1 Tick normal, 2 Ticks in Hoch-Vola-Fenstern = S2-Gate) | **B** |
| Llorente, Michaely, Saar, Wang 2002, „Dynamic Volume-Return Relation of Individual Stocks“ (RFS 15(4), 1005–1047) | [IDEAS](https://ideas.repec.org/a/oup/rfinst/v15y2002i4p1005-1047.html); [NBER w8312](https://www.nber.org/papers/w8312) | Abstract (Suchtreffer) | Renditen aus Risikoteilung kehren um, aus spekulativem (informiertem) Handel setzen sie fort; die Volumen-Autokorrelations-Beziehung folgt dem Anteil informierten Handels | NYSE/AMEX, täglich | Information vs. Liquiditätsbedarf | Aktien, täglich; CGW 1993 als Vorläufer | **mittel**: Konditionierung über ES-Bestätigung + λ möglich | S6 H01 (CGW), L4-M16 (GETESTET), S21, S38 SMT | siehe Top-Liste T3 | **B** |

---

## 10. Informierter Handel (VPIN und Kritik)

**Kurzfazit:**
- VPIN (Easley/López de Prado/O'Hara 2012) wurde auf dem E-mini entwickelt und soll toxizitätsbedingte Volatilität vorhersagen.
- Kritik ist stark: Mit perfekter Trade-Klassifikation (E-mini-Daten) ist die Bulk-Klassifikation schlechter als die Tick-Regel; VPIN sagt
  Volatilität nur vorher, weil steigende Vola systematische Klassifikationsfehler erzeugt (Andersen/Bondarenko 2014/2015). Toxische Phasen
  werden in > 60 % der Fälle je nach Klassifikation unterschiedlich erkannt (Pöppe et al. 2016).
- Für uns: Mit Börsen-Aggressorflags wäre ein „exaktes VPIN“ rechenbar (G14 als Pipeline-Kontrolle). Richtung: keine (ALPHA-004 M06
  verworfen). Als Größenprädiktor ist es von HAR/Aktivität (Themen 5, 8) subsumiert.

| Quelle | DOI/URL | Zugang | Kernaussage | Daten | Mechanismus | Gegenargument/Gegenstudie | Übertragbarkeit MNQ/ES | Ähnliche GENESIS-Studien | Umsetzung | Evidenz |
|---|---|---|---|---|---|---|---|---|---|---|
| Easley, López de Prado, O'Hara 2012, „Flow Toxicity and Liquidity in a High-Frequency World“ (RFS 25(5), 1457–1493) | 10.1093/rfs/hhs053 (laut Suchtreffer); [SSRN 1695596](https://papers.ssrn.com/abstract=1695596) | Abstract (Suchtreffer) | VPIN in Volumenzeit mit Bulk-Volume-Klassifikation; sagt kurzfristige toxizitätsbedingte Volatilität und große Bewegungen voraus (Flash Crash) | E-mini S&P 500 | Adverse Selektion der Liquiditätsanbieter | Andersen/Bondarenko; Pöppe et al. | **gering**: Aggressorflags machen BVC überflüssig; Richtung fehlt | L4-M29, ALPHA-004 M06 (verworfen), G14 | keine | **B** (umstritten) |
| Andersen, Bondarenko 2014 („VPIN and the Flash Crash“, JFM 17, 1–46) und 2015 („Assessing Measures of Toxic Order Flow and Early Warning Signals for Market Turbulence“, Review of Finance 19(1), 1–54) | [IDEAS 2015](https://ideas.repec.org/a/oup/revfin/v19y2015i1p1-54..html); [CREATES rp13_43](https://repec.econ.au.dk/repec/creates/rp/13/rp13_43.pdf) | Abstract (Suchtreffer; 2014 → LIT-HYP [V]) | BVC schlechter als Tick-Regel; VPIN-Vola-Prognose entsteht nur durch vola-induzierte Klassifikationsfehler; ungeeignet als Toxizitäts- oder Frühwarnsignal | E-mini mit perfekter Klassifikation | – | Easley et al. 2014 (Erwiderung) | Bestätigt Verwerfung | ALPHA-004 M06 | keine | **A** (als Kritik) |
| Pöppe, Moos, Schiereck 2016, „The sensitivity of VPIN to the choice of trade classification algorithm“ (JBF 73, 165–181) | [IDEAS](https://ideas.repec.org/a/eee/jbfina/v73y2016icp165-181.html) | Abstract (Suchtreffer) | Erhebliche Unterschiede auf allen Ebenen (Klassifikation, Imbalance, VPIN, toxische Phasen); Erkennung in > 60 % der Fälle inkonsistent | Aktien | – | – | stützt Verwerfung | ALPHA-004 M06 | keine | **B** |
| Easley, López de Prado, O'Hara, Zhang 2021, „Microstructure in the Machine Age“ (RFS) | [NBER-WP](https://conference.nber.org/conf_papers/f117415.pdf) | Zusammenfassung (→ LIT-HYP [V]) | Mikrostrukturmaße prognostizieren Spread- und Vola-**Größen**, keine Richtung; OOS-Genauigkeit 0,54–0,61 | Futures | – | – | **mittel** für Größe | – | Größen-Feature (Thema 13) | **B** |

---

## 11. Marktimpact (Wurzelgesetz, transienter Impact)

**Kurzfazit:**
- Impact einer Metaorder wächst etwa mit √Q (Tóth et al. 2011; Exponent 1/2 in TSE-Kontodaten innerhalb des Fehlers universell, Sato/Kanazawa
  2025), über sehr große Spannen eher logarithmisch (Zarinelli et al. 2015). Nach Ende der Metaorder relaxiert der Impact im Mittel auf
  **≈ 2/3 des Peaks** (Zarinelli et al.; Moro et al. 2009: 0,5–0,7).
- Für unsere eigenen Orders (1–2 Lots) ist Impact vernachlässigbar; relevant ist nur Slippage.
- Als **Signal** bliebe die partielle Umkehr nach dem Ende fremder Metaorders (≈ 1/3 des Peaks). Im anonymen Tape sind Metaorders nicht
  identifizierbar; Proxys (Extrem-Minuten S2 G05, Sprung ohne Nachricht S12 X03) brachten nur ≈ 2–3 Ticks brutto.

| Quelle | DOI/URL | Zugang | Kernaussage | Daten | Mechanismus | Gegenargument/Gegenstudie | Übertragbarkeit MNQ/ES | Ähnliche GENESIS-Studien | Umsetzung | Evidenz |
|---|---|---|---|---|---|---|---|---|---|---|
| Tóth, Lempérière, Deremble, de Lataillade, Kockelkoren, Bouchaud 2011, „Anomalous price impact and the critical nature of liquidity in financial markets“ (PRX 1, 021006) | [arXiv 1105.1694](https://arxiv.org/abs/1105.1694) | Abstract | V-förmiges latentes Angebot/Nachfrage-Profil, verschwindet am Preis; erklärt Fragmentierung großer Orders (Langzeitgedächtnis) und Wurzelgesetz | im Abstract nicht genannt | geringe lokale Liquidität → nichtlinearer Impact | Zarinelli et al. (log statt Wurzel) | **gering** als Signal | S3 G20 | keine (nur Kostenmodell) | **A** |
| Zarinelli, Treccani, Farmer, Lillo 2015, „Beyond the square root: Evidence for logarithmic dependence of market impact on size and participation rate“ (Market Microstructure and Liquidity) | [arXiv 1412.2152](https://www.arxiv.org/abs/1412.2152) | Abstract (Suchtreffer) | Logarithmische Abhängigkeit passt über ≈ 5 Größenordnungen besser; Impact relaxiert im Mittel auf ≈ 2/3 des Peaks, abhängig von Teilnahmequote/Dauer; Umkehr beginnt teils vor Ende der Ausführung | Metaorders (Broker-Daten) | Herding unter Metaorders | – | **gering** (Metaorders im Tape nicht erkennbar) | S2 G05, S12 X03, PULSE SWEEP | höchstens: „Episode einseitiger Aggression endet“ → Umkehr ≈ 1/3; Prior negativ (≈ 2–3 Ticks in S2/S12) | **B** |
| Sato, Kanazawa 2025, „Strict universality of the square-root law in price impact across stocks“ (PRL 135, 257401) | [arXiv 2411.13965](https://arxiv.org/abs/2411.13965) | Abstract (Suchtreffer) | Exponent δ = 1/2 innerhalb des Fehlers, je Aktie und je Händler; verwirft nicht-universelle Modelle (GGPS, FGLW) | TSE, vollständige Kontodaten, ≈ 8 Jahre | universelle Liquiditätsdynamik | nur Aktien | **gering** | – | keine | **A−** |
| Moro et al. 2009, „Market impact and trading profile of hidden orders in stock markets“ | [arXiv 0908.0202](https://arxiv.org/abs/0908.0202) | Zusammenfassung (→ LIT-HYP [V]) | Impact identifizierter Metaorders kehrt auf 0,5–0,7 des Peaks zurück | BME/LSE mit Mitglieds-IDs | wie oben | – | **gering** | S12 X06, S14/S15 | keine | **B** |

---

## 12. Multi-Timeframe-Momentum / Trendfolge auf Intraday-Horizonten (15–120 min), Zeitreihen-Momentum, Pullback im Trend

**Kurzfazit:**
- Zeitreihen-Momentum ist auf **Monatsebene** robust (Moskowitz/Ooi/Pedersen 2012); auf Intraday-Ebene gibt es nur das Marktmomentum zum
  Tagesende (Thema 6), und das nur bei **negativem Händler-Gamma** – an Tagen mit positivem Gamma kein signifikantes Intraday-Momentum
  (Baltussen et al. 2021, Zusammenfassung).
- **Korrektur zur bisherigen Projektlesart (Kurth et al. 2026, Volltext ≈ 75 % gelesen):** Der Trendkollaps betrifft **tägliche** Signale
  (EWM-τ mit τ = 5–50 Tagen, aus Settlement-Preisen), nicht Intraday-Signale. Sharpe τ = 5: 0,84 → 0,12 nach 2009; Kleintick-Hälfte ≈ 100 %
  Verfall, Großtick-Hälfte 0–30 %. ES/NQ werden **nicht** ausdrücklich einer Hälfte zugeordnet. Rechnung: Ψ/σ (Tick/Tagesvola in Punkten)
  NQ ≈ 0,25/240 ≈ 0,001, ES ≈ 0,25/50 ≈ 0,005 → ES ist relativ „großtickiger“. Der Prior gegen Intraday-Trend auf NQ ist also eine
  **Extrapolation**, kein direkter Befund.
- **Pullback im Trend:** keine akademische Studie gefunden (nur Praktiker-Blogs). Eigene Befunde negativ: S7 K02 → S29 (2019/20 PF 0,73),
  POI-Pullback, S40-Nachtrag (Abprall beim Rücksetzer an Trendtagen brutto MNQ −1,7…+0,1 Ticks).
- Intraday-Regelsuchen scheitern an Snooping-Kontrollen (Marshall/Cahan/Cahan 2008: 0 von 7.846 Regeln, → LIT-HYP).

| Quelle | DOI/URL | Zugang | Kernaussage | Daten | Mechanismus | Gegenargument/Gegenstudie | Übertragbarkeit MNQ/ES | Ähnliche GENESIS-Studien | Umsetzung | Evidenz |
|---|---|---|---|---|---|---|---|---|---|---|
| Moskowitz, Ooi, Pedersen 2012, „Time Series Momentum“ (JFE 104(2), 228–250) | 10.1016/j.jfineco.2011.11.003; [SSRN 2089463](https://papers.ssrn.com/abstract=2089463) | Abstract (Suchtreffer) | Eigene Vergangenheitsrendite 1–12 Monate sagt künftige Rendite voraus; spätere partielle Umkehr | 58 liquide Futures (Index, FX, Rohstoffe, Anleihen) | Unterreaktion, später Überreaktion | Kurth et al. 2026 (Verfall kurzer Signale nach 2009) | **gering** (Monatshorizont) | L4-M10 (H4-D06 verworfen), ALPHA-004 M30 (unterpowert) | keine | **A** |
| Kurth, Eisler, Rej, Bouchaud 2026, „Is Trend Still Your Friend? A Microstructural Account of the Demise of Short-Term Trend-Following“ | [arXiv 2607.01550](https://arxiv.org/abs/2607.01550) | Volltext (HTML, ≈ 75 % gelesen) | Kurzfristige (tägliche) Trendsignale seit ≈ 2009 auf Kleintick-Futures kollabiert, auf Großtick-Futures weitgehend intakt; Limit-Orders helfen nicht | ≈ 100 Futures 1995–2025, Settlement-Preise; Intraday-Daten nur für Fluss-/Buchanalysen | Selbstverstärkende Trend-Impact-Schleife bricht, weil HFT-Market-Maker vor vorhersehbarem Fluss Liquidität abziehen (dünne Kleintick-Bücher) | Einzelstudie; Intraday nicht getestet | **mittel** als Prior (s. Korrektur oben) | S7 K01–K09, S35, S36, C02X | keine Regel; Konsequenz: wenn Trend, dann eher ES als Informations-/Trendmarkt prüfen | **B** |
| Baltussen et al. 2021 (siehe Thema 6) | 10.1016/j.jfineco.2021.04.029 | Zusammenfassung (Suchtreffer) | Intraday-Momentum deutlich stärker an Tagen mit negativem Netto-Gamma; an Tagen mit positivem Gamma nicht signifikant | wie Thema 6 | Gamma-Hedging | – | **[Opt]** | S24, S36 | nur mit Gamma-Daten | **A** |
| Pullback im Trend (Lücke) | z. B. Praktiker-Blog (ES/NQ täglich 2016–2026: „72,2 % neues Hoch binnen 20 Sitzungen“) | Zusammenfassung | keine begutachtete Studie gefunden; Zahlen ohne Methodik | – | – | eigene S7 K02/S29, POI-Pullback, S40-Nachtrag negativ | – | S7 K02, S29, POI_PULLBACK_V1 | keine | **C** |

---

## 13. Bewegungsgröße statt Richtung

**Was ist prognostizierbar?**

| Zielgröße | Evidenz | Größenordnung / Befund | Quellen |
|---|---|---|---|
| Volatilität bzw. Spanne der nächsten 30–120 min | **A** | Clustering, Langzeitgedächtnis, Tageszeitmuster, Ereigniskalender; aus Trades allein schätzbar (Invarianz, Handelsaktivität) | Themen 5, 8 |
| Richtung 2–30 min aus Orderflow | eigene Messung | 0,5–4 Ticks brutto ≈ ρ 1–2 % → 3–5 × kleiner als die Kosten | S2, S12, S38 |
| Richtung 60–120 min (Intraday-Momentum, Trend) | **B/C**, regimeabhängig | Literatur bis 2013/2020 positiv; NQ/ES 2021–24 negativ | Thema 6/12; S24, S35, S36 |
| Vorzeichen aus Volatilität | irrelevant | nur bei μ ≠ 0; intraday μ ≈ 0 | Christoffersen/Diebold 2006 |

**Monetarisierung ohne Optionen.** Eine Größenprognose allein bringt mit Futures keinen Erwartungswert. Sie hilft nur so:
1. **Kosten-Gate:** nur handeln, wenn die prognostizierte σ_h ≥ Kosten / (0,8 · ρ_erwartet). Bei ρ = 2 % heißt das (Rechnung, §0.1):
   - MNQ: σ_h ≥ 250 Ticks (≈ 62 NQ-Punkte). Typisch σ_30 ≈ 270, σ_120 ≈ 530 Ticks → das Gate ist oft offen.
   - MES: σ_h ≥ 175 Ticks (≈ 44 ES-Punkte). Typisch σ_120 ≈ 110 Ticks → das Gate öffnet nur in Hoch-Vola-Regimen.
   - **Folgerung: MES taugt für schwache Signale nicht als Ausführungsmarkt; ES ist Informationsmarkt, MNQ Ausführungsmarkt.**
2. **Horizontwahl:** ρ fällt meist mit dem Horizont, σ wächst mit √h. Den Horizont je Signal auf DEV dort wählen, wo ρ(h) · σ_h − Kosten am
   größten ist – vorab festgelegt, nicht nachträglich.
3. **Stop/Ziel in σ-Einheiten** statt in festen Ticks (keine Trailing-Stops, S23).
4. **Tage oder Fenster überspringen** (Thema 14).

**Vorbehalte:**
- Hoch-Vola-Fenster haben höhere Slippage (Marshall et al. 2012) → S2 (2 Ticks je Seite) als Pflicht-Gate.
- Größenabhängiges **Sizing** ist im Projekt verworfen (L4-M21, H4-E03). Ein Gate (handeln/nicht handeln) ist etwas anderes, aber ebenfalls
  „KEIN SIGNAL“ im Sinne des Inventars: Es braucht ein Richtungssignal mit ρ > 0. Ein Gate auf ein Nullsignal erzeugt keine Kante.

---

## 14. Tagestyp-Klassifikation (Trendtag vs. Rangetag) und Überspringen von Tagen

**Kurzfazit:**
- **Keine begutachtete Studie** zu einem Trendtag-/Rangetag-Klassifikator auf Index-Futures gefunden; nur Preprint/Thesis/Praktiker.
- Eigene S33 (beschreibend, DEV): Tagestyp nicht persistent; eine **effiziente erste Stunde** kündigt +14 bis +17 Prozentpunkte mehr Trendtage
  und ≈ −10 Prozentpunkte Rücklauftage an (stabil, mäßig stark). Haken: Bis zum Setup ist ein großer Teil der Bewegung gelaufen.
- Literatur liefert Konditionierungsvariablen: Intraday-Momentum stärker an Tagen mit hoher Vola/hohem Volumen/Nachrichten (Gao et al.),
  bei niedriger Liquidität und diskreter Informationsankunft (Li/Sakkas/Urquhart) – aber S36 fand 2021–24 ausgerechnet große Tage am
  schlechtesten.
- Ereignistage (08:30/10:00/14:00) sind verlässlich Hoch-Vola-Tage (Andersen/Bollerslev/Diebold/Vega 2003, → S12-LIT) → Größe ja, Richtung nein.

| Quelle | DOI/URL | Zugang | Kernaussage | Daten | Mechanismus | Gegenargument/Gegenstudie | Übertragbarkeit MNQ/ES | Ähnliche GENESIS-Studien | Umsetzung | Evidenz |
|---|---|---|---|---|---|---|---|---|---|---|
| Mesfin 2026, „A Validated Volatility-Volume-Gap Classifier for Regime Identification in MNQ Intraday Data“ | [arXiv 2605.11423](https://arxiv.org/abs/2605.11423) | Abstract | Klassifikator (\|Gap\|, \|30-min-Rendite\|, Volumen erster Bar vs. 20-Tage-Basis, expandierende Schwellen) feuert an 4,4 % der Tage; dort kehren 77,6 % vom Intraday-Hoch vor Schluss um; 8 Richtungsvarianten, keine besteht OOS (beste t 1,46, bricht 2024); „kein handelbares Richtungssignal“ | MNQ 5-min, 947 Tage 2021–2025 | Überreaktion an Extremtagen | Einzelautor-Preprint, ≈ 10 Tage/Jahr | **hoch** (gleiche Daten), aber **Richtung negativ** | S33, S39 (News-Schock), S21 (gleicher Autor-Hintergrund) | höchstens als Skip-Filter („keine Fortsetzungstrades an VVG-Tagen“) | **C** |
| Polledro 2018, CEU-Masterarbeit (Trendtage im ES) | [CEU-PDF](https://www.etd.ceu.edu/2018/polledro_luca.pdf) | Zusammenfassung (Suchtreffer) | 41 Trendtage 09/2016–09/2017; Muster der Vorsitzung visuell gesucht | ES | – | visuell, kein OOS | **gering** | S33 | keine | **C** |
| Eigene Studie 33 (Regime-Atlas, beschreibend) | `docs/genesis/STUDY33_ERGEBNIS_DEV.md` | Volltext (Projekt) | effiziente erste Stunde → mehr Trendtage (+14–17 pp), weniger Rücklauftage; Vortagstyp ohne Prognosekraft | MNQ DEV, 856 Tage | – | „Move schon gelaufen“ | **hoch** | S30/S31 (Kontext-Atlas), S33 | siehe Top-Liste T2 | (eigene Daten) |

---

## 15. Top-Mechanismen für NEXUS (Rangfolge, höchstens 8)

Lesart: **NEU** = nie vorregistriert getestet; **TEILWEISE NEU** = Familie berührt, Horizont/Konditionierung neu; **GETESTET/VORGESCHLAGEN** =
bereits im Projekt geprüft oder in LIT-HYP als Kandidat geführt. Alle Kostenhürden: MNQ 4 Ticks je Rundreise; Rechnungen nach §0.1.

| Rang | Mechanismus | Status | Warum (Mechanismus, Evidenz) | Testbare Definition (Horizont, Kostenhürde) | Hauptrisiko |
|---|---|---|---|---|---|
| **T1** | **Größen-Gate:** Spannen-/RV-Prognose (HAR + Tageszeitmuster + Handelsaktivität/Invarianz + Ereigniskalender) entscheidet, **ob und mit welchem Horizont** gehandelt wird | **NEU** (als Gate; als Sizing verworfen H4-E03) | Stärkste Evidenz dieser Übersicht (**A**): Vola ist prognostizierbar (Corsi; Andersen/Bollerslev; Engle/Sokalska; Chou; ABKO). Macht die Kostenhürde explizit (ρ_nötig = Kosten/(0,8 σ̂_h)) | Ziel: log RV bzw. Spanne MNQ der nächsten 60/120 min. Prädiktoren: log RV Tag/Woche/Monat, letzte 30/60 min (periodizitätsbereinigt), log Trades (30 min), \|Gap\|, Ereignis-Dummy. Walk-forward auf DEV, Kriterium OOS-R² und Kalibrierung. Danach Gate σ̂_h ≥ 250 Ticks auf **ein** vorab gewähltes Richtungssignal (T2/T3) plus Zufallsrichtungs-Kontrolle | Keine eigene Kante; höhere Slippage in Hoch-Vola-Fenstern |
| **T2** | **Tagestyp-Früherkennung um 10:30** → 120-min-Fortsetzung nur an Trendtag-Kandidaten, sonst kein Trade | **TEILWEISE NEU** (S33 nur beschreibend; Familie nahe S35/C02, S7) | S33: effiziente erste Stunde → +14–17 pp Trendtage, stabil in beiden Hälften; Literatur: Momentum stärker bei diskreter Information/hoher Vola (Li/Sakkas/Urquhart; Gao) (**B/C**) | 10:30 ET: ER_60 = \|P₁₀:₃₀ − P₉:₃₀\| / Σ\|ΔP_1min\|; Kandidat, wenn ER_60 ≥ P70 (expandierend) **und** ES gleiches Vorzeichen; Einstieg MNQ 10:30 in Richtung der ersten Stunde, Ausstieg 12:30 fix, Stop 1,0 σ̂_120 (T1). Break-even ρ ≈ 0,9 %; **Nachweis** bei ≈ 250 DEV-Trades (t ≥ 2) braucht ≈ 50 Ticks brutto je Trade | Bewegung um 10:30 oft schon gelaufen (S33); S35-Test negativ; S36: große Tage schlecht |
| **T3** | **Informations- vs. Liquiditätsbewegung:** große 30-min-Bewegung in MNQ, die von ES-Preis **und** ES-Aggressorfluss bestätigt wird und mit niedrigem Kyle-λ (breiter Fluss) läuft → Fortsetzung 60 min | **TEILWEISE NEU** (S21, S38 SMT/DIVERGE, S41, S6 H01 berühren die Familie; 60-min-Horizont + λ-Konditionierung neu) | Llorente et al. 2002 (spekulativer Handel setzt fort, Risikoteilung kehrt um); Hasbrouck/Seppi 2001 (gemeinsamer Fluss = Information); eigene S38: **unbestätigte** Bewegungen kehren auf 2–5 min leicht um (−1,8…−2,9 Ticks) (**B**) | Alle 30 min 10:00–14:30: \|r_MNQ,30\| ≥ 1,5 σ̂_30 (periodizitätsbereinigt), sign(r_ES,30) = sign(Delta_ES,30) = sign(r_MNQ,30), λ_MNQ ≤ Slot-Median (20 Tage) → MNQ in Richtung, 60 min halten. σ_60 ≈ 375 Ticks → Break-even ρ ≈ 1,3 %. Genau **eine** Variante vorregistrieren | S38 BURST 30 min (mit Richtung) nur t 0,49, MES negativ; ALPHA-004 M03 (λ-Momentum) verworfen |
| **T4** | **K1 Drift-Burst-Fade** nach Abwärts-Bursts (Christensen/Oomen/Renò) | **VORGESCHLAGEN** (LIT-HYP K1; dritter Anlauf nach S6 H11, S12 X03) | Neue Stütze: Sofortigkeitsnachfrage im Stress (Kirilenko et al.), Stresserkennung aus Trades (ABKO). Effekt 8–17 bp ≈ 60–130 MNQ-Ticks (Rechnung bei NQ 20.000, falls der ES-bp-Effekt übertragbar ist) → weit über Kosten (**B**) | wie LIT-HYP K1 (paper-exakt), ES zuerst, dann MNQ; 55 min | wenige, geballte Ereignisse → Teststärke (LIT-HYP §5) |
| **T5** | **ES-Aggressorfluss (60 min) → MNQ-Rendite (120 min)** | **NEU** | Cross-Market-Fluss als gemeinsamer Informationsfaktor (Hasbrouck/Seppi); Cross-Impact existiert (Cont/Cucuringu/Zhang), zerfällt aber in Minuten (**C**) | Delta_ES der letzten 60 min, je Slot z-normiert; Signal bei \|z\| ≥ 1,5; MNQ 120 min halten. Break-even ρ ≈ 0,9 % | Literatur spricht dagegen (Zerfall in Minuten; Chordia/Subrahmanyam: verzögerter Effekt verschwindet); S5 OF1/OFN (eigener Fluss) negativ |
| **T6** | **Ende einer einseitigen Aggressionsepisode → partielle Umkehr (≈ 1/3 des Episoden-Impacts)** | **ÄHNLICH GETESTET** (S2 G05, S3 G20, S12 X03, PULSE SWEEP/FLOW) | Wurzelgesetz/transienter Impact: Relaxation auf ≈ 2/3 des Peaks (Zarinelli et al.; Moro et al.); Splitting erzeugt Vorzeichen-Persistenz (LMF, Sato/Kanazawa) (**B**) | Episode = ≥ 30 min mit Vorzeichen-ACF/Lauflänge über P90 und Bewegung ≥ 1,5 σ̂_30; Ende = ACF fällt unter Median; Fade 30–60 min. Bei Episode ≥ 40 Ticks wären ≈ 13 Ticks brutto zu erwarten | Metaorders im anonymen Tape nicht identifizierbar; S2/S12 nur ≈ 2–3 Ticks |
| **T7** | **Intraday-Momentum × Gamma-Regime** | **NICHT TESTBAR** **[Opt]** | Momentum nur bei negativem Händler-Gamma, bei positivem nicht signifikant (Baltussen et al.; Adams et al. → S13-LIT) – erklärt plausibel unsere S24/S36-Fehlschläge (**A**, regimeabhängig) | erst mit Options-OI-/Gamma-Historie (kostenpflichtig, Freigabe nötig) | Datenkauf; 0DTE-Regimewechsel |
| **T8** | **K2 Pre-Release-Drift / K3 LETF-Schlussfluss** | **VORGESCHLAGEN** (LIT-HYP) | hier keine neue Evidenz; der Vollständigkeit halber | wie LIT-HYP | wie LIT-HYP |

**Die drei vielversprechendsten, noch nicht getesteten Mechanismen:** T1 (Größen-Gate), T2 (Tagestyp-Früherkennung als Skip-Filter mit
120-min-Fortsetzung), T3 (Informations- vs. Liquiditätsbewegung mit ES-Bestätigung und λ, 60 min). Ehrliche Einordnung: Keiner davon hat
starke direkte Fremdevidenz für MNQ 2021–2026; T1 ist ein Ermöglicher, keine Kante. Der Prior für jede Richtungsregel ist nach 41 Studien
**negativ**.

---

## 16. Widerlegt bzw. irrelevant für uns

**Braucht Daten, die wir nicht haben:**
- L1-OFI (Cont/Kukanov/Stoikov), Mehrstufen-/Deep-OFI, Queue-Imbalance, Cross-Asset-OFI aus Buchdaten **[L1]/[L2]** (L4-M27/M28/M30).
- Gamma-/0DTE-Regime, Pinning **[Opt]** (T7).
- Metaorder-Identifikation (Broker-/Konto-IDs) für Impact-Umkehr (Moro, Tóth 2015, Sato/Kanazawa).

**Wirkt unterhalb unserer Latenz bzw. Zeitstempelgenauigkeit [ms]:**
- ES ↔ NQ/SPY-Lead-Lag (Laughlin et al.; Dobrev/Schaumburg; Huth/Abergel; Budish et al.). Jede ES→MNQ-Führung < 1 s in unseren Daten ist
  zuerst als Feed-/Synchronisationsartefakt zu behandeln.
- ES-OFI-Schocks verpuffen in ≈ 1 s (Takahashi); kurzfristige Aggressor-Kanten gehören den Schnellsten (Baron et al.; Clark-Joseph).

**Durch eigene Studien widerlegt (NQ/ES 2021–2024, netto):**
- Intraday-Momentum erste → letzte halbe Stunde (S24), letzte halbe Stunde (S36), Rauschband (S35-Test, C02X), ORB (S22/22B/23, S37),
  News-Schock-Fortsetzung (S39), NQ-ES-Spread-Mean-Reversion (S41), ES→MNQ-Divergenz/SMT (S21, S38), Absorption/Delta-Divergenz/Bubbles/
  Level-Abfolgen (S14–S20, S25–S28, S32, S38), Kontextmodell (S40), VWAP-Pullback im Trend (S7 K02 → S29).

**Von der Literatur widerlegt oder für uns ohne Nutzen:**
- **VPIN als Toxizitäts- oder Richtungssignal** (Andersen/Bondarenko; Pöppe et al.) – höchstens Vola-Proxy, von HAR subsumiert.
- **Vorzeichen-Persistenz als Renditeprognose** (Lillo/Farmer; Bouchaud et al.) – Preise bleiben effizient.
- **Wurzelgesetz als Signal** – nur Kostenmodell; eigener Impact bei 1–2 Lots vernachlässigbar.
- **Vorzeichen aus Volatilität** (Christoffersen/Diebold) – intraday μ ≈ 0.
- **„Squeeze“ → Ausbruchsrichtung** – keine akademische Evidenz; Kompression sagt höchstens eine steigende Spanne voraus.
- **Trade-Größe als Informationssignal** (Easley/O'Hara; Stealth Trading; Odd Lots) – Befund wandert mit der Marktstruktur, im ES geclusterte
  Größen mit wenig Information (Onur et al.); eigene S6 H08, S12 X06, S14/S15 negativ.
- **Amihud/Kyle-λ als Timing-Signal** – belegt nur als Querschnittsprämie; λ-Momentum (ALPHA-004 M03) und λ-Filter (G13) verworfen.
- **Micro-E-mini-Preisfindung** – keine Studie; MNQ-eigener Fluss ist vermutlich Retail-Rauschen (nicht belegt).

**Korrektur einer Projektlesart:** Kurth et al. 2026 belegen den Kollaps **täglicher** Kurzfrist-Trendsignale (τ = 5–50 Tage) auf
Kleintick-Futures; über Intraday-Signale und die Einordnung von NQ/ES sagt das Paper nichts Direktes. Der Prior bleibt negativ, ist aber
eine Extrapolation.

---

## 17. Zugangsbilanz, Lücken, Prüfvermerk

**Einträge:** 59 Tabellenzeilen = 56 eindeutige Literaturquellen (2 Doppelnennungen, 1 Zeile eigene S33). Davon 46 in dieser Sitzung neu recherchiert; 7 sind Querverweise auf frühere GENESIS-Literatur, 3 Lücken-/Praktikerzeilen.

| Zugang | Anzahl | Hinweis |
|---|---|---|
| Volltext | 2 | Cont/Cucuringu/Zhang (HTML ≈ 75 %), Kurth et al. (HTML ≈ 75 %) |
| Abstract | 36 | davon 8 Abstract-Seiten direkt geöffnet (Harford/Kaul, Cont/Kukanov/Stoikov, Dobrev/Schaumburg, Shiotani et al., ABKO, Li/Sakkas/Urquhart, Tóth et al. 2011, Mesfin 2026), 28 nur als Abstract-Text im Suchtreffer |
| Zusammenfassung | 18 | Suchtreffer-Zusammenfassungen, Sekundärquellen, Querverweise auf LIT-HYP/S12-LIT/S13-LIT, Standardreferenz Kyle 1985 |

**Nicht zugänglich bzw. nicht auswertbar (keine Umgehung versucht):**
- NBER-PDF Christoffersen/Diebold (HTTP 403), Nottingham-Repositorium (403), Atlanta-Fed-PDF Dobrev/Schaumburg (404).
- FEDS 2017-103 (Onur et al.) und NES-WP 272 (ABKO): PDF geladen, Text nicht extrahierbar → nur Abstract.
- Verlagsvolltexte (JF, JFE, RFS, JFQA, JFM u. a.) hinter Paywall → nur Abstracts.
- **Keine Studie gefunden** zu: Informationsanteil der Micro E-minis; ES ↔ NQ-Lead-Lag auf Minutenebene; Trendtag-Klassifikator mit
  begutachteter OOS-Evidenz; Pullback im Trend intraday.

**Prüfvermerk:**
- DOIs nur übernommen, wenn sie auf einer Abstract-Seite oder im Suchtreffer standen; abgeleitete DOIs sind markiert; sonst „DOI unklar“.
- Zahlen stammen aus Abstracts bzw. den gelesenen Volltextteilen; Rechnungen sind als „Rechnung“ markiert (Annahmen §0.1).
- Eine Suchtreffer-Angabe („E-mini ≈ 6,26 × wichtiger als SPY“) ließ sich keiner Quelle sicher zuordnen und wurde entfernt.
- Keine Projektdaten, Dateiinhalte oder persönlichen Angaben an externe Dienste gesendet; nur generische Suchbegriffe.
- Keine Ergebnisse auf Projektdaten berechnet; Repo nur lesend. Einzige eigene Änderung ist diese Datei; weitere offene Änderungen im Worktree (research/nexus, config/nexus, Dashboard, Tests) stammen nicht aus dieser Recherche.

Hindsight: Projektkontext gelesen (Recall Bank FuturesOrderflowBot), Literatureinträge gespeichert (Kontext „NEXUS Literatur“) |
CodeMunch: nicht genutzt (reine Literaturrecherche, kein Code)
