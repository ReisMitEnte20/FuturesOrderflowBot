"""Tests fuer session_export.py - nur synthetische Daten in Temp-Ordnern (keine Marktdaten, kein A:/FOB-Data).

Geprueft: Mikrobalken/Footprint gegen eine Brute-Force-Rechnung, 4RxV-Kerzen identisch mit rangexv.build_session,
laufende 4RxV-Kerze je Sekunde = letzte Kerze von build_session ueber genau die Trades bis zu dieser Sekunde (Praefix-
Eigenschaft = Kausalitaet), Delta-Kodierung, Registerregeln (Blind nur DEV), reproduzierbare Zufallsauswahl ohne
Rolltage/VAL, Ende-zu-Ende-Export ohne Datum im Paket.
"""
import gzip
import json
import os
import tempfile
import unittest
from datetime import date

import numpy as np

import session_export as se
import rangexv
import research_register as rr

NS = 1_000_000_000
MS = 1_000_000


def synth(seed: int, n: int, start_ns: int, len_s: int, p0: int = 60000):
    rng = np.random.default_rng(seed)
    t = np.sort(start_ns + rng.integers(0, len_s * NS, size=n)).astype(np.int64)
    # Ballungen: einige Trades in derselben Millisekunde / Sekunde
    t[1::7] = t[0:-1:7][: len(t[1::7])]
    t = np.sort(t)
    p = (p0 + np.cumsum(rng.choice([-3, -2, -1, 0, 0, 0, 1, 2, 3], size=n))).astype(np.int64)
    v = rng.integers(1, 6, size=n).astype(np.int64)
    s = rng.choice([-1, 1, 1, -1, 0], size=n, p=[0.45, 0.25, 0.2, 0.08, 0.02]).astype(np.int64)
    return t, p, v, s


class Encoding(unittest.TestCase):
    def test_delta_roundtrip_and_prefix_decodable(self):
        a = [5, 3, 3, -7, 100, 100, 0]
        d = se.enc(a)
        self.assertEqual(se.dec(d).tolist(), a)
        for k in range(len(a) + 1):                         # jedes Praefix der Kodierung ist das Praefix der Werte
            self.assertEqual(se.dec(d[:k]).tolist(), a[:k])
        self.assertEqual(se.enc([]), [])
        self.assertEqual(se.dec([]).tolist(), [])


class Bars(unittest.TestCase):
    START = 1_700_000_000 * NS
    LEN = 4 * 3600

    def setUp(self):
        self.t, self.p, self.v, self.s = synth(7, 6000, self.START, self.LEN)

    def test_micro_bars_and_cells_match_bruteforce(self):
        mb = se.micro_bars(self.t, self.p, self.v, self.s, self.START, self.LEN)
        q = ((self.t - self.START) // NS).tolist()
        ref = {}
        for i, sec in enumerate(q):
            r = ref.setdefault(sec, {"o": int(self.p[i]), "h": -10**9, "l": 10**9, "c": 0, "v": 0, "d": 0, "cells": {}})
            pi, vi, si = int(self.p[i]), int(self.v[i]), int(self.s[i])
            r["h"] = max(r["h"], pi); r["l"] = min(r["l"], pi); r["c"] = pi; r["v"] += vi
            r["d"] += vi if si > 0 else (-vi if si < 0 else 0)
            b, a = r["cells"].get(pi, (0, 0))
            r["cells"][pi] = (b + (vi if si < 0 else 0), a + (vi if si > 0 else 0))
        secs = sorted(ref)
        self.assertEqual(mb["sec"].tolist(), secs)
        pos = 0
        for j, sec in enumerate(secs):
            r = ref[sec]
            self.assertEqual((mb["o"][j], mb["h"][j], mb["l"][j], mb["c"][j], mb["v"][j], mb["d"][j]),
                             (r["o"], r["h"], r["l"], r["c"], r["v"], r["d"]))
            cells = sorted(r["cells"].items())
            self.assertEqual(mb["n"][j], len(cells))
            for k, (price, (b, a)) in enumerate(cells):
                self.assertEqual((mb["cp"][pos + k] + mb["l"][j], mb["cb"][pos + k], mb["ca"][pos + k]), (price, b, a))
            pos += len(cells)
        self.assertEqual(pos, len(mb["cp"]))
        self.assertEqual(mb["unknown"], int(self.v[self.s == 0].sum()))

    def _rx(self, scale):
        mb = se.micro_bars(self.t, self.p, self.v, self.s, self.START, self.LEN)
        return mb, se.rx_with_snapshots(self.t, self.p, self.v, self.s, mb["q"], mb["en"], scale, self.START, self.LEN * 1000)

    def test_closed_rangexv_bars_identical_to_engine(self):
        for scale in (1, 4):
            _, (rx, _) = self._rx(scale)
            ref = rangexv.build_session(self.p, self.v, self.s, self.t, scale)
            self.assertEqual(len(rx["t0"]), len(ref))
            for k, b in enumerate(ref):
                self.assertEqual((rx["t0"][k], rx["o"][k], rx["h"][k], rx["l"][k], rx["c"][k], rx["v"][k], rx["d"][k]),
                                 ((b.t - self.START) // MS, b.o, b.h, b.l, b.c, b.v, b.delta), f"S{scale} Kerze {k}")
            self.assertTrue(np.array_equal(rx["t1"][:-1], rx["t0"][1:]))       # Bruchtrade eroeffnet die Folgekerze
            self.assertEqual(rx["t1"][-1], self.LEN * 1000)                    # letzte Kerze: Sitzungsende

    def test_live_bar_per_second_equals_engine_on_prefix(self):
        """Kausalitaet: Zeile s == letzte Kerze von build_session ueber genau die Trades mit Sekunde <= s;
        die bis dahin abgeschlossenen Kerzen sind identisch mit den ersten k Kerzen des ganzen Tages."""
        q = (self.t - self.START) // NS
        for scale in (1, 4):
            mb, (rx, rxl) = self._rx(scale)
            self.assertEqual(rxl["s"].tolist(), mb["sec"].tolist())
            rows = range(0, len(rxl["s"]), max(1, len(rxl["s"]) // 150))
            for j in list(rows) + [len(rxl["s"]) - 1]:
                sec = rxl["s"][j]
                m = q <= sec
                pre = rangexv.build_session(self.p[m], self.v[m], self.s[m], self.t[m], scale)
                last = pre[-1]
                k = int(rxl["k"][j])
                self.assertEqual(k, len(pre) - 1)
                self.assertEqual((rxl["t0"][j], rxl["o"][j], rxl["h"][j], rxl["l"][j], rxl["c"][j], rxl["v"][j], rxl["d"][j]),
                                 ((last.t - self.START) // MS, last.o, last.h, last.l, last.c, last.v, last.delta))
                idx = np.flatnonzero(m)[last.i0:]
                sv = np.where(self.s[idx] > 0, self.v[idx], np.where(self.s[idx] < 0, -self.v[idx], 0))
                run = np.cumsum(sv)
                self.assertEqual((rxl["dn"][j], rxl["dx"][j]), (run.min(), run.max()))
                for kk in range(k):                                            # abgeschlossene Kerzen = Ganztag
                    self.assertEqual((pre[kk].o, pre[kk].h, pre[kk].l, pre[kk].c, pre[kk].v),
                                     (rx["o"][kk], rx["h"][kk], rx["l"][kk], rx["c"][kk], rx["v"][kk]))
                    self.assertLess(rx["t1"][kk] // 1000, sec + 1)                 # Bruchtrade vor dem Cursor s+1

    def test_closed_bar_min_max_delta_bruteforce(self):
        _, (rx, _) = self._rx(4)
        ref = rangexv.build_session(self.p, self.v, self.s, self.t, 4)
        bounds = [b.i0 for b in ref] + [len(self.t)]
        for k in range(len(ref)):
            sl = slice(bounds[k], bounds[k + 1])
            sv = np.where(self.s[sl] > 0, self.v[sl], np.where(self.s[sl] < 0, -self.v[sl], 0))
            run = np.cumsum(sv)
            self.assertEqual((rx["dn"][k], rx["dx"][k]), (run.min(), run.max()))


class Register(unittest.TestCase):
    def test_blind_only_dev(self):
        self.assertEqual(se.check_day("2022-03-16", "blind"), ["DEV"])
        for bad in ("2024-08-01", "2025-03-03", "2026-03-02", "2026-12-15", "2019-06-03", "2020-03-02"):
            with self.assertRaises(rr.RegisterViolation, msg=bad):
                se.check_day(bad, "blind")

    def test_lab_descriptive_only(self):
        self.assertEqual(se.check_day("2022-03-16", "lab"), ["DEV"])
        self.assertEqual(se.check_day("2024-08-01", "lab"), ["VAL"])        # beschreibend im VAL-Block erlaubt
        for bad in ("2025-03-03", "2026-12-15"):                             # FINAL / FWD: nie
            with self.assertRaises(rr.RegisterViolation, msg=bad):
                se.check_day(bad, "lab")

    def test_dev_block_from_register(self):
        self.assertEqual(se.dev_block(), ("2021-01-01", "2024-06-30"))


def _load(path: str):
    with open(path, encoding="utf-8") as fh:
        return json.load(fh)


def _manifest(path: str, status="COMPLETE_SINGLE_SOURCE", kind="REGULAR", o=15000.0, c=15010.0, roll=False, vol=1000, delta=5):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as fh:
        json.dump({"schema": "fob-tickdb-2", "status": status, "session": {"kind": kind},
                   "ohlc": {"open": o, "high": max(o, c) + 20, "low": min(o, c) - 20, "close": c}, "volume": vol, "delta": delta,
                   "evidence": {"rollDay": roll}}, fh)


def _weekdays(a: str, b: str):
    d = date.fromisoformat(a)
    out = []
    while d <= date.fromisoformat(b):
        if d.weekday() < 5:
            out.append(d.isoformat())
        d = date.fromordinal(d.toordinal() + 1)
    return out


class Picker(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.root = os.path.join(self.tmp.name, "tick")
        self.nexus = os.path.join(self.tmp.name, "nexus")
        days = _weekdays("2022-03-01", "2022-03-31") + _weekdays("2024-07-01", "2024-07-05")
        for instr in se.INSTRUMENTS:
            px = 15000.0
            for d in days:
                kw = {}
                if d == "2022-03-10" and instr == "ES":
                    kw["status"] = "PARTIAL"
                if d == "2022-03-11":
                    kw["kind"] = "EARLY"
                if d == "2022-03-14":
                    kw.update(roll=True, o=px * 1.01)                            # Rolltag mit Sprung
                _manifest(os.path.join(self.root, instr, f"{instr}.CONT", d[:4], f"{d}.manifest.json"),
                          **{"o": px, "c": px + 2, **kw})
                px = kw.get("o", px) + 2

    def tearDown(self):
        self.tmp.cleanup()

    def test_candidates_exclude_non_dev_partial_early_roll_and_first(self):
        c = se.candidates(self.root)
        self.assertTrue(c)
        self.assertTrue(all("2021-01-01" <= d <= "2024-06-30" for d in c))
        for bad in ("2022-03-01", "2022-03-10", "2022-03-11", "2022-03-14", "2022-03-15", "2024-07-02"):
            self.assertNotIn(bad, c)
        self.assertIn("2022-03-16", c)

    def test_pick_is_reproducible_and_skips_used(self):
        a, n = se.pick_days(5, 42, "blind", root=self.root, nexus=self.nexus)
        b, _ = se.pick_days(5, 42, "blind", root=self.root, nexus=self.nexus)
        self.assertEqual(a, b)
        self.assertEqual(len(set(a)), 5)
        self.assertEqual(n, len(se.candidates(self.root)))
        m = se.load_mapping(self.nexus)                                        # erster Tag gilt als exportiert
        m["sessions"].append({"id": se.session_id(m["salt"], a[0]), "day": a[0]})
        se._write_json(se.mapping_path(self.nexus), m)
        c, _ = se.pick_days(5, 42, "blind", root=self.root, nexus=self.nexus)
        self.assertNotIn(a[0], c)
        self.assertEqual(c[:4], a[1:])                                         # dieselbe Permutation wird fortgesetzt
        with self.assertRaises(se.NexusError):
            se.pick_days(se.MAX_PER_RUN + 1, 1, "blind", root=self.root, nexus=self.nexus)

    def test_session_id_is_opaque_and_salted(self):
        m = se.load_mapping(self.nexus)
        i1 = se.session_id(m["salt"], "2022-03-16")
        self.assertRegex(i1, r"^[0-9a-f]{16}$")
        self.assertNotEqual(i1, se.session_id(m["salt"], "2022-03-17"))
        self.assertNotEqual(i1, se.session_id("00" * 32, "2022-03-16"))
        self.assertNotIn("2022", i1)


class EndToEnd(unittest.TestCase):
    DAY, PREV = "2022-03-16", "2022-03-15"

    def setUp(self):
        import pyarrow as pa
        import pyarrow.parquet as pq
        self.tmp = tempfile.TemporaryDirectory()
        self.root = os.path.join(self.tmp.name, "tick")
        self.nexus = os.path.join(self.tmp.name, "nexus")
        self.state = os.path.join(self.tmp.name, "state")
        for k, day in enumerate((self.PREV, self.DAY)):
            sb = se.session_bounds(day)
            for j, instr in enumerate(se.INSTRUMENTS):
                t, p, v, s = synth(100 + 10 * k + j, 30000, sb["startNs"], sb["lenS"], p0=60000 if instr == "MNQ" else 17000)
                base = os.path.join(self.root, instr, f"{instr}.CONT", day[:4])
                os.makedirs(base, exist_ok=True)
                tb = pa.Table.from_pydict({"timestamp_utc": pa.array(t, type=pa.timestamp("ns", tz="UTC")),
                                           "price_ticks": pa.array(p, pa.int32()), "volume": pa.array(v, pa.int32()),
                                           "side": pa.array(s, pa.int8())})
                pq.write_table(tb, os.path.join(base, f"{day}.parquet"))
                _manifest(os.path.join(base, f"{day}.manifest.json"), o=p[0] * 0.25, c=p[-1] * 0.25, vol=int(v.sum()))

    def tearDown(self):
        self.tmp.cleanup()

    def _guard(self):
        return se._guard("nexus_test", "synthetisch", self.state, mem_fn=lambda: (64 * 10**9, 0))

    def test_export_blind_package_is_valid_and_date_free(self):
        with self._guard() as g:
            e = se.export_day(self.DAY, "blind", g, root=self.root, nexus=self.nexus, log=lambda *_: None)
        sid = e["id"]
        self.assertRegex(sid, r"^[0-9a-f]{16}$")
        r = se.verify_package(self.nexus, sid)
        self.assertTrue(r["ok"], r["errors"])
        base = os.path.join(self.nexus, "sessions", sid)
        texts = []
        for fn in os.listdir(base):
            with (gzip.open(os.path.join(base, fn), "rt", encoding="utf-8") if fn.endswith(".gz")
                  else open(os.path.join(base, fn), encoding="utf-8")) as fh:
                texts.append(fh.read())
        sb = se.session_bounds(self.DAY)
        for txt in texts:                                                       # kein Datum, keine absolute Zeit
            for bad in ("2022-03", "2022-03-16", "2022-03-15", str(sb["startNs"]), str(sb["startNs"] // MS), "Wednesday"):
                self.assertNotIn(bad, txt)
        meta = _load(os.path.join(base, "meta.json"))
        self.assertEqual((meta["pool"], meta["sessionLenS"], meta["rthOpenS"]), ("blind", 23 * 3600, 15 * 3600 + 1800))
        ctx = _load(os.path.join(base, "context.json"))
        self.assertTrue(ctx["MNQ"]["prior"]["available"])
        self.assertEqual(ctx["MNQ"]["daily"]["n"], 1)
        mp = se.load_mapping(self.nexus)                                        # Datum nur serverseitig in mapping.json
        self.assertEqual([(x["id"], x["day"]) for x in mp["sessions"]], [(sid, self.DAY)])
        # Lab darf denselben Tag nicht zeigen (Pools getrennt), Blind verweigert VAL ohne Daten zu lesen
        with self._guard() as g:
            with self.assertRaises(se.NexusError):
                se.export_day(self.DAY, "lab", g, root=self.root, nexus=self.nexus, log=lambda *_: None)
            with self.assertRaises(rr.RegisterViolation):
                se.export_day("2024-08-01", "blind", g, root=self.root, nexus=self.nexus, log=lambda *_: None)

    def test_prior_context_matches_rth_profile(self):
        sbp = se.session_bounds(self.PREV)
        t, p, v, s = synth(100, 30000, sbp["startNs"], sbp["lenS"], p0=60000)   # wie MNQ-Vortag im setUp
        pc = se.prior_context(self.PREV, t, p, v)
        a, b = se.profile1d.windows(self.PREV)["RTH"]
        m = (t >= a) & (t < b)
        self.assertEqual((pc["rthHigh"], pc["rthLow"], pc["rthClose"]), (p[m].max(), p[m].min(), p[m][-1]))
        self.assertTrue(pc["val"] <= pc["poc"] <= pc["vah"])


if __name__ == "__main__":
    unittest.main()
