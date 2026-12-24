# Studie 13 – Literatur-Scout 2022–2026 (Intraday, Indexfutures) und Entscheidung über einen Batch

**Ergebnis in einem Satz:** Die Bedingung für einen vorregistrierten Batch (**≥ 3 neue Mechanismen**, testbar mit Trades + Aggressor,
Horizont ≥ 1 min, erwartete Bewegung ≥ 12 Ticks, ausreichend Ereignisse) ist **nicht erfüllt**. Deshalb gibt es **keinen Batch**: kein
Protokoll, kein Lauf, kein Log.

- **Gefunden:** höchstens 2 Mechanismen, die teilweise neu und testbar sind (A1, A2). Beide gehören zur Familie Intraday-Momentum
  (L4-M01), die bereits verworfen ist und gegen die die neue Literatur zusätzlich spricht.
- **Abgrenzung:** gegen `MECHANISMUS_INVENTAR.md` (187 Einträge) und `STUDY12_PROTOKOLL.md` (X01–X08).
- **Hindsight:** Je Mechanismus wurde abgerufen; viele Quellen waren schon bekannt (Spalte „Hindsight“).
- **Suche:** WebSearch im Standardmodus, 18 Abfragen. Volltexte wurden **nicht** gelesen; die Angaben stammen aus Abstracts und
  Zusammenfassungen. Zahlen vor einer Verwendung im Volltext prüfen.

## 1. Quellen und Zuordnung

Spaltenschlüssel: **OOS** = Out-of-Sample-Beleg; **K** = Kosten berücksichtigt; **HS** = schon in Hindsight; **Zuordnung** = Inventar,
Studie 12 oder neu.

| # | Quelle | Kernaussage | Beleg | OOS | K | HS | Zuordnung |
|---|---|---|---|---|---|---|---|
| 1 | Adams et al., „Do S&P500 Options Increase Market Volatility? Evidence from 0DTEs“, [SSRN 5641974](https://quantpedia.com/do-sp500-0dtes-options-increase-market-volatility/) | Hohes Netto-Gamma der Market Maker → Umkehrmuster im E-mini-Orderflow, nach ≈ 1 h abgeklungen. An 0DTE-Tagen Vola −60 bp p. a. | SPX-Optionen, E-mini, Regressionen | ? | nein | teils (Ardia/Vaudescal 2026) | L4-M52/M116: **nicht testbar** (Gamma bzw. OI-Historie fehlt). Ohne Gamma bleibt nur die Umkehr nach Fluss = L4-M15/G05 (getestet) |
| 2 | Princeton-Thesis 2026, [Link](https://theses-dissertations.princeton.edu/entities/publication/61115cd1-cb09-4a8b-9230-ff488fc2a386); Cboe 2023, [Link](https://www.cboe.com/insights/posts/volatility-insights-evaluating-the-market-impact-of-spx-0-dte-options) | Gamma-Hedging-Kanal bringt keine zusätzliche Prognosekraft für Intraday-Varianz; keine Zunahme von Gap-Bewegungen | deskriptiv | – | – | nein | Gegenbeleg zu #1 |
| 3 | Kurth/Eisler/Rej/Bouchaud 2026, [arXiv 2607.01550](https://arxiv.org/abs/2607.01550) | Kurzfrist-Trend auf Kleintick-Futures (NQ/MNQ) seit ≈ 2009 zusammengebrochen (HFT-Market-Making bricht die Feedback-Schleife), auf Großtick-Kontrakten nicht | ≈ 100 Futures 1995–2025, tägl. Daten | ja (Zeitbruch) | ja | **ja** | L4-M120 (Psi/σ). Starker Prior **gegen** jede Intraday-Trendregel auf MNQ; passt zum C02X-Ergebnis |
| 4 | NY Fed Liberty Street 2026, [„The Disappearing Overnight Drift“](https://libertystreeteconomics.newyorkfed.org/2026/07/the-disappearing-overnight-drift/); Boyarchenko/Larsen/Whelan, [CEPR DP14462](https://repec.cepr.org/repec/cpr/ceprdp/DP14462.pdf) | Der ES-Overnight-Drift (02:00–03:00 ET, vorher > 60 % der Rendite) ist nach Veröffentlichung flach; die Dispersion der Schluss-Imbalance (RSV) fällt weiter | ES, Post-Publikation | **ja** | – | teils (M71) | L4-M71 (verworfen), S8 S03 (Schlussfluss, getestet). Bestätigt die Verwerfung |
| 5 | „The Equity Derivative Payoff Bias“ (AEA/AFA 2025), [AEA](https://www.aeaweb.org/conference/2025/program/paper/N7rsBN2N) | „Third Friday Price Spike“: E-mini steigt in der Nacht vor dem 3. Freitag (SOQ-Abrechnung) und kehrt bis ≈ 12:00 um, stärker an Hexensabbaten; Charm-Hedging | E-mini, nur AM-Abrechnung | ? | ? | nein | nahe L4-M45 (Verfall/Opex, verworfen). **Unterpowert:** ≈ 42 Monatsverfälle in DEV, ≈ 14 Quartale |
| 6 | Zhang/Hua 2024, [„Market Predictability Before the Closing Bell Rings“, Risks 12(11):180](https://ideas.repec.org/a/gam/jrisks/v12y2024i11p180-d1519783.html) | Letzte 30 min von SPY/QQQ prognostizierbar; Prädiktoren sind Overnight-Rendite und Mittags-Halbstunden (11:30–13:00, 13:30–14:00); bekannte Effekte schwächer geworden | SPY/QQQ, Bayes-Regression, Backtest | teils | ? | nein | Variante von **L4-M01** (anderer Prädiktor-Slot) → Kandidat **A2** |
| 7 | Société Générale via Risk.net 2023, [Link](https://www.risk.net/investing/quant-investing/7925496/midday-stock-reversals-becoming-more-common-quants-say) | Intraday-Umkehren häufiger; Mittagstrends sagen die folgende halbe Stunde besser voraus als früher. Intraday-Trend-Strategien seit 2021 im Abschwung, Dealer-Gamma „umgedreht“ | Industrie-Notiz, Paywall | – | – | nein | Halbstunden-Momentum mittags: neu gegenüber M69 (gleicher Slot Folgetag) und M70 (3-h-Umkehr) → Kandidat **A2** |
| 8 | Barbon/Beckmeyer/Buraschi/Moerke, [SSRN 3925725](https://papers.ssrn.com/abstract=3925725); Fed FEDS 2013-48, [Link](https://www.federalreserve.gov/pubs/feds/2013/201348/201348pap.pdf); Presse Sept. 2022 (≈ 15 Mrd. USD LETF-Verkäufe, ES −34 Punkte in 17 min) | LETF-Rebalancing (∝ L(L−1)·Tagesrendite) und Options-Hedging erzeugen Momentum am Tagesende, Umkehr zur nächsten Eröffnung | Einzelaktien bzw. Markt, ältere Stichproben | teils | nein | ja (M54) | L4-M54 wurde nur als stündliches M01 verworfen → Kandidat **A1** |
| 9 | Baltussen/Da/Soebhag 2025, [„End-of-Day Reversal“](https://www3.nd.edu/~zda/EOD.pdf) | Einzelaktien kehren in den letzten 30 min im Querschnitt um (Retail-Käufe, Leerverkäufer-Risikosteuerung) | Querschnitt Aktien | ja | ? | nein | **nicht übertragbar**: auf Indexebene gilt das Gegenteil (Momentum) |
| 10 | Takahashi 2025, [arXiv 2508.06788](https://arxiv.org/abs/2508.06788v2) | OFI-SVAR (1 s, je 15-min-Intervall) im ES: Preis- und Fluss-Impact schwanken stark über den Tag, Makro-News verändern die Dynamik | ES 1 s | – | – | nein | deskriptiv, kein Richtungssignal (verwandt G13/L4-M27) |
| 11 | Europa-Schluss 11:30 ET | keine Literatur gefunden (nur Spillover-Arbeiten: Harju/Hussain 2011, DNB WP 622) | – | – | – | nein | **keine Grundlage** |
| 12 | Roll-Woche E-mini | keine Intraday-Studie gefunden (nur Kalenderspreads, QB, Treasury-Rolls) | – | – | – | nein | **keine Grundlage** |
| 13 | Volatilitätsgesteuert intraday (Engle/Karagozoglu 2026) | Sizing-Regel, kein Richtungssignal | – | – | – | ja | L4-M21 (verworfen) / KEIN SIGNAL |
| 14 | Jump-/Drift-Burst-Fortsetzung | Fortsetzung nach News-Sprung (X01/X02) und Umkehr ohne News (X03) sind schon in Studie 12 | – | – | – | ja | **Studie 12**, L4-M109/M14 |
| 15 | Trendfolge auf Range-Bars / Kurzfrist-Trend | siehe #3; generische Intraday-Trendfolge zerfällt (Schulmeister 2008) | – | ja | ja | ja | L4-M68/M34, verworfen |

## 2. Kandidaten, die teilweise neu und testbar sind

| ID | Mechanismus | mögliche Regel (Skizze, nicht registriert) | Ereignisse DEV | erwartete Bewegung | Abgrenzung |
|---|---|---|---|---|---|
| **A1** | LETF-/Gamma-Schlussfluss, **größenbedingt** | Tagesrendite 09:30→15:44 ≥ k·σ_Tag (z. B. \|r\| ≥ 1,5 %); Einstieg 15:45 in Tagesrichtung, Ausstieg 15:59 | ≈ 150–250 Tage (je nach Schwelle) | ≈ 20–40 Ticks an großen Tagen | **vs. M01/M54:** nur die letzten 15 min, nur an großen Tagen (Flussgröße ∝ L(L−1)·r). **vs. C02:** kein Band, kein Tagesverlauf, keine Trailing-Logik |
| **A2** | Mittags-Halbstundenmomentum | Rendite 12:00–12:30 (bzw. 11:30–13:00) → Einstieg 12:30 in diese Richtung, 30 min halten (bzw. Prädiktor für 15:30–16:00) | ≈ 850 Tage | ≈ 15–30 Ticks | **vs. M69:** gleicher Tag, nicht Folgetag. **vs. M70:** Fortsetzung statt 3-h-Umkehr. **vs. M01:** anderer Slot. Nah an der Familie |

**Warum kein Batch:**

1. **Zu wenige Mechanismen.** Nur 2, und beide gehören zur Familie Intraday-Momentum/Fortsetzung (M01). Für diese Familie sprechen
   mehrere Befunde gegen eine Kante:
   - M01 und M54 sind verworfen (ALPHA IV);
   - die Rauschband-Familie ist durch C02X geschlossen;
   - Kleintick-Kurzfrist-Trend ist kollabiert (#3);
   - Intraday-Trend-Strategien sind laut Industrie seit 2021 im Abschwung (#7);
   - Drift-Effekte zerfallen nach Veröffentlichung (#4).
2. **Die übrigen neuen Quellen tragen keinen Batch:**
   - nicht testbar: Gamma bzw. OI (#1);
   - unterpowert: Verfallstage (#5);
   - nicht übertragbar: Einzelaktien (#9);
   - deskriptiv: #10;
   - ohne Literatur: Europa-Schluss, Roll.
3. **Abgrenzung zu Studie 12:** Die Scalping-Kandidaten mit Aggressor-Daten (News-Sprung, Kaskaden, Groß-Prints, Imbalance-Fluss) sind
   dort schon vorregistriert. Ein zweiter Batch derselben Art würde dupliziert und das Budget N belasten.

## 3. Empfehlung

- **Kein Studie-13-Batch nach dieser Regel.** Budget N bleibt bei 77 + Studie 12.
- **Falls der Hauptstrang dennoch testen will:** höchstens ein **Mini-Batch aus A1 + A2**, vorregistriert, auf dem DEV-1m-Cache mit
  `batch1m` und dem Gate wie Studie 7.
  - Kausale Kontrolle wie (a″) aus C02X, dazu Beta, Symmetrie, Holm über 2 und DSR mit N = 77 + 8 (Studie 12) + 2.
  - Erwartung ehrlich gering: Prior negativ (#3, #4, #7, C02X).
  - Entscheidung beim Hauptstrang bzw. Nutzer.
- **Vielversprechender als neue Literatur-Mechanismen:** Ergebnisse von Studie 12 abwarten (tickgenau, Aggressor-basiert). Sie testet
  genau die Klasse „Scalp mit Orderflow“, die sich der Nutzer wünscht.
- **Datenlücke mit dem größten Hebel:** Options-OI- und Gamma-Historie für QQQ/NDX. Damit würden L4-M52, M53, M116 und #1 testbar
  (Gamma-Regime als Schalter Momentum/Umkehr). Dafür nichts kaufen ohne Freigabe.
