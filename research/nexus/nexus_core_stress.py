"""NEXUS-Kern Stress- und Strukturauswertung (NEXUS-CORE-1.0-STRESS), rein beschreibend, aendert kein Gate-Urteil.

Protokoll: docs/nexus/NEXUS_KERN_STRESS_PROTOKOLL.md (vor dem ersten Ergebnis eingefroren).
  python nexus_core_stress.py run    --chunk K --chunks N   KOMBI-FULL-Signale neu (identischer Kern) + Ausfuehrungsvarianten
  python nexus_core_stress.py report [--log]               Schlupf 1/2/3/5 Ticks, Latenz 100/250/500/1000/2000 ms,
                                                            ohne beste 5/10 Tage, max. Drawdown, Tageszeit, Marktphase
"""
from __future__ import annotations

import argparse
import json
import math
import os
import sys
import time
from datetime import datetime, timezone

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
import nexus_core as nc  # noqa: E402

VERSION = "NEXUS-CORE-1.0-STRESS"
OUT = os.environ.get("FOB_NEXUS_STRESS_OUT", "A:/FOB-Data/_state/nexus/core_v1_stress")
LOCK = os.path.normpath(os.path.join(HERE, "..", "..", "docs", "nexus", "locks", "NEXUS_KERN_STRESS.lock.json"))
VARIANTS = {"base": (1, 100.0), "slip2": (2, 100.0), "slip3": (3, 100.0), "slip5": (5, 100.0),
            "lat250": (1, 250.0), "lat500": (1, 500.0), "lat1000": (1, 1000.0), "lat2000": (1, 2000.0)}
HOURS = ((10, 11), (11, 12), (12, 13), (13, 14), (14, 15))


def run_variants(D, sigs: list, tv: float, fee: float) -> dict:
    return {k: nc.execute(D, sigs, tv, fee, slip=s, lat=l) for k, (s, l) in VARIANTS.items()}


def max_drawdown(daily: list) -> float:
    eq = np.cumsum(np.asarray(daily, dtype=np.float64))
    if len(eq) == 0:
        return 0.0
    peak = np.maximum.accumulate(np.concatenate(([0.0], eq)))[1:]
    return float(np.max(peak - eq))


def without_best(daily: dict, k: int) -> float:
    best = set(sorted(daily, key=lambda d: daily[d], reverse=True)[:k])
    return float(sum(v for d, v in daily.items() if d not in best))


def hour_bucket(day: str, t_ns: int) -> str:
    for a, b in HOURS:
        if nc.et_ns(day, a, 0) <= t_ns < nc.et_ns(day, b, 0):
            return f"{a:02d}-{b:02d}"
    return "15+"


def _guard() -> None:
    import research_register as rr
    nc._guard_ok()
    v = rr.verify_freeze(LOCK)
    if not v.get("ok"):
        raise rr.RegisterViolation(f"Stress-Auswertung nicht eingefroren oder geaendert: {v}")


def cmd_run(a) -> int:
    import resource_guard as rgd
    from study35 import cost
    _guard()
    tv, fee = cost("MNQ")
    days = nc._days()
    dev = [d for d in days if nc.DEV[0] <= d <= nc.DEV[1]]
    sz = math.ceil(len(dev) / a.chunks); mine = dev[a.chunk * sz:(a.chunk + 1) * sz]
    if not mine:
        return 0
    j = days.index(mine[0]); warm = days[max(0, j - nc.WARM):j]
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    cf = {c: nc.CONFIGS[c] for c in nc.KOMBI["KOMBI-FULL"]}
    hist: list = []
    with rgd.ResearchGuard(f"nexus-stress-{a.chunk}", f"NEXUS-Kern Stress Teil {a.chunk + 1}/{a.chunks}") as g:
        for k, day in enumerate(warm + mine):
            g.check(); t0 = time.time()
            pth = os.path.join(out, f"{day}.json")
            D = nc._load(g, day)
            if day in mine and not os.path.exists(pth):
                ctx = nc.make_ctx(day, hist, D, nc._same, tv)
                s = nc.day_signals(D, ctx, cf)
                sigs = s[nc.KOMBI["KOMBI-FULL"][0]] + s[nc.KOMBI["KOMBI-FULL"][1]]
                res = {"day": day, "q": ctx.get("q"), "d20": ctx.get("d20"), "n_sig": len(sigs),
                       "variants": run_variants(D, sigs, tv, fee)}
                with open(pth + ".tmp", "w", encoding="utf-8") as f:
                    json.dump(res, f)
                os.replace(pth + ".tmp", pth)
            hist.append(nc.day_summary(D)); hist = hist[-(nc.D20_N + 5):]
            del D
            if k % 50 == 0:
                print(f"[stress{a.chunk}] {day} {k + 1}/{len(warm) + len(mine)} {time.time() - t0:.2f}s", flush=True)
    print("RUN_DONE", flush=True)
    return 0


def summarize(R: dict, days: list) -> dict:
    rep = {"variants": {}, "structure": {}}
    for v in VARIANTS:
        daily = {d: sum(x["net"] for x in R[d]["variants"][v]) for d in days}
        tr = [x for d in days for x in R[d]["variants"][v]]
        pos = sum(x["net"] for x in tr if x["net"] > 0); neg = -sum(x["net"] for x in tr if x["net"] < 0)
        rep["variants"][v] = {"trades": len(tr), "net": round(sum(daily.values()), 2),
                              "pf": round(pos / neg, 3) if neg > 0 else None,
                              "net_per_trade": round(sum(daily.values()) / len(tr), 3) if tr else None,
                              "ohne_beste5": round(without_best(daily, 5), 2), "ohne_beste10": round(without_best(daily, 10), 2),
                              "max_dd": round(max_drawdown([daily[d] for d in days]), 2)}
    base = [(d, x) for d in days for x in R[d]["variants"]["base"]]
    d20s = sorted(R[d]["d20"] for d in days if R[d]["d20"])
    t1, t2 = (d20s[len(d20s) // 3], d20s[2 * len(d20s) // 3]) if d20s else (0, 0)

    def agg(keyf):
        out: dict = {}
        for d, x in base:
            k = keyf(d, x)
            o = out.setdefault(k, {"trades": 0, "net": 0.0, "win": 0})
            o["trades"] += 1; o["net"] = round(o["net"] + x["net"], 2); o["win"] += x["net"] > 0
        return dict(sorted(out.items()))
    rep["structure"]["tageszeit"] = agg(lambda d, x: hour_bucket(d, x["T"]))
    rep["structure"]["richtung"] = agg(lambda d, x: "long" if x["side"] > 0 else "short")
    rep["structure"]["jahr"] = agg(lambda d, x: d[:4])
    rep["structure"]["vola_d20"] = agg(lambda d, x: "niedrig" if R[d]["d20"] < t1 else ("mittel" if R[d]["d20"] < t2 else "hoch"))
    rep["structure"]["q"] = agg(lambda d, x: "0.8-1.0" if R[d]["q"] < 1.0 else ("1.0-1.3" if R[d]["q"] < 1.3 else ">=1.3"))
    rep["structure"]["ausstieg"] = agg(lambda d, x: x["reason"])
    rep["structure"]["d20_terzile_ticks"] = [t1, t2]
    return rep


def cmd_report(a) -> int:
    _guard()
    days_all = sorted(f[:-5] for f in os.listdir(os.path.join(a.out, "days")) if f.endswith(".json"))
    R = {}
    for d in days_all:
        with open(os.path.join(a.out, "days", f"{d}.json"), encoding="utf-8") as f:
            R[d] = json.load(f)
    days = [d for d in days_all if nc.DEV[0] <= d <= nc.DEV[1]]
    rep = {"version": VERSION, "core": nc.VERSION, "generatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
           "days": len(days), **summarize(R, days)}
    with open(os.path.join(a.out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(rep, f, ensure_ascii=False, indent=1)
    print(json.dumps(rep["variants"], ensure_ascii=False))
    print(json.dumps(rep["structure"], ensure_ascii=False))
    if a.log:
        import research_register as rr
        rr.log_experiment("NEXUS/CORE1-STRESS/KOMBI-FULL", VERSION, {"variants": {k: list(v) for k, v in VARIANTS.items()},
                          "descriptive": True}, nc.DEV[0], nc.DEV[1], "development",
                          {k: {"net": v["net"], "pf": v["pf"], "trades": v["trades"]} for k, v in rep["variants"].items()})
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--chunk", type=int, default=0); r.add_argument("--chunks", type=int, default=1)
    r.add_argument("--out", default=OUT)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
