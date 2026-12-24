"""GENESIS Studie 2 (G01 Kostenhuelle, G05 Extrem-Minuten-Umkehr nach Orderfluss, G08 Tages-Imbalance-Umkehr).

Protokoll (vorab registriert): docs/genesis/STUDY2_PROTOKOLL.md
  python study2.py run    [--start 2021-01-01 --end 2024-06-30] [--out DIR]   sequenziell (expandierende Schwellen), Checkpoint je Tag
  python study2.py report [--out DIR] [--log]                                 Kennzahlen, Gates, Bericht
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
from datetime import date, datetime, timezone
from zoneinfo import ZoneInfo

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import fastexec as fx  # noqa: E402
import globex  # noqa: E402
import pulse_p1 as p1  # noqa: E402
import tickengine as te  # noqa: E402
from risk import RiskManager  # noqa: E402

NS = 10 ** 9
MIN_NS = 60 * NS
ET = ZoneInfo("America/New_York")
DEV = ("2021-01-01", "2024-06-30")
OUT = os.environ.get("FOB_STUDY2_OUT", "A:/FOB-Data/_state/research/study2")
WARMUP_DAYS = 40
VOL_DAYS = 20
EVENT_Q, Z_LO_Q, Z_HI_Q, MIN_EVENT_TICKS = 0.999, 0.5, 0.9, 8
STOP_BEYOND, MIN_STOP, TARGET_FRAC, MIN_TARGET, HOLD_MS = 2, 8, 0.5, 4, 300_000
LAST_ENTRY_MIN, FLAT_MIN = 6, 1
G05_VARIANTS = ("G05/OVR", "G05/INV", "G05/ALL")
CONFIGS = {"M0": (1, 250), "S2": (2, 250), "S3": (3, 250), "S5": (5, 250), "L100": (1, 100), "L500": (1, 500)}
SEEDS = list(range(1, 21))
G01_H = {"10s": 10, "30s": 30, "1m": 60, "2m": 120, "5m": 300, "15m": 900, "60m": 3600}
G01_N = 200
RISK = {"maxOpenPositions": 1, "maxContracts": 1, "maxRiskPerTradeUsd": 5000.0, "dailyLossLimitUsd": 1e9,
        "blockIfRiskExceedsDailyRoom": False}


# --------------------------------------------------------------------------------------------- Zeit / Sitzung
def session_bounds(day: str) -> tuple[int, int]:
    s = globex.session(date.fromisoformat(day))
    return int(s.start_utc.timestamp()) * NS, int(s.end_utc.timestamp()) * NS


def et_offset_ns(ts_ns: int) -> int:
    """ET-UTC-Versatz zum Zeitpunkt (innerhalb einer Globex-Sitzung konstant: Umstellung So 02:00 ET, Sitzung ab 18:00)."""
    return int(datetime.fromtimestamp(ts_ns / NS, timezone.utc).astimezone(ET).utcoffset().total_seconds()) * NS


def et_time_ns(day: str, hh: int, mm: int) -> int:
    return int(datetime(*date.fromisoformat(day).timetuple()[:3], hh, mm, tzinfo=ET).timestamp()) * NS


# --------------------------------------------------------------------------------------------- Minutenbalken
def minute_bars(p, v, a, t, start_ns: int) -> dict:
    """Nur Minuten mit Trades. close = letzter Trade, S = signierter Fluss, r = close - close(Vorminute) nur bei direkter Vorminute."""
    mid = (t - start_ns) // MIN_NS
    st = np.flatnonzero(np.r_[True, np.diff(mid) != 0]); en = np.r_[st[1:], len(t)]
    close = p[en - 1].astype(np.int64)
    m = mid[st].astype(np.int64)
    r = np.full(len(st), np.nan)
    ok = np.r_[False, np.diff(m) == 1]
    r[ok] = (close[1:] - close[:-1])[ok[1:]]
    sv = (a.astype(np.int64) * v.astype(np.int64))
    return {"m": m, "close": close, "high": np.maximum.reduceat(p, st).astype(np.int64),
            "low": np.minimum.reduceat(p, st).astype(np.int64), "S": np.add.reduceat(sv, st).astype(np.float64),
            "vol": np.add.reduceat(v.astype(np.int64), st).astype(np.float64), "r": r}


def buckets(m: np.ndarray, start_ns: int) -> np.ndarray:
    off = et_offset_ns(start_ns)
    sec = ((start_ns + m * MIN_NS + off) // NS) % 86400
    return (sec // 1800).astype(np.int64)


class G05History:
    """Expandierende Schwellen je 30-min-ET-Bucket (nur Vortage) + Volumenmittel der letzten 20 Tage."""

    def __init__(self):
        self.absr = defaultdict(list); self.absz = defaultdict(list)
        self.vol = deque(maxlen=VOL_DAYS)          # je Tag {bucket: (Summe Volumen, Minuten)}
        self.days = 0

    def vol_mean(self) -> dict:
        tot = defaultdict(float); cnt = defaultdict(int)
        for d in self.vol:
            for b, (s, c) in d.items():
                tot[b] += s; cnt[b] += c
        return {b: tot[b] / cnt[b] for b in tot if cnt[b] > 0}

    def thresholds(self) -> dict:
        out = {}
        for b in self.absr:
            r = np.concatenate(self.absr[b]); z = np.concatenate(self.absz[b]) if self.absz.get(b) else np.array([])
            if len(r) < 200 or len(z) < 200:
                continue
            out[b] = (float(np.quantile(r, EVENT_Q)), float(np.quantile(z, Z_LO_Q)), float(np.quantile(z, Z_HI_Q)))
        return out

    def update(self, bars: dict, bk: np.ndarray, z: np.ndarray) -> None:
        vd = {}
        for b in np.unique(bk):
            sel = bk == b
            vd[int(b)] = (float(bars["vol"][sel].sum()), int(sel.sum()))
            rr = np.abs(bars["r"][sel]); rr = rr[~np.isnan(rr)]
            if len(rr):
                self.absr[int(b)].append(rr)
            zz = np.abs(z[sel]); zz = zz[~np.isnan(zz)]
            if len(zz):
                self.absz[int(b)].append(zz)
        self.vol.append(vd); self.days += 1


def classify(r: float, z: float, thr: tuple) -> str | None:
    """Ereignis-Klasse nach Protokoll §2 (None = kein Ereignis bzw. mittlerer Fall)."""
    q_r, z_lo, z_hi = thr
    if math.isnan(r) or math.isnan(z) or abs(r) < max(q_r, MIN_EVENT_TICKS):
        return None
    if np.sign(z) != np.sign(r) or abs(z) < z_lo:
        return "OVR"
    if abs(z) >= z_hi:
        return "INV"
    return "MID"


def g05_events(day: str, p, v, a, t, hist: G05History, trade: bool) -> tuple[list[dict], dict, np.ndarray, np.ndarray]:
    start, end = session_bounds(day)
    bars = minute_bars(p, v, a, t, start); bk = buckets(bars["m"], start)
    vm = hist.vol_mean()
    z = np.array([bars["S"][k] / vm[int(b)] if vm.get(int(b)) else np.nan for k, b in enumerate(bk)])
    ev = []
    if trade:
        thr = hist.thresholds()
        last_entry = end - LAST_ENTRY_MIN * MIN_NS
        for k in range(len(bk)):
            b = int(bk[k])
            if b not in thr:
                continue
            cls = classify(float(bars["r"][k]), float(z[k]), thr[b])
            if cls is None:
                continue
            mend = start + (int(bars["m"][k]) + 1) * MIN_NS
            if mend >= last_entry:
                continue
            i = int(np.searchsorted(t, mend, "left"))
            if i >= len(t):
                continue
            r = int(bars["r"][k]); side = -1 if r > 0 else 1; c = int(bars["close"][k])
            stop = max(int(bars["high"][k]) + STOP_BEYOND, c + MIN_STOP) if side < 0 else min(int(bars["low"][k]) - STOP_BEYOND, c - MIN_STOP)
            ev.append({"i": i, "cls": cls, "side": side, "r": r, "z": round(float(z[k]), 4), "stop": stop,
                       "tgt": max(MIN_TARGET, int(round(TARGET_FRAC * abs(r)))), "bucket": b, "mend": mend})
    return ev, bars, bk, z


def g05_signal(e: dict, side: int | None = None, stop_ticks: int | None = None) -> te.Signal:
    if side is None:
        st = te.StopSpec("STRUCTURAL_ABSOLUTE", price=e["stop"])
        return te.Signal(e["side"], st, te.TargetSpec("FIXED_TICKS", ticks=e["tgt"]), contracts=1, max_hold_ms=HOLD_MS, tag="G05")
    return te.Signal(side, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=int(stop_ticks)), te.TargetSpec("FIXED_TICKS", ticks=e["tgt"]),
                     contracts=1, max_hold_ms=HOLD_MS, tag="RANDOM")


def _cfg(cost, slip: int, lat: float, last_entry: int | None, flat: int | None) -> te.EngineConfig:
    return te.EngineConfig(scale=4, tick_value=cost.tick_value, fees_per_side=cost.fees_per_side, slippage_ticks=slip,
                           latency_ms=lat, risk_budget_usd=None, min_contracts=1, max_contracts=1,
                           last_entry_ts=last_entry, flat_ts=flat)


def _rec(tr: te.TickTrade, rth: tuple[int, int]) -> tuple:
    seg = "RTH" if rth[0] <= tr.signal_ts < rth[1] else "NIGHT"
    return (tr.signal_idx, tr.signal_ts, seg, tr.side, tr.contracts, tr.entry_ts, tr.exit_ts, tr.reason, round(tr.net_usd, 2),
            tr.gross_ticks, round(tr.fees_usd, 2), tr.mfe_ticks, tr.mae_ticks, round(tr.planned_risk_usd, 2),
            round(tr.actual_risk_usd, 2), bool(tr.budget_exceeded), abs(tr.entry_px - tr.stop_initial))


def run_g05_day(day, p, t, ev, cost) -> dict:
    start, end = session_bounds(day)
    le, fl = end - LAST_ENTRY_MIN * MIN_NS, end - FLAT_MIN * MIN_NS
    rth = (et_time_ns(day, 9, 30), et_time_ns(day, 16, 0))
    out = {}
    for vno, var in enumerate(G05_VARIANTS):
        cls = var.split("/")[1]
        sel = [e for e in ev if (cls == "ALL" and e["cls"] in ("OVR", "INV", "MID")) or e["cls"] == cls]
        sigs = [(e["i"], g05_signal(e)) for e in sel]
        res = {}
        for name, (slip, lat) in CONFIGS.items():
            trs = fx.run_signals(day, p, t, sigs, RiskManager(RISK, cost.tick_value), _cfg(cost, slip, lat, le, fl), "G05")
            res[name] = [_rec(x, rth) for x in trs]
        base = res["M0"]; by_i = {e["i"]: e for e in sel}; ctrl = {}
        for seed in SEEDS:
            rng = np.random.default_rng([seed, int(day.replace("-", "")), vno])
            rs = [(r[0], g05_signal(by_i[r[0]], side=int(rng.choice((-1, 1))), stop_ticks=int(r[16]))) for r in base]
            trs = fx.run_signals(day, p, t, rs, RiskManager(RISK, cost.tick_value), _cfg(cost, 1, 250, le, fl), "RANDOM")
            ctrl[seed] = round(sum(x.net_usd for x in trs), 2)
        res["CTRL"] = ctrl; res["signals"] = len(sel); out[var] = res
    return out


# --------------------------------------------------------------------------------------------- G08
def rth_stats(day: str, p, v, a, t) -> dict | None:
    o, c = et_time_ns(day, 9, 30), et_time_ns(day, 16, 0)
    _, end = session_bounds(day); c = min(c, end)
    i0, i1 = int(np.searchsorted(t, o, "left")), int(np.searchsorted(t, c, "left"))
    if i1 - i0 < 100:
        return None
    vv = v[i0:i1].astype(np.int64)
    return {"open": int(p[i0]), "close": int(p[i1 - 1]), "high": int(p[i0:i1].max()), "low": int(p[i0:i1].min()),
            "oi": float((a[i0:i1].astype(np.int64) * vv).sum() / vv.sum()), "i_open": i0}


def run_g08_day(day, p, t, ev: dict, cost) -> dict:
    _, end = session_bounds(day)
    fl = min(et_time_ns(day, 15, 59), end - FLAT_MIN * MIN_NS)
    rth = (et_time_ns(day, 9, 30), et_time_ns(day, 16, 0))
    sig = te.Signal(ev["side"], te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=int(ev["stop_ticks"])), te.TargetSpec(),
                    contracts=1, tag="G08")
    res = {}
    for name, (slip, lat) in CONFIGS.items():
        trs = fx.run_signals(day, p, t, [(ev["i"], sig)], RiskManager(RISK, cost.tick_value), _cfg(cost, slip, lat, None, fl), "G08")
        res[name] = [_rec(x, rth) for x in trs]
    return res


# --------------------------------------------------------------------------------------------- G01
def g01_day(day, p, t) -> dict:
    start, end = session_bounds(day); o, c = et_time_ns(day, 9, 30), min(et_time_ns(day, 16, 0), end)
    rng = np.random.default_rng(int(day.replace("-", "")))
    out = {}
    for seg, (lo, hi) in (("RTH", (o, c)), ("NIGHT", (start, o))):
        a, b = int(np.searchsorted(t, lo, "left")), int(np.searchsorted(t, hi, "left"))
        if b - a < 2 * G01_N:
            continue
        ks = np.sort(rng.integers(a, b, size=G01_N))
        for hn, hs in G01_H.items():
            tgt = t[ks] + hs * NS
            j = np.searchsorted(t, tgt, "right") - 1
            okm = tgt < hi
            out[f"{seg}|{hn}"] = np.abs(p[j[okm]].astype(np.int64) - p[ks[okm]].astype(np.int64)).astype(np.int32)
    return out


# --------------------------------------------------------------------------------------------- Lauf
def cmd_run(a) -> int:
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(a.start, a.end, "development")          # fail-closed: nur DEV-Zwecke; VAL/FINAL nicht ueber diesen Pfad
    out = a.out; os.makedirs(os.path.join(out, "days"), exist_ok=True)
    cost = p1._cost(); days = p1.trading_days(a.start, a.end)
    good = [d for d in days if (p1.manifest(d) or {}).get("status") in p1.GOOD]
    hist = G05History(); daily = []          # G08: Liste (Tag, rth_stats)
    with rgd.ResearchGuard("study2", f"GENESIS Studie 2 {a.start}..{a.end}") as g:
        for k, day in enumerate(good):
            t0 = time.time(); d = p1._read(g, day)
            if d is None:
                continue
            p, v, s, t = d
            path = os.path.join(out, "days", f"{day}.pkl")
            ev, bars, bk, z = g05_events(day, p, v, s, t, hist, trade=k >= WARMUP_DAYS)
            st = rth_stats(day, p, v, s, t)
            if not os.path.exists(path):
                res = {"day": day, "idx": k, "warmup": k < WARMUP_DAYS, "events": ev, "g01": g01_day(day, p, t), "rth": st}
                if k >= WARMUP_DAYS:
                    res["g05"] = run_g05_day(day, p, t, ev, cost)
                    g8 = g08_event(day, daily, st, days)
                    res["g08_event"] = g8
                    if g8 is not None:
                        g8 = dict(g8, i=st["i_open"]); res["g08"] = run_g08_day(day, p, t, g8, cost)
                with open(path + ".tmp", "wb") as f:
                    pickle.dump(res, f)
                os.replace(path + ".tmp", path)
            hist.update(bars, bk, z)
            if st is not None:
                daily.append((day, st))
            g.done(day)
            if k % 25 == 0:
                print(f"{day} {k + 1}/{len(good)} Ereignisse {len(ev)} {time.time() - t0:.1f}s", flush=True)
    return 0


def g08_event(day: str, daily: list, today: dict | None, all_days: list[str]) -> dict | None:
    """Ereignis aus dem unmittelbar vorherigen Handelstag d (gueltig), Schwellen nur aus Tagen vor d."""
    if today is None or len(daily) < WARMUP_DAYS + 1:
        return None
    prev_day, prev = daily[-1]
    i = all_days.index(day)
    if i == 0 or all_days[i - 1] != prev_day:
        return None
    past = daily[:-1]
    oi = np.array([x["oi"] for _, x in past]); rr = np.array([(x["close"] - x["open"]) / x["open"] for _, x in past])
    r_d = (prev["close"] - prev["open"]) / prev["open"]
    q_oi_lo, q_oi_hi = np.quantile(oi, 0.1), np.quantile(oi, 0.9); q_r_lo, q_r_hi = np.quantile(rr, 0.1), np.quantile(rr, 0.9)
    side = 1 if (prev["oi"] <= q_oi_lo and r_d <= q_r_lo) else (-1 if (prev["oi"] >= q_oi_hi and r_d >= q_r_hi) else 0)
    if side == 0:
        return None
    rng20 = np.mean([x["high"] - x["low"] for _, x in daily[-VOL_DAYS:]])
    return {"side": side, "stop_ticks": int(max(MIN_STOP, round(2 * rng20))), "prev": prev_day, "oi": prev["oi"], "r": r_d}


# --------------------------------------------------------------------------------------------- Auswertung
def newey_west_ols(y: np.ndarray, X: np.ndarray, lags: int = 5) -> tuple[np.ndarray, np.ndarray]:
    n, k = X.shape; XtX_inv = np.linalg.inv(X.T @ X); b = XtX_inv @ X.T @ y; u = y - X @ b
    S = (X * u[:, None]).T @ (X * u[:, None])
    for L in range(1, lags + 1):
        w = 1 - L / (lags + 1); G = (X[L:] * u[L:, None]).T @ (X[:-L] * u[:-L, None]); S += w * (G + G.T)
    V = XtX_inv @ S @ XtX_inv
    return b, np.sqrt(np.diag(V))


def _norm_cdf(x: float) -> float:
    return 0.5 * (1 + math.erf(x / math.sqrt(2)))


def load_days(out: str) -> list[dict]:
    res = []
    for f in sorted(os.listdir(os.path.join(out, "days"))):
        if f.endswith(".pkl"):
            with open(os.path.join(out, "days", f), "rb") as fh:
                res.append(pickle.load(fh))
    return res


def variant_report(days: list[dict], key: str, var: str | None) -> dict:
    get = (lambda d: d.get(key, {}).get(var)) if var else (lambda d: d.get(key))
    tdays = [d for d in days if not d["warmup"]]
    rep = {}
    for name in CONFIGS:
        recs = [(d["day"],) + r for d in tdays for r in ((get(d) or {}).get(name) or [])]
        rep[name] = p1.trade_metrics([r[1:] for r in recs])
        if name == "M0":
            net_day = np.array([sum(r[9] for r in recs if r[0] == d["day"]) for d in tdays], dtype=float)
            rep["M0"].update(p1.day_metrics(net_day)); rep["_dayNet"] = net_day
            rep["byYear"] = {y: p1.trade_metrics([r[1:] for r in recs if r[0][:4] == y]) for y in ("2021", "2022", "2023", "2024")}
            rep["bySide"] = {s: p1.trade_metrics([r[1:] for r in recs if r[4] == sv]) for s, sv in (("long", 1), ("short", -1))}
            rep["bySeg"] = {s: p1.trade_metrics([r[1:] for r in recs if r[3] == s]) for s in ("RTH", "NIGHT")}
            rep["exitReasons"] = dict(sorted(((k, sum(1 for r in recs if r[8] == k)) for k in {r[8] for r in recs})))
            rep["_netTrades"] = np.array([r[9] for r in recs], dtype=float)
    if var and var.startswith("G05"):
        tot = defaultdict(float)
        for d in tdays:
            for s, v in ((d.get(key, {}).get(var) or {}).get("CTRL") or {}).items():
                tot[s] += v
        real = rep["M0"].get("net", 0.0)
        rep["control"] = {"seedNets": {int(k): round(v, 2) for k, v in tot.items()},
                          "p": round(float(np.mean([v >= real for v in tot.values()])), 4) if tot else None}
    return rep


def cmd_report(a) -> int:
    days = load_days(a.out)
    if not days:
        print("keine Tagesergebnisse"); return 1
    rep = {"study": "GENESIS Studie 2", "protocol": "docs/genesis/STUDY2_PROTOKOLL.md", "days": len(days),
           "tradedDays": sum(1 for d in days if not d["warmup"]), "range": [days[0]["day"], days[-1]["day"]]}
    # G01
    cost = p1._cost(); c_rt = 2 * cost.fees_per_side / cost.tick_value + 2 * 1
    g01 = {}
    for kk in {k for d in days for k in d["g01"]}:
        x = np.concatenate([d["g01"][kk] for d in days if kk in d["g01"]]).astype(float)
        g01[kk] = {"n": int(len(x)), "median": float(np.median(x)), "mean": round(float(x.mean()), 2),
                   "q75": float(np.quantile(x, 0.75)), "q90": float(np.quantile(x, 0.9)),
                   "blocked": bool(x.mean() < 3 * c_rt)}
    rep["G01"] = {"C_RT_ticks": round(c_rt, 2), "rule": "gesperrt, wenn mittleres |dp| < 3*C_RT", "horizons": dict(sorted(g01.items()))}
    # G05
    vars_ = {v: variant_report(days, "g05", v) for v in G05_VARIANTS}
    ovr, inv = vars_["G05/OVR"]["_netTrades"], vars_["G05/INV"]["_netTrades"]
    welch = None
    if len(ovr) > 2 and len(inv) > 2:
        se = math.sqrt(ovr.var(ddof=1) / len(ovr) + inv.var(ddof=1) / len(inv))
        tstat = (ovr.mean() - inv.mean()) / se if se > 0 else float("nan")
        welch = {"diffPerTrade": round(float(ovr.mean() - inv.mean()), 2), "t": round(float(tstat), 3), "pOneSided": round(1 - _norm_cdf(tstat), 4)}
    p_g05 = p1.block_boot_p(vars_["G05/OVR"]["_dayNet"]) if len(vars_["G05/OVR"]["_dayNet"]) else float("nan")
    # G08: Regression + Handel
    st = [(d["day"], d["rth"]) for d in days if d.get("rth")]
    alld = p1.trading_days(rep["range"][0], rep["range"][1])
    X, y = [], []
    for (d0, s0), (d1, s1) in zip(st, st[1:]):
        if alld.index(d1) - alld.index(d0) != 1:
            continue
        X.append([1.0, (s0["close"] - s0["open"]) / s0["open"], s0["oi"]]); y.append((s1["close"] - s1["open"]) / s1["open"])
    X, y = np.array(X), np.array(y)
    b, se = newey_west_ols(y, X)
    tg = b[2] / se[2]; p_g08 = _norm_cdf(tg)                     # H1: gamma < 0
    g08 = variant_report(days, "g08", None)
    rep["G08"] = {"regression": {"n": int(len(y)), "alpha": float(b[0]), "beta": float(b[1]), "gamma": float(b[2]),
                                 "t_gamma": round(float(tg), 3), "pOneSided_gamma_lt_0": round(float(p_g08), 4),
                                 "se": [float(x) for x in se]},
                  "events": sum(1 for d in days if d.get("g08_event")),
                  "trading": {k: v for k, v in g08.items() if not k.startswith("_")}}
    hp = p1.holm({"G05/OVR": p_g05, "G08": p_g08})
    out_v = {}
    for v, r in vars_.items():
        m0 = r["M0"]; yrs = r["byYear"]
        neg_years = sum(1 for y_ in yrs.values() if y_.get("trades", 0) and y_.get("net", 0) < 0)
        gate = {"trades>=200": m0.get("trades", 0) >= 200, "pf>=1.10": (m0.get("pf") or 0) >= 1.10,
                "expectancy>0": (m0.get("expectancy") or 0) > 0, "netS2>0": (r["S2"].get("net") or 0) > 0,
                "controlP<0.10": (r["control"]["p"] is not None and r["control"]["p"] < 0.10),
                "holm<=0.20": v == "G05/OVR" and hp["G05/OVR"] <= 0.20, "kill:negYears<2": neg_years < 2}
        out_v[v] = {k: x for k, x in r.items() if not k.startswith("_")} | {"gate": gate, "pass": v == "G05/OVR" and all(gate.values()),
                                                                          "negYears": neg_years}
    rep["G05"] = {"variants": out_v, "welchOVRvsINV": welch, "pBlockBoot_OVR": round(float(p_g05), 4),
                  "eventCounts": dict(sorted(defaultdict(int, {c: sum(1 for d in days if not d["warmup"] for e in d["events"] if e["cls"] == c)
                                                             for c in ("OVR", "INV", "MID")}).items()))}
    rep["holm"] = {k: round(float(v), 4) for k, v in hp.items()}
    rep["survivors"] = [v for v, r in out_v.items() if r["pass"]]
    js = os.path.join(a.out, "study2_report_DEV.json")
    with open(js, "w", encoding="utf-8") as f:
        json.dump(rep, f, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"], "holm": rep["holm"], "G05_OVR_M0": out_v["G05/OVR"]["M0"],
                      "G08_reg": rep["G08"]["regression"]}, indent=1, default=float))
    if a.log:
        import research_register as rr  # noqa: E402
        prm = {"protocol": "STUDY2_PROTOKOLL.md", "configs": list(CONFIGS)}
        for v, r in out_v.items():
            rr.log_experiment(f"STUDY2/{v}", "S2-M0", prm, rep["range"][0], rep["range"][1], "development",
                              {"trades": r["M0"].get("trades", 0), "net": r["M0"].get("net"), "pf": r["M0"].get("pf"),
                               "pControl": r["control"]["p"], "pHolm": rep["holm"].get(v), "pass": r["pass"]})
        rr.log_experiment("STUDY2/G08", "S2-REG", prm, rep["range"][0], rep["range"][1], "development",
                          {"trades": rep["G08"]["trading"]["M0"].get("trades", 0), "net": rep["G08"]["trading"]["M0"].get("net"),
                           "t_gamma": rep["G08"]["regression"]["t_gamma"], "pHolm": rep["holm"].get("G08")})
        rr.log_experiment("STUDY2/G01", "S2-COST", prm, rep["range"][0], rep["range"][1], "development",
                          {"blocked": [k for k, x in rep["G01"]["horizons"].items() if x["blocked"]]})
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--start", default=DEV[0]); r.add_argument("--end", default=DEV[1]); r.add_argument("--out", default=OUT)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return cmd_run(a) if a.cmd == "run" else cmd_report(a)


if __name__ == "__main__":
    raise SystemExit(main())
