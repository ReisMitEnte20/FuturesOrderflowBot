# GENESIS Studie 11 – Vorregistrierung (Abdeckungs-Sweep: die letzten offenen, testbaren Mechanismen)

**Status:** vorab registriert am 24.12.2026, **vor** jedem Ergebnis dieser Studie.

**Herkunft der Hypothesen:** Die drei Hypothesen stammen ausschließlich aus dem Inventar `MECHANISMUS_INVENTAR.md`. Es sind alle
Einträge der Klasse OFFEN, die
- ein Richtungssignal haben,
- einen Horizont ≥ 5 min haben,
- eine erwartete Bewegung ≥ 15 Ticks haben und
- auf dem vorhandenen 1m-Cache rechenbar sind.

Keine Hypothese wurde für diese Studie neu erfunden, keine wurde zum Auffüllen hinzugefügt. Die übrigen OFFEN-Einträge (L4-M119/G18,
G19) wirken im Sekunden- bzw. 1–5-min-Bereich ohne vorgegebene Richtung.

**Lock:** `STUDY11_PROTOKOLL.lock.json` mit SHA256 dieses Dokuments, `study11.py`, `test_study11.py` und
`calendar/fomc_scheduled_2020H2_2024.json`. Die Studie-6-Module (`bars1m`, `batch1m`) sind unter dem Studie-6-Lock unverändert.

**Mehrfachtest:**
- Log vor Studie 11: 71 Einträge (70 Konfigurationen). Die Studie fügt 4 hinzu: C01, C02, C03 und den Kontrast C03R.
- N_bekannt = 74, N_konservativ = 104 (Vorgabe 100 + 4).
- Holm über die 3 Primären.

## 1. Hypothesen (Parameter ex ante aus den Quellen, kein Raster)

| ID | Inventar-Quelle | Mechanismus / Literatur | Regel |
|---|---|---|---|
| **C01** | L4-M47; ALPHA-004 M21 (damals BLOCK: Kalender fehlte) | **FOMC-Zyklus:** Aktienrenditen fallen in den „geraden Wochen“ des FOMC-Zyklus an. Ursache ist die informelle Fed-Kommunikation (Cieslak/Morse/Vissing-Jorgensen 2019, JF) | Handelstage relativ zum letzten geplanten FOMC-Statement-Tag (t = 0). Der Tag vor dem nächsten Statement ist t = −1. Woche = ⌊(t + 1) / 5⌋, also Woche 0 = Tage −1..3, Woche 1 = 4..8 usw. bis Woche 6. **Long** in geraden Wochen 0/2/4/6, **Short** in ungeraden Wochen 1/3/5, Woche ≥ 7 kein Trade. Einstieg Sitzungsbeginn + 1 min, Ausstieg Sitzungsende − 1 min (Globex-Tag ≈ Schluss→Schluss wie im Paper). Katastrophen-Stop. Kalender `calendar/fomc_scheduled_2020H2_2024.json` (nur geplante Sitzungen) |
| **C02** | WWAT #27 („Retest: **JA** – voller RTH-Tag bis 16:00 + Gap“); L4-M07 | **Rauschband** (Zarattini/Aziz/Barbon 2024): Eine Bewegung über das für die Uhrzeit übliche Rauschen hinaus setzt sich fort (Ungleichgewicht, Gamma-Absicherung) | Regeln wie NA in `LUCID_E60_REGISTER.md` Teil 3/4 (VM = 1), aber mit den zwei damals nicht möglichen Punkten aus dem Paper: **voller RTH-Tag** und **Gap-Anpassung**. Details siehe unten. Katastrophen-Stop (NA hatte keinen Stop) |
| **C03** | L4-M09 (OFFEN) | **Trendregime-Konditionierung von Fehlausbrüchen** (Trendfolge-Literatur: Lempérière et al. 2014 „Two centuries of trend following“; NQ-Belege zu Fehlausbrüchen gegen den Trend, ICT-AMD-Prüfung 2026): Ein Fehlausbruch **in Trendrichtung** ist häufiger echt und kehrt um | Basis = Studie 6 H06 **unverändert**: Fehlausbruch über das Overnight-Hoch bzw. -Tief mit Gegenfluss → Umkehr 60 min, struktureller Stop, `batch1m.signals`. Handel **nur**, wenn die Seite = sign(RTH-Schluss(d−1) − RTH-Schluss(d−21)) ist. **C03R** (Kontrast, nur Bericht und Log): die gegenläufigen Signale |

**C02 im Detail:**
- m = Minuten seit 09:30 (0..389), O = Eröffnung 09:30, PC = RTH-Schluss des Vortags (letzter Preis vor min(16:00, Sitzungsende)).
- σ(m) = Mittel von |c(m)/O − 1| über die 14 vorherigen Sitzungen mit ≥ 371/390 RTH-Minuten.
- Band: oben = max(O, PC)·(1 + σ(m)), unten = min(O, PC)·(1 − σ(m)).
- Prüfzeiten 10:00, 10:30, …, 15:30. Entscheidung mit dem Schluss der Minute davor.
- Flat: Schluss > oben → Long, Schluss < unten → Short.
- Long schließt, wenn Schluss < max(oben, VWAP); Short schließt, wenn Schluss > min(unten, VWAP). Jenseits des Gegenbands wird gedreht.
- VWAP = Σ typischer Preis × Volumen ab 09:30.
- Flat 15:59 bzw. Sitzungsende − 1 min. Höchstens eine Position.

**Erwartete Trades (aus Kalender bzw. Ereigniszahlen, ohne Renditen):**

| ID | Erwartung |
|---|---|
| C01 | ≈ 800 (fast jeder Tag liegt in Woche 0–6) |
| C02 | ≥ 300 (NA 161 Signale auf 206 halben Tagen) |
| C03 | ≈ 235 (H06 hatte 471 Ereignisse, Trendfilter ≈ ½). **Grenzfall für die 200-Trade-Schwelle;** wird nicht nachträglich angepasst |

**Nähe zu Verworfenem, offengelegt:**
- **C01 vs. H4-D03 (FOMC-Tag verworfen) und M22 (Event-Tage):** C01 handelt alle Tage nach Zyklusphase, nicht den Ereignistag.
- **C02 vs. ORB (M08) und Studie 7 (K01/K09):** C02 nutzt ein tageszeitabhängiges Band ab Eröffnung, mit Trailing-Ausstieg an Band/VWAP.
  Es ist dieselbe Trend-Familie wie Studie 7; die Kontrollen gelten.
- **C03 vs. H06:** C03 ist eine Teilmenge von H06. H06 (PF 1,01) war beim Schreiben bekannt. Das ist ein Selektionsrisiko, offengelegt.
  Die Bedingung stammt aus der L4-Liste vom 20.12.2026, also vor GENESIS.

## 2. Gemeinsames

- Wie Studie 7: `batch1m`-Ausführung (Einstieg an der Eröffnung des ersten Balkens ≥ T ± Slippage, Stop ab Einstieg, Zeitausstieg).
- Kosten aus `config/`: S1 primär, S2 Gate, S3 Bericht.
- Nur DEV (`check_use("development")`), 40 Tage Aufwärmen, Katastrophen-Stop = max(8, 2 × mittlere RTH-Spanne der 20 Vortage).
- Flat = Sitzungsende − 1 min (C01). Für C02/C03 gilt der Zeitausstieg ohnehin vorher.

## 3. Kontrollen

1. **Zufallsrichtung** (20 Seeds, gleiche Ein- und Ausstiege) → `p_dir`.
2. **Timing-Placebo** (20 Seeds, gleiche Seite, gleicher Stop, gleiche Haltedauer) → `p_time`:
   - C02: zufällige Minute 10:00–15:30;
   - C03: zufällige Minute 09:50–14:30 (wie H06);
   - **C01:** Kalender-Placebo. In jedem FOMC-Zyklus werden die Wochenlabels 0..6 zufällig permutiert (4 Long- und 3 Short-Wochen
     bleiben, die Zuordnung zum FOMC-Termin geht verloren).
3. **Beta:** wie Studie 7.
   - Netto minus „immer long zur selben Uhrzeit und Haltedauer“, Mittel über alle gehandelten Tage, ohne Stop.
   - Raster = Eröffnung je Sitzungsminute.
   - Block-Bootstrap des täglichen Überschusses → `p_beta`.
4. **Symmetrie:** Long/Short getrennt, `p_short_neg`.
5. **Nur Bericht:** C03 gegen C03R (Welch), Handelstage mit mehr als 3 Trades (C02 darf laut Paper drehen; kein Gate).

## 4. Gate (je C01–C03, alle Pflicht, wie Studie 7)

- ≥ 200 Trades
- PF ≥ 1,10
- Erwartung > 0
- netto S2 > 0
- `p_dir` < 0,10
- Holm ≤ 0,20 über 3
- Kill bei ≥ 2 negativen Jahren
- **(a)** Beta-Überschuss > 0 **und** `p_beta` < 0,10
- **(b)** Short nicht signifikant negativ (Verstoß, wenn netto_short < 0 und `p_short_neg` < 0,10)
- **(c)** `p_time` < 0,10
- **Bericht:** DSR mit N = 74 und 104

## 5. Ablauf

1. Tests (`test_study11.py`): FOMC-Wochen gegen Handrechnung, Präfix-Kausalität von C02/C03, Historie nur aus Vortagen,
   Gap-Band, Dreh-Logik, Kalender-Placebo, Beta-Raster; dazu eine Mutationsprobe.
2. Einfrieren, Lauf, `report --log` unter der Sperrdatei, `STUDY11_ERGEBNIS_DEV.md`.
3. **Besteht eine Hypothese:** Stopp, keine VAL, Meldung.
