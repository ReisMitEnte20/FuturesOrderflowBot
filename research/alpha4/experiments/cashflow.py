"""ALPHA IV phase 9/10: evaluation -> funded -> payouts, per start date, with Lucid rule variants.

Ledger: P0 (B/R0) trades 2026 (class B/F, explorative), from the stored reference export.
Perspective A: from buying the evaluation (day 0 = eval start).
Perspective C: from the first funded trading day (= day after the pass; Lucid upgrades within minutes,
so B 'from pass' differs from C by at most one trading day and is not reported separately).
Payout receipt is modelled on the request day (processing time is not documented -> optimistic by a few days).
Windows that contain a NY data-gap day are excluded (same rule as the fair60 reference).
Horizons > 120 days are not modelable with 231 market days -> reported as NICHT BELASTBAR.
"""
import json
import sys
from datetime import timedelta
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from experiments.p0_repro import days_and_gaps, ledger, load_trades  # noqa: E402
from prop import sim  # noqa: E402

OUT = Path("F:/FOB-Alpha/alpha4/runs/cashflow"); OUT.mkdir(parents=True, exist_ok=True)

FLEX_EVAL = sim.Rules(name="Flex-eval", consistency_pct=0.40, min_trading_days=3, daily_loss_limit=1200)
FLEX_EVAL_NODLL = sim.Rules(name="Flex-eval-noDLL", consistency_pct=0.40, min_trading_days=3, daily_loss_limit=None)
PRO_EVAL = sim.Rules(name="Pro-eval", consistency_pct=None, min_trading_days=1, daily_loss_limit=1200)

FUNDED = {
    "Flex_total": sim.Rules(name="Flex-funded total-profit", consistency_pct=None, daily_loss_limit=1200,
                            scaling=((-1e9, 20), (1000, 30), (2000, 40)), qualifying_days=5, min_day_profit=150,
                            min_payout=500, max_payout_pct=0.5, payout_caps=(2000.0,), max_payouts=5,
                            payout_profit_base="total"),
    "Flex_cycle": sim.Rules(name="Flex-funded cycle-profit", consistency_pct=None, daily_loss_limit=1200,
                            scaling=((-1e9, 20), (1000, 30), (2000, 40)), qualifying_days=5, min_day_profit=150,
                            min_payout=500, max_payout_pct=0.5, payout_caps=(2000.0,), max_payouts=5,
                            payout_profit_base="cycle"),
    "Pro_caps": sim.Rules(name="Pro-funded caps 2000/2500", consistency_pct=None, daily_loss_limit=1200, scale_dll_pct=0.6,
                          funded_consistency_pct=0.40, funded_consistency_base="cycle", qualifying_days=0, min_day_profit=0,
                          min_payout=500, max_payout_pct=1.0, payout_caps=(2000.0, 2500.0), max_payouts=5,
                          payout_buffer_balance=52_100, min_cycle_profit=500),
    "Pro_nocaps": sim.Rules(name="Pro-funded no caps", consistency_pct=None, daily_loss_limit=1200, scale_dll_pct=0.6,
                            funded_consistency_pct=0.40, funded_consistency_base="cycle", qualifying_days=0, min_day_profit=0,
                            min_payout=500, max_payout_pct=1.0, payout_caps=(1e9,), max_payouts=5,
                            payout_buffer_balance=52_100, min_cycle_profit=500),
    "Pro_acctcons": sim.Rules(name="Pro-funded consistency on account profit", consistency_pct=None, daily_loss_limit=1200,
                              scale_dll_pct=0.6, funded_consistency_pct=0.40, funded_consistency_base="account",
                              qualifying_days=0, min_day_profit=0, min_payout=500, max_payout_pct=1.0,
                              payout_caps=(2000.0, 2500.0), max_payouts=5, payout_buffer_balance=52_100, min_cycle_profit=500),
}
PRODUCT = {"Flex_total": FLEX_EVAL, "Flex_cycle": FLEX_EVAL, "Pro_caps": PRO_EVAL, "Pro_nocaps": PRO_EVAL, "Pro_acctcons": PRO_EVAL}
HORIZONS = [30, 60, 90, 120]
FEES = [0, 50, 100, 150, 200, 250]   # hypothetical evaluation prices (NOT confirmed Lucid prices)


def window_ok(days, gaps, i, H):
    d0 = days[i]; end = d0 + timedelta(days=H - 1)
    return end <= days[-1] and not any(d0 <= g <= end for g in gaps)


def path_from_start(days, eval_led, fund_led, i, H, eval_rules, fund_rules, eval_size, fund_size, max_attempts=3):
    """Sequential attempts (new eval the day after a failure, at most max_attempts), then funded until horizon."""
    d0 = days[i]; end = d0 + timedelta(days=H - 1)
    attempts = 0; j = i; pass_day = None; failures = 0
    while attempts < max_attempts and j < len(days) and days[j] <= end:
        attempts += 1
        r = sim.run_eval(eval_led, j, (end - days[j]).days + 1, eval_rules, eval_size)
        if r["status"] == "PASSED":
            pass_day = r["pass_day"]; break
        if r["status"] == "FAILED":
            failures += 1
            k = days.index(r["decisive_day"]) + 1
            j = k
            continue
        break   # ACTIVE / RISK_BLOCKED / INSUFFICIENT_DATA at horizon
    payouts = []; funded_failed = False; fstart = None
    if pass_day is not None:
        k = days.index(pass_day) + 1
        if k < len(days) and days[k] <= end:
            fstart = days[k]
            f = sim.run_funded(fund_led, k, (end - days[k]).days + 1, fund_rules, fund_size)
            payouts = f["payouts"]; funded_failed = f["failed"]
    return {"start": d0, "attempts": attempts, "eval_failures": failures, "pass_day": pass_day,
            "days_to_pass": (pass_day - d0).days + 1 if pass_day else None, "funded_start": fstart,
            "funded_failed": funded_failed, "payouts": payouts,
            "first_payout_day": payouts[0]["day"] if payouts else None,
            "cash_to_trader": sum(p["to_trader"] for p in payouts)}


def monthly(paths, H, perspective="A"):
    """Cash received per 30-day month since day 0 of the perspective (zero months included)."""
    nm = H // 30; m = []
    for p in paths:
        if perspective == "A":
            base = p["start"]
        else:
            if p["funded_start"] is None:
                continue
            base = p["funded_start"]
        row = [0.0] * nm
        for x in p["payouts"]:
            k = (x["day"] - base).days // 30
            if 0 <= k < nm:
                row[k] += x["to_trader"]
        m.append(row)
    return np.array(m) if m else np.zeros((0, nm))


BINS = [(0, 0), (1, 249), (250, 499), (500, 999), (1000, 1399), (1400, 1999), (2000, 2999), (3000, 1e12)]


def dist(x):
    x = np.asarray(x, float)
    if len(x) == 0:
        return None
    q = lambda p: float(np.quantile(x, p))
    return {"n": int(len(x)), "mean": float(x.mean()), "median": q(.5), "p5": q(.05), "p25": q(.25), "p75": q(.75), "p95": q(.95)}


def main():
    days, gaps = days_and_gaps()
    t1 = load_trades("trades_br0_fee050_slip1.csv"); t2 = load_trades("trades_br0_fee050_slip2.csv")
    leds = {("P0", 1): ledger(t1, days), ("P0", 2): ledger(t2, days),
            ("P1", 1): ledger(t1, days, short_only=True), ("P1", 2): ledger(t2, days, short_only=True)}
    combos = [("P0", 3, "P0", 3), ("P0", 3, "P0", 2), ("P0", 3, "P1", 3), ("P1", 3, "P1", 3), ("P0", 3, "P0", 1)]
    out = {"note": __doc__, "horizons": {}, "combos": [f"EVAL {a}x{b} -> FUNDED {c}x{d}" for a, b, c, d in combos]}
    for H in HORIZONS:
        starts = [i for i in range(len(days)) if window_ok(days, gaps, i, H)]
        hres = {"starts": len(starts), "distinct_start_days": len(starts)}
        for slip in (1, 2):
            for prod, frules in FUNDED.items():
                erules = PRODUCT[prod]
                for ea, eb, fa, fb in combos:
                    key = f"{prod}|slip{slip}|EVAL {ea}x{eb}->FUNDED {fa}x{fb}"
                    paths = [path_from_start(days, leds[(ea, slip)], leds[(fa, slip)], i, H, erules, frules,
                                             sim.Sizing(mode="fixed", contracts=eb), sim.Sizing(mode="fixed", contracts=fb))
                             for i in starts]
                    cash = np.array([p["cash_to_trader"] for p in paths])
                    mA = monthly(paths, H, "A"); mC = monthly(paths, H, "C")
                    passed = sum(p["pass_day"] is not None for p in paths)
                    firsts = [(p["first_payout_day"] - p["start"]).days + 1 for p in paths if p["first_payout_day"]]
                    rec = {"n": len(paths), "passed": passed, "eval_failures": int(sum(p["eval_failures"] for p in paths)),
                           "funded_failed": int(sum(p["funded_failed"] for p in paths)),
                           "no_payout": int((cash == 0).sum()), "cash_to_trader": dist(cash),
                           "net_after_fee": {f: dist(cash - f * np.array([p["attempts"] for p in paths])) for f in FEES},
                           "share_negative_net": {f: float(((cash - f * np.array([p["attempts"] for p in paths])) < 0).mean()) for f in FEES},
                           "days_to_first_payout": dist(firsts) if firsts else None,
                           "monthly_A": {"months": mA.shape[1], "median_month": float(np.median(mA)) if mA.size else None,
                                         "bins": {f"{lo}-{hi if hi < 1e11 else '+'}": int(((mA >= lo) & (mA <= hi)).sum()) for lo, hi in BINS} if mA.size else None,
                                         "months_ge": {k: int((mA >= k).sum()) for k in (500, 1000, 1400, 2000)} if mA.size else None,
                                         "cells": int(mA.size)},
                           "monthly_C": {"n_paths": int(mC.shape[0]), "median_month": float(np.median(mC)) if mC.size else None,
                                         "months_ge": {k: int((mC >= k).sum()) for k in (500, 1000, 1400, 2000)} if mC.size else None,
                                         "cells": int(mC.size)},
                           "distinct_payout_days": len({x["day"] for p in paths for x in p["payouts"]}),
                           "distinct_pass_days": len({p["pass_day"] for p in paths if p["pass_day"]})}
                    hres[key] = rec
        out["horizons"][H] = hres
        print(H, "starts", len(starts))
    out["not_modelable"] = {"180": "NICHT BELASTBAR SCHAETZBAR (231 Markttage)", "365": "NICHT BELASTBAR SCHAETZBAR"}
    json.dump(out, open(OUT / "cashflow.json", "w"), indent=1, default=str)
    # compact table
    for H in HORIZONS:
        for key in [k for k in out["horizons"][H] if "|" in k and "slip1" in k and ("P0x3->FUNDED P0x3" in k or "->FUNDED P1x3" in k)]:
            r = out["horizons"][H][key]
            print(H, key, "n", r["n"], "pass", r["passed"], "nopay", r["no_payout"], "cash med", round(r["cash_to_trader"]["median"]),
                  "mean", round(r["cash_to_trader"]["mean"]), "neg@150", round(r["share_negative_net"][150], 2), "fundfail", r["funded_failed"])


if __name__ == "__main__":
    main()
