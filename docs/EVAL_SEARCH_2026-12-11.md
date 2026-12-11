# Gezielte Eval-Strategiesuche (Teil 6) – Status 11.12.2026

**Ergebnis: B/R0 bleibt.**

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
