import os
import sys
import types
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study17 as s  # noqa: E402


def bars(rows):
    """rows: (o, h, l, c, delta)"""
    a = np.array(rows, dtype=np.int64)
    n = len(a)
    return types.SimpleNamespace(o=a[:, 0], h=a[:, 1], l=a[:, 2], c=a[:, 3], delta=a[:, 4], n=n,
                                 dec=np.arange(n, dtype=np.int64) * 10, i0=np.arange(n) * 10, i1=np.arange(n) * 10 + 9)


class Events(unittest.TestCase):
    def setUp(self):
        self.plist = [(100, "PDHL")]

    def run_ev(self, rows, fd_at=(), fu_at=(), w=None):
        B = bars(rows + [(0, 0, 0, 0, 0)])       # letzte Kerze ohne Entscheidung
        fu = np.zeros(B.n, bool); fd = np.zeros(B.n, bool)
        fu[list(fu_at)] = True; fd[list(fd_at)] = True
        dm = np.full(B.n, 10.0); wb = np.ones(B.n, bool) if w is None else np.array(w + [False])
        return s.find_events(None, B, fu, fd, dm, 1.5, self.plist, wb)

    def test_long_after_absorption_and_aggression(self):
        rows = [(112, 115, 110, 111, 0), (108, 108, 99, 104, -30), (104, 112, 103, 111, 50)]
        self.assertEqual(self.run_ev(rows, fd_at=[1]), [(2, 1, 1, 100)])

    def test_no_aggression_or_wick_broken(self):
        rows = [(112, 115, 110, 111, 0), (108, 108, 99, 104, -30), (104, 105, 97, 98, -5), (98, 112, 98, 111, 50)]
        self.assertEqual(self.run_ev(rows, fd_at=[1]), [])
        rows2 = [(112, 115, 110, 111, 0), (108, 108, 99, 104, -30), (104, 112, 103, 111, 10)]
        self.assertEqual(self.run_ev(rows2, fd_at=[1]), [])

    def test_wrong_side_absorption_and_not_armed(self):
        rows = [(112, 115, 110, 111, 0), (108, 108, 99, 104, -30), (104, 112, 103, 111, 50)]
        self.assertEqual(self.run_ev(rows, fu_at=[1]), [])
        rows_na = [(104, 106, 103, 105, 0), (104, 104, 99, 101, -30), (101, 112, 101, 111, 50)]
        self.assertEqual(self.run_ev(rows_na, fd_at=[1]), [])

    def test_short_side(self):
        rows = [(88, 90, 85, 89, 0), (92, 101, 92, 96, 30), (96, 97, 88, 89, -50)]
        self.assertEqual(self.run_ev(rows, fu_at=[1]), [(2, -1, 1, 100)])

    def test_touch_outside_window_ignored(self):
        rows = [(112, 115, 110, 111, 0), (108, 108, 99, 104, -30), (104, 112, 103, 111, 50)]
        self.assertEqual(self.run_ev(rows, fd_at=[1], w=[True, False, True]), [])

    def test_class_flags_and_rules(self):
        pl = [(100, "PDHL"), (103, "PDVA"), (120, "ON")]
        self.assertEqual(s.class_flags(101, pl), {"PDHL", "PDVA"})
        R = s.rules(); F = len(s.FEATS)
        self.assertEqual(len(R), 1 + 2 * F + 4 * F * (F - 1) // 2)
        self.assertEqual(len(s.BASES) * len(s.EXS), len(s.COMBOS))
        self.assertEqual(s.name((), s.COMBOS.index(s.DEFAULT)), "R20|k2.0|a1.5|R2|ohneFilter")

    def test_rolling_mean_excludes_current(self):
        B = types.SimpleNamespace(delta=np.array([10] * 12 + [100]))
        m = s.rolling_mean_abs_delta(B, None)
        self.assertTrue(np.isinf(m[:10]).all())
        self.assertAlmostEqual(m[12], 10.0)


if __name__ == "__main__":
    unittest.main()
