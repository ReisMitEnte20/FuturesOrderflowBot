"""GENESIS Studie 10 – vorregistriertes Kombinationsmodell schwacher Signale (Walk-Forward innerhalb DEV, 1m-Cache).

Protokoll (vorab registriert, eingefroren): docs/genesis/STUDY10_PROTOKOLL.md
  python study10.py run    [--out DIR]
  python study10.py report [--out DIR] [--log]
M1 = L2-logistische Regression (numpy, Newton/IRLS), C fest. M2 (Gradient Boosting) entfaellt: kein Paket im venv, keine Installation.
Ausfuehrung/Kosten/Engine wie Studie 6/7 (batch1m.simulate_one); Pflicht-Kontrollen und Gate wie Studie 7 + Label-Permutation.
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
from datetime import date, timedelta

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import batch1m as bm  # noqa: E402
import study7 as s7  # noqa: E402

MIN_NS = bm.MIN_NS
DEV = bm.DEV
OUT = os.environ.get("FOB_STUDY10_OUT", "A:/FOB-Data/_state/research/study10")
SLOTS = [(10, 0), (10, 30), (11, 0), (11, 30), (12, 0), (12, 30), (13, 0), (13, 30), (14, 0), (14, 30), (15, 0)]
HOLD_MIN = 30
WARM = bm.SD_DAYS                 # 20 Vortage fuer alle rollierenden Groessen
TRAIN_DAYS_MIN = 365              # erste Prognose fruehestens 365 Kalendertage nach der ersten Trainingsbeobachtung
EMBARGO = 1                       # Handelstage zwischen Trainingsende und Testblock (ausgeschlossen)
C_L2 = 1.0                        # sklearn-Konvention: Ziel = Summe Logloss + ||w||^2 / (2C), Achsenabschnitt frei
P_HI, P_LO = 0.58, 0.42
K_COST = 3.0
MAX_TRADES = 3
SEEDS = bm.SEEDS                  # Zufallsrichtung / Timing-Placebo
PERM_SEEDS = list(range(1, 21))   # Label-Permutation
SLIPS = bm.SLIPS
PLACEBO = ((10, 0), (15, 0))
MODEL = "M1"
FEATS = ("r5", "r15", "r30", "r60", "rOpen", "fracAboveVwap", "vwapDistAtr", "volSurprise", "cvdOpen", "delta30", "div30",
         "bigShare", "bigImb", "intensity", "onRet", "onDelta", "tod", "tod2", "dowMon", "dowTue", "dowWed", "dowThu", "prevRangeRel")
et = s7.et


# --------------------------------------------------------------------------------------------- Merkmale / Label
def _slot_T(day: str, i: int) -> int:
    return et(day, *SLOTS[i])


def day_update(dv: bm.Day) -> dict:
    """Rollierende Tageswerte (fuer FOLGETAGE): SD30/SD60/RANGE + je Slot mittlere |1m-Aenderung| seit 09:30 und Trades der letzten 30 min."""
    roll = dict(s7.sd_roll(dv)); o930 = et(dv.day, 9, 30)
    for i in range(len(SLOTS)):
        T = _slot_T(dv.day, i)
        g = dv.grid_px(o930, T); dd = np.abs(np.diff(g)); dd = dd[~np.isnan(dd)]
        if len(dd):
            roll[f"AMV{i}"] = float(dd.mean())
        if dv.has(T - 30 * MIN_NS, T):
            roll[f"NTR{i}"] = dv.sum("n", T - 30 * MIN_NS, T)
    return {"vals": {}, "roll": roll}


def _ratio_log(a: float, b: float | None) -> float:
    return float(math.log(a / b)) if (b and b > 0 and a > 0) else 0.0


def slot_features(dv: bm.Day, hist: bm.Hist, i: int) -> np.ndarray | None:
    """Merkmalsvektor (Reihenfolge FEATS) zur Entscheidungszeit T des Slots i - nur Balken mit Beginn < T und Vortage."""
    d = dv.day; b = dv.b; T = _slot_T(d, i)
    V, atr = hist.rmean("SD30"), hist.rmean("RANGE")
    rr = hist.roll.get("RANGE")
    if not V or not atr or not rr or T >= dv.flat:
        return None
    o930 = et(d, 9, 30); k0, k = dv.k(o930), dv.k(T)
    if k0 >= dv.n or k <= k0 or k0 == 0:
        return None
    px = dv.px(T); o = int(b["o"][k0])
    p = {m: dv.px(T - m * MIN_NS) for m in (5, 15, 30, 60)}
    if any(v is None for v in p.values()):
        return None
    vol = np.asarray(b["buy_vol"][k0:k], dtype=float) + np.asarray(b["sell_vol"][k0:k], dtype=float)
    cv = np.cumsum(np.asarray(b["vwap"][k0:k], dtype=float) * vol); cvol = np.cumsum(vol)
    ok = cvol > 0
    if not ok.any():
        return None
    run_vwap = np.where(ok, cv / np.where(ok, cvol, 1), np.nan)
    c = np.asarray(b["c"][k0:k], dtype=float)
    frac = float(np.mean(c[ok] > run_vwap[ok])); vwap = float(run_vwap[ok][-1])
    g = dv.grid_px(o930, T); dd = np.abs(np.diff(g)); dd = dd[~np.isnan(dd)]
    amv = float(dd.mean()) if len(dd) else 0.0
    buy = dv.sum("buy_vol", o930, T); sell = dv.sum("sell_vol", o930, T)
    b30 = dv.sum("buy_vol", T - 30 * MIN_NS, T); s30 = dv.sum("sell_vol", T - 30 * MIN_NS, T)
    bb = dv.sum("big_buy_vol", o930, T); bs = dv.sum("big_sell_vol", o930, T)
    ntr = dv.sum("n", T - 30 * MIN_NS, T)
    onb = np.asarray(b["buy_vol"][:k0], dtype=float).sum(); ons = np.asarray(b["sell_vol"][:k0], dtype=float).sum()
    r30 = px - p[30]; d30 = b30 - s30
    tod = i / (len(SLOTS) - 1); wd = date.fromisoformat(d).weekday()
    x = [(px - p[5]) / V, (px - p[15]) / V, r30 / V, (px - p[60]) / V, (px - o) / V, frac, (px - vwap) / atr,
         _ratio_log(amv, hist.rmean(f"AMV{i}")), (buy - sell) / max(1.0, buy + sell), d30 / max(1.0, b30 + s30),
         1.0 if (r30 * d30) < 0 else 0.0, (bb + bs) / max(1.0, buy + sell), (bb - bs) / (bb + bs) if (bb + bs) > 0 else 0.0,
         _ratio_log(ntr, hist.rmean(f"NTR{i}")), (o - int(b["o"][0])) / V, (onb - ons) / max(1.0, onb + ons), tod, tod * tod,
         float(wd == 0), float(wd == 1), float(wd == 2), float(wd == 3), float(rr[-1]) / atr]
    return np.asarray(x, dtype=float)


def slot_label(dv: bm.Day, i: int) -> int | None:
    """Ruecklauf in Ticks: Eroeffnung des ersten Balkens >= min(T+30, Flat) minus Eroeffnung des ersten Balkens >= T."""
    T = _slot_T(dv.day, i); k = dv.k(T)
    if k >= dv.n or dv.ts[k] >= dv.flat:
        return None
    ke = max(dv.k(min(T + HOLD_MIN * MIN_NS, dv.flat)), k + 1)
    if ke >= dv.n:
        return None
    return int(dv.b["o"][ke]) - int(dv.b["o"][k])


def day_samples(dv: bm.Day, hist: bm.Hist) -> list[dict]:
    out = []
    for i in range(len(SLOTS)):
        x = slot_features(dv, hist, i)
        r = slot_label(dv, i)
        if x is None or r is None:
            continue
        out.append({"day": dv.day, "slot": i, "T": _slot_T(dv.day, i), "x": x, "r": r, "V": float(hist.rmean("SD30")),
                    "cat": bm._cat_stop(hist)})
    return out


def collect(day_dvs) -> list[dict]:
    """Stichproben aller Tage in Zeitfolge; jeder Tag sieht nur die Historie der Vortage (Update NACH den Stichproben)."""
    rows = []; hist = bm.Hist()
    for _, dv in day_dvs:
        rows.extend(day_samples(dv, hist))
        hist.add(day_update(dv))
    return rows


# --------------------------------------------------------------------------------------------- Modell
def fit_logit(X: np.ndarray, y: np.ndarray, C: float = C_L2) -> dict:
    """L2-logistische Regression, Merkmale mit Trainings-Mittel/-SD standardisiert, Newton/IRLS, Achsenabschnitt ohne Strafe."""
    mu = X.mean(0); sd = X.std(0); sd[sd == 0] = 1.0
    Z = np.hstack([np.ones((len(X), 1)), (X - mu) / sd])
    P = np.eye(Z.shape[1]) / C; P[0, 0] = 0.0
    w = np.zeros(Z.shape[1])
    for _ in range(100):
        pr = 1.0 / (1.0 + np.exp(-(Z @ w)))
        g = Z.T @ (pr - y) + P @ w
        H = (Z * (pr * (1 - pr))[:, None]).T @ Z + P
        step = np.linalg.solve(H, g); w -= step
        if np.max(np.abs(step)) < 1e-9:
            break
    return {"mu": mu, "sd": sd, "w": w}


def predict(m: dict, X: np.ndarray) -> np.ndarray:
    Z = np.hstack([np.ones((len(X), 1)), (X - m["mu"]) / m["sd"]])
    return 1.0 / (1.0 + np.exp(-(Z @ m["w"])))


def _quarter_start(d: date) -> date:
    return date(d.year, 3 * ((d.month - 1) // 3) + 1, 1)


def schedule(days: list[str]) -> list[dict]:
    """Walk-Forward-Bloecke ueber die sortierten Stichprobentage: erste Prognose am ersten Tag >= erster Tag + 365 Kalendertage,
    danach Neutraining an jedem Quartalsbeginn; Training = alle Tage vor dem Block ohne die EMBARGO letzten Tage."""
    if not days:
        return []
    first = date.fromisoformat(days[0]) + timedelta(days=TRAIN_DAYS_MIN)
    starts = []
    for j, d in enumerate(days):
        dd = date.fromisoformat(d)
        if dd < first:
            continue
        if not starts or _quarter_start(dd) != _quarter_start(date.fromisoformat(days[starts[-1]])):
            starts.append(j)
    out = []
    for n, j in enumerate(starts):
        end = starts[n + 1] if n + 1 < len(starts) else len(days)
        out.append({"start": days[j], "test": days[j:end], "train": days[:max(0, j - EMBARGO)]})
    return out


def walk_forward(S: dict, perm_seed: int | None = None) -> tuple[np.ndarray, np.ndarray, list[dict]]:
    """S: Arrays day (str), slot, X, r, V. Rueckgabe p (NaN ausserhalb OOS), erwartete Bewegung in Ticks, Modelle je Block."""
    n = len(S["r"]); p = np.full(n, np.nan); em = np.full(n, np.nan); models = []
    for bi, blk in enumerate(schedule(sorted(set(S["day"].tolist())))):
        tr = np.isin(S["day"], blk["train"]) & (S["r"] != 0); te = np.isin(S["day"], blk["test"])
        y = (S["r"][tr] > 0).astype(float)
        if perm_seed is not None:
            y = np.random.default_rng([perm_seed, bi, 1010]).permutation(y)
        m = fit_logit(S["X"][tr], y)
        rel = np.abs(S["r"][tr]) / S["V"][tr]
        mslot = np.array([rel[S["slot"][tr] == i].mean() if (S["slot"][tr] == i).any() else np.nan for i in range(len(SLOTS))])
        p[te] = predict(m, S["X"][te])
        em[te] = np.abs(2 * p[te] - 1) * mslot[S["slot"][te]] * S["V"][te]
        models.append({"start": blk["start"], "nTrain": int(tr.sum()), "trainEnd": blk["train"][-1] if blk["train"] else None,
                       "w": m["w"].tolist(), "mslot": mslot.tolist()})
    return p, em, models


def c_rt_ticks(tv: float, fee: float) -> float:
    return 2 * SLIPS["S1"] + 2 * fee / tv


def day_signals(rows: list[dict], p: np.ndarray, em: np.ndarray, flat: int, tv: float, fee: float) -> list[dict]:
    """rows: Stichproben eines Tages (Slot-Reihenfolge) mit Index 'idx' in S. Hoechstens MAX_TRADES."""
    out = []; thr = K_COST * c_rt_ticks(tv, fee)
    for r in sorted(rows, key=lambda z: z["T"]):
        pi, ei = p[r["idx"]], em[r["idx"]]
        if math.isnan(pi) or math.isnan(ei) or not r["cat"]:
            continue
        side = 1 if pi >= P_HI else (-1 if pi <= P_LO else 0)
        if side and ei > thr:
            out.append({"T": r["T"], "side": side, "dist": int(r["cat"]), "exit": min(r["T"] + HOLD_MIN * MIN_NS, flat)})
        if len(out) >= MAX_TRADES:
            break
    return out


# --------------------------------------------------------------------------------------------- Ausfuehrung / Kontrollen
def simulate_all(dv, sigs, slip, tv, fee):
    out = []; free = -1
    for s in sorted(sigs, key=lambda x: x["T"]):
        if s["T"] < free:
            continue
        r = bm.simulate_one(dv, s["T"], s["side"], s["dist"], s["exit"], slip, tv, fee)
        if r is None:
            continue
        r["exit_plan"] = s["exit"]; out.append(r); free = r["exit_ts"]
    return out


def controls(dv: bm.Day, trades: list[dict], tv: float, fee: float) -> dict:
    dirn, tim = {}, {}
    (h0, m0), (h1, m1) = PLACEBO
    A, B = et(dv.day, h0, m0), et(dv.day, h1, m1); nmin = max(1, (B - A) // MIN_NS)
    for seed in SEEDS:
        rng = np.random.default_rng([seed, int(dv.day.replace("-", "")), 1000])
        sd = st = 0.0
        for tr in trades:
            r = bm.simulate_one(dv, tr["T"], int(rng.choice((-1, 1))), tr["dist"], tr["exit_plan"], 1, tv, fee)
            sd += r["net"] if r else 0.0
            T2 = A + int(rng.integers(0, nmin)) * MIN_NS
            r2 = bm.simulate_one(dv, T2, tr["side"], tr["dist"], min(T2 + (tr["exit_plan"] - tr["T"]), dv.flat), 1, tv, fee)
            st += r2["net"] if r2 else 0.0
        dirn[seed] = round(sd, 2); tim[seed] = round(st, 2)
    return {"dir": dirn, "time": tim}


def _iter_bars(days, g):
    for day in days:
        g.check()
        b = bars1m.load_bars(day)
        if b is None or not len(b["m"]):
            continue
        yield day, bm.Day(day, b)


def cmd_run(a) -> int:
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(DEV[0], DEV[1], "development")
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", "STUDY10_PROTOKOLL.lock.json"))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 10 nicht eingefroren oder geaendert: {v}")
    os.makedirs(os.path.join(a.out, "days"), exist_ok=True)
    tv, fee = bm._cost()
    days = bm.cache_days(DEV[0], DEV[1])
    with rgd.ResearchGuard("study10", "GENESIS Studie 10 Merkmale") as g:
        rows = collect(_iter_bars(days, g))
    S = {"day": np.array([r["day"] for r in rows]), "slot": np.array([r["slot"] for r in rows]),
         "X": np.vstack([r["x"] for r in rows]), "r": np.array([r["r"] for r in rows], dtype=float),
         "V": np.array([r["V"] for r in rows])}
    for j, r in enumerate(rows):
        r["idx"] = j
    p, em, models = walk_forward(S)
    perms = {s: walk_forward(S, s)[:2] for s in PERM_SEEDS}
    with open(os.path.join(a.out, "model.pkl"), "wb") as fh:
        pickle.dump({"S": S, "p": p, "em": em, "models": models, "perms": perms, "feats": FEATS,
                     "schedule": [{k: (v if k == "start" else len(v)) for k, v in b.items()} for b in schedule(sorted(set(S["day"].tolist())))]}, fh)
    by_day = defaultdict(list)
    for r in rows:
        by_day[r["day"]].append(r)
    oos = sorted({d for d, pp in zip(S["day"].tolist(), p.tolist()) if not math.isnan(pp)})
    with rgd.ResearchGuard("study10", "GENESIS Studie 10 Handel") as g:
        for k, (day, dv) in enumerate(_iter_bars(oos, g)):
            t0 = time.time(); rw = by_day[day]
            sg = day_signals(rw, p, em, dv.flat, tv, fee)
            res = {"day": day, "grid": s7.open_grid(dv), "flat": dv.flat, "sig": sg}
            res.update({name: simulate_all(dv, sg, slip, tv, fee) for name, slip in SLIPS.items()})
            res["CTRL"] = controls(dv, res["S1"], tv, fee)
            res["PERM"] = {s: round(sum(t["net"] for t in simulate_all(dv, day_signals(rw, pp, ee, dv.flat, tv, fee), 1, tv, fee)), 2)
                           for s, (pp, ee) in perms.items()}
            pth = os.path.join(a.out, "days", f"{day}.pkl")
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
            if k % 50 == 0:
                print(f"{day} {k + 1}/{len(oos)} {time.time() - t0:.2f}s", flush=True)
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
        os.write(fd, f"study10 {os.getpid()}".encode())
        rr._read_log(rr.LOG)
        for args in records:
            rr.log_experiment(*args)
    finally:
        os.close(fd); os.remove(lock)


def cmd_report(a) -> int:
    import pulse_p1 as p1
    import research_register as rr
    tv, fee = bm._cost()
    with open(os.path.join(a.out, "model.pkl"), "rb") as fh:
        M = pickle.load(fh)
    td = []
    for fn in sorted(os.listdir(os.path.join(a.out, "days"))):
        if fn.endswith(".pkl"):
            with open(os.path.join(a.out, "days", fn), "rb") as fh:
                td.append(pickle.load(fh))
    S, p = M["S"], M["p"]; oosm = ~np.isnan(p)
    grids = np.vstack([d["grid"] for d in td])
    r = {name: bm.metrics([t for d in td for t in d[name]]) for name in SLIPS}
    recs = [(d["day"], t) for d in td for t in d["S1"]]
    dn = np.array([sum(t["net"] for t in d["S1"]) for d in td], dtype=float)
    r["dayMetrics"] = p1.day_metrics(dn)
    r["byYear"] = {y: bm.metrics([t for dd, t in recs if dd[:4] == y]) for y in ("2022", "2023", "2024")}
    cum = 0.0; curve = {}
    for d in td:
        cum += sum(t["net"] for t in d["S1"]); curve[d["day"][:7]] = round(cum, 2)
    r["oosCurveMonthEnd"] = curve
    r["exitReasons"] = {k: sum(1 for _, t in recs if t["reason"] == k) for k in sorted({t["reason"] for _, t in recs})}
    r["tradesPerDay"] = round(len(recs) / max(1, len(td)), 3)
    r["maxTradesPerDay"] = int(max((len(d["S1"]) for d in td), default=0))
    ex_day = np.zeros(len(td)); ex_tot = 0.0; nb = 0
    for i, dd in enumerate(td):
        for t in dd["S1"]:
            bl = s7.baseline_long(grids, s7.minute_index(dd["day"], t["T"]), s7.minute_index(dd["day"], min(t["exit_plan"], dd["flat"])),
                                  1, tv, fee)
            if not math.isnan(bl):
                ex_day[i] += t["net"] - bl; ex_tot += t["net"] - bl; nb += 1
    r["beta"] = {"excessNet": round(ex_tot, 2), "trades": nb, "pBoot": round(float(p1.block_boot_p(ex_day)), 4) if nb else float("nan")}
    sh = np.array([t["net"] for _, t in recs if t["side"] < 0]); lo = np.array([t["net"] for _, t in recs if t["side"] > 0])
    r["symmetry"] = {"shortTrades": int(len(sh)), "shortNet": round(float(sh.sum()), 2), "longTrades": int(len(lo)),
                     "longNet": round(float(lo.sum()), 2), "pShortNegative": round(s7.side_negative_p(sh), 4)}
    real = r["S1"].get("net", 0.0)
    cd, ct, cp = defaultdict(float), defaultdict(float), defaultdict(float)
    for d in td:
        for s, v in d["CTRL"]["dir"].items():
            cd[s] += v
        for s, v in d["CTRL"]["time"].items():
            ct[s] += v
        for s, v in d["PERM"].items():
            cp[s] += v
    perm_dn = {s: np.array([d["PERM"][s] for d in td], dtype=float) for s in PERM_SEEDS}
    r["control"] = {"pDir": round(float(np.mean([v >= real for v in cd.values()])), 4),
                    "pTime": round(float(np.mean([v >= real for v in ct.values()])), 4),
                    "pPerm": round(float(np.mean([v >= real for v in cp.values()])), 4),
                    "dirMeanNet": round(float(np.mean(list(cd.values()))), 2), "timeMeanNet": round(float(np.mean(list(ct.values()))), 2),
                    "permNet": {str(s): round(v, 2) for s, v in sorted(cp.items())}}
    # Prognoseguete OOS (deskriptiv)
    y = S["r"][oosm]; pp = p[oosm]; nz = y != 0
    r["oosForecast"] = {"samples": int(oosm.sum()), "hitRate": round(float(np.mean((pp[nz] >= 0.5) == (y[nz] > 0))), 4),
                        "shareP>=0.58": round(float(np.mean(pp >= P_HI)), 4), "shareP<=0.42": round(float(np.mean(pp <= P_LO)), 4),
                        "brier": round(float(np.mean((pp[nz] - (y[nz] > 0)) ** 2)), 5)}
    W = np.array([m["w"][1:] for m in M["models"]])
    r["featureImportance"] = {"meanStdCoef": {f: round(float(v), 4) for f, v in zip(FEATS, W.mean(0))},
                              "lastStdCoef": {f: round(float(v), 4) for f, v in zip(FEATS, W[-1])}}
    r["schedule"] = [{"start": m["start"], "nTrain": m["nTrain"], "trainEnd": m["trainEnd"]} for m in M["models"]]
    pboot = float(p1.block_boot_p(dn)) if r["S1"].get("trades", 0) else float("nan")
    hp = p1.holm({MODEL: pboot})[MODEL]
    sd = dn.std(ddof=1); sr = float(dn.mean() / sd) if sd > 0 else float("nan")
    sr_null = [float(x.mean() / x.std(ddof=1)) for x in perm_dn.values() if x.std(ddof=1) > 0]
    log = rr._read_log(rr.LOG)
    n_logged = len({(x["strategy"], x["configId"]) for x in log if not x["strategy"].startswith("STUDY10/")})
    n_known = n_logged + 1; n_cons = n_known + 12 + 18
    neg = sum(1 for yv in r["byYear"].values() if yv.get("trades", 0) and yv.get("net", 0) < 0)
    s1 = r["S1"]; psn = r["symmetry"]["pShortNegative"]
    gate = {"trades>=200": s1.get("trades", 0) >= 200, "pf>=1.10": (s1.get("pf") or 0) >= 1.10,
            "expectancy>0": (s1.get("expectancy") or 0) > 0, "netS2>0": (r["S2"].get("net") or 0) > 0,
            "pDir<0.10": r["control"]["pDir"] < 0.10, "holm<=0.20": not math.isnan(hp) and hp <= 0.20, "kill:negYears<2": neg < 2,
            "beta:excess>0&p<0.10": r["beta"]["excessNet"] > 0 and not math.isnan(r["beta"]["pBoot"]) and r["beta"]["pBoot"] < 0.10,
            "symmetry:shortNotSigNeg": math.isnan(psn) or not (r["symmetry"]["shortNet"] < 0 and psn < 0.10),
            "timing:pTime<0.10": r["control"]["pTime"] < 0.10, "perm:pPerm<0.10": r["control"]["pPerm"] < 0.10,
            "maxTradesPerDay<=3": r["maxTradesPerDay"] <= 3}
    r.update({"gate": gate, "pass": all(gate.values()), "negYears": neg, "pBoot": round(pboot, 4), "pHolm": round(float(hp), 4),
              "daySharpe": round(sr, 4) if not math.isnan(sr) else None,
              "dsr": {str(N): round(bm.deflated_sharpe(dn, [sr] + sr_null, N), 4) for N in (n_known, n_cons)}})
    rep = {"study": "GENESIS Studie 10 (Kombinationsmodell, Walk-Forward in DEV)", "protocol": "docs/genesis/STUDY10_PROTOKOLL.md",
           "model": MODEL, "m2": "entfallen (kein GBM-Paket im venv, keine Installation)", "oosDays": len(td),
           "range": [td[0]["day"], td[-1]["day"]], "result": r,
           "multipleTesting": {"batch": 1, "loggedBefore": n_logged, "NKnown": n_known, "NConservative": n_cons,
                               "note": "DSR: Varianz der Versuchs-SR = Modell + 20 Permutationsmodelle (Null-Streuung)"},
           "survivors": [MODEL] if r["pass"] else []}
    with open(os.path.join(a.out, "study10_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"], "N": rep["multipleTesting"]}, indent=1, default=float))
    if a.log:
        prm = {"protocol": "STUDY10_PROTOKOLL.md", "engine": "batch1m + numpy-Logit", "slip": "S1 primaer, S2 Gate", "oos": "walk-forward in DEV"}
        _locked_append([(f"STUDY10/{MODEL}", "S10-M1", prm, rep["range"][0], rep["range"][1], "development",
                         {"trades": s1.get("trades", 0), "net": s1.get("net"), "pf": s1.get("pf"), "pDir": r["control"]["pDir"],
                          "pTime": r["control"]["pTime"], "pPerm": r["control"]["pPerm"], "betaExcess": r["beta"]["excessNet"],
                          "pHolm": r["pHolm"], "pass": r["pass"]})])
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--out", default=OUT)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    raise SystemExit(main())
