"""Causality for Charge 3 signal builders (H4-N02..N05 intraday, H4-E04 value-area edge): truncating day X after minute M
(and dropping all later days) must not change any event entered at or before M on day X or on an earlier day."""
import sys
from pathlib import Path

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
sys.path.insert(0, str(Path(__file__).resolve().parent))
from experiments import charge3_n as N  # noqa: E402
from experiments import charge3_e04 as E4  # noqa: E402
from test_charge2_causal import _synthetic, _truncate  # noqa: E402


def test_n02_to_n05_causal():
    days, dl = _synthetic()
    j, M = 45, 14 * 60
    d2, dl2 = _truncate(days, dl, j, M)
    X = dl[j]
    keep = lambda evs: [(e[0], e[1], e[3], e[4]) for e in evs if e[0] < X or (e[0] == X and e[3] <= M)]
    fh = {x: N.first_hour(days, x) for x in dl}
    fh2 = {x: N.first_hour(d2, x) for x in dl2}
    pairs = [
        (N.n02(days, dl, "3h"), N.n02(d2, dl2, "3h")),
        (N.n03(days, dl, fh, 0.5, 12 * 60), N.n03(d2, dl2, fh2, 0.5, 12 * 60)),
        (N.n04(days, dl, fh, 0.0, 12 * 60), N.n04(d2, dl2, fh2, 0.0, 12 * 60)),
        (N.n05(days, dl, 10), N.n05(d2, dl2, 10)),
    ]
    for full, trunc in pairs:
        a, b = keep(full), keep(trunc)
        assert [e[:3] for e in a] == [e[:3] for e in b]
        assert len(a) > 0


def test_n01_fixed_clock():
    days, dl = _synthetic(n_days=5)
    ev = N.n01(days, dl, 3 * 60 + 30)
    assert all(e[1] == 1 and e[3] == 120 and e[4] == 210 for e in ev)


def _session(seed=3, n=150):
    rng = np.random.default_rng(seed)
    idx = pd.date_range("2026-03-02 14:30", periods=n, freq="1min", tz="UTC")
    c = 20000 + np.cumsum(rng.normal(0, 6, n))
    o = np.r_[c[0], c[:-1]]
    b = pd.DataFrame({"open": o, "high": np.maximum(o, c) + 1, "low": np.minimum(o, c) - 1, "close": c, "volume": 1.0}, index=idx)
    return {"bars": b}


def test_e04_signal_uses_only_closed_bars():
    found = 0
    for seed in range(40):
        s = _session(seed)
        b = s["bars"]
        vah, val = float(b.close.iloc[:30].quantile(0.7)), float(b.close.iloc[:30].quantile(0.3))
        poc = (vah + val) / 2
        sig = E4.signal(s, vah, poc, val)
        if sig is None:
            continue
        found += 1
        k = b.index.get_loc(sig["decided"])
        # bars from the decision bar on must not matter: replace them with noise, keep the decision bar's timestamp
        t = b.copy()
        t.iloc[k:, :4] = t.iloc[k:, :4] * 0 + 1.0
        sig2 = E4.signal({"bars": t}, vah, poc, val)
        assert sig2 is not None and sig2["decided"] == sig["decided"] and sig2["long"] == sig["long"] and sig2["stop"] == sig["stop"]
    assert found > 5
