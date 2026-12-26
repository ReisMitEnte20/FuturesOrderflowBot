"""Tests fuer NEXUS EXEC-V2.0 (research/nexus/exec_v2.py). Nur synthetische Daten, keine Marktdaten."""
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
import exec_v2 as ex  # noqa: E402
import fastexec as fx  # noqa: E402
import tickengine as te  # noqa: E402
from risk import RiskManager  # noqa: E402
from test_tickengine import MS, RISK, TV, cfg, walk  # noqa: E402


def _ts(r, n, choices=(0, 0, 1, 3, 10, 40, 200)):
    x = 0; out = []
    for _ in range(n):
        x += r.choice(choices) * MS
        out.append(x)
    return out


def _sig(r, prices, i, s, hold=None):
    kind = r.randrange(3)
    st = (te.StopSpec("STRUCTURAL_ABSOLUTE", price=prices[i] - s * r.randint(2, 40)) if kind == 0 else
          te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=r.randint(4, 40)) if kind == 1 else
          te.StopSpec("SIGNAL_REFERENCE", ticks=r.randint(3, 30)))
    tg = te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=2) if r.random() < 0.5 else te.TargetSpec("FIXED_TICKS", ticks=r.randint(4, 60))
    return te.Signal(s, st, tg, max_hold_ms=hold, meta={"atr_ticks": r.uniform(2, 9)})


def _strip(tr):
    d = asdict(tr); m = dict(d.pop("meta")); m.pop("exec", None); m.pop("t_dec", None)
    d["meta"] = m
    return d


class EquivalenceTests(unittest.TestCase):
    def test_equal_to_fastexec_when_decision_is_the_trade(self):
        """t_dec = t[i], i_ref = i, Latenz > 0, ohne Zeit-/Flat-Ausstieg -> identisch zu fastexec."""
        total = 0
        for seed in range(60):
            r = random.Random(seed)
            n = r.choice((800, 3000, 9000))
            prices = walk(n, seed, big=seed % 2 == 0)
            ts = _ts(r, n)
            idx = sorted(r.sample(range(n), max(3, n // 150)))
            sigs = [(i, _sig(r, prices, i, 1 if r.random() < 0.5 else -1)) for i in idx]
            mg = r.choice((te.Management(), te.Management(be_after_ticks=r.randint(3, 20)), te.Management(trail_ticks=r.randint(3, 15)),
                           te.Management(be_after_r=1.0, cost_be=True)))
            c = cfg(slippage_ticks=r.choice((1, 2)), latency_ms=r.choice((50, 100, 250)), management=mg,
                    last_entry_ts=r.choice((None, ts[int(n * 0.7)])))
            a = fx.run_signals("d", prices, ts, sigs, RiskManager(dict(RISK), TV), c, module="m")
            b = ex.run_signals_v2("d", prices, ts, [(ts[i], i, s) for i, s in sigs], RiskManager(dict(RISK), TV), c, module="m")
            total += len(a)
            self.assertEqual([_strip(x) for x in a], [_strip(x) for x in b], seed)
        self.assertGreater(total, 300)


class DecisionTimeTests(unittest.TestCase):
    def test_fill_strictly_after_decision_even_with_zero_latency(self):
        for seed in range(40):
            r = random.Random(1000 + seed)
            n = 4000
            prices = walk(n, seed)
            ts = _ts(r, n, choices=(0, 0, 0, 1, 2, 5))          # viele Trades je Millisekunde
            lat = r.choice((0, 0, 20, 100))
            c = cfg(latency_ms=lat)
            for _ in range(15):
                k = r.randrange(n - 50)
                t_dec = ts[k] + (r.choice((0, 0, MS // 2)))
                s = 1 if r.random() < 0.5 else -1
                out = ex.run_signals_v2("d", prices, ts, [(t_dec, _sig(r, prices, k, s))], RiskManager(dict(RISK), TV), c, "m")
                for tr in out:
                    self.assertGreater(tr.entry_ts, t_dec)
                    self.assertGreaterEqual(tr.entry_ts, t_dec + lat * MS)
                    self.assertLessEqual(ts[tr.signal_idx], t_dec)
                    self.assertTrue(tr.signal_idx == len(ts) - 1 or ts[tr.signal_idx + 1] > t_dec)

    def test_never_earlier_than_pattern_a(self):
        """Muster A: fastexec nimmt den letzten Trade vor t_dec und misst die Latenz ab dessen Zeit -> nie spaeter als v2."""
        later = 0
        for seed in range(200):
            r = random.Random(5000 + seed)
            n = 3000
            prices = walk(n, seed)
            ts = _ts(r, n)
            k = r.randrange(10, n - 100)
            t_dec = ts[k] + r.randint(1, 900) * MS                # Entscheidung nach dem letzten Trade (Uhr, Fremdmarkt)
            i_ref = ex.ref_index(ts, t_dec)
            s = 1 if r.random() < 0.5 else -1
            sig = _sig(random.Random(seed), prices, i_ref, s)
            c = cfg(latency_ms=100)
            a = fx.run_signals("d", prices, ts, [(i_ref, sig)], RiskManager(dict(RISK), TV), c, module="m")
            b = ex.run_signals_v2("d", prices, ts, [(t_dec, sig)], RiskManager(dict(RISK), TV), c, module="m")
            if a and b:
                self.assertGreaterEqual(b[0].entry_idx, a[0].entry_idx)
                later += b[0].entry_idx > a[0].entry_idx
        self.assertGreater(later, 20)

    def test_explicit_reference_after_decision_is_rejected(self):
        ts = [0, 10 * MS, 20 * MS, 30 * MS]
        prices = [100, 101, 102, 103]
        sig = te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=5))
        with self.assertRaises(ValueError):
            ex.run_signals_v2("d", prices, ts, [(15 * MS, 2, sig)], RiskManager(dict(RISK), TV), cfg(), "m")


class ExitLatencyTests(unittest.TestCase):
    def _flat_path(self, n=400, step_ms=10):
        return [100000] * n, [k * step_ms * MS for k in range(n)]

    def test_time_exit_waits_for_latency(self):
        prices, ts = self._flat_path()
        sig = te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=20), max_hold_ms=100)
        out = ex.run_signals_v2("d", prices, ts, [(ts[10], sig)], RiskManager(dict(RISK), TV), cfg(latency_ms=50), "m")
        self.assertEqual(len(out), 1)
        tr = out[0]
        self.assertEqual(tr.entry_ts, ts[10] + 50 * MS)
        self.assertEqual(tr.reason, "time_exit")
        self.assertEqual(tr.exit_ts, tr.entry_ts + 100 * MS + 50 * MS)
        a = fx.run_signals("d", prices, ts, [(10, sig)], RiskManager(dict(RISK), TV), cfg(latency_ms=50), module="m")
        self.assertEqual(a[0].exit_ts, a[0].entry_ts + 100 * MS)          # alter Pfad ohne Latenz beim Zeitausstieg

    def test_flat_exit_waits_for_latency(self):
        prices, ts = self._flat_path()
        flat = ts[200] + 3 * MS
        sig = te.Signal(-1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=20))
        out = ex.run_signals_v2("d", prices, ts, [(ts[10], sig)], RiskManager(dict(RISK), TV), cfg(latency_ms=100, flat_ts=flat), "m")
        self.assertEqual(out[0].reason, "flat_time")
        self.assertGreaterEqual(out[0].exit_ts, flat + 100 * MS)
        self.assertLess(ts[ts.index(out[0].exit_ts) - 1], flat + 100 * MS)

    def test_entry_cancelled_when_fill_not_before_flat(self):
        prices, ts = self._flat_path()
        flat = ts[100]
        sig = te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=20))
        log = []
        out = ex.run_signals_v2("d", prices, ts, [(ts[99] + 5 * MS, sig)], RiskManager(dict(RISK), TV),
                                cfg(latency_ms=100, flat_ts=flat), "m", decision_log=log)
        self.assertEqual(out, [])
        self.assertTrue(any(e[1] == "cancel" and e[3] == "Flat-Zeit" for e in log))


class PositionRuleTests(unittest.TestCase):
    def test_signal_during_open_position_is_ignored(self):
        prices = [100000] * 50 + [100000 - 30] * 50 + [100000] * 100
        ts = [k * 10 * MS for k in range(len(prices))]
        s1 = te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=10))
        s2 = te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=10))
        log = []
        out = ex.run_signals_v2("d", prices, ts, [(ts[5], s1), (ts[20], s2), (ts[120], s2)], RiskManager(dict(RISK), TV),
                                cfg(latency_ms=10), "m", decision_log=log)
        self.assertEqual(len(out), 2)
        self.assertEqual(out[0].reason, "stop")
        self.assertTrue(any(e[1] == "ignored" for e in log))
        self.assertGreater(out[1].entry_ts, ts[120])


if __name__ == "__main__":
    unittest.main()
