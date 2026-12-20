"""Event studies with matched random controls (validation protocol §4.1).

Forward return for horizon h (in bars): from the OPEN of the bar after the event bar
(first executable price) to the CLOSE of bar event+h, signed by the event direction,
in price points. Windows never cross a session boundary (truncated -> excluded).
"""
from __future__ import annotations

import numpy as np
import pandas as pd

SEED = 4242


def forward_paths(bars: pd.DataFrame, pos: np.ndarray, side: np.ndarray, horizons: list[int]) -> pd.DataFrame:
    o = bars["open"].to_numpy(float); h = bars["high"].to_numpy(float)
    l = bars["low"].to_numpy(float); c = bars["close"].to_numpy(float)
    sess = bars["session"].to_numpy() if "session" in bars else np.zeros(len(bars))
    n = len(bars); rows = []
    for p, s in zip(pos, side):
        e = p + 1
        rec = {"pos": int(p), "side": int(s)}
        for H in horizons:
            j = p + H
            if e >= n or j >= n or sess[j] != sess[p] or sess[e] != sess[p]:
                rec[f"ret_{H}"] = np.nan; rec[f"mfe_{H}"] = np.nan; rec[f"mae_{H}"] = np.nan
                continue
            entry = o[e]
            rec[f"ret_{H}"] = (c[j] - entry) * s
            hh = h[e:j + 1].max(); ll = l[e:j + 1].min()
            rec[f"mfe_{H}"] = (hh - entry) if s > 0 else (entry - ll)
            rec[f"mae_{H}"] = (entry - ll) if s > 0 else (hh - entry)
        rows.append(rec)
    return pd.DataFrame(rows)


def event_study(bars: pd.DataFrame, event_pos, event_side, horizons: list[int], strata: np.ndarray | None = None,
                n_controls: int = 1000, seed: int = SEED, cost_pts: float = 0.0,
                eligible: np.ndarray | None = None) -> dict:
    """Compare event forward returns with matched random controls.

    strata: label per bar (e.g. time-of-day bucket x vol tercile); controls are drawn from bars
    with the same label as each event (with replacement), sign = event sign.
    eligible: optional boolean mask of bars allowed as controls (default: all non-event bars).
    cost_pts: round-trip cost in points; the criterion requires mean > 2*cost_pts.
    """
    event_pos = np.asarray(event_pos, int); event_side = np.asarray(event_side, int)
    ev = forward_paths(bars, event_pos, event_side, horizons)
    n = len(bars)
    if strata is None:
        strata = np.zeros(n, dtype=int)
    strata = np.asarray(strata)
    mask = np.ones(n, bool) if eligible is None else np.asarray(eligible, bool).copy()
    mask[event_pos] = False
    pools: dict = {}
    for lab in np.unique(strata[event_pos]):
        pools[lab] = np.flatnonzero(mask & (strata == lab))
    rng = np.random.default_rng(seed)
    out = {"n_events": int(len(event_pos)), "horizons": {}}
    # pre-compute control forward returns on pooled candidates once
    cand = np.unique(np.concatenate([v for v in pools.values() if len(v)])) if pools else np.array([], int)
    cf = forward_paths(bars, cand, np.ones(len(cand), int), horizons).set_index("pos") if len(cand) else None
    for H in horizons:
        col = f"ret_{H}"
        x = ev[col].dropna().to_numpy()
        res = {"n": int(len(x)), "mean": float(x.mean()) if len(x) else None,
               "median": float(np.median(x)) if len(x) else None,
               "hit": float((x > 0).mean()) if len(x) else None,
               "mfe_mean": float(ev[f"mfe_{H}"].mean()) if len(x) else None,
               "mae_mean": float(ev[f"mae_{H}"].mean()) if len(x) else None,
               "p05": float(np.quantile(x, 0.05)) if len(x) else None,
               "p95": float(np.quantile(x, 0.95)) if len(x) else None}
        if cf is not None and len(x):
            ok = ev[col].notna().to_numpy()
            pos_ok = event_pos[ok]; side_ok = event_side[ok]
            cmeans = np.empty(n_controls)
            cvals = cf[col]
            for r in range(n_controls):
                draws = []
                for p, s in zip(pos_ok, side_ok):
                    pool = pools.get(strata[p])
                    if pool is None or len(pool) == 0:
                        continue
                    q = pool[rng.integers(0, len(pool))]
                    v = cvals.get(q, np.nan)
                    if not np.isnan(v):
                        draws.append(v * s)
                cmeans[r] = np.mean(draws) if draws else np.nan
            cm = cmeans[~np.isnan(cmeans)]
            res["control_mean"] = float(cm.mean()) if len(cm) else None
            res["control_band95"] = [float(np.quantile(cm, 0.025)), float(np.quantile(cm, 0.975))] if len(cm) else None
            res["pct_rank"] = float((cm < res["mean"]).mean()) if len(cm) else None
            res["passes"] = bool(len(cm) and res["mean"] > np.quantile(cm, 0.975) and res["mean"] > 2 * cost_pts)
        out["horizons"][H] = res
    return out
