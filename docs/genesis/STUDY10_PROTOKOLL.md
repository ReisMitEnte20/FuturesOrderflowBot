# GENESIS Studie 10 – Vorregistrierung (Kombinationsmodell schwacher Signale, Walk-Forward innerhalb DEV)

**Status:** vorab registriert am 24.12.2026, **vor** jedem Lauf dieser Studie. Alle Hyperparameter sind ex ante fixiert, es gibt kein
Tuning.

**Lock:** `STUDY10_PROTOKOLL.lock.json` mit SHA256 dieses Dokuments, `research/genesis-engine/study10.py` und `test_study10.py`.
Genutzt werden unverändert `bars1m.py`, `batch1m.py` (Lock Studie 6) und `study7.py` (Lock Studie 7).

## Idee und Offenlegung

- Die Studien 5–9 zeigten kleine, gleichgerichtete Bruchstücke, die einzeln scheitern: Fortsetzung/Trendtag (K02, K05, H02),
  Fluss (OF1, CVD), Volatilitäts-Überraschung (H4-N03).
- Frage: Ergeben sie **zusammen** und **streng out-of-sample innerhalb DEV** nach Kosten einen Vorteil?
- **Weiches Leck, offengelegt:** Die Merkmalsliste ist durch die Studien 5–9 informiert, die dieselben DEV-Daten 2021–2024 gesehen
  haben. Deshalb gilt:
  - Das Gate zählt **nur** auf Walk-Forward-Prognosen.
  - Labels werden permutiert (Pflicht).
  - Das Ergebnis ist bestenfalls ein Kandidat für VAL, kein Beleg.

## 1. Daten und Entscheidungspunkte

- 1m-Cache `bars1m`, nur DEV 2021-01-01..2024-06-30 (`check_use("development")`). 16 Tage mit Status PARTIAL fehlen im Cache.
- **Entscheidungspunkte:** RTH 10:00, 10:30, …, 15:00 ET (11 je Tag). Ein Punkt entfällt, wenn T ≥ Flat ist (Flat =
  min(15:59, Sitzungsende − 1 min)).
- **Label:** r = Eröffnung des ersten Balkens ≥ min(T + 30 min, Flat) minus Eröffnung des ersten Balkens ≥ T, in Ticks.
  - Klasse y = 1[r > 0].
  - r = 0 wird nicht trainiert, aber prognostiziert.
- **Rollierende Größen:** nur aus den 20 vorhergehenden Cache-Tagen (`bm.Hist`). Ein Tag ohne 20 Vortage liefert keine Stichprobe.

## 2. Merkmale (23, fix, alle kausal: Balken mit Beginn < T und Vortage)

- V = Mittel `SD30` der 20 Vortage.
- ATR = mittlere RTH-Spanne der 20 Vortage.
- px = letzter Schluss vor T.
- O = Eröffnung des 09:30-Balkens.

| # | Name | Definition |
|---|---|---|
| 1–4 | r5, r15, r30, r60 | (px − px(T − m)) / V |
| 5 | rOpen | (px − O) / V |
| 6 | fracAboveVwap | Anteil der RTH-Minuten vor T mit Schluss > laufendem RTH-VWAP (aus Balken-VWAP × Volumen) |
| 7 | vwapDistAtr | (px − RTH-VWAP) / ATR |
| 8 | volSurprise | log(mittlere \|1m-Änderung\| 09:30..T / Mittel derselben Größe am selben Slot der 20 Vortage) |
| 9 | cvdOpen | (Kauf − Verkauf) / Volumen seit 09:30 |
| 10 | delta30 | (Kauf − Verkauf) / Volumen der letzten 30 min |
| 11 | div30 | 1, wenn sign(r30) ≠ sign(Delta30), beide ≠ 0; sonst 0 |
| 12 | bigShare | Großvolumen (≥ 10 Lots, beide Seiten) / Volumen seit 09:30 |
| 13 | bigImb | (Groß-Kauf − Groß-Verkauf) / Großvolumen seit 09:30 (0, wenn keines) |
| 14 | intensity | log(Trades der letzten 30 min / Mittel am selben Slot der 20 Vortage) |
| 15 | onRet | (O − Eröffnung des ersten Sitzungsbalkens) / V |
| 16 | onDelta | (Kauf − Verkauf) / Volumen vor 09:30 (Overnight) |
| 17–18 | tod, tod² | Slot-Index / 10 und das Quadrat |
| 19–22 | dowMon..dowThu | Wochentag one-hot (Freitag = Basis) |
| 23 | prevRangeRel | RTH-Spanne des Vortags / ATR |

## 3. Modelle (genau 2 vorregistriert)

- **M1:** L2-logistische Regression, numpy, Newton/IRLS.
  - Merkmale mit Mittel und SD **des jeweiligen Trainingsfensters** standardisiert.
  - Ziel = Σ Logloss + ‖w‖² / (2C), **C = 1,0**; der Achsenabschnitt bleibt ohne Strafe.
- **M2 (Gradient Boosting): entfällt.**
  - Im venv gibt es weder sklearn noch lightgbm, xgboost, catboost oder scipy (vor der Registrierung geprüft); installiert wird nichts.
  - M2 wird nicht gerechnet und zählt deshalb nicht in N.
  - Kein Ersatz-GBM im Eigenbau: Er wäre nicht vorab geprüft und hätte Forking-Freiheiten.
- **Batch = 1.**
  - N_bekannt = geloggte Konfigurationen vor Studie 10 (beim Einfrieren 69) + 1 = 70.
  - N_konservativ = N_bekannt + 12 + 18 = 100.

## 4. Walk-Forward

- Stichprobentage werden sortiert.
- **Erste Prognose** am ersten Tag ≥ erster Stichprobentag + 365 Kalendertage, also nach mindestens 12 Monaten Training.
- **Neutraining** an jedem Quartalsbeginn (erster Stichprobentag eines neuen Quartals).
- **Trainingsfenster:** expandierend, alle Stichprobentage vor dem Block **ohne den letzten Handelstag davor** (Embargo = 1 Tag).
  Labels reichen höchstens 30 min und nie über den Tag hinaus; Purge plus 1 Tag Embargo ist also konservativ.
- Das OOS-in-DEV-Fenster beginnt damit etwa Anfang Februar 2022 und endet am 2024-06-28. Das Gate zählt **nur** auf diesen Prognosen.
- **Erwartete Bewegung** (Ticks): E = |2p − 1| · m_slot · V.
  - m_slot = Mittel von |r| / V über die Trainingsstichproben desselben Slots.
  - Das ist eine symmetrische Betragsannahme; die Richtung kommt aus p.

## 5. Handelsregel (fix)

- **Long**, wenn p ≥ 0,58; **Short**, wenn p ≤ 0,42. In beiden Fällen nur, wenn **E > 3 × C_RT**.
  - C_RT = Kosten eines Round-Trips in Ticks = 2 · 1 Tick Slippage (S1) + 2 · Gebühr / Tickwert, Werte aus `config/`.
- **Einstieg** an der Eröffnung des ersten Balkens ≥ T; Ausstieg an der Eröffnung des ersten Balkens ≥ min(T + 30 min, Flat).
- **Katastrophen-Stop** wie Studie 7 (2 × mittlere RTH-Spanne der 20 Vortage, mindestens 8). Kein Ziel.
- **Je Tag** höchstens 3 Trades (die ersten 3 qualifizierenden Slots), keine Überlappung.
- Kosten S1 primär, S2 im Gate, S3 nur Bericht.

## 6. Kontrollen

1. **Zufallsrichtung** (20 Seeds) → `p_dir`.
2. **Timing-Placebo** (20 Seeds; gleiche Seite und Haltedauer, zufällige Minute 10:00–15:00) → `p_time`.
3. **Drift/Beta** wie Studie 7 (`study7.baseline_long` über die OOS-Tage) → Überschuss und `p_beta`.
4. **Seiten-Symmetrie:** Long/Short getrennt, `p_short_neg`.
5. **Label-Permutation:** 20 Seeds. In jedem Block werden die Trainingslabels permutiert, neu trainiert und mit derselben Regel und
   Ausführung gehandelt. `p_perm` = Anteil der Seeds mit Netto ≥ echtes Netto.
6. **Deskriptiv**, kein Gate:
   - Merkmalsgewichte (standardisierte Koeffizienten; Mittel über die Blöcke und letzter Block);
   - Trefferquote und Brier-Score OOS;
   - Anteil der Prognosen jenseits der Schwellen;
   - OOS-Kurve je Monat und Jahr.

## 7. Gate (alle Punkte Pflicht, nur OOS)

- **Wie Studie 2:**
  - ≥ 200 Trades;
  - PF ≥ 1,10 (S1);
  - Erwartung > 0;
  - Netto S2 > 0;
  - `p_dir` < 0,10;
  - Holm-p ≤ 0,20 (Batch 1, also Block-Bootstrap-p der Tagesreihe);
  - Kill bei ≥ 2 negativen OOS-Jahren (2022, 2023, 2024 H1).
- **(a)** Beta-Überschuss > 0 **und** `p_beta` < 0,10.
- **(b)** Short-Seite nicht signifikant negativ (Netto_short < 0 und `p_short_neg` < 0,10 = Verstoß).
- **(c)** `p_time` < 0,10.
- **(d)** `p_perm` < 0,10.
- **Häufigkeit:** höchstens 3 Trades je Tag.
- **Nur berichtet:** Deflated Sharpe mit N_bekannt und N_konservativ.
  - Bei Batch 1 ist die Varianz der Versuchs-SR die Streuung über das Modell plus die 20 Permutationsmodelle (Null-Streuung).

## 8. Tests vor dem Einfrieren (`test_study10.py`, nur synthetisch)

- **Präfix-Kausalität** aller 23 Merkmale an allen 11 Slots: Balken ab T fehlen oder sind verändert (Preis, VWAP, Volumen, Trades).
- **Label per Handrechnung.**
- **Historie nur aus Vortagen** (`collect`); ohne 20 Vortage keine Stichprobe.
- **Zeitplan:**
  - erste Prognose ≥ 365 Tage;
  - Quartalsstarts;
  - Training ∩ Test = ∅;
  - Embargo (Vortag des Blocks nicht im Training);
  - die Testblöcke decken lückenlos ab.
- **Isolation:**
  - Labels von Testblock und Embargo-Tag verändern → Prognosen des Blocks unverändert;
  - Merkmale anderer Testzeilen verändern → Prognose unverändert (Skalierung nur aus dem Training);
  - das Modell lernt ein eingebautes Signal; permutierte Labels geben etwa 50 %.
- **Logit:** KKT-Gradient ≈ 0; Schrumpfung bei kleinem C.
- **Regel:** Schwellen, Kostenbedingung, höchstens 3 je Tag.
- **Kontrollen:** 20 Seeds.
- **Mutationsprobe**, alle müssen erkannt werden:
  - Lookahead im Preis;
  - Label-Leck über den Tagesschluss;
  - Training auf dem Testblock;
  - kein Embargo;
  - Historien-Leck.

## 9. Ablauf

1. Einfrieren.
2. `study10.py run` (verweigert ohne gültigen Lock), dann `report`, dann `report --log`. Das Log wird unter der Sperrdatei
   `EXPERIMENT_LOG.jsonl.lock` ergänzt und unmittelbar davor neu gelesen.
3. `STUDY10_ERGEBNIS_DEV.md` wird auch bei negativem Ergebnis geschrieben.
4. **Besteht M1:** Stopp, keine VAL, Meldung an den Hauptstrang.
5. **Besteht M1 nicht:** keine Nachoptimierung (keine anderen Schwellen, kein anderes C, keine anderen Merkmale).
