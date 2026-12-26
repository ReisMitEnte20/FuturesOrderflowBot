# Studie 41 – Ergebnis (DEV): NQ–ES-Spread mit beiden Beinen

Protokoll `STUDY41_PROTOKOLL.md` und `STUDY41_PROTOKOLL_v2.md`, Lauf am 26.12.2026.

- **v1:** eingefroren um 06:04 UTC, Commit `2ab1a8f1`.
- **v2:** Fehlerbehebung vor jedem Ergebnis, eingefroren um 06:05 UTC, Commit `dfc5d623`.

## Kurz

**DEV-Gate nicht bestanden, VAL nicht geöffnet.** Der Spread kehrt zwar regelmäßig zurück, aber die Bewegung ist in Dollar viel kleiner als die Kosten von vier Füllungen.

| Einstieg \|z\| | Trades | USD/Tag | Tages-t | Halbjahre > 0 | Brutto NQ / ES (Ticks je Kontrakt) | Ausstieg am Ziel |
|---|---|---|---|---|---|---|
| **2,5 (Hypothese)** | 2.541 | −42,87 | −17,6 | 0 von 7 | +0,22 / +0,02 | 2.101 (83 %) |
| 2,0 (beschreibend) | 4.635 | −75,55 | −25,2 | 0 von 7 | +1,09 / −0,13 | 4.036 |
| 3,0 (beschreibend) | 914 | −20,81 | −10,0 | 0 von 7 | +2,75 / −0,62 | 678 |

- **Weitere Kennzahlen:** Median-Beta 1,235, mittlere Haltedauer 23–25 min, im Mittel etwa −14,6 USD je Paar-Trade.
- **Mit doppelten Kosten:** −75.844 USD bei z 2,5.
- **Register:** 3 Läufe (`development`, z 2,0 und 3,0 nur beschreibend).

## Einordnung

- **Die Rückkehr ist real, aber zu klein:** 83 % der Trades erreichen |z| < 0,5. Die 60-min-Streuung des Spreads ist aber nur wenige Ticks groß. Zwei Standardabweichungen Rückkehr ergeben weniger als 1 Tick je Bein, die Kosten von vier Füllungen liegen bei etwa 15 USD.
- **Höhere Schwellen helfen kaum:** Bei z 3,0 steigt das NQ-Brutto auf 2,75 Ticks, bleibt aber weit unter den Kosten.
- **Fazit:** Intraday-Paarhandel NQ/ES lohnt sich mit Marktorders für Privathändler nicht. Er wäre höchstens mit passiven Füllungen denkbar, und die lassen sich ohne Orderbuchdaten nicht ehrlich prüfen.
- Unabhängig davon wäre bei einer Prop-Firm das Hedging-Verbot zu prüfen.
