"""GENESIS Studie 22 - Opening-Range-Breakout (NY) mit Volumenprofil-Rahmen, gefiltertem Orderflow und TAGES-Trend.

Protokoll (vorab registriert, eingefroren vor dem Lauf): docs/genesis/STUDY22_PROTOKOLL.md
  python study22.py run    --chunk K --chunks N [--out DIR]
  python study22.py report [--out DIR] [--log]
Nutzer-Wunsch 25.12.2026 (Video-Zusammenfassung ORB + Volumenprofil + Orderflow + statistische Ziele, Screenshots
"Absorption / Aggression / Market-Struktur"): Rauschen filtern (nur grosse Bubbles, nur grosse Deltas), Tages-Trend statt
30-Minuten-Trend. Literatur: Crabel 1990 (ORB, enge Ranges), Zarattini/Aziz 2023 (ORB QQQ/TQQQ).
  OR      09:30-09:45 (OR15) oder 09:30-10:00 (OR30); Profil des OR-Fensters -> POC/VAH/VAL.
  Bruch   erste 1-Minuten-Schlusskurs ausserhalb ORH/ORL bis 12:00 ET; Richtung = Bruchseite; je Tag/OR hoechstens 1 Trade.
  BRK     Einstieg am Schluss der Bruchminute (Markt).
  AGR     Aggression (hoher Aufwand, hohes Ergebnis): in der Bruchminute oder den 2 folgenden (Schluss weiter ausserhalb)
          Minutendelta in Richtung >= Delta-Schwelle UND eine gefilterte grosse Marktorder (Bubble) in Richtung.
  RET     Rueckkehr an die OR-Kante (Nachladezone) innerhalb 60 min, danach erste Minute mit Schluss wieder ausserhalb
          und Minutendelta in Richtung >= Delta-Schwelle (Absorption an der Kante, dann Aggression). Abbruch bei einem
          Minutenschluss hinter dem OR-POC.
  Rauschfilter (kausal, nur Vortage): Delta-Schwelle = Mittel der 20 Vortage des 90%-Quantils |Minutendelta| RTH;
          Bubble-Schwelle = Mittel der 20 Vortage des 99,97%-Quantils der Marktordergroesse RTH (study14.bub_quantiles).
  Stop    S_POC 1 Tick hinter dem OR-POC | S_VA 1 Tick hinter VAL (Long) / VAH (Short) des OR-Profils.
  Ziele   PT k * OR-Range ab der Kante (k in 0.25..2.0; "Schutzlevel"), im Report je Fold aus der Trainings-Verteilung
          der Ausdehnung nach dem Bruch gewaehlt (Median bzw. 30%-Quantil) | R2 | EOD (Flat 15:59).
  Kontext dtrend (Tages-Trend: Vortagesschluss RTH vs. SMA20 der Vortagesschluesse in Trade-Richtung),
          pdva (Entscheidungspreis ausserhalb der Value Area des Vortags in Trade-Richtung),
          nrw (OR-Range < Median der 20 Vortage, Crabel).
Ausfuehrung fastexec (tickgenau, Markt, Latenz 100 ms, 1 Tick Slippage je Seite), 1 MNQ. Nur Forschung, keine Orders.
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
import xmarket as xm  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
OUT = os.environ.get("FOB_STUDY22_OUT", "A:/FOB-Data/_state/research/study22")
LOCK_NAME = "STUDY22_PROTOKOLL.lock.json"
CREDIT_RT = s15.G26_CREDIT_TICKS_RT
LAT_MS = 100.0
ORS = (15, 30)
ENTRIES = ("BRK", "AGR", "RET")
STOPS = ("S_POC", "S_VA")
KS = (0.25, 0.5, 0.75, 1.0, 1.5, 2.0)
XRUN = tuple(f"PT{k}" for k in KS) + ("R2", "EOD")          # im Lauf je Ereignis ausgefuehrt
EXS = ("PTmed", "PTq30", "R2", "EOD")                        # im Report waehlbar (PT je Fold aus Training)
FEATS = ("dtrend", "pdva", "nrw")
BASES = [(o, e, s) for o in ORS for e in ENTRIES for s in STOPS]  # 12
COMBOS = [(b, x) for b in range(len(BASES)) for x in range(len(EXS))]  # 48
FOLDS = s17.FOLDS
MIN_TRADES_PER_YEAR = 50
N_NULL = 1000
DEFAULT = (BASES.index((15, "RET", "S_POC")), EXS.index("PTmed"))    # video-nah, nur beschreibend
HIST_N = 20
LAST_BREAK = (12, 0)
RET_MIN = 60
AGR_MIN = 3
DIST_MIN, DIST_MAX = 8, 800
MIN_TGT_TICKS = 4
DELTA_Q, BUB_Q = 0.90, "0.9997"


# --------------------------------------------------------------------------------------------- reine Funktionen
def minute_stats(t, p, v, s, grid):
    """Je Minute (grid[i]-60s, grid[i]]: Schluss (letzter Trade, sonst Vorwert), Hoch, Tief, Delta, Index letzter Trade."""
    edges = np.concatenate(([grid[0] - MIN_NS], grid))
    k = np.searchsorted(t, edges, "right")
    n = len(grid); c = np.full(n, np.nan); hi = np.full(n, np.nan); lo = np.full(n, np.nan)
    dl = np.zeros(n); last = np.full(n, -1, np.int64)
    sv = s * v
    for i in range(n):
        a, b = k[i], k[i + 1]
        if b > a:
            c[i] = p[b - 1]; hi[i] = p[a:b].max(); lo[i] = p[a:b].min(); dl[i] = sv[a:b].sum(); last[i] = b - 1
        elif i > 0:
            c[i] = c[i - 1]; last[i] = last[i - 1]
    return c, hi, lo, dl, last


def or_levels(t, p, v, t0, t1) -> dict | None:
    import profile1d
    a, b = np.searchsorted(t, [t0, t1], "left")
    if b - a < 50:
        return None
    lo = int(p[a:b].min()); dense = np.bincount(p[a:b] - lo, weights=v[a:b].astype(np.float64)); nz = np.flatnonzero(dense > 0)
    va = profile1d.value_area(lo + nz, dense[nz])
    return {"orh": int(p[a:b].max()), "orl": lo, "poc": int(va["poc"]), "vah": int(va["vah"]), "val": int(va["val"]),
            "rng": int(p[a:b].max()) - lo}


def first_break(c, orh, orl, i0, i1):
    for i in range(i0, i1):
        if np.isfinite(c[i]):
            if c[i] > orh:
                return i, 1
            if c[i] < orl:
                return i, -1
    return None, 0


def agr_entry(c, dl, bub_min, side, edge, ib, i1, dthr):
    """Bruchminute oder die AGR_MIN-1 folgenden: Schluss ausserhalb, Delta in Richtung >= dthr, gefilterte Bubble in Richtung."""
    for i in range(ib, min(i1, ib + AGR_MIN)):
        if not (side * (c[i] - edge) > 0):
            return None
        if side * dl[i] >= dthr and bub_min[i] * side > 0:
            return i
    return None


def ret_entry(t, p, c, dl, last, side, edge, poc, ib, i1, dthr):
    """Nach dem Bruch: erste Beruehrung der Kante (Trade auf/hinter edge) innerhalb RET_MIN Minuten, danach erste Minute mit
    Schluss ausserhalb und Delta in Richtung >= dthr. Abbruch: Minutenschluss hinter dem POC oder Zeitablauf."""
    touched = False
    for i in range(ib + 1, min(i1, ib + 1 + RET_MIN, len(c))):
        if not np.isfinite(c[i]):
            continue
        if side * (c[i] - poc) < 0:
            return None
        if not touched:
            a = last[i - 1] + 1 if last[i - 1] >= 0 else 0; b = last[i] + 1
            if b > a and (side * (p[a:b] - edge) <= 0).any():
                touched = True
                if side * (c[i] - edge) > 0 and side * dl[i] >= dthr:
                    return i
            continue
        if side * (c[i] - edge) > 0 and side * dl[i] >= dthr:
            return i
    return None


def extension(t, p, k0, flat, side, edge, rng) -> float:
    """Ausdehnung nach dem Bruch bis Flat: max(side*(p-edge))/Range (ohne Stop) - Grundlage der Schutzlevel."""
    b = int(np.searchsorted(t, flat, "left"))
    if b <= k0 or rng <= 0:
        return 0.0
    return float(max(0, (side * (p[k0:b] - edge)).max()) / rng)


def day_summary(T) -> dict:
    """Kennzahlen eines Tages fuer die Vortags-Historie (nur RTH)."""
    d = T.day; a, b = np.searchsorted(T.t, [b6.et_ns(d, 9, 30), b6.et_ns(d, 16, 0)], "left")
    if b - a < 1000:
        return {}
    import profile1d
    p, v = T.p[a:b], T.v[a:b]
    lo = int(p.min()); dense = np.bincount(p - lo, weights=v.astype(np.float64)); nz = np.flatnonzero(dense > 0)
    va = profile1d.value_area(lo + nz, dense[nz])
    grid = b6.et_ns(d, 9, 31) + MIN_NS * np.arange(390, dtype=np.int64)
    _, _, _, dl, _ = minute_stats(T.t, T.p, T.v, T.s, grid)
    out = {"close": int(p[-1]), "vah": int(va["vah"]), "val": int(va["val"]), "poc": int(va["poc"]),
           "dq": float(np.quantile(np.abs(dl), DELTA_Q)), "bq": s14.bub_quantiles(T).get(BUB_Q)}
    for o in ORS:
        lv = or_levels(T.t, T.p, T.v, b6.et_ns(d, 9, 30), b6.et_ns(d, 9, 30) + o * MIN_NS)
        out[f"rng{o}"] = lv["rng"] if lv else None
    return out


def context(hist: list[dict]) -> dict | None:
    h = [x for x in hist if x]
    if len(h) < HIST_N:
        return None
    h = h[-HIST_N:]
    closes = np.array([x["close"] for x in h], float); bq = [x["bq"] for x in h if x.get("bq")]
    return {"trend": int(np.sign(closes[-1] - closes.mean())), "pd": h[-1], "dthr": float(np.mean([x["dq"] for x in h])),
            "bthr": float(np.mean(bq)) if len(bq) >= 10 else None,
            **{f"medrng{o}": float(np.median([x[f"rng{o}"] for x in h if x.get(f"rng{o}")])) for o in ORS}}


# --------------------------------------------------------------------------------------------- Ausfuehrung
def _sig(side, stop_px, tgt_px=None, r=None, tag="S22"):
    import tickengine as te
    stop = te.StopSpec("STRUCTURAL_ABSOLUTE", price=int(stop_px), ticks=1)
    if tgt_px is not None:
        tgt = te.TargetSpec("STRUCTURAL_TARGET", price=int(tgt_px))
    elif r is not None:
        tgt = te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=r)
    else:
        tgt = te.TargetSpec()
    return te.Signal(side, stop, tgt, contracts=1, tag=tag)


def _sig_fixed(side, dist, tgt_ticks=None, r=None, tag="S22C"):
    import tickengine as te
    stop = te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=int(dist))
    if tgt_ticks:
        tgt = te.TargetSpec("FIXED_TICKS", ticks=int(tgt_ticks))
    elif r is not None:
        tgt = te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=r)
    else:
        tgt = te.TargetSpec()
    return te.Signal(side, stop, tgt, contracts=1, tag=tag)


def run_one(T, k, sig, tv, fee, flat):
    import fastexec as fx
    import tickengine as te
    from risk import RiskManager
    cfg = te.EngineConfig(scale=4, tick_value=tv, fees_per_side=fee, slippage_ticks=1, latency_ms=LAT_MS, min_contracts=1,
                          max_contracts=1, flat_ts=int(flat))
    trs = fx.run_signals(T.day, T.p, T.t, [(int(k), sig)], RiskManager(s12._RISK, tv), cfg, sig.tag)
    return trs[0] if trs else None


def exec_variants(T, k, side, edge, rng, stop_px, tv, fee, flat):
    """Alle Ausstiege XRUN fuer einen Einstieg + Gegenrichtungs-Kontrolle (gleicher Stopabstand/Zielabstand ab Fill)."""
    ref = int(T.p[k]); res, ctl = [], []
    for x in XRUN:
        if x.startswith("PT"):
            tp = edge + side * int(round(float(x[2:]) * rng))
            if side * (tp - ref) < MIN_TGT_TICKS:
                res.append(None); ctl.append(None); continue
            sig = _sig(side, stop_px, tgt_px=tp)
        elif x == "R2":
            sig = _sig(side, stop_px, r=2.0)
        else:
            sig = _sig(side, stop_px)
        tr = run_one(T, k, sig, tv, fee, flat)
        if tr is None:
            res.append(None); ctl.append(None); continue
        dist = max(1, abs(int(tr.entry_px) - int(tr.stop_initial)))
        res.append((float(tr.net_usd), int(tr.entry_ts), int(tr.exit_ts), int(tr.gross_ticks), float(tr.fees_usd), int(tr.signal_ts), dist,
                    int(tr.entry_px), int(tr.exit_px), str(tr.reason)))
        tt = abs(tp - int(tr.entry_px)) if x.startswith("PT") else None
        c2 = run_one(T, k, _sig_fixed(-side, dist, tgt_ticks=tt, r=2.0 if x == "R2" else None), tv, fee, flat)
        ctl.append(float(c2.net_usd) if c2 else 0.0)
    return res, ctl


def day_events(T, hist: list[dict], tv: float, fee: float) -> dict:
    d = T.day; flat = b6.flat_ns(d); s0 = bars1m.session_start_ns(d)
    ctx = context(hist)
    out = {"day": d, "events": [], "ext": {}, "grid": s12.session_grid(T, s0, flat), "s0": int(s0), "ctx": None}
    if ctx is None or T.n == 0:
        return out
    out["ctx"] = {k: v for k, v in ctx.items() if k != "pd"}
    grid = b6.et_ns(d, 9, 31) + MIN_NS * np.arange(390, dtype=np.int64)   # Minutenenden 09:31..16:00
    c, hi, lo, dl, last = minute_stats(T.t, T.p, T.v, T.s, grid)
    en, gv, gs = s14.bubbles(T)
    bub_min = np.zeros(len(grid), np.int64)
    if ctx["bthr"]:
        big = gv >= ctx["bthr"]
        mi = np.searchsorted(grid, T.t[en[big]], "left")
        for m, sd in zip(mi, gs[big]):
            if 0 <= m < len(grid) and sd != 0:
                bub_min[m] = sd if bub_min[m] == 0 else (bub_min[m] if bub_min[m] == sd else 0)
    i_last = int(np.searchsorted(grid, b6.et_ns(d, *LAST_BREAK), "left"))
    pd = ctx["pd"]
    for o in ORS:
        lv = or_levels(T.t, T.p, T.v, b6.et_ns(d, 9, 30), b6.et_ns(d, 9, 30) + o * MIN_NS)
        if lv is None or lv["rng"] <= 0:
            continue
        ib, side = first_break(c, lv["orh"], lv["orl"], o, i_last)
        if ib is None:
            continue
        edge = lv["orh"] if side > 0 else lv["orl"]
        out["ext"][o] = {"side": side, "ext": extension(T.t, T.p, int(last[ib]), flat, side, edge, lv["rng"]), "rng": lv["rng"],
                         "ib": int(ib)}
        ent = {"BRK": ib, "AGR": agr_entry(c, dl, bub_min, side, edge, ib, i_last, ctx["dthr"]),
               "RET": ret_entry(T.t, T.p, c, dl, last, side, edge, lv["poc"], ib, i_last + RET_MIN, ctx["dthr"])}
        for e, ie in ent.items():
            if ie is None or last[ie] < 0:
                continue
            k = int(last[ie]); ref = int(T.p[k])
            ft = {"dtrend": ctx["trend"] == side, "pdva": bool(side * (ref - (pd["vah"] if side > 0 else pd["val"])) > 0),
                  "nrw": lv["rng"] < ctx[f"medrng{o}"]}
            for st in STOPS:
                sp = lv["poc"] if st == "S_POC" else (lv["val"] if side > 0 else lv["vah"])
                dist = side * (ref - (sp - side))
                if dist < DIST_MIN or dist > DIST_MAX:
                    continue
                res, ctl = exec_variants(T, k, side, edge, lv["rng"], sp, tv, fee, flat)
                out["events"].append({"b": BASES.index((o, e, st)), "k": k, "ts": int(T.t[k]), "f": int(side), "rng": lv["rng"],
                                      "bits": sum(1 << j for j, nm in enumerate(FEATS) if ft[nm]), "res": res, "ctl": ctl,
                                      "lv": lv, "dist0": int(dist)})
    return out


# --------------------------------------------------------------------------------------------- Lauf
def _guard_ok():
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")
    for nm in (LOCK_NAME, s14.LOCK_NAME, s15.LOCK_NAME):
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"{nm} nicht eingefroren oder geaendert: {v}")


def chunk_days(k: int, n: int) -> tuple[list[str], list[str]]:
    alld = xm.good_days("MNQ", "2019-01-01", DEV[1])
    tr = [d for d in alld if DEV[0] <= d <= DEV[1]]
    sz = math.ceil(len(tr) / n); mine = tr[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = alld.index(mine[0])
    return alld[max(0, j - HIST_N):j], mine


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = chunk_days(a.chunk, a.chunks)
    with rgd.ResearchGuard(f"study22-{a.chunk}", f"GENESIS Studie 22 Teil {a.chunk + 1}/{a.chunks}") as g:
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


# --------------------------------------------------------------------------------------------- Walk-Forward
def load_table(out: str, tv: float) -> dict:
    days = [d for d in s14._load(out, "days") if DEV[0] <= d["day"] <= DEV[1]]
    cols = defaultdict(list); ext = {o: [] for o in ORS}
    for di, d in enumerate(days):
        for o in ORS:
            if o in d["ext"]:
                ext[o].append((di, d["ext"][o]["ext"]))
        for r in d["events"]:
            row = [x if x is not None else (np.nan, 0, 0, 0, 0, 0, 0, 0, 0, "") for x in r["res"]]
            cols["dayi"].append(di); cols["b"].append(r["b"]); cols["bits"].append(r["bits"]); cols["ts"].append(r["ts"])
            cols["f"].append(r["f"]); cols["netS1"].append([x[0] for x in row]); cols["ent"].append([x[1] for x in row])
            cols["ext"].append([x[2] for x in row]); cols["sig"].append([x[5] for x in row])
            cols["ctl"].append([np.nan if x is None else x for x in r["ctl"]])
    nx = len(XRUN)
    bits = np.array(cols["bits"], dtype=np.int64)
    M = np.stack([(bits >> j) & 1 == 1 for j in range(len(FEATS))], axis=1) if len(bits) else np.zeros((0, len(FEATS)), bool)
    netS1 = np.array(cols["netS1"], dtype=float).reshape(-1, nx)
    return {"days": [d["day"] for d in days], "grid": {d["day"]: d["grid"] for d in days}, "s0": {d["day"]: d["s0"] for d in days},
            "dayi": np.array(cols["dayi"], dtype=np.int64), "b": np.array(cols["b"], dtype=np.int64), "M": M,
            "ts": np.array(cols["ts"], dtype=np.int64), "f": np.array(cols["f"], dtype=np.int64),
            "netS1": netS1, "net": netS1 + CREDIT_RT * tv,
            "ent": np.array(cols["ent"], dtype=np.int64).reshape(-1, nx), "ext": np.array(cols["ext"], dtype=np.int64).reshape(-1, nx),
            "sig": np.array(cols["sig"], dtype=np.int64).reshape(-1, nx),
            "ctl": np.array(cols["ctl"], dtype=float).reshape(-1, nx) + CREDIT_RT * tv,
            "extDist": {o: (np.array([a for a, _ in ext[o]], np.int64), np.array([b for _, b in ext[o]], float)) for o in ORS},
            "nDays": len(days)}


def pt_map(tab, trd) -> dict:
    """Schutzlevel je OR aus den TRAININGSTAGEN: k = naechster Rasterwert zum Median / 30%-Quantil der Ausdehnung."""
    out = {}
    for o in ORS:
        di, ex = tab["extDist"][o]; x = ex[np.isin(di, trd)]
        for nm, q in (("PTmed", 0.5), ("PTq30", 0.3)):
            v = float(np.quantile(x, q)) if len(x) else 1.0
            out[(o, nm)] = int(np.argmin([abs(k - v) for k in KS]))
    return out


def xcol(o, e, ptm) -> int:
    nm = EXS[e]
    if nm in ("PTmed", "PTq30"):
        return ptm[(o, nm)]
    return XRUN.index(nm)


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


def name(rule, combo, ptm=None) -> str:
    b, e = COMBOS[combo]; o, en, st = BASES[b]
    ex = EXS[e] + (f"(k={KS[ptm[(o, EXS[e])]]})" if ptm and EXS[e].startswith("PT") else "")
    return f"OR{o}|{en}|{st}|{ex}|" + ("&".join(("" if v else "!") + FEATS[j] for j, v in rule) or "ohneFilter")


def select_idx(tab, day_set, rule, combo, ptm):
    b, e = COMBOS[combo]; x = xcol(BASES[b][0], e, ptm)
    ev = np.flatnonzero(np.isin(tab["dayi"], day_set) & (tab["b"] == b))
    m = rule_mask(tab["M"][ev], rule) & ~np.isnan(tab["net"][ev, x])
    return ev[m], x                      # je Tag/Basis hoechstens 1 Ereignis -> keine Ueberlappung


def train_scores(tab, trd, R, ptm):
    nd = len(trd); remap = np.full(tab["nDays"], -1); remap[trd] = np.arange(nd); out = []
    for ri, rule in enumerate(R):
        for c in range(len(COMBOS)):
            idx, x = select_idx(tab, trd, rule, c, ptm)
            y = tab["net"][idx, x]
            if len(y) < 20:
                continue
            dsum = np.bincount(remap[tab["dayi"][idx]], weights=y, minlength=nd); sd = dsum.std(ddof=1)
            t = float(dsum.mean() / sd * math.sqrt(nd)) if sd > 0 else 0.0
            wsum, lsum = y[y > 0].sum(), -y[y <= 0].sum()
            out.append((t, int(len(y)), float(y.sum()), float(wsum / lsum) if lsum > 0 else float("inf"), ri, c))
    return out


def pf(x):
    return round(float(x[x > 0].sum() / -x[x <= 0].sum()), 3) if len(x) and (x <= 0).any() else None


def cmd_report(a) -> int:
    import pulse_p1 as p1
    tv, fee = b6._cost()
    tab = load_table(a.out, tv); days = np.array(tab["days"]); R = rules()
    rng = np.random.default_rng(22)
    folds, sel_all, null_all, dir_all, oos_daily = [], [], np.zeros(N_NULL), np.zeros(N_NULL), []
    for tr, te_ in FOLDS:
        trd = np.flatnonzero((days >= tr[0]) & (days <= tr[1])); ted = np.flatnonzero((days >= te_[0]) & (days <= te_[1]))
        ptm = pt_map(tab, trd)
        sc = train_scores(tab, trd, R, ptm)
        elig = [s for s in sc if s[1] >= MIN_TRADES_PER_YEAR * len(trd) / 252.0 and s[3] >= 1.10 and s[2] > 0]
        fold = {"train": tr, "test": te_, "ptK": {f"OR{o}|{nm}": KS[v] for (o, nm), v in ptm.items()}, "nScored": len(sc),
                "nEligible": len(elig)}
        dsum = np.zeros(len(ted)); remap = {d: k for k, d in enumerate(ted)}
        if elig:
            best = max(elig); rule, c = R[best[4]], best[5]
            idx, x = select_idx(tab, ted, rule, c, ptm); y = tab["net"][idx, x]
            fold.update({"selected": name(rule, c, ptm), "trainStats": {"t": round(best[0], 3), "trades": best[1], "net": round(best[2], 2),
                                                                        "pf": round(best[3], 3)},
                         "oos": {"trades": int(len(y)), "net": round(float(y.sum()), 2), "netS1": round(float(tab["netS1"][idx, x].sum()), 2),
                                 "pf": pf(y)}, "top10Train": []})
            for s in sorted(elig, reverse=True)[:10]:
                j, xx = select_idx(tab, ted, R[s[4]], s[5], ptm); z = tab["net"][j, xx]
                fold["top10Train"].append({"rule": name(R[s[4]], s[5], ptm), "trainT": round(s[0], 3), "trainTrades": s[1],
                                           "trainNet": round(s[2], 2), "oosTrades": int(len(z)), "oosNet": round(float(z.sum()), 2)})
            cache = {}
            for zz, pk in enumerate(rng.integers(0, len(elig), N_NULL)):
                if pk not in cache:
                    j, xx = select_idx(tab, ted, R[elig[pk][4]], elig[pk][5], ptm); cache[pk] = float(tab["net"][j, xx].sum())
                null_all[zz] += cache[pk]
            xc = np.where(np.isnan(tab["ctl"][idx, x]), 0.0, tab["ctl"][idx, x])
            flip = rng.random((N_NULL, len(idx))) < 0.5
            dir_all += np.where(flip, xc[None, :], y[None, :]).sum(axis=1)
            for q in idx:
                dsum[remap[tab["dayi"][q]]] += tab["net"][q, x]
            sel_all += [(int(q), x) for q in idx]
        else:
            fold["selected"] = None
        oos_daily.append(dsum); folds.append(fold)
    xs = np.array([tab["net"][q, x] for q, x in sel_all]); xs1 = np.array([tab["netS1"][q, x] for q, x in sel_all])
    dn = np.concatenate(oos_daily); real = float(xs.sum()) if len(xs) else 0.0
    by_year = defaultdict(float)
    for q, x in sel_all:
        by_year[tab["days"][tab["dayi"][q]][:4]] += tab["net"][q, x]
    grids = np.vstack([tab["grid"][d] for d in tab["days"]])
    ex_tot, nb, ex_day = 0.0, 0, defaultdict(float)
    for q, x in sel_all:
        d = tab["days"][tab["dayi"][q]]; s0 = tab["s0"][d]; side = int(tab["f"][q])
        tm = int((tab["sig"][q, x] - s0) // MIN_NS); xm_ = int(math.ceil((tab["ext"][q, x] - s0) / MIN_NS))
        if 0 <= tm < grids.shape[1] and tm < xm_ < grids.shape[1]:
            dd = grids[:, xm_] - grids[:, tm]; dd = dd[~np.isnan(dd)]
            if len(dd):
                bl = float(np.mean((side * dd - 2) * tv - 2 * fee)); ex_tot += tab["netS1"][q, x] - bl
                ex_day[tab["dayi"][q]] += tab["netS1"][q, x] - bl; nb += 1
    test_days = [d for _, te_ in FOLDS for d in np.flatnonzero((days >= te_[0]) & (days <= te_[1]))]
    exd = np.array([ex_day.get(d, 0.0) for d in test_days]); p_beta = float(p1.block_boot_p(exd)) if nb else float("nan")
    p_boot = float(p1.block_boot_p(dn)) if len(dn) > 10 and len(xs) else float("nan")
    gate = {"trades>=100": len(xs) >= 100, "pf(S1G)>=1.15": (pf(xs) or 0) >= 1.15,
            "netS1>0(Stress)": bool(len(xs1) and xs1.sum() > 0),
            "jedesOOSJahr>0": len(by_year) == 3 and all(v > 0 for v in by_year.values()),
            "bootstrap_p<0.05": not math.isnan(p_boot) and p_boot < 0.05,
            "zufallsRegel_p<0.10": bool(len(xs)) and float(np.mean(null_all >= real)) < 0.10,
            "zufallsRichtung_p<0.10": bool(len(xs)) and float(np.mean(dir_all >= real)) < 0.10,
            "beta:excess>0&p<0.10": ex_tot > 0 and not math.isnan(p_beta) and p_beta < 0.10}
    # Beschreibend: alle 12 Basen ohne Filter je Jahr (PT aus ganzer DEV-Verteilung, nur beschreibend)
    ptall = pt_map(tab, np.arange(tab["nDays"]))
    desc = {}
    for c in range(len(COMBOS)):
        row = {}
        for y in ("2021", "2022", "2023", "2024"):
            dd_ = np.flatnonzero(np.array([d[:4] == y for d in tab["days"]]))
            j, xx = select_idx(tab, dd_, (), c, ptall); v = tab["net"][j, xx]
            row[y] = {"trades": int(len(v)), "net": round(float(v.sum()), 2), "pf": pf(v)}
        desc[name((), c, ptall)] = row
    extq = {f"OR{o}": {str(q): round(float(np.quantile(tab["extDist"][o][1], q)), 3) for q in (0.1, 0.3, 0.5, 0.7, 0.9)}
            for o in ORS if len(tab["extDist"][o][1])}
    rep = {"study": "GENESIS Studie 22 (NY-ORB + Volumenprofil + gefilterter Orderflow + Tages-Trend, MNQ, Walk-Forward)",
           "protocol": "docs/genesis/STUDY22_PROTOKOLL.md", "events": int(len(tab["M"])), "days": tab["nDays"],
           "rulesPerFold": len(R) * len(COMBOS),
           "eventsPerBase": {f"OR{o}|{e}|{s}": int((tab["b"] == BASES.index((o, e, s))).sum()) for o, e, s in BASES},
           "featureRates": {nm: round(float(tab["M"][:, j].mean()), 4) for j, nm in enumerate(FEATS)} if len(tab["M"]) else {},
           "extensionQuantiles_R": extq, "folds": folds,
           "oos": {"trades": int(len(xs)), "netS1G": round(real, 2), "netS1": round(float(xs1.sum()), 2) if len(xs1) else 0.0, "pfS1G": pf(xs),
                   "byYear": {k: round(v, 2) for k, v in sorted(by_year.items())}, "dayMetrics": p1.day_metrics(dn) if len(dn) else {},
                   "pBoot": None if math.isnan(p_boot) else round(p_boot, 4),
                   "pRandomRule": round(float(np.mean(null_all >= real)), 4), "pRandomDir": round(float(np.mean(dir_all >= real)), 4),
                   "beta": {"excessNetS1": round(ex_tot, 2), "trades": nb, "pBoot": None if math.isnan(p_beta) else round(p_beta, 4)}},
           "gate": gate, "pass": all(gate.values()),
           "default_descriptive": name((), COMBOS.index(DEFAULT), ptall), "allBasesNoFilter_descriptive": desc}
    with open(os.path.join(a.out, "study22_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({k: rep[k] for k in ("oos", "gate", "pass", "extensionQuantiles_R", "eventsPerBase")}, indent=1, default=float))
    for f in folds:
        print(f["test"], f.get("ptK"), f.get("selected"), f.get("trainStats"), f.get("oos"))
    if a.log:
        prm = {"protocol": "STUDY22_PROTOKOLL.md", "engine": "fastexec tickgenau, Markt, Latenz 100 ms", "rulesPerFold": rep["rulesPerFold"],
               "selection": "Walk-Forward 3 Folds", "cost": "S1G primaer, S1 Stress"}
        recs = [("STUDY22/ORB-VP-OF-DTREND", "|".join(str(f.get("selected")) for f in folds), prm, DEV[0], DEV[1], "development",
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
