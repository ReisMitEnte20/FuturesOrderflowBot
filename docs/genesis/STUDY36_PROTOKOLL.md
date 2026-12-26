# Studie 36 – Momentum der letzten halben Stunde auf NQ und ES (eine Hypothese)

Version STUDY36-v1. Eingefroren vor dem ersten Lauf, zusammen mit `research/genesis-engine/study36.py` und `test_study36.py`. Bausteine kommen aus der eingefrorenen Studie 35 (nur Import, Freeze von S35 wird mitgeprüft).

## Anlass

- **Studie 35** (Noise-Area-Momentum): DEV positiv, Test 2019/2020 nur schwach positiv. Momentum ist also da, aber klein.
- **Gut belegter, eng umrissener Momentum-Effekt:** Die Rendite vom Vortagesschluss bis 15:30 sagt die Richtung der letzten halben Stunde voraus.
  - Gao, Han, Li, Zhou (2018), „Market Intraday Momentum“, Journal of Financial Economics.
  - Baltussen, Da, Lammers, Martens (2021), „Hedging Demand and Market Intraday Momentum“, Journal of Financial Economics: über 60 Futures-Märkte.
- **Wirtschaftlicher Grund:** Händler mit negativem Gamma und gehebelte ETFs (z. B. TQQQ/SQQQ) müssen gegen Schluss in Richtung der Tagesbewegung handeln. Das gilt besonders für den Nasdaq-100.
- **Für ein Prop-Konto günstig:** eine Position je Tag und Markt, 29 Minuten.

## Abgrenzung

- Genau eine Hypothese (H36), ein DEV-Gate, ein einmaliger Test.
- DEV 01.01.2021–30.06.2024 (DEV-A 2021–2022, DEV-B 01.01.2023–30.06.2024).
- Test nur bei bestandenem Gate, einmal: Y2019 (`robustness`) und Y2020 (`stress`), gepoolt.
- **Achtung Mehrfachnutzung:** Y2019/Y2020 wurden bereits für C02X und Studie 35 als Test benutzt. Ein Erfolg hier zählt deshalb schwächer und wäre vor jeder Nutzung über VAL oder Forward zu bestätigen. Das braucht eine Freigabe des Nutzers.
- VAL, FINAL, CMP und FWD bleiben zu. Keine Orders.

## Regel H36 (je Instrument, 1 Kontrakt: MNQ auf NQ-Preisen, MES auf ES-Preisen)

- **Signal:** r = Preis vor 15:30 / Vortagesschluss − 1.
  - Preis vor 15:30 = letzter Trade vor 15:30:00 ET.
  - Vortagesschluss = letzter Trade bis 16:00 ET am vorherigen Handelstag, nur im selben Kontrakt (`rollguard`). Sonst kein Handel an diesem Tag.
- **Seite:** r > 0 → Long, r < 0 → Short. Keine Schwelle, kein Filter.
- **Einstieg:** erster Trade ab 15:30:00 + 100 ms, 1 Tick Slippage gegen uns.
- **Ausstieg:** erster Trade ab Sessionende-Zeit (`batch1m.flat_ns`, 15:59 ET) + 100 ms, 1 Tick Slippage. Kein Stopp. An Halbtagen (Sessionende vor 15:30) kein Handel.
- **Kosten:**
  - 0,50 USD je Seite und Kontrakt aus `config/propfirms/lucidflex-21d.json`;
  - Tickwerte aus `config/instruments` (MNQ 0,50, MES 1,25).

## Messgröße und Gate (wie Studie 35)

**Tages-Netto-USD** = Summe über beide Instrumente (Portfolio 1 MNQ + 1 MES), Tage mit mindestens einem Trade.

**Tages-t** = Mittel / (Standardabweichung / √Tage).

**DEV-Gate H36** (alle Bedingungen müssen gelten):

1. mindestens 100 Handelstage;
2. Mittel > 0 in DEV-A **und** DEV-B;
3. Tages-t über DEV ≥ 2,0;
4. Netto-USD über DEV > 0 für MNQ **und** MES.

**Test** (nur bei bestandenem Gate, einmal, gepoolt Y2019 + Y2020): Er besteht bei Mittel > 0 **und** Tages-t ≥ 1,65.

Gate und Test werden im Forschungsregister protokolliert, auch bei Misserfolg.

## Beschreibend (kein Gate)

- Je Instrument, je Jahr, Long gegen Short.
- Nach |r| in Terzilen (Grenzen aus DEV-A). Die Literatur meldet den Effekt stärker bei großen Tagesbewegungen.
- Schlechtester Tag, größter Rückgang.

## Grenzen

- Die Märkte laufen bis 17:00 ET weiter. Der Aktienschluss um 16:00 liegt nach unserem Ausstieg (15:59), die Schlussauktion selbst ist also nicht enthalten.
- Kein Stopp. Bei Nachrichten in der letzten halben Stunde sind größere Verluste möglich. Der schlechteste Tag wird ausgewiesen.
- Vor dem Einfrieren wurde nichts gerechnet, nur synthetische Tests.
