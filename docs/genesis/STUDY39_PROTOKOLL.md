# Studie 39 – Nachrichten-Schock 08:30 ET auf NQ und ES (Auswahl genau einer Hypothese)

Version STUDY39-v1. Vor dem ersten Lauf mit Renditen eingefroren, zusammen mit `research/genesis-engine/study39.py` und `test_study39.py`. Kosten und Statistik kommen aus der eingefrorenen Studie 35 (nur Import).

## Anlass

- **Studie 38:** Kurzfristige Orderflow-Signale bringen 0,6–3 Ticks vor Kosten. Die Kosten betragen 4 Ticks bei MNQ und 2,8 bei MES. Ein Vorteil kann nur dort entstehen, wo die Bewegung groß gegen die Kosten ist.
- **Um 08:30 ET** erscheinen US-Daten wie CPI, Arbeitsmarktbericht, PPI, Einzelhandel und Erstanträge. Die erste Minute bewegt NQ oft um 10–100 Punkte.
- **Literatur:** Belegt ist vor allem eine Drift **vor** der Veröffentlichung (Kurov, Sancetta, Strasser, Wolfe 2017). Sie ist nicht handelbar, weil die Richtung vorher unbekannt ist. Für die Minuten **nach** der ersten Reaktion gibt es keine klare Richtung, daher werden Fortsetzung und Umkehr beide geprüft.
- **Ohne Kalender:** Ein Nachrichtentag wird an der Bewegung selbst erkannt. Die Machbarkeitszählung trifft die bekannten Termine (04.02.2022 Arbeitsmarkt, 10.02. CPI, 12.04. CPI, 13.04. PPI).
- **Uhrzeit:** 08:30 ET entspricht 14:30 MEZ, also gut handelbar aus Europa.

## Abgrenzung

- Eine Auswahlregel, eine Hypothese, eine Bestätigung, ein einmaliger Test.
- **Auswahl** nur auf DEV-A (2021–2022). DEV-B (01.01.2023–30.06.2024) wird nur für den ausgewählten Kandidaten ausgewertet.
- **Test** nur nach bestandener Bestätigung, einmal: Y2019 (`robustness`) und Y2020 (`stress`), gepoolt. Strengere Schwelle, weil der Block schon für 8 Hypothesen benutzt wurde.
- VAL, FINAL, CMP und FWD bleiben zu. Keine Orders.

## Ereignis (je Instrument und Tag: MNQ auf NQ-Preisen, MES auf ES-Preisen)

- **r1** = Preis des letzten Trades bis 08:31:00 minus Preis des letzten Trades bis 08:30:00 ET, in Ticks.
  - Liegt der letzte Trade vor 08:30 mehr als 10 Minuten zurück, gibt es kein Ereignis.
- **Schock:** |r1| ≥ 3 × Median der |r1| der letzten 20 Handelstage desselben Instruments (kausal). Weniger als 20 Vortage ergeben keinen Handel (Vorlauf).
- **Richtung** = Vorzeichen von r1.
- **Aggressor-Delta** der Minute = Summe Volumen × Seite der Trades in (08:30:00, 08:31:00], aus den echten ATAS-Kennungen.
- **Filter:**
  - ALL = jeder Schock.
  - CONF = Delta hat dasselbe Vorzeichen wie r1 (der Orderflow bestätigt die Bewegung).

## Handel (16 Kandidaten = Filter × Haltedauer × Modus)

- **Modus:** CONT handelt mit dem Schock, REV dagegen.
- **Haltedauer:** 5, 15, 30 oder 60 Minuten.
- **Einstieg:** erster Trade ab 08:31:00 + 100 ms. Ausstieg: erster Trade ab Einstieg + Dauer + 100 ms.
- Höchstens ein Trade je Instrument und Tag. Kein Stop, nur Zeitausstieg.
- **Kosten:** 2 Ticks Slippage je Seite (vorsichtig, wegen der Nachrichtenminute); 0,50 USD je Seite (`config/propfirms/lucidflex-21d.json`); Tickwerte MNQ 0,50 und MES 1,25 (`config/instruments`).
- **Tages-Netto-USD** = Summe über beide Instrumente (1 MNQ + 1 MES), Tage mit mindestens einem Trade. Tages-t = Mittel / (Standardabweichung / √Tage).

## Auswahl (nur DEV-A, vorab fest)

1. **Zulässig:** mindestens 80 Trades in DEV-A **und** Netto-USD > 0 auf MNQ **und** auf MES.
2. **Gewählt:** der zulässige Kandidat mit dem höchsten Tages-t, falls ≥ 2,0. Gleichstand: ALL vor CONF, kürzere Dauer, CONT vor REV.
3. Sonst kein Kandidat. Dann endet die Studie ohne Bestätigung und ohne Test.
4. Alle 16 Kandidaten kommen mit ihrem DEV-A-Ergebnis ins Register (`development`).

## Bestätigung und Test

- **Bestätigung** (DEV-B, nur der gewählte Kandidat): Mittel > 0, Tages-t ≥ 1,65, Netto-USD > 0 auf MNQ und MES. Kommt ins Register.
- **Test** (nur danach, einmal, Y2019 + Y2020): Tages-t ≥ 2,0, Mittel > 0, **und** beide Jahre positiv. Beide Jahre kommen ins Register.
- Erst danach dürfte ein Antrag auf VAL gestellt werden, mit Freigabe des Nutzers.

## Machbarkeitszählung vor dem Einfrieren (nur Zahlen, keine Renditen)

DEV 2022 (244 Tage):

- 08:30 ist an allen 244 Tagen abgedeckt (Tagesdateien von 18:00 bis 17:00 ET).
- Schocks mit z ≥ 3: **MNQ 50, ES 51**, rund einer pro Woche je Instrument.

## Grenzen

- **Wenige Ereignisse:** DEV-B hat nur etwa 60–80 Schocktage. Ein echter Vorteil muss groß sein, um t ≥ 1,65 zu erreichen.
- **Kein Stop:** Nach Nachrichten sind Gegenbewegungen groß. Für ein Lucid-Konto wäre ein Stop nötig, und die Regeln zum Nachrichtenhandel wären zu prüfen.
- **Kein Kalender:** Schocks ohne Nachricht, etwa Zufallsspitzen, zählen mit. Kleine Nachrichten ohne große Bewegung fallen heraus.
