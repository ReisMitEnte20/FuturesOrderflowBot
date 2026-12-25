# GENESIS Studie 27 – Ergebnis DEV (durchgefallen)

Protokoll: [STUDY27_PROTOKOLL.md](STUDY27_PROTOKOLL.md) (eingefroren als STUDY27-v1, Commit `539b0063`, vor dem ersten Ergebnislauf
und vor dem Erzeugen des Studie-26-Berichts). Forschung, nur lesen, keine Orders. Reservierte Zeiträume wurden nicht gelesen.
MNQ, 1 Kontrakt, Kosten aus `config/`.

## Kurzfassung

- Die Hypothese war: Die Abfolge aus Studie 26 trägt nur mit dem Tagestrend. Das hat sich **nicht bestätigt**.
- **Auswahl auf DEV-A:** Familie ANY-T50 mit `ANY·T50·0.4·POS·R3` (158 Trades, PF 1,29, +524,96 USD S1G). Die anderen drei
  Familien haben keine Konfiguration mit mindestens 150 Trades. Auf DEV-A waren alle 24 Konfigurationen positiv.
- **Gate auf DEV-B (2023-01..2024-06):**
  - 89 Trades, PF 0,91, Erwartung −1,34 USD, Netto **−119,32 USD** (S1G).
  - S1 −154,92, S2 −232,42.
  - 9 von 10 Kriterien verfehlt, nur „Short nicht signifikant negativ“ erfüllt. **Durchgefallen.**
- Alle 6 Varianten der gewählten Familie sind auf DEV-B negativ; die Rangkorrelation A↔B ist 0,03. Der Vorteil auf DEV-A war
  nicht übertragbar.
- **Gleichheitsprüfung:** An allen 886 Tagen ergaben die 4 mit Studie 26 identischen Konfigurationen (T67 + R2) exakt die
  gespeicherten S26-Trades. Die Wiederverwendung der Setups ist damit belegt.
- Register: 4 Familieneinträge (`STUDY27/*`, alle `pass: false`), Register-Läufe 122 → 126. Mehrfachtests: N bekannt 140,
  konservativ 170.

## Gate der Auswahl auf DEV-B

| Kriterium | Wert | erfüllt |
|---|---|---|
| Trades ≥ 100 | 89 | nein |
| PF(S1G) ≥ 1,10 | 0,906 | nein |
| Erwartung(S1G) > 0 | −1,34 USD | nein |
| Netto S1 > 0 (Stress) | −154,92 USD | nein |
| Zufallsrichtung p < 0,10 | 0,45 | nein |
| Timing-Placebo p < 0,10 | 0,85 | nein |
| Holm ≤ 0,20 | 0,65 | nein |
| kein negatives Jahr | 2023: −141,46 · 2024H1: +22,14 | nein |
| Beta-Überschuss > 0, p < 0,10 | −45,32 USD, p 0,55 | nein |
| Short nicht signifikant negativ | 33 Shorts, −118,54 USD, p 0,27 | ja |

Weitere Kennzahlen:
- Ausstiege: 63 Stop, 17 Ziel, 8 Zeit, 1 flat.
- Long 56 Trades, −0,78 USD; Short 33 Trades, −118,54 USD.
- Deflated Sharpe 0,35.
- Die Zufallsrichtung mit gleichem Einstieg verliert im Mittel −169 USD, das Timing-Placebo gewinnt im Mittel +129 USD.

## Diagnose DEV-A gegen DEV-B (alle 24)

| Familie | positiv auf A | positiv auf B | Rang A↔B |
|---|---:|---:|---:|
| ANY-T50 | 6/6 | 0/6 | 0,03 |
| ANY-T67 | 6/6 | 3/6 | −0,60 |
| CONF2-T50 | 6/6 | 5/6 | – (zu wenige Trades) |
| CONF2-T67 | 6/6 | 2/6 | – (zu wenige Trades) |

Auf DEV-B sind nur die CONF2-Varianten teils positiv, mit 14–25 Trades. Eine solche Stichprobe ist nicht belastbar und bestand
die Auswahlregel (≥ 150 Trades auf DEV-A) auch gar nicht.

## Einordnung

- Studien 26 und 27 zusammen sind 56 Konfigurationen derselben Grundidee:
  - alle Kontextquellen gleichzeitig (Vortag, Overnight, Vorwoche, VWAP, HVN 1 Tag/4 h/60/30/15 min, LVN),
  - Heavy Absorption an der Zone,
  - Live-Delta-Flip mit Kerzen-Flip,
  - VPOC-Meidung,
  - Tagestrend.
- Auf beiden DEV-Blöcken stabil positiv war keine Variante. Das Ergebnis hängt am Zeitraum:
  - 2021 eher positiv, 2022 überall negativ,
  - 2023/24 nur die 60-min-Haltedauer positiv.
- Das ist ein negatives Ergebnis und wird so stehen gelassen. Kein Parameter wird nachträglich angepasst.
- Sauberer nächster Prüfstein für jede neue Idee aus diesen Daten: ein **anderer Markt**. Der ES-Download ist seit heute
  vollständig (1.985 Tage, davon 1.914 komplett). VAL 2H2024 nur mit ausdrücklicher Freigabe.
