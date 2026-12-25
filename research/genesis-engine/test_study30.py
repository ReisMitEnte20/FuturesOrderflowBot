"""Tests Studie 30 (Kontext-Atlas): reine Bausteine mit synthetischen Daten, keine Marktdaten."""
import math
import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study30 as s30  # noqa: E402

MIN = s30.MIN_NS


class Atlas30Test(unittest.TestCase):
    def test_minute_ohlc_and_done_minutes(self):
        s0 = 1_000 * MIN
        t = np.array([s0 + 1, s0 + 30 * 10**9, s0 + 2 * MIN + 5], np.int64)
        p = np.array([100, 104, 98], np.int64)
        mb = s30.minute_ohlc(p, t, s0)
        self.assertEqual(list(mb["h"]), [104.0, 104.0, 98.0])          # Minute 1 leer -> letzter Schluss
        self.assertEqual(list(mb["c"]), [104.0, 104.0, 98.0])
        self.assertEqual(mb["o"][0], 100.0)
        self.assertEqual(s30.done_minutes(s0, s0 + 2 * MIN + 1), 2)    # laufende Minute zaehlt nicht

    def test_eff_ratio_uses_only_completed_minutes(self):
        c = np.arange(100, dtype=float)                                # glatter Trend
        self.assertAlmostEqual(s30.eff_ratio(c, 70, 60), 1.0)
        c2 = np.array([0.0, 1.0] * 50)
        self.assertAlmostEqual(s30.eff_ratio(c2, 70, 60), 0.0)              # Hin und Her: Netto 0 ueber 60 Schritte
        self.assertTrue(math.isnan(s30.eff_ratio(c, 30, 60)))
        c3 = c.copy(); c3[70:] = 1e9                                   # Zukunft darf nichts aendern
        self.assertAlmostEqual(s30.eff_ratio(c3, 70, 60), 1.0)

    def test_obstacle_and_stack(self):
        lv = [(110, 110, "VWAP", 2.0), (103, 104, "H15", 0.5), (90, 92, "PD_HL", 2.0), (101, 101, "POC", 1.5)]
        self.assertEqual(s30.obstacle(lv, 100, 1), (3.0, "H15"))         # 101 liegt nur 1 Tick davor (<= 2) -> zaehlt nicht
        self.assertEqual(s30.obstacle(lv, 100, 1, wmin=1.5), (10.0, "VWAP"))
        self.assertEqual(s30.obstacle(lv, 100, -1), (8.0, "PD_HL"))      # Short: nahe Kante = oben (92)
        self.assertEqual(s30.obstacle([], 100, 1), (math.inf, None))
        w, n = s30.stack(lv + [(111, 111, "VWAP", 2.0)], 105, 108, pad=2)   # Fenster [103, 110]: VWAP 110 + H15 103-104
        self.assertEqual((w, n), (2.5, 2))

    def test_stack_counts_each_kind_once(self):
        lv = [(100, 100, "VWAP", 2.0), (101, 101, "VWAP", 2.0), (99, 99, "H15", 0.5)]
        self.assertEqual(s30.stack(lv, 100, 100, pad=2), (2.5, 2))

    def test_mfe_mae(self):
        t = np.array([10, 20, 30, 40, 50], np.int64) * 10**9
        p = np.array([100, 103, 97, 105, 90], np.int64)
        self.assertEqual(s30.mfe_mae(p, t, 20 * 10**9, 103, 1, 25), (2.0, 6.0))   # 20..45 s: 103, 97, 105
        self.assertEqual(s30.mfe_mae(p, t, 20 * 10**9, 103, -1, 25), (6.0, 2.0))

    def test_terciles_frozen_from_reference(self):
        e = s30.tercile_edges(np.arange(90, dtype=float))
        self.assertEqual(s30.classify(0.0, e), "T1")
        self.assertEqual(s30.classify(89.0, e), "T3")
        self.assertEqual(s30.classify(float("nan"), e), "NA")
        self.assertIsNone(s30.tercile_edges(np.arange(10, dtype=float)))

    def test_same_setups(self):
        a = [{"k": 5, "side": 1, "kind": "PD", "lo": 1, "hi": 9, "struct": 3, "bits": 1}]
        b = [{"k": 5, "side": 1, "kind": "PD", "lo": 1, "hi": 9, "struct": 3, "bits": 1}]
        self.assertTrue(s30.same_setups(a, b))
        b[0]["struct"] = 4
        self.assertFalse(s30.same_setups(a, b))

    def test_class_order_numeric(self):
        self.assertEqual(sorted(["10", "2", "1"], key=s30._ckey), ["1", "2", "10"])


if __name__ == "__main__":
    unittest.main()
