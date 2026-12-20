# WHAT WE ALREADY TRIED – Sperrliste für PROJECT ALPHA IV

Stand 2026-12-15. Nur gelesen (Docs, Code, Artefakte F:\FOB-Alpha). Maschinenlesbar: `research/alpha4/experiments/prior_tried.json`.
Herkunft der Referenzzahlen: [P0_REFERENCE_MAP.md](P0_REFERENCE_MAP.md). Bestehende Inventare, auf denen diese Liste aufbaut:
`docs/alpha/RESEARCH_INVENTORY.md` + `research/alpha/inventory/strategies.json` (120 Varianten, 23 Familien: 98 verworfen, 6 offen,
6 blockiert durch Daten, 5 Referenz, 3 ohne Trades, 2 Kandidat), `docs/alpha/RESEARCH_GAPS.md` + `gaps.json`, Umbenennungs-Sperrliste
`docs/alpha/ALPHA3_TAXONOMY.md` Z. 221–238 (Reparaturen R1–R5 zählen bei Holm zur alten Familie).

## Datenklassen und Datenbasis

| Kürzel | Bedeutung |
|---|---|
| **A** | echte MNQ-Ticks. Vorhanden nur: London 03.12.2026 (≈ 646–660 Tsd. Trades), NY-Fragment 27.11. (14:44–14:55 UTC), 14 Tage im geschützten ATAS-Cache (nicht exportierbar), Live-Recorder ab 12/2026 |
| **B** | MNQ-1m-Kerzen (OHLCV) |
| **B/F** | die **448 Sessions** (London 228 + NY 220, 231 Kalendertage, 02.01.–24.11.2026, Datenversion `a43d6e8dba26ad30`): ATAS-Replay „CandlesAndGeneratedBestPrices“. 1m-OHLC und Bid/Ask-Volumen je Preis und Minute original, Schlussdelta je Minute original; **Reihenfolge innerhalb der Minute erfunden (F)**, Max/Min-Delta je Minute erfunden. Fast alle Läufe nutzen nur Minutenwerte → effektiv Klasse B + Minuten-Footprint |
| **C** | NQ (nie genutzt) · **D** Proxy (z. B. VXN-/Tages-Proxy in ALPHA-004) · **E** Makro/Kalender (fehlte bis ALPHA IV) |
| **F** | generiert/synthetisch: 500-Tick-Bars aus generierten Ticks (NY 26.–30.10.), synthetische Abnahmetests, Monte-Carlo-Pfade |

Gemeinsam für fast alles: **kein Holdout**. Entwicklung 02.01.–31.08., „Schluss/OOS“ 01.09.–24.11. – **beide Hälften sind verbraucht**
(OOS-Fenster seit Strategiesuche V2 geöffnet). NY-Daten enden 18.11.; NY 20.02./19.03. verworfen (450 → 448, siehe P0_REFERENCE_MAP).
Kosten: ältere Läufe 0,39 USD/Seite (Beispielprofil `config/fees/amp-rithmic-mnq.example.json`), ab 21D/Eval30/ALPHA **0,50 USD je Seite
und Kontrakt** + **1 Tick Slippage je Market-Fill** (Einstieg, Stop, Close-out; Limit-Ziel ohne Slippage) = 2,00 USD = 1,0 Pkt Round Trip je MNQ.

## Übersicht aller Richtungen

Legende Status: **REF** Referenz · **VERW** verworfen · **OFFEN** · **BLOCK** blockiert durch Daten. Retest: **JA** nur mit besseren Daten
sinnvoll · **FWD** nur auf neuen Tagen (Forward, vorregistriert) · **NEIN**.

| # | Strategie / ID | Mechanismus | Daten | Parameterraum | n Konfig | Ergebnis (netto, 1 MNQ wenn nicht anders) | Schwachstelle | Status / Grund | Retest |
|---|---|---|---|---|---:|---|---|---|---|
| 1 | `fehlausbruch-delta-v1` (+hvn-ha/hvn/ha, ohne OF) | Stop-Run über 5m-Extrem scheitert, 4RxV-Delta dreht → gefangene Ausbrecher | **A** 1 Session London 03.12. | 4 Filter + 2-Tick-Stress + Paarvergleich | 5 | 10 Tr, +149,20, PF 2,02; ohne 2 beste −33,24; HVN+HA 1 Tr +44,72; HA 4 Tr −39,12 | 10 Trades an 1 Tag, kein OOS, NY ohne Rohstrom | Kandidat ohne Edge-Nachweis, nie fortgesetzt | **JA** (≥ 20 Tick-Sessions, NY-Rohstrom) |
| 2 | Kerzen-Suche V2 A/B/C (`kerzen-*-1r/2r`) | Fehlausbruch / Ausbruch-Rücktest / Trend-Pullback EMA9 | B, 448 | Ziel 1R/2R × 3 Setups × 2 Sessions | 12 | A-1R 4.176 Tr −9.046 (OOS −3.093); C-1R NY IS +1.876 → OOS −549,50; keine erfüllt Auswahlregel | Stop zuerst bei Doppelberührung (Obergrenze ändert nichts) | VERW; **OOS-Fenster verbraucht** | NEIN |
| 3 | OFV `ofv-l5-*` (5m-Level + Delta/HVN/HA) | Fehlausbruch am 1m-Schluss mit OF-Filter | B/F, 448 | 2 Level × 5 Varianten × 1/2 Ticks | 20 | nur Preis 5.168 Tr −4.170 PF 0,95; +Delta −2.538; +HVN −2.469; +HA −1.044 | Filter senken nur Tradezahl, je Trade schlechter | VERW (`ofv-20261204-174125`) | NEIN (Tick-Version = #1) |
| 4 | `or15-preis` (+delta/hvn/ha/kombi) | Sweep eines 15-min-Opening-Range-Extrems | B / B/F, 448 + 3 frische Tage | 5 (Teil von #3) | (5) | Preis 300 Tr +608,50 PF 1,11 (2 Ticks +404), ohne 3 beste Tage negativ; +Delta 46 Tr −583; frisch 2 Tr −30 | Bestwert aus 10, rein IS | VERW | NEIN (FWD zählt als gesehene Zelle) |
| 5 | POI-Momentum `poi-mom-*` | Reaktion an Vor-Session-POC/VAH/VAL/LVN/HVN/VWAP, Setup A/B ± Momentum/Volumen/VWAP | B/F, 448 | POI-Typ × A/B × 5 Einstiege × 2 Exits × Session | **1.628** (Zellen ≥ 30 Tr; Doc nennt auch ≈ 370) | alle POIs 2.626 Tr −5.727 (Trailing −6.883); +Mom+Vol 1.084 Tr +709 (+1 Tick −356); ny-poc 146 Tr +4.117 → V1 | Brutto ≈ 0 vor Kosten | VERW (nur ny-poc lebt als V1) | NEIN |
| 6 | **V1 NY POC Reaction** (`ny-poc-reaction-v1`, `s1-ny-poc`) | Vortags-NY-POC (09:30–12:00) als Reaktionslevel, Setup A Rückeroberung / B Rücktest, Struktur-Stop, 2R | B/F, 448 (426 auswertbar) | eingefroren | 1 (aus 1.628 gewählt) | **142 Tr, +3.880,74 @0,39 / +3.849,50 @0,50**, PF 1,87/1,86, DD 476/482; 2/3 Ticks +3.735/+3.705; ohne 5/10 beste Tage +1.839/+713; Short +3.081, Long +769 | Auswahlbias: Holm/Bonferroni 1,0, Reality Check 0,74; 10 % der Tage = 71 % Gewinn; 153/231 Tage ohne Signal | REF ohne belegten Edge | **FWD** (echte Ticks ändern wenig: 0 Kerzen mit Stop+Ziel) |
| 7 | V1-Ableger (exit-trailing, time-opp, atr-stop, regime-sideways, limit-entry, daycontrol-alt) | Exit-/Stop-/Regime-/Einstiegsvarianten auf V1 | B/F, 448 | je 1 | ≈ 10 | Trailing +4.423 (DD 890, OFFEN); ATR-Stop +1.612; Seitwärts 19 Tr −46; Limit 103 Tr +940,50; daycontrol-alt 111 Tr +3.340,50 | nachträglich | VERW außer Trailing (OFFEN, nur FWD) | FWD |
| 8 | Andere Profil-Level mit V1-Logik (`s1-ny-vah/val`, `s1-london-poc/vah/val`) | gleiche Reaktion an anderen Levels | B/F, 448 | 5 | 5 | −214 / −373 / −980 / −1.564 / −886 | – | VERW | NEIN |
| 9 | Smart POI Scalper A–E (`spoi-*`) + Score | Konfluenz-Zonen: Absorption-Reversal, Sweep, Pullback, Breakout-Retest, LVN; B1–B9 | B/F, 448 | Strategie × Variante × Exit A–D | **260** | Basis A 10.887 Tr −21.267 … E 517 Tr −884; 35/260 positiv mit wenig Trades; beste 103 Tr +491, ohne 5 beste Tage −253; Score ρ 0,002 | Brutto −0,08…−0,47 je Trade vs. Kosten 1,66 | VERW (Holm 1, RC 0,9998) | NEIN |
| 10 | MNQ Orderflow Scalper S1–S6 + Kombi (`scalp-*`) | Sweep+Absorption, Momentum-Ausbruch, VWAP-Pullback, HVN+HA, LVN+Delta, 5m-Retest | B/F, 448 | 7 × 5 Managementpläne | **35** | Kombi 3.765 Tr −7.917 PF 0,87; alle negativ außer S1+Zeitausstieg (+15, 26 Tr) | S1-Absorptionsschwelle tritt kaum auf | VERW (Holm/BH/RC 1) | NEIN |
| 11 | Smart Orderflow V2 / Adaptive POI Trader (`v2-*`) | Regime-Router → S1 Profil-Level, S2 Absorption-Trap, S3 Trend-Continuation, S4 Breakout-Acceptance | B/F, 448 | 22 primär + ≈ 10 Sensitivitäten | **22** | S2 −438…−1.705; S3-Retest +547 (2 Ticks −259); S4 bis −4.713; Router −1.237; Portfolio +1.619 (nur dank V1; 3 Ticks −476) | Regime-Hypothese widerlegt | VERW | NEIN |
| 12 | Tagesmanagement DTM D1–D10, ST1 | Sperre neuer Einstiege nach realisierten Tagesergebnissen | B/F, 448 (`dtm-20261206-233916`) | 11 Regeln × 7 Konfig + 64 Setup-Qualitäts-Tests | **77 (+64)** | 0/77 signifikant (min Holm 0,246); nur D9 (−2R) +159,68 | Effekte an 2–20 Tagen | VERW (D9 OFFEN) | NEIN (Stichprobe, nicht Auflösung) |
| 13 | Confluence Scalper V1 (`confluence-h2/h3`) | POI + ≥ 2/3 aus Absorption, Delta/CVD-Divergenz, 4RxV-Gegenreaktion, Aggressoren ohne Fortschritt | Spur H B/F 448; Spur T **A** 03.12. | H2/H3 × Exit E1–E5 | **10** (+ 10 Kontogrößen) | H2 597 Tr, E2 −991 (2/3 Ticks −1.288/−1.743), p 0,90–0,997; H3 7 Tr +53,50; Spur T 13 Signale +39 | Trefferquote schon brutto unter Gewinnschwelle; Bedingung C auf 1m nie auswertbar | Spur H VERW | **JA** (4-aus-ABCD nur auf Ticks, ≥ 20 Tick-Sessions) |
| 14 | POI-Pullback PP1 (`pp1-baseline`, `pp1-main`) – Nutzer-Setup | POI → 1–3 Gegenkerzen → Bruch mit Delta-Flip + HA-Marker | Pfad M B/F 448; Pfad T **A** 03.12. | 2 Modelle × 2 Pfade × 1/2 Ticks | ≈ 4 | M: Baseline 6.614 Tr −14.726; Haupt 189 Tr −1.191; T: 1 Bruch | 1m-Gegenkerzen ≠ 4RxV-Gegenkerzen (Stop 3–4× zu groß) | 1m-Näherung VERW, Original BLOCK | **JA** (4RxV-Ticks, mehrere Wochen) |
| 15 | Proof Momentum / Fade / DeltaFlow (500-Tick-Bars) | Bar-Richtung folgen / gegen / Bar-Delta > ±30 | **F** NY 26.–30.10. (4,75 Mio. generierte Ticks) + 17.11. | 3 × 5 Tage + 1 | 3 (16 Läufe) | Momentum 3.731 Tr −45.565; DeltaFlow −15.337; Fade +32.283 | Bars aus erfundener Intra-Minuten-Reihenfolge; Fade = Spiegel von Momentum → **wahrscheinlich Generator-Artefakt** | technisch; Fade „OFFEN“ | **JA** (nur Fade als Widerlegung auf A) |
| 16 | Engine-Referenzen SMA-Crossover / Donchian / ORB-Klasse | Engine-Prüfung | MES (Sierra) | – | 2 | SMA −524,78, DD 536 | keine Forschung | nur Technik | NEIN |
| 17 | LucidFlex-50K-Simulation LF50K A/B (A = V1, B = V1+D9) | jeder Börsentag = neues Eval-Konto | B/F, 231 Starts (`lucid-20261207-000539`) | 2 × 1–5 MNQ × 1/2/3 Ticks × Prüfmodus | **60** (13.860 Konten) | A·3 MNQ 184/231 bestanden (0 verloren, Horizont bis Datenende); A·4 offen 151/55 verloren; B·4 206/0; 1 MNQ zahlt nie aus | Starts überlappen | beschreibend | NEIN |
| 18 | LucidFlex Intelligent Trader LTR (C0–C4, R0–R4, P0–P3, Stress, MC) | Risiko-/Consistency-/Auszahlungsregeln auf denselben Signalen | B/F + MC (F) (`ltr-20261207-010658`) | 27 Szenarien; MC 3 × 5 × 10.000 | **27** | 14 Tage fast nie (A·5 9/223); R1–R4 0 Verluste, langsamer; P0 16 Verluste nach Auszahlung, P1 0 | wenige Signale | keine Empfehlung | NEIN |
| 19 | OIP-P / OIP-Δ (21D, Modelle M1–M4) | Opening-Impulse-Pullback: 15-min-Range, 5m-Schluss jenseits Range+VWAP, erster gehaltener Rücklauf (Δ-Variante mit Delta-Flip) | B/F, 448 (`l21-20261207-031238`) | 4 Modelle × 3/1 MNQ × 1/2/3 Ticks | ≈ 24 | OIP-P 34 Signale, OIP-Δ 13 (13 Tr +855, ohne 5 beste −437); Tag 21 M3 4/183; Tag 30 M3 13/165; M4 fortl. +3.728,50 | Fallsammlung, Signalarmut | „Ziel verfehlt“; OIP-P lebt in B/R0 | NEIN |
| 20 | Adaptive Trader V3 (A/B/C × D0–D5 + ALT) | Gewinnstopp erst nach ≥ 2 Trades | B/F, 448 (`lv3-20261207-043012`) | 18 + ALT (+Stress = 21) | **21** | A-D0 3.849,50; D1 +161; D2 −594; C-D1 +1.016 (p 0,07, Holm 1); 0 verlorene Konten | 180/183 Fenster „zu wenige Signale“ | VERW (Holm über 17 = 1) | NEIN |
| 21 | EVAL30 A/B × R0/R1/R2 (Flex + Pro) | Größe: 3 MNQ fest vs. Budget 300/450 USD je Trade | B/F, 165 Starts (`e30-20261210-192233`) | 6 × 2 Produkte × 1/2 Ticks | **24** | Flex Tag 30: **B/R0 15/165**, A/R0 9, B/R2 47 (42 blockiert; 2 Ticks 18 verloren), A/R2 40 (17 verloren); Pro B/R0 32 | B/R0-Zusatzpässe 100 % am 20.10./31.07. | B/R0 Kandidat (→ REF), R1/R2 VERW | NEIN |
| 22 | **B/R0 = P0** (V1 + OIP-P, 3 MNQ, LucidFlex 50K) | V1 + OIP-P nur vor dem ersten V1-Einstieg des Tages | B/F, 448 / 165 / 129 Starts | eingefroren | 1 | **172 Tr, +4.386 (1 Tick) / +4.232 (2 Ticks)**, PF 1,758, DD 785,50; Konten Tag 30 15/165, Tag 60 81/165, fair60 59/129 (2 Ticks 51/129) | 66 Nachpässe an 3 Tagen (20.10., 31.07., 25.06.); DSR 0,05 bei N 15.826; Einstieg +1 min → bis 36 verlorene Konten | REF, BEHALTEN; Forward seit 13.12., **0 Forward-Tage** | **FWD** |
| 23 | E60 (EVAL30-Konten bis Tag 60) | Horizont-Verlängerung, kein neues Konto | B/F, 165/129 (`e60-20261211-011303`) | 6 Modelle × 1/2 Ticks | 12 | B/R0 81/165 (fair 59/129), 2 Ticks 73 (51); A/R0 60 (40); B/R2 74, davon 54 blockiert | 3 Tage tragen | REF-Stand | NEIN |
| 24 | H14 H1–H4 (je a/b/c) + Größen S1/S2 | H1 Preisfortschritt je Delta, H2 Akzeptanz außerhalb Vortages-VA, H3 Kompression+Rücktest, H4 gescheiterter Gegenimpuls | B/F, 448; Konten ab 01.04. | Perzentile aus 20 Vorsessions, Walk-Forward Apr–Nov | **12** (+2 Größen) | 0/8 Monate freigegeben; H1a 259 Tr −324; H3c −2.667; H4b 3 Tr +57,50; V1 und B/R0 in 14 Tagen 0/155 | R ≤ 25 Pkt → H1 in NY kaum beurteilt | VERW „Stopp“ | teilweise JA (Merkmale mit Tick-Reihenfolge waren „nicht auswertbar“) |
| 25 | X30 (A/B × E0/E1/E2 × F3/F5/R300/R450/R600 × D0/D450/D600/D900) | Ausstieg, Größe, eigener Tagesstopp | B/F; Dev 87 / Prüfung 57 Starts (`x30-20261210-225100`) | 2 × 3 × 5 × 4 | **120** | gewählt A-E0-R450-D600: Prüfung 19 Pässe @1 Tick (B/R0 13), 7 @2 Ticks (B/R0 13); B/R2+D600 48/0/28 | Vorteil nur bei 1 Tick | VERW; persönl. Tagesstopp OFFEN | NEIN |
| 26 | LIM (Limit an Triggerlinie statt Market) | passiver Einstieg spart Slippage | B/F (`lim-20261211-004427`) | 2 Fill-Behandlungen | 2 | Limit 103 Tr +940,50 vs. Market 142 Tr +3.849,50; −19,85 USD je Signal; 29/39 ungefüllte wären Gewinner; Konten Tag 30 0 statt 9 | Adverse Selection | VERW „kein zweiter Versuch“ | eher NEIN (Queue-Daten ändern Adverse Selection kaum) |
| 27 | Rauschband NA (Zarattini/Aziz/Barbon 2024) + K1/K2 | Ausbruch aus tageszeitabhängigem 14-Tage-Band | B/F, NY 206 Tage | VM = 1 eingefroren | 3 | 161 Signale +1.741,50 / +1.580,50; ohne 3 beste Tage −847,50; B/R0+NA Tag 60 86 Pässe, aber 37 verloren | NY endet 12:00 statt 16:00, keine Gap-Anpassung | VERW (Stufe 1) | **JA** (voller RTH-Tag bis 16:00 + Gap) |
| 28 | AMT M1–M3 (je a/b/c) | M1 London-Inventar-Korrektur, M2 Rückkehr ins VWAP±2σ-Band, M3 POC-Wanderung | B/F, 448 / 165 Starts (`e60-20261213-001741`) | eingefroren, R2T30, R ≤ 25 Pkt | 9 (+6 Kontomodelle) | M1 0 Trades (Stops > 25 Pkt); M2a 739 Tr −2.251; M3a 487 Tr −3.319; B/R0+M2 Tag 60 61 statt 81 | London als Overnight-Ersatz | VERW | **M1 JA** (echte Globex-Nacht), M2/M3 NEIN |
| 29 | MONEY / CASHFLOW (Auszahlung P0, Varianten A/B/C, Flex vs. Pro) | Auszahlungspolitik | B/F, 165 Starts; 15 Funded-Starttage | ≈ 4 + ≈ 18 | ≈ 22 | ab Eval-Start Median 0 USD bis Tag 90, Tag 120 504,90; 2 Monate ≥ 1.400: 0 Konten; Flex C Tag 120 Mittel 2.481 | 148 Funded-Konten an 15 Tagen | beschreibend | NEIN |
| 30 | ALPHA-001 Long vs. Short | Richtungsfilter | B/F, 448 | {V1, OIP-P, B/R0} × Richtung × Session × Slippage | **54** | B/R0 S 86 Tr +4.553, L 87 Tr +300; Holm 0/9 (min 0,09) | nachträglich, 1 Jahr | kein Kandidat → P1 | FWD |
| 31 | ALPHA-002 Stop-/Ziel-Fläche | Stop strukturell/fest 12–200 Ticks/ATR 0,5–3 × Ziel 0,5–5R/fest/ohne | B/F, 448 | 600 Zellen × 9 Gruppen | **5.415** | B/R0 3×ATR/2,5R 130 Tr +4.432 (Training schlechter); RC p 0,064, PBO 0,13, DSR ≈ 0 | MFE 1,32R vs. realisiert 0,26R | Hypothese, nicht belastbar | FWD |
| 32 | ALPHA-003 Positionsgröße Lucid | fest 1–20 MNQ / R1 100–1.000 USD × Flex/Flex-ohne-DLL/Pro | B/F, 129 fair60 | 2 × 3 × 21 × 2 | **252** | B/R0 Flex R1-500 68 vs. 59 (2. Hälfte schlechter); Pro 15 MNQ 80 vs. 63 | ≈ 8 unabhängige Fälle | VERW, B/R0 bleibt 3 MNQ | NEIN |
| 33 | ALPHA-004 37 Literatur-Mechanismen M01–M37 | siehe Abschnitt unten | B/F, 448 (+D/E-Proxys) | feste Schwellen, kein Grid | **27** Versuche (21 Familientests) | 0 bestätigt; 16 VERW, 2 Hinweis roh (M22 p 0,031, Holm 0,64; M12), 12 BLOCK, 7 nicht getestet | – | VERW | siehe unten |
| 34 | ALPHA-006 Funded-Monte-Carlo | beschreibend | F (MC) | 10 × 4.000 Pfade | 10 | B/R0 Flex Funded-Median Tag 120 1.935 USD; Monate ≥ 1.400 USD 16,7 % | – | beschreibend | NEIN |
| 35 | ALPHA-007 46 Indikatoren F01–F46 | Rank-IC gegen Forward-Rendite 5/15/30 min | B/F, 448 | 46 × 3 × 2 Sessions | **270** | 12 roh p < 0,05 (Zufall ≈ 14), 0 nach Holm/BH; max \|IC\| 0,050; OF-ICs 0,01–0,02 | nach 1 Pkt Kosten nicht handelbar | VERW | nur neue kausale Größe (Intra-Minute) auf A |
| 36 | ALPHA-008 breite LHS-Suche | Familie × Session × Richtung × Stop × Ziel × BE × Zeitlimit × max Trades/Tag | B/F, 448 | LHS | **10.003** | 6.978/10.000 netto positiv; Auswahl Training 2.068 → Prüfhälfte 179; RC p 0,079, PBO 0,18, DSR 0,07; Bester: B/R0 NY-only 2,5×ATR 4,95R BE 1,25R max 1/Tag (SPA p 0,125) | Datenschnüffelei | kein Kandidat; **„NY-only + ATR-Stop“ = Wiederholung** | NEIN |
| 37 | ALPHA2-PAIR-01 P0–P5 | Richtungsfilter / Lockerung OIP-Sperre | B/F, 165/129 (`F:\FOB-Alpha\runs\ALPHA2-PAIR-01`) | 6 × 2 Kosten × 3 Datenstände | **36** | P0 172/+4.386; P1 Short 86/+4.553, fair60 61/61; P2 Long 87/+300, 0/0; P3 174/+4.777, 55/49; P4 = P5 173/+4.853, 59/51 | P1-Vorteil Mai–Juli, ab Sep P0 besser | P0 REF, P1 „unklar“ → Shadow, P2–P5 VERW | P1 FWD |
| 38 | ALPHA2-LIT-01 Montagmorgen-Short (Harris 1986) + N02–N07 | Wochentagseffekt | B, 220 NY | 1 | 1 | n 42 vs. 178, D −30,98 Pkt, p 0,876 | Teststärke | VERW; N02–N07 nie gerechnet | N02/N05/N06 nur mit Mehrjahres-Historie (C/E) |
| 39 | ALPHA3-MECH-01 K1–K5 | Volumen×Autokorrelation, seitengetr. Kyle-λ, Efficiency-Ratio, unfertige Auktion, signierte Semivarianz | B/F, 437 saubere Sessions | 5 Tests | 5 | alle VERW; knappster K4 +7,0 pp, p 0,031, Holm 0,154; K5 ≈ ret30 (ρ 0,76) | – | VERW | K4 nur FWD; K2-OFI braucht L1 |
| 40 | ALPHA3-ML-01 Meta-Labeling (Logit, ENet, GBM, RF) + Diag | Filter auf P0-Trades | B/F, 130 Trades / 80 Tage | 4 Modelle (+ 20 Seeds × 4 Korrekturen) | 4 (+≈ 80 Diag) | AUC 0,44–0,47; kein Modell schlägt ungefiltert (1.669) | 5,7 Gewinner je Merkmal | DATEN FEHLEN | **JA** bei 250–450 Trades (längere Historie) |
| 41 | ALPHA3-ROBUST/STATS (170 Stresskennungen) | Robustheit P0/P1 | B/F | 170 | 170 (Stress, keine Suche) | SPA p 0,125, White RC 0,080; DSR 0,00 (N 15.412); PBO 0,46/0,31; Walk-Forward 3.564 vs. immer P0 3.906 | – | P0 bleibt | – |
| 42 | Personalisierte 4RxV-/Heavy-Absorption-Kette | POI → Absorption → Delta-Flip auf 4RxV | **A** fehlt (D:\FOB-Ticks leer) | – | 0 | nie gerechnet (außer Näherungen #13/#14) | – | BLOCK | **JA – Kernkandidat für Klasse A** |
| 43 | Forward B/R0 (+ Shadow P0/P1) | Validierung | **A** live | fest | 1 | 0 auswertbare Forward-Tage (Stand 15.12.) | NY-Vortagsprofil fehlt, PC aus, `FOB_SHADOW_FORWARD_DIR` nicht gesetzt | läuft nicht | ist der Retest |

## Details je Familie (Docs → Code)

Pfade relativ zu `A:\Projects\FOB-alpha4`. `S.` = `src/TradingBot.DevDashboard/Services/Research/OrderflowV2Service.`

- **Fehlausbruch-Tick (#1):** `docs/STRATEGY_V1_FREEZE.md`, `STRATEGY_V1_RESULTS.md`, `SETUP_BACKTEST_2026-12-02.md` → `src/TradingBot.Application/MarketState/Setups/FailedBreakoutDeltaSetup.cs`, `SetupBacktest.cs`, `src/TradingBot.DevDashboard/Services/Mtf/MtfRunService.cs`. Einzige echt tick-native Regel.
- **Kerzen V2 / OFV / OR15 (#2–4):** `docs/STRATEGY_RESEARCH_V2_FREEZE.md`, `_RESULTS.md`, `ORDERFLOW_1M_VARIANTS.md`, `OR15_FRESH_DAYS_FREEZE.md` → `src/TradingBot.Application/Strategies/Research/SessionCandleSetupStrategy.cs`, `CandleStrategyCatalog.cs`, `OrderflowCandleStrategy.cs`; Services `StrategySearchService.cs`, `OrderflowVariantService.cs`. Endpoints `/api/backtest/strategy-search`, `/orderflow-variants`.
- **POI-Momentum / V1 (#5–8):** `docs/POI_MOMENTUM_RULES.md`, `NY_POC_REACTION_V1.md`, `SMART_ORDERFLOW_V2_RESULTS.md` → `Strategies/Research/PoiMomentum.cs`, `NyPocReactionV1.cs`, `src/TradingBot.Backtesting/Ohlc/PoiTradeSimulator.cs`, Services `PoiMomentumService.cs`, `NyPocV1Service.cs`, `NyPocAnalytics.cs`; Alpha-Engine `src/TradingBot.Alpha/`. Achtung: V1 ist der POC des Fensters 09:30–12:00 ET; ein RTH-/Volltags-POC wäre eine **neue** Variante.
- **Smart POI / Scalper / V2 (#9–11):** `docs/SMART_POI_RULES.md`, `SCALPER_RULES.md`, `SMART_ORDERFLOW_V2_RULES.md` + `_RESULTS.md` → `Strategies/Research/SmartPoi/SmartPoiEngine.cs`, `ScalpDetector.cs`, `OrderflowV2/{MarketRegimeEngine,OrderflowV2Engine}.cs`, `Backtesting/Ohlc/{SmartPoiSimulator,ScalpTradeSimulator,OrderflowV2Simulator}.cs`.
- **DTM (#12):** `docs/DAILY_TRADE_MANAGEMENT_RULES.md` Z. 79–120, `_RESULTS.md` → `Backtesting/Ohlc/DailyTradeManagement.cs`, `S.Daily.cs`, Endpoint `POST /api/backtest/ofv2/daily/run`.
- **Confluence / PP1 (#13–14):** `docs/CONFLUENCE_SCALPER_V1_FREEZE.md`, `_RESULTS.md`, `POI_PULLBACK_V1_RULES/RESULTS/DIAGNOSE.md` → `Strategies/Research/Confluence/ConfluenceScalperV1.cs`, `Backtesting/Ohlc/ConfluenceExitSim.cs`, `S.Confluence.cs`, `Strategies/Research/PoiPullback/*`, `S.PoiPullback.cs`, `config/strategies/confluence-scalper-v1.json`.
- **Proof-Läufe (#15):** `docs/MNQ_NEWYORK_20261026_30_RUNS.md`, `LONDON_NEW_YORK.md` → `src/TradingBot.Application/Strategies/OrderFlow/MultiStrategyProofStrategies.cs`, `src/TradingBot.Research/Orderflow/*`, `src/TradingBot.OrderflowRun/Program.cs`.
- **Lucid-Familie (#17–29):** `docs/LUCIDFLEX_50K_*`, `LUCIDFLEX_INTELLIGENT_TRADER.md`, `LUCID_21D_*`, `LUCID_V3_*`, `LUCID_EVAL30_*`, `LUCID_E60_*`, `LUCID_H14_*`, `LUCID_X30_*`, `LUCID_LIMIT_*`, `LUCID_MONEY_*`, `LUCID_CASHFLOW_*`, `LUCID_FLEX_VS_PRO.md`, `LUCID_FORWARD_REGISTER.md`, `AMT_IDEAS_*`, `EVAL_SEARCH_2026-12-11.md` → `Backtesting/PropFirm/{LucidFlexSimulator,LucidTraderEngine,LtDayControl,LucidV3Analytics}.cs`, `S.{Lucid,LucidTrader,Lucid21,LucidV3,Eval30,Eval60,H14,X30,Limit,Noise,Amt,Money,Cashflow,Forward,Br0}.cs`, `Strategies/Research/{OpeningImpulsePullback,MarketBehaviorH14,NoiseArea,AuctionIdeas,Br0Core}.cs`, `config/propfirms/*.json`. Endpoints `src/TradingBot.DevDashboard/Program.cs` Z. 738–942 (`/api/backtest/ofv2/{daily,lucid,trader,l21,v3,e30,h14,x30,lim,e60,e60/na,e60/amt,money,cashflow}/run`). Run-Artefakte: `F:\FOB-Alpha\reference\lucid-eval30-runs`, `lucid-eval60-runs`, `lucid-money-runs`.
- **ALPHA I–III (#30–42):** `docs/alpha/PROJECT_ALPHA.md` Z. 48–54, `EVALUATION_RESULTS.md`, `FUNDED_RESULTS.md`, `OPTIMIZER.md`, `ALPHA-004_MECHANISMS.md`, `INDICATOR_CATALOG.md`, `ALPHA2_PAIR_REGISTER.md`, `ALPHA2_RESULTS.md`, `ALPHA2_LITERATURE.md`, `ALPHA3_*.md` → `src/TradingBot.AlphaLab/{Studies,StudyAnalyses,Pair,Cash,Money,Robust,Optimizer}.cs`, `src/TradingBot.Alpha/*`, `research/alpha/{infocontent,mech,ml,robust,money,crossval}/*.py`. Läufe: `F:\FOB-Alpha\runs\<ID>\{prereg.json,report.json,…}`, Registry `F:\FOB-Alpha\alpha.db`.

### Namensgleichheiten (Hauptgefahr für Doppeltests)

- **P0** = (a) Strategie B/R0 (ALPHA2) **und** (b) Auszahlungsregel „frühestmöglich“ (LTR/MONEY). B/R0-Konten laufen mit Auszahlungsregel P0.
- **R0–R4** im Intelligent Trader ≠ **R1/R2** in Eval30/X30/E60 (Budget 300/450 USD). **D1–D10** (DTM) ≠ **D0–D5** (V3) ≠ **D450/D600/D900** (X30-Tagesstopp USD).
- **M1–M4** (21D-Modelle) ≠ **M1–M3** (AMT-Mechanismen) ≠ **M01–M37** (ALPHA-004). **S1–S4** (DTM-Strategien) ≠ **S1/S2** (H14-Größen) ≠ **S1–S6** (Scalper).
- **A/B** wechselt je Studie (LF50K B = V1+D9; V3 B = V1+OIP-P; ab EVAL30 B = V1+OIP-P). **B/R0 ≠ 21D-M3 ≠ V3-B-D0** (V3-B-D0 = P3 = 4.777 USD).
- Umbenennungen laut Taxonomie: Squeeze/NR7 = H3/rv_ratio; IB-Breakout = OIP/OR15; Stop-Run = Fehlausbruch; Effort-vs-Result = H1/M07; LVN-Magnet = M25; VWAP-Reversion = AMT-M2/M34; ORB = M17/OIP/OR15; Noise-Band = NA/M18.

## Verbrauchte Freiheitsgrade (Multiple-Testing)

Dokumentierte Zahlen: **N = 15.826** (DSR B/R0 0,0535, `docs/alpha/ALPHA-004_MECHANISMS.md` Z. 12, `ALPHA3_TAXONOMY.md` Z. 21) bzw.
**15.406/15.412** Registry-Versuche (≥ 5 Tradetage, `ALPHA3_ROBUSTNESS.md` Z. 16–18, DSR 0,00). Die beiden Zählungen sind nicht abgeglichen.

Eigene Vollzählung aller Konfigurationen, die auf den 448/450 Sessions gerechnet wurden (geschätzt, wo markiert):

| Block | Konfigurationen |
|---|---:|
| Vor ALPHA: POI-Momentum 1.628 + Smart POI 260 + Scalper 35 + OFV/OR15 20 + V2 22 (= Bonferroni-Basis 1.965) | 1.965 |
| Kerzen V2 12 + DTM 77 + Setup-Qualität 64 + Confluence 10 + PP1 ≈ 4 + V1-Ableger ≈ 10 | ≈ 177 |
| Lucid: LF50K 60 + LTR 27 + 21D ≈ 24 + V3 21 + EVAL30 24 + E60 12 + NA 3 + H14 14 + X30 120 + LIM 2 + AMT 15 | ≈ 322 |
| ALPHA: 001 54 + 002 5.415 + 003 252 + 004 27 + 007 270 + 008 10.003 + PAIR 36 + LIT-01 1 + K1–K5 5 + ML 4 | 16.067 |
| **Summe Strategie-/Signalkonfigurationen** | **≈ 18.530** |
| zusätzlich beschreibend/Stress (MONEY/CASHFLOW ≈ 22, ALPHA-006 10, ROBUST 170, ML-Diag ≈ 80) | ≈ 280 |

**Empfehlung für ALPHA IV:** für DSR/Reality-Check auf den 448 Sessions **N ≥ 18.500** ansetzen (konservativ; Untergrenze dokumentiert
15.826). Die Versuche sind stark korreliert (effektiv nur ≈ 8–15 unabhängige Markttage-Cluster tragen die Ergebnisse), aber ohne
belastbare Schätzung der effektiven Anzahl gilt die Rohzahl. Nicht auf den 448 Sessions (separat): Tick-Läufe auf 03.12. (#1, #13-T, #14-T,
≈ 10), Proof auf F500 (16 Läufe), MC-Pfade.

## Bereits verworfene Tages-/Risiko-Regeln

Basis wenn nicht anders: V1, 1 MNQ, 1 Tick, 0,39 USD/Seite, D0 = 142 Tr / 3.880,74 USD (`docs/DAILY_TRADE_MANAGEMENT_RESULTS.md` Z. 28–39).

| Regel | Inhalt | Δ Netto vs. D0 | Status |
|---|---|---:|---|
| DTM-D1 | max. 2 Trades/Tag | −600,60 | VERW |
| DTM-D2 | max. 3 Trades/Tag | −222,20 | VERW |
| DTM-D3 | max. 2 Trades/Session | −358,24 | VERW |
| DTM-D4 | 2 Gewinner in Folge → Schluss | −65,32 | VERW |
| DTM-D5 | ≥ 2 Trades und +2R → Schluss | −3,32 | VERW |
| DTM-D6 / D7 | +2R / +3R → Schluss | −67,70 / −52,04 | VERW |
| DTM-D8 | 2 Verluste in Folge → Schluss | −168,64 | VERW |
| DTM-D9 | Tagesnetto ≤ −2R → Schluss | +159,68 (DD −93), Holm 1 | OFFEN (nur FWD) |
| DTM-D10 | +2R-Hoch, dann −1R Rückgang | +61,56 (2–3 Tage) | VERW |
| ST1 | D2 ∪ D4 ∪ D8 ∪ D5 ∪ D9 | −7,84; Portfolio +1.619 → −43,70 | VERW |
| NY auslassen nach profitabler London-Session | – | −514 (V1), −1.921 (Portfolio) | VERW |
| V3-D1…D5, ALT | Gewinnstopp nach ≥ 2 Trades, +1,5R, +2R; Pauschal 2/Tag + D9 | D1 +161, D2 −594, D3 −2, D4 −89,50, D5 −65,50, ALT −509; Holm 1 | VERW |
| 21D-Steuerung | max. 2/Tag + D9 + Ergänzung nur ohne V1 | kostet 31 Trades / 509 USD | VERW |
| LTR C1–C4 | Consistency-Bremsen (2 Gewinner, +1.000, +600, ≥ 2 Trades und Tag im Plus) | langsamer; C4 46 verlorene Evals | VERW |
| LTR R1–R4 | Budget 150/250/400, halbes Budget bei weitem Stop / ab 500 DD, ≤ 25 % Grenzabstand | 0 Verluste, aber langsamer | VERW |
| LTR P0–P3 | Auszahlung frühestmöglich / 1.000 Restabstand / 750 Puffer / alle 10 Tage | P0 16 Verluste nach Auszahlung | beschreibend |
| EVAL30/E60 R1-300, R2-450 | Budget je Trade | 27–55 blockierte Konten, 17–18 Verluste an einem Tag | VERW |
| X30 E1/E2, F3/F5/R300/R450/R600, D450/D600/D900 | Trailing ab 1R, 30-min-Zeitausstieg, Größen, eigener Tagesstopp | Vorteil nur bei 1 Tick | VERW; D600 auf B/R2 OFFEN |
| H14 S1/S2 | 300 USD je Trade / 5 MNQ | 0 Pässe | VERW |
| ALPHA-003 | fest 1–20 MNQ, R1 100–1.000 USD | B/R0 R1-500 und Pro 15 MNQ VERW | VERW |
| ALPHA-008 | max. 1/2 Trades/Tag, Break-even, Zeitlimit (im LHS-Raum) | kein Kandidat | VERW |
| ALPHA2 P3–P5 | Lockerung der OIP-Sperre nach V1 | P3 weniger Pässe, P4 = P5 ≈ P0 | VERW |
| M11, M12, M13, M14 | Vol-normierte Stops, Drawdown-Floor-Sizing, Vol-managed Sizing, Momentum-abhängiger Stop | Null bzw. rein mechanisch | VERW |
| M29 | Makro-Fenster 09:58–10:15 als Filter | – | BLOCK (Kalender) |
| LIM | Limit- statt Market-Einstieg | −19,85 USD je Signal | VERW |

## Bereits verworfene Literatur-Mechanismen (ALPHA-004: 37)

Quelle `docs/alpha/ALPHA-004_MECHANISMS.md`, Code `research/alpha/infocontent/alpha004_spec.py` (TESTS Z. 36–140, BLOCKED Z. 156–168),
`alpha004_mechanisms.py`; Läufe `F:\FOB-Alpha\runs\ALPHA-004\`. Kein Grid (feste Schwellen aus `research/alpha/papers/mechanisms.json`),
Holm über 21 Familientests (27 Versuche), Day-Block-Bootstrap B 10.000, Kosten 1,0 Pkt RT. Holm-p = 1,000 außer M22.

| Id | Mechanismus (Quelle) | Ergebnis | Urteil | Retest mit besseren Daten? |
|---|---|---|---|---|
| M01 | Round-number stop cascade (Osler) | n 668, −1,18 Pkt, p 0,66 | VERW | nein |
| M02 | Round-number TP-Reversal (Osler, Kavajecz) | n 324, −6,34 Pkt | VERW | nein |
| M03 | λ-konditioniertes Früh-Momentum | n 79, Treffer 43 % | VERW | nein |
| M04 | Europa-Open-Drift (Boyarchenko) | +3,48 Pkt p 0,26; T2 −16,6 | VERW | nein |
| M05 | London→NY-Momentum | Treffer 46 % | VERW | nein |
| M06 | VPIN → Volatilität (Easley) | Gegenrichtung t −4,6 | VERW | bedingt (Trade-Buckets), Effekt negativ |
| M07 | Impact-Residuum-Fortsetzung (Cont, Hasbrouck) | −4,33 Pkt, t −2,01 (Gegenrichtung) | VERW | nein |
| M08 | Post-Release-Umkehr 10:00 ET | – | BLOCK | ja mit Kalender (E) |
| M09 | RVOL-Regime Opening (Zarattini) | n 2 / 22 (entartet) | VERW | nein |
| M10 | Same-Slot-Periodizität (Heston) | t −2,93 (Gegenrichtung) | VERW | nein |
| M11 | Tageszeit-Vol-Normierung der Stops | p 0,105 | VERW | nein |
| M12 | Drawdown-Floor-Sizing (Grossman) | mechanisch, kein Alpha | Hinweis | nein |
| M13 | Vol-managed Sizing (Moreira) | ΔSharpe −0,27, p 0,75 | VERW | nein |
| M14 | Stop-Wert braucht Momentum (Kaminski) | +0,08 USD, p 0,49 | VERW | nein |
| M15 | PBO/DSR/SPA | DSR 0,054 (N 15.826) | BLOCK/gerechnet | – |
| M16 | Post-Publication-Decay | – | BLOCK | nein |
| M17 | ORB / Opening Drive | Verweis OIP/OR15/V2 | nicht getestet (früher VERW) | nein |
| M18 | Noise-Band-Momentum | Verweis NA | nicht getestet | ja nur mit RTH bis 16:00 (= NA) |
| M19 | VWAP-Trendzustand | Verweis VWAP-POI, AMT-M2 | nicht getestet | nein |
| M20 | Dealer-Gamma | Optionsdaten fehlen | BLOCK | nur mit Optionsdaten |
| M21 | FOMC-Zyklus (Cieslak) | – | BLOCK | ja mit Kalender (E) |
| M22 | Turn-of-Month | +76,5 Pkt, p 0,031, Holm 0,64 | Hinweis roh | ja mit längerer Historie (C/E), vorregistriert |
| M23 | End-of-Day-Momentum | NY endet 12:00 | BLOCK | ja mit vollem RTH-Tag |
| M24 | High Open reverses | Verweis | nicht getestet | nein |
| M25 | Liquidity-Void-Revisit | 88 % vs. 90 %, p 0,87 | VERW | nein |
| M26 | Hidden Liquidity / Absorption | Verweis Absorptionsstudien | nicht getestet | ja (Intra-Minute/DOM) nur mit neuer kausaler Größe |
| M27 | S/R als Tiefe | DOM fehlt | nicht getestet | nur mit DOM |
| M28 | PIN (Easley 1996) | Aggressor je Trade fehlt | BLOCK | **ja** (A) |
| M29 | Makro-Fenster als Risikofilter | – | BLOCK | ja mit Kalender |
| M30 | Monats-TSMOM | Historie zu kurz | BLOCK | nur mit Mehrjahres-Historie |
| M31 | Meta-Labeling (Joubert) | AUC 0,561, p 0,109 | VERW | ja bei mehr Trades (vgl. ML-01) |
| M32 | OU-optimale Exits | Halbwertszeit 54 min (Prämisse verfehlt) | nicht getestet | nein |
| M33 | Futures führen Preisfindung | ETF/Kasse fehlt | BLOCK | nur mit ETF-Daten (D) |
| M34 | IV-Band-Reversion (VXN-Proxy) | n 41, −34,3 Pkt | VERW | nein |
| M35 | Passiv vs. aggressiv (Limit-Fill-Modell) | Queue/Buch fehlt | BLOCK | teilweise (A + L1) |
| M36 | Gap/Vol-Tagesklassifikator | n 1 (entartet) | VERW | nur mit längerer Historie |
| M37 | Event-free Friday ORB | – | BLOCK | ja mit Kalender |

Zusätzlich verworfen: **ALPHA-007** alle 46 Indikatoren F01–F46 (`docs/alpha/INDICATOR_CATALOG.md`), **LIT-01** Montag-Short,
**K1–K5** (`docs/alpha/ALPHA3_RESEARCH.md`). Nie gerechnet, nur gesichtet: N02–N07 (`research/alpha/papers/alpha2_mechanism_matrix.csv`),
78 Quellen D01–D20 (`alpha3_mechanism_matrix.csv`).

## Was nur mit besseren Daten neu prüfbar ist (einzige legitime „Neu“-Kandidaten)

- **Echte Ticks (A):** 4RxV-/Absorption-/Exhaustion-Kette (#42, #14), Fehlausbruch-Delta (#1), Confluence 4-aus-ABCD (#13), Fade-Widerlegung (#15), PIN (M28), H14-Merkmale mit Tick-Reihenfolge, Tick-/Imbalance-Bars (D05/D18), Aggressor-Ticks (D12), 4RxV-Intra-Minute (D09).
- **Voller Globex-/RTH-Tag:** Rauschband NA mit 16:00-Schluss + Gap (#27, M18), EOD-Momentum (M23, D03), Overnight-Inventar AMT-M1 (#28), D04/D19.
- **Makro-/Kalender (E):** M08, M21, M29, M37 (und M22 mit längerer Historie).
- **L1/DOM:** K2-OFI (D07), M27, M35, D10/D20.
- **Längere Historie / NQ/MES (C):** M22, M30, M36, N02/N05/N06, Meta-Labeling (250–450 Trades), V1-Kreuztest.
- **Nicht** neu prüfbar mit besseren Daten: alles, was nur auf 1m/Minuten-Footprint definiert ist (Profil-Level, ORB/OIP, VWAP, Stop/Ziel/Größe/Tagesregeln). Dort helfen nur **neue, unberührte Tage** (Forward, vorregistriert, Holm in der alten Familie).
