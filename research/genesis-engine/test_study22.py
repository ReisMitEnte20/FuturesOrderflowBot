import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study22 as s  # noqa: E402
import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402

NS, MIN_NS = s.NS, s.MIN_NS


def hist20(close=40000, trend_up=True, rng=40):
    h = []
    for i in range(20):
        c = close + (i - 19) * 8 if trend_up else close - (i - 19) * 8
        h.append({"close": c, "vah": close + 200, "val": close - 200, "poc": close, "dq": 50.0, "bq": 30.0, "rng15": rng, "rng30": rng})
    return h


class Grid(unittest.TestCase):
    def test_counts(self):
        self.assertEqual(len(s.BASES), 12)
        self.assertEqual(len(s.COMBOS), 48)
        self.assertEqual(len(s.rules()), 19)
        self.assertEqual(len(s.XRUN), 8)


class Pure(unittest.TestCase):
    def test_minute_stats(self):
        grid = np.array([60, 120, 180]) * NS
        t = np.array([10, 30, 61, 170, 175]) * NS; p = np.array([5, 7, 6, 9, 8]); v = np.array([1, 2, 3, 4, 5]); sd = np.array([1, -1, 1, 1, -1])
        c, hi, lo, dl, last = s.minute_stats(t, p, v, sd, grid)
        np.testing.assert_array_equal(c, [7, 6, 8]); np.testing.assert_array_equal(dl, [-1, 3, -1])
        np.testing.assert_array_equal(last, [1, 2, 4])
        c2, _, _, _, l2 = s.minute_stats(np.array([10, 170]) * NS, np.array([5, 9]), np.array([1, 1]), np.array([1, 1]), grid)
        self.assertEqual(c2[1], 5); self.assertEqual(l2[1], 0)                 # leere Minute: Vorwert, kein neuer Trade

    def test_first_break(self):
        c = np.array([10, 11, 12, 9, 13.0])
        self.assertEqual(s.first_break(c, 12, 8, 0, 5), (4, 1))
        self.assertEqual(s.first_break(np.array([10, 7, 13.0]), 12, 8, 0, 3), (1, -1))
        self.assertEqual(s.first_break(c, 20, 0, 0, 5), (None, 0))

    def test_agr(self):
        c = np.array([13, 14, 15, 16.0]); dl = np.array([10, 60, 60, 60.0]); bub = np.array([0, 0, 1, 0])
        self.assertEqual(s.agr_entry(c, dl, bub, 1, 12, 0, 4, 50), 2)
        self.assertIsNone(s.agr_entry(c, dl, np.zeros(4, int), 1, 12, 0, 4, 50))
        self.assertIsNone(s.agr_entry(c, dl, np.array([0, 0, 0, 1]), 1, 12, 0, 4, 50))   # nur 3 Minuten ab Bruch
        self.assertIsNone(s.agr_entry(np.array([13, 11, 15, 16.0]), dl, bub, 1, 12, 0, 4, 50))  # zurueck in die Range

    def test_ret(self):
        # Minute i: Trades; Bruch in Minute 0 (Schluss 14 > Kante 12), Beruehrung der Kante in Minute 2, Bestaetigung Minute 3
        t = np.array([30, 90, 150, 170, 210, 230]) * NS; p = np.array([14, 15, 13, 12, 13, 14])
        grid = np.array([60, 120, 180, 240]) * NS
        c, hi, lo, dl, last = s.minute_stats(t, p, np.ones(6, int), np.array([1, 1, -1, -1, 1, 1]), grid)
        dl = np.array([5, 5, -9, 60.0])
        self.assertEqual(s.ret_entry(t, p, c, dl, last, 1, 12, 10, 0, 4, 50), 3)
        self.assertIsNone(s.ret_entry(t, p, c, dl, last, 1, 12, 13, 0, 4, 50))            # Schluss Minute 2 (12) hinter POC 13
        dl2 = np.array([5, 5, -9, 10.0])
        self.assertIsNone(s.ret_entry(t, p, c, dl2, last, 1, 12, 10, 0, 4, 50))           # keine Aggression nach Retest

    def test_extension(self):
        t = np.arange(10) * NS; p = np.array([10, 12, 14, 20, 18, 30, 5, 5, 5, 5])
        self.assertAlmostEqual(s.extension(t, p, 1, 5 * NS, 1, 12, 4), 2.0)               # bis vor Flat: max 20 -> 8/4
        self.assertEqual(s.extension(t, p, 6, 10 * NS, 1, 12, 4), 0.0)

    def test_context(self):
        self.assertIsNone(s.context(hist20()[:19]))
        c = s.context(hist20()); self.assertEqual(c["trend"], 1); self.assertEqual(c["dthr"], 50.0); self.assertEqual(c["medrng15"], 40)
        self.assertEqual(s.context(hist20(trend_up=False))["trend"], -1)

    def test_pt_map(self):
        tab = {"extDist": {15: (np.arange(5), np.array([0.2, 0.4, 0.55, 0.9, 3.0])), 30: (np.arange(5), np.array([1.0] * 5))}}
        m = s.pt_map(tab, np.arange(5))
        self.assertEqual(s.KS[m[(15, "PTmed")]], 0.5); self.assertEqual(s.KS[m[(30, "PTq30")]], 1.0)
        m2 = s.pt_map(tab, np.array([3, 4]))                                             # nur Trainingstage zaehlen
        self.assertEqual(s.KS[m2[(15, "PTmed")]], 2.0)


class EndToEnd(unittest.TestCase):
    def test_synthetic_orb_day(self):
        d = "2023-03-02"; t0 = b6.et_ns(d, 9, 0)
        t = t0 + np.arange(0, 7 * 3600, 1, dtype=np.int64) * NS
        m = (t - b6.et_ns(d, 9, 30)) / MIN_NS
        base = 40000 + np.where(np.arange(len(t)) % 40 < 20, np.arange(len(t)) % 20, 20 - np.arange(len(t)) % 20)  # 0..20 Ticks Pendel
        p = base + np.where(m >= 20, np.minimum((m - 20) * 6, 400), 0).astype(np.int64)  # ab 09:50 Trend +6 Ticks/min
        p = p.astype(np.int64)
        sd = np.where(m >= 20, 1, np.where(np.arange(len(t)) % 2 == 0, 1, -1)); v = np.where(m >= 20, 3, 1).astype(np.int64)
        T = s12.Ticks(d, t, p, v, sd)
        tv, fee = b6._cost()
        res = s.day_events(T, hist20(), tv, fee)
        self.assertEqual(res["ext"][15]["side"], 1)
        brk = [e for e in res["events"] if s.BASES[e["b"]] == (15, "BRK", "S_VA")]
        poc = [e for e in res["events"] if s.BASES[e["b"]] == (15, "BRK", "S_POC")][0]
        self.assertEqual(poc["res"][1][9], "stop"); self.assertEqual(poc["res"][1][8], poc["lv"]["poc"] - 2)  # Stop POC-1, Fill -1 Slip
        self.assertTrue(brk)
        self.assertTrue(all(e["f"] == 1 for e in res["events"]))
        e = brk[0]
        pt = e["res"][s.XRUN.index("PT1.0")]
        self.assertIsNotNone(pt); self.assertGreater(pt[0], 0); self.assertEqual(pt[9], "target")
        self.assertEqual(pt[8], e["lv"]["orh"] + e["lv"]["rng"])                             # Ziel = Kante + 1,0 * Range
        self.assertEqual(pt[7], int(T.p[np.searchsorted(T.t, T.t[e["k"]] + 100_000_000)]) + 1)  # Fill nach 100 ms + 1 Tick
        self.assertTrue(e["bits"] & 1)                                                       # dtrend: Long im Aufwaertstrend
        self.assertLess(e["ctl"][s.XRUN.index("EOD")], 0)                                  # Gegenrichtung verliert
        self.assertGreater(res["ext"][15]["ext"], 2.0)
        self.assertIsNone(s.day_events(T, hist20()[:5], tv, fee)["ctx"])                     # ohne 20 Vortage kein Handel


if __name__ == "__main__":
    unittest.main()
