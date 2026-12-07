# LucidFlex Adaptive Trader V3 – Ergebnis

Lauf **`lv3-20261207-043012`** (8 s; Ergebnisse → „LucidFlex Adaptive Trader V3“). Regeln unverändert aus
[LUCID_V3_FREEZE.md](LUCID_V3_FREEZE.md), vor dem Lauf festgelegt. Nur Simulation auf 448 bereits untersuchten Sessions
(02.01.–24.11.2026). Das ist kein Holdout. Überlappende Fenster sind nicht unabhängig. Kein Wert hier ist eine Zukunftswahrscheinlichkeit.
Keine Live-Freigabe.

## Kurzfassung

- **V1 wurde unnötig beschränkt.**
  - Die bisherige Steuerung kostete 31 Trades und 509 USD.
  - Ursache ist fast nur das Pauschallimit: 30 Trades, allein −594 USD.
  - D9 allein bringt +161 USD und senkt den Drawdown von 482 auf 384 USD.
  - Nur 4 der 31 entfernten Trades kamen an Tagen, die bereits ≥ +2R im Plus lagen.
- **Keine Konfiguration ist robust besser als V1 original (A-D0).**
  - Bei keiner bleibt der Vorsprung nach der Holm-Korrektur signifikant: kleinstes rohes p = 0,069 (C-D1); alle Holm-Werte liegen bei 1,0.
- **Der Engpass ist die Signalmenge, nicht die Tagessteuerung.**
  - Ein 21-Tage-Fenster enthält im Mittel 9,75 V1-Signale.
  - Bei 81 USD Erwartung je Signal (3 MNQ) ergibt das rund 790 USD. Nötig sind 3.000 USD.
  - Hauptgrund „zu wenige Signale“: 180 von 183 Fenstern.
- **Kein Konto wurde verloren.** Das gilt für alle Varianten, alle Horizonte bis 60 Tage und 1 bis 3 Ticks (3 MNQ).

## Phase 1 – die 31 entfernten V1-Trades (A-D0 gegen bisherige Steuerung, 1 MNQ, 1 Tick)

| Regel | Trades | Netto | Δ zu D0 | entfernt | Max. DD |
|---|---|---|---|---|---|
| D0 V1 original | 142 | 3.849,50 | – | – | 482,00 |
| D1 nur D9 | 136 | 4.010,50 | **+161,00** | 6 (−161,00) | **384,00** |
| D2 nur max. 2 | 112 | 3.255,50 | **−594,00** | 30 (+594,00) | 486,50 |
| ALT max. 2 + D9 | 111 | 3.340,50 | −509,00 | 31 (+509,00) | 486,50 |

- **Wechselwirkung:** −76,00 USD (ALT − D1 − D2 + D0).
- **Konto-Veto:** 0 in beiden Läufen bei Tag 21.
- **Entfernte Trades nach Ursache:**
  - 30 durch MAX_ENTRIES, 1 durch D9.
  - **14 Gewinner (+1.545,50), 17 Verlierer (−1.036,50).**
- **Tagesnetto vor dem gesperrten Signal:**

  | Tag lag vor dem Signal bei | Trades | Netto |
  |---|---|---|
  | im Plus | 18 | +527 |
  | höchstens bei null | 13 | −18 |
  | ≥ +2R (Teilmenge von „im Plus“) | nur 4 | +122 |

- **Sessions:** 22 New York, 9 London.
- **Marktphase:** 19 „Unklarer Markt“, 10 „Seitwärtsmarkt“, 2 „Bärischer Trend“.
- **Zusätzlicher Drawdown** bei Aufnahme eines Trades: höchstens 80 USD (21.04.), meist 0.
- Die Einzelliste je Trade (Tag, Regel, Tag vorher, Trades vorher, Marktphase, Ergebnis, +DD, Replay-Link) steht im Dashboard,
  Tab „Gesperrte Trades“.

## Phase 2/3 – Tagessteuerung × Kombination

Spalten „Netto“, „Max. DD“ und „G/V-Tage“: fortlaufend, 1 MNQ, 1 Tick. Konten: 3 MNQ, 1 Tick, „offen (sicher)“, feste Starts.
Die Starts sind für alle Varianten gleich: Tag 21 → 183, Tag 30 → 165, Tag 60 → 129.

| Konfig. | Netto | Δ zu A-D0 | Max. DD | G/V-Tage | bestanden 21 / 30 / 60 | MC 21 / 30 Tage | p (Holm) |
|---|---|---|---|---|---|---|---|
| A-D0 | 3.849,50 | – | 482,00 | 48/30 | 2 / 9 / 40 | 0,6 / 3,4 % | Basis |
| A-D1 | 4.010,50 | +161,00 | 384,00 | 48/30 | 2 / 9 / 42 | 0,6 / 3,5 % | 0,11 (1,0) |
| A-D2 | 3.255,50 | −594,00 | 486,50 | 47/31 | 0 / 0 / 26 | 0,3 / 2,3 % | 0,93 (1,0) |
| A-D3 | 3.847,50 | −2,00 | 481,50 | 48/30 | 2 / 9 / 45 | 0,8 / 4,3 % | 0,55 (1,0) |
| A-D4 | 3.760,00 | −89,50 | 481,50 | 48/30 | 2 / 9 / 49 | 0,7 / 4,0 % | 0,66 (1,0) |
| A-D5 | 3.784,00 | −65,50 | 469,00 | 48/30 | 4 / 7 / 49 | 1,0 / 4,8 % | 0,58 (1,0) |
| A-ALT | 3.340,50 | −509,00 | 486,50 | 47/31 | 0 / 0 / 33 | 0,3 / 2,3 % | – |
| B-D0 | 4.777,00 | +927,50 | 785,50 | 56/43 | 8 / 13 / 55 | 1,7 / 7,1 % | 0,12 (1,0) |
| B-D5 | 4.433,00 | +583,50 | 747,00 | 56/43 | **10 / 21** / 56 | 2,3 / 9,0 % | 0,21 (1,0) |
| C-D0 | 4.704,50 | +855,00 | 600,00 | 53/36 | 6 / 11 / 45 | 1,3 / 5,8 % | 0,10 (1,0) |
| C-D1 | 4.865,50 | **+1.016,00** | 482,50 | 53/36 | 6 / 11 / 50 | 1,2 / 5,9 % | **0,07** (1,0) |
| C-D3 | 4.702,50 | +853,00 | 599,50 | 53/36 | 7 / 11 / 54 | 1,9 / 7,9 % | 0,08 (1,0) |
| C-D5 | 4.639,00 | +789,50 | 561,50 | 53/36 | 9 / 18 / 57 | 2,2 / 8,6 % | 0,12 (1,0) |

Alle 21 Konfigurationen, die Stressläufe mit 2 und 3 Ticks sowie 1 MNQ stehen im Dashboard. Mit 1 MNQ besteht kein Konto, auch nicht bis
Tag 60. Mit 2 und 3 Ticks sind die bestandenen Zahlen gleich oder um eins niedriger.

- **Gewinnstopp (D3–D5):**
  - kostet fortlaufend etwas Netto (−2 bis −90 USD);
  - erzeugt keinen zusätzlichen Gewinntag;
  - verschiebt Bestehen nur innerhalb der Fenster: A-D5 Tag 21 4 statt 2, Tag 30 7 statt 9.
- **Ergänzung (B/C):**
  - **C (mit Delta) gegen A:** +855 USD aus 13 Trades. Verdrängt keinen V1-Trade.
    4 neue Gewinntage (+825), 7 neue Verlusttage (−437), 1 verschobener Tag (+467).
  - **B (ohne Delta) gegen A:** 32 Trades, +927,50 USD. Bringt 7 neue Gewinntage (+1.169), aber auch 14 neue Verlusttage (−980,50).
    Der Max. DD steigt auf 785,50.
  - Das Plus von C hängt am November (C-D0 1.420,50 statt 547,50 bei A-D0).

## Phase 4 – warum nicht schneller (3 MNQ, 1 Tick)

| Konfig. | Fenster | bestanden | (7) Consistency | (4) Kosten | (5) zu früh beendet | **(1) zu wenige Signale** | (2) < 3 Gewinntage (Kennz.) | (8) Datenlücke |
|---|---|---|---|---|---|---|---|---|
| A-D0 21 T | 183 | 2 | 1 | 0 | 0 | **180** | 67 | 34 ausgeschl. |
| A-D0 30 T | 165 | 9 | 2 | 1 | 0 | **153** | 36 | 45 ausgeschl. |
| C-D5 21 T | 183 | 9 | 2 | 0 | 7 | **165** | 61 | 34 ausgeschl. |
| B-D5 30 T | 165 | 21 | 1 | 2 | 7 | **134** | 19 | 45 ausgeschl. |

- **Mittel A-D0 je 21-Tage-Fenster:**
  - 9,75 Signale, 9,4 Trades;
  - 3,2 Gewinntage, 2,1 Verlusttage, 9,6 Börsentage ohne Setup;
  - Ø Gewinner 368 USD, Ø Verlierer −186 USD;
  - Netto +761 USD, Abstand zum Bestehen 2.385 USD.
- Verlorene Konten (6) und Verluste als Hauptgrund kommen nicht vor.
- Kosten (4) und Consistency (7) treffen nur Einzelfälle.

## Phase 5 – Konten

Bezug: 3 MNQ, 1 Tick, „offen (sicher)“. Die Modi „nur realisiert“ und „offen (höchstens)“ liefern dieselben Zählungen.

| Konfig. | 3 T | 7 T | 14 T | 21 T | 30 T | 45 T | 60 T | verloren | Auszahlung ≤ 60 T (Median Tage) | Trader Ø je Start |
|---|---|---|---|---|---|---|---|---|---|---|
| A-D0 | 0 | 0 | 0 | 2/183 | 9/165 | 29/143 | 40/129 | 0 | 4 (57,5) | 17,48 |
| A-D5 | 0 | 0 | 1 | 4 | 7 | 28 | 49 | 0 | 10 (51) | 65,08 |
| B-D5 | 0 | 0 | 1 | 10 | 21 | 42 | 56 | 0 | 17 (49) | 123,36 |
| C-D5 | 0 | 0 | 1 | 9 | 18 | 39 | 57 | 0 | 13 (51) | 75,62 |
| A-ALT | 0 | 0 | 0 | 0 | 0 | 17 | 33 | 0 | 4 (57,5) | 19,51 |

- **Funded:** kein Konto verloren.
- **Konto-Vetos:** 389, ausschließlich in den 45- und 60-Tage-Läufen; bis Tag 30 keine. Phase nicht getrennt ausgewertet.
- **Gap-Überschreitungen:** 15.

## Phase 6 – Robustheit

- **Monte Carlo** (10.000 Pfade je Konfiguration, Blöcke zu 5 Börsentagen):

  | Konfig. | bestanden in 15 Börsentagen (≈ 21 Kalendertage) | bestanden in 22 Börsentagen (≈ 30 Kalendertage) |
  |---|---|---|
  | A-D0 | 0,6 % | 3,4 % |
  | C-D5 | 2,2 % | 8,6 % |
  | B-D5 | 2,3 % | 9,0 % |

  Verloren: höchstens 3 von 10.000.
- **Ohne beste Tage** (A-D0):

  | Ausschluss | Netto |
  |---|---|
  | keiner | 3.849,50 |
  | ohne besten Tag | 3.081,50 |
  | ohne die 5 besten Tage | 1.809,50 |

- **Sessions** (A-D0): London 703, New York 3.146,50.
- **Mehrfachtest:** gepaarter Block-Bootstrap, einseitig, Holm über 17 Vergleiche. Kein Ergebnis signifikant.
- **Nicht überlappende Fenster:**
  - 21 Tage: 14 Fenster. A besteht keins; B und C bestehen höchstens 1 (außer C-D2: 0).
  - 30 Tage: 9 Fenster. A besteht keins; B-D5 besteht 2, die übrigen B/C-Varianten höchstens 1.
- **Robust-Kriterien (vorab):** von 17 erfüllt **keine** alle fünf. Holm scheitert überall.
  Bei B scheitert zusätzlich der Drawdown (> 1,25 × 482).

## Antworten

1. **Haben wir V1 unnötig beschränkt?** Ja.
   - Das Pauschallimit entfernte 30 Trades, die netto +594 USD gebracht hätten.
   - Nur 4 der 31 entfernten Trades fielen auf Tage, die schon ≥ +2R im Plus lagen.
2. **Welche Tagessteuerung verbessert das Ergebnis?** Fortlaufend nur D1 (D9): +161 USD, DD −98 USD.
   - D5 bringt bei 21 und 60 Tagen mehr bestandene Konten (A: 4 statt 2, 49 statt 40), bei 30 Tagen aber weniger (7 statt 9).
   - Nichts davon ist signifikant.
3. **Was kostet das pauschale Zwei-Trade-Limit?** −594 USD je MNQ-Jahr (30 Trades).
   - Bestanden: Tag 21 2 → 0, Tag 30 9 → 0, Tag 60 40 → 26.
4. **Lohnt sich die Momentum-Ergänzung wirklich?**
   - Fortlaufend bringt sie +855 (C) bzw. +927,50 (B) USD und mehr bestandene Konten.
   - Sie ist aber nicht signifikant und hängt bei C am November. Mit nur 13 bzw. 34 Signalen ist das eine Fallsammlung.
   - B erhöht den Drawdown deutlich.
5. **Wie viele Konten bestehen in drei Wochen?** A-D0 2 von 183, bisherige Steuerung 0. Bestes Ergebnis: B-D5 10 bzw. C-D5 9 von 183.
6. **Wie viele innerhalb eines Monats?** A-D0 9 von 165, bisherige Steuerung 0. Bestes Ergebnis: B-D5 21 bzw. C-D5 18 von 165.
7. **Wie viele Konten gehen verloren?** 0 in der Evaluation und 0 Funded, bis Tag 60 bei 3 MNQ. Im Monte Carlo höchstens 3 von 10.000.
8. **Welche Variante erzeugt zusätzliche Gewinntage?**
   - Nur die Ergänzung: C +4 (bei +7 Verlusttagen), B +7 (bei +14 Verlusttagen).
   - Tagesregeln erzeugen keine.
9. **Was ist der echte Engpass?** Zu wenige Signale.
   - 153 von 231 Börsentagen haben kein V1-Signal.
   - Ein 21-Tage-Fenster bringt bei 3 MNQ im Mittel rund 760 USD; nötig sind 3.000.
10. **Gibt es eine robuste Verbesserung?** Nein.
    - Robust ist nur die Rückkehr zu V1 original ohne Pauschallimit.
    - D9 ist plausibel risikosenkend, aber nicht signifikant.

## Grenzen

- **Daten:** 448 Sessions, mehrfach untersucht, kein Holdout. Fills aus 1m-Kerzen.
- **R_Tag:** an 22 von 231 Börsentagen unbekannt (weniger als 10 V1-Signale vorher). Dort sind D9 und der Gewinnstopp inaktiv.
- **Phase 4, Grund (5):** schätzt gesperrte Kandidaten aus der Einzelsimulation. Folgeeffekte auf spätere Trades fehlen.
- **Monte Carlo:** Die Pfade enthalten auch die Tage der NY-Datenlücken (nur London).
- **DLL 1.200:** Das ist die Einstellung des Nutzers.
