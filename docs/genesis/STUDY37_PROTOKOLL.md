# Studie 37 – 5-Minuten-Opening-Range-Breakout auf NQ und ES (eine Hypothese)

Version STUDY37-v1. Eingefroren vor dem ersten Lauf, zusammen mit `research/genesis-engine/study37.py` und `test_study37.py`. Statistik und Gate kommen aus der eingefrorenen Studie 35 (nur Import, Freeze von S35 wird mitgeprüft).

## Anlass

- **Studie 34:** Ausbrüche in der ersten Stunde laufen eher weiter.
- **Studie 35:** Intraday-Momentum ist ab 10:00 auf NQ/ES schwach.
- **Studie 37 testet die früheste Form:** Die Farbe der ersten 5-Minuten-Kerze gibt die Richtung vor, mit engem Stopp und großem Ziel.
- **Quelle:** Zarattini, Aziz (2023), „Can Day Trading Really Be Profitable?“ (SSRN 4416622), QQQ 2016–2023.
  - Regel nach der verbreiteten Beschreibung: Farbe der ersten Kerze, Stopp am Kerzenextrem, Ziel 10R, sonst Schluss zum Handelsende.
  - Die Feinheiten des Papiers (Positionsgröße 1 % Risiko, höchstens 4-fach Hebel) entfallen bei festen 1 + 1 Kontrakten.
  - Eine Nachbildung durch Dritte auf fünf Indizes meldet: brutto reproduziert, netto null. Bei MNQ ist das Kostenverhältnis zum Stopp günstiger. Genau das wird hier geprüft.

## Abgrenzung

- Genau eine Hypothese (H37), ein DEV-Gate, ein einmaliger Test.
- DEV 01.01.2021–30.06.2024.
- Test nur bei bestandenem Gate, einmal: Y2019 (`robustness`) und Y2020 (`stress`), gepoolt.
- **Achtung Mehrfachnutzung:** Y2019/Y2020 waren schon Test für C02X und Studie 35. Ein Erfolg zählt schwächer und bräuchte vor jeder Nutzung eine Bestätigung über VAL oder Forward, mit Freigabe des Nutzers.
- VAL, FINAL, CMP und FWD bleiben zu. Keine Orders.

## Regel H37 (je Instrument, 1 Kontrakt: MNQ auf NQ-Preisen, MES auf ES-Preisen)

- **Erste Kerze:** alle Trades mit 09:30:00 ≤ t < 09:35:00 ET. Eröffnung = erster, Schluss = letzter Trade, dazu Hoch und Tief.
- **Seite:** Schluss > Eröffnung → Long; Schluss < Eröffnung → Short; gleich → kein Handel.
- **Einstieg:** Entscheidung am ersten Trade ab 09:35:00. Die Ausführung übernimmt die Tick-Engine `study14.execute`: 100 ms Latenz, 1 Tick Slippage je Seite, 1 Kontrakt.
- **Stop:** genau am Tief (Long) bzw. Hoch (Short) der ersten Kerze.
  - Stopabstand 4–400 Ticks. `study14.DIST_MAX` wird dafür **nur im Prozess** auf 400 gesetzt.
  - Außerhalb dieser Spanne kein Handel.
- **Ziel:** 10R. Sonst Glattstellung zur Sessionende-Zeit (`batch1m.flat_ns`, 15:59 ET).
- **Kosten:**
  - 0,50 USD je Seite und Kontrakt (`config/propfirms/lucidflex-21d.json`);
  - Tickwerte MNQ 0,50 und MES 1,25 (`config/instruments`).

## Messgröße und Gate (wie Studie 35)

**Tages-Netto-USD** = Summe über beide Instrumente (Portfolio 1 MNQ + 1 MES), Tage mit mindestens einem Trade.

**Tages-t** = Mittel / (Standardabweichung / √Tage).

**DEV-Gate H37** (alle Bedingungen müssen gelten):

1. mindestens 100 Handelstage;
2. Mittel > 0 in DEV-A **und** DEV-B;
3. Tages-t über DEV ≥ 2,0;
4. Netto-USD über DEV > 0 für MNQ **und** MES.

**Test** (nur bei bestandenem Gate, einmal, gepoolt): Er besteht bei Mittel > 0 **und** Tages-t ≥ 1,65.

Gate und Test werden im Register protokolliert, auch bei Misserfolg.

## Beschreibend (kein Gate)

- Je Instrument, je Jahr, Long gegen Short.
- Netto-R je Trade, Anteil der 10R-Treffer und der Stopps.
- Schlechtester Tag, größter Rückgang.

## Grenzen

- Feste Größe statt Risiko in Prozent. Der Stopp schwankt mit der Spanne der ersten Kerze, das Risiko je Tag also auch.
- Vor dem Einfrieren wurde nichts gerechnet, nur synthetische Tests.
