import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study16 as s  # noqa: E402
import study12 as s12  # noqa: E402

NS = s.NS


def ticks(t_sec, p, v=None, side=None, day="2023-01-03"):
    n = len(p)
    return s12.Ticks(day, np.array(t_sec, dtype=np.int64) * NS, np.array(p), np.array(v or [1] * n), np.array(side or [1] * n))


class Rules(unittest.TestCase):
    def test_count_and_distinct_features(self):
        R = s.rules(); F = len(s.FEATS)
        self.assertEqual(F, 17)
        self.assertEqual(len(R), 2 * F + 4 * F * (F - 1) // 2 + 8 * F * (F - 1) * (F - 2) // 6)
        self.assertTrue(all(len({j for j, _ in r}) == len(r) for r in R))
        self.assertEqual(len(set(R)), len(R))

    def test_mask_and_name(self):
        M = np.array([[1, 0] + [0] * 15, [1, 1] + [0] * 15, [0, 1] + [0] * 15], dtype=bool)
        self.assertEqual(s.rule_mask(M, ((0, 1), (1, 0))).tolist(), [True, False, False])
        self.assertEqual(s.rule_name(((0, 1), (1, 0)), 4), "B|R3|z_multi&!z_hvn")

    def test_nonoverlap(self):
        ent = np.array([10, 15, 30, 5]); ext = np.array([20, 25, 40, 8]); dayi = np.array([0, 0, 0, 1])
        self.assertEqual(s.nonoverlap(np.array([0, 1, 2, 3]), ent, ext, dayi).tolist(), [0, 2, 3])


class Events(unittest.TestCase):
    def test_pool(self):
        T = ticks(list(range(300)), [100] * 300)
        src = {"HVN60": [(5, 1, 100, 98)], "LVN": [(20, 1, 101, 101)], "PDV": [(200, 1, 100, 100)], "ZZ": [(20, 1, 101, 98)],
               "VA5": [(30, -1, 99, 99)]}
        ev = s.pool_events(T, src)
        self.assertEqual([(e["i"], e["f"], sorted(e["fams"])) for e in ev],
                         [(5, 1, ["hvn", "lvn"]), (30, -1, ["va5"]), (200, 1, ["vp"])])

    def test_combos(self):
        self.assertEqual(len(s.COMBOS), 6)
        self.assertEqual((len(s.EXS), s.COMBOS[0], s.COMBOS[3]), (3, ("F", "R2"), ("B", "R2")))


if __name__ == "__main__":
    unittest.main()
