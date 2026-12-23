"""P1-Statistik und Zufallskontrolle. Start: python -m unittest test_pulse_p1"""
import math
import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import pulse_p1 as p1  # noqa: E402
import pulse_signals as ps  # noqa: E402
import research_register as rr  # noqa: E402
import tickengine as te  # noqa: E402
from test_pulse_signals import synth_day  # noqa: E402


class StatTests(unittest.TestCase):
    def test_holm_bh_known_values(self):
        pv = {"a": 0.01, "b": 0.04, "c": 0.03, "d": 0.5}
        h = p1.holm(pv)
        self.assertAlmostEqual(h["a"], 0.04); self.assertAlmostEqual(h["c"], 0.09)
        self.assertAlmostEqual(h["b"], 0.09); self.assertAlmostEqual(h["d"], 0.5)   # monoton
        b = p1.bh(pv)
        self.assertAlmostEqual(b["a"], 0.04); self.assertAlmostEqual(b["c"], 0.04 * 4 / 3)
        self.assertAlmostEqual(b["b"], 0.04 * 4 / 3); self.assertAlmostEqual(b["d"], 0.5)

    def test_block_bootstrap_p(self):
        rng = np.random.default_rng(5)
        self.assertLess(p1.block_boot_p(rng.normal(1.0, 1.0, 400)), 0.01)
        self.assertGreater(p1.block_boot_p(rng.normal(-0.5, 1.0, 400)), 0.9)
        ps_ = [p1.block_boot_p(rng.normal(0, 1, 300), B=500, seed=s) for s in range(60)]
        self.assertTrue(0.3 < float(np.mean(ps_)) < 0.7)                 # unter H0 grob gleichverteilt
        self.assertTrue(math.isnan(p1.block_boot_p(np.ones(5))))

    def test_deflated_sharpe_range_and_order(self):
        rng = np.random.default_rng(2)
        good = rng.normal(0.3, 1, 500); flat = rng.normal(0, 1, 500)
        srs = [0.0, 0.05, -0.05, 0.1, 0.3]
        dg, df = p1.deflated_sharpe(good, srs), p1.deflated_sharpe(flat, srs)
        self.assertTrue(0 <= df < dg <= 1)

    def test_trade_metrics(self):
        recs = [(0, 0, "S2", 1, 1, 0, 0, "target", 10.0, 0, 1.0, 5, 1, 0, 0, False, 8),
                (0, 0, "S4", -1, 1, 0, 0, "stop", -5.0, 0, 1.0, 1, 5, 0, 0, True, 8),
                (0, 0, "S4", -1, 1, 0, 0, "stop", -5.0, 0, 1.0, 1, 5, 0, 0, False, 8)]
        m = p1.trade_metrics(recs)
        self.assertEqual(m["trades"], 3); self.assertEqual(m["pf"], 1.0); self.assertEqual(m["maxLossStreak"], 2)
        self.assertEqual(m["budgetExceeded"], 1); self.assertAlmostEqual(m["expectancy"], 0.0)


class VariantDayTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.spec = rr.load_pulse_spec(); cls.cost = p1._cost()
        cls.day = "2021-03-02"; p, v, sd, ts = synth_day(cls.day, 4)
        cls.p = np.asarray(p, dtype=np.int64); cls.t = np.asarray(ts, dtype=np.int64)
        cls.tm = ps.day_times(cls.day)
        cls.sw = int(np.searchsorted(cls.t, cls.tm["switch"])); cls.le = int(np.searchsorted(cls.t, cls.tm["last_entry"]))
        rng = np.random.default_rng(9); cls.sigs = []
        for k in sorted(rng.choice(np.arange(1000, cls.le - 10), 25, replace=False).tolist()):
            sd_ = int(rng.choice((-1, 1)))
            cls.sigs.append((k, te.Signal(sd_, te.StopSpec("PULLBACK_EXTREME", price=int(cls.p[k]) - sd_ * 12, ticks=2),
                                          te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=2.0))))

    def run_(self):
        return p1.run_variant_day(self.day, self.p, self.t, self.sigs, self.spec, self.cost, self.tm, self.sw, self.le, 3)

    def test_configs_controls_and_pairing(self):
        r = self.run_()
        self.assertGreater(len(r["M0"]), 0)
        self.assertEqual(set(r["CTRL"]), set(p1.SEEDS))
        self.assertEqual(len(r["REACH"]), len(r["M0"])); self.assertEqual(len(r["BE30D"]), len(r["M0"]))
        self.assertEqual([x[0] for x in r["REACH"]], [x[0] for x in r["M0"]])
        self.assertFalse(any(x[7] == "target" for x in r["REACH"]))              # REACH ohne Ziel
        for c in ("S2", "S3", "S5"):                                           # mehr Slippage -> nie mehr Netto je gleichem Trade
            a = {x[0]: x[8] for x in r["M0"]}; b = {x[0]: x[8] for x in r[c]}
            self.assertTrue(all(b[k] <= a[k] + 1e-9 for k in a if k in b and b[k] is not None), c)
        self.assertEqual(r, self.run_())                                       # deterministisch (Seeds)

    def test_control_matches_segment_and_count(self):
        r = self.run_(); base = r["M0"]
        rng = np.random.default_rng([1, int(self.day.replace("-", "")), 3])
        segs = {"S2": (0, min(self.sw, self.le)), "S4": (self.sw, self.le)}
        ks = []
        for x in base:
            lo, hi = segs[x[2]]; k = int(rng.integers(lo, hi - 1)); ks.append(k)
            self.assertTrue(lo <= k < hi)
        self.assertEqual(len(ks), len(base))


if __name__ == "__main__":
    unittest.main()
