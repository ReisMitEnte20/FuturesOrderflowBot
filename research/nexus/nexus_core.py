"""NEXUS-Kern (NEXUS-CORE-1.0): hierarchische Strategiearchitektur mit fuenf Ebenen und zwei Mechanismen.

Protokoll (vor dem ersten Ergebnis eingefroren): docs/nexus/NEXUS_KERN_PROTOKOLL.md
  python nexus_core.py run       --chunk K --chunks N [--out DIR]   DEV-Tage, Tagesdateien MNQ+ES, fortsetzbar
  python nexus_core.py report    [--out DIR] [--log]                  Gate, Ablation, Kontrollen, Stress
  python nexus_core.py decisions --day YYYY-MM-DD [--out DIR]         Entscheidungsprotokoll (nexus-decisions-1) fuers Dashboard

Ebenen (jede mit eigener Aufgabe; Zusatznutzen per Ablation gemessen, keine Kombinationssuche):
  L1 Kontext/Tagesfilter  erwartete Bewegung Q = (ON-Spanne + Spanne 09:30-10:00) / Median der 20 Vortage; Q < 0,8 -> Tag auslassen
  L2 Tagesrichtung        zwei M15-Schluesse (ab 10:00) jenseits der Eroeffnungsspanne 09:30-10:00 + Preis auf VWAP-Seite,
                          bewertet zu Setup-Beginn (N1: Impulsende, N2: M15-Raster vor dem Bruch); zum Trigger nicht gegen den Trade
  L3 Setup                N1 Impuls (lokales 2-h-Extrem) mit langsamem Pullback | N2 gescheiterte Gegenbewegung an M15-Struktur
  L4 Timing/Orderflow     N1: Beteiligungsasymmetrie (Impuls- vs. Pullback-Delta/-Volumen) + M1-Wiederaufnahme mit Delta;
                          N2: M1-Rueckeroberung mit Delta in Trendrichtung (ohne OF: nur Preisbedingungen)
  L5 Veto                 ES auf falscher VWAP-Seite, Ueberdehnung vom VWAP, zu wenig Raum bis zum naechsten Niveau
Ausfuehrung: MNQ, EXEC-V2.1 (Fill streng nach Entscheidungszeit + 100 ms, Burst-Stop), Gebuehr/Tickwert aus config/,
1 Tick Schlupf/Seite, 1 Kontrakt, Ziel 2R, max. 120 min, flat 15:55 ET; Risiko: 1 Position, <= 10 Trades/Tag,
Tagesverlust 250 USD (Trade nur, wenn Risiko in den Resttag passt), Tagesgewinnstopp 350 USD, Planrisiko <= 125 USD.
Struktureller Stop passt nicht -> Signal verworfen (nie Stop verkleinern). Kein Bid/Ask, kein Orderbuch.
"""
from __future__ import annotations

import argparse
import json
import math
import os
import sys
import time
from datetime import date, datetime, timezone

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
GE = os.path.normpath(os.path.join(HERE, "..", "genesis-engine"))
DE = os.path.normpath(os.path.join(HERE, "..", "data-engine"))
for _p in (HERE, GE, DE):
    if _p not in sys.path:
        sys.path.insert(0, _p)
import mtf_bars as mb  # noqa: E402

VERSION = "NEXUS-CORE-1.0"
NS = 1_000_000_000
MIN_NS = 60 * NS
DEV = ("2021-01-01", "2024-06-30")
DEV_A = ("2021-01-01", "2022-12-31")
DEV_B = ("2023-01-01", "2024-06-30")
OUT = os.environ.get("FOB_NEXUS_CORE_OUT", "A:/FOB-Data/_state/nexus/core_v1")
LOCK = os.path.normpath(os.path.join(HERE, "..", "..", "docs", "nexus", "locks", "NEXUS_KERN.lock.json"))
WARM = 25                                   # Vortage fuer Kontext (D20, Q-Median)

# ---- feste Parameter (vorab, oekonomisch begruendet; keine Optimierung) ----
OR_MIN = 30                                 # Eroeffnungsspanne 09:30-10:00
ENTRY_FROM, ENTRY_TO, FLAT = (10, 0), (15, 0), (15, 55)
LAT_MS = 100.0
SLIP = 1
D20_N = 20
Q_SKIP = 0.8
IMP_MIN, IMP_MAX_BARS = 0.20, 6             # Impuls >= 0,20 x D20 (~1,2 Sigma einer 30-min-Bewegung) in <= 6 M5-Kerzen
EXT_BARS = 24                               # lokales Extrem: hoechstes Hoch/tiefstes Tief der letzten 24 M5-Kerzen (2 h)
PB_MIN, PB_MAX, PB_SLOW = 0.30, 0.62, 1.5   # Pullback-Tiefe, Dauer >= 1,5 x Impulsdauer
DI_MIN, DP_MIN, VR_MAX = 0.05, -0.02, 0.8   # Beteiligungsasymmetrie
BRK_TICKS, RECLAIM_MIN, BRK_MAX = 4, 15, 0.25
STOP_OFF, STOP_MIN, STOP_MAX_FRAC = 4, 12, 0.35
TARGET_R, MAX_HOLD_MIN = 2.0, 120
EXT_MAX, ROOM_MIN_R = 0.5, 1.5
RISK = {"maxOpenPositions": 1, "maxContracts": 1, "maxRiskPerTradeUsd": 125.0, "dailyLossLimitUsd": 250.0,
        "maxTradesPerDay": 10, "dailyProfitStopUsd": 350.0, "blockIfRiskExceedsDailyRoom": True}
SEEDS = tuple(range(1, 21))

CONFIGS = {}
for _s in ("N1", "N2"):
    CONFIGS[f"{_s}-FULL"] = {"setup": _s, "L1": True, "L2": True, "OF": True, "L5": True}
    CONFIGS[f"{_s}-noL1"] = {"setup": _s, "L1": False, "L2": True, "OF": True, "L5": True}
    CONFIGS[f"{_s}-noL2"] = {"setup": _s, "L1": True, "L2": False, "OF": True, "L5": True}
    CONFIGS[f"{_s}-noOF"] = {"setup": _s, "L1": True, "L2": True, "OF": False, "L5": True}
    CONFIGS[f"{_s}-noL5"] = {"setup": _s, "L1": True, "L2": True, "OF": True, "L5": False}
ABL = ("FULL", "noL1", "noL2", "noOF", "noL5")
KOMBI = {f"KOMBI-{a}": (f"N1-{a}", f"N2-{a}") for a in ABL}   # Architektur = beide Setups gemeinsam, eine Position
PRIMARY = ("KOMBI-FULL",)                                     # einziger Primaertest (kein Mehrfachtest)
SECONDARY = ("N1-FULL", "N2-FULL")                            # Bestandteile: beschreibend, keine Freigabe
LOGGED = ("N1-FULL", "N2-FULL")
MIN_TRADES = 100
REASON_MAP = {"stop": "stop", "protect_invalid_stop": "stop", "protect_overrun": "stop", "target": "target",
              "time_exit": "time", "flat_time": "flat", "session_end": "session_end"}


# ----------------------------------------------------------------------------------------------- reine Bausteine
def et_ns(day: str, hh: int, mm: int) -> int:
    from zoneinfo import ZoneInfo
    d = date.fromisoformat(day)
    return int(datetime(d.year, d.month, d.day, hh, mm, tzinfo=ZoneInfo("America/New_York")).timestamp()) * NS


def max_stop_ticks(tick_value: float) -> int:
    """Groesster Stopabstand (ab Referenzpreis), dessen Planrisiko inkl. 1 Tick Reserve <= maxRiskPerTradeUsd bleibt."""
    return int(RISK["maxRiskPerTradeUsd"] // tick_value) - SLIP


def value_area(p: np.ndarray, v: np.ndarray, frac: float = 0.70) -> tuple[int, int, int] | None:
    """(VAL, POC, VAH) in Ticks: von der POC aus jeweils die volumenstaerkere Nachbarstufe zufuegen, bis frac erreicht."""
    if len(p) == 0:
        return None
    lo = int(p.min()); hist = np.bincount(p - lo, weights=v).astype(np.float64)
    poc = int(np.argmax(hist)); tot = hist.sum(); acc = hist[poc]; a = b = poc
    while acc < frac * tot and (a > 0 or b < len(hist) - 1):
        up = hist[b + 1] if b < len(hist) - 1 else -1.0
        dn = hist[a - 1] if a > 0 else -1.0
        if up >= dn:
            b += 1; acc += up
        else:
            a -= 1; acc += dn
    return lo + a, lo + poc, lo + b


def trend_state(m15_close: list, or_hi: int, or_lo: int, last: float, vwap: float) -> int:
    """+1/-1 bei Annahme jenseits der Eroeffnungsspanne (zwei M15-Schluesse) und Preis auf der VWAP-Seite, sonst 0."""
    if len(m15_close) < 2 or not np.isfinite(vwap):
        return 0
    a, b = m15_close[-2], m15_close[-1]
    if a > or_hi and b > or_hi and last > vwap:
        return 1
    if a < or_lo and b < or_lo and last < vwap:
        return -1
    return 0


def day_q(on_rng: float, or_rng: float, prior: list) -> float | None:
    vals = [x for x in prior[-D20_N:] if x is not None and np.isfinite(x)]
    if len(vals) < D20_N:
        return None
    med = float(np.median(vals))
    return (on_rng + or_rng) / med if med > 0 else None


def stop_ok(dist: int, d20: float, max_ticks: int) -> bool:
    return STOP_MIN <= dist <= min(STOP_MAX_FRAC * d20, max_ticks)


def room_ok(d: int, ref: float, dist: int, levels: list) -> tuple:
    """Naechstes Niveau in Handelsrichtung muss >= ROOM_MIN_R x Stopabstand entfernt sein."""
    c = [x for x in levels if x is not None and (x - ref) * d > 0]
    if not c:
        return True, None
    nxt = min(c) if d > 0 else max(c)
    gap = abs(nxt - ref)
    return gap >= ROOM_MIN_R * dist, float(gap)


class DayData:
    """Alle kausalen Bausteine eines Tages (MNQ + ES); Abfragen nur mit Zeitpunkt T."""

    def __init__(self, day: str, mt, mp, mv, ms, et, ep, ev, es=None):
        self.day = day
        self.t, self.p, self.v, self.s = (np.asarray(x, np.int64) for x in (mt, mp, mv, ms))
        self.et, self.ep, self.ev = (np.asarray(x, np.int64) for x in (et, ep, ev))
        self.rth0 = et_ns(day, 9, 30); self.or1 = self.rth0 + OR_MIN * MIN_NS
        self.t_from = et_ns(day, *ENTRY_FROM); self.t_to = et_ns(day, *ENTRY_TO); self.flat = et_ns(day, *FLAT)
        sv = np.where(self.s > 0, self.v, np.where(self.s < 0, -self.v, 0))
        self.csv = np.concatenate(([0], np.cumsum(sv))); self.cv = np.concatenate(([0], np.cumsum(self.v)))
        self.cpv = np.concatenate(([0], np.cumsum(self.p * self.v)))
        self.k_rth = int(np.searchsorted(self.t, self.rth0, "left"))
        self.e_cpv = np.concatenate(([0], np.cumsum(self.ep * self.ev))); self.e_cv = np.concatenate(([0], np.cumsum(self.ev)))
        self.e_k_rth = int(np.searchsorted(self.et, self.rth0, "left"))
        off = self.k_rth
        tt, pp, vv, ss = self.t[off:], self.p[off:], self.v[off:], self.s[off:]
        self.m1 = mb.time_bars(tt, pp, vv, ss, MIN_NS); self.m5 = mb.time_bars(tt, pp, vv, ss, 5 * MIN_NS)
        self.m15 = mb.time_bars(tt, pp, vv, ss, 15 * MIN_NS)
        for b in (self.m1, self.m5, self.m15):
            b["i0"] = b["i0"] + off; b["i1"] = b["i1"] + off
        pre = self.p[:off]
        self.on_hi = int(pre.max()) if len(pre) else None
        self.on_lo = int(pre.min()) if len(pre) else None
        k1 = int(np.searchsorted(self.t, self.or1, "left")); orp = self.p[off:k1]
        self.or_hi = int(orp.max()) if len(orp) else None
        self.or_lo = int(orp.min()) if len(orp) else None

    def k(self, T: int) -> int:
        return int(np.searchsorted(self.t, T, "right"))

    def last(self, T: int) -> float:
        k = self.k(T)
        return float(self.p[k - 1]) if k > 0 else float("nan")

    def vwap(self, T: int) -> float:
        k = self.k(T); v = self.cv[k] - self.cv[self.k_rth]
        return float((self.cpv[k] - self.cpv[self.k_rth]) / v) if v > 0 else float("nan")

    def es_side(self, T: int) -> float:
        """ES: letzter Preis minus RTH-VWAP (Ticks); NaN ohne Daten."""
        k = int(np.searchsorted(self.et, T, "right")); v = self.e_cv[k] - self.e_cv[self.e_k_rth]
        if k == 0 or v <= 0:
            return float("nan")
        return float(self.ep[k - 1] - (self.e_cpv[k] - self.e_cpv[self.e_k_rth]) / v)

    def window(self, a: int, b: int) -> tuple:
        """Trades mit a <= t <= b: (Anzahl, Volumen, Delta, Hoch, Tief)."""
        i0 = int(np.searchsorted(self.t, a, "left")); i1 = int(np.searchsorted(self.t, b, "right"))
        if i1 <= i0:
            return 0, 0, 0, -10**12, 10**12
        return (i1 - i0, int(self.cv[i1] - self.cv[i0]), int(self.csv[i1] - self.csv[i0]),
                int(self.p[i0:i1].max()), int(self.p[i0:i1].min()))


def closed(b: dict, T: int, t_min: int | None = None) -> np.ndarray:
    k = mb.closed_count(b, T)
    idx = np.arange(k)
    if t_min is not None:
        idx = idx[b["t0"][:k] >= t_min]
    return idx


def n1_eval(D: DayData, T: int, d: int, d20: float, use_of: bool) -> dict | None:
    """Impuls mit langsamem Pullback in Richtung d bei Entscheidungszeit T (M1-Schluss). None = kein Kandidat."""
    m5 = D.m5; idx = closed(m5, T)[-EXT_BARS:]
    if len(idx) < 3:
        return None
    ext = m5["h"][idx] if d > 0 else -m5["l"][idx]
    kH_rel = len(idx) - 1 - int(np.argmax(ext[::-1]))                   # letzte Kerze mit dem lokalen Extrem (2 h)
    kH = int(idx[kH_rel]); H = int(m5["h"][kH]) if d > 0 else int(m5["l"][kH])
    win = idx[max(0, kH_rel - (IMP_MAX_BARS - 1)):kH_rel + 1]
    lo = m5["l"][win] if d > 0 else -m5["h"][win]
    kL = int(win[int(np.argmin(lo))]); L = int(m5["l"][kL]) if d > 0 else int(m5["h"][kL])
    leg = (H - L) * d
    if leg <= 0 or leg < IMP_MIN * d20:
        return None
    t_end_imp = int(m5["avail"][kH]); imp_min = 5.0 * (kH - kL + 1)
    n, vol, dl, wh, wl = D.window(t_end_imp, T)
    if n == 0 or (d > 0 and wh > H) or (d < 0 and wl < H):              # neues Extrem -> kein Pullback
        return None
    P = wl if d > 0 else wh
    depth = (H - P) * d / leg; pb_min = (T - t_end_imp) / MIN_NS
    if not (PB_MIN <= depth <= PB_MAX) or (P - L) * d <= 0 or pb_min < PB_SLOW * imp_min:
        return None
    i_imp0 = int(m5["i0"][kL]); i_imp1 = int(m5["i1"][kH]) + 1
    vi = int(D.cv[i_imp1] - D.cv[i_imp0]); di = int(D.csv[i_imp1] - D.csv[i_imp0])
    DI = d * di / vi if vi else 0.0; DP = d * dl / vol if vol else 0.0
    VR = (vol / pb_min) / (vi / imp_min) if vi else float("inf")
    of_ok = DI >= DI_MIN and DP >= DP_MIN and VR <= VR_MAX
    m1 = D.m1; j = mb.closed_count(m1, T)
    if j < 2 or int(m1["avail"][j - 1]) != T or int(m1["t0"][j - 1]) < t_end_imp:
        return None
    c1 = int(m1["c"][j - 1]); prev_ext = int(m1["h"][j - 2]) if d > 0 else int(m1["l"][j - 2])
    dl1 = int(m1["delta"][j - 1]) * d
    if (c1 - prev_ext) * d <= 0:
        return None
    of_ok = of_ok and dl1 > 0
    if use_of and not of_ok:
        return None
    return {"key": ("N1", d, int(m5["t0"][kH])), "stop": P - d * STOP_OFF, "of_ok": bool(of_ok), "t_ctx": t_end_imp,
            "H": H, "L": L, "P": P,
            "leg": leg, "depth": round(depth, 3), "pb_min": pb_min, "imp_min": imp_min,
            "DI": round(DI, 4), "DP": round(DP, 4), "VR": round(VR, 3), "trig_delta": dl1}


def n2_eval(D: DayData, T: int, d: int, d20: float, use_of: bool) -> dict | None:
    """Gescheiterte Gegenbewegung: Bruch eines bestaetigten M15-Swings gegen d, Rueckeroberung binnen 15 min."""
    m15 = D.m15; idx = closed(m15, T, t_min=D.t_from)
    if len(idx) < 3:
        return None
    ext = m15["l"][idx] if d > 0 else -m15["h"][idx]
    sw = None
    for r in range(len(idx) - 2, 0, -1):                                 # juengster bestaetigter Swing
        if ext[r] < ext[r - 1] and ext[r] < ext[r + 1]:
            sw = r; break
    if sw is None:
        return None
    kS = int(idx[sw]); S = int(m15["l"][kS]) if d > 0 else int(m15["h"][kS])
    t_conf = int(m15["avail"][idx[sw + 1]])
    i0 = int(np.searchsorted(D.t, t_conf, "left")); i1 = D.k(T)
    if i1 <= i0:
        return None
    seg = D.p[i0:i1]
    brk = np.flatnonzero(seg <= S - BRK_TICKS) if d > 0 else np.flatnonzero(seg >= S + BRK_TICKS)
    if len(brk) == 0:
        return None
    ib = i0 + int(brk[0]); tb = int(D.t[ib])
    X = int(D.p[ib:i1].min()) if d > 0 else int(D.p[ib:i1].max())
    if (S - X) * d > BRK_MAX * d20 or (T - tb) > RECLAIM_MIN * MIN_NS:
        return None
    m1 = D.m1; j = mb.closed_count(m1, T)
    if j < 2 or int(m1["avail"][j - 1]) != T or int(m1["t0"][j - 1]) < (tb // MIN_NS) * MIN_NS:
        return None
    c1 = int(m1["c"][j - 1]); c0 = int(m1["c"][j - 2]); dl1 = int(m1["delta"][j - 1]) * d
    first = (c1 - S) * d > 0 and ((c0 - S) * d <= 0 or int(m1["avail"][j - 2]) <= tb)
    if not first:
        return None
    of_ok = dl1 > 0
    if use_of and not of_ok:
        return None
    return {"key": ("N2", d, int(m15["t0"][kS])), "stop": X - d * STOP_OFF, "of_ok": bool(of_ok),
            "t_ctx": (tb // (15 * MIN_NS)) * (15 * MIN_NS), "S": S, "X": X, "t_break": tb, "trig_delta": dl1}


def trend_at(D: DayData, T: int) -> int:
    """L2-Zustand mit Information bis T (M15-Schluesse ab 10:00, letzter Preis, RTH-VWAP)."""
    m15i = closed(D.m15, T, t_min=D.t_from)
    return trend_state([int(x) for x in D.m15["c"][m15i]], D.or_hi, D.or_lo, D.last(T), D.vwap(T))


def levels_of(ctx: dict, D: DayData) -> list:
    return [ctx.get("pdh"), ctx.get("pdl"), D.on_hi, D.on_lo, ctx.get("pvah"), ctx.get("pval"), ctx.get("ppoc")]


def _ev(log, T, level, key, label, value, met, source, threshold=None, unit=None):
    log.append({"t": int(T), "level": level, "key": key, "label": label, "value": value, "unit": unit,
                "threshold": threshold, "met": met, "updated": int(T), "source": source})


def day_signals(D: DayData, ctx: dict, configs: dict, log: list | None = None) -> dict:
    """Alle Signale je Konfiguration. ctx: d20 (Ticks), q, max_stop, Vortagsniveaus (oder None). log: Entscheidungsereignisse."""
    out = {c: [] for c in configs}
    d20 = ctx.get("d20"); max_stop = ctx.get("max_stop")
    if not d20 or not max_stop or D.or_hi is None or len(D.t) == 0:
        return out
    q = ctx.get("q"); skip = q is None or q < Q_SKIP
    if log is not None:
        _ev(log, D.t_from, "context", "q", "Erwartete Bewegung Q (ON + 09:30-10:00 relativ zu 20 Vortagen)",
            None if q is None else round(float(q), 3), None if q is None else (not skip), "MNQ-Ticks", threshold=f">= {Q_SKIP}")
    used = {c: set() for c in configs}
    logged_of = set()
    Ts = [int(x) for x in D.m1["avail"] if D.t_from <= int(x) <= D.t_to]
    levels = levels_of(ctx, D)
    last_state = None
    st_cache: dict = {}
    for T in Ts:
        last = D.last(T); vw = D.vwap(T)
        st = trend_at(D, T)
        if log is not None and st != last_state:
            _ev(log, T, "direction", "trend", "Tagesrichtung (zwei M15-Schluesse jenseits Eroeffnungsspanne + VWAP-Seite)",
                st, st != 0, "MNQ-M15 + VWAP")
            last_state = st
        es = D.es_side(T)
        cache: dict = {}
        for cname, cf in configs.items():
            if cf["L1"] and skip:
                continue
            for d in (1, -1):
                if cf["L2"] and st == -d:                                   # Tagesrichtung zum Trigger gegen den Trade
                    continue
                ck = (cf["setup"], d, cf["OF"])
                if ck not in cache:
                    cache[ck] = (n1_eval if cf["setup"] == "N1" else n2_eval)(D, T, d, d20, cf["OF"])
                c = cache[ck]
                if log is not None and cname in LOGGED and c is None:
                    ck2 = (cf["setup"], d, False)
                    if ck2 not in cache:
                        cache[ck2] = (n1_eval if cf["setup"] == "N1" else n2_eval)(D, T, d, d20, False)
                    c2 = cache[ck2]
                    if c2 is not None and c2["key"] not in used[cname] and c2["key"] not in logged_of:
                        logged_of.add(c2["key"])
                        _ev(log, T, "timing", f"{cname}-of", f"{cname}: Preis-Setup ohne Orderflow-Bestaetigung (kein Signal)",
                            False, False, "MNQ-Delta (Aggressorseite)", threshold="Impuls-/Pullback-Asymmetrie und M1-Delta in Richtung")
                if c is None or c["key"] in used[cname]:
                    continue
                used[cname].add(c["key"])
                if cf["L2"]:
                    tc = c["t_ctx"]
                    if tc not in st_cache:
                        st_cache[tc] = trend_at(D, tc)
                    if st_cache[tc] != d:
                        if log is not None and cname in LOGGED:
                            _ev(log, T, "direction", f"{cname}-ctx", f"{cname}: Setup gegen/ohne Tagesrichtung zu Setup-Beginn (kein Signal)",
                                st_cache[tc], False, "MNQ-M15 + VWAP", threshold=f"Zustand {d:+d} zu Setup-Beginn")
                        continue
                dist = int(round((last - c["stop"]) * d))
                if not stop_ok(dist, d20, max_stop):
                    if log is not None and cname in LOGGED:
                        _ev(log, T, "risk", f"{cname}-stop", f"{cname}: struktureller Stop passt nicht (verworfen)", dist, False,
                            "Strukturstop", threshold=f"{STOP_MIN} .. min({STOP_MAX_FRAC} x D20, {max_stop}) Ticks", unit="Ticks")
                    continue
                veto = []
                if cf["L5"]:
                    if not np.isfinite(es) or es * d <= 0:
                        veto.append("ES auf falscher VWAP-Seite")
                    if np.isfinite(vw) and (last - vw) * d > EXT_MAX * d20:
                        veto.append("Ueberdehnung vom VWAP")
                    if not room_ok(d, last, dist, levels)[0]:
                        veto.append("zu wenig Raum bis zum naechsten Niveau")
                if log is not None and cname in LOGGED:
                    _ev(log, T, "setup", cname, f"{cname}: Setup + Timing erfuellt ({'long' if d > 0 else 'short'})", d, True,
                        "MNQ-M5/M15/M1 + Delta")
                    _ev(log, T, "veto", f"{cname}-veto", f"{cname}: Veto (ES-VWAP, Ueberdehnung, Raum)",
                        "; ".join(veto) if veto else "kein Veto", not veto, "ES-Ticks + MNQ-VWAP + Niveaus")
                if veto:
                    continue
                out[cname].append({"T": T, "side": d, "stop": int(c["stop"]), "dist": dist, "ref": last, "key": list(c["key"])})
    return out


def execute(D: DayData, sigs: list, tv: float, fee: float, slip: int = SLIP, lat: float = LAT_MS,
            fixed_dist: bool = False) -> list:
    import exec_v21 as ex
    import tickengine as te
    from risk import RiskManager
    if not sigs:
        return []
    S = []
    for s in sorted(sigs, key=lambda x: x["T"]):
        stop = (te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=int(s["dist"])) if fixed_dist
                else te.StopSpec("STRUCTURAL_ABSOLUTE", price=int(s["stop"]), ticks=0))
        S.append((int(s["T"]), te.Signal(int(s["side"]), stop, te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=TARGET_R),
                                        contracts=1, max_hold_ms=MAX_HOLD_MIN * 60_000, tag=VERSION)))
    cfg = te.EngineConfig(scale=4, tick_value=tv, fees_per_side=fee, slippage_ticks=slip, latency_ms=lat, min_contracts=1,
                          max_contracts=1, flat_ts=D.flat, last_entry_ts=D.t_to + 1)
    trs = ex.run_signals_v2(D.day, D.p, D.t, S, RiskManager(dict(RISK), tv), cfg, VERSION)
    out = []
    for x in trs:
        dist = max(1, abs(int(x.entry_px) - int(x.stop_initial)))
        out.append({"T": int(x.signal_ts), "side": int(x.side), "entry_ts": int(x.entry_ts), "exit_ts": int(x.exit_ts),
                    "fill": int(x.entry_px), "px": int(x.exit_px), "stop": int(x.stop_initial),
                    "target": None if x.target_px is None else int(x.target_px), "reason": x.reason,
                    "gross": int(x.gross_ticks), "gross_usd": round(int(x.gross_ticks) * tv, 4), "net": float(x.net_usd),
                    "fees": float(x.fees_usd), "dist": dist, "R": round(float(x.net_usd) / (dist * tv), 4)})
    return out


def controls(D: DayData, trades: list, tv: float, fee: float, cname: str) -> dict:
    """Zufallsrichtung (gleiche Entscheidungszeit und Stopabstand) und Zeit-Placebo (+30..90 min, gleiche Richtung)."""
    h = sum(ord(ch) for ch in cname) % 100000
    dirn, tim = {}, {}
    for seed in SEEDS:
        rng = np.random.default_rng([seed, int(D.day.replace("-", "")), h])
        sd = st = 0.0; nt = 0
        for tr in trades:
            r = execute(D, [{"T": tr["T"], "side": int(rng.choice((-1, 1))), "dist": tr["dist"], "stop": 0}], tv, fee, fixed_dist=True)
            sd += r[0]["net"] if r else 0.0
            T2 = tr["T"] + int(rng.integers(30, 91)) * MIN_NS
            if T2 <= D.t_to:
                r2 = execute(D, [{"T": T2, "side": tr["side"], "dist": tr["dist"], "stop": 0}], tv, fee, fixed_dist=True)
                if r2:
                    st += r2[0]["net"]; nt += 1
        dirn[str(seed)] = round(sd, 2); tim[str(seed)] = [round(st, 2), nt]
    return {"dir": dirn, "time": tim}


# ----------------------------------------------------------------------------------------------- Kontext ueber Tage
def day_summary(D: DayData) -> dict:
    """Werte dieses Tages fuer Folgetage: RTH-Hoch/Tief/Schluss, Value Area, Spanne, Q-Rohwert."""
    k1 = int(np.searchsorted(D.t, et_ns(D.day, 16, 0), "left"))
    p = D.p[D.k_rth:k1]; v = D.v[D.k_rth:k1]
    if len(p) == 0:
        return {"day": D.day, "ok": False}
    va = value_area(p, v)
    on = (D.on_hi - D.on_lo) if D.on_hi is not None else None
    orr = (D.or_hi - D.or_lo) if D.or_hi is not None else None
    return {"day": D.day, "ok": True, "hi": int(p.max()), "lo": int(p.min()), "cl": int(p[-1]), "rng": int(p.max() - p.min()),
            "val": va[0], "poc": va[1], "vah": va[2], "qraw": (on + orr) if on is not None and orr is not None else None}


def make_ctx(day: str, hist: list, D: DayData, same_contract, tick_value: float) -> dict:
    prior = [h for h in hist if h.get("ok")]
    ctx: dict = {"day": day, "max_stop": max_stop_ticks(tick_value)}
    rngs = [h["rng"] for h in prior[-D20_N:]]
    ctx["d20"] = float(np.mean(rngs)) if len(rngs) == D20_N else None
    on = (D.on_hi - D.on_lo) if D.on_hi is not None else None
    orr = (D.or_hi - D.or_lo) if D.or_hi is not None else None
    ctx["q"] = day_q(on, orr, [h["qraw"] for h in prior]) if on is not None and orr is not None else None
    if prior and same_contract(prior[-1]["day"], day):
        h = prior[-1]
        ctx.update({"pdh": h["hi"], "pdl": h["lo"], "pvah": h["vah"], "pval": h["val"], "ppoc": h["poc"]})
    return ctx


# ----------------------------------------------------------------------------------------------- Laeufe
def _days() -> list:
    import globex
    import xmarket as xm
    return [d for d in xm.common_days("MNQ", "ES", "2020-11-01", DEV[1])
            if globex.session(date.fromisoformat(d)).kind == "REGULAR"]


def _guard_ok() -> None:
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")
    v = rr.verify_freeze(LOCK)
    if not v.get("ok"):
        raise rr.RegisterViolation(f"NEXUS-Kern nicht eingefroren oder geaendert: {v}")


def _load(g, day):
    import xmarket as xm
    M = xm.load_ticks(g, "MNQ", day); E = xm.load_ticks(g, "ES", day)
    return DayData(day, M.t, M.p, M.v, M.s, E.t, E.p, E.v, E.s)


def _same(prev: str, day: str) -> bool:
    import rollguard
    return rollguard.same_contract("MNQ", prev, day)


def tick_size(instr: str = "MNQ") -> float:
    import study35
    with open(os.path.join(study35.REPO, "config", "instruments", study35.INSTR[instr]), encoding="utf-8") as f:
        return float(json.load(f)["tickSize"])


def process_day(D: DayData, ctx: dict, tv: float, fee: float) -> dict:
    sigs = day_signals(D, ctx, CONFIGS)
    res = {"day": D.day, "q": ctx.get("q"), "d20": ctx.get("d20"), "skip": (ctx.get("q") is None or ctx["q"] < Q_SKIP),
           "n_sig": {c: len(v) for c, v in sigs.items()}, "trades": {}, "controls": {}, "stress": {}}
    for c, s in sigs.items():
        res["trades"][c] = execute(D, s, tv, fee)
    for k, (a, b) in KOMBI.items():
        sigs[k] = sigs[a] + sigs[b]
        res["trades"][k] = execute(D, sigs[k], tv, fee)
    for c in PRIMARY + SECONDARY:
        res["controls"][c] = controls(D, res["trades"][c], tv, fee, c)
        res["stress"][c] = {"cost2x": execute(D, sigs[c], tv, 2 * fee, slip=2 * SLIP),
                            "lat500": execute(D, sigs[c], tv, fee, lat=500.0)}
    return res


def cmd_run(a) -> int:
    import resource_guard as rgd
    from study35 import cost
    _guard_ok()
    tv, fee = cost("MNQ")
    days = _days()
    dev = [d for d in days if DEV[0] <= d <= DEV[1]]
    sz = math.ceil(len(dev) / a.chunks); mine = dev[a.chunk * sz:(a.chunk + 1) * sz]
    if not mine:
        return 0
    j = days.index(mine[0]); warm = days[max(0, j - WARM):j]
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    hist: list = []
    with rgd.ResearchGuard(f"nexus-core-{a.chunk}", f"NEXUS-Kern DEV Teil {a.chunk + 1}/{a.chunks}") as g:
        for k, day in enumerate(warm + mine):
            g.check(); t0 = time.time()
            pth = os.path.join(out, f"{day}.json")
            D = _load(g, day)
            if day in mine and not os.path.exists(pth):
                res = process_day(D, make_ctx(day, hist, D, _same, tv), tv, fee)
                with open(pth + ".tmp", "w", encoding="utf-8") as f:
                    json.dump(res, f)
                os.replace(pth + ".tmp", pth)
            hist.append(day_summary(D)); hist = hist[-(D20_N + 5):]
            del D
            if k % 25 == 0:
                print(f"[core{a.chunk}] {day} {k + 1}/{len(warm) + len(mine)} {time.time() - t0:.2f}s", flush=True)
    print("RUN_DONE", flush=True)
    return 0


def boot_p(daily: np.ndarray, n_boot: int = 5000, seed: int = 20261226) -> float:
    """Einseitig: Anteil der Bootstrap-Mittel <= 0 (Tage als Bloecke, alle DEV-Tage inkl. Tage ohne Trade)."""
    if len(daily) < 5:
        return float("nan")
    rng = np.random.default_rng(seed)
    m = np.array([daily[rng.integers(0, len(daily), len(daily))].mean() for _ in range(n_boot)])
    return float((m <= 0).mean())


def stats(tbd: dict, days: list) -> dict:
    tr = [x for d in days for x in tbd.get(d, [])]
    daily = np.array([sum(x["net"] for x in tbd.get(d, [])) for d in days], dtype=np.float64)
    net = np.array([x["net"] for x in tr]); r = np.array([x["R"] for x in tr])
    pos = net[net > 0].sum() if len(net) else 0.0; neg = -net[net < 0].sum() if len(net) else 0.0
    sd = daily.std(ddof=1) if len(daily) > 1 else float("nan")
    return {"trades": len(tr), "days": len(days), "active_days": int(sum(1 for d in days if tbd.get(d))),
            "net": round(float(net.sum()), 2) if len(net) else 0.0,
            "net_per_trade": round(float(net.mean()), 3) if len(net) else None,
            "gross_per_trade_usd": round(float(np.mean([x["gross_usd"] for x in tr])), 3) if tr else None,
            "mean_R": round(float(r.mean()), 4) if len(r) else None, "pf": round(float(pos / neg), 3) if neg > 0 else None,
            "win": round(float((net > 0).mean()), 3) if len(net) else None,
            "t_day": round(float(daily.mean() / (sd / math.sqrt(len(daily)))), 3) if sd and sd > 0 else None,
            "p_boot": boot_p(daily) if tr else None,
            "reasons": {k: int(sum(1 for x in tr if x["reason"] == k)) for k in sorted({x["reason"] for x in tr})}}


def holm(pv: dict) -> dict:
    items = sorted(pv.items(), key=lambda kv: kv[1]); out = {}; run = 0.0
    for k, (c, p) in enumerate(items):
        run = max(run, min(1.0, (len(items) - k) * p)); out[c] = run
    return out


def cmd_report(a) -> int:
    _guard_ok()
    days_all = sorted(f[:-5] for f in os.listdir(os.path.join(a.out, "days")) if f.endswith(".json"))
    R = {}
    for d in days_all:
        with open(os.path.join(a.out, "days", f"{d}.json"), encoding="utf-8") as f:
            R[d] = json.load(f)
    days = [d for d in days_all if DEV[0] <= d <= DEV[1]]
    rep = {"version": VERSION, "generatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"), "days": len(days),
           "skipDays": int(sum(1 for d in days if R[d]["skip"])), "configs": {}, "gate": {}, "ablation": {}}
    names = list(CONFIGS) + list(KOMBI)
    tbd = {c: {d: R[d]["trades"].get(c, []) for d in days} for c in names}
    for c in names:
        s = stats(tbd[c], days)
        s["DEV-A"] = stats(tbd[c], [d for d in days if d <= DEV_A[1]])
        s["DEV-B"] = stats(tbd[c], [d for d in days if d >= DEV_B[0]])
        s["years"] = {y: stats(tbd[c], [d for d in days if d.startswith(y)])["net"] for y in ("2021", "2022", "2023", "2024")}
        rep["configs"][c] = s
    hp = holm({c: rep["configs"][c]["p_boot"] for c in PRIMARY if rep["configs"][c]["p_boot"] is not None})
    hs = holm({c: rep["configs"][c]["p_boot"] for c in SECONDARY if rep["configs"][c]["p_boot"] is not None})
    for c in PRIMARY + SECONDARY:
        s = rep["configs"][c]
        daily = {d: sum(x["net"] for x in tbd[c][d]) for d in days}
        best = set(sorted(daily, key=lambda d: daily[d], reverse=True)[:10])
        wo_best = round(sum(v for d, v in daily.items() if d not in best), 2)
        ctl_dir = [sum(R[d]["controls"][c]["dir"][str(sd)] for d in days) for sd in SEEDS]
        ctl_tim = [sum(R[d]["controls"][c]["time"][str(sd)][0] for d in days) for sd in SEEDS]
        ctl_tim_n = [sum(R[d]["controls"][c]["time"][str(sd)][1] for d in days) for sd in SEEDS]
        cost2 = round(sum(x["net"] for d in days for x in R[d]["stress"][c]["cost2x"]), 2)
        lat5 = round(sum(x["net"] for d in days for x in R[d]["stress"][c]["lat500"]), 2)
        yrs_pos = sum(1 for y in ("2021", "2022", "2023") if (s["years"][y] or 0) > 0)
        g = {"role": "primaer" if c in PRIMARY else "sekundaer", "holm_p": hp.get(c) if c in PRIMARY else hs.get(c), "pf": s["pf"], "devA": s["DEV-A"]["net"], "devB": s["DEV-B"]["net"], "years_pos_of_3": yrs_pos,
             "net_without_best10": wo_best, "ctl_dir_mean": round(float(np.mean(ctl_dir)), 2),
             "ctl_dir_p": round(float(np.mean([x >= s["net"] for x in ctl_dir])), 3),
             "ctl_time_mean": round(float(np.mean(ctl_tim)), 2), "ctl_time_trades_mean": round(float(np.mean(ctl_tim_n)), 1),
             "cost2x": cost2, "lat500": lat5, "trades": s["trades"]}
        g["checks"] = {"holm<0.05": g["holm_p"] is not None and g["holm_p"] < 0.05, "pf>=1.15": (s["pf"] or 0) >= 1.15,
                       "devA>0": s["DEV-A"]["net"] > 0, "devB>0": s["DEV-B"]["net"] > 0, "years>=2of3": yrs_pos >= 2,
                       "ohne_best10>0": wo_best > 0, "zufall_p<0.05": g["ctl_dir_p"] < 0.05, "kosten2x>0": cost2 > 0,
                       "latenz500>0": lat5 > 0, f"trades>={MIN_TRADES}": s["trades"] >= MIN_TRADES}
        g["passed"] = all(g["checks"].values())
        if c in PRIMARY:
            g["verdict"] = ("UNTERPOWERT" if s["trades"] < MIN_TRADES else ("DEV-GATE BESTANDEN" if g["passed"] else "VERWORFEN"))
        else:
            g["verdict"] = "sekundaer (beschreibend, keine Freigabe)"
        rep["gate"][c] = g
    for sname in ("KOMBI", "N1", "N2"):
        full = {d: sum(x["net"] for x in tbd[f"{sname}-FULL"][d]) for d in days}
        for ab in ("noL1", "noL2", "noOF", "noL5"):
            other = {d: sum(x["net"] for x in tbd[f"{sname}-{ab}"][d]) for d in days}
            diff = np.array([full[d] - other[d] for d in days])
            rng = np.random.default_rng(7)
            bs = np.array([diff[rng.integers(0, len(diff), len(diff))].sum() for _ in range(2000)])
            rep["ablation"][f"{sname}-{ab}"] = {"full_minus_ablation": round(float(diff.sum()), 2),
                                                "ci95": [round(float(np.percentile(bs, 2.5)), 2), round(float(np.percentile(bs, 97.5)), 2)]}
    os.makedirs(a.out, exist_ok=True)
    with open(os.path.join(a.out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(rep, f, ensure_ascii=False, indent=1)
    print(json.dumps({c: {k: rep["configs"][c][k] for k in ("trades", "net", "net_per_trade", "pf", "mean_R", "t_day")} for c in names},
                     ensure_ascii=False))
    print(json.dumps({c: {"verdict": rep["gate"][c]["verdict"], **rep["gate"][c]["checks"]} for c in PRIMARY + SECONDARY},
                     ensure_ascii=False))
    if a.log:
        import research_register as rr
        for c in names:
            s = rep["configs"][c]
            res = {"trades": s["trades"], "net": s["net"], "pf": s["pf"], "meanR": s["mean_R"], "pBoot": s["p_boot"]}
            if c in PRIMARY + SECONDARY:
                res.update({"pHolm": rep["gate"][c]["holm_p"], "verdict": rep["gate"][c]["verdict"]})
            cfgd = CONFIGS[c] if c in CONFIGS else {"union": list(KOMBI[c]), "onePosition": True}
            rr.log_experiment(f"NEXUS/CORE1/{c}", VERSION, {"config": cfgd, "primary": c in PRIMARY}, DEV[0], DEV[1],
                              "development", res)
    return 0


def decisions_doc(D: DayData, ctx: dict, tv: float, fee: float, tick: float) -> dict:
    """nexus-decisions-1: nur Werte, die der Kern berechnet (Ereignisse + ausgefuehrte Trades von N1-FULL und N2-FULL)."""
    log: list = []
    sigs = day_signals(D, ctx, {c: CONFIGS[c] for c in KOMBI["KOMBI-FULL"]}, log)
    allsig = sorted([s for c in KOMBI["KOMBI-FULL"] for s in sigs[c]], key=lambda s: s["T"])
    trades = execute(D, allsig, tv, fee)
    skip = ctx.get("q") is None or ctx["q"] < Q_SKIP
    return {"schema": "nexus-decisions-1", "day": D.day, "strategy": "NEXUS KOMBI-FULL (N1 + N2, eine Position)", "version": VERSION,
            "generatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"), "events": log,
            "trades": [{"tDec": x["T"], "side": x["side"], "entryT": x["entry_ts"], "entryPx": round(x["fill"] * tick, 2),
                        "stopPx": round(x["stop"] * tick, 2), "targetPx": None if x["target"] is None else round(x["target"] * tick, 2),
                        "exitT": x["exit_ts"], "exitPx": round(x["px"] * tick, 2), "reason": REASON_MAP.get(x["reason"], "session_end"),
                        "contracts": 1, "feesUsd": x["fees"], "slippageTicks": 2 * SLIP, "grossUsd": x["gross_usd"],
                        "netUsd": x["net"]} for x in trades],
            "skipped": {"dayFilter": bool(skip), "reason": ("Erwartete Bewegung Q unter 0,8 oder unbekannt" if skip else None)}}


def cmd_decisions(a) -> int:
    import resource_guard as rgd
    from study35 import cost
    _guard_ok()
    tv, fee = cost("MNQ"); tick = tick_size("MNQ")
    days = _days(); day = a.day
    if not (DEV[0] <= day <= DEV[1]) or day not in days:
        raise SystemExit(f"{day}: kein DEV-Handelstag mit beiden Instrumenten")
    j = days.index(day); hist = []
    with rgd.ResearchGuard("nexus-core-decisions", f"NEXUS-Entscheidungsprotokoll {day}") as g:
        for pd in days[max(0, j - WARM):j]:
            g.check(); hist.append(day_summary(_load(g, pd)))
        D = _load(g, day)
        doc = decisions_doc(D, make_ctx(day, hist, D, _same, tv), tv, fee, tick)
    os.makedirs(a.out, exist_ok=True)
    with open(os.path.join(a.out, f"{day}.json"), "w", encoding="utf-8") as f:
        json.dump(doc, f, ensure_ascii=False)
    print(f"{day}: {len(doc['events'])} Ereignisse, {len(doc['trades'])} Trades")
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--chunk", type=int, default=0); r.add_argument("--chunks", type=int, default=1)
    r.add_argument("--out", default=OUT)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    dd = sub.add_parser("decisions"); dd.add_argument("--day", required=True)
    dd.add_argument("--out", default=os.environ.get("FOB_NEXUS_DECISIONS", "A:/FOB-Data/_state/nexus/decisions"))
    a = ap.parse_args(argv)
    return {"run": cmd_run, "report": cmd_report, "decisions": cmd_decisions}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
