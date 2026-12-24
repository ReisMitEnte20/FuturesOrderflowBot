"""GENESIS Studie 5: P1 Vola-Ueberraschung (H4-N03, theta 1.25, bis 15:59), P2 Erststunden-Orderfluss, P3 Nacht-Orderfluss.

Protokoll (vorab registriert): docs/genesis/STUDY5_PROTOKOLL.md
  python study5.py run    [--start 2021-01-01 --end 2024-06-30] [--out DIR]
  python study5.py report [--out DIR] [--log]
Nur Forschung: keine Orders, keine Broker, keine Live-Dateien.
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
import fastexec as fx  # noqa: E402
import study2 as s2  # noqa: E402
import tickengine as te  # noqa: E402
from risk import RiskManager  # noqa: E402

p1 = s2.p1
NS = s2.NS
MIN_NS = s2.MIN_NS
THETA, THETA_LO = 1.25, 1.0
Q_EVENT = 2.0 / 3.0
BASE_DAYS, RANGE_DAYS, HIST_MIN = 20, 20, 40
STOP_RANGE_MULT = 2.0
WARMUP_DAYS = 40
CLEAN_END = "2022-12-26"
DEV = s2.DEV
OUT = os.environ.get("FOB_STUDY5_OUT", "A:/FOB-Data/_state/research/study5")
CONFIGS = s2.CONFIGS
SEEDS = s2.SEEDS
RISK = s2.RISK
VARIANTS = ("N03/HI", "N03/LO", "OF1/OI", "OF1/RET", "OFN/OI", "OFN/RET")
PRIMARY = ("N03/HI", "OF1/OI", "OFN/OI")
CONTRAST = {"N03/HI": "N03/LO", "OF1/OI": "OF1/RET", "OFN/OI": "OFN/RET"}


# --------------------------------------------------------------------------------------------- Merkmale
def day_feats(day: str, p, v, a, t) -> dict:
    """Alle Merkmale eines Tages; jedes nur aus Trades vor seiner Entscheidungszeit."""
    start, end = s2.session_bounds(day)
    o930, o1030, o1031 = s2.et_time_ns(day, 9, 30), s2.et_time_ns(day, 10, 30), s2.et_time_ns(day, 10, 31)
    c1600 = min(s2.et_time_ns(day, 16, 0), end)
    flat = min(s2.et_time_ns(day, 15, 59), end - MIN_NS)
    f = {"day": day, "flat": int(flat), "t1031": int(o1031), "t0930": int(o930)}
    # Erststunde: Minuten-Eroeffnungen 09:30..10:30 (61)
    mins = o930 + np.arange(61, dtype=np.int64) * MIN_NS
    idx = np.searchsorted(t, mins, "left")
    ok = bool(np.all(idx < len(t)) and np.all(t[np.minimum(idx, len(t) - 1)] < mins + MIN_NS))
    if ok:
        o = p[idx].astype(float)
        d = np.diff(np.log(o))
        f["rv"] = float(np.sqrt((d ** 2).sum())); f["ret"] = float(np.log(o[-1] / o[0]))
    else:
        f["rv"] = f["ret"] = None
    i0, i1 = int(np.searchsorted(t, o930, "left")), int(np.searchsorted(t, o1030, "left"))
    if i1 - i0 >= 100:
        q = v[i0:i1].astype(np.int64)
        f["oi1"] = float((a[i0:i1].astype(np.int64) * q).sum() / q.sum()); f["r1"] = int(p[i1 - 1]) - int(p[i0])
    else:
        f["oi1"] = f["r1"] = None
    j0 = int(np.searchsorted(t, start, "left"))
    if i0 - j0 >= 100:
        q = v[j0:i0].astype(np.int64)
        f["oin"] = float((a[j0:i0].astype(np.int64) * q).sum() / q.sum()); f["rn"] = int(p[i0 - 1]) - int(p[j0])
    else:
        f["oin"] = f["rn"] = None
    k1 = int(np.searchsorted(t, c1600, "left"))
    f["rng"] = int(p[i0:k1].max() - p[i0:k1].min()) if k1 - i0 >= 100 else None
    f["i1031"] = int(np.searchsorted(t, o1031, "left")); f["i0930"] = i0
    return f


class History:
    """Nur Vortage (gueltig): rv (letzte 20), |oi1|, |r1|, |oin|, |rn| (expandierend), RTH-Spanne (letzte 20)."""

    def __init__(self):
        self.rv, self.rng = [], []
        self.x = defaultdict(list)

    def update(self, f: dict) -> None:
        if f["rv"] is not None:
            self.rv.append(f["rv"])
        if f["rng"] is not None:
            self.rng.append(f["rng"])
        for k in ("oi1", "r1", "oin", "rn"):
            if f[k] is not None:
                self.x[k].append(abs(f[k]))

    def base(self) -> float | None:
        return float(np.mean(self.rv[-BASE_DAYS:])) if len(self.rv) >= BASE_DAYS else None

    def stop_ticks(self) -> int | None:
        return int(round(STOP_RANGE_MULT * np.mean(self.rng[-RANGE_DAYS:]))) if len(self.rng) >= RANGE_DAYS else None

    def q(self, k: str) -> float | None:
        return float(np.quantile(self.x[k], Q_EVENT)) if len(self.x[k]) >= HIST_MIN else None


def events(f: dict, h: History) -> dict:
    """{variante: (Entscheidungsindex, Seite)} fuer den Tag f, nur mit Historie h (Vortage)."""
    out = {}
    if h.stop_ticks() is None:
        return out
    b = h.base()
    if f["rv"] is not None and b and f["ret"] != 0:
        s = f["rv"] / b
        side = int(np.sign(f["ret"]))
        if s > THETA:
            out["N03/HI"] = (f["i1031"], side)
        elif s < THETA_LO:
            out["N03/LO"] = (f["i1031"], side)
    for var, k, idx in (("OF1/OI", "oi1", "i1031"), ("OF1/RET", "r1", "i1031"), ("OFN/OI", "oin", "i0930"), ("OFN/RET", "rn", "i0930")):
        q = h.q(k)
        if f[k] is None or q is None or f[k] == 0:
            continue
        if abs(f[k]) >= q:
            out[var] = (f[idx], int(np.sign(f[k])))
    return out


def run_day(day, p, t, f: dict, ev: dict, stop_ticks: int, cost) -> dict:
    rth = (s2.et_time_ns(day, 9, 30), s2.et_time_ns(day, 16, 0))
    fl = f["flat"]
    out = {}
    for vno, var in enumerate(VARIANTS):
        if var not in ev:
            continue
        i, side = ev[var]
        if i >= len(t) or t[i] >= fl:
            continue
        sig = te.Signal(side, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=int(stop_ticks)), te.TargetSpec(), contracts=1, tag=var)
        res = {}
        for name, (slip, lat) in CONFIGS.items():
            trs = fx.run_signals(day, p, t, [(i, sig)], RiskManager(RISK, cost.tick_value), s2._cfg(cost, slip, lat, fl, fl), var)
            res[name] = [s2._rec(x, rth) for x in trs]
        ctrl = {}
        for seed in SEEDS:
            rng = np.random.default_rng([seed, int(day.replace("-", "")), vno, 5])
            rs = te.Signal(int(rng.choice((-1, 1))), te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=int(stop_ticks)), te.TargetSpec(),
                           contracts=1, tag="RANDOM")
            trs = fx.run_signals(day, p, t, [(i, rs)], RiskManager(RISK, cost.tick_value), s2._cfg(cost, 1, 250, fl, fl), "RANDOM")
            ctrl[seed] = round(sum(x.net_usd for x in trs), 2)
        res["CTRL"] = ctrl; out[var] = res
    return out


# --------------------------------------------------------------------------------------------- Lauf
def cmd_run(a) -> int:
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(a.start, a.end, "development")
    out = a.out; os.makedirs(os.path.join(out, "days"), exist_ok=True)
    cost = p1._cost(); days = p1.trading_days(a.start, a.end)
    good = [d for d in days if (p1.manifest(d) or {}).get("status") in p1.GOOD]
    h = History()
    with rgd.ResearchGuard("study5", f"GENESIS Studie 5 {a.start}..{a.end}") as g:
        for k, day in enumerate(good):
            t0 = time.time(); d = p1._read(g, day)
            if d is None:
                continue
            p, v, s, t = d
            path = os.path.join(out, "days", f"{day}.pkl")
            f = day_feats(day, p, v, s, t)
            trade = k >= WARMUP_DAYS
            ev = events(f, h) if trade else {}
            if not os.path.exists(path):
                res = {"day": day, "idx": k, "warmup": not trade, "feats": {kk: f[kk] for kk in ("rv", "ret", "oi1", "r1", "oin", "rn", "rng")},
                       "base": h.base(), "stopTicks": h.stop_ticks(), "events": ev}
                if trade and ev:
                    res["s5"] = run_day(day, p, t, f, ev, h.stop_ticks(), cost)
                with open(path + ".tmp", "wb") as fh:
                    pickle.dump(res, fh)
                os.replace(path + ".tmp", path)
            h.update(f)
            g.done(day)
            if k % 50 == 0:
                print(f"{day} {k + 1}/{len(good)} Ereignisse {sorted(ev)} {time.time() - t0:.1f}s", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Auswertung
def variant_report(days: list[dict], var: str) -> dict:
    tdays = [d for d in days if not d["warmup"]]
    rep = {}
    for name in CONFIGS:
        recs = [(d["day"],) + r for d in tdays for r in ((d.get("s5", {}).get(var) or {}).get(name) or [])]
        rep[name] = p1.trade_metrics([r[1:] for r in recs])
        if name == "M0":
            net_day = np.array([sum(r[9] for r in recs if r[0] == d["day"]) for d in tdays], dtype=float)
            rep["M0"].update(p1.day_metrics(net_day)); rep["_dayNet"] = net_day
            rep["byYear"] = {y: p1.trade_metrics([r[1:] for r in recs if r[0][:4] == y]) for y in ("2021", "2022", "2023", "2024")}
            rep["bySide"] = {s: p1.trade_metrics([r[1:] for r in recs if r[4] == sv]) for s, sv in (("long", 1), ("short", -1))}
            rep["clean"] = p1.trade_metrics([r[1:] for r in recs if r[0] <= CLEAN_END])
            rep["contaminated"] = p1.trade_metrics([r[1:] for r in recs if r[0] > CLEAN_END])
            rep["exitReasons"] = dict(sorted(((k, sum(1 for r in recs if r[8] == k)) for k in {r[8] for r in recs})))
            rep["_netTrades"] = np.array([r[9] for r in recs], dtype=float)
            g = np.array([r[10] for r in recs], dtype=float)
            rep["grossTicksMean"] = round(float(g.mean()), 2) if len(g) else None
    tot = defaultdict(float)
    for d in tdays:
        for s, v in ((d.get("s5", {}).get(var) or {}).get("CTRL") or {}).items():
            tot[s] += v
    real = rep["M0"].get("net", 0.0)
    rep["control"] = {"seedNets": {int(k): round(v, 2) for k, v in tot.items()},
                      "p": round(float(np.mean([v >= real for v in tot.values()])), 4) if tot else None}
    return rep


def cmd_report(a) -> int:
    days = s2.load_days(a.out)
    if not days:
        print("keine Tagesergebnisse"); return 1
    import research_register as rr
    from study3 import welch
    rep = {"study": "GENESIS Studie 5", "protocol": "docs/genesis/STUDY5_PROTOKOLL.md", "days": len(days),
           "tradedDays": sum(1 for d in days if not d["warmup"]), "range": [days[0]["day"], days[-1]["day"]],
           "multipleTesting": {"configsBeforeStudy5": 32, "newConfigs": len(VARIANTS), "total": 32 + len(VARIANTS),
                               "plusPreselectionH4N03Charge3N": 18, "registerCountsAtReport": rr.counts()}}
    vars_ = {v: variant_report(days, v) for v in VARIANTS}
    p_mech, wl = {}, {}
    for v in PRIMARY:
        w = welch(vars_[v]["_netTrades"], vars_[CONTRAST[v]]["_netTrades"])
        wl[f"{v}>{CONTRAST[v]}"] = w; p_mech[v] = w["pOneSided"] if w else float("nan")
    p_boot = {v: (p1.block_boot_p(vars_[v]["_dayNet"]) if len(vars_[v]["_dayNet"]) else float("nan")) for v in PRIMARY}
    hp = p1.holm(p_boot)
    out_v = {}
    for v, r in vars_.items():
        m0 = r["M0"]; yrs = r["byYear"]
        neg_years = sum(1 for y_ in yrs.values() if y_.get("trades", 0) and y_.get("net", 0) < 0)
        prim = v in PRIMARY
        gate = {"trades>=200": m0.get("trades", 0) >= 200, "pf>=1.10": (m0.get("pf") or 0) >= 1.10,
                "expectancy>0": (m0.get("expectancy") or 0) > 0, "netS2>0": (r["S2"].get("net") or 0) > 0,
                "controlP<0.10": r["control"]["p"] is not None and r["control"]["p"] < 0.10,
                "holm<=0.20": prim and hp[v] <= 0.20, "mechP<0.10": prim and p_mech[v] < 0.10, "kill:negYears<2": neg_years < 2}
        if v == "N03/HI":
            c = r["clean"]
            gate["clean2021-2022:net>0&pf>=1"] = (c.get("net") or 0) > 0 and (c.get("pf") or 0) >= 1.0
        out_v[v] = {k: x for k, x in r.items() if not k.startswith("_")} | {"gate": gate, "pass": prim and all(gate.values()),
                                                                          "negYears": neg_years, "primary": prim}
    rep["variants"] = out_v
    rep["welch"] = wl
    rep["pBlockBoot"] = {k: round(float(x), 4) for k, x in p_boot.items()}
    rep["pMech"] = {k: round(float(x), 4) for k, x in p_mech.items()}
    rep["holm"] = {k: round(float(x), 4) for k, x in hp.items()}
    rep["eventCounts"] = {v: sum(1 for d in days if not d["warmup"] and v in d["events"]) for v in VARIANTS}
    rep["survivors"] = [v for v, r in out_v.items() if r["pass"]]
    with open(os.path.join(a.out, "study5_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"], "holm": rep["holm"], "pMech": rep["pMech"], "events": rep["eventCounts"],
                      "M0": {v: out_v[v]["M0"] for v in VARIANTS}, "gates": {v: out_v[v]["gate"] for v in PRIMARY}},
                     indent=1, default=float))
    if a.log:
        prm = {"protocol": "STUDY5_PROTOKOLL.md", "configs": list(CONFIGS), "theta": THETA, "q_event": round(Q_EVENT, 4)}
        for v, r in out_v.items():
            rr.log_experiment(f"STUDY5/{v}", "S5-M0", prm, rep["range"][0], rep["range"][1], "development",
                              {"trades": r["M0"].get("trades", 0), "net": r["M0"].get("net"), "pf": r["M0"].get("pf"),
                               "pControl": r["control"]["p"], "pHolm": rep["holm"].get(v), "pMech": rep["pMech"].get(v),
                               "pass": r["pass"]})
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--start", default=DEV[0]); r.add_argument("--end", default=DEV[1]); r.add_argument("--out", default=OUT)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return cmd_run(a) if a.cmd == "run" else cmd_report(a)


if __name__ == "__main__":
    raise SystemExit(main())
