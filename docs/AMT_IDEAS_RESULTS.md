# Neue Eval-Mechanismen M1–M3 – Ergebnisse (13.12.2026)

Der Lauf heißt `e60-20261213-001741`. Register und Konfiguration liegen eingefroren im Laufordner (`register.frozen.md`, `amt.frozen.json`). Regeln: [AMT_IDEAS_REGISTER.md](AMT_IDEAS_REGISTER.md).

**Ergebnis: alle drei verworfen. B/R0 bleibt** und läuft unverändert im Demo-Betrieb. Nach dem Lauf wurde keine Schwelle verändert.

## Kontrollen
| Prüfung | Ergebnis |
|---|---|
| Kein Zukunftswissen (Signal identisch mit Kerzen nur bis zur Signalkerze) | 9 243 von 9 243 |
| Gleiche Datenbasis, dieselben 165 Starts, Tag-30-Kontrolle A/R0 und B/R0 bei 1 und 2 Ticks (E60) | alle bestanden |
| NY-Sessions ohne Londoner Footprint (M1 dort ohne Signal) | 3 |

## Stufe 1 (1 MNQ, R2T30, Gebühr laut Konfiguration)
| Konfiguration | Trades (1 Tick) | Netto 1 / 2 Ticks | je Trade 1 Tick | Netto ohne die 3 besten Tage (1 Tick) | vor / ab 01.08. (1 Tick) | positive Monate |
|---|---|---|---|---|---|---|
| **M1a** London-Inventar | **0** | – | – | – | – | – |
| M1b / M1c | 0 / 0 | – | – | – | – | – |
| **M2a** VWAP-Band-Rückkehr | 739 | **−2 251 / −2 779** | −3,05 | −2 905 | −1 016 / −1 235 | 2 von 11 |
| M2b (ohne Delta) | 846 | −1 849 / −2 606 | −2,18 | −2 501 | −747 / −1 102 | 3 von 11 |
| M2c (Kontrolle ohne Volumen) | 869 | −1 517 / −2 230 | −1,75 | −2 188 | −342 / −1 175 | 3 von 11 |
| **M3a** POC-Wanderung | 487 | **−3 319 / −3 701** | −6,81 | −3 689 | −1 899 / −1 420 | 1 von 11 |
| M3b (ohne Delta) | 563 | −2 903 / −2 932 | −5,16 | −3 356 | −1 476 / −1 428 | 1 von 11 |
| M3c (Kontrolle: Preis + Mittelwert) | 1 040 | −3 824 / −4 455 | −3,68 | −4 401 | −3 107 / −718 | 2 von 11 |

**Bedeutung:**
- **M1 ist mit den festgelegten Regeln nicht auswertbar.**
  - Es gab 58 Rohsignale (M1a), dazu 214 in der Kontrolle.
  - Alle hatten einen Stop von mehr als 25 Punkten. Der Stop liegt am Sessionhoch bzw. -tief seit der Eröffnung, und die gemeinsame R-Grenze schließt solche Signale aus.
  - Eine Variante mit engerem Stop wäre ein **neues, nachträgliches** Register. Sie wurde nicht gerechnet.
- **M2** verliert, und zwar stärker als seine eigene Kontrolle ohne Volumen. Die Delta-Bedingung macht es schlechter, nicht besser.
- **M3** verliert ebenfalls. Je Trade ist es schlechter als die Kontrolle, insgesamt etwas weniger schlecht, weil es weniger Trades gibt.
- Das Stufe-1-Gate besteht keine Idee.

## Stufe 2 (gemeinsames Konto, 3 MNQ fest, 165 Starts, alle Starts)
Gerechnet wurde trotzdem, damit alles offen liegt. Verwertbar ist Stufe 2 nicht, weil Stufe 1 nicht bestanden ist.

| Modell | Pässe Tag 30 (1 / 2 Ticks) | Pässe Tag 60 (1 / 2 Ticks) | verloren Tag 60 | zuletzt risikoblockiert Tag 60 | erste Auszahlung (1 Tick) |
|---|---|---|---|---|---|
| **B/R0 (Referenz)** | 15 / 15 | **81 / 73** | 0 / 0 | 1 / 4 | 40 von 40 beobachtbar |
| M1 / M2 / M3 allein | 0 | 0 | 0–11 | bis 69 | – |
| B/R0 + M1 | 15 / 15 | 81 / 73 | 0 / 0 | 1 / 4 | identisch, weil M1 ohne Trade ist |
| B/R0 + M2 | **34 / 32** | 61 / 59 | 10 / 11 | 51 / 50 | 18 von 38 (6 vorher verloren) |
| B/R0 + M3 | 13 / 13 | 59 / 55 | 7 / 0 | 55 / 60 | 24 von 37 |

- B/R0 + M2 besteht bis Tag 30 öfter (34 statt 15). Bis Tag 60 sind es aber 20 Pässe weniger.
  - Dazu kommen 10 verlorene und 51 blockierte Konten.
  - Die Zusatzpässe an Tag 30 stammen von nur 4 Markttagen.
- Ziel „bessere Eval-Ergebnisse in 30–60 Tagen“: **nicht erreicht**.

## Was das nicht sagt
- Es sind nur drei Formulierungen auf 448 bekannten Session-Tagen, ohne Holdout. Daraus folgt nicht, dass Auktionstheorie allgemein nicht funktioniert.
- Echtes Overnight-Inventar ließ sich nicht testen, weil es keine Overnight-Daten gibt. Das ändert sich erst mit dem Tick-Recorder ([NASDAQ_FULLDAY_TICKS.md](NASDAQ_FULLDAY_TICKS.md)).
- Nicht gerechnet wurden LucidPro und 3 Ticks. Bei verworfener Stufe 1 entfallen sie.
