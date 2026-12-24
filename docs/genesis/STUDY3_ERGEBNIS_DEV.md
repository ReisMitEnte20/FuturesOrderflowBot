# GENESIS Studie 3 – Ergebnis DEV (01.01.2021–30.06.2024)

- **Protokoll:** `STUDY3_PROTOKOLL.md`.
  - Lock `STUDY3_PROTOKOLL.lock.json`, eingefroren 24.12.2026 00:20:44 UTC **vor** dem Lauf, bei 26 Experimentläufen.
  - `verify_freeze`: ok, keine Datei geändert.
- **Bericht:** `A:/FOB-Data/_state/research/study3/study3_report_DEV.json`, nicht im Repo.
- **Experimentlog:** 4 Einträge `STUDY3/G11/HIGH`, `/G11/LOW`, `/G20/RES`, `/G20/RAW`. Das Log hat jetzt 30 Zeilen
  (29 Strategien/Konfigurationen).
- **Umfang:** 886 gültige DEV-Tage (2021-01-04 … 2024-06-28), davon 846 gehandelt; 40.372 gültige 30-min-Fenster.
- **Primärkonfiguration:** 1 MNQ, Slippage 1 Tick, Latenz 250 ms, Haltedauer bis 30 min.

## Kurzfassung

**Kein Überlebender.** Beide Primärvarianten verlieren netto in jeder Sensitivität. Das Kill-Kriterium ist erreicht: G11/HIGH ist in
3 von 4 DEV-Jahren negativ, G20/RES in 4 von 4. VAL und FINAL bleiben geschlossen. Es gibt keine Nachoptimierung.

| Variante | Rolle | Trades | Trefferquote | PF | Erwartung (USD) | Netto M0 (USD) | Netto S2 (USD) | Kontrolle p | Mechanismus-p | Holm |
|---|---|---|---|---|---|---|---|---|---|---|
| G11/HIGH | Primär 1 | 3.619 | 34,8 % | 0,883 | −1,58 | −5.718,82 | −8.877,82 | 0,15 | 0,860 | 1,00 |
| G11/LOW | Kontrast | 1.289 | 26,8 % | 0,842 | −1,42 | −1.834,92 | −3.040,92 | 0,25 | – | – |
| G20/RES | Primär 2 | 4.094 | 46,3 % | 0,903 | −1,13 | −4.628,32 | −7.861,04 | 0,00 | 0,081 | 1,00 |
| G20/RAW | Kontrast | 3.836 | 29,1 % | 0,834 | −2,17 | −8.339,58 | −11.955,08 | 0,45 | – | – |

Block-Bootstrap-p (Tagesnetto, H1: Mittel > 0): G11/HIGH 0,998; G20/RES 0,991.

## Gate je Primärvariante

| Kriterium | G11/HIGH | G20/RES |
|---|---|---|
| ≥ 200 Trades | ja | ja |
| PF ≥ 1,10 | nein (0,88) | nein (0,90) |
| Erwartung > 0 | nein | nein |
| netto S2 > 0 | nein | nein |
| Kontrolle p < 0,10 | nein (0,15) | ja (0,00) |
| Holm ≤ 0,20 | nein (1,00) | nein (1,00) |
| Mechanismus-p < 0,10 | nein (0,86) | ja (0,081) |
| Kill: < 2 negative Jahre | nein (3) | nein (4) |

## G11 – Hawkes-Endogenität

- **n̂ (Momenten-Proxy):** Median 0,67, q10 0,47, q90 0,83. Die Werte liegen in der Größenordnung, die die Literatur für E-mini-Futures
  nennt (mit bekannter Aufwärtsverzerrung).
- **Pflicht-Regression:** n = 37.654 Fensterpaare, Newey-West, 5 Lags.
  - Interaktion `n̂·r` b₅ = +0,100 (SE 0,093), t = +1,08, einseitiges p(b₅ < 0) = 0,86.
  - **Die Endogenität verstärkt die Umkehr nicht.** Das Vorzeichen ist sogar entgegen der Hypothese.
  - `r` allein: b₁ = −0,073 (SE 0,070), nicht signifikant.
- **Vergleich HIGH − LOW:** −0,16 USD je Trade, t −0,17. Kein Unterschied.
- **Segmente:** RTH −5.099 USD (PF 0,77), Nacht −620 USD (PF 0,98). Jahre: 2021 −3.148, 2022 +207, 2023 −1.260,
  2024-H1 −1.518 USD.

## G20 – Propagator-Residuum (aggregierte Variante, β je Bucket aus Vortagen)

- **Umkehr gegen den flussungedeckten Teil vs. reine Renditeumkehr:**
  - +1,04 USD je Trade besser, Welch t 1,40, p 0,081.
  - Zufallsrichtung: Mittel je Seed −8.526 USD, echte Variante −4.628 USD.
  - **Deutung:** Das Residuum enthält etwas Information. Sie ist aber weit kleiner als die Kosten: Die Gebühren allein betragen
    3.193 USD bei 4.094 Trades, dazu kommt die Slippage.
- **Netto negativ in allen vier Jahren:** 2021 −1.727, 2022 −453, 2023 −1.116, 2024-H1 −1.332 USD.
- **G20/RAW (reine Renditeumkehr):** bestätigt das frühere Verwerfen. RTH −8.581 USD (PF 0,64); nachts etwa null (+241 USD, PF 1,01).

## Folgerung

1. **Umkehr auf 30-min-Skala:** Sie ist im MNQ 2021–06/2024 nach Kosten **nicht** handelbar, weder bedingt auf Endogenität (G11) noch
   auf flussungedeckte Bewegung (G20).
   - G20 schlägt Zufall und reine Umkehr leicht. Der Abstand reicht nicht annähernd für die Kosten.
   - Daraus wird **keine** neue Variante abgeleitet (z. B. „nur nachts“ oder „nur Short“): Das wäre eine Auswahl nach Sicht.
2. **Bilanz der Umkehr-Familie:**
   - Studie 2: Minutenskala, G05/G08.
   - Studie 3: 30-min-Skala, G11/G20.
   - Beide zusammen mit P1/ORACLE: Die Umkehr-Mechanismen auf Trades-only-Daten sind auf DEV durchgehend negativ nach Kosten.
3. **Mehrfachtest-Bilanz:** 30 Läufe / 29 Konfigurationen im Experimentlog. Jeder künftige Kandidat muss gegen diese Zahl korrigiert
   werden.
