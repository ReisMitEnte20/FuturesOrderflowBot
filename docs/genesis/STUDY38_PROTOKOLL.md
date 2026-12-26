# Studie 38 – Normierte Orderflow-Ereignisse auf NQ und ES (Bibliothek, Auswahl genau einer Hypothese)

Version STUDY38-v1. Vor dem ersten Lauf mit Renditen eingefroren, zusammen mit `research/genesis-engine/study38.py` und `test_study38.py`. Kosten, Ausführung und Statistik kommen aus der eingefrorenen Studie 35 (nur Import).

## Anlass

- **Nutzerentscheidung (Punkt 2):** mehr Ereignisse schaffen, mit normierten Schwellen für 2019/2020 und einer breiteren Setup-Familie. Danach genau eine vorab festgelegte Hypothese prüfen.
- **Bisherige Orderflow-Studien** nutzten feste Schwellen, etwa Delta ≥ 200. Im Jahr 2019 mit wenig MNQ-Volumen gab es dadurch kaum Ereignisse (S28: 72 Trades auf 418 Tagen), der Test hatte also kaum Aussagekraft.
- **Diese Studie** normiert jede Schwelle auf das eigene Instrument der letzten 20 Handelstage. Sie bündelt die Ereignisse, die der Nutzer genannt hat: Aggression, Absorption, Delta-Divergenz, VWAP, ES und NQ zusammen. Zwei Ereignisse verbinden die Märkte direkt (SMT, Nachlauf).

## Abgrenzung

- **Eine Auswahlregel, eine Hypothese, eine Bestätigung, ein einmaliger Test.**
- **Auswahl** nur auf DEV-A (01.01.2021–31.12.2022). DEV-B (01.01.2023–30.06.2024) wird erst für den ausgewählten Kandidaten ausgewertet.
- **Test** nur bei bestandener Bestätigung, einmal: Y2019 (`robustness`) und Y2020 (`stress`), gepoolt.
- **Achtung Mehrfachnutzung:** Y2019/Y2020 dienten schon für 8 Hypothesen als Test (C02, S22B, S23, S24, S25, S28, S29, S35). Darum gilt hier die strengere Schwelle t ≥ 2,0, und beide Jahre müssen positiv sein.
- VAL, FINAL, CMP und FWD bleiben zu. Keine Orders.

## Raster und Normierung (je Instrument: MNQ auf NQ-Preisen, MES auf ES-Preisen)

- **1-s-Raster ab 09:30:00 ET:** Der Zustand jeder Sekunde umfasst alle Trades mit Zeit ≤ Rastersekunde (kausal).
  - Letzter Preis, RTH-Hoch und -Tief, neue Extreme, kumuliertes Aggressor-Delta und VWAP seit 09:30.
  - Delta über 30 s und 60 s, Volumen über 60 s, Preisänderung über 30 s und 60 s.
  - Anfangsspanne 09:30–10:00.
- **Aggressor-Delta** = Volumen × Seite aus den echten ATAS-Aggressorkennungen. Trades ohne Kennung zählen 0. Nichts wird geschätzt.
- **Tageswerte** im Fenster 09:35–15:30:
  - P99,5 von |Delta 30 s|;
  - P90 und P80 von Volumen 60 s;
  - P90 von |Delta 60 s|;
  - Standardabweichung der 30-s-Preisänderung, alle 30 s abgetastet.
- **Schwelle eines Tages** = Median dieser Tageswerte der letzten 20 Handelstage desselben Instruments.
  - Weniger als 20 Vortage im selben Zeitraum ergeben keine Ereignisse (Vorlauf).
  - Läufe in Teilen bekommen 20 Vortage als Vorlauf. Der erste Teil eines Zeitraums startet ohne.

## Sieben Ereignisfamilien (Entscheidung 09:35–15:30 ET, IBX ab 10:00, Ende früher an verkürzten Tagen)

| Familie | Bedingung | Ereignisrichtung |
|---|---|---|
| BURST | \|Delta 30 s\| ≥ P99,5 (erste Sekunde darüber) | Vorzeichen des Deltas |
| ABSORB | Volumen 60 s ≥ P90, \|Delta 60 s\| ≥ P90, Preis über 60 s nicht in Delta-Richtung (erste Sekunde) | Delta |
| DIVERGE | neues RTH-Hoch, letztes Hoch ≥ 5 min alt, kum. Delta ≤ kum. Delta am letzten Hoch − P90 (\|Delta 60 s\|); Tiefs gespiegelt | Ausbruch |
| SMT | neues RTH-Hoch (letztes ≥ 5 min alt), Partner unter seinem RTH-Hoch, dessen letztes Hoch ≥ 5 min alt; Tiefs gespiegelt | Ausbruch |
| LAG | Partner 30-s-Rendite ≥ 2 σ30, eigene ≤ 0,5 σ30 in diese Richtung (erste Sekunde) | Partner |
| IBX | erster Bruch der Anfangsspanne ab 10:00 mit Volumen 60 s ≥ P80, je Seite einmal | Bruch |
| VWAPX | Kreuzung des RTH-VWAP mit Delta 60 s ≥ P90 in Kreuzungsrichtung | Kreuzung |

Partner von MNQ ist ES, Partner von ES ist MNQ. Gehandelt wird immer das Instrument, auf dem das Ereignis entsteht.

## Handel (je Kandidat = Familie × Haltedauer × Modus; 7 × 4 × 2 = 56)

- **Modus:** CONT handelt mit der Ereignisrichtung, REV dagegen. Beide Modi nutzen dieselben Ereignisse und Zeiten.
- **Haltedauer:** 2, 5, 15 oder 30 Minuten. Kein Stop und kein Ziel, nur Zeitausstieg.
- **Einstieg:** erster Trade ab Ereignissekunde + 100 ms.
- **Ausstieg:** erster Trade ab min(Einstieg + Dauer, Sessionende-Zeit `batch1m.flat_ns`) + 100 ms.
- **Positionen:** Je Familie, Instrument und Dauer gibt es nur eine Position. Ereignisse während eines offenen Trades verfallen.
- **Kosten:** 1 Tick Slippage je Seite; 0,50 USD je Seite (`config/propfirms/lucidflex-21d.json`); Tickwerte MNQ 0,50 und MES 1,25 (`config/instruments`).
- **Tages-Netto-USD** eines Kandidaten = Summe über beide Instrumente (1 MNQ + 1 MES), Tage mit mindestens einem Trade. Tages-t = Mittel / (Standardabweichung / √Tage).

## Auswahl (nur DEV-A, vorab fest)

1. **Zulässig** ist ein Kandidat mit mindestens 150 Trades in DEV-A **und** Netto-USD > 0 auf MNQ **und** auf MES.
2. **Gewählt** wird der zulässige Kandidat mit dem höchsten Tages-t, falls dieser ≥ 2,0 ist.
   - Bei Gleichstand entscheiden die Familienreihenfolge der Tabelle, dann die kürzere Dauer, dann CONT vor REV.
3. **Sonst** wird kein Kandidat gewählt. Die Studie endet dann ohne Bestätigung und ohne Test.
4. **Register:** Alle 56 Kandidaten kommen mit ihrem DEV-A-Ergebnis ins Register (`development`), damit die Zahl der Versuche ehrlich zählt.

## Bestätigung (nur DEV-B, nur der gewählte Kandidat)

Besteht bei Mittel > 0, Tages-t ≥ 1,65 und Netto-USD > 0 auf MNQ **und** MES. Wird im Register protokolliert, auch bei Misserfolg.

## Test (nur nach bestandener Bestätigung, einmal, gepoolt Y2019 + Y2020)

Besteht bei Tages-t ≥ 2,0, Mittel > 0 **und** positivem Mittel in 2019 **und** in 2020. Beide Jahre werden im Register protokolliert.

Erst danach dürfte ein Antrag auf VAL gestellt werden, mit Freigabe des Nutzers.

## Beschreibend (kein Gate, erst nach festgelegter Auswahl)

- DEV-B aller 56 Kandidaten, Ereignisse je Tag und Instrument.
- Für den gewählten Kandidaten: je Instrument, je Jahr, schlechtester Tag, größter Rückgang.

## Machbarkeitszählung vor dem Einfrieren (nur Ereigniszahlen, keine Renditen)

- **Zeitraum:** DEV 01.03.–14.03.2022, 10 Tage, mit 20 Vortagen als Vorlauf.
- **Ereignisse je Tag:**

| Instrument | BURST | ABSORB | DIVERGE | SMT | LAG | IBX | VWAPX |
|---|---|---|---|---|---|---|---|
| MNQ | 7,7 | 0,8 | 1,7 | 5,0 | 1,6 | 1,5 | 6,8 |
| ES | 5,6 | 8,9 | 3,5 | 4,6 | 3,7 | 1,5 | 5,7 |

- **Ergebnis:** Jede Familie liefert Ereignisse. An den Definitionen wurde danach nichts geändert.

## Grenzen

- **Mehrfachtest:** Auf DEV-A werden 56 Kandidaten verglichen. Der beste erreicht deshalb oft auch zufällig t ≥ 2. Erst die Bestätigung auf DEV-B und der Test sind echte Prüfungen.
- **Teststärke:** Ein echter kleiner Vorteil von etwa t ≈ 2,5 auf DEV-A erreicht auf den rund 370 DEV-B-Tagen im Erwartungswert nur etwa t ≈ 2,1. Viele echte kleine Vorteile würden also verworfen. Das ist der Preis für Schutz vor Zufallstreffern.
- **Kein Stop:** Für ein Lucid-Konto wäre ein Stop zusätzlich nötig. Diese Studie misst zuerst, ob ein Ereignis überhaupt Vorhersagekraft nach Kosten hat.
- **Bekanntes DEV:** Frühere Studien haben DEV schon gesehen. Die Ereignisdefinitionen hier sind neu und wurden nicht an Renditen angepasst.
