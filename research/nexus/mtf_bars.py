"""NEXUS MTF-Kerzen (MTF-V1.0): alle Kerzenarten aus DENSELBEN Ticks, jede Kerze mit Verfuegbarkeitszeit (kausal).

Eingabe: Trades einer Session in Feed-Reihenfolge – t (ns UTC, aufsteigend), p (Preis in Ticks), v (Volumen),
side (+1 Kaeufer-Aggressor, -1 Verkaeufer-Aggressor, 0 unbekannt).

Jede Kerzenreihe ist ein dict gleich langer numpy-Arrays:
  t0     Start (Zeitkerzen: Rasterbeginn; sonst Zeit des ersten Trades)
  avail  fruehester Zeitpunkt, ab dem die Kerze als ABGESCHLOSSEN bekannt ist:
           Zeitkerzen ............ Rasterende (Uhr; Trades mit t == Rasterende gehoeren zur Folgekerze)
           Range / RangeXV ....... Zeit des Bruchtrades (= erster Trade der Folgekerze)
           Volumen / Tickanzahl .. Zeit des Trades, der die Kerze fuellt
           Session (Tag, RTH) .... Sessionende
         Die letzte Kerze ohne Abschlussereignis hat avail = NIE (int64-Maximum), ausser session_complete=True
         (dann Sessionende bzw. Zeit des letzten Trades).
  i0, i1 erster/letzter Trade-Index (inklusive); o h l c v buy sell delta n
Abfragen: closed_count(bars, T) = Zahl der bei T abgeschlossenen Kerzen (avail <= T) – nie mehr;
forming(...) = laufende Kerze nur aus Trades mit t <= T. Damit kann kein Zeitrahmenwechsel Zukunftswerte liefern:
eine Entscheidung bei T sieht in JEDER Reihe nur Kerzen mit avail <= T plus die aus Trades <= T gebildete laufende Kerze.
Praefix-Invarianz (gleiche abgeschlossene Kerzen bei abgeschnittenen und vollen Daten) ist per Test abgesichert.

RangeXV/4RxV nutzt die ATAS-paritaetsgepruefte Engine genesis-engine/rangexv.py (unveraendert, nur importiert).
Renko ist NICHT implementiert.
"""
from __future__ import annotations

import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
GE = os.path.normpath(os.path.join(HERE, "..", "genesis-engine"))
if GE not in sys.path:
    sys.path.insert(0, GE)
import rangexv as rx  # noqa: E402

VERSION = "MTF-V1.0"
NEVER = np.iinfo(np.int64).max
NS = 1_000_000_000
MIN_NS = 60 * NS
FIELDS = ("t0", "avail", "i0", "i1", "o", "h", "l", "c", "v", "buy", "sell", "delta", "n")


def _arr(t, p, v, side):
    t = np.asarray(t, dtype=np.int64); p = np.asarray(p, dtype=np.int64)
    v = np.asarray(v, dtype=np.int64); s = np.asarray(side, dtype=np.int64)
    if not (len(t) == len(p) == len(v) == len(s)):
        raise ValueError("Arrays ungleich lang")
    if len(t) > 1 and np.any(np.diff(t) < 0):
        raise ValueError("Zeitstempel nicht aufsteigend")
    return t, p, v, s


def _empty() -> dict:
    return {k: np.zeros(0, dtype=np.int64) for k in FIELDS}


def _agg(starts: np.ndarray, t, p, v, s) -> dict:
    """Kerzen aus Startindizes (aufsteigend, starts[0] == 0)."""
    n = len(t)
    if n == 0 or len(starts) == 0:
        return _empty()
    ends = np.append(starts[1:], n) - 1
    buy_v = np.where(s > 0, v, 0); sell_v = np.where(s < 0, v, 0)
    out = {
        "i0": starts.astype(np.int64), "i1": ends.astype(np.int64),
        "o": p[starts], "c": p[ends],
        "h": np.maximum.reduceat(p, starts), "l": np.minimum.reduceat(p, starts),
        "v": np.add.reduceat(v, starts), "buy": np.add.reduceat(buy_v, starts), "sell": np.add.reduceat(sell_v, starts),
        "n": (ends - starts + 1).astype(np.int64), "t0": t[starts],
    }
    out["delta"] = out["buy"] - out["sell"]
    return out


def time_bars(t, p, v, side, period_ns: int, origin_ns: int = 0) -> dict:
    """Zeitkerzen [Start, Start + Periode) im Raster origin + k * Periode; avail = Rasterende. Leere Raster entfallen."""
    t, p, v, s = _arr(t, p, v, side)
    if len(t) == 0:
        return _empty()
    b = origin_ns + ((t - origin_ns) // period_ns) * period_ns
    starts = np.concatenate(([0], np.nonzero(np.diff(b))[0] + 1))
    out = _agg(starts, t, p, v, s)
    out["t0"] = b[starts]
    out["avail"] = b[starts] + period_ns
    return out


def _last_avail(out: dict, t, session_complete: bool, session_end_ns: int | None):
    if len(out["i0"]) == 0:
        return out
    out["avail"][-1] = (session_end_ns if session_end_ns is not None else int(t[-1])) if session_complete else NEVER
    return out


def tick_bars(t, p, v, side, n_trades: int, session_complete: bool = False, session_end_ns: int | None = None) -> dict:
    t, p, v, s = _arr(t, p, v, side)
    if len(t) == 0:
        return _empty()
    starts = np.arange(0, len(t), n_trades, dtype=np.int64)
    out = _agg(starts, t, p, v, s)
    out["avail"] = t[out["i1"]].copy()
    if out["n"][-1] < n_trades:
        _last_avail(out, t, session_complete, session_end_ns)
    return out


def volume_bars(t, p, v, side, volume: int, session_complete: bool = False, session_end_ns: int | None = None) -> dict:
    """Kerze schliesst mit dem Trade, der das kumulierte Volumen >= volume bringt (dessen Volumen zaehlt ganz zur Kerze)."""
    t, p, v, s = _arr(t, p, v, side)
    if len(t) == 0:
        return _empty()
    starts = [0]; acc = 0
    vl = v.tolist()
    for i, x in enumerate(vl):
        acc += x
        if acc >= volume and i + 1 < len(vl):
            starts.append(i + 1); acc = 0
    starts = np.asarray(starts, dtype=np.int64)
    out = _agg(starts, t, p, v, s)
    out["avail"] = t[out["i1"]].copy()
    if out["v"][-1] < volume:
        _last_avail(out, t, session_complete, session_end_ns)
    return out


def range_bars(t, p, v, side, r_ticks: int, session_complete: bool = False, session_end_ns: int | None = None) -> dict:
    """Einfache Range-Kerzen: neue Kerze, sobald max(H, x) - min(L, x) > R; der Bruchtrade eroeffnet die neue Kerze."""
    t, p, v, s = _arr(t, p, v, side)
    if len(t) == 0:
        return _empty()
    pl = p.tolist(); starts = [0]; hi = lo = pl[0]
    for i in range(1, len(pl)):
        x = pl[i]
        if max(hi, x) - min(lo, x) > r_ticks:
            starts.append(i); hi = lo = x
        else:
            hi = max(hi, x); lo = min(lo, x)
    starts = np.asarray(starts, dtype=np.int64)
    out = _agg(starts, t, p, v, s)
    out["avail"] = np.append(t[starts[1:]], NEVER).astype(np.int64)
    return _last_avail(out, t, session_complete, session_end_ns)


def rangexv_bars(t, p, v, side, period: int = 4, scale: int = 4, session_complete: bool = False,
                 session_end_ns: int | None = None, footprint: bool = False) -> dict:
    """ATAS Range XV (4RxV = period 4) ueber genesis-engine/rangexv.build_session; avail = Zeit des Bruchtrades."""
    t, p, v, s = _arr(t, p, v, side)
    if len(t) == 0:
        return _empty()
    bars = rx.build_session(p, v, s, t, scale, period, footprint)
    k = len(bars)
    out = {key: np.zeros(k, dtype=np.int64) for key in FIELDS}
    for j, b in enumerate(bars):
        out["t0"][j] = b.t; out["i0"][j] = b.i0; out["o"][j] = b.o; out["h"][j] = b.h; out["l"][j] = b.l; out["c"][j] = b.c
        out["v"][j] = b.v; out["buy"][j] = b.ask; out["sell"][j] = b.bid; out["n"][j] = b.ticks
    out["delta"] = out["buy"] - out["sell"]
    out["i1"] = np.append(out["i0"][1:] - 1, len(t) - 1).astype(np.int64)
    out["avail"] = np.append(out["t0"][1:], NEVER).astype(np.int64)
    if footprint:
        out["fp"] = [dict(b.fp) for b in bars]
    return _last_avail(out, t, session_complete, session_end_ns)


def session_bar(t, p, v, side, start_ns: int, end_ns: int) -> dict:
    """Eine Kerze fuer [start_ns, end_ns) (z. B. RTH 09:30-16:00 ET oder die ganze CME-Session); avail = end_ns."""
    t, p, v, s = _arr(t, p, v, side)
    m = (t >= start_ns) & (t < end_ns)
    if not m.any():
        return _empty()
    idx = np.nonzero(m)[0]
    out = _agg(np.asarray([0]), t[idx], p[idx], v[idx], s[idx])
    out["i0"] = np.asarray([idx[0]]); out["i1"] = np.asarray([idx[-1]])
    out["t0"] = np.asarray([start_ns], dtype=np.int64); out["avail"] = np.asarray([end_ns], dtype=np.int64)
    return out


def closed_count(bars: dict, T: int) -> int:
    """Zahl der bei T abgeschlossenen Kerzen. avail ist nicht fallend, daher binaere Suche."""
    return int(np.searchsorted(bars["avail"], int(T), "right"))


def forming(t, p, v, side, bars: dict, T: int) -> dict | None:
    """Laufende Kerze bei T: Trades nach der letzten abgeschlossenen Kerze bis einschliesslich t <= T."""
    t, p, v, s = _arr(t, p, v, side)
    k = closed_count(bars, T)
    lo = int(bars["i1"][k - 1]) + 1 if k > 0 else 0
    hi = int(np.searchsorted(t, int(T), "right"))
    if hi <= lo:
        return None
    seg = slice(lo, hi)
    buy = int(np.where(s[seg] > 0, v[seg], 0).sum()); sell = int(np.where(s[seg] < 0, v[seg], 0).sum())
    return {"i0": lo, "i1": hi - 1, "o": int(p[lo]), "h": int(p[seg].max()), "l": int(p[seg].min()), "c": int(p[hi - 1]),
            "v": int(v[seg].sum()), "buy": buy, "sell": sell, "delta": buy - sell, "n": hi - lo}


def footprint(bars: dict, p, v, side) -> dict:
    """Footprint aller Kerzen: Volumen je (Kerze, Preis) getrennt nach Aggressor (bid = Verkaeufer, ask = Kaeufer)."""
    p = np.asarray(p, dtype=np.int64); v = np.asarray(v, dtype=np.int64); s = np.asarray(side, dtype=np.int64)
    if len(bars["i0"]) == 0:
        return {"bar": np.zeros(0, np.int64), "price": np.zeros(0, np.int64), "bid": np.zeros(0, np.int64), "ask": np.zeros(0, np.int64)}
    lens = (bars["i1"] - bars["i0"] + 1)
    first, last = int(bars["i0"][0]), int(bars["i1"][-1])
    bar_of = np.repeat(np.arange(len(lens), dtype=np.int64), lens)
    pp = p[first:last + 1]; vv = v[first:last + 1]; ss = s[first:last + 1]
    key = bar_of * (1 << 32) + (pp - pp.min())
    uk, inv = np.unique(key, return_inverse=True)
    bid = np.bincount(inv, weights=np.where(ss < 0, vv, 0), minlength=len(uk)).astype(np.int64)
    ask = np.bincount(inv, weights=np.where(ss > 0, vv, 0), minlength=len(uk)).astype(np.int64)
    return {"bar": (uk >> 32).astype(np.int64), "price": (uk & ((1 << 32) - 1)).astype(np.int64) + int(pp.min()),
            "bid": bid, "ask": ask}


def standard_set(t, p, v, side, session_complete: bool = False, session_end_ns: int | None = None,
                 rxv_scale: int = 4) -> dict:
    """Standard-Satz fuer NEXUS: 1 s, 1/3/5/15/30/60 min, 4RxV."""
    out = {f"S{k}": time_bars(t, p, v, side, k * NS) for k in (1,)}
    for m in (1, 3, 5, 15, 30, 60):
        out[f"M{m}"] = time_bars(t, p, v, side, m * MIN_NS)
    out["4RxV"] = rangexv_bars(t, p, v, side, 4, rxv_scale, session_complete, session_end_ns)
    return out
