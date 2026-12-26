"""Tests Roll-Scan: liest nie ueber das Ende von DEV hinaus (Pruefbericht A1, F7). Synthetischer Katalog, keine Marktdaten."""
import json
import os
import sys
import tempfile
import unittest
from datetime import date, timedelta

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import globex  # noqa: E402
import roll_scan as rs  # noqa: E402


def trading_days(a: date, b: date) -> list[date]:
    out, d = [], a
    while d <= b:
        if globex.session(d).is_trading:
            out.append(d)
        d += timedelta(days=1)
    return out


class RollScanCapTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        root = self.tmp.name
        cat = []
        for i, d in enumerate(trading_days(date(2024, 6, 3), date(2024, 6, 28))):      # in DEV: mit Manifest
            rel = f"MNQ/MNQ.CONT/2024/{d.isoformat()}.parquet"
            os.makedirs(os.path.join(root, os.path.dirname(rel)), exist_ok=True)
            px = 20000.0 + i + (60.0 if d >= date(2024, 6, 14) else 0.0)                 # Sprung am Tag nach dem Roll
            with open(os.path.join(root, rel.replace(".parquet", ".manifest.json")), "w", encoding="utf-8") as f:
                json.dump({"ohlc": {"open": px, "close": px + 0.5}, "volume": 1000, "trades": 100}, f)
            cat.append({"tradingDay": d.isoformat(), "contract": "MNQ.CONT", "trades": 100, "path": rel})
        for d in trading_days(date(2024, 9, 3), date(2024, 9, 20)):                       # reserviert: ohne Manifest
            cat.append({"tradingDay": d.isoformat(), "contract": "MNQ.CONT", "trades": 100,
                        "path": f"MNQ/MNQ.CONT/2024/{d.isoformat()}.parquet"})
        with open(os.path.join(root, "catalog.json"), "w", encoding="utf-8") as f:
            json.dump({"days": cat}, f)
        self.root = root

    def tearDown(self):
        self.tmp.cleanup()

    def test_never_reads_after_dev_end(self):
        res = rs.scan(self.root)                       # wuerde bei gelesenen Septembertagen am fehlenden Manifest scheitern
        self.assertTrue(res)
        self.assertTrue(all(r["cmeRollDate"] <= rs.ALLOWED_END for r in res))
        self.assertTrue(all(x["day"] <= rs.ALLOWED_END for r in res for x in r["days"]))

    def test_end_after_allowed_is_refused(self):
        with self.assertRaises(ValueError):
            rs.scan(self.root, end="2024-07-01")

    def test_earlier_end_drops_rolls_whose_window_crosses_it(self):
        res = rs.scan(self.root, end="2024-06-14")     # Fenster R-2..R+3 des Juni-Rolls reicht ueber den 14.06.
        self.assertEqual(res, [])


if __name__ == "__main__":
    unittest.main()
