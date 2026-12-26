"""Tests Studie 38 (synthetische Ticks und Raster, keine Marktdaten): Raster, Normierung, sieben Ereignisfamilien,
eine Position je Familie/Dauer, Kosten, Auswahl nur auf DEV-A, Bestaetigung, Test-Urteil, Sperren."""
import os
import sys
import tempfile
import unittest
from collections import deque

import numpy as np

os.environ.setdefault("FOB_STUDY38_OUT", tempfile.mkdtemp(prefix="s38test_"))
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study38 as s38  # noqa: E402

DAY = "2022-03-01"
NS = b6.NS
N = s38.GRID_S + 1
T0 = b6.et_ns(DAY, 9, 30)


def ticks(rows, filler=True):
    """rows = (Sekunde ab 09:30, Preis, Volumen, Seite); dazu 100 neutrale Fuelltrades ab 15:00 zum letzten Preis."""
    rows = list(rows)
    if filler:
        last = rows[-1][1]
        rows += [(19800 + i, last, 1, 1 if i % 2 == 0 else -1) for i in range(100)]
    rows.sort(key=lambda r: r[0])
    t = np.array([T0 + int(r[0] * NS) for r in rows], np.int64)
    return s12.Ticks(DAY, t, np.array([r[1] for r in rows]), np.array([r[2] for r in rows]), np.array([r[3] for r in rows]))


def marks_to_last(marks):
    m = np.zeros(N, bool); m[list(marks)] = True
    return np.maximum.accumulate(np.where(m, np.arange(N), -1)), m


class Grid(unittest.TestCase):
    def test_state_per_second(self):
        T = ticks([(-10, 100, 5, 1), (1, 101, 2, 1), (2.5, 99, 1, -1), (100, 105, 3, 1)])
        G = s38.grid(T, DAY)
        self.assertEqual(G["P"][0], 100)                       # letzter Trade vor 09:30
        self.assertEqual(G["P"][1], 101); self.assertEqual(G["P"][3], 99)
        self.assertEqual(G["RH"][3], 101); self.assertEqual(G["RL"][3], 99)
        self.assertEqual(G["CD"][3], 1)                        # +2 - 1, Vorboerse zaehlt nicht
        self.assertEqual(G["S30"][30], 1)
        self.assertAlmostEqual(G["VW"][3], (101 * 2 + 99) / 3)
        self.assertFalse(G["nh"][1])                           # erstes RTH-Extrem ist kein Ausbruch
        self.assertEqual(G["last_h"][1], 1)
        self.assertTrue(G["nh"][100]); self.assertEqual(G["last_h"][99], 1)
        self.assertEqual(G["ibh"], 105); self.assertEqual(G["ibl"], 99)

    def test_too_few_rth_trades(self):
        self.assertIsNone(s38.grid(ticks([(1, 100, 1, 1)], filler=False), DAY))


class Norm(unittest.TestCase):
    def test_thresholds_need_20_days_and_use_median(self):
        h = deque(maxlen=20)
        for i in range(19):
            h.append({"s30": float(i + 1), "v60_hi": 2.0, "v60_mid": 1.0, "d60": 3.0, "sd30": 4.0})
        self.assertIsNone(s38.thresholds(h))
        h.append({"s30": 20.0, "v60_hi": 2.0, "v60_mid": 1.0, "d60": 3.0, "sd30": 4.0})
        self.assertEqual(s38.thresholds(h)["s30"], 10.5)
        h.append({"s30": 21.0, "v60_hi": 2.0, "v60_mid": 1.0, "d60": 0.0, "sd30": 4.0})
        h2 = deque([dict(x, d60=0.0) for x in h], maxlen=20)
        self.assertIsNone(s38.thresholds(h2))                  # Schwelle 0 -> keine Ereignisse (fail closed)


class Events(unittest.TestCase):
    def test_burst_onsets_in_window(self):
        s = np.zeros(N); s[100] = 20; s[400:405] = 12; s[500] = -15
        self.assertEqual(s38.ev_burst({"S30": s}, {"s30": 10}, 300, 21600), [(400, 1), (500, -1)])

    def test_absorb_price_not_in_delta_direction(self):
        d = np.zeros(N); v = np.zeros(N); dp = np.zeros(N)
        d[400], v[400], dp[400] = 50, 100, -1                  # Kaufdruck, Preis faellt -> Ereignis, Richtung +1
        d[600], v[600], dp[600] = 50, 100, 3                   # Preis folgt dem Delta -> kein Ereignis
        d[800], v[800], dp[800] = -60, 100, 0                  # Verkaufsdruck, Preis steht -> Richtung -1
        ev = s38.ev_absorb({"D60": d, "V60": v, "dP60": dp}, {"v60_hi": 90, "d60": 40}, 300, 21600)
        self.assertEqual(ev, [(400, 1), (800, -1)])

    def _ext(self):
        lh, mh = marks_to_last([600, 1000, 1100]); ll, ml = marks_to_last([1500, 2000])
        nh = mh.copy(); nh[600] = False; nl = ml.copy(); nl[1500] = False
        return {"nh": nh, "nl": nl, "last_h": lh, "last_l": ll}

    def test_diverge_needs_fresh_extreme_and_delta_gap(self):
        G = self._ext(); cd = np.zeros(N); cd[600], cd[1000], cd[1100] = 50, 10, -100; cd[1500], cd[2000] = -50, -5
        G["CD"] = cd
        self.assertEqual(s38.ev_diverge(G, {"d60": 30}, 300, 21600), [(1000, 1), (2000, -1)])   # 1100 nicht frisch
        cd[1000] = 40
        self.assertEqual(s38.ev_diverge(G, {"d60": 30}, 300, 21600), [(2000, -1)])

    def test_smt_partner_must_not_confirm(self):
        GA = self._ext()
        lb, _ = marks_to_last([500])
        GB = {"P": np.full(N, 99.0), "RH": np.full(N, 100.0), "RL": np.full(N, 90.0), "last_h": lb, "last_l": lb}
        self.assertEqual(s38.ev_smt(GA, GB, 300, 21600), [(1000, 1), (2000, -1)])
        lb2, _ = marks_to_last([500, 900])
        GB2 = dict(GB, last_h=lb2)                              # Partnerhoch nur 100 s alt -> kein Hoch-Ereignis
        self.assertEqual(s38.ev_smt(GA, GB2, 300, 21600), [(2000, -1)])
        GB3 = dict(GB, P=np.full(N, 100.0))                     # Partner am Hoch -> bestaetigt
        self.assertEqual(s38.ev_smt(GA, GB3, 300, 21600), [(2000, -1)])

    def test_lag_partner_moves_self_not(self):
        a = np.zeros(N); b = np.zeros(N)
        b[400:403] = 12; a[400:403] = 2                         # Partner 2,4 sigma, selbst 0,2 sigma -> einmal +1
        b[900] = -11; a[900] = -6                               # selbst schon -0,6 sigma mitgelaufen -> kein Ereignis
        b[950] = -11; a[950] = -4
        ev = s38.ev_lag({"dP30": a}, {"dP30": b}, {"sd30": 10.0}, {"sd30": 5.0}, 300, 21600)
        self.assertEqual(ev, [(400, 1), (950, -1)])

    def test_ibx_first_break_with_volume_once_per_side(self):
        P = np.full(N, 95.0); V = np.zeros(N)
        P[1700] = 101; V[1700] = 99                             # vor 10:00 -> ignoriert
        P[1900] = 101                                          # Bruch ohne Volumen
        P[2000:2200] = 102; V[2000:2200] = 99
        P[5000] = 89; V[5000] = 99
        G = {"P": P, "V60": V, "ibh": 100.0, "ibl": 90.0}
        self.assertEqual(s38.ev_ibx(G, {"v60_mid": 50}, 300, 21600), [(2000, 1), (5000, -1)])
        self.assertEqual(s38.ev_ibx(dict(G, ibh=-np.inf), {"v60_mid": 50}, 300, 21600), [])

    def test_vwapx_cross_with_delta(self):
        P = np.full(N, 100.0); VW = np.full(N, 100.5); D = np.zeros(N)
        P[500:600] = 101; D[500] = 40                          # Kreuzung nach oben mit Delta
        P[600:700] = 100                                       # Kreuzung nach unten ohne Delta
        P[700:800] = 101                                       # nach oben ohne Delta
        P[800:] = 100; D[800] = -45                            # nach unten mit Delta
        self.assertEqual(s38.ev_vwapx({"P": P, "VW": VW, "D60": D}, {"d60": 30}, 300, 21600), [(500, 1), (800, -1)])


class Trades(unittest.TestCase):
    def test_one_position_latency_and_flat(self):
        rows = [(k, 1000 + (k % 50), 1, 1) for k in range(0, 23400)]
        T = ticks(rows, filler=False)
        G = {"g": T0 + np.arange(N, dtype=np.int64) * NS}
        flat = T0 + 23340 * NS
        r = s38.run_trades(T, G, [(400, 1), (450, -1), (600, -1), (23300, 1), (23350, 1)], 120, flat)
        self.assertEqual(r[:, 0].tolist(), [400, 600, 23300])  # 450 waehrend des offenen Trades, 23350 nach flat
        self.assertEqual(r[0, 2], T0 + 401 * NS)               # erster Trade ab Ereignis + 100 ms
        self.assertEqual(r[0, 3], T0 + 522 * NS)               # ab Einstieg + 120 s + 100 ms
        self.assertEqual(r[2, 3], T0 + 23341 * NS)             # Glattstellung zur Sessionende-Zeit + 100 ms
        self.assertEqual(r[0, 4], 1000 + 401 % 50)

    def test_net_cont_and_rev(self):
        rows = np.array([[0, 1, 0, 0, 100, 110]], np.int64)
        self.assertEqual(s38.net_usd(rows, "CONT", 0.5, 0.5).tolist(), [3.0])    # (10 - 2) * 0,5 - 1
        self.assertEqual(s38.net_usd(rows, "REV", 0.5, 0.5).tolist(), [-7.0])    # (-10 - 2) * 0,5 - 1


def fake_days(start, n, spec):
    """spec: {(fam, h): {"MNQ": f(i), "ES": f(i)}} -> Gewinn in Ticks je Tag fuer CONT (ein Trade je Instrument)."""
    import datetime as dt
    d0 = dt.date.fromisoformat(start); out = []
    for i in range(n):
        day = (d0 + dt.timedelta(days=i)).isoformat()
        r = {"day": day, "instr": {}}
        for k in s38.INSTR:
            trs = {}
            for (f, h), per in spec.items():
                if k in per:
                    trs[(f, h)] = np.array([[400, 1, 0, 0, 1000, 1000 + int(per[k](i))]], np.int64)
            r["instr"][k] = {"ok": True, "tv": 0.5, "fee": 0.5, "trades": trs}
        out.append(r)
    return out


class Selection(unittest.TestCase):
    def test_select_best_eligible_only_on_dev_a(self):
        good = {"MNQ": lambda i: 8 + (i % 5), "ES": lambda i: 7 + (i % 3)}
        one_sided = {"MNQ": lambda i: 40 + (i % 7), "ES": lambda i: -10 + (i % 2)}
        days = fake_days("2021-01-01", 200, {("BURST", 120): good, ("ABSORB", 300): one_sided})
        days += fake_days("2023-01-01", 50, {("SMT", 900): {"MNQ": lambda i: 90 + i % 3, "ES": lambda i: 90 + i % 2}})
        res = s38.select(days)
        self.assertEqual(res["selected"], "BURST|120|CONT")
        t = {c["key"]: c for c in res["table"]}
        self.assertFalse(t["ABSORB|300|CONT"]["eligible"])     # nur auf einem Instrument positiv
        self.assertFalse(t["SMT|900|CONT"]["eligible"])        # DEV-B zaehlt fuer die Auswahl nicht
        self.assertEqual(len(res["table"]), 56)

    def test_no_candidate_when_t_below_2(self):
        noise = {"MNQ": lambda i: (3 if i % 2 else -1), "ES": lambda i: (3 if i % 2 else -1)}
        res = s38.select(fake_days("2021-01-01", 200, {("BURST", 120): noise}))
        self.assertIsNone(res["selected"])

    def test_confirm_and_test_verdict(self):
        good = {"MNQ": lambda i: 8 + (i % 5), "ES": lambda i: 7 + (i % 3)}
        days = fake_days("2023-01-01", 120, {("BURST", 120): good})
        self.assertTrue(s38.confirm(days, "BURST|120|CONT")["passed"])
        self.assertFalse(s38.confirm(days, "BURST|120|REV")["passed"])
        td = fake_days("2019-06-01", 150, {("BURST", 120): good}) + fake_days("2020-01-01", 150, {("BURST", 120): good})
        self.assertTrue(s38.test_verdict(td, "BURST|120|CONT")["passed"])
        bad20 = fake_days("2019-06-01", 150, {("BURST", 120): good}) + fake_days(
            "2020-01-01", 150, {("BURST", 120): {"MNQ": lambda i: -1, "ES": lambda i: -1}})
        self.assertFalse(s38.test_verdict(bad20, "BURST|120|CONT")["criteria"]["y2020_pos"])


class Guards(unittest.TestCase):
    def test_chunk_warmup_20(self):
        days = [f"d{i:03d}" for i in range(100)]
        w, m = s38.chunk_days(1, 4, days)
        self.assertEqual(m[0], "d025"); self.assertEqual(len(w), 20); self.assertEqual(w[-1], "d024")
        self.assertEqual(s38.chunk_days(0, 4, days)[0], [])

    def test_test_period_fail_closed_without_gate(self):
        import research_register as rr
        with self.assertRaises(rr.RegisterViolation):
            s38._guard_period("TEST")

    def test_counts(self):
        self.assertEqual(len(s38.candidates()), 7 * 4 * 2)
        self.assertEqual(s38.parse_key(s38.key_of("LAG", 900, "REV")), ("LAG", 900, "REV"))


if __name__ == "__main__":
    unittest.main()
