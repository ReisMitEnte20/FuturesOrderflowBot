# GENESIS Studie 5 – Vorregistrierung (Vola-Überraschung H4-N03 · Erststunden-Orderfluss · Nacht-Orderfluss)

**Status:** vorab registriert am 24.12.2026, **vor** jedem Ergebnis dieser Studie. Die Hypothesen wurden ausgewählt, **bevor** DEV-Daten
für diese Studie angesehen wurden.
**Lock:** `STUDY5_PROTOKOLL.lock.json` (SHA256 dieses Dokuments, `research/genesis-engine/study5.py`, `test_study5.py`).
**Mehrfachtest-Bilanz vor Studie 5:** 32 Konfigurationen im Experimentlog (Studien PULSE/ORACLE/2/3/4). Studie 5 fügt 6 hinzu (3 Primär,
3 Kontrast) → **38**.

## Lehre aus Studien 2–4 und Folgerung für die Auswahl

- `C_RT` ≈ 3,56 Ticks. Kurzfristige Effekte (Minuten bis 30 min, Niveaus) waren brutto klein oder null.
- Studie 5 wählt deshalb nur **Intraday-Regeln mit langer Haltedauer** (Erststunde → Sitzungsende, Nacht → Sitzungsende):
  - höchstens 1 Trade je Tag und Variante;
  - erwartete Bewegung je Trade ein Vielfaches von `C_RT`. G01: 60 min RTH Mittel 176 Ticks; Haltedauer hier ≈ 5,5–6,5 h.
- Keine Nachoptimierung verworfener Varianten (G05, G08, G11, G20, G06; ALPHA-IV M01, M02, M04–M06, M10–M13, M22, M57; ORB/Gap; PULSE).

## 0. Gemeinsame Festlegungen

| Punkt | Festlegung |
|---|---|
| Daten | `MNQ.CONT` fob-tickdb-2, nur `COMPLETE_SINGLE_SOURCE`/`COMPLETE`, **nur Tag für Tag** über den Resource Guard |
| Zeitraum | **nur DEV 01.01.2021–30.06.2024** (`check_use(..., "development")`). Y2019/Y2020 sind nicht für Entwicklung freigegeben und werden nicht benutzt. VAL/FINAL nur nach bestandenem Gate über einen eigenen Pfad |
| Aufwärmen | die ersten 40 gültigen DEV-Tage nur Historie |
| Ausführung | `fastexec.run_signals` (Markt): Entscheidung am ersten Trade ≥ Entscheidungszeit; Fill am ersten Trade ≥ Entscheidung + Latenz, mit Slippage |
| Ausstieg | Flat um `min(15:59 ET, Sitzungsende − 1 min)` (erster Trade ≥ Flat-Zeit, mit Slippage). Kein Ziel |
| Katastrophen-Stop | FIXED_DISTANCE_FROM_FILL = 2 × mittlere RTH-Spanne (09:30–16:00 ET, Hoch − Tief) der letzten 20 gültigen Vortage. Ohne 20 Vortage kein Handel |
| Kosten | Gebühren aus `config/fees/amp-rithmic-mnq.example.json`, 1 MNQ fest |
| Primär | Slippage 1 Tick, Latenz 250 ms |
| Sensitivität | Slippage 2/3/5; Latenz 100/500 ms; ohne 5 beste Tage; je Jahr; Long/Short |
| Risiko | je Variante höchstens 1 Position; keine bindende Tagesgrenze |
| Kausalität | Merkmale nur aus Trades vor dem Fensterende; Schwellen und Basis nur aus Vortagen (DEV, gültig) |

## 1. P1 – Vola-Überraschung als Momentum-Schalter (H4-N03 / L4-M17; Chan 1993, Bianco/Reno)

**Rekonstruktion** aus `research/alpha4/experiments/charge3_n.py` (`first_hour`, `n03`) und `charge2_run.py` (`trade`, `evaluate`):

- **Erststunden-Raster:** Minuten-Eröffnungen 09:30, 09:31, …, 10:30 ET (61 Werte). Eröffnung = erster Trade der Minute.
  Fehlt eine Minute, ist der Tag ungültig.
- **Merkmale:** `rv = √Σ (Δ ln o)²` über die 60 Differenzen; `ret = ln(o_10:30 / o_09:30)`.
- **Basis:** Mittel von `rv` der letzten 20 **gültigen** Vortage.
  - Abweichung vom Original: Das Original rechnet ein rollendes Mittel über 20 Kalender-Zeilen mit mindestens 15 gültigen Werten.
  - Bei Tickdaten sind RTH-Minuten praktisch immer vorhanden, daher ist der Unterschied vernachlässigbar.
- **Ereignis:** `s = rv / Basis > θ` mit **θ = 1,25 fest** und `ret ≠ 0`. Richtung `sign(ret)`.
- **Einstieg:** Entscheidung 10:31:00 ET (das Original handelte die Eröffnung der Minute 10:31).
- **Ausstieg:** 15:59 ET (Original: Eröffnung der Minute 15:59).
- **Stop:** Das Original hatte **keinen**. Hier gilt nur der Katastrophen-Stop aus §0, weil `fastexec` einen Stop verlangt; er wird
  erwartbar selten berührt.

**Offenlegung der Selektion:**
- θ = 1,25 und Ausstieg 15:59 sind der **beste Fall** aus 4 Konfigurationen von H4-N03 (θ {1,25; 1,5} × X {12:00; 15:59}).
- Dieser Test lief in ALPHA-IV Charge 3, Gruppe N, mit insgesamt 18 Konfigurationen (N01 2, N02 2, N03 4, N04 4, N05 2, N06 1, N07 3).
- Ergebnis dort: n = 70, p 0,014, Holm-p (innerhalb N03) 0,056, nicht bestanden.
- Die früheren 4 bzw. 18 Konfigurationen liefen auf Kaggle-NQ 1m und stehen nicht im GENESIS-Experimentlog. Sie werden hier
  nachrichtlich gezählt: **Bilanz inklusive Vorauswahl = 38 + 18 = 56**.

**Kontamination:**
- Laut `research_split.json` wurde 1m 2022-12-27..2024-06-30 in ALPHA-IV Charge 2/N als Entwicklung genutzt. Das ist der Zeitraum, aus
  dem θ = 1,25 / 15:59 ausgewählt wurde.
- **Zusatzbedingung für P1 (Pflicht):** netto M0 > 0 **und** PF ≥ 1,0 im unkontaminierten Teil 2021-01-01..2022-12-26.

**Erwartete Trade-Zahl:** ≈ 15–20 % der Tage, also ≈ 130–170 Trades.
- Das ist **wahrscheinlich < 200**.
- Das Gate wird **nicht** abgesenkt. P1 kann so allenfalls als „knapp, zu wenig Trades“ enden.

**Kontrast `N03/LO`:** gleiche Regel bei `s < 1,0`. Der Mechanismus sagt: Fortsetzung nur bei Überraschung.

## 2. P2 – Erststunden-Orderfluss-Persistenz (`OF1/OI`)

**Mechanismus:** Informierte Händler zerlegen Metaorders über Stunden. Das Vorzeichen des aggressiven Flusses ist langlebig
(Lillo/Farmer 2004; Tóth et al. 2015; Chordia/Subrahmanyam 2004, Imbalance-Persistenz).
- Ein stark einseitiger Fluss in der ersten RTH-Stunde zeigt also laufende Metaorders an. Daraus folgt eine Fortsetzung der
  **Preisbewegung in Flussrichtung** bis zum Sitzungsende.
- Das ist unser Alleinstellungsmerkmal: echte Aggressorseite.

**Regel:**
- `OI₁ = Σ a·q / Σ q` über die Trades 09:30:00–10:29:59 ET.
- Ereignis, wenn `|OI₁| ≥ q_{2/3}(|OI₁|)` der gültigen Vortage (expandierend ab DEV-Beginn, mindestens 40) und `OI₁ ≠ 0`.
- Richtung `sign(OI₁)`, Einstieg 10:31, Ausstieg 15:59, Katastrophen-Stop wie §0.

**Schwelle oberes Tertil:** ex ante gewählt, damit die erwartete Trade-Zahl ≥ 200 ist (≈ 282). Es werden **keine** anderen Schwellen
gerechnet.

**Kontrast `OF1/RET`:** reine Erststunden-Rendite-Fortsetzung, also die verworfene Momentum-Familie.
- Ereignis `|r₁| ≥ q_{2/3}(|r₁|)` (r₁ in Ticks, 09:30-Eröffnung → letzter Trade vor 10:30), Richtung `sign(r₁)`, sonst gleich.

**Mechanismus-Test:** Welch, einseitig, `E[Netto je Trade | OF1/OI] > E[Netto je Trade | OF1/RET]` (M0).

**Offenlegung:** G08 (Studie 2) hatte für den Tages-OI das Vorzeichen `γ > 0` (t 1,07, nicht signifikant), also eher Fortsetzung als
die getestete Umkehr. Das war bekannt, als P2/P3 gewählt wurden. P2/P3 prüfen aber eine andere Skala (intraday) und stützen sich
unabhängig davon auf die Metaorder-Literatur.

## 3. P3 – Nacht-Orderfluss → RTH (`OFN/OI`)

**Mechanismus:** Preisfindung und informierter Handel außerhalb der regulären Zeiten (Barclay/Hendershott 2003, 2004).
- Der Nachtfluss enthält Information, die die RTH-Sitzung noch einpreist.
- Die verworfene Gap-/Overnight-Familie arbeitet mit Renditen, nicht mit Aggressorfluss.

**Regel:**
- `OI_N = Σ a·q / Σ q` über die Globex-Nacht (Sitzungsbeginn 18:00 ET Vortag bis 09:29:59 ET).
- Ereignis, wenn `|OI_N| ≥ q_{2/3}(|OI_N|)` der gültigen Vortage (expandierend, mindestens 40) und `OI_N ≠ 0`.
- Richtung `sign(OI_N)`, Entscheidung 09:30:00 ET, Ausstieg 15:59, Katastrophen-Stop wie §0.

**Kontrast `OFN/RET`:** Nacht-Rendite-Fortsetzung (Gap-/Overnight-Familie, verworfen).
- `r_N` = letzter Trade vor 09:30 − erster Trade der Sitzung (Ticks).
- Ereignis `|r_N| ≥ q_{2/3}(|r_N|)`, Richtung `sign(r_N)`.

**Mechanismus-Test:** Welch `OFN/OI > OFN/RET`.

## 4. Kontrollen

- **(1) Zufallsrichtung** je Variante: 20 Seeds, gleiche Einstiegszeitpunkte, gleicher Stopabstand, Seite zufällig.
  `p_ctrl` = Anteil der Seeds mit Netto ≥ echtem Netto.
- **(2) Mechanismus-Tests:**
  - P1: Welch `N03/HI > N03/LO`;
  - P2: Welch `OF1/OI > OF1/RET`;
  - P3: Welch `OFN/OI > OFN/RET`.

## 5. Gate (je Primärvariante `N03/HI`, `OF1/OI`, `OFN/OI`)

- ≥ 200 Trades
- PF ≥ 1,10
- Erwartung > 0
- netto > 0 bei 2 Ticks Slippage
- `p_ctrl` < 0,10
- Holm-p ≤ 0,20 über die 3 Primären (einseitiger zirkulärer Block-Bootstrap, 5-Tage-Blöcke, auf die Tagesnetto-Reihe M0)
- `p_mech` < 0,10
- **Kill:** netto negativ in ≥ 2 der 4 DEV-Jahre
- **nur P1 zusätzlich:** unkontaminierter Teil 2021-01-01..2022-12-26 mit netto M0 > 0 und PF ≥ 1,0

## 6. Tests vor dem Einfrieren (`test_study5.py`)

- Merkmale gegen Handrechnung (rv, ret, OI, Nacht-OI, RTH-Spanne)
- **Präfix-Kausalität:** Schnitt um 10:31 bzw. 09:30 liefert identische Merkmale
- Ereignisregeln nur aus der Historie (Vortage)
- Tageslauf mit 20 Kontroll-Seeds
- Mutationsprobe

**Stand vor dem Einfrieren:** 6 Tests grün.

**Mutationsprobe:** Alle 8 Mutanten werden erkannt.
- OI-Fenster mit Vorgriff
- Entscheidung 10:30 statt 10:31
- Richtungsumkehr P1
- Basis über alle Tage statt 20
- LO-Schwelle verschoben
- Nacht-Rendite mit erstem RTH-Trade
- Flussrichtung konstant
- Nacht-OI mit RTH-Trades

**Vor dem Einfrieren keine Probe auf DEV-Daten.**

## 7. Ablauf nach dem Ergebnis

1. `STUDY5_ERGEBNIS_DEV.md` und Experimentlog `STUDY5/<ID>`, auch bei negativem Ergebnis.
2. **Besteht eine Primärvariante:** Stopp und Rückmeldung; über VAL entscheidet der Hauptstrang.
3. **Besteht nichts:** dokumentieren, keine Nachoptimierung.
