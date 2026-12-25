# Studie 21 — Ergebnis DEV (NQ und ES zusammen: Divergenz-Rückkehr und SMT, Ausführung in MNQ)

- **Protokoll:** `STUDY21_PROTOKOLL.md`, eingefroren als STUDY21-v1 am 25.12.2026, vor dem ersten Lauf.
- **Register:** Eintrag 118 (DEV, development).
- **Lauf am 25.12.2026, 09:17–09:39 MEZ:**
  - automatisch gestartet nach dem ES-DEV-Download;
  - gemeinsame DEV-Tage 878 von 886 (99,1 %), 28 Aufwärmtage für Beta;
  - 126.521 Ereignisse, 1.008 Varianten je Fold.
- **Rohbericht (lokal):** `A:/FOB-Data/_state/research/study21/study21_report_DEV.json`. Ohne und mit `--log` bitgleich.

## Ergebnis: Gate nicht bestanden

**Walk-Forward:** Auswahl nur auf dem Training (höchste t-Statistik unter den zulässigen Varianten).

| Fold (Test) | zulässig | Auswahl | Training | Test (OOS) |
|---|---|---|---|---|
| 2022 | 56 von 923 | DIV \| L30 \| 0,3 % \| roh \| Stop 80 \| T60 \| !open90 | 146 Trades, +1.870 USD, PF 1,44 (t 1,57) | 277 Trades, **−3.469 USD**, PF 0,65 |
| 2023 | 29 von 988 | DIV \| L30 \| 0,4 % \| roh \| Stop 40 \| T60 \| !day_f | 496 Trades, +3.284 USD, PF 1,36 (t 1,58) | 110 Trades, **+286 USD**, PF 1,15 |
| 2024 H1 | 25 von 992 | wie 2023 | 606 Trades, +3.570 USD, PF 1,32 (t 1,64) | 19 Trades, **−258 USD**, PF 0,28 |

| OOS gesamt | Wert | Gate |
|---|---|---|
| Trades | 406 | ≥ 100 ✔ |
| Netto S1G / S1 (Stress) | −3.442 / −3.604 USD | > 0 ✘ |
| PF S1G | 0,72 | ≥ 1,15 ✘ |
| Jahre | 2022 −3.469 · 2023 +286 · 2024 H1 −258 | jedes Jahr > 0 ✘ |
| Ohne die 5 besten Tage | −5.738 USD | (beschreibend) |
| Max. Drawdown | 3.798 USD | |
| Bootstrap p / Zufallsregel p / Zufallsrichtung p | 0,97 / 0,99 / 0,94 | ✘ / ✘ / ✘ |
| Beta-Überschuss (gegen Marktbewegung) | −3.529 USD, p 0,98 | ✘ |

**Bewertung:** Sieben von acht Bedingungen sind verfehlt, nur die Mindestzahl an Trades ist erreicht. **Die Studie ist durchgefallen, VAL
bleibt zu.** Das Muster gleicht den Studien davor: Im Training PF 1,3–1,4, im Test darunter. Die Zufallsrichtung (p 0,94) zeigt, dass
die gewählten Regeln nicht einmal besser als eine zufällige Richtung waren.

## Was der Lauf zeigt (beschreibend, DEV in-sample, kein Gate)

1. **Mesfin-nahe Grundeinstellung** (DIV, 60 min, 0,3 %, roh, Stop 40, T60, ohne Filter):
   - 2021: 551 Trades, −1.641 USD, PF 0,83;
   - 2022: 888 Trades, +1.181 USD, PF 1,07;
   - 2023: 401 Trades, −1.962 USD, PF 0,73;
   - 2024 H1: 96 Trades, +99 USD, PF 1,06.

   Zusammen −2.323 USD. Die Divergenz-Rückkehr aus der Literatur trägt auf MNQ nach Kosten nicht.
2. **SMT** (die Technik des Traders aus dem Instagram-Video, so formalisiert wie im Protokoll):
   - alle 16 Varianten negativ (2 Fenster × 2 Bestätigungen × 4 Ausstiege), PF 0,78–0,87;
   - ohne Bestätigung rund 3.300–4.100 Trades je Jahr und −15.100 bis −25.400 USD über DEV;
   - mit Delta-Bestätigung −4.300 bis −9.900 USD;
   - fast jedes Jahr negativ, keine Variante in allen Jahren positiv.
3. **DIV-Familie:** 96 Varianten ohne Filter, nur 4 davon positiv (bestes +2.831 USD, Median −3.264 USD). Keine Variante ist in allen
   vier Jahren positiv.
4. **Passt zur Datenprüfung vor dem Lauf:** Die 1-Minuten-Renditen von NQ und ES sind gleichzeitig zu 0,87–0,96 korreliert, um eine
   Minute versetzt praktisch nicht. Was ES über NQ verrät, ist nach einer Minute schon im Preis.

## Folgen

- **Familie „zweiter Markt im Minutentakt“ geschlossen:** Weder Divergenz-Rückkehr noch SMT liefern nach Kosten und 100 ms Latenz eine
  Kante.
- **QQQ würde daran nichts ändern.** QQQ bildet denselben Index ab wie NQ und folgt den Futures bei der Preisbildung.
- **Offene Hebel:**
  - Information, die nicht schon im Preis steckt, etwa Options-Gamma (nur mit gekauften Daten);
  - Orderbuch-Daten (DOM-Rekorder gebaut, nicht installiert);
  - frische Forward-Daten ab 14.12.2026.

## Grenzen

- **SMT ist eine Formalisierung,** kein diskretionärer Trader:
  - neues Hoch/Tief im Fenster bei genau einem Markt;
  - optional Delta-Bestätigung;
  - fester Stop hinter dem Extrem.

  Ein Trader mit zusätzlichem Kontext (Zonen, Uhrzeit, Nachrichten) wird damit nicht vollständig abgebildet.
- **Nur Regelhandelszeit,** Entscheidungen 09:35–15:45 im Minutentakt.
- **Datenbasis:** Es zählen nur Tage, die in beiden Märkten vollständig sind: 878 von 886 DEV-Tagen. Die 8 fehlenden Tage sind bei
  ES unvollständig (PARTIAL): 4 Feiertage (2021-09-06, 2021-11-25, 2023-05-29, 2024-02-19) und 2022-04-26, 2022-05-23, 2022-05-24,
  2022-11-28.
