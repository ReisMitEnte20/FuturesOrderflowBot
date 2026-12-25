"""GENESIS Studie 30 - Kontext-Atlas NQ+ES (nur DEV, beschreibend/Entwicklung, KEIN Gate, keine Auswahl).

Frage (Nutzer 2026-12-25 nach den Verlust-GIFs 59/60 der Studie 26): Welche Kontextbausteine trennen gute von schlechten
Setups der Studie-26-Abfolge (Retest einer Kontextzone von aussen -> Heavy Absorption genau dort -> Live-Delta-Flip)?

Je Setup (alle vier S26-Varianten 0.4/0.6 x POS/Q25, Hauptauswertung 0.4|POS) wird kausal zum Entscheidungstrade k gemessen
(nur Trades <= k bzw. abgeschlossene Minuten/Kerzen vor k):
  * Ausdehnung/Timer (Bild 59: Flip zu spaet, Move schon gelaufen): Abstand Einstieg -> Zonenkante, Wartezeit seit Retest,
    Abstand zum VWAP und Tagesbewegung in ATR-Einheiten.
  * Hindernis vor dem Ziel (Bild 60: VWAP wenige Ticks vor dem Ziel): naechstes Level in Handelsrichtung (VWAP, laufender POC,
    Vortag H/T/S/VAH/VAL, Overnight H/T, Vorwoche, HVN 15/30/60/240/1440) in Ticks und in R.
  * Gewichtete POI-Haeufung an der Zone (vorab feste Gewichte, VWAP und Vortag H/T am staerksten).
  * Staerke von Absorption (Zellvolumen / Schwelle) und Flip (Min-Delta und Flip-Delta / Quantil).
  * Trend/Mehrfach-Zeitrahmen: 1-min-VWAP-Anteil (wie S26), 5-min-SuperTrend 14/1,7, Effizienzquote 60 min, ATR-Quote 15/120.
  * Regime: Vortages- und Overnight-Spanne gegen ATR20 (Tagesspannen der 20 Vortage), Initial-Balance-Ausbruch.
  * ES gleichzeitig: VWAP-Seite, Trendanteil, Effizienzquote, relative Staerke NQ-ES 30 min, SMT 15/30 min, letzte
    abgeschlossene 2RxV-Kerze (R = 2 x 1-Punkt-Raster = 8 ES-Ticks: Delta-Richtung, Min/Max-Delta gegen Quantil),
    ES-Orderflow der letzten 2 Minuten, ES an eigenem Level (Vortag, Overnight, VWAP).
Ergebnis je Setup EINZELN (keine Ueberlappungs-/Tagesgrenze): Ausstiege R2 und T60 genau wie Studie 26 (study14.execute,
S1 = 1 Tick Slippage, Kosten aus config/), dazu MFE/MAE 30/60 min ab Fill.
Setups kommen unveraendert aus study26.process_day (eingefroren); jeder Tag wird gegen die gespeicherten S26-Setups geprueft.
Protokoll: docs/genesis/STUDY30_PROTOKOLL.md (vor jedem Lauf eingefroren).
"""
from __future__ import annotations

import argparse
import json
import math
import os
import pickle
import sys
import time
from collections import deque

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import rangexv as rx  # noqa: E402
import study12 as s12  # noqa: E402
import study14 as s14  # noqa: E402
import study25 as s25  # noqa: E402
import study26 as s26  # noqa: E402
import xmarket as xm  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
DEV_A, DEV_B = s14.DEV_A, s14.DEV_B
OUT = os.environ.get("FOB_STUDY30_OUT", "A:/FOB-Data/_state/research/study30")
S26_DAYS = os.environ.get("FOB_STUDY26_DAYS", "A:/FOB-Data/_state/research/study26/days")
LOCK_NAME = "STUDY30_PROTOKOLL.lock.json"
CHUNKS = 4                       # wie der S26-Lauf (gleiche Aufwaermgrenzen -> identische Setups)

VARIANTS = tuple((q, f) for q in s26.QS for f in s26.FLIPS)
MAIN = (0.4, "POS")
EXITS = ("R2", "T60")
ES_PERIOD = 2                    # 2RxV
ES_SCALE = 4                     # 1-Punkt-Raster wie 4RxV
STACK_PAD = 8                    # Haeufung: Level innerhalb [unten - 8, oben + 8]
OBST_MIN = 2                     # Hindernis: Level mehr als 2 Ticks vor dem Einstieg
ES_LVL_TICKS = 4
ATR_DAYS = 20
WEIGHTS = {"VWAP": 2.0, "PD_HL": 2.0, "PD_C": 1.5, "PD_VA": 1.5, "ON": 1.5, "POC": 1.5, "H1440": 1.5, "PW": 1.0,
           "H240": 1.0, "H60": 1.0, "H30": 0.5, "H15": 0.5}
STRONG = 1.5                     # "starkes" Hindernis: Gewicht >= 1,5 (VWAP, Vortag, Overnight, POC, HVN 1440)
MID = 1.0                        # "mittleres" Hindernis: Gewicht >= 1 (zusaetzlich Vorwoche, HVN 240/60)

FEATURES = ("ext", "ext_R", "risk", "t_wait", "nbars", "room", "room_R", "room_mid_R", "room_strong_R", "vwap_front_R", "stack_w", "stack_n",
            "n_src", "cvol_rel", "dmin_rel", "flip_rel", "trend", "share_al", "st5_al", "er60", "atr_ratio", "vwap_ext_atr",
            "day_move_atr", "pd_range_rel", "on_range_rel", "tod", "ib_al",
            "es_vwap_al", "es_share_al", "es_er60", "rs30_al", "smt30_al", "smt15_al", "es_rb_al", "es_rb_ext_rel",
            "es_flow_al", "es_at_lvl")
CATEGORICAL = {"trend", "st5_al", "ib_al", "es_vwap_al", "smt30_al", "smt15_al", "es_rb_al", "es_at_lvl", "n_src"}


# --------------------------------------------------------------------------------------------- Bausteine (rein, testbar)
def minute_ohlc(p: np.ndarray, t: np.ndarray, s0: int) -> dict:
    """Minutenkerzen ab Sessionbeginn s0 (Index m = Minute [s0 + m*60 s, s0 + (m+1)*60 s)); leere Minuten = letzter Schluss."""
    if not len(p):
        z = np.zeros(0)
        return {"o": z, "h": z, "l": z, "c": z}
    m = np.maximum((t - s0) // MIN_NS, 0).astype(np.int64)
    M = int(m[-1]) + 1
    h = np.full(M, -np.inf); l = np.full(M, np.inf)
    np.maximum.at(h, m, p.astype(float)); np.minimum.at(l, m, p.astype(float))
    last = np.searchsorted(m, np.arange(M), "right") - 1
    first = np.searchsorted(m, np.arange(M), "left")
    c = p[np.maximum(last, 0)].astype(float)
    o = np.where(first < len(p), p[np.minimum(first, len(p) - 1)], c).astype(float)
    empty = ~np.isfinite(h)
    h = np.where(empty, c, h); l = np.where(empty, c, l); o = np.where(empty, c, o)
    return {"o": o, "h": h, "l": l, "c": c}


def done_minutes(s0: int, ts: int) -> int:
    """Anzahl abgeschlossener Minuten vor der laufenden Minute von ts."""
    return max(0, int((ts - s0) // MIN_NS))


def eff_ratio(c: np.ndarray, m: int, w: int = 60) -> float:
    """Effizienzquote der Schluesse c[m-1-w .. m-1] (nur abgeschlossene Minuten < m); NaN bei zu wenig Daten."""
    if m - 1 - w < 0 or m > len(c):
        return float("nan")
    x = c[m - 1 - w:m]
    path = float(np.abs(np.diff(x)).sum())
    return abs(float(x[-1] - x[0])) / path if path > 0 else 0.0


def atr_ratio(mb: dict, m: int, a: int = 15, b: int = 120) -> float:
    """ATR(15) / ATR(120) der True Range abgeschlossener Minuten < m."""
    if m - b - 1 < 0 or m > len(mb["c"]):
        return float("nan")
    h, l, c = mb["h"][:m], mb["l"][:m], mb["c"][:m]
    tr = np.maximum(h[1:] - l[1:], np.maximum(np.abs(h[1:] - c[:-1]), np.abs(l[1:] - c[:-1])))
    lb = float(tr[-b:].mean())
    return float(tr[-a:].mean()) / lb if lb > 0 else float("nan")


def atr1m(mb: dict, m: int, a: int = 15) -> float:
    if m - a - 1 < 0 or m > len(mb["c"]):
        return float("nan")
    h, l, c = mb["h"][:m], mb["l"][:m], mb["c"][:m]
    tr = np.maximum(h[1:] - l[1:], np.maximum(np.abs(h[1:] - c[:-1]), np.abs(l[1:] - c[:-1])))
    return float(tr[-a:].mean())


def obstacle(levels: list[tuple], price: int, side: int, gap: int = OBST_MIN, wmin: float = 0.0) -> tuple[float, str | None]:
    """Naechstes Level/Band in Handelsrichtung, dessen nahe Kante mehr als gap Ticks vor price liegt.
    levels: (unten, oben, Art, Gewicht). -> (Abstand in Ticks, Art) oder (inf, None)."""
    best, kind = math.inf, None
    for lo, hi, k, w in levels:
        if w < wmin:
            continue
        d = (lo - price) if side > 0 else (price - hi)
        if d > gap and d < best:
            best, kind = float(d), k
    return best, kind


def stack(levels: list[tuple], lo: int, hi: int, pad: int = STACK_PAD) -> tuple[float, int]:
    """Gewichtete Haeufung verschiedener Level-Arten, die [lo - pad, hi + pad] beruehren (je Art einmal, groesstes Gewicht)."""
    best = {}
    for a, b, k, w in levels:
        if b >= lo - pad and a <= hi + pad:
            best[k] = max(best.get(k, 0.0), w)
    return float(sum(best.values())), len(best)


def mfe_mae(p: np.ndarray, t: np.ndarray, entry_ts: int, fill: int, side: int, horizon_s: int) -> tuple[float, float]:
    """Groesste guenstige / unguenstige Bewegung in Ticks ab Fill bis entry_ts + horizon (Trades nach dem Fill)."""
    a = int(np.searchsorted(t, entry_ts, "left")); e = int(np.searchsorted(t, entry_ts + horizon_s * NS, "right"))
    if e <= a:
        return 0.0, 0.0
    seg = p[a:e].astype(np.int64)
    if side > 0:
        return float(seg.max() - fill), float(fill - seg.min())
    return float(fill - seg.min()), float(seg.max() - fill)


def tercile_edges(x: np.ndarray) -> tuple[float, float] | None:
    x = x[np.isfinite(x)]
    if len(x) < 30:
        return None
    return float(np.quantile(x, 1 / 3)), float(np.quantile(x, 2 / 3))


def classify(v: float, edges: tuple[float, float] | None) -> str:
    if v is None or not np.isfinite(v) or edges is None:
        return "NA"
    return "T1" if v <= edges[0] else ("T2" if v <= edges[1] else "T3")


# --------------------------------------------------------------------------------------------- Tageskontext
def mnq_levels(T, day: str, k: int, prev: dict | None, ctx: dict, zones: list[tuple], snap: dict, vw: np.ndarray,
               k930: int) -> list[tuple]:
    """Alle zum Zeitpunkt T.t[k] bekannten Level als (unten, oben, Art, Gewicht)."""
    ts = int(T.t[k]); L = []
    if prev is not None:
        for nm, kind in (("hi", "PD_HL"), ("lo", "PD_HL"), ("close", "PD_C"), ("vah", "PD_VA"), ("val", "PD_VA")):
            L.append((int(prev[nm]), int(prev[nm]), kind, WEIGHTS[kind]))
    if ts >= b6.et_ns(day, 9, 30) and k930 >= 100:
        for x in (int(T.p[:k930].max()), int(T.p[:k930].min())):
            L.append((x, x, "ON", WEIGHTS["ON"]))
    pw = ctx.get("pw")
    if pw:
        for nm in ("vah", "val", "poc"):
            x = int(pw[nm]); L.append((x, x, "PW", WEIGHTS["PW"]))
    if np.isfinite(vw[k]):
        x = int(round(float(vw[k]))); L.append((x, x, "VWAP", WEIGHTS["VWAP"]))
    poc = s26.running_poc(T, day, k)
    if poc is not None:
        L.append((int(poc), int(poc), "POC", WEIGHTS["POC"]))
    for kind, lo, hi, t_on, _ in zones:
        if kind.startswith("H") and t_on <= ts:
            L.append((int(lo), int(hi), kind, WEIGHTS[kind]))
    for (tf, _th), zs in snap.items():
        kind = f"H{tf}"
        for armed, bot, top, _di in zs:
            if armed <= ts:
                L.append((int(bot), int(top), kind, WEIGHTS[kind]))
    return L


class EsDay:
    """ES-Kontext eines Tages (nur lesend, kausal je Abfrage)."""

    def __init__(self, E, day: str, prev: dict | None, s0: int):
        self.E = E; self.day = day; self.s0 = s0
        self.vw = s26.rth_vwap(E, day)
        self.trend = s26.minute_trend(E, day, self.vw)
        self.mb = minute_ohlc(E.p, E.t, s0)
        sv = np.where(E.s > 0, E.v, np.where(E.s < 0, -E.v, 0)).astype(np.int64)
        self.csv = np.concatenate(([0], np.cumsum(sv)))
        bars = rx.build_session(E.p, E.v, E.s, E.t, ES_SCALE, ES_PERIOD) if E.n else []
        nb = len(bars)
        self.i0 = np.array([b.i0 for b in bars], np.int64)
        self.closed = np.array([b.closed_by != "session_end" for b in bars], bool)
        self.end_t = np.full(nb, np.iinfo(np.int64).max, np.int64)     # Abschlusszeit = Zeit des brechenden Trades
        if nb > 1:
            self.end_t[:-1] = E.t[self.i0[1:]]
        if nb:
            run = None
            i1 = np.concatenate((self.i0[1:], [E.n])) - 1
            cs = np.cumsum(sv); before = np.concatenate(([0], cs))[self.i0]
            bar_of = np.repeat(np.arange(nb), i1 - self.i0 + 1)
            run = cs - before[bar_of]
            self.delta = np.add.reduceat(sv, self.i0)
            self.dmin = np.minimum.reduceat(run, self.i0); self.dmax = np.maximum.reduceat(run, self.i0)
            ext = np.maximum(np.abs(self.dmin), np.abs(self.dmax)).astype(float)
            self.qext = s25.prev_quantile(ext, 0, 0.8)
        else:
            self.delta = self.dmin = self.dmax = np.zeros(0, np.int64); self.qext = np.zeros(0)
        k930 = int(np.searchsorted(E.t, b6.et_ns(day, 9, 30), "left"))
        self.k930 = k930
        self.lv = []
        if prev is not None:
            self.lv += [int(prev[nm]) for nm in ("hi", "lo", "close", "vah", "val")]
        self.on = (int(E.p[:k930].max()), int(E.p[:k930].min())) if k930 >= 100 else None

    def at(self, ts: int, side: int, pn: dict) -> dict:
        E = self.E
        i = int(np.searchsorted(E.t, ts, "right")) - 1
        out = {f: float("nan") for f in ("es_vwap_al", "es_share_al", "es_er60", "rs30_al", "smt30_al", "smt15_al", "es_rb_al",
                                        "es_rb_ext_rel", "es_flow_al", "es_at_lvl")}
        if i < 0:
            return out
        px = int(E.p[i]); v = self.vw[i]
        if np.isfinite(v):
            out["es_vwap_al"] = float(np.sign(px - v) * side)
        su, sd, nm = self.trend(ts)
        if nm > 0:
            out["es_share_al"] = su if side > 0 else sd
        m = done_minutes(self.s0, ts)
        out["es_er60"] = eff_ratio(self.mb["c"], m, 60)
        cn = pn["c"]
        if m - 31 >= 0 and m <= len(cn) and m <= len(self.mb["c"]):
            rn = math.log(cn[m - 1] / cn[m - 31]); re = math.log(self.mb["c"][m - 1] / self.mb["c"][m - 31])
            out["rs30_al"] = float(side * (rn - re) * 1e4)
        for look, key in ((30, "smt30_al"), (15, "smt15_al")):
            if m - look - 5 >= 0 and m <= len(cn) and m <= len(self.mb["c"]):
                hit = False
                for j in range(m - 5, m):                                   # Divergenz in den letzten 5 Minuten
                    if side > 0:
                        a_lo = pn["l"][j] < pn["l"][j - look:j].min(); b_lo = self.mb["l"][j] < self.mb["l"][j - look:j].min()
                        hit |= bool(a_lo != b_lo)
                    else:
                        a_hi = pn["h"][j] > pn["h"][j - look:j].max(); b_hi = self.mb["h"][j] > self.mb["h"][j - look:j].max()
                        hit |= bool(a_hi != b_hi)
                out[key] = 1.0 if hit else 0.0
        b = int(np.searchsorted(self.end_t, ts, "right")) - 1                # letzte abgeschlossene 2RxV-Kerze
        if b >= 0 and self.closed[b]:
            out["es_rb_al"] = float(np.sign(self.delta[b]) * side)
            q = self.qext[b] if b < len(self.qext) else float("nan")
            ext = -self.dmin[b] if side > 0 else self.dmax[b]                # Long: Verkaufsdruck in der Kerze (absorbiert?)
            if np.isfinite(q) and q > 0:
                out["es_rb_ext_rel"] = float(ext / q)
        if m >= 12:
            md = np.diff(self.csv[np.searchsorted(E.t, self.s0 + np.arange(m + 1) * MIN_NS, "left")])
            base = float(np.median(np.abs(md[:m]))) if m else 0.0
            if base > 0:
                out["es_flow_al"] = float(side * md[m - 2:m].sum() / base)
        lv = list(self.lv)
        if ts >= b6.et_ns(self.day, 9, 30) and self.on:
            lv += list(self.on)
        if np.isfinite(v):
            lv.append(int(round(float(v))))
        if lv:
            out["es_at_lvl"] = 1.0 if min(abs(px - x) for x in lv) <= ES_LVL_TICKS else 0.0
        return out


def ib_state(T, day: str, k: int, side: int) -> float:
    """Nach 10:30 ET: Initial Balance (09:30-10:30) in Handelsrichtung gebrochen +1, dagegen -1, beides/keins 0; davor NaN."""
    t1030 = b6.et_ns(day, 10, 30)
    if int(T.t[k]) < t1030:
        return float("nan")
    a = int(np.searchsorted(T.t, b6.et_ns(day, 9, 30), "left")); e = int(np.searchsorted(T.t, t1030, "left"))
    if e - a < 100:
        return float("nan")
    hi, lo = int(T.p[a:e].max()), int(T.p[a:e].min())
    seg = T.p[e:k + 1]
    up = bool(len(seg) and seg.max() > hi); dn = bool(len(seg) and seg.min() < lo)
    if up == dn:
        return 0.0
    return float(side if up else -side)


def setup_features(T, day: str, d: dict, B, levels: list[tuple], vw, mb: dict, s0: int, st_e, st_d, atr20: float,
                   rng_prev: float, on_rng: float, rth_open: int | None, es: EsDay | None) -> dict:
    k, side = int(d["k"]), int(d["side"]); px = int(T.p[k]); ts = int(T.t[k])
    lo, hi = int(d["lo"]), int(d["hi"])
    c = s14.cand(k, side, "R2", stop_px=d["struct"], stop_ticks=s26.STOP_TICKS, ref=T.p[k])
    risk = float(side * (px - (int(d["struct"]) - side * s26.STOP_TICKS)))
    f = {"k": k, "side": side, "ts": ts, "kind": d["kind"], "lo": lo, "hi": hi, "cand_ok": c is not None}
    f["ext"] = float(side * (px - (hi if side > 0 else lo)))
    f["risk"] = risk
    f["ext_R"] = f["ext"] / risk if risk > 0 else float("nan")
    f["t_wait"] = float((ts - int(B.t0[d["j"]])) / NS)
    f["nbars"] = float(d["g"] - d["j"])
    room, okind = obstacle(levels, px, side)
    rs, _ = obstacle(levels, px, side, wmin=STRONG)
    rm, _ = obstacle(levels, px, side, wmin=MID)
    f["room"] = room; f["obs_kind"] = okind
    f["room_R"] = room / risk if risk > 0 else float("nan")
    f["room_mid_R"] = rm / risk if risk > 0 else float("nan")
    f["room_strong_R"] = rs / risk if risk > 0 else float("nan")
    vf = float("nan")
    if np.isfinite(vw[k]):
        dv = side * (float(vw[k]) - px)
        vf = dv / risk if (dv > OBST_MIN and risk > 0) else math.inf
    f["vwap_front_R"] = vf
    f["stack_w"], f["stack_n"] = stack(levels, lo, hi)
    f["n_src"] = float(s26.popcount(int(d["bits"])))
    a = int(d["a"]); cpx, cvol = d["cell"]
    lim = max(float(B.thr[a]) if np.isfinite(B.thr[a]) else 0.0, float(s25.HA_VMIN))
    f["cvol_rel"] = float(cvol) / lim if lim > 0 else float("nan")
    qf = float(d["qf"])
    f["dmin_rel"] = abs(float(d["xmin"])) / qf if qf > 0 else float("nan")
    f["flip_rel"] = side * float(d["xk"]) / qf if qf > 0 else float("nan")
    f["trend"] = 1.0 if d["trend"] else 0.0
    su, sd_, nm = d["share"]
    f["share_al"] = float(su if side > 0 else sd_) if nm > 0 else float("nan")
    f["st5_al"] = float(s25.st_at(st_e, st_d, ts) * side)
    m = done_minutes(s0, ts)
    f["er60"] = eff_ratio(mb["c"], m, 60)
    f["atr_ratio"] = atr_ratio(mb, m)
    a1 = atr1m(mb, m)
    f["vwap_ext_atr"] = float(side * (px - float(vw[k])) / a1) if (np.isfinite(vw[k]) and a1 and a1 > 0) else float("nan")
    f["day_move_atr"] = float(side * (px - rth_open) / atr20) if (rth_open is not None and atr20 > 0) else float("nan")
    f["pd_range_rel"] = rng_prev / atr20 if (atr20 > 0 and np.isfinite(rng_prev)) else float("nan")
    f["on_range_rel"] = on_rng / atr20 if (atr20 > 0 and np.isfinite(on_rng)) else float("nan")
    f["tod"] = float((ts - b6.et_ns(day, 9, 30)) / MIN_NS)
    f["ib_al"] = ib_state(T, day, k, side)
    if es is not None:
        f.update(es.at(ts, side, mb))
    else:
        f.update({x: float("nan") for x in FEATURES if x.startswith("es_") or x in ("rs30_al", "smt30_al", "smt15_al")})
    return f


def outcomes(T, d: dict, tv: float, fee: float, flat: int) -> dict:
    k, side = int(d["k"]), int(d["side"])
    out = {}
    for ex in EXITS:
        c = s14.cand(k, side, ex, stop_px=d["struct"], stop_ticks=s26.STOP_TICKS, ref=T.p[k])
        if c is None:
            return {}
        r = s14.execute(T, [c], 1, tv, fee, flat, "S30")
        if not r:
            out[ex] = None; continue
        x = r[0]
        out[ex] = {"net": x["net"], "gross": x["gross"], "d": x["dist"], "R": x["gross"] / max(1, x["dist"]), "reason": x["reason"],
                   "entry_ts": x["entry_ts"], "exit_ts": x["exit_ts"], "fill": x["fill"]}
    base = out.get("R2") or out.get("T60")
    if base:
        for hz in (30, 60):
            mf, ma = mfe_mae(T.p, T.t, base["entry_ts"], base["fill"], side, hz * 60)
            out[f"mfe{hz}"] = mf; out[f"mae{hz}"] = ma
    return out


# --------------------------------------------------------------------------------------------- Lauf
def _guard_ok():
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 30 nicht eingefroren oder geaendert: {v}")
    s26._guard_ok()


def same_setups(mine: list[dict], stored: list[dict]) -> bool:
    key = lambda r: (int(r["k"]), int(r["side"]), r["kind"], int(r["lo"]), int(r["hi"]), int(r["struct"]), int(r["bits"]))
    return sorted(map(key, mine)) == sorted(map(key, stored))


def es_good(day: str) -> bool:
    return xm._status(xm.manifest("ES", day)) in bars1m.GOOD


def day_range(T) -> float:
    return float(T.p.max() - T.p.min()) if T.n else float("nan")


def process(g, warm: list[str], days: list[str], outdir: str, tag: str) -> None:
    tv, fee = b6._cost()
    st = s26.DayState()
    es_prev = None; es_prev_day = None
    rng = {"MNQ": deque(maxlen=ATR_DAYS), "ES": deque(maxlen=ATR_DAYS)}
    allk = warm + days
    for n, day in enumerate(allk):
        trade = n >= len(warm)
        pth = os.path.join(outdir, f"{day}.pkl")
        g.check(); t0 = time.time()
        T = s14._load_ticks(g, day)
        E = xm.load_ticks(g, "ES", day) if es_good(day) else None
        if trade and not os.path.exists(pth):
            prev = s25.prev_ok(st.prev, day); ctx = st.hist.ctx(day)
            snap = {key: [list(z) for z in st.hist.hvn.zones[key]] for key in ((240, 70), (1440, 80))}
            B, events, setups = s26.process_day(T, day, st)
            w = s25.windows(day); zones = s25.day_zones(T, day, prev, w)
            vw = s26.rth_vwap(T, day); s0 = bars1m.session_start_ns(day); flat = b6.flat_ns(day)
            mb = minute_ohlc(T.p, T.t, s0)
            st_e, st_d = s25.supertrend(T, s0)
            k930 = int(np.searchsorted(T.t, b6.et_ns(day, 9, 30), "left"))
            atr20 = float(np.mean(rng["MNQ"])) if len(rng["MNQ"]) == ATR_DAYS else float("nan")
            rng_prev = rng["MNQ"][-1] if rng["MNQ"] else float("nan")
            on_rng = float(T.p[:k930].max() - T.p[:k930].min()) if k930 >= 100 else float("nan")
            rth_open = int(T.p[k930]) if k930 < T.n else None
            esd = None
            if E is not None and E.n:
                ep = None
                if es_prev is not None and es_prev_day == s7_prev(day):
                    import rollguard
                    ep = es_prev if rollguard.same_contract("ES", es_prev_day, day) else None
                esd = EsDay(E, day, ep, s0)
            rows = {}
            stored = _stored_setups(day)
            check = {}
            for (q, fl) in VARIANTS:
                key = f"{q}|{fl}"
                lst = []
                for (k, side), d in sorted(setups[(q, fl)].items()):
                    lv = mnq_levels(T, day, int(k), prev, ctx, zones, snap, vw, k930)
                    f = setup_features(T, day, d, B, lv, vw, mb, s0, st_e, st_d, atr20, rng_prev, on_rng, rth_open, esd)
                    poc = s26.running_poc(T, day, int(k))
                    f["vpoc_near"] = poc is not None and abs(int(T.p[int(k)]) - poc) <= s26.VPOC_AVOID
                    f["out"] = outcomes(T, d, tv, fee, flat) if f["cand_ok"] else {}
                    lst.append(f)
                rows[key] = lst
                if stored is not None:
                    mine = [{"k": d["k"], "side": d["side"], "kind": d["kind"], "lo": d["lo"], "hi": d["hi"], "struct": d["struct"],
                             "bits": d["bits"]} for d in setups[(q, fl)].values()]
                    check[key] = same_setups(mine, stored.get(key, []))
            res = {"day": day, "rows": rows, "check": check, "es": esd is not None, "atr20": atr20}
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
            del esd
        else:
            B = st.step(T, day)[0]
        st.advance(T, day, B)
        rng["MNQ"].append(day_range(T))
        if E is not None and E.n:
            rng["ES"].append(day_range(E)); es_prev = s25.rth_summary(E, day); es_prev_day = day
        del T, E, B
        if n % 10 == 0:
            print(f"[{tag}] {day} {n + 1}/{len(allk)} {time.time() - t0:.2f}s", flush=True)


def s7_prev(day: str) -> str:
    import study7 as s7
    return s7.prev_trading_day(day)


def _stored_setups(day: str) -> dict | None:
    p = os.path.join(S26_DAYS, f"{day}.pkl")
    if not os.path.exists(p):
        return None
    with open(p, "rb") as fh:
        return pickle.load(fh).get("setups")


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    for ch in a.chunk:
        warm, days = s14._chunk_days(ch, CHUNKS, DEV)
        with rgd.ResearchGuard(f"study30-{ch}", f"GENESIS Studie 30 Kontext-Atlas Teil {ch + 1}/{CHUNKS}") as g:
            process(g, warm, days, out, f"run{ch}")
    print("RUN_DONE", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Auswertung
def load_rows(out: str, variant=MAIN) -> tuple[list[dict], dict]:
    key = f"{variant[0]}|{variant[1]}"
    rows, checks = [], {"days": 0, "ok": 0, "bad": []}
    for fn in sorted(os.listdir(os.path.join(out, "days"))):
        if not fn.endswith(".pkl"):
            continue
        with open(os.path.join(out, "days", fn), "rb") as fh:
            d = pickle.load(fh)
        checks["days"] += 1
        if d["check"] and all(d["check"].values()):
            checks["ok"] += 1
        elif d["check"]:
            checks["bad"].append(d["day"])
        for r in d["rows"].get(key, []):
            r = dict(r); r["day"] = d["day"]; rows.append(r)
    return rows, checks


def population(rows: list[dict]) -> list[dict]:
    """Wie S26 ANY|ANY: Kandidat gueltig (Stopabstand 4..60), VPOC-Meidung, beide Ausstiege ausgefuehrt."""
    return [r for r in rows if r["cand_ok"] and not r["vpoc_near"] and r["out"].get("R2") and r["out"].get("T60")]


def _stats(rs: list[dict], ex: str) -> dict:
    if not rs:
        return {"n": 0}
    R = np.array([r["out"][ex]["R"] for r in rs]); net = np.array([r["out"][ex]["net"] for r in rs])
    gw, gl = net[net > 0].sum(), -net[net < 0].sum()
    return {"n": len(rs), "meanR": round(float(R.mean()), 4), "sdR": round(float(R.std(ddof=1)) if len(R) > 1 else 0.0, 4),
            "net": round(float(net.sum()), 2), "pf": round(float(gw / gl), 3) if gl > 0 else None,
            "win": round(float((net > 0).mean()), 3)}


def _welch(a: np.ndarray, b: np.ndarray) -> float:
    if len(a) < 5 or len(b) < 5:
        return float("nan")
    va, vb = a.var(ddof=1) / len(a), b.var(ddof=1) / len(b)
    return float((a.mean() - b.mean()) / math.sqrt(va + vb)) if va + vb > 0 else float("nan")


def _ckey(c: str):
    try:
        return (0, float(c), "")
    except ValueError:
        return (1, 0.0, c)


def atlas(pop: list[dict]) -> dict:
    A = [r for r in pop if DEV_A[0] <= r["day"] <= DEV_A[1]]
    Bv = [r for r in pop if DEV_B[0] <= r["day"] <= DEV_B[1]]
    res = {"base": {h: {ex: _stats(x, ex) for ex in EXITS} for h, x in (("DEV-A", A), ("DEV-B", Bv))}, "features": {}}
    for f in FEATURES:
        vals_a = np.array([r.get(f, float("nan")) for r in A], float)
        if f in CATEGORICAL:
            edges = None
            cls = lambda v: "NA" if (v is None or not np.isfinite(v)) else f"{v:g}"
        else:
            fin = vals_a[np.isfinite(vals_a)]
            edges = tercile_edges(fin) if len(fin) else None
            cls = lambda v, e=edges: classify(v, e)
        per = {}
        for h, x in (("DEV-A", A), ("DEV-B", Bv)):
            groups = {}
            for r in x:
                groups.setdefault(cls(r.get(f, float("nan"))), []).append(r)
            per[h] = {c: {ex: _stats(g, ex) for ex in EXITS} for c, g in sorted(groups.items())}
        spread = {}
        for h, x in (("DEV-A", A), ("DEV-B", Bv)):
            groups = {}
            for r in x:
                groups.setdefault(cls(r.get(f, float("nan"))), []).append(r)
            keys = sorted((c for c in groups if c != "NA"), key=_ckey)
            if len(keys) < 2:
                continue
            lo_k, hi_k = keys[0], keys[-1]
            spread[h] = {}
            for ex in EXITS:
                a_ = np.array([r["out"][ex]["R"] for r in groups[hi_k]]); b_ = np.array([r["out"][ex]["R"] for r in groups[lo_k]])
                spread[h][ex] = {"hi": hi_k, "lo": lo_k, "diffR": round(float(a_.mean() - b_.mean()), 4), "t": round(_welch(a_, b_), 2)}
        cons = None
        if "DEV-A" in spread and "DEV-B" in spread:
            cons = all(np.sign(spread["DEV-A"][ex]["diffR"]) == np.sign(spread["DEV-B"][ex]["diffR"]) != 0 for ex in EXITS)
        res["features"][f] = {"edges": edges, "classes": per, "spread": spread, "sameSignBothHalvesBothExits": cons}
    return res


def cmd_report(a) -> int:
    rows, checks = load_rows(a.out)
    pop = population(rows)
    rep = {"study": "GENESIS Studie 30 - Kontext-Atlas NQ+ES (DEV, beschreibend)", "protocol": "docs/genesis/STUDY30_PROTOKOLL.md",
           "variant": f"{MAIN[0]}|{MAIN[1]}", "check": checks, "setups": len(rows), "population": len(pop),
           "esShare": round(float(np.mean([np.isfinite(r.get('es_vwap_al', float('nan'))) for r in pop])), 3) if pop else None,
           "atlas": atlas(pop)}
    with open(os.path.join(a.out, "study30_report.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"check": {k: v for k, v in checks.items() if k != "bad"}, "bad": checks["bad"][:10],
                      "setups": len(rows), "population": len(pop), "base": rep["atlas"]["base"]}, indent=1, default=float))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description="GENESIS Studie 30 - Kontext-Atlas NQ+ES")
    sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--chunk", type=int, nargs="+", required=True); r.add_argument("--out", default=OUT)
    r.set_defaults(fn=cmd_run)
    p = sub.add_parser("report"); p.add_argument("--out", default=OUT); p.set_defaults(fn=cmd_report)
    a = ap.parse_args(argv)
    return a.fn(a)


if __name__ == "__main__":
    raise SystemExit(main())
