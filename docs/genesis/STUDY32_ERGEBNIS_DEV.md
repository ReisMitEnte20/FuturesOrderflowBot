# GENESIS Studie 32 – Ergebnis DEV (beschreibend): S26-Abfolge auf ES 2RxV, NQ als Partnermarkt

**Stand:** 2026-12-26, 02:46 MEZ · Protokoll STUDY32-v1 (eingefroren vor dem ES-Lauf, Commit `bb098e14`, gepusht) · Bericht `A:/FOB-Data/_state/research/study32/study32_report.json` · NQ-Vergleich: `A:/FOB-Data/_state/research/study30/study30_report.json` (Population 554) · Geschrieben vom ES-Agenten; vor dem Commit gegen die Berichtsdateien geprüft (Abschnitt „Gegenprüfung“ am Ende).

## Kurzfassung

- **Portprüfung bestanden.** An 8 von 8 Tagen sind Setups, Ereigniszahlen und S30-Zeilen exakt gleich. Erst danach lief ES.
- **Lauf vollständig:** 882 von 882 ES-Tagen (COMPLETE, DEV), davon 878 mit Partner NQ.
  - Variante 0.4|POS: 231 Setups, Population 201 (DEV-A 129, DEV-B 72).
  - NQ (Studie 30): 554. **ES liefert also weniger Ereignisse, nicht mehr.**
- **Basis ES ist negativ:**
  - R2 in beiden Hälften: −0,17 R (PF 0,73) und −0,25 R (PF 0,58);
  - T60: DEV-A +0,04 R (PF 1,05), DEV-B −0,31 R (PF 0,58).
- **Kein Merkmal trägt über beide Instrumente.** Keines der 37 Merkmale hat auf NQ und ES in beiden Hälften und für beide Ausstiege dieselbe Richtung.
  - Je für sich konsistent sind auf NQ 10 Merkmale, auf ES 11. Gemeinsam sind es nur zwei: `st5_al` und `atr_ratio`.
  - Beide laufen gegeneinander. `st5_al`: Auf NQ sind Setups mit dem 5-min-SuperTrend besser, auf ES schlechter. `atr_ratio`: Auf NQ ist R2 positiv und T60 negativ, auf ES ist alles negativ.
- **Zusätzliche Einordnung (nicht vorab festgelegt):** Eine Permutation der Ergebnisse zeigt, dass die Zahl „konsistenter“ Merkmale auf beiden Instrumenten genau dem Zufall entspricht.
  - NQ: 10, Zufallsmittel 10,7. ES: 11, Zufallsmittel 12,0.
  - Gleiche Richtung über beide Instrumente: gefunden 0, zufällig erwartet 1,3.
- **Folgerung:** Der Kontext-Atlas liefert kein Merkmal, das auf einem zweiten Instrument bestätigt wird. Die 10 NQ-Markierungen der Studie 30 sind mit Zufall vereinbar. Das passt zu den Ergebnissen der Studien 30 und 31: Studie 30 fand mit ihrer eigenen Permutation ebenfalls nur Zufallsniveau, Studie 31 ergab K = 0 (keine Regel, kein Lauf). Studie 32 bestätigt dieses Bild auf einem zweiten Instrument.

## Portprüfung (vor dem ES-Lauf, fail closed)

- Dieselbe Parameter-Schicht lief mit den **originalen MNQ-Werten** auf den ersten 8 DEV-Tagen MNQ (2021-01-04 … 2021-01-13, ohne Vorlauf).
- **Bestanden an 8 von 8 Tagen:**
  - Setups exakt gleich den gespeicherten S26-Setups, alle 4 Varianten;
  - Zahl der Retest-Ereignisse je Quelle gleich S26 (285–456 Ereignisse je Tag, LVN eingeschlossen);
  - S30-Zeilen (alle Merkmale und Einzelergebnisse) exakt gleich.
- Die Parameter-Schicht allein ändert also nichts. Die SHA-256 von `study32.py` in `port_validation.json` ist gleich der eingefrorenen.
- 9 synthetische Tests sind grün: ES-Regel, 2RxV-Kerzen mit 8 Ticks, MES-Kosten aus `config/`, LVN-Kopie gleich dem eingefrorenen Original, Partner NQ auf 4RxV.

## Lauf und Abdeckung

- **Tage:** 882 ES-Tage (COMPLETE in DEV), 4 Teile mit bis zu 20 Vorlauftagen. Partnermerkmale an 878 Tagen; in der Population haben 99 % Partnerwerte.
- **Setups je Variante:** 0.4|POS 231 · 0.4|Q25 226 · 0.6|POS 127 · 0.6|Q25 116.
- **Retest-Ereignisse:** 167.570, davon:
  - H15 72.601, H30 39.569, H60 21.710, LVN 16.633;
  - PD 7.492, H240 2.888, VWAP 2.452, ON 2.003, PW 1.883, H1440 339.
- **Kosten:** MES aus `config/`, Tickwert 1,25 USD, Gebühr 0,39 USD je Seite, S1 mit 1 Tick Slippage.
- **Unterbrechung:**
  - Gegen 01:00 brach der ResearchGuard die laufenden Forschungsprozesse ab, auch die der Studie 30. Grund: weniger als 25 % RAM frei, weil ein anderes Programm etwa 6 GB belegte.
  - Der Neustart lief erst, als mindestens 9,5 GB frei waren (01:26). Fertig war der Lauf um 02:43.
  - Fertige Tagesdateien bleiben erhalten (atomar geschrieben). Der Zustand wird beim Neustart ab dem Vorlauf nachgerechnet, genau wie im Studie-26/30-Verfahren. Die Ergebnisse sind darum dieselben wie ohne Unterbrechung.

## Basis je Hälfte und Ausstieg (Population, je Setup einzeln, S1)

| Instrument | Hälfte | Ausstieg | n | mittleres R | PF | Netto USD | Treffer |
|---|---|---|---|---|---|---|---|
| ES (MES) | DEV-A | R2 | 129 | −0,168 | 0,73 | −485,62 | 0,30 |
| ES (MES) | DEV-A | T60 | 129 | +0,038 | 1,05 | +106,88 | 0,24 |
| ES (MES) | DEV-B | R2 | 72 | −0,253 | 0,58 | −383,66 | 0,33 |
| ES (MES) | DEV-B | T60 | 72 | −0,312 | 0,58 | −484,91 | 0,24 |
| NQ (MNQ, S30) | DEV-A | R2 | 353 | −0,065 | 0,90 | −453,84 | 0,33 |
| NQ (MNQ, S30) | DEV-A | T60 | 353 | −0,223 | 0,72 | −1.567,34 | 0,13 |
| NQ (MNQ, S30) | DEV-B | R2 | 201 | −0,028 | 0,95 | −124,78 | 0,34 |
| NQ (MNQ, S30) | DEV-B | T60 | 201 | +0,334 | 1,45 | +1.374,72 | 0,21 |

- **ES je Jahr (R2 / T60, mittleres R):**
  - 2021: −0,18 / +0,32 (n 50)
  - 2022: −0,16 / −0,14 (n 79)
  - 2023: −0,23 / −0,31 (n 43)
  - 2024 H1: −0,28 / −0,32 (n 29)
- Der positive DEV-B-T60-Wert von NQ wiederholt sich auf ES nicht.
- Netto in USD ist zwischen MNQ und MES nicht direkt vergleichbar. Maßgeblich ist R.

## Merkmalsvergleich NQ – ES (Variante 0.4|POS)

Vorzeichen der Spanne (mittleres R der obersten minus der untersten Klasse) in der Reihenfolge DEV-A R2, DEV-A T60, DEV-B R2, DEV-B T60. „konsistent“ heißt: dieselbe Richtung in beiden Hälften, je Ausstieg (Definition der Studie 30). `es_*` ist der jeweilige Partnermarkt: in Studie 30 ES, in Studie 32 NQ.

| Merkmal | Klassen | NQ (A-R2 A-T60 B-R2 B-T60) | ES (A-R2 A-T60 B-R2 B-T60) | NQ konsistent | ES konsistent | ES-t (A-R2 / A-T60 / B-R2 / B-T60) |
|---|---|---|---|---|---|---|
| `ext` | T3 − T1 | − − + + | + + + − | nein | nein | +1.0 / +0.5 / +1.1 / −0.5 |
| `ext_R` | T3 − T1 | − − + + | + + + − | nein | nein | +0.8 / +0.1 / +0.5 / −0.6 |
| `risk` | T3 − T1 | + − + + | + + + + | nein | **ja** | +0.6 / +0.7 / +0.7 / +0.4 |
| `t_wait` | T3 − T1 | − + − + | − + + + | **ja** | nein | −0.7 / +0.9 / +1.6 / +1.2 |
| `nbars` | T3 − T1 | − − − + | − − − − | nein | **ja** | −1.5 / −0.5 / −0.9 / −1.8 |
| `room` | T3 − T1 | − − + + | − − − − | nein | **ja** | −0.1 / −0.5 / −1.7 / −1.5 |
| `room_R` | T3 − T1 | + − + + | − − − − | nein | **ja** | −0.8 / −1.1 / −2.4 / −1.6 |
| `room_mid_R` | T3 − T1 | + + − − | + + − + | nein | nein | +0.4 / +0.5 / −0.6 / +0.3 |
| `room_strong_R` | T3 − T1 | − + + + | + + − − | nein | nein | +1.0 / +0.4 / −2.7 / −0.9 |
| `vwap_front_R` | T3 − T1 | − + + − | − − − − | nein | **ja** | −0.3 / −0.8 / · / · |
| `stack_w` | T3 − T1 | + + + − | + + − + | nein | nein | +2.3 / +1.5 / −0.8 / +0.1 |
| `stack_n` | T3 − T1 | + − + − | + + − + | **ja** | nein | +1.7 / +0.6 / −0.1 / +0.7 |
| `n_src` | 4 − 1 | + − + + | − − − − | nein | **ja** | −0.4 / −0.4 / · / · |
| `cvol_rel` | T3 − T1 | + + + + | − − + + | **ja** | nein | −1.2 / −0.3 / +0.1 / +0.3 |
| `dmin_rel` | T3 − T1 | − − + + | − + + + | nein | nein | −0.9 / +0.1 / +2.3 / +1.7 |
| `flip_rel` | T3 − T1 | + + − − | + − − − | nein | nein | +0.1 / −0.5 / −0.4 / −0.2 |
| `trend` | 1 − 0 | + + − + | − − − − | nein | **ja** | −0.4 / −0.8 / −1.0 / −0.4 |
| `share_al` | T3 − T1 | + + − + | + + − + | nein | nein | +0.3 / +1.4 / −0.4 / +0.2 |
| `st5_al` | 1 − −1 | + + + + | − − − − | **ja** | **ja** | −0.8 / −0.6 / −0.8 / −0.3 |
| `er60` | T3 − T1 | − + + + | − − − − | nein | **ja** | −1.7 / −0.6 / −0.1 / −0.5 |
| `atr_ratio` | T3 − T1 | + − + − | − − − − | **ja** | **ja** | −1.0 / −0.1 / −0.0 / −0.2 |
| `vwap_ext_atr` | T3 − T1 | + + − − | + − − + | nein | nein | +0.3 / −0.1 / −0.3 / +0.4 |
| `day_move_atr` | T3 − T1 | + + + + | + + − + | **ja** | nein | +0.4 / +0.7 / −0.1 / +0.9 |
| `pd_range_rel` | T3 − T1 | + − − − | + − − + | nein | nein | +1.1 / −0.4 / −0.1 / +0.6 |
| `on_range_rel` | T3 − T1 | + + + − | + − − − | nein | nein | +0.7 / −0.2 / −1.6 / −1.6 |
| `tod` | T3 − T1 | − + + + | + + + + | nein | **ja** | +0.5 / +0.1 / +0.8 / +2.0 |
| `ib_al` | 1 − −1 | + + + + | + + − − | **ja** | nein | +0.1 / +0.5 / −1.8 / −0.3 |
| `es_vwap_al` | 1 − −1 | + + − + | + + − − | nein | nein | +0.6 / +0.6 / −0.3 / −0.3 |
| `es_share_al` | T3 − T1 | + + + + | − + + + | **ja** | nein | −0.7 / +0.3 / +0.3 / +1.0 |
| `es_er60` | T3 − T1 | + + + + | − − + − | **ja** | nein | −1.8 / −0.9 / +0.1 / −0.5 |
| `rs30_al` | T3 − T1 | + − + + | + − − − | nein | nein | +0.3 / −1.0 / −0.8 / −0.7 |
| `smt30_al` | 1 − 0 | − − − − | + − − − | **ja** | nein | +0.2 / −0.4 / −2.6 / −4.5 |
| `smt15_al` | 1 − 0 | − − + − | − − + + | nein | nein | −0.2 / −1.6 / +0.3 / +0.3 |
| `es_rb_al` | 1 − −1 | − + + + | + − + + | nein | nein | +0.6 / −0.3 / +1.6 / +1.9 |
| `es_rb_ext_rel` | T3 − T1 | − − + + | − + − − | nein | nein | −1.1 / +0.2 / −0.7 / −0.9 |
| `es_flow_al` | T3 − T1 | + + − − | + − + + | nein | nein | +0.1 / −1.2 / +0.5 / +0.3 |
| `es_at_lvl` | 1 − 0 | − + + − | − + − − | nein | nein | −0.6 / +0.7 / −3.0 / −2.9 |

- **Auf beiden Instrumenten konsistent:** `st5_al`, `atr_ratio`.
  - **Dieselbe Richtung über beide Instrumente** (alle 8 Spannen gleich, gleiche Extremklassen): **keines**.
  - Bei `atr_ratio` hängt die ES-Markierung an einer Spanne von −0,0003 R (DEV-B, R2).
- **Nur NQ konsistent:** `t_wait`, `stack_n`, `cvol_rel`, `day_move_atr`, `ib_al`, `es_share_al`, `es_er60`, `smt30_al`.
- **Nur ES konsistent:** `risk`, `nbars`, `room`, `room_R`, `vwap_front_R`, `n_src`, `trend`, `er60`, `tod`. Teils stehen dahinter sehr kleine Klassen: `vwap_front_R` in DEV-B 3 gegen 2 Setups, `n_src` 4 Quellen bei 4 Setups.

## Bezug zu den Nutzer-Hypothesen (Bilder 59/60)

- **Flip zu spät, Move gelaufen** (`ext`, `ext_R`, `t_wait`, `nbars`): Weder auf NQ noch auf ES ist der Einstiegsabstand konsistent. Auf ES sind mehr Kerzen zwischen Retest und Flip durchweg schlechter (`nbars`), die t-Werte sind aber klein (−0,5 bis −1,8).
- **Hindernis/VWAP vor dem Ziel** (`room*`, `vwap_front_R`): Auf ES gilt das Gegenteil der These. Mehr Raum bis zum nächsten Level ist schlechter (`room_R`: t −0,8 bis −2,4). Auf NQ ist das Bild uneinheitlich.
- **Absorption stärker gewichten** (`cvol_rel`): Auf NQ konsistent positiv (t 0,2–0,6), auf ES nicht (− − + +).
- **Regime/Trend:** `st5_al` läuft auf den beiden Instrumenten gegeneinander. Das S26-Trendflag (`trend`) ist auf ES in allen vier Zellen negativ, auf NQ uneinheitlich.

## Zusätzliche Einordnung: Zufallsniveau (nicht vorab festgelegt)

- **Verfahren:** Die Ergebnisse (R2 und T60 gemeinsam) wurden je Instrument und Hälfte 1.000-mal zufällig gegen die Merkmale vertauscht. Die Klassen blieben fest (Terzile aus DEV-A wie im Atlas). Es wurden nur die Ergebnisdateien der Studien 30 und 32 gelesen, keine Marktdaten.
- Datei: `A:/FOB-Data/_state/research/study32/study32_null_posthoc.json`.

| Markierung | gefunden | Zufall: Mittel | Zufall: 95 % | Anteil Zufall ≥ gefunden |
|---|---|---|---|---|
| konsistent auf NQ | 10 | 10,7 | 16 | 0,61 |
| konsistent auf ES | 11 | 12,0 | 18 | 0,64 |
| konsistent auf beiden | 2 | 3,6 | 7 | 0,85 |
| gleiche Richtung über Instrumente | 0 | 1,3 | 4 | 1,00 |

- **Lesart:** Etwa 30 % aller Merkmale bekommen die Markierung „konsistent“ schon durch Zufall.
  - Je Ausstieg stimmt die Richtung in beiden Hälften zufällig zu 50 %. Für zwei Ausstiege sind das mindestens 25 %, und weil R2 und T60 auf denselben Setups zusammenhängen, etwas mehr.
  - Die Atlas-Markierungen sind darum für sich kein Beleg.

## Grenzen

- **Ereignisse:** ES liefert weniger Setups als NQ (201 gegen 554 in der Population). Gruppen wie `vwap_front_R` oder `n_src` sind in DEV-B sehr klein.
- **Parameter:** Die Halbierungsregel ist eine Setzung aus dem R-Verhältnis der Nutzer-Charts, keine Kalibrierung. `HA_VMIN` = 100 blieb unverändert.
- **Statistik:** Ereignisse überlappen sich. Die t-Werte sind darum optimistisch.
- **Partner:** Die Partnermerkmale sind gespiegelt (`es_*` = Partner). Ein Vergleich dieser Merkmale über die Instrumente vergleicht also „Partner ES für NQ“ mit „Partner NQ für ES“.
- **Zufallsniveau:** Diese Einordnung ist nachträglich und nicht im Protokoll vorab festgelegt.

## Bindung

- Studie 32 wählt keine Regel. Kein Merkmal erfüllt „gleiche Richtung über Instrumente“. Daraus folgt **kein Kandidat** für eine spätere Regel.
- Studie 31 ist davon nicht berührt: Ihre mechanische Ableitung ergab K = 0, es gab keine Regel und keinen Lauf.

## Gegenprüfung (Hauptsitzung, 26.12.2026 ~02:55 MEZ)

Unabhängig vom ES-Agenten nachgeprüft, nur lesend:

- **Zahlen:** Basis, Jahreswerte, Setups, Population und Ereigniszahlen dieses Dokuments stimmen mit `study32_report.json` überein. Die Zufallstabelle stimmt mit `study32_null_posthoc.json` überein.
- **Freeze und Port:** `verify_freeze` für STUDY32-v1 ist ok, ohne geänderte Dateien. Die SHA-256 von `study32.py` (beginnt mit `74989112`) ist gleich der in `port_validation.json`. `test_study32` läuft 9/9 grün. Das Register steht unverändert bei 130 Läufen.
- **Kosten:** `config/fees/amp-rithmic-mes.example.json` ergibt 0,25 + 0,10 + 0,02 + 0,02 = 0,39 USD je Seite. `config/instruments/mes.example.json` hat den Tickwert 1,25 USD. Beides passt zum Bericht.
- **Eigener Zufallsvergleich:** eigener Code, 200 Durchläufe, anderer Startwert. Ergebnisse je Instrument und Hälfte vertauscht, R2 und T60 gemeinsam je Setup:

  | Zählung | gefunden | Zufall: Mittel | Zufall: 90 % | Anteil Zufall ≥ gefunden |
  |---|---|---|---|---|
  | konsistent auf ES | 11 | 11,5 | 16 | 0,58 |
  | konsistent auf beiden Instrumenten | 2 | 3,4 | 6 | 0,84 |
  | gleiche Richtung in allen 8 Zellen | 0 | 1,1 | 3 | 1,00 |

  Das bestätigt die Einordnung des Agenten.
- **Fehlende t-Werte:** Die t-Funktion der Studie 30 gibt bei weniger als 5 Setups je Klasse keinen Wert aus. Deshalb fehlt t für `vwap_front_R` und `n_src` in DEV-B. Beide zählen trotzdem als „konsistent“, weil die Markierung nur das Vorzeichen der Spanne prüft.
- **`smt30_al` auf ES (t −4,5 in DEV-B, T60):** Die Klasse „uneinig“ hat dort nur 8 Setups. Alle 8 haben voll verloren (−1,08 R, Streuung 0,03). Der große t-Wert kommt also von der fehlenden Streuung, nicht von einer starken Wirkung.
