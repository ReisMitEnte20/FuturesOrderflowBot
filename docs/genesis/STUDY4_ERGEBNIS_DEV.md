# GENESIS Studie 4 – Ergebnis DEV (01.01.2021–30.06.2024)

## Eckdaten

- **Protokoll:** `STUDY4_PROTOKOLL.md`.
  - Lock `STUDY4_PROTOKOLL.lock.json`, eingefroren 24.12.2026 00:41:01 UTC **vor** dem Lauf, bei 30 Experimentläufen.
  - `verify_freeze`: ok, keine Datei geändert.
- **Bericht:** `A:/FOB-Data/_state/research/study4/study4_report_DEV.json`, nicht im Repo.
- **Experimentlog:** 3 Einträge `STUDY4/G06/LIM`, `/G06/PLC`, `/G06/MKT`.
  - Das Log hat jetzt 33 Zeilen, 32 Strategien/Konfigurationen.
  - **Mehrfachtest-Bilanz:** 29 Konfigurationen vor Studie 4, + 3 = 32.
- **Umfang:** 886 gültige DEV-Tage (2021-01-04 … 2024-06-28), davon 846 gehandelt.
  - Der Resource Guard pausierte einmal kurz (Arbeitsspeicher 8,4 GB frei) und lief danach weiter.
  - Alle 886 Tage liegen vor.
- **Primär:** 1 MNQ; Limit-Einstieg mit Trade-Through-Fill (Einstiegs-Slippage 0); Stop-, Zeit- und Flat-Ausstieg mit 1 Tick
  Slippage; Latenz 250 ms.

## Kurzfassung

**Kein Überlebender, eindeutig.**

- G06/LIM verliert in jeder Sensitivität und in jedem Jahr. PF 0,45.
- **Es gibt keinen Gedächtniseffekt.** Die Abprallwahrscheinlichkeit hängt nicht von der Zahl früherer Abpraller ab und liegt am
  echten Niveau nicht über dem Platzebo.
- **Der Limit-Einstieg spart Slippage, aber die Adverse Selection frisst den Vorteil auf.** Der Grund ist das konservative
  Fill-Modell: Ein Fill kommt nur zustande, wenn der Preis durch das Niveau druckt.
- VAL und FINAL bleiben geschlossen. Es gibt keine Nachoptimierung.

| Variante | Rolle | Trades | Trefferquote | Ø Gewinn / Ø Verlust (USD) | PF | Erwartung (USD) | Netto M0 (USD) | Netto S2 (USD) | Gebühren (USD) |
|---|---|---|---|---|---|---|---|---|---|
| G06/LIM | Primär | 129.635 | 25,9 % | 6,20 / −4,81 | 0,450 | −1,96 | −254.205,80 | −302.343,30 | 101.115,30 |
| G06/PLC | Platzebo ±8 Ticks | 142.828 | 26,5 % | 6,20 / −4,81 | 0,464 | −1,90 | −270.659,34 | −323.260,84 | 111.405,84 |
| G06/MKT | Ausführungs-Sensitivität (kein Kandidat) | 126.329 | 25,4 % | 6,19 / −4,70 | 0,449 | −1,93 | −243.832,12 | −352.601,54 | 98.536,62 |

## Gate (G06/LIM)

| Kriterium | Ergebnis |
|---|---|
| ≥ 200 Trades | ja (129.635) |
| PF ≥ 1,10 | nein (0,45) |
| Erwartung > 0 | nein (−1,96 USD) |
| netto S2 > 0 | nein (−302.343 USD) |
| Kontrolle p < 0,10 | nein (p = 1,00) |
| Holm ≤ 0,20 | nein (Block-Bootstrap p = 1,00) |
| Mechanismus-p < 0,10 | nein: LIM − PLC = −0,07 USD je Trade, t −3,52, p 0,9998 |
| Kill: < 2 negative Jahre | nein (4 von 4 negativ) |

**Je Jahr (G06/LIM):**

| Jahr | Netto (USD) | PF |
|---|---|---|
| 2021 | −59.845 | 0,45 |
| 2022 | −88.651 | 0,44 |
| 2023 | −70.162 | 0,46 |
| 2024-H1 | −35.548 | 0,46 |

**Weitere Aufteilungen:**
- RTH −108.001 USD (PF 0,43), Nacht −146.204 USD (PF 0,46).
- Long −128.952 USD, Short −125.253 USD.
- Ausstiege: 96.005 Stops, 33.360 Ziele, 270 Zeitausstiege.

## Gedächtnis-Mechanismus: P(Abprall | b)

Abprall = 16 Ticks Rückweg vor 6 Ticks Durchbruch; alle aufgelösten Berührungen der gehandelten Tage.

| b (frühere Abpraller) | echt | Platzebo |
|---|---|---|
| 0 | 26,02 % (n 686.841) | 27,46 % (n 688.581) |
| 1 | 25,92 % (n 175.777) | 26,61 % (n 185.957) |
| 2 | 25,69 % (n 44.776) | 25,97 % (n 48.613) |
| ≥ 3 | 26,09 % (n 15.141) | 26,09 % (n 16.587) |
| **b ≥ 1** | **25,89 %** | **26,45 %** |

- Die Garzarelli-Hypothese „P(Abprall) steigt mit b“ ist auf MNQ-Trades 2021–06/2024 **nicht** bestätigt; der Verlauf ist flach.
- Echt minus Platzebo bei b ≥ 1: **−0,56 Prozentpunkte**.
- Literatur-Kill (< 3 Prozentpunkte) erreicht.
- Die ≈ 26 % liegen nahe der geometrischen Erwartung eines Random Walks für 16 gegen 6 Ticks: 6/22 ≈ 27 %.

## Ausführung: Limit gegen Markt (Sensitivität, kein Kandidat)

- **Fill-Quote G06/LIM:**
  - 129.635 gefüllt von 197.647 platzierten Aufträgen = **65,6 %**;
  - 68.012 verfallen;
  - 218.623 Aufträge nicht platziert, weil schon eine Position oder ein Auftrag offen war.
  - Platzebo: 66,5 %.
- **Adverse Selection nach dem Fill:**
  - MAE Median −7 Ticks, Mittel −6,05; MFE Median 4 Ticks.
  - 74,1 % der Trades enden am Stop.
  - Die Bedingung „Trade druckt durch“ wählt genau die Fälle aus, in denen das Niveau nicht hält.
- **Markt-Einstieg auf denselben Ereignissen:**
  - Bei 1 Tick Slippage etwa gleich schlecht wie das Limit (−243.832 gegen −254.206 USD).
  - Ab 2 Ticks deutlich schlechter (S2 −352.602, S5 −672.018 gegen LIM S5 −446.756 USD).
  - Der Limit-Vorteil, keine Einstiegs-Slippage zu zahlen, wird durch die schlechtere Auswahl der Fills aufgehoben.

## Kontrolle

- Zufallsrichtung auf denselben Fill-Zeitpunkten und -preisen: Mittel −173.971 USD je Seed, echt −254.206 USD, p = 1,00.
- Die Kontrolle ist laut Protokoll zugunsten der Zufallsseite verzerrt: Die Gegenseite bekommt einen Fill 1 Tick besser als der Markt.
- Daher wird daraus nur gefolgert: „nicht besser als Zufall“. Keine Aussage „systematisch schlechter“.

## Ehrliche Einordnung

1. **Handelsfrequenz:** Die Regel handelt sehr häufig, ≈ 150 Trades je Tag. Die Gebühren allein (101.115 USD) erklären etwa
   40 % des Verlusts.
   - Brutto vor Gebühren ist die Erwartung aber ebenfalls negativ: −1,18 USD ≈ −2,4 Ticks je Trade.
   - Der Verlust ist also kein reines Frequenzproblem.
2. **Fill-Modell:** Es ist absichtlich konservativ. Ein Fill schon bei Berührung, also mit Queue-Position, wäre optimistischer. Dafür
   fehlen Buch- und Queue-Daten; das wird nicht angenommen.
   - Selbst ein optimistisches Modell könnte die flache Abprallkurve nicht ändern: Der Mechanismus fehlt, nicht nur die Ausführung.
3. **Was nicht abgeleitet wird:** keine Variante mit anderen σ, Stops oder Zielen, kein „nur ab b ≥ 3“. Das wäre Suche nach Sicht.

## Folgerung

- **G06 ist verworfen.**
- **Bilanz Studien 2–4** (32 Konfigurationen):
  - Umkehr auf Minuten-, 30-min- und Tagesskala sowie S/R-Gedächtnis zeigen auf DEV nach Kosten keinen handelbaren Edge.
  - Die beobachteten Brutto-Effekte sind klein (G05, G20) oder fehlen ganz (G06, G08, G11).
