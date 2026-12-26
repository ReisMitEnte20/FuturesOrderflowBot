"""Tests fuer die NEXUS-Stressauswertung (nur synthetische Daten)."""
import os
import sys
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
GE = os.path.normpath(os.path.join(HERE, "..", "genesis-engine"))
for pth in (HERE, GE):
    if pth not in sys.path:
        sys.path.insert(0, pth)
import nexus_core as nc  # noqa: E402
import nexus_core_stress as ns  # noqa: E402
from test_nexus_core import FEE, TV, build, ctx, n1_segs  # noqa: E402


class StressTests(unittest.TestCase):
    def test_variants_shift_fill_and_entry_time(self):
        D = build(n1_segs())
        sig = nc.day_signals(D, ctx(), {"N1-FULL": nc.CONFIGS["N1-FULL"]})["N1-FULL"]
        v = ns.run_variants(D, sig, TV, FEE)
        self.assertEqual(set(v), set(ns.VARIANTS))
        b = v["base"][0]
        self.assertEqual(b, nc.execute(D, sig, TV, FEE)[0])                        # Basis = Kernlauf
        for k in ("slip2", "slip3", "slip5"):
            self.assertEqual(v[k][0]["fill"], b["fill"] + ns.VARIANTS[k][0] - 1)
        for k in ("lat250", "lat500", "lat1000", "lat2000"):
            self.assertGreaterEqual(v[k][0]["entry_ts"], b["T"] + int(ns.VARIANTS[k][1] * 1_000_000))

    def test_drawdown_and_best_days(self):
        self.assertEqual(ns.max_drawdown([10, -5, -7, 20, -30]), 30.0)
        self.assertEqual(ns.max_drawdown([]), 0.0)
        self.assertEqual(ns.without_best({"a": 5.0, "b": -1.0, "c": 9.0}, 1), 4.0)
        self.assertEqual(ns.hour_bucket("2021-03-10", nc.et_ns("2021-03-10", 13, 59)), "13-14")
        self.assertEqual(ns.hour_bucket("2021-03-10", nc.et_ns("2021-03-10", 15, 0)), "15+")

    def test_summary_structure(self):
        R = {"2021-03-10": {"q": 1.1, "d20": 800.0, "variants": {k: [] for k in ns.VARIANTS}}}
        x = {"T": nc.et_ns("2021-03-10", 11, 31), "side": 1, "net": 12.0, "reason": "target"}
        R["2021-03-10"]["variants"]["base"] = [x]
        rep = ns.summarize(R, ["2021-03-10"])
        self.assertEqual(rep["variants"]["base"]["trades"], 1)
        self.assertEqual(rep["structure"]["tageszeit"], {"11-12": {"trades": 1, "net": 12.0, "win": 1}})


if __name__ == "__main__":
    unittest.main()
