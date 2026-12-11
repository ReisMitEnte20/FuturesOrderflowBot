# X30 – Variantenstudie LucidFlex 50K (Ergebnis)

Register (vor dem Lauf): [LUCID_X30_REGISTER.md](LUCID_X30_REGISTER.md) · Konfiguration `config/propfirms/lucid-x30.json` ·
Lauf `x30-20261210-225100` (13,5 s, Artefakte gitignored) · Dashboard `/backtesting?view=results&x30=x30-20261210-225100` (`&x30s=2` für 2 Ticks).
Nur Simulation auf gespeicherten 1m-Footprint-Daten, keine Orders, keine Verbindung zu Lucid oder einem Broker.

## Warum gab es mit „max. 450 USD je Trade“ einen Tag mit −1.148 USD?

450 USD begrenzt nur das **geplante** Risiko **eines** Trades. Es gab kein Tageslimit der Strategie, nur Lucids 1.200 USD.
B/R2 am 21.04.: drei V1-Stops (4 MNQ −408, 10 MNQ −420, 4 MNQ −320) = **−1.148 USD**. Ähnlich: 05.05. (−1.195), 17.08. (−1.192,50), 02.11. (−1.185).

## Neu: eigener Tagesstopp (`LtRisk.DayStopUsd`)

Vor jedem Einstieg wird die Größe so verkleinert, dass ein voller Stop (inkl. Kosten) den Tag nicht unter −Tagesstopp bringt;
passt nicht einmal 1 Kontrakt, wird das Signal mit `PERSONAL_DAY_STOP` gesperrt. Gewinne des Tages vergrößern das Budget.

B/R2 (V1 + OIP-P, ≤ 450 USD), 30 Tage, alle 165 Starts – bestanden / verloren / festgefahren:

| Tagesstopp | 1 Tick | 2 Ticks | größter Tagesverlust (1 Tick) | 21.04. |
|---|---|---|---|---|
| keiner (bisher) | 47 / 0 / 42 | 39 / 18 / 25 | −1.195,00 | −1.148 |
| 450 USD | 41 / 12 / 23 | 28 / 30 / 5 | −495,00 | −450 |
| **600 USD** | **48 / 0 / 28** | **34 / 0 / 28** | **−605,00** | −576 |
| 900 USD | 49 / 0 / 43 | 36 / 18 / 25 | −895,50 | −828 |

600 USD nimmt bei 2 Ticks alle 18 verlorenen Konten weg und senkt festgefahrene Konten, ohne Pässe zu kosten (1 Tick). 450 USD ist zu eng (sperrt 413 Signale).

## Variantengitter (120) und vorab festgelegte Auswahl

A/B × Ausstieg E0 (2R bis Schluss) / E1 (Trailing ab +1R) / E2 (2R max. 30 min) × Größe F3/F5/R300/R450/R600 × Tagesstopp D0/D450/D600/D900.
Auswahl nur auf Entwicklungsfenstern (Ende ≤ 31.07., 87 Starts), Score = Pässe − 3 × verloren − festgefahren (Mittel 1/2 Ticks).

- Gewählt: **A-E0-R450-D600** (V1 · Ziel 2R · ≤ 450 USD · Tagesstopp 600), Score 10.
- Prüfung (Start ab 01.08., 57 Starts, 30 Tage):
  - 1 Tick: **19** bestanden (B/R0 13, B/R2 17), 0 verloren, 14 festgefahren (B/R2 21).
  - 2 Ticks: **7** bestanden gegenüber 13 bei B/R0 → Kriterium „mehr Pässe als B/R0“ verfehlt.
- **Entscheidung: kein Kandidat.** Der Vorteil hängt an 1 Tick Slippage.

## Was bringt jede Stellschraube? (Mittel über alle Varianten, alle Starts, 30 Tage)

| Stellschraube | Pässe / verloren (1 Tick) | Pässe / verloren (2 Ticks) |
|---|---|---|
| Ziel 2R (E0) | 30,8 / 3,0 | 24,7 / 8,4 |
| Trailing ab +1R (E1) | 31,2 / 4,6 | 29,3 / 5,9 |
| 2R max. 30 min (E2) | 28,4 / 3,3 | 30,5 / 6,9 |

Größe (1 Tick, Pässe / verloren / festgefahren): 3 MNQ 13 / 0 / 2,5 · 5 MNQ 28,2 / 0,8 / 16,7 · ≤ 300 USD 26 / 0,6 / 17,3 · ≤ 450 USD 40,2 / 6,8 / 26,9 · ≤ 600 USD 43,4 / 9,8 / 30,8.
Mehr Größe = mehr Pässe, aber überproportional mehr verlorene/festgefahrene Konten. Trailing hilft nur bei höherer Slippage etwas.

## 14 Tage

Pässe in 14 Tagen gibt es nur mit großer Größe und sie sind zwischen den Zeiträumen instabil:
A-E0-R600-D900 Entwicklung 22, Prüfung 2; A-E0-F5-D600 Entwicklung 1, Prüfung 9 (0 verloren). Bei 120 Varianten ist das erwartbares Rauschen.

## Grenzen

- 120 Varianten auf denselben ~8 Monaten → Überanpassung wahrscheinlich; deshalb zählt nur die Prüfung ab 01.08.
- Starts überlappen sich; keine unabhängigen Versuche. Offene Verluste intraday bei Lucid nicht dokumentiert → als sicher behandelt (OpenSure).
- Keine neuen Indikatoren: H14 (4 Ideen, 12 Konfigurationen) brachte keine freigegebene Idee.
- Funded-Auszahlungen nach 09.09. nicht beobachtbar (Datenende).
