"""Tests Studie 27: Grid/Familien, Gleichheit zu Studie 26, Trendschwellen, Kandidatenfilter (Quelle, Trend, VPOC, Stopabstand),
neue Ausstiege. Ohne Marktdaten (kleines Ersatz-T)."""
import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study14 as s14  # noqa: E402
import study27 as s27  # noqa: E402


class FakeT:
    def __init__(self, p):
        self.p = np.asarray(p, dtype=np.int64)


def row(k, side, share, bits=1, struct=None):
    return {"k": k, "side": side, "share": list(share), "bits": bits, "struct": struct if struct is not None else (90 if side > 0 else 110)}


class Study27Tests(unittest.TestCase):
    def test_grid_and_families(self):
        ids = s27.config_ids()
        self.assertEqual(len(ids), 24)
        self.assertEqual(len(set(ids)), 24)
        self.assertEqual(s27.FAMILIES, ("ANY-T50", "ANY-T67", "CONF2-T50", "CONF2-T67"))
        self.assertTrue(all(len([c for c in ids if s27.family(c) == f]) == 6 for f in s27.FAMILIES))

    def test_equivalence_to_study26(self):
        self.assertEqual(s27.s26_equiv("S27|ANY|T67|0.4|POS|R2"), "S26|ANY|TREND|0.4|POS|R2")
        self.assertEqual(s27.s26_equiv("S27|CONF2|T67|0.4|Q25|R2"), "S26|CONF2|TREND|0.4|Q25|R2")
        self.assertIsNone(s27.s26_equiv("S27|ANY|T50|0.4|POS|R2"))
        self.assertIsNone(s27.s26_equiv("S27|ANY|T67|0.4|POS|R3"))
        self.assertEqual(sum(1 for c in s27.config_ids() if s27.s26_equiv(c)), 4)

    def test_trend_thresholds(self):
        self.assertTrue(s27.trend_ok(row(1, 1, (0.5, 0.4, 30)), 0.5))
        self.assertFalse(s27.trend_ok(row(1, 1, (0.5, 0.4, 29)), 0.5))          # mind. 30 RTH-Minuten
        self.assertFalse(s27.trend_ok(row(1, 1, (0.6, 0.4, 60)), 2 / 3))
        self.assertTrue(s27.trend_ok(row(1, -1, (0.2, 0.7, 60)), 2 / 3))        # Short: Anteil unter dem VWAP
        self.assertFalse(s27.trend_ok(row(1, -1, (0.7, 0.2, 60)), 0.5))

    def test_exits(self):
        self.assertEqual(s14.EXITS["R15"], ("R", 1.5, 1800))
        self.assertEqual(s14.EXITS["R2"], ("R", 2.0, 1800))
        self.assertEqual(s14.EXITS["R3"], ("R", 3.0, 1800))

    def test_candidate_filters(self):
        T = FakeT([100] * 50)
        rows = {"0.4|POS": [
            row(10, 1, (0.55, 0.3, 40), bits=0b1),          # T50 ja, T67 nein, nur 1 Quelle
            row(20, 1, (0.8, 0.1, 40), bits=0b11),          # beide Trends, CONF2
            row(30, -1, (0.1, 0.9, 40), bits=0b101),        # Short, VPOC zu nah -> nie
            row(40, 1, (0.9, 0.0, 40), bits=0b11, struct=99),  # Stopabstand 100-(99-4)=5 ok
            row(45, 1, (0.9, 0.0, 40), bits=0b11, struct=30),  # Stopabstand 74 > 60 -> nie
        ], "0.4|Q25": []}
        poc = {10: 50, 20: 50, 30: 105, 40: 50, 45: 50}
        C = s27.candidates(T, "2021-01-04", rows, poc_of=lambda k: poc[k])
        ks = lambda cid: [c["i"] for c in C[cid]]
        self.assertEqual(ks("S27|ANY|T50|0.4|POS|R2"), [10, 20, 40])
        self.assertEqual(ks("S27|ANY|T67|0.4|POS|R2"), [20, 40])
        self.assertEqual(ks("S27|CONF2|T50|0.4|POS|R15"), [20, 40])
        self.assertEqual(C["S27|ANY|T50|0.4|Q25|R3"], [])
        c40 = next(c for c in C["S27|ANY|T50|0.4|POS|R3"] if c["i"] == 40)
        self.assertEqual((c40["side"], c40["ex"], c40["sp"], c40["st"], c40["d"]), (1, "R3", 99, 4, 5))

    def test_same_trades(self):
        a = [{"i": 1, "side": 1, "entry_ts": 5, "exit_ts": 9, "net": 1.23456, "reason": "stop"}]
        self.assertTrue(s27.same_trades(a, [dict(a[0], net=1.23459)]))
        self.assertFalse(s27.same_trades(a, [dict(a[0], exit_ts=10)]))
        self.assertFalse(s27.same_trades(a, []))


if __name__ == "__main__":
    unittest.main()
