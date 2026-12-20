"""Python port of OpeningImpulsePullback.Detect (price variant OIP-P, docs/LUCID_21D_FREEZE.md, frozen 2026-12-07).

The C# detector uses a causal session VWAP from footprint price levels. On 1m OHLCV only an approximation exists:
vwap_mode="bar" -> cumulative sum(typical price * volume) / sum(volume) from the session start, typical = (H+L+C)/3.
This is NOT invented order flow (no delta, no POC); the deviation from the footprint VWAP is measured on 2026 MNQ data
(parity gate) before the NQ 2023-2025 test is read.
Bars: DataFrame indexed by bar OPEN time (UTC), columns open/high/low/close/volume, restricted to the session window.
"""
from datetime import timedelta

import numpy as np

RANGE_MIN, PULLBACK_BARS = 15, 10


def bar_vwap(bars):
    tp = (bars["high"] + bars["low"] + bars["close"]) / 3.0
    v = bars["volume"].astype(float)
    cv = v.cumsum().to_numpy()
    with np.errstate(invalid="ignore", divide="ignore"):
        out = (tp * v).cumsum().to_numpy() / cv
    out[cv <= 0] = np.nan
    return out


def detect(bars, start, close_out, tick=0.25, vwap=None):
    """Returns dict(long, decided, ref, stop) or dict(block=reason)."""
    if vwap is None:
        vwap = bar_vwap(bars)
    pos = {t: i for i, t in enumerate(bars.index)}
    o = bars["open"].to_numpy(); h = bars["high"].to_numpy(); l = bars["low"].to_numpy(); c = bars["close"].to_numpy()
    hi, lo = -np.inf, np.inf
    for m in range(RANGE_MIN):
        k = pos.get(start + timedelta(minutes=m))
        if k is None:
            return {"block": "Eroeffnungsrange unvollstaendig"}
        hi = max(hi, h[k]); lo = min(lo, l[k])
    known = start + timedelta(minutes=RANGE_MIN)
    act = -1; lg = False; t5 = known
    while t5 + timedelta(minutes=5) <= close_out:
        last = -1
        for m in range(5):
            k = pos.get(t5 + timedelta(minutes=m))
            if k is None:
                return {"block": "Datenluecke vor Aktivierung"}
            last = k
        cl = c[last]; v = vwap[last]
        if np.isnan(v):
            return {"block": "VWAP nicht verfuegbar"}
        if cl > hi and cl > v:
            act, lg = last, True; break
        if cl < lo and cl < v:
            act, lg = last, False; break
        t5 += timedelta(minutes=5)
    if act < 0:
        return {"block": "keine Aktivierung bis Close-Out"}
    act_close = bars.index[act] + timedelta(minutes=1)
    level = hi if lg else lo
    p = -1
    for m in range(PULLBACK_BARS):
        k = pos.get(act_close + timedelta(minutes=m))
        if k is None:
            return {"block": "Datenluecke im Pullback-Fenster"}
        if (l[k] <= level) if lg else (h[k] >= level):
            p = k; break
    if p < 0:
        return {"block": "kein Ruecklauf in 10 Kerzen"}
    vp = vwap[p]
    holds = (c[p] > level and c[p] > vp) if lg else (c[p] < level and c[p] < vp)
    if not holds:
        return {"block": "erste Beruehrung haelt nicht"}
    cidx = pos.get(bars.index[p] + timedelta(minutes=1))
    if cidx is None:
        return {"block": "Bestaetigungskerze fehlt"}
    vc = vwap[cidx]
    conf = (c[cidx] > h[p] and c[cidx] > vc) if lg else (c[cidx] < l[p] and c[cidx] < vc)
    if not conf:
        return {"block": "keine Bestaetigung"}
    decided = bars.index[cidx] + timedelta(minutes=1)
    stop = (min(l[p], l[cidx]) - tick) if lg else (max(h[p], h[cidx]) + tick)
    return {"long": lg, "decided": decided, "ref": c[cidx], "stop": stop}
