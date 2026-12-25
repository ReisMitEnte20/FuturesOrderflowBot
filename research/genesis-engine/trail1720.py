"""GENESIS: beschreibender Trailing-Check auf den Einstiegen der Studien 17 und 20 (kein Gate, keine Auswahl).

Frage (vom Nutzer nach Studie 23): Haetten die Absorptions-Einstiege der Studien 17/20 mit Break-even und strukturellem
Trailing ein anderes Bild ergeben als mit festen Zielen (R1/R2/T15)?

Vorab festgelegt (alles wird berichtet, nichts ausgewaehlt):
- Einstiege: alle gespeicherten Ereignisse der Studien 17 und 20 in DEV (2021-01-04..2024-06-28), alle 12 Grundeinstellungen;
  hervorgehoben die vorab benannte Standard-Grundeinstellung (Range 20, k 2,0, Aggression 1,5).
- Einstieg und Anfangsstop exakt wie in den Studien: Markt, Latenz 100 ms, 1 Tick Slippage; Stop = Fill -/+ gespeicherter
  Abstand (dist aus fastexec, strukturell hinter der Absorptionskerze).
- Ausstiege (eigener Positionsmanager aus Studie 23, = fastexec-Regeln): EOD (Anfangsstop, flat 15:59), BE (Break-even bei 1R),
  BE_SW / BE_ABS / BE_VA (Break-even + Trailing aus Studie 23). Zum Vergleich das gespeicherte Original (R2, 30 min max.).
- Keine Ueberlappung: je Tag, Grundeinstellung und Ausstieg wird ein Ereignis nur genommen, wenn es nach dem Ausstieg des
  vorigen beginnt.
- Kosten wie ueberall: S1G (S1 + G26-Gutschrift 0,8 Tick je Runde) primaer, S1 als Stress.

python -I trail1720.py run --chunk k --chunks n   |   python -I trail1720.py report [--log]
"""
from __future__ import annotations

import argparse
import json
import math
import os
import pickle
import sys
import time
from collections import defaultdict

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import batch1m as b6          # noqa: E402
import bars1m                 # noqa: E402
import study12 as s12         # noqa: E402
import study14 as s14         # noqa: E402
import study17 as s17         # noqa: E402
import study20 as s20         # noqa: E402
import study23 as s23         # noqa: E402
import xmarket as xm          # noqa: E402

DEV = b6.DEV
OUT = os.environ.get("FOB_TRAIL1720_OUT", "A:/FOB-Data/_state/research/trail1720")
SRC = {"S17": (s17.OUT, s17.EXS), "S20": (s20.OUT, s20.EXS)}
EXS = ("EOD", "BE", "BE_SW", "BE_ABS", "BE_VA")
STD_BASE = s17.BASES.index((20, 2.0, 1.5))
CREDIT_RT = s17.CREDIT_RT


def _src_events(study: str, day: str) -> list[dict]:
    pth = os.path.join(SRC[study][0], "days", f"{day}.pkl")
    if not os.path.exists(pth):
        return []
    with open(pth, "rb") as fh:
        return pickle.load(fh)["events"]


def day_rows(T, day: str, tv: float, fee: float) -> list[dict]:
    flat = b6.flat_ns(day); t0 = b6.et_ns(day, 9, 30)
    B1 = s14.Bars(T, s14.time_ids(T, t0, s23.ABS_BAR_MIN), False)
    thr1 = s14.roll_thr(B1.cn, B1.cs, B1.css, None, s23.ABS_L, s23.ABS_K)
    rows = []
    for study in ("S17", "S20"):
        ix_r2 = SRC[study][1].index("R2")
        for e in _src_events(study, day):
            orig = e["res"][ix_r2]
            if orig is None:
                continue
            k, side, dist = int(e["k"]), int(e["f"]), int(orig[6])
            f = max(int(np.searchsorted(T.t, T.t[k] + s23.LAT_NS, "left")), k + 1)
            if f >= T.n:
                continue
            fill = int(T.p[f]) + side * s23.SLIP
            if int(T.t[f]) != int(orig[1]):
                raise AssertionError(f"{day} {study} k={k}: Fill-Zeit weicht ab ({int(T.t[f])} vs {orig[1]})")
            sp = fill - side * dist
            ts = int(T.t[k])
            trails = {"BE_SW": s23.trail_swing(T.t, T.p, t0, side, ts, flat),
                      "BE_ABS": s23.trail_absorption(T, t0, side, ts, flat, (B1, thr1)),
                      "BE_VA": s23.trail_va(T.t, T.p, T.v, t0, side, ts, flat)}
            res = []
            for ex in EXS:
                kw = {} if ex == "EOD" else {"be_r": 1.0, "trail_events": trails.get(ex)}
                r = s23.manage(T.t, T.p, k, side, sp, None, flat, tv, fee, **kw)
                res.append(None if r is None else (r["net"], int(T.t[r["fill_i"]]), int(T.t[r["exit_i"]]), r["gross"], r["reason"]))
            rows.append({"study": study, "b": int(e["b"]), "k": k, "f": side, "dist": dist, "orig": (orig[0], orig[1], orig[2], orig[3]),
                         "res": res})
    return rows


def _guard_ok():
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    os.makedirs(os.path.join(OUT, "days"), exist_ok=True)
    tv, fee = b6._cost()
    days = [d for d in xm.good_days("MNQ", DEV[0], DEV[1])]
    sz = math.ceil(len(days) / a.chunks); mine = days[a.chunk * sz:(a.chunk + 1) * sz]
    with rgd.ResearchGuard(f"trail1720-{a.chunk}", f"GENESIS Trailing-Check 17/20 Teil {a.chunk + 1}/{a.chunks}") as g:
        for n, day in enumerate(mine):
            pth = os.path.join(OUT, "days", f"{day}.pkl")
            if os.path.exists(pth):
                continue
            if not _src_events("S17", day) and not _src_events("S20", day):
                with open(pth, "wb") as fh:
                    pickle.dump({"day": day, "rows": []}, fh)
                continue
            g.check(); t0 = time.time()
            T = xm.load_ticks(g, "MNQ", day)
            rows = day_rows(T, day, tv, fee)
            del T
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump({"day": day, "rows": rows}, fh)
            os.replace(pth + ".tmp", pth)
            if n % 10 == 0:
                print(f"[t{a.chunk}] {day} {n + 1}/{len(mine)} {len(rows)} Ereignisse {time.time() - t0:.2f}s", flush=True)
    print("RUN_DONE", flush=True)
    return 0


def _nonoverlap(items):
    """items: Liste (entry_ts, exit_ts, wert) eines Tages, nach Einstieg sortiert -> genommene Werte."""
    out, last = [], -1
    for ent, ext, val in sorted(items):
        if ent <= last:
            continue
        out.append(val); last = ext
    return out


def _stats(vals_by_year: dict, tv: float) -> dict:
    allv = np.array([v for y in sorted(vals_by_year) for v in vals_by_year[y]], dtype=float)
    if not len(allv):
        return {"trades": 0}
    s1g = allv + CREDIT_RT * tv
    pos, neg = s1g[s1g > 0].sum(), -s1g[s1g < 0].sum()
    return {"trades": int(len(allv)), "netS1G": round(float(s1g.sum()), 2), "netS1": round(float(allv.sum()), 2),
            "pfS1G": round(float(pos / neg), 3) if neg > 0 else None, "winRate": round(float((s1g > 0).mean()), 3),
            "avgS1G": round(float(s1g.mean()), 2),
            "byYear": {y: round(float(np.sum(np.array(v) + CREDIT_RT * tv)), 2) for y, v in sorted(vals_by_year.items())}}


def cmd_report(a) -> int:
    tv, fee = b6._cost()
    days = s14._load(OUT, "days")
    # (study, base|"ALL", variant) -> year -> Liste Netto S1
    acc = defaultdict(lambda: defaultdict(list)); reasons = defaultdict(lambda: defaultdict(int)); n_ev = defaultdict(int)
    for d in days:
        y = d["day"][:4]
        per = defaultdict(list)          # (study, b, variant) -> [(ent, ext, net)]
        for r in d["rows"]:
            n_ev[r["study"]] += 1
            per[(r["study"], r["b"], "ORIG_R2")].append((r["orig"][1], r["orig"][2], r["orig"][0]))
            for ex, x in zip(EXS, r["res"]):
                if x is not None:
                    per[(r["study"], r["b"], ex)].append((x[1], x[2], x[0]))
                    if r["b"] == STD_BASE:
                        reasons[(r["study"], ex)][x[4]] += 1
        for (st, b, var), items in per.items():
            vals = _nonoverlap(items)
            acc[(st, "ALL", var)][y] += vals
            acc[(st, b, var)][y] += vals
            if b == STD_BASE:
                acc[(st, "STD", var)][y] += vals
    rep = {"study": "GENESIS Trailing-Check auf Einstiegen der Studien 17/20 (beschreibend, kein Gate)", "days": len(days),
           "events": dict(n_ev), "results": {}, "exitReasonsStd": {f"{k[0]}|{k[1]}": dict(v) for k, v in reasons.items()}}
    rep["basesPositive"] = {}
    for st in ("S17", "S20"):
        for grp in ("STD", "ALL"):
            for var in ("ORIG_R2",) + EXS:
                rep["results"][f"{st}|{grp}|{var}"] = _stats(acc[(st, grp, var)], tv)
        for var in ("ORIG_R2",) + EXS:
            per_b = [_stats(acc[(st, b, var)], tv) for b in range(len(s17.BASES))]
            rep["basesPositive"][f"{st}|{var}"] = {"positive": sum(1 for x in per_b if x.get("netS1G", 0) > 0), "of": len(per_b),
                                                   "netS1GPerBase": [x.get("netS1G", 0.0) for x in per_b]}
    os.makedirs(OUT, exist_ok=True)
    with open(os.path.join(OUT, "trail1720_report.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1)
    print(f"Tage {rep['days']}, Ereignisse {rep['events']}")
    for key, s in rep["results"].items():
        if s.get("trades"):
            print(f"{key:22s} n {s['trades']:5d}  S1G {s['netS1G']:9.0f}  S1 {s['netS1']:9.0f}  PF {s['pfS1G']}  Treffer {s['winRate']}  "
                  f"Jahre {s['byYear']}")
    print("Ausstiegsgruende Standard:", rep["exitReasonsStd"])
    for key, v in rep["basesPositive"].items():
        print(f"{key:16s} positive Grundeinstellungen {v['positive']}/{v['of']}  je Basis {[round(x) for x in v['netS1GPerBase']]}")
    if a.log:
        recs = []
        for st in ("S17", "S20"):
            s = rep["results"][f"{st}|STD|BE_SW"]
            recs.append((f"TRAIL1720/{st}", "STD|EOD,BE,BE_SW,BE_ABS,BE_VA (beschreibend)",
                         {"script": "trail1720.py", "engine": "study23.manage (= fastexec-Regeln)", "variants": len(EXS) * 12,
                          "note": "beschreibend, keine Auswahl, kein Gate"},
                         DEV[0], DEV[1], "development",
                         {"trades": s.get("trades"), "net": s.get("netS1G"), "pf": s.get("pfS1G"), "pass": False,
                          "gridConfigsInFamily": len(EXS) * 12}))
        n = s12._locked_append(recs)
        print(f"log: {n} -> {n + len(recs)}")
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--chunk", type=int, default=0); r.add_argument("--chunks", type=int, default=1)
    q = sub.add_parser("report"); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
