import os
import sys
import unittest

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study23 as s  # noqa: E402
import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402

NS, MIN_NS = s.NS, s.MIN_NS
D = "2023-03-02"


def walk(seed=0, n=40000, start=None):
    rng = np.random.default_rng(seed)
    t0 = start or b6.et_ns(D, 9, 30)
    t = t0 + np.cumsum(rng.integers(50, 900, n)).astype(np.int64) * 1_000_000
    p = 50000 + np.cumsum(rng.choice([-1, 0, 1], n, p=[0.3, 0.4, 0.3])).astype(np.int64)
    return t, p


class Grid(unittest.TestCase):
    def test_counts(self):
        self.assertEqual(len(s.BASES), 8); self.assertEqual(len(s.COMBOS), 40); self.assertEqual(len(s.rules()), 33)


class Helpers(unittest.TestCase):
    def test_running(self):
        k = np.array([1, 1, 2, 2, 2, 5]); x = np.array([1., 2, 3, 4, -10, 7])
        np.testing.assert_array_equal(s.running_in_bucket(k, x), [1, 3, 3, 7, -3, 7])

    def test_minute_closes(self):
        t0 = 0; t = np.array([10, 50, 130, 170]) * NS; p = np.array([5, 6, 7, 8])
        c, last = s.minute_closes(t, p, t0, 4)
        np.testing.assert_array_equal(c[:3], [6, 6, 8]); np.testing.assert_array_equal(last[:3], [1, 1, 3])


class Manager(unittest.TestCase):
    """Gleichheit mit fastexec (Ziel, EOD, Break-even) auf zufaelligen Signalen eines Zufallspfads."""

    def _fx(self, t, p, k, side, stop_px, tgt, be):
        import fastexec as fx
        import tickengine as te
        from risk import RiskManager
        tv, fee = b6._cost()
        mg = te.Management(be_after_r=1.0, cost_be=True) if be else te.Management()
        cfg = te.EngineConfig(scale=4, tick_value=tv, fees_per_side=fee, slippage_ticks=1, latency_ms=100.0, min_contracts=1,
                              max_contracts=1, flat_ts=int(t[-1] - 600 * NS), management=mg)
        sig = te.Signal(side, te.StopSpec("STRUCTURAL_ABSOLUTE", price=int(stop_px), ticks=0),
                        te.TargetSpec("STRUCTURAL_TARGET", price=int(tgt)) if tgt is not None else te.TargetSpec(), contracts=1)
        tr = fx.run_signals(D, p, t, [(k, sig)], RiskManager(s12._RISK, tv), cfg, "T")
        return tr[0] if tr else None

    def test_equal_fastexec(self):
        tv, fee = b6._cost(); rng = np.random.default_rng(1); n_cmp = 0
        for seed in range(6):
            t, p = walk(seed)
            flat = int(t[-1] - 600 * NS)
            for _ in range(25):
                k = int(rng.integers(100, len(p) - 2000)); side = int(rng.choice([-1, 1])); dist = int(rng.integers(8, 60))
                sp = int(p[k]) - side * dist
                for mode in ("tgt", "eod", "be"):
                    f = max(int(np.searchsorted(t, t[k] + s.LAT_NS, "left")), k + 1); fill = int(p[f]) + side
                    tgt = fill + side * 2 * abs(fill - sp) if mode == "tgt" else None
                    a = s.manage(t, p, k, side, sp, tgt, flat, tv, fee, be_r=1.0 if mode == "be" else None)
                    b = self._fx(t, p, k, side, sp, tgt, mode == "be")
                    if a is None:
                        continue
                    self.assertIsNotNone(b)
                    self.assertEqual((a["fill_i"], a["fill"], a["exit_i"], a["exit"]), (b.entry_idx, b.entry_px, b.exit_idx, b.exit_px), mode)
                    self.assertAlmostEqual(a["net"], b.net_usd, places=4); n_cmp += 1
        self.assertGreater(n_cmp, 300)

    def test_trailing_moves_stop(self):
        tv, fee = b6._cost()
        t = (np.arange(200) * NS + b6.et_ns(D, 10, 0)).astype(np.int64)
        p = np.concatenate([np.full(5, 100), np.arange(100, 160), np.full(5, 160), np.arange(160, 130, -1), np.full(100, 130)]).astype(np.int64)
        # Long ab k=2, Stop 80; BE bei +R (R=21 -> 121); Trailing-Ereignis bei Index 70 auf 150
        r = s.manage(t, p, 2, 1, 80, None, int(t[-1]), tv, fee, be_r=1.0, trail_events=[(70, 150)])
        self.assertEqual(r["reason"], "stop"); self.assertEqual(r["stop_last"], 150); self.assertEqual(r["exit"], 149)
        r2 = s.manage(t, p, 2, 1, 80, None, int(t[-1]), tv, fee, be_r=None, trail_events=None)
        self.assertEqual(r2["reason"], "flat_time")
        r3 = s.manage(t, p, 2, 1, 80, None, int(t[-1]), tv, fee, be_r=5.0, trail_events=[(70, 150)])   # vor BE kein Trailing
        self.assertEqual(r3["reason"], "flat_time")

    def test_swing(self):
        t0 = b6.et_ns(D, 10, 0)
        lows = [100, 98, 95, 97, 99, 101]           # Tief bei Kerze 2, bestaetigt durch Kerze 3
        t, p = [], []
        for k, lo in enumerate(lows):
            for j in range(5):
                t.append(t0 + k * 5 * MIN_NS + j * 30 * NS); p.append(lo + j)
        t, p = np.array(t, np.int64), np.array(p, np.int64)
        ev = s.trail_swing(t, p, t0, 1, t0, t0 + 60 * MIN_NS)
        self.assertEqual(ev[0][1], 94); self.assertEqual(ev[0][0], 20)        # erster Trade nach Kerze 3


def ret_day(scenario):
    """Long-Ausbruch ueber ORH 40020 (OR 40000..40020, Range 20, tol 4 -> Zone 40020..40024)."""
    d = D; t0 = b6.et_ns(d, 9, 30); t, p, sd, v = [], [], [], []
    def add(sec, px, side=1, vol=1):
        t.append(t0 + int(sec * NS)); p.append(px); sd.append(side); v.append(vol)
    for k in range(15 * 60):                              # OR: Pendel 40000..40020
        add(k, 40000 + (k % 21), 1 if k % 2 else -1)
    for k in range(60):                                   # 09:45-09:46 Ausbruch auf 40040
        add(900 + k, 40021 + k // 3, 1, 2)
    if scenario == "reject":                              # sofort zurueck in die Range (Schluss 40010), dann "Retest" von unten
        for k in range(120): add(960 + k, 40010, -1)
        for k in range(120): add(1080 + k, 40022, 1, 30)
    else:
        for k in range(60): add(960 + k, 40035, 1)        # 09:46-09:47 haelt draussen
        for k in range(60): add(1020 + k, 40022, -1, 10 if scenario != "noabs" else 0)   # Retest von oben + Verkaeufer absorbiert
        for k in range(60): add(1080 + k, 40030 + k // 10, 1, 25 if scenario != "nomom" else 0)  # Momentum
    for k in range(3000): add(1200 + k, 40060 + (k % 7), 1 if k % 2 else -1)
    return s12.Ticks(d, np.array(t, np.int64), np.array(p, np.int64), np.array(v, np.int64), np.array(sd, np.int64))


class Retest(unittest.TestCase):
    def _entry(self, T, need_bub=False, thr_bub=1e9):
        t0 = b6.et_ns(D, 9, 30)
        c, last = s.minute_closes(T.t, T.p, t0, 390)
        sv = (T.s * T.v).astype(float)
        mr = s.running_in_bucket(s.minute_index(T.t, t0), sv); sr = s.running_in_bucket(T.t // NS, sv)
        lv = s.s22.or_levels(T.t, T.p, T.v, t0, t0 + 15 * MIN_NS)
        ib, side = s.s22.first_break(c, lv["orh"], lv["orl"], 15, 150)
        return s.ret2_entry(T.t, T.p, T.s, T.v, c, last, mr, sr, side, lv["orh"], lv["rng"], ib, 390, 100, 100, thr_bub, need_bub), lv

    def test_correct_retest(self):
        r, lv = self._entry(ret_day("ok"))
        self.assertIsNotNone(r); k, kt, ext = r
        T = ret_day("ok"); self.assertEqual(T.p[kt], 40022); self.assertEqual(ext, 40022); self.assertGreater(T.p[k], 40024)

    def test_rejected_breakout(self):
        self.assertIsNone(self._entry(ret_day("reject"))[0])          # Nutzer-Fall: Ablehnung + Retest von unten -> kein Trade

    def test_no_absorption_no_momentum(self):
        self.assertIsNone(self._entry(ret_day("noabs"))[0])
        self.assertIsNone(self._entry(ret_day("nomom"))[0])

    def test_bubble_needed(self):
        self.assertIsNone(self._entry(ret_day("ok"), need_bub=True, thr_bub=1e9)[0])
        self.assertIsNotNone(self._entry(ret_day("ok"), need_bub=True, thr_bub=20)[0])


class EndToEnd(unittest.TestCase):
    def test_day(self):
        T = ret_day("ok"); tv, fee = b6._cost()
        hist = [{"close": 40000 + i, "vah": 40100, "val": 39900, "poc": 40000, "dq90": 100.0, "dq97": 300.0, "sq999": 20.0,
                 "hvn": [(40200, 40210)], "rng15": 20, "rng30": 20} for i in range(20)]
        res = s.day_events(T, hist, tv, fee)
        ev15 = [e for e in res["events"] if s.BASES[e["b"]][0] == 15]
        self.assertTrue(ev15); self.assertTrue(all(e["f"] == 1 for e in ev15))
        self.assertTrue(all(e["bits"] & 1 for e in ev15))                                  # dtrend
        self.assertTrue(all(e["bits"] & 4 for e in ev15))                                  # hvn_clear (Zone weit weg)
        e = [x for x in ev15 if s.BASES[x["b"]] == (15, "D", "RLOW")][0]
        self.assertEqual(e["sp"], 40021)                                                   # Retest-Tief 40022 - 1
        self.assertIsNone(s.day_events(T, hist[:5], tv, fee)["ctx"])


if __name__ == "__main__":
    unittest.main()
