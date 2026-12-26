"""Offline-Tests fuer globex.py und tickdb.py (keine ATAS-Aktion, keine Marktdaten).  python -I -m unittest test_data_engine"""
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
import unittest.mock
from datetime import date, datetime, timedelta, timezone

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import globex  # noqa: E402
import tickdb  # noqa: E402
import tickdb2  # noqa: E402
import storage_guard  # noqa: E402
import numpy as np  # noqa: E402
import pyarrow as pa  # noqa: E402
import pyarrow.parquet as pq  # noqa: E402


class GlobexTests(unittest.TestCase):
    def test_builtin_us_rule_matches_iana_2023_2027(self):
        try:
            from zoneinfo import ZoneInfo
            iana = ZoneInfo("America/New_York")
        except Exception:  # noqa: BLE001
            self.skipTest("tzdata nicht verfuegbar")
        b = globex._UsEastern()
        t = datetime(2019, 1, 1, tzinfo=timezone.utc)
        while t < datetime(2028, 1, 1, tzinfo=timezone.utc):
            self.assertEqual(t.astimezone(b).replace(tzinfo=None), t.astimezone(iana).replace(tzinfo=None), t)
            t += timedelta(minutes=30)

    def test_session_bounds_winter_summer_and_monday(self):
        s = globex.session(date(2026, 12, 3))           # Do, Winterzeit: 02.12 23:00Z -> 03.12 22:00Z
        self.assertEqual(globex.iso(s.start_utc), "2026-12-02T23:00:00Z")
        self.assertEqual(globex.iso(s.end_utc), "2026-12-03T22:00:00Z")
        s = globex.session(date(2026, 7, 15))           # Sommerzeit: 22:00Z -> 21:00Z
        self.assertEqual(globex.iso(s.start_utc), "2026-07-14T22:00:00Z")
        self.assertEqual(globex.iso(s.end_utc), "2026-07-15T21:00:00Z")
        s = globex.session(date(2026, 1, 5))            # Montag: Sitzung ab Sonntag 18:00 ET
        self.assertEqual(globex.iso(s.start_utc), "2026-01-04T23:00:00Z")
        s = globex.session(date(2026, 3, 9))            # Montag nach DST-Umstellung (So 08.03.)
        self.assertEqual(globex.iso(s.start_utc), "2026-03-08T22:00:00Z")
        self.assertEqual(globex.iso(s.end_utc), "2026-03-09T21:00:00Z")

    def test_holidays_2022_from_api_trading_hours(self):
        # belegt durch calendar_check.py (API-Handelszeiten 2026-12-23): Halt 13:00 ET, 25.11. 13:15 ET, 15.04./26.12. zu
        for d in ("2022-01-17", "2022-02-21", "2022-05-30", "2022-06-20", "2022-07-04", "2022-09-05", "2022-11-24"):
            s = globex.session(date.fromisoformat(d))
            self.assertEqual((s.kind, s.end_utc.astimezone(globex._UsEastern()).strftime("%H:%M")), ("EARLY", "13:00"), d)
        self.assertEqual(globex.session(date(2022, 11, 25)).end_utc.astimezone(globex._UsEastern()).strftime("%H:%M"), "13:15")
        for d in ("2022-04-15", "2022-12-26"):
            self.assertEqual(globex.session(date.fromisoformat(d)).kind, "CLOSED", d)
        for d in ("2021-12-31", "2022-07-01", "2022-12-23", "2022-12-30"):
            self.assertEqual(globex.session(date.fromisoformat(d)).kind, "REGULAR", d)
        self.assertEqual(globex.iso(globex.session(date(2022, 12, 27)).start_utc), "2022-12-26T23:00:00Z")
        self.assertEqual(globex.session(date(2022, 3, 1)).note, "")                    # 2022 liegt in der Tabelle

    def test_historical_rolls_eight_day_rule_until_h22_then_monday(self):
        r = globex.load_rolls(globex.default_rolls_path())
        f = lambda d: globex.front("MNQ", date.fromisoformat(d), r)   # noqa: E731
        self.assertEqual((f("2022-03-09"), f("2022-03-10")), ("MNQH2", "MNQM2"))      # Do, 8 Tage vor Verfall
        self.assertEqual((f("2022-06-10"), f("2022-06-13")), ("MNQM2", "MNQU2"))      # ab M22 Montag vor 3. Freitag
        self.assertEqual(f("2019-05-06"), "MNQM9")                                    # MNQ-Start
        self.assertEqual((f("2023-03-10"), f("2023-03-13")), ("MNQH3", "MNQM3"))      # produktiver Kalender unveraendert

    def test_holidays(self):
        self.assertEqual(globex.session(date(2026, 1, 1)).kind, "CLOSED")
        self.assertEqual(globex.session(date(2025, 4, 18)).kind, "CLOSED")       # Karfreitag 2025: geschlossen
        s = globex.session(date(2026, 4, 3))            # Karfreitag 2026 = NFP-Tag: Kurzsitzung bis 09:15 ET (CME)
        self.assertEqual(s.kind, "EARLY"); self.assertEqual(globex.iso(s.end_utc), "2026-04-03T13:15:00Z")
        s = globex.session(date(2026, 11, 27))
        self.assertEqual(s.kind, "EARLY"); self.assertEqual(globex.iso(s.end_utc), "2026-11-27T18:15:00Z")
        s = globex.session(date(2026, 1, 2))            # Tag nach Neujahr: Sitzung ab 01.01. 18:00 ET
        self.assertEqual(s.kind, "REGULAR"); self.assertEqual(globex.iso(s.start_utc), "2026-01-01T23:00:00Z")
        self.assertEqual(globex.session(date(2026, 1, 3)).kind, "WEEKEND")

    def test_trading_day_of(self):
        self.assertEqual(globex.trading_day_of(datetime(2026, 12, 2, 23, 0, tzinfo=timezone.utc)), date(2026, 12, 3))
        self.assertEqual(globex.trading_day_of(datetime(2026, 12, 2, 22, 59, tzinfo=timezone.utc)), date(2026, 12, 2))
        self.assertEqual(globex.trading_day_of(datetime(2026, 12, 6, 23, 30, tzinfo=timezone.utc)), date(2026, 12, 7))

    def test_front_contract_history_and_bounds(self):
        rolls = globex.load_rolls(globex.default_rolls_path())
        self.assertIsNone(globex.front("MNQ", date(2019, 3, 6), rolls))           # vor dem ersten Rolltermin (H19)
        self.assertEqual(globex.front("MNQ", date(2023, 3, 10), rolls), "MNQH3")
        self.assertEqual(globex.front("MNQ", date(2024, 6, 17), rolls), "MNQU4")
        self.assertEqual(globex.front("MNQ", date(2026, 1, 2), rolls), "MNQH6")
        self.assertEqual(globex.front("MNQ", date(2026, 12, 11), rolls), "MNQZ6")
        self.assertEqual(globex.front("MNQ", date(2026, 12, 14), rolls), "MNQH7")
        self.assertIsNone(globex.front("MNQ", date(2027, 12, 13), rolls))


def _rec(dirp, instrument, trades, drops=0, seqs=None):
    os.makedirs(dirp, exist_ok=True)
    json.dump({"recorder": "test", "instrument": instrument, "tickSize": 0.25}, open(os.path.join(dirp, "meta.json"), "w"))
    json.dump({"runId": "r1", "clean": True, "totalDrops": drops}, open(os.path.join(dirp, "summary.json"), "w"))
    with open(os.path.join(dirp, "ticks.ndjson"), "w") as f:
        for i, (t, p, v, d) in enumerate(trades):
            f.write(json.dumps({"seq": seqs[i] if seqs else i + 1, "tMarket": t, "dataType": "Trade", "price": p, "volume": v, "direction": d}) + "\n")


EV = {"contractVerified": True, "dataTypeVerified": True, "replayEndProven": True}


class TickDbTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="tickdb_test_")
        self.root = os.path.join(self.tmp, "db")

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _full_day(self, extra=()):
        # Sitzung 03.12.2026: 02.12 23:00Z .. 03.12 22:00Z; Trades jede Minute + identische Doppel-Trades
        s = datetime(2026, 12, 2, 23, 0, 1, tzinfo=timezone.utc)
        out = []
        t = s
        while t < datetime(2026, 12, 3, 22, 0, tzinfo=timezone.utc):
            out.append((t.strftime("%Y-%m-%dT%H:%M:%S.0000001Z"), 27000.25, 1, "Buy"))
            t += timedelta(minutes=1)
        return out + list(extra)

    def test_identical_trades_are_not_deduplicated_and_status_complete(self):
        tr = self._full_day()
        dup = tr[10]
        tr.insert(11, dup)  # exakt gleicher Trade direkt danach
        rec = os.path.join(self.tmp, "rec"); _rec(rec, "MNQZ6", tr)
        m = tickdb.ingest(self.root, rec, "MNQZ6", date(2026, 12, 3), "atas_replay", "ticks", "100x", "TradesAndGeneratedBestPrices", EV)
        self.assertEqual(m["trades"], len(tr))
        self.assertEqual(m["status"], "COMPLETE", m["statusReasons"])
        self.assertTrue(tickdb.verify_day(self.root, tickdb.day_paths(self.root, "MNQ", "MNQZ6", date(2026, 12, 3))[1])["ok"])

    def test_outside_window_trades_are_excluded_and_counted(self):
        tr = [("2026-12-15T03:19:10.0000000Z", 26394.75, 1, "Buy")] + self._full_day()   # Live-Tick vor Play (Befund 15.12.)
        rec = os.path.join(self.tmp, "rec"); _rec(rec, "MNQZ6", tr)
        m = tickdb.ingest(self.root, rec, "MNQZ6", date(2026, 12, 3), "atas_replay", "ticks", "100x", None, EV)
        self.assertEqual(m["counts"]["outsideWindow"], 1)
        self.assertEqual(m["trades"], len(tr) - 1)

    def test_contract_mismatch_and_continuous_are_refused(self):
        rec = os.path.join(self.tmp, "rec"); _rec(rec, "MNQ", self._full_day())
        with self.assertRaises(ValueError):
            tickdb.ingest(self.root, rec, "MNQZ6", date(2026, 12, 3), "atas_replay", "ticks", "100x", None, EV)
        rec2 = os.path.join(self.tmp, "rec2"); _rec(rec2, "MNQH7", self._full_day())
        with self.assertRaises(ValueError):
            tickdb.ingest(self.root, rec2, "MNQZ6", date(2026, 12, 3), "atas_replay", "ticks", "100x", None, EV)

    def test_existing_day_is_not_overwritten_silently(self):
        rec = os.path.join(self.tmp, "rec"); _rec(rec, "MNQZ6", self._full_day())
        tickdb.ingest(self.root, rec, "MNQZ6", date(2026, 12, 3), "atas_replay", "ticks", "100x", None, EV)
        with self.assertRaises(FileExistsError):
            tickdb.ingest(self.root, rec, "MNQZ6", date(2026, 12, 3), "atas_replay", "ticks", "100x", None, EV)
        tickdb.ingest(self.root, rec, "MNQZ6", date(2026, 12, 3), "atas_replay", "ticks", "100x", None, EV, replace=True)
        backups = [f for f in os.listdir(os.path.join(self.root, "MNQ", "MNQZ6", "2026")) if ".replaced-" in f]
        self.assertEqual(len(backups), 2)   # alte Parquet + altes Manifest gesichert

    def test_unverified_contract_and_gaps_and_drops(self):
        rec = os.path.join(self.tmp, "rec"); _rec(rec, "MNQZ6", self._full_day())
        m = tickdb.ingest(self.root, rec, "MNQZ6", date(2026, 12, 3), "atas_replay", "ticks", "100x", None,
                          {"contractVerified": False, "dataTypeVerified": True})
        self.assertEqual(m["status"], "UNVERIFIED")
        tr = [x for x in self._full_day() if not ("T10:" in x[0] or "T11:" in x[0])]   # 2 h Luecke
        rec2 = os.path.join(self.tmp, "rec2"); _rec(rec2, "MNQZ6", tr, drops=3)
        m2 = tickdb.ingest(os.path.join(self.tmp, "db2"), rec2, "MNQZ6", date(2026, 12, 3), "atas_replay", "ticks", "100x", None, EV)
        self.assertEqual(m2["status"], "PARTIAL")
        self.assertTrue(any("Luecke" in w for w in m2["statusReasons"]))
        self.assertTrue(any("Drops" in w for w in m2["statusReasons"]))

    def test_quality_session_coverage_and_minute_bars(self):
        rec = os.path.join(self.tmp, "rec"); _rec(rec, "MNQZ6", self._full_day())
        m = tickdb.ingest(self.root, rec, "MNQZ6", date(2026, 12, 3), "atas_replay", "ticks", "100x", None, EV)
        self.assertEqual(m["sessionCoveragePct"], {"Asien": 100.0, "London": 100.0, "New York": 100.0, "Spaet": 100.0})
        self.assertEqual(len(m["minuteBars"]["rows"]), 23 * 60)
        self.assertFalse(m["generatedTicks"]["suspected"])
        self.assertEqual(m["recorderSequence"]["duplicates"], 0)
        self.assertEqual(m["tradesWithoutAggressor"], 0)

    def test_generated_tick_signature_is_unverified(self):
        # CandlesAndGeneratedBestPrices: jede Minute beginnt exakt auf :00.0000000, gleichmaessige Abstaende
        tr = []
        t = datetime(2026, 12, 2, 23, 0, 0, tzinfo=timezone.utc)
        while t < datetime(2026, 12, 3, 22, 0, tzinfo=timezone.utc):
            for k in range(4):
                tr.append(((t + timedelta(seconds=15 * k)).strftime("%Y-%m-%dT%H:%M:%S.0000000Z"), 27000.25, 1, "Buy"))
            t += timedelta(minutes=1)
        rec = os.path.join(self.tmp, "rec"); _rec(rec, "MNQZ6", tr)
        m = tickdb.ingest(self.root, rec, "MNQZ6", date(2026, 12, 3), "atas_replay", "ticks", "100x", None, EV)
        self.assertEqual(m["status"], "UNVERIFIED")
        self.assertTrue(m["generatedTicks"]["suspected"])
        self.assertIn("generated_ticks_suspected", m["qualityFlags"])

    def test_duplicate_sequence_and_missing_aggressor_are_partial(self):
        tr = self._full_day()
        tr[5] = (tr[5][0], tr[5][1], tr[5][2], None)
        seqs = list(range(1, len(tr) + 1)); seqs[20] = seqs[19]
        rec = os.path.join(self.tmp, "rec"); _rec(rec, "MNQZ6", tr, seqs=seqs)
        m = tickdb.ingest(self.root, rec, "MNQZ6", date(2026, 12, 3), "atas_replay", "ticks", "100x", None, EV)
        self.assertEqual(m["status"], "PARTIAL")
        self.assertTrue(any("Sequenz" in w for w in m["statusReasons"]))
        self.assertTrue(any("Aggressor" in w for w in m["statusReasons"]))

    def test_continuous_label_only_from_continuous_source_and_flagged(self):
        rec = os.path.join(self.tmp, "rec"); _rec(rec, "#MNQZ6@CME", self._full_day())
        m = tickdb.ingest(self.root, rec, "MNQ.CONT", date(2026, 12, 3), "atas_api_cumulative", None, None, "CumulativeTrades", EV)
        self.assertEqual(m["contractKind"], "continuous")
        self.assertIn("continuous_contract", m["qualityFlags"])
        self.assertIn("MNQ.CONT", m["file"]["path"])
        self.assertEqual(m["evidence"]["continuousFrontHint"], "MNQZ6")
        rec2 = os.path.join(self.tmp, "rec2"); _rec(rec2, "MNQZ6", self._full_day())   # Monatsdaten nie als Endlos
        with self.assertRaises(ValueError):
            tickdb.ingest(self.root, rec2, "MNQ.CONT", date(2026, 12, 3), "atas_api_cumulative", None, None, None, EV)
        with self.assertRaises(ValueError):                                           # Endlos nie als Monat
            tickdb.ingest(os.path.join(self.tmp, "db3"), rec, "MNQZ6", date(2026, 12, 3), "atas_replay", "ticks", "100x", None, EV)

    def test_api_import_converts_probe_ticks(self):
        import api_import
        d = os.path.join(self.tmp, "probe"); os.makedirs(d)
        tf = os.path.join(d, "ticks_MNQ_x.ndjson")
        with open(tf, "w") as f:
            for t, p, v, s in self._full_day():
                f.write(json.dumps({"t": t, "p": p, "v": v, "d": s, "td": s, "cd": s}) + "\n")
        rep = os.path.join(d, "api_probe_MNQ_x.json")
        json.dump({"probe": "FobApiProbe/1.1.0", "instrument": "MNQ", "tickSize": 0.25, "isReplay": False,
                   "steps": [{"tickFile": "ticks_MNQ_x.ndjson", "answered": True, "seconds": 3.0, "ticks": 1380, "errors": [],
                              "requestedFromUtc": "2026-12-02T23:00:00Z", "requestedToUtc": "2026-12-03T22:00:00Z"}]}, open(rep, "w"))
        m = api_import.import_day(self.root, tf, rep, date(2026, 12, 3))
        self.assertEqual(m["contract"], "MNQ.CONT")
        self.assertEqual(m["status"], "COMPLETE", m["statusReasons"])
        self.assertTrue(m["evidence"]["requestCoversSession"])
        self.assertEqual(m["source"]["dataSource"], "atas_api_cumulative")

    def test_compare_identical_shifted_and_missing(self):
        import compare_ticks as ct
        a = [("2026-12-03T15:00:00.0000001Z", 100.0, 1, "B"), ("2026-12-03T15:00:01.0000000Z", 100.25, 2, "S")]
        self.assertEqual(ct.compare(a, list(a))["verdict"], "IDENTISCH")
        shifted = [(t, p + 37.5, v, s) for t, p, v, s in a]
        r = ct.compare(shifted, a)
        self.assertEqual(r["priceShiftAtSameTime"]["mostCommon"], 37.5)
        self.assertTrue(r["verdict"].startswith("PREISVERSCHOBEN"))
        r = ct.compare(a[:1], a)
        self.assertEqual((r["matchedTrades"], r["onlyB"]), (1, 1))
        self.assertEqual(ct._ts("2026-12-03T15:00:00.12Z"), "2026-12-03T15:00:00.1200000Z")

    def test_continuous_source_names(self):
        self.assertEqual(tickdb.continuous_source("#MNQH7@CME", "MNQ"), (True, "MNQH7"))
        self.assertEqual(tickdb.continuous_source("MNQ", "MNQ"), (True, None))
        self.assertFalse(tickdb.continuous_source("MNQH7@CME", "MNQ")[0])
        self.assertFalse(tickdb.continuous_source("#NQH7@CME", "MNQ")[0])

    def test_continuous_run_needs_own_database(self):
        import dlm
        os.makedirs(os.path.join(self.root, "MNQ", "MNQZ6"))
        cfg = os.path.join(self.tmp, "c.json")
        base = {"probeExe": "x", "tickdbRoot": self.root, "stateDir": self.tmp, "python": "p", "collectorScript": "s",
                "demoStatusFiles": [], "atasCacheDir": None}
        json.dump(dict(base, contract="MNQ.CONT"), open(cfg, "w"))
        with self.assertRaises(ValueError):
            dlm.load_cfg(cfg)
        json.dump(dict(base, contract="auto"), open(cfg, "w"))
        dlm.load_cfg(cfg)
        cont_root = os.path.join(self.tmp, "cont"); os.makedirs(os.path.join(cont_root, "MNQ", "MNQ.CONT"))
        json.dump(dict(base, tickdbRoot=cont_root, contract="MNQ.CONT"), open(cfg, "w"))
        self.assertEqual(dlm.load_cfg(cfg)["contract"], "MNQ.CONT")
        json.dump(dict(base, tickdbRoot=cont_root, contract="auto"), open(cfg, "w"))
        with self.assertRaises(ValueError):
            dlm.load_cfg(cfg)

    def test_rth_gap_makes_day_partial(self):
        rows = [r for r in self._full_day() if not ("2026-12-03T15:00" <= r[0] < "2026-12-03T15:05")]   # 5 min NY-Kernzeit fehlen
        rec = os.path.join(self.tmp, "rec"); _rec(rec, "MNQZ6", rows)
        m = tickdb.ingest(self.root, rec, "MNQZ6", date(2026, 12, 3), "atas_replay", "ticks", "100x", "TradesAndGeneratedBestPrices", EV)
        self.assertEqual(m["status"], "PARTIAL")
        self.assertEqual(m["rthGapCount"], 1)
        self.assertTrue(any("New-York-Kernzeit" in w for w in m["statusReasons"]))

    def test_closed_day_refused(self):
        rec = os.path.join(self.tmp, "rec"); _rec(rec, "MNQZ6", self._full_day())
        with self.assertRaises(ValueError):
            tickdb.ingest(self.root, rec, "MNQZ6", date(2026, 12, 25), "atas_replay", "ticks", "100x", None, EV)


def _raw_lines(n=50, eol="\r\n", start=datetime(2026, 12, 2, 14, 0, tzinfo=timezone.utc)):
    out = []
    for k in range(n):
        t = start + timedelta(seconds=k)
        sd = "Buy" if k % 2 else "Sell"
        out.append(f'{{"t":"{t.strftime("%Y-%m-%dT%H:%M:%S")}.{k * 123:07d}Z","p":{27000 + k * 0.25:.2f},"v":{1 + k % 5},'
                   f'"d":"{sd}","td":"{sd}","cd":"Sell"}}{eol}')
    return "".join(out).encode()


class TickDb2Tests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="tdb2_test_")

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def test_raw_roundtrip_crlf_and_lf(self):
        for eol in ("\r\n", "\n"):
            raw = _raw_lines(eol=eol)
            cols, unk = tickdb2.parse_raw(raw, 0.25)
            self.assertEqual(tickdb2.render_raw(cols, 0.25, unk, tickdb2.line_end(raw)), raw)

    def test_parse_refuses_broken_input(self):
        raw = _raw_lines()
        with self.assertRaises(ValueError):
            tickdb2.parse_raw(raw[:-2], 0.25)                                  # letzte Zeile abgeschnitten
        with self.assertRaises(ValueError):
            tickdb2.parse_raw(raw.replace(b'"p":27000.00', b'"p":27000.10'), 0.25)   # neben dem Raster
        with self.assertRaises(Exception):
            tickdb2.parse_raw(raw.replace(b'"cd":"Sell"}', b'"cd":"Sell","x":1}', 1), 0.25)   # unbekanntes Feld

    def test_null_side_is_not_reconstructable_so_raw_is_kept(self):
        raw = _raw_lines(eol="\n").replace(b',"cd":"Sell"', b"")
        cols, unk = tickdb2.parse_raw(raw, 0.25)
        self.assertEqual(unk, {"side_cum": [None]})
        self.assertIsNone(tickdb2.render_raw(cols, 0.25, unk, "\n"))

    def test_parquet_v2_is_lossless_and_smaller_columns(self):
        cols, unk = tickdb2.parse_raw(_raw_lines(), 0.25)
        p = os.path.join(self.tmp, "x.parquet")
        tickdb2.write_parquet(tickdb2.to_table(cols, {"tickSize": 0.25}), p)
        self.assertEqual(tickdb2.compare_cols(cols, tickdb2.read_cols(p)), [])
        t = tickdb2.read_day(p)
        self.assertEqual(t["price"][1].as_py(), 27000.25)
        self.assertEqual(t["aggressor_side"][1].as_py(), "Buy")
        self.assertTrue(all(x is None for x in t["bid_ticks"].to_pylist()))      # keine erfundenen Quotes

    def test_retire_only_deletes_own_staged_file(self):
        job = tickdb2.Job(os.path.join(self.tmp, "stg"), "j1"); job.set("RAW_COMPLETE", rawFile="ticks_a.ndjson")
        other = os.path.join(self.tmp, "ticks_a.ndjson"); open(other, "wb").write(b"x")
        tickdb2.retire_raw(job, other, "00", ok=True, audit_dir=None, keep_sample=False)
        self.assertTrue(os.path.exists(other))
        self.assertIn("gehoert nicht", job.data["rawKeptBecause"])

    def test_trades_outside_session_are_a_day_error_not_systematic(self):
        # 2019-12-24 (verkuerzte Sitzung bis 18:15Z): Trades nach Sitzungsende duerfen nur diesen Tag markieren
        # (SourceDataError -> SOURCE_INVALID), nicht den ganzen Lauf pausieren. Rohdatei bleibt unveraendert.
        job = tickdb2.Job(os.path.join(self.tmp, "stg"), "j1")
        os.makedirs(job.dir); raw_path = os.path.join(self.tmp, "stg", "ticks_x.ndjson")
        raw = _raw_lines(start=datetime(2019, 12, 24, 18, 14, 30, tzinfo=timezone.utc))
        open(raw_path, "wb").write(raw)
        with self.assertRaises(tickdb2.SourceDataError):
            tickdb2.import_staged(job, raw_path, os.path.join(self.tmp, "db"), None, date(2019, 12, 24), "ESH0",
                                  "ES", 0.25, {}, {})
        self.assertEqual(open(raw_path, "rb").read(), raw)
        self.assertFalse(os.path.exists(os.path.join(self.tmp, "db")))

    def test_stage_refuses_file_older_than_request(self):
        api = os.path.join(self.tmp, "api"); os.makedirs(api)
        f = os.path.join(api, "ticks_x.ndjson"); open(f, "wb").write(b"")
        os.utime(f, (1_000_000_000, 1_000_000_000))
        with self.assertRaises(ValueError):
            tickdb2.stage_raw(api, os.path.join(api, "_stg"), "j", "ticks_x.ndjson", "2026-12-23T00:00:00Z")
        self.assertTrue(os.path.exists(f))


class ThinMarketTests(unittest.TestCase):
    """COMPLETE_THIN_MARKET: NY-Kernzeit-Luecken, die zur eigenen Handelsrate passen (Feiertag/MNQ 2019), sind kein Datenverlust."""
    EV = {"contractVerified": True, "dataTypeVerified": True, "replayEndProven": True, "contractKind": "continuous",
          "requestCoversSession": True, "rollWindow": False}
    DAY = date(2019, 5, 27)                      # Memorial Day, EARLY 22:00Z (Vortag) .. 17:00Z

    def _cols(self, spacing_s, gap_at="2019-05-27T15:00:00", gap_s=120, extra_gap=None):
        rng = np.random.default_rng(7)
        s = int(np.datetime64("2019-05-26T22:00:05", "ns").astype(np.int64))
        e = int(np.datetime64("2019-05-27T16:59:50", "ns").astype(np.int64))
        t = np.arange(s, e, spacing_s * 10 ** 9, dtype=np.int64) + rng.integers(1, 900, size=1 + (e - s - 1) // (spacing_s * 10 ** 9)) * 10 ** 6
        g0 = int(np.datetime64(gap_at, "ns").astype(np.int64))
        t = t[(t < g0) | (t >= g0 + gap_s * 10 ** 9)]
        if extra_gap:
            a = int(np.datetime64(extra_gap[0], "ns").astype(np.int64)); t = t[(t < a) | (t >= a + extra_gap[1] * 10 ** 9)]
        n = len(t); side = np.where(np.arange(n) % 2, 1, -1).astype(np.int8)
        return {"ts": t, "price_ticks": (40000 + (np.arange(n) % 7)).astype(np.int64), "volume": np.ones(n, np.int64),
                "side": side, "side_tick": side, "side_cum": side}

    def test_natural_silence_rate_rule(self):
        t = np.arange(0, 1800, 60, dtype=np.int64) * 10 ** 9             # 30 Trades in 30 min
        g = [{"fromUtc": "1970-01-01T00:30:00Z", "seconds": 120.0}]
        self.assertEqual(tickdb2.natural_silence(t, g)[0]["expectedTradesInGap"], 2.0)
        self.assertIsNone(tickdb2.natural_silence(np.arange(0, 1800, 5, dtype=np.int64) * 10 ** 9, g))   # 360 Trades -> 24 erwartet

    def test_thin_holiday_becomes_thin_market_only_when_stable(self):
        cols = self._cols(40, gap_s=40)
        r = tickdb2.assess(cols, self.DAY, 0.25, True, dict(self.EV, apiStable=True))
        self.assertEqual(r["status"], "COMPLETE_THIN_MARKET", r["statusReasons"])
        self.assertTrue(r["thinMarket"])
        r = tickdb2.assess(cols, self.DAY, 0.25, True, dict(self.EV))                  # nicht zweimal geladen
        self.assertEqual(r["status"], "PARTIAL")
        self.assertIsNone(r["thinMarket"])

    def test_dense_day_gap_stays_partial(self):
        r = tickdb2.assess(self._cols(5), self.DAY, 0.25, True, dict(self.EV, apiStable=True))
        self.assertEqual(r["status"], "PARTIAL")

    def test_other_reason_keeps_partial(self):
        cols = self._cols(40, gap_s=40, extra_gap=("2019-05-27T00:00:00", 2400))             # innere Luecke 40 min ausserhalb NY
        r = tickdb2.assess(cols, self.DAY, 0.25, True, dict(self.EV, apiStable=True))
        self.assertEqual(r["status"], "PARTIAL", r["statusReasons"])

    def test_research_does_not_use_thin_days(self):
        sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "genesis-engine"))
        import pulse_p1
        self.assertNotIn("COMPLETE_THIN_MARKET", pulse_p1.GOOD)
        self.assertIn("COMPLETE_THIN_MARKET", tickdb2.DONE_STATUSES)


class StorageGuardTests(unittest.TestCase):
    def test_reserve_and_staging_cap(self):
        tmp = tempfile.mkdtemp(prefix="sg_test_")
        try:
            d = storage_guard.drive_of(tmp)
            free = storage_guard.free_bytes(tmp)
            self.assertEqual(storage_guard.check([(tmp, 0)], {d: 0}), [])
            self.assertTrue(storage_guard.check([(tmp, 0)], {d: free / 1e9 + 1})[0].startswith(f"Laufwerk {d}"))
            open(os.path.join(tmp, "r.ndjson"), "wb").write(b"x" * 2000)
            self.assertTrue(any("Staging" in p for p in storage_guard.check([], {}, staging=tmp, temp_cap_gb=1e-6)))
        finally:
            shutil.rmtree(tmp, ignore_errors=True)


class Calendar2019To2021Tests(unittest.TestCase):
    def test_holidays_2019_2021(self):
        exp = {date(2019, 5, 27): ("EARLY", "17:00"), date(2019, 7, 3): ("EARLY", "17:15"), date(2019, 12, 25): ("CLOSED", None),
               date(2020, 4, 10): ("CLOSED", None), date(2020, 7, 3): ("EARLY", "17:00"), date(2020, 12, 24): ("EARLY", "18:15"),
               date(2021, 4, 2): ("EARLY", "13:15"), date(2021, 12, 24): ("CLOSED", None), date(2021, 7, 5): ("EARLY", "17:00")}
        for d, (kind, end_utc) in exp.items():
            s = globex.session(d)
            self.assertEqual(s.kind, kind, d)
            if end_utc:
                self.assertEqual(s.end_utc.strftime("%H:%M"), end_utc, d)
        self.assertEqual(globex.session(date(2021, 12, 31)).kind, "REGULAR")
        self.assertEqual(globex.session(date(2021, 6, 18)).kind, "REGULAR")     # Juneteenth erst ab 2022
        self.assertEqual(globex.session(date(2020, 6, 10)).note, "")              # in der Tabelle

    def test_daily_halt_until_june_2021(self):
        self.assertEqual(len(globex.scheduled_halts(date(2021, 6, 25))), 1)
        self.assertEqual(globex.scheduled_halts(date(2021, 6, 28)), [])
        a, b, _ = globex.scheduled_halts(date(2020, 1, 15))[0]                  # Winter: 16:14 ET = 21:14 UTC
        self.assertEqual((a, b), ("2020-01-15T21:14:00Z", "2020-01-15T21:31:00Z"))
        self.assertEqual(globex.scheduled_halts(date(2020, 11, 27)), [])         # Fruehschluss 13:15 -> keine Pause

    def _cols(self, ts_ns):
        n = len(ts_ns)
        return {"ts": np.array(ts_ns, dtype="int64").astype("datetime64[ns]"), "price_ticks": np.full(n, 40000, dtype="int64"),
                "volume": np.ones(n, dtype="int64"), "side": np.ones(n, dtype="int64")}

    def test_daily_halt_is_not_a_data_gap(self):
        d = date(2020, 6, 10); s = globex.session(d)
        a = int(s.start_utc.timestamp()) * 10 ** 9; e = int(s.end_utc.timestamp()) * 10 ** 9
        h0 = int(globex.to_utc(d, globex.time(16, 15)).timestamp()) * 10 ** 9
        h1 = int(globex.to_utc(d, globex.time(16, 30)).timestamp()) * 10 ** 9
        ts = [t for t in range(a + 137_000_123, e, 1_900_000_007) if not (h0 <= t < h1)]
        r = tickdb2.assess(self._cols(ts), d, 0.25, True, {"rollWindow": False, "contractVerified": True, "dataTypeVerified": True, "replayEndProven": True})
        self.assertEqual(r["status"], "COMPLETE_SINGLE_SOURCE", r["statusReasons"])
        self.assertTrue(r.get("knownOutages") and "Tagespause" in r["knownOutages"][0]["outage"], r.get("knownOutages"))

    def test_source_cap_hour_marks_partial(self):
        H = 3600 * 10 ** 9; base = 1608800400 * 10 ** 9 // H * H               # volle Stunde
        ts = [base + i * 40_000_000 for i in range(10_000)]                     # 10.000 Trades in 400 s, Rest der Stunde leer
        ts += [base + H + i * 10 ** 9 for i in range(100)]
        caps = tickdb2.source_cap_hours(np.array(ts, dtype="int64").astype("datetime64[ns]"))
        self.assertEqual(len(caps), 1)
        self.assertEqual(caps[0]["trades"], 10_000)
        full = [base + i * 360_000_000 for i in range(10_000)]                  # 10.000 Trades ueber die ganze Stunde -> kein Befund
        self.assertEqual(tickdb2.source_cap_hours(np.array(full, dtype="int64").astype("datetime64[ns]")), [])

    def _jump_day(self, n_jumps=1):
        d = date(2020, 6, 10); s = globex.session(d)
        a = int(s.start_utc.timestamp()) * 10 ** 9; e = int(s.end_utc.timestamp()) * 10 ** 9
        h0 = int(globex.to_utc(d, globex.time(16, 15)).timestamp()) * 10 ** 9
        h1 = int(globex.to_utc(d, globex.time(16, 30)).timestamp()) * 10 ** 9
        ts = [t for t in range(a + 137_000_123, e, 1_900_000_007) if not (h0 <= t < h1)]
        c = self._cols(ts); pr = c["price_ticks"]
        pr[len(ts) // 3:] -= 500                                                 # Sprung -500 Ticks, Niveau bleibt
        if n_jumps == 2:
            pr[2 * len(ts) // 3:] += 450
        return d, c

    def test_jump_review_releases_only_exact_reviewed_jumps(self):
        ev = {"rollWindow": True, "contractVerified": True, "dataTypeVerified": True, "replayEndProven": True}
        d, c = self._jump_day()
        r = tickdb2.assess(c, d, 0.25, True, ev)
        self.assertEqual(r["status"], "CONTRACT_UNCERTAIN")
        j = r["priceJumps"]; self.assertEqual(len(j), 1)
        good = {"reviewer": "test", "jumps": [dict(j[0], verdict="MARKET_EVENT", why="Limit-Down-Eroeffnung")]}
        r2 = tickdb2.assess(c, d, 0.25, True, dict(ev, jumpReview=good))
        self.assertEqual(r2["status"], "COMPLETE_SINGLE_SOURCE", r2["statusReasons"])
        self.assertEqual(r2["priceJumps"], j)                                      # Sprung bleibt dokumentiert
        bad_ticks = {"jumps": [dict(j[0], ticks=j[0]["ticks"] + 1, verdict="MARKET_EVENT", why="x")]}
        no_why = {"jumps": [dict(j[0], verdict="MARKET_EVENT")]}
        other = {"jumps": [dict(j[0], verdict="BAD_PRINT", why="x")]}
        for rv in (bad_ticks, no_why, other, {"jumps": "x"}, "x"):
            self.assertEqual(tickdb2.assess(c, d, 0.25, True, dict(ev, jumpReview=rv))["status"], "CONTRACT_UNCERTAIN", rv)
        d, c2 = self._jump_day(2)                                                  # zweiter, ungepruefter Sprung
        self.assertEqual(tickdb2.assess(c2, d, 0.25, True, dict(ev, jumpReview=good))["status"], "CONTRACT_UNCERTAIN")

    def test_covid_halts_are_known_market_events(self):
        self.assertTrue(globex.KNOWN_OUTAGES[date(2020, 3, 16)][0][2].startswith("Marktereignis"))


class ResourceGuardTests(unittest.TestCase):
    def setUp(self):
        import resource_guard as rg
        self.rg = rg
        self.tmp = tempfile.mkdtemp()
        self.lim = rg.limits(total_bytes=32 * 1024 ** 3, logical_cpus=24)

    def test_limits_follow_hardware(self):
        L = self.lim
        self.assertAlmostEqual(L["researchBudgetBytes"] / L["totalBytes"], 0.60, places=2)
        self.assertAlmostEqual(L["minFreeBytes"] / L["totalBytes"], 0.25, places=2)
        self.assertEqual(L["maxWorkers"], 4)
        self.assertLessEqual(L["perProcessBytes"] * L["maxWorkers"], L["researchBudgetBytes"])
        self.assertLess(L["duckdbMemoryBytes"], L["perProcessBytes"])
        small = self.rg.limits(total_bytes=8 * 1024 ** 3, logical_cpus=4)
        self.assertEqual(small["maxWorkers"], 1)

    def _guard(self, mem):
        return self.rg.ResearchGuard("t", state_dir=self.tmp, mem_fn=mem, sleep_fn=lambda s: None, lim=self.lim, log=lambda m: None)

    def test_pause_then_resume_when_memory_returns(self):
        GB = 1024 ** 3
        seq = iter([(4 * GB, 0), (5 * GB, 0), (20 * GB, 0)])      # 4/5 GB frei < 25 % von 32 -> Pause, dann frei
        with self._guard(lambda: next(seq)) as g:
            g.check()
            self.assertEqual(g.pauses, 1)
            self.assertEqual(g.status, "RUNNING")

    def test_hard_pressure_aborts_and_keeps_checkpoint(self):
        GB = 1024 ** 3
        with self.assertRaises(self.rg.GuardAbort):
            with self._guard(lambda: (2 * GB, 0)) as g:
                g.done("2026-01-02", {"n": 1})
                g.check()
        ck = json.load(open(os.path.join(self.tmp, "checkpoints", "t.json")))
        self.assertIn("2026-01-02", ck["done"])
        reg = self.rg.registered(self.tmp)
        self.assertEqual(reg[0]["status"], "ABGEBROCHEN")

    def test_research_budget_exceeded_pauses(self):
        GB = 1024 ** 3
        seq = iter([(20 * GB, 25 * GB), (20 * GB, 1 * GB)])        # Forschung 25 GB > 60 % Budget -> Pause
        with self._guard(lambda: next(seq)) as g:
            g.check()
            self.assertEqual(g.pauses, 1)

    def test_iter_days_resumes_from_checkpoint(self):
        GB = 1024 ** 3
        base = os.path.join(self.tmp, "db", "MNQ", "MNQ.CONT", "2026")
        os.makedirs(base)
        for d in ("2026-01-02", "2026-01-05", "2026-01-06"):
            pq.write_table(pa.table({"x": [1]}), os.path.join(base, d + ".parquet"))
        with self._guard(lambda: (20 * GB, 0)) as g:
            for day, _ in g.iter_days(os.path.join(self.tmp, "db"), "2026-01-01", "2026-12-31"):
                g.done(day); break
        with self._guard(lambda: (20 * GB, 0)) as g:
            rest = [d for d, _ in g.iter_days(os.path.join(self.tmp, "db"), "2026-01-01", "2026-12-31")]
        self.assertEqual(rest, ["2026-01-05", "2026-01-06"])

    def test_stop_file_aborts(self):
        GB = 1024 ** 3
        with self.assertRaises(self.rg.GuardAbort):
            with self._guard(lambda: (20 * GB, 0)) as g:
                open(g.stop_path, "w").write("x")
                g.check()

    def test_duck_connection_is_limited(self):
        GB = 1024 ** 3
        with self._guard(lambda: (20 * GB, 0)) as g:
            con = g.duck()
            mem = con.execute("select current_setting('memory_limit')").fetchone()[0]
            thr = con.execute("select current_setting('threads')").fetchone()[0]
        self.assertTrue(mem.endswith("GiB") or mem.endswith("MiB") or mem.endswith("GB") or mem.endswith("MB"), mem)
        self.assertEqual(int(thr), self.lim["threadsPerWorker"])

    def test_clean_exit_archives_entry_abort_stays_visible(self):
        GB = 1024 ** 3
        with self._guard(lambda: (20 * GB, 0)) as g:
            g.check()
        self.assertEqual(self.rg.registered(self.tmp), [])                       # FERTIG -> Archiv
        arch = os.path.join(self.tmp, "procs", self.rg.ARCHIVE_SUBDIR, os.path.basename(g.reg_path))
        with open(arch, encoding="utf-8") as fh:
            self.assertEqual(json.load(fh)["status"], "FERTIG")
        with self.assertRaises(self.rg.GuardAbort):
            with self._guard(lambda: (2 * GB, 0)) as g2:
                g2.check()
        self.assertEqual([r["status"] for r in self.rg.registered(self.tmp)], ["ABGEBROCHEN"])   # bleibt sichtbar

    def test_dead_entries_are_archived_on_enter_live_ones_stay(self):
        GB = 1024 ** 3
        d = os.path.join(self.tmp, "procs"); os.makedirs(d, exist_ok=True)
        p = subprocess.Popen([sys.executable, "-c", "pass"]); p.wait()               # gesichert tote PID
        with open(os.path.join(d, f"alt-{p.pid}.json"), "w", encoding="utf-8") as fh:
            json.dump({"name": "alt", "pid": p.pid, "createTime": 1.0, "status": "RUNNING"}, fh)
        with self._guard(lambda: (20 * GB, 0)) as g:
            names = [r["name"] for r in self.rg.registered(self.tmp)]
            self.assertEqual(names, ["t"])                                          # nur der eigene, lebende Eintrag
            self.assertTrue(os.path.exists(os.path.join(d, self.rg.ARCHIVE_SUBDIR, f"alt-{p.pid}.json")))
            self.assertEqual(self.rg.archive_dead(self.tmp), 0)                     # lebender Prozess wird nie verschoben

    def test_read_day_refuses_oversized_table(self):
        GB = 1024 ** 3
        p = os.path.join(self.tmp, "x.parquet"); pq.write_table(pa.table({"a": list(range(1000))}), p)
        lim = dict(self.lim, perProcessBytes=1000)
        g = self.rg.ResearchGuard("t2", state_dir=self.tmp, mem_fn=lambda: (20 * GB, 0), sleep_fn=lambda s: None, lim=lim, log=lambda m: None)
        with g:
            with self.assertRaises(self.rg.GuardAbort):
                g.read_day(p, ["a"])


class DownloadManagerTests(unittest.TestCase):
    def setUp(self):
        import dlm
        self.dlm = dlm
        self.tmp = tempfile.mkdtemp(prefix="dlm_test_")
        here = os.path.dirname(os.path.abspath(__file__))
        self.cfg = {"from": "2026-12-01", "to": "2026-12-04", "instrument": "MNQ", "contract": "auto", "speed": "max",
                    "probeExe": [sys.executable, "-I", os.path.join(here, "fake_probe.py")],
                    "tickdbRoot": os.path.join(self.tmp, "db"), "stateDir": os.path.join(self.tmp, "state"),
                    "python": sys.executable, "collectorScript": "unused", "backoffSeconds": [0], "maxRetries": 1,
                    "minFreeGB": 0, "rawRetention": "ticks_only", "order": "oldest_first",
                    "demoStatusFiles": [], "atasCacheDir": None}
        self.cp = os.path.join(self.tmp, "dm.json"); json.dump(self.cfg, open(self.cp, "w"))

    def tearDown(self):
        os.environ.pop("FAKE_PROBE_MODE", None)
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _state(self):
        return json.load(open(os.path.join(self.cfg["stateDir"], "download_state.json"), encoding="utf-8"))

    def test_run_resume_and_raw_reduction(self):
        self.assertEqual(self.dlm.main(["run", "--config", self.cp, "--max-days", "2"]), 0)
        st = self._state()
        self.assertEqual(st["days"]["2026-12-01"]["status"], "COMPLETE")
        self.assertEqual(st["days"]["2026-12-02"]["status"], "COMPLETE")
        self.assertEqual(st["days"]["2026-12-03"]["status"], "MISSING")
        self.assertIn("dom.ndjson", st["days"]["2026-12-01"]["rawRetention"]["removed"])
        n_att = len(st["days"]["2026-12-01"]["attempts"])
        self.assertEqual(self.dlm.main(["run", "--config", self.cp]), 0)          # Wiederaufnahme
        st = self._state()
        self.assertEqual(len(st["days"]["2026-12-01"]["attempts"]), n_att)        # fertiger Tag nicht erneut
        self.assertTrue(all(st["days"][d]["status"] == "COMPLETE" for d in ("2026-12-03", "2026-12-04")))

    def test_api_source_runs_days_via_request_files_into_continuous_db(self):
        import threading
        api = os.path.join(self.tmp, "api"); os.makedirs(os.path.join(api, "requests"))
        stop = threading.Event()

        def fake_probe():                       # spielt die FOB API-Probe 1.2.0: Auftrag annehmen, Ticks + Ergebnis schreiben
            os.makedirs(os.path.join(api, "results"), exist_ok=True)
            while not stop.is_set():
                for f in os.listdir(os.path.join(api, "requests")):
                    if not f.endswith(".json"):
                        continue
                    p = os.path.join(api, "requests", f); r = json.load(open(p))
                    os.replace(p, p + ".taken")
                    if r["instrument"] != "MNQ":
                        continue
                    w = r["windows"][0]
                    a = datetime.strptime(w["from"], "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)
                    b = datetime.strptime(w["to"], "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)
                    tf = "ticks_" + r["id"].replace("-", "_") + ".ndjson"
                    with open(os.path.join(api, tf), "wb") as o:     # Format + CRLF wie FobApiProbe 1.2.0
                        t = a + timedelta(seconds=1); k = 0
                        while t < b:
                            k += 1; sd = "Buy" if k % 3 else "Sell"
                            o.write((f'{{"t":"{t.strftime("%Y-%m-%dT%H:%M:%S")}.{k % 10000000:07d}Z","p":{27000 + (k % 7) * 0.25:.2f},'
                                     f'"v":{1 + k % 4},"d":"{sd}","td":"{sd}","cd":"Buy"}}\r\n').encode())
                            t += timedelta(seconds=30)
                    rid = "".join(ch if ch.isalnum() else "_" for ch in r["id"])
                    json.dump({"probe": "fake", "instrument": "MNQ", "tickSize": 0.25, "isReplay": False, "result": "fertig",
                               "steps": [{"tickFile": tf, "answered": True, "seconds": 1.0, "errors": [],
                                          "requestedFromUtc": w["from"], "requestedToUtc": w["to"]}]},
                              open(os.path.join(api, "results", rid + ".json"), "w"))
                stop.wait(0.05)

        th = threading.Thread(target=fake_probe, daemon=True); th.start()
        try:
            open(os.path.join(api, "ticks_fremd_alt.ndjson"), "w").write("{}\n")      # fremde Altdatei: nie anfassen
            cfg = dict(self.cfg, source="api", apiDir=api, apiPollSeconds=0.05, apiTimeoutSeconds=20,
                       tickdbRoot=os.path.join(self.tmp, "cont"), to="2026-12-02", forwardFrom=None,
                       backupRoot=self.backup if hasattr(self, "backup") else os.path.join(self.tmp, "bk"),
                       auditDir=os.path.join(self.tmp, "audit"), auditDays=["2026-12-02"], reservesGB={"*": 0},
                       needPerDayGB={"db": 0, "backup": 0, "staging": 0})
            for k in ("probeExe", "python", "collectorScript"):
                cfg.pop(k)
            json.dump(cfg, open(self.cp, "w"))
            self.assertEqual(self.dlm.main(["run", "--config", self.cp]), 0)
        finally:
            stop.set(); th.join(2)
        st = self._state()
        for day in ("2026-12-01", "2026-12-02"):
            d = st["days"][day]
            self.assertEqual(d["status"], "COMPLETE_SINGLE_SOURCE", d.get("statusReasons") or d.get("lastError"))
            self.assertEqual(d["contract"], "MNQ.CONT")
            self.assertTrue(d["rawRetired"], d.get("rawKeptBecause"))
            for root in ("cont", "bk"):
                man = os.path.join(self.tmp, root, "MNQ", "MNQ.CONT", "2026", day + ".manifest.json")
                self.assertTrue(tickdb2.verify_day(os.path.join(self.tmp, root), man)["ok"])
            self.assertTrue(json.load(open(man))["verification"]["rawRoundTripIdentical"])
        left = [f for f in os.listdir(api) if f.startswith("ticks_")]
        self.assertEqual(left, ["ticks_fremd_alt.ndjson"])                 # nur die eigenen Rohdateien sind weg
        staged = [f for dp, _, fs in os.walk(os.path.join(api, "_genesis_staging")) for f in fs]
        self.assertTrue(staged and all(f == "job.json" for f in staged))
        self.assertEqual(len([f for f in os.listdir(os.path.join(self.tmp, "audit")) if f.endswith(".zst")]), 1)

    def test_api_import_resumes_from_staging_after_crash_without_new_request(self):
        api = os.path.join(self.tmp, "api"); stg = os.path.join(api, "_genesis_staging")
        job = tickdb2.Job(stg, "crashed1")
        raw = _raw_lines(n=2600, start=datetime(2026, 11, 30, 23, 0, 1, tzinfo=timezone.utc)).replace(b"\r\n", b"\n")
        # 2600 s reichen nicht fuer den ganzen Tag -> Status egal; es geht um Wiederaufnahme ohne neuen Auftrag
        os.makedirs(job.dir); open(os.path.join(job.dir, "ticks_crash.ndjson"), "wb").write(raw)
        job.set("RAW_COMPLETE", day="2026-12-01", contract="MNQ.CONT", rawFile="ticks_crash.ndjson",
                result={"probe": "fake", "instrument": "MNQ", "tickSize": 0.25, "isReplay": False,
                        "step": {"answered": True, "requestedFromUtc": "2026-11-30T23:00:00Z", "requestedToUtc": "2026-12-01T22:00:00Z"}})
        job.set("PARSING")                                                   # Absturz mitten im Import
        cfg = dict(self.cfg, source="api", apiDir=api, apiPollSeconds=0.05, apiTimeoutSeconds=0.3, maxRetries=0,
                   tickdbRoot=os.path.join(self.tmp, "cont"), backupRoot=os.path.join(self.tmp, "bk"), to="2026-12-01",
                   forwardFrom=None, reservesGB={"*": 0}, needPerDayGB={"db": 0, "backup": 0, "staging": 0})
        json.dump(cfg, open(self.cp, "w"))
        self.assertEqual(self.dlm.main(["run", "--config", self.cp]), 0)
        d = self._state()["days"]["2026-12-01"]
        self.assertNotIn("attempts", d)                                     # kein neuer API-Auftrag
        self.assertFalse(os.path.isdir(os.path.join(api, "requests")))
        self.assertEqual(d["trades"], 2600)
        self.assertTrue(d["rawRetired"], d.get("rawKeptBecause"))
        m = json.load(open(os.path.join(self.tmp, "cont", "MNQ", "MNQ.CONT", "2026", "2026-12-01.manifest.json")))
        self.assertEqual(m["qualityChecks"]["Q12_lossless"]["result"], "PASS")
        self.assertEqual(m["qualityChecks"]["completeness"]["vsExchange"][:12], "NICHT BELEGB")

    def test_api_import_resumes_when_crash_happened_while_waiting_for_the_answer(self):
        api = os.path.join(self.tmp, "api"); stg = os.path.join(api, "_genesis_staging")
        rid = "dlm-MNQ.CONT-2026-12-01-20261223T000000Z"; safe = "".join(ch if ch.isalnum() else "_" for ch in rid)
        job = tickdb2.Job(stg, safe)
        job.set("RAW_DOWNLOADING", day="2026-12-01", contract="MNQ.CONT", request=rid, requestUtc="2026-12-23T00:00:00Z")
        os.makedirs(os.path.join(api, "results"))
        open(os.path.join(api, "ticks_w.ndjson"), "wb").write(_raw_lines(n=100, start=datetime(2026, 12, 1, 14, 0, tzinfo=timezone.utc)))
        json.dump({"probe": "fake", "instrument": "MNQ", "tickSize": 0.25, "isReplay": False, "result": "fertig",
                   "steps": [{"tickFile": "ticks_w.ndjson", "answered": True, "errors": [],
                              "requestedFromUtc": "2026-11-30T23:00:00Z", "requestedToUtc": "2026-12-01T22:00:00Z"}]},
                  open(os.path.join(api, "results", safe + ".json"), "w"))
        cfg = dict(self.cfg, source="api", apiDir=api, apiPollSeconds=0.05, apiTimeoutSeconds=2, maxRetries=0,
                   tickdbRoot=os.path.join(self.tmp, "cont"), backupRoot=os.path.join(self.tmp, "bk"), to="2026-12-01",
                   forwardFrom=None, reservesGB={"*": 0}, needPerDayGB={"db": 0, "backup": 0, "staging": 0})
        json.dump(cfg, open(self.cp, "w"))
        self.assertEqual(self.dlm.main(["run", "--config", self.cp]), 0)
        d = self._state()["days"]["2026-12-01"]
        self.assertEqual(d["trades"], 100, d.get("lastError"))
        self.assertEqual(d["job"], safe)
        self.assertFalse(os.path.isdir(os.path.join(api, "requests")))       # kein neuer Auftrag geschrieben
        self.assertFalse(os.path.exists(os.path.join(api, "ticks_w.ndjson")))

    def test_api_source_unclaimed_request_is_withdrawn(self):
        api = os.path.join(self.tmp, "api")
        cfg = dict(self.cfg, source="api", apiDir=api, apiPollSeconds=0.05, apiTimeoutSeconds=0.3, maxRetries=0,
                   tickdbRoot=os.path.join(self.tmp, "cont"), to="2026-12-01", forwardFrom=None)
        json.dump(cfg, open(self.cp, "w"))
        self.dlm.main(["run", "--config", self.cp])
        left = os.listdir(os.path.join(api, "requests"))
        self.assertTrue(left and all(f.endswith(".verfallen") for f in left))
        self.assertIn("nicht angenommen", self._state()["days"]["2026-12-01"]["lastError"]["why"])

    def test_partial_day_in_database_is_replaced_on_rerun(self):
        # Tag liegt als PARTIAL in der Datenbank (Luecke in der NY-Kernzeit) -> neuer Lauf ersetzt ihn (alte Datei gesichert)
        rec = os.path.join(self.tmp, "rec"); os.makedirs(rec)
        rows, t = [], datetime(2026, 11, 30, 23, 0, 1, tzinfo=timezone.utc)
        while t < datetime(2026, 12, 1, 22, 0, tzinfo=timezone.utc):
            if not (datetime(2026, 12, 1, 15, 0, tzinfo=timezone.utc) <= t < datetime(2026, 12, 1, 15, 5, tzinfo=timezone.utc)):
                rows.append((t.strftime("%Y-%m-%dT%H:%M:%S.0000000Z"), 27000.0, 1, "Sell"))
            t += timedelta(seconds=30)
        _rec(rec, "MNQZ6", rows)
        m = tickdb.ingest(self.cfg["tickdbRoot"], rec, "MNQZ6", date(2026, 12, 1), "atas_replay", "ticks", "100x",
                          "TradesAndGeneratedBestPrices", EV)
        self.assertEqual(m["status"], "PARTIAL")
        self.cfg["to"] = "2026-12-01"; json.dump(self.cfg, open(self.cp, "w"))
        self.assertEqual(self.dlm.main(["run", "--config", self.cp]), 0)
        d = self._state()["days"]["2026-12-01"]
        self.assertEqual(d["status"], "COMPLETE", d.get("lastError"))
        self.assertNotIn("redo", d)

    def test_save_state_retries_when_target_is_briefly_locked(self):
        real = os.replace; calls = []
        def flaky(a, b):
            calls.append(1)
            if len(calls) < 3:
                raise PermissionError(5, "Zugriff verweigert")
            return real(a, b)
        c = {"stateDir": os.path.join(self.tmp, "st")}
        with unittest.mock.patch.object(self.dlm.os, "replace", flaky), unittest.mock.patch.object(self.dlm.time, "sleep", lambda s: None):
            self.dlm.save_state(c, {"days": {}, "events": [], "paused": None})
        self.assertEqual(len(calls), 3)
        self.assertTrue(os.path.exists(os.path.join(self.tmp, "st", "download_state.json")))

    def test_missing_placeholder_file_is_replaced_on_rerun(self):
        # leere Antwort hat einen MISSING-Platzhalter geschrieben, Zustand ging verloren -> neuer Lauf ersetzt ihn statt zu pausieren
        rec = os.path.join(self.tmp, "rec"); os.makedirs(rec)
        rows, t = [], datetime(2026, 11, 30, 23, 0, 1, tzinfo=timezone.utc)
        while t < datetime(2026, 12, 1, 22, 0, tzinfo=timezone.utc):
            rows.append((t.strftime("%Y-%m-%dT%H:%M:%S.0000000Z"), 27000.0, 1, "Sell")); t += timedelta(seconds=30)
        _rec(rec, "MNQZ6", rows)
        tickdb.ingest(self.cfg["tickdbRoot"], rec, "MNQZ6", date(2026, 12, 1), "atas_replay", "ticks", "100x",
                      "TradesAndGeneratedBestPrices", EV)
        _, man = tickdb.day_paths(self.cfg["tickdbRoot"], "MNQ", "MNQZ6", date(2026, 12, 1))
        m = json.load(open(man, encoding="utf-8")); m["status"] = "MISSING"; json.dump(m, open(man, "w"))
        self.cfg["to"] = "2026-12-01"; json.dump(self.cfg, open(self.cp, "w"))
        self.assertEqual(self.dlm.main(["run", "--config", self.cp]), 0)
        st = self._state(); d = st["days"]["2026-12-01"]
        self.assertIsNone(st.get("paused"))
        self.assertEqual(d["status"], "COMPLETE", d.get("lastError"))

    def test_contract_uncertain_day_is_kept_not_redownloaded(self):
        # Datei liegt vor, nur Kontrakt-Zuordnung offen -> kein neuer Auftrag, keine Pause wegen "existiert bereits"
        rec = os.path.join(self.tmp, "rec"); os.makedirs(rec)
        rows, t = [], datetime(2026, 11, 30, 23, 0, 1, tzinfo=timezone.utc)
        while t < datetime(2026, 12, 1, 22, 0, tzinfo=timezone.utc):
            rows.append((t.strftime("%Y-%m-%dT%H:%M:%S.0000000Z"), 27000.0, 1, "Sell")); t += timedelta(seconds=30)
        _rec(rec, "MNQZ6", rows)
        tickdb.ingest(self.cfg["tickdbRoot"], rec, "MNQZ6", date(2026, 12, 1), "atas_replay", "ticks", "100x",
                      "TradesAndGeneratedBestPrices", EV)
        _, man = tickdb.day_paths(self.cfg["tickdbRoot"], "MNQ", "MNQZ6", date(2026, 12, 1))
        m = json.load(open(man, encoding="utf-8")); m["status"] = "CONTRACT_UNCERTAIN"; json.dump(m, open(man, "w"))
        self.cfg["to"] = "2026-12-01"; json.dump(self.cfg, open(self.cp, "w"))
        self.assertEqual(self.dlm.main(["run", "--config", self.cp]), 0)
        st = self._state(); d = st["days"]["2026-12-01"]
        self.assertEqual(d["status"], "CONTRACT_UNCERTAIN")
        self.assertNotIn("attempts", d)
        self.assertIsNone(st.get("paused"))

    def test_parquet_only_retention_removes_ticks_after_verification(self):
        self.cfg["rawRetention"] = "parquet_only"; json.dump(self.cfg, open(self.cp, "w"))
        self.assertEqual(self.dlm.main(["run", "--config", self.cp, "--max-days", "1"]), 0)
        d = self._state()["days"]["2026-12-01"]
        self.assertEqual(d["status"], "COMPLETE")
        self.assertIn("ticks.ndjson", d["rawRetention"]["removed"])
        man = [os.path.join(dp, f) for dp, _, fs in os.walk(self.cfg["tickdbRoot"]) for f in fs if f.endswith(".manifest.json")]
        self.assertTrue(man and self.dlm.tickdb.verify_day(self.cfg["tickdbRoot"], man[0])["ok"])

    def test_stale_stop_and_crashed_day_are_recovered(self):
        os.makedirs(self.cfg["stateDir"], exist_ok=True)
        open(os.path.join(self.cfg["stateDir"], "STOP"), "w").close()
        json.dump({"days": {"2026-12-01": {"day": "2026-12-01", "status": "DOWNLOADING"}}, "events": [], "paused": None},
                  open(os.path.join(self.cfg["stateDir"], "download_state.json"), "w"))
        self.assertEqual(self.dlm.main(["run", "--config", self.cp, "--max-days", "1"]), 0)
        st = self._state()
        self.assertEqual(st["days"]["2026-12-01"]["status"], "COMPLETE")
        kinds = [e["kind"] for e in st["events"]]
        self.assertIn("recover", kinds)
        self.assertFalse(os.path.exists(os.path.join(self.cfg["stateDir"], "STOP")))
        self.assertFalse(os.path.exists(os.path.join(self.cfg["stateDir"], "run.lock")))

    def test_second_run_is_refused_while_first_is_alive(self):
        os.makedirs(self.cfg["stateDir"], exist_ok=True)
        p = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(30)"])
        try:
            json.dump({"pid": p.pid, "sinceUtc": "x"}, open(os.path.join(self.cfg["stateDir"], "run.lock"), "w"))
            self.assertEqual(self.dlm.main(["run", "--config", self.cp, "--max-days", "1"]), 11)
        finally:
            p.kill(); p.wait()
        self.assertEqual(self.dlm.main(["run", "--config", self.cp, "--max-days", "1"]), 0)   # toter Lock -> uebernommen

    def test_systematic_error_pauses_immediately(self):
        os.environ["FAKE_PROBE_MODE"] = "contract"
        self.assertEqual(self.dlm.main(["run", "--config", self.cp]), 10)
        st = self._state()
        self.assertIn("systematisch", st["paused"])
        self.assertEqual(len(st["days"]["2026-12-01"]["attempts"]), 1)            # keine Wiederholung
        self.assertNotIn("attempts", st["days"]["2026-12-02"])
        self.assertEqual(self.dlm.main(["run", "--config", self.cp]), 10)          # bleibt pausiert

    def test_same_transient_error_on_two_days_pauses(self):
        os.environ["FAKE_PROBE_MODE"] = "transient"
        self.assertEqual(self.dlm.main(["run", "--config", self.cp]), 10)
        st = self._state()
        self.assertEqual(len(st["days"]["2026-12-01"]["attempts"]), 2)            # 1 + maxRetries
        self.assertEqual(len(st["days"]["2026-12-02"]["attempts"]), 1)
        self.assertIn("derselbe Fehler", st["paused"])
        self.assertNotIn("attempts", st["days"]["2026-12-03"])

    def _run_with_source_errors(self, n_errors, max_days=None):
        calls, orig = [], self.dlm.run_day

        def fake(c, st, d, dry):
            calls.append(d["day"])
            if len(calls) <= n_errors:
                raise self.dlm.tickdb2.SourceDataError("Menge <= 0 oder zu gross")
            return orig(c, st, d, dry)
        self.dlm.run_day = fake
        try:
            args = ["run", "--config", self.cp] + (["--max-days", str(max_days)] if max_days else [])
            return self.dlm.main(args), calls
        finally:
            self.dlm.run_day = orig

    def test_source_data_error_marks_day_and_continues(self):
        rc, calls = self._run_with_source_errors(1, max_days=1)
        self.assertEqual(rc, 0)
        st = self._state()
        self.assertIsNone(st["paused"])
        self.assertEqual(st["days"][calls[0]]["status"], "SOURCE_INVALID")
        self.assertEqual(st["days"][calls[0]]["lastError"]["kind"], "source")
        self.assertEqual(calls.count(calls[0]), 1)                                    # keine Wiederholung
        self.assertEqual(st["days"][calls[1]]["status"], "COMPLETE")                 # Warteschlange laeuft weiter
        rc, calls2 = self._run_with_source_errors(0, max_days=1)                     # bleibt erledigt, kein neuer Versuch
        self.assertNotIn(calls[0], calls2)

    def test_same_source_error_on_two_days_pauses(self):
        rc, calls = self._run_with_source_errors(2)
        self.assertEqual(rc, 10)
        st = self._state()
        self.assertEqual(st["days"][calls[0]]["status"], "SOURCE_INVALID")
        self.assertIn("derselbe Fehler", st["paused"])
        self.assertNotEqual(st["days"][calls[1]]["status"], "SOURCE_INVALID")
        self.assertEqual(len(calls), 2)

    def test_other_ingest_error_still_pauses_as_systematic(self):
        orig = self.dlm.run_day
        self.dlm.run_day = lambda c, st, d, dry: (_ for _ in ()).throw(ValueError("Zeilen 3 != gelesene Trades 2"))
        try:
            self.assertEqual(self.dlm.main(["run", "--config", self.cp]), 10)
        finally:
            self.dlm.run_day = orig
        self.assertIn("systematischer Fehler", self._state()["paused"])

    def test_live_guard_blocks_start(self):
        c = self.dlm.load_cfg(self.cp)
        c["liveGuard"] = {"weekdays": [0, 1, 2, 3, 4], "blockedUtc": [["07:30", "21:15"]]}
        t = datetime(2026, 12, 15, 7, 0, tzinfo=timezone.utc)   # Di 07:00, Auftrag 45 min -> beruehrt 07:30
        self.assertIsNotNone(self.dlm.in_blocked_window(c, t, timedelta(minutes=45)))
        self.assertIsNone(self.dlm.in_blocked_window(c, t, timedelta(minutes=20)))
        self.assertIsNone(self.dlm.in_blocked_window(c, datetime(2026, 12, 19, 10, 0, tzinfo=timezone.utc), timedelta(hours=1)))  # Samstag

    def test_plan_marks_closed_and_unknown_contract(self):
        c = self.dlm.load_cfg(self.cp); c["from"] = "2026-12-24"; c["to"] = "2026-12-28"; c["forwardFrom"] = None
        p = {x["day"]: x for x in self.dlm.plan_days(c)}
        self.assertEqual(p["2026-12-25"]["kind"], "CLOSED")
        self.assertEqual(p["2026-12-24"]["kind"], "EARLY")
        self.assertEqual(p["2026-12-28"]["contract"], "MNQH7")

    def test_forward_days_are_never_planned(self):
        c = self.dlm.load_cfg(self.cp); c["from"] = "2026-12-10"; c["to"] = "2026-12-22"
        days = [x["day"] for x in self.dlm.plan_days(c)]
        self.assertEqual(max(days), "2026-12-11")          # forwardFrom 2026-12-14 (Mo) -> letzter historischer Tag Fr 11.12.
        self.assertNotIn("2026-12-14", days)

    def test_demo_guard_blocks_on_open_position_only_when_fresh(self):
        stp = os.path.join(self.tmp, "pulse-guard", "status.json"); os.makedirs(os.path.dirname(stp))
        c = self.dlm.load_cfg(self.cp); c["demoStatusFiles"] = [stp]
        now = datetime(2026, 12, 22, 23, 0, tzinfo=timezone.utc)
        json.dump({"utc": "2026-12-22T22:58:00Z", "phase": "Long"}, open(stp, "w"))
        self.assertIn("Position offen", self.dlm.demo_busy(c, now))
        json.dump({"utc": "2026-12-22T22:58:00Z", "phase": "Flat"}, open(stp, "w"))
        self.assertIsNone(self.dlm.demo_busy(c, now))
        json.dump({"utc": "2026-12-22T20:00:00Z", "phase": "Long"}, open(stp, "w"))   # alt -> Strategie laeuft nicht
        self.assertIsNone(self.dlm.demo_busy(c, now))
        open(stp, "w").write("{kaputt")
        self.assertIn("fail-closed", self.dlm.demo_busy(c, now))

    def test_run_stops_before_day_when_demo_position_open(self):
        stp = os.path.join(self.tmp, "atas-demo", "status.json"); os.makedirs(os.path.dirname(stp))
        json.dump({"updatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"), "phase": "Short"}, open(stp, "w"))
        cfg = dict(self.cfg, demoStatusFiles=[stp]); json.dump(cfg, open(self.cp, "w"))
        self.assertEqual(self.dlm.main(["run", "--config", self.cp]), 0)
        st = self._state()
        self.assertTrue(all(d["status"] != "COMPLETE" for d in st["days"].values()))
        self.assertTrue(any(e["kind"] == "demo-guard" for e in st["events"]))

    def test_report_lists_quality_per_day(self):
        self.assertEqual(self.dlm.main(["run", "--config", self.cp, "--max-days", "1"]), 0)
        out = os.path.join(self.tmp, "rep")
        self.assertEqual(self.dlm.main(["report", "--config", self.cp, "--out", out]), 0)
        md = open(os.path.join(out, "quality.md"), encoding="utf-8").read()
        self.assertIn("2026-12-01 | MNQZ6 | COMPLETE", md)


class ApiResultReadTests(unittest.TestCase):
    """2021-02-22: Lesen der Ergebnisdatei blockierte das Umbenennen .tmp -> .json der Probe -> Download wartete endlos."""
    def setUp(self):
        import dlm
        self.dlm = dlm
        self.tmp = tempfile.mkdtemp()
        self.c = {"apiDir": self.tmp}
        self.rid = "dlm-MNQ.CONT-2021-02-22-20261223T191452Z"
        os.makedirs(os.path.join(self.tmp, "requests", "done")); os.makedirs(os.path.join(self.tmp, "results"))
        self.res = os.path.join(self.tmp, "results", dlm._safe_id(self.rid) + ".json")

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def _write(self, path, obj, age=120):
        with open(path, "w", encoding="utf-8") as f:
            json.dump(obj, f)
        t = time.time() - age
        os.utime(path, (t, t))

    def test_finished_tmp_rescue_only_with_proof(self):
        fin = {"result": "fertig", "requestId": self.dlm._safe_id(self.rid), "finishedUtc": "2026-12-23T19:15:00Z", "instrument": "MNQ"}
        self._write(self.res, {k: v for k, v in fin.items() if k not in ("result", "finishedUtc")})
        self._write(self.res + ".tmp", fin)
        self.assertIsNone(self.dlm._finished_tmp(self.c, self.rid, self.res))           # kein Fertig-Nachweis der Probe
        open(os.path.join(self.tmp, "requests", "done", self.rid + ".fertig.20261223T191500Z.json"), "w").close()
        self.assertEqual(self.dlm._finished_tmp(self.c, self.rid, self.res), fin)
        self._write(self.res + ".tmp", fin, age=0)
        self.assertIsNone(self.dlm._finished_tmp(self.c, self.rid, self.res))           # zu frisch (Probe schreibt evtl. noch)
        self._write(self.res + ".tmp", dict(fin, result="fehler"))
        self.assertIsNone(self.dlm._finished_tmp(self.c, self.rid, self.res))
        self._write(self.res + ".tmp", dict(fin, requestId="anderer_auftrag"))
        self.assertIsNone(self.dlm._finished_tmp(self.c, self.rid, self.res))
        with open(self.res + ".tmp", "w") as f:
            f.write('{"result": "fer')                                                 # unvollstaendig
        os.utime(self.res + ".tmp", (time.time() - 120,) * 2)
        self.assertIsNone(self.dlm._finished_tmp(self.c, self.rid, self.res))


class CommandCenterTests(unittest.TestCase):
    def test_closed_days_are_not_missing_and_compression_from_manifests(self):
        import json
        import tempfile
        import download_monitor as dm
        t = tempfile.mkdtemp()
        cfg = {"source": "api", "instrument": "MNQ", "apiInstrument": "MNQ", "contract": "auto", "apiDir": os.path.join(t, "api"),
               "tickdbRoot": os.path.join(t, "db"), "backupRoot": os.path.join(t, "bk"), "stagingDir": os.path.join(t, "st"),
               "auditDir": os.path.join(t, "au"), "stateDir": os.path.join(t, "state"), "from": "2025-12-22", "to": "2025-12-26",
               "order": "newest_first"}
        for k in ("apiDir", "tickdbRoot", "stateDir"):
            os.makedirs(cfg[k], exist_ok=True)
        cp = os.path.join(t, "dm.json")
        with open(cp, "w", encoding="utf-8") as f:
            json.dump(cfg, f)
        days = {"2025-12-22": {"day": "2025-12-22", "status": "COMPLETE_SINGLE_SOURCE", "trades": 1000, "attempts": [{}]},
                "2025-12-23": {"day": "2025-12-23", "status": "PARTIAL", "trades": 900, "attempts": [{}]},
                "2025-12-25": {"day": "2025-12-25", "status": "MARKET_CLOSED", "trades": 0, "attempts": []}}
        with open(os.path.join(cfg["stateDir"], "download_state.json"), "w", encoding="utf-8") as f:
            json.dump({"days": days, "events": [], "paused": None}, f)
        os.makedirs(os.path.join(cfg["tickdbRoot"], "x"), exist_ok=True)
        with open(os.path.join(cfg["tickdbRoot"], "x", "2025-12-22.manifest.json"), "w", encoding="utf-8") as f:
            json.dump({"file": {"bytes": 1000}, "verification": {"rawBytes": 40000}}, f)
        r = dm.Monitor(cp).status()["research"]
        self.assertEqual((r["weekdaysPlanned"], r["closedDays"], r["tradingDaysPlanned"]), (5, 1, 4))
        self.assertEqual((r["tradingDaysDone"], r["problemDays"], r["tradingDaysOpen"]), (1, 1, 2))
        self.assertEqual((r["compression"]["ratio"], r["compression"]["days"]), (40.0, 1))
        self.assertEqual(r["yearsComplete"], [])


if __name__ == "__main__":
    unittest.main()
