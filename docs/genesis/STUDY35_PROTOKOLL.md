# Studie 35 – Intraday-Momentum „Noise Area“ auf NQ und ES (eine Hypothese)

Version STUDY35-v1. Eingefroren vor dem ersten Lauf, zusammen mit `research/genesis-engine/study35.py` und `test_study35.py`.

## Anlass

Was bisher gezeigt ist:

- **Kurze Orderflow-Setups kommen nicht über die Kosten** (Studien 14–34).
  - Studie 34: Gescheiterte Ausbrüche über das Vortagesextrem zu faden, verliert schon vor Kosten. Solche Ausbrüche laufen eher weiter.
  - Studie 33 (Orakel): Das Geld liegt an Trendtagen, mit der Tagesrichtung.
- **Veröffentlichte Regel, die genau das nutzt:** Zarattini, Aziz, Barbon (2024), „Beat the Market: An Effective Intraday Momentum Strategy for S&P500 ETF (SPY)“, SFI Research Paper 24-97.
  - Bewegt sich der Preis weiter vom Tagesbeginn weg, als es in den letzten 14 Tagen zur selben Uhrzeit üblich war, wird ein Trendtag wahrscheinlicher. Dann geht man mit, mit VWAP als Nachzieh-Stopp.
  - Gemeldet für SPY 2007–2024: 19,6 % pro Jahr netto, Sharpe 1,33.
- Wir übernehmen die Regel **ohne eigene Anpassung** auf MNQ (NQ-Preise) und MES (ES-Preise), je 1 Kontrakt.
  - Positionsgröße fest statt Volatilitätsziel. Im Paper wird die Größe auf 2 % Tagesvolatilität skaliert, höchstens 4-fach.

## Abgrenzung

- Genau eine Hypothese (H35), ein DEV-Gate, ein einmaliger Test.
- DEV 01.01.2021–30.06.2024 (DEV-A 2021–2022, DEV-B 01.01.2023–30.06.2024).
- Test nur bei bestandenem Gate, einmal: Y2019 (06.05.–31.12.2019, `robustness`) und Y2020 (`stress`), gepoolt.
- VAL, FINAL, CMP und FWD bleiben zu. Keine Orders.

## Regel H35 (je Instrument, unabhängig)

- **Marken:** 10:00, 10:30, …, 15:30 ET (12 Marken). Nur dort wird entschieden.
- **Preis an der Marke:** letzter Trade vor der Marke.
- **Eröffnung:** erster Trade ab 09:30:00 ET.
- **σ(Marke)** = Mittel der letzten 14 Handelstage desselben Zeitraums von |Preis(Marke) / Eröffnung − 1|. Fehlende Marken (Halbtage) werden ausgelassen. Ohne 14 Vortage wird nicht gehandelt.
- **Grenzen:**
  - obere = max(Eröffnung, Vortagesschluss) × (1 + σ)
  - untere = min(Eröffnung, Vortagesschluss) × (1 − σ)
  - Vortagesschluss = letzter Trade bis 16:00 ET am vorherigen Handelstag, nur im selben Kontrakt (`rollguard`). Sonst ohne Lückenanpassung (beide Grenzen ab Eröffnung).
- **VWAP:** RTH-VWAP ab 09:30 bis vor die Marke.
- **Entscheidung an jeder Marke:**
  - flach: über der oberen Grenze → Long, unter der unteren → Short, sonst flach;
  - long: raus, wenn Preis < max(obere Grenze, VWAP); liegt er zugleich unter der unteren Grenze, sofort Short;
  - short: gespiegelt (raus über min(untere Grenze, VWAP), über der oberen sofort Long).
- **Ausführung:**
  - erster Trade ab Marke + 100 ms, 1 Tick Slippage gegen uns;
  - Glattstellung am ersten Trade ab Sessionende-Zeit (`batch1m.flat_ns`: 15:59 ET, an Halbtagen früher);
  - kein fester Stopp zwischen den Marken (wie im Paper).
- **Kosten:**
  - 0,50 USD je Seite und Kontrakt (`config/propfirms/lucidflex-21d.json`, Nutzerentscheidung, MES gleich);
  - Tickwerte aus `config/instruments/mnq.example.json` (0,50) und `mes.example.json` (1,25).

## Messgröße und Gate

**Tages-Netto-USD** = Summe der Trades eines Tages über beide Instrumente (Portfolio 1 MNQ + 1 MES). Gezählt werden Tage mit mindestens einem Trade.

**Tages-t** = Mittel / (Standardabweichung / √Tage).

**DEV-Gate H35** (alle Bedingungen müssen gelten):

1. mindestens 100 Handelstage;
2. mittleres Tages-Netto-USD > 0 in DEV-A **und** in DEV-B;
3. Tages-t über DEV ≥ 2,0;
4. Netto-USD über DEV > 0 für **jedes** Instrument (MNQ und MES). Beide Märkte müssen tragen.

**Test** (nur bei bestandenem Gate, einmal, gepoolt): Er besteht bei mittlerem Tages-Netto-USD > 0 **und** Tages-t ≥ 1,65.

Gate und Test werden im Forschungsregister protokolliert, auch bei Misserfolg.

## Beschreibend (kein Gate)

- Je Instrument, je Jahr, Long gegen Short.
- Gewinnanteil der Tage, schlechtester Tag, größter Rückgang (in USD).

## Grenzen

- Feste Größe 1 Kontrakt statt Volatilitätsziel. Das Ergebnis in USD ist deshalb nicht mit den Paper-Renditen vergleichbar, nur das Vorzeichen und die Stabilität.
- Kein Stopp zwischen den Marken. An Nachrichtentagen sind große Verluste innerhalb von 30 Minuten möglich. Der schlechteste Tag wird ausgewiesen.
- ES-Daten liegen erst ab 06.05.2019 vor.
- Vor dem Einfrieren wurde nichts gerechnet, nur synthetische Tests.
