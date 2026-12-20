"""ALPHA IV phase 2, tasks 1+2: corrected P1 (chronological re-simulation, 86 trades) and P0/P1 at 1, 2 and 3 ticks.

Ledgers from experiments/ledgers.py (C# AlphaLab `slipgrid`). Also reproduces the wrong ALPHA IV phase-1 P1 (shorts filtered from the
P0 ledger, 85 trades) so that every number that depended on it can be compared. Class B/F 2026, explorative; no forward data.
Output: F:/FOB-Alpha/alpha4/runs/phase2/p0p1.json
"""
import csv
import json
import sys
from collections import defaultdict
from datetime import timedelta
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from experiments import ledgers as L  # noqa: E402
from prop import sim  # noqa: E402

OUT = Path("F:/FOB-Alpha/alpha4/runs/phase2"); OUT.mkdir(parents=True, exist_ok=True)
FLEX = sim.Rules(name="LucidFlex50K-eval(e60)", consistency_pct=0.40, min_trading_days=3, daily_loss_limit=1200)
SZ = sim.Sizing(mode="fixed", contracts=3)


def eligible(days, gaps, i, H):
    d0 = days[i]; end = d0 + timedelta(days=H - 1)
    return end <= days[-1] and not any(d0 <= g <= end for g in gaps)


def trade_stats(tr):
    pnl = np.array([float(t["net_usd_1c"]) for t in sorted(tr, key=lambda r: r["entry_utc"])])
    eq = np.cumsum(pnl); dd = float(np.max(np.maximum.accumulate(np.r_[0, eq]) - np.r_[0, eq]))
    wins, losses = pnl[pnl > 0].sum(), -pnl[pnl < 0].sum()
    by_day = defaultdict(float); by_month = defaultdict(float); sess = defaultdict(float); side = defaultdict(lambda: [0, 0.0])
    kind = defaultdict(lambda: [0, 0.0])
    for t in tr:
        x = float(t["net_usd_1c"]); by_day[t["day"]] += x; by_month[t["day"][:7]] += x; sess[t["session"]] += x
        s = "long" if t["long"] == "1" else "short"; side[s][0] += 1; side[s][1] += x
        kind[t["kind"]][0] += 1; kind[t["kind"]][1] += x
    best5 = sorted(by_day.values(), reverse=True)[:5]
    ex = defaultdict(int)
    for t in tr:
        ex[t["exit_reason"]] += 1
    return {"trades": len(pnl), "net": round(float(pnl.sum()), 2), "avg": round(float(pnl.mean()), 2),
            "pf": round(float(wins / losses), 3) if losses else None, "max_dd_1c": round(dd, 2),
            "net_no_best5_days": round(float(pnl.sum() - sum(best5)), 2), "trade_days": len(by_day),
            "positive_months": sum(v > 0 for v in by_month.values()), "months": len(by_month),
            "sessions": {k: round(v, 2) for k, v in sess.items()}, "side": {k: [v[0], round(v[1], 2)] for k, v in side.items()},
            "kind": {k: [v[0], round(v[1], 2)] for k, v in kind.items()}, "exit_reasons": dict(ex)}


def accounts(led, days, gaps):
    s30 = [i for i in range(len(days)) if eligible(days, gaps, i, 30)]
    s60 = [i for i in range(len(days)) if eligible(days, gaps, i, 60)]
    out = {"starts30": len(s30)}
    for H in (14, 30, 60):
        r = [sim.run_eval(led, i, H, FLEX, SZ) for i in s30]
        out[f"pass_by{H}_of_starts30"] = sum(x["status"] == "PASSED" for x in r)
    out["fair60"] = sim.summarize_starts([sim.run_eval(led, i, 60, FLEX, SZ) for i in s60])
    return out


def main():
    days, gaps = L.days_and_gaps()
    res = {"reference_check": L.check_reference(), "variants": {}}
    for v, s, m in L.VARIANTS:
        tr = L.load(v, s, m)
        res["variants"][L.label(v, s, m)] = {"variant": v, "slip": s, "mode": m, "stats": trade_stats(tr),
                                              "accounts": accounts(L.ledger(tr, days), days, gaps)}
        print(L.label(v, s, m), json.dumps(res["variants"][L.label(v, s, m)]["stats"]["net"]),
              json.dumps(res["variants"][L.label(v, s, m)]["accounts"]["fair60"]))
    # the wrong phase-1 P1 (shorts filtered out of the P0 ledger) for the correction table
    for s in (1, 2):
        ref = list(csv.DictReader(open(L.REF / f"trades_br0_fee050_slip{s}.csv", encoding="utf-8")))
        tr = [t for t in ref if t["long"] == "0"]
        res["variants"][f"P1filtered_{s}t"] = {"variant": "P1filtered", "slip": s, "mode": "engine", "stats": trade_stats(tr),
                                               "accounts": accounts(L.ledger(tr, days), days, gaps),
                                               "note": "FALSCH (ALPHA IV Phase 1): Shorts aus dem P0-Ledger gefiltert"}
    p1 = {t["signal_id"] for t in L.load("P1", 1)}; p1f = {t["signal_id"] for t in L.load("P0", 1) if t["long"] == "0"}
    res["diff_P1_vs_filtered"] = {"only_in_P1": sorted(p1 - p1f), "only_in_filtered": sorted(p1f - p1)}
    json.dump(res, open(OUT / "p0p1.json", "w", encoding="utf-8"), indent=1, default=str, allow_nan=False)
    print(json.dumps(res["reference_check"]), json.dumps(res["diff_P1_vs_filtered"]))


if __name__ == "__main__":
    main()
