"""GENESIS Studie 37 - 5-Minuten-Opening-Range-Breakout (Zarattini/Aziz 2023, "Can Day Trading Really Be Profitable?")
auf NQ und ES zusammen. Genau EINE Hypothese (H37), Protokoll docs/genesis/STUDY37_PROTOKOLL.md (vor jedem Lauf eingefroren).

Regel (je Instrument, 1 Kontrakt, MNQ auf NQ-Preisen und MES auf ES-Preisen):
  Erste 5-min-Kerze 09:30:00-09:34:59 ET (Trades). Schluss > Eroeffnung -> Long, Schluss < Eroeffnung -> Short, sonst nichts.
  Entscheidung am ersten Trade ab 09:35:00, Einstieg 100 ms spaeter (study14-Engine, 1 Tick Slippage je Seite).
  Stop am Tief (Long) bzw. Hoch (Short) der ersten Kerze, Ziel 10R, sonst Glattstellung zur Sessionende-Zeit (15:59 ET).
  Stopabstand 4..400 Ticks (nur in diesem Prozess), 0,50 USD je Seite. Statistik und Gate aus Studie 35 (nur Import).
Keine Orders, nur Forschung.

  python -I study37.py run --period DEV --chunk 0 1 2 3
  python -I study37.py gate
  python -I study37.py run --period TEST --chunk 0 1 2 3     NUR nach bestandenem Gate
  python -I study37.py report
"""
from __future__ import annotations

import argparse
import json
import math
import os
import pickle
import sys
import time

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import batch1m as b6  # noqa: E402
import study14 as s14  # noqa: E402
import study35 as s35  # noqa: E402
import xmarket as xm  # noqa: E402

OUT = os.environ.get("FOB_STUDY37_OUT", "A:/FOB-Data/_state/research/study37")
LOCK_NAME = "STUDY37_PROTOKOLL.lock.json"
STRATEGY = "S37-ORB5-10R"
CHUNKS = 4
DEV, DEV_A, DEV_B, TEST, PERIODS = s35.DEV, s35.DEV_A, s35.DEV_B, s35.TEST, s35.PERIODS
INSTR = s35.INSTR
OR_END = (9, 35)
STOP_TICKS = 0                     # Stop genau am Extrem der ersten Kerze
DIST_MAX = 400
EX = "R10"
TEST_T_MIN = 1.65
s14.EXITS.setdefault(EX, ("R", 10.0, 23400))           # Ziel 10R; Haltedauer bis zur Glattstellung (15:59)


# ------------------------------------------------------------------------------------------- Bausteine (rein, getestet)
def opening_range(T, day: str) -> dict | None:
    """Erste 5-min-Kerze aus Trades 09:30:00 <= t < 09:35:00; Entscheidungsindex = erster Trade ab 09:35:00."""
    if T.n == 0:
        return None
    a = int(np.searchsorted(T.t, b6.et_ns(day, 9, 30), "left")); e = int(np.searchsorted(T.t, b6.et_ns(day, *OR_END), "left"))
    if e - a < 2 or e >= T.n:
        return None
    seg = T.p[a:e]
    return {"o": int(seg[0]), "c": int(seg[-1]), "h": int(seg.max()), "l": int(seg.min()), "k": e}


def orb_cand(T, orr: dict | None) -> dict | None:
    """Kandidat: Seite aus Kerzenfarbe, Stop am gegenueberliegenden Extrem; None bei Doji, fehlender Kerze oder Abstand ausserhalb."""
    if orr is None or orr["c"] == orr["o"]:
        return None
    side = 1 if orr["c"] > orr["o"] else -1
    ext = orr["l"] if side > 0 else orr["h"]
    return s14.cand(orr["k"], side, EX, stop_px=ext, stop_ticks=STOP_TICKS, ref=T.p[orr["k"]])


# ------------------------------------------------------------------------------------------- Lauf
def _verify_lock() -> None:
    import research_register as rr
    for nm in (LOCK_NAME, s35.LOCK_NAME):
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"{nm} nicht eingefroren oder geaendert: {v}")


def _guard_period(period: str) -> None:
    import research_register as rr
    _verify_lock()
    if period == "DEV":
        rr.check_use(DEV[0], DEV[1], "development")
    else:
        g = s35.load_json(os.path.join(OUT, "gate.json"))
        if not (g and g.get("passed") is True):
            raise rr.RegisterViolation("TEST nur nach bestandenem DEV-Gate - fail closed")
        for a, z, purpose in TEST:
            rr.check_use(a, z, purpose)


def chunk_days(k: int, n: int, days: list[str]) -> list[str]:
    sz = math.ceil(len(days) / n)
    return days[k * sz:(k + 1) * sz]


def process(g, days: list[str], outdir: str, tag: str, period: str) -> None:
    a, z = PERIODS[period]
    costs = {k: s35.cost(k) for k in INSTR}
    for n, day in enumerate(days):
        if not (a <= day <= z):
            raise RuntimeError(f"Tag {day} ausserhalb {period} - Abbruch (fail closed)")
        pth = os.path.join(outdir, f"{day}.pkl")
        g.check(); t0 = time.time()
        if os.path.exists(pth):
            continue
        res = {"day": day, "period": period, "instr": {}}
        flat = b6.flat_ns(day)
        for k in INSTR:
            T = xm.load_ticks(g, k, day)
            orr = opening_range(T, day)
            c = orb_cand(T, orr)
            trs = []
            if c is not None and int(T.t[c["i"]]) < flat:
                tv, fee = costs[k]
                trs = s14.execute(T, [c], 1, tv, fee, flat, "S37")
                for x in trs:
                    x["netR"] = float(x["net"]) / (max(1, int(x["dist"])) * tv)
            res["instr"][k] = {"trades": trs, "or": orr}
            del T
        with open(pth + ".tmp", "wb") as fh:
            pickle.dump(res, fh)
        os.replace(pth + ".tmp", pth)
        if n % 20 == 0:
            print(f"[{tag}] {day} {n + 1}/{len(days)} {time.time() - t0:.2f}s", flush=True)


def cmd_run(a) -> int:
    import resource_guard as rgd
    s14.DIST_MAX = DIST_MAX                        # nur in diesem Prozess (Protokoll Abschnitt Regel)
    _guard_period(a.period)
    days = s35.common_days(a.period)
    outdir = os.path.join(OUT, a.period.lower()); os.makedirs(outdir, exist_ok=True)
    for ch in a.chunk:
        with rgd.ResearchGuard(f"study37-{a.period.lower()}-{ch}", f"GENESIS Studie 37 {a.period} Teil {ch + 1}/{CHUNKS}") as g:
            process(g, chunk_days(ch, CHUNKS, days), outdir, f"{a.period}{ch}", a.period)
    return 0


# ------------------------------------------------------------------------------------------- Auswertung
def load_days(period: str) -> list[dict]:
    d = os.path.join(OUT, period.lower())
    out = []
    if not os.path.isdir(d):
        return out
    for fn in sorted(os.listdir(d)):
        if fn.endswith(".pkl"):
            with open(os.path.join(d, fn), "rb") as f:
                out.append(pickle.load(f))
    return out


def cmd_gate(a) -> int:
    import research_register as rr
    _verify_lock()
    days = s35.common_days("DEV")
    d = os.path.join(OUT, "dev")
    have = {fn[:-4] for fn in os.listdir(d) if fn.endswith(".pkl")} if os.path.isdir(d) else set()
    missing = [x for x in days if x not in have]
    if missing:
        print(f"DEV unvollstaendig: {len(missing)} Tage fehlen (z. B. {missing[:3]})")
        return 2
    res = s35.gate(load_days("DEV"))                 # gleiches Gate wie Studie 35
    res["utc"] = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())
    with open(os.path.join(OUT, "gate.json"), "w", encoding="utf-8") as f:
        json.dump(res, f, indent=1)
    rr.log_experiment(STRATEGY, "H37|ORB5|stopExt|10R|EOD", {"stopTicks": STOP_TICKS, "distMax": DIST_MAX, "fee": 0.5, "slip": 1},
                      DEV[0], DEV[1], "development",
                      {"passed": res["passed"], "days": res["all"]["days"], "meanDayUsd": res["all"].get("meanDayUsd"), "tDay": res["all"].get("tDay")})
    print(json.dumps(res, indent=1))
    return 0


def _r_stats(days: list[dict]) -> dict:
    R = np.array([x["netR"] for r in days for v in r["instr"].values() for x in v.get("trades", [])])
    if not len(R):
        return {"n": 0}
    return {"n": int(len(R)), "meanNetR": round(float(R.mean()), 4), "hit10R": round(float((R >= 9).mean()), 4),
            "stopped": round(float((R <= -0.9).mean()), 4)}


def cmd_report(a) -> int:
    rep = {}
    for period in ("DEV", "TEST"):
        dd = load_days(period)
        if dd:
            rep[period] = s35._splits(dd)
            rep[period]["perTradeR"] = _r_stats(dd)
            if period == "DEV":
                rep[period]["DEV-A"] = s35.stats([s for s in s35.day_series(dd) if DEV_A[0] <= s[0] <= DEV_A[1]])
                rep[period]["DEV-B"] = s35.stats([s for s in s35.day_series(dd) if DEV_B[0] <= s[0] <= DEV_B[1]])
    tst = rep.get("TEST", {}).get("all")
    if tst and tst.get("days"):
        rep["testVerdict"] = {"passed": tst["meanDayUsd"] > 0 and (tst.get("tDay") or -99) >= TEST_T_MIN,
                              "criterion": f"meanDayUsd > 0 und tDay >= {TEST_T_MIN}"}
        mark = os.path.join(OUT, "test_logged.json")
        if not os.path.exists(mark):
            import research_register as rr
            for a0, z0, purpose in TEST:
                y = rep["TEST"].get(a0[:4], {"days": 0})
                rr.log_experiment(STRATEGY, "H37|ORB5|stopExt|10R|EOD", {"test": "einmalig nach DEV-Gate"}, a0, z0, purpose,
                                  {"days": y.get("days"), "meanDayUsd": y.get("meanDayUsd"), "tDay": y.get("tDay"),
                                   "verdictPooled": rep["testVerdict"]["passed"]})
            with open(mark, "w", encoding="utf-8") as f:
                json.dump({"utc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())}, f)
    with open(os.path.join(OUT, "study37_report.json"), "w", encoding="utf-8") as f:
        json.dump(rep, f, indent=1)
    print(json.dumps(rep, indent=1))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="study37")
    sp = ap.add_subparsers(dest="cmd", required=True)
    r = sp.add_parser("run"); r.add_argument("--period", choices=("DEV", "TEST"), required=True)
    r.add_argument("--chunk", type=int, nargs="+", required=True)
    sp.add_parser("gate"); sp.add_parser("report")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "gate": cmd_gate, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
