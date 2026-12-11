# Variantenstudie X30 – V1 / V1 + OIP-P mit Ausstieg, Größe und eigenem Tagesstopp

Eingefroren am 2026-12-10, **vor dem ersten Lauf**. Konfiguration: [`config/propfirms/lucid-x30.json`](../config/propfirms/lucid-x30.json). Nur Simulation – keine Orders.

## Anlass

Eval30 zeigte für B/R2 (V1 + OIP-P, geplantes Risiko ≤ 450 USD je Trade) viele Pässe, aber auch Tage mit −1.148 bis −1.200 USD (drei Stops an einem Tag, z. B. 21.04.).
„450 USD je Trade“ begrenzt nur das **geplante** Risiko eines Trades, nicht den Tag. Neu: ein **eigener Tagesstopp** der Strategie (unabhängig von der Lucid-DLL 1.200):
Ist das eigene Tagesbudget verbraucht, kein neuer Trade; ein Trade wird nur so groß, dass sein geplantes Risiko ins Restbudget passt (Gewinne des Tages erhöhen das Restbudget).
Realisierte Verluste können das Budget durch Slippage/Gaps übersteigen – das wird gemessen („größter Tagesverlust“).

## Raster (alle Kombinationen, 2 × 3 × 5 × 4 = 120 Varianten)

| Dimension | Werte |
|---|---|
| Signal | A = NY POC V1 · B = V1 + OIP-P (unverändert, Ergänzung nur vor dem V1-Einstieg) |
| Ausstieg | E0 = bisher (Ziel 2R bis Close-Out) · E1 = Struktur-Trailing ab +1R ohne festes Ziel · E2 = Ziel 2R, max. 30 Minuten |
| Größe | F3 = 3 MNQ fest · F5 = 5 MNQ fest · R300 / R450 / R600 = geplantes Risiko je Trade in USD (Stopweite ab Signalkurs + 2 USD Kosten je Kontrakt, max. 30) |
| Eigener Tagesstopp | D0 = keiner · D450 · D600 · D900 USD |

Alle anderen Regeln wie Eval30 (LucidFlex 50K, DLL 1.200, MLL 2.000 EOD, Consistency 40 %, offener Verlust „sicher“, Gebühr 0,50/Seite, Slippage 1 und 2 Ticks, 3 Ticks Stress nur für die Auswahl).
Neue Indikatoren werden hier **nicht** ergänzt: Die vier neuen Ideen aus H14 hatten auf denselben Daten keinen Vorteil.

## Zeitliche Trennung und Auswahl (vorab)

- **Entwicklung:** Fenster, die bis 31.07.2026 vollständig enden. **Prüfung:** Fenster mit Start ab 01.08.2026. Fenster dazwischen zählen zu keinem Teil (keine Information über die Grenze).
- **Punktzahl je Variante (nur Entwicklung, 30 Tage, Mittel aus 1 und 2 Ticks):** Pässe − 3 × verlorene Konten − 1 × blockierte Konten.
- Die Variante mit der höchsten Punktzahl wird ausgewählt (Gleichstand: weniger verloren, dann kleinerer größter Tagesverlust, dann Schlüssel alphabetisch) und **nur einmal** auf der Prüfung
  gegen A/R0, B/R0 und B/R2 (= B-E0-R450-D0) auf identischen Starts berichtet: 14/21/30 Tage, 1/2/3 Ticks, mit Spanne der Intrabar-Reihenfolge und Funded (60 Tage, nur spätere Daten).
- Mehrfachtest: 120 Varianten auf bekannten Daten – die Bestenliste über alle Daten ist **in-sample** und wird nur so gekennzeichnet gezeigt.

## Erfolgskriterium (vorab)

Die ausgewählte Variante ist ein Kandidat zur weiteren Beobachtung, wenn sie auf der **Prüfung** bei 1 und 2 Ticks (30 Tage) mehr Pässe als B/R0 hat, nicht mehr verlorene Konten als B/R0,
und weniger verlorene + blockierte Konten als B/R2. Sonst: kein Kandidat.
