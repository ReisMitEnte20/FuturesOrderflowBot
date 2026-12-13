# PROJECT ALPHA III – Literatur zu 20 Richtungen und Top-5-Priorisierung

Stand 13.12.2026 · Branch `research/alpha2-pair` · **nichts auf Marktdaten getestet** (Tests macht der Hauptprozess).
Einordnung gegen die Projekt-Historie: [ALPHA3_TAXONOMY.md](ALPHA3_TAXONOMY.md) (Familien A–P). Eine Zeile je Quelle mit allen Feldern:
[`research/alpha/papers/alpha3_mechanism_matrix.csv`](../../research/alpha/papers/alpha3_mechanism_matrix.csv) (78 Quellen).

## Vorgehen und Lesetiefe (ehrlich)

- **Abgefragt:** Crossref-REST-API (alle 78 DOIs einzeln aufgelöst und Titel/Autoren/Jahr verglichen, plus Titelsuchen), OpenAlex-API
  (Abstracts; nach ca. 80 Aufrufen HTTP 429), Semantic-Scholar-API (Abstracts, die OpenAlex/Crossref nicht liefern), arXiv-API.
  SSRN-Arbeiten nur über ihre Crossref-DOIs (10.2139/…); SSRN-Seiten selbst, Google Scholar, NBER und RePEc/IDEAS wurden **nicht** direkt
  abgefragt (SSRN lieferte schon in ALPHA II HTTP 403; Google Scholar sperrt automatisierte Abfragen). Keine personenbezogenen Daten in Anfragen.
- **Lesetiefe:** 68 Quellen **abstract-only**, 10 **metadata-only** (DOI/Titel geprüft, kein Abstract frei verfügbar, Inhalt nicht gelesen).
  **Kein Volltext gelesen.** Befunde stammen ausschließlich aus Abstracts; Zeiträume/Märkte, die das Abstract nicht nennt, stehen als „n. i. A.“.
- **DOI-Kontrolle:** Vier aus dem Gedächtnis vorgeschlagene DOIs zeigten in Crossref auf **andere** Arbeiten und wurden durch die per Titelsuche
  gefundenen ersetzt (Ané/Geman 2000, Wood/McInish/Ord 1985, Jain/Joh 1988, Tóth et al. 2015). In CSV und Text stehen nur in Crossref gesehene DOIs
  bzw. arXiv-URLs aus der arXiv-API. López de Prado „Advances in Financial Machine Learning“ (Event-/Imbalance-Bars) hat in Crossref keinen
  Buchdatensatz (nur Seminarfolien) und wird deshalb ohne DOI nur erwähnt.
- **2026-Preprints** (Mesfin, Seeck, Chuk, Ntingana, Brown, Vengavillagam, Valenti, Moustafa) sind nicht begutachtet.

Gemeinsame MNQ-Datenlage für die Spalte „Übertragbarkeit“: 1m-OHLCV + 1m-Footprint (Bid/Ask-Volumen je Preis, Delta, Trade-Anzahl ohne Seite),
London 08:00–11:00 (London-Zeit) und NY 09:30–12:00 ET, 448 Sessions Jan–Nov 2026; **keine** Ticks, **kein** Orderbuch, **kein** RTH-Schluss,
**keine** Globex-Nacht, kein VXN/Optionen, kein Makrokalender.

---

## Die 20 Richtungen

Format je Richtung: Quellen → Befund → Gegenargument → MNQ-Übertragbarkeit/Daten → Projekt-Überschneidung → kausale Regel → **Status**.
Status-Werte: **NEU (Top-5)**, **Umbenennung** (bereits getestet), **Reparatur** (alter Test entartet), **DATEN FEHLEN**, **kein Alpha** (nur Methodik/Risiko).

### D01 Volatility Compression/Expansion
- Quellen: Engle & Patton 2001 (10.1088/1469-7688/1/2/305); Lento, Gradojevic & Wright 2007 (10.1080/17446540701206576); Seeck 2026 (10.2139/ssrn.7364204).
- Befund: Volatilität ist persistent **und** mean-reverting; Bollinger-Regeln schlagen Buy-and-Hold nach Kosten nicht (konträr besser); NQ-Band ±VXN/16 kehrt in 85 % zurück, handelbar nur an VXN-Extremen.
- Gegenargument: Kompression sagt Spannweite, nicht Richtung voraus; Projekt-H3 und M34 negativ.
- Übertragbarkeit: Range-Prognose ja, Richtungs-Edge nein; Seeck braucht VXN + Vortagsschluss (fehlen).
- Projekt: Familie I (H3, F31/F32, M06), G (M34).
- Regel: nur als Filter (rv15 / Uhrzeit-Median ≤ P20).
- **Status: Umbenennung** (Squeeze = H3/rv_ratio); Seeck-Variante **DATEN FEHLEN**.

### D02 Directional Efficiency
- Quellen: Lo & MacKinlay 1988 (10.1093/rfs/1.1.41); Lo 1991 (10.2307/2938368); Ntingana 2026 (10.2139/ssrn.6744643).
- Befund: Variance-Ratio lehnt Random Walk für Wochenrenditen ab; nach Kontrolle der Kurzfrist-Abhängigkeit kein Langfrist-Gedächtnis; NQ-5m-Hurst-Regime: persistente Phasen 52,5 % vs. 44,8 % Treffer (Preprint).
- Gegenargument: 1m-Variance-Ratios sind durch Bid-Ask-Bounce verzerrt; Regimefilter im Projekt gescheitert.
- Übertragbarkeit: als **Konditionierer** messbar (1m Close), als Richtungssignal bereits F06.
- Projekt: F06 mom15_voladj (≈ signierte Effizienz, n.s.), v1-regime-sideways, v2-router.
- **Status: NEU nur als Vorzeichenschalter → K3**; als Richtungssignal Umbenennung von F06.

### D03 Intraday Return Persistence
- Quellen: Gao, Han, Li & Zhou 2018 (10.1016/j.jfineco.2018.05.009); Baltussen, Da, Lammers & Martens 2021 (10.1016/j.jfineco.2021.04.029); Rosa 2022 (10.1002/fut.22375); Li, Sakkas & Urquhart 2022 (10.1016/j.finmar.2021.100619); Heston, Korajczyk & Sadka 2010 (10.1111/j.1540-6261.2010.01573.x); Zarattini, Aziz & Barbon 2024 (10.2139/ssrn.4824172); Chuk 2026 (10.2139/ssrn.7609644); Mesfin 2026 (arXiv 2605.04004).
- Befund: Erste Halbstunde (bzw. Rest des Tages) sagt **letzte** Halbstunde voraus, stärker bei Volatilität/Volumen/News; Gamma-Hedging als Treiber; global in 16 Märkten.
- Gegenargument: Rosa 2022 – out-of-sample verschwunden; Mesfin 2026 – 14 OHLCV-Momentum-Familien auf MNQ scheitern (11 schon brutto); Rauschband im Projekt verworfen.
- Übertragbarkeit: Original-Zielfenster (15:30–16:00 ET) fehlt; Varianten bis 12:00 sind M03/M09.
- Projekt: Familie C (M03, M09, Rauschband), J (M05), K (M10, Gegenrichtung).
- **Status: DATEN FEHLEN** (Original) bzw. **Umbenennung** (Morgen-Varianten); M09 → **Reparatur R1**.

### D04 Opening Inventory Imbalance
- Quellen: Boyarchenko, Larsen & Whelan 2023 (10.1093/rfs/hhad020) und 2026 (10.59576/lse.20260701); Berkman, Koch, Tuttle & Zhang 2012 (10.1017/s0022109012000270); Adrian et al. 2020 (10.1016/j.finmar.2020.100564); Dalton et al. „Mind Over Markets“ (10.1002/9781118659724, nicht gelesen).
- Befund: US-Futures steigen zur europäischen Öffnung, verknüpft mit Schluss-Imbalance (Inventarrisiko, asymmetrisch nach Ausverkäufen); hohe Eröffnungskurse kehren im Tag um (Retail-Aufmerksamkeit).
- Gegenargument: Drift 02:00–03:00 ET seit 2021 ≈ 0 (Post-Publikation); Berkman-Effekt an Einzelaktien gebunden.
- Übertragbarkeit: Fenster liegt **vor** unserem London-Fenster (08:00 London = 03:00 ET); Schluss-Imbalance und Globex-Nacht fehlen.
- Projekt: Familie J (amt-m1 mit 0 Trades, M04, M24, F46).
- **Status: DATEN FEHLEN** (Original); London-Proxy = **Reparatur R2** (amt-m1 ohne R-Grenze), kein neuer Mechanismus.

### D05 Volume Clock statt Zeitkerzen
- Quellen: Easley, López de Prado & O'Hara 2012 JPM (10.3905/jpm.2012.39.1.019) und RFS (10.1093/rfs/hhs053); Clark 1973 (10.2307/1913889); Ané & Geman 2000 (10.1111/0022-1082.00286); Easley & O'Hara 1992 (10.1111/j.1540-6261.1992.tb04402.x); Andersen & Bondarenko 2014 (10.1016/j.finmar.2013.05.005, nicht gelesen).
- Befund: In Volumen-/Trade-Zeit werden Renditen nahezu normal (Trade-Anzahl besser als Volumen); Zeit zwischen Trades und unerwartetes Volumen sind informativ; VPIN in Volumenzeit als Toxizitätsmaß.
- Gegenargument: Normalität heißt **weniger** Vorhersagbarkeit; VPIN-Vorhersagekraft mechanisch (Projekt M06 in Gegenrichtung).
- Übertragbarkeit: 1m-Aggregate erlauben nur grobe Volumen-Bars (Bucket ≥ 1 Minute); Trade-Uhr über `fp_trades` (ohne Seite) möglich.
- Projekt: M06, F25–F28, proof-* (generierte Ticks).
- **Status: kein Alpha als Taktwechsel**; die informationsökonomische Aussage („unerwartetes Volumen ändert die Rendite-Dynamik“) geht in **K1** ein. Exakte Volumen-Bars: **DATEN FEHLEN**.

### D06 Volatility-adjusted Momentum
- Quellen: Moskowitz, Ooi & Pedersen 2012 (10.1016/j.jfineco.2011.11.003); Kim, Tse & Wald 2016 (10.1016/j.finmar.2016.05.003, nicht gelesen); Huang, Li, Wang & Zhou 2020 (10.1016/j.jfineco.2019.08.004).
- Befund: TSMOM über 1–12 Monate in 58 Futures; Gegenstudie: je Anlage kaum Evidenz, gepoolte t-Werte unzuverlässig.
- Übertragbarkeit: Monatshorizont, 11 Monate Daten → nicht testbar; Intraday-Analogon ist F06 (n.s.).
- **Status: Umbenennung** (F06, M13).

### D07 Price Impact vs. aggressives Volumen (Kyle λ, OFI)
- Quellen: Kyle 1985 (10.2307/1913210, nicht gelesen); Cont, Kukanov & Stoikov 2013 (10.1093/jjfinec/nbt003); Hasbrouck 1991 (10.1111/j.1540-6261.1991.tb03749.x); Saar 2001 (10.1093/rfs/14.4.1153); Ryu 2013 (10.1016/j.ememar.2012.11.005, nicht gelesen); Tóth et al. 2011 (10.1103/physrevx.1.021006); Takahashi 2025 (arXiv 2508.06788); Amihud 2002 (10.1016/S1386-4181(01)00024-6, nicht gelesen).
- Befund: Preisänderungen linear in OFI am besten Bid/Ask, Steigung ∝ 1/Tiefe; Wirkung konkav und verzögert; **Käufe haben größere permanente Wirkung als Verkäufe, Asymmetrie schrumpft nach langem Anstieg** (Saar); ES-Sekundendaten: Schocks verpuffen in < 1 s.
- Gegenargument: Takahashi erklärt, warum 1m-Delta prognostisch kaum hilft (Projekt |IC| ≤ 0,05).
- Übertragbarkeit: symmetrisches λ bereits getestet; **seitengetrenntes λ** aus 1m-Delta schätzbar; echtes OFI braucht L1-Buch.
- Projekt: Familie H (M03, M07, F24, H1).
- **Status: NEU als Seitenasymmetrie → K2**; OFI/Trade-VAR **DATEN FEHLEN**; symmetrisches λ = Umbenennung.

### D08 Failed Auction / Acceptance
- Quellen: Osler 2003 (10.1111/1540-6261.00588); Kavajecz & Odders-White 2004 (10.1093/rfs/hhg057); Dalton et al. „Markets in Profile“ (10.1002/9781119196709, nicht gelesen); Moustafa, Neagu & Kalita 2026 (arXiv 2609.13825).
- Befund: S/R-Umkehr und Durchbruch-Beschleunigung durch geclusterte Take-Profit/Stop-Orders; S/R = Tiefenspitzen im Buch; AMT-RL auf Aktien-Ticks (Preprint, Kosten unklar).
- Projekt: Familie D (24 Untersuchungen, alle negativ), L (M01/M02).
- **Status: Umbenennung** (Fehlausbruch-, Acceptance-, Sweep-Familie). Tiefe: **DATEN FEHLEN**.

### D09 Orderflow Exhaustion
- Quellen: Campbell, Grossman & Wang 1993 (10.2307/2118454); Llorente, Michaely, Saar & Wang 2002 (10.1093/rfs/15.4.1005); Gervais, Kaniel & Mingelgrin 2001 (10.1111/0022-1082.00349); Lee & Swaminathan 2000 (10.1111/0022-1082.00280); Blume, Easley & O'Hara 1994 (10.1111/j.1540-6261.1994.tb04424.x); Karpoff 1987 (10.2307/2330874).
- Befund: Bei Indizes sinkt die Rendite-Autokorrelation mit dem Volumen (nicht-informativer Druck wird von Market Makern aufgenommen → Umkehr); informierter Handel → Fortsetzung; Hochvolumen-Gewinner kehren schneller um; Volumen trägt Information über Informationsqualität.
- Gegenargument: Horizonte Tag bis Jahre; Einzelaktien zeigen teils Gegenteil (Säfvenblad, ALPHA II).
- Übertragbarkeit: Interaktion Rendite × relatives Volumen auf 15-min-Blöcken mit 1m-OHLCV prüfbar; Footprint-„Exhaustion“-Muster (Absorption, Divergenz) schon getestet.
- Projekt: Familie E (Absorption/Divergenz, negativ), H (N03 nie getestet, M07).
- **Status: NEU als Volumen-konditionierte Autokorrelation → K1**; Footprint-Exhaustion = Umbenennung; Intra-Minuten-Sequenz (4RxV) **DATEN FEHLEN**.

### D10 Liquidity Vacuum
- Quellen: Kirilenko, Kyle, Samadi & Tuzun 2017 (10.1111/jofi.12498); Easley, López de Prado & O'Hara 2011 (10.3905/jpm.2011.37.2.118); Vengavillagam 2026 (10.2139/ssrn.7494858); Christensen, Oomen & Podolskij 2014 (10.1016/j.jfineco.2014.07.007).
- Befund: Flash-Crash-Episoden; 96 % „eventuelle“ Rückkehr in übersprungene Bereiche (ohne Kontrolle); Sprünge auf Niedrigfrequenz stark überschätzt.
- Gegenargument: Projekt-M25 mit Kontrolle: 87,9 % vs. 89,7 % – kein Vorteil.
- **Status: Umbenennung** (M25, spoi-e, scalp-s5); Buchtiefe-Vakuum **DATEN FEHLEN**.

### D11 Relative Volume nach Uhrzeit
- Quellen: Admati & Pfleiderer 1988 (10.1093/rfs/1.1.3); Jain & Joh 1988 (10.2307/2331067); Brown 2026 (10.2139/ssrn.6847024); dazu Gao et al. 2018 (stärker an Hochvolumen-Tagen).
- Befund: Endogene Volumenmuster; Volumen-Rendite-Beziehung bis 4 h verzögert und für positive Renditen steiler; ES: L-förmiger Liquiditätsabfall.
- Projekt: F27/F28 (Haupteffekt n.s.), M09 (entartet, n = 2).
- **Status: Haupteffekt = Umbenennung; M09 = Reparatur R1; als Interaktion Teil von K1.**

### D12 Persistenz aggressiver Käufer/Verkäufer (Long Memory)
- Quellen: Lillo & Farmer 2004 (10.2202/1558-3708.1226); Bouchaud, Gefen, Potters & Wyart 2004 (10.1080/14697680400000022); Lillo, Mike & Farmer 2005 (10.1103/PhysRevE.71.066122); Tóth, Palit, Lillo & Farmer 2015 (10.1016/j.jedc.2014.10.007); Bouchaud, Farmer & Lillo 2009 (10.1016/b978-012374258-2.50006-3, nicht gelesen).
- Befund: Ordervorzeichen haben Long Memory (H ≈ 0,7), **kompensiert** durch Größe/Liquidität → Renditen nahezu weiß; Ursache Order-Splitting; Preis = Propagator-Balance.
- Gegenargument/Übertragbarkeit: Die Theorie sagt gerade **keinen** Preis-Edge aus persistentem Fluss voraus – konsistent mit ALPHA-007 (CVD n.s.). Prüfung braucht Trade-Vorzeichen.
- **Status: DATEN FEHLEN** (Trade-Ebene); 1m-Delta-Proxy wäre Umbenennung von F11–F16.

### D13 Asymmetrische Long-/Short-Struktur
- Quellen: Bekaert & Wu 2000 (10.1093/rfs/13.1.1); Valenti 2026 (10.2139/ssrn.6074846); dazu Boyarchenko et al. 2023 (asymmetrische Reaktion), Jain & Joh 1988, Rossi & Fantazzini 2015.
- Befund: Volatility Feedback statt Leverage; range-basierte Intraday-Asymmetrie wirkt kontrarian am Folgetag (SPY).
- Projekt: ALPHA-001 (Short stärker, n.s.), ALPHA2 P1 (unklar), M04-T2/M05 (Session-Folge, negativ).
- **Status: Richtungssplit = Umbenennung**; Verteilungsasymmetrie innerhalb eines Fensters ist **neu → K5**.

### D14 Auction Market Theory
- Quellen: nur Praktikerliteratur (Dalton et al., „Mind Over Markets“, „Markets in Profile“ – nicht gelesen) und Moustafa et al. 2026 (Preprint). Keine begutachtete empirische Arbeit gefunden (Crossref-Suchen „market profile auction futures“, „Steidlmayer“).
- Projekt: V1 (POC), H2, amt-m1..m3, s1-*.
- **Status: fast vollständig Umbenennung.** Einzige ungeprüfte AMT-Größe mit Footprint-Bezug: Zusammensetzung des Volumens **am Session-Extrem** („poor/unfinished high“) → **K4** (niedriger Prior, keine begutachtete Evidenz).

### D15 Volumenprofil-Migration
- Quellen: keine begutachtete Quelle gefunden (gleiche Suchen wie D14); Konzept aus Praktikerliteratur.
- Projekt: amt-m3-poc-migration (negativ, −3.319), F34.
- **Status: Umbenennung.**

### D16 Realized Volatility / Regimes (HAR-RV)
- Quellen: Corsi 2009 (10.1093/jjfinec/nbp001); Andersen, Bollerslev, Diebold & Labys 2003 (10.1111/1468-0262.00418); Patton & Sheppard 2015 (10.1162/REST_a_00503); Bollerslev, Li & Zhao 2020 (10.1017/s0022109019000097); Amaya, Christoffersen, Jacobs & Vasquez 2015 (10.1016/j.jfineco.2015.02.009); Mesfin 2026 (arXiv 2605.11423).
- Befund: HAR-RV prognostiziert Volatilität gut; **negative Semivarianz/negative Sprünge → höhere künftige Volatilität**; im Aktien-Querschnitt sagen „gut minus schlecht“-Volatilität und realisierte Schiefe künftige Renditen **negativ** voraus; MNQ-Tagesklassifikator: kein Richtungs-Edge.
- Gegenargument: Volatilitätsprognose ≠ Rendite; Querschnitt ≠ Zeitreihe; Projekt-Regimefilter gescheitert.
- **Status: HAR/Regime = kein Alpha (Risiko); signierte Semivarianz als Renditeprädiktor = NEU → K5.**

### D17 Trendqualität
- Quellen: Lempérière et al. 2014 (10.21314/jois.2014.043); dazu Ntingana 2026, Mesfin 2026.
- Befund: Trendfolge über zwei Jahrhunderte stabil (t ≈ 5 seit 1960), **Sättigung bei starken Signalen** – Monats-/Jahreshorizont.
- **Status: Umbenennung** (F06, Trend-Filter); Qualitätsmaß geht als Effizienz in **K3** ein.

### D18 Eventbasierte Bars
- Quellen: Mandelbrot & Taylor 1967 (10.1287/opre.15.6.1057); Ané & Geman 2000; Clark 1973; López de Prado (Buch, kein Crossref-DOI).
- Befund: Preisänderungen je Transaktionsanzahl annähernd gaußverteilt.
- **Status: DATEN FEHLEN** (Tick-/Imbalance-Bars brauchen Tickstrom); 1m-Volumen-Bars nur grob, kein eigener Mechanismus.

### D19 Sessionübergreifende Preisfindung
- Quellen: Lou, Polk & Skouras 2019 (10.1016/j.jfineco.2019.03.011); Cooper, Cliff & Gulen 2008 (10.2139/ssrn.1004081); Hendershott, Livdan & Rösch 2020 (10.1016/j.jfineco.2020.06.006); Barclay & Hendershott 2003 (10.1093/rfs/hhg030); Hasbrouck 2001 (10.2139/ssrn.252304); Bogousslavsky 2016 (10.2139/ssrn.2869624).
- Befund: Tug of war zwischen Overnight- und Intraday-Komponente (Querschnitt); Aktienprämie nur overnight, hohe Eröffnungen fallen in der ersten Stunde; vorbörsliche Preisänderungen informativer; Preisfindung im E-mini.
- Gegenargument: Querschnittsbefunde; Overnight-Drift zerfallen; Projekt M04/M05 negativ.
- **Status: Original DATEN FEHLEN** (Vortagsschluss, Globex-Nacht); London-Proxy = Umbenennung (M05, F44–F46) bzw. Reparatur R2.

### D20 Zeitabhängige Liquiditätsmuster
- Quellen: Wood, McInish & Ord 1985 (10.1111/j.1540-6261.1985.tb04996.x); Andersen & Bollerslev 1997 (10.1016/S0927-5398(97)00004-2, nicht gelesen); Rossi & Fantazzini 2015 (10.1093/jjfinec/nbu006); Kang, Lin & Xiong 2022 (10.1016/j.jedc.2022.104313, nicht gelesen); dazu Heston et al. 2010, Brown 2026.
- Befund: Öffnungs-/Schlussminuten anders verteilt (höhere Renditen/SD), ohne sie sinkt die Autokorrelation; E-mini-Volatilität mit Long Memory + periodischem Leverage-Effekt.
- Projekt: M10, M11, F29, F43.
- **Status: kein eigener Alpha-Mechanismus**; methodische Vorgabe für K1–K5: Öffnungsphase (erste 30 Sessionminuten) nicht als Entscheidungspunkt. Spread-/Tiefenmuster: **DATEN FEHLEN**.

---

## Top-5: neue, mit vorhandenen Daten testbare Mechanismen

### Gemeinsames Protokoll (für K1–K5 vorab zu fixieren)

- Universum: alle Sessions mit `used = 1`, ohne Datenlücke; London und NY getrennt geschätzt **und** gepoolt berichtet.
- Entscheidung am **Schluss** der 1m-Kerze t; Einstieg Open(t+1); Ausstieg Close(t+h); Vorwärtsfenster vollständig in derselben Session.
  Entscheidungsraster **nicht überlappend**: Sessionminute 30, 30+h, 30+2h … (erste 30 Minuten nur als Lookback, D20).
- Schwellen/Terzile nur aus **vorherigen** Sessions derselben Art (expandierend, ≥ 20 Sessions Vorlauf; Burn-in nicht ausgewertet).
- Kosten: 1,0 Punkt Round Trip (0,50 USD/Seite + 1 Tick/Seite, wie ALPHA-004); Stress: 1,5 Punkte (2 Ticks).
- Inferenz: Day-Block-Bootstrap B = 10.000, fester Seed, einseitig in Hypothesenrichtung. **Holm über die 5 Primärtests**, BH berichtet.
- Erfolg (alle nötig): Holm p < 0,05 · |t| ≥ 3 (Harvey/Liu/Zhu-Hürde) · Effekt gleiches Vorzeichen in dev (< 01.09.2026) **und** test (≥ 01.09.2026)
  · ökonomische Regel netto > 0 bei 1,0 Pkt und nicht negativ bei 1,5 Pkt · kein Einzeltag trägt > 20 % des Nettos.
- Abbruch allgemein: Ein Kriterium verfehlt → „verworfen“; **keine** Nachbarschwellen, Horizonte oder Sessions nachschieben.
- Selbst bei Erfolg nur „Hypothese für Vorwärtsdaten nach 24.11.2026“ (kein Holdout vorhanden).

### K1 – Volumen-konditionierte Rendite-Autokorrelation (Campbell/Grossman/Wang 1993; Llorente et al. 2002)

- **Hypothese:** Ein 15-min-Kursschritt auf ungewöhnlich hohem Volumen (relativ zur gleichen Sessionzeit) setzt sich **weniger** fort bzw. kehrt
  stärker um als derselbe Schritt auf normalem Volumen (Index-Vorhersage von CGW; Vorzeichen vorab fixiert).
- **Formel:** Blöcke k à 15 min ab Sessionstart. r_k = ln(Close_letzte Kerze k / Open_erste Kerze k); V_k = Σ Volumen;
  RV_k = ln(V_k / Median der Blöcke k derselben Session-Art über die 20 Vortage).
  Regression gepoolt: r_{k+1} = a_session + b·r_k + **c·(r_k · RV_k)** + e. **H1: c < 0.**
- **Entscheidungszeitpunkt:** Schluss der letzten Kerze von Block k (k ≥ 2); Einstieg Open der ersten Kerze von k+1; Ausstieg Close der letzten Kerze von k+1.
- **Ökonomische Regel / Vergleichsgruppe:** Fade −sign(r_k) für Block k+1, wenn RV_k im oberen Terzil **und** |r_k| ≥ Median|r| (Vortage).
  Vergleich: identischer Fade im **unteren** RV-Terzil und unbedingter Fade.
- **Primäre Kennzahl:** c (t aus Day-Block-Bootstrap); ökonomisch Δ = Netto(Fade | RV hoch) − Netto(Fade | RV niedrig) in Punkten je Trade.
- **Abbruch:** c ≥ 0 in dev oder test; t(c) > −3; Netto(Fade | RV hoch) ≤ 0; < 150 Ereignisse im oberen Terzil.
- **Warum keine Umbenennung:** ALPHA-007 testete Rendite (F01–F04) und relatives Volumen (F27/F28) nur als **Haupteffekte**; die Interaktion
  (Volumen ändert Vorzeichen/Größe der Autokorrelation) wurde nie gerechnet. N03 (ALPHA II) wurde ausdrücklich nicht gewählt. M07 konditioniert auf
  das Residuum Preis ~ **Delta**, nicht auf Volumen relativ zur Uhrzeit; M09 konditioniert die Eröffnungsrichtung bis 12:00 (entartet).
- Daten: 1m OHLCV – vorhanden.

### K2 – Seitengetrennte Preiswirkung (Kyle-λ für Käufer vs. Verkäufer; Saar 2001)

- **Hypothese:** Wenn aggressive Käufe in den letzten 30 Minuten pro Kontrakt mehr Preisbewegung erzeugen als aggressive Verkäufe (dünnere
  Angebotsseite / informativere Käufe), steigt der Preis in den nächsten 15 Minuten; spiegelbildlich für Verkäufe.
- **Formel:** Fenster i = t−29 … t (gleiche Session). ΔP_i = Close_i − Close_{i−1} (Punkte); D_i = fp_delta_i / 1.000; D⁺ = max(D,0), D⁻ = min(D,0).
  OLS: ΔP_i = α + λ⁺·D⁺_i + λ⁻·D⁻_i + ε_i (nur wenn ≥ 8 Kerzen mit D > 0 **und** ≥ 8 mit D < 0).
  **A_t = (λ⁺ − λ⁻) / (|λ⁺| + |λ⁻|).** R_t = Close(t+15) − Open(t+1).
- **Entscheidungszeitpunkt:** Schluss Kerze t im 15-min-Raster ab Sessionminute 30.
- **Vergleichsgruppe:** gleiche Terzilregel mit symmetrischem λ30 (F24) und mit cvd30_norm; zusätzlich Regression
  R_t = β0 + **β1·A_t** + β2·λ30_t + β3·cvd30_norm_t + β4·ret30_t (inkrementeller Gehalt).
- **Primäre Kennzahl:** S = Mittel(R | A oberes Terzil) − Mittel(R | A unteres Terzil) in Punkten; H: S > 0 und β1 > 0.
- **Ökonomisch:** Long oberes / Short unteres Terzil, 15-min-Zeitausstieg; netto je Trade > 0.
- **Abbruch:** S ≤ 0 in dev oder test; t(S) < 3 oder β1 nach Kontrollen n.s.; Netto ≤ 0; A_t an < 60 % der Rasterpunkte definiert.
- **Warum keine Umbenennung:** Alle bisherigen Impact-Tests (F24 λ30, M03 λ-Terzil, M07 Residuum, H1 Effizienz je Delta) schätzen **eine**
  symmetrische Steigung oder ein Residuum. Die Seitenasymmetrie der Preiswirkung ist eine andere Größe (A_t kann bei gleichem λ30 beliebig sein).
- Daten: 1m-Footprint-Delta + Close – vorhanden. Achtung: Ryu 2013 (Futures-Asymmetrie) vor dem Lauf lesen, derzeit nur Titel.

### K3 – Effizienz-Regime als Vorzeichenschalter (Variance Ratio/Efficiency Ratio; Lo & MacKinlay 1988)

- **Hypothese:** In gerichteten Phasen (hohe Pfad-Effizienz) setzt sich die 15-min-Bewegung fort, in zerfahrenen Phasen (niedrige Effizienz) kehrt sie um.
- **Formel:** ER_t = |C_t − C_{t−30}| / Σ_{i=t−29..t} |C_i − C_{i−1}|; s_t = ln(C_t / C_{t−15}); R_t = ln(Close(t+15) / Open(t+1)).
  R_t = a + β_L·s_t·1[ER niedrig] + β_M·s_t·1[ER mittel] + β_H·s_t·1[ER hoch] + e (Terzile aus Vortagen). **H: Δβ = β_H − β_L > 0.**
- **Entscheidungszeitpunkt:** Schluss Kerze t im 15-min-Raster ab Sessionminute 30.
- **Ökonomisch / Vergleichsgruppe:** ER hoch → Position sign(s_t); ER niedrig → −sign(s_t); mittel → flach. Vergleich: unbedingtes Folgen und unbedingtes Faden von s_t.
- **Primäre Kennzahl:** Δβ (t aus Day-Block-Bootstrap); ökonomisch Netto je Trade.
- **Abbruch:** Δβ ≤ 0 in dev oder test; t(Δβ) < 3; Netto ≤ 0; einer der beiden Arme in **beiden** Sessions negativ.
- **Warum keine Umbenennung:** F06 (ret15/rv15) nutzt Effizienz als **Richtungsprädiktor**; Regimefilter (v1-regime-sideways, v2-router) schalteten
  **andere Setups** über regelbasierte Trendklassen ein/aus. Hier schaltet das Regime das **Vorzeichen** desselben Preissignals – eine einzige,
  vorab fixierte Interaktion. **Warnung:** ALPHA-007 zeigte eine schwache 5-min-Umkehr in London; deshalb Horizont fest 15 min, Lookback fest 30.
- Daten: 1m Close – vorhanden.

### K4 – Unfertige Auktion am Session-Extrem (AMT „poor high/low“, Footprint am Extrempreis)

- **Hypothese:** Ein Session-Hoch, an dessen Extrempreis noch aggressive Käufer mit nennenswertem Volumen gehandelt haben („unfertig“), wird in
  den nächsten 60 Minuten häufiger wieder erreicht als ein Hoch mit dünnem bzw. rein passivem Volumen am Extrem („fertig“); spiegelbildlich für Tiefs.
- **Formel:** Session-Hoch H, gesetzt in Kerze j, seit 15 min nicht überschritten → Ereignis bei t0 = j + 15. Footprint der Kerze j am Preis H:
  V_H = Bid+Ask, A_H = Ask-Volumen, Vmed_j = Median-Volumen je Preislevel in Kerze j.
  **unfertig:** A_H ≥ 1 und V_H ≥ 0,5·Vmed_j · **fertig:** A_H = 0 oder V_H ≤ 0,1·Vmed_j · sonst ausgeschlossen. (Tief: B_L analog.)
  Ergebnis: Revisit = ein High ≥ H in (t0, t0+60] in derselben Session (sonst Ereignis verworfen).
  Schichtung nach d = (H − C_{t0}) / ATR14_{t0} in Quintilen (Grenzen aus Vortagen).
- **Entscheidungszeitpunkt:** Schluss der Kerze t0 (Klassifikation nutzt nur Kerze j < t0).
- **Vergleichsgruppe:** „fertige“ Extreme derselben Schicht; zusätzlich Kontroll-Swinghochs (5-Kerzen-Fraktal) gleichen Alters und Abstands.
- **Primäre Kennzahl:** geschichtete Differenz der Revisit-Quoten (unfertig − fertig) in Prozentpunkten; H: ≥ 10 pp.
- **Ökonomisch (nur falls Primärtest besteht, vorab fixiert):** bei unfertigem Hoch und d ∈ [0,5; 2] ATR Long bei Open(t0+1), Ziel H − 1 Tick, Zeitausstieg 60 min, kein Stop; netto > 0.
- **Abbruch:** Differenz < 10 pp oder ≤ 0 in dev/test; Revisit-Quote der fertigen Extreme > 85 % (Deckeneffekt → nicht informativ, wie M25);
  < 100 Ereignisse je Gruppe.
- **Warum keine Umbenennung:** M25 prüft Volumenlücken **innerhalb** von Impulsen; H2 Akzeptanz außerhalb der Value Area; Fehlausbruch-Familie
  Ablehnung an **vorher bekannten** Levels; V1 den Vortags-POC. Keine Untersuchung klassifiziert Session-Extreme nach der Bid/Ask-Zusammensetzung
  **am Extrempreis**. Prior niedrig: nur Praktikerliteratur.
- Daten: 1m-Footprint je Preis – vorhanden (Intra-Minuten-Reihenfolge wird nicht benötigt).

### K5 – Signierte Semivarianz / Verteilungsasymmetrie (Patton & Sheppard 2015; Bollerslev, Li & Zhao 2020; Amaya et al. 2015)

- **Hypothese:** Wenn die Varianz der letzten 30 Minuten überwiegend aus Aufwärtsminuten stammt („gute“ Volatilität), ist die Rendite der
  nächsten 30 Minuten niedriger, und umgekehrt – **über** die einfache 30-min-Rendite hinaus.
- **Formel:** r_i = ln(C_i/C_{i−1}), i = t−29 … t. RS⁺ = Σ r_i²·1[r_i > 0], RS⁻ = Σ r_i²·1[r_i < 0];
  **SJ_t = (RS⁺ − RS⁻) / (RS⁺ + RS⁻)**. R_t = ln(Close(t+30) / Open(t+1)).
  R_t = a + **γ·SJ_t** + δ·ret30_t + φ·rv30_t + e. **H: γ < 0.**
- **Entscheidungszeitpunkt:** Schluss Kerze t im 30-min-Raster ab Sessionminute 30.
- **Vergleichsgruppe:** dieselbe Terzilregel auf ret30 (vorzeichengleich) – zeigt, ob SJ mehr ist als Momentum/Umkehr.
- **Primäre Kennzahl:** γ (t aus Day-Block-Bootstrap); ökonomisch Short oberes / Long unteres SJ-Terzil, 30-min-Zeitausstieg, netto je Trade.
- **Abbruch:** γ ≥ 0 in dev oder test; t(γ) > −3; Netto ≤ 0; |Korrelation(SJ, ret30)| > 0,8 (dann Umbenennung von ret30 → verworfen).
- **Warum keine Umbenennung:** ALPHA-007 enthält unsignierte Volatilität (rv15, rv_ratio, atr14), signierte Renditen (ret*) und Kerzenform je
  **eine** Kerze (clv, wick_imb); keine Größe misst die Asymmetrie der Renditeverteilung über ein Fenster. Übertragung Querschnitt (Wochen) →
  Zeitreihe (30 min) ist **ungeprüft** – geringer Prior.
- Daten: 1m Close – vorhanden.

### Bewusst nicht in die Top-5 aufgenommen

| Kandidat | Grund |
|---|---|
| Reparaturen R1 (M09 RVOL-Terzile), R2 (amt-m1 ohne R-Grenze) | kein neuer Mechanismus; zählen zur alten Familie (siehe Taxonomie) |
| Umkehr nach illiquiden Bewegungen (Kang et al. 2022) | M07 zeigte das nur explorativ in Gegenrichtung → nachträgliche Hypothese; Quelle nicht gelesen |
| Volumen-Bars / Trade-Uhr | Taktwechsel, kein Mechanismus; nur Robustheitsprüfung für K1 |
| Session-Asymmetrie London → NY (Valenti 2026) | Variante von M05/M04-T2 |

## Richtungen mit „DATEN FEHLEN“

| Richtung / Mechanismus | Fehlende Daten |
|---|---|
| D07 Order Flow Imbalance nach Cont/Kukanov/Stoikov; Trade-VAR nach Hasbrouck | L1-Orderbuch (Bid/Ask-Größen je Update), Quotes |
| D10 Liquidity Vacuum im Orderbuch-Sinn; D08 S/R als Tiefenspitzen | Markttiefe je Level (DOM) |
| D12 Long Memory der Ordervorzeichen, Propagator, Order-Splitting | Trade-Ebene mit Aggressor (echte Ticks) |
| D05/D18 exakte Volumen-, Tick- und Imbalance-Bars | Tickstrom (1m nur grob) |
| D09 Exhaustion über Intra-Minuten-Sequenz (4RxV, Max/Min-Delta) | echte Ticks (Reihenfolge in der Minute) |
| D03 Intraday-Momentum zur letzten Halbstunde (Gao; Baltussen) | RTH bis 16:00 ET, Vortagsschluss, Gamma |
| D04 Overnight Drift 02:00–03:00 ET, Schluss-Imbalance, echtes Overnight-Inventar | Globex-Nacht, Settlement, Schlussauktion |
| D19 Overnight vs. Intraday (Tug of War), Close→Open-Rendite | vollständiger Globex-Tag |
| D01 VXN-Band (Seeck) | VXN-Tageswerte |
| D20 Spread-/Tiefenmuster nach Uhrzeit | Orderbuch |
| (Projekt M28) PIN | vorzeichenbehaftete Trade-Anzahlen |

Teilweise mit Proxy möglich, aber nicht neu: D11 (R1), D04/D19 London-Proxy (R2, M05), D16 HAR als Risikomodell (M13).
