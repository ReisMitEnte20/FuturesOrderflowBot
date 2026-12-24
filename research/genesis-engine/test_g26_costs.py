"""Tests fuer G26 (Kostenmodell-Messung) und die Post-hoc-Sensitivitaet. Synthetisch, ohne Marktdaten."""
import json
import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import g26_costs as g  # noqa: E402
import g26_sensitivity as gs  # noqa: E402

T0 = np.datetime64("2026-12-22T15:00:00", "ns").astype(np.int64)   # 10:00 ET (RTH)
MS = 1_000_000


def tr_of(rows):
    """rows: (t_ms_offset, price_ticks, aggressor +1/-1)."""
    t = np.array([T0 + r[0] * MS for r in rows], np.int64)
    return {"seq": np.arange(len(rows), dtype=np.int64), "t": t, "p": np.array([r[1] for r in rows], np.int64),
            "v": np.ones(len(rows), np.int64), "d": np.array([r[2] for r in rows], np.int64)}


class ParseTest(unittest.TestCase):
    def test_parse_trade_bbo_skip_dom_and_count_broken(self):
        lines = ['{"type":"hello","instrument":"MNQH7","tickSize":0.25}',
                 '{"type":"bbo","seq":1,"t":"2026-12-22T15:00:00.0000000Z","side":"Bid","p":100.00,"v":3}',
                 '{"type":"bbo","seq":2,"t":"2026-12-22T15:00:00.0000000Z","side":"Ask","p":100.25,"v":4}',
                 '{"type":"dom","seq":3,"t":"2026-12-22T15:00:00.0000000Z","side":"Bid","p":99.75,"v":9}',
                 '{"type":"trade","seq":4,"t":"2026-12-22T15:00:00.1000000Z","r":"x","p":100.25,"v":1,"d":"Buy"}',
                 '{"type":"trade","seq":5,"t":"2026-12-22T15:00:00.2']
        d = g.parse_lines(lines)
        self.assertEqual(d["brokenLines"], 1)
        self.assertEqual(list(d["trades"]["p"]), [401]); self.assertEqual(list(d["trades"]["d"]), [1])
        self.assertEqual(list(d["bbo"]["side"]), [-1, 1]); self.assertEqual(list(d["bbo"]["p"]), [400, 401])
        self.assertEqual(d["hello"]["instrument"], "MNQH7")


class ModelTest(unittest.TestCase):
    def setUp(self):
        # Verkauf 100 @0ms, Kauf 101 @50ms, Verkauf 99 @300ms, Kauf 102 @400ms
        self.tr = tr_of([(0, 100, -1), (50, 101, 1), (300, 99, -1), (400, 102, 1)])

    def test_fill_A_first_trade_plus_one_tick(self):
        E = np.array([T0 + 10 * MS, T0 + 10 * MS]); side = np.array([1, -1])
        self.assertEqual(list(g.fill_A(self.tr, E, side)), [102, 100])           # erster Trade 101 -> +1 / -1

    def test_fill_A_none_after(self):
        self.assertLess(g.fill_A(self.tr, np.array([T0 + 999 * MS]), np.array([1]))[0], -10 ** 8)

    def test_fill_B_next_same_side_aggressor(self):
        E = np.array([T0 + 60 * MS, T0 + 60 * MS]); side = np.array([1, -1])
        self.assertEqual(list(g.fill_B(self.tr, E, side)), [102, 99])

    def test_quotes_at_time_and_bias_sign(self):
        bb = {"seq": np.array([1, 2, 3]), "t": np.array([T0, T0, T0 + 100 * MS]), "side": np.array([-1, 1, 1]),
              "p": np.array([100, 101, 102]), "v": np.array([1, 1, 2])}
        q = g.Quotes(bb)
        px, ok, bid, ask = g.fill_C(q, np.array([T0 + 50 * MS, T0 + 150 * MS]), np.array([1, 1]))
        self.assertEqual(list(px), [101, 102]); self.assertTrue(ok.all())
        self.assertEqual(list(g.bias(np.array([103, 100]), np.array([101, 101]), np.array([1, -1]))), [2, 1])


class TradeBasedTest(unittest.TestCase):
    def test_roll_recovers_spread_with_iid_sides(self):
        rng = np.random.default_rng(1)
        for spread in (1, 2):
            d = np.where(rng.random(40000) < 0.5, 1, -1)
            p = 1000 + (d > 0) * spread                                         # Mid konstant, Kauf am Ask, Verkauf am Bid
            tr = tr_of([(i * 10, int(p[i]), int(d[i])) for i in range(len(d))])
            parts = g.trade_spread_parts(tr, np.ones(len(d), bool))
            self.assertAlmostEqual(g.roll_spread(parts["dp0"], parts["dp1"]), spread, delta=0.05)
            self.assertAlmostEqual(float(parts["bounce"].mean()), spread, delta=1e-9)

    def test_burst_first(self):
        tr = tr_of([(0, 1, 1), (0, 2, 1), (0, 2, -1), (5, 3, -1)])
        self.assertEqual(list(g.burst_first(tr)), [True, False, True, True])

    def test_same_side_and_bias_formula(self):
        tr = tr_of([(100, 100, 1), (200, 99, -1)])
        s = g.same_side_first(tr, np.array([T0, T0, T0 + 150 * MS]), np.array([1, -1, -1]), 0)
        self.assertEqual(list(s), [1.0, 0.0, 1.0])
        self.assertEqual(g.bias_A_tradebased(1.0, 1.0), 1.0)
        self.assertEqual(g.bias_A_tradebased(0.0, 1.0), 0.0)
        self.assertAlmostEqual(g.bias_A_tradebased(0.5, 1.0), 0.5)

    def test_rth_mask_december(self):
        t = np.array([np.datetime64("2026-12-22T14:30:00", "ns"), np.datetime64("2026-12-22T14:29:59", "ns"),
                      np.datetime64("2026-12-22T20:59:59", "ns"), np.datetime64("2026-12-22T21:00:00", "ns")]).astype(np.int64)
        self.assertEqual(list(g.rth_mask_fast(t)), [True, False, True, False])


class HistTest(unittest.TestCase):
    def test_rth_mask_day_dst(self):
        t = np.array([np.datetime64("2022-07-01T13:30:00", "ns"), np.datetime64("2022-07-01T13:29:59", "ns"),
                      np.datetime64("2022-01-03T14:30:00", "ns"), np.datetime64("2022-01-03T14:29:00", "ns")]).astype(np.int64)
        self.assertEqual(list(g.rth_mask_day(t[:2], "2022-07-01")), [True, False])
        self.assertEqual(list(g.rth_mask_day(t[2:], "2022-01-03")), [True, False])

    def test_hist_day_on_synthetic_bounce(self):
        rng = np.random.default_rng(3)
        n = 30000; d = np.where(rng.random(n) < 0.5, 1, -1)
        t0 = np.datetime64("2022-07-01T14:00:00", "ns").astype(np.int64)
        tr = {"t": t0 + np.arange(n, dtype=np.int64) * 100 * MS, "p": (2000 + (d > 0)).astype(np.int64), "d": d.astype(np.int64)}
        r = g.hist_day(tr, "2022-07-01", np.random.default_rng(4), n_random=2000)
        self.assertAlmostEqual(r["roll"], 1.0, delta=0.05)
        self.assertAlmostEqual(r["biasA"], 0.5, delta=0.06)


class SensitivityTest(unittest.TestCase):
    SAV = {"RTH": {"H": 0.45, "T": 0.5, "C": 0.2, "B": 0.8, "S0": 1.0}, "NIGHT": {"H": 0.4, "T": 0.4, "C": -0.1, "B": 0.6, "S0": 1.0}}

    def test_adjust_per_side_session(self):
        trades = [{"net": 10.0, "qty": 1, "entryRth": True, "exitRth": True},
                  {"net": -5.0, "qty": 2, "entryRth": False, "exitRth": True}]
        r = gs.adjust(trades, self.SAV)
        self.assertAlmostEqual(r["S1"]["net"], 5.0)
        self.assertAlmostEqual(r["T"]["net"], 5.0 + (0.5 + 0.5) * 0.5 + (0.4 + 0.5) * 0.5 * 2)
        self.assertAlmostEqual(r["S0"]["net"], 5.0 + 1.0 + 2.0)
        self.assertEqual(r["trades"], 2); self.assertAlmostEqual(r["rthShareSides"], 0.75)

    def test_side_rth_et(self):
        self.assertTrue(gs.side_rth_et("2021-03-02 09:30:00")); self.assertFalse(gs.side_rth_et("2021-03-02 16:00:00"))
        self.assertTrue(gs.side_rth_et("2021-03-02 15:59:00")); self.assertFalse(gs.side_rth_et("2021-03-02 09:29:00"))

    def test_savings_from_report_keys(self):
        rep = {"lat100ms": {s: {"tradeBased": {"biasA_aggressorMethod": {"random": 0.5}},
                                "random": {"biasA": {"mean": 0.2}, "biasB": {"mean": -0.6}}} for s in ("RTH", "NIGHT")}}
        sv = gs.savings_from_report(rep)
        self.assertEqual(sv["RTH"]["T"], 0.5); self.assertAlmostEqual(sv["RTH"]["B"], 0.8); self.assertEqual(sv["NIGHT"]["C"], 0.2)
        self.assertEqual(sv["RTH"]["H"], 0.5)                                     # ohne Historie = Live-Wert
        sv = gs.savings_from_report(rep, {"days": [{"biasA": 0.3}, {"biasA": 0.5}, {"day": "x", "skipped": "y"}]})
        self.assertAlmostEqual(sv["RTH"]["H"], 0.4); self.assertEqual(sv["NIGHT"]["H"], 0.5)


if __name__ == "__main__":
    unittest.main()
