"""ALPHA IV charge 1 runner: dev screening -> decision -> single validation run.

Usage: python batch1_run.py [--only H4-D01,...]
Results: F:/FOB-Alpha/alpha4/runs/batch1/results.json (+ registry rows in state/experiments.sqlite)
Sealed data are NOT touched here.
"""
from __future__ import annotations

import argparse
import glob
import json
import os
import sys
from pathlib import Path

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from engine.registry import Registry, fingerprint_frame  # noqa: E402
from experiments import daily_lab as L  # noqa: E402
from stats import robust  # noqa: E402

OUT = Path(L.ROOT) / "runs" / "batch1"
EXEC1 = L.Exec(slip_ticks=1.0)
COST_RT = 2 * 1.0 * L.TICK * L.PV + 2 * EXEC1.fee_side      # round trip cost USD at 1 tick


def fomc_dates() -> set | None:
    for pat in (f"{L.ROOT}/data/free/events/*fomc*.parquet", f"{L.ROOT}/data/free/**/*fomc*.parquet",
                f"{L.ROOT}/data/free/**/*fomc*.csv"):
        fs = glob.glob(pat, recursive=True)
        if fs:
            f = fs[0]
            d = pd.read_parquet(f) if f.endswith(".parquet") else pd.read_csv(f)
            if "scheduled" in d.columns:   # Praezisierung 2026-12-16: nur geplante Sitzungen (sonst Look-ahead)
                d = d[d["scheduled"].astype(bool)]
            col = next((c for c in d.columns if "date" in c.lower()), d.columns[0])
            return set(pd.to_datetime(d[col]).dt.date), f
    return None


def stats_block(pnl_days: np.ndarray) -> dict:
    s = robust.block_bootstrap_mean(pnl_days, block=5, reps=10_000)
    return {"mean": s["mean"], "p_le_0": s["p_le_0"], "ci95": s["ci95"]}


def evaluate_config(df, split, ev_mask, ev_side, stop, extra=None):
    m = L.split_mask(df, split)
    out = {}
    for ticks in (0, 1, 2, 3, 4, 5):
        ex = L.Exec(slip_ticks=ticks)
        pl = L.day_pnl(df, np.ones(len(df)), stop, ex); ps = L.day_pnl(df, -np.ones(len(df)), stop, ex)
        sel = np.flatnonzero(ev_mask & m)
        pnl = np.where(ev_side[sel] > 0, pl[sel], ps[sel])
        out[f"net_{ticks}t"] = float(pnl.sum()); out[f"mean_{ticks}t"] = float(pnl.mean()) if len(pnl) else None
        if ticks == 1:
            ct = L.control_test(df, pl, ps, ev_mask, ev_side, m)
            out.update({k: ct[k] for k in ct})
            out["boot"] = stats_block(pnl) if len(pnl) > 5 else None
            half = len(pnl) // 2
            out["halves_same_sign"] = bool(len(pnl) > 10 and np.sign(pnl[:half].mean()) == np.sign(pnl[half:].mean()))
            gains = pnl[pnl > 0].sum(); losses = -pnl[pnl < 0].sum()
            out["pf"] = float(gains / losses) if losses > 0 else None
            eq = np.cumsum(pnl); out["maxdd"] = float((np.maximum.accumulate(np.r_[0, eq])[1:] - eq).max()) if len(eq) else 0
            out["no_best5"] = robust.without_best(pnl, 5)
    if extra:
        out.update(extra)
    return out


def main():
    ap = argparse.ArgumentParser(); ap.add_argument("--only", default="")
    a = ap.parse_args()
    only = set(filter(None, a.only.split(",")))
    OUT.mkdir(parents=True, exist_ok=True)
    df = L.build_frame()
    fp = fingerprint_frame(df[["o", "h", "l", "c", "ndx", "vix"]])
    reg = Registry()
    n = len(df); ones = np.ones(n, int)
    tom_pos, tom_neg = L.tom_index(df)
    pre_h, half = L.pre_holiday(df)
    opex_fri, opex_mon = L.third_fridays(df)
    fomc = fomc_dates()
    atrp = df["atr_pct"].to_numpy()
    results = {"data_fp": fp, "rows": n, "first": str(df.index[0].date()), "last": str(df.index[-1].date()),
               "cost_rt_1tick": COST_RT, "hypotheses": {}}

    def H(hid, configs, primary=None, kind="control"):
        if only and hid not in only:
            return
        rows = []
        for cfg in configs:
            params = {k: v for k, v in cfg.items() if k not in ("mask", "side")}
            def fn(_p, cfg=cfg):
                return evaluate_config(df, "dev", cfg["mask"], cfg["side"], cfg.get("stop"))
            r = reg.run(fn, hypothesis_id=hid, stage="screening", split="dev", data_class="D", data_fp=fp, params=params)
            rows.append({"params": params, **r})
        # decision
        pvals = [r.get("p_ctrl", 1.0) if r.get("n", 0) else 1.0 for r in rows]
        holm = robust.holm(pvals) if rows else []
        for r, hp in zip(rows, holm):
            r["p_ctrl_holm"] = float(hp)
            r["passes_cfg"] = bool(r.get("n", 0) and r["p_ctrl"] < 0.025 and r["mean_1t"] is not None and r["mean_1t"] > 2 * COST_RT)
        if primary is not None:
            pr = rows[primary]
            passed = pr["passes_cfg"]
        else:
            best = int(np.argmin(holm)) if rows else None
            passed = bool(best is not None and holm[best] < 0.025 and rows[best]["mean_1t"] > 2 * COST_RT)
        results["hypotheses"][hid] = {"configs": rows, "dev_passed": passed, "primary": primary}
        print(f"{hid}: dev_passed={passed}  best p_ctrl={min(pvals):.3f}  n={rows[0].get('n')}")
        if passed:
            cands = [i for i, r in enumerate(rows) if r["passes_cfg"]] or [primary]
            # Auswahlregel laut Nachtrag 2026-12-15: kleinste Holm-p, dann groesseres n, dann hoeheres Mittel
            bi = min(cands, key=lambda i: (rows[i]["p_ctrl_holm"], -rows[i].get("n", 0), -(rows[i]["mean_1t"] or 0)))
            cfg = configs[bi]
            params = {k: v for k, v in cfg.items() if k not in ("mask", "side")}
            def fv(_p, cfg=cfg):
                return evaluate_config(df, "val", cfg["mask"], cfg["side"], cfg.get("stop"))
            v = reg.run(fv, hypothesis_id=hid, stage="validation", split="val", data_class="D", data_fp=fp, params=params)
            vp = bool(v.get("n", 0) and v["mean_2t"] is not None and v["mean_2t"] > 0 and v["boot"] and v["boot"]["p_le_0"] < 0.05
                      and v.get("p_ctrl", 1) < 0.10)
            results["hypotheses"][hid].update({"val_config": params, "val": v, "val_passed": vp})
            print(f"   validation: passed={vp} n={v.get('n')} mean2t={v.get('mean_2t')} p_boot={v['boot']['p_le_0'] if v['boot'] else None} p_ctrl={v.get('p_ctrl')}")

    stops = [None, 1.0, 1.5]
    # H4-D01 turn of month
    windows = {"[-1,+3]": (-1, 3), "[-2,+3]": (-2, 3), "[-1,+2]": (-1, 2), "[0,+3]": (0, 3)}
    cfgs = []
    for wn, (lo, hi) in windows.items():
        mask = ((tom_neg >= lo) & (tom_neg <= -1) if lo < 0 else np.zeros(n, bool)) | ((tom_pos >= 1) & (tom_pos <= hi))
        for st in stops:
            cfgs.append({"window": wn, "stop": st, "mask": mask, "side": ones})
    H("H4-D01", cfgs, primary=0)
    # H4-D02 pre-holiday
    cfgs = []
    for st in (None, 1.0):
        for inc in (True, False):
            mask = pre_h if inc else (pre_h & ~half)
            cfgs.append({"stop": st, "include_half_days": inc, "mask": mask, "side": ones})
    H("H4-D02", cfgs)
    # H4-D03 FOMC
    if fomc:
        dates, src = fomc
        mask = np.array([d.date() in dates for d in df.index])
        H("H4-D03", [{"stop": st, "mask": mask, "side": ones, "src": os.path.basename(src)} for st in (None, 1.0)])
    else:
        results["hypotheses"]["H4-D03"] = {"status": "PENDING_DATA", "note": "FOMC-Termine noch nicht im Datenbestand"}
    # H4-D04a/b gaps
    gap = df["gap"].to_numpy(); gsign = np.sign(gap)
    for hid, mode in (("H4-D04a", -1), ("H4-D04b", 1)):
        cfgs = []
        for g in (0.25, 0.5, 0.75, 1.0):
            mask = np.abs(gap) > g * atrp
            for st in (None, 1.0):
                cfgs.append({"g": g, "stop": st, "mask": mask, "side": (mode * gsign).astype(int)})
        H(hid, cfgs, primary=2)   # g=0.5, no stop
    # H4-D05 prior-day large RTH move
    prth = df["prev_rth"].to_numpy(); patr = np.r_[np.nan, atrp[:-1]]
    cfgs = []
    for k in (1.0, 1.5, 2.0):
        mask = np.abs(prth) > k * patr
        for mode, sgn in (("reversal", -1), ("continuation", 1)):
            for st in (None, 1.0):
                cfgs.append({"k": k, "mode": mode, "stop": st, "mask": mask, "side": (sgn * np.sign(np.nan_to_num(prth))).astype(int)})
    H("H4-D05", cfgs)
    # H4-D06 TSMOM vs unconditional long (special test)
    if not only or "H4-D06" in only:
        rows = []; pv = []
        dev = L.split_mask(df, "dev"); val = L.split_mask(df, "val")
        c = df["c"]
        for Lb in (50, 100, 200):
            above = (c.shift(1) > c.shift(1).rolling(Lb).mean()).to_numpy()
            for mode in ("long_only", "both"):
                side = np.where(above, 1, 0 if mode == "long_only" else -1)
                for st in (None, 1.0):
                    params = {"L": Lb, "mode": mode, "stop": st}
                    def fn(_p, side=side, st=st):
                        s_p = L.day_pnl(df, side, st, EXEC1); b_p = L.day_pnl(df, np.ones(n), st, EXEC1)
                        d = (s_p - b_p)[dev]
                        bs = robust.block_bootstrap_mean(d, reps=10_000)
                        return {"n_days": int(dev.sum()), "strat_net": float(s_p[dev].sum()), "long_net": float(b_p[dev].sum()),
                                "diff_mean": bs["mean"], "p": bs["p_le_0"],
                                "strat_net_2t": float(L.day_pnl(df, side, st, L.Exec(2))[dev].sum())}
                    r = reg.run(fn, hypothesis_id="H4-D06", stage="screening", split="dev", data_class="D", data_fp=fp, params=params)
                    rows.append({"params": params, **r, "_side": side}); pv.append(r["p"])
        hp = robust.holm(pv)
        best = int(np.argmin(hp)); passed = bool(hp[best] < 0.025)
        for r, h_ in zip(rows, hp):
            r["p_holm"] = float(h_)
        res = {"configs": [{k: v for k, v in r.items() if k != "_side"} for r in rows], "dev_passed": passed}
        if passed:
            side = rows[best]["_side"]; st = rows[best]["params"]["stop"]
            def fv(_p):
                s2 = L.day_pnl(df, side, st, L.Exec(2)); b2 = L.day_pnl(df, np.ones(n), st, L.Exec(2))
                bs = robust.block_bootstrap_mean((s2 - b2)[val], reps=10_000)
                s1 = L.day_pnl(df, side, st, EXEC1)
                bs_abs = robust.block_bootstrap_mean(s2[val], reps=10_000)
                return {"diff_mean_2t": bs["mean"], "p_diff": bs["p_le_0"], "strat_net_2t": float(s2[val].sum()),
                        "strat_mean_2t": bs_abs["mean"], "p_abs": bs_abs["p_le_0"], "strat_net_1t": float(s1[val].sum())}
            v = reg.run(fv, hypothesis_id="H4-D06", stage="validation", split="val", data_class="D", data_fp=fp, params=rows[best]["params"])
            res.update({"val_config": rows[best]["params"], "val": v,
                        "val_passed": bool(v["strat_mean_2t"] > 0 and v["p_diff"] < 0.05)})
        results["hypotheses"]["H4-D06"] = res
        print("H4-D06:", res["dev_passed"], res.get("val_passed"))
    # H4-D07 VIX spike reversal
    vix = df["vix"]; vchg = (vix.shift(1) / vix.shift(2) - 1).to_numpy()
    cfgs = [{"X": X, "stop": st, "mask": np.nan_to_num(vchg) >= X, "side": ones} for X in (0.10, 0.15, 0.20) for st in (None, 1.0)]
    H("H4-D07", cfgs)
    # H4-D08 always short RTH (special: no control)
    if not only or "H4-D08" in only:
        res = {"configs": []}
        dev = L.split_mask(df, "dev"); val = L.split_mask(df, "val")
        pv = []
        for st in (None, 1.0):
            def fn(_p, st=st):
                p = L.day_pnl(df, -np.ones(n), st, EXEC1)[dev]
                bs = robust.block_bootstrap_mean(p, reps=10_000)
                return {"n": int(dev.sum()), "net_1t": float(p.sum()), "mean_1t": bs["mean"], "p": bs["p_le_0"],
                        "net_2t": float(L.day_pnl(df, -np.ones(n), st, L.Exec(2))[dev].sum())}
            r = reg.run(fn, hypothesis_id="H4-D08", stage="screening", split="dev", data_class="D", data_fp=fp, params={"stop": st})
            res["configs"].append({"params": {"stop": st}, **r}); pv.append(r["p"])
        best = int(np.argmin(pv)); res["dev_passed"] = bool(pv[best] < 0.025 and res["configs"][best]["mean_1t"] > 0)
        results["hypotheses"]["H4-D08"] = res
        print("H4-D08:", res["dev_passed"], [c["mean_1t"] for c in res["configs"]])
    # H4-D09 weekday
    if not only or "H4-D09" in only:
        dev = L.split_mask(df, "dev"); val = L.split_mask(df, "val")
        wd = df["weekday"].to_numpy(); rows = []; pv = []
        pl = L.day_pnl(df, np.ones(n), None, EXEC1)
        for w in range(5):
            sel = dev & (wd == w)
            x = pl[sel]
            sgn = 1 if x.mean() > 0 else -1
            def fn(_p, w=w, sgn=sgn):
                y = (pl if sgn > 0 else L.day_pnl(df, -np.ones(n), None, EXEC1))[dev & (wd == w)]
                bs = robust.block_bootstrap_mean(y, block=1, reps=10_000)
                return {"n": int(len(y)), "side": sgn, "mean_1t": bs["mean"], "p_one": bs["p_le_0"]}
            r = reg.run(fn, hypothesis_id="H4-D09", stage="screening", split="dev", data_class="D", data_fp=fp, params={"weekday": w})
            r["p_two"] = min(1.0, 2 * r["p_one"])
            rows.append({"params": {"weekday": w}, **r}); pv.append(r["p_two"])
        hp = robust.holm(pv)
        for r, h_ in zip(rows, hp):
            r["p_holm"] = float(h_)
        results["hypotheses"]["H4-D09"] = {"configs": rows, "dev_passed": bool(min(hp) < 0.05)}
        print("H4-D09:", min(hp))
    # H4-D10 opex
    cfgs = [{"day": "fri", "dir": "long", "mask": opex_fri, "side": ones},
            {"day": "fri", "dir": "short", "mask": opex_fri, "side": -ones},
            {"day": "mon_after", "dir": "long", "mask": opex_mon, "side": ones},
            {"day": "mon_after", "dir": "short", "mask": opex_mon, "side": -ones}]
    H("H4-D10", cfgs)
    # H4-D11 NR breakout (special pnl, control = breakout on non-NR days with same rule)
    if not only or "H4-D11" in only:
        dev = L.split_mask(df, "dev"); val = L.split_mask(df, "val"); rows = []; pv = []
        for nn in (4, 7):
            for sm in ("range", "half"):
                params = {"n": nn, "stop_mode": sm}
                def fn(_p, nn=nn, sm=sm):
                    pnl, tr = L.nr_breakout_pnl(df, nn, sm, EXEC1)
                    pnl2, _ = L.nr_breakout_pnl(df, nn, sm, L.Exec(2))
                    x = pnl[tr & dev]
                    bs = robust.block_bootstrap_mean(x, block=1, reps=10_000)
                    return {"n": int(len(x)), "mean_1t": bs["mean"], "p": bs["p_le_0"], "net_1t": float(x.sum()),
                            "net_2t": float(pnl2[tr & dev].sum())}
                r = reg.run(fn, hypothesis_id="H4-D11", stage="screening", split="dev", data_class="D", data_fp=fp, params=params)
                rows.append({"params": params, **r}); pv.append(r["p"])
        hp = robust.holm(pv)
        for r, h_ in zip(rows, hp):
            r["p_holm"] = float(h_)
        best = int(np.argmin(hp))
        results["hypotheses"]["H4-D11"] = {"configs": rows, "dev_passed": bool(hp[best] < 0.025 and rows[best]["mean_1t"] > 2 * COST_RT),
                                           "note": "Kontrolle = Bootstrap gegen 0 (Ausbruch ohne NR-Bedingung siehe configs nicht registriert)"}
        print("H4-D11:", results["hypotheses"]["H4-D11"]["dev_passed"], min(hp))

    path = OUT / ("results.json" if not only else f"results_{'_'.join(sorted(only))}.json")
    with open(path, "w", encoding="utf-8") as f:
        json.dump(results, f, indent=1, default=str)
    print("written", path, "registry rows:", reg.count())


if __name__ == "__main__":
    main()
