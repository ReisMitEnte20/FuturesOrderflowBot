# GENESIS Studie 2 – Vorregistrierung (G01 · G05 · G08)

**Status:** vorab registriert am 24.12.2026, **vor** jedem Ergebnis. Grundlage: `literature/GENESIS_MECHANISMS_PRIORITIZED.md`
(Ränge 3 und 4 sowie die Pflicht-Vorstufe G01) und das Forschungsregister v1.0 (§3).

Lock: `STUDY2_PROTOKOLL.lock.json` (SHA256 dieses Dokuments und von `research/genesis-engine/study2.py`).
Jede Änderung nach dem ersten Ergebnis ist eine neue Version mit Begründung und zählt als neue Konfiguration.

**Warum diese drei:**
- P1 (PULSE v1.0) hat gezeigt, dass Einstiege **in** Impulsrichtung leicht schlechter als Zufall sind (Trefferquote 30–32 % bei
  neutral 33 %).
- ORACLE hat gezeigt, dass Druck-Flips das Ziel seltener erreichen als Kontrollen.
- Beides spricht für Umkehr-Mechanismen. G05 und G08 sind die beiden priorisierten Umkehr-Hypothesen, die bisher **nicht** geprüft
  wurden. Neu ist bei beiden die Zerlegung nach signiertem Fluss (Aggressorseite), die frühere Tests (H4-C03, PULSE24 S5, H4-D05)
  nicht hatten.
- Ausdrücklich **nicht** neu geprüft (bereits verworfen): Intraday-TSMOM, ORB, Rauschband, Gap/Overnight, Opening-Reversal,
  reine Renditeumkehr.

## 0. Gemeinsame Festlegungen

| Punkt | Festlegung |
|---|---|
| Daten | `MNQ.CONT` fob-tickdb-2, nur Tage mit Status `COMPLETE_SINGLE_SOURCE`/`COMPLETE` |
| Zeitraum | **nur DEV 01.01.2021–30.06.2024**. VAL (2. Hj. 2024) und FINAL (2025) erst nach bestandenem Gate, je einmal |
| Aufwärmen | Die ersten 40 DEV-Handelstage füllen nur die Historie und werden nicht gehandelt |
| Ausführung | `fastexec.run_signals` (gleich der Tick-Engine). Markt-Einstieg am ersten Trade ≥ Entscheidung + Latenz, Slippage je Market-Fill |
| Primär | Slippage 1 Tick, Latenz 250 ms, 1 MNQ fest, Gebühren aus `config/fees/amp-rithmic-mnq.example.json` |
| Sensitivität | Slippage 2/3/5; Latenz 100/500 ms; ohne 5 beste Tage; je Jahr; Long/Short; RTH/Nacht |
| Risiko | max. 1 offene Position, 1 Kontrakt; keine Tagesgrenze (nicht bindend gesetzt), damit die Hypothese rein gemessen wird |
| Kausalität | Entscheidung frühestens am ersten Trade **nach** dem Minutenende bzw. zur RTH-Eröffnung des Folgetags; Schwellen nur aus Vortagen |
| Preis im Signal | Minutenschluss = letzter Trade-Preis der Minute. Bounce kann kein PnL erzeugen, weil das Ergebnis nur aus echten Fills entsteht |

**Gate (wie P1, für einen Kandidaten):**
- ≥ 200 Trades
- PF ≥ 1,10
- Erwartung > 0
- netto > 0 bei 2 Ticks Slippage
- Kontrolle p < 0,10
- Holm-p ≤ 0,20 über die Primärtests von G05 und G08
- **Kill:** netto negativ in ≥ 2 der 4 DEV-Jahre (2021, 2022, 2023, 2024-H1)

## 1. G01 – Kosten-/Machbarkeitshülle (beschreibend, kein Strategieergebnis)

- **Messung:** Je DEV-Tag und Segment (RTH 09:30–16:00 ET / Nacht) 200 zufällige Trade-Zeitpunkte (Seed = Datum). Gemessen wird
  `|p(t+h) − p(t)|` in Ticks für h ∈ {10 s, 30 s, 1, 2, 5, 15, 60 min}.
- **Bericht:** Median, Mittel, q75, q90.
- **Kostenmaß:** `C_RT = 2·Gebühr/Tickwert + 2·Slippage` in Ticks.
- **Sperrregel:** Ein Horizont gilt als **gesperrt**, wenn das mittlere |Δp| < 3·C_RT ist. Ein Signal müsste dann mehr als ein
  Drittel jeder Bewegung richtig vorhersagen, nur um die Kosten zu decken.
- **Wirkung:** Gesperrte Horizonte werden für künftige Alpha-Tests nicht verwendet. G05 nutzt 5 min; ist 5 min gesperrt, wird das
  im Bericht genannt, G05 läuft trotzdem wie registriert.

## 2. G05 – Umkehr nach Extrem-Minuten, zerlegt nach Orderfluss (Primärtest 1)

- **Minutenbalken über die ganze Globex-Sitzung:**
  - `r_t` = Schluss(t) − Schluss(t−1) in Ticks, innerhalb des Tages;
  - Hoch, Tief;
  - signierter Fluss `S_t = Σ a_i q_i`.
- **Bucket:** 30 min nach ET-Uhrzeit.
- **Normierung:** `z_t = S_t / mittleres Minutenvolumen desselben Buckets der letzten 20 gültigen Vortage`.
- **Schwellen** (expandierend, nur Vortage ab DEV-Beginn, je Bucket): `q0,999(|r|)`, `q0,5(|z|)`, `q0,9(|z|)`.
- **Ereignis:** `|r_t| ≥ q0,999(|r|; τ)` und `|r_t| ≥ 8` Ticks.
- **Klassen:**
  - **ÜBERREAKTION (Primär, gehandelt):** `sign(z_t) ≠ sign(r_t)` oder `|z_t| < q0,5(|z|; τ)`.
  - **INVENTAR (Kontrast):** `sign(z_t) = sign(r_t)` und `|z_t| ≥ q0,9(|z|; τ)`.
  - Mittlere Fälle: nicht gehandelt.
- **Handelsregel** (beide Klassen gleich, damit sie vergleichbar sind):
  - Richtung gegen `r_t`.
  - Entscheidung am ersten Trade mit Zeit ≥ Minutenende.
  - Stop STRUCTURAL_ABSOLUTE hinter dem Minutenextrem + 2 Ticks, mindestens 8 Ticks vom Minutenschluss.
  - Ziel FIXED_TICKS = max(4, round(0,5·|r_t|)) vom Fill.
  - Zeitausstieg 5 min ab Fill.
  - Kein Einstieg in den letzten 6 min der Sitzung; Flat 1 min vor Sitzungsende.
- **Varianten** (alle im Experimentlog):

  | ID | Inhalt | Rolle |
  |---|---|---|
  | `G05/OVR` | Überreaktion | **Primär** |
  | `G05/INV` | Inventar | Kontrast |
  | `G05/ALL` | alle Ereignisse ohne Zerlegung | Kontrast: zeigt, ob die Zerlegung etwas bringt |

- **Kontrollen:**
  - (1) Zufallsrichtung: 20 Seeds, gleiche Zeitpunkte, gleicher Stopabstand und gleiches Ziel, Seite zufällig;
    `p_ctrl` = Anteil der Seeds mit Netto ≥ echtem Netto.
  - (2) Hypothesentest: `E[Netto | OVR] > E[Netto | INV]` (Welch, einseitig, nur berichtet).
- **p für Holm:** einseitiger zirkulärer Block-Bootstrap (5-Tage-Blöcke, 5.000 Ziehungen) auf die Tagesnetto-Reihe von `G05/OVR`.

## 3. G08 – Tägliche Aggressor-Imbalance-Umkehr (Primärtest 2)

- **Tageswerte, RTH-Sitzung d (09:30–16:00 ET):** `OI_d = Σ a_i q_i / Σ q_i` und `r_d = (Schluss_d − Eröffnung_d)/Eröffnung_d`.
- **Primärtest (Zusatznutzen):**
  - Modell: `r_{d+1} = α + β·r_d + γ·OI_d + u` über alle aufeinanderfolgenden gültigen DEV-Tagespaare.
  - Gerechnet mit OLS und Newey-West-Standardfehlern (5 Lags).
  - Hypothese `γ < 0`; einseitiges p geht in Holm ein.
  - `r_{d+1}` = RTH-Eröffnung bis -Schluss des Folgetags (innerhalb eines Kontrakts; ATAS rollt an Sitzungsgrenzen).
- **Handelsregel** (nur beschreibend, erreicht 200 Trades erwartbar nicht und kann daher allein kein Kandidat werden):
  - Schwellen expandierend aus Vortagen.
  - Long, wenn `OI_d ≤ q0,1(OI)` und `r_d ≤ q0,1(r)`; Short spiegelbildlich.
  - Einstieg am Folgetag zur RTH-Eröffnung, Flat 15:59 ET.
  - Katastrophen-Stop FIXED_DISTANCE_FROM_FILL = 2 × mittlere RTH-Spanne der letzten 20 gültigen Tage.
  - 1 MNQ.

## 4. Ablauf nach dem Ergebnis

1. Bericht `docs/genesis/STUDY2_ERGEBNIS_DEV.md` und Einträge im Experimentlog, auch wenn das Ergebnis negativ ist.
2. **Besteht `G05/OVR` das Gate:**
   - VAL einmal mit eingefrorener Konfiguration.
   - Besteht VAL (netto > 0, PF ≥ 1,05), dann FINAL 2025 einmal.
   - Danach Lucid-Simulation (V2, Szenario-Kennung angegeben).
3. **Besteht nichts:** Ergebnis dokumentieren, keine Nachoptimierung auf DEV. Nächste Hypothesen nur mit neuer Registrierung.
