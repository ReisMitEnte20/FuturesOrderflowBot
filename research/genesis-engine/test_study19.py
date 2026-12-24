import os
import sys
import types
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study19 as s  # noqa: E402


class Grid(unittest.TestCase):
    def test_combos_and_cols(self):
        self.assertEqual(len(s.COMBOS), 16)
        self.assertEqual(s.col_of(s.COMBOS.index((4, 10, "T60"))), (4, 7))
        self.assertEqual(s.col_of(s.COMBOS.index((2, 6, "R1"))), (2, 0))
        F = len(s.FEATS)
        self.assertEqual(len(s.rules()), 1 + 2 * F + 4 * F * (F - 1) // 2)
        self.assertEqual(s.name((), 0), "x2|s6|R1|ohneFilter")


class AbsFail(unittest.TestCase):
    def test_failed_absorption_before_break(self):
        # 4 Kerzen; Bruch-Trade in Kerze 3; Kerze 1 am POI 100 mit Fade-Absorption (Anlauf von oben -> fd)
        B = types.SimpleNamespace(l=np.array([110, 99, 96, 90]), h=np.array([115, 104, 101, 97]),
                                  dec=np.array([1, 3, 5, 7]), bar_of=np.repeat(np.arange(4), 2))
        fu = np.zeros(4, bool); fd = np.zeros(4, bool); fd[1] = True
        self.assertTrue(s.abs_failed(B, fu, fd, 6, 100, 1))
        self.assertFalse(s.abs_failed(B, fu, fd, 6, 100, -1))
        fd[1] = False; fu[1] = True
        self.assertFalse(s.abs_failed(B, fu, fd, 6, 100, 1))


if __name__ == "__main__":
    unittest.main()
