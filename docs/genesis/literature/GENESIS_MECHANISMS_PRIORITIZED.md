# GENESIS – Priorisierte Handelsmechanismen aus dem Literaturscan

Stand: 23.12.2026 · reine Dokumentation, **kein Strategieergebnis** · Grundlage: [GENESIS_LITERATURE_SCAN.md](GENESIS_LITERATURE_SCAN.md),
[genesis_papers.json](genesis_papers.json) (192 Einträge) · Abgleich mit dem Bestand: `docs/alpha4/WHAT_WE_ALREADY_TRIED.md`,
`docs/alpha4/ALPHA4_PHASE2_RESULTS.md`, `docs/alpha4/ALPHA4_REJECTED_STRATEGIES.md`, `docs/alpha4/ALPHA4_HYPOTHESIS_REGISTER.md`,
`docs/pulse24/PULSE24_REGISTER.md`, `docs/pulse24/PULSE24_RESULTS.md`, `A:\Projects\FOB-alpha4\research\alpha4\literature\mechanisms.json`.

**Grundregel:** Nichts in diesem Dokument ist gemessen. Es gibt hier keine Performance-Zahlen von uns. Angaben aus Papern sind
Angaben der Autoren und nicht nachgerechnet. „UMSETZBAR“ heißt: mit unseren Daten **prüfbar**, nicht: wirksam.

**Quellenverweise:** `#n` ist die Position des Eintrags im Array `genesis_papers.json` (0-basiert). Die Jahreszahl ist die aus der
JSON-Datei; sie kann vom Erscheinungsjahr der Zeitschriftenfassung abweichen (z. B. Chordia/Subrahmanyam #78: JSON 2002, im Scan
als 2004 zitiert). In Klammern steht die tatsächlich gelesene Tiefe (Volltext-Abschnitte / Abstract / nur Metadaten).

---

## 1. Datenlage, für die diese Liste gilt

| Datenbestand | Inhalt | Was fehlt |
|---|---|---|
| **MNQ-Einzeltrades (ATAS-API, Endloskontrakt)** | API-Reichweite bis **06.05.2019** belegt (03.05.2019 = 0 Trades). Je Trade: Zeitstempel, Preis, Größe, Aggressor-Seite (in den Stichproben 2019–2022 zu 100 % gesetzt). Zeitstempel bis ca. Mitte 2022 nur Millisekunden (94–100 % ohne Sub-ms-Anteil), danach feiner. | **Keine** historischen Bid/Ask-Quotes, **kein** Orderbuch/DOM, **kein** Market-by-Order, **keine** Queue-Positionen, **keine** Order- oder Teilnehmer-IDs, **keine** NQ-/ES-Trades. |
| **NQ-1-Minuten-Kerzen (Kaggle)** | 26.12.2022–11.12.2025, rückwärts additiv rolladjustiert, Label = Bar-Ende | Kein Aggressor, kein Volumen-at-Price; außerdem durch ALPHA4 (H4-O01, Gruppe N) und PULSE24 DEV schon auf 1m-Ebene genutzt |

Datenvorbehalte, die **jeden** Mechanismus betreffen:

1. **Download-Stand:** Die Reichweite ab 2019 ist belegt; 2019–2021 werden laut `docs/genesis/ASTRA_BERICHT_GENESIS_2026-12-23.md`
   erst nach erfolgreicher Kalenderprüfung geladen. Lokal vollständig ist die Historie also erst nach Abschluss des Downloads.
2. **Datendefekte:** 2020-12-24 enthält Stundenblöcke mit exakt 10.000 Trades und anschließender Lücke (reproduzierbarer Quelldefekt).
   Ob es weitere solche Tage gibt, ist offen. PARTIAL-, MISSING- und 10.000er-Tage (z. B. 2026-03-30 MISSING, 2026-04-02 PARTIAL)
   müssen aus allen Tests ausgeschlossen oder ausdrücklich behandelt werden. Nur eine Quelle (SINGLE_SOURCE).
3. **Zeitauflösungsbruch ~Mitte 2022:** Alles, was Gleichzeitigkeit oder Abstände unter 1 ms nutzt (Ausführungs-Cluster, Hawkes,
   Burst-Muster), muss **über alle Jahre einheitlich auf ms-Raster** definiert werden. Sonst entsteht ein künstlicher Regimebruch
   mitten in der Entwicklungsperiode 2021–06/2024.
4. **Nicht geprüft:** (a) ob der ATAS-Aggressor-Flag das CME-Feld (Aggressor-Seite) ist oder von ATAS abgeleitet wird;
   (b) ob die Zeitstempel Börsen- oder Empfangszeit sind; (c) ob ATAS Teilausführungen einer aggressiven Order zu einem Print
   zusammenfasst oder einzeln liefert (vgl. Silverman #13). Alle drei beeinflussen G07, G18, G19 und G11 direkt.
5. **Rollsprünge:** Der ATAS-Endloskontrakt rollt nicht exakt am CME-Rolltag (Beispiel Z5→H6 erst zur Sitzung 16.12.2025).
   Mehrtägige Merkmale (G08, G12) dürfen nicht über einen Rollsprung rechnen.

**Kosten** (maßgeblich ist immer `config/fees/*` bzw. das Kostenprofil des Laufs, nichts hart kodieren):
Kosten je Round Trip in Ticks `C_RT = 2·f / v_tick + s_ein + s_aus`, mit Gebühr je Seite `f`, Tickwert `v_tick` (MNQ: 0,25 Pkt
= 0,50 USD) und Slippage in Ticks je Market-Fill. Projektkonvention seit 21D/ALPHA: 0,50 USD je Seite + 1 Tick je Market-Fill
(Einstieg, Stop, Close-out; Limit-Ziel ohne Slippage) = 1,0 Pkt = **4 Ticks** bei Market-Ausstieg, 3 Ticks bei Limit-Ziel.
Stress: 2 Ticks je Fill. Ein Mechanismus, dessen typische Bewegung im Bereich weniger Ticks liegt, ist damit praktisch tot.

**Zeitaufteilung:** gilt die Forschungsaufteilung aus Direktive 04 (Register noch **nicht** eingefroren):
2019 Liquiditäts-/Robustheitstest · 2020 Krisen-Stresstest · **01.01.2021–30.06.2024 Entwicklung** (alle Schwellen, Quantile,
Modellparameter nur hier) · 01.07.–31.12.2024 Validierung (einmalig) · 2025 reservierter Finaltest, **reserviert, aber nicht unberührt**
(NQ-1m-Nutzung durch ALPHA4/PULSE24) · 2026 bis 11.12. nur Vergleich · ab 14.12.2026 Forward. Der Zeitvorschlag in Abschnitt 3 des
Literaturscans (Entwicklung ab 07/2022) ist dadurch überholt.

---

## 2. Methode der Priorisierung

### 2.1 Kriterien (je 0–3, Abstand 0–2)

| Kürzel | Kriterium | 3 bzw. 2 (hoch) | 0 (niedrig) |
|---|---|---|---|
| **D** | Umsetzbarkeit mit reinen Trades | Merkmal exakt aus Zeit/Preis/Größe/Aggressor | braucht Quotes/Buch/IDs |
| **Ö** | Ökonomische Plausibilität eines **handelbaren** Effekts | klare Gegenpartei/Liquiditätslogik, die eine Vorwärtsrendite erwarten lässt | Literatur erwartet Null |
| **R** | Robustheitsevidenz | Volltext, Futures/Index nahe am Markt, mehrere Märkte/Replikationen | ein Abstract, fremder Markt, alte Daten |
| **K** | Chance, Kosten (≈ 4 Ticks RT) zu überstehen | erwartete Bewegung ein Vielfaches der Kosten (Minuten bis Tag) | Sekunden-/Ein-Tick-Effekte |
| **A** | Abstand zu verworfenen ALPHA-/PULSE-Tests (0–2) | neu oder nur auf neuer Datenklasse (echte Ticks) | naher Verwandter schon verworfen |

Rang = Summe; bei Gleichstand zuerst **A**, dann **K**, dann **R**. Die Punkte sind eine begründete Einschätzung des Bearbeiters,
keine Messung.

### 2.2 Vorgehen

1. Alle 64 Einträge mit Status `IMPLEMENTABLE` (23) oder `MECHANISM_EXTRACTED` (41) sowie die ABSTRACT_READ-Einträge mit
   G-Zuordnung gesichtet und den Mechanismen G01–G25 des Scans zugeordnet.
2. Jeden Mechanismus gegen die Sperrliste (`WHAT_WE_ALREADY_TRIED.md`, 43 Richtungen, ALPHA-004 M01–M37, ALPHA-007 F01–F46,
   K1–K5), ALPHA4-Charge 1–3 (H4-Codes, HAR-Sizing H4-E03 verworfen 20.12.2026, OIP-P H4-O01 nicht bestätigt) und PULSE24 R1
   (S1–S6) abgeglichen.
3. Reine Vorstufen und Rahmen (Kostenhülle, Mid-Rekonstruktion, Negativkontrollen, Prop-Mathematik) sind **nicht** im Ranking,
   weil sie keine Handelsrichtung erzeugen. Sie sind Pflicht vor jedem Test (Abschnitt 3).
4. Für die Top 12 je Mechanismus: kausale Definition, Regelskizze, Scheiterngründe, Abgrenzung.

### 2.3 Gemeinsame Notation (für alle Formeln)

- Trades `i = 1…n` mit Zeit `t_i`, Preis `p_i`, Größe `q_i`, Aggressor `a_i ∈ {+1 Käufer, −1 Verkäufer}`; Tick `δ = 0,25`.
- **Aggressor-Ereignis** `k`: maximale Folge von Trades mit gleichem `t` (auf ms gerundet, s. Vorbehalt 3) und gleichem `a`.
  Seite `ε_k`, Volumen `Q_k = Σ q_i`, Preisbereich `[p_min,k, p_max,k]`, Endpreis `P_k` (letzter Trade des Ereignisses).
- **Aggressor-implizierter Mid** `m_i = (A_i + B_i)/2` mit `A_i` = letzter Preis eines Käufer-Trades, `B_i` = letzter Preis eines
  Verkäufer-Trades bis einschließlich `i`; nur gültig, wenn beide höchstens `X` ms alt sind und `A_i ≥ B_i` (X wird in G15 festgelegt),
  sonst Trade-Preis mit Bounce-Korrektur. Das ist **kein** echter Quote-Mid.
- **Normierung:** Schwellen `q_α(·; τ)` sind Quantile je Tageszeit-Bucket `τ` (30 min, ET), berechnet **nur** aus Entwicklungsdaten
  bzw. – bei rollierender Variante – aus den 20 Handelstagen **vor** dem aktuellen Tag. Signiertes Volumen wird durch das mittlere
  Volumen desselben Buckets der 20 Vortage geteilt.
- **Kausalität:** Ein Signal zum Zeitpunkt `t_s` darf nur Trades mit `t_i ≤ t_s` nutzen. Einstieg frühestens zum ersten Trade mit
  `t_i ≥ t_s + L` (Latenz `L`, z. B. 250 ms, im Register fest) zu dessen Preis ± Slippage.
- Vorwärtsrendite in Ticks für Richtung `s ∈ {+1, −1}`: `F(h) = s · (m(t_s + h) − m_ein) / δ`.

---

## 3. Pflicht-Vorstufen (nicht im Ranking)

| ID | Zweck | Quellen (JSON) | Status |
|---|---|---|---|
| **G01** Kosten-/Machbarkeitshülle | Je Haltedauer h ∈ {10 s … 15 min}: Verteilung `|Δm_h|`, Roll-Spread, Stop-Slippage, omnisziente Obergrenze nach `C_RT`. Horizonte mit unzureichender Hülle werden für alle Alpha-Tests gesperrt. | #7 Kearns et al. 2019 (Volltext), #102 Roll 1984, #11 Berti et al. 2026 (Volltext), #76 Greer 1992, #109 Szemerey 2026, #87 Aït-Sahalia et al. 2022, #115 Frino 2005 | UMSETZBAR |
| **G15** Tick-Regime + aggressor-implizierter Mid | Alter des Mids, Anteil 1-Tick-Phasen, η = Fortsetzungen/(2·Umkehrungen). Entscheidet, ob `m_i` nutzbar ist oder nur Trade-Preis + Bounce-Korrektur. | #0 Patzelt/Bouchaud 2018, #3 Taranto et al. 2016, #102 Roll 1984, #83 Bacry/Delattre/Hoffmann 2012, #13 Silverman 2026 | UMSETZBAR MIT EINSCHRÄNKUNG (Mid nur rekonstruiert) |
| **G14** Exaktes VPIN als Negativkontrolle | Erwartung laut Literatur: mit exakter Klassifikation kein Zusatznutzen. Weicht unsere Pipeline ab, wird die Pipeline geprüft. | #10 Andersen/Bondarenko 2013 (Volltext), #84 Abad 2015, #85 Bambade 2019, #89 Panayides 2014 | UMSETZBAR |
| **G10** Prop-Evaluation geschlossen + Null-Edge | Kontrolle des eigenen Monte-Carlo; prüft, ob Lucid-Regeln allein einen „Vertragsedge“ erzeugen. Kein Marktmechanismus. | #71 Fernández 2026, #65 Youngblood 2026, #106 Lutsak 2026 (alle Abstract) | UMSETZBAR (Regeln aus `docs/genesis/LUCID_RULES_2026-12-23.md`) |
| Daten-QA | Ausschluss PARTIAL/MISSING/10.000er-Tage, Rollfenster, einheitliches ms-Raster | – | Voraussetzung |

---

## 4. Ranking (Top 12)

| Rang | ID | Mechanismus | Typ | D | Ö | R | K | A | Σ | Status |
|---:|---|---|---|---|---|---|---|---|---|---|
| 1 | G02 | Absorption: extreme Aggressor-Imbalance ohne Preisfortschritt | Alpha | 3 | 3 | 2 | 2 | 2 | 12 | UMSETZBAR |
| 2 | G07 | Großer aggressiver Sweep: temporäre Impact-Komponente | Alpha | 2 | 3 | 2 | 2 | 2 | 11 | UMSETZBAR MIT EINSCHRÄNKUNG |
| 3 | G05 | Umkehr nach Extrem-Minuten, zerlegt nach Orderfluss | Alpha | 3 | 2 | 2 | 3 | 1 | 11 | UMSETZBAR |
| 4 | G08 | Tägliche Aggressor-Imbalance-Umkehr (inkrementell zur Renditeumkehr) | Alpha | 3 | 2 | 1 | 3 | 1 | 10 | UMSETZBAR |
| 5 | G11 | Hawkes-Endogenität → Überreaktion/Umkehr | Alpha | 2 | 2 | 1 | 2 | 2 | 9 | UMSETZBAR MIT EINSCHRÄNKUNG |
| 6 | G03 | Überraschung vs. vorhersagbarer Fluss (CVD-Falsifikation) | Alpha/Gate | 3 | 1 | 3 | 0 | 2 | 9 | UMSETZBAR |
| 7 | G09 | Limit-dann-Market-Ausführung | Ausführung | 2 | 2 | 2 | 2 | 1 | 9 | UMSETZBAR MIT EINSCHRÄNKUNG |
| 8 | G06 | Support/Resistance-Abpraller mit Gedächtnis | Alpha | 3 | 2 | 2 | 1 | 1 | 9 | UMSETZBAR |
| 9 | G04 | Verzögerte Imbalance mit Kontrolle der aktuellen | Alpha/Kontrolle | 3 | 1 | 1 | 1 | 2 | 8 | UMSETZBAR |
| 10 | G18 | Uhrzeit-Periodizität algorithmischer Flüsse | Ausführung/Alpha | 2 | 1 | 1 | 1 | 2 | 7 | UMSETZBAR MIT EINSCHRÄNKUNG |
| 11 | G20 | Propagator-Residuum-Reversion | Alpha | 2 | 2 | 2 | 0 | 1 | 7 | UMSETZBAR MIT EINSCHRÄNKUNG |
| 12 | G19 | Isolierte vs. geclusterte Trades (nur MNQ-Variante) | Alpha | 1 | 1 | 1 | 1 | 2 | 6 | UMSETZBAR MIT EINSCHRÄNKUNG |

Knapp dahinter (je Σ 6, nicht ausgearbeitet): G12 Kauf/Verkauf-Impact-Asymmetrie nach Regime (hängt an G07; A1 wegen ALPHA-001/P1),
G13 Trade-Zeit-Kyle-λ als No-Trade-Filter (A0: K2 seitengetrenntes Kyle-λ und HAR-Sizing H4-E03 verworfen), G16 Hawkes-Kauf/Verkauf-
Intensitätsdifferenz (Literatur erwartet Null bei unserer Latenz), G17 Tick-Sequenz-Muster (nur Ausführungs-Timing).

**Vorschlag zur Zuordnung zu PULSE GLOBAL** (die fünf Module sind in den gelesenen Dokumenten noch nicht definiert; reine Zuordnung,
keine Festlegung): PULSE ABSORB ↔ G02 · PULSE SWEEP ↔ G07 (Lehre aus PULSE24 S4) · PULSE FLOW ↔ G03/G04 als Vorbedingung ·
PULSE RETEST ↔ G06 · PULSE IMPULSE ↔ G05/G11 als **Gegenhypothese** (beide sagen Umkehr, nicht Fortsetzung voraus) · alle Module ↔ G09.

---

### Rang 1 – G02 Absorption: extreme Aggressor-Imbalance ohne Preisfortschritt

**Status: UMSETZBAR**

- **Wissenschaftliche Grundlage:** #0 Patzelt & Bouchaud 2018, *Universal scaling and nonlinearity of aggregate price impact in
  financial markets* (Volltext-Abschnitte; Kernbefund: bei extremer Vorzeichen-Imbalance sind Preise „gepinnt“, die Wahrscheinlichkeit
  einer Mid-Änderung fällt gegen null). #29 Kempf & Korn 1998, *Market depth and order size … DAX futures' trades* (Abstract;
  nichtlinearer Impact). #108 Acosta 2026, *Beyond Chronological Charts …* (Abstract; Behauptung, OHLCV verwechsle Absorption mit
  Ausbruchsfluss – vom Autor selbst belegt, nicht geprüft).
- **Ökonomische Erklärung:** Liquiditätsanbieter legen gegen einseitigen aggressiven Fluss passiv nach (bilaterale Anpassung). Wer
  aggressiv kauft und den Preis trotzdem nicht bewegt, trifft auf einen größeren passiven Verkäufer. Ist dieser informiert oder
  inventarstark, ist die Aggression „verbrannt“; die Aggressoren müssen ihre Positionen später gegen sich auflösen → Umkehr (H2a).
  Gegenhypothese: Die passive Seite ist erschöpft, danach folgt der Ausbruch (H2b).
- **Benötigte Daten:** Trades mit Aggressor-Seite und Preis; im Paper zusätzlich der Mid vor jedem Trade.
- **Unsere Datenverfügbarkeit:** Imbalance exakt vorhanden. **Fehlt:** echter Mid (nur aggressor-impliziert, G15), Buchtiefe – wir
  sehen also nicht, **wie viel** passive Liquidität noch steht und ob sie nachgelegt (Iceberg) oder nur ruht. Absorption ist bei uns
  nur über ihre Wirkung (Fluss ohne Preis) definiert, nicht über das Buch.
- **Mathematische Definition (kausal):**
  - Über die letzten `N` Aggressor-Ereignisse bis `k`: `E_N(k) = (1/N) Σ_{j=k−N+1..k} ε_j` (Primär: ungewichtet; volumengewichtete
    Variante `V_N = Σ ε_j Q_j / Σ Q_j` als registrierte Nebenvariante).
  - Preisfortschritt `R_N(k) = (m_k − m_{k−N}) / δ`.
  - Ereignis `A_k = 1{ |E_N(k)| ≥ q_0,975(|E_N|; τ) ∧ |R_N(k)| ≤ 1 }`, `N ∈ {50, 100, 200}` – **eine** Primärwahl im Register
    (Vorschlag N = 100), die anderen als gezählte Varianten.
  - Richtung H2a: `s_k = −sign(E_N(k))`. Zielgröße `F_k(h)` für h = nächste N Ereignisse bzw. 1/3/5 min.
  - Absorptionspreis `P*_k` = volumengewichteter Preis der dominanten Seite im Fenster; Absorption „gebrochen“, wenn
    `sign(E_N)·(m − P*_k) ≥ 2δ`.
- **Mögliche Handelsregel (Skizze):** Nach `A_k` Einstieg in Richtung `s_k` zum ersten Trade nach Latenz `L`. Stop: Absorption
  gebrochen (`P*_k` + 2 Ticks in Flussrichtung) bzw. fester Stop in Ticks, je nachdem was näher liegt. Ziel: fest (Mehrfaches von
  `C_RT`, z. B. ≥ 3·`C_RT`) oder Zeitausstieg nach 5 min. Eine Position, Sperrzeit nach Ausstieg. H2b getrennt: Einstieg in
  Flussrichtung erst beim Bruch von `P*_k`.
- **Warum es scheitern könnte:** (1) Patzelt/Bouchaud zeigen nur **Gleichzeitigkeit**, keine Vorhersage; auf EUREX 2011–2015, nicht
  CME. (2) MNQ ist Folgemarkt von NQ: Der MNQ-Preis kann „gepinnt“ sein, weil NQ ihn festhält, nicht wegen MNQ-Absorption – ohne
  NQ-Trades nicht unterscheidbar. (3) Bei kleinem relativem Tick (MNQ ~ 0,25 Pkt bei Preisen > 10.000) sind 100 Ereignisse ohne
  Preisänderung selten und konzentriert in ruhigen Phasen, in denen Folgebewegungen klein sind (Kostenproblem). (4) Iceberg wird
  später doch aufgezehrt → H2a und H2b heben sich auf. (5) MNQ-Aggression ist teils Retail-Fluss ohne Information.
- **Abgrenzung zu ALPHA/PULSE:** Absorptionsregeln wurden bisher **nur auf Minuten-Footprint mit erfundener Intra-Minuten-Reihenfolge**
  getestet und verworfen: Smart POI A „Absorption-Reversal“, Scalper S1 „Sweep+Absorption“ (Schwelle trat kaum auf), V2-S2
  „Absorption-Trap“, Confluence „Aggressoren ohne Fortschritt“, H14-H1 „Preisfortschritt je Delta“ (= Effort-vs-Result, laut
  Taxonomie dieselbe Familie wie ALPHA-004 M07). PULSE24 S3 war mangels Ticks **nicht testbar**. `WHAT_WE_ALREADY_TRIED.md` nennt die
  Absorptionskette auf echten Ticks ausdrücklich als legitimen Retest-Kandidaten (#42). G02 ist ereigniszeitbasiert, ohne POI-, 4RxV-
  oder Level-Bedingung. **Holm-Zählung:** gehört zur alten Absorptionsfamilie (Taxonomie-Regel), nicht als „neue“ Familie zählen.

---

### Rang 2 – G07 Großer aggressiver Sweep: temporäre Impact-Komponente

**Status: UMSETZBAR MIT EINSCHRÄNKUNG**

- **Wissenschaftliche Grundlage:** #51 Frino, Kruk & Lepone 2007, *Price behaviour surrounding block transactions in stock index
  futures markets: International evidence* (Abstract; 14 Index-Futures, Anfangseffekt teilweise temporär). #44 Kruk 2009, *Execution
  costs in money and futures markets* (Abstract; temporäre Liquiditätsprämie + permanenter Anteil). #29 Kempf & Korn 1998 (Abstract;
  nichtlinearer permanenter Impact). #97 Lesmond 2024, *Trade Size Based Order Imbalance and the Cross-Section of Stock Returns*
  (Abstract; Größenklassen-Signal kehrt nach Strukturbruch das Vorzeichen um – Warnung). #42 Çetin et al. 2026, *When large trades are
  not (automatically) news* (Abstract; Theorie: nur extreme Trades informativ). #13 Silverman 2026 (Abstract; Cluster-Bildung).
- **Ökonomische Erklärung:** Eine große Market-Order frisst mehrere Preisstufen. Der Teil des Impacts, der nur Liquiditätsprämie ist
  (Liquidität fehlt kurzfristig), wird beim Nachfüllen des Buchs zurückgegeben; der Informationsanteil bleibt. Wer nach dem Sweep
  gegen ihn handelt, verdient die Liquiditätsprämie – sofern sie größer als die Kosten ist.
- **Benötigte Daten:** Einzelne aggressive Orders (Order-ID oder Matching-Event), durchschrittene Preisstufen, Quotes vor/nach dem Trade.
- **Unsere Datenverfügbarkeit:** Preisstufen und Volumen je Print vorhanden. **Fehlt:** Order-ID/Matching-Event-Kennung → eine Order
  wird nur über „gleicher Zeitstempel + gleiche Seite“ rekonstruiert; bis Mitte 2022 nur ms (mehrere Orders in derselben ms
  verschmelzen); unbekannt, ob ATAS Teilfills bereits zusammenfasst. **Fehlt:** Buchtiefe nach dem Sweep (wie schnell nachgefüllt
  wird, Cummings/Frino #48 braucht Quotes) – genau die Größe, die die temporäre Komponente erklärt. Blocktrades der Paper sind
  außerbörslich, unsere Sweeps sind CLOB-Ereignisse.
- **Mathematische Definition (kausal):**
  - Sweep-Ereignis `k`: `Q_k ≥ q_0,999(Q; τ)` **oder** `L_k = (p_max,k − p_min,k)/δ ≥ 2`.
  - Referenz vor dem Sweep `m_0 = m` unmittelbar vor dem ersten Trade von `k`; Anfangsimpact `I_k = ε_k (P_k − m_0)/δ` (Ticks).
  - Rückgabeanteil nach h: `ρ_k(h) = 1 − ε_k (m(t_k + h) − m_0) / (δ I_k)`; temporäre Komponente in Ticks `T_k(h) = I_k − ε_k (m(t_k+h) − m_0)/δ`.
  - Primärgröße: `F_k(h) = −ε_k (m(t_k + h) − m_ein)/δ` für h ∈ [1 min, 5 min], Einstieg nach Latenz `L`.
- **Mögliche Handelsregel (Skizze):** Nach Ende des Sweeps (erster Trade der Gegenseite oder `L` verstrichen) Einstieg gegen `ε_k`.
  Ziel: Rückkehr um einen festen Anteil von `I_k` Richtung `m_0` (mindestens 3·`C_RT`), Stop: Sweep-Extrem + b Ticks, Zeitausstieg
  5 min. Nur Sweeps mit `I_k ≥ I_min` (aus G01 abgeleitet, damit das Ziel die Kosten tragen kann).
- **Warum es scheitern könnte:** (1) Der permanente Anteil dominiert in Index-Futures (Paper: Futures-Händler informiert). (2) Die
  temporäre Komponente wird in Millisekunden von HFT zurückgeholt, bevor wir nach Latenz `L` einsteigen. (3) Cluster-Rekonstruktion
  ohne Order-ID ist ungenau, vor allem 2021–Mitte 2022. (4) Lesmond #97: Größenklassen-Signale brechen strukturell. (5) Große Sweeps
  häufen sich an Makro-Zeitpunkten (Miao #93) mit Sprungrisiko.
- **Abgrenzung zu ALPHA/PULSE:** PULSE24 **S4 Liquidity Sweep** war ein **Level**-Sweep (Session-Extrem + 2 Ticks auf 1m-Bars,
  brutto negativ), PULSE24 **S5 Transient-Impact-Reversal** eine 1m-Kerze ≥ 3·ATR60 mit hohem RelVol außerhalb RTH (brutto negativ),
  ALPHA-004 M07 „Impact-Residuum-Fortsetzung“ auf 1m verworfen, `fehlausbruch-delta-v1` nur 1 Session. G07 ist auf **einzelnen
  aggressiven Ausführungen** definiert, nicht auf Preisniveaus oder Kerzen, und misst den Impact gegen den Vor-Sweep-Mid. S5 ist der
  nächste Verwandte; G07 muss S5-ähnliche Kerzenbedingungen in einer Kontrolle mitführen, damit kein Doppeltest entsteht.

---

### Rang 3 – G05 Umkehr nach Extrem-Minuten, zerlegt nach Orderfluss

**Status: UMSETZBAR**

- **Wissenschaftliche Grundlage:** #56 Rif & Utz 2021, *Short-term stock price reversals after extreme downward price movements*
  (Abstract; Nasdaq-100-Titel, Teilumkehr in der Folgeminute nach 1-aus-1000-Abwärtsminuten). #12 Mu, Zhou & Chen 2010, *Order flow
  dynamics around extreme price changes on an emerging stock market* (Volltext-Abschnitte; Teilumkehr bei permanentem Restimpact).
  #110 Subrahmanyam 2003, *On Distinguishing between Rationales for Short-Horizon Predictability of Stock Returns* (Abstract;
  Inventar-Umkehr hängt am Orderfluss, Überreaktions-Umkehr nicht).
- **Ökonomische Erklärung:** Zwei Ursachen einer Extremminute: (a) **Inventar** – großer einseitiger Fluss zwingt Liquiditätsanbieter
  ins Risiko, sie verlangen eine Prämie, die sich zurückbildet; (b) **Überreaktion** – Preis springt, ohne dass entsprechender
  signierter Fluss dahintersteht (dünnes Buch, Stop-Kaskade), und kehrt zurück. Subrahmanyam liefert die Unterscheidung über den Fluss –
  genau die Information, die frühere Tests nicht hatten.
- **Benötigte Daten:** 1-min-Renditen (bounce-bereinigt), signiertes Volumen je Minute.
- **Unsere Datenverfügbarkeit:** vollständig aus Trades. **Fehlt:** echter Mid zur Bounce-Bereinigung (aggressor-Mid als Ersatz,
  G15); Makrokalender für Event-Minuten (Kalender liegt als Vorschlag vor, nicht als geprüfte Release-Zeiten). Die NQ-1m-Kaggle-Reihe
  kann nur den Preisteil liefern, nicht die Zerlegung.
- **Mathematische Definition (kausal):**
  - `r_t = (m_t − m_{t−1})/δ` mit `m_t` = aggressor-Mid am Minutenende; signierter Fluss `S_t = Σ_{i∈t} a_i q_i`, normiert `z_t`.
  - Ereignis: `|r_t| ≥ q_0,999(|r|; τ)`.
  - Klasse **Überreaktion** (Primär): `sign(z_t) ≠ sign(r_t)` oder `|z_t| < q_0,5(|z|; τ)`; Klasse **Inventar**: `sign(z_t) = sign(r_t)`
    und `|z_t| ≥ q_0,9(|z|; τ)`. Mittlere Fälle werden nicht gehandelt.
  - Zielgröße `F(h) = −sign(r_t)·(m_{t+h} − m_ein)/δ`, h ∈ {1, 3, 5} min. Hypothese: `E[F | Überreaktion] > E[F | Inventar]` und
    `E[F | Überreaktion] > C_RT`.
- **Mögliche Handelsregel (Skizze):** Am Ende einer Überreaktions-Extremminute (plus Latenz) Einstieg gegen die Bewegung; Ziel =
  fester Anteil der Minutenbewegung (z. B. 30–50 %, im Register fest), Stop hinter dem Minutenextrem, Zeitausstieg 5 min.
  Makro-Minuten (G21-Filter) getrennt berichten.
- **Warum es scheitern könnte:** (1) Zwei nahe Verwandte sind verworfen (s. u.). (2) Rif/Utz: Aktien, nur abwärts, Kosten und
  Bounce-Anteil unklar. (3) Extremminuten sind häufig News-Sprünge mit Fortsetzung (H4-C02 fand eher Fortsetzung nach
  Aufwärtseröffnung). (4) q0,999 je Tageszeit ergibt wenige Ereignisse je Jahr; das Entwicklungsfenster muss ausreichen (vor dem Test
  zählen). (5) Effekt nur am Trade-Preis, nicht am Mid = Bounce-Artefakt.
- **Abgrenzung zu ALPHA/PULSE:** **H4-C03** „Erholung nach Abwärtsstoß“ (RTH, 5-min-z, nur Long, verworfen p ≥ 0,50),
  **PULSE24 S5** (1m-Kerze ≥ 3·ATR60 **und RelVol ≥ 3**, nur Nacht, brutto negativ), L4-M14 Post-Jump-Reversal (offen). Neu ist
  ausschließlich die **Zerlegung nach signiertem Fluss**: S5 verlangte hohes Gesamtvolumen (also eher die Inventar-Klasse), G05 handelt
  primär die Gegenklasse. Ohne diese Zerlegung wäre G05 ein Doppeltest und ist dann nicht durchzuführen. Ergebnis in L4-M14 eintragen.

---

### Rang 4 – G08 Tägliche Aggressor-Imbalance-Umkehr

**Status: UMSETZBAR**

- **Wissenschaftliche Grundlage:** #105 Chordia, Subrahmanyam & Roll 2001, *Order imbalance, liquidity, and market returns* (Abstract;
  Umkehr nach Tagen mit stark negativer Imbalance und großem Verlust). #31 Ning & Tse 2009, *Order Imbalance in the FTSE Index Futures
  Market* (Abstract; Tages-Imbalance persistent, Verkaufsüberhang preiswirksam). #23 Hanke & Weigerding 2015, *Order flow imbalance
  effects on the German stock market* (Abstract).
- **Ökonomische Erklärung:** Ein Tag mit massivem aggressivem Verkauf **und** großem Verlust zeigt erzwungenen Liquiditätsbedarf
  (Liquidationen, Hedging). Liquiditätsanbieter übernehmen Inventar über Nacht und verlangen eine Prämie, die am Folgetag zurückfließt.
  Die Imbalance trennt erzwungene Bewegung von informationsgetriebener.
- **Benötigte Daten:** Tagessumme des signierten Volumens, Tagesrenditen.
- **Unsere Datenverfügbarkeit:** vollständig aus Trades, ab 2019 (nach Download). **Fehlt:** nichts Strukturelles; aber Rollsprünge
  des Endloskontrakts müssen herausgerechnet werden (Rendite nur innerhalb eines Kontrakts), PARTIAL-Tage verfälschen die Tagesimbalance.
- **Mathematische Definition (kausal):**
  - RTH-Sitzung `d` (09:30–16:00 ET): `OI_d = Σ a_i q_i / Σ q_i`; `r_d = (P_close,d − P_open,d)/P_open,d`.
  - Schwellen aus **vergangenen** Tagen (expandierend ab Entwicklungsbeginn): Ereignis Long, wenn `OI_d ≤ q_0,1(OI)` und
    `r_d ≤ q_0,1(r)`; Short spiegelbildlich.
  - Test des **Zusatznutzens**: `r_{d+1} = α + β r_d + γ OI_d + u`; Hypothese `γ < 0`, Basislinie ist das Modell ohne `OI_d`.
- **Mögliche Handelsregel (Skizze):** Einstieg zur RTH-Eröffnung `d+1` in Gegenrichtung des Ereignistags, Ausstieg zum RTH-Schluss;
  Katastrophen-Stop (z. B. Vielfaches der Tages-ATR), keine weitere Logik. Kosten fallen bei Tageshorizont kaum ins Gewicht.
- **Warum es scheitern könnte:** (1) Kleine Stichprobe: Im Entwicklungsfenster 2021–06/2024 (geschätzt rund 880 RTH-Tage, aus dem
  Kalender, nicht gezählt) liefert ein Dezilrand nur Größenordnung 80–90 Ereignisse, davon viele in Clustern. (2) NYSE 1988–1998 –
  Post-Publikations-Verfall wahrscheinlich. (3) Ganz eng verwandte reine Renditeumkehr ist mehrfach verworfen. (4) Overnight-Gaps
  dominieren das Ergebnis der Folgesitzung.
- **Abgrenzung zu ALPHA/PULSE:** L4-M06 Overnight-Reversal (verworfen), **H4-D05** Umkehr nach großer Sitzungsbewegung (verworfen),
  **H4-N02** Spät-Session-Umkehr (verworfen), H4-D04a/b Gap Fade/Follow (verworfen), L4-M15 temporäre Liquiditätsungleichgewichte
  (offen). G08 ist **nur** als inkrementeller Test der Imbalance gegen genau diese Renditebasis zulässig; die reine Renditeumkehr wird
  nicht erneut geprüft. Ergebnis in L4-M15 eintragen.

---

### Rang 5 – G11 Hawkes-Endogenität → Überreaktion/Umkehr

**Status: UMSETZBAR MIT EINSCHRÄNKUNG**

- **Wissenschaftliche Grundlage:** #21 Wu, Tong & Liu 2026, *Endogenous trading and price overreaction* (Abstract; CSI-300-Futures:
  hohe Endogenität sagt stärkere Umkehr voraus). #25 Wehrli, Wheatley & Sornette 2021, *Scale-, time- and asset-dependence of Hawkes
  process estimates on high frequency price changes* (Abstract; E-mini; konstante Baseline verzerrt). #52 Filimonov & Sornette 2012,
  *Quantifying reflexivity in financial markets* (Abstract). #33 Filimonov & Sornette 2015, *Apparent criticality and calibration
  issues in the Hawkes self-excited point process model* (Abstract; Verzerrung nach oben). #53 Hardiman et al. 2013, *Critical
  reflexivity in financial markets* (Abstract). #95 Da Fonseca & Zaatour 2013, *Hawkes Process: Fast Calibration* (Abstract;
  Momentenmethode).
- **Ökonomische Erklärung:** Wird Handel überwiegend durch vorherigen Handel ausgelöst (Algorithmen reagieren auf Algorithmen, Stops
  lösen Stops aus), statt durch neue Information, bewegt sich der Preis ohne fundamentale Basis und läuft anschließend zurück.
- **Benötigte Daten:** präzise Ereigniszeitpunkte, ausreichend Ereignisse je Fenster.
- **Unsere Datenverfügbarkeit:** Ereigniszeiten vorhanden. **Einschränkungen:** bis Mitte 2022 nur ms → viele Gleichzeitigkeiten;
  Hawkes-Likelihood verlangt verschiedene Zeitpunkte → Schätzung auf Aggressor-Ereignissen (nicht auf Einzeltrades) und auf einheitlichem
  ms-Raster über alle Jahre; künstliches Zufalls-Jittern wäre erfunden und ist nicht erlaubt. Rechenaufwand: MLE je Fenster, nur
  tageweise mit Ressourcenlimit (Resource Guard).
- **Mathematische Definition (kausal):**
  - Intensität im Fenster `w` (30 min): `λ(t) = μ(t) + Σ_{t_j < t} α β e^{−β (t − t_j)}`, `μ(t)` stückweise konstant je 5 min
    (Wehrli); Verzweigungsrate `n̂_w = α̂`.
  - Fensterrendite `r_w = (m_end − m_start)/δ`.
  - Signal am Fensterende: `n̂_w ≥ q_0,8(n̂; τ)` **und** `|r_w| ≥ q_0,8(|r_w|; τ)` → Richtung `−sign(r_w)`.
  - Zielgröße `F` über das nächste 15- bzw. 30-min-Fenster (eine Primärwahl).
  - Pflicht-Kontrolle: Regression der Vorwärtsrendite auf `r_w`, Trade-Anzahl, RV **und** `n̂_w·r_w`; nur der Interaktionsterm zählt.
- **Mögliche Handelsregel (Skizze):** Einstieg gegen `r_w` am Fensterende (+ Latenz), Stop = Fensterextrem + b Ticks, Zeitausstieg
  am Ende des Folgefensters, Ziel optional Rückkehr zur Fenstermitte.
- **Warum es scheitern könnte:** (1) Nur ein Abstract, China-Markt. (2) Verzweigungsraten sind stark schätzverzerrt (#33) – das Signal
  kann ein Artefakt der Baseline-Wahl sein. (3) Die reine Umkehr ohne Endogenität ist verworfen (H4-C03, S5); wenn `n̂` nur Trade-Anzahl
  oder RV abbildet, bleibt nichts übrig. (4) ms-Raster vor 2022 vs. feiner danach erzeugt einen Bruch, wenn nicht vereinheitlicht.
- **Abgrenzung zu ALPHA/PULSE:** L4-M32 „Hawkes-Selbsterregung“ wartete auf Ticks (WAITING_FOR_TICKS), nie gerechnet. H4-N03
  „Vola-Überraschung → Fortsetzung“ (nicht bestanden, n = 70) ist die Gegenrichtung auf 1m-Daten ohne Endogenitätsmaß. Die Basislinie
  „reine Umkehr“ ist bereits verworfen – G11 zählt nur, wenn der Endogenitätsterm zusätzlich trägt.

---

### Rang 6 – G03 Überraschung vs. vorhersagbarer Fluss (CVD-Falsifikation)

**Status: UMSETZBAR**

- **Wissenschaftliche Grundlage:** #77 Lillo & Farmer 2004, *The Long Memory of the Efficient Market* (Abstract). #3 Taranto, Bormetti
  & Bouchaud 2016, *Linear models for the impact of order flow on prices I* (Volltext-Abschnitte). #50 Sato & Kanazawa 2025, *Why
  financial prices exhibit Brownian motion despite predictable order flow* (Abstract). #17 Jaisson 2015, *Market impact as anticipation
  of the order flow imbalance* (Abstract). #9 Lillo 2021, *Order flow and price formation* (Volltext, Review). #4 Tóth et al. 2015,
  *Why is equity order flow so persistent?* (Volltext; Ursache Order-Splitting).
- **Ökonomische Erklärung:** Trade-Vorzeichen sind über lange Zeit vorhersagbar (zerlegte Großorders). Liquiditätsanbieter
  antizipieren diesen Teil; deshalb bewegt nur die **Überraschung** den Preis. Folge: Delta/CVD-Momentum aus dem vorhersagbaren Teil
  sollte keine Vorwärtsrendite haben. Als Handelsmechanismus ist G03 schwach (Ö1, K0); sein Wert ist die **Falsifikation** jeder
  Delta-Fortsetzungsregel, bevor PULSE FLOW darauf baut.
- **Benötigte Daten:** Vorzeichenfolge der Market-Orders, Preis.
- **Unsere Datenverfügbarkeit:** vollständig. **Fehlt:** Order-IDs (der Splitting-Mechanismus selbst ist nicht beobachtbar, nur seine
  Folge); echter Mid (G15).
- **Mathematische Definition (kausal):**
  - Vorzeichenprognose `ε̂_k = 2·P(ε_k = +1 | ε_{k−1}, …, ε_{k−1000}) − 1` (logistisches AR, Koeffizienten nur auf Entwicklungsdaten).
  - Je Minute `t`: vorhersagbarer Fluss `Φ̂_t = Σ_{k∈t} ε̂_k Q_k`, Überraschung `U_t = Σ_{k∈t} (ε_k − ε̂_k) Q_k`, beide normiert.
  - Test: `r_{t→t+h} = β_1 Φ̂_t + β_2 U_t + β_3 r_t + u`, h ∈ {30 s, 1 min, 5 min}.
  - Kill für „CVD-Momentum“: `β_1` OOS nicht Holm-signifikant **oder** < 0,25 Tick je Standardabweichung.
- **Mögliche Handelsregel (Skizze):** Nur falls `β_2` eine Vorwärtswirkung zeigt (Literatur: nur kontemporär): Richtung `sign(U_t)`
  ab Minutenende, Zeitausstieg 1–5 min. Erwartung: nach Kosten nicht handelbar.
- **Warum es scheitern könnte:** Als Alpha mit hoher Wahrscheinlichkeit Null (Literaturbefund). Als Falsifikation kann es nur an
  schlechter Vorzeichenprognose scheitern (dann ist die Zerlegung unscharf) – deshalb Prognosegüte (z. B. Log-Loss gegen Konstante)
  vor dem Renditetest berichten.
- **Abgrenzung zu ALPHA/PULSE:** ALPHA-007 (46 Indikatoren, OF-ICs 0,01–0,02, nach Holm 0, Minuten-Footprint), Proof „DeltaFlow“ auf
  generierten Ticks (Artefakt), OFV „+Delta“, Confluence „CVD-Divergenz“, PP1 „Delta-Flip“ – alle ohne Trennung von vorhersagbarem und
  überraschendem Fluss und ohne echte Tick-Reihenfolge. G03 ist der erste Test mit dieser Trennung.

---

### Rang 7 – G09 Limit-dann-Market-Ausführung

**Status: UMSETZBAR MIT EINSCHRÄNKUNG**

- **Wissenschaftliche Grundlage:** #64 Raudys 2015, *Optimal Execution Tactics in Futures Markets* (Abstract; Tick-Simulation auf
  US/EU-Futures, „Limit dann Market“ minimiert Slippage). #114 Brown, Koch & Powers 2009, *Slippage and the choice of market or limit
  orders in futures trading* (Abstract). #111 Wang, Wang & Zhou 2026, *Market Design, Return Predictability, and Execution at High
  Frequency* (Abstract; Nutzen von Kurzfristprognosen nur für Ausführungs-Timing). Gegenevidenz: #101 Silber 1984 (Gewinne der Scalper
  stammen aus Liquiditätsbereitstellung) und Gatto 2026 (in ALPHA IV bewertet; Maker-Halbspread durch adverse Drift aufgezehrt).
- **Ökonomische Erklärung:** Ein passiver Einstieg spart Spread und Slippage. Kommt kein Fill, sichert die Market-Order nach `w`
  Sekunden den Einstieg, sodass – anders als bei reinem Limit – keine Gewinner verpasst werden. Gegenkraft: adverse Selektion, der
  passive Fill kommt bevorzugt, wenn der Preis gegen uns läuft.
- **Benötigte Daten:** Queue-Position, Buch an der Limit-Stufe, Quotes zum Signalzeitpunkt.
- **Unsere Datenverfügbarkeit:** **Fehlt:** Queue-Position und Buch – ein Limit-Fill ist **nicht** exakt simulierbar. Möglich ist nur
  die konservative Untergrenze „Fill erst, wenn ein Trade **jenseits** des Limits gedruckt wird“ (Trade-through). Damit sind die
  Ersparnisse unterschätzt und die adverse Selektion eher überschätzt – der Test ist einseitig konservativ, aber kein exakter Nachweis.
- **Mathematische Definition (kausal):**
  - Signal Kauf zum Zeitpunkt `t_s`: Limit `ℓ = p` des letzten Trades bis `t_s`.
  - Fill-Zeit `τ_f = min{ t_i ∈ (t_s, t_s + w] : p_i < ℓ }`; gefüllt zu `ℓ` ohne Slippage.
  - Sonst Market zum ersten Trade nach `t_s + w` mit Preis `p + s_slip·δ`.
  - Ersparnis je Signal `Δ = (P_market,sofort − P_G09)/δ`; adverse Selektion: `PnL | gefüllt` vs. `PnL | nicht gefüllt` bei gleichem
    Signal. `w ∈ {2, 5, 10} s` – eine Primärwahl.
- **Mögliche Handelsregel (Skizze):** Für jedes freigegebene Signal (bestehende Strategien als Träger, z. B. P0, PULSE R5 Guard 125,
  oder später G02/G07) Einstieg per G09 statt sofortiger Market-Order; Ausstiege unverändert.
- **Warum es scheitern könnte:** (1) Eigener Befund LIM: Limit an der Triggerlinie kostete im Mittel je Signal und verpasste vor allem
  Gewinner. G09 verpasst zwar keine Signale, zahlt aber bei Nicht-Fill nach `w` Sekunden oft einen schlechteren Preis. (2) Bei
  Ausbruchssignalen läuft der Preis sofort weg → kaum Fills. (3) Ohne Queue-Daten bleibt das Ergebnis eine Schranke.
- **Abgrenzung zu ALPHA/PULSE:** **LIM** (Limit an Triggerlinie statt Market, ohne Market-Rückfall; verworfen „kein zweiter Versuch“),
  V1-Ableger „limit-entry“ (verworfen), ALPHA-004 M35 „Passiv vs. aggressiv“ (BLOCK, Queue fehlt), L4-M99 (Kandidat). G09 unterscheidet
  sich durch den Market-Rückfall und das konservative Trade-through-Fill-Modell auf echten Ticks. Die LIM-Ablehnung gilt für
  reines Limit; für G09 ist sie die stärkste Gegenevidenz, kein Doppeltest.

---

### Rang 8 – G06 Support/Resistance-Abpraller mit Gedächtnis

**Status: UMSETZBAR**

- **Wissenschaftliche Grundlage:** #5 Garzarelli, Cristelli et al. 2014, *Memory effects in stock price dynamics: evidences of
  technical trading* (Volltext-Abschnitte; Abprallwahrscheinlichkeit steigt mit der Zahl früherer Abpraller, nur auf 45–90-s-Skalen).
  #68 Osler 2000, *Support for Resistance: Technical Analysis and Intraday Exchange Rates* (Abstract). Chung & Bellotti 2021 ist in
  ALPHA IV schon bewertet (nicht in der JSON).
- **Ökonomische Erklärung:** Selbsterfüllende Erwartung: Viele kurzfristige Teilnehmer setzen Limit-Orders an zuletzt bestätigten
  Umkehrpunkten; die Liquidität an diesen Niveaus wächst mit jeder Bestätigung.
- **Benötigte Daten:** Tick-Preisreihe (im Paper Trade-Preise), Liquidität an Niveaus wäre hilfreich.
- **Unsere Datenverfügbarkeit:** Preisreihe vollständig. **Fehlt:** Buchtiefe an den Niveaus (die eigentliche Ursache ist damit
  unbeobachtbar, vgl. Kavajecz/Odders-White in Abschnitt 5); echter Mid (G15).
- **Mathematische Definition (kausal):**
  - Mid in 1-s-Schritten `m_s`. Lokales Maximum bei `u`, bestätigt zur Zeit `u + τ/2`: `m_u = max{m_v : v ∈ [u − τ/2, u + τ/2]}`,
    τ ∈ {45, 60, 90} s (Primärwahl im Register). Niveau `L = m_u`, Zone `L ± δ`.
  - Bei späterer Berührung der Zone: **Abprall**, wenn sich der Preis um ≥ 2δ zurück entfernt, bevor er ≥ 2δ jenseits von `L` schließt;
    sonst **Durchbruch**. `b_prev(L)` = Zahl der bisherigen Abpraller am Niveau.
  - Hypothese: `P(Abprall | b_prev = b)` steigt in `b` und liegt über derselben Größe auf zeitlich gemischten Renditen (Garzarelli-Kontrolle).
- **Mögliche Handelsregel (Skizze):** Bei Berührung eines Niveaus mit `b_prev ≥ 1` passiver Einstieg gegen die Bewegung (Fill-Modell
  wie G09), Stop 2 Ticks jenseits, Ziel fest. Ziel muss ≥ 3·`C_RT` sein – bei Effekten auf 45–90-s-Skala ist das der Engpass.
- **Warum es scheitern könnte:** (1) **Kosten:** Der Effekt lebt auf Skalen, deren typische Bewegung im Bereich weniger Ticks liegt;
  bei ≈ 4 Ticks Round-Trip ist eine positive Netto-Erwartung unwahrscheinlich. (2) Aktien 2002, keine PnL im Paper. (3) Abpralldefinition
  parameterabhängig → Mehrfachtest-Gefahr. (4) Level-Familien wurden extrem oft getestet.
- **Abgrenzung zu ALPHA/PULSE:** ALPHA-004 M01/M02 Rundzahlen (verworfen), M25 LVN-Revisit (verworfen), H4-E04 VA-Rand → POC
  (verworfen), POI-Momentum (1.628 Konfigurationen, verworfen), V1 NY-POC (REF ohne belegten Edge), PULSE24 S4 Session-Extreme.
  G06 nutzt **mikrostrukturelle Kurzfrist-Extrema mit Gedächtniszähler**, keine Profil- oder Session-Niveaus. Holm-Zählung in der alten
  Level-Familie.

---

### Rang 9 – G04 Verzögerte Imbalance mit Kontrolle der aktuellen

**Status: UMSETZBAR**

- **Wissenschaftliche Grundlage:** #78 Chordia & Subrahmanyam 2002 (JSON-Jahr), *Price Formation with Autocorrelated Order Flow*
  (Abstract). #100 Chordia, Roll & Subrahmanyam 2001 (JSON-Jahr), *Evidence on the Speed of Convergence to Market Efficiency*
  (Abstract; NYSE 1996, Abhängigkeit 5–30 min). #67 Volkenand & Filler 2018 (Abstract; Agrarfutures).
- **Ökonomische Erklärung:** Persistente Imbalance (zerlegte Orders) erzeugt Preisdruck, bis Gegenhändler ihn nach einigen Minuten
  abbauen. Heute wohl in Sekunden – deshalb dient G04 vor allem als **Nullkontrolle** für G02 und G03.
- **Benötigte Daten:** signiertes Volumen je Intervall, Renditen.
- **Unsere Datenverfügbarkeit:** vollständig. **Fehlt:** nichts Strukturelles (echter Mid nur rekonstruiert).
- **Mathematische Definition (kausal):** `OI_t = Σ_{i∈t} a_i q_i / Σ_{i∈t} q_i` (1- und 5-min-Intervalle, normiert je Tageszeit).
  Prognose: `r_{t+1→t+h} = a + b OI_t + c r_t + u`; Zerlegung: `r_t = a + b_0 OI_t + b_1 OI_{t−1} + u` (Literatur: `b_1` kehrt nach
  Kontrolle von `OI_t` das Vorzeichen um). h ∈ {1, 5, 15, 30} min.
- **Mögliche Handelsregel (Skizze):** Richtung `sign(OI_t)` ab Intervallende, Haltedauer 5 min, Zeitausstieg. Erwartung: Null.
- **Warum es scheitern könnte:** 1996er-Befund vor HFT; die Abhängigkeit ist heute vermutlich kürzer als unsere Latenz. Stärkste
  erwartete Nullhypothese der Liste.
- **Abgrenzung zu ALPHA/PULSE:** ALPHA-007 OF-Indikatoren (Minuten-Footprint), H4-N05 Halbstunden-Persistenz (Renditen, nicht Fluss),
  ALPHA-004 M10 Same-Slot-Periodizität (Renditen). Keiner prüfte verzögerte **echte** Aggressor-Imbalance mit Kontrolle der aktuellen.

---

### Rang 10 – G18 Uhrzeit-Periodizität algorithmischer Flüsse

**Status: UMSETZBAR MIT EINSCHRÄNKUNG**

- **Wissenschaftliche Grundlage:** #63 Wu, Zhang & Dai 2022, *Spectral Volume Models: Universal High-Frequency Periodicities in
  Intraday Trading Activities* (Abstract; Fourier-Spitzen im Intraday-Volumen durch Algorithmen mit festen Takten).
- **Ökonomische Erklärung:** Ausführungsalgorithmen (TWAP/VWAP, Rebalancing) feuern an Minuten-, 5- und 15-min-Grenzen. Dieser Fluss
  ist uninformiert und vorhersehbar: Liquidität und kurzfristiger Preisdruck sind an diesen Sekunden systematisch anders. Primärnutzen
  ist Ausführungstiming (nicht in die Grenzsekunden hinein handeln), sekundär ein kurzfristiges Richtungssignal.
- **Benötigte Daten:** Trades mit synchronisierter Börsenzeit, Sekundenauflösung genügt.
- **Unsere Datenverfügbarkeit:** Zeitstempel vorhanden. **Nicht geprüft:** ob ATAS Börsen- oder Empfangszeit liefert und wie genau sie
  gegen die CME-Uhr liegt (gemessen ist nur ≈ 1 ms Abweichung zwischen zwei eigenen Quellen). Ein konstanter Versatz von Sekunden würde
  die Spitzen verschieben, aber nicht auslöschen; ein schwankender Versatz würde sie verwischen.
- **Mathematische Definition (kausal):** Volumen je Sekunde `v_s`; Anteil `φ(σ) = E[v_s | s mod 60 = σ] / E[v_s]` für σ = 0…59;
  Periodogramm von `v_s` mit Spitzen bei 60/300/900 s, FDR-Kontrolle über Frequenzen. Richtungsteil: signiertes Volumen der Sekunden
  0–5 nach einer Grenze `S_0..5` → Rendite der folgenden 1–5 min.
- **Mögliche Handelsregel (Skizze):** (a) Ausführung: Ein-/Ausstiege nicht in die ersten 5 s nach 5-/15-min-Grenzen legen, falls dort
  die Slippage (Trade-Preis-Streuung) messbar höher ist. (b) Alpha nur, wenn `S_0..5` eine Vorwärtsrendite > `C_RT` zeigt.
- **Warum es scheitern könnte:** Aktienbefund; der Renditeteil im Abstract ist unspezifisch; im Index-Future könnten die Spitzen klein
  sein; Zeitstempelquelle ungeprüft.
- **Abgrenzung zu ALPHA/PULSE:** L4-M119 (Periodische Algo-Aktivität) war „nicht testbar ohne Ticks“. ALPHA-004 **M10** Same-Slot-
  Periodizität (Halbstunden-**Renditen**, Gegenrichtung) und H4-N05 (verworfen) betreffen Renditen je Zeitschlitz, nicht
  Volumen-Bursts innerhalb der Minute.

---

### Rang 11 – G20 Propagator-Residuum-Reversion

**Status: UMSETZBAR MIT EINSCHRÄNKUNG**

- **Wissenschaftliche Grundlage:** #3 Taranto, Bormetti & Bouchaud 2016, *Linear models for the impact of order flow on prices I.
  Propagators: Transient vs. History Dependent Impact* (Volltext-Abschnitte). #27 Vodret et al. 2022, *Do fundamentals shape the price
  response?* (Abstract). #19 Naviglio et al. 2025, *Why is the estimation of metaorder impact with public market data so challenging?*
  (Abstract; Warnung). #83 Bacry, Delattre & Hoffmann 2012 (Abstract; mikroskopische Mean-Reversion).
- **Ökonomische Erklärung:** Ein Propagator beschreibt, wie viel Preisbewegung der vergangene Fluss „rechtfertigt“. Liegt der Preis
  deutlich jenseits dessen, ist der Überschuss nicht durch Fluss gedeckt (Rauschen, dünnes Buch) und sollte zurücklaufen.
- **Benötigte Daten:** Vorzeichenfolge, Mid, idealerweise Metaorder-Zuordnung.
- **Unsere Datenverfügbarkeit:** Vorzeichen und Preis vorhanden. **Fehlt:** Metaorder-/Teilnehmer-IDs (Naviglio: Schätzung aus anonymen
  Daten strukturell verzerrt), echter Mid; Kalibrierung auf Aggressor-Ereignissen statt Einzeltrades.
- **Mathematische Definition (kausal):**
  - Transient-Impact-Modell: `m_k = m_0 + Σ_{j<k} G(k − j) ε_j + Rauschen`, `G` aus Antwortfunktion und Vorzeichen-Autokorrelation
    der Entwicklungsdaten geschätzt (Zwei-Ereignis-Variante, falls G15 Large-Tick-Verhalten zeigt).
  - Flussgedeckte Änderung über `W` Ereignisse: `Δm̂_k = Σ_{j<k} [G(k − j) − G(k − W − j)] ε_j` (mit `G(l) = 0` für `l ≤ 0`).
  - Residuum `D_k = (m_k − m_{k−W}) − Δm̂_k`, standardisiert `z_k = D_k / σ̂_D(τ)`.
  - Hypothese: `E[m_{k+H} − m_k | z_k] = −κ z_k`, `κ > 0`; H ∈ {100, 1.000} Ereignisse.
- **Mögliche Handelsregel (Skizze):** `|z_k| ≥ z*` (Quantil im Register) → Einstieg gegen `D_k`, Ziel Rückkehr zu `m_{k−W} + Δm̂_k`,
  Stop bei `|z|` ≥ 2·`z*`, Zeitausstieg nach H Ereignissen.
- **Warum es scheitern könnte:** (1) Residuen auf Ereignisskala liegen im Bereich weniger Ticks → K0. (2) Modellfehler wird als Signal
  gelesen (Naviglio). (3) Bounce-Rauschen im rekonstruierten Mid erzeugt scheinbare Reversion.
- **Abgrenzung zu ALPHA/PULSE:** ALPHA-004 **M07** „Impact-Residuum-Fortsetzung“ auf 1m verworfen, Ergebnis in **Gegenrichtung**
  (t −2,01). Das ist **kein** Beleg für G20: Die Umkehrrichtung erst nach Sicht dieses Ergebnisses zu wählen wäre nachträglich; G20
  muss auf echten Ticks neu vorregistriert und in der M07-Familie gezählt werden. L4-M31 (Impact-Residuum × Profil) WAITING_FOR_TICKS.

---

### Rang 12 – G19 Isolierte vs. geclusterte Trades (nur MNQ-Variante)

**Status: UMSETZBAR MIT EINSCHRÄNKUNG**

- **Wissenschaftliche Grundlage:** #30 Lu, Reinert & Cucuringu 2024, *Trade co-occurrence, trade flow decomposition and conditional
  order imbalance in equity markets* (Abstract). #13 Silverman 2026 (Abstract; gleichzeitige Gegenfüllungen).
- **Ökonomische Erklärung:** Isolierte Trades stammen eher von einzelnen, langsamen Teilnehmern; zeitlich geclusterte Trades von
  Algorithmen, die auf dieselben Auslöser reagieren. Die beiden Flusstypen haben unterschiedlichen Informationsgehalt, die Gesamt-Imbalance
  vermischt sie.
- **Benötigte Daten:** Trades mit ms-Zeitstempeln über **mehrere** Instrumente (Kreuz-Co-Occurrence ist der Kern des Papers).
- **Unsere Datenverfügbarkeit:** nur MNQ. **Fehlt:** NQ-/ES-Trades → die Kreuzvariante ist **NICHT UMSETZBAR**; nur die MNQ-interne
  Variante ist prüfbar, und sie ist eine Reduktion des Paper-Konzepts. ms-Raster vor 2022 macht die Fenster grob.
- **Mathematische Definition (kausal):** Trade `i` isoliert, wenn kein anderer MNQ-Trade in `[t_i − 50 ms, t_i + 50 ms]` – **kausal
  nur rückblickend nutzbar**, deshalb Klassifikation erst 50 ms nach dem Trade (Signalzeit = `t_i + 50 ms`). Je Intervall t:
  `OI_t^iso`, `OI_t^clu`. Test: `r_{t→t+h} = b_1 OI_t^iso + b_2 OI_t^clu + c r_t + u`, h ∈ {1, 5} min; Hypothese `b_1 ≠ b_2`.
- **Mögliche Handelsregel (Skizze):** Nur wenn ein Typ eine stabile Vorwärtswirkung zeigt: Richtung dieses Typs am Intervallende,
  Zeitausstieg 5 min.
- **Warum es scheitern könnte:** Reduzierte Variante ohne Kreuzinstrumente kann den Effekt des Papers nicht abbilden; im Index-Future
  sind fast alle Trades „geclustert“ (Aktivität sehr hoch) → Klasse „isoliert“ dünn und auf ruhige Phasen beschränkt.
- **Abgrenzung zu ALPHA/PULSE:** Nie getestet (neu). Keine Überschneidung mit verworfenen Familien außer der allgemeinen OF-Indikatorsuche
  ALPHA-007.

---

## 5. Mit unseren Daten NICHT umsetzbare Mechanismen (Status: NICHT UMSETZBAR)

| Mechanismus | Grund (fehlende Daten) | Quellen |
|---|---|---|
| L1-Order-Flow-Imbalance (Cont/Kukanov/Stoikov) | braucht L1-Quotes mit Größen | ALPHA-bewertet; Rodas 2026 (NQ, Null) |
| Multi-Level-/Deep-OFI | braucht L2–L10-Buch | ALPHA-bewertet (L4-M28) |
| Queue Imbalance / Micro-Price | braucht Bid/Ask-Größen | Gould/Bonart, Stoikov (nicht gelesen); L4-M30 |
| Queue-Depletion an der Spitze | braucht L1-Größen | Rodas 2026 (ALPHA) |
| Buchkrümmung / Tiefe an S/R-Niveaus | braucht Buchtiefe (ALPHA-004 M27 dto.) | L4-M95 |
| Resilienz / Liquiditätsnachschub nach Schocks | braucht Buchereignisse und Händlertypen | #113 Fishe et al. 2021 |
| Buchreaktion auf Großtrades | braucht Quotes und Tiefen | #48 Cummings & Frino 2008 |
| Iceberg-/Hidden-Liquidity-Erkennung | braucht angezeigte Größe vs. Fills; mit Trades nur indirekt über G02 | L4-M36, ALPHA-004 M26 |
| Spoofing/Layering | braucht Order-Nachrichten inkl. Storno | Chen 2022 (nur Metadaten) |
| Quote-Fragilität | braucht Quote-Pfad | L4-M82 |
| Maker-P&L / Markouts passiver Fills | braucht Queue-Position und Quotes | Gatto 2026 (ALPHA); #40 Wang & Long 2026 |
| Latenzarbitrage-Rennen | braucht Nachrichtendaten inkl. gescheiterter Orders | #62 Aquilina et al. 2021 |
| Exakter effektiver Spread / Implementation Shortfall gegen Mid | braucht Quotes (Roll-Schätzer nur Proxy, G01) | #102 Roll 1984 |
| LOB-Deep-Learning (DeepLOB, TLOB, universelle Preisbildung) | braucht LOB-Historie | #91 Sirignano & Cont 2019; #11 Berti 2026 |
| Mikrostruktur-Moden | braucht Order-by-Order inkl. Limit/Cancel | #45 Elomari-Kessab et al. 2024 |
| Zustands-/queue-reaktive Hawkes-Modelle | braucht Buchzustände | Morariu-Patrichi/Pakkanen 2021 (nicht in JSON) |
| Limit-Order-Imbalance | braucht Buch | #59 Li et al. 2009 |
| Toxische Trades mit Buchzustand | braucht Buchzustände und Mid-Markouts | #40 Wang & Long 2026 |
| Impact kleiner Orders | braucht Buchereignisse | #75 Danyliv 2022 |
| Tick-/Lot-Größe und Liquidität über Spreads | braucht Spreads | #86 Nordén & Qu 2025 |
| Order-Splitting / Metaorder-Statistik | braucht Konto-/Order-IDs | #4 Tóth et al. 2015; #24 Sato & Kanazawa 2023 |
| HFT-Identifikation und -Gewinne | braucht Konto-/Firmen-IDs (Burst-Proxy G22 nur indirekt, Wirkdauer vermutlich < Latenz) | #20 Hirschey 2021; #104 Baron et al. 2012; #88 Baron et al. 2018; #6 Kirilenko et al. 2017 |
| Händlertypen / Retail-Fluss | braucht Investorkategorien bzw. Retail-Kennzeichnung | #81 Baule 2024; #70 Ryu 2012; #72 Smales 2015 (COT) |
| Imbalance-Volatilität nach Investorgruppe | braucht Kontotyp-Daten | #54 Wu & Huang 2018 |
| MNQ- vs. NQ-Fluss (Retail-Divergenz, G25) | braucht NQ-Trades derselben Zeit (über ATAS evtl. abrufbar, **nicht geprüft**) | #81 Baule 2024 |
| Kreuz-Co-Occurrence MNQ/NQ/ES (G19-Vollvariante) | braucht Trades weiterer Instrumente | #30 Lu et al. 2024 |
| Lead-Lag Future ↔ ETF/Kasse | braucht ETF-/Kassadaten (ALPHA-004 M33 BLOCK) | L4-M56 |
| Options-Orderimbalance / Dealer-Gamma | braucht Optionsdaten (ALPHA-004 M20 BLOCK) | ALPHA IV Phase 2 §7 |

Nicht ausgeschlossen, aber bewusst **keine** Signale: BVC-VPIN (umsetzbar, aber laut #10 Klassifikationsartefakt → nur Negativkontrolle
G14); Orderflow-Entropie G24 und Volumen-Uhr G23 (umsetzbar, Methoden-/Filtertests, kein Richtungsmechanismus).

---

## 6. Was nicht geprüft werden konnte

- Ob ATAS den Aggressor-Flag von der CME übernimmt oder selbst ableitet; ob Zeitstempel Börsen- oder Empfangszeit sind; ob Teilfills
  zusammengefasst werden. Betrifft vor allem G07, G11, G18, G19.
- Ob weitere Tage den 10.000er-Defekt haben (Prüfung laut GENESIS-Bericht offen).
- Ob NQ-Trades über dieselbe ATAS-Schnittstelle abrufbar wären (G19-Vollvariante, G25).
- Die Ereigniszahlen je Mechanismus im Entwicklungsfenster sind **nicht** gezählt (keine Marktdaten gelesen); die Zahl für G08 ist eine
  Kalenderschätzung.
- Die fünf PULSE-GLOBAL-Module sind in den gelesenen Dokumenten noch nicht definiert; die Zuordnung in Abschnitt 4 ist ein Vorschlag.
- Die Kriterienpunkte (D/Ö/R/K/A) sind Einschätzungen, keine Messungen. 15 der 23 IMPLEMENTABLE-Einträge der JSON beruhen nur auf dem
  Abstract.
