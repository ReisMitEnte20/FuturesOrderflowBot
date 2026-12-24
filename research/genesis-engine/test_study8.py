"""Tests Studie 8: Ortszeiten ueber Sommerzeitwechsel, Praefix-Kausalitaet, Schwellen nur aus Historie, Signalrichtung,
Beta-Bereinigung, exklusive Log-Sperre, Tageslauf mit Kontrollen. Nur synthetische Daten."""
from __future__ import annotations

import os
import sys
import tempfile
import unittest
from datetime import datetime, timezone

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import study8 as s8  # noqa: E402  (zuerst: Mutationsprobe laedt study8 aus dem Testordner)
import batch1m as b6  # noqa: E402
import test_batch1m as tb  # noqa: E402

TV, FEE = 0.5, 0.39


def utc(ns: int) -> str:
    return datetime.fromtimestamp(ns / 1e9, tz=timezone.utc).strftime("%Y-%m-%d %H:%M")


def day8(seed: int, day: str) -> s8.Day8:
    return s8.Day8(day, tb.synth_day(seed, day).b)


def full_hist(qv: float = 0.0, qr: float = 0.0) -> b6.Hist:
    h = b6.Hist()
    for _ in range(45):
        h.add({"vals": {f"{f}_OI": [qv] for f in ("S01", "S02", "S03")} | {f"{f}_R": [qr] for f in ("S01", "S02", "S03")},
               "roll": {"RANGE": 100.0, "SD60": 20.0, "SD30": 15.0}})
    return h


def truncate(b: dict, T: int) -> dict:
    k = int(np.searchsorted(b["ts_utc"], T, "left"))
    return {c: v[:k].copy() for c, v in b.items()}


class T8(unittest.TestCase):
    def test_local_times_dst(self):
        # Winter: Tokio 09:00 = 00:00 UTC (19:00 EST Vortag); London 08:00 = 08:00 UTC; 08:30 EST = 13:30 UTC
        a = s8.anchors("2022-01-12")
        self.assertEqual(utc(a["S01"]["A"]), "2022-01-12 00:00"); self.assertEqual(utc(a["S01"]["T"]), "2022-01-12 01:00")
        self.assertEqual(utc(a["S01"]["exit"]), "2022-01-12 08:00"); self.assertEqual(utc(a["S02"]["exit"]), "2022-01-12 13:30")
        # USA schon Sommerzeit, UK noch nicht (Maerz-Luecke)
        a = s8.anchors("2022-03-21")
        self.assertEqual(utc(a["S02"]["A"]), "2022-03-21 08:00"); self.assertEqual(utc(a["S02"]["exit"]), "2022-03-21 12:30")
        self.assertEqual(utc(a["S01"]["A"]), "2022-03-21 00:00")
        # beide Sommerzeit
        a = s8.anchors("2022-07-13")
        self.assertEqual(utc(a["S02"]["A"]), "2022-07-13 07:00"); self.assertEqual(utc(a["S03"]["T"]), "2022-07-13 20:00")
        self.assertEqual(utc(a["S03"]["exit"]), "2022-07-13 20:59")
        # UK schon Winterzeit, USA noch Sommerzeit (Oktober-Luecke)
        a = s8.anchors("2022-10-31")
        self.assertEqual(utc(a["S02"]["A"]), "2022-10-31 08:00"); self.assertEqual(utc(a["S02"]["exit"]), "2022-10-31 12:30")
        # Montag: Tokio-Eroeffnung liegt nach dem Sonntagsbeginn der Sitzung
        a = s8.anchors("2022-06-13")
        self.assertGreater(a["S01"]["A"], s8.session_start_ns("2022-06-13"))
        for fam in ("S01", "S02", "S03"):
            self.assertLess(a[fam]["T"], a[fam]["exit"])

    def test_early_close_no_s03(self):
        dv = day8(3, "2023-07-03")
        f = s8.features(dv)
        self.assertNotIn("S03", f); self.assertIn("S01", f)
        self.assertEqual(dv.flat, b6.session_end_ns("2023-07-03") - b6.MIN_NS)

    def test_prefix_causality(self):
        for seed, day in ((1, "2022-06-15"), (2, "2022-01-12"), (5, "2023-11-02")):
            dv = day8(seed, day); f = s8.features(dv)
            self.assertEqual(set(f), {"S01", "S02", "S03"})
            for fam, x in f.items():
                ft = s8.features(s8.Day8(day, truncate(dv.b, x["T"])))
                self.assertEqual(ft[fam], x, (day, fam))

    def test_window_values(self):
        b = tb.flat_bars("2022-06-15"); a = s8.anchors("2022-06-15")["S02"]
        k0 = int(np.searchsorted(b["ts_utc"], a["A"])); kT = int(np.searchsorted(b["ts_utc"], a["T"]))
        b["buy_vol"][k0:kT] = 3                                 # 60 Balken: buy 3, sell 1 -> OI 0.5, Vol 240
        b["c"][kT - 1] = 1010; b["c"][kT] = 5000                # Balken ab T darf nicht zaehlen
        x = s8.features(s8.Day8("2022-06-15", b))["S02"]
        self.assertAlmostEqual(x["oi"], 0.5); self.assertEqual(x["vol"], 240); self.assertEqual(x["r"], 10)
        b["buy_vol"][k0:kT] = 1; b["sell_vol"][k0:kT] = 3; b["c"][kT - 1] = 990   # Verkaufsdruck: Historie speichert Betraege
        dv = s8.Day8("2022-06-15", b); f = s8.features(dv)
        self.assertAlmostEqual(f["S02"]["oi"], -0.5)
        upd = s8.day_update(dv, f)
        self.assertAlmostEqual(upd["vals"]["S02_OI"][0], 0.5); self.assertEqual(upd["vals"]["S02_R"][0], 10)

    def test_thresholds_history_only_and_sides(self):
        dv = day8(1, "2022-06-15"); f = s8.features(dv)
        self.assertEqual(s8.signals(dv, f, b6.Hist()), {h: [] for h in s8.HYPS})       # leere Historie -> nichts
        h = full_hist(0.0, 0.0)
        S = s8.signals(dv, f, h)
        for hyp in s8.HYPS:
            fam = s8.FAM[hyp]; v = f[fam]["r"] if hyp.endswith("R") else f[fam]["oi"]
            if v == 0:
                continue
            exp = -b6._sign(v) if fam == "S03" else b6._sign(v)
            self.assertEqual(S[hyp][0]["side"], exp, hyp)
            self.assertEqual(S[hyp][0]["dist"], 40 if fam == "S03" else 200)
        hi = full_hist(2.0, 1e9)                                 # Schwelle unerreichbar
        self.assertEqual(s8.signals(dv, f, hi), {x: [] for x in s8.HYPS})
        # Historie wird vom Tageslauf nicht veraendert; Beitrag = Betraege
        days0 = h.days; n0 = len(h.vals["S01_OI"])
        res, upd = s8.run_day(dv, h, True, TV, FEE)
        self.assertEqual((h.days, len(h.vals["S01_OI"])), (days0, n0))
        self.assertAlmostEqual(upd["vals"]["S03_OI"][0], abs(f["S03"]["oi"])); self.assertEqual(upd["vals"]["S01_R"][0], abs(f["S01"]["r"]))
        self.assertIn("RANGE", upd["roll"])

    def test_beta_adjusted(self):
        trs = [{"gross": 10, "side": 1, "fees": 0.78}, {"gross": -4, "side": -1, "fees": 0.78}]
        adj = s8.beta_adjusted(trs, 3.0, 0.5)
        self.assertAlmostEqual(adj[0], (10 - 3) * 0.5 - 0.78); self.assertAlmostEqual(adj[1], (-4 + 3) * 0.5 - 0.78)

    def test_run_day_controls_beta(self):
        dv = day8(7, "2022-06-15"); h = full_hist()
        res, _ = s8.run_day(dv, h, True, TV, FEE)
        self.assertEqual(set(res["beta"]), {"S01", "S02", "S03"})
        for fam, r in res["beta"].items():
            self.assertEqual(r["side"], 1); self.assertEqual(r["T"], res["feat"][fam]["T"])
        for hyp in s8.HYPS:
            r = res["hyp"][hyp]
            self.assertEqual(len(r["CTRL"]["dir"]), 20); self.assertEqual(len(r["CTRL"]["time"]), 20)
            for tr in r["S1"]:
                self.assertEqual(tr["exit_plan"], res["feat"][s8.FAM[hyp]]["exit"])
                self.assertLessEqual(tr["exit_ts"], dv.flat + b6.MIN_NS)
        # Zeit-Placebo: gleiche Seite -> bei Seite +1 identisch zu manueller Simulation des ersten Seeds
        tr = res["hyp"]["S01"]["S1"][0]
        A, B = s8.anchors(dv.day)["S01"]["pl"]
        rng = np.random.default_rng([1, 20220615, 100 + s8.HYPS.index("S01")])
        rng.choice((-1, 1)); T2 = A + int(rng.integers(0, max(1, (B - A) // b6.MIN_NS))) * b6.MIN_NS
        r2 = b6.simulate_one(dv, T2, tr["side"], tr["dist"], T2 + (tr["exit_plan"] - tr["T"]), 1, TV, FEE)
        self.assertAlmostEqual(res["hyp"]["S01"]["CTRL"]["time"][1], round(r2["net"] if r2 else 0.0, 2))

    def test_locked_log(self):
        import research_register as rr
        with tempfile.TemporaryDirectory() as d:
            log = os.path.join(d, "LOG.jsonl"); open(log, "w").close()
            old = rr.LOG; rr.LOG = log
            calls = []
            orig = rr.log_experiment
            def fake(*e):
                calls.append(e)
                with open(log, "a", encoding="utf-8") as fh:
                    fh.write("{}\n")
            rr.log_experiment = fake
            try:
                lock = log + ".lock"
                open(lock, "w").close()                       # fremde Sperre -> Abbruch nach Timeout, nichts geschrieben
                with self.assertRaises(TimeoutError):
                    s8.locked_log([("X",)], lock_path=lock, timeout_s=1.0)
                self.assertEqual(calls, []); self.assertTrue(os.path.exists(lock))
                os.remove(lock)
                before = s8.locked_log([("A",), ("B",)], lock_path=lock, timeout_s=1.0)
                self.assertEqual(before, 0); self.assertEqual(len(calls), 2); self.assertFalse(os.path.exists(lock))
                self.assertEqual(s8.locked_log([("C",)], lock_path=lock), 2)
            finally:
                rr.LOG = old; rr.log_experiment = orig


if __name__ == "__main__":
    unittest.main()
