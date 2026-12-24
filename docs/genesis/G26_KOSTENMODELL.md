# G26 – Kostenmodell gegen echte Marktdaten gemessen

**Messung, kein Strategietest.** Keine Strategie wurde neu bewertet. Register-Ergebnisse bleiben unverändert.

## Ergebnis in einem Satz

Das heutige Modell (S1: erster Trade nach Entscheidung + Latenz, plus 1 Tick je Seite) ist **≈ 0,4–0,5 Ticks je Seite zu
pessimistisch**. Der realistische Round-Trip-Kostensatz ist demnach:

- **RTH ≈ 2,5–2,7 Ticks** (1,27–1,37 USD je MNQ) statt 3,56 Ticks (1,78 USD);
- **Nacht ≈ 2,8 Ticks**.

Das aggressorbewusste Modell B ist als Ersatz **verworfen**. Es ist um ≈ 0,26 Ticks je Seite zu optimistisch.

## Daten

**Live (Wahrheitsquelle):**
- Quelle: ATAS-Live-Bridge, Schema `atas-live-1`, MNQH7.
- 7 geschlossene Mitschnitte, 21.–23.12.2026, Live-Datenfeed (kein Replay).
- Umfang: ≈ 3,02 Mio. Trades mit Aggressor und 0,54 Mio. BBO-Ereignisse.
- Zugriff: nur lesen, jede Datei zeilenweise gestreamt, Resource Guard, Registerzweck `qa` (FWD-Block).

**Nicht verwendbar:** die 130 „sauberen“ ATAS-Collector-Aufnahmen auf F:. Sie stammen aus dem Replay-Typ
CandlesAndGeneratedBestPrices, ihr Bid/Ask ist **aus 1m-Kerzen erzeugt**.

**Historisch:**
- 42 DEV-Tage (erster Handelstag je Monat, 2021-01 … 2024-06), nur RTH.
- Tick-Tagesdateien, je Datei über den Guard gelesen.
- Zweck `descriptive` (im DEV-Block erlaubt).

## Modelle

Entscheidung zur Zeit T, Ausführung bei E = T + Latenz (100 und 250 ms).

| Modell | Fill |
|---|---|
| A (fastexec heute) | erster Trade mit t ≥ E, + 1 Tick gegen uns |
| B (aggressorbewusst) | Kauf = nächster Käufer-initiierter Trade nach E, Verkauf = nächster Verkäufer-initiierter; 0 Zuschlag |
| C (BBO) | Ask/Bid laut BBO-Strom bei E |

## Befund 1: Der BBO-Strom der Bridge ist als Einzelfill-Wahrheit ungeeignet

Prüfung: erster Trade je Burst (gleicher Zeitstempel, gleicher Aggressor) gegen die letzte Quote **vor** dem Trade.

**Ergebnisse:**
- Nur 21–48 % der Trades liegen am Touch (je Datei).
- Der Rest liegt etwa symmetrisch jenseits oder innerhalb der Quote.
- Eine Zeitverschiebung von −200 … +200 ms hebt den Anteil nicht über 40 %.
- DOM-Best-Level und BBO sind identisch, also dieselbe Quelle.
- Es gibt weniger BBO-Ereignisse als Trades (Verhältnis 0,11–0,6).
- Quote-Spread im Mittel: RTH 1,62, Nacht 2,31 Ticks.
- Effektiver Spread aus den Trades allein: RTH 0,97, Nacht 1,24 Ticks.

**Schluss:** Der Strom ist ausgedünnt bzw. verzögert und zeigt den Spread ≈ 0,7–1,1 Ticks zu breit. C wird daher nur noch über
seinen Mittelwert genutzt. Der Mid ist verrauscht, bei zufälligen Zeitpunkten aber im Mittel unverzerrt.

## Befund 2: handelsbasierte Wahrheit, mit zwei unabhängigen Methoden

Grundlage ist der effektive Spread s nach Roll (1984), gegengeprüft mit dem Bounce (Kursdifferenz Käufer minus Verkäufer bei
Seitenwechsel ≤ 50 ms).

- **Aggressor-Methode.** Ist der erste Trade nach E auf unserer Seite (Anteil q), ist er der Touch, den wir zahlen. Dann ist
  A um +1 Tick zu teuer, sonst um 1 − s. Daraus folgt: Bias_A = 1 − (1 − q)·s.
- **Mid-Methode.** Bias_A = mittlere Kosten von A gegen den BBO-Mid minus s/2.

Werte bei Latenz 100 ms (250 ms weicht um ≤ 0,02 ab). Bias in Ticks je Seite, positiv = Modell zu teuer.

| | RTH | Nacht |
|---|---|---|
| Effektiver Spread Roll / Bounce | 0,97 / 0,93 | 1,24 / 1,28 |
| q zufällige Zeiten / Fortsetzung / Umkehr | 0,50 / 0,52 / 0,48 | 0,50 / 0,56 / 0,44 |
| **Bias A, Aggressor-Methode** (zufällig / Fortsetzung / Umkehr) | **+0,51** / +0,53 / +0,49 | **+0,38** / +0,45 / +0,31 |
| **Bias A, Mid-Methode** | **+0,49** | **+0,39** |
| Bias B, Mid-Methode | −0,27 | −0,26 |
| Bias C (BBO-Quote), Mid-Methode | +0,32 | +0,54 |
| **C_RT realistisch** (2·s/2 + Gebühren 2 × 0,39 USD) | **2,53 Ticks = 1,27 USD** | **2,80 Ticks = 1,40 USD** |
| zum Vergleich: C_RT aus A gemessen / Annahme S1 | 3,55 / 3,56 | |

Stichprobe:
- 83.932 zufällige Zeitpunkte RTH, 55.665 Nacht;
- 731 bzw. 443 schnelle Bewegungen (|Δ30 s| ≥ 12 Ticks, X03-ähnlich), je einmal als Fortsetzung und als Umkehr gewertet;
- Round-Trip-Prüfung mit 120 s Haltedauer.

**Historische Stabilität** (DEV, RTH, Aggressor-Methode mit Roll-Spread je Tag):

| Jahr | Tage | Roll-Spread | Bias A zufällig | Fortsetzung | Umkehr |
|---|---|---|---|---|---|
| 2021 | 12 | 0,92 | +0,54 | +0,56 | +0,52 |
| 2022 | 12 | 1,17 | +0,41 | +0,43 | +0,40 |
| 2023 | 12 | 1,24 (ein Ausreißertag 2,86) | +0,38 | +0,41 | +0,36 |
| 2024 H1 | 6 | 1,16 | +0,42 | +0,47 | +0,37 |

Der Bounce liegt historisch niedriger (0,69–0,95). Mit dem Bounce als Spread wäre die Überschätzung noch größer (≈ +0,55–0,65).
Der Roll-Wert ist also die vorsichtigere Wahl.

## Befund 3: B ist kein gültiger Proxy, aber der handelsbasierte Schätzer braucht keinen BBO

- B ist im Mittel ≈ 0,26 Ticks je Seite zu günstig. Ursache ist ein Auswahleffekt: Wer auf den nächsten gleichseitigen Aggressor
  wartet, bekommt ihn bevorzugt nach einer Gegenbewegung.
- Laut Auftrag wird deshalb **kein** neues Ausführungsmodul B angelegt.
- Stattdessen funktioniert der handelsbasierte Schätzer (Roll + q) auf historischen Trades mit Aggressor **ohne** Bid/Ask.
  Er ist live und historisch konsistent.

## Empfehlung für künftige Studien (vorab zu registrieren, gilt nicht rückwirkend)

Eingefrorene Dateien (fastexec, batch1m, Studien-Locks) bleiben unverändert. Vorschlag für das nächste Protokoll:

1. **Primär „G26-konservativ“:** S1-Netto + 0,4 Ticks je Seite Gutschrift (RTH und Nacht).
   - Das entspricht C_RT = 2,76 Ticks (1,38 USD).
   - 0,4 ist der kleinste Jahreswert der historischen Messung (abgerundet) und liegt unter dem Live-Wert.
2. **Stress:** S1 wie bisher (3,56 Ticks).
3. **Beschreibend:** S2.
4. **Umsetzung:** Nachrechnung je Trade über `g26_sensitivity.adjust` (Gutschrift je Seite nach Sitzung der Seite).
   - Keine Änderung der Fill-Logik nötig.
   - Die Entscheidung liegt beim Nutzer bzw. Koordinator.

## Post-hoc-Sensitivität (beschreibend, KEIN PASS, keine Neubewertung)

DEV-Netto in USD, 1 MNQ. Gutschrift je Seite in Ticks:

| Szenario | RTH | Nacht | Hinweis |
|---|---|---|---|
| H | 0,442 | 0,384 | Nacht aus Live |
| T | 0,513 | 0,384 | live |
| C | 0,170 | −0,145 | BBO, nicht validiert |
| B | 0,765 | 0,651 | verworfen |
| S0 | 1,0 | 1,0 | ohne Slippage |

| Studie/Variante | Trades | S1 Netto (PF) | **H** Netto (PF) | T | C | B | S0 |
|---|---|---|---|---|---|---|---|
| S12 X03 | 2.187 | +498 (1,015) | **+1.464 (1,045)** | +1.620 | +869 | +2.170 | +2.685 |
| S7 K02 | 552 | +6.510 (1,180) | **+6.754 (1,187)** | +6.793 | +6.604 | +6.932 | +7.062 |
| S6 H02 | 157 | +1.817 (1,606) | **+1.886 (1,634)** | +1.898 | +1.844 | +1.937 | +1.974 |
| S11 C01 | 831 | +10.910 (1,094) | **+11.231 (1,097)** | +11.232 | +10.796 | +11.453 | +11.741 |
| S11 C02 | 739 | +13.618 (1,396) | **+13.937 (1,407)** | +13.980 | +13.701 | +14.168 | +14.357 |

**Lesart:**
- Für die langsamen Studien (K02, H02, C01, C02) ändert das Kostenmodell praktisch nichts (+2–4 %). Sie sind an Signifikanz und
  Stabilität gescheitert, nicht an den Kosten.
- Nur für Scalping zählt der Unterschied. Bei X03 steigt das Netto je Trade von 0,23 auf ≈ 0,67 USD (≈ 1,3 Ticks). Das bleibt
  dünn, und die Holm-Korrektur wäre unverändert nicht erfüllt.
- Die Ergebnisse aus Studie 12 werden **nicht** umgedeutet.

## Ehrliche Grenzen

- **Kleine Live-Stichprobe:** 3 Tage, eine Woche vor Weihnachten (geringere Liquidität möglich), ein Kontrakt (MNQH7).
  Kein Monats- und kein Regimevergleich live.
- **Truth-Quelle eingeschränkt:** Der BBO-Strom der Bridge ist ausgedünnt bzw. verzögert. Die Wahrheit ist daher handelsbasiert
  (Roll-Schätzer, Annahmen: Mid-Martingal, unabhängige Aggressorseiten). Roll ist an einzelnen Tagen instabil (2023: 2,86).
- **Historische Zeitstempel** sind teilweise gröber (≈ 50 % doppelte Zeitstempel). Das betrifft Burst-Erkennung und Bounce.
- **Gültig nur für 1-Lot-Marktorders.** Keine Größe über Top-of-Book (median 4 Kontrakte). Keine Queue- und keine
  Limit-Modellierung, Limit-Fills sind ungeprüft.
- **Stop-Ausstiege** füllt fastexec ohne Latenz bei min(Trigger-Trade, Stop) − 1 Tick. Hier nur indirekt über die
  Fortsetzungsereignisse geprüft (q 0,52–0,56). In Kaskaden kann echter Stop-Schlupf größer sein.
- **Zeit- und Ortsabstand:** Die Latenz 100/250 ms ist modelliert, nicht gemessen. Die Live-Daten stammen vom Rechner des
  Nutzers, nicht von einem Colocation-Standort.
- **1m-Balken-Studien:** Die Übertragung auf Balken-Studien (Eröffnung des nächsten Balkens) nimmt an, dass der Eröffnungs-Trade
  ebenfalls etwa hälftig Käufer/Verkäufer ist.

## Dateien

- `research/genesis-engine/g26_costs.py`:
  - `measure`: Live-Messung → `A:/FOB-Data/_state/research/g26/g26_report.json`;
  - `hist`: DEV-Stabilität → `g26_hist.json`.
- `research/genesis-engine/g26_sensitivity.py`: Post-hoc-Tabelle → `g26_sensitivity.json`.
- `research/genesis-engine/test_g26_costs.py`: 14 Tests, synthetisch; 5 von 5 Mutanten erkannt.
- Keine eingefrorene Datei, kein Lock und kein `research_split.json` verändert. Kein Log-Eintrag, weil keine Hypothese getestet
  wurde.
