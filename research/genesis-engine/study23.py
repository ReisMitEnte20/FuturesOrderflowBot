"""GENESIS Studie 23 - ORB mit korrektem Retest (Halten + Retest von der Ausbruchseite + Absorption + Momentum, Einstieg
tickgenau), harte Rauschfilter je Indikator und strukturellem Trailing-Stop. Walk-Forward DEV + Robustheit 2019/2020.

Protokoll (vorab registriert, eingefroren vor dem Lauf): docs/genesis/STUDY23_PROTOKOLL.md
  python study23.py run    --range dev|rob --chunk K --chunks N
  python study23.py report [--log]
Nutzer-Kritik 25.12.2026 an Studie 22 / GIF: (1) Retest zaehlte auch, wenn der Kurs nach dem Ausbruch sofort in die Range
zurueckfiel und die Kante von der falschen Seite "retestete"; (2) zu viele Bubbles, jeder Indikator braucht eine harte
Schwelle; (3) Trailing-Stop: Break-even, dann hinter Ruecksetzer / Absorption / neue Value Area nachziehen.
Ausfuehrung: eigener Positionsmanager (Regeln = fastexec; Gleichheit fuer Ziel/EOD/Break-even per Test abgesichert), 1 MNQ.
"""
from __future__ import annotations

import argparse
import itertools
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
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study14 as s14  # noqa: E402
import study15 as s15  # noqa: E402
import study17 as s17  # noqa: E402
import study22 as s22  # noqa: E402
import xmarket as xm  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
ROB = (("2019-05-06", "2019-12-31", "robustness"), ("2020-01-01", "2020-12-31", "stress"))
OUT = os.environ.get("FOB_STUDY23_OUT", "A:/FOB-Data/_state/research/study23")
LOCK_NAME = "STUDY23_PROTOKOLL.lock.json"
CREDIT_RT = s15.G26_CREDIT_TICKS_RT
LAT_NS = 100_000_000
SLIP = 1
ORS = (15, 30)
TRIGS = ("D", "DB")                 # D: Minutendelta-Momentum; DB: zusaetzlich Delta-Bubble in Richtung
STOPS = ("RLOW", "OR25")            # RLOW: Extrem seit Retest -1 Tick; OR25: Kante -/+ 25 % Range
EXS = ("R2", "EOD", "BE_SW", "BE_ABS", "BE_VA")
FEATS = ("dtrend", "pre_agg", "hvn_clear", "brk_mom")
BASES = [(o, g, s) for o in ORS for g in TRIGS for s in STOPS]       # 8
COMBOS = [(b, e) for b in range(len(BASES)) for e in range(len(EXS))]  # 40
FOLDS = s17.FOLDS
MIN_TRADES_PER_YEAR = 50
N_NULL = 1000
DEFAULT = (BASES.index((15, "DB", "RLOW")), EXS.index("BE_SW"))
HIST_N = 20
LAST_BREAK = (12, 0)
RET_MIN = 60
DIST_MIN, DIST_MAX = 8, 600
Q_MIN, Q_MOM, Q_BUB = 0.90, 0.97, 0.999
ABS_K, ABS_MINV, ABS_L = 3.0, 100, 100
HVN_TH = 70
SW_MIN, ABS_BAR_MIN, VA_MIN = 5, 1, 30


# --------------------------------------------------------------------------------------------- Tick-Hilfen
def minute_index(t, t0):
    return ((t - t0) // MIN_NS).astype(np.int64)


def running_in_bucket(key: np.ndarray, x: np.ndarray) -> np.ndarray:
    """Kumulierte Summe von x innerhalb gleicher (aufeinanderfolgender) Schluessel bis einschliesslich jedes Ticks."""
    if len(x) == 0:
        return np.zeros(0)
    cs = np.cumsum(x, dtype=np.float64)
    st = np.concatenate(([True], key[1:] != key[:-1]))
    first = np.maximum.accumulate(np.where(st, np.arange(len(x)), 0))
    base = np.where(first > 0, cs[first - 1], 0.0)
    return cs - base


def minute_closes(t, p, t0, n_min):
    """Schluss je Minute [t0+m, t0+m+1) (letzter Trade; leer -> Vorwert) und Index des letzten Trades je Minute."""
    mi = minute_index(t, t0)
    c = np.full(n_min, np.nan); last = np.full(n_min, -1, np.int64)
    ok = (mi >= 0) & (mi < n_min)
    idx = np.flatnonzero(ok)
    if len(idx):
        last[mi[idx]] = idx                                   # spaetester Index je Minute gewinnt (aufsteigend)
    for m in range(n_min):
        if last[m] >= 0:
            c[m] = p[last[m]]
        elif m > 0:
            c[m] = c[m - 1]; last[m] = last[m - 1]
    return c, last


# --------------------------------------------------------------------------------------------- Einstieg (korrekter Retest)
def ret2_entry(t, p, s, v, c, last, mdl_run, sec_run, side, edge, rng, ib, i_end, thr_abs, thr_mom, thr_bub, need_bub):
    """Long (Short gespiegelt). ib = Bruchminute.
    1. Halten: jede Minute ab dem Bruch muss jenseits der Kante schliessen, sonst Abbruch (Ausbruch abgelehnt).
    2. Retest: erster Trade in der Zone [Kante, Kante + tol] VON DER AUSBRUCHSEITE (Kurs war vorher ausserhalb der Zone).
    3. Absorption: Gegen-Aggressor-Volumen in der Zone seit dem Retest >= thr_abs, waehrend die Minuten halten.
    4. Momentum: laufendes Minutendelta in Richtung >= thr_mom, Kurs wieder ausserhalb der Zone, bei DB zusaetzlich eine
       Delta-Bubble (laufendes 1-Sekunden-Delta >= thr_bub) in Richtung in dieser Minute. Einstieg an diesem Tick.
    -> (Einstiegs-Tick, Retest-Tick, Extrem seit Retest) oder None."""
    tol = max(4, int(round(0.10 * rng)))
    zone = edge + side * tol
    if side * (c[ib] - zone) <= 0:            # Bruchminute schliesst schon in der Zone -> erst Abstand noetig
        outside = False
    else:
        outside = True
    touched = None; ext = None; absv = 0.0; bub_min = -1
    for i in range(ib + 1, min(i_end, ib + 1 + RET_MIN, len(c))):
        a = last[i - 1] + 1; b = last[i] + 1
        for j in range(a, b):
            pj = p[j]; inz = side * (pj - zone) <= 0
            if touched is None:
                if not inz:
                    outside = True
                elif outside:
                    touched = j; ext = pj
                continue
            ext = min(ext, pj) if side > 0 else max(ext, pj)
            if inz and side * s[j] < 0:
                absv += v[j]
            if side * sec_run[j] >= thr_bub:
                bub_min = i
            if absv >= thr_abs and not inz and side * mdl_run[j] >= thr_mom and (not need_bub or bub_min == i):
                return j, touched, int(ext)
        if side * (c[i] - edge) <= 0:
            return None                        # Minutenschluss zurueck in der Range: abgelehnt
    return None


# --------------------------------------------------------------------------------------------- Positionsmanager
def be_offset(tv, fee):
    return int(math.ceil(2 * fee / tv - 1e-9)) + SLIP


def manage(t, p, k, side, stop0, target, flat, tv, fee, be_r=None, trail_events=None):
    """Markt-Einstieg nach Entscheidung bei Trade k (Latenz 100 ms, 1 Tick Slippage). Regeln wie fastexec:
    Stop vor Ziel; Stop-Fill = schlechter aus Stop und Trade - 1 Tick; Ziel erst >= 1 Tick durch, Fill zum Ziel; Flat am ersten
    Trade >= flat (Trade - 1 Tick). Stop-Aenderungen (Break-even bei MFE >= be_r * R, Trailing-Ereignisse) wirken ab dem ersten
    Trade j mit t_j >= t_i + Latenz (i = Anforderungs-Trade). trail_events: Liste (Anforderungs-Index i, Kandidaten-Stop),
    aufsteigend; erst nach dem Break-even aktiv, nur Verbesserungen. -> dict oder None."""
    n = len(p)
    f = int(np.searchsorted(t, t[k] + LAT_NS, "left")); f = max(f, k + 1)
    if f >= n:
        return None
    kf = max(int(np.searchsorted(t, flat, "left")), k + 1)
    if kf <= f:
        return None
    fill = int(p[f]) + side * SLIP
    stop = int(stop0)
    if side * (fill - stop) <= 0:
        return None                            # Fill hinter dem Stop: kein regulaerer Trade (in fastexec Schutzausstieg)
    R = abs(fill - stop); be_trig = None if be_r is None else math.ceil(be_r * R - 1e-9)
    be_stop = fill + side * be_offset(tv, fee); be_done = be_r is None
    ev = list(trail_events or []); ei = 0
    pend = []                                  # (wirksam ab Index, neuer Stop)
    pos = f + 1; mfe = 0
    while pos < n:
        # naechste Stop-Aenderung bestimmen
        nxt = n
        if pend:
            nxt = min(nxt, pend[0][0])
        while ei < len(ev) and ev[ei][0] < f:
            ei += 1
        if be_done and ei < len(ev):
            ie = int(np.searchsorted(t, t[ev[ei][0]] + LAT_NS, "left")); ie = max(ie, ev[ei][0] + 1)
            nxt = min(nxt, ie) if ie > pos else nxt
        end = min(n, nxt)
        if end <= pos:                          # Aenderung wirkt sofort
            end = pos
        seg = p[pos:end] if end > pos else p[pos:pos]
        hit = {}
        if len(seg):
            ks = np.flatnonzero(seg <= stop) if side > 0 else np.flatnonzero(seg >= stop)
            if len(ks): hit["stop"] = int(ks[0])
            if target is not None:
                kt = np.flatnonzero(seg >= target + 1) if side > 0 else np.flatnonzero(seg <= target - 1)
                if len(kt): hit["target"] = int(kt[0])
            if kf < end and kf >= pos:
                hit["flat_time"] = kf - pos
            if not be_done:
                fav = side * (seg - fill)
                kb = np.flatnonzero(np.maximum.accumulate(np.maximum(fav, mfe)) >= be_trig)
                if len(kb):
                    hit["_be"] = int(kb[0])
        if hit:
            kmin = min(hit.values())
            for why in ("flat_time", "stop", "target", "_be"):
                if hit.get(why) == kmin:
                    break
            j = pos + kmin
            if why == "_be":
                be_done = True
                ie = int(np.searchsorted(t, t[j] + LAT_NS, "left")); ie = max(ie, j + 1)
                pend.append((ie, be_stop)); pend.sort()
                mfe = max(mfe, int(side * (p[pos:j + 1] - fill).max()))
                pos = j + 1
                continue
            pj = int(p[j])
            if why == "flat_time":
                px = pj - side * SLIP
            elif why == "stop":
                px = (min(pj, stop) - SLIP) if side > 0 else (max(pj, stop) + SLIP)
            else:
                px = int(target)
            gross = side * (px - fill)
            return {"fill_i": f, "fill": fill, "exit_i": j, "exit": int(px), "reason": why, "gross": int(gross),
                    "net": gross * tv - 2 * fee, "stop0": int(stop0), "stop_last": int(stop), "R": int(R)}
        if len(seg):
            mfe = max(mfe, int(side * (seg - fill).max()))
        pos = end
        # Aenderungen anwenden, die genau ab 'pos' wirken
        while pend and pend[0][0] <= pos:
            ns_ = pend.pop(0)[1]
            stop = max(stop, ns_) if side > 0 else min(stop, ns_)
        if be_done:
            while ei < len(ev):
                ie = int(np.searchsorted(t, t[ev[ei][0]] + LAT_NS, "left")); ie = max(ie, ev[ei][0] + 1)
                if ie > pos:
                    break
                cand = ev[ei][1]
                if side * (cand - stop) > 0:
                    stop = cand
                ei += 1
    j = n - 1; px = int(p[j]) - side * SLIP; gross = side * (px - fill)
    return {"fill_i": f, "fill": fill, "exit_i": j, "exit": int(px), "reason": "session_end", "gross": int(gross),
            "net": gross * tv - 2 * fee, "stop0": int(stop0), "stop_last": int(stop), "R": int(R)}


# --------------------------------------------------------------------------------------------- Trailing-Ereignisse
def trail_swing(t, p, t0, side, start_ts, flat, mins=SW_MIN):
    """Bestaetigter Ruecksetzer auf mins-Minuten-Kerzen ab Einstieg: Tief[k-1] < Tief[k-2] und < Tief[k] (Long), bekannt beim
    Schluss von Kerze k (Anforderung = erster Trade nach Kerzenende). Kandidat = Tief[k-1] -/+ 1 Tick."""
    a = int(np.searchsorted(t, start_ts, "left")); b = int(np.searchsorted(t, flat, "left"))
    if b - a < 10:
        return []
    bid = ((t[a:b] - t0) // (mins * MIN_NS)).astype(np.int64)
    st = np.concatenate(([0], np.flatnonzero(np.diff(bid)) + 1)); en = np.concatenate((st[1:], [b - a]))
    hi = np.maximum.reduceat(p[a:b], st); lo = np.minimum.reduceat(p[a:b], st)
    out = []
    for k in range(2, len(st)):
        req = a + en[k]                                   # erster Trade nach Kerze k
        if req >= b:
            break
        if side > 0 and lo[k - 1] < lo[k - 2] and lo[k - 1] < lo[k]:
            out.append((int(req), int(lo[k - 1]) - 1))
        if side < 0 and hi[k - 1] > hi[k - 2] and hi[k - 1] > hi[k]:
            out.append((int(req), int(hi[k - 1]) + 1))
    return out


def trail_absorption(T, t0, side, start_ts, flat, thr):
    """1-Minuten-Kerzen ab Einstieg mit Heavy-Absorption auf der Gegenseite im Docht (Long: Bid-Zelle unter dem Koerper,
    Volumen >= Schwelle der Kerze und >= ABS_MINV). Kandidat = Tief der Kerze - 1 Tick, Anforderung beim Kerzenschluss."""
    B, thr_arr = thr
    out = []
    for j in range(B.n):
        if B.dec[j] < 0 or T.t[B.i0[j]] < start_ts or T.t[B.i1[j]] >= flat:
            continue
        if side > 0:
            m = (B.db == j) & (B.dv >= max(thr_arr[j], ABS_MINV))
            if m.any():
                out.append((int(B.i1[j] + 1), int(B.l[j]) - 1))
        else:
            m = (B.ub == j) & (B.uv >= max(thr_arr[j], ABS_MINV))
            if m.any():
                out.append((int(B.i1[j] + 1), int(B.h[j]) + 1))
    return [x for x in out if x[0] < T.n]


def trail_va(t, p, v, t0, side, start_ts, flat, mins=VA_MIN):
    """Je abgeschlossenem mins-Minuten-Abschnitt (vollstaendig nach dem Einstieg) das Profil -> VAL (Long) / VAH (Short);
    Kandidat = VAL - 1 / VAH + 1, nur wenn auf der richtigen Seite des Kurses bei der Anforderung."""
    import profile1d
    out = []
    k0 = int(math.ceil((start_ts - t0) / (mins * MIN_NS)))
    while True:
        a_ts = t0 + k0 * mins * MIN_NS; b_ts = a_ts + mins * MIN_NS
        if b_ts >= flat:
            break
        a, b = np.searchsorted(t, [a_ts, b_ts], "left")
        k0 += 1
        if b - a < 20 or b >= len(t):
            continue
        lo = int(p[a:b].min()); dense = np.bincount(p[a:b] - lo, weights=v[a:b].astype(float)); nz = np.flatnonzero(dense > 0)
        va = profile1d.value_area(lo + nz, dense[nz])
        cand = int(va["val"]) - 1 if side > 0 else int(va["vah"]) + 1
        if side * (int(p[b]) - cand) > 0:
            out.append((int(b), cand))
    return out


# --------------------------------------------------------------------------------------------- Tageskennzahlen
def day_summary(T) -> dict:
    d = T.day; t0 = b6.et_ns(d, 9, 30); a, b = np.searchsorted(T.t, [t0, b6.et_ns(d, 16, 0)], "left")
    if b - a < 1000:
        return {}
    import profile1d
    t, p, v, s = T.t[a:b], T.p[a:b], T.v[a:b], T.s[a:b]
    lo = int(p.min()); dense = np.bincount(p - lo, weights=v.astype(float)); present = dense > 0; nz = np.flatnonzero(present)
    va = profile1d.value_area(lo + nz, dense[nz])
    sv = (s * v).astype(float)
    mi = minute_index(t, t0); km = np.concatenate(([0], np.flatnonzero(np.diff(mi)) + 1)); dm = np.abs(np.add.reduceat(sv, km))
    sec = t // NS; ks = np.concatenate(([0], np.flatnonzero(np.diff(sec)) + 1)); ds = np.abs(np.add.reduceat(sv, ks))
    out = {"close": int(p[-1]), "vah": int(va["vah"]), "val": int(va["val"]), "poc": int(va["poc"]),
           "dq90": float(np.quantile(dm, Q_MIN)), "dq97": float(np.quantile(dm, Q_MOM)), "sq999": float(np.quantile(ds, Q_BUB)),
           "hvn": [(int(x), int(y)) for x, y, _ in s14.hvn_zones(lo, dense, present, HVN_TH)]}
    for o in ORS:
        lv = s22.or_levels(T.t, T.p, T.v, t0, t0 + o * MIN_NS)
        out[f"rng{o}"] = lv["rng"] if lv else None
    return out


def context(hist: list[dict]) -> dict | None:
    h = [x for x in hist if x]
    if len(h) < HIST_N:
        return None
    h = h[-HIST_N:]
    closes = np.array([x["close"] for x in h], float)
    return {"trend": int(np.sign(closes[-1] - closes.mean())), "pd": h[-1], "dq90": float(np.mean([x["dq90"] for x in h])),
            "dq97": float(np.mean([x["dq97"] for x in h])), "sq999": float(np.mean([x["sq999"] for x in h]))}


# --------------------------------------------------------------------------------------------- Tag
def day_events(T, hist: list[dict], tv: float, fee: float) -> dict:
    d = T.day; flat = b6.flat_ns(d); t0 = b6.et_ns(d, 9, 30); s0 = bars1m.session_start_ns(d)
    ctx = context(hist)
    out = {"day": d, "events": [], "grid": s12.session_grid(T, s0, flat), "s0": int(s0), "ctx": None}
    if ctx is None or T.n == 0:
        return out
    out["ctx"] = {k: v for k, v in ctx.items() if k != "pd"}
    n_min = 390
    c, last = minute_closes(T.t, T.p, t0, n_min)
    sv = (T.s * T.v).astype(float)
    mdl_run = running_in_bucket(minute_index(T.t, t0), sv)
    sec_run = running_in_bucket(T.t // NS, sv)
    i_last = (LAST_BREAK[0] * 60 + LAST_BREAK[1]) - (9 * 60 + 30)
    pd = ctx["pd"]
    B1 = s14.Bars(T, s14.time_ids(T, t0, ABS_BAR_MIN), False)
    thr1 = s14.roll_thr(B1.cn, B1.cs, B1.css, None, ABS_L, ABS_K)
    for o in ORS:
        lv = s22.or_levels(T.t, T.p, T.v, t0, t0 + o * MIN_NS)
        if lv is None or lv["rng"] <= 0:
            continue
        ib, side = s22.first_break(c, lv["orh"], lv["orl"], o, i_last)
        if ib is None or last[ib] < 0:
            continue
        edge = lv["orh"] if side > 0 else lv["orl"]; tol = max(4, int(round(0.10 * lv["rng"])))
        # Kontext
        kb = int(last[ib])
        w0 = int(np.searchsorted(T.t, T.t[kb] - 15 * MIN_NS, "left"))
        near = (side * (T.p[w0:kb + 1] - edge) >= -2 * tol) & (side * (T.p[w0:kb + 1] - edge) <= tol)
        pre_agg = bool((near & (side * sec_run[w0:kb + 1] >= ctx["sq999"])).any())
        a_ib = last[ib - 1] + 1 if ib > 0 and last[ib - 1] >= 0 else int(np.searchsorted(T.t, t0 + ib * MIN_NS, "left"))
        brk_mom = bool(side * sv[a_ib:kb + 1].sum() >= ctx["dq97"])
        for g in TRIGS:
            r = ret2_entry(T.t, T.p, T.s, T.v, c, last, mdl_run, sec_run, side, edge, lv["rng"], ib, n_min,
                           ctx["dq90"], ctx["dq90"], ctx["sq999"], g == "DB")
            if r is None:
                continue
            k, kt, ext = r
            ref = int(T.p[k])
            hvn_clear = not any((min(ref, ref + side * lv["rng"]) <= z1 and z0 <= max(ref, ref + side * lv["rng"])) for z0, z1 in pd["hvn"])
            ft = {"dtrend": ctx["trend"] == side, "pre_agg": pre_agg, "hvn_clear": hvn_clear, "brk_mom": brk_mom}
            tr_sw = trail_swing(T.t, T.p, t0, side, int(T.t[k]), flat)
            tr_ab = trail_absorption(T, t0, side, int(T.t[k]), flat, (B1, thr1))
            tr_va = trail_va(T.t, T.p, T.v, t0, side, int(T.t[k]), flat)
            for st in STOPS:
                sp = ext - side if st == "RLOW" else edge - side * int(round(0.25 * lv["rng"]))
                dist = side * (ref - sp)
                if dist < DIST_MIN or dist > DIST_MAX:
                    continue
                res, ctl = [], []
                for ex in EXS:
                    kw = {"R2": dict(target="R2"), "EOD": {}, "BE_SW": dict(be_r=1.0, trail_events=tr_sw),
                          "BE_ABS": dict(be_r=1.0, trail_events=tr_ab), "BE_VA": dict(be_r=1.0, trail_events=tr_va)}[ex]
                    rr = run_variant(T, k, side, sp, flat, tv, fee, **kw)
                    res.append(None if rr is None else (rr["net"], int(T.t[rr["fill_i"]]), int(T.t[rr["exit_i"]]), rr["gross"], 2 * fee,
                                                        int(T.t[k]), rr["R"], rr["fill"], rr["exit"], rr["reason"]))
                    if rr is None:
                        ctl.append(None); continue
                    # Kontrolle: Gegenrichtung, gleicher Stopabstand ab Fill, gleiche Ausstiegsart (Trailing aus Gegenrichtungs-Ereignissen)
                    csp = rr["fill"] + side * rr["R"]                 # Stop der Gegenrichtung (spiegelbildlich um den Fill)
                    kwc = dict(kw)
                    if "trail_events" in kwc:
                        kwc["trail_events"] = {"BE_SW": trail_swing(T.t, T.p, t0, -side, int(T.t[k]), flat),
                                               "BE_ABS": trail_absorption(T, t0, -side, int(T.t[k]), flat, (B1, thr1)),
                                               "BE_VA": trail_va(T.t, T.p, T.v, t0, -side, int(T.t[k]), flat)}[ex]
                    rc = run_variant(T, k, -side, csp, flat, tv, fee, **kwc)
                    ctl.append(rc["net"] if rc else 0.0)
                out["events"].append({"b": BASES.index((o, g, st)), "k": int(k), "kt": int(kt), "ts": int(T.t[k]), "f": int(side),
                                      "rng": lv["rng"], "bits": sum(1 << j for j, nm in enumerate(FEATS) if ft[nm]),
                                      "res": res, "ctl": ctl, "lv": lv, "sp": int(sp), "tol": tol})
    return out


def run_variant(T, k, side, sp, flat, tv, fee, target=None, be_r=None, trail_events=None):
    tgt = None
    if target == "R2":
        f = max(int(np.searchsorted(T.t, T.t[k] + LAT_NS, "left")), k + 1)
        if f >= T.n:
            return None
        fill = int(T.p[f]) + side * SLIP
        tgt = fill + side * max(1, math.ceil(2.0 * abs(fill - sp) - 1e-9))
    return manage(T.t, T.p, k, side, sp, tgt, flat, tv, fee, be_r=be_r, trail_events=trail_events)


# --------------------------------------------------------------------------------------------- Lauf
def _guard_ok(rng_name: str):
    import research_register as rr
    if rng_name == "dev":
        rr.check_use(DEV[0], DEV[1], "development")
    else:
        for a, b, pur in ROB:
            rr.check_use(a, b, pur)
    for nm in (LOCK_NAME, s22.LOCK_NAME, s14.LOCK_NAME, s15.LOCK_NAME):
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"{nm} nicht eingefroren oder geaendert: {v}")


def chunk_days(rng_name: str, k: int, n: int):
    if rng_name == "dev":
        alld = xm.good_days("MNQ", "2019-01-01", DEV[1]); tr = [d for d in alld if DEV[0] <= d <= DEV[1]]
    else:
        alld = xm.good_days("MNQ", ROB[0][0], ROB[1][1]); tr = alld
    sz = math.ceil(len(tr) / n); mine = tr[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = alld.index(mine[0])
    return alld[max(0, j - HIST_N):j], mine


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok(a.range)
    out = os.path.join(a.out, a.range); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = chunk_days(a.range, a.chunk, a.chunks)
    with rgd.ResearchGuard(f"study23-{a.range}-{a.chunk}", f"GENESIS Studie 23 {a.range} Teil {a.chunk + 1}/{a.chunks}") as g:
        hist = []
        for k, day in enumerate(warm + days):
            pth = os.path.join(out, f"{day}.pkl")
            g.check(); t0 = time.time()
            T = xm.load_ticks(g, "MNQ", day)
            if k >= len(warm) and not os.path.exists(pth):
                res = day_events(T, hist, tv, fee)
                with open(pth + ".tmp", "wb") as fh:
                    pickle.dump(res, fh)
                os.replace(pth + ".tmp", pth)
            sm = day_summary(T)
            if sm:
                hist.append(sm); hist = hist[-HIST_N:]
            del T
            if k % 10 == 0:
                print(f"[run{a.chunk}] {day} {k + 1}/{len(warm) + len(days)} {time.time() - t0:.2f}s", flush=True)
    print("RUN_DONE", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Auswertung
def load_table(out: str, sub: str, tv: float, lo: str, hi: str) -> dict:
    days = [d for d in s14._load(out, sub) if lo <= d["day"] <= hi]
    cols = defaultdict(list)
    for di, d in enumerate(days):
        for r in d["events"]:
            row = [x if x is not None else (np.nan, 0, 0, 0, 0, 0, 0, 0, 0, "") for x in r["res"]]
            cols["dayi"].append(di); cols["b"].append(r["b"]); cols["bits"].append(r["bits"]); cols["ts"].append(r["ts"])
            cols["f"].append(r["f"]); cols["netS1"].append([x[0] for x in row]); cols["ent"].append([x[1] for x in row])
            cols["ext"].append([x[2] for x in row]); cols["sig"].append([x[5] for x in row])
            cols["ctl"].append([np.nan if x is None else x for x in r["ctl"]])
    nx = len(EXS)
    bits = np.array(cols["bits"], dtype=np.int64)
    M = np.stack([(bits >> j) & 1 == 1 for j in range(len(FEATS))], axis=1) if len(bits) else np.zeros((0, len(FEATS)), bool)
    netS1 = np.array(cols["netS1"], dtype=float).reshape(-1, nx)
    return {"days": [d["day"] for d in days], "grid": {d["day"]: d["grid"] for d in days}, "s0": {d["day"]: d["s0"] for d in days},
            "dayi": np.array(cols["dayi"], dtype=np.int64), "b": np.array(cols["b"], dtype=np.int64), "M": M,
            "ts": np.array(cols["ts"], dtype=np.int64), "f": np.array(cols["f"], dtype=np.int64),
            "netS1": netS1, "net": netS1 + CREDIT_RT * tv,
            "ent": np.array(cols["ent"], dtype=np.int64).reshape(-1, nx), "ext": np.array(cols["ext"], dtype=np.int64).reshape(-1, nx),
            "sig": np.array(cols["sig"], dtype=np.int64).reshape(-1, nx),
            "ctl": np.array(cols["ctl"], dtype=float).reshape(-1, nx) + CREDIT_RT * tv, "nDays": len(days)}


def rules() -> list[tuple]:
    F = range(len(FEATS)); out = [()]
    for r in (1, 2):
        for fs in itertools.combinations(F, r):
            for vals in itertools.product((1, 0), repeat=r):
                out.append(tuple(zip(fs, vals)))
    return out


def rule_mask(M, rule):
    m = np.ones(len(M), bool)
    for j, v in rule:
        m &= M[:, j] if v else ~M[:, j]
    return m


def name(rule, combo) -> str:
    b, e = COMBOS[combo]; o, g, st = BASES[b]
    return f"OR{o}|{g}|{st}|{EXS[e]}|" + ("&".join(("" if v else "!") + FEATS[j] for j, v in rule) or "ohneFilter")


def select_idx(tab, day_set, rule, combo):
    b, e = COMBOS[combo]
    ev = np.flatnonzero(np.isin(tab["dayi"], day_set) & (tab["b"] == b))
    m = rule_mask(tab["M"][ev], rule) & ~np.isnan(tab["net"][ev, e])
    return ev[m], e


def train_scores(tab, trd, R):
    nd = len(trd); remap = np.full(tab["nDays"], -1); remap[trd] = np.arange(nd); out = []
    for ri, rule in enumerate(R):
        for c in range(len(COMBOS)):
            idx, e = select_idx(tab, trd, rule, c)
            y = tab["net"][idx, e]
            if len(y) < 20:
                continue
            dsum = np.bincount(remap[tab["dayi"][idx]], weights=y, minlength=nd); sd = dsum.std(ddof=1)
            t = float(dsum.mean() / sd * math.sqrt(nd)) if sd > 0 else 0.0
            wsum, lsum = y[y > 0].sum(), -y[y <= 0].sum()
            out.append((t, int(len(y)), float(y.sum()), float(wsum / lsum) if lsum > 0 else float("inf"), ri, c))
    return out


def pf(x):
    return round(float(x[x > 0].sum() / -x[x <= 0].sum()), 3) if len(x) and (x <= 0).any() else None


def rob_stats(tab, rule, combo, tv):
    import pulse_p1 as p1
    idx, e = select_idx(tab, np.arange(tab["nDays"]), rule, combo)
    y = tab["net"][idx, e]; y1 = tab["netS1"][idx, e]
    by = defaultdict(float)
    for q in idx:
        by[tab["days"][tab["dayi"][q]][:4]] += tab["net"][q, e]
    dn = np.bincount(tab["dayi"][idx], weights=y, minlength=tab["nDays"])
    eq = np.cumsum(y); dd = float((np.maximum.accumulate(eq) - eq).max()) if len(y) else 0.0
    return {"config": name(rule, combo), "trades": int(len(y)), "netS1G": round(float(y.sum()), 2), "netS1": round(float(y1.sum()), 2),
            "pfS1G": pf(y), "byYear": {k: round(v, 2) for k, v in sorted(by.items())}, "maxDD": round(dd, 2),
            "pBoot": round(float(p1.block_boot_p(dn)), 4) if len(y) else None}


def cmd_report(a) -> int:
    import pulse_p1 as p1
    tv, fee = b6._cost()
    tab = load_table(a.out, "dev", tv, DEV[0], DEV[1]); days = np.array(tab["days"]); R = rules()
    rng = np.random.default_rng(23)
    folds, sel_all, null_all, dir_all, oos_daily = [], [], np.zeros(N_NULL), np.zeros(N_NULL), []
    last_sel = None
    for tr, te_ in FOLDS:
        trd = np.flatnonzero((days >= tr[0]) & (days <= tr[1])); ted = np.flatnonzero((days >= te_[0]) & (days <= te_[1]))
        sc = train_scores(tab, trd, R)
        elig = [s for s in sc if s[1] >= MIN_TRADES_PER_YEAR * len(trd) / 252.0 and s[3] >= 1.10 and s[2] > 0]
        fold = {"train": tr, "test": te_, "nScored": len(sc), "nEligible": len(elig)}
        dsum = np.zeros(len(ted)); remap = {d: k for k, d in enumerate(ted)}
        if elig:
            best = max(elig); rule, c = R[best[4]], best[5]; last_sel = (rule, c)
            idx, e = select_idx(tab, ted, rule, c); y = tab["net"][idx, e]
            fold.update({"selected": name(rule, c), "trainStats": {"t": round(best[0], 3), "trades": best[1], "net": round(best[2], 2),
                                                                   "pf": round(best[3], 3)},
                         "oos": {"trades": int(len(y)), "net": round(float(y.sum()), 2), "netS1": round(float(tab["netS1"][idx, e].sum()), 2),
                                 "pf": pf(y)}})
            cache = {}
            for zz, pk in enumerate(rng.integers(0, len(elig), N_NULL)):
                if pk not in cache:
                    j, ee = select_idx(tab, ted, R[elig[pk][4]], elig[pk][5]); cache[pk] = float(tab["net"][j, ee].sum())
                null_all[zz] += cache[pk]
            xc = np.where(np.isnan(tab["ctl"][idx, e]), 0.0, tab["ctl"][idx, e])
            flip = rng.random((N_NULL, len(idx))) < 0.5
            dir_all += np.where(flip, xc[None, :], y[None, :]).sum(axis=1)
            for q in idx:
                dsum[remap[tab["dayi"][q]]] += tab["net"][q, e]
            sel_all += [(int(q), e) for q in idx]
        else:
            fold["selected"] = None
        oos_daily.append(dsum); folds.append(fold)
    xs = np.array([tab["net"][q, e] for q, e in sel_all]); xs1 = np.array([tab["netS1"][q, e] for q, e in sel_all])
    dn = np.concatenate(oos_daily); real = float(xs.sum()) if len(xs) else 0.0
    by_year = defaultdict(float)
    for q, e in sel_all:
        by_year[tab["days"][tab["dayi"][q]][:4]] += tab["net"][q, e]
    p_boot = float(p1.block_boot_p(dn)) if len(dn) > 10 and len(xs) else float("nan")
    gate_dev = {"trades>=100": len(xs) >= 100, "pf(S1G)>=1.15": (pf(xs) or 0) >= 1.15,
                "netS1>0(Stress)": bool(len(xs1) and xs1.sum() > 0),
                "jedesOOSJahr>0": len(by_year) == 3 and all(v > 0 for v in by_year.values()),
                "bootstrap_p<0.05": not math.isnan(p_boot) and p_boot < 0.05,
                "zufallsRegel_p<0.10": bool(len(xs)) and float(np.mean(null_all >= real)) < 0.10,
                "zufallsRichtung_p<0.10": bool(len(xs)) and float(np.mean(dir_all >= real)) < 0.10}
    desc = {}
    for c in range(len(COMBOS)):
        row = {}
        for y_ in ("2021", "2022", "2023", "2024"):
            dd_ = np.flatnonzero(np.array([d[:4] == y_ for d in tab["days"]]))
            j, ee = select_idx(tab, dd_, (), c); v = tab["net"][j, ee]
            row[y_] = {"trades": int(len(v)), "net": round(float(v.sum()), 2), "pf": pf(v)}
        desc[name((), c)] = row
    rep = {"study": "GENESIS Studie 23 (ORB korrekter Retest + Filter + strukturelles Trailing, MNQ)", "protocol": "docs/genesis/STUDY23_PROTOKOLL.md",
           "events": int(len(tab["M"])), "days": tab["nDays"], "rulesPerFold": len(R) * len(COMBOS),
           "eventsPerBase": {f"OR{o}|{g}|{s}": int((tab["b"] == BASES.index((o, g, s))).sum()) for o, g, s in BASES},
           "featureRates": {nm: round(float(tab["M"][:, j].mean()), 4) for j, nm in enumerate(FEATS)} if len(tab["M"]) else {},
           "folds": folds,
           "oos": {"trades": int(len(xs)), "netS1G": round(real, 2), "netS1": round(float(xs1.sum()), 2) if len(xs1) else 0.0, "pfS1G": pf(xs),
                   "byYear": {k: round(v, 2) for k, v in sorted(by_year.items())}, "dayMetrics": p1.day_metrics(dn) if len(dn) else {},
                   "pBoot": None if math.isnan(p_boot) else round(p_boot, 4),
                   "pRandomRule": round(float(np.mean(null_all >= real)), 4), "pRandomDir": round(float(np.mean(dir_all >= real)), 4)},
           "gateDev": gate_dev, "allBasesNoFilter_descriptive": desc}
    rob_dir = os.path.join(a.out, "rob")
    if os.path.isdir(rob_dir) and last_sel is not None:
        tr_ = load_table(a.out, "rob", tv, ROB[0][0], ROB[1][1])
        sel = rob_stats(tr_, *last_sel, tv); dfl = rob_stats(tr_, (), COMBOS.index(DEFAULT), tv)
        gate_rob = {"auswahl:netS1G>0": sel["netS1G"] > 0, "auswahl:netS1>0": sel["netS1"] > 0, "auswahl:pf>=1.10": (sel["pfS1G"] or 0) >= 1.10,
                    "auswahl:trades>=40": sel["trades"] >= 40}
        rep.update({"robust_2019_2020": {"selectedFold3": sel, "default": dfl,
                                          "allNoFilter": {name((), c): rob_stats(tr_, (), c, tv) for c in range(len(COMBOS))}},
                    "gateRob": gate_rob})
    else:
        gate_rob = {"rob_vorhanden": False}
        rep["gateRob"] = gate_rob
    rep["pass"] = all(gate_dev.values()) and all(gate_rob.values())
    with open(os.path.join(a.out, "study23_report.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({k: rep.get(k) for k in ("oos", "gateDev", "gateRob", "pass", "eventsPerBase")}, indent=1, default=float))
    for f in folds:
        print(f["test"], f.get("selected"), f.get("trainStats"), f.get("oos"))
    if "robust_2019_2020" in rep:
        print("ROB sel", rep["robust_2019_2020"]["selectedFold3"]); print("ROB default", rep["robust_2019_2020"]["default"])
    if a.log:
        prm = {"protocol": "STUDY23_PROTOKOLL.md", "engine": "eigener Positionsmanager (= fastexec-Regeln), Markt, Latenz 100 ms",
               "rulesPerFold": rep["rulesPerFold"], "selection": "Walk-Forward 3 Folds + Robustheit 2019/2020", "cost": "S1G primaer, S1 Stress"}
        recs = [("STUDY23/ORB-RET2-TRAIL", "|".join(str(f.get("selected")) for f in folds), prm, DEV[0], DEV[1], "development",
                 {"trades": rep["oos"]["trades"], "net": rep["oos"]["netS1G"], "pf": rep["oos"]["pfS1G"], "pass": rep["pass"],
                  "gridConfigsInFamily": rep["rulesPerFold"]})]
        if "robust_2019_2020" in rep:
            sel = rep["robust_2019_2020"]["selectedFold3"]
            for lo_, hi_, pur in ROB:
                yy = lo_[:4]
                recs.append(("STUDY23/ORB-RET2-TRAIL", sel["config"], prm, lo_, hi_, pur,
                             {"trades": None, "net": sel["byYear"].get(yy, 0.0), "pass": rep["pass"], "gridConfigsInFamily": 1}))
        n = s12._locked_append(recs)
        print(f"log: {n} -> {n + len(recs)}")
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--out", default=OUT); r.add_argument("--range", choices=("dev", "rob"), default="dev")
    r.add_argument("--chunk", type=int, default=0); r.add_argument("--chunks", type=int, default=1)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    raise SystemExit(main())
