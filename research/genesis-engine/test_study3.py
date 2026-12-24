"""Studie 3: Kausalitaet und Bausteine. Start: python -m unittest test_study3"""
import math
import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study3 as s3  # noqa: E402

DAY = "2022-03-01"          # REGULAR, Winterzeit


def synth(day=DAY, seed=1, n=80000, bursts=True):
    start, end = s3.s2.session_bounds(day)
    rng = np.random.default_rng(seed)
    t = np.sort(rng.integers(start + 10 ** 9, end - 10 ** 9, size=n)).astype(np.int64)
    a = rng.choice(np.array([-1, 1], dtype=np.int8), size=n)
    v = rng.integers(1, 5, size=n).astype(np.int32)
    steps = rng.choice(np.array([-1, 0, 0, 1]), size=n)
    if bursts:                                     # Trendphasen: grosse Fensterbewegungen
        for k in rng.integers(2000, n - 4000, size=10):
            steps[k:k + 1500] = rng.choice([-1, 1]) * rng.choice([0, 1], size=1500, p=[0.6, 0.4])
    p = (60000 + np.cumsum(steps)).astype(np.int32)
    return p, v, a, t


def warm_hist(days=45):
    h = s3.History()
    for i in range(days):
        p, v, a, t = synth(seed=100 + i)
        h.update(s3.window_feats(DAY, p, v, a, t))
    return h


class Study3Tests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.hist = warm_hist()
        cls.thr = cls.hist.thresholds()

    def test_nhat_poisson_near_zero_and_clustered_positive(self):
        rng = np.random.default_rng(5)
        pois = rng.poisson(5.0, size=180)
        self.assertLess(s3.nhat_from_counts(pois), 0.15)
        clus = np.where(rng.random(180) < 0.1, rng.poisson(40, 180), rng.poisson(1, 180))
        self.assertGreater(s3.nhat_from_counts(clus), 0.5)
        self.assertTrue(math.isnan(s3.nhat_from_counts(np.zeros(180, dtype=int))))   # zu wenige Ereignisse

    def test_window_features_basic(self):
        start, _ = s3.s2.session_bounds(DAY)
        W = s3.WIN_NS
        t = np.array([start + 1, start + 2, start + W - 1, start + W + 5], dtype=np.int64)
        p = np.array([10, 12, 7, 20], dtype=np.int32); v = np.array([1, 2, 3, 4], dtype=np.int32)
        a = np.array([1, -1, 1, 1], dtype=np.int8)
        f = s3.window_feats(DAY, p, v, a, t)
        self.assertEqual(f["r"][0], -3); self.assertEqual(f["hi"][0], 12); self.assertEqual(f["lo"][0], 7)
        self.assertEqual(f["S"][0], 2.0); self.assertEqual(f["N"][0], 3); self.assertEqual(f["N"][1], 1)
        self.assertFalse(f["valid"][0])                          # < 100 Trades
        self.assertEqual(int(f["bucket"][0]), 36)                # 18:00 ET
        self.assertEqual(int(f["wend"][0]), start + W)

    def test_aggressor_events_collapse_same_ms_same_side(self):
        start, _ = s3.s2.session_bounds(DAY)
        # 3 Trades in derselben ms und Seite = 1 Ereignis; andere Seite = neues Ereignis
        t = np.array([start + 5_000_000] * 3 + [start + 5_000_000, start + 6_000_000], dtype=np.int64)
        a = np.array([1, 1, 1, -1, -1], dtype=np.int8)
        ms = t // 1_000_000
        newev = np.r_[True, (ms[1:] != ms[:-1]) | (a[1:] != a[:-1])]
        self.assertEqual(int(newev.sum()), 3)

    def test_classify(self):
        thr = {"qr80": 20.0, "qr90": 30.0, "qn80": 0.6, "qn50": 0.4, "beta": 0.01, "qD90": 26.0}
        f = {"r": np.array([25.0, -35.0, 5.0, 25.0]), "S": np.array([0.0, -500.0, 0.0, 0.0]), "nhat": np.array([0.7, 0.3, 0.9, 0.5])}
        self.assertEqual(s3.classify(f, 0, thr), {"G11/HIGH": (-1, 25.0)})
        c1 = s3.classify(f, 1, thr)                              # r=-35, D=-35+5=-30
        self.assertEqual(c1["G11/LOW"], (1, -35.0)); self.assertEqual(c1["G20/RAW"], (1, -35.0)); self.assertEqual(c1["G20/RES"][0], 1)
        self.assertEqual(s3.classify(f, 2, thr), {})             # zu kleine Bewegung
        self.assertEqual(s3.classify(f, 3, thr), {})             # mittlere Endogenitaet
        # Fluss deckt Bewegung: kein Residuum
        g = {"r": np.array([40.0]), "S": np.array([4000.0]), "nhat": np.array([0.5])}
        self.assertNotIn("G20/RES", s3.classify(g, 0, thr))

    def test_events_prefix_causal(self):
        p, v, a, t = synth(seed=7)
        f = s3.window_feats(DAY, p, v, a, t)
        full = s3.events(DAY, t, f, self.thr)
        self.assertGreater(len(full), 0)
        start, _ = s3.s2.session_bounds(DAY)
        for frac in (0.3, 0.55, 0.8):
            cut = int(start + frac * (t[-1] - start))
            k = int(np.searchsorted(t, cut, "left"))
            fp = s3.window_feats(DAY, p[:k], v[:k], a[:k], t[:k])
            pre = s3.events(DAY, t[:k], fp, self.thr)
            self.assertEqual([e for e in full if e["i"] < k], pre, f"Praefix {frac}")
        for e in full:                                           # Entscheidung erst am ersten Trade >= Fensterende
            self.assertGreaterEqual(int(t[e["i"]]), e["wend"])
            self.assertLess(int(t[e["i"] - 1]), e["wend"])

    def test_signal_geometry(self):
        p, v, a, t = synth(seed=7)
        f = s3.window_feats(DAY, p, v, a, t)
        for e in s3.events(DAY, t, f, self.thr):
            c = int(f["c"][e["w"]])
            for name, x in e["var"].items():
                self.assertIn(x["side"], (-1, 1))
                self.assertGreaterEqual(x["side"] * (c - x["stop"]), s3.MIN_STOP)
                self.assertGreaterEqual(x["tgt"], s3.MIN_TARGET)
                if name != "G20/RES":
                    self.assertEqual(x["side"], -int(np.sign(e["r"])))

    def test_history_uses_only_updates(self):
        h = s3.History()
        self.assertEqual(h.thresholds(), {})
        p, v, a, t = synth(seed=3)
        f = s3.window_feats(DAY, p, v, a, t)
        for _ in range(s3.HIST_MIN - 1):
            h.update(f)
        self.assertEqual(h.thresholds(), {})                     # < 40 Vortage je Bucket
        h.update(f)
        self.assertGreater(len(h.thresholds()), 0)

    def test_run_day_and_control(self):
        p, v, a, t = synth(seed=7)
        f = s3.window_feats(DAY, p, v, a, t)
        ev = s3.events(DAY, t, f, self.thr)
        out = s3.run_day(DAY, p, t, ev, s3.p1._cost())
        for var in s3.VARIANTS:
            self.assertEqual(sorted(out[var]["CTRL"]), s3.SEEDS)
            for r in out[var]["M0"]:
                self.assertLessEqual(r[6] - r[5], s3.HOLD_MS * 10 ** 6 + 60 * 10 ** 9)


if __name__ == "__main__":
    unittest.main()
