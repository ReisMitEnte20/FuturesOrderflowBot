> Unabhängige Prüfung durch einen Prüf-Agenten (nur lesend, eigene Nachrechnung aus Rohticks), 26.12.2026 nachts. Englischer Originalbericht; Zusammenfassung auf Deutsch in ARBEITSBERICHT_2026-12-26_NACHT.md, Abschnitt 1. Skripte lagen nur lokal (nicht im Repo).

# Audit A1: backtest execution and P&L accounting (MNQ, research/genesis-engine)

Repo read-only: A:\Projects\FOB-genesis (feature/project-genesis). Raw ticks: A:/FOB-Data/TickDB-Continuous/MNQ, one day file
at a time (pyarrow, needed columns only), only days 2019-05-06..2024-06-30. All checks use my own code without project
imports (scripts s1..s10 in this folder). Prices below are in ticks (x0.25 = index points); USD with tick value 0.50.

## Bottom line

1. The engines book exactly what their rules say. I recomputed 1,192 trades from raw ticks with independent code:
   all 385 exported S26 trades, all 255 Study 29 K02 trades, all 552 Study 7 K02 DEV trades. Entry time/price,
   exit time/price/reason and net matched on every trade. Structural checks over all 6,034 stored trades
   (5,227 S26 over 32 configs and 886 days, 807 K02) found 0 violations (overlap, decision window, latency,
   exit after flat, fees, net formula).
2. The rules are a little optimistic, never pessimistic. Execution realism (sweep-aware stops, latency) costs
   0.11-0.23 USD per trade (S26 export 0.15, Study 29 0.23, Study 7 0.14). The S1G credit adds another 0.07
   (targets only) to 0.19 (targets plus unvalidated stops) USD per trade of unjustified credit. The fee value is
   0.22 USD per trade below the commission documented for the project's own venue. Taken together that is about
   0.5-0.65 USD per trade (1.0-1.3 ticks round trip) under S1G, and about 0.35-0.45 under S1.
3. This cannot explain why a strategy passes DEV and fails afterwards. The realism gap is about the same in
   every period: K02 DEV 2021-24 -0.14 USD/trade, K02 2019/20 -0.23 USD/trade. Meanwhile the strategy itself
   swings from +11.8 to -15.6 USD/trade. The instability is already visible inside DEV:
   - S26 ANY|TREND|0.4|POS|R2: DEV-A +309.52 vs DEV-B -154.46 (S1).
   - S26 ANY|TREND|0.4|POS|T60: DEV-A +2.08 vs DEV-B +693.04.
   - K02 by year: 2021 +2,454, 2022 +1,565, 2023 +2,975, 2024-H1 -485.
   The DEV-to-OOS decay comes from selection, small samples and regime dependence, not from an execution or
   booking bug.

## Findings (ordered by impact)

### F1 - S1G credit is applied to every trade, including limit target exits and unvalidated stop exits (medium; optimistic)
- Where: research/genesis-engine/study15.py:40 (`G26_CREDIT_TICKS_RT = 0.8`), study15.py:402-408 (`g26`: `net + credit` for
  every trade); used for selection study26.py:419 (`cmd_select`, DEV-A ranking + `pf>=1.10` on S1G), report/gate
  study26.py:487, 531-532; export_s26.py:207, 215 (`netS1G = net + credit`).
- What is wrong: The credit (0.4 tick per side) corrects the S1 market-order assumption. A target exit is a limit
  fill: S1 already books it at the target price with 0 slippage, so a credit there implies a fill better than the
  limit, which cannot happen. G26_KOSTENMODELL.md lists stop exits as not validated. My sweep test also shows stops
  are slightly worse than S1, not better (see F3).
- Evidence (exported S26 subset, 385 trades):
  - ANY|TREND|0.4|POS|R2 (173 trades: 60 targets, 106 stops, 7 time). Credit booked 69.20 USD. Credit for
    entries plus time exits only (the market sides G26 validated): 36.00. Over-credit 33.20 (targets 12.00,
    stops 21.20). Engine S1G 224.26 vs 171.56 with sweep-aware fills and justified credit (-23%).
  - ANY|TREND|0.4|POS|T60 (171 trades): engine S1G 763.52 vs 706.82 (-7%).
  - DEV-A R2 (the documented best, 116 trades, +355.92 S1G): about 325.4 with sweep-aware fills and justified
    credit (-8.6%); a further -25.5 with the 0.50/side fee from F2. Sign unchanged.
  - A flat per-trade credit also helps high-frequency, low-edge configs clear the `PF>=1.10` threshold.
- Fix: give the credit only to market sides (entry, time/flat exit), not to target exits. Give it to stop exits
  only after a separate validation.

### F2 - Fee per side is an example value (0.39) and lower than the project's own documented venue commission (medium for low-edge configs; optimistic)
- Where: config/fees/amp-rithmic-mnq.example.json:2 ("Example values only. Replace with real broker statement values"),
  lines 6-11 sum to 0.39/side, loaded via batch1m.py:413 -> pulse_p1.py:112-114 -> backtest.CostModel.from_config.
  Comparison: docs/genesis/LUCID_RULES_2026-12-23.md:96 and :368: MNQ commission 0.50 USD per side, marked OFFIZIELL.
- Evidence: the difference is 0.22 USD per round trip, which is about 25.5 USD of the 355.92 S1G of DEV-A R2.
  Whether exchangeFeePerSide 0.10 is today's CME non-member fee could not be checked offline (no network). I
  believe it is too low but have not verified that.
- Fix: put the real venue's all-in fee in config (Lucid 0.50/side, or a broker statement) and re-run.

### F3 - fastexec stop fill ignores the rest of the triggering sweep (low-medium; optimistic)
- Where: research/genesis-engine/fastexec.py:176 `px = (min(pj, st) - slip) if s_ > 0 else (max(pj, st) + slip)`, where pj
  is the price of the first trade at or through the stop. Study 25's engine is sweep-aware (study25.py:468-472
  `stop_fill`: worst price of the same-timestamp group, then slippage), so the two engines are inconsistent.
- Evidence (385 S26 export trades): 72 of 271 stops (27%) fill worse once the whole same-timestamp group is used.
  That is 100 ticks in total (50 USD), 0.37 tick per stop on average, at most 6 ticks. Using the last print of the
  entry group adds -7.5 USD. Total net 1,055.70 -> 998.20 (-5.4%).
  - ANY|TREND|0.4|POS|R2: 155.06 -> 135.56.
  - ANY|TREND|0.4|POS|T60: 695.12 -> 664.62.
- Fix: use the `s25.stop_fill` logic in fastexec, or report a sweep-aware variant next to S1.

### F4 - Multi-day context levels are not roll-guarded; HVN periods are cut at UTC midnight (low; fake signals, rare)
- Where:
  - PW and H240/H1440 enter study26.py:237-240 and 247-249 from study14.Hist14.ctx (study14.py:525-544) and
    HvnState.feed_day (study14.py:466-511). Only PD is guarded (study26.py:297 -> study25.prev_ok, study25.py:683-689).
  - HvnState keys periods by UTC epoch minute // tf (study14.py:472-474). The 1440 boundary (00:00Z = 19:00/20:00
    ET) falls inside the Globex evening session, so on a switch day one profile mixes old-contract and
    new-contract prices. Zones live HVN_KEEP_DAYS=5 days (study14.py:64, 492).
  - Study 14's own PD (Hist14.ctx study14.py:532) has no roll check either.
- Evidence (s8_roll.py, 13 DEV switches): within 8 days after a switch, at most 2 trades per config were triggered
  only by such stale levels. Examples:
  - 2023-03-13: PW, roll jump 494 ticks, trade -21.28.
  - 2024-03-14: H1440, roll jump 980 ticks, trade -20.28.
  This is immaterial for S26 totals, but these are genuinely false levels. There is no look-ahead.
- Fix: apply rollguard to all multi-day levels (drop or shift zones formed before the switch). Key HVN periods by
  trading session, not by UTC bucket.

### F5 - checkOk / engineEqualsStored are not an independent verification (process issue; neutral)
- Where: export_s26.py:38-65 (`own_exit26`), export_trades.py:152-191 and 605-665 (`own_exit`, `own_exit_v2`).
  verify_trades.py is imported only by test_genesis_engine.py:250 and test_tickengine.py:10, on synthetic data,
  never on real exported trades. It also checks only the initial stop and takes stop_px from the trade record.
- What is wrong: the checks re-implement the same rules, by the same author, in the same process, on the same
  inputs: same tick arrays and loader, same decision index i, stop0 from the engine's own setups, same cost
  function. engineEqualsStored is a re-run of the same code.
  - They catch indexing and vectorization slips.
  - They cannot catch data errors, signal look-ahead, unrealistic fill rules or wrong cost parameters.
  - `checkOk=true` therefore does not mean "realistic".
  My independent recomputation (own loader, own rules, no project imports) did confirm that the rules are
  implemented correctly (385/385).
- Fix: run verify_trades.py (or another independent checker) on every real export. Add realism variants
  (sweep-aware, latency) as columns.

### F6 - batch1m bar engine: entry with zero latency; stop fill ignores an intra-bar gap-through (very low; mixed sign)
- Where: research/genesis-engine/batch1m.py:125 `fill = int(o[k]) + side * slip` (open of the first bar starting at
  or after T). batch1m.py:139 `px = min(oj, stop) - slip` uses the bar open, not the first trade beyond the stop.
  The stop is anchored to the fill (batch1m.py:126).
- Evidence (tick-truth recomputation):

  | Study (trades) | Gap-through effect | Plus sweep | Plus 100 ms latency | Total | Per trade |
  |---|---|---|---|---|---|
  | Study 29 (255) | -3.5 USD (7 ticks) | -48.5 | -5.5 | -57.5 USD on -3,975.90 | -0.23 |
  | Study 7 DEV (552) | 0 | -87 | +12 | -75 USD on +6,509.94 | -0.14 |

  - Stop/time reasons from the bar path and the tick path disagree on 0 trades.
  - Bar open after T: Study 29 p50 85 ms; Study 7 p50 19 ms (84% within 100 ms).
- Fix: optional (use the tick path for exits). Otherwise document that this bar model is about 0.15-0.25 USD/trade
  optimistic.

### F7 - roll_scan.py has no date cap; roll_scan_DEV.json contains reserved-period rows (register hygiene; no P&L effect)
- Where: research/data-engine/roll_scan.py:93 ff. (`main`): no GUARD_UNTIL and no research_register check. By
  contrast rollguard.py caps at 2024-06-30. A:/FOB-Data/_state/research/roll_scan_DEV.json also contains rolls
  U24..U26 with switch dates, jump sizes and daily rows from reserved periods.
- Disclosure: when I printed this summary file, I saw switch dates and jump sizes for U24 onwards. These are
  aggregate roll data, not ticks, prices of strategies or results. I did not use them for anything.
- Fix: cap roll_scan at the register's allowed end date, or keep reserved rolls in a separate file.

### F8 - Timestamp resolution differs by era (unsure; possible feature non-transferability)
- Evidence (s5_tsres.py):
  - 2019: pure milliseconds, about 55% duplicate stamps; 1,634 same-stamp groups with mixed aggressor sides on
    2019-07-05.
  - 2020-06..2022-09: milliseconds plus 100 ns tie-breakers; same-stamp group is roughly one aggressor order.
  - 2023 onwards: true sub-millisecond.
- Logic that groups trades by identical timestamp behaves differently by era. That includes sweep-aware fills,
  bubbles/aggressor-order aggregation and "entry group".
  - Tick-level features calibrated on 2021-24 may not transfer to 2019/20, which Study 29 uses as OOS.
  - K02 (1-min bars) is insensitive.
  - Not quantified.
- Suggestion: compare feature distributions by era before using 2019/20 as OOS for tick-level features.

### F9 - Flat time 15:59 ET vs the venue's flat rule (configuration question, not a bug)
- Backtests flatten at min(15:59 ET, session end - 1 min) (batch1m.py:73-79, study14/fastexec flat). The project's
  prop-firm doc lists flat-time variants 16:45 EST and 15:45 ET (LUCID_RULES_2026-12-23.md:369-372, unresolved).
- If 15:45 ET applies, every K02 time exit changes (354/552 DEV trades exit at 15:59), as do the 48 S26
  flat_time exits.

## Verified correct (with evidence)

1. **Entry timing (S26/fastexec).** Fill = first trade with t >= T+100 ms and index > decision index, at that
   trade's price +/- slip (fastexec.py:79, 86). All 385 export trades match.
   - Latency: p50 133 ms, p90 291, max 895; the detailed checks ranged 103-315 ms.
   - 0 of 5,227 stored S26 trades have latency < 100 ms.
   - Decision trade t[i] == T and its price match on all spot checks.
2. **Entry timing (K02 bar engine).** Open of the first 1-min bar starting at or after T, +/- slip (zero latency
   by design). All 807 K02 trades match.
3. **Slippage direction and size.**
   - Buys pay +slip, sells -slip on entries, stops and time/flat exits.
   - Targets need a trade through by 1 tick and fill at the target without slippage (conservative,
     fastexec.py:155, 178).
   - S1 vs S2 per trade (s10): exactly 0.50 USD on all stop exits (the stop is anchored to the fill, so only
     the exit slip differs) and 1.00 USD on all time exits. That covers 804 of 807 K02 trades.
   - The 3 exceptions are path changes where S2's stop is 1 tick closer and gets hit: 2022-03-10 +66.5,
     2023-07-05 +78.5, 2020-02-20 +9.0.
   - Totals: Study 7 S1 6,509.94 / S2 5,913.94; Study 29 S1 -3,975.90 / S2 -4,180.40.
   - S3 uses the same parameter path; I did not recompute it separately.
4. **Stop and target triggering.**
   - Stops trigger on touch; long fill = min(trade, stop) - slip, so gaps are handled (fastexec.py:176).
   - Priority on the same trade is flat > stop > target > time (conservative).
   - R2 target = fill + side*ceil(2*|fill-stop|) (tickengine TargetSpec.at_fill), confirmed on the spot checks.
   - Structural stop = struct +/- 4 ticks (STOP_TICKS).
5. **Time and flat exits.**
   - Exit at the first trade at or after entry + hold (R2 1800 s, T60 3600 s), or at or after flat, at that
     trade -/+ slip. Example: 2024-05-21 exit at 15:59:00.005.
   - 0 exits later than flat + 1 min (5,227 S26 and 807 K02 trades).
   - No session_end exits among the stored trades.
6. **No overlapping positions; trades per day within limits.** 0 overlaps across 6,034 trades. Maximum trades per
   config and day: 5 for S26 (MAX_TRADES 15 never binds), 2 for K02.
7. **Decision window.** All 5,227 S26 decisions fall inside 09:35-15:45 ET.
8. **Costs and net formula.**
   - Fees come from config: sum of the per-side items = 0.39. The round trip of 0.78 is applied once per trade.
   - Tick value 0.50 comes from config/instruments/mnq.example.json.
   - net = gross_ticks*0.5 - 0.78 holds exactly for all 6,034 trades.
   - gross = (px - fill)*side holds for all trades.
9. **Time handling.**
   - A day file is the session from D-1 18:00 ET to D 17:00 ET: 22:00Z-21:00Z in summer time, 23:00Z-22:00Z in
     winter time.
   - DST: the RTH-open volume spike sits exactly at 09:30 ET on 2021-03-12/15, 2021-11-05/08 and 2023-03-10/13.
   - Holidays and half days: 45 early-close days in range, with the last trade 0.0-0.2 min before the calendar
     session end. No regular day ends more than 30 min early.
   - 28 PARTIAL days are excluded from the 1-min cache; 1,304 days are COMPLETE_SINGLE_SOURCE.
10. **Rolls.**
    - The contract switch happens at the session boundary; boundary gaps of 91-1,036 ticks equal the calendar
      spread. Examples: 2022-09-12 435, 2023-12-12 834, 2024-06-17 1,036.
    - On switch days the largest intraday jump between consecutive trades is 32-43 ticks. Manifest priceJumps
      are empty. So there is no fake intraday P&L from rolls.
    - PD levels are guarded (s25.prev_ok). The other multi-day levels are not; see F4.
11. **Signal causality (spot checks).**
    - S26 (8 trades): the structural stop is the running extreme from the flip-candle start up to the decision
      trade k, with no later ticks. Distance at decision is within 4-60 ticks.
    - K02 (3 trades): I re-derived the signal from my own 1-min bars and my own tick VWAP using only bars before T.
      Touch was true; share >= 2/3 at 0.686, 0.714 and 0.984; the previous-bar side was correct.

## Spot checks against raw ticks (own code; all match stored values exactly)

| Study / rule | Day | Side | Entry (ET, px) | Exit (ET, px, reason) | Net S1 | Notes |
|---|---|---|---|---|---|---|
| S26 ANY-TREND R2 | 2021-01-04 | S | 14:05:43.496, 50640 | 14:11:27.535, 50526, target | +56.22 | lat 126 ms; stop0 50697 = struct 50693 + 4 |
| S26 ANY-TREND R2 | 2021-01-06 | L | 11:45:34.451, 51006 | 11:51:01.174, 50966, stop | -20.78 | lat 107 ms |
| S26 ANY-ANY T60 | 2021-01-07 | L | 09:54:50.752, 51237 | 10:54:50.796, 51585, time_exit | +173.22 | lat 103 ms |
| S26 ANY-TREND T60 | 2024-05-21 | L | 15:09:21.298, 75094 | 15:59:00.005, 75223, flat_time | +63.72 | lat 315 ms |
| S26 ANY-TREND R2 | 2024-05-21 | L | 15:09:21.298, 75094 | 15:35:31.601, 75178, target | +41.22 | target 75178 |
| S26 ANY-TREND T60 | 2024-05-21 | L | 13:55:29.463, 75079 | 14:26:16.709, 75036, stop | -22.28 | sweep-aware: -23.28 (group of 54) |
| S26 ANY-TREND R2 | 2024-05-21 | L | 13:55:29.463, 75079 | 14:25:30.365, 75049, time_exit | -15.78 | |
| S26 ANY-TREND R2 | 2024-06-28 | S | 14:06:37.584, 80194 | 14:08:12.216, 80215, stop | -11.28 | sweep-aware: -11.78 |
| S29 K02 | 2019-07-05 | S | 11:47 bar open, 31270 | 12:37 bar end (tick 12:36:37.541), 31374, stop | -52.78 | sweep -53.28; signal share 0.686 |
| S29 K02 | 2019-07-22 | L | 11:08 bar open, 31602 | 15:59 (tick 15:59:00.048), 31691, time | +43.72 | share 0.714 |
| S29 K02 | 2020-01-08 | L | 10:31 bar open, 35529 | 10:49 bar end (tick 10:48:29.588), 35456, stop | -37.28 | sweep -39.28; share 0.984 |

Batch recomputations from raw ticks:

| Set | Trades | Matched | Stored net | Sweep-aware | Sweep + latency |
|---|---|---|---|---|---|
| S26 export | 385 | 385 | 1,055.70 | 998.20 | n/a |
| Study 29 K02 | 255 | 255 | -3,975.90 | -4,027.90 | -4,033.40 |
| Study 7 K02 DEV | 552 | 552 | 6,509.94 | 6,422.94 | 6,434.94 |

Study 7 K02 by year: 2021 +2,454.18; 2022 +1,565.06; 2023 +2,975.30; 2024-H1 -484.60.

## Limitations

- Current CME/AMP fees could not be checked offline. F2 uses the commission documented in the project itself.
- Of the S26 trades, only the exported subset (385 trades, 3 configs) was recomputed tick by tick. All 5,227
  stored S26 trades were checked structurally.
- The S26 signal logic (absorption, live flip, zone retests) was not re-derived independently; I checked only the
  execution-relevant inputs (decision trade, structural stop, distance). K02 signals were re-derived fully on
  3 trades.
- The G26 market-order credit (0.4 tick/side) was not re-validated. I used it as the project's own estimate.
- The K02 latency variant keeps the stop level from the bar-open fill (an approximation, effect at most +/-12 USD).
- s4_spot.py's latency figure for 2020-01-08 is superseded by s6_batch.py (an indexing slip in s4, fixed in s6).
- Manifest identicalNeighbourRows (~40%) was noted but not investigated. It affects volume features, not P&L.
