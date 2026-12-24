"""Tests fuer export_ledger.py – nur synthetische Daten in einem Temp-Ordner, keine Marktdaten."""
import json
import math
import os
import pickle
import tempfile
import unittest

import export_ledger as el

INS = {"symbol": "MNQ", "tickSize": 0.25, "tickValue": 0.5, "feePerSide": 0.39}
NS = 1_000_000_000


def _tr(T, side, fill, px, reason="time", slip=1):
    gross = (px - fill) * side
    return {"T": T, "side": side, "entry_ts": T, "exit_ts": T + 3600 * NS, "fill": fill, "px": px, "reason": reason,
            "gross": gross, "net": round(gross * 0.5 - 0.78, 4), "fees": 0.78, "dist": 100}


class LedgerTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.state = self.tmp.name
        os.makedirs(os.path.join(self.state, "synth", "days"))
        self._old = (el.STATE, dict(el.STUDIES))
        el.STATE = self.state
        el.STUDIES["SYN"] = {"dir": "synth", "report": "r.json", "fmt": "hyp", "vars": ["A"]}
        T0 = 1_646_000_000 * NS
        days = [
            {"day": "2022-01-03", "warmup": True},
            {"day": "2022-01-04", "warmup": False, "hyp": {"A": {"S1": [_tr(T0, 1, 1000, 1040)], "S2": [_tr(T0, 1, 1001, 1039)]}}},
            {"day": "2022-01-05", "warmup": False, "hyp": {"A": {"S1": [_tr(T0 + 86400 * NS, -1, 1000, 1020, "stop")], "S2": []}}},
            {"day": "2022-01-06", "warmup": False, "hyp": {"A": {"S1": [], "S2": []}}},
        ]
        for d in days:
            with open(os.path.join(self.state, "synth", "days", f"{d['day']}.pkl"), "wb") as fh:
                pickle.dump(d, fh)

    def tearDown(self):
        el.STATE, studies = self._old
        el.STUDIES.clear(); el.STUDIES.update(studies)
        self.tmp.cleanup()

    def test_collect_skips_warmup_and_matches_s2(self):
        trades, days, _ = el.collect("SYN", "A", INS)
        self.assertEqual(days, ["2022-01-04", "2022-01-05", "2022-01-06"])
        self.assertEqual(len(trades), 2)
        t = trades[0]
        self.assertEqual((t["side"], t["entry"], t["exit"], t["grossTicks"]), ("Long", 250.0, 260.0, 40))
        self.assertAlmostEqual(t["netUsd"], 19.22)
        self.assertAlmostEqual(t["netS2Usd"], 18.22)           # S2 je Trade ueber T zugeordnet
        self.assertIsNone(trades[1]["netS2Usd"])               # kein S2-Gegenstueck -> None, nichts erfunden
        self.assertEqual([x["n"] for x in trades], [1, 2])

    def test_metrics_and_curve(self):
        trades, days, _ = el.collect("SYN", "A", INS)
        m = el.metrics(trades)
        self.assertEqual(m["trades"], 2)
        self.assertAlmostEqual(m["net"], 19.22 - 10.78, places=2)
        self.assertAlmostEqual(m["pf"], round(19.22 / 10.78, 3))
        self.assertIsNone(m["netS2"])                          # unvollstaendiges S2 wird nicht summiert
        c = el.day_curve(trades, days)
        self.assertEqual([e["day"] for e in c["equity"]], days)
        self.assertAlmostEqual(c["maxDrawdown"], 10.78)
        self.assertEqual(c["tradeDays"], 2)
        self.assertAlmostEqual(c["top10Share"], 1.0)

    def test_s5_tuple(self):
        tup = (5, 1_646_000_000 * NS, "RTH", -1, 1, 1_646_000_000 * NS + 1, 1_646_003_600 * NS, "flat_time", 49.22, 100, 0.78, 120, -10)
        r = el.norm_trade("2022-03-01", tup, "s5", INS, 1)
        self.assertEqual((r["side"], r["grossTicks"], r["netUsd"], r["exitReason"]), ("Short", 100, 49.22, "flat_time"))
        self.assertIsNone(r["entry"])                          # Studie 5 speichert keine Preise -> None statt Schaetzung

    def test_json_safe_and_slug(self):
        self.assertIsNone(el.json_safe(math.inf))
        self.assertEqual(el.json_safe({"a": [1.0, math.nan]}), {"a": [1.0, None]})
        self.assertEqual(el.slug("STUDY5", "N03/HI"), "STUDY5__N03-HI")

    def test_register_tolerant(self):
        p = os.path.join(self.state, "log.jsonl")
        with open(p, "w", encoding="utf-8") as fh:
            fh.write('{"strategy":"SYN/A","result":{"pf":Infinity,"pass":false}}\n{kaputt\n\n{"strategy":"SYN/A","result":{"pass":true}}\n')
        r = el.register_entries(p)
        self.assertTrue(r["SYN/A"]["result"]["pass"])           # letzter Eintrag gewinnt, kaputte Zeile uebersprungen

    def test_build_and_write(self):
        doc = el.build("SYN", "A", INS, {})
        self.assertEqual(doc["meta"]["slug"], "SYN__A")
        self.assertEqual(doc["meta"]["verdict"], "unknown")
        self.assertEqual(set(doc["bySide"]), {"Long", "Short"})
        out = os.path.join(self.state, "ledger")
        p = el.write(doc, out)
        self.assertTrue(os.path.exists(p))
        idx = el.write_index(out)
        with open(idx, encoding="utf-8") as fh:
            items = json.load(fh)["items"]
        self.assertEqual(items[0]["slug"], "SYN__A")

    def test_fee_from_config_sums_per_side(self):
        self.assertAlmostEqual(el._fee_per_side({"commissionPerSide": 0.25, "exchangeFeePerSide": 0.1, "nfaFeePerSide": 0.02,
                                                 "estimatedSlippageTicks": 1.0}), 0.37)


if __name__ == "__main__":
    unittest.main()
