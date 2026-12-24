"""Audit-Tests STUDY11/C02 (unabhaengig vom Autor von study11.py): gezielte Mutanten je Verdachtspunkt.
Verdachtspunkte: Band mit heutigem Tag, Gap mit heutigem Schluss, Einstieg vor dem naechsten Balken, Ausstieg mit offenem Balken,
Timing-Placebo vor dem Signal. Zusaetzlich: Audit-Werkzeuge (kausales Placebo, tickgenauer Abgleich) gegen Handrechnung.
Nur synthetische Daten."""
from __future__ import annotations

import os
import sys
import unittest

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import study11 as s11  # noqa: E402
import audit_c02 as au  # noqa: E402
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import test_batch1m as tb  # noqa: E402
from test_study11 import hist_with  # noqa: E402

TV, FEE = 0.5, 0.39
DAY = "2022-06-15"
MIN = b6.MIN_NS


def trend_day(seed=3, drift=2):
    """Synthetischer Tag mit Aufwaertsdrift in der RTH (damit das Band gebrochen wird)."""
    p, v, s, t = tb.synth_ticks(seed, DAY)
    o930 = b6.et_ns(DAY, 9, 30)
    p = p + np.where(t >= o930, ((t - o930) // MIN) * drift // 10, 0)
    return s11.Day11(DAY, bars1m.build_bars(DAY, p, v, s, t, bars1m.session_start_ns(DAY))), (p, v, s, t)


def check_checks_prefix():
    """na_checks: jeder Pruefpunkt T bleibt gleich, wenn Balken ab T fehlen oder veraendert sind (Band, Gap, VWAP, Schluss)."""
    dv, _ = trend_day(); h = hist_with(0.0004, 50010.0)
    full = s11.na_checks(dv, h)
    assert len(full) == 12
    for ch in full:
        k = dv.k(ch["T"])
        cut = s11.Day11(DAY, {c: v[:k].copy() for c, v in dv.b.items()})
        alt = {c: v.copy() for c, v in dv.b.items()}
        for c in ("o", "h", "l", "c"):
            alt[c][k:] += 500
        alt["buy_vol"][k:] *= 5
        for d2 in (cut, s11.Day11(DAY, alt)):
            assert [x for x in s11.na_checks(d2, h) if x["T"] == ch["T"]] == [ch], ch["T"]


def check_entry_exit_bars():
    """Einstieg an der Eroeffnung des ersten Balkens >= T; Zeitausstieg an der Eroeffnung des ersten Balkens >= Pruefzeit."""
    dv, _ = trend_day(); h = hist_with(0.0004, 50010.0)
    checks = s11.na_checks(dv, h); Ts = {c["T"] for c in checks}
    tr = s11.na_run(dv, checks, 400, 1, TV, FEE)
    assert tr, "Trendtag ohne Trade"
    for t in tr:
        assert t["T"] in Ts, t["T"]                                          # Einstieg genau zur Pruefzeit, nicht frueher
        k = dv.k(t["T"])
        assert t["entry_ts"] == int(dv.ts[k]) and t["entry_ts"] >= t["T"] and t["fill"] == int(dv.b["o"][k]) + t["side"]
        if t["reason"] == "time":
            ke = dv.k(min(t["exit_plan"], dv.flat))
            assert t["exit_ts"] == int(dv.ts[ke]) and t["px"] == int(dv.b["o"][ke]) - t["side"]


def check_history_sequence():
    """Ablauf wie cmd_run: Band/Gap eines Tages nur aus Vortagen (Update NACH dem Tag)."""
    days = [s11.Day11(DAY, tb.synth_day(sd, DAY).b) for sd in range(60, 76)]
    h = s11.Hist11()
    for _ in range(45):
        h.h6.add({"vals": {}, "roll": {"RANGE": 100.0}})
    seen = []
    for dv in days:
        sig_before = h.sigma(); pc_before = h.pc
        s11.run_day(dv, h, False, TV, FEE)                                  # darf h nicht veraendern
        assert (h.sigma() is None and sig_before is None) or np.array_equal(h.sigma(), sig_before, equal_nan=True)
        assert h.pc == pc_before
        u = s11.day_update(dv, {})
        if len(seen) >= s11.NA_DAYS:
            ref = np.mean(np.vstack(seen[-s11.NA_DAYS:]), axis=0)
            assert np.array_equal(h.sigma(), ref, equal_nan=True)
        h.add(u | {"h6": {"vals": {}, "roll": {}}}); seen.append(u["na"])
        assert h.pc == u["pc"]


def check_placebo_causal_tool():
    """(a) kausales Placebo: Einstieg nur in [T, Ausstiegsplan); (a') Original-Placebo zieht auch Minuten VOR dem Signal."""
    dv, _ = trend_day(); T = b6.et_ns(DAY, 13, 0)
    tr = [{"T": T, "side": 1, "dist": 400, "exit_plan": T + 120 * MIN}]
    seen = []
    orig = b6.simulate_one

    def spy(dv_, T2, *a, **k):
        seen.append(T2); return orig(dv_, T2, *a, **k)
    b6.simulate_one = spy
    try:
        au.placebo_causal(dv, tr, TV, FEE); causal = list(seen); seen.clear()
        po = au.placebo_original(dv, tr, TV, FEE)
    finally:
        b6.simulate_one = orig
    assert len(causal) == 20 and all(T <= x < T + 120 * MIN for x in causal)
    assert sum(v["nBefore"] for v in po.values()) > 0                          # Original: Einstiege vor dem Signal moeglich
    sh = au.shifted(dv, tr, TV, FEE)
    assert sh[60]["trades"] == 1 and sh[15]["trades"] == 1
    assert au.shifted(dv, [dict(tr[0], exit_plan=T + 20 * MIN)], TV, FEE)[30]["trades"] == 0


def check_tick_tool():
    """Tickgenauer Abgleich: ohne Luecken zwischen Balken (Eroeffnung = erster Tick) stimmt fastexec mit dem Balkenmodell ueberein."""
    dv, (p, v, s, t) = trend_day(5)
    h = hist_with(0.0004, 50010.0)
    tr = s11.na_run(dv, s11.na_checks(dv, h), 400, 1, TV, FEE)
    assert tr
    for x in tr:
        y = au.tick_trade(DAY, p, t, x, 1, TV, FEE, x["exit_plan"])
        assert y is not None and int(y.entry_px) == x["fill"] and abs(y.net_usd - x["net"]) < 1e-6, (x, y)


CHECKS = (check_checks_prefix, check_entry_exit_bars, check_history_sequence, check_placebo_causal_tool, check_tick_tool)


class AuditC02(unittest.TestCase):
    def test_checks_prefix(self): check_checks_prefix()
    def test_entry_exit_bars(self): check_entry_exit_bars()
    def test_history_sequence(self): check_history_sequence()
    def test_placebo_tools(self): check_placebo_causal_tool()
    def test_tick_tool(self): check_tick_tool()

    def test_mutants_detected(self):
        o = {"checks": s11.na_checks, "px": b6.Day.px, "sim": b6.simulate_one, "pc": au.placebo_causal, "upd": s11.day_update,
             "run_day": s11.run_day}

        def band_today(dv, hist):                                            # Band inkl. heutigem Bewegungsprofil
            import copy
            h2 = copy.deepcopy(hist); u = s11.day_update(dv, {})
            if u["na"] is not None:
                h2.na.append(u["na"])
            return o["checks"](dv, h2)

        def gap_today(dv, hist):                                             # Gap mit heutigem RTH-Schluss
            import copy
            h2 = copy.deepcopy(hist); h2.pc = s11.rth_close(dv) or hist.pc
            return o["checks"](dv, h2)

        def px_open_bar(self, T):                                            # Schluss des Balkens AB T (offener Balken)
            k = self.k(T)
            return int(self.b["c"][min(k, self.n - 1)]) if self.n else None

        def sim_early(dv, T, *a, **k):                                       # Einstieg am Signalbalken statt am naechsten
            return o["sim"](dv, T - MIN, *a, **k)


        def run_day_leak(dv, hist, trade, tv, fee, wk=None):                # Update vor dem Tag
            u = s11.day_update(dv, {}); hist.add(u | {"h6": {"vals": {}, "roll": {}}})
            return o["run_day"](dv, hist, trade, tv, fee, wk)

        def placebo_causal_early(dv, trades, tv, fee):
            out = {}
            for seed in au.SEEDS:
                rng = np.random.default_rng([seed, 1]); tot = 0.0
                for tr in trades:
                    T2 = tr["T"] - int(rng.integers(0, 60)) * MIN
                    r2 = b6.simulate_one(dv, T2, tr["side"], tr["dist"], tr["exit_plan"], 1, tv, fee); tot += r2["net"] if r2 else 0.0
                out[seed] = tot
            return out

        mutants = {"bandWithToday": ("checks", band_today), "gapWithTodayClose": ("checks", gap_today),
                   "decisionOnOpenBar": ("px", px_open_bar), "entryOnSignalBar": ("sim", sim_early),
                   "updateBeforeDay": ("run_day", run_day_leak), "placeboBeforeSignal": ("pc", placebo_causal_early)}
        detected = {}
        for name, (what, fn) in mutants.items():
            if what == "checks":
                s11.na_checks = fn
            elif what == "px":
                b6.Day.px = fn
            elif what == "sim":
                b6.simulate_one = fn
            elif what == "pc":
                au.placebo_causal = fn
            else:
                s11.run_day = fn
            caught = False
            try:
                for c in CHECKS:
                    try:
                        c()
                    except (AssertionError, IndexError, TypeError, KeyError, ValueError):
                        caught = True; break
            finally:
                s11.na_checks = o["checks"]; b6.Day.px = o["px"]; b6.simulate_one = o["sim"]; au.placebo_causal = o["pc"]
                s11.run_day = o["run_day"]
            detected[name] = caught
        self.assertTrue(all(detected.values()), detected)


if __name__ == "__main__":
    unittest.main()
