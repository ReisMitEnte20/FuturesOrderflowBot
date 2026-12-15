"""H4-I01 intraday momentum (first hour / overnight+first hour -> last half hour).

QQQ 1h (class D, bar START timestamps 09:30..15:30 ET; last bar = 15:30-16:00).
Entry at the OPEN of the 15:30 bar (market), exit at its CLOSE (16:00), both +/- slippage.
Predictor known at 10:30 ET (close of the 09:30 bar) -> no look-ahead.
Replication on NQ=F 1h (class C): predictor prior 16:00 close -> 10:00 close, trade 15:00-16:00 bar.
"""
import json
import sys
from pathlib import Path

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from engine.registry import Registry, fingerprint_frame  # noqa: E402
from experiments import daily_lab as L  # noqa: E402
from stats import robust  # noqa: E402

RES = pd.Timestamp("2026-12-14", tz="America/New_York")


def load_1h(name):
    d = pd.read_parquet(f"{L.YF}/1h/{name}.parquet")
    d.index = d.index.tz_convert("America/New_York")
    return d[d.index < RES].sort_index()


def ndx_level():
    n = L.load_yf_daily("IDX_NDX")["Close"]
    return n.shift(1)            # prior close, known before the session


def build_qqq():
    q = load_1h("QQQ"); lvl = ndx_level()
    q["d"] = q.index.normalize().tz_localize(None); q["hm"] = q.index.strftime("%H:%M")
    rows = []
    prev_close = None
    for d, g in q.groupby("d"):
        g = g.set_index("hm")
        if "09:30" not in g.index or "15:30" not in g.index:
            prev_close = g["Close"].iloc[-1] if len(g) else prev_close
            continue
        first = g.loc["09:30"]; last = g.loc["15:30"]
        rows.append({"d": d, "r_first": first["Close"] / first["Open"] - 1,
                     "r_on_first": (first["Close"] / prev_close - 1) if prev_close else np.nan,
                     "last_o": last["Open"], "last_c": last["Close"], "qclose": last["Close"]})
        prev_close = g["Close"].iloc[-1]
    df = pd.DataFrame(rows).set_index("d")
    df["level"] = lvl.reindex(df.index)
    df["f"] = df["level"] / df["qclose"].shift(1)
    return df.dropna(subset=["f"])


def build_nq():
    q = load_1h("NQ_F")
    q["d"] = q.index.normalize().tz_localize(None); q["hm"] = q.index.strftime("%H:%M")
    rows = []; prev16 = None
    for d, g in q.groupby("d"):
        g = g.set_index("hm")
        if d.weekday() >= 5:
            continue
        if all(h in g.index for h in ("09:00", "15:00")) and prev16 is not None:
            b9 = g.loc["09:00"]; b15 = g.loc["15:00"]
            rows.append({"d": d, "r_on_first": b9["Close"] / prev16 - 1, "r_first": b9["Close"] / b9["Open"] - 1,
                         "last_o": b15["Open"], "last_c": b15["Close"], "f": 1.0})
        if "15:00" in g.index:
            prev16 = g.loc["15:00"]["Close"]
    return pd.DataFrame(rows).set_index("d")


def pnl(df, side, slip_ticks):
    slip = slip_ticks * L.TICK
    entry = df["last_o"] * df["f"] + side * slip
    ex = df["last_c"] * df["f"] - side * slip
    return np.where(side == 0, 0.0, (ex - entry) * side * L.PV - 2 * 0.5 * (side != 0))


def evaluate(df, mask_split, pred_col, thr_mult, seed=4242):
    pred = df[pred_col].to_numpy()
    atr = pd.Series(np.abs(pred), index=df.index).rolling(20).mean().shift(1).to_numpy()
    side = np.sign(pred).astype(int)
    ok = mask_split & ~np.isnan(pred) & ((np.abs(pred) > thr_mult * atr) if thr_mult > 0 else True) & ~np.isnan(atr)
    out = {}
    for t in (0, 1, 2, 3):
        p = pnl(df, side, t)[ok]
        out[f"net_{t}t"] = float(p.sum()); out[f"mean_{t}t"] = float(p.mean()) if len(p) else None
    p1 = pnl(df, side, 1)[ok]
    # sign-randomisation control
    rng = np.random.default_rng(seed)
    p_long = pnl(df, np.ones(len(df), int), 1)[ok]; p_short = pnl(df, -np.ones(len(df), int), 1)[ok]
    means = np.empty(1000)
    for r in range(1000):
        s = rng.integers(0, 2, len(p1))
        means[r] = np.where(s == 1, p_long, p_short).mean()
    out.update({"n": int(ok.sum()), "p_ctrl": float((means >= p1.mean()).mean()) if len(p1) else 1.0,
                "ctrl_q975": float(np.quantile(means, 0.975)), "hit": float((p1 > 0).mean()) if len(p1) else None,
                "boot": robust.block_bootstrap_mean(p1, block=5, reps=10_000) if len(p1) > 5 else None})
    return out


def main():
    reg = Registry(); res = {}
    q = build_qqq(); fp = fingerprint_frame(q[["r_first", "last_o", "last_c"]])
    cut = q.index[int(len(q) * 0.6)]
    dev = (q.index < cut); val = ~dev
    res["qqq_days"] = len(q); res["cut"] = str(cut.date())
    rows = []
    for pc in ("r_first", "r_on_first"):
        for thr in (0.0, 0.25):
            params = {"pred": pc, "thr": thr}
            r = reg.run(lambda p, pc=pc, thr=thr: evaluate(q, dev, pc, thr), hypothesis_id="H4-I01", stage="screening",
                        split="dev", data_class="D", data_fp=fp, params=params)
            rows.append({"params": params, **r})
    hp = robust.holm([r["p_ctrl"] for r in rows])
    for r, h in zip(rows, hp):
        r["p_holm"] = float(h)
    cost_rt = 2 * L.TICK * L.PV + 1.0
    order = sorted(range(len(rows)), key=lambda i: (hp[i], -rows[i]["n"], -(rows[i]["mean_1t"] or 0)))
    best = order[0]
    passed = bool(hp[best] < 0.025 and rows[best]["mean_1t"] > 2 * cost_rt)
    res["dev"] = rows; res["dev_passed"] = passed
    print("I01 dev:", [(r["params"], r["n"], round(r["mean_1t"], 2), r["p_ctrl"], round(r["p_holm"], 3)) for r in rows], "passed", passed)
    if passed:
        bp = rows[best]["params"]
        v = reg.run(lambda p: evaluate(q, val, bp["pred"], bp["thr"]), hypothesis_id="H4-I01", stage="validation",
                    split="val", data_class="D", data_fp=fp, params=bp)
        res["val"] = v
        res["val_passed"] = bool(v["mean_2t"] > 0 and v["boot"]["p_le_0"] < 0.05 and v["p_ctrl"] < 0.10)
        print("I01 val:", v["n"], v["mean_2t"], v["p_ctrl"], v["boot"]["p_le_0"], res["val_passed"])
    # replication on NQ (class C), both periods, all 4 configs reported (descriptive)
    nq = build_nq(); nfp = fingerprint_frame(nq[["r_first", "last_o", "last_c"]])
    ndev = nq.index < cut; nval = ~ndev
    rep = []
    for pc in ("r_first", "r_on_first"):
        for thr in (0.0, 0.25):
            for nm, m in (("dev", ndev), ("val", nval)):
                r = reg.run(lambda p, pc=pc, thr=thr, m=m: evaluate(nq, m, pc, thr), hypothesis_id="H4-I01-NQ",
                            stage="replication", split=nm, data_class="C", data_fp=nfp, params={"pred": pc, "thr": thr})
                rep.append({"params": {"pred": pc, "thr": thr}, "split": nm, "n": r["n"], "mean_1t": r["mean_1t"],
                            "mean_2t": r["mean_2t"], "p_ctrl": r["p_ctrl"]})
    res["nq_replication"] = rep; res["nq_days"] = len(nq)
    for r in rep:
        print("NQ", r)
    json.dump(res, open(Path(L.ROOT) / "runs" / "batch1" / "i01.json", "w"), indent=1, default=str)


if __name__ == "__main__":
    main()
