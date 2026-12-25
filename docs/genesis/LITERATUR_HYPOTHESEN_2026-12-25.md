# Literatur → vorregistrierbare Hypothesen: Intraday-Effekte in Index-Futures (NQ/MNQ, ES/MES)

**Stand:** 25.12.2026
**Zweck:** belegte Effekte aus *fremden* Quellen statt weiterem Data-Mining auf DEV.
**Ablage:** docs/genesis (aus dem Recherche-Scratchpad übernommen); keine Marktdaten, keine Käufe oder Logins.

**Methode:**
- Vier parallele Web-Recherchen:
  - Mikrostruktur;
  - Cross-Asset und Flüsse;
  - Tageszeit und Ereignisse;
  - Breakout, Momentum und Preisniveaus.
- Danach habe ich die Zahlen, die über die Rangfolge entscheiden, selbst im Volltext geprüft: Christensen/Oomen/Renò, Gómez-Cram/Grotteria, Acosta et al., Narain/Sangani, Kurth et al. und Harvey et al.
- Abgleich mit dem Projektstand:
  - `MECHANISMUS_INVENTAR.md` (187 Mechanismen);
  - allen `STUDY*_PROTOKOLL/ERGEBNIS*.md`;
  - `STUDY12_LITERATUR.md` und `STUDY13_LITERATUR.md`;
  - `ARBEITSBERICHT_2026-12-25.md` und dem Forschungsregister;
  - Hindsight (Bank FuturesOrderflowBot).

**Legende der Belegstärke:**

| Kürzel | Bedeutung |
|---|---|
| **[V]** | im Volltext oder Abstract geprüft (von mir oder einem der Recherche-Subagenten) |
| **[S]** | nur Suchtreffer-Ausschnitt oder Sekundärquelle |
| **[U]** | nicht verifiziert |
| **(Rechnung)** | eigene Überschlagsrechnung |

**Kostenrahmen, gilt für alle Hypothesen:**
- **Projekt-Kostenhülle S1:** C_RT = **3,56 Ticks** je Rundreise mit zwei Marktorders.
  - Das sind 2 × 1 Tick Slippage plus 2 × 0,39 USD Gebühren (= 1,56 Ticks), zusammen ≈ 0,89 NQ-Punkte.
  - G26-konservativ: 2,76 Ticks. Die Vorgabe des Nutzers („deutlich über ~2 Ticks“) ist damit eher optimistisch.
  - Mit realistischeren Gebühren von 0,75–1,10 USD je Seite (Hindsight-Notiz vom 25.12.2026) steigt C_RT auf ≈ 5,0–6,4 Ticks.
- **In Basispunkten:** ≈ 1,1 bp bei NQ 8.000 (2019), ≈ 0,45 bp bei 20.000, ≈ 0,36 bp bei 25.000.
  - Literatur-Effekte in bp werden mit steigendem Index in Ticks größer; die Kosten bleiben in Ticks gleich.
  - Deshalb immer netto in Ticks bzw. USD je MNQ berichten und nach Jahr aufschlüsseln.
- **100 ms Latenz** zählt nur bei Horizonten unter wenigen Sekunden.
  - Alle Kandidaten unten haben Horizonte von 5 Minuten bis zu einigen Tagen.
  - Bei schnellen Märkten (Bursts, Datenveröffentlichungen) ist **S2 = 2 Ticks je Seite** als Pflicht-Gate vorzusehen.

---

## 0. Kurzfazit

1. **Fast alles ist schon geprüft.**
   - Fast jede gut belegte Intraday-Idee, die mit Trades und Aggressor testbar ist, wurde im Projekt bereits getestet oder verworfen.
   - Dazu gehören:
     - Orderflow-Scalping, Absorption, Bubbles, HVN;
     - ORB (Opening-Range-Breakout) und Rauschband;
     - Intraday-Momentum, Overnight-Drift;
     - runde Zahlen, Kalender- und Schlussfluss-Effekte.
   - Neue Kandidaten kommen fast nur noch aus drei Richtungen:
     - **(a)** seltene, große Ereignisse mit genauer Literatur-Spezifikation;
     - **(b)** Kalenderflüsse mit Konditionierung;
     - **(c)** ES als zweiter Markt.
2. **Stärkster neuer Kandidat: K1 Drift-Burst-Fade nach Abwärts-Bursts** (Christensen/Oomen/Renò 2022).
   - ES 2010–2017, 253 Ereignisse: nach dem Burst +8,0 bp in 55 Minuten; bei hohem Volumen +13,3 bp; bei großen Stürzen +16,9 bp [V].
   - Das Paper diente schon als Begründung für S6 H11 und S12 X03. Beide nutzten aber Ersatzstatistiken: einen 60-min-Trend-t-Wert bzw. 30-s-Sprünge mit 5 min Haltedauer, jeweils auf beiden Seiten.
   - K1 ist also der **dritte Anlauf auf denselben Mechanismus**, diesmal paper-exakt. Das dämpft den Prior.
3. **K2 Pre-Release-Drift** (Kurov et al., JFQA 2019) bleibt der Ereignis-Kandidat mit den meisten Ereignissen (~76 pro Jahr). Hauptrisiko: kein Beleg nach 2014.
4. **Neuer Negativbefund dieser Recherche:** Das FOMC-Momentum von der Statement-Reaktion zur Pressekonferenz (Gómez-Cram/Grotteria 2022) hat sich **nach der Veröffentlichung umgedreht**.
   - Narain/Sangani 2026: Seit COVID laufen die Märkte während der Pressekonferenz gegen die Statement-Reaktion [V].
   - Acosta et al. 2026: Die Korrelation der Zinsüberraschungen fiel von +0,44 (2015–19) auf −0,27 (2022–24) [V].
5. **Rauschband (C02): keine blinde Prüfung mehr möglich.**
   - Externe Replikationen nach der Veröffentlichung:
     - SPY schwach (Sharpe 0,39 von 05/2024 bis 03/2026) [S];
     - NQ stark positiv 2024–2026, aber nur selbst berichtet [S].
   - Damit ist ein C02-Retest auf VAL/FINAL **nicht mehr blind**. Die Familie bleibt laut C02X-Protokoll geschlossen.
6. **Teststärke ist der Engpass.**
   - Keine Ereignis-Hypothese lässt sich allein auf VAL+FINAL (≈ 1,5 Jahre) signifikant bestätigen (Abschnitt 5).
   - Sinnvoll ist eine von zwei Varianten (Details und dritte Option in Abschnitt 5):
     - eine gepoolte Einmal-Auswertung der unveränderten Literaturregel (braucht die Freigabe des Nutzers);
     - ein sequenzieller Forward-Test.
7. **Mikrostruktur-Signale sind für uns nicht erreichbar.** Trade-Sign, OFI, Großprints und Lead-Lag ES→NQ wirken laut Literatur unter 1 Sekunde oder unter 1 Tick (Abschnitt 4).

---

## 1. Was die bisherigen Studien schon geprüft haben (Kurzfassung)

### 1.1 Daten und Protokoll

- **Daten:** 2,11 Mrd. MNQ-Einzeltrades vom 06.05.2019 bis 11.12.2026 mit Aggressor; 1.917 vollständige Tage.
  - Keine Bid/Ask-Kurse, kein DOM, kein MBO.
  - ES lädt gerade (DEV-Fenster zuerst).
- **Register:**

| Block | Zeitraum | Nutzung |
|---|---|---|
| DEV | 2021-01 – 2024-06 | Entwicklung, Optimierung |
| VAL | 2. Halbjahr 2024 | einmal je Modul |
| FINAL | 2025 | einmal am Ende |
| Y2019 / Y2020 | 2019, 2020 | Robustheit/Stress; für die Trend-Familie durch C02X verbraucht, laut Hindsight insgesamt viermal benutzt |
| CMP | 2026 | nur Vergleich |
| FWD | ab 14.12.2026 | Forward |

- **Gate der GENESIS-Studien:**
  - Trades, PF, netto S1 und S2;
  - Zufallsrichtung, Zeit-Placebo, Beta-Überschuss, Symmetrie;
  - Block-Bootstrap, Holm, Deflated Sharpe (DSR);
  - Jahres-Kill.

### 1.2 Vor GENESIS (ALPHA I–IV, ALPHA-004/007/008, PULSE, V2)

Verworfen wurden unter anderem:
- **Tagesbasis QQQ 1999–2021:** Turn-of-Month, Vor-Feiertag, Wochentag, Opex, FOMC-Tag, Gap-Fade und Gap-Fortsetzung, Overnight-Reversal, Zeitreihen-Momentum, Narrow-Range-Ausbruch, Intraday-Short-Bias.
- **NQ 1m:** London-Open-Vorzeichen, Short-only Opening-Reversal, Erholung nach Abwärtsstoß, Overnight-Drift (H4-N01), Same-Slot-Periodizität (H4-N05), 3-h-Umkehr, HMM-Regime, Cross-Asset ZN/DXY, Zeit-Exits, HAR-Sizing.
- **ALPHA-004:**
  - Runde-Zahlen-Kaskade und TP-Umkehr;
  - Europa-Open-Drift;
  - VPIN;
  - Rauschband auf dem halben Tag;
  - ORB;
  - Liquidity-Void;
  - IV-Band.
- **ALPHA-007:** 46 technische Indikatoren, 0 nach Holm.
- **ALPHA-008:** 10.003 LHS-Versuche, Reality Check p 0,079.
- **Strategy V2 / ALPHA I–III:** ~18.530 Konfigurationen auf MNQ 1m 2026 (verbraucht).

### 1.3 GENESIS-Studien auf Tickdaten (vorregistriert, eingefroren; alle durchgefallen)

| Studie | Inhalt | Kernergebnis |
|---|---|---|
| PULSE P1 | RETEST/ABSORB/IMPULSE/SWEEP/FLOW, 19 Varianten | alle netto negativ (PF 0,77–0,86) |
| ORACLE | Druck-Flips (Astra) | kein Zusatznutzen, leicht negativ |
| S2 | G05 Umkehr nach Extrem-Minuten, G08 tägliche Imbalance-Umkehr | ≈ 3 Ticks brutto Rückbewegung, zu klein; G08 falsches Vorzeichen |
| S3 | Hawkes-Endogenität, Propagator-Residuum | negativ |
| S4 | S/R-Gedächtnis mit Limit-Einstieg | PF 0,45; Adverse Selection |
| S5 | Vola-Überraschung N03, Fluss der ersten Stunde OF1/OFN | N03 knapp (166 Trades), kein Bestehen |
| S6 | 11 Hypothesen: CGW-Umkehr/-Fortsetzung, signierte Semivarianz, 08:30-/10:00-Reaktion → Umkehr (H05 PF 1,11), Fehlausbruch, Großorder-Imbalance, Intensität, **Drift-Burst H11 (60-min-Trend-t-Wert, beide Seiten) PF 0,70** | Umkehr-Hypothesen durchweg negativ: MNQ setzt sich auf 30–60 min eher fort |
| S7 | Trend-/Fortsetzungsfamilie K01–K09 | K02 VWAP-Pullback PF 1,18, kein Bestehen |
| S8 | Tokio-/London-Fluss; **Schlussfluss 15:50–16:00 → Umkehr nach Kassaschluss (S03 PF 0,71)**; Kalender unterpowert | negativ |
| S9 | Market/Volume Profile Q01–Q05 | negativ |
| S10 | ML-Kombination (Logit, 23 Merkmale) | OOS −3,1k |
| S11 | FOMC-Zyklus C01; **Rauschband C02 (Zarattini, voller Tag + Gap): DEV PF 1,40, +13,6k**; trendkonformer Fehlausbruch C03 | C02 scheitert nur am (nicht kausalen) Zeit-Placebo |
| C02X | C02 auf Y2019/Y2020 | 2019 PF 0,74, 2020 PF 1,26 → **Familie geschlossen** |
| S12 | Scalping tickgenau: 08:30-/10:00-Sprung, **X03 Sprung ohne Nachricht → Umkehr (30 s, 5 min Halten, ≈ 2 Ticks brutto)**, Stop-Läufe, Großprint, Kaskaden | keiner besteht; X03 trägt Information, ist aber zu klein |
| S13 | Literatur-Scout 2022–2026 | kein Batch; Kandidaten A1 (LETF größenkonditioniert) und A2 (Mittagsmomentum) |
| S14–S20 | Orderflow im Kontext: Absorption, Bubbles, Levels, HVN, Zonen-Kombinationen, POI → Absorption → Aggression, Limit am POI, Durchbruch | alle OOS negativ bzw. zufällig |
| S22/22B/23 | NY-ORB-Familie (Volumenprofil, Filter; korrekter Retest + Trailing) | durchgefallen |
| S24 | Gao et al., letzte halbe Stunde | Literatursignal 2021–24 jedes Jahr negativ (PF 0,75), 2020 positiv |
| S25 | strenger Retest → Heavy Absorption → Aggression (4RxV + 1m + 5m) | OOS 74 Trades, −212 USD, PF 0,88 |
| S21 | NQ/ES-Divergenz-Rückkehr + SMT (Mesfin 2026) | eingefroren, startet nach dem ES-Download |

### 1.4 Strukturelle Befunde, die jede neue Hypothese berücksichtigen muss

- **Kleine Rückbewegungen nach Extrembewegungen** sind real, aber nur ≈ 2–3 Ticks brutto (S2 G05, S12 X03). Das liegt unter den Kosten.
- **Umkehr-Regeln auf 30–60 min verlieren** (S6): MNQ setzt sich dort eher fort.
- **Ausstiege:** Limit-Einstiege sind adversely selected (S4, S18). Trailing schneidet die wenigen großen Trendtage ab (S23, Trailing-Check).
- **Muster der Überanpassung:** Im Training liegt der PF bei 1,4–2,0, im Test fällt er auf ~1,0 zurück. Das betrifft alle Regelsuchen mit Hunderten bis ~18.500 Varianten (z. B. S14: 432; S21: 1.008 je Fold; Strategy V2/ALPHA: ~18.530).
- **Konsequenz laut Hindsight:**
  - künftig höchstens 5 theoriefixe Varianten plus Poweranalyse;
  - ein echter Veröffentlichungskalender für Ereignistests;
  - sweep-bewusste Stops.

### 1.5 Bereits vorgemerkte Kandidaten (Hindsight)

| Kürzel | Kandidat |
|---|---|
| **H-A** | Pre-Release-Drift (→ K2) |
| **H-B** | X03-Retest mit 60 min Haltedauer (→ präzisiert als K1) |
| **H-D** | LETF-Schlussfluss an Großtagen (→ K3) |
| **H-F** | MNQ/ES isolierte vs. gleichzeitige Imbalance (→ K9) |
| **H4** | 10:00-Umkehr mit echtem Kalender (→ schwach belegt, Abschnitt 4) |
| – | Dealer-Gamma-Regime (Daten kostenpflichtig) |
| – | X03 auf NQ statt MNQ (Gebühren je Tick) |

---

## 2. Kandidaten-Hypothesen

### Allgemeine Konventionen (gelten für jede Regel, damit sie vorregistrierbar ist)

- **Zeit:** ET (America/New_York) über `zoneinfo`.
- **Preis P(t):** letzter Trade mit Zeitstempel ≤ t. Wir haben keine Quotes; die Abweichung zur Literatur, die Mid-Quotes nutzt, wird dokumentiert.
- **Ausführung:** Marktorder. Fill = erster Trade ≥ Entscheidungszeit + 100 ms, ± Slippage.
  - S1 = 1 Tick ist primär; S2 und S3 sind Sensitivitäten.
  - K1 und K2 müssen S2 bestehen.
- **Gebühren und Kontraktwerte:** nur aus `config/`. Für MES eine eigene Gebührendatei anlegen, nichts hart codieren.
- **Kontrakt und Roll:** Projekt-Rollregel. Der Vortagesschluss stammt aus demselben Kontrakt; Rolltage werden markiert und getrennt berichtet.
- **Varianten:** höchstens eine Primär- und eine Sekundärvariante je Hypothese, dazu höchstens ein Kontrast. Alles wird vor dem Lauf eingefroren.
- **Standard-Kontrollen:**
  - Zufallsrichtung (20 Seeds);
  - kausales Zeit-Placebo (a″): gleiche Seite, zufälliger späterer Einstieg, fester Ausstieg;
  - Beta-Überschuss (immer long zur selben Uhrzeit und Dauer);
  - Symmetrie, wo die Regel zweiseitig ist;
  - Block-Bootstrap; Holm über den Batch; DSR mit fortgeschriebenem N.
- **Kalender:** Wo Ereignisse nötig sind, wird der öffentliche Kalender vor dem Lauf mit Hash eingefroren (K1-Ausschluss, K2, K5, K6).

---

### K1 – Drift-Burst-Fade nach Abwärts-Bursts (Christensen/Oomen/Renò)

**Mechanismus:**
- Kurze, lokal explosive Drifts entstehen, wenn die Nachfrage nach sofortiger Ausführung das Liquiditätsangebot überrennt („kleine Flash-Crashes“).
- Danach kehrt die Liquidität zurück, und der Preis läuft teilweise zurück.
- Die Umkehr ist **asymmetrisch**: stärker nach Abwärts-Bursts mit hohem Volumen (Immediacy-Nachfrage im Ausverkauf, Inventarrisiko der Liquiditätsgeber).

**Quellen:**
- Christensen, Oomen, Renò (2022), „The drift burst hypothesis“, *J. Econometrics* 227(2):461–497. Arbeitsversion: https://arxiv.org/abs/2601.08974, Volltext https://arxiv.org/html/2601.08974v2 [V].
- **Stützend:**
  - Boyarchenko/Larsen/Whelan: Abverkäufe werden robust umgekehrt, Rallyes kaum [V].
  - Xiao/Yin/Zhao 2020 (*J. Financial Research*): Sprünge ohne Nachricht kehren um, Nachrichtensprünge setzen sich fort (aus `STUDY12_LITERATUR.md`).
  - Frino et al. 2008 (*JFM*): große Verkäufe haben eher temporären Impact [S].

**Effektgröße und Status [V, Volltext Abschnitt 5.4 / Table 5 / Table 7]:**
- **Stichprobe:** ES Januar 2010 – Dezember 2017.
  - Schwelle |T| > 4,0, höchstens ein Ereignis pro Tag.
  - Drift-Bandbreite 5 min; Volatilitäts-Bandbreite 25 min (Parzen- bzw. linksseitiger Exponentialkern); Auswertung alle 5 s.
- **Abwärts-Bursts (n = 253):**

| Teilmenge | 5 min davor | 55 min danach |
|---|---|---|
| alle | −37,39 bp | **+8,01 bp** |
| größer als der Durchschnitt | −70,34 bp | **+16,94 bp** |
| Volumen über dem Durchschnitt | −55,25 bp | **+13,29 bp** |
| kleiner als der Durchschnitt | −23,23 bp | +4,17 bp |
| Volumen unter dem Durchschnitt | −26,83 bp | +4,89 bp |

  - Regression: b = −0,51 (t = −5,34).
- **Aufwärts-Bursts (n = 208):** +36,41 bp → −5,44 bp; b = −0,16 (t = −1,78, schwach).
- **Gepoolt über 6 CME-Futures (6E, CL, ES, GC, ZC, ZN):**
  - ≈ 72 % (71,3–71,8 %) der Bursts kehren innerhalb von 5 min um; ES allein 67,2 % / 70,8 % (Schwelle 4,0 / 4,5).
  - Steigung −0,21 (t = −46,6).
- **Grenzen:** keine Kosten, keine Handelsstrategie, nur In-Sample (2010–2017).
  - Unsere Daten 2019–2026 sind relativ zum Paper out-of-sample.
  - Die Ereigniszahl steigt laut Paper um 5–10 % pro Jahr (t = 2,5).
- **Streuung (Rechnung):** Aus der Regression (b = −0,51, t = −5,34, n = 253) folgt eine Reststreuung der 55-min-Rendite von ≈ 30–60 bp. Daraus ergibt sich für den Mittelwert +8 bp grob t ≈ 2–3 im Paper.

**Kosten und Latenz:**
- Bei NQ 20.000 entsprechen +8 bp ≈ 16 Punkten ≈ 64 MNQ-Ticks (Rechnung). Die Kosten liegen bei 3,56 Ticks (S1) bis ≈ 6 Ticks im schnellen Markt.
- Der Horizont von 55 min macht die Latenz irrelevant.
- **Machbar, wenn der Effekt übertragbar ist.**

**Regel (vorregistrierbar):**
- **H1a – Replikation auf ES (Papiermarkt):** Statistik und Rendite auf ES, Ausführung simuliert in MES.
- **H1b – Übertragung, primär für den Handel:** Statistik und Ausführung auf MNQ. Holm über H1a/H1b.
- **Statistik T_t:**
  - Definition nach dem Paper (Bandbreiten 5 min / 25 min, Kerne wie im Paper, rauschrobuste Vorverarbeitung).
  - Auswertung alle 5 s, nur Daten ≤ t.
  - Trade-Preise statt Mid-Quotes.
- **Vor dem Lauf:**
  - ein synthetischer Test mit eingepflanztem Burst;
  - eine Ereigniszählung ohne Ergebnis auf DEV. Sie muss in der Größenordnung des Papers liegen: ES ≈ 461 Ereignisse in 8 Jahren bei |T| > 4 (ganze Sitzung, beide Vorzeichen, höchstens eines pro Tag), davon 253 abwärts.
- **Ereignis:** das **erste** T_t ≤ −4,0 im Fenster 09:45:00–15:00:00 ET; höchstens ein Ereignis pro Tag. Das erste Überschreiten statt des Tagesmaximums vermeidet Look-ahead.
- **Fensterregel (vorab, nur nach Zählung):** Liefert die DEV-Zählung im RTH-Fenster weniger als 40 Abwärts-Ereignisse (≈ 11 pro Jahr), wird vor jedem Ergebnis auf die ganze Sitzung umgestellt (paper-treu, Haltedauer und Ausschlüsse unverändert).
- **Ausschluss:**
  - [R − 5 min, R + 15 min] um geplante Veröffentlichungen (08:30, 09:15, 10:00, 14:00 FOMC) laut eingefrorenem Kalender;
  - ohne Kalender konservativ 08:25–08:45, 09:55–10:15 und 13:55–14:45 an allen Tagen;
  - PARTIAL-Tage.
- **Primärfilter (Paper Table 5):** Volumen der 5 Minuten vor dem Ereignis ≥ Mittelwert des Volumens im selben 5-Minuten-Uhrzeitfenster der 20 Vortage.
- **Einstieg:** Long, Marktorder, Ereignis + 100 ms. Primär S2, dazu S1/S3.
- **Ausstieg:** Zeit, Ereignis + 55 min, spätestens 15:59:00.
- **Stop:**
  - Katastrophen-Stop = Einstieg − max(40 Ticks; 1,0 × |5-min-Bewegung vor dem Ereignis|);
  - Sensitivität ohne Stop (das Paper hat keinen).
- **Varianten:**
  - V1 primär, mit Volumenfilter;
  - V2 alle Abwärts-Bursts;
  - Kontrast: Aufwärts-Bursts T ≥ +4,0 → Short. Kein Kandidat, erwartet schwächer.
- **Pflichtkontrollen:**
  - Beta-Überschuss (wichtig, weil nur long gehandelt wird);
  - kausales Placebo (a″) und Zufallsrichtung;
  - Jahre, mit und ohne März 2020;
  - Anteil der 5 besten Tage.

**Erwartete Trades:**
- **Paper (ES, ganze Sitzung):** 253 Abwärts-Bursts in 8 Jahren ≈ 32 pro Jahr, plus Trend von +5–10 % pro Jahr.
- **Im RTH-Fenster ohne Nachrichtenfenster:** geschätzt ≈ 10–25 pro Jahr (≈ 0,04–0,10 pro Tag); mit Volumenfilter etwa die Hälfte.
- Vor dem Einfrieren auf DEV zählen.
- Ereignisse häufen sich in Krisen.

**Abgrenzung zu Getestetem:**
- **Ehrlich vorab:** Das Inventar führt den Mechanismus (L4-M14/L4-M109) als „GETESTET (GENESIS)“. S6 H11 und S12 X03 zitieren genau dieses Paper. Neu ist nur die paper-exakte Umsetzung.
- **S6 H11** nutzte einen 60-min-Trend-t-Wert im 15-min-Raster, beide Seiten, q98 → PF 0,70. Das misst langsame Trends, keine lokalen 5-min-Bursts.
- **S2 G05:** Extrem-Minuten, 5 min Haltedauer.
- **S12 X03:**
  - Regel: |R30| ≥ 6 × M30 (M30 = Mittel der Tagesmediane), beide Seiten, 2,5 Trades pro Tag, 5 min Haltedauer.
  - Ergebnis: ≈ 2 Ticks brutto; p_dir = 0,00, die Richtung trägt also Information.
  - Das passt zur 5-min-Umkehr des Papers, ist aber zu klein für die Kosten.
- **Neu ist die Kombination aus:**
  - der Paper-Statistik: Drift-Bandbreite 5 min, Vola-Bandbreite 25 min, |T| > 4;
  - nur Abwärts-Bursts (die Aufwärts-Evidenz ist schwach, t −1,78);
  - Volumenbedingung;
  - 55 min Haltedauer statt 5 min;
  - Ausschluss von Nachrichten.
- Es ist die präzise, literaturfixe Fassung von H-B. Keine weiteren Varianten, sonst wird es ein „Garden of Forking Paths“ über drei Studien.

**Hauptrisiken:**
1. MNQ hat auf 30–60 min eher Fortsetzung gezeigt (S6). Dazu kommt der dritte Anlauf auf denselben Mechanismus.
2. Ereignisse ballen sich in Krisen (2020, 2022, April 2025): Konzentrationsrisiko.
3. Die Statistik auf Trade-Preisen ist verrauschter als auf Mid-Quotes.
4. Das Paper ist In-Sample und ohne Kosten; das ES-Sample enthält den Flash-Crash 2010.
5. Fills im Crash sind schlechter als S1.
6. Auf den frischen Blöcken gibt es wenige Ereignisse (Abschnitt 5).

---

### K2 – Pre-Release-Drift vor ausgewählten Makrodaten (Kurov/Sancetta/Strasser/Wolfe)

**Mechanismus:**
- Informierter Handel vor der offiziellen Veröffentlichung, über Pre-Release-Zugang, Lecks, private Datenproduzenten oder bessere Prognosen.
- Der Preis driftet ab etwa T − 30 min in Richtung der späteren Überraschung.

**Quellen:**
- Kurov, Sancetta, Strasser, Wolfe (2019), *JFQA* 54(1):449–479.
  - ECB WP 1901: https://www.ecb.europa.eu/pub/pdf/scpwps/ecbwp1901.en.pdf [V].
  - Fassung 2017: https://www.skidmore.edu/economics/documents/KurovSancettaStrasserWolfe-2017PriceDriftBeforeUSMacro.pdf [S].
- **Gegenseite für den Ausstieg:** Chordia/Green/Kottimukkalur (2018, *RFS* 31(12)). ES reagiert innerhalb von 5 ms; nach der Veröffentlichung gibt es für langsame Händler nichts mehr [S].

**Effektgröße und Status:**
- **Daten:** ES und 10-Jahres-T-Note-Futures, sekundengenau, 2008 bis März 2014.
- **Ergebnis:** 7 von 21 (WP) bzw. 9 von 20 (*JFQA*) marktbewegenden Releases zeigen informierten Handel vorab [V/S].
  - Der Drift beginnt ≈ 30 min vorher.
  - Er macht etwa die Hälfte der Gesamtanpassung aus (Fassung 2017: ~40 %).
  - Releases mit starkem Drift: Korrelation der Rendite [T − 30 min, T − 5 s] mit [T − 5 s, T + 1 min] **> 0,17** [V].
- **Zeitliche Lage:** Vor 2007 ist der Drift vernachlässigbar, ab 2008 stärker [S]. **Für die Zeit nach 2014 habe ich keinen Beleg gefunden**, weder positiv noch negativ.
- **Releases mit starkem Drift (ECB WP):**
  - GDP „preliminary“ (zweite Schätzung, 08:30);
  - Industrial Production (09:15);
  - Conference Board Consumer Confidence (10:00);
  - NAR Existing Home Sales (10:00);
  - ISM Manufacturing (10:00);
  - ISM Non-Manufacturing/Services (10:00);
  - NAR Pending Home Sales (10:00).

**Kosten und Latenz:**
- Der Einstieg liegt bei T − 60 s, also ohne Latenzrennen.
- Erwartet (Rechnung): ρ ≈ 0,17 × σ(T − 60 s → T + 5 min) ≈ 10–12 bp × √(2/π) ≈ **1,4–1,6 bp brutto ≈ 11–13 Ticks bei NQ 20.000**. Abzüglich Kosten bleiben ≈ 1 bp.
- Knapp, aber über den Kosten, **sofern ρ noch existiert**.

**Regel (vorregistrierbar):**
- **Kalender:**
  - tatsächliche Termine 2019–2026 für die 7 Releases aus öffentlichen Quellen (ISM, Conference Board, NAR, Fed G.17, BEA);
  - vor dem Lauf eingefroren;
  - Verschiebungen (z. B. Shutdown Oktober/November 2025) mit dem tatsächlichen Termin.
- **Ausschluss:**
  - ein anderes Top-Release (NFP, CPI, PPI, Retail Sales, FOMC) in [T − 35 min, T + 10 min];
  - mehrere Kandidaten-Releases zur gleichen Zeit zählen als ein Ereignis.
- **Signal:** r_pre = ln(P(T − 60 s) / P(T − 30 min)). Sekundär: Aggressor-Imbalance (Buy − Sell)/(Buy + Sell) im selben Fenster.
- **Einstieg:** T − 60 s + 100 ms, Marktorder, Richtung sign(r_pre). Bei r_pre = 0 kein Trade.
- **Ausstieg:** T + 5 min, Marktorder, Slippage S2 primär.
- **Stop:** nur Katastrophen-Stop 100 Ticks. Ein Stop im Release-Sprung füllt mit großem Slippage; die Risikobegrenzung ist der Zeitausstieg bei 1 MNQ.
- **Kontraste:**
  - dieselbe Regel an Releases ohne Drift laut Kurov (CPI, PPI, Retail Sales), erwartet ≈ 0;
  - Placebo-Tage zur gleichen Uhrzeit ohne Release.

**Erwartete Trades:** ≈ 76 pro Jahr, ≈ 0,3 pro Tag, nur an Release-Tagen.

**Abgrenzung:**
- S6 H04/H05 und S12 X01/X02 handelten **nach** der Veröffentlichung (Umkehr bzw. Fortsetzung).
- Das Fenster **vor** der Veröffentlichung wurde nie gehandelt; S12 hat es mangels Kalender ausgeschlossen.
- Identisch mit H-A, jetzt mit der verifizierten Release-Liste.

**Hauptrisiken:**
1. **Verfall nach 2014.** Anbieter und Behörden haben Embargo- und Lockup-Regeln nach den Vorfällen 2013/14 verschärft (meine Vermutung, [U]).
2. Der Signal-Rausch-Abstand des Drifts ist bei Trade-Preisen klein.
3. Slippage bei T + 5 min ist größer als 1 Tick.
4. Kalenderfehler.
5. Ausgewählt wurden 7 von 21 Releases in-sample; für uns ist die Liste aber ex ante.

---

### K3 – LETF-/Gamma-Schlussfluss an Großtagen (H-D, S13-A1)

**Mechanismus:**
- Gehebelte ETFs (TQQQ/SQQQ, QLD/QID) müssen kurz vor dem Schluss in Richtung der Tagesrendite rebalancieren. Die Größe ist ∝ L(L−1)·AUM·r.
- Short-Gamma-Händler sichern zusätzlich in Bewegungsrichtung ab.
- An Großtagen ist dieser Fluss groß und auf die letzten 15–30 min konzentriert. Am nächsten Morgen kehrt er um.

**Quellen:**
- Tuzun (2013), FEDS 2013-48: https://www.federalreserve.gov/pubs/feds/2013/201348/index.html [V].
  - 1 % Indexbewegung → ≈ 1,04 Mrd. USD Rebalancing (2011).
  - Preisreaktion am Tagesende je 1 %: Large Caps 6,9 bp, Technologie 6,3 bp (Dezember 2011).
- Shum, Hejazi, Haryanto, Rodier (2016), *Review of Finance* 20(6): Effekte vor allem an volatilen Tagen [S].
- Baltussen, Da, Lammers, Martens (2021), *JFE* 142(1): https://www3.nd.edu/~zda/intramom.pdf [V].
  - **NQ 1996–2020:** Steigung der Rest-of-Day-Rendite 6,36 (×100, t 7,97), OOS-R² 3,76 %.
  - **S&P:** Momentum nur an Tagen mit negativem Händler-Gamma (6,63, t 4,78), nicht mit positivem (0,82, t 1,03).
- Barbon, Beckmeyer, Buraschi, Moerke, SSRN 3925725 (*Management Science*): Momentum bzw. Umkehr am Tagesende je nach Gamma-Vorzeichen; **der LETF-Effekt nimmt über die Zeit ab** [S].
- **Gegenbelege:**
  - Ivanov/Lenkey (2018): Zu- und Abflüsse kompensieren bis zu ~85 % [S].
  - S24: Gao-Signal auf MNQ 2021–24 negativ.
  - Adams et al. (SSRN 5641974, 2026): An 0DTE-Tagen sind die Market Maker netto long Gamma → Umkehr im E-mini-Fluss, Abklingen nach ≈ 1 h [V, Quantpedia-Zusammenfassung].

**Effektgröße und Status:**
- Historisch ≈ 6 bp je 1 % Tagesrendite:
  - Tuzun: 6,3–6,9 bp für Aktienportfolios, Dezember 2011;
  - Baltussen: NQ-Steigung 6,36 bp je 1 % für die letzte halbe Stunde.
- An einem 2,5-%-Tag sind das ≈ 15 bp ≈ 30 NQ-Punkte bei 20.000 (Rechnung).
- Heute vermutlich deutlich weniger (Barbon: Abnahme; 0DTE). Nach 2021 ist selbst das Vorzeichen unklar (0DTE, S24).

**Kosten und Latenz:** unkritisch (15 min Horizont, Effekt ≫ 3,56 Ticks, falls er existiert).

**Regel (vorregistrierbar):**
- **r_day** = ln(P(15:45:00) / C_vor). C_vor ist der letzte Trade vor 16:00:00 ET der Vorsitzung, gleicher Kontrakt.
  - Close-to-Close statt Open-to-15:45, weil der NAV der LETFs täglich zum Schluss zurückgesetzt wird.
- **Ereignis:** |r_day| ≥ 2,0 % (primär); 1,5 % (sekundär).
- **Ausschluss:** verkürzte Sitzungen und PARTIAL-Tage.
- **Einstieg:** 15:45:00 + 100 ms in Richtung sign(r_day).
- **Ausstieg:** 15:59:30, also vor dem CME-Settlement-Fenster 15:59:30–16:00:00 ET (30-s-VWAP).
- **Stop:** Katastrophen-Stop = 2 × Median |P(16:00) − P(15:45)| der 60 Vortage, mindestens 40 Ticks.
- **Kontrast:** kleine Tage |r_day| < 0,5 %, erwartet 0.
- **Nur berichten, keine Auswahl:** vor und nach Mai 2022 (tägliche 0DTE), nach VIX-Tercil, FOMC-Tage getrennt.

**Erwartete Trades:** ≈ 0,1–0,2 pro Tag (≈ 25–50 pro Jahr, stark regimeabhängig; 2020/2022 viele, 2023/24 wenige).

**Abgrenzung:**
- S24 (Gao) hat nie nach der Größe von |r_day| konditioniert (Hindsight). Signal war 15:00–15:30 bzw. die erste halbe Stunde; DEV-Auswahl „!hv & day_f“.
- L4-M54 wurde nur als stündliche M01-Variante auf QQQ verworfen.
- S13-A1 wurde vorgeschlagen, aber nie getestet.

**Hauptrisiken:**
1. Das Vorzeichen hängt vom Gamma-Regime ab, das wir ohne Optionsdaten nicht kennen. Seit 2022 kann positives Gamma aus 0DTE das Momentum in Umkehr drehen.
2. Der LETF-Effekt nimmt ab (Barbon).
3. Ereignisse ballen sich.
4. Die MOC-Imbalance um 15:50 liegt im Fenster.
5. Auf den frischen Blöcken gibt es nur ≈ 30–40 Ereignisse.

---

### K4 – Monatsend-Rebalancing nach 60/40-Drift (Harvey/Mazzoleni/Melone)

**Mechanismus:**
- Pensions- und Target-Date-Fonds (~20 Bio. USD) rebalancieren auf feste Gewichte [V, CFA-Blog].
- Haben Aktien im laufenden Monat gegenüber Anleihen gewonnen, verkaufen sie in der letzten Monatswoche Aktien und kaufen Anleihen.
- Das erzeugt vorhersehbaren Druck auf Aktien-Futures. Er läuft laut Arbeitspapier-Auszug in ≈ 2 Wochen fast vollständig zurück [S].

**Quellen:**
- Harvey, Mazzoleni, Melone (2025), „The Unintended Consequences of Rebalancing“, NBER WP 33554: https://econpapers.repec.org/RePEc:nbr:nberwo:33554 [V].
- CFA-Blog: https://rpc.cfainstitute.org/blogs/enterprising-investor/2025/rebalancings-hidden-cost-how-predictable-trades-cost-pension-funds-billions [V].
- CXO: https://www.cxoadvisory.com/?p=46470 [V, teilweise hinter Paywall].
- **Verwandt:**
  - Etula et al. (2020, *RFS* 33(1)), „Dash for Cash“;
  - CSEF-Job-Market-Paper 2024 „Time Series Reversal: An End-of-the-Month Perspective“ [S]:
    - Die Monatsend-Rendite des S&P 500 sagt den Folgemonat negativ voraus.
    - ANcerno-Daten: Pensionsfonds verkaufen netto zum Monatsende (1975–2019).

**Effektgröße und Status:**
- **Daten:** E-mini S&P und 10-Jahres-T-Note-Futures täglich, September 1997 – März 2023 [V].
- **Signale:**
  - Schwellen-Signal: 60/40-Drift, gemittelt über Drift-Bänder von 0–2,5 %;
  - Kalender-Signal: letzte Monatswoche [S].
- **Ergebnis:** Bei Aktien-Übergewicht sind die Aktienrenditen **≈ 17 bp niedriger über den nächsten Tag** [V].
  - Laut Arbeitspapier-Auszug ≈ 16 bp (Schwelle) bzw. 17 bp (Kalender) [S].
  - „strengthened over time“ [V].
- Long/Short ES–ZN: Sharpe 1,08 brutto (Aktien 0,38, Anleihen 0,50), in-sample [S, via CXO].
- **Keine Intraday-Angaben.** Unsere Daten ab April 2023 (≈ 44 Monatsenden bis November 2026) liegen nach der Stichprobe des Papers.

**Kosten und Latenz:** vernachlässigbar (Tageshorizont; 0,45–1 bp Kosten gegen ~17 bp).

**Regel (vorregistrierbar):**
- **Signaltag:** T−3 (drittletzter Handelstag des Monats), 15:45 ET.
- **Größen:**
  - r_eq = Monatsrendite seit 16:00 des letzten Handelstags im Vormonat. Bevorzugt ES (breiter Markt wie im Paper), ersatzweise MNQ.
  - r_bd = Monatsrendite-Näherung der 10-Jahres-Treasury aus FRED DGS10 (frei): r_bd ≈ −7,5 · (y_t − y_0) + y_0 · Tage/365, mit dem letzten verfügbaren Tageswert. Duration 7,5 vorab fixiert.
  - Drift d = 0,6(1 + r_eq) / [0,6(1 + r_eq) + 0,4(1 + r_bd)] − 0,6.
- **Ereignis:** |d| ≥ 1,0 Prozentpunkte (≈ 4,2 % relative Outperformance). Handel −sign(d): bei Aktien-Übergewicht Short.
- **Einstieg:** T−3 um 15:45:00 + 100 ms.
- **Ausstieg:** T (letzter Handelstag) um 15:59:00. Sekundär: T+1 um 15:59:00.
- **Stop:** Katastrophen-Stop 3 × Tages-ATR(20).
- **Mechanismus-Test (intraday, als Pflichtteil, beschreibend):**
  - Aggressor-Imbalance von ES und MNQ 15:00–16:00 an T−3…T gegen sign(d);
  - erwartet entgegengesetzt zu d;
  - verglichen mit allen anderen Tagen.
  - Ohne Fluss-Signatur wird die Hypothese als Intraday-Idee verworfen.

**Erwartete Trades:** ≈ 4–7 pro Jahr nach Schwelle (≈ 0,02–0,03 pro Tag). Rechnung: Die Schwelle 1 pp entspricht ≈ 4,2 % relativer Monatsrendite; das überschreitet etwa jeder dritte bis zweite Monat.

**Abgrenzung:**
- Turn-of-Month (L4-M42) wurde verworfen, ist aber unbedingt.
- Monatsend-Umkehr (L4-M94) und S8 C01 waren unbedingt und unterpowert.
- **Neu:** Das Vorzeichen hängt vom Aktien-gegen-Anleihen-Drift ab.

**Hauptrisiken:**
1. Stark unterpowert (Abschnitt 5).
2. Nur ein neues Paper, brutto, ES statt NQ.
3. Zeitpunkt der Overlay-Trades unbekannt (Futures, MOC, Folgetag).
4. Überlagerung mit Window Dressing und Quartalsend-Bilanzen.
5. Die DGS10-Näherung ist ungenau. Wer ZN-Daten hat, nutzt sie (aber nichts kaufen).

---

### K5 – Prämie über Nacht vor Makrodaten (Hu/Pan/Wang/Zhu)

**Mechanismus:**
- Eine Risikoprämie für das bevorstehende Auflösen von Unsicherheit wird vor der Veröffentlichung verdient, vor allem über Nacht.
- Nach der Veröffentlichung ist die Rendite klein.

**Quellen:**
- Hu, Pan, Wang, Zhu (2022), *JFE* 145(3):909–936: https://www.mit.edu/~zhuh/HuPanWangZhu_preannouncement.pdf [V].
- **Breiter:**
  - Savor/Wilson (2013, *JFQA*): Prämie an Ankündigungstagen [U];
  - Wachter/Zhu, NBER w31923 (Übersicht): ~44 Ankündigungstage pro Jahr tragen > 71 % der Aktien-Risikoprämie, 1961–2023 [S];
  - Ernst/Gilbert/Hrdlicka (WP 2019/2022): Die Prämie ist insgesamt robust, ihre Konzentration auf einzelne Serien (z. B. FOMC) aber eher ein Ex-post-Artefakt [S].

**Effektgröße und Status [V]:**
- **Daten:** ES, September 1994 – Mai 2018.
- **Rendite von 16:00 am Vortag bis 5 min vor der Veröffentlichung:**

| Release | Rendite | t-Wert |
|---|---|---|
| NFP | **10,10 bp** | 3,63 |
| ISM | **9,14 bp** | 2,10 |
| GDP | **7,46 bp** | 2,08 |
| Nächte ohne Ankündigung | 0,69 bp | – |

- Pre-FOMC nach demselben Maß: 27,1 bp [V]. Laut Kurov/Wolfe/Gilbert 2021 ist dieser Drift nach 2015/16 verschwunden.
- **Nach 2018 kein Beleg.** Warnzeichen:
  - Der Overnight-Drift ist 2021–25 ≈ 0 (Boyarchenko et al. 2026).
  - Der Pre-FOMC-Drift ist nach 2015/16 verfallen (Kurov/Wolfe/Gilbert 2021).

**Kosten und Latenz:** trivial (1 Rundreise pro Ereignis, Effekt ≫ Kosten).

**Regel (vorregistrierbar):**
- **Ereignisse:** NFP (08:30), ISM Manufacturing (10:00), GDP advance (08:30), aus dem eingefrorenen Kalender.
  - Primär gepoolt über alle drei.
  - Sekundär „plus CPI“, wegen der Warnung von Ernst/Gilbert/Hrdlicka vor Serien-Auswahl.
- **Einstieg:** am Vortag 16:00:00 + 100 ms, long. MNQ handelt bis 17:00 ET; die Position wird durch die Pause 17:00–18:00 gehalten.
- **Ausstieg:** T − 5 min (08:25 bzw. 09:55), Marktorder.
- **Stop:** nur Katastrophen-Stop 3 × Median |Overnight-Rendite| der 60 Vortage.
- **Haupttest:** Differenz der mittleren Rendite in Ankündigungsnächten gegen dasselbe Fenster in allen anderen Nächten (Welch und Block-Bootstrap).
  - Das ersetzt die Beta-Kontrolle.
  - Zufallsrichtung entfällt (Prämie, nur long).

**Erwartete Trades:** ≈ 28 pro Jahr (≈ 0,11 pro Tag).

**Abgrenzung:**
- Overnight-Drift unbedingt bzw. Europa-Eröffnung (L4-M71) wurde verworfen.
- Intraday-Short-Bias (L4-M11) wurde verworfen.
- Ereignistag-Risikoskalierung (L4-M22) hatte keine Richtung.
- **Neu:** long nur in den Nächten vor festen Makroterminen.

**Hauptrisiken:**
1. Overnight-Renditen sind sehr verrauscht (σ ≈ 80–100 bp bei NQ), daher unterpowert.
2. Verfall nach Veröffentlichung, wie bei Overnight- und Pre-FOMC-Drift.
3. Wochenend-Effekte bei NFP (Freitag) entfallen; dennoch Wochentag berichten.

---

### K6 – FOMC: Statement-Reaktion → Pressekonferenz (Richtung regimeabhängig)

**Mechanismus:**
- **2011–2019:** Die Pressekonferenz vertiefte die Statement-Nachricht; die Pressekonferenz-Rendite setzte die Statement-Reaktion fort.
- **Seit COVID bzw. dem Zinsanstieg 2022:** Die Pressekonferenz nimmt Statement-Überraschungen oft zurück, die Pressekonferenz-Rendite läuft gegen die Statement-Reaktion.

**Quellen:**
- Gómez-Cram, Grotteria (2022), *JFE* 143(3):993–1025: https://lbsresearch.london.edu/id/eprint/2203/1/SSRN-id3613702.pdf [V].
- Narain, Sangani (2026), *IJCB* 22(1): https://www.ijcb.org/journal/v22n1/market-impact-fed-communications-role-press-conference [V, Abstract].
- Acosta, Ajello, Bauer, Loria, Miranda-Agrippino (2026), FRBSF WP 2025-30: https://www.frbsf.org/wp-content/uploads/wp2025-30.pdf [V]. Die öffentliche Ereignisdatenbank USMPD liefert exakte Zeitfenster.
- Boguth, Grégoire, Martineau (2019 WP): https://ies.keio.ac.jp/upload/20190716macro_Martineau_abstract-1.pdf [V, Abstract].
  - ES, 162 FOMC-Termine 1997–2017.
  - Nur an Sitzungen mit Pressekonferenz (≈ 27) sagt die Rendite Minute 10–60 nach dem Statement eine Umkehr von ≈ 60 bp voraus, über mehrere Stunden bis in den Folgetag.
  - Ohne Pressekonferenz keine Umkehr.

**Effektgröße und Status:**
- **Gómez-Cram/Grotteria, 41 Pressekonferenzen April 2011 – Januar 2020 [V]:**
  - Fenster: Statement 10 min vor bis 20 min nach 14:00; Pressekonferenz vom exakten Beginn (meist 14:30) bis zum Ende (Ø 55 min).
  - Aktien: Steigung 0,41 (t 2,59), R² 14,1 %; Korrelation SPY 44 %.
  - Timing-Strategie: Intercept **12,66** (t 2,30; vermutlich bp je Ereignis gegenüber Buy-and-Hold); Sharpe von SPY +34 %.
- **Nach der Veröffentlichung umgedreht:**
  - Narain/Sangani: post-COVID laufen die Märkte während der Pressekonferenz gegen die Statement-Reaktion [V].
  - Acosta et al.: Korrelation der Statement- und Pressekonferenz-Überraschungen [V]:

| Zeitraum | Korrelation |
|---|---|
| 2015–2019 | +0,44 |
| bis 01/2022 | +0,23 |
| 03/2022–2024 | **−0,27** |

- Seit Juni 2026 gibt es einen neuen Fed-Vorsitzenden (Kevin Warsh; erste Pressekonferenz 17.06.2026, Nasdaq-100 −0,99 %) [S, Presse]. Das ist ein möglicher weiterer Regimebruch.

**Kosten und Latenz:** unkritisch (55-min-Fenster, Bewegungen von Dutzenden bp).

**Regel (vorregistrierbar, mit Vorzeichen-Vorhersage für 2025+):**
- **Ereignisse:** alle geplanten FOMC-Sitzungen mit Pressekonferenz. Exakte Zeiten aus dem Fed-Kalender bzw. USMPD.
- **Signal:** s = ln(P(T_s + 20 min) / P(T_s − 10 min)), mit T_s = Statement-Zeit (14:00).
- **Einstieg:** Beginn der Pressekonferenz T_pc + 100 ms. **H6 (post-COVID): Richtung −sign(s).** Das Gegenteil (Gómez-Cram/Grotteria) wird als Kontrast berichtet.
- **Ausstieg:** T_pc + 55 min.
- **Stop:** Katastrophen-Stop 2 × |s|, mindestens 40 Ticks.
- **Bericht:** je Vorsitz und Phase (Powell vor/nach COVID, Warsh ab Juni 2026).

**Erwartete Trades:** 8 pro Jahr (≈ 0,03 pro Tag).

**Abgrenzung:**
- H4-D03 war der FOMC-Tag auf Tagesbasis.
- L4-M46/M47 waren Pre-FOMC und FOMC-Zyklus; L4-M104 der Post-FOMC-Drift über Wochen.
- S12 hat die ersten Minuten nach 14:00 ausgeschlossen.
- Das Intraday-Paar Statement → Pressekonferenz wurde nie getestet.

**Hauptrisiken:**
1. Extrem geringe Teststärke: ≈ 16 frische Ereignisse (2025/26), ≈ 61 insgesamt seit Mitte 2019.
2. Das Vorzeichen ist nachweislich regimeabhängig; es hat schon einmal gewechselt.
3. DEV 2021–24 überschneidet sich mit dem Zeitraum, aus dem die Umkehr-Evidenz stammt, taugt also nicht als Test.
4. Der neue Vorsitz 2026 kann das Muster erneut ändern.

---

### K7 – Rauschband C02 auf ES/MES (Großtick-Markt). Nur mit ausdrücklicher Entscheidung des Nutzers

**Mechanismus:**
- Intraday-Fortsetzung nach dem Bruch eines uhrzeitspezifischen Rauschbands (Zarattini et al.).
- Kurth et al. 2026: Kurzfristiger Trend lebt auf Kontrakten mit großem volatilitätsnormierten Tick weiter. Auf Kleintick-Kontrakten ist er seit ≈ 2009 kollabiert, weil HFT-Market-Maker vor vorhersehbarem Richtungsfluss Liquidität abziehen.
- ES ist relativ zur Volatilität Großtick, NQ Kleintick.

**Quellen:**
- Zarattini, Aziz, Barbon (2024/25), SSRN 4824172 / SFI RP 24-97: https://ideas.repec.org/p/chf/rpseri/rp2497.html [V; Regeln aus dem offiziellen Code].
- Kurth, Eisler, Rej, Bouchaud (2026), „Is Trend Still Your Friend?“, arXiv 2607.01550: https://arxiv.org/abs/2607.01550 [V, Abstract].
  - Das Abstract nennt keine Kontrakte.
  - Gemeint sind CTA-Signalhorizonte, also nicht ausdrücklich intraday.
- Eigene Studien: S11 C02, Audit, C02X.

**Effektgröße und Status:**
- **Paper:** SPY 2007–2024, netto 19,6 % p. a., Sharpe 1,33.
- **Unabhängige SPY-OOS-Replikation (05/2024 – 03/2026, GitHub):** Sharpe 0,39, 4,8 % p. a. [S].
- **NQ-Replikation auf TradingView (selbst berichtet):** 2010–2017 flach bis negativ; 2018–2026 positiv außer 2019 [S].
- **Eigene Ergebnisse auf MNQ:** DEV PF 1,40; Y2019 PF 0,74; Y2020 PF 1,26 → Familie geschlossen.
- **Achtung:** Diese externen Jahreszahlen 2024–26 sind jetzt bekannt. Ein C02-Test auf VAL/FINAL wäre **nicht mehr blind**.
- **Gegenindiz zum Großtick-Argument:** Baltussen Table B1. Das Intraday-Momentum war historisch auf NQ stärker als auf ES (ES: ONFH-OOS-R² −1,68 %) [V].

**Kosten und Latenz:**
- Unkritisch; auf MNQ lag die Ø-Bruttobewegung bei ≈ 223 Ticks je Trade.
- MES-Kosten aus `config/` (Tick 1,25 USD).

**Regel:** C02 unverändert (Studie-11-Protokoll, Flat laut C02X §1a):
- σ(m) = Mittel von |c(m)/O − 1| über 14 Vorsitzungen; VM = 1.
- Band oben = max(O, PC)·(1 + σ), unten = min(O, PC)·(1 − σ).
- Prüfzeiten 10:00, 10:30 … 15:30. Ausstieg Long, wenn Schluss < max(oben, VWAP), Short gespiegelt; jenseits des Gegenbands drehen.
- Flat 15:59; Katastrophen-Stop wie Studie 11; kausales Placebo (a″).
- Signal und Ausführung in MES; zusätzlich berichtet: ES-Signal mit Ausführung in MNQ.

**Erwartete Trades:** ≈ 0,87 pro Tag (DEV-Rate 739 auf 846 Tagen).

**Abgrenzung:**
- Anderer Markt, nämlich der Ursprungsmarkt des Papers.
- **C02X-Protokoll §6 (vor dem Lauf festgelegt):** „Die Familie Rauschband bzw. Intraday-Trend vom Eröffnungsband wird geschlossen. Keine Varianten wie anderes VM, andere Prüfzeiten, Flat 16:59, ‚halten bis Flat‘ oder nur long.“
  - Ein anderer Markt ist dort nicht ausdrücklich genannt.
  - ES wäre trotzdem eine Wiedereröffnung derselben Familie, also nur mit Entscheidung des Nutzers.

**Hauptrisiken:**
1. Protokoll-Wiedereröffnung einer geschlossenen Familie (neue Version nötig).
2. Nicht blind.
3. ES und MNQ sind intraday zu 0,87–0,96 korreliert, also nicht unabhängig vom MNQ-Befund.
4. Verfall nach der Veröffentlichung auf SPY.

---

### K8 – Rückkehr des Overnight-Drifts nur bei hoher Streuung der Schluss-Imbalance (Monitor, kein aktiver Kandidat)

**Mechanismus:**
- Händler bauen das Inventar aus Verkaufsdruck am Schluss an der Asien- und Europa-Eröffnung ab.
- Laut den Autoren verschwand der Drift, weil die Streuung der Schluss-Imbalance (RSV_close) zusammenbrach.

**Quellen:**
- Boyarchenko, Larsen, Whelan (2023), *RFS* 36(9); NY Fed SR 917: https://www.newyorkfed.org/medialibrary/media/research/staff_reports/sr917.pdf [V].
- Liberty Street, 01.07.2026: https://libertystreeteconomics.newyorkfed.org/2026/07/the-disappearing-overnight-drift/ [V].

**Effektgröße und Status:**
- **ES 1998–2020:** 02:00–03:00 ET mit 1,48 bp pro Tag (t 7,13).
  - „Buy-the-Dip“ (01:30–03:30 nur nach RSV_close < 0): **4,04 % p. a. nach ES-Spread, Sharpe 1,10** (2004–2020).
- **2021–25:** ≈ 0, auch in NQ und YM.
  - Die SD von RSV_close fiel von 6,5 % auf 2,9 %.
  - Vorhersage der Autoren: Der Drift kehrt zurück, wenn die Streuung wieder steigt.
  - Die NightShares-ETFs wurden nach 14 Monaten geschlossen.

**Regel:**
- **RSV_close** = (Buy − Sell)/(Buy + Sell) Aggressorvolumen 15:15–16:15 ET (ES, sobald verfügbar; MNQ nur beschreibend, da Retail-lastig).
- **Regime:** rollierende 250-Tage-SD(RSV_close, ES) > 4,5 %, vorab fixiert als Mitte zwischen den Autorenwerten.
- **Nur im Regime:** RSV_close < 0 → long 01:30–03:30 ET.
- Wochen mit unterschiedlicher Sommerzeit getrennt berichten.

**Erwartete Trades:** derzeit ≈ 0 (Regime aus); im Regime ≈ 0,5 pro Tag.

**Abgrenzung:** L4-M71 und ALPHA-004 M04 haben die unbedingte Version verworfen. Neu ist nur der von den Autoren vorhergesagte Regime-Schalter.

**Hauptrisiko:** Die Familie ist verworfen und der Schalter vermutlich selten aktiv. Daher nur als **Monitor**, nicht als aktiver Test.

---

### K9 – Gleichzeitige vs. isolierte Aggressor-Imbalance MNQ/ES (H-F). Explorativ, schwacher Transfer

**Mechanismus:**
- Fluss, der gleichzeitig in beiden Indexmärkten auftritt, ist Index-Information oder Arbitrage und schnell eingepreist.
- In einem Markt isolierter Fluss ist lokale Nachfrage, z. B. Retail in Micros.

**Quellen:**
- Lu, Reinert, Cucuringu (2024), *Quantitative Finance* 24(6):779–809: https://arxiv.org/abs/2209.10334 [S].
  - Ko-Auftreten mit δ = 1 ms.
  - Die Imbalance von Trades, die von anderen Aktien isoliert sind, hängt positiv mit künftigen Renditen zusammen, die übrige negativ.
  - Tagesdaten, 457 Aktien, Querschnitt.
- Ferko, Mixon, Onur (2024), CFTC Staff Paper: https://www.cftc.gov/sites/default/files/2024-11/Retail_Traders_Futures_V2_new_ada.pdf [V]. Retail sitzt in den Micros und ist auf Tagesbasis contrarian.

**Effektgröße und Status:** Keine Futures- und keine Intraday-Evidenz. Der Transfer von einem Aktien-Querschnitt auf ein einzelnes Indexpaar ist nicht belegt.

**Regel (nur nach Zeitstempel-QA vorregistrierbar):**
- **Datenbasis:** nur Tage mit hinreichender Auflösung. Laut Hindsight gibt es bis Mitte 2022 nur ms-Auflösung mit ~50 % doppelten Zeitstempeln.
- **Klassifikation:** Ein MNQ-Trade gilt als „gleichzeitig“, wenn innerhalb von ±1 ms ein ES-Trade liegt, sonst als „isoliert“.
- **Imbalancen:** je 5-min-Fenster (RTH 09:35–15:45) COI_iso und COI_ko, als z-Werte gegen dieselbe Uhrzeit der 20 Vortage.
- **Ereignis:** |z(COI_iso)| ≥ 2 und |z(COI_ko)| < 0,5.
- **Handel:** Richtung sign(COI_iso), 15 min halten, Stop 1 × 15-min-ATR.

**Erwartete Trades:** mehrere pro Tag.

**Abgrenzung:**
- G19 (nur innerhalb von MNQ) war offen und nie getestet.
- S21 nutzt Preis-Divergenz bzw. SMT, keine Fluss-Gleichzeitigkeit.

**Hauptrisiken:**
1. Ausrichtung der Uhren zweier Instrumente aus einer Quelle.
2. Der Effekt liegt vermutlich unter den Kosten.
3. Viele Ereignisse, also hohe Kostenlast.
4. Kein belastbarer Literatur-Prior.

---

## 3. Top 5 (Rangfolge mit Begründung)

| Rang | Kandidat | Warum hier |
|---|---|---|
| **1** | **K1 Drift-Burst-Fade (Abwärts, 55 min)** | Beste Kombination aus quantifizierter Fremdevidenz (ES: +8 bp; +13 bp bei hohem Volumen; t −5,3 für Abwärts-Bursts; Umkehr gepoolt über 6 Futures in ≈ 72 % der Fälle), Mechanismus (Bezahlung für Sofortigkeit unter Stress, eher strukturell als Anomalie), Kostenrobustheit (Effekt ≈ 10–20 × Kosten) und Latenz-Irrelevanz. Zweistufig testbar: erst ES (Papiermarkt), dann MNQ. Risiko: dritter Anlauf auf den Mechanismus (S6 H11, S12 X03 mit Ersatzstatistiken; X03 zeigte immerhin richtungstragende 5-min-Umkehr), MNQ-Fortsetzungstendenz, wenige und geballte Ereignisse |
| **2** | **K2 Pre-Release-Drift** | Veröffentlicht in *JFQA*, Mechanismus plausibel, unter den Ereignis-Kandidaten die meisten Ereignisse (~76 pro Jahr), kein Latenzrennen, Kalender frei. Risiko: kein Beleg nach 2014; Kante nur ≈ 2–3 × Kosten, falls ρ ≈ 0,17 hält |
| **3** | **K3 LETF/Gamma-Schlussfluss an Großtagen** | Mechanismus quantifiziert (Tuzun; Baltussen-Gamma-Split; NQ-Steigung 6,36), auf NQ wirken die großen Nasdaq-LETFs (TQQQ/SQQQ), Regel trivial und ohne freie Parameter außer der Schwelle. Neu gegenüber S24 ist nur die Größenkonditionierung. Risiko: Gamma-Regime (0DTE) kann das Vorzeichen drehen |
| **4** | **K4 Monatsend-Rebalancing (60/40-Drift)** | Jüngste und starke Evidenz (25 Jahre, Effekt stärker werdend, ~17 bp), echte Nach-Paper-Periode. Der Intraday-Mechanismus-Test mit unseren Aggressordaten ist ein eigener Erkenntnisgewinn. Risiko: stark unterpowert, daher eher sequenziell/forward |
| **5** | **K5 Prämie über Nacht vor Makrodaten** | Die Ankündigungsprämie ist in der Breite robust belegt (Wachter/Zhu bis 2023; Hu et al. bis 2018). Einfach, kostenfrei. Risiko: Verfall wie beim Overnight- und Pre-FOMC-Drift; Serienauswahl ex post, daher gepoolt testen |

**Nicht in den Top 5:**
- **K6 (FOMC):** Das Vorzeichen hat gewechselt, und es gibt kaum Ereignisse.
- **K7 (C02 auf ES):** geschlossene Familie, nicht mehr blind.
- **K8 (Overnight-Regime):** nur Monitor.
- **K9 (H-F):** schwacher Transfer.

---

## 4. Wo die Evidenz schwach ist oder dagegen spricht (ausdrücklich)

| Thema | Befund | Folge |
|---|---|---|
| **Order-Flow-Imbalance / Trade-Sign** | OFI nach Cont/Kukanov/Stoikov ist kontemporär und braucht L1-Quotes [V]. Trade-Sign-Gedächtnis ist real, aber die Liquidität preist es ein; Renditen bleiben nahezu unkorreliert (Lillo/Farmer 2004; Bouchaud et al. 2004) [V]. ES: Preis- und Fluss-Schocks verpuffen innerhalb von ~1 s (Takahashi 2025) [V]; auf 5 min nur eine kleine Umkehr bei Lag 1 (NY Fed SR 917) [V]. Chordia/Roll/Subrahmanyam 2005: Horizont bis 2002 auf 5 min geschrumpft, ≈ 1,6–2,2 bp brutto, Aktien [V] | Für 100 ms und Marktorders nicht erreichbar. Höchstens als Filter |
| **Großprints / „Bubbles“ / Metaorders** | Impact von Metaorders kehrt auf 0,5–0,7 des Peaks zurück (Moro et al. 2009), aber nur bei identifizierten Metaorders [V]. Im anonymen Tape keine Evidenz für eine Umkehr > 3,5 Ticks. Eigene S12 X06, S14 BUB* und S15 negativ | tot |
| **Liquiditätsschocks** | Nur extreme Drift-Bursts (K1) zeigen große Umkehr. Normale Extrem-Minuten liegen bei ≈ 2–3 Ticks (S2, S12); Brogaard et al. 2018 betrifft Aktien | nur K1 |
| **Volume-Clock / VPIN** | VPIN ist ein Volumen-/Vola-Proxy und kein Toxizitätssignal (Andersen/Bondarenko 2014/2015) [V]. Easley et al. 2021 prognostizieren Spread- und Vola-Größen, keine Richtung (OOS-Genauigkeit 0,54–0,61) [V] | nur Stichprobenverfahren, kein Signal |
| **ES↔NQ Lead-Lag** | Arbitragefenster ES–SPY: Median 97 ms (2005) → 7 ms (2011), Prämie ≈ 0,08 Indexpunkte (Budish/Cramton/Shim) [S]. Laut Huth/Abergel gewinnt eine naive Marktorder-Strategie wegen des Spreads nicht [V]. Profitabel nur mit Limit-Orders und L1 (Poutré et al. 2024) [S] | Bei ≥ 100 ms tot. S21 deckt die Minuten-Divergenz ab. Einzig sinnvoll: ein billiger Falsifikationscheck (MNQ-Reaktion t+100 ms … t+5 s nach ES-Extremen < 0,5 Tick → Ende) |
| **Roll-Periode** | Keine Evidenz für einen Richtungseffekt auf den Outright-Kontrakt. Equity-Rolls laufen als Kalenderspreads; vorhersehbare Rolls verbessern die Liquidität (Bessembinder et al. 2016); das Front-Running des Goldman-Rolls ist verfallen [S] | nur Datenhygiene |
| **Settlement / VWAP** | CME-Settlement = VWAP 15:59:30–16:00:00 ET [S]. Keine Richtungsevidenz; Reversion zum VWAP verworfen (ALPHA-III) | nur Ausführungsregel: dort keine Marktorders |
| **Schlussdruck → Umkehr** | Für Einzelaktien robust (Bogousslavsky/Muravyev 2023) [S]; auf Indexebene unbelegt. S8 S03/S03R negativ | tot |
| **Pinning / 0DTE / Gamma** | Braucht Strike- bzw. OI-Daten (Golez/Jackwerth 2012 auf S&P-Futures) [S]. 0DTE eher dämpfend (Dim/Eraker/Vilkov 2024) [S]. Historie kostet Geld | ohne gekaufte Daten nicht testbar |
| **Overnight-Drift** | Laut den Autoren 2021–25 ≈ 0 [V] | nur Monitor (K8) |
| **Eröffnung, Gap-Fade, Umkehr nach großen Eröffnungen** | Grant/Wolf/Yu 2005: S&P-Futures 1987–2002, Umkehr signifikant, nach einem Bid-Ask-Kostenproxy aber „sharply reduced“ [V]. Im Projekt mehrfach verworfen | tot |
| **Europa-Schluss 11:30, London-Fix, Mittag** | Keine Literatur gefunden | keine Grundlage |
| **Nach Makrodaten (Drift/Umkehr)** | Anpassung in Millisekunden (Chordia/Green/Kottimukkalur 2018) [S]. Kurov: nur 3 von 28 Releases zeigen eine Umkehr (+30 bis +90 min, 10 %-Niveau) [V] | Externer Beleg für den H4-Retest (10:00-Umkehr) ist **schwach**; S6 H05 PF 1,11 passt dazu |
| **Intraday-Periodizität** | Nur Querschnitt Aktien (Heston/Korajczyk/Sadka 2010; Haendler et al. 2025) [S] | verworfen (M69) |
| **Intraday-Momentum (Gao)** | ONFH war schon historisch für ES schwach (OOS-R² −1,68 %). Seit 2014 in ETFs bzw. CFDs brutto ≈ 0 oder Umkehr [S]. Momentum nur bei negativem Gamma [V] | ohne Gamma-Daten tot. Mit Daten: das vorgemerkte Gamma-Regime |
| **Technische Regeln intraday** | Marshall/Cahan/Cahan 2008 (SPY 5-min, 2002–03): 0 von 7.846 Regeln nach Snooping-Kontrolle [V]. Bajgrowicz/Scaillet 2012; Schulmeister 2009 (Verfall) [S] | Negativ-Prior für jede Regelsuche |
| **Runde Zahlen** | FX: 0,061 % gegen 0,054 % Bewegung in 15 min nach Rundzahl-Kreuzung (Osler) [V], also ≈ 0,7 bp Zusatz | unter den Kosten; verworfen (ALPHA-004) |
| **ORB** | Unabhängige NQ-Replikation netto ≈ +0,002 R [S]. Mesfin 2026 (MNQ 2021–25): keine von 14 OHLCV-Familien besteht [V] | tot |
| **Micro- vs. E-mini-Fluss** | Retail sitzt in den Micros, die Daten sind aber nur Tagespositionen eines Brokers (CFTC) [V]. Keine Intraday-Evidenz | höchstens Feature (z. B. für K1) |
| **Kleintick-Trend** | Kurth et al. 2026: Kurzfrist-Trend auf Kleintick-Futures seit 2009 kollabiert [V] | Prior gegen Trendregeln auf NQ |
| **Ereignis-Hypothesen allgemein** | Pre-FOMC- und Overnight-Drift verfielen nach Veröffentlichung; das FOMC-Pressekonferenz-Momentum drehte sich um | Für K2, K5, K6 Verfall als Basisannahme einplanen |

---

## 5. Teststärke und Testdesign (Empfehlung, nicht Teil der Hypothesen)

**Grobe Teststärke (Rechnung, Annahmen in Klammern).** „Frisch“ = VAL + FINAL ≈ 1,5 Jahre; „alle“ = 2019-05 bis 2026.

| Kandidat | Ereignisse frisch / alle | angenommener Effekt / σ je Ereignis | erwartetes t frisch / alle |
|---|---|---|---|
| K1 (V2 alle, RTH) | ≈ 15–38 / ≈ 75–190 | 8 bp / ~45 bp (σ aus Paper-Regression, Rechnung) | ≈ 0,7–1,1 / ≈ 1,5–2,5 |
| K1 (V1 Volumen, RTH) | ≈ 8–19 / ≈ 38–95 | 13 bp / ~45 bp | ≈ 0,8–1,3 / ≈ 1,8–2,8 |
| K2 | ≈ 115 / ≈ 570 | netto ≈ 1,2 bp / ~12 bp | ≈ 1,1 / ≈ 2,4 |
| K3 | ≈ 35 / ≈ 250 | historisch ≈ 12–15 bp, konservativ 7 bp / ~25–40 bp; heute unklar | ≈ 1,0–1,7 / ≈ 2,8–4,4 (nur wenn mindestens der konservative Effekt hält) |
| K4 | ≈ 6–10 / ≈ 30–50 (nach Schwelle) | ~50 bp über 3 Tage (aus 17 bp je Tag, Annahme) / ~260 bp | ≈ 0,5 / ≈ 1,2 |
| K5 | ≈ 42 / ≈ 210 | 10 bp / ~90 bp | ≈ 0,7 / ≈ 1,6 |
| K6 | ≈ 12 (2025/26: ≈ 16) / ≈ 61 | \|ρ\| 0,3 → ~10 bp / ~40 bp | ≈ 0,9 / ≈ 1,9 |
| K7 | ≈ 330 / ≈ 1.600 | unklar (SPY-OOS Sharpe 0,4 vs. DEV-MNQ PF 1,4) | ≈ 0,5–3 |

**Folgerungen:**
1. **Kein Ereignis-Kandidat ist auf VAL+FINAL allein bestätigbar.**
   - Das klassische Vorgehen (DEV-Gate → VAL → FINAL) wird bei echten, aber kleinen Effekten fast sicher „durchfallen“.
   - Das wäre ein Teststärke-Artefakt, kein Beweis gegen den Effekt.
2. **Drei saubere Optionen, Entscheidung beim Nutzer:**
   - **(a) Gepoolte Einmal-Auswertung.** Die Literaturregel ohne freie Parameter läuft einmal über DEV + VAL + FINAL (Y2019/20 nur, wenn für die Familie nicht verbraucht).
     - Primärvariante vorab fixiert; Holm über den Batch K1–K5; DSR mit N ≈ Registerstand + 5.
     - Das braucht eine neue Register-Version, weil FINAL modulweise statt „einmal am Ende“ genutzt wird.
   - **(b) Klassisch DEV → VAL → FINAL**, mit vorab dokumentierter Teststärke (≈ 15–40 % bei einseitig α = 5 %, Rechnung).
   - **(c) Sequenzieller Forward-Test** (SPRT o. ä.) ab FWD. Sauber, aber langsam (K1 ≈ 10–25 Ereignisse pro Jahr).
3. **ES zuerst, wo die Literatur auf ES beruht (K1, K2, K4).**
   - ES-DEV ist für diese Mechanismen ungesehen.
   - Wegen der Korrelation mit MNQ (0,87–0,96) ist es aber nicht völlig unabhängig: Das gehört in den Kontaminationsnachweis.
4. **Vor jedem Einfrieren:**
   - Kalender einfrieren (K1-Ausschluss, K2, K5, K6);
   - Ereignisse auf DEV **ohne Ergebnisse** zählen und die Poweranalyse ins Protokoll schreiben;
   - synthetischer Test mit eingepflanztem Effekt (wie in S21/S24);
   - S2 als Pflicht für K1/K2.
5. **Budget:** höchstens 5 Primärhypothesen (K1–K5), je höchstens 1 Sekundärvariante. Alles im Experiment-Log, auch Fehlschläge.

---

## 6. Quellen (geöffnet bzw. gesehen)

**Mikrostruktur und Liquiditätsschocks:**
- Christensen, Oomen, Renò – The drift burst hypothesis: https://arxiv.org/abs/2601.08974 · https://arxiv.org/html/2601.08974v2
- Cont, Kukanov, Stoikov (2014): https://arxiv.org/abs/1011.6402
- Lillo, Farmer (2004): https://arxiv.org/abs/cond-mat/0311053 · Bouchaud et al. (2004): https://arxiv.org/abs/cond-mat/0307332
- Chordia, Roll, Subrahmanyam (2005), WP: https://escholarship.org/uc/item/8wb6140g
- Takahashi (2025): https://arxiv.org/abs/2508.06788
- Moro et al. (2009): https://arxiv.org/abs/0908.0202 · Brogaard et al. (2018): https://epub.ub.uni-muenchen.de/107103/
- Grant, Wolf, Yu (2005): https://ideas.repec.org/a/eee/jbfina/v29y2005i5p1311-1327.html
- Andersen, Bondarenko (2014): https://ideas.repec.org/a/eee/finmar/v17y2014icp1-46.html · (2015): https://ideas.repec.org/a/oup/revfin/v19y2015i1p1-54..html
- Easley, López de Prado, O'Hara, Zhang (2021), WP: https://conference.nber.org/conf_papers/f117415.pdf
- Ferko, Mixon, Onur (CFTC 2024): https://www.cftc.gov/sites/default/files/2024-11/Retail_Traders_Futures_V2_new_ada.pdf
- Lu, Reinert, Cucuringu (2024): https://arxiv.org/abs/2209.10334

**Cross-Asset und Flüsse:**
- Huth, Abergel: https://arxiv.org/abs/1111.7103 · Budish, Cramton, Shim (Zusammenfassung): https://www.richmondfed.org/publications/research/econ_focus/2015/q3/research_spotlight
- Poutré, Dionne, Yergeau (2024): https://econpapers.repec.org/RePEc:eee:intfor:v:40:y:2024:i:3:p:1002-1021
- Bessembinder et al. (2016): https://econpapers.repec.org/RePEc:eee:jfinec:v:121:y:2016:i:1:p:142-166 · Mou (2011): https://papers.ssrn.com/abstract=1716841
- Tuzun (2013): https://www.federalreserve.gov/pubs/feds/2013/201348/index.html
- Barbon, Beckmeyer, Buraschi, Moerke: https://papers.ssrn.com/abstract=3925725 · Barbon, Buraschi (Gamma Fragility): https://abarbon.com/papers/gamma-fragility
- Baltussen, Da, Lammers, Martens (2021): https://www3.nd.edu/~zda/intramom.pdf
- Golez, Jackwerth (2012): https://ideas.repec.org/a/eee/jfinec/v106y2012i3p566-585.html
- Bogousslavsky, Muravyev (2023): https://ideas.repec.org/a/eee/finmar/v66y2023ics1386418123000502.html
- Harvey, Mazzoleni, Melone (2025): https://econpapers.repec.org/RePEc:nbr:nberwo:33554 · CFA-Blog: https://rpc.cfainstitute.org/blogs/enterprising-investor/2025/rebalancings-hidden-cost-how-predictable-trades-cost-pension-funds-billions · CXO: https://www.cxoadvisory.com/?p=46470
- Etula, Rinne, Suominen, Vaittinen (2020): https://econpapers.repec.org/RePEc:oup:rfinst:v:33:y:2020:i:1:p:75-111.

**Tageszeit und Ereignisse:**
- Boyarchenko, Larsen, Whelan, SR 917: https://www.newyorkfed.org/medialibrary/media/research/staff_reports/sr917.pdf · Liberty Street 2026: https://libertystreeteconomics.newyorkfed.org/2026/07/the-disappearing-overnight-drift/
- Bondarenko, Muravyev (2023): https://www.cambridge.org/core/journals/journal-of-financial-and-quantitative-analysis/article/abs/market-return-around-the-clock-a-puzzle/089E33AC0B4D3B9A02CBA31EDF6505B3
- Kurov et al., ECB WP 1901: https://www.ecb.europa.eu/pub/pdf/scpwps/ecbwp1901.en.pdf · KSSW 2017: https://www.skidmore.edu/economics/documents/KurovSancettaStrasserWolfe-2017PriceDriftBeforeUSMacro.pdf
- Hu, Pan, Wang, Zhu (2022): https://www.mit.edu/~zhuh/HuPanWangZhu_preannouncement.pdf
- Chordia, Green, Kottimukkalur (2018): https://econpapers.repec.org/RePEc:oup:rfinst:v:31:y:2018:i:12:p:4650-4687.
- Gómez-Cram, Grotteria (2022): https://lbsresearch.london.edu/id/eprint/2203/1/SSRN-id3613702.pdf
- Narain, Sangani (2026): https://www.ijcb.org/journal/v22n1/market-impact-fed-communications-role-press-conference
- Acosta, Ajello, Bauer, Loria, Miranda-Agrippino (2026): https://www.frbsf.org/wp-content/uploads/wp2025-30.pdf
- Boguth, Grégoire, Martineau (2019 WP): https://ies.keio.ac.jp/upload/20190716macro_Martineau_abstract-1.pdf
- Kurov, Wolfe, Gilbert (2021): https://ideas.repec.org/a/eee/finlet/v40y2021ics1544612320315956.html
- Wachter, Zhu (Übersicht): https://nber.org/papers/w31923 · Ernst, Gilbert, Hrdlicka: https://aeaweb.org/conference/2022/preliminary/paper/ktNibY2Y

**Breakout, Momentum und Preisniveaus:**
- Zarattini, Aziz, Barbon: https://ideas.repec.org/p/chf/rpseri/rp2497.html · Code: https://concretumgroup.com/python-backtesting-beat-the-market-an-effective-intraday-momentum-strategy-for-the-sp500-etf-spy/
- NQ-Replikation (selbst berichtet): https://in.tradingview.com/script/jiwqijwC-INTRADAY-MOMENTUM-DIGGA-Noise-Area-Breakout/
- Kurth, Eisler, Rej, Bouchaud (2026): https://arxiv.org/abs/2607.01550
- Marshall, Cahan, Cahan (2008), via CXO: https://www.cxoadvisory.com/?p=1253
- Osler, SR 150: https://www.newyorkfed.org/medialibrary/media/research/staff_reports/sr150.pdf
- Holmberg, Lönnbark, Lundström (2013): doi 10.1016/j.frl.2012.09.001 · ORB-Replikation NQ: https://www.mql5.com/en/blogs/post/776235
- Li, Sakkas, Urquhart (2022): https://ideas.repec.org/a/eee/finmar/v57y2022ics138641812100001x.html

---

## 7. Prüfvermerk

- **Was ich nach dem Schreiben geprüft habe:**
  - alle 52 URLs dieses Berichts;
  - die tragenden Zahlen;
  - die Projektaussagen (C02-Regeln und C02X-§6-Wortlaut, Inventar-Einträge, Register).
- **Abgleich gegen:** die Transkripte der vier Recherche-Subagenten, meine eigenen Abrufe sowie `docs/genesis/*` (nur gelesen). Alles war belegt bis auf Folgendes, das ich korrigiert habe:
  - **K2:** Eine nicht belegte Zahl („Releases ohne Drift < 0,05“) ist entfernt.
  - **K5:** „Pre-FOMC schwächer nach 2011“ ist entfernt.
  - **K7:** Der §6-Wortlaut ist korrigiert; dort ist kein Markt genannt.
  - **K1:** Eine erfundene Seltenheitsangabe ist entfernt. Die Ereignisrate ist nach unten korrigiert (Paper: ≈ 32 Abwärts-Bursts pro Jahr über die ganze Sitzung).
  - **K4:** Die Trade-Rate ist auf ≈ 4–7 pro Jahr korrigiert.
  - **Abschnitt 1.4:** Die Variantenzahl ist korrigiert.
- **Neu ergänzt:** Das Inventar führt den Drift-Burst-Mechanismus bereits als getestet (S6 H11, S12 X03 zitieren das Paper). K1 ist deshalb ausdrücklich als dritter, paper-exakter Anlauf markiert.
- Erstellt am 25.12.2026, nur lesend gegenüber Repo und Tickdaten.
- Keine Ergebnisse auf Projektdaten berechnet. Alle Effektgrößen stammen aus den Quellen oder sind als (Rechnung) markiert.

Hindsight: Projektkontext gelesen (Recalls Bank FuturesOrderflowBot), kompakte Übergabe gespeichert | CodeMunch: nicht genutzt (reine Literaturrecherche, kein Code)
