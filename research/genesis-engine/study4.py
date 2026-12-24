"""GENESIS Studie 4: G06 Support/Resistance mit Gedaechtnis, Limit-Einstieg mit konservativem Trade-Through-Fill.

Protokoll (vorab registriert): docs/genesis/STUDY4_PROTOKOLL.md
  python study4.py run    [--start 2021-01-01 --end 2024-06-30] [--out DIR]
  python study4.py report [--out DIR] [--log]
Nur Forschung: keine Orders, keine Broker, keine Live-Dateien. Kein Bid/Ask/Queue: Fill nur, wenn ein Trade strikt durch das Limit druckt.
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
SIGMA = 60
PLACEBO_K = 8
APPROACH = 6                  # Annaeherung: Preis innerhalb 6 Ticks vom Limitpreis -> adv >= -(APPROACH+1)
VALID_MS = 120_000
STOP_BEYOND = 6
TARGET = 14
BOUNCE = TARGET + 2           # Abprall: fav >= 16 (Zielpreis E-14 mit Trade-Through)
UNRESOLVED_NS = 900 * NS
HOLD_MS = 900_000
LAST_ENTRY_MIN, FLAT_MIN = 16, 1
WARMUP_DAYS = 40
DEV = s2.DEV
OUT = os.environ.get("FOB_STUDY4_OUT", "A:/FOB-Data/_state/research/study4")
CONFIGS = s2.CONFIGS
SEEDS = s2.SEEDS
RISK = s2.RISK
VARIANTS = ("G06/LIM", "G06/PLC", "G06/MKT")


# --------------------------------------------------------------------------------------------- 1-s-Balken, Swings
def sec_bars(p, t, start: int) -> dict:
    sec = (t - start) // NS
    st = np.flatnonzero(np.r_[True, np.diff(sec) != 0]) if len(t) else np.zeros(0, np.int64)
    en = np.r_[st[1:], len(t)].astype(np.int64)
    if not len(t):
        z = np.zeros(0, np.int64)
        return {"s": z, "hi": z, "lo": z, "last": z, "end_i": z}
    return {"s": sec[st].astype(np.int64), "hi": np.maximum.reduceat(p, st).astype(np.int64),
            "lo": np.minimum.reduceat(p, st).astype(np.int64), "last": p[en - 1].astype(np.int64), "end_i": en}


def swings(bars: dict, nsec: int) -> list[tuple[int, int, int]]:
    """Bestaetigte Swings: Liste (Bestaetigungssekunde c = u+60, Preis, Seite: -1 Widerstand / +1 Unterstuetzung), sortiert."""
    out = []
    if not len(bars["s"]):
        return out
    for side, vals, fill in ((-1, bars["hi"].astype(float), -np.inf), (1, -bars["lo"].astype(float), -np.inf)):
        H = np.full(nsec, fill); H[bars["s"]] = vals
        Hp = np.concatenate([np.full(SIGMA, fill), H, np.full(SIGMA, fill)])
        lm = np.lib.stride_tricks.sliding_window_view(Hp, SIGMA).max(axis=1)
        left = lm[0:nsec]; right = lm[SIGMA + 1:SIGMA + 1 + nsec]
        u = np.flatnonzero(np.isfinite(H) & (H >= left) & (H > right) & (np.arange(nsec) + SIGMA < nsec))
        for k in u:
            out.append((int(k + SIGMA), int(H[k]) if side < 0 else int(-H[k]), side))
    out.sort()
    return out


def placebo_sign(dayint: int, u: int, side: int) -> int:
    return 1 if ((dayint * 31 + u * 7919 + (side + 1) * 104729) % 2) else -1


# --------------------------------------------------------------------------------------------- Niveau-Buch
class Book:
    """Niveaus mit Gedaechtniszaehler. Zustand 0 = frei, 1 = Beruehrung offen."""

    def __init__(self, placebo: bool):
        self.placebo = placebo
        self.L = np.zeros(0, np.int64); self.side = np.zeros(0, np.int64); self.b = np.zeros(0, np.int64)
        self.state = np.zeros(0, np.int64); self.away = np.zeros(0, bool); self.t_touch = np.zeros(0, np.int64)
        self.born = np.zeros(0, np.int64)
        self.stats = defaultdict(int)          # (min(b,3), Ergebnis) -> Anzahl

    def _keep(self, m):
        for k in ("L", "side", "b", "state", "away", "t_touch", "born"):
            setattr(self, k, getattr(self, k)[m])

    def new_day(self, day_idx: int) -> None:
        self._keep(self.born >= day_idx - 1)          # laufende + vorherige Sitzung

    def add(self, L: int, side: int, day_idx: int) -> None:
        if np.any((self.L == L) & (self.side == side)):
            return
        self.L = np.r_[self.L, L]; self.side = np.r_[self.side, side]; self.b = np.r_[self.b, 0]
        self.state = np.r_[self.state, 0]; self.away = np.r_[self.away, False]; self.t_touch = np.r_[self.t_touch, 0]
        self.born = np.r_[self.born, day_idx]

    def step(self, hi: int, lo: int, now_ns: int) -> list[tuple[int, int, int]]:
        """Ein 1-s-Balken. Liefert Annaeherungen scharfer Niveaus: (L, Seite, b)."""
        if not len(self.L):
            return []
        L, side = self.L, self.side
        adv = np.where(side < 0, hi - L, L - lo)
        fav = np.where(side < 0, L - lo, hi - L)
        brk = adv >= STOP_BEYOND
        bnc = fav >= BOUNCE
        arm = (self.state == 0) & (self.b >= 1) & self.away & (adv >= -(APPROACH + 1)) & ~brk
        hits = [(int(L[k]), int(side[k]), int(self.b[k])) for k in np.flatnonzero(arm)]
        tch = self.state == 1
        # Durchbruch (offene Beruehrung oder Beruehrung+Durchbruch in derselben Sekunde)
        for k in np.flatnonzero(brk & (tch | (adv >= 0))):
            self.stats[(min(int(self.b[k]), 3), "break")] += 1
        res_b = tch & ~brk & bnc
        for k in np.flatnonzero(res_b):
            self.stats[(min(int(self.b[k]), 3), "bounce")] += 1
        self.b = self.b + res_b
        self.state = np.where(res_b, 0, self.state)
        tout = tch & ~res_b & ~brk & (now_ns - self.t_touch > UNRESOLVED_NS)
        self.state = np.where(tout, 0, self.state)
        newt = (self.state == 0) & ~res_b & ~tout & (adv >= 0) & ~brk
        self.state = np.where(newt, 1, self.state)
        self.t_touch = np.where(newt, now_ns, self.t_touch)
        self.away = (self.away | bnc) & ~arm
        if brk.any():
            self._keep(~brk)
        return hits


def day_orders(day: str, p, t, books: tuple[Book, Book], day_idx: int) -> tuple[list[dict], list[dict]]:
    """Limit-Auftraege (echt, Platzebo). Entscheidung am ersten Trade >= Ende der Annaeherungssekunde."""
    start, end = s2.session_bounds(day)
    sel = (t >= start) & (t < end)
    p, t = p[sel], t[sel]
    nsec = int((end - start) // NS)
    bars = sec_bars(p, t, start)
    sw = swings(bars, nsec)
    dayint = int(day.replace("-", ""))
    for bk in books:
        bk.new_day(day_idx)
    out = ([], [])
    q = 0; last_px = None
    for k in range(len(bars["s"])):
        s = int(bars["s"][k])
        while q < len(sw) and sw[q][0] < s:
            c, L, side = sw[q]; q += 1
            books[0].add(L, side, day_idx)
            if last_px is not None:
                Lp = L + placebo_sign(dayint, c, side) * PLACEBO_K
                if Lp != last_px:
                    books[1].add(Lp, -1 if Lp > last_px else 1, day_idx)
        now = start + (s + 1) * NS
        i = int(bars["end_i"][k])                       # erster Trade nach dem Ende der Sekunde
        for bi, bk in enumerate(books):
            for L, side, b in bk.step(int(bars["hi"][k]), int(bars["lo"][k]), now):
                if i < len(t):
                    E = L + side
                    out[bi].append({"i": i, "side": side, "L": L, "E": E, "stop": L - side * STOP_BEYOND,
                                    "tgt": E + side * TARGET, "b": b})
        last_px = int(bars["last"][k])
    if sel.all():
        return out
    idx = np.flatnonzero(sel)                          # Indizes auf das Original zurueckrechnen
    for lst in out:
        for o in lst:
            o["i"] = int(idx[o["i"]])
    return out


# --------------------------------------------------------------------------------------------- Ausfuehrung
def exit_path(p, t, f: int, fill: int, side: int, stop: int, target: int | None, exit_by: int | None, flat: int | None,
              slip: int, include_f: bool) -> tuple[int, int, str, int, int]:
    """Ausstieg nach fastexec-Regeln (ohne BE/Trailing). include_f: Fill-Trade zaehlt fuer den Stop (Limit-Einstieg)."""
    n = len(p)
    hi_idx = n if exit_by is None else min(n, int(np.searchsorted(t, exit_by, "left")) + 1)
    s0 = f if include_f else f + 1
    seg = p[s0:hi_idx].astype(np.int64); tsg = t[s0:hi_idx]
    if not len(seg):
        return n - 1, int(p[n - 1]) - side * slip, "session_end", 0, 0
    fav = side * (seg - fill)
    cm = np.maximum.accumulate(np.maximum(fav, 0)); cn = np.minimum.accumulate(np.minimum(fav, 0))
    hits = {}
    if flat is not None:
        k = np.flatnonzero(tsg >= flat)
        if len(k): hits["flat_time"] = int(k[0])
    ks = np.flatnonzero(seg <= stop) if side > 0 else np.flatnonzero(seg >= stop)
    if len(ks): hits["stop"] = int(ks[0])
    if target is not None:
        kt = np.flatnonzero(seg >= target + 1) if side > 0 else np.flatnonzero(seg <= target - 1)
        if include_f:
            kt = kt[(s0 + kt) > f]
        if len(kt): hits["target"] = int(kt[0])
    if exit_by is not None:
        ke = np.flatnonzero(tsg >= exit_by)
        if len(ke): hits["time_exit"] = int(ke[0])
    if not hits:
        j = n - 1
        return j, int(p[j]) - side * slip, "session_end", int(cm[-1]), int(cn[-1])
    kmin = min(hits.values())
    for why in ("flat_time", "stop", "target", "time_exit"):
        if hits.get(why) == kmin:
            break
    j = s0 + kmin; pj = int(p[j])
    if why == "flat_time":
        mfe = int(cm[kmin - 1]) if kmin > 0 else 0; mae = int(cn[kmin - 1]) if kmin > 0 else 0
        return j, pj - side * slip, why, mfe, mae
    mfe, mae = int(cm[kmin]), int(cn[kmin])
    if why == "stop":
        px = (min(pj, stop) - slip) if side > 0 else (max(pj, stop) + slip)
    elif why == "target":
        px = target
    else:
        px = pj - side * slip
    return j, int(px), why, mfe, mae


def _seg(ts: int, rth: tuple[int, int]) -> str:
    return "RTH" if rth[0] <= ts < rth[1] else "NIGHT"


def run_limit(p, t, orders: list[dict], cost, slip: int, lat_ms: float, le: int | None, fl: int | None, rth) -> tuple[list, dict, list]:
    """Limit-Auftraege nacheinander (eine Position ODER ein ruhender Auftrag). Rueckgabe: Datensaetze, Statistik, Fills (i, f, E, side)."""
    n = len(p); lat = int(round(lat_ms * 1_000_000)); tv = cost.tick_value; fees = 2 * cost.fees_per_side
    recs, fills = [], []; st = {"orders": 0, "placed": 0, "filled": 0, "expired": 0}
    free_from = 0
    for o in sorted(orders, key=lambda x: x["i"]):
        st["orders"] += 1
        i = o["i"]
        if i < free_from or i >= n or (le is not None and t[i] >= le):
            continue
        st["placed"] += 1
        ta = int(t[i]) + lat
        a = max(i + 1, int(np.searchsorted(t, ta, "left")))
        b = int(np.searchsorted(t, ta + VALID_MS * 1_000_000, "left"))
        if fl is not None:
            b = min(b, int(np.searchsorted(t, fl, "left")))
        side, E = o["side"], o["E"]
        seg = p[a:b] if b > a else p[0:0]
        hit = np.flatnonzero(seg >= E + 1) if side < 0 else np.flatnonzero(seg <= E - 1)
        if not len(hit):
            st["expired"] += 1; free_from = max(b, i + 1); continue
        f = a + int(hit[0]); st["filled"] += 1
        j, px, why, mfe, mae = exit_path(p, t, f, E, side, o["stop"], o["tgt"], int(t[f]) + HOLD_MS * 1_000_000, fl, slip, True)
        gross = (px - E) * side; net = gross * tv - fees; risk_ = abs(E - o["stop"]) * tv
        recs.append((i, int(t[i]), _seg(int(t[i]), rth), side, 1, int(t[f]), int(t[j]), why, round(net, 2), int(gross),
                     round(fees, 2), mfe, mae, round(risk_, 2), round(risk_, 2), False, abs(E - o["stop"])))
        fills.append((i, f, E, side, o["stop"]))
        free_from = j
    return recs, st, fills


def run_forced(p, t, fills: list[tuple], sides: list[int], cost, slip: int, fl: int | None) -> float:
    """Kontrolle: gleiche Fill-Zeitpunkte/-preise, vorgegebene Seiten, Stop 7 / Ziel 14 Ticks vom Fill."""
    tv = cost.tick_value; fees = 2 * cost.fees_per_side; tot = 0.0
    d = STOP_BEYOND + 1
    for (i, f, E, _, _), s_ in zip(fills, sides):
        j, px, why, *_ = exit_path(p, t, f, E, s_, E - s_ * d, E + s_ * TARGET, int(t[f]) + HOLD_MS * 1_000_000, fl, slip, True)
        tot += (px - E) * s_ * tv - fees
    return round(tot, 2)


def mkt_signal(e: tuple) -> te.Signal:
    i, f, E, side, stop = e
    return te.Signal(side, te.StopSpec("STRUCTURAL_ABSOLUTE", price=int(stop)), te.TargetSpec("FIXED_TICKS", ticks=TARGET),
                     contracts=1, max_hold_ms=HOLD_MS, tag="G06MKT")


def run_day(day, p, t, orders_real, orders_plc, cost) -> dict:
    start, end = s2.session_bounds(day)
    le, fl = end - LAST_ENTRY_MIN * MIN_NS, end - FLAT_MIN * MIN_NS
    rth = (s2.et_time_ns(day, 9, 30), s2.et_time_ns(day, 16, 0))
    out = {}
    for var, orders in (("G06/LIM", orders_real), ("G06/PLC", orders_plc)):
        res, stats = {}, {}
        for name, (slip, lat) in CONFIGS.items():
            recs, st, fills = run_limit(p, t, orders, cost, slip, lat, le, fl, rth)
            res[name] = recs; stats[name] = st
            if name == "M0":
                res["_fills"] = fills
        if var == "G06/LIM":
            ctrl = {}
            for seed in SEEDS:
                rng = np.random.default_rng([seed, int(day.replace("-", "")), 4])
                sides = [int(rng.choice((-1, 1))) for _ in res["_fills"]]
                ctrl[seed] = run_forced(p, t, res["_fills"], sides, cost, 1, fl)
            res["CTRL"] = ctrl
        res["stats"] = stats; out[var] = res
    # Ausfuehrungs-Sensitivitaet: dieselben Ereignisse (gefuellte LIM-Auftraege, M0), Markt-Einstieg am Durchdruck-Trade
    ev = sorted({e[1]: e for e in out["G06/LIM"]["_fills"]}.values(), key=lambda e: e[1])
    sigs = [(e[1], mkt_signal(e)) for e in ev]
    res = {}
    for name, (slip, lat) in CONFIGS.items():
        trs = fx.run_signals(day, p, t, sigs, RiskManager(RISK, cost.tick_value), s2._cfg(cost, slip, lat, le, fl), "G06MKT")
        res[name] = [s2._rec(x, rth) for x in trs]
    out["G06/MKT"] = res
    for var in ("G06/LIM", "G06/PLC"):
        out[var].pop("_fills", None)
    return out


# --------------------------------------------------------------------------------------------- Lauf
def cmd_run(a) -> int:
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(a.start, a.end, "development")
    out = a.out; os.makedirs(os.path.join(out, "days"), exist_ok=True)
    cost = p1._cost(); days = p1.trading_days(a.start, a.end)
    good = [d for d in days if (p1.manifest(d) or {}).get("status") in p1.GOOD]
    books = (Book(False), Book(True))
    with rgd.ResearchGuard("study4", f"GENESIS Studie 4 {a.start}..{a.end}") as g:
        for k, day in enumerate(good):
            t0 = time.time(); d = p1._read(g, day)
            if d is None:
                continue
            p, v, s, t = d
            path = os.path.join(out, "days", f"{day}.pkl")
            before = [dict(bk.stats) for bk in books]
            o_real, o_plc = day_orders(day, p, t, books, k)
            trade = k >= WARMUP_DAYS
            if not os.path.exists(path):
                res = {"day": day, "idx": k, "warmup": not trade, "nOrders": (len(o_real), len(o_plc)),
                       "bounce": [{f"{kk[0]}|{kk[1]}": bk.stats[kk] - before[bi].get(kk, 0) for kk in bk.stats}
                                  for bi, bk in enumerate(books)]}
                if trade:
                    res["s4"] = run_day(day, p, t, o_real, o_plc, cost)
                with open(path + ".tmp", "wb") as fh:
                    pickle.dump(res, fh)
                os.replace(path + ".tmp", path)
            g.done(day)
            if k % 25 == 0:
                print(f"{day} {k + 1}/{len(good)} Auftraege {len(o_real)}/{len(o_plc)} {time.time() - t0:.1f}s", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Auswertung
def variant_report(days: list[dict], var: str) -> dict:
    tdays = [d for d in days if not d["warmup"]]
    rep = {}
    for name in CONFIGS:
        recs = [(d["day"],) + r for d in tdays for r in ((d.get("s4", {}).get(var) or {}).get(name) or [])]
        rep[name] = p1.trade_metrics([r[1:] for r in recs])
        if name == "M0":
            net_day = np.array([sum(r[9] for r in recs if r[0] == d["day"]) for d in tdays], dtype=float)
            rep["M0"].update(p1.day_metrics(net_day)); rep["_dayNet"] = net_day
            rep["byYear"] = {y: p1.trade_metrics([r[1:] for r in recs if r[0][:4] == y]) for y in ("2021", "2022", "2023", "2024")}
            rep["bySide"] = {s: p1.trade_metrics([r[1:] for r in recs if r[4] == sv]) for s, sv in (("long", 1), ("short", -1))}
            rep["bySeg"] = {s: p1.trade_metrics([r[1:] for r in recs if r[3] == s]) for s in ("RTH", "NIGHT")}
            rep["exitReasons"] = dict(sorted(((k, sum(1 for r in recs if r[8] == k)) for k in {r[8] for r in recs})))
            rep["_netTrades"] = np.array([r[9] for r in recs], dtype=float)
            mf = np.array([r[12] for r in recs], dtype=float); ma = np.array([r[13] for r in recs], dtype=float)
            rep["adverse"] = {"mfeMedian": float(np.median(mf)) if len(mf) else None, "maeMedian": float(np.median(ma)) if len(ma) else None,
                              "maeMean": round(float(ma.mean()), 2) if len(ma) else None,
                              "stopShare": round(float(np.mean([r[8] == "stop" for r in recs])), 4) if recs else None}
    if var != "G06/MKT":
        st = defaultdict(int)
        for d in tdays:
            for k, v in ((d.get("s4", {}).get(var) or {}).get("stats", {}).get("M0") or {}).items():
                st[k] += v
        rep["fill"] = dict(st) | {"fillRate": round(st["filled"] / st["placed"], 4) if st["placed"] else None}
    tot = defaultdict(float)
    for d in tdays:
        for s, v in ((d.get("s4", {}).get(var) or {}).get("CTRL") or {}).items():
            tot[s] += v
    real = rep["M0"].get("net", 0.0)
    rep["control"] = {"seedNets": {int(k): round(v, 2) for k, v in tot.items()},
                      "p": round(float(np.mean([v >= real for v in tot.values()])), 4) if tot else None}
    return rep


def bounce_table(days: list[dict]) -> dict:
    out = {}
    for bi, name in ((0, "real"), (1, "placebo")):
        agg = defaultdict(int)
        for d in days:
            for k, v in d["bounce"][bi].items():
                agg[k] += v
        tab = {}
        for b in range(4):
            nb, nx = agg.get(f"{b}|bounce", 0), agg.get(f"{b}|break", 0)
            tab[str(b) if b < 3 else "3+"] = {"bounce": nb, "break": nx, "pBounce": round(nb / (nb + nx), 4) if nb + nx else None}
        nb1 = sum(agg.get(f"{b}|bounce", 0) for b in (1, 2, 3)); nx1 = sum(agg.get(f"{b}|break", 0) for b in (1, 2, 3))
        tab["b>=1"] = {"bounce": nb1, "break": nx1, "pBounce": round(nb1 / (nb1 + nx1), 4) if nb1 + nx1 else None}
        out[name] = tab
    return out


def cmd_report(a) -> int:
    days = s2.load_days(a.out)
    if not days:
        print("keine Tagesergebnisse"); return 1
    import research_register as rr
    rep = {"study": "GENESIS Studie 4", "protocol": "docs/genesis/STUDY4_PROTOKOLL.md", "days": len(days),
           "tradedDays": sum(1 for d in days if not d["warmup"]), "range": [days[0]["day"], days[-1]["day"]],
           "multipleTesting": {"configsBeforeStudy4": 29, "newConfigs": len(VARIANTS), "registerCountsNow": rr.counts()}}
    vars_ = {v: variant_report(days, v) for v in VARIANTS}
    from study3 import welch
    wm = welch(vars_["G06/LIM"]["_netTrades"], vars_["G06/PLC"]["_netTrades"])
    p_mech = wm["pOneSided"] if wm else float("nan")
    p_boot = p1.block_boot_p(vars_["G06/LIM"]["_dayNet"]) if len(vars_["G06/LIM"]["_dayNet"]) else float("nan")
    hp = p1.holm({"G06/LIM": p_boot})
    out_v = {}
    for v, r in vars_.items():
        m0 = r["M0"]; yrs = r["byYear"]
        neg_years = sum(1 for y_ in yrs.values() if y_.get("trades", 0) and y_.get("net", 0) < 0)
        prim = v == "G06/LIM"
        gate = {"trades>=200": m0.get("trades", 0) >= 200, "pf>=1.10": (m0.get("pf") or 0) >= 1.10,
                "expectancy>0": (m0.get("expectancy") or 0) > 0, "netS2>0": (r["S2"].get("net") or 0) > 0,
                "controlP<0.10": prim and r["control"]["p"] is not None and r["control"]["p"] < 0.10,
                "holm<=0.20": prim and hp["G06/LIM"] <= 0.20, "mechP<0.10": prim and p_mech < 0.10, "kill:negYears<2": neg_years < 2}
        out_v[v] = {k: x for k, x in r.items() if not k.startswith("_")} | {"gate": gate, "pass": prim and all(gate.values()),
                                                                          "negYears": neg_years, "primary": prim}
    rep["variants"] = out_v
    rep["welchLIMvsPLC"] = wm
    rep["pBlockBoot"] = round(float(p_boot), 4); rep["pMech"] = round(float(p_mech), 4); rep["holm"] = {k: round(float(x), 4) for k, x in hp.items()}
    rep["bounceTable"] = bounce_table([d for d in days if not d["warmup"]])
    rep["survivors"] = [v for v, r in out_v.items() if r["pass"]]
    with open(os.path.join(a.out, "study4_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"], "holm": rep["holm"], "pMech": rep["pMech"],
                      "M0": {v: out_v[v]["M0"] for v in VARIANTS}, "gates": {v: out_v[v]["gate"] for v in VARIANTS},
                      "fill": {v: out_v[v].get("fill") for v in VARIANTS}, "adverse": {v: out_v[v]["adverse"] for v in VARIANTS},
                      "bounce": rep["bounceTable"]}, indent=1, default=float))
    if a.log:
        prm = {"protocol": "STUDY4_PROTOKOLL.md", "configs": list(CONFIGS), "sigma_s": SIGMA, "fill": "trade-through"}
        for v, r in out_v.items():
            rr.log_experiment(f"STUDY4/{v}", "S4-M0", prm, rep["range"][0], rep["range"][1], "development",
                              {"trades": r["M0"].get("trades", 0), "net": r["M0"].get("net"), "pf": r["M0"].get("pf"),
                               "pControl": r["control"]["p"], "pHolm": rep["holm"].get(v), "pMech": rep["pMech"] if v == "G06/LIM" else None,
                               "fillRate": (r.get("fill") or {}).get("fillRate"), "pass": r["pass"]})
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--start", default=DEV[0]); r.add_argument("--end", default=DEV[1]); r.add_argument("--out", default=OUT)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return cmd_run(a) if a.cmd == "run" else cmd_report(a)


if __name__ == "__main__":
    raise SystemExit(main())
