# LucidFlex 50K vs. LucidPro 50K – Regelmatrix (Quellen abgerufen am 11.12.2026)

Grundlage sind nur die offiziellen Hilfeartikel auf support.lucidtrading.com. lucidtrading.com selbst lieferte HTTP 403, der Listenpreis ist daher nicht belegt. Niemand wurde kontaktiert.

## Matrix

| Thema | LucidFlex 50K | LucidPro 50K |
|---|---|---|
| Aktivierung nach Eval | keine Aktivierungsgebühr ([12945790](https://support.lucidtrading.com/en/articles/12945790-lucidflex-evaluation-account)) | Aktivierungsregeln: [12890029](https://support.lucidtrading.com/en/articles/12890029) |
| Auszahlungsvoraussetzung | 5 Tage ≥ 150 USD im Zyklus, Zyklus-Netto > 0, min. 500 USD ([12945796](https://support.lucidtrading.com/en/articles/12945796-lucidflex-payouts)) | Puffer: Kontostand über 52 100, min. 500 USD, bester Tag ≤ 40 % ([12890092](https://support.lucidtrading.com/en/articles/12890092)) |
| Höchstbetrag | „50 % of Profit up to $2,000“ (Tabelle). Im Fließtext steht dagegen „50 % of account balance“ ([12945796](https://support.lucidtrading.com/en/articles/12945796-lucidflex-payouts)) | Grenzen 2 000 / 2 500 USD ([12890092](https://support.lucidtrading.com/en/articles/12890092)). Dagegen steht „No simulated payout caps“ ([12890069](https://support.lucidtrading.com/en/articles/12890069)) |
| Split | 90 / 10 | 90 / 10 |
| Auszahlungsdauer | „within 2 business days“; Methoden: [12890325](https://support.lucidtrading.com/en/articles/12890325) | wie Flex |
| Drawdown nach Auszahlung | MLL fest bei 50 100, kein Puffer ([12945815](https://support.lucidtrading.com/en/articles/12945815-lucidflex-drawdown)) | Puffer 52 100 muss stehen bleiben ([12890092](https://support.lucidtrading.com/en/articles/12890092)) |
| Tagesverlustgrenze (DLL) | optional, Betrag nicht offiziell genannt ([16226050](https://support.lucidtrading.com/en/articles/16226050-lucidflex-customization)) | 1 200 USD; über 52 100 sind es 60 % des höchsten EOD-Gewinns, die Basis ist widersprüchlich ([12890122](https://support.lucidtrading.com/en/articles/12890122)) |
| Automatisierung | erlaubt; HFT und Microscalping verboten ([11404728](https://support.lucidtrading.com/en/articles/11404728-other-trading-activities)) | wie Flex |

## Nachprüfung des Beispiels 51 122 → 561 → 504,90

| Schritt | Ergebnis |
|---|---|
| Gewinn | 51 122 − 50 000 = 1 122 USD |
| Antrag | 50 % = 561 USD (unter der Grenze 2 000) |
| Nach Split | 561 × 0,9 = **504,90 USD** (richtig) |
| Kontostand danach | 50 561; Abstand zur fixen MLL 50 100 = 461 USD |

Nicht offiziell belegt ist das konkrete Eingangsdatum („21.08.“). Belegt ist nur „within 2 business days“. Sonst war nichts zu korrigieren.

## 2. Auszahlung: zwei Szenarien

Die Quellen widersprechen sich hier, deshalb zwei Lesarten:

| Szenario | Basis für „50 % of Profit“ | Brutto | Netto (90 %) |
|---|---|---|---|
| A | gesamter Gewinn über 50 000 | 917,25 | **825,52** |
| B | nur Gewinn seit der letzten Auszahlung | 636,75 | **573,08** |

Die Geldrechnung (`mny-20261211-015000`) nutzt Szenario B: Nach jeder Auszahlung startet der Zyklus neu, und derselbe Gewinn wird nicht zweimal ausgezahlt (siehe Regel P0 in LUCID_MONEY_RESULTS.md). Eine Frage an Lucid ist **nicht** gesendet:

> „For a LucidFlex 50K funded account: is the max payout ‚50% of Profit' calculated on total profit above $50,000 or only on profit since the last approved payout, and is the $2,000 cap applied to the gross request before the 90/10 split?“

## Teil 8 – Geld für EIN Konto: Stand

- **LucidFlex, berechnet** in [LUCID_MONEY_RESULTS.md](LUCID_MONEY_RESULTS.md), Lauf `mny-20261211-015000`, B/R0, 1 Tick:
  - Ab Eval-Start und ab Funded-Start, jeweils bei Tag 30 / 60 / 90 / 120.
  - Getrennt gezählt: bestanden / verloren / blockiert / offen / Daten fehlen.
  - Ausgewiesen: Anteil mit Auszahlung, Median, mittlere 50 %, Mittelwert.
  - Netto vor Eval-Preis; der Preis ist im Bericht als Eingabe (`mnyx`) einstellbar.
  - Zwei aufeinanderfolgende 30-Tage-Blöcke mit je ≥ 1 400 USD: **0 Treffer**.
- **Kurzfassung Flex** (Demo-Bot → Ergebnisse):

  | Ab | Stichtag | Konten mit Auszahlung | Summe | ohne Zahlung | Daten fehlen | Median |
  |---|---|---|---|---|---|---|
  | Eval-Start | Tag 60 | 9 von 129 | 4 554,90 USD | 120 | 36 | 0 |
  | Funded-Start | Tag 60 | 56 von 61 | 34 284,60 USD | 5 | 87 | 504,90 |

- **Nicht berechnet in diesem Auftrag:**
  - LucidPro als eigener Geldlauf.
  - Die drei Entnahmevarianten früh-maximal / früh-kleiner / Puffer behalten. Gerechnet ist nur P0 = früh-maximal.

  Beides braucht einen neuen, vorab registrierten Lauf. Ohne Lauf gilt keine Aussage dazu.
