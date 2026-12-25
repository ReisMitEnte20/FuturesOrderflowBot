"""Tests fuer rollguard: Kontraktwechsel aus Kalender-Marke + Sprung an der Sitzungsgrenze."""
import json
import os
import shutil
import tempfile
import unittest

import rollguard as rg


def _write(root, instr, day, o, c, roll=False):
    d = os.path.join(root, instr, f"{instr}.CONT", day[:4])
    os.makedirs(d, exist_ok=True)
    with open(os.path.join(d, f"{day}.manifest.json"), "w", encoding="utf-8") as fh:
        json.dump({"tradingDay": day, "ohlc": {"open": o, "close": c}, "evidence": {"rollDay": roll}}, fh)


class RollGuardTests(unittest.TestCase):
    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="rollguard_")
        rg.clear_cache()

    def tearDown(self):
        shutil.rmtree(self.root, ignore_errors=True)
        rg.clear_cache()

    def test_marked_day_with_jump_is_the_switch(self):
        _write(self.root, "X", "2023-03-09", 12200, 12009)
        _write(self.root, "X", "2023-03-10", 12008.75, 11885.25)
        _write(self.root, "X", "2023-03-13", 12008.75, 12074.25, roll=True)      # +1,03 %
        _write(self.root, "X", "2023-03-14", 12080.75, 12336)
        self.assertEqual(rg.switch_days("X", self.root), ["2023-03-13"])
        self.assertTrue(rg.same_contract("X", "2023-03-09", "2023-03-10", self.root))
        self.assertFalse(rg.same_contract("X", "2023-03-10", "2023-03-13", self.root))
        self.assertTrue(rg.same_contract("X", "2023-03-13", "2023-03-14", self.root))

    def test_jump_one_day_after_the_mark_moves_the_switch(self):
        # MNQ Dezember 2023: Marke Montag, Sprung (+1,28 %) erst Dienstag
        _write(self.root, "X", "2023-12-08", 16300, 16380)
        _write(self.root, "X", "2023-12-11", 16380, 16420, roll=True)          # 0,0 %
        _write(self.root, "X", "2023-12-12", 16631.5, 16700)                   # +1,28 %
        _write(self.root, "X", "2023-12-13", 16702, 16900)
        self.assertEqual(rg.switch_days("X", self.root), ["2023-12-12"])
        self.assertTrue(rg.same_contract("X", "2023-12-08", "2023-12-11", self.root))
        self.assertFalse(rg.same_contract("X", "2023-12-11", "2023-12-12", self.root))

    def test_without_measurable_jump_the_calendar_mark_stays(self):
        _write(self.root, "X", "2021-06-09", 13800, 13810)
        _write(self.root, "X", "2021-06-10", 13814, 13900, roll=True)         # +0,03 %
        _write(self.root, "X", "2021-06-11", 13896, 13950)                    # -0,03 %
        self.assertEqual(rg.switch_days("X", self.root), ["2021-06-10"])

    def test_negative_carry_jump_counts_by_magnitude(self):
        _write(self.root, "X", "2020-06-10", 10000, 10000)
        _write(self.root, "X", "2020-06-11", 10000, 10010, roll=True)
        _write(self.root, "X", "2020-06-12", 9955, 9960)                      # -0,55 % > JUMP_MIN
        self.assertEqual(rg.switch_days("X", self.root), ["2020-06-12"])

    def test_unknown_days_fail_closed_and_filter_keeps_same_segment_only(self):
        _write(self.root, "X", "2024-03-08", 18000, 18100)
        _write(self.root, "X", "2024-03-11", 18345, 18300, roll=True)         # +1,35 %
        _write(self.root, "X", "2024-03-12", 18310, 18400)
        self.assertFalse(rg.same_contract("X", "2024-03-08", "1999-01-01", self.root))
        self.assertEqual(rg.same_contract_days("X", "2024-03-12", ["2024-03-08", "2024-03-11"], self.root), ["2024-03-11"])

    def test_reserved_period_manifests_are_not_opened(self):
        """Review 2026-12-25: Manifeste nach GUARD_UNTIL (VAL/FINAL/CMP) duerfen nicht gelesen werden."""
        _write(self.root, "X", "2024-06-27", 19000, 19050)
        _write(self.root, "X", "2024-06-28", 19050, 19100)
        _write(self.root, "X", "2024-07-01", 19300, 19350, roll=True)        # +1,0 %, nach DEV
        for day in ("2024-07-02", "2025-01-02"):                              # kaputte Dateien: Oeffnen wuerde scheitern
            d = os.path.join(self.root, "X", "X.CONT", day[:4]); os.makedirs(d, exist_ok=True)
            with open(os.path.join(d, f"{day}.manifest.json"), "w", encoding="utf-8") as fh:
                fh.write("{kein json")
        self.assertEqual(rg.GUARD_UNTIL, "2024-06-30")
        self.assertEqual([r[0] for r in rg.session_rows("X", self.root)], ["2024-06-27", "2024-06-28"])
        self.assertEqual(rg.switch_days("X", self.root), [])
        self.assertTrue(rg.same_contract("X", "2024-06-27", "2024-06-28", self.root))
        self.assertFalse(rg.same_contract("X", "2024-06-28", "2024-07-01", self.root))   # unbekannt -> fail closed
        with self.assertRaises(json.JSONDecodeError):                         # ausdrueckliche Freigabe wuerde lesen
            rg.session_rows("X", self.root, until="2025-12-31")
        self.assertEqual(rg.switch_days("X", self.root, until="2024-07-01"), ["2024-07-01"])


@unittest.skipUnless(os.path.isdir(os.path.join(rg.ROOT, "MNQ", "MNQ.CONT", "2023")), "Tick-Datenbank nicht vorhanden")
class RollGuardRealDataTests(unittest.TestCase):
    def test_known_mnq_switches(self):
        rg.clear_cache()
        sw = set(rg.switch_days("MNQ"))
        for d in ("2022-09-12", "2022-12-12", "2023-03-13", "2023-06-12", "2023-09-11", "2023-12-12", "2024-03-11", "2024-06-17"):
            self.assertIn(d, sw)
        self.assertNotIn("2023-12-11", sw)


if __name__ == "__main__":
    unittest.main()
