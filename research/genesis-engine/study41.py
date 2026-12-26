"""GENESIS Studie 41 - NQ-ES-Spread: Intraday-Mean-Reversion mit beiden Beinen (marktneutral).
Genau EINE Hypothese; Protokoll docs/genesis/STUDY41_PROTOKOLL.md und STUDY41_PROTOKOLL_v2.md (vor jedem Lauf mit Renditen eingefroren).

Spread zu jedem Minutenschluss ab 09:30 ET (letzter Trade bis zur vollen Minute): s = ln(NQ / NQ_Eroeffnung) - beta * ln(ES / ES_Eroeffnung);
beta = OLS-Steigung der 1-min-Renditen (NQ auf ES) der letzten 5 gemeinsamen Handelstage (kausal, taeglich neu).
z = (s - Mittel) / Standardabweichung der letzten 60 Minutenwerte (einschliesslich des aktuellen), ab 10:30 ET.
Einstieg zum Minutenschluss, wenn z von unten +2,5 erreicht (Spread teuer: MNQ short, MES long) bzw. von oben -2,5
(MNQ long, MES short), spaetestens 15:30 ET; hoechstens eine Position. Ausstieg zum ersten Minutenschluss mit |z| < 0,5 (Ziel)
oder |z| > 3,5 (Stop), nach 60 min oder spaetestens zur letzten vollen Minute 60 s vor der Glattstellzeit. Groesse: 2 MNQ gegen n MES = max(1, rund(beta * 2 * Preis_NQ * Tickwert_MNQ / (Preis_ES * Tickwert_MES))).
Fuellungen je Bein: erster Trade ab Entscheidungssekunde + 100 ms; 1 Tick Slippage je Seite und Kontrakt, 0,50 USD je Seite
und Kontrakt (Lucid). Keine Orders, nur Forschung.

  python -I study41.py run --period DEV --chunk 0 1 2 3
  python -I study41.py evaluate
  python -I study41.py run --period VAL --chunk 0      NUR nach bestandenem DEV-Gate
  python -I study41.py valtest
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
import study38 as s38  # noqa: E402
import xmarket as xm  # noqa: E402

NS = b6.NS
OUT = os.environ.get("FOB_STUDY41_OUT", "A:/FOB-Data/_state/research/study41")
LOCK_NAME = "STUDY41_PROTOKOLL_v2.lock.json"               # v2: Fehlerbehebung z-Index (siehe STUDY41_PROTOKOLL_v2.md)
STRATEGY = "S41-NQES-SPREAD"
CHUNKS = 4
DEV = s35.DEV
VAL = ("2024-07-01", "2024-12-31")
LEGS = ("MNQ", "ES")                                  # ES-Preise, gehandelt als MES (Kosten aus Studie 35)

# ------------------------------------------------------------------------------------------- Regeln (vorab fest)
BETA_DAYS = 5
BETA_MIN_OBS = 1000
STEP = 60                                             # Entscheidungen je volle Minute
Z_WIN = 60                                            # Minutenwerte
Z_IN, Z_OUT, Z_STOP = 2.5, 0.5, 3.5
SENS_Z = (2.0, 3.0)                                   # nur beschreibend (Plateau)
MAX_HOLD = 60                                         # Minuten
K_FIRST = 60                                          # Minute 60 = 10:30 ET
K_LAST = s38.K_END // STEP                            # Minute 360 = 15:30 ET
N_MNQ = 2
LAT_NS, SLIP = s35.LAT_NS, s35.SLIP
COST_STRESS = 2.0
HALVES = (("2021-01-01", "2021-06-30"), ("2021-07-01", "2021-12-31"), ("2022-01-01", "2022-06-30"), ("2022-07-01", "2022-12-31"),
          ("2023-01-01", "2023-06-30"), ("2023-07-01", "2023-12-31"), ("2024-01-01", "2024-06-30"))
GATE = {"trades_min": 100, "t_min": 2.0, "halves_pos_min": 5}
VAL_T = 1.65


# ------------------------------------------------------------------------------------------- Kern
def minute_returns(G: dict) -> np.ndarray:
    """1-min-Log-Renditen 09:30-16:00 aus dem letzten Preis je voller Minute (NaN, wo kein Preis)."""
    p = G["P"][::60]
    with np.errstate(invalid="ignore", divide="ignore"):
        return np.diff(np.log(p))


def beta_from(hist) -> float:
    """OLS-Steigung (mit Achsenabschnitt) der NQ- auf die ES-1-min-Renditen der letzten 5 Tage; NaN bei zu wenig Daten."""
    if len(hist) < BETA_DAYS:
        return float("nan")
    rn = np.concatenate([h[0] for h in list(hist)[-BETA_DAYS:]]); re = np.concatenate([h[1] for h in list(hist)[-BETA_DAYS:]])
    m = np.isfinite(rn) & np.isfinite(re)
    if m.sum() < BETA_MIN_OBS:
        return float("nan")
    x, y = re[m] - re[m].mean(), rn[m] - rn[m].mean()
    vx = float((x * x).sum())
    return float((x * y).sum() / vx) if vx > 0 else float("nan")


def _first(P: np.ndarray) -> float:
    f = np.flatnonzero(np.isfinite(P))
    return float(P[f[0]]) if len(f) else float("nan")


def spread_z(PN: np.ndarray, PE: np.ndarray, beta: float) -> tuple[np.ndarray, np.ndarray]:
    """(Spread, z) je volle Minute (Index m = Sekunde 60 m); z nur, wenn die letzten 60 Minutenwerte vollstaendig sind und
    die Streuung > 0 ist."""
    with np.errstate(invalid="ignore", divide="ignore"):
        s = (np.log(PN / _first(PN)) - beta * np.log(PE / _first(PE)))[::STEP]
    fin = np.isfinite(s); v = np.where(fin, s, 0.0)
    c0 = np.concatenate(([0], np.cumsum(fin))); c1 = np.concatenate(([0.0], np.cumsum(v))); c2 = np.concatenate(([0.0], np.cumsum(v * v)))
    n = len(s); z = np.full(n, np.nan)
    k = np.arange(Z_WIN - 1, n)
    cnt = c0[k + 1] - c0[k + 1 - Z_WIN]
    m = (c1[k + 1] - c1[k + 1 - Z_WIN]) / Z_WIN
    var = (c2[k + 1] - c2[k + 1 - Z_WIN]) / Z_WIN - m * m
    ok = (cnt == Z_WIN) & (var > 0) & fin[k]
    z[k[ok]] = (s[k[ok]] - m[ok]) / np.sqrt(var[ok])
    return s, z


def signals(z: np.ndarray, k_exit_by: int, z_in: float = Z_IN) -> list[tuple[int, int, int, str]]:
    """(m_ein, Seite, m_aus, Grund) in Minuten-Indizes. Seite +1 = Spread long (MNQ long, MES short), -1 = Spread short.
    Einstieg nur beim Erreichen der Schwelle (Kreuzung), erst nach dem Ausstieg der vorigen Position."""
    out = []
    k_last = min(K_LAST, k_exit_by - 1)
    with np.errstate(invalid="ignore"):
        up = np.zeros(len(z), bool); dn = np.zeros(len(z), bool)
        up[1:] = (z[:-1] < z_in) & (z[1:] >= z_in)
        dn[1:] = (z[:-1] > -z_in) & (z[1:] <= -z_in)
    cand = np.flatnonzero(up | dn)
    free = K_FIRST
    for k in cand:
        if k < free or k > k_last:
            continue
        side = -1 if up[k] else 1
        hi = min(k + MAX_HOLD, k_exit_by)
        w = z[k + 1:hi + 1]
        with np.errstate(invalid="ignore"):
            tgt = np.flatnonzero(np.abs(w) < Z_OUT); stp = np.flatnonzero(np.abs(w) > Z_STOP)
        j_t = tgt[0] if len(tgt) else 10 ** 9; j_s = stp[0] if len(stp) else 10 ** 9
        if min(j_t, j_s) < len(w):
            j = min(j_t, j_s); ko = k + 1 + j; why = "target" if j_t <= j_s else "stop"
        else:
            ko = hi; why = "time" if hi == k + MAX_HOLD else "flat"
        out.append((int(k), side, int(ko), why))
        free = ko + 1
    return out


def fill(T, G: dict, k: int) -> tuple[int, int]:
    """Erster Trade ab Rastersekunde k + 100 ms -> (Zeit, Preis in Ticks)."""
    i = min(int(np.searchsorted(T.t, G["g"][k] + LAT_NS, "left")), T.n - 1)
    return int(T.t[i]), int(T.p[i])


def n_mes(beta: float, p_nq: float, p_es: float, cost: dict) -> int:
    tv_n, tv_e = cost["MNQ"][0], cost["ES"][0]
    return max(1, int(round(beta * N_MNQ * p_nq * tv_n / (p_es * tv_e))))


def pair_pnl(side: int, ne: int, pe_n: int, px_n: int, pe_e: int, px_e: int, cost: dict, mult: float = 1.0) -> float:
    """Netto-USD eines Paar-Trades: MNQ-Bein Seite `side` mit 2 Kontrakten, MES-Bein Gegenseite mit `ne` Kontrakten."""
    (tvn, fen), (tve, fee) = cost["MNQ"], cost["ES"]
    leg_n = side * N_MNQ * (px_n - pe_n) * tvn - N_MNQ * mult * (2 * SLIP * tvn + 2 * fen)
    leg_e = -side * ne * (px_e - pe_e) * tve - ne * mult * (2 * SLIP * tve + 2 * fee)
    return float(leg_n + leg_e)


def day_trades(T: dict, G: dict, beta: float, day: str, cost: dict, z_in: float, z: np.ndarray | None = None) -> list[dict]:
    if z is None:
        _, z = spread_z(G["MNQ"]["P"], G["ES"]["P"], beta)
    exit_by = min(s38.k_flat(day) - 60, s38.GRID_S) // STEP
    out = []
    for m, side, mo, why in signals(z, exit_by, z_in):
        k, ko = m * STEP, mo * STEP
        ne = n_mes(beta, G["MNQ"]["P"][k], G["ES"]["P"][k], cost)
        (_, pen), (_, pee) = fill(T["MNQ"], G["MNQ"], k), fill(T["ES"], G["ES"], k)
        (_, pxn), (_, pxe) = fill(T["MNQ"], G["MNQ"], ko), fill(T["ES"], G["ES"], ko)
        out.append({"day": day, "k": k, "ko": ko, "side": side, "why": why, "nMes": ne, "z": round(float(z[m]), 3),
                    "grossNqTicks": side * (pxn - pen), "grossEsTicks": -side * (pxe - pee),
                    "net": pair_pnl(side, ne, pen, pxn, pee, pxe, cost), "net2": pair_pnl(side, ne, pen, pxn, pee, pxe, cost, COST_STRESS)})
    return out


# ------------------------------------------------------------------------------------------- Lauf
def _verify_lock() -> None:
    import research_register as rr
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 41 nicht eingefroren oder geaendert: {v}")


def _days(period: str) -> tuple[list[str], list[str]]:
    dev = xm.common_days("MNQ", "ES", DEV[0], DEV[1])
    if period == "DEV":
        return [], dev
    return dev[-BETA_DAYS:], xm.common_days("MNQ", "ES", VAL[0], VAL[1])


def _guard_period(period: str) -> None:
    import research_register as rr
    _verify_lock()
    if period == "DEV":
        rr.check_use(DEV[0], DEV[1], "development")
        return
    d = s35.load_json(os.path.join(OUT, "dev.json"))
    if not (d and d.get("gate", {}).get("passed")):
        raise rr.RegisterViolation("VAL nur nach bestandenem DEV-Gate - fail closed")
    rr.check_use(VAL[0], VAL[1], "validation")


def chunk_days(k: int, n: int, days: list[str]) -> tuple[list[str], list[str]]:
    sz = math.ceil(len(days) / n); mine = days[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = days.index(mine[0])
    return days[max(0, j - BETA_DAYS):j], mine


def process(g, warm: list[str], days: list[str], outdir: str, tag: str, period: str) -> None:
    lo = DEV[0] if period == "DEV" else xm.common_days("MNQ", "ES", DEV[0], DEV[1])[-BETA_DAYS]
    hi = DEV[1] if period == "DEV" else VAL[1]
    hist: deque = deque(maxlen=BETA_DAYS)
    cost = {k: s35.cost(k) for k in LEGS}
    for n, day in enumerate(warm + days):
        if not (lo <= day <= hi):
            raise RuntimeError(f"Tag {day} ausserhalb {period} - Abbruch (fail closed)")
        g.check(); t0 = time.time()
        T = {k: xm.load_ticks(g, k, day) for k in LEGS}
        G = {k: s38.grid(T[k], day) for k in LEGS}
        pth = os.path.join(outdir, f"{day}.pkl")
        if n >= len(warm) and not os.path.exists(pth):
            res = {"day": day, "period": period, "beta": None, "trades": {}}
            beta = beta_from(hist)
            if all(G[k] is not None for k in LEGS) and np.isfinite(beta):
                res["beta"] = beta
                _, z = spread_z(G["MNQ"]["P"], G["ES"]["P"], beta)
                for zi in (Z_IN,) + SENS_Z:
                    res["trades"][str(zi)] = day_trades(T, G, beta, day, cost, zi, z)
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
        if all(G[k] is not None for k in LEGS):
            hist.append((minute_returns(G["MNQ"]), minute_returns(G["ES"])))
        del T, G
        if n % 20 == 0:
            print(f"[{tag}] {day} {n + 1}/{len(warm) + len(days)} {time.time() - t0:.2f}s", flush=True)


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_period(a.period)
    warm0, days = _days(a.period)
    outdir = os.path.join(OUT, a.period.lower()); os.makedirs(outdir, exist_ok=True)
    n = CHUNKS if a.period == "DEV" else 1
    for ch in a.chunk:
        warm, mine = chunk_days(ch, n, days)
        if a.period == "VAL" and ch == 0:
            warm = warm0 + warm
        with rgd.ResearchGuard(f"study41-{a.period.lower()}-{ch}", f"GENESIS Studie 41 {a.period} Teil {ch + 1}/{n}") as g:
            process(g, warm, mine, outdir, f"{a.period}{ch}", a.period)
    return 0


# ------------------------------------------------------------------------------------------- Auswertung
def load_trades(period: str, zi: float) -> tuple[list[dict], int, list[float]]:
    d = os.path.join(OUT, period.lower()); trades, days, betas = [], 0, []
    for fn in sorted(os.listdir(d)) if os.path.isdir(d) else []:
        if fn.endswith(".pkl"):
            with open(os.path.join(d, fn), "rb") as f:
                r = pickle.load(f)
            days += 1
            if r["beta"] is not None:
                betas.append(r["beta"]); trades += r["trades"].get(str(zi), [])
    return trades, days, betas


def series(trades: list[dict], key: str = "net", lo: str = "0000", hi: str = "9999") -> list[tuple[str, float, int]]:
    acc: dict[str, list] = {}
    for t in trades:
        if lo <= t["day"] <= hi:
            a = acc.setdefault(t["day"], [0.0, 0]); a[0] += t[key]; a[1] += 1
    return [(d, v[0], v[1]) for d, v in sorted(acc.items())]


def describe(trades: list[dict]) -> dict:
    why: dict[str, list] = {}
    for t in trades:
        x = why.setdefault(t["why"], [0, 0.0]); x[0] += 1; x[1] += t["net"]
    n = len(trades)
    return {"byExit": {k: [v[0], round(v[1], 2)] for k, v in sorted(why.items())},
            "meanHoldMin": round(float(np.mean([(t["ko"] - t["k"]) / 60 for t in trades])), 1) if n else None,
            "meanGrossNqTicks": round(float(np.mean([t["grossNqTicks"] for t in trades])), 2) if n else None,
            "meanGrossEsTicks": round(float(np.mean([t["grossEsTicks"] for t in trades])), 2) if n else None,
            "meanNetUsd": round(float(np.mean([t["net"] for t in trades])), 2) if n else None}


def gate(st: dict, halves: list[dict], st2: dict) -> dict:
    """DEV-Gate: >= 100 Trades, Tages-t >= 2,0, >= 5 von 7 Halbjahren positiv, Netto > 0 mit doppelten Kosten."""
    c = {"trades": st.get("trades", 0) >= GATE["trades_min"], "t": (st.get("tDay") or -99) >= GATE["t_min"],
         "halves_pos": sum(1 for h in halves if h.get("netUsd", 0) > 0) >= GATE["halves_pos_min"],
         "stress_net_pos": st2.get("netUsd", -1) > 0}
    return {"criteria": c, "passed": all(c.values())}


def val_verdict(st: dict, st2: dict) -> dict:
    c = {"mean_pos": st.get("meanDayUsd", -1) > 0, "t": (st.get("tDay") or -99) >= VAL_T, "stress_net_pos": st2.get("netUsd", -1) > 0}
    return {"criteria": c, "passed": all(c.values())}


def _complete(period: str) -> bool:
    _, days = _days(period)
    d = os.path.join(OUT, period.lower())
    have = {fn[:-4] for fn in os.listdir(d) if fn.endswith(".pkl")} if os.path.isdir(d) else set()
    miss = [x for x in days if x not in have]
    if miss:
        print(f"{period} unvollstaendig: {len(miss)} Tage fehlen")
    return not miss


def _now() -> str:
    return time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())


def cmd_evaluate(a) -> int:
    import research_register as rr
    _verify_lock()
    p = os.path.join(OUT, "dev.json")
    if os.path.exists(p):
        print("DEV-Auswertung existiert bereits (fail closed)")
        return 2
    if not _complete("DEV"):
        return 2
    out = {"utc": _now(), "sens": {}}
    for zi in (Z_IN,) + SENS_Z:
        tr, days, betas = load_trades("DEV", zi)
        st = s35.stats(series(tr)); st2 = s35.stats(series(tr, "net2"))
        halves = [s35.stats(series(tr, lo=x, hi=y)) for x, y in HALVES]
        rec = {"all": st, "stress": st2, "halves": [h.get("netUsd") for h in halves], "describe": describe(tr), "days": days,
               "betaMedian": round(float(np.median(betas)), 3) if betas else None}
        if zi == Z_IN:
            rec["gate"] = gate(st, halves, st2); out.update(rec)
        else:
            out["sens"][str(zi)] = rec
        rr.log_experiment(STRATEGY, f"DEV|z{zi}", {"zIn": zi, "zOut": Z_OUT, "zStop": Z_STOP, "win": Z_WIN, "betaDays": BETA_DAYS,
                                                    "maxHold": MAX_HOLD, "fee": 0.5, "slip": SLIP, "primary": zi == Z_IN},
                          DEV[0], DEV[1], "development",
                          {"passed": rec["gate"]["passed"] if zi == Z_IN else None, "trades": st.get("trades"), "meanDayUsd": st.get("meanDayUsd"),
                           "tDay": st.get("tDay"), "netUsd": st.get("netUsd"), "stressNetUsd": st2.get("netUsd")})
        print(zi, json.dumps({k: v for k, v in rec.items() if k != "describe"}), json.dumps(rec["describe"]), flush=True)
    with open(p, "w", encoding="utf-8") as f:
        json.dump(out, f, indent=1)
    print("GATE:", out["gate"])
    return 0


def cmd_valtest(a) -> int:
    import research_register as rr
    _verify_lock()
    d = s35.load_json(os.path.join(OUT, "dev.json"))
    if not (d and d.get("gate", {}).get("passed")):
        print("kein bestandenes DEV-Gate - kein VAL-Test")
        return 2
    p = os.path.join(OUT, "val.json")
    if os.path.exists(p):
        print("VAL-Test existiert bereits (fail closed)")
        return 2
    if not _complete("VAL"):
        return 2
    tr, days, betas = load_trades("VAL", Z_IN)
    st = s35.stats(series(tr)); st2 = s35.stats(series(tr, "net2"))
    res = {"utc": _now(), "all": st, "stress": st2, "verdict": val_verdict(st, st2), "describe": describe(tr), "trades": tr}
    rr.log_experiment(STRATEGY, f"VAL|z{Z_IN}", {"zIn": Z_IN, "stage": "VAL einmalig"}, VAL[0], VAL[1], "validation",
                      {"passed": res["verdict"]["passed"], "trades": st.get("trades"), "meanDayUsd": st.get("meanDayUsd"),
                       "tDay": st.get("tDay"), "netUsd": st.get("netUsd"), "stressNetUsd": st2.get("netUsd")})
    with open(p, "w", encoding="utf-8") as f:
        json.dump(res, f, indent=1)
    print(json.dumps({k: v for k, v in res.items() if k != "trades"}, indent=1))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="study41")
    sp = ap.add_subparsers(dest="cmd", required=True)
    r = sp.add_parser("run"); r.add_argument("--period", choices=("DEV", "VAL"), required=True)
    r.add_argument("--chunk", type=int, nargs="+", required=True)
    sp.add_parser("evaluate"); sp.add_parser("valtest")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "evaluate": cmd_evaluate, "valtest": cmd_valtest}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
