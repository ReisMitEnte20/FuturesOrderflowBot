import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study14 as s  # noqa: E402
import study12 as s12  # noqa: E402

NS = s.NS


def ticks(day, t, p, v, side):
    return s12.Ticks(day, np.array(t), np.array(p), np.array(v), np.array(side))


class RangeBars(unittest.TestCase):
    def test_breaking_trade_opens_new_bar(self):
        p = np.array([100, 101, 102, 100, 103, 104, 99])
        ids = s.range_ids(p, 3)
        # 100..103 passt (Spanne 3); 104 -> Spanne 4 > 3 -> neue Kerze; 99 -> Spanne 5 > 3 -> neue Kerze
        self.assertEqual(ids.tolist(), [0, 0, 0, 0, 0, 1, 2])

    def test_equal_prices_inherit(self):
        self.assertEqual(s.range_ids(np.array([5, 5, 5, 9, 9]), 3).tolist(), [0, 0, 0, 1, 1])


class Footprint(unittest.TestCase):
    def test_cells_and_wicks(self):
        # Eine Zeitkerze: O=100, C=101, H=104, L=98; Kaeufe oben im Docht bei 104 (50), Verkaeufe unten bei 98 (40)
        t = [0, 1, 2, 3, 4, 5]
        p = [100, 104, 104, 98, 101, 101]
        v = [1, 30, 20, 40, 2, 3]
        sd = [1, 1, 1, -1, 1, -1]
        T = ticks("2023-01-03", t, p, v, sd)
        B = s.Bars(T, np.zeros(6, dtype=np.int64), False)
        self.assertEqual((int(B.o[0]), int(B.h[0]), int(B.l[0]), int(B.c[0])), (100, 104, 98, 101))
        self.assertEqual(B.uv.tolist(), [50.0]); self.assertEqual(B.dv.tolist(), [40.0])
        # Zellen: 100A=1, 104A=50, 98B=40, 101A=2, 101B=3 -> 5 Zellen
        self.assertEqual(B.cn[0], 5); self.assertEqual(B.cs[0], 96)
        self.assertEqual(int(B.delta[0]), 1 + 30 + 20 - 40 + 2 - 3)

    def test_roll_thr_population_std(self):
        cn = np.array([2.0, 2.0]); cs = np.array([2.0 + 4.0, 6.0 + 8.0]); css = np.array([4.0 + 16.0, 36.0 + 64.0])
        thr = s.roll_thr(cn, cs, css, None, 2, 2.0)
        x = np.array([2, 4, 6, 8.0])
        self.assertAlmostEqual(thr[1], x.mean() + 2 * x.std(), places=9)
        self.assertAlmostEqual(thr[0], 3 + 2 * 1.0, places=9)


class Hvn(unittest.TestCase):
    def test_peak_cluster_pad_merge(self):
        # Profil ab Preis 0: Spitze bei 3 (100), Nachbarn 85 -> Cluster 2..4; zweite Spitze bei 12 (90) allein
        raw = np.array([10, 20, 85, 100, 85, 30, 10, 5, 5, 10, 20, 50, 90, 40, 10], dtype=float)
        pres = raw > 0
        z = s.hvn_zones(0, raw, pres, 70)
        # Cluster 2..4 (Breite 3 -> auf 5 auffuellen: oben 1, unten 1) = 1..5; Spitze 12 Breite 1 -> 4 fehlen: oben 2, unten 2 = 10..14
        self.assertEqual(z, [(1, 5, True), (10, 14, False)])

    def test_gap_merge(self):
        raw = np.array([100, 0, 0, 0, 95], dtype=float); pres = raw > 0
        z = s.hvn_zones(0, raw, pres, 70, minw=1, gap=4)
        self.assertEqual(z, [(0, 4, True)])


class Bubbles(unittest.TestCase):
    def test_grouping(self):
        T = ticks("2023-01-03", [1, 1, 1, 2, 2], [10, 11, 12, 12, 12], [5, 6, 7, 1, 1], [1, 1, 1, -1, 1])
        en, gv, gs = s.bubbles(T)
        self.assertEqual(en.tolist(), [2, 3, 4]); self.assertEqual(gv.tolist(), [18, 1, 1]); self.assertEqual(gs.tolist(), [1, -1, 1])


class Touch(unittest.TestCase):
    def test_static_touch_requires_arming(self):
        p = np.array([105, 104, 100, 99, 112, 101, 100])
        T = ticks("2023-01-03", list(range(7)), p, [1] * 7, [1] * 7)
        w = np.ones(7, bool)
        # Niveau 100: erst armiert bei |d|>=8 -> erster Index 4 (112, von oben), Beruehrung bei Index 6
        self.assertEqual(s.touch_static(T, 100, w), (6, 1))

    def test_cand_bounds(self):
        self.assertIsNone(s.cand(5, -1, "R1", stop_px=102, ref=100))      # Abstand 3 < 4
        c = s.cand(5, -1, "R1", stop_px=110, ref=100)
        self.assertEqual((c["sp"], c["d"]), (110, 11))


class Grid(unittest.TestCase):
    def test_config_count_unique(self):
        ids = s.config_ids()
        self.assertEqual(len(ids), len(set(ids)))
        self.assertEqual(len(ids), 432 + 18 + 18 + 48 + 192 + 288)


if __name__ == "__main__":
    unittest.main()
