# Studie C02X – Ergebnis (Y2019 robustness + Y2020 stress, einmalig)

**Urteil: NICHT BESTANDEN.** Der Lauf ist technisch gültig. K2, K4 und K6 sind verfehlt.

- Nach dem eingefrorenen Protokoll (`STUDY_C02X_PROTOKOLL.md`, Lock c02x-v1, 2026-12-24T08:14:22Z, Commit 24dbe435) wird die Familie
  „Rauschband / Intraday-Trend vom Eröffnungsband“ **geschlossen**.
- Keine Varianten, kein zweiter Lauf, keine VAL.

**Lauf:**
- Freigabe des Nutzers 2026-12-24.
- Balken: `build_bars_x.py`, 418 Tage gebaut, 12 PARTIAL-Tage übersprungen.
- Rechnung: `study_c02x.py run`.
- Bericht mit Log: `report --log` → `A:/FOB-Data/_state/research/study_c02x/study_c02x_report.json`.
- Log 75 → 77 (Y2019 `robustness`, Y2020 `stress`).
- Ledger für das Dashboard: `A:/FOB-Data/_state/research/ledger/STUDY_C02X__C02.json` (347 Trades).
- Nichts wurde nach Sicht geändert.

## Technische Gültigkeit

| Prüfung | Ergebnis |
|---|---|
| Vollständig | 418/418 Tage (40 Aufwärmtage ab 2019-05-06, erster Handelstag 2019-07-03) |
| Tickgenau (`fastexec`) gegen Balken | 694/694 Trades (S1 + S2), 0 fehlend, mittlere und maximale \|Δ\| **0,00 USD** (Grenze 1,00) |
| Lock bei Bericht | unverändert (`ok`) |

## Kriterien K1–K7 (gesamt, Flat 15:59)

| # | Kriterium | Wert | Ergebnis |
|---|---|---|---|
| K1 | Netto S1 > 0, PF ≥ 1,10, S2 > 0 (tickgenau **und** Balken) | S1 +1.837,34 · PF 1,156 · S2 +1.490,34 (identisch tick/Balken) | ✅ |
| K2 | Block-Bootstrap (tickgenau) p < 0,10 | p = **0,136** | ❌ |
| K3 | Beta-Überschuss > 0 | +2.001,93 | ✅ |
| K4 | kein Block mit PF < 0,90 | **Y2019 PF 0,738** · Y2020 PF 1,263 | ❌ |
| K5 | Short nicht signifikant negativ | Short +902,70 (160 Trades), p_neg 0,69 | ✅ |
| K6 | Zufallsrichtung p < 0,10 | p = **0,15** (Mittel −998) | ❌ |
| K7 | Placebo (a″) p < 0,10 | echt +4.690 gegen Placebo-Mittel +1.607 (max. +3.502), p = 0,00 | ✅ |

## Je Block

| Kennzahl | Y2019 (robustness) | Y2020 (stress) | Gesamt |
|---|---|---|---|
| Trades / Handelstage | 123 / 123 | 224 / 255 | 347 / 378 |
| Netto S1 / S2 / S3 | **−628,94** / −751,94 / −874,94 | **+2.466,28** / +2.242,28 / +2.018,28 | +1.837,34 / +1.490,34 / +1.143,34 |
| PF S1 | 0,738 | 1,263 | 1,156 |
| Trefferquote | 34 % | 39 % | 37 % |
| Bootstrap p (tick) | 0,94 | 0,055 | 0,136 |
| Beta-Überschuss | −564 | +2.566 | +2.002 |
| Long / Short | −64 / −565 (p_neg 0,048) | +999 / +1.468 | +935 / +903 |
| Zufallsrichtung p | 0,85 | 0,15 | 0,15 |
| Placebo (a″): echt / Mittel / p | −630 / −491 / 0,75 | +5.321 / +2.098 / 0,00 | +4.690 / +1.607 / 0,00 |
| Altes Placebo (nur Bericht): Mittel / p | +459 / 1,00 | +5.913 / 1,00 | +6.372 / 1,00 |
| Flat 16:59 (nur Bericht): Netto / PF | −476 / 0,81 | +1.715 / 1,17 | +1.238 / 1,10 |

**Weitere Kennzahlen:**
- Max. Drawdown (Tageskurve gesamt): −1.046.
- Die 10 besten Tage bringen 219 % des Gesamtnettos.
- PSR (P(SR > 0), ohne Deflation): Y2019 0,10, Y2020 0,91, gesamt 0,83.
- Budget: N = 76 bekannt bzw. 106 konservativ.

**Monate (Netto S1):**

| Jahr | Jan | Feb | Mär | Apr | Mai | Jun | Jul | Aug | Sep | Okt | Nov | Dez |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 2019 | – | – | – | – | – | – | −157 | −259 | +51 | −129 | −125 | −10 |
| 2020 | +186 | +667 | +155 | +256 | −525 | +507 | +230 | +235 | +529 | +608 | −115 | −267 |

## Lesart (nüchtern)

1. **Die DEV-Kante hat sich nicht unabhängig bestätigt.**
   - 2019 verliert die Regel, auch mit Flat 16:59. Die Short-Seite ist dort am Rand signifikant negativ.
   - 2020 (Stress- und Trendjahr) ist positiv, aber allein nicht signifikant (Bootstrap p 0,055, Zufallsrichtung p 0,15).
2. **Größe:**
   - Gesamt +5,29 USD je Trade bei 1 MNQ, gegenüber +16,4 in DEV (Flat 15:59). Das ist etwa ein Drittel.
   - Das liegt im Bereich des „50 %-Abschlags“ der Teststärke-Analyse oder darunter. Dort betrug die Bestehenschance 21 %.
3. **K7 bestanden:** Das Signal-Timing trägt auch hier Information. Ein späterer Einstieg in dieselbe Richtung ist schlechter. Das
   gilt aber nur in Y2020; in Y2019 nicht (p 0,75). Allein reicht das nicht: Richtung und Robustheit über beide Jahre fehlen.
4. **Folge nach Protokoll §6:**
   - C02 wird **kein** VAL-Kandidat.
   - Die Familie wird geschlossen.
   - Die Reserve Y2019/Y2020 ist für die Trend- und Fortsetzungsfamilie (C02, Studie 7, N03/OF1) verbraucht.
   - Ausdrücklich ausgeschlossen sind: Flat 16:59, „halten bis Flat“, nur 2020-ähnliche Regime, nur long und anderes VM.
