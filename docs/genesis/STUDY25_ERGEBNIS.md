# Studie 25 — Ergebnis (strenge Abfolge Retest → Absorption in der Zone → Aggression, 4RxV + 1 min + 5 min + HVN, MNQ)

- **Protokoll:** `STUDY25_PROTOKOLL.md`, eingefroren als STUDY25-v1 am 25.12.2026 07:43 UTC (experimentRunsAtFreeze 114).
- **Register-Einträge:** 115 (DEV, development), 116 (2019, robustness), 117 (2020, stress).
- **Lauf am 25.12.2026:**
  - DEV: 886 Tage (2021-01-04..2024-06-28) mit **450 echten Abfolgen** (0,51 je Tag) und 456 Placebo-Abfolgen;
  - Robustheit: 418 Tage (2019-05-06..2020-12-31).
- **Rohbericht (lokal):** `A:/FOB-Data/_state/research/study25/study25_report.json`.

## Ergebnis: Gate nicht bestanden

**Walk-Forward:** 3 Folds, 144 Varianten je Fold, Auswahl nur auf dem Training.

| Fold (Test) | zulässig | Auswahl | Training | Test (OOS) |
|---|---|---|---|---|
| 2022 | 0 von 123 | – (keine Regel zulässig) | – | – |
| 2023 | 26 von 144 | X1 \| ALL \| vol | 115 Trades, +1.852 USD, PF 1,89 (t 2,30) | 35 Trades, **−312 USD**, PF 0,63 |
| 2024 H1 | 16 von 144 | X1 \| ALL \| dayt | 226 Trades, +1.704 USD, PF 1,36 (t 1,79) | 39 Trades, **+101 USD**, PF 1,11 |

| OOS gesamt | Wert | Gate |
|---|---|---|
| Trades | 74 | ≥ 100 ✘ |
| Netto S1 / bei 0,87 $ je Seite | −212 / −283 USD | > 0 ✘ |
| PF S1 | 0,88 | ≥ 1,15 ✘ |
| Jahre | 2022 kein Trade · 2023 −312 · 2024 H1 +101 | jedes Jahr > 0 ✘ |
| Ohne die 5 besten Tage | −864 USD | (beschreibend) |
| Max. Drawdown | 610 USD | |
| Bootstrap p / Zufallsregel p / Zufallsrichtung p | 0,66 / 0,79 / 0,35 | ✘ / ✘ / ✘ |
| Placebo-Zonen mit denselben Regeln (OOS) | +187 USD | besser als echt |

**Robustheit 2019/2020** (Regel aus Fold 3: X1 | ALL | dayt): 52 Trades, −72 USD, PF 0,94 (2019 −12, 2020 −60). 3 von 4 Bedingungen
verfehlt.

**Bewertung:** Alle sieben DEV-Bedingungen sind verfehlt, ebenso das Robustheits-Gate. **Die Studie ist durchgefallen, VAL bleibt zu.**

## Was der Lauf zeigt (beschreibend, in-sample, kein Gate)

1. **Strenge erreicht.**
   - 0,51 Abfolgen je Tag (Probe Jan.–März 2021: 0,56).
   - Jede hat Retest von außen, Heavy Absorption mit Zelle in derselben Zone (± 4 Ticks laut Protokoll) und Delta-Erholung
     (Min-/Max-Delta je 4RxV-Kerze wie in ATAS), Bruch der Absorptionskerze und Aggressions-Delta ≥ Q80.
   - Der Fehler aus Studie 23 (Absorption nur gezählt, nie verlangt) ist damit behoben. Kontroll-GIFs zeigen das je Trade
     (Kerzenstatistik mit Δ, Min-Δ, Max-Δ, Volumen).
2. **Grundeinstellung X1 | ALL | ohne Filter** (vorab als beschreibend festgelegt, keine Auswahl):
   - DEV: 444 Trades, **+1.959 USD**, PF 1,20, bei 0,87 $ je Seite +1.533, Bootstrap **p = 0,076** (nicht signifikant), max. Drawdown
     859 USD.
   - Jahre: 2021 −458, 2022 +1.733, 2023 +189, 2024 H1 +496. Long +1.837, Short +123.
   - Robustheit: 95 Trades, +129 USD, PF 1,06 (2019 −112, 2020 +241).
   - Rund 4,40 USD je Trade bei rund 0,5 Trades je Tag, also etwa 45 USD im Monat je MNQ. Ein Monatsziel von 1.000–1.500 USD läge
     davon weit entfernt, selbst wenn der Effekt echt wäre.
3. **24-Stunden-Bot gegen nur relevante Sessions** (Nutzerfrage). Ohne Filter ist ALL in allen drei Ausstiegen besser:
   - X1: ALL +1.959, NY +286, LN +603;
   - X2: ALL +1.455, NY +423, LN +900;
   - X3: ALL +1.240, NY +35, LN +8.

   Der Zusatz kommt fast ganz aus ASIA (+1.357 bei X1).
4. **Placebo-Zonen** (echte Zonen ±48 Ticks verschoben, gleiche Abfolge):
   - X1 | ALL: echt +1.959 gegen Placebo +545.
   - Nach Block: ASIA echt +1.357 / Placebo −522, LONDON +316 / −386, **NY +286 / +1.454**.
   - In New York tragen die POI-Zonen also nichts bei. Dort ist die Abfolge an beliebigen Preisen mindestens so gut.
5. **Ausstiege:**
   - DEV: X1 Struktur +1.959, X2 Orderflow-Zone +1.455, X3 Ziel 2R +1.240.
   - 2019/2020: X1 +129, X2 −166, X3 +220.
   - Kein Ausstieg ist durchgehend besser.
6. **Zonenarten** (X1 | ALL; ein Trade kann mehreren Arten angehören):
   - H15: 331 Trades, +1.353, PF 1,19;
   - ON: 29 Trades, +337, PF 1,53;
   - PD: 44 Trades, +117, PF 1,10;
   - H60: 118 Trades, −151, PF 0,95;
   - H30: 195 Trades, −50, PF 0,99.
7. **Merkmale** (X1 | ALL, DEV in-sample, Netto je Trade mit / ohne):
   - st5 7,69 / 1,98; dayt 6,74 / 1,04; vol 10,45 / 0,74; bub 6,50 / 1,26;
   - d300 2,50 / 7,21 (umgekehrt).
   - Genau diese in-sample-Unterschiede hat die Walk-Forward-Auswahl genutzt: „vol" wurde für 2023 gewählt und verlor OOS. Sie
     sind daher kein Beleg.

## Folgen

- **Kein Kandidat.** Nach dem vorab festgelegten Verfahren ist die These auf DEV gescheitert; VAL bleibt geschlossen.
- **Die Grundeinstellung ist schwach positiv, aber nicht signifikant.** Sie ist in 2021 und 2019 negativ, kommt überwiegend aus ASIA und
  von Long-Trades, und in NY schlagen die Placebo-Zonen die echten.
  - Jede Folgeidee daraus (z. B. „nur ASIA/LONDON", „ohne Zonen-Pflicht in NY") wäre nachträglich auf verbrauchten DEV-Daten gefunden.
  - Sie wäre nur mit neuen Daten prüfbar, etwa mit den Forward-Daten ab 14.12.2026 oder einem eigenen Protokoll mit Freigabe für VAL.
- **Was trotzdem bleibt:**
  - Engine mit mehreren Chartansichten gleichzeitig (4RxV mit Min-/Max-Delta, Footprint und Heavy Absorption; 1 min mit Bubbles;
    5 min mit SuperTrend; HVN 15/30/60);
  - Positionsmanager v2 (Fill jenseits des Stops, Sweep-Stop);
  - Trailing an Struktur bzw. Orderflow-Zone;
  - unabhängige Nachrechnung je Trade.

  Alles ist getestet (27 Unit-Tests) und für weitere Thesen wiederverwendbar.
- **Grenzen:**
  - Absorption wird nur aus Trades erkannt (kein Orderbuch). Der DOM-Rekorder ist gebaut, aber nicht installiert; er bräuchte Freigabe
    und einen ATAS-Neustart.
  - Die Heavy-Absorption-Parameter des Nutzers sind nicht bekannt (k = 3, L = 100, Minimum 100 wie in früheren Studien).
