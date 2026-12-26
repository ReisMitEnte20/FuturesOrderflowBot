# Studie 35 – Ergebnis: Noise-Area-Momentum auf NQ und ES

Protokoll `STUDY35_PROTOKOLL.md` (STUDY35-v1, eingefroren 26.12.2026 04:21 UTC, Commit `526a5e9d`). DEV-Lauf und einmaliger Test am 26.12.2026.

## Kurz

- **DEV-Gate bestanden, Test 2019/2020 nicht bestanden.** H35 ist damit **nicht bestätigt**. Kein Kandidat.
- Das Vorzeichen bleibt auch im Test positiv, aber klein und nicht gesichert.
- Für ein 50k-Prop-Konto passt die Regel ohnehin nicht. Schon mit 1 MNQ + 1 MES lag der größte Rückgang bei 2.252 USD (DEV) bzw. 2.805 USD (Test).

| Portfolio 1 MNQ + 1 MES | Tage (Trades) | USD je Handelstag | Tages-t | Netto-USD | PF (Tage) | Gewinntage | schlechtester Tag | größter Rückgang |
|---|---|---|---|---|---|---|---|---|
| DEV gesamt | 621 (1601) | **+21,91** | **2,23** | +13.607 | 1,30 | 44 % | −853 | −2.252 |
| DEV-A 2021–22 | 347 | +23,96 | 1,58 | +8.315 | 1,28 | 45 % | −853 | −2.252 |
| DEV-B 2023–06/24 | 274 | +19,32 | 1,69 | +5.293 | 1,33 | 43 % | −461 | −1.447 |
| **Test 2019/2020** | 283 (725) | **+5,96** | **0,49** | +1.688 | 1,10 | 36 % | −1.202 | −2.805 |

- **DEV-Gate:**
  - ≥ 100 Tage: ja
  - DEV-A > 0: ja
  - DEV-B > 0: ja
  - t ≥ 2,0: ja
  - beide Instrumente > 0: ja
- **Test:** Mittel > 0 ja, t ≥ 1,65 **nein**.
- Beide Schritte sind im Register protokolliert (`development`, `robustness`, `stress`; Stand 134 Läufe).

## Beschreibend

| | DEV | Test 2019/2020 |
|---|---|---|
| MNQ | +10.178 USD (t 2,44) | +1.800 USD (t 0,85) |
| MES | +3.429 USD (t 1,34) | −112 USD (t −0,07) |
| Long | +12.559 USD (t 3,16) | +810 USD (t 0,43) |
| Short | +1.049 USD (t 0,23) | +879 USD (t 0,31) |

| Jahr | 2019 (ab Mai) | 2020 | 2021 | 2022 | 2023 | 2024 (H1) |
|---|---|---|---|---|---|---|
| Netto-USD | −332 | +2.020 | +2.519 | +5.796 | +4.519 | +774 |

- **Long trägt in DEV.** Short ist in beiden Zeiträumen nahe null.
- **NQ besser als ES**, in DEV wie im Test.

## Prüfungen

- **Vor dem Test** wurde die Rechnung mit eigenem Code unabhängig wiederholt: zwei DEV-Blöcke (01–04/2022, 06–08/2023), 294 von 294 Instrument-Tagen Trade für Trade identisch (Seite, Zeiten, Fills, Netto).
- **Kein Look-ahead:**
  - Entscheidung nur mit Trades vor der Marke, σ nur aus den 14 Vortagen, Vortagesschluss nur im selben Kontrakt.
  - Ausführung am ersten Trade ab Marke + 100 ms, mit 1 Tick Slippage und 0,50 USD je Seite.

## Einordnung

- Die veröffentlichte Regel zeigt auf NQ/ES 2021–2024 einen kleinen positiven Effekt, 2019/2020 kaum.
- Möglich sind ein schwacher echter Effekt mit zu wenig Teststärke, eine Regimeabhängigkeit oder Zufall in DEV. Das lässt sich mit diesen Daten nicht trennen.
- Mit 1 + 1 Kontrakten liegen über 5 Jahre zusammen etwa +15.300 USD vor Steuern, etwa 250 USD im Monat. Die Rückgänge sind dafür zu groß.
