"""Tests Studie 41 (synthetische Daten, keine Marktdaten): Beta, Spread-z ohne Blick in die Zukunft, Ein-/Ausstiegsregeln,
Groesse, Paar-PnL mit Kosten, Fuellung, Gate, VAL-Sperre."""
import os
import sys
import tempfile
import unittest
from collections import deque

import numpy as np

os.environ.setdefault("FOB_STUDY41_OUT", tempfile.mkdtemp(prefix="s41test_"))
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study38 as s38  # noqa: E402
import study41 as s41  # noqa: E402

DAY = "2022-03-01"
NS = b6.NS
N = s38.GRID_S + 1
T0 = b6.et_ns(DAY, 9, 30)
COST = {"MNQ": (0.5, 0.5), "ES": (1.25, 0.5)}


class Beta(unittest.TestCase):
    def test_slope_and_minimum_data(self):
        rng = np.random.default_rng(0)
        hist = deque(maxlen=5)
        for _ in range(5):
            re = rng.normal(0, 1e-3, 390); rn = 1.2 * re + rng.normal(0, 1e-4, 390)
            hist.append((rn, re))
        self.assertAlmostEqual(s41.beta_from(hist), 1.2, delta=0.02)
        self.assertTrue(np.isnan(s41.beta_from(deque(list(hist)[:4]))))                     # weniger als 5 Tage
        short = deque([(h[0][:100], h[1][:100]) for h in hist])
        self.assertTrue(np.isnan(s41.beta_from(short)))                                      # weniger als 1000 Beobachtungen

    def test_minute_returns(self):
        P = np.full(N, 100.0); P[60:] = 110.0; P[120:] = np.nan
        r = s41.minute_returns({"P": P})
        self.assertEqual(len(r), 390); self.assertAlmostEqual(r[0], np.log(1.1)); self.assertTrue(np.isnan(r[1]))


class SpreadZ(unittest.TestCase):
    def test_z_on_minute_closes_uses_only_the_trailing_window(self):
        k = np.arange(N); x = 0.001 * np.sin(k / 600.0); x[6000] = 0.01                      # Minute 100
        PN = 1000.0 * np.exp(x); PE = np.full(N, 1000.0)
        s, z = s41.spread_z(PN, PE, 1.3)
        self.assertEqual(len(s), 391); self.assertAlmostEqual(s[100], 0.01)
        w = x[::60][41:101]
        self.assertAlmostEqual(z[100], (w[-1] - w.mean()) / w.std(), places=6)
        self.assertTrue(np.isnan(z[:59]).all()); self.assertTrue(np.isfinite(z[59]))
        PN2 = PN.copy(); PN2[1200] = np.nan                                                    # Minute 20 fehlt
        _, z2 = s41.spread_z(PN2, PE, 1.3)
        self.assertTrue(np.isnan(z2[79])); self.assertAlmostEqual(z2[80], z[80]); self.assertAlmostEqual(z2[100], z[100])


class Signals(unittest.TestCase):
    def test_entries_exits_and_busy(self):
        z = np.zeros(391)
        z[50] = 2.6                                                      # vor 10:30 -> ignoriert
        z[70] = 2.6; z[71:80] = 1.0; z[80] = 0.4                         # Ziel
        z[100] = -2.6; z[101:110] = -3.0; z[110] = -3.6                  # Stop
        z[150] = 2.7; z[151:215] = 1.5; z[170] = 2.6                     # Zeit; Kreuzung bei 170 waehrend der Position ignoriert
        z[330] = 2.6; z[331:340] = 1.5                                   # Glattstellung
        self.assertEqual(s41.signals(z, 333), [(70, -1, 80, "target"), (100, 1, 110, "stop"), (150, -1, 210, "time"), (330, -1, 333, "flat")])

    def test_sensitivity_threshold(self):
        z = np.zeros(391); z[70] = 2.1; z[71] = 0.2
        self.assertEqual(s41.signals(z, 333), [])
        self.assertEqual(s41.signals(z, 333, 2.0), [(70, -1, 71, "target")])


class Money(unittest.TestCase):
    def test_size_and_pair_pnl(self):
        self.assertEqual(s41.n_mes(1.2, 64000, 18000, COST), 3)          # 1,2 * 2 * 64000 * 0,5 / (18000 * 1,25) = 3,41
        self.assertEqual(s41.n_mes(0.1, 64000, 18000, COST), 1)
        self.assertAlmostEqual(s41.pair_pnl(-1, 3, 64000, 63980, 18000, 18004, COST), 20.5)
        self.assertAlmostEqual(s41.pair_pnl(-1, 3, 64000, 63980, 18000, 18004, COST, 2.0), 6.0)

    def test_fill_latency(self):
        T = s12.Ticks(DAY, np.array([T0 + 10 * NS, T0 + 10 * NS + 50_000_000, T0 + 10 * NS + 150_000_000]), np.array([5, 6, 7]),
                      np.ones(3, np.int64), np.ones(3, np.int64))
        self.assertEqual(s41.fill(T, {"g": T0 + np.arange(N, dtype=np.int64) * NS}, 10), (T0 + 10 * NS + 150_000_000, 7))


class DayTrades(unittest.TestCase):
    def test_integration_minute_index_fills_and_pnl(self):
        k = np.arange(N)
        pn = (64000 + np.round(3 * np.sin(k / 300.0)) + 40 * ((k >= 6000) & (k < 6600))).astype(np.int64)
        pe = (18000 + np.round(np.sin(k / 450.0))).astype(np.int64)
        t = T0 + k * NS
        T = {"MNQ": s12.Ticks(DAY, t, pn, np.ones(N, np.int64), np.ones(N, np.int64)),
             "ES": s12.Ticks(DAY, t, pe, np.ones(N, np.int64), np.ones(N, np.int64))}
        g = T0 + k * NS
        G = {"MNQ": {"P": pn.astype(float), "g": g}, "ES": {"P": pe.astype(float), "g": g}}
        tr = s41.day_trades(T, G, 1.3, DAY, COST, 2.5)
        _, z = s41.spread_z(G["MNQ"]["P"], G["ES"]["P"], 1.3)
        self.assertGreater(len(tr), 0)
        t0 = tr[0]
        self.assertEqual((t0["k"], t0["side"]), (6000, -1)); self.assertEqual(t0["z"], round(float(z[100]), 3))
        pen, pee = pn[6001], pe[6001]; pxn, pxe = pn[t0["ko"] + 1], pe[t0["ko"] + 1]          # Fuellung = Trade der naechsten Sekunde
        self.assertAlmostEqual(t0["net"], s41.pair_pnl(-1, t0["nMes"], pen, pxn, pee, pxe, COST))
        self.assertEqual(t0["nMes"], s41.n_mes(1.3, pn[6000], pe[6000], COST))
        self.assertTrue(all(x["ko"] % 60 == 0 and x["k"] % 60 == 0 for x in tr))


class Gates(unittest.TestCase):
    def test_gate_and_val(self):
        st = {"trades": 150, "tDay": 2.5, "meanDayUsd": 4.0}
        ok5 = [{"netUsd": x} for x in (1, 1, 1, 1, 1, -1, -1)]
        self.assertTrue(s41.gate(st, ok5, {"netUsd": 1})["passed"])
        self.assertFalse(s41.gate(st, [{"netUsd": x} for x in (1, 1, 1, 1, -1, -1, -1)], {"netUsd": 1})["passed"])
        self.assertFalse(s41.gate(st, ok5, {"netUsd": -1})["passed"])
        self.assertFalse(s41.gate({**st, "tDay": 1.9}, ok5, {"netUsd": 1})["passed"])
        self.assertTrue(s41.val_verdict({"meanDayUsd": 1, "tDay": 1.7}, {"netUsd": 1})["passed"])
        self.assertFalse(s41.val_verdict({"meanDayUsd": 1, "tDay": 1.6}, {"netUsd": 1})["passed"])

    def test_val_fail_closed(self):
        import research_register as rr
        with self.assertRaises(rr.RegisterViolation):
            s41._guard_period("VAL")


if __name__ == "__main__":
    unittest.main()
