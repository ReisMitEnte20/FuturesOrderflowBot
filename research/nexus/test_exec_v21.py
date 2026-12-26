"""Tests fuer EXEC-V2.1 (Burst-genaue Stop-Fills). Nur synthetische Daten."""
import os
import random
import sys
import unittest
from dataclasses import asdict

HERE = os.path.dirname(os.path.abspath(__file__))
GE = os.path.normpath(os.path.join(HERE, "..", "genesis-engine"))
for pth in (HERE, GE):
    if pth not in sys.path:
        sys.path.insert(0, pth)
import exec_v2 as v20  # noqa: E402
import exec_v21 as v21  # noqa: E402
import tickengine as te  # noqa: E402
from risk import RiskManager  # noqa: E402
from test_tickengine import MS, RISK, TV, cfg, walk  # noqa: E402


def _strip(tr):
    d = asdict(tr); m = dict(d.pop("meta")); m.pop("exec", None); d["meta"] = m
    return d


class BurstStopTests(unittest.TestCase):
    def test_identical_without_bursts(self):
        total = 0
        for seed in range(40):
            r = random.Random(700 + seed)
            n = r.choice((1000, 4000))
            prices = walk(n, seed, big=seed % 2 == 1)
            ts = []; x = 0
            for _ in range(n):
                x += r.choice((1, 3, 10, 40, 200)) * MS          # streng steigend -> keine Bursts
                ts.append(x)
            sigs = []
            for i in sorted(r.sample(range(n), max(3, n // 120))):
                s = 1 if r.random() < 0.5 else -1
                sigs.append((ts[i], i, te.Signal(s, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=r.randint(4, 30)),
                                                te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=2), max_hold_ms=r.choice((None, 60000)))))
            c = cfg(latency_ms=r.choice((0, 50, 100)), slippage_ticks=1, flat_ts=r.choice((None, ts[int(n * 0.85)])))
            a = v20.run_signals_v2("d", prices, ts, sigs, RiskManager(dict(RISK), TV), c, "m")
            b = v21.run_signals_v2("d", prices, ts, sigs, RiskManager(dict(RISK), TV), c, "m")
            total += len(a)
            self.assertEqual([_strip(x) for x in a], [_strip(x) for x in b], seed)
        self.assertGreater(total, 100)

    def _burst_case(self, side):
        base = 100000
        k = 50
        ts = [i * 10 * MS for i in range(k)]
        prices = [base] * k
        tb = ts[-1] + 10 * MS
        burst = [base - side * 11, base - side * 14, base - side * 9] if side > 0 else [base - side * 11, base - side * 14, base - side * 9]
        ts += [tb, tb, tb] + [tb + (j + 1) * 10 * MS for j in range(20)]
        prices += burst + [base - side * 9] * 20
        sig = te.Signal(side, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=10))
        c = cfg(latency_ms=10, slippage_ticks=1)
        a = v20.run_signals_v2("d", prices, ts, [(ts[5], sig)], RiskManager(dict(RISK), TV), c, "m")[0]
        b = v21.run_signals_v2("d", prices, ts, [(ts[5], sig)], RiskManager(dict(RISK), TV), c, "m")[0]
        return a, b, base

    def test_long_stop_fills_at_worst_burst_price(self):
        a, b, base = self._burst_case(1)
        self.assertEqual(a.reason, "stop"); self.assertEqual(b.reason, "stop")
        self.assertEqual(a.exit_px, base - 11 - 1)                # V2.0: erster Trade durch den Stop
        self.assertEqual(b.exit_px, base - 14 - 1)                # V2.1: schlechtester Burst-Preis
        self.assertLess(b.net_usd, a.net_usd)

    def test_short_stop_fills_at_worst_burst_price(self):
        a, b, base = self._burst_case(-1)
        self.assertEqual(b.exit_px, base + 14 + 1)
        self.assertGreater(b.exit_px, a.exit_px)


if __name__ == "__main__":
    unittest.main()
