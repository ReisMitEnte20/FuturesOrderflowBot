# ENTWURF – Studie K02X: unveränderter Nachtest von STUDY7/K02 („VWAP-Pullback an Trendtagen“) auf 2019-05..2020-12

**Status:** **ENTWURF, nicht eingefroren, nicht gelaufen.** Vorlage für die Entscheidung des Nutzers am 24.12.2026 um 12:00.

- Es gibt keinen Lock, keinen Lauf, keinen Cache-Bau und keinen Zugriff auf Preise aus 2019/2020. Für die Tageszahlen wurden nur die
  Status-Manifeste gezählt (Zweck `qa`).
- Die Teststärke (§4) stammt ausschließlich aus DEV-Tagesdateien von Studie 7.
- Vergleich mit N03X und Empfehlung: `STUDY_X_VERGLEICH.md`.

## 0. ⚠ Dieser Test verbraucht die Blöcke 2019 und 2020 einmalig

- **Y2019** (2019-05-06..12-31, Registerzweck `robustness`) und **Y2020** (2020, Zweck `stress`) sind auf Tickebene unberührt.
- **Schon der Bau des 1m-Caches liest die Preise dieser Blöcke.** Er ist deshalb Teil des Laufs und findet erst nach der Freigabe statt.
- Nach dem Lauf sind die Blöcke **für die Fortsetzungs-/Trend-Familie verbraucht**. Das betrifft K02 und alle Verwandten aus Studie 7
  (K01–K09) sowie die Erststunden-Fortsetzung N03/OF1. Für andere Familien gelten sie als „eingesehen für K02X“.
- **Ein Lauf**, keine Wiederholung mit geänderten Parametern.
- **Registerprüfung getrennt je Block:** `check_use(…2019…, "robustness")`, `check_use(…2020…, "stress")`. Der Cache-Bau wird
  genauso geprüft. `research_split.json` bleibt unverändert.
- Ersetzt **keine** VAL (2H2024) und **keinen** FINAL-Test (2025).

## 1. Was getestet wird (unverändert aus Studie 7)

K02 wie in `STUDY7_PROTOKOLL.md` §1 (eingefroren 2026-12-24T03:39:36Z, `study7.py` SHA256 7ed563de…), Code-Pfad
`study7.features → study7.signals` **unverändert**:

| Punkt | Festlegung |
|---|---|
| Raster | Entscheidung je Minute 10:30..14:30 ET (241 Zeitpunkte), nur aus Balken mit Beginn < T |
| VWAP | laufender RTH-VWAP ab 09:30 aus den Balken (Σ Balken-VWAP × Volumen / Σ Volumen) |
| Long | ≥ ⅔ der RTH-Minuten schlossen über dem laufenden VWAP, die Vorminute schloss darüber, und die letzte Minute berührt den VWAP (Tief ≤ VWAP < Schluss) |
| Short | gespiegelt |
| Häufigkeit | je Seite einmal, eine Position (Ausstieg Flat, daher praktisch ≤ 1 Trade je Tag) |
| Ausstieg | Flat 15:59 ET bzw. Sitzungsende − 1 min |
| Stop | `SD_60` = max(8, 2 × mittlere \|60-min-Bewegung\| RTH der 20 Vortage) |
| Aufwärmen | 40 Tage wie Studie 7. 2019: die ersten 40 gültigen Tage ab 2019-05-06 ohne Handel (keine Daten davor). 2020: Historie läuft aus 2019 weiter |
| Kosten | aus `config/`. S1 = 1 Tick primär, S2 Gate, S3 Bericht |
| Daten | nur `COMPLETE*`-Tage: 2019 163 (8 PARTIAL), 2020 255 (4 PARTIAL), also ≈ 378 handelbare Tage |

**Erwartete Tradezahl:** DEV 552 Trades auf 846 Tagen (0,65 je Tag). Daraus folgen **≈ 248 Trades** (≈ 80 in 2019, ≈ 167 in 2020).

## 2. Ausführung: Balken für das Signal, Ticks für die Ausführung (Begründung)

**Das Signal ist auf 1m-Balken definiert** (Minutenschlüsse, Balken-VWAP, ⅔-Anteil der Minuten).
- Würde man es direkt aus Ticks neu rechnen, entstünde eine zweite Implementierung mit Abweichungsrisiko. Der Test wäre dann nicht
  mehr „K02 unverändert“.
- **Deshalb:** Die 1m-Balken für 2019/2020 werden nach der Freigabe mit der eingefrorenen Funktion `bars1m.build_bars` gebaut
  (Studie-6-Lock).
  - Das geschieht über ein neues Skript `build_bars_x.py`, in ein **separates** Verzeichnis `A:/FOB-Data/_state/research/bars1m_x/`
    mit eigenem Manifest.
  - Der DEV-Cache und `bars1m.py` bleiben unverändert. `bars1m build` ist fest auf DEV gesperrt und wird **nicht** geändert.

**Die Ausführung läuft doppelt:**
- **Tickgenau** über `fastexec`:
  - Einstieg ist der erste Tick ≥ T, Markt, 1 Tick Slippage, 250 ms Latenz wie Studie 5.
  - Der Stop ist `FIXED_DISTANCE_FROM_FILL` mit `SD_60`.
  - Flat wie oben.
- **Auf Balken** über `batch1m.simulate`, identisch zu DEV.
- Die Kontrollen (Zufallsrichtung, Timing-Placebo) und die Beta-Basislinie laufen auf Balken, genau wie Studie 7 sie definiert.
- **Technische Gültigkeit:** mittlere |Δ| Netto je Trade zwischen Tick- und Balkenausführung ≤ 1,00 USD. Der DEV-Abgleich in
  Studie 6 ergab 0,07 USD. Liegt der Wert darüber, ist der Lauf ungültig und wird nicht ausgewertet.

**Warum nicht nur Ticks und nicht nur Balken?**
- Nur Ticks ändert die Signaldefinition.
- Nur Balken ließe die Ausführungsannahme ungeprüft. Vor einer VAL ist ohnehin eine tickgenaue Nachrechnung Pflicht. Hier fällt sie
  ohne Zusatzkosten mit an.

## 3. Feste Bestehenskriterien (alle Pflicht, Y2019 + Y2020 zusammen)

| # | Kriterium |
|---|---|
| K1 | Netto S1 > 0 und PF ≥ 1,10, zusätzlich netto S2 > 0. Muss **tickgenau und auf Balken** gelten |
| K2 | Einseitiger Block-Bootstrap (5-Tage-Blöcke, Tagesnetto, tickgenau) p < 0,10 |
| K3 | **Beta (Pflicht):** Überschuss über „immer long zur selben Uhrzeit und Haltedauer“ (Definition Studie 7, Mittel über alle gehandelten Tage) > 0. `p_beta` wird berichtet |
| K4 | **Short-Seite:** Short-Trades netto ≥ 0 |
| K5 | Zufallsrichtung (20 Seeds): p_dir < 0,10 |
| K6 | Keiner der beiden Blöcke mit PF < 0,90 |
| K7 | **Timing-Placebo** (gleiche Seite, gleicher Stop, zufällige Minute 10:30–14:30, Flat; 20 Seeds): p_time < 0,10 |

**Nur Bericht:**
- je Jahr, je Seite, Ausstiegsgründe
- `p_beta`, `p_short_neg`
- Tick-/Balken-Differenz
- S3
- Deflated Sharpe mit N = Log-Stand + 18

## 4. Teststärke (Simulation aus DEV, nicht aus 2019/2020)

**Methode:**
- 400 Wiederholungen.
- Je Wiederholung werden 378 Tage aus den 846 DEV-Handelstagen von Studie 7 gezogen, in 5-Tage-Blöcken. Je Tag gehen echtes Netto,
  S2, Beta-Überschuss und die 20 Kontroll-Seeds (Richtung, Zeit) ein.
- Der Effekt je Trade wird um einen **Abschlag** reduziert, die Kontrollen bleiben unverändert.
- Aufteilung in 2019 (die ersten 123 Tage) und 2020 (255 Tage) für K6.
- Ausführung auf Balken, so wie DEV.

| Szenario | Trades | K1 | K2 | K3 | K4 | K5 | K6 | K7 | **alle K1–K7** |
|---|---|---|---|---|---|---|---|---|---|
| DEV-Effekt voll wahr | 248 | 0,72 | 0,45 | 0,78 | 0,77 | **0,16** | 0,83 | 0,93 | **0,15** |
| Abschlag 50 % (Selektion: Bester von 9, insgesamt N ≈ 67) | 248 | 0,48 | 0,24 | 0,55 | 0,61 | 0,05 | 0,69 | 0,72 | **0,04** |
| kein Effekt (falsch-positiv) | 248 | 0,26 | 0,10 | 0,32 | 0,44 | 0,01 | 0,48 | 0,38 | **0,005** |

**Einordnung:**
- **Engpass ist K5 (Zufallsrichtung).**
  - Wegen des Ausstiegs zum Schluss trägt jeder Trade die volle Tagesbewegung bis 15:59.
  - Die Streuung der Zufallsrichtung ist deshalb groß gegenüber dem Vorteil von ≈ 12 USD je Trade.
  - Schon in DEV mit 552 Trades lag p_dir bei 0,15. Mit 248 Trades ist K5 noch schwerer zu erreichen.
- **Selbst wenn K02 echt ist,** besteht der Test nur in etwa **1 von 7 Fällen**. Realistisch mit Abschlag sind es **≈ 4 %**.
- Falsch-positiv ist er fast nie (≈ 0,5 %). Ein **Bestehen wäre also starke Evidenz,** ein **Nichtbestehen fast keine**.
- **Vorbehalte:**
  - Das Resampling nimmt an, dass 2019/2020 wie DEV verteilt ist. 2020 hatte deutlich höhere Volatilität und mehr Trendtage, das
    vergrößert die Streuung.
  - Der Abschlag ist eine Annahme, keine Messung.

## 5. Folgen (vor dem Lauf festgelegt)

- **Bestanden (K1–K7, technisch gültig):** K02 wird Kandidat für VAL 2H2024. Das braucht eine eigene Freigabe, ohne
  Parameteränderung.
- **Nicht bestanden:** Die Familie K02 bzw. VWAP-Fortsetzung an Trendtagen wird geschlossen. Keine Varianten wie andere Anteile, nur
  long oder ein anderer Stop.
- **Ungültig** (Datenfehler, Tick-/Balken-Differenz > 1 USD, Guard-Abbruch ohne vollständige Fortsetzung): keine Auswertung. Fortsetzung
  nur aus Checkpoints mit identischem Code.

## 6. Ablauf nach Freigabe

1. `STUDY_K02X_PROTOKOLL.md` + `build_bars_x.py` + `study_k02x.py` + Tests schreiben.
   - `study_k02x.py` ruft `study7` und `batch1m` unverändert auf und ergänzt `fastexec`.
   - Die Tests prüfen Identität zu `study7` auf synthetischen Tagen, die Registerzwecke je Block, das separate Cache-Verzeichnis und
     die Tick-/Balken-Zuordnung. Dazu kommt eine Mutationsprobe.
2. Einfrieren.
3. Cache-Bau 2019/2020 (Resource Guard).
4. Ein Lauf.
5. Bericht, `STUDY_K02X_ERGEBNIS.md`, zwei Log-Einträge unter der Sperre.
