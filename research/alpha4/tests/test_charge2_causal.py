"""Causality for Charge 2 signals: removing everything after minute M of day X (and all later days)
must not change any event whose entry is at or before M on day X or on an earlier day."""
import copy, sys
from pathlib import Path
import numpy as np
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from experiments import charge2_run as C


def _synthetic(n_days=60, seed=1):
    rng = np.random.default_rng(seed)
    import datetime as dt
    days, dl = {}, []
    d0 = dt.date(2023, 1, 2)
    p = 12000.0
    for i in range(n_days):
        day = d0 + dt.timedelta(days=i)
        et_o, et_l, et_h, utc_o = {}, {}, {}, {}
        for m in range(0, 24 * 60):
            p *= float(np.exp(rng.normal(0, 4e-4)))
            et_o[m] = p; et_l[m] = p - 1; et_h[m] = p + 1
        for m in range(8 * 60, 11 * 60 + 1):
            utc_o[m] = et_o[m - 300]
        days[day] = {"et_o": et_o, "et_l": et_l, "et_h": et_h, "utc_o": utc_o, "close": p, "wd": day.weekday(), "terc": 1}
        dl.append(day)
    return days, dl


def _truncate(days, dl, j, M):
    d2 = {x: copy.deepcopy(days[x]) for x in dl[: j + 1]}
    X = dl[j]
    for key in ("et_o", "et_l", "et_h"):
        d2[X][key] = {m: v for m, v in d2[X][key].items() if m <= M}
    d2[X]["utc_o"] = {m: v for m, v in d2[X]["utc_o"].items() if m - 300 <= M}
    return d2, dl[: j + 1]


def test_c02_c03_c01_causal():
    days, dl = _synthetic()
    j, M = 45, 12 * 60
    d2, dl2 = _truncate(days, dl, j, M)
    X = dl[j]
    keep = lambda evs, lim_day: [e for e in evs if e[0] < X or (e[0] == X and e[3] <= M)]
    for full, trunc in (
        (C.c03_events(days, dl, 2.0, 15), C.c03_events(d2, dl2, 2.0, 15)),
        (C.c02_events(days, dl, 5, 0.0, 11 * 60), C.c02_events(d2, dl2, 5, 0.0, 11 * 60)),
        (C.c01_events(days, dl, 0.0, "utc"), C.c01_events(d2, dl2, 0.0, "utc")),
    ):
        a = keep(full, X); b = keep(trunc, X)
        assert [(e[0], e[1], e[3]) for e in a] == [(e[0], e[1], e[3]) for e in b]
        assert len(a) > 0
