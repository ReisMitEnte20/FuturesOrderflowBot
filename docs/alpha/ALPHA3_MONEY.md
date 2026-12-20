# ALPHA3 – Was kommt tatsächlich an? (ALPHA3-MONEY-01)

Stand 13.12.2026 · Engine `src/TradingBot.AlphaLab/Money.cs` (`dotnet run --project src/TradingBot.AlphaLab -c Release -- money`) ·
Ausgabe `F:\FOB-Alpha\runs\ALPHA3-MONEY-01\{money.json, payouts.csv, funded.csv, monthly_cashflow.csv, funded_same_starts_claude.csv}` ·
Tabellen erzeugt mit `research/alpha/money/money_tables.py`.

**Alles hier ist Simulation auf mehrfach genutzter Forschungshistorie** (02.01.–24.11.2026, 231 Handelstage, 1-Minuten-Näherung,
Gebühr und Slippage wie im Register). Keine einzige Zahl ist eine echte Auszahlung. Echte Eingänge gibt es erst mit Zahlungsbeleg.

## 1. Kurzantwort

| Frage | P0 (B/R0) Flex 1 Tick | P1 (nur Short) Flex 1 Tick |
|---|---|---|
| Median nach Split bis Tag 60 **ab Eval-Kauf** | **0 USD** (93 % ohne Auszahlung) | **0 USD** (86 % ohne Auszahlung) |
| Median nach Split bis Tag 120 ab Eval-Kauf (87 Starts, nur 2 unabhängige 120-Tage-Fenster) | 505 USD | 1026 USD |
| Median je 30-Tage-Block ab Eval-Kauf | **0 USD** (82 % der Blöcke ohne Eingang) | **0 USD** (72 % ohne Eingang) |
| Median nach Split bis Funded-Tag 60 **ab Funded-Start** | 699 USD (27 % ohne Auszahlung) | 934 USD (31 % ohne) |
| Median je 30-Tage-Block ab Funded-Start | **0 USD** (57 % ohne Eingang) | 654 USD (46 % ohne) |
| erste Auszahlung (Median, nur Konten mit Zahlung) | 97,5 Tage ab Kauf · 37 Tage ab Funded-Start | 94 Tage ab Kauf · 49 Tage ab Funded-Start |
| Anteil 30-Tage-Blöcke ≥ 1400 USD ab Funded-Start | 11 % | 39 % |
| verlorene Konten bis Tag 180 (Flex 2 Ticks, ab Funded) | 53 % | 0 % |

**Monatlicher Median ab Eval: 0 USD** – bei beiden Strategien und jeder Lucid-Variante. **Ab Funded-Start: 0 USD (P0)**,
654 USD (P1) je 30-Tage-Block. P1 hängt dabei stark an Mai bis Juli (siehe `ALPHA3_ROBUSTNESS.md`, LOMO).

## 2. Die drei Geldzahlen sind keine Widersprüche

| Zahl | Bedeutung | hier wiedergefunden |
|---|---|---|
| 531,90 (Claude, CLAUDE-CASH-01) | Median je **voller Kalendermonat** ab Funded-Start, 123 Kontomonate aus Eval-Ketten, nur 7 Marktpfade | alte Definition; ersetzt durch 30-Tage-Blöcke |
| 698,62 / 734,40 (Codex P0 1T/2T) | Median **bis Funded-Tag 60, kumuliert**, Funded direkt ab 129 fairen Starttagen | Perspektive `fundedFair60`, H60: 699 / 734 ✔ |
| 933,52 / 891,68 (Codex P1 1T/2T) | dasselbe für P1 | 934 / 892 ✔ |
| 0 (Codex, 30-Tage-Block) | Median je Block | P0 0 ✔ |

## 3. Sieben Ebenen (je Stichtag getrennt)

1. **Handelsgewinn** (`trading`): Summe der Tagesergebnisse aller Konten der Kette (Eval-Gewinn ist nie auszahlbar).
2. **Kontostand** (`balance`) des zum Stichtag aktiven Kontos.
3. **Auszahlbarer Gewinn** (`payable`): an diesem Tag zulässiger Betrag nach den Regeln des Szenarios.
4. **Beantragte Auszahlung** (`requested`, brutto, kumuliert).
5. **Modellierter Eingang brutto** (`receivedGross`): Antrag + 2 Werktage (Feiertage nicht berücksichtigt).
6. **Zahlung nach Split** (`receivedTrader`, 90 %).
7. **Netto nach Kosten** (`net` = Eingang nach Split − Eval-Preis). **Nicht ausgewiesen**: Lucid veröffentlicht die Preise nicht
   prüfbar (lucidtrading.com antwortet mit 403). Stattdessen steht der **Break-even-Preis** in `money.json`: der Preis, bei dem der Median
   bzw. der Mittelwert der Eingänge genau die Kosten deckt. Wer den Preis kennt, trägt ihn in `config/propfirms/lucid-alpha3-money.json` ein
   (`{"evalPrices":[{"key":"P0-Flex-1T","usd":…}]}`). Steuern und Aktivierungsgebühren sind nicht enthalten.

„Nicht beobachtbar“ (Stichtag hinter dem Datenende und Konto vorher nicht verloren, oder nach der 5. Auszahlung/Live) zählt **nicht als 0**.
Es wird weggelassen, deshalb sinkt die Zahl der Starts mit dem Horizont.

## 4. Perspektiven und Horizonte

- **eval**: Kauf an jedem Börsentag mit mindestens 30 Tagen Daten (165 Starts). Das Funded-Konto startet am Handelstag nach dem Bestehen.
- **funded**: Funded-Konto direkt ab jedem Börsentag (231 Starts, hypothetisch, ohne Eval).
- **fundedFair60**: wie funded, nur die 129 Starttage mit vollen 60 Tagen Daten (Codex-Definition).
- Horizonte 30/60/90/120/180/365 Tage. **365 ist nirgends beobachtbar.** 180 Tage beobachten nur die 45 Starts von Januar bis Mai.

**Unabhängigkeit:** Die Daten umfassen 327 Kalendertage. Das ergibt etwa 5 nicht überlappende 60-Tage-Fenster, 2 für 120 Tage und 1 für 180 Tage.
Die vielen Starts überlappen. Sie zeigen, wie stark das Ergebnis vom Einstiegstag abhängt, sind aber **keine** unabhängigen Stichproben.
Ab Eval gibt es bei P0 nur **15 verschiedene Funded-Verläufe** (P1: 17). P5/P95 über 87 überlappende Starts täuschen Genauigkeit vor.

## 5. Lucid-Regelvarianten (aus `ALPHA3_LUCID_RULES.md`, Abschnitt 6)

| Szenario | gerechnet als | Ergebnis gegenüber Basis |
|---|---|---|
| S1-A „50 % of Profit“ = Gesamtgewinn | `*-Flex-*` (Basis) | – |
| S1-B = Zyklusgewinn | `P0-FlexCycle-1T` | Median H60 funded gleich (699), Mittel niedriger (847 statt 961), Blöcke ≥ 1400: 5 % statt 11 % |
| S4-off: Flex ohne DLL | `P0-FlexNoDll-1T` | identisch mit Basis (die DLL bindet bei P0 nie) |
| S4-1200: DLL 1200 | Basis | – |
| Pro mit Caps 2000/2500, Zyklus-Consistency, LucidScale S7-a | `*-Pro-*` | ab Eval bis Tag 90 keine Zahlung; funded H60 Median 0, H120 2556 (P0) |
| S5-nocap, S8-5, S6-Konto, S7-b/c, S3-50, S2-RT | **nicht gerechnet** | offen; S10-ID ist ohne veröffentlichte Betragsregel nicht modellierbar |
| S11 Inaktivität 30 Tage | geprüft statt gerechnet | größte Lücke zwischen zwei Handelstagen 22 Kalendertage (09.09.–01.10.) bei P0 und P1 → würde historisch nicht greifen |

## 6. Vollständige Tabellen

Spalten: Median je Ebene, dann für „Eingang nach Split“ Mittel, P5, P25, P75, P95 und den pfadgewichteten Median (jeder verschiedene Verlauf
zählt einmal). Blockzeile: Anteil der 30-Tage-Blöcke ohne Eingang, ≥ 500/1000/1400/2000 USD und Anteil von 2 bzw. 3 Monaten in Folge mit
Eingang oder Handelsgewinn.

### P0-Flex-1T – P0 B/R0 · Flex 50K · DLL 1.200 · 1 Tick

**Perspektive eval** · Konten 165 · verschiedene Funded-Pfade 15

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 165 | 165 | 1.036 | 50.894 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 0 % |
| 60 | 129 | 129 | 2.816 | 50.774 | 0,00 | 0,00 | 0,00 | **0,00** | 35,31 | 0,00 | 0,00 | 0,00 | 505 | 0,00 | 93 % | 0 % |
| 90 | 109 | 109 | 4.506 | 51.018 | 460 | 0,00 | 0,00 | **0,00** | 178 | 0,00 | 0,00 | 505 | 505 | 0,00 | 71 % | 0 % |
| 120 | 87 | 87 | 5.062 | 51.414 | 567 | 561 | 561 | **505** | 638 | 0,00 | 0,00 | 736 | 2.373 | 505 | 33 % | 0 % |
| 180 | 45 | 45 | 3.675 | 53.069 | 0,00 | 0,00 | 0,00 | **0,00** | 847 | 0,00 | 0,00 | 1.330 | 3.741 | 0,00 | 64 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 108/165 Konten, Median 97,50 T; 2. Zahlung 61/165 Konten, Median 128 T; 3. Zahlung 45/165 Konten, Median 160 T

30-Tage-Blöcke: n=627, Median 0,00, Mittel 199, ohne Eingang 82 %, ≥500: 18 %, ≥1000: 5 %, ≥1400: 5 %, ≥2000: 3 %, 2 Monate in Folge mit Eingang: 1 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 1 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 90 %, 3 Monate in Folge mit Handelsgewinn: 83 %

**Perspektive funded** · Konten 231 · verschiedene Funded-Pfade 231

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 166 | 166 | 894 | 50.894 | 420 | 0,00 | 0,00 | **0,00** | 381 | 0,00 | 0,00 | 807 | 1.502 | 0,00 | 64 % | 0 % |
| 60 | 130 | 130 | 1.174 | 51.174 | 512 | 776 | 776 | **699** | 961 | 0,00 | 0,00 | 1.338 | 2.530 | 699 | 27 % | 0 % |
| 90 | 110 | 110 | 128 | 50.128 | 64,12 | 1.032 | 1.032 | **929** | 1.430 | 0,00 | 0,00 | 2.299 | 3.898 | 929 | 27 % | 0 % |
| 120 | 88 | 88 | 681 | 50.681 | 268 | 765 | 730 | **657** | 1.888 | 0,00 | 464 | 3.705 | 5.604 | 657 | 18 % | 0 % |
| 180 | 45 | 45 | 944 | 50.944 | 275 | 1.401 | 1.401 | **1.261** | 1.100 | 0,00 | 626 | 1.321 | 2.886 | 1.261 | 9 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 158/231 Konten, Median 37,00 T; 2. Zahlung 92/231 Konten, Median 76,00 T; 3. Zahlung 74/231 Konten, Median 99,00 T

30-Tage-Blöcke: n=628, Median 0,00, Mittel 511, ohne Eingang 57 %, ≥500: 41 %, ≥1000: 25 %, ≥1400: 11 %, ≥2000: 3 %, 2 Monate in Folge mit Eingang: 42 %, twoOf: 130 Fenster, 3 Monate in Folge mit Eingang: 16 %, threeOf: 110 Fenster, 2 Monate in Folge mit Handelsgewinn: 65 %, 3 Monate in Folge mit Handelsgewinn: 32 %

**Perspektive fundedFair60** · Konten 129 · verschiedene Funded-Pfade 129

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 129 | 129 | 537 | 50.537 | 248 | 0,00 | 0,00 | **0,00** | 302 | 0,00 | 0,00 | 695 | 1.129 | 0,00 | 66 % | 0 % |
| 60 | 129 | 129 | 1.209 | 51.209 | 570 | 776 | 776 | **699** | 969 | 0,00 | 0,00 | 1.338 | 2.539 | 699 | 26 % | 0 % |
| 90 | 109 | 109 | 134 | 50.134 | 67,12 | 1.032 | 1.032 | **929** | 1.443 | 0,00 | 0,00 | 2.302 | 3.908 | 929 | 27 % | 0 % |
| 120 | 87 | 87 | 690 | 50.690 | 268 | 765 | 764 | **688** | 1.909 | 0,00 | 464 | 3.705 | 5.613 | 688 | 17 % | 0 % |
| 180 | 44 | 44 | 1.011 | 51.011 | 374 | 1.401 | 1.401 | **1.261** | 1.125 | 76,65 | 626 | 1.321 | 2.886 | 1.261 | 7 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 126/129 Konten, Median 43,50 T; 2. Zahlung 92/129 Konten, Median 76,00 T; 3. Zahlung 74/129 Konten, Median 99,00 T

30-Tage-Blöcke: n=584, Median 0,00, Mittel 508, ohne Eingang 56 %, ≥500: 41 %, ≥1000: 24 %, ≥1400: 10 %, ≥2000: 3 %, 2 Monate in Folge mit Eingang: 43 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 16 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 65 %, 3 Monate in Folge mit Handelsgewinn: 32 %


### P0-Flex-2T – P0 B/R0 · Flex 50K · DLL 1.200 · 2 Ticks

**Perspektive eval** · Konten 165 · verschiedene Funded-Pfade 14

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 165 | 165 | 891 | 50.688 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 0 % |
| 60 | 129 | 129 | 2.816 | 50.717 | 0,00 | 0,00 | 0,00 | **0,00** | 34,74 | 0,00 | 0,00 | 0,00 | 497 | 0,00 | 93 % | 0 % |
| 90 | 109 | 109 | 4.275 | 50.717 | 320 | 0,00 | 0,00 | **0,00** | 132 | 0,00 | 0,00 | 497 | 497 | 0,00 | 73 % | 0 % |
| 120 | 87 | 87 | 4.854 | 50.954 | 461 | 552 | 552 | **497** | 574 | 0,00 | 0,00 | 749 | 1.332 | 497 | 33 % | 0 % |
| 180 | 45 | 45 | -1.556 | 48.444 | 0,00 | 0,00 | 0,00 | **0,00** | 780 | 0,00 | 0,00 | 1.219 | 3.618 | 0,00 | 64 % | 42 % |
| 365 | 19 | 19 | -1.894 | 48.106 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 100 % |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 77/165 Konten, Median 95,00 T; 2. Zahlung 56/165 Konten, Median 132 T; 3. Zahlung 45/165 Konten, Median 160 T

30-Tage-Blöcke: n=741, Median 0,00, Mittel 136, ohne Eingang 86 %, ≥500: 9 %, ≥1000: 3 %, ≥1400: 2 %, ≥2000: 2 %, 2 Monate in Folge mit Eingang: 0 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 0 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 70 %, 3 Monate in Folge mit Handelsgewinn: 64 %

**Perspektive funded** · Konten 231 · verschiedene Funded-Pfade 231

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 166 | 166 | 705 | 50.705 | 344 | 0,00 | 0,00 | **0,00** | 369 | 0,00 | 0,00 | 809 | 1.505 | 0,00 | 66 % | 0 % |
| 60 | 130 | 130 | 964 | 50.964 | 461 | 816 | 795 | **716** | 915 | 0,00 | 0,00 | 1.332 | 2.526 | 716 | 31 % | 3 % |
| 90 | 110 | 110 | 1.019 | 51.019 | 295 | 1.192 | 1.030 | **927** | 1.408 | 0,00 | 0,00 | 2.291 | 3.895 | 927 | 27 % | 6 % |
| 120 | 88 | 88 | 110 | 50.110 | 53,62 | 768 | 768 | **691** | 1.686 | 0,00 | 0,00 | 3.492 | 4.080 | 691 | 34 % | 9 % |
| 180 | 51 | 51 | -1.526 | 48.474 | 0,00 | 0,00 | 0,00 | **0,00** | 507 | 0,00 | 0,00 | 622 | 2.754 | 0,00 | 59 % | 53 % |
| 365 | 27 | 27 | -1.556 | 48.444 | 0,00 | 0,00 | 0,00 | **0,00** | 230 | 0,00 | 0,00 | 537 | 927 | 0,00 | 70 % | 100 % |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 132/231 Konten, Median 32,00 T; 2. Zahlung 69/231 Konten, Median 73,00 T; 3. Zahlung 49/231 Konten, Median 100 T

30-Tage-Blöcke: n=810, Median 0,00, Mittel 323, ohne Eingang 74 %, ≥500: 25 %, ≥1000: 18 %, ≥1400: 8 %, ≥2000: 2 %, 2 Monate in Folge mit Eingang: 27 %, twoOf: 130 Fenster, 3 Monate in Folge mit Eingang: 10 %, threeOf: 110 Fenster, 2 Monate in Folge mit Handelsgewinn: 50 %, 3 Monate in Folge mit Handelsgewinn: 18 %

**Perspektive fundedFair60** · Konten 129 · verschiedene Funded-Pfade 129

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 129 | 129 | 500 | 50.500 | 248 | 0,00 | 0,00 | **0,00** | 286 | 0,00 | 0,00 | 697 | 1.131 | 0,00 | 68 % | 0 % |
| 60 | 129 | 129 | 1.000 | 51.000 | 464 | 816 | 816 | **734** | 922 | 0,00 | 0,00 | 1.332 | 2.535 | 734 | 30 % | 3 % |
| 90 | 109 | 109 | 1.019 | 51.019 | 509 | 1.354 | 1.030 | **927** | 1.421 | 0,00 | 0,00 | 2.291 | 3.906 | 927 | 27 % | 6 % |
| 120 | 87 | 87 | 112 | 50.112 | 53,62 | 775 | 775 | **697** | 1.706 | 0,00 | 0,00 | 3.492 | 4.080 | 697 | 33 % | 9 % |
| 180 | 50 | 50 | -1.436 | 48.564 | 0,00 | 0,00 | 0,00 | **0,00** | 517 | 0,00 | 0,00 | 622 | 2.937 | 0,00 | 58 % | 54 % |
| 365 | 27 | 27 | -1.556 | 48.444 | 0,00 | 0,00 | 0,00 | **0,00** | 230 | 0,00 | 0,00 | 537 | 927 | 0,00 | 70 % | 100 % |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 100/129 Konten, Median 36,50 T; 2. Zahlung 69/129 Konten, Median 73,00 T; 3. Zahlung 49/129 Konten, Median 100 T

30-Tage-Blöcke: n=766, Median 0,00, Mittel 310, ohne Eingang 75 %, ≥500: 25 %, ≥1000: 17 %, ≥1400: 7 %, ≥2000: 2 %, 2 Monate in Folge mit Eingang: 27 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 10 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 50 %, 3 Monate in Folge mit Handelsgewinn: 18 %


### P1-Flex-1T – P1 nur Short · Flex 50K · 1 Tick

**Perspektive eval** · Konten 165 · verschiedene Funded-Pfade 17

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 165 | 165 | 945 | 50.792 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 0 % |
| 60 | 129 | 129 | 2.841 | 51.166 | 0,00 | 0,00 | 0,00 | **0,00** | 130 | 0,00 | 0,00 | 0,00 | 932 | 0,00 | 86 % | 0 % |
| 90 | 109 | 109 | 4.831 | 51.682 | 735 | 0,00 | 0,00 | **0,00** | 502 | 0,00 | 0,00 | 932 | 2.446 | 0,00 | 62 % | 0 % |
| 120 | 87 | 87 | 5.311 | 51.682 | 841 | 1.140 | 1.140 | **1.026** | 1.277 | 0,00 | 0,00 | 2.446 | 2.446 | 1.026 | 28 % | 0 % |
| 180 | 45 | 45 | 6.406 | 52.528 | 1.264 | 2.681 | 1.140 | **1.026** | 1.953 | 839 | 1.006 | 2.446 | 4.382 | 1.026 | 0 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 95/165 Konten, Median 94,00 T; 2. Zahlung 82/165 Konten, Median 128 T; 3. Zahlung 43/165 Konten, Median 176 T

30-Tage-Blöcke: n=627, Median 0,00, Mittel 350, ohne Eingang 72 %, ≥500: 28 %, ≥1000: 20 %, ≥1400: 9 %, ≥2000: 0 %, 2 Monate in Folge mit Eingang: 30 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 0 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 96 %, 3 Monate in Folge mit Handelsgewinn: 84 %

**Perspektive funded** · Konten 231 · verschiedene Funded-Pfade 231

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 166 | 166 | 940 | 50.940 | 428 | 0,00 | 0,00 | **0,00** | 271 | 0,00 | 0,00 | 0,00 | 1.422 | 0,00 | 78 % | 0 % |
| 60 | 130 | 130 | 1.609 | 51.609 | 805 | 1.118 | 1.037 | **934** | 1.122 | 0,00 | 0,00 | 1.542 | 3.346 | 934 | 31 % | 0 % |
| 90 | 110 | 110 | 2.459 | 52.459 | 1.188 | 2.774 | 2.681 | **2.413** | 2.097 | 0,00 | 781 | 3.067 | 5.245 | 2.413 | 12 % | 0 % |
| 120 | 88 | 88 | 2.631 | 52.631 | 1.297 | 4.902 | 4.774 | **4.296** | 3.602 | 458 | 2.550 | 4.843 | 5.326 | 4.296 | 0 % | 0 % |
| 180 | 46 | 46 | 3.008 | 53.008 | 1.504 | 4.803 | 4.803 | **4.322** | 4.960 | 3.864 | 3.908 | 5.981 | 6.593 | 4.322 | 0 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 150/231 Konten, Median 49,00 T; 2. Zahlung 108/231 Konten, Median 83,50 T; 3. Zahlung 91/231 Konten, Median 112 T

30-Tage-Blöcke: n=635, Median 654, Mittel 823, ohne Eingang 46 %, ≥500: 52 %, ≥1000: 44 %, ≥1400: 39 %, ≥2000: 2 %, 2 Monate in Folge mit Eingang: 66 %, twoOf: 130 Fenster, 3 Monate in Folge mit Eingang: 52 %, threeOf: 110 Fenster, 2 Monate in Folge mit Handelsgewinn: 82 %, 3 Monate in Folge mit Handelsgewinn: 59 %

**Perspektive fundedFair60** · Konten 129 · verschiedene Funded-Pfade 129

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 129 | 129 | 940 | 50.940 | 428 | 0,00 | 0,00 | **0,00** | 349 | 0,00 | 0,00 | 846 | 1.433 | 0,00 | 71 % | 0 % |
| 60 | 129 | 129 | 1.623 | 51.623 | 812 | 1.118 | 1.037 | **934** | 1.131 | 0,00 | 0,00 | 1.542 | 3.346 | 934 | 30 % | 0 % |
| 90 | 109 | 109 | 2.459 | 52.459 | 1.188 | 2.774 | 2.681 | **2.413** | 2.116 | 0,00 | 781 | 3.067 | 5.254 | 2.413 | 11 % | 0 % |
| 120 | 87 | 87 | 2.596 | 52.596 | 1.295 | 4.906 | 4.774 | **4.296** | 3.639 | 458 | 2.568 | 4.861 | 5.326 | 4.296 | 0 % | 0 % |
| 180 | 45 | 45 | 3.008 | 53.008 | 1.504 | 4.813 | 4.813 | **4.332** | 4.985 | 3.864 | 3.908 | 5.989 | 6.600 | 4.332 | 0 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 129/129 Konten, Median 51,00 T; 2. Zahlung 107/129 Konten, Median 83,00 T; 3. Zahlung 90/129 Konten, Median 112 T

30-Tage-Blöcke: n=591, Median 820, Mittel 875, ohne Eingang 43 %, ≥500: 56 %, ≥1000: 47 %, ≥1400: 41 %, ≥2000: 2 %, 2 Monate in Folge mit Eingang: 66 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 51 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 82 %, 3 Monate in Folge mit Handelsgewinn: 59 %


### P1-Flex-2T – P1 nur Short · Flex 50K · 2 Ticks

**Perspektive eval** · Konten 165 · verschiedene Funded-Pfade 15

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 165 | 165 | 954 | 50.777 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 0 % |
| 60 | 129 | 129 | 2.832 | 51.044 | 0,00 | 0,00 | 0,00 | **0,00** | 126 | 0,00 | 0,00 | 0,00 | 938 | 0,00 | 86 % | 0 % |
| 90 | 109 | 109 | 4.673 | 51.512 | 632 | 0,00 | 0,00 | **0,00** | 476 | 0,00 | 0,00 | 938 | 2.299 | 0,00 | 63 % | 0 % |
| 120 | 87 | 87 | 5.144 | 51.512 | 756 | 1.142 | 1.142 | **1.027** | 1.226 | 0,00 | 0,00 | 2.299 | 2.299 | 1.027 | 28 % | 0 % |
| 180 | 45 | 45 | 6.186 | 52.256 | 1.128 | 2.504 | 1.142 | **1.027** | 1.863 | 681 | 1.012 | 2.299 | 4.234 | 1.027 | 0 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 94/165 Konten, Median 97,50 T; 2. Zahlung 82/165 Konten, Median 128 T; 3. Zahlung 43/165 Konten, Median 176 T

30-Tage-Blöcke: n=627, Median 0,00, Mittel 330, ohne Eingang 72 %, ≥500: 28 %, ≥1000: 21 %, ≥1400: 2 %, ≥2000: 0 %, 2 Monate in Folge mit Eingang: 30 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 0 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 96 %, 3 Monate in Folge mit Handelsgewinn: 87 %

**Perspektive funded** · Konten 231 · verschiedene Funded-Pfade 231

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 166 | 166 | 861 | 50.861 | 401 | 0,00 | 0,00 | **0,00** | 265 | 0,00 | 0,00 | 0,00 | 1.428 | 0,00 | 78 % | 0 % |
| 60 | 130 | 130 | 1.516 | 51.516 | 758 | 995 | 991 | **892** | 1.092 | 0,00 | 0,00 | 1.538 | 3.355 | 892 | 31 % | 0 % |
| 90 | 110 | 110 | 2.317 | 52.317 | 1.127 | 2.612 | 2.602 | **2.342** | 2.045 | 0,00 | 717 | 3.067 | 5.234 | 2.342 | 12 % | 0 % |
| 120 | 88 | 88 | 2.504 | 52.504 | 1.252 | 4.742 | 4.623 | **4.161** | 3.581 | 804 | 2.436 | 4.712 | 5.328 | 4.161 | 0 % | 0 % |
| 180 | 46 | 46 | 2.744 | 52.744 | 1.372 | 4.684 | 4.684 | **4.215** | 4.900 | 3.744 | 4.147 | 5.855 | 6.437 | 4.215 | 0 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 150/231 Konten, Median 49,00 T; 2. Zahlung 108/231 Konten, Median 83,50 T; 3. Zahlung 91/231 Konten, Median 112 T

30-Tage-Blöcke: n=635, Median 732, Mittel 796, ohne Eingang 46 %, ≥500: 54 %, ≥1000: 44 %, ≥1400: 36 %, ≥2000: 1 %, 2 Monate in Folge mit Eingang: 66 %, twoOf: 130 Fenster, 3 Monate in Folge mit Eingang: 56 %, threeOf: 110 Fenster, 2 Monate in Folge mit Handelsgewinn: 83 %, 3 Monate in Folge mit Handelsgewinn: 49 %

**Perspektive fundedFair60** · Konten 129 · verschiedene Funded-Pfade 129

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 129 | 129 | 861 | 50.861 | 382 | 0,00 | 0,00 | **0,00** | 342 | 0,00 | 0,00 | 688 | 1.439 | 0,00 | 71 % | 0 % |
| 60 | 129 | 129 | 1.516 | 51.516 | 758 | 995 | 991 | **892** | 1.101 | 0,00 | 0,00 | 1.538 | 3.355 | 892 | 30 % | 0 % |
| 90 | 109 | 109 | 2.324 | 52.324 | 1.146 | 2.623 | 2.602 | **2.342** | 2.064 | 0,00 | 732 | 3.067 | 5.244 | 2.342 | 11 % | 0 % |
| 120 | 87 | 87 | 2.504 | 52.504 | 1.251 | 4.742 | 4.623 | **4.161** | 3.613 | 804 | 2.468 | 4.749 | 5.328 | 4.161 | 0 % | 0 % |
| 180 | 45 | 45 | 2.744 | 52.744 | 1.372 | 4.684 | 4.684 | **4.215** | 4.916 | 3.744 | 4.147 | 5.855 | 6.445 | 4.215 | 0 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 129/129 Konten, Median 51,00 T; 2. Zahlung 107/129 Konten, Median 83,00 T; 3. Zahlung 90/129 Konten, Median 112 T

30-Tage-Blöcke: n=591, Median 779, Mittel 846, ohne Eingang 43 %, ≥500: 57 %, ≥1000: 46 %, ≥1400: 39 %, ≥2000: 2 %, 2 Monate in Folge mit Eingang: 66 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 55 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 83 %, 3 Monate in Folge mit Handelsgewinn: 49 %


### P0-FlexCycle-1T – P0 · Flex · „50 % of Profit“ = Zyklusgewinn (Auslegung B) · 1 Tick

**Perspektive eval** · Konten 165 · verschiedene Funded-Pfade 15

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 165 | 165 | 1.036 | 50.894 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 0 % |
| 60 | 129 | 129 | 2.816 | 50.774 | 0,00 | 0,00 | 0,00 | **0,00** | 35,31 | 0,00 | 0,00 | 0,00 | 505 | 0,00 | 93 % | 0 % |
| 90 | 109 | 109 | 4.506 | 51.018 | 179 | 0,00 | 0,00 | **0,00** | 178 | 0,00 | 0,00 | 505 | 505 | 0,00 | 71 % | 0 % |
| 120 | 87 | 87 | 5.062 | 51.414 | 255 | 561 | 561 | **505** | 612 | 0,00 | 0,00 | 736 | 2.373 | 505 | 33 % | 0 % |
| 180 | 45 | 45 | 3.675 | 53.069 | 0,00 | 0,00 | 0,00 | **0,00** | 718 | 0,00 | 0,00 | 1.078 | 3.046 | 0,00 | 64 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 108/165 Konten, Median 97,50 T; 2. Zahlung 61/165 Konten, Median 128 T; 3. Zahlung 45/165 Konten, Median 160 T

30-Tage-Blöcke: n=627, Median 0,00, Mittel 178, ohne Eingang 82 %, ≥500: 18 %, ≥1000: 5 %, ≥1400: 5 %, ≥2000: 3 %, 2 Monate in Folge mit Eingang: 1 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 1 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 90 %, 3 Monate in Folge mit Handelsgewinn: 83 %

**Perspektive funded** · Konten 231 · verschiedene Funded-Pfade 231

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 166 | 166 | 894 | 50.894 | 195 | 0,00 | 0,00 | **0,00** | 381 | 0,00 | 0,00 | 807 | 1.502 | 0,00 | 64 % | 0 % |
| 60 | 130 | 130 | 1.174 | 51.174 | 44,25 | 776 | 776 | **699** | 847 | 0,00 | 0,00 | 1.338 | 2.007 | 699 | 27 % | 0 % |
| 90 | 110 | 110 | 128 | 50.128 | 0,00 | 1.032 | 1.032 | **929** | 1.104 | 0,00 | 0,00 | 1.733 | 2.633 | 929 | 27 % | 0 % |
| 120 | 88 | 88 | 681 | 50.681 | 0,00 | 765 | 730 | **657** | 1.409 | 0,00 | 464 | 2.488 | 4.076 | 657 | 18 % | 0 % |
| 180 | 45 | 45 | 1.229 | 51.229 | 0,00 | 1.121 | 1.121 | **1.009** | 919 | 0,00 | 626 | 1.081 | 2.235 | 1.009 | 9 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 158/231 Konten, Median 37,00 T; 2. Zahlung 92/231 Konten, Median 76,00 T; 3. Zahlung 74/231 Konten, Median 99,00 T

30-Tage-Blöcke: n=628, Median 0,00, Mittel 404, ohne Eingang 57 %, ≥500: 41 %, ≥1000: 18 %, ≥1400: 5 %, ≥2000: 2 %, 2 Monate in Folge mit Eingang: 42 %, twoOf: 130 Fenster, 3 Monate in Folge mit Eingang: 16 %, threeOf: 110 Fenster, 2 Monate in Folge mit Handelsgewinn: 68 %, 3 Monate in Folge mit Handelsgewinn: 47 %

**Perspektive fundedFair60** · Konten 129 · verschiedene Funded-Pfade 129

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 129 | 129 | 537 | 50.537 | 141 | 0,00 | 0,00 | **0,00** | 302 | 0,00 | 0,00 | 695 | 1.129 | 0,00 | 66 % | 0 % |
| 60 | 129 | 129 | 1.209 | 51.209 | 64,50 | 776 | 776 | **699** | 853 | 0,00 | 0,00 | 1.338 | 2.007 | 699 | 26 % | 0 % |
| 90 | 109 | 109 | 134 | 50.134 | 0,00 | 1.032 | 1.032 | **929** | 1.114 | 0,00 | 0,00 | 1.733 | 2.639 | 929 | 27 % | 0 % |
| 120 | 87 | 87 | 690 | 50.690 | 0,00 | 765 | 764 | **688** | 1.425 | 0,00 | 464 | 2.505 | 4.076 | 688 | 17 % | 0 % |
| 180 | 44 | 44 | 1.321 | 51.321 | 0,00 | 1.125 | 1.125 | **1.012** | 940 | 76,65 | 626 | 1.081 | 2.235 | 1.012 | 7 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 126/129 Konten, Median 43,50 T; 2. Zahlung 92/129 Konten, Median 76,00 T; 3. Zahlung 74/129 Konten, Median 99,00 T

30-Tage-Blöcke: n=584, Median 0,00, Mittel 393, ohne Eingang 56 %, ≥500: 41 %, ≥1000: 17 %, ≥1400: 3 %, ≥2000: 2 %, 2 Monate in Folge mit Eingang: 43 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 16 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 69 %, 3 Monate in Folge mit Handelsgewinn: 48 %


### P0-FlexNoDll-1T – P0 · Flex ohne DLL · 1 Tick

**Perspektive eval** · Konten 165 · verschiedene Funded-Pfade 15

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 165 | 165 | 1.036 | 50.894 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 0 % |
| 60 | 129 | 129 | 2.816 | 50.774 | 0,00 | 0,00 | 0,00 | **0,00** | 35,31 | 0,00 | 0,00 | 0,00 | 505 | 0,00 | 93 % | 0 % |
| 90 | 109 | 109 | 4.506 | 51.018 | 460 | 0,00 | 0,00 | **0,00** | 178 | 0,00 | 0,00 | 505 | 505 | 0,00 | 71 % | 0 % |
| 120 | 87 | 87 | 5.062 | 51.414 | 567 | 561 | 561 | **505** | 638 | 0,00 | 0,00 | 736 | 2.373 | 505 | 33 % | 0 % |
| 180 | 45 | 45 | 3.675 | 53.069 | 0,00 | 0,00 | 0,00 | **0,00** | 847 | 0,00 | 0,00 | 1.330 | 3.741 | 0,00 | 64 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 108/165 Konten, Median 97,50 T; 2. Zahlung 61/165 Konten, Median 128 T; 3. Zahlung 45/165 Konten, Median 160 T

30-Tage-Blöcke: n=627, Median 0,00, Mittel 199, ohne Eingang 82 %, ≥500: 18 %, ≥1000: 5 %, ≥1400: 5 %, ≥2000: 3 %, 2 Monate in Folge mit Eingang: 1 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 1 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 90 %, 3 Monate in Folge mit Handelsgewinn: 83 %

**Perspektive funded** · Konten 231 · verschiedene Funded-Pfade 231

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 166 | 166 | 894 | 50.894 | 420 | 0,00 | 0,00 | **0,00** | 381 | 0,00 | 0,00 | 807 | 1.502 | 0,00 | 64 % | 0 % |
| 60 | 130 | 130 | 1.174 | 51.174 | 512 | 776 | 776 | **699** | 961 | 0,00 | 0,00 | 1.338 | 2.530 | 699 | 27 % | 0 % |
| 90 | 110 | 110 | 128 | 50.128 | 64,12 | 1.032 | 1.032 | **929** | 1.430 | 0,00 | 0,00 | 2.299 | 3.898 | 929 | 27 % | 0 % |
| 120 | 88 | 88 | 681 | 50.681 | 268 | 765 | 730 | **657** | 1.888 | 0,00 | 464 | 3.705 | 5.604 | 657 | 18 % | 0 % |
| 180 | 45 | 45 | 944 | 50.944 | 275 | 1.401 | 1.401 | **1.261** | 1.100 | 0,00 | 626 | 1.321 | 2.886 | 1.261 | 9 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 158/231 Konten, Median 37,00 T; 2. Zahlung 92/231 Konten, Median 76,00 T; 3. Zahlung 74/231 Konten, Median 99,00 T

30-Tage-Blöcke: n=628, Median 0,00, Mittel 511, ohne Eingang 57 %, ≥500: 41 %, ≥1000: 25 %, ≥1400: 11 %, ≥2000: 3 %, 2 Monate in Folge mit Eingang: 42 %, twoOf: 130 Fenster, 3 Monate in Folge mit Eingang: 16 %, threeOf: 110 Fenster, 2 Monate in Folge mit Handelsgewinn: 65 %, 3 Monate in Folge mit Handelsgewinn: 32 %

**Perspektive fundedFair60** · Konten 129 · verschiedene Funded-Pfade 129

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 129 | 129 | 537 | 50.537 | 248 | 0,00 | 0,00 | **0,00** | 302 | 0,00 | 0,00 | 695 | 1.129 | 0,00 | 66 % | 0 % |
| 60 | 129 | 129 | 1.209 | 51.209 | 570 | 776 | 776 | **699** | 969 | 0,00 | 0,00 | 1.338 | 2.539 | 699 | 26 % | 0 % |
| 90 | 109 | 109 | 134 | 50.134 | 67,12 | 1.032 | 1.032 | **929** | 1.443 | 0,00 | 0,00 | 2.302 | 3.908 | 929 | 27 % | 0 % |
| 120 | 87 | 87 | 690 | 50.690 | 268 | 765 | 764 | **688** | 1.909 | 0,00 | 464 | 3.705 | 5.613 | 688 | 17 % | 0 % |
| 180 | 44 | 44 | 1.011 | 51.011 | 374 | 1.401 | 1.401 | **1.261** | 1.125 | 76,65 | 626 | 1.321 | 2.886 | 1.261 | 7 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 126/129 Konten, Median 43,50 T; 2. Zahlung 92/129 Konten, Median 76,00 T; 3. Zahlung 74/129 Konten, Median 99,00 T

30-Tage-Blöcke: n=584, Median 0,00, Mittel 508, ohne Eingang 56 %, ≥500: 41 %, ≥1000: 24 %, ≥1400: 10 %, ≥2000: 3 %, 2 Monate in Folge mit Eingang: 43 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 16 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 65 %, 3 Monate in Folge mit Handelsgewinn: 32 %


### P0-Pro-1T – P0 B/R0 · Pro 50K · 1 Tick

**Perspektive eval** · Konten 165 · verschiedene Funded-Pfade 16

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 165 | 165 | 1.036 | 50.484 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 0 % |
| 60 | 129 | 129 | 2.816 | 51.244 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 0 % |
| 90 | 109 | 109 | 4.734 | 51.480 | 0,00 | 0,00 | 0,00 | **0,00** | 9,36 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 99 % | 0 % |
| 120 | 87 | 87 | 5.478 | 52.012 | 0,00 | 0,00 | 0,00 | **0,00** | 435 | 0,00 | 0,00 | 1.304 | 1.528 | 0,00 | 72 % | 0 % |
| 180 | 45 | 45 | 3.620 | 52.607 | 0,00 | 0,00 | 0,00 | **0,00** | 815 | 0,00 | 0,00 | 1.469 | 3.592 | 0,00 | 64 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 91/165 Konten, Median 143 T; 2. Zahlung 51/165 Konten, Median 153 T; 3. Zahlung 0/165 Konten, Median 0,00 T

30-Tage-Blöcke: n=627, Median 0,00, Mittel 208, ohne Eingang 89 %, ≥500: 11 %, ≥1000: 11 %, ≥1400: 9 %, ≥2000: 3 %, 2 Monate in Folge mit Eingang: 0 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 0 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 90 %, 3 Monate in Folge mit Handelsgewinn: 84 %

**Perspektive funded** · Konten 231 · verschiedene Funded-Pfade 231

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 166 | 166 | 1.027 | 51.027 | 0,00 | 0,00 | 0,00 | **0,00** | 108 | 0,00 | 0,00 | 0,00 | 1.134 | 0,00 | 92 % | 0 % |
| 60 | 130 | 130 | 2.100 | 52.100 | 0,00 | 0,00 | 0,00 | **0,00** | 641 | 0,00 | 0,00 | 1.341 | 2.088 | 0,00 | 59 % | 0 % |
| 90 | 110 | 110 | 2.829 | 52.829 | 729 | 1.588 | 1.582 | **1.424** | 1.371 | 0,00 | 0,00 | 2.262 | 2.948 | 1.424 | 31 % | 0 % |
| 120 | 88 | 88 | 3.118 | 53.118 | 991 | 2.840 | 2.840 | **2.556** | 1.958 | 0,00 | 0,00 | 3.048 | 4.138 | 2.556 | 34 % | 0 % |
| 180 | 46 | 46 | 3.082 | 53.082 | 982 | 788 | 0,00 | **0,00** | 1.885 | 0,00 | 0,00 | 4.856 | 5.588 | 0,00 | 56 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 148/231 Konten, Median 59,50 T; 2. Zahlung 101/231 Konten, Median 102 T; 3. Zahlung 45/231 Konten, Median 143 T

30-Tage-Blöcke: n=635, Median 0,00, Mittel 611, ohne Eingang 68 %, ≥500: 32 %, ≥1000: 31 %, ≥1400: 21 %, ≥2000: 14 %, 2 Monate in Folge mit Eingang: 12 %, twoOf: 130 Fenster, 3 Monate in Folge mit Eingang: 0 %, threeOf: 110 Fenster, 2 Monate in Folge mit Handelsgewinn: 82 %, 3 Monate in Folge mit Handelsgewinn: 69 %

**Perspektive fundedFair60** · Konten 129 · verschiedene Funded-Pfade 129

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 129 | 129 | 537 | 50.537 | 0,00 | 0,00 | 0,00 | **0,00** | 11,16 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 99 % | 0 % |
| 60 | 129 | 129 | 2.100 | 52.100 | 0,00 | 0,00 | 0,00 | **0,00** | 646 | 0,00 | 0,00 | 1.342 | 2.088 | 0,00 | 59 % | 0 % |
| 90 | 109 | 109 | 2.829 | 52.829 | 729 | 1.588 | 1.588 | **1.430** | 1.384 | 0,00 | 0,00 | 2.267 | 2.948 | 1.430 | 30 % | 0 % |
| 120 | 87 | 87 | 3.118 | 53.118 | 1.018 | 2.840 | 2.840 | **2.556** | 1.981 | 0,00 | 0,00 | 3.048 | 4.167 | 2.556 | 33 % | 0 % |
| 180 | 45 | 45 | 3.096 | 53.096 | 996 | 1.575 | 0,00 | **0,00** | 1.927 | 0,00 | 0,00 | 4.880 | 5.621 | 0,00 | 56 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 126/129 Konten, Median 65,50 T; 2. Zahlung 101/129 Konten, Median 102 T; 3. Zahlung 45/129 Konten, Median 143 T

30-Tage-Blöcke: n=591, Median 0,00, Mittel 628, ohne Eingang 68 %, ≥500: 32 %, ≥1000: 31 %, ≥1400: 22 %, ≥2000: 15 %, 2 Monate in Folge mit Eingang: 12 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 0 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 83 %, 3 Monate in Folge mit Handelsgewinn: 70 %


### P0-Pro-2T – P0 B/R0 · Pro 50K · 2 Ticks

**Perspektive eval** · Konten 165 · verschiedene Funded-Pfade 15

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 165 | 165 | 891 | 50.500 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 0 % |
| 60 | 129 | 129 | 2.816 | 51.072 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 0 % |
| 90 | 109 | 109 | 4.482 | 51.322 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 0 % |
| 120 | 87 | 87 | 5.360 | 51.604 | 0,00 | 0,00 | 0,00 | **0,00** | 309 | 0,00 | 0,00 | 0,00 | 1.542 | 0,00 | 77 % | 0 % |
| 180 | 45 | 45 | -1.556 | 48.444 | 0,00 | 0,00 | 0,00 | **0,00** | 953 | 0,00 | 0,00 | 1.800 | 3.849 | 0,00 | 64 % | 42 % |
| 365 | 19 | 19 | -1.894 | 48.106 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 100 % |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 65/165 Konten, Median 128 T; 2. Zahlung 49/165 Konten, Median 155 T; 3. Zahlung 0/165 Konten, Median 0,00 T

30-Tage-Blöcke: n=741, Median 0,00, Mittel 157, ohne Eingang 92 %, ≥500: 8 %, ≥1000: 8 %, ≥1400: 4 %, ≥2000: 3 %, 2 Monate in Folge mit Eingang: 0 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 0 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 70 %, 3 Monate in Folge mit Handelsgewinn: 64 %

**Perspektive funded** · Konten 231 · verschiedene Funded-Pfade 231

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 166 | 166 | 872 | 50.872 | 0,00 | 0,00 | 0,00 | **0,00** | 108 | 0,00 | 0,00 | 0,00 | 1.137 | 0,00 | 92 % | 0 % |
| 60 | 130 | 130 | 2.100 | 52.100 | 0,00 | 0,00 | 0,00 | **0,00** | 572 | 0,00 | 0,00 | 1.220 | 2.094 | 0,00 | 65 % | 0 % |
| 90 | 110 | 110 | 2.509 | 52.509 | 409 | 1.534 | 1.491 | **1.342** | 1.309 | 0,00 | 0,00 | 2.094 | 2.945 | 1.342 | 31 % | 0 % |
| 120 | 88 | 88 | 2.740 | 52.740 | 617 | 2.836 | 2.797 | **2.517** | 1.866 | 0,00 | 0,00 | 2.943 | 3.709 | 2.517 | 34 % | 0 % |
| 180 | 46 | 46 | -1.556 | 48.444 | 0,00 | 0,00 | 0,00 | **0,00** | 1.726 | 0,00 | 0,00 | 4.874 | 5.780 | 0,00 | 65 % | 41 % |
| 365 | 19 | 19 | -1.894 | 48.106 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 100 % |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 122/231 Konten, Median 57,00 T; 2. Zahlung 71/231 Konten, Median 95,00 T; 3. Zahlung 43/231 Konten, Median 149 T

30-Tage-Blöcke: n=749, Median 0,00, Mittel 411, ohne Eingang 77 %, ≥500: 23 %, ≥1000: 22 %, ≥1400: 14 %, ≥2000: 10 %, 2 Monate in Folge mit Eingang: 13 %, twoOf: 130 Fenster, 3 Monate in Folge mit Eingang: 0 %, threeOf: 110 Fenster, 2 Monate in Folge mit Handelsgewinn: 67 %, 3 Monate in Folge mit Handelsgewinn: 48 %

**Perspektive fundedFair60** · Konten 129 · verschiedene Funded-Pfade 129

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 129 | 129 | 537 | 50.537 | 0,00 | 0,00 | 0,00 | **0,00** | 11,22 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 99 % | 0 % |
| 60 | 129 | 129 | 2.100 | 52.100 | 0,00 | 0,00 | 0,00 | **0,00** | 576 | 0,00 | 0,00 | 1.220 | 2.094 | 0,00 | 64 % | 0 % |
| 90 | 109 | 109 | 2.536 | 52.536 | 436 | 1.534 | 1.509 | **1.358** | 1.321 | 0,00 | 0,00 | 2.094 | 2.946 | 1.358 | 30 % | 0 % |
| 120 | 87 | 87 | 2.740 | 52.740 | 640 | 2.836 | 2.800 | **2.520** | 1.887 | 0,00 | 0,00 | 2.945 | 3.709 | 2.520 | 33 % | 0 % |
| 180 | 45 | 45 | -1.556 | 48.444 | 0,00 | 0,00 | 0,00 | **0,00** | 1.764 | 0,00 | 0,00 | 4.874 | 5.782 | 0,00 | 64 % | 42 % |
| 365 | 19 | 19 | -1.894 | 48.106 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 100 % |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 100/129 Konten, Median 63,00 T; 2. Zahlung 71/129 Konten, Median 95,00 T; 3. Zahlung 43/129 Konten, Median 149 T

30-Tage-Blöcke: n=705, Median 0,00, Mittel 414, ohne Eingang 78 %, ≥500: 22 %, ≥1000: 22 %, ≥1400: 14 %, ≥2000: 10 %, 2 Monate in Folge mit Eingang: 13 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 0 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 67 %, 3 Monate in Folge mit Handelsgewinn: 49 %


### P1-Pro-1T – P1 nur Short · Pro 50K · 1 Tick

**Perspektive eval** · Konten 165 · verschiedene Funded-Pfade 16

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 165 | 165 | 945 | 50.846 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 0 % |
| 60 | 129 | 129 | 2.841 | 51.590 | 0,00 | 0,00 | 0,00 | **0,00** | 41,66 | 0,00 | 0,00 | 0,00 | 470 | 0,00 | 92 % | 0 % |
| 90 | 109 | 109 | 4.978 | 51.989 | 0,00 | 0,00 | 0,00 | **0,00** | 341 | 0,00 | 0,00 | 587 | 1.614 | 0,00 | 61 % | 0 % |
| 120 | 87 | 87 | 6.014 | 52.811 | 711 | 882 | 882 | **794** | 890 | 0,00 | 0,00 | 878 | 2.221 | 794 | 28 % | 0 % |
| 180 | 45 | 45 | 6.794 | 53.518 | 1.418 | 2.402 | 882 | **794** | 1.726 | 587 | 794 | 2.542 | 4.459 | 794 | 0 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 106/165 Konten, Median 100 T; 2. Zahlung 82/165 Konten, Median 134 T; 3. Zahlung 73/165 Konten, Median 185 T

30-Tage-Blöcke: n=627, Median 0,00, Mittel 330, ohne Eingang 74 %, ≥500: 25 %, ≥1000: 12 %, ≥1400: 12 %, ≥2000: 2 %, 2 Monate in Folge mit Eingang: 16 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 0 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 96 %, 3 Monate in Folge mit Handelsgewinn: 87 %

**Perspektive funded** · Konten 231 · verschiedene Funded-Pfade 231

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 166 | 166 | 945 | 50.945 | 0,00 | 0,00 | 0,00 | **0,00** | 154 | 0,00 | 0,00 | 0,00 | 953 | 0,00 | 84 % | 0 % |
| 60 | 130 | 130 | 2.242 | 52.242 | 142 | 0,00 | 0,00 | **0,00** | 776 | 0,00 | 0,00 | 1.330 | 2.916 | 0,00 | 53 % | 0 % |
| 90 | 110 | 110 | 2.612 | 52.612 | 476 | 2.201 | 1.488 | **1.339** | 1.786 | 0,00 | 0,00 | 3.487 | 5.421 | 1.339 | 27 % | 0 % |
| 120 | 88 | 88 | 2.625 | 52.625 | 472 | 4.186 | 4.138 | **3.725** | 3.509 | 1.295 | 1.800 | 5.229 | 5.593 | 3.725 | 3 % | 0 % |
| 180 | 46 | 46 | 3.044 | 53.044 | 912 | 5.782 | 5.676 | **5.108** | 5.030 | 3.636 | 3.742 | 5.516 | 7.585 | 5.108 | 0 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 164/231 Konten, Median 56,50 T; 2. Zahlung 108/231 Konten, Median 93,00 T; 3. Zahlung 95/231 Konten, Median 122 T

30-Tage-Blöcke: n=635, Median 0,00, Mittel 797, ohne Eingang 55 %, ≥500: 45 %, ≥1000: 39 %, ≥1400: 33 %, ≥2000: 14 %, 2 Monate in Folge mit Eingang: 55 %, twoOf: 130 Fenster, 3 Monate in Folge mit Eingang: 33 %, threeOf: 110 Fenster, 2 Monate in Folge mit Handelsgewinn: 91 %, 3 Monate in Folge mit Handelsgewinn: 51 %

**Perspektive fundedFair60** · Konten 129 · verschiedene Funded-Pfade 129

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 129 | 129 | 945 | 50.945 | 0,00 | 0,00 | 0,00 | **0,00** | 173 | 0,00 | 0,00 | 0,00 | 953 | 0,00 | 81 % | 0 % |
| 60 | 129 | 129 | 2.242 | 52.242 | 142 | 0,00 | 0,00 | **0,00** | 782 | 0,00 | 0,00 | 1.330 | 2.916 | 0,00 | 53 % | 0 % |
| 90 | 109 | 109 | 2.643 | 52.643 | 480 | 2.402 | 1.488 | **1.339** | 1.802 | 0,00 | 0,00 | 3.487 | 5.433 | 1.339 | 27 % | 0 % |
| 120 | 87 | 87 | 2.625 | 52.625 | 472 | 4.186 | 4.138 | **3.725** | 3.550 | 1.295 | 1.800 | 5.249 | 5.598 | 3.725 | 2 % | 0 % |
| 180 | 45 | 45 | 3.076 | 53.076 | 912 | 5.888 | 5.676 | **5.108** | 5.028 | 3.632 | 3.742 | 5.516 | 7.585 | 5.108 | 0 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 129/129 Konten, Median 64,00 T; 2. Zahlung 107/129 Konten, Median 93,00 T; 3. Zahlung 94/129 Konten, Median 122 T

30-Tage-Blöcke: n=591, Median 0,00, Mittel 839, ohne Eingang 53 %, ≥500: 47 %, ≥1000: 41 %, ≥1400: 34 %, ≥2000: 14 %, 2 Monate in Folge mit Eingang: 54 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 33 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 91 %, 3 Monate in Folge mit Handelsgewinn: 51 %


### P1-Pro-2T – P1 nur Short · Pro 50K · 2 Ticks

**Perspektive eval** · Konten 165 · verschiedene Funded-Pfade 14

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 165 | 165 | 954 | 50.828 | 0,00 | 0,00 | 0,00 | **0,00** | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 0,00 | 100 % | 0 % |
| 60 | 129 | 129 | 2.832 | 51.522 | 0,00 | 0,00 | 0,00 | **0,00** | 28,70 | 0,00 | 0,00 | 0,00 | 290 | 0,00 | 95 % | 0 % |
| 90 | 109 | 109 | 5.126 | 51.968 | 0,00 | 0,00 | 0,00 | **0,00** | 335 | 0,00 | 0,00 | 543 | 1.823 | 0,00 | 64 % | 0 % |
| 120 | 87 | 87 | 5.726 | 52.222 | 122 | 891 | 891 | **802** | 880 | 0,00 | 0,00 | 1.241 | 2.546 | 802 | 30 % | 0 % |
| 180 | 45 | 45 | 6.446 | 53.176 | 1.076 | 891 | 891 | **802** | 1.765 | 487 | 802 | 2.504 | 4.802 | 802 | 0 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 101/165 Konten, Median 105 T; 2. Zahlung 77/165 Konten, Median 140 T; 3. Zahlung 63/165 Konten, Median 184 T

30-Tage-Blöcke: n=627, Median 0,00, Mittel 327, ohne Eingang 75 %, ≥500: 21 %, ≥1000: 12 %, ≥1400: 12 %, ≥2000: 6 %, 2 Monate in Folge mit Eingang: 12 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 0 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 96 %, 3 Monate in Folge mit Handelsgewinn: 86 %

**Perspektive funded** · Konten 231 · verschiedene Funded-Pfade 231

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 166 | 166 | 954 | 50.954 | 0,00 | 0,00 | 0,00 | **0,00** | 149 | 0,00 | 0,00 | 0,00 | 967 | 0,00 | 86 % | 0 % |
| 60 | 130 | 130 | 2.108 | 52.108 | 7,50 | 0,00 | 0,00 | **0,00** | 686 | 0,00 | 0,00 | 1.332 | 2.932 | 0,00 | 54 % | 0 % |
| 90 | 110 | 110 | 2.858 | 52.858 | 703 | 1.714 | 1.309 | **1.178** | 1.607 | 0,00 | 0,00 | 3.303 | 3.741 | 1.178 | 27 % | 0 % |
| 120 | 88 | 88 | 3.017 | 53.017 | 896 | 3.897 | 3.896 | **3.506** | 3.073 | 1.284 | 1.800 | 3.736 | 5.488 | 3.506 | 3 % | 0 % |
| 180 | 46 | 46 | 2.990 | 52.990 | 825 | 4.500 | 4.500 | **4.050** | 4.594 | 3.309 | 3.737 | 5.494 | 5.957 | 4.050 | 0 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 164/231 Konten, Median 57,00 T; 2. Zahlung 107/231 Konten, Median 97,00 T; 3. Zahlung 91/231 Konten, Median 147 T

30-Tage-Blöcke: n=635, Median 0,00, Mittel 756, ohne Eingang 57 %, ≥500: 41 %, ≥1000: 36 %, ≥1400: 30 %, ≥2000: 15 %, 2 Monate in Folge mit Eingang: 50 %, twoOf: 130 Fenster, 3 Monate in Folge mit Eingang: 2 %, threeOf: 110 Fenster, 2 Monate in Folge mit Handelsgewinn: 90 %, 3 Monate in Folge mit Handelsgewinn: 61 %

**Perspektive fundedFair60** · Konten 129 · verschiedene Funded-Pfade 129

| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 129 | 129 | 954 | 50.954 | 0,00 | 0,00 | 0,00 | **0,00** | 166 | 0,00 | 0,00 | 0,00 | 967 | 0,00 | 83 % | 0 % |
| 60 | 129 | 129 | 2.115 | 52.115 | 15,00 | 0,00 | 0,00 | **0,00** | 691 | 0,00 | 0,00 | 1.332 | 2.932 | 0,00 | 54 % | 0 % |
| 90 | 109 | 109 | 2.908 | 52.908 | 708 | 1.714 | 1.482 | **1.334** | 1.622 | 0,00 | 0,00 | 3.341 | 3.742 | 1.334 | 27 % | 0 % |
| 120 | 87 | 87 | 3.017 | 53.017 | 896 | 3.897 | 3.896 | **3.506** | 3.108 | 1.284 | 1.800 | 3.740 | 5.528 | 3.506 | 2 % | 0 % |
| 180 | 45 | 45 | 2.964 | 52.964 | 786 | 4.500 | 4.500 | **4.050** | 4.623 | 3.309 | 3.737 | 5.494 | 5.964 | 4.050 | 0 % | 0 % |
| 365 | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |

Zeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): 1. Zahlung 129/129 Konten, Median 66,00 T; 2. Zahlung 106/129 Konten, Median 96,50 T; 3. Zahlung 90/129 Konten, Median 146 T

30-Tage-Blöcke: n=591, Median 0,00, Mittel 798, ohne Eingang 55 %, ≥500: 43 %, ≥1000: 38 %, ≥1400: 32 %, ≥2000: 16 %, 2 Monate in Folge mit Eingang: 50 %, twoOf: 129 Fenster, 3 Monate in Folge mit Eingang: 2 %, threeOf: 109 Fenster, 2 Monate in Folge mit Handelsgewinn: 90 %, 3 Monate in Folge mit Handelsgewinn: 62 %

