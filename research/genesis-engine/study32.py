"""GENESIS Studie 32 - S26-Abfolge auf ES (2RxV) mit NQ als Partnermarkt + Kontext-Atlas wie Studie 30
(nur DEV, beschreibend/Entwicklung, KEIN Gate, keine Auswahl).

Frage: Tragen die Kontextmerkmale, die auf NQ (Studie 30) gute von schlechten S26-Setups trennen, auch auf ES?
(Konsistenz ueber zwei Instrumente; mehr Ereignisse = mehr Aussagekraft.)

Umsetzung OHNE Aenderung eingefrorener Dateien: Die S26-Logik (study26/study25/study14) und die S30-Merkmale (study30) laufen
unveraendert; nur ihre Modul-Parameter werden IN DIESEM PROZESS gesetzt (apply_params):
  * Range-Chart: study25.rx -> RangeShim (Periode 2 statt 4 auf demselben 1-Punkt-Raster, R = 2 x 4 = 8 ES-Ticks; 2RxV).
  * Tick-Abstaende x 0,5 (R-Verhaeltnis 8/16), kaufmaennisch gerundet, mindestens 1 (Regel vorab im Protokoll):
    study25/study26 ZONE_PAD, OUT_D, REARM_D, ABS_TOL, INVALID; study26 STOP_TICKS, VPOC_AVOID; study14 DIST_MIN/DIST_MAX,
    HVN-Zonenbreite/-Luecke (Default-Argumente von study14.hvn_zones); LVN-Beruehrung (Literale in study14.touches_lvn /
    lvn_sets -> parametrisierte Kopie touches_lvn mit denselben Rechenschritten); study30 OBST_MIN, STACK_PAD (auch die
    Default-Argumente von obstacle/stack).
  * Vortag ueber rollguard mit Instrument ES (study25.INSTR).
  * Partnermarkt NQ (MNQ-Ticks) ueber study30.EsDay mit study30.ES_PERIOD = 4 (NQ 4RxV) und ES_LVL_TICKS = 8 NQ-Ticks:
    gleiche Rechenschritte und gleiche Merkmalsnamen wie in Studie 30 (es_* = Partnermarkt, hier NQ).
Portpruefung vor jedem ES-Ergebnis (fail closed): dieselbe Parameter-Schicht mit den ORIGINALEN MNQ-Werten auf den ersten
8 DEV-Tagen MNQ (ohne Vorlauf, wie S26 Teil 0) muss exakt die gespeicherten S26-Setups (alle 4 Varianten) und - soweit
vorhanden - die gespeicherten S30-Zeilen ergeben. Der ES-Lauf startet nur, wenn diese Pruefung mit genau diesem Code bestand.
Kosten: MES auf ES-Preisen (config/instruments/mes.example.json + config/fees/amp-rithmic-mes.example.json).
Protokoll: docs/genesis/STUDY32_PROTOKOLL.md (vor dem ES-Lauf eingefroren).
  python -I study32.py validate              Portpruefung (MNQ-Parameter, MNQ-Daten, 8 DEV-Tage)
  python -I study32.py run --chunk 0 1       ES-Lauf (DEV, ES-COMPLETE-Tage, 4 Teile, bis 20 Vorlauftage)
  python -I study32.py report                Atlas 0.4|POS + Vergleich mit dem NQ-Atlas der Studie 30
Keine Orders, nur Forschung.
"""
from __future__ import annotations

import argparse
import functools
import json
import math
import os
import pickle
import sys
import time
from collections import defaultdict, deque
from datetime import datetime, timezone

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import rangexv as rx  # noqa: E402
import study14 as s14  # noqa: E402
import study25 as s25  # noqa: E402
import study26 as s26  # noqa: E402
import study30 as s30  # noqa: E402
import xmarket as xm  # noqa: E402

NS, MIN_NS = b6.NS, b6.MIN_NS
DEV = b6.DEV
DEV_A, DEV_B = s14.DEV_A, s14.DEV_B
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.environ.get("FOB_STUDY32_OUT", "A:/FOB-Data/_state/research/study32")
S30_OUT = os.environ.get("FOB_STUDY30_OUT", "A:/FOB-Data/_state/research/study30")
LOCK_NAME = "STUDY32_PROTOKOLL.lock.json"
CHUNKS = 4                       # wie S26/S30
N_VALIDATE = 8                   # Portpruefung: erste 8 DEV-Tage (MNQ), ohne Vorlauf
R_RATIO = 0.5                    # R(ES 2RxV) / R(NQ 4RxV) = 8 / 16
VARIANTS, MAIN, EXITS, FEATURES = s30.VARIANTS, s30.MAIN, s30.EXITS, s30.FEATURES
HALVES = ("DEV-A", "DEV-B")
COST_FILES = {"MNQ": ("amp-rithmic-mnq.example.json", "mnq.example.json"),
              "ES": ("amp-rithmic-mes.example.json", "mes.example.json")}          # ES-Preise, Handel in MES

# ------------------------------------------------------------------------------------- Parameter (beim Import gelesen)
TICK_PARAMS = ("ZONE_PAD", "OUT_D", "REARM_D", "ABS_TOL", "INVALID", "STOP_TICKS", "VPOC_AVOID", "DIST_MIN", "DIST_MAX",
               "HVN_MINW", "HVN_GAP", "LVN_ARM", "LVN_FAR", "LVN_SEP", "LVN_SPAN", "OBST_MIN", "STACK_PAD")
_ORIG_RX = s25.rx
_ORIG_TOUCHES_LVN = s14.touches_lvn
_ORIG_HVN_DEFAULTS = tuple(s14.hvn_zones.__defaults__)
_ORIG_OBST_DEFAULTS = tuple(s30.obstacle.__defaults__)
_ORIG_STACK_DEFAULTS = tuple(s30.stack.__defaults__)

# Originalwerte der eingefrorenen Module (MNQ, 4RxV). LVN_FAR/SEP/SPAN sind Literale im Rumpf von study14.touches_lvn
# (40, 4) bzw. study14.lvn_sets (8); die Gleichheit der Kopie prueft test_study32 und die Portpruefung.
MNQ = {"instr": "MNQ", "partner": "ES", "period": rx.PERIOD, "partner_period": s30.ES_PERIOD, "partner_lvl": s30.ES_LVL_TICKS,
       "ZONE_PAD": s25.ZONE_PAD, "OUT_D": s25.OUT_D, "REARM_D": s25.REARM_D, "ABS_TOL": s25.ABS_TOL,
       "INVALID": s25.INVALID_TICKS, "STOP_TICKS": s26.STOP_TICKS, "VPOC_AVOID": s26.VPOC_AVOID,
       "DIST_MIN": s14.DIST_MIN, "DIST_MAX": s14.DIST_MAX, "HVN_MINW": _ORIG_HVN_DEFAULTS[1], "HVN_GAP": _ORIG_HVN_DEFAULTS[2],
       "LVN_ARM": _ORIG_TOUCHES_LVN.__defaults__[0], "LVN_FAR": 40, "LVN_SEP": 4, "LVN_SPAN": 8,
       "OBST_MIN": _ORIG_OBST_DEFAULTS[0], "STACK_PAD": _ORIG_STACK_DEFAULTS[0]}
assert (s26.ZONE_PAD, s26.OUT_D, s26.REARM_D, s26.ABS_TOL, s26.INVALID) == \
    (MNQ["ZONE_PAD"], MNQ["OUT_D"], MNQ["REARM_D"], MNQ["ABS_TOL"], MNQ["INVALID"]), "S26-Kopien weichen von S25 ab"
assert (s14.HVN_MINW, s14.HVN_GAP, s30.OBST_MIN, s30.STACK_PAD) == \
    (MNQ["HVN_MINW"], MNQ["HVN_GAP"], MNQ["OBST_MIN"], MNQ["STACK_PAD"]), "Default-Argumente weichen von den Konstanten ab"


def es_value(v: int, ratio: float = R_RATIO) -> int:
    """Vorab festgelegte ES-Regel: Tick-Abstand x 0,5, kaufmaennisch gerundet (x,5 -> auf), mindestens 1."""
    return max(1, int(math.floor(v * ratio + 0.5)))


ES = dict(MNQ, instr="ES", partner="MNQ", period=int(rx.PERIOD * R_RATIO), partner_period=rx.PERIOD,
          partner_lvl=int(round(s30.ES_LVL_TICKS / R_RATIO)), **{k: es_value(MNQ[k]) for k in TICK_PARAMS})
ACTIVE: dict = dict(MNQ)


class RangeShim:
    """Ersatz fuer study25.rx NUR in diesem Prozess: build_session mit fester Periode (ES 2RxV: 2 x 4 Ticks = 8 Ticks)."""

    def __init__(self, period: int):
        self.period = int(period)

    def build_session(self, price_ticks, volume, side, ts, scale, period=None, footprint=False):
        if period is not None and int(period) != self.period:
            raise ValueError(f"RangeShim: Periode {period} angefragt, fest eingestellt {self.period}")
        return rx.build_session(price_ticks, volume, side, ts, scale, self.period, footprint)

    def __getattr__(self, name):
        return getattr(rx, name)


def lvn_sets(T, s0: int, x: float, span: int) -> tuple[np.ndarray, list[set]]:
    """Kopie von study14.lvn_sets mit der Mindestspanne als Parameter (Original: 8 Ticks)."""
    ids = s14.time_ids(T, s0, 5)
    st = np.concatenate(([0], np.flatnonzero(np.diff(ids)) + 1)) if T.n else np.zeros(0, np.int64)
    en = np.concatenate((st[1:], [T.n]))
    out = []
    for a, b in zip(st, en):
        p = T.p[a:b]
        lo, hi = int(p.min()), int(p.max())
        if hi - lo < span:
            out.append(set()); continue
        _, d = s14.dense_profile(p, T.v[a:b])
        inner = np.arange(1, hi - lo)
        sel = inner[d[inner] <= x * d.max()]
        out.append(set((lo + sel).tolist()))
    return ids[st] if T.n else np.zeros(0, np.int64), out


def touches_lvn(T, s0: int, x: float, N: int, w: np.ndarray, arm: int = 8, far: int = 40, sep: int = 4,
                span: int = 8) -> list[tuple]:
    """Kopie von study14.touches_lvn mit den Tick-Literalen als Parameter (Original: arm 8, far 40, sep 4, span 8)."""
    seg_ids, sets = lvn_sets(T, s0, x, span)
    ids = s14.time_ids(T, s0, 5)
    out = []; used: list[int] = []
    for k in range(len(sets)):
        hist = sets[max(0, k - N):k]
        if len(hist) < 2:
            continue
        cnt = defaultdict(int)
        for s in hist:
            for pz in s:
                cnt[pz] += 1
        Z = [pz for pz, c in cnt.items() if c >= 2]
        if not Z:
            continue
        a = int(np.searchsorted(ids, seg_ids[k], "left")); b = int(np.searchsorted(ids, seg_ids[k], "right"))
        if b <= a or not w[a:b].any():
            continue
        p0 = int(T.p[a]); seg = T.p[a:b]; ws = w[a:b]
        hits = []
        for z in Z:
            if abs(p0 - z) < arm or abs(p0 - z) > far or any(abs(z - u) <= sep for u in used):
                continue
            ap = 1 if p0 > z else -1
            t = np.flatnonzero(((seg - z) * ap <= 0) & ws)
            if len(t):
                hits.append((a + int(t[0]), ap, z))
        for i, ap, z in sorted(hits):
            if any(abs(z - u) <= sep for u in used):
                continue
            used.append(z); out.append((i, ap, z, z))
    return out


def apply_params(P: dict) -> None:
    """Setzt die Parameter der eingefrorenen Module NUR in diesem Prozess (keine Datei wird geaendert)."""
    global ACTIVE
    s25.rx = RangeShim(P["period"])
    s25.INSTR = P["instr"]
    s25.ZONE_PAD = s26.ZONE_PAD = P["ZONE_PAD"]
    s25.OUT_D = s26.OUT_D = P["OUT_D"]
    s25.REARM_D = s26.REARM_D = P["REARM_D"]
    s25.ABS_TOL = s26.ABS_TOL = P["ABS_TOL"]
    s25.INVALID_TICKS = s26.INVALID = P["INVALID"]
    s26.STOP_TICKS = P["STOP_TICKS"]
    s26.VPOC_AVOID = P["VPOC_AVOID"]
    s14.DIST_MIN, s14.DIST_MAX = P["DIST_MIN"], P["DIST_MAX"]
    s14.HVN_MINW, s14.HVN_GAP = P["HVN_MINW"], P["HVN_GAP"]
    s14.hvn_zones.__defaults__ = (_ORIG_HVN_DEFAULTS[0], P["HVN_MINW"], P["HVN_GAP"])
    s14.touches_lvn = functools.partial(touches_lvn, arm=P["LVN_ARM"], far=P["LVN_FAR"], sep=P["LVN_SEP"], span=P["LVN_SPAN"])
    s30.OBST_MIN = P["OBST_MIN"]
    s30.obstacle.__defaults__ = (P["OBST_MIN"],) + _ORIG_OBST_DEFAULTS[1:]
    s30.STACK_PAD = P["STACK_PAD"]
    s30.stack.__defaults__ = (P["STACK_PAD"],)
    s30.ES_PERIOD = P["partner_period"]
    s30.ES_LVL_TICKS = P["partner_lvl"]
    ACTIVE = dict(P)


def active_params() -> dict:
    """Ist-Werte, aus den Modulen zurueckgelesen (fuer Bericht und Test)."""
    lv = s14.touches_lvn.keywords if isinstance(s14.touches_lvn, functools.partial) else {"arm": 8, "far": 40, "sep": 4, "span": 8}
    return {"instr": s25.INSTR, "period": s25.rx.period if isinstance(s25.rx, RangeShim) else rx.PERIOD,
            "partner_period": s30.ES_PERIOD, "partner_lvl": s30.ES_LVL_TICKS,
            "ZONE_PAD": s26.ZONE_PAD, "OUT_D": s26.OUT_D, "REARM_D": s26.REARM_D, "ABS_TOL": s26.ABS_TOL, "INVALID": s26.INVALID,
            "STOP_TICKS": s26.STOP_TICKS, "VPOC_AVOID": s26.VPOC_AVOID, "DIST_MIN": s14.DIST_MIN, "DIST_MAX": s14.DIST_MAX,
            "HVN_MINW": s14.hvn_zones.__defaults__[1], "HVN_GAP": s14.hvn_zones.__defaults__[2],
            "LVN_ARM": lv["arm"], "LVN_FAR": lv["far"], "LVN_SEP": lv["sep"], "LVN_SPAN": lv["span"],
            "OBST_MIN": s30.obstacle.__defaults__[0], "STACK_PAD": s30.stack.__defaults__[0],
            "s25_copies": [s25.ZONE_PAD, s25.OUT_D, s25.REARM_D, s25.ABS_TOL, s25.INVALID_TICKS]}


def cost(instr: str) -> tuple[float, float]:
    """Tickwert und Gebuehr je Seite aus config/ (wie pulse_p1._cost fuer MNQ); ES wird als MES gehandelt."""
    import backtest as bt
    fee_f, ins_f = COST_FILES[instr]
    c = bt.CostModel.from_config(os.path.join(REPO, "config", "fees", fee_f), os.path.join(REPO, "config", "instruments", ins_f))
    return c.tick_value, c.fees_per_side


def good(instr: str, day: str) -> bool:
    return xm._status(xm.manifest(instr, day)) in bars1m.GOOD


def chunk_days(k: int, n: int, all_days: list[str], rng: tuple = DEV) -> tuple[list[str], list[str]]:
    """Wie study14._chunk_days, aber ueber eine gegebene Tagesliste (ES-COMPLETE-Tage in DEV)."""
    tr = [d for d in all_days if rng[0] <= d <= rng[1]]
    sz = math.ceil(len(tr) / n); mine = tr[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = all_days.index(mine[0])
    return all_days[max(0, j - s14.WARM):j], mine


def es_days() -> list[str]:
    return xm.good_days("ES", DEV[0], DEV[1])


# --------------------------------------------------------------------------------------------- Lauf (Kopie von s30.process)
def process(g, warm: list[str], days: list[str], outdir: str, tag: str, P: dict, stored_check: bool = False) -> None:
    """Wie study30.process mit Instrument-Rollen aus P (gehandelt P['instr'], Partner P['partner']). apply_params(P) vorher."""
    import rollguard
    if ACTIVE != P:
        raise RuntimeError("Parameter nicht aktiv - apply_params(P) zuerst (fail closed)")
    tv, fee = cost(P["instr"])
    st = s26.DayState()
    pp_prev = None; pp_prev_day = None
    rng = deque(maxlen=s30.ATR_DAYS)
    allk = warm + days
    for n, day in enumerate(allk):
        if not (DEV[0] <= day <= DEV[1]):
            raise RuntimeError(f"Tag {day} ausserhalb DEV {DEV} - Abbruch (fail closed)")
        trade = n >= len(warm)
        pth = os.path.join(outdir, f"{day}.pkl")
        g.check(); t0 = time.time()
        T = xm.load_ticks(g, P["instr"], day)
        E = xm.load_ticks(g, P["partner"], day) if good(P["partner"], day) else None
        if trade and not os.path.exists(pth):
            prev = s25.prev_ok(st.prev, day); ctx = st.hist.ctx(day)
            snap = {key: [list(z) for z in st.hist.hvn.zones[key]] for key in ((240, 70), (1440, 80))}
            B, events, setups = s26.process_day(T, day, st)
            w = s25.windows(day); zones = s25.day_zones(T, day, prev, w)
            vw = s26.rth_vwap(T, day); s0 = bars1m.session_start_ns(day); flat = b6.flat_ns(day)
            mb = s30.minute_ohlc(T.p, T.t, s0)
            st_e, st_d = s25.supertrend(T, s0)
            k930 = int(np.searchsorted(T.t, b6.et_ns(day, 9, 30), "left"))
            atr20 = float(np.mean(rng)) if len(rng) == s30.ATR_DAYS else float("nan")
            rng_prev = rng[-1] if rng else float("nan")
            on_rng = float(T.p[:k930].max() - T.p[:k930].min()) if k930 >= 100 else float("nan")
            rth_open = int(T.p[k930]) if k930 < T.n else None
            esd = None
            if E is not None and E.n:
                ep = None
                if pp_prev is not None and pp_prev_day == s30.s7_prev(day):
                    ep = pp_prev if rollguard.same_contract(P["partner"], pp_prev_day, day) else None
                esd = s30.EsDay(E, day, ep, s0)                       # Partner: Periode/Toleranz aus apply_params
            rows, check = {}, {}
            stored = s30._stored_setups(day) if stored_check else None
            for (q, fl) in VARIANTS:
                key = f"{q}|{fl}"
                lst = []
                for (k, side), d in sorted(setups[(q, fl)].items()):
                    lv = s30.mnq_levels(T, day, int(k), prev, ctx, zones, snap, vw, k930)
                    f = s30.setup_features(T, day, d, B, lv, vw, mb, s0, st_e, st_d, atr20, rng_prev, on_rng, rth_open, esd)
                    poc = s26.running_poc(T, day, int(k))
                    f["vpoc_near"] = poc is not None and abs(int(T.p[int(k)]) - poc) <= s26.VPOC_AVOID
                    f["out"] = s30.outcomes(T, d, tv, fee, flat) if f["cand_ok"] else {}
                    lst.append(f)
                rows[key] = lst
                if stored is not None:
                    mine = [{"k": d["k"], "side": d["side"], "kind": d["kind"], "lo": d["lo"], "hi": d["hi"], "struct": d["struct"],
                             "bits": d["bits"]} for d in setups[(q, fl)].values()]
                    check[key] = s30.same_setups(mine, stored.get(key, []))
            res = {"day": day, "instr": P["instr"], "partnerInstr": P["partner"], "rows": rows, "check": check,
                   "es": esd is not None, "atr20": atr20, "nEvents": len(events), "nBars": int(B.n),
                   "nEventsByKind": {kk: sum(1 for e in events if e[0] == kk) for kk in s26.KINDS}}
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
            del esd
        else:
            B = st.step(T, day)[0]
        st.advance(T, day, B)
        rng.append(s30.day_range(T))
        if E is not None and E.n:
            pp_prev = s25.rth_summary(E, day); pp_prev_day = day
        del T, E, B
        if n % 10 == 0:
            print(f"[{tag}] {day} {n + 1}/{len(allk)} {time.time() - t0:.2f}s", flush=True)


def _verify_locks(names: tuple) -> None:
    import research_register as rr
    for nm in names:
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"nicht eingefroren oder geaendert ({nm}): {v}")


def _guard_ok(own: bool = True) -> None:
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")
    _verify_locks(((LOCK_NAME,) if own else ()) + (s26.LOCK_NAME, s30.LOCK_NAME))
    s26._guard_ok()                                                        # auch S14/S15/S25


def _same(a, b) -> bool:
    """Exakte Gleichheit verschachtelter Ergebnisse; NaN == NaN."""
    if isinstance(a, dict) and isinstance(b, dict):
        return a.keys() == b.keys() and all(_same(a[k], b[k]) for k in a)
    if isinstance(a, (list, tuple)) and isinstance(b, (list, tuple)):
        return len(a) == len(b) and all(_same(x, y) for x, y in zip(a, b))
    if isinstance(a, float) or isinstance(b, float):
        try:
            fa, fb = float(a), float(b)
        except (TypeError, ValueError):
            return False
        return (math.isnan(fa) and math.isnan(fb)) or fa == fb
    return bool(a == b)


def _sha_self() -> str:
    import research_register as rr
    return rr.sha256(os.path.abspath(__file__))


def cmd_validate(a) -> int:
    """Portpruefung: Parameter-Schicht mit MNQ-Originalwerten, MNQ-Daten, erste 8 DEV-Tage ohne Vorlauf (wie S26 Teil 0)."""
    import resource_guard as rgd
    _guard_ok(own=False)
    apply_params(MNQ)
    if active_params()["period"] != rx.PERIOD:
        raise RuntimeError("Shim-Periode stimmt nicht")
    days = b6.cache_days(DEV[0], DEV[1])[:N_VALIDATE]
    out = os.path.join(a.out, "validate"); os.makedirs(out, exist_ok=True)
    for fn in os.listdir(out):
        if fn.endswith(".pkl"):
            os.remove(os.path.join(out, fn))
    with rgd.ResearchGuard("study32-validate", "GENESIS Studie 32 Portpruefung (MNQ-Parameter, 8 DEV-Tage)") as g:
        process(g, [], days, out, "val", MNQ, stored_check=True)
    res = {"utc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"), "params": MNQ, "active": active_params(),
           "days": days, "setups": {}, "s30rows": {}, "study32_sha256": _sha_self()}
    ok = True
    for day in days:
        with open(os.path.join(out, f"{day}.pkl"), "rb") as fh:
            d = pickle.load(fh)
        chk = d["check"]
        okd = len(chk) == len(VARIANTS) and all(chk.values())
        with open(os.path.join(s30.S26_DAYS, f"{day}.pkl"), "rb") as fh:
            r26 = pickle.load(fh)
        ev_ok = d["nEvents"] == r26.get("nEvents") and d["nEventsByKind"] == r26.get("nEventsByKind")
        res["setups"][day] = {"ok": okd and ev_ok, "variants": chk, "eventsByKindEqual": ev_ok, "nEvents": d["nEvents"],
                              "n": {k: len(v) for k, v in d["rows"].items()}}
        ok = ok and okd and ev_ok
        p30 = os.path.join(S30_OUT, "days", f"{day}.pkl")
        if os.path.exists(p30):
            with open(p30, "rb") as fh:
                ref = pickle.load(fh)
            same = _same(d["rows"], ref["rows"])
            res["s30rows"][day] = same
            ok = ok and same
        else:
            res["s30rows"][day] = None
    res["ok"] = bool(ok)
    with open(os.path.join(a.out, "port_validation.json"), "w", encoding="utf-8") as fh:
        json.dump(res, fh, indent=1, default=float)
    print(json.dumps({"ok": res["ok"], "setups": {d: v["ok"] for d, v in res["setups"].items()}, "s30rows": res["s30rows"]}, indent=1))
    return 0 if ok else 2


def _require_validation(out: str) -> dict:
    import research_register as rr
    p = os.path.join(out, "port_validation.json")
    if not os.path.exists(p):
        raise rr.RegisterViolation("Portpruefung fehlt - kein ES-Lauf (fail closed)")
    with open(p, encoding="utf-8") as fh:
        v = json.load(fh)
    if not v.get("ok"):
        raise rr.RegisterViolation("Portpruefung nicht bestanden - kein ES-Lauf (fail closed)")
    if v.get("study32_sha256") != _sha_self():
        raise rr.RegisterViolation("study32.py seit der Portpruefung geaendert - Portpruefung wiederholen (fail closed)")
    return v


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok(own=True)
    _require_validation(a.out)
    apply_params(ES)
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    alld = es_days()
    for ch in a.chunk:
        warm, days = chunk_days(ch, CHUNKS, alld)
        with rgd.ResearchGuard(f"study32-{ch}", f"GENESIS Studie 32 ES-2RxV-Atlas Teil {ch + 1}/{CHUNKS}") as g:
            process(g, warm, days, out, f"run{ch}", ES)
    print("RUN_DONE", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Auswertung
def load_rows(out: str, variant=MAIN) -> tuple[list[dict], dict]:
    key = f"{variant[0]}|{variant[1]}"
    rows, info = [], {"days": 0, "partnerDays": 0, "setupsByVariant": defaultdict(int), "events": 0,
                      "eventsByKind": defaultdict(int)}
    for fn in sorted(os.listdir(os.path.join(out, "days"))):
        if not fn.endswith(".pkl"):
            continue
        with open(os.path.join(out, "days", fn), "rb") as fh:
            d = pickle.load(fh)
        info["days"] += 1; info["partnerDays"] += int(bool(d.get("es"))); info["events"] += d.get("nEvents", 0)
        for kk, v in d.get("nEventsByKind", {}).items():
            info["eventsByKind"][kk] += v
        for kk, v in d["rows"].items():
            info["setupsByVariant"][kk] += len(v)
        for r in d["rows"].get(key, []):
            r = dict(r); r["day"] = d["day"]; rows.append(r)
    info["setupsByVariant"] = dict(info["setupsByVariant"]); info["eventsByKind"] = dict(info["eventsByKind"])
    return rows, info


def nq_atlas() -> tuple[dict | None, str]:
    """NQ-Atlas der Studie 30: Bericht, falls vorhanden; sonst aus den S30-Tagesdateien neu gerechnet (nur lesend)."""
    p = os.path.join(S30_OUT, "study30_report.json")
    if os.path.exists(p):
        with open(p, encoding="utf-8") as fh:
            rep = json.load(fh)
        return rep["atlas"], f"study30_report.json (population {rep.get('population')})"
    dd = os.path.join(S30_OUT, "days")
    if not os.path.isdir(dd):
        return None, "nicht verfuegbar"
    rows, checks = s30.load_rows(S30_OUT)
    pop = s30.population(rows)
    return json.loads(json.dumps(s30.atlas(pop), default=float)), f"neu gerechnet aus study30/days ({checks['days']} Tage, population {len(pop)})"


def _sign(x) -> int:
    return int(np.sign(x)) if x is not None and np.isfinite(x) else 0


def compare(nq: dict, es: dict) -> dict:
    """Je Merkmal: Spanne (oberste minus unterste Klasse) je Haelfte und Ausstieg auf NQ und ES, Vorzeichen-Konsistenz."""
    feats, both, cross, opposite = {}, [], [], []
    for f in FEATURES:
        a = nq["features"].get(f, {}); b = es["features"].get(f, {})
        row = {}
        cells = []
        for inst, at in (("NQ", a), ("ES", b)):
            row[inst] = {}
            for h in HALVES:
                for ex in EXITS:
                    s = (at.get("spread") or {}).get(h, {}).get(ex)
                    c = None if s is None else {"diffR": s["diffR"], "t": s["t"], "hi": s["hi"], "lo": s["lo"], "sign": _sign(s["diffR"])}
                    row[inst][f"{h}|{ex}"] = c
                    cells.append(c)
        row["nqSameSign"] = bool(a.get("sameSignBothHalvesBothExits"))
        row["esSameSign"] = bool(b.get("sameSignBothHalvesBothExits"))
        row["classesMatch"] = all(c is not None for c in cells) and len({(c["hi"], c["lo"]) for c in cells}) == 1
        row["bothInstruments"] = row["nqSameSign"] and row["esSameSign"]
        row["sameDirectionAll8"] = row["classesMatch"] and len({c["sign"] for c in cells}) == 1 and cells[0]["sign"] != 0
        if row["bothInstruments"]:
            both.append(f)
            (cross if row["sameDirectionAll8"] else opposite).append(f)
        feats[f] = row
    return {"features": feats, "sameSignBothHalvesBothInstruments": both, "sameDirectionAcrossInstruments": cross,
            "consistentButOppositeOrClassMismatch": opposite}


def cmd_report(a) -> int:
    rows, info = load_rows(a.out)
    pop = s30.population(rows)
    es_at = json.loads(json.dumps(s30.atlas(pop), default=float))
    pv = None
    pvp = os.path.join(a.out, "port_validation.json")
    if os.path.exists(pvp):
        with open(pvp, encoding="utf-8") as fh:
            v = json.load(fh)
        pv = {"ok": v["ok"], "days": v["days"], "setupsOk": {d: x["ok"] for d, x in v["setups"].items()}, "s30rows": v["s30rows"],
              "utc": v["utc"]}
    nq, src = nq_atlas()
    rep = {"study": "GENESIS Studie 32 - S26-Abfolge auf ES 2RxV (MES-Kosten), NQ als Partner, Kontext-Atlas (DEV, beschreibend)",
           "protocol": "docs/genesis/STUDY32_PROTOKOLL.md", "variant": f"{MAIN[0]}|{MAIN[1]}", "params": ES,
           "costs": dict(zip(("tickValue", "feesPerSide"), cost("ES"))), "portValidation": pv,
           "esDaysExpected": len(es_days()), "info": info, "setups": len(rows), "population": len(pop),
           "partnerShare": round(float(np.mean([np.isfinite(r.get('es_vwap_al', float('nan'))) for r in pop])), 3) if pop else None,
           "byYear": {y: {ex: s30._stats([r for r in pop if r["day"][:4] == y], ex) for ex in EXITS} for y in ("2021", "2022", "2023", "2024")},
           "atlas": es_at, "nqSource": src}
    if nq is not None:
        rep["nqBase"] = nq.get("base")
        rep["comparison"] = compare(nq, es_at)
    with open(os.path.join(a.out, "study32_report.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"days": info["days"], "partnerDays": info["partnerDays"], "setups": len(rows), "population": len(pop),
                      "base": es_at["base"], "nqSource": src,
                      "both": rep.get("comparison", {}).get("sameSignBothHalvesBothInstruments"),
                      "cross": rep.get("comparison", {}).get("sameDirectionAcrossInstruments")}, indent=1, default=float))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description="GENESIS Studie 32 - ES 2RxV Kontext-Atlas")
    sub = ap.add_subparsers(dest="cmd", required=True)
    v = sub.add_parser("validate"); v.add_argument("--out", default=OUT); v.set_defaults(fn=cmd_validate)
    r = sub.add_parser("run"); r.add_argument("--chunk", type=int, nargs="+", required=True); r.add_argument("--out", default=OUT)
    r.set_defaults(fn=cmd_run)
    p = sub.add_parser("report"); p.add_argument("--out", default=OUT); p.set_defaults(fn=cmd_report)
    a = ap.parse_args(argv)
    os.makedirs(a.out, exist_ok=True)
    return a.fn(a)


if __name__ == "__main__":
    raise SystemExit(main())
