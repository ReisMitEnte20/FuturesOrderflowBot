# PROJECT ALPHA – Lucid-Regeln, Evaluation und Funded-Geldprognose

Stand 2026-12-13. Nur Simulation; keine Kaufempfehlung, keine Handelsfreigabe. 1.400 USD/Monat ist ein Forschungsziel, keine Erwartung.

## Regelprüfung (offizielle Quellen, gelesen 2026-12-13)

Alle Artikel unter `support.lucidtrading.com` waren öffentlich lesbar (HTTP 200). Geprüft: LucidFlex (12945790 Evaluation, 12945795 Funded, 12945796 Payouts,
12945805 Consistency, 12945808 Scaling, 12945815 Drawdown, 16226050 Customization) und LucidPro (12890029, 12890069, 12890092, 12890109, 12890122, 12890136, 16226068),
dazu 11404632 (Inaktivität), 11404728 (sonstige Aktivitäten), 11404729 (Handelszeiten).

| Regel | Simulation | Offiziell | Status |
|---|---|---|---|
| Ziel / MLL (beide 50K) | 3.000 / 2.000 EOD trailing | gleich | ✔ |
| MLL-Fixierung | min(Hoch-EOD − 2.000; 50.100), fest nach Auszahlung | „locks at the initial balance plus $100“ (ab 52.100), nach Auszahlung „Locked MLL Balance“ | ✔ |
| Flex DLL | 1.200 (Nutzereinstellung) | optional, Soft Breach, **Betrag nicht veröffentlicht** | getrennt gerechnet (Flex mit/ohne DLL) |
| Flex Evaluation | Consistency 40 %, min. 3 Tage, max. 40 Micros | gleich; zusätzlich Add-on 50 % / 2 Tage | ✔ (Add-on nicht simuliert) |
| Flex Funded | keine Consistency, Scaling 20/30/40 Micros | gleich | ✔ |
| Flex Auszahlung | 5 Tage ≥ 150, Zyklus > 0, min. 500, 50 % bis 2.000, 90 %, max. 5, 2 Werktage | gleich | ✔ |
| Pro DLL / Evaluation | 1.200 fest; keine Consistency; ab 1 Tag | gleich | ✔ |
| Pro Funded | Puffer 52.100, Consistency 40 %/Zyklus, min. 500, 2.000 dann 2.500, 90 %, kein Scaling | gleich | ✔ |
| Pro LucidScale-DLL | 60 % des höchsten EOD-Gewinns über 52.100 | Artikel: „Highest end-of-day account profit × 60 %“; Tabelle: „60 % of Peak EOD Balance“ – Basis widersprüchlich | **offen** (betrifft nur Pro-Funded über 52.100) |
| Neu gefunden | – | Positionen bis 16:45 ET schließen (Auto-Close, kein Bruch); News-Handel erlaubt; Inaktivität 30 Tage; Intraday-Auszahlung nur mit DLL | ohne Einfluss auf London/NY-Vormittag |

MNQ-Gebühr je Seite steht in keinem der Artikel; die Simulation nutzt 0,50 USD aus `config/propfirms/lucid-eval30.json` (geprüft 2026-12-07).
**Meine persönliche 1.200-USD-Grenze** und die vertragliche Pro-DLL sind getrennt: Flex wird mit und ohne DLL gerechnet.

## Evaluation (historisch, ALPHA-003, 1 Tick, fair60 = 129 Starts)

| Modell | bestanden bis Tag 60 | Funded: erste Auszahlung binnen 60 Tagen |
|---|---|---|
| B/R0 3 MNQ Flex (installiert) | 59/129 (alle 165: 81) | 60 von 60 beobachtbaren |
| B/R0 3 MNQ Pro | 63/129 | 6 von 64 |
| V1 5 MNQ Flex | 60/129 | 38 von 38 |
| V1 4 MNQ Pro | 79/129 | 49 von 69 |

## ALPHA-006 – Monte Carlo (4.000 Pfade je Modell, Block-Bootstrap ganzer Handelstage, 1 Tick)

Evaluationsgebühr **nicht** abgezogen (Preisseite nicht lesbar), keine Steuern. Pfade aus der Forschungshistorie → eher optimistisch.
Mehrere Konten mit denselben Signalen sind vollständig korreliert.

**Ab Kauf einer Evaluation**

| Modell | bestanden bis Tag 30 / 60 / 90 / 120 | verloren bis 120 | Trader-Auszahlung bis Tag 120: P5 / P50 / P95 · Mittel |
|---|---|---|---|
| B/R0 3 MNQ Flex | 8,0 / 33,8 / 55,2 / 69,6 % | 0,5 % | 0 / 0 / 3.099 · 681 USD |
| B/R0 3 MNQ Pro | 15,8 / 45,9 / 66,2 / 77,9 % | 0,5 % | 0 / 0 / 2.117 · 441 USD |
| V1 5 MNQ Flex | 18,5 / 44,6 / 58,0 / 65,8 % | 1,9 % | 0 / 0 / 4.687 · 1.004 USD |
| V1 4 MNQ Pro | 21,1 / 52,2 / 68,2 / 75,7 % | 0,9 % | 0 / 0 / 2.927 · 529 USD |

Der Median bleibt bis Tag 120 bei 0 USD, weil das Bestehen (Median-Pfad ~Tag 60–90) plus 5 qualifizierende Tage plus Auszahlungsregeln Zeit kosten.
Bootstrap-Bestehensquote bis Tag 60 liegt unter der historischen (B/R0 Flex 33,8 % vs. 45,7 %) – die Historie enthält günstige Phasen.

**Ab Funded-Start (ein Konto)**

| Modell | Auszahlung bis Tag 30 / 60 / 90 / 120 (Median) | P5 / P95 bis Tag 120 | verloren bis 120 | Monate ≥ 500 / 1.000 / 1.400 / 2.000 USD |
|---|---|---|---|---|
| B/R0 3 MNQ Flex | 0 / 776 / 1.403 / 1.935 | 0 / 5.984 | 2,0 % | 45,0 / 27,5 / **16,7** / 2,9 % |
| B/R0 3 MNQ Pro | 0 / 0 / 568 / 1.293 | 0 / 4.285 | 0,5 % | 23,4 / 19,3 / 13,5 / 5,6 % |
| V1 5 MNQ Flex | 0 / 1.087 / 1.800 / 2.456 | 0 / 7.142 | 2,8 % | 44,0 / 35,7 / **27,4** / 4,5 % |
| V1 4 MNQ Pro | 0 / 0 / 574 / 914 | 0 / 5.211 | 0,9 % | 25,2 / 16,4 / 14,0 / 8,7 % |

Mit 2 Ticks Slippage sinken die Werte um ~5–10 % (B/R0 Flex: Funded-Median bis Tag 120 1.729 USD, Monate ≥ 1.400 USD 15,9 %).
**1.400 USD/Monat wird von keinem Modell im Median erreicht**; B/R0 Flex liefert im Median ~480 USD je Funded-Monat (1.935 / 4).
Flex zahlt bei diesen Strategien schneller aus als Pro (Pro: Consistency 40 % je Zyklus und Puffer 52.100 bremsen).
