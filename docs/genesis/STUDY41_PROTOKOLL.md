# Studie 41 – NQ–ES-Spread: Intraday-Mean-Reversion mit beiden Beinen (genau eine Hypothese)

Version STUDY41-v1. Vor dem ersten Lauf mit Renditen eingefroren, zusammen mit `research/genesis-engine/study41.py` und `test_study41.py`. Kosten und Statistik kommen aus der eingefrorenen Studie 35, das 1-s-Preisraster aus der eingefrorenen Studie 38 (nur Import).

## Anlass

- **Neu für GENESIS:** Paarhandel NQ gegen ES stand im Mechanismus-Inventar als „nicht testbar – braucht zweites Instrument" (L4-M103). Mit den ES-Daten ist er jetzt testbar. Vorgeschlagen im Recherche-Prompt des Nutzers (Experiment 4).
- **Mechanismus:** Große Aufträge in nur einem Index (NQ oder ES) und ETF-Flüsse (QQQ gegen SPY) erzeugen kurzfristigen relativen Preisdruck. Index-Arbitrage und Stat-Arb gleichen ihn wieder aus. Gegenseite ist der Liquiditätsnachfrager, der den Preisdruck bezahlt.
- **Gegenrisiko:** An Rotationstagen (Tech gegen breiter Markt) läuft der Spread in eine Richtung weiter statt zurück.
- **Unterschied zu Studie 38:** Dort waren SMT und LAG Einbein-Trades; das Marktrauschen steckte voll im Ergebnis. Hier sind beide Beine abgesichert, das gemeinsame Marktrisiko fällt weitgehend heraus.

## Abgrenzung

- Eine Hypothese: Einstiegsschwelle |z| = 2,5. Die Schwellen 2,0 und 3,0 werden nur beschreibend ausgewertet (Plateau-Prüfung). Sie kommen ins Register, entscheiden aber nichts.
- **Entwicklung:** DEV (01.01.2021–30.06.2024), ohne Parametersuche.
- **VAL** (01.07.–31.12.2024, Freigabe des Nutzers vom 26.12.2026): einmal und nur nach bestandenem DEV-Gate.
- FINAL, CMP und FWD bleiben zu. Keine Orders.

## Spread und z

- **Beta** = OLS-Steigung (mit Achsenabschnitt) der 1-min-Log-Renditen NQ auf ES.
  - Grundlage sind die letzten 5 gemeinsamen Handelstage vor dem Handelstag, täglich neu (kausal).
  - Unter 1000 gültigen Minuten gibt es kein Beta und keinen Handel.
- **Spread** zu jeder vollen Minute ab 09:30 ET: s = ln(NQ / NQ-Eröffnung) − Beta × ln(ES / ES-Eröffnung).
  - Preise: letzter Trade bis zur vollen Minute.
  - Eröffnung: erster Trade ab 09:30.
- **z** = (s − Mittel) / Standardabweichung der letzten 60 Minutenwerte, einschließlich des aktuellen.
  - Nur bei vollständigem Fenster und Streuung > 0, also frühestens ab 10:30.
- **Warum volle Minuten:** Bei Entscheidungen je Sekunde kreuzt z die Schwelle rund 94-mal am Tag. Das ist Bid/Ask-Wechsel in beiden Beinen, keine echte Divergenz. Diese Festlegung fiel vor dem Einfrieren und nur anhand der Kreuzungszahlen, ohne Renditen.

## Handel

- **Einstieg** zum Minutenschluss, von 10:30 bis 15:30 ET:
  - z erreicht von unten +2,5: Spread teuer → MNQ short, MES long.
  - z erreicht von oben −2,5: Spread billig → MNQ long, MES short.
  - Höchstens eine Position. Ein neuer Einstieg braucht eine neue Kreuzung nach dem Ausstieg.
- **Ausstieg** zum ersten Minutenschluss mit:
  - |z| < 0,5 (Ziel), oder
  - |z| > 3,5 (Stop), oder
  - nach 60 Minuten, oder
  - spätestens an der letzten vollen Minute 60 s vor der Glattstellzeit.
- **Größe:** 2 MNQ gegen n MES mit n = max(1, rund(Beta × 2 × Preis_NQ × Tickwert_MNQ / (Preis_ES × Tickwert_MES))). Damit ist die Position im Dollarwert nach Beta abgesichert.
- **Füllungen je Bein:** erster Trade ab Entscheidungssekunde + 100 ms.
- **Kosten:** 1 Tick Slippage je Seite und Kontrakt, 0,50 USD je Seite und Kontrakt (Lucid), Tickwerte aus `config/instruments`.
- **Tages-Netto-USD** = Summe der Paar-Trades eines Tages. Tages-t = Mittel / (Standardabweichung / √Tage).

## DEV-Gate (alle Kriterien müssen gelten)

1. Mindestens 100 Trades.
2. Tages-t ≥ 2,0.
3. Mindestens 5 von 7 Halbjahren (2021H1 bis 2024H1) netto positiv.
4. Netto > 0 auch mit doppelten Kosten (2 Ticks Slippage je Seite und Kontrakt, 1,00 USD je Seite und Kontrakt).

Beschreibend: Ausstiegsgründe, mittlere Haltedauer, Brutto je Bein, Median-Beta, Schwellen 2,0 und 3,0.

## VAL (einmal, nur nach bestandenem DEV-Gate)

- Gleiche Regeln wie in DEV. Als Vorlauf für Beta dienen die letzten 5 DEV-Tage.
- Bestanden, wenn Tagesmittel > 0, Tages-t ≥ 1,65 **und** Netto > 0 mit doppelten Kosten.
- Das Ergebnis kommt ins Register (`validation`). Ein zweiter Lauf ist gesperrt.

## Machbarkeitszählung vor dem Einfrieren (nur Zahlen, keine Renditen, keine Ausstiege)

- **Stichprobe:** 20 DEV-Tage im März/April 2022 (nach 5 Vorlauftagen).
- **Kreuzungen** |z| = 2,5 zum Minutenschluss zwischen 10:30 und 15:30: im Mittel 5,0 je Tag (2–9), ohne Positionssperre gezählt.
- **Beta:** 1,17–1,44.

## Grenzen

- **Ganzzahlige Größe:** Durch das Runden bleibt ein Rest an Marktrisiko.
- **Kosten:** Vier Füllungen je Paar-Trade. Bei 2 MNQ und 3 MES kostet ein Paar etwa 18,50 USD.
- **Prop-Regeln:** Gegenläufige Positionen in korrelierten Instrumenten können bei einer Prop-Firm als Hedging verboten sein. Das ist vor jeder Nutzung bei Lucid zu prüfen.
- **Beta aus nur 5 Tagen** kann springen. Rollwechsel stören nicht, weil nur Renditen innerhalb eines Tages zählen.
