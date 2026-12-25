import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study21 as s  # noqa: E402
import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402

NS = s.NS


class Grid(unittest.TestCase):
    def test_counts(self):
        self.assertEqual(len(s.BASES), 28)
        self.assertEqual(len(s.COMBOS), 112)
        self.assertEqual(len(s.rules()), 9)
        self.assertIn("T30", s.s14.EXITS)


class Pure(unittest.TestCase):
    def test_minute_hilo(self):
        grid = np.array([60, 120, 180]) * NS
        t = np.array([10, 30, 61, 170, 175]) * NS; p = np.array([5, 7, 6, 9, 8])
        hi, lo = s.minute_hilo(t, p, grid)
        np.testing.assert_array_equal(hi, [7, 6, 9])
        np.testing.assert_array_equal(lo, [5, 6, 8])
        hi2, _ = s.minute_hilo(np.array([10, 170]) * NS, np.array([5, 9]), grid); self.assertTrue(np.isnan(hi2[1]))

    def test_div_triggers_rearm(self):
        D = np.array([np.nan, 0.001, 0.0035, 0.004, 0.001, -0.0031, -0.0032])
        ok = np.ones(len(D), bool)
        self.assertEqual(s.div_triggers(D, 0.003, ok), [(2, -1), (5, 1)])
        ok[2] = False
        self.assertEqual(s.div_triggers(D, 0.003, ok), [(5, 1)])          # verpasster Ausloeser wird nicht nachgeholt

    def test_smt(self):
        hn = np.array([np.nan, 10, 11, 12, 13.0]); he = np.array([np.nan, 10, 11, 12, 11.5])
        ln = np.array([np.nan, 5, 5, 5, 5.0]); le = np.array([np.nan, 5, 5, 5, 5.0])
        ok = np.ones(5, bool)
        tr = s.smt_triggers(hn, ln, he, le, "S", ok)
        self.assertIn((4, -1), tr)
        self.assertNotIn((3, -1), tr)                                      # beide neues Hoch -> keine Divergenz
        self.assertEqual([x for x in s.smt_triggers(hn, ln, he, le, "S", ok, dn=np.array([0, 0, 0, 0, 5])) if x[0] == 4], [])
        self.assertIn((4, -1), s.smt_triggers(hn, ln, he, le, "S", ok, dn=np.array([0, 0, 0, 0, -5])))

    def test_beta(self):
        rng = np.random.default_rng(0)
        h = []
        for _ in range(12):
            re = rng.normal(0, 1e-3, 390); h.append((1.3 * re + rng.normal(0, 1e-5, 390), re))
        self.assertAlmostEqual(s.beta_of(h), 1.3, places=2)
        self.assertIsNone(s.beta_of(h[:5]))


class EndToEnd(unittest.TestCase):
    def test_synthetic_divergence_day(self):
        d = "2023-03-02"; t0 = b6.et_ns(d, 9, 0)
        t = t0 + np.arange(0, 7 * 3600, 1, dtype=np.int64) * NS
        m = (t - b6.et_ns(d, 10, 0)) / (60 * NS)
        # NQ steigt 10:00-10:30 um ~0,6 %, ES bleibt flach -> DIV Short muss ausloesen
        pn = np.rint(4 * (12000 * (1 + 0.006 * np.clip(m, 0, 30) / 30))).astype(np.int64)
        pe = np.full(len(t), 4 * 4000, np.int64)
        sd = np.where(np.arange(len(t)) % 2 == 0, 1, -1); v = np.ones(len(t), np.int64)
        Tn = s12.Ticks(d, t, pn, v, sd); Te = s12.Ticks(d, t, pe, v, sd)
        tv, fee = b6._cost()
        res, (rn, re) = s.day_events(Tn, Te, [], tv, fee)
        div = [e for e in res["events"] if s.BASES[e["b"]][0] == "DIV"]
        self.assertTrue(div)
        self.assertTrue(all(e["f"] == -1 for e in div))
        self.assertTrue(all(s.BASES[e["b"]][3] == "raw" for e in div))   # ohne Vortage kein Beta
        self.assertEqual(len(rn), s.GRID_N - 1)

    def test_latency_after_minute_close(self):
        # MNQ handelt je Sekunde bei +10 ms und +800 ms, ES bei +500 ms. Der letzte MNQ-Trade vor dem Minutenschluss liegt 200 ms
        # davor; der Fill muss trotzdem >= 100 ms NACH dem Minutenschluss liegen (Informationsstand inkl. ES bis Minutenschluss).
        d = "2023-03-02"; t0 = b6.et_ns(d, 9, 0)
        sec = np.arange(0, 7 * 3600, 1, dtype=np.int64) * NS
        tn = np.sort(np.concatenate((t0 + sec + 10 * 10**6, t0 + sec + 800 * 10**6)))
        te = t0 + sec + 500 * 10**6
        mn = (tn - b6.et_ns(d, 10, 0)) / (60 * NS)
        pn = np.rint(4 * (12000 * (1 + 0.006 * np.clip(mn, 0, 30) / 30))).astype(np.int64)
        pe = np.full(len(te), 4 * 4000, np.int64)
        sdn = np.where(np.arange(len(tn)) % 2 == 0, 1, -1); sde = np.where(np.arange(len(te)) % 2 == 0, 1, -1)
        Tn = s12.Ticks(d, tn, pn, np.ones(len(tn), np.int64), sdn); Te = s12.Ticks(d, te, pe, np.ones(len(te), np.int64), sde)
        tv, fee = b6._cost()
        res, _ = s.day_events(Tn, Te, [], tv, fee)
        grid = b6.et_ns(d, 9, 30) + s.MIN_NS * np.arange(s.GRID_N, dtype=np.int64)
        self.assertTrue(res["events"])
        for e in res["events"]:
            gi = int(np.searchsorted(grid, e["ts"], "left")) - 1
            self.assertLess(e["ts"] - grid[gi], NS)                       # Entscheidung direkt nach dem Minutenschluss
            for x in e["res"]:
                if x is not None:
                    self.assertGreaterEqual(x[1] - grid[gi], 100 * 10**6)  # Fill >= Minutenschluss + 100 ms


if __name__ == "__main__":
    unittest.main()
