"""Shared helpers for ALPHA-004 / ALPHA-007 (information content first).

Deterministic, numpy/pandas only (scipy optional for exact binomial). All timestamps UTC.
Local session time is derived from the minute index since session start (London 08:00, NY 09:30
local), which is DST-correct because start_utc in sessions.parquet is already DST-correct.
"""
from __future__ import annotations

import datetime as _dt
import hashlib
import json
import math
from dataclasses import dataclass
from pathlib import Path

import numpy as np
import pandas as pd

DEV_END = "2026-09-01"  # dev: day < DEV_END, test: day >= DEV_END (both known research history)
DATA_VERSION = "a43d6e8dba26ad30"
ENGINE = "python-infocontent-1"
LOCAL_START_MIN = {"London": 8 * 60, "NewYork": 9 * 60 + 30}


# ----------------------------------------------------------------------------- costs
@dataclass(frozen=True)
class Costs:
    tick: float
    point_value: float
    fee_side_usd: float
    slip_ticks: float

    @property
    def rt_usd(self) -> float:
        return 2 * self.fee_side_usd + 2 * self.slip_ticks * self.tick * self.point_value

    @property
    def rt_points(self) -> float:
        return self.rt_usd / self.point_value


def load_costs(export: Path) -> Costs:
    inst = json.loads((export / "config" / "instruments" / "mnq.example.json").read_text(encoding="utf-8"))
    sp = json.loads((export / "reference" / "strategy_params.json").read_text(encoding="utf-8"))
    return Costs(tick=float(inst["tickSize"]), point_value=float(inst["pointValue"]),
                 fee_side_usd=float(sp["lucid_fee_per_side_usd"]), slip_ticks=float(sp["planned_slippage_ticks"]))


# ----------------------------------------------------------------------------- data
def load_sessions(export: Path) -> pd.DataFrame:
    s = pd.read_parquet(export / "data" / "sessions.parquet")
    s = s[s["used"]].copy()
    s = s.sort_values(["day", "start_utc"]).reset_index(drop=True)
    return s


def load_bars(export: Path, sessions: pd.DataFrame) -> pd.DataFrame:
    b = pd.read_parquet(export / "data" / "bars_1m.parquet")
    b = b[b["session_id"].isin(set(sessions["session_id"]))].copy()
    st = sessions.set_index("session_id")["start_utc"]
    b["idx"] = ((b["t_open_utc"] - b["session_id"].map(st)).dt.total_seconds() // 60).astype(int)
    b = b.sort_values(["session_id", "idx"]).reset_index(drop=True)
    b["local_min"] = b["session"].map(LOCAL_START_MIN) + b["idx"]
    b["split"] = np.where(b["day"] < DEV_END, "dev", "test")
    # contiguity check (no missing minutes inside a session)
    gaps = b.groupby("session_id")["idx"].apply(lambda x: int((np.diff(x.values) != 1).sum()))
    b.attrs["sessions_with_minute_gaps"] = int((gaps > 0).sum())
    return b


def load_footprint(export: Path) -> pd.DataFrame:
    return pd.read_parquet(export / "data" / "footprint_levels.parquet",
                           columns=["session_id", "t_open_utc", "price", "bid_volume", "ask_volume", "trades"])


# ----------------------------------------------------------------------------- statistics
def holm(p: np.ndarray) -> np.ndarray:
    p = np.asarray(p, float)
    m = len(p)
    order = np.argsort(p)
    adj = np.empty(m)
    run = 0.0
    for rank, i in enumerate(order):
        run = max(run, min(1.0, (m - rank) * p[i]))
        adj[i] = run
    return adj


def bh(p: np.ndarray) -> np.ndarray:
    p = np.asarray(p, float)
    m = len(p)
    order = np.argsort(p)
    q = np.empty(m)
    prev = 1.0
    for rank in range(m - 1, -1, -1):
        i = order[rank]
        prev = min(prev, p[i] * m / (rank + 1))
        q[i] = prev
    return q


def norm_sf(z: float) -> float:
    return 0.5 * math.erfc(z / math.sqrt(2.0))


def norm_ppf(p: float) -> float:
    # Acklam's approximation (|err| < 1.2e-9), avoids a scipy dependency
    a = [-3.969683028665376e+01, 2.209460984245205e+02, -2.759285104469687e+02, 1.383577518672690e+02,
         -3.066479806614716e+01, 2.506628277459239e+00]
    b = [-5.447609879822406e+01, 1.615858368580409e+02, -1.556989798598866e+02, 6.680131188771972e+01,
         -1.328068155288572e+01]
    c = [-7.784894002430293e-03, -3.223964580411365e-01, -2.400758277161838e+00, -2.549732539343734e+00,
         4.374664141464968e+00, 2.938163982698783e+00]
    d = [7.784695709041462e-03, 3.224671290700398e-01, 2.445134137142996e+00, 3.754408661907416e+00]
    pl, ph = 0.02425, 1 - 0.02425
    if p < pl:
        q = math.sqrt(-2 * math.log(p))
        return (((((c[0] * q + c[1]) * q + c[2]) * q + c[3]) * q + c[4]) * q + c[5]) / \
               ((((d[0] * q + d[1]) * q + d[2]) * q + d[3]) * q + 1)
    if p > ph:
        q = math.sqrt(-2 * math.log(1 - p))
        return -(((((c[0] * q + c[1]) * q + c[2]) * q + c[3]) * q + c[4]) * q + c[5]) / \
               ((((d[0] * q + d[1]) * q + d[2]) * q + d[3]) * q + 1)
    q = p - 0.5
    r = q * q
    return (((((a[0] * r + a[1]) * r + a[2]) * r + a[3]) * r + a[4]) * r + a[5]) * q / \
           (((((b[0] * r + b[1]) * r + b[2]) * r + b[3]) * r + b[4]) * r + 1)


def norm_cdf(z: float) -> float:
    return 1.0 - norm_sf(z)


def day_weights(n_days: int, B: int, rng: np.random.Generator) -> np.ndarray:
    """Multinomial day-block bootstrap weights (B x n_days): each row = counts of each day."""
    idx = rng.integers(0, n_days, size=(B, n_days))
    W = np.zeros((B, n_days), dtype=np.float64)
    rows = np.repeat(np.arange(B), n_days)
    np.add.at(W, (rows, idx.ravel()), 1.0)
    return W


def boot_stat(groups: np.ndarray, stat_fn, B: int, seed: int) -> np.ndarray:
    """Generic day-block bootstrap: resample day labels with replacement, call stat_fn(mask_index_array)."""
    rng = np.random.default_rng(seed)
    uniq, inv = np.unique(groups, return_inverse=True)
    members = [np.flatnonzero(inv == k) for k in range(len(uniq))]
    out = np.empty(B)
    for b in range(B):
        pick = rng.integers(0, len(uniq), size=len(uniq))
        ix = np.concatenate([members[k] for k in pick]) if len(pick) else np.array([], int)
        out[b] = stat_fn(ix)
    return out


def p_from_boot(effect: float, boots: np.ndarray, sided: str = "greater") -> tuple[float, float, float]:
    """Return (se, z, p) using the bootstrap SE (normal approximation). sided in {greater, two}."""
    boots = boots[np.isfinite(boots)]
    if len(boots) < 10 or not np.isfinite(effect):
        return float("nan"), float("nan"), float("nan")
    se = float(np.std(boots, ddof=1))
    if se <= 0:
        return se, float("nan"), float("nan")
    z = effect / se
    p = norm_sf(z) if sided == "greater" else 2 * norm_sf(abs(z))
    return se, z, p


def binom_sf_ge(k: int, n: int, p0: float) -> float:
    """P(X >= k) for X ~ Bin(n, p0), exact (log-space)."""
    if n == 0:
        return float("nan")
    tot = 0.0
    for i in range(k, n + 1):
        tot += math.exp(math.lgamma(n + 1) - math.lgamma(i + 1) - math.lgamma(n - i + 1)
                        + i * math.log(p0) + (n - i) * math.log(1 - p0))
    return min(1.0, tot)


def ols(X: np.ndarray, y: np.ndarray) -> np.ndarray:
    beta, *_ = np.linalg.lstsq(X, y, rcond=None)
    return beta


def rnd(x, k=4):
    if x is None:
        return None
    try:
        xf = float(x)
    except (TypeError, ValueError):
        return x
    if not np.isfinite(xf):
        return None
    return round(xf, k)


def utc_now() -> str:
    return _dt.datetime.now(_dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def short_hash(obj) -> str:
    return hashlib.sha256(json.dumps(obj, sort_keys=True, ensure_ascii=False).encode("utf-8")).hexdigest()[:20]


def write_json(path: Path, obj) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(obj, ensure_ascii=False, indent=1, default=_json_default), encoding="utf-8")


def _json_default(o):
    if isinstance(o, (np.integer,)):
        return int(o)
    if isinstance(o, (np.floating,)):
        f = float(o)
        return None if not np.isfinite(f) else f
    if isinstance(o, (np.bool_,)):
        return bool(o)
    if isinstance(o, (pd.Timestamp, _dt.datetime, _dt.date)):
        return o.isoformat()
    raise TypeError(type(o))


def write_prereg_once(path: Path, prereg: dict) -> dict:
    """Write the prereg if missing. If present, verify the frozen spec hash is unchanged (no post-hoc edits)."""
    spec_hash = short_hash({k: v for k, v in prereg.items() if k != "RegisteredUtc"})
    if path.exists():
        old = json.loads(path.read_text(encoding="utf-8"))
        if old.get("SpecHash") != spec_hash:
            raise SystemExit(f"prereg {path} exists with a different SpecHash ({old.get('SpecHash')} != {spec_hash}); "
                             "criteria must not change after registration")
        return old
    prereg = dict(prereg)
    prereg["RegisteredUtc"] = utc_now()
    prereg["SpecHash"] = spec_hash
    write_json(path, prereg)
    return prereg


# ----------------------------------------------------------------------------- session arrays
class SessionArrays:
    """Per-session numpy arrays for fast event studies."""

    def __init__(self, bars: pd.DataFrame, sessions: pd.DataFrame):
        self.by_id: dict[str, dict] = {}
        meta = sessions.set_index("session_id")
        for sid, g in bars.groupby("session_id", sort=False):
            m = meta.loc[sid]
            # full minute grid: position == minute index; missing minutes -> NaN prices, 0 volume
            L = int((m["end_utc"] - m["start_utc"]).total_seconds() // 60)
            pos = g["idx"].values

            def grid(col, fill=np.nan):
                a = np.full(L, fill, dtype=float)
                a[pos] = g[col].values.astype(float)
                return a

            t = m["start_utc"].tz_convert(None).to_datetime64() + np.arange(L).astype("timedelta64[m]")
            self.by_id[sid] = {
                "sid": sid, "session": m["session"], "day": m["day"],
                "split": "dev" if m["day"] < DEV_END else "test",
                "t": t.astype("datetime64[us]"), "idx": np.arange(L),
                "lm": LOCAL_START_MIN[m["session"]] + np.arange(L),
                "present": np.isin(np.arange(L), pos),
                "o": grid("open"), "h": grid("high"), "l": grid("low"), "c": grid("close"),
                "v": grid("fp_volume", 0.0), "va": grid("fp_ask_volume", 0.0),
                "vb": grid("fp_bid_volume", 0.0), "d": grid("fp_delta", 0.0), "n": grid("fp_trades", 0.0),
                "closeout_idx": int(((m["close_out_utc"] - m["start_utc"]).total_seconds() // 60) - 1),
            }
        self.order = list(sessions["session_id"])  # chronological

    def of(self, session: str) -> list[dict]:
        return [self.by_id[s] for s in self.order if s in self.by_id and self.by_id[s]["session"] == session]


# ----------------------------------------------------------------------------- execution sim (DATA_DICTIONARY fill model)
def simulate_trade(S: dict, entry_pos: int, long: bool, stop: float | None, target: float | None,
                   costs: Costs, target_r: float | None = None, stop_dist: float | None = None,
                   exit_pos: int | None = None) -> dict:
    """Market entry at open[entry_pos] +/- slippage. Either give absolute stop/target, or stop_dist (+target_r)
    relative to the fill. Stop first in ambiguous bars; close-out at close of closeout bar (or exit_pos)."""
    o, h, l, c = S["o"], S["h"], S["l"], S["c"]
    slip = costs.slip_ticks * costs.tick
    sgn = 1.0 if long else -1.0
    fill = o[entry_pos] + sgn * slip
    if stop_dist is not None:
        stop = fill - sgn * stop_dist
    if target_r is not None and stop is not None:
        target = fill + sgn * target_r * abs(fill - stop)
    last = min(S["closeout_idx"], len(o) - 1) if exit_pos is None else min(exit_pos, len(o) - 1)
    exit_px, reason, amb, xpos = None, None, 0, last
    for j in range(entry_pos, last + 1):
        hit_stop = hit_tgt = False
        if stop is not None:
            if long:
                if j > entry_pos and o[j] <= stop:
                    exit_px, reason, xpos = o[j] - slip, "StopLoss", j
                    break
                hit_stop = l[j] <= stop
            else:
                if j > entry_pos and o[j] >= stop:
                    exit_px, reason, xpos = o[j] + slip, "StopLoss", j
                    break
                hit_stop = h[j] >= stop
        if target is not None:
            if long:
                if j > entry_pos and o[j] >= target and not hit_stop:
                    exit_px, reason, xpos = o[j], "TakeProfit", j
                    break
                hit_tgt = h[j] >= target
            else:
                if j > entry_pos and o[j] <= target and not hit_stop:
                    exit_px, reason, xpos = o[j], "TakeProfit", j
                    break
                hit_tgt = l[j] <= target
        if hit_stop:
            exit_px, reason, xpos = stop - sgn * slip, "StopLoss", j
            amb = int(hit_tgt)
            break
        if hit_tgt:
            exit_px, reason, xpos = target, "TakeProfit", j
            break
    if exit_px is None:
        exit_px, reason, xpos = c[last] - sgn * slip, "SessionClose", last
    pts = (exit_px - fill) * sgn
    net = pts * costs.point_value - 2 * costs.fee_side_usd
    return {"fill": fill, "stop": stop, "target": target, "exit": exit_px, "reason": reason, "exit_pos": xpos,
            "net_usd": net, "pts": pts, "ambiguous": amb}
