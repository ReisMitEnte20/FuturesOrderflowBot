# GENESIS Studie 3 – Vorregistrierung (G11 · G20)

**Status:** vorab registriert am 24.12.2026, **vor** jedem Ergebnis dieser Studie. Grundlage:
`literature/GENESIS_MECHANISMS_PRIORITIZED.md` (Rang 5 G11, Rang 11 G20), `literature/GENESIS_LITERATURE_SCAN.md` und das
Ergebnis von Studie 2 (`STUDY2_ERGEBNIS_DEV.md`, G01-Kostenhülle).

Lock: `STUDY3_PROTOKOLL.lock.json` (SHA256 dieses Dokuments, `research/genesis-engine/study3.py`, `test_study3.py`).
Jede Änderung nach dem ersten Ergebnis ist eine neue Version mit Begründung und zählt als neue Konfiguration.

## Warum diese zwei, warum 30-min-Fenster

- **Was Studie 2 gezeigt hat:**
  - Nach Extrem-Minuten gibt es eine echte, aber kleine Rückbewegung von ≈ 3 Ticks brutto. Sie wird von den Kosten aufgefressen.
  - G01 sperrt die 10/30-s-Horizonte.
  - Daraus folgt: Ein Effekt muss auf einer Skala leben, auf der die typische Bewegung ein Vielfaches von `C_RT` = 3,56 Ticks ist.
- **Skala dieser Studie:** Beide Mechanismen werden deshalb auf **30-min-Fenstern** mit **30 min Haltedauer** gemessen.
  - G01-Mittel 15 min: RTH 92 Ticks, Nacht 43 Ticks; Ziele ≥ 8 Ticks, typisch 20–60.
  - G11 nennt das 15/30-min-Folgefenster selbst als Horizont.
- **G11 Hawkes-Endogenität:** Bewegt sich der Preis in einem Fenster stark **und** ist der Handel überwiegend selbsterregt
  (Algorithmen reagieren auf Algorithmen), läuft die Bewegung zurück (Wu/Tong/Liu 2026; Filimonov/Sornette 2012).
  - Die reine Umkehr ist verworfen.
  - G11 zählt nur, wenn der **Endogenitätsterm** zusätzlich trägt.
- **G20 Propagator-Residuum:** Der Teil der Fensterbewegung, den der signierte Fluss **nicht** deckt, läuft zurück
  (Taranto/Bormetti/Bouchaud 2016).
  - Der Test gehört zur Familie ALPHA-004 M07 (dort auf 1m in Gegenrichtung beobachtet, t −2,01). Er wird hier auf Ticks neu und ohne
    Richtungswahl nach Sicht registriert: Die Umkehr ist die Literaturhypothese.
  - G20 zählt nur, wenn er die reine Renditeumkehr mit denselben Ausstiegen schlägt.
- **Ausdrücklich nicht neu geprüft:** Intraday-TSMOM, London-Open, Gap/Overnight, Short-Bias, Opening-Reversal, Erholung nach
  Abwärtsschocks, Ereignistage, ORB, Rauschband, VA-Breakout, GEX, Pre-FOMC, G05, G08.
  - Die reine Renditeumkehr läuft nur als **Kontrast** (`G20/RAW`) und kann kein Kandidat werden.

## 0. Gemeinsame Festlegungen (wie Studie 2)

| Punkt | Festlegung |
|---|---|
| Daten | `MNQ.CONT` fob-tickdb-2, nur Tage mit Status `COMPLETE_SINGLE_SOURCE`/`COMPLETE` |
| Zeitraum | **nur DEV 01.01.2021–30.06.2024** (`check_use(..., "development")`). VAL/FINAL erst nach bestandenem Gate, je einmal, über einen eigenen Pfad |
| Aufwärmen | die ersten 40 gültigen DEV-Tage nur Historie |
| Ausführung | `fastexec.run_signals`, Markt-Einstieg am ersten Trade ≥ Entscheidung + Latenz, Slippage je Market-Fill |
| Primär | Slippage 1 Tick, Latenz 250 ms, 1 MNQ fest, Gebühren aus `config/fees/amp-rithmic-mnq.example.json` |
| Sensitivität | Slippage 2/3/5; Latenz 100/500 ms; ohne 5 beste Tage; je Jahr; Long/Short; RTH/Nacht |
| Risiko | max. 1 offene Position je Variante, 1 Kontrakt, keine bindende Tagesgrenze |
| Kausalität | Fenstermerkmale nur aus Trades mit Zeit < Fensterende; Entscheidung am ersten Trade ≥ Fensterende; Schwellen und β nur aus Vortagen |

## 1. Fenster und Merkmale

- **Fenster:** 30 min, ausgerichtet an der Globex-Sitzung. Start 18:00 ET, also auf ET-Halbstunden; `bucket` = ET-Halbstunde des
  Fensterbeginns.
- **Je Fenster w:**
  - Eröffnung `o_w` = erster Trade, Schluss `c_w` = letzter Trade, Hoch, Tief;
  - `r_w = c_w − o_w` in Ticks;
  - `S_w = Σ a_i q_i`;
  - Trade-Anzahl `N_w`;
  - `RV_w` = Σ der quadrierten Minutenrenditen (nur direkt aufeinanderfolgende Minuten).
- **Gültig:** `N_w ≥ 100` und `n̂_w` schätzbar.
- **Endogenität `n̂_w` (Momenten-Proxy, keine MLE):**
  - **Aggressor-Ereignis:** Folge von Trades mit gleicher Millisekunde und gleicher Seite. Alle Jahre auf einem einheitlichen ms-Raster;
    kein künstliches Jittern.
  - **Zählung:** Ereignisse in 10-s-Bins. Das Fenster hat 6 Blöcke zu 5 min (stückweise konstante Baseline nach Wehrli 2021).
  - **Je Block:** Fano-Faktor `F_b = Var/Mittel` der 30 Bin-Zahlen, nur wenn der Block ≥ 30 Ereignisse hat.
  - **Fenster:** `F_w` = Mittel der gültigen Blöcke; mindestens 4 von 6 nötig.
  - **Schätzer:** `n̂_w = max(0, 1 − 1/√F_w)`. Grundlage: Für einen stationären Hawkes-Prozess gilt `Var(N)/E(N) → 1/(1−n)²`, wenn
    die Zählskala groß gegen den Kern ist.
  - **Ehrlicher Vorbehalt:** Das ist ein Proxy. Er ist nach oben verzerrt, wenn Kernskalen > 10 s oder Baseline-Schwankungen innerhalb
    eines 5-min-Blocks auftreten (Filimonov/Sornette 2015).
- **Historie (je Bucket):** die letzten 120 gültigen Fenster aus **Vortagen**; ein Bucket braucht mindestens 40 davon.
  - `q_r(x)` = Quantil von |r|;
  - `q_n(x)` = Quantil von n̂;
  - `β_b = Σ r S / Σ S²` (Fluss-Impact durch den Ursprung);
  - `q_D(x)` = Quantil von `|r − β_b S|` über dieselben Vortagsfenster, mit dem aktuellen `β_b`.

## 2. Varianten und Handelsregel

Gemeinsame Ausstiegsregel:

- **Entscheidung:** erster Trade ≥ Fensterende. Kein Einstieg, wenn das Fensterende > Sitzungsende − 31 min. Flat 1 min vor
  Sitzungsende.
- **Stop STRUCTURAL_ABSOLUTE:**
  - Short: `max(Hoch_w + 2, c_w + 8)`;
  - Long: `min(Tief_w − 2, c_w − 8)`.
- **Ziel:** FIXED_TICKS vom Fill, `max(8, round(0,5·|X|))`. X ist die Größe, gegen die gehandelt wird (Rückkehr zur Fenstermitte).
- **Zeitausstieg:** 30 min nach dem Fill (Ende des Folgefensters).

| ID | Ereignis | Richtung | X | Rolle |
|---|---|---|---|---|
| `G11/HIGH` | `n̂_w ≥ q_n(0,8)` und `|r_w| ≥ q_r(0,8)` und `|r_w| ≥ 8` | `−sign(r_w)` | `r_w` | **Primär 1** |
| `G11/LOW` | `n̂_w < q_n(0,5)` und `|r_w| ≥ q_r(0,8)` und `|r_w| ≥ 8` | `−sign(r_w)` | `r_w` | Kontrast (gleiche Bewegung, wenig Endogenität) |
| `G20/RES` | `D_w = r_w − β_b S_w`, `|D_w| ≥ q_D(0,9)` und `|D_w| ≥ 8` | `−sign(D_w)` | `D_w` | **Primär 2** |
| `G20/RAW` | `|r_w| ≥ q_r(0,9)` und `|r_w| ≥ 8` | `−sign(r_w)` | `r_w` | Kontrast (reine Renditeumkehr, verworfen) |

## 3. Kontrollen und Mechanismus-Tests

- **(1) Zufallsrichtung** je Variante: 20 Seeds, gleiche Zeitpunkte, gleicher Stopabstand, gleiches Ziel.
  `p_ctrl` = Anteil der Seeds mit Netto ≥ echtem Netto.
- **(2) G11-Mechanismus (Pflicht, Literatur: „nur der Interaktionsterm zählt“):**
  - Regression über alle gültigen gehandelten Fensterpaare (w, w+1 desselben Tages, beide gültig):
    `c_{w+1} − c_w = a + b₁ r_w + b₂ ln N_w + b₃ RV_w + b₄ n̂_w + b₅ n̂_w·r_w`.
  - OLS mit Newey-West (5 Lags).
  - H1: `b₅ < 0`; einseitiges `p_mech(G11)`.
- **(3) G20-Mechanismus (Pflicht):** Welch, einseitig, `E[Netto je Trade | G20/RES] > E[Netto je Trade | G20/RAW]` (M0).
  Ergebnis: `p_mech(G20)`.
- **(4) Beschreibend:** Welch `G11/HIGH > G11/LOW`.

## 4. Gate (je Primärvariante)

- ≥ 200 Trades
- PF ≥ 1,10
- Erwartung > 0
- netto > 0 bei 2 Ticks Slippage
- `p_ctrl` < 0,10
- Holm-p ≤ 0,20. Holm läuft über {G11/HIGH, G20/RES}; die p-Werte stammen aus dem einseitigen zirkulären Block-Bootstrap
  (5-Tage-Blöcke, 5.000 Ziehungen) auf die Tagesnetto-Reihe (M0).
- `p_mech` < 0,10
- **Kill:** netto negativ in ≥ 2 der 4 DEV-Jahre

## 5. Tests vor dem Einfrieren

`test_study3.py`: 8 Tests, alle grün.

| Test | Prüft |
|---|---|
| n̂ bei Poisson-Zählung | n̂ < 0,15 |
| n̂ bei Clustern | n̂ > 0,5 |
| Fenstermerkmale | korrekt berechnet |
| ms-Ereignisbündelung | gleiche ms und gleiche Seite = ein Ereignis |
| Klassifikation | Varianten nach §2 |
| **Präfix-Kausalität** | Schnitte bei 30/55/80 % der Sitzung; Entscheidung am ersten Trade ≥ Fensterende |
| Stop-/Zielgeometrie | Stop auf der richtigen Seite, ≥ 8 Ticks; Ziel ≥ 8 Ticks |
| Historie | erst ab 40 Vortagen je Bucket |
| Tageslauf | 20 Kontroll-Seeds, Haltedauer-Grenze |

**Mutationsprobe:** Alle 6 Mutanten werden erkannt.
- Entscheidung innerhalb des Fensters
- Fenster um 1 min in die Zukunft verschoben
- Richtungsumkehr G11
- n̂-Formel invertiert
- Historien-Minimum entfernt
- Richtungsumkehr G20

## 6. Ablauf nach dem Ergebnis

1. Bericht `docs/genesis/STUDY3_ERGEBNIS_DEV.md` und Einträge im Experimentlog (`STUDY3/<ID>`), auch wenn das Ergebnis negativ ist.
2. **Besteht eine Primärvariante:**
   - Erst Stopp und Rückmeldung; die Freigabe von VAL entscheidet der Hauptstrang.
   - Dann VAL einmal mit eingefrorener Konfiguration. Bestanden heißt: netto > 0 und PF ≥ 1,05.
   - Danach FINAL 2025 einmal, dann Lucid V2.
3. **Besteht nichts:** dokumentieren, keine Nachoptimierung auf DEV.
