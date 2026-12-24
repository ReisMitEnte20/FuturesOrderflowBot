"""Tests Studie 6 (bars1m + batch1m): Balkenbau, Balken-Ausfuehrung, Kausalitaet, Historie, Kontrollen, Mutationsprobe.
Nur synthetische Daten - kein Marktdatenzugriff."""
from __future__ import annotations

import copy
import os
import sys
import unittest

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import batch1m as bm  # noqa: E402

NS, MIN = bm.NS, bm.MIN_NS
DAY = "2022-06-15"          # Mittwoch, regulaere Sitzung
TV, FEE = 0.5, 0.39


def synth_ticks(seed: int, day: str = DAY, per_min: int = 6, scale: int = 1):
    """Zufallspfad ueber die ganze Sitzung (Tick-Ebene), Seite +-1, Groesse 1..30."""
    rng = np.random.default_rng(seed)
    st = bars1m.session_start_ns(day); en = bm.session_end_ns(day)
    nmin = (en - st) // MIN
    t = np.sort(st + rng.integers(0, nmin * MIN, size=nmin * per_min))
    steps = rng.choice((-1, 0, 1), size=len(t), p=(0.3, 0.4, 0.3))
    p = 50000 + np.cumsum(steps * scale)
    v = np.where(rng.random(len(t)) < 0.02, rng.integers(10, 30, len(t)), rng.integers(1, 4, len(t)))
    s = np.where(rng.random(len(t)) < 0.5, 1, -1)
    return p.astype(np.int64), v.astype(np.int64), s.astype(np.int64), t.astype(np.int64)


def synth_day(seed: int, day: str = DAY, scale: int = 1) -> bm.Day:
    p, v, s, t = synth_ticks(seed, day, scale=scale)
    return bm.Day(day, bars1m.build_bars(day, p, v, s, t, bars1m.session_start_ns(day)))


def flat_bars(day: str, n: int = 1380, price: int = 1000) -> dict:
    st = bars1m.session_start_ns(day)
    m = np.arange(n, dtype=np.int64)
    z = np.zeros(n, dtype=np.int64)
    return {"m": m, "ts_utc": st + m * MIN, "et_hm": z, "night": np.zeros(n, bool), "o": z + price, "h": z + price,
            "l": z + price, "c": z + price, "t_first": st + m * MIN, "t_last": st + m * MIN + 1, "buy_vol": z + 1,
            "sell_vol": z + 1, "n": z + 2, "vwap": (z + price).astype(float), "big_buy_vol": z, "big_sell_vol": z}


# ------------------------------------------------------------------------------------------------- Einzelpruefungen
def check_build_bars():
    p, v, s, t = synth_ticks(1)
    st = bars1m.session_start_ns(DAY)
    b = bars1m.build_bars(DAY, p, v, s, t, st)
    assert int(b["n"].sum()) == len(t) and int(b["buy_vol"].sum() + b["sell_vol"].sum()) == int(v.sum())
    for k in (0, 7, len(b["m"]) // 2, len(b["m"]) - 1):
        lo = st + int(b["m"][k]) * MIN; sel = (t >= lo) & (t < lo + MIN)
        assert (int(b["o"][k]), int(b["h"][k]), int(b["l"][k]), int(b["c"][k])) == (int(p[sel][0]), int(p[sel].max()),
                                                                                    int(p[sel].min()), int(p[sel][-1]))
        assert int(b["buy_vol"][k]) == int(v[sel][s[sel] > 0].sum())
        assert int(b["big_sell_vol"][k]) == int(v[sel][(s[sel] < 0) & (v[sel] >= bars1m.BIG_LOT)].sum())
    k930 = int(np.searchsorted(b["ts_utc"], bm.et_ns(DAY, 9, 30)))
    assert int(b["et_hm"][k930]) == 570 and not bool(b["night"][k930]) and bool(b["night"][0])


def check_exec_long_stop_gap_target():
    b = flat_bars(DAY); dv = bm.Day(DAY, b)
    T = bm.et_ns(DAY, 10, 0); k = dv.k(T)
    # Einstieg: Eroeffnung des Balkens k (+1 Slippage); Balken k-1 (vor dem Einstieg) beruehrt den Stop -> darf nicht zaehlen
    b["l"][k - 1] = 900; b["c"][k - 1] = 990
    r0 = bm.simulate_one(bm.Day(DAY, {c: v.copy() for c, v in b.items()}), T, 1, 16, T + 30 * MIN, 1, TV, FEE)
    assert r0["reason"] == "time" and r0["fill"] == 1001 and r0["px"] == 999, r0
    b["l"][k + 3] = 985                                   # Stop 1001-16 = 985 beruehrt in k+3
    r = bm.simulate_one(dv, T, 1, 16, T + 30 * MIN, 1, TV, FEE)
    assert r["fill"] == 1001 and r["reason"] == "stop" and r["px"] == 984, r
    assert abs(r["net"] - ((984 - 1001) * TV - 2 * FEE)) < 1e-9
    # Gap: Eroeffnung unter dem Stop -> Fill an der Eroeffnung - Slippage
    b2 = flat_bars(DAY); b2["o"][k + 2] = 970; b2["l"][k + 2] = 960; dv2 = bm.Day(DAY, b2)
    r2 = bm.simulate_one(dv2, T, 1, 16, T + 30 * MIN, 1, TV, FEE)
    assert r2["px"] == 969 and r2["reason"] == "stop", r2
    # Stop und Ziel im selben Balken -> Stop
    b3 = flat_bars(DAY); b3["h"][k + 1] = 1050; b3["l"][k + 1] = 980; dv3 = bm.Day(DAY, b3)
    r3 = bm.simulate_one(dv3, T, 1, 16, T + 30 * MIN, 1, TV, FEE, target=20)
    assert r3["reason"] == "stop", r3
    # Ziel ohne Stop: Durchhandeln noetig (Ziel+1)
    b4 = flat_bars(DAY); b4["h"][k + 1] = 1021; dv4 = bm.Day(DAY, b4)
    assert bm.simulate_one(dv4, T, 1, 16, T + 30 * MIN, 1, TV, FEE, target=20)["reason"] != "target"
    b4["h"][k + 1] = 1022
    r4 = bm.simulate_one(bm.Day(DAY, b4), T, 1, 16, T + 30 * MIN, 1, TV, FEE, target=20)
    assert r4["reason"] == "target" and r4["px"] == 1021


def check_exec_time_short_fees():
    b = flat_bars(DAY); dv = bm.Day(DAY, b)
    T = bm.et_ns(DAY, 10, 0); k = dv.k(T)
    b["o"][k + 30] = 990
    r = bm.simulate_one(dv, T, -1, 40, T + 30 * MIN, 2, TV, FEE)
    assert r["fill"] == 998 and r["reason"] == "time" and r["px"] == 992 and r["exit_ts"] == int(b["ts_utc"][k + 30]), r
    assert abs(r["net"] - (6 * TV - 2 * FEE)) < 1e-9
    # Flat-Zeit begrenzt den Ausstieg
    T2 = bm.et_ns(DAY, 15, 50)
    r2 = bm.simulate_one(dv, T2, 1, 40, T2 + 60 * MIN, 1, TV, FEE)
    assert r2["exit_ts"] == dv.flat, (r2["exit_ts"], dv.flat)
    # nach der Flat-Zeit kein Einstieg
    assert bm.simulate_one(dv, bm.et_ns(DAY, 15, 59), 1, 40, bm.et_ns(DAY, 16, 30), 1, TV, FEE) is None


def check_one_position():
    b = flat_bars(DAY); dv = bm.Day(DAY, b)
    T = bm.et_ns(DAY, 10, 0)
    sigs = [{"T": T, "side": 1, "dist": 20, "exit": T + 30 * MIN}, {"T": T + 10 * MIN, "side": -1, "dist": 20, "exit": T + 40 * MIN},
            {"T": T + 30 * MIN, "side": -1, "dist": 20, "exit": T + 60 * MIN}]
    tr = bm.simulate(dv, sigs, 1, TV, FEE)
    assert [x["T"] for x in tr] == [T, T + 30 * MIN]


def check_prefix_causal():
    """Jedes Merkmal mit Entscheidungszeit T ist identisch, wenn alle Balken ab T fehlen (und wenn sie veraendert werden)."""
    dv = synth_day(3)
    full = bm.features(dv)
    assert len(full) > 100
    Ts = sorted({T for _, T in full})
    rng = np.random.default_rng(0)
    for T in [Ts[i] for i in rng.choice(len(Ts), size=min(25, len(Ts)), replace=False)]:
        k = dv.k(T)
        cut = {c: np.asarray(v)[:k] for c, v in dv.b.items()}
        alt = {c: np.asarray(v).copy() for c, v in dv.b.items()}
        for c in ("o", "h", "l", "c"):
            alt[c][k:] = alt[c][k:] + 777
        for c in ("buy_vol", "n", "big_buy_vol"):
            alt[c][k:] = alt[c][k:] * 5 + 3
        fc = bm.features(bm.Day(DAY, cut)); fa = bm.features(bm.Day(DAY, alt))
        for key, x in full.items():
            if key[1] == T:
                assert fc.get(key) == x and fa.get(key) == x, (key, x, fc.get(key), fa.get(key))


def check_history_only_prior_days():
    """Schwellen nur aus Vortagen: Signale eines Tages haengen nicht davon ab, ob der Tag selbst schon in der Historie ist,
    und run_day liefert die Signale mit der Historie VOR dem Tag."""
    hist = bm.Hist()
    for sd in range(10, 10 + bm.HIST_MIN + 1):
        dv = synth_day(sd); hist.add(bm.day_update(dv, bm.features(dv)))
    dv = synth_day(99, scale=3)
    f = bm.features(dv)
    s0 = bm.signals(dv, f, hist)
    res, upd = bm.run_day(dv, hist, True, TV, FEE)
    assert res["sig"] == s0
    h2 = copy.deepcopy(hist)
    h2.add(bm.day_update(dv, f))
    s_leak = bm.signals(dv, f, h2)
    # ein Tag, dessen eigene Werte in die Schwellen eingehen, aendert die Signale (Leck waere erkennbar)
    assert any(len(s_leak[h]) != len(s0[h]) or [x["dist"] for x in s_leak[h]] != [x["dist"] for x in s0[h]] for h in bm.HYPS)
    total = sum(len(v) for v in s0.values())
    assert total > 0, s0


def check_controls():
    hist = bm.Hist()
    for sd in range(10, 10 + bm.HIST_MIN + 1):
        dv = synth_day(sd); hist.add(bm.day_update(dv, bm.features(dv)))
    dv = synth_day(7)
    res, _ = bm.run_day(dv, hist, True, TV, FEE)
    for h in bm.HYPS:
        c = res["hyp"][h]["CTRL"]
        assert set(c["dir"]) == set(bm.SEEDS) and set(c["time"]) == set(bm.SEEDS)
        if not res["hyp"][h]["S1"]:
            assert all(v == 0 for v in c["dir"].values())
    # Kostenreihenfolge S1 >= S2 >= S3 je Hypothese (gleiche Signale, hoehere Slippage)
    for h in bm.HYPS:
        n1, n2, n3 = (sum(t["net"] for t in res["hyp"][h][k]) for k in ("S1", "S2", "S3"))
        if res["hyp"][h]["S1"] and len(res["hyp"][h]["S1"]) == len(res["hyp"][h]["S3"]):
            assert n1 >= n2 - 1e-9 >= n3 - 2e-9, (h, n1, n2, n3)


CHECKS = (check_build_bars, check_exec_long_stop_gap_target, check_exec_time_short_fees, check_one_position, check_prefix_causal,
          check_history_only_prior_days, check_controls)


class Study6Tests(unittest.TestCase):
    def test_build_bars(self): check_build_bars()
    def test_exec_long_stop_gap_target(self): check_exec_long_stop_gap_target()
    def test_exec_time_short_fees(self): check_exec_time_short_fees()
    def test_one_position(self): check_one_position()
    def test_prefix_causal(self): check_prefix_causal()
    def test_history_only_prior_days(self): check_history_only_prior_days()
    def test_controls(self): check_controls()

    def test_deflated_sharpe(self):
        rng = np.random.default_rng(1)
        x = rng.normal(0.0, 1.0, 800)
        d_small = bm.deflated_sharpe(x, [0.0, 0.05, -0.05, 0.02], 2)
        d_big = bm.deflated_sharpe(x, [0.0, 0.05, -0.05, 0.02], 500)
        self.assertLessEqual(d_big, d_small)
        self.assertTrue(0.0 <= d_big <= 1.0)

    def test_mutants_detected(self):
        """Mutationsprobe: jede eingebaute Fehlerart muss von mindestens einer Pruefung erkannt werden."""
        orig_px, orig_one, orig_signals, orig_run_day = bm.Day.px, bm.simulate_one, bm.signals, bm.run_day

        def px_lookahead(self, T):                         # Lookahead: Balken ab T sichtbar
            k = self.k(T)
            return int(self.b["c"][min(k, self.n - 1)]) if self.n else None

        def one_factory(mode):
            def f(dv, T, side, dist, exit_ts, slip, tv, fee_side, target=None):
                b = dv.b; ts = dv.ts; n = dv.n; k = dv.k(T)
                if k >= n or ts[k] >= dv.flat or dist <= 0:
                    return None
                fee_side_ = 0.0 if mode == "fee0" else fee_side
                fill = (int(b["c"][k - 1]) if mode == "samebar" else int(b["o"][k])) + side * slip
                stop = fill - side * dist; tgt = fill + side * target if target else None
                ex = min(exit_ts, dv.flat); ke = max(int(np.searchsorted(ts, ex, "left")), k + 1); j_end = min(ke, n)
                k0 = max(0, k - 2) if mode == "stopbefore" else k
                sl_, sh_ = np.asarray(b["l"][k0:j_end]), np.asarray(b["h"][k0:j_end])
                hs = np.nonzero(sl_ <= stop)[0] if side > 0 else np.nonzero(sh_ >= stop)[0]
                ht = np.array([], dtype=int)
                if tgt is not None:
                    ht = np.nonzero(sh_ >= tgt + 1)[0] if side > 0 else np.nonzero(sl_ <= tgt - 1)[0]
                js = int(hs[0]) if len(hs) else None; jt = int(ht[0]) if len(ht) else None
                stop_first = (js is not None and (jt is None or js <= jt)) if mode != "targetfirst" else (js is not None and jt is None)
                if stop_first:
                    j = k0 + js; oj = int(b["o"][j])
                    px = stop - slip if mode == "nogap" else ((min(oj, stop) - slip) if side > 0 else (max(oj, stop) + slip))
                    why, et = "stop", int(ts[j]) + MIN
                elif jt is not None:
                    j = k0 + jt; px, why, et = tgt, "target", int(ts[j]) + MIN
                elif ke < n:
                    sg = side if mode == "slipsign" else -side
                    px, why, et = int(b["o"][ke]) + sg * slip, "time", int(ts[ke])
                else:
                    px, why, et = int(b["c"][n - 1]) - side * slip, "session_end", int(ts[n - 1]) + MIN
                g = (px - fill) * side
                return {"T": int(T), "side": side, "entry_ts": int(ts[k]), "exit_ts": et, "fill": fill, "px": int(px), "reason": why,
                        "gross": int(g), "net": round(g * tv - 2 * fee_side_, 4), "fees": 2 * fee_side_, "dist": int(dist)}
            return f

        def run_day_leak(dv, hist, trade, tv, fee_side):     # Historie enthaelt den laufenden Tag
            f = bm.features(dv); upd = bm.day_update(dv, f); hist.add(upd)
            res = {"day": dv.day, "warmup": not trade}
            if trade:
                sg = orig_signals(dv, f, hist); res["signals"] = {h: len(v) for h, v in sg.items()}; res["sig"] = sg; res["hyp"] = {}
                for h, sigs in sg.items():
                    ex = {s["T"]: s["exit"] for s in sigs}
                    r = {nm: bm.simulate(dv, sigs, sl, tv, fee_side) for nm, sl in bm.SLIPS.items()}
                    for tr in r["S1"]:
                        tr["exit_plan"] = ex[tr["T"]]
                    r["CTRL"] = bm.controls(dv, h, r["S1"], tv, fee_side); res["hyp"][h] = r
            return res, {"vals": {}, "roll": {}}

        mutants = {"lookahead": ("px", px_lookahead), "samebar": ("one", one_factory("samebar")),
                   "fee0": ("one", one_factory("fee0")), "stopbefore": ("one", one_factory("stopbefore")),
                   "targetfirst": ("one", one_factory("targetfirst")), "nogap": ("one", one_factory("nogap")),
                   "slipsign": ("one", one_factory("slipsign")), "histleak": ("run_day", run_day_leak)}
        # Kontrolle: die korrekte Referenz-Fabrik besteht alle Pruefungen
        bm.simulate_one = one_factory("ok")
        try:
            for c in CHECKS:
                c()
        finally:
            bm.simulate_one = orig_one
        detected = {}
        for name, (what, fn) in mutants.items():
            if what == "px":
                bm.Day.px = fn
            elif what == "one":
                bm.simulate_one = fn
            else:
                bm.run_day = fn
            caught = False
            try:
                for c in CHECKS:
                    try:
                        c()
                    except (AssertionError, IndexError, TypeError, KeyError):
                        caught = True; break
            finally:
                bm.Day.px, bm.simulate_one, bm.run_day = orig_px, orig_one, orig_run_day
            detected[name] = caught
        self.assertTrue(all(detected.values()), detected)


if __name__ == "__main__":
    unittest.main()
