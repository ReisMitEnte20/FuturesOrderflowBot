# ALPHA3 – Neue Mechanismen und Machine Learning (ALPHA3-MECH-01, ALPHA3-ML-01)

Stand 13.12.2026.
- Taxonomie aller bisherigen Ideen: `ALPHA3_TAXONOMY.md`.
- Literatur (78 Quellen, 20 Richtungen): `ALPHA3_LITERATURE.md` und `research/alpha/papers/alpha3_mechanism_matrix.csv`.
  68 Quellen wurden nur im Abstract gelesen, 10 nur über Metadaten, kein Volltext. Alle DOIs sind über Crossref aufgelöst.

## 1. Kurzantwort

- **Neue Mechanismen: 5 vorab registriert, 5 verworfen.** Keiner ist nach Holm signifikant, keiner ist netto positiv.
- **Machine Learning: kein Mehrwert.** Alle vier Modelle sagen außerhalb der Stichprobe schlechter vorher als die reine Basisrate.
  Jeder Filter senkt das Netto. Die Datenmenge reicht für ein belastbares Modell nicht.

## 2. Vorab-Registrierung

Protokoll und Abbruchkriterien stehen in `ALPHA3_LITERATURE.md`, Abschnitt „Top-5“.
- Die Datei war vor dem ersten Lauf eingefroren: SHA256 `fbc27f6e09f53141221714b06a755b404917e3989e3f24995a877ea9293b2a2f`, 13.12.2026 14:55 UTC.
- Danach wurde nichts verändert: keine Nachbarschwellen, keine weiteren Horizonte, keine Session-Auswahl.

Daten: 437 saubere Sessions (London und New York, 231 Tage, 02.01.–24.11.2026), 1m-OHLCV und Footprint. Die ersten 20 Sessions jeder Art dienen
nur als Vorlauf. Kosten 1,0 Punkt Round Trip, Stress 1,5. Day-Block-Bootstrap mit B = 10 000 und Seed 13122026. Holm über die 5 Primärtests.
Werkzeug: `research/alpha/mech/alpha3_mech.py` → `F:\FOB-Alpha\runs\ALPHA3-MECH-01\mech.json` (Laufzeit 5 s).

| | Mechanismus | Primärgröße (Richtung) | Schätzung | t | p | p Holm | dev / test | Netto je Trade (1,0 Pkt) | Urteil |
|---|---|---|---|---|---|---|---|---|---|
| K1 | volumen-konditionierte Autokorrelation (Campbell/Grossman/Wang 1993) | c < 0 | −0,039 | −0,77 | 0,24 | 0,97 | −0,030 / −0,080 | −2,39 Pkt (800 Fades) | **verworfen** (t, Netto) |
| K2 | seitengetrenntes Kyle-λ (Saar 2001) | S > 0 | −1,77 Pkt | −0,83 | 1,00 | 1,00 | +0,02 / −5,70 | −1,90 Pkt (2122) | **verworfen** (Vorzeichen, t, β1 n.s., Netto) |
| K3 | Effizienz-Regime als Vorzeichenschalter (Lo/MacKinlay 1988) | Δβ > 0 | −0,079 | −1,35 | 1,00 | 1,00 | −0,116 / +0,005 | −0,42 Pkt (2138) | **verworfen** (Vorzeichen, t, Netto) |
| K4 | unfertige Auktion am Session-Extrem (AMT) | Revisit-Differenz ≥ 10 pp | +7,0 pp | 1,85 | 0,031 | 0,154 | +3,5 / +15,4 pp | nicht gerechnet (Primärtest verfehlt) | **verworfen** (< 10 pp, Holm) |
| K5 | signierte Semivarianz (Patton/Sheppard 2015) | γ < 0 | −0,0002 | −0,54 | 0,31 | 0,97 | −0,0001 / −0,0003 | −2,30 Pkt (937) | **verworfen** (t, Netto) |

Ergänzend:
- K1: Der Fade bei niedrigem Volumen und der unbedingte Fade sind ebenfalls negativ.
- K4: 263 unfertige gegen 276 fertige Extreme; Revisit-Quote 55 % gegen 47 %.
- K5: Korrelation SJ zu ret30 0,76. SJ ist also fast eine Umbenennung der 30-Minuten-Rendite.

**Unabhängigkeit von alten Ideen:**
- K1, K2, K4 und K5 sind nach der Sperrliste der Taxonomie neu (andere Messgröße, nie gerechnet).
- K3 ist teilweise durch den bekannten London-5-Minuten-Befund angeregt.
- Keiner wiederholt V1, B/R0, OIP oder die Fehlausbruch-Familie.

## 3. Machine Learning (Phase 6)

**Datenprüfung zuerst:**
- P0 hat 172 Trades an 99 Handelstagen, P1 nur 86 an 62 Tagen. Unabhängige Einheiten sind Handelstage, nicht Trades.
- Mit Merkmalen aus den Kerzen *vor* der Einstiegskerze bleiben 130 Trades an 80 Tagen. 42 fallen weg: Einstieg in den ersten 31 Sessionminuten
  (zu kurzer Rückblick) oder keine Footprint-Datei.
- Die kleinere Klasse (Gewinner) hat 57 Fälle bei 10 Merkmalen, also 5,7 je Merkmal. Üblich sind mindestens 10–20.
- Testbar sind 93 Trades ab April. Bei AUC 0,5 hat die AUC dann einen Standardfehler von etwa 0,06. Ein echter Vorteil von AUC 0,55 wäre nicht
  von Zufall zu unterscheiden.

Trotzdem einmal sauber gerechnet (`research/alpha/ml/alpha3_ml.py` → `F:\FOB-Alpha\runs\ALPHA3-ML-01\ml.json`):
- Meta-Labeling der P0-Trades (1 Tick), Ziel „Trade netto > 0“.
- Merkmale: Richtung, Session, Signaltyp, Stopabstand, Sessionminute, n-ter Trade des Tages, Vorzeichen des bereits abgeschlossenen
  Tagesergebnisses, 30-Minuten-Rendite in Signalrichtung, ATR14, Delta der letzten 30 Minuten in Signalrichtung.
- Leakage-Kontrollen: Äußere Tests sind Kalendermonate April bis November. Purging nach Ausstiegszeit mit 1 Tag Embargo. Skalierung nur auf dem
  Trainingsteil. Hyperparameter nur auf den letzten 30 % des Trainingsteils. Feste Regel „nehmen, wenn p ≥ 0,5“.

| Modell | AUC (Test) | Log-Loss / Basisrate | Trades genommen | Netto gefiltert / ungefiltert (1 MNQ) | Differenz, 95 %-KI |
|---|---|---|---|---|---|
| Logistische Regression L2 | 0,44 | 0,697 / 0,683 | 2 von 93 | 534 / 1669 USD | −1135 (−3169 … +830) |
| Elastic Net | 0,45 | 0,690 / 0,683 | 2 | 361 / 1669 | −1308 (−3254 … +537) |
| Gradient Boosting | 0,47 | 0,819 / 0,683 | 28 | −79 / 1669 | −1748 (−3494 … −80) |
| Random Forest | 0,46 | 0,698 / 0,683 | 11 | 171 / 1669 | −1498 (−3419 … +298) |

Kein Modell schlägt den Vergleich ohne ML. Deep Learning wurde wie vorgegeben nicht versucht.

**Datenbedarf für einen ernsthaften ML-Test:** mindestens 100–200 Fälle der kleineren Klasse, also etwa 250–450 Trades. Bei der heutigen
Frequenz von etwa 15 Trades pro Monat sind das 1,5–2,5 Jahre neue Daten, oder echte Tickdaten für mehr Instrumente bzw. Sessions.
Die Infrastruktur (Merkmale, chronologische Folds, Purging/Embargo, Bootstrap) ist vorhanden und kann mit den Vorwärtsdaten wiederholt werden.

## 4. Fehlende Daten (aus der Literaturprüfung)

| Daten | wofür | Status |
|---|---|---|
| L1-Orderbuch / Quotes | Cont-OFI, Hasbrouck-VAR, Spread-Muster | nicht vorhanden |
| Markttiefe (DOM) | Liquidity Vacuum, Tiefenspitzen als S/R | nicht vorhanden |
| echte Ticks mit Reihenfolge | Ordervorzeichen-Propagator (Lillo/Farmer), 4RxV-Exhaustion, Volume-/Tick-/Imbalance-Bars | nur Recorder ab Dezember 2026, siehe `ALPHA3_DATA_INVENTORY.md` |
| RTH bis 16:00 ET | letzte Halbstunde (Gao/Baltussen) | Datenfenster endet 12:00 ET |
| Globex-Nacht, Vortagsschluss | Overnight-Drift, Overnight-Inventar | nicht vorhanden |
| VXN | Volatilitätsband (Seeck) | nicht vorhanden |
