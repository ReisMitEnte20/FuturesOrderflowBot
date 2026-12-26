"""Negativ- und Korrektheitstests fuer NEXUS M1 (market_es_mnq.py). Nur synthetische Daten, keine Marktdaten."""
import os
import sys
import unittest

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
import market_es_mnq as mk  # noqa: E402

NS = mk.NS
T0 = 1_647_358_200 * NS          # 2022-03-15 15:30 UTC = 11:30 ET (MID)
OFF = -4 * 3600 * NS


def synth(lag_s=0, seed=0, hours=3, independent=False, mnq_leads=False):
    r = np.random.default_rng(seed)
    n_sec = hours * 3600
    a = 20000 + np.cumsum(r.choice([-1, 0, 1], size=n_sec + 50))
    b = 15000 + np.cumsum(r.choice([-1, 0, 1], size=n_sec + 50)) if independent else None
    k = np.arange(n_sec * 5)
    t = T0 + k * (NS // 5)
    sec = (t - T0) // NS
    if independent:
        pe, pm = a[sec], b[sec]
    elif mnq_leads:
        pm = 3 * a[sec]; pe = a[np.maximum(sec - lag_s, 0)]
    else:
        pe = a[sec]; pm = 3 * a[np.maximum(sec - lag_s, 0)]
    v = r.integers(1, 6, size=len(t)); s = r.choice([-1, 1], size=len(t))
    v2 = r.integers(1, 6, size=len(t)); s2 = r.choice([-1, 1], size=len(t))
    return (t, pm.astype(np.int64), v, s), (t.copy(), pe.astype(np.int64), v2, s2)


def corr_all(res):
    return mk.corr_from(res["ll"].sum(axis=2))      # (H, P)


P = {p: k for k, p in enumerate(mk.PAIRS)}
H = {h: k for k, h in enumerate(mk.HORIZONS)}


class LeadLagTests(unittest.TestCase):
    def _run(self, **kw):
        m, e = synth(**kw)
        res = mk.day_stats(*m, *e, T0 - 3600 * NS, T0 + 4 * 3600 * NS, OFF)
        self.assertFalse(res["empty"])
        return corr_all(res)

    def test_es_lead_detected(self):
        c = self._run(lag_s=5)
        self.assertGreater(c[H[5], P["es_mnq1"]], 0.9)
        self.assertLess(abs(c[H[5], P["mnq_es1"]]), 0.1)
        self.assertGreater(c[H[5], P["es_mnq1"]] - c[H[5], P["mnq_es1"]], 0.8)
        self.assertGreater(c[H[15], P["es_mnq1"]] - c[H[15], P["mnq_es1"]], 0.1)

    def test_mnq_lead_detected_with_opposite_sign(self):
        c = self._run(lag_s=5, mnq_leads=True)
        self.assertLess(c[H[5], P["es_mnq1"]] - c[H[5], P["mnq_es1"]], -0.8)

    def test_independent_walks_show_nothing(self):
        c = self._run(independent=True, seed=3)
        for h in mk.HORIZONS[:5]:
            tol = 4.5 / np.sqrt(3 * 3600 / h)                   # ~4,5 Standardfehler bei n Intervallen
            self.assertLess(abs(c[H[h], P["c0"]]), tol, h)
            self.assertLess(abs(c[H[h], P["es_mnq1"]] - c[H[h], P["mnq_es1"]]), 1.5 * tol, h)

    def test_synchronous_moves_have_no_lead(self):
        c = self._run(lag_s=0, seed=5)
        self.assertGreater(c[H[1], P["c0"]], 0.99)
        self.assertLess(abs(c[H[1], P["es_mnq1"]]), 0.1)
        self.assertLess(abs(c[H[5], P["es_mnq1"]] - c[H[5], P["mnq_es1"]]), 0.1)

    def test_delta_independent_of_price_is_uncorrelated(self):
        c = self._run(lag_s=5, seed=8)
        for name in ("des_rmnq1", "dmnq_res1", "des_res0", "dmnq_rmnq0"):
            self.assertLess(abs(c[H[5], P[name]]), 0.1, name)


class PureFunctionTests(unittest.TestCase):
    def test_sufficient_statistics_merge_exactly(self):
        r = np.random.default_rng(1)
        x1, y1 = r.normal(size=500), r.normal(size=500); x2, y2 = r.normal(size=300) * 3, r.normal(size=300)
        y1 += 0.5 * x1; y2 += 0.2 * x2
        b1 = np.zeros(500, np.int64); b2 = np.zeros(300, np.int64)
        s = mk.suff(x1, y1, np.ones(500, bool), b1) + mk.suff(x2, y2, np.ones(300, bool), b2)
        ref = np.corrcoef(np.r_[x1, x2], np.r_[y1, y2])[0, 1]
        self.assertAlmostEqual(float(mk.corr_from(s[0])), float(ref), places=10)

    def test_dev_only(self):
        import research_register as rr
        mk.assert_dev_day("2022-06-01")
        for d in ("2024-08-01", "2025-03-03", "2026-02-02", "2020-05-05", "2019-06-03"):
            with self.assertRaises(rr.RegisterViolation, msg=d):
                mk.assert_dev_day(d)

    def test_buckets(self):
        m = np.array([18 * 60, 1 * 60 + 59, 2 * 60, 8 * 60 + 29, 8 * 60 + 30, 9 * 60 + 30, 10 * 60 + 30, 14 * 60, 15 * 60, 16 * 60 + 59, 17 * 60])
        self.assertEqual(mk.bucket_of_minutes(m).tolist(), [0, 0, 1, 1, 2, 3, 4, 5, 6, 7, -1])

    def test_min_horizon_not_below_timestamp_precision(self):
        self.assertGreaterEqual(min(mk.HORIZONS), 1)

    def test_inactive_interval_ends_excluded(self):
        lp = np.linspace(100, 101, 100); sv = np.ones(100); act = np.ones(100, bool); act[49] = False
        ends, r, d, ok = mk.horizon_series(lp, sv, act, 10)
        self.assertFalse(ok[ends == 49].any() if (ends == 49).any() else False)
        self.assertFalse(ok[0])
        self.assertTrue(np.all(d == 10))

    def test_regime_labels_causal(self):
        days = [f"d{k}" for k in range(60)]
        rv = np.random.default_rng(2).uniform(0.5, 2.0, 60)
        lab = mk.regime_labels(days, rv)
        for k in range(len(days)):
            rv2 = rv.copy(); rv2[k:] = 99.0
            self.assertEqual(mk.regime_labels(days, rv2)[k], lab[k], k)
        self.assertTrue(all(x is None for x in lab[:mk.REGIME_LOOK + 1]))

    def test_holm_and_bootstrap(self):
        h = mk.holm({"a": 0.01, "b": 0.04, "c": 0.03})
        self.assertAlmostEqual(h["a"], 0.03); self.assertAlmostEqual(h["c"], 0.06); self.assertAlmostEqual(h["b"], 0.06)
        mat = np.random.default_rng(0).normal(size=(30, 4))
        b1 = mk.bootstrap_sums(mat, 50, 7); b2 = mk.bootstrap_sums(mat, 50, 7)
        np.testing.assert_array_equal(b1, b2)


if __name__ == "__main__":
    unittest.main()
