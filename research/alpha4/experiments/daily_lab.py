"""Daily-frequency lab for ALPHA IV charge 1 (class D: QQQ RTH open/close mapped to MNQ points).

Causality: every signal for day t uses only data known before 09:30 ET of day t
(prior closes, prior ranges, calendars published in advance), except H4-D04 which uses the
opening print of day t itself as both signal and entry price (executable at the open).
"""
from __future__ import annotations

import glob
import os
from dataclasses import dataclass
from datetime import date, timedelta

import numpy as np
import pandas as pd

ROOT = os.environ.get("ALPHA4_ROOT", "F:/FOB-Alpha/alpha4")
YF = f"{ROOT}/data/free/yfinance"
RESERVED_FROM = pd.Timestamp("2026-12-14")
TICK = 0.25; PV = 2.0                     # MNQ tick size, USD per point
SPLITS = {"dev": (None, "2016-12-31"), "val": ("2017-01-01", "2021-12-31"), "sealed": ("2022-01-01", "2026-12-13")}

# Unscheduled US market closures (not known in advance -> never a pre-holiday signal)
UNSCHEDULED = {date(2001, 9, 11), date(2001, 9, 12), date(2001, 9, 13), date(2001, 9, 14), date(2004, 6, 11),
               date(2007, 1, 2), date(2012, 10, 29), date(2012, 10, 30), date(2018, 12, 5), date(2025, 1, 9)}


def load_yf_daily(name: str) -> pd.DataFrame:
    f = f"{YF}/1d/{name}.parquet"
    d = pd.read_parquet(f)
    d.index = pd.to_datetime(d.index).tz_localize(None).normalize()
    d = d[d.index < RESERVED_FROM]
    return d[~d.index.duplicated()].sort_index()


def build_frame() -> pd.DataFrame:
    return frame_from(load_yf_daily("QQQ"), load_yf_daily("IDX_NDX"), load_yf_daily("IDX_VIX"))


def frame_from(q: pd.DataFrame, n: pd.DataFrame, v: pd.DataFrame) -> pd.DataFrame:
    df = pd.DataFrame({"o": q["Open"], "h": q["High"], "l": q["Low"], "c": q["Close"]}).dropna()
    df = df[(df["o"] > 0) & (df["h"] >= df["l"])]
    df["ndx"] = n["Close"].reindex(df.index)
    df["vix"] = v["Close"].reindex(df.index)
    # factor QQQ$ -> NDX points, from the prior day (known at the open)
    f = (df["ndx"] / df["c"]).shift(1)
    df["f"] = f
    for k in ("o", "h", "l", "c"):
        df[k + "p"] = df[k] * df["f"]
    df["rng_pct"] = (df["h"] - df["l"]) / df["c"]
    df["atr_pct"] = df["rng_pct"].rolling(14).mean().shift(1)          # prior 14 days
    df["atr_pts"] = df["atr_pct"] * df["ndx"].shift(1)
    df["prev_c"] = df["c"].shift(1)
    df["gap"] = df["o"] / df["prev_c"] - 1
    df["prev_rth"] = ((df["c"] - df["o"]) / df["o"]).shift(1)
    df["weekday"] = df.index.weekday
    rank = df["atr_pct"].rolling(252, min_periods=60).rank(pct=True)
    df["vol_terc"] = np.where(rank < 1 / 3, 0, np.where(rank < 2 / 3, 1, 2))
    df["vol_terc"] = np.where(rank.isna(), -1, df["vol_terc"])
    df = df.dropna(subset=["f", "atr_pts"])
    return df


def split_mask(df: pd.DataFrame, split: str) -> np.ndarray:
    a, b = SPLITS[split]
    m = np.ones(len(df), bool)
    if a: m &= df.index >= pd.Timestamp(a)
    if b: m &= df.index <= pd.Timestamp(b)
    return m


@dataclass(frozen=True)
class Exec:
    slip_ticks: float = 1.0
    fee_side: float = 0.50


def day_pnl(df: pd.DataFrame, side: np.ndarray, stop_atr: float | None, ex: Exec) -> np.ndarray:
    """Per-day net PnL (USD, 1 MNQ) of an open->close trade with optional ATR stop. side 0 = no trade."""
    slip = ex.slip_ticks * TICK
    o = df["op"].to_numpy(); h = df["hp"].to_numpy(); l = df["lp"].to_numpy(); c = df["cp"].to_numpy()
    atr = df["atr_pts"].to_numpy()
    s = np.asarray(side, float)
    entry = o + s * slip
    exitp = c - s * slip
    if stop_atr is not None:
        stop = entry - s * stop_atr * atr
        hit_long = (s > 0) & (l <= stop)
        hit_short = (s < 0) & (h >= stop)
        hit = hit_long | hit_short
        exitp = np.where(hit, stop - s * slip, exitp)
    pnl = (exitp - entry) * s * PV - 2 * ex.fee_side * (s != 0)
    return np.where(s == 0, 0.0, pnl)


def nr_breakout_pnl(df: pd.DataFrame, n: int, stop_mode: str, ex: Exec) -> tuple[np.ndarray, np.ndarray]:
    """Crabel NR(n) next-day breakout via stop orders; returns (pnl, traded_mask).
    Both sides broken the same day -> conservative: long triggered then stopped (loss)."""
    slip = ex.slip_ticks * TICK
    rng = (df["hp"] - df["lp"])
    prev_rng = rng.shift(1)
    is_nr = prev_rng <= rng.shift(1).rolling(n).min()          # prior day was the narrowest of n
    ph = (df["h"].shift(1) * df["f"]).to_numpy()   # prior high in today's point scale
    pl = (df["l"].shift(1) * df["f"]).to_numpy()
    h = df["hp"].to_numpy(); l = df["lp"].to_numpy(); c = df["cp"].to_numpy(); o = df["op"].to_numpy()
    pr = ph - pl
    pnl = np.zeros(len(df)); traded = np.zeros(len(df), bool)
    for i in range(len(df)):
        if not bool(is_nr.iloc[i]) or np.isnan(ph[i]) or np.isnan(pl[i]):
            continue
        up = h[i] >= ph[i] + TICK; dn = l[i] <= pl[i] - TICK
        if not (up or dn):
            continue
        traded[i] = True
        def trade(side):
            lvl = ph[i] + TICK if side > 0 else pl[i] - TICK
            entry = max(lvl, o[i]) if side > 0 else min(lvl, o[i])   # gap through -> open
            entry += side * slip
            dist = pr[i] if stop_mode == "range" else 0.5 * pr[i]
            stop = entry - side * dist
            stopped = (l[i] <= stop) if side > 0 else (h[i] >= stop)
            ex_ = (stop - side * slip) if stopped else (c[i] - side * slip)
            return (ex_ - entry) * side * PV - 2 * ex.fee_side
        if up and dn:
            pnl[i] = min(trade(1), trade(-1))          # conservative main case
        else:
            pnl[i] = trade(1 if up else -1)
    return pnl, traded


# ---------- calendars (known in advance) ----------
def tom_index(df: pd.DataFrame) -> np.ndarray:
    """Position of each trading day relative to month end: last day = -1, first day of new month = +1."""
    idx = df.index; out = np.zeros(len(idx), int)
    months = idx.to_period("M")
    for m in months.unique():
        pos = np.flatnonzero(months == m)
        for j, p in enumerate(pos):
            out[p] = j + 1                        # +1 .. first day
        # negative offsets from end
    neg = np.zeros(len(idx), int)
    for m in months.unique():
        pos = np.flatnonzero(months == m)
        for j, p in enumerate(pos[::-1]):
            neg[p] = -(j + 1)
    return out, neg


def pre_holiday(df: pd.DataFrame) -> tuple[np.ndarray, np.ndarray]:
    """Last trading day before a scheduled weekday market closure. Returns (mask, half_day_mask)."""
    idx = df.index
    days = set(idx.date)
    mask = np.zeros(len(idx), bool); half = np.zeros(len(idx), bool)
    for i, t in enumerate(idx):
        d = t.date()
        nxt = d + timedelta(days=1)
        while nxt.weekday() >= 5:
            nxt += timedelta(days=1)
        if nxt not in days and nxt not in UNSCHEDULED and nxt <= idx[-1].date():
            mask[i] = True
        # early-close days by rule (known in advance): Jul 3, Dec 24, day after Thanksgiving
        if (d.month == 7 and d.day == 3) or (d.month == 12 and d.day == 24) or \
           (d.month == 11 and d.weekday() == 4 and 22 <= d.day - 1 <= 28):
            half[i] = True
    return mask, half


def third_fridays(df: pd.DataFrame) -> tuple[np.ndarray, np.ndarray]:
    idx = df.index; days = list(idx.date); s = set(days)
    fri = np.zeros(len(idx), bool); mon_after = np.zeros(len(idx), bool)
    for m in pd.period_range(idx[0], idx[-1], freq="M"):
        first = date(m.year, m.month, 1)
        k = (4 - first.weekday()) % 7
        tf = first + timedelta(days=k + 14)
        d = tf
        while d not in s and d >= first:
            d -= timedelta(days=1)              # holiday -> Thursday
        if d in s:
            fri[days.index(d)] = True
            j = days.index(d) + 1
            if j < len(days):
                mon_after[j] = True
    return fri, mon_after


# ---------- event study for daily trades ----------
def control_test(df: pd.DataFrame, pnl_long: np.ndarray, pnl_short: np.ndarray, ev_mask: np.ndarray,
                 ev_side: np.ndarray, split_m: np.ndarray, reps: int = 1000, seed: int = 4242) -> dict:
    rng = np.random.default_rng(seed)
    ev = np.flatnonzero(ev_mask & split_m)
    if len(ev) == 0:
        return {"n": 0}
    ev_pnl = np.where(ev_side[ev] > 0, pnl_long[ev], pnl_short[ev])
    strata = df["weekday"].to_numpy() * 10 + df["vol_terc"].to_numpy()
    pool_mask = split_m & ~ev_mask
    pools = {s: np.flatnonzero(pool_mask & (strata == s)) for s in np.unique(strata[ev])}
    means = np.empty(reps)
    for r in range(reps):
        draws = []
        for p in ev:
            pool = pools[strata[p]]
            if len(pool) == 0:
                continue
            q = pool[rng.integers(0, len(pool))]
            draws.append(pnl_long[q] if ev_side[p] > 0 else pnl_short[q])
        means[r] = np.mean(draws)
    m = float(ev_pnl.mean())
    return {"n": int(len(ev)), "mean": m, "median": float(np.median(ev_pnl)), "hit": float((ev_pnl > 0).mean()),
            "ctrl_mean": float(means.mean()), "ctrl_q975": float(np.quantile(means, 0.975)),
            "p_ctrl": float((means >= m).mean()), "sum": float(ev_pnl.sum())}
