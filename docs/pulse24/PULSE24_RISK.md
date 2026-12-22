# PULSE 24 – Risiko

## Harte Grenzen (Konfiguration `config/strategies/pulse24.json`, Gate `Pulse24RiskGate`)

| Regel | Wert | Umsetzung |
|---|---|---|
| Kontrakte | 1 MNQ | fest, kein Pyramidisieren, kein Nachkaufen, kein Martingale |
| Positionen | max. 1 | Gate lehnt ab, solange eine Position offen ist |
| Einstiege je CME-Börsentag | 5 (Variante 3 explorativ) | Börsentag beginnt 17:00 CT; Zähler persistent (überlebt Neustart, Test) |
| Tagesverlustgrenze | 120 Ticks = 60 USD je MNQ | danach keine neuen Einstiege bis zum nächsten Börsentag |
| Pause nach Verlust | 15 min | ab Ausstieg |
| Wiedereinstieg gleiche Familie/Richtung | frühestens 10 min nach Ausstieg | verbrauchte Formation (S4 zusätzlich: jedes Level einmal je Tag) |
| Handelsschluss | keine Einstiege 15 min vorher, Flat 5 min vorher | Kalender inkl. Frühschluss/Halt |
| Kalender | außerhalb 2022-12-26 … 2027-12-31 geschlossen | fail-closed; unbestätigte Termine (verified=false) vor Live-Nutzung prüfen |
| Orders | **keine** | `orderPermission: false`; Lab bricht ab, wenn `true` |

## Risiko aus den Ergebnissen (DEV, 1 MNQ)

- Max. Drawdown je Familie 1.909–3.632 USD über 18 Monate bei durchgehend negativem Erwartungswert. Monte Carlo (250 Tage): Verlustwahrscheinlichkeit 99–100 %.
- Schlimmster Börsentag −64 bis −100 USD (Tagesgrenze + laufender Trade). Längste Verlustserie 9–14 Trades.
- Kostenempfindlichkeit: je zusätzlichem Tick Slippage −1.300 bis −1.700 USD je 1.500–1.900 Trades.

## Offene Risiken

- NQ-Proxy statt MNQ; echte MNQ-Fills sind eher schlechter.
- Bid/Ask fehlt in allen Forschungsdaten. Der Signalpreis ist nicht der erwartete Fill; die Simulation rechnet deshalb immer mit Fill = Open + Slippage.
- Feiertagstermine 2027 und 24.12.2026 sind nur nach Regel/indirekt belegt (`verified: false`).
- Thanksgiving 2025: CME-Globex-Ausfall (Datenlücke) – in den Daten nur über fehlende Bars sichtbar.
