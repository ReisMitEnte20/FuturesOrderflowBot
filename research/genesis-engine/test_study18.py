import os
import sys
import types
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study18 as s  # noqa: E402
import study12 as s12  # noqa: E402

NS = s.NS


def ticks(p, t_sec=None, day="2023-01-03"):
    n = len(p); t = list(range(n)) if t_sec is None else t_sec
    return s12.Ticks(day, np.array(t, dtype=np.int64) * NS, np.array(p), np.ones(n, dtype=np.int64), np.ones(n, dtype=np.int64))


class Sim(unittest.TestCase):
    tv, fee = 0.5, 0.39

    def test_target_needs_trade_through(self):
        T = ticks([100, 101, 106, 106, 107, 104])
        r = s.sim(T, 1, 0, 100, 94, 106, 10**12, None, 1, self.tv, self.fee)
        self.assertEqual((r[3], r[4]), (6, "target"))
        self.assertAlmostEqual(r[0], 6 * 0.5 - 0.78, places=4)

    def test_stop_with_slippage(self):
        T = ticks([100, 99, 95, 93, 110])
        r = s.sim(T, 1, 0, 100, 94, 110, 10**12, None, 1, self.tv, self.fee)
        self.assertEqual((r[3], r[4]), (-8, "stop"))        # min(93, 94) - 1 = 92

    def test_check_and_time_exit(self):
        T = ticks([100, 101, 102, 103, 104])
        r = s.sim(T, 1, 0, 100, 90, 120, 10**12, 2 * NS, 1, self.tv, self.fee)
        self.assertEqual((r[3], r[4]), (1, "check"))        # 102 - 1
        r2 = s.sim(T, -1, 0, 100, 110, 80, 3 * NS, None, 1, self.tv, self.fee)
        self.assertEqual((r2[3], r2[4]), (-4, "time"))      # Short, Ausstieg 103 + 1


class Limit(unittest.TestCase):
    def test_fill_needs_trade_through(self):
        T = ticks([120, 110, 100, 101, 105, 99, 104])
        w = np.ones(T.n, bool)
        self.assertEqual(s.limit_events(T, 100, w, 0, 1), [(5, 1, 100)])
        self.assertEqual(s.limit_events(T, 100, w, 1, 1), [(2, 1, 101)])
        self.assertEqual(s.limit_events(T, 100, w, 0, 2), [])

    def test_bounce_rearms_and_window(self):
        T = ticks([120, 100, 118, 112, 99, 120])
        w = np.ones(T.n, bool)
        self.assertEqual(s.limit_events(T, 100, w, 0, 1), [(4, 1, 100)])
        w2 = np.ones(T.n, bool); w2[1] = False
        self.assertEqual(s.limit_events(T, 100, w2, 0, 1), [(4, 1, 100)])
        w3 = np.ones(T.n, bool); w3[4] = False
        self.assertEqual(s.limit_events(T, 100, w3, 0, 1), [])

    def test_short_side(self):
        T = ticks([80, 92, 100, 101, 95])
        self.assertEqual(s.limit_events(T, 100, np.ones(T.n, bool), 0, 1), [(3, -1, 100)])


class Confirm(unittest.TestCase):
    def bars(self, rows, n_ticks):
        a = np.array(rows, dtype=np.int64)
        nb = len(a)
        return types.SimpleNamespace(o=a[:, 0], c=a[:, 1], delta=a[:, 2], n=nb, dec=np.arange(nb, dtype=np.int64) * 2 + 1,
                                     bar_of=np.repeat(np.arange(nb), 2)[:n_ticks])

    def test_hold_or_exit(self):
        T = ticks(list(range(100, 112)))
        B = self.bars([(0, 0, 0), (100, 98, -5), (98, 104, 40), (0, 0, 0), (0, 0, 0), (0, 0, 0)], 12)
        fu = np.zeros(6, bool); fd = np.zeros(6, bool); fd[1] = True; dm = np.full(6, 10.0)
        self.assertIsNone(s.confirm_ts(T, B, fu, fd, dm, 2, 1, True))
        fd[1] = False
        self.assertEqual(s.confirm_ts(T, B, fu, fd, dm, 2, 1, True), int(T.t[9]) + s.LAT_NS)
        self.assertIsNone(s.confirm_ts(T, B, fu, fd, dm, 2, 1, False))

    def test_grid(self):
        self.assertEqual(len(s.COMBOS), 48)
        self.assertEqual(s.col_of(s.COMBOS.index((1, 10, "AGG12", "R3"))), (1, 23))


class FastEqualsReference(unittest.TestCase):
    def test_random_paths(self):
        rng = np.random.default_rng(5)
        for it in range(400):
            n = int(rng.integers(5, 300))
            p = (1000 + np.cumsum(rng.integers(-2, 3, n))).tolist(); t = np.cumsum(rng.integers(0, 3, n)).tolist()
            T = ticks(p, t)
            fi = int(rng.integers(0, n - 1)); side = int(rng.choice([-1, 1])); P = int(T.p[fi]); s_ = int(rng.integers(2, 12))
            stop = P - side * s_; tgt = P + side * int(rng.integers(1, 3)) * s_
            long_end = int(T.t[fi]) + int(rng.integers(50, 400)) * NS
            end = int(T.t[fi]) + int(rng.integers(1, 50)) * NS
            chk = None if rng.random() < .5 else int(T.t[fi]) + int(rng.integers(1, 60)) * NS
            pp = s.prep(T, fi, long_end)
            self.assertEqual(s.sim_fast(T, pp, side, P, stop, tgt, end, chk, 1, 0.5, 0.39),
                             s.sim(T, side, fi, P, stop, tgt, end, chk, 1, 0.5, 0.39), msg=str(it))


if __name__ == "__main__":
    unittest.main()
