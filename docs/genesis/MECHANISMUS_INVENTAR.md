# Mechanismus-Inventar (Stand 24.12.2026, vor Studie 11)

**Zweck:** Prüfen, ob noch ungetestete, testbare Handelsmechanismen übrig sind, statt neue Ideen zu erfinden.

**Grundlage:** Es wurden nur Listen und Berichte gelesen, keine DEV-Ergebnisse neu angesehen.

**Die drei geprüften Listen** (es kommen nur Mechanismen aus diesen Listen vor):

| Liste | Quelle | Umfang |
|---|---|---|
| L4-Mxx (= „ALPHA IV M-Nummern“) | `research/alpha4/literature/mechanisms.json` | 125 |
| G01–G25 | `docs/genesis/literature/GENESIS_LITERATURE_SCAN.md` und `GENESIS_MECHANISMS_PRIORITIZED.md` | 25 |
| ALPHA-004 M01–M37 | `docs/alpha4/WHAT_WE_ALREADY_TRIED.md` | 37 |

**Zusätzlich herangezogen:**
- H4-Register `docs/alpha4/ALPHA4_HYPOTHESIS_REGISTER.md` (jede H4-Nummer prüfte einen L4-Mechanismus, sie steht in der Quellspalte);
- die „Retest“-Spalte von `WHAT_WE_ALREADY_TRIED.md`;
- die GENESIS-Studien 2–10 und PULSE P1;
- Hindsight (Bank FuturesOrderflowBot: Verwerfungsliste ALPHA IV, FOMC-Zyklus und Pre-FOMC „offen“).

## Klassen

| Klasse | Bedeutung |
|---|---|
| VERWORFEN | in ALPHA-I…IV, PULSE oder älteren Registern verworfen (Quelle angegeben), auch nahe Varianten |
| GETESTET (GENESIS) | in einer GENESIS-Studie auf Tick-/1m-Daten 2021–2024 vorregistriert getestet, ohne Bestehen |
| UNTERPOWERT | < 200 Ereignisse auf DEV. Bei Monats- oder Wochenhorizont zählen unabhängige Perioden (≈ 42 Monate / ≈ 180 Wochen) |
| NICHT TESTBAR | braucht Bid/Ask, DOM, Optionen, weitere Instrumente, Konsens- oder Sentimentdaten, oder ist auf MNQ nicht anwendbar |
| KEIN SIGNAL | Methodik, Größen- oder Ausstiegsregel, Vola-/Regimefilter oder Infrastruktur ohne eigenständige Richtung. Prüfbar nur auf einer bestätigten Basisstrategie, die es nicht gibt |
| **OFFEN** | nie vorregistriert getestet, mit unseren Daten prüfbar |

## Zählung

| Liste | Zählung |
|---|---|
| L4 (125) | VERWORFEN 40 · GETESTET (GENESIS) 18 · UNTERPOWERT 14 · NICHT TESTBAR 30 · KEIN SIGNAL 20 · OFFEN 3 |
| G (25) | VERWORFEN 4 · GETESTET (GENESIS) 7 · UNTERPOWERT 0 · NICHT TESTBAR 2 · KEIN SIGNAL 10 · OFFEN 2 |
| ALPHA-004 (37) | VERWORFEN 23 · GETESTET (GENESIS) 2 · UNTERPOWERT 1 · NICHT TESTBAR 4 · KEIN SIGNAL 6 · OFFEN 1 |

**OFFEN insgesamt (Dubletten zusammengefasst):**

| Mechanismus | Horizont | Richtung | Batch-fähig |
|---|---|---|---|
| **L4-M47 / ALPHA-004 M21 FOMC-Zyklus** | Tag | ja | ja |
| **L4-M09 trendkonforme Fehlausbrüche** | 60 min | ja | ja |
| **WWAT #27 Rauschband** (voller RTH-Tag + Gap), Retest ausdrücklich „JA“. L4-M07 steht als „ALPHA-III verworfen“, aber nur auf halbem Tag ohne Gap | Stunden | ja | ja |
| L4-M119 / G18 Uhrzeit-Periodizität | Sekunden | – | nein (Horizont < 5 min) |
| G19 isoliert/geclustert | 1–5 min | keine vorgegebene Richtung (b1 ≠ b2), braucht Ticks statt Cache | nein |

**Ergebnis:**
- **3 OFFENE Mechanismen** erfüllen Horizont ≥ 5 min, erwartete Bewegung ≥ 15 Ticks und Rechenbarkeit auf dem 1m-Cache.
- Damit ist die Schwelle (≥ 3) erreicht, und sie gehen in den Batch **Studie 11** (`STUDY11_PROTOKOLL.md`).
- Weitere legitime Kandidaten gibt es nicht. Alles andere ist verworfen, in GENESIS getestet, unterpowert, nicht testbar oder kein
  eigenständiges Signal.

**Retest-Liste aus `WHAT_WE_ALREADY_TRIED.md` („nur mit besseren Daten neu prüfbar“), Abgleich:**

| Eintrag | Abgleich |
|---|---|
| Ticks: 4RxV-/Absorptionskette #42, Confluence #13 | PULSE P1 ABSORB/RETEST verworfen |
| Ticks: Fehlausbruch-Delta #1 | S6 H06 |
| Ticks: PIN M28 | kein Signal |
| Voller Tag: Rauschband #27 | **OFFEN, C02** |
| Voller Tag: EOD-Momentum M23 | = L4-M01, H4-I01 verworfen |
| Voller Tag: Overnight-Inventar AMT-M1 #28 | ≈ L4-M04 Gap-Mitte verworfen; in S9 ausgeschlossen |
| Kalender: M08 | S6 H05 |
| Kalender: M21 | **OFFEN, C01** |
| Kalender: M29, M37 | Filter bzw. ORB-Familie |
| L1/DOM | nicht testbar |
| Längere Historie (M22, M30, M36, N02/N05/N06) | verworfen bzw. unterpowert |

## L4-Liste (ALPHA IV, 125 Mechanismen)

| ID | Mechanismus | Klasse | Quelle / Grund |
|---|---|---|---|
| L4-M01 | Market Intraday Momentum (erste -> letzte halbe Stunde) | VERWORFEN | ALPHA IV Charge 1/2 (H4-I01); Hindsight 16.12. |
| L4-M02 | London-Open-Vorzeichen als Richtungsfilter | VERWORFEN | H4-C01 (Charge 2); GENESIS S8 S02R erneut negativ |
| L4-M03 | Session-Spillover-Range-Prognose (London/Overnight -> NY-Morgenrange) | VERWORFEN | H4-E02 (Charge 3) |
| L4-M04 | Overnight-Gap-Mitte als Magnet bis 11:00 ET | VERWORFEN | ALPHA IV Charge 1 (Gap-Fade, H4-D04a) |
| L4-M05 | Gap-Continuation-Short | VERWORFEN | ALPHA IV Charge 1 (H4-D04b) |
| L4-M06 | Overnight-Reversal / hoher Open kehrt um | VERWORFEN | ALPHA IV Charge 1 (H4-D05) |
| L4-M07 | Noise-Band-Intraday-Momentum | VERWORFEN | ALPHA-III NA (WWAT #27); ALPHA-004 M18 |
| L4-M08 | Opening-Range-Breakout | VERWORFEN | ALPHA-III OR15/OIP (WWAT #4/#19); Marx 2026; Fetna 2026 |
| L4-M09 | Trendregime-Konditionierung von Fehlausbruechen | **OFFEN** | nie getestet; Basis = Fehlausbruch S6 H06 (471 Tr., PF 1,01) – nur trendkonforme Variante offen |
| L4-M10 | Zeitreihen-Momentum als Tages-Bias | VERWORFEN | H4-D06 (Charge 1) |
| L4-M11 | Intraday-Short-Bias (Gewinne overnight, RTH flach) | VERWORFEN | H4-D08 (Charge 1) |
| L4-M12 | Short-only Opening-Reversal (0DTE-Hedgingdruck) | VERWORFEN | H4-C02 (Charge 2) |
| L4-M13 | Asymmetrische Erholung nach grossen Abwaertsstoessen | VERWORFEN | H4-C03 (Charge 2) |
| L4-M14 | Post-Jump-Reversal ohne News | GETESTET (GENESIS) | S2 G05 (Extrem-Minuten), S6 H11 (Drift-Burst-Umkehr), S6 H04/H05 |
| L4-M15 | Temporaere Liquiditaetsungleichgewichte (<1 h) kehren um | GETESTET (GENESIS) | S6 H01 (CGW, Umkehr bei hohem Volumen) |
| L4-M16 | Volumen-konditionierte Autokorrelation | GETESTET (GENESIS) | S6 H01/H02; ALPHA3-MECH K1 verworfen |
| L4-M17 | Vola-Ueberraschung als Schalter Momentum/Reversal | GETESTET (GENESIS) | S5 N03/HI (H4-N03); Entwurf N03X |
| L4-M18 | VWAP-Abweichungs-Reversion | VERWORFEN | ALPHA-III (WWAT #9/#10); GENESIS S7 K02 = Gegenlogik |
| L4-M19 | OU-kalibrierte Ausstiege | KEIN SIGNAL | Ausstiegsmethodik, braucht bestätigte Basis |
| L4-M20 | HAR mit Semivarianzen fuer Groesse/Stop | VERWORFEN | H4-E03 (Charge 3) |
| L4-M21 | Volatility-Managed Sizing | VERWORFEN | H4-E03 verwandt; ALPHA-004 M13 |
| L4-M22 | Event-Tag-Risikoskalierung (CPI/FOMC/NFP) | VERWORFEN | H4-P01/P02 (Charge P); ALPHA-004 M22 Holm 0,64 |
| L4-M23 | VIX1D/VXN als Tagesrisiko | KEIN SIGNAL | Tagesrisiko/Vola-Filter; VIX-Sprung als Richtung = H4-D07 verworfen |
| L4-M24 | Orderflow-Entropie als Vola-Zustand | KEIN SIGNAL | Vola-Zustand, kein Richtungssignal (= G24) |
| L4-M25 | Signierte Semivarianz/Sprung als Richtungssignal | GETESTET (GENESIS) | S6 H03 (signierte Semivarianz); ALPHA3-MECH K5 |
| L4-M26 | Narrow-Range-/Kompressionsausbruch | VERWORFEN | H4-D11 (Charge 1) |
| L4-M27 | Order-Flow-Imbalance (L1) linear im Preis | NICHT TESTBAR | braucht L1-Quotes mit Größen |
| L4-M28 | Verzoegerte Cross-Asset-/Multi-Level-OFI | NICHT TESTBAR | braucht L2–L10-Buch bzw. weitere Instrumente |
| L4-M29 | VPIN-Toxizitaet | VERWORFEN | ALPHA-004 M06 (Gegenrichtung); G14 nur Pipeline-Kontrolle |
| L4-M30 | Queue Imbalance | NICHT TESTBAR | braucht Bid/Ask-Größen |
| L4-M31 | Impact-Residuum x Volumenprofil-Lage | GETESTET (GENESIS) | S3 G20 (Propagator-Residuum); ALPHA-004 M07 verworfen |
| L4-M32 | Hawkes-Selbsterregung des Orderflows | GETESTET (GENESIS) | S3 G11 (Hawkes-Proxy) |
| L4-M33 | Trade-Dauer (ACD) als Informationsmass | GETESTET (GENESIS) | S6 H09 (Trade-Intensität = inverse Dauer) |
| L4-M34 | Volumen-/Informationsbars | KEIN SIGNAL | Stichprobenverfahren (Volumen-Uhr, = G23), kein Signal |
| L4-M35 | Ordergroessen-Imbalance | GETESTET (GENESIS) | S6 H08 (Großorder-Imbalance), S5 OFN |
| L4-M36 | Hidden Liquidity / Iceberg-Absorption | VERWORFEN | PULSE P1 ABSORB (19 Varianten, alle negativ); DOM-Teil NT |
| L4-M37 | Value-Area-Rejection Richtung POC | VERWORFEN | H4-E04 (PF 0,98); S9-Abgrenzung |
| L4-M38 | VA-Ausbruch mit flachem Pullback + Zeit-Exit-Stack | VERWORFEN | H4-E01 (Zeit-Exit-Teil); Rest ORB-nah |
| L4-M39 | Bin-freies KDE-Volumenprofil (HVN/LVN/POC) | GETESTET (GENESIS) | S9 Q01–Q05 (Volumenprofil) |
| L4-M40 | Runde-Zahlen-Stopkaskade | VERWORFEN | ALPHA-004 M01/M02 |
| L4-M41 | Market-Profile-Prognose (Index-Futures) | GETESTET (GENESIS) | S9 (Dalton-Regeln), S7 K01 (IB-Erweiterung) |
| L4-M42 | Turn-of-Month | VERWORFEN | H4-D01 (Charge 1); S8: Fenster < 200 Ereignisse |
| L4-M43 | Vor-Feiertags-Effekt | VERWORFEN | H4-D02 (Charge 1); S8: ≈ 30 Ereignisse |
| L4-M44 | Wochentag/Montag | VERWORFEN | H4-D09 (Charge 1); ALPHA2-LIT-01 |
| L4-M45 | Verfallstag (SOQ/Opex) Umkehr | VERWORFEN | H4-D10 (Charge 1); S8: 42 Ereignisse |
| L4-M46 | Pre-FOMC-Drift | UNTERPOWERT | ≈ 28 FOMC-Termine auf DEV; H4-D03 (FOMC-Tag) verworfen; Kurov 2021: nach 2015 verschwunden |
| L4-M47 | FOMC-Zyklus (gerade Wochen) | **OFFEN** | nie getestet (ALPHA-004 M21 BLOCK, nur Kalender fehlte); Kalender liegt jetzt vor (events_fomc) |
| L4-M48 | Quartalsend-Markierung | UNTERPOWERT | ≈ 14 Quartalsenden auf DEV (S8 C02) |
| L4-M49 | Zeitumstellung (DST) | UNTERPOWERT | 2 Umstellungen je Jahr ≈ 7 Ereignisse |
| L4-M50 | CPI-Ueberraschungsasymmetrie | NICHT TESTBAR | Konsensprognosen fehlen; zudem ≈ 42 CPI-Tage |
| L4-M51 | Preisdruck-Umkehr nach 10:00-ET-Daten | GETESTET (GENESIS) | S6 H05 (10:00-Reaktion → Umkehr) |
| L4-M52 | Dealer-Gamma daempft Vola | NICHT TESTBAR | braucht Optionsdaten (Dealer-Gamma) |
| L4-M53 | GEX-Waende als Level | NICHT TESTBAR | braucht Optionsdaten (GEX) |
| L4-M54 | Leveraged-ETF-Rebalancing am Tagesende | VERWORFEN | ALPHA IV Charge 1 (Intraday-Momentum Stundenbasis) = M01 |
| L4-M55 | Overnight-Gleichlauf von Branchen-ETFs als Sentiment | NICHT TESTBAR | nur 3 Sektor-ETFs verfügbar |
| L4-M56 | E-mini fuehrt ETFs/Kassa (Preisfindung) | NICHT TESTBAR | braucht ETF-/Kassa-Ticks |
| L4-M57 | Tagesverlustlimit senkt Bust-Wahrscheinlichkeit | VERWORFEN | H4-P02 (Charge P) |
| L4-M58 | Drawdown-beschraenkte Groesse statt Kelly | KEIN SIGNAL | Größenregel, kein Signal |
| L4-M59 | Friktionsuntergrenze: Brutto/Trade >> 2 Punkte | KEIN SIGNAL | Methodik (als Kostengate in allen Studien angewandt) |
| L4-M60 | Zeitbasierte Exits / No-Progress-Timeout | VERWORFEN | H4-E01 (Charge 3) |
| L4-M61 | Mehrfachtest-Kontrolle (PBO/DSR/SPA/RC) | KEIN SIGNAL | Methodik (Holm/DSR in allen Studien) |
| L4-M62 | Metrik-Fallen (Within-day-RankIC, Barriere-Artefakte) | KEIN SIGNAL | Methodik |
| L4-M63 | Pipeline-Biases (Intraday- vs. Tagesanbieter-Adjustierung) | KEIN SIGNAL | Methodik |
| L4-M64 | Post-Publikations-Verfall | KEIN SIGNAL | Methodik |
| L4-M65 | Meta-Labeling von P0-Signalen | VERWORFEN | ALPHA3-ML-01 (AUC 0,44–0,47); ALPHA-004 M31 |
| L4-M66 | Kerzenmuster intraday | VERWORFEN | Kerzen-Suche V2 (WWAT #2); ALPHA-008 LHS |
| L4-M67 | ML/Foundation-Modelle fuer Intraday-Richtung | GETESTET (GENESIS) | S10 (Walk-Forward-Logit, OOS −3,1k) |
| L4-M68 | Technische Regeln Futures (Decay) | VERWORFEN | ALPHA-007 (46 Indikatoren, 0 nach Holm) |
| L4-M69 | Intraday-Periodizitaet: Rendite eines Intervalls sagt Rendite im selben Intervall am Folgetag… | VERWORFEN | H4-N05 (Charge 3); ALPHA-004 M10 |
| L4-M70 | Zeitreihen-Reversal: Rendite der letzten 3 Stunden heute kehrt die der letzten 3 Stunden geste… | VERWORFEN | H4-N02 (Charge 3) |
| L4-M71 | Overnight-Drift: US-Aktienfutures steigen in der europaeischen Eroeffnungsstunde, getrieben vo… | VERWORFEN | H4-N01 (Charge 3); ALPHA-004 M04 |
| L4-M72 | Statistisches Regime per 'Jump Model': k-Means-artiges Clustering standardisierter, rueckwaert… | VERWORFEN | verwandt H4-N06 (HMM-Regime, Charge 3); wenige Regimewechsel |
| L4-M73 | Nichtlineare Reaktion auf normierte Trendstaerke phi_T (t-Statistik des Trends): R(t+1)=a+b*ph… | GETESTET (GENESIS) | S7 K05/K07, S5 OF1/RET, S10 (r30/r60/rOpen normiert) |
| L4-M74 | Vorregistrierter Test von VWAP-Reversion, ORB, Fair-Value-Gaps, Liquidity-Sweep-Umkehr und Ord… | VERWORFEN | VWAP-Reversion/ORB/Sweep verworfen (ALPHA-III, PULSE SWEEP); FVG ≈ Liquidity-Void (ALPHA-004 M25) |
| L4-M75 | Asymmetrischer Preis des Vola-Risikos: nur in Phasen mit positiver VIX-Futures-Basis (Spot > F… | NICHT TESTBAR | Querschnitts-Aktienprämie, kein Index-Timing (Quelle selbst) |
| L4-M76 | Gleichzeitige, richtungskonsistente Volumenanomalien in zwei Maerkten als Spur informierten Ha… | NICHT TESTBAR | braucht zweiten Markt |
| L4-M77 | Mean-Reversion der kurzfristigen Rendite-Divergenz NQ vs. ES (relative Ueberrendite kehrt um) | NICHT TESTBAR | braucht ES-Daten gleicher Zeit |
| L4-M78 | Finanz-Systemzeit (FST): Uhr so definiert, dass Renditeverteilungen mit Hurst 1/2 einfach skal… | KEIN SIGNAL | Uhr-Transformation, kein Signal |
| L4-M79 | Verzoegerte Querschnittsrenditen der Indexkonstituenten prognostizieren 5-Min-Indexrendite (ML) | NICHT TESTBAR | braucht Konstituenten-Intraday |
| L4-M80 | Kurzfristiges Contrarian-Signal kombiniert mit Positionierung nach Haendlertyp (COT-Sentiment) | UNTERPOWERT | wöchentliche COT-Daten ≈ 180 Wochen |
| L4-M81 | Options-Orderimbalance der ersten 10 Minuten sagt Indexfutures-Rendite fuer Resttag voraus | NICHT TESTBAR | braucht Optionsorderfluss |
| L4-M82 | Quote-Fragilitaet (Quotepfad-Instabilitaet, transiente Preisverschiebung) als Mass fuer Interm… | NICHT TESTBAR | braucht Quote-Pfad |
| L4-M83 | Rollierende Intraday-Schiefe, Kurtosis und Hurst-Exponent als Vorlaeufer grosser Hoch-/Tiefpun… | GETESTET (GENESIS) | S6 H03 verwandt (Asymmetrie-Maß → Umkehr) |
| L4-M84 | Renditen risikoneutraler Semi-Momente (Varianz, drittes Moment, Tail-Variation) aus Oeloptione… | NICHT TESTBAR | braucht Optionsdaten |
| L4-M85 | Gewinnmeldungen grosser Firmen als marktweites Ereignis neben Makrodaten | NICHT TESTBAR | kein Gewinnmelde-Kalender |
| L4-M86 | Implizite Schiefe/Kurtosis fuehren Spot- und Futures-Renditen | NICHT TESTBAR | braucht Optionsdaten |
| L4-M87 | An EIA-Tagen sagt die Halbstunde mit der Veroeffentlichung die letzte Halbstunde voraus (Intra… | NICHT TESTBAR | Rohöl-spezifisch (EIA), anderes Instrument |
| L4-M88 | News-Sentiment-Schock fuehrt zu Intraday-Ueberreaktion mit anschliessender Umkehr | NICHT TESTBAR | braucht News-Sentiment |
| L4-M89 | Grosse Kauf-/Verkaufsimbalancen in der Schlussauktion treiben Preise, die sich in 3-5 Tagen we… | GETESTET (GENESIS) | S8 S03 (Schlussfluss-Proxy); echte Auktionsdaten NT |
| L4-M90 | Arcsinus-Gesetz: Verteilung der Tageszeitpunkte von Hoch/Tief vs. Random Walk als Effizienztes… | KEIN SIGNAL | Effizienztest, keine Handelsregel |
| L4-M91 | Dispositionseffekt / Capital-Gains-Overhang: Long, wenn umsatzgewichteter unrealisierter Gewin… | NICHT TESTBAR | Mechanismus braucht Aktienbestände/Umschlag; Futures rollen vierteljährlich |
| L4-M92 | Abstand der VIX-Terminstruktur von ihrem modellbasierten Fair Value prognostiziert Vola- und I… | NICHT TESTBAR | braucht VIX-Futures-Kurve und Modell-Fair-Value |
| L4-M93 | Optionsbasiertes Call-Put-Sentiment wirkt positiv auf Futuresrendite, am staerksten in der ers… | NICHT TESTBAR | braucht Optionsdaten |
| L4-M94 | Zeitreihen-Umkehr: Monatsend-Rendite sagt Folgemonat negativ voraus (Pensionszahlungs-Liquidit… | UNTERPOWERT | monatlich ≈ 42 Ereignisse |
| L4-M95 | Orderbuch-Kruemmung (Potenzgesetz kumulierte Tiefe vs. Preisabstand) als Liquiditaetsmass zur… | NICHT TESTBAR | braucht Buchtiefe |
| L4-M96 | Volatilitaets-Spillover Aktien<->Anleihen als Handelsregel (Allokation) | VERWORFEN | verwandt H4-N07 (Cross-Asset ZN/DXY, Charge 3) |
| L4-M97 | Erholung der Buchtiefe nach Trades (Resilienz) ueber bis zu 10 Pakete fortschreiben verbessert… | NICHT TESTBAR | braucht Buchereignisse |
| L4-M98 | Publizierte einfache Intraday-Strategien unter realistischen Annahmen; Regimefilter ueber Impl… | KEIN SIGNAL | Regimefilter auf bereits verworfene Basen |
| L4-M99 | Ausfuehrungstaktik Limit-dann-Market (Limit am letzten Preis, nach Sekunden in Market umwandel… | VERWORFEN | LIM (WWAT #26, −19,85 USD/Signal); S4 Limit-Ausführung |
| L4-M100 | Steepening-Spread-Positionen von Spekulanten sagen Payroll-Ueberraschungen und Staerke des Pre… | UNTERPOWERT | wöchentlich/wenige Payroll-Ereignisse |
| L4-M101 | Aus Prognosemarkt-Binaeroptionen auf den Tagesschluss abgeleitete Kurzfrist-Vola-Erwartung | NICHT TESTBAR | braucht Prognosemarkt-Daten |
| L4-M102 | Antizyklische LETF-Anteilsschaffung in Stressphasen als Signal (Emittenten-Verhalten nachbilde… | NICHT TESTBAR | braucht ETF-Anteilsdaten |
| L4-M103 | Pairs-Trading ueber Kointegration, Kalman-Filter-Hedge-Ratio und Hurst-Filter auf Spread-Mean-… | NICHT TESTBAR | braucht zweites Instrument |
| L4-M104 | Post-FOMC-Drift in Richtung der geldpolitischen Ueberraschung, bis 15 Tage. | UNTERPOWERT | ≈ 28 FOMC-Termine auf DEV |
| L4-M105 | Varianzrisikopraemie (implizit minus realisiert) sagt Futuresrenditen negativ voraus. | UNTERPOWERT | Quelle Rohöl; Horizont Wochen/Monate → ≈ 42 unabhängige Monate auf DEV |
| L4-M106 | Oelpreisaenderungen sagen kurzfristige Aktien-Ueberrenditen voraus. | UNTERPOWERT | Monatshorizont (Quelle) → ≈ 42 unabhängige Monate auf DEV |
| L4-M107 | FX-Momentum, Positionierungsaenderung der Spekulanten im COT-Bericht geht Kursbewegungen vorau… | UNTERPOWERT | wöchentlich (COT) |
| L4-M108 | Entscheidungsbaeume auf Interaktionen verzoegerter Tagesrichtungen (Auf/Ab-Sequenzen). | VERWORFEN | verwandt H4-D05/M70; S10 (ML) verworfen |
| L4-M109 | Episoden extremer Renditepersistenz (graduelle Spruenge, Drift-Bursts); DV-Vola-Schaetzer robu… | GETESTET (GENESIS) | S6 H11 (Drift-Burst) |
| L4-M110 | Positive-Feedback-Handel in Indexfutures, staerker bei hohem Anlegersentiment; Orderflow dann… | NICHT TESTBAR | braucht Sentimentdaten |
| L4-M111 | Contrarian-Position bei extremem AAII-Bull-Bear-Spread (Schwellen). | UNTERPOWERT | wöchentlich (AAII) ≈ 180 Wochen |
| L4-M112 | Rendite zerlegt in Spekulanten-Flow-Komponente (kehrt um) und Residuum (setzt sich fort) | UNTERPOWERT | wöchentlich (COT) |
| L4-M113 | 1-min-Bars als Woerter kodiert (Form, Intensitaet, Range/Volumen, Bezug zum Vorbar) als Zusatz… | KEIN SIGNAL | Vola-Prädiktor, kein Richtungssignal |
| L4-M114 | Methodik: Teststaerke einer Validierungspipeline per eingepflanztem Signal bekannter Staerke (… | KEIN SIGNAL | Methodik |
| L4-M115 | Asymmetrische Hurst-Exponenten (A-MFDFA, getrennt fuer Auf-/Abwaertstrends, 252-Tage-Fenster)… | KEIN SIGNAL | Vola-Prognose |
| L4-M116 | Delta-Hedging der Options-Market-Maker: Gamma-Effekt (transitorisch) plus Inventar-Effekt (per… | NICHT TESTBAR | braucht Optionsdaten |
| L4-M117 | Futures-Kassa-Basis misst Liquiditaetsnachfrage nach Aktienexposure und sagt Renditen negativ… | UNTERPOWERT | Monatshorizont; Basis braucht Dividendenschätzung |
| L4-M118 | Spot-Futures-Basis als universeller Renditepraediktor ueber Anlageklassen | UNTERPOWERT | Querschnitt, monatlich |
| L4-M119 | Periodische Algo-Aktivitaet an Uhrzeit-Grenzen (jede Minute, 5 Minuten, Viertelstunde, volle S… | **OFFEN** | nie getestet (= G18), Effekt im Sekundenbereich |
| L4-M120 | Volatilitaetsnormierte Tickgroesse Psi/sigma trennt Maerkte, auf denen kurzfristiger Trend sei… | KEIN SIGNAL | Regimevariable als Filter |
| L4-M121 | Leichte Mean-Reversion in Transaktionszeit (Hurst 0,465, Power-Law-Shot-Noise) von Minuten bis… | GETESTET (GENESIS) | S6 H01/H11, M70 verwandt (Umkehr-Familie) |
| L4-M122 | Normierte Option-Volume-Imbalance (OVI) zwischen bullischen (Call-Kauf/Put-Verkauf) und baeris… | NICHT TESTBAR | braucht Optionsfluss |
| L4-M123 | Trendstaerke als Volatilitaetsprediktor: naechste Tagesvarianz = EWMA-Varianz + lineares (Leve… | KEIN SIGNAL | Vola-Prognose |
| L4-M124 | Geometrie des Prop-Vertrags: Evaluation belohnt schnelle, klumpige Kadenz, Funded-Stufe bestra… | KEIN SIGNAL | Prop-Methodik |
| L4-M125 | Shannon-Entropie binaer/ternaer symbolisierter Renditen als Effizienzmass nach Herausfiltern v… | KEIN SIGNAL | Effizienzmaß/Filter |

## GENESIS-Literaturscan G01–G25

| ID | Mechanismus | Klasse | Quelle / Grund | Horizont |
|---|---|---|---|---|
| G01 | Kosten-/Machbarkeitshülle | GETESTET (GENESIS) | S2 G01 (Vorstufe; Horizonte < 30 s bzw. 10 s gesperrt) | – |
| G02 | Absorption ohne Preisfortschritt | VERWORFEN | PULSE P1 ABSORB | ≥ 5 min |
| G03 | Überraschung vs. vorhersagbarer Fluss | KEIN SIGNAL | Falsifikations-Gate (K = 0); FLOW-Modul in PULSE P1 verworfen | – |
| G04 | Verzögerte Imbalance | KEIN SIGNAL | Nullkontrolle zu G02 | – |
| G05 | Umkehr nach Extrem-Minuten nach Fluss | GETESTET (GENESIS) | S2 G05 | ≥ 5 min |
| G06 | S/R-Abpraller mit Gedächtnis | GETESTET (GENESIS) | S4 G06 | Minuten |
| G07 | Großer Sweep, temporärer Impact | VERWORFEN | PULSE P1 SWEEP | Minuten |
| G08 | Tägliche Imbalance-Umkehr | GETESTET (GENESIS) | S2 G08 | Tag |
| G09 | Limit-dann-Market | VERWORFEN | S4 (Limit), LIM (WWAT #26) | – |
| G10 | Prop-Evaluation / Null-Edge | KEIN SIGNAL | Methodik | – |
| G11 | Hawkes-Endogenität | GETESTET (GENESIS) | S3 G11 | 30 min |
| G12 | Impact-Asymmetrie nach Regime | KEIN SIGNAL | Filter auf G07 (verworfen) | – |
| G13 | Trade-Zeit-Kyle-λ | KEIN SIGNAL | No-Trade-Filter; ALPHA3-MECH K2 verworfen | – |
| G14 | Exaktes VPIN | KEIN SIGNAL | Pipeline-Kontrolle; VPIN-Richtung ALPHA-004 M06 verworfen | – |
| G15 | Tick-Regime + Mid | KEIN SIGNAL | Infrastruktur | – |
| G16 | Hawkes-Kauf/Verkauf-Intensitätsdifferenz | GETESTET (GENESIS) | verwandt S3 G11, S6 H09; Literatur erwartet Null bei unserer Latenz | Sekunden |
| G17 | Tick-Sequenz-Muster | KEIN SIGNAL | Ausführungs-Timing | Sekunden |
| G18 | Uhrzeit-Periodizität algorithmischer Flüsse | **OFFEN** | nie getestet; Primärnutzen Ausführung | Sekunden |
| G19 | Isolierte vs. geclusterte Trades (MNQ-intern) | **OFFEN** | nie getestet; Kreuzvariante NT (NQ/ES fehlen); Richtung nicht vorgegeben (b1 ≠ b2) | 1–5 min |
| G20 | Propagator-Residuum-Reversion | GETESTET (GENESIS) | S3 G20 | 30 min |
| G21 | Makro-Sprungfenster als Ausschluss | VERWORFEN | Filter; Event-Tage H4-P01 verworfen | – |
| G22 | HFT-Antizipation über Kleinst-Bursts | NICHT TESTBAR | Wirkdauer < eigene Latenz | Sekunden |
| G23 | Volumen-Uhr | KEIN SIGNAL | Infrastruktur | – |
| G24 | Orderflow-Entropie | KEIN SIGNAL | Vola-Zustand (= L4-M24) | – |
| G25 | MNQ- vs. NQ-Fluss | NICHT TESTBAR | braucht NQ-Trades | – |

## ALPHA-004-Liste M01–M37 (ältere Nummerierung, `WHAT_WE_ALREADY_TRIED.md`)

| ID | Mechanismus | Klasse | Quelle / Grund |
|---|---|---|---|
| ALPHA-004 M01 | Round-number stop cascade | VERWORFEN | ALPHA-004 |
| ALPHA-004 M02 | Round-number TP-Reversal | VERWORFEN | ALPHA-004 |
| ALPHA-004 M03 | λ-konditioniertes Früh-Momentum | VERWORFEN | ALPHA-004 |
| ALPHA-004 M04 | Europa-Open-Drift | VERWORFEN | ALPHA-004; H4-N01 |
| ALPHA-004 M05 | London→NY-Momentum | VERWORFEN | ALPHA-004; S8 S02 |
| ALPHA-004 M06 | VPIN → Volatilität | VERWORFEN | ALPHA-004 |
| ALPHA-004 M07 | Impact-Residuum-Fortsetzung | VERWORFEN | ALPHA-004; S3 G20 |
| ALPHA-004 M08 | Post-Release-Umkehr 10:00 ET | GETESTET (GENESIS) | S6 H05 |
| ALPHA-004 M09 | RVOL-Regime Opening | VERWORFEN | ALPHA-004 |
| ALPHA-004 M10 | Same-Slot-Periodizität | VERWORFEN | ALPHA-004; H4-N05 |
| ALPHA-004 M11 | Tageszeit-Vol-Normierung der Stops | VERWORFEN | ALPHA-004 |
| ALPHA-004 M12 | Drawdown-Floor-Sizing | KEIN SIGNAL | mechanisch |
| ALPHA-004 M13 | Vol-managed Sizing | VERWORFEN | ALPHA-004 |
| ALPHA-004 M14 | Stop braucht Momentum | VERWORFEN | ALPHA-004 |
| ALPHA-004 M15 | PBO/DSR/SPA | KEIN SIGNAL | Methodik |
| ALPHA-004 M16 | Post-Publication-Decay | KEIN SIGNAL | Methodik |
| ALPHA-004 M17 | ORB / Opening Drive | VERWORFEN | OIP/OR15/V2; Marx 2026 |
| ALPHA-004 M18 | Noise-Band-Momentum | VERWORFEN | NA (WWAT #27) |
| ALPHA-004 M19 | VWAP-Trendzustand | GETESTET (GENESIS) | S7 K02, S10 fracAboveVwap |
| ALPHA-004 M20 | Dealer-Gamma | NICHT TESTBAR | Optionsdaten |
| ALPHA-004 M21 | FOMC-Zyklus (Cieslak) | **OFFEN** | = L4-M47 |
| ALPHA-004 M22 | Turn-of-Month | VERWORFEN | H4-D01 |
| ALPHA-004 M23 | End-of-Day-Momentum | VERWORFEN | = L4-M01, H4-I01 |
| ALPHA-004 M24 | High Open reverses | VERWORFEN | = L4-M06 |
| ALPHA-004 M25 | Liquidity-Void-Revisit | VERWORFEN | ALPHA-004 (p 0,87) |
| ALPHA-004 M26 | Hidden Liquidity / Absorption | VERWORFEN | PULSE ABSORB |
| ALPHA-004 M27 | S/R als Tiefe | NICHT TESTBAR | DOM fehlt |
| ALPHA-004 M28 | PIN (Easley 1996) | KEIN SIGNAL | Informationsmaß ohne Richtung (Filter) |
| ALPHA-004 M29 | Makro-Fenster als Risikofilter | KEIN SIGNAL | Filter; H4-P01 verworfen |
| ALPHA-004 M30 | Monats-TSMOM | UNTERPOWERT | monatlich ≈ 42 |
| ALPHA-004 M31 | Meta-Labeling | VERWORFEN | ALPHA3-ML-01 |
| ALPHA-004 M32 | OU-optimale Exits | KEIN SIGNAL | Ausstiegsmethodik; Prämisse verfehlt (ALPHA-004) |
| ALPHA-004 M33 | Lead-Lag Future ↔ ETF/Kasse | NICHT TESTBAR | ETF-/Kassa-Ticks fehlen |
| ALPHA-004 M34 | IV-Band-Reversion (VXN-Proxy) | VERWORFEN | ALPHA-004 (n 41) |
| ALPHA-004 M35 | Passiv vs. aggressiv | NICHT TESTBAR | Queue-Position fehlt |
| ALPHA-004 M36 | Gap/Vol-Tagesklassifikator | VERWORFEN | ALPHA-004 (entartet); Gap-Familie H4-D04 |
| ALPHA-004 M37 | Event-free Friday ORB | VERWORFEN | ORB-Familie (OR15/OIP, Marx 2026); Kalenderfilter auf verworfene Basis |

## In GENESIS getestete Hypothesen (Kurzreferenz)

| Studie | Hypothesen | Ergebnis |
|---|---|---|
| S2 | G01 Kostenhülle, G05, G08 | kein Überlebender |
| S3 | G11 Hawkes, G20 Propagator-Residuum | kein Überlebender |
| S4 | G06 S/R-Gedächtnis (Limit) | kein Überlebender |
| S5 | N03 Vola-Überraschung, OF1, OFN | kein Überlebender, N03/HI knapp |
| S6 | H01–H11 (CGW, Semivarianz, Datenreaktion, Fehlausbruch, Extrem+Delta, Großorder, Intensität, Divergenz, Drift-Burst) | kein Überlebender |
| S7 | K01–K09 (Fortsetzung/Trend) | kein Überlebender, K02 knapp |
| S8 | S01–S03 (Tokio-/London-Fluss, Schlussfluss); Kalender unterpowert | kein Überlebender |
| S9 | Q01–Q05 (Volumenprofil) | kein Überlebender |
| S10 | Kombinationsmodell (Logit, 23 Merkmale) | durchgefallen |
| PULSE P1 | ABSORB/SWEEP/RETEST/IMPULSE/FLOW (19 Varianten) | alle negativ |
