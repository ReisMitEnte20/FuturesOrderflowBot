"""Tests DIAG34 (synthetische Ticks, keine Marktdaten): Fill-Uhr ab ES-Entscheid + Latenz, Grenzfaelle, Gleichwertigkeit
der korrigierten Kopie mit dem eingefrorenen Pfad, Schleifenleser, Abbrueche (Negativtests)."""
import os
import sys
import unittest

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import batch1m as b6  # noqa: E402
import diag34_latency as d34  # noqa: E402
import study12 as s12  # noqa: E402
import study14 as s14  # noqa: E402

DAY = "2022-03-15"
MS = 1_000_000
BASE = b6.et_ns(DAY, 10, 0)
LAT = d34.lat_ns()
TV, FEE = 0.5, 0.5
FLAT = b6.et_ns(DAY, 15, 59)


def ticks(ms_prices):
    """[(ms ab BASE, Preis in Ticks)] -> s12.Ticks."""
    t = np.array([BASE + int(m * MS) for m, _ in ms_prices], np.int64)
    p = np.array([q for _, q in ms_prices], np.int64)
    return s12.Ticks(DAY, t, p, np.ones(len(t), np.int64), np.ones(len(t), np.int64))


def short_cand(T, k, j=0):
    """Short-Kandidat am Index k: Stop 4 Ticks ueber dem Extrem (ref + 2) -> Abstand 6 Ticks, Ziel 2R (study14)."""
    c = s14.cand(k, -1, "R2", stop_px=int(T.p[k]) + 2, stop_ticks=4, ref=int(T.p[k]))
    c["j"] = j
    return c


def run(T, cands, setups, flat=FLAT, corrected=True):
    dec = d34.dec_map(cands, setups, T.t) if corrected else None
    return d34.execute(T, cands, TV, FEE, flat, dec)


def entry_ms(tr):
    return (tr["entry_ts"] - BASE) / MS


class FillClock(unittest.TestCase):
    def test_example_0_105_183_with_es_at_80(self):
        T = ticks([(0, 100), (105, 100), (183, 100), (400, 99)])
        su = [{"t": BASE + 80 * MS}]
        k = d34.decision_index(T.t, su[0]["t"])
        self.assertEqual(k, 0)                                            # Referenz bleibt der Print bei 0 ms
        self.assertEqual(d34.fill_index_old(T.t, k, LAT), 1)              # alt: 105 ms, nur 25 ms nach dem ES-Entscheid
        self.assertEqual(d34.fill_index_new(T.t, k, su[0]["t"], LAT), 2)  # neu: 183 ms = erster Print ab 80 + 100
        old = run(T, [short_cand(T, k)], su, corrected=False)
        new = run(T, [short_cand(T, k)], su)
        self.assertEqual([entry_ms(x) for x in old], [105.0])
        self.assertEqual([entry_ms(x) for x in new], [183.0])
        self.assertEqual(new[0]["T"], BASE)                               # Referenzzeit unveraendert (kein Rueckdatieren)

    def test_same_timestamp_print_stays_reference(self):
        T = ticks([(0, 100), (80, 100), (150, 100), (180, 100), (400, 99)])
        su = [{"t": BASE + 80 * MS}]
        k = d34.decision_index(T.t, su[0]["t"])
        self.assertEqual(k, 1)
        new = run(T, [short_cand(T, k)], su); old = run(T, [short_cand(T, k)], su, corrected=False)
        self.assertEqual([entry_ms(x) for x in new], [180.0])
        self.assertEqual([entry_ms(x) for x in old], [180.0])             # gleiche Uhr -> keine Aenderung

    def test_no_print_after_allowed_time_means_no_fill(self):
        T = ticks([(0, 100), (105, 100)])
        su = [{"t": BASE + 80 * MS}]
        self.assertEqual(len(run(T, [short_cand(T, 0)], su, corrected=False)), 1)   # alt fuellt bei 105 ms
        self.assertEqual(run(T, [short_cand(T, 0)], su), [])                         # neu: kein zulaessiger Print

    def test_exact_boundary_print_is_allowed(self):
        T = ticks([(0, 100), (150, 100), (180, 100), (400, 99)])
        su = [{"t": BASE + 80 * MS}]
        self.assertEqual([entry_ms(x) for x in run(T, [short_cand(T, 0)], su)], [180.0])
        self.assertEqual([entry_ms(x) for x in run(T, [short_cand(T, 0)], su, corrected=False)], [150.0])

    def test_several_es_signals_on_one_index_first_counts(self):
        T = ticks([(0, 100), (105, 100), (183, 100), (400, 99)])
        su = [{"t": BASE + 50 * MS}, {"t": BASE + 80 * MS}]
        cs = [short_cand(T, 0, 0), short_cand(T, 0, 1)]
        self.assertEqual(d34.dec_map(cs, su, T.t), {0: BASE + 50 * MS})
        new = run(T, cs, su)
        self.assertEqual([entry_ms(x) for x in new], [183.0])             # erster Print ab 50 + 100 ms
        self.assertEqual(len(new), 1)

    def test_position_lock_blocks_second_signal_in_both(self):
        T = ticks([(0, 100), (105, 100), (183, 100), (300, 100), (420, 100), (600, 100)])
        su = [{"t": BASE + 80 * MS}, {"t": BASE + 320 * MS}]
        cs = [short_cand(T, 0, 0), short_cand(T, 3, 1)]
        self.assertEqual(len(run(T, cs, su)), 1)
        self.assertEqual(len(run(T, cs, su, corrected=False)), 1)

    def test_flat_time_between_old_and_new_fill(self):
        T = ticks([(0, 100), (105, 100), (183, 100), (400, 99)])
        su = [{"t": BASE + 80 * MS}]
        flat = BASE + 150 * MS
        self.assertEqual(len(run(T, [short_cand(T, 0)], su, flat=flat, corrected=False)), 1)
        self.assertEqual(run(T, [short_cand(T, 0)], su, flat=flat), [])   # neu: Flat-Zeit vor dem fruehesten Fill

    def test_gap_fills_at_next_print_in_both(self):
        T = ticks([(0, 100), (5000, 98), (5200, 97)])
        su = [{"t": BASE + 80 * MS}]
        self.assertEqual([entry_ms(x) for x in run(T, [short_cand(T, 0)], su)], [5000.0])
        self.assertEqual([entry_ms(x) for x in run(T, [short_cand(T, 0)], su, corrected=False)], [5000.0])


class Equivalence(unittest.TestCase):
    def test_copy_without_decision_times_equals_frozen_path(self):
        rng = np.random.default_rng(7)
        ms = np.cumsum(rng.integers(1, 400, size=600)); px = 1000 + np.cumsum(rng.integers(-2, 3, size=600))
        T = ticks(list(zip(ms.tolist(), px.tolist())))
        cs = [short_cand(T, k, n) for n, k in enumerate(range(5, 590, 37))]
        cs = [c for c in cs if c is not None]
        frozen = d34.execute(T, cs, TV, FEE, FLAT, None)
        copy = d34.execute(T, cs, TV, FEE, FLAT, {})
        self.assertTrue(len(frozen) > 0)
        self.assertEqual(len(frozen), len(copy))
        self.assertTrue(all(d34.same_trade(a, b) for a, b in zip(frozen, copy)))

    def test_sequential_reader_agrees_with_both_rules(self):
        rng = np.random.default_rng(11)
        t = np.sort(rng.integers(0, 10_000, size=400)).astype(np.int64) * MS
        for _ in range(500):
            k = int(rng.integers(0, len(t) - 1))
            dec = int(t[k]) + int(rng.integers(0, max(1, int(t[k + 1] - t[k]))))
            self.assertEqual(d34.fill_index_old(t, k, LAT), d34.fill_index_seq(t, k, int(t[k]) + LAT))
            self.assertEqual(d34.fill_index_new(t, k, dec, LAT), d34.fill_index_seq(t, k, max(int(t[k]), dec) + LAT))

    def test_frozen_module_is_restored_after_corrected_call(self):
        import fastexec as fx
        before = fx.run_signals
        T = ticks([(0, 100), (105, 100), (183, 100), (400, 99)])
        run(T, [short_cand(T, 0)], [{"t": BASE + 80 * MS}])
        self.assertIs(fx.run_signals, before)


class Aborts(unittest.TestCase):
    def test_day_outside_dev(self):
        with self.assertRaises(RuntimeError):
            d34.guard_day("2024-07-01")
        with self.assertRaises(RuntimeError):
            d34.guard_day("2020-12-31")
        d34.guard_day("2021-01-04")

    def test_other_exit(self):
        with self.assertRaises(RuntimeError):
            d34.guard_ex("R1")

    def test_pattern_missing_or_twice(self):
        with self.assertRaises(RuntimeError):
            d34.transform("def run_signals():\n    pass\n")
        with self.assertRaises(RuntimeError):
            d34.transform(d34.OLD_LINE + "\n" + d34.OLD_LINE + "\n")
        self.assertIn(d34.NEW_LINE, d34.transform("x\n" + d34.OLD_LINE + "\n"))

    def test_decision_time_must_fit_index(self):
        T = ticks([(0, 100), (105, 100), (183, 100)])
        with self.assertRaises(ValueError):
            d34.check_dec(T.t, 1, BASE + 80 * MS)          # vor t[1]
        with self.assertRaises(ValueError):
            d34.check_dec(T.t, 0, BASE + 105 * MS)         # gehoert schon zu Index 1
        d34.check_dec(T.t, 0, BASE + 104 * MS)


if __name__ == "__main__":
    unittest.main()
