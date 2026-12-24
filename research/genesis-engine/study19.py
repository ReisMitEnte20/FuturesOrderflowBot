"""GENESIS Studie 19 – POI-Durchbruch mit Fortsetzung (Markt-Einstieg beim Durchhandeln), Orderflow-Kontext, Walk-Forward.

Protokoll (vorab registriert, eingefroren): docs/genesis/STUDY19_PROTOKOLL.md
  python study19.py run    --chunk K --chunks N [--out DIR]
  python study19.py report [--out DIR] [--log]
Ereignis: POI (wie Studie 17/18, kein VPOC) wird nach Armierung beruehrt und um x Ticks durchgehandelt -> Marktorder in
Durchbruchsrichtung (fastexec, 100 ms, S1), Stop s Ticks hinter dem POI. Kontrolle: Schatten-Niveaus (POI +- 23 Ticks).
HINWEIS: Die Richtung wurde aus Beobachtungen der Studien 14/16/18 auf DEV abgeleitet (kontaminiert) -> ein Bestehen ist
hoechstens ein Kandidat fuer VAL (Freigabe des Nutzers). Bausteine unveraendert aus study14/17/18. Nur Forschung.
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
import study15 as s15  # noqa: E402  (R3/T60 in der Ausstiegstabelle, G26-Gutschrift)
import study17 as s17  # noqa: E402
import study18 as s18  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
OUT = os.environ.get("FOB_STUDY19_OUT", "A:/FOB-Data/_state/research/study19")
LOCK_NAME = "STUDY19_PROTOKOLL.lock.json"
CREDIT_RT = s15.G26_CREDIT_TICKS_RT
XS = (2, 4)
STOPS = (6, 10)
EXS = ("R1", "R2", "R3", "T60")
COMBOS = [(x, s, e) for x in XS for s in STOPS for e in EXS]          # 16
FEATS = ("c_pdhl", "c_pdc", "c_pdva", "c_pwva", "c_on", "multi", "vwap_b", "trend_b", "open90", "hvn", "bub_b", "dlt_b",
         "fast", "abs_fail")
FOLDS = s17.FOLDS
MIN_TRADES_PER_YEAR = 50
N_NULL = 1000


def abs_failed(B, fu, fd, fi: int, L: int, ap: int) -> bool:
    """In den 3 abgeschlossenen R12-Kerzen vor dem Durchbruch lag am POI (+-4) eine Absorptions-Kerze auf der Fade-Seite."""
    j = int(B.bar_of[fi])
    for jj in range(max(0, j - 3), j):
        if B.dec[jj] < 0 or B.dec[jj] >= fi or int(B.l[jj]) > L + 4 or int(B.h[jj]) < L - 4:
            continue
        if (ap > 0 and fd[jj] and not fu[jj]) or (ap < 0 and fu[jj] and not fd[jj]):
            return True
    return False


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
    B = rb[12]; car = hist.carry[12]
    fu, fd = s14.abs_flags(B, s14.roll_thr(B.cn, B.cs, B.css, None if car is None else car[:3], 100, 2.0), 0)
    levels = [(L, 0) for L, _ in plist] + [(L + sh, 1) for L, _ in plist for sh in (s18.SHADOW, -s18.SHADOW)]
    rows = []
    for L, shadow in levels:
        for x in XS:
            for fi, ap, _P in s18.limit_events(T, L, w, 0, x):
                bd = -ap; t0 = int(T.t[fi])
                cls = s17.class_flags(L, plist) if not shadow else set()
                a60 = int(np.searchsorted(T.t, t0 - 60 * NS, "left"))
                b0_ = int(np.searchsorted(tsb, t0 - 60 * NS, "left")); b1_ = int(np.searchsorted(tsb, t0, "right"))
                p30 = T.before(t0 - 30 * MIN_NS); p5 = T.before(t0 - 5 * MIN_NS)
                ft = {"c_pdhl": "PDHL" in cls, "c_pdc": "PDC" in cls, "c_pdva": "PDVA" in cls, "c_pwva": "PWVA" in cls,
                      "c_on": "ON" in cls, "multi": len(cls) >= 2, "vwap_b": bd * (float(T.p[fi]) - float(vw[fi])) > 0,
                      "trend_b": p30 >= 0 and bd * (int(T.p[fi]) - int(T.p[p30])) > 0, "open90": t0 < b6.et_ns(d, 11, 0),
                      "hvn": any(bot - 4 <= L <= top + 4 for bot, top in hvnz),
                      "bub_b": qthr is not None and bool(((gs[b0_:b1_] == bd) & (gv[b0_:b1_] >= qthr)).any()),
                      "dlt_b": bd * int(csv[fi + 1] - csv[a60]) > 0,
                      "fast": mean20 is not None and p5 >= 0 and abs(int(T.p[fi]) - int(T.p[p5])) >= 0.15 * mean20,
                      "abs_fail": abs_failed(B, fu, fd, fi, L, ap)}
                res = []
                for s in STOPS:
                    for ex in EXS:
                        c = s14.cand(fi, bd, ex, stop_px=L, stop_ticks=s, ref=T.p[fi])
                        r = s14.execute(T, [c], 1, tv, fee, flat, "S19") if c else []
                        res.append((r[0]["net"], r[0]["entry_ts"], r[0]["exit_ts"], int(r[0]["T"])) if r else None)
                rows.append({"x": x, "fi": int(fi), "ts": t0, "side": int(bd), "shadow": shadow, "L": int(L),
                             "bits": sum(1 << j for j, nm in enumerate(FEATS) if ft[nm]), "res": res})
    return {"day": d, "events": rows, "grid": s12.session_grid(T, s0, flat), "s0": int(s0)}


def _guard_ok():
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")
    for nm in (LOCK_NAME, s14.LOCK_NAME, s15.LOCK_NAME, s17.LOCK_NAME, s18.LOCK_NAME):
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"{nm} nicht eingefroren oder geaendert: {v}")


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = s14._chunk_days(a.chunk, a.chunks, DEV)
    with rgd.ResearchGuard(f"study19-{a.chunk}", f"GENESIS Studie 19 Teil {a.chunk + 1}/{a.chunks}") as g:
        hist = s17.Hist17(); allk = warm + days; ranges = []
        for k, day in enumerate(allk):
            pth = os.path.join(out, f"{day}.pkl")
            g.check(); t0 = time.time()
            T = s14._load_ticks(g, day)
            rb = {12: s14.Bars(T, s14.range_ids(T.p, 12), True)}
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
def load_table(out: str, tv: float) -> dict:
    days = [d for d in s14._load(out, "days") if DEV[0] <= d["day"] <= DEV[1]]
    C = len(STOPS) * len(EXS); cols = defaultdict(list)
    for di, d in enumerate(days):
        for r in d["events"]:
            rr_ = [x if x is not None else (np.nan, 0, 0, 0) for x in r["res"]]
            for nm, v in (("dayi", di), ("x", r["x"]), ("ts", r["ts"]), ("side", r["side"]), ("shadow", r["shadow"]), ("bits", r["bits"])):
                cols[nm].append(v)
            cols["netS1"].append([z[0] for z in rr_]); cols["ent"].append([z[1] for z in rr_]); cols["ext"].append([z[2] for z in rr_])
            cols["sig"].append([z[3] for z in rr_])
    bits = np.array(cols["bits"], dtype=np.int64)
    M = np.stack([(bits >> j) & 1 == 1 for j in range(len(FEATS))], axis=1) if len(bits) else np.zeros((0, len(FEATS)), bool)
    tab = {k: np.array(cols[k], dtype=np.int64) for k in ("dayi", "x", "ts", "side", "shadow")}
    netS1 = np.array(cols["netS1"], dtype=float).reshape(-1, C)
    tab.update({"M": M, "netS1": netS1, "net": netS1 + CREDIT_RT * tv,
                "ent": np.array(cols["ent"], dtype=np.int64).reshape(-1, C), "ext": np.array(cols["ext"], dtype=np.int64).reshape(-1, C),
                "sig": np.array(cols["sig"], dtype=np.int64).reshape(-1, C),
                "days": [d["day"] for d in days], "grid": {d["day"]: d["grid"] for d in days}, "s0": {d["day"]: d["s0"] for d in days},
                "nDays": len(days)})
    return tab


def col_of(combo: int) -> tuple[int, int]:
    x, s, e = COMBOS[combo]
    return x, STOPS.index(s) * len(EXS) + EXS.index(e)


def name(rule, combo) -> str:
    x, s, e = COMBOS[combo]
    return f"x{x}|s{s}|{e}|" + ("&".join(("" if v else "!") + FEATS[j] for j, v in rule) or "ohneFilter")


def rules() -> list[tuple]:
    F = range(len(FEATS)); out = [()]
    for r in (1, 2):
        for fs in itertools.combinations(F, r):
            for vals in itertools.product((1, 0), repeat=r):
                out.append(tuple(zip(fs, vals)))
    return out


def pick(tab, day_set, rule, combo, shadow=0, key="net"):
    x, c = col_of(combo)
    ev = np.flatnonzero(np.isin(tab["dayi"], day_set) & (tab["x"] == x) & (tab["shadow"] == shadow))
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
            x, c = col_of(ci)
            ev = np.flatnonzero(mr & (tab["x"] == x) & ~np.isnan(tab["net"][:, c]))
            if len(ev) < 20:
                continue
            ev = ev[np.lexsort((tab["ts"][ev], tab["dayi"][ev]))]
            idx = s17.nonoverlap(ev, tab["ent"][:, c], tab["ext"][:, c], tab["dayi"]); y = tab["net"][idx, c]
            if len(y) < 20:
                continue
            dsum = np.bincount(remap[tab["dayi"][idx]], weights=y, minlength=nd); sd = dsum.std(ddof=1)
            t = float(dsum.mean() / sd * math.sqrt(nd)) if sd > 0 else 0.0
            ws, ls = y[y > 0].sum(), -y[y <= 0].sum()
            out.append((t, int(len(y)), float(y.sum()), float(ws / ls) if ls > 0 else float("inf"), ri, ci))
    return out


def cmd_report(a) -> int:
    import pulse_p1 as p1
    import research_register as rr
    tv, fee = b6._cost()
    tab = load_table(a.out, tv); days = np.array(tab["days"]); R = rules()
    rng = np.random.default_rng(19)
    folds, sel, null_all, oos_daily = [], [], np.zeros(N_NULL), []
    shadow_net = 0.0
    for tr, te in FOLDS:
        trd = np.flatnonzero((days >= tr[0]) & (days <= tr[1])); ted = np.flatnonzero((days >= te[0]) & (days <= te[1]))
        sc = train_scores(tab, trd, R)
        elig = [s for s in sc if s[1] >= MIN_TRADES_PER_YEAR * len(trd) / 252.0 and s[3] >= 1.10 and s[2] > 0]
        fold = {"train": tr, "test": te, "nScored": len(sc), "nEligible": len(elig), "selected": None}
        dsum = np.zeros(len(ted)); remap = {d: k for k, d in enumerate(ted)}
        if elig:
            best = max(elig); rule, ci = R[best[4]], best[5]
            idx, c = pick(tab, ted, rule, ci); y = tab["net"][idx, c]
            ish, _ = pick(tab, ted, rule, ci, shadow=1); ysh = tab["net"][ish, c]; shadow_net += float(ysh.sum())
            fold.update({"selected": name(rule, ci), "trainStats": {"t": round(best[0], 3), "trades": best[1], "net": round(best[2], 2),
                                                                    "pf": round(best[3], 3)},
                         "oos": {"trades": int(len(y)), "net": round(float(y.sum()), 2), "netS1": round(float(tab["netS1"][idx, c].sum()), 2),
                                 "pf": s17.pf(y), "shadowTrades": int(len(ysh)), "shadowNet": round(float(ysh.sum()), 2)}, "top10Train": []})
            for s_ in sorted(elig, reverse=True)[:10]:
                j, cc = pick(tab, ted, R[s_[4]], s_[5]); z = tab["net"][j, cc]
                fold["top10Train"].append({"rule": name(R[s_[4]], s_[5]), "trainT": round(s_[0], 3), "trainTrades": s_[1],
                                           "trainNet": round(s_[2], 2), "oosTrades": int(len(z)), "oosNet": round(float(z.sum()), 2)})
            cache = {}
            for zz, pk in enumerate(rng.integers(0, len(elig), N_NULL)):
                if pk not in cache:
                    j, cc = pick(tab, ted, R[elig[pk][4]], elig[pk][5]); cache[pk] = float(tab["net"][j, cc].sum())
                null_all[zz] += cache[pk]
            for qd in idx:
                dsum[remap[tab["dayi"][qd]]] += tab["net"][qd, c]
            sel += [(int(qd), c) for qd in idx]
        oos_daily.append(dsum); folds.append(fold)
    xs = np.array([tab["net"][q, c] for q, c in sel]); xs1 = np.array([tab["netS1"][q, c] for q, c in sel])
    dn = np.concatenate(oos_daily); real = float(xs.sum()) if len(xs) else 0.0
    by_year = defaultdict(float)
    for q, c in sel:
        by_year[tab["days"][tab["dayi"][q]][:4]] += tab["net"][q, c]
    grids = np.vstack([tab["grid"][d] for d in tab["days"]]); ex_tot, nb, ex_day = 0.0, 0, defaultdict(float)
    for q, c in sel:
        d = tab["days"][tab["dayi"][q]]; s0 = tab["s0"][d]; side = int(tab["side"][q])
        tm = int((tab["sig"][q, c] - s0) // MIN_NS); xm = int(math.ceil((tab["ext"][q, c] - s0) / MIN_NS))
        if 0 <= tm < grids.shape[1] and tm < xm < grids.shape[1]:
            dd = grids[:, xm] - grids[:, tm]; dd = dd[~np.isnan(dd)]
            if len(dd):
                bl = float(np.mean((side * dd - 2) * tv - 2 * fee)); ex_tot += tab["netS1"][q, c] - bl
                ex_day[tab["dayi"][q]] += tab["netS1"][q, c] - bl; nb += 1
    test_days = [d for _, te in FOLDS for d in np.flatnonzero((days >= te[0]) & (days <= te[1]))]
    exd = np.array([ex_day.get(d, 0.0) for d in test_days]); p_beta = float(p1.block_boot_p(exd)) if nb else float("nan")
    p_boot = float(p1.block_boot_p(dn)) if len(dn) > 10 and len(xs) else float("nan")
    gate = {"trades>=100": len(xs) >= 100, "pf(S1G)>=1.15": (s17.pf(xs) or 0) >= 1.15, "netS1>0(Stress)": bool(len(xs1) and xs1.sum() > 0),
            "jedesOOSJahr>0": len(by_year) == 3 and all(v > 0 for v in by_year.values()),
            "bootstrap_p<0.05": not math.isnan(p_boot) and p_boot < 0.05,
            "zufallsRegel_p<0.10": bool(len(xs)) and float(np.mean(null_all >= real)) < 0.10,
            "POI>Schatten": bool(len(xs)) and real > shadow_net,
            "beta:excess>0&p<0.10": ex_tot > 0 and not math.isnan(p_beta) and p_beta < 0.10}
    allidx = np.arange(tab["nDays"]); desc = {}
    for ci in range(len(COMBOS)):
        j, c = pick(tab, allidx, (), ci); y = tab["net"][j, c]; js, _ = pick(tab, allidx, (), ci, shadow=1); ysh = tab["net"][js, c]
        desc[name((), ci)] = {"trades": int(len(y)), "net": round(float(y.sum()), 2), "pf": s17.pf(y),
                              "shadowTrades": int(len(ysh)), "shadowNet": round(float(ysh.sum()), 2), "shadowPf": s17.pf(ysh)}
    rep = {"study": "GENESIS Studie 19 (POI-Durchbruch mit Fortsetzung, Walk-Forward; Richtung kontaminiert)",
           "protocol": "docs/genesis/STUDY19_PROTOKOLL.md", "events": int((tab["shadow"] == 0).sum()), "shadowEvents": int((tab["shadow"] == 1).sum()),
           "days": tab["nDays"], "rulesPerFold": len(R) * len(COMBOS), "folds": folds,
           "oos": {"trades": int(len(xs)), "netS1G": round(real, 2), "netS1": round(float(xs1.sum()), 2) if len(xs1) else 0.0, "pfS1G": s17.pf(xs),
                   "shadowNetSameRules": round(shadow_net, 2), "byYear": {k: round(v, 2) for k, v in sorted(by_year.items())},
                   "dayMetrics": p1.day_metrics(dn) if len(dn) else {}, "pBoot": None if math.isnan(p_boot) else round(p_boot, 4),
                   "pRandomRule": round(float(np.mean(null_all >= real)), 4),
                   "beta": {"excessNetS1": round(ex_tot, 2), "trades": nb, "pBoot": None if math.isnan(p_beta) else round(p_beta, 4)}},
           "gate": gate, "pass": all(gate.values()), "contaminatedDirection": True, "noFilterAllDEV_descriptive": desc}
    with open(os.path.join(a.out, "study19_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({k: rep[k] for k in ("oos", "gate", "pass")}, indent=1, default=float))
    for f in folds:
        print(f["test"], f.get("selected"), f.get("trainStats"), f.get("oos"))
    if a.log:
        prm = {"protocol": "STUDY19_PROTOKOLL.md", "engine": "fastexec tickgenau, Markt, Latenz 100 ms", "rulesPerFold": rep["rulesPerFold"],
               "selection": "Walk-Forward 3 Folds", "cost": "S1G primaer, S1 Stress", "contaminatedDirection": True}
        recs = [("STUDY19/POI-BREAK", "|".join(str(f.get("selected")) for f in folds), prm, DEV[0], DEV[1], "development",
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
