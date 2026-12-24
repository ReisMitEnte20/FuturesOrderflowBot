# ENTWURF – Studie N03X: unveränderter Nachtest von N03/HI auf den reservierten Blöcken 2019-05..2020-12

**Status:** **ENTWURF, nicht eingefroren, nicht gelaufen.** Dieses Dokument liegt dem Nutzer am 24.12.2026 um 12:00 zur Entscheidung vor.
- Es gibt keinen Lock, keinen Code-Lauf und keinen Zugriff auf Preise aus 2019/2020.
- Für diesen Entwurf wurden nur die Status-Manifeste gezählt (Zweck `qa`).
- Wird der Test freigegeben, entsteht daraus `STUDY_N03X_PROTOKOLL.md`. Es wird zusammen mit dem Lauf-Code eingefroren und erst
  danach gestartet.

## 0. ⚠ Dieser Test verbraucht die Blöcke 2019 und 2020 einmalig

- **Y2019** (2019-05-06..2019-12-31, Registerzweck `robustness`) und **Y2020** (2020-01-01..2020-12-31, Zweck `stress`) sind bisher auf
  Tickebene **unberührt** (`tickTouched: false`, nur technische QA).
- Nach diesem Lauf sind beide Blöcke **für die Familie Erststunden-Momentum / Vola-Überraschung verbraucht**:
  - Ihr Ergebnis ist bekannt.
  - Jede spätere Variante (anderes θ, anderer Ausstieg, nur long, anderer Stop) wäre auf diesen Blöcken kontaminiert.
  - Für andere Hypothesen gelten die Blöcke danach als „eingesehen für N03X“. Das wird im Register vermerkt.
- **Es gibt genau einen Lauf.** Keine Wiederholung mit geänderten Parametern, kein „zweiter Versuch“, auch nicht bei einem knappen Ergebnis.
- **Keine Registerfreigabe deckt beide Blöcke mit einem Zweck ab** (`robustness` gegenüber `stress`). Der Lauf wird deshalb in zwei
  Register-Aufrufen geprüft und geloggt:
  - `check_use(2019-05-06, 2019-12-31, "robustness")`
  - `check_use(2020-01-01, 2020-12-31, "stress")`
  - `research_split.json` wird **nicht** geändert.
- Das ersetzt **keine** VAL (2H2024) und **keinen** FINAL-Test (2025).

## 1. Was getestet wird (unverändert aus Studie 5)

N03/HI wie in `STUDY5_PROTOKOLL.md` §1 (eingefroren, SHA256 fdceff4b…), ohne jede Änderung:

| Punkt | Festlegung |
|---|---|
| Erststunden-Raster | Minuten-Eröffnungen 09:30..10:30 ET (61). Fehlt eine Minute, ist der Tag ungültig |
| Merkmale | `rv = √Σ(Δ ln o)²`, `ret = ln(o10:30 / o09:30)` |
| Basis | Mittel von `rv` der letzten 20 gültigen Vortage |
| Ereignis | `s = rv / Basis > 1,25`, `ret ≠ 0`. Richtung sign(ret) |
| Einstieg | Entscheidung 10:31:00 ET, Markt, `fastexec` (Tickebene) |
| Ausstieg | 15:59 ET bzw. Sitzungsende − 1 min |
| Stop | Katastrophen-Stop FIXED_DISTANCE = round(2 × mittlere RTH-Spanne der 20 Vortage) |
| Kosten | aus `config/`, M0 = 1 Tick Slippage / 250 ms, Bericht zusätzlich S2/S3/S5 |
| Daten | Tick-DB, nur `COMPLETE*`-Tage. Laut Manifest: 2019 163 gültige Tage (8 PARTIAL), 2020 255 (4 PARTIAL) |
| Aufwärmen | 2019: die ersten 20 gültigen Tage ab 2019-05-06 (keine Daten davor), ohne Handel. 2020: Historie läuft aus 2019 weiter (nur Merkmale, kein Handel) |
| Code | neues Skript `study_n03x.py`. Es ruft `study5.day_feats / History / events / run_day` **unverändert** auf, nur mit N03/HI und dem Kontrast N03/LO. `study5.py` bleibt unverändert |

**Erwartete Tradezahl:** DEV-Ereignisrate 19,6 % (166 von ≈ 846 Tagen). Mit ≈ 398 handelbaren Tagen ergibt das **≈ 78 Trades**
(≈ 28 in 2019, ≈ 50 in 2020).

## 2. Feste Bestehenskriterien (alle Pflicht, auf Y2019 + Y2020 zusammen, M0)

| # | Kriterium | Grund |
|---|---|---|
| K1 | Netto > 0 und PF ≥ 1,10; zusätzlich netto S2 > 0 | Grundbedingung wie im Gate |
| K2 | Einseitiger Block-Bootstrap (5-Tage-Blöcke, Tagesnetto) p < 0,10 | Zufall ausschließen (nur 1 Hypothese, kein Holm nötig) |
| K3 | **Beta-Kontrolle (Pflicht):** Immer-long 10:31 → 15:59 mit gleichem Stop an **jedem** gültigen Tag ergibt das mittlere Brutto `g_L`. Beta-bereinigte Erwartung `mean((Brutto_i − Seite_i·g_L)·Tickwert − Gebühren_i) > 0` | In DEV kam fast alles von der Long-Seite (long +5.843, short −350 USD) |
| K4 | **Short-Seite:** Short-Trades netto ≥ 0 (PF ≥ 1,0) | Schließt aus, dass das Ergebnis nur den Aufwärtsdrift abbildet |
| K5 | Zufallsrichtung (20 Seeds, gleiche Einstiege, Stop, Ausstieg): p_dir < 0,10 | Richtungsinformation statt Zeit-/Haltedauereffekt |
| K6 | Keiner der beiden Blöcke mit PF < 0,90 | Kein Ergebnis, das nur aus einem Block stammt |

**Nur Bericht:**
- N03/LO (s < 1) als Mechanismus-Kontrast (Welch HI > LO)
- Jahre und Monate
- Immer-long-Kennzahlen
- S3/S5
- Deflated Sharpe mit N = Log-Stand + 18 (Vorauswahl)

## 3. Folgen (vor dem Lauf festgelegt)

**Bestanden (K1–K6):**
- N03/HI wird Kandidat für **VAL 2H2024**. Das erfordert eine eigene Freigabe des Nutzers.
- Keine Parameteränderung.
- Vorher folgt eine tickgenaue Prüfung, dass der VAL-Block bisher nur wie im Register vermerkt kontaminiert ist.

**Nicht bestanden:**
- Die Familie N03 bzw. Vola-Überraschungs-Momentum wird **endgültig geschlossen**.
- Keine Long-only-Variante, kein anderes θ.
- Die Blöcke bleiben für andere Familien nutzbar, mit dem Vermerk „eingesehen für N03X“.

**Ungültig:**
- Gilt bei Datenfehler oder Guard-Abbruch ohne vollständige Fortsetzung.
- Kein Ergebnis wird ausgewertet. Neustart nur aus Checkpoints mit identischem Code.

## 4. Ehrliche Einschätzung der Teststärke (für die Entscheidung wichtig)

- **Teststärke gering.** DEV-Kennzahlen je Trade für N03/HI: Mittel +33,09 USD, Standardabweichung 303,71 USD, Sharpe je Trade 0,109.
  - Selbst wenn dieser DEV-Effekt **wahr** wäre, ergeben sich bei ≈ 78 Trades nur **≈ 38 %** Teststärke für K2 (α = 0,10; bei
    α = 0,05 ≈ 25 %).
  - Der DEV-Wert ist durch Auswahl (bester von 4 bzw. 18 Konfigurationen) eher **überschätzt**. Die tatsächliche Teststärke liegt
    also darunter.
  - 2020 hat eine deutlich höhere Volatilität, das vergrößert die Streuung zusätzlich.
- **Bestehen** wäre mäßig starke Evidenz. Es müssten gleichzeitig Beta- und Short-Bedingung halten, die schon in DEV nicht erfüllt
  waren.
- **Nichtbestehen** ist schwache Evidenz gegen den Effekt, beendet aber per Regel die Familie und verbraucht die Blöcke.
- **Mechanismus in DEV nicht belegt:** N03/LO verdiente ebenfalls (Welch p 0,18), und das Ergebnis war long-lastig.
  - K3 und K4 sind deshalb Pflicht. Ohne sie würde der Test wahrscheinlich nur den Aufwärtsdrift messen.

**Nachtrag (Simulation, `research/genesis-engine/power_x.py`):** Block-Resampling der DEV-Tage ergibt ≈ 85 Trades. Die Wahrscheinlichkeit, **alle** Kriterien K1–K6 zu bestehen, liegt bei ≈ 22 % (Effekt voll wahr), ≈ 9 % (Abschlag 50 %) und ≈ 4 % (kein Effekt). Vergleich mit K02X: `STUDY_X_VERGLEICH.md`.

**Wahl für den Nutzer:**
- **(a)** wie oben laufen lassen;
- **(b)** nicht laufen lassen und die Blöcke 2019/2020 für einen stärkeren Kandidaten mit ≥ 200 erwartbaren Trades aufheben.

Ein späterer Kandidat mit mehr Ereignissen je Tag hätte auf denselben Blöcken deutlich mehr Teststärke.

## 5. Ablauf nach Freigabe

1. `STUDY_N03X_PROTOKOLL.md` (dieser Inhalt) + `study_n03x.py` + `test_study_n03x.py` schreiben.
   - Die Tests prüfen Gleichheit zu `study5` auf synthetischen Tagen, die Registerzwecke je Block und die Beta-Rechnung.
2. Einfrieren mit `freeze_files`.
3. Ein Lauf mit Resource Guard, Tag für Tag, mit Checkpoints.
4. Bericht und `STUDY_N03X_ERGEBNIS.md`.
5. Zwei Log-Einträge (Y2019 `robustness`, Y2020 `stress`) unter der Log-Sperre.
