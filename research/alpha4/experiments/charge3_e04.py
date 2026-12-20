"""ALPHA IV Charge 3, H4-E04 (explorative, class B/F, 2026): value-area edge re-entry.
Preregistered in commit cdedfd03 (docs/alpha4/ALPHA4_HYPOTHESIS_REGISTER.md, Gruppe E).
Levels: AlphaLab `valevels` (real footprint volume of the previous weekday's NY session, same profile code as V1).
Rule: 1m bar closes outside the VA, the next bar closes inside again -> enter at the open of the following bar toward
the POC; stop = extreme since leaving the VA -/+ 1 tick; target = POC; first signal per session; session close-out.
Output: F:/FOB-Alpha/alpha4/runs/charge3/e04.json
"""
import csv
import json
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from experiments import p0sim  # noqa: E402
from experiments.charge3_e import measure  # noqa: E402
from experiments.ledgers import days_and_gaps  # noqa: E402

OUT = Path("F:/FOB-Alpha/alpha4/runs/charge3")
TICK = 0.25


def levels():
    out = {}
    for r in csv.DictReader(open(OUT / "va_levels_prev_ny.csv", encoding="utf-8")):
        if not r["missing"]:
            out[(r["session"], r["day"])] = (float(r["vah"]), float(r["poc"]), float(r["val"]))
    return out


def signal(sess, vah, poc, val):
    b = sess["bars"]; c = b["close"].to_numpy(); h = b["high"].to_numpy(); lo = b["low"].to_numpy(); idx = b.index
    side = np.where(c > vah, 1, np.where(c < val, -1, 0))
    start = None
    for i in range(len(b) - 2):
        if side[i] != 0 and (i == 0 or side[i - 1] != side[i]):
            start = i
        if side[i] != 0 and side[i + 1] == 0 and start is not None:
            if side[i] == 1:   # came back from above -> short toward POC
                return {"decided": idx[i + 2], "long": False, "stop": float(h[start:i + 2].max()) + TICK, "poc": poc}
            return {"decided": idx[i + 2], "long": True, "stop": float(lo[start:i + 2].min()) - TICK, "poc": poc}
    return None


def run(S, L, slip):
    trades, skipped = [], {"no_signal": 0, "poc_behind_fill": 0, "stop_invalid": 0}
    for k in sorted(S, key=lambda k: (k[1], 0 if k[0] == "London" else 1)):
        if k not in L:
            continue
        vah, poc, val = L[k]
        s = signal(S[k], vah, poc, val)
        if s is None:
            skipped["no_signal"] += 1; continue
        bars = S[k]["bars"]
        fill = float(bars.loc[s["decided"], "open"]) + (slip * TICK if s["long"] else -slip * TICK)
        dist = (poc - fill) if s["long"] else (fill - poc)
        if dist < TICK:
            skipped["poc_behind_fill"] += 1; continue
        t = p0sim.simulate(S[k], s["decided"], s["long"], s["stop"], slip, target_pts=dist, target_r=1e9)
        if t is None:
            skipped["stop_invalid"] += 1; continue
        t.update(session=k[0], day=k[1], long=s["long"], kind="E04")
        trades.append(t)
    return trades, skipped


def main():
    S = p0sim.load_sessions(); L = levels(); days, gaps = days_and_gaps()
    res = {"sessions": len(S), "sessions_with_levels": sum(1 for k in S if k in L), "by_slip": {}}
    for slip in (1, 2, 3):
        tr, sk = run(S, L, slip)
        x = np.array([t["net"] for t in tr])
        daily = {}
        for t in tr:
            daily[t["day"]] = daily.get(t["day"], 0) + t["net"]
        best5 = sum(sorted(daily.values(), reverse=True)[:5])
        r = measure(tr, days, gaps) if len(tr) else {}
        r.update(skipped=sk, mean=round(float(x.mean()), 2) if len(x) else None, no_best5_days=round(float(x.sum() - best5), 2),
                 win_rate=round(float((x > 0).mean()), 3) if len(x) else None,
                 exits={e: sum(1 for t in tr if t["reason"] == e) for e in ("TakeProfit", "StopLoss", "SessionClose")},
                 by_session={s: round(sum(t["net"] for t in tr if t["session"] == s), 2) for s in ("London", "NewYork")},
                 by_side={"long": round(sum(t["net"] for t in tr if t["long"]), 2), "short": round(sum(t["net"] for t in tr if not t["long"]), 2)})
        res["by_slip"][f"{slip}t"] = r
    m = res["by_slip"]["2t"]
    res["exploratory"] = bool(m.get("trades", 0) >= 30 and m.get("net_1c", -1) > 0 and m["no_best5_days"] > 0)
    res["verdict"] = "EXPLORATORY" if res["exploratory"] else "REJECTED"
    json.dump(res, open(OUT / "e04.json", "w", encoding="utf-8"), indent=1, default=str)
    for k, r in res["by_slip"].items():
        print(k, {a: r.get(a) for a in ("trades", "net_1c", "mean", "pf", "maxdd_1c", "no_best5_days", "win_rate", "exits", "by_session", "by_side", "skipped")},
              "fair60", r.get("fair60"), "cash120 med", r.get("flex120_cash_median"))
    print("verdict", res["verdict"])


if __name__ == "__main__":
    main()
