"""GENESIS Studie 8 – Nicht-RTH-Sitzungen und strukturelle Fluesse (1-Minuten-Cache, nur DEV).

Protokoll (vorab registriert, eingefroren): docs/genesis/STUDY8_PROTOKOLL.md
  python study8.py run    [--out DIR]                 sequenziell ueber die Cache-Tage, Checkpoint je Tag (fortsetzbar)
  python study8.py report [--out DIR] [--log]         Kennzahlen, Kontrollen, Beta, Holm, DSR, Gate
Ausfuehrung/Kosten/Historie aus batch1m (Studie 6). Flat = Sitzungsende - 1 min (S03 handelt nach dem Kassaschluss).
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
from datetime import date, datetime
from zoneinfo import ZoneInfo

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import batch1m as b6  # noqa: E402
import bars1m  # noqa: E402
import globex  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
TOKYO = ZoneInfo("Asia/Tokyo")
LONDON = ZoneInfo("Europe/London")
DEV = b6.DEV
OUT = os.environ.get("FOB_STUDY8_OUT", "A:/FOB-Data/_state/research/study8")
LOCK_NAME = "STUDY8_PROTOKOLL.lock.json"
PRIMARY = ("S01", "S02", "S03")
CONTRAST = {"S01": "S01R", "S02": "S02R", "S03": "S03R"}
HYPS = ("S01", "S01R", "S02", "S02R", "S03", "S03R")
FAM = {h: h[:3] for h in HYPS}
TITLES = {
    "S01": "Tokio-Eroeffnung: Fluss 1. Stunde -> Fortsetzung bis London 08:00",
    "S01R": "Kontrast: Tokio-Rendite 1. Stunde -> Fortsetzung bis London 08:00",
    "S02": "London-Eroeffnung: Fluss 1. Stunde -> Fortsetzung bis 08:30 ET",
    "S02R": "Kontrast (~M02): London-Rendite 1. Stunde -> Fortsetzung bis 08:30 ET",
    "S03": "Schlussfluss 15:50-16:00 ET -> Umkehr bis Sitzungsende-1min",
    "S03R": "Kontrast: Schlussrendite 15:50-16:00 ET -> Umkehr bis Sitzungsende-1min",
}
Q = 2 / 3
MIN_VOL = 100
N_PRIOR_FLOOR = 49 + 12            # 49 geloggt vor Studie 8 + konservativ 12 fuer Studie 7


# --------------------------------------------------------------------------------------------- Zeit
def local_ns(day: str, tz: ZoneInfo, hh: int, mm: int) -> int:
    d = date.fromisoformat(day)
    return int(datetime(d.year, d.month, d.day, hh, mm, tzinfo=tz).timestamp()) * NS


def session_start_ns(day: str) -> int:
    return int(globex.session(date.fromisoformat(day)).start_utc.timestamp()) * NS


def anchors(day: str) -> dict:
    """Entscheidungs-/Ausstiegszeiten je Familie (ns UTC). Tokio 09:00 des Handelstags = erste Tokio-Eroeffnung nach Sitzungsbeginn."""
    s0 = session_start_ns(day)
    to = local_ns(day, TOKYO, 9, 0)
    if to < s0:                      # Sicherheitsnetz; tritt bei regulaeren Sitzungen nicht auf
        to += 24 * 3600 * NS
    lo = local_ns(day, LONDON, 8, 0)
    return {
        "S01": {"A": to, "T": to + 60 * MIN_NS, "exit": lo, "pl": (s0 + 30 * MIN_NS, s0 + 6 * 60 * MIN_NS)},
        "S02": {"A": lo, "T": lo + 60 * MIN_NS, "exit": b6.et_ns(day, 8, 30), "pl": (s0 + 120 * MIN_NS, lo)},
        "S03": {"A": b6.et_ns(day, 15, 50), "T": b6.et_ns(day, 16, 0), "exit": b6.session_end_ns(day) - MIN_NS,
                "pl": (b6.et_ns(day, 13, 0), b6.et_ns(day, 15, 0))},
    }


class Day8(b6.Day):
    def __init__(self, day: str, b: dict):
        super().__init__(day, b)
        self.flat = b6.session_end_ns(day) - MIN_NS


# --------------------------------------------------------------------------------------------- Merkmale + Signale
def features(dv: b6.Day) -> dict:
    """Je Familie: OI und Rendite im Fenster [A, T) – nur Balken mit Beginn < T."""
    f = {}
    for fam, a in anchors(dv.day).items():
        A, T = a["A"], a["T"]
        if T >= dv.flat or a["exit"] <= T or not dv.has(A, T):
            continue
        bv, sv = dv.sum("buy_vol", A, T), dv.sum("sell_vol", A, T)
        p0, p1 = dv.px(A), dv.px(T)
        if bv + sv < MIN_VOL or p0 is None or p1 is None:
            continue
        f[fam] = {"oi": (bv - sv) / (bv + sv), "r": int(p1 - p0), "vol": bv + sv, "T": T, "exit": a["exit"]}
    return f


def stops(hist: b6.Hist) -> dict:
    cat = b6._cat_stop(hist)
    return {"S01": cat, "S02": cat, "S03": b6._stop_h(hist, 60)}


def signals(dv: b6.Day, f: dict, hist: b6.Hist) -> dict:
    S = {h: [] for h in HYPS}; st = stops(hist)
    for h in HYPS:
        fam = FAM[h]; x = f.get(fam); dist = st[fam]
        if x is None or not dist:
            continue
        use_r = h.endswith("R")
        v = x["r"] if use_r else x["oi"]
        qq = hist.q(f"{fam}_{'R' if use_r else 'OI'}", Q)
        if qq is None or v == 0 or abs(v) < qq:
            continue
        sgn = b6._sign(v)
        side = -sgn if fam == "S03" else sgn
        S[h].append({"T": x["T"], "side": side, "dist": dist, "exit": x["exit"]})
    return S


def day_update(dv: b6.Day, f: dict) -> dict:
    u = b6.day_update(dv, {})                 # SD30/SD60/RANGE (RTH) wie Studie 6
    vals = defaultdict(list)
    for fam, x in f.items():
        vals[f"{fam}_OI"].append(abs(x["oi"])); vals[f"{fam}_R"].append(abs(x["r"]))
    u["vals"] = dict(vals)
    return u


# --------------------------------------------------------------------------------------------- Kontrollen
def controls(dv: b6.Day, h: str, trades: list[dict], tv: float, fee: float) -> dict:
    """Zufallsrichtung und Zeit-Placebo (gleiche Seite/Stop/Haltedauer, zufaellige Entscheidungsminute im Placebo-Fenster)."""
    A, B = anchors(dv.day)[FAM[h]]["pl"]
    nmin = max(1, (B - A) // MIN_NS)
    dirn, tim = {}, {}
    for seed in b6.SEEDS:
        rng = np.random.default_rng([seed, int(dv.day.replace("-", "")), 100 + HYPS.index(h)])
        sd = st = 0.0
        for tr in trades:
            ex = tr["exit_plan"]
            r = b6.simulate_one(dv, tr["T"], int(rng.choice((-1, 1))), tr["dist"], ex, 1, tv, fee)
            sd += r["net"] if r else 0.0
            T2 = A + int(rng.integers(0, nmin)) * MIN_NS
            r2 = b6.simulate_one(dv, T2, tr["side"], tr["dist"], T2 + (ex - tr["T"]), 1, tv, fee)
            st += r2["net"] if r2 else 0.0
        dirn[seed] = round(sd, 2); tim[seed] = round(st, 2)
    return {"dir": dirn, "time": tim}


def beta_long(dv: b6.Day, f: dict, hist: b6.Hist, tv: float, fee: float) -> dict:
    """Immer-long je Familie an jedem gehandelten Tag: gleiche Entscheidungszeit, gleicher Ausstieg, gleicher Stop (S1)."""
    out = {}; st = stops(hist)
    for fam, x in f.items():
        if not st[fam]:
            continue
        r = b6.simulate_one(dv, x["T"], 1, st[fam], x["exit"], 1, tv, fee)
        if r is not None:
            out[fam] = r
    return out


def beta_adjusted(trades: list[dict], g_long: float, tv: float) -> np.ndarray:
    """(Brutto_i - Seite_i * g_L) * Tickwert - Gebuehren_i."""
    return np.array([(t["gross"] - t["side"] * g_long) * tv - t["fees"] for t in trades], dtype=float)


# --------------------------------------------------------------------------------------------- Lauf
def run_day(dv: b6.Day, hist: b6.Hist, trade: bool, tv: float, fee: float) -> tuple[dict, dict]:
    f = features(dv)
    res = {"day": dv.day, "warmup": not trade, "feat": f}
    if trade:
        sg = signals(dv, f, hist)
        res["hyp"] = {}
        for h, sigs in sg.items():
            ex = {s["T"]: s["exit"] for s in sigs}
            r = {name: b6.simulate(dv, sigs, slip, tv, fee) for name, slip in b6.SLIPS.items()}
            for tr in r["S1"]:
                tr["exit_plan"] = ex[tr["T"]]
            r["CTRL"] = controls(dv, h, r["S1"], tv, fee)
            res["hyp"][h] = r
        res["beta"] = beta_long(dv, f, hist, tv, fee)
    return res, day_update(dv, f)


def cmd_run(a) -> int:
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(DEV[0], DEV[1], "development")
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 8 nicht eingefroren oder geaendert: {v}")
    out = a.out; os.makedirs(os.path.join(out, "days"), exist_ok=True)
    tv, fee = b6._cost()
    days = b6.cache_days(a.start, a.end)
    hist = b6.Hist()
    with rgd.ResearchGuard("study8", f"GENESIS Studie 8 {a.start}..{a.end}") as g:
        for k, day in enumerate(days):
            path = os.path.join(out, "days", f"{day}.pkl")
            if os.path.exists(path):                       # Fortsetzung: Historie aus Checkpoint
                with open(path, "rb") as fh:
                    hist.add(pickle.load(fh)["upd"])
                continue
            g.check(); t0 = time.time()
            b = bars1m.load_bars(day)
            if b is None or not len(b["m"]):
                continue
            dv = Day8(day, b)
            res, upd = run_day(dv, hist, k >= b6.WARMUP_DAYS, tv, fee)
            res["idx"] = k; res["upd"] = upd
            with open(path + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(path + ".tmp", path)
            hist.add(upd)
            if k % 50 == 0:
                print(f"{day} {k + 1}/{len(days)} {time.time() - t0:.2f}s", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Log mit Sperre
def locked_log(entries: list[tuple], lock_path: str | None = None, timeout_s: float = 600.0) -> int:
    """Haengt Eintraege unter exklusiver Sperrdatei an (O_CREAT|O_EXCL, Wiederholung). Liest den Logstand direkt vorher neu."""
    import research_register as rr
    lock_path = lock_path or (rr.LOG + ".lock")
    t0 = time.time()
    while True:
        try:
            fd = os.open(lock_path, os.O_CREAT | os.O_EXCL | os.O_WRONLY)
            break
        except FileExistsError:
            if time.time() - t0 > timeout_s:
                raise TimeoutError(f"Log-Sperre belegt: {lock_path}")
            time.sleep(0.5)
    try:
        os.write(fd, f"study8 pid={os.getpid()}\n".encode())
        with open(rr.LOG, encoding="utf-8") as fh:
            before = sum(1 for ln in fh if ln.strip())
        for e in entries:
            rr.log_experiment(*e)
        return before
    finally:
        os.close(fd)
        os.remove(lock_path)


def log_count() -> int:
    import research_register as rr
    with open(rr.LOG, encoding="utf-8") as fh:
        return sum(1 for ln in fh if ln.strip())


# --------------------------------------------------------------------------------------------- Auswertung
def cmd_report(a) -> int:
    import pulse_p1 as p1
    import study3 as s3
    tv, _fee = b6._cost()
    days = b6.load_days(a.out)
    td = [d for d in days if not d["warmup"]]
    rep = {"study": "GENESIS Studie 8 (Nicht-RTH/strukturell, 1m-Cache)", "protocol": "docs/genesis/STUDY8_PROTOKOLL.md",
           "days": len(days), "tradedDays": len(td), "range": [days[0]["day"], days[-1]["day"]]}
    beta = {}
    for fam in ("S01", "S02", "S03"):
        bl = [d["beta"][fam] for d in td if fam in d.get("beta", {})]
        beta[fam] = {"g_L": float(np.mean([t["gross"] for t in bl])) if bl else 0.0, "alwaysLong": b6.metrics(bl)}
    rep["betaAlwaysLong"] = beta
    H = {}; pboot = {}; srs = {}
    for h in HYPS:
        r = {}
        for name in b6.SLIPS:
            recs = [(d["day"], t) for d in td for t in d["hyp"][h][name]]
            r[name] = b6.metrics([t for _, t in recs])
            if name == "S1":
                trs = [t for _, t in recs]
                dn = np.array([sum(t["net"] for t in d["hyp"][h]["S1"]) for d in td], dtype=float)
                r["dayMetrics"] = p1.day_metrics(dn); r["_dn"] = dn
                r["_net"] = np.array([t["net"] for t in trs], dtype=float)
                r["byYear"] = {y: b6.metrics([t for dd, t in recs if dd[:4] == y]) for y in ("2021", "2022", "2023", "2024")}
                r["bySide"] = {s: b6.metrics([t for _, t in recs if t["side"] == sv]) for s, sv in (("long", 1), ("short", -1))}
                r["exitReasons"] = {k: sum(1 for _, t in recs if t["reason"] == k) for k in sorted({t["reason"] for _, t in recs})}
                adj = beta_adjusted(trs, beta[FAM[h]]["g_L"], tv)
                r["betaAdj"] = {"g_L_ticks": round(beta[FAM[h]]["g_L"], 3),
                                "expectancy": round(float(adj.mean()), 2) if len(adj) else None,
                                "net": round(float(adj.sum()), 2)}
        real = r["S1"].get("net", 0.0)
        cd = defaultdict(float); ct = defaultdict(float)
        for d in td:
            for s, v in d["hyp"][h]["CTRL"]["dir"].items():
                cd[s] += v
            for s, v in d["hyp"][h]["CTRL"]["time"].items():
                ct[s] += v
        p_dir = float(np.mean([v >= real for v in cd.values()]))
        p_time = float(np.mean([v >= real for v in ct.values()]))
        r["control"] = {"pDir": round(p_dir, 4), "pTime": round(p_time, 4), "pCtrl": round(max(p_dir, p_time), 4),
                        "dirMeanNet": round(float(np.mean(list(cd.values()))), 2),
                        "timeMeanNet": round(float(np.mean(list(ct.values()))), 2)}
        pboot[h] = p1.block_boot_p(r["_dn"]) if r["S1"].get("trades", 0) else float("nan")
        sd = r["_dn"].std(ddof=1)
        srs[h] = float(r["_dn"].mean() / sd) if sd > 0 else float("nan")
        H[h] = r
    hp = p1.holm({h: pboot[h] for h in PRIMARY})
    n_log = log_count()
    n_global = max(N_PRIOR_FLOOR, n_log) + len(HYPS)
    for h, r in H.items():
        s1 = r["S1"]; neg = sum(1 for y in r["byYear"].values() if y.get("trades", 0) and y.get("net", 0) < 0)
        r["negYears"] = neg; r["pBoot"] = round(float(pboot[h]), 4)
        r["daySharpe"] = round(srs[h], 4) if not math.isnan(srs[h]) else None
        r["dsr"] = {str(N): round(b6.deflated_sharpe(r["_dn"], list(srs.values()), N), 4) for N in (n_global, n_global + 18)}
        if h in PRIMARY:
            mech = s3.welch(r["_net"], H[CONTRAST[h]]["_net"])
            r["mechanism"] = mech
            gate = {"trades>=200": s1.get("trades", 0) >= 200, "pf>=1.10": (s1.get("pf") or 0) >= 1.10,
                    "expectancy>0": (s1.get("expectancy") or 0) > 0, "netS2>0": (r["S2"].get("net") or 0) > 0,
                    "controlP<0.10(dir+timePlacebo)": r["control"]["pCtrl"] < 0.10,
                    "holm<=0.20": not math.isnan(hp[h]) and hp[h] <= 0.20,
                    "betaAdjExp>0": (r["betaAdj"]["expectancy"] or 0) > 0,
                    "mechP<0.10": mech is not None and mech["pOneSided"] < 0.10, "kill:negYears<2": neg < 2}
            r["gate"] = gate; r["pass"] = all(gate.values()); r["pHolm"] = round(float(hp[h]), 4)
        else:
            r["pass"] = None
    rep["hypotheses"] = {h: {"title": TITLES[h]} | {k: v for k, v in r.items() if not k.startswith("_")} for h, r in H.items()}
    rep["multipleTesting"] = {"batch": len(HYPS), "primary": list(PRIMARY), "logEntriesBeforeLog": n_log,
                              "priorFloor": N_PRIOR_FLOOR, "N_global": n_global, "N_globalInclPreselection": n_global + 18,
                              "holmOver": list(PRIMARY)}
    rep["survivors"] = [h for h in PRIMARY if H[h]["pass"]]
    with open(os.path.join(a.out, "study8_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"], "N": n_global, "beta": {k: round(v["g_L"], 3) for k, v in beta.items()},
                      "table": {h: {"trades": r["S1"].get("trades", 0), "pf": r["S1"].get("pf"), "net": r["S1"].get("net"),
                                    "netS2": r["S2"].get("net"), "pDir": r["control"]["pDir"], "pTime": r["control"]["pTime"],
                                    "holm": r.get("pHolm"), "betaExp": r["betaAdj"]["expectancy"],
                                    "mechP": (r.get("mechanism") or {}).get("pOneSided"), "negYears": r["negYears"],
                                    "long": r["bySide"]["long"].get("net"), "short": r["bySide"]["short"].get("net"),
                                    "pass": r["pass"]} for h, r in H.items()}}, indent=1, default=float))
    if a.log:
        prm = {"protocol": "STUDY8_PROTOKOLL.md", "engine": "batch1m (1m-Balken), flat=Sitzungsende-1min",
               "slip": "S1 primaer, S2 Gate"}
        entries = [(f"STUDY8/{h}", "S8-M0", prm, rep["range"][0], rep["range"][1], "development",
                    {"trades": r["S1"].get("trades", 0), "net": r["S1"].get("net"), "pf": r["S1"].get("pf"),
                     "pControl": r["control"]["pCtrl"], "pHolm": r.get("pHolm"), "pass": r["pass"]}) for h, r in H.items()]
        before = locked_log(entries)
        print(f"log: {before} -> {before + len(entries)}")
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--start", default=DEV[0]); r.add_argument("--end", default=DEV[1])
    r.add_argument("--out", default=OUT)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    raise SystemExit(main())
