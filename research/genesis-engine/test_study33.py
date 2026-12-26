"""Tests Studie 33 (Regime-Atlas): reine Bausteine mit synthetischen Daten, keine Marktdaten."""
import math
import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study33 as s33  # noqa: E402


def bars(closes, start_hm=570, night_prefix=0, wick=1.0):
    """Minutenbalken ab start_hm (ET-Minute); optional vorgeschaltete Nachtbalken, die nicht zaehlen duerfen."""
    c = np.asarray(closes, float)
    o = np.r_[c[0], c[:-1]]
    n = len(c)
    hm = np.arange(start_hm, start_hm + n)
    night = np.zeros(n, bool)
    if night_prefix:
        hm = np.r_[np.arange(1000, 1000 + night_prefix), hm]
        o = np.r_[np.full(night_prefix, 1e6), o]; c = np.r_[np.full(night_prefix, 1e6), c]
        night = np.r_[np.ones(night_prefix, bool), night]
    return {"et_hm": hm, "night": night, "o": o, "h": np.maximum(o, c) + wick, "l": np.minimum(o, c) - wick, "c": c}


class Regime33Test(unittest.TestCase):
    def test_trend_day(self):
        m = s33.day_measures(s33.rth(bars(np.linspace(0, 100, 390), night_prefix=30)))
        self.assertIsNotNone(m)
        self.assertEqual(m["n_min"], 390)                       # Nachtbalken zaehlen nicht
        self.assertEqual(m["dir"], 1)
        self.assertGreater(m["de"], 0.9)
        self.assertEqual(s33.classify_day(m), "TREND")
        m2 = s33.day_measures(s33.rth(bars(np.linspace(100, 0, 390))))
        self.assertEqual(s33.classify_day(m2), "TREND")         # Abwaertstrend, Schluss am Tief

    def test_reversal_day(self):
        up = np.linspace(0, 60, 60)                             # erste Stunde hoch
        down = np.linspace(60, -40, 330)                        # danach unter die Eroeffnung
        m = s33.day_measures(s33.rth(bars(np.r_[up, down])))
        self.assertEqual(m["d1"], 1)
        self.assertEqual(m["dir"], -1)
        self.assertEqual(s33.classify_day(m), "REVERSAL")

    def test_range_day(self):
        x = 20 * np.sin(np.linspace(0, 6 * np.pi, 390))
        m = s33.day_measures(s33.rth(bars(x)))
        self.assertLess(m["de"], 0.25)
        self.assertEqual(s33.classify_day(m), "RANGE")

    def test_short_or_broken_days_have_no_type(self):
        self.assertIsNone(s33.day_measures(s33.rth(bars(np.linspace(0, 10, 210)))))     # Halbtag
        self.assertIsNone(s33.day_measures(s33.rth(bars(np.linspace(0, 10, 330), start_hm=630))))   # keine erste Stunde

    def test_ib_measures(self):
        m = s33.day_measures(s33.rth(bars(np.r_[np.linspace(0, 30, 60), np.full(330, 30.0)], wick=0.0)))
        self.assertAlmostEqual(m["ib_er"], 1.0)                  # erste Stunde glatt gerichtet
        self.assertAlmostEqual(m["ib_rng"], 30.0)

    def test_causal_atr_and_gap(self):
        days = [{"day": f"d{i:02d}", "rng": float(10 + i), "ib_rng": 5.0, "O": 100.0 + i, "C": 101.0 + i} for i in range(25)]
        s33.add_causal(days)
        self.assertTrue(math.isnan(days[19]["atr20"]))           # erst nach 20 Vortagen
        self.assertAlmostEqual(days[20]["atr20"], np.mean([10 + i for i in range(20)]))   # Tag selbst nicht drin
        self.assertAlmostEqual(days[20]["vol"], 30.0 / days[20]["atr20"])
        self.assertAlmostEqual(days[21]["gap"], abs(121.0 - 121.0) / days[21]["atr20"])   # O(21) - C(20)
        days[24]["rng"] = 1e9                                    # Zukunft aendert die Vergangenheit nicht
        s33.add_causal(days)
        self.assertAlmostEqual(days[23]["atr20"], np.mean([10 + i for i in range(3, 23)]))

    def test_half_of(self):
        self.assertEqual(s33.half_of("2021-06-01"), "DEV-A")
        self.assertEqual(s33.half_of("2024-06-28"), "DEV-B")
        self.assertIsNone(s33.half_of("2024-07-01"))


if __name__ == "__main__":
    unittest.main()
