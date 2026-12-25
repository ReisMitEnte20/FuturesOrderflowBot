"""GENESIS Studie 24 - Intraday-Momentum (Gao, Han, Li, Zhou 2018, J. Financial Economics 129: "Market intraday momentum"):
Die Rendite der ersten halben Stunde (Vortagesschluss 16:00 -> 10:00 ET) sagt die Richtung der letzten halben Stunde voraus.
Ausfuehrung in MNQ: Entscheidung um 15:30 ET, Markt, flat 15:59. Walk-Forward DEV + Robustheit 2019/2020.

Protokoll (vorab registriert, eingefroren vor dem Lauf): docs/genesis/STUDY24_PROTOKOLL.md
  python study24.py run    --range dev|rob --chunk K --chunks N
  python study24.py report [--log]
Klasse B (Literatur, nicht aus DEV abgeleitet). Ausfuehrung: Positionsmanager aus Studie 23 (= fastexec-Regeln), 1 MNQ.
"""
from __future__ import annotations

import argparse
import itertools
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
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study14 as s14  # noqa: E402
import study15 as s15  # noqa: E402
import study17 as s17  # noqa: E402
import study23 as s23  # noqa: E402
import xmarket as xm  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
ROB = (("2019-05-06", "2019-12-31", "robustness"), ("2020-01-01", "2020-12-31", "stress"))
OUT = os.environ.get("FOB_STUDY24_OUT", "A:/FOB-Data/_state/research/study24")
LOCK_NAME = "STUDY24_PROTOKOLL.lock.json"
CREDIT_RT = s15.G26_CREDIT_TICKS_RT
SIGS = ("R1", "R1R12", "R12", "R1RTH")
STOPS = (100, 400)                  # Ticks ab Fill; 400 = praktisch kein Stop (Literatur ohne Stop)
FEATS = ("hv", "day_f")
BASES = [(g, st) for g in SIGS for st in STOPS]                      # 8
COMBOS = list(range(len(BASES)))
FOLDS = s17.FOLDS
MIN_TRADES_PER_YEAR = 50
N_NULL = 1000
DEFAULT = BASES.index(("R1", 400))                                    # literaturnah, nur beschreibend
HIST_N = 20
HV_MIN_HIST = 10


# --------------------------------------------------------------------------------------------- Signale
def prices_at(t, p, day: str) -> dict:
    """Preis des letzten Trades mit Zeit <= 09:30 / 10:00 / 15:00 / 15:30 / 16:00 ET (NaN, wenn keiner)."""
    keys = {"p930": (9, 30), "p10": (10, 0), "p15": (15, 0), "p1530": (15, 30), "p16": (16, 0)}
    grid = np.array([b6.et_ns(day, h, m) for h, m in keys.values()], dtype=np.int64)
    v = xm.last_price_at(t, p, grid)
    return dict(zip(keys, v))


def returns_of(px: dict, prev_close: float | None) -> dict:
    with np.errstate(invalid="ignore", divide="ignore"):
        r1 = math.log(px["p10"] / prev_close) if prev_close and np.isfinite(px["p10"]) else float("nan")
        r1rth = math.log(px["p10"] / px["p930"]) if np.isfinite(px["p10"]) and np.isfinite(px["p930"]) else float("nan")
        r12 = math.log(px["p1530"] / px["p15"]) if np.isfinite(px["p1530"]) and np.isfinite(px["p15"]) else float("nan")
    return {"r1": r1, "r1rth": r1rth, "r12": r12}


def side_of(sig: str, r: dict) -> int:
    s1 = int(np.sign(r["r1"])) if np.isfinite(r["r1"]) else 0
    s12_ = int(np.sign(r["r12"])) if np.isfinite(r["r12"]) else 0
    if sig == "R1":
        return s1
    if sig == "R1R12":
        return s1 if s1 != 0 and s1 == s12_ else 0
    if sig == "R12":
        return s12_
    if sig == "R1RTH":
        return int(np.sign(r["r1rth"])) if np.isfinite(r["r1rth"]) else 0
    raise ValueError(sig)


def hv_flag(r1: float, hist_abs_r1: list[float]) -> bool:
    """|r1| >= Median |r1| der vorherigen (bis zu 20) Tage; nur Vortage, mindestens 10 Werte."""
    h = [x for x in hist_abs_r1 if np.isfinite(x)]
    if len(h) < HV_MIN_HIST or not np.isfinite(r1):
        return False
    return abs(r1) >= float(np.median(h))


def _run(T, k, side, st, flat, tv, fee):
    f = max(int(np.searchsorted(T.t, T.t[k] + s23.LAT_NS, "left")), k + 1)
    if f >= T.n:
        return None
    fill = int(T.p[f]) + side * s23.SLIP
    return s23.manage(T.t, T.p, k, side, fill - side * st, None, flat, tv, fee)


def day_events(T, prev_close: float | None, hist_abs_r1: list[float], tv: float, fee: float) -> dict:
    d = T.day; s0 = bars1m.session_start_ns(d); flat = b6.flat_ns(d)
    out = {"day": d, "events": [], "grid": s12.session_grid(T, s0, flat), "s0": int(s0), "r": None}
    if T.n == 0:
        return out
    px = prices_at(T.t, T.p, d); r = returns_of(px, prev_close); out["r"] = r
    t_dec = b6.et_ns(d, 15, 30)
    if flat < b6.et_ns(d, 15, 59) or prev_close is None:
        return out                                     # verkuerzter Handelstag oder kein Vortagesschluss
    k = int(np.searchsorted(T.t, t_dec, "right"))      # erster Trade NACH 15:30:00 (Informationsstand <= 15:30:00)
    if k >= T.n or T.t[k] >= flat:
        return out
    hv = hv_flag(r["r1"], hist_abs_r1)
    for bi, (sig, st) in enumerate(BASES):
        side = side_of(sig, r)
        if side == 0:
            continue
        day_f = bool(np.isfinite(px["p1530"]) and np.isfinite(px["p930"]) and side * (px["p1530"] - px["p930"]) > 0)
        rr = _run(T, k, side, st, flat, tv, fee)
        if rr is None:
            continue
        rc = _run(T, k, -side, st, flat, tv, fee)
        ft = {"hv": hv, "day_f": day_f}
        out["events"].append({"b": bi, "k": int(k), "ts": int(T.t[k]), "f": int(side),
                              "bits": sum(1 << j for j, nm in enumerate(FEATS) if ft[nm]),
                              "res": (rr["net"], int(T.t[rr["fill_i"]]), int(T.t[rr["exit_i"]]), rr["gross"], rr["reason"]),
                              "ctl": rc["net"] if rc else 0.0})
    return out


# --------------------------------------------------------------------------------------------- Lauf
def _guard_ok(rng_name: str):
    import research_register as rr
    if rng_name == "dev":
        rr.check_use(DEV[0], DEV[1], "development")
    else:
        for a, b, pur in ROB:
            rr.check_use(a, b, pur)
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"{LOCK_NAME} nicht eingefroren oder geaendert: {v}")


def chunk_days(rng_name: str, k: int, n: int):
    if rng_name == "dev":
        alld = xm.good_days("MNQ", "2019-01-01", DEV[1]); tr = [d for d in alld if DEV[0] <= d <= DEV[1]]
    else:
        alld = xm.good_days("MNQ", "2019-01-01", ROB[1][1]); tr = [d for d in alld if ROB[0][0] <= d <= ROB[1][1]]
    sz = math.ceil(len(tr) / n); mine = tr[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = alld.index(mine[0])
    return alld[max(0, j - HIST_N - 1):j], mine


def close_16(T, day: str) -> float | None:
    v = xm.last_price_at(T.t, T.p, np.array([b6.et_ns(day, 16, 0)], dtype=np.int64))[0]
    return float(v) if np.isfinite(v) else None


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok(a.range)
    out = os.path.join(a.out, a.range); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = chunk_days(a.range, a.chunk, a.chunks)
    with rgd.ResearchGuard(f"study24-{a.range}-{a.chunk}", f"GENESIS Studie 24 {a.range} Teil {a.chunk + 1}/{a.chunks}") as g:
        hist, prev = [], None                 # hist: |r1| der Vortage; prev: (Tag, Schluss 16:00)
        for k, day in enumerate(warm + days):
            pth = os.path.join(out, f"{day}.pkl")
            g.check(); t0 = time.time()
            T = xm.load_ticks(g, "MNQ", day)
            pc = prev[1] if prev is not None and prev[0] == s14.s7.prev_trading_day(day) else None
            if k >= len(warm) and not os.path.exists(pth):
                res = day_events(T, pc, hist[-HIST_N:], tv, fee)
                with open(pth + ".tmp", "wb") as fh:
                    pickle.dump(res, fh)
                os.replace(pth + ".tmp", pth)
            r1 = returns_of(prices_at(T.t, T.p, day), pc)["r1"] if T.n else float("nan")
            hist.append(abs(r1) if np.isfinite(r1) else float("nan")); hist = hist[-HIST_N:]
            prev = (day, close_16(T, day)) if T.n else None
            del T
            if k % 20 == 0:
                print(f"[run{a.chunk}] {day} {k + 1}/{len(warm) + len(days)} {time.time() - t0:.2f}s", flush=True)
    print("RUN_DONE", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Auswertung
def load_table(out: str, sub: str, tv: float, lo: str, hi: str) -> dict:
    days = [d for d in s14._load(out, sub) if lo <= d["day"] <= hi]
    cols = defaultdict(list)
    for di, d in enumerate(days):
        for r in d["events"]:
            cols["dayi"].append(di); cols["b"].append(r["b"]); cols["bits"].append(r["bits"]); cols["f"].append(r["f"])
            cols["netS1"].append(r["res"][0]); cols["ctl"].append(r["ctl"])
    bits = np.array(cols["bits"], dtype=np.int64)
    M = np.stack([(bits >> j) & 1 == 1 for j in range(len(FEATS))], axis=1) if len(bits) else np.zeros((0, len(FEATS)), bool)
    netS1 = np.array(cols["netS1"], dtype=float)
    return {"days": [d["day"] for d in days], "nDays": len(days), "dayi": np.array(cols["dayi"], dtype=np.int64),
            "b": np.array(cols["b"], dtype=np.int64), "f": np.array(cols["f"], dtype=np.int64), "M": M,
            "netS1": netS1, "net": netS1 + CREDIT_RT * tv, "ctl": np.array(cols["ctl"], dtype=float) + CREDIT_RT * tv}


def rules() -> list[tuple]:
    F = range(len(FEATS)); out = [()]
    for r in (1, 2):
        for fs in itertools.combinations(F, r):
            for vals in itertools.product((1, 0), repeat=r):
                out.append(tuple(zip(fs, vals)))
    return out


def rule_mask(M, rule):
    m = np.ones(len(M), bool)
    for j, v in rule:
        m &= M[:, j] if v else ~M[:, j]
    return m


def name(rule, combo) -> str:
    g, st = BASES[combo]
    return f"{g}|SL{st}|" + ("&".join(("" if v else "!") + FEATS[j] for j, v in rule) or "ohneFilter")


def select_idx(tab, day_set, rule, combo):
    ev = np.flatnonzero(np.isin(tab["dayi"], day_set) & (tab["b"] == combo))
    return ev[rule_mask(tab["M"][ev], rule)]


def train_scores(tab, trd, R):
    nd = len(trd); remap = np.full(tab["nDays"], -1); remap[trd] = np.arange(nd); out = []
    for ri, rule in enumerate(R):
        for c in COMBOS:
            idx = select_idx(tab, trd, rule, c); y = tab["net"][idx]
            if len(y) < 20:
                continue
            dsum = np.bincount(remap[tab["dayi"][idx]], weights=y, minlength=nd); sd = dsum.std(ddof=1)
            t = float(dsum.mean() / sd * math.sqrt(nd)) if sd > 0 else 0.0
            wsum, lsum = y[y > 0].sum(), -y[y <= 0].sum()
            out.append((t, int(len(y)), float(y.sum()), float(wsum / lsum) if lsum > 0 else float("inf"), ri, c))
    return out


def pf(x):
    return round(float(x[x > 0].sum() / -x[x <= 0].sum()), 3) if len(x) and (x <= 0).any() else None


def stats_for(tab, idx) -> dict:
    import pulse_p1 as p1
    y = tab["net"][idx]; y1 = tab["netS1"][idx]
    by = defaultdict(float)
    for q in idx:
        by[tab["days"][tab["dayi"][q]][:4]] += tab["net"][q]
    dn = np.bincount(tab["dayi"][idx], weights=y, minlength=tab["nDays"]) if len(idx) else np.zeros(tab["nDays"])
    eq = np.cumsum(y); dd = float((np.maximum.accumulate(eq) - eq).max()) if len(y) else 0.0
    return {"trades": int(len(y)), "netS1G": round(float(y.sum()), 2), "netS1": round(float(y1.sum()), 2), "pfS1G": pf(y),
            "longS1G": round(float(y[tab["f"][idx] > 0].sum()), 2), "shortS1G": round(float(y[tab["f"][idx] < 0].sum()), 2),
            "byYear": {k: round(v, 2) for k, v in sorted(by.items())}, "maxDD": round(dd, 2),
            "pBoot": round(float(p1.block_boot_p(dn)), 4) if len(y) > 10 else None}


def cmd_report(a) -> int:
    import pulse_p1 as p1
    tv, fee = b6._cost()
    tab = load_table(a.out, "dev", tv, DEV[0], DEV[1]); days = np.array(tab["days"]); R = rules()
    rng = np.random.default_rng(24)
    folds, sel_all, null_all, dir_all, oos_daily = [], [], np.zeros(N_NULL), np.zeros(N_NULL), []
    last_sel = None
    for tr, te_ in FOLDS:
        trd = np.flatnonzero((days >= tr[0]) & (days <= tr[1])); ted = np.flatnonzero((days >= te_[0]) & (days <= te_[1]))
        sc = train_scores(tab, trd, R)
        elig = [s for s in sc if s[1] >= MIN_TRADES_PER_YEAR * len(trd) / 252.0 and s[3] >= 1.10 and s[2] > 0]
        fold = {"train": tr, "test": te_, "nScored": len(sc), "nEligible": len(elig)}
        dsum = np.zeros(len(ted)); remap = {d: k for k, d in enumerate(ted)}
        if elig:
            best = max(elig); rule, c = R[best[4]], best[5]; last_sel = (rule, c)
            idx = select_idx(tab, ted, rule, c); y = tab["net"][idx]
            fold.update({"selected": name(rule, c), "trainStats": {"t": round(best[0], 3), "trades": best[1], "net": round(best[2], 2),
                                                                   "pf": round(best[3], 3)},
                         "oos": {"trades": int(len(y)), "net": round(float(y.sum()), 2), "netS1": round(float(tab["netS1"][idx].sum()), 2),
                                 "pf": pf(y)}})
            cache = {}
            for zz, pk in enumerate(rng.integers(0, len(elig), N_NULL)):
                if pk not in cache:
                    cache[pk] = float(tab["net"][select_idx(tab, ted, R[elig[pk][4]], elig[pk][5])].sum())
                null_all[zz] += cache[pk]
            flip = rng.random((N_NULL, len(idx))) < 0.5
            dir_all += np.where(flip, tab["ctl"][idx][None, :], y[None, :]).sum(axis=1)
            for q in idx:
                dsum[remap[tab["dayi"][q]]] += tab["net"][q]
            sel_all += [int(q) for q in idx]
        else:
            fold["selected"] = None
        oos_daily.append(dsum); folds.append(fold)
    sel = np.array(sel_all, dtype=np.int64)
    xs = tab["net"][sel] if len(sel) else np.zeros(0); xs1 = tab["netS1"][sel] if len(sel) else np.zeros(0)
    dn = np.concatenate(oos_daily); real = float(xs.sum())
    by_year = defaultdict(float)
    for q in sel:
        by_year[tab["days"][tab["dayi"][q]][:4]] += tab["net"][q]
    p_boot = float(p1.block_boot_p(dn)) if len(dn) > 10 and len(xs) else float("nan")
    gate_dev = {"trades>=100": len(xs) >= 100, "pf(S1G)>=1.15": (pf(xs) or 0) >= 1.15,
                "netS1>0(Stress)": bool(len(xs1) and xs1.sum() > 0),
                "jedesOOSJahr>0": len(by_year) == 3 and all(v > 0 for v in by_year.values()),
                "bootstrap_p<0.05": not math.isnan(p_boot) and p_boot < 0.05,
                "zufallsRegel_p<0.10": bool(len(xs)) and float(np.mean(null_all >= real)) < 0.10,
                "zufallsRichtung_p<0.10": bool(len(xs)) and float(np.mean(dir_all >= real)) < 0.10}
    desc = {name((), c): stats_for(tab, select_idx(tab, np.arange(tab["nDays"]), (), c)) for c in COMBOS}
    rep = {"study": "GENESIS Studie 24 (Intraday-Momentum, Gao/Han/Li/Zhou 2018, MNQ)", "protocol": "docs/genesis/STUDY24_PROTOKOLL.md",
           "events": int(len(tab["b"])), "days": tab["nDays"], "rulesPerFold": len(R) * len(COMBOS),
           "featureRates": {nm: round(float(tab["M"][:, j].mean()), 4) for j, nm in enumerate(FEATS)} if len(tab["M"]) else {},
           "folds": folds,
           "oos": {"trades": int(len(xs)), "netS1G": round(real, 2), "netS1": round(float(xs1.sum()), 2), "pfS1G": pf(xs),
                   "byYear": {k: round(v, 2) for k, v in sorted(by_year.items())}, "dayMetrics": p1.day_metrics(dn) if len(dn) else {},
                   "pBoot": None if math.isnan(p_boot) else round(p_boot, 4),
                   "pRandomRule": round(float(np.mean(null_all >= real)), 4), "pRandomDir": round(float(np.mean(dir_all >= real)), 4)},
           "gateDev": gate_dev, "allNoFilter_descriptive_DEV": desc}
    rob_dir = os.path.join(a.out, "rob")
    if os.path.isdir(rob_dir) and last_sel is not None:
        tr_ = load_table(a.out, "rob", tv, ROB[0][0], ROB[1][1]); alld = np.arange(tr_["nDays"])
        sel_r = stats_for(tr_, select_idx(tr_, alld, *last_sel)); sel_r["config"] = name(*last_sel)
        dfl = stats_for(tr_, select_idx(tr_, alld, (), DEFAULT)); dfl["config"] = name((), DEFAULT)
        gate_rob = {"auswahl:netS1G>0": sel_r["netS1G"] > 0, "auswahl:netS1>0": sel_r["netS1"] > 0,
                    "auswahl:pf>=1.10": (sel_r["pfS1G"] or 0) >= 1.10, "auswahl:trades>=40": sel_r["trades"] >= 40}
        rep.update({"robust_2019_2020": {"selectedFold3": sel_r, "default": dfl,
                                          "allNoFilter": {name((), c): stats_for(tr_, select_idx(tr_, alld, (), c)) for c in COMBOS}},
                    "gateRob": gate_rob})
    else:
        gate_rob = {"rob_vorhanden": False}
        rep["gateRob"] = gate_rob
    rep["pass"] = all(gate_dev.values()) and all(gate_rob.values())
    with open(os.path.join(a.out, "study24_report.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({k: rep.get(k) for k in ("oos", "gateDev", "gateRob", "pass")}, indent=1, default=float))
    for f in folds:
        print(f["test"], f.get("selected"), f.get("trainStats"), f.get("oos"))
    if "robust_2019_2020" in rep:
        print("ROB sel", rep["robust_2019_2020"]["selectedFold3"]); print("ROB default", rep["robust_2019_2020"]["default"])
    if a.log:
        prm = {"protocol": "STUDY24_PROTOKOLL.md", "engine": "Positionsmanager Studie 23 (= fastexec-Regeln), Markt, Latenz 100 ms",
               "rulesPerFold": rep["rulesPerFold"], "selection": "Walk-Forward 3 Folds + Robustheit 2019/2020", "cost": "S1G primaer, S1 Stress"}
        recs = [("STUDY24/INTRADAY-MOMENTUM", "|".join(str(f.get("selected")) for f in folds), prm, DEV[0], DEV[1], "development",
                 {"trades": rep["oos"]["trades"], "net": rep["oos"]["netS1G"], "pf": rep["oos"]["pfS1G"], "pass": rep["pass"],
                  "gridConfigsInFamily": rep["rulesPerFold"]})]
        if "robust_2019_2020" in rep:
            sr = rep["robust_2019_2020"]["selectedFold3"]
            for lo_, hi_, pur in ROB:
                recs.append(("STUDY24/INTRADAY-MOMENTUM", sr["config"], prm, lo_, hi_, pur,
                             {"trades": None, "net": sr["byYear"].get(lo_[:4], 0.0), "pass": rep["pass"], "gridConfigsInFamily": 1}))
        n = s12._locked_append(recs)
        print(f"log: {n} -> {n + len(recs)}")
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--out", default=OUT); r.add_argument("--range", choices=("dev", "rob"), default="dev")
    r.add_argument("--chunk", type=int, default=0); r.add_argument("--chunks", type=int, default=1)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
