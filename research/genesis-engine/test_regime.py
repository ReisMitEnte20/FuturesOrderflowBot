"""Kausalitaet + Grundfaelle der Regime-Engine. Start: python -m unittest test_regime"""
import json
import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import pulse_signals as ps  # noqa: E402
import regime as rg  # noqa: E402
from test_pulse_signals import synth_day, days  # noqa: E402

with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "pulse_global_v1.json"), encoding="utf-8") as _f:
    CFG = json.load(_f)["regime"]


def feats(day, seed, cut=None):
    p, v, sd, ts = synth_day(day, seed)
    p, ts = np.asarray(p), np.asarray(ts)
    if cut is not None:
        p, ts = p[:cut], ts[:cut]
    st = ps.day_times(day)["start"]
    return rg.raw_features(rg.minute_bars(p, ts, st), CFG), ts, st


class RegimeTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.h = rg.RegimeHistory()
        ds = days(13)
        for i, d in enumerate(ds[:-1]):
            cls.h.update(feats(d, i)[0])
        cls.day = ds[-1]

    def test_prefix_invariance(self):
        f, ts, st = feats(self.day, 99)
        full = rg.day_regime(f, self.h, CFG)
        self.assertGreater(np.sum(~np.isnan(full["volClass"])), 100)
        self.assertGreater(np.sum(~np.isnan(full["actRatio"])), 100)
        for k in (5000, 40000, 77777, 120000, len(ts) - 1):
            mk = int((ts[k - 1] - st) // rg.MIN)               # Entscheidung bei Trade k-1 (letzter bekannter Trade)
            fp, _, _ = feats(self.day, 99, cut=k)
            pre = rg.day_regime(fp, self.h, CFG)
            for key in full:
                np.testing.assert_array_equal(pre[key][:mk + 1], full[key][:mk + 1], err_msg=f"{key} cut {k}")

    def test_future_minute_not_used(self):
        f, ts, st = feats(self.day, 99)
        f2 = {k: v.copy() for k, v in f.items()}
        m = 300
        for k in f2:
            f2[k][m:] = 12345.0                                  # alles ab Minute m veraendert
        a, b = rg.day_regime(f, self.h, CFG), rg.day_regime(f2, self.h, CFG)
        for key in a:
            np.testing.assert_array_equal(a[key][:m + 1], b[key][:m + 1])

    def test_trend_and_range_labels(self):
        st = 0; t = np.arange(0, 200 * 60) * rg.NS
        up = rg.raw_features(rg.minute_bars(np.arange(len(t)) // 60, t, st), CFG)
        zig = rg.raw_features(rg.minute_bars(np.where((np.arange(len(t)) // 60) % 2 == 0, 100, 104), t, st), CFG)
        ru = rg.day_regime(up, rg.RegimeHistory(), CFG); rz = rg.day_regime(zig, rg.RegimeHistory(), CFG)
        self.assertIn("TREND", rg.labels(ru, 150, CFG)); self.assertIn("RANGE", rg.labels(rz, 150, CFG))
        self.assertEqual(rg.labels(ru, 10, CFG), {"NA"})                         # zu wenig Vorlauf
        self.assertTrue(rg.mapping_ok("RETEST/T1D0", {"TREND", "EXPANSION"}, CFG))
        self.assertFalse(rg.mapping_ok("RETEST/T1D0", {"TREND"}, CFG))
        self.assertTrue(rg.mapping_ok("ABSORB/A1", {"RANGE", "NOT_HIGH_VOL", "LOW_VOL"}, CFG))


if __name__ == "__main__":
    unittest.main()
