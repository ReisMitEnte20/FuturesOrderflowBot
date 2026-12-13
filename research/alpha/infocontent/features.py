"""Causal 1m features for ALPHA-007 (and footprint helpers shared with ALPHA-004).

Every feature at row (session, minute t) uses only data up to and including the CLOSE of bar t (plus values of
earlier sessions). Forward returns start at the OPEN of bar t+1 and end at the CLOSE of bar t+h in the same session.
No full-day data, no order book, no options: nothing of that is used or approximated.
"""
from __future__ import annotations

import numpy as np
import pandas as pd

from common import DEV_END, SessionArrays

TICK = 0.25
HORIZONS = (5, 15, 30)

# id, name, group, sessions ('both' | 'NewYork'), exact causal definition (German)
CATALOG = [
    ("F01", "ret1", "Preis", "both", "ln(Schluss_t / Schluss_t−1)"),
    ("F02", "ret5", "Preis", "both", "ln(Schluss_t / Schluss_t−5)"),
    ("F03", "ret15", "Preis", "both", "ln(Schluss_t / Schluss_t−15)"),
    ("F04", "ret30", "Preis", "both", "ln(Schluss_t / Schluss_t−30)"),
    ("F05", "ret_sess", "Preis", "both", "ln(Schluss_t / Open der ersten Sessionkerze)"),
    ("F06", "mom15_voladj", "Preis", "both", "ret15 / rv15"),
    ("F07", "clv", "Preis", "both", "(Schluss−Tief)/(Hoch−Tief) − 0,5 der Kerze t (0 bei Hoch=Tief)"),
    ("F08", "wick_imb", "Preis", "both", "[(min(O,C)−Tief) − (Hoch−max(O,C))]/(Hoch−Tief): unterer minus oberer Docht"),
    ("F09", "delta_norm", "Orderflow", "both", "fp_delta_t / fp_volume_t (= 2·Ask-Anteil − 1)"),
    ("F10", "delta_raw", "Orderflow", "both", "fp_delta_t (Kontrakte)"),
    ("F11", "delta_z30", "Orderflow", "both", "(delta_t − Mittel delta t−29…t)/SD (Session, ≥ 10 Kerzen)"),
    ("F12", "cvd5_norm", "Orderflow", "both", "Σ delta / Σ Volumen über t−4…t"),
    ("F13", "cvd15_norm", "Orderflow", "both", "Σ delta / Σ Volumen über t−14…t"),
    ("F14", "cvd_slope5", "Orderflow", "both", "OLS-Steigung des kumulierten Session-Deltas über t−4…t (Kontrakte/min)"),
    ("F15", "cvd_slope15", "Orderflow", "both", "OLS-Steigung des kumulierten Session-Deltas über t−14…t"),
    ("F16", "cvd_sess_norm", "Orderflow", "both", "kumuliertes Session-Delta / kumuliertes Session-Volumen bis t"),
    ("F17", "div5", "Orderflow", "both", "Delta-Divergenz: sign(cvd5) falls sign(ret5) ≠ sign(cvd5) (beide ≠ 0), sonst 0"),
    ("F18", "div15", "Orderflow", "both", "wie div5 mit 15 Kerzen"),
    ("F19", "stack_net", "Footprint", "both", "Anzahl Stacked-Buy- minus Stacked-Sell-Imbalances in Kerze t: ≥ 3 aufeinanderfolgende "
                                             "Preislevel mit Ask(p) ≥ 3·max(Bid(p−1 Tick),1) bzw. Bid(p) ≥ 3·max(Ask(p+1 Tick),1) (diagonal)"),
    ("F20", "stack_net5", "Footprint", "both", "Σ stack_net über t−4…t"),
    ("F21", "absorb", "Footprint", "both", "Absorptions-Proxy: Volumenanteil der 2 untersten Level · CLV01 − Volumenanteil der 2 "
                                          "obersten Level · (1 − CLV01), CLV01 = (C−L)/(H−L)"),
    ("F22", "absorb_eff", "Footprint", "both", "absorb · (1 − min(Range_t/ATR14, 1)) (viel Volumen am Extrem, wenig Fortschritt)"),
    ("F23", "bar_poc_pos", "Footprint", "both", "(Preis mit max. Volumen in Kerze t − Tief)/(Hoch−Tief) − 0,5"),
    ("F24", "lambda30", "Orderflow", "both", "OLS-Steigung Preisänderung auf delta über t−29…t (Punkte je 1.000 Kontrakte)"),
    ("F25", "avg_trade_size", "Orderflow", "both", "fp_volume_t / fp_trades_t"),
    ("F26", "ats_z30", "Orderflow", "both", "z-Score von avg_trade_size über t−29…t (Session, ≥ 10)"),
    ("F27", "vol_z_tod", "Volumen", "both", "(Volumen_t − Mittel)/SD derselben Sessionminute der 20 vorherigen Sessions (≥ 10)"),
    ("F28", "trades_z_tod", "Volumen", "both", "wie vol_z_tod für fp_trades"),
    ("F29", "range_z_tod", "Volatilität", "both", "wie vol_z_tod für Hoch−Tief"),
    ("F30", "atr14", "Volatilität", "both", "Mittel True Range über t−13…t (Session, ≥ 5 Kerzen; erste Kerze H−L)"),
    ("F31", "rv15", "Volatilität", "both", "sqrt(Σ ret1² über t−14…t)"),
    ("F32", "rv_ratio", "Volatilität", "both", "(Σ ret1²/5 über t−4…t) / (Σ ret1²/30 über t−29…t)"),
    ("F33", "vwap_dist_atr", "Level", "both", "(Schluss − Session-VWAP aus Footprint bis t)/ATR14"),
    ("F34", "sess_poc_dist_atr", "Level", "both", "(Schluss − entwickelnder Session-POC bis t, Raster 0,25, Gleichstand tiefer)/ATR14"),
    ("F35", "prev_ny_poc_dist_atr", "Level", "both", "(Schluss − Mitte der Vortags-NY-POC-Zone aus sessions.parquet)/ATR14"),
    ("F36", "prev_ny_hi_dist_atr", "Level", "both", "(Schluss − Hoch der letzten vorherigen NY-Session)/ATR14"),
    ("F37", "prev_ny_lo_dist_atr", "Level", "both", "(Schluss − Tief der letzten vorherigen NY-Session)/ATR14"),
    ("F38", "or_pos", "Level", "both", "(Schluss − OR-Tief)/(OR-Hoch − OR-Tief), OR = erste 15 Kerzen, ab t ≥ 14"),
    ("F39", "hi_dist_atr", "Level", "both", "(Session-Hoch bis t − Schluss)/ATR14"),
    ("F40", "lo_dist_atr", "Level", "both", "(Schluss − Session-Tief bis t)/ATR14"),
    ("F41", "round_dist", "Level", "both", "Schluss − 100·round(Schluss/100) (Punkte, vorzeichenbehaftet)"),
    ("F42", "round_absdist", "Level", "both", "|round_dist|"),
    ("F43", "tod", "Kontext", "both", "Minuten seit Sessionbeginn (t)"),
    ("F44", "london_ret", "Kontext", "NewYork", "ln(letzter London-Schluss / erster London-Open) desselben Tages"),
    ("F45", "prev_ny_ret", "Kontext", "both", "ln(Schluss/Open) der letzten vorherigen NY-Session"),
    ("F46", "gap_ln", "Kontext", "NewYork", "(NY-Open − letzter London-Schluss desselben Tages)/London-Schluss · 10.000"),
]
FEATURES = [c[1] for c in CATALOG]


# ----------------------------------------------------------------------------- footprint helpers
def footprint_by_session(fp: pd.DataFrame, sessions: pd.DataFrame) -> dict[str, pd.DataFrame]:
    st = sessions.set_index("session_id")["start_utc"]
    fp = fp.copy()
    fp["idx"] = ((fp["t_open_utc"] - fp["session_id"].map(st)).dt.total_seconds() // 60).astype(int)
    fp = fp.sort_values(["session_id", "idx", "price"])
    return {sid: g for sid, g in fp.groupby("session_id", sort=False)}


def dense_profile(g: pd.DataFrame, L: int):
    """Return pmin, A (L x P ask), Bd (L x P bid) on the 0.25 grid for one session."""
    pmin = g["price"].min()
    pi = np.rint((g["price"].values - pmin) / TICK).astype(int)
    P = int(pi.max()) + 1
    A = np.zeros((L, P))
    Bd = np.zeros((L, P))
    ix = g["idx"].values
    ok = (ix >= 0) & (ix < L)
    np.add.at(A, (ix[ok], pi[ok]), g["ask_volume"].values[ok])
    np.add.at(Bd, (ix[ok], pi[ok]), g["bid_volume"].values[ok])
    return pmin, A, Bd


def _rising_edges(win: np.ndarray) -> np.ndarray:
    prev = np.zeros_like(win)
    prev[:, 1:] = win[:, :-1]
    return (win & ~prev).sum(axis=1)


def stacked_counts(A: np.ndarray, Bd: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    L, P = A.shape
    bid_below = np.zeros_like(Bd)
    bid_below[:, 1:] = Bd[:, :-1]
    ask_above = np.zeros_like(A)
    ask_above[:, :-1] = A[:, 1:]
    buy = (A >= 3 * np.maximum(bid_below, 1)) & (A > 0)
    sell = (Bd >= 3 * np.maximum(ask_above, 1)) & (Bd > 0)
    if P < 3:
        return np.zeros(L), np.zeros(L)
    wb = buy[:, :-2] & buy[:, 1:-1] & buy[:, 2:]
    ws = sell[:, :-2] & sell[:, 1:-1] & sell[:, 2:]
    return _rising_edges(wb).astype(float), _rising_edges(ws).astype(float)


# ----------------------------------------------------------------------------- rolling helpers
def _roll_sum(x, w):
    s = pd.Series(x)
    return s.rolling(w, min_periods=w).sum().values


def _roll_slope_time(y, w):
    """OLS slope of y on time over trailing w points."""
    t = np.arange(w) - (w - 1) / 2
    denom = (t ** 2).sum()
    out = np.full(len(y), np.nan)
    for i in range(w - 1, len(y)):
        seg = y[i - w + 1:i + 1]
        if np.isfinite(seg).all():
            out[i] = (t * (seg - seg.mean())).sum() / denom
    return out


def _roll_beta(y, x, w, minp):
    out = np.full(len(y), np.nan)
    for i in range(len(y)):
        lo = max(0, i - w + 1)
        ys, xs = y[lo:i + 1], x[lo:i + 1]
        m = np.isfinite(ys) & np.isfinite(xs)
        if m.sum() < minp:
            continue
        xs, ys = xs[m], ys[m]
        vx = ((xs - xs.mean()) ** 2).sum()
        if vx > 0:
            out[i] = ((xs - xs.mean()) * (ys - ys.mean())).sum() / vx
    return out


def _roll_z(x, w, minp):
    s = pd.Series(x)
    m = s.rolling(w, min_periods=minp).mean()
    sd = s.rolling(w, min_periods=minp).std()
    return ((s - m) / sd.replace(0, np.nan)).values


def _tod_z(mats: np.ndarray, lookback=20, minp=10):
    """mats: sessions x minutes (chronological). z of each row vs previous `lookback` rows (same minute)."""
    n, L = mats.shape
    out = np.full((n, L), np.nan)
    for i in range(n):
        lo = max(0, i - lookback)
        hist = mats[lo:i]
        if len(hist) < minp:
            continue
        cnt = np.isfinite(hist).sum(axis=0)
        mu = np.nanmean(hist, axis=0) if len(hist) else np.nan
        sd = np.nanstd(hist, axis=0, ddof=1)
        z = (mats[i] - mu) / np.where(sd > 0, sd, np.nan)
        z[cnt < minp] = np.nan
        out[i] = z
    return out


# ----------------------------------------------------------------------------- main builder
def build_features(A: SessionArrays, sessions: pd.DataFrame, fpby: dict[str, pd.DataFrame]) -> pd.DataFrame:
    meta = sessions.set_index("session_id")
    # cross-session context
    ny_list = A.of("NewYork")
    ny_stats = {S["day"]: {"hi": np.nanmax(S["h"]), "lo": np.nanmin(S["l"]),
                           "ret": np.log(S["c"][np.flatnonzero(np.isfinite(S["c"]))[-1]] / S["o"][0])} for S in ny_list}
    ny_days = sorted(ny_stats)
    lon_stats = {}
    for S in A.of("London"):
        last = np.flatnonzero(np.isfinite(S["c"]))[-1]
        lon_stats[S["day"]] = {"ret": np.log(S["c"][last] / S["o"][0]), "close": S["c"][last]}

    def prev_ny(day):
        i = np.searchsorted(ny_days, day) - 1
        return ny_stats[ny_days[i]] if i >= 0 else None

    frames = []
    for sess in ("London", "NewYork"):
        lst = A.of(sess)
        L = len(lst[0]["o"])
        vol_m = np.array([S["v"] if len(S["v"]) == L else np.resize(S["v"], L) for S in lst])
        vol_m = np.where(np.array([S["present"] for S in lst]), vol_m, np.nan)
        trd_m = np.where(np.array([S["present"] for S in lst]), np.array([S["n"] for S in lst]), np.nan)
        rng_m = np.array([S["h"] - S["l"] for S in lst])
        vz, tz, rz = _tod_z(vol_m), _tod_z(trd_m), _tod_z(rng_m)
        for k, S in enumerate(lst):
            sid = S["sid"]
            o, h, l, c, v, d, n = S["o"], S["h"], S["l"], S["c"], S["v"], S["d"], S["n"]
            L = len(o)
            f = {}
            lc = np.log(c)
            f["ret1"] = np.r_[np.nan, np.diff(lc)]
            for w in (5, 15, 30):
                f[f"ret{w}"] = np.r_[np.full(w, np.nan), lc[w:] - lc[:-w]]
            f["ret_sess"] = lc - np.log(o[0])
            r2 = np.nan_to_num(f["ret1"]) ** 2
            rv15 = np.sqrt(_roll_sum(r2, 15))
            f["mom15_voladj"] = f["ret15"] / np.where(rv15 > 0, rv15, np.nan)
            rng = h - l
            clv01 = np.where(rng > 0, (c - l) / np.where(rng > 0, rng, 1), 0.5)
            f["clv"] = clv01 - 0.5
            f["wick_imb"] = np.where(rng > 0, ((np.minimum(o, c) - l) - (h - np.maximum(o, c))) / np.where(rng > 0, rng, 1), 0.0)
            f["delta_norm"] = np.where(v > 0, d / np.where(v > 0, v, 1), np.nan)
            f["delta_raw"] = np.where(S["present"], d, np.nan)
            f["delta_z30"] = _roll_z(f["delta_raw"], 30, 10)
            for w in (5, 15):
                sv = _roll_sum(v, w)
                f[f"cvd{w}_norm"] = _roll_sum(d, w) / np.where(sv > 0, sv, np.nan)
            cumd = np.cumsum(d)
            f["cvd_slope5"] = _roll_slope_time(cumd, 5)
            f["cvd_slope15"] = _roll_slope_time(cumd, 15)
            cumv = np.cumsum(v)
            f["cvd_sess_norm"] = cumd / np.where(cumv > 0, cumv, np.nan)
            for w in (5, 15):
                rr, cc = np.sign(f[f"ret{w}"]), np.sign(f[f"cvd{w}_norm"])
                f[f"div{w}"] = np.where(np.isfinite(rr) & np.isfinite(cc) & (rr != 0) & (cc != 0) & (rr != cc), cc,
                                        np.where(np.isfinite(rr) & np.isfinite(cc), 0.0, np.nan))
            # footprint
            g = fpby.get(sid)
            pmin, FA, FB = dense_profile(g, L)
            nb, ns = stacked_counts(FA, FB)
            f["stack_net"] = np.where(S["present"], nb - ns, np.nan)
            f["stack_net5"] = _roll_sum(np.nan_to_num(f["stack_net"]), 5)
            tot = FA + FB
            P = tot.shape[1]
            hi_i = np.clip(np.rint((h - pmin) / TICK), 0, P - 1)
            lo_i = np.clip(np.rint((l - pmin) / TICK), 0, P - 1)
            rows = np.arange(L)
            hi_i = np.nan_to_num(hi_i).astype(int)
            lo_i = np.nan_to_num(lo_i).astype(int)
            top = tot[rows, hi_i] + np.where(hi_i - 1 >= lo_i, tot[rows, np.maximum(hi_i - 1, 0)], 0)
            bot = tot[rows, lo_i] + np.where(lo_i + 1 <= hi_i, tot[rows, np.minimum(lo_i + 1, P - 1)], 0)
            vv = tot.sum(axis=1)
            share_top = np.where(vv > 0, top / np.where(vv > 0, vv, 1), np.nan)
            share_bot = np.where(vv > 0, bot / np.where(vv > 0, vv, 1), np.nan)
            f["absorb"] = np.where(rng > 0, share_bot * clv01 - share_top * (1 - clv01), 0.0)
            f["absorb"] = np.where(S["present"], f["absorb"], np.nan)
            tr = np.maximum(h, np.r_[np.nan, c[:-1]]) - np.minimum(l, np.r_[np.nan, c[:-1]])
            tr[0] = h[0] - l[0]
            tr = np.where(np.isfinite(tr), tr, rng)
            atr = pd.Series(tr).rolling(14, min_periods=5).mean().values
            atr = np.where(atr > 0, atr, np.nan)
            f["absorb_eff"] = f["absorb"] * (1 - np.minimum(rng / atr, 1))
            pocb = pmin + tot.argmax(axis=1) * TICK
            f["bar_poc_pos"] = np.where((rng > 0) & (vv > 0), (pocb - l) / np.where(rng > 0, rng, 1) - 0.5, np.nan)
            dp = np.r_[c[0] - o[0], np.diff(c)]
            f["lambda30"] = _roll_beta(dp, np.where(S["present"], d, np.nan), 30, 10) * 1000
            ats = np.where(n > 0, v / np.where(n > 0, n, 1), np.nan)
            f["avg_trade_size"] = ats
            f["ats_z30"] = _roll_z(ats, 30, 10)
            f["vol_z_tod"], f["trades_z_tod"], f["range_z_tod"] = vz[k], tz[k], rz[k]
            f["atr14"] = atr
            f["rv15"] = rv15
            rv5s = _roll_sum(r2, 5) / 5
            rv30s = _roll_sum(r2, 30) / 30
            f["rv_ratio"] = rv5s / np.where(rv30s > 0, rv30s, np.nan)
            cum = np.cumsum(tot, axis=0)
            cv = cum.sum(axis=1)
            prices = pmin + np.arange(P) * TICK
            vwap = (cum @ prices) / np.where(cv > 0, cv, np.nan)
            f["vwap_dist_atr"] = (c - vwap) / atr
            dpoc = pmin + cum.argmax(axis=1) * TICK
            f["sess_poc_dist_atr"] = np.where(cv > 0, (c - dpoc) / atr, np.nan)
            m = meta.loc[sid]
            pocmid = (m["ny_poc_lower"] + m["ny_poc_upper"]) / 2 if pd.notna(m["ny_poc_lower"]) else np.nan
            f["prev_ny_poc_dist_atr"] = (c - pocmid) / atr
            pn = prev_ny(S["day"])
            f["prev_ny_hi_dist_atr"] = (c - (pn["hi"] if pn else np.nan)) / atr
            f["prev_ny_lo_dist_atr"] = (c - (pn["lo"] if pn else np.nan)) / atr
            orh, orl = np.nanmax(h[:15]), np.nanmin(l[:15])
            orp = (c - orl) / (orh - orl) if orh > orl else np.full(L, np.nan)
            orp = np.where(np.arange(L) >= 14, orp, np.nan)
            f["or_pos"] = orp
            hh = np.fmax.accumulate(np.where(np.isfinite(h), h, -np.inf))
            ll = np.fmin.accumulate(np.where(np.isfinite(l), l, np.inf))
            f["hi_dist_atr"] = (hh - c) / atr
            f["lo_dist_atr"] = (c - ll) / atr
            f["round_dist"] = c - 100 * np.round(c / 100)
            f["round_absdist"] = np.abs(f["round_dist"])
            f["tod"] = np.arange(L).astype(float)
            ls = lon_stats.get(S["day"])
            if sess == "NewYork":
                f["london_ret"] = np.full(L, ls["ret"] if ls else np.nan)
                f["gap_ln"] = np.full(L, (o[0] - ls["close"]) / ls["close"] * 1e4 if ls else np.nan)
            else:
                f["london_ret"] = np.full(L, np.nan)
                f["gap_ln"] = np.full(L, np.nan)
            f["prev_ny_ret"] = np.full(L, pn["ret"] if pn else np.nan)
            # forward returns: open t+1 -> close t+h (same session)
            for hz in HORIZONS:
                fl = np.full(L, np.nan)
                fp_ = np.full(L, np.nan)
                if L > hz:
                    ent = o[1:L - hz + 1]
                    ex = c[hz:]
                    fl[:L - hz] = np.log(ex / ent)
                    fp_[:L - hz] = ex - ent
                f[f"fwd{hz}"] = fl
                f[f"fwdpts{hz}"] = fp_
            df = pd.DataFrame(f)
            df.insert(0, "idx", np.arange(L))
            df.insert(0, "day", S["day"])
            df.insert(0, "session", sess)
            df.insert(0, "session_id", sid)
            df = df[S["present"]]  # rows only for minutes that exist (decision needs a closed bar)
            frames.append(df)
    out = pd.concat(frames, ignore_index=True)
    out["split"] = np.where(out["day"] < DEV_END, "dev", "test")
    return out
