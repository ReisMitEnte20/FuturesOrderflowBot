"""GENESIS Studie 20 – POI-Absorption mit FRUEHEM Einstieg (Delta kippt innerhalb der Kerze), Zeit-Ausstieg, Tagestrend.

Protokoll (vorab registriert, eingefroren): docs/genesis/STUDY20_PROTOKOLL.md
  python study20.py run    --chunk K --chunks N [--out DIR]
  python study20.py report [--out DIR] [--log]
Unterschied zu Studie 17 (Nutzer-Idee nach Sichtung der Beispiel-Charts): Einstieg NICHT am Schluss der Aggressionskerze,
sondern am ersten Trade einer der 3 Folgekerzen nach der Absorption, an dem das laufende Kerzen-Delta in Fade-Richtung
>= a x mittleres |Delta| der vorherigen 50 Kerzen ist und der Kurs auf der Fade-Seite der Kerzeneroeffnung liegt.
Wird der Absorptionsdocht vorher durchhandelt -> Ereignis verworfen. Ausstiege R1, R2, T15 (Zeit, Stop am Docht).
Neues Merkmal day_f: Kurs beim Einstieg auf der Fade-Seite der RTH-Eroeffnung (Tagestrend in Trade-Richtung).
Bausteine unveraendert aus study14/15/17 (importiert). Nur Forschung, keine Orders.
HINWEIS: DEV 2021-2024H1 ist durch die Studien 4-19 stark genutzt -> ein Bestehen ist hoechstens ein Kandidat fuer VAL
(nur mit Freigabe des Nutzers).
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
import study15 as s15  # noqa: E402  (G26-Gutschrift)
import study17 as s17  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
OUT = os.environ.get("FOB_STUDY20_OUT", "A:/FOB-Data/_state/research/study20")
LOCK_NAME = "STUDY20_PROTOKOLL.lock.json"
CREDIT_RT = s15.G26_CREDIT_TICKS_RT
RANGES = s17.RANGES
BASES = s17.BASES                                                      # 12 (R, k, a) wie Studie 17
EXS = ("R1", "R2", "T15")
COMBOS = [(b, e) for b in range(len(BASES)) for e in range(len(EXS))]  # 36
FEATS = s17.FEATS + ("day_f",)                                         # 14
FOLDS = s17.FOLDS
MIN_TRADES_PER_YEAR = 50
N_NULL = 1000
DEFAULT = (BASES.index((20, 2.0, 1.5)), EXS.index("R2"))
LOOK = 3                                                               # Folgekerzen fuer den Einstieg


def early_entry(T, B, sv, ja: int, side: int, a: float, dm: np.ndarray):
    """-> (k, jj) erster Einstiegs-Trade oder None. Nur Trades bis k werden benutzt (kein Vorgriff)."""
    wick = int(B.l[ja]) if side > 0 else int(B.h[ja])
    for jj in range(ja + 1, min(ja + 1 + LOOK, B.n)):
        i0, i1 = int(B.i0[jj]), int(B.i1[jj])
        p = T.p[i0:i1 + 1].astype(np.int64)
        brk = np.flatnonzero(side * (p - wick) < 0)
        thr = a * dm[jj]
        hit = np.zeros(0, np.int64)
        if np.isfinite(thr) and thr > 0:
            cum = np.cumsum(side * sv[i0:i1 + 1])
            hit = np.flatnonzero((cum >= thr) & (side * (p - int(B.o[jj])) > 0))
        if len(brk) and (not len(hit) or brk[0] <= hit[0]):
            return None                                                # Docht durchhandelt -> Absorption gescheitert
        if len(hit):
            return i0 + int(hit[0]), jj
    return None


def find_events(T, B, fu, fd, dm: np.ndarray, a: float, plist: list, sv: np.ndarray, day: str) -> list[tuple]:
    """-> [(k, f, ja, L, jj)]. Beruehrung/Armierung/Absorption exakt wie Studie 17, Einstieg frueh (early_entry)."""
    ev = []
    ok = B.dec >= 0; w_bar = np.zeros(B.n, bool); w_bar[ok] = s14.in_win(day, T.t[B.dec[ok]])
    for L, _ in plist:
        armed, side, n, far_ok = False, 0, 0, True
        j = 0
        while j < B.n - 1 and n < s17.MAX_PER_LEVEL:
            h, l = int(B.h[j]), int(B.l[j])
            if l > L + (s17.ARM if far_ok else s17.REARM):
                armed, side = True, 1
            elif h < L - (s17.ARM if far_ok else s17.REARM):
                armed, side = True, -1
            if armed and l <= L + s17.TOL and h >= L - s17.TOL and w_bar[j]:
                armed = False; far_ok = False
                hit = None
                for ja in range(j, min(j + 3, B.n - 1)):
                    if int(B.l[ja]) > L + 4 or int(B.h[ja]) < L - 4:
                        continue
                    if (side > 0 and fd[ja] and not fu[ja]) or (side < 0 and fu[ja] and not fd[ja]):
                        hit = ja; break
                if hit is not None:
                    r = early_entry(T, B, sv, hit, side, a, dm)
                    if r is not None and s14.in_win(day, T.t[[r[0]]])[0]:
                        ev.append((r[0], side, hit, L, r[1])); n += 1
                j = max(j + 1, hit + 1 if hit is not None else j + 1)
                continue
            j += 1
    seen = {}
    for k, f, ja, L, jj in sorted(ev):
        seen.setdefault((k, f), (k, f, ja, L, jj))
    return list(seen.values())


def ev_features(T, B, k, jj, f, ja, L, plist, cvd, vw, bub, qthr, hvnz, day, rth_open) -> dict:
    """Wie study17.ev_features, aber mit dem echten Einstiegs-Trade k (Bubble-Fenster nur bis k) + day_f."""
    cls = s17.class_flags(L, plist)
    lo20 = max(0, ja - 20)
    if f > 0:
        div = ja > lo20 and int(B.l[ja]) <= int(B.l[lo20:ja].min()) and cvd[ja] > cvd[lo20:ja].min()
    else:
        div = ja > lo20 and int(B.h[ja]) >= int(B.h[lo20:ja].max()) and cvd[ja] < cvd[lo20:ja].max()
    en, gv, gs, _ = bub
    if qthr is not None:
        a0 = int(np.searchsorted(en, B.i0[ja], "left")); a1 = int(np.searchsorted(en, B.i1[ja], "right"))
        c0 = int(np.searchsorted(en, B.i0[jj], "left")); c1 = int(np.searchsorted(en, k, "right"))
        b_att = bool(((gs[a0:a1] == -f) & (gv[a0:a1] >= qthr)).any()); b_agg = bool(((gs[c0:c1] == f) & (gv[c0:c1] >= qthr)).any())
    else:
        b_att = b_agg = False
    p30 = T.before(T.t[k] - 30 * MIN_NS)
    return {"c_pdhl": "PDHL" in cls, "c_pdc": "PDC" in cls, "c_pdva": "PDVA" in cls, "c_pwva": "PWVA" in cls, "c_on": "ON" in cls,
            "multi": len(cls) >= 2, "cvd_div": bool(div), "vwap_f": f * (float(T.p[k]) - float(vw[k])) > 0,
            "hvn": any(bot - 4 <= L <= top + 4 for bot, top in hvnz), "bub_att": b_att, "bub_agg": b_agg,
            "trend_f": p30 >= 0 and f * (int(T.p[k]) - int(T.p[p30])) > 0, "open90": int(T.t[k]) < b6.et_ns(day, 11, 0),
            "day_f": rth_open is not None and f * (int(T.p[k]) - rth_open) > 0}


def day_events(T, rb: dict, hist, tv: float, fee: float) -> dict:
    d = T.day; s0 = bars1m.session_start_ns(d); flat = b6.flat_ns(d)
    ctx = hist.h14.ctx(d)
    extra = {}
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
    en, gv, gs = s14.bubbles(T); bub = (en, gv, gs, None)
    q = ctx.get("bq0.999"); qthr = max(20.0, q) if q is not None else None
    m = T.t >= s0
    pv = np.cumsum(np.where(m, T.p * T.v, 0).astype(np.float64)); vv = np.cumsum(np.where(m, T.v, 0).astype(np.float64))
    with np.errstate(invalid="ignore", divide="ignore"):
        vw = np.where(vv > 0, pv / vv, T.p.astype(float))
    r0 = int(np.searchsorted(T.t, b6.et_ns(d, 9, 30)))
    rth_open = int(T.p[r0]) if r0 < T.n else None
    sv = np.where(T.s > 0, T.v, np.where(T.s < 0, -T.v, 0)).astype(np.int64)
    rows = []
    for bi, (R, kk, a) in enumerate(BASES):
        B = rb[R]; car = hist.carry[R]
        thr = s14.roll_thr(B.cn, B.cs, B.css, None if car is None else car[:3], s17.ABS_L, kk)
        fu, fd = s14.abs_flags(B, thr, 0)
        dm = s17.rolling_mean_abs_delta(B, car)
        cvd = np.cumsum(B.delta)
        for k, f, ja, L, jj in find_events(T, B, fu, fd, dm, a, plist, sv, d):
            ft = ev_features(T, B, k, jj, f, ja, L, plist, cvd, vw, bub, qthr, hvnz, d, rth_open)
            stop_px = int(B.l[ja]) if f > 0 else int(B.h[ja])
            res, ctl = [], []
            for ex in EXS:
                c = s14.cand(k, f, ex, stop_px=stop_px, stop_ticks=1, ref=T.p[k])
                r = s14.execute(T, [c], 1, tv, fee, flat, "S20") if c else []
                res.append((r[0]["net"], r[0]["entry_ts"], r[0]["exit_ts"], r[0]["gross"], r[0]["fees"], int(r[0]["T"]), r[0]["dist"])
                           if r else None)
                if r:
                    c2 = {"i": k, "side": -f, "ex": ex, "dist": r[0]["dist"]}
                    r2 = s14.execute(T, [c2], 1, tv, fee, flat, "S20C")
                    ctl.append(r2[0]["net"] if r2 else 0.0)
                else:
                    ctl.append(None)
            rows.append({"b": bi, "k": int(k), "ts": int(T.t[k]), "f": int(f), "L": int(L),
                         "bits": sum(1 << j for j, nm in enumerate(FEATS) if ft[nm]), "res": res, "ctl": ctl})
    return {"day": d, "events": rows, "grid": s12.session_grid(T, s0, flat), "s0": int(s0), "nPoi": len(plist)}


def _guard_ok():
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")
    for nm in (LOCK_NAME, s14.LOCK_NAME, s15.LOCK_NAME, s17.LOCK_NAME):
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"{nm} nicht eingefroren oder geaendert: {v}")


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = s14._chunk_days(a.chunk, a.chunks, DEV)
    with rgd.ResearchGuard(f"study20-{a.chunk}", f"GENESIS Studie 20 Teil {a.chunk + 1}/{a.chunks}") as g:
        hist = s17.Hist17(); allk = warm + days
        for k, day in enumerate(allk):
            pth = os.path.join(out, f"{day}.pkl")
            g.check(); t0 = time.time()
            T = s14._load_ticks(g, day)
            rb = {R: s14.Bars(T, s14.range_ids(T.p, R), True) for R in RANGES}
            if k >= len(warm) and not os.path.exists(pth):
                res = day_events(T, rb, hist, tv, fee)
                with open(pth + ".tmp", "wb") as fh:
                    pickle.dump(res, fh)
                os.replace(pth + ".tmp", pth)
            hist.update(T, rb); hist.k += 1
            del T, rb
            if k % 10 == 0:
                print(f"[run{a.chunk}] {day} {k + 1}/{len(allk)} {time.time() - t0:.2f}s", flush=True)
    print("RUN_DONE", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Walk-Forward (wie Studie 17)

def load_table(out: str, tv: float) -> dict:
    days = [d for d in s14._load(out, "days") if DEV[0] <= d["day"] <= DEV[1]]
    cols = defaultdict(list)
    for di, d in enumerate(days):
        for r in d["events"]:
            row = [x if x is not None else (np.nan, 0, 0, 0, 0, 0, 0) for x in r["res"]]
            cols["dayi"].append(di); cols["b"].append(r["b"]); cols["bits"].append(r["bits"]); cols["ts"].append(r["ts"])
            cols["f"].append(r["f"]); cols["netS1"].append([x[0] for x in row]); cols["ent"].append([x[1] for x in row])
            cols["ext"].append([x[2] for x in row]); cols["sig"].append([x[5] for x in row])
            cols["ctl"].append([np.nan if x is None else x for x in r["ctl"]])
    bits = np.array(cols["bits"], dtype=np.int64)
    M = np.stack([(bits >> j) & 1 == 1 for j in range(len(FEATS))], axis=1) if len(bits) else np.zeros((0, len(FEATS)), bool)
    netS1 = np.array(cols["netS1"], dtype=float).reshape(-1, len(EXS))
    return {"days": [d["day"] for d in days], "grid": {d["day"]: d["grid"] for d in days}, "s0": {d["day"]: d["s0"] for d in days},
            "dayi": np.array(cols["dayi"], dtype=np.int64), "b": np.array(cols["b"], dtype=np.int64), "M": M,
            "ts": np.array(cols["ts"], dtype=np.int64), "f": np.array(cols["f"], dtype=np.int64),
            "netS1": netS1, "net": netS1 + CREDIT_RT * tv,
            "ent": np.array(cols["ent"], dtype=np.int64).reshape(-1, len(EXS)), "ext": np.array(cols["ext"], dtype=np.int64).reshape(-1, len(EXS)),
            "sig": np.array(cols["sig"], dtype=np.int64).reshape(-1, len(EXS)),
            "ctl": np.array(cols["ctl"], dtype=float).reshape(-1, len(EXS)) + CREDIT_RT * tv,
            "nDays": len(days)}


def rules() -> list[tuple]:
    """Kontext-Filter: keiner, ein Literal oder zwei Literale verschiedener Merkmale."""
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
    b, e = COMBOS[combo]; R, k, a = BASES[b]
    return f"R{R}|k{k}|a{a}|{EXS[e]}|" + ("&".join(("" if v else "!") + FEATS[j] for j, v in rule) or "ohneFilter")


def nonoverlap(idx, ent, ext, dayi):
    keep = []; last_exit = -1; last_day = -1
    for x in idx:
        if dayi[x] != last_day:
            last_exit = -1; last_day = dayi[x]
        if ent[x] <= last_exit:
            continue
        keep.append(x); last_exit = ext[x]
    return np.array(keep, dtype=np.int64)


def select_idx(tab, day_set, rule, combo):
    b, e = COMBOS[combo]
    ev = np.flatnonzero(np.isin(tab["dayi"], day_set) & (tab["b"] == b))
    m = rule_mask(tab["M"][ev], rule) & ~np.isnan(tab["net"][ev, e])
    idx = ev[m]; idx = idx[np.lexsort((tab["ts"][idx], tab["dayi"][idx]))]
    return nonoverlap(idx, tab["ent"][:, e], tab["ext"][:, e], tab["dayi"]), e


def train_scores(tab, trd, R):
    """Training mit Nicht-Ueberlappung (wie im Test). -> (t, trades, net, pf, rule_i, combo)."""
    nd = len(trd); remap = np.full(tab["nDays"], -1); remap[trd] = np.arange(nd)
    out = []
    evday = np.isin(tab["dayi"], trd)
    for ri, rule in enumerate(R):
        mr = rule_mask(tab["M"], rule) & evday
        if mr.sum() < 20:
            continue
        for c, (b, e) in enumerate(COMBOS):
            ev = np.flatnonzero(mr & (tab["b"] == b) & ~np.isnan(tab["net"][:, e]))
            if len(ev) < 20:
                continue
            ev = ev[np.lexsort((tab["ts"][ev], tab["dayi"][ev]))]
            idx = nonoverlap(ev, tab["ent"][:, e], tab["ext"][:, e], tab["dayi"])
            x = tab["net"][idx, e]
            if len(x) < 20:
                continue
            dsum = np.bincount(remap[tab["dayi"][idx]], weights=x, minlength=nd); sd = dsum.std(ddof=1)
            t = float(dsum.mean() / sd * math.sqrt(nd)) if sd > 0 else 0.0
            wsum, lsum = x[x > 0].sum(), -x[x <= 0].sum()
            out.append((t, int(len(x)), float(x.sum()), float(wsum / lsum) if lsum > 0 else float("inf"), ri, c))
    return out


def pf(x):
    return round(float(x[x > 0].sum() / -x[x <= 0].sum()), 3) if len(x) and (x <= 0).any() else None


def cmd_report(a) -> int:
    import pulse_p1 as p1
    import research_register as rr
    tv, fee = b6._cost()
    tab = load_table(a.out, tv); days = np.array(tab["days"]); R = rules()
    rng = np.random.default_rng(20)
    folds, sel_all, null_all, dir_all, oos_daily = [], [], np.zeros(N_NULL), np.zeros(N_NULL), []
    for tr, te in FOLDS:
        trd = np.flatnonzero((days >= tr[0]) & (days <= tr[1])); ted = np.flatnonzero((days >= te[0]) & (days <= te[1]))
        sc = train_scores(tab, trd, R)
        elig = [s for s in sc if s[1] >= MIN_TRADES_PER_YEAR * len(trd) / 252.0 and s[3] >= 1.10 and s[2] > 0]
        fold = {"train": tr, "test": te, "nScored": len(sc), "nEligible": len(elig)}
        dsum = np.zeros(len(ted)); remap = {d: k for k, d in enumerate(ted)}
        if elig:
            best = max(elig); rule, c = R[best[4]], best[5]
            idx, e = select_idx(tab, ted, rule, c); x = tab["net"][idx, e]
            fold.update({"selected": name(rule, c), "trainStats": {"t": round(best[0], 3), "trades": best[1], "net": round(best[2], 2),
                                                                   "pf": round(best[3], 3)},
                         "oos": {"trades": int(len(x)), "net": round(float(x.sum()), 2), "netS1": round(float(tab["netS1"][idx, e].sum()), 2),
                                 "pf": pf(x)}, "top10Train": []})
            for s in sorted(elig, reverse=True)[:10]:
                j, ee = select_idx(tab, ted, R[s[4]], s[5]); y = tab["net"][j, ee]
                fold["top10Train"].append({"rule": name(R[s[4]], s[5]), "trainT": round(s[0], 3), "trainTrades": s[1],
                                           "trainNet": round(s[2], 2), "oosTrades": int(len(y)), "oosNet": round(float(y.sum()), 2)})
            cache = {}
            for z, pk in enumerate(rng.integers(0, len(elig), N_NULL)):
                if pk not in cache:
                    j, ee = select_idx(tab, ted, R[elig[pk][4]], elig[pk][5]); cache[pk] = float(tab["net"][j, ee].sum())
                null_all[z] += cache[pk]
            xc = np.where(np.isnan(tab["ctl"][idx, e]), 0.0, tab["ctl"][idx, e])
            flip = rng.random((N_NULL, len(idx))) < 0.5
            dir_all += np.where(flip, xc[None, :], x[None, :]).sum(axis=1)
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
    grids = np.vstack([tab["grid"][d] for d in tab["days"]])
    ex_tot, nb, ex_day = 0.0, 0, defaultdict(float)
    for q, e in sel_all:
        d = tab["days"][tab["dayi"][q]]; s0 = tab["s0"][d]; side = int(tab["f"][q])
        tm = int((tab["sig"][q, e] - s0) // MIN_NS); xm = int(math.ceil((tab["ext"][q, e] - s0) / MIN_NS))
        if 0 <= tm < grids.shape[1] and tm < xm < grids.shape[1]:
            dd = grids[:, xm] - grids[:, tm]; dd = dd[~np.isnan(dd)]
            if len(dd):
                bl = float(np.mean((side * dd - 2) * tv - 2 * fee)); ex_tot += tab["netS1"][q, e] - bl
                ex_day[tab["dayi"][q]] += tab["netS1"][q, e] - bl; nb += 1
    test_days = [d for _, te in FOLDS for d in np.flatnonzero((days >= te[0]) & (days <= te[1]))]
    exd = np.array([ex_day.get(d, 0.0) for d in test_days]); p_beta = float(p1.block_boot_p(exd)) if nb else float("nan")
    p_boot = float(p1.block_boot_p(dn)) if len(dn) > 10 and len(xs) else float("nan")
    gate = {"trades>=100": len(xs) >= 100, "pf(S1G)>=1.15": (pf(xs) or 0) >= 1.15,
            "netS1>0(Stress)": bool(len(xs1) and xs1.sum() > 0),
            "jedesOOSJahr>0": len(by_year) == 3 and all(v > 0 for v in by_year.values()),
            "bootstrap_p<0.05": not math.isnan(p_boot) and p_boot < 0.05,
            "zufallsRegel_p<0.10": bool(len(xs)) and float(np.mean(null_all >= real)) < 0.10,
            "zufallsRichtung_p<0.10": bool(len(xs)) and float(np.mean(dir_all >= real)) < 0.10,
            "beta:excess>0&p<0.10": ex_tot > 0 and not math.isnan(p_beta) and p_beta < 0.10}
    # Beschreibend: Nutzer-naher Standard ohne Filter, ganze DEV je Jahr
    b0, e0 = DEFAULT
    dflt = {}
    for y in ("2021", "2022", "2023", "2024"):
        dd_ = np.flatnonzero(np.array([d[:4] == y for d in tab["days"]]))
        j, _ = select_idx(tab, dd_, (), COMBOS.index((b0, e0))); v = tab["net"][j, e0]
        dflt[y] = {"trades": int(len(v)), "net": round(float(v.sum()), 2), "pf": pf(v)}
    rep = {"study": "GENESIS Studie 20 (POI-Absorption, frueher Einstieg im Kerzen-Delta, Zeit-Ausstieg, Tagestrend, Walk-Forward)",
           "protocol": "docs/genesis/STUDY20_PROTOKOLL.md", "events": int(len(tab["M"])), "days": tab["nDays"],
           "rulesPerFold": len(R) * len(COMBOS),
           "eventsPerBase": {name((), COMBOS.index((b, 0))).rsplit("|", 2)[0]: int((tab["b"] == b).sum()) for b in range(len(BASES))},
           "featureRates": {nm: round(float(tab["M"][:, j].mean()), 4) for j, nm in enumerate(FEATS)} if len(tab["M"]) else {},
           "folds": folds,
           "oos": {"trades": int(len(xs)), "netS1G": round(real, 2), "netS1": round(float(xs1.sum()), 2) if len(xs1) else 0.0, "pfS1G": pf(xs),
                   "byYear": {k: round(v, 2) for k, v in sorted(by_year.items())}, "dayMetrics": p1.day_metrics(dn) if len(dn) else {},
                   "pBoot": None if math.isnan(p_boot) else round(p_boot, 4),
                   "pRandomRule": round(float(np.mean(null_all >= real)), 4), "pRandomDir": round(float(np.mean(dir_all >= real)), 4),
                   "beta": {"excessNetS1": round(ex_tot, 2), "trades": nb, "pBoot": None if math.isnan(p_beta) else round(p_beta, 4)}},
           "gate": gate, "pass": all(gate.values()), "defaultNoFilter_descriptive": {"config": name((), COMBOS.index((b0, e0))), **dflt}}
    with open(os.path.join(a.out, "study20_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({k: rep[k] for k in ("oos", "gate", "pass", "defaultNoFilter_descriptive")}, indent=1, default=float))
    for f in folds:
        print(f["test"], f.get("selected"), f.get("trainStats"), f.get("oos"))
    if a.log:
        prm = {"protocol": "STUDY20_PROTOKOLL.md", "engine": "fastexec tickgenau, Markt, Latenz 100 ms", "rulesPerFold": rep["rulesPerFold"],
               "selection": "Walk-Forward 3 Folds", "cost": "S1G primaer, S1 Stress"}
        recs = [("STUDY20/POI-ABS-EARLY", "|".join(str(f.get("selected")) for f in folds), prm, DEV[0], DEV[1], "development",
                 {"trades": rep["oos"]["trades"], "net": rep["oos"]["netS1G"], "pf": rep["oos"]["pfS1G"], "pass": rep["pass"],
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
