# Funded-Cashflow A/B/C · LucidFlex vs. LucidPro – Ergebnis

Lauf `cfl-20261212-235836`. Registrierung: [LUCID_CASHFLOW_REGISTER.md](LUCID_CASHFLOW_REGISTER.md), eingefroren in `config/propfirms/lucid-cashflow.json`.

- **Strategie:** B/R0 unverändert (3 MNQ, Market).
- **Regeln:** am 13.12.2026 erneut gelesen.
- **Kontrolle:** Flex · gesamt · A · 1 Tick reproduziert den Funded-Teil von `mny-20261211-015000` bei **148 von 148 Konten** exakt (Auszahlungen und Verlusttage).
- **Art der Zahlen:** Alle Zahlungen sind modelliert und gelten pro Konto, an dich ausgezahlt nach 90 % Split, vor dem Eval-Kaufpreis.

**Datenbasis, ehrlich:**
- **Primär:** dieselben Funded-Starttage wie im Geldlauf. Das sind nur **15 verschiedene Tage** (28.07.–06.11.), entsprechend 148 Eval-Konten.
  - Davon sind bei Tag 30 / 60 / 90 nur 9 / 7 / 5 Tage beobachtbar, bei Tag 120 keiner.
  - Für Aussagen reicht das nicht.
- **Tragend:** die vorab registrierte Sensitivität „jeder Handelstag als Funded-Start“.
  - 231 Starts; bekannt sind 166 / 130 / 110 / 88 bei Tag 30 / 60 / 90 / 120.
  - Die Starts überlappen stark. Das sind keine unabhängigen Fälle.
- Die Strategie wurde auf genau diesen Daten entwickelt.

**Varianten:**
- **A:** sofort den Höchstbetrag.
- **B:** sofort nur 500 USD.
- **C:** Erst auszahlen, wenn danach 1.000 USD mehr Abstand zur Verlustgrenze bleiben, als der Vertrag verlangt (Flex ≥ 1.000, Pro ≥ 3.000).

## 1. Höchster modellierter Cashflow (Mittelwert pro Konto, 1 Tick, jeder Handelstag als Start)

| Plan | Tag 30 | Tag 60 | Tag 90 | Tag 120 |
|---|---|---|---|---|
| Flex, Lesart „gesamt“ | A 381 · C 332 · B 163 → **gleich A/C** | C 968 · A 961 · B 447 → **gleich A/C** | **C 1.730** · A 1.430 · B 700 | **C 2.481** · A 1.888 · B 895 |
| Flex, Lesart „zyklus“ | A 381 · C 332 · B 163 → **gleich A/C** | A 847 · C 837 · B 447 → **gleich A/C** | **C 1.375** · A 1.104 · B 700 | **C 1.757** · A 1.409 · B 895 |
| Pro | A 108 · C 65 · B 38 → gleich | **A 641** · B 211 · C 166 | **A 1.371** · C 785 · B 450 | **A 1.958** · C 1.401 · B 598 |

**Mediane bei Tag 120:**
- Flex gesamt: C 3.598, A 657, B 1.350.
- Pro: A 2.556, C 1.800, B 900.
- Weiterhin gilt bei Tag 30: Die Mehrheit hat noch 0 USD erhalten (Median 0 in allen Varianten).

## 2. Welche Variante erhält das Konto am längsten?

| | 1 Tick: nicht verloren bis Tag 120 | 2 Ticks: nicht verloren bis Tag 120 |
|---|---|---|
| Flex A | 88/88 | 80/88 |
| Flex B | 85/88 | 86/92 |
| Flex C | 88/88 | **85/88** |
| Pro A/B/C | **88/88** | **88/88** |

**Pro verliert in keiner Variante ein Konto.** Bei Flex mit 2 Ticks erhält C das Konto am längsten.

## 3. Wie viele schaffen die 2., 3. und weitere Auszahlungen? (bis Tag 120, 1 Tick, 88 bekannte Konten)

| | ≥ 1 | ≥ 2 | ≥ 3 | ≥ 4 |
|---|---|---|---|---|
| Flex A | 75 | 36 | 34 | 18 |
| Flex B | 75 | 48 | 46 | 18 |
| Flex C | 60 | 54 | 47 | 10 |
| Pro A | 58 | 54 | 7 | 0 |
| Pro B | 58 | 54 | 7 | 0 |
| Pro C | 58 | 14 | 0 | 0 |

## 4. Verbleibender Risikopuffer nach jeder Auszahlung

Puffer = Kontostand nach der Auszahlung − 50.100. Angegeben sind Median / Minimum (1 Tick, jeder Handelstag als Start, bis Tag 120).

| | nach 1. | nach 2. | nach 3. |
|---|---|---|---|
| Flex A | 672 / **412** | 1.344 / 781 | 1.402 / 1.083 |
| Flex B | 944 / 423 | 2.630 / 1.302 | 3.458 / 2.795 |
| Flex C | 1.099 / 1.006 | 1.527 / 1.080 | 1.449 / 1.150 |
| Pro A | 2.026 / 2.000 | 2.000 / 2.000 | 3.049 / 3.049 |
| Pro B | 3.483 / 2.894 | 4.155 / 3.306 | 6.523 / 6.370 |
| Pro C | 3.155 / 3.011 | 3.757 / 3.094 | – |

**Flex A** lässt nach der ersten Auszahlung im ungünstigsten Fall nur **412 USD** bis zur fixen Verlustgrenze. Die Grenze wird schon beim Antrag fixiert, und der Kontostand sinkt um die Auszahlung.

## 5. Verlorene Konten nach der ersten Auszahlung (bis Tag 120)

| | 1 Tick | 2 Ticks |
|---|---|---|
| Flex A | 0 | **8** |
| Flex B | 3 | 6 |
| Flex C | 0 | 3 |
| Pro A/B/C | 0 | 0 |

Alle Flex-Verluste passieren **nach** der ersten Auszahlung.

## 6. Flex gegen Pro

- **Pro zahlt später.** Bis Tag 30 haben bei Pro 15 von 166 Konten etwas beantragt, bei Flex 65. Grund: Pro braucht einen Kontostand von mindestens 52.600, Flex nur 5 Gewinntage und 1.000 USD Gewinn.
- **Bis Tag 120 ist Pro A mit Flex A gleichauf oder besser.** Pro A: 1.958 USD; Flex A gesamt 1.888, Flex A zyklus 1.409.
- **Pro behält das Konto immer.** Der Pflichtpuffer von 2.000 USD wirkt wie Variante C.
- **Flex C ist die stärkste Flex-Variante** ab Tag 90 und erreicht bei Tag 120 den höchsten Mittelwert aller Kombinationen (2.481). Das gilt aber nur unter der günstigeren Lesart „gesamt“.

## 7. Zwei Ticks Slippage (Tag 120, Mittelwert pro Konto)

| | 1 Tick | 2 Ticks | Verluste 2 Ticks |
|---|---|---|---|
| Flex A gesamt | 1.888 | 1.686 | 8 |
| Flex C gesamt | 2.481 | 2.151 | 3 |
| Flex C zyklus | 1.757 | 1.564 | 3 |
| Pro A | 1.958 | 1.866 | 0 |
| Pro C | 1.401 | 1.222 | 0 |

## 8. Zwei Lesarten der 2. Flex-Auszahlung

- Die 1. Auszahlung ist in beiden Lesarten gleich.
- Ab der 2. Auszahlung bringt „zyklus“ (nur Gewinn seit der letzten Auszahlung) bei Tag 120 etwa 25–30 % weniger als „gesamt“:
  - Flex A: 1.409 statt 1.888.
  - Flex C: 1.757 statt 2.481.
- Die Rangfolge der Varianten bleibt gleich.
- Eine offizielle Klärung liegt nicht vor. Die Frage an Lucid ist formuliert, aber **nicht gesendet**.

## Fazit in einfachen Worten

- **LucidFlex:** Erst Puffer aufbauen (C) bringt nach 3–4 Monaten am meisten und verliert die wenigsten Konten. Früh und maximal (A) ist nur in den ersten 60 Tagen gleichauf und kostet bei 2 Ticks die meisten Konten. Kleine Beträge (B) bringen am wenigsten.
- **LucidPro:** Früh und maximal (A) ist am besten. Der Pflichtpuffer schützt das Konto bereits; ein zusätzlicher Puffer (C) kostet nur Geld.
- **Allgemein:** In den ersten 30 Tagen bekommt die Mehrheit nichts, egal welche Variante. Wenige Funded-Starttage und überlappende Starts machen alle Beträge unsicher.
