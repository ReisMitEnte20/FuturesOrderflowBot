# PROJECT ALPHA III – Taxonomie aller bereits untersuchten Ideen

Stand 13.12.2026 · Branch `research/alpha2-pair` · nur Lektüre der Projektdateien, **keine** neue Rechnung auf Marktdaten.
Zweck: Jede neue Idee wird zuerst hier eingeordnet. Liegt sie in einer Familie mit Urteil „negativ“, ist sie nur dann neu, wenn sie eine
**andere kausale Größe** prüft (nicht nur andere Schwellen, Level, Fenster oder Namen).

Quellen (alle unter `A:\Projects\FOB-alpha`): `docs/alpha/STRATEGY_CATALOG.md`, `RESEARCH_INVENTORY.md` (120 Einträge, IDs aus
`research/alpha/inventory/strategies.json`), `RESEARCH_GAPS.md`, `ALPHA-004_MECHANISMS.md` (M01–M37), `INDICATOR_CATALOG.md`
(ALPHA-007, F01–F46), `ALPHA2_LITERATURE.md` (N01–N07, ALPHA2-LIT-01), `ALPHA2_RESULTS.md` (P0–P5), `PROJECT_ALPHA.md`,
`PAPER_LIBRARY.md`, `research/alpha/papers/library.jsonl` (1.883 Zeilen), `alpha2_mechanism_matrix.csv`.

## Gemeinsame Rahmenbedingungen aller Untersuchungen

- Daten: MNQ, 448 Sessions (London 228 / NY 220), 02.01.–24.11.2026, 1m-Kerzen + 1m-Footprint (Bid/Ask je Preis), Intra-Minuten-Reihenfolge
  generiert. Echte Ticks nur London 03.12.2026. **Kein Holdout** – alle 448 Sessions sind mehrfach benutzt; dev/test-Splits sind beide bekannt.
- Getestete Konfigurationen insgesamt deutlich > 15.000: ALPHA-002 5.415 + ALPHA-008 10.003 + ALPHA-007 270 + ALPHA-003 252 + ALPHA-001 54 +
  ALPHA-004 27 + 120 Inventar-Varianten + 1.628 POI-Momentum-Zellen + 260 Smart-POI-Zellen + 35 Scalper-Zellen + 77 DTM-Vergleiche + ALPHA2 P0–P5.
- Urteilsschlüssel: **positiv** = besteht Mehrfachtest und Kosten; **negativ** = verworfen; **unklar** = Hinweis roh / zu wenig n / entartet /
  nur In-Sample; **blockiert** = Daten fehlen; **verweist** = nicht neu gerechnet, weil Duplikat.
- Bisher ist **kein** Signal-Mechanismus positiv. Die Referenz V1/B/R0 ist In-Sample-positiv, besteht die Mehrfachtest-Korrektur über die
  Gesamthistorie aber nicht (Holm 1,0, Reality Check p 0,74; DSR 0,05 bei N = 15.826).

## Überblick (Familie → Anzahl Untersuchungen → Gesamturteil)

| # | Mechanismus-Familie | Untersuchungen (≈, gezählt aus den Tabellen unten) | Gesamturteil |
|---|---|---:|---|
| A | Volumenprofil-Level / POI-Reaktion (POC, VAH/VAL, HVN) | 25 | 1 Referenz In-Sample (V1), sonst negativ |
| B | Leerstellen / LVN / Liquidity Void | 4 | negativ |
| C | Eröffnungsimpuls / ORB / Opening Drive / Rauschband | 19 | negativ (OIP-P klein, nicht signifikant); 2 entartet |
| D | Fehlausbruch / Failed Auction / Acceptance / Sweep / Retest | 24 | negativ; 1 Tick-Kandidat auf 1 Session (unklar) |
| E | Absorption / Exhaustion / Delta-Divergenz / Stacked Imbalance | 18 | negativ; Tick-Version blockiert |
| F | Kurzfrist-Momentum / Trendfolge (Preis, Delta, CVD) | 30 | negativ |
| G | Mean-Reversion / Fade / Bänder | 9 | negativ; Fade-Proof (generierte Ticks) unklar |
| H | Preiswirkung / Liquidität / informierter Fluss (λ, VPIN, PIN) | 11 | negativ (2 mit Gegenrichtung); 2 blockiert; 1 nie getestet |
| I | Volatilität / Regime / Kompression | 12 | negativ bzw. Null bestätigt |
| J | Sessionübergreifend / Overnight / Inventar | 12 | negativ; 1 ohne Trades; mehrere blockiert |
| K | Kalender / Uhrzeit-Saisonalität | 11 | negativ; M22 Hinweis roh; 4 blockiert, 3 zu kleine Fallzahl |
| L | Runde Zahlen / Stop-Kaskaden | 4 | negativ |
| M | VWAP-Lage / VWAP-Bänder | 7 | negativ |
| N | Profil-Migration / Profilform (AMT-Struktur) | 3 | negativ |
| O | Ausführung, Richtung, Stop/Ziel, Größe, Tages- und Kontoregeln, Meta | ≈ 40 Einträge (> 15.700 Versuche) | kein Kandidat; Short stärker (n.s.); P1 unklar |
| P | Optionen / Gamma / Makro-Kalender / ETF-Lead | 7 | alle blockiert |

Summe ≈ 236 benannte Untersuchungen (Mehrfachzuordnung vermieden; Querverweise in Klammern).

---

## A Volumenprofil-Level / POI-Reaktion

| Untersuchung | ID / Datei | Ergebnis |
|---|---|---|
| NY-POC-Reaktion V1 (Vortags-POC 09:30–12:00, Rückeroberung/Rücktest) | `ny-poc-reaction-v1` · NY_POC_REACTION_V1 | **unklar/positiv In-Sample**: 142 Tr., +3.880,74, PF 1,87; ohne 10 beste Tage +713; Holm 1,0 |
| B/R0 = V1 + OIP-P | `b-r0` · LUCID_EVAL30/E60 | Referenz; 172 Tr., +4.386; Pässe hängen an 2–3 Tagen |
| V1-Exit Trailing | `ny-poc-v1-exit-trailing` | unklar (+4.423, DD 890; nur Hypothese) |
| V1-Exit Zeit/Gegenzone · ATR-Stop · Limit-Einstieg · Regime seitwärts · Tageskontrolle | `ny-poc-v1-exit-time-opp`, `-atr-stop`, `-limit-entry`, `-regime-sideways`, `v1-daycontrol-alt` | negativ |
| Gleiche Logik an NY-VAH/VAL, London-POC/VAH/VAL | `s1-ny-vah`, `s1-ny-val`, `s1-london-poc/vah/val` | negativ (−214 bis −1.564) |
| POI-Momentum Preis 2R / Trailing, Zellen anderer Level | `poi-mom-preis-2r`, `-trailing`, `-cells-other-levels` | negativ (2.626 Tr., −5.727) |
| POI-Momentum Zelle NY-POC | `poi-mom-cell-ny-poc` | = V1 (Auswahl aus 1.628 Zellen) |
| POI-Momentum 4RxV auf Ticks | `poi-mom-4rxv-ticks-london-0312` | blockiert (3 Reaktionen) |
| POI-Pullback PP1 Baseline | `pp1-baseline` | negativ (6.614 Tr., −14.726) |
| Confluence-Scalper H2 / H3+Ticks | `confluence-h2`, `confluence-h3-and-ticks` | negativ / unklar (7 Tr.) |
| V2 S3 an HVN | `v2-s3-hvn` | negativ |
| Support/Resistance als Liquiditätstiefe | M27 · ALPHA-004 | verweist (= POC/POI) |
| Abstand entwickelnder Session-POC / Vortags-NY-POC | F34, F35 · ALPHA-007 | negativ (n.s.) |
| Zonen mit ≥ 3 Quellen; V1 + Stacked Imbalance; V1 + Momentum-Shift | RESEARCH_GAPS Pkt. 8 | unklar (nachträglich gefunden, nie registriert) |

## B Leerstellen / LVN / Liquidity Void

| Untersuchung | ID / Datei | Ergebnis |
|---|---|---|
| Liquidity-Void-Revisit (≥ 8 Level < 10 % Medianvolumen) | M25 · ALPHA-004 | negativ (87,9 % vs. 89,7 % Kontrolle) |
| LVN-Beschleunigung | `spoi-e-lvn-acceleration` · SMART_POI | negativ |
| LVN + Delta | `scalp-s5-lvn-delta` · SCALPER | negativ |
| Gaps zwischen Sessions / Naked POC | RESEARCH_GAPS | blockiert |

## C Eröffnungsimpuls / ORB / Opening Drive / Rauschband

| Untersuchung | ID / Datei | Ergebnis |
|---|---|---|
| OIP-P (Impuls → Pullback → Bestätigung) | `oipp` · LUCID_21D/V3 | Referenz klein (34 Tr., +852), p 0,069, Holm 1 |
| OIP-D allein · V1+OIP-P M3 · V1+OIP-D M4 · Lucid V3 B/C | `oip-d-standalone`, `v1-plus-oip-p-m3`, `v1-plus-oip-d-m4`, `lucid-v3-b/c-*` | negativ |
| OR15 Preis / Delta / HVN / HA / Kombi | `or15-preis`, `or15-delta`, `or15-hvn`, `or15-ha`, `or15-kombi` | negativ bzw. 0–1 Trades |
| 5-min-Range-Retest | `scalp-s6-range5m-retest` | negativ |
| Rauschband (Zarattini/Aziz/Barbon) | `noise-area-na` · LUCID_E60 | negativ (ohne 3 beste Tage −847,50) |
| Opening Range Breakout / Noise Band / Friday-ORB | M17, M18 (verweist), M37 (blockiert) | – |
| Illiquiditäts-konditionierte Eröffnungs-Fortsetzung (λ-Terzil) | M03 | negativ |
| RVOL-Regime für Eröffnungs-Fortsetzung | M09 | **unklar/entartet** (RVOL ≥ 1,5: n = 2) |
| Gap/Volumen/Volatilitäts-Tagesklassifikator | M36 | **unklar/entartet** (n = 1) |
| Lage in der 15-min-Opening-Range | F38 `or_pos` | negativ (n.s.) |

## D Fehlausbruch / Failed Auction / Acceptance / Sweep / Retest

| Untersuchung | ID / Datei | Ergebnis |
|---|---|---|
| Fehlausbruch + Delta (echte Ticks) + Filter HVN/HA/HVN-HA, ohne Orderflow | `fehlausbruch-delta-v1`, `-hvn-ha`, `-hvn`, `-ha`, `fehlausbruch-v1-ohne-orderflow` | unklar (10 Tr., +149,20, 1 Session) / blockiert |
| Kerzen-Fehlausbruch 1R/2R · Rücktest 1R/2R | `kerzen-a-*`, `kerzen-b-*` · STRATEGY_RESEARCH_V2 | negativ |
| 1m-Fehlausbruch L5 Delta/HVN/HA/Kombi | `ofv-l5-*` · ORDERFLOW_1M_VARIANTS | negativ |
| Akzeptanz außerhalb Value Area (H2) · gescheiterter Gegenimpuls (H4) | `h2-acceptance-outside-va`, `h4-failed-counter-impulse` · LUCID_H14 | negativ (Walk-Forward 0/8) |
| Liquidity Sweep (Smart POI B, Scalper S1) | `spoi-b-liquidity-sweep`, `scalp-s1-sweep` | negativ |
| Breakout-Acceptance voll / ohne Volumen / ohne Delta | `v2-s4-breakout-acceptance-voll`, `v2-s4-ohne-volumen`, `v2-s4-ohne-delta` | negativ |
| Breakout-Retest · Retest-Zone | `spoi-d-breakout-retest`, `v2-s3-retest` | negativ (S3-Retest +547 bei 1 Tick, −259 bei 2) |

## E Absorption / Exhaustion / Delta-Divergenz / Imbalance

| Untersuchung | ID / Datei | Ergebnis |
|---|---|---|
| Absorption-Reversal (Smart POI A) | `spoi-a-absorption-reversal` | negativ |
| Absorption-Trap voll / nur Heavy Absorption / nur Divergenz / seitwärts | `v2-s2-absorption-trap-voll`, `v2-s2-nur-ha`, `v2-s2-nur-divergenz`, `v2-s2-voll-seitwaerts` | negativ |
| PP1 mit Absorption + Delta | `pp1-main-absorption-delta` | negativ (−6,30 je Trade) |
| HVN + Heavy Absorption · OFV L5 HA | `scalp-s4-hvn-ha`, `ofv-l5-ha` | negativ |
| Delta-Divergenz 5/15, Stacked Imbalance, Absorptions-Proxy, Bar-POC-Lage | F17–F23 · ALPHA-007 | negativ (stack_net London 5 min roh p 0,002, Holm 0,61) |
| Hidden Liquidity / Absorption | M26 | verweist |
| DeltaFlow-Proof (generierte Ticks) | `proof-deltaflow-of` | negativ (technischer Lauf) |
| Persönliche Strategie POI → Absorption → Delta-Flip (4RxV) | STRATEGY_CATALOG | **blockiert** (echte Ticks nötig) |

## F Kurzfrist-Momentum / Trendfolge

| Untersuchung | ID / Datei | Ergebnis |
|---|---|---|
| POI-Momentum, +Volumen, +VWAP, +Momentum-VWAP | `poi-mom-momentum`, `-momentum-vol`, `-vwap`, `-momentum-vwap` | negativ (+709 nur mit Volumen, bei +1 Tick negativ) |
| Scalper Momentum | `scalp-s2-momentum` | negativ |
| V2 S3 any / Trendrichtung · S4 Trend-Volumenausbruch | `v2-s3-any`, `v2-s3-trend-direction`, `v2-s4-trend-volbreakout` | negativ |
| Kerzen-Pullback 1R/2R · Trend-Pullback | `kerzen-c-*`, `spoi-c-trend-pullback` | negativ |
| Momentum-Proof (generierte Ticks) | `proof-momentum-price` | negativ |
| Renditen 1/5/15/30 min, Session, mom15/rv15 | F01–F06 · ALPHA-007 | negativ (|IC| ≤ 0,02) |
| Delta, Delta-z, CVD 5/15, CVD-Steigung, Session-CVD | F09–F16 · ALPHA-007 | negativ |
| Stop-Wert braucht Momentum | M14 | negativ |
| SMA-Crossover, Donchian | `sma-crossover-reference`, `donchian-breakout-reference` | Engine-Referenz, kein Forschungsurteil |

## G Mean-Reversion / Fade / Bänder

| Untersuchung | ID / Datei | Ergebnis |
|---|---|---|
| Fade-Proof 500-Tick-Bars (generierte Ticks) | `proof-fade-price` | **unklar** (+32.282,82, sehr wahrscheinlich Artefakt, nie widerlegt) |
| IV-/Range-Band-Fade | M34 | negativ (Rückkehr 4,9 %) |
| VWAP-Band-Rückkehr | `amt-m2-vwap-band-return` | negativ |
| VWAP-Pullback | `scalp-s3-vwap-pullback` | negativ |
| OU-optimale Exits | M32 | unklar (Halbwertszeit 54 min, Prämisse < 30 min verfehlt) |
| High open reverses | M24 | verweist (nicht wiederholt) |
| Sprung-Umkehr (Xiao 2020) · Intraday-Reversal Futures (Grant 2005) | N04, N07 · ALPHA2 | nicht getestet / Duplikatverdacht |

## H Preiswirkung / Liquidität / informierter Fluss

| Untersuchung | ID / Datei | Ergebnis |
|---|---|---|
| Illiquidität (λ-Terzil) → Fortsetzung | M03 | negativ |
| VPIN → Range | M06 | negativ, **Gegenrichtung** (t −4,63) |
| Impact-Residuum > +2σ → Fortsetzung | M07 | negativ, **Gegenrichtung** (−4,33 Pkt, t −2,01) |
| PIN · Passiv vs. aggressiv | M28, M35 | blockiert (keine Trade-Seiten / kein Buch) |
| λ30 (symmetrisch), Ø Tradegröße, Tradegröße-z | F24, F25, F26 | negativ (λ30 bester IC 0,05, Holm 1) |
| Effizienz je Delta (Effort vs. Result) | `h1-efficiency-per-delta` | negativ (Walk-Forward 0/8) |
| Volumen × Autokorrelation (Campbell/Grossman/Wang) | N03 · ALPHA2 | **nie getestet** (Teil-Duplikat-Verdacht zu M07) |

## I Volatilität / Regime / Kompression

| Untersuchung | ID / Datei | Ergebnis |
|---|---|---|
| Regime seitwärts (V1) · Regime-Router · Portfolio ohne Regime | `ny-poc-v1-regime-sideways`, `v2-router`, `v2-portfolio-no-regime` | negativ |
| Kompression → Retest | `h3-compression-retest` | negativ (filtert besser als Kontrolle, beide negativ) |
| Uhrzeit-normierte Stops | M11 | negativ |
| Volatilitätsgesteuerte Größe | M13 | Null bestätigt |
| ATR-Stop-Fläche | ALPHA-002 | 1 Kandidat ≈ Referenz (Hypothese für Vorwärtstest) |
| Range-z, ATR14, rv15, rv_ratio | F29–F32 | negativ (rv_ratio NY 5 min roh p 0,018) |

## J Sessionübergreifend / Overnight / Inventar

| Untersuchung | ID / Datei | Ergebnis |
|---|---|---|
| London-Inventar-Korrektur | `amt-m1-london-inventory` | **0 Trades** (alle Stops > 25 Pkt) – Informationsgehalt nie gemessen |
| European-open drift | M04 | negativ |
| London → NY Momentum | M05 | negativ |
| Futures führen Preisfindung | M33 | blockiert |
| Tagesende-Momentum | M23 | blockiert |
| Vortags-NY-Hoch/-Tief-Abstand, London-Rendite, Vortags-NY-Rendite, Gap | F36, F37, F44, F45, F46 | negativ |
| Gap-Logik, Vortageshoch/-tief Globex, Naked POC | RESEARCH_GAPS | blockiert |

## K Kalender / Uhrzeit-Saisonalität

| Untersuchung | ID / Datei | Ergebnis |
|---|---|---|
| Gleicher-Slot-Periodizität | M10 | negativ, **Gegenrichtung** (t −2,93) |
| Turn-of-Month | M22 | unklar (roh p 0,031, Holm 0,64) |
| Montagmorgen-Short (Harris 1986) | ALPHA2-LIT-01 · N01 | negativ (D −30,98, p 0,876) |
| Verfall, Vor-Feiertag, Zeitumstellung | N02, N05, N06 | nicht getestet (Fallzahl 4–11) |
| 10:00-Releases, FOMC, Makro-Filter, Event-free Friday | M08, M21, M29, M37 | blockiert (kein Kalender) |
| Minuten seit Sessionstart | F43 `tod` | negativ |

## L Runde Zahlen / Stop-Kaskaden

M01 Fortsetzung nach 100er-Durchbruch (negativ), M02 Umkehr vor 100er (negativ), F41/F42 Abstand zur 100er (negativ).

## M VWAP

`poi-mom-vwap`, `poi-mom-momentum-vwap`, `amt-m2-vwap-band-return`, `scalp-s3-vwap-pullback`, `v2-s3-vwap` (alle negativ), M19 (verweist),
F33 `vwap_dist_atr` (negativ).

## N Profil-Migration / Profilform

`amt-m3-poc-migration` (negativ, −3.319), F34 entwickelnder POC (negativ), F23 Bar-POC-Lage (negativ). H2 siehe D.

## O Ausführung, Richtung, Stop/Ziel, Größe, Tages-/Kontoregeln, Meta (keine Signal-Mechanismen)

| Untersuchung | ID / Datei | Ergebnis |
|---|---|---|
| Long vs. Short (54 Versuche) | ALPHA-001 | Short stärker, Holm n.s. |
| Nur Short / nur Long / gemischt (P1–P5) | ALPHA2-PAIR-01 | P1 unklar, P2–P5 verworfen |
| Stop-/Ziel-Fläche (5.415) | ALPHA-002 | 1 Kandidat ≈ Referenz |
| Positionsgröße (252) | ALPHA-003 | V1 4–5 MNQ formal, nicht besser als B/R0 |
| Breite LHS-Suche (10.003) | ALPHA-008 | kein Kandidat (Reality Check p 0,079) |
| Tagesmanagement D1–D10, ST1 | `dtm-*` | 0/77 signifikant; D9 lebt weiter |
| Lucid-Konto-, Eval-, X30-, Cash-, Money-Läufe | `lucidflex50k-*`, `eval30-*`, `x30-*`, `b-r0-money-p0`, `b-r0-cashflow-abc` | nur Tempo vs. Verlust; Median-Geld 0 USD |
| Drawdown-Floor-Größe · Vol-Größe · PBO/DSR · Post-Publication-Decay · Meta-Labeling | M12, M13, M15, M16, M31 | mechanisch / Null / blockiert / verworfen |

## P Optionen / Gamma / Makro / ETF

M20 Gamma (blockiert), M21 FOMC (blockiert), M29 Makro-Fenster (blockiert), M08 10:00-Releases (blockiert), M33 ETF-Lead (blockiert),
GEX (RESEARCH_GAPS), Pre-FOMC-Drift nur Literatur (verschwunden laut Kurov et al. 2021).

---

## Umbenennungs-Sperrliste (gleicher Mechanismus, anderer Name = KEINE neue Idee)

| Neuer Name klingt nach … | ist bereits | Familie |
|---|---|---|
| „Volatility Squeeze“, „NR7“, „Bollinger-Squeeze-Breakout“ | H3, rv_ratio, M06 | I |
| „Initial-Balance-Breakout“, „Opening Drive“, „Gap-and-Go“ | OIP, OR15, M17, Rauschband, M36 | C |
| „Failed Auction“, „Look above and fail“, „Stop Run“, „Liquidity Grab“ | Fehlausbruch-Familie, spoi-b, scalp-s1, H4 | D |
| „Acceptance/Rejection an Value-Area“ | H2, s1-*, V1 | A/D |
| „Exhaustion“, „Absorption“, „Delta-Divergenz“, „Trapped Traders“ | v2-s2-*, spoi-a, F17–F22 | E |
| „Effort vs. Result“, „Kyle-λ-Filter“ | H1, M03, M07, F24 | H |
| „Single Prints“, „LVN-Magnet“, „Liquidity Vacuum Fill“ | M25, spoi-e, scalp-s5 | B |
| „POC-Migration“, „Value Shift“ | amt-m3, F34 | N |
| „VWAP-Reversion“, „Standard-Deviation-Bänder“ | amt-m2, M34, scalp-s3 | G/M |
| „Relative Volume“ als Haupteffekt | F27, F28 (M09 entartet) | C/H |
| „Overnight Inventory“ mit London als Proxy | amt-m1 (0 Trades), M04, M05, F44–F46 | J |
| „Trend-Regime-Filter“ als Setup-Weiche | v1-regime-sideways, v2-router | I |
| „Volatilitätsskaliertes Momentum“ | F06, M13 | F/I |
| „Gleiche Uhrzeit wie gestern“ | M10 | K |

## Unklar gebliebene, aber nicht neu zu benennende Punkte (Reparaturliste)

| Punkt | Warum unklar | Saubere Reparatur (kein neuer Mechanismus) |
|---|---|---|
| R1 M09 RVOL-Regime | Schwelle 1,5 traf nur 2 Tage | Terzile aus Vortagen statt fester Schwelle, sonst identisch |
| R2 amt-m1 London-Inventar | 0 Trades durch 25-Punkte-R-Grenze | Informationstest ohne Stop/Größe (Vorwärtsrendite), Regel sonst identisch |
| R3 M36 Tagesklassifikator | n = 1 | nur mit längerer Historie sinnvoll (Mesfin 2026: 40 von 947 Tagen) |
| R4 Fehlausbruch-Delta (Ticks) | 1 Session | erst nach ≥ 20 Tick-Sessions (Recorder) |
| R5 Fade-Proof | generierte Ticks | Kurzlauf auf 1m-Daten zur Widerlegung |

Alle Reparaturen zählen bei Holm/Mehrfachtest **zur bestehenden Familie**, nicht als neue Entdeckung.
