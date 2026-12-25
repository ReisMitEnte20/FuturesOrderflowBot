"""Tests Studie 31: Ableitungsregel und Score mit synthetischen Berichten, keine Marktdaten."""
import math
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study31 as s31  # noqa: E402


def _sp(dA, tA, dB, tB, hi="T3", lo="T1", tA2=None, tB2=None):
    mk = lambda d, t: {"hi": hi, "lo": lo, "diffR": d, "t": t}
    return {"DEV-A": {"T60": mk(dA, tA), "R2": mk(dA, tA if tA2 is None else tA2)},
            "DEV-B": {"T60": mk(dB, tB), "R2": mk(dB, tB if tB2 is None else tB2)}}


def _rep(feats):
    return {"atlas": {"features": feats}}


class Spec31Test(unittest.TestCase):
    def test_only_consistent_and_strong_features(self):
        rep = _rep({
            "ext_R": {"sameSignBothHalvesBothExits": True, "spread": _sp(-0.3, -2.5, -0.2, -1.8), "edges": [0.5, 1.2]},
            "ext": {"sameSignBothHalvesBothExits": True, "spread": _sp(-0.2, -1.5, -0.1, -1.1), "edges": [10, 30]},
            "er60": {"sameSignBothHalvesBothExits": True, "spread": _sp(0.2, 2.0, 0.1, 0.6), "edges": [0.1, 0.2]},
            "st5_al": {"sameSignBothHalvesBothExits": False, "spread": _sp(0.3, 3.0, -0.1, -1.0, hi="1", lo="-1")},
            "es_vwap_al": {"sameSignBothHalvesBothExits": True, "spread": _sp(0.25, 2.2, 0.2, 1.4, hi="1", lo="-1"), "edges": None},
        })
        sp = s31.derive_spec(rep)
        names = [x["feature"] for x in sp["features"]]
        self.assertEqual(names, ["ext_R", "es_vwap_al"])          # ext verliert in der Gruppe, er60 zu schwach in DEV-B
        self.assertEqual(sp["features"][0]["favorable"], "T1")    # negative Spanne -> untere Klasse guenstig
        self.assertEqual(sp["features"][1]["favorable"], "1")
        self.assertEqual((sp["K"], sp["minScore"]), (2, 1))

    def test_extreme_classes_must_match(self):
        rep = _rep({"tod": {"sameSignBothHalvesBothExits": True, "edges": [60, 200],
                            "spread": {"DEV-A": {"T60": {"hi": "T3", "lo": "T1", "diffR": 0.3, "t": 2.0}, "R2": {"hi": "T3", "lo": "T1", "diffR": 0.3, "t": 2.0}},
                                       "DEV-B": {"T60": {"hi": "T3", "lo": "T2", "diffR": 0.3, "t": 2.0}, "R2": {"hi": "T3", "lo": "T2", "diffR": 0.3, "t": 2.0}}}}})
        self.assertEqual(s31.derive_spec(rep)["K"], 0)

    def test_no_feature_no_rule(self):
        sp = s31.derive_spec(_rep({}))
        self.assertEqual((sp["K"], sp["minScore"]), (0, None))
        self.assertFalse(s31.passes({"cand_ok": True, "vpoc_near": False}, sp))

    def test_classes_and_score(self):
        self.assertEqual(s31.feature_class("vwap_front_R", math.inf, [0.5, 1.5], False), "T3")    # VWAP nicht vor dem Einstieg
        self.assertEqual(s31.feature_class("ext_R", math.inf, [0.5, 1.5], False), "NA")
        self.assertEqual(s31.feature_class("st5_al", -1.0, None, True), "-1")
        self.assertEqual(s31.feature_class("st5_al", float("nan"), None, True), "NA")
        spec = {"K": 2, "minScore": 2, "features": [
            {"feature": "ext_R", "favorable": "T1", "edges": [0.5, 1.5], "categorical": False},
            {"feature": "st5_al", "favorable": "1", "edges": None, "categorical": True}]}
        row = {"ext_R": 0.3, "st5_al": 1.0, "cand_ok": True, "vpoc_near": False}
        self.assertEqual(s31.score(row, spec), 2)
        self.assertTrue(s31.passes(row, spec))
        self.assertFalse(s31.passes(dict(row, vpoc_near=True), spec))
        self.assertFalse(s31.passes(dict(row, st5_al=-1.0), spec))


if __name__ == "__main__":
    unittest.main()
