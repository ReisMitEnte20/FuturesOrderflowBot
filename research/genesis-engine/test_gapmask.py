"""Tests fuer gapmask: PARTIAL-Tage nutzen, Ausfallzeiten sperren, schlechtester Fall fuer offene Positionen."""
import json
import os
import shutil
import tempfile
import unittest

import numpy as np

import gapmask as gm

S = 1_000_000_000
RTH_WHY = "1 Luecke(n) > 60 s in der New-York-Kernzeit (groesste 191.3 s ab 2022-07-27T19:53:02.9650000Z)"


def _write(root, instr, day, status, why=(), rth=(), big=(), start_gap=0.0, end_gap=0.0, rth_count=None, big_count=None,
           first="2022-07-26T22:00:00.012000000Z", last="2022-07-27T20:59:59.748000000Z", parquet=True, raw=None):
    d = os.path.join(root, instr, f"{instr}.CONT", day[:4])
    os.makedirs(d, exist_ok=True)
    if parquet:
        open(os.path.join(d, f"{day}.parquet"), "wb").close()
    with open(os.path.join(d, f"{day}.manifest.json"), "w", encoding="utf-8") as fh:
        if raw is not None:
            fh.write(raw)
            return
        json.dump({"tradingDay": day, "status": status, "statusReasons": list(why),
                   "session": {"startUtc": "2022-07-26T22:00:00Z", "endUtc": "2022-07-27T21:00:00Z"},
                   "firstTradeUtc": first, "lastTradeUtc": last, "startGapSeconds": start_gap, "endGapSeconds": end_gap,
                   "rthGaps": list(rth), "rthGapCount": len(rth) if rth_count is None else rth_count,
                   "gapsOver120s": list(big), "gapsOver120sCount": len(big) if big_count is None else big_count}, fh)


def _g(a, b, s):
    return {"fromUtc": a, "toUtc": b, "seconds": s}


class GapMaskTests(unittest.TestCase):
    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="gapmask_")

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)

    def days(self, instr="X", start="2022-01-01", end="2024-06-30", until=None):
        return gm.usable_days(instr, start, end, self.root, until)

    def test_complete_day_has_empty_mask(self):
        _write(self.root, "X", "2022-07-26", "COMPLETE_SINGLE_SOURCE")
        self.assertEqual(self.days(), {"2022-07-26": []})

    def test_partial_gap_is_masked_and_same_gap_in_both_lists_merges(self):
        # gleiche Luecke in rthGaps (7 Nachkommastellen) und gapsOver120s (9 Stellen) -> eine Luecke
        _write(self.root, "X", "2022-07-27", "PARTIAL", [RTH_WHY],
               rth=[_g("2022-07-27T19:53:02.9650000Z", "2022-07-27T19:56:14.2420000Z", 191.3)],
               big=[_g("2022-07-27T19:53:02.965000000Z", "2022-07-27T19:56:14.242000000Z", 191.3)])
        h = self.days()["2022-07-27"]
        self.assertEqual(len(h), 1)
        self.assertAlmostEqual(h[0].seconds, 191.277, places=3)
        self.assertEqual(h[0].kind, "gap+rth")
        self.assertEqual(h[0].start_ns, gm._ns("2022-07-27T19:53:02.965Z"))

    def test_late_start_and_early_end_become_holes(self):
        _write(self.root, "X", "2023-03-27", "PARTIAL", ["erster Trade 1743.2 s nach Sitzungsbeginn",
                                                         "letzter Trade 900.0 s vor Sitzungsende"],
               start_gap=1743.2, end_gap=900.0, first="2022-07-26T22:29:03.200Z", last="2022-07-27T20:45:00Z")
        h = self.days()["2023-03-27"]
        self.assertEqual([x.kind for x in h], ["start", "end"])
        self.assertAlmostEqual(h[0].seconds, 1743.2, places=3)
        self.assertEqual(h[1].end_ns, gm._ns("2022-07-27T21:00:00Z"))

    def test_source_cap_and_inner_gap_reasons_are_maskable(self):
        _write(self.root, "X", "2020-12-24", "PARTIAL",
               ["innere Luecke 3180.0 s", "3 Stunde(n) mit exakt k*10000 Trades und fruehem Ende (Quellkappung, Befund 2020-12-24)"],
               big=[_g("2022-07-27T15:07:00Z", "2022-07-27T16:00:00Z", 3180.0)])
        self.assertEqual(len(self.days(start="2020-01-01")["2020-12-24"]), 1)

    def test_unmaskable_reasons_fail_closed(self):
        for i, why in enumerate(["3 Zeitruecklaeufe", "Recorder-Drops 2", "12 Trades ohne Aggressorseite",
                                 "Kontrakt oder Datentyp nicht belegt", "Replay-Ende nicht unabhaengig belegt"]):
            _write(self.root, "X", f"2022-08-0{i + 1}", "PARTIAL", [RTH_WHY, why],
                   rth=[_g("2022-07-27T19:53:02Z", "2022-07-27T19:56:14Z", 192.0)])
        _write(self.root, "X", "2022-08-08", "PARTIAL", [])                 # PARTIAL ohne Grund: unklar
        self.assertEqual(self.days(), {})

    def test_truncated_gap_list_fails_closed(self):
        _write(self.root, "X", "2022-08-01", "PARTIAL", [RTH_WHY],
               rth=[_g("2022-07-27T19:53:02Z", "2022-07-27T19:56:14Z", 192.0)], rth_count=60)
        _write(self.root, "X", "2022-08-02", "COMPLETE_SINGLE_SOURCE", big=[_g("2022-07-27T03:00:00Z", "2022-07-27T03:03:00Z", 180.0)],
               big_count=201)
        self.assertEqual(self.days(), {})

    def test_other_statuses_are_not_usable(self):
        for i, st in enumerate(["MISSING", "SOURCE_INVALID", "CONTRACT_UNCERTAIN", "SUSPECT", "CORRUPT"]):
            _write(self.root, "X", f"2022-08-0{i + 1}", st)
        _write(self.root, "X", "2022-08-09", "COMPLETE_SINGLE_SOURCE", parquet=False)   # ohne Tagesdatei
        self.assertEqual(self.days(), {})

    def test_entries_blocked_in_hole_and_post_pad_but_not_before(self):
        h = [gm.Hole(1000 * S, 1100 * S)]
        self.assertTrue(gm.entry_allowed(h, 999 * S))                       # vor der Luecke: keine Zukunftssperre
        self.assertFalse(gm.entry_allowed(h, 1000 * S))
        self.assertFalse(gm.entry_allowed(h, 1100 * S + 300 * S))           # Ende + 5 min noch gesperrt
        self.assertTrue(gm.entry_allowed(h, 1100 * S + 300 * S + 1))
        self.assertTrue(gm.entry_allowed(h, 1101 * S, post_pad_s=0))
        arr = gm.entry_allowed_array(h, np.array([999, 1000, 1050, 1400, 1401], dtype=np.int64) * S)
        self.assertEqual(arr.tolist(), [True, False, False, False, True])

    def test_position_open_at_hole_start_gets_worst_case(self):
        h = [gm.Hole(1000 * S, 1100 * S), gm.Hole(2000 * S, 2050 * S)]
        self.assertEqual(gm.first_hole_while_open(h, 900 * S, 1500 * S), h[0])
        self.assertIsNone(gm.first_hole_while_open(h, 900 * S, 1000 * S))   # Ausstieg = letzter Trade vor der Luecke
        self.assertIsNone(gm.first_hole_while_open(h, 1500 * S, 1900 * S))
        self.assertEqual(gm.first_hole_while_open(h, 1500 * S, 2600 * S), h[1])
        # Long, Stop 100: Preis danach 102 -> trotzdem Stop (Luecke darf nicht helfen); Preis danach 95 -> 95
        self.assertAlmostEqual(gm.hole_exit_price(1, 100.0, 102.0, 1, 0.25), 99.75)
        self.assertAlmostEqual(gm.hole_exit_price(1, 100.0, 95.0, 1, 0.25), 94.75)
        # Short, Stop 100: Preis danach 98 -> Stop; Preis danach 110 -> 110
        self.assertAlmostEqual(gm.hole_exit_price(-1, 100.0, 98.0, 1, 0.25), 100.25)
        self.assertAlmostEqual(gm.hole_exit_price(-1, 100.0, 110.0, 1, 0.25), 110.25)
        with self.assertRaises(ValueError):
            gm.hole_exit_price(0, 100.0, 100.0, 1, 0.25)

    def test_common_days_intersect_days_and_unite_holes(self):
        _write(self.root, "A", "2022-11-02", "PARTIAL", [RTH_WHY], rth=[_g("2022-11-02T18:49:15Z", "2022-11-02T18:50:40Z", 85.0)])
        _write(self.root, "B", "2022-11-02", "PARTIAL", [RTH_WHY], rth=[_g("2022-11-02T18:49:15Z", "2022-11-02T18:50:36Z", 81.0)])
        _write(self.root, "A", "2022-11-03", "COMPLETE_SINGLE_SOURCE")
        _write(self.root, "B", "2022-11-03", "PARTIAL", [RTH_WHY], rth=[_g("2022-11-03T14:46:16Z", "2022-11-03T14:48:46Z", 150.0)])
        _write(self.root, "A", "2022-11-04", "COMPLETE_SINGLE_SOURCE")
        _write(self.root, "B", "2022-11-04", "PARTIAL", ["3 Zeitruecklaeufe"])
        c = gm.common_usable_days(("A", "B"), "2022-01-01", "2024-06-30", self.root)
        self.assertEqual(sorted(c), ["2022-11-02", "2022-11-03"])
        self.assertEqual(len(c["2022-11-02"]), 1)
        self.assertAlmostEqual(c["2022-11-02"][0].seconds, 85.0)            # Vereinigung = laengere Luecke
        self.assertAlmostEqual(c["2022-11-03"][0].seconds, 150.0)           # Luecke nur in B sperrt beide
        self.assertEqual(gm.common_usable_days((), "2022-01-01", "2024-06-30", self.root), {})

    def test_reserved_period_manifests_are_not_opened(self):
        self.assertEqual(gm.GUARD_UNTIL, "2024-06-30")
        _write(self.root, "X", "2024-06-28", "COMPLETE_SINGLE_SOURCE")
        _write(self.root, "X", "2024-07-02", None, raw="{kaputt")
        _write(self.root, "X", "2025-01-02", None, raw="{kaputt")
        self.assertEqual(list(self.days(end="2026-12-31")), ["2024-06-28"])
        with self.assertRaises(json.JSONDecodeError):
            self.days(end="2026-12-31", until="2025-12-31")

    def test_summary_counts(self):
        d = {"a": [], "b": [gm.Hole(0, 90 * S)], "c": [gm.Hole(0, 30 * S), gm.Hole(60 * S, 90 * S)]}
        self.assertEqual(gm.summary(d, good={"a"}), {"days": 3, "daysWithMask": 2, "extraVsGood": 2, "maskedSeconds": 150.0})


if __name__ == "__main__":
    unittest.main()
