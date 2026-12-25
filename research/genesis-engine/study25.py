"""GENESIS Studie 25 - strenge Multi-Chart-Abfolge (Nutzer-These 2026-12-25):
Retest einer POI-Zone von aussen -> Heavy Absorption genau in dieser Zone (4RxV, Gegenseite im Docht, Delta-Erholung)
-> Aggression (Delta >= Quantil, Bruch der Absorptionskerze) -> Markt am Kerzenschluss + 100 ms.
Chartansichten gleichzeitig aus demselben Tickstrom: 4RxV (Scale 4), 1 min (Bubbles), 5 min (SuperTrend 14/1,7),
HVN-Perioden 15/30/60 min. Positionsmanager v2 (Kopie von study23.manage mit drei dokumentierten Aenderungen).

Protokoll (vorab registriert, eingefroren vor dem Lauf): docs/genesis/STUDY25_PROTOKOLL.md
  python -I study25.py probe  --start YYYY-MM-DD --end YYYY-MM-DD   (nur Anzahlen, keine Ergebnisse)
  python -I study25.py run    --range dev|rob --chunk K --chunks N
  python -I study25.py report [--log]
Klasse A (Nutzer-These). Keine Orders, nur Forschung.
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
from datetime import date, timedelta

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import rangexv as rx  # noqa: E402
import study12 as s12  # noqa: E402
import study14 as s14  # noqa: E402
import study17 as s17  # noqa: E402
import study23 as s23  # noqa: E402
import xmarket as xm  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
ROB = (("2019-05-06", "2019-12-31", "robustness"), ("2020-01-01", "2020-12-31", "stress"))
OUT = os.environ.get("FOB_STUDY25_OUT", "A:/FOB-Data/_state/research/study25")
LOCK_NAME = "STUDY25_PROTOKOLL.lock.json"
INSTR = "MNQ"

LAT_NS = 100_000_000          # Markt 100 ms nach der Entscheidung
SLIP = 1                      # 1 Tick Slippage
SCALE = 4                     # 4RxV: 1-Punkt-Raster, R = 16 Ticks
ZONE_PAD = 4                  # Level-Zone = Level +- 4 Ticks
OUT_D = 8                     # "von aussen": Kerze ganz >= 8 Ticks jenseits der Zone
REARM_D = 40                  # Level-Zonen erst nach >= 40 Ticks Abstand wieder scharf
ABS_WIN = 3                   # Absorption in Kerze j, j+1 oder j+2
AGG_WIN = 3                   # Aggression in a+1 .. a+3
ABS_TOL = 4                   # Absorptionszelle in [unten - 4, oben + 4]
HA_L, HA_K, HA_VMIN = 100, 3.0, 100
RECOVERY = 0.5                # Delta - MinDelta >= 0,5 * |MinDelta|
INVALID_TICKS = 4             # Absorptionstief um >= 4 Ticks gebrochen -> ungueltig
Q_N, Q_MIN = 100, 20          # Quantile ueber die 100 vorherigen 4RxV-Kerzen, mindestens 20
AGG_Q, VOL_Q = 0.80, 0.80
D300 = 300
BUB_Q, BUB_HIST, BUB_MIN_DAYS, BUB_MIN_N = 0.999, 20, 10, 1000
ST_N, ST_MULT = 14, 1.7
D_MIN, D_MAX = 8, 160          # Abstandsprobe (nur Anzahlen, Jan-Mar 2021): Min 71, Median 92, 97 % <= 160 Ticks
BE_R, TARGET_R = 1.0, 2.0
MAX_PER_DAY = 5
PLACEBO = (48, -48)
HVN_TFS = (15, 30, 60)
HVN_TH = 70
HVN_GRACE_MIN = 5
FEE_SENS = (0.50, 0.87)
HIST_N = 21

EXITS = ("X1", "X2", "X3")
SESS_SETS = {"ALL": ("ASIA", "LONDON", "NY"), "NY": ("NY",), "LN": ("LONDON", "NY")}
SETS = tuple(SESS_SETS)
BLOCKS = ("ASIA", "LONDON", "NY")
FEATS = ("st5", "dayt", "vol", "bub", "d300")
ZKINDS = ("PD", "ON", "H60", "H30", "H15")          # zugleich Prioritaet bei gleicher Entscheidung
COMBOS = [(e, s) for e in range(len(EXITS)) for s in range(len(SETS))]
DEFAULT = (EXITS.index("X1"), SETS.index("ALL"))
FOLDS = s17.FOLDS
MIN_TRADES_PER_YEAR = 50
N_NULL = 1000


# ---------------------------------------------------------------------------------------------------------------- Hilfen
def first_true(x: np.ndarray) -> int:
    i = np.flatnonzero(x)
    return int(i[0]) if len(i) else -1


def windows(day: str) -> dict:
    """Einstiegsfenster und Flat-Zeiten je Block (ns UTC) sowie Blockgrenzen fuer die Bubble-Quantile."""
    s0 = bars1m.session_start_ns(day); se = b6.session_end_ns(day)
    prevcal = (date.fromisoformat(day) - timedelta(days=1)).isoformat()
    ny_flat = min(b6.et_ns(day, 15, 55), se - 5 * MIN_NS)
    return {
        "s0": int(s0), "se": int(se),
        "entry": {"ASIA": (max(b6.et_ns(prevcal, 19, 0), s0 + 60 * MIN_NS), b6.et_ns(day, 2, 30)),
                  "LONDON": (b6.et_ns(day, 3, 0), b6.et_ns(day, 9, 0)),
                  "NY": (b6.et_ns(day, 9, 35), ny_flat - 25 * MIN_NS)},
        "flat": {"ASIA": b6.et_ns(day, 2, 55), "LONDON": b6.et_ns(day, 9, 25), "NY": ny_flat},
        "range": {"ASIA": (int(s0), b6.et_ns(day, 3, 0)), "LONDON": (b6.et_ns(day, 3, 0), b6.et_ns(day, 9, 30)),
                  "NY": (b6.et_ns(day, 9, 30), b6.et_ns(day, 16, 0))},
    }


def block_of(w: dict, ts: int) -> str | None:
    for b in BLOCKS:
        a, e = w["entry"][b]
        if a <= ts < e:
            return b
    return None


# ------------------------------------------------------------------------------------------------------ 4RxV mit Statistik
class RBars:
    """4RxV-Kerzen einer Tagesdatei: Grid-OHLC wie im Chart, rohe Extreme der eigenen Trades, Volumen, Delta, Min/Max-Delta
    (laufendes Kerzendelta nach jedem Trade), Footprint-Zellen auf dem 1-Punkt-Raster und Heavy-Absorption-Zellen."""

    def __init__(self, T, carry: dict | None = None):
        bars = rx.build_session(T.p, T.v, T.s, T.t, SCALE) if T.n else []
        nb = len(bars); self.n = nb
        self.o = np.array([b.o for b in bars], np.int64); self.h = np.array([b.h for b in bars], np.int64)
        self.l = np.array([b.l for b in bars], np.int64); self.c = np.array([b.c for b in bars], np.int64)
        self.i0 = np.array([b.i0 for b in bars], np.int64)
        self.closed = np.array([b.closed_by != "session_end" for b in bars], bool)
        self.i1 = (np.concatenate((self.i0[1:], [T.n])) - 1) if nb else np.zeros(0, np.int64)
        self.dec = np.full(nb, -1, np.int64)
        if nb > 1:
            self.dec[:-1] = self.i0[1:]                     # brechender Trade = erster Trade der Folgekerze
        self.dec[~self.closed] = -1
        self.t0 = T.t[self.i0] if nb else np.zeros(0, np.int64)
        if nb == 0:
            z = np.zeros(0, np.int64)
            self.delta = self.dmin = self.dmax = self.vol = self.rlo = self.rhi = z
            self.thr = np.zeros(0); self.la = self.sa = (z, z, np.zeros(0))
            self.qd = self.qv = np.zeros(0); self.carry_out = carry; return
        sv = np.where(T.s > 0, T.v, np.where(T.s < 0, -T.v, 0)).astype(np.int64)
        cs = np.cumsum(sv); before = np.concatenate(([0], cs))[self.i0]
        bar_of = np.repeat(np.arange(nb), self.i1 - self.i0 + 1)
        run = cs - before[bar_of]
        self.delta = np.add.reduceat(sv, self.i0)
        self.dmin = np.minimum.reduceat(run, self.i0); self.dmax = np.maximum.reduceat(run, self.i0)
        self.vol = np.add.reduceat(T.v.astype(np.int64), self.i0)
        self.rlo = np.minimum.reduceat(T.p, self.i0).astype(np.int64); self.rhi = np.maximum.reduceat(T.p, self.i0).astype(np.int64)
        # Footprint-Zellen (Preis auf 1-Punkt-Raster x Seite), Zellen nach Kerze sortiert
        m = T.s != 0
        q = (T.p[m].astype(np.int64) // SCALE) * SCALE
        if len(q):
            pmin = int(q.min()); W = (int(q.max()) - pmin) // SCALE + 1
            key = (bar_of[m].astype(np.int64) * W + (q - pmin) // SCALE) * 2 + (T.s[m] > 0)
            uk, inv = np.unique(key, return_inverse=True)
            cv = np.bincount(inv, weights=T.v[m].astype(np.float64))
            cb = uk // (2 * W); cp = pmin + ((uk // 2) % W) * SCALE; ca = uk % 2
        else:
            cb = cp = ca = np.zeros(0, np.int64); cv = np.zeros(0)
        cn = np.bincount(cb, minlength=nb).astype(np.float64)
        csum = np.bincount(cb, weights=cv, minlength=nb); css = np.bincount(cb, weights=cv * cv, minlength=nb)
        cy = None if carry is None else (carry["cn"], carry["cs"], carry["css"])
        self.thr = s14.roll_thr(cn, csum, css, cy, HA_L, HA_K)
        top = np.maximum(self.o, self.c); bot = np.minimum(self.o, self.c)
        lim = np.maximum(self.thr, HA_VMIN)
        mla = (ca == 0) & (cp < bot[cb]) & (cv >= lim[cb])          # Bid-Zelle im unteren Docht (Long-Absorption)
        msa = (ca == 1) & (cp > top[cb]) & (cv >= lim[cb])          # Ask-Zelle im oberen Docht (Short-Absorption)
        self.la = (cb[mla], cp[mla], cv[mla]); self.sa = (cb[msa], cp[msa], cv[msa])
        # Quantile ueber die 100 vorherigen Kerzen (mit Uebertrag)
        ad_prev = carry["absd"] if carry else np.zeros(0); v_prev = carry["vol"] if carry else np.zeros(0)
        self.qd = prev_quantile(np.concatenate((ad_prev, np.abs(self.delta).astype(float))), len(ad_prev), AGG_Q)
        self.qv = prev_quantile(np.concatenate((v_prev, self.vol.astype(float))), len(v_prev), VOL_Q)
        # Uebertrag fuer den naechsten Tag: letzte HA_L / Q_N Kerzen
        def tail(prev, cur, n):
            return np.concatenate((prev, cur))[-n:]
        self.carry_out = {"cn": tail(cy[0] if cy else np.zeros(0), cn, HA_L), "cs": tail(cy[1] if cy else np.zeros(0), csum, HA_L),
                          "css": tail(cy[2] if cy else np.zeros(0), css, HA_L),
                          "absd": tail(ad_prev, np.abs(self.delta).astype(float), Q_N), "vol": tail(v_prev, self.vol.astype(float), Q_N)}

    def cells(self, side: int, b: int) -> tuple[np.ndarray, np.ndarray]:
        """Heavy-Absorption-Zellen (Preise, Volumen) der Kerze b fuer Long (+1, Bid im unteren Docht) bzw. Short (-1)."""
        cb, cp, cv = self.la if side > 0 else self.sa
        a, e = np.searchsorted(cb, [b, b + 1])
        return cp[a:e], cv[a:e]

    def ha_bar(self, side: int) -> np.ndarray:
        cb = (self.la if side > 0 else self.sa)[0]
        out = np.zeros(self.n, bool); out[cb] = True
        return out


def prev_quantile(x: np.ndarray, off: int, q: float, n: int = Q_N, nmin: int = Q_MIN) -> np.ndarray:
    """Quantil q (numpy linear) der bis zu n Werte VOR jeder Position ab off (nur Vergangenheit); NaN bei < nmin Werten."""
    out = np.full(len(x) - off, np.nan)
    for j in range(off, len(x)):
        w = x[max(0, j - n):j]
        if len(w) >= nmin:
            out[j - off] = np.quantile(w, q)
    return out


# ------------------------------------------------------------------------------------------------------- weitere Charts
def supertrend(T, s0: int, n: int = ST_N, mult: float = ST_MULT) -> tuple[np.ndarray, np.ndarray]:
    """5-min-SuperTrend (ATR nach Wilder, mit SMA der ersten n TR gestartet; klassische Pine-Variante). -> (Kerzenende ns,
    Richtung +1/-1, 0 = Aufwaermphase). Nur Kerzen mit Trades."""
    if T.n == 0:
        return np.zeros(0, np.int64), np.zeros(0, np.int64)
    key = (T.t - s0) // (5 * MIN_NS)
    st = np.concatenate(([0], np.flatnonzero(np.diff(key)) + 1)); en = np.concatenate((st[1:], [T.n])) - 1
    h = np.maximum.reduceat(T.p, st).astype(float); l = np.minimum.reduceat(T.p, st).astype(float); c = T.p[en].astype(float)
    ends = s0 + (key[st] + 1) * 5 * MIN_NS
    m = len(st); d = np.zeros(m, np.int64)
    tr = np.empty(m); tr[0] = h[0] - l[0]
    if m > 1:
        tr[1:] = np.maximum(h[1:] - l[1:], np.maximum(np.abs(h[1:] - c[:-1]), np.abs(l[1:] - c[:-1])))
    if m < n:
        return ends.astype(np.int64), d
    atr = np.full(m, np.nan); atr[n - 1] = tr[:n].mean()
    for i in range(n, m):
        atr[i] = (atr[i - 1] * (n - 1) + tr[i]) / n
    hl2 = (h + l) / 2
    up = dn = None; trend = 1
    for i in range(n - 1, m):
        u = hl2[i] - mult * atr[i]; w = hl2[i] + mult * atr[i]
        up1 = u if up is None else up; dn1 = w if dn is None else dn          # Pine: nz(up[1], up)
        if up is not None:
            u = max(u, up1) if c[i - 1] > up1 else u
            w = min(w, dn1) if c[i - 1] < dn1 else w
        if trend == -1 and c[i] > dn1:
            trend = 1
        elif trend == 1 and c[i] < up1:
            trend = -1
        up, dn = u, w
        d[i] = trend
    return ends.astype(np.int64), d


def st_at(ends: np.ndarray, dirs: np.ndarray, ts: int) -> int:
    """Richtung der letzten abgeschlossenen 5-min-Kerze (Ende <= ts)."""
    i = int(np.searchsorted(ends, ts, "right")) - 1
    return int(dirs[i]) if i >= 0 else 0


def bubble_day_quantiles(T, w: dict) -> dict:
    """Tages-99,9-%-Quantil der Bubble-Groessen je Block (nur mit >= 1000 Bubbles im Block)."""
    out = {}
    if T.n == 0:
        return out
    en, gv, gs = s14.bubbles(T)
    te = T.t[en]
    for b in BLOCKS:
        a, e = w["range"][b]
        m = (te >= a) & (te < e) & (gs != 0)
        if m.sum() >= BUB_MIN_N:
            out[b] = float(np.quantile(gv[m], BUB_Q))
    return out


def bubble_thresholds(hist: list[dict]) -> dict:
    """Median der Tagesquantile der bis zu 20 vorherigen Tage je Block (mindestens 10 Tage)."""
    out = {}
    for b in BLOCKS:
        xs = [h[b] for h in hist[-BUB_HIST:] if b in h]
        if len(xs) >= BUB_MIN_DAYS:
            out[b] = float(np.median(xs))
    return out


# --------------------------------------------------------------------------------------------------------------- Zonen
def rth_summary(T, day: str) -> dict | None:
    """RTH 09:30-16:00 (inklusive 16:00:00): Hoch, Tief, Schluss, VAH, VAL (70 %)."""
    if T.n == 0:
        return None
    a = int(np.searchsorted(T.t, b6.et_ns(day, 9, 30), "left")); e = int(np.searchsorted(T.t, b6.et_ns(day, 16, 0), "right"))
    if e - a < 100:
        return None
    p = T.p[a:e].astype(np.int64); v = T.v[a:e]
    lo, dense = s14.dense_profile(p, v); va = s14.va_of(lo, dense)
    return {"day": day, "hi": int(p.max()), "lo": int(p.min()), "close": int(p[-1]), "vah": int(va["vah"]), "val": int(va["val"])}


def hvn_period_zones(T, tf: int, th: int = HVN_TH) -> list[tuple]:
    """HVN-Zonen der Perioden (UTC-Epochenminuten // tf) der Tagesdatei: (unten, oben, scharf_ab_ns)."""
    if T.n == 0:
        return []
    keys = (T.t // MIN_NS // tf).astype(np.int64)
    st = np.concatenate(([0], np.flatnonzero(np.diff(keys)) + 1)); en = np.concatenate((st[1:], [T.n]))
    out = []
    for a, e in zip(st.tolist(), en.tolist()):
        p = T.p[a:e].astype(np.int64)
        lo = int(p.min()); raw = np.bincount(p - lo, weights=T.v[a:e].astype(np.float64))
        armed = (int(keys[a]) + 1) * tf * MIN_NS + HVN_GRACE_MIN * MIN_NS
        for bot, top, _ in s14.hvn_zones(lo, raw, raw > 0, th):
            out.append((int(bot), int(top), int(armed)))
    return out


def day_zones(T, day: str, prev: dict | None, w: dict) -> list[tuple]:
    """Echte POI-Zonen: (Art, unten, oben, gueltig_ab_ns, einmalig)."""
    zs = []
    if T.n == 0:
        return zs
    t_start = int(T.t[0])
    if prev is not None:
        for nm in ("hi", "lo", "close", "vah", "val"):
            L = prev[nm]; zs.append(("PD", L - ZONE_PAD, L + ZONE_PAD, t_start, False))
    t930 = b6.et_ns(day, 9, 30); k = int(np.searchsorted(T.t, t930, "left"))
    if k >= 100:
        for L in (int(T.p[:k].max()), int(T.p[:k].min())):
            zs.append(("ON", L - ZONE_PAD, L + ZONE_PAD, t930, False))
    for tf in HVN_TFS:
        for bot, top, armed in hvn_period_zones(T, tf):
            if armed < w["se"]:
                zs.append((f"H{tf}", bot, top, armed, True))
    return zs


def zone_retests(rlo: np.ndarray, rhi: np.ndarray, j0: int, lo: int, hi: int, single: bool) -> list[tuple[int, int]]:
    """Retests von aussen ab Kerze j0: (Kerze j, Seite). Long = von oben angelaufen (Kerze ganz > oben + 8, dann Tief <= oben)."""
    out = []; n = len(rlo); j = j0; need_far = False
    while j < n:
        if need_far:
            q = first_true((rlo[j:] > hi + REARM_D) | (rhi[j:] < lo - REARM_D))
            if q < 0:
                break
            j += q; need_far = False
        q = first_true((rlo[j:] > hi + OUT_D) | (rhi[j:] < lo - OUT_D))
        if q < 0:
            break
        j += q
        if rlo[j] > hi + OUT_D:
            side = 1; h = first_true(rlo[j + 1:] <= hi)
        else:
            side = -1; h = first_true(rhi[j + 1:] >= lo)
        if h < 0:
            break
        j = j + 1 + h; out.append((j, side))
        if single:
            break
        need_far = True; j += 1
    return out


def sequence(B: RBars, j: int, side: int, lo: int, hi: int) -> tuple | None:
    """Strenge Abfolge ab Retest-Kerze j: Absorption a in [j, j+2] genau in der Zone, Aggression g in [a+1, a+3].
    -> (a, g, Zellpreis, Zellvolumen) oder None."""
    a_hit = None
    for a in range(j, min(j + ABS_WIN, B.n)):
        if not B.closed[a]:
            return None
        cp, cv = B.cells(side, a)
        inz = (cp >= lo - ABS_TOL) & (cp <= hi + ABS_TOL)
        if not inz.any():
            continue
        if side > 0:
            rec = B.dmin[a] < 0 and (B.delta[a] - B.dmin[a]) >= RECOVERY * (-B.dmin[a])
            hold = B.c[a] >= lo - ABS_TOL
        else:
            rec = B.dmax[a] > 0 and (B.dmax[a] - B.delta[a]) >= RECOVERY * B.dmax[a]
            hold = B.c[a] <= hi + ABS_TOL
        if rec and hold:
            kk = int(np.argmax(np.where(inz, cv, -1.0)))
            a_hit = (a, int(cp[kk]), float(cv[kk])); break
    if a_hit is None:
        return None
    a = a_hit[0]
    for g in range(a + 1, min(a + 1 + AGG_WIN, B.n)):
        if not B.closed[g]:
            return None
        if side > 0 and B.rlo[g] <= B.rlo[a] - INVALID_TICKS:
            return None
        if side < 0 and B.rhi[g] >= B.rhi[a] + INVALID_TICKS:
            return None
        thr = B.qd[g]
        if not np.isfinite(thr):
            return None
        if side > 0 and B.c[g] > B.h[a] and B.delta[g] >= thr:
            return a, g, a_hit[1], a_hit[2]
        if side < 0 and B.c[g] < B.l[a] and -B.delta[g] >= thr:
            return a, g, a_hit[1], a_hit[2]
    return None


def find_setups(B: RBars, zones: list[tuple], placebo: bool = False) -> dict:
    """Alle Abfolgen fuer die Zonen; gleiche Entscheidung (g, Seite) nur einmal. -> {(g, Seite): Daten}"""
    out = {}
    pri = {k: i for i, k in enumerate(ZKINDS)}
    for kind, lo, hi, t_on, single in zones:
        j0 = int(np.searchsorted(B.t0, t_on, "left"))
        for j, side in zone_retests(B.rlo, B.rhi, j0, lo, hi, single):
            r = sequence(B, j, side, lo, hi)
            if r is None:
                continue
            a, g, cpx, cvol = r
            key = (g, side)
            if key not in out:
                out[key] = {"j": j, "a": a, "g": g, "side": side, "zk": kind, "zlo": lo, "zhi": hi, "cell": (cpx, cvol), "z": 0,
                            "pl": int(placebo)}
            d = out[key]
            d["z"] |= 1 << ZKINDS.index(kind)
            if pri[kind] < pri[d["zk"]]:
                d.update({"zk": kind, "zlo": lo, "zhi": hi, "j": j, "a": a, "cell": (cpx, cvol)})
    return out


# ------------------------------------------------------------------------------------------------- Trailing-Ereignisse
def structure_levels(B: RBars) -> tuple[np.ndarray, np.ndarray]:
    """Je Kerze b: letztes bestaetigtes Swing-Hoch / -Tief (rohe Extreme), bekannt beim Schluss von b (Swing m bestaetigt mit
    Schluss von m+1). NaN, solange keins bekannt."""
    n = B.n; sh = np.full(n, np.nan); sl = np.full(n, np.nan)
    if n < 3:
        return sh, sl
    m = np.arange(1, n - 1)
    is_l = (B.rlo[m] < B.rlo[m - 1]) & (B.rlo[m] < B.rlo[m + 1])
    is_h = (B.rhi[m] > B.rhi[m - 1]) & (B.rhi[m] > B.rhi[m + 1])
    cur_h = cur_l = np.nan
    conf_h = {int(x) + 1: float(B.rhi[x]) for x in m[is_h]}; conf_l = {int(x) + 1: float(B.rlo[x]) for x in m[is_l]}
    for b in range(n):
        if b in conf_h:
            cur_h = conf_h[b]
        if b in conf_l:
            cur_l = conf_l[b]
        sh[b] = cur_h; sl[b] = cur_l
    return sh, sl


def x1_events(B: RBars, side: int, g: int, struct: tuple) -> list[tuple[int, int]]:
    """Gebrochene Struktur ab Kerze g+1: Long schliesst ueber dem letzten bestaetigten Swing-Hoch (vor dieser Kerze bekannt)
    -> Kandidat letztes bestaetigtes Swing-Tief - 1 Tick. Anforderung = brechender Trade der Kerze."""
    sh, sl = struct; out = []
    for b in range(g + 1, B.n):
        if B.dec[b] < 0:
            break
        ref_h, ref_l = sh[b - 1], sl[b - 1]
        if side > 0 and np.isfinite(ref_h) and np.isfinite(ref_l) and B.c[b] > ref_h:
            out.append((int(B.dec[b]), int(ref_l) - 1))
        if side < 0 and np.isfinite(ref_h) and np.isfinite(ref_l) and B.c[b] < ref_l:
            out.append((int(B.dec[b]), int(ref_h) + 1))
    return out


def x2_events(T, B: RBars, side: int, g: int, ha_bar: np.ndarray, h15: list[tuple]) -> list[tuple[int, int]]:
    """Orderflow-Zonen ab Kerze g+1: neue Heavy-Absorption-Kerze in Trade-Richtung (Long: Tief - 1) und neu scharfe HVN-m15-Zone
    ganz jenseits des letzten Preises (Long: unter dem Preis, Unterkante - 1)."""
    out = []
    for b in range(g + 1, B.n):
        if B.dec[b] < 0:
            break
        if ha_bar[b]:
            out.append((int(B.dec[b]), int(B.rlo[b]) - 1 if side > 0 else int(B.rhi[b]) + 1))
    if B.dec[g] >= 0:
        t_dec = int(T.t[B.dec[g]])
        for bot, top, armed in h15:
            if armed <= t_dec:
                continue
            r = int(np.searchsorted(T.t, armed, "left"))
            if r <= 0 or r >= T.n:
                continue
            last = int(T.p[r - 1])
            if side > 0 and top < last:
                out.append((r, bot - 1))
            if side < 0 and bot > last:
                out.append((r, top + 1))
    out.sort()
    return out


# ------------------------------------------------------------------------------------------------- Positionsmanager v2
def stop_fill(t, p, j: int, side: int, stop: int) -> int:
    """v2: Stop sweep-bewusst - schlechtester Preis aus Stop und allen Trades mit demselben Zeitstempel ab j, dann 1 Tick."""
    e = int(np.searchsorted(t, t[j], "right"))
    seg = p[j:e]
    return (min(int(seg.min()), stop) - SLIP) if side > 0 else (max(int(seg.max()), stop) + SLIP)


def manage_v2(t, p, k, side, flat, tv, fee, stop0=None, stop_dist=None, target_r=None, be_r=BE_R, trail_events=None):
    """Wie study23.manage (Latenz 100 ms, 1 Tick Slippage, Stop vor Ziel, Ziel >= 1 Tick durch, Flat = Trade - 1 Tick,
    Aenderungen ab erstem Trade >= Anforderung + 100 ms, Trailing erst nach Break-even, nur Verbesserungen) mit drei
    Aenderungen: (1) Fill jenseits des Stops -> sofortiger Ausstieg am Fill-Trade nach Stopregel; (2) Stop-Fill sweep-bewusst
    (stop_fill); (3) Stop wahlweise als Abstand ab Fill (Kontrolle), Ziel als Vielfaches von R. -> dict oder None."""
    n = len(p)
    f = int(np.searchsorted(t, t[k] + LAT_NS, "left")); f = max(f, k + 1)
    if f >= n:
        return None
    kf = max(int(np.searchsorted(t, flat, "left")), k + 1)
    if kf <= f:
        return None
    fill = int(p[f]) + side * SLIP
    stop = int(stop0) if stop0 is not None else fill - side * int(stop_dist)
    stop_init = stop
    path = [(int(t[f]), int(stop), "Start")]
    if side * (fill - stop) <= 0:                               # v2 (1): sofort ausgestoppt
        px = stop_fill(t, p, f, side, stop); gross = side * (px - fill)
        return {"fill_i": f, "fill": fill, "exit_i": f, "exit": int(px), "reason": "stop_at_fill", "gross": int(gross),
                "net": gross * tv - 2 * fee, "stop0": int(stop_init), "stop_last": int(stop), "R": 0, "target": None, "path": path}
    R = abs(fill - stop)
    target = None if target_r is None else fill + side * int(math.ceil(target_r * R - 1e-9))
    be_trig = None if be_r is None else math.ceil(be_r * R - 1e-9)
    be_stop = fill + side * s23.be_offset(tv, fee); be_done = be_r is None
    ev = list(trail_events or []); ei = 0
    pend = []
    pos = f + 1; mfe = 0
    while pos < n:
        nxt = n
        if pend:
            nxt = min(nxt, pend[0][0])
        while ei < len(ev) and ev[ei][0] < f:
            ei += 1
        if be_done and ei < len(ev):
            ie = int(np.searchsorted(t, t[ev[ei][0]] + LAT_NS, "left")); ie = max(ie, ev[ei][0] + 1)
            nxt = min(nxt, ie) if ie > pos else nxt
        end = min(n, nxt)
        if end <= pos:
            end = pos
        seg = p[pos:end] if end > pos else p[pos:pos]
        hit = {}
        if len(seg):
            ks = np.flatnonzero(seg <= stop) if side > 0 else np.flatnonzero(seg >= stop)
            if len(ks):
                hit["stop"] = int(ks[0])
            if target is not None:
                kt = np.flatnonzero(seg >= target + 1) if side > 0 else np.flatnonzero(seg <= target - 1)
                if len(kt):
                    hit["target"] = int(kt[0])
            if pos <= kf < end:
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
                pend.append((ie, be_stop, "Break-even")); pend.sort()
                mfe = max(mfe, int(side * (p[pos:j + 1] - fill).max()))
                pos = j + 1
                continue
            pj = int(p[j])
            if why == "flat_time":
                px = pj - side * SLIP
            elif why == "stop":
                px = stop_fill(t, p, j, side, stop)               # v2 (2)
            else:
                px = int(target)
            gross = side * (px - fill)
            return {"fill_i": f, "fill": fill, "exit_i": j, "exit": int(px), "reason": why, "gross": int(gross),
                    "net": gross * tv - 2 * fee, "stop0": int(stop_init), "stop_last": int(stop), "R": int(R), "target": target,
                    "path": path}
        if len(seg):
            mfe = max(mfe, int(side * (seg - fill).max()))
        pos = end
        while pend and pend[0][0] <= pos:
            _, ns_, lab = pend.pop(0)
            new = max(stop, ns_) if side > 0 else min(stop, ns_)
            if new != stop and pos < n:
                path.append((int(t[pos]), int(new), lab))
            stop = new
        if be_done:
            while ei < len(ev):
                ie = int(np.searchsorted(t, t[ev[ei][0]] + LAT_NS, "left")); ie = max(ie, ev[ei][0] + 1)
                if ie > pos:
                    break
                cand = ev[ei][1]
                if side * (cand - stop) > 0:
                    stop = cand
                    if pos < n:
                        path.append((int(t[pos]), int(stop), "Trailing"))
                ei += 1
    j = n - 1; px = int(p[j]) - side * SLIP; gross = side * (px - fill)
    return {"fill_i": f, "fill": fill, "exit_i": j, "exit": int(px), "reason": "session_end", "gross": int(gross),
            "net": gross * tv - 2 * fee, "stop0": int(stop_init), "stop_last": int(stop), "R": int(R), "target": target, "path": path}


# -------------------------------------------------------------------------------------------------------- Tageslauf
def day_state(T, day: str, carry: dict | None):
    """Chartansichten und Zustand eines Tages (auch fuer Vorlauftage)."""
    w = windows(day)
    B = RBars(T, carry)
    return w, B


def day_events(T, day: str, prev: dict | None, carry: dict | None, bubq: dict, tv: float, fee: float,
               with_trades: bool = True) -> tuple[dict, dict | None]:
    """Ereignisse eines Tages. prev: RTH-Zusammenfassung des Vortags (bereits auf Kalender/Kontrakt geprueft) oder None.
    -> (Ergebnis, Uebertrag fuer den naechsten Tag)."""
    w, B = day_state(T, day, carry)
    out = {"day": day, "events": [], "counts": defaultdict(int), "nBars": int(B.n)}
    if T.n == 0 or B.n < 3:
        return out, B.carry_out
    zones = day_zones(T, day, prev, w)
    real = find_setups(B, zones)
    plz = [(k, lo + dz, hi + dz, ton, sg) for dz in PLACEBO for (k, lo, hi, ton, sg) in zones]
    plac = {key: d for key, d in find_setups(B, plz, placebo=True).items() if key not in real}
    out["counts"]["zones"] = len(zones)
    ends5, dirs5 = supertrend(T, w["s0"])
    struct = structure_levels(B)
    ha = {1: B.ha_bar(1), -1: B.ha_bar(-1)}
    h15 = [(lo, hi, ton) for (k, lo, hi, ton, sg) in zones if k == "H15"]
    en, gv, gs = s14.bubbles(T)
    day_open = int(T.p[0])
    for key in sorted(list(real) + list(plac), key=lambda x: (x[0], x[1], x in plac)):
        d = real.get(key) or plac[key]
        g, side, a = d["g"], d["side"], d["a"]
        k = int(B.dec[g])
        if k < 0:
            continue
        ts = int(T.t[k]); blk = block_of(w, ts); tag = "_pl" if d["pl"] else ""
        if blk is None:
            out["counts"]["outside_window" + tag] += 1; continue
        stop0 = int(B.rlo[a]) - 1 if side > 0 else int(B.rhi[a]) + 1
        dist = side * (int(T.p[k]) - stop0)
        if dist < D_MIN or dist > D_MAX:
            out["counts"]["stop_range" + tag] += 1; continue
        b_lo, b_hi = np.searchsorted(en, [B.i0[g], B.i1[g] + 1])
        bq = bubq.get(blk)
        ft = {"st5": st_at(ends5, dirs5, ts) == side,
              "dayt": side * (int(T.p[k]) - day_open) > 0,
              "vol": bool(np.isfinite(B.qv[g]) and B.vol[g] >= B.qv[g]),
              "bub": bool(bq is not None and np.any((gs[b_lo:b_hi] == side) & (gv[b_lo:b_hi] >= bq))),
              "d300": side * int(B.delta[g]) >= D300}
        ev = {"g": int(g), "a": int(a), "j": int(d["j"]), "k": k, "ts": ts, "f": int(side), "blk": BLOCKS.index(blk),
              "z": int(d["z"]), "zk": d["zk"], "zlo": int(d["zlo"]), "zhi": int(d["zhi"]), "pl": int(d["pl"]),
              "bits": sum(1 << i for i, nm in enumerate(FEATS) if ft[nm]), "stop0": stop0, "d": int(dist),
              "cell": d["cell"], "thr": float(B.thr[a]), "dq": float(B.qd[g]), "dg": int(B.delta[g]), "vg": int(B.vol[g]),
              "dmin": int(B.dmin[a]), "dmax": int(B.dmax[a]), "da": int(B.delta[a])}
        out["counts"]["placebo" if d["pl"] else "real"] += 1
        if with_trades:
            flat = w["flat"][blk]
            trails = {1: (x1_events(B, side, g, struct), x2_events(T, B, side, g, ha[side], h15)),
                      -1: (x1_events(B, -side, g, struct), x2_events(T, B, -side, g, ha[-side], h15))}
            res, ctl = [], []
            for x in EXITS:
                ix = EXITS.index(x)
                tr = trails[1][ix] if x != "X3" else None
                r = manage_v2(T.t, T.p, k, side, flat, tv, fee, stop0=stop0, target_r=TARGET_R if x == "X3" else None,
                              trail_events=tr)
                res.append(None if r is None else (r["net"], int(T.t[r["fill_i"]]), int(T.t[r["exit_i"]]), r["gross"], r["reason"]))
                if d["pl"]:
                    ctl.append(None); continue
                trc = trails[-1][ix] if x != "X3" else None
                rc = manage_v2(T.t, T.p, k, -side, flat, tv, fee, stop_dist=dist, target_r=TARGET_R if x == "X3" else None,
                               trail_events=trc)
                ctl.append(None if rc is None else (rc["net"], rc["gross"]))
            if any(r is None for r in res):
                out["counts"]["no_fill" + tag] += 1; continue
            ev["res"] = res; ev["ctl"] = ctl
        out["events"].append(ev)
    out["counts"] = dict(out["counts"])
    return out, B.carry_out


# ---------------------------------------------------------------------------------------------------------- Laufsteuerung
def _guard_ok(rng_name: str):
    import research_register as rr
    if rng_name == "dev":
        rr.check_use(DEV[0], DEV[1], "development")
    else:
        for a, b, pur in ROB:
            rr.check_use(a, b, pur)
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"{LOCK_NAME} nicht eingefroren oder geaendert: {v}")


def chunk_days(rng_name: str, k: int, n: int):
    if rng_name == "dev":
        alld = xm.good_days(INSTR, "2019-01-01", DEV[1]); tr = [d for d in alld if DEV[0] <= d <= DEV[1]]
    else:
        alld = xm.good_days(INSTR, "2019-01-01", ROB[1][1]); tr = [d for d in alld if ROB[0][0] <= d <= ROB[1][1]]
    sz = math.ceil(len(tr) / n); mine = tr[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = alld.index(mine[0])
    return alld[max(0, j - HIST_N):j], mine


def prev_ok(prev: dict | None, day: str) -> dict | None:
    """Vortagesprofil nur, wenn es der vorherige Handelstag laut Kalender ist und im selben Kontrakt liegt (fail closed)."""
    import rollguard
    import study7 as s7
    if prev is None or prev["day"] != s7.prev_trading_day(day):
        return None
    return prev if rollguard.same_contract(INSTR, prev["day"], day) else None


def walk(g, days_warm: list[str], days: list[str], fn, tv: float, fee: float, with_trades: bool = True):
    """Tage in Reihenfolge: Vorlauf nur fuer Zustand (Vortagesprofil, Bubble-Historie, Heavy-Absorption-Uebertrag)."""
    prev, carry, bh = None, None, []
    for k, day in enumerate(days_warm + days):
        g.check(); t0 = time.time()
        T = xm.load_ticks(g, INSTR, day)
        w = windows(day)
        if k < len(days_warm):
            carry = RBars(T, carry).carry_out if k == len(days_warm) - 1 else carry
        else:
            res, carry = day_events(T, day, prev_ok(prev, day), carry, bubble_thresholds(bh), tv, fee, with_trades)
            fn(day, res, time.time() - t0)
        bh.append(bubble_day_quantiles(T, w)); bh = bh[-BUB_HIST:]
        prev = rth_summary(T, day)
        del T


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok(a.range)
    out = os.path.join(a.out, a.range); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = chunk_days(a.range, a.chunk, a.chunks)
    todo = [d for d in days if not os.path.exists(os.path.join(out, f"{d}.pkl"))]
    if not todo:
        print("RUN_DONE (nichts zu tun)", flush=True); return 0
    j = days.index(todo[0]); warm2 = (warm + days[:j])[-HIST_N:]           # bei Wiederaufnahme Vorlauf neu bilden
    n_done = [0]

    def fn(day, res, dt):
        pth = os.path.join(out, f"{day}.pkl")
        with open(pth + ".tmp", "wb") as fh:
            pickle.dump(res, fh)
        os.replace(pth + ".tmp", pth)
        n_done[0] += 1
        if n_done[0] % 10 == 1:
            print(f"[run{a.chunk}] {day} {n_done[0]}/{len(days[j:])} {dt:.2f}s", flush=True)

    with rgd.ResearchGuard(f"study25-{a.range}-{a.chunk}", f"GENESIS Studie 25 {a.range} Teil {a.chunk + 1}/{a.chunks}") as g:
        walk(g, warm2, days[j:], fn, tv, fee)
    print("RUN_DONE", flush=True)
    return 0


def cmd_probe(a) -> int:
    """Probelauf vor dem Einfrieren: NUR Anzahlen (Ereignisse je Tag, Bloecke, Zonenarten, Merkmalsraten), keine Ergebnisse."""
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(a.start, a.end, "development")
    tv, fee = b6._cost()
    alld = xm.good_days(INSTR, "2019-01-01", a.end); days = [d for d in alld if a.start <= d <= a.end]
    j = alld.index(days[0]); warm = alld[max(0, j - HIST_N):j]
    agg = defaultdict(int); per_day = []; secs = []

    def fn(day, res, dt):
        ev = res["events"]; secs.append(dt)
        per_day.append((day, sum(1 for e in ev if not e["pl"]), sum(1 for e in ev if e["pl"])))
        for e in ev:
            tag = "pl" if e["pl"] else "re"
            agg[f"{tag}:blk:{BLOCKS[e['blk']]}"] += 1; agg[f"{tag}:zk:{e['zk']}"] += 1
            for i, nm in enumerate(FEATS):
                agg[f"{tag}:feat:{nm}"] += (e["bits"] >> i) & 1
        for kk, v in res["counts"].items():
            agg[f"cnt:{kk}"] += v

    with rgd.ResearchGuard("study25-probe", "GENESIS Studie 25 Probelauf (nur Anzahlen)") as g:
        walk(g, warm, days, fn, tv, fee, with_trades=False)
    print(json.dumps({"days": len(per_day), "secPerDay": round(float(np.mean(secs)), 2) if secs else None,
                      "realPerDay": round(float(np.mean([x[1] for x in per_day])), 2) if per_day else None,
                      "counts": dict(sorted(agg.items())), "perDay": per_day}, indent=1))
    return 0


# ------------------------------------------------------------------------------------------------------------- Bericht
def load_table(out: str, sub: str, tv: float, lo: str, hi: str) -> dict:
    days = [d for d in s14._load(out, sub) if lo <= d["day"] <= hi]
    cols = defaultdict(list)
    for di, d in enumerate(days):
        for r in sorted(d["events"], key=lambda e: e["ts"]):
            cols["dayi"].append(di); cols["ts"].append(r["ts"]); cols["f"].append(r["f"]); cols["blk"].append(r["blk"])
            cols["z"].append(r["z"]); cols["bits"].append(r["bits"]); cols["pl"].append(r["pl"])
            cols["net"].append([x[0] for x in r["res"]]); cols["gross"].append([x[3] for x in r["res"]])
            cols["exit"].append([x[2] for x in r["res"]])
            cols["ctl"].append([0.0 if c is None else c[0] for c in r["ctl"]])
    n = len(cols["ts"])
    bits = np.array(cols["bits"], dtype=np.int64)
    M = np.stack([(bits >> j) & 1 == 1 for j in range(len(FEATS))], axis=1) if n else np.zeros((0, len(FEATS)), bool)
    shape = (n, len(EXITS))
    return {"days": [d["day"] for d in days], "nDays": len(days), "dayi": np.array(cols["dayi"], dtype=np.int64),
            "ts": np.array(cols["ts"], dtype=np.int64), "f": np.array(cols["f"], dtype=np.int64),
            "blk": np.array(cols["blk"], dtype=np.int64), "z": np.array(cols["z"], dtype=np.int64),
            "pl": np.array(cols["pl"], dtype=np.int64), "M": M,
            "net": np.array(cols["net"], dtype=float).reshape(shape), "gross": np.array(cols["gross"], dtype=float).reshape(shape),
            "exit": np.array(cols["exit"], dtype=np.int64).reshape(shape), "ctl": np.array(cols["ctl"], dtype=float).reshape(shape),
            "tv": tv}


def rules() -> list[tuple]:
    out = [()]
    for r in (1, 2):
        out += list(itertools.combinations(range(len(FEATS)), r))
    return out


def name(rule, combo) -> str:
    e, s = combo
    return f"{EXITS[e]}|{SETS[s]}|" + ("&".join(FEATS[i] for i in rule) or "ohneFilter")


def select_idx(tab, day_idx, rule, combo, placebo: bool = False) -> np.ndarray:
    """Ereignisse der Variante in Zeitfolge je Tag ohne Ueberschneidung (naechster Trade ab Ausstieg), hoechstens 5 je Tag."""
    e, s = combo
    if len(tab["ts"]) == 0:
        return np.zeros(0, np.int64)
    m = np.isin(tab["dayi"], day_idx) & (tab["pl"] == int(placebo))
    m &= np.isin(tab["blk"], [BLOCKS.index(b) for b in SESS_SETS[SETS[s]]])
    for i in rule:
        m &= tab["M"][:, i]
    keep = []; last_day = -1; last_exit = -1; cnt = 0
    ex = tab["exit"][:, e]
    for q in np.flatnonzero(m):
        dd = tab["dayi"][q]
        if dd != last_day:
            last_day, last_exit, cnt = dd, -1, 0
        if tab["ts"][q] < last_exit or cnt >= MAX_PER_DAY:
            continue
        keep.append(q); last_exit = ex[q]; cnt += 1
    return np.array(keep, dtype=np.int64)


def pf(x):
    w, l_ = float(x[x > 0].sum()), float(-x[x <= 0].sum())
    return round(w / l_, 3) if l_ > 0 else None


def net_at(tab, idx, e, fee):
    return tab["gross"][idx, e] * tab["tv"] - 2 * fee


def train_scores(tab, trd, R):
    nd = len(trd); remap = np.full(tab["nDays"], -1); remap[trd] = np.arange(nd); out = []
    for ri, rule in enumerate(R):
        for c in COMBOS:
            idx = select_idx(tab, trd, rule, c); y = tab["net"][idx, c[0]]
            if len(y) < 20:
                continue
            dsum = np.bincount(remap[tab["dayi"][idx]], weights=y, minlength=nd); sd = dsum.std(ddof=1)
            t = float(dsum.mean() / sd * math.sqrt(nd)) if sd > 0 else 0.0
            wsum, lsum = y[y > 0].sum(), -y[y <= 0].sum()
            out.append((t, int(len(y)), float(y.sum()), float(wsum / lsum) if lsum > 0 else float("inf"), ri, c))
    return out


def stats_for(tab, idx, e) -> dict:
    import pulse_p1 as p1
    y = tab["net"][idx, e] if len(idx) else np.zeros(0)
    by = defaultdict(float); bb = defaultdict(float)
    for q in idx:
        by[tab["days"][tab["dayi"][q]][:4]] += tab["net"][q, e]; bb[BLOCKS[tab["blk"][q]]] += tab["net"][q, e]
    dn = np.bincount(tab["dayi"][idx], weights=y, minlength=tab["nDays"]) if len(idx) else np.zeros(tab["nDays"])
    eq = np.cumsum(y); dd = float((np.maximum.accumulate(eq) - eq).max()) if len(y) else 0.0
    return {"trades": int(len(y)), "netS1": round(float(y.sum()), 2), "pfS1": pf(y),
            **{f"net@{f:.2f}": round(float(net_at(tab, idx, e, f).sum()), 2) if len(idx) else 0.0 for f in FEE_SENS},
            "long": round(float(y[tab["f"][idx] > 0].sum()), 2) if len(idx) else 0.0,
            "short": round(float(y[tab["f"][idx] < 0].sum()), 2) if len(idx) else 0.0,
            "byYear": {k: round(v, 2) for k, v in sorted(by.items())}, "byBlock": {k: round(v, 2) for k, v in sorted(bb.items())},
            "maxDD": round(dd, 2), "pBoot": round(float(p1.block_boot_p(dn)), 4) if len(y) > 10 else None}


def report_core(tab, rob=None, seed: int = 25) -> dict:
    """Walk-Forward wie Studien 23/24 auf einer Tabelle (DEV) und optional Robustheit; liefert den Bericht (testbar)."""
    import pulse_p1 as p1
    days = np.array(tab["days"]); R = rules(); rng = np.random.default_rng(seed)
    folds, sel_all, oos_daily = [], [], []
    null_all, dir_all = np.zeros(N_NULL), np.zeros(N_NULL)
    last_sel = None; sel_e = []; placebo_oos = []
    for tr, te_ in FOLDS:
        trd = np.flatnonzero((days >= tr[0]) & (days <= tr[1])); ted = np.flatnonzero((days >= te_[0]) & (days <= te_[1]))
        sc = train_scores(tab, trd, R)
        elig = [s for s in sc if s[1] >= MIN_TRADES_PER_YEAR * len(trd) / 252.0 and s[3] >= 1.10 and s[2] > 0]
        fold = {"train": tr, "test": te_, "nScored": len(sc), "nEligible": len(elig)}
        dsum = np.zeros(len(ted)); remap = {d: k for k, d in enumerate(ted)}
        if elig:
            best = max(elig); rule, c = R[best[4]], best[5]; last_sel = (rule, c)
            idx = select_idx(tab, ted, rule, c); y = tab["net"][idx, c[0]]
            pidx = select_idx(tab, ted, rule, c, placebo=True)
            placebo_oos.append(float(tab["net"][pidx, c[0]].sum()) if len(pidx) else 0.0)
            fold.update({"selected": name(rule, c),
                         "trainStats": {"t": round(best[0], 3), "trades": best[1], "net": round(best[2], 2), "pf": round(best[3], 3)},
                         "oos": {"trades": int(len(y)), "net": round(float(y.sum()), 2), "pf": pf(y),
                                 "net@0.87": round(float(net_at(tab, idx, c[0], 0.87).sum()), 2) if len(idx) else 0.0},
                         "placeboOOS": {"trades": int(len(pidx)), "net": round(placebo_oos[-1], 2)}})
            cache = {}
            for zz, pk in enumerate(rng.integers(0, len(elig), N_NULL)):
                if pk not in cache:
                    ri2, c2 = elig[pk][4], elig[pk][5]
                    i2 = select_idx(tab, ted, R[ri2], c2)
                    cache[pk] = float(tab["net"][i2, c2[0]].sum()) if len(i2) else 0.0
                null_all[zz] += cache[pk]
            if len(idx):
                flip = rng.random((N_NULL, len(idx))) < 0.5
                dir_all += np.where(flip, tab["ctl"][idx, c[0]][None, :], y[None, :]).sum(axis=1)
            for q in idx:
                dsum[remap[tab["dayi"][q]]] += tab["net"][q, c[0]]
            sel_all += [int(q) for q in idx]; sel_e += [c[0]] * len(idx)
        else:
            fold["selected"] = None
        oos_daily.append(dsum); folds.append(fold)
    sel = np.array(sel_all, dtype=np.int64); se = np.array(sel_e, dtype=np.int64)
    xs = tab["net"][sel, se] if len(sel) else np.zeros(0)
    x87 = (tab["gross"][sel, se] * tab["tv"] - 2 * 0.87) if len(sel) else np.zeros(0)
    dn = np.concatenate(oos_daily) if oos_daily else np.zeros(0); real = float(xs.sum())
    by_year = defaultdict(float)
    for q, e in zip(sel, se):
        by_year[tab["days"][tab["dayi"][q]][:4]] += tab["net"][q, e]
    p_boot = float(p1.block_boot_p(dn)) if len(dn) > 10 and len(xs) else float("nan")
    gate_dev = {"trades>=100": len(xs) >= 100, "pf(S1)>=1.15": (pf(xs) or 0) >= 1.15,
                "net@0.87>0": bool(len(x87) and x87.sum() > 0),
                "jedesOOSJahr>0": len(by_year) == 3 and all(v > 0 for v in by_year.values()),
                "bootstrap_p<0.05": not math.isnan(p_boot) and p_boot < 0.05,
                "zufallsRegel_p<0.10": bool(len(xs)) and float(np.mean(null_all >= real)) < 0.10,
                "zufallsRichtung_p<0.10": bool(len(xs)) and float(np.mean(dir_all >= real)) < 0.10}
    alld = np.arange(tab["nDays"])
    desc = {name((), c): stats_for(tab, select_idx(tab, alld, (), c), c[0]) for c in COMBOS}
    desc_pl = {name((), c): stats_for(tab, select_idx(tab, alld, (), c, placebo=True), c[0]) for c in COMBOS}
    zone_kinds = {}
    for zi, zk in enumerate(ZKINDS):
        idx = select_idx(tab, alld, (), DEFAULT); idx = idx[(tab["z"][idx] >> zi) & 1 == 1] if len(idx) else idx
        zone_kinds[zk] = stats_for(tab, idx, DEFAULT[0])
    rep = {"study": "GENESIS Studie 25 (strenge Abfolge Retest -> Absorption in der Zone -> Aggression, 4RxV + 1m + 5m + HVN)",
           "protocol": "docs/genesis/STUDY25_PROTOKOLL.md", "events": int((tab["pl"] == 0).sum()),
           "placeboEvents": int((tab["pl"] == 1).sum()), "days": tab["nDays"], "rulesPerFold": len(R) * len(COMBOS),
           "featureRates": {nm: round(float(tab["M"][tab["pl"] == 0, j].mean()), 4) for j, nm in enumerate(FEATS)}
           if (tab["pl"] == 0).any() else {},
           "folds": folds,
           "oos": {"trades": int(len(xs)), "netS1": round(real, 2), "pfS1": pf(xs), "net@0.87": round(float(x87.sum()), 2),
                   "byYear": {k: round(v, 2) for k, v in sorted(by_year.items())}, "dayMetrics": p1.day_metrics(dn) if len(dn) else {},
                   "pBoot": None if math.isnan(p_boot) else round(p_boot, 4),
                   "pRandomRule": round(float(np.mean(null_all >= real)), 4), "pRandomDir": round(float(np.mean(dir_all >= real)), 4),
                   "placeboOOSnet": round(float(sum(placebo_oos)), 2)},
           "gateDev": gate_dev, "allNoFilter_DEV": desc, "allNoFilter_DEV_placebo": desc_pl, "zoneKinds_default_DEV": zone_kinds}
    if rob is not None and last_sel is not None:
        ar = np.arange(rob["nDays"])
        sel_r = stats_for(rob, select_idx(rob, ar, *last_sel), last_sel[1][0]); sel_r["config"] = name(*last_sel)
        dfl = stats_for(rob, select_idx(rob, ar, (), DEFAULT), DEFAULT[0]); dfl["config"] = name((), DEFAULT)
        gate_rob = {"auswahl:netS1>0": sel_r["netS1"] > 0, "auswahl:net@0.87>0": sel_r["net@0.87"] > 0,
                    "auswahl:pf>=1.10": (sel_r["pfS1"] or 0) >= 1.10, "auswahl:trades>=40": sel_r["trades"] >= 40}
        rep.update({"robust_2019_2020": {"selectedFold3": sel_r, "default": dfl,
                                         "allNoFilter": {name((), c): stats_for(rob, select_idx(rob, ar, (), c), c[0]) for c in COMBOS}},
                    "gateRob": gate_rob})
    else:
        gate_rob = {"rob_vorhanden": False}; rep["gateRob"] = gate_rob
    rep["pass"] = all(gate_dev.values()) and all(gate_rob.values())
    rep["lastSelection"] = None if last_sel is None else name(*last_sel)
    return rep


def cmd_report(a) -> int:
    tv, fee = b6._cost()
    tab = load_table(a.out, "dev", tv, DEV[0], DEV[1])
    rob = load_table(a.out, "rob", tv, ROB[0][0], ROB[1][1]) if os.path.isdir(os.path.join(a.out, "rob")) else None
    rep = report_core(tab, rob)
    with open(os.path.join(a.out, "study25_report.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({k: rep.get(k) for k in ("events", "placeboEvents", "oos", "gateDev", "gateRob", "pass")}, indent=1, default=float))
    for f in rep["folds"]:
        print(f["test"], f.get("selected"), f.get("trainStats"), f.get("oos"), f.get("placeboOOS"))
    if "robust_2019_2020" in rep:
        print("ROB sel", rep["robust_2019_2020"]["selectedFold3"]); print("ROB default", rep["robust_2019_2020"]["default"])
    if a.log:
        prm = {"protocol": "STUDY25_PROTOKOLL.md", "engine": "Positionsmanager v2 (study23.manage + Sweep-Stop + Fill jenseits Stop)",
               "rulesPerFold": rep["rulesPerFold"], "selection": "Walk-Forward 3 Folds + Robustheit 2019/2020", "cost": "S1, Stress 0,87"}
        recs = [("STUDY25/STRICT-SEQUENCE", "|".join(str(f.get("selected")) for f in rep["folds"]), prm, DEV[0], DEV[1], "development",
                 {"trades": rep["oos"]["trades"], "net": rep["oos"]["netS1"], "pf": rep["oos"]["pfS1"], "pass": rep["pass"],
                  "gridConfigsInFamily": rep["rulesPerFold"]})]
        if "robust_2019_2020" in rep:
            sr = rep["robust_2019_2020"]["selectedFold3"]
            for lo_, hi_, pur in ROB:
                recs.append(("STUDY25/STRICT-SEQUENCE", sr["config"], prm, lo_, hi_, pur,
                             {"trades": None, "net": sr["byYear"].get(lo_[:4], 0.0), "pass": rep["pass"], "gridConfigsInFamily": 1}))
        n = s12._locked_append(recs)
        print(f"log: {n} -> {n + len(recs)}")
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--out", default=OUT); r.add_argument("--range", choices=("dev", "rob"), default="dev")
    r.add_argument("--chunk", type=int, default=0); r.add_argument("--chunks", type=int, default=1)
    p = sub.add_parser("probe"); p.add_argument("--start", required=True); p.add_argument("--end", required=True)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "probe": cmd_probe, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
