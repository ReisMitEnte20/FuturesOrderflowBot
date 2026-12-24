"""GENESIS Studie 16 – Kontext-Regelsuche an Zonen (Walk-Forward): Zone x Orderflow x Markt-Kontext, alles zusammen.

Protokoll (vorab registriert, eingefroren): docs/genesis/STUDY16_PROTOKOLL.md
  python study16.py run    --chunk K --chunks N [--out DIR]   Ereignisdatensatz: jede Zonenberuehrung (alle Quellen) mit 16 Merkmalen
                                                             und 6 tickgenau ausgefuehrten Ergebnissen (S1), ganze DEV
  python study16.py report [--out DIR] [--log]               Walk-Forward-Regelsuche (Konjunktionen <= 3 Bedingungen), OOS-Gate
Bausteine unveraendert aus study14.py / study15.py (beide eingefroren). Kein Bid/Ask, kein Orderbuch. Nur Forschung.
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

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
OUT = os.environ.get("FOB_STUDY16_OUT", "A:/FOB-Data/_state/research/study16")
LOCK_NAME = "STUDY16_PROTOKOLL.lock.json"
CREDIT_RT = s15.G26_CREDIT_TICKS_RT
DECIDE_S = 60                         # Entscheidung 60 s nach der Beruehrung
STOP_T = 6                            # Stop 6 Ticks hinter der Kante
EXS = ("R2", "R3", "T60")
DIRS = ("F", "B")                     # F = Fade (gegen den Anlauf), B = Durchbruch (mit dem Anlauf)
COMBOS = [(d, e) for d in DIRS for e in EXS]
SRC_FAM = {"HVN60": "hvn", "HVN240": "hvn", "HVN1440": "hvn", "PDV": "vp", "PDP": "vp", "PWV": "vp", "PWP": "vp",
           "LVN": "lvn", "VA5": "va5"}
FEATS = ("z_multi", "z_hvn", "z_vp", "z_lvn", "z_va5", "abs_f", "abs_b", "bub_att", "bub_fade", "dlt_f", "rej", "pen",
         "vwap_f", "trend_f", "open90", "hivol", "fast")
FOLDS = [(("2021-01-01", "2021-12-31"), ("2022-01-01", "2022-12-31")),
         (("2021-01-01", "2022-12-31"), ("2023-01-01", "2023-12-31")),
         (("2021-01-01", "2023-12-31"), ("2024-01-01", "2024-06-30"))]
MIN_TRADES_PER_YEAR = 60
N_NULL = 1000


# --------------------------------------------------------------------------------------------- Ereignisse
def pool_events(T, src: dict) -> list[dict]:
    """Alle Beruehrungen (ohne ZZ) zusammenfassen: gleiche Anlaufseite, <= 60 s nach dem ersten, Zone <= 4 Ticks -> ein Ereignis."""
    ev = sorted((t[0], t[1], t[2], t[3], nm) for nm, lst in src.items() if nm in SRC_FAM for t in lst)
    out = []
    for i, ap, near, far, nm in ev:
        lo, hi = min(near, far), max(near, far)
        merged = False
        for e in reversed(out):
            if T.t[i] - T.t[e["i"]] > 60 * NS:
                break
            if e["f"] == ap and e["lo"] - 4 <= hi and e["hi"] + 4 >= lo:
                e["fams"].add(SRC_FAM[nm]); merged = True; break
        if not merged:
            out.append({"i": int(i), "f": int(ap), "near": int(near), "far": int(far), "lo": int(lo), "hi": int(hi),
                        "fams": {SRC_FAM[nm]}})
    return out


def features(T, e: dict, k: int, B1, fl1, bub, qthr, vw: np.ndarray, rth0: int, mean20: float | None, day: str) -> dict:
    i, f, near, far, lo, hi = e["i"], e["f"], e["near"], e["far"], e["lo"], e["hi"]
    fu, fd = fl1
    ab_f = ab_b = False
    for j in range(int(B1.bar_of[i]), B1.n):
        dj = int(B1.dec[j])
        if dj < 0 or dj > k:
            break
        if B1.h[j] < lo or B1.l[j] > hi:
            continue
        fade_fl, brk_fl = (fd[j], fu[j]) if f > 0 else (fu[j], fd[j])
        ab_f |= bool(fade_fl and not brk_fl); ab_b |= bool(brk_fl and not fade_fl)
    en, gv, gs, _ = bub
    a = int(np.searchsorted(en, i, "left")); b = int(np.searchsorted(en, k, "right"))
    big = gv[a:b] >= qthr if qthr is not None else np.zeros(b - a, bool)
    sv = np.where(T.s[i + 1:k + 1] > 0, T.v[i + 1:k + 1], np.where(T.s[i + 1:k + 1] < 0, -T.v[i + 1:k + 1], 0))
    seg = T.p[i:k + 1]
    p30 = T.before(T.t[k] - 30 * MIN_NS); p5 = T.before(T.t[i] - 5 * MIN_NS)
    rng_so_far = (int(T.p[rth0:k + 1].max()) - int(T.p[rth0:k + 1].min())) if 0 <= rth0 <= k else 0
    return {"z_multi": len(e["fams"]) >= 2, "z_hvn": "hvn" in e["fams"], "z_vp": "vp" in e["fams"], "z_lvn": "lvn" in e["fams"],
            "z_va5": "va5" in e["fams"], "abs_f": ab_f, "abs_b": ab_b,
            "bub_att": bool((big & (gs[a:b] == -f)).any()), "bub_fade": bool((big & (gs[a:b] == f)).any()),
            "dlt_f": f * int(sv.sum()) > 0, "rej": f * (int(T.p[k]) - int(T.p[i])) >= 2,
            "pen": int((-f * (seg - far)).max()) >= 3,
            "vwap_f": f * (float(T.p[k]) - float(vw[k])) > 0,
            "trend_f": p30 >= 0 and f * (int(T.p[k]) - int(T.p[p30])) > 0,
            "open90": int(T.t[k]) < b6.et_ns(day, 11, 0),
            "hivol": mean20 is not None and rng_so_far >= 0.5 * mean20,
            "fast": mean20 is not None and p5 >= 0 and abs(int(T.p[k]) - int(T.p[p5])) >= 0.15 * mean20}


def day_events(T, bars: dict, hist, hvn_touch: dict, mean20: float | None, tv: float, fee: float) -> dict:
    d = T.day; s0 = bars1m.session_start_ns(d); ctx = hist.ctx(d); flat = b6.flat_ns(d)
    w = s14.in_win(d, T.t)
    src = s15.zone_touches(T, s0, ctx, hvn_touch, w)
    evs = pool_events(T, src)
    en, gv, gs = s14.bubbles(T); bub = (en, gv, gs, T.t[en] if len(en) else np.zeros(0, np.int64))
    B1 = bars["T1"]
    fl1 = s14.abs_flags(B1, s14.roll_thr(B1.cn, B1.cs, B1.css, hist.carry["T1"], s15.ABS_L, s15.ABS_K), 0)
    q = ctx.get("bq0.999"); qthr = max(20.0, q) if q is not None else None
    m = (T.t >= s0)
    pv = np.cumsum(np.where(m, T.p * T.v, 0).astype(np.float64)); vv = np.cumsum(np.where(m, T.v, 0).astype(np.float64))
    with np.errstate(invalid="ignore", divide="ignore"):
        vw = np.where(vv > 0, pv / vv, T.p.astype(float))
    rth0 = int(np.searchsorted(T.t, b6.et_ns(d, 9, 30), "left"))
    rows = []
    for e in evs:
        k = T.before(T.t[e["i"]] + DECIDE_S * NS + 1)
        if k <= e["i"] or not w[k]:
            continue
        ft = features(T, e, k, B1, fl1, bub, qthr, vw, rth0, mean20, d)
        bits = sum(1 << j for j, nm in enumerate(FEATS) if ft[nm])
        res = []
        for dr, ex in COMBOS:
            side, edge = (e["f"], e["far"]) if dr == "F" else (-e["f"], e["near"])
            c = s14.cand(k, side, ex, stop_px=edge, stop_ticks=STOP_T, ref=T.p[k])
            r = s14.execute(T, [c], 1, tv, fee, flat, "S16") if c else []
            res.append((r[0]["net"], r[0]["entry_ts"], r[0]["exit_ts"], r[0]["gross"], r[0]["fees"], int(r[0]["T"]))
                       if r else None)
        rows.append({"k": int(k), "ts": int(T.t[k]), "f": e["f"], "bits": bits, "res": res})
    return {"day": d, "events": rows, "grid": s12.session_grid(T, s0, flat), "s0": int(s0), "nTouch": {k_: len(v) for k_, v in src.items()}}


# --------------------------------------------------------------------------------------------- Lauf
def _guard_ok():
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")
    for nm in (LOCK_NAME, s14.LOCK_NAME, s15.LOCK_NAME):
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"{nm} nicht eingefroren oder geaendert: {v}")


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = s14._chunk_days(a.chunk, a.chunks, DEV)
    with rgd.ResearchGuard(f"study16-{a.chunk}", f"GENESIS Studie 16 Teil {a.chunk + 1}/{a.chunks}") as g:
        hist = s14.Hist14(); allk = warm + days; ranges = []
        for k, day in enumerate(allk):
            pth = os.path.join(out, f"{day}.pkl")
            g.check(); t0 = time.time()
            T = s14._load_ticks(g, day)
            bars = s15.build_bars(T, bars1m.session_start_ns(day))
            hvn_touch = hist.hvn.feed_day(T, hist.k)
            mean20 = float(np.mean(ranges[-20:])) if len(ranges) >= 20 else None
            if k >= len(warm) and not os.path.exists(pth):
                res = day_events(T, bars, hist, hvn_touch, mean20, tv, fee)
                with open(pth + ".tmp", "wb") as fh:
                    pickle.dump(res, fh)
                os.replace(pth + ".tmp", pth)
            m = (T.t >= b6.et_ns(day, 9, 30)) & (T.t < b6.et_ns(day, 16, 0))
            if m.sum() >= 1000:
                ranges.append(int(T.p[m].max()) - int(T.p[m].min()))
            hist.update(T, bars, s14.rth_update(T)); hist.k += 1
            del T, bars
            if k % 10 == 0:
                print(f"[run{a.chunk}] {day} {k + 1}/{len(allk)} {time.time() - t0:.2f}s", flush=True)
    print("RUN_DONE", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Regelsuche
def load_table(out: str, tv: float) -> dict:
    days = s14._load(out, "days")
    days = [d for d in days if DEV[0] <= d["day"] <= DEV[1]]
    dl, dayi, bits, ts, net, ent, ext, gross, fees, sig, fs = [], [], [], [], [], [], [], [], [], [], []
    for di, d in enumerate(days):
        dl.append(d["day"])
        for r in d["events"]:
            dayi.append(di); bits.append(r["bits"]); ts.append(r["ts"]); fs.append(r["f"])
            row = [x if x is not None else (np.nan, 0, 0, 0, 0, 0) for x in r["res"]]
            net.append([x[0] for x in row]); ent.append([x[1] for x in row]); ext.append([x[2] for x in row])
            gross.append([x[3] for x in row]); fees.append([x[4] for x in row]); sig.append([x[5] for x in row])
    bits = np.array(bits, dtype=np.int64)
    M = np.stack([(bits >> j) & 1 == 1 for j in range(len(FEATS))], axis=1) if len(bits) else np.zeros((0, len(FEATS)), bool)
    return {"days": dl, "grid": {d["day"]: d["grid"] for d in days}, "s0": {d["day"]: d["s0"] for d in days},
            "dayi": np.array(dayi), "M": M, "f": np.array(fs, dtype=np.int64), "ts": np.array(ts, dtype=np.int64),
            "net": np.array(net, dtype=float) + CREDIT_RT * tv,      # S1G
            "netS1": np.array(net, dtype=float), "ent": np.array(ent, dtype=np.int64), "ext": np.array(ext, dtype=np.int64),
            "gross": np.array(gross, dtype=float), "fees": np.array(fees, dtype=float), "sig": np.array(sig, dtype=np.int64)}


def rules() -> list[tuple]:
    """Konjunktionen aus 1..3 Literalen (Merkmal = 1 oder = 0) ueber verschiedene Merkmale, je Richtung x Ausstieg."""
    F = range(len(FEATS)); out = []
    for r in (1, 2, 3):
        for fs in itertools.combinations(F, r):
            for vals in itertools.product((1, 0), repeat=r):
                out.append(tuple(zip(fs, vals)))
    return out


def rule_mask(M: np.ndarray, rule: tuple) -> np.ndarray:
    m = np.ones(len(M), bool)
    for j, v in rule:
        m &= M[:, j] if v else ~M[:, j]
    return m


def rule_name(rule: tuple, combo: int) -> str:
    d, e = COMBOS[combo]
    return f"{d}|{e}|" + "&".join(("" if v else "!") + FEATS[j] for j, v in rule)


def nonoverlap(idx: np.ndarray, ent: np.ndarray, ext: np.ndarray, dayi: np.ndarray) -> np.ndarray:
    """Hoechstens eine offene Position: Ereignis entfaellt, wenn sein Signal vor dem Ausstieg des letzten Trades liegt."""
    keep = []; last_exit = -1; last_day = -1
    for x in idx:
        if dayi[x] != last_day:
            last_exit = -1; last_day = dayi[x]
        if ent[x] <= last_exit:
            continue
        keep.append(x); last_exit = ext[x]
    return np.array(keep, dtype=np.int64)


def train_scores(tab: dict, sel_days: np.ndarray, R: list[tuple]) -> list[tuple]:
    """Fuer jede Regel x Kombination: (t, trades, net, pf) auf den Trainingstagen (Ereignisse unabhaengig gezaehlt)."""
    ev = np.isin(tab["dayi"], sel_days); M = tab["M"][ev]; net = tab["net"][ev]; di = tab["dayi"][ev]
    remap = {d: k for k, d in enumerate(sel_days)}; di = np.array([remap[d] for d in di]); nd = len(sel_days)
    out = []
    for ri, rule in enumerate(R):
        m = rule_mask(M, rule)
        if m.sum() < 30:
            continue
        for c in range(len(COMBOS)):
            x = net[m, c]; ok = ~np.isnan(x); x = x[ok]
            if len(x) < 30:
                continue
            dsum = np.bincount(di[m][ok], weights=x, minlength=nd)
            sd = dsum.std(ddof=1)
            t = float(dsum.mean() / sd * math.sqrt(nd)) if sd > 0 else 0.0
            w, l = x[x > 0].sum(), -x[x <= 0].sum()
            out.append((t, int(len(x)), float(x.sum()), float(w / l) if l > 0 else float("inf"), ri, c))
    return out


def oos_trades(tab: dict, test_days: np.ndarray, rule: tuple, c: int, which: str = "net") -> np.ndarray:
    ev = np.flatnonzero(np.isin(tab["dayi"], test_days))
    m = rule_mask(tab["M"][ev], rule) & ~np.isnan(tab["net"][ev, c])
    idx = ev[m]
    idx = idx[np.lexsort((tab["ts"][idx], tab["dayi"][idx]))]
    return nonoverlap(idx, tab["ent"][:, c], tab["ext"][:, c], tab["dayi"])


def cmd_report(a) -> int:
    import pulse_p1 as p1
    import research_register as rr
    tv, fee = b6._cost()
    tab = load_table(a.out, tv)
    days = np.array(tab["days"]); R = rules()
    rng = np.random.default_rng(16)
    folds, oos_all, null_all, dir_all = [], [], np.zeros(N_NULL), np.zeros(N_NULL)
    oos_daily = []
    for (tr, te) in FOLDS:
        trd = np.flatnonzero((days >= tr[0]) & (days <= tr[1])); ted = np.flatnonzero((days >= te[0]) & (days <= te[1]))
        yrs = len(trd) / 252.0
        sc = train_scores(tab, trd, R)
        elig = [s for s in sc if s[1] >= MIN_TRADES_PER_YEAR * yrs and s[3] >= 1.10 and s[2] > 0]
        fold = {"train": tr, "test": te, "trainDays": int(len(trd)), "testDays": int(len(ted)), "nScored": len(sc), "nEligible": len(elig)}
        if not elig:
            fold["selected"] = None; folds.append(fold); continue
        best = max(elig)
        rule, c = R[best[4]], best[5]
        idx = oos_trades(tab, ted, rule, c)
        x = tab["net"][idx, c]
        fold.update({"selected": rule_name(rule, c), "train": {"t": round(best[0], 3), "trades": best[1], "net": round(best[2], 2),
                                                               "pf": round(best[3], 3)},
                     "oos": {"trades": int(len(x)), "net": round(float(x.sum()), 2), "netS1": round(float(tab["netS1"][idx, c].sum()), 2),
                             "pf": round(float(x[x > 0].sum() / -x[x <= 0].sum()), 3) if (x <= 0).any() else None},
                     "top10Train": []})
        for s in sorted(elig, reverse=True)[:10]:
            j = oos_trades(tab, ted, R[s[4]], s[5]); y = tab["net"][j, s[5]]
            fold["top10Train"].append({"rule": rule_name(R[s[4]], s[5]), "trainT": round(s[0], 3), "trainNet": round(s[2], 2),
                                       "oosTrades": int(len(y)), "oosNet": round(float(y.sum()), 2)})
        # Nullverteilung: zufaellige zulaessige Regel desselben Folds
        pick = rng.integers(0, len(elig), N_NULL)
        cache = {}
        for z, pk in enumerate(pick):
            s = elig[pk]
            if pk not in cache:
                j = oos_trades(tab, ted, R[s[4]], s[5]); cache[pk] = float(tab["net"][j, s[5]].sum())
            null_all[z] += cache[pk]
        # Zufallsrichtung: gleiche Ereignisse, Richtung zufaellig (anderes Ergebnis = Gegenrichtung, gleicher Ausstieg)
        alt = (c + len(EXS)) % len(COMBOS)
        xa = tab["net"][idx, alt]; xa = np.where(np.isnan(xa), 0.0, xa)
        flip = rng.random((N_NULL, len(idx))) < 0.5
        dir_all += np.where(flip, xa[None, :], x[None, :]).sum(axis=1)
        dsum = np.zeros(len(ted))
        remap = {d: k for k, d in enumerate(ted)}
        for q in idx:
            dsum[remap[tab["dayi"][q]]] += tab["net"][q, c]
        oos_daily.append(dsum)
        oos_all += [(int(q), c) for q in idx]
        folds.append(fold)
    xs = np.array([tab["net"][q, c] for q, c in oos_all]); xs1 = np.array([tab["netS1"][q, c] for q, c in oos_all])
    dn = np.concatenate(oos_daily) if oos_daily else np.zeros(0)
    real = float(xs.sum()) if len(xs) else 0.0
    by_year = defaultdict(float)
    for q, c in oos_all:
        by_year[tab["days"][tab["dayi"][q]][:4]] += tab["net"][q, c]
    # Beta: gleiche Haltedauer und Seite, Mittel ueber alle DEV-Tage (Basis S1)
    grids = np.vstack([tab["grid"][d] for d in tab["days"]])
    ex_tot, nb = 0.0, 0; ex_day = defaultdict(float)
    for q, c in oos_all:
        d = tab["days"][tab["dayi"][q]]; s0 = tab["s0"][d]
        side = int(tab["f"][q]) if COMBOS[c][0] == "F" else -int(tab["f"][q])
        tm = int((tab["sig"][q, c] - s0) // MIN_NS); xm = int(math.ceil((tab["ext"][q, c] - s0) / MIN_NS))
        if 0 <= tm < grids.shape[1] and tm < xm < grids.shape[1]:
            dd = grids[:, xm] - grids[:, tm]; dd = dd[~np.isnan(dd)]
            if len(dd):
                bl = float(np.mean((side * dd - 2) * tv - 2 * fee))
                ex_tot += tab["netS1"][q, c] - bl; ex_day[tab["dayi"][q]] += tab["netS1"][q, c] - bl; nb += 1
    test_days_all = [d for (tr, te) in FOLDS for d in np.flatnonzero((days >= te[0]) & (days <= te[1]))]
    exd = np.array([ex_day.get(d, 0.0) for d in test_days_all])
    p_beta = float(p1.block_boot_p(exd)) if nb else float("nan")
    n_logged = len({(x["strategy"], x["configId"]) for x in rr._read_log(rr.LOG) if not x["strategy"].startswith("STUDY16/")})
    n_rules = len(R) * len(COMBOS)
    gate = {"trades>=150": len(xs) >= 150,
            "pf(S1G)>=1.15": bool(len(xs) and (xs <= 0).any() and xs[xs > 0].sum() / -xs[xs <= 0].sum() >= 1.15),
            "netS1>0(Stress)": float(xs1.sum()) > 0 if len(xs1) else False,
            "jedesOOSJahr>0": bool(by_year) and all(v > 0 for v in by_year.values()) and len(by_year) == 3,
            "bootstrap_p<0.05": bool(len(dn) > 10 and p1.block_boot_p(dn) < 0.05),
            "zufallsRegel_p<0.10": float(np.mean(null_all >= real)) < 0.10 if len(xs) else False,
            "zufallsRichtung_p<0.10": float(np.mean(dir_all >= real)) < 0.10 if len(xs) else False,
            "beta:excess>0&p<0.10": ex_tot > 0 and not math.isnan(p_beta) and p_beta < 0.10}
    rep = {"study": "GENESIS Studie 16 (Kontext-Regelsuche an Zonen, Walk-Forward)", "protocol": "docs/genesis/STUDY16_PROTOKOLL.md",
           "events": int(len(tab["M"])), "days": len(tab["days"]), "feats": FEATS, "rulesPerFold": n_rules,
           "featureRates": {nm: round(float(tab["M"][:, j].mean()), 4) for j, nm in enumerate(FEATS)} if len(tab["M"]) else {},
           "folds": folds,
           "oos": {"trades": int(len(xs)), "netS1G": round(real, 2), "netS1": round(float(xs1.sum()), 2) if len(xs1) else 0,
                   "pfS1G": round(float(xs[xs > 0].sum() / -xs[xs <= 0].sum()), 3) if len(xs) and (xs <= 0).any() else None,
                   "byYear": {k: round(v, 2) for k, v in sorted(by_year.items())},
                   "dayMetrics": p1.day_metrics(dn) if len(dn) else {},
                   "pBoot": round(float(p1.block_boot_p(dn)), 4) if len(dn) > 10 else None,
                   "pRandomRule": round(float(np.mean(null_all >= real)), 4), "pRandomDir": round(float(np.mean(dir_all >= real)), 4),
                   "nullRuleMean": round(float(null_all.mean()), 2), "dirMean": round(float(dir_all.mean()), 2),
                   "beta": {"excessNetS1": round(ex_tot, 2), "trades": nb, "pBoot": round(p_beta, 4) if not math.isnan(p_beta) else None}},
           "gate": gate, "pass": all(gate.values()),
           "multipleTesting": {"rulesPerFold": n_rules, "loggedBefore": n_logged,
                               "note": "Auswahl im Walk-Forward; OOS-Jahre sind bei der Auswahl ungesehen. DEV-B wurde in Studien 14/15 schon als Bestaetigung genutzt."}}
    with open(os.path.join(a.out, "study16_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({k: rep[k] for k in ("oos", "gate", "pass")}, indent=1, default=float))
    for f in folds:
        print(f.get("test"), f.get("selected"), f.get("train") if f.get("selected") else "", f.get("oos"))
    if a.log:
        prm = {"protocol": "STUDY16_PROTOKOLL.md", "engine": "fastexec tickgenau, Markt, Latenz 100 ms", "rulesPerFold": n_rules,
               "selection": "Walk-Forward 3 Folds", "cost": "S1G primaer, S1 Stress"}
        recs = [("STUDY16/WF", "|".join(str(f.get("selected")) for f in folds), prm, DEV[0], DEV[1], "development",
                 {"trades": rep["oos"]["trades"], "net": rep["oos"]["netS1G"], "pf": rep["oos"]["pfS1G"], "pass": rep["pass"],
                  "gridConfigsInFamily": n_rules})]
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
