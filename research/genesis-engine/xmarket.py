"""Mehrmarkt-Zugriff auf die lokale Tick-DB (MNQ + ES/MES), ohne eingefrorene Module zu aendern.

Hintergrund: Nutzer-Wunsch vom 24.12.2026 - S&P 500 (ES) als Richtungs-/Bestaetigungsmarkt, Ausfuehrung weiter in MNQ.
Die ES-Tagesdateien entstehen mit derselben Pipeline (dlm.py + FobApiProbe, Konfiguration ausserhalb des Repos) unter
<Tick-DB>/<Instrument>/<Instrument>.CONT/<Jahr>/<Tag>.parquet. Dieses Modul liest nur; es laedt nie mehr als einen Tag je
Instrument gleichzeitig (Regel no-unbounded-tickdb-queries) und nur ueber den ResearchGuard.

Bausteine fuer spaetere Studien:
  good_days / common_days  - nur Tage mit Status COMPLETE* in BEIDEN Maerkten
  load_ticks               - ein Tag eines Instruments als study12.Ticks
  last_price_at            - letzter Preis je Rasterzeitpunkt (kein Vorgriff: Trades mit Zeit <= Rasterpunkt)
  signed_volume_between    - Aggressor-Delta je Rasterintervall (t_i-1, t_i]
  rel_divergence           - Renditedifferenz zweier Maerkte ueber ein Rueckblickfenster (Mesfin 2026, Klasse B)
  smt_flags                - SMT-Divergenz: ein Markt macht ein neues Hoch/Tief des Fensters, der andere nicht
"""
from __future__ import annotations

import json
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402

INSTRUMENTS = ("MNQ", "ES", "MES")
COLS = ["timestamp_utc", "price_ticks", "volume", "side"]


def tick_path(instr: str, day: str, root: str | None = None) -> str:
    if instr not in INSTRUMENTS:
        raise ValueError(f"unbekanntes Instrument {instr}")
    return os.path.join(root or bars1m.ROOT, instr, f"{instr}.CONT", day[:4], f"{day}.parquet")


def manifest(instr: str, day: str, root: str | None = None) -> dict | None:
    p = tick_path(instr, day, root).replace(".parquet", ".manifest.json")
    if not os.path.exists(p):
        return None
    with open(p, encoding="utf-8") as fh:
        return json.load(fh)


def _status(m: dict | None) -> str | None:
    if not m:
        return None
    return m.get("status") or (m.get("qa") or {}).get("status")


def good_days(instr: str, start: str, end: str, root: str | None = None) -> list[str]:
    base = os.path.join(root or bars1m.ROOT, instr, f"{instr}.CONT")
    if not os.path.isdir(base):
        return []
    out = []
    for y in sorted(os.listdir(base)):
        yd = os.path.join(base, y)
        if not os.path.isdir(yd) or not (start[:4] <= y <= end[:4]):
            continue
        for fn in sorted(os.listdir(yd)):
            if fn.endswith(".parquet"):
                d = fn[:-8]
                if start <= d <= end and _status(manifest(instr, d, root)) in bars1m.GOOD:
                    out.append(d)
    return out


def common_days(a: str, b: str, start: str, end: str, root: str | None = None) -> list[str]:
    sb = set(good_days(b, start, end, root))
    return [d for d in good_days(a, start, end, root) if d in sb]


def load_ticks(g, instr: str, day: str, root: str | None = None):
    import study12 as s12
    tb = g.read_day(tick_path(instr, day, root), COLS)
    T = s12.Ticks(day, tb.column("timestamp_utc").cast("int64").to_numpy(), tb.column("price_ticks").to_numpy(),
                  tb.column("volume").to_numpy(), tb.column("side").fill_null(0).to_numpy(zero_copy_only=False))
    del tb
    return T


def last_price_at(t: np.ndarray, p: np.ndarray, grid: np.ndarray) -> np.ndarray:
    """Preis des letzten Trades mit Zeit <= grid[i]; NaN vor dem ersten Trade."""
    i = np.searchsorted(t, grid, "right") - 1
    out = np.full(len(grid), np.nan)
    ok = i >= 0
    out[ok] = p[i[ok]]
    return out


def signed_volume_between(t: np.ndarray, s: np.ndarray, v: np.ndarray, grid: np.ndarray) -> np.ndarray:
    """Aggressor-Delta je Intervall (grid[i-1], grid[i]]; erstes Intervall = alles <= grid[0]."""
    sv = np.where(s > 0, v, np.where(s < 0, -v, 0)).astype(np.int64)
    c = np.concatenate(([0], np.cumsum(sv)))
    k = np.searchsorted(t, grid, "right")
    cum = c[k]
    return np.diff(np.concatenate(([0], cum)))


def rel_divergence(pa: np.ndarray, pb: np.ndarray, look: int) -> np.ndarray:
    """Log-Rendite(a) - Log-Rendite(b) ueber 'look' Rasterschritte; NaN, solange das Fenster unvollstaendig ist."""
    la, lb = np.log(pa), np.log(pb)
    out = np.full(len(pa), np.nan)
    if look < len(pa):
        out[look:] = (la[look:] - la[:-look]) - (lb[look:] - lb[:-look])
    return out


def smt_flags(ha: np.ndarray, la: np.ndarray, hb: np.ndarray, lb: np.ndarray, look: int) -> tuple[np.ndarray, np.ndarray]:
    """SMT je Rasterschritt i (nur Werte bis i): 'bear' = a macht neues Hoch der letzten 'look' Schritte, b nicht
    (oder umgekehrt); 'bull' analog mit Tiefs. Liefert (bear, bull) als bool-Arrays."""
    n = len(ha)
    bear = np.zeros(n, bool); bull = np.zeros(n, bool)
    for i in range(look, n):
        a_hi = ha[i] > np.max(ha[i - look:i]); b_hi = hb[i] > np.max(hb[i - look:i])
        a_lo = la[i] < np.min(la[i - look:i]); b_lo = lb[i] < np.min(lb[i - look:i])
        bear[i] = a_hi != b_hi
        bull[i] = a_lo != b_lo
    return bear, bull
