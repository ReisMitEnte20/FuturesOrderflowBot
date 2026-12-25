"""Tests Studie 32 (ES-2RxV-Port + Atlas): Parameter-Regel, Perioden-Shim, Kosten MES, LVN-Kopie - nur synthetische Daten."""
import json
import math
import os
import sys
import unittest
from datetime import date, timedelta

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study32 as s32  # noqa: E402
import study12 as s12  # noqa: E402

S14, S25, S26, S30 = s32.s14, s32.s25, s32.s26, s32.s30


def ramp_ticks(day: str = "2022-03-14", n: int = 400, start: int = 16000):
    """Streng steigender Preispfad (1 Tick je Trade), 1 Trade je Sekunde ab Sessionbeginn."""
    s0 = s32.bars1m.session_start_ns(day)
    t = s0 + np.arange(n, dtype=np.int64) * 10**9
    p = start + np.arange(n, dtype=np.int64)
    v = np.ones(n, np.int64)
    s = np.where(np.arange(n) % 2 == 0, 1, -1).astype(np.int64)
    return s12.Ticks(day, t, p, v, s), s0


class Study32Test(unittest.TestCase):
    def tearDown(self):
        s32.apply_params(s32.MNQ)                                     # Originalzustand fuer weitere Tests

    def test_es_rule_values(self):
        self.assertEqual([s32.es_value(x) for x in (1, 2, 3, 4, 5, 8, 40, 60)], [1, 1, 2, 2, 3, 4, 20, 30])
        want = {"ZONE_PAD": 2, "OUT_D": 4, "REARM_D": 20, "ABS_TOL": 2, "INVALID": 2, "STOP_TICKS": 2, "VPOC_AVOID": 4,
                "DIST_MIN": 2, "DIST_MAX": 30, "HVN_MINW": 3, "HVN_GAP": 2, "LVN_ARM": 4, "LVN_FAR": 20, "LVN_SEP": 2,
                "LVN_SPAN": 4, "OBST_MIN": 1, "STACK_PAD": 4, "period": 2, "partner_period": 4, "partner_lvl": 8}
        self.assertEqual({k: s32.ES[k] for k in want}, want)
        orig = {"ZONE_PAD": 4, "OUT_D": 8, "REARM_D": 40, "ABS_TOL": 4, "INVALID": 4, "STOP_TICKS": 4, "VPOC_AVOID": 8,
                "DIST_MIN": 4, "DIST_MAX": 60, "HVN_MINW": 5, "HVN_GAP": 3, "LVN_ARM": 8, "LVN_FAR": 40, "LVN_SEP": 4,
                "LVN_SPAN": 8, "OBST_MIN": 2, "STACK_PAD": 8, "period": 4, "partner_period": 2, "partner_lvl": 4}
        self.assertEqual({k: s32.MNQ[k] for k in orig}, orig)
        self.assertEqual((s32.ES["instr"], s32.ES["partner"], s32.MNQ["instr"], s32.MNQ["partner"]), ("ES", "MNQ", "MNQ", "ES"))

    def test_apply_params_sets_all_modules_and_restores(self):
        s32.apply_params(s32.ES)
        a = s32.active_params()
        for k in s32.TICK_PARAMS:
            self.assertEqual(a[k], s32.ES[k], k)
        self.assertEqual(a["s25_copies"], [2, 4, 20, 2, 2])
        self.assertEqual((S25.INSTR, S25.rx.period, S30.ES_PERIOD, S30.ES_LVL_TICKS), ("ES", 2, 4, 8))
        self.assertEqual(S14.hvn_zones.__defaults__, (80, 3, 2))
        self.assertEqual((S30.obstacle.__defaults__, S30.stack.__defaults__), ((1, 0.0), (4,)))
        lv = [(102, 102, "VWAP", 2.0), (101, 101, "POC", 1.5)]
        self.assertEqual(S30.obstacle(lv, 100, 1), (2.0, "VWAP"))      # ES: Level 2 Ticks davor zaehlt (> 1), 101 nicht
        self.assertEqual(S14.cand(10, 1, "R2", stop_px=99, stop_ticks=S26.STOP_TICKS, ref=100)["d"], 3)
        self.assertIsNone(S14.cand(10, 1, "R2", stop_px=100, stop_ticks=S26.STOP_TICKS, ref=100 + 29))   # 31 > 30
        s32.apply_params(s32.MNQ)
        a = s32.active_params()
        for k in s32.TICK_PARAMS:
            self.assertEqual(a[k], s32.MNQ[k], k)
        self.assertEqual((S25.INSTR, S25.rx.period, S30.ES_PERIOD, S30.ES_LVL_TICKS), ("MNQ", 4, 2, 4))
        self.assertEqual(S14.hvn_zones.__defaults__, (80, 5, 3))
        self.assertEqual(S30.obstacle(lv, 100, 1), (math.inf, None))   # MNQ: beide Level <= 2 Ticks -> keins

    def test_period2_shim_builds_8_tick_bars(self):
        T, _ = ramp_ticks()
        s32.apply_params(s32.ES)
        B = S25.RBars(T)
        d = B.c[B.closed] - B.o[B.closed]
        self.assertGreater(len(d), 10)
        self.assertEqual(set(d.tolist()), {8})                          # 2RxV: R = 2 x 4 = 8 Ticks
        s32.apply_params(s32.MNQ)
        B4 = S25.RBars(T)
        self.assertEqual(set((B4.c[B4.closed] - B4.o[B4.closed]).tolist()), {16})   # 4RxV: R = 16 Ticks
        self.assertGreater(B.n, B4.n)
        with self.assertRaises(ValueError):
            s32.RangeShim(2).build_session(T.p, T.v, T.s, T.t, 4, 4)

    def test_partner_uses_nq_4rxv(self):
        T, s0 = ramp_ticks()
        s32.apply_params(s32.ES)                                         # Partner NQ: 4RxV
        e = S30.EsDay(T, T.day, None, s0)
        self.assertEqual(len(e.i0), len(s32.rx.build_session(T.p, T.v, T.s, T.t, 4, 4)))
        s32.apply_params(s32.MNQ)                                        # Partner ES (Studie 30): 2RxV
        e2 = S30.EsDay(T, T.day, None, s0)
        self.assertEqual(len(e2.i0), len(s32.rx.build_session(T.p, T.v, T.s, T.t, 4, 2)))
        self.assertGreater(len(e2.i0), len(e.i0))

    def test_cost_loading_mes_from_config(self):
        root = s32.REPO
        with open(os.path.join(root, "config", "fees", "amp-rithmic-mes.example.json"), encoding="utf-8") as fh:
            f = json.load(fh)
        with open(os.path.join(root, "config", "instruments", "mes.example.json"), encoding="utf-8") as fh:
            ins = json.load(fh)
        self.assertEqual((f["instrument"], ins["symbol"]), ("MES", "MES"))
        fee = sum(float(f.get(k, 0)) for k in ("commissionPerSide", "exchangeFeePerSide", "clearingFeePerSide",
                                                "routingFeePerSide", "nfaFeePerSide", "otherFeePerSide"))
        self.assertEqual(s32.cost("ES"), (float(ins["tickValue"]), fee))
        self.assertEqual(s32.cost("MNQ"), s32.b6._cost())               # MNQ genau wie bisher (pulse_p1._cost)
        self.assertNotEqual(s32.cost("ES")[0], s32.cost("MNQ")[0])

    def test_lvn_copy_equals_frozen_original(self):
        rng = np.random.default_rng(7)
        n_seg, per = 80, 150
        s0 = 0
        t = np.sort(np.concatenate([k * 300 * 10**9 + np.sort(rng.integers(0, 300 * 10**9, per)) for k in range(n_seg)]))
        p = 20000 + np.cumsum(rng.choice((-2, -1, 0, 1, 2), len(t))).astype(np.int64)
        v = rng.integers(1, 12, len(t)).astype(np.int64)
        s = rng.choice((-1, 1), len(t)).astype(np.int64)
        T = s12.Ticks("2022-03-14", t, p, v, s)
        w = np.ones(T.n, bool)
        orig = s32._ORIG_TOUCHES_LVN(T, s0, 0.15, 12, w)
        self.assertGreater(len(orig), 0)
        self.assertEqual(s32.touches_lvn(T, s0, 0.15, 12, w), orig)
        self.assertEqual(s32.touches_lvn(T, s0, 0.15, 12, w, arm=8, far=40, sep=4, span=8), orig)
        s32.apply_params(s32.MNQ)
        self.assertEqual(S14.touches_lvn(T, s0, 0.15, 12, w), orig)      # ueber die Parameter-Schicht (MNQ)
        s32.apply_params(s32.ES)
        es = S14.touches_lvn(T, s0, 0.15, 12, w)
        self.assertEqual(es, s32.touches_lvn(T, s0, 0.15, 12, w, arm=4, far=20, sep=2, span=4))

    def test_chunk_days_like_study14(self):
        d0 = date(2021, 1, 4)
        days = [(d0 + timedelta(days=i)).isoformat() for i in range(100)]
        seen = []
        for k in range(4):
            warm, mine = s32.chunk_days(k, 4, days, ("2021-01-01", "2024-06-30"))
            self.assertEqual(len(warm), 0 if k == 0 else 20)
            if warm:
                self.assertEqual(days.index(warm[-1]) + 1, days.index(mine[0]))
            seen += mine
        self.assertEqual(seen, days)

    def test_same_is_exact_and_nan_aware(self):
        a = {"x": [1, 2.5, float("nan")], "y": {"z": None, "w": "PD"}}
        self.assertTrue(s32._same(a, {"x": [1, 2.5, float("nan")], "y": {"z": None, "w": "PD"}}))
        self.assertFalse(s32._same(a, {"x": [1, 2.5000001, float("nan")], "y": {"z": None, "w": "PD"}}))
        self.assertFalse(s32._same(a, {"x": [1, 2.5, float("nan")], "y": {"z": None}}))

    def test_compare_flags(self):
        def at(sign_a, sign_b, same):
            sp = {h: {ex: {"hi": "T3", "lo": "T1", "diffR": s_ * 0.1, "t": 1.0} for ex in s32.EXITS}
                  for h, s_ in (("DEV-A", sign_a), ("DEV-B", sign_b))}
            return {"features": {f: {"spread": sp, "sameSignBothHalvesBothExits": same} for f in s32.FEATURES}}
        c = s32.compare(at(1, 1, True), at(1, 1, True))
        self.assertEqual(len(c["sameDirectionAcrossInstruments"]), len(s32.FEATURES))
        c2 = s32.compare(at(1, 1, True), at(-1, -1, True))
        self.assertEqual(c2["sameDirectionAcrossInstruments"], [])
        self.assertEqual(len(c2["consistentButOppositeOrClassMismatch"]), len(s32.FEATURES))
        c3 = s32.compare(at(1, -1, False), at(1, 1, True))
        self.assertEqual(c3["sameSignBothHalvesBothInstruments"], [])


if __name__ == "__main__":
    unittest.main()
