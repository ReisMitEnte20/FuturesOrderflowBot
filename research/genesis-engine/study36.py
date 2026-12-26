"""GENESIS Studie 36 - Momentum der letzten halben Stunde (Gao/Han/Li/Zhou 2018; Baltussen/Da/Lammers/Martens 2021)
auf NQ und ES zusammen. Genau EINE Hypothese (H36), Protokoll docs/genesis/STUDY36_PROTOKOLL.md (vor jedem Lauf eingefroren).

Regel (je Instrument, 1 Kontrakt, MNQ auf NQ-Preisen und MES auf ES-Preisen):
  r = Preis(15:30) / Vortagesschluss - 1   (letzter Trade vor 15:30; Vortagesschluss = letzter Trade bis 16:00 am
                                             vorherigen Handelstag im selben Kontrakt, sonst kein Handel)
  r > 0 -> Long, r < 0 -> Short, Einstieg erster Trade ab 15:30:00 + 100 ms, Ausstieg erster Trade ab Sessionende-Zeit
  (15:59 ET) + 100 ms, je 1 Tick Slippage gegen uns, 0,50 USD je Seite. Kein Stopp (29 Minuten Haltedauer).
Bausteine (Tagesprofil, Fill, Kosten, Vortagesschluss, Statistik, Gate) aus der eingefrorenen Studie 35 (nur Import).
Keine Orders, nur Forschung.

  python -I study36.py run --period DEV --chunk 0 1 2 3
  python -I study36.py gate
  python -I study36.py run --period TEST --chunk 0 1 2 3     NUR nach bestandenem Gate
  python -I study36.py report
"""
from __future__ import annotations

import argparse
import json
import math
import os
import pickle
import sys
import time

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import batch1m as b6  # noqa: E402
import study35 as s35  # noqa: E402
import xmarket as xm  # noqa: E402

OUT = os.environ.get("FOB_STUDY36_OUT", "A:/FOB-Data/_state/research/study36")
LOCK_NAME = "STUDY36_PROTOKOLL.lock.json"
STRATEGY = "S36-LATE-DAY-MOMENTUM"
CHUNKS = 4
DEV, DEV_A, DEV_B, TEST, PERIODS = s35.DEV, s35.DEV_A, s35.DEV_B, s35.TEST, s35.PERIODS
INSTR = s35.INSTR
ENTRY = (15, 30)
J_ENTRY = s35.MARKS.index(ENTRY)          # Index der 15:30-Marke im Tagesprofil von Studie 35
TEST_T_MIN = 1.65


# ------------------------------------------------------------------------------------------- Bausteine (rein, getestet)
def signal(prof: dict | None, prev_close: float | None) -> tuple[int, float]:
    """(Seite, r): r = Preis vor 15:30 / Vortagesschluss - 1; ohne Vortagesschluss oder Preis -> (0, nan)."""
    if prof is None or prev_close is None or not prev_close > 0:
        return 0, float("nan")
    p = prof["px"][J_ENTRY]
    if not np.isfinite(p):
        return 0, float("nan")
    r = float(p / prev_close - 1.0)
    return (1 if r > 0 else (-1 if r < 0 else 0)), r


def trade(T, day: str, side: int, r: float, tv: float, fee: float, flat: int) -> dict | None:
    """Ein Trade 15:30 -> Sessionende-Zeit mit Latenz und Slippage (Bausteine aus Studie 35)."""
    t_in = b6.et_ns(day, *ENTRY)
    if side == 0 or t_in >= flat:
        return None
    f_in = s35.fill(T, t_in, buy=side > 0)
    if f_in is None or int(T.t[f_in[0]]) >= flat:
        return None
    f_out = s35.fill(T, flat, buy=side < 0)
    if f_out is None:
        f_out = (T.n - 1, int(T.p[-1]) + (s35.SLIP if side < 0 else -s35.SLIP))
    g = side * (f_out[1] - f_in[1])
    return {"side": side, "entry_ts": int(T.t[f_in[0]]), "exit_ts": int(T.t[f_out[0]]), "fill_in": f_in[1], "fill_out": f_out[1],
            "gross": int(g), "net": round(g * tv - 2 * fee, 2), "r": r}


# ------------------------------------------------------------------------------------------- Lauf
def _verify_lock() -> None:
    import research_register as rr
    for nm in (LOCK_NAME, s35.LOCK_NAME):
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"{nm} nicht eingefroren oder geaendert: {v}")


def _guard_period(period: str) -> None:
    import research_register as rr
    _verify_lock()
    if period == "DEV":
        rr.check_use(DEV[0], DEV[1], "development")
    else:
        g = s35.load_json(os.path.join(OUT, "gate.json"))
        if not (g and g.get("passed") is True):
            raise rr.RegisterViolation("TEST nur nach bestandenem DEV-Gate - fail closed")
        for a, z, purpose in TEST:
            rr.check_use(a, z, purpose)


def chunk_days(k: int, n: int, days: list[str]) -> tuple[list[str], list[str]]:
    """Teil k von n; Vorlauf = 1 Vortag (Vortagesschluss)."""
    sz = math.ceil(len(days) / n); mine = days[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = days.index(mine[0])
    return days[max(0, j - 1):j], mine


def process(g, warm: list[str], days: list[str], outdir: str, tag: str, period: str) -> None:
    a, z = PERIODS[period]
    st = {k: {"prev": None, "cost": s35.cost(k)} for k in INSTR}
    for n, day in enumerate(warm + days):
        if not (a <= day <= z):
            raise RuntimeError(f"Tag {day} ausserhalb {period} - Abbruch (fail closed)")
        is_trade = n >= len(warm)
        pth = os.path.join(outdir, f"{day}.pkl")
        g.check(); t0 = time.time()
        res = {"day": day, "period": period, "instr": {}}
        flat = b6.flat_ns(day)
        for k, S in st.items():
            T = xm.load_ticks(g, k, day)
            prof = s35.day_profile(T, day)
            if is_trade:
                pc = s35.prev_close_ok(S["prev"], k, day)
                side, r = signal(prof, pc)
                tv, fee = S["cost"]
                x = trade(T, day, side, r, tv, fee, flat) if prof is not None else None
                res["instr"][k] = {"trades": [x] if x else [], "r": r, "prevOk": pc is not None}
            S["prev"] = prof
            del T
        if is_trade and not os.path.exists(pth):
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
        if n % 20 == 0:
            print(f"[{tag}] {day} {n + 1}/{len(warm) + len(days)} {time.time() - t0:.2f}s", flush=True)


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_period(a.period)
    days = s35.common_days(a.period)
    outdir = os.path.join(OUT, a.period.lower()); os.makedirs(outdir, exist_ok=True)
    for ch in a.chunk:
        warm, mine = chunk_days(ch, CHUNKS, days)
        with rgd.ResearchGuard(f"study36-{a.period.lower()}-{ch}", f"GENESIS Studie 36 {a.period} Teil {ch + 1}/{CHUNKS}") as g:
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


def cmd_gate(a) -> int:
    import research_register as rr
    _verify_lock()
    days = s35.common_days("DEV")
    d = os.path.join(OUT, "dev")
    have = {fn[:-4] for fn in os.listdir(d) if fn.endswith(".pkl")} if os.path.isdir(d) else set()
    missing = [x for x in days if x not in have]
    if missing:
        print(f"DEV unvollstaendig: {len(missing)} Tage fehlen (z. B. {missing[:3]})")
        return 2
    res = s35.gate(load_days("DEV"))                 # gleiches Gate wie Studie 35 (Protokoll Abschnitt Gate)
    res["utc"] = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())
    with open(os.path.join(OUT, "gate.json"), "w", encoding="utf-8") as f:
        json.dump(res, f, indent=1)
    rr.log_experiment(STRATEGY, "H36|1530-1559|prevclose", {"entry": "15:30", "exit": "flat 15:59", "fee": 0.5, "slip": s35.SLIP},
                      DEV[0], DEV[1], "development",
                      {"passed": res["passed"], "days": res["all"]["days"], "meanDayUsd": res["all"].get("meanDayUsd"), "tDay": res["all"].get("tDay")})
    print(json.dumps(res, indent=1))
    return 0


def _r_splits(days: list[dict], edges) -> dict:
    out = {}
    if not edges:
        return out
    lo, hi = edges
    for nm, f in (("rLow", lambda x: abs(x) < lo), ("rMid", lambda x: lo <= abs(x) < hi), ("rHigh", lambda x: abs(x) >= hi)):
        sub = [{"day": r["day"], "instr": {k: v for k, v in r["instr"].items() if np.isfinite(v.get("r", np.nan)) and f(v["r"])}} for r in days]
        out[nm] = s35.stats(s35.day_series(sub))
    return out


def cmd_report(a) -> int:
    dev = load_days("DEV")
    ra = np.array([abs(v["r"]) for r in dev if DEV_A[0] <= r["day"] <= DEV_A[1] for v in r["instr"].values()
                   if np.isfinite(v.get("r", np.nan))])
    edges = (float(np.quantile(ra, 1 / 3)), float(np.quantile(ra, 2 / 3))) if len(ra) >= 30 else None
    rep = {"rEdgesDevA": edges}
    for period in ("DEV", "TEST"):
        dd = load_days(period)
        if dd:
            rep[period] = s35._splits(dd)
            rep[period].update(_r_splits(dd, edges))
            if period == "DEV":
                rep[period]["DEV-A"] = s35.stats([s for s in s35.day_series(dd) if DEV_A[0] <= s[0] <= DEV_A[1]])
                rep[period]["DEV-B"] = s35.stats([s for s in s35.day_series(dd) if DEV_B[0] <= s[0] <= DEV_B[1]])
    tst = rep.get("TEST", {}).get("all")
    if tst and tst.get("days"):
        rep["testVerdict"] = {"passed": tst["meanDayUsd"] > 0 and (tst.get("tDay") or -99) >= TEST_T_MIN,
                              "criterion": f"meanDayUsd > 0 und tDay >= {TEST_T_MIN}"}
        mark = os.path.join(OUT, "test_logged.json")
        if not os.path.exists(mark):
            import research_register as rr
            for a0, z0, purpose in TEST:
                y = rep["TEST"].get(a0[:4], {"days": 0})
                rr.log_experiment(STRATEGY, "H36|1530-1559|prevclose", {"test": "einmalig nach DEV-Gate"}, a0, z0, purpose,
                                  {"days": y.get("days"), "meanDayUsd": y.get("meanDayUsd"), "tDay": y.get("tDay"),
                                   "verdictPooled": rep["testVerdict"]["passed"]})
            with open(mark, "w", encoding="utf-8") as f:
                json.dump({"utc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())}, f)
    with open(os.path.join(OUT, "study36_report.json"), "w", encoding="utf-8") as f:
        json.dump(rep, f, indent=1)
    print(json.dumps(rep, indent=1))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="study36")
    sp = ap.add_subparsers(dest="cmd", required=True)
    r = sp.add_parser("run"); r.add_argument("--period", choices=("DEV", "TEST"), required=True)
    r.add_argument("--chunk", type=int, nargs="+", required=True)
    sp.add_parser("gate"); sp.add_parser("report")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "gate": cmd_gate, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
