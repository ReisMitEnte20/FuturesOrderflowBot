"""Unit-Tests fuer why_failed.py mit kleinen synthetischen Eingaben (keine Marktdaten, kein Zugriff auf _state).

Lauf:  python -I -m unittest discover -s research/nexus -p "test_why_failed.py"
"""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import why_failed as wf  # noqa: E402


class TolerantParsing(unittest.TestCase):
    def test_nan_infinity_become_none_and_lines_recorded(self):
        lines = [
            '{"strategy": "STUDY9/Q03", "result": {"pHolm": NaN}}',
            '',
            '{"strategy": "STUDY12/X07", "result": {"a": Infinity, "b": -Infinity}}',
            '{kaputt',
            '[1, 2]',
            '{"strategy": "STUDY6/H01", "result": {"pHolm": 0.4}}',
        ]
        entries, nan_lines, bad = wf.parse_jsonl_tolerant(lines)
        self.assertEqual(len(entries), 3)
        self.assertIsNone(entries[0]["result"]["pHolm"])
        self.assertIsNone(entries[1]["result"]["a"])
        self.assertIsNone(entries[1]["result"]["b"])
        self.assertEqual(nan_lines, [1, 3])
        self.assertEqual(bad, [4, 5])
        self.assertEqual(entries[2]["_line"], 6)

    def test_study_keys(self):
        self.assertEqual(wf.study_key("PULSE/RETEST/T1D0"), "P1")
        self.assertEqual(wf.study_key("STUDY22B/ORB-BASIS"), "S22B")
        self.assertEqual(wf.study_key("STUDY14/ABS"), "S14")
        self.assertEqual(wf.study_key("STUDY_C02X/C02"), "C02X")
        self.assertEqual(wf.study_key("S38-EVENT-LIBRARY"), "S38")
        self.assertEqual(wf.study_key("TRAIL1720/S17"), "TRAIL1720")
        self.assertEqual(wf.study_key("NEXUS/M1-MARKT"), "NEXUS")

    def test_variant_count_definitions(self):
        e = [
            {"strategy": "PULSE/A", "configId": "P1-M0", "block": "DEV", "purpose": "development",
             "params": {"configs": ["M0"] * 9}},
            {"strategy": "STUDY2/G05/OVR", "configId": "S2-M0", "block": "DEV", "purpose": "development",
             "params": {"configs": list(range(6))}},
            {"strategy": "STUDY14/ABS", "configId": "none", "block": "DEV", "purpose": "development",
             "params": {"grid": 50}, "result": {"gridConfigsInFamily": 30}},
            {"strategy": "STUDY14/HVN", "configId": "x", "block": "DEV", "purpose": "development",
             "params": {"grid": 50}, "result": {"gridConfigsInFamily": 20}},
            {"strategy": "STUDY16/WF", "configId": "y", "block": "DEV", "purpose": "development",
             "params": {"rulesPerFold": 100, "selection": "Walk-Forward 3 Folds"}, "result": {"gridConfigsInFamily": 100}},
            {"strategy": "STUDY23/X", "configId": "z", "block": "Y2019", "purpose": "robustness",
             "params": {"rulesPerFold": 100}, "result": {"gridConfigsInFamily": 1}},
            {"strategy": "TRAIL1720/S17", "configId": "t", "block": "DEV", "purpose": "development",
             "params": {"variants": 60}, "result": {"gridConfigsInFamily": 60}},
            {"strategy": "S38-EVENT-LIBRARY", "configId": "A|120|CONT", "block": "DEV", "purpose": "development"},
            {"strategy": "S34-X", "configId": "qa", "block": "DEV", "purpose": "qa"},
            {"strategy": "ORACLE", "configId": "flip", "block": "DEV", "purpose": "development"},
            {"strategy": "NEXUS/M1-MARKT", "configId": "m", "block": "DEV", "purpose": "descriptive"},
        ]
        d = wf.count_variants(e)["definitions"]
        self.assertEqual(d["A2_grid_S14_27_plus_TRAIL1720"], 30 + 20 + 100 + 60)
        self.assertEqual(d["A2_hyp_P1_S2_S12"], 2)
        self.assertEqual(d["A2_total"], 212)
        self.assertEqual(d["post_audit_S30_S41_dev_entries"], 1)
        # Blicke: S14 50 x 1 + S16 100 x 3 Folds + TRAIL 60 + P1 1 x 9 + S2 1 x 6 + S38 1
        self.assertEqual(d["looks_incl_folds_and_sensitivities"], 50 + 300 + 60 + 9 + 6 + 1)


class Decomposition(unittest.TestCase):
    def test_fastexec_market_and_target(self):
        # Long, Stop: gross nach Slippage -12 Ticks, Gebuehr 0,78 -> net -6,78; Slippage 2 Ticks (beide Seiten Markt)
        tr = {"side": 1, "reason": "stop", "gross": -12, "fees": 0.78, "net": -6.78,
              "entry_ts": 0, "exit_ts": 600_000_000_000, "dist": 10}
        g, sl, fe, ne, c, side, reason, hold, e, dist = wf.norm_fastexec(tr, 0.5, 1, 0.39)
        self.assertAlmostEqual(g, -10 * 0.5)          # vor Kosten: -12 + 2 = -10 Ticks
        self.assertAlmostEqual(sl, 1.0)
        self.assertAlmostEqual(g - sl - fe, ne)
        self.assertEqual(c, 1)
        self.assertAlmostEqual(hold, 10.0)
        # Ziel = Limit-Fill: nur Einstiegsseite zahlt Slippage
        tr2 = {"side": -1, "reason": "target", "gross": 19, "fees": 0.78, "net": 8.72}
        g2, sl2, *_ = wf.norm_fastexec(tr2, 0.5, 1, 0.39)
        self.assertAlmostEqual(sl2, 0.5)
        self.assertAlmostEqual(g2, 20 * 0.5)
        # Limit-Einstieg und Ziel: keine Slippage
        g3, sl3, *_ = wf.norm_fastexec(tr2, 0.5, 1, 0.39, limit_entry=True)
        self.assertAlmostEqual(sl3, 0.0)
        self.assertAlmostEqual(g3, 19 * 0.5)

    def test_contracts_from_fees(self):
        self.assertEqual(wf.contracts_from_fees(3.9, 0.39), 5)
        self.assertEqual(wf.contracts_from_fees(1.0, 0.5), 1)
        self.assertEqual(wf.contracts_from_fees(0.0, 0.5), 1)

    def test_s5_tuple_multi_contract(self):
        # 5 Kontrakte, gross -155 Ticks gesamt (nach Slippage), fees 3,90 -> net -81,40 (Beispiel aus pulse_v1)
        tr = (1, 0, "RTH", 1, 5, 0, 60_000_000_000, "stop", -81.4, -155, 3.9, 0, 0, 0, 0, False, 30)
        g, sl, fe, ne, c, *_ = wf.norm_s5(tr, 0.5, 1)
        self.assertEqual(c, 5)
        self.assertAlmostEqual(sl, 2 * 5 * 0.5)
        self.assertAlmostEqual(g, (-155 + 10) * 0.5)
        self.assertAlmostEqual(g - sl - fe, ne)

    def test_ledger_target_halving_only_for_limit_target_studies(self):
        tr = {"day": "2023-01-03", "side": "Long", "qty": 1, "grossTicks": 10, "feesUsd": 0.78, "slippageUsd": 1.0,
              "netUsd": 4.22, "exitReason": "target", "entryEt": "2023-01-03T09:45:00"}
        r = wf.norm_ledger(tr, "STUDY9", "MNQ")
        self.assertAlmostEqual(r[3], 0.5)            # halbe Slippage
        self.assertAlmostEqual(r[2], 4.22 + 0.78 + 0.5)
        self.assertEqual(r[10], 9)
        r2 = wf.norm_ledger(dict(tr, exitReason="target"), "STUDY41", "MNQ")
        self.assertAlmostEqual(r2[3], 1.0)
        self.assertTrue(wf.ledger_gross_consistent(tr, 0.5))
        self.assertFalse(wf.ledger_gross_consistent(dict(tr, grossTicks=12), 0.5))

    def test_tradeagg_ticks_costs_breakeven(self):
        a = wf.TradeAgg("MNQ")
        # 4 Trades, je 1 Kontrakt, MNQ: brutto vor Kosten 6, 2, -1, 1 Ticks; Kosten je 2 Ticks Slippage + 1 USD Gebuehr
        for i, gt in enumerate((6, 2, -1, 1)):
            g = gt * 0.5
            a.add(f"2023-0{i + 1}-02", g, 1.0, 1.0, g - 2.0, 0.5, 1, 1, "time", 20.0, 10, dist=8)
        s = a.summary(base_days=8)
        self.assertEqual(s["n"], 4)
        self.assertAlmostEqual(s["grossT"], 2.0)
        self.assertAlmostEqual(s["costT"], 4.0)
        self.assertAlmostEqual(s["netT"], -2.0)
        self.assertAlmostEqual(s["breakEvenCostT"], 2.0)
        self.assertAlmostEqual(s["netUsdPerTrade"], -1.0)
        self.assertAlmostEqual(s["costShareOfGross"], 2.0)
        self.assertAlmostEqual(s["tradesPerBaseDay"], 0.5)
        self.assertAlmostEqual(s["grossR"], 0.25)
        self.assertAlmostEqual(s["costR"], 0.5)
        self.assertEqual(s["consistencyMismatches"], 0)
        self.assertEqual(s["holdMin"]["15-30"]["n"], 4)
        self.assertEqual(s["halves"], {"2023H1": -4.0})

    def test_breakeven_none_when_gross_negative(self):
        a = wf.TradeAgg("MES")
        a.add("2022-01-03", -1.25, 2.5, 1.0, -4.75, 1.25)
        self.assertIsNone(a.summary()["breakEvenCostT"])

    def test_mismatch_detected(self):
        a = wf.TradeAgg("MNQ")
        a.add("2022-01-03", 5.0, 1.0, 0.78, 1.0, 0.5)   # 5 - 1 - 0,78 != 1
        self.assertEqual(a.summary()["consistencyMismatches"], 1)


class BestDays(unittest.TestCase):
    def test_remove_best_days(self):
        days = {"d1": 100.0, "d2": -20.0, "d3": 50.0, "d4": 5.0, "d5": -10.0}
        self.assertAlmostEqual(wf.remove_best_days(days, 0), 125.0)
        self.assertAlmostEqual(wf.remove_best_days(days, 1), 25.0)
        self.assertAlmostEqual(wf.remove_best_days(days, 2), -25.0)
        self.assertAlmostEqual(wf.remove_best_days(days, 10), 0.0)

    def test_summary_best_days_share(self):
        a = wf.TradeAgg("MNQ")
        for d, v in (("2021-01-04", 300.0), ("2021-01-05", -50.0), ("2021-01-06", -50.0)):
            a.add(d, v + 1.78, 1.0, 0.78, v, 0.5)
        s = a.summary()
        self.assertAlmostEqual(s["netWithoutBest5"], 0.0)  # nur 3 Tage: alle entfernt
        self.assertAlmostEqual(s["best10Share"], 1.0)


class Classification(unittest.TestCase):
    def test_class1_gross_negative(self):
        c = wf.classify({"grossT": -0.4, "netUsd": -3.0, "n": 900, "tGross": -2.5})
        self.assertEqual(c["cls"], 1)
        self.assertTrue(any("Gegenrichtung" in t for t in c["tags"]))

    def test_class2_gross_small_positive_no_evidence(self):
        c = wf.classify({"grossT": 1.5, "netUsd": -1.2, "n": 900, "tGross": 0.8, "instrument": "MNQ"})
        self.assertEqual(c["cls"], 2)

    def test_class3_regime(self):
        c = wf.classify({"grossT": 5.0, "netUsd": 2.0, "n": 600, "tGross": 1.0}, {"regimeFlip": True})
        self.assertEqual(c["cls"], 3)
        c2 = wf.classify({"grossT": 5.0, "netUsd": 2.0, "n": 600}, {"oosFailed": True})
        self.assertEqual(c2["cls"], 3)

    def test_class4_cost_sensitive(self):
        c = wf.classify({"grossT": 3.2, "netUsd": -0.4, "n": 2000, "tGross": 1.0, "instrument": "MNQ"})
        self.assertEqual(c["cls"], 4)
        c_mes = wf.classify({"grossT": 2.0, "netUsd": -1.0, "n": 2000, "tGross": 1.0, "instrument": "MES"})
        self.assertEqual(c_mes["cls"], 4)

    def test_class5_power(self):
        c = wf.classify({"grossT": 20.0, "netUsd": 6.0, "n": 120, "tGross": 1.1, "yearsPos": 4, "yearsTotal": 4})
        self.assertEqual(c["cls"], 5)
        self.assertTrue(any("Stichprobe" in t for t in c["tags"]))

    def test_class6_not_tradable(self):
        c = wf.classify({"grossT": 0.6, "netUsd": -1.7, "n": 5000, "tGross": 3.0, "instrument": "MNQ"})
        self.assertEqual(c["cls"], 6)
        c2 = wf.classify({"grossT": 1.8, "netUsd": -1.0, "n": 5000, "tGross": 1.2, "instrument": "MNQ"},
                         {"infoEvidence": True})
        self.assertEqual(c2["cls"], 6)

    def test_class7_never_automatic_and_usd_fallback(self):
        for s in ({"grossT": -1, "netUsd": -1}, {"grossT": 9, "netUsd": 1, "n": 50}, {"grossT": 2, "netUsd": -1}):
            self.assertNotEqual(wf.classify(s)["cls"], 7)
        c = wf.classify({"grossT": None, "grossUsd": 1.2, "netUsd": -9.0, "n": 2500, "tGross": None})
        self.assertEqual(c["cls"], 2)              # ohne Tickbasis kein Kostenboden-Vergleich
        self.assertIsNone(wf.classify({"grossT": None, "netUsd": None})["cls"])

    def test_classify_variant_bridge(self):
        a = wf.TradeAgg("MNQ")
        for i in range(5):
            a.add(f"2021-0{i + 1}-04", -0.5, 1.0, 0.78, -2.28, 0.5)
        self.assertEqual(wf.classify_variant(a.summary())["cls"], 1)


class Persistence(unittest.TestCase):
    def test_spearman_and_ab(self):
        self.assertAlmostEqual(wf.spearman([1, 2, 3, 4], [10, 20, 30, 40]), 1.0)
        self.assertAlmostEqual(wf.spearman([1, 2, 3, 4], [4, 3, 2, 1]), -1.0)
        self.assertIsNone(wf.spearman([1, 1, 1], [1, 2, 3]))
        v = {}
        for k, (a, b) in enumerate(((50.0, -40.0), (30.0, -10.0), (-20.0, 20.0), (-40.0, 30.0))):
            v[f"c{k}"] = {"yearsN": {"2021": 20, "2022": 20, "2023": 20, "2024": 20},
                          "years": {"2021": a / 2, "2022": a / 2, "2023": b / 2, "2024": b / 2}}
        r = wf.ab_persistence(v, top=2)
        self.assertEqual(r["configs"], 4)
        self.assertAlmostEqual(r["spearmanNetPerTradeAB"], -1.0)
        self.assertEqual(r["topK_B_positive"], 0)
        self.assertEqual(r["A_positive"], 2)
        self.assertEqual(r["A_pos_then_B_pos"], 0)

    def test_mirror_pairs_and_family(self):
        v = {"MNQ|A|300|CONT": {"n": 100, "grossT": -1.5, "costT": 4.0, "tGross": -2.1},
             "MNQ|A|300|REV": {"n": 100, "grossT": 1.5, "costT": 4.0, "tGross": 2.1},
             "MNQ|B|900|CONT": {"n": 100, "grossT": 5.0, "costT": 4.0, "tGross": 1.0},
             "MNQ|B|900|REV": {"n": 100, "grossT": -5.0, "costT": 4.0, "tGross": -1.0}}
        r = wf.mirror_pair_stats(v)
        self.assertEqual(r["pairs"], 2)
        self.assertEqual(r["absGrossGEcost"], 1)
        self.assertEqual(r["absT_GE2"], 1)
        self.assertEqual(wf.grid_family("S14", "ABS|R10|100|1.5|0|R1"), "ABS")
        self.assertEqual(wf.grid_family("S15", "C|ZZ|BUBI0.999|4|T60"), "BUBI")
        self.assertEqual(wf.grid_family("S15", "C|HVN60|ABSR0.9997|4|T60"), "ZABS")
        self.assertEqual(wf.grid_family("S15", "ABSF|R20|2.5|R2"), "ABSF")
        self.assertEqual(wf.grid_family("S26", "S26|ANY|TREND|0.4|POS|T60"), "ANY|TREND")

    def test_median_and_wf_reports(self):
        import json
        import tempfile
        self.assertEqual(wf._median([3, 1, 2]), 2)
        self.assertEqual(wf._median([4, 1, 2, 3]), 2.5)
        self.assertIsNone(wf._median([]))
        with tempfile.TemporaryDirectory() as d:
            os.makedirs(os.path.join(d, "study16"))
            rep = {"rulesPerFold": 10, "folds": [
                {"train": "2021", "trainStats": {"pf": 2.0, "t": 2.5, "trades": 50}, "oos": {"pf": 0.8, "trades": 20, "net": -5}},
                {"train": {"pf": 1.5, "t": 1.0, "trades": 30}, "oos": {"pfS1": 1.2, "trades": 10, "netS1": 3}}],
                "oos": {"trades": 30, "netS1G": -2.0}}
            with open(os.path.join(d, "study16", "study16_report_DEV.json"), "w", encoding="utf-8") as f:
                json.dump(rep, f)
            r = wf.run_wf_reports(d)
        self.assertEqual(r["pairedFolds"], 2)
        self.assertAlmostEqual(r["trainPfMedian"], 1.75)
        self.assertAlmostEqual(r["oosPfMedian"], 1.0)
        self.assertEqual(r["oosPfAbove1"], 1)
        self.assertEqual(r["studies"]["S16"]["oos"]["trades"], 30)

    def test_excluded_days(self):
        import json
        import tempfile
        with tempfile.TemporaryDirectory() as d:
            with open(os.path.join(d, "rep.json"), "w", encoding="utf-8") as f:
                json.dump({"excludedDays": [{"day": "2021-10-08"}, {"day": "2022-06-22"}, "kaputt"]}, f)
            self.assertEqual(wf.excluded_days(d, "rep.json"), {"2021-10-08", "2022-06-22"})
            self.assertEqual(wf.excluded_days(d, None), set())

    def test_hold_bucket_and_half(self):
        self.assertEqual(wf.hold_bucket(1.0), "0-2")
        self.assertEqual(wf.hold_bucket(45.0), "30-60")
        self.assertEqual(wf.hold_bucket(500.0), ">120")
        self.assertEqual(wf.hold_bucket(None), "?")
        self.assertEqual(wf.half_of("2024-06-28"), "2024H1")
        self.assertEqual(wf.half_of("2022-07-01"), "2022H2")


if __name__ == "__main__":
    unittest.main()
