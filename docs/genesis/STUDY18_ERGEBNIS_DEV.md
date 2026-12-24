# Studie 18 — Ergebnis auf DEV (Limit-Einstieg am POI, Orderflow-Management, Walk-Forward)

Protokoll: `STUDY18_PROTOKOLL.md` (STUDY18-v1, Commit `bb32571b`, vor dem Lauf eingefroren). 886 DEV-Tage, 13.477 POI-Ereignisse, 27.006 Schatten-Ereignisse. Register: 100 → 101.

## Ergebnis: nicht bestanden, keine Variante zulässig

- In keinem der 3 Folds erfüllte eine der rund 15.500–15.800 bewerteten Varianten die Trainings-Hürde (Trades ≥ 50/Jahr, PF ≥ 1,10, Netto > 0).
- Es gibt deshalb keine OOS-Trades, und alle Gate-Punkte sind nicht erfüllt.

## Beschreibend (ohne Filter, ganze DEV)

| Kombination | Trades | Netto (USD) | PF | Schatten-PF |
|---|---|---|---|---|
| beste: off1, s10, NONE, R3 | 5.834 | −12.813 | 0,56 | 0,64 |
| schlechteste: s6, R1 (alle Management-Arten gleich) | 6.528 | −12.257 | 0,31 | 0,34 |
| Median über alle 48 | – | – | 0,45 | 0,50 |

**Befund:**

- Eine Limit-Order, die erst beim **Durchhandeln** gefüllt wird, ist stark adversely selected: Wird sie gefüllt, läuft der Preis meist weiter. Bei s6/R1 liegt die Trefferquote bei etwa 37 %, statt rund 50 % bei einem Zufallsweg.
- **An echten POIs ist das stärker als an Schatten-Niveaus.** Durchbrüche echter Levels setzen sich also eher fort; ein Abprall ist dort nicht häufiger.
- Das Orderflow-Management (Absorption/Aggression) ändert kaum etwas.

## Grenzen

- Die Fill-Regel „Durchhandeln“ ist bewusst pessimistisch: Fills bei bloßer Berührung (oft die Abpraller) werden nicht gezählt.
- Ohne Orderbuch/Queue-Daten lässt sich die Wahrheit zwischen „Berührung“ (optimistisch) und „Durchhandeln“ (pessimistisch) nicht bestimmen.
- Limit-Scalping an Levels ist mit diesen Daten also **nicht entscheidbar**. Gezeigt ist nur, dass es unter der vorsichtigen Annahme klar verliert.
