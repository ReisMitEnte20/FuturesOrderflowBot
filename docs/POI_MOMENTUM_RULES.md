# Momentum am Preislevel (POI) — Regeln, vor dem ersten Lauf festgelegt

Festgelegt am 2026-12-04, **vor** dem ersten Lauf dieser Familie. Eigenständige Strategiefamilie; die Läufe Fehlausbruch, OR15 und
Absorption bleiben unverändert als Vergleich. Nur Simulation, keine Orders, keine Broker-Anbindung. Nachträglich wird an diesen Regeln
nichts verschoben; Ergebnisse werden unten erst **nach** dem Lauf angehängt.

Stichprobe: die 448 Session-Tage (`artifacts/strategy-research/candles/days.json`, London 08:00–11:00 Europe/London, New York
09:30–12:00 America/New_York, 02.01.–24.11.2026). Das ist **bekannte Forschungshistorie** – kein frischer Holdout. Echte Ticks:
nur London 03.12. (Mitschnitt 20261202-225508, einzige „geeignete“ Tick-Session laut Tick-Inventar).

## 1. Katalog der Preislevel (POIs) – nur Werte, die zum Handelszeitpunkt bekannt sind

Jedes Level trägt Typ, Preis bzw. Zonengrenzen, Profilzeitraum, Herkunft und „bekannt ab“. Ein Level darf erst ab der 1m-Kerze verwendet
werden, die **nach** „bekannt ab“ beginnt.

| Typ (Schlüssel) | Definition | Profil / Zeitraum | bekannt ab |
|---|---|---|---|
| Vortageshoch/-tief (`vortag-hoch`, `vortag-tief`) | Hoch/Tief des vollständigen Globex-Handelstags (18:00–17:00 ET) | ganzer Börsentag | Tagesschluss |
| Vortagsprofil VAH/POC/VAL (`vortag-vah` …) | Value Area 70 % des vollständigen Vortags | ganzer Börsentag | Tagesschluss |
| vorheriges London-Hoch/-Tief (`london-hoch`, `london-tief`) | Hoch/Tief der letzten London-Session 08:00–11:00 UK | London-Session | deren Ende |
| vorheriges NY-Hoch/-Tief (`ny-hoch`, `ny-tief`) | Hoch/Tief der letzten New-York-Session 09:30–12:00 ET | NY-Session | deren Ende |
| London-Profil VAH/POC/VAL (`london-vah`, `london-poc`, `london-val`) | Volumenprofil der letzten London-Session | London-Session | deren Ende |
| NY-Profil VAH/POC/VAL (`ny-vah`, `ny-poc`, `ny-val`) | Volumenprofil der letzten NY-Session | NY-Session | deren Ende |
| LVN London / NY (`london-lvn`, `ny-lvn`) | siehe LVN-Regel | letzte London- bzw. NY-Session | deren Ende |
| HVN (`hvn`) | vorhandener Nachbau `HvnProfileModel` (ATAS-HVN: m30-Profile, Peak ≥ 70 % Max, Ausdehnung ≥ 80 % Peak, ≥ 5 Zeilen, Lücke ≤ 3) | abgeschlossenes 30-min-Profil der laufenden Session | Abschluss des Profils (Schluss der ersten 1m-Kerze der nächsten Periode); nur solange der Nachbau die Zone nicht als berührt entfernt hat |
| Session-VWAP (`vwap`) | Σ(Preis·Volumen)/Σ Volumen ab Sessionbeginn aus dem Original-1m-Footprint | laufende Session | dynamisch: Wert bis zum Schluss der Vorkerze |

**„Letzte Session“:** die London- bzw. NY-Session des **vorigen Wochentags** (für New York ist das „letzte London“ die London-Session
desselben Tages, die vor 09:30 ET endet). Fehlt diese Session im Bestand, ist der Typ an diesem Tag **nicht verfügbar** – es wird keine
ältere Session eingesetzt.

**Keine Session als Tag:** Unsere Fenster decken nur London 08–11 UK und NY 09:30–12 ET ab, nie den ganzen Globex-Tag. Ein Session-Hoch
wird deshalb nie als Vortageshoch geführt, ein Session-Profil nie als Vortagsprofil. Vortageshoch/-tief und Vortagsprofil haben im Bestand
**keine** Quelle (keine Vollständigkeit über 18:00–17:00 ET) → Typ **gesperrt**, Abdeckung 0. Fehlende Vorgeschichte sperrt nur den
betroffenen Typ; alle übrigen Typen werden gerechnet, die Abdeckung je Typ wird ausgewiesen.

**Profil-Raster:** VAH/POC/VAL aus Rohpreisen (Raster 0,25) mit `SessionContext.Profile` (POC = größtes Volumen, bei Gleichstand die
niedrigere Stufe; Value Area ab POC jeweils die größere Nachbarstufe, bis ≥ 70 %). HVN und LVN auf Raster **1,0 Punkte** (1m-Chart Scale 4,
wie der HVN-Nachbau im Lauf `ofv-20261204-174125`).

**LVN-Regel** (eigene Definition, keine „Restfläche außerhalb HVN“): im abgeschlossenen Session-Profil (Raster 1,0) mit Spitzenvolumen P:
eine LVN ist ein zusammenhängender Lauf von Zeilen mit Volumen ≤ 25 % von P, mindestens **2 Zeilen** lang, mit einer Zeile ≥ 50 % von P
**oberhalb und unterhalb** des Laufs (Tal zwischen zwei Volumengebieten). Ränder des Profils (dünne Enden) sind damit nie LVN.

**Linie oder Zone:** Linien (Hoch/Tief, VAH/POC/VAL, VWAP) bekommen eine Berührungstoleranz von **1 Tick**: Unterkante = Preis − 0,25,
Oberkante = Preis + 0,25. Zonen (HVN, LVN): Unterkante = Preis der untersten Zeile, Oberkante = Preis der obersten Zeile + 0,75
(oberes Ende der Zeile). Alle Regeln unten verwenden nur Unterkante U⁻ und Oberkante U⁺. Kein nachträgliches Verschieben.

**Überlappende POIs:** Alle Treffer werden gespeichert. Lösen mehrere POIs in derselben Richtung an derselben 1m-Kerze aus, ist das
**eine Reaktion und höchstens ein Trade** (Stop = der weiteste der Treffer). Sind darunter Setup A und Setup B, oder lösen Long und Short an
derselben Kerze aus, gibt es keinen Trade („widersprüchlich“).

## 2. Reaktionen am Level (1m-Chart, Entscheidung nur am 1m-Schluss; 5m für den Kontext)

Bezeichnungen für Long; Short spiegelbildlich (über ↔ unter, Hoch ↔ Tief, U⁺ ↔ U⁻).

### Setup A – Rücksetzer mit dem Trend
| Begriff | Festlegung |
|---|---|
| Annäherung | Die drei 1m-Schlusskurse vor der Berührungskerze liegen über U⁺, in den 30 1m-Kerzen davor (soweit in der Session vorhanden, mindestens 3) schloss keine unter U⁻, und die letzte abgeschlossene 5m-Kerze schloss über U⁺ |
| Berührung | 1m-Kerze mit Tief ≤ U⁺ |
| Rückeroberung | Die Berührungskerze oder eine der zwei folgenden 1m-Kerzen schließt über U⁺ (erste solche = Rückeroberungskerze) |
| Bestätigung/Trigger | Erste 1m-Kerze innerhalb von 5 Kerzen nach der Rückeroberungskerze, die über deren Hoch schließt |
| Ablauf | Keine Rückeroberung bis Berührung + 2 · kein Trigger bis Rückeroberung + 5 · ein 1m-Schluss unter U⁻ vor dem Trigger (Zone verloren) · Close-Out |
| Ungültigkeitspunkt | tiefstes Tief von der Berührung bis zum Trigger − 1 Tick |

### Setup B – Durchbruch und Fortsetzung
| Begriff | Festlegung |
|---|---|
| Annäherung | Die drei 1m-Schlusskurse vor der Ausbruchskerze liegen nicht über U⁺, in den 15 1m-Kerzen davor schloss mindestens eine unter U⁻, und die letzte abgeschlossene 5m-Kerze schloss nicht über U⁺ |
| Durchbruch | 1m-Kerze schließt über U⁺ (Ausbruchskerze) |
| Rücktest (Berührung) | Erste 1m-Kerze innerhalb von 10 Kerzen nach dem Durchbruch mit Tief ≤ U⁺ |
| Erfolgreicher Rücktest | Ab dem Durchbruch bis zum Trigger schließt keine 1m-Kerze unter U⁻ |
| Trigger | Erste 1m-Kerze innerhalb von 5 Kerzen nach der ersten Rücktestkerze, die über dem Hoch der letzten Rücktestkerze (letzte Kerze mit Tief ≤ U⁺) schließt |
| Ablauf | Kein Rücktest bis Durchbruch + 10 · kein Trigger bis erster Rücktest + 5 · 1m-Schluss unter U⁻ · Close-Out |
| Ungültigkeitspunkt | tiefstes Tief ab der ersten Rücktestkerze bis zum Trigger − 1 Tick |

**A und B schließen sich aus:** A verlangt 30 Kerzen ohne Schluss unter U⁻ vor der Berührung; jeder B-Rücktest liegt höchstens 25 Kerzen
nach einem Schluss unter U⁻. Dieselbe Reaktion kann also nicht beides sein (zusätzlich im Lauf geprüft). Nach Abschluss (Trigger, Ablauf)
kann dasselbe Level später erneut eine Reaktion bilden, wenn die Annäherung wieder erfüllt ist.

## 3. Einstieg, Momentum und Merkmale

Signal am Schluss der Triggerkerze, Einstieg Market zum OPEN der nächsten 1m-Kerze ± 1 Tick Slippage (adverse). Keine Einstiege ab
Sessionende − 5 min. Liegt der Stop nach einem Gap nicht auf der Verlustseite des Fills: kein Trade.

Gemessen an der Triggerkerze (alles bekannt am 1m-Schluss), in der Entscheidungsspur immer gezeigt:
- **Richtungskerze:** Schluss > Eröffnung und Schluss im oberen 40 % der Kerzenspanne (Long).
- **Delta:** Schlussdelta der Triggerkerze aus dem Original-1m-Footprint > 0 (Long).
- **Volumen:** Volumen der Triggerkerze ≥ Mittel der 10 abgeschlossenen 1m-Kerzen davor (nur mit 10 Vorgängern in der Session).
- **VWAP-Lage:** Schluss der Triggerkerze über dem Session-VWAP inkl. dieser Kerze (Long).
- **Supertrend:** nicht verfügbar – der Nachbau des ATAS-Supertrends (14 / 1,7) fehlt (ATR-Variante ungeprüft). Wird als „nicht
  verfügbar“ gezeigt und in keiner Variante verwendet.
- **Heavy Absorption:** vorhandener Nachbau `HeavyAbsorptionRule` (privates Modul; 100 Kerzen, Faktor 2,0, nur Docht); Merkmal = Marker im unteren Docht
  (Long) einer Kerze von der Berührung bis zum Trigger, Preis innerhalb U⁻ − 1 … U⁺ + 1 Punkt. Nur gespeichert, nie Pflicht.

**Momentum** = Richtungskerze **und** Delta in Handelsrichtung.

Vorab festgelegte Einstiegsvarianten (keine weiteren):
| Variante | Bedingung zusätzlich zur Preisreaktion |
|---|---|
| `preis` | keine (POI + Preisreaktion) |
| `momentum` | Momentum |
| `momentum-vol` | Momentum und Volumen |
| `vwap` | VWAP-Lage |
| `momentum-vwap` | Momentum und VWAP-Lage |

Fehlt ein benötigter Wert (z. B. Footprint einer Minute), nimmt die Variante den Trade nicht („Daten fehlen“). Alle Varianten bewerten
dieselben Reaktionen auf denselben Tagen.

## 4. Ausstieg – getrennt vom Einstieg, zunächst fest 1 MNQ

**Referenz (fix 2R):** Initialstop am Ungültigkeitspunkt, Ziel 2R ab Fill (Limit). Fills wie `OhlcBacktestEngine`: Stop Market an Stop
∓ 1 Tick bzw. bei Gap am OPEN ∓ 1 Tick; Ziel genau am Ziel bzw. bei günstigem Gap am OPEN; berührt eine Kerze beide: Stop zuerst.
Close-Out: offene Position am Schluss der Kerze, die zum Close-Out (Sessionende − 5 min) endet, Close ∓ 1 Tick.

**Trailing:** gleicher Einstieg, gleicher Initialstop, **kein 2R-Ziel** (entfällt in diesem Test). Aktiv ab dem Schluss der ersten 1m-Kerze,
deren Hoch ≥ Fill + 1R erreicht (Long). Ein **höheres Tief ist bestätigt**, wenn eine 1m-Kerze j (Beginn ≥ Einstiegskerze) ein Tief hat,
das niedriger ist als die Tiefs der zwei Kerzen davor und nicht höher als die Tiefs der zwei Kerzen danach – bestätigt am Schluss von
j + 2. Neuer Stop = dieses Tief − 1 Tick, nur wenn er höher liegt als der aktuelle Stop (ein Stop wird nur enger). Ein am Kerzenschluss
berechneter Stop gilt ab der **nächsten** Kerze, nie rückwirkend. Ausstieg über den Stop (gleiche Fillregeln) oder zum Close-Out.

**Zwei Vergleiche:** (a) **paarweise** – jede bestätigte Reaktion wird unabhängig einmal mit fix 2R und einmal mit Trailing gerechnet
(dieselben Einstiege, Exit-Wirkung); (b) **realistischer Gesamtlauf** – höchstens eine offene Position, eine Reaktion während offener
Position wird nicht gehandelt („Position offen“). Ausgewiesen: zurückgegebener offener Gewinn (MFE bis Ausstieg − Ergebnis), Gewinner
über 2R hinaus, ursprüngliche Gewinner (fix 2R > 0), die mit Trailing zu Verlusten werden.

**Positionsgröße (eigenes Szenario, erst danach):** Kontrakte = abrunden(Budget ÷ (Abstand Fill–Initialstop · 2 USD/Punkt +
Kostenpuffer)), Kostenpuffer je Kontrakt = 2 · Gebühr je Seite + 2 · Slippage · Tickwert (aus `config/fees`, `config/instruments`),
begrenzt auf max. Kontrakte. Passt kein MNQ ins Budget: kein Trade. Tagesverlustlimit über London und New York desselben Kalendertags
gemeinsam, kein Reset in der Pause; nach Erreichen keine neuen Einstiege an diesem Tag. Geplantes Risiko und tatsächlicher Verlust
(Gap/Slippage) getrennt. Im Profil gibt es kein Risikobudget des Nutzers → Hauptlauf mit 1 MNQ; Budget ist im Lauf einstellbar
(`POST …/poi-momentum/run?riskBudget=&maxContracts=&dailyLoss=`). Ein Lauf mit den **Beispielwerten** aus
`config/risk/funded-default.example.json` ist ausdrücklich nur ein Beispiel, keine Vorgabe.

## 5. Kennzahlen und Ablage

Je Session, Setup A/B, POI-Typ, Variante und Exit: auswertbare Sessions, berührte Level, bestätigte Setups, Trades, Netto nach Kosten,
Netto je Trade, Profit Factor, Max-Drawdown, Netto mit +1 Tick Slippage je Fill. Ein Trade zählt bei jedem POI-Typ, den er getroffen hat;
Gesamtsummen zählen ihn einmal. Ablage: `artifacts/strategy-research/poi-runs/poi-*.json`, Backtesting → Ergebnisse.

## 6. 4RxV auf echten Ticks (nur London 03.12.)

Dieselben Regeln auf 1m-Kerzen und 1m-Footprint, die aus den echten Trades gebaut werden (Session-POIs: vorherige London/NY-Session
02.12. aus `candles-fresh`; Profile 02.12. ohne Footprint → VAH/POC/VAL/LVN an diesem Tag nicht verfügbar). Für jede bestätigte Reaktion
zusätzlich ein **4RxV-Trigger**: erste geschlossene 4RxV-Kerze (Periode 4, London Scale 2) nach dem 1m-Signal und vor dem Schluss der
nächsten 1m-Kerze, die in Handelsrichtung schließt und ein Delta in Handelsrichtung hat; Fill = nächster Rohtrade ± 1 Tick. Ausstiege auf
der echten Trade-Reihenfolge (Stop: erster Trade auf/jenseits des Stops ∓ 1 Tick; Ziel: erster Trade auf/jenseits des Ziels, Fill am
Ziel). Keine Tick-Reihenfolge aus 1m-Footprints – für die 448 Sessions gibt es keinen 4RxV-Vergleich.

---

## 7. Ergebnis – NACH dem Lauf ergänzt (Lauf `poi-20261204-185534`, Regeln oben unverändert)

Daten: 448 Sessions (London 228, New York 220), 02.01.–24.11.2026 – **bekannte Forschungshistorie, kein Holdout**. Kosten aus
`config/`, 1 Tick Slippage je Market-Fill, 1 MNQ. 2 693 Reaktionen, 2 626 bestätigt, A und B zugleich: 0.
Gesperrt: alle `vortag-*` (kein vollständiger Globex-Tag aufgenommen). Supertrend: kein geprüfter Nachbau → nicht verfügbar.

**POI + Preisreaktion, paarweise, London + New York**

| Exit | Trades | Netto | je Trade | PF | Max. DD | +1 Tick |
|---|---|---|---|---|---|---|
| 2R | 2 626 | −5 727,28 | −2,18 | 0,94 | 11 807 | −8 133 |
| Trailing | 2 626 | −6 883,28 | −2,62 | 0,93 | 13 670 | – |

**POI-Typ (paarweise, Preisreaktion, 2R)** – positiv mit ≥ 30 Trades: `ny-poc` 146 / +4 117,12 (+28,20 je Trade, +1 Tick +3 971;
ohne Top-5-Tage +2 066; alle 11 Monate positiv; London 62 / +774, NY 84 / +3 343), `london-val` 166 / +2 277,52 (H1 negativ),
`hvn` 138 / +1 036 (ohne Top-5-Tage negativ), `london-poc` 195 / +835 (ohne Top-3-Tage negativ), `ny-hoch` 120 / +297.
VWAP 692 bestätigte Reaktionen, −3 325. Rund 370 Zellen mit n ≥ 30 wurden gleichzeitig betrachtet → Mehrfachvergleich.

**Momentum gegenüber derselben Preisreaktion (paarweise, 2R, Beide)**

| Variante | Trades | Netto | je Trade (Basis −2,18) |
|---|---|---|---|
| + Momentum (Kerze + Delta) | 2 151 | −5 657,28 | −2,63 |
| + Momentum + Volumen | 1 084 | +709,48 | +0,65 (PF 1,01, +1 Tick −356) |
| + VWAP-Lage | 1 915 | −2 069,20 | −1,08 |
| + Momentum + VWAP | 1 560 | −1 209,30 | −0,78 |

Momentum allein verbessert den Erwartungswert je Trade nicht. Nur mit Volumen-Bedingung knapp positiv – nicht robust gegen +1 Tick.

**Trailing gegen 2R (Preisreaktion, Beide)** – paarweise: Netto −5 727 → −6 883, DD 11 807 → 13 670; besser bei 521 Trades
(+38 838), schlechter bei 552 (−39 994); 247 Trades über 2R hinaus (+20 655 mehr als 2R), 102 Gewinner → Verlust (−10 258);
zurückgegebener offener Gewinn 182 692 → 222 383. London allein: Trailing besser (−2 837 → −1 086, DD 4 279 → 3 083);
New York schlechter (−2 890 → −5 797). Realistisch (max. 1 Position): −2 704 → −2 898, DD 7 450 → 6 046.
Beispiele: geholfen Reaktion 1428 (NY 25.06., Short A am VWAP: 2R +249,22, Trailing +1 130,22); geschadet 1304
(NY 11.06., Short B an ny-lvn: 2R +437,22, Trailing −66,28).

**Positionsgröße** – im Profil steht kein Risikobudget; der Lauf nutzt die Beispielwerte aus
`config/risk/funded-default.example.json` (300 USD je Trade, max. 5 MNQ, Tageslimit 1 000 USD) ausdrücklich nur als Beispiel; im
Dashboard einstellbar. Preisreaktion 2R realistisch: 1 517 Trades, −8 331,36, DD 18 838; 360 Verluste über dem geplanten Risiko
(+1 551,50 durch Gap/Slippage). Momentum + Volumen 2R: 781 Trades, +2 304,32, DD 10 258.

**Echte Ticks (London 03.12., 4RxV Periode 4, Scale 2)** – 3 bestätigte Reaktionen; 4RxV-Fill gegenüber 1m-Fill: −5, −2, −14 USD
(2R). Eine Session – kein statistisches Ergebnis. London-/NY-Profile 02.12. fehlen (kein Footprint).
