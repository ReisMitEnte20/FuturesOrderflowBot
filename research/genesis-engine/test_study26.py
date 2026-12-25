"""Offline-Tests fuer study26 (synthetische Ticks, keine Marktdaten).  python -I -m unittest test_study26"""
import os
import sys
import types
import unittest

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import study26 as s26  # noqa: E402


def fake_bars(prices, svs, splits, rlo_a, closed=None):
    """Kerzen aus Tickliste: splits = Startindex je Kerze. Kerze 0 ist die Absorptionskerze (Tief rlo_a)."""
    p = np.array(prices, np.int64); sv = np.array(svs, np.int64); t = np.arange(len(p), dtype=np.int64) * 1_000_000_000
    i0 = np.array(splits, np.int64); i1 = np.r_[i0[1:], len(p)] - 1
    o = np.array([(p[a] // 4) * 4 for a in i0], np.int64)
    rlo = np.array([p[a:b + 1].min() for a, b in zip(i0, i1)], np.int64); rlo[0] = rlo_a
    rhi = np.array([p[a:b + 1].max() for a, b in zip(i0, i1)], np.int64)
    B = types.SimpleNamespace(n=len(i0), i0=i0, i1=i1, o=o, rlo=rlo, rhi=rhi,
                              closed=np.ones(len(i0), bool) if closed is None else np.array(closed, bool))
    return p, t, sv, B


class Study26Tests(unittest.TestCase):
    def test_grid(self):
        ids = s26.config_ids()
        self.assertEqual(len(ids), 32)
        self.assertEqual(len(s26.FAMILIES), 4)
        self.assertTrue(all(sum(1 for c in ids if s26.family(c) == f) == 8 for f in s26.FAMILIES))

    def test_flip_level(self):
        self.assertEqual(s26.flip_level(320.0, "POS"), 1)
        self.assertEqual(s26.flip_level(101.0, "Q25"), 26)

    def test_live_flip_long(self):
        # Kerze 1: Verkaeufer druecken das Delta auf -30, dann drehen Kaeufer ins Plus, Kerze wird gruen -> Einstieg am Trade 5 der Kerze
        p, t, sv, B = fake_bars([100, 102] + [108, 106, 104, 104, 108, 112, 113], [0, 0] + [-10, -10, -10, 5, 20, 10, 5], [0, 2], 100)
        r = s26.live_flip(p, t, sv, B, 0, 1, lambda g: 20.0, "POS", 0, 10**18)
        self.assertIsNotNone(r)
        k, g, qf, xmin, xk, struct = r
        self.assertEqual((k, g, xmin, xk, struct), (2 + 5, 1, -30, 5, 104))   # Tief der Flip-Kerze

    def test_live_flip_needs_green_candle(self):
        # Delta dreht ins Plus, aber der Rasterpreis bleibt <= Open -> kein Flip
        p, t, sv, B = fake_bars([100, 102] + [108, 106, 104, 104, 108, 109], [0, 0] + [-10, -10, -10, 5, 20, 10], [0, 2], 100)
        self.assertIsNone(s26.live_flip(p, t, sv, B, 0, 1, lambda g: 20.0, "POS", 0, 10**18))

    def test_live_flip_invalidated_before_flip(self):
        # Tief der Absorptionskerze (100) um >= 4 Ticks unterschritten (95), bevor der Flip kommt -> ungueltig
        p, t, sv, B = fake_bars([100, 102] + [108, 95, 104, 104, 108, 112, 113], [0, 0] + [-10, -10, -10, 5, 20, 10, 5], [0, 2], 100)
        self.assertIsNone(s26.live_flip(p, t, sv, B, 0, 1, lambda g: 20.0, "POS", 0, 10**18))

    def test_live_flip_threshold_and_window(self):
        p, t, sv, B = fake_bars([100, 102] + [108, 106, 104, 104, 108, 112, 113], [0, 0] + [-10, -10, -10, 5, 20, 10, 5], [0, 2], 100)
        self.assertIsNone(s26.live_flip(p, t, sv, B, 0, 1, lambda g: 31.0, "POS", 0, 10**18))      # Min-Delta -30 > -31
        self.assertIsNone(s26.live_flip(p, t, sv, B, 0, 1, lambda g: 20.0, "POS", 0, t[7]))       # Flip-Trade ausserhalb
        self.assertIsNone(s26.live_flip(p, t, sv, B, 0, 1, lambda g: float("nan"), "POS", 0, 10**18))   # kein Quantil

    def test_live_flip_short_is_mirrored(self):
        p, t, sv, B = fake_bars([200, 198] + [192, 194, 196, 196, 192, 188, 187], [0, 0] + [10, 10, 10, -5, -20, -10, -5], [0, 2], 0)
        B.rhi[0] = 200
        r = s26.live_flip(p, t, sv, B, 0, -1, lambda g: 20.0, "POS", 0, 10**18)
        self.assertIsNotNone(r)
        self.assertEqual((r[0], r[3], r[4], r[5]), (2 + 5, 30, -5, 196))      # echte Deltawerte: Max +30, dann -5

    def test_flip_in_later_bar_and_open_bar_stops(self):
        # Kerze 1 ohne Flip (abgeschlossen), Kerze 2 mit Flip -> g = 2; ist Kerze 1 nicht abgeschlossen -> None
        pr = [100, 102] + [104, 105] + [108, 106, 104, 104, 108, 112]
        sv = [0, 0] + [1, 1] + [-10, -10, -10, 5, 20, 10]
        p, t, s, B = fake_bars(pr, sv, [0, 2, 4], 100)
        r = s26.live_flip(p, t, s, B, 0, 1, lambda g: 20.0, "POS", 0, 10**18)
        self.assertEqual((r[0], r[1]), (4 + 5, 2))
        p, t, s, B = fake_bars(pr, sv, [0, 2, 4], 100, closed=[True, False, True])
        self.assertIsNone(s26.live_flip(p, t, s, B, 0, 1, lambda g: 20.0, "POS", 0, 10**18))

    def test_vwap_retests(self):
        vw = np.full(10, 1000.0)
        rlo = np.array([1010, 1003, 1002, 1045, 1001]); rhi = rlo + 10
        i1 = np.arange(5); closed = np.ones(5, bool); t0 = np.arange(5) + 100
        ev = s26.vwap_retests(rlo, rhi, i1, closed, t0, vw, 0)
        self.assertEqual(ev, [(1, 1, 996, 1004), (4, 1, 996, 1004)])
        self.assertEqual(s26.vwap_retests(rlo, rhi, i1, closed, t0, vw, 10**9), [])            # erst ab 09:30


if __name__ == "__main__":
    unittest.main()
