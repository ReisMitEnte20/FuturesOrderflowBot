# LucidFlex 50K – 60 Tage (E60) und Idee „Rauschband“ – Ergebnisse

Stand 2026-12-11. Register: `docs/LUCID_E60_REGISTER.md`. Läufe: `e60-20261211-010405` (nur Fortführung),
`e60-20261211-011303` (Fortführung + Rauschband, maßgeblich; deterministisch identisch mit `e60-20261211-010934`).
Nur MNQ, nur Simulation. Alle Daten sind mehrfach verwendete Forschungshistorie (kein Holdout).

## Teil 1 – Kontrolle und Fortführung

- **Kontrolle Tag 30:** alle 12 Läufe (6 Modelle × 1/2 Ticks) reproduzieren den gespeicherten Lauf `e30-20261210-192233` **je Start** ohne Abweichung,
  darunter A/R0 9 bestanden / 156 offen und B/R0 15 / 150, je 0 verloren, 0 blockiert, dieselben 165 Starts.
- Fair-60-Starts (ergebnisunabhängige Regel, 60-Tage-Fenster ohne Lücke): **129** (20.03.–18.09.2026). Davon bestehen bis Tag 30 nur A 0 und B 2 –
  die 30-Tage-Pässe stammen fast alle aus Starts im Januar und ab 21.09.

### Der vereinbarte Satz (1 Tick, alle 165 Starts)

- **B/R0 (NY-POC + Eröffnungs-Pullback · 3 MNQ fest):** Von den 150 offenen Konten an Tag 30 bestanden bis Tag 60 nachträglich **66**; **0** gingen verloren;
  **1** war nach der vereinbarten Definition festgefahren (zuletzt risikoblockiert); **69** waren an Tag 60 weiter offen; bei **14** endete die verwertbare Beobachtung vorher. (Summe 150.)
- **A/R0 (NY-POC · 3 MNQ fest):** von 156 offenen: **51** bestanden, **0** verloren, **0** festgefahren, **89** weiter offen, **16** Daten fehlen. (Summe 156.)
- 2 Ticks: B 58 / 0 / 4 / 74 / 14; A 48 / 0 / 0 / 92 / 16.
- Übergänge B/R0 1 Tick: Tag 31–45 +34 bestanden (11 ab hier ohne Daten), Tag 46–60 +32 bestanden, 1 neu risikoblockiert (3 weitere ohne Daten).
- **Konzentration:** Die 66 nachträglichen B-Pässe fallen auf 9 Passtage und hängen an **3 entscheidenden (besten) Tagen**: 20.10. (28), 31.07. (22), 25.06. (16).
  Starts März–Mai blieben fast alle offen. Das sind keine 66 unabhängigen Erfolge.

### Stichtage (Pässe von N; verloren / zuletzt risikoblockiert / Daten fehlen)

| Modell | Tag 14 | Tag 30 | Tag 45 | Tag 60 (alle 165) | Tag 60 (fair 129) |
|---|---|---|---|---|---|
| A/R0 1 Tick | 0 | 9 | 38 | **60** · 0/0/16 | 40 · 0/0/0 |
| A/R0 2 Ticks | 0 | 9 | 33 | 57 · 0/0/16 | 37 |
| B/R0 1 Tick | 0 | 15 | 49 | **81** · 0/1/14 | **59** · 0/1/0 |
| B/R0 2 Ticks | 0 | 15 | 46 | **73** · 0/4/14 | **51** · 0/4/0 |
| B/R1 (300 USD) 1 / 2 Ticks | 0 / 0 | 28 / 23 | 53 / 46 | 64 · 0/55 / 57 · 39/30 | 51 / 44 |
| B/R2 (450 USD) 1 / 2 Ticks | 5 / 5 | 47 / 39 | 58 / 55 | 74 · 1/54 / 71 · 33/37 | 66 / 63 |

**Tempo kostet:** Budget-Modelle sind bis Tag 30 schneller (B/R2 47 statt 15), aber bis Tag 60 gibt es weniger oder kaum mehr Pässe als bei B/R0. Dafür kommen
54–55 zuletzt risikoblockierte Konten hinzu, bei 2 Ticks außerdem 33–39 verlorene.

### Funded (Pässe bis Tag 60, 60 Tage spätere lückenlose Daten)

B/R0 1 Tick: 81 Pässe, 40 beobachtbar → 40 erste Auszahlung, 0 vorher verloren, 0 unentschieden; 41 nicht genug Daten.
2 Ticks: 73 → 35 beobachtbar → 26 Auszahlung, 0 verloren, 9 unentschieden; 38 ohne Daten.
Die Konten überlappen, und alles läuft auf Forschungshistorie. Daraus folgt **kein** robustes Monatseinkommen.

## Teil 3 – Recherche (Kurzfassung)

- **Bereits widerlegt oder ausgeschöpft** (Register): Failed Breakout / Sweep, Ausbruch + Retest, Trend-/VWAP-Pullback, Absorption, Delta-/CVD-Divergenz,
  Profil-Level außer NY-POC, Momentum + Volumen, Value-Area-Akzeptanz, Preis-pro-Delta, Gegenimpuls, Regime-Router, Tages-/Exit-/Größen-/Limit-Varianten.
- **Geprüft und gewählt (1 Idee):** Rauschband nach Zarattini/Aziz/Barbon (2024, SSRN 4824172, SPY 1m 2007–2024). Das ist ein tageszeit-normierter Ausbruch,
  geprüft nur zu den halben Stunden. Der Mechanismus laut Paper ist ein Ungleichgewicht, verstärkt durch Händler-Absicherung bei negativem Gamma.
  Für MNQ nur ohne Gap-Anpassung und mit Halten bis 11:55 übertragbar.
- **Verworfen ohne Lauf:** das Ausblenden extremer Eröffnungsbewegungen (Fung/Mok/Lam 2000; Grant/Wolf/Yu 2005). Es liegt zu nah an der widerlegten
  OR15-/Failed-Breakout-Familie und war schon im Paper nach Kosten schwach.
  Intraday-Momentum „erste → letzte halbe Stunde“ (Gao et al. 2018; Baltussen et al. 2021) ist nicht prüfbar, weil unsere Daten um 12:00 enden.
  Makro-Drift vor 10:00-Meldungen (Kurov et al. 2019) hat in unseren Daten nur rund 40 Ereignisse.
- **Gamma/Dealer-Positionierung:** interessant, mit unserem Bestand nicht prüfbar. Es gibt keinen freien point-in-time NDX/QQQ-Gamma-Verlauf.
  SqueezeMetrics bietet nur SPX täglich, und dessen Nutzungsbedingungen verbieten den Aufbau einer Datenbank. GEX wird nicht aus Kerzen erfunden.

## Teil 4 – Rauschband (NA)

### Stufe 1: allein, 1 MNQ, nach Kosten (NY, 206 auswertbare Tage, 14 ohne 14-Tage-Historie)

| Variante | Signale | Netto 1 / 2 Ticks | je Signal | ohne 3 beste Tage | an Tagen ohne V1 | vor / ab 01.08. | Monate im Plus |
|---|---|---|---|---|---|---|---|
| **Rauschband** | 161 | 1.741,50 / 1.580,50 | 10,82 / 9,82 | **−847,50 / −1.005,50** | 1.585 (97 Tage) | 228,50 / 1.513 | 8 von 11 |
| K1 Ausbruch ohne Tageszeit-Profil | 192 | 552 / 360 | 2,88 / 1,88 | −2.511,50 | 1.124,50 | 1.185 / −633 | 5 von 11 |
| K2 Richtung 09:30→10:00 | 206 | −833 / −1.039 | −4,04 / −5,04 | −4.228,50 | −1.531 | −1.564 / 731 | 4 von 11 |

Die Idee schlägt beide Kontrollen. Ihr Ergebnis hängt aber an 3 Tagen (09.06. +1.182, 05.11. +754, 27.07. +653), der größte Rückgang liegt bei 3.174 USD,
und es gibt drei starke Verlustmonate (März −1.136, Juni −1.978, August −447). **Gate Stufe 1 nicht bestanden.**

### Stufe 2: gemeinsames Konto (3 MNQ fest) gegen B/R0, Tag 60, alle 165 Starts – nur zur Information

| | Pässe | verloren | zuletzt risikoblockiert | neu bestanden / bisherige Pässe verloren | entscheidende Tage |
|---|---|---|---|---|---|
| B/R0 1 Tick | 81 | 0 | 1 | – | – |
| B/R0 + NA 1 Tick | 86 | **37** | 28 | +24 / −19 | 7 |
| B/R0 + NA 2 Ticks | 78 (Ref. 73) | **45** | 19 (Ref. 4) | +24 / −19 | 7 |
| A/R0 + NA 1 / 2 Ticks | 96 / 81 | 11 / 13 | 41 / 43 | +35 / −20 · +28 / −20 | 5 |

- Tag 14 / 30: B/R0 + NA 17 / 48 Pässe statt 0 / 15, aber mit 16 / 24 verlorenen Konten.
- Ohne die NA-Trades der zwei entscheidenden Tage (29.01., 29.07. bzw. 21.09.) hat B/R0 + NA 70–72 Pässe, also weniger als B/R0 (81 / 73), bei 48–56 verlorenen Konten.
- Zeitblöcke: Bei Starts vor dem 01.08. gibt es weniger Pässe als bei B/R0 (32 statt 40) und 37 verlorene Konten. Bei Starts ab dem 01.08. sind es mehr Pässe (54 statt 41) ohne Verluste.
  Der Zuwachs hängt also an einer Phase.
- **Vorab-Regel nicht erfüllt** (mehr verlorene und mehr blockierte Konten). **Entscheidung: verwerfen.**

## Was neue Daten konkret bringen würden

1. **Frische MNQ-Sessions nach dem 24.11.2026** (ATAS-Aufzeichnung London + NY fortführen): der einzige echte Test für V1/OIP-P und jede neue Idee.
2. **NY 19.–24.11. nachladen**: schließt die Lücke am Datenende (14–16 Konten „Daten fehlen“ bei Tag 60).
3. **Vollständiger Globex-Tag inkl. 16:00-Schluss** (nur für Ideen mit Gap oder Halten bis zum Schluss, z. B. das Original-Rauschband oder Intraday-Momentum zum Schluss) – keine Pflicht.
4. Gamma: kein freier, rechtmäßiger point-in-time-Verlauf für NDX bekannt; ATAS liefert das nicht.
