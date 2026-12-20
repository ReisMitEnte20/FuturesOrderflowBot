"""ALPHA IV Charge 3, group E (explorative, class B/F, 2026): P0 time exit (E01), range target (E02), HAR sizing (E03).
Preregistered in commit cdedfd03. Simulator = experiments/p0sim.py (parity: 172/172 trades identical to the C# engine).
Output: F:/FOB-Alpha/alpha4/runs/charge3/e.json
"""
import json
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from experiments import p0sim  # noqa: E402
from experiments.cashflow import FUNDED, PRODUCT, path_from_start, window_ok  # noqa: E402
from experiments.ledgers import days_and_gaps  # noqa: E402
from prop import sim  # noqa: E402

OUT = Path("F:/FOB-Alpha/alpha4/runs/charge3"); OUT.mkdir(parents=True, exist_ok=True)
FLEX = sim.Rules(name="LucidFlex50K-eval(e60)", consistency_pct=0.40, min_trading_days=3, daily_loss_limit=1200)


def to_ledger(trades, days, mult=None):
    by = {d: [] for d in days}
    for t in trades:
        d = __import__("datetime").date.fromisoformat(t["day"])
        m = (mult or {}).get(d, 1)
        by[d].append({"pnl_pc": t["net"] * m, "mae_pc": (t["mae_pts"] * 2 + 1.0) * m, "risk_pc": (t["r_pts"] * 2 + 1.0) * m,
                      "time": str(t["entry_utc"]), "long": t["long"]})
    return [(d, by[d]) for d in days]


def measure(trades, days, gaps, mult=None, contracts=3):
    x = np.array([t["net"] for t in trades])
    eq = np.cumsum(x); dd = float((np.maximum.accumulate(np.r_[0, eq])[1:] - eq).max()) if len(x) else 0.0
    led = to_ledger(trades, days, mult)
    sz = sim.Sizing(mode="fixed", contracts=1 if mult else contracts)
    s60 = [i for i in range(len(days)) if window_ok(days, gaps, i, 60)]
    fair = sim.summarize_starts([sim.run_eval(led, i, 60, FLEX, sz) for i in s60])
    s120 = [i for i in range(len(days)) if window_ok(days, gaps, i, 120)]
    paths = [path_from_start(days, led, led, i, 120, PRODUCT["Flex_total"], FUNDED["Flex_total"], sz, sz) for i in s120]
    cash = np.array([p["cash_to_trader"] for p in paths])
    return {"trades": len(x), "net_1c": round(float(x.sum()), 2), "pf": round(float(x[x > 0].sum() / -x[x < 0].sum()), 3) if (x < 0).any() else None,
            "maxdd_1c": round(dd, 2), "fair60": {k: fair[k] for k in ("n", "PASSED", "FAILED", "ACTIVE", "RISK_BLOCKED", "median_days_to_pass")},
            "flex120_cash_median": float(np.median(cash)), "flex120_cash_mean": float(cash.mean()), "flex120_no_payout": int((cash == 0).sum()),
            "flex120_funded_failed": int(sum(p["funded_failed"] for p in paths))}


def session_range_targets(S):
    """{(session, day): 0.5 * median(high-low) of the 10 previous sessions of the same type} (causal)."""
    out = {}
    for name in ("London", "NewYork"):
        keys = sorted([k for k in S if k[0] == name], key=lambda k: k[1])
        rng = [float(S[k]["bars"]["high"].max() - S[k]["bars"]["low"].min()) if len(S[k]["bars"]) else np.nan for k in keys]
        for i, k in enumerate(keys):
            prev = [r for r in rng[max(0, i - 10):i] if not np.isnan(r)]
            if len(prev) >= 5:
                out[k] = 0.5 * float(np.median(prev))
    return out


def decide_with_range(S, sigs, slip, tgt, short_only=False):
    """P0 decision with per-session target cap (sessions without 5 prior sessions keep 2R)."""
    cands = []
    for s in sigs:
        if short_only and s["long_b"]:
            continue
        sess = S.get((s["session"], s["day"]))
        if sess is None:
            continue
        t = p0sim.simulate(sess, s["decided"], s["long_b"], float(s["struct_stop"]), slip, target_pts=tgt.get((s["session"], s["day"])))
        if t is None:
            continue
        t.update(signal_id=s["signal_id"], kind=s["kind"], session=s["session"], day=s["day"], long=s["long_b"])
        cands.append(t)
    cands.sort(key=lambda t: (t["day"], t["entry_utc"], 0 if t["kind"] == "V1" else 1, int(t["signal_id"])))
    taken, busy, v1 = [], None, set()
    for t in cands:
        if busy is not None and t["entry_utc"] < busy:
            continue
        if t["kind"] == "OIP-P" and t["day"] in v1:
            continue
        taken.append(t); busy = t["exit_utc"]
        if t["kind"] == "V1":
            v1.add(t["day"])
    return taken


def har_multipliers(S, days):
    """E03: contracts per day = clip(round(3*m/sig), 2, 4) from the NY session range (causal)."""
    import datetime as dt
    ny = {k[1]: float(v["bars"]["high"].max() - v["bars"]["low"].min()) for k, v in S.items() if k[0] == "NewYork" and len(v["bars"])}
    order = sorted(ny)
    sig = {}
    for i, d in enumerate(order):
        if i >= 5:
            sig[d] = 0.5 * ny[order[i - 1]] + 0.5 * float(np.mean([ny[x] for x in order[i - 5:i]]))
    mult = {}; hist = []
    for d in order:
        if d in sig:
            if len(hist) >= 10:
                m = float(np.median(hist))
                mult[dt.date.fromisoformat(d)] = int(np.clip(round(3 * m / sig[d]), 2, 4))
            hist.append(sig[d])
    return {d: mult.get(d, 3) for d in days}


def main():
    S = p0sim.load_sessions(); G = p0sim.signals(); days, gaps = days_and_gaps()
    assert all(v["same_ids_in_order"] and v["net_or_reason_diffs"] == 0 for v in p0sim.parity(S, G).values()), "parity gate failed"
    tgt = session_range_targets(S)
    res = {"parity": "ok (172/172 bei 1 und 2 Ticks)", "variants": {}}
    for v, short in (("P0", False), ("P1", True)):
        for slip in (1, 2):
            base = p0sim.decide_p0(S, G, slip, short_only=short)
            res["variants"][f"{v}_base_{slip}t"] = measure(base, days, gaps)
            for n in (30, 60):
                res["variants"][f"{v}_E01_time{n}_{slip}t"] = measure(p0sim.decide_p0(S, G, slip, short_only=short, time_limit=n), days, gaps)
            res["variants"][f"{v}_E02_range_{slip}t"] = measure(decide_with_range(S, G, slip, tgt, short), days, gaps)
            mult = har_multipliers(S, days)
            res["variants"][f"{v}_E03_har_{slip}t"] = measure(base, days, gaps, mult=mult)
            res["variants"][f"{v}_E03_har_{slip}t"]["contracts_hist"] = {str(c): sum(1 for x in mult.values() if x == c) for c in (2, 3, 4)}
    base = res["variants"]
    for k, r in base.items():
        if "_base_" in k:
            continue
        v = k.split("_")[0]; slip = k[-2:]
        b = base[f"{v}_base_{slip}"]
        r["delta_net"] = round(r["net_1c"] - b["net_1c"], 2) if "_E03_" not in k else None
        r["exploratory"] = bool((r["net_1c"] >= b["net_1c"] if "_E03_" not in k else True) and r["fair60"]["PASSED"] >= b["fair60"]["PASSED"]
                                and r["fair60"]["FAILED"] <= b["fair60"]["FAILED"])
    json.dump(res, open(OUT / "e.json", "w", encoding="utf-8"), indent=1, default=str)
    for k, r in res["variants"].items():
        print(f"{k:22} n={r['trades']:3} net={r['net_1c']:8} pf={r['pf']} dd={r['maxdd_1c']} fair60={r['fair60']['PASSED']}/{r['fair60']['FAILED']}/{r['fair60']['RISK_BLOCKED']} "
              f"cash120 med={r['flex120_cash_median']:.0f} mean={r['flex120_cash_mean']:.0f} fundfail={r['flex120_funded_failed']} expl={r.get('exploratory')}")


if __name__ == "__main__":
    main()
