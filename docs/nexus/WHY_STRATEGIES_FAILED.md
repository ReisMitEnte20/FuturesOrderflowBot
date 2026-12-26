# Warum verlieren wir? – Querschnittsdiagnose GENESIS 2–41 (NEXUS §4)

Stand: 26.12.2026 · Worktree `feature/project-nexus` · nur Research/Simulation, keine Orders, kein Broker.

**Das hier ist eine Diagnose.** Keine alte Strategie wird freigegeben, gerettet oder reaktiviert. Was unter „Klasse 7" steht,
ist nur eine Hypothese für einen neuen, vorab registrierten Test auf unberührten Daten. Die Mehrfachtest-Last ist jeweils genannt.

## Kennzeichnung der Zahlen

| Marke | Bedeutung |
|---|---|
| **[R]** | neu berechnet aus vorhandenen Einzeltrades mit `research/nexus/why_failed.py`. Ergebnis in `A:\FOB-Data\_state\nexus\why_failed\summary.json` (Abschnitt in Klammern, z. B. `familyRows`). |
| **[K: Datei]** | kopiert aus dem genannten Ergebnisdokument oder Bericht (`docs/genesis/…` bzw. `_state/research/…`). |
| **[A]** | abgeleitet: einfache Rechnung aus kopierten oder berechneten Zahlen, Rechenweg steht dabei. |
| **[H]** | hypothetische Sensitivität (z. B. andere Kosten, Power). **Kein Ergebnis.** |

Ticks sind je Kontrakt und Trade angegeben (MNQ 0,50 USD je Tick, MES 1,25 USD je Tick). „Brutto" heißt hier immer: nach Latenz,
**vor** Slippage und Gebühren.

---

## 0. Kurzfassung

1. **Variantenzahl reproduziert:** 90.864 Gitter-Konfigurationen (S14–S27 + TRAIL1720) + 81 Hypothesen (P1, S2–S12) = **90.945**
   ≈ „90.950" [R: `register`]. Dazu kommen 93 Einträge der Studien 34–41 (gesamt 91.038). Zählt man Folds und Sensitivitätsstufen
   mit, sind es 268.232 Auswertungen [R].
2. **70 % der auswertbaren Varianten verlieren schon vor allen Kosten:** 1.500 von 2.133 (Median brutto −0,49 Ticks). Nur
   129 (6,0 %) kommen über ihre eigenen Kosten, und das nur in-sample [R: `gridStatsAllComputedExclMirror`].
3. **Die Kostenhürde ist nicht das Hauptproblem, sondern die fehlende Richtung.** Wo es kurzfristig Information gibt (2–5 min),
   ist sie 0,2–3 Ticks groß, also kleiner als 4,0 Ticks (MNQ) bzw. 2,8 Ticks (MES) [R: S38]. Wo die Bruttobewegung die Kosten weit
   übersteigt (Halten bis zum Schluss, über Nacht), scheitern die Regeln am Regime oder außerhalb des Zeitraums.
4. **Selektion statt Edge:** Bei den Walk-Forward-Studien fällt der Profitfaktor im Training (Median 1,62) im folgenden OOS-Jahr auf
   0,79 (26 Folds) [R: `wfReports`]. In S14/S15 sagt der Rang in DEV-A fast nichts über DEV-B (Spearman 0,06 bzw. 0,14) [R].
5. **Latenz ist keine Hauptursache.** Muster A ist echt, aber gemessen klein (S34: +45 USD auf 1.212 Trades) [K: DIAG34]. Die
   gespeicherten Latenzstufen von P1 verschieben das Netto um höchstens 0,45 USD je Trade, ohne klare Richtung [R: `sensitivity`].
6. **Klassen (46 Familien):** 25 × Klasse 1 · 4 × Klasse 2 · 11 × Klasse 3 · 1 × Klasse 4 · 2 × Klasse 5 · 3 × Klasse 6 ·
   0 × Klasse 7 (dazu 4 Hypothesen, Abschnitt 6).
7. **Für NEXUS:** Haltedauer 15–120 min bis Schluss, eher MNQ als MES, Struktur zuerst, Orderflow nur als Timing oder Veto,
   Tage auslassen. Dazu wenige, vorab registrierte Hypothesen mit Power-Rechnung, denn DEV 2021–24H1 ist für Entdeckungen verbraucht.

---

## 1. Methode

**Gelesen** wurde nur, was schon da ist, Datei für Datei:

- das Register `docs/genesis/register/EXPERIMENT_LOG.jsonl`, tolerant gelesen (`NaN`/`Infinity` → leer),
- 54 Ledger in `_state/research/ledger/` (S5–S11, C02X, S34–S37, S40, S41),
- Tages-Pickles von P1, S2, S3, S4, S12, S14, S15, S26, S27, S29, S34, S37, S38 und S39 (je ein Tag im Speicher, danach freigegeben),
- die Walk-Forward-Berichte S16–S25 und die Ergebnisdokumente.

**Nicht gelesen** wurde die Tick-Datenbank, und es gab keine neue Marktauswertung.

**Kostenzerlegung je Trade:**

- Engine-Konvention von fastexec/batch1m/tickengine:
  - Einstieg: Markt + Slippage.
  - Stopp-, Zeit- und Flat-Ausstieg: Markt − Slippage.
  - Ziel-Ausstieg: Limit am Ziel, **ohne** Slippage.
- Damit gilt: brutto (vor Kosten) = gespeichertes Brutto nach Slippage + modellierte Slippage.
  - Modellierte Slippage: 1 Tick je Marktseite.
  - S39: 2 Ticks je Seite.
  - S4 LIM/PLC: Limit-Einstieg ohne Einstiegs-Slippage (`study4.run_limit`).
- Die Ledger buchen `slippageTicks` immer als 2 × slip. Bei Ziel-Ausstiegen in S5–S11, C02X, S34 und S37 wurde die Slippage deshalb
  halbiert. S41 verlässt beide Beine per Markt, dort bleibt sie unverändert.
- P1: Die 16 PARTIAL-Tage sind ausgeschlossen, wie im P1-Bericht. Damit stimmen RETEST/T1D0 mit 5.568 Trades und −59.890,28 USD
  auf den Cent.

**Prüfungen:**

- Für jeden Trade gilt brutto − Slippage − Gebühr = gespeichertes Netto: 0 Abweichungen [R].
- Im Ledger gilt grossTicks × Tickwert = grossUsd: 0 Abweichungen [R].
- Abgleich mit Berichten, alles cent-genau [R]:
  - S2 G05/INV: 1.073 Trades, +185,56
  - S3 G11/HIGH: 3.619 Trades, −5.718,82
  - S4 G06/LIM: 129.635 Trades, −254.205,80
  - S12 X03: 2.187 Trades, +497,64
  - S34 R2: 1.212 Trades, −6.123,50
- Die Bruttowerte von S38 stimmen mit `STUDY38_ERGEBNIS_DEV.md` überein, z. B. SMT 2 min MNQ −1,8 / MES −0,6 [R].

**Latenz:** Pro Trade lässt sie sich nicht abtrennen, weil der Entscheidungspreis nicht gespeichert ist. Ersatzweise dienen:

- die gespeicherten Latenzstufen in den Pickles: P1 L50/L100/L250/L500 und S2–S4 L100/L250/L500 [R: `sensitivity`],
- DIAG34 [K].

**Klassenregeln** (`classify` in `why_failed.py`, die erste passende Regel gilt). Die Primärklasse je Familie wurde danach von Hand mit
der Evidenz der Studien abgeglichen (OOS-Ergebnis, Kontrollen, 2019/20):

| Bedingung | Klasse |
|---|---|
| brutto ≤ 0 | 1 |
| brutto > 0, netto > 0, Regimewechsel oder OOS gescheitert | 3 |
| brutto > 0, netto > 0, sonst | 5 |
| brutto > 0, netto ≤ 0, Regimewechsel | 3 |
| brutto > 0, netto ≤ 0, brutto < 1 Tick und Information belegt | 6 |
| brutto > 0, netto ≤ 0, brutto ≥ Kostenboden (MNQ 2,97 / MES 1,8 Ticks, [H]) | 4 |
| brutto > 0, netto ≤ 0, Information belegt (t ≥ 2 oder Kontrollen geschlagen) | 6 |
| sonst | 2 |

Klasse 7 wird nie automatisch vergeben.

**Grenzen:**

- Für die Walk-Forward-Regeln von S16–S25 (88.476 Regeln je Fold) sind keine Einzelergebnisse je Regel gespeichert, nur die
  OOS-Trades der gewählten Regeln. Dort sind die Zahlen kopiert bzw. abgeleitet.
- S30–S33 sind beschreibend.
- MFE/MAE gibt es nur bei P1 und S2–S4.

---

## 2. Abgleich der Variantenzahl („~90.950")

Quelle der Zahl: Audit A2 §3, „≈ 90.864 Gitter-Konfigurationen (S14–S27) + ≈ 82 Hypothesen (P1, S2–S12)"
[K: `AUDIT_2026-12-26_A2_METHODE.md`]. Nachgerechnet aus dem Register (Felder `result.gridConfigsInFamily`,
`params.rulesPerFold`, `params.grid`) [R: `register`]:

| Block | Registerzeilen | Varianten |
|---|---|---:|
| S14 (ABS 432 + HVN 288 + BUBM 18 + BUBP 18 + BRK 48 + LVL 192) | 86–91 | 996 |
| S15 (6 × 200 + ABSF 16) | 93–99 | 1.216 |
| S16 Regeln je Fold | 92 | 36.108 |
| S17 / S18 / S19 / S20 | 100–103 | 12.204 / 16.272 / 6.288 / 14.148 |
| S21 / S22 / S23 / S24 / S25 | 118, 104, 107, 112, 115 | 1.008 / 912 / 1.320 / 72 / 144 |
| S26 (4 × 8) / S27 (4 × 6) | 119–126 | 32 / 24 |
| **Summe S14–S27** | | **90.744** |
| TRAIL1720 (60 + 60, beschreibend) | 110–111 | 120 |
| **Gitter gesamt (= A2)** | | **90.864** |
| Hypothesen: P1 19 + S2 5 + S3 4 + S4 3 + S5 6 + S6 11 + S7 9 + S8 6 + S9 5 + S10 1 + S11 4 + S12 8 | 1–19, 22–85 | 81 |
| **Summe** | | **90.945** |

- **Ergebnis:** reproduzierbar, 90.945 ≈ 90.950.
- A2 nennt 82 statt 81 Hypothesen. Die Differenz von 1 lässt sich aus dem Register nicht eindeutig klären. Vermutlich ist der
  ORACLE-Eintrag (Zeilen 20–21, 1 Konfiguration) mitgezählt.
- **Nicht enthalten** sind:
  - die 93 DEV-Einträge nach dem Audit: S34 1, S35 1, S36 1, S37 1, S38 56, S39 16, S40 14 (6 WF + 8 post hoc), S41 3. Mit ihnen
    sind es **91.038**,
  - 16 Robustheits-Einträge auf Y2019/Y2020 (S22B, S23–S25, S28, S29, C02X, S35 je 2),
  - 1 QA-Eintrag (DIAG34),
  - die Merkmals-Screens S30/S32 (je 37 Merkmale, nicht im Register).
- **Mit Folds und Sensitivitätsstufen:**
  - Rechenweg: WF-Regeln × 3 Folds = 265.428; P1 19 × 9 Stufen; S2–S5 18 × 6; Rest × 1.
  - Ergebnis: **268.232** Auswertungen [R].
- Das Register hat inzwischen **227** Zeilen statt 226. Zeile 227 ist `NEXUS/M1-MARKT` (beschreibend, keine GENESIS-Strategie).
  `NaN` steht in Zeile 68 (S9/Q03) und Zeile 84 (S12/X07). Beides sind Varianten ohne Trades, pHolm ist dort also undefiniert
  [R: `register.nanLines`].

---

## 3. Master-Tabelle

Erläuterungen:

- **Brutto:** handelsgewichtetes Mittel über die Varianten der Familie, in Klammern Minimum … Maximum der Varianten.
- **Kosten:** Slippage + Gebühr.
- **Trades/Tag:** Median der Varianten je Handelstag des Blocks.
- **Jahre +:** Spanne der Varianten.
- \* = Summe über überlappende Konfigurationen. Dieselben Ereignisse zählen dabei mehrfach, interpretierbar sind nur die Werte je Trade.
- Kosten S1: 0,39 USD je Seite + 1 Tick je Seite. Ab S34: 0,50 USD + 1 Tick (MNQ 4,0 / MES 2,8 Ticks je Rundreise).

| Studie | Familie | Var. | Trades | Brutto T/Trade | Kosten T/Trade | Netto USD/Trade | Tr./Tag | Jahre + | Kl. | Hauptfehlermodus | Quelle |
|---|---|---:|---:|---|---:|---:|---:|---|:-:|---|---|
| P1 | PULSE: RETEST/ABSORB/IMPULSE/SWEEP/FLOW | 19 | 74.252 | −1,23 (−3,34 … −0,04) | 3,26 | −9,57 (Ø 4,55 Kontr.) | 3,7 | 0/4 (alle) | 1 | Richtung: 2R-Ziel nur in 29,7 % (neutral 33,3 %), 66,7 % Stopps | R |
| S2 | G05 Overshoot-Umkehr (OVR/INV/ALL) | 3 | 2.275 | +4,01 (3,66 … 19,0) | 3,31 | +0,35 | 1,3 | 2–4/4 | 4 (6) | Edge ≈ Kostenhürde; mit +1 Tick Slippage −0,56 USD/Trade | R |
| S2 | G08 Regime | 1 | 70 | −0,63 | 3,56 | −2,09 | 0,08 | 3/4 | 1 | Koeffizient mit falschem Vorzeichen [K: STUDY2] | R |
| S3 | G11 Volumen-Extreme | 2 | 4.908 | +0,22 (0,12 … 0,49) | 3,30 | −1,54 | 2,9 | 1/4 | 2 | brutto ≈ 0, Kosten ≈ 15 × brutto | R |
| S3 | G20 Residuum (RES/RAW) | 2 | 7.930 | −0,04 (−1,00 … +0,86) | 3,23 | −1,64 | 4,7 | 0/4 | 1 | Residuum besser als roh (+1,04 USD, p 0,081) [K: STUDY3], aber brutto ≈ 0 | R |
| S4 | G06 Bounce (LIM/PLC/MKT) | 3 | 398.792 | −1,24 (−1,62 … −0,55) | 2,62 | −1,93 | 153 | 0/4 | 1 | Limit-Fills adversiv (t_brutto LIM −62,7); Bounce 26 % ≈ Zufall 27 % [K: STUDY4] | R |
| S5 | N03 Nacht (HI/LO) | 2 | 623 | +35,1 (22,5 … 69,7) | 3,56 | +15,75 | 0,37 | 3–4/4 | 5 | zu wenige Trades; ohne 10 beste Tage negativ; Kontrolle p 0,10 [K: STUDY5] | R |
| S5 | OF1/OFN Overnight-Flow | 4 | 1.218 | +6,8 (−61,7 … +30,3) | 3,56 | +1,60 | 0,37 | 0–2/4 | 3 | getragen von 2022 | R |
| S6 | H01–H11 | 11 | 4.704 | −4,9 (−36,4 … +28,9) | 3,56 | −4,23 | 0,48 | 0–3/4 | 1 | 6/11 brutto ≤ 0; H02/H08 auch im Zeit-Placebo positiv [K: STUDY6] | R |
| S7 | K01–K09 (darin K02) | 9 | 3.856 | +11,1 (−4,4 … +75,1); K02 +27,1 | 3,56 | +3,78; K02 +11,79 | 0,42 | 1–3/4 | 3 | K02 auf 2019/20 brutto −27,6 T (S29) | R |
| S8 | Sessions S01–S03(R) | 6 | 1.723 | −11,8 (−28,8 … −4,7) | 3,56 | −7,66 | 0,34 | 0–2/4 | 1 | Richtung | R |
| S9 | Q01–Q05 | 4 (+Q03 ohne Trades) | 470 | −6,7 (−31,5 … −2,2) | 3,33 | −5,04 | 0,18 | 0–2/4 | 1 | Placebo besser (Q01) [K: STUDY9] | R |
| S10 | M1 gelerntes Modell (OOS) | 1 | 406 | −11,7 | 3,56 | −7,61 | 0,67 | 2/3 | 1 | lernt Tageszeit-Drift; 20/20 Permutationen besser [K: STUDY10] | R |
| S11 | C01/C03/C03R | 3 | 1.309 | +20,4 (−4,7 … +29,8) | 3,56 | +8,40 | 0,30 | 1–2/4 | 3 | C01 vor allem 2022/23 [K: STUDY11] | R |
| S11 + C02X | C02-F1559 Trend bis 15:59 (korrigiert; Registerlauf mit 16:59: +40,4 T) | 1 | 739 + 347 | +36,4 · 2019/20: +14,2 | 3,56 | +16,44 · 2019/20: +5,29 | 0,87 | 4/4 · 2019 neg. | 3 (5) | DEV robust (7/7 Halbjahre); 2019 −629, 10 beste Tage = 219 % des Nettos 2019/20 [K: STUDY_C02X] | R |
| S12 | X01–X08 ohne X03 | 6 | 5.450 | −0,35 (−3,5 … +59,7) | 3,56 | −1,96 | 0,01–3,0 | 0–3/4 | 1 | Fortsetzungs-Scalps, Treffer 15–17 % [K: STUDY12] | R |
| S12 | X03 | 1 | 2.187 | +4,02 (t 2,37) | 3,56 | +0,23 | 2,5 | 2/4 | 6 (4) | Kosten = 89 % des Bruttos; bei S2-Slippage −1.630 [K: STUDY12] | R |
| S14 | ABS Absorption | 432 | 5,53 Mio.\* | −0,39 (−1,34 … +0,84) | 3,30 | −1,85 | 14,7 | 0/4 | 1 | 354/432 brutto ≤ 0; Maximum +0,84 T | R |
| S14 | HVN | 288 | 1,20 Mio.\* | −0,60 (−10,0 … +12,7) | 3,32 | −1,96 | 2,2 | 0–3/4 | 1 | 249/288 ≤ 0 | R |
| S14 | BUBM/BUBP Blasen | 36 | 0,40 Mio.\* | −0,73 (−1,25 … −0,28) | 3,35 | −2,04 | 13,8 | 0/4 | 1 | 36/36 ≤ 0; Kosten = 0,57 R | R |
| S14 | BRK Ausbruch | 48 | 0,27 Mio.\* | −0,57 (−9,3 … +6,4) | 3,31 | −1,94 | 3,3 | 0–3/4 | 1 | 27/48 ≤ 0 | R |
| S14 | LVL Level | 192 | 1,02 Mio.\* | −0,45 (−13,3 … +28,2) | 3,32 | −1,88 | 2,7 | 0–4/4 | 1 | Auswahl A +1.127 → B −85 [K: STUDY14] | R |
| S15 | ZABS/ABSF Zonen-Absorption | 216 | 0,56 Mio.\* | −0,54 (−11,1 … +9,3) | 3,37 | −1,95 | 1,6 | 0–3/4 | 1 | 155/216 ≤ 0 | R |
| S15 | BUBA/BUBI/ABUB Blasen | 600 | 0,36 Mio.\* | −0,54 (−25,6 … +45,1) | 3,37 | −1,96 | 0,24 | 0–3/4 | 1 | ABUB: DEV-B +496 → 2024H1 −260 [K: STUDY15] | R |
| S15 | BRKB/BRKR Ausbruch | 400 | 0,16 Mio.\* | −0,20 (−12,3 … +17,9) | 3,36 | −1,78 | 0,18 | 0–3/4 | 1 | 218/400 ≤ 0 | R |
| S16 | Zonen-Regeln WF | 36.108/Fold | OOS 289 | ≈ +3,7 … +4,2 [A] | 3,06–3,56 [A] | +0,30 [A] | – | 1/3 Folds | 2 | Train-t 2,33–3,44 → OOS ≈ 0; pBoot 0,30 [K: Bericht] | K/A |
| S17 | POI-Absorption WF | 12.204/Fold | OOS 197 | ≈ −6,7 … −6,2 [A] | 3,06–3,56 | −4,87 [A] | – | 0/3 | 1 | Train-PF 1,42–2,09 → OOS 0,70–0,77 [K: Bericht] | K/A |
| S18 | POI-Limit WF | 16.272/Fold | 0 | – | – | – | – | – | 1 | keine Regel zulässig; Limit-Fills adversiv (PF 0,31–0,56) [K: STUDY18] | K |
| S19 | POI-Ausbruch WF | 6.288/Fold | OOS 224 | ≈ −3,5 … −3,0 [A] | 3,06–3,56 | −3,30 [A] | – | 0/3 | 1 | alle 16 Kombinationen negativ [K: STUDY19] | K/A |
| S20 | POI-Absorption früh WF | 14.148/Fold | OOS 129 | ≈ 0 vor Slippage [K: STUDY20] | 3,06–3,56 | −2,52 [A] | – | 1/3 | 1 | brutto nach Slippage −2,1 … −2,6 T [K: STUDY20] | K/A |
| S21 | NQ/ES-Divergenz/SMT WF | 1.008/Fold | OOS 406 | ≈ −14,7 … −14,2 [A] | 3,06–3,56 | −8,88 [A] | – | 1/3 | 1 | NQ/ES-Korrelation 0,87–0,96, Lag ≈ 0 [K: STUDY21] | K/A |
| S22 + S22B | ORB + VP/Orderflow WF | 912/Fold (+24) | OOS 157 | ≈ +13,2 … +13,7 [A] | 3,06–3,56 | +5,06 [A] | – | 2/3 | 3 | ohne 5 beste Tage −1.958; 2019/20 −876, Rangfolge gedreht [K: STUDY22, STUDY22B] | K/A |
| S23 | ORB-Retest + Trailing WF | 1.320/Fold | OOS 150 | ≈ +13,8 … +14,3 [A] | 3,06–3,56 | +5,35 [A] | – | 1/3 | 3 | ohne 5 beste Tage −1.248; 2019/20 −1.418 [K: STUDY23] | K/A |
| S24 | Intraday-Momentum WF | 72/Fold | OOS 184 | ≈ +12,4 … +12,9 [A] | 3,06–3,56 | +4,67 [A] | – | 1/3 | 3 | Jahre +1.567/−458/−177; Literatur-Signal R1 −7.126 [K: STUDY24] | K/A |
| S25 | Strikte Sequenz WF | 144/Fold | OOS 74 | ≈ −2,7 … −2,2 [A] | 3,06–3,56 | −2,86 [A] | – | 1/2 | 1 | in NY schlagen Placebo-Zonen die echten [K: STUDY25] | K/A |
| TRAIL1720 | Ausstiege für S17/S20 | 120 | – | ≈ 0 vor Slippage [K] | – | – | – | – | 1 | kein Ausstieg rettet Einstiege ohne Edge [K: TRAIL1720] | K |
| S26 (+S28) | Trendtag-Konfluenz | 32 | 5.227 | +5,1 (0,9 … 24,3) | 3,39 | +0,84 | 0,14 | 0–4/4 | 3 | Rang A↔B −0,74/−0,94/−1,00; 2022 überall negativ [K: STUDY26]; S28 2019/20 −15,86 [K: STUDY28] | R |
| S27 | Trendtag T50/T67 | 24 | 3.135 | +5,2 (1,9 … 15,8) | 3,24 | +1,00 | 0,13 | 1–4/4 | 3 | ANY-T50 A +525 → B −119 [K: STUDY27] | R |
| S34 | Failed High (R1/R2/T5/T60) | 4 | 4.887 | −4,37 (−6,37 … −2,99) | 3,82 | −4,10 | 1,40 | 0/4 | 1 | Richtung; Umkehr nur ≈ +0,07 R brutto [K: STUDY34] | R |
| S35 | Noise-Area-Momentum MNQ / MES | 1 | 784 / 817 | +30,0 (t 2,75) / +6,2 (t 2,45) | 4,0 / 2,8 | +12,98 / +4,20 | 0,9 | 4/4 / 3/4 | 3 (5) | Test 2019/20: +5,96 USD/Tag, t 0,49 [K: STUDY35] | R |
| S36 | Late-Day-Momentum MNQ / MES | 1 | 814 / 812 | +3,4 (t 0,57) / +0,1 | 4,0 / 2,8 | −0,30 / −3,35 | 0,93 | 1/4 | 2 | brutto < Kosten, keine Evidenz; DEV-A +2,17 vs. DEV-B −11,20 USD/Tag [K] | R |
| S37 | ORB5 10R MNQ / MES | 1 | 857 / 856 | +14,4 (t 1,20) / +1,6 | 4,0 / 2,8 | +5,20 / −1,43 | 0,98 | 2/4 | 3 | 78 % Stopps, 10R in 1,9 %; MNQ ohne 5 beste Tage −144; DEV-A +14,51 vs. DEV-B −10,56 USD/Tag [K] | R |
| S38 | Ereignis-Bibliothek: 7 Ereignisse × 4 Horizonte × CONT/REV | 112 | 313.668\* | Betrag MNQ 1,2–4,0, MES 0,2–0,6 (Median je Horizont) | 4,0 / 2,8 | n. a. (Spiegelpaare) | 2,5 / 3,0 | – | 6 | Information 0,6–3 T bei 2–5 min < Kosten [K: STUDY38]; 5/56 Paare ≥ Kosten (nur MNQ, 15–30 min) | R |
| S39 | News 08:30: ALL/CONF × 4 Horizonte × CONT/REV | 32 | 6.072 | Betrag MNQ 2–17, MES 0,8–5,4 (Median je Horizont) | 6,0 / 4,8 | n. a. | 0,22 | – | 5 (3) | ≈ 190 Ereignisse; CONF 30 min A t 1,34 → B −0,37 [K: STUDY39] | R |
| S40 | Kontextmodell WF 5/15/30 min, MNQ / MES | 3 | 22.603 / 9.969 | +1,31 (0,69 … 2,36) / +0,15 | 4,0 / 2,8 | −1,35 / −3,31 | 13,4 / 6,3 | 0–1/3 | 2 | Modell lernt Tagesmerkmale [K: STUDY40]; brutto < Kosten | R |
| S41 | NQ/ES-Spread z 2,0/2,5/3,0 | 3 | 8.090 Paare | NQ +0,22 / ES +0,02 je Kontrakt [K: STUDY41] | – | −14,30 je Paar | 2,9 | 0/4 | 6 | Spread kehrt zurück (83 % Ziele), aber die Bewegung ist ≪ Kosten zweier Beine | R/K |

**Abgeleitete WF-Zeilen [A]:**

- Netto/Trade = OOS-Netto (S1) / OOS-Trades aus dem Studienbericht.
- Brutto ≈ Netto + S1-Kosten, mit 3,06 Ticks (alle Ausstiege am Ziel) bis 3,56 Ticks (alle per Markt).
- Annahme: 1 Kontrakt je Trade.
- Beispiel S22: 794,54 / 157 = 5,06 USD = 10,1 Ticks, also brutto 13,2–13,7 Ticks.

**Beschreibende Studien (keine Strategie, nicht klassifiziert):**

- S30: 554 Setups; T60 DEV-A −0,22 R, DEV-B +0,33 R; der Atlas ist von Zufall nicht zu unterscheiden (10 vs. 10,5).
- S31: K = 0.
- S32: ES 201 Setups negativ; kein Merkmal ist über die Instrumente hinweg konsistent.
- S33:
  - 48 % / 40 % Trendtage.
  - Die IB-Effizienz ist ein mäßiger Frühindikator (+14–17 Prozentpunkte Trendtage).
  - Setup-Merkmale erkennen die Tagesrichtung, aber dann ist die Bewegung schon gelaufen.
- Alles [K: STUDY30–33].

---

## 4. Querschnittsbefunde

### 4.1 Wie viel scheitert schon brutto?

| Menge | brutto ≤ 0 | Anteil | netto > 0 (in-sample) | Quelle |
|---|---:|---:|---:|---|
| alle Pickle-Varianten mit ≥ 30 Trades, ohne S38/S39-Spiegelpaare | 1.500 / 2.133 | **70,3 %** | 129 (6,0 %) | R `gridStatsAllComputedExclMirror` |
| P1 / S4 / S34 | 19/19 · 3/3 · 4/4 | 100 % | 0 | R `gridStats` |
| S14 (996 Konfigurationen) | 805 / 975 | 82,6 % | 18 | R |
| S15 (1.216 Konfigurationen) | 665 / 1.066 | 62,4 % | 68 | R |
| S26 + S27 (Trendtag, Halten bis T60/R2–R3) | 0 / 52 | 0 % | 39 | R |
| Ledger-Varianten (S5–S11, C02X, S34–S40) | 21 / 54 | 39 % | 22 | R `ledgers` |
| S38 Paare: Betrag brutto ≥ Kosten | 5 / 56 | – | – | R `gridStats.S38.mirrorPairs` |

- Verteilung aller Pickle-Varianten:
  - Brutto: Median −0,49 Ticks, 10 %-Quantil −3,29, 90 %-Quantil +1,94.
  - Kosten: Median 3,31 Ticks [R].
- **Gewichtet nach Registervarianten** (Klassen aus Abschnitt 3 × Zahlen aus Abschnitt 2) [A]:
  - Klasse 1: 52.451 von 90.945 (57,7 %).
  - Klasse 2: 36.110 (39,7 %), fast nur S16.
  - Klasse 3: 2.377 (2,6 %).
  - Klassen 4–6: zusammen 6.
  - Ohne Klasse: 1 (G01 ist eine Kostenhülle, keine Strategie).

### 4.2 Vorhersagbare Bewegung gegen die Kostenhürde

Die festen Horizonte von S38 zeigen, wie groß Signal und Streuung je Trade sind (Mittel über die 7 Ereignisse; SD = Streuung je Trade)
[R: `pickles_S38`]:

| Horizont | MNQ Betrag brutto Median / Max | MNQ SD je Trade | 4,0 T in % der SD | MES Betrag brutto Median / Max | MES SD | 2,8 T in % der SD |
|---|---|---:|---:|---|---:|---:|
| 2 min | 1,16 / 2,27 | 59,5 | 6,7 % | 0,21 / 0,94 | 13,6 | 20,6 % |
| 5 min | 1,74 / 3,23 | 89,7 | 4,5 % | 0,34 / 0,81 | 20,1 | 13,9 % |
| 15 min | 1,24 / 6,49 | 148,0 | 2,7 % | 0,21 / 0,81 | 32,2 | 8,7 % |
| 30 min | 4,04 / 7,18 | 196,3 | 2,0 % | 0,63 / 1,45 | 43,3 | 6,5 % |

Weitere Horizonte aus anderen Studien:

- **5/15/30 min, gelerntes Modell (S40)** [R]:
  - MNQ +0,69 / +1,19 / +2,36 Ticks.
  - MES +0,06 / −0,48 / +0,79 Ticks.
- **Bis Schluss / über Nacht** (C02-F1559, S35, K02, N03) [R]:
  - MNQ +36,4 / +30,0 / +27,1 / +35,1 Ticks, die Kosten liegen bei 10–15 % des Bruttos.
  - Die Regeln scheitern aber außerhalb von DEV.

Was daraus folgt:

- **Kurzfristig (≤ 5 min) gibt es keine handelbare Größe.** Der vorhersagbare Teil liegt bei 0,2–3 Ticks und damit unter der Hürde
  von 4,0 bzw. 2,8 Ticks. Zum Vergleich: Für ein ausgeglichenes Ergebnis bräuchte MNQ bei 2 min eine Trade-Sharpe von 0,067. Die beste
  Ereignisfamilie erreicht etwa 0,04 (2,27 / 59,5) [A].
- **Ab 15–30 min sinken die Kosten auf 2–3 % der Streuung (MNQ).** Hier ist die Kostenhürde nicht mehr der Engpass. Bei
  Effektgrößen von wenigen Ticks fehlt dann aber die Teststärke: Bei 30 min bräuchte ein Netto-Edge von +1 Tick rund 150.000 Trades
  für t = 2 [H].
- **MES ist je Volatilitätseinheit etwa dreimal teurer als MNQ** (6,5 % gegen 2,0 % der SD bei 30 min) [R]. Tick-basierte Kosten
  sprechen bei gleicher Idee für MNQ/NQ.

### 4.3 Brutto → nach Slippage → netto, und die Latenz (Frage a)

| Familie | brutto | − Slippage | = nach Slippage | − Gebühr | = netto (T) | netto USD/Trade | Quelle |
|---|---:|---:|---:|---:|---:|---:|---|
| P1 gesamt | −1,23 | 1,70 | −2,93 | 1,56 | −4,49 | −9,57 (4,55 Kontr.) | R |
| S2 G05/ALL | +4,13 | 1,75 | +2,39 | 1,56 | +0,83 | +0,41 | R |
| S4 G06/LIM | −1,62 | 0,74 | −2,36 | 1,56 | −3,92 | −1,96 | R |
| S12 X03 | +4,02 | 2,00 | +2,02 | 1,56 | +0,46 | +0,23 | R |
| S34 R2 | −6,37 | 1,73 | −8,10 | 2,00 | −10,10 | −5,05 | R |
| S40 WF-900 MNQ | +1,19 | 2,00 | −0,81 | 2,00 | −2,81 | −1,41 | R |
| S35 MNQ | +29,96 | 2,00 | +27,96 | 2,00 | +25,96 | +12,98 | R |
| C02-F1559 | +36,43 | 2,00 | +34,43 | 1,56 | +32,87 | +16,44 | R |

**Kosten je Trade gegen den Edge je Trade:**

- Bei den Kurzfrist-Familien übersteigen die Kosten das Brutto um ein Vielfaches oder kommen zu einem ohnehin negativen Brutto hinzu.
  Beispiele: S3 G11 Kosten ≈ 15 × brutto; S4 und P1 brutto bereits < 0.
- Bei den langen Haltedauern sind die Kosten Nebensache (C02, S35: 6–12 % des Bruttos) [R].

**Latenz, gemessen an gespeicherten Stufen** (Netto je Trade, gepoolt) [R: `sensitivity`]:

| Studie | kürzere Latenz | Basis | längere Latenz | Lesart |
|---|---|---|---|---|
| P1 (19 Var.) | L50 −9,36 | L100 −9,57 | L250 −9,80 · L500 −9,50 | ± 0,25 USD/Trade bei 4,55 Kontrakten (≈ 0,1 Tick je Kontrakt), nicht monoton → keine Ursache |
| S2 G05 | L100 +0,10 | L250 +0,35 | L500 +0,59 | **später ist besser**: Einstieg zu früh in die Umkehr |
| S3 G11/G20 | L100 −1,87 | L250 −1,60 | L500 −1,25 | ebenso: Einstieg zu früh |
| S4 G06 | L100 −1,93 | L250 −1,93 | L500 −1,94 | latenzneutral |

Slippage:

- Jede zusätzliche Tick-Stufe je Seite kostet bei MNQ 1,00 USD je Rundreise (Ledger `netS2Usd`, S5–S11) [R].
- In den Pickle-Stufen gilt (USD je Trade) [R]:
  - S2 G05: +0,35 → −0,56.
  - S3: −1,60 → −2,47.
  - S4: −1,93 → −2,46.
  - P1: −9,57 → −13,24.

**Korrekturen am Kostenmodell (kopiert, heben sich weitgehend auf):**

- G26: S1 ist je Seite um etwa 0,4–0,5 Ticks zu pessimistisch; die realistische Rundreise liegt bei 2,53 Ticks (RTH) bzw. 2,80 (Nacht)
  bei 0,39 USD Gebühr [K: G26_KOSTENMODELL].
- A1: Die Engine-Regeln sind um 0,35–0,45 USD je Trade zu freundlich (S1) [K: AUDIT_A1]. Die offizielle Gebühr ist 0,50 statt 0,39 USD
  (+0,22 USD je Rundreise).
- Die S1-Nettozahlen sind damit grob realistisch. Jede Besserstellung durch niedrigere Kosten bleibt **[H]**.

### 4.4 Fehlermodi (Frage b)

1. **Falsche Richtung (brutto < 0)** ist der häufigste Modus:
   - Absorption, Blasen, POI, Sessions, Failed High, PULSE, Bounce (S4, S14, S15, S17–S21, S25, S34, P1, S8, S9) [R/K].
   - Bei S4 ist die Gegenrichtung signifikant (t −63), aber betragsmäßig 1,6 Ticks und damit < Kosten [R].
2. **Einstieg zu früh:**
   - Umkehr-Muster werden mit mehr Latenz besser (S2, S3, Tabelle oben) [R].
   - Limit-Einstiege werden genau dann gefüllt, wenn der Preis durchläuft. S4 LIM liegt brutto bei −1,62 gegen −0,55 bei MKT [R].
     S18: Limit-PF 0,31–0,56 [K].
3. **Einstieg zu spät:** Bei Trend und Struktur ist die Tagesrichtung erst erkennbar, wenn die Bewegung gelaufen ist [K: STUDY33]. Das
   Timing trägt Information: Die faire Timing-Kontrolle (a″) schlägt C02 in 0 von 20 Fällen [K: STUDY_X_VERGLEICH].
4. **Stopps zu eng gegenüber den Kosten.** Kosten in Einheiten des Risikos R [R: `familyRows.costRPooled`]:

   | Gruppe | Kosten in R |
   |---|---|
   | S14 BUBM/BUBP | 0,57 |
   | S4 | 0,40 |
   | S15 Blasen | 0,34 |
   | S14 LVL | 0,32 |
   | S2 G05 | 0,30 |
   | S14 HVN | 0,29 |
   | S12 X01–X08 ohne X03 | 0,31 |
   | S29 (K02-Regel) · X03 · S26/S27 · S34 · P1 | 0,02 · 0,06 · 0,10 · 0,11 · 0,12 |

   Wenn die Kosten 0,3–0,6 R je Trade betragen, braucht eine Regel 30–60 % Trefferquote über neutral, nur um die Kosten zu decken. Enge
   Scalps sind strukturell chancenlos.
5. **Ziele zu weit für den kurzfristigen Drift:**
   - P1-2R-Ziel in 29,7 % der Trades (neutral 33,3 %) [R].
   - S37-10R-Ziel in 1,9 %, Stopps 78,1 % [R].
   - S15-T60-Treffer 6–16 % [K].
   - S12-Fortsetzungen 15–17 % [K].
6. **Haltedauer:** Bis 30 min bringt kein fester Horizont einen signifikanten Edge (S38, S40) [R]. Beim Halten bis zum Schluss ist
   brutto ≫ Kosten, aber die Regeln sind regimeabhängig (siehe 7.).
7. **Session und Tageszeit:**
   - P1 Nachtblock: 0/19 positiv; NY: 18/19 negativ [K: ABSCHLUSSBERICHT].
   - S8-Sessions alle brutto negativ [R].
   - S10 und H02/H08 lernen nur den Tageszeit-Drift [K].
8. **Marktphase:**
   - 2022 trägt C01, OF1/OFN und S35, während S26 dort überall verliert [R/K].
   - Vorzeichen DEV-A gegen DEV-B (USD/Tag): S36 +2,17 / −11,20, S37 +14,51 / −10,56, S39 [K].
   - S26: Rang −0,74 bis −1,00 [K].
   - Nichtstationarität: MNQ-Volumen seit 2019 ×4,5–8, Schwellen absolut statt relativ [K: AUDIT_A2 §5].

### 4.5 Frequenz, Einzeltage, Jahre, Selektion (Frage c)

**Frequenz.** Hochfrequente Familien verlieren durchweg, denn die Kosten wachsen mit der Zahl der Trades:

- S4: 153 Trades/Tag; S14 ABS 14,7; S14 Blasen 13,8; S40 MNQ 13,4; S38 2,5–3 [R].
- Die besten DEV-Ergebnisse lagen bei 0,2–1 Trade/Tag: N03 0,37, K02 0,65, C02 0,87, S35 0,9 [R].

**Abhängigkeit von Einzeltagen.** Netto in USD, vorher → ohne die 10 (bzw. 5) besten Tage [R: `ledgers`, `familyRows`]:

- **kippt:**
  - N03/HI +5.493 → −1.316; N03/LO +4.321 → −2.664; OF1/OI +3.110 → −2.005
  - H02 +1.817 → −81; H05 +1.317 → −1.563; H08 +1.777 → −2.163
  - K03 +1.797 → −2.722; K05 +4.652 → −750; K09 +2.215 → −2.334
  - C03 +1.013 → −1.979; X03 +498 → −2.560
  - S35 MES +3.429 → −297; S37 MNQ +4.457 → −144 (ohne 5)
  - C02X 2019/20 +1.837 → −2.180
- **hält in DEV:** C02-F1559 +12.146 → +6.324; S35 MNQ +10.178 → +4.200; K02 +6.510 → +721; C01 +10.910 → +872.

**Jahre / Halbjahre.**

- In DEV robust: C02-F1559 7/7 Halbjahre, S35 MNQ 7/7, K02 5/7 [R].
- Außerhalb gescheitert [R/K]:
  - C02: 2019 −629.
  - K02: 2019/20 −3.976, jedes Quartal negativ.
  - S35: Test t 0,49.
  - S22B: −876.
  - S23: 2019/20 −1.418.

**Overfitting und Selektion:**

- **Walk-Forward S16–S25:** Der PF der gewählten Regel im Training liegt im Median bei 1,62 (t 1,4–3,4), im folgenden OOS-Jahr bei
  **0,79**. Nur 8 von 26 Folds haben OOS-PF > 1 [R: `wfReports`].
- **DEV-A → DEV-B** (Netto je Trade, Konfigurationen mit ≥ 30 Trades je Hälfte) [R: `gridStats.*.abPersistence`]:

  | Gitter | Spearman | Top-10 aus A: A → B (USD) | positive A → auch positiv in B |
  |---|---:|---|---|
  | S14 | 0,06 | +1.892 → −1.827 | 5 → 1 (Grundrate B 1,7 %) |
  | S15 | 0,14 | +4.636 → −1.761 | 71 → 16 (23 % gegen Grundrate 13,9 %) |
  | S26 | −0,69 | – | – |
  | S27 | −0,10 | +2.536 → −1.609 | – |
  | S38 | 0,34 | +9.300 → −7.711 | – |
  | S39 | −0,29 | +6.485 → −5.418 | – |

- **Zahl der Versuche:**
  - Erwartetes Maximum von t bei N Regeln ohne Edge: 1,49 (N = 9), 2,31 (58), 2,63 (142), 3,24 (1.000) [K: AUDIT_A2].
  - Für N = 90.945 unabhängige Regeln wären es ≈ 4,3 (√(2 ln N) − (ln ln N + ln 4π) / (2 √(2 ln N))) [A]. Die echten Regeln sind
    korreliert, das effektive N ist also kleiner.
  - Die höchsten DEV-t-Werte in GENESIS: C02-F1559 Tages-t 3,07, S35 MNQ brutto-t 2,75, X03 2,37 [R]. Sie liegen damit im
    Rauschbereich einer großen Suche.
- **DSR/Holm, soweit vorhanden** [K]:
  - C02 Holm 0,001, DSR 0,19; K02 Holm 0,40; S14 DSR 0,43 bei N ≈ 1.079; S6 bester DSR 0,11.
  - Die DSR-Rechnungen nutzten N ≈ 58–174, obwohl ≈ 90.950 Varianten liefen [K: AUDIT_A2]. Mit dem wahren N wären sie kleiner.
- **Teststärke:**
  - 80 % Bestehensquote braucht eine Trade-Sharpe von 0,105–0,27, also 100–250 Trades je Block [K: AUDIT_A2 §4].
  - Faustregel N ≈ ((1,645 + 0,84) / SR)²: SR 0,05 → 2.470 Trades; 0,10 → 618; 0,15 → 275 [A].

### 4.6 Klassenverteilung

| Klasse | Familien | Beispiele |
|---|---:|---|
| 1 brutto negativ | 25 | P1, S4, S6, S8–S10, S12 ohne X03, S14 (5), S15 (3), S17–S21, S25, TRAIL1720, S34, G08, G20 |
| 2 brutto positiv, netto negativ | 4 | S3 G11, S16, S36, S40 |
| 3 nur zeitweise / Regime | 11 | S5 OF1/OFN, S7 K02, S11 C01/C03, C02 (+C02X), S22 (+S22B), S23, S24, S26 (+S28), S27, S35, S37 |
| 4 bei niedrigeren Kosten positiv [H] | 1 | S2 G05 (Break-even 3,66–4,13 Ticks; mit Kostenboden 2,97: ≈ +1 Tick [H], A1-Optimismus frisst das weitgehend) |
| 5 nur Stichprobe / Power | 2 | S5 N03, S39 |
| 6 interessant, nicht handelbar | 3 | S12 X03 (t 2,37, Break-even 4,02 T), S38 (7/56 Paare mit Betrag t ≥ 2, Zufall ≈ 2,6 [A]), S41 (Spread-Rückkehr, brutto 0,2 T) |
| 7 vielleicht zu früh verworfen | 0 | nur Hypothesen, Abschnitt 6 |

Die automatische Regelklassifikation je Variante (2.515 Varianten mit Trades, ohne OOS-Wissen) ergibt: 1: 1.690 · 2: 573 · 4: 32 ·
5: 213 · 6: 7 [R: `autoClassCounts`]. „5" heißt hier nur „in-sample positiv, unbestätigt", meist Selektionsrauschen.

---

## 5. Das Latenzproblem (Muster A)

- **Befund** [K: DIAG34_LATENZ_ERGEBNIS]:
  - Latenz wurde ab t[i] gerechnet (letzter Trade vor der Entscheidung, die auf einer anderen Uhr fällt) statt ab t_dec.
  - S34: 457 von 1.212 Fills (37,7 %) zu früh; Vorlauf Median 35,7 ms, p95 99,0 ms, Maximum 99,9 ms.
  - Netto −6.123,50 → −6.078,50 USD (+45,00, also +0,04 USD bzw. +0,07 Ticks je Trade). Die Verzerrung war für die Studie nicht günstig.
- **Statische Schranke:** Ein Fill liegt nie vor der Entscheidung und höchstens min(100 ms, t_dec − t[i]) zu früh.
- **Gleiches Muster im Code:**
  - S12 X01/X02, S14 Zeitkerzen T1/T3/T5, S15 ZABS-ABS1/ABUB/ABSF-T5/BUBA, S16, S22/S22B.
  - Dazu die Zeit-Placebos in `study12.controls` und `study14.controls`.
  - Alle gegateten oder gewählten Kandidaten mit Muster A sind bereits gescheitert.
- **Wirkung quantifiziert:**
  - Gemessen nur für S34: vernachlässigbar [K].
  - Indirekt über die gespeicherten Latenzstufen: Eine Latenzänderung um 50–400 ms verschiebt P1 um höchstens ≈ 0,1 Tick je Kontrakt
    [R]. S2/S3 werden mit **mehr** Latenz besser [R].
  - Ein Fehler von ≤ 100 ms kann Bruttodefizite von −0,4 bis −6 Ticks nicht erklären [A].
- **Nebenbefund:** In `run_signals` füllen Zeit- und Flat-Ausstiege ohne Latenz. Das ist ungemessen [K]. Siehe U7.

---

## 6. Möglicherweise zu früh verworfen (Klasse 7, nur Hypothesen)

Keine dieser Zeilen ist eine Reaktivierung. Jede wäre ein **neuer**, vorab registrierter Test mit genau einer eingefrorenen Regel.

**Unberührte Daten:**

- FINAL 2025 (≈ 250 Handelstage, einmalig, „nicht vollkommen unberührt").
- FWD ab 14.12.2026 (läuft erst an).
- VAL 2024H2 ist laut Register **nicht** unberührt [K: GENESIS_RESEARCH_REGISTER].

**H7-1 Trend bis Schluss mit Strukturfilter**

- **Anlass:**
  - C02-F1559 in DEV: brutto +36,4 T, 7/7 Halbjahre, hält ohne die 10 besten Tage [R].
  - S35 MNQ: +30,0 T (t 2,75) [R].
  - Beide scheitern 2019 bzw. im Test 2019/20 (C02X 2019 −629; S35 t 0,49) [K].
- **Hypothese:** Ein Trendtag-Filter nach Struktur (z. B. IB-Effizienz, S33) trennt die Regimetage.
- **Last:**
  - Die Familie wurde ≥ 8-mal angesehen: C01, C02, C02X, C03/R, S24 (72 Regeln × 3 Folds), S35, S36, S37.
  - (a″) wurde nachträglich formuliert und zählt mit [K: STUDY_X_VERGLEICH].
- **Power [H]:**
  - Die Tages-Sharpe von S35 in DEV ist 2,23 / √621 = 0,089 [A].
  - Damit liegt die Power auf FINAL allein bei ≈ 41 %, auf VAL + FINAL bei ≈ 54 %.
  - Ist der DEV-Effekt um die Hälfte überschätzt, sind es nur 17–22 %.
- **Konsequenz:** nur als Teil des NEXUS-Designs, mit Power-Rechnung vor dem Test und Holm über die NEXUS-Familie.

**H7-2 N03 Nacht-Drift**

- **Anlass:** brutto +35 T, Kosten 5–15 % des Bruttos, HI in 4/4 Jahren positiv [R].
- **Warum gescheitert:** nur an Power (Kontrolle p 0,10) und Selektion (beste von 4/18 Konfigurationen) [K].
- **Last:** 18 frühere Konfigurationen + 6 S5-Varianten.
- **Status: derzeit nicht prüfbar.** Bei ≈ 47 Trades pro Jahr hat FINAL keine nennenswerte Power [A]. Es bräuchte mehrere Jahre FWD.

**H7-3 Überschießende Umkehr nur mit passiver Ausführung (G05/X03-Typ)**

- **Anlass:** brutto ≈ 4 T bei t 2,4–2,8, die Kosten fressen 85–90 % [R].
- **Hypothese:** Maker-Ausführung senkt die Kosten unter den Boden von 2,97 T.
- **Gegenbefund:** Limit-Fills sind adversiv selektiert (S4, S18) [R/K].
- **Last:** S2 5 + S4 3 + S12 8 Hypothesen + S18 16.272 Regeln.
- **Status:** UNKLAR – braucht Quotes/L2 (Warteschlangenposition). Ohne diese Daten nicht prüfbar.

**H7-4 Orderflow nur als Veto innerhalb eines Strukturtrades**

- **Anlass:**
  - S38 ABSORB/LAG/VWAPX 15–30 min MNQ: brutto +1,2 … +7,2 T, t ≤ 2,1 [R].
  - S40 post hoc ABSORB-CONT 15 min MNQ: +1,25 T [K: Register Zeile 219].
  - Als eigenständiger Trade liegt das unter den Kosten. Als Veto kostet es nichts extra, sein Wert sind vermiedene Verluste.
- **Last:** S14/S15 2.212 Absorptions- und Blasen-Konfigurationen, S38 112, S40 14.
- **Bedingung:** vorab als Veto mit ≤ 2 Parametern registrieren; ausgewertet wird die Differenz mit/ohne Veto auf denselben
  Strukturtrades.

---

## 7. Was das für NEXUS heißt

1. **Haltedauer 15–120 min bzw. bis Schluss.**
   - Nur dort sind die Kosten klein gegen die Bewegung (MNQ 2–3 % der Streuung je Trade) [R].
   - Eigenständiges Kurzfrist-Trading (≤ 5 min) ist durch die Daten ausgeschlossen: 0,2–3 T vorhersagbar gegen 4,0 / 2,8 T Kosten [R].
2. **Eher MNQ/NQ als MES:** MES-Ticks sind je Volatilitätseinheit etwa dreimal teurer [R].
3. **Struktur zuerst.**
   - Alle Familien mit brutto ≫ Kosten waren Struktur- bzw. Trend-bis-Schluss-Ideen: C02, S35, K02, N03, S22–S24, S26/S27.
   - Alle scheiterten an Regime oder außerhalb des Zeitraums.
   - NEXUS braucht daher einen vorab festgelegten Tagesfilter und muss Tage auslassen dürfen (S33-Indikatoren als Kandidat).
4. **Orderflow nur als Timing oder Veto.** Als eigenständiges Signal liegt er in 70 % der Varianten schon brutto ≤ 0 und sonst
   unter den Kosten (S14, S15, S38, S40) [R].
5. **Gates aus diesem Befund:**
   - Ergebnis ohne die 5 und 10 besten Tage.
   - Vorzeichen je Halbjahr.
   - DEV-A/DEV-B-Rangtreue.
   - Kosten in R ≤ 0,1.
   - Frequenz 0,2–1 Trade pro Tag.
6. **Mehrfachtest-Budget.**
   - DEV 2021–24H1 ist mit 91.038 Konfigurationen bzw. 268.232 Auswertungen verbraucht.
   - Neue Hypothesen nur wenige (≤ 3–5), vorab registriert, mit Power-Rechnung.
   - FINAL ist ein einziger Schuss.
7. **Kostenbasis:**
   - 0,50 USD + 1 Tick je Seite (MNQ 4,0 T).
   - G26 (2,97 T) nur als Sensitivität, denn der A1-Optimismus von ≈ 0,7–0,9 Ticks hebt die Gutschrift auf.
8. **Relative Schwellen** statt absoluter, weil das Volumen seit 2019 um den Faktor 4,5–8 gestiegen ist [K: AUDIT_A2].
9. **Latenz:** 100 ms mit korrekter Uhr ab Entscheidung, auch für Zeit-/Flat-Ausstiege. Sie ist keine Hauptursache, aber die
   Muster-A-Falle soll in der NEXUS-Engine nicht wieder entstehen.

---

## 8. UNKLAR – benötigt vorregistrierte Prüfung

| Nr. | Frage | Warum hier nicht beantwortbar | Skizze der Prüfung |
|---|---|---|---|
| U1 | Muster-A-Effekt in S12/S14/S15/S16/S22 | nur statisch geprüft | Laufzeitkopie von `run_signals` mit Uhr ab t_dec (wie DIAG34), nur DEV, Schwellen unverändert; Δ brutto je Trade je Pfad; erwartet < 0,1 Tick |
| U2 | Bruttoverteilung der 88.476 WF-Regeln (S16–S25) | je Regel nicht gespeichert | aus den vorhandenen Ereignistabellen rekonstruierbar (keine Marktdaten); Anteil brutto ≤ 0 wie in 4.1 |
| U3 | Latenzanteil je Trade | Entscheidungspreis fehlt | Stichprobe je Familie: Preis bei t_dec gegen Fill speichern (Tickdaten, DEV) |
| U4 | Einstieg zu früh / zu spät jenseits der Latenzstufen | MFE/MAE fehlen in fastexec-Trades | MFE/MAE-Pfade für eine eingefrorene Stichprobe (Tickdaten, DEV) |
| U5 | Warum 2019 für Trendfamilien negativ ist | braucht Marktdaten | beschreibend, vorab registriert: Anteil Trendtage, Volatilität, IB-Effizienz je Jahr 2019–2024 |
| U6 | Maker-Kosten mit Warteschlange | braucht L2/MBO | erst nach Prüfung der Datenlage |
| U7 | Zeit-/Flat-Ausstiege ohne Latenz | ungemessen (DIAG34-Nebenbefund) | Neulauf mit 100 ms auf Ausstiegen für S12/S14/S15/S34, Δ netto |

---

## 9. Dateien und Reproduktion

**Dateien:**

- `research/nexus/why_failed.py`
  - streamende Diagnose: ein Tages-Pickle zur Zeit, Prozesspriorität „unter normal", RAM-Wächter.
  - Befehle: `register`, `ledgers`, `reports`, `sensitivity`, `pickles`, `summarize`, `all`.
- `research/nexus/test_why_failed.py`: 25 Tests mit synthetischen Daten, alle grün.
- Ausgaben in `A:\FOB-Data\_state\nexus\why_failed\`:
  - Teilergebnisse: `register.json`, `ledgers.json`, `wf_reports.json`, `sens_*.json`, `pickles_*.json`.
  - Zusammenführung: `summary.json`.

**Befehle:**

```text
A:/FOB-Data/venv/Scripts/python.exe -I research/nexus/why_failed.py all
A:/FOB-Data/venv/Scripts/python.exe -I -m unittest discover -s research/nexus -p "test_why_failed.py"
```

Laufzeit ≈ 75 s.

**Quellen (nur gelesen):**

- `docs/genesis/register/EXPERIMENT_LOG.jsonl`
- `docs/genesis/*_ERGEBNIS*.md`, `GENESIS_ABSCHLUSSBERICHT_2026-12-24.md`, `AUDIT_2026-12-26_A1/A2`, `DIAG34_LATENZ_ERGEBNIS.md`,
  `G26_KOSTENMODELL.md`, `STUDY_X_VERGLEICH.md`, `GENESIS_RESEARCH_REGISTER.md`
- `_state/research/{ledger, pulse_v1, study2…study41}`
