"""Nur lesend: nicht vollstaendige Tage zweier Maerkte aus den Manifesten - Luecken, Gleichzeitigkeit, Aktivitaet davor.

Grundlage von docs/genesis/PARTIAL_TAGE_ANALYSE_2026-12-25.md. Liest nur Manifeste (keine Parquet-Datei), aendert nichts.
Standard: gelesen wird nur bis --until (Ende DEV); reservierte Zeitraeume bleiben zu. Mit --all-years werden fuer die
Datenpruefung auch spaetere Manifeste gelesen, ausgegeben werden dann nur Status und Lueckenzeiten; Aktivitaet und
Preissprung (aus den Minutenbalken) gibt es immer nur fuer --from .. --until.

  python partial_review.py --a MNQ --b ES [--root A:/FOB-Data/TickDB-Continuous] [--from 2021-01-01] [--until 2024-06-30]
"""
from __future__ import annotations

import argparse
import json
import math
import os
import statistics as st
from datetime import date, datetime, timedelta, timezone

ROOT = os.environ.get("FOB_TICKDB", "A:/FOB-Data/TickDB-Continuous")
GOOD = ("COMPLETE_SINGLE_SOURCE", "COMPLETE", "COMPLETE_THIN_MARKET", "COMPLETE_VERIFIED", "MARKET_CLOSED", "HOLIDAY")
DEV_END = "2024-06-30"
SAME_S = 1.0                     # Lueckenbeginn in beiden Maerkten hoechstens 1 s auseinander -> "gleichzeitig"
RTH = (9 * 60 + 30, 16 * 60)     # NY-Kernzeit in Minuten nach Mitternacht ET


def ns(ts: str) -> int:
    base, _, frac = ts.rstrip("Z").partition(".")
    t = datetime.fromisoformat(base).replace(tzinfo=timezone.utc)
    return int(t.timestamp()) * 1_000_000_000 + int((frac + "000000000")[:9])


def _nth_sunday(y: int, m: int, n: int) -> date:
    d = date(y, m, 1)
    d += timedelta(days=(6 - d.weekday()) % 7)
    return d + timedelta(weeks=n - 1)


def et_minute(t_ns: int) -> tuple[date, int]:
    """(Tag, Minute nach Mitternacht) in New-York-Zeit (US-Sommerzeitregel seit 2007)."""
    t = datetime(1970, 1, 1) + timedelta(seconds=t_ns / 1e9)
    off = -4 if _nth_sunday(t.year, 3, 2) <= t.date() < _nth_sunday(t.year, 11, 1) else -5
    e = t + timedelta(hours=off)
    return e.date(), e.hour * 60 + e.minute


def manifests(instr: str, root: str, start: str = "0000", end: str = "9999"):
    base = os.path.join(root, instr, f"{instr}.CONT")
    if not os.path.isdir(base):
        return
    for y in sorted(os.listdir(base)):
        if not os.path.isdir(os.path.join(base, y)) or not (start[:4] <= y <= end[:4]):
            continue
        for fn in sorted(os.listdir(os.path.join(base, y))):
            if fn.endswith(".manifest.json") and start <= fn[:10] <= end:
                with open(os.path.join(base, y, fn), encoding="utf-8") as fh:
                    yield fn[:10], json.load(fh)


def gaps(m: dict) -> list[tuple[int, int]]:
    """Gelistete Luecken (NY-Kernzeit > 60 s und ueberall > 120 s), doppelte zusammengefasst, plus spaeter Start."""
    out = {(ns(g["fromUtc"]), ns(g["toUtc"])) for g in (m.get("rthGaps") or []) + (m.get("gapsOver120s") or [])}
    sess = m.get("session") or {}
    if (m.get("startGapSeconds") or 0) > 120 and sess.get("startUtc") and m.get("firstTradeUtc"):
        out.add((ns(sess["startUtc"]), ns(m["firstTradeUtc"])))
    return sorted(out)


def bad_days(instr: str, root: str, start: str = "0000", end: str = DEV_END) -> dict[str, dict]:
    return {d: m for d, m in manifests(instr, root, start, end) if m.get("status") not in GOOD}


def data_days(instr: str, root: str, end: str = DEV_END) -> set[str]:
    """Tage mit Tagesdatei (nur Dateinamen, nichts geoeffnet)."""
    base = os.path.join(root, instr, f"{instr}.CONT")
    if not os.path.isdir(base):
        return set()
    return {fn[:10] for y in os.listdir(base) if os.path.isdir(os.path.join(base, y)) and y <= end[:4]
            for fn in os.listdir(os.path.join(base, y)) if fn.endswith(".parquet") and fn[:10] <= end}


def same_second(ma: dict, mb: dict, tol_s: float = SAME_S) -> bool:
    """Mindestens eine Luecke beginnt in beiden Maerkten innerhalb tol_s."""
    ga, gb = gaps(ma), gaps(mb)
    tol = int(tol_s * 1e9)
    return any(abs(a[0] - b[0]) <= tol for a in ga for b in gb)


def classify(bad_a: dict, bad_b: dict, all_a: set, all_b: set) -> dict[str, list[str]]:
    """'beide gleich' / 'beide, verschieden' / 'nur A (B vollstaendig)' / 'nur B (A vollstaendig)' / 'nur A (B fehlt)' ..."""
    out: dict[str, list[str]] = {"beide_gleichzeitig": [], "beide_verschieden": [], "nur_a_b_lief": [], "nur_b_a_lief": [],
                                 "nur_a_b_unbekannt": [], "nur_b_a_unbekannt": []}
    for d in sorted(set(bad_a) | set(bad_b)):
        if d in bad_a and d in bad_b:
            out["beide_gleichzeitig" if same_second(bad_a[d], bad_b[d]) else "beide_verschieden"].append(d)
        elif d in bad_a:
            out["nur_a_b_lief" if d in all_b else "nur_a_b_unbekannt"].append(d)
        else:
            out["nur_b_a_lief" if d in all_a else "nur_b_a_unbekannt"].append(d)
    return out


def activity(m: dict, gap: tuple[int, int]) -> tuple[float, float] | None:
    """Perzentil (gleicher Tag, NY-Kernzeit) der Aktivitaet in den 10 min vor der Luecke und des Preissprungs ueber die
    Luecke unter gleich langen Fenstern. None, wenn die Luecke nicht in der Kernzeit liegt oder Daten fehlen."""
    mb = m.get("minuteBars") or {}
    f = mb.get("fields") or []
    if not f:
        return None
    rows = {r[0]: dict(zip(f, r)) for r in mb.get("rows") or []}
    is_rth = lambda k: RTH[0] <= et_minute(k * 60 * 1_000_000_000)[1] < RTH[1]  # noqa: E731
    ka, kb = gap[0] // 60_000_000_000, gap[1] // 60_000_000_000
    if not is_rth(ka):
        return None
    hole = set(range(ka, kb + 1))
    rk = sorted(k for k in rows if is_rth(k))

    def win(k0):
        ks = [k for k in range(k0 - 10, k0) if k in rows]
        return st.mean(rows[k]["volume"] for k in ks) if len(ks) >= 8 else None
    base = [w for k in rk if not (set(range(k - 10, k + 1)) & hole) and (w := win(k)) is not None]
    gv = win(ka)
    L = math.ceil((gap[1] - gap[0]) / 60e9) + 1
    moves = [abs(rows[k + L]["open"] - rows[k]["close"]) for k in rk
             if k + L in rows and is_rth(k + L) and not (set(range(k, k + L + 1)) & hole)]
    before = [k for k in rows if k < ka]
    after = [k for k in rows if k > kb]
    if gv is None or not base or not moves or not before or not after:
        return None
    jump = abs(rows[min(after)]["open"] - rows[max(before)]["close"])
    return (100 * sum(w < gv for w in base) / len(base), 100 * sum(x < jump for x in moves) / len(moves))


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--a", default="MNQ")
    ap.add_argument("--b", default="ES")
    ap.add_argument("--root", default=ROOT)
    ap.add_argument("--from", dest="start", default="2021-01-01")
    ap.add_argument("--until", default=DEV_END)
    ap.add_argument("--all-years", action="store_true", help="Datenpruefung auch nach --until (nur Status/Lueckenzeiten)")
    a = ap.parse_args(argv)
    end = "9999-12-31" if a.all_years else a.until
    bad_a, bad_b = bad_days(a.a, a.root, end=end), bad_days(a.b, a.root, end=end)
    all_a, all_b = data_days(a.a, a.root, end), data_days(a.b, a.root, end)
    for k, v in classify(bad_a, bad_b, all_a, all_b).items():
        print(f"{k}: {len(v)}  {' '.join(v)}")
    print(f"\nAktivitaet/Sprung-Perzentile (gleicher Tag, NY-Kernzeit), {a.start} .. {a.until}:")
    for instr, bad in ((a.a, bad_a), (a.b, bad_b)):
        pv, pj = [], []
        for d, m in sorted(bad.items()):
            if not (a.start <= d <= a.until):
                continue
            for g in gaps(m):
                r = activity(m, g)
                if r:
                    pv.append(r[0]); pj.append(r[1])
                    print(f"  {instr} {d} {et_minute(g[0])[1] // 60:02d}:{et_minute(g[0])[1] % 60:02d} ET "
                          f"{(g[1] - g[0]) / 1e9:6.0f} s  Aktivitaet {r[0]:5.1f}  Sprung {r[1]:5.1f}")
        if pv:
            print(f"  {instr}: n={len(pv)}  Median Aktivitaet {st.median(pv):.0f}  Median Sprung {st.median(pj):.0f}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
