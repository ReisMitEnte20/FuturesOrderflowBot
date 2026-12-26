# NEXUS-Kern (NEXUS-CORE-1.0) – Ergebnis auf DEV

Protokoll: `NEXUS_KERN_PROTOKOLL.md` (Lock `locks/NEXUS_KERN.lock.json`, eingefroren vor dem Lauf, Commit ca32b0da).

Datengrundlage:
- 852 regulär gehandelte DEV-Tage (2021-01-04 bis 2024-06-28) mit MNQ und ES.
- An 241 Tagen hat der Tagesfilter L1 bewusst nicht gehandelt.

Register: 15 Einträge `NEXUS/CORE1/*` (Zweck development).

## Urteil

**KOMBI-FULL: VERWORFEN.** Acht von neun Gate-Bedingungen sind erfüllt. Verfehlt ist die Bedingung „netto > 0 ohne die 10 besten Tage“: −195,50 USD.

Laut Protokoll wird nicht nachjustiert. Eine neue Version würde als neuer Versuch zählen.
Das Ergebnis ist knapp und an wenige Tage gebunden. Dasselbe Muster beschreibt `WHY_STRATEGIES_FAILED.md` für frühere Kandidaten.

## Primärtest KOMBI-FULL (N1 ∪ N2, eine Position)

| Kennzahl | Wert |
|---|---|
| Trades / aktive Tage | 140 / 122 (0,16 Trades je DEV-Tag) |
| netto gesamt | +1.313,00 USD |
| netto je Trade | +9,38 USD (brutto nach Schlupf +10,38 USD; Gebühr 1,00 USD) |
| mittleres R | +0,19 R |
| Profitfaktor | 1,51 |
| Trefferquote | 43,6 % (Stop 79, Ziel 55, Zeit 6) |
| Bootstrap p (einseitig, Tage) | 0,024 |
| DEV-A 2021–2022 | 73 Trades, +1.112,50 USD, PF 1,92 |
| DEV-B 2023–2024H1 | 67 Trades, +200,50 USD, PF 1,15 |
| Jahre | 2021 +140,50 · 2022 +972,00 · 2023 +166,50 · 2024H1 +34,00 |
| ohne die 10 besten Tage | **−195,50 USD** (Gate verfehlt) |
| Zufallsrichtung (20 Seeds) | Mittel +35,65 USD, keiner ≥ echtes Netto (p = 0,00) |
| Zeit-Placebo (+30–90 min) | Mittel +187,00 USD auf ≈ 98 Trades |
| Kostenstress (2× Gebühr, 2 Ticks Schlupf) | +1.143,00 USD |
| Latenz 500 ms | +1.367,00 USD |

Einordnung:
- Der Vorteil konzentriert sich auf 2022. Das war ein Jahr mit hoher Volatilität und Abwärtstrend.
- In DEV-B ist der Profitfaktor nur noch 1,15.
- Die Zufallsrichtung schlägt das echte Ergebnis nie. Der Richtungsanteil ist also nicht null.
- Aber das Zeit-Placebo (gleiche Richtung, 30–90 min später) ist ebenfalls positiv. Ein Teil des Ergebnisses ist Tagesrichtung, nicht Einstiegs-Timing.

## Bestandteile (sekundär, beschreibend)

| Konfiguration | Trades | netto USD | PF | mittleres R | Bemerkung |
|---|---|---|---|---|---|
| N1-FULL | 13 | +308,00 | 2,03 | +0,45 | unterpowert (Holm-p 0,15), ohne beste 10 Tage −299,50 |
| N2-FULL | 128 | +969,00 | 1,42 | +0,16 | DEV-B −12,00; ohne beste 10 Tage −370,50; Holm-p 0,09 |

## Ablation: Zusatznutzen der Ebenen

Tabelle: FULL minus Variante ohne Ebene, Summe der gepaarten Tagesdifferenzen in USD, 95-%-Bootstrap-KI.

| Ebene | KOMBI | N1 | N2 | Trades KOMBI (FULL → ohne) |
|---|---|---|---|---|
| L1 Tagesfilter | +155 [−465; +768] | −17 | +228 | 140 → 193 |
| L2 Tagesrichtung | +453 [−520; +1.477] | +476 | −24 | 140 → 247 |
| L4 Orderflow | −165 [−1.279; +781] | −51 | −101 | 140 → 203 |
| L5 Veto | +422 [−703; +1.509] | +44 | +395 | 140 → 241 |

- Kein Ebenen-Effekt ist belegt: Alle KI enthalten 0.
- L1, L2 und L5 zeigen in die erwartete Richtung.
- Der Orderflow-Filter (L4) verbessert das Ergebnis nicht. Er reduziert nur die Tradezahl. Das bestätigt die M1-Messung: Delta wirkt gleichzeitig, nicht vorhersagend.

## Stress und Struktur (NEXUS-CORE-1.0-STRESS, beschreibend)

Rahmen: Protokoll `NEXUS_KERN_STRESS_PROTOKOLL.md`, Lock `locks/NEXUS_KERN_STRESS.lock.json`.
Die Basisvariante reproduziert den Kernlauf exakt (140 Trades, +1.313,00 USD).

| Variante | netto USD | PF | ohne beste 5 Tage | ohne beste 10 Tage | max. Drawdown (Tage) |
|---|---|---|---|---|---|
| Schlupf 1 Tick (Basis) | +1.313,00 | 1,51 | +421,50 | −195,50 | 338,00 |
| Schlupf 2 Ticks | +1.283,00 | 1,48 | +386,50 | −236,50 | 348,00 |
| Schlupf 3 Ticks | +1.068,50 | 1,38 | +167,00 | −462,00 | 362,00 |
| Schlupf 5 Ticks | +992,50 | 1,33 | +81,00 | −560,00 | 402,00 |
| Latenz 250 ms | +1.310,50 | 1,50 | +402,50 | −223,50 | 339,00 |
| Latenz 500 ms | +1.367,00 | 1,52 | +467,00 | −144,50 | 339,00 |
| Latenz 1.000 ms | +1.328,50 | 1,51 | +430,00 | −191,00 | 338,00 |
| Latenz 2.000 ms | +1.396,50 | 1,53 | +495,00 | −121,00 | 346,50 |

Schlupf: Die Wirkung ist kleiner als „2 Ticks je Trade“.
- Bei 2R-Zielen ab dem tatsächlichen Fill vergrößert ein schlechterer Fill das Ziel mit. Das ist eine Eigenschaft der vorab festgelegten Zielregel, keine Lücke.
- Stop-Ausstiege tragen den vollen Schlupf.

Latenz:
- Bei Haltezeiten bis 120 min ist das Ergebnis gegenüber Latenz unempfindlich.
- Ausführungstiming ist hier keine Ursache, weder für Gewinn noch für Verlust.

Struktur (Basis, 140 Trades):

| Merkmal | Verteilung |
|---|---|
| Tageszeit (Entscheidung) | 11–12 Uhr: 19 Trades, +194,50 · 12–13 Uhr: 34, +543,50 · 13–14 Uhr: 40, +736,00 · 14–15 Uhr: 47, **−161,00** · vor 11 Uhr keine Trades (L2 braucht zwei M15-Schlüsse ab 10:00) |
| Richtung | long 74, +233,50 · short 66, +1.079,50 |
| Volatilität (D20-Terzile) | niedrig 47, +122,50 · mittel 53, +357,00 · hoch 40, +833,50 |
| Q-Bereich | 0,8–1,0: 41, +885,00 · 1,0–1,3: 46, −46,00 · ≥ 1,3: 53, +474,00 (nicht monoton) |
| Ausstieg | Stop 79, −2.599,00 · Ziel 55, +3.669,00 · Zeit 6, +243,00 |

Lesart:
- Der Gewinn stammt aus Short-Trades, aus Tagen mit hoher Volatilität und aus 2022.
- Das passt zu einem Regime-Effekt (Abwärtstrend 2022), nicht zu einer stabilen Kante.
- Die Tageszeitverteilung ist eine Rückschau über 140 Trades und wird nicht als Filter verwendet (das wäre Selektion).
