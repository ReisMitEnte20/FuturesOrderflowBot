"""GENESIS Studie 6 – Batch-Test vieler vorregistrierter Hypothesen auf dem 1-Minuten-Cache (nur DEV).

Protokoll (vorab registriert, eingefroren): docs/genesis/STUDY6_PROTOKOLL.md
  python batch1m.py run    [--out DIR]          sequenziell ueber die Cache-Tage (expandierende Historie), Checkpoint je Tag
  python batch1m.py execcheck [--out DIR]       Balken-Ausfuehrung gegen fastexec (Tick-Ausfuehrung) an Zufallstrades
  python batch1m.py report [--out DIR] [--log]  Kennzahlen, Kontrollen, Holm, DSR, Gate, Bericht
Nur Forschung: keine Orders, keine Broker, keine Live-Dateien. Gebuehren/Tickwert aus config/ (ueber pulse_p1._cost).

Ausfuehrung (Balken, konservativ):
  Entscheidung zur Zeit T (Minutengrenze) sieht nur Balken mit Minutenbeginn < T. Einstieg = Eroeffnung des ersten Balkens
  mit Beginn >= T (= erster Trade >= T) +- Slippage. Stop: Balken ab Einstiegsbalken; Fill min(Eroeffnung, Stop) - Slippage
  (Long; Short gespiegelt). Ziel nur bei Durchhandeln (Ziel+1 Tick), ohne Slippage; Stop und Ziel im selben Balken -> Stop.
  Zeit-Ausstieg = Eroeffnung des ersten Balkens mit Beginn >= Ausstiegszeit -+ Slippage; Flat = min(15:59 ET, Sitzungsende-1min).
"""
from __future__ import annotations

import argparse
import json
import math
import os
import pickle
import sys
import time
from collections import defaultdict, deque
from datetime import date, datetime
from zoneinfo import ZoneInfo

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import globex  # noqa: E402

NS = 10 ** 9
MIN_NS = 60 * NS
ET = ZoneInfo("America/New_York")
DEV = ("2021-01-01", "2024-06-30")
OUT = os.environ.get("FOB_STUDY6_OUT", "A:/FOB-Data/_state/research/study6")
WARMUP_DAYS = 40
HIST_MIN = 40               # Mindestanzahl Historienwerte fuer Quantilschwellen
SD_DAYS = 20                # Fenster fuer Stopabstaende (Vortage)
MIN_STOP = 8
SEEDS = list(range(1, 21))
SLIPS = {"S1": 1, "S2": 2, "S3": 3}
HYPS = ("H01", "H02", "H03", "H04", "H05", "H06", "H07", "H08", "H09", "H10", "H11")
TITLES = {
    "H01": "CGW: grosse 30-min-Bewegung bei hohem Volumen -> Umkehr 30 min",
    "H02": "CGW: grosse 30-min-Bewegung bei niedrigem Volumen -> Fortsetzung 30 min",
    "H03": "Signierte Semivarianz 09:30-12:00 -> Umkehr bis 15:59",
    "H04": "08:30-Daten-Reaktion (08:30-08:35) -> Umkehr bis 09:25",
    "H05": "10:00-Daten-Reaktion (10:00-10:05) -> Umkehr bis 10:35",
    "H06": "Fehlausbruch ueber Overnight-Hoch/-Tief mit Gegenfluss -> Umkehr 60 min",
    "H07": "Neues RTH-Extrem mit gegenlaeufigem Stundendelta -> Umkehr 60 min",
    "H08": "Grossorder-Imbalance (>=10 Lots) 60 min -> Fortsetzung 60 min",
    "H09": "Trade-Intensitaets-Burst (z>=2,5) mit Flussrichtung -> Fortsetzung 30 min",
    "H10": "Vormittag Preis gegen Fluss (Divergenz) -> Flussrichtung bis 15:59",
    "H11": "Drift-Burst (vola-normierte 60-min-Rendite, q98) -> Umkehr 60 min",
}
# Placebo-Fenster (ET) je Hypothese: zufaellige Entscheidungsminute, gleiche Seite/Stop/Haltedauer
PLACEBO = {"H01": ((10, 0), (15, 0)), "H02": ((10, 0), (15, 0)), "H03": ((10, 0), (14, 0)), "H04": ((3, 0), (9, 0)),
           "H05": ((9, 45), (15, 0)), "H06": ((9, 50), (14, 30)), "H07": ((10, 30), (15, 0)), "H08": ((10, 30), (14, 30)),
           "H09": ((9, 45), (15, 30)), "H10": ((10, 0), (14, 0)), "H11": ((10, 30), (15, 0))}


# --------------------------------------------------------------------------------------------- Zeit
def et_ns(day: str, hh: int, mm: int) -> int:
    d = date.fromisoformat(day)
    return int(datetime(d.year, d.month, d.day, hh, mm, tzinfo=ET).timestamp()) * NS


def session_end_ns(day: str) -> int:
    s = globex.session(date.fromisoformat(day))
    return int(s.end_utc.timestamp()) * NS


def flat_ns(day: str) -> int:
    return min(et_ns(day, 15, 59), session_end_ns(day) - MIN_NS)


class Day:
    """Kausale Sicht auf die Balken eines Tages: alle Abfragen 'bis T' nutzen nur Balken mit Beginn < T."""

    def __init__(self, day: str, b: dict):
        self.day = day; self.b = b; self.ts = np.asarray(b["ts_utc"], dtype=np.int64); self.n = len(self.ts)
        self.flat = flat_ns(day)

    def k(self, T: int) -> int:
        return int(np.searchsorted(self.ts, T, "left"))          # Balken [0, k) liegen vor T

    def px(self, T: int) -> int | None:
        """Letzter Preis vor T (Schluss des letzten Balkens mit Beginn < T)."""
        k = self.k(T)
        return int(self.b["c"][k - 1]) if k > 0 else None

    def sl(self, A: int, B: int) -> slice:
        return slice(self.k(A), self.k(B))

    def sum(self, col: str, A: int, B: int) -> float:
        return float(np.asarray(self.b[col][self.sl(A, B)], dtype=np.float64).sum())

    def grid_px(self, A: int, B: int) -> np.ndarray:
        """Preise an allen Minutengrenzen A, A+1min, ..., B (je letzter Preis vor der Grenze)."""
        g = np.arange(A, B + 1, MIN_NS, dtype=np.int64)
        k = np.searchsorted(self.ts, g, "left")
        ok = k > 0
        out = np.full(len(g), np.nan)
        out[ok] = np.asarray(self.b["c"], dtype=np.float64)[k[ok] - 1]
        return out

    def has(self, A: int, B: int) -> bool:
        return self.k(B) > self.k(A)


# --------------------------------------------------------------------------------------------- Ausfuehrung
def simulate_one(dv: Day, T: int, side: int, dist: int, exit_ts: int, slip: int, tv: float, fee_side: float,
                 target: int | None = None):
    """Ein Trade auf Balken. Rueckgabe dict oder None (kein Einstieg moeglich)."""
    b = dv.b; ts = dv.ts; n = dv.n
    k = dv.k(T)
    if k >= n or ts[k] >= dv.flat or dist <= 0:
        return None
    o = b["o"]; h = b["h"]; l = b["l"]; c = b["c"]
    fill = int(o[k]) + side * slip
    stop = fill - side * dist
    tgt = fill + side * target if target else None
    ex = min(exit_ts, dv.flat)
    ke = max(int(np.searchsorted(ts, ex, "left")), k + 1)
    j_end = min(ke, n)
    seg_l = np.asarray(l[k:j_end], dtype=np.int64); seg_h = np.asarray(h[k:j_end], dtype=np.int64)
    hs = np.nonzero(seg_l <= stop)[0] if side > 0 else np.nonzero(seg_h >= stop)[0]
    ht = np.array([], dtype=np.int64)
    if tgt is not None:
        ht = np.nonzero(seg_h >= tgt + 1)[0] if side > 0 else np.nonzero(seg_l <= tgt - 1)[0]
    js = int(hs[0]) if len(hs) else None; jt = int(ht[0]) if len(ht) else None
    if js is not None and (jt is None or js <= jt):
        j = k + js; oj = int(o[j])
        px = (min(oj, stop) - slip) if side > 0 else (max(oj, stop) + slip)
        why = "stop"; exit_t = int(ts[j]) + MIN_NS
    elif jt is not None:
        j = k + jt; px = tgt; why = "target"; exit_t = int(ts[j]) + MIN_NS
    elif ke < n:
        j = ke; px = int(o[j]) - side * slip; why = "time"; exit_t = int(ts[j])
    else:
        j = n - 1; px = int(c[j]) - side * slip; why = "session_end"; exit_t = int(ts[j]) + MIN_NS
    gross = (px - fill) * side
    fees = 2 * fee_side
    return {"T": int(T), "side": int(side), "entry_ts": int(ts[k]), "exit_ts": int(exit_t), "fill": fill, "px": int(px),
            "reason": why, "gross": int(gross), "net": round(gross * tv - fees, 4), "fees": fees, "dist": int(dist)}


def simulate(dv: Day, sigs: list[dict], slip: int, tv: float, fee_side: float) -> list[dict]:
    """Signale einer Hypothese: hoechstens eine Position; Signale waehrend einer Position werden ignoriert."""
    out = []; free = -1
    for s in sorted(sigs, key=lambda x: x["T"]):
        if s["T"] < free:
            continue
        r = simulate_one(dv, s["T"], s["side"], s["dist"], s["exit"], slip, tv, fee_side, s.get("target"))
        if r is None:
            continue
        out.append(r); free = r["exit_ts"]
    return out


# --------------------------------------------------------------------------------------------- Historie
class Hist:
    """Nur Vortage. Quantile expandierend ab DEV-Beginn; Stopgroessen aus den letzten SD_DAYS Tagen."""

    def __init__(self):
        self.vals = defaultdict(list)                     # Schluessel -> Liste von Werten (je Tag angehaengt)
        self.roll = defaultdict(lambda: deque(maxlen=SD_DAYS))
        self.days = 0

    def q(self, key: str, qq: float) -> float | None:
        v = self.vals.get(key)
        if not v or len(v) < HIST_MIN:
            return None
        return float(np.quantile(np.asarray(v, dtype=np.float64), qq))

    def rmean(self, key: str) -> float | None:
        r = self.roll.get(key)
        return float(np.mean(r)) if r and len(r) >= SD_DAYS else None

    def rstd(self, key: str) -> float | None:
        r = self.roll.get(key)
        return float(np.std(r, ddof=1)) if r and len(r) >= SD_DAYS else None

    def add(self, upd: dict) -> None:
        for k, v in upd.get("vals", {}).items():
            self.vals[k].extend(v)
        for k, v in upd.get("roll", {}).items():
            self.roll[k].append(v)
        self.days += 1


def _sign(x: float) -> int:
    return 1 if x > 0 else (-1 if x < 0 else 0)


def _stop_h(hist: Hist, h: int) -> int | None:
    m = hist.rmean(f"SD{h}")
    return None if m is None else max(MIN_STOP, int(round(2 * m)))


def _cat_stop(hist: Hist) -> int | None:
    m = hist.rmean("RANGE")
    return None if m is None else max(MIN_STOP, int(round(2 * m)))


# --------------------------------------------------------------------------------------------- Merkmale + Signale
def features(dv: Day) -> dict:
    """Alle Rohmerkmale des Tages je Entscheidungszeit (jedes nur aus Balken vor seiner Entscheidungszeit)."""
    d = dv.day; f = {}
    o930, c1600 = et_ns(d, 9, 30), et_ns(d, 16, 0)
    # H01/H02: 30-min-Rendite und Volumen an halben Stunden 10:00..15:00
    for hh in range(10, 16):
        for mm in (0, 30):
            if hh == 15 and mm == 30:
                continue
            T = et_ns(d, hh, mm); A = T - 30 * MIN_NS
            if T >= dv.flat or not dv.has(A, T):
                continue
            p1, p0 = dv.px(T), dv.px(A)
            if p1 is None or p0 is None:
                continue
            f[("CGW", T)] = {"r": p1 - p0, "V": dv.sum("buy_vol", A, T) + dv.sum("sell_vol", A, T), "bucket": hh * 60 + mm}
    # H03: signierte Semivarianz 09:31..12:00
    T12 = et_ns(d, 12, 0)
    if T12 < dv.flat and dv.has(o930, T12):
        g = dv.grid_px(et_ns(d, 9, 31), T12)
        if not np.isnan(g).any():
            r = np.diff(g); up = float((r[r > 0] ** 2).sum()); dn = float((r[r < 0] ** 2).sum())
            if up + dn > 0:
                f[("SJV", T12)] = {"sjv": (up - dn) / (up + dn)}
        # H10: Vormittag Preis vs Fluss
        k0 = dv.k(o930)
        if k0 < dv.n and dv.ts[k0] < T12:
            r_m = dv.px(T12) - int(dv.b["o"][k0]); bv, sv = dv.sum("buy_vol", o930, T12), dv.sum("sell_vol", o930, T12)
            if bv + sv > 0:
                f[("DIV", T12)] = {"r": r_m, "oi": (bv - sv) / (bv + sv)}
    # H04/H05: Datenreaktion
    for key, (h0, m0), (h1, m1) in (("D0830", (8, 30), (8, 35)), ("D1000", (10, 0), (10, 5))):
        A, T = et_ns(d, h0, m0), et_ns(d, h1, m1)
        if T >= dv.flat or not dv.has(A, T):
            continue
        p1, p0 = dv.px(T), dv.px(A)
        if p1 is not None and p0 is not None:
            f[(key, T)] = {"r": p1 - p0}
    # H06: Overnight-Hoch/-Tief und 5-min-Bloecke 09:45..14:25
    kon = dv.k(o930)
    if kon > 0:
        onh = int(np.max(dv.b["h"][:kon])); onl = int(np.min(dv.b["l"][:kon]))
        for i in range(0, 57):
            B = et_ns(d, 9, 45) + i * 5 * MIN_NS; T = B + 5 * MIN_NS
            if T >= dv.flat or not dv.has(B, T):
                continue
            s_ = dv.sl(B, T)
            f[("ONB", T)] = {"onh": onh, "onl": onl, "bh": int(np.max(dv.b["h"][s_])), "bl": int(np.min(dv.b["l"][s_])),
                             "c": dv.px(T), "delta": dv.sum("buy_vol", B, T) - dv.sum("sell_vol", B, T)}
    # H07: neues RTH-Extrem in der letzten Stunde + Stundendelta
    for hh in range(11, 16):
        T = et_ns(d, hh, 0); A = T - 60 * MIN_NS
        if T >= dv.flat or not dv.has(A, T) or not dv.has(o930, A):
            continue
        sa, sb = dv.sl(o930, A), dv.sl(A, T)
        f[("EXT", T)] = {"newHigh": bool(np.max(dv.b["h"][sb]) > np.max(dv.b["h"][sa])),
                         "newLow": bool(np.min(dv.b["l"][sb]) < np.min(dv.b["l"][sa])),
                         "d60": dv.sum("buy_vol", A, T) - dv.sum("sell_vol", A, T)}
    # H08: Grossorder-Imbalance 60 min
    for hh in range(10, 15):
        T = et_ns(d, hh, 30); A = T - 60 * MIN_NS
        if T >= dv.flat or not dv.has(A, T):
            continue
        bb, bs = dv.sum("big_buy_vol", A, T), dv.sum("big_sell_vol", A, T)
        if bb + bs >= 20:
            f[("BIG", T)] = {"li": (bb - bs) / (bb + bs)}
    # H09: Trade-Intensitaet 15 min, 09:45..15:30
    for i in range(0, 24):
        T = et_ns(d, 9, 45) + i * 15 * MIN_NS; A = T - 15 * MIN_NS
        if T >= dv.flat or not dv.has(A, T):
            continue
        bv, sv = dv.sum("buy_vol", A, T), dv.sum("sell_vol", A, T)
        f[("INT", T)] = {"n": dv.sum("n", A, T), "oi": (bv - sv) / (bv + sv) if bv + sv > 0 else 0.0, "bucket": i}
    # H11: Drift-Burst 10:30..15:00 je 15 min
    for i in range(0, 19):
        T = et_ns(d, 10, 30) + i * 15 * MIN_NS; A = T - 60 * MIN_NS
        if T >= dv.flat:
            continue
        g = dv.grid_px(A, T)
        if np.isnan(g).any():
            continue
        r = np.diff(g); rv = float(np.sqrt((r ** 2).sum()))
        if rv > 0:
            f[("DB", T)] = {"t": float((g[-1] - g[0]) / rv)}
    return f


def day_update(dv: Day, f: dict) -> dict:
    """Historien-Beitrag des Tages (nach Tagesende; wirkt erst ab dem Folgetag)."""
    d = dv.day; vals = defaultdict(list); roll = {}
    for (kind, T), x in f.items():
        if kind == "CGW":
            vals[f"CGW_R_{x['bucket']}"].append(abs(x["r"])); vals[f"CGW_V_{x['bucket']}"].append(x["V"])
        elif kind == "SJV":
            vals["SJV"].append(x["sjv"])
        elif kind in ("D0830", "D1000"):
            vals[kind].append(abs(x["r"]))
        elif kind == "BIG":
            vals["BIG"].append(abs(x["li"]))
        elif kind == "INT":
            roll[f"INT_{x['bucket']}"] = x["n"]
        elif kind == "DB":
            vals["DB"].append(abs(x["t"]))
    o930, c1600 = et_ns(d, 9, 30), min(et_ns(d, 16, 0), session_end_ns(d))
    for h in (30, 60):
        g = dv.grid_px(o930, c1600)
        if len(g) > h:
            dd = np.abs(g[h:] - g[:-h]); dd = dd[~np.isnan(dd)]
            if len(dd):
                roll[f"SD{h}"] = float(dd.mean())
    s_ = dv.sl(o930, c1600)
    if s_.stop > s_.start:
        roll["RANGE"] = float(np.max(dv.b["h"][s_]) - np.min(dv.b["l"][s_]))
    return {"vals": dict(vals), "roll": roll}


def signals(dv: Day, f: dict, hist: Hist) -> dict:
    """Signale je Hypothese (Liste von dict T/side/dist/exit). Schwellen nur aus Hist (Vortage)."""
    d = dv.day; S = {h: [] for h in HYPS}
    sd30, sd60, cat = _stop_h(hist, 30), _stop_h(hist, 60), _cat_stop(hist)
    on_used = {1: False, -1: False}
    for (kind, T), x in sorted(f.items(), key=lambda kv: kv[0][1]):
        if kind == "CGW" and sd30:
            qr, qv8, qv5 = hist.q(f"CGW_R_{x['bucket']}", 0.8), hist.q(f"CGW_V_{x['bucket']}", 0.8), hist.q(f"CGW_V_{x['bucket']}", 0.5)
            if qr is None or qv8 is None or x["r"] == 0 or abs(x["r"]) < qr:
                continue
            if x["V"] >= qv8:
                S["H01"].append({"T": T, "side": -_sign(x["r"]), "dist": sd30, "exit": T + 30 * MIN_NS})
            if x["V"] <= qv5:
                S["H02"].append({"T": T, "side": _sign(x["r"]), "dist": sd30, "exit": T + 30 * MIN_NS})
        elif kind == "SJV" and cat:
            lo, hi = hist.q("SJV", 1 / 3), hist.q("SJV", 2 / 3)
            if lo is None:
                continue
            side = -1 if x["sjv"] >= hi else (1 if x["sjv"] <= lo else 0)
            if side:
                S["H03"].append({"T": T, "side": side, "dist": cat, "exit": dv.flat})
        elif kind in ("D0830", "D1000"):
            qq = hist.q(kind, 0.6)
            if qq is None or x["r"] == 0 or abs(x["r"]) < qq:
                continue
            ex = et_ns(d, 9, 25) if kind == "D0830" else et_ns(d, 10, 35)
            S["H04" if kind == "D0830" else "H05"].append({"T": T, "side": -_sign(x["r"]), "dist": max(MIN_STOP, abs(int(x["r"]))),
                                                          "exit": ex})
        elif kind == "ONB":
            c = x["c"]
            if not on_used[-1] and x["bh"] >= x["onh"] + 2 and c < x["onh"] and x["delta"] > 0:
                on_used[-1] = True
                S["H06"].append({"T": T, "side": -1, "dist": max(MIN_STOP, x["bh"] + 2 - c), "exit": T + 60 * MIN_NS})
            if not on_used[1] and x["bl"] <= x["onl"] - 2 and c > x["onl"] and x["delta"] < 0:
                on_used[1] = True
                S["H06"].append({"T": T, "side": 1, "dist": max(MIN_STOP, c - (x["bl"] - 2)), "exit": T + 60 * MIN_NS})
        elif kind == "EXT" and sd60:
            if x["newHigh"] and not x["newLow"] and x["d60"] < 0:
                S["H07"].append({"T": T, "side": -1, "dist": sd60, "exit": T + 60 * MIN_NS})
            elif x["newLow"] and not x["newHigh"] and x["d60"] > 0:
                S["H07"].append({"T": T, "side": 1, "dist": sd60, "exit": T + 60 * MIN_NS})
        elif kind == "BIG" and sd60:
            qq = hist.q("BIG", 0.8)
            if qq is not None and x["li"] != 0 and abs(x["li"]) >= qq:
                S["H08"].append({"T": T, "side": _sign(x["li"]), "dist": sd60, "exit": T + 60 * MIN_NS})
        elif kind == "INT" and sd30:
            mu, sd = hist.rmean(f"INT_{x['bucket']}"), hist.rstd(f"INT_{x['bucket']}")
            if mu is None or not sd or sd <= 0:
                continue
            if (x["n"] - mu) / sd >= 2.5 and abs(x["oi"]) >= 0.10:
                S["H09"].append({"T": T, "side": _sign(x["oi"]), "dist": sd30, "exit": T + 30 * MIN_NS})
        elif kind == "DIV" and cat:
            if abs(x["r"]) >= 8 and _sign(x["r"]) * _sign(x["oi"]) < 0:
                S["H10"].append({"T": T, "side": _sign(x["oi"]), "dist": cat, "exit": dv.flat})
        elif kind == "DB" and sd60:
            qq = hist.q("DB", 0.98)
            if qq is not None and x["t"] != 0 and abs(x["t"]) >= qq:
                S["H11"].append({"T": T, "side": -_sign(x["t"]), "dist": sd60, "exit": T + 60 * MIN_NS})
    return S


# --------------------------------------------------------------------------------------------- Kontrollen
def controls(dv: Day, h: str, trades: list[dict], tv: float, fee_side: float) -> dict:
    """Zufallsrichtung (gleiche Einstiege/Stops/Ausstiege, Seite zufaellig) und Zeit-Placebo (gleiche Seite/Stop/Haltedauer,
    zufaellige Entscheidungsminute im Placebo-Fenster). Jeder Kontrolltrade einzeln simuliert. Rueckgabe: Netto je Seed."""
    dirn, tim = {}, {}
    (h0, m0), (h1, m1) = PLACEBO[h]
    A, B = et_ns(dv.day, h0, m0), et_ns(dv.day, h1, m1)
    nmin = max(1, (B - A) // MIN_NS)
    for seed in SEEDS:
        rng = np.random.default_rng([seed, int(dv.day.replace("-", "")), HYPS.index(h)])
        sd = 0.0; st = 0.0
        for tr in trades:
            exit_ = tr["exit_plan"]
            r = simulate_one(dv, tr["T"], int(rng.choice((-1, 1))), tr["dist"], exit_, 1, tv, fee_side)
            sd += r["net"] if r else 0.0
            T2 = A + int(rng.integers(0, nmin)) * MIN_NS
            ex2 = dv.flat if exit_ >= dv.flat else T2 + (exit_ - tr["T"])
            r2 = simulate_one(dv, T2, tr["side"], tr["dist"], ex2, 1, tv, fee_side)
            st += r2["net"] if r2 else 0.0
        dirn[seed] = round(sd, 2); tim[seed] = round(st, 2)
    return {"dir": dirn, "time": tim}


# --------------------------------------------------------------------------------------------- Lauf
def _cost():
    import pulse_p1 as p1
    c = p1._cost()
    return c.tick_value, c.fees_per_side


def cache_days(start: str, end: str) -> list[str]:
    with open(os.path.join(bars1m.CACHE, "_manifest.json"), encoding="utf-8") as fh:
        days = json.load(fh)["days"]
    return [d for d in days if start <= d <= end]


def run_day(dv: Day, hist: Hist, trade: bool, tv: float, fee_side: float) -> tuple[dict, dict]:
    f = features(dv)
    res = {"day": dv.day, "warmup": not trade}
    if trade:
        sg = signals(dv, f, hist)
        res["signals"] = {h: len(v) for h, v in sg.items()}
        res["sig"] = sg
        res["hyp"] = {}
        for h, sigs in sg.items():
            ex = {s["T"]: s["exit"] for s in sigs}
            r = {name: simulate(dv, sigs, slip, tv, fee_side) for name, slip in SLIPS.items()}
            for tr in r["S1"]:
                tr["exit_plan"] = ex[tr["T"]]
            r["CTRL"] = controls(dv, h, r["S1"], tv, fee_side)
            res["hyp"][h] = r
    return res, day_update(dv, f)


def cmd_run(a) -> int:
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(DEV[0], DEV[1], "development")
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", "STUDY6_PROTOKOLL.lock.json"))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 6 nicht eingefroren oder geaendert: {v}")
    out = a.out; os.makedirs(os.path.join(out, "days"), exist_ok=True)
    tv, fee = _cost()
    days = cache_days(a.start, a.end)
    hist = Hist()
    with rgd.ResearchGuard("study6", f"GENESIS Studie 6 {a.start}..{a.end}") as g:
        for k, day in enumerate(days):
            g.check(); t0 = time.time()
            b = bars1m.load_bars(day)
            if b is None or not len(b["m"]):
                continue
            dv = Day(day, b)
            res, upd = run_day(dv, hist, k >= WARMUP_DAYS, tv, fee)
            res["idx"] = k
            path = os.path.join(out, "days", f"{day}.pkl")
            with open(path + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(path + ".tmp", path)
            hist.add(upd)
            if k % 50 == 0:
                print(f"{day} {k + 1}/{len(days)} {time.time() - t0:.2f}s", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Ausfuehrungs-Abgleich
def cmd_execcheck(a) -> int:
    """Balken-Ausfuehrung gegen fastexec an Zufallstrades (unabhaengig von den Hypothesen): 6 DEV-Tage x 20 Trades."""
    import fastexec as fx
    import research_register as rr
    import resource_guard as rgd
    import tickengine as te
    from risk import RiskManager
    rr.check_use(DEV[0], DEV[1], "development")
    tv, fee = _cost()
    days = cache_days(*DEV)
    pick = [days[i] for i in np.linspace(0, len(days) - 1, 6).round().astype(int)]
    risk = {"maxOpenPositions": 1, "maxContracts": 1, "maxRiskPerTradeUsd": 5000.0, "dailyLossLimitUsd": 1e9,
            "blockIfRiskExceedsDailyRoom": False}
    rows = []
    with rgd.ResearchGuard("study6-exec", "Balken vs fastexec") as g:
        for day in pick:
            tb = g.read_day(bars1m.src_path(day), ["timestamp_utc", "price_ticks"])
            p = tb.column("price_ticks").to_numpy().astype(np.int64); t = tb.column("timestamp_utc").cast("int64").to_numpy()
            dv = Day(day, bars1m.load_bars(day))
            rng = np.random.default_rng(int(day.replace("-", "")))
            for _ in range(20):
                T = et_ns(day, 9, 45) + int(rng.integers(0, 300)) * MIN_NS
                side = int(rng.choice((-1, 1))); dist = int(rng.choice((12, 24, 40, 80))); hold = int(rng.choice((15, 30, 60)))
                rb = simulate_one(dv, T, side, dist, T + hold * MIN_NS, 1, tv, fee)
                i = int(np.searchsorted(t, T, "left")) - 1
                cfg = te.EngineConfig(scale=4, tick_value=tv, fees_per_side=fee, slippage_ticks=1, latency_ms=0.0,
                                      min_contracts=1, max_contracts=1, flat_ts=dv.flat)
                sig = te.Signal(side, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=dist), te.TargetSpec(), contracts=1,
                                max_hold_ms=hold * 60_000, tag="EXEC")
                tr = fx.run_signals(day, p, t, [(i, sig)], RiskManager(risk, tv), cfg, "EXEC")
                if rb is None or not tr:
                    rows.append({"day": day, "skip": True}); continue
                x = tr[0]
                rows.append({"day": day, "side": side, "dist": dist, "hold": hold, "barNet": rb["net"], "tickNet": round(x.net_usd, 2),
                             "barReason": rb["reason"], "tickReason": x.reason, "fillDiff": rb["fill"] - int(x.entry_px)})
    ok = [r for r in rows if not r.get("skip")]
    diff = np.array([r["barNet"] - r["tickNet"] for r in ok])
    rep = {"trades": len(ok), "meanDiffUsd": round(float(diff.mean()), 3), "meanAbsDiffUsd": round(float(np.abs(diff).mean()), 3),
           "medianAbsDiffUsd": round(float(np.median(np.abs(diff))), 3), "maxAbsDiffUsd": round(float(np.abs(diff).max()), 2),
           "sameReason": round(float(np.mean([r["barReason"] == ("time" if r["tickReason"] == "time_exit" else r["tickReason"])
                                              for r in ok])), 3),
           "fillEqual": round(float(np.mean([r["fillDiff"] == 0 for r in ok])), 3), "rows": rows}
    os.makedirs(a.out, exist_ok=True)
    with open(os.path.join(a.out, "execcheck.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1)
    print(json.dumps({k: v for k, v in rep.items() if k != "rows"}, indent=1))
    return 0


# --------------------------------------------------------------------------------------------- Auswertung
def deflated_sharpe(x: np.ndarray, sr_trials: list[float], n_trials: int) -> float:
    """Bailey/Lopez de Prado: P(wahrer SR > erwartetes Maximum von n_trials Versuchen); Varianz der SR aus den Batch-Versuchen."""
    n = len(x); sd = x.std(ddof=1) if n > 1 else 0.0
    if n < 3 or sd == 0:
        return float("nan")
    from statistics import NormalDist
    z = NormalDist().inv_cdf; g = 0.5772156649
    sr = x.mean() / sd
    srs = np.array([s for s in sr_trials if not math.isnan(s)])
    v = srs.var(ddof=1) if len(srs) > 1 else 0.0
    N = max(2, n_trials)
    sr0 = math.sqrt(v) * ((1 - g) * z(1 - 1 / N) + g * z(1 - 1 / (N * math.e)))
    sk = float(((x - x.mean()) ** 3).mean() / sd ** 3); ku = float(((x - x.mean()) ** 4).mean() / sd ** 4)
    den = math.sqrt(max(1e-12, 1 - sk * sr + (ku - 1) / 4 * sr ** 2))
    return NormalDist().cdf((sr - sr0) * math.sqrt(n - 1) / den)


def metrics(trs: list[dict]) -> dict:
    if not trs:
        return {"trades": 0}
    net = np.array([t["net"] for t in trs]); w = net[net > 0]; l = net[net <= 0]
    return {"trades": int(len(net)), "winRate": round(float((net > 0).mean()), 4),
            "pf": round(float(w.sum() / -l.sum()), 3) if l.sum() < 0 else float("inf"),
            "expectancy": round(float(net.mean()), 2), "net": round(float(net.sum()), 2),
            "fees": round(float(sum(t["fees"] for t in trs)), 2),
            "grossTicksMean": round(float(np.mean([t["gross"] for t in trs])), 2),
            "absGrossTicksMean": round(float(np.mean([abs(t["gross"]) for t in trs])), 2)}


def load_days(out: str) -> list[dict]:
    res = []
    for fn in sorted(os.listdir(os.path.join(out, "days"))):
        if fn.endswith(".pkl"):
            with open(os.path.join(out, "days", fn), "rb") as fh:
                res.append(pickle.load(fh))
    return res


def cmd_report(a) -> int:
    import pulse_p1 as p1
    days = load_days(a.out)
    td = [d for d in days if not d["warmup"]]
    rep = {"study": "GENESIS Studie 6 (Batch, 1m-Cache)", "protocol": "docs/genesis/STUDY6_PROTOKOLL.md",
           "days": len(days), "tradedDays": len(td), "range": [days[0]["day"], days[-1]["day"]]}
    H = {}; pboot = {}; srs = {}
    for h in HYPS:
        r = {}
        for name in SLIPS:
            recs = [(d["day"], t) for d in td for t in d["hyp"][h][name]]
            r[name] = metrics([t for _, t in recs])
            if name == "S1":
                dn = np.array([sum(t["net"] for t in d["hyp"][h]["S1"]) for d in td], dtype=float)
                r["dayMetrics"] = p1.day_metrics(dn); r["_dn"] = dn
                r["byYear"] = {y: metrics([t for dd, t in recs if dd[:4] == y]) for y in ("2021", "2022", "2023", "2024")}
                r["bySide"] = {s: metrics([t for _, t in recs if t["side"] == sv]) for s, sv in (("long", 1), ("short", -1))}
                r["exitReasons"] = dict(sorted(defaultdict(int, {k: sum(1 for _, t in recs if t["reason"] == k)
                                                                for k in {t["reason"] for _, t in recs}}).items()))
                r["tradesPerDay"] = round(len(recs) / max(1, len(td)), 3)
        real = r["S1"].get("net", 0.0)
        cd = defaultdict(float); ct = defaultdict(float)
        for d in td:
            for s, v in d["hyp"][h]["CTRL"]["dir"].items():
                cd[s] += v
            for s, v in d["hyp"][h]["CTRL"]["time"].items():
                ct[s] += v
        p_dir = float(np.mean([v >= real for v in cd.values()])) if cd else float("nan")
        p_time = float(np.mean([v >= real for v in ct.values()])) if ct else float("nan")
        r["control"] = {"pDir": round(p_dir, 4), "pTime": round(p_time, 4), "pCtrl": round(max(p_dir, p_time), 4),
                        "dirMeanNet": round(float(np.mean(list(cd.values()))), 2) if cd else None,
                        "timeMeanNet": round(float(np.mean(list(ct.values()))), 2) if ct else None}
        pboot[h] = p1.block_boot_p(r["_dn"]) if r["S1"].get("trades", 0) else float("nan")
        sd = r["_dn"].std(ddof=1)
        srs[h] = float(r["_dn"].mean() / sd) if sd > 0 else float("nan")
        H[h] = r
    hp = p1.holm(pboot)
    n_prior = a.n_prior
    for h, r in H.items():
        s1 = r["S1"]; neg = sum(1 for y in r["byYear"].values() if y.get("trades", 0) and y.get("net", 0) < 0)
        gate = {"trades>=200": s1.get("trades", 0) >= 200, "pf>=1.10": (s1.get("pf") or 0) >= 1.10,
                "expectancy>0": (s1.get("expectancy") or 0) > 0, "netS2>0": (r["S2"].get("net") or 0) > 0,
                "controlP<0.10": not math.isnan(r["control"]["pCtrl"]) and r["control"]["pCtrl"] < 0.10,
                "holm<=0.20": not math.isnan(hp[h]) and hp[h] <= 0.20, "kill:negYears<2": neg < 2}
        r["gate"] = gate; r["pass"] = all(gate.values()); r["negYears"] = neg
        r["pBoot"] = round(float(pboot[h]), 4); r["pHolm"] = round(float(hp[h]), 4)
        r["daySharpe"] = round(srs[h], 4) if not math.isnan(srs[h]) else None
        r["dsr"] = {str(N): round(deflated_sharpe(r["_dn"], list(srs.values()), N), 4) for N in (n_prior + len(HYPS), n_prior + 18 + len(HYPS))}
    rep["hypotheses"] = {h: {"title": TITLES[h]} | {k: v for k, v in r.items() if not k.startswith("_")} for h, r in H.items()}
    rep["multipleTesting"] = {"batch": len(HYPS), "priorConfigurations": n_prior, "totalN": n_prior + len(HYPS),
                              "totalNInclStudy5Preselection": n_prior + 18 + len(HYPS), "holmOver": list(HYPS)}
    rep["survivors"] = [h for h, r in H.items() if r["pass"]]
    with open(os.path.join(a.out, "study6_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"],
                      "table": {h: {"trades": r["S1"].get("trades", 0), "pf": r["S1"].get("pf"), "net": r["S1"].get("net"),
                                    "netS2": r["S2"].get("net"), "pCtrl": r["control"]["pCtrl"], "holm": r["pHolm"],
                                    "negYears": r["negYears"], "pass": r["pass"]} for h, r in H.items()}}, indent=1, default=float))
    if a.log:
        import research_register as rr
        prm = {"protocol": "STUDY6_PROTOKOLL.md", "engine": "batch1m (1m-Balken)", "slip": "S1 primaer, S2 Gate"}
        for h, r in H.items():
            rr.log_experiment(f"STUDY6/{h}", "S6-M0", prm, rep["range"][0], rep["range"][1], "development",
                              {"trades": r["S1"].get("trades", 0), "net": r["S1"].get("net"), "pf": r["S1"].get("pf"),
                               "pControl": r["control"]["pCtrl"], "pHolm": r["pHolm"], "pass": r["pass"]})
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--start", default=DEV[0]); r.add_argument("--end", default=DEV[1])
    r.add_argument("--out", default=OUT)
    e = sub.add_parser("execcheck"); e.add_argument("--out", default=OUT)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    q.add_argument("--n-prior", type=int, default=38)
    a = ap.parse_args(argv)
    return {"run": cmd_run, "execcheck": cmd_execcheck, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    raise SystemExit(main())
