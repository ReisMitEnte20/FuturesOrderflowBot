# H14 – Ergebnisse (2026-12-10)

Register (vor dem Lauf eingefroren): [LUCID_H14_REGISTER.md](LUCID_H14_REGISTER.md). Lauf `h14-20261210-222615` (identisch zu `h14-20261210-222211`, nur bessere Replay-Beispiele),
Daten lokal unter `artifacts/strategy-research/lucid-h14-runs/` (nicht im Repo). Dashboard: `http://127.0.0.1:5899/backtesting?view=results&h14=h14-20261210-222615`.

## Entscheidung: kein Kandidat – Stopp

Keine der vier Ideen wurde in irgendeinem der acht Auswertungsmonate (April–November) vom Walk-Forward freigegeben (0 von 8 je Idee). Damit erfüllt keine die Stufe-A-Hürde.
Zur Einordnung wurde die feste Konfiguration mit dem höchsten Netto (H4b, 3 Trades) durch die Konten gerechnet – **nicht qualifiziert**.

## Kontrollpunkte (alle erfüllt)

| Prüfung | erwartet | Ergebnis |
|---|---|---|
| V1 fortlaufend, 1 MNQ, 0,50 USD/Seite, 1 Tick | 142 / 3.849,50 | 142 / 3.849,50 |
| A/R0 30 Tage, 1 Tick | 9 von 165 | 9 von 165 |
| B/R0 30 Tage, 1 Tick, verloren/blockiert | 15 von 165, 0/0 | 15 von 165, 0/0 |
| B/R0 offene Fenster: Median fehlender Betrag inkl. Consistency | 2.406,75 | 2.406,75 |
| zusätzliche B-Pässe: entscheidende Markttage | 2 | 2 |
| kein Zukunftswissen (jedes Signal neu mit Kerzen nur bis zur Signalkerze) | 28.608 | 28.608 |

## Konten ab 01.04.2026 (3 MNQ, bestanden · verloren · blockiert, 1 Tick)

| Modell | 7 Tage | 14 Tage | 21 Tage | 30 Tage |
|---|---|---|---|---|
| A/R0 (V1) | 0 · 0 · 0 | **0 · 0 · 0** | 2 · 0 · 0 | 9 · 0 · 0 |
| B/R0 (V1 + OIP-P) | 0 · 0 · 0 | **0 · 0 · 0** | 11 · 0 · 0 | 15 · 0 · 0 |
| H4b allein (nicht qualifiziert) | 0 · 0 · 0 | 0 · 0 · 0 | 0 · 0 · 0 | 0 · 0 · 0 |
| V1 + H4b (nicht qualifiziert) | 0 · 0 · 0 | 0 · 0 · 0 | 2 · 0 · 0 | 9 · 0 · 0 |

Starts: 160 / 155 / 150 / 143 vollständig beobachtbar (8 / 13 / 18 / 25 nicht beobachtbar). 2 und 3 Ticks: gleiche Pässe; V1 + H4b hat bei 2/3 Ticks 1 blockiertes Konto (7 und 14 Tage).
14 Tage, offene Fenster: Median fehlend A/R0 2.524,50 · B/R0 2.553,00; Median Netto A/R0 +630,00 · B/R0 +592,50 (1 Tick).
Größenmodelle S1 (300 USD Risiko) und S2 (5 MNQ) für H4b: 0 Pässe in allen Horizonten.

## Stufe A (1 MNQ, April–November, fest, 1 Tick)

| Konfig. | Trades | Tage | Netto | PF | je Trade | ohne 3 beste Tage |
|---|---|---|---|---|---|---|
| H1a / H1b / H1c | 259 / 485 / 350 | 128 / 150 / 142 | −324,00 / −1.346,50 / −95,50 | 0,95 / 0,87 / 0,99 | −1,25 / −2,78 / −0,27 | −998 / −1.960 / −770 |
| H2a / H2b / H2c | 31 / 38 / 18 | 27 / 32 / 15 | −119,50 / +27,50 / +201,00 | 0,81 / 1,04 / 1,89 | −3,85 / +0,72 / +11,17 | −395,50 / −255,50 / −61,50 |
| H3a / H3b / H3c | 260 / 140 / 871 | 105 / 72 / 168 | −858,00 / −255,00 / −2.667,00 | 0,72 / 0,86 / 0,79 | −3,30 / −1,82 / −3,06 | −1.150 / −532 / −3.254 |
| H4a / H4b / H4c | 24 / 3 / 585 | 22 / 3 / 162 | +10,00 / +57,50 / +231,50 | 1,02 / 2,19 / 1,02 | +0,42 / +19,17 / +0,40 | −239 / −48,50 / −570 |

Bei 2 Ticks ist keine a/b-Konfiguration mit ≥ 40 Trades positiv. Jede positive Zeile wird ohne die drei besten Tage negativ.
Zerlegung gegen die Kontrolle (1 Tick, je Trade): H1a – mit der Kontrolle geteilte Einstiege −3,47, nur von der Kontrolle genommene +0,50 (der Delta-Filter wählt die schlechteren);
H3a – geteilte −1,90, nur Kontrolle −3,31 (Kompression filtert etwas besser, beide negativ); H2a/H4a – zu wenige Trades (11/8 geteilt) für eine Aussage.
Zusätzliche profitable Tage ohne V1-Gewinn gibt es (z. B. H1a 50 Tage), aber die Verlusttage überwiegen netto.

## Grenzen

- Alle 448 Sessions sind bekannte Forschungshistorie; der Walk-Forward schützt vor Parameter-Zukunftswissen, ist aber kein Holdout. V1/OIP-P sind auf allen Daten entworfen (In-Sample-Vorteil).
- Gemeinsame Regel R ≤ 25 Punkte: H1 hat in New York dadurch praktisch keine Trades (Stop am 5-Kerzen-Extrem meist > 25 Punkte); H2 verliert viele Signale (Stop an der VA-Grenze zu weit).
  Das ist die eingefrorene Regel, kein nachträglich geänderter Parameter – H1 in New York ist damit **nicht beurteilt**.
- 1m-Footprint = Minutensummen ohne Tickreihenfolge; Absorption beim Bruch und 4RxV-Einstiege sind nicht auswertbar. 15 Sessions ohne Vorsession-Value-Area (H2 dort nicht auswertbar).
- Offene Verluste während des Tages sind bei Lucid nicht dokumentiert (Szenario: Hauptwert offen-sicher, Spanne realisiert bis offen-maximal). Intrabar mehrdeutige Fenster: 0.

## Was das für das 14-Tage-Ziel bedeutet

Kein bestehendes oder neues Signal hat auf diesen Daten **je** in 14 Kalendertagen bestanden – auch V1 und B/R0 nicht (auf allen 165 Eval30-Starts ebenfalls 0 bis Tag 14).
Mit 3 MNQ verdient B/R0 in 14 Tagen im Median ≈ +590 USD; nötig sind 3.000 bei höchstens 40 % an einem Tag. Der Abstand ist ein Faktor ≈ 5 – ihn über die Größe zu schließen
hat Eval30 (R2) bereits mit verlorenen Konten bezahlt. Ein 14-Tage-Pass erfordert einen deutlich stärkeren Vorteil je Tag, nicht mehr Kontrakte.
