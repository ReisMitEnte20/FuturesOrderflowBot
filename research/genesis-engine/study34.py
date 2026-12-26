"""GENESIS Studie 34 - Gruenauer-Kernsetup, genau EINE Hypothese (H34), NQ und ES zusammen.

H34: Macht ES zwischen 09:35 und 10:30 ET ein neues RTH-Tageshoch UEBER dem RTH-Vortageshoch, schaffen die Kaeufer danach
60 s lang hoechstens 2 Ticks mehr (Absorption: Kaufaggression ohne Fortschritt) und uebernehmen danach binnen 120 s die
Verkaeufer (Preis >= 4 Ticks unter dem Hoch des 60-s-Fensters bei negativem Delta seit dem neuen Hoch), dann bringt ein
MNQ-Short (Stop 4 Ticks ueber dem NQ-Tageshoch, Ausstieg R2) im Mittel ein positives Netto-R nach 0,50 USD Gebuehr je
Seite und 1 Tick Slippage je Seite. Gespiegelt am Tief unter dem Vortagestief (Long).
Signal = ES, Handel = NQ (MNQ) - wie Gruenauer ("im ES ... absorbiert ... im Nasdaq genutzt").

Alle Schwellen sind relativ (Vortagesextrem, Tageshoch, Zeitfenster, Tick-Abstaende) und brauchen keine Volumenhoehe -
sie gelten 2019 wie 2024 gleich. Protokoll docs/genesis/STUDY34_PROTOKOLL.md (vor jedem Lauf eingefroren).
Keine Orders, nur Forschung.

  python -I study34.py count --start 2022-01-01 --end 2022-06-30   Ereignisse zaehlen (DEV, ohne Trades)
  python -I study34.py run --period DEV --chunk 0 1                DEV-Lauf, Teile 1+2 von 4 (Speicherwaechter)
  python -I study34.py gate                                        DEV-Gate -> study34/gate.json (+ Register)
  python -I study34.py run --period TEST --chunk 0 1               NUR nach bestandenem Gate: 2019-05-06..2020-12-31
  python -I study34.py report                                      Bericht -> study34/study34_report.json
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
import study14 as s14  # noqa: E402
import xmarket as xm  # noqa: E402

NS = b6.NS
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.environ.get("FOB_STUDY34_OUT", "A:/FOB-Data/_state/research/study34")
LOCK_NAME = "STUDY34_PROTOKOLL.lock.json"
STRATEGY = "S34-GRUENAUER-ES-FAILED-HIGH"
CHUNKS = 4

DEV = b6.DEV
DEV_A, DEV_B = s14.DEV_A, s14.DEV_B
TEST = (("2019-05-06", "2019-12-31", "robustness"), ("2020-01-01", "2020-12-31", "stress"))   # Registerbloecke Y2019/Y2020
PERIODS = {"DEV": (DEV[0], DEV[1]), "TEST": (TEST[0][0], TEST[1][1])}

# ------------------------------------------------------------------------------------------- Regeln (vorab fest)
SIG, TRD = "ES", "MNQ"                 # Signal ES, Handel MNQ (NQ-Preise)
WIN = ((9, 35), (10, 30))              # Zeitpunkt des neuen Extrems (ET)
RTH0 = (9, 30)
STALL_S = 60                           # Absorptionsfenster ab dem neuen Extrem
STALL_TICKS = 2                        # Extrem steigt im Fenster hoechstens 2 Ticks (sonst Ausbruch, ungueltig)
NEAR_TICKS = 2                         # beschreibend: Kaufvolumen "am Hoch" = Preis >= Hoch - 2 Ticks im Fenster
TRIG_S = 120                           # Uebernahme binnen 120 s nach dem Absorptionsfenster
TRIG_TICKS = 4                         # Preis >= 4 Ticks unter dem Fensterhoch ...
INVALID_TICKS = 2                      # ... bevor das Hoch um > 2 Ticks ueberschritten wird
PROBE_SEP = 2                          # neuer Versuch erst bei Extrem > letzter Versuch + 2 Ticks
STOP_TICKS = 4                         # NQ-Stop 4 Ticks hinter dem NQ-Tagesextrem (bis zur Entscheidung)
DIST_MAX = 100                         # NQ-Stopabstand 4..100 Ticks (25 Punkte, wie Gruenauers groesste Stopps)
MAIN_EX = "R2"                         # Ziel 2R, hoechstens 30 min (study14)
EXITS = ("R2", "R1", "T5", "T60")      # R1/T5/T60 nur beschreibend
GATE = {"n_min": 100, "t_min": 2.0}    # DEV-Gate (siehe gate())
TEST_T_MIN = 1.65

s14.EXITS.setdefault("T60", ("T", None, 3600))


def cost() -> tuple[float, float]:
    """Tickwert MNQ aus config/instruments, Gebuehr je Seite aus der Lucid-Konfiguration (0,50 USD, Nutzerentscheidung)."""
    with open(os.path.join(REPO, "config", "instruments", "mnq.example.json"), encoding="utf-8") as f:
        tv = float(json.load(f)["tickValue"])
    with open(os.path.join(REPO, "config", "propfirms", "lucidflex-21d.json"), encoding="utf-8") as f:
        fee = float(json.load(f)["feePerSideUsd"])
    return tv, fee


# ------------------------------------------------------------------------------------------- Bausteine (rein, getestet)
def fade_highs(q: np.ndarray, t: np.ndarray, sg: np.ndarray, v: np.ndarray, i_rth: int, i_w0: int, i_w1: int,
               level: int) -> list[dict]:
    """Versuche an neuen Tageshochs ueber level (fuer Tiefs mit q = -Preis, sg = -Seite aufrufen).
    Je Versuch i (neues RTH-Hoch H = q[i] > level, Zeit in [w0, w1), > 2 Ticks ueber dem letzten Versuch):
      Absorption: kein Trade ab i ueber H + 2 (sonst Ausbruch -> ungueltig, auch spaeter bis zur Uebernahme).
      Uebernahme: erster Trade k in [t_i + 60 s, t_i + 180 s) mit q[k] <= Fensterhoch - 4 und Delta(i..k) < 0.
    -> Entscheidung am Trade k (nur Daten bis k). vb = Kaufvolumen am Hoch im Fenster (nur beschreibend)."""
    out = []
    n = len(q)
    if i_rth >= n or i_w0 >= i_w1:
        return out
    run = np.maximum.accumulate(q[i_rth:])                       # laufendes Hoch inkl. Trade
    sd = sg.astype(np.int64) * v.astype(np.int64)
    last_h = None
    for i in range(max(i_w0, i_rth + 1), min(i_w1, n)):
        H = int(q[i])
        if H <= level or H <= int(run[i - 1 - i_rth]):
            continue
        if last_h is not None and H <= last_h + PROBE_SEP:
            continue
        last_h = H
        ti = int(t[i])
        j60 = int(np.searchsorted(t, ti + STALL_S * NS, "left"))
        j180 = int(np.searchsorted(t, ti + (STALL_S + TRIG_S) * NS, "left"))
        seg = q[i:j180]
        brk = np.flatnonzero(seg > H + INVALID_TICKS)
        k_inv = i + int(brk[0]) if len(brk) else n
        if k_inv < j60:                                          # Ausbruch im Absorptionsfenster
            continue
        hmax = int(q[i:j60].max())
        cd = np.cumsum(sd[i:j180])
        cond = np.zeros(len(seg), bool)
        cond[j60 - i:] = (seg[j60 - i:] <= hmax - TRIG_TICKS) & (cd[j60 - i:] < 0)
        hit = np.flatnonzero(cond)
        if not len(hit):
            continue
        k = i + int(hit[0])
        if k >= k_inv:
            continue
        vb = float(v[i:j60][(sg[i:j60] > 0) & (q[i:j60] >= H - NEAR_TICKS)].sum())
        out.append({"i": i, "k": k, "t": int(t[k]), "H": H, "hmax": hmax, "vb": vb, "cd": int(cd[k - i]),
                    "sec": round((int(t[k]) - ti) / NS, 1)})
    return out


def day_setups(E, day: str, pd: dict | None) -> list[dict]:
    """Setups eines Tages aus ES-Ticks: Short-Fade am Hoch ueber Vortageshoch, Long-Fade am Tief unter Vortagestief."""
    if pd is None or E.n == 0:
        return []
    i_rth = int(np.searchsorted(E.t, b6.et_ns(day, *RTH0), "left"))
    i_w0 = int(np.searchsorted(E.t, b6.et_ns(day, *WIN[0]), "left"))
    i_w1 = int(np.searchsorted(E.t, b6.et_ns(day, *WIN[1]), "left"))
    p = E.p.astype(np.int64); s = E.s.astype(np.int64)
    out = []
    for side, q, sg, lvl in ((-1, p, s, int(pd["hi"])), (1, -p, -s, -int(pd["lo"]))):
        for r in fade_highs(q, E.t, sg, E.v, i_rth, i_w0, i_w1, lvl):
            r["side"] = side
            r["H"], r["hmax"] = -side * r["H"], -side * r["hmax"]      # zurueck in ES-Preise
            out.append(r)
    return sorted(out, key=lambda r: (r["t"], r["side"]))


def nq_cands(Tn, day: str, setups: list[dict], ex: str) -> list[dict]:
    """MNQ-Kandidaten: Entscheidung am letzten NQ-Trade bis zur ES-Entscheidung, Stop 4 Ticks hinter dem NQ-Tagesextrem.
    Jeder Kandidat traegt den Index seines Setups (j) fuer die beschreibende Zuordnung."""
    i_rth = int(np.searchsorted(Tn.t, b6.et_ns(day, *RTH0), "left"))
    out = []
    for j, r in enumerate(setups):
        k = Tn.before(r["t"] + 1)
        if k < i_rth:
            continue
        seg = Tn.p[i_rth:k + 1]
        ext = int(seg.max()) if r["side"] < 0 else int(seg.min())
        c = s14.cand(k, r["side"], ex, stop_px=ext, stop_ticks=STOP_TICKS, ref=Tn.p[k])
        if c is not None:
            c["j"] = j
            out.append(c)
    return sorted(out, key=lambda c: c["i"])


def net_r(tr: dict, tv: float) -> float:
    return float(tr["net"]) / (max(1, int(tr["dist"])) * tv)


# ------------------------------------------------------------------------------------------- Lauf
def _verify_lock() -> None:
    import research_register as rr
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 34 nicht eingefroren oder geaendert: {v}")


def load_json(p: str):
    if not os.path.exists(p):
        return None
    with open(p, encoding="utf-8") as f:
        return json.load(f)


def _guard_period(period: str) -> None:
    import research_register as rr
    _verify_lock()
    if period == "DEV":
        rr.check_use(DEV[0], DEV[1], "development")
    else:
        g = load_json(os.path.join(OUT, "gate.json"))
        if not (g and g.get("passed") is True):
            raise rr.RegisterViolation("TEST nur nach bestandenem DEV-Gate (gate.json fehlt oder nicht bestanden) - fail closed")
        for a, z, purpose in TEST:
            rr.check_use(a, z, purpose)


def common_days(period: str) -> list[str]:
    a, z = PERIODS[period]
    return xm.common_days(SIG, TRD, a, z)


def chunk_days(k: int, n: int, days: list[str]) -> tuple[list[str], list[str]]:
    """Teil k von n; Vorlauf = 1 Vortag (fuer das Vortagesextrem)."""
    sz = math.ceil(len(days) / n); mine = days[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = days.index(mine[0])
    return days[max(0, j - 1):j], mine


def rth_hilo(T, day: str) -> dict | None:
    a = int(np.searchsorted(T.t, b6.et_ns(day, 9, 30), "left")); e = int(np.searchsorted(T.t, b6.et_ns(day, 16, 0), "right"))
    if e - a < 100:
        return None
    return {"day": day, "hi": int(T.p[a:e].max()), "lo": int(T.p[a:e].min())}


def prev_levels(prev: dict | None, day: str) -> dict | None:
    """Vortageshoch/-tief nur, wenn es laut Kalender der vorherige Handelstag im selben ES-Kontrakt ist (fail closed)."""
    import rollguard
    import study7 as s7
    if prev is None or prev["day"] != s7.prev_trading_day(day):
        return None
    return prev if rollguard.same_contract(SIG, prev["day"], day) else None


def day_trades(Tn, day: str, su: list[dict], tv: float, fee: float) -> dict:
    """Je Ausstieg: alle Kandidaten des Tages nacheinander (hoechstens eine Position, study14.execute)."""
    flat = b6.flat_ns(day)
    res = {}
    for ex in EXITS:
        cs = nq_cands(Tn, day, su, ex)
        trs = s14.execute(Tn, cs, 1, tv, fee, flat, "S34") if cs else []
        jmap = {c["i"]: c["j"] for c in cs}
        for x in trs:
            x["netR"] = net_r(x, tv)
            r = su[jmap[x["i"]]]
            x.update({"vb": r["vb"], "esH": r["H"], "esSec": r["sec"], "esCd": r["cd"]})
        res[ex] = trs
    return res


def process(g, warm: list[str], days: list[str], outdir: str, tag: str, period: str) -> None:
    tv, fee = cost()
    a, z = PERIODS[period]
    prev = None
    for n, day in enumerate(warm + days):
        if not (a <= day <= z):
            raise RuntimeError(f"Tag {day} ausserhalb {period} {a}..{z} - Abbruch (fail closed)")
        trade = n >= len(warm)
        pth = os.path.join(outdir, f"{day}.pkl")
        g.check(); t0 = time.time()
        E = xm.load_ticks(g, SIG, day)
        if trade and not os.path.exists(pth):
            pd = prev_levels(prev, day)
            su = day_setups(E, day, pd)
            res = {"day": day, "period": period, "pd": pd, "setups": su, "trades": {}}
            if su:
                Tn = xm.load_ticks(g, TRD, day)
                res["trades"] = day_trades(Tn, day, su, tv, fee)
                del Tn
            with open(pth + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(pth + ".tmp", pth)
        prev = rth_hilo(E, day)
        del E
        if n % 10 == 0:
            print(f"[{tag}] {day} {n + 1}/{len(warm) + len(days)} {time.time() - t0:.2f}s", flush=True)


def cmd_run(a) -> int:
    import resource_guard as rgd
    s14.DIST_MAX = DIST_MAX                         # nur in diesem Prozess (Stop bis 25 NQ-Punkte), Protokoll Abschnitt 5
    _guard_period(a.period)
    days = common_days(a.period)
    outdir = os.path.join(OUT, a.period.lower()); os.makedirs(outdir, exist_ok=True)
    for ch in a.chunk:
        warm, mine = chunk_days(ch, CHUNKS, days)
        with rgd.ResearchGuard(f"study34-{a.period.lower()}-{ch}", f"GENESIS Studie 34 {a.period} Teil {ch + 1}/{CHUNKS}") as g:
            process(g, warm, mine, outdir, f"{a.period}{ch}", a.period)
    return 0


def cmd_count(a) -> int:
    """Nur Ereignisse zaehlen (DEV, ohne Trades/Ergebnisse) - Machbarkeit vor dem Einfrieren."""
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(a.start, a.end, "development")
    days = xm.common_days(SIG, TRD, a.start, a.end)
    prev = None; rows = []
    with rgd.ResearchGuard("study34-count", "GENESIS Studie 34 Ereigniszaehlung (DEV)") as g:
        for day in days:
            g.check()
            E = xm.load_ticks(g, SIG, day)
            pd = prev_levels(prev, day)
            h = day_setups(E, day, pd)
            rows.append({"day": day, "pd": pd is not None, "H": len(h), "Hshort": sum(r["side"] < 0 for r in h)})
            prev = rth_hilo(E, day); del E
    ok = [r for r in rows if r["pd"]]
    print(json.dumps({"days": len(rows), "withLevels": len(ok), "H_per_day": round(float(np.mean([r["H"] for r in ok])), 3) if ok else None,
                      "days_with_setup": sum(1 for r in ok if r["H"]),
                      "H_short_share": round(sum(r["Hshort"] for r in ok) / max(1, sum(r["H"] for r in ok)), 3)}))
    return 0


# ------------------------------------------------------------------------------------------- Auswertung
def load_trades(period: str, ex: str = MAIN_EX) -> list[dict]:
    d = os.path.join(OUT, period.lower())
    out = []
    if not os.path.isdir(d):
        return out
    for fn in sorted(os.listdir(d)):
        if fn.endswith(".pkl"):
            with open(os.path.join(d, fn), "rb") as f:
                r = pickle.load(f)
            for x in r["trades"].get(ex, []):
                out.append(dict(x, day=r["day"]))
    return out


def stats(trs: list[dict]) -> dict:
    """Je Trade Netto-R; Tages-t: Summe Netto-R je Kalendertag (Tage mit Trade), t = Mittel / (sd / sqrt(n_Tage))."""
    if not trs:
        return {"n": 0}
    R = np.array([x["netR"] for x in trs]); net = np.array([x["net"] for x in trs])
    by = {}
    for x in trs:
        by[x["day"]] = by.get(x["day"], 0.0) + x["netR"]
    ds = np.array(list(by.values()))
    t = float(ds.mean() / (ds.std(ddof=1) / math.sqrt(len(ds)))) if len(ds) > 2 and ds.std(ddof=1) > 0 else float("nan")
    gw, gl = net[net > 0].sum(), -net[net < 0].sum()
    return {"n": int(len(R)), "days": len(ds), "meanNetR": round(float(R.mean()), 4),
            "sdNetR": round(float(R.std(ddof=1)), 4) if len(R) > 1 else 0.0,
            "tDay": round(t, 3) if t == t else None, "netUsd": round(float(net.sum()), 2),
            "pf": round(float(gw / gl), 3) if gl > 0 else None, "win": round(float((net > 0).mean()), 3),
            "meanDayNetR": round(float(ds.mean()), 4)}


def gate(trs: list[dict]) -> dict:
    """DEV-Gate H34 (alle muessen gelten): n >= 100; mittleres Netto-R > 0 in DEV-A UND DEV-B; Tages-t (DEV gesamt) >= 2,0."""
    A = [x for x in trs if DEV_A[0] <= x["day"] <= DEV_A[1]]; B = [x for x in trs if DEV_B[0] <= x["day"] <= DEV_B[1]]
    sa, sb, s = stats(A), stats(B), stats(trs)
    c = {"n": s["n"] >= GATE["n_min"], "devA_pos": sa.get("meanNetR", -1) > 0, "devB_pos": sb.get("meanNetR", -1) > 0,
         "t": (s.get("tDay") or -99) >= GATE["t_min"]}
    return {"all": s, "devA": sa, "devB": sb, "criteria": c, "passed": all(c.values())}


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
    res = gate(load_trades("DEV"))
    res["utc"] = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())
    with open(os.path.join(OUT, "gate.json"), "w", encoding="utf-8") as f:
        json.dump(res, f, indent=1)
    rr.log_experiment(STRATEGY, f"H34|{MAIN_EX}", {"window": "09:35-10:30", "stall": [STALL_S, STALL_TICKS],
                      "trigger": [TRIG_S, TRIG_TICKS], "stop": STOP_TICKS, "distMax": DIST_MAX, "fee": cost()[1], "slip": 1},
                      DEV[0], DEV[1], "development",
                      {"passed": res["passed"], "n": res["all"]["n"], "meanNetR": res["all"].get("meanNetR"), "tDay": res["all"].get("tDay")})
    print(json.dumps(res, indent=1))
    return 0


def _splits(trs: list[dict], vb_edges) -> dict:
    e = {"all": stats(trs), "short": stats([x for x in trs if x["side"] < 0]), "long": stats([x for x in trs if x["side"] > 0])}
    for y in sorted({x["day"][:4] for x in trs}):
        e[y] = stats([x for x in trs if x["day"][:4] == y])
    if vb_edges:
        lo, hi = vb_edges
        e["vbLow"] = stats([x for x in trs if x["vb"] < lo]); e["vbMid"] = stats([x for x in trs if lo <= x["vb"] < hi])
        e["vbHigh"] = stats([x for x in trs if x["vb"] >= hi])
    return e


def cmd_report(a) -> int:
    dev_main = load_trades("DEV")
    va = np.array([x["vb"] for x in dev_main if DEV_A[0] <= x["day"] <= DEV_A[1]])
    vb_edges = (float(np.quantile(va, 1 / 3)), float(np.quantile(va, 2 / 3))) if len(va) >= 30 else None
    rep = {"vbEdgesDevA": vb_edges}
    for period in ("DEV", "TEST"):
        if not os.path.isdir(os.path.join(OUT, period.lower())):
            continue
        rep[period] = {ex: _splits(load_trades(period, ex), vb_edges) for ex in EXITS}
        if period == "DEV":
            for half, (h0, h1) in (("DEV-A", DEV_A), ("DEV-B", DEV_B)):
                rep[period][f"{MAIN_EX}|{half}"] = stats([x for x in load_trades(period) if h0 <= x["day"] <= h1])
    tst = rep.get("TEST", {}).get(MAIN_EX, {}).get("all")
    if tst and tst.get("n"):
        rep["testVerdict"] = {"passed": tst["meanNetR"] > 0 and (tst.get("tDay") or -99) >= TEST_T_MIN,
                              "criterion": f"meanNetR > 0 und tDay >= {TEST_T_MIN}"}
        mark = os.path.join(OUT, "test_logged.json")
        if not os.path.exists(mark):
            import research_register as rr
            for a0, z0, purpose in TEST:
                y = rep["TEST"][MAIN_EX].get(a0[:4], {"n": 0})
                rr.log_experiment(STRATEGY, f"H34|{MAIN_EX}", {"test": "einmalig nach DEV-Gate"}, a0, z0, purpose,
                                  {"n": y.get("n"), "meanNetR": y.get("meanNetR"), "tDay": y.get("tDay"),
                                   "verdictPooled": rep["testVerdict"]["passed"]})
            with open(mark, "w", encoding="utf-8") as f:
                json.dump({"utc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())}, f)
    with open(os.path.join(OUT, "study34_report.json"), "w", encoding="utf-8") as f:
        json.dump(rep, f, indent=1)
    print(json.dumps({p: rep[p][MAIN_EX]["all"] for p in ("DEV", "TEST") if p in rep}, indent=1))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="study34")
    sp = ap.add_subparsers(dest="cmd", required=True)
    r = sp.add_parser("run"); r.add_argument("--period", choices=("DEV", "TEST"), required=True)
    r.add_argument("--chunk", type=int, nargs="+", required=True)
    c = sp.add_parser("count"); c.add_argument("--start", required=True); c.add_argument("--end", required=True)
    sp.add_parser("gate"); sp.add_parser("report")
    a = ap.parse_args(argv)
    return {"run": cmd_run, "count": cmd_count, "gate": cmd_gate, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
