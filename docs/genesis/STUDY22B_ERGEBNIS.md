# Studie 22B — Ergebnis (ORB-Basis ohne Filter, Robustheit 2019 / Stress 2020)

Protokoll: `STUDY22B_PROTOKOLL.md` (eingefroren STUDY22B-v1). Register-Einträge 105 (Y2019, robustness) und 106 (Y2020, stress).
Lauf am 25.12.2026: 418 Tage (2019-05-06..2020-12-31), davon 398 mit Kontext. Die ersten 20 Tage dienen nur dem Aufwärmen.
Rohbericht (lokal): `A:/FOB-Data/_state/research/study22b/study22b_report.json`.

## Ergebnis: Gate nicht bestanden, das DEV-Muster wiederholt sich nicht

**Hauptvariante OR15 / RET / S_VA / R2** (vorab festgelegt):

| | Wert |
|---|---|
| Trades | 224 |
| Netto S1G / S1 | **−876 / −965 USD** |
| PF S1G | 0,93 |
| 2019 (Teiljahr) / 2020 | +486 / −1.361 USD |
| Long / Short | −20 / −856 USD |
| Max. Drawdown | 1.903 USD |
| Zufallsrichtung p / Bootstrap p | 0,84 / 0,68 |

**Familie:** 12 von 24 Varianten positiv. Gefordert waren 15; die Hälfte entspricht dem Zufall.

## Einordnung

- **Kehrwert-Muster:** In DEV waren die Varianten mit Retest (RET) und weitem Stop am besten und die mit Aggression beim Bruch
  (AGR) am schlechtesten. In 2019/2020 ist es umgekehrt: Die vier besten sind AGR-Varianten, die meisten RET-Varianten
  verlieren. Ein solcher Rangwechsel zwischen Zeiträumen ist das typische Bild von Rauschen, nicht von einem stabilen Vorteil.
- **Kein Ausreißer-Effekt:** 2020 enthält den COVID-Crash, das erklärt den Befund aber nicht. Schon im Teiljahr 2019 liegen nur
  einige Varianten im Plus, und die Hauptvariante verliert 2020 auf beiden Seiten.
- **Gesamtbefund der ORB-Familie auf MNQ:** Mit diesen Regeln (OR15/OR30, Bruch/Retest/Aggression, POC- oder VA-Stop, R2/EOD/
  Schutzlevel, Kontext Tages-Trend/Vortags-VA/enge Range) ist kein robuster Vorteil nachweisbar. Die positive DEV-Tabelle war
  sehr wahrscheinlich ein Zeitraum-Effekt (Trendjahre 2022/2023). Die Familie wird geschlossen; VAL 2H2024 wird dafür nicht
  geöffnet.
- **Kosten sind nicht der Grund:** Bei rund 270 Ticks Stop und einem Trade pro Tag machen die Kosten nur etwa 1 % des Risikos
  aus. ORB scheitert an der Richtung, nicht an den Gebühren.
