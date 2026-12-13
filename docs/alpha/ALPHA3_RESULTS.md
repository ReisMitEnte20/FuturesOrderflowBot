# PROJECT ALPHA III – Ergebnisse (Stand 13.12.2026)

Alles hier ist **Simulation auf mehrfach genutzter Forschungshistorie** (02.01.–24.11.2026, 231 Handelstage, 1-Minuten-Näherung,
Gebühr 0,50 USD je Seite und Kontrakt, Slippage 1 bzw. 2 Ticks je Seite). Es gibt keinen frischen Holdout. Die einzige neue Prüfung ist der
Vorwärtstest ab dem Freeze am 13.12.2026 um 16:00 UTC (`ALPHA3_FORWARD_REGISTER.md`). Keine Zahl ist eine echte Auszahlung.

Einzelberichte: `ALPHA3_CROSS_VALIDATION.md` · `ALPHA3_MONEY.md` · `ALPHA3_LUCID_RULES.md` · `ALPHA3_ROBUSTNESS.md` ·
`ALPHA3_TAXONOMY.md` · `ALPHA3_LITERATURE.md` · `ALPHA3_RESEARCH.md` · `ALPHA3_DATA_INVENTORY.md` · `ALPHA3_FORWARD_REGISTER.md`.

## 1. Claude gegen Codex (Phase 1)

| Tabelle | identisch | andere Definition | Fehler | nicht vergleichbar |
|---|---:|---:|---:|---:|
| decisions (P0–P5 × 1/2 Ticks × 180 Signale) | 2.160 | 0 | 0 | 0 |
| accounts | 31.349 | 4.291 | 0 | 0 |
| funded_same_starts | 516 | 0 | 0 | 0 |
| extra_july | 516 | 0 | 0 | 0 |

Die 4.291 Abweichungen kommen aus zwei dokumentierten Definitionen:
- D1 (1.694 Zeilen): Claude lässt Felder nach dem Terminalereignis leer, Codex trägt den letzten Stand weiter.
- D2 (2.597 Zeilen): Restpuffer vor bzw. nach dem EOD-Trailing.

Kein Implementierungsfehler, keine nachträgliche Angleichung. Die Ketten passen ebenfalls: Bestehenstag 490/490, erster Auszahlungsantrag 251/251.

## 2. Geld (Phase 2)

| Größe | P0 Flex 1 Tick | P1 Flex 1 Tick |
|---|---:|---:|
| Median nach Split bis Tag 60 ab Eval-Kauf | 0 USD | 0 USD |
| Median je 30-Tage-Block ab Eval-Kauf | 0 USD | 0 USD |
| Median nach Split bis Funded-Tag 60 (129 faire Starts) | 699 USD | 934 USD |
| Median je 30-Tage-Block ab Funded-Start | 0 USD | 654 USD |
| verlorene Konten bis Tag 180 (Flex 2 Ticks, ab Funded) | 53 % | 0 % |

Die Zahlen 531,90, 698,62/734,40, 933,52/891,68 und der Blockmedian 0 widersprechen sich nicht; es sind verschiedene Definitionen
(`ALPHA3_MONEY.md` Abschnitt 2). Die siebte Ebene, Netto nach Eval-Preis, fehlt: Lucid veröffentlicht die Preise nicht prüfbar.
Deshalb gibt `money.json` nur Break-even-Preise an. Ab Eval gibt es nur 15 (P0) bzw. 17 (P1) verschiedene Funded-Verläufe; die vielen
Starts überlappen und sind keine unabhängigen Stichproben.

Modellierbar mit offiziellen Regeln (abgerufen am 13.12.2026, `ALPHA3_LUCID_RULES.md`):
- Flex 50K und Pro 50K, Bestehen, MLL und EOD-Trailing, DLL 1.200, Scaling.
- Auszahlung am Tagesende mit 5 Tagen ≥ 150 USD, 90 % Split, höchstens 5 Auszahlungen, Eingang nach 2 Werktagen.

Nicht modellierbar:
- On-Demand-/Intraday-Auszahlung: Betragsformel nicht veröffentlicht.
- Übergang zu Live: liegt im Ermessen von Lucid.
- Preise, Reset und 50 %-Consistency-Aufpreis.
- Intraday-Bestehen: nur angenähert (1-Minuten-Daten).

## 3. P1 Short-only (Phasen 3 und 7)

| | P0 | P1 |
|---|---:|---:|
| Netto 1 MNQ, 1 Tick | 4.386 USD (172 Trades) | 4.553 USD (86 Trades) |
| größter Drawdown 1 MNQ | 785,50 | 558,00 |
| Bestehen bis Tag 60 (129 faire Starts, 3 MNQ, 1 Tick) | 59 | 61 |
| davon neu gegenüber P0 / verloren gegenüber P0 | – | +16 / −14 |
| dasselbe bei 2 Ticks | 51 | 61 (+21 / −11) |
| verlorene Konten bis Tag 60 | 0 | 0 |
| ohne alle 5 Schlüsseltage (25.06., 15.07., 31.07., 20.10., 13.11.) | 12 | 26 |
| ohne Juli (LOMO) | 19 | 5 |
| Einstieg +1 Minute: verlorene Konten | 11 | 14 |

Statistik über den ganzen Suchraum (15.406 Versuche):
- Hansen SPA p = 0,125; White RC p = 0,080.
- DSR 0,00 (P0 und P1); PBO 0,46 (ganzer Raum) bzw. 0,31 (P0–P5).
- Bootstrap P1 − P0 je Tag: +0,72 USD (95 %-KI −8,96 … +9,62) bei 1 Tick; Codex unabhängig +0,85 (−8,81 … +10,16).

Urteil: P1 ist **nur historisch** leicht besser. Der Unterschied liegt im Rauschen und hängt an Mai bis Juli. Ohne Juli kehrt er sich um.
P1 läuft deshalb nur als virtueller Shadow neben P0 (Register ALPHA3-SHADOW-01).

## 4. Neue Mechanismen und ML (Phasen 5 und 6)

- 20 Forschungsrichtungen mit Literatur geprüft (`ALPHA3_LITERATURE.md`). Die Umbenennungs-Sperrliste in `ALPHA3_TAXONOMY.md` schließt alte Ideen unter neuem Namen aus.
- 5 Mechanismen vorab registriert und gerechnet (Protokoll-SHA fbc27f6e…):
  - K1 volumenkonditionierte Autokorrelation
  - K2 seitengetrenntes Kyle-λ
  - K3 Effizienz-Regime
  - K4 unfertige Auktion
  - K5 signierte Semivarianz
- Alle fünf sind **verworfen**. Am nächsten kam K4: +7 pp, p = 0,031, Holm 0,154, unter der vorab festgelegten Schwelle von 10 pp.
- Machine Learning (Meta-Labeling auf P0, Purging/Embargo): 130 Trades an 80 Tagen, 5,7 Fälle je Merkmal, AUC 0,44–0,47.
  Jeder Filter senkt das Netto. **Kein Mehrwert; für ernsthaftes ML fehlen Daten.**

## 5. Daten (Phase 4)

- 450 Sessions sind generiert (ATAS-Replay aus 1m-Kerzen; die Reihenfolge innerhalb der Minute ist erfunden).
- Kein vollständiger CME-Tag. Echte Ticks gibt es nur in Teilfenstern an 5 Tagen.
- D:\FOB-Ticks ist leer; der Recorder ist installiert, lief aber noch nie.
- 4RxV, echte Absorption und Intrabar-Reihenfolge sind deshalb nicht prüfbar (DATEN FEHLEN).
- Ab dem Freeze ist noch nichts reserviert.

## 6. Urteil je Strategie

| Strategie | Urteil | Grund |
|---|---|---|
| P0 – B/R0 | **BEHALTEN** | Demo unverändert; kein Nachweis einer besseren Alternative |
| P1 – nur Short | **SHADOW-TEST** | historisch leicht vorn, im Rauschen, Juli-abhängig; Entscheidung erst nach 120 Kontotagen vorwärts |
| P2 – nur Long | **VERWERFEN** | 0 Bestehen, 14 Sperren |
| P3 – Tagesregel aus | **VERWERFEN** | weniger Bestehen als P0 |
| P4/P5 – Sperre gelockert | **VERWERFEN** | identisch mit P0 beim Bestehen |
| K1–K5 | **VERWERFEN** | vorab registrierte Tests verfehlt, netto negativ |
| ML-Filter | **DATEN FEHLEN** | zu wenige unabhängige Beobachtungen |
| 4RxV / Heavy Absorption | **DATEN FEHLEN** | kein vollständiger echter Ticktag |

## 7. Nächste prüfbare Entscheidung

Checkpoint nach 20 Kontotagen (mindestens 10 P1-Trades). Die Entscheidung fällt nach 120 Kontotagen, nach der Regel im Register:
- einseitiger Bootstrap p < 0,05,
- P1 verliert kein Konto,
- kein einzelner Tag trägt mehr als 20 % der Differenz.

Fehlende Sessions zählen nicht als Nulltag. Parallel sollte der Recorder vollständige Ticktage sammeln, damit 4RxV/Absorption später überhaupt testbar wird.
