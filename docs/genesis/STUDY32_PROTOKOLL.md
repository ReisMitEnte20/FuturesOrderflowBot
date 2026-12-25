# GENESIS Studie 32 – S26-Abfolge auf ES (2RxV), NQ als Partnermarkt, Kontext-Atlas (Protokoll, vor dem ES-Lauf eingefroren)

**Art:** beschreibend / Entwicklung, **nur DEV** (2021-01-01 … 2024-06-30). **Kein Gate, keine Auswahl einer Regel.**
Reservierte Blöcke (VAL, FINAL, CMP, FWD) bleiben zu. Y2019/Y2020 und Tage ab 2024-07-01 werden nicht gelesen.

## Anlass

- Studie 30 misst den Kontext-Atlas der S26-Setups auf NQ (MNQ). Der Nutzer liest NQ auf 4RxV und ES auf 2RxV und will beide Märkte zusammen auswerten (2026-12-25).
- Ein Merkmal, das nur auf einem Instrument trennt, ist eher Zufall. Dieselbe Richtung auf zwei Instrumenten ist ein strengerer Prüfstein. ES liefert zusätzliche Ereignisse (mehr Aussagekraft).

## Frage

Trennen dieselben Kontextmerkmale wie in Studie 30 auch auf ES gute von schlechten Setups der S26-Abfolge? Und zwar **in beiden DEV-Hälften** (DEV-A 2021–2022, DEV-B 2023–06/2024), **für beide Ausstiege** und **in derselben Richtung wie auf NQ**?

## Daten

- **ES-Ticks** (ES.CONT, dieselbe ATAS-Pipeline, verlustfrei geprüft): alle ES-Tage mit Status COMPLETE in DEV (`xmarket.good_days('ES', …)`). Gelesen wird je ein Tag über den ResearchGuard.
- **Partner NQ** (MNQ-Ticks, MNQ.CONT): nur an Tagen, die auch für MNQ COMPLETE sind. Sonst stehen die Partnermerkmale auf NA.
- **Teile:** 4 Teile über die ES-Tagesliste, je bis zu 20 Vorlauftage aus DEV (Teil 1 ohne Vorlauf), wie S26/S30.
- **Handel:** MES auf ES-Preisen. Tickwert und Gebühren kommen aus `config/instruments/mes.example.json` und `config/fees/amp-rithmic-mes.example.json`, geladen wie bei MNQ (`backtest.CostModel`). Eine ES-Konfiguration gibt es nicht.

## Setups

- Logik unverändert aus `study26.process_day` (eingefroren, STUDY26-v1): Retest einer Kontextzone von außen → Heavy Absorption genau dort → Live-Delta-Flip mit Kerzen-Flip. Alle vier Varianten (Quantil 0,4/0,6 × Flip POS/Q25), Hauptauswertung **0.4|POS**.
- **Range-Chart ES: 2RxV** = Periode 2 auf demselben 1-Punkt-Raster (Skala 4) → R = 8 ES-Ticks. Zum Vergleich NQ: 4RxV, R = 16 Ticks.
- **Umsetzung ohne Änderung eingefrorener Dateien:** `study32.apply_params` setzt die Modulparameter nur im Prozess der Studie 32:
  - Shim für `study25.rx` mit Periode 2;
  - Tick-Konstanten in study25/study26/study14/study30, auch die Default-Argumente von `study14.hvn_zones`, `study30.obstacle` und `study30.stack`;
  - parametrisierte Kopie von `study14.touches_lvn`/`lvn_sets` (dieselben Rechenschritte, Literale als Parameter);
  - `study25.INSTR = 'ES'` (Vortag über `rollguard` mit Instrument ES);
  - `study30.ES_PERIOD`/`ES_LVL_TICKS` für den Partner.
- **Population** wie S30, mit ES-Werten:
  - Stopabstand 2–30 Ticks;
  - kein Einstieg ≤ 4 Ticks vom laufenden RTH-POC;
  - beide Ausstiege ausgeführt.

## ES-Parameterregel (vorab festgelegt)

- **Tick-Abstände × 0,5** (R-Verhältnis 8/16), kaufmännisch gerundet (x,5 wird aufgerundet), **mindestens 1**.

| Parameter | Modul | NQ/MNQ (4RxV) | ES (2RxV) |
|---|---|---|---|
| Range R (Periode × Raster) | rangexv über `study25.rx` | 4 × 4 = 16 | 2 × 4 = 8 |
| Zonenpuffer `ZONE_PAD` | study25, study26 | 4 | 2 |
| „von außen“ `OUT_D` | study25, study26 | 8 | 4 |
| Wieder scharf `REARM_D` | study25, study26 | 40 | 20 |
| Absorptionszelle `ABS_TOL` | study25, study26 | 4 | 2 |
| Ungültig `INVALID` | study25 (`INVALID_TICKS`), study26 | 4 | 2 |
| Stop hinter Struktur `STOP_TICKS` | study26 | 4 | 2 |
| VPOC-Meidung `VPOC_AVOID` | study26 | 8 | 4 |
| Stopabstand `DIST_MIN`/`DIST_MAX` | study14 | 4 / 60 | 2 / 30 |
| HVN-Mindestbreite / Verbindungslücke | study14.hvn_zones | 5 / 3 | 3 / 2 |
| LVN: Abstand zum Anlauf (arm) / höchstens (far) / Trennung (sep) | study14.touches_lvn | 8 / 40 / 4 | 4 / 20 / 2 |
| LVN: Mindestspanne des 5-min-Profils | study14.lvn_sets | 8 | 4 |
| Hindernis „mehr als … vor dem Einstieg“ `OBST_MIN` | study30 | 2 | 1 |
| Häufung `STACK_PAD` | study30 | 8 | 4 |
| Partner: Range-Chart | study30.EsDay | ES 2RxV (8 ES-Ticks) | NQ 4RxV (16 NQ-Ticks) |
| Partner: Level-Toleranz | study30 `ES_LVL_TICKS` | 4 ES-Ticks | 8 NQ-Ticks (× 16/8) |

- **Unverändert** (relativ oder keine Ticks):
  - Quantile und rollende Absorptionsschwelle (Mittel + 3 SD der Zellen der letzten 100 Kerzen), Recovery 0,5;
  - HVN-Schwellen und -Abfall in %, LVN-Anteil 15 % des Profilmaximums, LVN-Historie 12 Profile;
  - Trendanteil 2/3, Fenster und Uhrzeiten, Mindestzahlen von Trades, Level-Gewichte, ATR20.
- **`HA_VMIN` bleibt 100 Kontrakte** je 1-Punkt-Zelle (Grenze, siehe unten).
- Tick-Werte, die die S26-Abfolge nicht benutzt (z. B. `study25.D_MIN/D_MAX`, `study14.touch_static`), bleiben unverändert.

## Portprüfung (vor jedem ES-Ergebnis, fail closed)

- Dieselbe Parameter-Schicht läuft mit den **originalen MNQ-Werten** (Periode 4, alle Tick-Konstanten wie eingefroren, Partner ES 2RxV). Daten: die ersten 8 DEV-Tage MNQ ab 2021-01-04, ohne Vorlauf, wie S26 Teil 0.
- **Bedingung 1:** Die Setups sind exakt gleich den gespeicherten S26-Setups (k, Seite, Art, Zone, Strukturpreis, Quellen-Bits), für alle 4 Varianten und an jedem Tag. Zusätzlich ist die Zahl der Retest-Ereignisse je Quelle (PD, ON, PW, VWAP, HVN, LVN) gleich der gespeicherten S26-Zahl.
- **Bedingung 2:** Soweit gespeicherte S30-Zeilen vorliegen, sind Merkmale und Einzelergebnisse exakt gleich (NaN = NaN).
- Das Ergebnis steht in `port_validation.json`, zusammen mit der SHA-256 von `study32.py`. Der ES-Lauf startet nicht, wenn die Prüfung fehlt, nicht bestanden ist oder `study32.py` seitdem geändert wurde.
- **Durchgefallen:** kein ES-Lauf; der Bericht nennt den Grund.

## Ergebnis je Setup (einzeln)

- Wie Studie 30: **R2** (Ziel 2R, höchstens 30 min) und **T60** (Zeitausstieg nach 60 min). Stop 2 Ticks hinter dem Strukturpreis (ES-Regel), Ausführung über `study14.execute`.
- Kosten S1 (1 Tick Slippage), Markt 100 ms nach der Entscheidung, MES-Kosten aus `config/`.
- Keine Tagesgrenze und keine Überlappungsregel. Das ist eine Ereignis-Messung, kein Handelsergebnis.
- Zusätzlich MFE/MAE 30 und 60 min ab Fill (in Ticks).

## Merkmale (kausal zum Entscheidungstrade k)

- Dieselben **37 Merkmale** wie Studie 30, gleiche Namen, gleiche Rechnung (`study30.setup_features`), auf ES gerechnet. Die Tick-Parameter der Merkmale folgen der ES-Regel (siehe Tabelle: Hindernis, Häufung).
- **Partnermerkmale:** Die Namen `es_*` bleiben für den direkten Vergleich. Die Bedeutung ist gespiegelt: In Studie 32 ist `es_*` der **Partnermarkt NQ**.

| Name | Studie 30 (gehandelt NQ, Partner ES) | Studie 32 (gehandelt ES, Partner NQ) |
|---|---|---|
| `es_vwap_al` | ES-Preis gegen ES-VWAP × Seite | NQ-Preis gegen NQ-VWAP × Seite |
| `es_share_al`, `es_er60` | ES-Trendanteil, ES-Effizienzquote 60 min | NQ-Trendanteil, NQ-Effizienzquote 60 min |
| `rs30_al` | Seite × (Log-Rendite NQ − ES), 30 min | Seite × (Log-Rendite ES − NQ), 30 min (gehandelt minus Partner) |
| `smt30_al`, `smt15_al` | SMT gehandelt gegen Partner | gleich (Definition symmetrisch) |
| `es_rb_al`, `es_rb_ext_rel` | letzte abgeschlossene ES-2RxV-Kerze | letzte abgeschlossene NQ-4RxV-Kerze (R = 16 NQ-Ticks), Quantil 0,8 der 100 Vorkerzen |
| `es_flow_al` | ES-Delta der letzten 2 min / Median | NQ-Delta der letzten 2 min / Median |
| `es_at_lvl` | ES ≤ 4 Ticks an eigenem Level | NQ ≤ 8 NQ-Ticks an eigenem Level (Vortag, Overnight, NQ-VWAP) |

## Auswertung (vorab festgelegt, wie Studie 30)

1. **Klassen je Merkmal:** Terzile mit Grenzen **nur aus DEV-A**, unverändert auf DEV-B angewendet. Kategoriale Merkmale behalten ihre Werte. Fehlende Werte bilden die Klasse NA.
2. **Je Klasse und Hälfte:** n, mittleres R, Netto, PF und Trefferquote, für R2 und T60.
3. **Spanne:** mittleres R der obersten minus der untersten Klasse (Welch-t), je Hälfte und Ausstieg.
4. **Markierung „gleiche Richtung“:** Die Spanne hat in DEV-A und DEV-B für **beide** Ausstiege dasselbe Vorzeichen.
5. **Alle Merkmale werden berichtet**, auch die ohne Wirkung.
6. **Vergleich mit dem NQ-Atlas der Studie 30.** Quelle ist `study30_report.json`; fehlt er, wird der Atlas mit `study30.atlas` aus den S30-Tagesdateien nachgerechnet (nur lesend). Je Merkmal steht das Vorzeichen der Spanne je Hälfte und Ausstieg auf NQ und auf ES. Zwei Markierungen:
   - **„beide Instrumente“:** Markierung „gleiche Richtung“ auf NQ **und** auf ES;
   - **„gleiche Richtung über Instrumente“:** zusätzlich haben alle 8 Spannen (2 Instrumente × 2 Hälften × 2 Ausstiege) dasselbe Vorzeichen und dieselben Extremklassen.
7. **Basis** je Hälfte und Ausstieg (n, mittleres R, PF) für ES und NQ nebeneinander; je Jahr nur beschreibend.

## Was danach kommt (Bindung)

- Studie 32 wählt **keine** Regel und ist kein Beleg. Merkmale mit „gleicher Richtung über Instrumente“ sind Kandidaten für eine spätere, eigens eingefrorene Regel. Deren Test läuft nur auf Daten, die dafür noch nicht gelesen wurden.
- Mehrfachtest-Zählung: Dieselben 37 Merkmale werden auf einem zweiten Instrument angesehen.
- Studie 31 (eingefroren, Test auf MNQ Y2019/Y2020) bleibt unberührt. ES-DEV gehört nicht zu ihrem Test.

## Grenzen (vorab benannt)

- Die Halbierungsregel ist eine Setzung aus dem R-Verhältnis der Nutzer-Charts (2RxV gegen 4RxV), keine Kalibrierung. ES bewegt sich in Ticks deutlich weniger als NQ. Abstände wie Zonenpuffer und Stop-Grenzen wirken relativ zur Tagesspanne darum anders.
- `HA_VMIN` = 100 Kontrakte je Zelle bleibt unverändert. Auf ES ist das Volumen je Punkt viel höher; vermutlich entscheidet dort die rollende Schwelle.
- Kosten sind MES-Beispielwerte aus `config/`, keine Brokerabrechnung. Netto in USD ist zwischen MNQ und MES nicht direkt vergleichbar. Der Vergleich läuft in R (Brutto-Ticks / Stopabstand).
- `rollguard` (ES) erkennt Rollen aus Manifest-Metadaten (Eröffnung/Schluss) bis 2024-06-30. Tickdaten außerhalb DEV werden nicht gelesen.
- Ereignisse überlappen sich zeitlich. Die t-Werte sind darum optimistisch. Maßgeblich ist die gleiche Richtung, nicht ein einzelner t-Wert.
- Beim Einfrieren war der NQ-Atlas der Studie 30 noch nicht fertig. Der Vergleich folgt mechanisch Punkt 6.
