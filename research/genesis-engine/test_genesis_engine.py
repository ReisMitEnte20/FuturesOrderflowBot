"""Tests der GENESIS-Research-Engine (4RxV, Features, Backtest, Risiko). Start: python -m unittest test_genesis_engine"""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import rangexv as rx  # noqa: E402

S = 1_000_000_000


def run(prices_pts, scale, sides=None, vols=None):
    """Preise in Punkten -> Ticks (0,25)."""
    pt = [round(p * 4) for p in prices_pts]
    n = len(pt)
    return rx.build_session(pt, vols or [1] * n, sides or [1] * n, [i * S for i in range(n)], scale)


class RangeXvTests(unittest.TestCase):
    # Scale 2: G = 0,5 Punkte, R = 2 Punkte
    def test_first_bar_closes_only_strictly_beyond_open_plus_r(self):
        b = run([100.0, 102.0, 102.5], 2)          # 102 = Grenze (schliesst nicht), 102.5 > 102 -> Abschluss
        self.assertEqual(len(b), 2)
        self.assertEqual((b[0].o, b[0].c, b[0].h), (400, 408, 410))   # Close = Grenze, Docht bis Bruchtrade (R5/R6)
        self.assertEqual(b[0].v, 2)                # Bruchtrade-Volumen NICHT in alter Kerze (R10)
        self.assertEqual((b[1].o, b[1].v, b[1].closed_by), (410, 1, "session_end"))

    def test_second_session_bar_uses_own_open_plus_minus_r(self):
        # R13: Kerze 2 (Open 102.5) hat Grenzen 100.5/104.5 - NICHT Oprev-Regel (die gaebe unten 98)
        b = run([100.0, 102.5, 100.0], 2)
        self.assertEqual(len(b), 3)
        self.assertEqual((b[1].o, b[1].c), (410, 402))   # 100.0 < 100.5 -> Abschluss nach unten

    def test_reversal_from_third_bar_needs_oprev_minus_r(self):
        # Kerzen 1,2 aufwaerts; Kerze 3 Open 105.0 (= Oprev + R + 1 Stufe, Normalfall), Oprev = Open Kerze 2 = 102.5; unten = 102.5 - 2 = 100.5
        # -> 100.5 (auf der Grenze) schliesst nicht, 100.0 schon; Umkehr also erst 2R + 2 Stufen unter Open (R4)
        b = run([100.0, 100.5, 102.5, 103.0, 105.0, 100.5], 2)
        self.assertEqual(len(b), 3)
        self.assertEqual(b[2].closed_by, "session_end")
        b = run([100.0, 100.5, 102.5, 103.0, 105.0, 100.0], 2)
        self.assertEqual(b[2].closed_by, "down")
        self.assertEqual(b[2].c, round(100.5 * 4))
        self.assertEqual(b[2].o - b[3].o, 2 * 8 + 2 * 2)     # 2R + 2 Stufen in Ticks (R = 8, Stufe = 2)

    def test_gap_closes_exactly_once(self):
        b = run([100.0, 130.0], 2)                  # Sprung ueber viele Stufen -> genau ein Abschluss (R8)
        self.assertEqual(len(b), 2)
        self.assertEqual((b[0].c, b[0].h, b[1].o), (408, 520, 520))

    def test_raster_rounds_down(self):
        b = run([100.25, 100.75], 2)                 # Scale 2: 100.25 -> 100.0, 100.75 -> 100.5
        self.assertEqual((b[0].o, b[0].h), (400, 402))

    def test_bid_ask_delta_ticks(self):
        b = run([100.0, 100.0, 100.5], 2, sides=[1, -1, -1], vols=[3, 5, 2])
        self.assertEqual((b[0].ask, b[0].bid, b[0].delta, b[0].ticks, b[0].v), (3, 7, -4, 3, 10))

    def test_session_end_close_is_last_trade(self):
        b = run([100.0, 101.0, 100.5], 2)
        self.assertEqual((len(b), b[0].c, b[0].closed_by), (1, 402, "session_end"))


class RegisterTests(unittest.TestCase):
    def setUp(self):
        import tempfile
        import research_register as R
        self.R = R; self.log = os.path.join(tempfile.mkdtemp(), "log.jsonl")

    def test_optimization_only_in_dev(self):
        self.assertEqual(self.R.check_use("2021-01-04", "2024-06-28", "optimization"), ["DEV"])
        for a, b in (("2024-07-01", "2024-07-31"), ("2025-01-02", "2025-01-31"), ("2026-02-02", "2026-02-27"),
                     ("2020-03-02", "2020-03-31"), ("2024-06-03", "2024-07-12")):
            with self.assertRaises(self.R.RegisterViolation):
                self.R.check_use(a, b, "optimization")

    def test_final_block_opens_only_once(self):
        self.R.log_experiment("S", "c1", {}, "2025-01-02", "2025-12-31", "final_once", {"n": 0}, log_path=self.log)
        with self.assertRaises(self.R.RegisterViolation):
            self.R.log_experiment("S", "c2", {}, "2025-01-02", "2025-12-31", "final_once", {"n": 0}, log_path=self.log)

    def test_forward_period_is_reserved(self):
        with self.assertRaises(self.R.RegisterViolation):
            self.R.check_use("2026-12-14", "2026-12-18", "development")

    def test_register_is_frozen_and_unchanged(self):
        v = self.R.verify_freeze()
        self.assertTrue(v["frozen"]); self.assertTrue(v["ok"], v)


def _load_json(path):
    with open(path, encoding="utf-8") as fh:
        return __import__("json").load(fh)


REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
FEE = os.path.join(REPO, "config", "fees", "amp-rithmic-mnq.example.json")
INS = os.path.join(REPO, "config", "instruments", "mnq.example.json")
RISK = {"maxOpenPositions": 1, "maxContracts": 2, "maxRiskPerTradeUsd": 100, "dailyLossLimitUsd": 300}


def walk(n, seed, start=40000):
    import random
    r = random.Random(seed); p = [start]
    for _ in range(n - 1):
        p.append(p[-1] + r.choice((-3, -2, -1, -1, 0, 1, 1, 2, 3)))
    return p


class FeatureTests(unittest.TestCase):
    def test_features_do_not_depend_on_future_bars(self):
        import math
        import features as fe
        a = walk(6000, 1); b = a[:3000] + walk(3000, 99, a[2999])        # gleiche Vergangenheit, andere Zukunft
        ba = run([x / 4 for x in a], 2); bb = run([x / 4 for x in b], 2)
        k = next(i for i, x in enumerate(ba) if x.i0 >= 3000) - 1        # letzte Kerze, deren Bruch vor dem Unterschied liegt
        self.assertGreater(k, 30)
        fa = fe.FeatureEngine(window=30); fb = fe.FeatureEngine(window=30)
        for i in range(k):
            x = fa.on_bar(ba[i]); y = fb.on_bar(bb[i])
            for key in x:
                same = (x[key] == y[key]) or (math.isnan(x[key]) and math.isnan(y[key]))
                self.assertTrue(same, (i, key))

    def test_time_of_day_profile_uses_only_previous_days(self):
        import math
        import features as fe
        e = fe.FeatureEngine(window=5)
        bars = run([x / 4 for x in walk(3000, 3)], 2)
        first = [e.on_bar(x)["todRelVolume"] for x in bars]
        self.assertTrue(all(math.isnan(v) for v in first))             # am ersten Tag keine Vergleichshistorie
        for _ in range(4):                                             # Referenz erst ab 5 abgeschlossenen Vortagen
            e.end_of_day(); e.on_bar(bars[0])
            self.assertTrue(math.isnan(e.on_bar(bars[0])["todRelVolume"]))
        e.end_of_day()
        self.assertFalse(math.isnan(e.on_bar(bars[0])["todRelVolume"]))


class RiskTests(unittest.TestCase):
    def setUp(self):
        from risk import RiskManager, TradeSignal
        self.rm = RiskManager(dict(RISK), 0.5); self.S = TradeSignal

    def test_incomplete_config_fails_closed(self):
        from risk import RiskManager
        with self.assertRaises(ValueError):
            RiskManager({"maxContracts": 1}, 0.5)
        with self.assertRaises(ValueError):
            RiskManager(dict(RISK), 0)

    def test_rejections(self):
        S = self.S
        self.assertFalse(self.rm.check(S("m", 1, 100, 101, 120)).approved)        # Stop ueber Einstieg (long)
        self.assertFalse(self.rm.check(S("m", -1, 100, 99, 80)).approved)         # Stop unter Einstieg (short)
        self.assertFalse(self.rm.check(S("m", 1, 100, 90, 95)).approved)          # Ziel auf falscher Seite
        self.assertFalse(self.rm.check(S("m", 0, 100, 90, 120)).approved)         # keine Richtung
        self.assertFalse(self.rm.check(S("m", 1, 100, 90, 120, contracts=3)).approved)
        self.assertFalse(self.rm.check(S("m", 1, 1000, 700, None)).approved)     # 300 Ticks * 0,5 = 150 > 100
        self.assertTrue(self.rm.check(S("m", 1, 100, 90, 120)).approved)

    def test_one_position_globally_and_daily_loss_limit(self):
        S = self.S
        self.rm.on_open()
        self.assertFalse(self.rm.check(S("andere", -1, 100, 110, 90)).approved)
        self.rm.on_close(-290.0)
        self.assertFalse(self.rm.check(S("m", 1, 100, 70, 120)).approved)        # 290 + 15 Risiko > 300
        self.assertTrue(self.rm.check(S("m", 1, 100, 90, 120)).approved)         # 290 + 5 <= 300
        self.rm.on_close(-20.0)
        self.assertFalse(self.rm.check(S("m", 1, 100, 98, 120)).approved)        # Tagesgrenze erreicht
        self.rm.new_day()
        self.assertTrue(self.rm.check(S("m", 1, 100, 90, 120)).approved)

    def test_trading_window_requires_known_time(self):
        from risk import RiskManager
        rm = RiskManager(dict(RISK, tradingWindowsUtcMin=[[870, 1200]]), 0.5)
        s = self.S("m", 1, 100, 90, 120)
        self.assertFalse(rm.check(s, None).approved)
        self.assertFalse(rm.check(s, 860).approved)
        self.assertTrue(rm.check(s, 900).approved)


class Once:
    """Testsstrategie: ein Signal an Kerze `at` (Stop/Ziel als Abstand in Ticks)."""
    name = "once"

    def __init__(self, at, side, stop, target):
        self.at = at; self.side = side; self.sl = stop; self.tp = target

    def on_bar(self, bar, f, ctx):
        from risk import TradeSignal
        if ctx["barIndex"] != self.at:
            return None
        return TradeSignal("once", self.side, bar.c, bar.c - self.side * self.sl,
                           None if self.tp is None else bar.c + self.side * self.tp, 1, bar.t_last)

    def manage(self, pos, bar, f):
        return None

    def end_of_day(self):
        pass


class BacktestTests(unittest.TestCase):
    def setUp(self):
        import backtest as bt
        from risk import RiskManager
        self.bt = bt; self.cost = bt.CostModel.from_config(FEE, INS)
        self.risk = RiskManager(dict(RISK), self.cost.tick_value)

    def sim(self, ticks, strat):
        n = len(ticks)
        return self.bt.simulate_day("2021-03-01", ticks, [1] * n, [1] * n, [i * S for i in range(n)], strat, self.risk,
                                    self.cost, 2)

    def test_costs_come_from_config(self):
        import json
        f = _load_json(FEE); i = _load_json(INS)
        self.assertEqual(self.cost.tick_value, i["tickValue"])
        self.assertEqual(self.cost.slippage_ticks, round(f["estimatedSlippageTicks"]))
        self.assertGreater(self.cost.fees_per_side, 0)

    # Scale 2: R = 8 Ticks. Kerze 0 bricht beim Trade 410 (Index 5) -> Einstieg beim NAECHSTEN Trade (Index 6)
    def test_entry_next_trade_plus_slippage_and_target_needs_one_tick_beyond(self):
        slip = self.cost.slippage_ticks
        ticks = [400, 402, 404, 406, 408, 410, 411, 414, 416, 418]
        e_px = 411 + slip; tgt = 408 + 12 + (e_px - 408)                   # Ziel relativ zum Fuellpreis verschoben
        ticks += [tgt, tgt, tgt + 1, tgt + 2, tgt + 3]
        tr = self.sim(ticks, Once(0, 1, 10, 12))
        self.assertEqual(len(tr), 1); x = tr[0]
        self.assertEqual((x.entry_idx, x.entry_px), (6, e_px))
        self.assertEqual((x.reason, x.exit_px, x.exit_idx), ("target", tgt, ticks.index(tgt + 1)))
        self.assertAlmostEqual(x.net_usd, 12 * self.cost.tick_value - self.cost.round_trip_fees(1), places=6)

    def test_stop_fill_uses_gap_price_minus_slippage(self):
        slip = self.cost.slippage_ticks
        ticks = [400, 402, 404, 406, 408, 410, 411, 409, 380, 381, 382]
        x = self.sim(ticks, Once(0, 1, 10, 40))[0]
        self.assertEqual((x.reason, x.exit_idx, x.exit_px), ("stop", 8, 380 - slip))
        self.assertLess(x.net_usd, 0)

    def test_session_end_closes_at_last_trade(self):
        slip = self.cost.slippage_ticks
        ticks = [400, 402, 404, 406, 408, 410, 411, 412, 413, 412]
        x = self.sim(ticks, Once(0, 1, 10, None))[0]
        self.assertEqual((x.reason, x.exit_idx, x.exit_px), ("session_end", 9, 412 - slip))

    def test_no_signal_on_unfinished_last_bar(self):
        self.assertEqual(self.sim([400, 401, 402, 403], Once(0, 1, 10, 12)), [])

    def test_random_entry_negative_control_and_independent_recalculation(self):
        import verify_trades as vt
        ticks = walk(20000, 7)
        n = len(ticks); ts = [i * S for i in range(n)]
        tr = self.bt.simulate_day("2021-03-01", ticks, [1] * n, [1] * n, ts, self.bt.RandomEntry(0.3, 12, 16, 5),
                                  self.risk, self.cost, 2)
        self.assertGreater(len(tr), 20)
        from dataclasses import asdict
        rows = [asdict(x) for x in tr]
        costs = vt.load_costs(FEE, INS)
        self.assertEqual(vt.verify_day(rows, ticks, ts, costs), [])
        rows[3]["net_usd"] += 1.0; rows[5]["exit_px"] += 1
        self.assertGreaterEqual(len(vt.verify_day(rows, ticks, ts, costs)), 2)

    def test_run_period_refuses_optimization_outside_dev(self):
        import tempfile
        import research_register as R
        log = os.path.join(tempfile.mkdtemp(), "log.jsonl")
        with self.assertRaises(R.RegisterViolation):
            self.bt.run_period(None, "", "2025-01-02", "2025-01-31", "optimization", Once(0, 1, 10, 12), self.risk,
                               self.cost, 2, "c", {}, log_path=log)
        self.assertFalse(os.path.exists(log))


if __name__ == "__main__":
    unittest.main()
