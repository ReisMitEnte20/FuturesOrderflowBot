"""GENESIS Studie 31 - Kontext-Score aus dem Atlas (Studie 30), Gegenprobe auf Y2019/Y2020 (fuer S30 ungelesen).

Eingefroren VOR dem Ergebnis von Studie 30: Die Auswahl der Merkmale ist eine feste Rechenregel auf dem S30-Bericht
(derive_spec), es gibt danach keine Handwahl.

Ableitung (derive_spec):
  1. Kandidat = Merkmal mit gleicher Richtung der Spanne (oberste minus unterste Klasse, mittleres R) in DEV-A und DEV-B fuer
     beide Ausstiege (S30-Markierung) UND gleichen Extremklassen in beiden Haelften UND min(Vorzeichen x t) >= 1,0 ueber
     alle vier Kombinationen (Haelfte x Ausstieg).
  2. Je Gruppe verwandter Merkmale (GROUPS) bleibt nur das staerkste (groesstes min t).
  3. Guenstige Klasse = die Extremklasse mit dem hoeheren mittleren R (Vorzeichen der Spanne).
  4. Score = Zahl der getroffenen guenstigen Klassen (gleiche Gewichte); Mindestscore = aufgerundet K/2 (Mehrheit).
     K = 0 -> keine Regel, kein Lauf.
  Klassen wie in S30 (Terzilgrenzen aus DEV-A, kategoriale Werte als Text). Abweichung, vorab festgelegt: bei room, room_R,
  room_mid_R, room_strong_R, vwap_front_R gilt Unendlich (kein Level bzw. VWAP nicht vor dem Einstieg) als Klasse T3
  (in S30 fiel Unendlich in NA).

Handel auf Y2019 (robustness) und Y2020 (stress), 418 vollstaendige MNQ-Tage, Teile/Vorlauf exakt wie Studie 28:
  Setups Studie 26 (0.4|POS, VPOC-Meidung, Stopabstand 4..60), Score >= Mindestscore -> Kandidat; Hauptausstieg T60, R2 nur
  beschreibend; study14.execute (Markt +100 ms, max. 15 Trades/Tag, keine Ueberlappung), S1/S2, Kosten aus config/.
  Gate = study28.gate (gleiche 10 Kriterien wie Studie 28). Kontrollen: Zufallsrichtung, Timing-Placebo (study14.controls).
Gleichheitspruefungen: (a) vor dem Lauf auf den ersten 8 DEV-Tagen: S31-Merkmale und -Ergebnisse == gespeicherte S30-Zeilen;
(b) JEDER Blocktag: S28-Hauptregel neu gerechnet == gespeicherte S28-Trades (gleicher Code, gleicher Zustand).
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import os
import pickle
import sys
import time
from collections import defaultdict, deque

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402
import study14 as s14  # noqa: E402
import study25 as s25  # noqa: E402
import study26 as s26  # noqa: E402
import study28 as s28  # noqa: E402
import study30 as s30  # noqa: E402
import xmarket as xm  # noqa: E402

MIN_NS = b6.MIN_NS
OUT = os.environ.get("FOB_STUDY31_OUT", "A:/FOB-Data/_state/research/study31")
S30_OUT = os.environ.get("FOB_STUDY30_OUT", "A:/FOB-Data/_state/research/study30")
S28_DAYS = os.path.join(os.environ.get("FOB_STUDY28_OUT", "A:/FOB-Data/_state/research/study28"), "days")
LOCK_NAME = "STUDY31_PROTOKOLL.lock.json"
STRATEGY = "STUDY31/KONTEXT-SCORE"
PRIMARY, SECONDARY = "S31|SCORE|T60", "S31|SCORE|R2"
CIDS = (PRIMARY, SECONDARY)
EX_OF = {PRIMARY: "T60", SECONDARY: "R2"}
CHUNKS = 4
CHECK_DAYS = 8
T_MIN = 1.0
INF_TOP = {"room", "room_R", "room_mid_R", "room_strong_R", "vwap_front_R"}
GROUPS = (("ext", "ext_R"), ("t_wait", "nbars"), ("room", "room_R", "room_mid_R", "room_strong_R", "vwap_front_R"),
          ("stack_w", "stack_n", "n_src"), ("cvol_rel",), ("dmin_rel", "flip_rel"), ("trend", "share_al"), ("st5_al",), ("er60",),
          ("atr_ratio",), ("vwap_ext_atr",), ("day_move_atr",), ("pd_range_rel",), ("on_range_rel",), ("tod",), ("ib_al",), ("risk",),
          ("es_vwap_al", "es_share_al"), ("es_er60",), ("rs30_al",), ("smt30_al", "smt15_al"), ("es_rb_al",), ("es_rb_ext_rel",),
          ("es_flow_al",), ("es_at_lvl",))


# --------------------------------------------------------------------------------------------- Regel (rein, testbar)
def derive_spec(rep: dict) -> dict:
    feats = rep["atlas"]["features"]
    chosen = []
    for grp in GROUPS:
        best = None
        for f in grp:
            a = feats.get(f)
            if not a or not a.get("sameSignBothHalvesBothExits"):
                continue
            sp = a.get("spread") or {}
            if "DEV-A" not in sp or "DEV-B" not in sp:
                continue
            ca, cb = sp["DEV-A"]["T60"], sp["DEV-B"]["T60"]
            if (ca["hi"], ca["lo"]) != (cb["hi"], cb["lo"]) or any((sp[h][ex]["hi"], sp[h][ex]["lo"]) != (ca["hi"], ca["lo"])
                                                                   for h in ("DEV-A", "DEV-B") for ex in s30.EXITS):
                continue
            s = float(np.sign(ca["diffR"]))
            ts = [s * float(sp[h][ex]["t"]) for h in ("DEV-A", "DEV-B") for ex in s30.EXITS]
            if s == 0 or any(not np.isfinite(x) for x in ts):
                continue
            m = min(ts)
            if m < T_MIN:
                continue
            cand = {"feature": f, "favorable": ca["hi"] if s > 0 else ca["lo"], "sign": int(s), "minT": round(m, 3),
                    "edges": a.get("edges"), "categorical": f in s30.CATEGORICAL}
            if best is None or m > best["minT"]:
                best = cand
        if best:
            chosen.append(best)
    K = len(chosen)
    return {"features": chosen, "K": K, "minScore": int(math.ceil(K / 2)) if K else None}


def feature_class(f: str, v, edges, categorical: bool) -> str:
    if v is None:
        return "NA"
    v = float(v)
    if f in INF_TOP and v == math.inf:
        return "T3"
    if categorical:
        return "NA" if not np.isfinite(v) else f"{v:g}"
    return s30.classify(v, tuple(edges) if edges else None)


def score(row: dict, spec: dict) -> int:
    return sum(1 for x in spec["features"] if feature_class(x["feature"], row.get(x["feature"]), x["edges"], x["categorical"]) == x["favorable"])


def passes(row: dict, spec: dict) -> bool:
    return bool(spec.get("K")) and row.get("cand_ok") and not row.get("vpoc_near") and score(row, spec) >= spec["minScore"]


# --------------------------------------------------------------------------------------------- Tag (wie study30.process)
class Ctx:
    """Zustand ueber Tage wie study30.process: S26-DayState, ES-Vortag, Tagesspannen fuer ATR20."""

    def __init__(self):
        self.st = s26.DayState(); self.es_prev = None; self.es_prev_day = None
        self.rng = {"MNQ": deque(maxlen=s30.ATR_DAYS), "ES": deque(maxlen=s30.ATR_DAYS)}

    def advance(self, T, E, day, B):
        self.st.advance(T, day, B)
        self.rng["MNQ"].append(s30.day_range(T))
        if E is not None and E.n:
            self.rng["ES"].append(s30.day_range(E)); self.es_prev = s25.rth_summary(E, day); self.es_prev_day = day


def day_rows(T, E, day: str, cx: Ctx, tv: float, fee: float, with_outcomes: bool = True):
    """Setups (S26) + S30-Merkmale der Hauptvariante; gleiche Rechnung wie study30.process. -> (B, setups, rows)"""
    st = cx.st
    prev = s25.prev_ok(st.prev, day); ctx = st.hist.ctx(day)
    snap = {key: [list(z) for z in st.hist.hvn.zones[key]] for key in ((240, 70), (1440, 80))}
    B, events, setups = s26.process_day(T, day, st)
    w = s25.windows(day); zones = s25.day_zones(T, day, prev, w)
    vw = s26.rth_vwap(T, day); s0 = bars1m.session_start_ns(day); flat = b6.flat_ns(day)
    mb = s30.minute_ohlc(T.p, T.t, s0)
    st_e, st_d = s25.supertrend(T, s0)
    k930 = int(np.searchsorted(T.t, b6.et_ns(day, 9, 30), "left"))
    rng = cx.rng
    atr20 = float(np.mean(rng["MNQ"])) if len(rng["MNQ"]) == s30.ATR_DAYS else float("nan")
    rng_prev = rng["MNQ"][-1] if rng["MNQ"] else float("nan")
    on_rng = float(T.p[:k930].max() - T.p[:k930].min()) if k930 >= 100 else float("nan")
    rth_open = int(T.p[k930]) if k930 < T.n else None
    esd = None
    if E is not None and E.n:
        ep = None
        if cx.es_prev is not None and cx.es_prev_day == s30.s7_prev(day):
            import rollguard
            ep = cx.es_prev if rollguard.same_contract("ES", cx.es_prev_day, day) else None
        esd = s30.EsDay(E, day, ep, s0)
    rows = []
    for (k, side), d in sorted(setups[s30.MAIN].items()):
        lv = s30.mnq_levels(T, day, int(k), prev, ctx, zones, snap, vw, k930)
        f = s30.setup_features(T, day, d, B, lv, vw, mb, s0, st_e, st_d, atr20, rng_prev, on_rng, rth_open, esd)
        poc = s26.running_poc(T, day, int(k))
        f["vpoc_near"] = poc is not None and abs(int(T.p[int(k)]) - poc) <= s26.VPOC_AVOID
        f["struct"] = int(d["struct"])
        if with_outcomes:
            f["out"] = s30.outcomes(T, d, tv, fee, flat) if f["cand_ok"] else {}
        rows.append(f)
    return B, setups, rows


def trade_day(T, day: str, B, setups, rows: list[dict], spec: dict, tv: float, fee: float, controls: bool = True) -> dict:
    flat = b6.flat_ns(day); s0 = bars1m.session_start_ns(day)
    res = {"day": day, "S1": {}, "S2": {}, "CTRL": {}, "grid": s12.session_grid(T, s0, flat), "s0": int(s0),
           "nSetups": len(rows), "nPass": sum(1 for r in rows if passes(r, spec))}
    for cid in CIDS:
        ex = EX_OF[cid]
        cands = []
        for r in rows:
            if passes(r, spec):
                c = s14.cand(r["k"], r["side"], ex, stop_px=r["struct"], stop_ticks=s26.STOP_TICKS, ref=T.p[r["k"]])
                if c:
                    cands.append(c)
        cands.sort(key=lambda c: c["i"])
        res["S1"][cid] = s14.execute(T, cands, 1, tv, fee, flat, "S31")
        res["S2"][cid] = s14.execute(T, cands, 2, tv, fee, flat, "S31")
    if controls:
        res["CTRL"][PRIMARY] = s14.controls(T, PRIMARY, res["S1"][PRIMARY], tv, fee, flat)
    C = s26.all_candidates(T, day, B, setups)
    res["s28primary"] = s14.execute(T, C.get(s28.PRIMARY, []), 1, tv, fee, flat, "S26")
    return res


# --------------------------------------------------------------------------------------------- Laeufe
def _guard_ok(block: bool):
    import research_register as rr
    if block:
        rr.check_use(s28.Y2019[0], s28.Y2019[1], "robustness"); rr.check_use(s28.Y2020[0], s28.Y2020[1], "stress")
    else:
        rr.check_use(s26.DEV[0], s26.DEV[1], "development")
    for nm in (LOCK_NAME, s30.LOCK_NAME, s28.LOCK_NAME, s26.LOCK_NAME, s14.LOCK_NAME, s25.LOCK_NAME):
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"nicht eingefroren oder geaendert ({nm}): {v}")


def _sha(path: str) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as fh:
        h.update(fh.read())
    return h.hexdigest()


def cmd_spec(a) -> int:
    _guard_ok(block=False)
    p = os.path.join(S30_OUT, "study30_report.json")
    with open(p, encoding="utf-8") as fh:
        rep = json.load(fh)
    sp = derive_spec(rep); sp["s30ReportSha256"] = _sha(p)
    os.makedirs(a.out, exist_ok=True)
    with open(os.path.join(a.out, "spec.json"), "w", encoding="utf-8") as fh:
        json.dump(sp, fh, indent=1, default=float)
    print(json.dumps(sp, indent=1, default=float))
    return 0


def _load_spec(out: str) -> dict:
    with open(os.path.join(out, "spec.json"), encoding="utf-8") as fh:
        return json.load(fh)


def _same_row(a: dict, b: dict) -> bool:
    for f in s30.FEATURES + ("k", "side", "cand_ok", "vpoc_near"):
        x, y = a.get(f), b.get(f)
        if isinstance(x, float) or isinstance(y, float):
            if not ((x is None and y is None) or (np.isnan(x) and np.isnan(y)) or x == y or abs(x - y) <= 1e-9):
                return False
        elif x != y:
            return False
    oa, ob = a.get("out") or {}, b.get("out") or {}
    for ex in s30.EXITS:
        if (oa.get(ex) or {}).get("net") != (ob.get(ex) or {}).get("net"):
            return False
    return True


def cmd_check(a) -> int:
    """Erste 8 DEV-Tage (Teil 1 ohne Vorlauf, wie S30-Teil 0): S31-Rechnung == gespeicherte S30-Zeilen (Hauptvariante)."""
    import resource_guard as rgd
    _guard_ok(block=False)
    tv, fee = b6._cost()
    days = b6.cache_days(*s26.DEV)[:CHECK_DAYS]
    cx = Ctx(); bad, n = [], 0
    with rgd.ResearchGuard("study31-check", "GENESIS Studie 31 Gleichheitspruefung") as g:
        for day in days:
            g.check()
            T = s14._load_ticks(g, day)
            E = xm.load_ticks(g, "ES", day) if s30.es_good(day) else None
            B, setups, rows = day_rows(T, E, day, cx, tv, fee)
            with open(os.path.join(S30_OUT, "days", f"{day}.pkl"), "rb") as fh:
                ref = pickle.load(fh)["rows"][f"{s30.MAIN[0]}|{s30.MAIN[1]}"]
            n += len(ref)
            if len(ref) != len(rows) or not all(_same_row(x, y) for x, y in zip(rows, ref)):
                bad.append([day, len(rows), len(ref)])
            cx.advance(T, E, day, B)
            del T, E, B
    out = {"days": days, "rowsCompared": n, "mismatch": bad, "ok": (not bad) and n > 0}
    os.makedirs(a.out, exist_ok=True)
    with open(os.path.join(a.out, "check.json"), "w", encoding="utf-8") as fh:
        json.dump(out, fh, indent=1)
    print("CHECK", json.dumps(out), flush=True)
    return 0 if out["ok"] else 2


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok(block=True)
    with open(os.path.join(a.out, "check.json"), encoding="utf-8") as fh:
        if not json.load(fh).get("ok"):
            raise SystemExit("Gleichheitspruefung fehlgeschlagen - fail closed")
    spec = _load_spec(a.out)
    if not spec.get("K"):
        raise SystemExit("Kein Merkmal erfuellt die Ableitungsregel - keine Regel, kein Lauf")
    tv, fee = b6._cost()
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    warm, days = s28.chunk_days(a.chunk, CHUNKS, s28.block_days())
    cx = Ctx()
    with rgd.ResearchGuard(f"study31-{a.chunk}", f"GENESIS Studie 31 Teil {a.chunk + 1}/{CHUNKS}") as g:
        for n, day in enumerate(warm + days):
            trade = n >= len(warm)
            pth = os.path.join(out, f"{day}.pkl")
            g.check(); t0 = time.time()
            T = s14._load_ticks(g, day)
            E = xm.load_ticks(g, "ES", day) if s30.es_good(day) else None
            if trade and not os.path.exists(pth):
                B, setups, rows = day_rows(T, E, day, cx, tv, fee, with_outcomes=False)
                res = trade_day(T, day, B, setups, rows, spec, tv, fee)
                res["rows"] = rows
                with open(os.path.join(S28_DAYS, f"{day}.pkl"), "rb") as fh:
                    ref = pickle.load(fh)["S1"].get(s28.PRIMARY, [])
                res["checkS28"] = s28.same_trades(res["s28primary"], ref)
                with open(pth + ".tmp", "wb") as fh:
                    pickle.dump(res, fh)
                os.replace(pth + ".tmp", pth)
            else:
                B = cx.st.step(T, day)[0]
            cx.advance(T, E, day, B)
            del T, E, B
            if n % 10 == 0:
                print(f"[s31run{a.chunk}] {day} {n + 1}/{len(warm) + len(days)} {time.time() - t0:.2f}s", flush=True)
    print("RUN_DONE", flush=True)
    return 0


def dev_insample(spec: dict) -> dict:
    """Nur beschreibend: Score auf den S30-Zeilen (DEV, einzeln je Setup, ohne Tagesgrenze) - in-sample, NICHT Beleg."""
    rows, _ = s30.load_rows(S30_OUT)
    pop = s30.population(rows)
    out = {}
    for h, (lo, hi) in (("DEV-A", s30.DEV_A), ("DEV-B", s30.DEV_B)):
        x = [r for r in pop if lo <= r["day"] <= hi]
        y = [r for r in x if passes(r, spec)]
        out[h] = {"all": {ex: s30._stats(x, ex) for ex in s30.EXITS}, "score": {ex: s30._stats(y, ex) for ex in s30.EXITS}}
    return out


def cmd_report(a) -> int:
    import pulse_p1 as p1
    import research_register as rr
    import study7 as s7
    tv, fee = b6._cost(); cr = s26.credit(tv)
    spec = _load_spec(a.out)
    days = s14._load(a.out, "days")
    want = s28.block_days(); have = {d["day"] for d in days}
    missing = [d for d in want if d not in have]
    if missing:
        raise SystemExit(f"{len(missing)} Blocktage fehlen (z. B. {missing[:3]}) - kein Bericht")
    days = [d for d in days if d["day"] in set(want)]
    chk28 = {"days": len(days), "ok": sum(1 for d in days if d.get("checkS28")), "bad": [d["day"] for d in days if not d.get("checkS28")]}
    rules = {cid: s28._rule_metrics(days, cid, tv) for cid in CIDS}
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
    g = s28.gate(r["S1G"], r["S1"], ctrl, r["byYear"], beta, sym, pboot)
    valid = chk28["ok"] == chk28["days"]
    log = rr._read_log(rr.LOG)
    n_logged = len({(x["strategy"], x["configId"]) for x in log if not x["strategy"].startswith("STUDY31/")})
    r.update({"control": ctrl, "beta": beta, "symmetry": sym, "pBoot": round(pboot, 4) if not math.isnan(pboot) else None,
              "dayMetrics": p1.day_metrics(dn) if len(dn) else {}, "gate": g, "pass": all(g.values()) and valid})
    rep = {"study": "GENESIS Studie 31 (Kontext-Score aus Studie 30 auf 2019/2020)", "protocol": "docs/genesis/STUDY31_PROTOKOLL.md",
           "spec": spec, "block": s28.BLOCK, "days": len(days), "check": json.load(open(os.path.join(a.out, "check.json"), encoding="utf-8")),
           "checkS28EveryDay": chk28, "rules": rules, "devInSampleDescriptive": dev_insample(spec),
           "setupsPerDay": round(float(np.mean([d["nSetups"] for d in days])), 3), "passPerDay": round(float(np.mean([d["nPass"] for d in days])), 3),
           "multipleTesting": {"featuresLookedAtInS30": len(s30.FEATURES), "loggedBefore": n_logged, "NKnown": n_logged + 1,
                               "testsOnY2019Y2020Before": 7},
           "pass": r["pass"]}
    with open(os.path.join(a.out, "study31_report.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"pass": r["pass"], "S1G": r["S1G"], "S1": r["S1"], "gate": g, "checkS28": {k: v for k, v in chk28.items() if k != "bad"}},
                     indent=1, default=float))
    if a.log:
        prm = {"protocol": "STUDY31_PROTOKOLL.md", "engine": "fastexec tickgenau, Markt, Latenz 100 ms",
               "rule": f"S26 0.4|POS + Kontext-Score >= {spec['minScore']} aus {spec['K']} Merkmalen (Studie 30)", "cost": "S1G primaer, S1 Stress"}
        recs_log = []
        for y, (a0, a1), purpose in (("2019", s28.Y2019, "robustness"), ("2020", s28.Y2020, "stress")):
            ym = r["byYear"][y]
            recs_log.append((STRATEGY, PRIMARY, prm, a0, a1, purpose,
                             {"trades": ym.get("trades", 0), "net": ym.get("net"), "pf": ym.get("pf"), "pass": r["pass"],
                              "pDir": ctrl["pDir"], "pTime": ctrl["pTime"]}))
        n = s12._locked_append(recs_log)
        print(f"log: {n} -> {n + len(recs_log)}")
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description="GENESIS Studie 31")
    ap.add_argument("cmd", choices=["spec", "check", "run", "report"])
    ap.add_argument("--chunk", type=int, default=0)
    ap.add_argument("--out", default=OUT)
    ap.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    return {"spec": cmd_spec, "check": cmd_check, "run": cmd_run, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    raise SystemExit(main())
