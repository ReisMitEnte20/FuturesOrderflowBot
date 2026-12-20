# ALPHA3 – Lucid Trading: offizielle Regeln LucidFlex 50K / LucidPro 50K (Stand 13.12.2026)

Abrufdatum aller Quellen: **13.12.2026**. Als Beleg gelten nur die offiziellen Hilfeartikel auf
`support.lucidtrading.com`. `lucidtrading.com` (Startseite und `/pricing`) lieferte am 13.12.2026
**HTTP 403** und ist deshalb nicht gelesen. Keine Konten angelegt, kein Login, nichts gekauft.

**Grenze der Methode:** Die Seiten wurden mit einem zusammenfassenden Abrufwerkzeug gelesen. Wörtliche
Komplettkopien lehnt es ab. Die Zitate unten sind kurze, nahezu wörtliche Auszüge und können gekürzt
sein. „Seitendatum“ ist das Datum, das der Artikel neben dem Autor zeigt. Ob das Intercom-Datum die
Erstellung oder die letzte Änderung meint, steht nicht auf der Seite.

Vergleichsbasis (nur gelesen): `docs/LUCIDFLEX_50K_RULES.md` (Stand 07.12.), `docs/LUCID_FLEX_VS_PRO.md`
(Stand 11./13.12.), `config/propfirms/lucidflex-50k.json`, `lucidpro-50k.json`, `lucid-cashflow.json`,
`lucid-money.json`.

## 1. Zusammenfassung der Abweichungen vom Repo

| # | Produkt | Thema | Repo (alt) | Offiziell 13.12.2026 (neu) | Quelle |
|---|---|---|---|---|---|
| 1 | Flex Eval, Pro Eval | **Zeitpunkt des Bestehens** | Bestehen „am Tagesende geprüft“ (LUCIDFLEX_50K_RULES, Modellannahmen) | „Real-time activation, upgrade to funded account within 5-30 minutes of hitting profit target“ → Bestehen **intraday** beim Erreichen des Ziels | [12945790](https://support.lucidtrading.com/en/articles/12945790-lucidflex-evaluation-account), [12890029](https://support.lucidtrading.com/en/articles/12890029-lucidpro-evaluation-account) |
| 2 | Flex Eval | **Consistency-Option 50 %** | nur 40 % (`consistencyPct 0.40`), Mindesttage 3 | zusätzlich kaufbare Option **50 %** („pass in as few as 2 days“, kleiner Aufpreis) mit „small cushion“. Beispiel 50K: 1.500 → Cushion 1.560 (Faktor 1,04 ist **abgeleitet**, nicht genannt) | [16226050](https://support.lucidtrading.com/en/articles/16226050-lucidflex-customization), [12945805](https://support.lucidtrading.com/en/articles/12945805-lucidflex-consistency-percentage) |
| 3 | Flex Funded, Pro Funded | **On-Demand-/Intraday-Auszahlungen** | nicht erfasst, nur Auszahlung am Tagesende | Mit DLL **On** darf das Funded-Konto während der Session aus dem Gewinn dieser Session (18:00–15:45 ET) auszahlen. Danach ist der Handel bis Tagesende pausiert. Bei Hedging-Verstoß ausgeschlossen. **Betragsformel nicht veröffentlicht.** In den Payout-Artikeln steht dazu nichts. | [16226050](https://support.lucidtrading.com/en/articles/16226050-lucidflex-customization), [16226068](https://support.lucidtrading.com/en/articles/16226068-lucidpro-customization) |
| 4 | Pro Funded | **Max. Anzahl Auszahlungen** | `maxPayouts 99`, „Anzahl bis Live nicht dokumentiert“ | Die Live-Struktur nennt „the final payout (Payout 5) on their Flex, Pro, or Direct plan“ und „This maximum payout level applies to Flex, Pro, and Direct plans“. Der Pro-Payout-Artikel nennt keine Zahl → **widersprüchlich/unklar**, aber jetzt mit offiziellem Hinweis auf 5 | [16558826](https://support.lucidtrading.com/en/articles/16558826-new-live-structure), [12890092](https://support.lucidtrading.com/en/articles/12890092-lucidpro-payouts) |
| 5 | Flex, Pro | **News** | „in den gelesenen Seiten nicht dokumentiert, nicht modelliert“ | **erlaubt**: „Traders may enter or exit positions around scheduled or unscheduled news events on these plans without it being a breach“ (Flex, Pro, Direct; verboten nur auf LucidDaily) | [11404728](https://support.lucidtrading.com/en/articles/11404728-other-trading-activities) |
| 6 | Flex, Pro (alle Phasen) | **Inaktivität** | nicht erfasst | Kein Trade mit mindestens 1 USD Netto-Gewinn oder -Verlust in **30 Kalendertagen** → Konto „deemed abandoned and will be permanently deleted“ | [11404632](https://support.lucidtrading.com/en/articles/11404632-inactivity-policy) |
| 7 | Flex, Pro Funded | **Übergang Live** | Flex: „Live-Regeln nur Legacy dokumentiert“, Simulation endet nach 5 | Neue Live-Struktur veröffentlicht. Live 50K: Start 0 USD, Drawdown 2.000 EOD, keine DLL, 4 Mini/40 Micro, tägliche Auszahlungen, Bonus 2.000 nach 4.000 Live-Gewinn und 20 Tagen. Wechsel liegt im Ermessen des Risk-Teams, jedes Konto braucht mindestens 1 Auszahlung, alle Sim-Konten werden geschlossen | [16558826](https://support.lucidtrading.com/en/articles/16558826-new-live-structure) |
| 8 | Pro Funded | **Consistency-Basis** | „bester Tag ≤ 40 % des **Zyklus**gewinns“ (`lucid-cashflow.json`) | **widersprüchlich**: Payout-Artikel „no more than 40% of total cycle profit“ vs. Consistency-Artikel „Largest Single Day Profit / **Account Profit**“ (aber „resets … after each payout“) | [12890092](https://support.lucidtrading.com/en/articles/12890092-lucidpro-payouts), [12890109](https://support.lucidtrading.com/en/articles/12890109-lucidpro-consistency-percentage) |
| 9 | Flex, Pro | **Lock-Bedingung** (gering) | „Tagesschluss ≥ 52.100 → MLL fest 50.100“ | „Once your account **exceeds** the Initial Trail Balance, the MLL locks“ → streng **> 52.100** (wirkt nur bei exakt 52.100,00) | [12945815](https://support.lucidtrading.com/en/articles/12945815-lucidflex-drawdown), [12890136](https://support.lucidtrading.com/en/articles/12890136-lucidpro-drawdown) |
| 10 | Flex, Pro | **Hedging** (für Ein-Konto-Simulation ohne Wirkung) | nicht erfasst | Gegenpositionen über mehrere Konten (auch korrelierte, z. B. ES/NQ) verboten. Folge: Rücksetzung auf den Vortagesstand, kein On-Demand-Payout | [11404734](https://support.lucidtrading.com/en/articles/11404734-prohibited-hedging) |

**Unverändert bestätigt** (keine Abweichung): Ziel 3.000; MLL 2.000 EOD; Initial Trail 52.100 / Locked 50.100;
Flex-MLL wird beim Auszahlungsantrag auf 50.100 fixiert; Flex 5 Tage ≥ 150 USD, Zyklus-Netto > 0, min. 500,
„50 % of Profit up to $2,000“, 90/10, kein Puffer, max. 5 Auszahlungen; Flex-Scaling 20/30/40 Micros; Flex Funded
ohne Consistency; Pro Eval ohne Consistency, 1 Tag; Pro DLL 1.200 (optional), LucidScale 60 %; Pro Puffer 52.100,
Mindestzyklusgewinn 500, Caps 2.000/2.500, 90/10; keine Aktivierungsgebühr; Einmalgebühr ohne Monatsabo;
Flatzeit 16:45 EST; Automatisierung erlaubt, HFT/Microscalping verboten; MNQ-Kommission 0,50 USD je Seite.

**Weiter offen bzw. widersprüchlich wie im Repo:** Flex-DLL-Betrag; Flex „50 % of Profit“ vs. „50 % of account
balance“; Pro „No simulated payout caps“ vs. Caps 2.000/2.500; Basis der LucidScale-DLL (Profit vs. „Peak EOD
Balance“); Sessionende 16:45 EST vs. 15:45 ET; Eval-Preise und Reset-Preise.

## 2. LucidFlex 50K – Evaluation

| Regel | Wert | Quelle-URL | Abrufdatum | Status |
|---|---|---|---|---|
| Profit Target | 3.000 USD (53.000) | https://support.lucidtrading.com/en/articles/12945790-lucidflex-evaluation-account (Seitendatum 19.10.2026) | 13.12.2026 | bestätigt |
| Bestehenszeitpunkt | „Real-time activation, upgrade to funded account within 5-30 minutes of hitting profit target“ | 12945790 | 13.12.2026 | **abweichend vom Repo** (Repo: Prüfung am Tagesende) |
| Consistency | 40 % Standard, **50 % als kaufbare Option**. Formel „Largest Single Day Profit / Account Profit“. Bei Überschreitung weiterhandeln, bis der größte Tag wieder innerhalb liegt | https://support.lucidtrading.com/en/articles/12945805-lucidflex-consistency-percentage (19.10.2026), https://support.lucidtrading.com/en/articles/16226050-lucidflex-customization (20.10.2026) | 13.12.2026 | 40 % bestätigt; **50 %-Option abweichend (neu)** |
| Consistency-Cushion (nur 50 %) | „small cushion“, „a percentage calculated on what your actual profit earned is for the day“. Beispieltabelle 50K: 50 % = 1.500 → Cushion 1.560. Prozentsatz nicht genannt (1,04 abgeleitet) | 12945805 | 13.12.2026 | nicht veröffentlicht (nur Beispiel) |
| Zeitpunkt der Consistency-Prüfung | nicht ausdrücklich. Das Beispiel prüft „when you reached the $3,000 profit target“ | 12945805 | 13.12.2026 | nicht veröffentlicht |
| Mindesthandelstage | keine eigene Regel. „Pass in as few as 3 days with 40% consistency, or 2 days with the 50% consistency add-on“ (Folge der Consistency) | 12945790 | 13.12.2026 | bestätigt (abgeleitet). Repo `minTradingDays 3` gilt nur für 40 % |
| Maximum Loss Limit | 2.000 USD | 12945790; https://support.lucidtrading.com/en/articles/12945815-lucidflex-drawdown (26.08.2026) | 13.12.2026 | bestätigt |
| Trailing-Mechanik | EOD: „At the end of each trading session, the system calculates the account's highest closing balance“. Gleich für Eval und Funded. Start-MLL (48.000) nicht als Zahl genannt | 12945815 | 13.12.2026 | bestätigt; Startwert nicht veröffentlicht |
| Lock-Level | Initial Trail Balance 52.100 → Locked MLL 50.100; „Once your account exceeds the Initial Trail Balance, the MLL locks and no longer moves“ | 12945815 | 13.12.2026 | bestätigt (Repo „≥“, offiziell „exceeds“) |
| Daily Loss Limit | optional (On/Off beim Kauf); Soft Breach: „locked out until the next trading session“. **Betrag nicht genannt**, Basis (realisiert/offen) und Reset-Uhrzeit nicht genannt | 16226050 | 13.12.2026 | Betrag **nicht veröffentlicht** (Repo 1.200 = Nutzerkonfiguration) |
| Scaling / Größe | kein Scaling in der Evaluation; max. 4 Mini oder 40 Micro | 12945790; https://support.lucidtrading.com/en/articles/12945808-lucidflex-scaling-plan | 13.12.2026 | bestätigt |
| Automatisierung | „Automated trading systems and trade copiers are permitted“; HFT verboten (keine Schwelle); Microscalping: mehr als 50 % des Gewinns aus Trades ≤ 5 s | https://support.lucidtrading.com/en/articles/11404728-other-trading-activities, …/11404736-prohibited-high-frequency-trading, …/11404742-prohibited-microscalping | 13.12.2026 | bestätigt |
| Handelszeiten / Flat | Wiederbeginn 18:00 EST So–Do; „All positions must be closed by 4:45 PM EST“; danach automatisch geschlossen, „does not result in a failed account“; an Feiertagen vor dem verkürzten Schluss flat | https://support.lucidtrading.com/en/articles/11404729-allowed-trading-times (26.08.2026) | 13.12.2026 | bestätigt; widersprüchlich zur Session „6:00 PM to 3:45 PM ET“ (16226050) |
| News | erlaubt (Flex, Pro, Direct) | 11404728 | 13.12.2026 | **abweichend vom Repo** (Repo: nicht dokumentiert) |
| Inaktivität | 30 Kalendertage ohne Trade mit ≥ 1 USD PnL → Konto gelöscht | https://support.lucidtrading.com/en/articles/11404632-inactivity-policy | 13.12.2026 | **neu (nicht im Repo)** |
| Gebühren | „One-time fee, no monthly rebilling“; DLL On → „lower evaluation purchase price“; 50 %-Option „small fee“. **Preise nicht genannt**; Reset: „Resets are not automatic or free“, Preis nicht genannt | 12945790, 16226050, https://support.lucidtrading.com/en/articles/11404620-simulated-account-fees | 13.12.2026 | Preise nicht veröffentlicht (lucidtrading.com 403) |
| Aktivierung | „No activation fees to upgrade to funded account“ | 12945790 | 13.12.2026 | bestätigt |
| Kommission | MNQ/MES 0,50 USD, NQ/ES 1,75 USD je Seite | https://support.lucidtrading.com/en/articles/11508978-approved-products-and-commissions | 13.12.2026 | bestätigt (= Repo 0,50) |

## 3. LucidFlex 50K – Funded

| Regel | Wert | Quelle-URL | Abrufdatum | Status |
|---|---|---|---|---|
| Profit Target | keins im Funded | https://support.lucidtrading.com/en/articles/12945795-lucidflex-funded-account (13.10.2026) | 13.12.2026 | bestätigt |
| Consistency | keine: „There is no Consistency Percentage on LucidFlex funded accounts“ | 12945795, 16226050 | 13.12.2026 | bestätigt |
| Maximum Loss Limit | 2.000 USD, „EOD trailing drawdown“ | 12945795, 12945815 | 13.12.2026 | bestätigt |
| Lock-Level | > 52.100 EOD → 50.100; außerdem „Once you request a payout … your MLL automatically adjusts to the Locked MLL Balance“ | 12945815 | 13.12.2026 | bestätigt |
| Daily Loss Limit | optional. Bei On „enforced on both evaluation and funded accounts“, Soft Breach, **Betrag nicht genannt** | 12945795, 16226050 | 13.12.2026 | nicht veröffentlicht |
| Scaling Plan | Gewinn 0–999: 2 Mini / 20 Micro · 1.000–1.999: 3 / 30 · ab 2.000: 4 / 40 (ab 3.000 für 50K „-“, also keine weitere Stufe). „updates at the end of each session“. Auszahlungen senken den Kontostand, „scaling tier may adjust downward“ | https://support.lucidtrading.com/en/articles/12945808-lucidflex-scaling-plan (06.05.2026) | 13.12.2026 | bestätigt |
| Auszahlungsvoraussetzungen | 5 getrennte Tage mit je ≥ 150 USD; „positive net profit (even just $1) during each payout cycle“; kein festes Fenster | https://support.lucidtrading.com/en/articles/12945796-lucidflex-payouts (28.07.2026) | 13.12.2026 | bestätigt |
| Erste / weitere Auszahlungen | min. 500, max. „50% of Profit up to $2,000“, für alle Anträge gleich: „the maximums here do not scale up with more payouts“ | 12945796 | 13.12.2026 | bestätigt; **widersprüchlich**: Fließtext „request 50% of their account balance up to a maximum dollar amount“ |
| Basis „Profit“ | nicht definiert (gesamt über 50.000 oder seit letzter Auszahlung) | 12945796 | 13.12.2026 | nicht veröffentlicht |
| Payout Cap | 2.000 USD brutto je Antrag | 12945796 | 13.12.2026 | bestätigt |
| On-Demand/Intraday | nur mit DLL On; aus dem Gewinn der laufenden Session (18:00–15:45 ET); danach Handelspause bis Tagesende; Betrag/Formel nicht genannt | 16226050 | 13.12.2026 | **neu (nicht im Repo)**; im Payout-Artikel nicht erwähnt → unvollständig |
| Profit Split | 90 % Trader / 10 % Lucid | 12945796 | 13.12.2026 | bestätigt |
| Puffer / Mindeststand | „There is no buffer balance that must be maintained“. Antrag kann abgelehnt werden, wenn ein Trade vor der Bearbeitung „drops your balance below the required amount“ (Betrag nicht definiert) | 12945796 | 13.12.2026 | bestätigt |
| Reset nach Auszahlung | „The minimum profit on trading days reset and must be earned again after every approved payout“. MLL → 50.100 (beim Antrag). Ob das Zyklus-Netto zurückgesetzt wird, steht nicht ausdrücklich da | 12945796, 12945815 | 13.12.2026 | teilweise nicht veröffentlicht |
| Max. Auszahlungen / Live | „up to 5 payouts from each LucidFlex account after which they will be moved live“. Neue Live-Struktur: Payout 5 = „maximum payout level, not a guaranteed minimum for live eligibility“, Ermessen des Risk-Teams. Legacy (gekauft/zurückgesetzt bis 27.02.2026): „sixth and final“ | 12945796; https://support.lucidtrading.com/en/articles/16558826-new-live-structure; https://support.lucidtrading.com/en/articles/13424914-lucidflex-live-legacy | 13.12.2026 | bestätigt (5); Live-Details **neu** |
| Bearbeitung | Abzug wenige Minuten nach Genehmigung, Auszahlung binnen 2 Werktagen. Payout-Methoden: „averaging about 15 minutes once approved“ | 12945796; https://support.lucidtrading.com/en/articles/12890325-payout-methods | 13.12.2026 | bestätigt |
| Automatisierung, Zeiten, News, Inaktivität | wie Evaluation | 11404728, 11404729, 11404632 | 13.12.2026 | wie Abschnitt 2 |
| Gebühren | keine Aktivierungsgebühr, keine Monatsgebühr. Funded-Konten: max. 5 je Haushalt, insgesamt 10 | 12945790; https://support.lucidtrading.com/en/articles/11404617-maximum-number-of-accounts | 13.12.2026 | bestätigt |

## 4. LucidPro 50K – Evaluation

| Regel | Wert | Quelle-URL | Abrufdatum | Status |
|---|---|---|---|---|
| Profit Target | 3.000 USD | https://support.lucidtrading.com/en/articles/12890029-lucidpro-evaluation-account (26.08.2026) | 13.12.2026 | bestätigt |
| Bestehenszeitpunkt | „Real time activation, upgrade to funded account within 5-30 minutes of hitting profit target“ | 12890029 | 13.12.2026 | **abweichend vom Repo** (EOD-Prüfung) |
| Consistency | im Eval-Artikel nicht erwähnt; der Consistency-Artikel sagt, sie „applies only during the funded account stage“ | 12890029; https://support.lucidtrading.com/en/articles/12890109-lucidpro-consistency-percentage | 13.12.2026 | bestätigt (keine) |
| Mindesthandelstage | „Pass the evaluation in one trading day“, kein Minimum genannt | 12890029 | 13.12.2026 | bestätigt (= Repo 1) |
| Maximum Loss Limit | 2.000 USD | 12890029 | 13.12.2026 | bestätigt |
| Trailing-Mechanik | EOD („highest closing balance“), gleich für Eval und Funded | https://support.lucidtrading.com/en/articles/12890136-lucidpro-drawdown (26.08.2026) | 13.12.2026 | bestätigt |
| Lock-Level | Initial Trail 52.100 → Locked 50.100, „exceeds“ | 12890136 | 13.12.2026 | bestätigt |
| Daily Loss Limit | Tabelle 1.200 USD. Customization: DLL On/Off (On = niedrigerer Preis). „All DLLs at Lucid Trading are considered soft breaches“. In der Eval nur die feste DLL („does not change over time“). Basis (realisiert/offen) nicht genannt | 12890029; https://support.lucidtrading.com/en/articles/12890122-lucidpro-daily-loss-limit (26.07.2026); https://support.lucidtrading.com/en/articles/16226068-lucidpro-customization | 13.12.2026 | bestätigt; Basis nicht veröffentlicht |
| Scaling / Größe | 4 Mini oder 40 Micro, kein Scaling | 12890029 | 13.12.2026 | bestätigt |
| Automatisierung, Zeiten, News, Inaktivität | wie LucidFlex (Artikel gelten für „LucidPro, LucidFlex, LucidDirect“) | 11404728, 11404729, 11404632 | 13.12.2026 | bestätigt / News und Inaktivität neu |
| Gebühren | „One-time fee, no monthly rebilling, take as long as you need to pass“; keine Aktivierungsgebühr; Reset kostenpflichtig, Preis nicht genannt; Eval-Preis nicht genannt | 12890029, 11404620 | 13.12.2026 | Preise nicht veröffentlicht |

## 5. LucidPro 50K – Funded

| Regel | Wert | Quelle-URL | Abrufdatum | Status |
|---|---|---|---|---|
| Maximum Loss Limit | 2.000 USD, EOD | https://support.lucidtrading.com/en/articles/12890069-lucidpro-funded-account (26.08.2026), 12890136 | 13.12.2026 | bestätigt |
| Lock-Level | > 52.100 EOD → 50.100. Einfluss einer Auszahlung auf die MLL nicht genannt (praktisch ohne Wirkung, weil der Puffer 52.100 erst eine Auszahlung erlaubt, wenn das Konto schon gelockt ist) | 12890136 | 13.12.2026 | bestätigt; Auszahlungseffekt nicht veröffentlicht |
| Daily Loss Limit | feste DLL 1.200 (optional). „Once the account closes above the Initial Trail Balance, the Fixed DLL is replaced by the LucidScale DLL“: „Highest end-of-day account profit × 60%“, sinkt nie. Beispiel 4.000 → 2.400. Soft Breach | 12890122, 12890069 | 13.12.2026 | **widersprüchlich**: Funded-Tabelle „60% of Peak EOD **Balance**“ vs. DLL-Artikel „account **profit**“; Profit-Basis (ab 50.000 oder ab 52.100) nicht definiert |
| Scaling Plan | „No scaling plan, access to max contract size immediately“, 4 Mini / 40 Micro | 12890069 | 13.12.2026 | bestätigt |
| Consistency | 40 % (Konten ab 28.11.2025 15:00 EST, ältere 35 %), nur Funded; „resets and must be met again after each payout“ | 12890109 (26.08.2026), https://support.lucidtrading.com/en/articles/12890092-lucidpro-payouts (21.10.2026) | 13.12.2026 | **widersprüchlich**: Nenner „total cycle profit“ (12890092) vs. „Account Profit“ (12890109) |
| Auszahlungsvoraussetzungen | Puffer 52.100 (Initial MLL + 100), Mindestgewinn 500 je Zyklus, Consistency 40 %. Keine Pflicht-Anzahl an Tagen genannt | 12890092 | 13.12.2026 | bestätigt |
| Erste / weitere Auszahlungen | min. 500 (Mindeststand 52.600). Auszahlung 1: max. 2.000 (Mindeststand 54.100). Ab Auszahlung 2: max. 2.500 (54.600). „You can not take payout from the buffer balance“ | 12890092 | 13.12.2026 | bestätigt |
| Payout Caps | 2.000 / 2.500 | 12890092 | 13.12.2026 | **widersprüchlich**: „No simulated payout caps“ (12890069) |
| On-Demand/Intraday | nur mit DLL On, aus dem Gewinn der Session (18:00–15:45 ET), danach Pause bis Tagesende, Betrag nicht genannt | 16226068 | 13.12.2026 | **neu (nicht im Repo)**; im Payout-Artikel nicht erwähnt („No fixed payout window“) |
| Profit Split | 90/10 (Konten vor 28.11.2025 15:00 EST: 100 % auf die ersten 10.000) | 12890092 | 13.12.2026 | bestätigt |
| Puffer / Mindeststand nach Auszahlung | Kontostand darf durch die Auszahlung nicht unter 52.100 fallen | 12890092 | 13.12.2026 | bestätigt |
| Reset nach Auszahlung | „minimum profit goal, the consistency calculation, and the payout thresholds“ werden zurückgesetzt | 12890092 | 13.12.2026 | bestätigt |
| Max. Auszahlungen / Live | Pro-Payout-Artikel: nicht genannt. Live-Struktur: „After receiving the final payout (Payout 5) on their Flex, Pro, or Direct plan“; „This maximum payout level applies to Flex, Pro, and Direct plans“. Legacy (bis 27.02.2026): „sixth and final LucidPro payout“ | 12890092; 16558826; https://support.lucidtrading.com/en/articles/13432107-lucidpro-live-legacy | 13.12.2026 | **abweichend vom Repo** (99 / nicht dokumentiert → Hinweis auf 5); in sich unklar |
| Bearbeitung | Abzug in Minuten, Auszahlung binnen 2 Werktagen | 12890092 | 13.12.2026 | bestätigt |
| Automatisierung, Zeiten, News, Inaktivität | wie LucidFlex | 11404728, 11404729, 11404632 | 13.12.2026 | wie oben |
| Gebühren | keine Aktivierung, keine Monatsgebühr | 11404620 | 13.12.2026 | bestätigt |

### Live (gemeinsam für Flex und Pro, nur zur Einordnung, nicht simuliert)

Quelle: https://support.lucidtrading.com/en/articles/16558826-new-live-structure (Seite „Updated this week“), abgerufen 13.12.2026.
Live 50K: Start 0 USD, Drawdown 2.000 EOD, keine DLL, max. 4 Mini/40 Micro (Live-Scaling: https://support.lucidtrading.com/en/articles/15245873-live-scaling-plan).
Die MLL lockt bei 100, sobald der Live-Gewinn den Start-Drawdown erreicht oder vorher eine Auszahlung beantragt wird.
Live-Bonus 2.000 USD (90/10) nach 4.000 USD Live-Gewinn und 20 Handelstagen. Statt Live ist ein Cash-out möglich („50% of the live starting balance“; unklar bei Start 0 USD).
Keine Wahl innerhalb von 24 h → automatisch Live. Live-Flatzeit: 16:45 EST (Tradovate) bzw. 16:15 EST (Rithmic), kein Swing (11404729).

### Preise – nur Hinweis, kein Beleg

Offiziell **nicht veröffentlicht** (Hilfeartikel ohne Beträge, lucidtrading.com 403). Drittseiten nennen schwankende
Listenpreise: Flex 50K etwa 115–150 USD (z. B. saveonpropfirms.com: „146 → 115 seit 28.09.“; pipback.com 126 mit DLL On),
Pro 50K etwa 185 USD (damnpropfirms.com). Diese Werte sind **nicht** belegt und gehören nicht in Profile.

## 6. Szenarien, die wegen Widerspruch oder Unklarheit getrennt gerechnet werden sollten

| ID | Produkt | Grund | Varianten (Parameter) |
|---|---|---|---|
| S1 | Flex Funded | Basis „50 % of Profit“ | **S1-A gesamt**: `payout = min(2000, 0.5 × (balance − 50000))`, nur wenn ≥ 500 (Repo-Standard). **S1-B Zyklus**: `payout = min(2000, 0.5 × Gewinn seit letzter genehmigter Auszahlung)`, ≥ 500. *(S1-C „50 % of account balance“ = immer 2.000: nur als obere Schranke. Nicht plausibel, weil die Auszahlung den Stand unter die MLL 50.100 drücken kann.)* |
| S2 | Flex Eval, Pro Eval | Bestehen intraday vs. EOD | **S2-EOD**: Prüfung am Tagesschluss (Repo). **S2-RT**: bestanden beim ersten realisierten Stand ≥ 53.000, an dem Consistency (Flex) erfüllt ist. Spätere Trades des Tages zählen nicht mehr für die Eval, das Funded-Konto startet am nächsten Handelstag |
| S3 | Flex Eval | Consistency-Option | **S3-40**: `consistencyPct 0.40`, faktisch ≥ 3 Tage. **S3-50**: `consistencyPct 0.50`, ≥ 2 Tage. **S3-50c**: 0.52 (Cushion-Faktor 1,04 nur aus der Beispieltabelle abgeleitet → nur als Sensitivität) |
| S4 | Flex Eval+Funded | DLL-Betrag nicht veröffentlicht | **S4-off**: keine DLL (dann keine On-Demand-Payouts). **S4-1200**: DLL 1.200 Soft Breach in beiden Phasen (Nutzerkonfiguration bzw. Pro-Wert als Stellvertreter, kein offizieller Flex-Wert) |
| S5 | Pro Funded | Payout Caps | **S5-cap**: `payoutCaps [2000, 2500]`, `payout = min(cap, balance − 52100)`, ≥ 500 (Repo). **S5-nocap**: `payout = balance − 52100`, ≥ 500 („No simulated payout caps“) |
| S6 | Pro Funded | Consistency-Nenner | **S6-Zyklus**: größter Tag im Zyklus ≤ 0,40 × Zyklusgewinn (Repo). **S6-Konto**: größter Tag im Zyklus ≤ 0,40 × (balance − 50000) |
| S7 | Pro Funded | LucidScale-DLL-Basis | **S7-a**: nach erstem EOD > 52.100 gilt `DLL = 0.60 × max(EOD − 50000)` (≥ 1.260; Repo). **S7-b**: `DLL = 0.60 × max(EOD − 52100)`, ohne Untergrenze (kann bei Aktivierung bis etwa 0 fallen; strenge Lesart „replaced“). **S7-c**: „Peak EOD Balance“ wörtlich = 0,60 × ~52.100 ≈ 31.000 → faktisch **keine DLL** über 52.100 (die MLL bindet zuerst) |
| S8 | Pro Funded | Anzahl Auszahlungen | **S8-5**: Ende nach der 5. Auszahlung („Live, nicht simuliert“, wie Flex). **S8-unbegrenzt**: `maxPayouts 99` (Repo) |
| S9 | Flex, Pro | Sessionende | **S9-1645**: flat 16:45 EST (Auto-Close ohne Breach). **S9-1545**: Session endet 15:45 ET (für Tages-PnL-, DLL- und On-Demand-Zuordnung). Nur nötig, wenn eine Strategie nach 15:45 ET handelt |
| S10 | Flex, Pro Funded | On-Demand-Payout | **S10-EOD**: nur Auszahlung am Tagesende (Repo). **S10-ID** erst rechnen, wenn Lucid die Betragsregel veröffentlicht (derzeit nicht modellierbar ohne Erfindung) |
| S11 | alle | Inaktivität | **S11-ein**: Konto gilt als verloren, wenn 30 Kalendertage kein Trade mit \|PnL\| ≥ 1 USD stattfindet. **S11-aus**: wie bisher |
| S12 | Flex, Pro | Lock-Grenze | **S12-gt**: Lock bei EOD > 52.100 (offiziell). **S12-ge**: ≥ 52.100 (Repo). Unterschied nur bei exakt 52.100,00 |
