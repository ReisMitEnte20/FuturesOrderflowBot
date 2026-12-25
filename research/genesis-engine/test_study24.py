import math
import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study24 as s  # noqa: E402
import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402

NS, MIN_NS = s.NS, s.MIN_NS
D = "2023-03-02"


def synth_day(up_open=True, up_close=True, flat_12=True):
    """Trades jede Sekunde 09:00-16:10 ET. 09:30-10:00 Anstieg (oder Fall) um 40 Ticks, danach flach, 15:30-16:00 Anstieg
    (oder Fall) um 60 Ticks. 15:00-15:30 flach (r12 = 0) oder leicht steigend."""
    t0 = b6.et_ns(D, 9, 0)
    t = t0 + np.arange(0, int(7.17 * 3600), 1, dtype=np.int64) * NS
    m = (t - b6.et_ns(D, 9, 30)) / MIN_NS
    p = 40000 + (1 if up_open else -1) * np.rint(40 * np.clip(m, 0, 30) / 30)
    if not flat_12:
        p = p + np.rint(8 * np.clip(m - 330, 0, 30) / 30)
    p = p + (1 if up_close else -1) * np.rint(60 * np.clip(m - 360, 0, 30) / 30)
    p = p.astype(np.int64)
    sd = np.where(np.arange(len(t)) % 2 == 0, 1, -1); v = np.ones(len(t), np.int64)
    return s12.Ticks(D, t, p, v, sd)


class Grid(unittest.TestCase):
    def test_counts(self):
        self.assertEqual(len(s.BASES), 8)
        self.assertEqual(len(s.rules()), 9)
        self.assertEqual(s.BASES[s.DEFAULT], ("R1", 400))


class Signals(unittest.TestCase):
    def test_returns_and_sides(self):
        px = {"p930": 100.0, "p10": 101.0, "p15": 102.0, "p1530": 101.5, "p16": 103.0}
        r = s.returns_of(px, 100.5)
        self.assertAlmostEqual(r["r1"], math.log(101 / 100.5)); self.assertAlmostEqual(r["r12"], math.log(101.5 / 102))
        self.assertEqual(s.side_of("R1", r), 1)
        self.assertEqual(s.side_of("R1R12", r), 0)              # r12 widerspricht
        self.assertEqual(s.side_of("R12", r), -1)
        self.assertEqual(s.side_of("R1RTH", r), 1)
        r0 = s.returns_of(px, None)
        self.assertTrue(math.isnan(r0["r1"])); self.assertEqual(s.side_of("R1", r0), 0)

    def test_hv_flag_uses_only_history(self):
        self.assertFalse(s.hv_flag(0.01, [0.001] * 9))           # zu wenig Vortage
        h = [0.001 * (i + 1) for i in range(20)]                 # Median 0,0105
        self.assertTrue(s.hv_flag(0.0105, h)); self.assertFalse(s.hv_flag(0.0104, h))
        self.assertTrue(s.hv_flag(-0.02, h))                     # Betrag zaehlt


class EndToEnd(unittest.TestCase):
    def test_momentum_day(self):
        T = synth_day(); tv, fee = b6._cost()
        res = s.day_events(T, 39990.0, [0.0005] * 20, tv, fee)
        by = {(s.BASES[e["b"]]): e for e in res["events"]}
        self.assertIn(("R1", 400), by); self.assertIn(("R1RTH", 100), by)
        self.assertNotIn(("R12", 400), by); self.assertNotIn(("R1R12", 400), by)   # r12 = 0 -> kein Signal
        e = by[("R1", 400)]
        self.assertEqual(e["f"], 1)
        self.assertGreater(e["ts"], b6.et_ns(D, 15, 30))                              # Entscheidung nach 15:30:00
        net, fill_ts, exit_ts, gross, why = e["res"]
        self.assertGreaterEqual(fill_ts, b6.et_ns(D, 15, 30) + 100_000_000)          # Fill >= 15:30 + 100 ms
        self.assertEqual(why, "flat_time"); self.assertGreaterEqual(exit_ts, b6.flat_ns(D))
        self.assertGreater(net, 0); self.assertLess(e["ctl"], 0)                     # Gegenrichtung verliert
        self.assertTrue(e["bits"] & 1)                                                # hv: |r1| gross gegen Vortage
        self.assertTrue(e["bits"] & 2)                                                # day_f: seit 09:30 im Plus

    def test_r12_and_reversal(self):
        T = synth_day(up_open=False, up_close=True, flat_12=False); tv, fee = b6._cost()
        res = s.day_events(T, 40010.0, [], tv, fee)
        by = {(s.BASES[e["b"]]): e for e in res["events"]}
        self.assertEqual(by[("R1", 400)]["f"], -1)                                    # erste halbe Stunde fallend -> Short
        self.assertEqual(by[("R12", 400)]["f"], 1)                                    # 15:00-15:30 steigend -> Long
        self.assertNotIn(("R1R12", 400), by)                                          # widersprechen sich
        self.assertLess(by[("R1", 400)]["res"][0], 0)                                 # Schluss steigt -> Short verliert
        self.assertFalse(by[("R1", 400)]["bits"] & 1)                                 # ohne Vortage kein hv

    def test_stop_100(self):
        T = synth_day(up_close=False); tv, fee = b6._cost()                          # Long-Signal, Schluss faellt 60 Ticks
        res = s.day_events(T, 39990.0, [], tv, fee)
        by = {(s.BASES[e["b"]]): e for e in res["events"]}
        self.assertEqual(by[("R1", 100)]["res"][4], "flat_time")                      # 60 Ticks < 100 Stop
        self.assertLess(by[("R1", 100)]["res"][0], 0)

    def test_no_prev_close(self):
        T = synth_day(); tv, fee = b6._cost()
        res = s.day_events(T, None, [], tv, fee)
        self.assertEqual(res["events"], [])


if __name__ == "__main__":
    unittest.main()
