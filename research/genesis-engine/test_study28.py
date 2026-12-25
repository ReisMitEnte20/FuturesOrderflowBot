"""Tests Studie 28: Regel unveraendert aus Studie 26, Block nur Y2019/Y2020 mit erlaubtem Zweck, Teile mit Vorlauf wie Studie 26,
Gate vorab festgelegt, Gleichheitsvergleich. Ohne Marktdaten."""
import math
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import research_register as rr  # noqa: E402
import study14 as s14  # noqa: E402
import study26 as s26  # noqa: E402
import study28 as s28  # noqa: E402


def passing():
    s1g = {"trades": 60, "pf": 1.4, "expectancy": 3.0, "net": 180.0}
    s1 = {"trades": 60, "net": 120.0}
    ctrl = {"pDir": 0.04, "pTime": 0.06}
    years = {"2019": {"trades": 25, "net": 40.0}, "2020": {"trades": 35, "net": 140.0}}
    beta = {"excessNet": 90.0, "pBoot": 0.05}
    sym = {"shortNet": -10.0, "pShortNegative": 0.4}
    return s1g, s1, ctrl, years, beta, sym, 0.1


class Study28Tests(unittest.TestCase):
    def test_rules_unchanged_from_study26(self):
        ids = s26.config_ids()
        self.assertIn(s28.PRIMARY, ids)
        self.assertIn(s28.SECONDARY, ids)
        self.assertEqual(s26.family(s28.PRIMARY), "ANY-TREND")
        self.assertEqual(s14.EXITS["T60"], ("T", None, 3600))
        self.assertEqual(s28.CIDS, (s28.PRIMARY, s28.SECONDARY))

    def test_block_and_register_purposes(self):
        self.assertEqual(s28.BLOCK, ("2019-05-06", "2020-12-31"))
        self.assertEqual(rr.check_use(*s28.Y2019, "robustness"), ["Y2019"])
        self.assertEqual(rr.check_use(*s28.Y2020, "stress"), ["Y2020"])
        with self.assertRaises(rr.RegisterViolation):
            rr.check_use(*s28.Y2019, "development")
        with self.assertRaises(rr.RegisterViolation):
            rr.check_use("2024-07-01", "2024-12-31", "robustness")

    def test_chunks_like_study26(self):
        days = [f"2019-06-{d:02d}" for d in range(1, 31)]
        w0, m0 = s28.chunk_days(0, 3, days, warm=5)
        self.assertEqual(w0, []); self.assertEqual(m0, days[:10])
        w1, m1 = s28.chunk_days(1, 3, days, warm=5)
        self.assertEqual(w1, days[5:10]); self.assertEqual(m1, days[10:20])
        self.assertEqual(sum(len(s28.chunk_days(k, 3, days, warm=5)[1]) for k in range(3)), 30)
        self.assertEqual(s28.chunk_days(0, 2, []), ([], []))

    def test_gate_pass_and_each_kill(self):
        g = s28.gate(*passing())
        self.assertTrue(all(g.values()), g)
        s1g, s1, ctrl, years, beta, sym, pb = passing()
        self.assertFalse(s28.gate({**s1g, "trades": 49}, s1, ctrl, years, beta, sym, pb)["trades>=50"])
        self.assertFalse(s28.gate({**s1g, "pf": 1.09}, s1, ctrl, years, beta, sym, pb)["pf(S1G)>=1.10"])
        self.assertFalse(s28.gate(s1g, {**s1, "net": -1.0}, ctrl, years, beta, sym, pb)["netS1>0(Stress)"])
        self.assertFalse(s28.gate(s1g, s1, {**ctrl, "pDir": 0.10}, years, beta, sym, pb)["pDir<0.10"])
        self.assertFalse(s28.gate(s1g, s1, {**ctrl, "pTime": float("nan")}, years, beta, sym, pb)["pTime<0.10(kausal)"])
        self.assertFalse(s28.gate(s1g, s1, ctrl, years, beta, sym, 0.21)["pBoot<=0.20"])
        self.assertFalse(s28.gate(s1g, s1, ctrl, {**years, "2019": {"trades": 20, "net": -5.0}}, beta, sym, pb)["kill:keinNegJahr"])
        self.assertTrue(s28.gate(s1g, s1, ctrl, {**years, "2019": {"trades": 0}}, beta, sym, pb)["kill:keinNegJahr"])
        self.assertFalse(s28.gate(s1g, s1, ctrl, years, {**beta, "pBoot": 0.2}, sym, pb)["beta:excess>0&p<0.10"])
        self.assertFalse(s28.gate(s1g, s1, ctrl, years, beta, {"shortNet": -50.0, "pShortNegative": 0.05}, pb)["symmetry:shortNotSigNeg"])
        self.assertTrue(s28.gate(s1g, s1, ctrl, years, beta, {"shortNet": 0.0, "pShortNegative": float("nan")}, pb)["symmetry:shortNotSigNeg"])
        self.assertFalse(s28.gate(s1g, s1, ctrl, years, beta, sym, math.nan)["pBoot<=0.20"])

    def test_same_trades(self):
        t = {"i": 3, "side": 1, "entry_ts": 10, "exit_ts": 20, "net": 1.23456, "reason": "time"}
        self.assertTrue(s28.same_trades([t], [dict(t, net=1.23458)]))
        self.assertFalse(s28.same_trades([t], [dict(t, exit_ts=21)]))
        self.assertFalse(s28.same_trades([t], []))


if __name__ == "__main__":
    unittest.main()
