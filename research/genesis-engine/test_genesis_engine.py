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


if __name__ == "__main__":
    unittest.main()
