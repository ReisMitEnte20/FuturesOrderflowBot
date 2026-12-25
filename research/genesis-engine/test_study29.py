"""Tests Studie 29: K02 unveraendert aus Studie 7, Block nur Y2019/Y2020 mit erlaubtem Zweck, eigener Cache-Ordner, Gate vorab
festgelegt, Gleichheitsvergleich. Ohne Marktdaten."""
import math
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bars1m  # noqa: E402
import research_register as rr  # noqa: E402
import study7 as s7  # noqa: E402
import study29 as s29  # noqa: E402


def passing():
    s1 = {"trades": 240, "pf": 1.25, "expectancy": 10.0, "net": 2400.0}
    s2 = {"trades": 240, "net": 2100.0}
    ctrl = {"pDir": 0.05, "pTime": 0.01}
    years = {"2019": {"trades": 90, "net": 700.0}, "2020": {"trades": 150, "net": 1700.0}}
    beta = {"excessNet": 900.0, "pBoot": 0.06}
    sym = {"shortNet": 300.0, "pShortNegative": 0.7}
    return s1, s2, ctrl, years, beta, sym, 0.08, 2


class Study29Tests(unittest.TestCase):
    def test_rule_and_engine_from_study7(self):
        self.assertEqual(s29.H, "K02")
        self.assertIn("K02", s7.HYPS)
        self.assertEqual(s7.WARMUP_DAYS, 40)
        self.assertEqual(set(s7.SLIPS), {"S1", "S2", "S3"})

    def test_block_register_and_separate_cache(self):
        self.assertEqual(s29.BLOCK, ("2019-05-06", "2020-12-31"))
        self.assertEqual(rr.check_use(*s29.Y2019, "robustness"), ["Y2019"])
        self.assertEqual(rr.check_use(*s29.Y2020, "stress"), ["Y2020"])
        with self.assertRaises(rr.RegisterViolation):
            rr.check_use(*s29.Y2020, "development")
        self.assertNotEqual(os.path.normcase(os.path.abspath(s29.CACHE_Y)), os.path.normcase(os.path.abspath(bars1m.CACHE)))
        self.assertEqual(s29.DEV_CACHE, bars1m.CACHE)

    def test_gate_pass_and_each_kill(self):
        g = s29.gate(*passing())
        self.assertTrue(all(g.values()), g)
        self.assertEqual(len(g), 11)
        s1, s2, ctrl, years, beta, sym, pb, mx = passing()
        self.assertFalse(s29.gate({**s1, "trades": 99}, s2, ctrl, years, beta, sym, pb, mx)["trades>=100"])
        self.assertFalse(s29.gate({**s1, "pf": 1.0}, s2, ctrl, years, beta, sym, pb, mx)["pf>=1.10"])
        self.assertFalse(s29.gate(s1, {**s2, "net": -1.0}, ctrl, years, beta, sym, pb, mx)["netS2>0"])
        self.assertFalse(s29.gate(s1, s2, {**ctrl, "pDir": 0.15}, years, beta, sym, pb, mx)["pDir<0.10"])
        self.assertFalse(s29.gate(s1, s2, {**ctrl, "pTime": float("nan")}, years, beta, sym, pb, mx)["timing:pTime<0.10"])
        self.assertFalse(s29.gate(s1, s2, ctrl, years, beta, sym, 0.4, mx)["pBoot<=0.20"])
        self.assertFalse(s29.gate(s1, s2, ctrl, years, beta, sym, math.nan, mx)["pBoot<=0.20"])
        self.assertFalse(s29.gate(s1, s2, ctrl, {**years, "2020": {"trades": 10, "net": -1.0}}, beta, sym, pb, mx)["kill:keinNegJahr"])
        self.assertFalse(s29.gate(s1, s2, ctrl, years, {**beta, "pBoot": 0.16}, sym, pb, mx)["beta:excess>0&p<0.10"])
        self.assertFalse(s29.gate(s1, s2, ctrl, years, beta, {"shortNet": -400.0, "pShortNegative": 0.02}, pb, mx)["symmetry:shortNotSigNeg"])
        self.assertFalse(s29.gate(s1, s2, ctrl, years, beta, sym, pb, 4)["maxTradesPerDay<=3"])

    def test_same_trades(self):
        t = {"T": 5, "side": -1, "entry_ts": 6, "exit_ts": 9, "net": -3.21, "reason": "stop"}
        self.assertTrue(s29.same_trades([t], [dict(t)]))
        self.assertFalse(s29.same_trades([t], [dict(t, side=1)]))
        self.assertFalse(s29.same_trades([], [t]))


if __name__ == "__main__":
    unittest.main()
