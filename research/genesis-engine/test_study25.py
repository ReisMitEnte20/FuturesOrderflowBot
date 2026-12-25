"""Tests fuer Studie 25 (strenge Abfolge Retest -> Absorption in der Zone -> Aggression). Nur synthetische Daten."""
import math
import os
import pickle
import shutil
import sys
import tempfile
import unittest
from collections import defaultdict
from datetime import date, timedelta
from types import SimpleNamespace
from unittest import mock

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study25 as s  # noqa: E402
import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study14 as s14  # noqa: E402
import study23 as s23  # noqa: E402

NS, MIN_NS = s.NS, s.MIN_NS
D = "2023-03-02"
PREV = {"day": "2023-03-01", "hi": 20000, "lo": 15000, "close": 15100, "vah": 15200, "val": 15300}


# ------------------------------------------------------------------------------------------------ synthetische Daten
def leg(a, b, step=4):
    st = step if b > a else -step
    return list(range(a + st, b + st, st)) if a != b else []


def seq_ticks(variant="ok", start=(9, 36)):
    """Ein Handelstag mit genau einer strengen Long-Abfolge an der Zone 20000 +- 4 (1 Trade je Sekunde, Preise auf dem
    1-Punkt-Raster). 4RxV: Kerze 46 = Retest (Tief 20004), 47 = Absorption (Bid 300 bei 19996 im unteren Docht, Erholung),
    48 = Aggression (Delta 50, Schluss 20056 > Hoch_a 20040), brechender Trade k bei 20060 (Index 267)."""
    P, S, V = [], [], []

    def alt(ps, vb=3):
        for p in ps:
            sd = 1 if len(P) % 2 == 0 else -1
            P.append(p); S.append(sd); V.append(vb if sd > 0 else 1)

    def one(ps, sd, vol):
        for p in ps:
            P.append(p); S.append(sd); V.append(vol)

    alt([20200])
    for a, b in ((20200, 20400), (20400, 20200), (20200, 20400), (20400, 20004)):
        alt(leg(a, b))
    one([20000], -1, 1)
    one([19996], -1, 300)
    one(leg(19996, 20036), 1, 20 if variant != "norec" else 1)
    if variant == "lowdelta":
        one(leg(20036, 20056), -1, 1)
    elif variant == "broken":
        one([20040, 20020, 20000, 19988], -1, 1); one(leg(19988, 20056), 1, 10)
    else:
        one(leg(20036, 20056), 1, 10)
    one([20060], 1, 1)
    for i, (a, b) in enumerate(((20060, 20220), (20220, 20140), (20140, 20320), (20320, 19960))):
        alt(leg(a, b), vb=1 if (variant == "lowdelta" and i == 0) else 3)
    t = b6.et_ns(D, *start) + np.arange(len(P), dtype=np.int64) * NS
    return s12.Ticks(D, t, P, V, S)


def rand_ticks(day, n, seed, p0=20000):
    rng = np.random.default_rng(seed)
    steps = rng.integers(-8, 9, n); steps[0] = 0
    p = p0 + np.cumsum(steps)
    v = rng.integers(1, 11, n); big = rng.random(n) < 0.01; v[big] = rng.integers(150, 600, int(big.sum()))
    sd = np.where(rng.random(n) < 0.5, 1, -1); sd[rng.random(n) < 0.02] = 0
    dt = rng.integers(0, 300, n) * 1_000_000; dt[0] = 0
    return s12.Ticks(day, b6.et_ns(day, 9, 30) + np.cumsum(dt), p, v, sd)


def brute_records(T, B):
    """Je 4RxV-Kerze unabhaengig nachgerechnet: Delta, Min/Max-Delta, Volumen, rohe Extreme, Footprint-Zellen."""
    out = []
    for b in range(B.n):
        cur, run, cells = 0, [], defaultdict(float)
        for i in range(int(B.i0[b]), int(B.i1[b]) + 1):
            sd, v = int(T.s[i]), int(T.v[i])
            cur += v if sd > 0 else (-v if sd < 0 else 0); run.append(cur)
            if sd != 0:
                cells[((int(T.p[i]) // 4) * 4, 1 if sd > 0 else 0)] += v
        seg = T.p[int(B.i0[b]):int(B.i1[b]) + 1]
        out.append({"delta": cur, "dmin": min(run), "dmax": max(run), "vol": int(T.v[int(B.i0[b]):int(B.i1[b]) + 1].sum()),
                    "rlo": int(seg.min()), "rhi": int(seg.max()), "cells": dict(cells)})
    return out


def brute_check(tc, B, rec, prev=()):
    allr = list(prev) + rec; off = len(prev)
    la, sa = set(), set()
    for b in range(B.n):
        r = rec[b]
        for key in ("delta", "dmin", "dmax", "vol", "rlo", "rhi"):
            tc.assertEqual(int(getattr(B, key)[b]), r[key], (key, b))
        win = [v for x in allr[max(0, off + b - 99):off + b + 1] for v in x["cells"].values()]
        thr = math.inf if len(win) < 2 else float(np.mean(win) + 3.0 * np.std(win))
        if math.isinf(thr):
            tc.assertTrue(math.isinf(B.thr[b]))
        else:
            tc.assertAlmostEqual(float(B.thr[b]), thr, delta=1e-6 * max(1.0, thr))
        lim = max(thr, 100.0); top = max(B.o[b], B.c[b]); bot = min(B.o[b], B.c[b])
        for (px, ask), v in r["cells"].items():
            if ask == 0 and px < bot and v >= lim:
                la.add((b, px, v))
            if ask == 1 and px > top and v >= lim:
                sa.add((b, px, v))
        pq = [abs(x["delta"]) for x in allr[max(0, off + b - 100):off + b]]
        pv = [x["vol"] for x in allr[max(0, off + b - 100):off + b]]
        for got, w in ((B.qd[b], pq), (B.qv[b], pv)):
            if len(w) < 20:
                tc.assertTrue(np.isnan(got))
            else:
                tc.assertAlmostEqual(float(got), float(np.quantile(w, 0.8)), places=9)
    tc.assertEqual({(int(b), int(p), float(v)) for b, p, v in zip(*B.la)}, la)
    tc.assertEqual({(int(b), int(p), float(v)) for b, p, v in zip(*B.sa)}, sa)


# ------------------------------------------------------------------------------------------------------------- Tests
class Grid(unittest.TestCase):
    def test_variant_count_and_constants(self):
        self.assertEqual(len(s.rules()), 16)
        self.assertEqual(len(s.COMBOS), 9)
        self.assertEqual(len(s.rules()) * len(s.COMBOS), 144)
        self.assertEqual(s.name((), s.DEFAULT), "X1|ALL|ohneFilter")
        self.assertEqual(s.ZKINDS, ("PD", "ON", "H60", "H30", "H15"))
        self.assertEqual((s.D_MIN, s.D_MAX), (8, 160))
        self.assertEqual((s14.HVN_DROP, s14.HVN_MINW, s14.HVN_GAP, s14.HVN_GRACE_MIN), (80, 5, 3, s.HVN_GRACE_MIN))
        self.assertEqual(s.rx.PERIOD * s.SCALE, 16)                       # R = 16 Ticks


class RBarsStats(unittest.TestCase):
    def test_against_brute_force(self):
        T = rand_ticks(D, 12000, 1); B = s.RBars(T)
        self.assertGreater(B.n, 150)
        self.assertGreater(len(B.la[0]) + len(B.sa[0]), 0)
        brute_check(self, B, brute_records(T, B))
        self.assertFalse(B.closed[-1]); self.assertTrue(B.closed[:-1].all())
        self.assertEqual(B.dec[-1], -1)
        np.testing.assert_array_equal(B.dec[:-1], B.i0[1:])                # brechender Trade = erster Trade der Folgekerze

    def test_carry_from_previous_day(self):
        T1 = rand_ticks("2023-03-01", 9000, 2); B1 = s.RBars(T1); r1 = brute_records(T1, B1)
        T2 = rand_ticks(D, 6000, 3); B2 = s.RBars(T2, B1.carry_out)
        self.assertEqual(len(B1.carry_out["cn"]), 100); self.assertEqual(len(B1.carry_out["absd"]), 100)
        brute_check(self, B2, brute_records(T2, B2), prev=r1)
        self.assertTrue(np.isfinite(B2.qd[0]))                            # Quantil schon ab Kerze 0 dank Uebertrag

    def test_wick_rule_on_sequence_day(self):
        B = s.RBars(seq_ticks())
        self.assertEqual([(int(b), int(p), float(v)) for b, p, v in zip(*B.la)], [(47, 19996, 300.0)])
        self.assertEqual(len(B.sa[0]), 0)
        self.assertEqual((int(B.dmin[47]), int(B.dmax[47]), int(B.delta[47])), (-301, -1, -101))
        np.testing.assert_array_equal(B.ha_bar(1).nonzero()[0], [47])
        p, v = B.cells(1, 47); self.assertEqual((p.tolist(), v.tolist()), ([19996], [300.0]))


class Zones(unittest.TestCase):
    def test_retest_from_outside_rearm_and_single(self):
        lo, hi = 1000, 1008
        rlo = np.array([1030, 1012, 1005, 1020, 1060, 1050, 1004, 1040, 1007])
        rhi = rlo + 6
        # Kerze 0 ganz > oben + 8 -> Retest bei 2; Kerze 3 (nur 12 entfernt) schaltet nicht scharf, erst Kerze 4 (>= 40) ->
        # Retest bei 6; Kerze 7 liegt < 40 entfernt -> Kerze 8 ist kein neuer Retest
        self.assertEqual(s.zone_retests(rlo, rhi, 0, lo, hi, False), [(2, 1), (6, 1)])
        self.assertEqual(s.zone_retests(rlo, rhi, 0, lo, hi, True), [(2, 1)])
        # ohne Kerze ganz >= 8 Ticks ausserhalb kein Retest
        self.assertEqual(s.zone_retests(np.array([1010, 1005]), np.array([1016, 1011]), 0, lo, hi, False), [])
        # von unten: Kerze ganz < unten - 8, dann Hoch >= unten -> Short
        rlo2 = np.array([980, 985, 996]); rhi2 = np.array([990, 991, 1001])
        self.assertEqual(s.zone_retests(rlo2, rhi2, 0, lo, hi, False), [(2, -1)])

    def test_day_zones(self):
        T = seq_ticks(); w = s.windows(D)
        zs = s.day_zones(T, D, PREV, w)
        self.assertEqual(sorted(z[1] for z in zs if z[0] == "PD"), [14996, 15096, 15196, 15296, 19996])
        self.assertFalse([z for z in zs if z[0] == "ON"])                   # < 100 Trades vor 09:30
        hv = [z for z in zs if z[0].startswith("H")]
        self.assertTrue(hv and all(z[4] and z[3] < w["se"] for z in hv))
        self.assertFalse([z for z in s.day_zones(T, D, None, w) if z[0] == "PD"])
        T9 = seq_ticks(start=(9, 0))
        on = [z for z in s.day_zones(T9, D, PREV, w) if z[0] == "ON"]
        self.assertEqual(len(on), 2); self.assertTrue(all(z[3] == b6.et_ns(D, 9, 30) for z in on))


class StrictSequence(unittest.TestCase):
    def setUp(self):
        self.tv, self.fee = b6._cost()

    def events(self, T, prev=PREV, **kw):
        return s.day_events(T, D, prev, None, {}, self.tv, self.fee, **kw)[0]

    def test_full_sequence(self):
        T = seq_ticks(); out = self.events(T)
        self.assertEqual(out["counts"].get("real"), 1); self.assertNotIn("placebo", out["counts"])
        e = out["events"][0]
        self.assertEqual((e["j"], e["a"], e["g"], e["f"], e["zk"], e["z"], e["pl"]), (46, 47, 48, 1, "PD", 1, 0))
        self.assertEqual(e["k"], 267); self.assertEqual(int(T.p[e["k"]]), 20060)
        self.assertEqual(e["ts"], int(T.t[267]))
        self.assertEqual((e["stop0"], e["d"]), (19995, 65))                 # rohes Tief der Absorptionskerze - 1
        self.assertEqual(e["cell"], (19996, 300.0))
        self.assertEqual((e["dmin"], e["da"], e["dg"], e["vg"]), (-301, -101, 50, 50))
        self.assertEqual(e["bits"], 1 << s.FEATS.index("vol"))             # nur Volumen-Merkmal
        net1, fill_ts, exit_ts, g1, why1 = e["res"][0]
        self.assertEqual(fill_ts, int(T.t[268]))                           # erster Trade >= t_k + 100 ms
        self.assertGreaterEqual(fill_ts, e["ts"] + s.LAT_NS)
        # X3: Fill 20065, R = 70, Ziel 20205 -> +140 Ticks
        self.assertEqual(e["res"][2][3:], (140, "target"))
        # X1: Struktur-Trailing auf Swing-Tief 20140 - 1 -> Stop 20139, Fill am Trade 20136 - 1 Tick
        self.assertEqual(e["res"][0][3:], (70, "stop"))
        # X2: keine neue Absorption, HVN-Zone erst nach Tagesende scharf -> Break-even (Fill + 3) - 1 Tick
        self.assertEqual(e["res"][1][3:], (2, "stop"))
        for c in e["ctl"]:
            self.assertEqual(c[1], -66)                                    # Gegenrichtung: Stop 65 ab Fill, Fill 20128 + 1
        self.assertNotIn("res", self.events(T, with_trades=False)["events"][0])

    def test_no_recovery(self):
        self.assertEqual(self.events(seq_ticks("norec"))["events"], [])

    def test_aggression_delta_too_small(self):
        out = self.events(seq_ticks("lowdelta"))
        self.assertEqual(out["events"], []); self.assertNotIn("stop_range", out["counts"])

    def test_absorption_low_broken(self):
        self.assertEqual(self.events(seq_ticks("broken"))["events"], [])

    def test_absorption_outside_the_retested_zone(self):
        out = self.events(seq_ticks(), prev=dict(PREV, hi=20020))
        self.assertEqual(out["events"], [])
        B = s.RBars(seq_ticks())
        self.assertEqual(s.find_setups(B, [("PD", 20016, 20024, int(B.t0[0]), False)]), {})

    def test_retest_must_come_from_outside(self):
        B = s.RBars(seq_ticks())
        self.assertEqual(len(s.find_setups(B, [("PD", 19996, 20004, int(B.t0[0]), False)])), 1)
        self.assertEqual(s.find_setups(B, [("PD", 19996, 20004, int(B.t0[46]), False)]), {})

    def test_zone_priority_and_bits(self):
        B = s.RBars(seq_ticks())
        r = s.find_setups(B, [("H15", 19994, 19998, int(B.t0[0]), True), ("PD", 19996, 20004, int(B.t0[0]), False)])
        d = r[(48, 1)]
        self.assertEqual(d["zk"], "PD"); self.assertEqual(d["z"], 1 | (1 << s.ZKINDS.index("H15")))

    def test_window_and_stop_range(self):
        out = self.events(seq_ticks(start=(9, 0)))
        self.assertEqual(out["events"], []); self.assertEqual(out["counts"].get("outside_window"), 1)
        with mock.patch.object(s, "D_MAX", 60):
            out = self.events(seq_ticks())
        self.assertEqual(out["events"], []); self.assertEqual(out["counts"].get("stop_range"), 1)

    def test_no_prev_day_no_pd_zone(self):
        self.assertEqual(self.events(seq_ticks(), prev=None)["events"], [])


class ManageV2(unittest.TestCase):
    def setUp(self):
        self.tv, self.fee = b6._cost()

    def test_identical_to_study23_with_unique_timestamps(self):
        rng = np.random.default_rng(25); n_cmp = n_saf = 0
        for case in range(400):
            n = 1500
            p = 20000 + np.cumsum(rng.integers(-2, 3, n))
            t = 1_700_000_000 * NS + np.cumsum(rng.integers(1, 400, n)) * 1_000_000
            k = int(rng.integers(0, n // 2)); side = int(rng.choice([-1, 1]))
            stop0 = int(p[k]) - side * int(rng.integers(2, 40))
            flat = int(t[int(rng.integers(k + 1, n))]) if rng.random() < 0.8 else int(t[-1]) + NS
            be_r = None if rng.random() < 0.3 else 1.0
            target_r = [None, 1.5, 2.0][int(rng.integers(0, 3))]
            m = int(rng.integers(0, 8))
            idx = np.sort(rng.choice(np.arange(k + 1, n), size=m, replace=False)) if m else []
            ev = [(int(i), int(p[i]) - side * int(rng.integers(1, 20))) for i in idx]
            f = max(int(np.searchsorted(t, t[k] + s.LAT_NS, "left")), k + 1)
            tgt = None
            if f < n and target_r is not None:
                fill = int(p[f]) + side; R = abs(fill - stop0)
                tgt = fill + side * int(math.ceil(target_r * R - 1e-9))
            r23 = s23.manage(t, p, k, side, stop0, tgt, flat, self.tv, self.fee, be_r=be_r, trail_events=ev)
            r25 = s.manage_v2(t, p, k, side, flat, self.tv, self.fee, stop0=stop0, target_r=target_r, be_r=be_r,
                              trail_events=ev)
            if r23 is None:
                if r25 is not None:
                    self.assertEqual(r25["reason"], "stop_at_fill"); n_saf += 1
                continue
            for key in ("fill_i", "fill", "exit_i", "exit", "reason", "gross", "stop_last", "R"):
                self.assertEqual(r23[key], r25[key], (case, key))
            self.assertAlmostEqual(r23["net"], r25["net"])
            n_cmp += 1
        self.assertGreater(n_cmp, 300)

    def test_sweep_stop_fill(self):
        t = np.array([0, 100, 200, 300, 300, 300, 400], np.int64) * 1_000_000
        p = np.array([100, 100, 95, 89, 85, 87, 90])
        r = s.manage_v2(t, p, 0, 1, 10 * NS, self.tv, self.fee, stop0=90)
        self.assertEqual((r["reason"], r["exit_i"], r["exit"]), ("stop", 3, 84))     # schlechtester Preis 85 - 1
        r23 = s23.manage(t, p, 0, 1, 90, None, 10 * NS, self.tv, self.fee)
        self.assertEqual(r23["exit"], 88)                                              # alte Regel: min(89, 90) - 1
        rs = s.manage_v2(t, 200 - p, 0, -1, 10 * NS, self.tv, self.fee, stop0=110)    # gespiegelt
        self.assertEqual((rs["reason"], rs["exit"]), ("stop", 116))

    def test_fill_beyond_stop_exits_immediately(self):
        t = np.array([0, 100, 100, 200, 300], np.int64) * 1_000_000
        p = np.array([100, 93, 91, 99, 120])
        self.assertIsNone(s23.manage(t, p, 0, 1, 95, None, 10 * NS, self.tv, self.fee))
        r = s.manage_v2(t, p, 0, 1, 10 * NS, self.tv, self.fee, stop0=95)
        self.assertEqual((r["reason"], r["fill_i"], r["exit_i"], r["fill"], r["exit"], r["gross"]),
                         ("stop_at_fill", 1, 1, 94, 90, -4))

    def test_stop_distance_target_and_path(self):
        t = np.arange(12, dtype=np.int64) * 200_000_000
        p = np.array([100, 100, 104, 112, 109, 115, 119, 121, 118, 121, 125, 140])
        r = s.manage_v2(t, p, 0, 1, 100 * NS, self.tv, self.fee, stop_dist=10, target_r=2.0, trail_events=[(5, 108)])
        self.assertEqual((r["fill"], r["stop0"], r["R"], r["target"]), (101, 91, 10, 121))
        self.assertEqual((r["reason"], r["exit"]), ("target", 121))
        self.assertEqual([x[2] for x in r["path"]], ["Start", "Break-even", "Trailing"])
        self.assertEqual([x[1] for x in r["path"]], [91, 101 + s23.be_offset(self.tv, self.fee), 108])


class Trailing(unittest.TestCase):
    def test_structure_and_x1(self):
        rlo = np.array([10, 8, 9, 7, 12, 11, 13]); rhi = np.array([15, 13, 14, 12, 17, 16, 18])
        B = SimpleNamespace(n=7, rlo=rlo, rhi=rhi, dec=np.array([10, 20, 30, 40, 50, 60, -1]),
                            c=np.array([12, 9, 13, 13, 16, 15, 18]))
        sh, sl = s.structure_levels(B)
        np.testing.assert_array_equal(np.nan_to_num(sh, nan=-1), [-1, -1, -1, 14, 14, 17, 17])
        np.testing.assert_array_equal(np.nan_to_num(sl, nan=-1), [-1, -1, 8, 8, 7, 7, 11])
        self.assertEqual(s.x1_events(B, 1, 2, (sh, sl)), [(50, 7), (60, 6)])   # Kerze 6 nicht abgeschlossen
        B.c = np.array([12, 9, 13, 7, 6, 15, 18])
        self.assertEqual(s.x1_events(B, -1, 2, (sh, sl)), [(50, 15)])        # Kerze 3: noch kein Swing-Hoch bekannt

    def test_x2_absorption_and_new_hvn(self):
        t = np.arange(10, dtype=np.int64) * 60 * NS
        p = np.array([100, 101, 102, 103, 104, 105, 106, 107, 108, 109])
        T = SimpleNamespace(t=t, p=p, n=10)
        B = SimpleNamespace(n=5, dec=np.array([2, 4, 6, 8, -1]), rlo=np.array([99, 100, 102, 104, 106]),
                            rhi=np.array([101, 103, 105, 107, 109]))
        ha = np.array([False, False, True, False, False])
        h15 = [(90, 95, int(t[5]) + 1), (80, 85, int(t[1])), (120, 130, int(t[7]) - 1)]
        # Entscheidung bei dec[1] = Trade 4; Absorption in Kerze 2 -> (6, 101); HVN 90-95 scharf nach Trade 5 -> (6, 89)
        self.assertEqual(s.x2_events(T, B, 1, 1, ha, h15), [(6, 89), (6, 101)])
        self.assertEqual(s.x2_events(T, B, -1, 1, ha, h15), [(6, 106), (7, 131)])


def st_ref(h, l, c, n, mult):
    """Unabhaengige Pine-Referenz (ta.atr = RMA mit SMA-Start; nz(x[1], x)); Aufwaermphase 0."""
    m = len(c); tr = [h[0] - l[0]] + [max(h[i] - l[i], abs(h[i] - c[i - 1]), abs(l[i] - c[i - 1])) for i in range(1, m)]
    atr = [math.nan] * m; out = [0] * m
    if m < n:
        return out
    atr[n - 1] = sum(tr[:n]) / n
    for i in range(n, m):
        atr[i] = (atr[i - 1] * (n - 1) + tr[i]) / n
    up = [math.nan] * m; dn = [math.nan] * m; tr_ = [math.nan] * m
    for i in range(n - 1, m):
        hl2 = (h[i] + l[i]) / 2; u = hl2 - mult * atr[i]; d = hl2 + mult * atr[i]
        up1 = u if math.isnan(up[i - 1]) else up[i - 1]; dn1 = d if math.isnan(dn[i - 1]) else dn[i - 1]
        up[i] = max(u, up1) if c[i - 1] > up1 else u
        dn[i] = min(d, dn1) if c[i - 1] < dn1 else d
        prev = 1 if math.isnan(tr_[i - 1]) else tr_[i - 1]
        tr_[i] = 1 if (prev == -1 and c[i] > dn1) else (-1 if (prev == 1 and c[i] < up1) else prev)
        out[i] = int(tr_[i])
    return out


class SuperTrend(unittest.TestCase):
    def test_against_pine_reference_and_causality(self):
        rng = np.random.default_rng(5); s0 = b6.et_ns("2023-03-01", 18, 0)
        n = 20000
        t = s0 + np.sort(rng.integers(0, 20 * 3600, n)) * NS
        p = 20000 + np.cumsum(rng.integers(-3, 4, n) + (np.arange(n) // 4000 % 2) * 2 - 1)
        T = SimpleNamespace(t=t, p=p, n=n)
        ends, dirs = s.supertrend(T, s0)
        key = (t - s0) // (5 * MIN_NS)
        hh, ll, cc = [], [], []
        for kk in np.unique(key):
            seg = p[key == kk]; hh.append(float(seg.max())); ll.append(float(seg.min())); cc.append(float(seg[-1]))
        self.assertEqual(dirs.tolist(), st_ref(hh, ll, cc, s.ST_N, s.ST_MULT))
        self.assertTrue(set(dirs[s.ST_N - 1:].tolist()) == {-1, 1})
        self.assertTrue((dirs[:s.ST_N - 1] == 0).all())
        i = 30
        self.assertEqual(s.st_at(ends, dirs, int(ends[i])), int(dirs[i]))       # Kerze i mit ihrem Ende abgeschlossen
        self.assertEqual(s.st_at(ends, dirs, int(ends[i]) - 1), int(dirs[i - 1]))
        self.assertEqual(s.st_at(ends, dirs, s0), 0)


class Bubbles(unittest.TestCase):
    def test_day_quantiles_and_thresholds(self):
        w = s.windows(D)
        a = w["range"]["NY"][0]
        n = 1200
        t = a + np.arange(n, dtype=np.int64) * NS
        T = s12.Ticks(D, t, np.full(n, 20000), np.arange(1, n + 1), np.ones(n, np.int64))
        q = s.bubble_day_quantiles(T, w)
        self.assertEqual(set(q), {"NY"}); self.assertAlmostEqual(q["NY"], float(np.quantile(np.arange(1, n + 1), 0.999)))
        T2 = s12.Ticks(D, t[:999], np.full(999, 20000), np.ones(999, np.int64), np.ones(999, np.int64))
        self.assertEqual(s.bubble_day_quantiles(T2, w), {})                  # < 1000 Bubbles im Block
        hist = [{"NY": float(i), "ASIA": 1.0} for i in range(1, 26)]
        th = s.bubble_thresholds(hist)
        self.assertAlmostEqual(th["NY"], 15.5)                               # Median der letzten 20 (6..25)
        self.assertEqual(s.bubble_thresholds(hist[:9]), {})


class Calendar(unittest.TestCase):
    def test_windows(self):
        w = s.windows(D)
        self.assertEqual(w["entry"]["NY"], (b6.et_ns(D, 9, 35), b6.et_ns(D, 15, 30)))
        self.assertEqual(w["flat"]["NY"], b6.et_ns(D, 15, 55))
        self.assertEqual(w["entry"]["LONDON"], (b6.et_ns(D, 3, 0), b6.et_ns(D, 9, 0)))
        self.assertEqual(w["entry"]["ASIA"], (b6.et_ns("2023-03-01", 19, 0), b6.et_ns(D, 2, 30)))
        self.assertEqual(s.block_of(w, b6.et_ns(D, 9, 20)), None)
        self.assertEqual(s.block_of(w, b6.et_ns(D, 9, 35)), "NY")
        short = "2023-11-24"                                                   # Sessionende 13:15 ET
        ws = s.windows(short)
        self.assertEqual(ws["flat"]["NY"], b6.et_ns(short, 13, 10))
        self.assertEqual(ws["entry"]["NY"][1], b6.et_ns(short, 12, 45))

    def test_prev_ok(self):
        import rollguard
        prev = {"day": "2023-03-03"}
        with mock.patch.object(rollguard, "same_contract", return_value=True):
            self.assertIs(s.prev_ok(prev, "2023-03-06"), prev)                 # Freitag -> Montag
            self.assertIsNone(s.prev_ok({"day": "2023-03-02"}, "2023-03-06"))  # Luecke
            self.assertIsNone(s.prev_ok(None, "2023-03-06"))
        with mock.patch.object(rollguard, "same_contract", return_value=False):
            self.assertIsNone(s.prev_ok(prev, "2023-03-06"))                   # Kontraktwechsel


class Selection(unittest.TestCase):
    def test_non_overlap_max_per_day_blocks_placebo(self):
        ts = np.array([10, 20, 30, 40, 50, 60, 70, 80, 90, 10, 20, 30])
        ex = np.array([25, 22, 35, 41, 52, 61, 71, 85, 95, 15, 25, 35])
        tab = {"ts": ts, "dayi": np.array([0] * 9 + [1] * 3), "pl": np.array([0] * 9 + [0, 1, 0]),
               "blk": np.array([2] * 8 + [0] + [2, 2, 1]), "M": np.ones((12, len(s.FEATS)), bool),
               "exit": np.stack([ex] * 3, axis=1)}
        all_ = s.SETS.index("ALL"); ny = s.SETS.index("NY")
        self.assertEqual(s.select_idx(tab, [0, 1], (), (0, all_)).tolist(), [0, 2, 3, 4, 5, 9, 11])
        self.assertEqual(s.select_idx(tab, [0, 1], (), (0, ny)).tolist(), [0, 2, 3, 4, 5, 9])
        self.assertEqual(s.select_idx(tab, [1], (), (0, all_), placebo=True).tolist(), [10])
        tab["M"][2, 0] = False
        self.assertEqual(s.select_idx(tab, [0], (0,), (0, all_)).tolist(), [0, 3, 4, 5, 6])


def synth_days():
    d, out = date(2021, 1, 4), []
    while d <= date(2024, 6, 28):
        if d.weekday() < 5:
            out.append(d.isoformat())
        d += timedelta(days=1)
    return out


def write_synth(root, planted: bool, seed: int):
    rng = np.random.default_rng(seed); tv, fee = 0.5, 0.39
    os.makedirs(os.path.join(root, "dev"))
    for day in synth_days():
        evs = []
        base = b6.et_ns(day, 1, 0)
        for i in range(6):
            pl = int(i >= 3); bits = int(rng.integers(0, 32)); ts = base + i * 3600 * NS
            mu = 30.0 if (planted and not pl and bits & 1) else -5.0
            gross = np.rint(rng.normal(mu, 60.0, 3)).astype(int)
            res = [(g * tv - 2 * fee, ts + s.LAT_NS, ts + 600 * NS, int(g), "stop") for g in gross]
            ctl = [None] * 3 if pl else [((-g - 2) * tv - 2 * fee, int(-g - 2)) for g in gross]
            evs.append({"ts": ts, "f": 1, "blk": i % 3, "z": 1, "bits": bits, "pl": pl, "res": res, "ctl": ctl})
        with open(os.path.join(root, "dev", f"{day}.pkl"), "wb") as fh:
            pickle.dump({"day": day, "events": evs, "counts": {}}, fh)
    return tv


class ReportSynthetic(unittest.TestCase):
    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="s25_")

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def test_planted_feature_is_found_and_noise_fails(self):
        tv = write_synth(os.path.join(self.root, "a"), True, 1)
        tab = s.load_table(os.path.join(self.root, "a"), "dev", tv, s.DEV[0], s.DEV[1])
        self.assertEqual(tab["nDays"], len(synth_days())); self.assertEqual(int((tab["pl"] == 1).sum()), 3 * len(synth_days()))
        rep = s.report_core(tab)
        self.assertEqual(rep["rulesPerFold"], 144)
        for f in rep["folds"]:
            self.assertIn("st5", f["selected"].split("|")[2])
        self.assertGreater(rep["oos"]["netS1"], 0)
        g = rep["gateDev"]
        for key in ("trades>=100", "pf(S1)>=1.15", "net@0.87>0", "jedesOOSJahr>0", "bootstrap_p<0.05", "zufallsRichtung_p<0.10"):
            self.assertTrue(g[key], key)
        self.assertFalse(rep["pass"])                                          # ohne Robustheitsdaten nie bestanden
        self.assertLess(rep["oos"]["placeboOOSnet"], 0)
        tv = write_synth(os.path.join(self.root, "b"), False, 2)
        rep0 = s.report_core(s.load_table(os.path.join(self.root, "b"), "dev", tv, s.DEV[0], s.DEV[1]))
        self.assertFalse(all(rep0["gateDev"].values()))


if __name__ == "__main__":
    unittest.main()
