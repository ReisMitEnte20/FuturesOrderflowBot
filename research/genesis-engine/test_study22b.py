import json
import os
import pickle
import sys
import tempfile
import unittest
import contextlib
import io

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import study22b as s  # noqa: E402
import batch1m as b6  # noqa: E402


class Static(unittest.TestCase):
    def test_configs(self):
        self.assertEqual(len(s.CONFIGS), 24)
        self.assertIn(s.PRIMARY, s.CONFIGS)
        self.assertEqual(s.BLOCKS[0][2], "robustness"); self.assertEqual(s.BLOCKS[1][2], "stress")

    def test_stats(self):
        tv, _ = b6._cost(); cr = s.s22.CREDIT_RT * tv
        st = s.stats([("2019-06-03", 1, 10.0, -5.0), ("2019-06-04", -1, -4.0, 2.0), ("2020-03-02", 1, 6.0, 0.0)], tv)
        self.assertEqual(st["trades"], 3); self.assertAlmostEqual(st["netS1"], 12.0)
        self.assertAlmostEqual(st["netS1G"], 12.0 + 3 * cr, places=2)
        self.assertAlmostEqual(st["byYear"]["2020"], 6.0 + cr, places=2)
        self.assertAlmostEqual(st["maxDD"], 4.0 - cr, places=2)


class Report(unittest.TestCase):
    def _run(self, edge):
        out = tempfile.mkdtemp(); os.makedirs(os.path.join(out, "days")); rng = np.random.default_rng(5)
        bi = s.s22.BASES.index(s.PRIMARY[0]); xi = s.s22.XRUN.index(s.PRIMARY[1])
        for d in [str(x) for x in np.arange(np.datetime64("2019-06-03"), np.datetime64("2020-12-31")) if np.is_busday(x)]:
            ev = []
            for b in range(len(s.s22.BASES)):
                res = [None] * len(s.s22.XRUN); ctl = [None] * len(s.s22.XRUN)
                for x in (s.s22.XRUN.index("R2"), s.s22.XRUN.index("EOD")):
                    mu = edge if (b == bi and x == xi) or (edge and rng.random() < 0.6) else -3
                    res[x] = (float(rng.normal(mu, 40)),) + (0,) * 9; ctl[x] = float(rng.normal(-mu, 40))
                ev.append({"b": b, "f": int(rng.choice([-1, 1])), "res": res, "ctl": ctl})
            pickle.dump({"day": d, "events": ev, "ctx": {"x": 1}}, open(os.path.join(out, "days", d + ".pkl"), "wb"))

        class A: pass
        a = A(); a.out = out; a.log = False
        with contextlib.redirect_stdout(io.StringIO()):
            s.cmd_report(a)
        return json.load(open(os.path.join(out, "study22b_report.json")))

    def test_planted_and_noise(self):
        r = self._run(25.0)
        self.assertTrue(r["pass"], r["gate"])
        n = self._run(0.0)
        self.assertFalse(n["pass"])


if __name__ == "__main__":
    unittest.main()
