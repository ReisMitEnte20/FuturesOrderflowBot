"""Tests fuer NEXUS MTF-V1.0 (research/nexus/mtf_bars.py): Kausalitaet, Praefix-Invarianz, Footprint. Nur synthetische Daten."""
import os
import random
import sys
import unittest

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
import mtf_bars as mb  # noqa: E402

MS = 1_000_000


def session(seed, n=6000):
    r = random.Random(seed)
    t = []; p = []; v = []; s = []
    x = 1_700_000_000 * mb.NS; px = 80000
    for _ in range(n):
        x += r.choice((0, 0, 1, 5, 30, 200, 900, 4000)) * MS
        px += r.choice((-2, -1, 0, 0, 0, 1, 2)) if r.random() < 0.97 else r.choice((-12, 12))
        t.append(x); p.append(px); v.append(r.choice((1, 1, 1, 2, 3, 5, 10, 40))); s.append(r.choice((1, -1, 1, -1, 0)))
    return np.array(t, np.int64), np.array(p, np.int64), np.array(v, np.int64), np.array(s, np.int64)


def builders():
    return {
        "S1": lambda t, p, v, s: mb.time_bars(t, p, v, s, mb.NS),
        "M1": lambda t, p, v, s: mb.time_bars(t, p, v, s, mb.MIN_NS),
        "M3": lambda t, p, v, s: mb.time_bars(t, p, v, s, 3 * mb.MIN_NS),
        "M5": lambda t, p, v, s: mb.time_bars(t, p, v, s, 5 * mb.MIN_NS),
        "M15": lambda t, p, v, s: mb.time_bars(t, p, v, s, 15 * mb.MIN_NS),
        "M60": lambda t, p, v, s: mb.time_bars(t, p, v, s, 60 * mb.MIN_NS),
        "T100": lambda t, p, v, s: mb.tick_bars(t, p, v, s, 100),
        "V500": lambda t, p, v, s: mb.volume_bars(t, p, v, s, 500),
        "R10": lambda t, p, v, s: mb.range_bars(t, p, v, s, 10),
        "4RxV_s1": lambda t, p, v, s: mb.rangexv_bars(t, p, v, s, 4, 1),
        "4RxV_s4": lambda t, p, v, s: mb.rangexv_bars(t, p, v, s, 4, 4),
        "6RxV_s2": lambda t, p, v, s: mb.rangexv_bars(t, p, v, s, 6, 2),
    }


class PrefixInvarianceTests(unittest.TestCase):
    def test_closed_bars_identical_with_truncated_data(self):
        checks = 0
        for seed in range(12):
            t, p, v, s = session(seed)
            r = random.Random(seed)
            full = {k: f(t, p, v, s) for k, f in builders().items()}
            for _ in range(8):
                k_cut = r.randrange(50, len(t) - 2)
                T = int(t[k_cut]) + r.choice((0, 0, MS // 3))
                m = t <= T
                for name, f in builders().items():
                    cut = f(t[m], p[m], v[m], s[m])
                    kf = mb.closed_count(full[name], T); kc = mb.closed_count(cut, T)
                    self.assertEqual(kf, kc, (seed, name, T))
                    for fld in mb.FIELDS:
                        np.testing.assert_array_equal(full[name][fld][:kf], cut[fld][:kc], err_msg=f"{seed} {name} {fld}")
                    ff = mb.forming(t, p, v, s, full[name], T); fc = mb.forming(t[m], p[m], v[m], s[m], cut, T)
                    self.assertEqual(ff, fc, (seed, name))
                    checks += 1
        self.assertGreater(checks, 1000)

    def test_closed_bars_never_contain_future_trades(self):
        t, p, v, s = session(99)
        for name, f in builders().items():
            b = f(t, p, v, s)
            for T in t[::97]:
                k = mb.closed_count(b, int(T))
                if k:
                    self.assertLessEqual(int(t[b["i1"][k - 1]]), int(T), name)
                    self.assertLessEqual(int(b["avail"][k - 1]), int(T), name)


class SemanticsTests(unittest.TestCase):
    def test_trade_on_boundary_belongs_to_next_time_bar(self):
        t = np.array([0, 30, 60, 61], np.int64) * mb.NS
        b = mb.time_bars(t, [1, 2, 3, 4], [1, 1, 1, 1], [1, -1, 1, 1], mb.MIN_NS)
        self.assertEqual(b["n"].tolist(), [2, 2])
        self.assertEqual(b["avail"].tolist(), [60 * mb.NS, 120 * mb.NS])
        self.assertEqual(mb.closed_count(b, 60 * mb.NS - 1), 0)
        self.assertEqual(mb.closed_count(b, 60 * mb.NS), 1)

    def test_rangexv_closed_only_at_breaking_trade(self):
        t, p, v, s = session(7)
        b = mb.rangexv_bars(t, p, v, s, 4, 1)
        self.assertTrue(np.all(b["avail"][:-1] == b["t0"][1:]))
        self.assertEqual(int(b["avail"][-1]), int(mb.NEVER))
        bc = mb.rangexv_bars(t, p, v, s, 4, 1, session_complete=True, session_end_ns=int(t[-1]) + 1)
        self.assertEqual(int(bc["avail"][-1]), int(t[-1]) + 1)

    def test_volume_bar_closes_with_filling_trade(self):
        t = np.arange(6, dtype=np.int64) * mb.NS
        b = mb.volume_bars(t, [1] * 6, [3, 3, 4, 2, 2, 1], [1] * 6, 10)
        self.assertEqual(b["v"].tolist(), [10, 5])
        self.assertEqual(int(b["avail"][0]), 2 * mb.NS)
        self.assertEqual(int(b["avail"][1]), int(mb.NEVER))

    def test_footprint_sums_match_bars(self):
        t, p, v, s = session(3)
        for name in ("M1", "4RxV_s4", "R10"):
            b = builders()[name](t, p, v, s)
            fp = mb.footprint(b, p, v, s)
            bid = np.bincount(fp["bar"], weights=fp["bid"], minlength=len(b["i0"])).astype(np.int64)
            ask = np.bincount(fp["bar"], weights=fp["ask"], minlength=len(b["i0"])).astype(np.int64)
            np.testing.assert_array_equal(bid, b["sell"], err_msg=name)
            np.testing.assert_array_equal(ask, b["buy"], err_msg=name)

    def test_rangexv_matches_reference_engine(self):
        import rangexv as rx
        t, p, v, s = session(11)
        ref = rx.build_session(p, v, s, t, 2, 4)
        b = mb.rangexv_bars(t, p, v, s, 4, 2)
        self.assertEqual(len(ref), len(b["o"]))
        self.assertEqual([x.c for x in ref], b["c"].tolist())
        self.assertEqual([x.ask - x.bid for x in ref], b["delta"].tolist())


if __name__ == "__main__":
    unittest.main()
