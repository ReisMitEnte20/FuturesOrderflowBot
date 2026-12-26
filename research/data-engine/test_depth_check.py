"""Offline-Tests fuer depth_check.py, depth_replay_eval.py und depth_testfiles.py (fob-depth-1).
Nur synthetische Dateien aus API-foermigen Ereignissen und die Golden-Dateien des C#-Schreibers. Keine Marktdaten, keine ATAS-Aktion.

    python -I test_depth_check.py
"""
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import depth_check as dc  # noqa: E402
import depth_reader as dr  # noqa: E402
import depth_replay_eval as rev  # noqa: E402
import depth_testfiles as tf  # noqa: E402
from depth_testfiles import ASK, BID, BUY, MS, SEC, SELL, TRADE, Arg  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
GOLDEN = os.path.join(HERE, "..", "atas-depth-recorder", "testdata")
R0 = tf.ticks("2026-12-28T15:00:00Z")                 # PC-Zeit (recv)
A_DEV = tf.ticks("2023-03-15T14:30:00Z")              # Marktzeit eines DEV-Tages, 10:30 ET
DEV_DAY = "2023-03-15"
BOOK = ([(100.00, 5), (99.75, 7), (99.50, 2)], [(100.25, 4), (100.50, 9), (100.75, 3)])
UPD, UPD_END = 2 << 1, (2 << 1) | 0x10               # DEPTH-Flags Bid/update ohne bzw. mit Paket-Ende


def lv(t, bids, asks):
    return [Arg(BID, p, v, t) for p, v in bids] + [Arg(ASK, p, v, t) for p, v in asks]


def write_good(path, mode="live", r=R0, a=None, compress=False, **kw):
    """Konsistente kleine Datei: Start, 3 Pakete, Trade, Heartbeat, periodischer Snapshot vor dem naechsten Paket."""
    a = r - MS if a is None else a
    rec = tf.ApiRecorder(path, mode=mode, compress=compress, **kw)
    rec.gap(r, 1)
    rec.snapshot(r, a, lv(a, *BOOK), reason=1)
    rec.depths(r + 1 * MS, [Arg(BID, 100.00, 8, a + 1 * MS), Arg(ASK, 100.25, 0, a + 1 * MS)])
    rec.trades(r + 2 * MS, [Arg(TRADE, 100.50, 3, a + 2 * MS, BUY)])
    rec.depths(r + 2 * MS, [Arg(ASK, 100.50, 6, a + 2 * MS)])
    rec.depths(r + 3 * MS, [Arg(BID, 100.25, 2, a + 3 * MS)])
    rec.flush()
    rec.heartbeat(r + 5 * SEC, a + 5 * SEC)
    now = [(100.25, 2), (100.00, 8), (99.75, 7), (99.50, 2)], [(100.50, 6), (100.75, 3)]
    rec.depths(r + 6 * SEC, [Arg(BID, 99.75, 9, a + 6 * SEC)], snapshot=lv(a + 6 * SEC, *now))
    rec.trades(r + 7 * SEC, [Arg(TRADE, 100.25, 1, a + 7 * SEC, SELL)])
    rec.close()
    return path


def start(path, mode="live", a=None, levels=BOOK):
    a = R0 - MS if a is None else a
    rec = tf.ApiRecorder(path, mode=mode)
    rec.gap(R0, 1)
    rec.snapshot(R0, a, lv(a, *levels), reason=1)
    return rec, a


class Base(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp(prefix="depthcheck_")

    def tearDown(self):
        shutil.rmtree(self.dir, ignore_errors=True)

    def p(self, *parts):
        path = os.path.join(self.dir, *parts)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        return path

    def assertReason(self, rep, level, text):
        self.assertTrue(any(text in x for x in rep["reasons"][level]), f"{text!r} fehlt in {rep['reasons'][level]}")


class ApiRecorderTests(Base):
    def test_api_events_are_written_with_recorder_semantics(self):
        rec, a = start(self.p("f.fobdepth"))
        rec.depths(R0 + MS, [Arg(BID, 99.25, 1, a), Arg(BID, 100.00, 6, a), Arg(BID, 99.75, 7, a), Arg(ASK, 100.25, 0, a),
                             Arg(ASK, 101.00, 0, a)])
        rec.close()
        evs = [e for e in dr.DepthReader(self.p("f.fobdepth")).events() if e.kind == "depth"]
        self.assertEqual([e.change for e in evs], ["add", "update", "same", "delete", "delete_unknown"])
        self.assertEqual([e.batch_end for e in evs], [False] * 4 + [True])
        self.assertEqual(len({e.recv for e in evs}), 1)                       # ein Paket = eine recv

    def test_snapshot_stands_before_the_changes_of_its_packet(self):
        rec, a = start(self.p("f.fobdepth"))
        rec.depths(R0 + SEC, [Arg(BID, 100.00, 9, a + SEC)], snapshot=lv(a + SEC, *BOOK))
        rec.close()
        kinds = [e.kind for e in dr.DepthReader(self.p("f.fobdepth")).events()]
        self.assertEqual(kinds[-2:], ["snapshot", "depth"])


class CheckerTests(Base):
    def test_good_live_file_is_evaluable_and_real(self):
        rep = dc.check(write_good(self.p("MNQH7", "f.fobdepth")))
        self.assertEqual(rep["level"], "auswertbar", rep["reasons"])
        self.assertTrue(rep["real"])
        self.assertEqual(rep["reconstruction"]["matched"], 1)
        self.assertEqual(rep["heartbeats"], {"checked": 1, "mismatch": 0, "unchecked": 0})
        self.assertEqual(rep["snapshots"]["depthQuality"], "multi_level")

    def test_replay_or_unknown_mode_is_never_real_even_when_evaluable(self):
        for mode in ("replay", "unknown"):
            rep = dc.check(write_good(self.p(f"MNQH7_replay_{mode}", "x", "f.fobdepth"), mode=mode))
            self.assertEqual(rep["level"], "auswertbar", rep["reasons"])
            self.assertFalse(rep["real"])
            self.assertIn("nie real", rep["realReason"])

    def test_replay_file_outside_a_replay_folder_is_flagged(self):
        rep = dc.check(write_good(self.p("MNQH7", "f.fobdepth"), mode="replay"))
        self.assertFalse(rep["real"])
        self.assertTrue(any("_replay" in w for w in rep["warnings"]))

    def test_depth_before_the_first_snapshot_is_a_wrong_sequence(self):
        rec = tf.ApiRecorder(self.p("f.fobdepth"))
        rec.gap(R0, 1)
        rec.depths(R0 + MS, [Arg(BID, 100.00, 5, R0)])
        rec.snapshot(R0 + 2 * MS, R0 + MS, lv(R0 + MS, *BOOK), reason=1)
        rec.depths(R0 + 3 * MS, [Arg(BID, 100.00, 6, R0 + 2 * MS)])
        rec.close()
        rep = dc.check(self.p("f.fobdepth"))
        self.assertEqual(rep["sequence"]["filesWithoutLeadingSnapshot"], 1)
        self.assertEqual(rep["sequence"]["depthWithoutBook"], 1)
        self.assertEqual(rep["level"], "erkannt")
        self.assertReason(rep, "zeitlich_verwendbar", "Datei beginnt ohne Snapshot")

    def test_snapshot_inside_a_packet_is_a_wrong_sequence(self):
        rec, a = start(self.p("f.fobdepth"))
        rec.raw_event(1, UPD, R0 + MS, a + MS, 100.00, 6)
        rec.snapshot(R0 + MS, a + MS, lv(a + MS, *BOOK))
        rec.raw_event(1, UPD_END, R0 + MS, a + MS, 100.00, 7)
        rec.close()
        rep = dc.check(self.p("f.fobdepth"))
        self.assertEqual(rep["sequence"]["snapshotInsidePacket"], 1)
        self.assertEqual(rep["level"], "erkannt")

    def test_trade_inside_a_depth_packet_and_unclosed_packet_are_detected(self):
        rec, a = start(self.p("f.fobdepth"))
        rec.raw_event(1, UPD, R0 + MS, a + MS, 100.00, 6)
        rec.trades(R0 + MS, [Arg(TRADE, 100.25, 1, a + MS, BUY)])
        rec.raw_event(1, UPD_END, R0 + MS, a + MS, 100.00, 7)
        rec.raw_event(1, UPD, R0 + 2 * MS, a + 2 * MS, 99.75, 3)          # letztes Paket ohne Paket-Ende, Datei sauber zu
        rec.close()
        rep = dc.check(self.p("f.fobdepth"))
        self.assertEqual(rep["sequence"]["packetInterleaved"], 1)
        self.assertEqual(rep["sequence"]["packetUnclosed"], 1)
        self.assertEqual(rep["level"], "erkannt")

    def test_lost_packet_breaks_the_reconstruction(self):
        rec, a = start(self.p("f.fobdepth"))
        rec.depths(R0 + MS, [Arg(BID, 100.00, 8, a + MS)])
        # Paket "Ask 100,50 -> 1" fehlt in der Datei, steckt aber im naechsten Snapshot
        s2 = lv(a + 2 * SEC, [(100.00, 8), (99.75, 7), (99.50, 2)], [(100.25, 4), (100.50, 1), (100.75, 3)])
        rec.depths(R0 + 2 * SEC, [Arg(BID, 99.50, 3, a + 2 * SEC)], snapshot=s2)
        rec.close()
        rep = dc.check(self.p("f.fobdepth"))
        self.assertEqual(rep["reconstruction"]["mismatched"], 1)
        self.assertEqual(rep["level"], "zeitlich_verwendbar")
        self.assertReason(rep, "auswertbar", "fuehren nicht zum naechsten Snapshot")

    def test_snapshot_that_already_contains_its_packet_is_accepted(self):
        rec, a = start(self.p("f.fobdepth"))
        rec.depths(R0 + MS, [Arg(BID, 100.00, 8, a + MS)])
        s2 = lv(a + 2 * SEC, [(100.00, 8), (99.75, 7), (99.50, 3)], BOOK[1])  # enthaelt schon "Bid 99,50 -> 3"
        rec.depths(R0 + 2 * SEC, [Arg(BID, 99.50, 3, a + 2 * SEC)], snapshot=s2)
        rec.close()
        rep = dc.check(self.p("f.fobdepth"))
        self.assertEqual(rep["reconstruction"]["matchedAfterPacket"], 1)
        self.assertEqual(rep["reconstruction"]["mismatched"], 0)
        self.assertEqual(rep["level"], "auswertbar", rep["reasons"])

    def test_incomplete_snapshot_is_detected(self):
        rec, a = start(self.p("f.fobdepth"))
        rec.depths(R0 + MS, [Arg(BID, 100.00, 8, a + MS)])
        rec.flush()
        rec.bad_snapshot(R0 + SEC, a + SEC, BOOK[0], BOOK[1][:1], claim_bids=5)   # behauptet 5 Bid-Ebenen, liefert 3
        rec.flush()
        rec.depths(R0 + 2 * SEC, [Arg(BID, 100.00, 6, a + 2 * SEC)])
        rec.close()
        rep = dc.check(self.p("f.fobdepth"))
        self.assertEqual(rep["snapshots"]["incomplete"], 1)
        self.assertEqual(rep["corruptBlocks"], 1)
        self.assertEqual(rep["level"], "erkannt")
        self.assertReason(rep, "auswertbar", "unvollstaendige Snapshots")
        self.assertReason(rep, "zeitlich_verwendbar", "beschaedigte Bloecke")

    def test_snapshot_without_book_and_empty_snapshot_are_reported(self):
        rec, a = start(self.p("f.fobdepth"))
        rec.snapshot(R0 + SEC, a + SEC, [], unavailable=True)
        rec.depths(R0 + SEC + MS, [Arg(BID, 100.00, 6, a + SEC)])
        rec.snapshot(R0 + 2 * SEC, a + 2 * SEC, [])                        # leer, aber nicht als "kein Buch" gekennzeichnet
        rec.close()
        rep = dc.check(self.p("f.fobdepth"))
        self.assertEqual(rep["snapshots"]["withoutBook"], 1)
        self.assertEqual(rep["snapshots"]["empty"], 1)
        self.assertGreaterEqual(rep["sequence"]["depthWithoutBook"], 1)
        self.assertReason(rep, "auswertbar", "leere Snapshots")

    def test_backwards_clocks_and_missing_market_time_are_detected(self):
        rec, a = start(self.p("recv.fobdepth"))
        rec.depths(R0 + 10 * MS, [Arg(BID, 100.00, 6, a + 10 * MS)])
        rec.raw_event(1, UPD_END, R0 + 5 * MS, a + 11 * MS, 100.00, 7)    # recv laeuft rueckwaerts
        rec.close()
        rep = dc.check(self.p("recv.fobdepth"))
        self.assertEqual(rep["sequence"]["recvBackwards"], 1)
        self.assertEqual(rep["level"], "erkannt")
        rec, a = start(self.p("atas.fobdepth"))
        rec.trades(R0 + MS, [Arg(TRADE, 100.25, 1, a + 5 * MS, BUY)])
        rec.trades(R0 + 2 * MS, [Arg(TRADE, 100.25, 1, a + 2 * MS, BUY)])  # Marktzeit im Trade-Strom rueckwaerts
        rec.raw_event(1, UPD_END, R0 + 3 * MS, 0, 100.00, 7)               # Marktzeit fehlt
        rec.close()
        rep = dc.check(self.p("atas.fobdepth"))
        self.assertEqual(rep["clock"]["trade"]["backwards"], 1)
        self.assertEqual(rep["clock"]["depth"]["missing"], 1)
        self.assertReason(rep, "zeitlich_verwendbar", "ATAS-Zeit je Strom rueckwaerts")
        self.assertReason(rep, "zeitlich_verwendbar", "ATAS-Zeit fehlt")

    def test_truncated_file_is_read_up_to_the_last_complete_block(self):
        full = dc.check(write_good(self.p("a", "f.fobdepth")))
        path = write_good(self.p("b", "f.fobdepth.part"))
        tf.truncate(path, 7)
        rep = dc.check(path)
        self.assertEqual(rep["files"][0]["truncatedTail"], True)
        self.assertTrue(any("abgeschnittene" in w for w in rep["warnings"]))
        self.assertLess(rep["counts"]["depth"], full["counts"]["depth"])
        self.assertNotEqual(rep["level"], "auswertbar")                     # die pruefbare Strecke lag im abgeschnittenen Block
        head = write_good(self.p("c", "f.fobdepth"))
        tf.truncate(head, os.path.getsize(head) - 10)                       # nur noch 10 Bytes: Kopf unlesbar
        rep = dc.check(head)
        self.assertEqual(rep["level"], "unlesbar")
        self.assertEqual(len(rep["unreadable"]), 1)

    def test_unsorted_snapshot_is_detected(self):
        rec, a = start(self.p("f.fobdepth"))
        rec.bad_snapshot(R0 + SEC, a + SEC, [(99.75, 7), (100.00, 5)], BOOK[1])   # Bids aufsteigend statt absteigend
        rec.close()
        rep = dc.check(self.p("f.fobdepth"))
        self.assertEqual(rep["snapshots"]["unsorted"], 1)
        self.assertReason(rep, "auswertbar", "unsortierte Snapshots")

    def test_missing_side_is_detected(self):
        rec, a = start(self.p("f.fobdepth"), levels=(BOOK[0], []))
        rec.depths(R0 + MS, [Arg(BID, 100.00, 6, a + MS)])
        rec.close()
        rep = dc.check(self.p("f.fobdepth"))
        self.assertEqual(rep["snapshots"]["oneSided"], 1)
        self.assertReason(rep, "auswertbar", "einseitige Snapshots")
        self.assertNotEqual(rep["level"], "auswertbar")

    def test_single_level_book_is_insufficient_and_never_evaluable(self):
        path = self.p("MNQH3_replay", "d", "f.fobdepth")
        tf.write_session(path, recv0=R0, atas0=A_DEV, minutes=3, speed=10, levels=1, mode="replay", snapshot_min=0.05)
        rep = dc.check(path)
        self.assertEqual(rep["snapshots"]["depthQuality"], "insufficient")
        self.assertEqual(rep["level"], "zeitlich_verwendbar")
        self.assertReason(rep, "auswertbar", "hoechstens 1 Ebene je Seite")
        self.assertFalse(rep["real"])

    def test_crossed_books_and_negative_volume_are_detected(self):
        rec, a = start(self.p("f.fobdepth"), levels=([(100.25, 5)], [(100.25, 4), (100.50, 2)]))
        rec.close()
        self.assertEqual(dc.check(self.p("f.fobdepth"))["snapshots"]["crossed"], 1)
        rec, a = start(self.p("g.fobdepth"))
        rec.depths(R0 + MS, [Arg(BID, 100.50, 1, a + MS)])                  # Bid ueber bestem Ask
        rec.raw_event(1, UPD_END, R0 + 2 * MS, a + 2 * MS, 99.75, -1)       # negative Menge
        rec.close()
        rep = dc.check(self.p("g.fobdepth"))
        self.assertEqual(rep["depth"]["crossedAfterBatch"], 2)
        self.assertEqual(rep["depth"]["negativeVolume"], 1)
        self.assertReason(rep, "auswertbar", "negative Mengen")

    def test_heartbeat_mismatch_is_a_warning_and_gap_since_after_recv_blocks_time_use(self):
        rec, a = start(self.p("f.fobdepth"))
        rec.depths(R0 + MS, [Arg(BID, 100.00, 6, a + MS)])
        rec.heartbeat(R0 + 5 * SEC, a + 5 * SEC, depth_count=99, trade_count=0)
        rec.gap(R0 + 6 * SEC, 2, since=R0 + 7 * SEC)
        rec.snapshot(R0 + 6 * SEC, a + 6 * SEC, lv(a + 6 * SEC, *BOOK), reason=3)
        rec.close()
        rep = dc.check(self.p("f.fobdepth"))
        self.assertTrue(any("Heartbeat" in w for w in rep["warnings"]))
        self.assertEqual(rep["gaps"]["sinceAfterRecv"], 1)
        self.assertEqual(rep["level"], "erkannt")

    def test_consistent_session_raw_and_deflate(self):
        a = dc.check(tf.write_session(self.p("a", "f.fobdepth"), recv0=R0, atas0=R0 - MS, minutes=11) and self.p("a", "f.fobdepth"))
        tf.write_session(self.p("b", "f.fobdepth"), recv0=R0, atas0=R0 - MS, minutes=11, compress=True)
        b = dc.check(self.p("b", "f.fobdepth"))
        self.assertEqual(a["level"], "auswertbar", a["reasons"])
        self.assertTrue(a["real"])
        self.assertGreaterEqual(a["reconstruction"]["checked"], 2)
        self.assertEqual(a["heartbeats"]["mismatch"], 0)
        self.assertEqual(a["counts"], b["counts"])
        self.assertEqual(a["reconstruction"], b["reconstruction"])

    def test_golden_files_from_the_csharp_writer(self):
        reps = [dc.check(os.path.join(GOLDEN, f"golden-v1-{c}.fobdepth")) for c in ("raw", "deflate")]
        for rep in reps:
            self.assertEqual(rep["reasons"]["zeitlich_verwendbar"], [])
            self.assertEqual(rep["level"], "zeitlich_verwendbar")            # nur 2 Snapshots mit Luecke dazwischen
            self.assertReason(rep, "auswertbar", "keine pruefbare Strecke")
            self.assertEqual(rep["heartbeats"]["mismatch"], 0)
        self.assertEqual(reps[0]["counts"], reps[1]["counts"])

    def test_mixed_live_and_replay_files_are_refused(self):
        write_good(self.p("m", "a.fobdepth"))
        write_good(self.p("m", "b.fobdepth"), mode="replay")
        with self.assertRaises(ValueError):
            dc.check(self.p("m", "a.fobdepth").rsplit(os.sep, 1)[0])

    def test_report_contains_no_prices(self):
        path = self.p("MNQH7", "f.fobdepth")
        tf.write_session(path, recv0=R0, atas0=R0 - MS, minutes=2, best_bid=13579.25)
        s = json.dumps(dc.check(path))
        self.assertNotIn("13579", s)
        self.assertNotIn("1357925", s)

    def test_cli_runs_isolated(self):
        path = write_good(self.p("MNQH7", "f.fobdepth"))
        out = subprocess.run([sys.executable, "-I", os.path.join(HERE, "depth_check.py"), path], capture_output=True, text=True)
        self.assertEqual(out.returncode, 0, out.stderr)
        self.assertEqual(json.loads(out.stdout)["level"], "auswertbar")

    def test_demo_set_is_created_and_checked(self):
        made = tf.make_demo_set(os.path.join(self.dir, "demo"))
        self.assertEqual(len(made), 4)
        levels = {os.path.basename(p): dc.check(p) for p in made}
        self.assertTrue(levels["MNQH7_live_gut.fobdepth"]["real"])
        self.assertFalse(levels["MNQH3_replay_10x.fobdepth"]["real"])
        self.assertEqual(levels["MNQH3_replay_1ebene.fobdepth"]["snapshots"]["depthQuality"], "insufficient")
        self.assertTrue(levels["MNQH7_abgeschnitten.fobdepth.part"]["files"][0]["truncatedTail"])


class ReplayEvalTests(Base):
    def session(self, sub="MNQH3_replay", atas0=A_DEV, **kw):
        path = self.p(sub, "d", "f.fobdepth")
        args = {"recv0": R0, "atas0": atas0, "minutes": 12, "speed": 10, "mode": "replay", "contract": "MNQH3", "snapshot_min": 0.1}
        args.update(kw)
        tf.write_session(path, **args)
        return path

    def test_clock_helpers(self):
        self.assertEqual(rev.et_offset_hours(dr.ticks_to_datetime(tf.ticks("2023-03-12T06:59:59Z"))), -5)
        self.assertEqual(rev.et_offset_hours(dr.ticks_to_datetime(tf.ticks("2023-03-12T07:00:00Z"))), -4)
        self.assertEqual(rev.et_offset_hours(dr.ticks_to_datetime(tf.ticks("2023-11-05T05:59:59Z"))), -4)
        self.assertEqual(rev.et_offset_hours(dr.ticks_to_datetime(tf.ticks("2023-11-05T06:00:00Z"))), -5)
        self.assertEqual(rev.cme_trading_day(tf.ticks("2023-03-15T21:59:59Z")), "2023-03-15")   # 17:59:59 ET
        self.assertEqual(rev.cme_trading_day(tf.ticks("2023-03-15T22:00:00Z")), "2023-03-16")   # 18:00 ET -> naechster Tag

    def test_live_files_and_files_outside_replay_folders_are_refused(self):
        with self.assertRaisesRegex(rev.ReplayRefused, "Live-Datei"):
            rev.evaluate(write_good(self.p("MNQH7_replay", "f.fobdepth")), DEV_DAY)
        with self.assertRaisesRegex(rev.ReplayRefused, "_replay"):
            rev.evaluate(self.session(sub="MNQH3"), DEV_DAY)

    def test_market_time_outside_the_approved_day_stops_reading(self):
        with self.assertRaisesRegex(rev.ReplayRefused, "Handelstag 2023-03-15"):
            rev.evaluate(self.session(), "2023-03-16")

    def test_blocked_blocks_need_a_documented_qa_scope(self):
        path = self.session(atas0=tf.ticks("2026-11-03T15:00:00Z"))
        with self.assertRaisesRegex(rev.ReplayRefused, "CMP"):
            rev.evaluate(path, "2026-11-03")
        rep = rev.evaluate(path, "2026-11-03", qa_scope="technische QA, Entscheid des Nutzers")
        self.assertEqual(rep["block"], "CMP")
        self.assertFalse(rep["real"])

    def test_day_without_register_block_is_refused(self):
        path = self.session(atas0=tf.ticks("2026-12-12T15:00:00Z"))
        with self.assertRaisesRegex(rev.ReplayRefused, "Registerwaechter"):
            rev.evaluate(path, "2026-12-12", qa_scope="x")

    def test_ten_x_replay_window_speed_and_quality(self):
        rep = rev.evaluate(self.session(minutes=30), DEV_DAY)
        self.assertTrue(rep["window"]["stoppedAtLimit"])
        self.assertLessEqual(rep["window"]["marketMinutesRead"], 10.0)
        self.assertGreater(rep["window"]["marketMinutesRead"], 9.5)
        self.assertAlmostEqual(rep["speed"]["p50"], 10.0, delta=0.5)
        self.assertAlmostEqual(rep["speed"]["overall"], 10.0, delta=0.5)
        self.assertEqual(rep["speed"]["jumps"], 0)
        self.assertEqual(rep["quality"]["level"], "auswertbar", rep["quality"]["reasons"])
        self.assertFalse(rep["real"])
        self.assertFalse(rep["quality"]["real"])
        self.assertIn("nicht ableitbar", rep["latency"])
        self.assertLess(rep["files"]["bytesRead"], rep["files"]["bytes"])   # nur das Fenster gelesen, nicht die ganze Datei

    def test_replay_pause_and_market_gaps_are_separated(self):
        rep = rev.evaluate(self.session(sub="P_replay", pause=(3, 60)), DEV_DAY, window_minutes=None)
        self.assertEqual((rep["gaps"]["pause"], rep["gaps"]["marketGap"], rep["gaps"]["marketGapsByAtas"]), (1, 0, 0))
        rep = rev.evaluate(self.session(sub="M_replay", market_gap=(6, 600)), DEV_DAY, window_minutes=None)
        self.assertEqual((rep["gaps"]["marketGap"], rep["gaps"]["marketGapsByAtas"], rep["gaps"]["marketGapsFlaggedByRecorder"]),
                         (1, 1, 1))
        rep = rev.evaluate(self.session(sub="S_replay", market_gap=(6, 200)), DEV_DAY, window_minutes=None)
        self.assertEqual((rep["gaps"]["recorder"], rep["gaps"]["marketGapsByAtas"], rep["gaps"]["marketGapsFlaggedByRecorder"]),
                         (0, 1, 0))

    def test_playback_range_must_be_one_approved_day(self):
        with self.assertRaisesRegex(rev.ReplayRefused, "mehrere Handelstage"):
            rev.evaluate(self.session(sub="A_replay", playback=("2023-03-14T22:00:00Z", "2023-03-16T21:00:00Z")), DEV_DAY)
        with self.assertRaisesRegex(rev.ReplayRefused, "genehmigt ist"):
            rev.evaluate(self.session(sub="B_replay", playback=("2023-03-15T22:00:00Z", "2023-03-16T21:00:00Z")), DEV_DAY)
        rep = rev.evaluate(self.session(sub="C_replay", playback=("2023-03-14T22:00:00Z", "2023-03-15T21:00:00Z"),
                                        trading_day="2026-12-28"), DEV_DAY)
        self.assertEqual(rep["files"]["headerDayNotApprovedDay"], 1)        # Ordner-Tag nach PC-Uhr != Markttag

    def test_unreadable_playback_range_is_refused(self):
        with self.assertRaisesRegex(rev.ReplayRefused, "unlesbar"):
            rev.evaluate(self.session(sub="U_replay", playback=("gestern", "heute")), DEV_DAY)

    def test_missing_market_time_is_refused(self):
        rec = tf.ApiRecorder(self.p("X_replay", "f.fobdepth"), mode="replay")
        rec.gap(R0, 1)
        rec.snapshot(R0, A_DEV, lv(A_DEV, *BOOK), reason=1)
        rec.raw_event(1, UPD_END, R0 + MS, 0, 100.00, 7)
        rec.close()
        with self.assertRaisesRegex(rev.ReplayRefused, "Marktzeit fehlt"):
            rev.evaluate(self.p("X_replay", "f.fobdepth"), DEV_DAY)

    def test_output_has_no_prices_and_cli_refuses_with_exit_code_2(self):
        rep = rev.evaluate(self.session(best_bid=13579.25), DEV_DAY)
        s = json.dumps(rep)
        self.assertNotIn("13579", s)
        self.assertNotIn("1357925", s)
        live = write_good(self.p("L_replay", "f.fobdepth"))
        out = subprocess.run([sys.executable, "-I", os.path.join(HERE, "depth_replay_eval.py"), live, "--approved-day", DEV_DAY],
                             capture_output=True, text=True)
        self.assertEqual(out.returncode, 2, out.stderr)
        self.assertIn("refused", json.loads(out.stdout))


if __name__ == "__main__":
    unittest.main(verbosity=1)
