"""GENESIS Studie 15 – Orderflow im Kontext: Zone x Absorption x Bubble, Zonen-Ueberlappung, Ausbruch/Retest mit grossen Orders.

Protokoll (vorab registriert, eingefroren): docs/genesis/STUDY15_PROTOKOLL.md
  python study15.py run     --chunk K --chunks N [--out DIR]   Phase 1: alle Konfigurationen, S1, ganze DEV (fortsetzbar)
  python study15.py select  [--out DIR]                          Auswahl je Familie NUR auf DEV-A (2021-2022) -> selected.json
  python study15.py confirm --chunk K --chunks N [--out DIR]     Phase 2: Auswahl auf DEV-B: S1, S2 + Kontrollen
  python study15.py report  [--out DIR] [--log]                  Gate auf DEV-B, Holm, DSR, Ueberanpassungs-Diagnose
Bausteine (Footprint, Absorption-Schwelle, Bubbles, Zonen, HVN, Ausfuehrung) werden unveraendert aus study14.py importiert
(eingefroren, STUDY14-v1). Neu sind nur die Kombinationen. Primaere Kosten: S1 mit G26-Gutschrift 0,4 Tick je Seite ("S1G");
S1 (ohne Gutschrift) ist Stresstest. Kein Bid/Ask, kein Orderbuch. Nur Forschung: keine Orders, keine Broker, keine Live-Dateien.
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
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import study7 as s7  # noqa: E402
import study12 as s12  # noqa: E402
import study14 as s14  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
DEV_A, DEV_B = s14.DEV_A, s14.DEV_B
OUT = os.environ.get("FOB_STUDY15_OUT", "A:/FOB-Data/_state/research/study15")
LOCK_NAME = "STUDY15_PROTOKOLL.lock.json"
WARM = s14.WARM
G26_CREDIT_TICKS_RT = 0.8            # 0,4 Tick je Seite (G26_KOSTENMODELL.md), vorab festgelegt

# Laengere Haltedauern (zur Laufzeit in die Ausstiegstabelle von study14 eingetragen; die Datei selbst bleibt unveraendert)
NEW_EXITS = {"R3": ("R", 3.0, 3600), "T60": ("T", None, 3600)}
s14.EXITS.update(NEW_EXITS)

# --------------------------------------------------------------------------------------------- Raster (vorab fest)
SOURCES = ("HVN60", "HVN240", "HVN1440", "PDV", "PDP", "PWV", "PWP", "LVN", "VA5", "ZZ")
HVN_KEY = {"HVN60": (60, 70), "HVN240": (240, 70), "HVN1440": (1440, 80)}
QS = (0.999, 0.9997)
FADE_MODES = ("ABS1", "ABSR") + tuple(f"{m}{q}" for m in ("BUBA", "BUBI", "ABUB") for q in QS)
MOM_MODES = tuple(f"{m}{q}" for m in ("BRKB", "BRKR") for q in QS)
MODES = FADE_MODES + MOM_MODES
STOPS = (4, 10)
EXS = ("R1", "R2", "R3", "T15", "T60")
ABSF_GRID = [(bt, k, ex) for bt in ("T5", "R20") for k in (2.5, 3.0) for ex in ("R2", "R3", "T15", "T60")]
BAR_TYPES = ("T1", "T5", "R20")
ABS_L, ABS_K = 100, 2.0               # Absorption an der Zone: Lookback/Faktor wie Indikator-Standard
ABSF_L = 50
FAMILIES = ("ZABS", "BUBA", "BUBI", "ABUB", "BRKB", "BRKR", "ABSF")
CONTAMINATED = ("ABSF",)             # Richtung aus Studie 14 (DEV-A und DEV-B gesehen) -> nur beschreibend


def config_ids() -> list[str]:
    ids = [f"C|{src}|{m}|{s}|{ex}" for src in SOURCES for m in MODES for s in STOPS for ex in EXS]
    ids += [f"ABSF|{bt}|{k}|{ex}" for bt, k, ex in ABSF_GRID]
    return ids


def family(cid: str) -> str:
    if cid.startswith("ABSF|"):
        return "ABSF"
    m = cid.split("|")[2]
    return "ZABS" if m.startswith("ABS") else m[:4]


# --------------------------------------------------------------------------------------------- Zonen
def touches_sets(T, seg_ids: np.ndarray, ids: np.ndarray, sets: list[set], N: int, w: np.ndarray, arm: int = 8) -> list[tuple]:
    """Wie study14.touches_lvn, aber fuer beliebige Preis-Mengen je 5-Minuten-Segment: Zone = Preis in >= 2 der letzten N Segmente."""
    out = []; used: list[int] = []
    for k in range(len(sets)):
        hist = sets[max(0, k - N):k]
        if len(hist) < 2:
            continue
        cnt = defaultdict(int)
        for s in hist:
            for pz in s:
                cnt[pz] += 1
        Z = [pz for pz, c in cnt.items() if c >= 2]
        if not Z:
            continue
        a = int(np.searchsorted(ids, seg_ids[k], "left")); b = int(np.searchsorted(ids, seg_ids[k], "right"))
        if b <= a or not w[a:b].any():
            continue
        p0 = int(T.p[a]); seg = T.p[a:b]; ws = w[a:b]
        hits = []
        for z in Z:
            if abs(p0 - z) < arm or abs(p0 - z) > 40 or any(abs(z - u) <= 4 for u in used):
                continue
            ap = 1 if p0 > z else -1
            t = np.flatnonzero(((seg - z) * ap <= 0) & ws)
            if len(t):
                hits.append((a + int(t[0]), ap, z))
        for i, ap, z in sorted(hits):
            if any(abs(z - u) <= 4 for u in used):
                continue
            used.append(z); out.append((i, ap, z, z))
    return out


def va5_sets(T, s0: int) -> tuple[np.ndarray, np.ndarray, list[set]]:
    """5-Minuten-Profile: Kanten VAH/VAL (+-1 Tick). Zwei Segmente mit Kanten <= 2 Ticks auseinander -> Zone."""
    ids = s14.time_ids(T, s0, 5)
    if T.n == 0:
        return np.zeros(0, np.int64), ids, []
    st = np.concatenate(([0], np.flatnonzero(np.diff(ids)) + 1)); en = np.concatenate((st[1:], [T.n]))
    out = []
    for a, b in zip(st, en):
        p = T.p[a:b]; lo, hi = int(p.min()), int(p.max())
        if hi - lo < 8:
            out.append(set()); continue
        l0, d = s14.dense_profile(p, T.v[a:b]); va = s14.va_of(l0, d)
        s = set()
        for x in (int(va["vah"]), int(va["val"])):
            s.update((x - 1, x, x + 1))
        out.append(s)
    return ids[st], ids, out


def confluence(T, src: dict) -> list[tuple]:
    """Ueberlappung: Beruehrung einer Zone, waehrend <= 60 s zuvor eine Zone einer ANDEREN Quelle (gleiche Anlaufseite,
    Abstand <= 4 Ticks) beruehrt wurde. Ereignis = spaetere Beruehrung, Zone = Vereinigung. Hoechstens eines je 300 s und Seite."""
    ev = sorted((t[0], t[1], t[2], t[3], nm) for nm, lst in src.items() for t in lst)
    out = []
    for a, (i, ap, n1, f1, nm) in enumerate(ev):
        lo, hi = min(n1, f1), max(n1, f1)
        for b in range(a - 1, -1, -1):
            j, ap2, n2, f2, nm2 = ev[b]
            if T.t[i] - T.t[j] > 60 * NS:
                break
            if nm2 == nm or ap2 != ap:
                continue
            lo2, hi2 = min(n2, f2), max(n2, f2)
            if lo2 - 4 <= hi and hi2 + 4 >= lo:
                L, H = min(lo, lo2), max(hi, hi2)
                near, far = (H, L) if ap > 0 else (L, H)
                if not any(o[1] == ap and T.t[i] - T.t[o[0]] < 300 * NS for o in out):
                    out.append((int(i), int(ap), int(near), int(far)))
                break
    return out


def zone_touches(T, s0: int, ctx: dict, hvn_touch: dict, w: np.ndarray) -> dict:
    src = {nm: list(hvn_touch[key]) for nm, key in HVN_KEY.items()}

    def stat(levels):
        out = []
        for lv in levels:
            t = s14.touch_static(T, int(lv), w)
            if t:
                out.append((t[0], t[1], int(lv), int(lv)))
        return sorted(out)
    pd, pw = ctx.get("pd"), ctx.get("pw")
    src["PDV"] = stat((pd["vah"], pd["val"])) if pd else []
    src["PDP"] = stat((pd["poc"],)) if pd else []
    src["PWV"] = stat((pw["vah"], pw["val"])) if pw else []
    src["PWP"] = stat((pw["poc"],)) if pw else []
    src["LVN"] = s14.touches_lvn(T, s0, 0.15, 12, w)
    seg_ids, ids, sets = va5_sets(T, s0)
    src["VA5"] = touches_sets(T, seg_ids, ids, sets, 12, w)
    src["ZZ"] = confluence(T, {k: v for k, v in src.items()})
    return src


# --------------------------------------------------------------------------------------------- Ausloeser (je Beruehrung)
def _zone(touch):
    i, f, near, far = touch
    return int(i), int(f), int(near), int(far), min(near, far), max(near, far)


def trig_abs(T, B, flags, touch):
    """Absorption auf Fade-Seite (grosse Verkaufszellen im unteren Docht -> Long) in einer Kerze, die die Zone beruehrt (<= 180 s)."""
    i, f, near, far, lo, hi = _zone(touch); fu, fd = flags; tl = T.t[i] + 180 * NS
    for j in range(int(B.bar_of[i]), B.n):
        k = int(B.dec[j])
        if k < 0 or T.t[k] > tl:
            break
        if B.h[j] < lo or B.l[j] > hi:
            continue
        if (f > 0 and fd[j] and not fu[j]) or (f < 0 and fu[j] and not fd[j]):
            return (k, f, far)
    return None


def _bub_range(bub, i, tl):
    en, gv, gs, tsb = bub
    return int(np.searchsorted(en, i, "left")), int(np.searchsorted(tsb, tl, "right"))


def trig_buba(T, bub, thr, touch):
    """Absorbierte grosse Order: Bubble in Angriffsrichtung (-f) an der Zone (+-2), danach 30 s kein Durchbruch > 3 Ticks und
    Preis >= 1 Tick zurueck in Fade-Richtung -> Einstieg am letzten Trade dieser 30 s."""
    en, gv, gs, _ = bub
    i, f, near, far, lo, hi = _zone(touch); a, b = _bub_range(bub, i, T.t[i] + 180 * NS)
    for g in range(a, b):
        if gs[g] != -f or gv[g] < thr:
            continue
        e = int(en[g]); P = int(T.p[e])
        if P < lo - 2 or P > hi + 2:
            continue
        k = int(np.searchsorted(T.t, T.t[e] + 30 * NS, "right")) - 1
        if k <= e:
            continue
        x = f * (T.p[e + 1:k + 1] - P)
        if x.min() >= -3 and x[-1] >= 1:
            return (k, f, far)
    return None


def trig_bubi(T, bub, thr, touch):
    """Initiative grosse Order in Fade-Richtung an der Zone (+-4) -> Einstieg an der Bubble."""
    en, gv, gs, _ = bub
    i, f, near, far, lo, hi = _zone(touch); a, b = _bub_range(bub, i, T.t[i] + 180 * NS)
    for g in range(a, b):
        if gs[g] == f and gv[g] >= thr and lo - 4 <= T.p[en[g]] <= hi + 4:
            return (int(en[g]), f, far)
    return None


def trig_abub(T, B, flags, bub, thr, touch):
    """Absorptions-Kerze an der Zone UND grosse Order in Angriffsrichtung in derselben Kerze."""
    en, gv, gs, _ = bub
    i, f, near, far, lo, hi = _zone(touch); fu, fd = flags; tl = T.t[i] + 180 * NS
    for j in range(int(B.bar_of[i]), B.n):
        k = int(B.dec[j])
        if k < 0 or T.t[k] > tl:
            break
        if B.h[j] < lo or B.l[j] > hi:
            continue
        if not ((f > 0 and fd[j] and not fu[j]) or (f < 0 and fu[j] and not fd[j])):
            continue
        a = int(np.searchsorted(en, B.i0[j], "left")); b = int(np.searchsorted(en, min(B.i1[j], k), "right"))
        if ((gs[a:b] == -f) & (gv[a:b] >= thr)).any():
            return (k, f, far)
    return None


def trig_brk(T, bub, thr, touch, retest: bool):
    """Ausbruch durch die Zone (>= 4 Ticks hinter der fernen Kante <= 300 s, ohne vorher 8 Ticks Abprall) mit grosser Order in
    Ausbruchsrichtung zwischen Beruehrung und Ausbruch. retest: danach Ruecklauf an die ferne Kante (<= 600 s, +-1) und 2 Ticks Abprall."""
    en, gv, gs, _ = bub
    i, f, near, far, lo, hi = _zone(touch)
    b = int(np.searchsorted(T.t, T.t[i] + 300 * NS, "right"))
    y = f * (T.p[i:b] - far); z = f * (T.p[i:b] - near)
    th = np.flatnonzero(y <= -4); rej = np.flatnonzero(z >= 8)
    if not len(th) or (len(rej) and rej[0] < th[0]):
        return None
    k = i + int(th[0])
    a = int(np.searchsorted(en, i, "left")); c = int(np.searchsorted(en, k, "right"))
    if not ((gs[a:c] == -f) & (gv[a:c] >= thr)).any():
        return None
    if not retest:
        return (k, -f, near)
    e = int(np.searchsorted(T.t, T.t[k] + 600 * NS, "right"))
    seg = T.p[k + 1:e]
    r = np.flatnonzero(f * (seg - far) >= -1); fl = np.flatnonzero(f * (seg - near) >= 2)
    if not len(r) or (len(fl) and fl[0] <= r[0]):
        return None
    ri = k + 1 + int(r[0]); Pr = int(T.p[ri])
    e2 = int(np.searchsorted(T.t, T.t[ri] + 120 * NS, "right"))
    seg2 = T.p[ri + 1:e2]
    bo = np.flatnonzero(-f * (seg2 - Pr) >= 2); f2 = np.flatnonzero(f * (seg2 - near) >= 2)
    if not len(bo) or (len(f2) and f2[0] < bo[0]):
        return None
    return (ri + 1 + int(bo[0]), -f, near)


def absf_signals(T, B, thr, ex) -> list[dict]:
    """Gegenrichtung zu Studie 14 ABS: mit der Absorption handeln (grosse Kaufzellen im oberen Docht -> Long, Stop unter Kerzentief)."""
    fu, fd = s14.abs_flags(B, thr, 0)
    ok = B.dec >= 0; w = np.zeros(B.n, bool); w[ok] = s14.in_win(T.day, T.t[B.dec[ok]])
    out = []
    for j in np.flatnonzero(w & (fu ^ fd)):
        i = B.dec[j]; ref = T.p[i]
        c = s14.cand(i, 1, ex, stop_px=B.l[j], ref=ref) if fu[j] else s14.cand(i, -1, ex, stop_px=B.h[j], ref=ref)
        if c:
            out.append(c)
    return out


# --------------------------------------------------------------------------------------------- Kandidaten
def build_bars(T, s0: int) -> dict:
    return {"T1": s14.Bars(T, s14.time_ids(T, s0, 1), False), "T5": s14.Bars(T, s14.time_ids(T, s0, 5), False),
            "R20": s14.Bars(T, s14.range_ids(T.p, 20), True)}


def all_candidates(T, bars: dict, hist, hvn_touch: dict, only: set | None = None) -> dict:
    d = T.day; s0 = bars1m.session_start_ns(d); ctx = hist.ctx(d)
    want = (lambda cid: True) if only is None else (lambda cid: cid in only)
    w = s14.in_win(d, T.t)
    thr = {bt: {} for bt in BAR_TYPES}

    def th(bt, L, k):
        if (L, k) not in thr[bt]:
            B = bars[bt]; thr[bt][(L, k)] = s14.roll_thr(B.cn, B.cs, B.css, hist.carry[bt], L, k)
        return thr[bt][(L, k)]
    C = {}
    for bt, k, ex in ABSF_GRID:
        cid = f"ABSF|{bt}|{k}|{ex}"
        if want(cid):
            C[cid] = absf_signals(T, bars[bt], th(bt, ABSF_L, k), ex)
    need = {(cid.split("|")[1], cid.split("|")[2]) for cid in config_ids() if cid.startswith("C|") and want(cid)}
    if not need:
        return C
    src = zone_touches(T, s0, ctx, hvn_touch, w)
    en, gv, gs = s14.bubbles(T); bub = (en, gv, gs, T.t[en] if len(en) else np.zeros(0, np.int64))
    fl = {"T1": s14.abs_flags(bars["T1"], th("T1", ABS_L, ABS_K), 0), "R20": s14.abs_flags(bars["R20"], th("R20", ABS_L, ABS_K), 0)}
    for sname in SOURCES:
        for m in MODES:
            if (sname, m) not in need:
                continue
            q = m[4:]
            qt = ctx.get("bq" + q) if q else None
            trig = []
            for t in src[sname]:
                if m == "ABS1":
                    r = trig_abs(T, bars["T1"], fl["T1"], t)
                elif m == "ABSR":
                    r = trig_abs(T, bars["R20"], fl["R20"], t)
                elif qt is None:
                    r = None
                elif m.startswith("BUBA"):
                    r = trig_buba(T, bub, max(20.0, qt), t)
                elif m.startswith("BUBI"):
                    r = trig_bubi(T, bub, max(20.0, qt), t)
                elif m.startswith("ABUB"):
                    r = trig_abub(T, bars["T1"], fl["T1"], bub, max(20.0, qt), t)
                elif m.startswith("BRKB"):
                    r = trig_brk(T, bub, max(20.0, qt), t, False)
                else:
                    r = trig_brk(T, bub, max(20.0, qt), t, True)
                if r and s14.in_win(d, T.t[r[0]:r[0] + 1])[0]:
                    trig.append(r)
            for s in STOPS:
                for ex in EXS:
                    cid = f"C|{sname}|{m}|{s}|{ex}"
                    if want(cid):
                        cs = [s14.cand(k, sd, ex, stop_px=edge, stop_ticks=s, ref=T.p[k]) for k, sd, edge in trig]
                        C[cid] = [c for c in cs if c]
    return {k: sorted(v, key=lambda c: c["i"]) for k, v in C.items()}


# --------------------------------------------------------------------------------------------- Laeufe
def _guard_ok():
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 15 nicht eingefroren oder geaendert: {v}")
    v14 = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", s14.LOCK_NAME))
    if not v14["ok"]:
        raise rr.RegisterViolation(f"Bausteine aus Studie 14 geaendert: {v14}")


def _process(g, days_warm, days, outdir, fn, tag):
    hist = s14.Hist14(); allk = days_warm + days
    for k, day in enumerate(allk):
        trade = k >= len(days_warm)
        pth = os.path.join(outdir, f"{day}.pkl")
        g.check(); t0 = time.time()
        T = s14._load_ticks(g, day)
        bars = build_bars(T, bars1m.session_start_ns(day))
        hvn_touch = hist.hvn.feed_day(T, hist.k)
        if trade and not os.path.exists(pth):
            res = fn(T, bars, hist, hvn_touch)
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
        hist.update(T, bars, s14.rth_update(T)); hist.k += 1
        del T, bars
        if k % 10 == 0:
            print(f"[{tag}] {day} {k + 1}/{len(allk)} {time.time() - t0:.2f}s", flush=True)


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = s14._chunk_days(a.chunk, a.chunks, DEV)

    def fn(T, bars, hist, hvn_touch):
        flat = b6.flat_ns(T.day); C = all_candidates(T, bars, hist, hvn_touch)
        return {"day": T.day, "n": {cid: len(v) for cid, v in C.items() if v},
                "S1": {cid: s14.execute(T, v, 1, tv, fee, flat, "S15") for cid, v in C.items() if v},
                "grid": s12.session_grid(T, bars1m.session_start_ns(T.day), flat), "s0": int(bars1m.session_start_ns(T.day))}
    with rgd.ResearchGuard(f"study15-{a.chunk}", f"GENESIS Studie 15 Phase 1 Teil {a.chunk + 1}/{a.chunks}") as g:
        _process(g, warm, days, out, fn, f"run{a.chunk}")
    print("RUN_DONE", flush=True)
    return 0


def credit(tv: float) -> float:
    return G26_CREDIT_TICKS_RT * tv


def g26(trs: list[dict], tv: float) -> list[dict]:
    c = credit(tv)
    return [dict(t, net=t["net"] + c) for t in trs]


def per_config(days: list[dict], key: str = "S1") -> dict:
    return s14.per_config(days, key)


def cmd_select(a) -> int:
    tv, _ = b6._cost()
    days = s14._load(a.out, "days")
    A = [d for d in days if DEV_A[0] <= d["day"] <= DEV_A[1]]
    acc = per_config(A)
    table = {cid: b6.metrics(g26([t for _, t in acc.get(cid, [])], tv)) for cid in config_ids()}
    sel = {}
    for fam in FAMILIES:
        ok = [(m.get("net", 0), cid) for cid, m in table.items() if family(cid) == fam and m.get("trades", 0) >= 150
              and (m.get("pf") or 0) >= 1.10]
        sel[fam] = max(ok)[1] if ok else None
    res = {"rule": "je Familie hoechstes S1G-Netto auf DEV-A unter trades>=150 und PF>=1.10", "devA": DEV_A, "days": len(A),
           "selected": sel, "nConfigs": len(table)}
    with open(os.path.join(a.out, "selected.json"), "w", encoding="utf-8") as fh:
        json.dump(res, fh, indent=1)
    with open(os.path.join(a.out, "devA_table.json"), "w", encoding="utf-8") as fh:
        json.dump(table, fh)
    print(json.dumps(res, indent=1))
    return 0


def cmd_confirm(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    with open(os.path.join(a.out, "selected.json"), encoding="utf-8") as fh:
        sel = {c for c in json.load(fh)["selected"].values() if c}
    out = os.path.join(a.out, "confirm"); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = s14._chunk_days(a.chunk, a.chunks, DEV_B)

    def fn(T, bars, hist, hvn_touch):
        flat = b6.flat_ns(T.day); C = all_candidates(T, bars, hist, hvn_touch, only=sel)
        res = {"day": T.day, "S1": {}, "S2": {}, "CTRL": {}}
        for cid in sel:
            v = C.get(cid, [])
            res["S1"][cid] = s14.execute(T, v, 1, tv, fee, flat, "S15"); res["S2"][cid] = s14.execute(T, v, 2, tv, fee, flat, "S15")
            res["CTRL"][cid] = s14.controls(T, cid, res["S1"][cid], tv, fee, flat)
        return res
    with rgd.ResearchGuard(f"study15c-{a.chunk}", f"GENESIS Studie 15 Phase 2 Teil {a.chunk + 1}/{a.chunks}") as g:
        _process(g, warm, days, out, fn, f"conf{a.chunk}")
    print("CONFIRM_DONE", flush=True)
    return 0


def cmd_report(a) -> int:
    import pulse_p1 as p1
    import research_register as rr
    tv, fee = b6._cost(); cr = credit(tv)
    with open(os.path.join(a.out, "selected.json"), encoding="utf-8") as fh:
        selj = json.load(fh)
    days = s14._load(a.out, "days")
    A = [d for d in days if DEV_A[0] <= d["day"] <= DEV_A[1]]; Bd = [d for d in days if DEV_B[0] <= d["day"] <= DEV_B[1]]
    accA, accB = per_config(A), per_config(Bd)
    ids = config_ids()
    mA = {c: b6.metrics(g26([t for _, t in accA.get(c, [])], tv)) for c in ids}
    mB = {c: b6.metrics(g26([t for _, t in accB.get(c, [])], tv)) for c in ids}
    diag = {}
    for fam in FAMILIES:
        cs = [c for c in ids if family(c) == fam]
        both = [c for c in cs if mA[c].get("trades", 0) >= 50 and mB[c].get("trades", 0) >= 50]
        top = sorted(cs, key=lambda c: mA[c].get("net", -1e18) if mA[c].get("trades", 0) >= 150 else -1e18, reverse=True)[:10]
        diag[fam] = {"configs": len(cs), "spearmanNetAvsB": round(s14.spearman([mA[c]["net"] for c in both], [mB[c]["net"] for c in both]), 3),
                     "nBoth": len(both), "positiveA": sum(1 for c in cs if (mA[c].get("net") or 0) > 0),
                     "top10A": [{"cid": c, "A": {k: mA[c].get(k) for k in ("trades", "pf", "net")},
                                 "B": {k: mB[c].get(k) for k in ("trades", "pf", "net")}} for c in top],
                     "shareBpositiveTop10": round(float(np.mean([(mB[c].get("net") or 0) > 0 for c in top])), 2) if top else None}
    conf = s14._load(a.out, "confirm") if os.path.isdir(os.path.join(a.out, "confirm")) else []
    grids = np.vstack([d["grid"] for d in Bd]) if Bd else None
    s0_by = {d["day"]: d["s0"] for d in Bd}
    H, pboot, srs = {}, {}, {}
    for fam, cid in selj["selected"].items():
        if not cid:
            H[fam] = {"cid": None, "pass": False, "reason": "keine Konfiguration erfuellt auf DEV-A trades>=150 und PF>=1.10 (S1G)"}
            continue
        r = {"cid": cid, "devA": mA[cid]}
        recs = [(d["day"], t) for d in conf for t in d["S1"][cid]]
        r["S1G"] = b6.metrics(g26([t for _, t in recs], tv)); r["S1"] = b6.metrics([t for _, t in recs])
        r["S2"] = b6.metrics([t for d in conf for t in d["S2"][cid]])
        dn = np.array([sum(t["net"] + cr for t in d["S1"][cid]) for d in conf], dtype=float)
        r["dayMetrics"] = p1.day_metrics(dn) if len(dn) else {}
        r["byYear"] = {y: b6.metrics(g26([t for dd, t in recs if dd[:4] == y], tv)) for y in ("2023", "2024")}
        r["bySide"] = {s: b6.metrics(g26([t for _, t in recs if t["side"] == sv], tv)) for s, sv in (("long", 1), ("short", -1))}
        r["exitReasons"] = {k: sum(1 for _, t in recs if t["reason"] == k) for k in sorted({t["reason"] for _, t in recs})}
        r["maxTradesPerDay"] = int(max((len(d["S1"][cid]) for d in conf), default=0))
        real = r["S1"].get("net", 0.0); cd, ct = defaultdict(float), defaultdict(float)
        for d in conf:
            for s_, v in d["CTRL"][cid]["dir"].items():
                cd[s_] += v
            for s_, v in d["CTRL"][cid]["time"].items():
                ct[s_] += v
        r["control"] = {"pDir": round(float(np.mean([v >= real for v in cd.values()])), 4) if cd else float("nan"),
                        "pTime": round(float(np.mean([v >= real for v in ct.values()])), 4) if ct else float("nan"),
                        "dirMeanNet": round(float(np.mean(list(cd.values()))), 2) if cd else None,
                        "timeMeanNet": round(float(np.mean(list(ct.values()))), 2) if ct else None, "basis": "S1"}
        ex_day = np.zeros(len(conf)); ex_tot = 0.0; nb = 0
        dayidx = {d["day"]: k for k, d in enumerate(Bd)}
        for i, d in enumerate(conf):
            if d["day"] not in dayidx:
                continue
            for t in d["S1"][cid]:
                tm = int((t["T"] - s0_by[d["day"]]) // MIN_NS); xm = int(math.ceil((t["exit_ts"] - s0_by[d["day"]]) / MIN_NS))
                bl = s12.baseline(grids, tm, max(xm, tm + 1), 1, tv, fee)
                if not math.isnan(bl):
                    ex_day[i] += t["net"] - bl; ex_tot += t["net"] - bl; nb += 1
        r["beta"] = {"excessNet": round(ex_tot, 2), "trades": nb, "pBoot": round(float(p1.block_boot_p(ex_day)), 4) if nb else float("nan"),
                     "basis": "S1"}
        sh = np.array([t["net"] + cr for _, t in recs if t["side"] < 0])
        r["symmetry"] = {"shortTrades": int(len(sh)), "shortNet": round(float(sh.sum()), 2), "pShortNegative": round(s7.side_negative_p(sh), 4)}
        pboot[fam] = p1.block_boot_p(dn) if r["S1"].get("trades", 0) else float("nan")
        sd = dn.std(ddof=1) if len(dn) > 1 else 0
        srs[fam] = float(dn.mean() / sd) if sd > 0 else float("nan"); r["_dn"] = dn
        H[fam] = r
    hp = p1.holm(pboot) if pboot else {}
    log = rr._read_log(rr.LOG)
    n_logged = len({(x["strategy"], x["configId"]) for x in log if not x["strategy"].startswith("STUDY15/")})
    n_known = n_logged + len(ids); n_cons = n_known + 30
    for fam, r in H.items():
        if not r.get("cid"):
            continue
        s1g = r["S1G"]; neg = sum(1 for y in r["byYear"].values() if y.get("trades", 0) and y.get("net", 0) < 0); sy = r["symmetry"]
        ph = hp.get(fam, float("nan"))
        gate = {"trades>=100": s1g.get("trades", 0) >= 100, "pf(S1G)>=1.10": (s1g.get("pf") or 0) >= 1.10,
                "expectancy(S1G)>0": (s1g.get("expectancy") or 0) > 0, "netS1>0(Stress)": (r["S1"].get("net") or 0) > 0,
                "pDir<0.10": r["control"]["pDir"] < 0.10, "pTime<0.10(kausal)": r["control"]["pTime"] < 0.10,
                "holm<=0.20": not math.isnan(ph) and ph <= 0.20, "kill:keinNegJahr": neg == 0,
                "beta:excess>0&p<0.10": r["beta"]["excessNet"] > 0 and not math.isnan(r["beta"]["pBoot"]) and r["beta"]["pBoot"] < 0.10,
                "symmetry:shortNotSigNeg": math.isnan(sy["pShortNegative"]) or not (sy["shortNet"] < 0 and sy["pShortNegative"] < 0.10)}
        r.update({"gate": gate, "pass": all(gate.values()) and fam not in CONTAMINATED,
                  "gateAllTrue": all(gate.values()), "contaminated": fam in CONTAMINATED,
                  "pBoot": round(float(pboot[fam]), 4), "pHolm": round(float(ph), 4),
                  "daySharpe": round(srs[fam], 4) if not math.isnan(srs[fam]) else None,
                  "dsr": {str(N): round(b6.deflated_sharpe(r["_dn"], [v for v in srs.values() if not math.isnan(v)], N), 4)
                          for N in (n_known, n_cons)} if len(r["_dn"]) > 2 else {}})
    rep = {"study": "GENESIS Studie 15 (Orderflow im Kontext: Zone x Absorption x Bubble)", "protocol": "docs/genesis/STUDY15_PROTOKOLL.md",
           "devA": DEV_A, "devB": DEV_B, "daysA": len(A), "daysB": len(Bd), "nConfigs": len(ids),
           "C_RT_ticks_S1": round(2 + 2 * fee / tv, 3), "C_RT_ticks_S1G": round(2 + 2 * fee / tv - G26_CREDIT_TICKS_RT, 3),
           "selection": selj, "families": {f: {k: v for k, v in r.items() if not k.startswith("_")} for f, r in H.items()},
           "overfitDiagnostics": diag, "multipleTesting": {"configs": len(ids), "loggedBefore": n_logged, "NKnown": n_known, "NConservative": n_cons},
           "survivors": [f for f, r in H.items() if r.get("pass")],
           "contaminatedGateAllTrue": [f for f, r in H.items() if r.get("contaminated") and r.get("gateAllTrue")]}
    with open(os.path.join(a.out, "study15_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"], "selected": selj["selected"]}, indent=1, default=float))
    if a.log:
        prm = {"protocol": "STUDY15_PROTOKOLL.md", "engine": "fastexec tickgenau, Markt, Latenz 100 ms", "grid": len(ids),
               "selection": "DEV-A", "gate": "DEV-B", "cost": "S1G primaer, S1 Stress"}
        recs = [(f"STUDY15/{fam}", r.get("cid") or "none", prm, DEV[0], DEV[1], "development",
                 {"trades": r.get("S1G", {}).get("trades", 0), "net": r.get("S1G", {}).get("net"), "pf": r.get("S1G", {}).get("pf"),
                  "pDir": r.get("control", {}).get("pDir"), "pTime": r.get("control", {}).get("pTime"), "pHolm": r.get("pHolm"),
                  "pass": r.get("pass", False), "gridConfigsInFamily": diag[fam]["configs"]}) for fam, r in H.items()]
        n = s12._locked_append(recs)
        print(f"log: {n} -> {n + len(recs)}")
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    for name in ("run", "confirm"):
        r = sub.add_parser(name); r.add_argument("--out", default=OUT); r.add_argument("--chunk", type=int, default=0)
        r.add_argument("--chunks", type=int, default=1)
    for name in ("select", "report"):
        q = sub.add_parser(name); q.add_argument("--out", default=OUT)
        if name == "report":
            q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "select": cmd_select, "confirm": cmd_confirm, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    raise SystemExit(main())
