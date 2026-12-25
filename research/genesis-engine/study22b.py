"""GENESIS Studie 22B - ORB-Basis ohne Filter: Robustheit 2019 und Stress 2020 (keine Auswahl, feste Varianten).

Protokoll (vorab registriert, eingefroren vor dem Lauf): docs/genesis/STUDY22B_PROTOKOLL.md
  python study22b.py run    --chunk K --chunks N [--out DIR]
  python study22b.py report [--out DIR] [--log]
Hintergrund: In Studie 22 (DEV) fiel die Walk-Forward-Auswahl mit Kontextfiltern durch. Die beschreibende Tabelle zeigte aber,
dass das einfache ORB ohne Filter mit weitem Stop (S_VA) und langem Halten (R2/EOD) in vielen Varianten in allen DEV-Jahren
positiv war. Weil das erst nach Sichtung von DEV auffiel, wird es hier auf Daten geprueft, die ORB nie gesehen hat
(Registerbloecke Y2019 'robustness', Y2020 'stress'). Tageslogik unveraendert aus study22 (importiert, eingefroren).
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
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study22 as s22  # noqa: E402
import xmarket as xm  # noqa: E402

OUT = os.environ.get("FOB_STUDY22B_OUT", "A:/FOB-Data/_state/research/study22b")
LOCK_NAME = "STUDY22B_PROTOKOLL.lock.json"
RANGE = ("2019-05-06", "2020-12-31")
BLOCKS = (("2019-05-06", "2019-12-31", "robustness"), ("2020-01-01", "2020-12-31", "stress"))
EXITS = ("R2", "EOD")
CONFIGS = [(b, x) for b in s22.BASES for x in EXITS]            # 24, alle werden berichtet
PRIMARY = ((15, "RET", "S_VA"), "R2")                             # vorab: in allen 4 DEV-Jahren positiv, hoechstes DEV-Netto
N_NULL = 2000


def _guard_ok():
    import research_register as rr
    for a, b, pur in BLOCKS:
        rr.check_use(a, b, pur)
    for nm in (LOCK_NAME, s22.LOCK_NAME):
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"{nm} nicht eingefroren oder geaendert: {v}")


def chunk_days(k: int, n: int) -> tuple[list[str], list[str]]:
    alld = xm.good_days("MNQ", *RANGE)
    sz = math.ceil(len(alld) / n); mine = alld[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = alld.index(mine[0])
    return alld[max(0, j - s22.HIST_N):j], mine


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = chunk_days(a.chunk, a.chunks)
    with rgd.ResearchGuard(f"study22b-{a.chunk}", f"GENESIS Studie 22B Teil {a.chunk + 1}/{a.chunks}") as g:
        hist = []
        for k, day in enumerate(warm + days):
            pth = os.path.join(out, f"{day}.pkl")
            g.check(); t0 = time.time()
            T = xm.load_ticks(g, "MNQ", day)
            if k >= len(warm) and not os.path.exists(pth):
                res = s22.day_events(T, hist, tv, fee)
                with open(pth + ".tmp", "wb") as fh:
                    pickle.dump(res, fh)
                os.replace(pth + ".tmp", pth)
            sm = s22.day_summary(T)
            if sm:
                hist.append(sm); hist = hist[-s22.HIST_N:]
            del T
            if k % 10 == 0:
                print(f"[run{a.chunk}] {day} {k + 1}/{len(warm) + len(days)} {time.time() - t0:.2f}s", flush=True)
    print("RUN_DONE", flush=True)
    return 0


def pf(x):
    return round(float(x[x > 0].sum() / -x[x <= 0].sum()), 3) if len(x) and (x <= 0).any() else None


def stats(rows, tv):
    """rows: Liste (Tag, Seite, netS1, ctlS1). S1G = S1 + G26-Gutschrift."""
    cr = s22.CREDIT_RT * tv
    y = np.array([r[2] for r in rows]) + cr; y1 = np.array([r[2] for r in rows])
    eq = np.cumsum(y); dd = float((np.maximum.accumulate(eq) - eq).max()) if len(y) else 0.0
    by_y = defaultdict(float); by_s = defaultdict(float)
    for r, v in zip(rows, y):
        by_y[r[0][:4]] += v; by_s["long" if r[1] > 0 else "short"] += v
    return {"trades": len(y), "netS1G": round(float(y.sum()), 2), "netS1": round(float(y1.sum()), 2), "pfS1G": pf(y),
            "win": round(float((y > 0).mean()), 3) if len(y) else None, "maxDD": round(dd, 2),
            "byYear": {k: round(v, 2) for k, v in sorted(by_y.items())}, "bySide": {k: round(v, 2) for k, v in by_s.items()}}


def cmd_report(a) -> int:
    import pulse_p1 as p1
    tv, fee = b6._cost()
    days = [d for d in s12_load(a.out) if RANGE[0] <= d["day"] <= RANGE[1]]
    cr = s22.CREDIT_RT * tv
    per = {}
    for base, ex in CONFIGS:
        bi = s22.BASES.index(base); xi = s22.XRUN.index(ex); rows = []
        for d in days:
            for e in d["events"]:
                if e["b"] == bi and e["res"][xi] is not None:
                    rows.append((d["day"], e["f"], e["res"][xi][0], e["ctl"][xi]))
        per[f"OR{base[0]}|{base[1]}|{base[2]}|{ex}"] = (rows, stats(rows, tv))
    pk = f"OR{PRIMARY[0][0]}|{PRIMARY[0][1]}|{PRIMARY[0][2]}|{PRIMARY[1]}"
    rows, st = per[pk]
    y = np.array([r[2] for r in rows]) + cr; yc = np.array([0.0 if r[3] is None else r[3] for r in rows]) + cr
    rng = np.random.default_rng(2222)
    flip = rng.random((N_NULL, len(y))) < 0.5
    p_dir = float(np.mean(np.where(flip, yc[None, :], y[None, :]).sum(axis=1) >= y.sum())) if len(y) else float("nan")
    dlist = [d["day"] for d in days if d.get("ctx")]; dmap = {d: k for k, d in enumerate(dlist)}
    dn = np.zeros(len(dlist))
    for r, v in zip(rows, y):
        dn[dmap[r[0]]] += v
    p_boot = float(p1.block_boot_p(dn)) if len(y) else float("nan")
    fam_pos = sum(1 for _, (_, s_) in per.items() if s_["netS1G"] > 0)
    gate = {"trades>=60": st["trades"] >= 60, "netS1G>0": st["netS1G"] > 0, "netS1>0(Stress)": st["netS1"] > 0,
            "pf(S1G)>=1.10": (st["pfS1G"] or 0) >= 1.10,
            "2019>0&2020>0": st["byYear"].get("2019", 0) > 0 and st["byYear"].get("2020", 0) > 0,
            "zufallsRichtung_p<0.10": p_dir < 0.10, "bootstrap_p<0.10": p_boot < 0.10,
            "familie>=15/24 positiv": fam_pos >= 15}
    rep = {"study": "GENESIS Studie 22B (ORB-Basis ohne Filter, Robustheit 2019 / Stress 2020, keine Auswahl)",
           "protocol": "docs/genesis/STUDY22B_PROTOKOLL.md", "range": RANGE, "daysWithContext": len(dlist), "primary": pk,
           "primaryStats": {**st, "pRandomDir": round(p_dir, 4), "pBoot": round(p_boot, 4), "dayMetrics": p1.day_metrics(dn)},
           "familyPositive": f"{fam_pos}/{len(CONFIGS)}", "gate": gate, "pass": all(gate.values()),
           "allConfigs": {k: s_ for k, (_, s_) in per.items()}}
    with open(os.path.join(a.out, "study22b_report.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({k: rep[k] for k in ("primary", "primaryStats", "familyPositive", "gate", "pass")}, indent=1, default=float))
    for k, (_, s_) in sorted(per.items(), key=lambda kv: -kv[1][1]["netS1G"]):
        print(f"{s_['netS1G']:9.0f} {s_['trades']:4d} pf {s_['pfS1G']} dd {s_['maxDD']:7.0f} {k:28s} {s_['byYear']} {s_['bySide']}")
    if a.log:
        prm = {"protocol": "STUDY22B_PROTOKOLL.md", "engine": "fastexec tickgenau, Markt, Latenz 100 ms", "configs": len(CONFIGS),
               "selection": "keine (vorab festgelegte Hauptvariante)", "cost": "S1G primaer, S1 Stress"}
        recs = []
        for a_, b_, pur in BLOCKS:
            yy = a_[:4]
            recs.append(("STUDY22B/ORB-BASIS", pk, prm, a_, b_, pur,
                         {"trades": sum(1 for r in rows if r[0][:4] == yy), "net": st["byYear"].get(yy, 0.0), "pass": rep["pass"],
                          "gridConfigsInFamily": len(CONFIGS)}))
        n = s12._locked_append(recs)
        print(f"log: {n} -> {n + len(recs)}")
    return 0


def s12_load(out):
    return s22.s14._load(out, "days")


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--out", default=OUT); r.add_argument("--chunk", type=int, default=0)
    r.add_argument("--chunks", type=int, default=1)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    raise SystemExit(main())
