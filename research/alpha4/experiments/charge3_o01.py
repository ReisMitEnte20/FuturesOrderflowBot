"""ALPHA IV Charge 3, H4-O01: frozen OIP-P on Kaggle NQ 1m 2023-2025 (class C), preregistered in commit cdedfd03 before this run.

Bars: Kaggle label = bar END (audit) -> bar open = label - 1 min (sensitivity: open = label). Session VWAP from bars (parity on 2026:
34/34 signals identical to the C# footprint VWAP). Execution/costs exactly as the AlphaLab engine (experiments/p0sim.simulate).
Output: F:/FOB-Alpha/alpha4/runs/charge3/o01.json + registry row.
"""
import json
import sys
from collections import defaultdict
from datetime import datetime, time, timedelta
from pathlib import Path
from zoneinfo import ZoneInfo

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from engine.registry import Registry, fingerprint_frame  # noqa: E402
from experiments import oipp, p0sim  # noqa: E402
from stats import robust  # noqa: E402

KAG = Path("F:/FOB-Alpha/alpha4/data/free/kaggle/tgtanalytics_nq_1m/NQ_1m_2022_2025.parquet")
OUT = Path("F:/FOB-Alpha/alpha4/runs/charge3"); OUT.mkdir(parents=True, exist_ok=True)
SEED, REPS = 4242, 1000
WIN = {"London": (ZoneInfo("Europe/London"), time(8, 0), time(11, 0)), "NewYork": (ZoneInfo("America/New_York"), time(9, 30), time(12, 0))}


def load(shift_min):
    k = pd.read_parquet(KAG)[["open", "high", "low", "close", "volume"]].astype(float)
    if k.index.tz is None:
        k.index = k.index.tz_localize("UTC")
    k = k.sort_index()
    k.index = k.index + pd.Timedelta(minutes=shift_min)
    return k


def sessions(k):
    days = sorted({d for d in k.index.tz_convert("America/New_York").date})
    out = {}; excl = defaultdict(int)
    for d in days:
        if d.weekday() >= 5:
            continue
        for name, (tz, a, b) in WIN.items():
            s0 = pd.Timestamp(datetime.combine(d, a, tz)).tz_convert("UTC"); s1 = pd.Timestamp(datetime.combine(d, b, tz)).tz_convert("UTC")
            g = k.loc[s0:s1 - pd.Timedelta(minutes=1)]
            exp = int((s1 - s0).total_seconds() // 60)
            if len(g) < 0.95 * exp:
                excl[f"{name}_coverage"] += 1; continue
            if len(g) > 1 and np.abs(np.diff(np.log(g["close"].to_numpy()))).max() > 0.02:
                excl[f"{name}_jump"] += 1; continue
            out[(name, d)] = {"start": s0, "end": s1, "close_out": s1 - pd.Timedelta(minutes=5), "bars": g}
    return out, dict(excl)


def vol_terciles(k, days):
    ny = k.tz_convert("America/New_York") if False else None
    et = k.index.tz_convert("America/New_York")
    rth = k[(et.hour * 60 + et.minute >= 9 * 60 + 30) & (et.hour * 60 + et.minute < 16 * 60)]
    cl = rth["close"].groupby(rth.index.tz_convert("America/New_York").date).last()
    lr = np.log(cl).diff()
    rv = lr.rolling(20, min_periods=10).std().shift(1)
    q1 = rv.expanding(min_periods=40).quantile(1 / 3).shift(1); q2 = rv.expanding(min_periods=40).quantile(2 / 3).shift(1)
    t = {}
    for d in cl.index:
        v, a, b = rv.get(d), q1.get(d), q2.get(d)
        t[d] = 1 if (v is None or a is None or np.isnan(v) or np.isnan(a)) else (0 if v <= a else (1 if v <= b else 2))
    return t


def run(shift_min):
    k = load(shift_min)
    S, excl = sessions(k)
    terc = vol_terciles(k, None)
    trades = []
    for key, s in sorted(S.items(), key=lambda x: x[1]["start"]):
        sig = oipp.detect(s["bars"], s["start"], s["close_out"])
        if "long" not in sig:
            continue
        row = {"session": key[0], "day": key[1], "long": sig["long"], "decided": sig["decided"], "stop": sig["stop"]}
        for slip in (1, 2, 3):
            t = p0sim.simulate(s, sig["decided"], sig["long"], sig["stop"], slip)
            if t is None:
                break
            row[f"net{slip}"] = t["net"]; row[f"reason{slip}"] = t["reason"]; row["r_pts"] = t["r_pts"] if slip == 1 else row["r_pts"]
        else:
            trades.append(row)
    return k, S, excl, terc, trades


def controls(S, terc, trades):
    pool = defaultdict(list)
    for (name, d), s in S.items():
        pool[(name, d.weekday(), terc.get(d, 1))].append((name, d))
    rng = np.random.default_rng(SEED)
    means = np.empty(REPS)
    for r in range(REPS):
        acc = []
        for t in trades:
            cand = pool[(t["session"], t["day"].weekday(), terc.get(t["day"], 1))]
            off = t["decided"] - S[(t["session"], t["day"])]["start"]
            for _ in range(8):
                c = cand[rng.integers(len(cand))]
                if c == (t["session"], t["day"]):
                    continue
                s = S[c]; ts = s["start"] + off
                if ts not in s["bars"].index:
                    continue
                op = s["bars"].at[ts, "open"]
                fill = op + 0.25 if t["long"] else op - 0.25
                stop = fill - t["r_pts"] if t["long"] else fill + t["r_pts"]
                x = p0sim.simulate(s, ts, t["long"], stop, 1)
                if x is not None:
                    acc.append(x["net"]); break
        means[r] = np.mean(acc) if acc else np.nan
    return means[~np.isnan(means)]


def stats(trades, S, terc, with_controls=True):
    out = {"n": len(trades)}
    if not trades:
        return out
    for slip in (1, 2, 3):
        x = np.array([t[f"net{slip}"] for t in trades])
        out[f"mean_{slip}t"] = float(x.mean()); out[f"net_{slip}t"] = float(x.sum())
        out[f"pf_{slip}t"] = float(x[x > 0].sum() / -x[x < 0].sum()) if (x < 0).any() else None
    x2 = np.array([t["net2"] for t in trades])
    daily = pd.Series(x2, index=[t["day"] for t in trades]).groupby(level=0).sum()
    alld = sorted({d for (_, d) in S})
    out["boot_2t"] = robust.block_bootstrap_mean(daily.reindex(alld, fill_value=0.0).to_numpy(), block=5, reps=10_000)
    out["no_best5_days_2t"] = float(np.sort(daily.to_numpy())[:-5].sum()) if len(daily) > 5 else None
    eq = np.cumsum(daily.reindex(alld, fill_value=0.0).to_numpy())
    out["maxdd_2t_1mnq"] = float((np.maximum.accumulate(np.r_[0, eq])[1:] - eq).max())
    for key, f in (("by_session", lambda t: t["session"]), ("by_year", lambda t: str(t["day"].year)), ("by_side", lambda t: "long" if t["long"] else "short")):
        g = defaultdict(list)
        for t in trades:
            g[f(t)].append(t["net2"])
        out[key] = {a: {"n": len(b), "net_2t": round(float(np.sum(b)), 2), "mean_2t": round(float(np.mean(b)), 2)} for a, b in sorted(g.items())}
    ex = defaultdict(int)
    for t in trades:
        ex[t["reason2"]] += 1
    out["exit_reasons_2t"] = dict(ex)
    if with_controls:
        cm = controls(S, terc, trades)
        out["ctrl_mean_1t"] = float(cm.mean()); out["ctrl_reps"] = int(len(cm))
        out["p_ctrl"] = float((np.sum(cm >= out["mean_1t"]) + 1) / (len(cm) + 1))
    out["confirmed"] = bool(out["n"] >= 40 and out["mean_2t"] > 0 and (out["boot_2t"]["p_le_0"] or 1) < 0.05
                            and out.get("p_ctrl", 1) < 0.10 and (out["no_best5_days_2t"] or -1) > 0) if with_controls else None
    return out


def main():
    k, S, excl, terc, trades = run(-1)
    fp = fingerprint_frame(k[["open", "high", "low", "close"]])
    reg = Registry()
    res = reg.run(lambda p: stats(trades, S, terc), hypothesis_id="H4-O01", stage="independent_test", split="all",
                  data_class="C", data_fp=fp, params={"rule": "OIP-P frozen 2026-12-07", "bar_open": "label-1min", "vwap": "bar"})
    sens_k, sens_S, _, sens_terc, sens_trades = run(0)
    sens = stats(sens_trades, sens_S, sens_terc, with_controls=False)
    out = {"sessions_usable": len(S), "excluded": excl, "first": str(min(d for _, d in S)), "last": str(max(d for _, d in S)),
           "main": res, "sensitivity_bar_open_eq_label": sens,
           "trades": [{**{a: (str(b) if not isinstance(b, (int, float, bool)) else b) for a, b in t.items()}} for t in trades]}
    json.dump(out, open(OUT / "o01.json", "w", encoding="utf-8"), indent=1, default=str)
    print(json.dumps({a: b for a, b in res.items() if a != "boot_2t"}, indent=1, default=str))
    print("boot", res.get("boot_2t")); print("sens", {a: sens.get(a) for a in ("n", "mean_1t", "mean_2t", "mean_3t", "net_2t")})


if __name__ == "__main__":
    main()
