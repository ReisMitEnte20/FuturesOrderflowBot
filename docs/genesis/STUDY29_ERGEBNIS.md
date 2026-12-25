# GENESIS Studie 29 – Ergebnis (durchgefallen)

Protokoll: [STUDY29_PROTOKOLL.md](STUDY29_PROTOKOLL.md) (eingefroren als STUDY29-v1, Commit `5f47564c`, vor Cache-Bau,
Gleichheitsprüfung und Lauf). Forschung, nur lesen, keine Orders. MNQ, 1 Kontrakt, Kosten aus `config/`. Gelesen wurden nur
Y2019/Y2020 und für die Gleichheitsprüfung 60 DEV-Cache-Tage.

## Kurzfassung

- Geprüft wurde der bisher beste Kandidat, **Studie 7 K02** („Trendtag-Pullback an den RTH-VWAP → bis 15:59“), zum ersten Mal
  außerhalb von DEV.
  - Auf DEV hatte K02 552 Trades, PF 1,18, +6.509,94 USD.
- **Ergebnis auf 2019/2020** (378 Handelstage nach 40 Tagen Vorlauf): 255 Trades, PF 0,73, Erwartung −15,59 USD, Netto
  **−3.975,90 USD** (S1). 9 von 11 Kriterien verfehlt: **durchgefallen.**
- Beide Jahre und **jedes Quartal** sind negativ. Die Zufallsrichtung mit gleichem Einstieg schneidet in allen 20 Ziehungen
  besser ab (p 1,00).
- K02 ist damit verworfen. Der Gewinn auf DEV war ein Regime-Effekt von 2021–2023, kein stabiler Vorteil. Es gibt keinen Antrag
  auf VAL.
- **Gleichheitsprüfung vor dem Lauf:** 60 DEV-Cache-Tage, 20 Handelstage, 13 Trades, alle identisch mit den gespeicherten
  Studie-7-Trades.
- **1-min-Cache 2019/2020:** 418 Tage gebaut, Balkensummen gleich den Tick-Summen. Ausgelassen wurden 12 PARTIAL-Tage
  (Feiertage und Halbtage).
- Register: 2 Einträge `STUDY29/K02` (Y2019 `robustness`, Y2020 `stress`), Läufe 128 → 130.

## Gate (K02, S1)

| Kriterium | Wert | erfüllt |
|---|---|---|
| Trades ≥ 100 | 255 | ja |
| PF ≥ 1,10 | 0,73 | nein |
| Erwartung > 0 | −15,59 USD | nein |
| Netto S2 > 0 | −4.180,40 USD | nein |
| Zufallsrichtung p < 0,10 | 1,00 | nein |
| Block-Bootstrap p ≤ 0,20 | 0,99 | nein |
| kein negatives Jahr | 2019: −625,56 · 2020: −3.350,34 | nein |
| Beta-Überschuss > 0, p < 0,10 | −4.237,32 USD, p 0,99 | nein |
| Short nicht signifikant negativ | 112 Shorts, −2.569,86 USD, p 0,03 | nein |
| Timing-Placebo p < 0,10 | 0,25 | nein |
| höchstens 3 Trades je Tag | 2 | ja |

Weitere Kennzahlen:
- S3 (3 Ticks Slippage): −4.446,90 USD.
- Trefferquote 40 %. Ausstiege: 117 Stop, 138 zum Zeitpunkt 15:59.
- Long 143 Trades, −1.406,04 USD; Short 112 Trades, −2.569,86 USD.
- Größter Rückgang 4.205 USD. Ohne die 5 besten Tage: −5.890,50 USD.

Nach Quartalen (S1, gerundet):

| 2019 Q3 | 2019 Q4 | 2020 Q1 | 2020 Q2 | 2020 Q3 | 2020 Q4 |
|---:|---:|---:|---:|---:|---:|
| −138 | −487 | −1.947 | −25 | −391 | −987 |

## Einordnung

- K02 gewinnt auf 2021–2023 und verliert auf 2019/2020 und im 1. Halbjahr 2024. Die Trendfortsetzung „nach dem Pullback bis zum
  Schluss“ hängt also vom Marktregime ab.
  - Einen ähnlichen Vorzeichenwechsel nach Regime zeigte schon Studie 24 (Intraday-Momentum: 2020 positiv, 2021–2024 negativ).
  - Ohne einen vorab bekannten Regime-Schalter ist das nicht handelbar.
- Damit ist kein Kandidat aus den Studien 4–29 übrig, der außerhalb seiner Entwicklungsdaten bestanden hat.
- Mehrfachtests: mindestens 142 bekannte Konfigurationen, konservativ 172.
