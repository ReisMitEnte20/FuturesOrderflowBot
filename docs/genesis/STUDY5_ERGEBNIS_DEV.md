# GENESIS Studie 5 – Ergebnis DEV (01.01.2021–30.06.2024)

- **Protokoll:** `STUDY5_PROTOKOLL.md`. Lock `STUDY5_PROTOKOLL.lock.json`, eingefroren 24.12.2026 02:55:45 UTC **vor** dem Lauf
  (33 Experimentläufe). `verify_freeze`: ok, unverändert. Vor dem Einfrieren gab es keine Probe auf DEV-Daten.
- **Bericht:** `A:/FOB-Data/_state/research/study5/study5_report_DEV.json`, nicht im Repo.
- **Experimentlog:** 6 Einträge `STUDY5/<ID>`. Das Log hat jetzt 39 Zeilen.
- **Mehrfachtest-Bilanz:** **38** Konfigurationen im GENESIS-Log. Inklusive der 18 Vorauswahl-Konfigurationen aus ALPHA-IV Charge 3,
  Gruppe N, sind es **56**.
- **Umfang:** 886 gültige DEV-Tage, davon 846 gehandelt.
- **Lauf:** Der Resource Guard hat zweimal kontrolliert abgebrochen (Speicherdruck: frei 8,1/8,3 GB bei 8 GB Mindestwert; der
  Forschungsprozess brauchte 0,8 GB, den Rest belegten fremde Programme).
  - Fortsetzung jeweils vom Tages-Checkpoint.
  - Die Historie wird sequenziell und deterministisch neu aufgebaut, schon geschriebene Tage wurden nicht neu berechnet.
  - Alle 886 Tage liegen vor.
- **Primär:** 1 MNQ, Markt über `fastexec`, Slippage 1 Tick, Latenz 250 ms, Flat 15:59 ET, Katastrophen-Stop 2 × RTH-Spanne (20 Tage).

## Kurzfassung

**Kein Überlebender.**

- **N03/HI (H4-N03, θ 1,25, bis 15:59)** ist der bisher beste Befund aller GENESIS-Studien. Er ist netto positiv in allen 4 DEV-Jahren
  und im unkontaminierten Teil 2021–2022. Er verfehlt das Gate aber dreifach:
  - nur 166 Trades statt ≥ 200;
  - Kontrolle p = 0,10, verlangt ist < 0,10;
  - Mechanismus-p 0,18: Der Kontrast „ohne Vola-Überraschung“ ist ebenfalls positiv.
- **OF1/OI** und **OFN/OI** scheitern am Jahres-Kill und an Holm.
- VAL und FINAL bleiben geschlossen. Es gibt keine Nachoptimierung.

## Variantentabelle (M0, Netto in USD)

| Variante | Rolle | Trades | Treffer | PF | Erwartung | Netto M0 | Netto S2 | Netto S5 | ohne 5 beste Tage | max. DD | Ø brutto (Ticks) | Kontrolle p |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| N03/HI | **Primär P1** | 166 | 56,6 % | 1,346 | 33,09 | **+5.493,02** | +5.327,02 | +4.829,02 | +1.258,42 | 1.852,08 | 67,7 | 0,10 |
| N03/LO | Kontrast (s < 1) | 457 | 57,1 % | 1,114 | 9,46 | +4.321,04 | +3.862,54 | +2.493,04 | +93,94 | 3.571,86 | 20,5 | 0,10 |
| OF1/OI | **Primär P2** | 323 | 58,8 % | 1,116 | 9,63 | +3.110,06 | +2.786,06 | +1.820,06 | +138,46 | 2.993,86 | 20,8 | 0,20 |
| OF1/RET | Kontrast (Rendite) | 297 | 60,3 % | 1,111 | 11,79 | +3.501,84 | +3.203,84 | +2.315,84 | −749,26 | 3.625,56 | 25,1 | 0,30 |
| OFN/OI | **Primär P3** | 323 | 51,1 % | 1,125 | 13,35 | +4.311,06 | +3.989,06 | +3.023,06 | +187,46 | 3.464,88 | 28,3 | 0,00 |
| OFN/RET | Kontrast (Rendite) | 275 | 49,5 % | 0,792 | −32,65 | −8.977,50 | −9.249,00 | −10.063,50 | −12.895,10 | 11.095,08 | −63,7 | 1,00 |

## Gate-Tabelle (Primäre)

| Kriterium | N03/HI | OF1/OI | OFN/OI |
|---|---|---|---|
| ≥ 200 Trades | **nein (166)** | ja (323) | ja (323) |
| PF ≥ 1,10 | ja (1,35) | ja (1,12) | ja (1,13) |
| Erwartung > 0 | ja | ja | ja |
| netto S2 > 0 | ja | ja | ja |
| Kontrolle p < 0,10 | **nein (0,10)** | nein (0,20) | ja (0,00) |
| Holm ≤ 0,20 (Block-Bootstrap) | ja (0,179; roh 0,060) | nein (0,422; roh 0,231) | nein (0,422; roh 0,211) |
| Mechanismus-p < 0,10 | **nein (0,183)** | nein (0,539) | ja (0,043) |
| Kill: < 2 negative Jahre | ja (0 negativ) | nein (2) | nein (3) |
| nur P1: unkontaminiert 2021–2022 netto > 0, PF ≥ 1 | ja (+2.826,06, PF 1,25, 98 Trades) | – | – |
| **bestanden** | **nein** | **nein** | **nein** |

## Einzelbefunde

### N03/HI – Vola-Überraschung (Retest H4-N03)

**Jahre:**

| Jahr | Trades | Netto (USD) | PF |
|---|---|---|---|
| 2021 | 49 | +827 | 1,19 |
| 2022 | 49 | +1.999 | 1,28 |
| 2023 | 40 | +1.411 | 1,54 |
| 2024-H1 | 28 | +1.256 | 1,69 |

- **Unkontaminiert vs. kontaminiert:**
  - unkontaminiert 2021-01..2022-12-26: 98 Trades, +2.826 USD, PF 1,25;
  - kontaminiert: 68 Trades, +2.667 USD, PF 1,60.
- **Kosten unkritisch:** Ø brutto 67,7 Ticks je Trade; S5 noch +4.829 USD. Alle Ausstiege um 15:59, kein Katastrophen-Stop ausgelöst.
- **Warnzeichen:**
  1. **Long +5.843 USD (PF 2,08), Short −350 USD (PF 0,97).** Ein großer Teil kann der Aufwärtsdrift des NQ 2021–2024 entsprechen.
     Daraus wird **keine** Long-only-Variante abgeleitet, das wäre eine nachträgliche Auswahl.
  2. **Kontrolle:** Die Zufallsrichtung verliert im Mittel −68,5 USD. 2 von 20 Seeds liegen über dem echten Netto (5.600 und
     7.222 USD), daher p = 0,10, also knapp nicht < 0,10.
  3. **Mechanismus nicht belegt:** Der Kontrast N03/LO (s < 1) verdient ebenfalls (+4.321 USD, PF 1,11). Der Unterschied je Trade
     beträgt +23,64 USD (Welch t 0,91, p 0,18).
     - Die Erststunden-Fortsetzung bis zum Schluss wirkt auch ohne Vola-Überraschung, nur schwächer.
     - Die „Schalter“-Hypothese (Autokorrelation nur bei Überraschung positiv) ist damit **nicht** gezeigt.
  4. **Selektion:** θ = 1,25 und 15:59 sind der Bestfall aus 4 bzw. 18 früheren Konfigurationen. Holm über alle 56 wäre deutlich
     strenger als über die 3 Primären hier.

### OF1/OI – Erststunden-Orderfluss

- Netto +3.110 USD, aber 2021 −769 und 2024-H1 −309 USD; das Kill-Kriterium ist erreicht.
- Der Fluss schlägt die reine Rendite-Fortsetzung **nicht**: Welch −2,16 USD je Trade, p 0,54.
- Kontrolle p 0,20.
- Das Erststunden-OI enthält also keine Information über die Erststunden-Rendite hinaus.

### OFN/OI – Nacht-Orderfluss

- **Mechanismus belegt:** OFN/OI schlägt die reine Nacht-Rendite-Fortsetzung deutlich (+45,99 USD je Trade, Welch p 0,043).
  - Kontrolle p 0,00 (bester Seed +4.204 gegen echt +4.311 USD).
  - Die Nacht-Rendite-Fortsetzung (verworfene Gap-Familie) verliert stark (−8.978 USD, PF 0,79).
- **Aber instabil:** 2022 +7.477 USD, 2021 −1.449, 2023 −1.617, 2024-H1 −100 USD.
  - Ohne 2022 ist das Ergebnis negativ.
  - Unkontaminiert +5.947 USD, kontaminiert −1.636 USD.
  - Holm 0,42. Das Kill-Kriterium ist erreicht.

## Folgerung

1. **Stand:** Kein Kandidat für VAL. Die Gate-Regeln werden nicht nachträglich gelockert, z. B. 166 statt 200 Trades oder p ≤ 0,10.
2. **Ehrliche Einordnung des besten Befunds:** Ein Erststunden-Fortsetzungseffekt bis zum Schluss ist auf DEV in allen Jahren
   positiv und kostenrobust. Ob er mehr ist als Drift und Selektion, ist offen:
   - Long-Lastigkeit;
   - Kontrast ohne Überraschung ebenfalls positiv;
   - Bestfall-Auswahl.
3. **Möglicher nächster Schritt (Entscheidung des Hauptstrangs, nicht in diesem Lauf):** P1 bräuchte mehr unabhängige Historie.
   - Y2019/Y2020 sind laut Register nur für „robustness“ bzw. „stress“ freigegeben, nicht für die Entwicklung.
   - Eine Nutzung müsste vorab als Robustheitsprüfung registriert werden, mit unveränderter Regel und ohne Auswahl.
   - Gleiches gilt für eine richtungsneutrale Drift-Kontrolle, z. B. entdriftete Renditen oder eine Long/Short-Symmetrieprüfung als
     Pflichtbedingung.
