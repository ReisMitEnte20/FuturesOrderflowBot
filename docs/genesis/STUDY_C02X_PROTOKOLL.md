# Studie C02X: Nachtest von STUDY11/C02 („Rauschband“) auf 2019-05..2020-12 – PROTOKOLL

**Status:** **EINGEFROREN (Lock `STUDY_C02X_PROTOKOLL.lock.json`, Version c02x-v1), vor jedem Zugriff auf Y2019/Y2020.**

- **Freigabe:** Der Nutzer hat am 2026-12-24 zugestimmt („klingt gut“), als Antwort auf die ausdrückliche Frage des Hauptstrangs,
  ob C02X einmalig auf 2019/2020 laufen darf.
- **Grundlage:** übernommen aus `STUDY_C02X_PROTOKOLL_ENTWURF.md`, inhaltlich unverändert.
- **Stand beim Einfrieren:** kein Lauf, kein Cache-Bau, kein Zugriff auf Preise aus 2019/2020.
- Alle Zahlen in §5 und §7 stammen ausschließlich aus DEV (2021-01..2024-06): aus den Tagesdateien von Studie 11 und aus dem
  unabhängigen Audit `STUDY11_C02_AUDIT.md`.
- Vergleich: `STUDY_X_VERGLEICH.md`.

## 0. ⚠ Dieser Test verbraucht die Blöcke 2019 und 2020 einmalig

- **Y2019** (2019-05-06..12-31, Registerzweck `robustness`) und **Y2020** (2020, Zweck `stress`) sind auf Tickebene unberührt.
- Schon der Bau des 1m-Caches für 2019/2020 liest deren Preise. Er gehört deshalb zum Lauf und findet erst nach der Freigabe statt.
- **Danach sind die Blöcke für die Trend-/Fortsetzungsfamilie verbraucht.** Das betrifft C02, Studie 7 (K01–K09, auch K02) und N03/OF1.
  N03X und K02X wären auf diesen Blöcken nicht mehr sauber testbar.
- Für andere Familien gelten die Blöcke als „eingesehen für C02X“.
- **Genau ein Lauf.** Keine Wiederholung mit geänderten Parametern.
- **Registerprüfung getrennt je Block:** `check_use(…2019…, "robustness")`, `check_use(…2020…, "stress")`. Das gilt auch für den Cache-Bau.
  `research_split.json` bleibt unverändert.
- Ersetzt **keine** VAL (2H2024) und **keinen** FINAL-Test (2025).

## 1. Was getestet wird

C02 wie in `STUDY11_PROTOKOLL.md` §1 (eingefroren 2026-12-24T04:35:48Z), über den Code-Pfad
`study11.na_checks → study11.na_run` mit `Hist11`. Die einzige Änderung ist die Korrektur in §1a.

| Punkt | Festlegung |
|---|---|
| Band | σ(m) = Mittel \|c(m)/O − 1\| der 14 vorherigen Sitzungen (≥ 371/390 RTH-Minuten). Oben = max(O, Vortagesschluss)·(1 + σ), unten = min(O, Vortagesschluss)·(1 − σ), VM = 1 |
| Prüfzeiten | 10:00, 10:30, …, 15:30, Entscheidung mit dem Schluss der Minute davor, Einstieg an der Eröffnung der nächsten |
| Einstieg | Flat und Schluss jenseits des Bandes → Einstieg in diese Richtung |
| Ausstieg | Long unter max(Band, VWAP), Short über min(Band, VWAP). Jenseits des Gegenbandes wird gedreht |
| **Flat** | **15:59 ET bzw. Sitzungsende − 1 min, falls früher** (`batch1m.flat_ns`), siehe §1a |
| Katastrophen-Stop | max(8, 2 × mittlere RTH-Spanne der 20 Vortage) |
| Aufwärmen | 40 Tage wie Studie 11. 2019: die ersten 40 gültigen Tage ab 2019-05-06 ohne Handel. 2020: Historie läuft aus 2019 weiter |
| Kosten | aus `config/`. S1 = 1 Tick primär, S2 Gate, S3 Bericht |
| Daten | nur `COMPLETE*`-Tage: 2019 163, 2020 255, also ≈ 378 handelbare Tage |

**Erwartete Trades:** DEV-Rate 0,874 je Tag (739 auf 846 Tagen). Daraus folgen **≈ 330 Trades** (≈ 107 in 2019, ≈ 223 in 2020).

### 1a. Korrektur einer Implementierungsabweichung: Flat 15:59 statt 16:59 (keine Optimierung)

**Befund (Audit, Abschnitt 1.7):**
- Protokoll Studie 11 und Paper legen für C02 „Flat 15:59 bzw. Sitzungsende − 1 min“ fest. Das Paper schließt um 16:00.
- `study11.Day11.flat` setzt aber für alle Hypothesen Sitzungsende − 1 min, an normalen Tagen also **16:59 ET**.
- 36 % der C02-Trades liefen bis 16:59.

**Festlegung für C02X:**
- Es gilt der **Protokoll- und Paperwert 15:59** (`batch1m.flat_ns`). Er gilt auch für Zufallsrichtung, Beta-Basis und Timing-Placebo.
- Das ist die Rückkehr zur vorab geschriebenen Regel, keine Parameterwahl nach Ergebnis.
- **15:59 schneidet in DEV schlechter ab als 16:59** (+12.146 statt +13.618). Die Korrektur macht den Test also strenger.
- Alles andere bleibt unverändert: Prüfzeiten enden um 15:30, Band/VWAP-Ausstiege und Drehen sind nicht betroffen, nur der Zeitausstieg.

**DEV-Referenz C02 mit Flat 15:59** (aus den Audit-Tagesdateien, `power_c02x.py --flat 1559`):

| Kennzahl | Wert |
|---|---|
| Trades | 739 |
| Netto S1 / S2 | **+12.146 / +11.407** |
| PF | **1,36** |
| Long / Short | +9.268 / +2.878 |
| Beta-Überschuss | +12.278 |
| p_dir | 0,00 (Mittel Zufallsrichtung −2.254) |
| Je Jahr | 2021 +2.443 (PF 1,38) · 2022 +4.316 (1,30) · 2023 +3.928 (1,48) · 2024 H1 +1.458 (1,33) |
| Max. Drawdown (Tage) | −1.165 |
| Beste 10 Tage | +5.822 (48 %) |

Zum Vergleich der geloggte Studie-11-Wert mit 16:59: +13.618, PF 1,40.

## 2. Timing-Kontrolle: Placebo (a″) statt des Studie-7/11-Placebos (vorregistrierte Protokolländerung, zählt in N, +1)

**Das alte Placebo** (Studie 7/11) zieht eine Einstiegsminute im ganzen Fenster 10:00–15:30 und handelt mit der Seite der Regel.
Für Regeln, deren **Seite erst zur Signalzeit feststeht**, ist das nicht kausal.
- Audit (a′): **88,5 % des Placebo-Gewinns** (+26.021 von +29.392) stammen aus Einstiegen **vor** dem Bandbruch, mit einer Seite, die
  man dann noch nicht kennen kann.
- Netto je Trade: +108 vor dem Signal, +7 danach.
- Es misst also „Tagesrichtung im Nachhinein bekannt“, nicht das Timing der Regel.

**Verworfen: Variante (a)** = zufälliger Einstieg nach dem Signal, gleicher Ausstieg wie die Regel. Sie war im ersten Entwurf vorgesehen.
- **Audit-Ergebnis:** Mittel −15.375, also in die Gegenrichtung verzerrt.
- **Grund:** Der Regelausstieg ist eine *Stoppzeit*. Die Position schließt, wenn der Preis unter Band/VWAP zurückfällt. Ein späterer
  Einstieg innerhalb desselben Trades kauft im Mittel teurer, als der Regelausstieg verkauft.
- (a) wäre zu leicht zu schlagen und **kein** brauchbares Kriterium. Es entfällt.

**Kontrolle für C02X, Placebo (a″) mit fester Ausstiegsuhrzeit:**
- **Echt:** Je C02-Trade wird zur echten Einstiegszeit T in Regelrichtung eingestiegen und **bis Flat 15:59 gehalten**. Gleicher
  Stop-Abstand.
- **Placebo:** gleiche Seite, gleicher Stop, Einstieg T₂ gleichverteilt aus den Minuten [T, min(Flat, 15:30)), ebenfalls bis Flat
  15:59 gehalten. Kein Pfad-Ausstieg, also keine Stoppzeit-Verzerrung.
- **Seeds:** ≥ 20 (b6.SEEDS 1..20). Je Seed wird eine Placebo-Summe über alle Trades gebildet.
- **p_time_a″** = Anteil der Seeds mit Placebo-Summe ≥ echter Summe. **Bestanden, wenn p < 0,10.**
- **Code:** `audit_c02.fixed_exit_pair`, mit `dv.flat = batch1m.flat_ns(day)`.
- **Frage dahinter:** Trägt der Zeitpunkt des Bandbruchs Information? Steigt man zum Bruch in die dann bekannte Richtung ein, ist das
  besser als ein späterer Einstieg in dieselbe Richtung?
- **Offengelegt:** (a″) prüft das Timing des **Signals**, nicht den Trailing-Ausstieg der Regel. Den Ausstieg decken K1–K6 ab.
- **Ehrlichkeit:** (a″) wurde **post hoc** formuliert, vom Prüfer nach Sichtung des C02-Ergebnisses. Darum gilt es nur auf unberührten
  Daten, und es wird im Mehrfachtest-Budget gezählt.
  - N = Log-Konfigurationen beim Einfrieren + 1. Stand jetzt 75 Einträge, also N ≈ 76 bekannt bzw. ≈ 106 konservativ.

## 3. Ausführung: Balken für das Signal, Ticks zur Kontrolle

- **Cache:** nach der Freigabe 1m-Balken für 2019/2020 mit der eingefrorenen Funktion `bars1m.build_bars` (Studie-6-Lock).
  - Erzeugt durch ein neues Skript `build_bars_x.py`, in das separate Verzeichnis `A:/FOB-Data/_state/research/bars1m_x/` mit eigenem
    Manifest.
  - DEV-Cache und `bars1m.py` bleiben unverändert (`bars1m build` ist auf DEV gesperrt).
- **Signal:** auf Balken über `study11.na_checks`/`na_run`, mit Flat nach §1a.
- **Ausführung doppelt:**
  - auf Balken (`batch1m`);
  - je Trade zusätzlich **tickgenau** über `fastexec`, wie in `audit_c02.tick_trade`: Entscheidung am letzten Tick vor T, Fill am ersten
    Tick ≥ T ± Slippage, fester Stop ab Fill, Ausstieg am ersten Tick ≥ Ausstiegsplan.
- **Kontrollen** (Zufallsrichtung, Placebo (a″), Beta) laufen auf Balken.
- **Technische Gültigkeit:** Ist die mittlere |Δ| Netto je Trade zwischen Tick- und Balkenausführung größer als 1,00 USD, ist der Lauf
  **ungültig** und wird nicht ausgewertet. Im DEV-Audit war die Abweichung 0,00 USD bei 739/739 Trades.

## 4. Feste Bestehenskriterien (alle Pflicht, Y2019 + Y2020 zusammen, Flat 15:59)

| # | Kriterium |
|---|---|
| K1 | Netto S1 > 0, PF ≥ 1,10, netto S2 > 0. Muss **tickgenau und auf Balken** gelten |
| K2 | Einseitiger Block-Bootstrap (5-Tage-Blöcke, Tagesnetto, tickgenau) p < 0,10 |
| K3 | Beta-Überschuss über „immer long zur selben Uhrzeit und Haltedauer“ (Definition Studie 7/11, Ausstieg min(Plan, 15:59)) > 0 |
| K4 | Keiner der beiden Blöcke mit PF < 0,90 |
| K5 | Short-Seite nicht signifikant negativ (Verstoß, wenn netto_short < 0 und `p_short_neg` < 0,10) |
| K6 | Zufallsrichtung (20 Seeds) p < 0,10 |
| K7 | **Timing-Placebo (a″)** (§2), ≥ 20 Seeds, p < 0,10 |

**Nur Bericht:**
- das alte Timing-Placebo und Variante (a)
- `p_beta`
- je Jahr, je Seite
- Tick-/Balken-Differenz
- S3
- Konzentration (beste 10 Tage)
- Tage mit mehr als 3 Trades
- DSR mit N bekannt bzw. konservativ
- der Wert mit Flat 16:59, rein deskriptiv

## 5. Teststärke (Simulation aus DEV, `power_c02x.py --flat 1559`, 400 Wiederholungen)

**Methode:**
- Je Wiederholung 378 Tage aus den 846 DEV-Handelstagen, gezogen in 5-Tage-Blöcken; Aufteilung 123 / 255 Tage für K4.
- **Abschlag:** wird vom Netto je Trade, vom Beta-Überschuss, von S2 und von der echten (a″)-Summe abgezogen. Zufallsrichtung und
  Placebo bleiben unverändert.
- Alle Werte mit Flat 15:59:
  - Netto je Trade aus den Audit-Tagesdateien.
  - Zufallsrichtung exakt aus denselben Seeds wie `study11.controls` (geschlossene Form; gegen die geloggten 16:59-Werte auf
    10⁻¹³ USD geprüft).
  - (a″) wurde für 15:59 neu auf DEV-Balken gerechnet.

**DEV-Wert (a″) bei 15:59:** echt (Signal bis Flat) **+20.259**, Placebo-Mittel +8.959, Maximum +13.463, **0/20 ≥ echt**.
Mit 16:59 laut Audit: +23.036 gegen +11.069.

| Szenario | Trades | K1 | K2 | K3 | K4 | K5 | K6 | K7 | K1–K6 | **K1–K7** |
|---|---|---|---|---|---|---|---|---|---|---|
| DEV-Effekt voll wahr | 331 | 0,96 | 0,84 | 0,99 | 0,96 | 0,99 | 0,77 | 0,90 | 0,72 | **0,68** |
| Abschlag 50 % (Selektion: Bester von 4 in Studie 11, N ≈ 76–106) | 331 | 0,70 | 0,42 | 0,89 | 0,83 | 0,90 | 0,40 | 0,49 | 0,29 | **0,21** |
| kein Effekt (falsch-positiv) | 331 | 0,22 | 0,10 | 0,51 | 0,51 | 0,70 | 0,09 | 0,09 | 0,05 | **0,02** |

Zum Vergleich mit dem geloggten Flat 16:59 (K1–K6, ohne K7): 0,78 / 0,30 / 0,045.

**Einordnung:**
- Klar mehr Teststärke als N03X (≈ 22 % / 9 %) und K02X (≈ 15 % / 4 %), bei einem Fehlalarm-Risiko von etwa 2 %.
- Engpass bei Abschlag sind K6 (Zufallsrichtung) und K7 (a″).
- **Vorbehalte:**
  - Das Resampling unterstellt eine DEV-ähnliche Verteilung. 2020 hatte deutlich höhere Volatilität und mehr Trendtage.
  - Der Abschlag ist eine Annahme.
  - DSR auf DEV nur 0,19 / 0,14.
  - 48 % des Nettos stammen aus den besten 10 Tagen.

## 6. Folgen (vor dem Lauf festgelegt), jeder Schritt nur mit Freigabe des Nutzers

- **Bestanden (K1–K7, technisch gültig):**
  1. C02 wird Kandidat für **VAL 2H2024**, einmalig, unverändert (Flat 15:59).
     - Laut Register ist VAL nicht unberührt: 1m 2024-07..10 in ALPHA4 Charge 2/N, ganzes Halbjahr in O01.
     - Für C02 bisher ungenutzt. Erwartet ≈ 110 Trades.
  2. Danach **FINAL 2025**, einmalig (`final_once`).
  3. Danach Forward bzw. Lucid nur im Simulator bzw. Paper. Keine Echtgeld- oder Prop-Orders ohne gesonderte Freigabe.
- **Nicht bestanden:** Die Familie Rauschband bzw. Intraday-Trend vom Eröffnungsband wird geschlossen. Keine Varianten wie anderes VM,
  andere Prüfzeiten, Flat 16:59, „halten bis Flat“ oder nur long.
- **Ungültig** (Datenfehler, Tick-/Balken-Differenz > 1 USD je Trade, Guard-Abbruch ohne vollständige Fortsetzung): keine Auswertung.
  Fortsetzung nur aus Checkpoints mit identischem Code.

## 7. Audit-Ergebnis (`STUDY11_C02_AUDIT.md`, unabhängige Prüfung auf DEV, post hoc)

| Prüfung | Ergebnis | Bedingung für C02X |
|---|---|---|
| Leck/Lookahead (Band, Gap, Entscheidung, Einstieg, Ausstieg; 6 Mutanten erkannt) | **kein Leck** | erfüllt |
| Nachbau Studie 11 | 846 Tage, 0 Abweichungen | erfüllt |
| Tickgenau (`fastexec`) gegen Balken | **0,00 USD** je Trade (Mittel/Median/Max), 739/739, Fills 100 % gleich | erfüllt (≤ 1 USD) |
| Altes Placebo | 88,5 % des Gewinns aus Einstiegen vor dem Signal → nicht kausal | Kontrolle ersetzt (§2) |
| Placebo (a), Ausstieg der Regel | −15.375, in die Gegenrichtung verzerrt | als Kriterium verworfen (§2) |
| **Placebo (a″), feste Ausstiegsuhrzeit** | 16:59: +23.036 gegen +11.069, 0/20 · **15:59: +20.259 gegen +8.959, 0/20** | erfüllt (p < 0,05) |
| Implementierungsbefund | Flat 16:59 statt 15:59 | korrigiert (§1a) |
| Stabilität (Band 0,8 / 1,2 × σ; verschobenes Signal +15/+30/+60 min) | alle Jahre positiv; Netto fällt mit der Verschiebung monoton, bleibt aber positiv | nur Bericht |

- **Urteil des Audits:** technisch sauber, statistisch auf DEV nicht gesichert. C02 ist der ernsthafteste Kandidat der GENESIS-Reihe
  für einen unabhängigen Test.
- **Vorab festgelegte Verwendung:** Das Audit konnte C02X nur stoppen, nicht lockern. Keine der Stopp-Bedingungen ist eingetreten:
  - kein Leck;
  - Abweichung 0,00 ≤ 1 USD;
  - (a″) in DEV p < 0,10.

## 8. Ausführung nach Freigabe

**Code steht bereit** (nicht eingefroren, nicht gelaufen):
- `research/genesis-engine/build_bars_x.py`, `study_c02x.py`, `test_study_c02x.py`.
- Alle Befehle, die 2019/2020 berühren, haben eine **harte Sperre**: Ohne `--approved-by-user <JJJJ-MM-TT>` (gültiges Datum, nicht
  in der Zukunft) **und** einen vorhandenen, unveränderten `STUDY_C02X_PROTOKOLL.lock.json` brechen sie vor jedem Datenzugriff ab
  (Exit 2).
- Zusätzlich gibt es je Tag `check_use`: 2019 mit `robustness`, 2020 mit `stress`. DEV, VAL, FINAL und 2019 vor dem 06.05. werden
  verweigert.

**Lock umfasst:**
- das Protokoll;
- `study_c02x.py`, `build_bars_x.py`, `test_study_c02x.py`;
- `study11.py`, `audit_c02.py`, `batch1m.py`, `bars1m.py`, `fastexec.py`, `tickengine.py`, `risk.py`.

Jede spätere Änderung an einer dieser Dateien sperrt Bau, Lauf und Bericht.

**Flat 15:59 ohne Eingriff in `study11.py`:**
- Die Tagessicht `DayX(Day11)` setzt `flat = batch1m.flat_ns(day)` und wird an `na_checks`, `na_run`, `controls`, `session_grid` und
  (a″) übergeben.
- Die Historie (Band, Gap, Katastrophen-Stop) wird wie in Studie 11 mit `Day11` fortgeschrieben.

**DEV-Paritätsprobe** (bereits gelaufen, nur DEV, kein Log, `study_c02x.py parity-dev`, 2 min 53 s):
- Der C02X-Motor reproduziert die Audit-Referenz exakt: 739 Trades, +12.145,58 USD, max. |Δ| je Trade 0,00, Placebo (a″) je Tag
  und Seed |Δ| 0,00.

**Befehlsfolge** (Venv-Python, Arbeitsordner `research/genesis-engine`, Datum = Freigabedatum des Nutzers):

| # | Schritt | Befehl / Handlung | geschätzte Dauer |
|---|---|---|---|
| 0 | Freigabe | Nutzer nennt das Datum, z. B. `2026-12-24` | – |
| 1 | Protokoll | Diesen Entwurf als `docs/genesis/STUDY_C02X_PROTOKOLL.md` übernehmen (Status „eingefroren“, sonst unverändert). Alle Tests grün: `python -m unittest discover -p "test_*.py"` | 3 min |
| 2 | Einfrieren | `python study_c02x.py freeze --approved-by-user 2026-12-24 --version c02x-v1`, danach Commit von Protokoll und Lock durch den Hauptstrang | < 1 min |
| 3 | Balken 2019/2020 | `python build_bars_x.py --approved-by-user 2026-12-24` → `A:/FOB-Data/_state/research/bars1m_x/` (≈ 420 Tagesdateien, DEV-Bau ≈ 1 s/Tag; 2019/2020-Dateien sind kleiner) | 5–8 min |
| 4 | Lauf | `python study_c02x.py run --approved-by-user 2026-12-24` (Balken, Kontrollen, (a″), tickgenau je Trade) | 3–6 min |
| 5 | Bericht + Log | `python study_c02x.py report --approved-by-user 2026-12-24 --log` → `study_c02x_report.json`. Zwei Log-Einträge (Y2019 `robustness`, Y2020 `stress`) unter der Sperrdatei. Verweigert, wenn der Lauf unvollständig oder technisch ungültig ist oder C02X schon geloggt wurde | < 1 min |
| 6 | Ergebnis | `docs/genesis/STUDY_C02X_ERGEBNIS.md` aus dem Bericht schreiben: K1–K7 je Block und gesamt, Gültigkeit, Bericht-Kennzahlen. Commit durch den Hauptstrang | 15 min |

**Gesamt ≈ 30 min**, davon ≈ 15 min Rechenzeit.

**Ablaufregeln:**
- **Abbruch durch den Resource Guard:** denselben Befehl erneut starten. Bau und Lauf setzen aus Checkpoints fort (Bau: Guard-Checkpoint
  plus vorhandene Tagesdateien; Lauf: eine `.pkl` je Tag).
- **Bericht ohne `--log` vorher ansehen:** erlaubt, ändert aber nichts. Ein gültiger, vollständiger Lauf **wird** geloggt, unabhängig
  vom Ergebnis.
- Es gibt keinen zweiten Lauf und keine Parameteränderung nach Sicht.
