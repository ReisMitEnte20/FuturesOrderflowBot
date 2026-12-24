"""Tests Studie 11: FOMC-Wochen, Kalender-Placebo, Rauschband (Gap-Band, VWAP, Dreh-Logik, Praefix-Kausalitaet),
Trendfilter, Historie nur aus Vortagen, Sitzungsraster/Beta. Nur synthetische Daten."""
from __future__ import annotations

import os
import sys
import unittest
from datetime import date, timedelta

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import study11 as s11  # noqa: E402  (zuerst: Mutationsprobe laedt study11 aus dem Testordner)
import batch1m as b6  # noqa: E402
import test_batch1m as tb  # noqa: E402

TV, FEE = 0.5, 0.39
DAY = "2022-06-15"
MIN = b6.MIN_NS


def weekdays(n: int, start: str = "2022-01-03") -> list[str]:
    out, d = [], date.fromisoformat(start)
    while len(out) < n:
        if d.weekday() < 5:
            out.append(d.isoformat())
        d += timedelta(days=1)
    return out


def hist_with(sigma: float, pc: float, closes=None) -> s11.Hist11:
    h = s11.Hist11()
    for _ in range(45):
        h.h6.add({"vals": {}, "roll": {"RANGE": 100.0, "SD60": 20.0, "SD30": 15.0}})
    for _ in range(s11.NA_DAYS):
        h.na.append(np.full(s11.RTH_MIN, sigma))
    h.pc = pc
    for c in (closes or []):
        h.closes.append(c)
    return h


class T11(unittest.TestCase):
    def test_fomc_weeks(self):
        td = weekdays(80); f = [td[10], td[50]]
        wk = lambda i: s11.fomc_week(td[i], td, f)
        self.assertEqual(wk(9), (0, td[10])); self.assertEqual(wk(10), (0, td[10])); self.assertEqual(wk(13), (0, td[10]))
        self.assertEqual(wk(14), (1, td[10])); self.assertEqual(wk(18), (1, td[10])); self.assertEqual(wk(19), (2, td[10]))
        self.assertEqual(wk(43), (6, td[10])); self.assertEqual(wk(44), None)
        self.assertEqual(wk(49), (0, td[50])); self.assertEqual(wk(5), None)        # vor dem ersten Termin
        self.assertIsNone(s11.fomc_week("2022-01-01", td, f))                        # kein Handelstag

    def test_calendar_placebo(self):
        for seed in (1, 7, 20):
            for key in ("2022-03-16", "2023-07-26"):
                sides = [s11.placebo_side(w, key, seed) for w in range(7)]
                self.assertEqual(sides.count(1), 4); self.assertEqual(sides.count(-1), 3)
                self.assertEqual(sides, [s11.placebo_side(w, key, seed) for w in range(7)])
        allp = {tuple(s11.placebo_side(w, "2022-03-16", sd) for w in range(7)) for sd in range(1, 21)}
        self.assertGreater(len(allp), 3)

    def test_na_band_gap_vwap(self):
        b = tb.flat_bars(DAY, price=1010); dv = s11.Day11(DAY, b)
        h = hist_with(0.001, 1000.0)
        ch = s11.na_checks(dv, h)
        self.assertEqual(len(ch), 12)
        self.assertEqual(ch[0]["T"], b6.et_ns(DAY, 10, 0)); self.assertEqual(ch[-1]["T"], b6.et_ns(DAY, 15, 30))
        self.assertAlmostEqual(ch[0]["ub"], 1010 * 1.001); self.assertAlmostEqual(ch[0]["lb"], 1000 * 0.999)
        self.assertAlmostEqual(ch[0]["vwap"], 1010.0)
        h2 = hist_with(0.001, 1020.0)                                      # Vortagesschluss ueber Eroeffnung
        ch2 = s11.na_checks(dv, h2)
        self.assertAlmostEqual(ch2[0]["ub"], 1020 * 1.001); self.assertAlmostEqual(ch2[0]["lb"], 1010 * 0.999)
        self.assertEqual(s11.na_checks(dv, s11.Hist11()), [])              # ohne Historie kein Signal

    def test_na_prefix_causality(self):
        dv = s11.Day11(DAY, tb.synth_day(3, DAY).b); h = hist_with(0.0004, 50010.0)
        full = s11.na_checks(dv, h)
        self.assertGreater(len(full), 5)
        for ch in full:
            k = int(np.searchsorted(dv.b["ts_utc"], ch["T"], "left"))
            dvt = s11.Day11(DAY, {c: v[:k].copy() for c, v in dv.b.items()})
            m = [x for x in s11.na_checks(dvt, h) if x["T"] == ch["T"]]
            self.assertEqual(m, [ch])

    def test_na_state_machine(self):
        dv = s11.Day11(DAY, tb.flat_bars(DAY, price=1000))
        T = [b6.et_ns(DAY, 10, 0) + i * 30 * MIN for i in range(5)]
        mk = lambda t, c, vw=1000.0: {"T": t, "c": c, "ub": 1005.0, "lb": 995.0, "vwap": vw}
        checks = [mk(T[0], 1006), mk(T[1], 1007), mk(T[2], 990), mk(T[3], 994), mk(T[4], 1000)]
        tr = s11.na_run(dv, checks, 40, 1, TV, FEE)
        # Long ab T0; T1 bleibt (1007 > max(1005, 1000)); T2 unter Gegenband -> Ausstieg + Short; T3 bleibt; T4 > min(995, vwap) -> raus
        self.assertEqual([(t["side"], t["T"], t["exit_plan"]) for t in tr], [(1, T[0], T[2]), (-1, T[2], T[4])])
        tr2 = s11.na_run(dv, [mk(T[0], 1006), mk(T[1], 1003)], 40, 1, TV, FEE)      # unter Band, nicht unter Gegenband
        self.assertEqual([(t["side"], t["exit_plan"]) for t in tr2], [(1, T[1])])
        tr3 = s11.na_run(dv, [mk(T[0], 1006, vw=1010.0), mk(T[1], 1008, vw=1010.0)], 40, 1, TV, FEE)  # unter VWAP -> raus
        self.assertEqual([t["exit_plan"] for t in tr3], [T[1]])
        tr4 = s11.na_run(dv, [mk(T[0], 1006)], 40, 1, TV, FEE)                       # offen bis Flat
        self.assertEqual(tr4[0]["exit_plan"], dv.flat)

    def test_c01_c03_signals_and_trend(self):
        dv = s11.Day11(DAY, tb.synth_day(5, DAY).b)
        f6 = b6.features(dv)
        up = hist_with(0.001, 1.0, closes=list(range(100, 121)))
        dn = hist_with(0.001, 1.0, closes=list(range(121, 100, -1)))
        self.assertEqual((up.trend(), dn.trend()), (1, -1))
        base = b6.signals(dv, f6, up.h6)["H06"]
        for h, tr in ((up, 1), (dn, -1)):
            S = s11.signals(dv, h, f6, (2, "2022-06-15"))
            self.assertEqual(sorted(x["T"] for x in S["C03"] + S["C03R"]), sorted(x["T"] for x in base))
            self.assertTrue(all(x["side"] == tr for x in S["C03"])); self.assertTrue(all(x["side"] == -tr for x in S["C03R"]))
            self.assertEqual(S["C01"], [{"T": dv.s0 + MIN, "side": 1, "dist": 200, "exit": dv.flat}])
        self.assertEqual(s11.signals(dv, up, f6, (3, "x"))["C01"][0]["side"], -1)
        self.assertEqual(s11.signals(dv, up, f6, None)["C01"], [])
        self.assertEqual(s11.signals(dv, hist_with(0.001, 1.0, closes=[1, 2]), f6, None)["C03"], [])  # zu kurze Historie

    def test_history_only_and_update(self):
        dv = s11.Day11(DAY, tb.synth_day(9, DAY).b); h = hist_with(0.0004, 50010.0, closes=list(range(21)))
        n0 = (len(h.na), h.pc, tuple(h.closes), h.h6.days)
        res, u = s11.run_day(dv, h, True, TV, FEE, (0, DAY))
        self.assertEqual((len(h.na), h.pc, tuple(h.closes), h.h6.days), n0)
        self.assertAlmostEqual(u["pc"], float(dv.px(b6.et_ns(DAY, 16, 0))))
        o = float(dv.b["o"][dv.k(b6.et_ns(DAY, 9, 30))])
        c = s11.rth_closes_by_minute(dv)
        self.assertTrue(np.allclose(u["na"], np.abs(c / o - 1), equal_nan=True))
        self.assertEqual(c[0], float(dv.b["c"][dv.k(b6.et_ns(DAY, 9, 30))]))
        b = {k: v.copy() for k, v in tb.flat_bars(DAY).items()}; keep = np.ones(len(b["m"]), bool)
        k930 = int(np.searchsorted(b["ts_utc"], b6.et_ns(DAY, 9, 30))); keep[k930 + 10:k930 + 40] = False
        u2 = s11.day_update(s11.Day11(DAY, {k: v[keep] for k, v in b.items()}), {})
        self.assertIsNone(u2["na"])                                             # < 371 gueltige RTH-Minuten
        for hyp in s11.HYPS:
            self.assertEqual(len(res["hyp"][hyp]["CTRL"]["dir"]), 20)

    def test_c01_placebo_control(self):
        dv = s11.Day11(DAY, tb.synth_day(11, DAY).b); h = hist_with(0.0004, 50010.0, closes=list(range(21)))
        wk = (4, "2022-05-04")
        res, _ = s11.run_day(dv, h, True, TV, FEE, wk)
        tr = res["hyp"]["C01"]["S1"][0]
        self.assertEqual((tr["side"], tr["exit_plan"]), (1, dv.flat))
        r2 = b6.simulate_one(dv, tr["T"], s11.placebo_side(4, "2022-05-04", 3), tr["dist"], tr["exit_plan"], 1, TV, FEE)
        self.assertAlmostEqual(res["hyp"]["C01"]["CTRL"]["time"][3], round(r2["net"], 2))

    def test_grid_and_baseline(self):
        dv = s11.Day11(DAY, tb.flat_bars(DAY, price=1000))
        g = s11.session_grid(dv)
        self.assertEqual(len(g), s11.SESSION_MIN); self.assertEqual(g[0], 1000.0)
        grids = np.vstack([np.arange(s11.SESSION_MIN, dtype=float), np.arange(s11.SESSION_MIN, dtype=float) * 2])
        self.assertAlmostEqual(s11.baseline(grids, 10, 30, 1, TV, FEE), np.mean([(20 - 2) * TV - 2 * FEE, (40 - 2) * TV - 2 * FEE]))
        self.assertTrue(np.isnan(s11.baseline(grids, 30, 10, 1, TV, FEE)))


if __name__ == "__main__":
    unittest.main()
