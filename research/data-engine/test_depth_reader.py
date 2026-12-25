"""Offline-Tests fuer depth_reader.py (fob-depth-1). Keine ATAS-Aktion, keine Marktdaten – nur synthetische Dateien und die
vom C#-Schreiber erzeugten Golden-Dateien (research/atas-depth-recorder/testdata).   python -I test_depth_reader.py"""
import json
import os
import struct
import subprocess
import sys
import tempfile
import unittest
import zlib
from decimal import Decimal

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import depth_reader as dr  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
GOLDEN = os.path.join(HERE, "..", "atas-depth-recorder", "testdata")
MS = 10_000          # 1 ms in .NET-Ticks
SEC = 10_000_000


def e8(x) -> int:
    v = Decimal(str(x)) * dr.SCALE
    assert v == v.to_integral_value()
    return int(v)


class W:
    """Kleiner fob-depth-1-Schreiber NUR fuer Tests (gleiches Format wie DepthFileWriter in C#)."""

    def __init__(self, path, header=None, compress=False):
        self.f = open(path, "wb")
        self.compress = compress
        self.buf = bytearray()
        self.count = 0
        h = json.dumps(header or {"format": "fob-depth-1", "instrument": "MNQH7", "contract": "MNQH7", "exchange": "CME",
                                  "tickSize": 0.25, "mode": "live"}).encode()
        self.f.write(struct.pack("<8sHHI", b"FOBDEPTH", 1, 0, len(h)) + h + struct.pack("<I", zlib.crc32(h)))

    def rec(self, rtype, body):
        self.buf += struct.pack("<BI", rtype, len(body)) + body
        self.count += 1

    def depth(self, recv, side, price, vol, change, batch_end=True):
        flags = (1 if side == "A" else 0) | (change << 1) | (0x10 if batch_end else 0)
        self.rec(1, struct.pack("<Bqqqq", flags, recv, recv - MS, e8(price), e8(vol)))

    def trade(self, recv, aggressor, price, vol, batch_end=True):
        flags = {"U": 0, "B": 1, "S": 2}[aggressor] | (0x10 if batch_end else 0)
        self.rec(2, struct.pack("<Bqqqq", flags, recv, recv - MS, e8(price), e8(vol)))

    def bbo(self, recv, side, price, vol):
        self.rec(3, struct.pack("<Bqqqq", 1 if side == "A" else 0, recv, recv - MS, e8(price), e8(vol)))

    def snapshot(self, recv, bids, asks, reason=1, flags=0, mismatch=-1):
        body = struct.pack("<BBqqIIi", reason, flags, recv, recv - MS, len(bids), len(asks), mismatch)
        body += b"".join(struct.pack("<qq", e8(p), e8(v)) for p, v in list(bids) + list(asks))
        self.rec(0x10, body)

    def gap(self, recv, reason, since=0, dropped=0):
        self.rec(0x20, struct.pack("<Bqqq", reason, recv, since, dropped))

    def heartbeat(self, recv, bid_levels, ask_levels, depth_count, trade_count):
        self.rec(0x30, struct.pack("<qqIIII", recv, recv, bid_levels, ask_levels, depth_count, trade_count))

    def flush(self):
        if not self.buf:
            return
        raw = bytes(self.buf)
        codec, stored = 0, raw
        if self.compress:
            c = zlib.compressobj(6, zlib.DEFLATED, -15)
            stored, codec = c.compress(raw) + c.flush(), 1
        head = struct.pack("<4sBBHIIII", b"FBLK", codec, 0, 0, len(stored), len(raw), self.count, 0)
        crc = zlib.crc32(stored, zlib.crc32(head[4:20]))
        self.f.write(head[:20] + struct.pack("<I", crc) + stored)
        self.buf.clear()
        self.count = 0

    def close(self):
        self.flush()
        self.f.close()


T = dr.to_ticks("2026-12-28T14:30:00Z")


def scenario(path, compress=False, header=None):
    """Snapshot, Aenderungen, Loeschen, Trade, Luecke (Verbindungsabbruch), Wiederverbindung mit neuem Snapshot."""
    w = W(path, header, compress)
    w.gap(T, 1)                                                                        # Recorder-Start
    w.snapshot(T, [(100.00, 5), (99.75, 7)], [(100.25, 4), (100.50, 9)], reason=1)
    w.depth(T + 1 * MS, "B", 100.00, 8, change=2, batch_end=False)                     # Menge geaendert
    w.depth(T + 1 * MS, "A", 100.25, 0, change=3)                                      # bestes Ask geloescht
    w.trade(T + 2 * MS, "B", 100.50, 3)                                                # Kaeufer nimmt 100,50
    w.depth(T + 2 * MS, "A", 100.50, 6, change=2)                                      # Warteschlange abgebaut
    w.depth(T + 3 * MS, "B", 100.25, 2, change=1)                                      # neues bestes Bid
    w.flush()
    w.heartbeat(T + 5 * SEC, 3, 1, 5, 1)
    w.gap(T + 40 * SEC, 3, since=T + 3 * MS)                                           # Anbieterwechsel / Abbruch
    w.depth(T + 40 * SEC, "B", 99.50, 1, change=1)                                     # vor dem Snapshot: Buch ungueltig
    w.snapshot(T + 41 * SEC, [(99.75, 3)], [(100.00, 2), (100.25, 5)], reason=5)       # Wiederverbindung
    w.trade(T + 42 * SEC, "S", 99.75, 1)
    w.depth(T + 42 * SEC, "B", 99.75, 2, change=2)
    w.close()


def read_bytes(path) -> bytearray:
    with open(path, "rb") as f:
        return bytearray(f.read())


def write_bytes(path, data) -> None:
    with open(path, "wb") as f:
        f.write(bytes(data))


def book(bids, asks):
    return {e8(p): e8(v) for p, v in bids}, {e8(p): e8(v) for p, v in asks}


class DepthReaderTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="fob-depth-py-")

    def tearDown(self):
        for d, _dirs, files in os.walk(self.tmp, topdown=False):
            for f in files:
                os.remove(os.path.join(d, f))
            os.rmdir(d)

    def p(self, name):
        return os.path.join(self.tmp, name)

    def test_scenario_events_and_book_rebuild_at_any_point(self):
        path = self.p("a.fobdepth")
        scenario(path)
        r = dr.DepthReader(path)
        self.assertEqual(r.header["instrument"], "MNQH7")
        evs = list(r.events())
        self.assertEqual([e.kind for e in evs], ["gap", "snapshot", "depth", "depth", "trade", "depth", "depth", "heartbeat",
                                                 "gap", "depth", "snapshot", "trade", "depth"])
        self.assertEqual([e.change for e in evs if e.kind == "depth"], ["update", "delete", "update", "add", "add", "update"])
        self.assertEqual(evs[4].aggressor, "B")
        self.assertEqual(evs[4].price, 100.5)
        self.assertEqual((evs[8].reason, evs[8].since), ("provider_changed", T + 3 * MS))
        self.assertEqual(evs[10].reason, "provider_changed")
        self.assertEqual((r.blocks, r.records, r.problems, r.truncated_tail), (2, 13, [], False))
        expect = [
            (T, book([(100.00, 5), (99.75, 7)], [(100.25, 4), (100.50, 9)]), True),
            (T + 1 * MS, book([(100.00, 8), (99.75, 7)], [(100.50, 9)]), True),
            (T + 2 * MS, book([(100.00, 8), (99.75, 7)], [(100.50, 6)]), True),
            (T + 3 * MS, book([(100.25, 2), (100.00, 8), (99.75, 7)], [(100.50, 6)]), True),
            # liegt in der erst bei T+40s gemeldeten Luecke (since = T+3ms): letzter Stand, aber ungueltig
            (T + 30 * SEC, book([(100.25, 2), (100.00, 8), (99.75, 7)], [(100.50, 6)]), False),
            (T + 41 * SEC, book([(99.75, 3)], [(100.00, 2), (100.25, 5)]), True),
            (T + 42 * SEC, book([(99.75, 2)], [(100.00, 2), (100.25, 5)]), True),
        ]
        for t, (bids, asks), valid in expect:
            b = dr.book_at(path, t)
            self.assertEqual((b.bids, b.asks, b.valid), (bids, asks, valid), dr.ticks_to_datetime(t))
        self.assertEqual(dr.book_at(path, T + 3 * MS).best_bid(), (e8(100.25), e8(2)))
        self.assertEqual(dr.book_at(path, T + 3 * MS).best_ask(), (e8(100.50), e8(6)))
        self.assertFalse(dr.book_at(path, T + 40 * SEC).valid, "nach der Luecke bis zum Snapshot ungueltig")
        self.assertFalse(dr.book_at(path, T - 1).valid, "vor dem ersten Snapshot gibt es kein Buch")

    def test_gap_invalidates_until_reconnect_snapshot_during_replay(self):
        path = self.p("a.fobdepth")
        scenario(path)
        valid = [b.valid for _e, b in dr.replay(path)]
        self.assertEqual(valid, [False, True, True, True, True, True, True, True, False, False, True, True, True])

    def test_deflate_gives_the_same_events(self):
        raw, packed = self.p("raw.fobdepth"), self.p("z.fobdepth")
        scenario(raw)
        scenario(packed, compress=True)
        self.assertEqual(list(dr.DepthReader(raw).events()), list(dr.DepthReader(packed).events()))
        self.assertLess(os.path.getsize(packed), os.path.getsize(raw))

    def test_book_at_uses_the_last_file_starting_before_t(self):
        d = os.path.join(self.tmp, "MNQH7", "2026-12-28")
        os.makedirs(d)
        a = os.path.join(d, "MNQH7_20261228T143000Z_s1_001.fobdepth")
        scenario(a, header={"format": "fob-depth-1", "createdUtc": "2026-12-28T14:30:00Z", "mode": "live"})
        b = os.path.join(d, "MNQH7_20261228T150000Z_s1_002.fobdepth.part")    # laufende Datei
        w = W(b, {"format": "fob-depth-1", "createdUtc": "2026-12-28T15:00:00.0000001Z", "mode": "live"})
        t1 = T + 1800 * SEC
        w.snapshot(t1, [(101.00, 1)], [(101.25, 1)], reason=4)
        w.depth(t1 + MS, "A", 101.25, 4, change=2)
        w.close()
        self.assertEqual(dr.list_files(self.tmp), [a, b])
        self.assertEqual(dr.book_at(self.tmp, T + 1700 * SEC).bids, book([(99.75, 2)], [])[0])
        late = dr.book_at(self.tmp, t1 + 2 * MS)
        self.assertEqual((late.bids, late.asks, late.valid), (*book([(101.00, 1)], [(101.25, 4)]), True))
        self.assertEqual(dr.summarize(self.tmp)["files"], 2)

    def test_book_at_marks_a_gap_that_is_reported_later(self):
        path = self.p("a.fobdepth")
        scenario(path)                                                 # Luecke ab T+3ms, gemeldet erst bei T+40s
        self.assertTrue(dr.book_at(path, T + 3 * MS).valid, "bis einschliesslich since gilt das Buch")
        self.assertFalse(dr.book_at(path, T + 3 * MS + 1).valid, "danach liegt t in der spaeter gemeldeten Luecke")
        self.assertFalse(dr.book_at(path, T + 39 * SEC).valid)

    def test_book_at_after_the_end_of_the_recording_uses_gap_seconds(self):
        path = self.p("e.fobdepth")
        w = W(path, {"format": "fob-depth-1", "contract": "MNQH7", "mode": "live", "gapSeconds": 5})
        w.snapshot(T, [(100.00, 5)], [(100.25, 5)])
        w.depth(T + MS, "B", 100.00, 6, change=2)
        w.heartbeat(T + 4 * SEC, 1, 1, 1, 0)                           # Lebenszeichen/Trade belegen kein Orderbuch
        w.trade(T + 4 * SEC, "B", 100.25, 1)
        w.close()
        self.assertTrue(dr.book_at(path, T + MS + 5 * SEC).valid)
        self.assertFalse(dr.book_at(path, T + MS + 5 * SEC + 1).valid, "Aufnahme endet: nach gapSeconds unbekannt")

    def test_book_at_between_a_crash_and_the_next_session_is_invalid(self):
        d = os.path.join(self.tmp, "MNQH7", "2026-12-28")
        os.makedirs(d)
        a = os.path.join(d, "MNQH7_20261228T143000Z_s1_001.fobdepth.part")     # Absturz: nie sauber abgeschlossen
        w = W(a, {"format": "fob-depth-1", "contract": "MNQH7", "createdUtc": "2026-12-28T14:30:00Z", "mode": "live"})
        w.snapshot(T, [(100.00, 5)], [(100.25, 5)])
        w.depth(T + MS, "B", 100.00, 6, change=2)
        w.close()
        b = os.path.join(d, "MNQH7_20261228T143010Z_s2_001.fobdepth")          # neue Sitzung nach dem Neustart
        w = W(b, {"format": "fob-depth-1", "contract": "MNQH7", "createdUtc": "2026-12-28T14:30:10Z", "mode": "live"})
        w.gap(T + 10 * SEC, 1)                                         # Recorder-Start: Beginn unbekannt (since 0)
        w.snapshot(T + 10 * SEC, [(100.00, 2)], [(100.25, 3)])
        w.depth(T + 10 * SEC + MS, "A", 100.25, 4, change=2)
        w.close()
        self.assertTrue(dr.book_at(self.tmp, T + MS).valid, "bis zum letzten Datensatz vor dem Absturz gueltig")
        self.assertFalse(dr.book_at(self.tmp, T + 5 * SEC).valid, "zwischen Absturz und Neustart unbekannt")
        b2 = dr.book_at(self.tmp, T + 10 * SEC + MS)
        self.assertEqual((b2.bids, b2.asks, b2.valid), (*book([(100.00, 2)], [(100.25, 4)]), True))

    def test_book_stays_valid_across_an_hourly_file_change(self):
        d = os.path.join(self.tmp, "MNQH7", "2026-12-28")
        os.makedirs(d)
        h = dr.to_ticks("2026-12-28T15:00:00Z")
        a = os.path.join(d, "MNQH7_20261228T145959Z_s1_001.fobdepth")
        w = W(a, {"format": "fob-depth-1", "contract": "MNQH7", "createdUtc": "2026-12-28T14:59:59Z", "mode": "live"})
        w.snapshot(h - SEC, [(100.00, 5)], [(100.25, 5)])
        w.depth(h - SEC // 2, "B", 100.00, 6, change=2)
        w.close()
        b = os.path.join(d, "MNQH7_20261228T150000Z_s1_002.fobdepth")
        w = W(b, {"format": "fob-depth-1", "contract": "MNQH7", "createdUtc": "2026-12-28T15:00:00Z", "mode": "live"})
        w.snapshot(h, [(100.00, 6)], [(100.25, 5)], reason=4, mismatch=0)   # Dateiwechsel: Snapshot, keine Luecke
        w.depth(h + SEC // 5, "A", 100.25, 7, change=2)
        w.close()
        mid = dr.book_at(self.tmp, h - SEC // 10)
        self.assertEqual((mid.bids, mid.asks, mid.valid), (*book([(100.00, 6)], [(100.25, 5)]), True))
        after = dr.book_at(self.tmp, h + SEC // 5)
        self.assertEqual((after.bids, after.asks, after.valid), (*book([(100.00, 6)], [(100.25, 7)]), True))

    def test_unreadable_following_file_fails_closed(self):
        a = self.p("MNQH7_20261228T143000Z_s1_001.fobdepth")
        w = W(a, {"format": "fob-depth-1", "contract": "MNQH7", "createdUtc": "2026-12-28T14:30:00Z", "mode": "live"})
        w.snapshot(T, [(100.00, 5)], [(100.25, 5)])
        w.depth(T + MS, "B", 100.00, 6, change=2)
        w.close()
        write_bytes(self.p("MNQH7_20261228T143005Z_s1_002.fobdepth"), b"NOTDEPTH" + bytes(40))   # Fortsetzung nicht belegt
        self.assertFalse(dr.book_at(self.tmp, T + 2 * SEC).valid)

    def test_mixed_contracts_are_refused(self):
        for contract in ("MNQH7", "MNQM7"):
            w = W(self.p(f"{contract}_20261228T143000Z_s1_001.fobdepth"),
                  {"format": "fob-depth-1", "contract": contract, "createdUtc": "2026-12-28T14:30:00Z", "mode": "live"})
            w.snapshot(T, [(100.00, 5)], [(100.25, 5)])
            w.close()
        with self.assertRaises(ValueError):
            dr.book_at(self.tmp, T + SEC)
        with self.assertRaises(ValueError):
            list(dr.replay(self.tmp))
        self.assertEqual(dr.summarize(self.tmp)["contracts"], ["MNQH7", "MNQM7"])
        script = os.path.join(HERE, "depth_reader.py")
        r = subprocess.run([sys.executable, "-I", script, self.tmp, "--book-at", "2026-12-28T14:30:01Z"],
                           capture_output=True, text=True)
        self.assertEqual(r.returncode, 2)
        self.assertIn("mehrere Kontrakte", r.stderr)

    def test_truncated_tail_keeps_every_complete_block(self):
        path = self.p("t.fobdepth.part")
        scenario(path)
        with open(path, "r+b") as f:
            f.truncate(os.path.getsize(path) - 5)
        r = dr.DepthReader(path)
        evs = list(r.events())
        self.assertTrue(r.truncated_tail)
        self.assertEqual(len(evs), 7)
        self.assertEqual(r.problems, [])

    def test_corrupt_block_yields_gap_and_resyncs_to_the_next_valid_block(self):
        path = self.p("c.fobdepth")
        w = W(path)
        w.snapshot(T, [(100.00, 5)], [(100.25, 5)])
        w.flush()
        w.depth(T + MS, "B", 100.00, 6, change=2)
        w.flush()
        w.snapshot(T + 2 * MS, [(100.00, 9)], [(100.25, 9)], reason=2)
        w.depth(T + 3 * MS, "A", 100.25, 8, change=2)
        w.close()
        data = read_bytes(path)
        second = data.find(b"FBLK", data.find(b"FBLK") + 4)
        data[second + 30] ^= 0xFF                                      # Nutzdaten von Block 2 beschaedigt
        write_bytes(path, bytes(data))
        r = dr.DepthReader(path)
        out = [(e.kind, getattr(e, "reason", None), b.valid) for e, b in dr.replay(path)]
        self.assertEqual(out, [("snapshot", "start", True), ("gap", "corrupt_block", False), ("snapshot", "periodic", True),
                               ("depth", None, True)])
        evs = list(r.events())
        self.assertEqual(len(r.problems), 1)
        self.assertIn("CRC", r.problems[0])
        self.assertEqual(evs[-1].volume_e8, e8(8))

    def test_unknown_record_types_are_skipped_and_longer_records_accepted(self):
        path = self.p("u.fobdepth")
        w = W(path)
        w.snapshot(T, [(100.00, 5)], [(100.25, 5)])
        w.rec(0x7F, b"\x01" * 10)                                      # kuenftiger Datensatztyp
        w.rec(1, struct.pack("<Bqqqq", 0x10 | (2 << 1), T + MS, T, e8(100.00), e8(4)) + b"\x00" * 7)   # neue Felder hinten
        w.close()
        r = dr.DepthReader(path)
        evs = list(r.events())
        self.assertEqual([e.kind for e in evs], ["snapshot", "unknown", "depth"])
        self.assertEqual((evs[1].rtype, evs[1].length), (0x7F, 10))
        self.assertEqual(evs[2].volume_e8, e8(4))
        self.assertEqual(r.unknown_records, 1)

    def test_header_problems_fail_closed(self):
        path = self.p("h.fobdepth")
        scenario(path)
        data = read_bytes(path)
        data[20] ^= 0x01
        write_bytes(path, bytes(data))
        with self.assertRaises(dr.DepthFormatError):
            dr.DepthReader(path)
        write_bytes(path, b"NOTDEPTH" + bytes(40))
        with self.assertRaises(dr.DepthFormatError):
            dr.DepthReader(path)

    def test_snapshot_without_book_never_makes_the_book_valid(self):
        path = self.p("n.fobdepth")
        w = W(path)
        w.snapshot(T, [], [], reason=1, flags=0x01)                    # ATAS lieferte kein Buch
        w.depth(T + MS, "B", 100.00, 3, change=1)
        w.snapshot(T + 2 * MS, [], [], reason=7)                       # leer
        w.snapshot(T + 3 * MS, [(100.00, 3)], [(100.25, 1)], reason=7)
        w.close()
        valid = [(e.kind, b.valid) for e, b in dr.replay(path)]
        self.assertEqual(valid, [("snapshot", False), ("depth", False), ("snapshot", False), ("snapshot", True)])
        s = dr.summarize(path)
        self.assertEqual(s["snapshotsWithoutBook"], 1)

    def test_golden_files_written_by_the_csharp_recorder(self):
        t0 = dr.to_ticks("2026-12-01T15:00:00Z")
        expected = [
            dr.Gap(t0, "recorder_start", 0, 0),
            dr.Snapshot(t0, t0 - 5000, "start", False, False, False, -1, ((e8(21500.00), e8(5)), (e8(21499.75), e8(7))),
                        ((e8(21500.25), e8(3)), (e8(21500.50), e8(9)))),
            dr.Depth(t0 + 10_000, t0 + 9_000, "B", e8(21500.00), e8(6), "update", False, False),
            dr.Depth(t0 + 10_000, t0 + 9_000, "A", e8(21500.25), 0, "delete", True, False),
            dr.Trade(t0 + 20_000, t0 + 19_000, "B", e8(21500.50), e8(2), True, False),
            dr.Bbo(t0 + 20_000, t0 + 19_000, "A", e8(21500.50), e8(7), False),
            dr.Depth(t0 + 20_000, t0 + 19_000, "A", e8(21500.50), e8(7), "update", True, False),
            dr.Heartbeat(t0 + 50_000_000, t0 + 49_990_000, 2, 1, 3, 1),
            dr.Gap(t0 + 400_000_000, "no_depth_events", t0 + 20_000, 0),
            dr.Snapshot(t0 + 400_000_000, t0 + 399_990_000, "after_gap", False, False, False, -1, ((e8(21499.75), e8(4)),),
                        ((e8(21500.00), e8(2)), (e8(21500.25), e8(8)))),
            dr.Depth(t0 + 400_010_000, t0 + 400_000_000, "B", e8(21499.50), e8(11), "add", True, False),
            dr.Trade(t0 + 400_020_000, t0 + 400_010_000, "S", e8(21499.75), e8(1), True, False),
        ]
        for name in ("golden-v1-raw.fobdepth", "golden-v1-deflate.fobdepth"):
            path = os.path.join(GOLDEN, name)
            r = dr.DepthReader(path)
            self.assertEqual(r.header["recorder"], "golden-test")
            self.assertEqual(list(r.events()), expected, name)
            self.assertEqual((r.blocks, r.problems, r.truncated_tail), (2, [], False), name)
            mid = dr.book_at(path, t0 + 20_000)
            self.assertEqual((mid.bids, mid.asks), book([(21500.00, 6), (21499.75, 7)], [(21500.50, 7)]))
            end = dr.book_at(path, t0 + 400_020_000)
            self.assertEqual((end.bids, end.asks, end.valid), (*book([(21499.75, 4), (21499.50, 11)], [(21500.00, 2), (21500.25, 8)]), True))
            self.assertFalse(dr.book_at(path, t0 + SEC * 3600).valid, "nach dem Ende der Aufnahme unbekannt")

    def test_reading_is_streamed_block_by_block(self):
        path = self.p("big.fobdepth")
        w = W(path, compress=True)
        w.snapshot(T, [(100.00, 5)], [(100.25, 5)])
        for blk in range(40):
            for i in range(100):
                w.depth(T + (blk * 100 + i + 1) * MS, "B", 100.00, 1 + (i % 7), change=2)
            w.flush()
        w.close()
        r = dr.DepthReader(path)
        it = r.events()
        next(it)
        self.assertLess(r.position, os.path.getsize(path) // 10, "nach dem ersten Ereignis ist nur der erste Block gelesen")
        rest = sum(1 for _ in it)
        self.assertEqual(rest, 4000)
        self.assertEqual(r.position, os.path.getsize(path))

    def test_summary_marks_quality_and_never_calls_replay_real(self):
        live, rep = self.p("live.fobdepth"), self.p("replay.fobdepth")
        scenario(live)
        w = W(rep, {"format": "fob-depth-1", "mode": "replay"})
        w.snapshot(T, [(100.00, 1)], [(100.25, 1)])                    # generiertes BBO, 1 Ebene je Seite
        w.depth(T + MS, "B", 100.00, 2, change=2)
        w.close()
        s = dr.summarize(live)
        self.assertEqual((s["depthQuality"], s["real"], s["modes"]), ("multi_level", True, ["live"]))
        self.assertEqual(s["gaps"], {"recorder_start": 1, "provider_changed": 1})
        self.assertEqual(s["counts"]["trade"], 2)
        self.assertEqual(s["crossedAfterBatch"], 0)
        s = dr.summarize(rep)
        self.assertEqual((s["depthQuality"], s["real"]), ("insufficient", False))

    def test_cli_runs_isolated_and_prints_json(self):
        path = self.p("a.fobdepth")
        scenario(path)
        script = os.path.join(HERE, "depth_reader.py")
        out = subprocess.run([sys.executable, "-I", script, path], capture_output=True, text=True, check=True).stdout
        self.assertEqual(json.loads(out)["counts"]["depth"], 6)
        out = subprocess.run([sys.executable, "-I", script, path, "--book-at", "2026-12-28T14:30:00.003Z", "--levels", "2"],
                             capture_output=True, text=True, check=True).stdout
        b = json.loads(out)
        self.assertEqual((b["valid"], b["bids"], b["asks"]), (True, [[100.25, 2.0], [100.0, 8.0]], [[100.5, 6.0]]))


if __name__ == "__main__":
    unittest.main()
