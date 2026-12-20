"""ALPHA IV Charge 2 - intraday mechanisms from the literature DB on Kaggle NQ 1m (class C, 2022-12-26..2025-12-11).

Preregistered in docs/alpha4/ALPHA4_HYPOTHESIS_REGISTER.md (commit 96c2899b) before this first run.
Execution: entry at the open of the minute after the signal, exit at the open of the exit minute, time exit only.
Costs per MNQ: 0.50 USD/side + slippage ticks/side (tick 0.25 pt, 2 USD/pt). One position per config at a time.
Output: F:/FOB-Alpha/alpha4/runs/charge2/results.json + registry rows.
"""
import json, sys
from pathlib import Path
import numpy as np
import pandas as pd
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "data"))
import loaders  # noqa: E402
from engine.registry import Registry, fingerprint_frame  # noqa: E402
from stats import robust  # noqa: E402

ROOT = Path("F:/FOB-Alpha/alpha4")
OUT = ROOT / "runs" / "charge2"
PV, TICK, FEE = 2.0, 0.25, 0.50
SEED, REPS = 4242, 1000
RTH0, RTH1 = 9 * 60 + 30, 16 * 60          # ET minutes


def cost(slip_ticks: float) -> float:
    return 2 * FEE + 2 * slip_ticks * TICK * PV


COST_RT1 = cost(1)


# ------------------------------------------------------------------ data
def build():
    d = loaders.load_intraday("NQ", "1m", source="kaggle")
    et = pd.DatetimeIndex(pd.to_datetime(d["ts_et"], utc=True)).tz_convert("America/New_York")
    utc = pd.DatetimeIndex(d.index).tz_convert("UTC")
    f = pd.DataFrame({"o": d["open"].to_numpy(float), "h": d["high"].to_numpy(float), "l": d["low"].to_numpy(float),
                      "c": d["close"].to_numpy(float), "date": et.date, "m_et": et.hour * 60 + et.minute,
                      "m_utc": utc.hour * 60 + utc.minute, "utc_date": utc.date})
    fp = fingerprint_frame(d[["open", "high", "low", "close"]])
    days = {}
    bad = {"gap_or_roll": 0, "coverage": 0}
    lon_all = f[(f.m_utc >= 8 * 60) & (f.m_utc <= 11 * 60)]
    lon_by = {k: dict(zip(v.m_utc.to_numpy(), v.o.to_numpy())) for k, v in lon_all.groupby("utc_date")}
    for day, g in f.groupby("date", sort=True):
        r = g[(g.m_et >= RTH0) & (g.m_et < RTH1)]
        if len(r) < 0.95 * (RTH1 - RTH0):
            bad["coverage"] += 1
            continue
        ret = np.abs(np.diff(np.log(r["c"].to_numpy())))
        if len(ret) and ret.max() > 0.02:
            bad["gap_or_roll"] += 1
            continue
        # whole ET calendar day (pre-RTH needed for H4-C01 with ET exit); RTH filter applies only to the day checks above
        et_open = dict(zip(g.m_et.to_numpy(), g.o.to_numpy()))
        et_low = dict(zip(g.m_et.to_numpy(), g.l.to_numpy())); et_high = dict(zip(g.m_et.to_numpy(), g.h.to_numpy()))
        days[day] = {"et_o": et_open, "et_l": et_low, "et_h": et_high, "utc_o": lon_by.get(day, {}),
                     "close": float(r["c"].iloc[-1]), "wd": pd.Timestamp(day).weekday()}
    dl = sorted(days)
    # vol tercile: trailing 20-day realised vol of RTH close-to-close, tercile cut by expanding quantiles (causal)
    closes = np.array([days[x]["close"] for x in dl])
    lr = np.r_[np.nan, np.diff(np.log(closes))]
    rv = pd.Series(lr).rolling(20, min_periods=10).std().shift(1)
    q1 = rv.expanding(min_periods=40).quantile(1 / 3).shift(1); q2 = rv.expanding(min_periods=40).quantile(2 / 3).shift(1)
    for i, x in enumerate(dl):
        v, a, b = rv.iloc[i], q1.iloc[i], q2.iloc[i]
        days[x]["terc"] = int(1 if np.isnan(v) or np.isnan(a) else (0 if v <= a else (1 if v <= b else 2)))
    cut = int(round(0.6 * len(dl)))
    split = {x: ("dev" if i < cut else "val") for i, x in enumerate(dl)}
    return days, dl, split, fp, bad


def px(day, clock, minute):
    return day["utc_o" if clock == "utc" else "et_o"].get(minute)


# ------------------------------------------------------------------ trade engine
def trade(day, side, clock, m_in, m_out, want_mae=True):
    """side +1/-1; returns (gross points, mae points) or None if prices missing."""
    a, b = px(day, clock, m_in), px(day, clock, m_out)
    if a is None or b is None:
        return None
    mae = 0.0
    if clock == "et" and want_mae:
        lows = [day["et_l"].get(m) for m in range(m_in, m_out)]; highs = [day["et_h"].get(m) for m in range(m_in, m_out)]
        lows = [v for v in lows if v is not None]; highs = [v for v in highs if v is not None]
        if lows and highs:
            mae = (a - min(lows)) if side > 0 else (max(highs) - a)
    return side * (b - a), mae


def net(points, slip):
    return points * PV - cost(slip)


def evaluate(events, days, dl, split, which, slips=(0, 1, 2, 3, 4, 5)):
    """events: list of (day, side, clock, m_in, m_out). Returns stats incl. matched-control p-value."""
    ev = [e for e in events if split[e[0]] == which]
    rows = []
    for (d, s, clk, mi, mo) in ev:
        t = trade(days[d], s, clk, mi, mo)
        if t is not None:
            rows.append((d, s, clk, mi, mo, t[0], t[1]))
    out = {"n": len(rows)}
    if not rows:
        return out
    pts = np.array([r[5] for r in rows])
    for sl in slips:
        out[f"mean_{sl}t"] = float(net(pts, sl).mean())
        out[f"net_{sl}t"] = float(net(pts, sl).sum())
    out["mean_1t_gross_pts"] = float(pts.mean())
    out["median_gross_pts"] = float(np.median(pts))
    out["mae_p95_pts"] = float(np.percentile([r[6] for r in rows], 95))
    # daily series (2 ticks) for bootstrap / robustness
    daily = pd.Series(net(pts, 2), index=[r[0] for r in rows]).groupby(level=0).sum()
    allx = [x for x in dl if split[x] == which]
    dser = daily.reindex(allx, fill_value=0.0).to_numpy()
    out["boot"] = robust.block_bootstrap_mean(daily.to_numpy(), block=5, reps=10_000)
    out["no_best5_days_2t"] = float(np.sort(daily.to_numpy())[:-5].sum()) if len(daily) > 5 else None
    out["no_best5_trades_2t"] = robust.without_best(net(pts, 2), 5)
    half = len(pts) // 2
    out["halves_same_sign"] = bool(len(pts) > 10 and np.sign(pts[:half].mean()) == np.sign(pts[half:].mean()))
    g = net(pts, 2); out["pf_2t"] = float(g[g > 0].sum() / -g[g < 0].sum()) if (g < 0).any() else None
    eq = np.cumsum(dser); out["maxdd_2t_1mnq"] = float((np.maximum.accumulate(np.r_[0, eq])[1:] - eq).max())
    # matched controls: same clock times + side, random other day with same weekday x vol tercile in the same split
    pool = {}
    for x in allx:
        pool.setdefault((days[x]["wd"], days[x]["terc"]), []).append(x)
    rng = np.random.default_rng(SEED)
    ctrl_means = np.empty(REPS)
    for k in range(REPS):
        acc = []
        for (d, s, clk, mi, mo, _, _) in rows:
            cand = pool[(days[d]["wd"], days[d]["terc"])]
            for _try in range(5):
                c = cand[rng.integers(len(cand))]
                if c == d and len(cand) > 1:
                    continue
                t = trade(days[c], s, clk, mi, mo, want_mae=False)
                if t is not None:
                    acc.append(t[0]); break
        ctrl_means[k] = net(np.array(acc), 1).mean() if acc else np.nan
    cm = ctrl_means[~np.isnan(ctrl_means)]
    out["ctrl_mean_1t"] = float(cm.mean())
    out["p_ctrl"] = float((np.sum(cm >= out["mean_1t"]) + 1) / (len(cm) + 1))
    return out


# ------------------------------------------------------------------ hypotheses
def sigma_series(dl, values):
    s = pd.Series(values, index=dl, dtype=float)
    return s.rolling(20, min_periods=15).std().shift(1)


def c01_events(days, dl, theta, exit_clock):
    r = {}
    for x in dl:
        a, b = px(days[x], "utc", 8 * 60), px(days[x], "utc", 8 * 60 + 30)
        r[x] = np.nan if a is None or b is None else np.log(b / a)
    sig = sigma_series(dl, [r[x] for x in dl])
    ev = []
    for x in dl:
        v, sg = r[x], sig[x]
        if np.isnan(v) or np.isnan(sg) or v == 0 or abs(v) <= theta * sg:
            continue
        side = int(np.sign(v))
        if exit_clock == "utc":
            ev.append((x, side, "utc", 8 * 60 + 31, 11 * 60))      # entry = minute after the signal
        else:
            # 08:30 UTC expressed in ET minutes of the same day (DST-aware via the stored UTC/ET offset of that date)
            off = int(round((pd.Timestamp(x).tz_localize("America/New_York").utcoffset().total_seconds()) / 60))
            m_in = 8 * 60 + 31 + off
            ev.append((x, side, "etx", m_in, 11 * 60))
    return ev


def c02_events(days, dl, w, theta, x_min, side_short=True):
    r = {x: (lambda a, b: np.nan if a is None or b is None else np.log(b / a))(px(days[x], "et", RTH0), px(days[x], "et", RTH0 + w)) for x in dl}
    sig = sigma_series(dl, [r[x] for x in dl])
    ev = []
    for x in dl:
        v, sg = r[x], sig[x]
        if np.isnan(v) or np.isnan(sg):
            continue
        if side_short and v > theta * sg:
            ev.append((x, -1, "et", RTH0 + w + 1, x_min))
        if not side_short and v < -theta * sg:
            ev.append((x, +1, "et", RTH0 + w + 1, x_min))
    return ev


def c03_events(days, dl, k, h, down=True):
    grid = list(range(RTH0 + 15, 15 * 60 + 31, 5))        # 5-min bar ends 09:45..15:30
    rets = {m: {} for m in grid}
    for x in dl:
        for m in grid:
            a, b = px(days[x], "et", m - 5), px(days[x], "et", m)
            rets[m][x] = np.nan if a is None or b is None else np.log(b / a)
    sig = {m: sigma_series(dl, [rets[m][x] for x in dl]) for m in grid}
    ev = []
    for x in dl:
        busy_until = -1
        for m in grid:
            if m < busy_until:
                continue
            v, sg = rets[m][x], sig[m][x]
            if np.isnan(v) or np.isnan(sg) or sg == 0:
                continue
            z = v / sg
            if (down and z < -k) or (not down and z > k):
                exit_m = min(m + 1 + h, RTH1 - 1)
                ev.append((x, +1 if down else -1, "et", m + 1, exit_m))
                busy_until = exit_m
    return ev


def norm_clock(events):
    # 'etx' = ET clock with a computed entry minute -> same engine as 'et' but entry may precede RTH; use et dict
    return [(d, s, "et" if c == "etx" else c, mi, mo) for (d, s, c, mi, mo) in events]


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    days, dl, split, fp, bad = build()
    print(f"days usable {len(dl)}, excluded {bad}, dev {sum(1 for x in dl if split[x]=='dev')}, val {sum(1 for x in dl if split[x]=='val')}")
    reg = Registry()
    res = {"data_fp": fp, "days": len(dl), "excluded": bad, "first": str(dl[0]), "last": str(dl[-1]),
           "dev_last": str(max(x for x in dl if split[x] == "dev")), "cost_rt_1t": COST_RT1, "hypotheses": {}}

    defs = {
        "H4-C01": [({"theta": th, "exit": ex}, lambda th=th, ex=ex: c01_events(days, dl, th, ex)) for th in (0.0, 0.5) for ex in ("utc", "et")],
        "H4-C02": [({"w": w, "theta": th, "exit": xm}, lambda w=w, th=th, xm=xm: c02_events(days, dl, w, th, xm))
                   for w in (5, 15) for th in (0.0, 1.0) for xm in (10 * 60 + 30, 11 * 60)],
        "H4-C03": [({"k": k, "h": h}, lambda k=k, h=h: c03_events(days, dl, k, h)) for k in (2.0, 2.5, 3.0) for h in (15, 30)],
    }
    mirrors = {"H4-C02": lambda p: c02_events(days, dl, p["w"], p["theta"], p["exit"], side_short=False),
               "H4-C03": lambda p: c03_events(days, dl, p["k"], p["h"], down=False)}

    for hid, cfgs in defs.items():
        rows = []
        for params, mk in cfgs:
            evs = mk()
            evs = norm_clock(evs)
            r = reg.run(lambda p, evs=evs: evaluate(evs, days, dl, split, "dev"), hypothesis_id=hid, stage="screening",
                        split="dev", data_class="C", data_fp=fp, params=params)
            rows.append({"params": params, **r, "_ev": evs})
        pv = [r.get("p_ctrl", 1.0) if r.get("n", 0) else 1.0 for r in rows]
        holm = robust.holm(pv)
        for r, hp in zip(rows, holm):
            r["p_ctrl_holm"] = float(hp)
            r["passes_cfg"] = bool(r.get("n", 0) >= 100 and hp < 0.025 and r.get("mean_1t", -1) > 2 * COST_RT1)
        cands = [i for i, r in enumerate(rows) if r["passes_cfg"]]
        out = {"configs": [{k: v for k, v in r.items() if k != "_ev"} for r in rows], "dev_passed": bool(cands)}
        if hid in mirrors:   # report-only control: mirror side of the best-p config (not selectable)
            bi0 = int(np.argmin(holm))
            mev = norm_clock(mirrors[hid](rows[bi0]["params"]))
            out["mirror_report_only"] = {"params": rows[bi0]["params"], **{k: v for k, v in evaluate(mev, days, dl, split, "dev").items() if k != "boot"}}
        if cands:
            bi = min(cands, key=lambda i: (rows[i]["p_ctrl_holm"], -rows[i]["n"], -rows[i]["mean_1t"]))
            evs = rows[bi]["_ev"]
            v = reg.run(lambda p, evs=evs: evaluate(evs, days, dl, split, "val"), hypothesis_id=hid, stage="validation",
                        split="val", data_class="C", data_fp=fp, params=rows[bi]["params"])
            vp = bool(v.get("n", 0) >= 40 and v.get("mean_2t", -1) > 0 and v["boot"]["p_le_0"] < 0.05 and v.get("p_ctrl", 1) < 0.10
                      and (v.get("no_best5_days_2t") or -1) > 0)
            out.update({"val_config": rows[bi]["params"], "val": v, "val_passed": vp})
        res["hypotheses"][hid] = out
        best = min(rows, key=lambda r: r["p_ctrl_holm"])
        print(f"{hid}: dev_passed={out['dev_passed']} best holm={best['p_ctrl_holm']:.3f} n={best.get('n')} "
              f"mean1t={best.get('mean_1t')} params={best['params']}" + (f" | VAL passed={out.get('val_passed')}" if cands else ""))
    with open(OUT / "results.json", "w", encoding="utf-8") as f:
        json.dump(res, f, indent=1, default=str)
    print("written", OUT / "results.json")


if __name__ == "__main__":
    main()
