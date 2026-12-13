"""ALPHA-004: test the pre-registered literature mechanisms (research/alpha/papers/mechanisms.json).

python alpha004_mechanisms.py --export F:\\...\\ALPHA_RESEARCH_EXPORT --out F:\\FOB-Alpha\\runs \
    --mechanisms <repo>\\research\\alpha\\papers\\mechanisms.json

The pre-registration (prereg.json) is written/verified first; criteria come from alpha004_spec.py (frozen).
"""
from __future__ import annotations

import argparse
import collections
import json
import sys
import math
import time
import warnings
from pathlib import Path

import numpy as np
import pandas as pd

import prereg004
from alpha004_spec import BLOCKED, GLOBAL, NOT_RETESTED, TESTS
from common import (DATA_VERSION, DEV_END, ENGINE, SessionArrays, bh, binom_sf_ge, day_weights, holm, load_bars,
                    load_costs, load_footprint, load_sessions, norm_cdf, norm_ppf, norm_sf, rnd, short_hash,
                    simulate_trade, utc_now, write_json, write_prereg_once)
from features import TICK, dense_profile, footprint_by_session

warnings.filterwarnings("ignore")
B = GLOBAL["Bootstrap"]
SEED = GLOBAL["Seed"]
NY_WIN = (9 * 60 + 45, 11 * 60 + 39)
LON_WIN = (8 * 60 + 15, 10 * 60 + 44)


# ============================================================================ inference core
def infer(days, stats: np.ndarray, effect_fn, seed: int, sided="greater", min_n=1):
    """Day-block bootstrap on per-day sufficient statistics. stats: rows x K."""
    days = np.asarray(days)
    out = {"n": int(len(days))}
    if len(days) < min_n:
        return {**out, "effect": None, "se": None, "t": None, "p": None, "days": 0}
    ud, codes = np.unique(days, return_inverse=True)
    S = np.zeros((len(ud), stats.shape[1]))
    np.add.at(S, codes, stats)
    eff = float(effect_fn(S.sum(axis=0)))
    W = day_weights(len(ud), B, np.random.default_rng(seed))
    boots = np.asarray(effect_fn(W @ S), float)
    boots = boots[np.isfinite(boots)]
    se = float(np.std(boots, ddof=1)) if len(boots) > 10 else float("nan")
    t = eff / se if se and se > 0 and np.isfinite(eff) else float("nan")
    if not np.isfinite(t):
        p = float("nan")
    else:
        p = norm_sf(t) if sided == "greater" else 2 * norm_sf(abs(t))
    return {**out, "effect": eff, "se": se, "t": t, "p": p, "days": int(len(ud))}


def infer_split(df: pd.DataFrame, stat_cols, effect_fn, seed, sided="greater"):
    res = {}
    for part, msk in (("all", np.ones(len(df), bool)), ("dev", df["day"].values < DEV_END),
                      ("test", df["day"].values >= DEV_END)):
        sub = df[msk]
        if len(sub) == 0:
            res[part] = {"n": 0, "effect": None, "p": None, "t": None}
            continue
        res[part] = infer(sub["day"].values, sub[stat_cols].values.astype(float), effect_fn, seed + {"all": 0, "dev": 1, "test": 2}[part], sided)
    return res


def mean_fn(k_n=0, k_s=1):
    return lambda a: a[..., k_s] / a[..., k_n]


def diff_fn(a):  # cols: nT, sT, nC, sC
    return a[..., 1] / a[..., 0] - a[..., 3] / a[..., 2]


def hit_fn(a):  # cols: n, hits
    return a[..., 1] / a[..., 0] - 0.5


def ols_stats(X: np.ndarray, y: np.ndarray) -> np.ndarray:
    k = X.shape[1]
    xx = (X[:, :, None] * X[:, None, :]).reshape(len(X), k * k)
    return np.hstack([xx, X * y[:, None]])


def ols_coef_fn(k, j):
    def f(a):
        a = np.atleast_2d(a)
        XtX = a[:, :k * k].reshape(-1, k, k)
        Xty = a[:, k * k:k * k + k]
        try:
            beta = np.linalg.solve(XtX, Xty[..., None])[..., 0]
        except np.linalg.LinAlgError:
            return np.full(len(a), np.nan) if len(a) > 1 else np.nan
        r = beta[:, j]
        return r if len(r) > 1 else r[0]
    return f


# ============================================================================ helpers
def last_valid(x):
    ix = np.flatnonzero(np.isfinite(x))
    return ix[-1] if len(ix) else None


def prev_close_ref(S):
    """Previous close for each bar (forward-filled), first bar uses its open."""
    c = pd.Series(S["c"]).ffill().values
    prev = np.r_[S["o"][0], c[:-1]]
    return np.where(np.isfinite(prev), prev, S["o"][0])


def fwd_ret(S, t, h, direction, rt):
    L = len(S["o"])
    if t + h >= L:
        return None
    ent, ex = S["o"][t + 1], S["c"][t + h]
    if not (np.isfinite(ent) and np.isfinite(ex)):
        return None
    return direction * (ex - ent) - rt


def in_win(S, t):
    w = NY_WIN if S["session"] == "NewYork" else LON_WIN
    return w[0] <= S["lm"][t] <= w[1]


# ============================================================================ M01 / M02 round numbers
def round_events(A: SessionArrays, rt: float, kind: str) -> pd.DataFrame:
    rows = []
    for sid in A.order:
        S = A.by_id[sid]
        o, h, l, c = S["o"], S["h"], S["l"], S["c"]
        lo, hi = np.nanmin(l), np.nanmax(h)
        levels = np.arange(math.floor(lo / 25) * 25, math.ceil(hi / 25) * 25 + 25, 25)
        prev = prev_close_ref(S)
        share = np.where(S["va"] + S["vb"] > 0, S["va"] / np.where(S["va"] + S["vb"] > 0, S["va"] + S["vb"], 1), np.nan)
        for L in levels:
            treat = int(round(L)) % 100 == 0
            if kind == "cross":
                last_side = np.sign(o[0] - L)
                for t in range(len(o)):
                    if not np.isfinite(c[t]):
                        continue
                    side = np.sign(c[t] - L)
                    if side != 0 and last_side != 0 and side != last_side:
                        # first close beyond the level in the session
                        if in_win(S, t):
                            ok = (side > 0 and share[t] >= 0.60) or (side < 0 and share[t] <= 0.40)
                            if ok:
                                r = fwd_ret(S, t, 10, side, rt)
                                if r is not None:
                                    rows.append({"day": S["day"], "session": S["session"], "level": L, "treat": treat,
                                                 "dir": side, "ret": r})
                        break
                    if side != 0:
                        last_side = side
            else:  # touch without close beyond
                side0 = np.sign(o[0] - L)
                if side0 == 0:
                    continue
                for t in range(len(o)):
                    if not np.isfinite(c[t]):
                        continue
                    if side0 < 0 and h[t] >= L - 2 * TICK:
                        if h[t] <= L + 2 * TICK and c[t] < L and in_win(S, t):
                            r = fwd_ret(S, t, 10, -1, rt)
                            if r is not None:
                                rows.append({"day": S["day"], "session": S["session"], "level": L, "treat": treat, "dir": -1, "ret": r})
                        break
                    if side0 > 0 and l[t] <= L + 2 * TICK:
                        if l[t] >= L - 2 * TICK and c[t] > L and in_win(S, t):
                            r = fwd_ret(S, t, 10, 1, rt)
                            if r is not None:
                                rows.append({"day": S["day"], "session": S["session"], "level": L, "treat": treat, "dir": 1, "ret": r})
                        break
    df = pd.DataFrame(rows)
    df["nT"] = df["treat"].astype(float)
    df["sT"] = df["ret"] * df["nT"]
    df["nC"] = 1 - df["nT"]
    df["sC"] = df["ret"] * df["nC"]
    return df


def t_round(A, rt, kind, tid, seed, threshold):
    df = round_events(A, rt, kind)
    r = infer_split(df, ["nT", "sT", "nC", "sC"], diff_fn, seed)
    eff, t = r["all"]["effect"], r["all"]["t"]
    nT, nC = int(df["treat"].sum()), int((~df["treat"]).sum())
    crit = {f"Effekt ≥ {threshold} Pkt": eff is not None and eff >= threshold}
    if kind == "cross":
        crit["t ≥ 3"] = t is not None and t >= 3
    return {"id": tid, "res": r, "criteria": crit, "unit": "Punkte netto (100er − Kontrolle)",
            "details": {"nTreat": nT, "nControl": nC, "meanNetTreat": rnd(df.loc[df.treat, "ret"].mean(), 3),
                        "meanNetControl": rnd(df.loc[~df.treat, "ret"].mean(), 3),
                        "netUsdPerTradeTreat": rnd(df.loc[df.treat, "ret"].mean() * 2, 2)}}


# ============================================================================ M03
def t_m03(A, rt, seed):
    lam_hist, rows = [], []
    for S in A.of("NewYork"):
        o, c, d = S["o"], S["c"], S["d"]
        dp = np.r_[c[0] - o[0], np.diff(c)][:30]
        x = np.where(S["present"][:30], d[:30], np.nan)
        m = np.isfinite(dp) & np.isfinite(x)
        lam = np.nan
        if m.sum() >= 20 and np.var(x[m]) > 0:
            lam = np.polyfit(x[m], dp[m], 1)[0]
        grp = None
        if np.isfinite(lam) and len(lam_hist) >= 20:
            q1, q2 = np.quantile(lam_hist, [1 / 3, 2 / 3])
            grp = "top" if lam > q2 else ("bottom" if lam < q1 else "mid")
        if np.isfinite(lam):
            lam_hist.append(lam)
        lv = last_valid(c)
        if grp is None or not np.isfinite(c[29]) or not np.isfinite(o[30]) or lv != len(c) - 1:
            continue
        s = np.sign(c[29] - o[0])
        mv = c[-1] - o[30]
        if s == 0 or mv == 0:
            continue
        rows.append({"day": S["day"], "grp": grp, "hit": float(np.sign(mv) == s), "net": s * mv - rt, "one": 1.0})
    df = pd.DataFrame(rows)
    top = df[df.grp == "top"]
    r = infer_split(top, ["one", "hit"], hit_fn, seed)
    hit_top = top["hit"].mean()
    hit_bot = df[df.grp == "bottom"]["hit"].mean()
    crit = {"Treffer oben ≥ 56 %": hit_top >= 0.56, "Netto-Mittel oben > 0": top["net"].mean() > 0,
            "unten 47–53 %": 0.47 <= hit_bot <= 0.53}
    return {"id": "M03.T1", "res": r, "criteria": crit, "unit": "Trefferquote − 0,5 (oberes λ-Terzil)",
            "details": {"nTop": len(top), "hitTop": rnd(hit_top), "netTopPts": rnd(top["net"].mean(), 3),
                        "nBottom": int((df.grp == "bottom").sum()), "hitBottom": rnd(hit_bot),
                        "netBottomPts": rnd(df[df.grp == "bottom"]["net"].mean(), 3)}}


# ============================================================================ M04
def ny_returns(A):
    out = {}
    for S in A.of("NewYork"):
        lv = last_valid(S["c"])
        out[S["day"]] = S["c"][lv] - S["o"][0]
    return out


def t_m04(A, seed):
    nyr = ny_returns(A)
    nydays = sorted(nyr)
    rows, hist = [], []
    for S in A.of("London"):
        if not np.isfinite(S["c"][89]):
            continue
        r = S["c"][89] - S["o"][0]
        i = np.searchsorted(nydays, S["day"]) - 1
        pv = nyr[nydays[i]] if i >= 0 else np.nan
        grp = None
        if np.isfinite(pv) and len(hist) >= 20:
            q1, q2 = np.quantile(hist, [1 / 3, 2 / 3])
            grp = "bottom" if pv < q1 else ("top" if pv > q2 else "mid")
        if np.isfinite(pv):
            hist.append(pv)
        rows.append({"day": S["day"], "r": r, "grp": grp, "one": 1.0})
    df = pd.DataFrame(rows)
    r1 = infer_split(df, ["one", "r"], mean_fn(), seed)
    d2 = df[df.grp.isin(["bottom", "top"])].copy()
    d2["nT"] = (d2.grp == "bottom").astype(float)
    d2["sT"] = d2["r"] * d2["nT"]
    d2["nC"] = 1 - d2["nT"]
    d2["sC"] = d2["r"] * d2["nC"]
    r2 = infer_split(d2, ["nT", "sT", "nC", "sC"], diff_fn, seed + 1)
    t1 = {"id": "M04.T1", "res": r1, "criteria": {"t > 2": (r1["all"]["t"] or 0) > 2}, "unit": "Punkte (London 08:00→09:30)",
          "details": {"n": len(df), "meanPts": rnd(df.r.mean(), 3)}}
    t2 = {"id": "M04.T2", "res": r2, "criteria": {"Effekt > 0": (r2["all"]["effect"] or 0) > 0},
          "unit": "Punkte (nach unterem − nach oberem NY-Terzil)",
          "details": {"nBottom": int(d2.nT.sum()), "nTop": int(d2.nC.sum()),
                      "meanAfterBottom": rnd(d2[d2.nT == 1].r.mean(), 3), "meanAfterTop": rnd(d2[d2.nT == 0].r.mean(), 3)}}
    return [t1, t2]


# ============================================================================ M05
def t_m05(A, rt, seed):
    lon = {S["day"]: S for S in A.of("London")}
    ranges, rows = [], []
    for S in A.of("London"):
        ranges.append((S["day"], np.nanmax(S["h"]) - np.nanmin(S["l"])))
    rng_hist = {}
    for i, (d, rg) in enumerate(ranges):
        prior = [x for _, x in ranges[max(0, i - 20):i]]
        rng_hist[d] = (rg, np.median(prior) if len(prior) == 20 else np.nan)
    for S in A.of("NewYork"):
        Ls = lon.get(S["day"])
        if Ls is None or not np.isfinite(S["c"][59]):
            continue
        lv = last_valid(Ls["c"])
        lr = Ls["c"][lv] - Ls["o"][0]
        mv = S["c"][59] - S["o"][0]
        if lr == 0 or mv == 0:
            continue
        s = np.sign(lr)
        rg, med = rng_hist[S["day"]]
        rows.append({"day": S["day"], "one": 1.0, "hit": float(np.sign(mv) == s), "net": s * mv - rt,
                     "hiRange": (rg > med) if np.isfinite(med) else None})
    df = pd.DataFrame(rows)
    r1 = infer_split(df, ["one", "hit"], hit_fn, seed)
    crit = {"Treffer ≥ 55 %": df.hit.mean() >= 0.55, "Netto-Mittel > 0": df.net.mean() > 0}
    d2 = df[df.hiRange.notna()].copy()
    d2["nT"] = (d2.hiRange == True).astype(float)  # noqa: E712
    d2["sT"] = d2.hit * d2.nT
    d2["nC"] = 1 - d2.nT
    d2["sC"] = d2.hit * d2.nC
    r2 = infer_split(d2, ["nT", "sT", "nC", "sC"], diff_fn, seed + 1)
    return [{"id": "M05.T1", "res": r1, "criteria": crit, "unit": "Trefferquote − 0,5",
             "details": {"n": len(df), "hit": rnd(df.hit.mean()), "netPts": rnd(df.net.mean(), 3)}},
            {"id": "M05.T2", "res": r2, "criteria": {"Differenz > 0": (r2["all"]["effect"] or 0) > 0},
             "unit": "Trefferquote(Range hoch) − (übrige)",
             "details": {"nHigh": int(d2.nT.sum()), "nLow": int(d2.nC.sum()),
                         "hitHigh": rnd(d2[d2.nT == 1].hit.mean()), "hitLow": rnd(d2[d2.nT == 0].hit.mean())}}]


# ============================================================================ M06 VPIN
def t_m06(A, sess, tid, seed):
    lst = A.of(sess)
    vols = [float(np.nansum(S["v"])) for S in lst]
    done = collections.deque(maxlen=50)  # (|B-S|, V)
    cur_b = cur_s = cur_v = 0.0
    prior_vpins: list[float] = []
    rows = []
    for k, S in enumerate(lst):
        if k < 20:
            continue
        vbs = np.mean(vols[k - 20:k]) / 50.0
        L = len(S["o"])
        vp = np.full(L, np.nan)
        for t in range(L):
            vb, va = S["vb"][t], S["va"][t]
            vt = va + vb
            if vt > 0:
                fb = va / vt
                rem = vt
                while rem > 1e-9:
                    take = min(rem, vbs - cur_v)
                    cur_b += take * fb
                    cur_s += take * (1 - fb)
                    cur_v += take
                    rem -= take
                    if cur_v >= vbs - 1e-9:
                        done.append((abs(cur_b - cur_s), cur_v))
                        cur_b = cur_s = cur_v = 0.0
            if len(done) == 50:
                arr = np.array(done)
                vp[t] = arr[:, 0].sum() / arr[:, 1].sum()
        thr = np.quantile(prior_vpins, 0.8) if prior_vpins else np.nan
        h, l, v = S["h"], S["l"], S["v"]
        for t in range(29, L - 30):
            if not (np.isfinite(vp[t]) and np.isfinite(thr) and S["present"][t]):
                continue
            fh, fl = np.nanmax(h[t + 1:t + 31]), np.nanmin(l[t + 1:t + 31])
            ph, pl = np.nanmax(h[t - 29:t + 1]), np.nanmin(l[t - 29:t + 1])
            if not all(np.isfinite([fh, fl, ph, pl])):
                continue
            rows.append({"day": S["day"], "y": fh - fl, "top": float(vp[t] >= thr), "vol30": float(np.sum(v[t - 29:t + 1])) / 1000,
                         "rng30": ph - pl})
        prior_vpins.extend(vp[np.isfinite(vp)].tolist())
    df = pd.DataFrame(rows)
    X = np.column_stack([np.ones(len(df)), df.top, df.vol30, df.rng30])
    st = ols_stats(X, df.y.values)
    cols = [f"s{i}" for i in range(st.shape[1])]
    sdf = pd.concat([df[["day"]].reset_index(drop=True), pd.DataFrame(st, columns=cols)], axis=1)
    r = infer_split(sdf, cols, ols_coef_fn(4, 1), seed)
    return {"id": tid, "res": r, "criteria": {"t(b) > 3": (r["all"]["t"] or 0) > 3},
            "unit": "Punkte zusätzliche 30-min-Range (oberes VPIN-Quintil, kontrolliert)",
            "details": {"nMinutes": len(df), "shareTop": rnd(df.top.mean()), "meanRangeTop": rnd(df[df.top == 1].y.mean(), 3),
                        "meanRangeOther": rnd(df[df.top == 0].y.mean(), 3)}}


# ============================================================================ M07
def t_m07(A, rt, seed):
    rows = []
    for S in A.of("NewYork"):
        o, c, d = S["o"], S["c"], S["d"]
        dp = np.r_[c[0] - o[0], np.diff(c)]
        dd = np.where(S["present"], d, np.nan)
        for t in range(60, len(o)):
            if not in_win(S, t) or not S["present"][t]:
                continue
            ys, xs = dp[t - 60:t], dd[t - 60:t]
            if not (np.isfinite(ys).all() and np.isfinite(xs).all()) or np.var(xs) == 0 or not np.isfinite(dp[t]):
                continue
            b1, b0 = np.polyfit(xs, ys, 1)
            res = ys - (b0 + b1 * xs)
            sd = np.sqrt((res ** 2).sum() / (len(res) - 2))
            if sd <= 0 or dd[t] == 0:
                continue
            z = (dp[t] - (b0 + b1 * dd[t])) / sd
            sgn = np.sign(dd[t])
            if z * sgn > 2:
                r = fwd_ret(S, t, 5, sgn, rt)
                if r is not None:
                    rows.append({"day": S["day"], "one": 1.0, "ret": r})
    df = pd.DataFrame(rows)
    r = infer_split(df, ["one", "ret"], mean_fn(), seed)
    return {"id": "M07.T1", "res": r, "criteria": {"Netto-Mittel > 0": (r["all"]["effect"] or 0) > 0},
            "unit": "Punkte netto je Ereignis (5 min)",
            "details": {"nEvents": len(df), "netUsdPerTrade": rnd(df.ret.mean() * 2, 2)}}


# ============================================================================ M09
def t_m09(A, rt, seed):
    hist, rows = [], []
    for S in A.of("NewYork"):
        v15 = float(np.nansum(S["v"][:15]))
        rv = v15 / np.median(hist[-20:]) if len(hist) >= 20 else np.nan
        hist.append(v15)
        lv = last_valid(S["c"])
        if not np.isfinite(rv) or not np.isfinite(S["c"][14]) or lv != len(S["c"]) - 1:
            continue
        s = np.sign(S["c"][14] - S["o"][0])
        mv = S["c"][-1] - S["o"][15]
        if s == 0 or mv == 0:
            continue
        rows.append({"day": S["day"], "rvol": rv, "one": 1.0, "hit": float(np.sign(mv) == s), "net": s * mv - rt})
    df = pd.DataFrame(rows)
    hi = df[df.rvol >= 1.5]
    lo = df[df.rvol <= 0.8]
    r1 = infer_split(hi, ["one", "hit"], hit_fn, seed)
    d2 = pd.concat([hi.assign(nT=1.0, nC=0.0), lo.assign(nT=0.0, nC=1.0)])
    d2["sT"] = d2.hit * d2.nT
    d2["sC"] = d2.hit * d2.nC
    r2 = infer_split(d2, ["nT", "sT", "nC", "sC"], diff_fn, seed + 1)
    crit = {"Treffer RVOL≥1,5 ≥ 56 %": hi.hit.mean() >= 0.56, "Treffer RVOL≤0,8 ≤ 52 %": lo.hit.mean() <= 0.52}
    det = {"nHigh": len(hi), "hitHigh": rnd(hi.hit.mean()), "netHighPts": rnd(hi.net.mean(), 3),
           "nLow": len(lo), "hitLow": rnd(lo.hit.mean()), "netLowPts": rnd(lo.net.mean(), 3)}
    return [{"id": "M09.T1", "res": r1, "criteria": crit, "unit": "Trefferquote − 0,5 (RVOL ≥ 1,5)", "details": det},
            {"id": "M09.T2", "res": r2, "criteria": {"Differenz > 0": (r2["all"]["effect"] or 0) > 0},
             "unit": "Trefferquote(RVOL≥1,5) − (RVOL≤0,8)", "details": det}]


# ============================================================================ M10
def t_m10(A, seed):
    rows = []
    for sess, nslot in (("London", 6), ("NewYork", 5)):
        lst = A.of(sess)
        R = np.full((len(lst), nslot), np.nan)
        for i, S in enumerate(lst):
            for k in range(nslot):
                a, b = 30 * k, 30 * k + 29
                if np.isfinite(S["o"][a]) and np.isfinite(S["c"][b]):
                    R[i, k] = S["c"][b] / S["o"][a] - 1
        for i, S in enumerate(lst):
            if i < 20:
                continue
            hist = R[i - 20:i]
            for k in range(nslot):
                if np.isfinite(R[i, k]) and np.isfinite(hist[:, k]).sum() >= 15:
                    rows.append({"day": S["day"], "y": R[i, k] * 1e4, "x": np.nanmean(hist[:, k]) * 1e4})
    df = pd.DataFrame(rows)
    X = np.column_stack([np.ones(len(df)), df.x])
    st = ols_stats(X, df.y.values)
    cols = [f"s{i}" for i in range(st.shape[1])]
    sdf = pd.concat([df[["day"]].reset_index(drop=True), pd.DataFrame(st, columns=cols)], axis=1)
    r = infer_split(sdf, cols, ols_coef_fn(2, 1), seed)
    return {"id": "M10.T1", "res": r, "criteria": {"b > 0": (r["all"]["effect"] or 0) > 0, "t > 3": (r["all"]["t"] or 0) > 3},
            "unit": "Steigung (bp heute je bp 20-Tage-Slotmittel)", "details": {"nSlots": len(df)}}


# ============================================================================ strategy helpers
def entry_pos(S, ts):
    t64 = np.datetime64(pd.Timestamp(ts).tz_convert(None).to_datetime64(), "us")
    ix = np.flatnonzero(S["t"] == t64)
    return int(ix[0]) if len(ix) else None


def range_medians(A: SessionArrays):
    """median 1m range per minute over the 20 previous sessions of the same type (NaN if < 20)."""
    out = {}
    for sess in ("London", "NewYork"):
        lst = A.of(sess)
        M = np.array([S["h"] - S["l"] for S in lst])
        for i, S in enumerate(lst):
            out[S["sid"]] = np.nanmedian(M[i - 20:i], axis=0) if i >= 20 else None
    return out


def t_m11(A, export, costs, seed):
    sig = pd.read_parquet(export / "reference" / "signals_reference.parquet")
    med = range_medians(A)
    slip = costs.slip_ticks * costs.tick
    recs = []
    for _, r in sig.iterrows():
        sid = f"{r.session}:{r.day}"
        S = A.by_id[sid]
        e = entry_pos(S, r.decided_at_utc)
        if e is None or med[sid] is None:
            continue
        fill = S["o"][e] + (slip if r.long else -slip)
        recs.append({"r": r, "S": S, "e": e, "risk": abs(fill - r.struct_stop), "m": med[sid][e - 1]})
    d = float(np.mean([x["risk"] for x in recs]))
    mbar = float(np.mean([x["m"] for x in recs]))
    rows = []
    for x in recs:
        fx = simulate_trade(x["S"], x["e"], bool(x["r"].long), None, None, costs, target_r=2, stop_dist=d)
        sc = simulate_trade(x["S"], x["e"], bool(x["r"].long), None, None, costs, target_r=2, stop_dist=d * x["m"] / mbar)
        rows.append({"day": x["r"].day, "bucket": x["e"] // 30, "sf": float(fx["reason"] == "StopLoss"),
                     "ss": float(sc["reason"] == "StopLoss"), "nf": fx["net_usd"], "ns": sc["net_usd"]})
    df = pd.DataFrame(rows)
    cnt = df.bucket.value_counts()
    buckets = sorted(cnt[cnt >= 5].index)
    df = df[df.bucket.isin(buckets)].reset_index(drop=True)
    nb = len(buckets)
    cols = []
    for j, bk in enumerate(buckets):
        m = (df.bucket == bk).astype(float)
        df[f"n{j}"], df[f"f{j}"], df[f"s{j}"] = m, m * df.sf, m * df.ss
        cols += [f"n{j}", f"f{j}", f"s{j}"]

    def eff(a):
        a = np.atleast_2d(a)
        n = a[:, 0::3]
        with np.errstate(invalid="ignore", divide="ignore"):
            rf, rs = a[:, 1::3] / n, a[:, 2::3] / n
        v = np.nanvar(rf, axis=1) - np.nanvar(rs, axis=1)
        return v if len(v) > 1 else v[0]

    r = infer_split(df, cols, eff, seed)
    rates = [{"bucket": f"{int(bk) * 30}-{int(bk) * 30 + 29} min", "n": int((df.bucket == bk).sum()),
              "stopFixed": rnd(df[df.bucket == bk].sf.mean()), "stopScaled": rnd(df[df.bucket == bk].ss.mean())} for bk in buckets]
    return {"id": "M11.T1", "res": r, "criteria": {"Var(skaliert) < Var(fest)": (r["all"]["effect"] or 0) > 0},
            "unit": "Varianz der Stop-out-Quoten (fest − skaliert)",
            "details": {"nTrades": len(df), "fixedStopPts": rnd(d, 3), "buckets": rates,
                        "netUsdFixed": rnd(df.nf.mean(), 2), "netUsdScaled": rnd(df.ns.mean(), 2)}}


def daily_pnl(A, export, name="trades_br0_fee050_slip1"):
    tr = pd.read_parquet(export / "reference" / f"{name}.parquet")
    days = sorted({A.by_id[s]["day"] for s in A.order})
    p = tr.groupby("day")["net_usd_1c"].sum()
    return pd.Series([float(p.get(d, 0.0)) for d in days], index=days), tr


def t_m13(A, export, seed):
    pnl, _ = daily_pnl(A, export)
    rv = []  # (day, rv) chronological sessions
    for sid in A.order:
        S = A.by_id[sid]
        lr = np.diff(np.log(S["c"]))
        rv.append((S["day"], float(np.nansum(lr ** 2))))
    sig2 = {}
    for d in pnl.index:
        prior = [x for dd, x in rv if dd < d][-20:]
        sig2[d] = np.mean(prior) if len(prior) == 20 else np.nan
    rows, hist = [], []
    for d in pnl.index:
        s2 = sig2[d]
        if np.isfinite(s2) and len(hist) >= 20:
            w = np.mean(hist) / s2
            p = pnl[d]
            rows.append({"day": d, "one": 1.0, "p": p, "p2": p * p, "q": w * p, "q2": (w * p) ** 2, "w": w})
        if np.isfinite(s2):
            hist.append(s2)
    df = pd.DataFrame(rows)

    def sharpe(n, s, s2):
        m = s / n
        v = (s2 - n * m * m) / (n - 1)
        return m / np.sqrt(v) * np.sqrt(252)

    def eff(a):
        return sharpe(a[..., 0], a[..., 3], a[..., 4]) - sharpe(a[..., 0], a[..., 1], a[..., 2])

    r = infer_split(df, ["one", "p", "p2", "q", "q2"], eff, seed)
    s_fix = sharpe(len(df), df.p.sum(), df.p2.sum())
    s_w = sharpe(len(df), df.q.sum(), df.q2.sum())
    return {"id": "M13.T1", "res": r, "criteria": {"(erwartete Null) keine Verbesserung": (r["all"]["effect"] or 0) <= 0},
            "unit": "Sharpe-Differenz (annualisiert, skaliert − fest)",
            "details": {"days": len(df), "sharpeFixed": rnd(s_fix, 3), "sharpeScaled": rnd(s_w, 3), "meanWeight": rnd(df.w.mean(), 3)}}


def t_m14(A, export, costs, seed):
    _, tr = daily_pnl(A, export)
    rets, rows = [], []
    for _, r in tr.iterrows():
        S = A.by_id[f"{r.session}:{r.day}"]
        e = entry_pos(S, r.entry_utc)
        orig = simulate_trade(S, e, bool(r.long), r.stop, None, costs, target_r=2)
        dirn = 1.0 if r.long else -1.0
        x = orig["exit_pos"]
        seq = np.r_[S["c"][e] - S["o"][e], np.diff(S["c"][e:x + 1])] * dirn
        rets.append(seq)
        tight_stop = orig["fill"] - dirn * 0.75 * abs(orig["fill"] - orig["stop"])
        tight = simulate_trade(S, e, bool(r.long), tight_stop, orig["target"], costs)
        rows.append({"day": r.day, "orig": orig["net_usd"], "tight": tight["net_usd"], "ref": r.net_usd_1c})
    acfs = []
    for k in range(1, 6):
        a, b = [], []
        for s in rets:
            s = s[np.isfinite(s)]
            if len(s) > k:
                a.append(s[k:])
                b.append(s[:-k])
        a, b = np.concatenate(a), np.concatenate(b)
        acfs.append(float(np.corrcoef(a, b)[0, 1]))
    acf = float(np.mean(acfs))
    sgn = 1.0 if acf > 0 else -1.0
    df = pd.DataFrame(rows)
    df["one"] = 1.0
    df["e"] = (df.tight - df.orig) * sgn
    r = infer_split(df, ["one", "e"], mean_fn(), seed)
    return {"id": "M14.T1", "res": r,
            "criteria": {"Vorzeichen(ΔErwartung) = Vorzeichen(ACF)": np.sign(df.tight.mean() - df.orig.mean()) == np.sign(acf)},
            "unit": "USD je Trade in vorhergesagter Richtung",
            "details": {"nTrades": len(df), "acfLag1to5": [rnd(x, 4) for x in acfs], "acfMean": rnd(acf, 4),
                        "netOrigUsd": rnd(df.orig.mean(), 2), "netTightUsd": rnd(df.tight.mean(), 2),
                        "reproducedVsReference": int((np.abs(df.orig - df.ref) < 1e-6).sum())}}


# ============================================================================ M22
def t_m22(A, seed):
    days = sorted({A.by_id[s]["day"] for s in A.order})
    months = collections.defaultdict(list)
    for d in days:
        months[d[:7]].append(d)
    tom = set()
    mk = sorted(months)
    for i, m in enumerate(mk):
        if i + 1 < len(mk):  # last day of month m only if the next month exists in data
            tom.add(months[m][-1])
            tom.update(months[mk[i + 1]][:3])
    rows = []
    for S in A.of("NewYork"):
        lv = last_valid(S["c"])
        r = S["c"][lv] - S["o"][0]
        t = float(S["day"] in tom)
        rows.append({"day": S["day"], "nT": t, "sT": r * t, "nC": 1 - t, "sC": r * (1 - t)})
    df = pd.DataFrame(rows)
    r = infer_split(df, ["nT", "sT", "nC", "sC"], diff_fn, seed)
    return {"id": "M22.T1", "res": r, "criteria": {"Effekt > 0": (r["all"]["effect"] or 0) > 0},
            "unit": "Punkte NY-Morgen (TOM − übrige)", "details": {"nTOM": int(df.nT.sum()), "nOther": int(df.nC.sum())}}


# ============================================================================ M25 voids
def t_m25(A, fpby, seed):
    rows = []
    for S in A.of("NewYork"):
        L = len(S["o"])
        pmin, FA, FB = dense_profile(fpby[S["sid"]], L)
        C = np.cumsum(FA + FB, axis=0)
        P = C.shape[1]
        h, l, c = S["h"], S["l"], S["c"]
        voids = []
        for t in range(L - 1):
            if not S["present"][t]:
                continue
            row = C[t]
            pos = row[row > 0]
            if len(pos) == 0:
                continue
            thr = 0.1 * np.median(pos)
            best = None
            for k in (1, 2, 3):
                if t - k + 1 < 0:
                    continue
                lo, hi = np.nanmin(l[t - k + 1:t + 1]), np.nanmax(h[t - k + 1:t + 1])
                i0 = int(round((lo - pmin) / TICK))
                i1 = int(round((hi - pmin) / TICK))
                seg = np.array([row[i] if 0 <= i < P else 0.0 for i in range(i0, i1 + 1)]) < thr
                run, bl, bs, st = 0, 0, None, None
                for j, fl in enumerate(seg):
                    if fl:
                        if run == 0:
                            st = j
                        run += 1
                        if run > bl:
                            bl, bs = run, st
                    else:
                        run = 0
                if bl >= 8 and (best is None or bl > best[0]):
                    best = (bl, pmin + (i0 + bs) * TICK, pmin + (i0 + bs + bl - 1) * TICK)
            if best is None:
                continue
            _, vlo, vhi = best
            if any(not (vhi < a or vlo > b) for a, b in voids):
                continue
            voids.append((vlo, vhi))
            mid = (vlo + vhi) / 2
            ctrl = 2 * c[t] - mid
            j1 = min(t + 60, L - 1)
            hh, ll = h[t + 1:j1 + 1], l[t + 1:j1 + 1]
            ok = np.isfinite(hh) & np.isfinite(ll)
            rv = float(np.any((ll[ok] <= mid) & (hh[ok] >= mid)))
            rc = float(np.any((ll[ok] <= ctrl) & (hh[ok] >= ctrl)))
            rows.append({"day": S["day"], "one": 1.0, "rv": rv, "rc": rc, "d": rv - rc, "len": best[0]})
    df = pd.DataFrame(rows)
    r = infer_split(df, ["one", "d"], mean_fn(), seed)
    return {"id": "M25.T1", "res": r, "criteria": {"Effekt ≥ 10 pp": (r["all"]["effect"] or 0) >= 0.10},
            "unit": "Revisit-Quote Leere − Kontrolle (Anteil)",
            "details": {"nVoids": len(df), "revisitVoid": rnd(df.rv.mean()), "revisitControl": rnd(df.rc.mean()),
                        "medianVoidTicks": rnd(df["len"].median(), 1)}}


# ============================================================================ M31 meta-label
def _logit_fit(X, y, lam=1.0, iters=50):
    Xb = np.column_stack([np.ones(len(X)), X])
    w = np.zeros(Xb.shape[1])
    R = np.eye(Xb.shape[1]) * lam
    R[0, 0] = 0
    for _ in range(iters):
        p = 1 / (1 + np.exp(-Xb @ w))
        g = Xb.T @ (p - y) + R @ w
        H = Xb.T @ (Xb * (p * (1 - p))[:, None]) + R
        step = np.linalg.solve(H, g)
        w -= step
        if np.abs(step).max() < 1e-8:
            break
    return w


def _auc(score, y):
    order = np.argsort(score, kind="mergesort")
    ranks = np.empty(len(score))
    ranks[order] = np.arange(1, len(score) + 1)
    # average ranks for ties
    s = pd.Series(score).rank().values
    n1 = y.sum()
    n0 = len(y) - n1
    return (s[y == 1].sum() - n1 * (n1 + 1) / 2) / (n1 * n0)


def t_m31(A, export, seed):
    sig = pd.read_parquet(export / "reference" / "signals_reference.parquet")
    cand = pd.read_parquet(export / "reference" / "candidates_br0_fee050_slip1.parquet").set_index("signal_id")
    rows = []
    for _, r in sig.iterrows():
        S = A.by_id[f"{r.session}:{r.day}"]
        e = entry_pos(S, r.decided_at_utc)
        sb = e - 1
        dirn = 1.0 if r.long else -1.0
        v5 = np.nansum(S["v"][max(0, sb - 4):sb + 1])
        rows.append({"day": r.day, "month": r.day[:7], "y": float(cand.loc[r.signal_id, "net_usd_1c"] > 0),
                     "long": float(r.long), "ny": float(r.session == "NewYork"), "minute": float(sb), "atr": r.atr14,
                     "risk_atr": abs(r.ref_price - r.struct_stop) / r.atr14,
                     "sbdelta": dirn * S["d"][sb] / S["v"][sb] if S["v"][sb] > 0 else 0.0,
                     "cvd5": dirn * np.nansum(S["d"][max(0, sb - 4):sb + 1]) / v5 if v5 > 0 else 0.0,
                     "rng_atr": (S["h"][sb] - S["l"][sb]) / r.atr14, "v1": float(r.kind == "V1")})
    df = pd.DataFrame(rows).sort_values("day").reset_index(drop=True)
    feats = ["long", "ny", "minute", "atr", "risk_atr", "sbdelta", "cvd5", "rng_atr", "v1"]
    preds = np.full(len(df), np.nan)
    for m in sorted(df.month.unique()):
        if m < "2026-04":
            continue
        tr = df.month < m
        te = df.month == m
        Xtr = df.loc[tr, feats].values
        mu, sd = Xtr.mean(0), Xtr.std(0)
        sd[sd == 0] = 1
        w = _logit_fit((Xtr - mu) / sd, df.loc[tr, "y"].values)
        Xte = (df.loc[te, feats].values - mu) / sd
        preds[te.values] = 1 / (1 + np.exp(-(np.column_stack([np.ones(te.sum()), Xte]) @ w)))
    oos = np.isfinite(preds)
    yo, po = df.y.values[oos], preds[oos]
    auc = _auc(po, yo)
    rng = np.random.default_rng(seed)
    perm = np.array([_auc(po, rng.permutation(yo)) for _ in range(10000)])
    p = (1 + np.sum(perm >= auc)) / (1 + len(perm))
    days_oos = df.day.values[oos]
    res = {"all": {"n": int(oos.sum()), "effect": auc - 0.5, "t": None, "p": float(p), "se": float(np.std(perm, ddof=1))}}
    for part, msk in (("dev", days_oos < DEV_END), ("test", days_oos >= DEV_END)):
        res[part] = {"n": int(msk.sum()), "effect": (_auc(po[msk], yo[msk]) - 0.5) if 0 < yo[msk].sum() < msk.sum() else None,
                     "t": None, "p": None}
    return {"id": "M31.T1", "res": res, "criteria": {"(erwartete Null) AUC ≤ 0,55": auc <= 0.55},
            "unit": "OOS-AUC − 0,5", "details": {"nOOS": int(oos.sum()), "auc": rnd(auc), "baseRate": rnd(yo.mean())}}


# ============================================================================ M34 / M36
def t_m34(A, rt, seed):
    hist, rows = [], []
    for S in A.of("NewYork"):
        o, h, l, c = S["o"], S["h"], S["l"], S["c"]
        rg = np.nanmax(h) - np.nanmin(l)
        band = np.median(hist[-20:]) if len(hist) >= 20 else np.nan
        hist.append(rg)
        if not np.isfinite(band):
            continue
        up, dn = o[0] + band, o[0] - band
        for t in range(len(o)):
            if S["lm"][t] >= 11 * 60 or not np.isfinite(h[t]):
                if S["lm"][t] >= 11 * 60:
                    break
                continue
            bu, bd = h[t] >= up, l[t] <= dn
            if bu and bd:
                break
            if bu or bd:
                fade = -1.0 if bu else 1.0
                r = fwd_ret(S, t, 30, fade, rt)
                hh, ll = h[t + 1:], l[t + 1:]
                rev = float(np.nanmin(ll) <= o[0]) if bu else float(np.nanmax(hh) >= o[0])
                if r is not None:
                    rows.append({"day": S["day"], "one": 1.0, "ret": r, "rev": rev})
                break
    df = pd.DataFrame(rows)
    r = infer_split(df, ["one", "ret"], mean_fn(), seed)
    crit = {"Rückkehr ≥ 60 %": df.rev.mean() >= 0.60, "Netto-Fade > 0": df.ret.mean() > 0}
    return {"id": "M34.T1", "res": r, "criteria": crit, "unit": "Punkte netto je Fade (30 min)",
            "details": {"nBreaches": len(df), "revertRate": rnd(df.rev.mean()), "netUsdPerTrade": rnd(df.ret.mean() * 2, 2)}}


def t_m36(A):
    lon = {S["day"]: S for S in A.of("London")}
    hg, hr, hv, v1h = [], [], [], []
    rows = []
    for S in A.of("NewYork"):
        o, h, l, c = S["o"], S["h"], S["l"], S["c"]
        Ls = lon.get(S["day"])
        gap = abs(o[0] - Ls["c"][last_valid(Ls["c"])]) if Ls is not None else np.nan
        r30 = abs(c[29] - o[0]) if np.isfinite(c[29]) else np.nan
        rv1 = S["v"][0] / np.median(v1h[-20:]) if len(v1h) >= 20 else np.nan
        v1h.append(S["v"][0])
        vals = (gap, r30, rv1)
        hists = (hg, hr, hv)
        ok = all(np.isfinite(vals)) and all(len(x) >= 20 for x in hists)
        if ok:
            top = all(v > np.quantile(hh, 0.9) for v, hh in zip(vals, hists))
            if top:
                dirn = np.sign(c[29] - o[0])
                R = np.nanmax(h) - np.nanmin(l)
                ext = np.nanmax(h) if dirn > 0 else np.nanmin(l)
                gb = (ext - c[last_valid(c)]) * dirn / R
                rows.append({"day": S["day"], "gb": gb, "hit": float(gb > 0.5)})
        for v, hh in zip(vals, hists):
            if np.isfinite(v):
                hh.append(v)
    df = pd.DataFrame(rows, columns=["day", "gb", "hit"])
    n, k = len(df), int(df.hit.sum()) if len(df) else 0
    p = binom_sf_ge(k, n, 0.5) if n else float("nan")
    res = {"all": {"n": n, "effect": (k / n - 0.5) if n else None, "t": None, "p": p, "se": None}}
    for part, msk in (("dev", df.day < DEV_END), ("test", df.day >= DEV_END)):
        nn = int(msk.sum())
        res[part] = {"n": nn, "effect": (df[msk].hit.mean() - 0.5) if nn else None, "t": None,
                     "p": binom_sf_ge(int(df[msk].hit.sum()), nn, 0.5) if nn else None}
    return {"id": "M36.T1", "res": res, "criteria": {"Quote ≥ 70 %": (k / n >= 0.70) if n else False},
            "unit": "Giveback-Quote − 0,5", "details": {"nDays": n, "hits": k, "days": df.day.tolist()}}


# ============================================================================ non-family: M12, M15, M32
def m12(A, export, seed=4012, paths=5000, horizon=231, block=5):
    pnl, _ = daily_pnl(A, export)
    x = pnl.values
    T = len(x)
    rng = np.random.default_rng(seed)
    idx = np.empty((paths, horizon), int)
    for p in range(paths):
        pos = rng.integers(0, T)
        for j in range(horizon):
            if j > 0 and rng.random() < 1 / block:
                pos = rng.integers(0, T)
            else:
                pos = (pos + 1) % T if j > 0 else pos
            idx[p, j] = pos
    X = x[idx]

    def run(k=None):
        eq = np.full(paths, 50000.0)
        peak = eq.copy()
        floor = np.full(paths, 48000.0)
        alive = np.ones(paths, bool)
        for j in range(horizon):
            size = 3.0 if k is None else 3.0 * k * (eq - floor) / 2000.0
            eq = eq + np.where(alive, size * X[:, j], 0.0)
            br = alive & (eq <= floor)
            alive &= ~br
            peak = np.maximum(peak, eq)
            floor = np.where(alive, np.minimum(np.maximum(floor, peak - 2000.0), 50100.0), floor)
        return float(np.mean(~alive)), float(np.mean(eq - 50000.0))

    pb_fix, m_fix = run(None)
    # bracket: first grid point whose mean final PnL exceeds the fixed-3 mean (mean is increasing in k until
    # sizes get so large that paths breach), then bisection between the previous grid point and it
    grid = [0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1.0, 2.0, 5.0]
    k, lo, hi = None, None, None
    prev = grid[0]
    for g in grid:
        if run(g)[1] >= m_fix:
            lo, hi = prev, g
            break
        prev = g
    if lo is not None:
        for _ in range(40):
            mid = (lo + hi) / 2
            if run(mid)[1] < m_fix:
                lo = mid
            else:
                hi = mid
        k = (lo + hi) / 2
    pb_prop, m_prop = run(k) if k else (float("nan"), float("nan"))
    ok = bool(k is not None and pb_prop < pb_fix)
    return {"kCalibrated": rnd(k, 4), "pBreachFixed3": rnd(pb_fix), "meanPnlFixed3": rnd(m_fix, 1),
            "pBreachProportional": rnd(pb_prop), "meanPnlProportional": rnd(m_prop, 1), "criterionMet": ok,
            "note": "Fraktionale Größe ∝ (Equity − Floor) kann den Floor konstruktionsbedingt kaum brechen (Größe → 0 am Floor); "
                    "mechanisch, kein Alpha. Tages-EOD-Sicht, keine Intraday-Drawdowns."}


def m15(A, export):
    pnl, _ = daily_pnl(A, export)
    x = pnl.values
    T = len(x)
    sr = x.mean() / x.std(ddof=1)
    z = (x - x.mean()) / x.std(ddof=0)
    skew = float(np.mean(z ** 3))
    kurt = float(np.mean(z ** 4))
    g = 0.5772156649
    out = []
    for N in (15826, 120):
        sr0 = math.sqrt(1 / T) * ((1 - g) * norm_ppf(1 - 1 / N) + g * norm_ppf(1 - 1 / (N * math.e)))
        dsr = norm_cdf((sr - sr0) * math.sqrt(T - 1) / math.sqrt(1 - skew * sr + (kurt - 1) / 4 * sr ** 2))
        out.append({"N": N, "SR0daily": rnd(sr0, 4), "DSR": rnd(dsr, 4), "passes095": bool(dsr > 0.95)})
    return {"days": T, "SRdaily": rnd(sr, 4), "SRannual": rnd(sr * math.sqrt(252), 3), "skew": rnd(skew, 3), "kurt": rnd(kurt, 3),
            "dsr": out, "note": "B/R0 wurde auf genau diesen Daten entworfen → In-Sample-DSR, optimistisch. PBO/CSCV: blocked_by_data."}


def m32(A, fpby):
    out = []
    for sess in ("London", "NewYork"):
        ys, xs = [], []
        for S in A.of(sess):
            L = len(S["o"])
            pmin, FA, FB = dense_profile(fpby[S["sid"]], L)
            cum = np.cumsum(FA + FB, axis=0)
            cv = cum.sum(1)
            prices = pmin + np.arange(cum.shape[1]) * TICK
            vwap = (cum @ prices) / np.where(cv > 0, cv, np.nan)
            dev = S["c"] - vwap
            m = np.isfinite(dev[1:]) & np.isfinite(dev[:-1])
            ys.append(dev[1:][m])
            xs.append(dev[:-1][m])
        y, x = np.concatenate(ys), np.concatenate(xs)
        b1, b0 = np.polyfit(x, y, 1)
        hl = -math.log(2) / math.log(b1) if 0 < b1 < 1 else float("inf")
        out.append({"session": sess, "phi": rnd(b1, 5), "halfLifeMin": rnd(hl, 1), "n": int(len(y))})
    return out


# ============================================================================ main
def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--export", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--mechanisms", required=True)
    a = ap.parse_args()
    sys.stdout.reconfigure(encoding="utf-8")
    t0 = time.time()
    export, out = Path(a.export), Path(a.out)
    pre = write_prereg_once(out / "ALPHA-004" / "prereg.json", prereg004.build(Path(a.mechanisms)))
    mechs = {m["id"]: m for m in json.loads(Path(a.mechanisms).read_text(encoding="utf-8"))}
    costs = load_costs(export)
    rt = costs.rt_points
    sessions = load_sessions(export)
    bars = load_bars(export, sessions)
    A = SessionArrays(bars, sessions)
    fpby = footprint_by_session(load_footprint(export), sessions)

    order = [t["id"] for t in TESTS]
    sd = {tid: SEED + 10 * i for i, tid in enumerate(order)}
    results = []
    results.append(t_round(A, rt, "cross", "M01.T1", sd["M01.T1"], 3.0))
    results.append(t_round(A, rt, "touch", "M02.T1", sd["M02.T1"], 2.0))
    results.append(t_m03(A, rt, sd["M03.T1"]))
    results += t_m04(A, sd["M04.T1"])
    results += t_m05(A, rt, sd["M05.T1"])
    results.append(t_m06(A, "London", "M06.T1", sd["M06.T1"]))
    results.append(t_m06(A, "NewYork", "M06.T2", sd["M06.T2"]))
    results.append(t_m07(A, rt, sd["M07.T1"]))
    results += t_m09(A, rt, sd["M09.T1"])
    results.append(t_m10(A, sd["M10.T1"]))
    results.append(t_m11(A, export, costs, sd["M11.T1"]))
    results.append(t_m13(A, export, sd["M13.T1"]))
    results.append(t_m14(A, export, costs, sd["M14.T1"]))
    results.append(t_m22(A, sd["M22.T1"]))
    results.append(t_m25(A, fpby, sd["M25.T1"]))
    results.append(t_m31(A, export, sd["M31.T1"]))
    results.append(t_m34(A, rt, sd["M34.T1"]))
    results.append(t_m36(A))
    byid = {r["id"]: r for r in results}
    assert sorted(byid) == sorted(order), set(order) ^ set(byid)

    pv = np.array([byid[t]["res"]["all"]["p"] if byid[t]["res"]["all"]["p"] is not None and
                   np.isfinite(byid[t]["res"]["all"]["p"]) else 1.0 for t in order])
    ph, qb = holm(pv), bh(pv)
    spec = {t["id"]: t for t in TESTS}
    test_rows = []
    for i, tid in enumerate(order):
        r = byid[tid]
        res = r["res"]
        test_rows.append({
            "test": tid, "mechanism": spec[tid]["mech"], "required": spec[tid]["required"], "h1": spec[tid]["h1"],
            "unit": r["unit"], "n": res["all"]["n"], "effect": rnd(res["all"]["effect"], 4), "t": rnd(res["all"].get("t"), 3),
            "pRaw": rnd(pv[i], 6), "pHolm": rnd(ph[i], 6), "qBH": rnd(qb[i], 6),
            "nDev": res["dev"]["n"], "effectDev": rnd(res["dev"]["effect"], 4), "pDev": rnd(res["dev"].get("p"), 5),
            "nTest": res["test"]["n"], "effectTest": rnd(res["test"]["effect"], 4), "pTest": rnd(res["test"].get("p"), 5),
            "criteria": [{"name": k, "ok": bool(v)} for k, v in r["criteria"].items()],
            "details": r["details"],
        })
    trow = {t["test"]: t for t in test_rows}

    # ---- verdicts per mechanism
    m12r, m15r, m32r = m12(A, export), m15(A, export), m32(A, fpby)
    mech_rows = []
    counts = collections.Counter()
    for mid, m in mechs.items():
        tests = [t for t in TESTS if t["mech"] == mid]
        row = {"id": mid, "name": m["name"], "rule": m["proposed_mnq_hypothesis"]}
        if tests:
            req = [trow[t["id"]] for t in tests if t["required"]]
            allcrit = all(c["ok"] for t in req for c in t["criteria"])
            confirmed = all(t["pHolm"] is not None and t["pHolm"] < 0.05 for t in req) and allcrit
            prim = req[0]
            hint = prim["pRaw"] is not None and prim["pRaw"] < 0.05 and (prim["effect"] or 0) > 0
            verdict = ("bestätigt (Holm p<0,05 und Kriterium erfüllt)" if confirmed else
                       "Hinweis (nur roh)" if hint else "verworfen")
            row.update({"tests": [t["id"] for t in tests], "n": prim["n"], "effect": prim["effect"], "unit": prim["unit"],
                        "pRaw": prim["pRaw"], "pHolm": prim["pHolm"], "qBH": prim["qBH"],
                        "criteriaMet": allcrit, "verdict": verdict})
            if mid in ("M13", "M31"):
                row["note"] = "Erwartete Null: 'verworfen' = kein Effekt nachweisbar (konsistent mit mechanisms.json)."
        elif mid == "M12":
            row.update({"verdict": "Hinweis (nur roh)" if m12r["criterionMet"] else "verworfen", "details": m12r,
                        "note": "Kein inferenzieller Test (Simulationseigenschaft), nicht in Holm-Familie; mechanisch."})
        elif mid == "M15":
            row.update({"verdict": "blocked_by_data", "details": m15r,
                        "note": "PBO/CSCV blocked_by_data; DSR-Teil berechnet (siehe details)."})
        elif mid == "M32":
            hl = ", ".join(f"{x['session']} {x['halfLifeMin']} min" for x in m32r)
            premise = all((x["halfLifeMin"] or 1e9) < 30 for x in m32r)
            row.update({"verdict": "nicht_getestet", "details": m32r,
                        "note": f"Halbwertszeit beschreibend ({hl}); Prämisse 'Halbwertszeit < 30 min' "
                                f"{'erfüllt' if premise else 'NICHT erfüllt'}. Exit-Vergleich ohne Einstiegsregel unterbestimmt."})
        elif mid in BLOCKED:
            row.update({"verdict": "blocked_by_data", "note": BLOCKED[mid]})
        else:
            row.update({"verdict": "nicht_getestet", "note": NOT_RETESTED[mid]})
        counts[row["verdict"]] += 1
        mech_rows.append(row)

    confirmed = [r for r in mech_rows if r["verdict"].startswith("bestätigt")]
    hints = [r for r in mech_rows if r["verdict"].startswith("Hinweis")]
    trials = len(order) + 2 + 2 + 2  # 21 family tests + M12 (fixed/prop) + M15 (2 N) + M32 (2 sessions)
    summary = [
        f"37 Mechanismen: " + ", ".join(f"{k}: {v}" for k, v in sorted(counts.items())) + f". Familie: {len(order)} Tests (Holm + BH), "
        f"Versuche insgesamt {trials}.",
        ("Bestätigt nach Holm: " + "; ".join(f"{r['id']} (Effekt {r['effect']} {r['unit']}, p roh {r['pRaw']}, Holm {r['pHolm']})"
                                              for r in confirmed)) if confirmed else "Kein Mechanismus nach Holm bestätigt.",
        ("Nur roh auffällig: " + "; ".join(f"{r['id']} (Effekt {r['effect']}, p roh {r['pRaw']}, Holm {r['pHolm']})" for r in hints
                                          if r.get("pRaw") is not None)) if hints else "Keine rohen Hinweise.",
        f"M15 DSR (B/R0, In-Sample): " + ", ".join(f"N={d['N']}: {d['DSR']}" for d in m15r["dsr"]) +
        " – PBO-Teil blocked_by_data.",
        "dev (< 2026-09-01) und test (≥ 2026-09-01) sind beide bekannte Forschungshistorie (kein echtes Out-of-Sample).",
    ]
    verdict = ("Bestätigt: " + ", ".join(r["id"] for r in confirmed)) if confirmed else \
        "Kein Literatur-Mechanismus überlebt Holm mit erfülltem Kriterium."
    cands = [{"Hash": short_hash([r["id"], r["tests"]]), "Label": f"{r['id']} {r['name']}", "Group": "Mechanismus",
              "Why": f"Holm p {r['pHolm']}, Kriterium erfüllt"} for r in confirmed]
    report = {
        "Id": "ALPHA-004", "Title": pre["Title"],
        "Prereg": {"Hypothesis": pre["Hypothesis"], "SearchSpace": pre["SearchSpace"], "MaxTrials": pre["MaxTrials"],
                   "Selection": pre["Selection"], "Validation": pre["Validation"], "RegisteredUtc": pre["RegisteredUtc"]},
        "Total": len(order), "Done": len(order), "Seconds": round(time.time() - t0, 1),
        "Verdict": verdict, "Summary": summary,
        "Sections": {"mechanisms": mech_rows, "tests": test_rows,
                     "nonFamily": [{"id": "M12", **m12r}, {"id": "M15", **{k: v for k, v in m15r.items() if k != "dsr"},
                                                          "dsr": m15r["dsr"]}, {"id": "M32", "halfLife": m32r}],
                     "counts": [{"verdict": k, "n": v} for k, v in sorted(counts.items())],
                     "trials": [{"familyTests": len(order), "nonFamilyComputations": trials - len(order), "total": trials}]},
        "Candidates": cands, "CreatedUtc": utc_now(), "DataVersion": DATA_VERSION, "Engine": ENGINE,
    }
    write_json(out / "ALPHA-004" / "report.json", report)
    print(json.dumps(summary, ensure_ascii=False, indent=1))
    for t in test_rows:
        print(t["test"], t["n"], t["effect"], t["t"], t["pRaw"], t["pHolm"], [c["ok"] for c in t["criteria"]])
    print("seconds", round(time.time() - t0, 1))


if __name__ == "__main__":
    main()
