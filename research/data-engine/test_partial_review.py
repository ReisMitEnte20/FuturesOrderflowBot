"""Tests fuer partial_review (nur lesende Auswertung nicht vollstaendiger Tage)."""
import json
import os
import shutil
import tempfile
import unittest

import partial_review as pr


def _m(status="PARTIAL", rth=(), big=(), start_gap=0.0, first="2022-11-01T22:00:00.010Z", bars=None):
    return {"status": status, "session": {"startUtc": "2022-11-01T22:00:00Z", "endUtc": "2022-11-02T21:00:00Z"},
            "firstTradeUtc": first, "startGapSeconds": start_gap,
            "rthGaps": [{"fromUtc": a, "toUtc": b, "seconds": 0} for a, b in rth],
            "gapsOver120s": [{"fromUtc": a, "toUtc": b, "seconds": 0} for a, b in big],
            "minuteBars": bars or {"fields": [], "rows": []}}


def _write(root, instr, day, m=None, raw=None):
    d = os.path.join(root, instr, f"{instr}.CONT", day[:4])
    os.makedirs(d, exist_ok=True)
    open(os.path.join(d, f"{day}.parquet"), "wb").close()
    with open(os.path.join(d, f"{day}.manifest.json"), "w", encoding="utf-8") as fh:
        fh.write(raw if raw is not None else json.dumps(m))


class PartialReviewTests(unittest.TestCase):
    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="partial_review_")

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def test_gaps_merge_duplicate_listing_and_add_late_start(self):
        m = _m(rth=[("2022-11-02T18:49:15.1230000Z", "2022-11-02T18:50:40Z")],
               big=[("2022-11-02T18:49:15.123000000Z", "2022-11-02T18:50:40.000000000Z")],
               start_gap=1743.2, first="2022-11-01T22:29:03.2Z")
        g = pr.gaps(m)
        self.assertEqual(len(g), 2)
        self.assertEqual(g[0], (pr.ns("2022-11-01T22:00:00Z"), pr.ns("2022-11-01T22:29:03.2Z")))
        self.assertEqual(g[1][0], pr.ns("2022-11-02T18:49:15.123Z"))

    def test_same_second_and_classification(self):
        a = {"2022-11-02": _m(rth=[("2022-11-02T18:49:15.2Z", "2022-11-02T18:50:40Z")]),
             "2022-06-22": _m(rth=[("2022-06-22T14:28:19Z", "2022-06-22T14:29:21Z")]),
             "2022-12-05": _m(rth=[("2022-12-05T15:00:00Z", "2022-12-05T15:02:00Z")])}
        b = {"2022-11-02": _m(rth=[("2022-11-02T18:49:15.9Z", "2022-11-02T18:50:36Z")]),
             "2022-04-26": _m(rth=[("2022-04-26T14:38:55Z", "2022-04-26T14:39:58Z")]),
             "2022-12-05": _m(rth=[("2022-12-05T17:00:00Z", "2022-12-05T17:02:00Z")])}
        self.assertTrue(pr.same_second(a["2022-11-02"], b["2022-11-02"]))
        self.assertFalse(pr.same_second(a["2022-12-05"], b["2022-12-05"]))
        c = pr.classify(a, b, all_a={"2022-04-26", "2022-11-02", "2022-06-22", "2022-12-05"},
                        all_b={"2022-11-02", "2022-04-26", "2022-12-05"})
        self.assertEqual(c["beide_gleichzeitig"], ["2022-11-02"])
        self.assertEqual(c["beide_verschieden"], ["2022-12-05"])
        self.assertEqual(c["nur_b_a_lief"], ["2022-04-26"])
        self.assertEqual(c["nur_a_b_unbekannt"], ["2022-06-22"])           # B hat fuer den Tag keine Datei

    def test_et_minute_follows_us_daylight_saving(self):
        self.assertEqual(pr.et_minute(pr.ns("2022-11-02T18:49:15Z"))[1], 14 * 60 + 49)   # Sommerzeit: UTC-4
        self.assertEqual(pr.et_minute(pr.ns("2022-11-07T15:48:06Z"))[1], 10 * 60 + 48)   # Winterzeit: UTC-5

    def test_activity_percentiles_from_minute_bars(self):
        # 2022-11-02, Kernzeit ab 13:30Z; ruhige Minuten mit Volumen 10, die 10 Minuten vor der Luecke mit Volumen 100
        t0 = pr.ns("2022-11-02T13:30:00Z") // 60_000_000_000
        rows, price = [], 100.0
        for i in range(390):
            k = t0 + i
            if 200 <= i <= 202:                                              # Luecke: keine Minutenbalken
                continue
            vol = 100 if 190 <= i < 200 else 10
            nxt = price + (5.0 if i == 203 else 0.25)                        # grosser Sprung ueber die Luecke
            rows.append([k, nxt if i == 203 else price, max(price, nxt), min(price, nxt), nxt, vol, 0])
            price = nxt
        m = _m(bars={"fields": ["minuteUtcEpoch", "open", "high", "low", "close", "volume", "delta"], "rows": rows})
        gap = ((t0 + 200) * 60_000_000_000, (t0 + 202) * 60_000_000_000 + 59_000_000_000)
        act, jump = pr.activity(m, gap)
        self.assertGreater(act, 95.0)
        self.assertGreater(jump, 95.0)
        self.assertIsNone(pr.activity(m, (pr.ns("2022-11-02T03:00:00Z"), pr.ns("2022-11-02T03:05:00Z"))))  # nachts

    def test_reserved_manifests_not_opened_by_default(self):
        _write(self.root, "X", "2024-06-28", _m())
        _write(self.root, "X", "2024-07-02", raw="{kaputt")
        _write(self.root, "X", "2025-01-02", raw="{kaputt")
        self.assertEqual(list(pr.bad_days("X", self.root)), ["2024-06-28"])
        self.assertEqual(pr.data_days("X", self.root), {"2024-06-28"})
        with self.assertRaises(json.JSONDecodeError):
            pr.bad_days("X", self.root, end="9999-12-31")
        self.assertEqual(pr.main(["--a", "X", "--b", "Y", "--root", self.root]), 0)


if __name__ == "__main__":
    unittest.main()
