# ALPHA IV – Hypothesenregister

> **Nachtrag Phase 2 (20.12.2026):** Die Ergebnisse von Charge 3 stehen in `ALPHA4_PHASE2_RESULTS.md` §5. Die Registrierung unten ist unverändert (Commit `cdedfd03`, vor jedem Lauf).

Regeln: siehe `ALPHA4_VALIDATION_PROTOCOL.md`. Jede Charge wird **vor** ihrem ersten Ergebnislauf eingetragen und datiert. Spätere Änderungen nur als datierter Nachtrag.
Bezug zu früheren Tests: `WHAT_WE_ALREADY_TRIED.md` und `docs/alpha/ALPHA-004_MECHANISMS.md` (M01–M37).

## Charge 1 – Tagesfrequenz, Handel nur in der regulären US-Sitzung (registriert 2026-12-15, vor jedem Lauf)

**Gemeinsame Ausführung (alle H4-D):**
- **Daten:** Klasse D. QQQ-Tageskerzen (Eröffnung und Schluss der regulären Sitzung 09:30/16:00 ET sind echte Kurse) übertragen auf MNQ-Punkte.
  - MNQ-Punkte = Rendite × NDX-Schlusskurs des Vortags (beim Einstieg bekannt).
  - Kein MNQ-Fill-Nachweis.
- **Einstieg:** Market zur Eröffnung 09:30 ET. Signale nutzen nur Informationen, die vor 09:30 ET bekannt sind; die Ausnahme H4-D04 nutzt den Eröffnungskurs selbst als Signal und Einstieg.
- **Ausstieg:** zum Schluss 16:00 ET. Optionaler Stop in Vielfachen von ATR(14); die ATR wird aus den Tagesspannen bis zum Vortag berechnet.
  - Stop und Schluss sind mit Tageskerzen entscheidbar: Der Stop gilt als ausgelöst, wenn das Tages-Tief bzw. -Hoch ihn erreicht.
  - Ein Ziel wird in Charge 1 nicht verwendet, also gibt es keine Unentscheidbarkeit.
- **Kosten:** Standardkosten laut Charter, Slippage je Seite in MNQ-Ticks.
- **Splits:**
  - Entwicklung: Beginn der Daten (1999-03) bis 2016-12-31.
  - Validierung: 2017–2021.
  - Versiegelt: 2022-01-01 bis 2026-12-13.
- **Event-Study-Kriterium in der Entwicklung:** Netto-Mittel nach Kosten (1 Tick) liegt über dem 97,5-%-Quantil der Kontrollen **und** ist größer als 2 × Round-Trip-Kosten.
  - Kontrollen: zufällige Nicht-Ereignistage gleicher Richtung, geschichtet nach Wochentag und Volatilitäts-Terzil (ATR-Rang über 1 Jahr), 1 000 Ziehungen, Seed 4242.

| ID | Mechanismus / Gegenseite | Regel (Signal vor 09:30 ET) | Raster (Konfigurationen) | Bezug | Ablehnung, wenn |
|---|---|---|---|---|---|
| H4-D01 | Turn-of-Month: Lohn- und Pensionszuflüsse, Monatsend-Rebalancing (Lakonishok/Smidt 1988, Ogden 1990, Etula et al. „dash for cash“) | Long an Handelstagen im Monatswechselfenster | Fenster {[-1,+3], [-2,+3], [-1,+2], [0,+3]} × Stop {kein, 1,0, 1,5 ATR} = 12 | M22 (roh auffällig auf 2026-Daten) → Nachprüfung mit 25 J. | Event-Kriterium für [-1,+3] ohne Stop verfehlt |
| H4-D02 | Vor-Feiertagseffekt: Stimmung/Short-Covering vor Feiertagen (Ariel 1990) | Long am letzten Handelstag vor US-Börsenfeiertag | Stop {kein, 1 ATR} × verkürzte Tage {mit, ohne} = 4 | neu | Kriterium verfehlt oder < 150 Ereignisse → INSUFFICIENT_DATA |
| H4-D03 | FOMC-Tag: Risikoprämie rund um geldpolitische Ankündigungen (Lucca/Moench 2015; Abschwächung nach 2015 laut Folgestudien) | Long am Tag des FOMC-Statements | Stop {kein, 1 ATR} = 2 | M21 (blocked_by_data) | Kriterium verfehlt; Ereignis-Minimum für diesen Fall **100** (8 Termine pro Jahr) |
| H4-D04a | Eröffnungslücke wird gefüllt: Überreaktion über Nacht, Liquiditätsbereitsteller in der Eröffnung | Gegen die Lücke handeln, wenn \|Gap\| > g × ATR%; Gap = Eröffnung / Vortagesschluss − 1 | g {0,25, 0,5, 0,75, 1,0} × Stop {kein, 1 ATR} = 8 | M36 verworfen (n = 1) → Nachprüfung mit mehr Daten | Kriterium für g = 0,5 ohne Stop verfehlt |
| H4-D04b | Lücke setzt sich fort: Informationsverarbeitung über Nacht unvollständig | In Lückenrichtung handeln, gleiche Schwellen | 8 | Gegenhypothese zu D04a | wie D04a |
| H4-D05 | Tagesübergreifende Umkehr oder Fortsetzung nach großer Sitzungsbewegung | Vortag: Eröffnung→Schluss < −k × ATR → Long, > +k × ATR → Short (Umkehr); zusätzlich Fortsetzung als Gegenhypothese | k {1, 1,5, 2} × Modus {Umkehr, Fortsetzung} × Stop {kein, 1 ATR} = 12 | neu | beide Modi verfehlen das Kriterium |
| H4-D06 | Time-Series-Momentum als Tagesrichtung (Moskowitz/Ooi/Pedersen 2012) | Schluss > SMA(L) → Long, sonst Short oder flach | L {50, 100, 200} × Modus {nur Long im Aufwärtstrend, beide Richtungen} × Stop {kein, 1 ATR} = 12; Kontrolle: unbedingter Long | M30 (blocked_by_data) | kein Raster schlägt den unbedingten Long nach Kosten |
| H4-D07 | Überreaktion auf Angst: VIX-Sprung kehrt sich um | VIX-Schluss des Vortags ≥ X % über dem Vortag davor → Long | X {10, 15, 20} × Stop {kein, 1 ATR} = 6 | neu (M34 war Intraday-IV-Band, anderes Signal) | Kriterium verfehlt |
| H4-D08 | Tag/Nacht-Asymmetrie: Erträge fallen über Nacht an, die Sitzung hat einen Erwartungswert ≤ 0 (Cliff/Cooper/Gulen 2008; Lou/Polk/Skouras 2019) | Short in der regulären Sitzung an jedem Tag | Stop {kein, 1 ATR} = 2 | neu; Bezug zur P1-Short-Beobachtung | Netto-Mittel des Shorts ≤ 0 in der Entwicklung |
| H4-D09 | Wochentagseffekt (Wochenend-/Montagseffekt) | Je Wochentag Long bzw. Short; die Richtung legt das Vorzeichen in der Entwicklung fest | 5 Wochentage = 5 (Holm über 5) | neu, klassisch data-mining-anfällig | kein Wochentag besteht Holm |
| H4-D10 | Optionsverfall: Pinning und Hedging-Abbau um den monatlichen Verfall (3. Freitag) | Long/Short am Verfallsfreitag; Long am Montag danach | {Fr Long, Fr Short, Mo danach Long, Mo danach Short} = 4 | neu (M20 Gamma blocked) | Kriterium verfehlt |
| H4-D11 | Volatilitätskompression → Ausbruch (Crabel NR4/NR7) | Nach NR(n)-Tag: Stop-Einstieg über Vortageshoch bzw. unter Vortagestief, Ausstieg zum Schluss | n {4, 7} × Stop {Gegenseite der Vortagesspanne, 0,5 × Spanne} = 4. Werden beide Seiten am selben Tag gebrochen, wird konservativ ein Verlust gebucht | neu (M17 ORB nicht getestet, anderes Signal) | Kriterium verfehlt |

**Stundenkerzen (registriert 2026-12-15):**

| ID | Mechanismus | Daten | Regel | Raster | Bezug | Ablehnung |
|---|---|---|---|---|---|---|
| H4-I01 | Intraday-Momentum: Rendite der ersten Sitzungsstunde sagt die letzte halbe Stunde voraus (Gao/Han/Li/Zhou 2018; Hedging-Bedarf laut Baltussen et al. 2021) | Klasse D: QQQ 1h, ca. 2 Jahre, Entwicklung = erste 60 % der Tage. Replikation Klasse C: NQ=F 1h, letzte Stunde 15–16 ET | Vorzeichen des Prädiktors → Einstieg 15:30 ET Market, Ausstieg 16:00 ET | Prädiktor {erste Sitzungsstunde, Vortagesschluss→10:30} × Schwelle {0, 0,25 × ATR(Stunde)} = 4 | M23 (blocked_by_data) | Kriterium verfehlt (Kontrollen: zufällige gleich lange Fenster zur selben Uhrzeit mit Zufallsvorzeichen) |

**Präzisierung Charge 1 (2026-12-15, vor dem ersten Lauf):**
- **Event-Kriterium je Konfiguration:** p_ctrl = Anteil der Kontrollmittel ≥ Ereignismittel; verlangt wird p_ctrl < 0,025 und Netto-Mittel > 2 × Round-Trip-Kosten.
  - Bei Hypothesen mit genannter Primärkonfiguration entscheidet diese.
  - Ohne Primärkonfiguration muss die beste Konfiguration nach Holm-Korrektur über das Raster der Hypothese p < 0,025 erreichen.
- **H4-D06 (Vergleich gegen unbedingten Long):** Tages-PnL-Differenz Strategie minus Long, inklusive Nulltage. Block-Bootstrap (5 Tage, 10 000 Ziehungen), einseitig p < 0,025 nach Holm über 12.
- **H4-D08:** Netto-Mittel des Shorts > 0, Block-Bootstrap einseitig p < 0,025.
- **H4-D09:** Vorzeichen je Wochentag aus der Entwicklung, Bootstrap zweiseitig, Holm über 5, p < 0,05.
- **Validierung (einmal, nur für in der Entwicklung bestandene Hypothesen, mit der besten bestandenen Entwicklungskonfiguration):** besteht, wenn
  - das Netto-Mittel bei 2 Ticks je Seite > 0 ist **und**
  - der Block-Bootstrap (Ereignistage bzw. Tages-PnL) einseitig p < 0,05 ergibt **und**
  - p_ctrl < 0,10 gegenüber den Kontrollen gilt (entfällt bei D06/D08/D09).

**Budget Charge 1:** 83 Konfigurationen in Entwicklung und Screening. Jede Hypothese, die besteht, wird genau einmal auf der Validierung gerechnet. Versiegelte Daten werden nur für Endkandidaten geöffnet.

**Prop-Anschluss:**
- Jede Hypothese, die die Validierung besteht, wird als eigenständige MNQ-Strategie in LucidFlex/LucidPro simuliert. Grundlage ist ein Proxy-Ledger von 1999 bis 2021; daraus ergeben sich viele nicht überlappende Startfenster.
- Zusammen mit P0 wird sie über dasselbe Konto nur im Zeitraum 2026 simuliert, weil P0 nur dort existiert. Das ist explorativ.

### Nachtrag 2026-12-15 (nach dem Entwicklungs- und Validierungslauf von Charge 1)

**Befund zur Auswahlregel:** „Höchstes Netto-Mittel unter den bestandenen Konfigurationen“ bevorzugt systematisch die kleinste Stichprobe.
Bei H4-D05 wurde deshalb k = 2,0 gewählt: 25 Ereignisse in der Entwicklung, 18 in der Validierung; die Validierung bestand nicht.
H4-D05 bleibt nach registrierter Regel **verworfen**.

**Neue Auswahlregel ab jetzt:** Für alle folgenden Validierungen gilt die kleinste Holm-p in der Entwicklung; bei Gleichstand entscheidet die größere Ereigniszahl, danach das höhere Mittel.

**H4-D05R (Nachfolge-Hypothese, Konfiguration fest):** Umkehr nach großer Sitzungsbewegung.
- Regel: Vortag Eröffnung→Schluss < −1,5 × ATR → Long, > +1,5 × ATR → Short; kein Stop; Ausstieg zum Schluss.
- Herkunft: nach der neuen Auswahlregel beste Entwicklungskonfiguration (Holm-p < 0,001, n = 128).
- Test: einmal auf der Validierung 2017–2021 mit den registrierten Validierungskriterien.
- **Offenlegung:** Die Validierung ist teilweise vorbelastet; die 18 Ereignisse der k = 2,0-Variante sind eine Teilmenge der k = 1,5-Ereignisse und wurden gesehen.
- Bei Bestehen wird D05R zusätzlich auf SPY (S&P-500-Proxy, Entwicklung + Validierung) als Querprüfung gerechnet. Erst danach wird es Endkandidat für die versiegelten Daten.

### Präzisierung H4-D03 (2026-12-16, vor dem ersten Lauf; FOMC-Termine bis dahin nicht verfügbar)

- Datenquelle: `fomc.parquet` (federalreserve.gov, Klasse E, 241 Statements 1997–2026).
- **Nur die 223 regulär geplanten Sitzungen** (`scheduled = True`). Die 18 außerplanmäßigen Mitteilungen sind am Morgen des Handelstags nicht bekannt; ein Einstieg zur Eröffnung wäre Look-ahead.
- Unverändert: Long von Eröffnung bis Schluss am Statement-Tag, Stop {kein, 1 ATR} = 2 Konfigurationen. Kriterium und Splits wie in Charge 1; Auswahl nach der neuen Regel (kleinste Holm-p).
- Die Uhrzeit des Statements ist für den Tageshandel ohne Bedeutung. Vor 2013 ist sie unverifiziert (14:15 ET nach Regel).

## Charge P – Erweiterungen auf P0 (nur explorativ, Klasse F/B; registriert 2026-12-16 vor dem Lauf)

Datengrundlage: P0-Ledger 2026 (172 Trades, 231 Sessiontage). Diese Daten sind bereits intensiv beforscht; es gibt **keinen Holdout**.
Ergebnis höchstens EXPLORATORY. Kriterium laut Protokoll („Filter auf P0“): ≥ 30 entfernte Trades, P0-Netto steigt bei 1 **und** 2 Ticks;
verpasste Gewinner und der Frequenzverlust werden ausgewiesen. Zusätzlich: fair60-Pass-Rate LucidFlex mit 3 MNQ auf identischen Startfenstern.

| ID | Mechanismus (Literatur) | Regel | Raster |
|---|---|---|---|
| H4-P01 | L4-M22 Event-Tag-Risiko (CPI/FOMC/NFP) | An Tagen mit geplantem CPI, NFP oder FOMC-Statement keine P0-Trades | 1 Konfiguration |
| H4-P02 | L4-M57 Tagesverlust-Stopp | Nach dem 1. bzw. 2. Verlusttrade eines Tages keine weiteren P0-Trades | 2 Konfigurationen |

Nicht in dieser Charge: L4-M38/M60 Zeit-Exit (braucht Preispfade je Trade, nächster Schritt) und L4-M03 Range-Ziel.

## Charge 2 – Mechanismen aus der Literaturdatenbank (registriert 2026-12-16 vor dem Lauf)

**Daten:** Kaggle NQ 1m (tgtanalytics, 26.12.2022–11.12.2025, Klasse C mit Herkunftsvorbehalt, nur intern). Diese Daten sind **unabhängig** von den 2026-Sessions.
Aufteilung laut Protokoll Zeile „C NQ-Minuten“: Entwicklung = erste 60 % der Handelstage, Validierung = Rest, **kein Holdout**.
Beste erreichbare Stufe ist daher 3 (PROMISING). SHADOW_ONLY erfordert zusätzliche, unabhängige Daten.

**Ausführung und Kosten:**
- Einstieg zur Eröffnung der Minute nach dem Signal, Ausstieg zur Eröffnung der Ausstiegsminute. Nur Zeitausstieg, kein Stop; die MAE wird ausgewiesen.
- Kosten MNQ: 0,50 USD je Seite, Slippage 1/2 Ticks je Seite. Höchstens eine offene Position je Hypothese und Konfiguration.

**Datenregeln (vorab):**
- RTH 09:30–16:00 ET.
- Tage mit einer 1m-Rendite über 2 % Betrag werden als Daten- oder Rollfehler ausgeschlossen.
- Tage mit weniger als 95 % der RTH-Minuten werden ausgeschlossen.
- σ = Standardabweichung derselben Größe über die 20 vorangehenden Handelstage (kausal).

**Entwicklungskriterium:**
- Matched Controls: gleiche Uhrzeit und Richtung an zufälligen Tagen gleichen Wochentags und Vola-Terzils derselben Aufteilung (1 000 Ziehungen, Seed 4242).
- p_ctrl < 0,025 nach Holm innerhalb der Hypothese, Mittel > 2× Round-Trip-Kosten (1 Tick) und ≥ 100 Trades.
- Auswahl für die Validierung: kleinste Holm-p, dann größeres n, dann höheres Mittel.

**Validierung:** ≥ 40 Trades, Netto-Mittel > 0 bei 2 Ticks, Block-Bootstrap p < 0,05, p_ctrl < 0,10; ohne die besten 5 Tage weiterhin Netto > 0.

| ID | Mechanismus | Regel | Raster (Anzahl) |
|---|---|---|---|
| H4-C01 | L4-M02 London-Open-Vorzeichen | Vorzeichen der Rendite 08:00→08:30 UTC; ab 08:30 UTC in diese Richtung, nur wenn \|r\| > θ·σ | θ {0; 0,5} × Ausstieg {11:00 UTC; 11:00 ET} = 4 |
| H4-C02 | L4-M12 Short-only Opening-Reversal (0DTE) | Wenn r(09:30→09:30+w) > θ·σ: Short ab 09:30+w, Ausstieg X. Der Long-Spiegel wird nur als Kontrolle berichtet, nicht ausgewählt | w {5; 15 min} × θ {0; 1} × X {10:30; 11:00 ET} = 8 |
| H4-C03 | L4-M13 Asymmetrische Erholung nach Abwärtsstoß | 5-min-Rendite (09:45–15:30 ET, Raster ab 09:30) z-normiert über σ derselben Tageszeit; z < −k: Long für h min. Der Spiegel z > +k Short wird nur als Kontrolle berichtet | k {2; 2,5; 3} × h {15; 30} = 6 |

**Nicht registriert:**
- L4-M55 Sektor-ETF-Sentiment: INSUFFICIENT_DATA, nur 3 der 11 Sektor-ETFs sind frei geladen.
- L4-M17 Vola-Überraschung: UNTESTED, nächster Schritt.
- Mikrostruktur-Mechanismen L4-M24 bis M36: WAITING_FOR_TICKS.

## Charge 3 – Phase 2: unabhängige Prüfung, P0-Ausstiege/-Größe, neue Mechanismen (registriert 2026-12-20 00:55 MEZ, vor jedem Lauf)

**Vorab erfüllte Paritätsprüfungen (keine Hypothesentests):**
- `experiments/p0sim.py` reproduziert P0 bei 1 und 2 Ticks Trade für Trade (172 Trades, gleiche IDs/Reihenfolge, 0 Abweichungen, 4.386 / 4.232 USD).
- `experiments/oipp.py` mit Kerzen-VWAP (typischer Preis × Volumen) findet auf den 2026-Sessions **dieselben 34 OIP-P-Signale** wie die C#-Engine mit Footprint-VWAP (Zeit, Richtung, Stop identisch).
- NQ-Kaggle-Audit (`data/nq_kaggle_audit.py`): echte Front-Month-Daten, rückwärts additiv rolladjustiert, Label = Bar-Ende, abgeschnitten am Tabellenlimit.

### Gruppe O – unabhängige Prüfung einer bestehenden Strategie (Klasse C, 2023–2025, vor der 2026-Entwicklung)
| ID | Regel | Raster |
|---|---|---|
| H4-O01 | **OIP-P unverändert** (eingefroren 07.12.2026) auf Kaggle-NQ 1m, Sessions London 08:00–11:00 Europe/London und New York 09:30–12:00 America/New_York, Close-out 5 min vor Ende, Bar-Start = Label − 1 min, Session-VWAP aus Kerzen, 1 MNQ, Ziel 2R ab Fill, Stop vor Ziel | 1 Konfiguration; 1/2/3 Ticks berichtet |
Ausschluss: Sessions mit < 95 % der Minuten oder einer 1m-Rendite > 2 %. Kriterium „unabhängig bestätigt“ (alles nötig): n ≥ 40; Netto-Mittel bei 2 Ticks > 0; Tages-Block-Bootstrap p < 0,05; Matched Controls (gleiche Session-Uhrzeit, Richtung, Stopdistanz und 2R an zufälligen Sessions gleichen Typs, Wochentags und Vola-Terzils, 1 000 Ziehungen, Seed 4242) p_ctrl < 0,10; ohne die besten 5 Tage Netto > 0. Sonst NICHT BESTÄTIGT. Ein Bestehen bestätigt nur die OIP-P-Komponente, nicht P0 (V1 ist ohne echtes Volumenprofil nicht prüfbar). Sensitivität (nur berichtet): Bar-Start = Label.

### Gruppe E – P0-Ausstiege, Größe, Value-Area-Rand (nur explorativ, Klasse B/F, 2026, keine Beförderung möglich)
| ID | Regel | Raster |
|---|---|---|
| H4-E01 | L4-M60/M38 Zeit-Exit: P0 unverändert, zusätzlich Ausstieg zum Schluss der N-ten Kerze nach Einstieg | N {30; 60} |
| H4-E02 | L4-M03 Range-Ziel: Zielabstand = min(2R, 0,5 × Median der Session-Range (Hoch−Tief) der 10 vorangehenden Sessions desselben Typs) | 1 |
| H4-E03 | L4-M20/M21 HAR-Sizing im Konto: Kontrakte je Tag = clip(round(3 × m / σ̂), 2, 4); σ̂ = 0,5·Range(t−1) + 0,5·Mittel Range(t−5..t−1) der NY-Session, m = expandierender Median von σ̂ bis t−1 | 1 |
| H4-E04 | L4-M37 Value-Area-Rand: Profil der New-York-Session des vorherigen Wochentags (echtes Footprint-Volumen, wie V1). Schließt eine 1m-Kerze außerhalb der VA und die nächste wieder innerhalb, Einstieg zur nächsten Kerze Richtung POC; Stop = Extrem seit Verlassen der VA ± 1 Tick; Ziel = POC; erstes Signal je Session; Close-out | 1 |
Bewertung: Netto bei 2 Ticks, PF, maxDD, fair60 (Flex, 3 MNQ), Flex_total-Cash nach 120 Tagen. EXPLORATORY nur, wenn Netto (2 T) steigt, fair60-PASSED nicht sinkt und FAILED nicht steigt; sonst REJECTED. E04 als eigenständige Strategie: EXPLORATORY nur bei n ≥ 30, Netto (2 T) > 0 und ohne beste 5 Tage > 0.

### Gruppe N – neue Mechanismen (Kaggle-NQ 1m, Entwicklung/Validierung 60/40 wie Charge 2; Tagesdaten mit dev ≤ 2016 / val 2017–2021 / sealed 2022–13.12.2026)
Kosten, Ausführung, Datenregeln, Entwicklungs- und Validierungskriterium wie Charge 2 (Matched Controls, Holm innerhalb der Hypothese, Mittel > 2× RT, n ≥ 100 intraday).
| ID | Mechanismus | Regel | Raster |
|---|---|---|---|
| H4-N01 | Overnight-Drift zur Europa-Eröffnung (Boyarchenko u. a.; Larsen 2024) | Long 02:00 ET, Ausstieg X | X {03:30; 04:00 ET} = 2 |
| H4-N02 | Spät-Session-Umkehr von Tag zu Tag (Xiang u. a. 2025) | Vorzeichen r(13:00→15:59 ET) gestern; heute Gegenrichtung 13:00→15:59 ET (bzw. 15:00→15:59 mit gestrigem 15:00→15:59) | Fenster {3 h; 1 h} = 2 |
| H4-N03 | L4-M17 Vola-Überraschung | s = RV(09:30–10:30) / Mittel derselben RV der 20 Vortage; s > θ → Richtung r(09:30→10:30) ab 10:30 bis X | θ {1,25; 1,5} × X {12:00; 15:59} = 4 |
| H4-N04 | Alternative Kennzahl: Kaufman Efficiency Ratio | ER(09:30–10:30) = \|Nettobewegung\| / Σ\|1m-Bewegungen\|; ER ≥ e → Fortsetzung ab 10:30 bis X | e {0,25; 0,35} × X {12:00; 15:59} = 4 |
| H4-N05 | Halbstunden-Persistenz (Heston/Korajczyk/Sadka; Khan) | Je RTH-Halbstunde: Richtung = Vorzeichen des Mittels derselben Halbstunde über L Vortage, nur wenn \|t\| ≥ 2 | L {10; 20} = 2 |
| H4-N06 | Statistisches Regime (HMM) | 2-Zustands-Gauß-HMM auf NQ-Tagesrenditen, jährlich expandierend neu geschätzt, gefilterte Wahrscheinlichkeit; Long Schluss→Schluss am Folgetag, wenn P(ruhiger Zustand) > 0,5 | 1 |
| H4-N07 | Cross-Asset (Tagesdaten) | Long NQ Schluss→Schluss am Folgetag, wenn gestern (a) ZN steigt, (b) DXY fällt, (c) SMH−QQQ-Relativrendite > 0 | 3 (Holm über 3) |

**Nicht in Charge 3:** Mikrostruktur L4-M24–M36 (WAITING_FOR_TICKS); COT-/Options-/Sentiment-Mechanismen aus der neuen Literatur (Daten nicht frei); V1/P0 auf Kaggle (POC aus OHLC wäre erfunden).
