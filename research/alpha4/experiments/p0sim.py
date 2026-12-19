"""Python port of the AlphaLab OHLC-1m trade simulation and the B/R0 day/position rule (ALPHA IV phase 2, Charge 3).

Faithful to src/TradingBot.Alpha/AlphaSim.cs + OhlcFillRules.cs + Pair.Decide (P0):
  entry = open of the bar starting at decided_at +/- slip; stop = structural signal stop; target = fill +/- 2R (R from the fill);
  stop checked before target in the same bar (incl. the entry bar); gap through stop/target at bar open fills at the open;
  close-out = close of the first bar whose close time >= session close-out (end - 5 min) -/+ slip; fee 0.50/side, 1 MNQ (2 USD/pt).
  P0 day rule: at most one open position; OIP-P only if no V1 was taken earlier that trading day.
Parity gate: the base configuration must reproduce trades_br0_fee050_slip{1,2}.csv trade by trade before any variant is read.
Extra exits for Charge 3 (explorative, class B/F): time_limit (bars) and target_pts (cap the 2R target at a point distance).
"""
import csv
from datetime import datetime, timedelta
from pathlib import Path

import pandas as pd

V1 = Path("F:/FOB-Alpha/data/v1/candles")
REF = Path("F:/FOB-Alpha/export-staging/reference")
TICK, PV, FEE = 0.25, 2.0, 0.50


def rt(x):
    return round(x / TICK) * TICK


def load_sessions():
    """{(session, day): dict(start, end, close_out, bars=DataFrame indexed by open time UTC)}"""
    meta = {(r["session"], r["day"]): r for r in csv.DictReader(open(REF / "sessions_levels.csv", encoding="utf-8"))}
    out = {}
    for sess in ("London", "NewYork"):
        df = pd.read_csv(V1 / f"MNQ_1m_{sess}.csv")
        df["t"] = pd.to_datetime(df["timestamp"], utc=True)
        df["day"] = df["t"].dt.strftime("%Y-%m-%d")
        for day, g in df.groupby("day"):
            m = meta.get((sess, day))
            if m is None:
                continue
            s0, s1 = pd.Timestamp(m["start_utc"]), pd.Timestamp(m["end_utc"])
            g = g[(g.t >= s0) & (g.t < s1)].set_index("t")[["open", "high", "low", "close", "volume"]].astype(float)
            out[(sess, day)] = {"start": s0, "end": s1, "close_out": pd.Timestamp(m["close_out_utc"]), "bars": g}
    return out


def simulate(sess, decided_at, long, stop, slip_ticks, time_limit=None, target_pts=None, target_r=2.0):
    bars = sess["bars"]
    if decided_at not in bars.index:
        return None
    slip = slip_ticks * TICK
    k0 = bars.index.get_loc(decided_at)
    o = bars["open"].to_numpy(); h = bars["high"].to_numpy(); lo = bars["low"].to_numpy(); c = bars["close"].to_numpy()
    idx = bars.index
    fill = o[k0] + slip if long else o[k0] - slip
    stop = rt(stop)
    if (long and stop >= fill) or (not long and stop <= fill):
        return None
    r = abs(fill - stop)
    dist = target_r * r if target_pts is None else min(target_r * r, max(TICK, rt(target_pts)))
    target = rt(fill + dist if long else fill - dist)
    mae = 0.0
    for k in range(k0, len(bars)):
        held = k - k0 + 1
        mae = max(mae, (fill - lo[k]) if long else (h[k] - fill))
        px = reason = None
        if long:
            if o[k] <= stop: px, reason = o[k] - slip, "StopLoss"
            elif o[k] >= target: px, reason = o[k], "TakeProfit"
            elif lo[k] <= stop: px, reason = stop - slip, "StopLoss"
            elif h[k] >= target: px, reason = target, "TakeProfit"
        else:
            if o[k] >= stop: px, reason = o[k] + slip, "StopLoss"
            elif o[k] <= target: px, reason = o[k], "TakeProfit"
            elif h[k] >= stop: px, reason = stop + slip, "StopLoss"
            elif lo[k] <= target: px, reason = target, "TakeProfit"
        close_t = idx[k] + timedelta(minutes=1)
        if px is None and close_t >= sess["close_out"]:
            px, reason = (c[k] - slip if long else c[k] + slip), "SessionClose"
        if px is None and time_limit is not None and held >= time_limit:
            px, reason = (c[k] - slip if long else c[k] + slip), "TimeExit"
        if px is not None:
            net = (px - fill) * (1 if long else -1) * PV - 2 * FEE
            return {"entry_utc": idx[k0], "exit_utc": close_t,
                    "fill": fill, "stop": stop, "target": target, "exit": px, "reason": reason, "net": net, "r_pts": r, "mae_pts": mae, "held": held}
    px = c[-1] - slip if long else c[-1] + slip
    return {"entry_utc": idx[k0], "exit_utc": idx[-1] + timedelta(minutes=1), "fill": fill, "stop": stop, "target": target, "exit": px,
            "reason": "EndOfData", "net": (px - fill) * (1 if long else -1) * PV - 2 * FEE, "r_pts": r, "mae_pts": mae, "held": len(bars) - k0}


def signals():
    rows = list(csv.DictReader(open(REF / "signals_reference.csv", encoding="utf-8")))
    for r in rows:
        r["decided"] = pd.Timestamp(r["decided_at_utc"])
        r["long_b"] = r["long"] == "1"
    return rows


def decide_p0(sessions, sigs, slip, short_only=False, **exit_kw):
    """Candidates -> taken trades with the P0 rule (one position, OIP-P only before the first taken V1 of the day)."""
    cands = []
    for s in sigs:
        if short_only and s["long_b"]:
            continue
        sess = sessions.get((s["session"], s["day"]))
        if sess is None:
            continue
        t = simulate(sess, s["decided"], s["long_b"], float(s["struct_stop"]), slip, **exit_kw)
        if t is None:
            continue
        t.update(signal_id=s["signal_id"], kind=s["kind"], session=s["session"], day=s["day"], long=s["long_b"])
        cands.append(t)
    cands.sort(key=lambda t: (t["day"], t["entry_utc"], 0 if t["kind"] == "V1" else 1, int(t["signal_id"])))
    taken = []; busy_until = None; v1_day = set()
    for t in cands:
        if busy_until is not None and t["entry_utc"] < busy_until:
            continue
        if t["kind"] == "OIP-P" and t["day"] in v1_day:
            continue
        taken.append(t); busy_until = t["exit_utc"]
        if t["kind"] == "V1":
            v1_day.add(t["day"])
    return taken


def parity(sessions, sigs):
    res = {}
    for slip in (1, 2):
        ref = list(csv.DictReader(open(REF / f"trades_br0_fee050_slip{slip}.csv", encoding="utf-8")))
        got = decide_p0(sessions, sigs, slip)
        same_ids = [t["signal_id"] for t in got] == [r["signal_id"] for r in ref]
        diffs = sum(1 for t, r in zip(got, ref) if abs(t["net"] - float(r["net_usd_1c"])) > 1e-6 or t["reason"] != r["exit_reason"])
        res[slip] = {"ref_trades": len(ref), "py_trades": len(got), "same_ids_in_order": same_ids, "net_or_reason_diffs": diffs,
                     "ref_net": round(sum(float(r["net_usd_1c"]) for r in ref), 2), "py_net": round(sum(t["net"] for t in got), 2)}
    return res


if __name__ == "__main__":
    S = load_sessions(); G = signals()
    print(parity(S, G))
