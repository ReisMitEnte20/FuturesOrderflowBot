"""GENESIS Studie 27 - Studie 26 nur MIT dem Tagestrend, Ausstiegsvarianten (Setups aus Studie 26 Phase 1 wiederverwendet).

Herkunft (ehrlich): Studie 26 (eingefroren STUDY26-v1) hat die Auswahl auf DEV-A nicht bestanden. Auf DEV-A waren alle
Konfigurationen ohne Trendfilter negativ (PF 0,63-0,93), die mit Tagestrend (K02-Anteil >= 2/3) und Ziel 2R positiv, aber mit
zu wenigen Trades (beste: 116, PF 1,30). DEV-B von Studie 26 wurde vor dem Einfrieren dieser Studie NICHT angesehen.

Hypothese: Kontext-Retest -> Heavy Absorption -> Live-Delta-Flip (Studie 26, unveraendert) traegt nur mit dem Tagestrend.
Grid (24): Quelle ANY|CONF2 x Trend T50|T67 (Anteil der RTH-Minuten auf der Handelsseite des VWAP >= 50 % bzw. >= 2/3,
mind. 30 Minuten) x Flip 0.4|POS / 0.4|Q25 x Ausstieg R15|R2|R3 (Ziel 1,5R / 2R / 3R, max. 30 min). Familien = Quelle x Trend.
Setups, VPOC-Meidung (<= 8 Ticks), Stop (Flip-Kerzen-Extrem - 4 Ticks, Abstand 4..60), Ausfuehrung (Markt +100 ms, Slip 1,
fastexec), Kosten (config/) wie Studie 26. Auswahl DEV-A, Gate DEV-B wie Studie 15/26. Reservierte Daten nie.

Pruefung im Lauf: je Tag muessen die zu Studie 26 gleichen Konfigurationen (T67 + R2) exakt die gespeicherten S26-Trades
ergeben, sonst Abbruch (fail closed).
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
import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study14 as s14  # noqa: E402
import study15 as s15  # noqa: E402
import study26 as s26  # noqa: E402

DEV = s26.DEV
DEV_A, DEV_B = s26.DEV_A, s26.DEV_B
MIN_NS = 60 * 1_000_000_000
OUT = os.environ.get("FOB_STUDY27_OUT", "A:/FOB-Data/_state/research/study27")
S26_DAYS = os.path.join(s26.OUT, "days")
LOCK_NAME = "STUDY27_PROTOKOLL.lock.json"

SRCS, TRS, QFS, EXS = ("ANY", "CONF2"), ("T50", "T67"), ("0.4|POS", "0.4|Q25"), ("R15", "R2", "R3")
TREND_THR = {"T50": 0.5, "T67": 2.0 / 3.0}
NEW_EXITS = {"R15": ("R", 1.5, 1800), "R3": ("R", 3.0, 1800)}       # R2 = study14 ("R", 2.0, 1800)
s14.EXITS.update(NEW_EXITS)


def config_ids() -> list[str]:
    return [f"S27|{s}|{t}|{qf}|{e}" for s in SRCS for t in TRS for qf in QFS for e in EXS]


def family(cid: str) -> str:
    p = cid.split("|")
    return f"{p[1]}-{p[2]}"


FAMILIES = tuple(dict.fromkeys(family(c) for c in config_ids()))


def s26_equiv(cid: str) -> str | None:
    """Gleiche Konfiguration in Studie 26 (Trend 2/3 + Ziel 2R), sonst None."""
    _, src, tr, q, f, ex = cid.split("|")
    return f"S26|{src}|TREND|{q}|{f}|R2" if tr == "T67" and ex == "R2" else None


def trend_ok(d: dict, thr: float) -> bool:
    su, sd, nm = d["share"]
    return nm >= s26.TREND_MIN and (su if d["side"] > 0 else sd) >= thr


def candidates(T, day: str, rows: dict, poc_of=None) -> dict:
    """Kandidaten je Konfiguration aus den gespeicherten S26-Setups (Reihenfolge wie Studie 26, VPOC-Meidung immer an)."""
    poc_of = poc_of or (lambda k: s26.running_poc(T, day, k))
    cache: dict[int, bool] = {}

    def vpoc_near(k: int) -> bool:
        if k not in cache:
            poc = poc_of(k); cache[k] = poc is not None and abs(int(T.p[k]) - poc) <= s26.VPOC_AVOID
        return cache[k]
    C = {}
    for cid in config_ids():
        _, src, tr, q, f, ex = cid.split("|")
        out = []
        for d in rows.get(f"{q}|{f}", []):
            if src == "CONF2" and s26.popcount(d["bits"]) < 2:
                continue
            if not trend_ok(d, TREND_THR[tr]):
                continue
            k, side = int(d["k"]), int(d["side"])
            if vpoc_near(k):
                continue
            c = s14.cand(k, side, ex, stop_px=d["struct"], stop_ticks=s26.STOP_TICKS, ref=T.p[k])
            if c:
                out.append(c)
        C[cid] = sorted(out, key=lambda c: c["i"])
    return C


def same_trades(a: list[dict], b: list[dict]) -> bool:
    key = lambda t: (int(t["i"]), int(t["side"]), int(t["entry_ts"]), int(t["exit_ts"]), round(float(t["net"]), 4), t["reason"])
    return [key(t) for t in a] == [key(t) for t in b]


# --------------------------------------------------------------------------------------------- Laeufe
def _guard_ok():
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")
    for nm in (LOCK_NAME, s26.LOCK_NAME, s14.LOCK_NAME, s15.LOCK_NAME):
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"nicht eingefroren oder geaendert ({nm}): {v}")


def _days(chunk: int, chunks: int, rng: tuple[str, str]) -> list[str]:
    days = sorted(f[:10] for f in os.listdir(S26_DAYS) if f.endswith(".pkl") and rng[0] <= f[:10] <= rng[1])
    n = len(days); a, b = (n * chunk) // chunks, (n * (chunk + 1)) // chunks
    return days[a:b]


def _loop(g, days, outdir, fn, tag):
    os.makedirs(outdir, exist_ok=True)
    for k, day in enumerate(days):
        pth = os.path.join(outdir, f"{day}.pkl")
        if os.path.exists(pth):
            continue
        g.check(); t0 = time.time()
        with open(os.path.join(S26_DAYS, f"{day}.pkl"), "rb") as fh:
            d26 = pickle.load(fh)
        T = s14._load_ticks(g, day)
        res = fn(T, day, d26)
        with open(pth + ".tmp", "wb") as fh:
            pickle.dump(res, fh)
        os.replace(pth + ".tmp", pth)
        del T
        if k % 10 == 0:
            print(f"[{tag}] {day} {k + 1}/{len(days)} {time.time() - t0:.2f}s", flush=True)


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    tv, fee = b6._cost()

    def fn(T, day, d26):
        flat = b6.flat_ns(day); C = candidates(T, day, d26["setups"])
        S1 = {cid: s14.execute(T, v, 1, tv, fee, flat, "S27") for cid, v in C.items() if v}
        eq = 0
        for cid in config_ids():
            c26 = s26_equiv(cid)
            if c26 is None:
                continue
            if not same_trades(S1.get(cid, []), d26["S1"].get(c26, [])):
                raise RuntimeError(f"{day}: {cid} weicht von Studie 26 ({c26}) ab")
            eq += 1
        return {"day": day, "n": {cid: len(v) for cid, v in C.items() if v}, "S1": S1, "eq26": eq, "grid": d26["grid"], "s0": d26["s0"]}
    with rgd.ResearchGuard(f"study27-{a.chunk}", f"GENESIS Studie 27 Phase 1 Teil {a.chunk + 1}/{a.chunks}") as g:
        _loop(g, _days(a.chunk, a.chunks, DEV), os.path.join(a.out, "days"), fn, f"run{a.chunk}")
    print("RUN_DONE", flush=True)
    return 0


def cmd_select(a) -> int:
    tv, _ = b6._cost()
    days = [d for d in s14._load(a.out, "days") if DEV_A[0] <= d["day"] <= DEV_A[1]]
    acc = s14.per_config(days, "S1")
    sel, table = {}, {}
    for fam in FAMILIES:
        best = None
        for cid in [c for c in config_ids() if family(c) == fam]:
            m = b6.metrics(s26.g26([t for _, t in acc.get(cid, [])], tv)); table[cid] = {k: m.get(k) for k in ("trades", "pf", "net")}
            if m.get("trades", 0) >= 150 and (m.get("pf") or 0) >= 1.10 and (best is None or m["net"] > table[best]["net"]):
                best = cid
        sel[fam] = best
    with open(os.path.join(a.out, "selected.json"), "w", encoding="utf-8") as fh:
        json.dump({"rule": "je Familie: DEV-A, S1G, trades>=150 und PF>=1,10, hoechster Nettogewinn", "selected": sel, "devA": table}, fh, indent=1)
    print(json.dumps(sel, indent=1))
    return 0


def cmd_confirm(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    with open(os.path.join(a.out, "selected.json"), encoding="utf-8") as fh:
        sel = {c for c in json.load(fh)["selected"].values() if c}
    tv, fee = b6._cost()

    def fn(T, day, d26):
        flat = b6.flat_ns(day); C = candidates(T, day, d26["setups"])
        res = {"day": day, "S1": {}, "S2": {}, "CTRL": {}}
        for cid in sel:
            v = C.get(cid, [])
            res["S1"][cid] = s14.execute(T, v, 1, tv, fee, flat, "S27"); res["S2"][cid] = s14.execute(T, v, 2, tv, fee, flat, "S27")
            res["CTRL"][cid] = s14.controls(T, cid, res["S1"][cid], tv, fee, flat)
        return res
    with rgd.ResearchGuard(f"study27c-{a.chunk}", f"GENESIS Studie 27 Phase 2 Teil {a.chunk + 1}/{a.chunks}") as g:
        _loop(g, _days(a.chunk, a.chunks, DEV_B), os.path.join(a.out, "confirm"), fn, f"conf{a.chunk}")
    print("CONFIRM_DONE", flush=True)
    return 0


def cmd_report(a) -> int:
    """Gate auf DEV-B wie Studie 15/26 (gleiche Schwellen, gleiche Kontrollen)."""
    import pulse_p1 as p1
    import research_register as rr
    import study7 as s7
    tv, fee = b6._cost(); cr = s26.credit(tv)
    with open(os.path.join(a.out, "selected.json"), encoding="utf-8") as fh:
        selj = json.load(fh)
    days = s14._load(a.out, "days")
    A = [d for d in days if DEV_A[0] <= d["day"] <= DEV_A[1]]; Bd = [d for d in days if DEV_B[0] <= d["day"] <= DEV_B[1]]
    accA, accB = s14.per_config(A), s14.per_config(Bd)
    ids = config_ids()
    mA = {c: b6.metrics(s26.g26([t for _, t in accA.get(c, [])], tv)) for c in ids}
    mB = {c: b6.metrics(s26.g26([t for _, t in accB.get(c, [])], tv)) for c in ids}
    diag = {}
    for fam in FAMILIES:
        cs = [c for c in ids if family(c) == fam]
        both = [c for c in cs if mA[c].get("trades", 0) >= 30 and mB[c].get("trades", 0) >= 30]
        diag[fam] = {"configs": len(cs), "positiveA": sum(1 for c in cs if (mA[c].get("net") or 0) > 0),
                     "positiveB": sum(1 for c in cs if (mB[c].get("net") or 0) > 0),
                     "spearmanNetAvsB": round(s14.spearman([mA[c]["net"] for c in both], [mB[c]["net"] for c in both]), 3)
                     if len(both) >= 3 else None,
                     "all": {c: {"A": {k: mA[c].get(k) for k in ("trades", "pf", "net")},
                                 "B": {k: mB[c].get(k) for k in ("trades", "pf", "net")}} for c in cs}}
    conf = s14._load(a.out, "confirm") if os.path.isdir(os.path.join(a.out, "confirm")) else []
    grids = np.vstack([d["grid"] for d in Bd]) if Bd else None
    s0_by = {d["day"]: d["s0"] for d in Bd}
    H, pboot, srs = {}, {}, {}
    for fam, cid in selj["selected"].items():
        if not cid:
            H[fam] = {"cid": None, "pass": False, "reason": "keine Konfiguration erfuellt auf DEV-A trades>=150 und PF>=1.10 (S1G)"}
            continue
        r = {"cid": cid, "devA": mA[cid]}
        recs = [(d["day"], t) for d in conf for t in d["S1"][cid]]
        r["S1G"] = b6.metrics(s26.g26([t for _, t in recs], tv)); r["S1"] = b6.metrics([t for _, t in recs])
        r["S2"] = b6.metrics([t for d in conf for t in d["S2"][cid]])
        dn = np.array([sum(t["net"] + cr for t in d["S1"][cid]) for d in conf], dtype=float)
        r["dayMetrics"] = p1.day_metrics(dn) if len(dn) else {}
        r["byYear"] = {y: b6.metrics(s26.g26([t for dd, t in recs if dd[:4] == y], tv)) for y in ("2023", "2024")}
        r["bySide"] = {s: b6.metrics(s26.g26([t for _, t in recs if t["side"] == sv], tv)) for s, sv in (("long", 1), ("short", -1))}
        r["exitReasons"] = {k: sum(1 for _, t in recs if t["reason"] == k) for k in sorted({t["reason"] for _, t in recs})}
        real = r["S1"].get("net", 0.0); cd, ct = defaultdict(float), defaultdict(float)
        for d in conf:
            for s_, v in d["CTRL"][cid]["dir"].items():
                cd[s_] += v
            for s_, v in d["CTRL"][cid]["time"].items():
                ct[s_] += v
        r["control"] = {"pDir": round(float(np.mean([v >= real for v in cd.values()])), 4) if cd else float("nan"),
                        "pTime": round(float(np.mean([v >= real for v in ct.values()])), 4) if ct else float("nan"),
                        "dirMeanNet": round(float(np.mean(list(cd.values()))), 2) if cd else None,
                        "timeMeanNet": round(float(np.mean(list(ct.values()))), 2) if ct else None, "basis": "S1"}
        ex_day = np.zeros(len(conf)); ex_tot = 0.0; nb = 0
        dayidx = {d["day"]: k for k, d in enumerate(Bd)}
        for i, d in enumerate(conf):
            if d["day"] not in dayidx:
                continue
            for t in d["S1"][cid]:
                tm = int((t["T"] - s0_by[d["day"]]) // MIN_NS); xm_ = int(math.ceil((t["exit_ts"] - s0_by[d["day"]]) / MIN_NS))
                bl = s12.baseline(grids, tm, max(xm_, tm + 1), 1, tv, fee)
                if not math.isnan(bl):
                    ex_day[i] += t["net"] - bl; ex_tot += t["net"] - bl; nb += 1
        r["beta"] = {"excessNet": round(ex_tot, 2), "trades": nb, "pBoot": round(float(p1.block_boot_p(ex_day)), 4) if nb else float("nan"),
                     "basis": "S1"}
        sh = np.array([t["net"] + cr for _, t in recs if t["side"] < 0])
        r["symmetry"] = {"shortTrades": int(len(sh)), "shortNet": round(float(sh.sum()), 2), "pShortNegative": round(s7.side_negative_p(sh), 4)}
        pboot[fam] = p1.block_boot_p(dn) if r["S1"].get("trades", 0) else float("nan")
        sd = dn.std(ddof=1) if len(dn) > 1 else 0
        srs[fam] = float(dn.mean() / sd) if sd > 0 else float("nan"); r["_dn"] = dn
        H[fam] = r
    hp = p1.holm(pboot) if pboot else {}
    log = rr._read_log(rr.LOG)
    n_logged = len({(x["strategy"], x["configId"]) for x in log if not x["strategy"].startswith("STUDY27/")})
    n_known = n_logged + len(ids); n_cons = n_known + 30
    for fam, r in H.items():
        if not r.get("cid"):
            continue
        s1g = r["S1G"]; neg = sum(1 for y in r["byYear"].values() if y.get("trades", 0) and y.get("net", 0) < 0); sy = r["symmetry"]
        ph = hp.get(fam, float("nan"))
        gate = {"trades>=100": s1g.get("trades", 0) >= 100, "pf(S1G)>=1.10": (s1g.get("pf") or 0) >= 1.10,
                "expectancy(S1G)>0": (s1g.get("expectancy") or 0) > 0, "netS1>0(Stress)": (r["S1"].get("net") or 0) > 0,
                "pDir<0.10": r["control"]["pDir"] < 0.10, "pTime<0.10(kausal)": r["control"]["pTime"] < 0.10,
                "holm<=0.20": not math.isnan(ph) and ph <= 0.20, "kill:keinNegJahr": neg == 0,
                "beta:excess>0&p<0.10": r["beta"]["excessNet"] > 0 and not math.isnan(r["beta"]["pBoot"]) and r["beta"]["pBoot"] < 0.10,
                "symmetry:shortNotSigNeg": math.isnan(sy["pShortNegative"]) or not (sy["shortNet"] < 0 and sy["pShortNegative"] < 0.10)}
        r.update({"gate": gate, "pass": all(gate.values()), "pBoot": round(float(pboot[fam]), 4), "pHolm": round(float(ph), 4),
                  "daySharpe": round(srs[fam], 4) if not math.isnan(srs[fam]) else None,
                  "dsr": {str(N): round(b6.deflated_sharpe(r["_dn"], [v for v in srs.values() if not math.isnan(v)], N), 4)
                          for N in (n_known, n_cons)} if len(r["_dn"]) > 2 else {}})
    rep = {"study": "GENESIS Studie 27 (Studie 26 nur mit dem Tagestrend, Ausstiegsvarianten)",
           "protocol": "docs/genesis/STUDY27_PROTOKOLL.md", "devA": DEV_A, "devB": DEV_B, "daysA": len(A), "daysB": len(Bd),
           "nConfigs": len(ids), "C_RT_ticks_S1": round(2 + 2 * fee / tv, 3), "C_RT_ticks_S1G": round(2 + 2 * fee / tv - s15.G26_CREDIT_TICKS_RT, 3),
           "selection": selj, "families": {f: {k: v for k, v in r.items() if not k.startswith("_")} for f, r in H.items()},
           "overfitDiagnostics": diag, "multipleTesting": {"configs": len(ids), "loggedBefore": n_logged, "NKnown": n_known, "NConservative": n_cons},
           "equalToStudy26Days": sum(1 for d in days if d.get("eq26")), "survivors": [f for f, r in H.items() if r.get("pass")]}
    with open(os.path.join(a.out, "study27_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"], "selected": selj["selected"]}, indent=1, default=float))
    if a.log:
        prm = {"protocol": "STUDY27_PROTOKOLL.md", "engine": "fastexec tickgenau, Markt, Latenz 100 ms", "grid": len(ids),
               "selection": "DEV-A", "gate": "DEV-B", "cost": "S1G primaer, S1 Stress", "setups": "Studie 26 Phase 1 (STUDY26-v1)"}
        recs = [(f"STUDY27/{fam}", r.get("cid") or "none", prm, DEV[0], DEV[1], "development",
                 {"trades": r.get("S1G", {}).get("trades", 0), "net": r.get("S1G", {}).get("net"), "pf": r.get("S1G", {}).get("pf"),
                  "pDir": r.get("control", {}).get("pDir"), "pTime": r.get("control", {}).get("pTime"), "pHolm": r.get("pHolm"),
                  "pass": r.get("pass", False), "gridConfigsInFamily": diag[fam]["configs"]}) for fam, r in H.items()]
        n = s12._locked_append(recs)
        print(f"log: {n} -> {n + len(recs)}")
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description="GENESIS Studie 27")
    ap.add_argument("cmd", choices=["run", "select", "confirm", "report"])
    ap.add_argument("--chunk", type=int, default=0)
    ap.add_argument("--chunks", type=int, default=1)
    ap.add_argument("--out", default=OUT)
    ap.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    os.makedirs(a.out, exist_ok=True)
    return {"run": cmd_run, "select": cmd_select, "confirm": cmd_confirm, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
