# ALPHA3 – Claude gegen Codex (ALPHA3-XVAL-01)

Stand 13.12.2026 · Werkzeug `research/alpha/crossval/alpha3_crossval.py` (nur Standardbibliothek, liest beide Pakete nur) ·
Ergebnis `F:\FOB-Alpha\runs\ALPHA3-XVAL-01\{xval.json, discrepancies.csv}` (im Paket als `discrepancies.csv`).

## 1. Kurzantwort

**Die beiden unabhängigen Berechnungen stimmen überein.** Es gibt keinen Implementierungsfehler und keinen Datenunterschied.
Alle Abweichungen lassen sich auf zwei Felder zurückführen, die beide Teams verschieden definiert haben. Status, Bestehenstag,
Fair-60-Kennzeichen, alle 2160 Entscheidungen und alle Trades sind identisch.

| Vergleich | Zeilen Claude / Codex | IDENTISCH | RUNDUNG | ANDERE DEFINITION | DATENUNTERSCHIED | IMPLEMENTIERUNGSFEHLER | NICHT VERGLEICHBAR |
|---|---|---|---|---|---|---|---|
| Entscheidungen P0–P5 × 1/2 Ticks (`decisions.csv`) | 2160 / 2160 | 2160 | 0 | 0 | 0 | 0 | 0 |
| Konten-Stichtage, gemeinsame Horizonte 14/21/30/45/60/90 (`accounts.csv`) | 35 640 / 35 640 | 31 349 | 0 | 4 291 | 0 | 0 | 0 |
| Funded ab denselben Starttagen, Flex (`funded_same_starts.csv`) | 516 / 516 | 516 | 0 | 0 | 0 | 0 | 0 |
| Juli-Stress ohne 15.07., Tag 60, faire Starts (`extra_july.csv`) | 516 / 516 | 516 | 0 | 0 | 0 | 0 | 0 |
| Eval→Funded-Ketten (Codex `funded.csv` gegen Claude `cash.json`), Einzelprüfung | 490 / 490 | siehe Abschnitt 4 | | | | | |

Trades und Netto je Variante (aus den Entscheidungen, 1 MNQ): P0 172 Trades / 4386 USD (1T) und 4232 USD (2T); P1 86 / 4553 und 4429;
P2 87 / 300 und 271; P3 174 / 4777 und 4623; P4 und P5 173 / 4853 und 4700. Diese Werte sind in beiden Paketen gleich.

## 2. Herkunft und Prüfung der Pakete

| | Claude | Codex |
|---|---|---|
| Paket | `ALPHA2_PAIR_CLAUDE.zip` (Commit 0867e434) | `ALPHA2_PAIR_CODEX.zip`, SHA256 beginnt mit `E4B52ACE` |
| Engine | C# AlphaLab + LucidTraderEngine | „independent Python 1“ (Python 3.12, pandas 2.2.3) |
| Datenstand | a43d6e8dba26ad30 | a43d6e8dba26ad30 |
| Quell-Commit | 0867e434 | 0686e527 (PROJECT ALPHA) |
| Prüfsummen | alle OK | alle 22 OK |

Fremder Code (`run.py`, `view.py`) wurde gelesen, aber nicht ausgeführt: Der Vergleich braucht nur die CSV-Dateien. Beide Pakete
liegen getrennt in `F:\FOB-Alpha\alpha3\inbox\{claude,codex}`.

## 3. Normalisierung und vorab festgelegte Definitionsregeln

Vor dem Vergleich normalisiert das Werkzeug:
- Groß- und Kleinschreibung der Richtung;
- Zeitstempel auf UTC-ISO;
- ganze Zahlen und das fair60-Kennzeichen;
- NaN und leere Felder zu „fehlt“.

Toleranzen: 0,0001 Punkte bei Preisen, 0,005 USD bei Beträgen. Klassifiziert wird nur, es wird nichts angeglichen.

| Regel | Bedeutung | Beleg | Bedingung im Werkzeug |
|---|---|---|---|
| D1 – fehlender Stichtag | Claude lässt Beträge leer, wenn der Stichtag hinter dem Datenende liegt (fehlend ≠ 0); Codex trägt den letzten bekannten Stand ein. | Beispiel `P0·1T·base·Start 02.01.·H60`: Claude leer, Codex Netto 1251, bester Tag 756, Puffer 1581,5. | Status/Bestehenstag/fair60 gleich, alle abweichenden Felder bei Claude leer |
| D2 – Restpuffer | Claude: Kontostand minus der MLL, die **während** des Tages gilt (vor der EOD-Nachführung, `LucidTraderEngine.cs:162`). Codex: nach der EOD-Nachführung (MLL = min(50 100, bester EOD − 2000)). | Beispiel `P0·1T·Start 05.01.·H30`: Claude 2138, Codex 2000 – am Stichtag neues EOD-Hoch, Codex zieht die MLL bereits nach. | nur `remaining_buffer_usd` weicht ab **und** Claude ≥ Codex in jeder Zeile |

Ergebnis: 1694 Zeilen D1 (davon P2 512, die übrigen Varianten je 234–246) und 2597 Zeilen D2. Keine Zeile, in der Codex einen größeren
Puffer ausweist; kein Status- oder Datumsunterschied. Für das Paket gilt: Puffer = **nach** EOD-Nachführung (Codex-Definition ist für
„morgen verfügbares Risiko“ die richtige Lesart); Claudes Wert ist der Puffer, der am Stichtag intraday galt.

**Erster abweichender Wert je Gruppe:** steht in `xval.json → accounts.first_difference_per_group`. Er ist immer entweder ein D1-Stichtag
hinter dem Datenende oder der erste Tag mit neuem EOD-Hoch (D2).

## 4. Eval→Funded-Ketten (Einzelprüfung)

- Bestehenstag 490/490 gleich; Beobachtbarkeit 251/251 gleich.
- Funded-Start weicht nur dort ab, wo das Konto nicht beobachtbar ist: Codex lässt das Feld leer, Claude setzt den nächsten Handelstag.
  Das ist eine **andere Definition**, kein Fehler.
- Erste Auszahlungsanforderung und Trader-Anteil: 251/251 identisch, wenn Anforderungen auf Funded-Tag ≤ 60 begrenzt werden
  (Tag 1 = Funded-Start). Ohne diese Grenze weichen 24 Zeilen ab: Claude zählt eine Anforderung an Funded-Tag 61 mit. Andere Definition
  des 60-Tage-Fensters.
- Die Kennzeichnung „Auszahlung möglich“ (A003) entspricht in allen 251 Zeilen einem nicht leeren Codex-Wert.

## 5. Woher kamen die unterschiedlichen Geldzahlen?

Die Zahlen widersprechen sich nicht. Sie messen verschiedene Dinge. Details stehen in `ALPHA3_MONEY.md`.

| Zahl | Team | Was sie misst |
|---|---|---|
| 531,90 USD | Claude (CLAUDE-CASH-01) | Median der Eingänge je **voller Kalendermonat** ab Funded-Start; 123 Kontomonate aus Eval→Funded-Ketten (148 Funded-Konten, nur 7 unabhängige Marktpfade) |
| 698,62 / 734,40 USD (P0 1T/2T) | Codex | Median der Eingänge **kumuliert bis Funded-Tag 60** für Konten, die direkt funded starten (129 faire Starttage) – eine 60-Tage-Summe, kein Monatswert |
| 933,52 / 891,68 USD (P1 1T/2T) | Codex | dasselbe für P1 |
| 504,90 USD | beide | Median bis Tag 60 für Eval→Funded-Ketten; identisch gerechnet |
| 0 USD | Codex | Median je 30-Tage-Block: in mehr als der Hälfte der Blöcke kommt nichts an |

Claudes Engine reproduziert die Codex-Zahlen exakt, wenn dieselbe Definition verwendet wird: `funded_same_starts` 516/516 identisch
(siehe Tabelle oben).

## 6. Aufruf

```
python -I research/alpha/crossval/alpha3_crossval.py <claude_paket> <codex_paket> <ausgabe> [funded_same_starts_claude.csv [robust_accounts.csv]]
```

Die beiden optionalen Dateien stammen aus `dotnet run --project src/TradingBot.AlphaLab -- money` und `-- robust`.
