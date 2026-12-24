"""Tests Studie 7 (Fortsetzung/Trend): Kausalitaet, Historie, Drift-Basislinie, Seiten-Test, Signalgrenzen, Mutationsprobe.
Nur synthetische Daten - kein Marktdatenzugriff. Die Balken-Ausfuehrung selbst ist in test_batch1m.py geprueft."""
from __future__ import annotations

import copy
import os
import sys
import unittest

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import batch1m as bm  # noqa: E402
import study7 as s7  # noqa: E402
from test_batch1m import DAY, FEE, TV, flat_bars, synth_day  # noqa: E402

MIN = bm.MIN_NS


def trend_day(seed: int, drift: int) -> bm.Day:
    """Synthetischer Tag mit Drift (Ticks je RTH-Minute) fuer Fortsetzungs-Signale."""
    dv = synth_day(seed)
    b = {k: np.asarray(v).copy() for k, v in dv.b.items()}
    o930 = bm.et_ns(DAY, 9, 30)
    add = np.where(b["ts_utc"] >= o930, ((b["ts_utc"] - o930) // MIN) * drift, 0)
    for c in ("o", "h", "l", "c"):
        b[c] = b[c] + add
    b["vwap"] = b["vwap"] + add
    b["buy_vol"] = np.where(b["ts_utc"] >= o930, b["buy_vol"] + (3 if drift > 0 else 0), b["buy_vol"])
    b["sell_vol"] = np.where(b["ts_utc"] >= o930, b["sell_vol"] + (3 if drift < 0 else 0), b["sell_vol"])
    return bm.Day(DAY, b)


def warm_hist(n: int = bm.HIST_MIN + 1) -> bm.Hist:
    hist = bm.Hist()
    for sd in range(10, 10 + n):
        dv = trend_day(sd, (1 if sd % 2 else -1))
        hist.add(s7.day_update(dv, s7.features(dv), hist))
    return hist


# ------------------------------------------------------------------------------------------------- Pruefungen
def check_prefix_causal():
    dv = trend_day(3, 1)
    full = s7.features(dv)
    assert len(full) > 200 and {k for k, _ in full} >= set(s7.HYPS)
    Ts = sorted({T for _, T in full})
    rng = np.random.default_rng(1)
    for T in [Ts[i] for i in rng.choice(len(Ts), size=min(30, len(Ts)), replace=False)]:
        k = dv.k(T)
        cut = {c: np.asarray(v)[:k] for c, v in dv.b.items()}
        alt = {c: np.asarray(v).copy() for c, v in dv.b.items()}
        for c in ("o", "h", "l", "c", "vwap"):
            alt[c][k:] = alt[c][k:] - 555
        for c in ("buy_vol", "sell_vol", "big_buy_vol", "n"):
            alt[c][k:] = alt[c][k:] * 7 + 2
        fc = s7.features(bm.Day(DAY, cut)); fa = s7.features(bm.Day(DAY, alt))
        for key, x in full.items():
            if key[1] == T:
                assert fc.get(key) == x and fa.get(key) == x, (key, x, fc.get(key), fa.get(key))


def check_history_only_prior_days():
    hist = warm_hist()
    dv = trend_day(77, 3)
    f = s7.features(dv)
    prev = {"day": "x", "h": int(np.max(dv.b["h"][:50])), "l": int(np.min(dv.b["l"][:50]))}
    s0 = s7.signals(dv, f, hist, prev)
    res, upd = s7.run_day(dv, hist, prev, True, TV, FEE)
    assert res["sig"] == s0
    assert sum(len(v) for v in s0.values()) > 0, s0
    h2 = copy.deepcopy(hist); h2.add(s7.day_update(dv, f, h2))
    s_leak = s7.signals(dv, f, h2, prev)
    assert s_leak != s0


def check_signal_limits_and_first_event():
    hist = warm_hist()
    for sd, dr in ((5, 2), (6, -2), (8, 1), (9, -3)):
        dv = trend_day(sd, dr)
        prev = {"day": "x", "h": int(np.max(dv.b["h"][:30])), "l": int(np.min(dv.b["l"][:30]))}
        S = s7.signals(dv, s7.features(dv), hist, prev)
        for h, v in S.items():
            sides = [x["side"] for x in v]
            assert len(v) <= 3, (h, len(v))
            if h in ("K01", "K02", "K04", "K09"):
                assert sides.count(1) <= 1 and sides.count(-1) <= 1, (h, sides)
            for x in v:
                assert x["dist"] >= bm.MIN_STOP and x["exit"] > x["T"]
        # starker Aufwaertstrend: Fortsetzungsregeln gehen long, nicht short
        if dr >= 2:
            assert all(x["side"] == 1 for h in ("K01", "K03", "K07") for x in S[h]), S
            assert any(S[h] for h in ("K01", "K03", "K07")), S


def check_baseline_and_grid():
    b = flat_bars(DAY); dv = bm.Day(DAY, b)
    g = s7.open_grid(dv)
    k930 = dv.k(bm.et_ns(DAY, 9, 30))
    assert g[0] == b["o"][k930] and np.isnan(g[-1])               # 16:00 liegt nach Flat
    dt = trend_day(4, 2); gt = s7.open_grid(dt)
    for mm in (0, 30, 177, 389):
        T = bm.et_ns(DAY, 9, 30) + mm * MIN
        assert gt[mm] == dt.b["o"][dt.k(T)], mm
    grids = np.array([[100.0, 104.0, 110.0], [100.0, 96.0, 90.0], [100.0, 108.0, np.nan]])
    grids = np.pad(grids, ((0, 0), (0, s7.GRID_MIN - 3)), constant_values=np.nan)
    v = s7.baseline_long(grids, 0, 1, 1, TV, FEE)
    assert abs(v - np.mean([(4 - 2) * TV - 2 * FEE, (-4 - 2) * TV - 2 * FEE, (8 - 2) * TV - 2 * FEE])) < 1e-9
    v2 = s7.baseline_long(grids, 0, 2, 1, TV, FEE)               # NaN-Tag faellt heraus
    assert abs(v2 - np.mean([(10 - 2) * TV - 2 * FEE, (-10 - 2) * TV - 2 * FEE])) < 1e-9
    assert np.isnan(s7.baseline_long(grids, 2, 1, 1, TV, FEE))
    assert s7.minute_index(DAY, bm.et_ns(DAY, 10, 0)) == 30


def check_side_test():
    rng = np.random.default_rng(2)
    neg = rng.normal(-5, 10, 300); pos = rng.normal(5, 10, 300)
    assert s7.side_negative_p(neg) < 0.01 and s7.side_negative_p(pos) > 0.99
    assert np.isnan(s7.side_negative_p(np.array([1.0, 2.0])))


def check_controls():
    hist = warm_hist()
    dv = trend_day(21, 2)
    res, _ = s7.run_day(dv, hist, None, True, TV, FEE)
    for h in s7.HYPS:
        c = res["hyp"][h]["CTRL"]
        assert set(c["dir"]) == set(s7.SEEDS) and set(c["time"]) == set(s7.SEEDS)
        if not res["hyp"][h]["S1"]:
            assert all(x == 0 for x in c["dir"].values()) and all(x == 0 for x in c["time"].values())


def check_prev_day():
    assert s7.prev_trading_day("2022-06-13") == "2022-06-10"          # Montag -> Freitag
    assert s7.prev_trading_day("2022-06-15") == "2022-06-14"


CHECKS = (check_prefix_causal, check_history_only_prior_days, check_signal_limits_and_first_event, check_baseline_and_grid,
          check_side_test, check_controls, check_prev_day)


class Study7Tests(unittest.TestCase):
    def test_prefix_causal(self): check_prefix_causal()
    def test_history_only_prior_days(self): check_history_only_prior_days()
    def test_signal_limits_and_first_event(self): check_signal_limits_and_first_event()
    def test_baseline_and_grid(self): check_baseline_and_grid()
    def test_side_test(self): check_side_test()
    def test_controls(self): check_controls()
    def test_prev_day(self): check_prev_day()

    def test_mutants_detected(self):
        orig = {"px": bm.Day.px, "cum": s7.cum_at, "run_day": s7.run_day, "base": s7.baseline_long, "sig": s7.signals,
                "side": s7.side_negative_p, "grid": s7.open_grid}

        def px_look(self, T):
            k = self.k(T)
            return int(self.b["c"][min(k, self.n - 1)]) if self.n else None

        def cum_look(arr, k):
            return arr[min(k, len(arr) - 1)] if len(arr) else None

        def run_leak(dv, hist, prev, trade, tv, fee_side):
            f = s7.features(dv); hist.add(s7.day_update(dv, f, hist))
            res = {"day": dv.day, "warmup": not trade, "grid": s7.open_grid(dv), "flat": dv.flat}
            if trade:
                sg = orig["sig"](dv, f, hist, prev); res["sig"] = sg; res["hyp"] = {}
                for h, sigs in sg.items():
                    ex = {s["T"]: s["exit"] for s in sigs}
                    r = {nm: bm.simulate(dv, sigs, sl, tv, fee_side) for nm, sl in s7.SLIPS.items()}
                    for tr in r["S1"]:
                        tr["exit_plan"] = ex[tr["T"]]
                    r["CTRL"] = s7.controls(dv, h, r["S1"], tv, fee_side); res["hyp"][h] = r
            return res, {"vals": {}, "roll": {}}

        def base_flip(grids, tm, xm, slip, tv, fee_side):
            return -orig["base"](grids, tm, xm, slip, tv, fee_side)

        def sig_not_first(dv, f, hist, prev):
            S = orig["sig"](dv, f, hist, prev)
            for h in ("K01", "K04", "K09"):
                S[h] = S[h] + [dict(x, T=x["T"] + 5 * MIN) for x in S[h]]
            return S

        def side_flip(nets):
            p = orig["side"](nets)
            return p if np.isnan(p) else 1 - p

        def grid_shift(dv):
            g = orig["grid"](dv)
            return np.r_[g[1:], np.nan]

        mutants = {"lookahead": ("px", px_look), "cumLookahead": ("cum", cum_look), "histLeak": ("run_day", run_leak),
                   "baselineSign": ("base", base_flip), "notFirstEvent": ("sig", sig_not_first), "sideTestFlip": ("side", side_flip),
                   "gridShift": ("grid", grid_shift)}
        detected = {}
        for name, (what, fn) in mutants.items():
            if what == "px":
                bm.Day.px = fn
            else:
                setattr(s7, {"cum": "cum_at", "run_day": "run_day", "base": "baseline_long", "sig": "signals",
                             "side": "side_negative_p", "grid": "open_grid"}[what], fn)
            caught = False
            try:
                for c in CHECKS:
                    try:
                        c()
                    except (AssertionError, IndexError, TypeError, KeyError, ValueError):
                        caught = True; break
            finally:
                bm.Day.px = orig["px"]; s7.cum_at = orig["cum"]; s7.run_day = orig["run_day"]; s7.baseline_long = orig["base"]
                s7.signals = orig["sig"]; s7.side_negative_p = orig["side"]; s7.open_grid = orig["grid"]
            detected[name] = caught
        self.assertTrue(all(detected.values()), detected)


if __name__ == "__main__":
    unittest.main()
