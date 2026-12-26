# Studie 34 – Ergebnis (DEV): Grünauer-Kernsetup, ES-Hoch über Vortageshoch scheitert → NQ dagegen

Protokoll `STUDY34_PROTOKOLL.md` (STUDY34-v1, eingefroren 26.12.2026 04:12 UTC, Commit `0a1e95d6`), DEV-Lauf am 26.12.2026.

## Kurz

**H34 ist verworfen.** Das DEV-Gate ist klar durchgefallen. Der Test 2019/2020 wird nicht geöffnet.

| Hauptausstieg R2 | Trades (Tage) | Netto-R je Trade | Tages-t | PF | Trefferquote | Netto-USD (1 MNQ) |
|---|---|---|---|---|---|---|
| DEV gesamt | 1212 (405) | **−0,25** | **−5,8** | 0,72 | 28 % | −6.124 |
| DEV-A 2021–22 | 699 | −0,23 | −4,2 | 0,76 | 29 % | −3.006 |
| DEV-B 2023–06/24 | 513 | −0,27 | −3,9 | 0,66 | 28 % | −3.118 |

Gate: n ≥ 100 ja · DEV-A > 0 nein · DEV-B > 0 nein · t ≥ 2,0 nein. Im Register protokolliert (`development`).

## Beschreibend (keine Auswahl)

- **Überall negativ:**
  - Short −0,25 / Long −0,25.
  - Jedes Jahr: 2021 −0,29, 2022 −0,18, 2023 −0,28, 2024 −0,23.
  - Jeder Ausstieg: R1 −0,20 (t −6,2), T5 −0,22, T60 −0,20.
- **Kaufvolumen am Hoch** ändert nichts: Terzile −0,29 / −0,18 / −0,27.
- **Schon vor Kosten negativ.** Die Kosten (2 × 0,50 USD + 2 Ticks Slippage, etwa 0,13 R) erklären nur die Hälfte. Ausbrüche über das Vortageshoch in der ersten Stunde laufen also eher weiter, auch nach Stillstand und Gegenbewegung.
- **Umkehren hilft nicht.** Bei R1 (symmetrisch) läge die Gegenrichtung brutto bei etwa +0,07 R und nach Kosten weiter unter null.

## Einordnung

- Mechanisch nachgebaut sind Ort, Zeit, Stillstand und Übernahme, ES als Signal und NQ als Handel.
- **Nicht** nachgebaut ist Grünauers Lesart einzelner Footprint-Zellen und des Tageskontexts.
- Die Machbarkeitszählung zeigte vorab: Gescheiterte Hochs kommen fast nie mit hohem Kaufvolumen am Hoch.
- Ob sein Ermessen einen Vorteil bringt, lässt sich mit sechs öffentlichen Tagen nicht prüfen.
