# NEXUS-Kern Stressauswertung (NEXUS-CORE-1.0-STRESS) – Protokoll

Eingefroren vor dem ersten Ergebnis. Code: `research/nexus/nexus_core_stress.py`, Tests: `test_nexus_core_stress.py`.

## Zweck

Die Auswertung ist rein beschreibend und beantwortet Fragen 20–26 des Astra-Berichts zu Direktive 08.
Das Gate-Urteil von NEXUS-CORE-1.0 bleibt unverändert: KOMBI-FULL ist VERWORFEN, weil die Bedingung „ohne die 10 besten Tage > 0“ verfehlt wurde.
Diese Auswertung kann das Urteil weder ändern noch umgehen.

## Verfahren

Die KOMBI-FULL-Signale werden mit dem eingefrorenen Kern neu berechnet: identischer Code, identischer Kontext, gleiche DEV-Tage.
Danach werden sie unter festen Varianten ausgeführt.

| Variante | Schlupf je Seite | Latenz |
|---|---|---|
| base | 1 Tick | 100 ms (entspricht dem Kernlauf) |
| slip2, slip3, slip5 | 2, 3 bzw. 5 Ticks | 100 ms |
| lat250, lat500, lat1000, lat2000 | 1 Tick | 250, 500, 1000 bzw. 2000 ms |

Die Gebühr beträgt 0,50 USD je Seite (aus `config/`).

Je Variante werden ausgewiesen:
- Trades, netto, Profitfaktor (PF), netto je Trade;
- netto ohne die besten 5 bzw. 10 Tage;
- maximaler Drawdown auf Tagesbasis.

Struktur der Basisvariante:
- Tageszeit (Stunde des Entscheidungszeitpunkts);
- Richtung;
- Jahr;
- Volatilitätsregime (D20-Terzile über die DEV-Tage; eine Rückschau, nur beschreibend);
- Q-Bereich;
- Ausstiegsgrund.

## Register

- `check_use` (DEV, development) und beide Locks werden vor dem Lauf geprüft.
- Ein Eintrag `NEXUS/CORE1-STRESS/KOMBI-FULL`.
- Kein neuer Primärtest, kein Gate.
