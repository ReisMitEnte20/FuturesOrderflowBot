"""Kausalitaet des PULSE-Signal-Durchlaufs. Start: python -m unittest test_pulse_signals"""
import json
import os
import random
import sys
import unittest
from datetime import date, timedelta

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import pulse_signals as ps  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
with open(os.path.join(HERE, "pulse_global_v1.json"), encoding="utf-8") as _f:
    SPEC = json.load(_f)


def synth_day(day: str, seed: int, n: int = 150000, start_px: int = 60000, absorb: bool = False):
    """Zufallspfad mit Trendphasen, Volumenschueben und Aggressor-Clustern ueber die ganze Session."""
    r = random.Random(seed)
    tm = ps.day_times(day)
    t0 = tm["start"]; span = tm["rth_end"] - t0 + 60 * 60 * ps.NS
    gaps = sorted(r.randint(0, span) for _ in range(n))
    p = [start_px]; drift = 0
    for i in range(1, n):
        if i % 1500 == 0:
            drift = r.choice((-1, -1, 0, 1, 1))
        p.append(p[-1] + r.choice((-3, -2, -1, -1, 0, 0, 1, 1, 2, 3)) + (drift if r.random() < 0.4 else 0)
                 + (1 if p[-1] < start_px - 400 else -1 if p[-1] > start_px + 400 else 0))
    sd = [1]
    for i in range(1, n):                                    # Aggressor treibt den Preis (meist gleiche Richtung)
        mv = p[i] - p[i - 1]
        sd.append((1 if mv > 0 else -1) if mv != 0 and r.random() < 0.8 else r.choice((-1, 1)))
    v = [r.choice((1, 1, 1, 2, 3, 5, 10, 25)) for _ in range(n)]
    i = 2500 if absorb else n                                # Absorptionsphasen: Gegen-Aggression ohne Fortschritt
    while i + 400 < n:
        d = r.choice((-1, 1)); base = p[i]
        for j in range(i, i + 160):
            p[j] = base + r.choice((0, 0, 0, d)); sd[j] = -d; v[j] = r.choice((5, 10, 20))
        for j in range(i + 160, i + 400):
            p[j] = p[j - 1] + r.choice((0, d, d, 2 * d, -d)); sd[j] = d if r.random() < 0.8 else -d
        off = p[i + 399] - p[i + 400]
        for j in range(i + 400, n):
            p[j] += off
        i += r.randint(2500, 5000)
    ts = [t0 + g for g in gaps]
    for i in range(1, n):                                    # gleiche Zeitstempel in Clustern
        if r.random() < 0.2:
            ts[i] = ts[i - 1]
    return p, v, sd, ts


def days(k: int, first: str = "2021-03-01"):
    d = date.fromisoformat(first); out = []
    while len(out) < k:
        if d.weekday() < 5:
            out.append(d.isoformat())
        d += timedelta(days=1)
    return out


class PulseSignalPrefixTests(unittest.TestCase):
    ABSORB = False

    @classmethod
    def setUpClass(cls):
        cls.hist = ps.History()
        ds = days(13)
        for i, d in enumerate(ds[:-1]):
            p, v, sd, ts = synth_day(d, i)
            _, today = ps.process_day(d, p, v, sd, ts, cls.hist, SPEC)
            ps.update_history(cls.hist, d, p, v, sd, ts, today)
        cls.day = ds[-1]
        cls.data = synth_day(cls.day, 99, absorb=cls.ABSORB)

    def run_prefix(self, k):
        import copy
        p, v, sd, ts = self.data
        out, _ = ps.process_day(self.day, p[:k], v[:k], sd[:k], ts[:k], copy.deepcopy(self.hist), SPEC)
        return out

    @staticmethod
    def key(out, k):
        return {name: [(i, s.side, s.stop, s.target, s.max_hold_ms, s.tag, json.dumps(s.meta, sort_keys=True, default=str))
                       for i, s in lst if i < k] for name, lst in out.items()}

    def test_signals_equal_on_prefixes(self):
        n = len(self.data[0])
        full = self.run_prefix(n)
        counts = {k: len(v) for k, v in full.items()}
        active = [k for k, c in counts.items() if c > 0]
        self.assertGreaterEqual(len(active), 8 if self.ABSORB else 10, counts)       # die meisten Module muessen ueberhaupt Signale liefern
        r = random.Random(3)
        cuts = sorted(r.sample(range(2000, n), 12))
        if self.ABSORB:                                        # Absorptions-Proxy (A1) muss ausgeloest werden
            self.assertTrue(counts["ABSORB/A1"] > 0, counts)
        else:
            self.assertTrue(counts["RETEST/T1D3"] + counts["RETEST/T2D3"] > 0
                            and counts["RETEST/T1D4"] + counts["RETEST/T2D4"] > 0, counts)
        for name in active:
            cuts += [full[name][0][0] + 1, full[name][-1][0] + 1]
        for k in cuts:
            self.assertEqual(self.key(self.run_prefix(k), k), self.key(full, k), k)


class PulseSignalFuturePerturbationTests(PulseSignalPrefixTests):
    """v0.1 §1.3: alle Trades nach dem Schnitt drastisch veraendert -> Signale davor bitgleich."""

    def run_mut(self, k, seed):
        import copy
        p, v, sd, ts = (list(x) for x in self.data)
        r = random.Random(seed)
        shift = r.choice((-400, 400))
        for i in range(k, len(p)):
            p[i] = p[i] + shift + r.randint(-30, 30)
            v[i] = v[i] * 50 + r.randint(0, 500)
            sd[i] = -sd[i]
        out, _ = ps.process_day(self.day, p, v, sd, ts, copy.deepcopy(self.hist), SPEC)
        return out

    def test_signals_equal_on_prefixes(self):           # ersetzt den geerbten Test
        pass

    def test_future_changes_do_not_change_past_signals(self):
        n = len(self.data[0])
        full = self.run_prefix(n)
        r = random.Random(7)
        cuts = sorted(r.sample(range(5000, n), 10))
        for name, lst in full.items():
            if lst:
                cuts.append(lst[len(lst) // 2][0] + 1)
        for j, k in enumerate(cuts):
            self.assertEqual(self.key(self.run_mut(k, j), k), self.key(full, k), k)


class PulseSignalAbsorbPrefixTests(PulseSignalPrefixTests):
    ABSORB = True


class PulseSignalAbsorbPerturbationTests(PulseSignalFuturePerturbationTests):
    ABSORB = True


if __name__ == "__main__":
    unittest.main()
