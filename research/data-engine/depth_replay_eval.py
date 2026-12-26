"""Getrennte Auswertung fuer SPAETER GENEHMIGTE Replay-Dateien des Depth-Recorders. Nur technische QA, nie real.

Lehnt ab (fail closed), bevor oder sobald es auffaellt, und liest dann nicht weiter:
  - Live-Dateien, unlesbare Koepfe, gemischte Kontrakte, Dateien ausserhalb eines ``*_replay``-Ordners
  - einen Tag ohne Registerblock (offizieller Waechter research_register.check_use, Zweck "qa")
  - Tage in VAL/FINAL/CMP/FWD ohne vorab dokumentierten QA-Umfang (``--qa-scope``); auch dann nur technische Kennzahlen
  - einen Wiedergabe-Zeitraum im Kopf ueber mehr als einen CME-Handelstag oder ausserhalb des genehmigten Tages
  - Marktzeit (ATAS-Zeit) fehlend oder ausserhalb des genehmigten CME-Handelstags
Gibt keine Preise, keine Renditen und keine Latenz aus: recv ist PC-Zeit, die Wiedergabe ist beschleunigt; aus einer
Nx-Wiedergabe laesst sich keine echte Latenz ableiten. Ergebnisse nie an den Live-Leser, das Forward-Register oder den Tickbestand.

Liefert: Qualitaetsstufe (depth_check), Fenster (Standard: erste 10 min Marktzeit nach Anlauf), Wiedergabe-Geschwindigkeit
(Marktzeit je PC-Zeit), Recorder-Luecken (PC-Zeit) getrennt in Pause und Marktluecke, Luecken nach Marktzeit, Gleichstaende der
Marktzeit zwischen Trade und Orderbuch, Datei-/Tageszuordnung nach Marktzeit, Paketgroessen, Dateigroesse, realer Zeitaufwand.

    python -I depth_replay_eval.py <ordner> --approved-day 2026-11-03 [--qa-scope "<Entscheid/Datum>"] [--window-minutes 10]
"""
from __future__ import annotations

import argparse
import json
import os
import sys
from datetime import date, datetime, time, timedelta, timezone
from typing import Optional

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import depth_check as dc  # noqa: E402
import depth_reader as dr  # noqa: E402

OPEN_FOR_QA = ("DEV", "Y2019", "Y2020")      # weitere Bloecke nur mit dokumentiertem QA-Umfang
BUCKET_S = 10                                 # PC-Sekunden je Geschwindigkeits-Fenster
JUMP_FACTOR = 5.0                             # Fenster schneller als 5x Median = Sprung (z. B. Schnellvorlauf)


class ReplayRefused(ValueError):
    """Auswertung abgelehnt; es wurde nicht weitergelesen."""


def _nth_sunday(y: int, m: int, n: int) -> date:
    first = date(y, m, 1)
    return first + timedelta(days=(6 - first.weekday()) % 7 + 7 * (n - 1))


def et_offset_hours(utc: datetime) -> int:
    """US Eastern (Regeln seit 2007): Sommerzeit ab 2. Sonntag im Maerz 07:00 UTC bis 1. Sonntag im November 06:00 UTC."""
    y = utc.year
    start = datetime.combine(_nth_sunday(y, 3, 2), time(7), timezone.utc)
    end = datetime.combine(_nth_sunday(y, 11, 1), time(6), timezone.utc)
    return -4 if start <= utc < end else -5


def cme_trading_day(t: int) -> str:
    """CME-Handelstag einer Marktzeit (.NET-Ticks UTC): ab 18:00 ET zaehlt der naechste Kalendertag."""
    utc = dr.ticks_to_datetime(t)
    et = utc + timedelta(hours=et_offset_hours(utc))
    d = et.date() + (timedelta(days=1) if et.hour >= 18 else timedelta(0))
    return d.isoformat()


def _register():
    sys.path.insert(0, os.path.join(HERE, "..", "genesis-engine"))
    import research_register as rr  # noqa: E402
    return rr


def evaluate(paths, approved_day: str, *, window_minutes: Optional[float] = 10.0, qa_scope: Optional[str] = None,
             market_gap_s: float = 30.0, split: Optional[dict] = None) -> dict:
    try:
        datetime.strptime(approved_day, "%Y-%m-%d")
    except ValueError:
        raise ReplayRefused(f"genehmigter Tag {approved_day!r} ist kein Datum JJJJ-MM-TT") from None
    files = dr.list_files(paths)
    if not files:
        raise ReplayRefused("keine fob-depth-Dateien gefunden")
    heads = dr._headers(files)
    bad = [os.path.basename(p) for p, h in heads if h is None]
    if bad:
        raise ReplayRefused(f"unlesbarer Kopf: {', '.join(bad)}")
    try:
        dr._single_contract(heads)
    except ValueError as ex:
        raise ReplayRefused(str(ex)) from None
    for p, h in heads:
        if h.get("mode", "unknown") == "live":
            raise ReplayRefused(f"{os.path.basename(p)} ist eine Live-Datei - diese Auswertung ist nur fuer Wiedergabe")
        if not dc.in_replay_folder(p):
            raise ReplayRefused(f"{os.path.basename(p)} liegt nicht in einem *_replay-Ordner")
    rr = _register()
    try:
        block = rr.check_use(approved_day, approved_day, "qa", split)[0]
    except rr.RegisterViolation as ex:
        raise ReplayRefused(f"Registerwaechter: {ex}") from None
    if block not in OPEN_FOR_QA and not (qa_scope and qa_scope.strip()):
        raise ReplayRefused(f"Tag im Block {block}: zuerst einen separaten QA-Umfang klaeren und mit --qa-scope dokumentieren")
    for p, h in heads:
        pf, pt = h.get("playbackFromUtc"), h.get("playbackToUtc")
        if pf and pt:
            try:
                d0, d1 = cme_trading_day(dr.to_ticks(pf)), cme_trading_day(dr.to_ticks(pt) - 1)
            except (TypeError, ValueError):
                raise ReplayRefused(f"{os.path.basename(p)}: Wiedergabe-Zeitraum im Kopf unlesbar") from None
            if d0 != d1:
                raise ReplayRefused(f"{os.path.basename(p)}: Wiedergabe-Zeitraum ueber mehrere Handelstage ({d0}..{d1})")
            if d0 != approved_day:
                raise ReplayRefused(f"{os.path.basename(p)}: Wiedergabe-Zeitraum am {d0}, genehmigt ist {approved_day}")

    chk = dc.Checker()
    t0 = cut = None
    stopped = False
    first_recv = last_recv = 0
    last_atas_seen = 0
    buckets: dict = {}
    last_depth: Optional[tuple] = None          # (recv, atas)
    gap_since_depth = False
    pending: list = []                          # Recorder-Luecken, die auf die naechste Aenderung warten
    rec_gaps = {"pause": 0, "marketGap": 0, "unclassified": 0}
    market_gaps = flagged = 0
    ties = 0
    last_trade_atas = last_depth_atas = 0
    packet = 0
    packets: list = []
    spans: list = []
    day_mismatch = 0
    bytes_read = 0
    for path, head in heads:
        if head.get("tradingDay") and head["tradingDay"] != approved_day:
            day_mismatch += 1
        r = dr.DepthReader(path)
        chk.start_file(path, head, os.path.getsize(path))
        f_recv = [0, 0]
        f_atas = [0, 0]
        for ev in r.events():
            if ev.kind in ("depth", "trade", "bbo"):
                if ev.atas <= 0:
                    raise ReplayRefused(f"{os.path.basename(path)}: Marktzeit fehlt - Tag nicht pruefbar, Lesen beendet")
                day = cme_trading_day(ev.atas)
                if day != approved_day:
                    raise ReplayRefused(f"{os.path.basename(path)}: Marktzeit am Handelstag {day}, genehmigt ist {approved_day} "
                                        f"- Lesen beendet")
                if t0 is None:
                    t0 = ev.atas
                    cut = None if window_minutes is None else t0 + int(window_minutes * 60 * 1e7)
                if cut is not None and ev.atas > cut:
                    stopped = True
                    break
                last_atas_seen = max(last_atas_seen, ev.atas)
                f_atas = [ev.atas if not f_atas[0] else min(f_atas[0], ev.atas), max(f_atas[1], ev.atas)]
            chk.feed(ev)
            if ev.recv:
                first_recv = ev.recv if not first_recv else min(first_recv, ev.recv)
                last_recv = max(last_recv, ev.recv)
                f_recv = [ev.recv if not f_recv[0] else min(f_recv[0], ev.recv), max(f_recv[1], ev.recv)]
            if ev.kind in ("depth", "trade"):
                b = ev.recv // (BUCKET_S * 10_000_000)
                lo_hi = buckets.get(b)
                buckets[b] = ((ev.recv, ev.atas), (ev.recv, ev.atas)) if lo_hi is None else (lo_hi[0], (ev.recv, ev.atas))
            if ev.kind == "gap" and ev.reason not in ("recorder_start", "corrupt_block"):
                gap_since_depth = True
                pending.append(last_depth[1] if last_depth else None)
            elif ev.kind == "depth":
                if last_depth and (ev.atas - last_depth[1]) / 1e7 > market_gap_s:
                    market_gaps += 1
                    flagged += int(gap_since_depth)
                for before in pending:
                    if before is None:
                        rec_gaps["unclassified"] += 1
                    elif (ev.atas - before) / 1e7 > market_gap_s:
                        rec_gaps["marketGap"] += 1
                    else:
                        rec_gaps["pause"] += 1
                pending.clear()
                gap_since_depth = False
                if ev.atas == last_trade_atas:
                    ties += 1
                last_depth_atas = ev.atas
                last_depth = (ev.recv, ev.atas)
                packet += 1
                if ev.batch_end:
                    packets.append(packet)
                    packet = 0
            elif ev.kind == "trade":
                if ev.atas == last_depth_atas:
                    ties += 1
                last_trade_atas = ev.atas
        chk.end_file(r, complete=not stopped)
        bytes_read += r.position
        spans.append({"file": os.path.basename(path), "pcMinutes": round((f_recv[1] - f_recv[0]) / 6e8, 2),
                      "marketMinutes": round((f_atas[1] - f_atas[0]) / 6e8, 2) if f_atas[0] else None})
        if stopped:
            break
    rec_gaps["unclassified"] += len(pending)
    q = chk.report()
    speeds = []
    for (r0, a0), (r1, a1) in buckets.values():
        if r1 > r0:
            speeds.append((a1 - a0) / (r1 - r0))
    med = dc._pct(speeds, 0.5)
    overall = None
    if t0 is not None and last_recv > first_recv:
        overall = (last_atas_seen - t0) / (last_recv - first_recv)
    market_h = (last_atas_seen - t0) / 3.6e10 if t0 is not None and last_atas_seen > t0 else 0.0
    return {
        "tool": "depth_replay_eval", "real": False,
        "routing": "nur technische Replay-QA; nie an Live-Leser, Forward-Register oder Tickbestand",
        "latency": "nicht ableitbar: recv ist PC-Zeit und die Wiedergabe beschleunigt (keine echte Latenz aus Nx-Wiedergabe)",
        "approvedDay": approved_day, "block": block, "qaScope": qa_scope, "modes": q["modes"], "contracts": q["contracts"],
        "window": {"marketMinutesLimit": window_minutes, "stoppedAtLimit": stopped,
                   "marketMinutesRead": round((last_atas_seen - t0) / 6e8, 2) if t0 is not None else 0.0,
                   "pcSecondsRead": round((last_recv - first_recv) / 1e7, 1) if last_recv else 0.0},
        "speed": {"overall": round(overall, 3) if overall else None, "buckets": len(speeds),
                  "p5": _r(dc._pct(speeds, 0.05)), "p50": _r(med), "p95": _r(dc._pct(speeds, 0.95)),
                  "jumps": sum(1 for s in speeds if med and s > JUMP_FACTOR * med)},
        "gaps": {"recorder": sum(rec_gaps.values()), **rec_gaps, "marketGapsByAtas": market_gaps,
                 "marketGapsFlaggedByRecorder": flagged, "marketGapSeconds": market_gap_s},
        "order": {"atasTiesTradeDepth": ties, "note": "Reihenfolge bei gleicher Marktzeit = Wiedergabe-Reihenfolge, keine Boersenfolge"},
        "files": {"count": len(spans), "bytes": q["bytes"], "bytesRead": bytes_read,
                  "bytesPerMarketHour": round(bytes_read / market_h) if market_h else None,
                  "headerDayNotApprovedDay": day_mismatch, "spans": spans},
        "packets": {"count": len(packets), "p50": dc._pct(packets, 0.5), "p95": dc._pct(packets, 0.95), "max": max(packets, default=None)},
        "quality": {k: q[k] for k in ("level", "reasons", "warnings", "counts", "sequence", "clock", "snapshots", "depth", "gaps",
                                      "heartbeats", "reconstruction", "corruptBlocks")} | {"real": False},
    }


def _r(x):
    return None if x is None else round(x, 3)


def main(argv: Optional[list] = None) -> int:
    ap = argparse.ArgumentParser(description="Technische QA fuer genehmigte Replay-Dateien des Depth-Recorders (nie real)")
    ap.add_argument("paths", nargs="+")
    ap.add_argument("--approved-day", required=True)
    ap.add_argument("--qa-scope", default=None)
    ap.add_argument("--window-minutes", type=float, default=10.0)
    ap.add_argument("--whole-file", action="store_true", help="ohne Fensterbegrenzung (nur wenn ausdruecklich erlaubt)")
    a = ap.parse_args(argv)
    try:
        rep = evaluate(a.paths, a.approved_day, window_minutes=None if a.whole_file else a.window_minutes, qa_scope=a.qa_scope)
    except ReplayRefused as ex:
        print(json.dumps({"tool": "depth_replay_eval", "refused": str(ex), "real": False}, ensure_ascii=False))
        return 2
    print(json.dumps(rep, ensure_ascii=False, indent=1))
    return 0


if __name__ == "__main__":
    sys.exit(main())
