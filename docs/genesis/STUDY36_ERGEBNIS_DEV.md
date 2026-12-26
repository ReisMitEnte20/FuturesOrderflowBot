# Studie 36 – Ergebnis (DEV): Momentum der letzten halben Stunde auf NQ und ES

Protokoll `STUDY36_PROTOKOLL.md` (STUDY36-v1, eingefroren 26.12.2026 04:29 UTC, Commit `eac419a4`), DEV-Lauf am 26.12.2026.

## Kurz

**H36 ist verworfen.** Das DEV-Gate ist durchgefallen. Der Test 2019/2020 wird nicht geöffnet, die Jahre werden also nicht erneut benutzt.

| Portfolio 1 MNQ + 1 MES | Tage | USD je Tag | Tages-t | Netto-USD | Gewinntage | größter Rückgang |
|---|---|---|---|---|---|---|
| DEV gesamt | 815 | **−3,64** | **−0,80** | −2.966 | 48 % | −5.650 |
| DEV-A 2021–22 | 461 | +2,17 | 0,32 | +998 | 50 % | −3.534 |
| DEV-B 2023–06/24 | 354 | −11,20 | −1,90 | −3.965 | 46 % | −5.650 |

- **Gate:**
  - ≥ 100 Tage: ja
  - DEV-A > 0: ja
  - DEV-B > 0: nein
  - t ≥ 2,0: nein
  - beide Instrumente > 0: nein (MNQ −248, MES −2.718)
- Im Register protokolliert (`development`).

## Beschreibend

- **Je Jahr:** 2021 −1.180, 2022 +2.178, 2023 −1.053, 2024 (H1) −2.912 USD.
- **Long gegen Short:** Long −2.936, Short −31 USD.
- **Nach Größe der Tagesbewegung |r|:** klein +77, mittel −182, groß **−2.861** USD.
  - Die Literatur meldet den Effekt gerade bei großen Bewegungen am stärksten. Hier ist es umgekehrt.

## Einordnung

- Der in der Literatur belegte Effekt (bis etwa 2020) ist in NQ/ES 2021–2024 nach Kosten nicht vorhanden. 2023/24 kehrt er sich eher um.
- Eine mögliche Erklärung, hier nicht geprüft: veränderte Händler-Gamma-Lage durch 0DTE-Optionen.
- Zusammen mit Studie 35 folgt: Intraday-Momentum ist auf NQ/ES zuletzt schwach und für ein Prop-Konto mit engem Rückgangslimit nicht tragfähig.
