"""GENESIS Studie 40 - Kontext-Modell: Orderflow- und POI-Ereignisse auf NQ und ES, bewertet im Tageskontext.
Genau EINE Hypothese: Ein vorab festgelegtes Gradient-Boosting-Modell (gbm40) sagt aus Ereignis + Kontext die
Bewegung in Ereignisrichtung voraus; gehandelt wird nur, wenn die Vorhersage die Kosten uebersteigt.
Protokoll docs/genesis/STUDY40_PROTOKOLL.md (vor jedem Lauf mit Renditen eingefroren).

Ereignisse je Instrument (1-s-Raster aus Studie 38, Entscheidungen 09:35-15:30 ET):
  sieben Orderflow-Familien aus Studie 38 (BURST, ABSORB, DIVERGE, SMT, LAG, IBX, VWAPX);
  LEVEL   = Beruehrung eines POI nach Annaeherung: PDH, PDL, PDC, Overnight-Hoch/-Tief, Eroeffnung, IB-Hoch/-Tief (ab 10:00), VWAP,
            Vortages-POC/-VAH/-VAL (Volumenprofil 09:30-16:00, 70 %), Overnight-POC; Preis war in den letzten 300 s mindestens
            max(4 Ticks, 0,05 ATR20) auf einer Seite; Richtung = Annaeherungsrichtung; je Level hoechstens alle 300 s;
  RECLAIM = gescheiterte Auktion: statisches Level nach Annaeherung durchbrochen (2 Ticks bis max(2 Ticks, 0,1 ATR20) darueber
            hinaus) und binnen 300 s um mindestens 1 Tick zurueckerobert; Ereignis in der Rueckeroberungs-Sekunde,
            Richtung = Rueckeroberungsrichtung;
  VWEXT   = ab 10:00 erstes Erreichen von 2 Sigma (volumengewichtete Streuung um den VWAP); Richtung = Ausdehnungsrichtung;
  ABSTOP  = Absorption am Kerzenextrem (Gruenauer): 1-min-Kerze markiert ein 30-min-Hoch, Delta der obersten zwei Ticks > 0 und
            Kerze schliesst rot -> Richtung -1 (gespiegelt: 30-min-Tief, Delta der untersten zwei Ticks < 0, gruen -> +1);
            Ereignis zum Kerzenschluss.
Kontext (kausal, nur Trades bis zur Entscheidungssekunde, gerichtete Groessen mal Ereignisrichtung):
  Tagesrichtung (Preis gegen Eroeffnung, VWAP, Vortagesschluss), Momentum 5/30/60 min, kum. Delta, Partnermarkt (ES/NQ) und
  Relativstaerke, Gap, Eroeffnung gegen Vortages-Value-Area, Anfangsspanne, Orderflow der Ereignissekunde, Volumen gegen
  Tageszeit-Median und gegen das 10-min-Hoch (Erschoepfung), VWAP-Abstand in Sigma, Lage in der Tagesspanne, Volatilitaet,
  Abstand zum naechsten Level, wievieltes Ereignis dieser Art heute, Uhrzeit, Wochentag, Familie/Level-Typ, Instrument,
  letzte geschlossene 1-min-Kerze (Delta an den obersten/untersten zwei Ticks, Koerper) im eigenen und im Partnermarkt,
  Abfolge/Confluence: je Familie Summe gleich- (+1) und gegengerichteter (-1) Ereignisse desselben Instruments in den letzten 180 s.
Handel: Vorhersage in Ticks > Kosten -> mit der Ereignisrichtung, < -Kosten -> dagegen; je Instrument eine Position;
Einstieg erster Trade ab Ereignis + 100 ms, Ausstieg nach 5/15/30 min (+100 ms, spaetestens Sessionende-Zeit),
1 Tick Slippage je Seite, 0,50 USD je Seite (Lucid). Walk-forward auf DEV; Gate mit Zufalls-Benchmark und doppelten Kosten;
dann einmal VAL (Freigabe des Nutzers 26.12.2026). Keine Orders, nur Forschung.

  python -I study40.py run --period DEV --chunk 0 1 2 3
  python -I study40.py walkforward
  python -I study40.py run --period VAL --chunk 0      NUR nach bestandenem Walk-forward-Gate
  python -I study40.py valtest
  python -I study40.py report
"""
from __future__ import annotations

import argparse
import datetime as dt
import json
import math
import os
import pickle
import sys
import time
import warnings
from collections import deque

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import batch1m as b6  # noqa: E402
import gbm40  # noqa: E402
import study35 as s35  # noqa: E402
import study38 as s38  # noqa: E402
import xmarket as xm  # noqa: E402

NS = b6.NS
NAN = float("nan")
OUT = os.environ.get("FOB_STUDY40_OUT", "A:/FOB-Data/_state/research/study40")
LOCK_NAME = "STUDY40_PROTOKOLL.lock.json"
STRATEGY = "S40-CONTEXT-MODEL"
CHUNKS = 4
DEV = s35.DEV
VAL = ("2024-07-01", "2024-12-31")
INSTR = tuple(s35.INSTR)                           # ("MNQ", "ES")
PARTNER = s38.PARTNER

# ------------------------------------------------------------------------------------------- Regeln (vorab fest)
NORM_DAYS = s38.NORM_DAYS
HORIZONS = (300, 900, 1800)
LEVELS = ("PDH", "PDL", "PDC", "ONH", "ONL", "OPEN", "IBH", "IBL", "VWAP", "PPOC", "PVAH", "PVAL", "ONPOC")
IB_LEVELS = ("IBH", "IBL")
FAMS = s38.FAMILIES + ("LEVEL", "RECLAIM", "VWEXT", "ABSTOP")
F_LEVEL, F_RECLAIM, F_VWEXT, F_ABSTOP = (FAMS.index(x) for x in ("LEVEL", "RECLAIM", "VWEXT", "ABSTOP"))
CANDLE_S, EXT_TICKS, ABS_LOOKBACK = 60, 1, 29
APPROACH_S, COOLDOWN_S = 300, 300
DELTA_MIN_TICKS, DELTA_ATR = 4.0, 0.05
RECLAIM_S = 300
SWEEP_MIN_TICKS, SWEEP_ATR = 2.0, 0.10
VA_SHARE = 0.70
VWEXT_Z = 2.0
EXH_S = 600
DIST_CAP = 5.0
TOUCH_CAP = 10
CONF_S = 180
FOLDS = (("2022-01-01", "2022-06-30"), ("2022-07-01", "2022-12-31"), ("2023-01-01", "2023-06-30"),
         ("2023-07-01", "2023-12-31"), ("2024-01-01", "2024-06-30"))
TRAIN_START = DEV[0]
GBM_PARAMS = dict(n_trees=200, lr=0.05, depth=3, min_leaf=400, n_bins=32, l2=1.0)
RIDGE_L = 0.01
WINSOR = (0.01, 0.99)
COST_STRESS = 2.0
BENCH_N, BENCH_SEED, BENCH_BATCH = 1000, 40, 100
BOOT_N = 2000
GATE = {"trades_min": 150, "t_min": 2.0, "folds_pos_min": 4, "bench_p_max": 0.05}
VAL_T = 1.65
LAT_NS, SLIP = s35.LAT_NS, s35.SLIP
FEATS = ([f"fam_{f}" for f in FAMS] + [f"lvl_{x}" for x in LEVELS] +
         ["instr", "d", "tod", "dow", "b_open", "b_vwap", "b_pdc", "mom5", "mom30", "mom60", "cd_norm",
          "p_b_open", "p_b_vwap", "p_mom30", "p_cd_norm", "p_agree", "rel_open", "rel_mom30", "gap", "open_va",
          "after_ib", "ib_dir", "ib_eff", "of_s30", "of_d60", "dp60", "v60_rel", "v60_tod", "v_exh", "vw_z",
          "rng_pos_d", "rng_ratio", "atr_pct", "dist_ahead", "dist_behind", "touchn",
          "top_d", "bot_d", "c1m", "p_top_d", "p_bot_d"] +
         [f"cf_{f}" for f in FAMS])


# ------------------------------------------------------------------------------------------- Kontext und Ereignisse
def profile(p: np.ndarray, v: np.ndarray) -> tuple[float, float, float]:
    """Volumenprofil in Tickaufloesung -> (POC, VAH, VAL). POC = Preis mit dem meisten Volumen (Gleichstand: tiefster Preis);
    Value Area = 70 % des Volumens, vom POC aus tickweise zur volumenstaerkeren Nachbarseite erweitert (Gleichstand: oben)."""
    if len(p) == 0:
        return NAN, NAN, NAN
    lo = int(p.min())
    h = np.bincount((np.asarray(p) - lo).astype(np.int64), weights=np.asarray(v, np.float64))
    poc = int(np.argmax(h)); a = b = poc; acc = float(h[poc]); target = VA_SHARE * float(h.sum())
    while acc < target and (a > 0 or b < len(h) - 1):
        up = float(h[b + 1]) if b < len(h) - 1 else -1.0
        dn = float(h[a - 1]) if a > 0 else -1.0
        if up >= dn:
            b += 1; acc += up
        else:
            a -= 1; acc += dn
    return float(lo + poc), float(lo + b), float(lo + a)


def day_ctx(T, G, day: str, hist, instr: str, same_contract=None) -> dict | None:
    """Eroeffnung, Overnight-Hoch/-Tief/-POC, Vortag (nur vorheriger Handelstag im selben Kontrakt: Hoch, Tief, Schluss, POC,
    VAH, VAL), ATR20, Median |Delta|, Tageszeit-Median des 60-s-Volumens, Wochentag."""
    if G is None or len(hist) < NORM_DAYS:
        return None
    t0 = b6.et_ns(day, 9, 30)
    i0 = int(np.searchsorted(T.t, t0, "left"))
    if i0 >= T.n:
        return None
    last = list(hist)[-NORM_DAYS:]
    atr = float(np.mean([h["range"] for h in last]))
    if not atr > 0:
        return None
    if same_contract is None:
        import rollguard
        same_contract = rollguard.same_contract
    import study7 as s7
    prev = last[-1]
    same = prev["day"] == s7.prev_trading_day(day) and bool(same_contract(instr, prev["day"], day))

    def pv(key: str) -> float:
        return float(prev.get(key, NAN)) if same else NAN
    vt = np.median(np.vstack([h["v60m"] for h in last]), axis=0) if all("v60m" in h for h in last) else None
    return {"open": float(T.p[i0]), "onh": float(T.p[:i0].max()) if i0 > 0 else NAN, "onl": float(T.p[:i0].min()) if i0 > 0 else NAN,
            "onpoc": profile(T.p[:i0], T.v[:i0])[0] if i0 > 0 else NAN,
            "pdh": pv("high"), "pdl": pv("low"), "pdc": pv("close"), "ppoc": pv("poc"), "pvah": pv("vah"), "pval": pv("val"),
            "atr": atr, "cdmed": max(float(np.median([h["cdabs"] for h in last])), 1.0), "vtod": vt,
            "dow": dt.date.fromisoformat(day).weekday()}


def day_record(T, G: dict, day: str) -> dict:
    """Tageswerte fuer kuenftige Tage: RTH-Hoch/-Tief/-Schluss (bis 16:00), Spanne, |kum. Delta|, Volumenprofil 09:30-16:00,
    60-s-Volumen zu jeder vollen Minute."""
    k = s38.GRID_S
    t0 = b6.et_ns(day, 9, 30)
    i0 = int(np.searchsorted(T.t, t0, "left")); i1 = int(np.searchsorted(T.t, t0 + k * NS, "right"))
    poc, vah, val = profile(T.p[i0:i1], T.v[i0:i1])
    return {"day": day, "high": float(G["RH"][k]), "low": float(G["RL"][k]), "close": float(G["P"][k]),
            "range": float(G["RH"][k] - G["RL"][k]), "cdabs": abs(float(G["CD"][k])), "poc": poc, "vah": vah, "val": val,
            "v60m": np.nan_to_num(G["V60"][::60]).astype(np.float32)}


def static_levels(cx: dict, G: dict) -> dict:
    def fin(x):
        return float(x) if np.isfinite(x) else NAN
    return {"PDH": cx["pdh"], "PDL": cx["pdl"], "PDC": cx["pdc"], "ONH": cx["onh"], "ONL": cx["onl"], "OPEN": cx["open"],
            "IBH": fin(G["ibh"]), "IBL": fin(G["ibl"]), "PPOC": cx.get("ppoc", NAN), "PVAH": cx.get("pvah", NAN),
            "PVAL": cx.get("pval", NAN), "ONPOC": cx.get("onpoc", NAN)}


def vw_sigma(T, G: dict) -> np.ndarray:
    """Volumengewichtete Standardabweichung des Preises um den VWAP seit 09:30, je Rastersekunde (Trades mit t <= Sekunde)."""
    i0 = int(np.searchsorted(T.t, G["t0"], "left"))
    idx = np.searchsorted(T.t, G["g"], "right")
    p = T.p[i0:].astype(np.float64); v = T.v[i0:].astype(np.float64)
    if len(p) == 0:
        return np.full(len(idx), NAN)
    x = p - p[0]
    cv = np.concatenate(([0.0], np.cumsum(v))); c1 = np.concatenate(([0.0], np.cumsum(v * x)))
    c2 = np.concatenate(([0.0], np.cumsum(v * x * x)))
    j = np.clip(idx - i0, 0, len(p))
    with np.errstate(invalid="ignore", divide="ignore"):
        m = c1[j] / cv[j]
        return np.sqrt(np.maximum(c2[j] / cv[j] - m * m, 0.0))


def _roll(a: np.ndarray, w: int, fn) -> np.ndarray:
    """fn ueber die w Werte VOR jedem Index (a[k-w:k]); NaN fuer k < w."""
    out = np.full(len(a), np.nan)
    if len(a) > w:
        v = np.lib.stride_tricks.sliding_window_view(a, w)[:-1]
        with warnings.catch_warnings():
            warnings.simplefilter("ignore", RuntimeWarning)
            out[w:] = fn(v, axis=1)
    return out


def _crossings(diff: np.ndarray, delta: float) -> tuple[np.ndarray, np.ndarray]:
    """Sekunden, in denen das Level nach Annaeherung (>= delta entfernt in den letzten 300 s) von unten bzw. oben erreicht wird."""
    n = len(diff)
    with np.errstate(invalid="ignore"):
        mn = _roll(diff, APPROACH_S, np.nanmin); mx = _roll(diff, APPROACH_S, np.nanmax)
        up = np.zeros(n, bool); dn = np.zeros(n, bool)
        up[1:] = (diff[:-1] < 0) & (diff[1:] >= 0) & (mn[1:] <= -delta)
        dn[1:] = (diff[:-1] > 0) & (diff[1:] <= 0) & (mx[1:] >= delta)
    return up, dn


def level_events(G: dict, lv: dict, atr: float, k0: int, k1: int) -> list[tuple[int, int, int]]:
    """(k, Richtung, Level-Code): Beruehrung nach Annaeherung, je Level hoechstens alle 300 s."""
    P = G["P"]; n = len(P); delta = max(DELTA_MIN_TICKS, DELTA_ATR * atr)
    out = []
    for code, name in enumerate(LEVELS):
        if name == "VWAP":
            L = G["VW"]
        else:
            v = lv.get(name, NAN)
            if not np.isfinite(v):
                continue
            L = np.full(n, float(v))
        a = max(k0, s38.K_IB + 1) if name in IB_LEVELS else max(k0, 1)
        with np.errstate(invalid="ignore"):
            up, dn = _crossings(P - L, delta)
        last = -10 ** 9
        for k in np.flatnonzero(up | dn):
            if k < a or k > k1 or k - last < COOLDOWN_S:
                continue
            out.append((int(k), 1 if up[k] else -1, code))
            last = int(k)
    return sorted(out)


def reclaim_events(G: dict, lv: dict, atr: float, k0: int, k1: int) -> list[tuple[int, int, int]]:
    """(k, Richtung, Level-Code): gescheiterte Auktion an einem statischen Level (siehe Modulkopf); je Level hoechstens alle 300 s."""
    P = G["P"]; n = len(P)
    delta = max(DELTA_MIN_TICKS, DELTA_ATR * atr); smax = max(SWEEP_MIN_TICKS, SWEEP_ATR * atr)
    out = []
    for code, name in enumerate(LEVELS):
        if name == "VWAP":
            continue
        v = lv.get(name, NAN)
        if not np.isfinite(v):
            continue
        diff = P - float(v)
        up, dn = _crossings(diff, delta)
        cand = []
        for b, s in [(int(b), 1) for b in np.flatnonzero(up)] + [(int(b), -1) for b in np.flatnonzero(dn)]:
            if name in IB_LEVELS and b <= s38.K_IB:
                continue
            w = s * diff[b:min(n, b + RECLAIM_S + 1)]           # Ausdehnung jenseits des Levels positiv
            back = np.flatnonzero(w <= -1)
            if len(back) == 0:
                continue
            ex = float(np.nanmax(w[:back[0]]))
            if SWEEP_MIN_TICKS <= ex <= smax:
                cand.append((b + int(back[0]), -s))
        last = -10 ** 9
        for r, d in sorted(cand):
            if r < k0 or r > k1 or r - last < COOLDOWN_S:
                continue
            out.append((r, d, code)); last = r
    return sorted(out)


def vwext_events(G: dict, k0: int, k1: int) -> list[tuple[int, int]]:
    """(k, Richtung): ab 10:00 Sekunde, in der |Preis - VWAP| erstmals wieder >= 2 Sigma ist; je Seite hoechstens alle 300 s."""
    VS = G["VS"]
    with np.errstate(invalid="ignore", divide="ignore"):
        z = np.where(VS > 0, (G["P"] - G["VW"]) / np.where(VS > 0, VS, 1.0), np.nan)
        up = np.zeros(len(z), bool); dn = np.zeros(len(z), bool)
        up[1:] = (z[:-1] < VWEXT_Z) & (z[1:] >= VWEXT_Z)
        dn[1:] = (z[:-1] > -VWEXT_Z) & (z[1:] <= -VWEXT_Z)
    out = []
    for arr, d in ((up, 1), (dn, -1)):
        last = -10 ** 9
        for k in np.flatnonzero(arr):
            if k <= s38.K_IB or k < k0 or k > k1 or k - last < COOLDOWN_S:
                continue
            out.append((int(k), d)); last = int(k)
    return sorted(out)


def candles(T, G: dict) -> dict:
    """1-min-Kerzen 09:30-16:00 (Trades in (Minutenbeginn, Minutenende]): Eroeffnung, Schluss, Hoch, Tief und Aggressor-Delta
    der Trades an den obersten bzw. untersten zwei Ticks der Kerze. Leere Kerzen: NaN bzw. 0."""
    edges = G["g"][::CANDLE_S]
    m = len(edges) - 1
    a = np.searchsorted(T.t, edges[:-1], "right"); b = np.searchsorted(T.t, edges[1:], "right")
    C = {x: np.full(m, NAN) for x in ("o", "c", "hi", "lo")}
    C["topD"] = np.zeros(m); C["botD"] = np.zeros(m)
    nz = np.flatnonzero(b > a)
    if len(nz) == 0:
        return C
    i0, i1 = int(a[nz[0]]), int(b[nz[-1]])
    p = T.p[i0:i1].astype(np.float64); sv = (T.s[i0:i1] * T.v[i0:i1]).astype(np.float64)
    st = a[nz] - i0
    C["hi"][nz] = np.maximum.reduceat(p, st); C["lo"][nz] = np.minimum.reduceat(p, st)
    C["o"][nz] = p[st]; C["c"][nz] = p[b[nz] - i0 - 1]
    mi = np.searchsorted(edges, T.t[i0:i1], "left") - 1
    C["topD"] = np.bincount(mi, weights=sv * (p >= C["hi"][mi] - EXT_TICKS), minlength=m)[:m]
    C["botD"] = np.bincount(mi, weights=sv * (p <= C["lo"][mi] + EXT_TICKS), minlength=m)[:m]
    return C


def abstop_events(C: dict, k0: int, k1: int) -> list[tuple[int, int]]:
    """(k, Richtung) zum Kerzenschluss: Absorption am Kerzenextrem (siehe Modulkopf)."""
    out = []
    for j in range(1, len(C["o"])):
        k = CANDLE_S * (j + 1)
        if k < k0 or k > k1 or not np.isfinite(C["o"][j]):
            continue
        ph, pl = C["hi"][max(0, j - ABS_LOOKBACK):j], C["lo"][max(0, j - ABS_LOOKBACK):j]
        ph, pl = ph[np.isfinite(ph)], pl[np.isfinite(pl)]
        if not len(ph):
            continue
        if C["c"][j] < C["o"][j] and C["topD"][j] > 0 and C["hi"][j] >= ph.max():
            out.append((k, -1))
        elif C["c"][j] > C["o"][j] and C["botD"][j] < 0 and C["lo"][j] <= pl.min():
            out.append((k, 1))
    return out


def day_rows(G: dict, Gp: dict | None, th: dict, thp: dict | None, cx: dict, k1: int) -> np.ndarray:
    """Alle Ereignisse eines Instruments: Zeilen (Familien-Code, Level-Code oder -1, k, Richtung), zeitlich sortiert."""
    rows = []
    ev = s38.day_events(G, Gp, th, thp, s38.K_START, k1)
    for fi, f in enumerate(s38.FAMILIES):
        rows += [(fi, -1, k, d) for k, d in ev[f]]
    lv = static_levels(cx, G)
    rows += [(F_LEVEL, code, k, d) for k, d, code in level_events(G, lv, cx["atr"], s38.K_START, k1)]
    rows += [(F_RECLAIM, code, k, d) for k, d, code in reclaim_events(G, lv, cx["atr"], s38.K_START, k1)]
    rows += [(F_VWEXT, -1, k, d) for k, d in vwext_events(G, s38.K_START, k1)]
    if "C1" in G:
        rows += [(F_ABSTOP, -1, k, d) for k, d in abstop_events(G["C1"], s38.K_START, k1)]
    rows.sort(key=lambda r: (r[2], r[0], r[1]))
    return np.array(rows, dtype=np.int64).reshape(-1, 4)


def features(G: dict, Gp: dict | None, cx: dict, cxp: dict | None, th: dict, rows: np.ndarray, instr_code: int,
             thp: dict | None = None) -> np.ndarray:
    """Merkmalsmatrix (Spalten = FEATS) zu den Ereigniszeilen; nur Zustand bis zur Ereignissekunde."""
    n = len(rows)
    X = np.zeros((n, len(FEATS)))
    if n == 0:
        return X
    col = {f: i for i, f in enumerate(FEATS)}
    fam, lvl, ks, d = rows[:, 0], rows[:, 1], rows[:, 2], rows[:, 3].astype(float)
    X[np.arange(n), fam] = 1.0
    hasl = lvl >= 0
    X[np.flatnonzero(hasl), len(FAMS) + lvl[hasl]] = 1.0
    atr = cx["atr"]; P = G["P"][ks]

    def put(name, v):
        X[:, col[name]] = np.nan_to_num(np.asarray(v, float), nan=0.0, posinf=0.0, neginf=0.0)
    with np.errstate(invalid="ignore", divide="ignore"):
        put("instr", np.full(n, instr_code)); put("d", d); put("tod", ks / 60.0); put("dow", np.full(n, cx.get("dow", 0)))
        bo = (P - cx["open"]) / atr * d; bv = (P - G["VW"][ks]) / atr * d
        put("b_open", bo); put("b_vwap", bv)
        put("b_pdc", (P - cx["pdc"]) / atr * d if np.isfinite(cx["pdc"]) else 0.0)
        m30 = (P - G["P"][np.maximum(ks - 1800, 0)]) / atr * d
        put("mom5", (P - G["P"][np.maximum(ks - 300, 0)]) / atr * d); put("mom30", m30)
        put("mom60", (P - G["P"][np.maximum(ks - 3600, 0)]) / atr * d)
        put("cd_norm", G["CD"][ks] / cx["cdmed"] * d)
        if Gp is not None and cxp is not None:
            Pp = Gp["P"][ks]; ap = cxp["atr"]
            pbo = (Pp - cxp["open"]) / ap * d; pbv = (Pp - Gp["VW"][ks]) / ap * d
            pm30 = (Pp - Gp["P"][np.maximum(ks - 1800, 0)]) / ap * d
            put("p_b_open", pbo); put("p_b_vwap", pbv); put("p_mom30", pm30); put("p_cd_norm", Gp["CD"][ks] / cxp["cdmed"] * d)
            put("p_agree", ((np.sign(np.nan_to_num(bv)) == np.sign(np.nan_to_num(pbv))) & (np.nan_to_num(bv) != 0)).astype(float))
            put("rel_open", bo - pbo); put("rel_mom30", m30 - pm30)
        put("gap", (cx["open"] - cx["pdc"]) / atr * d if np.isfinite(cx["pdc"]) else 0.0)
        vah, val = cx.get("pvah", NAN), cx.get("pval", NAN)
        va = (1.0 if cx["open"] > vah else (-1.0 if cx["open"] < val else 0.0)) if (np.isfinite(vah) and np.isfinite(val)) else 0.0
        put("open_va", va * d)
        aib = ks > s38.K_IB
        put("after_ib", aib.astype(float))
        p_ib = G["P"][s38.K_IB]; ibr = G["ibh"] - G["ibl"]
        put("ib_dir", np.sign(p_ib - cx["open"]) * d * aib)
        put("ib_eff", (abs(p_ib - cx["open"]) / ibr if (np.isfinite(ibr) and ibr > 0) else 0.0) * aib)
        put("of_s30", G["S30"][ks] / th["s30"] * d); put("of_d60", G["D60"][ks] / th["d60"] * d)
        put("dp60", G["dP60"][ks] / th["sd30"] * d); put("v60_rel", G["V60"][ks] / th["v60_hi"])
        vt = cx.get("vtod")
        if vt is not None:
            put("v60_tod", G["V60"][ks] / vt[np.minimum(ks // 60, len(vt) - 1)])
        V = G["V60"]; ex = np.zeros(n)
        for i, k in enumerate(ks):
            w = V[max(0, k - EXH_S):k + 1]; w = w[np.isfinite(w)]
            ex[i] = V[k] / w.max() if (len(w) and w.max() > 0 and np.isfinite(V[k])) else 0.0
        put("v_exh", ex)
        if "VS" in G:
            put("vw_z", (P - G["VW"][ks]) / G["VS"][ks] * d)
        rh, rl = G["RH"][ks], G["RL"][ks]; rng = rh - rl
        pos = np.where(rng > 0, (P - rl) / np.where(rng > 0, rng, 1.0), 0.5)
        put("rng_pos_d", np.where(d > 0, pos, 1.0 - pos)); put("rng_ratio", rng / atr); put("atr_pct", atr / P)
        lv = static_levels(cx, G)
        cols = []
        for name in LEVELS:
            if name == "VWAP":
                cols.append(G["VW"][ks])
            elif name in IB_LEVELS:
                cols.append(np.where(aib, lv[name], np.nan))
            else:
                cols.append(np.full(n, lv[name]))
        dif = (np.column_stack(cols) - P[:, None]) * d[:, None] / atr
        ahead = np.where(dif > 0, dif, np.inf).min(axis=1); behind = np.where(dif <= 0, -dif, np.inf).min(axis=1)
        put("dist_ahead", np.minimum(ahead, DIST_CAP)); put("dist_behind", np.minimum(behind, DIST_CAP))
        j = ks // CANDLE_S - 1                                   # letzte bis zur Ereignissekunde geschlossene 1-min-Kerze
        if "C1" in G:
            C = G["C1"]; jj = np.clip(j, 0, len(C["o"]) - 1); okj = j >= 0
            put("top_d", np.where(okj, C["topD"][jj], 0.0) / th["d60"] * d); put("bot_d", np.where(okj, C["botD"][jj], 0.0) / th["d60"] * d)
            put("c1m", np.where(okj, C["c"][jj] - C["o"][jj], 0.0) / atr * d)
        if Gp is not None and "C1" in Gp and thp is not None:
            C = Gp["C1"]; jj = np.clip(j, 0, len(C["o"]) - 1); okj = j >= 0
            put("p_top_d", np.where(okj, C["topD"][jj], 0.0) / thp["d60"] * d); put("p_bot_d", np.where(okj, C["botD"][jj], 0.0) / thp["d60"] * d)
    seen: dict[tuple[int, int], int] = {}
    tn = np.zeros(n)
    for i in range(n):
        key = (int(fam[i]), int(lvl[i]))
        tn[i] = min(seen.get(key, 0), TOUCH_CAP)
        seen[key] = seen.get(key, 0) + 1
    X[:, col["touchn"]] = tn
    c0 = col[f"cf_{FAMS[0]}"]
    for i in range(n):                                  # Abfolge: andere Ereignisse in [k - 180 s, k], gleiche Sekunde eingeschlossen
        for j in np.flatnonzero((ks >= ks[i] - CONF_S) & (ks <= ks[i])):
            if j != i:
                X[i, c0 + fam[j]] += d[j] * d[i]
    return X


def outcomes(T, G: dict, ks: np.ndarray, flat: int) -> tuple[np.ndarray, ...]:
    """Einstieg erster Trade ab Ereignis + 100 ms; je Dauer Ausstieg erster Trade ab min(Einstieg + Dauer, flat) + 100 ms.
    -> (gueltig, te, pe, tx[n,3], px[n,3])"""
    ts = G["g"][ks]
    i = np.searchsorted(T.t, ts + LAT_NS, "left")
    ok = i < T.n
    ii = np.minimum(i, T.n - 1)
    te = T.t[ii]; pe = T.p[ii]
    ok &= te < flat
    tx = np.zeros((len(ks), len(HORIZONS)), np.int64); px = np.zeros((len(ks), len(HORIZONS)), np.int64)
    for h, H in enumerate(HORIZONS):
        j = np.minimum(np.searchsorted(T.t, np.minimum(te + H * NS, flat) + LAT_NS, "left"), T.n - 1)
        tx[:, h] = T.t[j]; px[:, h] = T.p[j]
    return ok, te, pe, tx, px


# ------------------------------------------------------------------------------------------- Lauf
def _verify_lock() -> None:
    import research_register as rr
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 40 nicht eingefroren oder geaendert: {v}")


def _days(period: str) -> tuple[list[str], list[str]]:
    """(Vorlauf, Handelstage). VAL: Vorlauf = die letzten 20 gemeinsamen DEV-Tage."""
    if period == "DEV":
        return [], xm.common_days("MNQ", "ES", DEV[0], DEV[1])
    dev = xm.common_days("MNQ", "ES", DEV[0], DEV[1])
    return dev[-NORM_DAYS:], xm.common_days("MNQ", "ES", VAL[0], VAL[1])


def _guard_period(period: str) -> None:
    import research_register as rr
    _verify_lock()
    if period == "DEV":
        rr.check_use(DEV[0], DEV[1], "development")
        return
    wf = s35.load_json(os.path.join(OUT, "wf.json"))
    if not (wf and wf.get("selected") is not None):
        raise rr.RegisterViolation("VAL nur nach bestandenem Walk-forward-Gate - fail closed")
    rr.check_use(VAL[0], VAL[1], "validation")


def chunk_days(k: int, n: int, days: list[str]) -> tuple[list[str], list[str]]:
    sz = math.ceil(len(days) / n); mine = days[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = days.index(mine[0])
    return days[max(0, j - NORM_DAYS):j], mine


def process(g, warm: list[str], days: list[str], outdir: str, tag: str, period: str) -> None:
    lo = DEV[0] if period == "DEV" else xm.common_days("MNQ", "ES", DEV[0], DEV[1])[-NORM_DAYS]
    hi = DEV[1] if period == "DEV" else VAL[1]
    h38 = {k: deque(maxlen=NORM_DAYS) for k in INSTR}
    hday = {k: deque(maxlen=NORM_DAYS) for k in INSTR}
    cost = {k: s35.cost(k) for k in INSTR}
    for n, day in enumerate(warm + days):
        if not (lo <= day <= hi):
            raise RuntimeError(f"Tag {day} ausserhalb {period} - Abbruch (fail closed)")
        trade = n >= len(warm)
        pth = os.path.join(outdir, f"{day}.pkl")
        g.check(); t0 = time.time()
        T = {k: xm.load_ticks(g, k, day) for k in INSTR}
        G = {k: s38.grid(T[k], day) for k in INSTR}
        for k in INSTR:
            if G[k] is not None:
                G[k]["VS"] = vw_sigma(T[k], G[k]); G[k]["C1"] = candles(T[k], G[k])
        if trade and not os.path.exists(pth):
            th = {k: s38.thresholds(h38[k]) for k in INSTR}
            cx = {k: day_ctx(T[k], G[k], day, hday[k], k) for k in INSTR}
            flat = b6.flat_ns(day)
            k1 = min(s38.K_END, s38.k_flat(day) - 60)
            res = {"day": day, "period": period, "instr": {}}
            for ic, k in enumerate(INSTR):
                pk = PARTNER[k]
                if G[k] is None or th[k] is None or cx[k] is None:
                    res["instr"][k] = {"ok": False}
                    continue
                rows = day_rows(G[k], G[pk], th[k], th[pk], cx[k], k1)
                X = features(G[k], G[pk], cx[k], cx[pk], th[k], rows, ic, th[pk])
                ok, te, pe, tx, px = outcomes(T[k], G[k], rows[:, 2], flat) if len(rows) else (np.zeros(0, bool),) * 5
                res["instr"][k] = {"ok": True, "rows": rows[ok], "X": X[ok].astype(np.float32), "te": te[ok], "pe": pe[ok],
                                   "tx": tx[ok], "px": px[ok], "atr": cx[k]["atr"], "tv": cost[k][0], "fee": cost[k][1]}
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
        ke = min(s38.K_END, s38.k_flat(day))
        for k in INSTR:
            if G[k] is not None:
                h38[k].append(s38.day_stats(G[k], ke)); hday[k].append(day_record(T[k], G[k], day))
        del T, G
        if n % 20 == 0:
            print(f"[{tag}] {day} {n + 1}/{len(warm) + len(days)} {time.time() - t0:.2f}s", flush=True)


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_period(a.period)
    warm0, days = _days(a.period)
    outdir = os.path.join(OUT, a.period.lower()); os.makedirs(outdir, exist_ok=True)
    n = CHUNKS if a.period == "DEV" else 1
    for ch in a.chunk:
        warm, mine = chunk_days(ch, n, days)
        if a.period == "VAL" and ch == 0:
            warm = warm0 + warm
        with rgd.ResearchGuard(f"study40-{a.period.lower()}-{ch}", f"GENESIS Studie 40 {a.period} Teil {ch + 1}/{n}") as g:
            process(g, warm, mine, outdir, f"{a.period}{ch}", a.period)
    return 0


# ------------------------------------------------------------------------------------------- Modell, Handel, Auswertung
def load_table(period: str) -> dict:
    d = os.path.join(OUT, period.lower())
    parts = {x: [] for x in ("day", "instr", "fam", "lvl", "k", "d", "te", "pe", "tx", "px", "atr", "tv", "fee", "X")}
    if os.path.isdir(d):
        for fn in sorted(os.listdir(d)):
            if not fn.endswith(".pkl"):
                continue
            with open(os.path.join(d, fn), "rb") as f:
                r = pickle.load(f)
            for ic, k in enumerate(INSTR):
                x = r["instr"].get(k, {})
                if not x.get("ok") or len(x["rows"]) == 0:
                    continue
                m = len(x["rows"])
                parts["day"].append(np.full(m, r["day"])); parts["instr"].append(np.full(m, ic))
                parts["fam"].append(x["rows"][:, 0]); parts["lvl"].append(x["rows"][:, 1]); parts["k"].append(x["rows"][:, 2])
                parts["d"].append(x["rows"][:, 3]); parts["te"].append(x["te"]); parts["pe"].append(x["pe"])
                parts["tx"].append(x["tx"]); parts["px"].append(x["px"]); parts["atr"].append(np.full(m, x["atr"]))
                parts["tv"].append(np.full(m, x["tv"])); parts["fee"].append(np.full(m, x["fee"])); parts["X"].append(x["X"])
    if not parts["day"]:
        return {"n": 0}
    tab = {k: np.concatenate(v) for k, v in parts.items()}
    tab["n"] = len(tab["day"])
    return tab


def label(tab: dict, hi: int) -> np.ndarray:
    """Brutto-Bewegung in Ereignisrichtung nach Dauer hi, in ATR20-Einheiten."""
    return tab["d"] * (tab["px"][:, hi] - tab["pe"]) / tab["atr"]


def _winsor(y: np.ndarray) -> np.ndarray:
    lo, hi = np.quantile(y, WINSOR)
    return np.clip(y, lo, hi)


def fit_predict(Xtr: np.ndarray, ytr: np.ndarray, Xte: np.ndarray) -> np.ndarray:
    return gbm40.GBM(**GBM_PARAMS).fit(Xtr, _winsor(ytr)).predict(Xte)


def ridge_fit_predict(Xtr: np.ndarray, ytr: np.ndarray, Xte: np.ndarray) -> np.ndarray:
    """Lineare Vergleichsbasis (nur beschreibend): standardisierte Merkmale, Ridge mit lambda = 0,01 * n."""
    Xtr = np.asarray(Xtr, np.float64); Xte = np.asarray(Xte, np.float64); y = _winsor(ytr)
    mu = Xtr.mean(axis=0); sd = Xtr.std(axis=0); sd[sd == 0] = 1.0
    A = (Xtr - mu) / sd
    w = np.linalg.solve(A.T @ A + RIDGE_L * len(A) * np.eye(A.shape[1]), A.T @ (y - y.mean()))
    return y.mean() + ((Xte - mu) / sd) @ w


def walk_forward(tab: dict, hi: int, model: str = "gbm") -> tuple[np.ndarray, list]:
    """Vorhersagen nur fuer Zeilen in den fuenf Testhalbjahren; Training nur auf Tagen vor dem jeweiligen Halbjahr.
    -> (Vorhersagen, Merkmalswichtigkeit je Halbjahr oder None)"""
    pred = np.full(tab["n"], np.nan); imps = []
    y = label(tab, hi)
    for a, z in FOLDS:
        tr = (tab["day"] >= TRAIN_START) & (tab["day"] < a); te = (tab["day"] >= a) & (tab["day"] <= z)
        if tr.sum() < 2 * GBM_PARAMS["min_leaf"] or te.sum() == 0:
            imps.append(None)
            continue
        if model == "ridge":
            pred[te] = ridge_fit_predict(tab["X"][tr], y[tr], tab["X"][te]); imps.append(None)
        else:
            m = gbm40.GBM(**GBM_PARAMS).fit(tab["X"][tr], _winsor(y[tr]))
            pred[te] = m.predict(tab["X"][te]); imps.append(m.importance())
    return pred, imps


def cost_ticks(tv: float, fee: float) -> float:
    return 2 * SLIP + 2 * fee / tv


def simulate(tab: dict, pred: np.ndarray, hi: int) -> list[dict]:
    """Je Tag und Instrument zeitlich: Vorhersage * ATR > Kosten -> mit Richtung, < -Kosten -> dagegen; eine Position."""
    trades = []
    idx = np.flatnonzero(np.isfinite(pred))
    order = idx[np.lexsort((tab["fam"][idx], tab["k"][idx], tab["instr"][idx], tab["day"][idx]))]
    busy: dict[tuple[str, int], int] = {}
    for i in order:
        key = (str(tab["day"][i]), int(tab["instr"][i]))
        if tab["te"][i] < busy.get(key, -1):
            continue
        tv, fee = float(tab["tv"][i]), float(tab["fee"][i])
        p = float(pred[i]) * float(tab["atr"][i]); c = cost_ticks(tv, fee)
        if p > c:
            side = int(tab["d"][i])
        elif p < -c:
            side = -int(tab["d"][i])
        else:
            continue
        g = side * int(tab["px"][i, hi] - tab["pe"][i])
        trades.append({"i": int(i), "day": key[0], "instr": INSTR[key[1]], "fam": FAMS[int(tab["fam"][i])], "side": side,
                       "mode": "CONT" if side == int(tab["d"][i]) else "REV", "grossTicks": g,
                       "net": (g - 2 * SLIP) * tv - 2 * fee, "net2": (g - 2 * SLIP * COST_STRESS) * tv - 2 * fee * COST_STRESS,
                       "atr": float(tab["atr"][i]), "exit": int(tab["tx"][i, hi])})
        busy[key] = int(tab["tx"][i, hi])
    return trades


def day_series(trades: list[dict], instr: tuple = INSTR, lo: str = "0000", hi: str = "9999") -> list[tuple[str, float, int]]:
    acc: dict[str, list] = {}
    for t in trades:
        if t["instr"] in instr and lo <= t["day"] <= hi:
            a = acc.setdefault(t["day"], [0.0, 0]); a[0] += t["net"]; a[1] += 1
    return [(d, v[0], v[1]) for d, v in sorted(acc.items())]


def evaluate(trades: list[dict]) -> dict:
    st = s35.stats(day_series(trades))
    per = {k: s35.stats(day_series(trades, (k,))) for k in INSTR}
    folds = [s35.stats(day_series(trades, lo=a, hi=z)) for a, z in FOLDS]
    return {"all": st, "perInstr": per, "folds": folds}


def stressed(trades: list[dict]) -> dict:
    """Dieselben Trades mit doppelten Kosten (Slippage und Gebuehr)."""
    return s35.stats(day_series([{**t, "net": t["net2"]} for t in trades]))


def _period_index(days: np.ndarray, periods) -> np.ndarray:
    out = np.full(len(days), -1)
    for j, (a, z) in enumerate(periods):
        out[(days >= a) & (days <= z)] = j
    return out


def bench(tab: dict, pred: np.ndarray, trades: list[dict], hi: int, periods, n: int = BENCH_N, seed: int = BENCH_SEED) -> dict:
    """Zufalls-Benchmark: je Modell-Trade ein zufaelliges Ereignis (mit Vorhersage) desselben Instruments und Zeitabschnitts,
    gleiche Seite, Dauer und Kosten; 1000 Wiederholungen. p = Anteil der Wiederholungen mit Mittel je Trade >= Modell."""
    if not trades:
        return {"modelMeanNet": None, "nullMean": None, "nullQ95": None, "p": 1.0}
    rng = np.random.default_rng(seed)
    per = _period_index(tab["day"], periods); fin = np.isfinite(pred)
    real = float(np.mean([t["net"] for t in trades]))
    groups: dict[tuple[int, int], list[int]] = {}
    for t in trades:
        groups.setdefault((int(tab["instr"][t["i"]]), int(per[t["i"]])), []).append(t["side"])
    tot = np.zeros(n)
    for (ic, pj), ss in sorted(groups.items()):
        pool = np.flatnonzero((tab["instr"] == ic) & (per == pj) & fin)
        ss = np.array(ss, dtype=np.int64)
        for b0 in range(0, n, BENCH_BATCH):
            b1 = min(n, b0 + BENCH_BATCH)
            j = pool[rng.integers(0, len(pool), size=(b1 - b0, len(ss)))]
            g = ss[None, :] * (tab["px"][j, hi] - tab["pe"][j])
            tot[b0:b1] += ((g - 2 * SLIP) * tab["tv"][j] - 2 * tab["fee"][j]).sum(axis=1)
    null = tot / len(trades)
    return {"modelMeanNet": round(real, 3), "nullMean": round(float(null.mean()), 3), "nullQ95": round(float(np.quantile(null, 0.95)), 3),
            "p": float((1 + int(np.sum(null >= real))) / (1 + n))}


def deciles(tab: dict, pred: np.ndarray, hi: int) -> list[dict]:
    """Beschreibend: jede Zeile mit Vorhersage gehandelt (Seite = Vorzeichen der Vorhersage mal Richtung, ohne Positionsgrenze);
    Netto je Dezil von |Vorhersage in Ticks|. Bei echtem Koennen steigt das Netto mit dem Dezil."""
    i = np.flatnonzero(np.isfinite(pred))
    if len(i) < 10:
        return []
    p = pred[i] * tab["atr"][i]
    g = np.sign(p) * tab["d"][i] * (tab["px"][i, hi] - tab["pe"][i])
    net = (g - 2 * SLIP) * tab["tv"][i] - 2 * tab["fee"][i]
    q = np.quantile(np.abs(p), np.linspace(0, 1, 11))
    b = np.clip(np.searchsorted(q, np.abs(p), "right") - 1, 0, 9)
    return [{"decile": j + 1, "n": int((b == j).sum()), "absPredTicksFrom": round(float(q[j]), 2),
             "meanNetUsd": round(float(net[b == j].mean()), 3) if (b == j).any() else None} for j in range(10)]


def boot_ci(trades: list[dict], n: int = BOOT_N, seed: int = BENCH_SEED) -> list | None:
    """Beschreibend: 90-%-Intervall des mittleren Tages-Netto (Bootstrap ueber Handelstage)."""
    s = np.array([v for _, v, _ in day_series(trades)])
    if len(s) < 10:
        return None
    m = s[np.random.default_rng(seed).integers(0, len(s), size=(n, len(s)))].mean(axis=1)
    return [round(float(np.quantile(m, 0.05)), 2), round(float(np.quantile(m, 0.95)), 2)]


def splits(trades: list[dict]) -> dict:
    """Beschreibend: Netto nach Long/Short, CONT/REV und Volatilitaet (ATR20 ueber/unter dem Median der Trades je Instrument)."""
    out: dict[str, list] = {}

    def add(key, t):
        x = out.setdefault(key, [0, 0.0]); x[0] += 1; x[1] += t["net"]
    med = {k: float(np.median([t["atr"] for t in trades if t["instr"] == k])) for k in INSTR if any(t["instr"] == k for t in trades)}
    for t in trades:
        add("long" if t["side"] > 0 else "short", t); add(t["mode"], t)
        add("volHigh" if t["atr"] > med[t["instr"]] else "volLow", t)
    return {k: [v[0], round(v[1], 2)] for k, v in sorted(out.items())}


def gate(ev: dict, stress: dict, bn: dict) -> dict:
    """Walk-forward-Gate: >= 150 Trades, Tages-t >= 2,0, Netto > 0 auf MNQ und MES, >= 4 von 5 Halbjahren positiv,
    Netto > 0 auch mit doppelten Kosten, Zufalls-Benchmark geschlagen (p <= 0,05)."""
    st = ev["all"]
    c = {"trades": st.get("trades", 0) >= GATE["trades_min"], "t": (st.get("tDay") or -99) >= GATE["t_min"],
         "each_instr_pos": all(ev["perInstr"][k].get("netUsd", -1) > 0 for k in INSTR),
         "folds_pos": sum(1 for f in ev["folds"] if f.get("netUsd", 0) > 0) >= GATE["folds_pos_min"],
         "stress_net_pos": stress.get("netUsd", -1) > 0, "beats_random": bn["p"] <= GATE["bench_p_max"]}
    return {"criteria": c, "passed": all(c.values())}


def choose(results: dict) -> int | None:
    """Dauer mit bestandenem Gate und hoechstem Tages-t (Gleichstand: kuerzere Dauer); sonst None."""
    ok = [(-(r["eval"]["all"].get("tDay") or -99), H) for H, r in results.items() if r["gate"]["passed"]]
    return min(ok)[1] if ok else None


def val_verdict(ev: dict, stress: dict) -> dict:
    st = ev["all"]
    c = {"mean_pos": st.get("meanDayUsd", -1) > 0, "t": (st.get("tDay") or -99) >= VAL_T,
         "each_instr_pos": all(ev["perInstr"][k].get("netUsd", -1) > 0 for k in INSTR), "stress_net_pos": stress.get("netUsd", -1) > 0}
    return {"criteria": c, "passed": all(c.values())}


def _complete(period: str) -> bool:
    _, days = _days(period)
    d = os.path.join(OUT, period.lower())
    have = {fn[:-4] for fn in os.listdir(d) if fn.endswith(".pkl")} if os.path.isdir(d) else set()
    missing = [x for x in days if x not in have]
    if missing:
        print(f"{period} unvollstaendig: {len(missing)} Tage fehlen (z. B. {missing[:3]})")
    return not missing


def _now() -> str:
    return time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())


def _top(imp, k: int = 10) -> list | None:
    return None if imp is None else [FEATS[j] for j in np.argsort(-imp)[:k] if imp[j] > 0]


def cmd_walkforward(a) -> int:
    import research_register as rr
    _verify_lock()
    p = os.path.join(OUT, "wf.json")
    if os.path.exists(p):
        print("Walk-forward existiert bereits (fail closed)")
        return 2
    if not _complete("DEV"):
        return 2
    tab = load_table("DEV")
    res, preds = {}, {}
    for hi, H in enumerate(HORIZONS):
        pr, imps = walk_forward(tab, hi); preds[H] = pr
        tr = simulate(tab, pr, hi)
        ev = evaluate(tr); st2 = stressed(tr); bn = bench(tab, pr, tr, hi, FOLDS)
        prr, _ = walk_forward(tab, hi, "ridge")
        evr = evaluate(simulate(tab, prr, hi))
        res[H] = {"eval": ev, "stress": st2, "bench": bn, "gate": gate(ev, st2, bn), "nPred": int(np.isfinite(pr).sum()),
                  "deciles": deciles(tab, pr, hi), "bootDayMean90": boot_ci(tr), "splits": splits(tr),
                  "importanceByFold": [_top(x) for x in imps],
                  "ridge": {"all": evr["all"], "perInstr": {k: evr["perInstr"][k].get("netUsd") for k in INSTR},
                            "folds": [f.get("netUsd") for f in evr["folds"]], "deciles": deciles(tab, prr, hi)}}
        base = {"model": GBM_PARAMS, "fee": 0.5, "slip": SLIP, "folds": FOLDS, "stage": "Walk-forward DEV"}
        rr.log_experiment(STRATEGY, f"WF|{H}", base, FOLDS[0][0], DEV[1], "development",
                          {"passed": res[H]["gate"]["passed"], "trades": ev["all"].get("trades"), "meanDayUsd": ev["all"].get("meanDayUsd"),
                           "tDay": ev["all"].get("tDay"), "netUsd": ev["all"].get("netUsd"), "benchP": bn["p"], "stressNetUsd": st2.get("netUsd")})
        rr.log_experiment(STRATEGY, f"WF-RIDGE|{H}", {**base, "model": {"ridge": RIDGE_L}, "benchmarkOnly": True}, FOLDS[0][0], DEV[1],
                          "development", {"trades": evr["all"].get("trades"), "meanDayUsd": evr["all"].get("meanDayUsd"),
                                          "tDay": evr["all"].get("tDay"), "netUsd": evr["all"].get("netUsd")})
        print(H, json.dumps({"all": ev["all"], "per": {k: ev["perInstr"][k].get("netUsd") for k in INSTR},
                             "folds": [f.get("netUsd") for f in ev["folds"]], "stress": st2.get("netUsd"), "bench": bn,
                             "gate": res[H]["gate"], "ridge_t": evr["all"].get("tDay")}), flush=True)
    sel = choose(res)
    out = {"utc": _now(), "results": {str(H): r for H, r in res.items()}, "selected": sel}
    with open(p, "w", encoding="utf-8") as f:
        json.dump(out, f, indent=1)
    with open(os.path.join(OUT, "wf_preds.pkl"), "wb") as f:
        pickle.dump(preds, f)
    print("AUSWAHL Dauer:", sel)
    return 0


def cmd_valtest(a) -> int:
    import research_register as rr
    _verify_lock()
    wf = s35.load_json(os.path.join(OUT, "wf.json"))
    if not (wf and wf.get("selected") is not None):
        print("kein bestandenes Walk-forward-Gate - kein VAL-Test")
        return 2
    p = os.path.join(OUT, "val.json")
    if os.path.exists(p):
        print("VAL-Test existiert bereits (fail closed)")
        return 2
    if not _complete("VAL"):
        return 2
    H = int(wf["selected"]); hi = HORIZONS.index(H)
    dev, val = load_table("DEV"), load_table("VAL")
    tr = dev["day"] >= TRAIN_START
    pred = fit_predict(dev["X"][tr], label(dev, hi)[tr], val["X"])
    trades = simulate(val, pred, hi)
    st = s35.stats(day_series(trades)); per = {k: s35.stats(day_series(trades, (k,))) for k in INSTR}
    ev = {"all": st, "perInstr": per}; st2 = stressed(trades)
    res = {"utc": _now(), "horizon": H, "eval": ev, "stress": st2, "bench": bench(val, pred, trades, hi, (VAL,)),
           "verdict": val_verdict(ev, st2), "deciles": deciles(val, pred, hi), "splits": splits(trades) if trades else {}, "trades": trades}
    rr.log_experiment(STRATEGY, f"VAL|{H}", {"model": GBM_PARAMS, "fee": 0.5, "slip": SLIP, "stage": "VAL einmalig"}, VAL[0], VAL[1],
                      "validation", {"passed": res["verdict"]["passed"], "trades": st.get("trades"), "meanDayUsd": st.get("meanDayUsd"),
                                     "tDay": st.get("tDay"), "netUsd": st.get("netUsd"), "stressNetUsd": st2.get("netUsd")})
    with open(p, "w", encoding="utf-8") as f:
        json.dump(res, f, indent=1)
    print(json.dumps({k: v for k, v in res.items() if k != "trades"}, indent=1))
    return 0


def cmd_report(a) -> int:
    """Beschreibend: Ereigniszahlen, Brutto je Familie ohne Modell, Modell-Trades nach Familie/Modus, Merkmalswichtigkeit."""
    tab = load_table("DEV")
    wf = s35.load_json(os.path.join(OUT, "wf.json"))
    rep = {"events": {f: int((tab["fam"] == i).sum()) for i, f in enumerate(FAMS)}, "rows": int(tab["n"])}
    pp = os.path.join(OUT, "wf_preds.pkl")
    if wf and os.path.exists(pp):
        with open(pp, "rb") as f:
            preds = pickle.load(f)
        rep["byHorizon"] = {}
        for hi, H in enumerate(HORIZONS):
            tr = simulate(tab, preds[H], hi)
            fam = {}
            for t in tr:
                x = fam.setdefault(f"{t['fam']}|{t['mode']}|{t['instr']}", [0, 0.0]); x[0] += 1; x[1] += t["net"]
            y = label(tab, hi) * tab["atr"]; fin = np.isfinite(preds[H])
            base = {f: round(float(np.mean(y[(tab["fam"] == i) & fin])), 2) if ((tab["fam"] == i) & fin).any() else None
                    for i, f in enumerate(FAMS)}
            m = gbm40.GBM(**GBM_PARAMS).fit(tab["X"], _winsor(label(tab, hi)))
            imp = m.importance(); top = np.argsort(-imp)[:15]
            rep["byHorizon"][str(H)] = {"byFamModeInstr": {k: [v[0], round(v[1], 2)] for k, v in sorted(fam.items())},
                                        "grossTicksPerEventNoModel": base,
                                        "importanceTopAllDev": [(FEATS[j], int(imp[j])) for j in top]}
    with open(os.path.join(OUT, "study40_report.json"), "w", encoding="utf-8") as f:
        json.dump(rep, f, indent=1)
    print(json.dumps(rep, indent=1)[:8000])
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="study40")
    sp = ap.add_subparsers(dest="cmd", required=True)
    r = sp.add_parser("run"); r.add_argument("--period", choices=("DEV", "VAL"), required=True)
    r.add_argument("--chunk", type=int, nargs="+", required=True)
    sp.add_parser("walkforward"); sp.add_parser("valtest"); sp.add_parser("report")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "walkforward": cmd_walkforward, "valtest": cmd_valtest, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
