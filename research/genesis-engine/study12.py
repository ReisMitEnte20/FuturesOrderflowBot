"""GENESIS Studie 12 – Scalping (30 s bis 5 min), tickgenau mit fastexec, nur Markt-Ein-/Ausstiege, nur DEV.

Protokoll (vorab registriert, eingefroren): docs/genesis/STUDY12_PROTOKOLL.md, Literatur: STUDY12_LITERATUR.md
  python study12.py run    [--out DIR]   je Tagesdatei durch den Resource-Guard, Checkpoint je Tag (fortsetzbar)
  python study12.py report [--out DIR] [--log]
Ereignisse nur aus Trades bis zum Entscheidungstrade (Preis, Volumen, Aggressorseite); Fill fruehestens nach 100 ms Latenz.
Nur Forschung: keine Orders, keine Broker, keine Live-Dateien. Kein Bid/Ask, kein Orderbuch.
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
import batch1m as b6  # noqa: E402
import study7 as s7  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
OUT = os.environ.get("FOB_STUDY12_OUT", "A:/FOB-Data/_state/research/study12")
LOCK_NAME = "STUDY12_PROTOKOLL.v2.lock.json"   # v1-Lock bleibt erhalten (Aenderung siehe Protokoll Abschnitt 7)
HYPS = ("X01", "X02", "X03", "X04", "X05", "X06", "X07", "X08")
TITLES = {"X01": "08:30-Nachrichtensprung (Burst + |J|>=12) -> Fortsetzung 5 min",
          "X02": "10:00-Nachrichtensprung (Burst + |J|>=12) -> Fortsetzung 5 min",
          "X03": "Sprung ohne Nachricht (|R30| >= 6x Median) -> Umkehr 5 min",
          "X04": "Stop-Lauf Vortages-RTH-Hoch/-Tief mit Volumen-Burst -> Fortsetzung 3 min",
          "X05": "Stop-Lauf Overnight-Hoch/-Tief mit Volumen-Burst -> Fortsetzung 3 min",
          "X06": "Einzelner Gross-Print (>= max(30, q99.99)) -> Aggressorrichtung 2 min",
          "X07": "Imbalance-Burst 60 s (Vol >= q99, |Imb| >= 0.5, >= 8 Ticks) -> Fortsetzung 2 min",
          "X08": "Mikro-Kaskade 3 s (>= 10 Ticks, >= 80 % einseitig) -> Fortsetzung 60 s"}
HOLD_S = {"X01": 300, "X02": 300, "X03": 300, "X04": 180, "X05": 180, "X06": 120, "X07": 120, "X08": 60}
LAT_MS = 100.0
WARM = 20
MAX_TRADES = 3
PLACEBO_S = (60, 1800)
SEEDS = b6.SEEDS
SLIPS = {"S1": 1, "S2": 2}
SESSION_MIN = 1380
COLS = ["timestamp_utc", "price_ticks", "volume", "side"]


def et(day: str, hh: int, mm: int) -> int:
    return b6.et_ns(day, hh, mm)


# --------------------------------------------------------------------------------------------- Tickansicht
class Ticks:
    def __init__(self, day: str, t, p, v, s):
        self.day = day
        self.t = np.asarray(t, dtype=np.int64); self.p = np.asarray(p, dtype=np.int64)
        self.v = np.asarray(v, dtype=np.int64); self.s = np.asarray(s, dtype=np.int64)
        self.n = len(self.t)
        self.cv = np.concatenate(([0], np.cumsum(self.v)))
        self.cb = np.concatenate(([0], np.cumsum(np.where(self.s > 0, self.v, 0))))

    def before(self, x: int) -> int:
        """Index des letzten Trades mit Zeit < x (-1, wenn keiner)."""
        return int(np.searchsorted(self.t, x, "left")) - 1

    def count(self, a: int, b: int) -> int:
        return int(np.searchsorted(self.t, b, "left") - np.searchsorted(self.t, a, "left"))

    def start_after(self, x: np.ndarray) -> np.ndarray:
        """Je Zeit: erster Index mit t > x (Fensterbeginn fuer (x, t])."""
        return np.searchsorted(self.t, x, "right")


def _onsets(cond: np.ndarray) -> np.ndarray:
    prev = np.concatenate(([False], cond[:-1]))
    return np.flatnonzero(cond & ~prev)


def _win(T: Ticks, a: int, b: int) -> np.ndarray:
    return (T.t >= a) & (T.t < b)


# --------------------------------------------------------------------------------------------- Ereignisse
def ev_news(T: Ticks, hh: int, mm: int, hold: int) -> list[dict]:
    A = et(T.day, hh, mm); B = A + MIN_NS
    i0, i1 = T.before(A), T.before(B)
    if i0 < 0 or i1 <= i0:
        return []
    base = T.count(A - 10 * MIN_NS, A) / 10.0
    if base <= 0 or T.count(A, B) < 4 * base:
        return []
    J = int(T.p[i1] - T.p[i0])
    if abs(J) < 12:
        return []
    return [{"i": i1, "side": 1 if J > 0 else -1, "dist": int(min(80, max(12, abs(J)))), "hold": hold}]


def ev_nonews_jump(T: Ticks, M30: float | None) -> list[dict]:
    if not M30 or T.n == 0:
        return []
    d = T.day
    w = _win(T, et(d, 10, 15), et(d, 15, 30)) & ~_win(T, et(d, 14, 0), et(d, 14, 30))
    j = np.searchsorted(T.t, T.t - 30 * NS, "right") - 1
    ok = j >= 0
    R = np.where(ok, T.p - T.p[np.maximum(j, 0)], 0)
    cond = w & ok & (np.abs(R) >= 6.0 * M30)
    return [{"i": int(i), "side": -1 if R[i] > 0 else 1, "dist": int(min(80, max(12, abs(int(R[i]))))), "hold": HOLD_S["X03"]}
            for i in _onsets(cond)]


def _burst(T: Ticks, j: int) -> bool:
    tj = int(T.t[j])
    v30 = T.cv[j + 1] - T.cv[int(np.searchsorted(T.t, tj - 30 * NS, "right"))]
    vb = (T.cv[int(np.searchsorted(T.t, tj - 30 * NS, "right"))] - T.cv[int(np.searchsorted(T.t, tj - 600 * NS, "right"))]) / 19.0
    return vb > 0 and v30 >= 3.0 * vb


def ev_level_break(T: Ticks, hi: int | None, lo: int | None, a: int, b: int, hold: int) -> list[dict]:
    """Erster RTH-Bruch von hi + 2 bzw. lo - 2; nur wenn dieser erste Bruch im Fenster [a, b) liegt und ein Volumen-Burst vorliegt."""
    if hi is None or lo is None or T.n == 0:
        return []
    d = T.day; rth = _win(T, et(d, 9, 30), et(d, 16, 0)); out = []
    for side, cond in ((1, T.p >= hi + 2), (-1, T.p <= lo - 2)):
        idx = np.flatnonzero(rth & cond)
        if not len(idx):
            continue
        j = int(idx[0])
        if a <= T.t[j] < b and _burst(T, j):
            out.append({"i": j, "side": side, "dist": 12, "hold": hold})
    return sorted(out, key=lambda x: x["i"])


def ev_large_print(T: Ticks, q: float | None) -> list[dict]:
    if not q or T.n == 0:
        return []
    thr = max(30.0, q); d = T.day
    idx = np.flatnonzero(_win(T, et(d, 9, 45), et(d, 15, 30)) & (T.v >= thr))
    return [{"i": int(i), "side": int(T.s[i]), "dist": 12, "hold": HOLD_S["X06"]} for i in idx if T.s[i] != 0]


def ev_imbalance(T: Ticks, qv: float | None) -> list[dict]:
    if not qv or T.n == 0:
        return []
    d = T.day; ar = np.arange(T.n)
    st = T.start_after(T.t - 60 * NS)
    V = T.cv[ar + 1] - T.cv[st]; B = T.cb[ar + 1] - T.cb[st]
    imb = np.where(V > 0, (2 * B - V) / np.maximum(V, 1), 0.0)
    dp = np.where(st > 0, T.p - T.p[np.maximum(st - 1, 0)], 0)
    cond = _win(T, et(d, 9, 45), et(d, 15, 30)) & (st > 0) & (V >= qv) & (np.abs(imb) >= 0.5) & (np.sign(imb) * dp >= 8)
    return [{"i": int(i), "side": 1 if imb[i] > 0 else -1, "dist": 12, "hold": HOLD_S["X07"]} for i in _onsets(cond)]


def ev_cascade(T: Ticks) -> list[dict]:
    if T.n == 0:
        return []
    d = T.day; ar = np.arange(T.n)
    st = T.start_after(T.t - 3 * NS)
    V = T.cv[ar + 1] - T.cv[st]; B = T.cb[ar + 1] - T.cb[st]
    dp = np.where(st > 0, T.p - T.p[np.maximum(st - 1, 0)], 0)
    sh = np.where(V > 0, B / np.maximum(V, 1), 0.5)
    cond = _win(T, et(d, 9, 35), et(d, 15, 30)) & (st > 0) & (np.abs(dp) >= 10) & (((dp > 0) & (sh >= 0.8)) | ((dp < 0) & (sh <= 0.2)))
    return [{"i": int(i), "side": 1 if dp[i] > 0 else -1, "dist": 10, "hold": HOLD_S["X08"]} for i in _onsets(cond)]


def candidates(T: Ticks, ctx: dict) -> dict:
    d = T.day
    on = _win(T, 0, et(d, 9, 30))
    onh = int(T.p[on].max()) if on.any() else None; onl = int(T.p[on].min()) if on.any() else None
    return {"X01": ev_news(T, 8, 30, HOLD_S["X01"]), "X02": ev_news(T, 10, 0, HOLD_S["X02"]),
            "X03": ev_nonews_jump(T, ctx.get("M30")),
            "X04": ev_level_break(T, ctx.get("pdh"), ctx.get("pdl"), et(d, 9, 45), et(d, 15, 30), HOLD_S["X04"]),
            "X05": ev_level_break(T, onh, onl, et(d, 9, 35), et(d, 11, 30), HOLD_S["X05"]),
            "X06": ev_large_print(T, ctx.get("Q9999")), "X07": ev_imbalance(T, ctx.get("QV60")), "X08": ev_cascade(T)}


# --------------------------------------------------------------------------------------------- Historie
def day_update(T: Ticks) -> dict:
    """Tageswerte fuer FOLGETAGE: Median |R30| (30-s-Raster RTH), q99.99 Tradegroesse RTH, q99 60-s-Volumen RTH, RTH-Hoch/-Tief."""
    d = T.day; A, B = et(d, 9, 30), min(et(d, 16, 0), b6.session_end_ns(d))
    rth = _win(T, A, B); u = {"day": d}
    if rth.sum() < 100:
        return u
    g = np.arange(A + 30 * NS, B + 1, 30 * NS)
    k = np.searchsorted(T.t, g, "left") - 1; ok = k >= 0
    px = np.where(ok, T.p[np.maximum(k, 0)], np.nan)
    u["M30"] = float(np.nanmedian(np.abs(np.diff(px)))) if ok.sum() > 2 else None
    u["Q9999"] = float(np.quantile(T.v[rth], 0.9999))
    g60 = np.arange(A, B + 1, 60 * NS); c = np.searchsorted(T.t, g60, "left")
    u["QV60"] = float(np.quantile(np.diff(T.cv[c]), 0.99))
    u["hi"] = int(T.p[rth].max()); u["lo"] = int(T.p[rth].min())
    return u


class Hist12:
    def __init__(self):
        self.roll = deque(maxlen=WARM); self.last = None

    def ctx(self, day: str) -> dict:
        c = {}
        if len(self.roll) >= WARM:
            for k in ("M30", "Q9999", "QV60"):
                vals = [u[k] for u in self.roll if u.get(k) is not None]
                c[k] = float(np.mean(vals)) if len(vals) == WARM else None
        if self.last and self.last.get("hi") is not None and self.last["day"] == s7.prev_trading_day(day):
            c["pdh"], c["pdl"] = self.last["hi"], self.last["lo"]
        return c

    def add(self, u: dict) -> None:
        if u.get("M30") is not None:
            self.roll.append(u)
        self.last = u


# --------------------------------------------------------------------------------------------- Ausfuehrung
_RISK = {"maxOpenPositions": 1, "maxContracts": 1, "maxRiskPerTradeUsd": 1e9, "dailyLossLimitUsd": 1e9,
         "blockIfRiskExceedsDailyRoom": False}


def execute(T: Ticks, cands: list[dict], slip: int, tv: float, fee: float, flat: int, tag: str = "S12") -> list[dict]:
    import fastexec as fx
    import tickengine as te
    from risk import RiskManager
    if not cands or T.n == 0:
        return []
    sigs = [(c["i"], te.Signal(c["side"], te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=int(c["dist"])), te.TargetSpec(), contracts=1,
                                max_hold_ms=int(c["hold"]) * 1000, tag=tag)) for c in sorted(cands, key=lambda x: x["i"]) if c["i"] >= 0]
    cfg = te.EngineConfig(scale=4, tick_value=tv, fees_per_side=fee, slippage_ticks=slip, latency_ms=LAT_MS, min_contracts=1,
                          max_contracts=1, flat_ts=int(flat))
    # v2 (nur Laufzeit): wachsende Praefixe der Signalliste, bis MAX_TRADES Trades vorliegen. fastexec verarbeitet Signale streng
    # sequenziell; die ersten Trades eines Praefixes sind daher identisch mit den ersten Trades der vollen Liste.
    m = 32
    while True:
        trs = fx.run_signals(T.day, T.p, T.t, sigs[:m], RiskManager(_RISK, tv), cfg, tag)
        if len(trs) >= MAX_TRADES or m >= len(sigs):
            break
        m *= 4
    out = []; by_i = {c["i"]: c for c in cands}
    for x in trs[:MAX_TRADES]:
        out.append({"T": int(x.signal_ts), "i": int(x.signal_idx), "side": int(x.side), "entry_ts": int(x.entry_ts), "exit_ts": int(x.exit_ts),
                    "fill": int(x.entry_px), "px": int(x.exit_px), "reason": x.reason, "gross": int(x.gross_ticks), "net": float(x.net_usd),
                    "fees": float(x.fees_usd), "dist": int(by_i[x.signal_idx]["dist"]),
                    "hold": int(by_i[x.signal_idx]["hold"])})
    return out


def controls(T: Ticks, h: str, trades: list[dict], tv: float, fee: float, flat: int) -> dict:
    """Zufallsrichtung (gleicher Entscheidungstrade) und KAUSALES Timing-Placebo (gleiche Seite, Entscheidung 60..1800 s NACH dem Ereignis)."""
    dirn, tim = {}, {}
    for seed in SEEDS:
        rng = np.random.default_rng([seed, int(T.day.replace("-", "")), 1200 + HYPS.index(h)])
        sd = st = 0.0
        for tr in trades:
            c = {"i": tr["i"], "side": int(rng.choice((-1, 1))), "dist": tr["dist"], "hold": tr["hold"]}
            r = execute(T, [c], 1, tv, fee, flat, "DIR"); sd += r[0]["net"] if r else 0.0
            T2 = tr["T"] + int(rng.integers(PLACEBO_S[0], PLACEBO_S[1] + 1)) * NS
            c2 = {"i": T.before(T2 + 1), "side": tr["side"], "dist": tr["dist"], "hold": tr["hold"]}
            r2 = execute(T, [c2], 1, tv, fee, flat, "TIME") if T2 < flat else []
            st += r2[0]["net"] if r2 else 0.0
        dirn[seed] = round(sd, 2); tim[seed] = round(st, 2)
    return {"dir": dirn, "time": tim}


def session_grid(T: Ticks, s0: int, flat: int) -> np.ndarray:
    g = s0 + np.arange(SESSION_MIN, dtype=np.int64) * MIN_NS
    k = np.searchsorted(T.t, g, "left"); out = np.full(SESSION_MIN, np.nan)
    ok = (k < T.n) & (g < flat + MIN_NS)
    out[ok] = T.p[k[ok]].astype(float)
    return out


def run_day(T: Ticks, hist: Hist12, trade: bool, tv: float, fee: float) -> tuple[dict, dict]:
    d = T.day; flat = b6.flat_ns(d); s0 = bars1m.session_start_ns(d)
    res = {"day": d, "warmup": not trade, "grid": session_grid(T, s0, flat), "s0": int(s0), "flat": int(flat)}
    if trade:
        C = candidates(T, hist.ctx(d)); res["nCand"] = {h: len(c) for h, c in C.items()}; res["hyp"] = {}
        for h in HYPS:
            r = {name: execute(T, C[h], slip, tv, fee, flat, h) for name, slip in SLIPS.items()}
            r["CTRL"] = controls(T, h, r["S1"], tv, fee, flat)
            res["hyp"][h] = r
    return res, day_update(T)


def cmd_run(a) -> int:
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(DEV[0], DEV[1], "development")
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 12 nicht eingefroren oder geaendert: {v}")
    os.makedirs(os.path.join(a.out, "days"), exist_ok=True)
    tv, fee = b6._cost()
    days = b6.cache_days(DEV[0], DEV[1]); hist = Hist12()
    with rgd.ResearchGuard("study12", "GENESIS Studie 12 Scalping (Ticks)") as g:
        for k, day in enumerate(days):
            pth = os.path.join(a.out, "days", f"{day}.pkl")
            if os.path.exists(pth):
                with open(pth, "rb") as fh:
                    hist.add(pickle.load(fh)["upd"])
                continue
            g.check(); t0 = time.time()
            tb = g.read_day(bars1m.src_path(day), COLS)
            T = Ticks(day, tb.column("timestamp_utc").cast("int64").to_numpy(), tb.column("price_ticks").to_numpy(),
                      tb.column("volume").to_numpy(), tb.column("side").to_numpy())
            del tb
            res, upd = run_day(T, hist, k >= WARM, tv, fee)
            res["idx"] = k; res["upd"] = upd
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
            hist.add(upd); del T
            if k % 25 == 0:
                print(f"{day} {k + 1}/{len(days)} {time.time() - t0:.2f}s", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Auswertung
def baseline(grids: np.ndarray, tm: int, xm: int, slip: int, tv: float, fee: float) -> float:
    if not (0 <= tm < SESSION_MIN and 0 <= xm < SESSION_MIN) or xm <= tm:
        return float("nan")
    dd = grids[:, xm] - grids[:, tm]; dd = dd[~np.isnan(dd)]
    return float(np.mean((dd - 2 * slip) * tv - 2 * fee)) if len(dd) else float("nan")


def _locked_append(records: list[tuple]) -> int:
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
        os.write(fd, f"study12 {os.getpid()}".encode())
        n = len(rr._read_log(rr.LOG))
        for args in records:
            rr.log_experiment(*args)
        return n
    finally:
        os.close(fd); os.remove(lock)


def cmd_report(a) -> int:
    import pulse_p1 as p1
    import research_register as rr
    tv, fee = b6._cost()
    days = b6.load_days(a.out); td = [d for d in days if not d["warmup"]]
    grids = np.vstack([d["grid"] for d in td])
    rep = {"study": "GENESIS Studie 12 (Scalping, tickgenau)", "protocol": "docs/genesis/STUDY12_PROTOKOLL.md", "days": len(days),
           "tradedDays": len(td), "range": [days[0]["day"], days[-1]["day"]], "C_RT_ticks": round(2 * SLIPS["S1"] + 2 * fee / tv, 3)}
    H, pboot, srs = {}, {}, {}
    for h in HYPS:
        r = {}
        for name in SLIPS:
            recs = [(d["day"], t) for d in td for t in d["hyp"][h][name]]
            r[name] = b6.metrics([t for _, t in recs])
            if name != "S1":
                continue
            dn = np.array([sum(t["net"] for t in d["hyp"][h]["S1"]) for d in td], dtype=float)
            r["_dn"] = dn; r["dayMetrics"] = p1.day_metrics(dn)
            r["byYear"] = {y: b6.metrics([t for dd, t in recs if dd[:4] == y]) for y in ("2021", "2022", "2023", "2024")}
            r["bySide"] = {s: b6.metrics([t for _, t in recs if t["side"] == sv]) for s, sv in (("long", 1), ("short", -1))}
            r["exitReasons"] = {k: sum(1 for _, t in recs if t["reason"] == k) for k in sorted({t["reason"] for _, t in recs})}
            r["candidates"] = int(sum(d["nCand"][h] for d in td))
            r["tradesPerDay"] = round(len(recs) / max(1, len(td)), 3)
            r["maxTradesPerDay"] = int(max((len(d["hyp"][h]["S1"]) for d in td), default=0))
            gross_usd = sum(t["gross"] * tv for _, t in recs); fees = sum(t["fees"] for _, t in recs)
            r["fees"] = {"feesUsd": round(fees, 2), "grossUsd": round(gross_usd, 2),
                         "feeShareOfAbsGross": round(fees / abs(gross_usd), 4) if gross_usd else None,
                         "meanAbsGrossTicks": round(float(np.mean([abs(t["gross"]) for _, t in recs])), 2) if recs else None}
            ex_day = np.zeros(len(td)); ex_tot = 0.0; nb = 0
            for i, d in enumerate(td):
                for t in d["hyp"][h]["S1"]:
                    tm = int((t["T"] - d["s0"]) // MIN_NS); xm = tm + int(math.ceil(t["hold"] / 60))
                    bl = baseline(grids, tm, xm, 1, tv, fee)
                    if not math.isnan(bl):
                        ex_day[i] += t["net"] - bl; ex_tot += t["net"] - bl; nb += 1
            r["beta"] = {"excessNet": round(ex_tot, 2), "trades": nb, "pBoot": round(float(p1.block_boot_p(ex_day)), 4) if nb else float("nan")}
            sh = np.array([t["net"] for _, t in recs if t["side"] < 0])
            r["symmetry"] = {"shortTrades": int(len(sh)), "shortNet": round(float(sh.sum()), 2), "pShortNegative": round(s7.side_negative_p(sh), 4)}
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
    n_logged = len({(x["strategy"], x["configId"]) for x in log if not x["strategy"].startswith("STUDY12/")})
    n_known = n_logged + len(HYPS); n_cons = n_known + 12 + 18
    for h, r in H.items():
        s1 = r["S1"]; neg = sum(1 for y in r["byYear"].values() if y.get("trades", 0) and y.get("net", 0) < 0); sy = r["symmetry"]
        gate = {"trades>=200": s1.get("trades", 0) >= 200, "pf>=1.10": (s1.get("pf") or 0) >= 1.10,
                "expectancy>0": (s1.get("expectancy") or 0) > 0, "netS2>0": (r["S2"].get("net") or 0) > 0,
                "pDir<0.10": r["control"]["pDir"] < 0.10, "holm<=0.20": not math.isnan(hp[h]) and hp[h] <= 0.20, "kill:negYears<2": neg < 2,
                "beta:excess>0&p<0.10": r["beta"]["excessNet"] > 0 and not math.isnan(r["beta"]["pBoot"]) and r["beta"]["pBoot"] < 0.10,
                "symmetry:shortNotSigNeg": math.isnan(sy["pShortNegative"]) or not (sy["shortNet"] < 0 and sy["pShortNegative"] < 0.10),
                "timing:pTime<0.10(kausal)": r["control"]["pTime"] < 0.10, "maxTradesPerDay<=3": r["maxTradesPerDay"] <= 3}
        r.update({"gate": gate, "pass": all(gate.values()), "negYears": neg, "pBoot": round(float(pboot[h]), 4), "pHolm": round(float(hp[h]), 4),
                  "daySharpe": round(srs[h], 4) if not math.isnan(srs[h]) else None,
                  "dsr": {str(N): round(b6.deflated_sharpe(r["_dn"], list(srs.values()), N), 4) for N in (n_known, n_cons)}})
    rep["hypotheses"] = {h: {"title": TITLES[h]} | {k: v for k, v in r.items() if not k.startswith("_")} for h, r in H.items()}
    rep["multipleTesting"] = {"batch": len(HYPS), "loggedBefore": n_logged, "NKnown": n_known, "NConservative": n_cons,
                              "note": "NConservative = NKnown + 12 (parallele Studien, Umfang unbekannt) + 18 (Vorauswahl Studie 5)"}
    rep["survivors"] = [h for h, r in H.items() if r["pass"]]
    with open(os.path.join(a.out, "study12_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"], "N": rep["multipleTesting"]}, indent=1, default=float))
    if a.log:
        prm = {"protocol": "STUDY12_PROTOKOLL.md", "engine": "fastexec tickgenau, Markt, Latenz 100 ms", "slip": "S1 primaer, S2 Gate"}
        n = _locked_append([(f"STUDY12/{h}", "S12-M0", prm, rep["range"][0], rep["range"][1], "development",
                             {"trades": r["S1"].get("trades", 0), "net": r["S1"].get("net"), "pf": r["S1"].get("pf"), "pDir": r["control"]["pDir"],
                              "pTime": r["control"]["pTime"], "betaExcess": r["beta"]["excessNet"], "pHolm": r["pHolm"], "pass": r["pass"]})
                            for h, r in H.items()])
        print(f"log: {n} -> {n + len(H)}")
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--out", default=OUT)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    raise SystemExit(main())
