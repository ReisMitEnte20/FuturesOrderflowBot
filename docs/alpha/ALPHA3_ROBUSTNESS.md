# ALPHA3 – Robustheit (ALPHA3-ROBUST-01, ALPHA3-STATS-01)

Stand 13.12.2026. **Januar bis November 2026 ist Forschungshistorie, kein Holdout.** Jede Zahl hier wurde auf Daten gerechnet, die schon
für die Auswahl von B/R0 und P0–P5 benutzt wurden.

- Engine: `src/TradingBot.AlphaLab/Robust.cs` (`dotnet run --project src/TradingBot.AlphaLab -c Release -- robust`, 1 min 24 s) →
  `F:\FOB-Alpha\runs\ALPHA3-ROBUST-01\{robustness.csv, robust_accounts.csv, missed_fills.csv, daily.csv, adverse_gap.json}`.
- Suchraumstatistik: `research/alpha/robust/alpha3_stats.py` (liest die Registry `alpha.db` nur) → `F:\FOB-Alpha\runs\ALPHA3-STATS-01\stats.json`.
- Kennung je Zeile: `Variante|Slippage-Ticks|Stress|Ausführung`. Bei jedem Stress wird vollständig neu simuliert: Entscheidungen,
  Tagesregel, Konten.

## 1. Kurzantwort

| Prüfung | Ergebnis |
|---|---|
| Mehrfachtest über den **ganzen Suchraum** (15 406 registrierte Versuche + P0–P5) | bester Versuch: White-RC p = 0,080, **Hansen-SPA p = 0,125** → nicht signifikant |
| P1–P5 gegen P0 (SPA, 1 und 2 Ticks) | p = 0,33 bis 0,66 → keine Variante ist nachweisbar besser als P0 |
| Deflated Sharpe Ratio (N = 15 412 Versuche) | **DSR = 0,00** für P0 und P1. Die Sharpe-Werte (Tag 0,17–0,23) liegen weit unter der Schwelle, die bei so vielen Versuchen allein durch Zufall erreichbar ist (0,43) |
| PBO (CSCV) | ganzer Suchraum 0,46 (S = 10); Familie P0–P5 0,31 (S = 16) |
| Rolling Walk-forward (monatlich die bisher beste Variante wählen) | 3564 USD gegen immer-P0 3906 und immer-P1 4052 (1 Tick) → Auswahl nach Vergangenheit schadet |
| P1 − P0 je Tag (stationärer Bootstrap, 10 000 Wiederholungen) | +0,72 USD/Tag, 95 %-KI −8,96 bis +9,62 (1T); +0,85, KI −8,70 bis +9,73 (2T). Codex: +0,85, KI −8,81 bis +10,16 |
| Einzeltage entfernt | beide Varianten verlieren viele Bestehensfälle; ohne alle fünf Schlüsseltage bestehen P0 12 und P1 26 von 129 |
| Monat entfernt (LOMO) | **ohne Juli bestehen P0 19 und P1 nur 5 von 129** (1T) |
| Einstieg 1–3 Minuten später | Bestehen sinkt stark, **verlorene Konten entstehen** (P0 bis 36, P1 bis 29 von 129) |
| 10 %/20 % verpasste Fills | Median-Bestehen P0 49,5/39,5, P1 53/45; Spannweite je bis 0–77 |

**Fazit:** Weder P0 noch P1 hat nach Korrektur für die Suche einen statistisch belegbaren Vorteil. P1 sieht historisch etwas besser aus.
Dieser Vorsprung liegt im Rauschen und hängt an wenigen Wochen von Mai bis Juli.

## 2. Schlüsseltage (vollständige Neusimulation, 129 faire Starts, Bestehen bis Tag 60)

| Stress | P0 1T | P1 1T | P0 2T | P1 2T | Netto 1 MNQ P0 / P1 (1T) |
|---|---|---|---|---|---|
| Basis | 59 | 61 | 51 | 61 | 4386 / 4553 |
| ohne 25.06. | 49 | 50 | 41 | 50 | 3922 / 4089 |
| ohne 15.07. | 53 | 53 | 42 | 53 | 4093 / 4260 |
| ohne 31.07. | 39 | 57 | 30 | 57 | 3920 / 4257 |
| ohne 20.10. | 50 | 60 | 45 | 60 | 3959 / 4464 |
| ohne 13.11. | 59 | 61 | 51 | 61 | 4420 / **4086** |
| ohne 15.07., 31.07., 20.10. | 26 | 42 | 20 | 42 | 3029 / 3704 |
| ohne alle fünf | **12** | **26** | **10** | **25** | 2770 / 2944 |

**Codex-Befund geprüft:** 23 von 61 P1-Bestehensfällen (2 Ticks) haben den Bestehenstag 15.07. Ohne den 15.07. fällt P1 2T von 61 auf 53, P0 2T
von 51 auf 42. Unser Wert 42 stimmt mit Codex überein (`extra_july` 516/516 identisch). Ohne den 13.11. ist P1 netto schlechter als P0.

Neue bzw. verlorene Bestehensfälle von P1 gegenüber P0 (Basis): 16 neu / 14 verloren (1T), 21 neu / 11 verloren (2T).
**Zusätzliche Verlustkonten durch P1: keine** (0 verloren in allen Tagesstress-Zeilen).

## 3. Monat entfernt (LOMO, 1 Tick)

| ohne | Jan | Feb | Mär | Apr | Mai | Jun | **Jul** | Aug | Sep | Okt | Nov |
|---|---|---|---|---|---|---|---|---|---|---|---|
| P0 Bestehen | 59 | 59 | 59 | 59 | 59 | 59 | **19** | 39 | 47 | 40 | 52 |
| P1 Bestehen | 61 | 61 | 61 | 61 | 51 | 53 | **5** | 47 | 57 | 60 | 56 |

P1 verliert ohne Mai, Juni oder Juli, P0 ohne August bis Oktober. Beide stehen und fallen mit dem Juli.

## 4. Ausführung

| Stress | P0 1T Bestehen / verloren / Sperre | P1 1T Bestehen / verloren / Sperre |
|---|---|---|
| Basis | 59 / 0 / 1 | 61 / 0 / 0 |
| Slippage 0 / 3 / 4 Ticks | 66 / 51 / 51 | 64 / 61 / 61 |
| Gebühr 0,75 / 1,00 / 1,50 USD je Seite | 59 / 59 / 59 (2T bei 1,50: 51, Sperre 7) | 61 / 61 / 60 |
| Einstieg +1 Minute | 54 / **11** / 30 | 45 / **14** / 19 |
| Einstieg +2 Minuten | 43 / **16** / 25 | 45 / 1 / 21 |
| Einstieg +3 Minuten | 30 / **36** / 20 | 22 / **29** / 20 |
| 10 % Fills verpasst (100 Wiederholungen) | Median 49,5 (10–77), in 1 Wiederholung bis 3 verloren | Median 53 (20–64), nie verloren |
| 20 % Fills verpasst | Median 39,5 (0–77) | Median 45 (18–64) |
| ungünstige Ausführung in dünnen Sessions (als voller Stop) | 1 Session (02.04. NY), 1 Trade, −0,50 USD | 0 Trades |

Die Kombination aus Market-Einstieg auf die nächste Minute und engem strukturellen Stop ist **stark zeitkritisch**. Eine Minute
Verzögerung verwandelt Bestehensfälle in verlorene Konten. Das ist das größte praktische Risiko für den Demo- und Funded-Betrieb.
Hinweis zur Definition der dünnen Session: Wir zählen Sessions mit weniger Minutenkerzen als Fensterlänge − 5. Codex zählte 11 NY-Fenster
unter 150 Minuten – ein anderes Kriterium, nicht verglichen.

## 5. Varianten P2–P5 (Basis)

| Variante | Trades | Netto 1T | Bestehen 1T / 2T | Bemerkung |
|---|---|---|---|---|
| P2 nur Long | 87 | 300 | 0 / 0 (14 Sperren) | verworfen |
| P3 Tagesregel aus | 174 | 4777 | 55 / 49 | schlechter als P0 |
| P4 Sperre nur selbe Session | 173 | 4853 | 59 / 51 | gleich P0 |
| P5 Sperre nur selbe Richtung | 173 | 4853 | 59 / 51 | gleich P0 |

## 6. Methoden

- **White Reality Check / Hansen SPA:** stationärer Bootstrap (mittlere Blocklänge 5 Tage, 2000 Wiederholungen, Seed 13122026).
  - Familie A: alle 15 406 Versuche mit ≥ 5 Handelstagen gegen 0. Einschränkung: Die Versuche haben verschiedene Kontraktgrößen. RC ist
    deshalb nicht skalenfrei, SPA ist studentisiert.
  - Familie B: Tagesdifferenzen P1…P5 minus P0.
- **PBO:** CSCV nach Bailey u. a. (2017) auf der Tag-×-Versuch-Matrix aus den gespeicherten Trade-Listen der Registry.
- **DSR:** Bailey & López de Prado (2014) mit Schiefe und Kurtosis der Tagesrenditen. N = Versuche + 6; Varianz der Sharpe-Werte über alle Versuche.
- **Walk-forward:** ab Monat 4 jeden Monat die Variante mit dem besten bisherigen Netto wählen, nächsten Monat handeln.
- **Verpasste Fills:** zufällige Signale entfernen (Seed fest). Für P0 und P1 wird dieselbe Auswahl verwendet, dann voll neu simuliert.
- Vollständige Zeilen: `robustness.csv` (im Paket), Tabelle aller 170 Kennungen siehe Anhang.

## Anhang – alle Kennungen

| Kennung | Trades | Netto 1 MNQ | MaxDD | Pass60 (129 faire) | verloren | Risiko-Sperre | neu vs P0 | weg vs P0 |
| P0|1|base|ref | 172 | 4386.00 | 785.50 | 59 | 0 | 1 | 0 | 0 |
| P1|1|base|ref | 86 | 4553.00 | 558.00 | 61 | 0 | 0 | 16 | 14 |
| P2|1|base|ref | 87 | 300.00 | 1180.00 | 0 | 0 | 14 | 0 | 59 |
| P3|1|base|ref | 174 | 4777.00 | 785.50 | 55 | 0 | 1 | 0 | 4 |
| P4|1|base|ref | 173 | 4853.00 | 785.50 | 59 | 0 | 1 | 0 | 0 |
| P5|1|base|ref | 173 | 4853.00 | 785.50 | 59 | 0 | 1 | 0 | 0 |
| P0|1|drop_0625|ref | 171 | 3922.00 | 891.50 | 49 | 0 | 1 | 0 | 0 |
| P1|1|drop_0625|ref | 85 | 4089.00 | 558.00 | 50 | 0 | 0 | 15 | 14 |
| P2|1|drop_0625|ref | 87 | 300.00 | 1180.00 | 0 | 0 | 14 | 0 | 49 |
| P3|1|drop_0625|ref | 173 | 4313.00 | 891.50 | 45 | 0 | 1 | 0 | 4 |
| P4|1|drop_0625|ref | 172 | 4389.00 | 891.50 | 49 | 0 | 1 | 0 | 0 |
| P5|1|drop_0625|ref | 172 | 4389.00 | 891.50 | 49 | 0 | 1 | 0 | 0 |
| P0|1|drop_0715|ref | 171 | 4093.00 | 785.50 | 53 | 0 | 1 | 0 | 0 |
| P1|1|drop_0715|ref | 85 | 4260.00 | 558.00 | 53 | 0 | 0 | 14 | 14 |
| P2|1|drop_0715|ref | 87 | 300.00 | 1180.00 | 0 | 0 | 14 | 0 | 53 |
| P3|1|drop_0715|ref | 173 | 4484.00 | 785.50 | 49 | 0 | 1 | 0 | 4 |
| P4|1|drop_0715|ref | 172 | 4560.00 | 785.50 | 53 | 0 | 1 | 0 | 0 |
| P5|1|drop_0715|ref | 172 | 4560.00 | 785.50 | 53 | 0 | 1 | 0 | 0 |
| P0|1|drop_0731|ref | 170 | 3919.50 | 785.50 | 39 | 0 | 1 | 0 | 0 |
| P1|1|drop_0731|ref | 85 | 4257.00 | 558.00 | 57 | 0 | 0 | 32 | 14 |
| P2|1|drop_0731|ref | 86 | 129.50 | 1350.50 | 0 | 0 | 14 | 0 | 39 |
| P3|1|drop_0731|ref | 172 | 4310.50 | 785.50 | 35 | 0 | 1 | 0 | 4 |
| P4|1|drop_0731|ref | 171 | 4386.50 | 785.50 | 39 | 0 | 1 | 0 | 0 |
| P5|1|drop_0731|ref | 171 | 4386.50 | 785.50 | 39 | 0 | 1 | 0 | 0 |
| P0|1|drop_1020|ref | 169 | 3959.00 | 785.50 | 50 | 0 | 1 | 0 | 0 |
| P1|1|drop_1020|ref | 85 | 4464.00 | 558.00 | 60 | 0 | 0 | 16 | 6 |
| P2|1|drop_1020|ref | 85 | -38.00 | 1180.00 | 0 | 0 | 14 | 0 | 50 |
| P3|1|drop_1020|ref | 171 | 4350.00 | 785.50 | 50 | 0 | 1 | 0 | 0 |
| P4|1|drop_1020|ref | 170 | 4426.00 | 785.50 | 50 | 0 | 1 | 0 | 0 |
| P5|1|drop_1020|ref | 170 | 4426.00 | 785.50 | 50 | 0 | 1 | 0 | 0 |
| P0|1|drop_1113|ref | 171 | 4420.00 | 785.50 | 59 | 0 | 1 | 0 | 0 |
| P1|1|drop_1113|ref | 85 | 4086.00 | 558.00 | 61 | 0 | 0 | 16 | 14 |
| P2|1|drop_1113|ref | 86 | 334.00 | 1180.00 | 0 | 0 | 14 | 0 | 59 |
| P3|1|drop_1113|ref | 172 | 4344.00 | 785.50 | 55 | 0 | 1 | 0 | 4 |
| P4|1|drop_1113|ref | 171 | 4420.00 | 785.50 | 59 | 0 | 1 | 0 | 0 |
| P5|1|drop_1113|ref | 171 | 4420.00 | 785.50 | 59 | 0 | 1 | 0 | 0 |
| P0|1|drop_all5|ref | 164 | 2769.50 | 891.50 | 12 | 0 | 1 | 0 | 0 |
| P1|1|drop_all5|ref | 81 | 2944.00 | 558.00 | 26 | 0 | 0 | 24 | 10 |
| P2|1|drop_all5|ref | 83 | -174.50 | 1350.50 | 0 | 0 | 14 | 0 | 12 |
| P3|1|drop_all5|ref | 165 | 2693.50 | 891.50 | 12 | 0 | 1 | 0 | 0 |
| P4|1|drop_all5|ref | 164 | 2769.50 | 891.50 | 12 | 0 | 1 | 0 | 0 |
| P5|1|drop_all5|ref | 164 | 2769.50 | 891.50 | 12 | 0 | 1 | 0 | 0 |
| P0|1|drop_three|ref | 166 | 3028.50 | 891.50 | 26 | 0 | 1 | 0 | 0 |
| P1|1|drop_three|ref | 83 | 3704.00 | 558.00 | 42 | 0 | 0 | 22 | 6 |
| P2|1|drop_three|ref | 84 | -208.50 | 1350.50 | 0 | 0 | 14 | 0 | 26 |
| P3|1|drop_three|ref | 168 | 3419.50 | 891.50 | 26 | 0 | 1 | 0 | 0 |
| P4|1|drop_three|ref | 167 | 3495.50 | 891.50 | 26 | 0 | 1 | 0 | 0 |
| P5|1|drop_three|ref | 167 | 3495.50 | 891.50 | 26 | 0 | 1 | 0 | 0 |
| P0|2|base|ref | 172 | 4232.00 | 805.50 | 51 | 0 | 4 | 0 | 0 |
| P1|2|base|ref | 86 | 4429.00 | 566.00 | 61 | 0 | 0 | 21 | 11 |
| P2|2|base|ref | 87 | 271.00 | 1211.00 | 0 | 0 | 14 | 0 | 51 |
| P3|2|base|ref | 174 | 4623.00 | 805.50 | 49 | 0 | 4 | 0 | 2 |
| P4|2|base|ref | 173 | 4700.00 | 805.50 | 51 | 0 | 4 | 0 | 0 |
| P5|2|base|ref | 173 | 4700.00 | 805.50 | 51 | 0 | 4 | 0 | 0 |
| P0|2|drop_0625|ref | 171 | 3767.00 | 914.50 | 41 | 0 | 4 | 0 | 0 |
| P1|2|drop_0625|ref | 85 | 3964.00 | 567.00 | 50 | 0 | 0 | 20 | 11 |
| P2|2|drop_0625|ref | 87 | 271.00 | 1211.00 | 0 | 0 | 14 | 0 | 41 |
| P3|2|drop_0625|ref | 173 | 4158.00 | 914.50 | 39 | 0 | 4 | 0 | 2 |
| P4|2|drop_0625|ref | 172 | 4235.00 | 914.50 | 41 | 0 | 4 | 0 | 0 |
| P5|2|drop_0625|ref | 172 | 4235.00 | 914.50 | 41 | 0 | 4 | 0 | 0 |
| P0|2|drop_0715|ref | 171 | 3938.00 | 805.50 | 42 | 0 | 4 | 0 | 0 |
| P1|2|drop_0715|ref | 85 | 4135.00 | 566.00 | 53 | 0 | 0 | 22 | 11 |
| P2|2|drop_0715|ref | 87 | 271.00 | 1211.00 | 0 | 0 | 14 | 0 | 42 |
| P3|2|drop_0715|ref | 173 | 4329.00 | 805.50 | 40 | 0 | 4 | 0 | 2 |
| P4|2|drop_0715|ref | 172 | 4406.00 | 805.50 | 42 | 0 | 4 | 0 | 0 |
| P5|2|drop_0715|ref | 172 | 4406.00 | 805.50 | 42 | 0 | 4 | 0 | 0 |
| P0|2|drop_0731|ref | 170 | 3765.50 | 805.50 | 30 | 0 | 4 | 0 | 0 |
| P1|2|drop_0731|ref | 85 | 4132.00 | 566.00 | 57 | 0 | 0 | 38 | 11 |
| P2|2|drop_0731|ref | 86 | 101.50 | 1380.50 | 0 | 0 | 14 | 0 | 30 |
| P3|2|drop_0731|ref | 172 | 4156.50 | 805.50 | 28 | 0 | 4 | 0 | 2 |
| P4|2|drop_0731|ref | 171 | 4233.50 | 805.50 | 30 | 0 | 4 | 0 | 0 |
| P5|2|drop_0731|ref | 171 | 4233.50 | 805.50 | 30 | 0 | 4 | 0 | 0 |
| P0|2|drop_1020|ref | 169 | 3802.00 | 805.50 | 45 | 0 | 4 | 0 | 0 |
| P1|2|drop_1020|ref | 85 | 4339.00 | 566.00 | 60 | 0 | 0 | 21 | 6 |
| P2|2|drop_1020|ref | 85 | -69.00 | 1211.00 | 0 | 0 | 14 | 0 | 45 |
| P3|2|drop_1020|ref | 171 | 4193.00 | 805.50 | 45 | 0 | 4 | 0 | 0 |
| P4|2|drop_1020|ref | 170 | 4270.00 | 805.50 | 45 | 0 | 4 | 0 | 0 |
| P5|2|drop_1020|ref | 170 | 4270.00 | 805.50 | 45 | 0 | 4 | 0 | 0 |
| P0|2|drop_1113|ref | 171 | 4267.00 | 805.50 | 51 | 0 | 4 | 0 | 0 |
| P1|2|drop_1113|ref | 85 | 3961.00 | 566.00 | 61 | 0 | 0 | 21 | 11 |
| P2|2|drop_1113|ref | 86 | 306.00 | 1211.00 | 0 | 0 | 14 | 0 | 51 |
| P3|2|drop_1113|ref | 172 | 4190.00 | 805.50 | 49 | 0 | 4 | 0 | 2 |
| P4|2|drop_1113|ref | 171 | 4267.00 | 805.50 | 51 | 0 | 4 | 0 | 0 |
| P5|2|drop_1113|ref | 171 | 4267.00 | 805.50 | 51 | 0 | 4 | 0 | 0 |
| P0|2|drop_all5|ref | 164 | 2611.50 | 914.50 | 10 | 0 | 4 | 0 | 0 |
| P1|2|drop_all5|ref | 81 | 2815.00 | 567.00 | 25 | 0 | 0 | 25 | 10 |
| P2|2|drop_all5|ref | 83 | -203.50 | 1380.50 | 0 | 0 | 14 | 0 | 10 |
| P3|2|drop_all5|ref | 165 | 2534.50 | 914.50 | 10 | 0 | 4 | 0 | 0 |
| P4|2|drop_all5|ref | 164 | 2611.50 | 914.50 | 10 | 0 | 4 | 0 | 0 |
| P5|2|drop_all5|ref | 164 | 2611.50 | 914.50 | 10 | 0 | 4 | 0 | 0 |
| P0|2|drop_three|ref | 166 | 2870.50 | 914.50 | 20 | 0 | 4 | 0 | 0 |
| P1|2|drop_three|ref | 83 | 3577.00 | 567.00 | 42 | 0 | 0 | 28 | 6 |
| P2|2|drop_three|ref | 84 | -238.50 | 1380.50 | 0 | 0 | 14 | 0 | 20 |
| P3|2|drop_three|ref | 168 | 3261.50 | 914.50 | 20 | 0 | 4 | 0 | 0 |
| P4|2|drop_three|ref | 167 | 3338.50 | 914.50 | 20 | 0 | 4 | 0 | 0 |
| P5|2|drop_three|ref | 167 | 3338.50 | 914.50 | 20 | 0 | 4 | 0 | 0 |
| P0|1|lomo_2026-01|ref | 161 | 4110.00 | 785.50 | 59 | 0 | 1 | 0 | 0 |
| P1|1|lomo_2026-01|ref | 81 | 4606.00 | 558.00 | 61 | 0 | 0 | 16 | 14 |
| P0|1|lomo_2026-02|ref | 162 | 4167.50 | 785.50 | 59 | 0 | 1 | 0 | 0 |
| P1|1|lomo_2026-02|ref | 82 | 4183.00 | 558.00 | 61 | 0 | 0 | 16 | 14 |
| P0|1|lomo_2026-03|ref | 155 | 4400.00 | 529.50 | 59 | 0 | 1 | 0 | 0 |
| P1|1|lomo_2026-03|ref | 75 | 4368.50 | 558.00 | 61 | 0 | 0 | 16 | 14 |
| P0|1|lomo_2026-04|ref | 160 | 4351.00 | 820.50 | 59 | 0 | 3 | 0 | 0 |
| P1|1|lomo_2026-04|ref | 81 | 4657.00 | 372.50 | 61 | 0 | 0 | 16 | 14 |
| P0|1|lomo_2026-05|ref | 155 | 4506.00 | 612.00 | 59 | 0 | 0 | 0 | 0 |
| P1|1|lomo_2026-05|ref | 76 | 4442.50 | 509.00 | 51 | 0 | 0 | 6 | 14 |
| P0|1|lomo_2026-06|ref | 160 | 4271.00 | 785.50 | 59 | 0 | 0 | 0 | 0 |
| P1|1|lomo_2026-06|ref | 79 | 4253.50 | 558.00 | 53 | 0 | 0 | 8 | 14 |
| P0|1|lomo_2026-07|ref | 156 | 3163.00 | 785.50 | 19 | 0 | 1 | 0 | 0 |
| P1|1|lomo_2026-07|ref | 78 | 3237.00 | 558.00 | 5 | 0 | 0 | 0 | 14 |
| P0|1|lomo_2026-08|ref | 146 | 3892.50 | 785.50 | 39 | 0 | 1 | 0 | 0 |
| P1|1|lomo_2026-08|ref | 73 | 3931.50 | 558.00 | 47 | 0 | 0 | 19 | 11 |
| P0|1|lomo_2026-09|ref | 166 | 4221.00 | 785.50 | 47 | 0 | 1 | 0 | 0 |
| P1|1|lomo_2026-09|ref | 83 | 4238.00 | 558.00 | 57 | 0 | 0 | 15 | 5 |
| P0|1|lomo_2026-10|ref | 147 | 3345.50 | 785.50 | 40 | 0 | 1 | 0 | 0 |
| P1|1|lomo_2026-10|ref | 76 | 4271.00 | 558.00 | 60 | 0 | 0 | 20 | 0 |
| P0|1|lomo_2026-11|ref | 152 | 3432.50 | 785.50 | 52 | 0 | 1 | 0 | 0 |
| P1|1|lomo_2026-11|ref | 76 | 3342.00 | 558.00 | 56 | 0 | 0 | 16 | 12 |
| P0|2|lomo_2026-01|ref | 161 | 3957.00 | 805.50 | 51 | 0 | 4 | 0 | 0 |
| P1|2|lomo_2026-01|ref | 81 | 4483.00 | 566.00 | 61 | 0 | 0 | 21 | 11 |
| P0|2|lomo_2026-02|ref | 162 | 4015.50 | 805.50 | 51 | 0 | 4 | 0 | 0 |
| P1|2|lomo_2026-02|ref | 82 | 4059.00 | 566.00 | 61 | 0 | 0 | 21 | 11 |
| P0|2|lomo_2026-03|ref | 155 | 4251.00 | 542.50 | 51 | 0 | 1 | 0 | 0 |
| P1|2|lomo_2026-03|ref | 75 | 4245.50 | 566.00 | 61 | 0 | 0 | 21 | 11 |
| P0|2|lomo_2026-04|ref | 160 | 4201.00 | 836.50 | 51 | 0 | 3 | 0 | 0 |
| P1|2|lomo_2026-04|ref | 81 | 4536.00 | 380.50 | 61 | 0 | 0 | 21 | 11 |
| P0|2|lomo_2026-05|ref | 155 | 4359.00 | 627.00 | 51 | 0 | 0 | 0 | 0 |
| P1|2|lomo_2026-05|ref | 76 | 4320.50 | 515.00 | 51 | 0 | 0 | 11 | 11 |
| P0|2|lomo_2026-06|ref | 160 | 4121.00 | 805.50 | 51 | 0 | 3 | 0 | 0 |
| P1|2|lomo_2026-06|ref | 79 | 4132.50 | 566.00 | 53 | 0 | 0 | 13 | 11 |
| P0|2|lomo_2026-07|ref | 156 | 3007.00 | 805.50 | 16 | 0 | 4 | 0 | 0 |
| P1|2|lomo_2026-07|ref | 78 | 3107.00 | 566.00 | 5 | 0 | 0 | 0 | 11 |
| P0|2|lomo_2026-08|ref | 146 | 3862.50 | 805.50 | 39 | 0 | 4 | 0 | 0 |
| P1|2|lomo_2026-08|ref | 73 | 3924.50 | 566.00 | 47 | 0 | 0 | 19 | 11 |
| P0|2|lomo_2026-09|ref | 166 | 4067.00 | 805.50 | 43 | 0 | 4 | 0 | 0 |
| P1|2|lomo_2026-09|ref | 83 | 4111.00 | 566.00 | 50 | 0 | 0 | 14 | 7 |
| P0|2|lomo_2026-10|ref | 147 | 3196.50 | 805.50 | 35 | 0 | 4 | 0 | 0 |
| P1|2|lomo_2026-10|ref | 76 | 4153.00 | 566.00 | 60 | 0 | 0 | 25 | 0 |
| P0|2|lomo_2026-11|ref | 152 | 3282.50 | 805.50 | 44 | 0 | 4 | 0 | 0 |
| P1|2|lomo_2026-11|ref | 76 | 3218.00 | 566.00 | 56 | 0 | 0 | 21 | 9 |
| P0|0|base|slip0 | 172 | 4921.50 | 766.00 | 66 | 0 | 0 | 0 | 0 |
| P0|3|base|slip3 | 172 | 4194.00 | 825.50 | 51 | 0 | 4 | 0 | 0 |
| P0|4|base|slip4 | 172 | 4156.00 | 845.50 | 51 | 0 | 4 | 0 | 0 |
| P0|1|base|fee0.75 | 172 | 4300.00 | 802.50 | 59 | 0 | 4 | 0 | 0 |
| P0|2|base|fee0.75 | 172 | 4146.00 | 822.50 | 51 | 0 | 4 | 0 | 0 |
| P0|1|base|fee1.00 | 172 | 4214.00 | 819.50 | 59 | 0 | 4 | 0 | 0 |
| P0|2|base|fee1.00 | 172 | 4060.00 | 839.50 | 51 | 0 | 4 | 0 | 0 |
| P0|1|base|fee1.50 | 172 | 4042.00 | 853.50 | 59 | 0 | 4 | 0 | 0 |
| P0|2|base|fee1.50 | 172 | 3888.00 | 873.50 | 51 | 0 | 7 | 0 | 0 |
| P0|1|base|delay1 | 168 | 3672.50 | 1711.50 | 54 | 11 | 30 | 0 | 0 |
| P0|2|base|delay1 | 168 | 3610.50 | 1738.50 | 54 | 30 | 15 | 0 | 0 |
| P0|1|base|delay2 | 162 | 3678.50 | 1378.50 | 43 | 16 | 25 | 0 | 0 |
| P0|2|base|delay2 | 162 | 3571.00 | 1461.00 | 42 | 20 | 25 | 0 | 0 |
| P0|1|base|delay3 | 153 | 1657.00 | 2622.00 | 30 | 36 | 20 | 0 | 0 |
| P0|2|base|delay3 | 153 | 1584.00 | 2658.00 | 30 | 39 | 17 | 0 | 0 |
| P1|0|base|slip0 | 86 | 4742.00 | 550.00 | 64 | 0 | 0 | 0 | 0 |
| P1|3|base|slip3 | 86 | 4421.00 | 574.00 | 61 | 0 | 0 | 0 | 0 |
| P1|4|base|slip4 | 86 | 4413.00 | 582.00 | 61 | 0 | 0 | 0 | 0 |
| P1|1|base|fee0.75 | 86 | 4510.00 | 562.00 | 61 | 0 | 0 | 0 | 0 |
| P1|2|base|fee0.75 | 86 | 4386.00 | 570.00 | 61 | 0 | 0 | 0 | 0 |
| P1|1|base|fee1.00 | 86 | 4467.00 | 566.00 | 61 | 0 | 0 | 0 | 0 |
| P1|2|base|fee1.00 | 86 | 4343.00 | 574.00 | 61 | 0 | 0 | 0 | 0 |
| P1|1|base|fee1.50 | 86 | 4381.00 | 574.00 | 60 | 0 | 0 | 0 | 0 |
| P1|2|base|fee1.50 | 86 | 4257.00 | 582.00 | 60 | 0 | 0 | 0 | 0 |
| P1|1|base|delay1 | 84 | 3903.50 | 1027.00 | 45 | 14 | 19 | 0 | 0 |
| P1|2|base|delay1 | 84 | 3873.50 | 1042.00 | 45 | 13 | 18 | 0 | 0 |
| P1|1|base|delay2 | 80 | 3733.50 | 888.50 | 45 | 1 | 21 | 0 | 0 |
| P1|2|base|delay2 | 80 | 3711.50 | 902.50 | 45 | 1 | 21 | 0 | 0 |
| P1|1|base|delay3 | 78 | 1746.00 | 1845.50 | 22 | 29 | 20 | 0 | 0 |
| P1|2|base|delay3 | 78 | 1708.00 | 1867.50 | 22 | 31 | 20 | 0 | 0 |
