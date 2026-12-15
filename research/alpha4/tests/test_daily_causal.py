import sys
from pathlib import Path

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from experiments import daily_lab as L  # noqa: E402

FEATS = ["f", "atr_pct", "atr_pts", "prev_c", "gap", "prev_rth", "weekday", "vol_terc", "op"]


def synth(n=900, seed=7):
    rng = np.random.default_rng(seed)
    idx = pd.bdate_range("2010-01-04", periods=n)
    c = 100 * np.exp(np.cumsum(rng.normal(0, 0.01, n)))
    o = c * np.exp(rng.normal(0, 0.004, n))
    h = np.maximum(o, c) * (1 + np.abs(rng.normal(0, 0.005, n)))
    l = np.minimum(o, c) * (1 - np.abs(rng.normal(0, 0.005, n)))
    q = pd.DataFrame({"Open": o, "High": h, "Low": l, "Close": c}, index=idx)
    nd = pd.DataFrame({"Close": c * 40 * (1 + rng.normal(0, 0.0005, n))}, index=idx)
    v = pd.DataFrame({"Close": 20 + rng.normal(0, 2, n).cumsum() * 0.1}, index=idx)
    return q, nd, v


def test_daily_features_are_causal():
    q, nd, v = synth()
    full = L.frame_from(q, nd, v)
    rng = np.random.default_rng(1)
    for cut in (300, 500, 800):
        t = q.index[cut]
        trunc = L.frame_from(q[q.index <= t], nd[nd.index <= t], v[v.index <= t])
        q2 = q.copy(); q2.loc[q2.index > t, ["Open", "High", "Low", "Close"]] *= rng.uniform(0.5, 1.5, (int((q2.index > t).sum()), 1))
        scr = L.frame_from(q2, nd, v)
        a = full.loc[full.index <= t, FEATS]
        for other in (trunc, scr):
            b = other.loc[other.index <= t, FEATS]
            pd.testing.assert_frame_equal(a, b)
