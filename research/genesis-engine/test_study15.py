import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study15 as s  # noqa: E402
import study12 as s12  # noqa: E402

NS = s.NS


def ticks(t_sec, p, v=None, side=None, day="2023-01-03"):
    n = len(p)
    return s12.Ticks(day, (np.array(t_sec, dtype=np.int64) * NS), np.array(p), np.array(v or [1] * n), np.array(side or [1] * n))


def bub(T, en, gv, gs):
    en = np.array(en, dtype=np.int64)
    return (en, np.array(gv, dtype=float), np.array(gs, dtype=np.int64), T.t[en])


class Grid(unittest.TestCase):
    def test_count_unique_families(self):
        ids = s.config_ids()
        self.assertEqual(len(ids), 10 * 12 * 2 * 5 + 16)
        self.assertEqual(len(set(ids)), len(ids))
        self.assertEqual({s.family(c) for c in ids}, set(s.FAMILIES))
        self.assertEqual(s.family("C|HVN60|ABSR|4|R1"), "ZABS")
        self.assertEqual(s.family("C|ZZ|BRKR0.9997|10|T60"), "BRKR")
        self.assertEqual(s.family("ABSF|T5|3.0|R3"), "ABSF")

    def test_new_exits_registered(self):
        self.assertEqual(s.s14.EXITS["R3"], ("R", 3.0, 3600))
        self.assertEqual(s.s14.EXITS["T60"], ("T", None, 3600))
        self.assertEqual(s.s14.EXITS["R1"], ("R", 1.0, 1800))


class Triggers(unittest.TestCase):
    touch = (0, 1, 100, 98)          # Anlauf von oben, Zone 98..100 -> Fade = Long, ferne Kante 98

    def test_buba_absorbed(self):
        T = ticks([0, 1, 10, 20, 40], [100, 99, 98, 100, 101])
        self.assertEqual(s.trig_buba(T, bub(T, [1], [100], [-1]), 50, self.touch), (3, 1, 98))

    def test_buba_follow_through_rejects(self):
        T = ticks([0, 1, 10, 20, 40], [100, 99, 95, 100, 101])
        self.assertIsNone(s.trig_buba(T, bub(T, [1], [100], [-1]), 50, self.touch))

    def test_buba_small_or_wrong_side(self):
        T = ticks([0, 1, 10, 20, 40], [100, 99, 98, 100, 101])
        self.assertIsNone(s.trig_buba(T, bub(T, [1], [10], [-1]), 50, self.touch))
        self.assertIsNone(s.trig_buba(T, bub(T, [1], [100], [1]), 50, self.touch))

    def test_bubi(self):
        T = ticks([0, 1, 2], [100, 101, 102])
        self.assertEqual(s.trig_bubi(T, bub(T, [1], [100], [1]), 50, self.touch), (1, 1, 98))
        self.assertIsNone(s.trig_bubi(T, bub(T, [1], [100], [-1]), 50, self.touch))

    def test_break_and_retest(self):
        T = ticks([0, 1, 2, 3, 4], [100, 97, 94, 97, 95])
        b = bub(T, [1], [100], [-1])
        self.assertEqual(s.trig_brk(T, b, 50, self.touch, False), (2, -1, 100))
        self.assertEqual(s.trig_brk(T, b, 50, self.touch, True), (4, -1, 100))
        self.assertIsNone(s.trig_brk(T, bub(T, [1], [100], [1]), 50, self.touch, False))

    def test_break_rejected_first(self):
        T = ticks([0, 1, 2, 3], [100, 108, 97, 94])
        self.assertIsNone(s.trig_brk(T, bub(T, [2], [100], [-1]), 50, self.touch, False))


class Zones(unittest.TestCase):
    def test_confluence(self):
        T = ticks(list(range(200)), [100] * 200)
        src = {"A": [(5, 1, 100, 98)], "B": [(7, 1, 101, 101)]}
        self.assertEqual(s.confluence(T, src), [(7, 1, 101, 98)])
        self.assertEqual(s.confluence(T, {"A": [(5, 1, 100, 98)], "B": [(90, 1, 101, 101)]}), [])
        self.assertEqual(s.confluence(T, {"A": [(5, 1, 100, 98)], "A2": [(7, -1, 101, 101)]}), [])
        self.assertEqual(s.confluence(T, {"A": [(5, 1, 100, 98), (7, 1, 101, 101)]}), [])

    def test_touches_sets(self):
        T = ticks(list(range(7)), [70, 71, 72, 73, 60, 55, 50])
        ids = np.array([0, 0, 1, 1, 2, 2, 2]); w = np.ones(7, bool)
        self.assertEqual(s.touches_sets(T, np.array([0, 1, 2]), ids, [{50}, {50}, set()], 12, w), [(6, 1, 50, 50)])
        self.assertEqual(s.touches_sets(T, np.array([0, 1, 2]), ids, [{50}, {49}, set()], 12, w), [])


if __name__ == "__main__":
    unittest.main()
