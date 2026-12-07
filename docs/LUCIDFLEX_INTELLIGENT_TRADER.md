# LucidFlex Intelligent Trader V1 – Evaluation/Funded-Simulation, Audit, Time-to-Pass, Auszahlungen

Stand: 2026-12-07. Lauf: `ltr-20261207-010658` (Quelle: V2-Standardlauf `ofv2-20261206-201634`, Laufzeit 15,5 s).
Engine: `src/TradingBot.Backtesting/PropFirm/LucidTraderEngine.cs` · Service: `src/TradingBot.DevDashboard/Services/Research/OrderflowV2Service.LucidTrader.cs` ·
Szenarien (vor dem ersten Lauf festgelegt): [`config/propfirms/lucidflex-intelligent-trader.json`](../config/propfirms/lucidflex-intelligent-trader.json) ·
Tests: `tests/TradingBot.Tests/Research/LucidTraderTests.cs`, `dashboard/tests/trader.test.mjs` · Regeln: [LUCIDFLEX_50K_RULES.md](LUCIDFLEX_50K_RULES.md).

Dashboard: `http://127.0.0.1:5899/backtesting?view=results&lt=ltr-20261207-010658` mit den Tabs
Konto · Zeit bis Bestehen · Auszahlungen · Risiko · Konto-Replay · Audit · Verzögerung · Vergleich · Regeln.

**Nur Simulation.** Keine Orders, keine Broker-API, keine Verbindung zum Lucid-Konto, kein Paper-Start. Die Signale von NY POC V1 sind unverändert.
**Die 231 Startdaten überlappen und sind nicht unabhängig.** Zählungen sind keine Erfolgswahrscheinlichkeit. Eine Summe über Startdaten ist kein erzielbares Einkommen.

## 1. Was gebaut wurde

| Baustein | Inhalt |
|---|---|
| Engine | Gleiche Signal-Engine für Evaluation und Funded; nur die Risiko- und Tagesregeln unterscheiden sich. Statusmodell: READY, WAITING_FOR_SETUP, POSITION_OPEN, DAILY_TARGET_REACHED, DAILY_LOSS_LOCKED, CONSISTENCY_PENDING, PROFIT_TARGET_REACHED, EVALUATION_PASSED, ACCOUNT_BREACHED, DATA_INCOMPLETE. Ereignisprotokoll je Einstieg, Ausstieg, Sperre und Tagesende. |
| Evaluation Mode | Bestehen wird nach **jedem** Trade geprüft (Ziel 3.000, mind. 3 Handelstage, Consistency 40 %). Danach werden keine Trades mehr eröffnet. Das Ziel ohne Consistency ist kein Bestehen. Nach 14 Tagen gibt es weder Abbruch noch höheres Risiko. |
| Offene Verluste | Lucid dokumentiert das nicht, deshalb drei Modi. **offen (sicher)**: Kerzen, die vollständig in der Position lagen; bei einem Stop zählt der Ausstieg (Hauptannahme). **offen (höchstens)**: zusätzlich das Extrem der Ausstiegskerze. **nur realisiert**. |
| Consistency C0–C4 | Sperren nur neue Einstiege; laufende Trades behalten ihren Ausstieg. C1: nach 2 Gewinnern in Folge. C2: ab +1.000 Tagesgewinn. C3: ab Tagesziel +600. C4: nach ≥ 2 Trades mit positivem Tagesergebnis. |
| Risiko R0–R4 | R0: feste Kontrakte. R1: festes Budget. R2: halbes Budget bei weitem Stop (> 1,5 × Median der letzten 50). R3: halbes Budget ab 500 Drawdown. R4: Budget ≤ 25 % des Abstands zur nächsten Grenze. Für alle gilt `RiskPerContract = Stop × 2 + Gebühren + 2 Ticks Slippage je Seite` und `floor(Budget / RiskPerContract)`. Harte Grenzen: DLL-Rest, MLL-Puffer − 100, max. 10 Kontrakte, Prop-Limit. Ist schon 1 Kontrakt zu groß, entfällt der Trade. Kein Martingale, kein Nachkaufen, keine Erhöhung nach Verlusten. |
| Auszahlung P0–P3 | P0: frühestmöglich. P1: nur mit 1.000 Restabstand zur Locked MLL. P2: Teilbetrag, 750 Puffer bleiben. P3: frühestens alle 10 Börsentage. |
| Einzelkonto | Ein Konto ab dem ersten Handelstag (Evaluation → Funded → Auszahlungen → Verlust/Datenende), ohne freie Neustarts. Varianten mit und ohne Neukauf am nächsten Handelstag. Kaufpreise werden nur ausgewiesen, wenn sie in der Konfiguration eingetragen sind (aktuell `null`). |
| Stress | Slippage 1–4 Ticks (Fills neu simuliert), +1–3 Ticks nur als Kosten auf identischen Trades, Gebühren × 1,5 / × 2, Stops 2 Ticks schlechter, 10 % / 20 % verpasste Einstiege (fester Hash). |
| Monte Carlo | 3 Szenarien × 5 Methoden × 10.000 Pfade über 231 Tage: Tages-Bootstrap inkl. Tage ohne Trade, 10-Tage-Block-Bootstrap, Kostenstress, 15 % verpasste Trades, zufällige Slippage 0–3 Ticks. Jeder Pfad läuft durch die volle Konto-Engine. Seeds sind deterministisch. |

## 2. Reproduktion und Audit

- **Reproduktion von `lucid-20261207-000539`: 20 / 20 Kombinationen identisch** (A/B × 1–5 MNQ × offen/realisiert). Mit Altwert-Konfiguration ist die neue Engine **0 Abweichungen** von LucidFlexSimulator über 4.620 Konten. Tradeliste A · 1 Tick = 142 Trades / 3.880,74 USD = Benchmark.
- **Die 55 Verluste bei A · 4 MNQ sind technisch korrekt**, sofern offene Verluste intraday zählen. Sie stammen aus **2 historischen Ereignissen**:
  - **13.05.2026, Trade #6115** (45 Startdaten). Kontostand 50.070,08, MLL 49.975,84, Puffer also **94,24 USD**. Der Long-Trade lag vor dem Ziel 14 Punkte im Minus; bei 4 MNQ sind das 112 USD offen. Dieser Verlust lag in Kerzen **vollständig vor der Ausstiegskerze** und ist damit sicher, kein Kerzenartefakt. Realisiert wäre der Trade +392,88 gewesen.
  - **15.07.2026, Trade #8988** (10 Startdaten). Puffer 127,52, sicher offen 276 USD, realisiert +1.172,88.
- **Warum B · 4 MNQ keines verlor:** Die D9-Regel hatte vorher Verlusttrades von A ausgelassen: #3397 (16.03.) und #5065 (21.04.) bzw. #8792 (10.07.). B ging deshalb mit **496 statt 94 USD** bzw. **467 statt 128 USD** Puffer in denselben Trade. Es ist derselbe Trade; der Unterschied liegt im Kontopfad.
- **Altwert-MAE-Fehler gefunden und korrigiert:** Die alte MAE nahm das Extrem der Ausstiegskerze auch jenseits des Stops (69 von 142 Trades; größter Fall 127 statt höchstens 108 Punkte). Auf das Ergebnis des Altlaufs hatte das zufällig keinen Einfluss (OpenSure = OpenMax = Altwert bei allen Verlusten). Korrektur: neue Felder `OpenLossSurePoints` / `OpenLossMaxPoints` im V2-Simulator. Die Trades bleiben unverändert. Kontrolle: 0 Stop-Trades mit sicherem offenen Verlust über dem Ausstieg.
- **Prüfliste mit 10 Punkten:** Ein DLL-Treffer wird nie als Kontoverlust gewertet. Drawdown, Gebühren, EOD-Trailing, Tageswechsel und MLL nach Auszahlung sind korrekt. Die Prüfung erfolgt je Trade. Punkt 2/3 (MAE) ist korrigiert. Punkt 10: viele Startdaten erben dasselbe Ereignis (55 Starts → 2 Trades).
- **Sicherheitsklassen (Hauptmodus):** Über alle Szenarien sind alle Verluste „sicher“, 0 „möglich“. Die Spanne entsteht nur durch die Annahme offen vs. realisiert.

## 3. Lucid-Regeln: neu geprüft (2026-12-07)

| Punkt | Beleg | Umsetzung |
|---|---|---|
| Automatisierung | „Automated trading systems and trade copiers are permitted“, Verantwortung beim Trader ([Other Trading Activities](https://support.lucidtrading.com/en/articles/11404728-other-trading-activities)) | nur Simulation; kein Einfluss |
| Microscalping | verboten, wenn „More than 50% of your profits are generated from trades held for 5 seconds or less“ ([Prohibited Microscalping](https://support.lucidtrading.com/en/articles/11404742-prohibited-microscalping)) | V1: kürzeste Haltedauer 1 Minute (Kerzenraster); Trades ≤ 60 s tragen 0,2 % zum Bruttogewinn bei – weit unter 50 % |
| HFT | „strictly prohibited“, ohne Schwelle ([Prohibited HFT](https://support.lucidtrading.com/en/articles/11404736-prohibited-high-frequency-trading)) | V1 ≈ 0,6 Trades/Tag – nicht betroffen |
| Offene Verluste gegen DLL/MLL | für LucidFlex **nicht dokumentiert** | drei Modi (sicher/höchstens/realisiert) |
| DLL-Reset / Zeitzone | nur „until the next trading session“ | je simuliertem Handelstag |
| Handelstag | für LucidFlex **nicht dokumentiert** (Definition „1+ trade“ nur bei Live/LucidMaxx) | Tag mit ≥ 1 Trade |
| Sessionende | 4:45 PM EST (Handelszeiten) vs. 3:45 PM ET (Customization) | ohne Einfluss: V1 ist früher flat |

## 4. Wichtigste Ergebnisse (Hauptmodus „offen (sicher)“, Slippage 1 Tick)

- **14 Kalendertage sind historisch fast nie erreicht worden.** Am besten schneiden A · 5 MNQ (9 / 223 beobachtbare Starts) und A/B · 4 MNQ (je 6 / 222) ab. Mit 1–3 MNQ und allen Budget-Modellen außer R1-400 (7 / 222) gelang es **in keinem einzigen Fall**.
- **14-Tage-Fenster (A, 1 MNQ):** 129 von 222 Fenstern (58 %) hatten weniger als 3 Gewinntage; im Median 4 Handelstage und 2 Gewinntage. Selbst die Rückschau-Obergrenze bei nachträglich gewählter Größe bis 40 MNQ (Wissen über die Zukunft, nicht handelbar) wäre nur in 32 Fenstern möglich gewesen.
- **Größter Zeitverlust:** Tage ohne Signal. Bei A · 3 MNQ sind es im Mittel 44,3 von 68 Börsentagen bis zum Bestehen (Median 55); dazu 13,3 Gewinntage, 8,1 Verlusttage und 2,4 Tage Consistency-Warten. Meilensteine (Median Börsentage): +500 nach 10, +1.500 nach 27, +3.000 nach 50.
- **Consistency** kostet bei R0 im Mittel nur 2–4 Tage. C2/C3 (Tagesgewinnstopp) verkürzen bei 3 MNQ den Median von 77,5 auf 68 Kalendertage und senken die Funded-Verluste von 16 auf 3. C4 schadet: 46 Evaluationen gehen verloren.
- **Risikomodelle:** R1–R4 verlieren **kein** Konto (MLL-Puffer als harte Grenze). Dafür bleiben mehr Starts unentschieden: R1-250 bestand 145, 86 sind offen, Median 72 KT. R0 · 4 MNQ ist schneller (Median 64 KT), verliert aber 55 Evaluationen.
- **Auszahlungen:** Die erste Auszahlung kam im Median 134,5 Kalendertage nach Evaluationsstart (A · 3 MNQ) bzw. 108 (B · 4 MNQ). Wer früh auszahlt, verliert später häufiger, weil die MLL bei 50.100 fixiert wird und der Kontostand sinkt: A · 3 MNQ mit P0 16 Verluste nach Auszahlung, mit P1 0.
- **Ein durchgehendes Konto ab 02.01.2026:** A · 3 MNQ besteht am 29.06., zahlt 4-mal aus, Trader-Anteil 4.697,32 USD (erste Auszahlung 22.07., 202 Tage nach Start). B · 4 MNQ verliert das erste Funded-Konto am 29.06. nach 1 Auszahlung (666,97). Mit Neukauf folgt ein zweites Konto mit 4 Auszahlungen, zusammen 5.997,15 USD Trader-Anteil bei 2 Käufen; Kaufpreis nicht eingetragen. A · 1 MNQ und R1-250 zahlen in diesem Pfad nichts aus.
- **Ausführung:** Bei der Neusimulation mit 2–4 Ticks wirken schlechtere Fills **milder** als reine Kosten, weil Ziel und Stop mit dem Fill wandern. Beispiel A · 3 MNQ: 4 Ticks neu simuliert ergeben 3.674,74, +3 Ticks nur Kosten 3.454,74 (1 MNQ). Für Entscheidungen zählt die Kostenvariante. Das Bestehen ist robust (A · 3 MNQ besteht in allen Kostenstufen 184–204 Starts); das Funded-Ergebnis sinkt deutlich (Ø Trader je Funded 2.107 → 1.425 bei 4 Ticks).
- **Monte Carlo (modellabhängig):** A · 3 MNQ besteht in 87–92 % der Pfade, aber nur in 0–0,2 % innerhalb von 10 Börsentagen. 7–13 % der Evaluationen gehen verloren, und gut 40 % der Funded-Konten (bezogen auf bestandene Pfade) gehen später verloren. R1-250 hat 0 % MLL-Verluste.

## 5. Antworten auf die 13 Fragen

1. **Sind 14 Tage realistisch?** Mit dieser Strategie nicht: Es gibt zu wenige Signale (≈ 0,6 Trades je Börsentag) und in 58 % der 14-Tage-Fenster weniger als 3 Gewinntage.
2. **Wie oft hat V1 in zwei Wochen bestanden?** 1–3 MNQ: 0. 4 MNQ: 6 / 222 (A und B). 5 MNQ: 9 / 223 (A). Monte Carlo: ≤ 0,2 % (A · 3) bzw. ≤ 2,6 % (B · 4).
3. **Größter Zeitverlust?** Tage ohne Signal (≈ 65 % der Evaluationszeit). Danach folgen Verlusttage, die Gewinne zurückgeben (8 Tage, Ø 43 Tage unter dem Kontohoch).
4. **Wie stark bremst Consistency?** Wenig: 2,4 Tage (3 MNQ) bzw. 3,7 Tage (4 MNQ). Ein großer Einzeltag verschiebt das Ziel, aber selten länger als ein paar Tage.
5. **Sind die 55 Verluste korrekt?** Ja, unter der Annahme intraday zählender offener Verluste. Es sind 2 Ereignisse mit sicher erlittenem offenen Verlust bei sehr kleinem Puffer. Nur realisiert: 0 Verluste.
6. **Warum verlor B · 4 MNQ keines?** D9 hatte zuvor Verlusttrades ausgelassen, deshalb hatte B bei denselben Trades 4–5 × mehr Puffer zur MLL.
7. **Folgen schlechterer Ausführung?** Das Bestehen bleibt weitgehend stabil. Die Funded-Auszahlungen fallen um bis zu ~30–55 %. Die Neusimulation unterschätzt Kosten, weil das Ziel mit dem Fill wandert.
8. **Welche Risikomodelle?** R0 4–5 MNQ ist am schnellsten, hat aber die meisten Verluste. R1-R4 hatten 0 Kontoverluste, bestanden aber langsamer oder gar nicht (mehr unentschiedene Starts). R1-400 ist bei der Geschwindigkeit ähnlich wie 4 MNQ (Median 37 KT bei bestandenen), lässt aber 111 Starts offen. **Keine Empfehlung** – historisch beste Varianten sind nicht übertragbar.
9. **Zeit bis zur ersten Auszahlung inkl. Evaluation?** Median 108–193 Kalendertage, je nach Szenario (B · 4: 108; A · 3: 134,5; A · 2: 192,5).
10. **Auszahlung eines durchgehenden Kontos?** 0 bis 5.997 USD Trader-Anteil im gesamten Datenzeitraum, je nach Szenario (siehe Tabelle). Kaufkosten sind nicht eingetragen.
11. **Erhöht eine Auszahlung das spätere Verlustrisiko?** Ja. P0 hat 16 (A · 3) bzw. 40 (A · 2) Verluste nach Auszahlung, P1 0. Der Preis von P1: die erste Auszahlung kommt ~41 Tage später, und es gibt etwas weniger Auszahlungen.
12. **Verbleibende Probleme?** Überlappende Starts, eine einzige Historie von 11 Monaten mit 142 Trades, 1m-Auflösung (Reihenfolge in der Ausstiegskerze), Beispielgebühren, ungeklärte Lucid-Regeln (offene Verluste, DLL-Reset, Handelstag), multiples Testen über 27 Szenarien und keine verspäteten Einstiege simuliert.
13. **Was fehlt vor einem Forward-Test?** Schriftliche Bestätigung von Lucid zur Behandlung offener Verluste, echte Kommissionen, ein Out-of-Sample-Zeitraum, Paper-Forward mit identischer Signal-Engine und Tagesprotokoll sowie Kaufpreise in der Konfiguration.

## 6. Tabellen

Die Werte stammen aus `artifacts/strategy-research/lucid-trader-runs/ltr-20261207-010658/summary.json`; dieser Ordner wird nicht committet.
KT = Kalendertage ab Start, BT = Börsentage. „≤ 14 KT (beob.)“ = bestanden innerhalb von 14 KT / Starts, deren 14 Tage beobachtbar sind.

### Modus OpenSure

| Strategie | Risikomodell | Größe | Starts | ≤ 14 KT (beob.) | bestanden | verloren | unentsch. | Median KT | max. DD | DLL | MLL | Funded | mit Ausz. | Median 1. Ausz. KT | Ø Trader je Funded | Verlust nach Ausz. |
|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| NY POC V1 | R0 | 1 MNQ | 231 | 0 / 222 | 128 | 0 | 103 | 223,5 | 538 | 0 | 0 | 128 | 0 | – | 0 | 0 |
| NY POC V1 | R0 | 2 MNQ | 231 | 0 / 222 | 167 | 0 | 64 | 119,0 | 1.076 | 0 | 40 | 167 | 140 | 192,5 | 1.099 | 40 |
| NY POC V1 | R0 | 3 MNQ | 231 | 0 / 222 | 204 | 0 | 27 | 77,5 | 1.614 | 0 | 16 | 204 | 162 | 134,5 | 2.107 | 16 |
| NY POC V1 | R0 | 4 MNQ | 231 | 6 / 222 | 151 | 55 | 25 | 64,0 | 2.152 | 157 | 66 | 151 | 109 | 89,0 | 2.231 | 4 |
| NY POC V1 | R0 | 5 MNQ | 231 | 9 / 223 | 119 | 89 | 23 | 45,0 | 2.679 | 178 | 97 | 119 | 90 | 78,0 | 2.455 | 1 |
| V1 + D9 | R0 | 1 MNQ | 231 | 0 / 222 | 129 | 0 | 102 | 223,0 | 453 | 0 | 0 | 129 | 0 | – | 0 | 0 |
| V1 + D9 | R0 | 2 MNQ | 231 | 0 / 222 | 167 | 0 | 64 | 112,0 | 906 | 0 | 10 | 167 | 142 | 183,0 | 1.335 | 10 |
| V1 + D9 | R0 | 3 MNQ | 231 | 0 / 222 | 204 | 0 | 27 | 75,5 | 1.359 | 0 | 1 | 204 | 162 | 121,5 | 2.372 | 1 |
| V1 + D9 | R0 | 4 MNQ | 231 | 6 / 222 | 206 | 0 | 25 | 69,0 | 1.812 | 0 | 9 | 206 | 171 | 108,0 | 3.060 | 9 |
| V1 + D9 | R0 | 5 MNQ | 231 | 9 / 222 | 153 | 53 | 25 | 56,0 | 2.266 | 0 | 77 | 153 | 113 | 80,0 | 2.689 | 6 |
| V1 + ST1 | R0 | 3 MNQ | 231 | 0 / 222 | 201 | 0 | 30 | 76,0 | 1.359 | 0 | 19 | 201 | 156 | 115,5 | 2.157 | 19 |
| V1 + ST1 | R0 | 4 MNQ | 231 | 5 / 222 | 206 | 0 | 25 | 65,5 | 1.812 | 0 | 40 | 206 | 163 | 113,0 | 2.379 | 40 |
| NY POC V1 · C1 | R0 | 3 MNQ | 231 | 0 / 222 | 204 | 0 | 27 | 77,0 | 1.614 | 0 | 16 | 204 | 162 | 134,5 | 2.179 | 16 |
| NY POC V1 · C2 | R0 | 3 MNQ | 231 | 1 / 222 | 204 | 0 | 27 | 68,0 | 1.614 | 0 | 3 | 204 | 162 | 109,0 | 2.412 | 3 |
| NY POC V1 · C3 | R0 | 3 MNQ | 231 | 1 / 222 | 204 | 0 | 27 | 68,0 | 1.614 | 0 | 3 | 204 | 162 | 109,0 | 2.453 | 3 |
| NY POC V1 · C4 | R0 | 3 MNQ | 231 | 0 / 222 | 127 | 46 | 58 | 76,0 | 2.098 | 0 | 60 | 127 | 103 | 102,0 | 2.042 | 14 |
| NY POC V1 · C1 | R0 | 4 MNQ | 231 | 6 / 222 | 179 | 27 | 25 | 69,0 | 2.152 | 168 | 55 | 179 | 120 | 92,5 | 2.211 | 4 |
| NY POC V1 · C2 | R0 | 4 MNQ | 231 | 7 / 222 | 152 | 54 | 25 | 56,0 | 2.152 | 140 | 83 | 152 | 91 | 85,0 | 2.240 | 3 |
| NY POC V1 · C3 | R0 | 4 MNQ | 231 | 7 / 222 | 180 | 26 | 25 | 62,0 | 2.152 | 140 | 83 | 180 | 91 | 84,0 | 1.893 | 3 |
| NY POC V1 · C4 | R0 | 4 MNQ | 231 | 0 / 222 | 121 | 81 | 29 | 58,0 | 2.554 | 106 | 96 | 121 | 68 | 84,5 | 1.773 | 3 |
| NY POC V1 | R1 | Budget 150 | 231 | 0 / 222 | 142 | 0 | 89 | 196,5 | 1.109 | 0 | 0 | 142 | 47 | 275,0 | 190 | 0 |
| NY POC V1 | R1 | Budget 250 | 231 | 0 / 222 | 145 | 0 | 86 | 72,0 | 2.236 | 0 | 0 | 145 | 107 | 128,0 | 1.245 | 0 |
| NY POC V1 | R1 | Budget 400 | 231 | 7 / 222 | 120 | 0 | 111 | 37,0 | 2.768 | 0 | 0 | 120 | 67 | 75,0 | 755 | 0 |
| NY POC V1 | R2 | Budget 250 | 231 | 0 / 222 | 127 | 0 | 104 | 92,0 | 1.897 | 0 | 0 | 127 | 99 | 149,0 | 692 | 0 |
| NY POC V1 | R3 | Budget 250 | 231 | 0 / 222 | 177 | 0 | 54 | 108,0 | 1.453 | 0 | 0 | 177 | 69 | 129,0 | 243 | 0 |
| NY POC V1 | R4 | Budget 250 | 231 | 0 / 222 | 182 | 0 | 49 | 90,5 | 1.998 | 0 | 0 | 182 | 154 | 179,5 | 1.074 | 0 |
| V1 + D9 | R1 | Budget 250 | 231 | 0 / 222 | 189 | 0 | 42 | 85,0 | 1.773 | 0 | 0 | 189 | 157 | 162,0 | 1.145 | 0 |

### Modus Realized

| Strategie | Risikomodell | Größe | Starts | ≤ 14 KT (beob.) | bestanden | verloren | unentsch. | Median KT | max. DD | DLL | MLL | Funded | mit Ausz. | Median 1. Ausz. KT | Ø Trader je Funded | Verlust nach Ausz. |
|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| NY POC V1 | R0 | 1 MNQ | 231 | 0 / 222 | 128 | 0 | 103 | 223,5 | 476 | 0 | 0 | 128 | 0 | – | 0 | 0 |
| NY POC V1 | R0 | 2 MNQ | 231 | 0 / 222 | 167 | 0 | 64 | 119,0 | 953 | 0 | 3 | 167 | 140 | 192,5 | 1.315 | 3 |
| NY POC V1 | R0 | 3 MNQ | 231 | 0 / 222 | 204 | 0 | 27 | 77,5 | 1.429 | 0 | 0 | 204 | 162 | 134,5 | 2.218 | 0 |
| NY POC V1 | R0 | 4 MNQ | 231 | 6 / 222 | 206 | 0 | 25 | 70,5 | 1.906 | 0 | 11 | 206 | 171 | 117,0 | 2.923 | 11 |
| NY POC V1 | R0 | 5 MNQ | 231 | 9 / 223 | 170 | 38 | 23 | 59,5 | 2.382 | 277 | 46 | 170 | 141 | 87,0 | 3.107 | 1 |
| V1 + D9 | R0 | 1 MNQ | 231 | 0 / 222 | 129 | 0 | 102 | 223,0 | 383 | 0 | 0 | 129 | 0 | – | 0 | 0 |
| V1 + D9 | R0 | 2 MNQ | 231 | 0 / 222 | 167 | 0 | 64 | 112,0 | 767 | 0 | 6 | 167 | 142 | 183,0 | 1.359 | 6 |
| V1 + D9 | R0 | 3 MNQ | 231 | 0 / 222 | 204 | 0 | 27 | 75,5 | 1.150 | 0 | 0 | 204 | 162 | 121,5 | 2.379 | 0 |
| V1 + D9 | R0 | 4 MNQ | 231 | 6 / 222 | 206 | 0 | 25 | 69,0 | 1.533 | 0 | 3 | 206 | 171 | 108,0 | 3.219 | 3 |
| V1 + D9 | R0 | 5 MNQ | 231 | 9 / 222 | 206 | 0 | 25 | 65,0 | 1.917 | 0 | 6 | 206 | 184 | 95,5 | 3.689 | 6 |
| V1 + ST1 | R0 | 3 MNQ | 231 | 0 / 222 | 201 | 0 | 30 | 76,0 | 1.150 | 0 | 4 | 201 | 156 | 115,5 | 2.340 | 4 |
| V1 + ST1 | R0 | 4 MNQ | 231 | 5 / 222 | 206 | 0 | 25 | 65,5 | 1.533 | 0 | 6 | 206 | 163 | 113,0 | 2.912 | 6 |
| NY POC V1 · C1 | R0 | 3 MNQ | 231 | 0 / 222 | 204 | 0 | 27 | 77,0 | 1.429 | 0 | 0 | 204 | 162 | 134,5 | 2.291 | 0 |
| NY POC V1 · C2 | R0 | 3 MNQ | 231 | 1 / 222 | 204 | 0 | 27 | 68,0 | 1.429 | 0 | 0 | 204 | 162 | 109,0 | 2.433 | 0 |
| NY POC V1 · C3 | R0 | 3 MNQ | 231 | 1 / 222 | 204 | 0 | 27 | 68,0 | 1.429 | 0 | 0 | 204 | 162 | 109,0 | 2.473 | 0 |
| NY POC V1 · C4 | R0 | 3 MNQ | 231 | 0 / 222 | 127 | 46 | 58 | 76,0 | 2.012 | 0 | 46 | 127 | 103 | 102,0 | 2.199 | 0 |
| NY POC V1 · C1 | R0 | 4 MNQ | 231 | 6 / 222 | 206 | 0 | 25 | 69,5 | 1.906 | 0 | 11 | 206 | 171 | 117,0 | 2.881 | 11 |
| NY POC V1 · C2 | R0 | 4 MNQ | 231 | 7 / 222 | 206 | 0 | 25 | 63,0 | 1.906 | 0 | 9 | 206 | 171 | 100,0 | 3.282 | 9 |
| NY POC V1 · C3 | R0 | 4 MNQ | 231 | 7 / 222 | 206 | 0 | 25 | 63,0 | 1.906 | 0 | 9 | 206 | 171 | 100,0 | 3.458 | 9 |
| NY POC V1 · C4 | R0 | 4 MNQ | 231 | 0 / 222 | 131 | 71 | 29 | 57,0 | 2.554 | 0 | 80 | 131 | 90 | 84,5 | 2.139 | 9 |
| NY POC V1 | R1 | Budget 150 | 231 | 0 / 222 | 142 | 0 | 89 | 196,5 | 1.051 | 0 | 0 | 142 | 47 | 275,0 | 190 | 0 |
| NY POC V1 | R1 | Budget 250 | 231 | 0 / 222 | 145 | 0 | 86 | 72,0 | 2.121 | 0 | 0 | 145 | 107 | 128,0 | 1.245 | 0 |
| NY POC V1 | R1 | Budget 400 | 231 | 7 / 222 | 120 | 0 | 111 | 37,0 | 2.768 | 0 | 0 | 120 | 67 | 75,0 | 755 | 0 |
| NY POC V1 | R2 | Budget 250 | 231 | 0 / 222 | 127 | 0 | 104 | 92,0 | 1.897 | 0 | 0 | 127 | 99 | 149,0 | 692 | 0 |
| NY POC V1 | R3 | Budget 250 | 231 | 0 / 222 | 177 | 0 | 54 | 108,0 | 1.422 | 0 | 0 | 177 | 69 | 129,0 | 243 | 0 |
| NY POC V1 | R4 | Budget 250 | 231 | 0 / 222 | 182 | 0 | 49 | 90,5 | 1.945 | 0 | 0 | 182 | 154 | 179,5 | 1.074 | 0 |
| V1 + D9 | R1 | Budget 250 | 231 | 0 / 222 | 189 | 0 | 42 | 85,0 | 1.658 | 0 | 0 | 189 | 157 | 162,0 | 1.145 | 0 |

### Einzelkonto

| Szenario | Modus | Neukauf | Konten | verloren | Auszahlungen brutto | Trader-Anteil | 1. Auszahlung | Tage bis 1. Ausz. | Tage ohne Konto | Verlauf |
|---|---|---|--:|--:|--:|--:|---|--:|--:|---|
| NY POC V1 · R0 · 1 MNQ fest | OpenSure | nein | 1 | 0 | 0,00 | 0,00 | – | – | 0 | #1 2026-01-02→2026-11-24: Datenende im Funded-Konto (0 Ausz.) |
| NY POC V1 · R0 · 1 MNQ fest | OpenSure | ja | 1 | 0 | 0,00 | 0,00 | – | – | 0 | #1 2026-01-02→2026-11-24: Datenende im Funded-Konto (0 Ausz.) |
| NY POC V1 · R0 · 1 MNQ fest | Realized | nein | 1 | 0 | 0,00 | 0,00 | – | – | 0 | #1 2026-01-02→2026-11-24: Datenende im Funded-Konto (0 Ausz.) |
| NY POC V1 · R0 · 1 MNQ fest | Realized | ja | 1 | 0 | 0,00 | 0,00 | – | – | 0 | #1 2026-01-02→2026-11-24: Datenende im Funded-Konto (0 Ausz.) |
| NY POC V1 · R0 · 3 MNQ fest | OpenSure | nein | 1 | 0 | 5.219,25 | 4.697,32 | 2026-07-22 | 202 | 0 | #1 2026-01-02→2026-11-24: Datenende im Funded-Konto (4 Ausz.) |
| NY POC V1 · R0 · 3 MNQ fest | OpenSure | ja | 1 | 0 | 5.219,25 | 4.697,32 | 2026-07-22 | 202 | 0 | #1 2026-01-02→2026-11-24: Datenende im Funded-Konto (4 Ausz.) |
| NY POC V1 · R0 · 3 MNQ fest | Realized | nein | 1 | 0 | 5.219,25 | 4.697,32 | 2026-07-22 | 202 | 0 | #1 2026-01-02→2026-11-24: Datenende im Funded-Konto (4 Ausz.) |
| NY POC V1 · R0 · 3 MNQ fest | Realized | ja | 1 | 0 | 5.219,25 | 4.697,32 | 2026-07-22 | 202 | 0 | #1 2026-01-02→2026-11-24: Datenende im Funded-Konto (4 Ausz.) |
| V1 + D9 (−2R) · R0 · 4 MNQ fest | OpenSure | nein | 1 | 1 | 741,08 | 666,97 | 2026-06-25 | 175 | 106 | #1 2026-01-02→2026-06-29: Funded verloren (1 Ausz.) |
| V1 + D9 (−2R) · R0 · 4 MNQ fest | OpenSure | ja | 2 | 1 | 6.663,50 | 5.997,15 | 2026-06-25 | 175 | 0 | #1 2026-01-02→2026-06-29: Funded verloren (1 Ausz.); #2 2026-06-30→2026-11-24: Datenende im Funded-Konto (4 Ausz.) |
| V1 + D9 (−2R) · R0 · 4 MNQ fest | Realized | nein | 1 | 0 | 6.840,06 | 6.156,04 | 2026-06-25 | 175 | 0 | #1 2026-01-02→2026-10-16: 5 Auszahlungen → Live (nicht simuliert) (5 Ausz.) |
| V1 + D9 (−2R) · R0 · 4 MNQ fest | Realized | ja | 1 | 0 | 6.840,06 | 6.156,04 | 2026-06-25 | 175 | 0 | #1 2026-01-02→2026-10-16: 5 Auszahlungen → Live (nicht simuliert) (5 Ausz.) |
| NY POC V1 · R1 · 250 USD Risiko je Trade | OpenSure | nein | 1 | 0 | 0,00 | 0,00 | – | – | 0 | #1 2026-01-02→2026-11-24: Datenende im Funded-Konto (0 Ausz.) |
| NY POC V1 · R1 · 250 USD Risiko je Trade | OpenSure | ja | 1 | 0 | 0,00 | 0,00 | – | – | 0 | #1 2026-01-02→2026-11-24: Datenende im Funded-Konto (0 Ausz.) |
| NY POC V1 · R1 · 250 USD Risiko je Trade | Realized | nein | 1 | 0 | 0,00 | 0,00 | – | – | 0 | #1 2026-01-02→2026-11-24: Datenende im Funded-Konto (0 Ausz.) |
| NY POC V1 · R1 · 250 USD Risiko je Trade | Realized | ja | 1 | 0 | 0,00 | 0,00 | – | – | 0 | #1 2026-01-02→2026-11-24: Datenende im Funded-Konto (0 Ausz.) |

### Auszahlungspolitik

| Szenario | Politik | Funded | mit Ausz. | Auszahlungen | Ø je Ausz. | 1. Ausz. ab Start (Median KT) | ab Funded (Median BT) | Verlust nach Ausz. | min. Puffer | Ø Trader je Funded |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| A-R0-2 | P0 | 167 | 140 | 228 | 894,76 | 192,5 | 39,0 | 40 | 406,98 | 1.099,43 |
| A-R0-2 | P1 | 167 | 129 | 135 | 1.196,84 | 209,0 | 50,0 | 0 | 1.004,46 | 870,76 |
| A-R0-2 | P2 | 167 | 140 | 202 | 1.021,02 | 193,5 | 45,0 | 0 | 750,00 | 1.111,50 |
| A-R0-2 | P3 | 167 | 140 | 228 | 894,76 | 192,5 | 39,0 | 40 | 406,98 | 1.099,43 |
| A-R0-3 | P0 | 204 | 162 | 402 | 1.187,86 | 134,5 | 15,0 | 16 | 427,46 | 2.106,71 |
| A-R0-3 | P1 | 204 | 162 | 360 | 1.517,51 | 175,5 | 45,0 | 0 | 1.007,75 | 2.410,17 |
| A-R0-3 | P2 | 204 | 162 | 402 | 1.257,70 | 134,5 | 17,0 | 16 | 750,00 | 2.230,58 |
| A-R0-3 | P3 | 204 | 162 | 402 | 1.187,86 | 134,5 | 15,0 | 16 | 427,46 | 2.106,71 |
| B-R0-4 | P0 | 206 | 171 | 506 | 1.384,01 | 108,0 | 14,0 | 9 | 497,56 | 3.059,61 |
| B-R0-4 | P1 | 206 | 171 | 478 | 1.557,75 | 119,0 | 21,0 | 6 | 1.020,60 | 3.253,12 |
| B-R0-4 | P2 | 206 | 171 | 506 | 1.382,55 | 108,0 | 14,0 | 9 | 750,00 | 3.056,37 |
| B-R0-4 | P3 | 206 | 171 | 506 | 1.384,01 | 108,0 | 14,0 | 9 | 497,56 | 3.059,61 |
| A-R1-250 | P0 | 145 | 107 | 187 | 1.072,74 | 128,0 | 39,0 | 0 | 457,57 | 1.245,12 |
| A-R1-250 | P1 | 145 | 106 | 113 | 1.257,50 | 143,5 | 44,0 | 0 | 1.024,07 | 881,98 |
| A-R1-250 | P2 | 145 | 107 | 185 | 1.087,98 | 128,0 | 40,0 | 0 | 750,00 | 1.249,30 |
| A-R1-250 | P3 | 145 | 107 | 187 | 1.072,74 | 128,0 | 39,0 | 0 | 457,57 | 1.245,12 |

### Stress

| Szenario | Art | Stress | Netto 1 MNQ | bestanden | ≤ 14 KT | verloren | Median KT | mit Ausz. | Ø Trader je Funded |
|---|---|---|--:|--:|--:|--:|--:|--:|--:|
| A-R0-3 | Neusimulation | Slippage 1 Tick je Seite (Fills neu simuliert) | 3.880,74 | 204 | 0 | 0 | 77,5 | 162 | 2.107 |
| A-R0-3 | Neusimulation | Slippage 2 Tick je Seite (Fills neu simuliert) | 3.734,74 | 204 | 0 | 0 | 80,5 | 149 | 1.749 |
| A-R0-3 | Neusimulation | Slippage 3 Tick je Seite (Fills neu simuliert) | 3.704,74 | 204 | 0 | 0 | 80,5 | 149 | 1.431 |
| A-R0-3 | Neusimulation | Slippage 4 Tick je Seite (Fills neu simuliert) | 3.674,74 | 204 | 0 | 0 | 80,5 | 149 | 1.425 |
| A-R0-3 | Kosten | +1 Tick je Seite nur als Kosten (identische Trades) | 3.738,74 | 202 | 0 | 0 | 78,0 | 155 | 1.792 |
| A-R0-3 | Kosten | +2 Tick je Seite nur als Kosten (identische Trades) | 3.596,74 | 202 | 0 | 0 | 80,5 | 150 | 1.685 |
| A-R0-3 | Kosten | +3 Tick je Seite nur als Kosten (identische Trades) | 3.454,74 | 184 | 0 | 0 | 84,5 | 149 | 1.796 |
| A-R0-3 | Kosten | Gebühren × 1,5 | 3.825,36 | 204 | 0 | 0 | 77,5 | 156 | 1.809 |
| A-R0-3 | Kosten | Gebühren × 2 | 3.769,98 | 204 | 0 | 0 | 77,5 | 156 | 1.825 |
| A-R0-3 | Ausführung | Stops 2 Ticks schlechter gefüllt | 3.807,74 | 204 | 0 | 0 | 77,5 | 156 | 1.800 |
| A-R0-3 | Ausführung | 10 % der Einstiege verpasst (fest, Hash der Trade-ID) | 4.303,44 | 204 | 0 | 0 | 67,5 | 159 | 2.567 |
| A-R0-3 | Ausführung | 20 % der Einstiege verpasst (fest, Hash der Trade-ID) | 3.361,86 | 204 | 0 | 0 | 84,5 | 159 | 1.794 |
| B-R0-4 | Neusimulation | Slippage 1 Tick je Seite (Fills neu simuliert) | 4.040,42 | 206 | 6 | 0 | 69,0 | 171 | 3.060 |
| B-R0-4 | Neusimulation | Slippage 2 Tick je Seite (Fills neu simuliert) | 3.898,42 | 206 | 6 | 0 | 71,0 | 170 | 2.495 |
| B-R0-4 | Neusimulation | Slippage 3 Tick je Seite (Fills neu simuliert) | 3.872,42 | 206 | 6 | 0 | 71,5 | 170 | 2.448 |
| B-R0-4 | Neusimulation | Slippage 4 Tick je Seite (Fills neu simuliert) | 3.846,42 | 206 | 6 | 0 | 72,0 | 170 | 2.388 |
| B-R0-4 | Kosten | +1 Tick je Seite nur als Kosten (identische Trades) | 3.904,42 | 206 | 5 | 0 | 70,0 | 170 | 2.910 |
| B-R0-4 | Kosten | +2 Tick je Seite nur als Kosten (identische Trades) | 3.768,42 | 206 | 5 | 0 | 70,5 | 168 | 2.800 |
| B-R0-4 | Kosten | +3 Tick je Seite nur als Kosten (identische Trades) | 3.632,42 | 206 | 3 | 0 | 71,5 | 167 | 2.186 |
| B-R0-4 | Kosten | Gebühren × 1,5 | 3.987,38 | 206 | 5 | 0 | 70,0 | 170 | 2.990 |
| B-R0-4 | Kosten | Gebühren × 2 | 3.934,34 | 206 | 5 | 0 | 70,0 | 170 | 2.921 |
| B-R0-4 | Ausführung | Stops 2 Ticks schlechter gefüllt | 3.971,42 | 206 | 5 | 0 | 70,0 | 170 | 2.969 |
| B-R0-4 | Ausführung | 10 % der Einstiege verpasst (fest, Hash der Trade-ID) | 4.463,12 | 206 | 6 | 0 | 62,0 | 162 | 3.245 |
| B-R0-4 | Ausführung | 20 % der Einstiege verpasst (fest, Hash der Trade-ID) | 3.521,54 | 204 | 1 | 0 | 82,0 | 162 | 2.579 |
| A-R1-250 | Neusimulation | Slippage 1 Tick je Seite (Fills neu simuliert) | 3.880,74 | 145 | 0 | 0 | 72,0 | 107 | 1.245 |
| A-R1-250 | Neusimulation | Slippage 2 Tick je Seite (Fills neu simuliert) | 3.734,74 | 138 | 0 | 0 | 84,5 | 98 | 709 |
| A-R1-250 | Neusimulation | Slippage 3 Tick je Seite (Fills neu simuliert) | 3.704,74 | 134 | 0 | 0 | 85,5 | 97 | 662 |
| A-R1-250 | Neusimulation | Slippage 4 Tick je Seite (Fills neu simuliert) | 3.674,74 | 132 | 0 | 0 | 90,5 | 101 | 561 |
| A-R1-250 | Kosten | +1 Tick je Seite nur als Kosten (identische Trades) | 3.738,74 | 140 | 0 | 0 | 77,5 | 105 | 1.156 |
| A-R1-250 | Kosten | +2 Tick je Seite nur als Kosten (identische Trades) | 3.596,74 | 176 | 0 | 0 | 93,0 | 148 | 799 |
| A-R1-250 | Kosten | +3 Tick je Seite nur als Kosten (identische Trades) | 3.454,74 | 132 | 0 | 0 | 85,0 | 84 | 621 |
| A-R1-250 | Kosten | Gebühren × 1,5 | 3.825,36 | 145 | 0 | 0 | 75,0 | 107 | 1.181 |
| A-R1-250 | Kosten | Gebühren × 2 | 3.769,98 | 141 | 0 | 0 | 78,0 | 107 | 1.176 |
| A-R1-250 | Ausführung | Stops 2 Ticks schlechter gefüllt | 3.807,74 | 145 | 0 | 0 | 76,0 | 107 | 1.156 |
| A-R1-250 | Ausführung | 10 % der Einstiege verpasst (fest, Hash der Trade-ID) | 4.303,44 | 206 | 0 | 0 | 73,5 | 159 | 1.322 |
| A-R1-250 | Ausführung | 20 % der Einstiege verpasst (fest, Hash der Trade-ID) | 3.361,86 | 187 | 0 | 0 | 92,0 | 159 | 1.576 |

### Monte Carlo

| Szenario | Methode | bestanden | ≤ 10 BT | MLL Eval | MLL Funded | Verlust nach Ausz. | mit Ausz. | DD Median | DD P95 | DD P99 | 1. Ausz. Median BT | Ø Trader |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| A-R0-3 | Tages-Bootstrap | 88,6 % | 0,2 % | 10,8 % | 42,5 % | 36,8 % | 82,0 % | 1.119 | 2.213 | 2.749 | 94 | 3.480 |
| A-R0-3 | Block-Bootstrap | 92,2 % | 0,0 % | 7,3 % | 40,8 % | 36,4 % | 86,7 % | 1.123 | 2.107 | 2.518 | 96 | 3.459 |
| A-R0-3 | Kostenstress | 86,7 % | 0,1 % | 12,7 % | 43,3 % | 36,3 % | 78,7 % | 1.168 | 2.244 | 2.801 | 98 | 3.274 |
| A-R0-3 | Verpasste Trades | 87,8 % | 0,2 % | 11,1 % | 40,8 % | 35,1 % | 80,3 % | 1.110 | 2.197 | 2.656 | 106 | 3.051 |
| A-R0-3 | Zufällige Slippage | 87,1 % | 0,2 % | 12,4 % | 42,8 % | 36,8 % | 80,0 % | 1.153 | 2.241 | 2.749 | 96 | 3.422 |
| B-R0-4 | Tages-Bootstrap | 85,7 % | 0,9 % | 14,1 % | 40,2 % | 31,8 % | 76,9 % | 1.194 | 2.375 | 3.107 | 74 | 4.319 |
| B-R0-4 | Block-Bootstrap | 88,4 % | 2,6 % | 11,3 % | 37,6 % | 30,2 % | 80,6 % | 1.256 | 2.323 | 2.927 | 75 | 4.437 |
| B-R0-4 | Kostenstress | 83,8 % | 1,0 % | 15,9 % | 42,8 % | 34,0 % | 74,8 % | 1.266 | 2.429 | 3.155 | 76 | 4.061 |
| B-R0-4 | Verpasste Trades | 85,2 % | 0,7 % | 14,4 % | 40,0 % | 31,5 % | 76,1 % | 1.188 | 2.387 | 3.002 | 86 | 4.031 |
| B-R0-4 | Zufällige Slippage | 84,7 % | 0,9 % | 15,1 % | 41,8 % | 32,9 % | 75,5 % | 1.229 | 2.415 | 3.071 | 76 | 4.160 |
| A-R1-250 | Tages-Bootstrap | 85,2 % | 0,2 % | 0,0 % | 0,0 % | 0,0 % | 77,7 % | 1.101 | 1.898 | 2.289 | 90 | 2.468 |
| A-R1-250 | Block-Bootstrap | 82,2 % | 0,0 % | 0,0 % | 0,0 % | 0,0 % | 74,0 % | 1.109 | 1.923 | 2.401 | 86 | 2.461 |
| A-R1-250 | Kostenstress | 80,4 % | 0,2 % | 0,0 % | 0,0 % | 0,0 % | 71,4 % | 1.217 | 1.928 | 2.419 | 93 | 2.105 |
| A-R1-250 | Verpasste Trades | 84,9 % | 0,1 % | 0,0 % | 0,0 % | 0,0 % | 76,6 % | 1.123 | 1.898 | 2.333 | 105 | 2.233 |
| A-R1-250 | Zufällige Slippage | 83,2 % | 0,2 % | 0,0 % | 0,0 % | 0,0 % | 74,4 % | 1.146 | 1.899 | 2.381 | 91 | 2.293 |
