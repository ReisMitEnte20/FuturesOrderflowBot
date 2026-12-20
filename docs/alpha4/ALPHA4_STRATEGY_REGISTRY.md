# ALPHA IV – Strategie-Register (Stand 2026-12-16)

> **Nachtrag Phase 2 (20.12.2026):** P1-Zeile korrigiert (86 Trades). Neue Einträge aus Charge 3: H4-O01 NICHT BESTÄTIGT; H4-E01 (30 Kerzen) formal EXPLORATORY nur bei 2 T, nicht robust; H4-E01 (60 Kerzen), E02, E03 und E04 REJECTED; H4-N01–N07 REJECTED (N03 knapp, n < 100). Details in `ALPHA4_PHASE2_RESULTS.md` §5.

Zulässige Status: UNTESTED / EXPLORATORY / REJECTED / PROMISING / INSUFFICIENT_DATA / SHADOW_ONLY / FORWARD_VALIDATED.
Zusätzlich gibt es die Referenz P0 und das Wartelabel WAITING_FOR_TICKS.
Datenklassen:
- A: echte MNQ-Ticks
- B: echte MNQ-Kerzen bzw. Historie
- C: NQ (Endloskontrakt, frei)
- D: ETF-/Index-Proxy
- E: Makro und Kontext
- F: synthetisch bzw. generiert

Vorregistrierung und Kriterien: `ALPHA4_HYPOTHESIS_REGISTER.md`, `ALPHA4_VALIDATION_PROTOCOL.md`. Rohwerte: `F:\FOB-Alpha\alpha4\runs\*` und die Registry `state\experiments.sqlite`.

## Referenz und aktive Kandidaten

| ID | Beschreibung | Klasse | Status | Kernzahlen |
|---|---|---|---|---|
| P0 | B/R0 = NY-POC-Reaktion V1 + Opening-Impulse-Pullback, Strukturstop, 2R, 3 MNQ | B/F | REFERENZ (einzige installierte Logik) | 172 Trades, +4.386 USD (1 Tick) / +4.232 (2 Ticks); fair60 LucidFlex 59/129 bzw. 51/129 PASSED, 0 FAILED. **DSR mit Altlast 0,048** |
| P1 | P0 nur Short | B/F | SHADOW_ONLY (aus ALPHA III, unverändert) | **86 Trades / 4.553 USD (1 T), 4.429 (2 T), 4.421 (3 T), chronologisch neu simuliert** (korrigiert 20.12.: früher fälschlich 85 Trades aus dem P0-Ledger gefiltert); fair60 61/129; Mediantage bis Pass 37 statt 48 |
| H4-D05R | Umkehr nach großer Vortagsbewegung (\|Eröffnung→Schluss\| > 1,5 ATR), ohne Stop, Ausstieg zum Schluss | D | EXPLORATORY | Validierung n = 57, +62 USD/Trade, p = 0,0006. Versiegelt n = 43, +4.578 USD netto (2 Ticks, 1 MNQ), aber p = 0,33, ohne beste 5 −5.202, MaxDD 4.840 > MLL. Prop 0 PASSED / 332 Starts. 2026: 8 Trades −4.773. Mit P0 im selben Konto 45 statt 59 PASSED, 6 FAILED |

## Getestet in ALPHA IV (alle verworfen)

| ID | Mechanismus | Klasse | Konfig. | Ergebnis Entwicklung | Validierung |
|---|---|---|---|---|---|
| H4-D01 | Monatswechsel | D | 12 | beste Holm-p 1,0 | – |
| H4-D02 | Vor-Feiertag | D | 4 | Holm 0,61 | – |
| H4-D03 | FOMC-Tag Long (nur geplante Sitzungen) | D/E | 2 | n = 141, +6,77 USD/Tag, Holm 0,096 | – |
| H4-D04a/b | Gap Fade / Gap Follow | D | 8 + 8 | Holm 1,0 | – |
| H4-D05 | Umkehr/Fortsetzung nach großer Sitzungsbewegung | D | 12 | bestanden (alte Auswahlregel wählte k = 2,0) | nicht bestanden (n = 18, p = 0,56) |
| H4-D06 | Zeitreihen-Momentum gegen Dauer-Long | D | 12 | bestanden (Holm 0,008) | nicht bestanden (Differenz −2,60 USD/Tag) |
| H4-D07 | Long nach VIX-Spitze | D/E | 6 | bestanden (Holm 0,018) | knapp nicht (n = 111, p_boot 0,051) |
| H4-D08 | Dauer-Short RTH (Intraday-Drift) | D | 2 | −0,51 USD/Tag | – |
| H4-D09 | Wochentag | D | 5 | Holm 1,0 | – |
| H4-D10 | Verfallstag | D | 4 | Holm 0,18 | – |
| H4-D11 | Narrow-Range-Ausbruch | D | 4 | Holm 1,0 | – |
| H4-I01 | Intraday-Momentum (erste Stunde → letzte halbe Stunde) | D/C | 4 | beste Holm 0,47; NQ-Replikation dreht das Vorzeichen | – |
| H4-C01 | London-Open-Vorzeichen (L4-M02) | C | 4 | p_ctrl ≥ 0,50 | – |
| H4-C02 | Short-only Opening-Reversal, 0DTE (L4-M12) | C | 8 | p_ctrl ≥ 0,54; die Eröffnungsbewegung setzt sich eher fort | – |
| H4-C03 | Erholung nach Abwärtsstoß (L4-M13) | C | 6 | p_ctrl ≥ 0,50 | – |
| H4-P01 | P0 ohne CPI/NFP/FOMC-Tage (L4-M22) | B/F | 1 | 25 Trades entfernt, Netto −1.052 | explorativ |
| H4-P02 | P0-Tagesstopp nach 1/2 Verlusttrades (L4-M57) | B/F | 2 | Netto −586 / −140 | explorativ |

## Nicht getestet

| Mechanismus | Status | Grund |
|---|---|---|
| L4-M55 Sektor-ETF-Overnight-Sentiment | INSUFFICIENT_DATA | nur 3 von 11 Sektor-ETFs frei geladen |
| L4-M17 Vola-Überraschung als Momentum/Reversal-Schalter | UNTESTED | nächster Schritt (NQ 1m) |
| L4-M38/M60 Zeit-Exit/No-Progress für P0 | UNTESTED | braucht Preispfad je Trade |
| L4-M03 Range-Prognose als P0-Ziel | UNTESTED | nächster Schritt |
| L4-M20 HAR-Semivarianz-Sizing | UNTESTED | – |
| Mikrostruktur L4-M24, M27–M33, M35, M36, M56 (OFI, VPIN, Queue, Hawkes, Absorption) | WAITING_FOR_TICKS | Klasse A fehlt (1 Tag PARTIAL) |
| L4-M34 Volumen-/Informationsbars | UNTESTED | Klasse B, mit Minutendaten testbar |
| L4-M37 VA-Rand → POC mit Testzähler, L4-M09 Fehlausbruch × Trendregime, L4-M39 KDE-Profil | UNTESTED | offen laut Literatur-Priorisierung |
| Persönliches 4RxV/Absorptions-Muster | WAITING_FOR_TICKS | unverändert laut Auftrag |
| Gamma/0DTE-Positionierung | INSUFFICIENT_DATA | keine freie Optionshistorie |
