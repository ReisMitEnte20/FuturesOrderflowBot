"""GENESIS Studie 18 – Limit-Einstieg am POI, Orderflow-Management (Absorption/Aggression) auf Range-Kerzen, Walk-Forward.

Protokoll (vorab registriert, eingefroren): docs/genesis/STUDY18_PROTOKOLL.md
  python study18.py run    --chunk K --chunks N [--out DIR]
  python study18.py report [--out DIR] [--log]
Limit-Order am POI (Vortag Hoch/Tief/Schluss, VAH/VAL Vortag/Vorwoche, Overnight Hoch/Tief; kein VPOC). Fill konservativ erst,
wenn ein Trade den Limitpreis um >= 1 Tick (Stress: 2 Ticks) durchhandelt; Fill zum Limitpreis. Management: ohne / nur halten,
wenn binnen 3 Range-Kerzen Absorption + Aggression (bzw. nur Aggression) in Fade-Richtung kommt, sonst Marktausstieg.
Kontrolle: identische Regeln an Schatten-Niveaus (POI +- 23 Ticks). Bausteine unveraendert aus study14/study17. Nur Forschung.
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
import study17 as s17  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
OUT = os.environ.get("FOB_STUDY18_OUT", "A:/FOB-Data/_state/research/study18")
LOCK_NAME = "STUDY18_PROTOKOLL.lock.json"
LAT_NS = 100 * 1_000_000
ARM, REARM, MAX_PER_LEVEL = 8, 16, 2
SHADOW = 23
OFFS = (0, 1)                           # Limit 0 / 1 Tick vor dem POI (Anlaufseite)
STOPS = (6, 10)
MODES = ("NONE", "OF12", "OF20", "AGG12")
EXITS = {"R1": (1.0, 1800), "R2": (2.0, 1800), "R3": (3.0, 3600)}
EXS = tuple(EXITS)
COMBOS = [(o, s, m, e) for o in OFFS for s in STOPS for m in MODES for e in EXS]      # 48
FEATS = ("c_pdhl", "c_pdc", "c_pdva", "c_pwva", "c_on", "multi", "vwap_f", "trend_f", "open90", "hvn", "bub_att", "dlt_att", "fast")
AGG_A, ABS_K = 1.5, 2.0
FOLDS = s17.FOLDS
MIN_TRADES_PER_YEAR = 50
N_NULL = 1000


# --------------------------------------------------------------------------------------------- Simulator (Regeln wie fastexec)
def sim(T, side: int, fi: int, P: int, stop: int, target: int, end_ts: int, check_ts: int | None, slip: int, tv: float, fee: float):
    """Position ab Fill-Index fi zum Preis P. Stop: Marktausstieg min(p, stop) - slip. Ziel: Limit, gefuellt bei Durchhandeln um
    1 Tick, Preis = Ziel. Zeit/Pruef-Ausstieg: Markt, Preis - slip. Reihenfolge bei Gleichstand: Zeitgrenze, Stop, Ziel, Pruefung."""
    n = T.n; start = fi + 1
    if start >= n:
        return None
    e = min(n, int(np.searchsorted(T.t, end_ts, "left")) + 1)
    seg = T.p[start:e]; tsg = T.t[start:e]
    hits = {}
    k = np.flatnonzero(tsg >= end_ts)
    if len(k):
        hits["time"] = int(k[0])
    ks = np.flatnonzero(seg <= stop) if side > 0 else np.flatnonzero(seg >= stop)
    if len(ks):
        hits["stop"] = int(ks[0])
    kt = np.flatnonzero(seg >= target + 1) if side > 0 else np.flatnonzero(seg <= target - 1)
    if len(kt):
        hits["target"] = int(kt[0])
    if check_ts is not None:
        kc = np.flatnonzero(tsg >= check_ts)
        if len(kc):
            hits["check"] = int(kc[0])
    if not hits:
        j = e - 1 if e - 1 > fi else fi; px = int(T.p[j]) - side * slip; why = "end"
    else:
        km = min(hits.values())
        why = next(w for w in ("time", "stop", "target", "check") if hits.get(w) == km)
        j = start + km; pj = int(T.p[j])
        if why == "stop":
            px = (min(pj, stop) - slip) if side > 0 else (max(pj, stop) + slip)
        elif why == "target":
            px = target
        else:
            px = pj - side * slip
    gross = (px - P) * side
    return (round(gross * tv - 2 * fee, 4), int(T.t[fi]), int(T.t[j]), int(gross), why)


def prep(T, fi: int, end_ts: int):
    """Pfad nach dem Fill bis end_ts (inkl. erstem Trade >= end_ts) mit laufendem Minimum/Maximum fuer Binaersuche."""
    start = fi + 1
    if start >= T.n:
        return None
    e = min(T.n, int(np.searchsorted(T.t, end_ts, "left")) + 1)
    seg = T.p[start:e]
    return {"fi": fi, "start": start, "seg": seg, "tsg": T.t[start:e], "nrmin": -np.minimum.accumulate(seg),
            "rmax": np.maximum.accumulate(seg)}


def sim_fast(T, pp, side: int, P: int, stop: int, target: int, end_ts: int, check_ts: int | None, slip: int, tv: float, fee: float):
    """Gleiche Regeln und Ergebnisse wie sim(); pp aus prep() mit end_ts >= diesem end_ts."""
    if pp is None:
        return None
    seg, tsg, n = pp["seg"], pp["tsg"], len(pp["seg"])
    k_time = int(np.searchsorted(tsg, end_ts, "left"))
    if side > 0:
        k_stop = int(np.searchsorted(pp["nrmin"], -stop, "left")); k_tgt = int(np.searchsorted(pp["rmax"], target + 1, "left"))
    else:
        k_stop = int(np.searchsorted(pp["rmax"], stop, "left")); k_tgt = int(np.searchsorted(pp["nrmin"], -(target - 1), "left"))
    k_chk = int(np.searchsorted(tsg, check_ts, "left")) if check_ts is not None else n
    hits = [(k, w) for k, w in ((k_time, "time"), (k_stop, "stop"), (k_tgt, "target"), (k_chk, "check")) if k < n]
    if not hits:
        e_last = int(np.searchsorted(tsg, end_ts, "left"))
        j = pp["start"] + min(e_last, n) - 1 if n else pp["fi"]
        j = max(j, pp["fi"]); px = int(T.p[j]) - side * slip; why = "end"
    else:
        km = min(k for k, _ in hits)
        why = next(w for k, w in hits if k == km)
        j = pp["start"] + km; pj = int(T.p[j])
        if why == "stop":
            px = (min(pj, stop) - slip) if side > 0 else (max(pj, stop) + slip)
        elif why == "target":
            px = target
        else:
            px = pj - side * slip
    gross = (px - P) * side
    return (round(gross * tv - 2 * fee, 4), int(T.t[pp["fi"]]), int(T.t[j]), int(gross), why)


# --------------------------------------------------------------------------------------------- Limit-Ereignisse
def _first(p: np.ndarray, i: int, pred) -> int:
    """Erster Index >= i mit pred(p[k]) (Suche in wachsenden Bloecken); -1, wenn keiner."""
    n = len(p); step = 2048
    while i < n:
        k = np.flatnonzero(pred(p[i:i + step]))
        if len(k):
            return i + int(k[0])
        i += step; step *= 2
    return -1


def limit_events(T, L: int, w: np.ndarray, off: int, thr: int) -> list[tuple]:
    """Tick-genau: armiert, wenn |p - L| >= ARM (danach REARM); Limit P = L + ap*off; Fill beim ersten Trade p <= P - thr (Long).
    Beruehrung ausserhalb des Fensters entwaffnet ohne Ereignis. -> [(fill_index, side, P)]"""
    out = []; p = T.p; i = 0; need = ARM; cnt = 0
    while cnt < MAX_PER_LEVEL:
        a = _first(p, i, lambda x: np.abs(x - L) >= need)
        if a < 0:
            break
        ap = 1 if p[a] > L else -1
        P = L + ap * off
        tch = _first(p, a, lambda x: (x - P) * ap <= 0)
        if tch < 0:
            break
        if not w[tch]:
            i = tch + 1; need = REARM; continue
        fi = _first(p, tch, lambda x: (x - P) * ap <= -thr)
        if fi < 0:
            break
        # fuellt nur, wenn das Durchhandeln vor einem neuen Wegfall >= REARM passiert (sonst neues Ereignis spaeter)
        back = np.flatnonzero(np.abs(p[tch:fi + 1] - L) >= REARM)
        if len(back):
            i = tch + int(back[0]); need = REARM; continue
        if w[fi]:
            out.append((fi, ap, P)); cnt += 1
        i = fi + 1; need = REARM
    return out


def confirm_ts(T, B, fu, fd, dm, fi: int, side: int, need_abs: bool) -> int | None:
    """None = bestaetigt (halten); sonst Zeitpunkt (Entscheidung der 3. Kerze nach der Fill-Kerze) fuer den Marktausstieg."""
    j0 = int(B.bar_of[fi]); last = min(j0 + 3, B.n - 1)
    seen_abs = False
    for j in range(j0, last + 1):
        if B.dec[j] < 0:
            return None
        if j > j0 and side * int(B.delta[j]) >= AGG_A * dm[j] > 0 and side * (int(B.c[j]) - int(B.o[j])) > 0 and (seen_abs or not need_abs):
            return None
        if (side > 0 and fd[j] and not fu[j]) or (side < 0 and fu[j] and not fd[j]):
            seen_abs = True
    k = int(B.dec[last])
    return int(T.t[k]) + LAT_NS if k >= 0 else None


def day_events(T, rb: dict, hist, mean20, tv: float, fee: float) -> dict:
    d = T.day; s0 = bars1m.session_start_ns(d); flat = b6.flat_ns(d)
    ctx = hist.h14.ctx(d); extra = {}
    if hist.pdc and hist.pdc[0] == s14.s7.prev_trading_day(d):
        extra["pdc"] = hist.pdc[1]
    on = (T.t >= s0) & (T.t < b6.et_ns(d, 9, 30))
    if on.sum() > 100:
        extra["on"] = (int(T.p[on].max()), int(T.p[on].min()))
    plist = s17.pois(ctx, extra)
    hvnz = []
    if hist.pd_prof and hist.pd_prof[0] == s14.s7.prev_trading_day(d):
        prof = hist.pd_prof[1]; ps = np.array(sorted(prof)); lo = int(ps[0])
        raw = np.zeros(int(ps[-1]) - lo + 1); pres = np.zeros(len(raw), bool); raw[ps - lo] = [prof[q] for q in ps]; pres[ps - lo] = True
        hvnz = [(bot, top) for bot, top, _ in s14.hvn_zones(lo, raw, pres, 70)]
    w = s14.in_win(d, T.t)
    en, gv, gs = s14.bubbles(T); tsb = T.t[en] if len(en) else np.zeros(0, np.int64)
    q = ctx.get("bq0.999"); qthr = max(20.0, q) if q is not None else None
    m = T.t >= s0
    pv = np.cumsum(np.where(m, T.p * T.v, 0).astype(np.float64)); vv = np.cumsum(np.where(m, T.v, 0).astype(np.float64))
    with np.errstate(invalid="ignore", divide="ignore"):
        vw = np.where(vv > 0, pv / vv, T.p.astype(float))
    sv = np.where(T.s > 0, T.v, np.where(T.s < 0, -T.v, 0)); csv = np.concatenate(([0], np.cumsum(sv)))
    mg = {}
    for R in (12, 20):
        B = rb[R]; car = hist.carry[R]
        thr = s14.roll_thr(B.cn, B.cs, B.css, None if car is None else car[:3], 100, ABS_K)
        fu, fd = s14.abs_flags(B, thr, 0)
        mg[R] = (B, fu, fd, s17.rolling_mean_abs_delta(B, car))
    levels = [(L, c, 0) for L, c in plist] + [(L + sh, c, 1) for L, c in plist for sh in (SHADOW, -SHADOW)]
    rows = []
    for L, _, shadow in levels:
        for off in OFFS:
            ev1 = limit_events(T, L, w, off, 1); ev2 = limit_events(T, L, w, off, 2)
            for n1, (fi, side, P) in enumerate(ev1):
                t0 = int(T.t[fi])
                cls = s17.class_flags(L, plist) if not shadow else set()
                a60 = int(np.searchsorted(T.t, t0 - 60 * NS, "left"))
                b0_ = int(np.searchsorted(tsb, t0 - 60 * NS, "left")); b1_ = int(np.searchsorted(tsb, t0, "right"))
                p30 = T.before(t0 - 30 * MIN_NS); p5 = T.before(t0 - 5 * MIN_NS)
                ft = {"c_pdhl": "PDHL" in cls, "c_pdc": "PDC" in cls, "c_pdva": "PDVA" in cls, "c_pwva": "PWVA" in cls,
                      "c_on": "ON" in cls, "multi": len(cls) >= 2, "vwap_f": side * (float(P) - float(vw[fi])) > 0,
                      "trend_f": p30 >= 0 and side * (int(T.p[fi]) - int(T.p[p30])) > 0,
                      "open90": t0 < b6.et_ns(d, 11, 0), "hvn": any(bot - 4 <= L <= top + 4 for bot, top in hvnz),
                      "bub_att": qthr is not None and bool(((gs[b0_:b1_] == -side) & (gv[b0_:b1_] >= qthr)).any()),
                      "dlt_att": side * int(csv[fi + 1] - csv[a60]) < 0,
                      "fast": mean20 is not None and p5 >= 0 and abs(int(T.p[fi]) - int(T.p[p5])) >= 0.15 * mean20}
                chk = {"NONE": None}
                for mode, R, need in (("OF12", 12, True), ("OF20", 20, True), ("AGG12", 12, False)):
                    B, fu, fd, dm = mg[R]; chk[mode] = confirm_ts(T, B, fu, fd, dm, fi, side, need)
                nxt = ev1[n1 + 1][0] if n1 + 1 < len(ev1) else T.n
                e2 = next((e for e in ev2 if e[1] == side and e[2] == P and fi <= e[0] < nxt), None)
                hmax = max(h for _, h in EXITS.values())
                pp1 = prep(T, fi, min(t0 + hmax * NS, flat))
                pp2 = prep(T, e2[0], min(int(T.t[e2[0]]) + hmax * NS, flat)) if e2 else None
                res1, res2 = [], []
                for o, s, mode, ex in COMBOS:
                    if o != off:
                        continue
                    r, hold = EXITS[ex]
                    stop = P - side * s; tgt = P + side * int(round(r * s))
                    res1.append(sim_fast(T, pp1, side, P, stop, tgt, min(t0 + hold * NS, flat), chk[mode], 1, tv, fee))
                    if e2:
                        f2 = e2[0]; t2 = int(T.t[f2])
                        c2 = chk[mode] if chk[mode] is None or chk[mode] > t2 else t2 + LAT_NS
                        res2.append(sim_fast(T, pp2, side, P, stop, tgt, min(t2 + hold * NS, flat), c2, 2, tv, fee))
                    else:
                        res2.append(None)
                rows.append({"off": off, "fi": int(fi), "ts": t0, "side": int(side), "shadow": shadow, "L": int(L),
                             "bits": sum(1 << j for j, nm in enumerate(FEATS) if ft[nm]), "r1": res1, "r2": res2})
    return {"day": d, "events": rows, "grid": s12.session_grid(T, s0, flat), "s0": int(s0)}


def _guard_ok():
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")
    for nm in (LOCK_NAME, s14.LOCK_NAME, s17.LOCK_NAME):
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"{nm} nicht eingefroren oder geaendert: {v}")


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = s14._chunk_days(a.chunk, a.chunks, DEV)
    with rgd.ResearchGuard(f"study18-{a.chunk}", f"GENESIS Studie 18 Teil {a.chunk + 1}/{a.chunks}") as g:
        hist = s17.Hist17(); allk = warm + days; ranges = []
        for k, day in enumerate(allk):
            pth = os.path.join(out, f"{day}.pkl")
            g.check(); t0 = time.time()
            T = s14._load_ticks(g, day)
            rb = {R: s14.Bars(T, s14.range_ids(T.p, R), True) for R in (12, 20)}
            mean20 = float(np.mean(ranges[-20:])) if len(ranges) >= 20 else None
            if k >= len(warm) and not os.path.exists(pth):
                res = day_events(T, rb, hist, mean20, tv, fee)
                with open(pth + ".tmp", "wb") as fh:
                    pickle.dump(res, fh)
                os.replace(pth + ".tmp", pth)
            mm = (T.t >= b6.et_ns(day, 9, 30)) & (T.t < b6.et_ns(day, 16, 0))
            if mm.sum() >= 1000:
                ranges.append(int(T.p[mm].max()) - int(T.p[mm].min()))
            hist.update(T, rb); hist.k += 1
            del T, rb
            if k % 10 == 0:
                print(f"[run{a.chunk}] {day} {k + 1}/{len(allk)} {time.time() - t0:.2f}s", flush=True)
    print("RUN_DONE", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Walk-Forward
def load_table(out: str) -> dict:
    days = [d for d in s14._load(out, "days") if DEV[0] <= d["day"] <= DEV[1]]
    C = len(COMBOS) // len(OFFS)
    cols = defaultdict(list)
    for di, d in enumerate(days):
        for r in d["events"]:
            r1 = [x if x is not None else (np.nan, 0, 0, 0, "") for x in r["r1"]]
            r2 = [x if x is not None else (np.nan, 0, 0, 0, "") for x in r["r2"]]
            for nm, v in (("dayi", di), ("off", r["off"]), ("ts", r["ts"]), ("side", r["side"]), ("shadow", r["shadow"]),
                          ("bits", r["bits"])):
                cols[nm].append(v)
            cols["net1"].append([x[0] for x in r1]); cols["ent"].append([x[1] for x in r1]); cols["ext"].append([x[2] for x in r1])
            cols["net2"].append([x[0] for x in r2])
    bits = np.array(cols["bits"], dtype=np.int64)
    M = np.stack([(bits >> j) & 1 == 1 for j in range(len(FEATS))], axis=1) if len(bits) else np.zeros((0, len(FEATS)), bool)
    tab = {k: np.array(cols[k], dtype=np.int64) for k in ("dayi", "off", "ts", "side", "shadow")}
    tab.update({"M": M, "net1": np.array(cols["net1"], dtype=float).reshape(-1, C), "net2": np.array(cols["net2"], dtype=float).reshape(-1, C),
                "ent": np.array(cols["ent"], dtype=np.int64).reshape(-1, C), "ext": np.array(cols["ext"], dtype=np.int64).reshape(-1, C),
                "days": [d["day"] for d in days], "grid": {d["day"]: d["grid"] for d in days}, "s0": {d["day"]: d["s0"] for d in days},
                "nDays": len(days)})
    return tab


def col_of(combo: int) -> tuple[int, int]:
    o, s, m, e = COMBOS[combo]
    return o, [(s_, m_, e_) for s_ in STOPS for m_ in MODES for e_ in EXS].index((s, m, e))


def name(rule, combo) -> str:
    o, s, m, e = COMBOS[combo]
    return f"off{o}|s{s}|{m}|{e}|" + ("&".join(("" if v else "!") + FEATS[j] for j, v in rule) or "ohneFilter")


def pick(tab, day_set, rule, combo, shadow=0, key="net1"):
    o, c = col_of(combo)
    ev = np.flatnonzero(np.isin(tab["dayi"], day_set) & (tab["off"] == o) & (tab["shadow"] == shadow))
    msk = s17.rule_mask(tab["M"][ev], rule) & ~np.isnan(tab[key][ev, c])
    idx = ev[msk]; idx = idx[np.lexsort((tab["ts"][idx], tab["dayi"][idx]))]
    return s17.nonoverlap(idx, tab["ent"][:, c], tab["ext"][:, c], tab["dayi"]), c


def train_scores(tab, trd, R):
    nd = len(trd); remap = np.full(tab["nDays"], -1); remap[trd] = np.arange(nd)
    base = np.isin(tab["dayi"], trd) & (tab["shadow"] == 0)
    out = []
    for ri, rule in enumerate(R):
        mr = s17.rule_mask(tab["M"], rule) & base
        if mr.sum() < 20:
            continue
        for ci in range(len(COMBOS)):
            o, c = col_of(ci)
            ev = np.flatnonzero(mr & (tab["off"] == o) & ~np.isnan(tab["net1"][:, c]))
            if len(ev) < 20:
                continue
            ev = ev[np.lexsort((tab["ts"][ev], tab["dayi"][ev]))]
            idx = s17.nonoverlap(ev, tab["ent"][:, c], tab["ext"][:, c], tab["dayi"]); x = tab["net1"][idx, c]
            if len(x) < 20:
                continue
            dsum = np.bincount(remap[tab["dayi"][idx]], weights=x, minlength=nd); sd = dsum.std(ddof=1)
            t = float(dsum.mean() / sd * math.sqrt(nd)) if sd > 0 else 0.0
            ws, ls = x[x > 0].sum(), -x[x <= 0].sum()
            out.append((t, int(len(x)), float(x.sum()), float(ws / ls) if ls > 0 else float("inf"), ri, ci))
    return out


def cmd_report(a) -> int:
    import pulse_p1 as p1
    import research_register as rr
    tv, fee = b6._cost()
    tab = load_table(a.out); days = np.array(tab["days"])
    F = range(len(FEATS)); R = [()]
    for r in (1, 2):
        for fs in itertools.combinations(F, r):
            for vals in itertools.product((1, 0), repeat=r):
                R.append(tuple(zip(fs, vals)))
    rng = np.random.default_rng(18)
    folds, sel, null_all, oos_daily = [], [], np.zeros(N_NULL), []
    shadow_net = 0.0; stress = 0.0
    for tr, te in FOLDS:
        trd = np.flatnonzero((days >= tr[0]) & (days <= tr[1])); ted = np.flatnonzero((days >= te[0]) & (days <= te[1]))
        sc = train_scores(tab, trd, R)
        elig = [s for s in sc if s[1] >= MIN_TRADES_PER_YEAR * len(trd) / 252.0 and s[3] >= 1.10 and s[2] > 0]
        fold = {"train": tr, "test": te, "nScored": len(sc), "nEligible": len(elig), "selected": None}
        dsum = np.zeros(len(ted)); remap = {d: k for k, d in enumerate(ted)}
        if elig:
            best = max(elig); rule, ci = R[best[4]], best[5]
            idx, c = pick(tab, ted, rule, ci); x = tab["net1"][idx, c]
            i2, c2 = pick(tab, ted, rule, ci, key="net2"); x2 = tab["net2"][i2, c2]
            ish, _ = pick(tab, ted, rule, ci, shadow=1); xsh = tab["net1"][ish, c]
            shadow_net += float(xsh.sum()); stress += float(x2.sum())
            fold.update({"selected": name(rule, ci), "trainStats": {"t": round(best[0], 3), "trades": best[1], "net": round(best[2], 2),
                                                                    "pf": round(best[3], 3)},
                         "oos": {"trades": int(len(x)), "net": round(float(x.sum()), 2), "pf": s17.pf(x), "stressTrades": int(len(x2)),
                                 "stressNet": round(float(x2.sum()), 2), "shadowTrades": int(len(xsh)), "shadowNet": round(float(xsh.sum()), 2)},
                         "top10Train": []})
            for s_ in sorted(elig, reverse=True)[:10]:
                j, cc = pick(tab, ted, R[s_[4]], s_[5]); y = tab["net1"][j, cc]
                fold["top10Train"].append({"rule": name(R[s_[4]], s_[5]), "trainT": round(s_[0], 3), "trainTrades": s_[1],
                                           "trainNet": round(s_[2], 2), "oosTrades": int(len(y)), "oosNet": round(float(y.sum()), 2)})
            cache = {}
            for z, pk in enumerate(rng.integers(0, len(elig), N_NULL)):
                if pk not in cache:
                    j, cc = pick(tab, ted, R[elig[pk][4]], elig[pk][5]); cache[pk] = float(tab["net1"][j, cc].sum())
                null_all[z] += cache[pk]
            for qd in idx:
                dsum[remap[tab["dayi"][qd]]] += tab["net1"][qd, c]
            sel += [(int(qd), c) for qd in idx]
        oos_daily.append(dsum); folds.append(fold)
    xs = np.array([tab["net1"][q, c] for q, c in sel]); dn = np.concatenate(oos_daily); real = float(xs.sum()) if len(xs) else 0.0
    by_year = defaultdict(float)
    for q, c in sel:
        by_year[tab["days"][tab["dayi"][q]][:4]] += tab["net1"][q, c]
    grids = np.vstack([tab["grid"][d] for d in tab["days"]]); ex_tot, nb, ex_day = 0.0, 0, defaultdict(float)
    for q, c in sel:
        d = tab["days"][tab["dayi"][q]]; s0 = tab["s0"][d]; side = int(tab["side"][q])
        tm = int((tab["ent"][q, c] - s0) // MIN_NS); xm = int(math.ceil((tab["ext"][q, c] - s0) / MIN_NS))
        if 0 <= tm < grids.shape[1] and tm < xm < grids.shape[1]:
            dd = grids[:, xm] - grids[:, tm]; dd = dd[~np.isnan(dd)]
            if len(dd):
                bl = float(np.mean((side * dd - 2) * tv - 2 * fee)); ex_tot += tab["net1"][q, c] - bl; ex_day[tab["dayi"][q]] += tab["net1"][q, c] - bl; nb += 1
    test_days = [d for _, te in FOLDS for d in np.flatnonzero((days >= te[0]) & (days <= te[1]))]
    exd = np.array([ex_day.get(d, 0.0) for d in test_days]); p_beta = float(p1.block_boot_p(exd)) if nb else float("nan")
    p_boot = float(p1.block_boot_p(dn)) if len(dn) > 10 and len(xs) else float("nan")
    gate = {"trades>=100": len(xs) >= 100, "pf(L1)>=1.15": (s17.pf(xs) or 0) >= 1.15, "netStressL2>0": stress > 0,
            "jedesOOSJahr>0": len(by_year) == 3 and all(v > 0 for v in by_year.values()),
            "bootstrap_p<0.05": not math.isnan(p_boot) and p_boot < 0.05,
            "zufallsRegel_p<0.10": bool(len(xs)) and float(np.mean(null_all >= real)) < 0.10,
            "POI>Schatten": bool(len(xs)) and real > shadow_net,
            "beta:excess>0&p<0.10": ex_tot > 0 and not math.isnan(p_beta) and p_beta < 0.10}
    # beschreibend: ohne Filter je Kombination, ganze DEV, POI vs. Schatten
    allidx = np.arange(tab["nDays"]); desc = {}
    for ci in range(len(COMBOS)):
        j, c = pick(tab, allidx, (), ci); y = tab["net1"][j, c]; js, _ = pick(tab, allidx, (), ci, shadow=1); ysh = tab["net1"][js, c]
        desc[name((), ci)] = {"trades": int(len(y)), "net": round(float(y.sum()), 2), "pf": s17.pf(y),
                              "shadowTrades": int(len(ysh)), "shadowNet": round(float(ysh.sum()), 2), "shadowPf": s17.pf(ysh)}
    rep = {"study": "GENESIS Studie 18 (Limit am POI, Orderflow-Management, Walk-Forward)", "protocol": "docs/genesis/STUDY18_PROTOKOLL.md",
           "events": int((tab["shadow"] == 0).sum()), "shadowEvents": int((tab["shadow"] == 1).sum()), "days": tab["nDays"],
           "rulesPerFold": len(R) * len(COMBOS), "folds": folds,
           "oos": {"trades": int(len(xs)), "netL1": round(real, 2), "netStressL2": round(stress, 2), "pfL1": s17.pf(xs),
                   "shadowNetSameRules": round(shadow_net, 2), "byYear": {k: round(v, 2) for k, v in sorted(by_year.items())},
                   "dayMetrics": p1.day_metrics(dn) if len(dn) else {}, "pBoot": None if math.isnan(p_boot) else round(p_boot, 4),
                   "pRandomRule": round(float(np.mean(null_all >= real)), 4),
                   "beta": {"excessNetL1": round(ex_tot, 2), "trades": nb, "pBoot": None if math.isnan(p_beta) else round(p_beta, 4)}},
           "gate": gate, "pass": all(gate.values()), "noFilterAllDEV_descriptive": desc}
    with open(os.path.join(a.out, "study18_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({k: rep[k] for k in ("oos", "gate", "pass")}, indent=1, default=float))
    for f in folds:
        print(f["test"], f.get("selected"), f.get("trainStats"), f.get("oos"))
    if a.log:
        prm = {"protocol": "STUDY18_PROTOKOLL.md", "engine": "Limit-Simulator (Regeln wie fastexec), Fill bei Durchhandeln 1 Tick",
               "rulesPerFold": rep["rulesPerFold"], "selection": "Walk-Forward 3 Folds"}
        recs = [("STUDY18/POI-LIMIT", "|".join(str(f.get("selected")) for f in folds), prm, DEV[0], DEV[1], "development",
                 {"trades": rep["oos"]["trades"], "net": rep["oos"]["netL1"], "pf": rep["oos"]["pfL1"], "pass": rep["pass"],
                  "gridConfigsInFamily": rep["rulesPerFold"]})]
        n = s12._locked_append(recs)
        print(f"log: {n} -> {n + len(recs)}")
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--out", default=OUT); r.add_argument("--chunk", type=int, default=0)
    r.add_argument("--chunks", type=int, default=1)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    raise SystemExit(main())
