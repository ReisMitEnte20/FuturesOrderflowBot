"""GENESIS Studie 38 - Bibliothek normierter Orderflow-Ereignisse auf NQ und ES; genau EINE Hypothese wird nach einer
vorab festgelegten Regel nur auf DEV-A ausgewaehlt. Protokoll docs/genesis/STUDY38_PROTOKOLL.md (vor jedem Lauf mit
Renditen eingefroren).

Ereignisse je Instrument auf einem 1-s-Raster ab 09:30 ET; Zustand je Sekunde = alle Trades mit Zeit <= Rastersekunde.
Entscheidungen 09:35-15:30 ET (IBX ab 10:00). Schwellen = Median der Tageswerte der letzten 20 Handelstage je Instrument
(kausal), damit 2019/2020 mit wenig Volumen vergleichbar viele Ereignisse liefern.
  BURST    |Aggressor-Delta 30 s| >= P99,5                                                Richtung = Vorzeichen des Deltas
  ABSORB   Volumen 60 s >= P90, |Delta 60 s| >= P90, Preis 60 s nicht in Delta-Richtung     Richtung = Delta
  DIVERGE  neues RTH-Hoch, letztes Hoch >= 5 min alt, Kum.-Delta <= Kum.-Delta am letzten Hoch - P90(|Delta 60 s|)
           Richtung = Ausbruch (+1); Tiefs gespiegelt
  SMT      neues RTH-Hoch (letztes >= 5 min alt), Partner unter seinem RTH-Hoch, dessen letztes Hoch >= 5 min alt
           Richtung = Ausbruch; Tiefs gespiegelt
  LAG      Partner 30-s-Rendite >= 2 sigma30, eigene <= 0,5 sigma30 in diese Richtung     Richtung = Partner
  IBX      erster Bruch der Anfangsspanne 09:30-10:00 mit Volumen 60 s >= P80, je Seite einmal   Richtung = Bruch
  VWAPX    Kreuzung des RTH-VWAP mit Delta 60 s >= P90 in Kreuzungsrichtung                  Richtung = Kreuzung
Handel: CONT (mit der Ereignisrichtung) oder REV (dagegen), Haltedauer 2/5/15/30 min, je Familie/Instrument/Dauer nur
eine Position. Einstieg erster Trade ab Ereignis + 100 ms, Ausstieg erster Trade ab min(Einstieg + Dauer, Sessionende-
Zeit) + 100 ms, 1 Tick Slippage je Seite, 0,50 USD je Seite (Lucid), Tickwerte aus config. Kein Stop (Zeitausstiege).
Keine Orders, nur Forschung.

  python -I study38.py run --period DEV --chunk 0 1 2 3
  python -I study38.py select                 nur DEV-A, 56 Kandidaten, alle im Register
  python -I study38.py confirm                DEV-B, nur der ausgewaehlte Kandidat
  python -I study38.py run --period TEST --chunk 0 1 2 3     NUR nach bestandener Bestaetigung
  python -I study38.py report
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

import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study35 as s35  # noqa: E402
import xmarket as xm  # noqa: E402

NS = b6.NS
OUT = os.environ.get("FOB_STUDY38_OUT", "A:/FOB-Data/_state/research/study38")
LOCK_NAME = "STUDY38_PROTOKOLL.lock.json"
STRATEGY = "S38-EVENT-LIBRARY"
CHUNKS = 4
DEV, DEV_A, DEV_B, TEST, PERIODS = s35.DEV, s35.DEV_A, s35.DEV_B, s35.TEST, s35.PERIODS
INSTR = s35.INSTR                                  # MNQ auf NQ-Preisen, MES auf ES-Preisen
PARTNER = {"MNQ": "ES", "ES": "MNQ"}

# ------------------------------------------------------------------------------------------- Regeln (vorab fest)
NORM_DAYS = 20
FAMILIES = ("BURST", "ABSORB", "DIVERGE", "SMT", "LAG", "IBX", "VWAPX")
HORIZONS = (120, 300, 900, 1800)                   # Sekunden
MODES = ("CONT", "REV")
GRID_S = 23400                                     # 09:30:00 .. 16:00:00
K_START, K_END, K_IB = 300, 21600, 1800            # 09:35, 15:30, 10:00
FRESH_S = 300                                      # letztes Extrem mindestens 5 min alt
QS = {"s30": 99.5, "v60_hi": 90.0, "v60_mid": 80.0, "d60": 90.0}
LAG_Z, LAG_OWN = 2.0, 0.5
SEL = {"trades_min": 150, "t_min": 2.0}            # Auswahl auf DEV-A
CONFIRM_T = 1.65                                   # Bestaetigung auf DEV-B
TEST_T = 2.0                                       # 2019+2020 (Block schon fuer 8 Hypothesen benutzt -> strenger)
LAT_NS, SLIP = s35.LAT_NS, s35.SLIP


# ------------------------------------------------------------------------------------------- Bausteine (rein, getestet)
def _lag(a: np.ndarray, w: int) -> np.ndarray:
    out = np.full(len(a), np.nan)
    out[w:] = a[w:] - a[:-w]
    return out


def grid(T, day: str) -> dict | None:
    """1-s-Raster k = 0..23400 ab 09:30:00 ET. Je Sekunde: letzter Preis, RTH-Hoch/-Tief, neue Extreme, Kum.-Delta und
    VWAP seit 09:30, Delta 30/60 s, Volumen 60 s, Preisaenderung 30/60 s; Anfangsspanne 09:30-10:00."""
    if T.n == 0:
        return None
    t0 = b6.et_ns(day, 9, 30)
    g = t0 + np.arange(GRID_S + 1, dtype=np.int64) * NS
    idx = np.searchsorted(T.t, g, "right")                       # Anzahl Trades mit t <= g
    i0 = int(np.searchsorted(T.t, t0, "left"))                    # erster RTH-Trade
    if idx[-1] - i0 < 100:
        return None
    sv = np.concatenate(([0], np.cumsum(T.s * T.v)))
    pv = np.concatenate(([0.0], np.cumsum(T.p.astype(np.float64) * T.v)))
    P = T.p[np.maximum(idx - 1, 0)].astype(np.float64)
    P[idx == 0] = np.nan
    starts = np.concatenate(([i0], idx[:-1]))
    hi = np.full(GRID_S + 1, -np.inf); lo = np.full(GRID_S + 1, np.inf)
    nz = np.flatnonzero(idx - starts > 0)
    if len(nz):
        seg = T.p[:idx[-1]].astype(np.float64)                  # Segmente sind lueckenlos -> reduceat korrekt
        hi[nz] = np.maximum.reduceat(seg, starts[nz]); lo[nz] = np.minimum.reduceat(seg, starts[nz])
    RH = np.maximum.accumulate(hi); RL = np.minimum.accumulate(lo)
    nh = np.zeros(GRID_S + 1, bool); nl = np.zeros(GRID_S + 1, bool)
    nh[1:] = (hi[1:] > RH[:-1]) & np.isfinite(RH[:-1])
    nl[1:] = (lo[1:] < RL[:-1]) & np.isfinite(RL[:-1])
    ar = np.arange(GRID_S + 1)
    mh, ml = nh.copy(), nl.copy()
    fin = np.isfinite(RH)
    if fin.any():
        f0 = int(np.argmax(fin)); mh[f0] = ml[f0] = True          # erstes RTH-Extrem zaehlt als Zeitpunkt
    last_h = np.maximum.accumulate(np.where(mh, ar, -1)); last_l = np.maximum.accumulate(np.where(ml, ar, -1))
    SVg = sv[idx].astype(np.float64); CVg = T.cv[idx].astype(np.float64)
    vol = CVg - float(T.cv[i0])
    with np.errstate(invalid="ignore", divide="ignore"):
        VW = np.where(vol > 0, (pv[idx] - pv[i0]) / vol, np.nan)
    return {"day": day, "t0": int(t0), "g": g, "P": P, "RH": RH, "RL": RL, "nh": nh, "nl": nl, "last_h": last_h, "last_l": last_l,
            "CD": SVg - float(sv[i0]), "VW": VW, "S30": _lag(SVg, 30), "V60": _lag(CVg, 60), "D60": _lag(SVg, 60),
            "dP60": _lag(P, 60), "dP30": _lag(P, 30), "ibh": float(hi[:K_IB].max()), "ibl": float(lo[:K_IB].min())}


def day_stats(G: dict, k_end: int = K_END) -> dict:
    """Tageswerte fuer die Normierung kuenftiger Tage (Fenster 09:35 bis k_end)."""
    w = slice(K_START, k_end + 1)

    def q(a: np.ndarray, p: float) -> float:
        a = a[np.isfinite(a)]
        return float(np.percentile(a, p)) if len(a) else float("nan")
    r30 = G["dP30"][K_START + 30:k_end + 1:30]
    r30 = r30[np.isfinite(r30)]
    return {"s30": q(np.abs(G["S30"][w]), QS["s30"]), "v60_hi": q(G["V60"][w], QS["v60_hi"]), "v60_mid": q(G["V60"][w], QS["v60_mid"]),
            "d60": q(np.abs(G["D60"][w]), QS["d60"]), "sd30": float(np.std(r30, ddof=1)) if len(r30) > 2 else float("nan")}


def thresholds(hist) -> dict | None:
    """Median der Tageswerte der letzten 20 Handelstage; None, solange weniger als 20 Tage vorliegen."""
    if len(hist) < NORM_DAYS:
        return None
    last = list(hist)[-NORM_DAYS:]
    th = {k: float(np.nanmedian([h[k] for h in last])) for k in last[0]}
    return th if all(np.isfinite(v) and v > 0 for v in th.values()) else None


def _win(ks: np.ndarray, k0: int, k1: int) -> np.ndarray:
    ks = np.asarray(ks, dtype=np.int64)
    return ks[(ks >= k0) & (ks <= k1)]


def ev_burst(G: dict, th: dict, k0: int, k1: int) -> list[tuple[int, int]]:
    s = G["S30"]
    with np.errstate(invalid="ignore"):
        cond = np.abs(s) >= th["s30"]
    return [(int(k), int(np.sign(s[k]))) for k in _win(s12._onsets(cond), k0, k1) if s[k] != 0]


def ev_absorb(G: dict, th: dict, k0: int, k1: int) -> list[tuple[int, int]]:
    d, v, dp = G["D60"], G["V60"], G["dP60"]
    with np.errstate(invalid="ignore"):
        cond = (v >= th["v60_hi"]) & (np.abs(d) >= th["d60"]) & (np.sign(d) * dp <= 0)
    return [(int(k), int(np.sign(d[k]))) for k in _win(s12._onsets(cond), k0, k1)]


def _fresh_extremes(G: dict, k0: int, k1: int):
    """(k, Vorzeichen, Zeitpunkt des vorherigen Extrems) fuer neue RTH-Hochs/-Tiefs, deren Vorgaenger >= 5 min alt ist."""
    for nk, lk, sgn in (("nh", "last_h", 1), ("nl", "last_l", -1)):
        for k in _win(np.flatnonzero(G[nk]), max(k0, 1), k1):
            pk = int(G[lk][k - 1])
            if pk >= 0 and k - pk >= FRESH_S:
                yield int(k), sgn, pk


def ev_diverge(G: dict, th: dict, k0: int, k1: int) -> list[tuple[int, int]]:
    return sorted((k, sgn) for k, sgn, pk in _fresh_extremes(G, k0, k1) if sgn * (G["CD"][k] - G["CD"][pk]) <= -th["d60"])


def ev_smt(GA: dict, GB: dict, k0: int, k1: int) -> list[tuple[int, int]]:
    out = []
    for k, sgn, _pk in _fresh_extremes(GA, k0, k1):
        rk, lk = ("RH", "last_h") if sgn > 0 else ("RL", "last_l")
        pb, eb, lb = GB["P"][k], GB[rk][k], int(GB[lk][k])
        if np.isfinite(pb) and np.isfinite(eb) and lb >= 0 and sgn * (pb - eb) < 0 and k - lb >= FRESH_S:
            out.append((k, sgn))
    return sorted(out)


def ev_lag(GA: dict, GB: dict, thA: dict, thB: dict, k0: int, k1: int) -> list[tuple[int, int]]:
    with np.errstate(invalid="ignore"):
        zA = GA["dP30"] / thA["sd30"]; zB = GB["dP30"] / thB["sd30"]
        up = (zB >= LAG_Z) & (zA <= LAG_OWN); dn = (zB <= -LAG_Z) & (zA >= -LAG_OWN)
    return sorted([(int(k), 1) for k in _win(s12._onsets(up), k0, k1)] + [(int(k), -1) for k in _win(s12._onsets(dn), k0, k1)])


def ev_ibx(G: dict, th: dict, k0: int, k1: int) -> list[tuple[int, int]]:
    if not (np.isfinite(G["ibh"]) and np.isfinite(G["ibl"])):
        return []
    a = max(k0, K_IB)
    if a > k1:
        return []
    out = []
    with np.errstate(invalid="ignore"):
        up = (G["P"] > G["ibh"]) & (G["V60"] >= th["v60_mid"]); dn = (G["P"] < G["ibl"]) & (G["V60"] >= th["v60_mid"])
    for cond, sgn in ((up, 1), (dn, -1)):
        ks = np.flatnonzero(cond[a:k1 + 1])
        if len(ks):
            out.append((int(ks[0]) + a, sgn))
    return sorted(out)


def ev_vwapx(G: dict, th: dict, k0: int, k1: int) -> list[tuple[int, int]]:
    P, VW, D = G["P"], G["VW"], G["D60"]
    up = np.zeros(len(P), bool); dn = np.zeros(len(P), bool)
    with np.errstate(invalid="ignore"):
        up[1:] = (P[:-1] <= VW[:-1]) & (P[1:] > VW[1:]) & (D[1:] >= th["d60"])
        dn[1:] = (P[:-1] >= VW[:-1]) & (P[1:] < VW[1:]) & (D[1:] <= -th["d60"])
    return sorted([(int(k), 1) for k in _win(np.flatnonzero(up), k0, k1)] + [(int(k), -1) for k in _win(np.flatnonzero(dn), k0, k1)])


def day_events(GA: dict, GB: dict | None, thA: dict, thB: dict | None, k0: int, k1: int) -> dict:
    ev = {"BURST": ev_burst(GA, thA, k0, k1), "ABSORB": ev_absorb(GA, thA, k0, k1), "DIVERGE": ev_diverge(GA, thA, k0, k1),
          "IBX": ev_ibx(GA, thA, k0, k1), "VWAPX": ev_vwapx(GA, thA, k0, k1)}
    ev["SMT"] = ev_smt(GA, GB, k0, k1) if GB is not None else []
    ev["LAG"] = ev_lag(GA, GB, thA, thB, k0, k1) if (GB is not None and thB is not None) else []
    return ev


def run_trades(T, G: dict, events: list[tuple[int, int]], horizon: int, flat: int) -> np.ndarray:
    """Eine Position zur Zeit: Ereignisse waehrend eines offenen Trades verfallen. -> Zeilen (k, d, te, tx, pe, px)."""
    out, busy = [], -1
    for k, d in events:
        ts = int(G["g"][k])
        if ts < busy:
            continue
        i = int(np.searchsorted(T.t, ts + LAT_NS, "left"))
        if i >= T.n or T.t[i] >= flat:
            continue
        te, pe = int(T.t[i]), int(T.p[i])
        j = min(int(np.searchsorted(T.t, min(te + horizon * NS, flat) + LAT_NS, "left")), T.n - 1)
        tx, px = int(T.t[j]), int(T.p[j])
        out.append((int(k), int(d), te, tx, pe, px))
        busy = tx
    return np.array(out, dtype=np.int64).reshape(-1, 6)


def net_usd(rows: np.ndarray, mode: str, tv: float, fee: float) -> np.ndarray:
    """Netto je Trade: Richtung * (Ausstieg - Einstieg) - 2 Ticks Slippage, in USD, minus 2 Gebuehren."""
    if len(rows) == 0:
        return np.zeros(0)
    side = rows[:, 1] if mode == "CONT" else -rows[:, 1]
    return (side * (rows[:, 5] - rows[:, 4]) - 2 * SLIP) * tv - 2 * fee


# ------------------------------------------------------------------------------------------- Lauf
def load_json(p: str):
    return s35.load_json(p)


def _verify_lock() -> None:
    import research_register as rr
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 38 nicht eingefroren oder geaendert: {v}")


def _guard_period(period: str) -> None:
    import research_register as rr
    _verify_lock()
    if period == "DEV":
        rr.check_use(DEV[0], DEV[1], "development")
    else:
        g = load_json(os.path.join(OUT, "gate.json"))
        if not (g and g.get("passed") is True):
            raise rr.RegisterViolation("TEST nur nach bestandener Bestaetigung auf DEV-B - fail closed")
        for a, z, purpose in TEST:
            rr.check_use(a, z, purpose)


def chunk_days(k: int, n: int, days: list[str]) -> tuple[list[str], list[str]]:
    """Teil k von n; Vorlauf = 20 Vortage desselben Zeitraums (Normierung) - der erste Teil startet ohne Vorlauf."""
    sz = math.ceil(len(days) / n); mine = days[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = days.index(mine[0])
    return days[max(0, j - NORM_DAYS):j], mine


def k_flat(day: str) -> int:
    return int((b6.flat_ns(day) - b6.et_ns(day, 9, 30)) // NS)


def day_result(T: dict, G: dict, th: dict, day: str, period: str, cost: dict) -> dict:
    flat = b6.flat_ns(day)
    k1 = min(K_END, k_flat(day) - 60)
    res = {"day": day, "period": period, "instr": {}}
    for k in INSTR:
        if G.get(k) is None or th.get(k) is None:
            res["instr"][k] = {"ok": False}
            continue
        pk = PARTNER[k]
        ev = day_events(G[k], G.get(pk), th[k], th.get(pk), K_START, k1)
        trs = {(f, h): run_trades(T[k], G[k], ev[f], h, flat) for f in FAMILIES for h in HORIZONS}
        res["instr"][k] = {"ok": True, "th": th[k], "nEvents": {f: len(ev[f]) for f in FAMILIES}, "trades": trs,
                           "tv": cost[k][0], "fee": cost[k][1]}
    return res


def process(g, warm: list[str], days: list[str], outdir: str, tag: str, period: str) -> None:
    a, z = PERIODS[period]
    hist = {k: deque(maxlen=NORM_DAYS) for k in INSTR}
    cost = {k: s35.cost(k) for k in INSTR}
    for n, day in enumerate(warm + days):
        if not (a <= day <= z):
            raise RuntimeError(f"Tag {day} ausserhalb {period} - Abbruch (fail closed)")
        trade = n >= len(warm)
        pth = os.path.join(outdir, f"{day}.pkl")
        g.check(); t0 = time.time()
        T = {k: xm.load_ticks(g, k, day) for k in INSTR}
        G = {k: grid(T[k], day) for k in INSTR}
        th = {k: thresholds(hist[k]) for k in INSTR}
        if trade and not os.path.exists(pth):
            res = day_result(T, G, th, day, period, cost)
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
        ke = min(K_END, k_flat(day))
        for k in INSTR:
            if G[k] is not None:
                hist[k].append(day_stats(G[k], ke))
        del T, G
        if n % 20 == 0:
            print(f"[{tag}] {day} {n + 1}/{len(warm) + len(days)} {time.time() - t0:.2f}s", flush=True)


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_period(a.period)
    days = s35.common_days(a.period)
    outdir = os.path.join(OUT, a.period.lower()); os.makedirs(outdir, exist_ok=True)
    for ch in a.chunk:
        warm, mine = chunk_days(ch, CHUNKS, days)
        with rgd.ResearchGuard(f"study38-{a.period.lower()}-{ch}", f"GENESIS Studie 38 {a.period} Teil {ch + 1}/{CHUNKS}") as g:
            process(g, warm, mine, outdir, f"{a.period}{ch}", a.period)
    return 0


# ------------------------------------------------------------------------------------------- Auswertung
def load_days(period: str) -> list[dict]:
    d = os.path.join(OUT, period.lower())
    out = []
    if not os.path.isdir(d):
        return out
    for fn in sorted(os.listdir(d)):
        if fn.endswith(".pkl"):
            with open(os.path.join(d, fn), "rb") as f:
                out.append(pickle.load(f))
    return out


def candidates() -> list[tuple[str, int, str]]:
    return [(f, h, m) for f in FAMILIES for h in HORIZONS for m in MODES]


def key_of(f: str, h: int, m: str) -> str:
    return f"{f}|{h}|{m}"


def parse_key(key: str) -> tuple[str, int, str]:
    f, h, m = key.split("|")
    return f, int(h), m


def cand_rows(days: list[dict], f: str, h: int, m: str, instr: tuple = tuple(INSTR), lo: str = "0000", hi: str = "9999"):
    """(Tag, Netto-USD des Tages, Trades) fuer Tage im Bereich mit mindestens einem Trade dieses Kandidaten."""
    out = []
    for r in days:
        if not (lo <= r["day"] <= hi):
            continue
        tot, n = 0.0, 0
        for k in instr:
            x = r["instr"].get(k, {})
            if not x.get("ok"):
                continue
            rows = x["trades"].get((f, h))
            if rows is not None and len(rows):
                tot += float(net_usd(rows, m, x["tv"], x["fee"]).sum()); n += len(rows)
        if n:
            out.append((r["day"], tot, n))
    return out


def _cand_stats(days: list[dict], f: str, h: int, m: str, lo: str, hi: str) -> tuple[dict, dict]:
    st = s35.stats(cand_rows(days, f, h, m, lo=lo, hi=hi))
    per = {k: s35.stats(cand_rows(days, f, h, m, (k,), lo, hi)) for k in INSTR}
    return st, per


def select(days: list[dict]) -> dict:
    """Vorab festgelegte Auswahl NUR auf DEV-A: zulaessig mit >= 150 Trades und Netto > 0 auf jedem Instrument;
    gewaehlt wird der hoechste Tages-t, falls >= 2,0 (Gleichstand: Familienreihenfolge, Dauer, Modus); sonst keiner."""
    table = []
    for f, h, m in candidates():
        st, per = _cand_stats(days, f, h, m, *DEV_A)
        elig = st.get("trades", 0) >= SEL["trades_min"] and all(per[k].get("netUsd", -1) > 0 for k in INSTR)
        table.append({"key": key_of(f, h, m), "devA": st, "perInstr": per, "eligible": bool(elig)})
    order = {f: i for i, f in enumerate(FAMILIES)}
    el = [c for c in table if c["eligible"] and (c["devA"].get("tDay") or -99) >= SEL["t_min"]]
    el.sort(key=lambda c: (-c["devA"]["tDay"], order[parse_key(c["key"])[0]], parse_key(c["key"])[1], parse_key(c["key"])[2]))
    return {"table": table, "selected": el[0]["key"] if el else None}


def confirm(days: list[dict], key: str) -> dict:
    """Bestaetigung auf DEV-B (nur der ausgewaehlte Kandidat): Mittel > 0, Tages-t >= 1,65, Netto > 0 auf jedem Instrument."""
    f, h, m = parse_key(key)
    st, per = _cand_stats(days, f, h, m, *DEV_B)
    c = {"mean_pos": st.get("meanDayUsd", -1) > 0, "t": (st.get("tDay") or -99) >= CONFIRM_T,
         "each_instr_pos": all(per[k].get("netUsd", -1) > 0 for k in INSTR)}
    return {"key": key, "devB": st, "perInstr": per, "criteria": c, "passed": all(c.values())}


def test_verdict(days: list[dict], key: str) -> dict:
    """Einmaliger Test 2019+2020: Tages-t gepoolt >= 2,0, Mittel > 0 und beide Jahre > 0."""
    f, h, m = parse_key(key)
    st = s35.stats(cand_rows(days, f, h, m))
    y = {yr: s35.stats(cand_rows(days, f, h, m, lo=f"{yr}-01-01", hi=f"{yr}-12-31")) for yr in ("2019", "2020")}
    c = {"t": (st.get("tDay") or -99) >= TEST_T, "mean_pos": st.get("meanDayUsd", -1) > 0,
         "y2019_pos": y["2019"].get("meanDayUsd", -1) > 0, "y2020_pos": y["2020"].get("meanDayUsd", -1) > 0}
    return {"key": key, "all": st, "years": y, "criteria": c, "passed": all(c.values())}


def _complete(period: str) -> bool:
    days = s35.common_days(period)
    d = os.path.join(OUT, period.lower())
    have = {fn[:-4] for fn in os.listdir(d) if fn.endswith(".pkl")} if os.path.isdir(d) else set()
    missing = [x for x in days if x not in have]
    if missing:
        print(f"{period} unvollstaendig: {len(missing)} Tage fehlen (z. B. {missing[:3]})")
    return not missing


def _now() -> str:
    return time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())


def cmd_select(a) -> int:
    import research_register as rr
    _verify_lock()
    p = os.path.join(OUT, "selection.json")
    if os.path.exists(p):
        print("Auswahl existiert bereits - keine zweite Auswahl (fail closed)")
        return 2
    if not _complete("DEV"):
        return 2
    res = select(load_days("DEV")); res["utc"] = _now()
    for c in res["table"]:
        rr.log_experiment(STRATEGY, c["key"], {"fee": 0.5, "slip": SLIP, "norm": NORM_DAYS, "stage": "Auswahl DEV-A"},
                          DEV_A[0], DEV_A[1], "development",
                          {"trades": c["devA"].get("trades"), "meanDayUsd": c["devA"].get("meanDayUsd"), "tDay": c["devA"].get("tDay"),
                           "eligible": c["eligible"], "selected": c["key"] == res["selected"]})
    with open(p, "w", encoding="utf-8") as f:
        json.dump(res, f, indent=1)
    top = sorted(res["table"], key=lambda c: -(c["devA"].get("tDay") or -99))[:8]
    for c in top:
        print(c["key"], c["eligible"], c["devA"].get("trades"), c["devA"].get("meanDayUsd"), c["devA"].get("tDay"),
              {k: c["perInstr"][k].get("netUsd") for k in INSTR})
    print("AUSWAHL:", res["selected"])
    return 0


def cmd_confirm(a) -> int:
    import research_register as rr
    _verify_lock()
    sel = load_json(os.path.join(OUT, "selection.json"))
    if not sel:
        print("keine Auswahl - erst select")
        return 2
    gp = os.path.join(OUT, "gate.json")
    if os.path.exists(gp):
        print("Bestaetigung existiert bereits (fail closed)")
        return 2
    if sel["selected"] is None:
        res = {"key": None, "passed": False, "why": "kein zulaessiger Kandidat mit Tages-t >= 2,0 auf DEV-A", "utc": _now()}
    else:
        res = confirm(load_days("DEV"), sel["selected"]); res["utc"] = _now()
        rr.log_experiment(STRATEGY, sel["selected"], {"fee": 0.5, "slip": SLIP, "norm": NORM_DAYS, "stage": "Bestaetigung DEV-B"},
                          DEV_B[0], DEV_B[1], "development",
                          {"passed": res["passed"], "trades": res["devB"].get("trades"), "meanDayUsd": res["devB"].get("meanDayUsd"),
                           "tDay": res["devB"].get("tDay")})
    with open(gp, "w", encoding="utf-8") as f:
        json.dump(res, f, indent=1)
    print(json.dumps(res, indent=1))
    return 0


def cmd_report(a) -> int:
    rep = {"selection": load_json(os.path.join(OUT, "selection.json")), "gate": load_json(os.path.join(OUT, "gate.json"))}
    dd = load_days("DEV")
    if dd and rep["gate"]:                       # DEV-B aller Kandidaten erst nach festgelegter Auswahl (beschreibend)
        rep["devB_all"] = {}
        for f, h, m in candidates():
            st, per = _cand_stats(dd, f, h, m, *DEV_B)
            rep["devB_all"][key_of(f, h, m)] = {"devB": st, "perInstr": {k: per[k].get("netUsd") for k in INSTR}}
        ev = {k: {f: 0 for f in FAMILIES} for k in INSTR}; nd = {k: 0 for k in INSTR}
        for r in dd:
            for k in INSTR:
                x = r["instr"].get(k, {})
                if x.get("ok"):
                    nd[k] += 1
                    for f in FAMILIES:
                        ev[k][f] += x["nEvents"][f]
        rep["eventsPerDay"] = {k: {f: round(ev[k][f] / max(nd[k], 1), 2) for f in FAMILIES} for k in INSTR}
        rep["tradedDays"] = nd
    td = load_days("TEST")
    sel = (rep["selection"] or {}).get("selected")
    if td and sel and (rep["gate"] or {}).get("passed"):
        rep["test"] = test_verdict(td, sel)
        mark = os.path.join(OUT, "test_logged.json")
        if not os.path.exists(mark):
            import research_register as rr
            f, h, m = parse_key(sel)
            for a0, z0, purpose in TEST:
                y = s35.stats(cand_rows(td, f, h, m, lo=a0, hi=z0))
                rr.log_experiment(STRATEGY, sel, {"stage": "Test einmalig nach Bestaetigung"}, a0, z0, purpose,
                                  {"days": y.get("days"), "trades": y.get("trades"), "meanDayUsd": y.get("meanDayUsd"),
                                   "tDay": y.get("tDay"), "verdictPooled": rep["test"]["passed"]})
            with open(mark, "w", encoding="utf-8") as fh:
                json.dump({"utc": _now()}, fh)
    with open(os.path.join(OUT, "study38_report.json"), "w", encoding="utf-8") as f:
        json.dump(rep, f, indent=1)
    print(json.dumps({k: v for k, v in rep.items() if k != "devB_all"}, indent=1)[:6000])
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="study38")
    sp = ap.add_subparsers(dest="cmd", required=True)
    r = sp.add_parser("run"); r.add_argument("--period", choices=("DEV", "TEST"), required=True)
    r.add_argument("--chunk", type=int, nargs="+", required=True)
    sp.add_parser("select"); sp.add_parser("confirm"); sp.add_parser("report")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "select": cmd_select, "confirm": cmd_confirm, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
