"""Studie 2: Kausalitaet und Bausteine. Start: python -m unittest test_study2"""
import math
import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study2 as s2  # noqa: E402

DAY = "2022-03-01"          # REGULAR, Winterzeit (ET = UTC-5)


def synth(day=DAY, seed=1, shocks=True):
    start, end = s2.session_bounds(day)
    rng = np.random.default_rng(seed)
    n = 60000
    t = np.sort(rng.integers(start + 10 ** 9, end - 10 ** 9, size=n)).astype(np.int64)
    a = rng.choice(np.array([-1, 1], dtype=np.int8), size=n)
    v = rng.integers(1, 5, size=n).astype(np.int32)
    steps = rng.choice(np.array([-1, 0, 0, 1]), size=n)
    if shocks:                                     # einige Extremminuten: Sprung ohne/mit passendem Fluss
        for k in rng.integers(1000, n - 1000, size=12):
            steps[k:k + 40] = rng.choice([-3, 3])
            a[k:k + 40] = rng.choice([-1, 1])
    p = (60000 + np.cumsum(steps)).astype(np.int32)
    return p, v, a, t


def warm_hist(days=45):
    h = s2.G05History()
    for i in range(days):
        p, v, a, t = synth(seed=100 + i)
        start, _ = s2.session_bounds(DAY)
        bars = s2.minute_bars(p, v, a, t, start); bk = s2.buckets(bars["m"], start)
        vm = h.vol_mean()
        z = np.array([bars["S"][k] / vm[int(b)] if vm.get(int(b)) else np.nan for k, b in enumerate(bk)])
        h.update(bars, bk, z)
    return h


class Study2Tests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.hist = warm_hist()

    def test_minute_bars(self):
        start, _ = s2.session_bounds(DAY)
        M = s2.MIN_NS
        t = np.array([start + 1, start + 2, start + M + 5, start + 3 * M + 1, start + 3 * M + 9], dtype=np.int64)
        p = np.array([10, 12, 11, 20, 18], dtype=np.int32); v = np.array([1, 2, 3, 4, 5], dtype=np.int32)
        a = np.array([1, -1, 1, 1, -1], dtype=np.int8)
        b = s2.minute_bars(p, v, a, t, start)
        self.assertEqual(b["m"].tolist(), [0, 1, 3])
        self.assertEqual(b["close"].tolist(), [12, 11, 18])
        self.assertEqual(b["high"].tolist(), [12, 11, 20]); self.assertEqual(b["low"].tolist(), [10, 11, 18])
        self.assertEqual(b["S"].tolist(), [-1.0, 3.0, -1.0])
        self.assertTrue(math.isnan(b["r"][0])); self.assertEqual(b["r"][1], -1.0)
        self.assertTrue(math.isnan(b["r"][2]))                     # Minute 2 ohne Trades -> keine Rendite

    def test_bucket_et(self):
        start, _ = s2.session_bounds(DAY)                         # 18:00 ET Vortag = Bucket 36
        o = s2.et_time_ns(DAY, 9, 30)
        m = np.array([0, (o - start) // s2.MIN_NS], dtype=np.int64)
        self.assertEqual(s2.buckets(m, start).tolist(), [36, 19])

    def test_classify(self):
        thr = (20.0, 0.5, 2.0)
        self.assertIsNone(s2.classify(10, -3, thr))                # zu klein
        self.assertEqual(s2.classify(25, -1, thr), "OVR")          # Fluss gegen Bewegung
        self.assertEqual(s2.classify(25, 0.2, thr), "OVR")         # schwacher Fluss
        self.assertEqual(s2.classify(-25, -2.5, thr), "INV")       # starker Fluss in Bewegungsrichtung
        self.assertEqual(s2.classify(25, 1.0, thr), "MID")
        self.assertIsNone(s2.classify(5, -3, (4.0, 0.5, 2.0)))      # Mindestgroesse 8 Ticks

    def test_events_prefix_causal(self):
        p, v, a, t = synth(seed=7)
        full, *_ = s2.g05_events(DAY, p, v, a, t, self.hist, trade=True)
        self.assertGreater(len(full), 0)
        start, _ = s2.session_bounds(DAY)
        for frac in (0.3, 0.55, 0.8):
            cut = int(start + frac * (t[-1] - start))
            k = int(np.searchsorted(t, cut, "left"))
            pre, *_ = s2.g05_events(DAY, p[:k], v[:k], a[:k], t[:k], self.hist, trade=True)
            self.assertEqual([e for e in full if e["i"] < k], pre, f"Praefix {frac}")
        for e in full:                                              # Entscheidung erst nach Minutenende
            self.assertGreaterEqual(int(t[e["i"]]), e["mend"])
            self.assertLess(int(t[e["i"] - 1]), e["mend"])

    def test_signal_geometry(self):
        p, v, a, t = synth(seed=7)
        ev, *_ = s2.g05_events(DAY, p, v, a, t, self.hist, trade=True)
        for e in ev:
            self.assertEqual(e["side"], -int(np.sign(e["r"])))
            c = int(p[e["i"] - 1])
            self.assertGreaterEqual(e["side"] * (c - e["stop"]), s2.MIN_STOP)   # Stop auf richtiger Seite, >= 8 Ticks
            self.assertGreaterEqual(e["tgt"], s2.MIN_TARGET)

    def test_run_day_and_control(self):
        p, v, a, t = synth(seed=7)
        ev, *_ = s2.g05_events(DAY, p, v, a, t, self.hist, trade=True)
        cost = s2.p1._cost()
        out = s2.run_g05_day(DAY, p, t, ev, cost)
        for var in s2.G05_VARIANTS:
            self.assertEqual(sorted(out[var]["CTRL"]), s2.SEEDS)
            for r in out[var]["M0"]:
                self.assertLessEqual(r[6] - r[5], s2.HOLD_MS * 10 ** 6 + 60 * 10 ** 9)

    def test_g08_event_uses_only_past(self):
        days = [f"2022-01-{d:02d}" for d in range(1, 32)] + [f"2022-02-{d:02d}" for d in range(1, 29)]
        daily = []
        rng = np.random.default_rng(3)
        for d in days[:-1]:
            o = 60000; c = o + int(rng.integers(-50, 50))
            daily.append((d, {"open": o, "close": c, "high": max(o, c) + 20, "low": min(o, c) - 20, "oi": float(rng.normal(0, 0.05))}))
        daily[-1] = (daily[-1][0], {"open": 60000, "close": 59000, "high": 60010, "low": 58990, "oi": -0.9})
        ev = s2.g08_event(days[-1], daily, {"i_open": 0}, days)
        self.assertIsNotNone(ev); self.assertEqual(ev["side"], 1)
        self.assertIsNone(s2.g08_event(days[-1], daily[:-1], {"i_open": 0}, days))   # Vortag fehlt -> kein Ereignis

    def test_newey_west_matches_ols_coefficients(self):
        rng = np.random.default_rng(1)
        X = np.c_[np.ones(300), rng.normal(size=300), rng.normal(size=300)]
        y = X @ np.array([0.1, -0.5, 2.0]) + rng.normal(size=300)
        b, se = s2.newey_west_ols(y, X)
        self.assertTrue(np.allclose(b, np.linalg.lstsq(X, y, rcond=None)[0]))
        self.assertTrue(np.all(se > 0))


if __name__ == "__main__":
    unittest.main()
