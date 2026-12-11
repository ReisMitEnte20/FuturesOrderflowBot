# MNQ Orderflow Confluence Scalper V1 – Ergebnis

Lauf `cs1-20261207-052127` · Regeln v1.0.1 ([Freeze](CONFLUENCE_SCALPER_V1_FREEZE.md), §9 Fehlerfix) · Config-Hash `58ED0462EAABF5FA` · Daten-Hash `F91217110B5AC8A9`
Zeitraum 02.01.–24.11.2026, 231 Börsentage, 448 Sessions (Spur H), dazu 1 Tick-Session (Spur T, London 03.12.). Gebühr 0,50 USD/Seite (Lucid 11508978), 1 Tick Slippage je Seite,
Stop-zuerst bei gleicher Minute. Nur Simulation; Konten = nur LucidFlex-50K-Evaluation (Funded nicht ausgewertet).

**Ergebnis zuerst:** Kein Vorteil nach Kosten. H2 (2 von A/B/D) verliert über alle fünf Ausstiege (E2: −991 USD je 1 MNQ, 597 Trades, Holm-p = 1). Größere Konten
bestehen etwas öfter (max. 7/183 bei 25 MNQ), aber nur, weil wenige Startfenster zufällig früh laufen; der Rest wird durch das Konto-Veto handlungsunfähig.

## 1 · Echte Gelegenheiten

| | Signale | unabhängige Reaktionen | Tage mit Signal |
|---|---|---|---|
| H2 (2 unabhängige Bestätigungen) | 597 | 597 | 207 von 231 |
| H3 (3 unabhängige Bestätigungen) | 7 | 7 | 7 |
| T2 / T3 (echte Ticks, 1 Session) | 13 / 2 | 13 / 2 | 1 |

54.135 Zonenberührungen, 7.466 mit erster Bestätigung. A/D aus derselben Schubkerze zählt einmal: das verhinderte 30 H2- und 7 H3-Signale (14 Reaktionen mit 3 Arten roh → 7 echte Dreier).

## 2 · 40/50/60 Ticks vor −40 (H2, Minutenbalken, bis 10 min nach Einstieg)

| Ziel | Ziel zuerst | Stop zuerst | Ziel/(Ziel+Stop) | Gewinnschwelle ohne Kosten | nicht entscheidbar (gleiche Minute / keins / Daten) |
|---|---|---|---|---|---|
| 40 | 263 | 268 | 49,5 % | 50,0 % | 66 (11 / 52 / 3) |
| 50 | 228 | 293 | 43,8 % | 44,4 % | 76 (7 / 64 / 5) |
| 60 | 185 | 313 | 37,1 % | 40,0 % | 99 (5 / 88 / 6) |

Alle drei liegen knapp **unter** der Gewinnschwelle schon vor Kosten.

## 3 · Dritte Bestätigung

Von 597 H2-Reaktionen bekamen nur 7 eine dritte (Median 60 s später, Einstieg im Mittel 18 Ticks verschoben, 3 schlechter / 2 besser). Auf den 7 gemeinsamen
Reaktionen: H2 +17 USD, H3 −28,50 USD. Warten hätte 254 Gewinner (5.916 USD) verpasst und 336 Verlierer (−6.924 USD) vermieden – das „Rettende“ ist nur das Nicht-Handeln
eines negativen Signals, nicht eine bessere Auswahl. **Die dritte Bestätigung hat keine Gewinne gerettet und den Einstieg verschlechtert.**

## 4 · Erwartungswert nach Gebühren und Kostenstress (1 MNQ isoliert)

| H2 | E1 40/40 | **E2 40/50** | E3 40/60 | E4 Struktur/50 | E5 Struktur/2R |
|---|---|---|---|---|---|
| netto 1 Tick | −1.198,50 | **−991,00** | −1.374,00 | −989,00 | −1.231,00 |
| Ziel zuerst (optimistisch) | −753,00 | −672,50 | −1.121,50 | −879,00 | −955,50 |

E2 mit 2 / 3 Ticks Slippage: −1.288 / −1.743 USD. Block-Bootstrap je Tag, Holm über 10 Vergleiche: kein Test signifikant (H2 p = 0,90–0,997; Holm 1).
H3 E5 +53,50 USD auf 7 Trades (p = 0,33) ist keine Evidenz. **Kein positiver Erwartungswert, nicht einmal ohne Stress.**

## 5 · Konten 10–30 MNQ (H2 · E2 · feste Startfenster)

„Festgefahren" = letzte Entscheidung im Fenster war ein Konto-Veto (Stoprisiko + Kosten ≥ Abstand zur Verlustgrenze): formal nicht verloren, praktisch nicht mehr bestehbar.
Die Verlustgrenze wird wegen des Vetos nie gerissen (0 Verluste, 0 Gap-Überschreitungen); DLL ist bei LucidFlex aus (0 Treffer).

| Tag 21 (183 Starts) | bestanden | verloren | festgefahren | offen handelbar | blockierte Trades (Veto) | Ø kleinster Puffer | MC bestanden / festgefahren |
|---|---|---|---|---|---|---|---|
| 10 MNQ | 0 | 0 | 69 | 114 | 814 | 528,50 | 0,2 % / 32,5 % |
| 15 MNQ | 1 | 0 | 133 | 49 | 2.469 | 300,25 | 3,0 % / 65,2 % |
| 20 MNQ | 4 | 0 | 155 | 24 | 3.984 | 357,49 | 6,2 % / 81,8 % |
| 25 MNQ | 7 | 0 | 167 | 9 | 5.087 | 433,54 | 8,9 % / 87,0 % |
| 30 MNQ | 5 | 0 | 168 | 10 | 5.271 | 216,72 | 5,3 % / 90,7 % |

| Tag 30 (165 Starts) | bestanden | verloren | festgefahren | offen handelbar | blockierte Trades | MC bestanden / festgefahren |
|---|---|---|---|---|---|---|
| 10 MNQ | 0 | 0 | 109 | 56 | 2.421 | 0,8 % / 54,1 % |
| 15 MNQ | 3 | 0 | 143 | 19 | 4.877 | 5,0 % / 80,7 % |
| 20 MNQ | 11 | 0 | 150 | 4 | 6.403 | 8,0 % / 88,6 % |
| 25 MNQ | 10 | 0 | 152 | 3 | 7.510 | 9,3 % / 90,0 % |
| 30 MNQ | 8 | 0 | 155 | 2 | 7.787 | 6,3 % / 92,7 % |

34 (Tag 21) bzw. 45 (Tag 30) Startfenster sind wegen der sechs NY-Datenlücken nicht abgedeckt. Überlappende Fenster sind nicht unabhängig; nicht überlappend (14 Fenster, Tag 21): 10 MNQ 0 bestanden, 20–30 MNQ je 1.

## 6 · Zusätzliche Bestandene gegen zusätzliche Ausfälle (gegen 10 MNQ)

| | Tag 21: + bestanden | + festgefahren | Tag 30: + bestanden | + festgefahren |
|---|---|---|---|---|
| 15 MNQ | +1 | +64 | +3 | +34 |
| 20 MNQ | +4 | +86 | +11 | +41 |
| 25 MNQ | +7 | +98 | +10 | +43 |
| 30 MNQ | +5 | +99 | +8 | +46 |

Je Startfenster gepaart: kein Konto, das mit 10 MNQ bestand, ging bei größerer Größe verloren (10 MNQ besteht nie). Die „+festgefahren“-Werte sind Differenzen der
Summen, nicht gepaart. Jede zusätzliche Bestehung kostet bei Tag 21 rund 14–64 zusätzlich festgefahrene Konten.

## 7 · Belegt durch echte 4RxV-Daten vs. Minutennäherung

- **Belegt (nur Mechanik, 1 Session):** London 03.12. aus echtem Live-Mitschnitt (646.589 Rohtrades mit Aggressor). C wird intrabar am auslösenden Rohtrade erkannt
  (280 C-Ereignisse, bei 49 von 52 Reaktionen mit 1. Bestätigung erfüllt); T2 13 Signale (+39 USD), T3 2 (+2 USD); 11 von 13 T2-Signalen gibt es nur mit Ticks.
  Eine Session ist keine Stichprobe – keine Konten, nicht mit H gepoolt.
- **Nur angenähert (alles andere):** alle Konten, Größen, Gegenproben und Tests laufen auf Spur H: 1m-Footprint aus ATAS-Replay („CandlesAndGeneratedBestPrices“ –
  Bid/Ask je Preis original, Reihenfolge innerhalb der Minute generiert). C ist dort nie auswertbar; A erst ab der 100. Sessionkerze (kein Vorlauf); Entscheidungen erst
  am Minutenschluss; Stop/Ziel in derselben Minute = Stop zuerst.

## 8 · Direktlinks (React-Dashboard, Backend :5034)

- Bericht: http://127.0.0.1:5899/backtesting?view=results&cs1=cs1-20261207-052127
- Gewinner (02.01. London, A/D+B Short, +24 USD): http://127.0.0.1:5899/backtesting?view=results&cs1=cs1-20261207-052127&cs1tab=replay&cs1r=2026-01-02%7CLondon&cs1g=s1
- Verlierer (02.01. London, A+B Short, −21,50 USD): http://127.0.0.1:5899/backtesting?view=results&cs1=cs1-20261207-052127&cs1tab=replay&cs1r=2026-01-02%7CLondon&cs1g=s2
- Verworfen mangels 2. Bestätigung (nur B, Fenster abgelaufen): http://127.0.0.1:5899/backtesting?view=results&cs1=cs1-20261207-052127&cs1tab=replay&cs1r=2026-01-02%7CLondon&cs1g=r6
- Wegen Kontorisiko blockiert (10 MNQ, Start 31.03., Veto am 20.04. NY): http://127.0.0.1:5899/backtesting?view=results&cs1=cs1-20261207-052127&cs1d=2026-03-31&cs1t=2026-04-20

## Wichtigster Befund und Grenzen

**Befund:** Die Konfluenz aus Absorption, Divergenz und „ohne Fortschritt“ trifft 40/50/60 Ticks vor −40 nicht häufiger als die Gewinnschwelle – schon vor Kosten.
Mehr Kontrakte erhöhen nur die Streuung: wenige zusätzliche Bestehungen gegen sehr viele handlungsunfähige Konten.

**Grenzen:** bekannte Forschungsdaten, kein Holdout; Minutennäherung statt Tickreihenfolge; C nur in einer Session messbar; Funded/Auszahlung nicht ausgewertet;
überlappende Startfenster; MC = Anteil von Block-Bootstrap-Pfaden, keine Zukunftswahrscheinlichkeit; 6 NY-Sessions fehlen.

Maschinenlesbar (lokal, nicht in Git): `artifacts/strategy-research/confluence-runs/cs1-20261207-052127/` – `summary.json`, `journal.{Variante}.{Exit}.json`,
`outcomes.{Variante}.{Exit}.{MNQ}.{Tag}.json`, `sessions/`, `ticks/`. Der erste Lauf `cs1-20261207-051450` (v1.0.0, T-Fehler) bleibt zur Nachvollziehbarkeit liegen.
