"""Tests Studie 34 (synthetische Ticks, keine Marktdaten): Stillstand am Hoch, Uebernahme, Ausbruch, Spiegelung, NQ-Stop,
Netto-R, Gate, Kosten aus config/, Kausalitaet."""
import math
import os
import sys
import unittest

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study14 as s14  # noqa: E402
import study34 as s34  # noqa: E402

DAY = "2022-03-15"
NS = b6.NS


def ts(h, m, sec=0.0):
    return b6.et_ns(DAY, h, m) + int(sec * NS)


def ticks(rows):
    """rows: (t_ns, Preis, Volumen, Seite) -> s12.Ticks (zeitlich sortiert)."""
    rows = sorted(rows, key=lambda r: r[0])
    t = np.array([r[0] for r in rows], np.int64); p = np.array([r[1] for r in rows], np.int64)
    v = np.array([r[2] for r in rows], np.int64); s = np.array([r[3] for r in rows], np.int8)
    return s12.Ticks(DAY, t, p, v, s)


def base_rows(level=100):
    """RTH-Start 09:30, Preis pendelt unter dem Vortageshoch (level), 09:40:00 neues Hoch level+1."""
    rows = []
    for k in range(600):                                   # 09:30:00 .. 09:39:59, jede Sekunde
        rows.append((ts(9, 30, k), level - 10 + (k % 5), 1, 1 if k % 2 else -1))
    return rows


def absorption_day(level=100, buy_at_high=500, breakout=False, trig_delta_neg=True, drop=True):
    rows = base_rows(level)
    H = level + 1
    rows.append((ts(9, 40, 0), H, 5, 1))                   # neues Tageshoch ueber Vortageshoch
    for k in range(1, 59):                                 # 60 s Absorption: Kaeufe am Hoch, Preis bleibt
        rows.append((ts(9, 40, k), H if k % 3 else H - 1, buy_at_high // 58, 1))
    if breakout:
        rows.append((ts(9, 40, 30.5), H + 3, 1, 1))        # > H + 2 -> Ausbruch
    side = -1 if trig_delta_neg else 1
    vol = 2000 if trig_delta_neg else 1
    rows.append((ts(9, 41, 5), H - 2, vol, side))
    if drop:
        rows.append((ts(9, 41, 10), H - 4, 5, side))       # >= 4 Ticks unter dem Fensterhoch
    rows.append((ts(9, 41, 20), H - 6, 5, -1))
    for k in range(200):
        rows.append((ts(9, 42, k), H - 8, 1, -1))
    return ticks(rows)


class FadeHighs(unittest.TestCase):
    def setUp(self):
        self.pd = {"day": "2022-03-14", "hi": 100, "lo": 50}

    def test_absorption_then_takeover_gives_short(self):
        E = absorption_day()
        su = s34.day_setups(E, DAY, self.pd)
        self.assertEqual(len(su), 1)
        r = su[0]
        self.assertEqual(r["side"], -1); self.assertEqual(r["H"], 101); self.assertEqual(r["hmax"], 101)
        self.assertEqual(int(E.t[r["k"]]), ts(9, 41, 10))            # erster Trade mit Preis <= 101 - 4 und Delta < 0
        self.assertEqual(r["vb"], 5.0 + 58 * 8); self.assertLess(r["cd"], 0); self.assertEqual(r["sec"], 70.0)

    def test_breakout_invalidates_both_sets(self):
        E = absorption_day(breakout=True)
        i_first = int(np.searchsorted(E.t, ts(9, 40, 0)))
        c = s34.day_setups(E, DAY, self.pd)
        self.assertTrue(all(r["i"] != i_first for r in c))                              # erster Versuch ungueltig (> H + 2)
        self.assertTrue(all(r["H"] == 104 for r in c))                                  # nur der neue Versuch am Ausbruchshoch

    def test_takeover_needs_negative_delta(self):
        E = absorption_day(trig_delta_neg=False)
        self.assertEqual(s34.day_setups(E, DAY, self.pd), [])     # Delta bleibt positiv -> keine Uebernahme

    def test_no_setup_without_drop_within_120s(self):
        E = absorption_day(drop=False)
        su = s34.day_setups(E, DAY, self.pd)
        self.assertEqual(len(su), 1)                                # 09:41:20 (H - 6) liegt noch im Fenster
        self.assertEqual(int(E.t[su[0]["k"]]), ts(9, 41, 20))

    def test_high_must_exceed_prior_day_high(self):
        E = absorption_day(level=100)
        self.assertEqual(s34.day_setups(E, DAY, {"day": "x", "hi": 101, "lo": 50}), [])

    def test_outside_window_ignored(self):
        rows = [(ts(9, 30, k), 90, 1, 1) for k in range(10)] + [(ts(10, 31, 0), 120, 5, 1)]
        rows += [(ts(10, 31, k), 120, 50, 1) for k in range(1, 50)] + [(ts(10, 32, 10), 110, 500, -1)]
        self.assertEqual(s34.day_setups(ticks(rows), DAY, self.pd), [])

    def test_mirror_long_at_low_below_prior_day_low(self):
        E = absorption_day()
        M = s12.Ticks(DAY, E.t, (200 - E.p).astype(np.int64), E.v, (-E.s).astype(np.int8))   # gespiegelt um 100
        su = s34.day_setups(M, DAY, {"day": "x", "hi": 1000, "lo": 100})
        self.assertEqual(len(su), 1)
        self.assertEqual(su[0]["side"], 1); self.assertEqual(su[0]["H"], 99)   # Tief 99 < Vortagestief 100

    def test_no_prior_day_no_setups(self):
        E = absorption_day()
        self.assertEqual(s34.day_setups(E, DAY, None), [])

    def test_causal_future_changes_do_not_move_decision(self):
        E = absorption_day()
        k = s34.day_setups(E, DAY, self.pd)[0]["k"]
        p2 = E.p.copy(); p2[k + 1:] = 500                           # alles nach der Entscheidung veraendert
        E2 = s12.Ticks(DAY, E.t, p2, E.v, E.s)
        self.assertEqual(s34.day_setups(E2, DAY, self.pd)[0]["k"], k)


class Pieces(unittest.TestCase):
    def test_nq_stop_behind_session_high_and_cap(self):
        old = s14.DIST_MAX
        try:
            s14.DIST_MAX = s34.DIST_MAX
            rows = [(ts(9, 30, k), 1000 + (k % 20), 1, 1) for k in range(700)]           # NQ-Hoch 1019
            Tn = ticks(rows)
            r = {"t": ts(9, 41, 0), "side": -1, "vb": 1.0, "H": 0, "sec": 1.0, "cd": -1}
            c = s34.nq_cands(Tn, DAY, [r], "R2")
            self.assertEqual(len(c), 1)
            k = c[0]["i"]; self.assertEqual(c[0]["sp"], 1019); self.assertEqual(c[0]["st"], 4)
            self.assertEqual(c[0]["d"], 1019 + 4 - int(Tn.p[k]))
            rows2 = rows + [(ts(9, 35, 0.5), 1200, 1, 1)]                               # Hoch 200 Ticks entfernt
            self.assertEqual(s34.nq_cands(ticks(rows2), DAY, [r], "R2"), [])
        finally:
            s14.DIST_MAX = old

    def test_day_trades_runs_engine_and_maps_setups(self):
        old = s14.DIST_MAX
        try:
            s14.DIST_MAX = s34.DIST_MAX
            rows = [(ts(9, 30, k), 1000 + (k % 20), 1, 1) for k in range(660)]             # NQ-Hoch 1019 bis 09:41
            rows += [(ts(9, 41, k * 0.5), 1000 - k // 4, 1, -1) for k in range(1, 2400)]     # danach faellt NQ
            Tn = ticks(rows)
            su = [{"t": ts(9, 41, 0), "side": -1, "vb": 7.0, "H": 4000, "sec": 70.0, "cd": -5}]
            res = s34.day_trades(Tn, DAY, su, 0.5, 0.5)
            self.assertEqual(set(res), set(s34.EXITS))
            x = res["R2"][0]
            self.assertEqual(x["side"], -1); self.assertEqual(x["vb"], 7.0); self.assertEqual(x["esSec"], 70.0)
            self.assertGreater(x["net"], 0); self.assertAlmostEqual(x["netR"], x["net"] / (x["dist"] * 0.5))
            self.assertAlmostEqual(x["fees"], 1.0)                                          # 2 x 0,50 USD
        finally:
            s14.DIST_MAX = old

    def test_net_r(self):
        self.assertAlmostEqual(s34.net_r({"net": 9.0, "dist": 18}, 0.5), 1.0)
        self.assertAlmostEqual(s34.net_r({"net": -2.0, "dist": 0}, 0.5), -4.0)

    def test_cost_from_config(self):
        tv, fee = s34.cost()
        self.assertEqual((tv, fee), (0.5, 0.5))

    def test_gate(self):
        def tr(day, r):
            return {"day": day, "netR": r, "net": r * 10}
        good = [tr(f"2021-0{1 + i % 9}-1{i % 9}", 0.5 if i % 3 else -0.4) for i in range(60)]
        good += [tr(f"2023-0{1 + i % 9}-1{i % 9}", 0.5 if i % 3 else -0.4) for i in range(60)]
        g = s34.gate(good)
        self.assertTrue(g["criteria"]["n"]); self.assertTrue(g["criteria"]["devA_pos"]); self.assertTrue(g["criteria"]["devB_pos"])
        bad = [dict(x, netR=-abs(x["netR"])) if x["day"] >= "2023" else x for x in good]
        self.assertFalse(s34.gate(bad)["passed"])
        self.assertFalse(s34.gate(good[:50])["criteria"]["n"])


if __name__ == "__main__":
    unittest.main()
