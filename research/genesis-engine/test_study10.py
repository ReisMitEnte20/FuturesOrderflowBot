"""Tests Studie 10 (Kombinationsmodell, Walk-Forward): Kausalitaet, Label, Historie, Zeitplan/Embargo, Isolation, Logit, Regel,
Kontrollen, Mutationsprobe. Nur synthetische Daten - kein Marktdatenzugriff."""
from __future__ import annotations

import os
import sys
import unittest
from datetime import date, timedelta

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import batch1m as bm  # noqa: E402
import study10 as s10  # noqa: E402
from test_batch1m import DAY, FEE, TV, flat_bars, synth_day  # noqa: E402

MIN = bm.MIN_NS


def hist21():
    h = bm.Hist()
    for sd in range(20, 41):
        h.add(s10.day_update(synth_day(sd)))
    return h


def check_prefix_causal():
    dv = synth_day(5); h = hist21(); n_ok = 0
    for i in range(len(s10.SLOTS)):
        x = s10.slot_features(dv, h, i)
        if x is None:
            continue
        n_ok += 1
        assert x.shape == (len(s10.FEATS),) and np.all(np.isfinite(x))
        k = dv.k(s10._slot_T(DAY, i))
        cut = {c: np.asarray(v)[:k] for c, v in dv.b.items()}
        alt = {c: np.asarray(v).copy() for c, v in dv.b.items()}
        for c in ("o", "h", "l", "c", "vwap"):
            alt[c][k:] = alt[c][k:] + 777
        for c in ("buy_vol", "big_buy_vol", "n"):
            alt[c][k:] = alt[c][k:] * 7 + 3
        for b2 in (cut, alt):
            x2 = s10.slot_features(bm.Day(DAY, b2), h, i)
            assert x2 is not None and np.array_equal(x, x2), (i, x, x2)
    assert n_ok == len(s10.SLOTS), n_ok


def check_label():
    b = flat_bars(DAY); dv = bm.Day(DAY, b)
    T = bm.et_ns(DAY, 11, 0); k = dv.k(T); ke = dv.k(T + 30 * MIN)
    b["o"][k] = 1000; b["o"][ke] = 1012; b["o"][k + 1:ke] = 5000             # nur Einstiegs-/Ausstiegs-Eroeffnung zaehlen
    assert s10.slot_label(bm.Day(DAY, b), 2) == 12
    h = hist21()
    rows = s10.day_samples(bm.Day(DAY, b), h)
    assert [r["r"] for r in rows if r["slot"] == 2] == [12]


def check_history_only():
    """collect: jeder Tag sieht genau die Historie der Vortage; die ersten WARM Tage liefern keine Stichprobe."""
    dvs = [(None, synth_day(sd, scale=1 + (sd % 3))) for sd in range(50, 75)]
    rows = s10.collect(dvs)
    assert len(rows) == (len(dvs) - s10.WARM) * len(s10.SLOTS), len(rows)
    h = bm.Hist()
    for _, dv in dvs[:22]:
        h.add(s10.day_update(dv))
    ref = s10.day_samples(dvs[22][1], h); got = rows[2 * 11:3 * 11]
    assert len(ref) == 11 and all(np.array_equal(x["x"], y["x"]) and x["r"] == y["r"] for x, y in zip(ref, got))


def bdays(a: str, b: str) -> list[str]:
    d, e, out = date.fromisoformat(a), date.fromisoformat(b), []
    while d <= e:
        if d.weekday() < 5:
            out.append(d.isoformat())
        d += timedelta(days=1)
    return out


def check_schedule():
    days = bdays("2021-02-01", "2024-06-28")
    bl = s10.schedule(days)
    assert bl[0]["start"] >= (date(2021, 2, 1) + timedelta(days=365)).isoformat() and bl[0]["start"] < "2022-02-03"
    seen = []
    for b in bl[1:]:
        assert b["start"][5:7] in ("01", "04", "07", "10") and b["start"][8:] <= "05", b["start"]
    for b in bl:
        j = days.index(b["start"])
        assert not set(b["train"]) & set(b["test"])
        assert max(b["train"]) < days[j - 1], (b["start"], max(b["train"]))   # Embargo: Vortag des Blocks fehlt im Training
        assert b["train"] == days[:j - s10.EMBARGO]
        seen += b["test"]
    assert seen == days[days.index(bl[0]["start"]):] and len(bl) == 10


def synth_S(seed=0, strong=True):
    rng = np.random.default_rng(seed); days = bdays("2021-02-01", "2022-12-30")
    n = len(days) * 11
    X = rng.normal(size=(n, len(s10.FEATS)))
    z = 2.0 * X[:, 0] - 1.0 * X[:, 3] if strong else np.zeros(n)
    r = np.where(rng.random(n) < 1 / (1 + np.exp(-z)), 1, -1) * rng.integers(1, 40, n)
    return {"day": np.repeat(np.array(days), 11), "slot": np.tile(np.arange(11), len(days)), "X": X, "r": r.astype(float),
            "V": np.full(n, 15.0)}


def check_walk_forward_isolation():
    S = synth_S(); p, em, models = s10.walk_forward(S)
    blocks = s10.schedule(sorted(set(S["day"].tolist())))
    pre = S["day"] < blocks[0]["start"]
    assert np.all(np.isnan(p[pre])) and not np.any(np.isnan(p[~pre]))
    y = S["r"][~pre] > 0
    assert np.mean((p[~pre] >= 0.5) == y) > 0.7                                # Modell lernt das eingebaute Signal
    b2 = blocks[2]; te = np.isin(S["day"], b2["test"]); prior = S["day"] < b2["start"]
    S2 = {k: v.copy() for k, v in S.items()}; S2["r"][te] = -S2["r"][te] * 3  # Labels des Testblocks veraendern
    emb = [d for d in sorted(set(S["day"].tolist())) if b2["train"][-1] < d < b2["start"]]
    assert len(emb) == s10.EMBARGO or s10.EMBARGO == 0
    S2["r"][np.isin(S["day"], emb)] *= -1                                      # Embargo-Tag (darf nicht ins Training)
    p2, _, _ = s10.walk_forward(S2)
    assert np.allclose(p[te | prior], p2[te | prior], equal_nan=True)         # Testblock + frueher: unberuehrt
    S3 = {k: v.copy() for k, v in S.items()}; i0 = np.flatnonzero(te)[0]
    S3["X"][np.flatnonzero(te)[1:]] += 50.0                                   # andere Testmerkmale (Skalierung nur aus Training)
    p3, _, _ = s10.walk_forward(S3)
    assert abs(p3[i0] - p[i0]) < 1e-12
    pp, _, _ = s10.walk_forward(S, perm_seed=3); pq, _, _ = s10.walk_forward(S, perm_seed=3)
    assert np.array_equal(pp, pq, equal_nan=True) and abs(np.mean((pp[~pre] >= 0.5) == y) - 0.5) < 0.08
    assert np.all(em[~pre] >= 0) and models[0]["trainEnd"] < blocks[0]["start"]


def check_fit_logit():
    rng = np.random.default_rng(1); X = rng.normal(size=(2000, 4)) * [1, 5, 0.1, 2] + [0, 3, 0, -1]
    y = (rng.random(2000) < 1 / (1 + np.exp(-(X[:, 0] - 0.4 * X[:, 1])))).astype(float)
    m = s10.fit_logit(X, y, C=1.0)
    Z = np.hstack([np.ones((2000, 1)), (X - m["mu"]) / m["sd"]]); pr = s10.predict(m, X)
    g = Z.T @ (pr - y) + np.r_[0.0, m["w"][1:] / 1.0]
    assert np.max(np.abs(g)) < 1e-6 and m["w"][1] > 0 and m["w"][2] < 0
    m2 = s10.fit_logit(X, y, C=1e-4)
    assert np.sum(np.abs(m2["w"][1:])) < 0.2 * np.sum(np.abs(m["w"][1:]))


def check_day_signals():
    thr = s10.K_COST * s10.c_rt_ticks(TV, FEE)
    T0 = bm.et_ns(DAY, 10, 0); flat = bm.flat_ns(DAY)
    rows = [{"idx": j, "T": T0 + j * 30 * MIN, "cat": 40} for j in range(6)]
    p = np.array([0.60, 0.57, 0.40, 0.70, 0.30, 0.90]); em = np.array([thr + 1, 99, thr - 0.1, thr + 5, thr + 5, thr + 5])
    sg = s10.day_signals(rows, p, em, flat, TV, FEE)
    assert [(s["T"], s["side"]) for s in sg] == [(T0, 1), (T0 + 90 * MIN, 1), (T0 + 120 * MIN, -1)], sg
    assert all(s["exit"] == s["T"] + 30 * MIN and s["dist"] == 40 for s in sg)


def check_controls():
    dv = synth_day(8); T0 = bm.et_ns(DAY, 10, 0)
    sg = [{"T": T0 + j * 30 * MIN, "side": (-1) ** j, "dist": 40, "exit": T0 + (j + 1) * 30 * MIN} for j in range(3)]
    tr = s10.simulate_all(dv, sg, 1, TV, FEE)
    assert len(tr) == 3
    c = s10.controls(dv, tr, TV, FEE)
    assert set(c["dir"]) == set(s10.SEEDS) and set(c["time"]) == set(s10.SEEDS)


CHECKS = (check_prefix_causal, check_label, check_history_only, check_schedule, check_walk_forward_isolation, check_fit_logit,
          check_day_signals, check_controls)


class Study10Tests(unittest.TestCase):
    def test_prefix_causal(self): check_prefix_causal()
    def test_label(self): check_label()
    def test_history_only(self): check_history_only()
    def test_schedule(self): check_schedule()
    def test_walk_forward_isolation(self): check_walk_forward_isolation()
    def test_fit_logit(self): check_fit_logit()
    def test_day_signals(self): check_day_signals()
    def test_controls(self): check_controls()

    def test_mutants_detected(self):
        orig = {"px": bm.Day.px, "sf": s10.slot_features, "sched": s10.schedule, "emb": s10.EMBARGO, "collect": s10.collect}

        def px_look(self, T):
            k = self.k(T)
            return int(self.b["c"][min(k, self.n - 1)]) if self.n else None

        def sf_close(dv, hist, i):                                            # Label-Leck ueber den Tagesschluss
            x = orig["sf"](dv, hist, i)
            if x is not None:
                x = x.copy(); x[-1] = (int(dv.b["c"][-1]) - dv.px(s10._slot_T(dv.day, i))) / hist.rmean("SD30")
            return x

        def sched_test(days):                                                 # Training auf dem Testblock
            return [dict(b, train=sorted(set(b["train"]) | set(b["test"]))) for b in orig["sched"](days)]

        def collect_leak(day_dvs):
            rows = []; hist = bm.Hist()
            for _, dv in day_dvs:
                hist.add(s10.day_update(dv)); rows.extend(s10.day_samples(dv, hist))
            return rows

        mutants = {"lookahead": ("px", px_look), "labelLeakClose": ("sf", sf_close), "trainOnTest": ("sched", sched_test),
                   "noEmbargo": ("emb", 0), "histLeak": ("collect", collect_leak)}
        detected = {}
        for name, (what, fn) in mutants.items():
            if what == "px":
                bm.Day.px = fn
            elif what == "sf":
                s10.slot_features = fn
            elif what == "sched":
                s10.schedule = fn
            elif what == "emb":
                s10.EMBARGO = fn
            else:
                s10.collect = fn
            caught = False
            try:
                for c in CHECKS:
                    try:
                        c()
                    except (AssertionError, IndexError, TypeError, KeyError, ValueError):
                        caught = True; break
            finally:
                bm.Day.px = orig["px"]; s10.slot_features = orig["sf"]; s10.schedule = orig["sched"]; s10.EMBARGO = orig["emb"]
                s10.collect = orig["collect"]
            detected[name] = caught
        self.assertTrue(all(detected.values()), detected)


if __name__ == "__main__":
    unittest.main()
