import os
import sys
import types
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study20 as s  # noqa: E402


def setup(prices, sides, bar_len, ohlc):
    """Ticks (Preis, Seite, Volumen 10) + Kerzen mit festen Laengen; ohlc nur fuer o/h/l der Kerzen."""
    p = np.array(prices, dtype=np.int64); sd = np.array(sides, dtype=np.int64)
    T = types.SimpleNamespace(p=p, s=sd, v=np.full(len(p), 10, np.int64), t=np.arange(len(p), dtype=np.int64))
    st = np.cumsum([0] + bar_len[:-1]); en = st + np.array(bar_len) - 1
    a = np.array(ohlc, dtype=np.int64)
    B = types.SimpleNamespace(i0=st, i1=en, o=a[:, 0], h=a[:, 1], l=a[:, 2], n=len(bar_len))
    sv = np.where(sd > 0, 10, np.where(sd < 0, -10, 0)).astype(np.int64)
    return T, B, sv


class Grid(unittest.TestCase):
    def test_counts(self):
        self.assertEqual(len(s.COMBOS), 36)
        self.assertEqual(len(s.FEATS), 14)
        self.assertEqual(s.FEATS[-1], "day_f")
        F = len(s.FEATS)
        self.assertEqual(len(s.rules()), 1 + 2 * F + 4 * F * (F - 1) // 2)
        self.assertEqual(s.EXS, ("R1", "R2", "T15"))


class Early(unittest.TestCase):
    # Kerze 0 = Absorption (Long-Fade, Docht unten bei 99); Kerze 1: Kaeufer drehen das Delta
    def test_entry_at_first_crossing_tick(self):
        prices = [104, 100, 99, 103] + [103, 104, 104, 105, 106, 107]
        sides = [-1, -1, -1, 1] + [1, 1, 1, 1, 1, 1]
        T, B, sv = setup(prices, sides, [4, 6], [(104, 104, 99), (103, 107, 103)])
        dm = np.array([10.0, 20.0])                 # a=1.5 -> Schwelle 30 = 3 Kauf-Trades
        k, jj = s.early_entry(T, B, sv, 0, 1, 1.5, dm)
        self.assertEqual(jj, 1)
        self.assertEqual(k, 4 + 2)                  # cum 10,20,30 -> dritter Trade; Kurs 104 > Eroeffnung 103
        # kein Vorgriff: Trades nach k aendern nichts
        T.p[k + 1:] = 50; T.s[k + 1:] = -1; sv[k + 1:] = -10
        self.assertEqual(s.early_entry(T, B, sv, 0, 1, 1.5, dm), (k, 1))

    def test_price_must_be_above_open(self):
        prices = [104, 100, 99, 103] + [103, 103, 103, 104]
        sides = [-1, -1, -1, 1] + [1, 1, 1, 1]
        T, B, sv = setup(prices, sides, [4, 4], [(104, 104, 99), (103, 104, 103)])
        k, _ = s.early_entry(T, B, sv, 0, 1, 1.5, np.array([10.0, 20.0]))
        self.assertEqual(k, 7)                      # erst bei 104 > 103

    def test_wick_broken_first_cancels(self):
        prices = [104, 100, 99, 103] + [101, 98, 104, 105, 106]
        sides = [-1, -1, -1, 1] + [1, -1, 1, 1, 1]
        T, B, sv = setup(prices, sides, [4, 5], [(104, 104, 99), (101, 106, 98)])
        self.assertIsNone(s.early_entry(T, B, sv, 0, 1, 1.5, np.array([10.0, 20.0])))

    def test_short_side_and_infinite_mean(self):
        prices = [96, 100, 101, 97] + [97, 96, 95, 94]
        sides = [1, 1, 1, -1] + [-1, -1, -1, -1]
        T, B, sv = setup(prices, sides, [4, 4], [(96, 101, 96), (97, 97, 94)])
        self.assertEqual(s.early_entry(T, B, sv, 0, -1, 1.5, np.array([10.0, 20.0])), (6, 1))
        self.assertIsNone(s.early_entry(T, B, sv, 0, -1, 1.5, np.array([10.0, np.inf])))


if __name__ == "__main__":
    unittest.main()
