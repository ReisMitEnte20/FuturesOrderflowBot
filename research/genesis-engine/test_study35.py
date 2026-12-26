"""Tests Studie 35 (synthetische Ticks, keine Marktdaten): sigma, Grenzen mit Luecke, Entscheidungsregel, Tagesprofil,
Simulation mit Latenz/Slippage/Gebuehr, Umkehr, Glattstellung, Kosten aus config/, Gate."""
import math
import os
import sys
import unittest

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study35 as s35  # noqa: E402

DAY = "2022-03-15"
NS = b6.NS


def ts(h, m, sec=0.0):
    return b6.et_ns(DAY, h, m) + int(sec * NS)


def day_ticks(price_fn, start=(9, 30), end=(16, 5), step_s=10, vol=1):
    t0, t1 = ts(*start), ts(*end)
    t = np.arange(t0, t1, step_s * NS, dtype=np.int64)
    p = np.array([price_fn((x - ts(9, 30)) / NS) for x in t], np.int64)
    return s12.Ticks(DAY, t, p, np.full(len(t), vol, np.int64), np.ones(len(t), np.int8))


class Rules(unittest.TestCase):
    def test_sigma_needs_14_days_and_uses_last_14(self):
        self.assertTrue(np.isnan(s35.sigma([np.ones(12)] * 13)).all())
        h = [np.full(12, float(i)) for i in range(20)]
        np.testing.assert_allclose(s35.sigma(h), np.full(12, np.mean(range(6, 20))))
        h2 = [np.r_[np.nan, np.ones(11)]] + [np.ones(12)] * 13
        self.assertEqual(s35.sigma(h2)[0], 1.0)                           # NaN (Halbtag) wird ausgelassen

    def test_bounds_with_gap(self):
        ub, lb = s35.bounds(100.0, 98.0, np.array([0.01]))
        self.assertAlmostEqual(ub[0], 101.0); self.assertAlmostEqual(lb[0], 98 * 0.99)
        ub, lb = s35.bounds(100.0, 103.0, np.array([0.01]))
        self.assertAlmostEqual(ub[0], 103 * 1.01); self.assertAlmostEqual(lb[0], 99.0)
        ub, lb = s35.bounds(100.0, None, np.array([0.01]))
        self.assertAlmostEqual(ub[0], 101.0); self.assertAlmostEqual(lb[0], 99.0)

    def test_decide(self):
        d = s35.decide
        self.assertEqual(d(0, 102, 101, 99, 100), 1)
        self.assertEqual(d(0, 98, 101, 99, 100), -1)
        self.assertEqual(d(0, 100, 101, 99, 100), 0)
        self.assertEqual(d(1, 101.5, 101, 99, 100), 1)                     # ueber max(UB, VWAP)
        self.assertEqual(d(1, 101.5, 101, 99, 102), 0)                     # unter VWAP -> raus
        self.assertEqual(d(1, 100.5, 101, 99, 100), 0)                     # unter UB -> raus
        self.assertEqual(d(1, 98.5, 101, 99, 100), -1)                     # unter LB -> Umkehr
        self.assertEqual(d(-1, 98.5, 101, 99, 100), -1)
        self.assertEqual(d(-1, 98.5, 101, 99, 98), 0)                      # ueber VWAP -> raus
        self.assertEqual(d(-1, 101.5, 101, 99, 100), 1)
        self.assertEqual(d(1, float("nan"), 101, 99, 100), 1)              # fehlender Preis -> halten
        self.assertEqual(d(1, 101.5, 101, 99, float("nan")), 1)            # ohne VWAP nur UB

    def test_cost_from_config(self):
        self.assertEqual(s35.cost("MNQ"), (0.5, 0.5))
        self.assertEqual(s35.cost("ES"), (1.25, 0.5))


class Simulation(unittest.TestCase):
    def test_day_profile(self):
        T = day_ticks(lambda s: 1000 + int(s // 60))                       # +1 Tick je Minute
        pr = s35.day_profile(T, DAY)
        self.assertEqual(pr["open"], 1000.0)
        self.assertEqual(pr["px"][0], 1029.0)                              # letzter Trade vor 10:00 (09:59:50)
        self.assertAlmostEqual(pr["vwap"][0], np.mean([1000 + int(k * 10 // 60) for k in range(180)]))
        self.assertEqual(pr["close"], 1000 + 390)                          # Trade um 16:00:00

    def test_trend_day_long_until_flat(self):
        T = day_ticks(lambda s: 1000 + int(s // 60))
        pr = s35.day_profile(T, DAY)
        sig = np.full(12, 0.005)                                           # 5 Ticks bei 1000
        ub, lb = s35.bounds(pr["open"], None, sig)
        trs = s35.simulate(T, DAY, pr, ub, lb, 0.5, 0.5, b6.flat_ns(DAY))
        self.assertEqual(len(trs), 1)
        x = trs[0]
        self.assertEqual(x["side"], 1); self.assertEqual(x["mark_in"], 0)
        self.assertEqual(x["fill_in"], 1000 + 30 + 1)                     # erster Trade ab 10:00:00.1 (10:00:10) + 1 Tick
        self.assertEqual(x["exit_ts"], ts(15, 59, 10))                     # erster Trade ab 15:59:00.1
        self.assertEqual(x["fill_out"], 1000 + 389 - 1)
        self.assertAlmostEqual(x["net"], (x["fill_out"] - x["fill_in"]) * 0.5 - 1.0)

    def test_reversal_long_to_short(self):
        def f(s):
            m = s / 60
            return int(1000 + m) if m < 60 else int(1060 - 3 * (m - 60))    # hoch bis 10:30, dann steil runter
        T = day_ticks(f)
        pr = s35.day_profile(T, DAY)
        ub, lb = s35.bounds(pr["open"], None, np.full(12, 0.005))
        trs = s35.simulate(T, DAY, pr, ub, lb, 0.5, 0.5, b6.flat_ns(DAY))
        self.assertEqual([x["side"] for x in trs][:2], [1, -1])
        self.assertEqual(trs[0]["exit_ts"], trs[1]["entry_ts"])            # Umkehr am selben Trade
        self.assertEqual(trs[1]["mark_in"], 2)                             # 11:00: unter VWAP und unter LB

    def test_inside_noise_no_trade(self):
        T = day_ticks(lambda s: 1000 + (int(s) % 3))
        pr = s35.day_profile(T, DAY)
        ub, lb = s35.bounds(pr["open"], None, np.full(12, 0.01))
        self.assertEqual(s35.simulate(T, DAY, pr, ub, lb, 0.5, 0.5, b6.flat_ns(DAY)), [])


class Gate(unittest.TestCase):
    def test_gate(self):
        def day(d, a, b):
            return {"day": d, "instr": {"MNQ": {"trades": [{"net": a, "side": 1}]}, "ES": {"trades": [{"net": b, "side": -1}]}}}
        days = [day(f"2021-{1 + i % 12:02d}-{1 + i % 28:02d}", 10.0 if i % 3 else -5.0, 4.0) for i in range(120)]
        days += [day(f"2023-{1 + i % 12:02d}-{1 + i % 28:02d}", 10.0 if i % 3 else -5.0, 4.0) for i in range(120)]
        g = s35.gate(days)
        self.assertTrue(g["passed"]); self.assertEqual(g["all"]["days"], 240)
        bad = [dict(r, instr={"MNQ": r["instr"]["MNQ"], "ES": {"trades": [{"net": -50.0, "side": -1}]}}) if r["day"] >= "2023" else r
               for r in days]
        self.assertFalse(s35.gate(bad)["passed"])
        ser = s35.day_series(days[:3])
        self.assertEqual(ser[0][1], -1.0); self.assertEqual(ser[0][2], 2)


if __name__ == "__main__":
    unittest.main()
