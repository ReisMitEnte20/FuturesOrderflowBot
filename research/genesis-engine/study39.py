"""GENESIS Studie 39 - Nachrichten-Schock 08:30 ET auf NQ und ES; genau EINE Hypothese wird nach einer vorab festgelegten
Regel nur auf DEV-A ausgewaehlt. Protokoll docs/genesis/STUDY39_PROTOKOLL.md (vor jedem Lauf mit Renditen eingefroren).

Ereignis je Instrument und Tag: r1 = letzter Preis bis 08:31:00 minus letzter Preis bis 08:30:00 ET (Ticks).
Schock, wenn |r1| >= 3 x Median der |r1| der letzten 20 Handelstage (kausal, je Instrument). Richtung = Vorzeichen von r1.
Filter: ALL (jeder Schock) oder CONF (Aggressor-Delta 08:30-08:31 hat dasselbe Vorzeichen wie r1).
Handel: CONT (mit dem Schock) oder REV (dagegen), Einstieg erster Trade ab 08:31:00 + 100 ms, Ausstieg erster Trade ab
Einstieg + 5/15/30/60 min + 100 ms, 2 Ticks Slippage je Seite (Nachrichtenminute, vorsichtig), 0,50 USD je Seite (Lucid).
Kein Stop (Zeitausstieg). Keine Orders, nur Forschung.

  python -I study39.py run --period DEV --chunk 0 1 2 3
  python -I study39.py select                 nur DEV-A, 16 Kandidaten, alle im Register
  python -I study39.py confirm                DEV-B, nur der ausgewaehlte Kandidat
  python -I study39.py run --period TEST --chunk 0 1 2 3     NUR nach bestandener Bestaetigung
  python -I study39.py report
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
import study35 as s35  # noqa: E402
import xmarket as xm  # noqa: E402

NS = b6.NS
OUT = os.environ.get("FOB_STUDY39_OUT", "A:/FOB-Data/_state/research/study39")
LOCK_NAME = "STUDY39_PROTOKOLL.lock.json"
STRATEGY = "S39-NEWS-0830"
CHUNKS = 4
DEV, DEV_A, DEV_B, TEST, PERIODS = s35.DEV, s35.DEV_A, s35.DEV_B, s35.TEST, s35.PERIODS
INSTR = s35.INSTR

# ------------------------------------------------------------------------------------------- Regeln (vorab fest)
NORM_DAYS = 20
Z_MIN = 3.0
PRE_MAX_S = 600                                    # letzter Trade vor 08:30 hoechstens 10 min alt
HORIZONS = (300, 900, 1800, 3600)
MODES = ("CONT", "REV")
FILTERS = ("ALL", "CONF")
LAT_NS = s35.LAT_NS
SLIP = 2                                           # Ticks je Seite
SEL = {"trades_min": 80, "t_min": 2.0}
CONFIRM_T = 1.65
TEST_T = 2.0


# ------------------------------------------------------------------------------------------- Bausteine (rein, getestet)
def shock(T, day: str) -> dict | None:
    """r1, Aggressor-Delta und Zeitpunkte der Nachrichtenminute 08:30:00-08:31:00 ET; None ohne frischen Preis vor 08:30."""
    a, b = b6.et_ns(day, 8, 30), b6.et_ns(day, 8, 31)
    ia, ib = T.before(a + 1), T.before(b + 1)                    # letzter Trade mit t <= a bzw. t <= b
    if ia < 0 or T.t[ia] < a - PRE_MAX_S * NS or ib <= ia:
        return None
    sv = int((T.s[ia + 1:ib + 1] * T.v[ia + 1:ib + 1]).sum())
    return {"r1": int(T.p[ib]) - int(T.p[ia]), "delta1": sv, "b": int(b)}


def zscore(r1: int, hist) -> float | None:
    """|r1| / Median der |r1| der letzten 20 Tage (mindestens 1 Tick); None, solange weniger als 20 Tage vorliegen."""
    if len(hist) < NORM_DAYS:
        return None
    return abs(r1) / max(float(np.median(list(hist)[-NORM_DAYS:])), 1.0)


def trades_for(T, b: int) -> dict:
    """Einstieg erster Trade ab 08:31:00 + 100 ms; je Dauer Ausstieg erster Trade ab Einstieg + Dauer + 100 ms."""
    i = int(np.searchsorted(T.t, b + LAT_NS, "left"))
    if i >= T.n:
        return {}
    te, pe = int(T.t[i]), int(T.p[i])
    out = {}
    for h in HORIZONS:
        j = min(int(np.searchsorted(T.t, te + h * NS + LAT_NS, "left")), T.n - 1)
        out[h] = (te, int(T.t[j]), pe, int(T.p[j]))
    return out


def net_usd(d: int, pe: int, px: int, mode: str, tv: float, fee: float) -> float:
    side = d if mode == "CONT" else -d
    return (side * (px - pe) - 2 * SLIP) * tv - 2 * fee


def day_instr(T, day: str, hist, cost: tuple[float, float]) -> tuple[dict, int | None]:
    """Ergebnis eines Instruments an einem Tag und |r1| fuer die Normierung kuenftiger Tage."""
    s = shock(T, day)
    if s is None:
        return {"ok": False}, None
    z = zscore(s["r1"], hist)
    ev = z is not None and z >= Z_MIN and s["r1"] != 0
    d = int(np.sign(s["r1"]))
    res = {"ok": z is not None, "r1": s["r1"], "z": z, "delta1": s["delta1"], "event": bool(ev), "d": d,
           "conf": bool(ev and np.sign(s["delta1"]) == d), "tv": cost[0], "fee": cost[1], "trades": {}}
    if ev:
        res["trades"] = trades_for(T, s["b"])
    return res, abs(s["r1"])


# ------------------------------------------------------------------------------------------- Lauf
def _verify_lock() -> None:
    import research_register as rr
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 39 nicht eingefroren oder geaendert: {v}")


def _guard_period(period: str) -> None:
    import research_register as rr
    _verify_lock()
    if period == "DEV":
        rr.check_use(DEV[0], DEV[1], "development")
    else:
        g = s35.load_json(os.path.join(OUT, "gate.json"))
        if not (g and g.get("passed") is True):
            raise rr.RegisterViolation("TEST nur nach bestandener Bestaetigung auf DEV-B - fail closed")
        for a, z, purpose in TEST:
            rr.check_use(a, z, purpose)


def chunk_days(k: int, n: int, days: list[str]) -> tuple[list[str], list[str]]:
    sz = math.ceil(len(days) / n); mine = days[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = days.index(mine[0])
    return days[max(0, j - NORM_DAYS):j], mine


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
        res = {"day": day, "period": period, "instr": {}}
        for k in INSTR:
            T = xm.load_ticks(g, k, day)
            r, absr = day_instr(T, day, hist[k], cost[k])
            res["instr"][k] = r
            if absr is not None:
                hist[k].append(absr)
            del T
        if trade and not os.path.exists(pth):
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
        if n % 40 == 0:
            print(f"[{tag}] {day} {n + 1}/{len(warm) + len(days)} {time.time() - t0:.2f}s", flush=True)


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_period(a.period)
    days = s35.common_days(a.period)
    outdir = os.path.join(OUT, a.period.lower()); os.makedirs(outdir, exist_ok=True)
    for ch in a.chunk:
        warm, mine = chunk_days(ch, CHUNKS, days)
        with rgd.ResearchGuard(f"study39-{a.period.lower()}-{ch}", f"GENESIS Studie 39 {a.period} Teil {ch + 1}/{CHUNKS}") as g:
            process(g, warm, mine, outdir, f"{a.period}{ch}", a.period)
    return 0


# ------------------------------------------------------------------------------------------- Auswertung
def _load(period: str) -> list[dict]:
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
    return [(f, h, m) for f in FILTERS for h in HORIZONS for m in MODES]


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
            if not (x.get("ok") and x.get("event")) or (f == "CONF" and not x.get("conf")):
                continue
            tr = x["trades"].get(h)
            if tr:
                tot += net_usd(x["d"], tr[2], tr[3], m, x["tv"], x["fee"]); n += 1
        if n:
            out.append((r["day"], tot, n))
    return out


def _cand_stats(days, f, h, m, lo, hi):
    st = s35.stats(cand_rows(days, f, h, m, lo=lo, hi=hi))
    per = {k: s35.stats(cand_rows(days, f, h, m, (k,), lo, hi)) for k in INSTR}
    return st, per


def select(days: list[dict]) -> dict:
    """Vorab festgelegte Auswahl NUR auf DEV-A: zulaessig mit >= 80 Trades und Netto > 0 auf jedem Instrument; gewaehlt wird
    der hoechste Tages-t, falls >= 2,0 (Gleichstand: Filterreihenfolge, kuerzere Dauer, CONT vor REV); sonst keiner."""
    table = []
    for f, h, m in candidates():
        st, per = _cand_stats(days, f, h, m, *DEV_A)
        elig = st.get("trades", 0) >= SEL["trades_min"] and all(per[k].get("netUsd", -1) > 0 for k in INSTR)
        table.append({"key": key_of(f, h, m), "devA": st, "perInstr": per, "eligible": bool(elig)})
    order = {f: i for i, f in enumerate(FILTERS)}
    el = [c for c in table if c["eligible"] and (c["devA"].get("tDay") or -99) >= SEL["t_min"]]
    el.sort(key=lambda c: (-c["devA"]["tDay"], order[parse_key(c["key"])[0]], parse_key(c["key"])[1], parse_key(c["key"])[2]))
    return {"table": table, "selected": el[0]["key"] if el else None}


def confirm(days: list[dict], key: str) -> dict:
    f, h, m = parse_key(key)
    st, per = _cand_stats(days, f, h, m, *DEV_B)
    c = {"mean_pos": st.get("meanDayUsd", -1) > 0, "t": (st.get("tDay") or -99) >= CONFIRM_T,
         "each_instr_pos": all(per[k].get("netUsd", -1) > 0 for k in INSTR)}
    return {"key": key, "devB": st, "perInstr": per, "criteria": c, "passed": all(c.values())}


def test_verdict(days: list[dict], key: str) -> dict:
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
    res = select(_load("DEV")); res["utc"] = _now()
    for c in res["table"]:
        rr.log_experiment(STRATEGY, c["key"], {"fee": 0.5, "slip": SLIP, "zMin": Z_MIN, "stage": "Auswahl DEV-A"},
                          DEV_A[0], DEV_A[1], "development",
                          {"trades": c["devA"].get("trades"), "meanDayUsd": c["devA"].get("meanDayUsd"), "tDay": c["devA"].get("tDay"),
                           "eligible": c["eligible"], "selected": c["key"] == res["selected"]})
    with open(p, "w", encoding="utf-8") as f:
        json.dump(res, f, indent=1)
    for c in sorted(res["table"], key=lambda c: -(c["devA"].get("tDay") or -99)):
        print(c["key"], c["eligible"], c["devA"].get("trades"), c["devA"].get("meanDayUsd"), c["devA"].get("tDay"),
              {k: c["perInstr"][k].get("netUsd") for k in INSTR})
    print("AUSWAHL:", res["selected"])
    return 0


def cmd_confirm(a) -> int:
    import research_register as rr
    _verify_lock()
    sel = s35.load_json(os.path.join(OUT, "selection.json"))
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
        res = confirm(_load("DEV"), sel["selected"]); res["utc"] = _now()
        rr.log_experiment(STRATEGY, sel["selected"], {"fee": 0.5, "slip": SLIP, "zMin": Z_MIN, "stage": "Bestaetigung DEV-B"},
                          DEV_B[0], DEV_B[1], "development",
                          {"passed": res["passed"], "trades": res["devB"].get("trades"), "meanDayUsd": res["devB"].get("meanDayUsd"),
                           "tDay": res["devB"].get("tDay")})
    with open(gp, "w", encoding="utf-8") as f:
        json.dump(res, f, indent=1)
    print(json.dumps(res, indent=1))
    return 0


def cmd_report(a) -> int:
    rep = {"selection": s35.load_json(os.path.join(OUT, "selection.json")), "gate": s35.load_json(os.path.join(OUT, "gate.json"))}
    dd = _load("DEV")
    if dd and rep["gate"]:                       # DEV-B aller Kandidaten erst nach festgelegter Auswahl (beschreibend)
        rep["devB_all"] = {}
        for f, h, m in candidates():
            st, per = _cand_stats(dd, f, h, m, *DEV_B)
            rep["devB_all"][key_of(f, h, m)] = {"devB": st, "perInstr": {k: per[k].get("netUsd") for k in INSTR}}
        rep["events"] = {k: {"days": sum(1 for r in dd if r["instr"].get(k, {}).get("ok")),
                             "events": sum(1 for r in dd if r["instr"].get(k, {}).get("event")),
                             "conf": sum(1 for r in dd if r["instr"].get(k, {}).get("conf"))} for k in INSTR}
    td = _load("TEST")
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
    with open(os.path.join(OUT, "study39_report.json"), "w", encoding="utf-8") as f:
        json.dump(rep, f, indent=1)
    print(json.dumps({k: v for k, v in rep.items() if k != "devB_all"}, indent=1)[:6000])
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="study39")
    sp = ap.add_subparsers(dest="cmd", required=True)
    r = sp.add_parser("run"); r.add_argument("--period", choices=("DEV", "TEST"), required=True)
    r.add_argument("--chunk", type=int, nargs="+", required=True)
    sp.add_parser("select"); sp.add_parser("confirm"); sp.add_parser("report")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "select": cmd_select, "confirm": cmd_confirm, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
