"""Tests Studie 37 (synthetische Ticks, keine Marktdaten): erste 5-min-Kerze, Seite, Stop am Extrem, Ziel 10R, Glattstellung,
Doji, Abstandsgrenze, Kosten."""
import os
import sys
import unittest

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study14 as s14  # noqa: E402
import study37 as s37  # noqa: E402

DAY = "2022-03-15"
NS = b6.NS


def ts(h, m, sec=0.0):
    return b6.et_ns(DAY, h, m) + int(sec * NS)


def ticks(rows):
    rows = sorted(rows)
    t = np.array([r[0] for r in rows], np.int64); p = np.array([r[1] for r in rows], np.int64)
    return s12.Ticks(DAY, t, p, np.ones(len(t), np.int64), np.ones(len(t), np.int8))


def or_rows(o=1000, path=(1002, 998, 1005, 1004)):
    """Erste Kerze: Eroeffnung o, dann Pfad; Schluss = letzter Wert vor 09:35."""
    rows = [(ts(9, 30, 0), o)]
    for k, p in enumerate(path):
        rows.append((ts(9, 30, 30 + 60 * k), p))
    return rows


class OpeningRange(unittest.TestCase):
    def test_range_and_decision_index(self):
        rows = or_rows() + [(ts(9, 35, 0), 1004), (ts(9, 35, 1), 1005)]
        T = ticks(rows)
        orr = s37.opening_range(T, DAY)
        self.assertEqual((orr["o"], orr["c"], orr["h"], orr["l"]), (1000, 1004, 1005, 998))
        self.assertEqual(int(T.t[orr["k"]]), ts(9, 35, 0))                   # erster Trade ab 09:35:00

    def test_cand_long_stop_at_low(self):
        old = s14.DIST_MAX
        try:
            s14.DIST_MAX = s37.DIST_MAX
            T = ticks(or_rows() + [(ts(9, 35, 0), 1004)])
            c = s37.orb_cand(T, s37.opening_range(T, DAY))
            self.assertEqual((c["side"], c["sp"], c["st"], c["d"], c["ex"]), (1, 998, 0, 6, "R10"))
            Ts = ticks(or_rows(path=(1002, 1006, 995, 997)) + [(ts(9, 35, 0), 997)])
            cs = s37.orb_cand(Ts, s37.opening_range(Ts, DAY))
            self.assertEqual((cs["side"], cs["sp"], cs["d"]), (-1, 1006, 9))
            Td = ticks(or_rows(path=(1002, 998, 1000)) + [(ts(9, 35, 0), 1000)])
            self.assertIsNone(s37.orb_cand(Td, s37.opening_range(Td, DAY)))  # Doji
            Tw = ticks(or_rows(path=(1500, 590, 1004)) + [(ts(9, 35, 0), 1004)])
            self.assertIsNone(s37.orb_cand(Tw, s37.opening_range(Tw, DAY)))  # Abstand 414 > 400
        finally:
            s14.DIST_MAX = old

    def test_engine_target_10r_and_flat(self):
        old = s14.DIST_MAX
        try:
            s14.DIST_MAX = s37.DIST_MAX
            rows = or_rows() + [(ts(9, 35, k), 1004 + k // 10) for k in range(0, 3000)]   # steigt langsam
            T = ticks(rows)
            c = s37.orb_cand(T, s37.opening_range(T, DAY))
            trs = s14.execute(T, [c], 1, 0.5, 0.5, b6.flat_ns(DAY), "S37")
            self.assertEqual(len(trs), 1)
            x = trs[0]
            self.assertEqual(x["side"], 1); self.assertAlmostEqual(x["fees"], 1.0)
            self.assertGreaterEqual(x["px"] - x["fill"], 9 * x["dist"])                        # Ziel 10R erreicht
            rows2 = or_rows() + [(ts(9, 35, k), 1004 + (k % 3)) for k in range(0, 23700, 2)]  # seitwaerts bis nach 15:59
            T2 = ticks(rows2)
            y = s14.execute(T2, [s37.orb_cand(T2, s37.opening_range(T2, DAY))], 1, 0.5, 0.5, b6.flat_ns(DAY), "S37")[0]
            self.assertGreaterEqual(y["exit_ts"], b6.flat_ns(DAY))                             # Glattstellung zum Schluss
        finally:
            s14.DIST_MAX = old

    def test_no_range_without_trades(self):
        T = ticks([(ts(9, 36, 0), 1000), (ts(9, 37, 0), 1001)])
        self.assertIsNone(s37.opening_range(T, DAY))


if __name__ == "__main__":
    unittest.main()
