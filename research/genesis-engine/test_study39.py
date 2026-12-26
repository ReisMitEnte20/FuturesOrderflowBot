"""Tests Studie 39 (synthetische Ticks, keine Marktdaten): Nachrichtenminute, Normierung, Schock, Filter, Ein-/Ausstieg,
Kosten, Auswahl nur auf DEV-A, Bestaetigung, Test-Urteil, Sperren."""
import os
import sys
import tempfile
import unittest
from collections import deque

import numpy as np

os.environ.setdefault("FOB_STUDY39_OUT", tempfile.mkdtemp(prefix="s39test_"))
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study39 as s39  # noqa: E402

DAY = "2022-03-10"
NS = b6.NS
A = b6.et_ns(DAY, 8, 30)


def ticks(rows):
    """rows = (Sekunden relativ zu 08:30:00, Preis, Volumen, Seite)."""
    rows = sorted(rows, key=lambda r: r[0])
    t = np.array([A + int(r[0] * NS) for r in rows], np.int64)
    return s12.Ticks(DAY, t, np.array([r[1] for r in rows]), np.array([r[2] for r in rows]), np.array([r[3] for r in rows]))


def news_rows(jump=40, sides=(1, 1, -1)):
    rows = [(-30, 1000, 1, 1), (0, 1000, 1, -1)]                       # letzter Trade bis 08:30:00 exakt
    rows += [(10, 1000 + jump // 2, 5, sides[0]), (30, 1000 + jump, 3, sides[1]), (59.5, 1000 + jump, 1, sides[2])]
    rows += [(60 + k, 1000 + jump + (k // 60), 1, 1) for k in range(0, 4000, 1)]
    return rows


class Shock(unittest.TestCase):
    def test_r1_delta_and_window(self):
        s = s39.shock(ticks(news_rows(40)), DAY)
        self.assertEqual(s["r1"], 40)                                    # 1040 (bis 08:31:00) - 1000 (bis 08:30:00)
        self.assertEqual(s["delta1"], 5 + 3 - 1 + 1)                     # Trades in (08:30:00, 08:31:00], inkl. 08:31:00
        self.assertEqual(s["b"], b6.et_ns(DAY, 8, 31))

    def test_stale_price_before_release_is_rejected(self):
        rows = [(-700, 1000, 1, 1)] + [(10 + k, 1010, 1, 1) for k in range(100)]
        self.assertIsNone(s39.shock(ticks(rows), DAY))

    def test_zscore_needs_20_days(self):
        h = deque([10] * 19, maxlen=20)
        self.assertIsNone(s39.zscore(40, h))
        h.append(10)
        self.assertEqual(s39.zscore(40, h), 4.0)
        self.assertEqual(s39.zscore(5, deque([0] * 20)), 5.0)            # Median mindestens 1 Tick


class Day(unittest.TestCase):
    def test_event_conf_and_trades(self):
        T = ticks(news_rows(40))
        r, absr = s39.day_instr(T, DAY, deque([10] * 20), (0.5, 0.5))
        self.assertEqual(absr, 40)
        self.assertTrue(r["event"]); self.assertTrue(r["conf"]); self.assertEqual(r["d"], 1)
        te, tx, pe, px = r["trades"][300]
        self.assertEqual(te, b6.et_ns(DAY, 8, 31) + 1 * NS)              # erster Trade ab 08:31:00 + 100 ms
        self.assertEqual(tx, te + 301 * NS)                              # erster Trade ab Einstieg + 300 s + 100 ms
        self.assertEqual(px - pe, 5)                                     # Preis steigt 1 Tick je Minute

    def test_small_move_no_event_and_against_delta_not_conf(self):
        r, _ = s39.day_instr(ticks(news_rows(25)), DAY, deque([10] * 20), (0.5, 0.5))
        self.assertFalse(r["event"]); self.assertEqual(r["trades"], {})
        r2, _ = s39.day_instr(ticks(news_rows(40, sides=(-1, -1, 1))), DAY, deque([10] * 20), (0.5, 0.5))
        self.assertTrue(r2["event"]); self.assertFalse(r2["conf"])      # Delta -5 -3 +1 +1 < 0 gegen r1 > 0

    def test_warmup_day_not_ok(self):
        r, absr = s39.day_instr(ticks(news_rows(40)), DAY, deque([10] * 5), (0.5, 0.5))
        self.assertFalse(r["ok"]); self.assertEqual(absr, 40)            # zaehlt trotzdem fuer die Normierung

    def test_net(self):
        self.assertEqual(s39.net_usd(1, 1000, 1020, "CONT", 0.5, 0.5), (20 - 4) * 0.5 - 1.0)
        self.assertEqual(s39.net_usd(1, 1000, 1020, "REV", 0.5, 0.5), (-20 - 4) * 0.5 - 1.0)


def fake_days(start, n, pnl, conf=True):
    """pnl: {"MNQ": f(i), "ES": f(i)} Ticks fuer CONT bei jeder Dauer."""
    import datetime as dt
    d0 = dt.date.fromisoformat(start); out = []
    for i in range(n):
        day = (d0 + dt.timedelta(days=i)).isoformat()
        r = {"day": day, "instr": {}}
        for k in s39.INSTR:
            if k in pnl:
                tr = {h: (0, 0, 1000, 1000 + int(pnl[k](i))) for h in s39.HORIZONS}
                r["instr"][k] = {"ok": True, "event": True, "conf": conf, "d": 1, "tv": 0.5, "fee": 0.5, "trades": tr}
            else:
                r["instr"][k] = {"ok": True, "event": False}
        out.append(r)
    return out


class Selection(unittest.TestCase):
    def test_select_confirm_verdict(self):
        good = {"MNQ": lambda i: 20 + i % 7, "ES": lambda i: 12 + i % 5}
        days = fake_days("2021-01-01", 100, good, conf=False)
        res = s39.select(days)
        self.assertEqual(res["selected"], "ALL|300|CONT")                # CONF ohne Trades -> unzulaessig
        t = {c["key"]: c for c in res["table"]}
        self.assertFalse(t["CONF|300|CONT"]["eligible"]); self.assertEqual(len(res["table"]), 16)
        self.assertTrue(s39.confirm(fake_days("2023-01-01", 60, good), "ALL|300|CONT")["passed"])
        self.assertFalse(s39.confirm(fake_days("2023-01-01", 60, good), "ALL|300|REV")["passed"])
        td = fake_days("2019-06-01", 80, good) + fake_days("2020-01-01", 80, good)
        self.assertTrue(s39.test_verdict(td, "ALL|300|CONT")["passed"])

    def test_one_instrument_only_not_eligible(self):
        days = fake_days("2021-01-01", 100, {"MNQ": lambda i: 50 + i % 3, "ES": lambda i: -20 + i % 2})
        self.assertIsNone(s39.select(days)["selected"])


class Guards(unittest.TestCase):
    def test_test_period_fail_closed_without_gate(self):
        import research_register as rr
        with self.assertRaises(rr.RegisterViolation):
            s39._guard_period("TEST")

    def test_chunk_warmup(self):
        days = [f"d{i:03d}" for i in range(100)]
        w, m = s39.chunk_days(2, 4, days)
        self.assertEqual(m[0], "d050"); self.assertEqual(len(w), 20)


if __name__ == "__main__":
    unittest.main()
