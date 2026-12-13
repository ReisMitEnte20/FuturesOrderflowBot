# Gezielte Eval-Strategiesuche – Status 13.12.2026

**Ergebnis: B/R0 bleibt.**

**Nachtrag 13.12.2026:** Drei neue Mechanismen wurden vorregistriert und gerechnet ([Register](AMT_IDEAS_REGISTER.md), [Ergebnisse](AMT_IDEAS_RESULTS.md), Lauf `e60-20261213-001741`):
- M1 London-Inventar-Korrektur
- M2 Rückkehr ins adaptive VWAP-Band
- M3 POC-Wanderung

Alle drei sind verworfen:
- M1 ist nicht auswertbar, weil alle Stops über 25 Punkte lagen.
- M2 und M3 sind bei 1 und 2 Ticks negativ und nicht besser als ihre Kontrollen.
- Im Konto bringt keines bis Tag 60 mehr Pässe als B/R0.

Der folgende Text ist der Stand vom 11.12.

- Eine neue Suche wurde in diesem Auftrag **nicht durchgeführt**.
- Es gibt keine vorregistrierten Mechanismen, keinen PnL-Lauf und keinen Vergleich gegen A/R0 und B/R0.
- Der Grund ist die Reihenfolge des Auftrags: Zuerst sollte die bestehende Strategie im ATAS-Demo nutzbar werden (Teile 1–3). Der Rechenlauf der Suche wurde vor dem Start abgebrochen.

Damit gibt es keine Aussage, dass ein anderer Mechanismus besser oder schlechter ist. Der Referenzstand bleibt [E60](LUCID_MONEY_RESULTS.md):
- B/R0: 81 Pässe bis Tag 60, davon 59 fair.
- A/R0: 60 Pässe bis Tag 60, davon 40 fair.

**Rahmen für einen späteren Lauf** (vor jedem PnL festzulegen):
- Höchstens 3 Mechanismen; zuerst 1 MNQ, dann ein Konto.
- Vergleich gegen A/R0 und B/R0 auf denselben 60-Tage-Fenstern, jeweils mit 1 und 2 Ticks Slippage.
- Annahme nur, wenn alle drei Bedingungen gelten: mehr Pässe als die bessere Referenz; nicht mehr Verluste oder Sperren; das Ergebnis hängt nicht an 1–2 Tagen.
- Auszuweisen: Paarwechsel, verschiedene Tage, Tempo bei Tag 14 / 21 / 30.
- LucidPro getrennt auswerten.
