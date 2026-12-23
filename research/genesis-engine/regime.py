"""Kausale Regime-Engine (PULSE v1.0 §6, JSON `regime`). Grundlage: Minutenkerzen ab Sessionbeginn.

Fuer Minute m (Entscheidung zu einem Zeitpunkt in [start + m*60 s, start + (m+1)*60 s)) gehen nur VOLLSTAENDIGE Minuten
< m ein (keine Information aus der laufenden Minute). Festlegungen vor jedem Ergebnis (Protokoll P1/P4):
  * TREND/RANGE: Effizienzquote ER = |c[m-1] - c[m-1-W]| / Summe |c[i] - c[i-1]| ueber die letzten W = 60 Minuten.
    TREND >= 0,30, RANGE <= 0,15.
  * COMPRESSION/EXPANSION: ATR = Mittel der True Range (Minutenkerzen) ueber 15 bzw. 120 Minuten; Quote <= 0,7 / >= 1,3.
  * HIGH/LOW VOLATILITY: Spanne (Hoch - Tief) der letzten 60 Minuten gegen die Spannen derselben Session-Minute der
    20 Vortage: >= Q80 / <= Q20 (Quantil linear).
  * HIGH/LOW ACTIVITY: Tradeanzahl der letzten 15 Minuten / Median derselben Session-Minute der 20 Vortage: >= 1,5 / <= 0,67.
  * Minuten ohne Trades uebernehmen den letzten Schluss (Spanne 0, Tradeanzahl 0). Fehlen Daten/Referenz: Label 'NA'.
"""
from __future__ import annotations

import warnings
from collections import deque

import numpy as np

NS = 1_000_000_000
MIN = 60 * NS


def minute_bars(p, t, start_ns: int, n_minutes: int | None = None) -> dict:
    p = np.asarray(p, dtype=np.int64); t = np.asarray(t, dtype=np.int64)
    if not len(p):
        return {"h": np.zeros(0), "l": np.zeros(0), "c": np.zeros(0), "n": np.zeros(0, dtype=np.int64)}
    m = (t - start_ns) // MIN
    m = np.maximum(m, 0)
    M = int(m.max()) + 1 if n_minutes is None else n_minutes
    m = np.minimum(m, M - 1)
    cnt = np.bincount(m, minlength=M)
    h = np.full(M, np.iinfo(np.int64).min); l = np.full(M, np.iinfo(np.int64).max)
    np.maximum.at(h, m, p); np.minimum.at(l, m, p)
    idx_last = np.searchsorted(m, np.arange(M), "right") - 1
    has = idx_last >= 0
    c = np.where(has, p[np.maximum(idx_last, 0)], p[0])
    empty = cnt == 0
    h = np.where(empty, c, h); l = np.where(empty, c, l)
    return {"h": h.astype(float), "l": l.astype(float), "c": c.astype(float), "n": cnt}


def _roll_sum(x: np.ndarray, w: int) -> np.ndarray:
    cs = np.concatenate(([0.0], np.cumsum(x, dtype=float)))
    out = np.full(len(x), np.nan)
    if len(x) >= w:
        out[w - 1:] = cs[w:] - cs[:-w]
    return out


def _roll_max(x, w):
    from numpy.lib.stride_tricks import sliding_window_view
    out = np.full(len(x), np.nan)
    if len(x) >= w:
        out[w - 1:] = sliding_window_view(x, w).max(axis=1)
    return out


def _roll_min(x, w):
    from numpy.lib.stride_tricks import sliding_window_view
    out = np.full(len(x), np.nan)
    if len(x) >= w:
        out[w - 1:] = sliding_window_view(x, w).min(axis=1)
    return out


def raw_features(mb: dict, cfg: dict) -> dict:
    """Werte am ENDE jeder Minute i (inkl. i). Die Entscheidung in Minute m nutzt Index m-1."""
    c, h, l, n = mb["c"], mb["h"], mb["l"], mb["n"]
    W = cfg["trendEr"]["windowMinutes"]
    dc = np.abs(np.diff(c, prepend=c[:1]))
    er = np.full(len(c), np.nan)
    if len(c) > W:
        path = _roll_sum(dc, W)
        er[W:] = np.abs(c[W:] - c[:-W]) / np.where(path[W:] > 0, path[W:], np.nan)
    pc = np.concatenate((c[:1], c[:-1]))
    tr = np.maximum(h, pc) - np.minimum(l, pc)
    f, s = cfg["compressionAtr"]["fastMinutes"], cfg["compressionAtr"]["slowMinutes"]
    atr_f = _roll_sum(tr, f) / f; atr_s = _roll_sum(tr, s) / s
    ratio = atr_f / np.where(atr_s > 0, atr_s, np.nan)
    vw = cfg["volatility"]["windowMinutes"]
    rng60 = _roll_max(h, vw) - _roll_min(l, vw)
    aw = cfg["activity"]["windowMinutes"]
    cnt15 = _roll_sum(n.astype(float), aw)
    return {"er": er, "atrRatio": ratio, "range60": rng60, "cnt15": cnt15}


class RegimeHistory:
    def __init__(self, days: int = 20):
        self.range60 = deque(maxlen=days); self.cnt15 = deque(maxlen=days)

    def update(self, feat: dict) -> None:
        self.range60.append(feat["range60"]); self.cnt15.append(feat["cnt15"])


def _ref_matrix(rows, M):
    out = np.full((len(rows), M), np.nan)
    for i, r in enumerate(rows):
        k = min(M, len(r)); out[i, :k] = r[:k]
    return out


def day_regime(feat: dict, hist: RegimeHistory, cfg: dict) -> dict:
    """Regime-Kennzahlen je Entscheidungsminute m (aus Minute m-1). Rueckgabe: Arrays der Laenge M."""
    M = len(feat["er"])
    sh = lambda x: np.concatenate(([np.nan], x[:-1]))   # noqa: E731  Minute m -> Wert am Ende von m-1
    er, ar, r60, c15 = sh(feat["er"]), sh(feat["atrRatio"]), sh(feat["range60"]), sh(feat["cnt15"])
    volpct = np.full(M, np.nan); actratio = np.full(M, np.nan)
    need = cfg["volatility"]["refDays"] // 2
    if len(hist.range60) >= need:
        R = _ref_matrix([sh(x) for x in hist.range60], M)
        ok = np.sum(~np.isnan(R), axis=0) >= need
        with warnings.catch_warnings():
            warnings.simplefilter("ignore", RuntimeWarning)
            lo = np.nanquantile(np.where(ok, R, np.nan), cfg["volatility"]["lowQ"], axis=0)
            hi = np.nanquantile(np.where(ok, R, np.nan), cfg["volatility"]["highQ"], axis=0)
        volpct = np.where(np.isnan(r60) | ~ok, np.nan, np.where(r60 >= hi, 1.0, np.where(r60 <= lo, -1.0, 0.0)))
    if len(hist.cnt15) >= cfg["activity"]["refDays"] // 2:
        C = _ref_matrix([sh(x) for x in hist.cnt15], M)
        with warnings.catch_warnings():
            warnings.simplefilter("ignore", RuntimeWarning)
            med = np.nanmedian(C, axis=0)
        actratio = np.where(med > 0, c15 / med, np.nan)
    return {"er": er.astype(np.float32), "atrRatio": ar.astype(np.float32), "volClass": volpct.astype(np.float32),
            "actRatio": actratio.astype(np.float32)}


def labels(reg: dict, m: int, cfg: dict) -> set[str]:
    """Regime-Labels fuer Entscheidungsminute m."""
    out = set()
    if m < 0 or m >= len(reg["er"]):
        return {"NA"}
    er = reg["er"][m]; ar = reg["atrRatio"][m]; vc = reg["volClass"][m]; ac = reg["actRatio"][m]
    if not np.isnan(er):
        out.add("TREND" if er >= cfg["trendEr"]["trendMin"] else "RANGE" if er <= cfg["trendEr"]["rangeMax"] else "ER_MID")
    if not np.isnan(ar):
        out.add("COMPRESSION" if ar <= cfg["compressionAtr"]["compressionMax"] else
                "EXPANSION" if ar >= cfg["compressionAtr"]["expansionMin"] else "ATR_MID")
    if not np.isnan(vc):
        out.add("HIGH_VOL" if vc > 0 else "LOW_VOL" if vc < 0 else "MID_VOL")
        if vc <= 0:
            out.add("NOT_HIGH_VOL")
    if not np.isnan(ac):
        out.add("HIGH_ACTIVITY" if ac >= cfg["activity"]["highRatio"] else
                "LOW_ACTIVITY" if ac <= cfg["activity"]["lowRatio"] else "MID_ACTIVITY")
    return out or {"NA"}


def mapping_ok(module: str, labs: set[str], cfg: dict) -> bool:
    """Vorab festgelegte Zuordnung (JSON mapping): alle geforderten Labels muessen vorliegen."""
    need = cfg["mapping"].get(module.split("/")[0])
    if not need:
        return True
    return all(x in labs for x in need)
