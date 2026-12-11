# Eval30 – Ergebnis (Lauf `e30-20261210-192233`)

Regeln vorab: [LUCID_EVAL30_FREEZE.md](LUCID_EVAL30_FREEZE.md). Erster Lauf `e30-20261210-191749` mit identischen Kennzahlen (der zweite speichert
zusätzlich Verlusttag und Tagesballung). Dashboard: `/backtesting?view=results&e30=e30-20261210-192233`. Nur Simulation auf Entwicklungsdaten.

## Kontrolle

| Prüfung | erwartet | ist |
|---|---|---|
| V1 Originallauf (1 MNQ, 0,39 USD/Seite, 1 Tick, ohne Konto) | 142 / +3.880,74 | 142 / +3.880,74 ✓ |
| nur Gebühr 0,50 USD/Seite (−142 × 2 × 0,11) | +3.849,50 | +3.849,50 ✓ |
| Einzelsimulation + eine Position = Sequenzlauf | 142 / +3.849,50 | ✓ |
| 3 MNQ fortlaufend ohne Kontoregeln | +11.548,50 | ✓ |

Abweichung zur 30-Tage-Kontorechnung:
- Jedes Fenster sieht nur seine eigenen Trades bis zum Bestehen oder bis Tag 30 (A/R0 im Mittel 13,5 Trades je Fenster). Netto je Fenster im Median +1.036,50 USD.
- Nach dem Bestehen gibt es keine Einstiege mehr; über alle Fenster entfielen dadurch 13 Signale.
- 71 Signale verfielen bei offener Position; die Regel gilt im Originallauf genauso.
- Bei A/R0 griffen weder DLL noch Konto-Veto.

## LucidFlex 50K (primär) – 165 vollständig beobachtbare Starts

66 von 231 Starts sind nicht vollständig beobachtbar: 21 wegen Datenende, 45 wegen einer NY-Datenlücke im Fenster.

| Kombination | ≤T7 | ≤T14 | ≤T21 | ≤T30 | verloren | offen | blockiert | Median Tage bis Pass (nur bestandene) | Netto/Fenster (Median) | Max-DD Median / Max | Ziel ohne Consistency |
|---|---|---|---|---|---|---|---|---|---|---|---|
| A/R0 V1 · 3 MNQ | 0 | 0 | 2 | **9** | 0 | 156 | 0 | 28 | +1.036,50 | 676,50 / 1.617,00 | 2 |
| A/R1 V1 · 300 USD | 0 | 0 | 3 | 16 | 0 | 122 | 27 | 27 | +841,50 | 867,00 / 1.984,50 | 0 |
| A/R2 V1 · 450 USD | 0 | 6 | 17 | 40 | **17** | 87 | 21 | 22,5 | +807,00 | 1.266,00 / 2.003,50 | 29 |
| B/R0 V1+OIP-P · 3 MNQ | 0 | 0 | 10 | **15** | 0 | 150 | 0 | 20 | +1.036,50 | 834,00 / 1.647,00 | 21 |
| B/R1 V1+OIP-P · 300 USD | 0 | 0 | 2 | 28 | 0 | 108 | 29 | 26 | +977,00 | 895,00 / 1.991,50 | 10 |
| B/R2 V1+OIP-P · 450 USD | 0 | 5 | 22 | 47 | 0 | 76 | 42 | 22 | +1.236,00 | 1.332,00 / 1.997,00 | 18 |

- Unklare Intrabar-Reihenfolge: 0 Kandidaten mit Stop und Ziel in derselben Minute. In keinem Fenster weicht der günstigste vom ungünstigsten Ausgang ab.
- DLL-Sperrtage gibt es bei 1 Tick keine; bei 2 Ticks 2 (A/R2) bzw. 8 (B/R2).
- **„Blockiert“ bedeutet hier ausschließlich: Verlustpuffer erschöpft.** Das Konto stand 7–19 USD über der MLL; das persönliche Budget war nie der Grund.

### Paarung gegen A/R0 (gleiche Starts): + Pässe · + verloren · + blockiert

| Kombination | 1 Tick | 2 Ticks | Ballung der zusätzlichen Pässe (1 Tick) | zusätzliche Verluste am Markttag |
|---|---|---|---|---|
| A/R1 | +10 · 0 · 27 | +4 · 0 · 27 | 90 % auf 26.08., 20.10., 15.07. | – |
| A/R2 | +34 · 17 · 21 | +22 · 17 · 26 | 79 % auf 26.08., 20.07., 13.01. | alle 17 am 08.10. |
| **B/R0** | **+6 · 0 · 0** | **+6 · 0 · 0** | **100 % auf 20.10. (4) und 31.07. (2)** | – |
| B/R1 | +22 · 0 · 29 | +18 · 18 · 14 | 91 % auf 31.07., 26.08., 15.07. | 2 Ticks: 16 am 09.10., 2 am 14.05. |
| B/R2 | +42 · 0 · 42 | +34 · 18 · 25 | 95 % auf 31.07., 15.07., 26.08. | 2 Ticks: alle 18 am 09.10. |

Es gibt keine Rückwärtsübergänge („vorher bestanden, jetzt verloren“ = 0). Die zusätzlichen Verluste sind alle „vorher offen, jetzt verloren“.
Auch die 9 Pässe von A/R0 beruhen auf zwei Markttagen (26.10. und 10.11.).

**Warum R2 trotz Größenregel Konten verliert:** Die Größe wird am Signalkurs so gewählt, dass sie knapp unter dem Restpuffer bleibt. Beispiel 08.10.:
- 8 MNQ, geplant 392 USD bei 396,50 USD Puffer;
- der Fill (nächstes Open) lag 3 Ticks schlechter, der Verlust betrug 400 USD;
- damit war die MLL **sicher** verletzt.

Bei 2 Ticks Slippage kippen auf diese Weise auch B/R1 und B/R2. Das ist die festgelegte Regel, kein Rechenfehler. Den Puffer voll zu nutzen, lässt keinen Raum für den Fill.

## LucidPro 50K (separater Vergleich, keine Kaufempfehlung)

| Kombination | ≤T30 (1 Tick) | verloren | blockiert | ≤T30 (2 Ticks) | gegen A/R0 1 Tick / 2 Ticks |
|---|---|---|---|---|---|
| A/R0 | 11 | 0 | 0 | 11 | – |
| A/R2 | 50 | 17 | 21 | 35 | +42·17·21 / +27·17·26 |
| B/R0 | 32 | 0 | 0 | 29 | +21·0·0 / +18·0·0 |
| B/R2 | 55 | 0 | 42 | 44 | +46·0·42 / +36·18·25 |

Ohne Consistency besteht Pro häufiger. Die Ballung ist gleich: Bei B/R0 Pro beruhen alle 21 zusätzlichen Pässe auf 31.07. (15) und 20.10. (6).

## Funded / erste Auszahlung (60 Kalendertage, nur spätere Daten)

| Flex | bestanden | beobachtbar | Auszahlung erreicht | vorher verloren | offen |
|---|---|---|---|---|---|
| A/R0 | 9 | **0** | – | – | – |
| B/R0 | 15 | 2 | 2 (beide am 19.08.) | 0 | 0 |
| A/R2 | 40 | 26 | 12 | **14** | 0 |
| B/R2 | 47 | 40 | 30 (7 verschiedene Tage) | 0 | 10 |

- **A/R0 und B/R0: Auszahlungen nicht beurteilbar.** Die Pässe liegen im Oktober und November; danach fehlen die Daten.
- Bei Pro verloren 20 von 36 beobachtbaren A/R2-Konten vor der ersten Auszahlung.
- B/R0 Pro: 15 beobachtbar, 0 Auszahlungen, weil 40 % Consistency je Zyklus gilt und der Puffer bei 52.100 liegt.

## Antwort

Gegen V1 mit 3 MNQ brachte **B/R0** auf identischen 30-Tage-Fenstern **6 zusätzliche Pässe und 0 zusätzliche Kontoverluste**. Bei 2 Ticks Slippage
waren es **6 und 0**. Der größte Teil des Unterschieds kam von **einzelnen Markttagen**: 20.10. und 31.07., an denen OIP-P an V1-freien Tagen
den entscheidenden Trade lieferte.

Zielkonflikt der größeren Positionen:
- **B/R2** bringt +42 Pässe ohne Kontoverlust, aber 42 Fenster mit erschöpftem Puffer. Bei 2 Ticks werden daraus 18 Kontoverluste.
- **A/R2** verliert 17 Konten am selben Tag.

Kandidat für weitere Beobachtung nach der vorab festgelegten Regel: **B/R0**. Er ist kein Sieger, sondern eine Beobachtung mit einer Basis von zwei Markttagen.

## Einschränkungen

- 13 von 231 Börsentagen ohne NY-Vortagsprofil (kein V1-Level).
- 6 NY-Datenlücken.
- OIP-P an 6 Sessions wegen Daten gesperrt.
- Überlappende Fenster sind nicht unabhängig.
- Alle 448 Sessions sind Entwicklungsdaten (kein Holdout, kein Einkommensversprechen).
