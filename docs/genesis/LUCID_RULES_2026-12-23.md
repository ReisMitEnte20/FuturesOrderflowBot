# Lucid Trading – Regelstand 50K (LucidFlex / LucidPro, Evaluation / Funded)

**Abrufdatum aller Quellen: 2026-12-23.** Nur gelesen: kein Login, kein Kauf, keine Kontaktaufnahme, keine Kontoaktion.
Methode: offizielle Intercom-Hilfeartikel auf `support.lucidtrading.com` mit einem zusammenfassenden Abrufwerkzeug gelesen
(Zitate kurz und nahezu wörtlich, keine Komplettkopien). `https://lucidtrading.com/` (Preisseite) antwortete am
2026-12-23 erneut mit **HTTP 403**. Sie wurde nicht umgangen, deshalb gibt es **keinen offiziellen Preis**. Drittseiten sind
nur für Preise genannt und als **INOFFIZIELL** markiert.

Vorgänger-Erhebung im Repo: `research/alpha4/prop/lucid_rules.json` (Abruf 2026-12-15). Dieses Dokument prüft sie erneut,
ändert sie aber nicht.

**Statusbegriffe:**
- **OFFIZIELL**: auf einer offiziellen Lucid-Hilfeseite belegt.
- **ABGELEITET**: folgt rechnerisch aus offiziellen Angaben, steht aber nicht wörtlich da.
- **KONFLIKT**: zwei offizielle Aussagen widersprechen sich. Beide stehen als Szenarien in Abschnitt 3.
- **NICHT BELEGT**: offiziell nicht veröffentlicht.
- **INOFFIZIELL**: nur auf einer Drittseite.

**Seitendatum:** das Datum neben „Written by …“ im Intercom-Artikel. Ob es die Erstellung oder die letzte Änderung meint,
zeigt die Seite nicht. Ein Seitendatum ist **kein** erklärtes Gültigkeitsdatum. Auf keiner Seite steht „gültig ab/bis“.

---

## 0. Quellen (alle abgerufen 2026-12-23)

| ID | Titel | URL | Seitendatum |
|---|---|---|---|
| F-EVAL | LucidFlex Evaluation Account | https://support.lucidtrading.com/en/articles/12945790-lucidflex-evaluation-account | 19.10.2026 |
| F-FUND | LucidFlex Funded Account | https://support.lucidtrading.com/en/articles/12945795-lucidflex-funded-account | 13.10.2026 |
| F-PAY | LucidFlex Payouts | https://support.lucidtrading.com/en/articles/12945796-lucidflex-payouts | 28.07.2026 |
| F-CONS | LucidFlex Consistency Percentage | https://support.lucidtrading.com/en/articles/12945805-lucidflex-consistency-percentage | 19.10.2026 |
| F-SCAL | LucidFlex Scaling Plan | https://support.lucidtrading.com/en/articles/12945808-lucidflex-scaling-plan | 06.05.2026 |
| F-DD | LucidFlex Drawdown | https://support.lucidtrading.com/en/articles/12945815-lucidflex-drawdown | 26.08.2026 |
| F-CUST | LucidFlex Customization | https://support.lucidtrading.com/en/articles/16226050-lucidflex-customization | 20.10.2026 |
| F-LEG | LucidFlex Live (Legacy) | https://support.lucidtrading.com/en/articles/13424914-lucidflex-live-legacy | 26.08.2026 |
| P-EVAL | LucidPro Evaluation Account | https://support.lucidtrading.com/en/articles/12890029-lucidpro-evaluation-account | 26.08.2026 |
| P-FUND | LucidPro Funded Account | https://support.lucidtrading.com/en/articles/12890069-lucidpro-funded-account | 26.08.2026 |
| P-PAY | LucidPro Payouts | https://support.lucidtrading.com/en/articles/12890092-lucidpro-payouts | 21.10.2026 |
| P-CONS | LucidPro Consistency Percentage | https://support.lucidtrading.com/en/articles/12890109-lucidpro-consistency-percentage | 26.08.2026 |
| P-DLL | LucidPro Daily Loss Limit | https://support.lucidtrading.com/en/articles/12890122-lucidpro-daily-loss-limit | 26.07.2026 |
| P-DD | LucidPro Drawdown | https://support.lucidtrading.com/en/articles/12890136-lucidpro-drawdown | 26.08.2026 |
| P-CUST | LucidPro Customization | https://support.lucidtrading.com/en/articles/16226068-lucidpro-customization | 17.11.2026 |
| LIVE-NEW | New Live Structure | https://support.lucidtrading.com/en/articles/16558826-new-live-structure | ohne Datum, „Updated over a week ago“ (am 15.12. „Updated today“) |
| LIVE-SCAL | Live Scaling Plan | https://support.lucidtrading.com/en/articles/15245873-live-scaling-plan | 04.10.2026 |
| R-OTHER | Other Trading Activities | https://support.lucidtrading.com/en/articles/11404728-other-trading-activities | 16.11.2026 |
| R-TIMES | Allowed Trading Times | https://support.lucidtrading.com/en/articles/11404729-allowed-trading-times | 26.08.2026 |
| R-HEDGE | Prohibited: Hedging | https://support.lucidtrading.com/en/articles/11404734-prohibited-hedging | 16.11.2026 |
| R-MICRO | Prohibited: Microscalping | https://support.lucidtrading.com/en/articles/11404742-prohibited-microscalping | 26.08.2026 |
| R-HFT | Prohibited: High Frequency Trading | https://support.lucidtrading.com/en/articles/11404736-prohibited-high-frequency-trading | 26.08.2026 |
| R-INTEG | Trade with Integrity | https://support.lucidtrading.com/en/articles/11404732-trade-with-integrity | 26.08.2026 |
| R-INACT | Inactivity Policy | https://support.lucidtrading.com/en/articles/11404632-inactivity-policy | 26.08.2026 |
| FEE | Simulated Account Fees | https://support.lucidtrading.com/en/articles/11404620-simulated-account-fees | 26.08.2026 |
| COMM | Approved Products and Commissions | https://support.lucidtrading.com/en/articles/11508978-approved-products-and-commissions | 26.08.2026 |
| MAXACC | Maximum Number of Accounts | https://support.lucidtrading.com/en/articles/11404617-maximum-number-of-accounts | 26.08.2026 |
| U-SOPF | **INOFFIZIELL**: saveonpropfirms.com „Lucid Trading Accounts, Prices and Fees (Dec 2026)“ | https://saveonpropfirms.com/prop-firms/lucid-trading/accounts | Titel „Dec 2026“, kein Tagesdatum |
| U-SEARCH | **INOFFIZIELL**: Suchtreffer-Auszüge (pipback, proptradingvibes, eltraderfinanciado, propfirmmatch [403]) | siehe Abschnitt 3, Q10 | unbekannt / widersprüchlich |

**Stand der Sammlungen am 2026-12-23:** LucidFlex hat 8 Artikel, LucidPro hat 8 Artikel, „Rules and Guidelines“ hat 8 Artikel.
Seit dem 15.12. ist kein neuer Flex- oder Pro-Artikel dazugekommen.

**Neu sichtbare Seitendaten gegenüber dem Abruf vom 15.12.:**

| Artikel | Am 15.12. | Am 23.12. |
|---|---|---|
| R-OTHER | „über einen Monat alt“ | 16.11.2026 |
| R-HEDGE | „über einen Monat alt“ | 16.11.2026 |
| P-CUST | „über einen Monat alt“ | 17.11.2026 |

Ob sich der Inhalt dieser Artikel geändert hat oder nur die Datumsanzeige, lässt sich nicht feststellen. Inhaltlich ist neu
oder jetzt ausdrücklich formuliert:
- **Hedging (R-HEDGE):** „Going long and short the same contract is prohibited in the same account or in separate accounts.“
  Neue Folge: Konten mit Hedging-Verstoß sind von On-Demand-Auszahlungen und „Intraday account upgrades“ ausgeschlossen.
- **Neue Live-Struktur (LIVE-NEW):** Die Cash-out-Wahl muss binnen 24 h fallen. Nicht berechtigte Funded-Konten bekommen die
  Eval-Gebühr erstattet, wenn mindestens 50 % des Drawdowns übrig sind. Haushaltsregel: Handelt ein Mitglied live, darf der
  Rest des Haushalts keine Sim-Konten handeln. Nach einem verlorenen Live-Konto gilt eine Sperre von 2 Wochen.

---

## 1. Regeltabellen je Kontotyp (Kontogröße 50K)

### 1.1 LucidFlex 50K – Evaluation

| Regel | Wert | Status | Quelle | Auslegungsgrenzen |
|---|---|---|---|---|
| Startstand | 50.000 USD | OFFIZIELL (Kontogröße) | F-EVAL | – |
| Gewinnziel | 3.000 USD | OFFIZIELL | F-EVAL | Nicht gesagt wird, ob realisiert oder inkl. offener Position. Bestehen ist „Real-time activation … within 5-30 minutes of hitting profit target“ |
| Max Loss Limit (MLL) | 2.000 USD | OFFIZIELL | F-EVAL, F-DD | F-EVAL nennt keinen Typ, der Typ steht in F-DD |
| Trailing-Typ | EOD: „At the end of each trading session, the system calculates the account's highest closing balance“ | OFFIZIELL | F-DD | Intraday-Trailing wird nicht erwähnt |
| Wie es trailt | „The MLL rises with your closing balance until it reaches the trail“. Start-MLL 48.000 = 50.000 − 2.000 | Start-MLL ABGELEITET | F-DD | – |
| Lock | Initial Trail Balance 52.100, Locked MLL 50.100. „Once your account exceeds the Initial Trail Balance, the MLL locks“ | OFFIZIELL | F-DD | „exceeds“ heißt strikt größer. An der Grenze 52.100 ändert das an der MLL nichts |
| Offene (unrealisierte) Verluste | nicht geregelt. Breach: „If your account balance reached the MLL“ | NICHT BELEGT | F-DD | „account balance“ ist nicht als Equity inkl. offener PnL definiert. Konservativ: offen zählt |
| Daily Loss Limit | optional (On/Off beim Kauf), Soft Breach („locked out until the next trading session“), gilt in Eval und Funded. **Betrag für Flex offiziell nicht genannt** | Option OFFIZIELL, Betrag NICHT BELEGT (inoffiziell 1.200 „soft“, U-SOPF) | F-EVAL, F-CUST | Bezugsgröße (Tagesstart, realisiert oder offen) und Reset-Zeit nicht genannt |
| Consistency | Standard 40 %, Add-on 50 % gegen Aufpreis. „Largest Single Day Profit / Account Profit“. Bei Überschreitung wird einfach weitergehandelt | OFFIZIELL | F-CONS, F-CUST | Das 50-%-Add-on hat einen „small cushion“. Beispiel 50K: 1.560 statt 1.500, „not a fixed dollar amount“. Formel nicht veröffentlicht |
| Mindesthandelstage | keine eigene Regel. „Pass in as few as 3 days with 40% … or 2 days with the 50% … add-on“ | ABGELEITET aus der Consistency | F-EVAL | – |
| Max. Kontrakte | 4 Mini oder 40 Micro, **kein Scaling in der Eval** | OFFIZIELL | F-EVAL, F-SCAL | 1 Mini = 10 Micro steht nur als Tabellen-Äquivalenz da. Mischregel (z. B. 2 NQ + 20 MNQ) nicht ausdrücklich |
| MNQ/NQ-Äquivalenz | 1 NQ ≙ 10 MNQ (Größenlimit). Kommission je Seite: MNQ 0,50, NQ 1,75 USD | OFFIZIELL (Tabelle bzw. COMM) | F-SCAL, COMM | 10 MNQ kosten 5,00 USD je Seite gegenüber 1,75 USD für 1 NQ |
| News | erlaubt auf Flex | OFFIZIELL | R-OTHER (16.11.2026) | Hard Breach nur auf LucidDaily |
| Overnight/Wochenende | alle Positionen bis 16:45 EST Mo–Fr schließen, sonst Auto-Close. „does not result in a failed account“. Wiederbeginn 18:00 EST So–Do. An Feiertagen vor dem verkürzten Schluss flat | OFFIZIELL | R-TIMES | Kein Halten über Nacht oder Wochenende. Konflikt 16:45 EST gegenüber Session „6:00 PM to 3:45 PM ET“ (F-CUST), siehe Q8 |
| Zeitlimit | keins („take as long as you need“), aber Inaktivitätsregel | OFFIZIELL | F-EVAL, R-INACT | – |
| Inaktivität | 30 Kalendertage ohne Trade mit ≥ 1 USD Netto-PnL: Konto gilt als „deemed abandoned“ und wird gelöscht. Gebrochene Konten werden nach 30 Tagen gelöscht, falls kein Reset | OFFIZIELL | R-INACT | Zählweise am Grenztag nicht definiert |
| Evaluationspreis | „One-time fee, no monthly rebilling“, **kein Betrag**. DLL On ist günstiger, das 50-%-Add-on kostet „small fee“ | Betrag NICHT BELEGT | F-EVAL, F-CUST, FEE | INOFFIZIELL (U-SOPF, Dez. 2026): Listenpreis DLL Off 177, DLL On 127 USD. Andere Drittseiten: 115–177 USD |
| Resetpreis | kostenpflichtig, „not automatic or free“, **kein Betrag** | Betrag NICHT BELEGT | FEE | INOFFIZIELL (U-SOPF): 123 (Off) / 88 (On), laut Seite „all-in with code“ |
| Aktivierungsgebühr | 0 („No activation fees to upgrade to funded account“) | OFFIZIELL | F-EVAL, FEE | – |
| Verbotene Strategien | Microscalping (> 50 % der Gewinne aus Trades ≤ 5 s), HFT (ohne Schwelle), Hedging über Konten und gleicher Kontrakt long/short, Ausnutzung von Sim-/Latenzfehlern | OFFIZIELL | R-MICRO, R-HFT, R-HEDGE, R-INTEG | Erlaubt sind Bots, Trade-Copier, DCA und Flipping (R-OTHER). Martingale „strongly discouraged“ |

### 1.2 LucidPro 50K – Evaluation

| Regel | Wert | Status | Quelle | Auslegungsgrenzen |
|---|---|---|---|---|
| Startstand | 50.000 USD | OFFIZIELL | P-EVAL | – |
| Gewinnziel | 3.000 USD. „Pass the evaluation in one trading day“ möglich. Real-time-Aktivierung 5–30 min | OFFIZIELL | P-EVAL | Realisiert oder offen nicht genannt |
| MLL | 2.000 USD | OFFIZIELL | P-EVAL, P-DD | – |
| Trailing-Typ | EOD, höchster Schlussstand, wie Flex | OFFIZIELL | P-DD | – |
| Lock | Trail 52.100, Locked 50.100, „exceeds“ | OFFIZIELL | P-DD | – |
| Offene Verluste | nicht geregelt | NICHT BELEGT | P-DD | wie Flex |
| Daily Loss Limit | 1.200 USD, Soft Breach. Laut P-CUST optional (On/Off) | OFFIZIELL | P-EVAL, P-DLL, P-CUST | P-EVAL nennt 1.200 ohne „optional“, P-CUST nennt On/Off. Kein Widerspruch: On = 1.200. Bezugsgröße und Reset-Zeit nicht genannt |
| Consistency | **keine in der Evaluation**. „applies only during the funded account stage“ | OFFIZIELL | P-CONS | – |
| Mindesthandelstage | keine, Bestehen an 1 Tag möglich | OFFIZIELL | P-EVAL | – |
| Max. Kontrakte | 4 Mini oder 40 Micro, kein Scaling | OFFIZIELL | P-EVAL | – |
| News | erlaubt | OFFIZIELL | R-OTHER | – |
| Overnight/Wochenende | wie Flex: 16:45 EST Auto-Close, kein Fail | OFFIZIELL | R-TIMES | wie Flex |
| Zeitlimit | keins | OFFIZIELL | P-EVAL | Inaktivität 30 Tage |
| Evaluationspreis | Einmalgebühr, **kein Betrag**. DLL On ist günstiger | Betrag NICHT BELEGT | P-EVAL, P-CUST, FEE | INOFFIZIELL (U-SOPF, Dez. 2026): DLL Off 223, DLL On 180 USD. Andere Suchtreffer: 172–215 USD (widersprüchlich) |
| Resetpreis | kostenpflichtig, kein Betrag | NICHT BELEGT | FEE | INOFFIZIELL (U-SOPF): 156 (Off) / 126 (On). Ein Suchtreffer: Reset 140 auf 150 erhöht |
| Aktivierungsgebühr | 0 | OFFIZIELL | P-EVAL, FEE | – |
| Verbotene Strategien | wie Flex | OFFIZIELL | R-* | – |

### 1.3 LucidFlex 50K – Funded

| Regel | Wert | Status | Quelle | Auslegungsgrenzen |
|---|---|---|---|---|
| Startstand | neues Konto, 50.000 (implizit). MLL 48.000 | ABGELEITET | F-FUND, F-DD | Der Startstand ist nur über die Kontogröße impliziert |
| Gewinnziel | keins | OFFIZIELL | F-FUND | – |
| MLL / Trailing | 2.000 USD, „EOD trailing drawdown“, Trail 52.100, Lock 50.100 | OFFIZIELL | F-FUND, F-DD | – |
| MLL nach Auszahlung | „Once you request a payout from LucidFlex, your MLL automatically adjusts to the Locked MLL Balance“, also 50.100 | OFFIZIELL | F-DD | Gilt schon beim **Antrag**. Bei Stand unter 52.100 schrumpft der Abstand zur MLL dadurch stark |
| Offene Verluste | nicht geregelt | NICHT BELEGT | – | – |
| Daily Loss Limit | gilt, wenn beim Kauf On gewählt. Soft Breach. Betrag nicht genannt | Betrag NICHT BELEGT | F-FUND, F-CUST | inoffiziell 1.200 |
| Consistency | **keine** („There is no Consistency Percentage on LucidFlex funded accounts“) | OFFIZIELL | F-FUND, F-CUST | – |
| Scaling-Plan | Simulierter Gewinn 0–999: 2/20. 1.000–1.999: 3/30. 2.000–2.999: 4/40. Ab 3.000 für 50K „nicht gelistet“ | OFFIZIELL | F-SCAL | Stufe ab 3.000 ist ABGELEITET (bleibt 4/40), Stufe bei negativem Gewinn ABGELEITET (2/20). Update „at the end of each session“. Auszahlungen senken die Stufe. Absichtliches Umgehen: „profit being wiped for the day“ |
| Max. Kontrakte | 4 Mini / 40 Micro, gemäß Scaling | OFFIZIELL | F-FUND, F-SCAL | – |
| Gewinnaufteilung | 90/10 | OFFIZIELL | F-FUND, F-PAY | – |
| Puffer | keiner („no buffer balance“) | OFFIZIELL | F-FUND, F-PAY | Ein Antrag kann abgelehnt werden, wenn ein Trade vor der Bearbeitung den Stand „below the required amount“ drückt. Betrag undefiniert |
| Auszahlungsberechtigung | 5 Tage mit ≥ 150 USD Gewinn je Zyklus **und** positives Zyklus-Netto („even just $1“) | OFFIZIELL | F-PAY | Netto oder brutto nach Kommission nicht genannt |
| Min. Auszahlung | 500 USD | OFFIZIELL | F-PAY | – |
| Max. Auszahlung | Tabelle: „50% of Profit up to $2,000“. Fließtext: „50% of their account balance up to a maximum“ | **KONFLIKT** (Q1) | F-PAY | „Profit“ ist undefiniert (Gesamt- oder Zyklusgewinn) |
| Caps steigen? | nein: „the maximums here do not scale up with more payouts“ | OFFIZIELL | F-PAY | – |
| Anzahl Auszahlungen | „up to 5 payouts … after which they will be moved live“ | OFFIZIELL | F-PAY, LIVE-NEW | Konten gekauft oder resettet bis 27.02.2026: 6 Auszahlungen (F-LEG). Live ist Ermessen (Q6) |
| Reset nach Auszahlung | „The minimum profit on trading days reset and must be earned again after every approved payout“ | OFFIZIELL | F-PAY | Reset des Zyklus-Netto ABGELEITET |
| Zeitpunkt | kein festes Fenster. Abzug „within a few minutes“, Gutschrift „within 2 business days“. Antrag endgültig | OFFIZIELL | F-PAY | – |
| On-Demand-Intraday-Auszahlung | nur mit DLL On. Aus Gewinn der Session (18:00–15:45 ET), danach Handelspause bis Tagesende. Nicht bei Hedging-Verstoß | OFFIZIELL, Betragsformel NICHT BELEGT | F-CUST, R-HEDGE | Verhältnis zur 5-Tage-Regel nicht genannt |
| Übergang Live | Review-Pool nach Payout 5. „Payout 5 represents the maximum payout level, not a guaranteed minimum“. „All live transitions occur at the discretion of the Lucid risk team“. Jedes Konto braucht ≥ 1 Auszahlung. Bei Live-Übergang werden alle Sim-Konten geschlossen | OFFIZIELL | LIVE-NEW | Ermessen, nicht simulierbar |
| Live 50K (Info) | Start 0, Drawdown 2.000 EOD, keine DLL, keine Consistency, 4/40 mit Live-Scaling (0–1.999,99: 20 Micro, 2.000–3.999: 30, ab 4.000: 40). Tägliche Auszahlungen. MLL lockt bei 100. Bonus 2.000 (90/10) nach 4.000 Live-Gewinn und 20 Tagen. Cash-out 50 % der Live-Startbalance | OFFIZIELL | LIVE-NEW, LIVE-SCAL | Cash-out bei Start 0 ist unklar (Q7) |
| Inaktivität | 30 Kalendertage | OFFIZIELL | R-INACT | – |
| News / Overnight / Verbote | wie Evaluation | OFFIZIELL | R-* | – |

### 1.4 LucidPro 50K – Funded

| Regel | Wert | Status | Quelle | Auslegungsgrenzen |
|---|---|---|---|---|
| Startstand | neues Konto, 50.000 (implizit) | ABGELEITET | P-FUND | – |
| MLL / Trailing | 2.000 USD. EOD, Trail 52.100, Lock 50.100 (P-DD) | OFFIZIELL | P-FUND, P-DD | P-FUND selbst nennt keinen Typ |
| MLL nach Auszahlung | nicht genannt | NICHT BELEGT | P-DD | Praktisch wirkungslos: Eine Auszahlung braucht Stand ≥ 52.600, dann ist die MLL schon gelockt |
| Offene Verluste | nicht geregelt | NICHT BELEGT | – | – |
| DLL fest | 1.200 USD (optional), solange kein Tagesschluss über 52.100 | OFFIZIELL | P-FUND, P-DLL | – |
| DLL LucidScale | P-DLL: „Once the account closes above the Initial Trail Balance, the Fixed DLL is replaced by the LucidScale DLL“, „Highest end-of-day account profit × 60%“, „does not decrease“. Beispiel 4.000 → 2.400. P-FUND: „60% of Peak EOD Balance“ | **KONFLIKT** in der Basis (Q4) | P-DLL, P-FUND | Wirkung von Auszahlungen nicht genannt |
| Consistency | 40 % (Konten bis 28.11.2025 15:00 EST: 35 %). Reset nach jeder Auszahlung. P-PAY: „no more than 40% of your total profit during the payout cycle“. P-CONS: „Largest Single Day Profit / Account Profit“ | **KONFLIKT** im Nenner (Q3) | P-PAY, P-CONS | Im 1. Zyklus identisch |
| Scaling | keins, 4/40 sofort | OFFIZIELL | P-FUND | – |
| Gewinnaufteilung | 90/10. Legacy (vor 28.11.2025 15:00 EST): 100 % auf die ersten 10.000 | OFFIZIELL | P-PAY | – |
| Puffer | 52.100 (= Initial MLL + 100). Nicht aus dem Puffer auszahlbar | OFFIZIELL | P-PAY | – |
| Mindestgewinn je Zyklus | 500 USD. „profit goal resets after each payout“ | OFFIZIELL | P-PAY | – |
| Min. Auszahlung | 500 USD (Stand ≥ 52.600) | OFFIZIELL | P-PAY | – |
| Max. Auszahlung | P-PAY: Payout 1 bis 2.000 (Stand 54.100), Payout 2+ bis 2.500 (Stand 54.600). P-FUND: „No simulated payout caps“ | **KONFLIKT** (Q2) | P-PAY, P-FUND | P-PAY ist jünger (21.10. gegenüber 26.08.) |
| Anzahl Auszahlungen | P-PAY: nicht genannt. LIVE-NEW: Payout 5 = letzte Stufe für „Flex, Pro, or Direct“ | OFFIZIELL (LIVE-NEW) | LIVE-NEW | Konten bis 27.02.2026: 6. Auszahlung (Pro Live Legacy, Artikel 13432107, am 23.12. nicht neu abgerufen) |
| Reset nach Auszahlung | „These conditions reset after every approved payout“ (Mindestgewinn, Consistency, Schwellen) | OFFIZIELL | P-PAY | – |
| Zeitpunkt | wie Flex (kein Fenster, ≤ 2 Werktage). Fällt der Stand vor der Genehmigung in den Puffer, kann der Antrag abgelehnt werden | OFFIZIELL | P-PAY | – |
| On-Demand-Intraday-Auszahlung | nur DLL On, wie Flex | OFFIZIELL, Betrag NICHT BELEGT | P-CUST (17.11.2026) | – |
| Übergang Live / Inaktivität / Verbote | wie Flex Funded | OFFIZIELL | LIVE-NEW, R-* | – |

---

## 2. Abweichungen: offizieller Stand gegenüber Repo-Annahmen

Geprüft wurden (nur gelesen):
- `config/propfirms/lucidflex-50k.json` (FROZEN)
- `config/propfirms/lucidpro-50k.json`
- `config/propfirms/lucid-forward.json` (FROZEN)
- `config/propfirms/lucid-money.json`
- `src/TradingBot.Backtesting/PropFirm/LucidTraderEngine.cs` (FROZEN)
- `src/TradingBot.Backtesting/PropFirm/LucidFlexSimulator.cs`
- `research/alpha4/prop/sim.py`
- `research/alpha4/prop/lucid_rules.json`
- `docs/PROP_READINESS_GATES.md`

FROZEN-Dateien wurden **nicht** geändert. „Wirkung“ ist eine qualitative Einschätzung, nicht gemessen.

| # | Ort (Datei:Zeile / Feld) | Repo-Annahme | Offizieller Stand 2026-12-23 | Wirkung |
|---|---|---|---|---|
| A1 | `config/propfirms/lucidpro-50k.json:21` `maxPayouts: 99`, wirkt über `LucidTraderEngine.cs:479` | Pro ohne Auszahlungsgrenze | LIVE-NEW: Payout 5 ist die letzte Sim-Stufe auch für Pro. P-PAY schweigt dazu | Pro-Cashflow über 5 Auszahlungen hinaus überschätzt. Bei kurzen Horizonten selten wirksam |
| A2 | `config/propfirms/lucidpro-50k.json:5` (`note`: „Anzahl Auszahlungen bis Live nicht dokumentiert“) | – | in LIVE-NEW dokumentiert (Payout 5) | nur die Notiz ist veraltet |
| A3 | `config/propfirms/lucidpro-50k.json:30` `payoutCaps [2000, 2500]`, `LucidTraderEngine.cs:445` | Caps aktiv | KONFLIKT P-PAY (Caps) gegen P-FUND („No simulated payout caps“) | Ohne Caps fehlt eine Variante. Repo = strengere Lesart. Q2 |
| A4 | `config/propfirms/lucidpro-50k.json:12` `consistencyPct 0.40`, `LucidTraderEngine.cs:448` (Nenner `cycleNet`) | Nenner = Zyklusgewinn | KONFLIKT P-PAY (Zyklus) gegen P-CONS („Account Profit“) | Ab der 2. Auszahlung erlaubt die Account-Lesart frühere Auszahlungen. Repo = strengere Lesart. Q3 |
| A5 | `config/propfirms/lucidpro-50k.json:27` `scaleDllPct 0.60`, `LucidTraderEngine.cs:164-165` | Aktiv bei `HighEod >= 52100`. DLL = max(1.200; 0,6 × (HighEod − 50.000)). Peak über Auszahlungen hinweg | P-DLL: „closes above“ (>). Basis „Highest end-of-day account profit“. P-FUND: „60% of Peak EOD Balance“. Wirkung von Auszahlungen nicht genannt | `>=` statt `>` ist nur bei exakt 52.100 wirksam. Die Basis ist undefiniert. Untergrenze 1.200 ist eine Repo-Annahme (nach Aktivierung ohnehin ≥ 1.260). Q4 |
| A6 | `config/propfirms/lucidflex-50k.json:10` `dailyLossLimit 1200` (+ `:11` `dailyLossInFunded true`) | Flex-DLL 1.200 an, Eval und Funded | Option On/Off ist offiziell. **Betrag für Flex nicht auf den offiziellen Seiten**, nur INOFFIZIELL 1.200 „soft“ | Wert bleibt Nutzerannahme. Die Notiz in `:5` sagt das korrekt. Variante „Off“ fehlt in dieser Konfiguration |
| A7 | `config/propfirms/lucidflex-50k.json:12-13` `consistencyPct 0.40`, `minTradingDays 3` | 40 %, mindestens 3 Tage | 40 % Standard, 50-%-Add-on mit Cushion. Keine Mindesttage-Regel | Mit 40 % ist `minTradingDays 3` nicht bindend (mathematisch ≥ 3 Gewinntage). Die Add-on-Variante (2 Tage) fehlt |
| A8 | `config/propfirms/lucidflex-50k.json:19-20` `maxPayoutPct 0.50`, `maxPayout 2000`; `LucidFlexSimulator.cs:192` (nur Gesamtgewinn); `LucidTraderEngine.cs:452` (total/cycle); `sim.py:60` | Basis = Gesamtgewinn (Standard) | KONFLIKT F-PAY: Tabelle „50% of Profit“, Fließtext „50% of their account balance“ | Ab der 2. Auszahlung große Unterschiede (Beispiel unten: 1.500 / 500 / 2.000). Q1 |
| A9 | `LucidTraderEngine.cs:94`, `LucidFlexSimulator.cs:79`, `research/alpha4/prop/sim.py:145` (Lock bei `>=`) | Lock bei Schluss ≥ 52.100 | „exceeds“ (>) | an der MLL ohne Wirkung, vernachlässigbar |
| A10 | `LucidFlexSimulator.cs:162` (Bestehen nur am Tagesende) | Prüfung am Tagesschluss | Real-time-Aktivierung (F-EVAL, P-EVAL) | nur im Altsimulator. `LucidTraderEngine.cs:363` prüft nach jedem Trade |
| A11 | nicht modelliert (`LucidTraderEngine.cs`, `LucidFlexSimulator.cs`, `sim.py`) | – | Inaktivität: 30 Kalendertage ohne Trade mit ≥ 1 USD → Konto gelöscht | Strategien mit seltenen Signalen können Konten verlieren. Bisher unberücksichtigt |
| A12 | nicht modelliert | – | Bei Live-Übergang werden alle Sim-Konten geschlossen. Live-Übergang nach Ermessen. Haushaltsgrenze 5 Funded | Mehrkonten-Cashflow ist nach oben unsicher |
| A13 | `docs/PROP_READINESS_GATES.md:44` (R4: flat 15:40 ET „vor Lucid 15:45/16:45“) | konservativ | R-TIMES 16:45 EST gegen Session 18:00–15:45 ET (F-CUST, P-CUST) | konsistent, weil konservativ. Der offizielle Widerspruch bleibt (Q8) |
| A14 | `research/alpha4/prop/lucid_rules.json:158` (`common.hedging`: „innerhalb eines Kontos Mini/Micro gegenläufig erlaubt“) | Gegenläufig im selben Konto erlaubt | R-HEDGE (16.11.2026): „Going long and short the same contract is prohibited in the same account or in separate accounts“. „Trading the same contract as a mini and a micro is allowed in the same account“ | Die Repo-Auslegung „gegenläufig“ ist nicht gedeckt. Für Ein-Positions-Strategien irrelevant |
| A15 | `config/propfirms/lucid-money.json:6` `evalPriceUsd: null`; `research/alpha4/experiments/cashflow.py:55` hypothetische Preise 0–250 | kein offizieller Preis | weiterhin kein offizieller Preis (lucidtrading.com 403) | korrekt. Inoffizielle Dezemberwerte in Abschnitt 3 (Q10) |
| A16 | Pro Funded: `LucidTraderEngine.cs:469` setzt `Locked = true` auch für Pro | MLL nach Auszahlung gelockt | für Pro nicht genannt | praktisch wirkungslos (siehe 1.4) |
| A17 | MLL gegen offene Verluste: `LtOpenLoss` (`LucidTraderEngine.cs:35, 243-248`), `sim.py` (MAE gegen MLL) | Varianten vorhanden | offiziell nicht geregelt | kein Widerspruch. Konservativ „offen zählt“ beibehalten |

**Übereinstimmungen (keine Abweichung):**
- Flex und Pro: Startstand 50.000, Ziel 3.000, MLL 2.000 EOD, Lock-Offset 100 (52.100 / 50.100).
- Flex Funded: Scaling 20/30/40 (`lucidflex-50k.json:22-26`), 5 Tage × 150 USD, Minimum 500, 90/10, maximal 5 Auszahlungen, MLL nach Auszahlung 50.100.
- Pro: keine Eval-Consistency (`lucidpro-50k.json:26`), 1 Mindesttag, 40 Micro ohne Scaling, Puffer 52.100, Mindestgewinn je Zyklus 500, DLL 1.200.
- Kommission MNQ 0,50 je Seite (COMM).
- `lucid-forward.json`: keine Regelwerte außer dem Hash auf `lucidflex-50k.json`, also nicht betroffen.

---

## 3. Offene Fragen und Mehrdeutigkeiten (Szenarien)

Regel: Es wird **nie** stillschweigend die günstigere Lesart gewählt. Ein Simulator sollte jede Variante getrennt rechnen.
„Primär“ ist jeweils die strengere Variante.

**Q1 – Flex-Maximalauszahlung: Basis von „50 %“** (F-PAY, Konflikt im selben Artikel)

| Variante | Basis | Status |
|---|---|---|
| S1a „total“ | 0,5 × (Stand − 50.000), Cap 2.000 | Tabelle, Repo-Standard |
| S1b „cycle“ | 0,5 × min(Stand − 50.000, Gewinn seit letzter Auszahlung), Cap 2.000 | Tabelle, „Profit“ als Zyklusgewinn gelesen |
| S1c „balance“ | 0,5 × Stand, also immer 2.000 | Fließtext. Nur obere Schranke, kann den Stand unter die MLL drücken |

Beispiel: Auszahlung 1 bei 54.000 (2.000, danach 52.000). Zyklus 2 bringt 5 × 200 USD, Stand 53.000.

| Variante | Auszahlung 2 | Stand danach |
|---|---|---|
| S1a | 1.500 | 51.500 |
| S1b | 500 | 52.500 |
| S1c | 2.000 | 51.000 |

Primär: S1b (streng), dazu S1a.

**Q2 – Pro-Auszahlungs-Caps** (P-PAY gegen P-FUND)

| Variante | Regel |
|---|---|
| S2a „cap“ | 2.000 / 2.500 je Auszahlung (P-PAY, jünger, Repo) |
| S2b „nocap“ | alles über 52.100 („No simulated payout caps“) |

Primär: S2a.

**Q3 – Pro-Funded-Consistency: Nenner** (P-PAY gegen P-CONS)

| Variante | Nenner |
|---|---|
| S3a | Zyklusgewinn (Repo) |
| S3b | Kontogewinn seit Start |

Im 1. Zyklus sind beide gleich. Legacy 35 % gilt nur für Konten vor dem 28.11.2025.
Primär: S3a.

**Q4 – Pro-LucidScale-DLL: Basis**

| Variante | Formel | Beispiel: höchster Schluss 54.000 |
|---|---|---|
| S4a | 0,6 × (max EOD − 50.000) (Repo) | 2.400 |
| S4b | 0,6 × (max EOD − 52.100) | 1.140 |
| S4c | 0,6 × max EOD-**Balance** (P-FUND wörtlich) | ≈ 32.400, faktisch keine DLL |
| S4d | wie S4a, aber das Maximum startet nach jeder Auszahlung neu | – |

Aktivierung nur bei Schluss **> 52.100**. Primär: S4a. S4b ist die strengste Variante und sollte als Sensitivität mitlaufen.

**Q5 – Offene (unrealisierte) Verluste gegen MLL und DLL**

Offiziell nicht geregelt. Der Breach-Text sagt „account balance reached the MLL“.

| Variante | Regel |
|---|---|
| S5a „open“ (primär, konservativ) | Intraday-Equity inkl. offener PnL bzw. MAE gegen MLL und DLL |
| S5b „realized“ | nur realisierte PnL |

**Q6 – Anzahl Auszahlungen und Live-Übergang**

| Variante | Regel |
|---|---|
| S6a (primär) | Simulation endet nach Payout 5 |
| S6b | früheres Ende nach Ermessen. Nicht modellierbar, nur als Hinweis |
| S6c | Pro ohne Grenze (Repo `99`). Nur Sensitivität, nicht belegt |

Hinweis zu S6a: Payout 5 ist laut LIVE-NEW „not a guaranteed minimum“. Bei Live-Übergang werden alle Sim-Konten geschlossen.

**Q7 – Live-Cash-out:** „50% of the live starting balance“ bei Live-Startbalance 0 für 50K ist rechnerisch unklar.
Nicht modellieren.

**Q8 – Tagesende**

| Variante | Regel |
|---|---|
| S8a | Auto-Close 16:45 EST (R-TIMES) |
| S8b | Session-Ende 15:45 ET (F-CUST, P-CUST: „6:00 PM to 3:45 PM ET“) |

„EST“ ist im Winter gleich ET, im Sommer ist ET = EDT. Ob „EST“ wörtlich gemeint ist, ist unklar.
Primär: flat vor 15:45 ET (das Repo nutzt 15:40 ET).

**Q9 – Flex-DLL-Betrag**

| Variante | Regel |
|---|---|
| S9a | Off |
| S9b | 1.200 (INOFFIZIELL, U-SOPF) |

Beide rechnen. Die Kaufpreise unterscheiden sich je Variante.

**Q10 – Preise (nur INOFFIZIELL, Dezember 2026, U-SOPF, ohne Tagesdatum)**

| Konto | Listenpreis DLL Off | Listenpreis DLL On | Reset Off / On |
|---|---|---|---|
| Flex 50K | 177 | 127 | 123 / 88 („all-in with code“) |
| Pro 50K | 223 | 180 | 156 / 126 |

- U-SOPF führt dabei „Consistency 50 %“ für die Flex-Eval. Das widerspricht dem offiziellen Standard 40 %. Diese Drittseite
  taugt also **nicht als Regelquelle**.
- Weitere Suchtreffer (U-SEARCH) nennen Flex 50K 115–177 und Pro 50K 172–255,50 USD, untereinander widersprüchlich.
- Im Simulator den Preis als Nutzereingabe führen und mehrere Stufen rechnen.

**Q11 – Flex-50-%-Cushion:** Nicht als Formel veröffentlicht. Das Beispiel 1.500 → 1.560 entspricht Faktor 1,04, „not a
fixed dollar amount“.

| Variante | Grenze |
|---|---|
| S11a | 0,50 |
| S11b | 0,52 (nur Sensitivität) |

**Q12 – Tagesgewinn ≥ 150 (Flex) und Zyklusgewinne:** Netto oder brutto nach Kommission ist nicht genannt.
Konservativ: netto.

**Q13 – Bestehen in Echtzeit:** Unklar ist, ob Trades nach dem Erreichen des Ziels am selben Tag noch zur Eval zählen und ab
wann das Funded-Konto handelbar ist (5–30 min). Annahme: Die Eval endet beim Erreichen des Ziels, Funded startet am nächsten
Handelstag. Das ist konservativ und so im Repo umgesetzt.

**Q14 – Inaktivität:** Die Zählweise am Grenztag ist nicht definiert. Konservativ: Spätestens am 29. Kalendertag nach dem
letzten qualifizierenden Trade muss ein Trade mit |Netto| ≥ 1 USD folgen.

**Q15 – DLL-Bezugsgröße und Reset:** Bezugsgröße (Tagesstartstand, realisiert oder offen) und Reset-Zeitpunkt („next trading
session“, vermutlich 18:00 ET) sind nicht genau definiert. Annahme: Level = Tagesstartstand − DLL, Reset 18:00 ET.

---

## 4. Maschinenlesbare Parameter (für einen Evaluations-Simulator)

`null` heißt offiziell unbekannt. `*_variants` listet Szenarien aus Abschnitt 3. Beträge in USD, Zeiten in America/New_York,
sofern nicht anders angegeben.

```json
{
  "schema": "genesis.lucid_rules/1",
  "retrieved": "2026-12-23",
  "account_size": 50000,
  "official_base_url": "https://support.lucidtrading.com/en/",
  "price_page_reachable": false,
  "common": {
    "micros_per_mini": 10,
    "commission_per_side": {"MNQ": 0.50, "MES": 0.50, "NQ": 1.75, "ES": 1.75},
    "flat_time_variants": [
      {"id": "S8a", "time": "16:45", "tz_label": "EST", "source": "R-TIMES"},
      {"id": "S8b", "time": "15:45", "tz_label": "ET", "source": "F-CUST/P-CUST"}
    ],
    "flat_breach_type": "auto_close_no_fail",
    "overnight_allowed": false,
    "weekend_allowed": false,
    "session_open": "18:00",
    "news_trading_allowed": true,
    "automation_allowed": true,
    "trade_copier_allowed": true,
    "microscalping": {"max_profit_share_from_short_holds": 0.50, "hold_seconds_le": 5, "consequence": "review_warning_then_forfeit"},
    "hft_threshold": null,
    "hedging": "prohibited_across_accounts_incl_correlated; same_contract_long_and_short_prohibited",
    "inactivity_calendar_days": 30,
    "inactivity_min_abs_net_usd": 1,
    "open_pnl_counts_variants": ["open", "realized"],
    "open_pnl_counts_official": null,
    "dll_breach_type": "soft_lockout_until_next_session",
    "dll_reset_time": null,
    "max_funded_accounts_household": 5,
    "max_eval_plus_funded_household": 10,
    "live_transition": {"after_payout_n": 5, "guaranteed": false, "discretionary": true, "min_payouts_per_account": 1, "closes_all_sim_accounts": true}
  },
  "LucidFlex_50K": {
    "evaluation": {
      "start_balance": 50000,
      "profit_target": 3000,
      "pass_timing": "realtime",
      "mll": 2000,
      "trailing": "EOD_highest_close",
      "initial_trail_balance": 52100,
      "locked_mll": 50100,
      "lock_condition": "close_balance > 52100",
      "dll_optional": true,
      "dll_amount": null,
      "dll_amount_variants": [null, 1200],
      "dll_amount_unofficial": 1200,
      "consistency_pct": 0.40,
      "consistency_pct_variants": [0.40, 0.50, 0.52],
      "consistency_formula": "largest_single_day_profit / account_profit <= pct",
      "min_trading_days": null,
      "max_micros": 40,
      "scaling": null,
      "time_limit_days": null,
      "activation_fee": 0,
      "monthly_fee": 0,
      "eval_price_official": null,
      "eval_price_unofficial": {"dll_off": 177, "dll_on": 127, "source": "saveonpropfirms.com Dec 2026"},
      "reset_price_official": null,
      "reset_price_unofficial": {"dll_off": 123, "dll_on": 88, "note": "with discount code", "source": "saveonpropfirms.com Dec 2026"}
    },
    "funded": {
      "start_balance": 50000,
      "mll": 2000,
      "trailing": "EOD_highest_close",
      "initial_trail_balance": 52100,
      "locked_mll": 50100,
      "lock_condition": "close_balance > 52100",
      "mll_locks_on_payout_request": true,
      "dll_optional": true,
      "dll_amount": null,
      "dll_amount_variants": [null, 1200],
      "consistency_pct": null,
      "scaling_micros_by_profit": [
        {"from": null, "to": 999.99, "max_micros": 20},
        {"from": 1000, "to": 1999.99, "max_micros": 30},
        {"from": 2000, "to": null, "max_micros": 40}
      ],
      "scaling_update": "end_of_session",
      "scaling_basis": "balance - 50000 (after payouts)",
      "profit_split": 0.90,
      "payout_buffer_balance": null,
      "payout_qualifying_days": 5,
      "payout_min_day_profit": 150,
      "payout_cycle_net_min_exclusive": 0,
      "payout_min": 500,
      "payout_max_pct": 0.50,
      "payout_max_cap": 2000,
      "payout_cap_increases": false,
      "payout_max_base_variants": ["cycle", "total", "balance"],
      "payout_max_base_official": null,
      "payout_reset_after": ["qualifying_days", "cycle_net"],
      "max_payouts": 5,
      "max_payouts_legacy_pre_2026_02_27": 6,
      "payout_receipt_business_days": 2,
      "on_demand_intraday_payout": {"requires_dll_on": true, "amount_formula": null, "pauses_trading_rest_of_day": true}
    }
  },
  "LucidPro_50K": {
    "evaluation": {
      "start_balance": 50000,
      "profit_target": 3000,
      "pass_timing": "realtime",
      "mll": 2000,
      "trailing": "EOD_highest_close",
      "initial_trail_balance": 52100,
      "locked_mll": 50100,
      "lock_condition": "close_balance > 52100",
      "dll_optional": true,
      "dll_amount": 1200,
      "consistency_pct": null,
      "min_trading_days": 1,
      "max_micros": 40,
      "scaling": null,
      "time_limit_days": null,
      "activation_fee": 0,
      "monthly_fee": 0,
      "eval_price_official": null,
      "eval_price_unofficial": {"dll_off": 223, "dll_on": 180, "source": "saveonpropfirms.com Dec 2026"},
      "reset_price_official": null,
      "reset_price_unofficial": {"dll_off": 156, "dll_on": 126, "note": "with discount code", "source": "saveonpropfirms.com Dec 2026"}
    },
    "funded": {
      "start_balance": 50000,
      "mll": 2000,
      "trailing": "EOD_highest_close",
      "initial_trail_balance": 52100,
      "locked_mll": 50100,
      "lock_condition": "close_balance > 52100",
      "mll_locks_on_payout_request": null,
      "dll_optional": true,
      "dll_fixed": 1200,
      "dll_scale_pct": 0.60,
      "dll_scale_activation": "close_balance > 52100",
      "dll_scale_non_decreasing": true,
      "dll_scale_base_variants": ["maxEOD-50000", "maxEOD-52100", "maxEOD_balance", "maxEOD-50000_reset_after_payout"],
      "dll_scale_base_official": null,
      "consistency_pct": 0.40,
      "consistency_pct_legacy_pre_2025_11_28": 0.35,
      "consistency_denominator_variants": ["cycle_profit", "account_profit"],
      "consistency_resets_after_payout": true,
      "max_micros": 40,
      "scaling": null,
      "profit_split": 0.90,
      "payout_buffer_balance": 52100,
      "payout_min_cycle_profit": 500,
      "payout_min": 500,
      "payout_caps_variants": {"cap": [2000, 2500], "nocap": null},
      "payout_caps_official": null,
      "payout_qualifying_days": null,
      "payout_reset_after": ["min_cycle_profit", "consistency"],
      "max_payouts": 5,
      "max_payouts_source": "LIVE-NEW (not in P-PAY)",
      "max_payouts_legacy_pre_2026_02_27": 6,
      "payout_receipt_business_days": 2,
      "on_demand_intraday_payout": {"requires_dll_on": true, "amount_formula": null, "pauses_trading_rest_of_day": true}
    }
  }
}
```

*Nur Research und Simulation. Keine Kaufempfehlung und keine Handelsfreigabe. Vor jedem Kauf gelten ausschließlich die
Regeln und Preise auf der offiziellen Lucid-Checkout- und Hilfeseite zum Kaufzeitpunkt.*
