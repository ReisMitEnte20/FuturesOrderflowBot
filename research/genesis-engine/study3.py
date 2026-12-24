"""GENESIS Studie 3 (G11 Hawkes-Endogenitaet -> Umkehr, G20 Propagator-Residuum-Umkehr) auf 30-min-Fenstern.

Protokoll (vorab registriert): docs/genesis/STUDY3_PROTOKOLL.md
  python study3.py run    [--start 2021-01-01 --end 2024-06-30] [--out DIR]   sequenziell, Checkpoint je Tag
  python study3.py report [--out DIR] [--log]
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
from collections import defaultdict, deque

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
WIN_MIN = 30
WIN_NS = WIN_MIN * MIN_NS
BIN_NS = 10 * NS
BLOCKS, BINS_PER_BLOCK, MIN_BLOCK_EVENTS, MIN_VALID_BLOCKS = 6, 30, 30, 4
MIN_TRADES = 100
HIST_LEN, HIST_MIN = 120, 40
STOP_BEYOND, MIN_STOP, TARGET_FRAC, MIN_TARGET, MIN_EVENT = 2, 8, 0.5, 8, 8
HOLD_MS = WIN_MIN * 60_000
LAST_ENTRY_MIN, FLAT_MIN = WIN_MIN + 1, 1
DEV = s2.DEV
OUT = os.environ.get("FOB_STUDY3_OUT", "A:/FOB-Data/_state/research/study3")
WARMUP_DAYS = 40
VARIANTS = ("G11/HIGH", "G11/LOW", "G20/RES", "G20/RAW")
PRIMARY = ("G11/HIGH", "G20/RES")
CONFIGS = s2.CONFIGS
SEEDS = s2.SEEDS
RISK = s2.RISK


# --------------------------------------------------------------------------------------------- Fenstermerkmale
def nhat_from_counts(cnt: np.ndarray) -> float:
    """cnt: Ereigniszahlen je 10-s-Bin eines Fensters (BLOCKS*BINS_PER_BLOCK). Momenten-Proxy der Verzweigungsrate."""
    fs = []
    for b in cnt.reshape(BLOCKS, BINS_PER_BLOCK):
        if b.sum() < MIN_BLOCK_EVENTS:
            continue
        m = b.mean()
        fs.append(b.var(ddof=1) / m)
    if len(fs) < MIN_VALID_BLOCKS:
        return float("nan")
    f = float(np.mean(fs))
    return max(0.0, 1.0 - 1.0 / math.sqrt(f)) if f > 0 else 0.0


def window_feats(day: str, p, v, a, t) -> dict:
    """Merkmale je 30-min-Fenster. Fenster w nutzt nur Trades mit start + w*30min <= t < start + (w+1)*30min."""
    start, end = s2.session_bounds(day)
    nw = int(-(-(end - start) // WIN_NS))
    sel = (t >= start) & (t < end)
    p, v, a, t = p[sel], v[sel], a[sel], t[sel]
    w_of = (t - start) // WIN_NS
    ws = np.arange(nw)
    i0 = np.searchsorted(w_of, ws, "left"); i1 = np.searchsorted(w_of, ws, "right")
    # Aggressor-Ereignisse: gleiche Millisekunde + gleiche Seite = ein Ereignis
    ms = t // 1_000_000
    newev = np.r_[True, (ms[1:] != ms[:-1]) | (a[1:] != a[:-1])] if len(t) else np.zeros(0, bool)
    evt = t[newev]
    nbins = nw * BLOCKS * BINS_PER_BLOCK
    cnt = np.bincount(((evt - start) // BIN_NS).astype(np.int64), minlength=nbins)[:nbins].reshape(nw, -1)
    bars = s2.minute_bars(p, v, a, t, start) if len(t) else None
    out = {k: np.full(nw, np.nan) for k in ("o", "c", "hi", "lo", "r", "S", "N", "rv", "nhat")}
    for w in range(nw):
        lo_, hi_ = int(i0[w]), int(i1[w])
        n = hi_ - lo_
        out["N"][w] = n
        if n == 0:
            continue
        pw = p[lo_:hi_].astype(np.int64)
        out["o"][w], out["c"][w], out["hi"][w], out["lo"][w] = pw[0], pw[-1], pw.max(), pw.min()
        out["r"][w] = pw[-1] - pw[0]
        out["S"][w] = float((a[lo_:hi_].astype(np.int64) * v[lo_:hi_].astype(np.int64)).sum())
        msel = (bars["m"] >= w * WIN_MIN) & (bars["m"] < (w + 1) * WIN_MIN)
        rr = bars["r"][msel]; rr = rr[~np.isnan(rr)]
        out["rv"][w] = float((rr ** 2).sum())
        out["nhat"][w] = nhat_from_counts(cnt[w])
    out["valid"] = (out["N"] >= MIN_TRADES) & ~np.isnan(out["nhat"])
    out["bucket"] = s2.buckets(ws * WIN_MIN, start)
    out["wend"] = start + (ws + 1) * WIN_NS
    return out


# --------------------------------------------------------------------------------------------- Historie / Schwellen
class History:
    """Je Bucket die letzten 120 gueltigen Fenster aus Vortagen: (r, S, nhat)."""

    def __init__(self):
        self.h = defaultdict(lambda: deque(maxlen=HIST_LEN))

    def thresholds(self) -> dict:
        out = {}
        for b, dq in self.h.items():
            if len(dq) < HIST_MIN:
                continue
            x = np.array(dq, dtype=float); r, S, n = x[:, 0], x[:, 1], x[:, 2]
            ss = float((S * S).sum()); beta = float((r * S).sum() / ss) if ss > 0 else 0.0
            ar = np.abs(r)
            out[b] = {"qr80": float(np.quantile(ar, 0.8)), "qr90": float(np.quantile(ar, 0.9)),
                      "qn80": float(np.quantile(n, 0.8)), "qn50": float(np.quantile(n, 0.5)),
                      "beta": beta, "qD90": float(np.quantile(np.abs(r - beta * S), 0.9))}
        return out

    def update(self, f: dict) -> None:
        for w in np.flatnonzero(f["valid"]):
            self.h[int(f["bucket"][w])].append((float(f["r"][w]), float(f["S"][w]), float(f["nhat"][w])))


def classify(f: dict, w: int, thr: dict) -> dict:
    """Varianten, die im Fenster w ausloesen: {variante: (seite, X)}."""
    r, S, n = float(f["r"][w]), float(f["S"][w]), float(f["nhat"][w])
    out = {}
    ar = abs(r)
    if ar >= max(thr["qr80"], MIN_EVENT):
        if n >= thr["qn80"]:
            out["G11/HIGH"] = (-int(np.sign(r)), r)
        elif n < thr["qn50"]:
            out["G11/LOW"] = (-int(np.sign(r)), r)
    D = r - thr["beta"] * S
    if abs(D) >= max(thr["qD90"], MIN_EVENT):
        out["G20/RES"] = (-int(np.sign(D)), D)
    if ar >= max(thr["qr90"], MIN_EVENT):
        out["G20/RAW"] = (-int(np.sign(r)), r)
    return out


def events(day: str, t, f: dict, thr: dict) -> list[dict]:
    _, end = s2.session_bounds(day)
    last_entry = end - LAST_ENTRY_MIN * MIN_NS
    ev = []
    for w in np.flatnonzero(f["valid"]):
        b = int(f["bucket"][w]); we = int(f["wend"][w])
        if b not in thr or we > last_entry:
            continue
        hits = classify(f, int(w), thr[b])
        if not hits:
            continue
        i = int(np.searchsorted(t, we, "left"))
        if i >= len(t):
            continue
        c, hi, lo = int(f["c"][w]), int(f["hi"][w]), int(f["lo"][w])
        var = {}
        for name, (side, x) in hits.items():
            stop = max(hi + STOP_BEYOND, c + MIN_STOP) if side < 0 else min(lo - STOP_BEYOND, c - MIN_STOP)
            var[name] = {"side": side, "x": round(float(x), 2), "stop": stop, "tgt": max(MIN_TARGET, int(round(TARGET_FRAC * abs(x))))}
        ev.append({"i": i, "w": int(w), "wend": we, "bucket": b, "nhat": round(float(f["nhat"][w]), 4), "r": float(f["r"][w]),
                   "var": var})
    return ev


def signal(e: dict, side: int | None = None, stop_ticks: int | None = None) -> te.Signal:
    tgt = te.TargetSpec("FIXED_TICKS", ticks=e["tgt"])
    if side is None:
        return te.Signal(e["side"], te.StopSpec("STRUCTURAL_ABSOLUTE", price=e["stop"]), tgt, contracts=1, max_hold_ms=HOLD_MS, tag="S3")
    return te.Signal(side, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=int(stop_ticks)), tgt, contracts=1, max_hold_ms=HOLD_MS,
                     tag="RANDOM")


def run_day(day, p, t, ev, cost) -> dict:
    start, end = s2.session_bounds(day)
    le, fl = end - LAST_ENTRY_MIN * MIN_NS, end - FLAT_MIN * MIN_NS
    rth = (s2.et_time_ns(day, 9, 30), s2.et_time_ns(day, 16, 0))
    out = {}
    for vno, var in enumerate(VARIANTS):
        sel = [(e["i"], e["var"][var]) for e in ev if var in e["var"]]
        sigs = [(i, signal(x)) for i, x in sel]
        res = {}
        for name, (slip, lat) in CONFIGS.items():
            trs = fx.run_signals(day, p, t, sigs, RiskManager(RISK, cost.tick_value), s2._cfg(cost, slip, lat, le, fl), "S3")
            res[name] = [s2._rec(x, rth) for x in trs]
        by_i = dict(sel); ctrl = {}
        for seed in SEEDS:
            rng = np.random.default_rng([seed, int(day.replace("-", "")), vno, 3])
            rs = [(r[0], signal(by_i[r[0]], side=int(rng.choice((-1, 1))), stop_ticks=int(r[16]))) for r in res["M0"]]
            trs = fx.run_signals(day, p, t, rs, RiskManager(RISK, cost.tick_value), s2._cfg(cost, 1, 250, le, fl), "RANDOM")
            ctrl[seed] = round(sum(x.net_usd for x in trs), 2)
        res["CTRL"] = ctrl; res["signals"] = len(sel); out[var] = res
    return out


# --------------------------------------------------------------------------------------------- Lauf
def cmd_run(a) -> int:
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(a.start, a.end, "development")          # fail-closed: nur DEV
    out = a.out; os.makedirs(os.path.join(out, "days"), exist_ok=True)
    cost = p1._cost(); days = p1.trading_days(a.start, a.end)
    good = [d for d in days if (p1.manifest(d) or {}).get("status") in p1.GOOD]
    hist = History()
    with rgd.ResearchGuard("study3", f"GENESIS Studie 3 {a.start}..{a.end}") as g:
        for k, day in enumerate(good):
            t0 = time.time(); d = p1._read(g, day)
            if d is None:
                continue
            p, v, s, t = d
            path = os.path.join(out, "days", f"{day}.pkl")
            f = window_feats(day, p, v, s, t)
            trade = k >= WARMUP_DAYS
            ev = events(day, t, f, hist.thresholds()) if trade else []
            if not os.path.exists(path):
                res = {"day": day, "idx": k, "warmup": not trade, "events": ev,
                       "win": {kk: f[kk] for kk in ("bucket", "valid", "r", "S", "N", "rv", "nhat", "c")}}
                if trade:
                    res["s3"] = run_day(day, p, t, ev, cost)
                with open(path + ".tmp", "wb") as fh:
                    pickle.dump(res, fh)
                os.replace(path + ".tmp", path)
            hist.update(f)
            g.done(day)
            if k % 25 == 0:
                print(f"{day} {k + 1}/{len(good)} Ereignisse {len(ev)} {time.time() - t0:.1f}s", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Auswertung
def variant_report(days: list[dict], var: str) -> dict:
    tdays = [d for d in days if not d["warmup"]]
    rep = {}
    for name in CONFIGS:
        recs = [(d["day"],) + r for d in tdays for r in ((d.get("s3", {}).get(var) or {}).get(name) or [])]
        rep[name] = p1.trade_metrics([r[1:] for r in recs])
        if name == "M0":
            net_day = np.array([sum(r[9] for r in recs if r[0] == d["day"]) for d in tdays], dtype=float)
            rep["M0"].update(p1.day_metrics(net_day)); rep["_dayNet"] = net_day
            rep["byYear"] = {y: p1.trade_metrics([r[1:] for r in recs if r[0][:4] == y]) for y in ("2021", "2022", "2023", "2024")}
            rep["bySide"] = {s: p1.trade_metrics([r[1:] for r in recs if r[4] == sv]) for s, sv in (("long", 1), ("short", -1))}
            rep["bySeg"] = {s: p1.trade_metrics([r[1:] for r in recs if r[3] == s]) for s in ("RTH", "NIGHT")}
            rep["exitReasons"] = dict(sorted(((k, sum(1 for r in recs if r[8] == k)) for k in {r[8] for r in recs})))
            rep["_netTrades"] = np.array([r[9] for r in recs], dtype=float)
    tot = defaultdict(float)
    for d in tdays:
        for s, v in ((d.get("s3", {}).get(var) or {}).get("CTRL") or {}).items():
            tot[s] += v
    real = rep["M0"].get("net", 0.0)
    rep["control"] = {"seedNets": {int(k): round(v, 2) for k, v in tot.items()},
                      "p": round(float(np.mean([v >= real for v in tot.values()])), 4) if tot else None}
    return rep


def welch(x: np.ndarray, y: np.ndarray) -> dict | None:
    if len(x) < 3 or len(y) < 3:
        return None
    se = math.sqrt(x.var(ddof=1) / len(x) + y.var(ddof=1) / len(y))
    tstat = (x.mean() - y.mean()) / se if se > 0 else float("nan")
    return {"diffPerTrade": round(float(x.mean() - y.mean()), 2), "t": round(float(tstat), 3), "pOneSided": round(1 - s2._norm_cdf(tstat), 4)}


def g11_regression(days: list[dict]) -> dict:
    X, y = [], []
    for d in days:
        if d["warmup"]:
            continue
        w = d["win"]
        for k in range(len(w["valid"]) - 1):
            if not (w["valid"][k] and w["valid"][k + 1]):
                continue
            r, n = float(w["r"][k]), float(w["nhat"][k])
            X.append([1.0, r, math.log(float(w["N"][k])), float(w["rv"][k]), n, n * r]); y.append(float(w["c"][k + 1] - w["c"][k]))
    X, y = np.array(X), np.array(y)
    b, se = s2.newey_west_ols(y, X)
    tt = b[5] / se[5]
    return {"n": int(len(y)), "coef": [float(x) for x in b], "se": [float(x) for x in se],
            "names": ["const", "r", "lnN", "RV", "nhat", "nhat*r"], "t_interaction": round(float(tt), 3),
            "pOneSided_b5_lt_0": round(float(s2._norm_cdf(tt)), 4)}


def cmd_report(a) -> int:
    days = s2.load_days(a.out)
    if not days:
        print("keine Tagesergebnisse"); return 1
    rep = {"study": "GENESIS Studie 3", "protocol": "docs/genesis/STUDY3_PROTOKOLL.md", "days": len(days),
           "tradedDays": sum(1 for d in days if not d["warmup"]), "range": [days[0]["day"], days[-1]["day"]]}
    vars_ = {v: variant_report(days, v) for v in VARIANTS}
    reg = g11_regression(days)
    p_mech = {"G11/HIGH": reg["pOneSided_b5_lt_0"]}
    w20 = welch(vars_["G20/RES"]["_netTrades"], vars_["G20/RAW"]["_netTrades"])
    p_mech["G20/RES"] = w20["pOneSided"] if w20 else float("nan")
    w11 = welch(vars_["G11/HIGH"]["_netTrades"], vars_["G11/LOW"]["_netTrades"])
    p_boot = {v: (p1.block_boot_p(vars_[v]["_dayNet"]) if len(vars_[v]["_dayNet"]) else float("nan")) for v in PRIMARY}
    hp = p1.holm(p_boot)
    out_v = {}
    for v, r in vars_.items():
        m0 = r["M0"]; yrs = r["byYear"]
        neg_years = sum(1 for y_ in yrs.values() if y_.get("trades", 0) and y_.get("net", 0) < 0)
        prim = v in PRIMARY
        gate = {"trades>=200": m0.get("trades", 0) >= 200, "pf>=1.10": (m0.get("pf") or 0) >= 1.10,
                "expectancy>0": (m0.get("expectancy") or 0) > 0, "netS2>0": (r["S2"].get("net") or 0) > 0,
                "controlP<0.10": (r["control"]["p"] is not None and r["control"]["p"] < 0.10),
                "holm<=0.20": prim and hp[v] <= 0.20, "mechP<0.10": prim and p_mech[v] < 0.10, "kill:negYears<2": neg_years < 2}
        out_v[v] = {k: x for k, x in r.items() if not k.startswith("_")} | {"gate": gate, "pass": prim and all(gate.values()),
                                                                          "negYears": neg_years, "primary": prim}
    rep["variants"] = out_v
    rep["G11_regression"] = reg
    rep["welch"] = {"G20/RES>G20/RAW": w20, "G11/HIGH>G11/LOW": w11}
    rep["pBlockBoot"] = {k: round(float(v), 4) for k, v in p_boot.items()}
    rep["pMech"] = {k: round(float(v), 4) for k, v in p_mech.items()}
    rep["holm"] = {k: round(float(v), 4) for k, v in hp.items()}
    nh = np.concatenate([d["win"]["nhat"][d["win"]["valid"]] for d in days])
    rep["nhatDistribution"] = {"n": int(len(nh)), "q10": float(np.quantile(nh, 0.1)), "median": float(np.median(nh)),
                               "q90": float(np.quantile(nh, 0.9))}
    rep["eventCounts"] = {v: sum(1 for d in days if not d["warmup"] for e in d["events"] if v in e["var"]) for v in VARIANTS}
    rep["survivors"] = [v for v, r in out_v.items() if r["pass"]]
    js = os.path.join(a.out, "study3_report_DEV.json")
    with open(js, "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"], "holm": rep["holm"], "pMech": rep["pMech"], "events": rep["eventCounts"],
                      "M0": {v: out_v[v]["M0"] for v in VARIANTS}, "gates": {v: out_v[v]["gate"] for v in VARIANTS}},
                     indent=1, default=float))
    if a.log:
        import research_register as rr  # noqa: E402
        prm = {"protocol": "STUDY3_PROTOKOLL.md", "configs": list(CONFIGS), "window_min": WIN_MIN}
        for v, r in out_v.items():
            rr.log_experiment(f"STUDY3/{v}", "S3-M0", prm, rep["range"][0], rep["range"][1], "development",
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
