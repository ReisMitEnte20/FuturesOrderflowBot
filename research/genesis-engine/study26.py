"""GENESIS Studie 26 - Alles im Kontext: Level-Konfluenz -> Heavy Absorption -> Live-Delta-Flip + Kerzen-Flip -> Momentum.

Nutzer-These 2026-12-25 (abends): alle Werkzeuge gleichzeitig (HVN 15/30/60/240/1440, Vortag, Overnight, Vorwoche, VWAP, LVN,
Volumenprofil mit VPOC-Meidung), und als Ausloeser der Delta-Flip WAEHREND der Kerze: Min-Delta tief im Minus (z. B. -320), dann
dreht das laufende Delta ins Plus (neues Max-Delta > 0) und die 4RxV-Kerze wird gleichzeitig gruen -> Momentum, Einstieg sofort
(Tick fuer Tick, nicht erst am Kerzenschluss). Absorption muss davor an derselben Zone stattgefunden haben.

Protokoll (vorab registriert, eingefroren vor dem ersten Ergebnislauf): docs/genesis/STUDY26_PROTOKOLL.md
  python -I study26.py probe   --start YYYY-MM-DD --end YYYY-MM-DD    nur Anzahlen (keine Ergebnisse), nur DEV-A
  python -I study26.py run     --chunk K --chunks N                    Phase 1: alle Konfigurationen, S1, ganze DEV
  python -I study26.py select                                         Auswahl je Familie NUR auf DEV-A
  python -I study26.py confirm --chunk K --chunks N                    Phase 2: Auswahl auf DEV-B (S1, S2, Kontrollen)
  python -I study26.py report  [--log]                                 Gate auf DEV-B wie Studie 15
Bausteine unveraendert importiert: study25 (4RxV-Kerzen, Heavy-Absorption-Zellen, Zonen, Retest), study14 (HVN-Zustand, LVN,
Ausfuehrung, Kontrollen), study15 (Kostengutschrift S1G). Keine Orders, nur Forschung.
"""
from __future__ import annotations

import argparse
import json
import math
import os
import pickle
import sys
import time
from collections import defaultdict

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study14 as s14  # noqa: E402
import study15 as s15  # noqa: E402
import study25 as s25  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
DEV_A, DEV_B = s14.DEV_A, s14.DEV_B
OUT = os.environ.get("FOB_STUDY26_OUT", "A:/FOB-Data/_state/research/study26")
LOCK_NAME = "STUDY26_PROTOKOLL.lock.json"

ZONE_PAD, OUT_D, REARM_D = s25.ZONE_PAD, s25.OUT_D, s25.REARM_D       # 4 / 8 / 40 Ticks wie Studie 25
ABS_WIN, ABS_TOL, RECOVERY, INVALID = s25.ABS_WIN, s25.ABS_TOL, s25.RECOVERY, s25.INVALID_TICKS
FLIP_WIN = 3                    # Flip in den Kerzen a+1 .. a+3
Q_N, Q_MIN = 100, 20            # Quantil von |Min-Delta| ueber die 100 vorherigen 4RxV-Kerzen (mind. 20)
VPOC_AVOID = 8                  # kein Einstieg <= 8 Ticks vom laufenden RTH-POC ("VPOC avoiden wir")
TREND_SHARE, TREND_MIN = 2.0 / 3.0, 30
STOP_TICKS = 4
KINDS = ("PD", "ON", "PW", "VWAP", "H1440", "H240", "H60", "H30", "H15", "LVN")   # zugleich Anzeige-Prioritaet
SRCS, TRS, QS, FLIPS, EXS = ("ANY", "CONF2"), ("ANY", "TREND"), (0.4, 0.6), ("POS", "Q25"), ("T60", "R2")
NEW_EXITS = {"T60": ("T", None, 3600)}                             # wie Studie 15; R2 = study14 (Ziel 2R, max. 30 min)
s14.EXITS.update(NEW_EXITS)


def config_ids() -> list[str]:
    return [f"S26|{s}|{t}|{q}|{f}|{e}" for s in SRCS for t in TRS for q in QS for f in FLIPS for e in EXS]


def family(cid: str) -> str:
    p = cid.split("|")
    return f"{p[1]}-{p[2]}"


FAMILIES = tuple(dict.fromkeys(family(c) for c in config_ids()))


# --------------------------------------------------------------------------------------------- Kontext des Tages
def rth_vwap(T, day: str) -> np.ndarray:
    """RTH-VWAP nach jedem Trade ab 09:30 ET (NaN davor)."""
    vw = np.full(T.n, np.nan)
    a = int(np.searchsorted(T.t, b6.et_ns(day, 9, 30), "left"))
    if a < T.n:
        v = T.v[a:].astype(np.float64); pv = np.cumsum(T.p[a:].astype(np.float64) * v); cv = np.cumsum(v)
        with np.errstate(invalid="ignore", divide="ignore"):
            vw[a:] = np.where(cv > 0, pv / cv, np.nan)
    return vw


def vwap_retests(rlo, rhi, i1, closed, t0, vw, t930: int) -> list[tuple[int, int, int, int]]:
    """Retest des VWAP von aussen auf abgeschlossenen 4RxV-Kerzen ab 09:30: scharf, wenn eine Kerze ganz >= 8 Ticks ueber
    (unter) dem VWAP liegt; Retest = erste spaetere Kerze mit Tief <= VWAP + 4 (Hoch >= VWAP - 4). Danach erst wieder scharf,
    wenn eine Kerze ganz >= 40 Ticks entfernt liegt. VWAP je Kerze = nach ihrem letzten Trade. -> (j, Seite, unten, oben)"""
    out = []; armed = 0; need_far = False
    for j in range(len(rlo)):
        if not closed[j] or t0[j] < t930:
            continue
        v = vw[i1[j]]
        if not np.isfinite(v):
            continue
        lo, hi = int(rlo[j]), int(rhi[j])
        if need_far:
            if lo > v + REARM_D or hi < v - REARM_D:
                need_far = False
            else:
                continue
        if armed == 0:
            armed = 1 if lo > v + OUT_D else (-1 if hi < v - OUT_D else 0)
            continue
        if (armed > 0 and lo <= v + ZONE_PAD) or (armed < 0 and hi >= v - ZONE_PAD):
            L = int(round(v)); out.append((j, armed, L - ZONE_PAD, L + ZONE_PAD)); armed = 0; need_far = True
    return out


def minute_trend(T, day: str, vw: np.ndarray):
    """Trendtag-Anteil wie Studie 7 K02: Anteil der abgeschlossenen RTH-Minuten mit Schluss ueber (unter) dem VWAP.
    -> Funktion ts -> (Anteil ueber, Anteil unter, Anzahl Minuten), nur Minuten, die vor ts abgeschlossen sind."""
    t930 = b6.et_ns(day, 9, 30)
    a = int(np.searchsorted(T.t, t930, "left"))
    if a >= T.n:
        return lambda ts: (0.0, 0.0, 0)
    mi = (T.t[a:] - t930) // MIN_NS
    last = np.flatnonzero(np.r_[mi[1:] != mi[:-1], True]) + a            # letzter Trade je Minute
    mins = (T.t[last] - t930) // MIN_NS; c = T.p[last].astype(np.float64); v = vw[last]
    ab = np.cumsum(c > v); be = np.cumsum(c < v)

    def at(ts: int):
        m = int(np.searchsorted(mins, (ts - t930) // MIN_NS, "left"))     # nur Minuten vor der laufenden Minute
        if m <= 0:
            return 0.0, 0.0, 0
        return float(ab[m - 1] / m), float(be[m - 1] / m), m
    return at


def running_poc(T, day: str, k: int) -> int | None:
    """Laufender RTH-POC (09:30 bis einschliesslich Trade k), bei Gleichstand der tiefste Preis."""
    a = int(np.searchsorted(T.t, b6.et_ns(day, 9, 30), "left"))
    if k < a:
        return None
    p = T.p[a:k + 1].astype(np.int64); lo = int(p.min())
    return lo + int(np.argmax(np.bincount(p - lo, weights=T.v[a:k + 1].astype(np.float64))))


# --------------------------------------------------------------------------------------------- Abfolge
def absorption(B, j: int, side: int, lo: int, hi: int):
    """Heavy Absorption genau in der Zone in a in {j, j+1, j+2} - Semantik wie study25.sequence (erste Haelfte)."""
    for a in range(j, min(j + ABS_WIN, B.n)):
        if not B.closed[a]:
            return None
        cp, cv = B.cells(side, a)
        inz = (cp >= lo - ABS_TOL) & (cp <= hi + ABS_TOL)
        if not inz.any():
            continue
        if side > 0:
            rec = B.dmin[a] < 0 and (B.delta[a] - B.dmin[a]) >= RECOVERY * (-B.dmin[a]); hold = B.c[a] >= lo - ABS_TOL
        else:
            rec = B.dmax[a] > 0 and (B.dmax[a] - B.delta[a]) >= RECOVERY * B.dmax[a]; hold = B.c[a] <= hi + ABS_TOL
        if rec and hold:
            kk = int(np.argmax(np.where(inz, cv, -1.0)))
            return a, int(cp[kk]), float(cv[kk])
    return None


def flip_level(qf: float, mode: str) -> int:
    return 1 if mode == "POS" else max(1, int(math.ceil(0.25 * qf)))


def live_flip(p, t, sv, B, a: int, side: int, qf_of, mode: str, w0: int, w1: int):
    """Live-Delta-Flip Tick fuer Tick in den Kerzen g = a+1 .. a+3 (Long; Short gespiegelt):
    laufendes Min-Delta der Kerze <= -Q (Q = Quantil von |Min-Delta| der 100 Vorkerzen), danach laufendes Delta >= F (neues
    Max-Delta im Plus) UND Kerze gruen (Rasterpreis > Open) - am ersten Trade, an dem alles gilt. Ungueltig, sobald das Tief der
    Absorptionskerze um >= 4 Ticks unterschritten wird. Nur Trades im Fenster [w0, w1).
    Strukturpreis = Tief (Short: Hoch) der Flip-Kerze bis k - dort wurde das Verkaufen absorbiert; Stop 4 Ticks dahinter.
    -> (k, g, Q, Min-Delta bis k, Delta bei k, Strukturpreis) als echte Deltawerte (Short: Max-Delta, Delta) oder None"""
    lim = (B.rlo[a] - INVALID) if side > 0 else (B.rhi[a] + INVALID)
    for g in range(a + 1, min(a + 1 + FLIP_WIN, B.n)):
        qf = qf_of(g)
        i0, i1 = int(B.i0[g]), int(B.i1[g]) + 1
        pp = p[i0:i1].astype(np.int64)
        x = side * np.cumsum(sv[i0:i1])                                   # normiert: Long = Delta, Short = -Delta
        xmin = np.minimum.accumulate(x)
        ext = np.minimum.accumulate(pp) if side > 0 else np.maximum.accumulate(pp)
        inval = (ext <= lim) if side > 0 else (ext >= lim)
        gp = (pp // s25.SCALE) * s25.SCALE
        if np.isfinite(qf):
            F = flip_level(qf, mode)
            cond = (xmin <= -qf) & (x >= F) & (side * (gp - B.o[g]) > 0) & (t[i0:i1] >= w0) & (t[i0:i1] < w1)
        else:
            cond = np.zeros(len(pp), bool)
        fi = s25.first_true(inval); fc = s25.first_true(cond)
        if fc >= 0 and (fi < 0 or fc < fi):
            k = i0 + fc
            struct = int(ext[fc])
            return k, g, float(qf), int(side * xmin[fc]), int(side * x[fc]), struct
        if fi >= 0 or not B.closed[g]:
            return None
    return None


def popcount(x: int) -> int:
    return bin(x).count("1")


def day_setups(T, B, events: list[tuple], qd: dict, vw, trend_at, w0: int, w1: int) -> dict:
    """Alle Setups je (Quantil, Flip-Modus): {(q, f): {(k, Seite): Daten}}. events: (Art, j, Seite, unten, oben)."""
    sv = np.where(T.s > 0, T.v, np.where(T.s < 0, -T.v, 0)).astype(np.int64)
    res = {(q, f): {} for q in QS for f in FLIPS}
    absorbed = {}
    for kind, j, side, lo, hi in events:
        if j < 0 or j >= B.n:
            continue
        key = (j, side, lo, hi)
        if key not in absorbed:
            absorbed[key] = absorption(B, j, side, lo, hi)
        ab = absorbed[key]
        if ab is None:
            continue
        a, cpx, cvol = ab
        for q in QS:
            for f in FLIPS:
                r = live_flip(T.p, T.t, sv, B, a, side, lambda g, q=q: qd[q][g], f, w0, w1)
                if r is None:
                    continue
                k, g, qf, xmin, xk, struct = r
                d = res[(q, f)].get((k, side))
                if d is None:
                    su, sd_, nm = trend_at(int(T.t[k]))
                    poc = None
                    d = {"k": int(k), "side": side, "j": j, "a": a, "g": g, "kind": kind, "lo": lo, "hi": hi, "bits": 0,
                         "cell": (cpx, cvol), "qf": qf, "xmin": xmin, "xk": xk, "struct": struct,
                         "trend": nm >= TREND_MIN and (su if side > 0 else sd_) >= TREND_SHARE, "share": (su, sd_, nm),
                         "vwap": float(vw[k]) if np.isfinite(vw[k]) else None, "poc": poc}
                    res[(q, f)][(k, side)] = d
                d["bits"] |= 1 << KINDS.index(kind)
                if KINDS.index(kind) < KINDS.index(d["kind"]):
                    d.update({"kind": kind, "lo": lo, "hi": hi, "j": j, "a": a, "cell": (cpx, cvol)})
    return res


def day_events(T, day: str, B, prev, ctx: dict, hvn_touch: dict, vw) -> list[tuple]:
    """Retest-Ereignisse aller Kontextquellen: (Art, Retest-Kerze j, Seite, unten, oben)."""
    w = s25.windows(day); s0 = bars1m.session_start_ns(day)
    zones = list(s25.day_zones(T, day, prev, w))                              # PD (H/T/S/VAH/VAL), ON, H15/H30/H60
    pw = ctx.get("pw")
    if pw:
        for L in (pw["vah"], pw["val"], pw["poc"]):
            zones.append(("PW", int(L) - ZONE_PAD, int(L) + ZONE_PAD, int(T.t[0]), False))
    ev = []
    for kind, lo, hi, t_on, single in zones:
        j0 = int(np.searchsorted(B.t0, t_on, "left"))
        for j, side in s25.zone_retests(B.rlo, B.rhi, j0, lo, hi, single):
            ev.append((kind, j, side, lo, hi))
    bar_of = lambda i: int(np.searchsorted(B.i0, i, "right")) - 1
    for kind, key in (("H240", (240, 70)), ("H1440", (1440, 80))):
        for i, ap, near, far in hvn_touch.get(key, []):
            ev.append((kind, bar_of(i), int(ap), int(min(near, far)), int(max(near, far))))
    for i, ap, near, far in s14.touches_lvn(T, s0, 0.15, 12, s14.in_win(day, T.t)):
        ev.append(("LVN", bar_of(i), int(ap), int(min(near, far)), int(max(near, far))))
    for j, side, lo, hi in vwap_retests(B.rlo, B.rhi, B.i1, B.closed, B.t0, vw, b6.et_ns(day, 9, 30)):
        ev.append(("VWAP", j, side, lo, hi))
    return ev


def all_candidates(T, day: str, B, setups: dict) -> dict:
    """Kandidaten je Konfiguration (VPOC-Meidung immer an)."""
    C = {}
    poc_cache = {}

    def vpoc_near(k):
        if k not in poc_cache:
            poc = running_poc(T, day, k); poc_cache[k] = poc is not None and abs(int(T.p[k]) - poc) <= VPOC_AVOID
        return poc_cache[k]
    for cid in config_ids():
        _, src, tr, q, f, ex = cid.split("|")
        out = []
        for (k, side), d in setups[(float(q), f)].items():
            if src == "CONF2" and popcount(d["bits"]) < 2:
                continue
            if tr == "TREND" and not d["trend"]:
                continue
            if vpoc_near(k):
                continue
            c = s14.cand(k, side, ex, stop_px=d["struct"], stop_ticks=STOP_TICKS, ref=T.p[k])
            if c:
                out.append(c)
        C[cid] = sorted(out, key=lambda c: c["i"])
    return C


# --------------------------------------------------------------------------------------------- Laeufe
class DayState:
    """Zustand ueber Tage: HVN-Zonen und Vorwoche (study14.Hist14), Vortages-RTH (study25), 4RxV-Uebertrag, |Min-Delta|-Historie."""

    def __init__(self):
        self.hist = s14.Hist14(); self.prev = None; self.carry = None; self.admin = np.zeros(0)

    def step(self, T, day: str):
        """Verarbeitet einen Tag. -> (B, hvn_touch, ctx, prev_ok, qd) fuer Entscheidungen; danach advance() aufrufen."""
        B = s25.RBars(T, self.carry)
        hvn_touch = self.hist.hvn.feed_day(T, self.hist.k)
        ctx = self.hist.ctx(day)
        allm = np.concatenate((self.admin, np.abs(B.dmin).astype(float)))
        qd = {q: s25.prev_quantile(allm, len(self.admin), q, Q_N, Q_MIN) for q in QS}
        return B, hvn_touch, ctx, s25.prev_ok(self.prev, day), qd

    def advance(self, T, day: str, B):
        self.hist.update(T, {}, s14.rth_update(T)); self.hist.k += 1
        self.prev = s25.rth_summary(T, day); self.carry = B.carry_out
        self.admin = np.concatenate((self.admin, np.abs(B.dmin).astype(float)))[-Q_N:]


def process_day(T, day: str, st: DayState):
    B, hvn_touch, ctx, prev, qd = st.step(T, day)
    vw = rth_vwap(T, day)
    events = day_events(T, day, B, prev, ctx, hvn_touch, vw) if B.n >= 3 else []
    w0, w1 = b6.et_ns(day, *s14.WIN[0]), b6.et_ns(day, *s14.WIN[1])
    setups = day_setups(T, B, events, qd, vw, minute_trend(T, day, vw), w0, w1)
    return B, events, setups


def _guard_ok():
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 26 nicht eingefroren oder geaendert: {v}")
    for nm in (s14.LOCK_NAME, s15.LOCK_NAME, s25.LOCK_NAME):
        v2 = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v2["ok"]:
            raise rr.RegisterViolation(f"Bausteine geaendert ({nm}): {v2}")


def _process(g, days_warm, days, outdir, fn, tag):
    st = DayState(); allk = days_warm + days
    for k, day in enumerate(allk):
        trade = k >= len(days_warm)
        pth = os.path.join(outdir, f"{day}.pkl")
        g.check(); t0 = time.time()
        T = s14._load_ticks(g, day)
        if trade and not os.path.exists(pth):
            B, events, setups = process_day(T, day, st)
            res = fn(T, B, events, setups)
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
        else:
            B = st.step(T, day)[0]
        st.advance(T, day, B)
        del T, B
        if k % 10 == 0:
            print(f"[{tag}] {day} {k + 1}/{len(allk)} {time.time() - t0:.2f}s", flush=True)


def _setup_rows(setups: dict) -> dict:
    return {f"{q}|{f}": [{kk: (list(v) if isinstance(v, tuple) else v) for kk, v in d.items()} for d in setups[(q, f)].values()]
            for q, f in setups}


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = s14._chunk_days(a.chunk, a.chunks, DEV)

    def fn(T, B, events, setups):
        flat = b6.flat_ns(T.day); C = all_candidates(T, T.day, B, setups); s0 = bars1m.session_start_ns(T.day)
        return {"day": T.day, "n": {cid: len(v) for cid, v in C.items() if v}, "nEvents": len(events),
                "nEventsByKind": {k: sum(1 for e in events if e[0] == k) for k in KINDS},
                "S1": {cid: s14.execute(T, v, 1, tv, fee, flat, "S26") for cid, v in C.items() if v},
                "setups": _setup_rows(setups), "grid": s12.session_grid(T, s0, flat), "s0": int(s0)}
    with rgd.ResearchGuard(f"study26-{a.chunk}", f"GENESIS Studie 26 Phase 1 Teil {a.chunk + 1}/{a.chunks}") as g:
        _process(g, warm, days, out, fn, f"run{a.chunk}")
    print("RUN_DONE", flush=True)
    return 0


def cmd_probe(a) -> int:
    """Nur Anzahlen (Ereignisse je Quelle, Setups, Kandidaten je Konfiguration) - keine Ergebnisse. Nur DEV-A."""
    import resource_guard as rgd
    import research_register as rr
    assert DEV_A[0] <= a.start <= a.end <= DEV_A[1], "Probe nur auf DEV-A"
    rr.check_use(a.start, a.end, "development")
    alld = b6.cache_days(DEV[0], DEV[1]); tr = [d for d in alld if a.start <= d <= a.end]
    j = alld.index(tr[0]); warm = alld[max(0, j - s14.WARM):j]
    cnt = defaultdict(int); ev = defaultdict(int); su = defaultdict(int); dist = []
    with rgd.ResearchGuard("study26-probe", "GENESIS Studie 26 Probe (nur Anzahlen)") as g:
        st = DayState()
        for k, day in enumerate(warm + tr):
            T = s14._load_ticks(g, day)
            if k >= len(warm):
                B, events, setups = process_day(T, day, st)
                for e in events:
                    ev[e[0]] += 1
                for key, dd in setups.items():
                    su[f"{key[0]}|{key[1]}"] += len(dd)
                    if key == (0.6, "POS"):
                        dist += [abs(int(T.p[x["k"]]) - x["struct"]) + STOP_TICKS for x in dd.values()]
                for cid, v in all_candidates(T, day, B, setups).items():
                    cnt[cid] += len(v)
            else:
                B = st.step(T, day)[0]
            st.advance(T, day, B)
    print(json.dumps({"days": len(tr), "events": dict(ev), "setups": dict(su), "candidates": dict(cnt),
                      "stopDistTicks(q0.6,POS)": {"n": len(dist), "median": float(np.median(dist)) if dist else None,
                                                   "p90": float(np.quantile(dist, 0.9)) if dist else None}}, indent=1))
    return 0


def credit(tv: float) -> float:
    return s15.credit(tv)


def g26(trs: list[dict], tv: float) -> list[dict]:
    return s15.g26(trs, tv)


def cmd_select(a) -> int:
    tv, _ = b6._cost()
    days = [d for d in s14._load(a.out, "days") if DEV_A[0] <= d["day"] <= DEV_A[1]]
    acc = s14.per_config(days, "S1")
    sel, table = {}, {}
    for fam in FAMILIES:
        best = None
        for cid in [c for c in config_ids() if family(c) == fam]:
            m = b6.metrics(g26([t for _, t in acc.get(cid, [])], tv)); table[cid] = {k: m.get(k) for k in ("trades", "pf", "net")}
            if m.get("trades", 0) >= 150 and (m.get("pf") or 0) >= 1.10 and (best is None or m["net"] > table[best]["net"]):
                best = cid
        sel[fam] = best
    with open(os.path.join(a.out, "selected.json"), "w", encoding="utf-8") as fh:
        json.dump({"rule": "je Familie: DEV-A, S1G, trades>=150 und PF>=1,10, hoechster Nettogewinn", "selected": sel,
                   "devA": table}, fh, indent=1)
    print(json.dumps(sel, indent=1))
    return 0


def cmd_confirm(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    with open(os.path.join(a.out, "selected.json"), encoding="utf-8") as fh:
        sel = {c for c in json.load(fh)["selected"].values() if c}
    out = os.path.join(a.out, "confirm"); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = s14._chunk_days(a.chunk, a.chunks, DEV_B)

    def fn(T, B, events, setups):
        flat = b6.flat_ns(T.day); C = all_candidates(T, T.day, B, setups)
        res = {"day": T.day, "S1": {}, "S2": {}, "CTRL": {}}
        for cid in sel:
            v = C.get(cid, [])
            res["S1"][cid] = s14.execute(T, v, 1, tv, fee, flat, "S26"); res["S2"][cid] = s14.execute(T, v, 2, tv, fee, flat, "S26")
            res["CTRL"][cid] = s14.controls(T, cid, res["S1"][cid], tv, fee, flat)
        return res
    with rgd.ResearchGuard(f"study26c-{a.chunk}", f"GENESIS Studie 26 Phase 2 Teil {a.chunk + 1}/{a.chunks}") as g:
        _process(g, warm, days, out, fn, f"conf{a.chunk}")
    print("CONFIRM_DONE", flush=True)
    return 0


def cmd_report(a) -> int:
    """Gate auf DEV-B wie Studie 15 (gleiche Schwellen, gleiche Kontrollen)."""
    import pulse_p1 as p1
    import research_register as rr
    import study7 as s7
    tv, fee = b6._cost(); cr = credit(tv)
    with open(os.path.join(a.out, "selected.json"), encoding="utf-8") as fh:
        selj = json.load(fh)
    days = s14._load(a.out, "days")
    A = [d for d in days if DEV_A[0] <= d["day"] <= DEV_A[1]]; Bd = [d for d in days if DEV_B[0] <= d["day"] <= DEV_B[1]]
    accA, accB = s14.per_config(A), s14.per_config(Bd)
    ids = config_ids()
    mA = {c: b6.metrics(g26([t for _, t in accA.get(c, [])], tv)) for c in ids}
    mB = {c: b6.metrics(g26([t for _, t in accB.get(c, [])], tv)) for c in ids}
    diag = {}
    for fam in FAMILIES:
        cs = [c for c in ids if family(c) == fam]
        both = [c for c in cs if mA[c].get("trades", 0) >= 30 and mB[c].get("trades", 0) >= 30]
        diag[fam] = {"configs": len(cs), "positiveA": sum(1 for c in cs if (mA[c].get("net") or 0) > 0),
                     "positiveB": sum(1 for c in cs if (mB[c].get("net") or 0) > 0),
                     "spearmanNetAvsB": round(s14.spearman([mA[c]["net"] for c in both], [mB[c]["net"] for c in both]), 3)
                     if len(both) >= 3 else None,
                     "all": {c: {"A": {k: mA[c].get(k) for k in ("trades", "pf", "net")},
                                 "B": {k: mB[c].get(k) for k in ("trades", "pf", "net")}} for c in cs}}
    conf = s14._load(a.out, "confirm") if os.path.isdir(os.path.join(a.out, "confirm")) else []
    grids = np.vstack([d["grid"] for d in Bd]) if Bd else None
    s0_by = {d["day"]: d["s0"] for d in Bd}
    H, pboot, srs = {}, {}, {}
    for fam, cid in selj["selected"].items():
        if not cid:
            H[fam] = {"cid": None, "pass": False, "reason": "keine Konfiguration erfuellt auf DEV-A trades>=150 und PF>=1.10 (S1G)"}
            continue
        r = {"cid": cid, "devA": mA[cid]}
        recs = [(d["day"], t) for d in conf for t in d["S1"][cid]]
        r["S1G"] = b6.metrics(g26([t for _, t in recs], tv)); r["S1"] = b6.metrics([t for _, t in recs])
        r["S2"] = b6.metrics([t for d in conf for t in d["S2"][cid]])
        dn = np.array([sum(t["net"] + cr for t in d["S1"][cid]) for d in conf], dtype=float)
        r["dayMetrics"] = p1.day_metrics(dn) if len(dn) else {}
        r["byYear"] = {y: b6.metrics(g26([t for dd, t in recs if dd[:4] == y], tv)) for y in ("2023", "2024")}
        r["bySide"] = {s: b6.metrics(g26([t for _, t in recs if t["side"] == sv], tv)) for s, sv in (("long", 1), ("short", -1))}
        r["exitReasons"] = {k: sum(1 for _, t in recs if t["reason"] == k) for k in sorted({t["reason"] for _, t in recs})}
        real = r["S1"].get("net", 0.0); cd, ct = defaultdict(float), defaultdict(float)
        for d in conf:
            for s_, v in d["CTRL"][cid]["dir"].items():
                cd[s_] += v
            for s_, v in d["CTRL"][cid]["time"].items():
                ct[s_] += v
        r["control"] = {"pDir": round(float(np.mean([v >= real for v in cd.values()])), 4) if cd else float("nan"),
                        "pTime": round(float(np.mean([v >= real for v in ct.values()])), 4) if ct else float("nan"),
                        "dirMeanNet": round(float(np.mean(list(cd.values()))), 2) if cd else None,
                        "timeMeanNet": round(float(np.mean(list(ct.values()))), 2) if ct else None, "basis": "S1"}
        ex_day = np.zeros(len(conf)); ex_tot = 0.0; nb = 0
        dayidx = {d["day"]: k for k, d in enumerate(Bd)}
        for i, d in enumerate(conf):
            if d["day"] not in dayidx:
                continue
            for t in d["S1"][cid]:
                tm = int((t["T"] - s0_by[d["day"]]) // MIN_NS); xm_ = int(math.ceil((t["exit_ts"] - s0_by[d["day"]]) / MIN_NS))
                bl = s12.baseline(grids, tm, max(xm_, tm + 1), 1, tv, fee)
                if not math.isnan(bl):
                    ex_day[i] += t["net"] - bl; ex_tot += t["net"] - bl; nb += 1
        r["beta"] = {"excessNet": round(ex_tot, 2), "trades": nb, "pBoot": round(float(p1.block_boot_p(ex_day)), 4) if nb else float("nan"),
                     "basis": "S1"}
        sh = np.array([t["net"] + cr for _, t in recs if t["side"] < 0])
        r["symmetry"] = {"shortTrades": int(len(sh)), "shortNet": round(float(sh.sum()), 2), "pShortNegative": round(s7.side_negative_p(sh), 4)}
        pboot[fam] = p1.block_boot_p(dn) if r["S1"].get("trades", 0) else float("nan")
        sd = dn.std(ddof=1) if len(dn) > 1 else 0
        srs[fam] = float(dn.mean() / sd) if sd > 0 else float("nan"); r["_dn"] = dn
        H[fam] = r
    hp = p1.holm(pboot) if pboot else {}
    log = rr._read_log(rr.LOG)
    n_logged = len({(x["strategy"], x["configId"]) for x in log if not x["strategy"].startswith("STUDY26/")})
    n_known = n_logged + len(ids); n_cons = n_known + 30
    for fam, r in H.items():
        if not r.get("cid"):
            continue
        s1g = r["S1G"]; neg = sum(1 for y in r["byYear"].values() if y.get("trades", 0) and y.get("net", 0) < 0); sy = r["symmetry"]
        ph = hp.get(fam, float("nan"))
        gate = {"trades>=100": s1g.get("trades", 0) >= 100, "pf(S1G)>=1.10": (s1g.get("pf") or 0) >= 1.10,
                "expectancy(S1G)>0": (s1g.get("expectancy") or 0) > 0, "netS1>0(Stress)": (r["S1"].get("net") or 0) > 0,
                "pDir<0.10": r["control"]["pDir"] < 0.10, "pTime<0.10(kausal)": r["control"]["pTime"] < 0.10,
                "holm<=0.20": not math.isnan(ph) and ph <= 0.20, "kill:keinNegJahr": neg == 0,
                "beta:excess>0&p<0.10": r["beta"]["excessNet"] > 0 and not math.isnan(r["beta"]["pBoot"]) and r["beta"]["pBoot"] < 0.10,
                "symmetry:shortNotSigNeg": math.isnan(sy["pShortNegative"]) or not (sy["shortNet"] < 0 and sy["pShortNegative"] < 0.10)}
        r.update({"gate": gate, "pass": all(gate.values()), "pBoot": round(float(pboot[fam]), 4), "pHolm": round(float(ph), 4),
                  "daySharpe": round(srs[fam], 4) if not math.isnan(srs[fam]) else None,
                  "dsr": {str(N): round(b6.deflated_sharpe(r["_dn"], [v for v in srs.values() if not math.isnan(v)], N), 4)
                          for N in (n_known, n_cons)} if len(r["_dn"]) > 2 else {}})
    rep = {"study": "GENESIS Studie 26 (Alles im Kontext: Konfluenz -> Absorption -> Live-Delta-Flip + Kerzen-Flip)",
           "protocol": "docs/genesis/STUDY26_PROTOKOLL.md", "devA": DEV_A, "devB": DEV_B, "daysA": len(A), "daysB": len(Bd),
           "nConfigs": len(ids), "C_RT_ticks_S1": round(2 + 2 * fee / tv, 3), "C_RT_ticks_S1G": round(2 + 2 * fee / tv - s15.G26_CREDIT_TICKS_RT, 3),
           "selection": selj, "families": {f: {k: v for k, v in r.items() if not k.startswith("_")} for f, r in H.items()},
           "overfitDiagnostics": diag, "multipleTesting": {"configs": len(ids), "loggedBefore": n_logged, "NKnown": n_known, "NConservative": n_cons},
           "eventsByKind": {k: sum(d.get("nEventsByKind", {}).get(k, 0) for d in days) for k in KINDS},
           "survivors": [f for f, r in H.items() if r.get("pass")]}
    with open(os.path.join(a.out, "study26_report_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"survivors": rep["survivors"], "selected": selj["selected"]}, indent=1, default=float))
    if a.log:
        prm = {"protocol": "STUDY26_PROTOKOLL.md", "engine": "fastexec tickgenau, Markt, Latenz 100 ms", "grid": len(ids),
               "selection": "DEV-A", "gate": "DEV-B", "cost": "S1G primaer, S1 Stress"}
        recs = [(f"STUDY26/{fam}", r.get("cid") or "none", prm, DEV[0], DEV[1], "development",
                 {"trades": r.get("S1G", {}).get("trades", 0), "net": r.get("S1G", {}).get("net"), "pf": r.get("S1G", {}).get("pf"),
                  "pDir": r.get("control", {}).get("pDir"), "pTime": r.get("control", {}).get("pTime"), "pHolm": r.get("pHolm"),
                  "pass": r.get("pass", False), "gridConfigsInFamily": diag[fam]["configs"]}) for fam, r in H.items()]
        n = s12._locked_append(recs)
        print(f"log: {n} -> {n + len(recs)}")
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description="GENESIS Studie 26")
    ap.add_argument("cmd", choices=["probe", "run", "select", "confirm", "report"])
    ap.add_argument("--chunk", type=int, default=0)
    ap.add_argument("--chunks", type=int, default=1)
    ap.add_argument("--start"); ap.add_argument("--end")
    ap.add_argument("--out", default=OUT)
    ap.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    os.makedirs(a.out, exist_ok=True)
    return {"probe": cmd_probe, "run": cmd_run, "select": cmd_select, "confirm": cmd_confirm, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    raise SystemExit(main())
