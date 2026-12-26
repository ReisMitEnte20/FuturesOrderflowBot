# NEXUS M1 · Marktbeschreibung ES gegen MNQ – Ergebnis (MKT-V1.0, DEV, beschreibend)

## Rahmen

- **Protokoll und Lock:** [MARKT_ES_MNQ_PROTOKOLL.md](MARKT_ES_MNQ_PROTOKOLL.md), eingefroren vor dem ersten Ergebnis. Lock `docs/nexus/locks/MARKT_ES_MNQ.lock.json`, Commit `5fe60e55`.
- **Lauf:** 26.12.2026 auf 852 gemeinsamen regulären DEV-Tagen (2021-01-04 bis 2024-06-28), zwei Prozesse, rund 3 min.
- **Register:** `NEXUS/M1-MARKT`, configId `MKT-V1.0`, Zweck `descriptive`.
- **Statistik:** Tag-Block-Bootstrap mit 2.000 Wiederholungen, Holm über 64 Asymmetrietests.
- **Rohwerte:** `A:/FOB-Data/_state/nexus/mkt_v1/report.json` (lokal).
- **Zählung:** 70,4 Mio. 1-s-Intervalle; Lag-Statistiken mit beiden Enden aktiv.

## Kernaussagen

1. **ES läuft MNQ nicht voraus.**
   - Ab 30 s gibt es in keiner Richtung einen messbaren Vorlauf.
   - Auf 1–15 s bewegt sich **MNQ** marginal früher als ES (Asymmetrie negativ), in DEV-A und DEV-B gleich.
   - Wirtschaftlich ist das bedeutungslos: Lag-1-Korrelation ≤ 0,07, erklärte Varianz ≤ 0,5 %, auf 15 s nur noch 0,01.
2. **Orderflow wirkt gleichzeitig, nicht voraus.**
   - Das Delta eines Intervalls erklärt die gleichzeitige Rendite stark: Korrelation MNQ 0,50 (1 s) bis 0,78 (5–30 min), ES 0,43 bis 0,60.
   - Für das **nächste** Intervall ist es praktisch ohne Aussage (|r| ≤ 0,026, meist ≤ 0,01). Auf 1–30 s ist das Vorzeichen leicht negativ, also eine kleine Teilumkehr nach Flussdruck.
   - ES-Delta sagt MNQ-Renditen auf keinem Horizont voraus (|r| ≤ 0,007).
3. **Keine unbedingte Fortsetzung oder Umkehr auf 30 s bis 30 min.**
   - Die Autokorrelation der Renditen ist auf 1–15 s negativ (Mikrostruktur/Bid-Ask-Sprung, bei ES stärker) und ab 30 s ≈ 0 (|r| < 0,01, Intervalle meist mit 0).
   - Ein Vorteil bei 15–120 min Haltedauer kann also nur aus **Bedingungen** kommen (Struktur, Kontext), nicht aus reinem Momentum. Das deckt sich mit S7/S24/S35/S36.

## F3 · Preisentdeckung (alle Fenster gepoolt)

| Horizont | gleichzeitig | ES(t)→MNQ(t+1) | MNQ(t)→ES(t+1) | Asymmetrie A [95-%-KI] | A DEV-A | A DEV-B |
|---|---|---|---|---|---|---|
| 1 s | 0,649 | 0,019 | 0,069 | −0,051 [−0,053; −0,048] | −0,050 | −0,054 |
| 5 s | 0,814 | 0,008 | 0,038 | −0,030 [−0,035; −0,025] | −0,027 | −0,037 |
| 15 s | 0,878 | 0,002 | 0,010 | −0,009 [−0,016; −0,001] | −0,007 | −0,013 |
| 30 s | 0,903 | 0,004 | 0,007 | −0,003 [−0,007; +0,002] | −0,001 | −0,006 |
| 1 min | 0,915 | 0,008 | 0,011 | −0,003 [−0,006; +0,001] | −0,003 | −0,004 |
| 5 min | 0,927 | −0,007 | −0,003 | −0,004 [−0,009; +0,001] | −0,005 | +0,000 |
| 15 min | 0,930 | 0,008 | 0,010 | −0,002 [−0,009; +0,005] | −0,005 | +0,006 |
| 30 min | 0,933 | −0,005 | 0,002 | −0,007 [−0,015; +0,001] | −0,012 | +0,007 |

- Die gleichzeitige Korrelation steigt mit dem Horizont (Epps-Effekt) und liegt ab 5 min stabil bei 0,93.
- **Nach dem Protokollkriterium „belegt“** (≥ 15 s, Holm-p < 0,05, KI ohne 0, gleiches Vorzeichen in DEV-A/B) gelten fünf Zellen, alle mit **MNQ vorn**:

| Zelle | Asymmetrie A |
|---|---|
| 15 s ASIA | −0,034 |
| 15 s LONDON | −0,015 |
| 15 s MID | −0,003 |
| 30 s ASIA | −0,010 |
| 60 s OPEN | −0,015 |

  Die Beträge sind klein. Am deutlichsten ist es in den dünnen Phasen ASIA und LONDON. Dort ist auch die Verzerrung durch nicht-synchronen Handel am größten.
- Die Werte für 1 s und 5 s gelten laut Protokoll nur als Hinweis, mechanisch verzerrbar.
- **Volatilitätsregime:** Auf 1–5 s ist die Asymmetrie in allen drei Regimen gleich (≈ −0,05 bzw. −0,03). Auf 15 s: niedrig +0,003, mittel −0,017, hoch −0,010. Einteilung: 282 / 269 / 280 Tage.

## F4 · Orderflow (Delta je Intervall pro Tag standardisiert)

| Horizont | Δ_ES→r_MNQ(t+1) | Δ_MNQ→r_ES(t+1) | Δ_MNQ→r_MNQ(t+1) | Δ_ES→r_ES(t+1) | Δ_MNQ~r_MNQ gleichz. | Δ_ES~r_ES gleichz. |
|---|---|---|---|---|---|---|
| 1 s | +0,006 | +0,026 | −0,011 | +0,003 | 0,495 | 0,432 |
| 5 s | −0,000 | +0,007 | −0,008 | −0,003 | 0,588 | 0,497 |
| 15 s | −0,004 | −0,003 | −0,008 | −0,009 | 0,659 | 0,534 |
| 1 min | +0,004 | +0,004 | +0,007 | −0,000 | 0,725 | 0,574 |
| 5 min | +0,001 | −0,005 | −0,002 | −0,004 | 0,775 | 0,595 |
| 15 min | −0,000 | +0,010 | +0,012 [KI +0,003; +0,022] | −0,006 | 0,783 | 0,581 |
| 30 min | −0,004 | +0,009 | +0,009 | −0,007 | 0,781 | 0,566 |

- **Folge:** Wer den Fluss eines Intervalls kennt, kennt dessen Preisbewegung. Ihn vorher zu kennen ist mit Trades allein nicht möglich.
- Das erklärt, warum Orderflow-Einstiegssignale in S2–S41 brutto nur 0,5–4 Ticks lieferten. Orderflow taugt höchstens als **Zeitpunkt- oder Ausschlussfilter** innerhalb eines anders begründeten Setups.

## F5 · Autokorrelation der eigenen Renditen

| Horizont | 1 s | 5 s | 15 s | 30 s | 1 min | 5 min | 15 min | 30 min |
|---|---|---|---|---|---|---|---|---|
| MNQ | −0,031 | −0,013 | −0,010 | −0,001 | +0,008 | −0,003 | +0,010 | −0,002 |
| ES | −0,077 | −0,038 | −0,026 | −0,015 | −0,003 | −0,012 | +0,005 | −0,003 |

KI für MNQ: 1 min [+0,001; +0,015]; 5 min, 15 min und 30 min jeweils mit 0.

## F1/F2 · Aktivität, Tradegröße, Volatilität (Mittel je Tag)

| Fenster (ET) | MNQ Trades | MNQ Volumen | ES Trades | ES Volumen | MNQ RV (bp) | ES RV (bp) | MNQ bp je 1.000 Kontr. | ES bp je 1.000 Kontr. |
|---|---|---|---|---|---|---|---|---|
| ASIA 18–02 | 71.980 | 81.344 | 49.282 | 63.177 | 42,0 | 34,4 | 7,10 | 7,49 |
| LONDON 02–08:30 | 119.816 | 134.464 | 92.086 | 124.821 | 53,0 | 43,2 | 5,26 | 4,53 |
| PRE 08:30–09:30 | 49.489 | 55.769 | 46.470 | 66.755 | 44,0 | 32,9 | 2,99 | 1,96 |
| OPEN 09:30–10:30 | 221.822 | 251.620 | 209.823 | 311.010 | 62,2 | 42,7 | 1,37 | 0,74 |
| MID 10:30–14:00 | 342.519 | 397.053 | 351.371 | 530.945 | 71,7 | 53,8 | 1,81 | 1,00 |
| AFT 14–15 | 82.436 | 95.101 | 96.633 | 145.709 | 40,2 | 31,7 | 2,09 | 1,07 |
| CLOSE 15–16 | 93.125 | 107.566 | 145.953 | 251.531 | 40,2 | 33,2 | 2,04 | 0,82 |
| POST 16–17 | 17.195 | 20.335 | 31.570 | 75.226 | 25,1 | 18,0 | 3,73 | 0,65 |

**Erläuterungen zur Tabelle:**
- RV = Wurzel der Summe quadrierter 1-min-Log-Renditen im Fenster.
- „bp je 1.000 Kontr.“ = Σ|r₁ₘ| / Volumen × 1.000, als Maß für die Preisbewegung je gehandeltem Volumen.

**Größen:**
- „Trade“ ist hier eine Datenzeile von ATAS CumulativeTrades, praktisch ein **Teil-Fill** und nicht die Aggressor-Order. Rund 40 % der Zeilen sind identische Nachbarzeilen.
- Daraus folgt:
  - MNQ: 91–94 % der Zeilen sind 1 Kontrakt; Zeilen ≥ 20 Kontrakte machen 0,5–1,4 % des Volumens aus.
  - ES: 66–87 % 1-Kontrakt-Zeilen, 2,7–11 % des Volumens in Zeilen ≥ 20.
- Für Aussagen über die Ordergröße müssen gleichzeitige, gleichseitige Zeilen zusammengefasst werden (wie `study14.bubbles`).

**Ungleichgewicht:** |Delta|/Volumen je Minute liegt bei MNQ bei 0,09–0,19 und bei ES bei 0,08–0,25, am höchsten in ASIA.

**Käuferanteil:** in allen Fenstern 0,49–0,50.

## Folgerungen für NEXUS

1. **ES ist kein Zeitgeber für MNQ.**
   - Eine ES-Bestätigung kann Kontext liefern: Tagesstruktur, relative Stärke über Stunden.
   - Sie liefert aber keinen Vorlauf ab 15 s.
   - Setups vom Typ „ES zeigt, MNQ folgt“ (S21, S30–S34) haben in diesen Daten keine Lead-Lag-Grundlage.
2. **Orderflow nur als Zeitpunkt-/Vetoebene (Ebene 4/5)**, nie als alleinige Richtung. Das erhärtet Korrektur-Punkt 3 empirisch.
3. **Bewegungsgröße statt Richtung.**
   - Die Volatilität ist nach Fenster stark und stabil strukturiert: OPEN/MID vs. AFT/POST etwa 1,5–3×.
   - Das bestätigt die Idee, **Tage und Phasen nach erwarteter Bewegungsgröße auszuwählen** (Idee O/L). Ob das wirtschaftlich nutzt, prüft erst eine vorregistrierte Studie.
4. Die 64 Asymmetrietests sind registriert. Es wurde kein Horizont ausgewählt und keine Strategie abgeleitet.
