# GENESIS Studie 6 – Vorregistrierung (Batch-Test: 11 Hypothesen auf dem 1-Minuten-Cache)

**Status:** vorab registriert am 24.12.2026, **vor** jedem Ergebnis dieser Studie. Die Hypothesen wurden ausgewählt, **bevor**
DEV-Renditen für diese Studie angesehen wurden.

**Lock:** `STUDY6_PROTOKOLL.lock.json`, mit SHA256 dieses Dokuments sowie von `research/genesis-engine/bars1m.py`, `batch1m.py`
und `test_batch1m.py`. `experimentRunsAtFreeze` im Lock nennt den Registerstand beim Einfrieren.

**Mehrfachtest-Bilanz:**
- Vor Studie 5 standen 32 Konfigurationen im Log. Studie 5 fügt 6 hinzu, Studie 6 fügt **11** hinzu, zusammen **N = 49**.
- Mit der nachrichtlich gezählten Vorauswahl aus Studie 5 (18 ALPHA-IV-Konfigurationen) sind es **N = 67**.
- Beide Werte gehen in die Deflated Sharpe Ratio ein.

## Zweck und Lehre aus den Studien 2–5

- Jede bisherige Studie hat die Roh-Ticks neu gelesen; eine Studie dauerte so etwa 2 h.
- Studie 6 baut deshalb einmal einen **1-Minuten-Balken-Cache** (nur DEV) und prüft viele vorab festgelegte Hypothesen in einem Lauf.
- `C_RT` ≈ 3,56 Ticks. Deshalb gelten für alle Hypothesen:
  - Haltedauer ≥ 30 min, erwartete Bruttobewegung ≥ 15–20 Ticks je Trade;
  - höchstens etwa 5 Trades je Tag.
- Ausgeschlossen sind:
  - die Studien 2–4 (G01, G05, G06, G08, G11, G20);
  - die Studie 5 (Vola-Überraschung H4-N03, Erststunden-Orderfluss OF1, Nacht-Orderfluss OFN);
  - ALPHA IV: M01, M02, M04–M06, M10–M13, M22, M57;
  - ORB/Gap (M08, Marx 2026), VWAP-Reversion (M18, ALPHA III negativ), NR-Ausbruch (M26);
  - Turn-of-Month, Feiertag, Wochentag, Opex (M42–M45), Halbstunden-Persistenz (M69), 3-h-Umkehr (M70), Overnight-Drift (M71);
  - VA→POC (M37) und alle PULSE-Module.
- Quelle der Ausschlussliste: `research/alpha4/literature/mechanisms.json`, die Register- und Studiendokumente sowie Hindsight.

## 0. Gemeinsame Festlegungen

| Punkt | Festlegung |
|---|---|
| Daten | `MNQ.CONT` fob-tickdb-2, nur Status `COMPLETE_SINGLE_SOURCE`/`COMPLETE`, Tag für Tag über den Resource Guard zum 1m-Cache (`bars1m.py`, außerhalb des Repos) |
| Zeitraum | **nur DEV 01.01.2021–30.06.2024** (`check_use(..., "development")`). VAL/FINAL/CMP/FWD bleiben geschlossen |
| Aufwärmen | die ersten 40 gültigen DEV-Tage dienen nur als Historie |
| Schwellen | Quantile **expandierend** über die gültigen Vortage ab DEV-Beginn, mindestens 40 Werte. Stopgrößen aus den letzten 20 gültigen Vortagen. Nie aus dem laufenden Tag |
| Entscheidung | zur Zeit T (Minutengrenze, ET); sichtbar sind nur Balken mit Minutenbeginn < T |
| Einstieg | Eröffnung des ersten Balkens mit Beginn ≥ T (= erster Trade ≥ T), ± Slippage |
| Stop | Prüfung ab dem Einstiegsbalken. Fill = min(Eröffnung, Stop) − Slippage (Long; Short gespiegelt) |
| Ziel | keines (alle Hypothesen haben Zeitausstieg). Die Engine kann Ziele (nur bei Durchhandeln; im selben Balken wie der Stop zählt der Stop), sie werden hier nicht benutzt |
| Zeitausstieg | Eröffnung des ersten Balkens mit Beginn ≥ Ausstiegszeit ∓ Slippage. Flat = min(15:59 ET, Sitzungsende − 1 min) |
| Positionen | je Hypothese höchstens eine; Signale während einer Position verfallen |
| Kosten | Gebühren/Tickwert aus `config/fees/amp-rithmic-mnq.example.json` und `config/instruments/mnq.example.json`, 1 MNQ |
| Primär | Slippage 1 Tick je Seite (S1). Gate zusätzlich mit 2 Ticks (S2); Bericht auch mit 3 (S3) |
| Stopgrößen | `SD_h` = 2 × Mittel von \|p(t+h) − p(t)\| über das RTH-Minutenraster der letzten 20 Vortage (h = 30 oder 60), mindestens 8 Ticks. Katastrophen-Stop = 2 × mittlere RTH-Spanne der letzten 20 Vortage |

**Ausführungsabgleich:** `batch1m.py execcheck` misst vor dem Lauf die Abweichung zwischen Balken-Ausführung und `fastexec`
(Tick-Ausführung, Latenz 0, gleiche Slippage).
- Stichprobe: 6 DEV-Tage × 20 Zufallstrades.
- Die Trades sind unabhängig von den Hypothesen.
- Ein Bestehen in der Balken-Ausführung reicht nicht: Vor jeder VAL wird die Hypothese tickgenau mit `fastexec` nachgerechnet.

## 1. Hypothesen (Parameter ex ante, kein Raster)

| ID | Mechanismus / Literatur | Regel (Richtung, Haltedauer, Stop) |
|---|---|---|
| **H01** | L4-M16 Volumen-konditionierte Autokorrelation: Bewegungen mit hohem Volumen ohne Information kehren um (Campbell/Grossman/Wang 1993; Llorente et al. 2002) | **Entscheidung:** T ∈ {10:00, 10:30, …, 15:00}. `r30` = p(T) − p(T−30 min), `V30` = Volumen [T−30, T). **Ereignis:** \|r30\| ≥ q80 und V30 ≥ q80 des Buckets T. **Handel:** Richtung −sign(r30), 30 min, Stop `SD_30` |
| **H02** | dasselbe Modell, Gegenstück: Bewegungen mit niedrigem Volumen sind informiert und setzen sich fort (Llorente et al. 2002) | wie H01, aber V30 ≤ q50; Richtung +sign(r30), 30 min, Stop `SD_30` |
| **H03** | L4-M25 Signierte Semivarianz (Patton/Sheppard 2015; Bollerslev/Li/Zhao 2020): positive signierte Variation geht niedrigeren Folgerenditen voraus | **Merkmal:** `SJV` = (RS⁺ − RS⁻)/(RS⁺ + RS⁻) aus 1-min-Renditen 09:31–12:00. **Handel:** SJV ≥ q⅔ → Short, SJV ≤ q⅓ → Long; Entscheidung 12:00, Ausstieg Flat (15:59), Katastrophen-Stop |
| **H04** | L4-M51 Preisdruck-Umkehr nach Daten (08:30-Termine). Literatur uneinheitlich: Andersen et al. 2003 finden schnelle Anpassung ohne Umkehr. Riskante Hypothese | **Merkmal:** r = p(08:35) − p(08:30). **Ereignis:** \|r\| ≥ q60 (alle Tage, kein Kalender). **Handel:** Richtung −sign(r), Entscheidung 08:35, Ausstieg 09:25, Stop max(8, \|r\|) |
| **H05** | wie H04 für 10:00-Termine | **Merkmal:** r = p(10:05) − p(10:00), q60. **Handel:** Richtung −sign(r), Ausstieg 10:35, Stop max(8, \|r\|) |
| **H06** | L4-M09 Fehlausbruch: ein Ausbruch über das Overnight-Extrem trotz aggressivem Fluss in Ausbruchsrichtung, der sofort scheitert, gilt als absorbiert | **Daten:** ONH/ONL = Hoch/Tief der Globex-Nacht bis 09:30; 5-min-Blöcke 09:45–14:30. **Short:** Block-Hoch ≥ ONH + 2, Blockschluss < ONH, Blockdelta > 0. **Long:** gespiegelt. **Handel:** je Seite höchstens einmal je Tag, 60 min, Stop hinter dem Block-Extrem + 2 Ticks (mindestens 8) |
| **H07** | L4-M36 Absorption auf Stundenskala: ein neues RTH-Hoch bzw. -Tief gegen das Stundendelta zeigt passive Gegenseite | **Entscheidung:** T ∈ {11:00, …, 15:00}. **Short:** neues RTH-Hoch in [T−60, T) und Delta60 < 0. **Long:** neues Tief und Delta60 > 0. **Handel:** 60 min, Stop `SD_60` |
| **H08** | L4-M35 Ordergrößen-Imbalance: große aggressive Orders sind informierter (Chan/Fong 2000) | **Entscheidung:** T ∈ {10:30, …, 14:30}. **Merkmal:** `LI` = (BigBuy − BigSell)/(BigBuy + BigSell) über [T−60, T), Trades ≥ 10 Kontrakte, mindestens 20 Kontrakte Grossvolumen. **Ereignis:** \|LI\| ≥ q80. **Handel:** Richtung sign(LI), 60 min, Stop `SD_60` |
| **H09** | L4-M33 Trade-Intensität: kurze Dauern bzw. hohe Intensität bedeuten Informationsankunft (Dufour/Engle 2000; Engle 2000) | **Entscheidung:** T alle 15 min, 09:45–15:30. **Merkmale:** z = (N15 − μ)/σ des Buckets (20 Vortage); OI15 = (Kauf − Verkauf)/Volumen. **Ereignis:** z ≥ 2,5 und \|OI15\| ≥ 0,10. **Handel:** Richtung sign(OI15), 30 min, Stop `SD_30` |
| **H10** | G03-Gedanke (CVD-Falsifikation) auf Tagesskala: Preisbewegung ohne aggressive Unterstützung ist fragil (Chordia/Roll/Subrahmanyam 2002) | **Merkmale (12:00):** `r_m` = p(12:00) − RTH-Eröffnung, `OI_m` über 09:30–12:00. **Ereignis:** \|r_m\| ≥ 8 und sign(r_m) ≠ sign(OI_m). **Handel:** Richtung sign(OI_m), Ausstieg Flat, Katastrophen-Stop |
| **H11** | L4-M109 Drift-Burst (Christensen/Oomen/Renò 2022): Drift-Bursts werden überwiegend umgekehrt | **Entscheidung:** T alle 15 min, 10:30–15:00. **Merkmal:** t = (p(T) − p(T−60))/√Σr₁² über die 60 Minutenrenditen. **Ereignis:** \|t\| ≥ q98 (gepoolt). **Handel:** Richtung −sign(t), 60 min, Stop `SD_60` |

**Offenlegungen:**
- **H01/H02 vs. M69 und G05:** H01/H02 beruhen auf derselben Volumen-Logik (zwei Seiten eines Modells).
  - M69 (unbedingte Halbstunden-Persistenz) ist verworfen. Neu ist hier die Bedingung auf das Volumen.
  - G05 lief auf Minutenskala und nach Orderfluss.
- **H04/H05 vs. G05:** Diese Hypothesen nutzen feste Termin-Uhrzeiten und eine 5-min-Skala mit 30–50 min Haltedauer. G05 nutzte Extrem-Minuten zu beliebiger Zeit und 5 min Haltedauer.
- **H06 vs. ORB/PULSE SWEEP:** H06 ist kein Ausbruch, sondern das Scheitern eines Ausbruchs auf Stundenskala mit Flussbedingung. PULSE SWEEP lief auf Sekunden- bis Minutenskala.
- **H08 vs. Studie 5 OF1:** OF1 nutzt den Gesamtfluss der ersten Stunde bis Tagesende. H08 nutzt nur Großorders in rollenden 60-min-Fenstern mit 60 min Haltedauer. Der Mechanismus „informierter Fluss“ ist verwandt, die Größe ist unabhängig.
- **H11 vs. M70:** M70 war die Umkehr der 3-h-Rendite am Folgetag. H11 normiert die 60-min-Rendite mit der realisierten Vola innerhalb desselben Tages.
- **BIG_LOT = 10:**
  - Festgelegt nach einem Blick auf die Verteilung der Tradegrößen eines einzigen DEV-Tags (2022-06-15: q99 = 3, q99,9 = 9 Kontrakte).
  - Dabei wurden keine Renditen betrachtet.
  - Der Wert wurde vor dem Einfrieren festgeschrieben.
- **Cache vor dem Einfrieren:** Der 1m-Cache wurde ab 24.12.2026 vor dem Einfrieren gebaut. Er ist reine Datenaggregation; kein Merkmal und keine Rendite einer Hypothese wurde dabei berechnet.
- **Kein Datenblick:** Vor dem Lauf gab es keinen Probelauf der Hypothesen auf DEV-Daten. Die Tests laufen nur auf synthetischen Daten.

## 2. Kontrollen

1. **Zufallsrichtung:**
   - 20 Seeds;
   - gleiche Einstiegszeitpunkte, Stopabstände und Ausstiege wie die realen Trades, Seite zufällig;
   - jeder Kontrolltrade einzeln, Slippage S1.
2. **Zeit-Placebo:**
   - 20 Seeds;
   - je realem Trade eine zufällige Entscheidungsminute im Placebo-Fenster der Hypothese, gleiche Seite, gleicher Stop, gleiche Haltedauer bzw. Flat.
   - Fenster (ET):

     | Hypothese | Fenster |
     |---|---|
     | H01/H02 | 10:00–15:00 |
     | H03/H10 | 10:00–14:00 |
     | H04 | 03:00–09:00 |
     | H05 | 09:45–15:00 |
     | H06 | 09:50–14:30 |
     | H07 | 10:30–15:00 |
     | H08 | 10:30–14:30 |
     | H09 | 09:45–15:30 |
     | H11 | 10:30–15:00 |

3. `p_dir` bzw. `p_time` = Anteil der Seeds mit Netto ≥ echtem Netto (S1). **`p_ctrl` = max(p_dir, p_time)** (konservativ).

## 3. Gate (je Hypothese)

- ≥ 200 Trades
- PF ≥ 1,10 (S1)
- Erwartung > 0 (S1)
- Netto > 0 bei 2 Ticks Slippage (S2)
- `p_ctrl` < 0,10
- **Holm-p ≤ 0,20 über alle 11 Hypothesen.** Grundlage: einseitiger zirkulärer Block-Bootstrap (5-Tage-Blöcke) der Tagesnetto-Reihe S1, inklusive Tage ohne Trade.
- **Kill:** netto negativ in ≥ 2 der 4 DEV-Jahre (2021, 2022, 2023, 2024-H1)

**Zusätzlich berichtet (kein Gate):**
- Deflated Sharpe (Bailey/López de Prado) auf die Tages-Sharpe mit N = 49 und N = 67; Varianz der Versuchs-Sharpes aus dem Batch;
- je Jahr, je Seite, Ausstiegsgründe, Trades je Tag, mittlere Bruttobewegung.

## 4. Tests vor dem Einfrieren (`test_batch1m.py`, nur synthetische Daten)

- Balkenbau gegen Handrechnung: OHLC, Kauf-/Verkaufs- und Großvolumen, ET-Minute, Nacht-Kennzeichen.
- Ausführung:
  - Stop nur ab Einstieg;
  - Gap-Fill an der Eröffnung;
  - Stop vor Ziel im selben Balken;
  - Ziel nur bei Durchhandeln;
  - Zeitausstieg mit Slippage;
  - Flat-Grenze und Gebühren.
- Eine Position je Hypothese.
- **Präfix-Kausalität:** Jedes Merkmal mit Zeit T bleibt identisch, wenn alle Balken ab T fehlen oder verändert werden.
- Historie nur aus Vortagen: `run_day` liefert die Signale mit der Historie vor dem Tag; ein Leck wäre erkennbar.
- Kontrollen vollständig (20 Seeds); Kostenreihenfolge S1 ≥ S2 ≥ S3.
- **Mutationsprobe**, alle Mutanten müssen erkannt werden:
  - Lookahead;
  - Fill im Entscheidungsbalken;
  - Gebühr 0;
  - Stopprüfung vor dem Einstieg;
  - Ziel vor Stop;
  - Stop-Fill ohne Gap;
  - falsches Slippage-Vorzeichen beim Zeitausstieg;
  - Historie mit dem laufenden Tag.

## 5. Ablauf

1. Lock (`freeze_files`), danach `bars1m.py validate` (Balken gegen Roh-Ticks) und `batch1m.py execcheck`.
2. `batch1m.py run` (verweigert ohne gültigen Lock), dann `report --log`.
   - Das Experimentlog wird nur am Ende ergänzt (neu lesen, anhängen, nie umschreiben).
3. `STUDY6_ERGEBNIS_DEV.md` wird auch bei negativem Ergebnis geschrieben.
4. **Besteht eine Hypothese:** Stopp und Meldung an den Hauptstrang, keine VAL. Vor jeder VAL folgt die tickgenaue Nachrechnung mit `fastexec`.
5. **Besteht nichts:** Ergebnis dokumentieren, keine Nachoptimierung.
