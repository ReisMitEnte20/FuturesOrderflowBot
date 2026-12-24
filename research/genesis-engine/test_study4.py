"""Studie 4: Kausalitaet, Trade-Through-Fill, Ausstiegs-Paritaet. Start: python -m unittest test_study4"""
import copy
import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study4 as s4  # noqa: E402
import fastexec as fx  # noqa: E402
import tickengine as te  # noqa: E402
from risk import RiskManager  # noqa: E402

DAY = "2022-03-01"
NS = s4.NS


def synth(day=DAY, seed=1, n=120000):
    start, end = s4.s2.session_bounds(day)
    rng = np.random.default_rng(seed)
    t = np.sort(rng.integers(start + NS, end - NS, size=n)).astype(np.int64)
    steps = rng.choice(np.array([-1, 0, 0, 1]), size=n)
    # mittelwertrueckkehrende Komponente -> wiederholte Tests derselben Niveaus
    x = np.cumsum(steps).astype(float)
    p = (60000 + x - 0.0 * x + 30 * np.sin(np.arange(n) / 900.0)).astype(np.int32)
    return p, t


class Study4Tests(unittest.TestCase):
    def test_swings(self):
        bars = {"s": np.array([0, 10, 70, 100, 140, 200, 300]), "hi": np.array([5, 9, 20, 8, 7, 6, 5]),
                "lo": np.array([5, 9, 20, 8, 7, 6, 5]), "last": np.zeros(7, np.int64), "end_i": np.arange(1, 8)}
        sw = s4.swings(bars, 400)
        highs = [(c, L) for c, L, s in sw if s == -1]
        self.assertIn((70 + 60, 20), highs)                     # Hoch 20 in Sekunde 70, bestaetigt in 130
        self.assertNotIn((10 + 60, 9), highs)                   # 20 folgt innerhalb 60 s
        lows = [(c, L) for c, L, s in sw if s == 1]
        self.assertIn((0 + 60, 5), lows)

    def test_swing_tie_right_not_confirmed(self):
        bars = {"s": np.array([100, 130]), "hi": np.array([10, 10]), "lo": np.array([10, 10]), "last": np.zeros(2, np.int64),
                "end_i": np.arange(1, 3)}
        highs = [(c, L) for c, L, s in s4.swings(bars, 400) if s == -1]
        self.assertEqual(highs, [(190, 10)])                    # nur das spaetere (rechts strikt groesser verlangt)

    def test_trade_through_fill(self):
        start, end = s4.s2.session_bounds(DAY)
        cost = s4.p1._cost()
        T0 = start + 3600 * NS
        # Short-Limit bei E=100: Trade genau bei 100 fuellt NICHT, erst 101
        t = np.array([T0, T0 + NS, T0 + 2 * NS, T0 + 3 * NS, T0 + 4 * NS, T0 + 5 * NS, T0 + 6 * NS], dtype=np.int64)
        p = np.array([95, 100, 100, 101, 95, 90, 85], dtype=np.int64)
        o = {"i": 0, "side": -1, "L": 101, "E": 100, "stop": 107, "tgt": 86, "b": 1}
        recs, st, fills = s4.run_limit(p, t, [o], cost, 1, 0, None, None, (0, 0))
        self.assertEqual(st["filled"], 1); self.assertEqual(fills[0][1], 3)      # Fill-Trade = Index 3 (101)
        self.assertEqual(recs[0][7], "target")                                     # 85 <= 86-1
        self.assertEqual(recs[0][9], 14)
        # nur Beruehrung bei E: kein Fill, Verfall
        p2 = np.array([95, 100, 100, 99, 95, 90, 85], dtype=np.int64)
        recs, st, _ = s4.run_limit(p2, t, [o], cost, 1, 0, None, None, (0, 0))
        self.assertEqual(st["filled"], 0); self.assertEqual(st["expired"], 1)
        # Fill nach Ablauf der 120 s zaehlt nicht
        t3 = t.copy(); t3[3:] += 200 * NS
        recs, st, _ = s4.run_limit(p, t3, [o], cost, 1, 0, None, None, (0, 0))
        self.assertEqual(st["filled"], 0)
        # Fill-Trade jenseits des Stops -> Stop sofort (konservativ), Slippage auf den Stop
        p4 = np.array([95, 99, 99, 110, 95, 90, 85], dtype=np.int64)
        recs, st, _ = s4.run_limit(p4, t, [o], cost, 1, 0, None, None, (0, 0))
        self.assertEqual(recs[0][7], "stop"); self.assertEqual(recs[0][9], 100 - 111)

    def test_exit_parity_with_fastexec(self):
        p, t = synth(seed=5)
        cost = s4.p1._cost()
        rng = np.random.default_rng(2)
        idx = np.sort(rng.choice(np.arange(1000, len(p) - 5000), size=40, replace=False))
        for slip, lat in ((1, 250), (2, 0)):
            for i in idx:
                side = int(rng.choice((-1, 1)))
                stop = int(p[i]) - side * int(rng.integers(5, 15))
                sig = te.Signal(side, te.StopSpec("STRUCTURAL_ABSOLUTE", price=stop), te.TargetSpec("FIXED_TICKS", ticks=14),
                                contracts=1, max_hold_ms=s4.HOLD_MS)
                cfg = s4.s2._cfg(cost, slip, lat, None, None)
                trs = fx.run_signals(DAY, p, t, [(int(i), sig)], RiskManager(s4.RISK, cost.tick_value), cfg, "X")
                if not trs:
                    continue
                tr = trs[0]
                f = tr.entry_idx if hasattr(tr, "entry_idx") else int(np.searchsorted(t, tr.entry_ts, "left"))
                j, px, why, mfe, mae = s4.exit_path(p, t, f, tr.entry_px, side, tr.stop_initial, tr.target_px,
                                                    tr.entry_ts + s4.HOLD_MS * 1_000_000, None, slip, False)
                self.assertEqual((int(t[j]), px, why, mfe, mae), (tr.exit_ts, tr.exit_px, tr.reason, tr.mfe_ticks, tr.mae_ticks))

    def test_book_state_machine(self):
        bk = s4.Book(False)
        bk.add(100, -1, 0)                                      # Widerstand 100
        now = 0
        seq = [(90, 80), (100, 95), (90, 84), (99, 93), (106, 98)]
        res = []
        for hi, lo in seq:
            now += NS; res.append(bk.step(hi, lo, now))
        # Balken 1: fav 20 -> entfernt; Balken 2: Beruehrung; Balken 3: fav 16 -> Abprall b=1; Balken 4: Annaeherung (adv -1)
        self.assertEqual(res[3], [(100, -1, 1)])
        self.assertEqual(bk.stats[(0, "bounce")], 1)
        self.assertEqual(len(bk.L), 0)                          # Balken 5: Durchbruch (adv 6) -> geloescht
        self.assertEqual(bk.stats[(1, "break")], 1)

    def test_no_order_without_prior_bounce(self):
        bk = s4.Book(False); bk.add(100, -1, 0)
        out = [bk.step(hi, lo, (k + 1) * NS) for k, (hi, lo) in enumerate([(90, 80), (98, 95), (99, 96)])]
        self.assertEqual(out, [[], [], []])                     # b = 0 -> nicht scharf

    def test_orders_prefix_causal(self):
        p, t = synth(seed=7)
        books = (s4.Book(False), s4.Book(True))
        full = s4.day_orders(DAY, p, t, copy.deepcopy(books), 0)
        self.assertGreater(len(full[0]), 0); self.assertGreater(len(full[1]), 0)
        start, _ = s4.s2.session_bounds(DAY)
        for frac in (0.3, 0.55, 0.8):
            cut = int(start + frac * (t[-1] - start))
            k = int(np.searchsorted(t, cut, "left"))
            pre = s4.day_orders(DAY, p[:k], t[:k], copy.deepcopy(books), 0)
            for bi in (0, 1):
                self.assertEqual([o for o in full[bi] if o["i"] < k], pre[bi], f"Praefix {frac} Buch {bi}")
        for o in full[0]:                                       # Entscheidung erst nach der ausloesenden Sekunde
            sec_dec = (int(t[o["i"]]) - start) // NS; sec_prev = (int(t[o["i"] - 1]) - start) // NS
            self.assertGreater(sec_dec, sec_prev)
            self.assertEqual(o["E"], o["L"] + o["side"]); self.assertEqual(o["stop"], o["L"] - o["side"] * s4.STOP_BEYOND)
            self.assertEqual(o["side"] * (o["tgt"] - o["E"]), s4.TARGET); self.assertGreaterEqual(o["b"], 1)

    def test_placebo_shift(self):
        self.assertIn(s4.placebo_sign(20220301, 123, -1), (-1, 1))
        signs = {s4.placebo_sign(20220301, u, -1) for u in range(50)}
        self.assertEqual(signs, {-1, 1})

    def test_run_day_and_control(self):
        p, t = synth(seed=7)
        books = (s4.Book(False), s4.Book(True))
        o_r, o_p = s4.day_orders(DAY, p, t, books, 0)
        out = s4.run_day(DAY, p, t, o_r, o_p, s4.p1._cost())
        self.assertEqual(sorted(out["G06/LIM"]["CTRL"]), s4.SEEDS)
        st = out["G06/LIM"]["stats"]["M0"]
        self.assertEqual(st["placed"], st["filled"] + st["expired"])
        for var in s4.VARIANTS:
            for r in out[var]["M0"]:
                self.assertLessEqual(r[6] - r[5], s4.HOLD_MS * 10 ** 6 + 60 * 10 ** 9)
        self.assertLessEqual(len(out["G06/MKT"]["M0"]), len(out["G06/LIM"]["M0"]))
        for r in out["G06/LIM"]["M0"]:
            self.assertLessEqual(r[12], -1)                     # Fill nur bei Durchdruck -> MAE mindestens -1 Tick


if __name__ == "__main__":
    unittest.main()
