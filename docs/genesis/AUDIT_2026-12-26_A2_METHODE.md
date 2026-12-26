> Unabhängige Prüfung durch einen Prüf-Agenten (nur lesend), 26.12.2026 nachts: Look-ahead, Datenblöcke, Statistik, Teststärke. Englischer Originalbericht; Zusammenfassung auf Deutsch in ARBEITSBERICHT_2026-12-26_NACHT.md, Abschnitt 1. Skripte lagen nur lokal (nicht im Repo).

# Audit A2: look-ahead, block hygiene, statistics, power (FOB-genesis)

Repo `A:\Projects\FOB-genesis`, branch `feature/project-genesis`, HEAD `d86e243b`, read-only. The only working-tree change,
`dashboard/package-lock.json`, was there before the audit. What was read: code, `docs/genesis/register/EXPERIMENT_LOG.jsonl`,
the protocol and result docs, the stored result pickles/JSON under `A:/FOB-Data/_state/research/`, and TickDB manifests up to
2024-06-30. No tick day on or after 2024-07-01 was opened and no reserved block was touched. The scripts and their outputs are
in this folder (`s1_*` to `s5_*`, `explog_dump.txt`).

## 0. Bottom line

1. **No look-ahead was found** in the decision chain of Study 26, 25, 14 and 7, nor in execution (`fastexec`, `batch1m`).
   One timing detail lets fills come up to 100 ms early (F4). It is negligible.
2. **No reserved block was ever used.** The register has 130 entries and every one is DEV, Y2019 or Y2020. **No strategy was
   ever tested on VAL, FINAL, CMP or forward**, because none passed the DEV gates. The "works on DEV, dead in the next test"
   failures are DEV-A to DEV-B (Studies 14–27) and DEV to 2019/2020 (Studies 28 and 29).
3. **The pattern is what selection noise predicts.** About 90,950 rule evaluations were run on DEV. K02's DEV t of 1.55 is
   what the best of about 9 zero-edge rules shows by luck (expected maximum 1.49). The best of 58–142 such rules would show
   2.3–2.6. The Study 26 rule tested in Study 28 was picked after its DEV-B result had been seen. Across the 32 Study 26
   configurations, the DEV-A and DEV-B rankings are negatively correlated (Spearman of t = −0.67).
4. **Power is low by design.** To pass all gates with 80% probability, a rule needs an expected t of about 2.3–3.1 on the test
   sample. With 100–250 trades that means a per-trade Sharpe of 0.16–0.25. A modest real edge (per-trade Sharpe 0.05, PF about
   1.15) passes only 10–25% of the time. The gates are about as strict as an ordinary one-sided 5% test; what limits them is
   the number of trades.
5. **These failures were not near misses.** K02 on 2019/2020: t = −1.94, and all 20 random-direction runs beat it (pDir 1.00).
   Study 28: PF 0.98, pTime 0.85. That looks like no edge that carries over, or an edge that depends on the regime. It does not
   look like a real edge that just missed.
6. **Real weaknesses exist, but none produces the pattern:**
   - DEV-B was visible before the rule was chosen (F1, F7).
   - Data access has no hard date guard (F6).
   - The DSR counts far too few trials; it is report-only (F2).
   - The beta baseline is wrong for shorts (F3).
   - The equality checks are weak (F8).
   - Parameters are absolute numbers on a market whose MNQ volume grew 4.5–8× since 2019, when the contract was launched (F9).

## 1. Findings

Severity is about the effect on conclusions. Direction says whether the issue makes results look better (optimistic) or worse
(pessimistic) than reality.

**F1: Choosing the rule after seeing the results, then "confirming" it on the next block** (process; the main explanation)
- Where:
  - `study7.py`: K02 was the best of 9, then retested in `study29.py`.
  - `study26.py:352-368`: `cmd_run` computes all 32 configurations on DEV-A **and** DEV-B in one pass.
  - `study28.py:4`: the docstring says the dashboard showed the Study 26 configuration `ANY|TREND|0.4|POS|T60` "after both
    results" with 57 DEV-B trades, PF 1.81, +715.84.
  - Studies 14 and 15 select from grids.
- Evidence (s1, s2, s3):
  - K02 on DEV: t 1.55 per trade. Expected best t of N zero-edge rules: 1.49 (N=9), 2.31 (58), 2.63 (142).
  - Chance that the best of N zero-edge rules reaches t ≥ 1.55: 0.43 (N=9), 0.97 (N=58), >0.999 (N=142).
  - Study 26 T60: DEV-A t 0.10 (114 trades), DEV-B t 1.46 (57 trades). In 2019/2020 (Study 28): t −0.06 (72 trades).
  - Persistence from A to B: Study 26 Spearman −0.67. Study 14's top 10 by tA have mean tB −1.16. Study 15's top 10 have
    mean tB +0.09. In Study 14, 0% of configurations reach t > 2 in either half.
- Severity: high for interpretation. Direction: optimistic. DEV numbers of selected rules overstate the true edge.
- Fix:
  - Allow one pre-registered candidate per fresh block.
  - Seal confirmation results: compute them but do not display them until the selection is frozen, and log every look.
  - Treat any rule chosen after a look as untested on that block.
  - For grids, estimate the probability of backtest overfitting with CSCV (combinatorially symmetric cross-validation).

**F2: The deflated Sharpe ratio counts far too few trials** (`study7.py:486-488,504`; `study14.py:897-898,912`;
`study26.py:523-525,539`; `study28.py:221,231`)
- What: N is the number of distinct `(strategy, configId)` entries in the log. Each grid study is logged as only one or a few
  entries, for example Study 16 with 36,108 rules per fold and Study 14 with 996 configurations.
- Evidence:
  - The code uses N ≈ 58–174 for the DSR. About 90,950 rule evaluations were actually run (section 3).
  - V[SR] is estimated from only 4–9 selected Sharpe ratios.
  - K02's DSR falls from 0.51 (N=9) to 0.13 (N=142) to 0.04 (N=1000).
- Severity: medium. The DSR is report-only and not a gate, so it only affects interpretation. Direction: optimistic.
- Fix:
  - Log the grid size.
  - Use an effective N from the full grid's return matrix (participation ratio or clustering).
  - Take V[SR] from the whole grid cross-section.

**F3: The drift ("beta") control compares short trades with "always long"** (`study7.py:452-466` with `baseline_long`
`:336-344`; `study26.py:504-515`; `study14.py:878-888`; `study28.py:207-214`)
- What: `excess = t["net"] − baseline_long` regardless of side. For a short trade with no skill, the expected excess is
  −2 × drift.
- Evidence: the code. The baseline is the mean long result over all block days at the same time window.
- Severity: low to medium. Direction: pessimistic for shorts in rising markets (2021, 2023, 2024H1) and optimistic in falling
  markets (2022).
- Fix: use a baseline per side (`side × drift − costs`), or regress the result on drift.

**F4: Time bars decide at the last trade of the bar** (`study14.py:100`, `dec = en[:-1]`)
- What: the fill is the first trade at or after `last_trade + 100 ms` instead of `bar_end + 100 ms`. The next trade always
  falls in the following bar, so at most the 100 ms latency is skipped at bar boundaries.
- Severity: very low. It affects only Study 14's T1/T3/T5 families; range bars decide at the first trade of the next bar,
  which is causal. Direction: slightly optimistic.
- Fix: `dec = bar_end`.

**F5: The Study 25 DEV warm-up reaches into Y2020** (`study25.py:671-675`; same pattern in `study22.py:307`,
`study23.py:430`, `study24.py:147`)
- What: `xm.good_days(INSTR, "2019-01-01", DEV[1])`, so the first DEV chunk warms up on up to about 21 late-2020 days.
- Severity: very low. It only feeds causal state; no 2020 results enter the DEV metrics. Direction: neutral.
- Fix: warm up inside the block, or document this.

**F6: Reserved blocks are protected by procedure only** (`data-engine/resource_guard.py:240` `read_day` has no date check;
`research_register.py:40` `check_use` checks only the stated purpose at run start)
- Evidence: the log has no violation (only DEV, Y2019 and Y2020). `rollguard` used to read reserved manifests; this was fixed
  (`GUARD_UNTIL` is 2024-06-30).
- Severity: low (a process risk). Direction: none so far.
- Fix: make `read_day` refuse dates on or after 2024-07-01 unless an explicit unlock is passed.

**F7: DEV-B served as a selection set** (follows from F1, listed separately because it is a hygiene breach)
- What: Study 26's DEV-B results for all configurations existed and were viewed before the Study 28 rule was chosen
  (`study28.py:4`). Study 26 itself selects only on DEV-A (`study26.py:411-427`). No family met DEV-A trades ≥150 with
  PF ≥ 1.10, so the formal DEV-B confirmation never ran: there is no `confirm` folder and no stored controls.
- Severity: high for interpreting Studies 26 and 28. Direction: optimistic.
- Fix: as F1.

**F8: The Study 28 and 29 equality checks prove little** (`study28.py:123` `cmd_check`; `study29.py:122` `cmd_check`)
- Evidence:
  - Study 28 compared 6 trades on the first 8 DEV days. Study 29 compared 13 trades on 20 traded days (2021-01-04 to
    2021-03-26). Both found no mismatch.
  - Study 28 builds its day list with `xm.good_days` (manifest status only). DEV uses `b6.cache_days`.
  - Study 29 uses a separately built 1-minute cache. It is built by the same `bars1m.build_bars` and the same status and
    side checks, and skips 12 PARTIAL days.
- What this shows: the checks are necessary but not sufficient. They show the confirmation code reproduces the DEV code on a
  few early DEV days. They do not check how 2019/2020 data is handled.
- Severity: low to medium. Direction: unknown.
- Fix: compare all DEV trades, plus a known-answer recomputation of a few 2019/2020 days.

**F9: Absolute parameters on a market that changed a lot** (see section 5)
- What: many thresholds are absolute ticks or contracts:
  - Study 25 constants: `HA_VMIN 100`, `D300 300`, `ZONE_PAD 4`, `OUT_D 8`, `REARM_D 40`, `ABS_TOL 4`, `INVALID 4`,
    `D_MIN 8`, `D_MAX 160`, `BUB_MIN_N 1000`.
  - 4RxV bars with R = 16 ticks.
  - Study 14 `DIST` of 4–60 ticks.
  - `bars1m` `BIG_LOT 10`.
  - `batch1m` `MIN_STOP 8`.
- Evidence: MNQ in 2019H2 versus DEV: median daily volume 181k vs 0.82–1.45M; daily range 404 vs 814–1,651 ticks; |delta| per
  unit of volume 0.0108 vs 0.0045–0.0065; about 25 vs 51–103 4RxV bars per day.
- Severity: medium for transfer across periods. Direction: makes out-of-period results worse and unpredictable. It is not a
  code bug.
- Fix: normalize by ATR, volume or quantiles. Treat MNQ in 2019 as a different market (contract launch on 2019-05-06), and
  use ES if a long order-flow history is needed.

**F10: Levels carried across days on unadjusted continuous prices** (Study 14 `Hist14.ctx` previous week, cross-day HVN
zones; `rollguard` is applied to the previous day only in `s25.prev_ok`)
- What: in roll weeks, carried levels shift by the roll spread (up to about 1.3% observed 2022-09 to 2024).
- Severity: low (noise around 4 roll weeks a year). Direction: pessimistic (noise).
- Fix: roll-adjust the levels, or skip them until the new contract has its own history.

**F11: The random-direction control uses only 20 seeds**
- What: the p-value moves in steps of 0.05. Passing means the real result ranks in the top 2 of 21, which is about α 0.095
  under the null.
- Evidence: for K02, 3 of 20 seeds reached the real result. With a per-seed chance of about 0.20 to beat it, the gate passes
  only 7% of the time.
- Severity: low (noise in the gate). Fix: use 200 or more seeds.

## 2. Verified correct (with evidence)

- **Range bars.** `rangexv` rules R5–R7: the close is the boundary that was exceeded, the breaking trade opens the new bar, and
  the open is the grid price. `study14.Bars` decides at `st[1:]`, the first trade of the next bar.
- **VWAP, POC, trend share, absorption, live flip.**
  - `study26.rth_vwap` (L72-80) is cumulative up to and including trade k.
  - `running_poc` (L128-134) and `vwap_retests` (L83-105) use closed bars only.
  - `minute_trend` (L108-125) uses completed minutes only.
  - `absorption` (L138-154) uses only bars that are closed.
  - `live_flip` (L161-190) uses running values inside the bar, with thresholds from the previous 100 bars.
- **Thresholds use strictly past data.**
  - `study25.prev_quantile` (L191-198) uses `x[max(0,j−n):j]`.
  - Bubble thresholds are the median of up to 20 previous days (L243-265).
  - `Hist14.update` runs after the day.
  - `batch1m.Hist` (L167-194) is expanding over previous days.
  - `regime.py` decides at minute m from features of minute m−1.
- **Zones and Supertrend.** HVN and LVN zones are armed only at period end + 5 min (`study25` L281-294; `study14.HvnState`
  L448-511). `touches_lvn` uses only earlier 5-minute segments. `st_at` (L237-240) uses the last 5-minute bar with end ≤ ts.
- **1-minute features.** `study7.features` (L109-122) and `batch1m.Day` (L82-113) use bars with start < T.
- **Execution is conservative.**
  - `fastexec.run_signals` (L55-201) and `study25.stop_fill/manage_v2` (L468-577) fill at the first trade at or after
    decision + 100 ms, with +1 tick slippage.
  - Stops fill at `min(price, stop)` − slippage; targets need a trade through.
  - `batch1m.simulate_one` (L117-150) takes the stop before the target when both fall in one bar.
- **Session times.** `zoneinfo America/New_York` is used in `bars1m.py:86` and `batch1m.et_ns`, so DST is handled the same way
  in 2019/2020 and DEV.
- **Statistics code.**
  - `pulse_p1.block_boot_p` (L283-291) is a circular block bootstrap of the centred day series (L=5, B=5000, one-sided).
  - `holm` (L294-301) is correct.
  - `batch1m.deflated_sharpe` (L524-538) implements the Bailey & López de Prado formula correctly. Only its inputs are wrong
    (F2).
  - `study7.side_negative_p` is a correct normal approximation.
  - The controls are sensible: same distance with random direction, and a timing placebo of +60–1800 s on the same side.
- **Costs.** S1 costs 1.78 USD per round trip. The S1G credit of 0.40 USD per round trip is backed by the measurement in
  `docs/genesis/G26_KOSTENMODELL.md` and does not matter for the conclusions.

## 3. Point 3: how many trials, and how big the selection effect is

**Trial count on DEV:** about 90,864 grid configurations (Studies 14–27, e.g. S16 36,108 per fold, S20 14,148, S18 16,272,
S17 12,204, S19 6,288, S23 1,320, S15 1,216, S14 996, S21 1,008, S22 912) plus about 82 hypothesis-level configurations
(P1 and S2–S12). That is about 30 studies and about 70 families. The code's DSR uses N ≈ 58–174. Configurations are strongly
correlated: the 32 Study 26 configurations amount to about 4.2 independent ones, with mean pairwise correlation 0.42. So the
effective N is far below 90k, but well above 174.

| | K02 (Study 7) | Study 26 T60 (picked on DEV-B) |
|---|---|---|
| DEV estimate | 552 trades, mean +11.79, SD 178.4, t 1.55; daily SR 0.053 (0.85 annualized) | DEV-B 57 trades, t 1.46, PF 1.81; DEV-A 114 trades, t 0.10 |
| Expected best of N zero-edge rules | 1.49 (N=9), 2.31 (58), 2.63 (142), 3.24 (1000) | 2.07 (N=32) |
| Deflated Sharpe ratio (V = 1/T) | 0.51 (N=9), 0.21 (58), 0.13 (142), 0.04 (1000) | 0.21 (N=32), 0.065 (144), 0.056 (174) |
| Deflated Sharpe ratio (V from the 9 Study 7 Sharpe ratios) | 0.65 / 0.39 / 0.30 / 0.16 | – |
| Šidák-adjusted pBoot (0.045) | 0.34 (N=9), 0.93 (58), 0.999 (142) | – |
| Next block | 2019/2020: 255 trades, t −1.94, PF 0.73, pDir 1.00 | 2019/2020: 72 trades, t −0.06, PF 0.98 |

The K02 random-direction control on DEV averages +3,041 (20 seeds, SD 4,064). The real result of +6,510 is z = 0.85 above it,
and 3 of 20 seeds reached it. Part of K02's DEV profit therefore comes from the convex exit (stop plus hold to close on trend
days), not from choosing the direction. K02 by year: 2021 +2,454, 2022 +1,565, 2023 +2,975, 2024H1 −485. No single year
reaches t > 1.6.

**Plain answer: yes.** "DEV good, later bad" is what selection noise predicts. A winner selected on DEV is expected to show
its true t on the next block. In these data the A-to-B persistence is about zero or negative, so that true t is about 0.

- If the rule has no edge, it passes all gates on the next block only 2–7% of the time (section 4, Sharpe 0).
- If its true edge equalled its DEV estimate (K02 Sharpe 0.066), the pass rate would be only about 30%.

In both cases repeated failure is the expected outcome. The size of the 2019/2020 failure goes beyond pure noise around a
small edge: if K02's DEV Sharpe had persisted, t −1.94 would be about 3σ below expectation. This points to regime dependence
(section 5) on top of selection, not to a code error. The same `build_bars` and DST code is used, and no DST problem was
found.

## 4. Point 4: power (`s4_power.py`, `s4_power.json`)

**Method:**
- Per-trade S1 results are bootstrapped from the centred empirical distribution (Study 26 T60 shape, SD 52.9; K02 shape,
  SD 178.4) and shifted by a true edge μ.
- Gates are re-implemented as in `study26.cmd_report`, `study28.gate`, `study29.gate` and `study7.cmd_report`: trades, PF,
  expectancy, S1/S2 stress, pDir with 20 seeds, pTime with 20 seeds, Holm or pBoot, years, beta and symmetry.
- 1,200 runs per cell. Under the null the single test is calibrated: one-sided p ≤ 0.05 gives 4–5%.

**Per-trade Sharpe needed for an 80% chance to pass all gates** (expected t = Sharpe × √N):

| Design | 80% point: per-trade Sharpe (μ per trade in USD, median PF) | Expected t | Pass rate at Sharpe 0.05 / 0.10 | Pass rate with no edge |
|---|---|---|---|---|
| S26 DEV-B confirmation, N=100, Holm m=1 | ≈0.235 (≈12.4 USD, PF ≈2.6) | 2.35 | 14% / 31% | 6.7% |
| S26 DEV-B, N=100, Holm m=4 | ≈0.25 (13.2 USD, PF 2.9) | 2.5 | 10% / 22% | 3.3% |
| S26 DEV-B, N=200, Holm m=4 | ≈0.175 (9.3 USD, PF ≈1.9) | 2.47 | 15% / 38% | 4.7% |
| S26 shape, N=500, Holm m=4 | ≈0.105 (5.5 USD, PF ≈1.45) | 2.35 | 33% / 79% | 5.2% |
| S28 2019/2020 confirmation, N=72, pBoot ≤ 0.20 | ≈0.27 (14.4 USD, PF ≈3.3) | 2.3 | 12% / 25% | 6.2% |
| S7 K02-like on DEV, N=552, Holm m=9 | ≈0.13 (23 USD, PF ≈1.4) | 3.06 | 19% / 60% | 2.2% |
| ditto, pDir against the empirical control mean (+5.5 per trade) | ≈0.136 | 3.2 | 15% / 57% | 1.6% |
| S29 2019/2020 confirmation, K02-like, N=255 | ≈0.16 (28 USD, PF ≈1.5) | 2.5 | 25% / 50% | 5.9% |

**How to read this:**
- PF at a given Sharpe depends on the shape of the distribution. The T60 shape (many small results, fat tails) has a steep
  PF; the K02 shape does not.
- A plain one-sided 5% test needs about the same Sharpe (80% points nearly the same as "all gates" when Holm brings α down
  to about 0.05). The extra controls cost little. **The sample size is what limits power:** each block has only about
  100–250 trades.
- Modest real edges (Sharpe 0.05–0.10, PF about 1.15–1.4) fail most of the time. So repeated failures do not prove there is
  no edge.
- The observed failures, however, are far from passing (section 3). Relaxing the gates would not help: with about 90k
  evaluations it would flood the results with false positives.
- Caveats:
  - Trades and days are drawn independently. Real data cluster by regime, which makes "no negative year" harder and lowers
    power further.
  - The pDir "flip" model is exact only for symmetric brackets. The empirical variant for K02 shows the effect is small.
- Rule of thumb for planning a test: N ≈ ((1.645 + 0.84) / Sharpe per trade)². That is about 2,500 trades for Sharpe 0.05,
  620 for 0.10 and 280 for 0.15.

## 5. Point 5: non-stationarity (manifests ≤ 2024-06-30, `s5_manifests.json`; medians per half-year)

| MNQ | 2019H2 | 2020H1 | 2021H1 | 2021H2 | 2022H1 | 2022H2 | 2023H1 | 2023H2 | 2024H1 |
|---|---|---|---|---|---|---|---|---|---|
| Volume per day | 181k | 543k | 838k | 824k | 1.45M | 1.29M | 985k | 1.09M | 1.23M |
| Daily range (ticks) | 404 | 936 | 905 | 814 | 1,651 | 1,140 | 955 | 888 | 956 |
| Daily range (%) | 1.27 | 2.56 | 1.68 | 1.31 | 2.99 | 2.34 | 1.81 | 1.42 | 1.29 |
| Mean trade size | 1.21 | 1.14 | 1.18 | 1.21 | 1.10 | 1.15 | 1.17 | 1.13 | 1.14 |
| \|delta\| per unit of volume | 0.0108 | 0.0065 | 0.0059 | 0.0056 | 0.0050 | 0.0045 | 0.0062 | 0.0065 | 0.0058 |
| About 4RxV bars per day | 25 | 59 | 57 | 51 | 103 | 71 | 60 | 56 | 56 |
| Close | 7,927 | 9,076 | 13,521 | 15,385 | 13,922 | 11,812 | 13,003 | 15,399 | 18,172 |

**ES** volume is stable at 1.17–1.77M per day. Its daily range was 107 ticks in 2019H2 versus 172–369 in DEV.

**Absolute (do not scale):**
- Tick distances: `ZONE_PAD`, `OUT_D`, `REARM_D`, `ABS_TOL`, `INVALID`, VPOC avoid 8, `DIST` 4–60, `MIN_STOP` 8, stop ticks.
- 16-tick range bars.
- Contract counts: `HA_VMIN` 100, `D300`, `D_MIN`/`D_MAX`, `BIG_LOT` 10, bubble floor, `BUB_MIN_N` 1000.

**Normalized:**
- Quantiles over previous bars or days (`prev_quantile`, bubble thresholds, `Hist`).
- The K02 stop (`sd60`, from the last 20 days).
- VWAP share 2/3, time exits, R multiples, regime features measured against the previous 20 days.

**Consequence:** a 16-tick bar or a 300-contract delta means something different in 2019 (2–4× smaller range, 4.5–8× less
volume, a new contract) than in 2022 or 2024. The 2019/2020 tests check transfer to a different market as much as they check
the rule itself.

## 6. Recommendations (method)

1. One pre-registered candidate per untouched block. Seal confirmation results and log every look.
2. Count all trials honestly: DSR with the full grid, effective N and V[SR] from the full cross-section, or CSCV/PBO for grids.
3. Plan the sample size before a test (rule of thumb above). Get more trades by:
   - normalizing parameters and pooling years and instruments (MNQ+ES);
   - running longer forward windows;
   - using fewer, broader hypotheses.
   More confluence filters and weights add degrees of freedom. Without more trades they widen the gap between DEV and the
   next block unless they are fixed in advance.
4. Fix the side-specific beta baseline (F3), add a hard date guard (F6), run a full-DEV equality check plus a 2019/2020
   known-answer check (F8), raise pDir to 200 or more seeds (F11), and set `dec = bar_end` for time bars (F4).
5. Report effect estimates with confidence intervals and shrinkage, not just pass or fail.

## 7. Uncertainties / not checked

- **Code not reviewed line by line:** Studies 16–24 and 27 were not reviewed for look-ahead. Their shared building blocks
  (`study14`, `study25`, `fastexec`) were reviewed.
- **Power model is approximate:** i.i.d. trades; the flip model for pDir; pBoot approximated by a t-test on day results.
- **Why 2019/2020 is significantly negative** (K02 t −1.94) is not proven. Regime and market structure is the most plausible
  cause. A data-handling difference in the 2019/2020 caches was not excluded beyond the code reading and the weak equality
  checks (F8).
- **Dashboard not checked:** what the dashboard shows for VAL, FINAL or forward was not checked. The register shows these
  blocks were never evaluated.

## 8. Files (this folder)

- `explog_dump.txt`: summary of the experiment log.
- `s1_k02_s26_stats.py` → `s1_stats.json` and `*.npy`: per-trade and per-day statistics for K02, Study 29, the 32 Study 26
  configurations, and Study 28.
- `s2_grid_persistence.py` → `s2_grid_persistence.json`: A-to-B persistence in the Study 14 and 15 grids.
- `s3_selection.py` → `s3_selection.json`: expected maximum, DSR, Šidák, effective N.
- `s4_power.py` → `s4_power.json`: gate power simulation.
- `s5_manifests.py` → `s5_manifests.json`: market statistics from the manifests.
