"""Automated look-ahead test (validation protocol §4.5).

signal_fn(bars) -> iterable of (time, side, ...) tuples or a DataFrame with a `time` column.
For several cut points t we (a) truncate all data after t and (b) replace data after t with
scrambled prices. Every signal with time <= t must be identical in all three runs.
Any difference => the model uses future information and is INVALID.
"""
from __future__ import annotations

import numpy as np
import pandas as pd


def _norm(sigs) -> pd.DataFrame:
    if isinstance(sigs, pd.DataFrame):
        df = sigs.copy()
    else:
        rows = []
        for s in sigs:
            if hasattr(s, "time"):
                rows.append({"time": s.time, "side": s.side, "stop": round(float(s.stop), 6),
                             "target": None if s.target is None else round(float(s.target), 6)})
            else:
                rows.append(dict(zip(["time", "side", "stop", "target"], s)))
        df = pd.DataFrame(rows)
    if len(df) == 0:
        return pd.DataFrame(columns=["time"])
    return df.sort_values("time").reset_index(drop=True)


def _scramble_after(bars: pd.DataFrame, t, rng) -> pd.DataFrame:
    b = bars.copy()
    m = b.index > t
    k = int(m.sum())
    if k == 0:
        return b
    base = float(b.loc[~m, "close"].iloc[-1]) if (~m).any() else 100.0
    steps = rng.normal(0, max(1e-6, float(bars["close"].diff().std() or 1.0)) * 3, size=k).cumsum()
    close = base + steps
    openp = np.r_[base, close[:-1]]
    hi = np.maximum(openp, close) + np.abs(rng.normal(0, 1, k))
    lo = np.minimum(openp, close) - np.abs(rng.normal(0, 1, k))
    b.loc[m, "open"] = openp; b.loc[m, "close"] = close
    b.loc[m, "high"] = hi; b.loc[m, "low"] = lo
    if "volume" in b:
        b.loc[m, "volume"] = rng.integers(1, 10_000, size=k)
    return b


def check(signal_fn, bars: pd.DataFrame, n_cuts: int = 8, seed: int = 4242) -> dict:
    rng = np.random.default_rng(seed)
    full = _norm(signal_fn(bars))
    idx = bars.index
    cuts = [idx[int(q * (len(idx) - 1))] for q in np.linspace(0.2, 0.9, n_cuts)]
    problems = []
    for t in cuts:
        ref = full[full["time"] <= t].reset_index(drop=True) if len(full) else full
        trunc = _norm(signal_fn(bars[bars.index <= t]))
        trunc = trunc[trunc["time"] <= t].reset_index(drop=True) if len(trunc) else trunc
        scr = _norm(signal_fn(_scramble_after(bars, t, rng)))
        scr = scr[scr["time"] <= t].reset_index(drop=True) if len(scr) else scr
        for name, other in (("truncated", trunc), ("scrambled", scr)):
            same = len(ref) == len(other) and (len(ref) == 0 or ref.astype(str).equals(other.astype(str)))
            if not same:
                problems.append({"cut": str(t), "variant": name, "n_ref": len(ref), "n_other": len(other)})
    return {"causal": not problems, "cuts": len(cuts), "signals": int(len(full)), "problems": problems[:10]}
