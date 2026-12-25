"""GENESIS Studie 21 – NQ/ES zusammen: Divergenz-Rueckkehr und SMT an Extremen, Ausfuehrung in MNQ (Walk-Forward).

Protokoll (vorab registriert, wird nach dem Probelauf mit ES-Daten eingefroren): docs/genesis/STUDY21_PROTOKOLL.md
  python study21.py run    --chunk K --chunks N [--out DIR]
  python study21.py report [--out DIR] [--log]
Nutzer-Wunsch 24.12.2026: S&P 500 fuer die Richtung, Ausfuehrung im Nasdaq. Zwei Familien, beide aus Literatur/Praxis
vorgegeben (nicht aus DEV abgeleitet):
  DIV  Mesfin 2026: weicht die Rendite NQ vs ES ueber 'look' Minuten um >= thr ab, kehrt sie teilweise zurueck
       -> MNQ gegen die Abweichung (NQ zu stark -> Short). Varianten roh oder beta-bereinigt (Beta aus 20 Vortagen).
  SMT  Ein Markt macht ein neues Hoch (Tief) des Fensters, der andere nicht -> MNQ Short (Long); Stop 1 Tick hinter dem
       NQ-Extrem. Optional Bestaetigung: NQ-Minutendelta in Trade-Richtung.
Raster 1 Minute 09:30-16:00 ET, Entscheidung am Minutenschluss (letzter MNQ-Trade <= Minutenende), fastexec 100 ms, S1.
Bausteine aus study14/15/17 + xmarket (importiert). Nur Forschung, keine Orders.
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
import study15 as s15  # noqa: E402  (R3/T60 + G26-Gutschrift)
import study17 as s17  # noqa: E402
import xmarket as xm  # noqa: E402

s14.EXITS.setdefault("T30", ("T", None, 1800))                       # Laufzeit-Ergaenzung wie study15 (Datei unveraendert)
NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
OUT = os.environ.get("FOB_STUDY21_OUT", "A:/FOB-Data/_state/research/study21")
LOCK_NAME = "STUDY21_PROTOKOLL.lock.json"
CREDIT_RT = s15.G26_CREDIT_TICKS_RT
LEAD = "ES"
BASES = ([("DIV", lk, th, md, st) for lk in (30, 60) for th in (0.002, 0.003, 0.004) for md in ("raw", "beta") for st in (40, 80)]
         + [("SMT", lk, cf, None, None) for lk in ("S", "W60") for cf in ("none", "dlt")])   # 24 + 4 = 28
EXS = ("R1", "R2", "T30", "T60")
COMBOS = [(b, e) for b in range(len(BASES)) for e in range(len(EXS))]  # 112
FEATS = ("open90", "day_f")
FOLDS = s17.FOLDS
MIN_TRADES_PER_YEAR = 50
N_NULL = 1000
DEFAULT = (BASES.index(("DIV", 60, 0.003, "raw", 40)), EXS.index("T60"))   # Mesfin-nah, nur beschreibend
WIN = ((9, 35), (15, 45))
BETA_DAYS, BETA_MIN_DAYS = 20, 10
GRID_N = 391                                                           # 09:30 .. 16:00


# --------------------------------------------------------------------------------------------- reine Signalfunktionen
def minute_hilo(t: np.ndarray, p: np.ndarray, grid: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Hoch/Tief je Minute (grid[i-1], grid[i]]; Minute 0 = (grid[0]-60s, grid[0]]; leer -> NaN."""
    edges = np.concatenate(([grid[0] - 60 * NS], grid))
    k = np.searchsorted(t, edges, "right")
    hi = np.full(len(grid), np.nan); lo = np.full(len(grid), np.nan)
    for i in range(len(grid)):
        a, b = k[i], k[i + 1]
        if b > a:
            hi[i] = p[a:b].max(); lo[i] = p[a:b].min()
    return hi, lo


def div_triggers(D: np.ndarray, thr: float, ok: np.ndarray) -> list[tuple[int, int]]:
    """Erstes Ueberschreiten von |D| >= thr (vorher < thr) -> (i, Seite gegen die Abweichung)."""
    out, armed = [], True
    for i in range(len(D)):
        if not np.isfinite(D[i]):
            continue
        if abs(D[i]) < thr:
            armed = True
        elif armed:
            armed = False
            if ok[i]:
                out.append((i, -1 if D[i] > 0 else 1))
    return out


def smt_triggers(hn, ln, he, le, look, ok, dn=None) -> list[tuple[int, int]]:
    """look = 'S' (seit 09:30, Minuten 1..i-1) oder Zahl (vorherige Minuten). Genau ein Markt mit neuem Hoch -> Short,
    genau einer mit neuem Tief -> Long; beides zugleich -> nichts. dn: optional NQ-Minutendelta als Bestaetigung."""
    out = []
    for i in range(2, len(hn)):
        a = 1 if look == "S" else max(0, i - int(look))
        if not ok[i] or i - a < 1:
            continue
        def new(x, f):
            w = x[a:i]; w = w[np.isfinite(w)]
            return bool(len(w) and np.isfinite(x[i]) and (x[i] > w.max() if f else x[i] < w.min()))
        bear = new(hn, True) != new(he, True)
        bull = new(ln, False) != new(le, False)
        if bear == bull:
            continue
        side = -1 if bear else 1
        if dn is not None and not side * dn[i] > 0:
            continue
        out.append((i, side))
    return out


def beta_of(hist_r: list[tuple[np.ndarray, np.ndarray]]) -> float | None:
    if len(hist_r) < BETA_MIN_DAYS:
        return None
    rn = np.concatenate([a for a, _ in hist_r[-BETA_DAYS:]]); re = np.concatenate([b for _, b in hist_r[-BETA_DAYS:]])
    m = np.isfinite(rn) & np.isfinite(re)
    den = float((re[m] ** 2).sum())
    return float((rn[m] * re[m]).sum() / den) if den > 0 else None


# --------------------------------------------------------------------------------------------- Tag
def day_events(Tn, Te, hist_r: list, tv: float, fee: float) -> tuple[dict, tuple]:
    d = Tn.day; s0 = bars1m.session_start_ns(d); flat = b6.flat_ns(d)
    grid = b6.et_ns(d, 9, 30) + MIN_NS * np.arange(GRID_N, dtype=np.int64)
    pn = xm.last_price_at(Tn.t, Tn.p, grid).astype(float); pe = xm.last_price_at(Te.t, Te.p, grid).astype(float)
    hn, ln = minute_hilo(Tn.t, Tn.p, grid); he, le = minute_hilo(Te.t, Te.p, grid)
    dn = xm.signed_volume_between(Tn.t, Tn.s, Tn.v, grid)
    ok = (grid >= b6.et_ns(d, *WIN[0])) & (grid < b6.et_ns(d, *WIN[1])) & np.isfinite(pn) & np.isfinite(pe)
    with np.errstate(invalid="ignore", divide="ignore"):
        lr_n = np.diff(np.log(pn)); lr_e = np.diff(np.log(pe))
    beta = beta_of(hist_r)
    rows = []
    for bi, (fam, lk, th, md, st) in enumerate(BASES):
        if fam == "DIV":
            if md == "beta" and beta is None:
                continue
            bb = 1.0 if md == "raw" else beta
            D = np.full(GRID_N, np.nan)
            with np.errstate(invalid="ignore", divide="ignore"):
                D[lk:] = np.log(pn[lk:] / pn[:-lk]) - bb * np.log(pe[lk:] / pe[:-lk])
            trig = div_triggers(D, th, ok)
        else:
            trig = smt_triggers(hn, ln, he, le, "S" if lk == "S" else int(lk[1:]), ok, dn if th == "dlt" else None)
        for i, side in trig:
            # Informationsstand = alle Trades beider Maerkte mit Zeit <= grid[i]. Entscheidungstrade = erster MNQ-Trade DANACH,
            # Marktorder 100 ms spaeter: so liegen zwischen der letzten genutzten ES-Information und dem Fill immer >= 100 ms.
            k = int(np.searchsorted(Tn.t, grid[i], "right"))
            if k >= Tn.n:
                continue
            if fam == "SMT":
                ext = np.nanmax(hn[1:i + 1]) if side < 0 else np.nanmin(ln[1:i + 1])
                mk = lambda ex: s14.cand(k, side, ex, stop_px=int(ext), stop_ticks=1, ref=Tn.p[k])
            else:
                mk = lambda ex: s14.cand(k, side, ex, dist=st)
            ft = {"open90": int(grid[i]) < b6.et_ns(d, 11, 0), "day_f": bool(side * (pn[i] - pn[0]) > 0)}
            res, ctl = [], []
            for ex in EXS:
                c = mk(ex)
                r = s14.execute(Tn, [c], 1, tv, fee, flat, "S21") if c else []
                res.append((r[0]["net"], r[0]["entry_ts"], r[0]["exit_ts"], r[0]["gross"], r[0]["fees"], int(r[0]["T"]), r[0]["dist"])
                           if r else None)
                if r:
                    r2 = s14.execute(Tn, [{"i": k, "side": -side, "ex": ex, "dist": r[0]["dist"]}], 1, tv, fee, flat, "S21C")
                    ctl.append(r2[0]["net"] if r2 else 0.0)
                else:
                    ctl.append(None)
            rows.append({"b": bi, "k": k, "ts": int(Tn.t[k]), "f": int(side), "L": 0,
                         "bits": sum(1 << j for j, nm in enumerate(FEATS) if ft[nm]), "res": res, "ctl": ctl})
    rth = (lr_n, lr_e)
    return {"day": d, "events": rows, "grid": s12.session_grid(Tn, s0, flat), "s0": int(s0), "beta": beta}, rth


def _guard_ok():
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")
    for nm in (LOCK_NAME, s14.LOCK_NAME, s15.LOCK_NAME):
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"{nm} nicht eingefroren oder geaendert: {v}")


def chunk_days(k: int, n: int) -> tuple[list[str], list[str]]:
    alld = xm.common_days("MNQ", LEAD, "2019-01-01", DEV[1])
    tr = [d for d in alld if DEV[0] <= d <= DEV[1]]
    sz = math.ceil(len(tr) / n); mine = tr[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = alld.index(mine[0])
    return alld[max(0, j - BETA_DAYS):j], mine


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = chunk_days(a.chunk, a.chunks)
    with rgd.ResearchGuard(f"study21-{a.chunk}", f"GENESIS Studie 21 Teil {a.chunk + 1}/{a.chunks}") as g:
        hist_r = []
        for k, day in enumerate(warm + days):
            pth = os.path.join(out, f"{day}.pkl")
            g.check(); t0 = time.time()
            Tn = xm.load_ticks(g, "MNQ", day); Te = xm.load_ticks(g, LEAD, day)
            if k >= len(warm) and not os.path.exists(pth):
                res, rth = day_events(Tn, Te, hist_r, tv, fee)
                with open(pth + ".tmp", "wb") as fh:
                    pickle.dump(res, fh)
                os.replace(pth + ".tmp", pth)
            else:
                _, rth = day_events_returns(Tn, Te)
            hist_r.append(rth); hist_r = hist_r[-BETA_DAYS:]
            del Tn, Te
            if k % 10 == 0:
                print(f"[run{a.chunk}] {day} {k + 1}/{len(warm) + len(days)} {time.time() - t0:.2f}s", flush=True)
    print("RUN_DONE", flush=True)
    return 0


def day_events_returns(Tn, Te):
    d = Tn.day
    grid = b6.et_ns(d, 9, 30) + MIN_NS * np.arange(GRID_N, dtype=np.int64)
    pn = xm.last_price_at(Tn.t, Tn.p, grid).astype(float); pe = xm.last_price_at(Te.t, Te.p, grid).astype(float)
    with np.errstate(invalid="ignore", divide="ignore"):
        return None, (np.diff(np.log(pn)), np.diff(np.log(pe)))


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
    b, e = COMBOS[combo]; fam, lk, th, md, st = BASES[b]
    base = f"DIV|L{lk}|thr{th}|{md}|s{st}" if fam == "DIV" else f"SMT|{lk}|{th}"
    return f"{base}|{EXS[e]}|" + ("&".join(("" if v else "!") + FEATS[j] for j, v in rule) or "ohneFilter")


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
    rng = np.random.default_rng(21)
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
    rep = {"study": "GENESIS Studie 21 (NQ/ES: Divergenz-Rueckkehr und SMT, Ausfuehrung MNQ, Walk-Forward)",
           "protocol": "docs/genesis/STUDY21_PROTOKOLL.md", "events": int(len(tab["M"])), "days": tab["nDays"],
           "rulesPerFold": len(R) * len(COMBOS),
           "eventsPerBase": {name((), COMBOS.index((b, 0))).rsplit("|", 3)[0]: int((tab["b"] == b).sum()) for b in range(len(BASES))},
           "featureRates": {nm: round(float(tab["M"][:, j].mean()), 4) for j, nm in enumerate(FEATS)} if len(tab["M"]) else {},
           "folds": folds,
           "oos": {"trades": int(len(xs)), "netS1G": round(real, 2), "netS1": round(float(xs1.sum()), 2) if len(xs1) else 0.0, "pfS1G": pf(xs),
                   "byYear": {k: round(v, 2) for k, v in sorted(by_year.items())}, "dayMetrics": p1.day_metrics(dn) if len(dn) else {},
                   "pBoot": None if math.isnan(p_boot) else round(p_boot, 4),
                   "pRandomRule": round(float(np.mean(null_all >= real)), 4), "pRandomDir": round(float(np.mean(dir_all >= real)), 4),
                   "beta": {"excessNetS1": round(ex_tot, 2), "trades": nb, "pBoot": None if math.isnan(p_beta) else round(p_beta, 4)}},
           "gate": gate, "pass": all(gate.values()), "defaultNoFilter_descriptive": {"config": name((), COMBOS.index((b0, e0))), **dflt}}
    with open(os.path.join(a.out, "study21_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({k: rep[k] for k in ("oos", "gate", "pass", "defaultNoFilter_descriptive")}, indent=1, default=float))
    for f in folds:
        print(f["test"], f.get("selected"), f.get("trainStats"), f.get("oos"))
    if a.log:
        prm = {"protocol": "STUDY21_PROTOKOLL.md", "engine": "fastexec tickgenau, Markt, Latenz 100 ms", "rulesPerFold": rep["rulesPerFold"],
               "selection": "Walk-Forward 3 Folds", "cost": "S1G primaer, S1 Stress"}
        recs = [("STUDY21/NQ-ES-DIV-SMT", "|".join(str(f.get("selected")) for f in folds), prm, DEV[0], DEV[1], "development",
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
