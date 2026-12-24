"""GENESIS Studie 11 – Abdeckungs-Sweep: C01 FOMC-Zyklus, C02 Rauschband (voller Tag + Gap), C03 trendkonforme Fehlausbrueche.

Protokoll (vorab registriert, eingefroren): docs/genesis/STUDY11_PROTOKOLL.md
  python study11.py run    [--out DIR]           sequenziell ueber die Cache-Tage, Checkpoint je Tag (fortsetzbar)
  python study11.py report [--out DIR] [--log]   Kennzahlen, Kontrollen, Beta, Symmetrie, Holm, DSR, Gate
Ausfuehrung/Kosten aus batch1m (Studie 6). Nur Forschung: keine Orders, keine Broker, keine Live-Dateien.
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
from datetime import date, timedelta

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import batch1m as b6  # noqa: E402
import bars1m  # noqa: E402
import globex  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
OUT = os.environ.get("FOB_STUDY11_OUT", "A:/FOB-Data/_state/research/study11")
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
FOMC_FILE = os.path.join(REPO, "docs", "genesis", "calendar", "fomc_scheduled_2020H2_2024.json")
LOCK_NAME = "STUDY11_PROTOKOLL.lock.json"
PRIMARY = ("C01", "C02", "C03")
HYPS = ("C01", "C02", "C03", "C03R")
TITLES = {"C01": "FOMC-Zyklus: Long gerade / Short ungerade Wochen (Globex-Tag)",
          "C02": "Rauschband (VM 1, voller RTH-Tag, Gap-Anpassung, Trailing Band/VWAP)",
          "C03": "Fehlausbruch ON-Hoch/-Tief (H06) nur in 20-Tage-Trendrichtung",
          "C03R": "Kontrast: H06 gegen den 20-Tage-Trend"}
SESSION_MIN = 1380
RTH_MIN = 390
NA_DAYS = 14
NA_MIN_VALID = 371
TREND_LAG = 20
N_KNOWN, N_CONS = 74, 104
PLACEBO_ET = {"C02": ((10, 0), (15, 30)), "C03": ((9, 50), (14, 30)), "C03R": ((9, 50), (14, 30))}


# --------------------------------------------------------------------------------------------- Kalender / FOMC
def load_fomc(path: str = FOMC_FILE) -> list[str]:
    with open(path, encoding="utf-8") as fh:
        return list(json.load(fh)["scheduledStatementDays"])


def trading_days(start: str = "2020-07-01", end: str = "2024-12-31") -> list[str]:
    return [d.isoformat() for d in globex.days(date.fromisoformat(start), date.fromisoformat(end))
            if globex.session(d).is_trading]


def fomc_week(day: str, tdays: list[str], fomc: list[str]) -> tuple[int, str] | None:
    """(Woche 0..6, Zyklusschluessel = Statement-Tag der Woche 0) oder None. t = Handelstage seit dem letzten Statement;
    der Handelstag direkt vor dem naechsten Statement ist t = -1 (Woche 0 des naechsten Zyklus)."""
    pos = {d: i for i, d in enumerate(tdays)}
    if day not in pos:
        return None
    i = pos[day]
    mi = sorted(pos[d] for d in fomc if d in pos)
    nxt = [m for m in mi if m > i]
    if nxt and nxt[0] - i == 1:
        return 0, tdays[nxt[0]]
    prev = [m for m in mi if m <= i]
    if not prev:
        return None
    t = i - prev[-1]
    w = (t + 1) // 5
    return (w, tdays[prev[-1]]) if w <= 6 else None


def placebo_side(week: int, key: str, seed: int) -> int:
    """Kalender-Placebo: Wochenlabels 0..6 je Zyklus zufaellig permutiert (4 gerade / 3 ungerade bleiben)."""
    perm = np.random.default_rng([seed, date.fromisoformat(key).toordinal(), 11]).permutation(7)
    return 1 if perm[week] % 2 == 0 else -1


# --------------------------------------------------------------------------------------------- Tagessicht
class Day11(b6.Day):
    def __init__(self, day: str, b: dict):
        super().__init__(day, b)
        self.s0 = bars1m.session_start_ns(day)
        self.flat = b6.session_end_ns(day) - MIN_NS


def session_grid(dv: b6.Day) -> np.ndarray:
    """Eroeffnung des ersten Balkens mit Beginn >= jeder Sitzungsminute (NaN nach Flat)."""
    g = dv.s0 + np.arange(SESSION_MIN, dtype=np.int64) * MIN_NS
    k = np.searchsorted(dv.ts, g, "left")
    out = np.full(SESSION_MIN, np.nan)
    ok = k < dv.n
    out[ok] = np.asarray(dv.b["o"], dtype=np.float64)[k[ok]]
    out[g >= dv.flat + MIN_NS] = np.nan
    return out


def smin(dv: b6.Day, ts: int) -> int:
    return int((ts - dv.s0) // MIN_NS)


def rth_close(dv: b6.Day) -> float | None:
    return dv.px(min(b6.et_ns(dv.day, 16, 0), b6.session_end_ns(dv.day)))


def rth_closes_by_minute(dv: b6.Day) -> np.ndarray:
    """c(m) = Schluss des Balkens mit Beginn 09:30 + m (NaN, wenn der Balken fehlt)."""
    o930 = b6.et_ns(dv.day, 9, 30)
    out = np.full(RTH_MIN, np.nan)
    m = (dv.ts - o930) // MIN_NS
    sel = (m >= 0) & (m < RTH_MIN) & (dv.ts < dv.flat + MIN_NS)
    out[m[sel].astype(int)] = np.asarray(dv.b["c"], dtype=np.float64)[sel]
    return out


# --------------------------------------------------------------------------------------------- Historie
class Hist11:
    def __init__(self):
        self.h6 = b6.Hist()                         # fuer _cat_stop und H06 (Studie 6 unveraendert)
        self.na = deque(maxlen=NA_DAYS)             # Bewegungsprofile |c(m)/O - 1| gueltiger Sitzungen
        self.pc = None                              # RTH-Schluss des Vortags
        self.closes = deque(maxlen=TREND_LAG + 1)   # RTH-Schluesse der Vortage

    def sigma(self) -> np.ndarray | None:
        if len(self.na) < NA_DAYS:
            return None
        return np.mean(np.vstack(self.na), axis=0)  # NaN, wenn eine Sitzung die Minute nicht hat

    def trend(self) -> int:
        if len(self.closes) < TREND_LAG + 1:
            return 0
        return b6._sign(self.closes[-1] - self.closes[0])

    def add(self, u: dict) -> None:
        self.h6.add(u["h6"])
        if u.get("na") is not None:
            self.na.append(u["na"])
        if u.get("pc") is not None:
            self.pc = u["pc"]; self.closes.append(u["pc"])


def day_update(dv: b6.Day, f6: dict) -> dict:
    u = {"h6": b6.day_update(dv, f6), "na": None, "pc": rth_close(dv)}
    c = rth_closes_by_minute(dv)
    if np.isfinite(c).sum() >= NA_MIN_VALID:
        o930 = b6.et_ns(dv.day, 9, 30); k0 = dv.k(o930)
        if k0 < dv.n and int(dv.ts[k0]) == o930:
            u["na"] = np.abs(c / float(dv.b["o"][k0]) - 1.0)
    return u


# --------------------------------------------------------------------------------------------- C02 Rauschband
def na_checks(dv: b6.Day, hist: Hist11) -> list[dict]:
    """Pruefzeitpunkte 10:00..15:30 mit Schluss, Band und VWAP – nur aus Balken mit Beginn < T und Vortagen."""
    sig = hist.sigma()
    o930 = b6.et_ns(dv.day, 9, 30); k0 = dv.k(o930)
    if sig is None or hist.pc is None or k0 >= dv.n or int(dv.ts[k0]) != o930:
        return []
    O = float(dv.b["o"][k0]); PC = float(hist.pc)
    hi, lo = max(O, PC), min(O, PC)
    b = dv.b
    tp = (np.asarray(b["h"], float) + np.asarray(b["l"], float) + np.asarray(b["c"], float)) / 3.0
    vol = np.asarray(b["buy_vol"], float) + np.asarray(b["sell_vol"], float)
    out = []
    for i in range(12):
        T = b6.et_ns(dv.day, 10, 0) + i * 30 * MIN_NS
        if T >= dv.flat:
            break
        m = (T - o930) // MIN_NS - 1
        s = sig[m]; c = dv.px(T); k = dv.k(T)
        v = vol[k0:k].sum()
        if c is None or not np.isfinite(s) or v <= 0:
            continue
        out.append({"T": int(T), "c": float(c), "ub": hi * (1 + s), "lb": lo * (1 - s), "vwap": float((tp[k0:k] * vol[k0:k]).sum() / v)})
    return out


def na_run(dv: b6.Day, checks: list[dict], dist: int, slip: int, tv: float, fee: float) -> list[dict]:
    """Zustandsautomat NA (Einstieg ausserhalb des Bandes, Ausstieg unter Band/VWAP, Drehen jenseits des Gegenbandes)."""
    trades = []; pos = None
    for ch in checks:
        T = ch["T"]
        if pos and pos["r"]["reason"] == "stop" and pos["r"]["exit_ts"] <= T:
            trades.append(pos["r"] | {"exit_plan": int(dv.flat)}); pos = None
        c = ch["c"]
        if pos is None:
            side = 1 if c > ch["ub"] else (-1 if c < ch["lb"] else 0)
            if side:
                r = b6.simulate_one(dv, T, side, dist, dv.flat, slip, tv, fee)
                if r:
                    pos = {"T": T, "side": side, "r": r}
            continue
        s = pos["side"]
        leave = c < max(ch["ub"], ch["vwap"]) if s > 0 else c > min(ch["lb"], ch["vwap"])
        if not leave:
            continue
        r = b6.simulate_one(dv, pos["T"], s, dist, T, slip, tv, fee)
        trades.append(r | {"exit_plan": int(T)}); pos = None
        if (c < ch["lb"]) if s > 0 else (c > ch["ub"]):
            r2 = b6.simulate_one(dv, T, -s, dist, dv.flat, slip, tv, fee)
            if r2:
                pos = {"T": T, "side": -s, "r": r2}
    if pos:
        trades.append(pos["r"] | {"exit_plan": int(dv.flat)})
    return trades


# --------------------------------------------------------------------------------------------- Signale
def signals(dv: b6.Day, hist: Hist11, f6: dict, wk: tuple[int, str] | None) -> dict:
    S = {h: [] for h in HYPS}
    cat = b6._cat_stop(hist.h6)
    if wk is not None and cat:
        S["C01"].append({"T": dv.s0 + MIN_NS, "side": 1 if wk[0] % 2 == 0 else -1, "dist": cat, "exit": dv.flat})
    tr = hist.trend()
    if tr:
        for s in b6.signals(dv, f6, hist.h6)["H06"]:
            S["C03" if s["side"] == tr else "C03R"].append(dict(s))
    return S


def controls(dv: b6.Day, h: str, trades: list[dict], tv: float, fee: float, wk=None) -> dict:
    dirn, tim = {}, {}
    if h != "C01":
        (h0, m0), (h1, m1) = PLACEBO_ET[h]
        A, B = b6.et_ns(dv.day, h0, m0), b6.et_ns(dv.day, h1, m1)
        nmin = max(1, (B - A) // MIN_NS)
    for seed in b6.SEEDS:
        rng = np.random.default_rng([seed, int(dv.day.replace("-", "")), 200 + HYPS.index(h)])
        sd = st = 0.0
        for tr in trades:
            ex = tr["exit_plan"]
            r = b6.simulate_one(dv, tr["T"], int(rng.choice((-1, 1))), tr["dist"], ex, 1, tv, fee)
            sd += r["net"] if r else 0.0
            if h == "C01":
                r2 = b6.simulate_one(dv, tr["T"], placebo_side(wk[0], wk[1], seed), tr["dist"], ex, 1, tv, fee)
            else:
                T2 = A + int(rng.integers(0, nmin)) * MIN_NS
                r2 = b6.simulate_one(dv, T2, tr["side"], tr["dist"], T2 + (ex - tr["T"]), 1, tv, fee)
            st += r2["net"] if r2 else 0.0
        dirn[seed] = round(sd, 2); tim[seed] = round(st, 2)
    return {"dir": dirn, "time": tim}


def run_day(dv: b6.Day, hist: Hist11, trade: bool, tv: float, fee: float, wk=None) -> tuple[dict, dict]:
    f6 = b6.features(dv)
    res = {"day": dv.day, "warmup": not trade, "grid": session_grid(dv), "flat": int(dv.flat), "s0": int(dv.s0), "week": wk}
    if trade:
        S = signals(dv, hist, f6, wk)
        checks = na_checks(dv, hist); cat = b6._cat_stop(hist.h6)
        res["hyp"] = {}; res["nChecks"] = len(checks)
        for h in HYPS:
            r = {}
            for name, slip in b6.SLIPS.items():
                if h == "C02":
                    r[name] = na_run(dv, checks, cat, slip, tv, fee) if cat else []
                else:
                    ex = {s["T"]: s["exit"] for s in S[h]}
                    r[name] = [t | {"exit_plan": int(ex[t["T"]])} for t in b6.simulate(dv, S[h], slip, tv, fee)]
            r["CTRL"] = controls(dv, h, r["S1"], tv, fee, wk)
            res["hyp"][h] = r
    return res, day_update(dv, f6)


def cmd_run(a) -> int:
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(DEV[0], DEV[1], "development")
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 11 nicht eingefroren oder geaendert: {v}")
    out = a.out; os.makedirs(os.path.join(out, "days"), exist_ok=True)
    tv, fee = b6._cost()
    days = b6.cache_days(a.start, a.end)
    tdays, fomc = trading_days(), load_fomc()
    hist = Hist11()
    with rgd.ResearchGuard("study11", f"GENESIS Studie 11 {a.start}..{a.end}") as g:
        for k, day in enumerate(days):
            path = os.path.join(out, "days", f"{day}.pkl")
            if os.path.exists(path):
                with open(path, "rb") as fh:
                    hist.add(pickle.load(fh)["upd"])
                continue
            g.check(); t0 = time.time()
            b = bars1m.load_bars(day)
            if b is None or not len(b["m"]):
                continue
            dv = Day11(day, b)
            res, upd = run_day(dv, hist, k >= b6.WARMUP_DAYS, tv, fee, fomc_week(day, tdays, fomc))
            res["idx"] = k; res["upd"] = upd
            with open(path + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(path + ".tmp", path)
            hist.add(upd)
            if k % 50 == 0:
                print(f"{day} {k + 1}/{len(days)} {time.time() - t0:.2f}s", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Auswertung
def baseline(grids: np.ndarray, tm: int, xm: int, slip: int, tv: float, fee: float) -> float:
    """'Immer long' zur selben Sitzungsminute und Haltedauer: Mittel ueber alle gehandelten Tage, ohne Stop (wie Studie 7)."""
    if not (0 <= tm < SESSION_MIN and 0 <= xm < SESSION_MIN) or xm <= tm:
        return float("nan")
    d = grids[:, xm] - grids[:, tm]; d = d[~np.isnan(d)]
    return float(np.mean((d - 2 * slip) * tv - 2 * fee)) if len(d) else float("nan")


def side_negative_p(x: np.ndarray) -> float:
    if len(x) < 3 or x.std(ddof=1) == 0:
        return float("nan")
    t = x.mean() / (x.std(ddof=1) / math.sqrt(len(x)))
    return 0.5 * (1 + math.erf(t / math.sqrt(2)))


def cmd_report(a) -> int:
    import pulse_p1 as p1
    import study3 as s3
    tv, fee = b6._cost()
    days = b6.load_days(a.out)
    td = [d for d in days if not d["warmup"]]
    grids = np.vstack([d["grid"] for d in td])
    rep = {"study": "GENESIS Studie 11 (Abdeckungs-Sweep, 1m-Cache)", "protocol": "docs/genesis/STUDY11_PROTOKOLL.md",
           "days": len(days), "tradedDays": len(td), "range": [days[0]["day"], days[-1]["day"]]}
    H = {}; pboot = {}; srs = {}
    for h in HYPS:
        r = {}
        for name in b6.SLIPS:
            recs = [(d["day"], t) for d in td for t in d["hyp"][h][name]]
            r[name] = b6.metrics([t for _, t in recs])
            if name != "S1":
                continue
            dn = np.array([sum(t["net"] for t in d["hyp"][h]["S1"]) for d in td], dtype=float)
            r["_dn"] = dn; r["_net"] = np.array([t["net"] for _, t in recs]); r["dayMetrics"] = p1.day_metrics(dn)
            r["byYear"] = {y: b6.metrics([t for dd, t in recs if dd[:4] == y]) for y in ("2021", "2022", "2023", "2024")}
            r["bySide"] = {s: b6.metrics([t for _, t in recs if t["side"] == sv]) for s, sv in (("long", 1), ("short", -1))}
            r["exitReasons"] = {k: sum(1 for _, t in recs if t["reason"] == k) for k in sorted({t["reason"] for _, t in recs})}
            cnt = [len(d["hyp"][h]["S1"]) for d in td]
            r["tradesPerDay"] = round(len(recs) / max(1, len(td)), 3); r["daysOver3Trades"] = int(sum(c > 3 for c in cnt))
            ex_day = np.zeros(len(td)); ex_tot = 0.0; nb = 0
            for i, d in enumerate(td):
                for t in d["hyp"][h]["S1"]:
                    tm = int((t["T"] - d["s0"]) // MIN_NS); xm = int((min(t["exit_plan"], d["flat"]) - d["s0"]) // MIN_NS)
                    bl = baseline(grids, tm, xm, 1, tv, fee)
                    if math.isnan(bl):
                        continue
                    ex_day[i] += t["net"] - bl; ex_tot += t["net"] - bl; nb += 1
            r["beta"] = {"excessNet": round(ex_tot, 2), "trades": nb, "pBoot": round(float(p1.block_boot_p(ex_day)), 4) if nb else float("nan")}
            sh = np.array([t["net"] for _, t in recs if t["side"] < 0])
            r["symmetry"] = {"shortTrades": int(len(sh)), "shortNet": round(float(sh.sum()), 2), "pShortNegative": round(side_negative_p(sh), 4)}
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
    hp = p1.holm({h: pboot[h] for h in PRIMARY})
    for h, r in H.items():
        s1 = r["S1"]; neg = sum(1 for y in r["byYear"].values() if y.get("trades", 0) and y.get("net", 0) < 0)
        r["negYears"] = neg; r["pBoot"] = round(float(pboot[h]), 4)
        r["dsr"] = {str(N): round(b6.deflated_sharpe(r["_dn"], list(srs.values()), N), 4) for N in (N_KNOWN, N_CONS)}
        if h in PRIMARY:
            sy = r["symmetry"]
            gate = {"trades>=200": s1.get("trades", 0) >= 200, "pf>=1.10": (s1.get("pf") or 0) >= 1.10,
                    "expectancy>0": (s1.get("expectancy") or 0) > 0, "netS2>0": (r["S2"].get("net") or 0) > 0,
                    "pDir<0.10": r["control"]["pDir"] < 0.10, "holm<=0.20": not math.isnan(hp[h]) and hp[h] <= 0.20,
                    "kill:negYears<2": neg < 2,
                    "(a)beta>0&p<0.10": r["beta"]["excessNet"] > 0 and r["beta"]["pBoot"] < 0.10,
                    "(b)shortNotSigNeg": not (sy["shortNet"] < 0 and not math.isnan(sy["pShortNegative"]) and sy["pShortNegative"] < 0.10),
                    "(c)pTime<0.10": r["control"]["pTime"] < 0.10}
            r["gate"] = gate; r["pass"] = all(gate.values()); r["pHolm"] = round(float(hp[h]), 4)
        else:
            r["pass"] = None
    H["C03"]["mechanismVsC03R"] = s3.welch(H["C03"]["_net"], H["C03R"]["_net"])
    rep["hypotheses"] = {h: {"title": TITLES[h]} | {k: v for k, v in r.items() if not k.startswith("_")} for h, r in H.items()}
    rep["multipleTesting"] = {"batch": len(HYPS), "primary": list(PRIMARY), "N_known": N_KNOWN, "N_conservative": N_CONS, "holmOver": list(PRIMARY)}
    rep["survivors"] = [h for h in PRIMARY if H[h]["pass"]]
    with open(os.path.join(a.out, "study11_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"], "table": {h: {
        "trades": r["S1"].get("trades", 0), "pf": r["S1"].get("pf"), "net": r["S1"].get("net"), "netS2": r["S2"].get("net"),
        "pDir": r["control"]["pDir"], "pTime": r["control"]["pTime"], "holm": r.get("pHolm"), "beta": r["beta"],
        "short": r["symmetry"], "long": r["bySide"]["long"].get("net"), "negYears": r["negYears"], "dsr": r["dsr"],
        "pass": r["pass"]} for h, r in H.items()}}, indent=1, default=float))
    if a.log:
        import study8 as s8
        prm = {"protocol": "STUDY11_PROTOKOLL.md", "engine": "batch1m (1m-Balken)", "slip": "S1 primaer, S2 Gate"}
        entries = [(f"STUDY11/{h}", "S11-M0", prm, rep["range"][0], rep["range"][1], "development",
                    {"trades": r["S1"].get("trades", 0), "net": r["S1"].get("net"), "pf": r["S1"].get("pf"),
                     "pControl": max(r["control"]["pDir"], r["control"]["pTime"]), "pHolm": r.get("pHolm"), "pass": r["pass"]})
                   for h, r in H.items()]
        before = s8.locked_log(entries)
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
