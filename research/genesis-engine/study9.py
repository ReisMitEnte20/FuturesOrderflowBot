"""GENESIS Studie 9 – Market-/Volume-Profile-Familie (RTH-Handel) auf 1m-Cache + Tagesprofil-Cache (nur DEV).

Protokoll (vorab registriert, eingefroren): docs/genesis/STUDY9_PROTOKOLL.md
  python study9.py run    [--out DIR]
  python study9.py report [--out DIR] [--log]
Ausfuehrung/Kosten/Engine wie Studie 6/7 (batch1m.simulate_one); Pflicht-Kontrollen und Gate wie Studie 7.
Profile vergangener Tage aus profile1d (RTH/POST der Vortage, ON des laufenden Tages erst ab 09:30); laufende RTH nur aus 1m-Balken vor T.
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
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import batch1m as bm  # noqa: E402
import profile1d as pf  # noqa: E402
import study7 as s7  # noqa: E402

MIN_NS = bm.MIN_NS
DEV = bm.DEV
OUT = os.environ.get("FOB_STUDY9_OUT", "A:/FOB-Data/_state/research/study9")
WARMUP_DAYS = 40
SEEDS = bm.SEEDS
SLIPS = bm.SLIPS
CHAIN = 5
HYPS = ("Q01", "Q02", "Q03", "Q04", "Q05")
TITLES = {
    "Q01": "Dalton-80%-Regel: Eroeffnung ausserhalb der Vortages-VA, 2 Perioden zurueck in der VA -> gegenueberliegender VA-Rand",
    "Q02": "Naked POC (unberuehrter RTH-POC der letzten 5 Sitzungen) als Magnet -> Ziel POC, 60 min",
    "Q03": "Poor High/Low (ohne Exzess) des Vortags wird repariert -> Ziel Extrem, bis 15:59",
    "Q04": "VA-Beziehung (hoeherer/tieferer Wert ohne Ueberlappung) + Akzeptanz 10:00 -> Fortsetzung bis 15:59",
    "Q05": "3-Tage-Balance (ueberlappende VAs) -> Ausbruch mit Fluss -> bis 15:59",
}
PLACEBO = {"Q01": ((10, 0), (14, 0)), "Q02": ((10, 30), (13, 30)), "Q03": ((10, 0), (13, 0)), "Q04": ((10, 0), (13, 0)),
           "Q05": ((10, 5), (14, 0))}
et = s7.et


# --------------------------------------------------------------------------------------------- Profil-Kontext
def day_profile(day: str) -> dict | None:
    """Kompakte Profilinfo eines Tages: Kennzahlen + gehandelte Preise je Sitzungsteil."""
    x = pf.load(day)
    if x is None:
        return None
    cols, stats = x
    prices = {s: np.sort(cols["price"][cols["session"] == s].astype(np.int64)) for s in pf.SESSIONS}
    return {"day": day, "stats": stats, "prices": prices}


def context(day: str, chain: list[dict], today: dict | None) -> dict:
    """chain: Profile der unmittelbar vorhergehenden Handelstage (juengster zuerst), lueckenlos; today: Profil des
    laufenden Tages - davon wird NUR der ON-Teil verwendet (vor 09:30 abgeschlossen)."""
    on = today["prices"]["ON"] if today else np.array([], dtype=np.int64)
    return {"chain": chain, "onPrices": on, "onStats": (today or {}).get("stats", {}).get("ON")}


def _in(arr: np.ndarray, x: int) -> bool:
    i = int(np.searchsorted(arr, x))
    return i < len(arr) and int(arr[i]) == x


def naked_pocs(ctx: dict) -> list[tuple[str, int]]:
    """RTH-POCs der Kette, die danach (eigenes POST, alle spaeteren Sitzungsteile, heutiges ON) nicht gehandelt wurden."""
    out = []; ch = ctx["chain"]
    for i, d in enumerate(ch):
        if "RTH" not in d["stats"]:
            continue
        poc = int(d["stats"]["RTH"]["poc"])
        later = [d["prices"]["POST"]] + [ch[j]["prices"][s] for j in range(i) for s in pf.SESSIONS] + [ctx["onPrices"]]
        if not any(_in(a, poc) for a in later):
            out.append((d["day"], poc))
    return out


# --------------------------------------------------------------------------------------------- Merkmale
def features(dv: bm.Day, ctx: dict) -> dict:
    d = dv.day; f = {}; b = dv.b
    o930 = et(d, 9, 30); k0 = dv.k(o930)
    if k0 >= dv.n:
        return f
    o_rth = int(b["o"][k0]); ch = ctx["chain"]
    p1 = ch[0]["stats"].get("RTH") if ch else None

    def rth_hl(A, B):
        s_ = dv.sl(A, B)
        if s_.stop <= s_.start:
            return None, None
        return int(np.max(b["h"][s_])), int(np.min(b["l"][s_]))

    # Q01: 80%-Regel (Periodenschluesse)
    if p1:
        for j in range(1, 9):
            T = o930 + (j + 1) * 30 * MIN_NS
            if T > et(d, 14, 0) or T >= dv.flat or not dv.has(T - 60 * MIN_NS, T):
                continue
            f[("Q01", T)] = {"o": o_rth, "val": p1["val"], "vah": p1["vah"], "pxPrev": dv.px(T - 30 * MIN_NS), "px": dv.px(T)}
    # Q02: naked POC
    nps = naked_pocs(ctx)
    for hh, mm in ((10, 30), (12, 0), (13, 30)):
        T = et(d, hh, mm)
        if T >= dv.flat or not dv.has(o930, T):
            continue
        hi, lo = rth_hl(o930, T); px = dv.px(T)
        live = [(dd, p) for dd, p in nps if not (lo <= p <= hi)]
        if live and px is not None:
            dd, p = min(live, key=lambda x: (abs(x[1] - px), x[1]))
            f[("Q02", T)] = {"poc": p, "pocDay": dd, "px": px}
    # Q03: Poor High/Low des Vortags
    T = et(d, 10, 0)
    if p1 and T < dv.flat and dv.has(o930, T):
        hi, lo = rth_hl(o930, T)
        post = ch[0]["prices"]["POST"]; on = ctx["onPrices"]
        maxseen = max([hi] + ([int(post.max())] if len(post) else []) + ([int(on.max())] if len(on) else []))
        minseen = min([lo] + ([int(post.min())] if len(post) else []) + ([int(on.min())] if len(on) else []))
        f[("Q03", T)] = {"px": dv.px(T), "ph": p1["high"] if p1.get("poorHigh") else None, "pl": p1["low"] if p1.get("poorLow") else None,
                         "maxSeen": maxseen, "minSeen": minseen}
    # Q04: VA-Beziehung + Akzeptanz 10:00
    if len(ch) >= 2 and p1 and ch[1]["stats"].get("RTH") and T < dv.flat and dv.has(o930, T):
        p2 = ch[1]["stats"]["RTH"]
        rel = 1 if p1["val"] > p2["vah"] else (-1 if p1["vah"] < p2["val"] else 0)
        f[("Q04", T)] = {"rel": rel, "px": dv.px(T), "vah": p1["vah"], "val": p1["val"]}
    # Q05: 3-Tage-Balance
    if len(ch) >= 3 and all(c["stats"].get("RTH") for c in ch[:3]):
        vas = [(c["stats"]["RTH"]["val"], c["stats"]["RTH"]["vah"]) for c in ch[:3]]
        bh, bl = max(v[1] for v in vas), min(v[0] for v in vas)
        inter = max(v[0] for v in vas) <= min(v[1] for v in vas)
        width = float(np.mean([v[1] - v[0] for v in vas]))
        if inter and width > 0 and (bh - bl) <= 1.5 * width:
            for i in range(1, 48):
                T = et(d, 10, 0) + i * 5 * MIN_NS
                if T >= dv.flat or not dv.has(T - 5 * MIN_NS, T):
                    continue
                hb, lb = rth_hl(o930, T - 5 * MIN_NS)
                f[("Q05", T)] = {"bh": bh, "bl": bl, "px": dv.px(T), "hiBefore": hb, "loBefore": lb,
                                 "d5": dv.sum("buy_vol", T - 5 * MIN_NS, T) - dv.sum("sell_vol", T - 5 * MIN_NS, T)}
    return f


# --------------------------------------------------------------------------------------------- Signale
def signals(dv: bm.Day, f: dict, hist: bm.Hist) -> dict:
    S = {h: [] for h in HYPS}; sg = bm._sign
    sd60, cat = bm._stop_h(hist, 60), bm._cat_stop(hist)
    used = defaultdict(bool)
    for (kind, T), x in sorted(f.items(), key=lambda kv: kv[0][1]):
        if kind == "Q01" and sd60 and not used["Q01"] and x["px"] is not None and x["pxPrev"] is not None:
            above, below = x["o"] > x["vah"], x["o"] < x["val"]
            inside = lambda p: x["val"] <= p <= x["vah"]  # noqa: E731
            if (above or below) and inside(x["pxPrev"]) and inside(x["px"]):
                used["Q01"] = True
                side = -1 if above else 1
                tgt = (x["px"] - x["val"] - 1) if side < 0 else (x["vah"] - x["px"] - 1)
                if tgt >= 8:
                    S["Q01"].append({"T": T, "side": side, "dist": sd60, "exit": dv.flat, "target": int(tgt)})
        elif kind == "Q02" and sd60:
            dd = abs(x["poc"] - x["px"])
            if 8 <= dd <= sd60:
                S["Q02"].append({"T": T, "side": sg(x["poc"] - x["px"]), "dist": int(dd), "exit": T + 60 * MIN_NS,
                                 "target": int(max(4, dd - 2))})
        elif kind == "Q03" and sd60 and x["px"] is not None:
            cand = []
            if x["ph"] is not None and x["maxSeen"] < x["ph"]:
                cand.append((x["ph"] - x["px"], 1))
            if x["pl"] is not None and x["minSeen"] > x["pl"]:
                cand.append((x["px"] - x["pl"], -1))
            cand = [c for c in cand if 8 <= c[0] <= sd60]
            if len(cand) == 1 or (len(cand) == 2 and cand[0][0] != cand[1][0]):
                dd, side = min(cand)
                S["Q03"].append({"T": T, "side": side, "dist": int(dd), "exit": dv.flat, "target": int(max(4, dd - 2))})
        elif kind == "Q04" and cat and x["rel"] and x["px"] is not None:
            if (x["rel"] > 0 and x["px"] > x["vah"]) or (x["rel"] < 0 and x["px"] < x["val"]):
                S["Q04"].append({"T": T, "side": x["rel"], "dist": cat, "exit": dv.flat})
        elif kind == "Q05" and x["px"] is not None and x["hiBefore"] is not None:
            if not used[("Q05", 1)] and x["px"] >= x["bh"] + 2 and x["hiBefore"] < x["bh"] + 2 and x["d5"] > 0:
                used[("Q05", 1)] = True
                S["Q05"].append({"T": T, "side": 1, "dist": max(bm.MIN_STOP, int(x["px"] - (x["bh"] - 2))), "exit": dv.flat})
            if not used[("Q05", -1)] and x["px"] <= x["bl"] - 2 and x["loBefore"] > x["bl"] - 2 and x["d5"] < 0:
                used[("Q05", -1)] = True
                S["Q05"].append({"T": T, "side": -1, "dist": max(bm.MIN_STOP, int((x["bl"] + 2) - x["px"])), "exit": dv.flat})
    return S


# --------------------------------------------------------------------------------------------- Kontrollen / Lauf
def simulate_all(dv, sigs, slip, tv, fee):
    out = []; free = -1
    for s in sorted(sigs, key=lambda x: x["T"]):
        if s["T"] < free:
            continue
        r = bm.simulate_one(dv, s["T"], s["side"], s["dist"], s["exit"], slip, tv, fee, s.get("target"))
        if r is None:
            continue
        r["exit_plan"] = s["exit"]; r["target"] = s.get("target")
        out.append(r); free = r["exit_ts"]
    return out


def controls(dv: bm.Day, h: str, trades: list[dict], tv: float, fee: float) -> dict:
    dirn, tim = {}, {}
    (h0, m0), (h1, m1) = PLACEBO[h]
    A, B = et(dv.day, h0, m0), et(dv.day, h1, m1)
    nmin = max(1, (B - A) // MIN_NS)
    for seed in SEEDS:
        rng = np.random.default_rng([seed, int(dv.day.replace("-", "")), 900 + HYPS.index(h)])
        sd = st = 0.0
        for tr in trades:
            ex = tr["exit_plan"]
            r = bm.simulate_one(dv, tr["T"], int(rng.choice((-1, 1))), tr["dist"], ex, 1, tv, fee, tr.get("target"))
            sd += r["net"] if r else 0.0
            T2 = A + int(rng.integers(0, nmin)) * MIN_NS
            ex2 = dv.flat if ex >= dv.flat else T2 + (ex - tr["T"])
            r2 = bm.simulate_one(dv, T2, tr["side"], tr["dist"], ex2, 1, tv, fee, tr.get("target"))
            st += r2["net"] if r2 else 0.0
        dirn[seed] = round(sd, 2); tim[seed] = round(st, 2)
    return {"dir": dirn, "time": tim}


def run_day(dv: bm.Day, ctx: dict, hist: bm.Hist, trade: bool, tv: float, fee: float) -> tuple[dict, dict]:
    f = features(dv, ctx)
    res = {"day": dv.day, "warmup": not trade, "grid": s7.open_grid(dv), "flat": dv.flat}
    if trade:
        sg = signals(dv, f, hist)
        res["sig"] = sg; res["hyp"] = {}
        for h, sigs in sg.items():
            r = {name: simulate_all(dv, sigs, slip, tv, fee) for name, slip in SLIPS.items()}
            r["CTRL"] = controls(dv, h, r["S1"], tv, fee)
            res["hyp"][h] = r
    return res, {"vals": {}, "roll": s7.sd_roll(dv)}


def cmd_run(a) -> int:
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(DEV[0], DEV[1], "development")
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", "STUDY9_PROTOKOLL.lock.json"))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 9 nicht eingefroren oder geaendert: {v}")
    os.makedirs(os.path.join(a.out, "days"), exist_ok=True)
    tv, fee = bm._cost()
    days = bm.cache_days(DEV[0], DEV[1])
    hist = bm.Hist(); chain: deque = deque(maxlen=CHAIN)
    with rgd.ResearchGuard("study9", "GENESIS Studie 9") as g:
        for k, day in enumerate(days):
            g.check(); t0 = time.time()
            b = bars1m.load_bars(day); today = day_profile(day)
            if b is None or not len(b["m"]) or today is None:
                chain.clear(); continue
            # Kette nur lueckenlos: juengster Eintrag muss der unmittelbare Vorhandelstag sein
            if chain and chain[0]["day"] != s7.prev_trading_day(day):
                chain.clear()
            dv = bm.Day(day, b)
            res, upd = run_day(dv, context(day, list(chain), today), hist, k >= WARMUP_DAYS, tv, fee)
            res["idx"] = k
            pth = os.path.join(a.out, "days", f"{day}.pkl")
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
            hist.add(upd); chain.appendleft(today)
            if k % 50 == 0:
                print(f"{day} {k + 1}/{len(days)} {time.time() - t0:.2f}s", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Auswertung
def _locked_append(records: list[tuple]) -> None:
    import research_register as rr
    lock = rr.LOG + ".lock"
    for _ in range(600):
        try:
            fd = os.open(lock, os.O_CREAT | os.O_EXCL | os.O_WRONLY); break
        except FileExistsError:
            time.sleep(0.5)
    else:
        raise RuntimeError("Experimentlog-Sperre nicht erhalten")
    try:
        os.write(fd, f"study9 {os.getpid()}".encode())
        rr._read_log(rr.LOG)
        for args in records:
            rr.log_experiment(*args)
    finally:
        os.close(fd); os.remove(lock)


def cmd_report(a) -> int:
    import pulse_p1 as p1
    import research_register as rr
    tv, fee = bm._cost()
    days = []
    for fn in sorted(os.listdir(os.path.join(a.out, "days"))):
        if fn.endswith(".pkl"):
            with open(os.path.join(a.out, "days", fn), "rb") as fh:
                days.append(pickle.load(fh))
    td = [d for d in days if not d["warmup"]]
    grids = np.vstack([d["grid"] for d in td])
    rep = {"study": "GENESIS Studie 9 (Market/Volume Profile)", "protocol": "docs/genesis/STUDY9_PROTOKOLL.md",
           "days": len(days), "tradedDays": len(td), "range": [days[0]["day"], days[-1]["day"]]}
    H = {}; pboot = {}; srs = {}
    for h in HYPS:
        r = {}
        for name in SLIPS:
            recs = [(d["day"], t) for d in td for t in d["hyp"][h][name]]
            r[name] = bm.metrics([t for _, t in recs])
            if name != "S1":
                continue
            dn = np.array([sum(t["net"] for t in d["hyp"][h]["S1"]) for d in td], dtype=float)
            r["_dn"] = dn; r["dayMetrics"] = p1.day_metrics(dn)
            r["byYear"] = {y: bm.metrics([t for dd, t in recs if dd[:4] == y]) for y in ("2021", "2022", "2023", "2024")}
            r["exitReasons"] = dict(sorted(defaultdict(int, {k: sum(1 for _, t in recs if t["reason"] == k)
                                                            for k in {t["reason"] for _, t in recs}}).items()))
            r["tradesPerDay"] = round(len(recs) / max(1, len(td)), 3)
            r["maxTradesPerDay"] = int(max((len(d["hyp"][h]["S1"]) for d in td), default=0))
            ex_day = np.zeros(len(td)); ex_tot = 0.0; nb = 0
            for i, dd in enumerate(td):
                for t in dd["hyp"][h]["S1"]:
                    tm = s7.minute_index(dd["day"], t["T"]); xm = s7.minute_index(dd["day"], min(t["exit_plan"], dd["flat"]))
                    bl = s7.baseline_long(grids, tm, xm, 1, tv, fee)
                    if math.isnan(bl):
                        continue
                    ex_day[i] += t["net"] - bl; ex_tot += t["net"] - bl; nb += 1
            r["beta"] = {"excessNet": round(ex_tot, 2), "trades": nb,
                         "pBoot": round(float(p1.block_boot_p(ex_day)), 4) if nb else float("nan")}
            sh = np.array([t["net"] for _, t in recs if t["side"] < 0]); lo = np.array([t["net"] for _, t in recs if t["side"] > 0])
            r["symmetry"] = {"shortTrades": int(len(sh)), "shortNet": round(float(sh.sum()), 2), "longTrades": int(len(lo)),
                             "longNet": round(float(lo.sum()), 2), "pShortNegative": round(s7.side_negative_p(sh), 4)}
        real = r["S1"].get("net", 0.0)
        cd, ct = defaultdict(float), defaultdict(float)
        for d in td:
            for s, v in d["hyp"][h]["CTRL"]["dir"].items():
                cd[s] += v
            for s, v in d["hyp"][h]["CTRL"]["time"].items():
                ct[s] += v
        r["control"] = {"pDir": round(float(np.mean([v >= real for v in cd.values()])), 4),
                        "pTime": round(float(np.mean([v >= real for v in ct.values()])), 4),
                        "dirMeanNet": round(float(np.mean(list(cd.values()))), 2), "timeMeanNet": round(float(np.mean(list(ct.values()))), 2)}
        pboot[h] = p1.block_boot_p(r["_dn"]) if r["S1"].get("trades", 0) else float("nan")
        sd = r["_dn"].std(ddof=1); srs[h] = float(r["_dn"].mean() / sd) if sd > 0 else float("nan")
        H[h] = r
    hp = p1.holm(pboot)
    log = rr._read_log(rr.LOG)
    n_logged = len({(x["strategy"], x["configId"]) for x in log if not x["strategy"].startswith("STUDY9/")})
    n_known = n_logged + len(HYPS); n_cons = n_known + 12 + 18
    for h, r in H.items():
        s1 = r["S1"]; neg = sum(1 for y in r["byYear"].values() if y.get("trades", 0) and y.get("net", 0) < 0)
        psn = r["symmetry"]["pShortNegative"]
        gate = {"trades>=200": s1.get("trades", 0) >= 200, "pf>=1.10": (s1.get("pf") or 0) >= 1.10,
                "expectancy>0": (s1.get("expectancy") or 0) > 0, "netS2>0": (r["S2"].get("net") or 0) > 0,
                "pDir<0.10": r["control"]["pDir"] < 0.10, "holm<=0.20": not math.isnan(hp[h]) and hp[h] <= 0.20,
                "kill:negYears<2": neg < 2,
                "beta:excess>0&p<0.10": r["beta"]["excessNet"] > 0 and not math.isnan(r["beta"]["pBoot"]) and r["beta"]["pBoot"] < 0.10,
                "symmetry:shortNotSigNeg": math.isnan(psn) or not (r["symmetry"]["shortNet"] < 0 and psn < 0.10),
                "timing:pTime<0.10": r["control"]["pTime"] < 0.10, "maxTradesPerDay<=3": r["maxTradesPerDay"] <= 3}
        r["gate"] = gate; r["pass"] = all(gate.values()); r["negYears"] = neg
        r["pBoot"] = round(float(pboot[h]), 4); r["pHolm"] = round(float(hp[h]), 4)
        r["daySharpe"] = round(srs[h], 4) if not math.isnan(srs[h]) else None
        r["dsr"] = {str(N): round(bm.deflated_sharpe(r["_dn"], list(srs.values()), N), 4) for N in (n_known, n_cons)}
    rep["hypotheses"] = {h: {"title": TITLES[h]} | {k: v for k, v in r.items() if not k.startswith("_")} for h, r in H.items()}
    rep["multipleTesting"] = {"batch": len(HYPS), "loggedBefore": n_logged, "NKnown": n_known, "NConservative": n_cons,
                              "note": "NConservative = NKnown + 12 (parallele Studie, Umfang unbekannt) + 18 (Vorauswahl Studie 5)"}
    rep["survivors"] = [h for h, r in H.items() if r["pass"]]
    with open(os.path.join(a.out, "study9_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"], "N": rep["multipleTesting"]}, indent=1, default=float))
    if a.log:
        prm = {"protocol": "STUDY9_PROTOKOLL.md", "engine": "batch1m + profile1d", "slip": "S1 primaer, S2 Gate"}
        _locked_append([(f"STUDY9/{h}", "S9-M0", prm, rep["range"][0], rep["range"][1], "development",
                         {"trades": r["S1"].get("trades", 0), "net": r["S1"].get("net"), "pf": r["S1"].get("pf"),
                          "pDir": r["control"]["pDir"], "pTime": r["control"]["pTime"], "betaExcess": r["beta"]["excessNet"],
                          "pHolm": r["pHolm"], "pass": r["pass"]}) for h, r in H.items()])
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--out", default=OUT)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    raise SystemExit(main())
