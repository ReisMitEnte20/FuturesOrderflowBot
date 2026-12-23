r"""Empirische Kalenderpruefung aus API-Ticks (GENESIS): Wann wurde an Sondertagen tatsaechlich gehandelt?

Liest das Ergebnis eines FobApiProbe-Auftrags mit Fenstern um Feiertage, bildet Handelssegmente (Pause >= --gap Minuten
trennt) und vergleicht sie mit globex.session() fuer jeden Handelstag im Fenster:
  - Ende des Handelstags laut Kalender vs. letzter Trade vor der Pause
  - geschlossene Tage: keine Trades zwischen Vortagesende und Wiedereroeffnung
  - Wiedereroeffnung 18:00 ET (Beginn des naechsten Handelstags)
Ergebnis: JSON mit PASS/FAIL je Tag. Eine Abweichung ist ein Befund, keine Korrektur.

  python -I calendar_check.py --result results\genesis_calcheck_....json --api-dir D:\FOB-Ticks\_api_probe [--gap 10]
"""
from __future__ import annotations

import argparse
import json
import os
import sys
from datetime import date, datetime, timedelta, timezone

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import globex  # noqa: E402
import tickdb2  # noqa: E402

TOL_MIN = 2.0          # letzter Trade hoechstens 2 min vor dem Kalenderende, erster hoechstens 2 min nach dem Beginn


def et(ns: int) -> str:
    t = datetime.fromtimestamp(ns / 1e9, timezone.utc).astimezone(globex._UsEastern())
    return t.strftime("%Y-%m-%d %H:%M:%S ET")


def segments(ts: np.ndarray, gap_min: float) -> list[tuple[int, int, int]]:
    if len(ts) == 0:
        return []
    cut = np.nonzero(np.diff(ts) > gap_min * 60e9)[0]
    starts = np.r_[0, cut + 1]; ends = np.r_[cut, len(ts) - 1]
    return [(int(ts[a]), int(ts[b]), int(b - a + 1)) for a, b in zip(starts, ends)]


def check_window(ts: np.ndarray, a_ns: int, b_ns: int, gap_min: float) -> dict:
    segs = segments(ts, gap_min)
    days = []
    d = datetime.fromtimestamp(a_ns / 1e9, timezone.utc).date() - timedelta(days=1)
    end_d = datetime.fromtimestamp(b_ns / 1e9, timezone.utc).date() + timedelta(days=1)
    while d <= end_d:
        s = globex.session(d)
        days.append((d, s))
        d += timedelta(days=1)
    findings = []
    for d, s in days:
        if s.kind in ("WEEKEND",):
            continue
        if s.kind == "CLOSED":
            # kein Handel im Zeitraum, der sonst dieser Tag waere (Vortag 18:00 ET bis Tag 17:00 ET)
            lo = int(globex.to_utc(d - timedelta(days=1), datetime.min.time().replace(hour=18)).timestamp() * 1e9)
            hi = int(globex.to_utc(d, datetime.min.time().replace(hour=17)).timestamp() * 1e9)
            lo, hi = max(lo, a_ns), min(hi, b_ns)
            if hi <= lo:
                continue
            n = int(((ts >= lo) & (ts < hi)).sum())
            findings.append({"day": d.isoformat(), "calendar": "CLOSED", "tradesWhileClosed": n,
                             "result": "PASS" if n == 0 else "FAIL"})
            continue
        st, en = int(s.start_utc.timestamp() * 1e9), int(s.end_utc.timestamp() * 1e9)
        if en <= a_ns or st >= b_ns:
            continue
        inside = ts[(ts >= st) & (ts < en)]
        after = ts[(ts >= en) & (ts < min(en + int(60 * 60e9), b_ns))]   # Handel in der Stunde nach dem Kalenderende?
        f = {"day": d.isoformat(), "calendar": s.kind, "note": s.note, "sessionEt": [et(st), et(en)],
             "trades": int(len(inside)), "firstEt": et(int(inside[0])) if len(inside) else None,
             "lastEt": et(int(inside[-1])) if len(inside) else None, "tradesInHourAfterEnd": int(len(after))}
        checks = []
        if en <= b_ns and len(inside):
            checks.append(("end", (en - int(inside[-1])) / 60e9 <= TOL_MIN))
        if st >= a_ns and len(inside):
            checks.append(("start", (int(inside[0]) - st) / 60e9 <= TOL_MIN))
        if en + int(5 * 60e9) <= b_ns:
            # nach dem Kalenderende: bis zur naechsten Sitzung darf (ausser in der ersten Minute) nichts gehandelt werden
            checks.append(("quietAfterEnd", int(((ts >= en + int(60e9)) & (ts < min(en + int(60 * 60e9), b_ns))).sum()) == 0))
        f["checks"] = dict(checks)
        f["result"] = "PASS" if checks and all(v for _, v in checks) else ("FAIL" if checks else "NOT_COVERED")
        findings.append(f)
    return {"segments": [{"fromEt": et(x), "toEt": et(y), "trades": n} for x, y, n in segments(ts, gap_min)],
            "days": findings}


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--result", required=True); ap.add_argument("--api-dir", required=True)
    ap.add_argument("--gap", type=float, default=10.0); ap.add_argument("--out")
    a = ap.parse_args(argv)
    r = json.load(open(a.result, encoding="utf-8"))
    steps = [s for s in r["steps"] if not s.get("superseded")]
    out = {"result": os.path.basename(a.result), "gapMinutes": a.gap, "windows": []}
    for s in steps:
        a_ns = int(datetime.strptime(s["requestedFromUtc"][:19], "%Y-%m-%dT%H:%M:%S").replace(tzinfo=timezone.utc).timestamp() * 1e9)
        b_ns = int(datetime.strptime(s["requestedToUtc"][:19], "%Y-%m-%dT%H:%M:%S").replace(tzinfo=timezone.utc).timestamp() * 1e9)
        if s.get("tickFile") and s.get("ticks"):
            raw = open(os.path.join(a.api_dir, s["tickFile"]), "rb").read()
            ts = tickdb2.parse_raw(raw, 0.25)[0]["ts"]
        else:
            ts = np.zeros(0, np.int64)
        w = {"fromUtc": s["requestedFromUtc"], "toUtc": s["requestedToUtc"], "ticks": int(len(ts))} | check_window(ts, a_ns, b_ns, a.gap)
        out["windows"].append(w)
    days = [d for w in out["windows"] for d in w["days"]]
    out["summary"] = {k: sum(1 for d in days if d["result"] == k) for k in ("PASS", "FAIL", "NOT_COVERED")}
    txt = json.dumps(out, indent=1, ensure_ascii=False)
    if a.out:
        open(a.out, "w", encoding="utf-8").write(txt)
    print(txt)
    return 0 if not out["summary"]["FAIL"] else 2


if __name__ == "__main__":
    raise SystemExit(main())
