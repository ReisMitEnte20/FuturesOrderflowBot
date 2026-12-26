"""Tests Studie 40 (synthetische Daten, keine Marktdaten): Kontext, Volumenprofil, Level-Beruehrung, gescheiterte Auktion,
VWAP-Sigma, 1-min-Kerzen und Absorption am Kerzenextrem, Merkmale, Ein-/Ausstieg, Handel mit einer Position,
Zufalls-Benchmark, Walk-forward ohne Blick in die Zukunft, Gate, VAL-Urteil, Sperren."""
import os
import sys
import tempfile
import unittest
from collections import deque

import numpy as np

os.environ.setdefault("FOB_STUDY40_OUT", tempfile.mkdtemp(prefix="s40test_"))
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study38 as s38  # noqa: E402
import study40 as s40  # noqa: E402

DAY = "2022-03-01"                                                   # Dienstag
NS = b6.NS
N = s38.GRID_S + 1
T0 = b6.et_ns(DAY, 9, 30)
NAN = float("nan")
F = s40.FAMS.index
L = s40.LEVELS.index


def ticks(t, p, v=None, s=None):
    t = np.asarray(t, np.int64); n = len(t)
    v = np.ones(n, np.int64) if v is None else np.asarray(v, np.int64)
    s = np.ones(n, np.int64) if s is None else np.asarray(s, np.int64)
    return s12.Ticks(DAY, t, np.asarray(p, np.int64), v, s)


def hist20(last: dict, v60m=False):
    h = [{"day": f"2022-01-{i + 1:02d}", "high": 0, "low": 0, "close": 0, "range": 50.0, "cdabs": 10.0} for i in range(19)] + [last]
    if v60m:
        for i, x in enumerate(h):
            x["v60m"] = np.full(391, float(i), np.float32)
    return deque(h, maxlen=20)


class Context(unittest.TestCase):
    PREV = {"day": "2022-02-28", "high": 1100.0, "low": 900.0, "close": 950.0, "range": 150.0, "cdabs": 30.0,
            "poc": 960.0, "vah": 1000.0, "val": 920.0}

    def test_prev_day_levels_overnight_profile_and_rollover(self):
        T = ticks([T0 - 3600 * NS, T0 - 1800 * NS, T0 - 60 * NS, T0, T0 + NS], [990, 1010, 1010, 1000, 1001])
        cx = s40.day_ctx(T, {"x": 1}, DAY, hist20(dict(self.PREV)), "MNQ", same_contract=lambda *a: True)
        self.assertEqual((cx["open"], cx["onh"], cx["onl"], cx["onpoc"]), (1000.0, 1010.0, 990.0, 1010.0))
        self.assertEqual((cx["pdh"], cx["pdl"], cx["pdc"], cx["ppoc"], cx["pvah"], cx["pval"]), (1100.0, 900.0, 950.0, 960.0, 1000.0, 920.0))
        self.assertAlmostEqual(cx["atr"], (19 * 50 + 150) / 20)
        self.assertEqual(cx["dow"], 1); self.assertIsNone(cx["vtod"])
        cx2 = s40.day_ctx(T, {"x": 1}, DAY, hist20(dict(self.PREV)), "MNQ", same_contract=lambda *a: False)  # Rollwechsel
        self.assertTrue(np.isnan(cx2["pdh"]) and np.isnan(cx2["ppoc"]) and np.isnan(cx2["pval"]))
        self.assertIsNone(s40.day_ctx(T, {"x": 1}, DAY, deque(list(hist20(dict(self.PREV)))[:10]), "MNQ"))  # Vorlauf

    def test_time_of_day_volume_median(self):
        T = ticks([T0 - 60 * NS, T0], [990, 1000])
        cx = s40.day_ctx(T, {"x": 1}, DAY, hist20(dict(self.PREV), v60m=True), "MNQ", same_contract=lambda *a: True)
        self.assertEqual(cx["vtod"].shape, (391,)); self.assertAlmostEqual(float(cx["vtod"][5]), 9.5)    # Median von 0..19

    def test_day_record_profile_only_rth(self):
        T = ticks([T0 - NS, T0 + NS, T0 + 2 * NS, T0 + 23400 * NS, T0 + 23401 * NS], [300, 100, 101, 102, 200], [99, 3, 1, 1, 50])
        G = {"RH": np.full(N, 102.0), "RL": np.full(N, 100.0), "P": np.full(N, 102.0), "CD": np.full(N, -7.0), "V60": np.full(N, 5.0)}
        r = s40.day_record(T, G, DAY)
        self.assertEqual((r["poc"], r["vah"], r["val"]), (100.0, 101.0, 100.0))
        self.assertEqual((r["range"], r["cdabs"], len(r["v60m"])), (2.0, 7.0, 391))


class Profile(unittest.TestCase):
    def test_poc_and_value_area(self):
        self.assertEqual(s40.profile(np.array([10, 10, 10, 11, 11, 12, 9]), np.ones(7)), (10.0, 11.0, 10.0))
        self.assertEqual(s40.profile(np.array([1, 1, 2, 2]), np.ones(4)), (1.0, 2.0, 1.0))      # Gleichstand -> tiefster POC
        self.assertEqual(s40.profile(np.array([5, 6, 7]), np.array([1, 10, 1])), (6.0, 6.0, 6.0))
        self.assertTrue(all(np.isnan(x) for x in s40.profile(np.array([], np.int64), np.array([]))))


class Levels(unittest.TestCase):
    def test_touch_after_approach_cooldown_and_ib_only_after_10(self):
        P = np.full(N, 100.0); P[600:900] = 90; P[900:950] = 100; P[950:1000] = 95; P[1000:1250] = 101; P[1250:1300] = 92
        P[1300:] = 100
        G = {"P": P, "VW": np.full(N, NAN), "ibh": 100.0, "ibl": 80.0}
        ev = s40.level_events(G, {"PDH": 100.0, "IBH": 100.0}, 100.0, 300, 21600)
        self.assertEqual([e for e in ev if e[2] == L("PDH")], [(900, 1, L("PDH")), (1300, 1, L("PDH"))])   # 1000 in der Sperrzeit
        self.assertEqual([e for e in ev if e[2] == L("IBH")], [])                                     # vor 10:00 keine IB-Beruehrung
        P2 = np.full(N, 100.0); P2[2000:2400] = 110; P2[2400:] = 100
        ev2 = s40.level_events({"P": P2, "VW": np.full(N, NAN), "ibh": 100.0, "ibl": 80.0}, {"IBH": 100.0}, 100.0, 300, 21600)
        self.assertEqual(ev2, [(2400, -1, L("IBH"))])                                                  # von oben -> Richtung -1

    def test_small_approach_is_no_event(self):
        P = np.full(N, 100.0); P[600:900] = 97                                                          # nur 3 Ticks entfernt (< 5)
        self.assertEqual(s40.level_events({"P": P, "VW": np.full(N, NAN), "ibh": NAN, "ibl": NAN}, {"PDH": 100.0}, 100.0, 300, 21600), [])


class Reclaim(unittest.TestCase):
    def run_(self, P, lv=None):
        return s40.reclaim_events({"P": P, "VW": np.full(N, NAN)}, lv or {"PDH": 100.0}, 100.0, 300, 21600)

    def test_failed_breakout_above_and_below(self):
        P = np.full(N, 100.0); P[300:600] = 90; P[600:700] = 103; P[700:] = 98
        self.assertEqual(self.run_(P), [(700, -1, L("PDH"))])                       # 3 Ticks darueber, nach 100 s zurueck
        Q = np.full(N, 100.0); Q[300:600] = 110; Q[600:700] = 97; Q[700:] = 102
        self.assertEqual(self.run_(Q), [(700, 1, L("PDH"))])

    def test_sweep_too_far_too_slow_and_ib_before_10(self):
        P = np.full(N, 100.0); P[300:600] = 90; P[600:700] = 115; P[700:] = 98
        self.assertEqual(self.run_(P), [])                                         # 15 Ticks > max(2, 0,1 ATR) = 10
        Q = np.full(N, 100.0); Q[300:600] = 90; Q[600:1000] = 103; Q[1000:] = 98
        self.assertEqual(self.run_(Q), [])                                         # Rueckeroberung erst nach 400 s
        R = np.full(N, 100.0); R[300:600] = 90; R[600:700] = 103; R[700:] = 98
        self.assertEqual(self.run_(R, {"IBH": 100.0}), [])                         # Durchbruch vor 10:00
        S = np.full(N, 100.0); S[2000:2300] = 90; S[2300:2400] = 103; S[2400:] = 98
        self.assertEqual(self.run_(S, {"IBH": 100.0}), [(2400, -1, L("IBH"))])


class Vwap(unittest.TestCase):
    def test_sigma(self):
        T = ticks([T0 - 10 * NS, T0 + NS, T0 + 2 * NS], [50, 100, 102], [5, 1, 1])
        vs = s40.vw_sigma(T, {"t0": T0, "g": T0 + np.arange(4) * NS})
        self.assertTrue(np.isnan(vs[0])); self.assertEqual(vs[1:].tolist(), [0.0, 1.0, 1.0])

    def test_two_sigma_extension_events(self):
        P = np.full(N, 100.0); P[1000:1100] = 111; P[2000:2100] = 111; P[2200:2300] = 111; P[2600:2700] = 111; P[3000:3100] = 89
        G = {"P": P, "VW": np.full(N, 100.0), "VS": np.full(N, 5.0)}
        self.assertEqual(s40.vwext_events(G, 300, 21600), [(2000, 1), (2600, 1), (3000, -1)])   # vor 10:00 nicht, Sperrzeit 300 s


class Candles(unittest.TestCase):
    def test_candle_values_and_extreme_delta(self):
        T = ticks([T0, T0 + 10 * NS, T0 + 20 * NS, T0 + 30 * NS, T0 + 40 * NS, T0 + 50 * NS, T0 + 60 * NS, T0 + 150 * NS],
                  [500, 100, 103, 102, 99, 101, 101, 104], [9, 2, 5, 1, 3, 1, 1, 1], [1, 1, 1, -1, -1, 1, 1, 1])
        C = s40.candles(T, {"g": T0 + np.arange(N, dtype=np.int64) * NS})
        self.assertEqual(len(C["o"]), 390)
        self.assertEqual((C["o"][0], C["c"][0], C["hi"][0], C["lo"][0]), (100.0, 101.0, 103.0, 99.0))   # Trade um 09:30:00 gehoert nicht dazu
        self.assertEqual((C["topD"][0], C["botD"][0]), (4.0, -1.0))           # 103:+5, 102:-1 | 100:+2, 99:-3
        self.assertTrue(np.isnan(C["o"][1])); self.assertEqual(C["topD"][1], 0.0); self.assertEqual(C["o"][2], 104.0)

    def test_absorption_at_extreme_events(self):
        m = 390
        C = {"o": np.full(m, 95.0), "c": np.full(m, 96.0), "hi": np.full(m, 100.0), "lo": np.full(m, 90.0), "topD": np.zeros(m), "botD": np.zeros(m)}
        C["hi"][2], C["o"][2], C["c"][2], C["topD"][2] = 101, 100, 98, 1               # vor 09:35 -> kein Ereignis
        C["hi"][10], C["o"][10], C["c"][10], C["topD"][10] = 105, 104, 101, 3          # 30-min-Hoch, Kaeufer oben, rot
        C["hi"][11], C["o"][11], C["c"][11], C["topD"][11] = 104, 104, 101, 3          # kein neues Hoch
        C["lo"][12], C["o"][12], C["c"][12], C["botD"][12] = 85, 86, 89, -2            # 30-min-Tief, Verkaeufer unten, gruen
        C["o"][13], C["c"][13], C["topD"][13] = 96, 96, 5                              # nicht rot
        self.assertEqual(s40.abstop_events(C, 300, 21600), [(660, -1), (780, 1)])


def grid_stub(k=2000):
    G = {"P": np.full(N, 1000.0), "VW": np.full(N, 990.0), "CD": np.full(N, 500.0), "S30": np.full(N, 200.0), "D60": np.full(N, -100.0),
         "dP60": np.full(N, 10.0), "V60": np.full(N, 3000.0), "RH": np.full(N, 1040.0), "RL": np.full(N, 960.0), "ibh": 1030.0, "ibl": 970.0,
         "VS": np.full(N, 4.0)}
    G["P"][k - 300] = 990.0; G["P"][k - 1800] = 950.0; G["P"][s38.K_IB] = 1020.0; G["P"][0] = 980.0; G["V60"][k - 300] = 6000.0
    return G


def candle_stub(j, top, bot, o, c):
    m = 390
    C = {"o": np.full(m, NAN), "c": np.full(m, NAN), "hi": np.full(m, NAN), "lo": np.full(m, NAN), "topD": np.zeros(m), "botD": np.zeros(m)}
    C["o"][j], C["c"][j], C["topD"][j], C["botD"][j] = o, c, top, bot
    return C


TH = {"s30": 100.0, "d60": 50.0, "sd30": 5.0, "v60_hi": 1000.0}


class Features(unittest.TestCase):
    CX = {"open": 980.0, "onh": 1015.0, "onl": 940.0, "pdh": 1060.0, "pdl": 900.0, "pdc": 970.0, "atr": 100.0, "cdmed": 250.0,
          "pvah": 975.0, "pval": 950.0, "dow": 1, "vtod": np.full(391, 1500.0)}

    def test_directional_values(self):
        G = grid_stub(); Gp = grid_stub(); cxp = {"open": 995.0, "atr": 50.0, "cdmed": 100.0}
        G["C1"] = candle_stub(32, 50.0, -25.0, 990.0, 1000.0); Gp["C1"] = candle_stub(32, 20.0, 0.0, 1.0, 1.0)  # 2000 // 60 - 1 = 32
        rows = np.array([[F("BURST"), -1, 2000, 1], [F("LEVEL"), L("PDC"), 2000, -1]])
        X = s40.features(G, Gp, dict(self.CX), cxp, TH, rows, 0, {"d60": 40.0})
        c = {f: i for i, f in enumerate(s40.FEATS)}
        self.assertEqual(X[0, c["fam_BURST"]], 1); self.assertEqual(X[1, c["fam_LEVEL"]], 1); self.assertEqual(X[1, c["lvl_PDC"]], 1)
        self.assertAlmostEqual(X[0, c["b_open"]], 0.2); self.assertAlmostEqual(X[1, c["b_open"]], -0.2)
        self.assertAlmostEqual(X[0, c["mom5"]], 0.1); self.assertAlmostEqual(X[0, c["mom30"]], 0.5); self.assertAlmostEqual(X[0, c["mom60"]], 0.2)
        self.assertAlmostEqual(X[0, c["cd_norm"]], 2.0); self.assertAlmostEqual(X[0, c["of_d60"]], -2.0)
        self.assertEqual(X[0, c["ib_dir"]], 1.0); self.assertAlmostEqual(X[0, c["ib_eff"]], 40 / 60)
        self.assertAlmostEqual(X[0, c["dist_ahead"]], 0.15)                    # naechstes Level oberhalb: ONH 1015
        self.assertAlmostEqual(X[1, c["dist_ahead"]], 0.1)                     # Short: naechstes Level darunter: VWAP 990
        self.assertAlmostEqual(X[0, c["rng_pos_d"]], 0.5)
        self.assertEqual(X[0, c["dow"]], 1); self.assertEqual(X[0, c["open_va"]], 1.0); self.assertEqual(X[1, c["open_va"]], -1.0)
        self.assertAlmostEqual(X[0, c["vw_z"]], 2.5); self.assertAlmostEqual(X[1, c["vw_z"]], -2.5)
        self.assertAlmostEqual(X[0, c["v_exh"]], 0.5); self.assertAlmostEqual(X[0, c["v60_tod"]], 2.0)
        self.assertAlmostEqual(X[0, c["p_b_open"]], 0.1); self.assertAlmostEqual(X[0, c["rel_open"]], 0.1)
        self.assertAlmostEqual(X[1, c["rel_open"]], -0.1); self.assertAlmostEqual(X[0, c["rel_mom30"]], -0.5)
        self.assertAlmostEqual(X[0, c["top_d"]], 1.0); self.assertAlmostEqual(X[0, c["bot_d"]], -0.5); self.assertAlmostEqual(X[0, c["c1m"]], 0.1)
        self.assertAlmostEqual(X[1, c["top_d"]], -1.0); self.assertAlmostEqual(X[0, c["p_top_d"]], 0.5)

    def test_without_partner_and_previous_day(self):
        G = grid_stub(); cx = {"open": 980.0, "onh": NAN, "onl": NAN, "pdh": NAN, "pdl": NAN, "pdc": NAN, "atr": 100.0, "cdmed": 250.0}
        rows = np.array([[F("LEVEL"), L("PPOC"), 2000, 1], [F("BURST"), -1, 2000, 1], [F("LEVEL"), L("PPOC"), 2000, -1],
                         [F("LEVEL"), L("PPOC"), 2000, 1]])
        X = s40.features(G, None, cx, None, TH, rows, 1)
        self.assertEqual(X[:, s40.FEATS.index("touchn")].tolist(), [0, 0, 1, 2])
        for f in ("b_pdc", "gap", "open_va", "p_b_open", "rel_open", "v60_tod", "top_d", "p_top_d"):
            self.assertEqual(X[0, s40.FEATS.index(f)], 0.0, f)                 # fehlende Information -> neutral

    def test_confluence_window(self):
        G = grid_stub(3000); cx = {"open": 980.0, "onh": NAN, "onl": NAN, "pdh": NAN, "pdl": NAN, "pdc": NAN, "atr": 100.0, "cdmed": 250.0}
        rows = np.array([[F("ABSORB"), -1, 2700, 1], [F("BURST"), -1, 2810, -1], [F("LEVEL"), L("VWAP"), 2990, 1], [F("LEVEL"), L("PDH"), 3000, 1]])
        X = s40.features(G, None, cx, None, TH, rows, 0)
        cf = {f: X[:, s40.FEATS.index(f"cf_{f}")].tolist() for f in ("ABSORB", "BURST", "LEVEL")}
        self.assertEqual(cf["ABSORB"], [0, -1, 0, 0])                          # 180-s-Fenster, gegengerichtet = -1
        self.assertEqual(cf["BURST"], [0, 0, -1, 0])                           # 2810 liegt 190 s vor 3000 -> ausserhalb
        self.assertEqual(cf["LEVEL"], [0, 0, 0, 1])                            # nur fruehere oder gleichzeitige Ereignisse


class Outcomes(unittest.TestCase):
    def test_latency_horizons_and_flat(self):
        t = T0 + np.arange(0, 23400) * NS
        T = s12.Ticks(DAY, t, 1000 + np.arange(23400) // 60, np.ones(23400, np.int64), np.ones(23400, np.int64))
        G = {"g": T0 + np.arange(N, dtype=np.int64) * NS}
        flat = T0 + 23340 * NS
        ok, te, pe, tx, px = s40.outcomes(T, G, np.array([600, 23000, 23345]), flat)
        self.assertEqual(ok.tolist(), [True, True, False])
        self.assertEqual(te[0], T0 + 601 * NS)
        self.assertEqual(tx[0].tolist(), [T0 + (601 + H + 1) * NS for H in s40.HORIZONS])
        self.assertEqual(tx[1, 2], flat + NS)                                   # 30 min ueber flat -> Glattstellung


def tab_stub(pred_rows):
    n = len(pred_rows)
    return {"n": n, "day": np.array([DAY] * n), "instr": np.zeros(n, int), "fam": np.zeros(n, int), "k": np.array([r[0] for r in pred_rows]),
            "d": np.array([r[1] for r in pred_rows]), "te": np.array([r[2] for r in pred_rows]), "pe": np.array([r[3] for r in pred_rows]),
            "tx": np.array([[r[4]] * 3 for r in pred_rows]), "px": np.array([[r[5]] * 3 for r in pred_rows]),
            "atr": np.full(n, 100.0), "tv": np.full(n, 0.5), "fee": np.full(n, 0.5)}


class Trading(unittest.TestCase):
    def test_threshold_one_position_rev_and_double_costs(self):
        tab = tab_stub([(400, 1, 10, 1000, 50, 1020), (410, 1, 20, 1000, 60, 1030), (900, 1, 70, 1000, 90, 980), (950, 1, 95, 1000, 99, 1100)])
        pred = np.array([0.05, 0.5, -0.05, 0.03])                                # *ATR 100 -> 5, 50, -5, 3 Ticks; Kosten 4 Ticks
        tr = s40.simulate(tab, pred, 1)
        self.assertEqual([(t["mode"], t["grossTicks"]) for t in tr], [("CONT", 20), ("REV", 20)])   # 2. besetzt, 4. unter Kosten
        self.assertEqual(tr[0]["net"], (20 - 2) * 0.5 - 1.0); self.assertEqual(tr[0]["net2"], (20 - 4) * 0.5 - 2.0)
        self.assertEqual(s40.stressed(tr)["netUsd"], 12.0)
        self.assertEqual(s40.splits(tr)["CONT"], [1, 8.0])

    def test_cost_ticks(self):
        self.assertEqual(s40.cost_ticks(0.5, 0.5), 4.0); self.assertAlmostEqual(s40.cost_ticks(1.25, 0.5), 2.8)


def bench_tab(moves):
    n = len(moves)
    return {"n": n, "day": np.array(["2022-01-03"] * n), "instr": np.zeros(n, int), "pe": np.zeros(n, int),
            "px": np.column_stack([np.array(moves)] * 3), "tv": np.full(n, 0.5), "fee": np.full(n, 0.5)}


class Benchmark(unittest.TestCase):
    def test_pure_drift_is_not_an_edge(self):
        tab = bench_tab([5] * 200)                                               # jede Long-Position gewinnt gleich viel
        tr = [{"i": i, "side": 1, "net": (5 - 2) * 0.5 - 1.0} for i in range(50)]
        self.assertEqual(s40.bench(tab, np.zeros(200), tr, 0, s40.FOLDS, n=200)["p"], 1.0)

    def test_real_selection_skill(self):
        tab = bench_tab([10, -10] * 100)
        tr = [{"i": i, "side": 1, "net": (10 - 2) * 0.5 - 1.0} for i in range(0, 100, 2)]
        b = s40.bench(tab, np.zeros(200), tr, 0, s40.FOLDS, n=200)
        self.assertLess(b["p"], 0.01); self.assertAlmostEqual(b["modelMeanNet"], 3.0)
        self.assertEqual(s40.bench(tab, np.zeros(200), [], 0, s40.FOLDS)["p"], 1.0)

    def test_deciles_and_bootstrap_shape(self):
        rng = np.random.default_rng(3); n = 500
        tab = {"atr": np.full(n, 100.0), "d": np.ones(n, int), "pe": np.zeros(n, int), "px": rng.integers(-20, 20, size=(n, 3)),
               "tv": np.full(n, 0.5), "fee": np.full(n, 0.5)}
        dec = s40.deciles(tab, rng.normal(size=n), 0)
        self.assertEqual(len(dec), 10); self.assertEqual(sum(x["n"] for x in dec), n)
        tr = [{"day": f"2022-01-{i % 28 + 1:02d}", "instr": "MNQ", "net": float(i % 7 - 3)} for i in range(100)]
        lo, hi = s40.boot_ci(tr); self.assertLess(lo, hi)


def wf_tab(flip_future=False, n_per_day=40):
    import datetime as dt
    rng = np.random.default_rng(1)
    days = []
    d0 = dt.date(2021, 1, 4)
    while d0 <= dt.date(2024, 6, 28):
        if d0.weekday() < 5 and d0.day % 3 == 0:
            days.append(d0.isoformat())
        d0 += dt.timedelta(days=1)
    day = np.repeat(days, n_per_day); n = len(day)
    X = rng.normal(size=(n, len(s40.FEATS)))
    sgn = np.sign(X[:, 0])
    if flip_future:
        sgn = np.where(day >= "2022-01-01", -sgn, sgn)
    y_ticks = (0.5 * sgn + rng.normal(size=n)) * 10
    return {"n": n, "day": day, "X": X, "d": np.ones(n, int), "pe": np.zeros(n, int), "px": np.round(np.column_stack([y_ticks] * 3)).astype(int),
            "atr": np.full(n, 10.0)}


class WalkForward(unittest.TestCase):
    def test_only_test_halves_predicted_and_signal_found(self):
        tab = wf_tab()
        for model in ("gbm", "ridge"):
            pr, imps = s40.walk_forward(tab, 0, model)
            self.assertEqual(len(imps), len(s40.FOLDS))
            self.assertTrue(np.isnan(pr[tab["day"] < "2022-01-01"]).all())
            for a, z in s40.FOLDS:
                m = (tab["day"] >= a) & (tab["day"] <= z)
                self.assertTrue(np.isfinite(pr[m]).all())
                self.assertGreater(np.corrcoef(pr[m], np.sign(tab["X"][m, 0]))[0, 1], 0.3, model)

    def test_no_look_ahead(self):
        tab = wf_tab(flip_future=True)
        pr, imps = s40.walk_forward(tab, 0)
        m = (tab["day"] >= s40.FOLDS[0][0]) & (tab["day"] <= s40.FOLDS[0][1])
        self.assertGreater(np.corrcoef(pr[m], np.sign(tab["X"][m, 0]))[0, 1], 0.3)   # erstes Halbjahr folgt nur 2021
        self.assertEqual(s40._top(imps[0])[0], s40.FEATS[0])                        # wichtigstes Merkmal = das echte Signal


class Gates(unittest.TestCase):
    def ev(self, t, net_mnq, net_es, folds):
        return {"all": {"trades": 300, "tDay": t, "meanDayUsd": 5.0}, "perInstr": {"MNQ": {"netUsd": net_mnq}, "ES": {"netUsd": net_es}},
                "folds": [{"netUsd": x} for x in folds]}

    def test_gate_choose_val(self):
        ok_s, ok_b = {"netUsd": 10.0}, {"p": 0.01}
        self.assertTrue(s40.gate(self.ev(2.5, 10, 5, [1, 1, 1, -1, 1]), ok_s, ok_b)["passed"])
        self.assertFalse(s40.gate(self.ev(2.5, 10, -5, [1, 1, 1, 1, 1]), ok_s, ok_b)["passed"])
        self.assertFalse(s40.gate(self.ev(2.5, 10, 5, [1, 1, -1, -1, 1]), ok_s, ok_b)["passed"])
        self.assertFalse(s40.gate(self.ev(2.5, 10, 5, [1] * 5), {"netUsd": -1.0}, ok_b)["passed"])      # doppelte Kosten
        self.assertFalse(s40.gate(self.ev(2.5, 10, 5, [1] * 5), ok_s, {"p": 0.2})["passed"])            # Zufall nicht geschlagen
        res = {300: {"eval": self.ev(2.1, 1, 1, [1] * 5), "gate": {"passed": True}}, 900: {"eval": self.ev(2.6, 1, 1, [1] * 5), "gate": {"passed": True}},
               1800: {"eval": self.ev(3.0, 1, 1, [1] * 5), "gate": {"passed": False}}}
        self.assertEqual(s40.choose(res), 900)
        self.assertIsNone(s40.choose({300: {"eval": self.ev(1.0, 1, 1, [1] * 5), "gate": {"passed": False}}}))
        v = {"all": {"meanDayUsd": 3.0, "tDay": 1.7}, "perInstr": {"MNQ": {"netUsd": 1}, "ES": {"netUsd": 1}}}
        self.assertTrue(s40.val_verdict(v, {"netUsd": 1.0})["passed"]); self.assertFalse(s40.val_verdict(v, {"netUsd": -1.0})["passed"])

    def test_val_fail_closed_without_walkforward(self):
        import research_register as rr
        with self.assertRaises(rr.RegisterViolation):
            s40._guard_period("VAL")

    def test_feature_count(self):
        self.assertEqual(len(s40.FEATS), 11 + 13 + 41 + 11)
        self.assertEqual(len(set(s40.FEATS)), len(s40.FEATS))


if __name__ == "__main__":
    unittest.main()
