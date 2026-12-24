import json
import os
import sys
import tempfile
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import xmarket as x  # noqa: E402


class Days(unittest.TestCase):
    def test_good_and_common_days(self):
        root = tempfile.mkdtemp()
        def put(instr, day, status):
            d = os.path.join(root, instr, f"{instr}.CONT", day[:4]); os.makedirs(d, exist_ok=True)
            open(os.path.join(d, f"{day}.parquet"), "wb").close()
            json.dump({"status": status}, open(os.path.join(d, f"{day}.manifest.json"), "w"))
        put("MNQ", "2023-01-03", "COMPLETE_SINGLE_SOURCE"); put("MNQ", "2023-01-04", "COMPLETE_SINGLE_SOURCE")
        put("MNQ", "2023-01-05", "PARTIAL")
        put("ES", "2023-01-04", "COMPLETE_SINGLE_SOURCE"); put("ES", "2023-01-05", "COMPLETE_SINGLE_SOURCE")
        self.assertEqual(x.good_days("MNQ", "2023-01-01", "2023-12-31", root), ["2023-01-03", "2023-01-04"])
        self.assertEqual(x.common_days("MNQ", "ES", "2023-01-01", "2023-12-31", root), ["2023-01-04"])
        self.assertEqual(x.good_days("MES", "2023-01-01", "2023-12-31", root), [])
        with self.assertRaises(ValueError):
            x.tick_path("NQX", "2023-01-04", root)


class Grid(unittest.TestCase):
    def test_last_price_no_lookahead(self):
        t = np.array([10, 20, 30]); p = np.array([100, 101, 102])
        np.testing.assert_array_equal(x.last_price_at(t, p, np.array([5, 10, 25, 30, 99])), [np.nan, 100, 101, 102, 102])

    def test_signed_volume(self):
        t = np.array([1, 2, 3, 7, 8]); s = np.array([1, -1, 1, 1, 0]); v = np.array([5, 2, 1, 4, 9])
        np.testing.assert_array_equal(x.signed_volume_between(t, s, v, np.array([3, 6, 10])), [4, 0, 4])


class Signals(unittest.TestCase):
    def test_rel_divergence(self):
        pa = np.array([100.0, 101.0, 102.0, 103.0]); pb = np.array([100.0, 100.0, 100.0, 100.0])
        d = x.rel_divergence(pa, pb, 2)
        self.assertTrue(np.isnan(d[:2]).all())
        self.assertAlmostEqual(d[2], np.log(1.02)); self.assertAlmostEqual(d[3], np.log(103 / 101))

    def test_smt(self):
        ha = np.array([10, 11, 12, 13]); hb = np.array([10, 11, 12, 11])     # a neues Hoch, b nicht (Schritt 3)
        la = np.array([5, 5, 5, 5]); lb = np.array([5, 5, 5, 4])              # b neues Tief, a nicht (Schritt 3)
        bear, bull = x.smt_flags(ha, la, hb, lb, 3)
        self.assertEqual(bear.tolist(), [False, False, False, True])
        self.assertEqual(bull.tolist(), [False, False, False, True])


if __name__ == "__main__":
    unittest.main()
