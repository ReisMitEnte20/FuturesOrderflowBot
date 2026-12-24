"""Studie 5: Merkmale, Kausalitaet, Ereignisregeln. Start: python -m unittest test_study5"""
import math
import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study5 as s5  # noqa: E402

DAY = "2022-03-01"
NS, MIN = s5.NS, s5.MIN_NS


def synth(day=DAY, seed=1, n=150000, drift=0.0):
    start, end = s5.s2.session_bounds(day)
    rng = np.random.default_rng(seed)
    t = np.sort(rng.integers(start + NS, end - NS, size=n)).astype(np.int64)
    a = rng.choice(np.array([-1, 1], dtype=np.int8), size=n)
    v = rng.integers(1, 5, size=n).astype(np.int32)
    steps = rng.choice(np.array([-1, 0, 1]), size=n, p=[1 / 3 - drift, 1 / 3, 1 / 3 + drift])
    p = (60000 + np.cumsum(steps)).astype(np.int32)
    return p, v, a, t


def hist_from(seeds):
    h = s5.History()
    for sd in seeds:
        p, v, a, t = synth(seed=sd)
        h.update(s5.day_feats(DAY, p, v, a, t))
    return h


class Study5Tests(unittest.TestCase):
    def test_features_by_hand(self):
        p, v, a, t = synth(seed=3)
        f = s5.day_feats(DAY, p, v, a, t)
        o930 = s5.s2.et_time_ns(DAY, 9, 30)
        mins = o930 + np.arange(61) * MIN
        o = np.array([p[np.searchsorted(t, m)] for m in mins], float)
        self.assertAlmostEqual(f["rv"], math.sqrt(((np.diff(np.log(o))) ** 2).sum()), places=12)
        self.assertAlmostEqual(f["ret"], math.log(o[-1] / o[0]), places=12)
        sel = (t >= o930) & (t < o930 + 60 * MIN)
        self.assertAlmostEqual(f["oi1"], float((a[sel].astype(int) * v[sel]).sum() / v[sel].sum()), places=12)
        self.assertEqual(f["r1"], int(p[sel][-1]) - int(p[sel][0]))
        start, _ = s5.s2.session_bounds(DAY)
        seln = (t >= start) & (t < o930)
        self.assertAlmostEqual(f["oin"], float((a[seln].astype(int) * v[seln]).sum() / v[seln].sum()), places=12)
        self.assertEqual(f["rn"], int(p[seln][-1]) - int(p[seln][0]))
        selr = (t >= o930) & (t < s5.s2.et_time_ns(DAY, 16, 0))
        self.assertEqual(f["rng"], int(p[selr].max() - p[selr].min()))
        self.assertGreaterEqual(int(t[f["i1031"]]), s5.s2.et_time_ns(DAY, 10, 31))
        self.assertLess(int(t[f["i1031"] - 1]), s5.s2.et_time_ns(DAY, 10, 31))

    def test_missing_minute_invalidates_rv(self):
        p, v, a, t = synth(seed=3)
        o = s5.s2.et_time_ns(DAY, 10, 0)
        keep = ~((t >= o) & (t < o + MIN))
        f = s5.day_feats(DAY, p[keep], v[keep], a[keep], t[keep])
        self.assertIsNone(f["rv"])

    def test_prefix_causal(self):
        p, v, a, t = synth(seed=4)
        full = s5.day_feats(DAY, p, v, a, t)
        for cut_t, keys in ((s5.s2.et_time_ns(DAY, 10, 31), ("rv", "ret", "oi1", "r1", "oin", "rn", "i1031", "i0930")),
                            (s5.s2.et_time_ns(DAY, 9, 30), ("oin", "rn", "i0930"))):
            k = int(np.searchsorted(t, cut_t, "left"))
            pre = s5.day_feats(DAY, p[:k], v[:k], a[:k], t[:k])
            for kk in keys:
                if kk in ("i1031", "i0930") and full[kk] >= k:
                    self.assertEqual(pre[kk], k)        # Entscheidung = erster Trade nach dem Schnitt
                    continue
                self.assertEqual(full[kk], pre[kk], f"{kk} @ {cut_t}")

    def test_events_only_from_history(self):
        h = hist_from(range(100, 150))
        p, v, a, t = synth(seed=7)
        f = s5.day_feats(DAY, p, v, a, t)
        ev1 = s5.events(f, h)
        f2 = dict(f); f2["rv"] = h.base() * 1.3 if h.base() else None
        ev2 = s5.events(f2, h)
        self.assertIn("N03/HI", ev2); self.assertEqual(ev2["N03/HI"], (f["i1031"], int(np.sign(f["ret"]))))
        f3 = dict(f); f3["rv"] = h.base() * 0.9
        self.assertIn("N03/LO", s5.events(f3, h)); self.assertNotIn("N03/HI", s5.events(f3, h))
        f4 = dict(f); f4["rv"] = h.base() * 1.1
        e4 = s5.events(f4, h); self.assertNotIn("N03/HI", e4); self.assertNotIn("N03/LO", e4)
        q = h.q("oi1")
        f5 = dict(f); f5["oi1"] = -(q + 1e-6)
        self.assertEqual(s5.events(f5, h)["OF1/OI"], (f["i1031"], -1))
        f6 = dict(f); f6["oi1"] = q * 0.99
        self.assertNotIn("OF1/OI", s5.events(f6, h))
        f7 = dict(f); f7["oin"] = s5.History.q(h, "oin") + 1e-6
        self.assertEqual(s5.events(f7, h)["OFN/OI"], (f["i0930"], 1))
        self.assertEqual(ev1, s5.events(f, h))               # deterministisch, Historie unveraendert
        self.assertEqual(s5.events(f, s5.History()), {})      # ohne Vortage kein Handel

    def test_history_needs_prior_days(self):
        h = hist_from(range(200, 200 + s5.BASE_DAYS - 1))
        self.assertIsNone(h.base()); self.assertIsNone(h.stop_ticks()); self.assertIsNone(h.q("oi1"))
        h = hist_from(range(300, 300 + s5.HIST_MIN))
        self.assertIsNotNone(h.base()); self.assertIsNotNone(h.q("oi1"))
        self.assertAlmostEqual(h.base(), float(np.mean(h.rv[-20:])))

    def test_run_day_and_control(self):
        h = hist_from(range(100, 145))
        p, v, a, t = synth(seed=7)
        f = s5.day_feats(DAY, p, v, a, t)
        ev = {"N03/HI": (f["i1031"], 1), "OFN/OI": (f["i0930"], -1)}
        out = s5.run_day(DAY, p, t, f, ev, h.stop_ticks(), s5.p1._cost())
        self.assertEqual(sorted(out), ["N03/HI", "OFN/OI"])
        for var in out:
            self.assertEqual(sorted(out[var]["CTRL"]), s5.SEEDS)
            self.assertEqual(len(out[var]["M0"]), 1)
            r = out[var]["M0"][0]
            self.assertIn(r[7], ("flat_time", "stop"))
            self.assertLessEqual(r[6], f["flat"] + 60 * NS)
            self.assertGreaterEqual(r[5], int(t[ev[var][0]]))
        self.assertEqual(out["N03/HI"]["M0"][0][3], 1); self.assertEqual(out["OFN/OI"]["M0"][0][3], -1)


if __name__ == "__main__":
    unittest.main()
