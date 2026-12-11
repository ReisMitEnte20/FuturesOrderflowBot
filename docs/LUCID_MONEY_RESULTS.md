# Geld-Prognose – ein LucidFlex-50K-Konto (Ergebnis)

Lauf `mny-20261211-015000` (Register: `docs/LUCID_MONEY_REGISTER.md`, Konfiguration eingefroren: `config/propfirms/lucid-money.json`).
Strategie unverändert aus `e60-20261211-011303`: **B/R0** = NY-POC + Eröffnungs-Pullback (V1 + OIP-P ohne Delta), Market-Einstieg, 3 MNQ fest.
Vergleich: **A/R0**. Nur MNQ. London 08:00–11:00 UK und NY 09:30–12:00 ET, 231 Börsentage vom 02.01. bis 24.11.2026, 165 Starts.
Ein Konto je Start. Überlappende Starts sind alternative Starttermine, kein Portfolio.

**Alle Zahlungseingänge sind modelliert:** Die heutigen LucidFlex-Regeln werden auf historische Kurse angewendet. Es gibt keine beobachteten Auszahlungen.
Die Strategie wurde auf genau diesen Daten entwickelt. Das Ergebnis ist eine Rückschau, keine Erfolgswahrscheinlichkeit.

Dashboard: `http://127.0.0.1:5899/backtesting?view=results&e60=e60-20261211-011303&mny=mny-20261211-015000`

## Kontrolle gegen E60 (alle ✓)

| Prüfung | Erwartet | Ergebnis |
|---|---|---|
| B/R0 Pässe bis Tag 60 (alle / fair) | 81 / 59 | 81 / 59 |
| A/R0 Pässe bis Tag 60 (alle / fair) | 60 / 40 | 60 / 40 |
| B/R0, offen an Tag 30 → Tag 60 (bestanden / verloren / blockiert / offen / Daten fehlen) | 150: 66 / 0 / 1 / 69 / 14 | gleich |
| Geldlauf: Eval-Pässe bis Tag 60, B / A | 81 / 60 | 81 / 60 |

Die Browser-Rechnung (`moneyApi.aggregate`) stimmt in allen 64 Serverzeilen überein.

## Gebühren und Regeln (Quellen abgerufen am 2026-12-11)

- **Eval-Kaufpreis:** nicht belegbar (lucidtrading.com: HTTP 403; die Hilfeartikel sagen nur „One-time fee, no monthly rebilling“).
  - Der Bericht zeigt deshalb „Auszahlung vor Eval-Gebühr“ und die Formel „minus Kaufpreis“.
  - Der Preis ist einstellbar (`mnyx`). Schalter: „Gesamtergebnis inkl. Kaufpreis“ oder „schon bezahlt: ab heute zufließend“.
- **Weitere Gebühren:** Eine Aktivierungsgebühr gibt es nicht (belegt). Laufende Gebühren und Auszahlungsgebühren sind nicht dokumentiert und mit 0 angesetzt.
- **Auszahlungsbedingungen:**
  - 5 qualifizierende Tage ≥ 150 USD im Zyklus, Zyklus-Netto > 0, Mindestbetrag 500 USD.
  - Betrag: 50 % des Gewinns, höchstens 2.000 USD.
  - Split 90/10, Eingang „within 2 business days“.
  - Nach einer Auszahlung ist die MLL fest bei 50.100. Es gibt keinen Puffer.
  - Nach 5 Auszahlungen ist das Konto Live; das wird nicht simuliert.
- **Entnahmeregel P0** (vor dem Lauf festgelegt): An jedem Tagesende, an dem alle Bedingungen erfüllt sind, wird sofort der Höchstbetrag beantragt.
  - Danach sinkt der Kontostand um die Auszahlung. Qualifizierende Tage und Zyklus starten neu.
  - Derselbe Gewinn kann nicht zweimal ausgezahlt werden.
- **Kosten und Verlustgrenzen:**
  - Handelsgebühr 0,50 USD je Seite plus 1 bzw. 2 Ticks Slippage, bereits im Trade-Netto. Diese Kosten werden nicht ein zweites Mal abgezogen.
  - Vertragliche Tagesverlustgrenze: 1.200 USD (Lucid-DLL-Option). Kein persönlicher Tagesstopp.
- **Unklare Regel:** Im Fließtext steht „50 % of account balance“, in der Tabelle „50 % of Profit“.
  - Gerechnet wird „Profit“. Die Lesart „Balance“ würde immer an der 2.000-Grenze kappen und das Konto unter die MLL drücken; sie ist nur als Anmerkung geführt.
- **5 statt 6 Auszahlungen:** Die Legacy-Regel mit 6 Auszahlungen gilt nur für Konten bis 27.02.2026.

Quellen: support.lucidtrading.com, Artikel 12945790 (Evaluation), 12945796 (Payouts), 12945815 (Drawdown), 12945808 (Scaling), 16226050 (Customization).

## Tabelle A – „Ich starte heute mit einer Eval“ (B/R0, 1 Tick, alle beobachtbaren Starts)

Gezählt wird nur Geld, das bis zum Stichtag bei dir angekommen ist (nach Split). Alle Beträge sind vor dem Eval-Kaufpreis.

| Stichtag | auswertbar | noch Eval | Funded ohne Zahlung | ≥ 1 Auszahlung | verloren | ohne Zahlung | Daten fehlen | Median | mittlere 50 % | Mittelwert |
|---|---|---|---|---|---|---|---|---|---|---|
| 30 | 165 | 150 | 15 | 0 | 0 | 165 | 0 | 0 | 0–0 | 0 |
| 60 | 129 | 70 | 50 | 9 | 0 | 120 | 36 | **0** | 0–0 | 35,31 |
| 90 | 109 | 30 | 47 | 32 | 0 | 77 | 56 | **0** | 0–504,90 | 178,13 |
| 120 | 87 | 29 | 0 | 58 | 0 | 29 | 78 | 504,90 | 0–735,75 | 637,86 |

- Bis einschließlich Tag 90 ist der **Median 0 USD**. Den Mittelwert heben wenige Konten: Bei Tag 60 tragen 5 Konten 56 % der Summe, bei Tag 90 tragen 5 Konten 30 %.
- Beantragt, aber am Stichtag noch nicht angekommen: 1 / 5 / 3 Konten bei Tag 60 / 90 / 120. Diese Beträge zählen nicht.
- **Feste Startmenge** (87 Starts, alle bis Tag 120 beobachtbar):

  | Stichtag | ohne Zahlung | Mittelwert | Median |
  |---|---|---|---|
  | 60 | 78 von 87 | 52,36 | 0 |
  | 90 | 58 von 87 | 168,42 | 0 |
  | 120 | 29 von 87 | 637,86 | 504,90 |

  Die unterschiedlichen Datenenden verschieben die Nullquote nur leicht (Tag 60: 93 % bei allen gegenüber 90 % in der festen Menge); die Mediane bleiben gleich.
- Kein Konto ging endgültig verloren (bei 1 Tick). Bei 2 Ticks gingen bis zum Datenende 19 Evals verloren.
- **Praktisch blockiert:** 3 Konten (Starts 20., 23. und 24.03.) hängen bei 48.002 USD fest, 2 USD über der MLL. Jeder weitere Trade ist dort risikogesperrt.
  Sie gelten als „noch Eval“, zahlen aber ohne Reset nie aus.

## Tabelle B – „Ich bin bereits Funded“ (bedingt, ab erstem Funded-Handelstag)

Diese Tabelle gilt nur für Konten, die Funded wurden. Sie ist keine Erwartung für jemanden, der heute eine Eval kauft.

| Tage ab Funded | Konten | ohne Zahlung | Median | mittlere 50 % | Ø 1. / 2. / weitere | verschiedene Funded-Starttage |
|---|---|---|---|---|---|---|
| 30 | 73 | 16 | 504,90 | 504,90–504,90 | 611,69 / 0 / 0 | 9 |
| 60 | 61 | 5 | 504,90 | 504,90–510,30 | 562,04 / 0 / 0 | 7 |
| 90 | 54 | 0 | 1.330,42 | 1.330,42–1.338,52 | 545,61 / 1.001,08 / 0 | 5 |
| 120 | 0 | – | nicht belastbar | – | – | – |

- Bis zur ersten Auszahlung vergehen im Median 17 Tage bis zum Antrag und 19 Tage bis zum Eingang.
- Die 148 Funded-Konten starten an nur **15 verschiedenen Tagen**. Die Fallzahlen überzeichnen deshalb die Unabhängigkeit stark.

## 1.400 USD im Monat? (nicht überlappende 30-Tage-Blöcke, Nullmonate zählen mit)

Die vier Zahlen je Block: (a) Ø Handels-PnL, (b) Ø entnehmbar/beantragt, (c) Ø an dich nach Split, (d) netto nach Gebühren.
(d) = (c), im ersten Block ab Eval-Start zusätzlich minus Kaufpreis.

| Ab Eval-Start | beobachtbar | (a) | (b) | (c) | (c) ≥ 1.400 | (a) ≥ 1.400 |
|---|---|---|---|---|---|---|
| Tag 1–30 | 165 | 1.314,29 | 0 | 0 | 0 | 72 |
| Tag 31–60 | 129 | 1.485,62 | 43,58 | 35,31 | 0 | 68 |
| Tag 61–90 | 109 | 1.395,11 | 195,55 | 136,35 | 2 | 54 |
| Tag 91–120 | 87 | 2.059,07 | 539,91 | 469,44 | 8 | 54 |

| Ab Funded-Start | beobachtbar | (a) | (b) | (c) | (c) ≥ 1.400 |
|---|---|---|---|---|---|
| Tag 1–30 | 73 | 2.040,29 | 679,66 | 611,69 | 12 |
| Tag 31–60 | 61 | 584,43 | 230,96 | 160,89 | 0 |
| Tag 61–90 | 54 | 3.606,33 | 1.112,32 | 1.054,15 | 9 |
| Tag 91–120 | 0 | – | – | – | nicht beobachtbar |

- **Zwei aufeinanderfolgende Blöcke mit ≥ 1.400 USD bei dir:** 0 von 129 Konten ab Eval-Start, 0 von 61 ab Funded-Start.
  Das gilt auch bei 2 Ticks, im Stresstest und für A/R0.
- Der Handels-PnL liegt oft über 1.400, aber das Geld kommt nicht bei dir an. Gründe:
  - Der Eval-Gewinn verfällt beim Pass.
  - Funded gilt die 50-%-Regel mit der 2.000-USD-Kappung.
  - Danach braucht es wieder 5 qualifizierende Tage.

## Beispielkonten (Regel vorab: nächstliegend an P25 / Median / P75 der bis Tag 90 angekommenen Summe)

| Rolle | Start | bestanden | 1. Auszahlung (Antrag → Eingang) | Zahlungen an dich | Ende |
|---|---|---|---|---|---|
| schwach (P25 = 0) | 20.03.2026 | – | – | 0 | Eval offen, bei 48.002 festgefahren |
| typisch (Median = 0) | 23.03.2026 | – | – | 0 | Eval offen, bei 48.002 festgefahren |
| stark (P75 = 504,90) | 26.05.2026 | 31.07.2026 | 19.08. → 21.08.2026 | 504,90 + 825,52 + 1.800,00 = 3.130,42 | Funded aktiv bis 18.11. |

- Die Regel wählt bei Gleichstand den frühesten Start. Bei 77 Nullkonten (30 noch Eval, 47 Funded ohne Zahlung) trifft sie die festgefahrenen Konten.
- Nachtrag nach dem ersten Lauf: Ein schon gezeigtes Konto wird übersprungen.
- Netto = Summe − Kaufpreis.

## Handprüfungen

**Konto mit Auszahlung, Start 26.05.2026 (B/R0, 1 Tick):**

- **Pass am 31.07.:** Gewinn 3.759 ≥ 3.480. Die nötige Summe folgt aus der Consistency-Regel (bester Tag 1.392 / 0,4 = 3.480). Funded startet am 03.08. mit 50.000.
- **Auszahlung 1:**
  - Qualifizierende Tage: 10.08. (189), 11.08. (261), 12.08. (156), 14.08. (238,50), 19.08. (744).
  - Zyklus-Netto: −12 − 81 + 189 + 261 + 156 + 238,50 − 373,50 + 744 = 1.122.
  - Kontostand 51.122 → 50 % = **561,00** → an dich 561 × 0,9 = **504,90**.
  - Antrag Mi 19.08., Eingang Fr 21.08. Danach Kontostand 50.561, MLL fest 50.100, Puffer 461.
- **Auszahlung 2:**
  - Qualifizierende Tage: 26.08. (406,50), 02.09. (234), 09.09. (343,50), 12.10. (633), 16.10. (333).
  - Kontostand 51.834,50 → **917,25** → an dich **825,52**. Das sind 825,525 mit Banker's Rounding; Lucids Rundung ist unbekannt (± 1 Cent).
  - Antrag Fr 16.10., Eingang Di 20.10.
- **Auszahlung 3:** am 05.11. bei 55.172,75. 50 % = 2.586,38 → gekappt auf **2.000** → **1.800**. Eingang Mo 09.11.
- **Stichtage ab Eval-Start:**
  - Tag 90 (23.08.): 504,90 angekommen.
  - Tag 120 (22.09.): weiterhin 504,90; die 2. Auszahlung kommt erst nach dem Stichtag.
  - Ab Funded, Tag 60 (01.10.): nur 504,90.

**Beantragt, aber noch nicht angekommen, Start 22.06.2026:** An Tag 60 (20.08.) ist die Auszahlung beantragt (19.08.), der Eingang ist erst am 21.08.
Angekommen: 0. Unterwegs: 504,90. Status „Funded ohne Zahlung“.

**Voll beobachtetes Konto ohne Auszahlung, Start 20.03.2026:**

- 44 Trades, Summe −1.998. Der Kontostand war nie über 50.000.
- Ab 48.002 (2 USD über der MLL) ist jeder Trade risikogesperrt.
- Beobachtbar bis 18.11. Es zählt an allen Stichtagen als bekannte 0, nicht als „Daten fehlen“.

**Eingebauter Fehlerfund:** Die Tageszeile der Engine zog am Auszahlungstag die Auszahlung bereits vom Tages-PnL ab.
Für den Handels-PnL (a) und den Kontopfad wird jetzt `DayPnl + Payout` verwendet. Auszahlungen und Status waren nicht betroffen.

## Empfindlichkeit (ab Eval-Start, B/R0)

| Variante | Tag 60: Median · Ø · ohne Zahlung | Tag 90 | Tag 120 | verschiedene Antragstage |
|---|---|---|---|---|
| 1 Tick | 0 · 35,31 · 120/129 | 0 · 178,13 · 77/109 | 504,90 · 637,86 · 29/87 | 10 Tage für 214 Anträge (05.11.: 53) |
| 2 Ticks | 0 · 34,74 · 120/129 | 0 · 132,28 · 80/109 | 496,80 · 574,32 · 29/87 | 10 Tage für 178 |
| 1 Tick, Stress | 0 · 0 · 129/129 | 0 · 0 · 109/109 | 0 · 200,00 · 67/87 | 8 Tage für 96 |
| 2 Ticks, Stress | 0 · 0 · 129/129 | 0 · 0 · 109/109 | 0 · 137,76 · 76/87 | 7 Tage für 73 |

- **Stress:** An 25.06., 31.07. und 20.10. wird nicht gehandelt; Eval und Funded sind komplett neu gerechnet. Ohne diese drei Markttage zahlt bis Tag 90 kein einziges Konto aus.
- Alle Werte sind historische Häufigkeiten aus überlappenden Startterminen. Es gibt keine Monte-Carlo-Rechnung.
- **A/R0, 1 Tick, ab Eval-Start:**
  - Tag 60: Median 0, 126 von 129 ohne Zahlung.
  - Tag 90: Median 0, Mittelwert 99,91.
  - Tag 120: Median 563,62, Mittelwert 454,18, 32 von 87 ohne Zahlung.

## Vorwärtstest

**0 echte Vorwärtstage, 0 Trades.** Freeze 2026-12-11. Forschungsbestand: 448 Sessions (NY bis 18.11., London bis 24.11.).
Register: `artifacts/strategy-research/forward/ledger.json`, 9 Sessions mit je einem Eintrag. Erneutes Einlesen ändert bestehende Einträge nicht (Test).

| Session | Klasse | Grund für die Sperre |
|---|---|---|
| NY 19.11. | bisher unangesehen | unvollständig |
| NY 20.11. | bisher unangesehen | nur gruppierte 1m-Kerzen |
| London/NY 30.11. | bisher unangesehen | nur gruppierte 1m-Kerzen |
| London 27.11. | bisher unangesehen | NY-Vortagsprofil 26.11. fehlt |
| London/NY 02.12. | bisher unangesehen | NY-Vortagsprofil 01.12. fehlt |
| NY 27.11. | bereits für Forschung benutzt | – |
| London 03.12. | bereits für Forschung benutzt | – |

Der Mitschnitt vom 07.12. liegt außerhalb der Sessionzeiten.

Nächste Aufnahme (lokal, ATAS läuft weiter, keine Orders), jeweils mit einem MNQ-Chart in Scale 1 mit Bridge:

```
powershell -ExecutionPolicy Bypass -File research\atas-live-bridge\capture-session.ps1 -Session NewYork -Date 2026-12-14
powershell -ExecutionPolicy Bypass -File research\atas-live-bridge\capture-session.ps1 -Session London  -Date 2026-12-15
powershell -ExecutionPolicy Bypass -File research\atas-live-bridge\capture-session.ps1 -Session NewYork -Date 2026-12-15
```

Danach Kerzen und Footprint extrahieren und `POST /api/backtest/ofv2/money/run` erneut aufrufen.

## Fingerabdruck

SHA-256 (erste 16 Hex-Zeichen) der Eingaben steht im Lauf. Erfasst sind:
- Kandidaten und Config aus E60,
- `lucidflex-50k.json` und `lucid-money.json`,
- NY- und London-Kerzen,
- Footprint-Index.
