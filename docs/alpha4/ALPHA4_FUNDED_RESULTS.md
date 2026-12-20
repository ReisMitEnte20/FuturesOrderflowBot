# ALPHA IV – Funded und Auszahlungen (Stand 2026-12-16)

> **Nachtrag Phase 2 (20.12.2026):** Die Werte sind mit dem korrigierten P1 (86 Trades) und 1/2/3 Ticks (zusätzlich 3 T konservativ) neu gerechnet. Neu ist die Auswertung ab tatsächlichem Funded-Start (Perspektive C). Sie ist **NICHT BELASTBAR**, weil sie nur 4–10 verschiedene Starttage hat; P0 hat bei 120 Tagen n = 0. Funded-Verluste bei P0 Flex → Flex bis Tag 120: 0 / 17 / 42 von 70 bei 1/2/3 Ticks. Siehe `ALPHA4_PHASE2_RESULTS.md` §6.

**Quelle:** `research/alpha4/experiments/cashflow.py` → `F:\FOB-Alpha\alpha4\runs\cashflow\cashflow.json`, Dashboard `/alpha?view=a4money`.

**Modellannahmen:**
- Ledger P0 bzw. P1 2026, Klasse B/F, explorativ.
- Pro Startdatum: Evaluation (bis zu 3 Versuche nacheinander) → Funded → Auszahlungen bis zum Horizont (Kalendertage ab Kauf).
- Auszahlungseingang wird am Antragstag gebucht (Bearbeitungszeit undokumentiert, daher um einige Tage optimistisch).
- Beträge in USD je Konto, vor Evaluationsgebühr und vor Steuern.
- Die Gebühr ist nur hypothetisch: offizielle Preise sind ohne Login nicht einsehbar (lucidtrading.com liefert 403).

## Kernergebnisse: EVAL P0×3 → FUNDED P0×3

| Tag | Produkt/Variante | Slip | Starts | Eval bestanden | ≥ 1 Auszahlung | Funded verloren | Median USD | Mittel USD | 75 % | Anteil negativ bei 150 USD Gebühr |
|---|---|---|---|---|---|---|---|---|---|---|
| 60 | Flex (beide Basen) | 1 | 129 | 59 | 10 | 0 | 0 | 39 | 0 | 0,92 |
| 60 | Pro (alle Varianten) | 1 | 129 | 63 | 0 | 0 | 0 | 0 | 0 | 1,00 |
| 90 | Flex Gesamtgewinn | 1 | 109 | 79 | 37 | 0 | 0 | 222 | 505 | 0,66 |
| 90 | Flex Gesamtgewinn | 2 | 109 | 79 | 31 | 1 | 0 | 145 | 497 | 0,72 |
| 90 | Pro mit Grenzen | 1 | 109 | 79 | 3 | 0 | 0 | 28 | 0 | 0,97 |
| 120 | Flex Gesamtgewinn | 1 | 87 | 70 | 60 | 0 | **505** | **689** | 940 | 0,31 |
| 120 | Flex Zyklus | 1 | 87 | 70 | 60 | 0 | 505 | 654 | 940 | 0,31 |
| 120 | Flex Gesamtgewinn | 2 | 87 | 70 | 60 | **17** | 497 | 532 | 497 | 0,31 |
| 120 | Pro mit Grenzen | 1 | 87 | 77 | 26 | 0 | 0 | 487 | 1.304 | 0,70 |
| 120 | Pro Consistency auf Kontogewinn | 1 | 87 | 77 | 26 | 0 | 0 | 828 | 1.724 | 0,70 |
| 120 | Pro mit Grenzen | 2 | 87 | 77 | 22 | 0 | 0 | 368 | 534 | 0,75 |

**Zum Vergleich P1×3 → P1×3 (Short-only, Shadow), Tag 120, Flex, 1 Tick:** 87/87 bestanden, 65 mit Auszahlung, Median 1.026, Mittel 1.300 USD.

## Lesart

1. Ab Kauf vergehen bis zur ersten Auszahlung typischerweise mehr als 60 Tage: Evaluation im Median 48 Tage, danach 5 qualifizierende Tage. Bis Tag 60 erhält fast kein Konto etwas.
2. Erst ab Tag 120 erhält das typische Konto (Median) bei LucidFlex etwa **500 USD**. Das entspricht einer ersten Auszahlung mit Mindestbetrag. Mehr ist es nicht.
3. LucidPro zahlt bei P0 bis Tag 120 im Median **nichts**. Die Consistency-Regel je Zyklus und der Puffer bis 52.100 binden das Konto zu lange.
4. Bei 2 Ticks verlieren 17 von 87 Flex-Funded-Konten bis Tag 120 das Konto: Die Kombination aus EOD-Trailing und gesperrtem MLL nach der ersten Auszahlung ist empfindlich gegenüber Slippage.
5. Der Median-Monat (Konto-Monate inkl. Nullmonate) liegt in **jeder** Variante bei 0 USD. Auszahlungen sind seltene Einzelereignisse.
6. Die Auszahlungen beruhen auf nur 8 verschiedenen Auszahlungstagen (Flex 120, 1 Tick). Die 60 „Konten mit Auszahlung“ sind stark voneinander abhängig.

## Nicht modellierbar

- 180 und 365 Tage: **NICHT BELASTBAR SCHÄTZBAR**. Es gibt nur 231 Markttage 2026 und keine unabhängigen Folgedaten.
- Bearbeitungszeit der Auszahlung, Steuer, mögliche Regeländerungen durch Lucid.
