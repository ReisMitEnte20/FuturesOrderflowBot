"""DIAG34 - Laeuft die Latenz in Studie 34 ab der richtigen Uhr? (Diagnose, nur DEV, nur R2)

Protokoll: docs/genesis/DIAG34_LATENZ_PROTOKOLL.md (vor dem Lauf eingefroren, Lock DIAG34_LATENZ_PROTOKOLL.lock.json).
Eingefrorene Dateien (study34, study14, fastexec, tickengine) bleiben unveraendert. Die korrigierte Rechnung ersetzt zur
Laufzeit in einer KOPIE von fastexec.run_signals genau eine Zeile: Fill ab max(t_ref, t_dec) + Latenz statt t_ref + Latenz.

Aufruf (aus research/genesis-engine):  A:/FOB-Data/venv/Scripts/python.exe -I diag34_latency.py run
                                       A:/FOB-Data/venv/Scripts/python.exe -I diag34_latency.py artifacts   (ohne Marktdaten)
"""
from __future__ import annotations

import inspect
import json
import os
import pickle
import sys
import time

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

STRATEGY = "S34-GRUENAUER-ES-FAILED-HIGH"
CONFIG_ID = "R2|DIAG-LAT-v1"
RUN_ID = "DIAG34-v1"
LOCK_NAME = "DIAG34_LATENZ_PROTOKOLL.lock.json"
EX = "R2"
DEV = ("2021-01-01", "2024-06-30")
SRC = os.environ.get("FOB_STUDY34_OUT", "A:/FOB-Data/_state/research/study34")
OUT = os.environ.get("FOB_DIAG34_OUT", "A:/FOB-Data/_state/research/diag34_latency")
OLD_LINE = 'f = max(i + 1, int(np.searchsorted(t, t[i] + lat, "left")))'
NEW_LINE = 'f = max(i + 1, int(np.searchsorted(t, max(int(t[i]), int(_DEC.get(i, t[i]))) + lat, "left")))'
TRADE_KEYS = ("T", "i", "side", "entry_ts", "exit_ts", "fill", "px", "reason", "gross", "net", "fees", "dist", "ex")
SETUP_KEYS = ("t", "i", "k", "side", "H", "hmax", "sec", "cd", "vb")
SLIP = 1                                   # study34.day_trades -> s14.execute(..., slip=1, ...)


def lat_ns() -> int:
    import study14 as s14
    return int(round(s14.LAT_MS * 1_000_000))


# ------------------------------------------------------------------------------------------- reine Bausteine (getestet)
def guard_day(day: str) -> None:
    if not (DEV[0] <= day <= DEV[1]):
        raise RuntimeError(f"Tag {day} ausserhalb DEV {DEV[0]}..{DEV[1]} - Abbruch (fail closed)")


def guard_ex(ex: str) -> None:
    if ex != EX:
        raise RuntimeError(f"Diagnose nur fuer {EX}, nicht {ex} - Abbruch")


def decision_index(t, dec: int) -> int:
    """Letzter MNQ-Trade mit Zeit <= dec (wie Ticks.before(dec + 1) in study34.nq_cands); -1, wenn keiner."""
    return int(np.searchsorted(t, int(dec) + 1, "left")) - 1


def fill_index_old(t, i: int, lat: int) -> int:
    """Eingefrorene Regel (fastexec.run_signals): erster Trade mit Index > i und Zeit >= t[i] + lat."""
    return max(i + 1, int(np.searchsorted(t, int(t[i]) + lat, "left")))


def fill_index_new(t, i: int, dec: int, lat: int) -> int:
    """Korrigiert: erster Trade mit Index > i und Zeit >= max(t[i], dec) + lat."""
    return max(i + 1, int(np.searchsorted(t, max(int(t[i]), int(dec)) + lat, "left")))


def fill_index_seq(t, i: int, start: int) -> int:
    """Zweiter, unabhaengiger Leser: Schleife ab i + 1 bis zum ersten Trade mit Zeit >= start (len(t) = kein Trade)."""
    j = i + 1
    n = len(t)
    while j < n and int(t[j]) < int(start):
        j += 1
    return j


def check_dec(t, k: int, dec: int) -> None:
    """Zuordnung pruefen: t[k] <= dec < t[k + 1] (sonst gehoert der Entscheid nicht zu diesem Referenzindex)."""
    if k < 0 or k >= len(t) or not (int(t[k]) <= int(dec) and (k + 1 >= len(t) or int(dec) < int(t[k + 1]))):
        raise ValueError(f"Entscheidungszeit {dec} passt nicht zu Index {k} - Abbruch")


def dec_map(cands: list[dict], setups: list[dict], t) -> dict[int, int]:
    """Index -> ES-Entscheid des ERSTEN Kandidaten dieses Index (run_signals wertet je Index nur das erste Signal)."""
    out: dict[int, int] = {}
    for c in cands:                       # nq_cands sortiert stabil nach Index -> erster je Index = fruehester Entscheid
        k = int(c["i"])
        if k in out:
            continue
        dec = int(setups[c["j"]]["t"])
        check_dec(t, k, dec)
        out[k] = dec
    return out


def transform(src: str) -> str:
    """Genau eine Zeile ersetzen; sonst Abbruch (Muster fehlt oder ist mehrdeutig)."""
    n = src.count(OLD_LINE)
    if n != 1:
        raise RuntimeError(f"Ersetzungsmuster {n}-mal statt genau einmal gefunden - Abbruch")
    return src.replace(OLD_LINE, NEW_LINE)


def corrected_run_signals(dec: dict[int, int]):
    """Kopie von fastexec.run_signals mit genau einer geaenderten Zeile (Fill-Uhr), sonst identisch."""
    import fastexec as fx
    ns = dict(vars(fx))
    ns["_DEC"] = {int(k): int(v) for k, v in dec.items()}
    exec(compile(transform(inspect.getsource(fx.run_signals)), "<diag34 run_signals_dec>", "exec"), ns)
    return ns["run_signals"]


def execute(Tn, cands: list[dict], tv: float, fee: float, flat: int, dec: dict[int, int] | None) -> list[dict]:
    """study14.execute unveraendert; mit dec wird nur waehrend dieses Aufrufs die korrigierte Kopie verwendet."""
    import fastexec as fx
    import study14 as s14
    if dec is None:
        return s14.execute(Tn, cands, SLIP, tv, fee, flat, "S34")
    orig = fx.run_signals
    fx.run_signals = corrected_run_signals(dec)
    try:
        return s14.execute(Tn, cands, SLIP, tv, fee, flat, "S34")
    finally:
        fx.run_signals = orig


def same_trade(a: dict, b: dict) -> bool:
    for k in TRADE_KEYS:
        x, y = a.get(k), b.get(k)
        if isinstance(x, float) or isinstance(y, float):
            if x is None or y is None or abs(float(x) - float(y)) > 1e-6:
                return False
        elif x != y:
            return False
    return True


def pct(xs: list[float]) -> dict:
    if not xs:
        return {"n": 0, "p50": None, "p95": None, "max": None, "min": None}
    a = np.asarray(xs, dtype=float)
    return {"n": int(len(a)), "min": round(float(a.min()), 3), "p50": round(float(np.percentile(a, 50)), 3),
            "p95": round(float(np.percentile(a, 95)), 3), "max": round(float(a.max()), 3)}


# ------------------------------------------------------------------------------------------- je Tag
def analyse_trades(trs: list[dict], t, p, dec: dict[int, int], lat: int, rule: str) -> list[dict]:
    """Je Trade: Zeiten relativ zum ES-Entscheid und Abgleich mit dem Schleifenleser."""
    rows = []
    for x in trs:
        k = int(x["i"]); d = dec[k]; side = int(x["side"])
        start = (int(t[k]) + lat) if rule == "old" else (max(int(t[k]), d) + lat)
        j = fill_index_seq(t, k, start)
        seq_ok = j < len(t) and int(t[j]) == int(x["entry_ts"]) and int(p[j]) + side * SLIP == int(x["fill"])
        rows.append({"k": k, "side": side, "tRef": int(t[k]), "tDec": d, "entry": int(x["entry_ts"]), "fill": int(x["fill"]),
                     "ref": int(p[k]), "exitTs": int(x["exit_ts"]), "px": int(x["px"]), "reason": x["reason"], "net": float(x["net"]),
                     "dist": int(x["dist"]), "tooEarly": int(x["entry_ts"]) < d + lat, "earlyMs": (d + lat - int(x["entry_ts"])) / 1e6,
                     "staleMs": (d - int(t[k])) / 1e6, "tie": int(t[k]) == d, "seqOk": bool(seq_ok)})
    return rows


def run_day(g, day: str, stored: dict, tv: float, fee: float, ex: str = EX) -> dict:
    import batch1m as b6
    import study34 as s34
    import xmarket as xm
    guard_day(day); guard_ex(ex)
    su = stored.get("setups") or []
    Tn = xm.load_ticks(g, "MNQ", day)
    flat = b6.flat_ns(day)
    cs = s34.nq_cands(Tn, day, su, ex)
    lat = lat_ns()
    dec = dec_map(cs, su, Tn.t)
    old = execute(Tn, cs, tv, fee, flat, None)
    new = execute(Tn, cs, tv, fee, flat, dec)
    ref = (stored.get("trades") or {}).get(ex) or []
    first_bad = next((n for n, (a, b) in enumerate(zip(old, ref)) if not same_trade(a, b)), None)
    parity = len(old) == len(ref) and first_bad is None
    return {"day": day, "parity": parity, "firstBad": first_bad, "nRef": len(ref), "nOld": len(old), "nNew": len(new),
            "cands": len(cs), "dedup": len(cs) - len({int(c["i"]) for c in cs}),
            "old": analyse_trades(old, Tn.t, Tn.p, dec, lat, "old"), "new": analyse_trades(new, Tn.t, Tn.p, dec, lat, "new")}


def verify_setups(g, days: list[str], stored_by_day: dict[str, dict]) -> dict:
    """Stichprobe: Setups aus ES-Ticks neu berechnen (Vortag muss in DEV liegen) und mit dem gespeicherten Stand vergleichen."""
    import study34 as s34
    import study7 as s7
    import xmarket as xm
    ok = bad = skipped = 0; detail = []
    for day in days:
        prev_day = s7.prev_trading_day(day)
        try:
            guard_day(prev_day)
        except RuntimeError:
            skipped += 1; continue
        g.check()
        E0 = xm.load_ticks(g, s34.SIG, prev_day); prev = s34.rth_hilo(E0, prev_day); del E0
        E = xm.load_ticks(g, s34.SIG, day)
        su = s34.day_setups(E, day, s34.prev_levels(prev, day)); del E
        st = stored_by_day[day].get("setups") or []
        same = len(su) == len(st) and all(all(a.get(k) == b.get(k) for k in SETUP_KEYS) for a, b in zip(su, st))
        ok += same; bad += (not same)
        detail.append({"day": day, "same": same, "n": len(su), "nStored": len(st)})
    return {"checked": ok + bad, "same": ok, "different": bad, "skipped": skipped, "detail": detail}


# ------------------------------------------------------------------------------------------- Auswertung
def summarize(days: list[dict], lat: int, tv: float) -> dict:
    old = [r | {"day": d["day"]} for d in days for r in d["old"]]
    new = [r | {"day": d["day"]} for d in days for r in d["new"]]
    by_old = {(r["day"], r["k"]): r for r in old}; by_new = {(r["day"], r["k"]): r for r in new}
    both = sorted(set(by_old) & set(by_new))
    early = [r for r in old if r["tooEarly"]]
    per_day = []
    for d in days:
        per_day.append(sum(r["net"] for r in d["new"]) - sum(r["net"] for r in d["old"]))
    pd_ = np.asarray(per_day, dtype=float)
    t_day = float(pd_.mean() / (pd_.std(ddof=1) / np.sqrt(len(pd_)))) if len(pd_) > 1 and pd_.std(ddof=1) > 0 else None
    net_old = sum(r["net"] for r in old); net_new = sum(r["net"] for r in new)
    return {
        "runId": RUN_ID, "latencyMs": lat / 1e6, "days": len(days), "parityDays": sum(d["parity"] for d in days),
        "parity": all(d["parity"] for d in days), "firstParityBreak": next(({"day": d["day"], "trade": d["firstBad"], "nRef": d["nRef"],
                                                                              "nOld": d["nOld"]} for d in days if not d["parity"]), None),
        "tradesRef": sum(d["nRef"] for d in days), "tradesOld": len(old), "tradesNew": len(new),
        "candidates": sum(d["cands"] for d in days), "dedupCandidates": sum(d["dedup"] for d in days),
        "tiesRefEqualsDecision": sum(r["tie"] for r in old),
        "tooEarly": len(early), "tooEarlyShare": round(len(early) / len(old), 4) if old else None,
        "earlyMs": pct([r["earlyMs"] for r in early]), "staleRefMsAll": pct([r["staleMs"] for r in old]),
        "seqReaderOld": {"ok": sum(r["seqOk"] for r in old), "bad": sum(not r["seqOk"] for r in old)},
        "seqReaderNew": {"ok": sum(r["seqOk"] for r in new), "bad": sum(not r["seqOk"] for r in new)},
        "newViolations": sum(r["entry"] < r["tDec"] + lat for r in new),
        "matched": len(both),
        "fillPriceChanged": sum(by_old[k]["fill"] != by_new[k]["fill"] for k in both),
        "fillTimeChanged": sum(by_old[k]["entry"] != by_new[k]["entry"] for k in both),
        "exitChanged": sum((by_old[k]["reason"], by_old[k]["exitTs"], by_old[k]["px"]) != (by_new[k]["reason"], by_new[k]["exitTs"], by_new[k]["px"])
                           for k in both),
        "reasonChanged": sum(by_old[k]["reason"] != by_new[k]["reason"] for k in both),
        "blocked": len(set(by_old) - set(by_new)), "additional": len(set(by_new) - set(by_old)),
        "netOld": round(net_old, 2), "netNew": round(net_new, 2), "netDiff": round(net_new - net_old, 2),
        "netDiffTooEarlyOnly": round(sum(by_new[k]["net"] - by_old[k]["net"] for k in both if by_old[k]["tooEarly"]), 2),
        "perDayDiff": {"days": len(pd_), "changedDays": int((np.abs(pd_) > 1e-9).sum()), "mean": round(float(pd_.mean()), 3) if len(pd_) else None,
                       "tDay": round(t_day, 3) if t_day is not None else None},
        "meanNetROld": round(float(np.mean([r["net"] / (max(1, r["dist"]) * tv) for r in old])), 4) if old else None,
        "meanNetRNew": round(float(np.mean([r["net"] / (max(1, r["dist"]) * tv) for r in new])), 4) if new else None,
        "examples": examples(early, by_new, lat),
    }


def examples(early: list[dict], by_new: dict, lat: int) -> list[dict]:
    """Fuenf Faelle (Minimum, Quartile, Maximum des Vorlaufs), relativ zum ES-Entscheid in ms und zum Referenzpreis in Ticks."""
    if not early:
        return []
    xs = sorted(early, key=lambda r: (r["earlyMs"], r["day"], r["k"]))
    pick = sorted({0, len(xs) // 4, len(xs) // 2, (3 * len(xs)) // 4, len(xs) - 1})
    out = []
    for n, q in enumerate(pick, 1):
        r = xs[q]; nw = by_new.get((r["day"], r["k"]))
        out.append({"case": n, "side": "Short" if r["side"] < 0 else "Long", "refMs": round((r["tRef"] - r["tDec"]) / 1e6, 1),
                    "allowedMs": lat / 1e6, "oldFillMs": round((r["entry"] - r["tDec"]) / 1e6, 1),
                    "newFillMs": round((nw["entry"] - nw["tDec"]) / 1e6, 1) if nw else None,
                    "oldFillTicks": r["fill"] - r["ref"], "newFillTicks": (nw["fill"] - nw["ref"]) if nw else None,
                    "oldExit": r["reason"], "newExit": nw["reason"] if nw else "kein Trade",
                    "oldNet": round(r["net"], 2), "newNet": round(nw["net"], 2) if nw else None, "_day": r["day"]})
    return out


def artifact_counts() -> dict:
    """Ohne Marktdaten: gespeicherte R2-Trades ueber (Seite, ES-Hoch, Sekunden, Delta) mit ihrem Setup verknuepfen."""
    lat = lat_ns(); n = early = amb = miss = 0; ms = []
    for f in sorted(os.listdir(os.path.join(SRC, "dev"))):
        if not f.endswith(".pkl"):
            continue
        guard_day(f[:-4])
        with open(os.path.join(SRC, "dev", f), "rb") as fh:
            r = pickle.load(fh)
        su = r.get("setups") or []
        for x in (r.get("trades") or {}).get(EX) or []:
            n += 1
            m = [s for s in su if s["side"] == x["side"] and s["H"] == x["esH"] and s["sec"] == x["esSec"] and s["cd"] == x["esCd"]
                 and s["t"] >= x["T"]]
            if not m:
                miss += 1; continue
            if len(m) > 1:
                amb += 1
            d = min(s["t"] for s in m)
            if x["entry_ts"] < d + lat:
                early += 1; ms.append((d + lat - x["entry_ts"]) / 1e6)
    return {"trades": n, "tooEarly": early, "unmatched": miss, "ambiguous": amb, "earlyMs": pct(ms)}


def _verify_locks() -> None:
    import research_register as rr
    import study34 as s34
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"DIAG34 nicht eingefroren oder geaendert: {v}")
    s34._verify_lock()


def cmd_run(verify_n: int = 20, log: bool = True) -> int:
    import research_register as rr
    import resource_guard as rgd
    import study14 as s14
    import study34 as s34
    _verify_locks()
    rr.check_use(DEV[0], DEV[1], "qa")
    s14.DIST_MAX = s34.DIST_MAX                    # wie study34.cmd_run (Stop bis 25 NQ-Punkte), nur in diesem Prozess
    tv, fee = s34.cost(); lat = lat_ns()
    files = sorted(f for f in os.listdir(os.path.join(SRC, "dev")) if f.endswith(".pkl"))
    stored = {}
    for f in files:
        guard_day(f[:-4])
        with open(os.path.join(SRC, "dev", f), "rb") as fh:
            stored[f[:-4]] = pickle.load(fh)
    days = [d for d in sorted(stored) if stored[d].get("setups")]
    out_days = os.path.join(OUT, "days"); os.makedirs(out_days, exist_ok=True)
    t0 = time.time()
    with rgd.ResearchGuard("diag34-latency", "GENESIS DIAG34 Latenz-Uhr S34 (DEV, R2)") as g:
        for n, day in enumerate(days):
            p = os.path.join(out_days, f"{day}.pkl")
            if os.path.exists(p):
                continue
            g.check()
            res = run_day(g, day, stored[day], tv, fee)
            with open(p + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(p + ".tmp", p)
            if n % 50 == 0:
                print(f"[diag34] {day} {n + 1}/{len(days)} {time.time() - t0:.0f}s", flush=True)
        sample = [days[int(round(q))] for q in np.linspace(1, len(days) - 1, verify_n)] if verify_n and len(days) > 2 else []
        vs = verify_setups(g, sorted(set(sample)), stored)
    res_days = []
    for day in days:
        with open(os.path.join(out_days, f"{day}.pkl"), "rb") as fh:
            res_days.append(pickle.load(fh))
    sm = summarize(res_days, lat, tv)
    sm["setupCheck"] = {k: v for k, v in vs.items() if k != "detail"}
    sm["artifacts"] = artifact_counts()
    with open(os.path.join(OUT, "summary.json"), "w", encoding="utf-8") as fh:
        json.dump(sm | {"setupCheckDetail": vs["detail"]}, fh, ensure_ascii=False, indent=1)
    print(json.dumps({k: v for k, v in sm.items() if k != "examples"}, ensure_ascii=False, indent=1))
    if log:
        keep = ("parity", "tradesRef", "tradesOld", "tradesNew", "tooEarly", "tooEarlyShare", "earlyMs", "fillPriceChanged", "exitChanged",
                "blocked", "additional", "netOld", "netNew", "netDiff", "perDayDiff", "newViolations")
        rr.log_experiment(STRATEGY, CONFIG_ID, {"runId": RUN_ID, "ex": EX, "latencyMs": lat / 1e6, "slip": SLIP, "fee": fee,
                                                "rule": "Fill ab max(t_ref, t_dec) + Latenz", "lock": LOCK_NAME},
                          DEV[0], DEV[1], "qa", {k: sm[k] for k in keep} | {"preliminary": True, "diagnostic": True})
    return 0


def main(argv=None) -> int:
    import argparse
    ap = argparse.ArgumentParser(description="DIAG34 Latenz-Uhr S34")
    sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--verify-setups", type=int, default=20); r.add_argument("--no-log", action="store_true")
    sub.add_parser("artifacts")
    a = ap.parse_args(argv)
    if a.cmd == "artifacts":
        _verify_locks()
        print(json.dumps(artifact_counts(), ensure_ascii=False, indent=1))
        return 0
    return cmd_run(a.verify_setups, not a.no_log)


if __name__ == "__main__":
    raise SystemExit(main())
