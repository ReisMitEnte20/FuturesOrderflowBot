"""GENESIS Studie 14 – Orderflow-Scalping mit Einstellungs-Suche (Footprint, Range-Kerzen, Bubbles, Volumenprofile, HVN).

Protokoll (vorab registriert, eingefroren): docs/genesis/STUDY14_PROTOKOLL.md
  python study14.py run     --chunk K --chunks N [--out DIR]   Phase 1: alle Konfigurationen, S1, ganze DEV (Tagesdateien, fortsetzbar)
  python study14.py select  [--out DIR]                          Auswahl je Familie NUR auf DEV-A (2021-2022) -> selected.json
  python study14.py confirm --chunk K --chunks N [--out DIR]     Phase 2: ausgewaehlte Konfigurationen auf DEV-B: S2 + Kontrollen
  python study14.py report  [--out DIR] [--log]                  Gate auf DEV-B, Holm, DSR, Ueberanpassungs-Diagnose
Signale nur aus Trades bis zum Entscheidungstrade (Preis, Volumen, Aggressorseite). Fill fruehestens 100 ms nach der Entscheidung
(fastexec, tickgenau). Kein Bid/Ask, kein Orderbuch. Nur Forschung: keine Orders, keine Broker, keine Live-Dateien.
Footprint = Volumen je Preis und Aggressorseite (das ist exakt, was ATAS als Ask/Bid-Volumen einer Footprint-Zelle zeigt).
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
from datetime import date

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import study7 as s7  # noqa: E402
import study12 as s12  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
DEV_A = ("2021-01-01", "2022-12-31")
DEV_B = ("2023-01-01", "2024-06-30")
OUT = os.environ.get("FOB_STUDY14_OUT", "A:/FOB-Data/_state/research/study14")
LOCK_NAME = "STUDY14_PROTOKOLL.lock.json"
COLS = ["timestamp_utc", "price_ticks", "volume", "side"]
LAT_MS = 100.0
WARM = 20
MAX_TRADES = 15
WIN = ((9, 35), (15, 45))            # Entscheidungsfenster ET
DIST_MIN, DIST_MAX = 4, 60
SEEDS = b6.SEEDS
FAMILIES = ("ABS", "HVN", "BUBM", "BUBP", "BRK", "LVL")

EXITS = {"R1": ("R", 1.0, 1800), "R2": ("R", 2.0, 1800), "T3": ("T", None, 180), "T5": ("T", None, 300),
         "T10": ("T", None, 600), "T15": ("T", None, 900)}
BAR_TYPES = ("T1", "T3", "T5", "R10", "R20", "R40")

# --------------------------------------------------------------------------------------------- Raster (vorab fest)
ABS_GRID = [(bt, L, k, mv, ex) for bt in BAR_TYPES for L in (50, 100, 200) for k in (1.5, 2.0, 2.5, 3.0) for mv in (0, 100)
            for ex in ("R1", "R2", "T10")]
BUBM_GRID = [(q, d, ex) for q in (0.999, 0.9997, 0.9999) for d in (8, 16) for ex in ("R1", "R2", "T3")]
BUBP_GRID = [(q, r, ex) for q in (0.999, 0.9997, 0.9999) for r in (4, 8) for ex in ("R1", "R2", "T5")]
BRK_GRID = [(bt, N, k, ex) for bt in ("T1", "T5", "R10", "R20") for N in (6, 12) for k in (1.5, 2.5) for ex in ("R1", "R2", "T10")]
LVL_SETS = ("PDVA", "PDPOC", "PWVA", "PWPOC", "LVN15_12", "LVN15_36", "LVN30_12", "LVN30_36")
MODES = ("FADE", "FADE_ABS", "FADE_DELTA", "BREAK")
LVL_GRID = [(ls, m, s, ex) for ls in LVL_SETS for m in MODES for s in (6, 12) for ex in ("R1", "R2", "T15")]
HVN_TF = (30, 60, 240, 1440)
HVN_GRID = [(tf, th, m, s, ex) for tf in HVN_TF for th in (60, 70, 80) for m in MODES for s in (2, 6) for ex in ("R1", "R2", "T15")]
HVN_DROP, HVN_MINW, HVN_GAP, HVN_GRACE_MIN, HVN_KEEP_DAYS = 80, 5, 3, 5, 5


def config_ids() -> list[str]:
    ids = [f"ABS|{bt}|{L}|{k}|{mv}|{ex}" for bt, L, k, mv, ex in ABS_GRID]
    ids += [f"BUBM|{q}|{d}|{ex}" for q, d, ex in BUBM_GRID]
    ids += [f"BUBP|{q}|{r}|{ex}" for q, r, ex in BUBP_GRID]
    ids += [f"BRK|{bt}|{N}|{k}|{ex}" for bt, N, k, ex in BRK_GRID]
    ids += [f"LVL|{ls}|{m}|{s}|{ex}" for ls, m, s, ex in LVL_GRID]
    ids += [f"HVN|{tf}|{th}|{m}|{s}|{ex}" for tf, th, m, s, ex in HVN_GRID]
    return ids


def family(cid: str) -> str:
    return cid.split("|", 1)[0]


# --------------------------------------------------------------------------------------------- Kerzen + Footprint
class Bars:
    """Kerzen eines Typs fuer eine Tagesdatei. dec[j] = Index des Entscheidungstrades (-1 = Kerze nicht abgeschlossen)."""

    def __init__(self, T, ids: np.ndarray, range_bars: bool):
        n = T.n
        st = np.concatenate(([0], np.flatnonzero(np.diff(ids)) + 1)) if n else np.zeros(0, dtype=np.int64)
        en = np.concatenate((st[1:], [n])) - 1 if n else np.zeros(0, dtype=np.int64)
        self.i0, self.i1 = st.astype(np.int64), en.astype(np.int64)
        nb = len(st); self.n = nb
        self.o = T.p[st] if nb else np.zeros(0, np.int64)
        self.c = T.p[en] if nb else np.zeros(0, np.int64)
        self.h = np.maximum.reduceat(T.p, st) if nb else np.zeros(0, np.int64)
        self.l = np.minimum.reduceat(T.p, st) if nb else np.zeros(0, np.int64)
        sv = np.where(T.s > 0, T.v, np.where(T.s < 0, -T.v, 0))
        self.delta = np.add.reduceat(sv, st) if nb else np.zeros(0, np.int64)
        # Entscheidung: Range -> der brechende Trade (erster Trade der Folgekerze); Zeit -> letzter Trade der Kerze (Folgekerze existiert)
        self.dec = np.full(nb, -1, dtype=np.int64)
        if nb > 1:
            self.dec[:-1] = st[1:] if range_bars else en[:-1]
        # Footprint-Zellen
        bar_of = np.repeat(np.arange(nb), en - st + 1) if nb else np.zeros(0, np.int64)
        self.bar_of = bar_of
        m = T.s != 0
        if nb and m.any():
            pmin = int(T.p.min()); W = int(T.p.max()) - pmin + 1
            key = (bar_of[m].astype(np.int64) * W + (T.p[m] - pmin)) * 2 + (T.s[m] > 0)
            uk, inv = np.unique(key, return_inverse=True)
            vol = np.bincount(inv, weights=T.v[m].astype(np.float64))
            cb = uk // (2 * W); cp = pmin + (uk // 2) % W; ca = uk % 2
        else:
            cb = cp = ca = np.zeros(0, np.int64); vol = np.zeros(0)
        self.cn = np.bincount(cb, minlength=nb).astype(np.float64)
        self.cs = np.bincount(cb, weights=vol, minlength=nb)
        self.css = np.bincount(cb, weights=vol * vol, minlength=nb)
        top = np.maximum(self.o, self.c); bot = np.minimum(self.o, self.c)
        up = (ca == 1) & (cp > top[cb]) if len(cb) else np.zeros(0, bool)
        dn = (ca == 0) & (cp < bot[cb]) if len(cb) else np.zeros(0, bool)
        self.ub, self.uv = cb[up], vol[up]
        self.db, self.dv = cb[dn], vol[dn]


def time_ids(T, s0: int, minutes: int) -> np.ndarray:
    return ((T.t - s0) // (minutes * MIN_NS)).astype(np.int64)


def range_ids(p: np.ndarray, R: int) -> np.ndarray:
    """Range-Kerzen: neue Kerze, sobald max(H, x) - min(L, x) > R Ticks; der brechende Trade eroeffnet die neue Kerze."""
    n = len(p)
    if n == 0:
        return np.zeros(0, dtype=np.int64)
    chg = np.concatenate(([0], np.flatnonzero(np.diff(p)) + 1))
    pc = p[chg].tolist(); out = np.empty(len(chg), dtype=np.int64)
    b = 0; lo = hi = pc[0]
    for j, x in enumerate(pc):
        if x > hi:
            if x - lo > R:
                b += 1; lo = hi = x
            else:
                hi = x
        elif x < lo:
            if hi - x > R:
                b += 1; lo = hi = x
            else:
                lo = x
        out[j] = b
    ids = np.zeros(n, dtype=np.int64); ids[chg] = out
    return np.maximum.accumulate(ids)


def build_bars(T, s0: int) -> dict:
    out = {}
    for bt in BAR_TYPES:
        if bt[0] == "T":
            out[bt] = Bars(T, time_ids(T, s0, int(bt[1:])), False)
        else:
            out[bt] = Bars(T, range_ids(T.p, int(bt[1:])), True)
    return out


def roll_thr(cn, cs, css, carry: tuple | None, L: int, k: float) -> np.ndarray:
    """ATAS-Schwelle Mittelwert + k * Standardabweichung (Grundgesamtheit) aller Zellen der letzten L Kerzen inkl. aktueller."""
    if carry is not None:
        cn = np.concatenate((carry[0], cn)); cs = np.concatenate((carry[1], cs)); css = np.concatenate((carry[2], css))
        off = len(carry[0])
    else:
        off = 0
    C = [np.concatenate(([0.0], np.cumsum(x))) for x in (cn, cs, css)]
    g = np.arange(off, len(cn)); a = np.maximum(0, g - L + 1)
    N = C[0][g + 1] - C[0][a]; S = C[1][g + 1] - C[1][a]; SS = C[2][g + 1] - C[2][a]
    with np.errstate(invalid="ignore", divide="ignore"):
        mean = S / N; var = np.maximum(SS / N - mean * mean, 0.0)
        thr = mean + k * np.sqrt(var)
    thr[N < 2] = np.inf
    return thr


# --------------------------------------------------------------------------------------------- Hilfen
def in_win(day: str, ts: np.ndarray) -> np.ndarray:
    a = b6.et_ns(day, *WIN[0]); b = b6.et_ns(day, *WIN[1])
    return (ts >= a) & (ts < b)


def cand(i, side, ex, stop_px=None, stop_ticks=1, dist=None, ref=None) -> dict | None:
    """Stop entweder strukturell (Preis + Versatz hinter dem Preis) oder fester Abstand ab Fill. ref = Preis am Entscheidungstrade."""
    i = int(i); side = int(side)
    if stop_px is not None:
        sp = int(stop_px) - side * int(stop_ticks)
        d = side * (int(ref) - sp)
        if d < DIST_MIN or d > DIST_MAX:
            return None
        return {"i": i, "side": side, "ex": ex, "sp": int(stop_px), "st": int(stop_ticks), "d": int(d)}
    return {"i": i, "side": side, "ex": ex, "dist": int(dist), "d": int(dist)}


def abs_flags(B: Bars, thr: np.ndarray, mv: int) -> tuple[np.ndarray, np.ndarray]:
    nb = B.n
    mu = B.uv >= thr[B.ub] if len(B.ub) else np.zeros(0, bool)
    md = B.dv >= thr[B.db] if len(B.db) else np.zeros(0, bool)
    us = np.bincount(B.ub[mu], weights=B.uv[mu], minlength=nb)
    ds = np.bincount(B.db[md], weights=B.dv[md], minlength=nb)
    fu = (us > 0) & ((mv == 0) | (us >= mv)); fd = (ds > 0) & ((mv == 0) | (ds >= mv))
    return fu, fd


def abs_signals(T, B: Bars, thr: np.ndarray, mv: int, ex: str) -> list[dict]:
    fu, fd = abs_flags(B, thr, mv)
    ok = B.dec >= 0
    out = []
    w = np.zeros(B.n, bool); w[ok] = in_win(T.day, T.t[B.dec[ok]])
    for j in np.flatnonzero(w & (fu ^ fd)):
        i = B.dec[j]; ref = T.p[i]
        c = cand(i, -1, ex, stop_px=B.h[j], ref=ref) if fu[j] else cand(i, 1, ex, stop_px=B.l[j], ref=ref)
        if c:
            out.append(c)
    return out


# --------------------------------------------------------------------------------------------- Bubbles (aggregierte Marktorders)
def bubbles(T) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Aufeinanderfolgende Trades mit gleichem Zeitstempel und gleicher Aggressorseite = eine Marktorder (ATAS Big Trades)."""
    if T.n == 0:
        return (np.zeros(0, np.int64),) * 3
    new = np.concatenate(([True], (np.diff(T.t) != 0) | (np.diff(T.s) != 0)))
    st = np.flatnonzero(new); en = np.concatenate((st[1:], [T.n])) - 1
    return en, np.add.reduceat(T.v, st), T.s[st]


def bub_quantiles(T) -> dict:
    d = T.day; en, gv, gs = bubbles(T)
    m = (T.t[en] >= b6.et_ns(d, 9, 30)) & (T.t[en] < b6.et_ns(d, 16, 0)) & (gs != 0)
    if m.sum() < 1000:
        return {}
    return {str(q): float(np.quantile(gv[m], q)) for q in (0.999, 0.9997, 0.9999)}


def bubm_signals(T, en, gv, gs, thr, dist, ex) -> list[dict]:
    m = (gv >= max(20.0, thr)) & (gs != 0) & in_win(T.day, T.t[en])
    return [cand(i, s, ex, dist=dist) for i, s in zip(en[m], gs[m])]


def bubp_signals(T, en, gv, gs, thr, r, ex) -> list[dict]:
    m = (gv >= max(20.0, thr)) & (gs != 0) & in_win(T.day, T.t[en])
    out = []
    for g0, d in zip(en[m], gs[m]):
        g0 = int(g0); d = int(d); P = int(T.p[g0])
        g1 = int(np.searchsorted(T.t, T.t[g0] + 180 * NS, "right"))
        x = d * (T.p[g0 + 1:g1] - P)
        if len(x) < 3:
            continue
        ext = np.maximum.accumulate(np.maximum(x, 0))
        deep = np.flatnonzero(x <= -2 * r); deep_i = deep[0] if len(deep) else len(x)
        ra = np.flatnonzero(ext - x >= r)
        if not len(ra) or ra[0] >= deep_i:
            continue
        a = ra[0]; y = x[a:]; rmin = np.minimum.accumulate(y)
        rb = np.flatnonzero(y - rmin >= 2)
        if not len(rb) or a + rb[0] >= deep_i:
            continue
        b = a + rb[0]; i = g0 + 1 + b
        c = cand(i, d, ex, stop_px=P + d * int(rmin[rb[0]]), ref=T.p[i])
        if c:
            out.append(c)
    return out


# --------------------------------------------------------------------------------------------- Ausbruch mit Delta
def brk_signals(T, B: Bars, N: int, k: float, ex: str) -> list[dict]:
    out = []
    if B.n < 60:
        return out
    rng = (B.h - B.l).astype(float); ad = np.abs(B.delta).astype(float)
    cr = np.concatenate(([0.0], np.cumsum(rng))); cd = np.concatenate(([0.0], np.cumsum(ad)))
    ok = B.dec >= 0; w = np.zeros(B.n, bool); w[ok] = in_win(T.day, T.t[B.dec[ok]])
    for j in np.flatnonzero(w):
        if j < max(N, 50):
            continue
        H = int(B.h[j - N:j].max()); L = int(B.l[j - N:j].min())
        rm = (cr[j] - cr[j - 50]) / 50.0; dm = (cd[j] - cd[j - 50]) / 50.0
        if H - L > 3 * rm or dm <= 0:
            continue
        i = B.dec[j]; ref = T.p[i]
        if B.c[j] > H and B.delta[j] >= k * dm:
            c = cand(i, 1, ex, stop_px=L, ref=ref)
        elif B.c[j] < L and B.delta[j] <= -k * dm:
            c = cand(i, -1, ex, stop_px=H, ref=ref)
        else:
            c = None
        if c:
            out.append(c)
    return out


# --------------------------------------------------------------------------------------------- Volumenprofile
def dense_profile(p: np.ndarray, v: np.ndarray) -> tuple[int, np.ndarray]:
    lo = int(p.min()); return lo, np.bincount(p - lo, weights=v.astype(np.float64))


def va_of(lo: int, dense: np.ndarray) -> dict:
    import profile1d
    nz = np.flatnonzero(dense > 0)
    return profile1d.value_area(lo + nz, dense[nz])


def lvn_sets(T, s0: int, x: float) -> tuple[np.ndarray, list[set]]:
    """5-Minuten-Profile der Sitzung: LVN = Preis strikt im Profilbereich (Spanne >= 8 Ticks) mit Volumen <= x * Profil-Maximum."""
    ids = time_ids(T, s0, 5)
    st = np.concatenate(([0], np.flatnonzero(np.diff(ids)) + 1)) if T.n else np.zeros(0, np.int64)
    en = np.concatenate((st[1:], [T.n]))
    out = []
    for a, b in zip(st, en):
        p = T.p[a:b]
        lo, hi = int(p.min()), int(p.max())
        if hi - lo < 8:
            out.append(set()); continue
        _, d = dense_profile(p, T.v[a:b])
        inner = np.arange(1, hi - lo)
        sel = inner[d[inner] <= x * d.max()]
        out.append(set((lo + sel).tolist()))
    return ids[st] if T.n else np.zeros(0, np.int64), out


def touch_static(T, level: int, w: np.ndarray, arm: int = 8):
    """Erste Beruehrung eines festen Niveaus im Fenster, nachdem der Preis >= arm Ticks entfernt war. -> (Index, Anlaufseite)"""
    idx = np.flatnonzero(w)
    if not len(idx):
        return None
    d = T.p[idx] - level
    a = np.flatnonzero(np.abs(d) >= arm)
    if not len(a):
        return None
    ap = int(np.sign(d[a[0]]))
    t = np.flatnonzero(d[a[0]:] * ap <= 0)
    return (int(idx[a[0] + t[0]]), ap) if len(t) else None


def touches_lvn(T, s0: int, x: float, N: int, w: np.ndarray, arm: int = 8) -> list[tuple]:
    seg_ids, sets = lvn_sets(T, s0, x)
    ids = time_ids(T, s0, 5)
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


def level_modes(T, B1: Bars, abs1: tuple, touch: tuple, mode: str, s: int, ex: str, break_ticks: int, break_s: int) -> dict | None:
    """touch = (Index, Anlaufseite ap, nahe Kante, ferne Kante). Fade-Seite = ap (von oben -> Long)."""
    i, f, near, far = touch
    if mode == "FADE":
        return cand(i, f, ex, stop_px=far, stop_ticks=s, ref=T.p[i])
    if mode == "FADE_DELTA":
        j = int(B1.bar_of[i])
        if B1.dec[j] < 0 or not f * (int(B1.c[j]) - near) > 0 or not f * int(B1.delta[j]) > 0:
            return None
        k = int(B1.dec[j])
        return cand(k, f, ex, stop_px=far, stop_ticks=s, ref=T.p[k]) if in_win(T.day, T.t[k:k + 1])[0] else None
    if mode == "FADE_ABS":
        fu, fd = abs1
        j0 = int(B1.bar_of[i]); t_lim = T.t[i] + 180 * NS
        for j in range(j0, B1.n):
            k = int(B1.dec[j])
            if k < 0 or T.t[k] > t_lim:
                break
            lo_z, hi_z = min(near, far), max(near, far)
            if B1.h[j] < lo_z or B1.l[j] > hi_z:
                continue
            if (f > 0 and fd[j] and not fu[j]) or (f < 0 and fu[j] and not fd[j]):
                return cand(k, f, ex, stop_px=far, stop_ticks=s, ref=T.p[k]) if in_win(T.day, T.t[k:k + 1])[0] else None
        return None
    if mode == "BREAK":
        b = int(np.searchsorted(T.t, T.t[i] + break_s * NS, "right"))
        y = f * (T.p[i:b] - far); z = f * (T.p[i:b] - near)
        thr = np.flatnonzero(y <= -break_ticks); rej = np.flatnonzero(z >= 8)
        if not len(thr) or (len(rej) and rej[0] < thr[0]):
            return None
        k = i + int(thr[0])
        return cand(k, -f, ex, stop_px=near, stop_ticks=s, ref=T.p[k]) if in_win(T.day, T.t[k:k + 1])[0] else None
    raise ValueError(mode)


# --------------------------------------------------------------------------------------------- HVN (FuturesFlow HVN Profile, Nachbau nach IL-Spezifikation)
def hvn_zones(lo: int, raw: np.ndarray, present: np.ndarray, thr_pct: float, drop_pct: float = HVN_DROP,
              minw: int = HVN_MINW, gap: int = HVN_GAP) -> list[tuple]:
    """Ein abgeschlossenes Profil (dichte Preisachse ab lo, present = Preis gehandelt). SmoothingPasses = 0. -> [(bot, top, poc)]"""
    pr = np.flatnonzero(present)
    if not len(pr):
        return []
    v = np.where(present, raw, 0.0)
    poc = int(pr[np.argmax(raw[pr])])
    thr = raw[pr].max() * thr_pct / 100.0
    n = len(raw); peaks = []
    for k in pr:
        up_ok = (raw[k + 1] <= raw[k]) if k + 1 < n and present[k + 1] else True
        dn_ok = (raw[k - 1] <= raw[k]) if k - 1 >= 0 and present[k - 1] else True
        if raw[k] >= thr and up_ok and dn_ok:
            peaks.append(int(k))
    if poc not in peaks:
        peaks.append(poc)
    cl = []
    for pk in peaks:
        drop = v[pk] * drop_pct / 100.0
        a = pk
        while a - 1 >= 0 and present[a - 1] and v[a - 1] >= drop:
            a -= 1
        b = pk
        while b + 1 < n and present[b + 1] and v[b + 1] >= drop:
            b += 1
        wdt = b - a + 1
        if wdt < minw:
            dfc = minw - wdt; ph = dfc // 2; b += ph; a -= dfc - ph
        cl.append([a, b, pk == poc])
    cl.sort(key=lambda z: z[0])
    out = []; cur = cl[0]
    for nx in cl[1:]:
        if nx[0] <= cur[1] + gap:
            cur = [min(cur[0], nx[0]), max(cur[1], nx[1]), cur[2] or nx[2]]
        else:
            out.append(cur); cur = nx
    out.append(cur)
    return [(lo + a, lo + b, bool(pc)) for a, b, pc in out]


class HvnState:
    """Offene Perioden je Zeitrahmen (ueber Tagesgrenzen) und noch unberuehrte Zonen (je Schwelle)."""

    def __init__(self):
        self.open = {tf: None for tf in HVN_TF}        # tf -> (key, {price: vol})
        self.zones = {(tf, th): [] for tf in HVN_TF for th in (60, 70, 80)}   # [armed_ts, bot, top, day_idx]

    def _close(self, tf: int, key: int, prof: dict, day_idx: int) -> None:
        if not prof:
            return
        ps = np.array(sorted(prof)); lo = int(ps[0])
        raw = np.zeros(int(ps[-1]) - lo + 1); present = np.zeros(len(raw), bool)
        raw[ps - lo] = [prof[q] for q in ps]; present[ps - lo] = True
        armed = (key + 1) * tf * MIN_NS + HVN_GRACE_MIN * MIN_NS
        for th in (60, 70, 80):
            for bot, top, _ in hvn_zones(lo, raw, present, th):
                self.zones[(tf, th)].append([armed, bot, top, day_idx])

    def feed_day(self, T, day_idx: int) -> dict:
        """Verarbeitet die Ticks des Tages: schliesst Perioden, ermittelt Beruehrungen. -> {(tf, th): [(i, ap, near, far)]}"""
        res = {key: [] for key in self.zones}
        if T.n == 0:
            return res
        events = []          # (ts_armed, tf) Perioden, die heute schliessen, werden heute armiert
        mins = T.t // MIN_NS
        for tf in HVN_TF:
            keys = (mins // tf).astype(np.int64)
            st = np.concatenate(([0], np.flatnonzero(np.diff(keys)) + 1)); en = np.concatenate((st[1:], [T.n]))
            for a, b in zip(st, en):
                k = int(keys[a])
                if self.open[tf] is not None and self.open[tf][0] != k:
                    self._close(tf, *self.open[tf], day_idx); self.open[tf] = None
                if self.open[tf] is None:
                    self.open[tf] = (k, {})
                prof = self.open[tf][1]
                pp, inv = np.unique(T.p[a:b], return_inverse=True)
                vv = np.bincount(inv, weights=T.v[a:b].astype(np.float64))
                for q, x in zip(pp.tolist(), vv.tolist()):
                    prof[q] = prof.get(q, 0.0) + x
        w = in_win(T.day, T.t)
        for key, zs in self.zones.items():
            keep = []
            for z in zs:
                armed, bot, top, di = z
                if day_idx - di > HVN_KEEP_DAYS:
                    continue
                s = int(np.searchsorted(T.t, armed, "left"))
                if s >= T.n:
                    keep.append(z); continue
                inside = (T.p[s:] >= bot) & (T.p[s:] <= top)
                h = np.flatnonzero(inside)
                if not len(h):
                    keep.append(z); continue
                i = s + int(h[0])                               # Zone gilt als beruehrt (verbraucht), wie im Indikator
                if i == 0:
                    continue
                prev = int(T.p[i - 1])                           # Preis stand schon in der Zone -> verbraucht, kein Signal
                if bot <= prev <= top or not w[i]:
                    continue
                ap = 1 if prev > top else -1
                near, far = (top, bot) if ap > 0 else (bot, top)
                res[key].append((i, ap, near, far))
            self.zones[key] = keep
        return res


# --------------------------------------------------------------------------------------------- Kontext ueber Tage
class Hist14:
    def __init__(self):
        self.bubq = []                 # letzte WARM Tages-Quantile
        self.carry = {bt: None for bt in BAR_TYPES}
        self.pd = None                 # (Tag, VA-dict) des Vortages (RTH)
        self.week = {}                 # ISO-Woche -> {Preis: Vol} (RTH)
        self.pw = None                 # (Woche, VA-dict) der letzten abgeschlossenen Woche
        self.hvn = HvnState()
        self.k = 0

    def ctx(self, day: str) -> dict:
        c = {}
        if len(self.bubq) >= WARM:
            for q in ("0.999", "0.9997", "0.9999"):
                vals = [u[q] for u in self.bubq[-WARM:] if q in u]
                if len(vals) == WARM:
                    c["bq" + q] = float(np.mean(vals))
        if self.pd and self.pd[0] == s7.prev_trading_day(day):
            c["pd"] = self.pd[1]
        wk = date.fromisoformat(day).isocalendar()[:2]
        prev = [w for w in self.week if w < wk]
        if prev:
            pwk = max(prev)
            if self.pw is None or self.pw[0] != pwk:
                prof = self.week[pwk]
                ps = np.array(sorted(prof)); lo = int(ps[0]); dense = np.zeros(int(ps[-1]) - lo + 1)
                dense[ps - lo] = [prof[q] for q in ps]
                self.pw = (pwk, va_of(lo, dense))
            c["pw"] = self.pw[1]
        return c

    def update(self, T, bars: dict, upd: dict) -> None:
        if upd.get("bq"):
            self.bubq.append(upd["bq"]); self.bubq = self.bubq[-WARM:]
        for bt, B in bars.items():
            prev = self.carry[bt]
            cn, cs, css = B.cn, B.cs, B.css
            if prev is not None:
                cn = np.concatenate((prev[0], cn)); cs = np.concatenate((prev[1], cs)); css = np.concatenate((prev[2], css))
            self.carry[bt] = (cn[-200:], cs[-200:], css[-200:])
        if upd.get("rth"):
            self.pd = (T.day, upd["rth"]["va"])
            wk = date.fromisoformat(T.day).isocalendar()[:2]
            acc = self.week.setdefault(wk, {})
            for q, x in upd["rth"]["prof"].items():
                acc[q] = acc.get(q, 0.0) + x
            for w in [w for w in self.week if w < wk][:-1]:
                del self.week[w]


def rth_update(T) -> dict:
    d = T.day; m = (T.t >= b6.et_ns(d, 9, 30)) & (T.t < b6.et_ns(d, 16, 0))
    u = {"bq": bub_quantiles(T)}
    if m.sum() >= 1000:
        lo, dense = dense_profile(T.p[m], T.v[m])
        nz = np.flatnonzero(dense > 0)
        u["rth"] = {"va": va_of(lo, dense), "prof": dict(zip((lo + nz).tolist(), dense[nz].tolist()))}
    return u


# --------------------------------------------------------------------------------------------- Kandidaten aller Konfigurationen
def all_candidates(T, bars: dict, hist: Hist14, hvn_touch: dict, only: set | None = None) -> dict:
    d = T.day; s0 = bars1m.session_start_ns(d); ctx = hist.ctx(d)
    want = (lambda cid: True) if only is None else (lambda cid: cid in only)
    C = {}
    thr_cache = {}

    def thr(bt, L, k):
        key = (bt, L, k)
        if key not in thr_cache:
            B = bars[bt]; thr_cache[key] = roll_thr(B.cn, B.cs, B.css, hist.carry[bt], L, k)
        return thr_cache[key]

    for bt, L, k, mv, ex in ABS_GRID:
        cid = f"ABS|{bt}|{L}|{k}|{mv}|{ex}"
        if want(cid):
            C[cid] = abs_signals(T, bars[bt], thr(bt, L, k), mv, ex)
    en, gv, gs = bubbles(T)
    for q, dist, ex in BUBM_GRID:
        cid = f"BUBM|{q}|{dist}|{ex}"
        if want(cid):
            C[cid] = bubm_signals(T, en, gv, gs, ctx["bq" + str(q)], dist, ex) if "bq" + str(q) in ctx else []
    for q, r, ex in BUBP_GRID:
        cid = f"BUBP|{q}|{r}|{ex}"
        if want(cid):
            C[cid] = bubp_signals(T, en, gv, gs, ctx["bq" + str(q)], r, ex) if "bq" + str(q) in ctx else []
    for bt, N, k, ex in BRK_GRID:
        cid = f"BRK|{bt}|{N}|{k}|{ex}"
        if want(cid):
            C[cid] = brk_signals(T, bars[bt], N, k, ex)
    B1 = bars["T1"]; abs1 = abs_flags(B1, thr("T1", 100, 2.0), 0)
    w = in_win(d, T.t)
    lvl_t = {}
    for ls in LVL_SETS:
        tl = []
        if ls in ("PDVA", "PDPOC") and "pd" in ctx or ls in ("PWVA", "PWPOC") and "pw" in ctx:
            va = ctx["pd"] if ls.startswith("PD") else ctx["pw"]
            for lv in ((va["vah"], va["val"]) if ls.endswith("VA") else (va["poc"],)):
                t = touch_static(T, int(lv), w)
                if t:
                    tl.append((t[0], t[1], int(lv), int(lv)))
        elif ls.startswith("LVN"):
            x = int(ls[3:5]) / 100.0; N = int(ls.split("_")[1])
            if any(want(f"LVL|{ls}|{m}|{s}|{ex}") for m in MODES for s in (6, 12) for ex in ("R1", "R2", "T15")):
                tl = touches_lvn(T, s0, x, N, w)
        lvl_t[ls] = sorted(tl)
    for ls, m, s, ex in LVL_GRID:
        cid = f"LVL|{ls}|{m}|{s}|{ex}"
        if want(cid):
            C[cid] = [c for c in (level_modes(T, B1, abs1, t, m, s, ex, 4, 300) for t in lvl_t[ls]) if c]
    for tf, th, m, s, ex in HVN_GRID:
        cid = f"HVN|{tf}|{th}|{m}|{s}|{ex}"
        if want(cid):
            C[cid] = [c for c in (level_modes(T, B1, abs1, t, m, s, ex, 2, 900) for t in hvn_touch[(tf, th)]) if c]
    return {k: sorted([c for c in v if c], key=lambda c: c["i"]) for k, v in C.items()}


# --------------------------------------------------------------------------------------------- Ausfuehrung
def _signal(c: dict, tag: str):
    import tickengine as te
    kind, r, hold = EXITS[c["ex"]]
    if "sp" in c:
        stop = te.StopSpec("STRUCTURAL_ABSOLUTE", price=c["sp"], ticks=c["st"])
    else:
        stop = te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=int(c["dist"]))
    tgt = te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=r) if kind == "R" else te.TargetSpec()
    return te.Signal(c["side"], stop, tgt, contracts=1, max_hold_ms=hold * 1000, tag=tag)


def execute(T, cands: list[dict], slip: int, tv: float, fee: float, flat: int, tag: str = "S14") -> list[dict]:
    import fastexec as fx
    import tickengine as te
    from risk import RiskManager
    if not cands or T.n == 0:
        return []
    sigs = [(c["i"], _signal(c, tag)) for c in cands]
    cfg = te.EngineConfig(scale=4, tick_value=tv, fees_per_side=fee, slippage_ticks=slip, latency_ms=LAT_MS, min_contracts=1,
                          max_contracts=1, flat_ts=int(flat))
    m = 32
    while True:
        trs = fx.run_signals(T.day, T.p, T.t, sigs[:m], RiskManager(s12._RISK, tv), cfg, tag)
        if len(trs) >= MAX_TRADES or m >= len(sigs):
            break
        m *= 4
    by_i = {}
    for c in cands:
        by_i.setdefault(c["i"], c)
    out = []
    for x in trs[:MAX_TRADES]:
        c = by_i[x.signal_idx]
        out.append({"T": int(x.signal_ts), "i": int(x.signal_idx), "side": int(x.side), "entry_ts": int(x.entry_ts),
                    "exit_ts": int(x.exit_ts), "fill": int(x.entry_px), "px": int(x.exit_px), "reason": x.reason,
                    "gross": int(x.gross_ticks), "net": float(x.net_usd), "fees": float(x.fees_usd),
                    "dist": max(1, abs(int(x.entry_px) - int(x.stop_initial))), "ex": c["ex"]})
    return out


def controls(T, cid: str, trades: list[dict], tv: float, fee: float, flat: int) -> dict:
    """Zufallsrichtung (gleicher Entscheidungstrade, fester Stopabstand = tatsaechlicher) und kausales Timing-Placebo (+60..1800 s)."""
    dirn, tim = {}, {}
    h = sum(ord(ch) for ch in cid) % 100000
    for seed in SEEDS:
        rng = np.random.default_rng([seed, int(T.day.replace("-", "")), h])
        sd = st = 0.0
        for tr in trades:
            c = {"i": tr["i"], "side": int(rng.choice((-1, 1))), "ex": tr["ex"], "dist": tr["dist"]}
            r = execute(T, [c], 1, tv, fee, flat, "DIR"); sd += r[0]["net"] if r else 0.0
            T2 = tr["T"] + int(rng.integers(60, 1801)) * NS
            if T2 < flat:
                c2 = {"i": T.before(T2 + 1), "side": tr["side"], "ex": tr["ex"], "dist": tr["dist"]}
                r2 = execute(T, [c2], 1, tv, fee, flat, "TIME"); st += r2[0]["net"] if r2 else 0.0
        dirn[seed] = round(sd, 2); tim[seed] = round(st, 2)
    return {"dir": dirn, "time": tim}


# --------------------------------------------------------------------------------------------- Laeufe
def _load_ticks(g, day: str):
    tb = g.read_day(bars1m.src_path(day), COLS)
    T = s12.Ticks(day, tb.column("timestamp_utc").cast("int64").to_numpy(), tb.column("price_ticks").to_numpy(),
                  tb.column("volume").to_numpy(), tb.column("side").fill_null(0).to_numpy(zero_copy_only=False))
    del tb
    return T


def _chunk_days(k: int, n: int, rng: tuple) -> tuple[list[str], list[str]]:
    all_days = b6.cache_days(DEV[0], DEV[1])
    tr = [d for d in all_days if rng[0] <= d <= rng[1]]
    sz = math.ceil(len(tr) / n); mine = tr[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = all_days.index(mine[0])
    return all_days[max(0, j - WARM):j], mine


def _guard_ok():
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 14 nicht eingefroren oder geaendert: {v}")


def _process(g, days_warm, days, outdir, fn, tag):
    import resource_guard as rgd  # noqa: F401
    hist = Hist14(); allk = days_warm + days
    for k, day in enumerate(allk):
        trade = k >= len(days_warm)
        pth = os.path.join(outdir, f"{day}.pkl")
        g.check(); t0 = time.time()
        T = _load_ticks(g, day)
        s0 = bars1m.session_start_ns(day)
        bars = build_bars(T, s0)
        hvn_touch = hist.hvn.feed_day(T, hist.k)
        if trade and not os.path.exists(pth):
            res = fn(T, bars, hist, hvn_touch)
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
        hist.update(T, bars, rth_update(T)); hist.k += 1
        del T, bars
        if k % 10 == 0:
            print(f"[{tag}] {day} {k + 1}/{len(allk)} {time.time() - t0:.2f}s", flush=True)


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = _chunk_days(a.chunk, a.chunks, DEV)

    def fn(T, bars, hist, hvn_touch):
        flat = b6.flat_ns(T.day); C = all_candidates(T, bars, hist, hvn_touch)
        return {"day": T.day, "n": {cid: len(v) for cid, v in C.items() if v},
                "S1": {cid: execute(T, v, 1, tv, fee, flat) for cid, v in C.items() if v},
                "grid": s12.session_grid(T, bars1m.session_start_ns(T.day), flat), "s0": int(bars1m.session_start_ns(T.day))}
    with rgd.ResearchGuard(f"study14-{a.chunk}", f"GENESIS Studie 14 Phase 1 Teil {a.chunk + 1}/{a.chunks}") as g:
        _process(g, warm, days, out, fn, f"run{a.chunk}")
    print("RUN_DONE", flush=True)
    return 0


def _load(out: str, sub: str) -> list[dict]:
    d = os.path.join(out, sub)
    res = []
    for f in sorted(os.listdir(d)):
        if f.endswith(".pkl"):
            with open(os.path.join(d, f), "rb") as fh:
                res.append(pickle.load(fh))
    return res


def per_config(days: list[dict], key: str = "S1") -> dict:
    acc = defaultdict(list)
    for d in days:
        for cid, trs in d[key].items():
            for t in trs:
                acc[cid].append((d["day"], t))
    return acc


def cmd_select(a) -> int:
    days = _load(a.out, "days")
    A = [d for d in days if DEV_A[0] <= d["day"] <= DEV_A[1]]
    acc = per_config(A)
    sel, table = {}, {}
    for cid in config_ids():
        m = b6.metrics([t for _, t in acc.get(cid, [])])
        table[cid] = m
    for fam in FAMILIES:
        ok = [(m.get("net", 0), cid) for cid, m in table.items() if family(cid) == fam and m.get("trades", 0) >= 150
              and (m.get("pf") or 0) >= 1.10]
        sel[fam] = max(ok)[1] if ok else None
    res = {"rule": "je Familie hoechstes S1-Netto auf DEV-A unter trades>=150 und PF>=1.10", "devA": DEV_A, "days": len(A),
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
    warm, days = _chunk_days(a.chunk, a.chunks, DEV_B)

    def fn(T, bars, hist, hvn_touch):
        flat = b6.flat_ns(T.day); C = all_candidates(T, bars, hist, hvn_touch, only=sel)
        res = {"day": T.day, "S1": {}, "S2": {}, "CTRL": {}}
        for cid in sel:
            v = C.get(cid, [])
            res["S1"][cid] = execute(T, v, 1, tv, fee, flat); res["S2"][cid] = execute(T, v, 2, tv, fee, flat)
            res["CTRL"][cid] = controls(T, cid, res["S1"][cid], tv, fee, flat)
        return res
    with rgd.ResearchGuard(f"study14c-{a.chunk}", f"GENESIS Studie 14 Phase 2 Teil {a.chunk + 1}/{a.chunks}") as g:
        _process(g, warm, days, out, fn, f"conf{a.chunk}")
    print("CONFIRM_DONE", flush=True)
    return 0


def spearman(x, y) -> float:
    if len(x) < 3:
        return float("nan")
    rx = np.argsort(np.argsort(x)); ry = np.argsort(np.argsort(y))
    return float(np.corrcoef(rx, ry)[0, 1])


def cmd_report(a) -> int:
    import pulse_p1 as p1
    import research_register as rr
    tv, fee = b6._cost()
    with open(os.path.join(a.out, "selected.json"), encoding="utf-8") as fh:
        selj = json.load(fh)
    days = _load(a.out, "days")
    A = [d for d in days if DEV_A[0] <= d["day"] <= DEV_A[1]]; Bd = [d for d in days if DEV_B[0] <= d["day"] <= DEV_B[1]]
    accA, accB = per_config(A), per_config(Bd)
    ids = config_ids()
    mA = {c: b6.metrics([t for _, t in accA.get(c, [])]) for c in ids}
    mB = {c: b6.metrics([t for _, t in accB.get(c, [])]) for c in ids}
    diag = {}
    for fam in FAMILIES:
        cs = [c for c in ids if family(c) == fam]
        both = [c for c in cs if mA[c].get("trades", 0) >= 50 and mB[c].get("trades", 0) >= 50]
        top = sorted(cs, key=lambda c: mA[c].get("net", -1e18) if mA[c].get("trades", 0) >= 150 else -1e18, reverse=True)[:10]
        diag[fam] = {"configs": len(cs), "spearmanNetAvsB": round(spearman([mA[c]["net"] for c in both], [mB[c]["net"] for c in both]), 3),
                     "nBoth": len(both),
                     "top10A": [{"cid": c, "A": {k: mA[c].get(k) for k in ("trades", "pf", "net")},
                                 "B": {k: mB[c].get(k) for k in ("trades", "pf", "net")}} for c in top],
                     "shareBpositiveTop10": round(float(np.mean([(mB[c].get("net") or 0) > 0 for c in top])), 2) if top else None,
                     "bestAnyB_info_only": max(((mB[c].get("net", -1e18), c) for c in cs if mB[c].get("trades", 0) >= 100), default=None)}
    conf = _load(a.out, "confirm") if os.path.isdir(os.path.join(a.out, "confirm")) else []
    grids = np.vstack([d["grid"] for d in Bd]) if Bd else None
    s0_by = {d["day"]: d["s0"] for d in Bd}
    H, pboot, srs = {}, {}, {}
    for fam, cid in selj["selected"].items():
        if not cid:
            H[fam] = {"cid": None, "pass": False, "reason": "keine Konfiguration erfuellt auf DEV-A trades>=150 und PF>=1.10"}
            continue
        r = {"cid": cid, "devA": mA[cid]}
        recs = [(d["day"], t) for d in conf for t in d["S1"][cid]]
        r["S1"] = b6.metrics([t for _, t in recs]); r["S2"] = b6.metrics([t for d in conf for t in d["S2"][cid]])
        dn = np.array([sum(t["net"] for t in d["S1"][cid]) for d in conf], dtype=float)
        r["dayMetrics"] = p1.day_metrics(dn) if len(dn) else {}
        r["byYear"] = {y: b6.metrics([t for dd, t in recs if dd[:4] == y]) for y in ("2023", "2024")}
        r["bySide"] = {s: b6.metrics([t for _, t in recs if t["side"] == sv]) for s, sv in (("long", 1), ("short", -1))}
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
                        "timeMeanNet": round(float(np.mean(list(ct.values()))), 2) if ct else None}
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
        r["beta"] = {"excessNet": round(ex_tot, 2), "trades": nb, "pBoot": round(float(p1.block_boot_p(ex_day)), 4) if nb else float("nan")}
        sh = np.array([t["net"] for _, t in recs if t["side"] < 0])
        r["symmetry"] = {"shortTrades": int(len(sh)), "shortNet": round(float(sh.sum()), 2), "pShortNegative": round(s7.side_negative_p(sh), 4)}
        pboot[fam] = p1.block_boot_p(dn) if r["S1"].get("trades", 0) else float("nan")
        sd = dn.std(ddof=1) if len(dn) > 1 else 0
        srs[fam] = float(dn.mean() / sd) if sd > 0 else float("nan"); r["_dn"] = dn
        H[fam] = r
    hp = p1.holm(pboot) if pboot else {}
    log = rr._read_log(rr.LOG)
    n_logged = len({(x["strategy"], x["configId"]) for x in log if not x["strategy"].startswith("STUDY14/")})
    n_known = n_logged + len(ids); n_cons = n_known + 12 + 18
    for fam, r in H.items():
        if not r.get("cid"):
            continue
        s1 = r["S1"]; neg = sum(1 for y in r["byYear"].values() if y.get("trades", 0) and y.get("net", 0) < 0); sy = r["symmetry"]
        ph = hp.get(fam, float("nan"))
        gate = {"trades>=100": s1.get("trades", 0) >= 100, "pf>=1.10": (s1.get("pf") or 0) >= 1.10,
                "expectancy>0": (s1.get("expectancy") or 0) > 0, "netS2>0": (r["S2"].get("net") or 0) > 0,
                "pDir<0.10": r["control"]["pDir"] < 0.10, "pTime<0.10(kausal)": r["control"]["pTime"] < 0.10,
                "holm<=0.20": not math.isnan(ph) and ph <= 0.20, "kill:keinNegJahr": neg == 0,
                "beta:excess>0&p<0.10": r["beta"]["excessNet"] > 0 and not math.isnan(r["beta"]["pBoot"]) and r["beta"]["pBoot"] < 0.10,
                "symmetry:shortNotSigNeg": math.isnan(sy["pShortNegative"]) or not (sy["shortNet"] < 0 and sy["pShortNegative"] < 0.10)}
        r.update({"gate": gate, "pass": all(gate.values()), "pBoot": round(float(pboot[fam]), 4), "pHolm": round(float(ph), 4),
                  "daySharpe": round(srs[fam], 4) if not math.isnan(srs[fam]) else None,
                  "dsr": {str(N): round(b6.deflated_sharpe(r["_dn"], [v for v in srs.values() if not math.isnan(v)], N), 4)
                          for N in (n_known, n_cons)} if len(r["_dn"]) > 2 else {}})
    rep = {"study": "GENESIS Studie 14 (Orderflow-Scalping, Einstellungs-Suche)", "protocol": "docs/genesis/STUDY14_PROTOKOLL.md",
           "devA": DEV_A, "devB": DEV_B, "daysA": len(A), "daysB": len(Bd), "nConfigs": len(ids),
           "C_RT_ticks_S1": round(2 + 2 * fee / tv, 3), "selection": selj, "families": {f: {k: v for k, v in r.items() if not k.startswith("_")}
                                                                                         for f, r in H.items()},
           "overfitDiagnostics": diag, "multipleTesting": {"configs": len(ids), "loggedBefore": n_logged, "NKnown": n_known, "NConservative": n_cons},
           "survivors": [f for f, r in H.items() if r.get("pass")]}
    with open(os.path.join(a.out, "study14_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"], "selected": selj["selected"]}, indent=1, default=float))
    if a.log:
        prm = {"protocol": "STUDY14_PROTOKOLL.md", "engine": "fastexec tickgenau, Markt, Latenz 100 ms", "grid": len(ids),
               "selection": "DEV-A", "gate": "DEV-B"}
        recs = [(f"STUDY14/{fam}", r.get("cid") or "none", prm, DEV[0], DEV[1], "development",
                 {"trades": r.get("S1", {}).get("trades", 0), "net": r.get("S1", {}).get("net"), "pf": r.get("S1", {}).get("pf"),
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
