"""ALPHA IV Charge 3, group N - new mechanisms. Preregistered in commit cdedfd03 before this first run.

Intraday N01-N05: Kaggle NQ 1m (class C), protocol, execution, costs, data rules, dev/val split, matched controls and
criteria identical to Charge 2 (experiments/charge2_run.py: build/evaluate are reused unchanged).
Daily N06-N07: Yahoo NQ=F daily close->close (class D, unadjusted continuous contract), splits dev <= 2016,
val 2017-2021, sealed 2022-01-01..2026-12-13 (opened once, only after a passed validation). Controls as Charge 1
(random non-event days, long, weekday x vol tercile, 1000 reps, seed 4242). Sensitivity (report only): QQQ adj. close.
Output: F:/FOB-Alpha/alpha4/runs/charge3/n.json + registry rows.
"""
import json
import sys
import warnings
from pathlib import Path

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "data"))
from experiments import charge2_run as c2  # noqa: E402
from experiments.daily_lab import load_yf_daily  # noqa: E402
from engine.registry import Registry, fingerprint_frame  # noqa: E402
from stats import robust  # noqa: E402

OUT = Path("F:/FOB-Alpha/alpha4/runs/charge3")
RTH0 = c2.RTH0
SPLITS = {"dev": (None, "2016-12-31"), "val": ("2017-01-01", "2021-12-31"), "sealed": ("2022-01-01", "2026-12-13")}


# ------------------------------------------------------------------ intraday event builders (ET minutes, entry/exit = minute open)
def o(days, x, m):
    return c2.px(days[x], "et", m)


def lr(days, x, a, b):
    pa, pb = o(days, x, a), o(days, x, b)
    return np.nan if pa is None or pb is None else float(np.log(pb / pa))


def n01(days, dl, x_exit):
    return [(x, +1, "et", 2 * 60, x_exit) for x in dl]


def n02(days, dl, win):
    a = 13 * 60 if win == "3h" else 15 * 60
    b = 15 * 60 + 59
    r = {x: lr(days, x, a, b) for x in dl}
    ev = []
    for i in range(1, len(dl)):
        v = r[dl[i - 1]]
        if not np.isnan(v) and v != 0:
            ev.append((dl[i], -int(np.sign(v)), "et", a, b))
    return ev


def first_hour(days, x):
    p = [o(days, x, m) for m in range(RTH0, RTH0 + 61)]
    if any(v is None for v in p):
        return None
    p = np.array(p, float); d = np.diff(np.log(p))
    return {"ret": float(np.log(p[-1] / p[0])), "rv": float(np.sqrt((d ** 2).sum())), "er": float(abs(p[-1] - p[0]) / np.abs(np.diff(p)).sum()) if np.abs(np.diff(p)).sum() > 0 else 0.0}


def n03(days, dl, fh, theta, x_exit):
    rv = pd.Series([fh[x]["rv"] if fh[x] else np.nan for x in dl], index=dl)
    base = rv.rolling(20, min_periods=15).mean().shift(1)
    ev = []
    for x in dl:
        if fh[x] is None or np.isnan(base[x]) or base[x] == 0 or fh[x]["ret"] == 0:
            continue
        if fh[x]["rv"] / base[x] > theta:
            ev.append((x, int(np.sign(fh[x]["ret"])), "et", RTH0 + 61, x_exit))
    return ev


def n04(days, dl, fh, e, x_exit):
    return [(x, int(np.sign(fh[x]["ret"])), "et", RTH0 + 61, x_exit) for x in dl
            if fh[x] is not None and fh[x]["ret"] != 0 and fh[x]["er"] >= e]


def n05(days, dl, L):
    halves = list(range(RTH0, 16 * 60, 30))
    r = {m: [lr(days, x, m, m + 30) for x in dl] for m in halves}
    ev = []
    for i in range(L, len(dl)):
        for m in halves:
            h = np.array(r[m][i - L:i]); h = h[~np.isnan(h)]
            if len(h) < L * 0.8 or h.std(ddof=1) == 0:
                continue
            t = h.mean() / (h.std(ddof=1) / np.sqrt(len(h)))
            if abs(t) >= 2:
                ev.append((dl[i], int(np.sign(t)), "et", m, m + 30))
    return ev


# ------------------------------------------------------------------ daily lab
def daily_frame(price: pd.Series) -> pd.DataFrame:
    df = pd.DataFrame({"c": price}).dropna()
    df = df[df.c > 0]
    df["c_prev"] = df.c.shift(1)
    df["ret"] = np.log(df.c / df.c_prev)
    df["weekday"] = df.index.weekday
    vol = df.ret.rolling(20, min_periods=15).std().shift(1)
    rank = vol.rolling(252, min_periods=60).rank(pct=True)
    df["vol_terc"] = np.where(rank.isna(), -1, np.where(rank < 1 / 3, 0, np.where(rank < 2 / 3, 1, 2)))
    return df


def daily_pnl(df: pd.DataFrame, slip: float) -> np.ndarray:
    """Long 1 MNQ close(t-1) -> close(t), points of the traded series."""
    return ((df.c - df.c_prev) - 2 * slip * c2.TICK).to_numpy() * c2.PV - 2 * c2.FEE


def split_mask(idx, s):
    a, b = SPLITS[s]
    m = np.ones(len(idx), bool)
    if a: m &= idx >= pd.Timestamp(a)
    if b: m &= idx <= pd.Timestamp(b)
    return m


def daily_eval(df, ev, s):
    m = split_mask(df.index, s) & ev & df.c_prev.notna().to_numpy()
    out = {"n": int(m.sum())}
    if not m.any():
        return out
    for sl in (1, 2, 3):
        out[f"mean_{sl}t"] = float(daily_pnl(df, sl)[m].mean())
    p1 = daily_pnl(df, 1); p2 = daily_pnl(df, 2)
    out["net_2t"] = float(p2[m].sum())
    out["boot"] = robust.block_bootstrap_mean(p2[m], block=5, reps=10_000)
    out["no_best5_days_2t"] = float(np.sort(p2[m])[:-5].sum()) if m.sum() > 5 else None
    strata = df.weekday.to_numpy() * 10 + df.vol_terc.to_numpy()
    pool_m = split_mask(df.index, s) & ~ev & df.c_prev.notna().to_numpy()
    evi = np.flatnonzero(m)
    pools = {k: np.flatnonzero(pool_m & (strata == k)) for k in np.unique(strata[evi])}
    rng = np.random.default_rng(c2.SEED)
    means = np.empty(c2.REPS)
    for r in range(c2.REPS):
        dr = [p1[pools[strata[p]][rng.integers(0, len(pools[strata[p]]))]] for p in evi if len(pools[strata[p]])]
        means[r] = np.mean(dr)
    out["ctrl_mean_1t"] = float(means.mean()); out["ctrl_q975"] = float(np.quantile(means, 0.975))
    out["p_ctrl"] = float((np.sum(means >= out["mean_1t"]) + 1) / (len(means) + 1))
    out["n_pool_empty"] = int(sum(1 for p in evi if not len(pools[strata[p]])))
    return out


def hmm_calm(df):
    """Filtered P(calm) per day; 2-state Gaussian Markov switching model (mean + variance switch), re-estimated each
    January on all returns up to the previous year end (expanding), filtered with those parameters (causal)."""
    from statsmodels.tsa.regime_switching.markov_regression import MarkovRegression
    r = (df.ret * 100).dropna()
    calm = pd.Series(np.nan, index=df.index)
    years = sorted(set(r.index.year))
    fits = []
    for y in years:
        hist = r[r.index.year < y]
        if len(hist) < 750:
            continue
        with warnings.catch_warnings():
            warnings.simplefilter("ignore")
            mod = MarkovRegression(hist.to_numpy(), k_regimes=2, trend="c", switching_variance=True)
            res = mod.fit(disp=False, search_reps=5)
            params = res.params
            names = mod.param_names
            s2 = [params[names.index("sigma2[0]")], params[names.index("sigma2[1]")]]
            k = int(np.argmin(s2))
            upto = r[r.index.year <= y]
            f = MarkovRegression(upto.to_numpy(), k_regimes=2, trend="c", switching_variance=True).filter(params)
            pc = pd.Series(np.asarray(f.filtered_marginal_probabilities)[:, k], index=upto.index)
        calm.loc[pc.index[pc.index.year == y]] = pc[pc.index.year == y]
        fits.append({"year": y, "sigma2_calm": float(min(s2)), "sigma2_vol": float(max(s2)), "n_hist": len(hist)})
    return calm, fits


def run_daily(reg, res, df, name, fp, sens_df=None):
    """Evaluate the preregistered daily signals on df (signal from day t-1 info, trade close(t-1)->close(t))."""
    out = {}
    # N06
    calm, fits = hmm_calm(df)
    ev06 = (calm.shift(1) > 0.5).fillna(False).to_numpy()
    # N07: other series aligned to df dates (same calendar date, yesterday's own return)
    zn = load_yf_daily("ZN_F")["Close"]; dx = load_yf_daily("DX_Y_NYB")["Close"]
    smh = load_yf_daily("SMH")["Adj Close"]; qqq = load_yf_daily("QQQ")["Adj Close"]
    def yret(s):
        a = np.log(s / s.shift(1))
        return a.reindex(df.index).shift(1)   # value at t = return of the previous df trading day (NaN if missing)
    rel = yret(smh) - yret(qqq)
    ev07 = {"a_zn_up": (yret(zn) > 0).to_numpy(), "b_dxy_down": (yret(dx) < 0).to_numpy(), "c_smh_rel_up": (rel > 0).to_numpy()}
    hyps = {"H4-N06": {"hmm_calm": ev06}, "H4-N07": ev07}
    for hid, cfgs in hyps.items():
        rows = []
        for k, ev in cfgs.items():
            if name == "main":
                r = reg.run(lambda p, ev=ev: daily_eval(df, ev, "dev"), hypothesis_id=hid, stage="screening", split="dev",
                            data_class="D", data_fp=fp, params={"cfg": k, "series": "NQ_F close"})
            else:
                r = daily_eval(df, ev, "dev")
            rows.append({"cfg": k, **r})
        holm = robust.holm([r.get("p_ctrl", 1.0) for r in rows])
        for r, h in zip(rows, holm):
            r["p_ctrl_holm"] = float(h)
            r["passes_cfg"] = bool(r.get("n", 0) >= 100 and h < 0.025 and r.get("mean_1t", -1) > 2 * c2.COST_RT1)
        o_ = {"configs": rows, "dev_passed": any(r["passes_cfg"] for r in rows)}
        if hid == "H4-N06":
            o_["hmm_fits"] = fits
        if o_["dev_passed"] and name == "main":
            bi = min([i for i, r in enumerate(rows) if r["passes_cfg"]], key=lambda i: (rows[i]["p_ctrl_holm"], -rows[i]["n"]))
            ev = list(cfgs.values())[bi]
            v = reg.run(lambda p, ev=ev: daily_eval(df, ev, "val"), hypothesis_id=hid, stage="validation", split="val",
                        data_class="D", data_fp=fp, params={"cfg": rows[bi]["cfg"]})
            vp = bool(v.get("n", 0) >= 40 and v.get("mean_2t", -1) > 0 and v["boot"]["p_le_0"] < 0.05 and v.get("p_ctrl", 1) < 0.10
                      and (v.get("no_best5_days_2t") or -1) > 0)
            o_.update(val_config=rows[bi]["cfg"], val=v, val_passed=vp)
            if vp:
                sv = reg.run(lambda p, ev=ev: daily_eval(df, ev, "sealed"), hypothesis_id=hid, stage="sealed", split="sealed",
                             data_class="D", data_fp=fp, params={"cfg": rows[bi]["cfg"]})
                o_.update(sealed=sv, sealed_passed=bool(sv.get("n", 0) >= 40 and sv.get("mean_2t", -1) > 0 and sv["boot"]["p_le_0"] < 0.05))
        out[hid] = o_
        best = min(rows, key=lambda r: r["p_ctrl_holm"])
        print(f"[{name}] {hid}: dev_passed={o_['dev_passed']} best={best['cfg']} n={best.get('n')} mean1t={best.get('mean_1t'):.2f} "
              f"ctrl={best.get('ctrl_mean_1t'):.2f} p={best.get('p_ctrl'):.3f} holm={best['p_ctrl_holm']:.3f}"
              + (f" | VAL passed={o_.get('val_passed')}" if "val" in o_ else ""))
    res[name] = out


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    reg = Registry()
    res = {"intraday": {}, "daily": {}}
    # ---------------- intraday
    days, dl, split, fp, bad = c2.build()
    print(f"intraday days {len(dl)} excluded {bad} dev {sum(1 for x in dl if split[x]=='dev')} val {sum(1 for x in dl if split[x]=='val')}")
    res["intraday"].update(data_fp=fp, days=len(dl), excluded=bad, dev_last=str(max(x for x in dl if split[x] == "dev")))
    fh = {x: first_hour(days, x) for x in dl}
    X12, X1559 = 12 * 60, 15 * 60 + 59
    defs = {
        "H4-N01": [({"exit": "03:30"}, lambda: n01(days, dl, 3 * 60 + 30)), ({"exit": "04:00"}, lambda: n01(days, dl, 4 * 60))],
        "H4-N02": [({"win": w}, lambda w=w: n02(days, dl, w)) for w in ("3h", "1h")],
        "H4-N03": [({"theta": th, "exit": xe}, lambda th=th, xe=xe: n03(days, dl, fh, th, X12 if xe == "12:00" else X1559))
                   for th in (1.25, 1.5) for xe in ("12:00", "15:59")],
        "H4-N04": [({"e": e, "exit": xe}, lambda e=e, xe=xe: n04(days, dl, fh, e, X12 if xe == "12:00" else X1559))
                   for e in (0.25, 0.35) for xe in ("12:00", "15:59")],
        "H4-N05": [({"L": L}, lambda L=L: n05(days, dl, L)) for L in (10, 20)],
    }
    for hid, cfgs in defs.items():
        rows = []
        for params, mk in cfgs:
            evs = mk()
            r = reg.run(lambda p, evs=evs: c2.evaluate(evs, days, dl, split, "dev"), hypothesis_id=hid, stage="screening",
                        split="dev", data_class="C", data_fp=fp, params=params)
            rows.append({"params": params, **r, "_ev": evs})
        holm = robust.holm([r.get("p_ctrl", 1.0) if r.get("n", 0) else 1.0 for r in rows])
        for r, hp in zip(rows, holm):
            r["p_ctrl_holm"] = float(hp)
            r["passes_cfg"] = bool(r.get("n", 0) >= 100 and hp < 0.025 and r.get("mean_1t", -1) > 2 * c2.COST_RT1)
        out = {"configs": [{k: v for k, v in r.items() if k != "_ev"} for r in rows], "dev_passed": any(r["passes_cfg"] for r in rows)}
        if out["dev_passed"]:
            bi = min([i for i, r in enumerate(rows) if r["passes_cfg"]], key=lambda i: (rows[i]["p_ctrl_holm"], -rows[i]["n"], -rows[i]["mean_1t"]))
            evs = rows[bi]["_ev"]
            v = reg.run(lambda p, evs=evs: c2.evaluate(evs, days, dl, split, "val"), hypothesis_id=hid, stage="validation",
                        split="val", data_class="C", data_fp=fp, params=rows[bi]["params"])
            vp = bool(v.get("n", 0) >= 40 and v.get("mean_2t", -1) > 0 and v["boot"]["p_le_0"] < 0.05 and v.get("p_ctrl", 1) < 0.10
                      and (v.get("no_best5_days_2t") or -1) > 0)
            out.update(val_config=rows[bi]["params"], val=v, val_passed=vp)
        res["intraday"][hid] = out
        best = min(rows, key=lambda r: r["p_ctrl_holm"])
        print(f"{hid}: dev_passed={out['dev_passed']} best holm={best['p_ctrl_holm']:.3f} n={best.get('n')} mean1t={best.get('mean_1t')} "
              f"ctrl={best.get('ctrl_mean_1t')} params={best['params']}" + (f" | VAL passed={out.get('val_passed')}" if "val" in out else ""))
        json.dump(res, open(OUT / "n.json", "w", encoding="utf-8"), indent=1, default=str)
    # ---------------- daily
    nq = load_yf_daily("NQ_F")
    df = daily_frame(nq["Close"])
    fpd = fingerprint_frame(nq[["Open", "High", "Low", "Close"]])
    res["daily"]["data_fp"] = fpd
    run_daily(reg, res["daily"], df, "main", fpd)
    q = load_yf_daily("QQQ"); ndx = load_yf_daily("IDX_NDX")["Close"]
    sens = daily_frame(q["Adj Close"])                     # QQQ total-return series; trade PnL in NDX points (report only)
    nd = ndx.reindex(sens.index).shift(1)
    sens["c"] = nd * np.exp(sens.ret); sens["c_prev"] = nd   # points = NDX(t-1) * (QQQ return t), known factor at entry
    run_daily(reg, res["daily"], sens, "sens_qqq", fpd)
    json.dump(res, open(OUT / "n.json", "w", encoding="utf-8"), indent=1, default=str)
    print("written", OUT / "n.json")


if __name__ == "__main__":
    main()
