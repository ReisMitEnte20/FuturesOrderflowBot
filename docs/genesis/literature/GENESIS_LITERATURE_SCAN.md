# GENESIS – Literaturscan: Orderflow-Mechanismen, die mit reinen MNQ-Trades prüfbar sind

Stand: 23.12.2026 · nur Forschung, keine Ausführung · Datei mit allen Einträgen: [genesis_papers.json](genesis_papers.json)

**Datenlage, für die dieser Scan gilt:** historische MNQ-Einzeltrades ab mindestens Mitte 2022 (Zeitstempel, bei älteren
Daten in Millisekunden; Preis; Größe; Aggressor-Seite aus ATAS). **Keine** historischen Bid/Ask-Quotes, **kein** Orderbuch,
**keine** Market-by-Order-Daten, **keine** Teilnehmer-IDs.

**Grundregel:** Kein Eintrag hier ist ein Strategieergebnis. Alles unten sind Hypothesen aus der Literatur mit
vorgeschlagenem Test. Zahlen aus Papern sind deren Angaben und **nicht** von uns nachgerechnet.

---

## 1. Methode

### 1.1 Abgleich mit dem Bestand (keine Dubletten)

Vor dem Scan wurde der ALPHA-Bestand in `A:\Projects\FOB-alpha4` eingelesen:

- `research/alpha4/literature/reviews.jsonl` (1.933 eigene Bewertungen), `library_meta.jsonl.gz` (51.775 Metadatensätze),
  `mechanisms.json` (125 Mechanismen L4-M01 … L4-M125),
- `research/alpha/papers/library.jsonl` (1.883 Einträge ALPHA II/III), `docs/alpha/PAPER_LIBRARY.md`,
  `docs/alpha4/ALPHA4_LITERATURE_REVIEW.md`.

Ein Kandidat galt als **schon bewertet**, wenn DOI oder normalisierter Titel dort mit Lesestufe ≥ 3 (Abstract) vorkommt.
Solche Arbeiten wurden **nicht** erneut aufgenommen. Ausnahmen (ausdrücklich als „Upgrade“ markiert): nur dann, wenn wir
jetzt den Volltext gelesen haben und die ALPHA-Bewertung auf Abstract-Ebene lag (1 Fall: Kirilenko et al., Flash Crash).
Chung & Bellotti 2021 wurde ebenfalls im Volltext gelesen, ist in ALPHA IV aber schon auf Stufe 4 bewertet und daher
**nicht** dupliziert. Zentrale, schon bewertete Arbeiten (Cont/Kukanov/Stoikov 2014, Bouchaud et al. 2004, Easley/López de
Prado/O'Hara 2012, Andersen/Bondarenko 2014/2015 RoF, Rodas 2026 NQ-Null, Gatto 2026 Maker-P&L, Kurov 2008, Chague et al.
2019) werden unten nur zitiert, nicht neu bewertet.

### 1.2 Suchabfragen und Zählung je Stufe (tatsächlich gezählt)

| Stufe | Quelle / Schritt | Abfragen | Treffer |
|---|---|---|---|
| 1 | OpenAlex `search` (je ≤ 50) | 63 | 3.125 |
| 1 | Crossref `query.bibliographic` (je ≤ 40) | 63 | 2.518 |
| 1 | arXiv-API (je ≤ 60) | 20 | 354 (4 Abfragen lieferten 0, s. Grenzen) |
| 2 | Dedupe (DOI, normalisierter Titel) | – | **4.702** eindeutige Kandidaten |
| 2 | davon in ALPHA schon mit Abstract/Volltext bewertet | – | 465 (ausgeschlossen) |
| 2 | davon in ALPHA-Metadaten vorhanden (inkl. der 465) | – | 2.085 |
| 2 | neu | – | 4.237 (2.714 mit Abstract in den Metadaten) |
| 3 | grobes Keyword-Screening (Score ≥ 10 / ≥ 12) | – | 281 / 143 |
| 3 | Gezielte Klassiker-Suche (Crossref + Semantic Scholar für Abstracts) | 30 | 60 Treffer, 27 übernommen |
| 3 | Ergänzungsabfragen Crossref (Aggressor, Slippage, Nasdaq-Futures, E-mini …) | 15 | 180 Treffer, 15 übernommen |
| 4 | Titel-Sichtung von Hand (Top 260 nach Score, je Familie Top 16, arXiv-Liste Top 70) → Abstract-Lektüre | – | ca. 130 Abstracts gelesen |
| 4 | davon nach Ausschluss von ALPHA-Dubletten und Mehrfachversionen in die JSON übernommen | – | **116** (103 Abstract, 13 Volltext) |
| 5 | Volltext-Versuche (nur legal frei: arXiv, frei zugängliche Repositorien) | 16 | 14 erfolgreich, 2 gescheitert |
| 6 | METADATA_ONLY-Einträge (nicht gelesen, nur dokumentiert) | – | 76 |

Die 12 Suchfamilien (Abfragen im Skript, je 3–8 Formulierungen): Order-Flow-/Trade-Imbalance, Trade-Vorzeichen und
Long-Memory, Preis-Impact/Kyle-λ/Propagator, Kurzfrist-Umkehr/-Momentum, Hawkes/Trade-Intensität, VPIN/Toxizität,
Intraday-Saisonalität E-mini/Nasdaq, Absorption/Großtrades/Iceberg, Auction Market Theory/Volumenprofil/Support-Resistance,
Ausführungskosten/Slippage, Scalping/Daytrader-/Prop-Evidenz, Trade-Klassifikation/Lead-Lag. Gescheiterte Volltexte:
Chague et al. 2019 (Repositorium-Timeout), Aït-Sahalia et al. 2022 (NBER-PDF HTTP 403). SSRN-PDFs wurden **nicht**
automatisch abgerufen (Downloadschutz); betroffene Arbeiten stehen nur auf Abstract-Stufe.

Volltexte wurden nur abschnittsweise gelesen (Abstract, Einleitung, Daten/Ergebnisse, Fazit; im Feld `notes` je Eintrag
genannt), **nicht gespeichert** und nicht nachgerechnet.

### 1.3 Status-Definition in `genesis_papers.json`

`status` ist die **höchste erreichte Stufe**, `read_depth` sagt ehrlich, was gelesen wurde.

| Status | Bedeutung | Anzahl |
|---|---|---|
| METADATA_ONLY | nur Titel/Metadaten, nicht gelesen | 76 |
| ABSTRACT_READ | Abstract selbst gelesen, kein für uns verwertbarer Mechanismus | 51 |
| FULLTEXT_READ | Volltext abschnittsweise gelesen, kein eigener Mechanismus (Review) | 1 |
| MECHANISM_EXTRACTED | Mechanismus herausgearbeitet, aber nicht mit Trades-only prüfbar oder nur Diagnose/Prior | 41 |
| IMPLEMENTABLE | Mechanismus + konkreter Trades-only-Test (siehe Abschnitt 3) | 23 |
| **Summe** | | **192** |

Lesetiefe: 13 × `fulltext_sections`, 103 × `abstract`, 76 × `metadata`. Von den 23 IMPLEMENTABLE-Einträgen beruhen
**8 auf Volltext** und **15 nur auf dem Abstract**. „IMPLEMENTABLE“ heißt: prüfbar – nicht: wirksam.

Trades-only erfüllbar (alle gelesenen Einträge, n = 116): ja 67 · teilweise 31 · nein 18.

### 1.4 Grenzen des Scans

- **Google Scholar** wurde nicht abgefragt (keine API, Nutzungsbedingungen). **SSRN, NBER, RePEc** wurden nur indirekt
  über Crossref-/OpenAlex-Metadaten (DOI-Präfixe 10.2139, 10.3386) erfasst, nicht über eigene Suchmasken.
  **CME-Research-Veröffentlichungen** wurden nicht systematisch durchsucht – offene Lücke.
- OpenAlex gewährt ohne Schlüssel nur ein kleines gemeinsames Tagesbudget; deshalb keine Citation-Chaining-Runde.
- arXiv drosselte; 4 Abfragen (`"trade sign"`, `"Nasdaq futures"`, `"market profile"`, `"scalping"`) lieferten 0 Treffer.
  Das ist ein Zugriffs-, kein Inhaltsbefund.
- Keyword-Score ist grob; die Hand-Sichtung lief über Titel. Relevante Arbeiten mit unauffälligem Titel können fehlen.
- Hall 2026 (arXiv 2609.14859, Prop-Firm-Mathematik) war vorab bekannt und wurde nicht erneut erfasst.

---

## 2. Was die Literatur zu Trades-only-Orderflow insgesamt sagt (Kurzfassung)

1. **Der Fluss ist vorhersagbar, der Preis kaum.** Trade-Vorzeichen haben Long-Memory (Lillo/Farmer 2004; Ursache
   Order-Splitting: Tóth et al. 2015, Sato/Kanazawa 2023). Der Preis bleibt trotzdem nahezu effizient, weil Liquidität
   gegen den vorhersagbaren Teil arbeitet (Lillo/Farmer 2004; Taranto et al. 2018; Sato et al. 2025; Jaisson 2015).
   Folge: **Naives CVD-/Delta-Momentum muss scheitern**; höchstens die **Überraschung** im Fluss bewegt den Preis.
2. **Richtungsinformation einzelner Market-Orders ist extrem kurzlebig** (Bacry/Muzy 2014: Impact nur in sehr kurzem
   Intervall; Aït-Sahalia et al. 2022: Wert jeder Millisekunde; Baron et al. 2018: Latenzrang bestimmt HFT-Erfolg;
   Aquilina et al. 2022: Rennen in Mikrosekunden).
3. **Kosten fressen den Brutto-Edge.** Selbst ein allwissender, rein aggressiver Händler verdient bei kurzen
   Haltedauern wenig (Kearns et al. 2010). LOB-Deep-Learning verliert nach Spread und Gebühren auf jedem Instrument
   (Berti et al. 2026). Krypto: t = 21 für 5-min-Prognose, aber Bewegung kleiner als der Spread (Szemerey 2026).
   NQ-spezifisch (ALPHA-bekannt): OFI/Queue-Depletion ohne Richtung (Rodas 2026); Maker-Halbspread wird vollständig
   durch adverse Drift aufgezehrt (Gatto 2026).
4. **VPIN ist mit exakter Klassifikation wertlos** als Toxizitätsmaß im E-mini (Andersen/Bondarenko 2013/2015); die
   Vola-Prognosekraft von BVC-VPIN ist ein Klassifikationsartefakt. Unsere Aggressor-Flags sind genau die „perfekte“
   Klassifikation – VPIN ist für uns eine Negativkontrolle, kein Signal.
5. **Messbar und wenig erforscht** sind dagegen Effekte, bei denen Fluss und Preis **auseinanderlaufen**:
   „gepinnte“ Preise bei extremer Vorzeichen-Imbalance (Patzelt/Bouchaud 2018 – die beste empirische Definition von
   „Absorption“), temporäre Komponenten nach großen aggressiven Prints (Frino et al. 2007; Kruk 2009), Umkehr nach
   Extrem-Minuten (Rif/Utz 2021, Nasdaq-100-Titel), Endogenität (Hawkes-Verzweigungsrate) vor Überreaktionen
   (Wu et al. 2026, CSI-300-Futures).
6. **Basisraten sind negativ.** Daytrader in Index-Futures verlieren überwiegend (Chague et al. 2019 – in ALPHA bewertet;
   Ryu 2012 KOSPI-200; Baule et al. 2024). HFTs verdienen im E-mini vor allem an Klein- und Fundamentalhändlern
   (Baron/Brogaard/Kirilenko 2012). Historisch profitable Scalper waren **Liquiditätsanbieter** (Silber 1984).
7. **Prop-Mathematik** ist geschlossen lösbar (Fernández 2026: Passquote als Kette von First-Passage-Problemen;
   variiert bei gleichem Ziel/Drawdown um 62 % je nach Kleingedrucktem). Youngblood 2026 meldet für eine
   Null-Edge-MNQ-Strategie unter einem modellierten Topstep-Rahmen einen positiven Erwartungswert – **nur Abstract
   gelesen**, Gültigkeit für Lucid ungeprüft.

---

## 3. Gemeinsames Prüfprotokoll für alle Tests (vor jedem Ergebnis einfrieren)

- **Zeitaufteilung (Vorschlag, mit dem GENESIS-Forschungsregister abzugleichen):** Entwicklung 01.07.2022–30.06.2024 ·
  Validierung 01.07.2024–30.06.2025 · versiegelter Holdout 01.07.2025–13.12.2026 (einmalig) · ab 14.12.2026 nur Forward/Shadow
  (bestehende Forward-Reserve bleibt unberührt).
- **Kosten:** Gebühren und Tickwert ausschließlich aus `config/`. Aggressive Ein-/Ausstiege: Basis 1 Tick Slippage je Seite,
  Stress 2 Ticks. Ergebnisse immer netto. **Effektgröße in Ticks vor Signifikanz** prüfen (Lehre aus Szemerey 2026, Berti 2026).
- **Aggressor-implizierter Mid:** Bid ≈ letzter Preis eines verkäuferinitiierten, Ask ≈ letzter Preis eines
  käuferinitiierten Trades; nur verwenden, wenn beide ≤ X ms alt (X in G15 festlegen). Sonst Trade-Preis plus
  Bounce-Korrektur. Damit wird Bid-Ask-Bounce von echter Preisbewegung getrennt.
- **Ausführungs-Cluster:** Fills mit gleichem Zeitstempel und gleicher Seite zu einem Aggressor-Ereignis zusammenfassen
  (Silverman 2026; ATAS-Aggregation vorher prüfen).
- **Normierung:** signiertes Volumen durch rollierendes Volumen gleicher Tageszeit (20 Handelstage) teilen; alle Schwellen
  als Quantile je Tageszeit-Bucket (Barardehi/Bernhardt 2025: Kalenderzeit-U-Formen sind teils Aggregationsartefakt).
- **Mehrfachtests:** Jede G-Hypothese hat **eine** Primärspezifikation; Holm-Korrektur über alle Primärtests; Varianten
  zählen mit (Anzahl im Register). Shuffle-/Platzebo-Kontrolle ist Pflicht.
- **Allgemeines Kill-Kriterium** zusätzlich zu den spezifischen: Netto-Erwartung je Trade nach Basiskosten ≤ 0 in der
  Entwicklung **oder** Vorzeichenwechsel des Effekts in ≥ 2 von 4 Kalenderhalbjahren der Entwicklung → verworfen, nicht
  nachjustiert.
- **Bereits verworfene ALPHA-Familien** (Intraday-TSMOM, London-Open, Gap/Overnight, Short-Bias, Opening-Reversal,
  Erholung nach Abwärtsschocks, Event-Tage, ORB, Noise-Band, VA-Breakout, GEX, Pre-FOMC) werden hier **nicht** neu
  aufgelegt; Überschneidungen sind je Mechanismus benannt.

---

## 4. Top 25 – sortiert nach Implementierbarkeit mit Trades-only-MNQ-Daten

Bewertung je Mechanismus: **D** Datenpassung (0–3) · **E** Evidenzstärke/Nähe zum Markt (0–3) · **K** Chance, Kosten zu
überstehen (0–3) · **N** neu ggü. ALPHA (0/1). Rang nach Summe, bei Gleichstand D vor E. Typ: Gate = Pflicht-Vorstufe,
Alpha = Richtungshypothese, Filter, Ausführung, Prop, Infra.

| # | ID | Mechanismus | Typ | D | E | K | N | Σ | Hauptquellen | ALPHA-Bezug |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | G01 | Kosten-/Machbarkeitshülle je Haltedauer | Gate | 3 | 3 | 3 | 1 | 10 | Kearns 2010; Roll 1984; Berti 2026; Greer 1992 | L4-M59 |
| 2 | G02 | Absorption: extreme Vorzeichen-Imbalance ohne Preisfortschritt | Alpha | 3 | 2 | 2 | 1 | 8 | Patzelt/Bouchaud 2018; Kempf/Korn 1998 | neu |
| 3 | G03 | Überraschung vs. vorhersagbarer Fluss (CVD-Falsifikation) | Alpha/Gate | 3 | 3 | 1 | 1 | 8 | Lillo/Farmer 2004; Taranto 2018; Sato 2025 | neu |
| 4 | G04 | Verzögerte Imbalance mit Kontrolle der aktuellen | Alpha | 3 | 2 | 1 | 1 | 7 | Chordia/Subrahmanyam 2004; Chordia/Roll/Subrahmanyam 2005 | neu |
| 5 | G05 | Umkehr nach Extrem-Minuten, zerlegt nach Orderfluss | Alpha | 3 | 2 | 2 | 0 | 7 | Rif/Utz 2021; Subrahmanyam 2003; Mu 2010 | L4-M14 offen |
| 6 | G06 | Support/Resistance-Abpraller mit Gedächtnis | Alpha | 3 | 2 | 2 | 0 | 7 | Garzarelli 2014; Chung/Bellotti 2021*; Osler 2000 | *ALPHA-bewertet |
| 7 | G07 | Großer aggressiver Sweep: temporäre Komponente | Alpha | 3 | 2 | 1 | 1 | 7 | Frino/Kruk/Lepone 2007; Kruk 2009; Lesmond 2024 | neu |
| 8 | G08 | Tägliche Aggressor-Imbalance-Umkehr | Alpha | 3 | 2 | 1 | 1 | 7 | Chordia/Roll/Subrahmanyam 2002 | L4-M15 |
| 9 | G09 | Limit-dann-Market-Ausführung | Ausführung | 2 | 2 | 3 | 0 | 7 | Raudys 2015; Brown 2009; Wang 2026 | L4-M99 |
| 10 | G10 | Prop-Evaluation in geschlossener Form + Null-Edge-Test | Prop | 3 | 2 | 2 | 0 | 7 | Fernández 2026; Youngblood 2026; Lutsak 2026 | L4-M124 |
| 11 | G11 | Hawkes-Endogenität (Verzweigungsrate) → Überreaktion/Umkehr | Alpha | 3 | 1 | 1 | 1 | 6 | Wu/Tong/Liu 2026; Wehrli 2021; Filimonov/Sornette 2012/2015 | L4-M32 |
| 12 | G12 | Kauf/Verkauf-Impact-Asymmetrie nach Marktregime | Filter | 3 | 1 | 1 | 1 | 6 | Frino/Lepone/Wang 2007; Ning/Tse 2009 | neu (P1 Short) |
| 13 | G13 | Trade-Zeit-Kyle-λ als Risiko-/No-Trade-Filter | Filter | 3 | 2 | 0 | 1 | 6 | Barardehi/Bernhardt 2025; Hasbrouck 2004; Ahern 2020 | neu |
| 14 | G14 | Exaktes VPIN als Negativkontrolle der Pipeline | Gate | 3 | 3 | 0 | 0 | 6 | Andersen/Bondarenko 2013; Abad 2015; Bambade/Wu 2019; Panayides 2014 | L4-M29 |
| 15 | G15 | Tick-Regime-Diagnose + aggressor-implizierter Mid | Infra | 3 | 2 | 0 | 1 | 6 | Patzelt 2018; Taranto 2018; Roll 1984; Bacry/Delattre/Hoffmann 2012 | neu |
| 16 | G16 | Hawkes-Kauf/Verkauf-Intensitätsdifferenz | Alpha | 3 | 1 | 0 | 1 | 5 | Bacry/Muzy 2014; Anantha/Jain 2024; Da Fonseca/Zaatour 2013 | L4-M32 |
| 17 | G17 | Tick-Sequenz-Muster (nichtlinear) | Alpha/Ausführung | 3 | 1 | 0 | 1 | 5 | Ederington/Lee 2005 | neu |
| 18 | G18 | Uhrzeit-Periodizität algorithmischer Flüsse | Alpha/Ausführung | 3 | 1 | 1 | 0 | 5 | Wu/Zhang/Dai 2022 | L4-M119 |
| 19 | G19 | Isolierte vs. geclusterte Trades (Co-Occurrence) | Alpha | 2 | 1 | 1 | 1 | 5 | Lu/Reinert/Cucuringu 2024 | neu |
| 20 | G20 | Propagator-Residuum-Reversion | Alpha | 2 | 2 | 0 | 1 | 5 | Taranto 2018; Vodret 2022; Naviglio 2025 | L4-M31 teilw. |
| 21 | G21 | Makro-Sprungfenster als Ausschluss | Filter | 3 | 2 | 0 | 0 | 5 | Miao et al. 2013 | L4-M22 |
| 22 | G22 | HFT-Antizipation über Kleinst-Aggressor-Bursts | Alpha | 2 | 2 | 0 | 1 | 5 | Hirschey 2021; Baron 2012 | neu |
| 23 | G23 | Volumen-Uhr statt Kalenderzeit | Infra | 3 | 1 | 0 | 0 | 4 | Easley/López de Prado/O'Hara 2012; Barardehi 2025 | L4-M34 |
| 24 | G24 | Orderflow-Entropie als Vola-Zustand | Filter | 3 | 1 | 0 | 0 | 4 | Singha 2025 (ALPHA) | L4-M24 |
| 25 | G25 | MNQ-spezifischer vs. NQ-Fluss (Retail-Divergenz) | Alpha | 1 | 1 | 1 | 1 | 4 | Baule 2024; Ryu 2012; Micro-E-mini-Preisfindung (ALPHA) | neu |

### 4.1 Prüfvorschläge je Mechanismus

Format: **Merkmal** · **Horizont** · **Basislinie** · **Negativkontrolle** · **Kill-Kriterium** · Erwartung laut Literatur.

**G01 – Kosten-/Machbarkeitshülle (Pflicht vor allen anderen)**
- Merkmal: für Haltedauern h ∈ {10 s, 30 s, 1, 2, 5, 15 min}: Verteilung |Δp_h| in Ticks (aggressor-Mid), Roll-Spread,
  Stop-Slippage (Abstand Stopniveau ↔ erster Print nach Durchbruch), omniszienter Obergrenzen-Gewinn je Trade
  (Richtung ex post bekannt, nur Market-Orders, volle Kosten).
- Basislinie: Zufallseinstieg gleicher Haltedauer. Negativkontrolle: zeitlich gemischte Renditen.
- Kill: Horizont h wird für alle Alpha-Tests **gesperrt**, wenn die nötige Trefferquote für Break-even bei typischem
  Ziel/Stop > 60 % liegt oder der omnisziente Gewinn je Trade < 3 × Round-Trip-Kosten ist.
- Erwartung: Sekunden-Horizonte fallen weg (Kearns, Berti, Aït-Sahalia).

**G02 – Absorption (Imbalance-Sättigung ohne Preisfortschritt)**
- Merkmal: E_N = Σε_i/N über die letzten N ∈ {50, 100, 200} Aggressor-Ereignisse; R_N = Preisänderung (Ticks) über
  dasselbe Fenster. Ereignis: |E_N| ≥ q97,5 (je Tageszeit) **und** |R_N| ≤ 1 Tick. Primärhypothese H2a (Umkehr):
  Rendite der nächsten N Ereignisse hat Vorzeichen −sign(E_N). Alternativhypothese H2b (Ausbruch nach Ende der
  Absorption) vorab registriert, getrennt gezählt.
- Horizont: nächste N Ereignisse; zusätzlich 1/3/5 min.
- Basislinie: Ereignisse mit gleichem |R_N| ≤ 1 Tick, aber |E_N| im Mittelquantil (q40–q60).
- Negativkontrolle: Vorzeichen innerhalb 10-min-Blöcken gemischt (Volumen bleibt), zeitgespiegelte Serie.
- Kill: Mittelwert Vorwärtsrendite < 1 Tick **oder** 95-%-KI der Trefferquote enthält die kostenbedingte Break-even-Quote
  **oder** Vorzeichen unterscheidet sich zwischen 2022/23 und 2023/24.
- Erwartung: Patzelt/Bouchaud zeigen nur Gleichzeitigkeit; Prognose unbewiesen.

**G03 – Überraschung vs. vorhersagbarer Fluss (CVD-Falsifikation)**
- Merkmal: ε̂_t = Prognose des nächsten Vorzeichens aus den letzten 1.000 Vorzeichen (logistisches AR / DAR, nur
  Entwicklungsdaten kalibriert); Fluss je Minute zerlegt in vorhergesagt Σε̂ und Überraschung Σ(ε − ε̂).
- Horizont: 30 s, 1 min, 5 min Vorwärtsrendite.
- Basislinie: rohe CVD-Änderung je Minute. Negativkontrolle: gemischte Vorzeichen.
- Kill (für jede Nutzung von CVD/Delta als Richtungssignal): Steigung des vorhergesagten Flusses auf die
  Vorwärtsrendite OOS nicht Holm-signifikant **oder** < 0,25 Tick je Standardabweichung → „CVD-Momentum“ gilt als
  widerlegt. Überraschungsanteil: nur kontemporär erwartet.
- Erwartung: Null für den vorhersagbaren Teil (Lillo/Farmer; Sato 2025).

**G04 – Verzögerte Imbalance mit Kontrolle der aktuellen**
- Merkmal: OI_t = normiertes signiertes Volumen im Intervall t (1 und 5 min). Regressionen r_{t+1} ~ OI_t und
  r_t ~ OI_{t−1} + OI_t.
- Horizont: 1, 5, 15, 30 min.
- Basislinie: AR(1) der Renditen. Negativkontrolle: OI über Tage gleicher Tageszeit gemischt.
- Kill: OOS-R² ≤ 0 **und** Regel „Vorzeichen von OI_t, halte 5 min“ netto ≤ 0.
- Erwartung: Literatur (NYSE 1996) zeigt Fortsetzung bis ~30 min; im MNQ 2022+ vermutlich Sekunden – deshalb klare
  Nullerwartung als Gegenprobe zu G02.

**G05 – Umkehr nach Extrem-Minuten, zerlegt nach Orderfluss**
- Merkmal: 1-min-Rendite ≤ q0,1 % oder ≥ q99,9 % (je Tageszeit). Zerlegung: Inventar-Fall (signiertes Volumen der
  Minute gleichgerichtet ≥ q90) vs. Überreaktions-Fall (Bewegung ohne entsprechendes Volumen).
- Horizont: 1, 3, 5 min.
- Basislinie: unbedingte Vorwärtsrendite derselben Tageszeit; Platzebo-Ereignisse bei q50-Bewegungen.
- Negativkontrolle: Ereignisse aus gemischten Minuten.
- Kill: mittlere Umkehr < 2 Ticks + Basiskosten **oder** Effekt nur bei Trade-Preis, nicht beim aggressor-Mid
  (= Bounce-Artefakt).
- Erwartung: Rif/Utz: 31 % Umkehr in der Folgeminute (Aktien, abwärts). Überschneidung ALPHA L4-M14 (offen) –
  Ergebnis dort eintragen.

**G06 – Support/Resistance-Abpraller mit Gedächtnis**
- Merkmal: lokale Extrema der aggressor-Mid-Serie auf Skalen τ ∈ {45, 60, 90, 180 s}; Niveau ± 1 Tick; b_prev = Zahl
  früherer Abpraller; Abprall = Umkehr ≥ 2 Ticks vor Durchbruch ≥ 2 Ticks.
- Horizont: bis zur Entscheidung Abprall/Durchbruch (max. 10 min).
- Basislinie: gleiche Statistik auf gemischten Renditen (exakte Garzarelli-Kontrolle).
- Negativkontrolle: Platzebo-Niveaus um +k Ticks verschoben.
- Kill: p(Abprall) − p_shuffle < 3 Prozentpunkte **oder** handelbare Variante (Ziel 4 Ticks, Stop 2 Ticks hinter Niveau)
  netto ≤ 0.
- Erwartung: Aktien 2002: 0,55–0,65 vs. ~0,5; nur auf kurzen Skalen. Nicht mit VA→POC (L4-M37, verworfen) verwechseln.

**G07 – Großer aggressiver Sweep: temporäre Komponente**
- Merkmal: Ausführungs-Cluster (gleiche ms, gleiche Seite) mit Volumen ≥ q99,9 (je Tageszeit) oder ≥ 2 durchschrittene
  Preisstufen.
- Horizont: Pfad −1 … +10 min; Primär: Rendite +1 bis +5 min.
- Basislinie: Zufallszeitpunkte mit gleicher realisierter Vola. Negativkontrolle: Cluster mittlerer Größe.
- Kill: temporärer Anteil (Rückgang ab Spitze) < 1 Tick oder < Kosten; Stabilität über Jahre (Lesmond 2024:
  Größenklassen-Signale brechen strukturell).
- Erwartung: in Index-Futures teilweise Umkehr (Frino et al.), permanenter Rest.

**G08 – Tägliche Aggressor-Imbalance-Umkehr**
- Merkmal: RTH-Tagesimbalance (normiert); Ereignis OI ≤ q10 und Tagesrendite ≤ q10 (spiegelbildlich oben).
- Horizont: nächster RTH-Tag Open→Close.
- Basislinie: reine Renditeumkehr ohne OI (in ALPHA als Overnight-Reversal verworfen – hier nur Zusatznutzen von OI).
- Negativkontrolle: OI über Tage gemischt.
- Kill: kein inkrementeller Effekt von OI (Holm); Achtung geringe Stichprobe (~1.000 Tage, ~100 Ereignisse).

**G09 – Limit-dann-Market-Ausführung**
- Merkmal: für bestehende Signale (P0, PULSE R5 Guard 125): Limit am letzten Preis, warte t ∈ {2, 5, 10 s}, dann Market.
  Konservatives Fill-Modell: Limit-Kauf gilt nur als gefüllt, wenn danach ein Print **unter** dem Limit liegt.
- Basislinie: sofortige Market-Order + 1 Tick. Negativkontrolle: gleiche Taktik auf Zufallssignalen.
- Kill: mittlere Ersparnis < 0,25 Tick **oder** Netto-PnL der Strategie sinkt (adverse Selektion: Fills nur, wenn der Preis
  gegen uns läuft – Gatto 2026).
- Nutzen: Kostenreduktion ohne neue Alpha-Annahme.

**G10 – Prop-Evaluation in geschlossener Form + Null-Edge-Test**
- Merkmal: Fernández-Formel (First-Passage-Kette) für LucidFlex/LucidPro-Regeln (Ziel, Trailing-Drawdown, Stopp des
  Trailings, Prüfhäufigkeit, Tagesverlustlimit) mit der Tagesrenditeverteilung einer Strategie.
- Basislinie: unser Monte-Carlo. Negativkontrolle: Strategie mit negativem Edge in Höhe der Kosten.
- Kill/Bug-Kriterium: Abweichung Formel vs. Monte-Carlo > 1 Prozentpunkt im Gültigkeitsbereich → Fehlersuche.
  Null-Edge-Replikation (Youngblood): positive Netto-Erwartung je Konto nach Gebühren? Wenn ≤ 0 → „Vertragsedge“
  für Lucid verworfen.

**G11 – Hawkes-Endogenität → Überreaktion/Umkehr**
- Merkmal: rollierende Verzweigungsrate n̂ (30-min-Fenster) der Aggressor-Ereignisse, mit stückweise konstanter oder
  Logspline-Baseline (Wehrli 2021) geschätzt; Signal: n̂ ≥ q80 und Fensterrendite ≥ |q80| → Umkehr.
- Horizont: nächstes 15- bzw. 30-min-Fenster.
- Basislinie: reine Kurzfrist-Umkehr ohne n̂; Trade-Anzahl als Proxy.
- Negativkontrolle: n̂ aus simulierten Poisson-Ankünften mit derselben stückweisen Intensität (Filimonov/Sornette 2015).
- Kill: Zusatz-Trefferquote ggü. Basislinie < 2 Prozentpunkte oder Effekt verschwindet nach Kontrolle von Trade-Anzahl/RV.

**G12 – Kauf/Verkauf-Impact-Asymmetrie nach Marktregime**
- Merkmal: permanenter 5-min-Impact großer Kauf- vs. Verkaufs-Cluster (aus G07), bedingt auf Regime (20-Tage-Rendite < 0).
- Nutzung: Richtungsfilter (z. B. für P1 Short Only).
- Basislinie: unbedingte Asymmetrie. Negativkontrolle: Regime-Etiketten monatsweise gemischt.
- Kill: KI der Asymmetrie-Differenz enthält 0 oder Filter verbessert P1 netto nicht.

**G13 – Trade-Zeit-Kyle-λ als Risiko-/No-Trade-Filter**
- Merkmal: λ = Regression Δp über 100 Ereignisse auf signiertes Volumen, je Tageszeit normiert.
- Ziel: nächste 30-min-RV und maximale adverse Bewegung offener Trades.
- Basislinie: HAR-RV + Volumen + Trade-Anzahl. Negativkontrolle: λ aus gemischten Vorzeichen.
- Kill: OOS-ΔR² < 1 % oder Filter verbessert Strategie-Netto nicht. Hinweis: HAR-Sizing ist in ALPHA verworfen (L4-M20);
  λ nicht als Richtungssignal verwenden (Ahern 2020).

**G14 – Exaktes VPIN als Negativkontrolle**
- Merkmal: VPIN (50 Volumen-Buckets, Bucket = 1/50 Tagesvolumen) aus exakten Aggressor-Flags; Gegenstück BVC-VPIN.
- Ziel: nächste 60-min-RV und Ereignisse |Rendite| > 3σ.
- Basislinie: HAR-RV + Volumen + Trade-Anzahl.
- Vorregistrierte Erwartung: exaktes VPIN ohne Zusatznutzen; BVC-VPIN scheinbarer Nutzen, der nach Kontrolle
  verschwindet. Weicht unsere Pipeline davon ab, wird die Pipeline geprüft, nicht der Effekt gefeiert.

**G15 – Tick-Regime-Diagnose + aggressor-implizierter Mid**
- Merkmal: η = Fortsetzungen/(2 · Umkehrungen) der Preisänderungen (Patzelt/Bouchaud), Anteil 1-Tick-Spread-Phasen
  (aus aggressor-Bid/Ask), Roll-Spread, Alter des aggressor-Mids (ms).
- Kill: Medianalter des aggressor-Mids > 500 ms in RTH → Mid nicht verwendbar; dann G03/G20 nur mit Trade-Preis und
  Bounce-Korrektur.

**G16 – Hawkes-Kauf/Verkauf-Intensitätsdifferenz**
- Merkmal: Δλ = λ_Kauf − λ_Verkauf aus bivariatem Exponentialkern-Hawkes (Momentenmethode für Rechenzeit).
- Horizont: 10, 30, 60 s.
- Basislinie: EWMA der signierten Trade-Anzahl mit gleicher Halbwertszeit. Negativkontrolle: gemischte Seiten.
- Kill: Hawkes schlägt EWMA OOS nicht (Diebold-Mariano) oder Vorwärtsbewegung < 1 Tick. Erwartung: Null bei unserer
  Latenz (Bacry/Muzy 2014).

**G17 – Tick-Sequenz-Muster**
- Merkmal: Vorzeichen der letzten k = 3…5 von null verschiedenen Änderungen des aggressor-Mids; Übergangswahrscheinlichkeiten.
- Horizont: nächste Preisänderung.
- Basislinie: Markov 1. Ordnung. Negativkontrolle: dieselbe Analyse auf Trade-Preisen – verschwindet der Effekt beim Mid,
  ist es Bounce.
- Kill: kein Zugewinn über Markov-1 beim Mid. Nutzung allenfalls als Einstiegs-Timing für G09.

**G18 – Uhrzeit-Periodizität algorithmischer Flüsse**
- Merkmal: (signiertes) Volumen 0–5 s nach Minuten-/5-/15-min-Grenzen vs. übrige Sekunden; Fourier-Spitzen.
- Basislinie: gleichförmiges Profil innerhalb der Minute. Negativkontrolle: zufällige Versätze (z. B. Sekunde 17).
- Kill: keine periodische Spitze (FDR) → Ende; Spitze ohne Renditebezug → nur Ausführungstiming (Ein-/Ausstieg nicht
  in die Grenzsekunden legen).

**G19 – Isolierte vs. geclusterte Trades**
- Merkmal: Ereignis isoliert, wenn kein weiterer MNQ-Print ± 50 ms (Kreuzvariante mit NQ/ES nur, wenn deren Trades
  vorliegen); bedingte Imbalance je Typ über 1–5 min.
- Basislinie: Gesamt-OI. Negativkontrolle: zufällige Typzuweisung gleicher Anteile.
- Kill: kein Vorzeichenunterschied isoliert vs. geclustert OOS.

**G20 – Propagator-Residuum-Reversion**
- Merkmal: D_t = p_t − Σ_l G(l)·ε_{t−l}, G auf Entwicklungsdaten kalibriert (Zwei-Ereignis-Variante, falls G15
  Large-Tick-Verhalten zeigt).
- Horizont: nächste 100–1.000 Ereignisse.
- Basislinie: AR(1) der Preisänderungen. Negativkontrolle: G aus gemischten Vorzeichen.
- Kill: Vorwärtsrendite auf D_t nicht signifikant oder < Kosten. Vorsicht: Impactmodelle aus anonymen Trades sind
  strukturell verzerrt (Naviglio et al. 2025).

**G21 – Makro-Sprungfenster als Ausschluss**
- Behauptung (falsifizierbar): Sprunghäufigkeit 08:30–08:35 und 10:00–10:05 ET an Release-Tagen ≥ 5 × übrige Fenster in
  MNQ 2022–2024. Wenn ja: alle G-Tests mit und ohne diese Fenster berichten. Wenn nein: Filter entfällt.

**G22 – HFT-Antizipation über Kleinst-Aggressor-Bursts**
- Merkmal: ≥ 5 Ein-Lot-Aggressor-Prints gleicher Seite innerhalb ≤ 5 ms (nur wo ms-Auflösung vorliegt).
- Ziel: gleichgerichteter Fluss/Rendite in 1–10 s.
- Basislinie: signierte Gesamtanzahl. Negativkontrolle: gemischt.
- Kill: kein Zusatznutzen oder Wirkdauer < 1 s (für uns nicht nutzbar).

**G23 – Volumen-Uhr**
- Methodentest: G02, G04, G05 zusätzlich in Volumenzeit (Bars à 1/390 des 20-Tage-Durchschnittsvolumens).
- Kill: keine stabilere OOS-Kennzahl (IC-Streuung über Monate) → Kalenderzeit bleibt Standard.

**G24 – Orderflow-Entropie (= ALPHA L4-M24, wartete auf Ticks)**
- Merkmal: Shannon-Entropie der Vorzeichenfolge je Minute; Ziel: Größe (nicht Richtung) der nächsten 5-min-Bewegung.
- Basislinie: HAR-RV; Negativkontrolle: gemischt. Kill: kein OOS-Zusatznutzen. Ergebnis in L4-M24 eintragen.

**G25 – MNQ-spezifischer vs. NQ-Fluss**
- Voraussetzung: NQ-Trades für dieselbe Zeit (vermutlich über dieselbe ATAS-Schnittstelle abrufbar – zu prüfen).
- Merkmal: normierte MNQ-Imbalance minus NQ-Imbalance (Proxy für Klein-/Retail-Fluss). Hypothese: kein oder negativer
  Vorhersagewert.
- Kill: ohne NQ-Daten nicht testbar (DATEN FEHLEN).

---

## 5. Mechanismen, die Quotes/Orderbuch brauchen – historisch NICHT testbar

| Mechanismus | Benötigt | Quellen | ALPHA |
|---|---|---|---|
| L1-OFI (Queue-Größenänderungen an Bid/Ask) | L1-Quotes mit Größen | Cont/Kukanov/Stoikov 2014*; Li 2026 (ETH)*; Rodas 2026 (NQ, Null)* | L4-M27 |
| Multi-Level-/Deep-OFI | L2–L10-Buch | Xu et al. 2019*; Kolm et al. 2023* | L4-M28 |
| Queue Imbalance, Micro-Price | L1-Größen | Gould/Bonart 2016; Stoikov 2018 (in diesem Scan nicht gelesen) | L4-M30 |
| Queue-Depletion an der Spitze | L1-Größen | Rodas 2026* | – |
| Buchkrümmung, Tiefe an S/R-Niveaus | Buchtiefe | Kavajecz/Odders-White 2004*; L4-M95 | L4-M95 |
| Resilienz/Liquiditätsnachschub | Buchereignisse, Händlertypen | Fishe/Haynes/Onur 2021 (E-mini) | L4-M97 |
| Iceberg/Hidden-Liquidity-Erkennung | angezeigte Größe vs. Fills | Frey/Sandas 2008 (ALPHA-Metadaten) u. a. | L4-M36 |
| Spoofing/Layering | Order-Nachrichten | Chen 2022 (nur Metadaten) | – |
| Quote-Fragilität | Quote-Pfad | L4-M82 | L4-M82 |
| Maker-P&L / Markouts passiver Fills | Queue-Position, Quotes | Gatto 2026* | – |
| Latenzarbitrage-Rennen | Nachrichtendaten inkl. gescheiterter Orders | Aquilina/Budish/O'Neill 2022 | – |
| Exakter effektiver Spread, Implementation Shortfall vs. Mid | Quotes | (Roll 1984 nur als Proxy) | – |
| LOB-Deep-Learning (DeepLOB, TLOB, universelle Preisbildung) | LOB-Historie | Sirignano/Cont 2019; Berti 2026 | L4-M67 |
| Mikrostruktur-Moden | Order-by-Order | Elomari-Kessab et al. 2024 | – |
| Zustands-/queue-reaktive Hawkes-Modelle | Buchzustände | Morariu-Patrichi/Pakkanen 2021; Wu et al. 2019 (Metadaten) | – |
| Limit-Order-Imbalance | Buch | Li/Endo/Zuo 2009 | – |
| Buchreaktion auf Großtrades | Quotes, Tiefen | Cummings/Frino 2008 | – |
| Toxische Trades mit Buchzustand | Buchzustände, Mid-Markouts | Wang/Long 2026 | – |

\* = in ALPHA IV bereits bewertet.

**Braucht Teilnehmer-IDs (ebenfalls nicht testbar):** Order-Splitting/Metaorder-Statistik (Tóth 2015; Sato/Kanazawa 2023),
HFT-Identifikation und -Gewinne (Hirschey 2021; Baron et al. 2012/2018; Kirilenko et al. 2017), Händlertypen/Retail
(Kurov 2008*; Smales 2015; Baule 2024; Ryu 2012), Imbalance-Volatilität nach Investorgruppe (Wu et al. 2018).

**Braucht weitere Instrumente (nicht Quotes, aber zusätzliche Daten):** Kreuz-Co-Occurrence MNQ/NQ/ES (G19-Variante),
MNQ-vs-NQ-Divergenz (G25), Lead-Lag E-mini ↔ ETF/Kasse (L4-M56).

**Teilweise ersetzbar durch Trades:** aggressor-implizierter Bid/Ask (G15) ersetzt Quotes nur für Bounce-Korrektur und
grobe Spread-Messung, **nicht** für Queue-Größen.

---

## 6. Nächste Schritte (Vorschlag, nichts davon ausgeführt)

1. G01, G15, G14 als Pflicht-Vorstufen im Forschungsregister einfrieren und zuerst rechnen (keine Strategieaussage).
2. Primärspezifikationen G02–G08, G11 im Register einfrieren (eine Spezifikation je ID, Holm über alle).
3. G09 und G10 unabhängig davon rechnen (Ausführung bzw. Prop-Mathematik, kein neues Alpha nötig).
4. Manuelle Lektüre der als hoch markierten METADATA_ONLY-Klassiker (Ferguson/Mann 2001, Locke/Venkatesh 1997,
   Kuserk/Locke 1993, Hendershott/Menkveld 2014, Andersen/Bollerslev 1997) und von Acosta 2026 (NQ-Liquiditätsniveaus,
   Abstract leer).
5. Lücke CME-Research und Citation-Chaining ab Patzelt/Bouchaud 2018 und Andersen/Bondarenko 2013 nachholen
   (OpenAlex mit eigenem Schlüssel).

Werkzeuge des Scans: OpenAlex-, Crossref-, arXiv- und Semantic-Scholar-API (frei, ohne Schlüssel). Skripte und
Rohantworten lagen nur im temporären Arbeitsordner und sind nicht Teil des Repos.
