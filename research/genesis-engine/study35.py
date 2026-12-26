"""GENESIS Studie 35 - Intraday-Momentum "Noise Area" (Zarattini/Aziz/Barbon 2024) auf NQ und ES zusammen.
Genau EINE Hypothese (H35), Protokoll docs/genesis/STUDY35_PROTOKOLL.md (vor jedem Lauf eingefroren).

Regel (je Instrument, 1 Kontrakt, MNQ auf NQ-Preisen und MES auf ES-Preisen):
  sigma(tau) = Mittel der letzten 14 Tage von |Preis(tau) / Eroeffnung - 1|, tau = 10:00, 10:30, ..., 15:30 ET.
  Obere Grenze = max(Eroeffnung, Vortagesschluss) * (1 + sigma), untere = min(Eroeffnung, Vortagesschluss) * (1 - sigma).
  Nur zu den Halbstundenmarken: flach -> long ueber der oberen, short unter der unteren Grenze;
  long -> raus, wenn Preis < max(obere Grenze, VWAP) (dann short, falls unter der unteren); short gespiegelt.
  Glattstellung zum Sessionende (15:59 ET). 100 ms Latenz, 1 Tick Slippage je Seite, 0,50 USD Gebuehr je Seite.
Keine Orders, nur Forschung.

  python -I study35.py run --period DEV --chunk 0 1 2 3
  python -I study35.py gate
  python -I study35.py run --period TEST --chunk 0 1 2 3     NUR nach bestandenem Gate
  python -I study35.py report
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
import study14 as s14  # noqa: E402
import xmarket as xm  # noqa: E402

NS = b6.NS
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.environ.get("FOB_STUDY35_OUT", "A:/FOB-Data/_state/research/study35")
LOCK_NAME = "STUDY35_PROTOKOLL.lock.json"
STRATEGY = "S35-NOISE-AREA-MOMENTUM"
CHUNKS = 4

DEV = b6.DEV
DEV_A, DEV_B = s14.DEV_A, s14.DEV_B
TEST = (("2019-05-06", "2019-12-31", "robustness"), ("2020-01-01", "2020-12-31", "stress"))
PERIODS = {"DEV": (DEV[0], DEV[1]), "TEST": (TEST[0][0], TEST[1][1])}

# ------------------------------------------------------------------------------------------- Regeln (vorab fest)
INSTR = {"MNQ": "mnq.example.json", "ES": "mes.example.json"}     # ES-Preise, Handel in MES
LOOKBACK = 14                                                     # Tage fuer sigma
MARKS = tuple((h, m) for h in range(10, 16) for m in (0, 30))     # 10:00 .. 15:30 ET (12 Marken)
LAT_NS = 100_000_000                                              # 100 ms
SLIP = 1                                                          # 1 Tick je Seite
GATE = {"days_min": 100, "t_min": 2.0}
TEST_T_MIN = 1.65


def cost(instr: str) -> tuple[float, float]:
    """Tickwert aus config/instruments, Gebuehr je Seite aus der Lucid-Konfiguration (0,50 USD, Nutzerentscheidung)."""
    with open(os.path.join(REPO, "config", "instruments", INSTR[instr]), encoding="utf-8") as f:
        tv = float(json.load(f)["tickValue"])
    with open(os.path.join(REPO, "config", "propfirms", "lucidflex-21d.json"), encoding="utf-8") as f:
        fee = float(json.load(f)["feePerSideUsd"])
    return tv, fee


# ------------------------------------------------------------------------------------------- Bausteine (rein, getestet)
def mark_ns(day: str) -> np.ndarray:
    return np.array([b6.et_ns(day, h, m) for h, m in MARKS], np.int64)


def day_profile(T, day: str) -> dict | None:
    """Eroeffnung (erster Trade ab 09:30), Preis und RTH-VWAP vor jeder Marke (nur Trades < Marke), RTH-Schluss (<= 16:00)."""
    if T.n == 0:
        return None
    i0 = int(np.searchsorted(T.t, b6.et_ns(day, 9, 30), "left"))
    i_end = int(np.searchsorted(T.t, b6.et_ns(day, 16, 0), "right"))
    if i_end - i0 < 100:
        return None
    mk = mark_ns(day)
    idx = np.searchsorted(T.t, mk, "left")                         # erster Trade >= Marke
    p = T.p.astype(np.float64); v = T.v.astype(np.float64)
    cpv = np.concatenate(([0.0], np.cumsum(p[i0:] * v[i0:]))); cv = np.concatenate(([0.0], np.cumsum(v[i0:])))
    px = np.full(len(mk), np.nan); vw = np.full(len(mk), np.nan)
    for j, ix in enumerate(idx):
        if ix - 1 >= i0:
            px[j] = p[ix - 1]
            n = ix - i0
            vw[j] = cpv[n] / cv[n] if cv[n] > 0 else np.nan
    return {"day": day, "open": float(p[i0]), "close": float(p[i_end - 1]), "px": px, "vwap": vw}


def sigma(hist: list[np.ndarray]) -> np.ndarray:
    """Mittel der |Preis/Eroeffnung - 1| der letzten 14 Tage je Marke; NaN bei weniger als 14 Tagen."""
    if len(hist) < LOOKBACK:
        return np.full(len(MARKS), np.nan)
    return np.nanmean(np.vstack(hist[-LOOKBACK:]), axis=0)


def bounds(open_: float, prev_close: float | None, sig: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    hi_ref = max(open_, prev_close) if prev_close is not None else open_
    lo_ref = min(open_, prev_close) if prev_close is not None else open_
    return hi_ref * (1 + sig), lo_ref * (1 - sig)


def decide(pos: int, P: float, ub: float, lb: float, vw: float) -> int:
    """Zielposition an einer Marke (Regel siehe Modulkopf). NaN-Werte -> Position halten."""
    if not (np.isfinite(P) and np.isfinite(ub) and np.isfinite(lb)):
        return pos
    vwv = vw if np.isfinite(vw) else None
    if pos > 0:
        stop = max(ub, vwv) if vwv is not None else ub
        if P < stop:
            return -1 if P < lb else 0
        return 1
    if pos < 0:
        stop = min(lb, vwv) if vwv is not None else lb
        if P > stop:
            return 1 if P > ub else 0
        return -1
    return 1 if P > ub else (-1 if P < lb else 0)


def fill(T, ts: int, buy: bool) -> tuple[int, int] | None:
    """Erster Trade ab ts + 100 ms, 1 Tick Slippage gegen uns. -> (Index, Preis in Ticks) oder None."""
    i = int(np.searchsorted(T.t, ts + LAT_NS, "left"))
    if i >= T.n:
        return None
    return i, int(T.p[i]) + (SLIP if buy else -SLIP)


def simulate(T, day: str, prof: dict, ub: np.ndarray, lb: np.ndarray, tv: float, fee: float, flat: int) -> list[dict]:
    """Positionsfolge ueber die Marken vor flat; Glattstellung am ersten Trade ab flat (+100 ms)."""
    trades = []
    pos, ent = 0, None
    mk = mark_ns(day)

    def close(ts_):
        nonlocal pos, ent
        f = fill(T, ts_, buy=pos < 0)
        if f is None:
            f = (T.n - 1, int(T.p[-1]) + (SLIP if pos < 0 else -SLIP))
        g = pos * (f[1] - ent[1])
        trades.append({"side": pos, "entry_ts": int(T.t[ent[0]]), "exit_ts": int(T.t[f[0]]), "fill_in": ent[1], "fill_out": f[1],
                       "gross": int(g), "net": round(g * tv - 2 * fee, 2), "mark_in": ent[2]})
        pos, ent = 0, None

    for j, ts_ in enumerate(mk):
        if ts_ >= flat:
            break
        tgt = decide(pos, prof["px"][j], ub[j], lb[j], prof["vwap"][j])
        if tgt == pos:
            continue
        if pos != 0:
            close(ts_)
        if tgt != 0:
            f = fill(T, ts_, buy=tgt > 0)
            if f is not None and int(T.t[f[0]]) < flat:
                pos, ent = tgt, (f[0], f[1], j)
    if pos != 0:
        close(flat)
    return trades


# ------------------------------------------------------------------------------------------- Lauf
def load_json(p: str):
    if not os.path.exists(p):
        return None
    with open(p, encoding="utf-8") as f:
        return json.load(f)


def _verify_lock() -> None:
    import research_register as rr
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 35 nicht eingefroren oder geaendert: {v}")


def _guard_period(period: str) -> None:
    import research_register as rr
    _verify_lock()
    if period == "DEV":
        rr.check_use(DEV[0], DEV[1], "development")
    else:
        g = load_json(os.path.join(OUT, "gate.json"))
        if not (g and g.get("passed") is True):
            raise rr.RegisterViolation("TEST nur nach bestandenem DEV-Gate - fail closed")
        for a, z, purpose in TEST:
            rr.check_use(a, z, purpose)


def common_days(period: str) -> list[str]:
    a, z = PERIODS[period]
    return xm.common_days("MNQ", "ES", a, z)


def chunk_days(k: int, n: int, days: list[str]) -> tuple[list[str], list[str]]:
    """Teil k von n; Vorlauf = 14 Vortage desselben Zeitraums (sigma) - der erste Teil startet ohne Vorlauf."""
    sz = math.ceil(len(days) / n); mine = days[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = days.index(mine[0])
    return days[max(0, j - LOOKBACK):j], mine


def prev_close_ok(prev: dict | None, instr: str, day: str) -> float | None:
    """Vortagesschluss nur am vorherigen Handelstag im selben Kontrakt (sonst ohne Lueckenanpassung)."""
    import rollguard
    import study7 as s7
    if prev is None or prev["day"] != s7.prev_trading_day(day):
        return None
    return prev["close"] if rollguard.same_contract(instr, prev["day"], day) else None


def process(g, warm: list[str], days: list[str], outdir: str, tag: str, period: str) -> None:
    a, z = PERIODS[period]
    st = {k: {"hist": deque(maxlen=LOOKBACK), "prev": None, "cost": cost(k)} for k in INSTR}
    for n, day in enumerate(warm + days):
        if not (a <= day <= z):
            raise RuntimeError(f"Tag {day} ausserhalb {period} - Abbruch (fail closed)")
        trade = n >= len(warm)
        pth = os.path.join(outdir, f"{day}.pkl")
        g.check(); t0 = time.time()
        res = {"day": day, "period": period, "instr": {}}
        flat = b6.flat_ns(day)
        for k, S in st.items():
            T = xm.load_ticks(g, k, day)
            prof = day_profile(T, day)
            if trade and prof is not None:
                sig = sigma(list(S["hist"]))
                pc = prev_close_ok(S["prev"], k, day)
                ub, lb = bounds(prof["open"], pc, sig)
                tv, fee = S["cost"]
                trs = simulate(T, day, prof, ub, lb, tv, fee, flat) if np.isfinite(sig).all() else []
                res["instr"][k] = {"trades": trs, "sigmaOk": bool(np.isfinite(sig).all()), "gapAdj": pc is not None}
            if prof is not None:
                S["hist"].append(np.abs(prof["px"] / prof["open"] - 1.0))
            S["prev"] = prof
            del T
        if trade and not os.path.exists(pth):
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
        if n % 20 == 0:
            print(f"[{tag}] {day} {n + 1}/{len(warm) + len(days)} {time.time() - t0:.2f}s", flush=True)


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_period(a.period)
    days = common_days(a.period)
    outdir = os.path.join(OUT, a.period.lower()); os.makedirs(outdir, exist_ok=True)
    for ch in a.chunk:
        warm, mine = chunk_days(ch, CHUNKS, days)
        with rgd.ResearchGuard(f"study35-{a.period.lower()}-{ch}", f"GENESIS Studie 35 {a.period} Teil {ch + 1}/{CHUNKS}") as g:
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


def day_series(days: list[dict], instr: tuple = tuple(INSTR)) -> list[tuple[str, float, int]]:
    """(Tag, Netto-USD des Tages ueber die Instrumente, Trades) fuer Tage mit mindestens einem Trade."""
    out = []
    for r in days:
        trs = [x for k in instr for x in r["instr"].get(k, {}).get("trades", [])]
        if trs:
            out.append((r["day"], float(sum(x["net"] for x in trs)), len(trs)))
    return out


def stats(series: list[tuple[str, float, int]]) -> dict:
    if not series:
        return {"days": 0}
    x = np.array([s[1] for s in series])
    t = float(x.mean() / (x.std(ddof=1) / math.sqrt(len(x)))) if len(x) > 2 and x.std(ddof=1) > 0 else float("nan")
    eq = np.cumsum(x); dd = float((eq - np.maximum.accumulate(np.r_[0.0, eq])[1:]).min())
    gw, gl = x[x > 0].sum(), -x[x < 0].sum()
    return {"days": int(len(x)), "trades": int(sum(s[2] for s in series)), "meanDayUsd": round(float(x.mean()), 2),
            "tDay": round(t, 3) if t == t else None, "netUsd": round(float(x.sum()), 2), "pfDays": round(float(gw / gl), 3) if gl > 0 else None,
            "winDays": round(float((x > 0).mean()), 3), "worstDay": round(float(x.min()), 2), "maxDD": round(dd, 2)}


def gate(days: list[dict]) -> dict:
    """DEV-Gate H35 (alle muessen gelten): >= 100 Handelstage; Mittel Tages-Netto-USD (MNQ+MES) > 0 in DEV-A UND DEV-B;
    Tages-t ueber DEV >= 2,0; Netto-USD je Instrument ueber DEV > 0."""
    ser = day_series(days)
    A = [s for s in ser if DEV_A[0] <= s[0] <= DEV_A[1]]; B = [s for s in ser if DEV_B[0] <= s[0] <= DEV_B[1]]
    s, sa, sb = stats(ser), stats(A), stats(B)
    per = {k: stats(day_series(days, (k,))) for k in INSTR}
    c = {"days": s["days"] >= GATE["days_min"], "devA_pos": sa.get("meanDayUsd", -1) > 0, "devB_pos": sb.get("meanDayUsd", -1) > 0,
         "t": (s.get("tDay") or -99) >= GATE["t_min"], "each_instr_pos": all(per[k].get("netUsd", -1) > 0 for k in INSTR)}
    return {"all": s, "devA": sa, "devB": sb, "perInstr": per, "criteria": c, "passed": all(c.values())}


def cmd_gate(a) -> int:
    import research_register as rr
    _verify_lock()
    days = common_days("DEV")
    d = os.path.join(OUT, "dev")
    have = {fn[:-4] for fn in os.listdir(d) if fn.endswith(".pkl")} if os.path.isdir(d) else set()
    missing = [x for x in days if x not in have]
    if missing:
        print(f"DEV unvollstaendig: {len(missing)} Tage fehlen (z. B. {missing[:3]})")
        return 2
    res = gate(load_days("DEV"))
    res["utc"] = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())
    with open(os.path.join(OUT, "gate.json"), "w", encoding="utf-8") as f:
        json.dump(res, f, indent=1)
    rr.log_experiment(STRATEGY, "H35|noise14|vwap|30min", {"lookback": LOOKBACK, "marks": "10:00-15:30/30", "fee": 0.5, "slip": SLIP},
                      DEV[0], DEV[1], "development",
                      {"passed": res["passed"], "days": res["all"]["days"], "meanDayUsd": res["all"].get("meanDayUsd"), "tDay": res["all"].get("tDay")})
    print(json.dumps(res, indent=1))
    return 0


def _splits(days: list[dict]) -> dict:
    e = {"all": stats(day_series(days))}
    for k in INSTR:
        e[k] = stats(day_series(days, (k,)))
    for y in sorted({r["day"][:4] for r in days}):
        e[y] = stats(day_series([r for r in days if r["day"][:4] == y]))
    for side, nm in ((1, "long"), (-1, "short")):
        sub = [{"day": r["day"], "instr": {k: {"trades": [x for x in v.get("trades", []) if x["side"] == side]} for k, v in r["instr"].items()}}
               for r in days]
        e[nm] = stats(day_series(sub))
    return e


def cmd_report(a) -> int:
    rep = {}
    for period in ("DEV", "TEST"):
        dd = load_days(period)
        if dd:
            rep[period] = _splits(dd)
            if period == "DEV":
                rep[period]["DEV-A"] = stats([s for s in day_series(dd) if DEV_A[0] <= s[0] <= DEV_A[1]])
                rep[period]["DEV-B"] = stats([s for s in day_series(dd) if DEV_B[0] <= s[0] <= DEV_B[1]])
    tst = rep.get("TEST", {}).get("all")
    if tst and tst.get("days"):
        rep["testVerdict"] = {"passed": tst["meanDayUsd"] > 0 and (tst.get("tDay") or -99) >= TEST_T_MIN,
                              "criterion": f"meanDayUsd > 0 und tDay >= {TEST_T_MIN}"}
        mark = os.path.join(OUT, "test_logged.json")
        if not os.path.exists(mark):
            import research_register as rr
            for a0, z0, purpose in TEST:
                y = rep["TEST"].get(a0[:4], {"days": 0})
                rr.log_experiment(STRATEGY, "H35|noise14|vwap|30min", {"test": "einmalig nach DEV-Gate"}, a0, z0, purpose,
                                  {"days": y.get("days"), "meanDayUsd": y.get("meanDayUsd"), "tDay": y.get("tDay"),
                                   "verdictPooled": rep["testVerdict"]["passed"]})
            with open(mark, "w", encoding="utf-8") as f:
                json.dump({"utc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())}, f)
    with open(os.path.join(OUT, "study35_report.json"), "w", encoding="utf-8") as f:
        json.dump(rep, f, indent=1)
    print(json.dumps(rep, indent=1))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="study35")
    sp = ap.add_subparsers(dest="cmd", required=True)
    r = sp.add_parser("run"); r.add_argument("--period", choices=("DEV", "TEST"), required=True)
    r.add_argument("--chunk", type=int, nargs="+", required=True)
    sp.add_parser("gate"); sp.add_parser("report")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "gate": cmd_gate, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
