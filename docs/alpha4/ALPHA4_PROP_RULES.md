# ALPHA4 – Lucid Trading: Regelbasis LucidFlex 50K / LucidPro 50K (Abruf 15.12.2026)

Maschinenlesbar: [`research/alpha4/prop/lucid_rules.json`](../../research/alpha4/prop/lucid_rules.json) (jede Regel mit
value, unit, formula, source_url, retrieved, status, alternatives[], Testfall, Unsicherheit).
Vorgänger: [`docs/alpha/ALPHA3_LUCID_RULES.md`](../alpha/ALPHA3_LUCID_RULES.md) (13.12.2026). **Ergebnis des unabhängigen
Neuabrufs: keine inhaltliche Regeländerung seit 13.12.**, nur die Seite „New Live Structure“ zeigt jetzt „Updated today“.

**Methode und Grenzen.** Nur offizielle Intercom-Hilfeartikel auf `support.lucidtrading.com` als Beleg. Gelesen mit einem
zusammenfassenden Abrufwerkzeug: Zitate sind kurz und nahezu wörtlich, nicht vollständig. „Seitendatum“ ist das Datum neben dem
Autor; ob es die Erstellung oder die letzte Änderung meint, steht nicht auf der Seite. Kein Login, kein Kontakt mit Lucid, keine
Formulare. Status: **offiziell** = belegt · **Konflikt** = zwei offizielle Aussagen widersprechen sich · **nicht belegt** = nicht
veröffentlicht · **inoffiziell** = nur Drittseite (nie als Regel).

## 1. Quellen (Abruf 15.12.2026)

| ID | Titel | URL | Seitendatum | erreichbar |
|---|---|---|---|---|
| – | lucidtrading.com / www.lucidtrading.com (Preise) | https://lucidtrading.com/ | – | **nein (HTTP 403)**, nicht umgangen |
| – | Help Center Startseite | https://support.lucidtrading.com/en/ | – | ja |
| F-EVAL | LucidFlex Evaluation Account | https://support.lucidtrading.com/en/articles/12945790-lucidflex-evaluation-account | 19.10.2026 | ja |
| F-FUND | LucidFlex Funded Account | https://support.lucidtrading.com/en/articles/12945795-lucidflex-funded-account | 13.10.2026 | ja |
| F-PAY | LucidFlex Payouts | https://support.lucidtrading.com/en/articles/12945796-lucidflex-payouts | 28.07.2026 | ja |
| F-CONS | LucidFlex Consistency Percentage | https://support.lucidtrading.com/en/articles/12945805-lucidflex-consistency-percentage | 19.10.2026 | ja |
| F-SCAL | LucidFlex Scaling Plan | https://support.lucidtrading.com/en/articles/12945808-lucidflex-scaling-plan | 06.05.2026 | ja |
| F-DD | LucidFlex Drawdown | https://support.lucidtrading.com/en/articles/12945815-lucidflex-drawdown | 26.08.2026 | ja |
| F-CUST | LucidFlex Customization | https://support.lucidtrading.com/en/articles/16226050-lucidflex-customization | 20.10.2026 | ja |
| F-LEG | LucidFlex Live (Legacy) | https://support.lucidtrading.com/en/articles/13424914-lucidflex-live-legacy | 26.08.2026 | ja |
| P-EVAL | LucidPro Evaluation Account | https://support.lucidtrading.com/en/articles/12890029-lucidpro-evaluation-account | 26.08.2026 | ja |
| P-FUND | LucidPro Funded Account | https://support.lucidtrading.com/en/articles/12890069-lucidpro-funded-account | 26.08.2026 | ja |
| P-PAY | LucidPro Payouts | https://support.lucidtrading.com/en/articles/12890092-lucidpro-payouts | 21.10.2026 | ja |
| P-CONS | LucidPro Consistency Percentage | https://support.lucidtrading.com/en/articles/12890109-lucidpro-consistency-percentage | 26.08.2026 | ja |
| P-DLL | LucidPro Daily Loss Limit | https://support.lucidtrading.com/en/articles/12890122-lucidpro-daily-loss-limit | 26.07.2026 | ja |
| P-DD | LucidPro Drawdown | https://support.lucidtrading.com/en/articles/12890136-lucidpro-drawdown | 26.08.2026 | ja |
| P-CUST | LucidPro Customization | https://support.lucidtrading.com/en/articles/16226068-lucidpro-customization | „über einen Monat“ | ja |
| P-LEG | LucidPro Live (Legacy) | https://support.lucidtrading.com/en/articles/13432107-lucidpro-live-legacy | 26.08.2026 | ja |
| LIVE-NEW | New Live Structure | https://support.lucidtrading.com/en/articles/16558826-new-live-structure | **„Updated today“** | ja |
| LIVE-SCAL | Live Scaling Plan | https://support.lucidtrading.com/en/articles/15245873-live-scaling-plan | 04.10.2026 | ja |
| R-OTHER | Other Trading Activities | https://support.lucidtrading.com/en/articles/11404728-other-trading-activities | „über einen Monat“ | ja |
| R-TIMES | Allowed Trading Times | https://support.lucidtrading.com/en/articles/11404729-allowed-trading-times | 26.08.2026 | ja |
| R-HEDGE | Prohibited: Hedging | https://support.lucidtrading.com/en/articles/11404734-prohibited-hedging | „über einen Monat“ | ja |
| R-MICRO | Prohibited: Microscalping | https://support.lucidtrading.com/en/articles/11404742-prohibited-microscalping | 26.08.2026 | ja |
| R-HFT | Prohibited: High Frequency Trading | https://support.lucidtrading.com/en/articles/11404736-prohibited-high-frequency-trading | 26.08.2026 | ja |
| R-INACT | Inactivity Policy | https://support.lucidtrading.com/en/articles/11404632-inactivity-policy | 26.08.2026 | ja |
| R-INTEG | Trade with Integrity | https://support.lucidtrading.com/en/articles/11404732-trade-with-integrity | 26.08.2026 | ja |
| FEE | Simulated Account Fees | https://support.lucidtrading.com/en/articles/11404620-simulated-account-fees | 26.08.2026 | ja |
| PAYM | Payout Methods | https://support.lucidtrading.com/en/articles/12890325-payout-methods | „über einen Monat“ | ja |
| MAXACC | Maximum Number of Accounts | https://support.lucidtrading.com/en/articles/11404617-maximum-number-of-accounts | 26.08.2026 | ja |
| COMM | Approved Products and Commissions | https://support.lucidtrading.com/en/articles/11508978-approved-products-and-commissions | 26.08.2026 | ja |
| D-FUND / D-PAY | LucidDirect Funded Account / Payout Objectives | …/12890148-luciddirect-funded-account, …/12890164-luciddirect-payout-objectives | 26.08.2026 | ja |
| Y-EVAL / Y-FUND / Y-PAY | LucidDaily Evaluation / Funded / Payouts | …/15996664, …/15997244, …/15997266 | 31.07.2026 / „über einen Monat“ | ja |
| U-SOPF | **inoffiziell**: saveonpropfirms.com Lucid accounts | https://saveonpropfirms.com/prop-firms/lucid-trading/accounts | „Dec 2026“ | ja |

Nicht abgerufen: LucidMaxx, LucidBlack (Legacy), Legacy Live Structure, Restricted Countries, LucidDirect/Daily-Detailartikel
(Drawdown, DLL) – für Flex/Pro-50K nicht nötig.

## 2. LucidFlex 50K

### 2.1 Evaluation

| Regel | Wert | Formel / Umsetzung | Status | Quelle |
|---|---|---|---|---|
| Startstand / Ziel | 50.000 / **3.000** | `pass_target = balance − 50000 ≥ 3000` | offiziell | F-EVAL |
| Bestehenszeitpunkt | **real-time**, Upgrade 5–30 min nach Ziel | Bestehen beim ersten Moment mit Ziel ∧ Consistency; spätere Trades des Tages zählen nicht | offiziell (Repo-Altsimulator: EOD) | F-EVAL |
| Max Loss Limit | **2.000, EOD-Trailing** | `MLL = locked ? 50100 : min(maxEOD − 2000, 50100)`; Breach wenn `balance ≤ MLL` | offiziell; Start 48.000 abgeleitet | F-DD |
| Nachziehen | nur am Sessionende (höchster Tagesschluss) | `maxEOD = max(maxEOD, close)` | offiziell | F-DD |
| Lock | Schluss **> 52.100** → MLL fix 50.100 | „exceeds“; `≥` (Repo) wirkt identisch, da `min(52100−2000, 50100) = 50100` | offiziell | F-DD |
| Realisiert vs. offen | – | Varianten `open` / `realized` | **nicht belegt** | – |
| Daily Loss Limit | On/Off beim Kauf, Soft Breach (Sperre bis nächste Session), gilt Eval+Funded | `level = Tagesstart − DLL` | **Betrag nicht belegt** (Drittseite: 1.200, inoffiziell) | F-CUST |
| Consistency | **40 %**, Add-on **50 %** (Aufpreis) | `best_day / (balance − 50000) ≤ pct` ⇔ `profit ≥ max(3000, best_day / pct)`; bei Verstoß weiterhandeln | offiziell; 50 %-Cushion (1.500 → 1.560) Formel nicht belegt | F-CONS, F-CUST |
| Mindesttage | keine eigene Regel; Folge: 3 (40 %) / 2 (50 %) | aus Consistency | offiziell | F-EVAL |
| Kontrakte | 4 Mini / 40 Micro, kein Scaling | 1 Mini = 10 Micro | offiziell | F-EVAL, F-SCAL |
| Zeitlimit | keins | – | offiziell | F-EVAL |
| Gebühren | Einmalgebühr, kein Abo, **keine Aktivierungsgebühr**, Reset kostenpflichtig | – | offiziell; **Beträge nicht belegt** | F-EVAL, FEE |

### 2.2 Funded

| Regel | Wert | Formel / Umsetzung | Status | Quelle |
|---|---|---|---|---|
| Ziel / Consistency | keins / **keine** | – | offiziell | F-FUND |
| MLL | 2.000 EOD wie Eval; **beim Auszahlungsantrag sofort fix 50.100** | `on payout request: locked = true` | offiziell | F-DD |
| DLL | wie Eval (falls On) | – | Betrag nicht belegt | F-CUST |
| Scaling | Gewinn 0–999: 20 Micro · 1.000–1.999: 30 · ab 2.000: 40 | Stufe nach Gewinn am Sessionende; Auszahlung senkt Gewinn → Stufe kann fallen | offiziell | F-SCAL |
| Qualifizierende Tage | **5 Tage ≥ 150 USD** je Zyklus | `count(day_pnl ≥ 150) ≥ 5` | offiziell; netto/brutto nicht genannt | F-PAY |
| Zyklus-Netto | > 0 („even just $1“) | `Σ day_pnl(Zyklus) > 0` | offiziell | F-PAY |
| Min. Auszahlung | 500 | `gross ≥ 500` | offiziell | F-PAY |
| Max. Auszahlung | **„50% of Profit up to $2,000“**, für alle Auszahlungen gleich | `gross = floor2(min(2000, 0.5 × base))` | **Konflikt** (Basis) | F-PAY |
| Split | 90/10 | `trader = 0.9 × gross` | offiziell | F-PAY |
| Puffer | **keiner** | `balance_after = balance − gross` | offiziell | F-PAY |
| Reset nach Auszahlung | qualifizierende Tage (ausdrücklich), Zyklus-Netto (impliziert) | `qual = 0; cycle_net = 0` | offiziell / teils impliziert | F-PAY |
| Anzahl | **5**, dann Live-Review (Ermessen); Legacy (bis 27.02.2026): 6 | Sim endet nach Nr. 5 | offiziell | F-PAY, LIVE-NEW, F-LEG |
| Zeit | kein festes Fenster; Abzug in Minuten; Eingang ≤ 2 Werktage (Methoden Ø ~15 min); Antrag endgültig | – | offiziell | F-PAY, PAYM |
| On-Demand-Intraday | nur DLL On, aus Gewinn der Session 18:00–15:45 ET, danach Pause bis Tagesende | Betrag **nicht belegt** | nicht modellierbar | F-CUST |

## 3. LucidPro 50K

### 3.1 Evaluation

| Regel | Wert | Formel | Status | Quelle |
|---|---|---|---|---|
| Ziel | 3.000 | wie Flex | offiziell | P-EVAL |
| Bestehen | real-time, ab **1 Handelstag**, **keine Consistency** | `balance − 50000 ≥ 3000` | offiziell | P-EVAL, P-CONS |
| MLL / Lock | 2.000 EOD, 52.100 → 50.100 | wie Flex | offiziell | P-DD |
| DLL | **1.200 fix** (Option On/Off), Soft Breach | `level = Tagesstart − 1200` | offiziell; Basis/Reset nicht genannt | P-EVAL, P-DLL, P-CUST |
| Kontrakte | 4 Mini / 40 Micro | – | offiziell | P-EVAL |
| Gebühren | Einmalgebühr, keine Aktivierung, Reset kostenpflichtig | – | Beträge nicht belegt | P-EVAL, FEE |

### 3.2 Funded

| Regel | Wert | Formel | Status | Quelle |
|---|---|---|---|---|
| MLL | 2.000 EOD, Lock 50.100; Auszahlungswirkung nicht genannt (wirkungslos, da Auszahlung erst ab 52.600) | wie Flex | offiziell | P-DD |
| DLL | 1.200 bis zum ersten Schluss > 52.100, dann **LucidScale 60 %**, sinkt nie | `DLL = 0.6 × max EOD-„profit“` | **Konflikt**: „profit“ (P-DLL) vs. „Peak EOD Balance“ (P-FUND) | P-DLL, P-FUND |
| Scaling | keins, 4/40 sofort | – | offiziell | P-FUND |
| Consistency | **40 %** je Zyklus (Legacy 35 %), Reset nach Auszahlung | `best_day_cycle / denom ≤ 0.40` | **Konflikt**: denom = Zyklusgewinn (P-PAY) vs. „Account Profit“ (P-CONS) | P-PAY, P-CONS |
| Mindestgewinn je Zyklus | 500 | `cycle_net ≥ 500` | offiziell | P-PAY |
| Puffer | **52.100**, nicht auszahlbar | `gross ≤ balance − 52100` | offiziell | P-PAY |
| Min./Max. | min 500 (Stand 52.600); **Nr. 1 max 2.000** (54.100); **Nr. 2+ max 2.500** (54.600) | `gross = min(cap(n), balance − 52100)` | **Konflikt**: „No simulated payout caps“ (P-FUND) | P-PAY, P-FUND |
| Split | 90/10 (Legacy: 100 % auf erste 10.000) | – | offiziell | P-PAY |
| Pflicht-Tage | keine | – | offiziell | P-PAY |
| Anzahl | **5** laut Live-Struktur („Payout 5 on their Flex, Pro, or Direct plan“); Pro-Payout-Artikel nennt keine Zahl; Legacy 6 | Sim endet nach Nr. 5 | offiziell (nur LIVE-NEW) | LIVE-NEW, P-LEG |
| On-Demand | wie Flex (DLL On), Betrag nicht belegt | – | nicht modellierbar | P-CUST |

## 4. Gemeinsame Regeln (Flex, Pro, Direct)

| Regel | Wert | Status | Quelle |
|---|---|---|---|
| Flat / Overnight | alle Positionen bis **16:45 EST** Mo–Fr, sonst Auto-Close **ohne** Breach; kein Overnight; Wiederbeginn 18:00 So–Do; Feiertage vorher flat | **Konflikt** mit Session „18:00–15:45 ET“ (F-CUST/P-CUST) | R-TIMES |
| News | **erlaubt** (auf LucidDaily Hard Breach ±1 min) | offiziell | R-OTHER, Y-FUND |
| Bots / Copier | **erlaubt**, müssen alle Regeln einhalten | offiziell | R-OTHER |
| Verboten | HFT (ohne Schwelle); Microscalping (> 50 % des Gewinns aus Trades ≤ 5 s); Hedging über Konten inkl. korrelierter Märkte; Ausnutzen von Sim-/Latenzfehlern | offiziell | R-HFT, R-MICRO, R-HEDGE, R-INTEG |
| Mehrere Konten | je Haushalt ≤ 10 Eval (gemeinsam mit Funded ≤ 10), ≤ 5 Funded (alle Typen), ≤ 5 Live | offiziell | MAXACC |
| Inaktivität | 30 Kalendertage ohne Trade mit \|Netto\| ≥ 1 USD → Konto gelöscht | offiziell | R-INACT |
| Kommission | MNQ/MES 0,50, NQ/ES 1,75 USD je Seite | offiziell | COMM |
| Live 50K (neu) | Start 0, DD 2.000 EOD, keine DLL, Scaling 20/30/40 Micro (0–1.999,99 / 2.000–3.999 / ab 4.000), tägliche Auszahlungen, MLL-Lock bei 100, Bonus 2.000 nach 4.000 + 20 Tagen; Ermessen; alle Sim-Konten werden geschlossen | offiziell, nicht simuliert | LIVE-NEW, LIVE-SCAL |

Weitere Kontotypen (nur Überblick, kein Modell): **LucidDirect 50K** ohne Eval, Profit Goal 3.000 / ab 2. 2.500, Consistency
**20 %**, max 2.000 (Nr. 1–3) / 2.500 (Nr. 4–5) – Caps-Widerspruch wie Pro. **LucidDaily 50K**: Eval-Consistency 50 %, Drawdown
intraday (EOD als Add-on), Funded ohne Consistency, Puffer 52.100, Auszahlung bis Gewinn über Puffer, **News verboten**,
Tagesgewinn 8.000 → automatisch Live.

## 5. Preise

**Offiziell nicht sichtbar** (lucidtrading.com 403; Hilfeartikel ohne Beträge). Nur **inoffiziell** (saveonpropfirms.com, „Dec 2026“):
Flex 50K Listenpreis 177 (DLL Off) / 127 USD (DLL On, dort „1,200 soft“); Pro 50K 223 / 180 USD; Resets mit Code 123/88 bzw. 156/126.
Andere Drittseiten nennen 125–175 USD für Flex 50K. **Nicht in Profile übernehmen**, im Simulator als Nutzereingabe führen.

## 6. Testfälle (Auswahl, alle weiteren in der JSON)

| # | Regel | Eingabe | Erwartet |
|---|---|---|---|
| T1 | EOD-Trailing | Schlüsse 50.000 → 51.000 → 50.500 | MLL 48.000 → 49.000 → 49.000 |
| T2 | Intraday-Hoch zählt nicht | Hoch 51.800, Schluss 50.900 | MLL 48.900 |
| T3 | Lock | Schluss 52.150, später 51.000 | MLL bleibt 50.100 |
| T4 | Flex Consistency 40 % | +750, +1.200, +1.050 | 1.200/3.000 = 40 % → bestanden |
| T5 | Flex 50 %-Add-on | +1.500, +1.500 | 40 %: nein · 50 %: bestanden (Tag 2) |
| T6 | Bestehen RT vs. EOD | 53.010 um 10:05, danach −400 | RT bestanden · EOD nicht (52.610) |
| T7 | Flex-Lock beim Antrag | maxEOD 51.200 (MLL 49.200), Antrag 600 | MLL 50.100, Stand 50.600 |
| T8 | Flex 2. Auszahlung | Nr. 1 bei 54.000 → 2.000 (52.000); Zyklus 2: 5 × +200 → 53.000 | total 1.500 (51.500) · cycle 500 (52.500) · balance 2.000 (51.000) |
| T9 | Pro Puffer | Stand 52.550 | 450 < 500 → kein Antrag |
| T10 | Pro Nr. 1 und 2 | 54.100 → 2.000 (52.100); Zyklus +2.700 → 54.800 | cap: 2.500 (52.300) · nocap: 2.700 (52.100) |
| T11 | Pro Consistency-Nenner | nach Nr. 1 Stand 52.100; +400, +200 | cycle 66,7 % → gesperrt · account 400/2.700 = 14,8 % → 600 |
| T12 | LucidScale | höchster Schluss 54.000 | a 2.400 · b 1.140 · c 32.400 (unwirksam) |
| T13 | Max. Auszahlungen | 5. Auszahlung genehmigt | Sim endet „Live (nicht simuliert)“ |
| T14 | Microscalping | Gewinn 1.000, davon 600 aus Trades ≤ 5 s | Flag (60 % > 50 %) |

## 7. Abgleich mit Repo – Configs und Code (nur gelesen)

Alle Geld-/Funded-Pfade (AlphaLab `Money.cs`, `Cash.cs`, `Funded.cs`, Alpha `AlphaLucid.cs`, DevDashboard `OrderflowV2Service.*`)
rechnen über **`LucidTraderEngine.Run`**; nur `OrderflowV2Service.Lucid.cs` nutzt noch den Altsimulator `LucidFlexSimulator`
(nur Flex). Profile: `AlphaRunner.Profile` lädt `lucidflex-50k.json` / `lucidpro-50k.json`; `FlexNoDll` = DLL null.
`research/alpha/money/*.py` werten nur aus (keine Regellogik).

### 7.1 Prüfung der 2. und weiteren Auszahlungen (`src/TradingBot.Backtesting/PropFirm/LucidTraderEngine.cs`)

| Punkt | Code | Offiziell | Urteil |
|---|---|---|---|
| Kontostand nach Auszahlung | `:469` `f.Balance -= paid` | Auszahlung senkt Stand (F-SCAL, P-PAY) | ✔ |
| Flex: MLL nach Auszahlung | `:469` `f.Locked = true` → `:93` MLL 50.100 | fix beim Antrag (F-DD) | ✔ |
| Pro: MLL nach Auszahlung | `:469` Lock; ohnehin gelockt (`:439` EOD vor Auszahlung, Stand ≥ 52.600) | nicht genannt | ✔ (wirkungslos) |
| Flex: erneute qualifizierende Tage | `:438` Zählung, `:473` Reset `qual = 0` | Reset ausdrücklich | ✔ |
| Flex: Zyklus-Netto | `:436`, Reset `:473` | „during each payout cycle“ | ✔ (implizit) |
| Flex: Höchstbetrag je Auszahlung | `:452-453` `min(2000, 0.5 × base)`, base `total` (Standard) oder `cycle` | Basis undefiniert, Cap steigt nicht | ✔ Cap · **Konflikt Basis**: beide Lesarten vorhanden, Standard `total` = großzügigere |
| Flex: Mindestbetrag | `:454` `possible ≥ 500` | 500 | ✔ |
| Flex: Ende | `:479` nach `MaxPayouts` = 5 | 5 | ✔ |
| Pro: Stufen 2.000 / 2.500 | `:445` `PayoutCaps[min(n, len−1)]` | Nr. 1 2.000, ab Nr. 2 2.500 | ✔ (Payout-Artikel) · nocap-Variante fehlt |
| Pro: Puffer | `:446-447` `min(cap, balance − 52100)` | nicht aus Puffer | ✔ |
| Pro: Mindestgewinn/Consistency je Zyklus | `:448` `cycleNet ≥ 500 ∧ cycleBest ≤ 0,4 × cycleNet`, Reset `:473` | Reset ausdrücklich; Nenner widersprüchlich | ✔ Reset · **Konflikt Nenner** (Code = strengere Zyklus-Lesart) |
| Pro: Anzahl | `:479` mit `lucidpro-50k.json:21` `maxPayouts 99` | **5** (LIVE-NEW) | **✘ Abweichung** |
| Pro: LucidScale nach Auszahlung | `:164-165` `0,6 × (HighEod − Start)`, `HighEod` behält Stände vor Auszahlung | nicht genannt | offen; Wirkung gering (MLL 50.100 bindet zuerst: z. B. HighEod 54.600 → DLL 2.760, nach Auszahlung Stand 52.100 → DLL-Level 49.340 < MLL) |
| Altsimulator Flex | `LucidFlexSimulator.cs:192-198` nur `total`, Reset und Lock wie Engine | – | ✔, aber ohne `cycle`-Variante |

Bestehende Tests decken die 2. Flex-Auszahlung beider Lesarten ab (`tests/TradingBot.Tests/Research/CashflowTests.cs:58-67`:
total 1.125 / cycle 750) und Pro-Puffer/Consistency (`Eval30Tests.cs:75`). Ein Test für „Pro endet nach 5 Auszahlungen“ fehlt
(weil das Profil 99 erlaubt).

### 7.2 Diskrepanzliste

| ID | Stelle | Repo | Offiziell | Auswirkung |
|---|---|---|---|---|
| K1 | `config/propfirms/lucidpro-50k.json:21` → `LucidTraderEngine.cs:479` | `maxPayouts 99` | 5 | Pro-Geld über Nr. 5 hinaus überschätzt; bei ≤ 120 Tagen selten erreicht (Pro A Ø 1.958 USD bis Tag 120, LUCID_CASHFLOW_RESULTS), bei langen Horizonten relevant |
| K2 | `config/propfirms/lucidflex-50k.json:12-13` | nur 40 %, 3 Tage | + 50 %-Add-on, 2 Tage | Eval-Variante mit schnellerem Bestehen (anderer Preis) fehlt |
| K3 | `LucidTraderEngine.cs:448` | Consistency-Nenner = Zyklus | Konflikt Zyklus / Konto | ab 2. Pro-Auszahlung evtl. zu streng (spätere/kleinere Auszahlungen) |
| K4 | `LucidTraderEngine.cs:445-447` | Caps 2.000/2.500 | Konflikt mit „No simulated payout caps“ | Pro ohne Caps zahlt ab Stand > 54.100/54.600 mehr |
| K5 | `LucidTraderEngine.cs:452-453`, `LucidFlexSimulator.cs:192` | Standard `total` | Basis undefiniert | **größter Hebel für Flex-Geld ab 2. Auszahlung** (T8: 1.500 vs. 500); Altsimulator nur `total` |
| K6 | `LucidTraderEngine.cs:164-165` | LucidScale `0,6 × (HighEod − 50000)`, ≥ 1.200 | Basis Konflikt, Verhalten nach Auszahlung unbekannt | gering |
| K7 | `LucidFlexSimulator.cs:158-170` | Bestehen am Tagesende | real-time | nur Altsimulator; Engine stoppt intraday (`LucidTraderEngine.cs:363`) ✔ |
| K8 | `LucidTraderEngine.cs:94`, `LucidFlexSimulator.cs:79` | Lock `≥ 52.100` | `> 52.100` | ohne Wirkung auf die MLL; nur LucidScale-Aktivierung bei exakt 52.100 (1.260 statt 1.200) |
| K9 | nicht modelliert | – | Inaktivität 30 Kalendertage; On-Demand-Auszahlung | Inaktivität kann signalarme Konten beenden; On-Demand ohne Betragsregel nicht modellierbar |
| K10 | `config/propfirms/lucidpro-50k.json:5` (note) | „Anzahl bis Live nicht dokumentiert“ | Payout 5 belegt | Doku veraltet |
| K11 | `src/TradingBot.AlphaLab/Program.cs:116`, `Money.cs:243` | liest `config/propfirms/lucid-alpha3-money.json` | – | Datei fehlt im Worktree → keine Eval-Preise → kein Netto nach Kaufpreis |
| K12 | `lucidflex-50k.json:10`, `lucidpro-50k.json:10` | DLL 1.200 | Flex: Betrag nicht belegt (inoffiziell 1.200) · Pro: 1.200 offiziell | Flex-Wert bleibt Nutzerannahme; Variante „ohne DLL“ existiert (`AlphaRunner.cs:49`) |

## 8. Empfehlung: Varianten, die der Simulator getrennt rechnen muss

| Prio | ID | Produkt | Varianten | Primär |
|---|---|---|---|---|
| 1 | V1 | Flex Funded | Basis `total` / `cycle` (`balance` = obere Schranke) | **beide ausweisen**, nie nur `total` |
| 1 | V8 | Pro Funded | max. Auszahlungen **5** / unbegrenzt | **5** (Profil anpassen, nach Freigabe) |
| 2 | V6 | Pro Funded | Consistency-Nenner Zyklus / Konto | Zyklus (strenger), Konto als Sensitivität |
| 2 | V5 | Pro Funded | Caps / ohne Caps | Caps |
| 2 | V3 | Flex Eval | Consistency 0,40 / 0,50 (0,52 nur Sensitivität) | beide, je mit eigenem Kaufpreis |
| 2 | V4 | Flex | DLL aus / 1.200 | beide (Betrag nicht offiziell) |
| 2 | V10 | alle | offener / realisierter Verlust gegen MLL/DLL | offen (konservativ) |
| 3 | V2 | Eval | Bestehen RT / EOD | RT |
| 3 | V7 | Pro Funded | LucidScale a / b / c / Reset nach Auszahlung | a |
| 3 | V11 | alle | Inaktivität an / aus | an |
| 3 | V9 | alle | Sessionende 16:45 EST / 15:45 ET | nur nötig, wenn die Strategie nach 15:45 ET handelt |

Entfallen gegenüber ALPHA3: S12 (Lock `>` vs. `≥`) – nachweislich ohne Wirkung auf die MLL (siehe K8).

## 9. Offene Fragen (nur mit Lucid klärbar – nicht gesendet)

1. Flex: „50 % of Profit“ – Gewinn gesamt über 50.000 oder seit letzter Auszahlung? Cap brutto vor Split?
2. Pro: Consistency-Nenner Zyklusgewinn oder Kontogewinn? Gelten die Caps 2.000/2.500 („No simulated payout caps“)?
3. Pro: Endet die Funded-Phase nach Auszahlung 5? Basis der LucidScale-DLL und Verhalten nach Auszahlung?
4. Flex: DLL-Betrag 50K; Betragsregel der On-Demand-Auszahlung; offene PnL gegen MLL/DLL?
