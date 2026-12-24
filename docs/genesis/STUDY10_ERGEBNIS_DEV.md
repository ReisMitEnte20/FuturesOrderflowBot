# GENESIS Studie 10 – Ergebnis DEV (Kombinationsmodell M1, Walk-Forward innerhalb DEV)

**Ergebnis: nicht bestanden.** M1 verliert OOS nach Kosten (−3.089 USD bei S1). Es ist schlechter als jedes der 20
Label-Permutationsmodelle und schlägt weder Zufallsrichtung noch Timing-Placebo noch die Long-Drift. Keine VAL, keine Nachoptimierung.

- Protokoll: `STUDY10_PROTOKOLL.md`, Lock `STUDY10_PROTOKOLL.lock.json` (STUDY10-v1, eingefroren 2026-12-24T04:15:15Z, 70 Läufe beim Einfrieren)
- **M2 (Gradient Boosting) entfallen:** Im venv ist kein Paket vorhanden (sklearn, lightgbm, xgboost, catboost, scipy fehlen), installiert
  wurde nichts. M2 zählt nicht in N.
- **OOS-in-DEV:** 2022-02-01..2024-06-28, 607 Tage, 6.580 Prognosen. 10 Blöcke, Neutraining je Quartal, Training expandierend von
  2.766 auf 8.620 Stichproben, Embargo 1 Tag (Trainingsende jeweils vor dem Vortag des Blocks).
- Bericht (lokal, nicht im Repo): `A:/FOB-Data/_state/research/study10/study10_report_DEV.json`

## Gate (nur OOS, S1 primär)

| Kriterium | Wert | ✓/✗ |
|---|---|---|
| Trades ≥ 200 | 406 (0,67/Tag, max. 3/Tag) | ✓ |
| PF ≥ 1,10 | 0,82 | ✗ |
| Erwartung > 0 | −7,61 USD/Trade | ✗ |
| Netto S2 > 0 | −3.495 (S1 −3.089, S3 −3.901) | ✗ |
| `p_dir` < 0,10 | 0,90 (Mittel Zufallsrichtung −917) | ✗ |
| Holm-p ≤ 0,20 (Batch 1) | 0,94 | ✗ |
| Kill ≥ 2 negative Jahre | 1 (2022) | ✓ |
| (a) Beta-Überschuss > 0, `p_beta` < 0,10 | −2.593, p 0,91 | ✗ |
| (b) Short nicht sig. negativ | Short +1.536 (51 Trades), Long −4.624 (355), p_short_neg 0,97 | ✓ |
| (c) `p_time` < 0,10 | 1,00 (Mittel Placebo +3.587) | ✗ |
| (d) `p_perm` < 0,10 | **1,00**: alle 20 Permutationsmodelle besser (Netto −2.227..+306) | ✗ |
| DSR (N = 70 / 100) | 0,003 / 0,003 (Tages-SR −0,058) | – |

## OOS-Kurve je Jahr (S1)

| Jahr | Trades | Netto | PF | kumuliert Jahresende |
|---|---|---|---|---|
| 2022 (ab Feb.) | 216 | −3.635 | 0,70 | −3.635 |
| 2023 | 146 | +347 | 1,09 | −3.288 |
| 2024 H1 | 44 | +200 | 1,23 | −3.089 |

Monatsenden: 2022-06 −1.267 · 2022-12 −3.635 · 2023-06 −3.372 · 2023-12 −3.288 · 2024-06 −3.089. Alle Ausstiege nach Zeit, der
Katastrophen-Stop wurde nie ausgelöst.

## Prognosegüte und Merkmalsgewichte (deskriptiv)

- Trefferquote OOS 51,7 %, Brier 0,2505 (Münzwurf = 0,25).
- p ≥ 0,58 in 8,5 %, p ≤ 0,42 in 0,9 % der Prognosen. Das Modell ist fast nur long (355 von 406 Trades).
- Größte mittlere standardisierte Koeffizienten:

  | Merkmal | Koeffizient |
  |---|---|
  | tod | +0,165 |
  | tod² | −0,155 |
  | fracAboveVwap | +0,066 |
  | onDelta | +0,062 |
  | r30 | +0,057 |
  | rOpen | +0,052 |
  | r15 | −0,050 |
  | r60 | −0,048 |
  | bigImb | +0,040 |
  | intensity | +0,034 |

- **Lesart:**
  - Das Modell lernt vor allem ein **Tageszeit-Muster der Long-Drift** aus 2021. Im Bärenmarkt 2022 verliert es damit.
  - Die Fluss-/Trendmerkmale tragen nur schwach bei.
  - Dass die Permutationsmodelle besser abschneiden (sie handeln seltener gerichtet und zufälliger), bestätigt: Der gelernte
    Zusammenhang ist nicht stabil, sondern regimeabhängig.
  - Die positiven Jahre 2023/2024 H1 sind klein und mit der Long-Drift verträglich (Beta-Überschuss gesamt negativ).

## Mehrfachtest

- Batch 1 (nur M1). N_bekannt = 69 + 1 = **70**. N_konservativ = 70 + 12 + 18 = **100**.
- DSR-Null-Streuung aus den 20 Permutationsmodellen.
- Log nach `report --log` (unter Sperrdatei, unmittelbar davor neu gelesen): **71 Einträge, 70 Konfigurationen** (`STUDY10/M1`, `S10-M1`).

## Einordnung

Die Kombination der schwachen Bruchstücke aus den Studien 5–9 ergibt walk-forward keinen Vorteil. Die Teile addieren sich nicht zu
einem Signal; der stärkste gelernte Effekt ist Drift nach Tageszeit, und der kippt mit dem Regime. Zusammen mit den Einzelbefunden
spricht das dagegen, dass in diesen 1m-Merkmalen (Rendite, VWAP, Fluss, Volatilität, Kalender) auf 30-min-Horizont nach Kosten
ein ausnutzbarer Vorteil steckt.

Keine VAL-Öffnung. FINAL/CMP/FWD bleiben geschlossen.
