# PULSE 24 – Ergebnisse Tranche 1 (Register PULSE24-R1)

Stand 2026-12-22. Lauf `R1` mit `src/TradingBot.Pulse24Lab` auf Commit 3707caaa (Kern) bzw. dem Folgecommit (nur Zählung der Ablehnungsgründe
und die Signal-Diagnose sind neu; die Trades sind identisch reproduziert). Ausgaben privat unter `F:\FOB-Alpha\pulse24\runs\R1\`
(`report_dev.{json,md}`, `trades_dev_S*.csv`, `signals_dev.{json,md}`, `decision_dev.json`, `tick_2026-12-03.json`).

## Kurzurteil

**Keine PULSE-24-Familie besteht das vorregistrierte DEV-Kriterium.** Alle fünf testbaren Familien sind schon **vor Kosten** negativ.
Nach Register §6 bleiben **VAL (07/2024–03/2025) und Holdout (04–12/2025) versiegelt** (vom Lab erzwungen: `VAL gesperrt … Vorstufe nicht bestanden`).
S3 (Absorption, echter Orderflow) ist mangels Ticktagen **nicht testbar**. PULSE 24 bleibt als Research-/Shadow-Kern verfügbar, ohne belegten Edge.

## 1. Was tatsächlich ausgeführt wurde

| Lauf | Daten | Status |
|---|---|---|
| DEV S1, S2, S4, S5, S6 (primärer Exit, 1 Tick, 0,50 USD/Seite, max. 5/Tag) | NQ 1m 24h, 386 CME-Handelstage 03.01.2023–28.06.2024 (Klasse D) | **ausgeführt** |
| Robustheit je Familie: 2/3 Ticks, Ziel-zuerst, +1 Bar, max. 3/Tag, ohne 3/5/10 beste Tage, Tages-Block-Bootstrap (5.000), Monte Carlo 250 Tage (5.000 Pfade), Zufallskontrolle K0 (200 Seeds) | dto. | **ausgeführt** |
| Exit-Raster E1–E6 und Management M0–M8 auf denselben Einstiegen (explorativ) | dto. | **ausgeführt** |
| Portfolio S1+S2+S4+S5+S6 (1 Position, Priorität S4 > S6 > S1 > S2 > S5) | dto. | **ausgeführt** (beschreibend) |
| Signal-Diagnose: jedes Signal unabhängig, ohne Tageslimit, je CME-Segment (explorativ, nicht konfirmatorisch) | dto. | **ausgeführt** |
| Funktionsprüfung aller sechs Familien inkl. S3 mit echtem Delta | MNQZ6 03.12.2026, 1.355 Minuten aus 3,57 Mio. echten Trades (Klasse B) | **ausgeführt** (1 Tag, kein Beweis) |
| VAL, Holdout | – | **versiegelt** (Kriterium nicht erreicht) |
| P0/P1 auf Pfad H | – | **nicht rechenbar** (P0 braucht Footprint-Profil; OIP-P auf Kaggle nicht bestätigt, H4-O01) |

## 2. DEV-Ergebnisse (primärer Exit, nach allen Kosten)

| Familie | Trades | /Tag | L / S | Treffer | PF | **Netto USD** | Brutto USD/Trade | Netto/Trade | Median | MaxDD | Bootstrap-p | DEV |
|---|---:|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| S1 Momentum Expansion | 1.811 | 4,69 | 915 / 896 | 41,4 % | 0,84 | **−3.068,50** | −0,69 | −1,69 | −8,00 | 3.548 | 1,000 | nein |
| S2 Momentum Pullback | 1.357 | 3,52 | 664 / 693 | 38,6 % | 0,78 | **−3.473,50** | −1,56 | −2,56 | −21,50 | 3.632 | 1,000 | nein |
| S4 Liquidity Sweep | 1.544 | 4,00 | 721 / 823 | 40,1 % | 0,87 | **−2.387,00** | −0,55 | −1,55 | −21,50 | 2.803 | 0,996 | nein |
| S5 Transient-Impact-Reversal | 650 | 1,68 | 348 / 302 | 38,6 % | 0,77 | **−1.832,50** | −1,82 | −2,82 | −21,50 | 1.909 | 1,000 | nein |
| S6 Directional-Change (θ-Exit) | 1.911 | 4,95 | 929 / 982 | 47,8 % | 0,72 | **−3.399,00** | −0,78 | −1,78 | −7,00 | 3.484 | 1,000 | nein |
| Portfolio (alle fünf) | 1.908 | 4,94 | – | 44,9 % | 0,76 | −3.660,50 | – | – | – | 3.879 | – | – |

Holm (m = 5): alle adjustierten p = 1,000. Kosten je Round Trip ≈ 1,00 USD Gebühren + 0,50–1,00 USD Slippage.

Weitere Kennzahlen (DEV): Ø Gewinn/Verlust S1 21,1/−17,8 · S2 23,6/−19,0 · S4 26,8/−20,5 · S5 24,2/−19,8 · S6 9,8/−12,4 USD.
Längste Verlustserie 9–14 Trades. Schlimmster Intraday-DD 64–100 USD (Tagesverlustgrenze 60 USD + laufender Trade). Ø Haltedauer 11–36 min,
Zeit im Markt 2,7–12,1 %. Tage ohne Trade: S1 6, S2 10, S4 0, S5 66, S6 0. Wochentage: alle negativ. Monate: 14–16 von 18 je Familie negativ.

### Robustheit (DEV, Netto USD)

| Familie | 1 Tick | 2 Ticks | 3 Ticks | Ziel zuerst | +1 Bar | max. 3/Tag | ohne 3 / 5 / 10 beste Tage | K0 Median / 95 % | MC 250 T Median / P(Verlust) |
|---|---:|---:|---:|---:|---:|---:|---|---|---|
| S1 | −3.069 | −4.763 | −6.415 | −2.968 | −3.303 | −1.837 | −3.456 / −3.667 / −4.138 | −3.680 / −2.404 | −1.987 / 99,8 % |
| S2 | −3.474 | −4.731 | −5.972 | −3.322 | −2.921 | −2.491 | −3.800 / −3.977 / −4.351 | −2.713 / −1.298 | −2.250 / 100 % |
| S4 | −2.387 | −3.736 | −4.990 | −1.630 | −2.721 | −1.511 | −2.683 / −2.872 / −3.296 | −3.124 / −1.399 | −1.555 / 99,2 % |
| S5 | −1.833 | −2.368 | −2.839 | −1.126 | −1.163 | −1.572 | −2.055 / −2.178 / −2.468 | −1.414 / −421 | −1.184 / 99,6 % |
| S6 | −3.399 | −4.785 | −6.346 | −3.277 | −3.018 | −2.381 | −3.688 / −3.836 / −4.083 | −3.867 / −2.956 | −2.199 / 100 % |

S1, S4 und S6 liegen etwas über dem Median der Zufallskontrolle K0, aber deutlich unter deren 95-%-Quantil. S2 und S5 sind schlechter als Zufall.
Die Ergebnisse hängen nicht an Ausreißern: ohne die besten Tage wird alles nur negativer. Die Intrabar-Reihenfolge ist kaum relevant
(2–15 mehrdeutige Bars je Familie; „Ziel zuerst“ verbessert um höchstens 760 USD).

## 3. Signal-Diagnose je CME-Segment (explorativ, DEV, jedes Signal unabhängig, ohne Tageslimit)

Das Tageslimit (5 Einstiege je CME-Börsentag ab 17:00 CT) verbraucht sich bei S1 und S6 schon in Globex-Eröffnung und Asien
(S6 handelt im Familientest **nur** 17:00–02:00 CT; 24.982 Ablehnungen „Tageslimit“). Deshalb hier die Signale ohne Limit:

| Familie | Signale | Brutto USD/Signal | Netto USD/Signal | Segmente mit Netto > 0 (n) |
|---|---:|---:|---:|---|
| S1 | 8.341 | −0,99 | −1,99 | NY-Open +4,61 (176), Close +0,53 (94) |
| S2 | 1.694 | −1,19 | −2,19 | US-Premarket +0,94 (109), Afternoon +0,23 (86), Post-Close +0,43 (14) |
| S4 | 2.032 | −0,57 | −1,57 | Afternoon +3,75 (56), Close +5,24 (17) |
| S5 | 814 | −1,36 | −2,36 | Globex-Eröffnung +1,47 (56) |
| S6 | 29.236 | −0,97 | −1,97 | keines |

Alle positiven Zellen sind **nachträglich** aus 45 Segment-Zellen gewählt, mit kleinem n. Bei der Bonferroni-Schranke für 45 Zellen
ist keine signifikant. Das ist **kein Kandidat**. Höchstens S1 „NY-Open“ wäre eine neue, vorzuregistrierende Hypothese für Daten, die noch niemand gesehen hat
(Forward ab 14.12.2026 bzw. eine neue Ticks-Historie). Vollständige Tabelle: `F:\FOB-Alpha\pulse24\runs\R1\signals_dev.md`.

**S6 (Directional Change):** Mit θ = 2·ATR60 und symmetrischem θ-Stop/-Ziel liegt die Trefferquote bei 47–48 % (Break-even vor Kosten wäre 50 %).
Das Overshoot-Gesetz (L26) lässt sich auf MNQ-1m-Schlusskursen **nicht** als Fortsetzungsvorteil handeln.

## 4. Exit und Management (explorativ, DEV, dieselben Einstiege)

Exit-Raster, Netto USD (PF):

| Familie | E1 20/30 | E2 30/40 | E3 40/60 | E4 40/80 | E5 Vola | E6 strukturell |
|---|---:|---:|---:|---:|---:|---:|
| S1 | −4.353 (0,67) | −4.335 (0,74) | −3.069 (0,84) | **−2.977 (0,85)** | −4.553 (0,61) | −3.868 (0,74) |
| S2 | −4.080 (0,60) | −3.687 (0,72) | −3.474 (0,78) | **−3.303 (0,80)** | −4.364 (0,69) | −3.751 (0,63) |
| S4 | −3.257 (0,71) | −2.710 (0,81) | −2.387 (0,87) | −1.806 (0,91) | **−740 (0,96)** | −1.686 (0,90) |
| S5 | −1.815 (0,63) | −1.743 (0,72) | −1.833 (0,77) | −1.974 (0,76) | −1.420 (0,78) | **−345 (0,91)** |
| S6 (fest statt θ) | −3.468 (0,74) | −4.029 (0,76) | −3.863 (0,81) | −3.883 (0,81) | −3.503 (0,71) | −3.489 (0,69) |

Breitere Stops/Ziele schaden am wenigsten; **keine Stopweite und kein Ziel macht eine Familie positiv**. Am stabilsten (am wenigsten negativ über
alle Familien) ist E4 40/80 bzw. die volatilitäts- oder strukturbasierte Variante. Das ist eine Beschreibung, keine Empfehlung.

Management auf E3 (Netto USD; „gekillt“ = Gewinner unter M0, die durch BE/Trail schlechter enden; „verbessert“ = Verlierer unter M0, die besser enden):

| Familie | M0 | BE +20 | **BE +30** (gekillt / verbessert) | BE +40 | BE kostenbereinigt +30 | Trail fest 30 | Trail ATR | Trail strukturell | stufenweise |
|---|---:|---:|---|---:|---:|---:|---:|---:|---:|
| S1 | −3.069 | −3.901 | −3.492 (160 / 191) | −3.212 | −3.408 | −3.450 | −3.954 | −3.754 | −3.538 |
| S2 | −3.474 | −3.792 | −4.043 (124 / 176) | −3.725 | −3.915 | −4.438 | −4.183 | −4.330 | −4.297 |
| S4 | −2.387 | −2.375 | −2.434 (137 / 217) | −2.419 | −2.472 | −2.342 | −2.279 | −2.557 | **−2.175** |
| S5 | −1.833 | **−1.277** | −1.792 (56 / 81) | −1.737 | −1.767 | −1.538 | −1.468 | −1.687 | −1.526 |
| S6* | −3.863 | −4.133 | −4.133 (172 / 191) | −3.868 | −4.074 | −4.044 | −3.781 | −3.991 | −4.288 |

\* S6 hier mit festem E3 statt θ-Exit. Offener Gewinn, der unter M0 zurückgegeben wird: Ø MFE 33–43 Ticks, davon Ø 15–21 Ticks nicht realisiert.

- **Hilft Break-even ab 30 Ticks?** Nein. BE +30 verbessert zwar 81–217 Verlierer je Familie, kostet aber 56–172 spätere Gewinner. Netto wird es bei S1, S2, S4, S6 schlechter
  und bei S5 nur minimal besser.
- **Hilft Trailing?** Nicht verlässlich. Bei S4 und S5 ist es leicht besser als das feste Ziel, bei S1, S2 und S6 schlechter. Bei keiner Familie dreht das Vorzeichen.

## 5. Funktionsprüfung echter Ticktag 03.12.2026 (kein Beweis)

1.355 Minuten aus 3,57 Mio. echten Trades. Status-Verteilung: S1/S2 „Daten unzureichend“ (RelVol braucht 10 Vortage), S3 1.296 Bars „wartet“
mit **echtem Delta** (0 Signale), S4 3 Signale, S5 „unzureichend/wartet“, S6 67 Signale. Gehandelt (mit Gate): S4 3 Trades +36,50 USD,
S6 3 Trades −68,00 USD (danach Tagesverlustgrenze). Damit ist belegt, dass der Kern auf echten Ticks läuft, fehlende Vorgeschichte sichtbar meldet
und S3 nichts erfindet. Über die Profitabilität sagt ein einzelner Tag nichts aus.

## 6. Vergleich mit P0 (B/R0) und P1 (Short-only)

| Strategie | Datenbasis | Trades | Netto (1 Tick) | Bemerkung |
|---|---|---:|---:|---|
| P0 B/R0 | 448 Sessions 2026 (London/NY-Fenster, Klasse C) | 172 | +4.386 USD | DSR 0,05 bei N ≈ 15.800; Pässe auf wenigen Markttagen |
| P1 Short-only | dto. | 86 | +4.553 USD | Shadow-Test, im Rauschen |
| PULSE 24 (beste Familie S4) | NQ 1m 24h 2023–06/2024 (Klasse D) | 1.544 | −2.387 USD | brutto negativ |

**Nicht direkt vergleichbar** (andere Daten, andere Jahre, andere Instrument-Basis). P0/P1 lassen sich auf Pfad H nicht rechnen.
Zu Eval-Konten (Fragen 18–20) gibt es für PULSE 24 nichts zu modellieren: Bei negativem Erwartungswert wäre eine Konto-Simulation nur Rauschen.

## 7. Grenzen

- Pfad H ist NQ (nicht MNQ), rolladjustiert, aus einer Kaggle-Quelle mit Herkunftsvorbehalt (ALPHA IV auditiert). MNQ ist dünner; die Slippage-Annahme ist eher optimistisch.
- 1m-Bars: Intrabar-Reihenfolge unbekannt (konservativ Stop zuerst; Einfluss klein, siehe Robustheit).
- RelVol braucht 10 Vortage. Die 5-Einstiege-Grenze verschiebt die Familien in die ersten Stunden des Börsentags; die Diagnose in §3 zeigt, dass dies das Urteil nicht ändert.
- Orderflow-Hypothesen (S3, Delta-Merkmale, OFI) sind mangels echter Tick-Historie **offen, nicht widerlegt**.
