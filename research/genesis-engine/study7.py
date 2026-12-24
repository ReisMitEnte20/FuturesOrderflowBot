"""GENESIS Studie 7 – Fortsetzungs-/Trend-Familie (RTH, 15 min bis Schluss, <= 3 Trades/Tag) auf dem 1-Minuten-Cache.

Protokoll (vorab registriert, eingefroren): docs/genesis/STUDY7_PROTOKOLL.md
  python study7.py run    [--out DIR]          sequenziell ueber die Cache-Tage (expandierende Historie)
  python study7.py report [--out DIR] [--log]  Kennzahlen, Pflicht-Kontrollen (Drift/Beta, Seiten-Symmetrie, Timing), Holm, DSR, Gate
Ausfuehrung, Kosten und Balken-Engine wie Studie 6 (batch1m.simulate_one; Abgleich gegen fastexec dort dokumentiert).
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
import globex  # noqa: E402

MIN_NS = bm.MIN_NS
DEV = bm.DEV
OUT = os.environ.get("FOB_STUDY7_OUT", "A:/FOB-Data/_state/research/study7")
WARMUP_DAYS = 40
SEEDS = bm.SEEDS
SLIPS = bm.SLIPS
HYPS = ("K01", "K02", "K03", "K04", "K05", "K06", "K07", "K08", "K09")
TITLES = {
    "K01": "Initial-Balance-Erweiterung 1,5x mit Flussbestaetigung -> bis 15:59",
    "K02": "Trendtag-Pullback an den RTH-VWAP -> bis 15:59",
    "K03": "Mehrskalen-Einigkeit (15m/60m/Tag/CVD) -> 60 min",
    "K04": "Bruch Vortages-Hoch/-Tief mit Volumen-q80 -> 60 min",
    "K05": "Trendtag-Erkennung 11:00 (Spannen-Expansion + Schlusslage) -> bis 15:59",
    "K06": "Absorptionsfreie Fortsetzung (Grossorders mit dem Trend, ohne Gegenfluss) -> 30 min",
    "K07": "Effizienzquote 09:30-11:30 (q80) -> bis 13:00",
    "K08": "Neues RTH-Extrem mit gleichlaufendem Stundendelta -> 30 min",
    "K09": "Ausbruch aus der Mittagsspanne 11:30-13:30 mit Fluss -> bis 15:59",
}
PLACEBO = {"K01": ((10, 31), (15, 0)), "K02": ((10, 30), (14, 30)), "K03": ((11, 0), (14, 0)), "K04": ((10, 5), (14, 0)),
           "K05": ((10, 0), (13, 0)), "K06": ((10, 30), (13, 30)), "K07": ((10, 0), (13, 30)), "K08": ((11, 0), (14, 0)),
           "K09": ((13, 35), (15, 0))}
GRID_MIN = 391          # RTH-Minuten 09:30 .. 16:00 fuer die Drift-Basislinie


def et(day: str, hh: int, mm: int) -> int:
    return bm.et_ns(day, hh, mm)


def prev_trading_day(day: str) -> str:
    d = date.fromisoformat(day) - timedelta(days=1)
    while not globex.session(d).is_trading:
        d -= timedelta(days=1)
    return d.isoformat()


def cum_at(arr: np.ndarray, k: int):
    """Wert eines kumulativen Arrays nach den Balken [0, k) (also Index k-1); None, wenn k == 0."""
    return arr[k - 1] if k > 0 else None


# --------------------------------------------------------------------------------------------- Merkmale
def features(dv: bm.Day) -> dict:
    """Rohmerkmale je Entscheidungszeit T; jedes nur aus Balken mit Beginn < T."""
    d = dv.day; f = {}; b = dv.b; ts = dv.ts
    o930 = et(d, 9, 30)
    k0 = dv.k(o930)
    if k0 >= dv.n:
        return f
    o_rth = int(b["o"][k0])
    vol = np.asarray(b["buy_vol"], dtype=np.float64) + np.asarray(b["sell_vol"], dtype=np.float64)
    dlt = np.asarray(b["buy_vol"], dtype=np.float64) - np.asarray(b["sell_vol"], dtype=np.float64)
    rth = ts >= o930
    # kumulative RTH-Groessen je Balken (Index i = nach Balken i einschliesslich)
    pv = np.where(rth, np.asarray(b["vwap"], dtype=np.float64) * vol, 0.0); vv = np.where(rth, vol, 0.0)
    cpv, cvv = np.cumsum(pv), np.cumsum(vv)
    with np.errstate(invalid="ignore", divide="ignore"):
        vwap_c = np.where(cvv > 0, cpv / cvv, np.nan)
    c = np.asarray(b["c"], dtype=np.float64)
    above = np.where(rth & ~np.isnan(vwap_c), (c > vwap_c).astype(np.float64), 0.0)
    below = np.where(rth & ~np.isnan(vwap_c), (c < vwap_c).astype(np.float64), 0.0)
    cab, cbe, crt = np.cumsum(above), np.cumsum(below), np.cumsum(rth.astype(np.float64))
    cdl = np.cumsum(np.where(rth, dlt, 0.0))

    def rth_hl(A: int, B: int):
        s_ = dv.sl(A, B)
        if s_.stop <= s_.start:
            return None, None
        return int(np.max(b["h"][s_])), int(np.min(b["l"][s_]))

    # K01: Initial Balance 09:30-10:30
    ibh, ibl = rth_hl(o930, et(d, 10, 30))
    if ibh is not None and ibh - ibl >= 8:
        T0 = et(d, 10, 30)
        for i in range(1, 271):
            T = T0 + i * MIN_NS
            if T >= dv.flat or not dv.has(T - MIN_NS, T):
                continue
            f[("K01", T)] = {"ibh": ibh, "ibl": ibl, "px": dv.px(T),
                             "delta": dv.sum("buy_vol", T0, T) - dv.sum("sell_vol", T0, T)}
    # K02: VWAP-Pullback
    for i in range(0, 241):
        T = et(d, 10, 30) + i * MIN_NS
        if T >= dv.flat:
            continue
        k = dv.k(T)
        if k - 1 <= k0 or not dv.has(T - MIN_NS, T):
            continue
        n_rth = cum_at(crt, k); vw = cum_at(vwap_c, k)
        if not n_rth or vw is None or np.isnan(vw):
            continue
        f[("K02", T)] = {"vwap": float(vw), "lo": int(b["l"][k - 1]), "hi": int(b["h"][k - 1]), "c": int(b["c"][k - 1]),
                         "cPrev": int(b["c"][k - 2]), "vwPrev": float(vwap_c[k - 2]) if not np.isnan(vwap_c[k - 2]) else None,
                         "shareAbove": float(cum_at(cab, k) / n_rth), "shareBelow": float(cum_at(cbe, k) / n_rth)}
    # K03: Mehrskalen-Einigkeit
    for hh, mm in ((11, 0), (12, 30), (14, 0)):
        T = et(d, hh, mm)
        if T >= dv.flat or not dv.has(T - 60 * MIN_NS, T):
            continue
        p, p15, p60 = dv.px(T), dv.px(T - 15 * MIN_NS), dv.px(T - 60 * MIN_NS)
        if None in (p, p15, p60):
            continue
        f[("K03", T)] = {"r15": p - p15, "r60": p - p60, "rD": p - o_rth, "cvd": float(cum_at(cdl, dv.k(T)))}
    # K04: Vortages-Hoch/-Tief, 5-min-Raster 10:05..14:00
    for i in range(1, 48):
        T = et(d, 10, 0) + i * 5 * MIN_NS
        if T >= dv.flat or not dv.has(T - 5 * MIN_NS, T):
            continue
        hb, lb = rth_hl(o930, T - 5 * MIN_NS)
        f[("K04", T)] = {"px": dv.px(T), "hiBefore": hb, "loBefore": lb,
                         "v5": dv.sum("buy_vol", T - 5 * MIN_NS, T) + dv.sum("sell_vol", T - 5 * MIN_NS, T),
                         "bucket": int((T - o930) // (30 * MIN_NS))}
    # K05: Trendtag 11:00
    T = et(d, 11, 0)
    if T < dv.flat and dv.has(o930, T):
        h90, l90 = rth_hl(o930, T)
        f[("K05", T)] = {"r90": h90 - l90, "h": h90, "l": l90, "px": dv.px(T), "o": o_rth}
    # K06: absorptionsfreie Fortsetzung
    for hh, mm in ((10, 30), (12, 0), (13, 30)):
        T = et(d, hh, mm); A = T - 30 * MIN_NS
        if T >= dv.flat or not dv.has(A, T):
            continue
        f[("K06", T)] = {"r30": dv.px(T) - dv.px(A), "d30": dv.sum("buy_vol", A, T) - dv.sum("sell_vol", A, T),
                         "bb": dv.sum("big_buy_vol", A, T), "bs": dv.sum("big_sell_vol", A, T)}
    # K07: Effizienzquote 09:30-11:30
    T = et(d, 11, 30)
    if T < dv.flat and dv.has(o930, T):
        g = dv.grid_px(et(d, 9, 31), T)
        if not np.isnan(g).any():
            path = np.r_[o_rth, g]
            tot = float(np.abs(np.diff(path)).sum())
            if tot > 0:
                f[("K07", T)] = {"er": abs(path[-1] - path[0]) / tot, "r": float(path[-1] - path[0])}
    # K08: neues RTH-Extrem mit gleichlaufendem Delta
    for hh, mm in ((11, 0), (12, 30), (14, 0)):
        T = et(d, hh, mm); A = T - 30 * MIN_NS
        if T >= dv.flat or not dv.has(A, T) or not dv.has(o930, A):
            continue
        ha, la = rth_hl(o930, A); hb, lb = rth_hl(A, T)
        f[("K08", T)] = {"newHigh": hb > ha, "newLow": lb < la,
                         "d60": dv.sum("buy_vol", T - 60 * MIN_NS, T) - dv.sum("sell_vol", T - 60 * MIN_NS, T)}
    # K09: Mittagsspanne
    lh, ll = rth_hl(et(d, 11, 30), et(d, 13, 30))
    if lh is not None:
        T0 = et(d, 13, 30)
        for i in range(1, 19):
            T = T0 + i * 5 * MIN_NS
            if T >= dv.flat or not dv.has(T - 5 * MIN_NS, T):
                continue
            hb, lb = rth_hl(T0, T - 5 * MIN_NS)
            f[("K09", T)] = {"lh": lh, "ll": ll, "px": dv.px(T), "hiBefore": hb, "loBefore": lb,
                             "delta": dv.sum("buy_vol", T0, T) - dv.sum("sell_vol", T0, T)}
    return f


def rth_summary(dv: bm.Day) -> dict | None:
    d = dv.day
    s_ = dv.sl(et(d, 9, 30), min(et(d, 16, 0), bm.session_end_ns(d)))
    if s_.stop <= s_.start:
        return None
    return {"day": d, "h": int(np.max(dv.b["h"][s_])), "l": int(np.min(dv.b["l"][s_]))}


def day_update(dv: bm.Day, f: dict, hist: bm.Hist) -> dict:
    """Historie des Tages (wirkt ab dem Folgetag). K05-Quote mit RANGE20 der Vortage (vor dem Hinzufuegen)."""
    vals = defaultdict(list)
    for (kind, T), x in f.items():
        if kind == "K04":
            vals[f"K04V_{x['bucket']}"].append(x["v5"])
        elif kind == "K05":
            r20 = hist.rmean("RANGE")
            if r20:
                vals["K05Q"].append(x["r90"] / r20)
        elif kind == "K06":
            vals["K06R"].append(abs(x["r30"]))
        elif kind == "K07":
            vals["K07"].append(x["er"])
    roll = sd_roll(dv)
    return {"vals": dict(vals), "roll": roll}


def sd_roll(dv: bm.Day) -> dict:
    """SD30/SD60/RANGE wie Studie 6 (batch1m.day_update), ohne deren Hypothesen-Historie."""
    d = dv.day; roll = {}
    o930, c1600 = et(d, 9, 30), min(et(d, 16, 0), bm.session_end_ns(d))
    g = dv.grid_px(o930, c1600)
    for h in (30, 60):
        if len(g) > h:
            dd = np.abs(g[h:] - g[:-h]); dd = dd[~np.isnan(dd)]
            if len(dd):
                roll[f"SD{h}"] = float(dd.mean())
    s_ = dv.sl(o930, c1600)
    if s_.stop > s_.start:
        roll["RANGE"] = float(np.max(dv.b["h"][s_]) - np.min(dv.b["l"][s_]))
    return roll


# --------------------------------------------------------------------------------------------- Signale
def signals(dv: bm.Day, f: dict, hist: bm.Hist, prev: dict | None) -> dict:
    d = dv.day; S = {h: [] for h in HYPS}; sg = bm._sign
    sd30, sd60, cat = bm._stop_h(hist, 30), bm._stop_h(hist, 60), bm._cat_stop(hist)
    used = defaultdict(bool)
    k01_seen = {1: False, -1: False}
    for (kind, T), x in sorted(f.items(), key=lambda kv: kv[0][1]):
        if kind == "K01" and x["px"] is not None:
            w = x["ibh"] - x["ibl"]
            up, dn = x["px"] >= x["ibh"] + 0.5 * w, x["px"] <= x["ibl"] - 0.5 * w
            for side, hit in ((1, up), (-1, dn)):
                if hit and not k01_seen[side]:
                    k01_seen[side] = True                       # erster Schluss jenseits der Erweiterung
                    if side * x["delta"] > 0:
                        dist = max(bm.MIN_STOP, int(x["px"] - (x["ibh"] - 2))) if side > 0 else max(bm.MIN_STOP, int((x["ibl"] + 2) - x["px"]))
                        S["K01"].append({"T": T, "side": side, "dist": dist, "exit": dv.flat})
        elif kind == "K02" and sd60 and x["vwPrev"] is not None:
            for side in (1, -1):
                if used[("K02", side)]:
                    continue
                share = x["shareAbove"] if side > 0 else x["shareBelow"]
                prev_side_ok = (x["cPrev"] > x["vwPrev"]) if side > 0 else (x["cPrev"] < x["vwPrev"])
                touch = (x["lo"] <= x["vwap"] < x["c"]) if side > 0 else (x["hi"] >= x["vwap"] > x["c"])
                if share >= 2 / 3 and prev_side_ok and touch:
                    used[("K02", side)] = True
                    S["K02"].append({"T": T, "side": side, "dist": sd60, "exit": dv.flat})
        elif kind == "K03" and sd60:
            s4 = {sg(x["r15"]), sg(x["r60"]), sg(x["rD"]), sg(x["cvd"])}
            if len(s4) == 1 and 0 not in s4:
                S["K03"].append({"T": T, "side": s4.pop(), "dist": sd60, "exit": T + 60 * MIN_NS})
        elif kind == "K04" and sd60 and prev and x["px"] is not None and x["hiBefore"] is not None:
            q = hist.q(f"K04V_{x['bucket']}", 0.8)
            if q is None or x["v5"] < q:
                continue
            if not used[("K04", 1)] and x["px"] >= prev["h"] + 2 and x["hiBefore"] < prev["h"] + 2:
                used[("K04", 1)] = True
                S["K04"].append({"T": T, "side": 1, "dist": sd60, "exit": T + 60 * MIN_NS})
            if not used[("K04", -1)] and x["px"] <= prev["l"] - 2 and x["loBefore"] > prev["l"] - 2:
                used[("K04", -1)] = True
                S["K04"].append({"T": T, "side": -1, "dist": sd60, "exit": T + 60 * MIN_NS})
        elif kind == "K05" and cat:
            r20 = hist.rmean("RANGE"); q = hist.q("K05Q", 0.8)
            if not r20 or q is None or x["r90"] <= 0 or x["r90"] / r20 < q:
                continue
            cl = (x["px"] - x["l"]) / x["r90"]
            side = 1 if (cl >= 2 / 3 and x["px"] > x["o"]) else (-1 if (cl <= 1 / 3 and x["px"] < x["o"]) else 0)
            if side:
                S["K05"].append({"T": T, "side": side, "dist": cat, "exit": dv.flat})
        elif kind == "K06" and sd30:
            q = hist.q("K06R", 0.6); r = x["r30"]
            if q is None or r == 0 or abs(r) < q or sg(x["d30"]) != sg(r):
                continue
            bw, ba = (x["bb"], x["bs"]) if r > 0 else (x["bs"], x["bb"])
            if bw >= 10 and bw >= 2 * ba:
                S["K06"].append({"T": T, "side": sg(r), "dist": sd30, "exit": T + 30 * MIN_NS})
        elif kind == "K07" and sd60:
            q = hist.q("K07", 0.8)
            if q is not None and x["r"] != 0 and x["er"] >= q:
                S["K07"].append({"T": T, "side": sg(x["r"]), "dist": sd60, "exit": et(d, 13, 0)})
        elif kind == "K08" and sd30:
            if x["newHigh"] and not x["newLow"] and x["d60"] > 0:
                S["K08"].append({"T": T, "side": 1, "dist": sd30, "exit": T + 30 * MIN_NS})
            elif x["newLow"] and not x["newHigh"] and x["d60"] < 0:
                S["K08"].append({"T": T, "side": -1, "dist": sd30, "exit": T + 30 * MIN_NS})
        elif kind == "K09" and sd60 and x["px"] is not None:
            up = x["px"] >= x["lh"] + 2 and (x["hiBefore"] is None or x["hiBefore"] < x["lh"] + 2) and x["delta"] > 0
            dn = x["px"] <= x["ll"] - 2 and (x["loBefore"] is None or x["loBefore"] > x["ll"] - 2) and x["delta"] < 0
            for side, hit in ((1, up), (-1, dn)):
                if hit and not used[("K09", side)]:
                    used[("K09", side)] = True
                    S["K09"].append({"T": T, "side": side, "dist": sd60, "exit": dv.flat})
    return S


# --------------------------------------------------------------------------------------------- Kontrollen / Basislinie
def controls(dv: bm.Day, h: str, trades: list[dict], tv: float, fee_side: float) -> dict:
    dirn, tim = {}, {}
    (h0, m0), (h1, m1) = PLACEBO[h]
    A, B = et(dv.day, h0, m0), et(dv.day, h1, m1)
    nmin = max(1, (B - A) // MIN_NS)
    for seed in SEEDS:
        rng = np.random.default_rng([seed, int(dv.day.replace("-", "")), 700 + HYPS.index(h)])
        sd = st = 0.0
        for tr in trades:
            ex = tr["exit_plan"]
            r = bm.simulate_one(dv, tr["T"], int(rng.choice((-1, 1))), tr["dist"], ex, 1, tv, fee_side)
            sd += r["net"] if r else 0.0
            T2 = A + int(rng.integers(0, nmin)) * MIN_NS
            ex2 = dv.flat if ex >= dv.flat else T2 + (ex - tr["T"])
            r2 = bm.simulate_one(dv, T2, tr["side"], tr["dist"], ex2, 1, tv, fee_side)
            st += r2["net"] if r2 else 0.0
        dirn[seed] = round(sd, 2); tim[seed] = round(st, 2)
    return {"dir": dirn, "time": tim}


def open_grid(dv: bm.Day) -> np.ndarray:
    """Eroeffnung des ersten Balkens mit Beginn >= jeder RTH-Minute 09:30..16:00 (NaN, wenn keiner mehr folgt)."""
    g = et(dv.day, 9, 30) + np.arange(GRID_MIN, dtype=np.int64) * MIN_NS
    k = np.searchsorted(dv.ts, g, "left")
    out = np.full(GRID_MIN, np.nan)
    ok = k < dv.n
    out[ok] = np.asarray(dv.b["o"], dtype=np.float64)[k[ok]]
    out[g >= dv.flat + MIN_NS] = np.nan
    return out


def minute_index(day: str, ts: int) -> int:
    return int((ts - et(day, 9, 30)) // MIN_NS)


def baseline_long(grids: np.ndarray, tm: int, xm: int, slip: int, tv: float, fee_side: float) -> float:
    """'Immer long' zur selben Uhrzeit und Haltedauer: Mittel ueber alle Tage (ohne Stop), gleiche Kosten."""
    if not (0 <= tm < GRID_MIN and 0 <= xm < GRID_MIN) or xm <= tm:
        return float("nan")
    dpx = grids[:, xm] - grids[:, tm]
    dpx = dpx[~np.isnan(dpx)]
    if not len(dpx):
        return float("nan")
    return float(np.mean((dpx - 2 * slip) * tv - 2 * fee_side))


def side_negative_p(nets: np.ndarray) -> float:
    """Einseitig: P(Mittel < 0) als Normalapproximation des t-Tests (klein = signifikant negativ)."""
    if len(nets) < 3 or nets.std(ddof=1) == 0:
        return float("nan")
    t = nets.mean() / (nets.std(ddof=1) / math.sqrt(len(nets)))
    return 0.5 * (1 + math.erf(t / math.sqrt(2)))


# --------------------------------------------------------------------------------------------- Lauf
def run_day(dv: bm.Day, hist: bm.Hist, prev: dict | None, trade: bool, tv: float, fee_side: float) -> tuple[dict, dict]:
    f = features(dv)
    res = {"day": dv.day, "warmup": not trade, "grid": open_grid(dv), "flat": dv.flat}
    if trade:
        sg = signals(dv, f, hist, prev)
        res["sig"] = sg; res["hyp"] = {}
        for h, sigs in sg.items():
            ex = {s["T"]: s["exit"] for s in sigs}
            r = {name: bm.simulate(dv, sigs, slip, tv, fee_side) for name, slip in SLIPS.items()}
            for tr in r["S1"]:
                tr["exit_plan"] = ex[tr["T"]]
            r["CTRL"] = controls(dv, h, r["S1"], tv, fee_side)
            res["hyp"][h] = r
    return res, day_update(dv, f, hist)


def cmd_run(a) -> int:
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(DEV[0], DEV[1], "development")
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", "STUDY7_PROTOKOLL.lock.json"))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 7 nicht eingefroren oder geaendert: {v}")
    os.makedirs(os.path.join(a.out, "days"), exist_ok=True)
    tv, fee = bm._cost()
    days = bm.cache_days(DEV[0], DEV[1])
    hist = bm.Hist(); last = None
    with rgd.ResearchGuard("study7", "GENESIS Studie 7") as g:
        for k, day in enumerate(days):
            g.check(); t0 = time.time()
            b = bars1m.load_bars(day)
            if b is None or not len(b["m"]):
                continue
            dv = bm.Day(day, b)
            prev = last if (last and last["day"] == prev_trading_day(day)) else None
            res, upd = run_day(dv, hist, prev, k >= WARMUP_DAYS, tv, fee)
            res["idx"] = k
            with open(os.path.join(a.out, "days", f"{day}.pkl.tmp"), "wb") as fh:
                pickle.dump(res, fh)
            os.replace(os.path.join(a.out, "days", f"{day}.pkl.tmp"), os.path.join(a.out, "days", f"{day}.pkl"))
            hist.add(upd); last = rth_summary(dv)
            if k % 50 == 0:
                print(f"{day} {k + 1}/{len(days)} {time.time() - t0:.2f}s", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Auswertung
def _locked_append(records: list[tuple]) -> int:
    """Experimentlog nur unter exklusiver Sperrdatei ergaenzen (O_CREAT|O_EXCL), unmittelbar davor neu lesen."""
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
        os.write(fd, f"study7 {os.getpid()}".encode())
        n0 = rr.counts()["runs"]
        for args in records:
            rr.log_experiment(*args)
        return n0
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
    rep = {"study": "GENESIS Studie 7 (Fortsetzung/Trend, 1m-Cache)", "protocol": "docs/genesis/STUDY7_PROTOKOLL.md",
           "days": len(days), "tradedDays": len(td), "range": [days[0]["day"], days[-1]["day"]]}
    H = {}; pboot = {}; srs = {}
    for h in HYPS:
        r = {}
        for name in SLIPS:
            recs = [(d["day"], t) for d in td for t in d["hyp"][h][name]]
            r[name] = bm.metrics([t for _, t in recs])
            if name == "S1":
                dn = np.array([sum(t["net"] for t in d["hyp"][h]["S1"]) for d in td], dtype=float)
                r["_dn"] = dn; r["dayMetrics"] = p1.day_metrics(dn)
                r["byYear"] = {y: bm.metrics([t for dd, t in recs if dd[:4] == y]) for y in ("2021", "2022", "2023", "2024")}
                r["bySide"] = {s: bm.metrics([t for _, t in recs if t["side"] == sv]) for s, sv in (("long", 1), ("short", -1))}
                r["exitReasons"] = dict(sorted(defaultdict(int, {k: sum(1 for _, t in recs if t["reason"] == k)
                                                                for k in {t["reason"] for _, t in recs}}).items()))
                r["tradesPerDay"] = round(len(recs) / max(1, len(td)), 3)
                r["maxTradesPerDay"] = int(max((len(d["hyp"][h]["S1"]) for d in td), default=0))
                # (a) Drift/Beta: Netto minus 'immer long zur selben Uhrzeit/Haltedauer' (Mittel ueber alle Tage)
                ex_day = np.zeros(len(td)); n_base = 0; ex_tot = 0.0; same_day = 0.0
                for i, dd in enumerate(td):
                    for t in dd["hyp"][h]["S1"]:
                        tm = minute_index(dd["day"], t["T"]); xm = minute_index(dd["day"], min(t["exit_plan"], dd["flat"]))
                        bl = baseline_long(grids, tm, xm, 1, tv, fee)
                        if math.isnan(bl):
                            continue
                        ex_day[i] += t["net"] - bl; ex_tot += t["net"] - bl; n_base += 1
                        g = dd["grid"]
                        if 0 <= tm < GRID_MIN and 0 <= xm < GRID_MIN and not np.isnan(g[tm]) and not np.isnan(g[xm]):
                            same_day += t["net"] - ((g[xm] - g[tm] - 2) * tv - 2 * fee)
                r["beta"] = {"excessNet": round(ex_tot, 2), "trades": n_base,
                             "pBoot": round(float(p1.block_boot_p(ex_day)), 4) if n_base else float("nan"),
                             "excessVsSameDayLong": round(same_day, 2)}
                # (b) Seiten-Symmetrie
                sh = np.array([t["net"] for _, t in recs if t["side"] < 0]); lo = np.array([t["net"] for _, t in recs if t["side"] > 0])
                r["symmetry"] = {"shortTrades": int(len(sh)), "shortNet": round(float(sh.sum()), 2), "longTrades": int(len(lo)),
                                 "longNet": round(float(lo.sum()), 2), "pShortNegative": round(side_negative_p(sh), 4)}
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
    n_logged = len({(x["strategy"], x["configId"]) for x in log if not x["strategy"].startswith("STUDY7/")})
    s8_logged = any(x["strategy"].startswith("STUDY8/") for x in log)
    n_known = n_logged + len(HYPS)
    n_cons = n_known + (0 if s8_logged else 12) + 18
    for h, r in H.items():
        s1 = r["S1"]; neg = sum(1 for y in r["byYear"].values() if y.get("trades", 0) and y.get("net", 0) < 0)
        psn = r["symmetry"]["pShortNegative"]
        gate = {"trades>=200": s1.get("trades", 0) >= 200, "pf>=1.10": (s1.get("pf") or 0) >= 1.10,
                "expectancy>0": (s1.get("expectancy") or 0) > 0, "netS2>0": (r["S2"].get("net") or 0) > 0,
                "pDir<0.10": r["control"]["pDir"] < 0.10, "holm<=0.20": not math.isnan(hp[h]) and hp[h] <= 0.20,
                "kill:negYears<2": neg < 2,
                "beta:excess>0&p<0.10": r["beta"]["excessNet"] > 0 and not math.isnan(r["beta"]["pBoot"]) and r["beta"]["pBoot"] < 0.10,
                "symmetry:shortNotSigNeg": math.isnan(psn) or not (r["symmetry"]["shortNet"] < 0 and psn < 0.10),
                "timing:pTime<0.10": r["control"]["pTime"] < 0.10,
                "maxTradesPerDay<=3": r["maxTradesPerDay"] <= 3}
        r["gate"] = gate; r["pass"] = all(gate.values()); r["negYears"] = neg
        r["pBoot"] = round(float(pboot[h]), 4); r["pHolm"] = round(float(hp[h]), 4)
        r["daySharpe"] = round(srs[h], 4) if not math.isnan(srs[h]) else None
        r["dsr"] = {str(N): round(bm.deflated_sharpe(r["_dn"], list(srs.values()), N), 4) for N in (n_known, n_cons)}
    rep["hypotheses"] = {h: {"title": TITLES[h]} | {k: v for k, v in r.items() if not k.startswith("_")} for h, r in H.items()}
    rep["multipleTesting"] = {"batch": len(HYPS), "loggedBefore": n_logged, "NKnown": n_known, "NConservative": n_cons,
                              "study8Logged": s8_logged, "note": "NConservative = NKnown + 12 (Studie 8 unbekannt) + 18 (Vorauswahl Studie 5)"}
    rep["survivors"] = [h for h, r in H.items() if r["pass"]]
    with open(os.path.join(a.out, "study7_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"], "N": rep["multipleTesting"]}, indent=1, default=float))
    if a.log:
        prm = {"protocol": "STUDY7_PROTOKOLL.md", "engine": "batch1m (1m-Balken)", "slip": "S1 primaer, S2 Gate"}
        recs = [(f"STUDY7/{h}", "S7-M0", prm, rep["range"][0], rep["range"][1], "development",
                 {"trades": r["S1"].get("trades", 0), "net": r["S1"].get("net"), "pf": r["S1"].get("pf"), "pDir": r["control"]["pDir"],
                  "pTime": r["control"]["pTime"], "betaExcess": r["beta"]["excessNet"], "pHolm": r["pHolm"], "pass": r["pass"]})
                for h, r in H.items()]
        _locked_append(recs)
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--out", default=OUT)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    raise SystemExit(main())
