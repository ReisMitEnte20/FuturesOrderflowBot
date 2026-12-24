# GENESIS Studie 11 – Ergebnis DEV (Abdeckungs-Sweep: die letzten offenen Mechanismen)

**Ergebnis: keine Hypothese besteht das Gate.** Keine VAL, keine Nachoptimierung.

**C02 „Rauschband“ ist der stärkste Befund aller GENESIS-Studien.** Er erfüllt **alle** Gate-Punkte außer dem Timing-Placebo (c).
Einordnung siehe unten.

| Schritt | Stand |
|---|---|
| Inventar | `MECHANISMUS_INVENTAR.md`, vor dem Lauf geschrieben: 3 OFFENE, batch-fähige Mechanismen |
| Protokoll | `STUDY11_PROTOKOLL.md`, eingefroren 2026-12-24T04:35:48Z (`STUDY11_PROTOKOLL.lock.json`, 71 Läufe beim Einfrieren). Lock enthält Protokoll, `study11.py`, `test_study11.py` und den FOMC-Kalender. `verify_freeze` nach dem Lauf: ok |
| Tests | `test_study11.py` 9/9. Mutationsprobe 13/13 erkannt: Wochenzählung, Tag −1, Vorzeichen C01, Gap-Band, Lookahead Preis, Lookahead VWAP, Drehen, VWAP-Ausstieg, Trendfilter, Kalender-Placebo, Historien-Leck, Mindestminuten, Beta-Vorzeichen. Gesamt-Suite 146/146 grün |
| Lauf | 1m-Cache, 886 DEV-Tage, davon 846 gehandelt (40 Aufwärmtage) |
| Bericht | `A:/FOB-Data/_state/research/study11/study11_report_DEV.json` |
| Log | `STUDY11/C01, C02, C03, C03R` unter der Sperrdatei angehängt, 71 → 75 Einträge |

## Gate-Tabelle (USD, S1 primär)

„Beta“ = Netto minus „immer long zur selben Uhrzeit und Haltedauer“ (wie Studie 7).

| ID | Trades | PF | Netto S1 | Netto S2 | p_dir | p_time | Beta-Überschuss (p) | Long / Short | p_short_neg | Holm | neg. J. | besteht |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| C01 FOMC-Zyklus | 831 | 1,09 | +10.910 | +10.087 | 0,05 | 0,10 | +1.609 (0,42) | +10.956 / −46 | 0,50 | 0,33 | 2 | ✗ (PF, Holm, Jahre, Beta, p_time) |
| **C02 Rauschband** | **739** | **1,40** | **+13.618** | **+12.879** | **0,00** | **1,00** | **+12.183 (0,001)** | **+9.972 / +3.646** | 0,88 | **0,001** | **0** | ✗ **nur (c) p_time** |
| C03 trendkonformer Fehlausbruch | 253 | 1,18 | +1.013 | +731 | 0,15 | 0,00 | +1.052 (0,18) | −158 / +1.171 | 0,87 | 0,33 | 2 | ✗ (p_dir, Holm, Jahre, Beta) |
| C03R Kontrast (gegen Trend) | 225 | 0,82 | −929 | −1.105 | 0,80 | 0,30 | −737 (0,76) | +211 / −1.140 | 0,02 | – | 3 | (Kontrast) |

**Mehrfachtest:**
- Holm über C01–C03; Bootstrap-p 0,165 / 0,0004 / 0,183.
- Deflated Sharpe:

| N | C01 | C02 | C03 |
|---|---|---|---|
| 74 (bekannt) | 0,001 | 0,19 | 0,0002 |
| 104 (konservativ) | 0,0005 | 0,14 | 0,0001 |

## C02 – Rauschband (Zarattini/Aziz/Barbon 2024, voller Tag + Gap)

**Was hält:**
- Netto positiv in **allen 4 Jahren**:

| Jahr | Trades | Netto (USD) | PF |
|---|---|---|---|
| 2021 | 185 | +3.544 | 1,56 |
| 2022 | 240 | +3.717 | 1,24 |
| 2023 | 208 | +4.814 | 1,58 |
| 2024-H1 | 106 | +1.543 | 1,34 |

- **Beide Seiten** positiv: Long PF 1,65, Short PF 1,19.
- Ohne die 5 besten Tage noch +10.223 USD. Max. Drawdown 1.162 USD. S3 +12.140 USD.
- Zufallsrichtung: alle 20 Seeds schlechter (Mittel −1.922 USD).
- Überschuss über „immer long“ +12.183 USD (p 0,001), also **keine** Drift.
- Holm 0,001.
- 0,87 Trades je Tag, an 7 Tagen mehr als 3 Trades (durch Drehen, laut Paper erlaubt).

**Woran es scheitert, das Timing-Placebo:**
- Gleiche Seite, gleiche Haltedauer, zufällige Einstiegsminute 10:00–15:30. Das verdient im Mittel **+29.392 USD**, also mehr als die
  Regel. p_time = 1,0.
- **Deutung:** Der Gewinn stammt aus der **Tagesrichtung**, die beim Bandausbruch erkannt wird, nicht aus dem genauen Einstiegszeitpunkt.
  Ein zufälliger früherer Einstieg in dieselbe Richtung nimmt mehr vom Trendtag mit.
- **Wichtig:** Dieses Placebo ist selbst **nicht handelbar**. Es kennt die Seite schon vor dem Zeitpunkt, an dem die Regel sie
  feststellt.
- Das Placebo zeigt also nicht, dass C02 wertlos ist. Es zeigt nur, dass der Nachweis „Timing trägt“ fehlt.
- Dasselbe Muster gab es bei K05/K09 (Studie 7) und H02 (Studie 6). Die Studie-7-Einordnung hatte das schon festgehalten: Bei
  Fortsetzungsregeln mit Ausstieg zum Schluss ist das Placebo streng.
- **DSR nur 0,19 / 0,14:** Bei N = 74 bzw. 104 Versuchen ist der Tages-Sharpe nicht sicher über dem erwarteten Maximum.

**Was daraus folgt (nicht hier zu entscheiden):**
- Laut eingefrorenem Gate ist C02 **nicht bestanden**.
- Jede Lockerung von (c) für Trendregeln wäre eine **Protokolländerung**. Sie bräuchte eine neue Vorregistrierung, zählt im Budget und
  braucht einen unabhängigen Datenblock (VAL 2H2024 oder Y2019/Y2020).
- C02 hätte dort ≈ 0,87 Trades je Tag, also ≈ 330 Trades auf 2019/2020 oder ≈ 110 auf VAL 2H2024. Das wäre deutlich mehr Teststärke als
  N03X (≈ 85) und bei ähnlicher Trade-Zahl wie K02X (≈ 248).
- Entscheidung beim Nutzer bzw. Hauptstrang.

## C01 – FOMC-Zyklus

- Netto positiv (+10.910 USD), aber fast nur **2022/2023**. 2021 und 2024-H1 sind negativ.
- Long +10.956, Short −46 USD. Der Beta-Überschuss ist klein (+1.609 USD, p 0,42): Der Gewinn ist überwiegend Long-Drift an geraden
  Wochen plus Bärenmarkt-2022-Glück.
- Zufallsrichtung p 0,05, Kalender-Placebo p 0,10 (2 von 20 Permutationen besser).
- Für die Cieslak-Wirkung fehlt die Beta-Bereinigung. Nicht bestanden.

## C03 – Fehlausbruch nur in Trendrichtung (L4-M09)

- 253 Trades (Grenzfall wie erwartet), PF 1,18, aber nur 2021/2022 positiv.
- Gegen C03R (gegen den Trend, PF 0,82) besser um 8,13 USD je Trade (Welch p 0,12). Die Richtung der Konditionierung stimmt, ist aber
  nicht signifikant.
- p_dir 0,15. 76 % der Trades enden im Stop.
- Nicht bestanden.

## Fazit des Sweeps

- Das Inventar enthält **keine weiteren** offenen, testbaren und batch-fähigen Mechanismen.
- Mit Studie 11 sind alle drei abgearbeitet. **Kein** Überlebender nach dem eingefrorenen Gate.
- **C02 ist der einzige Kandidat, bei dem alle Wirkungs-, Kosten-, Drift-, Symmetrie- und Mehrfachtest-Kriterien halten.**
  - Er scheitert allein am Timing-Placebo, das bei Trendregeln strukturell streng ist.
  - Eine Folgeentscheidung (neue Vorregistrierung mit einem für Trendregeln passenden Placebo, auf unabhängigem Block) liegt beim
    Nutzer.
