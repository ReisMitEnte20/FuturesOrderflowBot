"""GENESIS Studie 28 - Bestaetigung EINER Studie-26-Regel auf 2019/2020 (fuer die Studie-26-Bausteine bisher unbenutzt).

Herkunft (ehrlich): Studie 26 (STUDY26-v1) ist in der DEV-A-Auswahl durchgefallen, Studie 27 auf DEV-B. Beim Trade-Export fuer das
Dashboard (nach beiden Ergebnissen) zeigte die S26-Konfiguration ANY|TREND|0.4|POS|T60 auf DEV-B 57 Trades, PF 1,81, +715,84 USD
(S1G), auf DEV-A aber nur 114 Trades, PF 1,03, +47,68 USD. Die Regel wurde also NACH Ansicht von DEV-B herausgegriffen; auf DEV
darf sie deshalb nicht mehr bestaetigt werden.

Test: dieselbe Regel unveraendert (Code und Parameter aus study26, eingefroren) auf den Registerbloecken Y2019 (2019-05-06..
2019-12-31, Zweck robustness) und Y2020 (2020, Zweck stress). Diese Tage wurden mit den Studie-26-Bausteinen nie gerechnet; andere
Studien (22B, 23, 25) haben sie fuer Robustheit genutzt. Eine einzige Hypothese, keine Auswahl, kein Grid.
Nur beschreibend (ohne Entscheidung): ANY|TREND|0.4|POS|R2.

Gate (alle erfuellt), Hauptregel auf 2019-05-06..2020-12-31: trades >= 50; PF(S1G) >= 1,10; Erwartung(S1G) > 0; Netto S1 > 0
(Stress ohne Gutschrift); Zufallsrichtung p < 0,10; Timing-Placebo p < 0,10 (kausal); Block-Bootstrap p <= 0,20; kein negatives
Jahr (S1G); Beta-Ueberschuss > 0 mit p < 0,10; Short nicht signifikant negativ.
Bestanden -> nur dann Antrag an den Nutzer, VAL (2. Halbjahr 2024) einmal zu oeffnen. Durchgefallen -> Regel verworfen.

Vor dem Lauf (fail closed): Gleichheitspruefung auf den ersten DEV-Tagen, gerechnet wie Studie-26-Teil 1 (ohne Vorlauf). Die
S1-Trades beider Regeln muessen exakt den gespeicherten S26-Trades entsprechen.
"""
from __future__ import annotations

import argparse
import json
import math
import os
import pickle
import sys
from collections import defaultdict

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study14 as s14  # noqa: E402
import study15 as s15  # noqa: E402
import study26 as s26  # noqa: E402
import xmarket as xm  # noqa: E402

Y2019 = ("2019-05-06", "2019-12-31")
Y2020 = ("2020-01-01", "2020-12-31")
BLOCK = (Y2019[0], Y2020[1])
YEARS = ("2019", "2020")
PRIMARY = "S26|ANY|TREND|0.4|POS|T60"
SECONDARY = "S26|ANY|TREND|0.4|POS|R2"
CIDS = (PRIMARY, SECONDARY)
MIN_TRADES = 50
CHECK_DAYS = 8
MIN_NS = 60 * 1_000_000_000
OUT = os.environ.get("FOB_STUDY28_OUT", "A:/FOB-Data/_state/research/study28")
LOCK_NAME = "STUDY28_PROTOKOLL.lock.json"
STRATEGY = "STUDY28/ANY-TREND-T60"


# --------------------------------------------------------------------------------------------- reine Hilfen
def block_days() -> list[str]:
    """Vollstaendige MNQ-Tage im Block (gleiche Tagesregel wie die Robustheitsbloecke von Studie 25)."""
    return xm.good_days("MNQ", BLOCK[0], BLOCK[1])


def chunk_days(k: int, n: int, days: list[str], warm: int = s14.WARM) -> tuple[list[str], list[str]]:
    """Teil k von n wie study14._chunk_days: Vorlauf = bis zu `warm` Blocktage davor (Teil 0 ohne Vorlauf, wie Studie 26)."""
    if not days:
        return [], []
    sz = math.ceil(len(days) / n); mine = days[k * sz:(k + 1) * sz]
    if not mine:
        return [], []
    j = days.index(mine[0])
    return days[max(0, j - warm):j], mine


def same_trades(a: list[dict], b: list[dict]) -> bool:
    key = lambda t: (int(t["i"]), int(t["side"]), int(t["entry_ts"]), int(t["exit_ts"]), round(float(t["net"]), 4), t["reason"])
    return [key(t) for t in a] == [key(t) for t in b]


def gate(s1g: dict, s1: dict, ctrl: dict, by_year: dict, beta: dict, sym: dict, pboot: float) -> dict:
    """Vorab festgelegtes Gate der Hauptregel (siehe Modultext)."""
    neg = sum(1 for y in by_year.values() if y.get("trades", 0) and (y.get("net") or 0) < 0)
    nan = lambda x: x is None or (isinstance(x, float) and math.isnan(x))
    return {"trades>=50": s1g.get("trades", 0) >= MIN_TRADES,
            "pf(S1G)>=1.10": (s1g.get("pf") or 0) >= 1.10,
            "expectancy(S1G)>0": (s1g.get("expectancy") or 0) > 0,
            "netS1>0(Stress)": (s1.get("net") or 0) > 0,
            "pDir<0.10": not nan(ctrl.get("pDir")) and ctrl["pDir"] < 0.10,
            "pTime<0.10(kausal)": not nan(ctrl.get("pTime")) and ctrl["pTime"] < 0.10,
            "pBoot<=0.20": not nan(pboot) and pboot <= 0.20,
            "kill:keinNegJahr": neg == 0,
            "beta:excess>0&p<0.10": (beta.get("excessNet") or 0) > 0 and not nan(beta.get("pBoot")) and beta["pBoot"] < 0.10,
            "symmetry:shortNotSigNeg": nan(sym.get("pShortNegative")) or not (sym["shortNet"] < 0 and sym["pShortNegative"] < 0.10)}


def day_result(T, B, events, setups, tv: float, fee: float, controls: bool = True) -> dict:
    """Ein Tag: Kandidaten wie Studie 26, Ausfuehrung S1/S2 (fastexec, Markt +100 ms), Kontrollen fuer die Hauptregel."""
    flat = b6.flat_ns(T.day); C = s26.all_candidates(T, T.day, B, setups); s0 = bars1m.session_start_ns(T.day)
    res = {"day": T.day, "nEvents": len(events), "n": {c: len(C.get(c, [])) for c in CIDS}, "S1": {}, "S2": {}, "CTRL": {},
           "grid": s12.session_grid(T, s0, flat), "s0": int(s0)}
    for cid in CIDS:
        v = C.get(cid, [])
        res["S1"][cid] = s14.execute(T, v, 1, tv, fee, flat, "S26")
        res["S2"][cid] = s14.execute(T, v, 2, tv, fee, flat, "S26")
    if controls:
        res["CTRL"][PRIMARY] = s14.controls(T, PRIMARY, res["S1"][PRIMARY], tv, fee, flat)
    return res


# --------------------------------------------------------------------------------------------- Laeufe
def _guard_ok(dev_check: bool = False):
    import research_register as rr
    if dev_check:
        rr.check_use(s26.DEV[0], s26.DEV[1], "development")
    else:
        rr.check_use(Y2019[0], Y2019[1], "robustness"); rr.check_use(Y2020[0], Y2020[1], "stress")
    for nm in (LOCK_NAME, s26.LOCK_NAME, s14.LOCK_NAME, s15.LOCK_NAME, s26.s25.LOCK_NAME):
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"nicht eingefroren oder geaendert ({nm}): {v}")


def cmd_check(a) -> int:
    """Gleichheit zu Studie 26 auf den ersten DEV-Tagen (Teil 1 ohne Vorlauf). Nur S1-Trades der beiden Regeln."""
    import resource_guard as rgd
    _guard_ok(dev_check=True)
    tv, fee = b6._cost()
    days = b6.cache_days(*s26.DEV)[:CHECK_DAYS]
    st = s26.DayState(); bad, ntr = [], 0
    with rgd.ResearchGuard("study28-check", "GENESIS Studie 28 Gleichheitspruefung") as g:
        for day in days:
            g.check()
            T = s14._load_ticks(g, day)
            B, events, setups = s26.process_day(T, day, st)
            got = day_result(T, B, events, setups, tv, fee, controls=False)
            with open(os.path.join(s26.OUT, "days", f"{day}.pkl"), "rb") as fh:
                d26 = pickle.load(fh)
            for cid in CIDS:
                exp = d26["S1"].get(cid, []); ntr += len(exp)
                if not same_trades(got["S1"][cid], exp):
                    bad.append([day, cid, len(got["S1"][cid]), len(exp)])
            st.advance(T, day, B)
            del T, B
    out = {"days": days, "tradesCompared": ntr, "mismatch": bad, "ok": (not bad) and ntr > 0}
    with open(os.path.join(a.out, "check.json"), "w", encoding="utf-8") as fh:
        json.dump(out, fh, indent=1)
    print("CHECK", json.dumps(out), flush=True)
    return 0 if out["ok"] else 2


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    chk = os.path.join(a.out, "check.json")
    if not os.path.exists(chk):
        raise SystemExit("Gleichheitspruefung fehlt (zuerst: check) - fail closed")
    with open(chk, encoding="utf-8") as fh:
        if not json.load(fh).get("ok"):
            raise SystemExit("Gleichheitspruefung fehlgeschlagen - fail closed")
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    tv, fee = b6._cost()
    warm, days = chunk_days(a.chunk, a.chunks, block_days())

    def fn(T, B, events, setups):
        return day_result(T, B, events, setups, tv, fee)
    with rgd.ResearchGuard(f"study28-{a.chunk}", f"GENESIS Studie 28 Teil {a.chunk + 1}/{a.chunks}") as g:
        s26._process(g, warm, days, out, fn, f"s28run{a.chunk}")
    print("RUN_DONE", flush=True)
    return 0


def _rule_metrics(days: list[dict], cid: str, tv: float) -> dict:
    recs = [(d["day"], t) for d in days for t in d["S1"][cid]]
    return {"S1G": b6.metrics(s26.g26([t for _, t in recs], tv)), "S1": b6.metrics([t for _, t in recs]),
            "S2": b6.metrics([t for d in days for t in d["S2"][cid]]),
            "byYear": {y: b6.metrics(s26.g26([t for dd, t in recs if dd[:4] == y], tv)) for y in YEARS},
            "bySide": {s: b6.metrics(s26.g26([t for _, t in recs if t["side"] == sv], tv)) for s, sv in (("long", 1), ("short", -1))},
            "exitReasons": {k: sum(1 for _, t in recs if t["reason"] == k) for k in sorted({t["reason"] for _, t in recs})}}


def cmd_report(a) -> int:
    import pulse_p1 as p1
    import research_register as rr
    import study7 as s7
    tv, fee = b6._cost(); cr = s26.credit(tv)
    days = s14._load(a.out, "days")
    want = block_days(); have = {d["day"] for d in days}
    missing = [d for d in want if d not in have]
    if missing:
        raise SystemExit(f"{len(missing)} Blocktage fehlen (z. B. {missing[:3]}) - kein Bericht")
    days = [d for d in days if d["day"] in set(want)]
    rules = {cid: _rule_metrics(days, cid, tv) for cid in CIDS}
    r = rules[PRIMARY]; cid = PRIMARY
    recs = [(d["day"], t) for d in days for t in d["S1"][cid]]
    dn = np.array([sum(t["net"] + cr for t in d["S1"][cid]) for d in days], dtype=float)
    real = r["S1"].get("net", 0.0); cd, ct = defaultdict(float), defaultdict(float)
    for d in days:
        for s_, v in d["CTRL"][cid]["dir"].items():
            cd[s_] += v
        for s_, v in d["CTRL"][cid]["time"].items():
            ct[s_] += v
    ctrl = {"pDir": round(float(np.mean([v >= real for v in cd.values()])), 4) if cd else float("nan"),
            "pTime": round(float(np.mean([v >= real for v in ct.values()])), 4) if ct else float("nan"),
            "dirMeanNet": round(float(np.mean(list(cd.values()))), 2) if cd else None,
            "timeMeanNet": round(float(np.mean(list(ct.values()))), 2) if ct else None, "basis": "S1"}
    grids = np.vstack([d["grid"] for d in days])
    ex_day = np.zeros(len(days)); ex_tot = 0.0; nb = 0
    for i, d in enumerate(days):
        for t in d["S1"][cid]:
            tm = int((t["T"] - d["s0"]) // MIN_NS); xm_ = int(math.ceil((t["exit_ts"] - d["s0"]) / MIN_NS))
            bl = s12.baseline(grids, tm, max(xm_, tm + 1), 1, tv, fee)
            if not math.isnan(bl):
                ex_day[i] += t["net"] - bl; ex_tot += t["net"] - bl; nb += 1
    beta = {"excessNet": round(ex_tot, 2), "trades": nb, "pBoot": round(float(p1.block_boot_p(ex_day)), 4) if nb else float("nan"),
            "basis": "S1"}
    sh = np.array([t["net"] + cr for _, t in recs if t["side"] < 0])
    sym = {"shortTrades": int(len(sh)), "shortNet": round(float(sh.sum()), 2), "pShortNegative": round(s7.side_negative_p(sh), 4)}
    pboot = float(p1.block_boot_p(dn)) if r["S1"].get("trades", 0) else float("nan")
    g = gate(r["S1G"], r["S1"], ctrl, r["byYear"], beta, sym, pboot)
    log = rr._read_log(rr.LOG)
    n_logged = len({(x["strategy"], x["configId"]) for x in log if not x["strategy"].startswith("STUDY28/")})
    sd = dn.std(ddof=1) if len(dn) > 1 else 0
    srs = float(dn.mean() / sd) if sd > 0 else float("nan")
    r.update({"control": ctrl, "beta": beta, "symmetry": sym, "pBoot": round(pboot, 4) if not math.isnan(pboot) else None,
              "dayMetrics": p1.day_metrics(dn) if len(dn) else {}, "daySharpe": round(srs, 4) if not math.isnan(srs) else None,
              "gate": g, "pass": all(g.values())})
    rep = {"study": "GENESIS Studie 28 (Bestaetigung S26 ANY|TREND|0.4|POS|T60 auf 2019/2020)",
           "protocol": "docs/genesis/STUDY28_PROTOKOLL.md", "block": BLOCK, "days": len(days),
           "check": json.load(open(os.path.join(a.out, "check.json"), encoding="utf-8")),
           "primary": PRIMARY, "secondaryDescriptive": SECONDARY, "rules": rules,
           "multipleTesting": {"hypotheses": 1, "loggedBefore": n_logged, "NKnown": n_logged + 1, "NConservative": n_logged + 31},
           "pass": r["pass"]}
    with open(os.path.join(a.out, "study28_report.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"pass": r["pass"], "S1G": r["S1G"], "gate": g}, indent=1, default=float))
    if a.log:
        prm = {"protocol": "STUDY28_PROTOKOLL.md", "engine": "fastexec tickgenau, Markt, Latenz 100 ms", "rule": PRIMARY,
               "setups": "Studie 26 (STUDY26-v1), unveraendert", "cost": "S1G primaer, S1 Stress"}
        recs_log = []
        for y, (a0, a1), purpose in (("2019", Y2019, "robustness"), ("2020", Y2020, "stress")):
            ym = r["byYear"][y]
            recs_log.append((STRATEGY, PRIMARY, prm, a0, a1, purpose,
                             {"trades": ym.get("trades", 0), "net": ym.get("net"), "pf": ym.get("pf"), "blockPass": r["pass"],
                              "pass": r["pass"], "pDir": ctrl["pDir"], "pTime": ctrl["pTime"]}))
        n = s12._locked_append(recs_log)
        print(f"log: {n} -> {n + len(recs_log)}")
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description="GENESIS Studie 28")
    ap.add_argument("cmd", choices=["check", "run", "report"])
    ap.add_argument("--chunk", type=int, default=0)
    ap.add_argument("--chunks", type=int, default=1)
    ap.add_argument("--out", default=OUT)
    ap.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    os.makedirs(a.out, exist_ok=True)
    return {"check": cmd_check, "run": cmd_run, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
