"""Tests fuer den NEXUS-Kern (research/nexus/nexus_core.py). Nur synthetische Daten, keine Marktdaten."""
import os
import sys
import unittest

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
GE = os.path.normpath(os.path.join(HERE, "..", "genesis-engine"))
for pth in (HERE, GE):
    if pth not in sys.path:
        sys.path.insert(0, pth)
import nexus_core as nc  # noqa: E402
from risk import RiskManager  # noqa: E402

NS = nc.NS
DAY = "2021-03-10"          # Mittwoch, regulaere Sitzung (EST)
TV, FEE = 0.5, 0.5          # nur synthetisch; im Lauf kommen beide aus config/


def seg(h0, m0, h1, m1, p0, p1, vol=1, side="dir", step=5):
    t0 = nc.et_ns(DAY, h0, m0); t1 = nc.et_ns(DAY, h1, m1)
    ts = np.arange(t0, t1, step * NS, dtype=np.int64); n = len(ts)
    ps = np.round(p0 + (p1 - p0) * np.arange(n) / max(n - 1, 1)).astype(np.int64)
    if side == "dir":
        s = np.full(n, 1 if p1 >= p0 else -1)
    elif side == "alt":
        s = np.where(np.arange(n) % 2 == 0, 1, -1)
    elif side == "buy":
        s = np.ones(n, dtype=np.int64)
    else:
        s = -np.ones(n, dtype=np.int64)
    return ts, ps, np.full(n, vol, dtype=np.int64), s.astype(np.int64)


def build(segs, es_mode="same", cut=None):
    t, p, v, s = (np.concatenate([x[k] for x in segs]) for k in range(4))
    ep = 4000 + (p - 10000) // 4 if es_mode == "same" else 4000 - (p - 10000) // 4
    if cut is not None:
        keep = t <= cut
        t, p, v, s, ep = t[keep], p[keep], v[keep], s[keep], ep[keep]
    return nc.DayData(DAY, t, p, v, s, t, ep, v, s)


def n1_segs(pb_end=(11, 30), pb_to=10250, pb_side="alt", trig_side="buy"):
    h, m = pb_end
    return [seg(8, 0, 8, 45, 10000, 10010, side="alt"), seg(8, 45, 9, 30, 10010, 9995, side="alt"),
            seg(9, 30, 10, 0, 10000, 10040), seg(10, 0, 10, 30, 10040, 10400, vol=3, side="buy"),
            seg(10, 30, h, m, 10400, pb_to, side=pb_side), seg(h, m, h, m + 1, pb_to, pb_to + 12, vol=2, side=trig_side),
            seg(h, m + 1, 16, 0, pb_to + 12, pb_to + 250, side="alt")]


def n2_segs(late=False, trig_side="buy"):
    s = [seg(8, 0, 9, 30, 10000, 10010, side="alt"), seg(9, 30, 10, 0, 10000, 10100),
         seg(10, 0, 10, 15, 10100, 10200, side="buy"), seg(10, 15, 10, 30, 10200, 10080, side="alt"),
         seg(10, 30, 10, 45, 10090, 10250, side="buy"), seg(10, 45, 11, 0, 10250, 10200, side="alt"),
         seg(11, 0, 11, 5, 10200, 10060, side="sell")]
    if late:
        s += [seg(11, 5, 11, 25, 10062, 10070, side="alt"), seg(11, 25, 11, 26, 10070, 10090, side=trig_side),
              seg(11, 26, 16, 0, 10090, 10300)]
    else:
        s += [seg(11, 5, 11, 6, 10060, 10090, side=trig_side), seg(11, 6, 16, 0, 10090, 10300)]
    return s


def ctx(q=1.0, d20=800.0, **kw):
    c = {"q": q, "d20": d20, "max_stop": nc.max_stop_ticks(TV)}
    c.update(kw)
    return c


EXTRA = {"N1-noL2noL5": {"setup": "N1", "L1": True, "L2": False, "OF": True, "L5": False},
         "N2-noL2noL5": {"setup": "N2", "L1": True, "L2": False, "OF": True, "L5": False},
         "N2-noL2noL5noOF": {"setup": "N2", "L1": True, "L2": False, "OF": False, "L5": False}}


def noisy(segs, seed):
    r = np.random.default_rng(seed)
    out = []
    for t, p, v, s in segs:
        out.append((t, p + r.integers(-1, 2, size=len(p)), v, s))
    return out


T_N1 = nc.et_ns(DAY, 11, 31)
T_N2 = nc.et_ns(DAY, 11, 6)


class BuildingBlockTests(unittest.TestCase):
    def test_value_area(self):
        self.assertEqual(nc.value_area(np.array([1, 2, 3, 4, 5]), np.array([1, 1, 10, 1, 1])), (3, 3, 3))
        self.assertEqual(nc.value_area(np.array([1, 2, 3, 4, 5]), np.array([2, 3, 4, 3, 2])), (2, 3, 4))
        self.assertIsNone(nc.value_area(np.array([], dtype=np.int64), np.array([], dtype=np.int64)))

    def test_trend_state(self):
        self.assertEqual(nc.trend_state([110, 120], 100, 90, 121, 105.0), 1)
        self.assertEqual(nc.trend_state([80, 85], 100, 90, 84, 95.0), -1)
        self.assertEqual(nc.trend_state([110, 95], 100, 90, 121, 105.0), 0)      # nur ein Schluss jenseits
        self.assertEqual(nc.trend_state([110, 120], 100, 90, 101, 105.0), 0)     # Preis unter VWAP
        self.assertEqual(nc.trend_state([120], 100, 90, 121, 105.0), 0)
        self.assertEqual(nc.trend_state([110, 120], 100, 90, 121, float("nan")), 0)

    def test_day_q_and_limits(self):
        self.assertIsNone(nc.day_q(50, 30, [100] * 19))
        self.assertAlmostEqual(nc.day_q(50, 30, [100] * 20), 0.8)
        self.assertEqual(nc.max_stop_ticks(0.5), 249)
        self.assertTrue(nc.stop_ok(12, 800, 249)); self.assertFalse(nc.stop_ok(11, 800, 249))
        self.assertFalse(nc.stop_ok(250, 2000, 249)); self.assertFalse(nc.stop_ok(100, 200, 249))
        self.assertEqual(nc.room_ok(1, 100, 10, [None, 90, 130]), (True, 30.0))
        self.assertEqual(nc.room_ok(1, 100, 10, [110]), (False, 10.0))
        self.assertEqual(nc.room_ok(-1, 100, 10, [80, 120]), (True, 20.0))

    def test_risk_config_is_accepted_and_fail_closed(self):
        rm = RiskManager(dict(nc.RISK), TV)
        self.assertIsNotNone(rm)
        self.assertTrue(nc.RISK["blockIfRiskExceedsDailyRoom"])
        self.assertEqual((nc.RISK["maxOpenPositions"], nc.RISK["maxContracts"], nc.RISK["maxTradesPerDay"]), (1, 1, 10))


class N1Tests(unittest.TestCase):
    def test_slow_pullback_with_participation_asymmetry_triggers(self):
        D = build(n1_segs())
        c = nc.n1_eval(D, T_N1, 1, 800.0, True)
        self.assertIsNotNone(c)
        self.assertEqual(c["stop"], 10250 - nc.STOP_OFF)
        self.assertTrue(c["of_ok"]); self.assertGreaterEqual(c["pb_min"], nc.PB_SLOW * c["imp_min"])
        for T in (nc.et_ns(DAY, 11, 15), nc.et_ns(DAY, 11, 30)):            # waehrend des Pullbacks kein Trigger
            self.assertIsNone(nc.n1_eval(D, T, 1, 800.0, True))

    def test_fast_pullback_is_rejected(self):
        D = build(n1_segs(pb_end=(10, 50)))
        self.assertIsNone(nc.n1_eval(D, nc.et_ns(DAY, 10, 51), 1, 800.0, True))
        self.assertIsNone(nc.n1_eval(D, nc.et_ns(DAY, 10, 51), 1, 800.0, False))

    def test_aggressive_counter_flow_blocks_only_with_orderflow(self):
        D = build(n1_segs(pb_side="sell"))
        self.assertIsNone(nc.n1_eval(D, T_N1, 1, 800.0, True))
        c = nc.n1_eval(D, T_N1, 1, 800.0, False)
        self.assertIsNotNone(c); self.assertFalse(c["of_ok"])

    def test_deep_pullback_and_small_impulse_are_rejected(self):
        self.assertIsNone(nc.n1_eval(build(n1_segs(pb_to=10150)), T_N1, 1, 800.0, False))
        self.assertIsNone(nc.n1_eval(build(n1_segs()), T_N1, 1, 2000.0, False))   # Impuls < 0,25 x D20

    def test_full_config_signal_and_ablations(self):
        D = build(n1_segs())
        out = nc.day_signals(D, ctx(), nc.CONFIGS)
        self.assertEqual([(s["T"], s["side"], s["stop"]) for s in out["N1-FULL"]], [(T_N1, 1, 10246)])
        self.assertEqual(out["N1-FULL"][0]["dist"], 16)
        self.assertEqual(len(out["N1-noOF"]), 1)
        out_q = nc.day_signals(D, ctx(q=0.5), nc.CONFIGS)                        # L1: Tag auslassen
        self.assertEqual(out_q["N1-FULL"], []); self.assertEqual(len(out_q["N1-noL1"]), 1)
        out_none = nc.day_signals(D, ctx(q=None), nc.CONFIGS)
        self.assertEqual(out_none["N1-FULL"], [])

    def test_es_veto_and_stop_fit(self):
        D = build(n1_segs(), es_mode="inverse")
        out = nc.day_signals(D, ctx(), nc.CONFIGS)
        self.assertEqual(out["N1-FULL"], []); self.assertEqual(len(out["N1-noL5"]), 1)
        out2 = nc.day_signals(build(n1_segs()), ctx(d20=40.0), nc.CONFIGS)       # 0,35 x D20 = 14 < 16 -> verworfen
        self.assertEqual(out2["N1-noL5"], []); self.assertEqual(out2["N1-FULL"], [])

    def test_counter_trend_impulse_is_blocked_by_direction(self):
        segs = [seg(8, 0, 9, 30, 10600, 10610, side="alt"), seg(9, 30, 10, 0, 10600, 10560),
                seg(10, 0, 10, 40, 10560, 10000, vol=3, side="sell"), seg(10, 40, 11, 0, 10000, 10010, side="alt"),
                seg(11, 0, 11, 30, 10010, 10250, vol=3, side="buy"), seg(11, 30, 12, 30, 10250, 10140, side="alt"),
                seg(12, 30, 12, 31, 10140, 10152, vol=2, side="buy"), seg(12, 31, 16, 0, 10152, 10200, side="alt")]
        D = build(segs); T = nc.et_ns(DAY, 12, 31)
        self.assertIsNotNone(nc.n1_eval(D, T, 1, 800.0, True))                    # Preis-Setup vorhanden
        self.assertNotEqual(nc.trend_at(D, nc.et_ns(DAY, 11, 30)), 1)            # Impulsende unter VWAP / in Abwaertstag
        out = nc.day_signals(D, ctx(), dict(nc.CONFIGS, **EXTRA))
        self.assertEqual(out["N1-FULL"], []); self.assertIn(T, [s["T"] for s in out["N1-noL2noL5"]])

    def test_room_veto_uses_prior_levels(self):
        D = build(n1_segs())
        out = nc.day_signals(D, ctx(pdh=10280), nc.CONFIGS)                     # 18 Ticks Raum < 1,5 x 16
        self.assertEqual(out["N1-FULL"], []); self.assertEqual(len(out["N1-noL5"]), 1)


class N2Tests(unittest.TestCase):
    def test_failed_counter_move_reclaim_triggers(self):
        D = build(n2_segs())
        c = nc.n2_eval(D, T_N2, 1, 800.0, True)
        self.assertIsNotNone(c)
        self.assertEqual((c["S"], c["X"], c["stop"]), (10080, 10060, 10060 - nc.STOP_OFF))
        self.assertIsNone(nc.n2_eval(D, nc.et_ns(DAY, 11, 5), 1, 800.0, True))
        out = nc.day_signals(D, ctx(), dict(nc.CONFIGS, **EXTRA))
        self.assertEqual(out["N2-FULL"], []); self.assertEqual(out["N2-noL2"], [])  # ES unter VWAP -> Veto
        self.assertIn((T_N2, 1), [(s["T"], s["side"]) for s in out["N2-noL5"]])     # Richtung zu Setup-Beginn +1
        self.assertIn((T_N2, 1), [(s["T"], s["side"]) for s in out["N2-noL2noL5"]])
        self.assertEqual(nc.trend_at(D, nc.et_ns(DAY, 11, 0)), 1); self.assertEqual(nc.trend_at(D, T_N2), 0)

    def test_late_reclaim_and_counter_delta(self):
        self.assertIsNone(nc.n2_eval(build(n2_segs(late=True)), nc.et_ns(DAY, 11, 26), 1, 800.0, False))
        D = build(n2_segs(trig_side="sell"))
        self.assertIsNone(nc.n2_eval(D, T_N2, 1, 800.0, True))
        self.assertIsNotNone(nc.n2_eval(D, T_N2, 1, 800.0, False))


def walk_day(seed):
    r = np.random.default_rng(seed)
    t0 = nc.et_ns(DAY, 8, 0); t1 = nc.et_ns(DAY, 16, 0)
    n = (t1 - t0) // (2 * NS)
    t = t0 + np.sort(r.choice((t1 - t0) // NS, size=n, replace=False)).astype(np.int64) * NS
    drift = np.repeat(r.choice([-1, 0, 0, 1], size=n // 400 + 1), 400)[:n] * 0.4
    step = np.round(r.normal(drift, 1.6)).astype(np.int64)
    p = 10000 + np.cumsum(step)
    s = np.where(step > 0, 1, np.where(step < 0, -1, r.choice([-1, 1], size=n))).astype(np.int64)
    v = r.integers(1, 6, size=n).astype(np.int64)
    return t, p, v, s


class CausalityTests(unittest.TestCase):
    def test_prefix_invariance_of_signals(self):
        cuts = [(10, 37), (11, 31), (12, 3), (13, 30), (14, 59)]
        total = 0
        cases = ([("n1", n1_segs(), None), ("n2", n2_segs(), None)]
                 + [(f"n1x{k}", noisy(n1_segs(pb_end=(11, 20 + 3 * k), pb_to=10230 + 9 * k), k), None) for k in range(6)]
                 + [(f"n2x{k}", noisy(n2_segs(late=k % 2 == 1), 100 + k), None) for k in range(4)]
                 + [(f"w{k}", None, k) for k in range(8)])
        cfgs = dict(nc.CONFIGS, **EXTRA)
        nonempty = 0
        for name, segs, seed in cases:
            if segs is not None:
                full = build(segs)
                mk = lambda cut, segs=segs: build(segs, cut=cut)  # noqa: E731
                cx = ctx()
            else:
                t, p, v, s = walk_day(seed)
                ep = 4000 + (p - 10000) // 4
                full = nc.DayData(DAY, t, p, v, s, t, ep, v, s)
                mk = lambda cut, t=t, p=p, v=v, s=s, ep=ep: nc.DayData(DAY, t[t <= cut], p[t <= cut], v[t <= cut], s[t <= cut],  # noqa: E731
                                                                     t[t <= cut], ep[t <= cut], v[t <= cut], s[t <= cut])
                cx = ctx(d20=160.0)
            ref = nc.day_signals(full, cx, cfgs)
            total += sum(len(x) for x in ref.values())
            for hh, mm in cuts:
                cut = nc.et_ns(DAY, hh, mm) + 7 * NS * (hh % 2)
                part = nc.day_signals(mk(cut), cx, cfgs)
                for c in cfgs:
                    a = [x for x in ref[c] if x["T"] <= cut]
                    nonempty += bool(a)
                    self.assertEqual(part[c], a, f"{name} {c} Schnitt {hh}:{mm}")
        self.assertGreater(total, 30, "zu wenige Signale fuer einen aussagekraeftigen Test")
        self.assertGreater(nonempty, 60, "zu wenige nicht-leere Vergleiche")

    def test_execution_strictly_after_decision_and_costs(self):
        D = build(n1_segs())
        sig = nc.day_signals(D, ctx(), {"N1-FULL": nc.CONFIGS["N1-FULL"]})["N1-FULL"]
        tr = nc.execute(D, sig, TV, FEE)
        self.assertEqual(len(tr), 1); x = tr[0]
        self.assertGreaterEqual(x["entry_ts"], x["T"] + int(nc.LAT_MS * 1_000_000))
        self.assertEqual(x["stop"], 10246)
        self.assertEqual(x["target"], x["fill"] + 2 * (x["fill"] - 10246))
        self.assertAlmostEqual(x["net"], x["gross_usd"] - x["fees"], places=6)
        self.assertAlmostEqual(x["fees"], 2 * FEE)
        self.assertLessEqual(x["exit_ts"] - x["entry_ts"], (nc.MAX_HOLD_MIN * 60 + 1) * NS)

    def test_controls_are_deterministic(self):
        D = build(n1_segs())
        tr = nc.execute(D, nc.day_signals(D, ctx(), {"N1-FULL": nc.CONFIGS["N1-FULL"]})["N1-FULL"], TV, FEE)
        a = nc.controls(D, tr, TV, FEE, "N1-FULL"); b = nc.controls(D, tr, TV, FEE, "N1-FULL")
        self.assertEqual(a, b); self.assertEqual(len(a["dir"]), len(nc.SEEDS))


class RunTests(unittest.TestCase):
    def test_process_day_kombi_controls_stress(self):
        import json
        D = build(n1_segs())
        res = nc.process_day(D, ctx(), TV, FEE)
        self.assertEqual(len(res["trades"]["KOMBI-FULL"]), 1)
        self.assertEqual(res["trades"]["KOMBI-FULL"], res["trades"]["N1-FULL"])
        for c in nc.PRIMARY + nc.SECONDARY:
            self.assertIn(c, res["controls"]); self.assertEqual(set(res["stress"][c]), {"cost2x", "lat500"})
        x, y = res["stress"]["KOMBI-FULL"]["cost2x"][0], res["trades"]["KOMBI-FULL"][0]
        self.assertAlmostEqual(x["fees"], 2 * y["fees"]); self.assertEqual(x["fill"], y["fill"] + 1)   # 2x Gebuehr, 2 Ticks Schlupf
        json.dumps(res)

    def test_stats_and_holm(self):
        tbd = {"a": [{"net": 10.0, "R": 0.5, "gross_usd": 11.0, "reason": "target"}], "b": [],
               "c": [{"net": -5.0, "R": -0.25, "gross_usd": -4.0, "reason": "stop"}]}
        s = nc.stats(tbd, ["a", "b", "c"])
        self.assertEqual((s["trades"], s["active_days"], s["net"], s["pf"]), (2, 2, 5.0, 2.0))
        self.assertEqual(nc.holm({"x": 0.01, "y": 0.04}), {"x": 0.02, "y": 0.04})
        self.assertEqual(nc.PRIMARY, ("KOMBI-FULL",)); self.assertEqual(nc.MIN_TRADES, 100)


class DecisionLogTests(unittest.TestCase):
    def test_schema_constraints(self):
        D = build(n1_segs())
        doc = nc.decisions_doc(D, ctx(), TV, FEE, 0.25)
        self.assertEqual(doc["schema"], "nexus-decisions-1")
        levels = {"context", "direction", "setup", "timing", "veto", "risk", "execution"}
        self.assertTrue(doc["events"])
        for e in doc["events"]:
            self.assertIn(e["level"], levels); self.assertLessEqual(e["updated"], e["t"])
            self.assertLessEqual(len(e["source"]), 80); self.assertLessEqual(len(e["key"]), 80)
            self.assertTrue(isinstance(e["value"], (int, float, str, bool)) or e["value"] is None)
        self.assertEqual(len(doc["trades"]), 1)
        for x in doc["trades"]:
            self.assertLessEqual(x["tDec"], x["entryT"]); self.assertLessEqual(x["entryT"], x["exitT"])
            self.assertIn(x["reason"], {"stop", "target", "time", "flat", "session_end"})
            for k in ("entryPx", "stopPx", "exitPx", "targetPx"):
                self.assertAlmostEqual((x[k] / 0.25) % 1, 0.0)
            self.assertLess(x["stopPx"], x["entryPx"])
        self.assertFalse(doc["skipped"]["dayFilter"])
        self.assertTrue(nc.decisions_doc(D, ctx(q=0.3), TV, FEE, 0.25)["skipped"]["dayFilter"])


if __name__ == "__main__":
    unittest.main()
