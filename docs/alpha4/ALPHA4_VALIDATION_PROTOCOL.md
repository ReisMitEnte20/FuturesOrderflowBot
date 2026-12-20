# ALPHA IV – Validierungsprotokoll (vorregistriert 2026-12-15, vor dem ersten Ergebnislauf)

Gilt für jede neue Hypothese in `ALPHA4_HYPOTHESIS_REGISTER.md`. Nachträge nur datiert am Ende.

## 1. Zeitliche Aufteilung je Datenklasse

| Klasse | Entwicklung (Suche erlaubt) | Validierung (einmal je Hypothese, keine Rückkopplung) | Versiegelt (nur Endkandidaten, einmal) |
|---|---|---|---|
| D/E Tagesdaten (QQQ/NDX/SPY/VIX/FRED) | Beginn der Historie – 2016-12-31 | 2017-01-01 – 2021-12-31 | 2022-01-01 – 2026-12-13 |
| C NQ-Tagesdaten | Beginn – 2016-12-31 | 2017 – 2021 | 2022-01-01 – 2026-12-13 |
| C NQ/MNQ-Stunden-/5m-Daten (frei, ca. 2 Jahre) | erste 60 % der verfügbaren Tage | übrige Tage bis 2026-12-13 | **keine** (zu kurz; explizit kein Holdout) |
| B/F MNQ 2026 (448/450 Sessions) | – | nur explorativ | **nie Holdout** (bereits beforscht) |
| A echte Ticks | nach Data-Engine-Jahreslauf neu festzulegen (Nachtrag) | | |
| Alle MNQ/NQ ab 2026-12-14 | – | – | Forward, nur registrierte Shadow-Tests |

Die versiegelten Daten werden je Endkandidat genau einmal geöffnet. Jede Öffnung wird im Experiment-Register protokolliert.

## 2. Forschungsbudget und Registrierung

- **Screening:** je Hypothese höchstens **24 Konfigurationen**, vorab im Register aufgelistet (Raster begründet aus dem Mechanismus, kein kartesisches Gesamtprodukt).
- **Vertiefung:** höchstens **48 weitere** Konfigurationen je Hypothese und nur, wenn das Screening das Kriterium erfüllt.
- **Gesamtbudget ALPHA IV:** höchstens **1 500** neue Konfigurationen.
- Jede Konfiguration wird mit Hash (Daten + Parameter + Code-Version) im Experiment-Register gespeichert, auch abgebrochene und verworfene.
- Die bereits in ALPHA I–III verbrauchten Freiheitsgrade (siehe `WHAT_WE_ALREADY_TRIED.md`) werden bei Deflated Sharpe und Reality Check als zusätzliche Versuche mitgezählt, sofern dieselbe Datenbasis betroffen ist.

## 3. Mindestanforderungen je Strategieklasse (Entwicklung → Validierung)

| Klasse | Mindeststichprobe | Kostenhürde | Weitere Pflicht |
|---|---|---|---|
| Intraday auf Minuten-/Stundenkerzen | ≥ 100 Trades Entwicklung, ≥ 40 Validierung | Netto > 0 bei 2 Ticks je Seite + 0,50 USD | ohne beste 5 Tage weiterhin Netto > 0 |
| Tagesfrequenz-Ereignis (z. B. Kalender, Makro) | ≥ 150 Ereignisse Entwicklung, ≥ 50 Validierung | Netto > 0 bei 2 Ticks (in MNQ-Ticks umgerechnet) | Effekt in beiden Hälften der Entwicklung gleichgerichtet |
| Filter auf P0 | ≥ 30 entfernte Trades | P0-Netto steigt bei 1 **und** 2 Ticks | verpasste Gewinner und Frequenzverlust ausgewiesen |
| Kontoregel / Positionsgröße | gesamte verfügbare Startfenster | – | Vergleich auf identischen Startfenstern, nicht überlappende Fenster getrennt |

## 4. Statistische Prüfungen (Pflicht für jeden Kandidaten ab Stufe D)

1. **Event Study (Stufe C):** Forward-Returns nach Ereignis für die je Frequenz sinnvollen Horizonte, Mittel, Median, MFE/MAE, Barrieren-Wahrscheinlichkeit. Kontrolle: gleiche Uhrzeit bzw. gleicher Wochentag und Volatilitäts-Terzil, zufällig gezogen (1 000 Ziehungen, Seed 4242). Kriterium: Ereignismittel liegt außerhalb des 95-%-Bands der Kontrollen **und** ist ökonomisch größer als 2× Round-Trip-Kosten.
2. **Signifikanz:** Block-Bootstrap über ganze Handelstage (Blocklänge 5 Tage, 10 000 Ziehungen, Seed 4242) für die Netto-Erwartung. Holm-Korrektur innerhalb einer Hypothesenfamilie, Benjamini-Hochberg (q = 0,10) über alle ALPHA-IV-Hypothesen.
3. **Snooping:** Für den jeweils besten Kandidaten einer Familie White Reality Check bzw. Hansen SPA über alle Konfigurationen der Familie; Deflated Sharpe Ratio mit der Gesamtzahl der Versuche (inkl. Altlast, soweit dieselben Daten).
4. **Robustheit:** ohne besten 1/3/5/10 Trades und Tage, ohne beste Woche und ohne besten Monat; Leave-One-Year-Out (Tagesdaten) bzw. Leave-One-Month-Out (2026); Kosten 0–5 Ticks; Gebühren 0,39/0,50/0,62; Parameter-Nachbarschaft (±1 Rasterschritt darf das Vorzeichen nicht drehen); verspäteter Fill (+1 Kerze).
5. **Kausalität:** automatischer Test – zukünftige Daten ab Zeitpunkt t verändern oder entfernen; kein Signal vor t darf sich ändern. Schlägt der Test fehl, ist das Modell ungültig.
6. **Effektive Stichprobe:** überlappende Evaluation-Startfenster werden nie als unabhängig gezählt. Ausgewiesen werden zusätzlich nicht überlappende Fenster und die Zahl unterschiedlicher entscheidender Markttage.

## 5. Erlaubte Modellkomplexität

- Regelbasiert: höchstens 3 freie Parameter je Hypothese im Screening.
- ML nur, wenn ≥ 1 000 gelabelte Ereignisse in der Entwicklung vorliegen; nur chronologische, gepurgte Splits mit Embargo; Benchmark gegen die einfachste Regel; Brier-Score, Kalibrierung und Netto nach Kosten Pflicht. Auf ~130–170 P0-Trades wird kein ML-Modell trainiert.
- Jedes komplexe Modell tritt gegen eine einfache Alternative an; gewinnt es nicht nach Kosten in der Validierung, wird es verworfen.

## 6. Entscheidungsstufen

1. interessante historische Beobachtung (Event Study auffällig)
2. Forschungs-Hypothese (registriert, Kriterium definiert)
3. historischer Kandidat (Entwicklung + Validierung bestanden, Kosten und Robustheit ok)
4. ausreichend geprüfter Shadow-Kandidat (zusätzlich versiegelte Daten bestanden **und** Prop-Simulation nicht schlechter als P0 bei Kontoverlusten)
5. unabhängig vorwärts bestätigter Kandidat (nur nach Forward-Daten ab Freeze)

Status-Etiketten im Leaderboard: UNTESTED, EXPLORATORY, REJECTED, PROMISING, INSUFFICIENT_DATA, SHADOW_ONLY, FORWARD_VALIDATED.
**PROMISING** setzt Stufe 3 voraus. **SHADOW_ONLY** setzt Stufe 4 voraus.

## 7. Abbruchkriterien

- Eine Hypothese wird verworfen, sobald das Event-Study-Kriterium in der Entwicklung nicht erfüllt ist; weitere Parameter werden dann nicht gesucht.
- Eine Familie wird geschlossen, wenn alle registrierten Hypothesen verworfen sind; eine Wiederaufnahme braucht einen neuen Mechanismus oder neue Daten (Nachtrag).
- Ist das Gesamtbudget erreicht, werden keine neuen Konfigurationen erzeugt; dann folgen nur noch Datenbeschaffung, Literatur und Vorbereitung.

## 8. Endgültige Auswahlregel

Ein neuer Kandidat ersetzt P0 oder ergänzt P0 nur, wenn alle folgenden Punkte erfüllt sind:
- Stufe 4 erreicht.
- Auf identischen Startfenstern gegenüber P0 **gleich viele oder weniger FAILED-Konten** und mindestens gleich viele PASSED bis Tag 60 bei 1 **und** 2 Ticks.
- Im versiegelten Zeitraum Netto > 0 bei 2 Ticks.

Erfüllt keiner diese Punkte, bleibt P0 Referenz. Das Ergebnis lautet dann ausdrücklich „nichts Besseres gefunden“.
