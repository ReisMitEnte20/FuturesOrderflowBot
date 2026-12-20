# ALPHA IV – Einkommensprognose (Stand 2026-12-16)

> **Nachtrag Phase 2 (20.12.2026):** Die Prognose bleibt bei Median ca. 500 USD je Flex-Konto bis Tag 120 für P0 (1 T 505, 2 T 497, 3 T 489 USD; Funded-Verluste steigen auf 17 bzw. 42 von 70). Für P1 → P1 liegt sie bei ca. 1.000 USD (1 T 1.026, 3 T konservativ 924). Die einzige unabhängig prüfbare Komponente OIP-P ist auf 2023–2025 **nicht bestätigt** (H4-O01). Die Prognose bleibt daher eine 2026-spezifische Rückrechnung ohne unabhängige Bestätigung.

**Grundlage:** Geldsimulation aus `ALPHA4_FUNDED_RESULTS.md`. Einziger Kandidat mit Prop-Tauglichkeit ist weiterhin P0 (bzw. P1 als Shadow). ALPHA IV hat **keinen** neuen Kandidaten gefunden, der das ändert.
Alle Zahlen gelten je Konto (LucidFlex 50K, 3 MNQ), in USD vor Steuern, **ohne** Evaluationsgebühr (G, Preis offiziell nicht einsehbar).

## Szenarien je Konto ab Kauf der Evaluation

| Horizont | PESSIMISTISCH | BASIS | OPTIMISTISCH |
|---|---|---|---|
| 30 Tage | 0 − G | 0 − G | 0 − G |
| 60 Tage | 0 − G (92 % der Starts ohne Auszahlung) | 0 − G (Mittel 39) | Mittel 130 − G (P1) |
| 90 Tage | 0 − G (Pro: 97 % ohne Auszahlung) | Median 0, Mittel 222 − G | Median 0, Mittel 539 − G (P1) |
| 120 Tage | Median 0 − G (Pro), Mittel 368 − G (2 Ticks); 17 von 87 Flex-Konten bei 2 Ticks verloren | **Median 505 − G, Mittel 689 − G** (Flex, 1 Tick) | Median 1.026 − G, Mittel 1.300 − G (P1 Flex, 1 Tick) |
| 180 Tage | NICHT BELASTBAR SCHÄTZBAR | NICHT BELASTBAR SCHÄTZBAR | NICHT BELASTBAR SCHÄTZBAR |
| 365 Tage | NICHT BELASTBAR SCHÄTZBAR | NICHT BELASTBAR SCHÄTZBAR | NICHT BELASTBAR SCHÄTZBAR |

**Pro Monat:** Der Median-Monat ist in allen Szenarien **0 USD**. Der rechnerische Durchschnitt im BASIS-Szenario liegt bei etwa 170 USD je Konto und Monat (689 USD / 4 Monate, vor Gebühr). Er entsteht aus wenigen Auszahlungstagen.

## Warum die Zahlen eher zu hoch sind

1. **Kein Holdout:** P0 wurde auf genau den Sessions entwickelt und gefiltert, auf denen hier simuliert wird. Mit ≈ 18.500 Vorversuchen ist P0s Sharpe statistisch nicht vom besten Zufallstreffer zu unterscheiden (DSR 0,048).
2. **Wenige entscheidende Tage:** 59 Pässe auf 9 Markttagen und Auszahlungen auf 8 Tagen. Ein anderes Marktjahr kann diese Tage nicht enthalten.
3. **Auszahlungseingang** ist am Antragstag gebucht (optimistisch), und Gebühr G sowie Steuern fehlen.
4. **Forward-Beleg fehlt:** 0 auswertbare Forward-Tage (der Forward-Shadow-Lauf ist nicht konfiguriert).

## Ehrliche Kurzfassung

Ein belastbares Monatseinkommen lässt sich **nicht** prognostizieren. Am ehesten lässt sich mit diesen Daten sagen:
- Mit einer gekauften LucidFlex-Evaluation kann man nach etwa 4 Monaten mit etwa 50 % Wahrscheinlichkeit eine einzelne Auszahlung von ca. 500 USD erhalten. Das gilt nur, wenn 2027 sich wie 2026 verhält, was nicht belegt ist.
- Nach Abzug der Gebühr bleibt im Median ein Betrag in Höhe einer Gebühr bis etwa 350 USD.

Vor jeder Entscheidung über bezahlte Evaluationen braucht es Forward-Daten ab dem 14.12.2026 (siehe `ALPHA4_NEXT_STEPS.md`).
