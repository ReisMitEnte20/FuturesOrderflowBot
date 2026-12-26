"""Tests Studie 36 (synthetische Ticks, keine Marktdaten): Signal aus Vortagesschluss, Einstieg 15:30 mit Latenz und
Slippage, Ausstieg zur Sessionende-Zeit, Gebuehr, Halbtag, fehlender Vortag."""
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
import study36 as s36  # noqa: E402

DAY = "2022-03-15"
NS = b6.NS


def ts(h, m, sec=0.0):
    return b6.et_ns(DAY, h, m) + int(sec * NS)


def day_ticks(price_fn, step_s=10):
    t = np.arange(ts(9, 30), ts(16, 5), step_s * NS, dtype=np.int64)
    p = np.array([price_fn((x - ts(9, 30)) / NS) for x in t], np.int64)
    return s12.Ticks(DAY, t, p, np.ones(len(t), np.int64), np.ones(len(t), np.int8))


class Signal(unittest.TestCase):
    def test_signal(self):
        T = day_ticks(lambda s: 1000 + int(s // 600))                       # +1 Tick je 10 min
        pr = s35.day_profile(T, DAY)
        self.assertEqual(pr["px"][s36.J_ENTRY], 1000 + 35)                   # letzter Trade vor 15:30 (15:29:50)
        self.assertEqual(s36.signal(pr, 1000.0)[0], 1)
        self.assertEqual(s36.signal(pr, 1100.0)[0], -1)
        self.assertAlmostEqual(s36.signal(pr, 1000.0)[1], 0.035)
        self.assertEqual(s36.signal(pr, None)[0], 0)
        self.assertEqual(s36.signal(None, 1000.0)[0], 0)
        pr2 = dict(pr, px=np.full(12, np.nan))
        self.assertEqual(s36.signal(pr2, 1000.0)[0], 0)

    def test_trade_fills_and_costs(self):
        T = day_ticks(lambda s: 1000 + int(s // 60))
        x = s36.trade(T, DAY, 1, 0.01, 0.5, 0.5, b6.flat_ns(DAY))
        self.assertEqual(x["entry_ts"], ts(15, 30, 10))                      # erster Trade ab 15:30:00.1
        self.assertEqual(x["fill_in"], 1000 + 360 + 1)
        self.assertEqual(x["exit_ts"], ts(15, 59, 10))
        self.assertEqual(x["fill_out"], 1000 + 389 - 1)
        self.assertAlmostEqual(x["net"], (x["fill_out"] - x["fill_in"]) * 0.5 - 1.0)
        y = s36.trade(T, DAY, -1, -0.01, 1.25, 0.5, b6.flat_ns(DAY))
        self.assertEqual(y["fill_in"], 1000 + 360 - 1); self.assertEqual(y["fill_out"], 1000 + 389 + 1)
        self.assertAlmostEqual(y["net"], -(y["fill_out"] - y["fill_in"]) * 1.25 - 1.0)

    def test_no_trade_on_half_day_or_flat_side(self):
        T = day_ticks(lambda s: 1000)
        self.assertIsNone(s36.trade(T, DAY, 1, 0.01, 0.5, 0.5, ts(13, 0)))  # Sessionende vor 15:30
        self.assertIsNone(s36.trade(T, DAY, 0, 0.0, 0.5, 0.5, b6.flat_ns(DAY)))

    def test_chunk_days_one_warm_day(self):
        days = [f"d{i:03d}" for i in range(10)]
        self.assertEqual(s36.chunk_days(0, 4, days), ([], days[:3]))
        self.assertEqual(s36.chunk_days(1, 4, days), (["d002"], days[3:6]))


if __name__ == "__main__":
    unittest.main()
