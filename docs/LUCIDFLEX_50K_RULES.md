# LucidFlex 50K – Regeln, Quellen, Lücken und Modellannahmen

Stand: 2026-12-07. Profil: [`config/propfirms/lucidflex-50k.json`](../config/propfirms/lucidflex-50k.json).
Simulator: `src/TradingBot.Backtesting/PropFirm/LucidFlexSimulator.cs`. Tests: `tests/TradingBot.Tests/Research/LucidFlexTests.cs`.
Ergebnisse: [LUCIDFLEX_50K_RESULTS.md](LUCIDFLEX_50K_RESULTS.md).

**Nur Simulation.** Keine Orders, keine Verbindung zu einem Lucid-Konto, keine Broker-API, keine zusätzlichen Kosten.

## Quellen (offizielle Lucid-Hilfeartikel, gelesen am 2026-12-07)

| Thema | Artikel |
|---|---|
| Sammlung | https://support.lucidtrading.com/en/collections/16914631-lucidflex (8 Artikel, keine Untersammlungen) |
| Evaluation | https://support.lucidtrading.com/en/articles/12945790-lucidflex-evaluation-account |
| Funded | https://support.lucidtrading.com/en/articles/12945795-lucidflex-funded-account |
| Auszahlungen | https://support.lucidtrading.com/en/articles/12945796-lucidflex-payouts |
| Consistency | https://support.lucidtrading.com/en/articles/12945805-lucidflex-consistency-percentage |
| Scaling Plan | https://support.lucidtrading.com/en/articles/12945808-lucidflex-scaling-plan |
| Drawdown | https://support.lucidtrading.com/en/articles/12945815-lucidflex-drawdown |
| Customization | https://support.lucidtrading.com/en/articles/16226050-lucidflex-customization |
| Live (Legacy) | https://support.lucidtrading.com/en/articles/13424914-lucidflex-live-legacy |
| Handelszeiten | https://support.lucidtrading.com/en/articles/11404729-allowed-trading-times |

Die Seiten wurden über einen zusammenfassenden Abruf gelesen. Zitate sind nahezu wörtlich, können aber gekürzt sein. Vor einer echten Entscheidung die Live-Seiten erneut lesen.

## Belegte Regeln → Umsetzung

| Regel | Beleg (sinngemäß/Zitat) | Umsetzung im Simulator |
|---|---|---|
| Profit Target 50K | Tabelle „$50,000 \| $3,000“ (Evaluation) | Ziel 53.000 |
| Max Loss Limit 2.000, EOD | „At the end of each trading session, the system calculates the account's highest closing balance.“ (Drawdown) | MLL = höchster **Tagesschluss** − 2.000; Intraday-Hochs zählen nicht |
| Lock | Initial Trail Balance 52.100, Locked MLL Balance 50.100; „Once your account exceeds the Initial Trail Balance, the MLL locks“ | Tagesschluss ≥ 52.100 → MLL fest 50.100 |
| MLL-Verletzung | „If your account balance reached the MLL, your account will be breached.“ | Hard Breach → Konto verloren |
| DLL ein/aus, Soft Breach | „Daily Loss Limit: On or Off“; „soft breach … locked out until the next trading session“ (Customization) | DLL-Treffer sperrt den Rest des Tages, Konto lebt weiter |
| Consistency 40 % (nur Evaluation) | „Largest Single Day Profit / Account Profit = Consistency Percentage“; Verstoß = weiterhandeln, bis der größte Tag wieder innerhalb liegt | Bestehen erst, wenn Gewinn ≥ max(3.000; bester Tag / 0,40) |
| Mindesttage | „Pass in as few as 3 days with 40% consistency“ | ≥ 3 Handelstage |
| Größe Evaluation | „4 mini or 40 micros“; kein Scaling in der Evaluation | Kappung 40 Micros (bei 1–5 MNQ nie bindend) |
| Aktivierung | „No activation fees to upgrade to funded account“ | keine Kosten modelliert |
| Profit-Split | „90% to the trader and 10% to Lucid Trading.“ | Trader-Anteil 90 % |
| Qualifizierende Tage | 5 Tage mit mindestens 150 USD (50K) je Zyklus | Tag mit Trade und Tages-PnL ≥ 150 |
| Netto je Zyklus | „positive net profit (even just $1) during each payout cycle“ | Zyklus-Netto > 0 |
| Mindest-/Höchstbetrag | Minimum 500; „50% of Profit up to $2,000“ (Tabelle) | Auszahlung = min(2.000; 50 % des Gewinns), nur wenn ≥ 500 |
| Reset nach Auszahlung | „The minimum profit on trading days reset and must be earned again after every approved payout.“ | qualifizierende Tage und Zyklus-Netto → 0 |
| MLL nach Auszahlung | „Once you request a payout from LucidFlex, your MLL automatically adjusts to the Locked MLL Balance.“ | MLL fest 50.100 ab der ersten Auszahlung |
| Auszahlung senkt Kontostand | Scaling-FAQ: Auszahlungen reduzieren den simulierten Kontostand, die Scaling-Stufe kann fallen | Kontostand − Auszahlung |
| Keine Consistency im Funded | „There is no Consistency Percentage on LucidFlex funded accounts“ | keine |
| Funded-Scaling 50K | 0–999: 20 Micros · 1.000–1.999: 30 · 2.000+: 40; Aktualisierung am Sessionende | Stufe nach Gewinn zu Tagesbeginn |
| Max. Auszahlungen | „up to 5 payouts … after which they will be moved live“ | nach der 5. Auszahlung Ende: „Live (nicht simuliert)“ |
| Flat-Zeit | „All positions must be closed by 4:45 PM EST“; Halten danach führt nicht zum Scheitern | NY POC V1 handelt nur in der NY-Session und ist lange vorher flat |

## Nicht dokumentiert oder widersprüchlich – nicht erfunden, sondern offen gelegt

| Punkt | Lage | Behandlung |
|---|---|---|
| DLL-Betrag 50K | in den Artikeln nicht genannt | **1.200 = deine aktivierte Konfiguration** (nicht aus der Doku) |
| Offene Verluste gegen DLL/MLL | nicht dokumentiert („closing balance“ nur für das Trailing) | **zwei Modi**: „offen“ (größter offener Verlust MAE je Trade, konservativ) und „realisiert“ (nur geschlossene Trades). Die Spanne ist die Unsicherheit |
| Korrektur 2026-12-07 | Die alte MAE enthielt das Extrem der Ausstiegskerze auch jenseits des Stops (69/142 Trades) | Intelligent Trader rechnet „offen (sicher)“ / „offen (höchstens)“ getrennt; die Altlauf-Verluste waren trotzdem alle sicher ([LUCIDFLEX_INTELLIGENT_TRADER.md](LUCIDFLEX_INTELLIGENT_TRADER.md)) |
| Automatisierung / Microscalping / HFT | erlaubt (Bots, Copier) · Microscalping: > 50 % des Gewinns aus Trades ≤ 5 s · HFT verboten (ohne Schwelle) | V1 nicht betroffen (Haltedauer ≥ 1 min im Kerzenraster, ≈ 0,6 Trades/Tag) |
| DLL-Reset-Zeit / Zeitzone | nicht dokumentiert | DLL je simuliertem Handelstag |
| Handelstag-Definition | nicht dokumentiert | Tag mit ≥ 1 Trade zählt als Handelstag; Tage ohne Signal zählen nicht für die 3 Mindesttage |
| DLL im Funded | Ein/Aus wie in der Evaluation, Betrag nicht genannt | in Funded ebenfalls 1.200 angewendet |
| 50 % „des Gewinns“ vs. „des Kontostands“ | Tabelle „Profit“, Fließtext „account balance“ | **Gewinn** (der Kontostand wäre 25.000+ und widerspräche der 2.000-Kappung) |
| 5 vs. 6 Auszahlungen | aktueller Text 5; Legacy-Artikel (Konten bis 27.02.2026) „sixth and final“ | 5 (aktueller Text) |
| Sessionende | 4:45 PM EST (Handelszeiten) vs. „6:00 PM to 3:45 PM ET“ (Customization); EST vs. ET | ohne Einfluss: V1 ist vor 15:45 ET flat |
| Start-MLL der Evaluation | nicht ausdrücklich als Zahl | 48.000 (50.000 − 2.000, deine Vorgabe) |
| Preise / Gebühren der Evaluation | nur Preisseite | keine Kosten modelliert; Handelsgebühren aus `config/fees` (Beispielwert 0,39 USD/Seite) |
| News-Regeln | in den gelesenen Seiten nicht dokumentiert | nicht modelliert |
| Live-Regeln nach Funded | nur Legacy-Bedingungen dokumentiert | **keine Fortsetzung**: Simulation endet bei 5 Auszahlungen |

## Modellannahmen

- **Handelsliste:** NY POC V1 aus dem V2-Standardlauf (gleiche Signale/Fills, Kontrolle A · 1 Tick = 142 Trades / 3.880,74 USD = Benchmark). Variante B = V1 mit Tageslimit −2R (Regel D9 aus dem Tagesmanagement).
- **Größe n MNQ:** Netto und MAE der 1-MNQ-Liste × n (Gebühren und Slippage skalieren mit). D9 wirkt in R und ist größenunabhängig. Keine automatische Größenänderung nach Verlusten; Funded-Scaling kappt nur (bei ≤ 5 MNQ nie bindend, da ≥ 20 Micros).
- **Slippage 1/2/3 Tick je Seite** als getrennte Handelslisten.
- **Startdaten:** jeder der 231 Handelstage startet ein neues 50K-Konto; Evaluation chronologisch bis bestanden, verloren oder Datenende; nach dem Bestehen ein neues Funded-Konto ab dem nächsten Handelstag bis verloren, 5 Auszahlungen oder Datenende. Unvollständige Läufe werden getrennt gezählt.
- **Bestehen** wird am Tagesende geprüft (EOD-Kontostand, Mindesttage, Consistency).
- **Liquidation** im Modus „offen“ an der verletzten Grenze (Kontostand = Grenze); im Modus „realisiert“ schließt der Trade vollständig, liegt danach der Kontostand ≤ MLL, ist das Konto verloren.
- **Unsicherheit:** Eine Verletzung gilt als **unsicher**, wenn nur der offene Verlust (MAE) sie auslöst oder Stop und Ziel in derselben Kerze lagen. In diesem Lauf gab es 0 Trades mit Stop und Ziel in einer Kerze. Alle unsicheren Fälle stammen daher aus dem offenen Verlust.
- **Auszahlung** am Tagesende des Tages, an dem alle Bedingungen erfüllt sind (sofortiger Antrag angenommen). Die MLL ist danach fest bei 50.100.
- **DLL-Tag:** verbleibende Trades des Tages entfallen.

## Grenzen

- Die **231 Startdaten überlappen** und teilen dieselben Trades. Sie sind **nicht unabhängig**. Ein einzelner schlechter Tag beendet viele Konten gleichzeitig, zum Beispiel am 13.05.2026 bei A · 4 MNQ. Bestehensquoten sind **keine Erfolgswahrscheinlichkeit** für eine künftige Challenge.
- Eine Historie (2026-01-02 – 2026-11-24, 142 Trades): sehr kleine Stichprobe.
- Keine Optimierung auf schnelles Bestehen; Größen 1–5 MNQ sind feste Forschungsszenarien.
