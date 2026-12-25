"""GENESIS - Trade-Export fuer das Dashboard-Replay (Studien 23, 24 und 25; 21 nach ihrem Lauf). Nur lesen, nur exportieren.

Je Trade eine JSON-Datei: Tick-Band (volle Ticks um Entscheidung/Fill und um den Ausstieg, dazwischen Zeit-Buckets),
RTH-Minutenlinie, Signal-Kontext, Ausfuehrung laut Engine und eine UNABHAENGIGE Nachrechnung (eigene Tick-Schleife nach den
Protokollregeln) mit Pruefflaggen. Exportiert werden die Walk-Forward-OOS-Trades (gewaehlte Regel je Fold) und die
Robustheits-Trades 2019/2020 (Regel aus Fold 3) - nur bereits gespeicherte Ereignisse, keine neuen Signale.
Studie 25 zusaetzlich: alle Trades der Grundeinstellung X1|ALL|ohneFilter und je Trade die 4RxV-Kerzen (rangeBars) mit
Setup (Retest/Absorption/Aggression), Bubbles und 5-min-SuperTrend; Engine-Zustand wie study25.walk nachgebaut und gegen den
gespeicherten Studienlauf geprueft (ganzer Tag).

Ausgabe AUSSERHALB des Repos (Marktdaten gehoeren nicht ins Repo):
  A:/FOB-Data/_state/research/trades/<STUDY>/<id>.json  und  .../<STUDY>/_index.json
Keine Aenderung eingefrorener Dateien, kein Registereintrag.
  python export_trades.py s24
  python export_trades.py s23
  python -I export_trades.py s25 [--from YYYY-MM-DD --limit N --outdir DIR]   (Test: spaeter Start mit 21 Tagen Vorlauf)
"""
from __future__ import annotations

import argparse
import json
import math
import os
import pickle
import sys
import time
import traceback

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import batch1m as b6  # noqa: E402
import study14 as s14  # noqa: E402
import xmarket as xm  # noqa: E402

STATE = os.environ.get("FOB_RESEARCH_STATE", "A:/FOB-Data/_state/research")
OUT = os.path.join(STATE, "trades")
NS, MS, MIN = 1_000_000_000, 1_000_000, 60_000_000_000
LAT = 100_000_000
FULL_PRE, FULL_POST = 60 * NS, 90 * NS          # volle Ticks: 60 s vor der Entscheidung bis 90 s nach dem Fill
EXIT_PRE, EXIT_POST = 90 * NS, 30 * NS          # und 90 s vor bis 30 s nach dem Ausstieg
MAX_BUCKETS = 3000


# ------------------------------------------------------------------------------------------------ gemeinsame Bausteine
def parse_rule(name: str, feats: tuple) -> tuple[list[str], list[tuple[str, bool]]]:
    parts = name.split("|")
    lits = []
    if parts[-1] not in ("", "ohneFilter"):
        for x in parts[-1].split("&"):
            neg = x.startswith("!")
            nm = x[1:] if neg else x
            if nm not in feats:
                raise ValueError(f"unbekanntes Merkmal {nm} in {name}")
            lits.append((nm, not neg))
    return parts[:-1], lits


def bits_ok(bits: int, lits, feats) -> bool:
    return all(((bits >> feats.index(nm)) & 1) == (1 if want else 0) for nm, want in lits)


def load_days(study_dir: str) -> list[dict]:
    out = []
    for sub in ("rob", "dev"):
        d = os.path.join(study_dir, sub)
        if not os.path.isdir(d):
            continue
        for fn in sorted(os.listdir(d)):
            if fn.endswith(".pkl"):
                with open(os.path.join(d, fn), "rb") as fh:
                    out.append(pickle.load(fh))
    out.sort(key=lambda x: x["day"])
    return out


def minute_line(t, p, day: str) -> dict:
    t0 = b6.et_ns(day, 9, 30)
    grid = t0 + MIN * np.arange(391, dtype=np.int64)
    v = xm.last_price_at(t, p, grid)
    return {"t0": int(t0 // MS), "stepMs": 60_000, "c": [None if not np.isfinite(x) else int(x) for x in v]}


def minute_footprint(T, day: str, minmax: bool = False) -> dict:
    """Volumen je Preis und Minute ab Sessionbeginn (Globex, 18:00 ET Vortag) bis 16:00 ET fuer Volumenprofil/HVN im Dashboard.
    rows = [Minute ab t0, tiefster Preis (Ticks), Volumen je Tick ab dort, davon Kaeufer-Aggressor je Tick, Eroeffnung, Schluss
    (, Min-Delta, Max-Delta: laufendes Minutendelta nach jedem Trade, nur mit minmax)].
    t0 = volle Minute des ersten Ticks der Session; Minuten ohne Handel fehlen (keine erfundenen Zeilen)."""
    t1 = b6.et_ns(day, 16, 0)
    i1 = int(np.searchsorted(T.t, t1, "left"))
    if i1 == 0:
        return {"t0Ms": int(b6.et_ns(day, 9, 30) // MS), "stepMs": 60_000, "rows": []}
    t0 = int(T.t[0] // MIN * MIN)
    t, p, v, s = T.t[:i1], T.p[:i1], T.v[:i1], T.s[:i1]
    rows = []
    mi = (t - t0) // MIN
    cuts = np.flatnonzero(np.diff(mi)) + 1
    for a, b in zip(np.r_[0, cuts], np.r_[cuts, len(t)]):
        pp = p[a:b].astype(np.int64); lo = int(pp.min()); vv = v[a:b].astype(np.float64)
        vol = np.bincount(pp - lo, weights=vv).astype(np.int64)
        buy = np.bincount(pp - lo, weights=np.where(s[a:b] > 0, vv, 0.0), minlength=len(vol)).astype(np.int64)
        row = [int(mi[a]), lo, vol.tolist(), buy.tolist(), int(pp[0]), int(pp[-1])]
        if minmax:
            run = np.cumsum(np.sign(s[a:b]).astype(np.int64) * v[a:b].astype(np.int64))
            row += [int(run.min()), int(run.max())]
        rows.append(row)
    return {"t0Ms": int(t0 // MS), "stepMs": 60_000, "rows": rows}


def tape(T, a_ns: int, b_ns: int, keep: list[tuple[int, int]]) -> dict:
    """Ticks in [a_ns, b_ns): in 'keep'-Fenstern voll, sonst in Zeit-Buckets (OHLC, Menge, Delta)."""
    t, p, v, s = T.t, T.p, T.v, T.s
    i0, i1 = np.searchsorted(t, [a_ns, b_ns], "left")
    t, p, v, s = t[i0:i1], p[i0:i1], v[i0:i1], s[i0:i1]
    full = np.zeros(len(t), bool)
    for lo, hi in keep:
        j0, j1 = np.searchsorted(t, [lo, hi], "left")
        full[j0:j1] = True
    tk = {"t": ((t[full] - a_ns) // MS).astype(np.int64).tolist(), "p": p[full].astype(np.int64).tolist(),
          "v": v[full].astype(np.int64).tolist(), "s": np.sign(s[full]).astype(np.int64).tolist()}
    rest = np.flatnonzero(~full)
    bk = {"t": [], "o": [], "h": [], "l": [], "c": [], "v": [], "d": []}
    if len(rest):
        span = max(1, int((t[rest[-1]] - t[rest[0]]) // NS))
        step = max(1, math.ceil(span / MAX_BUCKETS)) * NS
        key = (t[rest] - a_ns) // step
        cuts = np.flatnonzero(np.diff(key)) + 1
        for grp in np.split(rest, cuts):
            pp = p[grp]
            bk["t"].append(int((t[grp[0]] - a_ns) // MS)); bk["o"].append(int(pp[0])); bk["h"].append(int(pp.max()))
            bk["l"].append(int(pp.min())); bk["c"].append(int(pp[-1])); bk["v"].append(int(v[grp].sum()))
            bk["d"].append(int((np.sign(s[grp]) * v[grp]).sum()))
    return {"startMs": int(a_ns // MS), "endMs": int(b_ns // MS), "ticks": tk, "buckets": bk}


def et_hms(ns: int) -> str:
    from datetime import datetime, timezone
    from zoneinfo import ZoneInfo
    return datetime.fromtimestamp(ns / NS, tz=timezone.utc).astimezone(ZoneInfo("America/New_York")).strftime("%H:%M:%S.%f")[:-3]


def fill_index(t, k: int) -> int:
    f = k + 1
    while f < len(t) and t[f] < t[k] + LAT:
        f += 1
    return f


def own_exit(t, p, f, side, fill, stop, flat, tgt=None, be=False, trail=None, *, tv: float, fee: float):
    """Unabhaengige Tick-Schleife: Stop/Ziel/Flat, Break-even (MFE >= 1R, wirksam nach Latenz), Trailing nur nach BE."""
    path = [(int(t[f]), int(stop), "Start")]
    R = abs(fill - stop)
    be_trig = math.ceil(R - 1e-9) if be else None
    be_stop = fill + side * (math.ceil(2 * fee / tv - 1e-9) + 1)
    eff = []
    for (i_req, cand) in (trail or []):
        if i_req < f:
            continue
        ie = i_req + 1
        while ie < len(t) and t[ie] < t[i_req] + LAT:
            ie += 1
        eff.append((ie, int(cand)))
    eff.sort()
    q, pend, be_on, be_req, mfe = 0, [], False, None, 0
    for j in range(f + 1, len(p)):
        for x in [x for x in pend if x[0] <= j]:
            pend.remove(x); be_on = True
            if side * (x[1] - stop) > 0:
                stop = x[1]; path.append((int(t[j]), int(stop), "Break-even"))
        if be_on:
            while q < len(eff) and eff[q][0] <= j:
                if side * (eff[q][1] - stop) > 0:
                    stop = eff[q][1]; path.append((int(t[j]), int(stop), "Trailing"))
                q += 1
        if t[j] >= flat:
            return j, int(p[j]) - side, "flat_time", stop, path
        if side * (p[j] - stop) <= 0:
            return j, (min(stop, int(p[j])) if side > 0 else max(stop, int(p[j]))) - side, "stop", stop, path
        if tgt is not None and side * (p[j] - tgt) >= 1:
            return j, int(tgt), "target", stop, path
        mfe = max(mfe, side * (int(p[j]) - fill))
        if be_trig is not None and be_req is None and mfe >= be_trig:
            be_req = j; ie = j + 1
            while ie < len(t) and t[ie] < t[j] + LAT:
                ie += 1
            pend.append((ie, be_stop))
    j = len(p) - 1
    return j, int(p[j]) - side, "session_end", stop, path


def check_flags(eng: dict, own: dict) -> dict:
    c = {"fillZeit": own["fillTs"] == eng["fillTs"], "fillPreis": own["fillPx"] == eng["fillPx"],
         "ausstiegZeit": own["exitTs"] == eng["exitTs"], "ausstiegPreis": own["exitPx"] == eng["exitPx"],
         "grund": own["reason"] == eng["reason"], "netto": abs(own["netS1"] - eng["netS1"]) < 0.005}
    c["ok"] = all(c.values())
    return c


def write_trade(study: str, rec: dict) -> None:
    d = os.path.join(OUT, study)
    os.makedirs(d, exist_ok=True)
    tmp = os.path.join(d, rec["id"] + ".json.tmp")
    with open(tmp, "w", encoding="utf-8") as fh:
        json.dump(rec, fh, separators=(",", ":"))
    os.replace(tmp, os.path.join(d, rec["id"] + ".json"))


def write_index(study: str, title: str, rows: list[dict], note: str, key=None) -> None:
    d = os.path.join(OUT, study)
    os.makedirs(d, exist_ok=True)
    rows = sorted(rows, key=key or (lambda r: (r["day"], r["id"])))
    idx = {"study": study, "title": title, "createdUtc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()), "note": note,
           "trades": rows, "checkedOk": sum(1 for r in rows if r["checkOk"]), "count": len(rows)}
    tmp = os.path.join(d, "_index.json.tmp")
    with open(tmp, "w", encoding="utf-8") as fh:
        json.dump(idx, fh, ensure_ascii=False, separators=(",", ":"))
    os.replace(tmp, os.path.join(d, "_index.json"))


def index_row(rec: dict) -> dict:
    e = rec["execution"]
    return {"id": rec["id"], "day": rec["day"], "block": rec["block"], "rule": rec["rule"], "side": rec["side"],
            "netS1G": e["netS1G"], "netS1": e["netS1"], "reason": e["reason"], "checkOk": rec["check"]["ok"]}


def selections(rep: dict) -> list[tuple[str, str, str, str]]:
    """(Block-Label, Regel, von, bis): WF-OOS je Fold + Robustheit 2019/2020 mit der Regel aus Fold 3."""
    out = [(f"OOS {f['test'][0][:4]}" + (" H1" if f["test"][1].endswith("06-30") else ""), f["selected"], f["test"][0], f["test"][1])
           for f in rep["folds"] if f.get("selected")]
    if rep["folds"] and rep["folds"][-1].get("selected"):
        out.append(("Robustheit 2019", rep["folds"][-1]["selected"], "2019-05-06", "2019-12-31"))
        out.append(("Stress 2020", rep["folds"][-1]["selected"], "2020-01-01", "2020-12-31"))
    return out


# ------------------------------------------------------------------------------------------------ Studie 24
def export_s24(limit: int | None = None) -> None:
    import resource_guard as rgd
    import study24 as s
    tv, fee = b6._cost()
    sd = os.path.join(STATE, "study24")
    with open(os.path.join(sd, "study24_report.json"), encoding="utf-8") as fh:
        rep = json.load(fh)
    days = load_days(sd)
    byday = {d["day"]: i for i, d in enumerate(days)}
    absr1 = [abs(d["r"]["r1"]) if d.get("r") and d["r"].get("r1") is not None and np.isfinite(d["r"]["r1"]) else float("nan")
             for d in days]
    todo = []
    for block, rule, lo, hi in selections(rep):
        parts, lits = parse_rule(rule, s.FEATS)
        bi = s.BASES.index((parts[0], int(parts[1][2:])))
        for d in days:
            if lo <= d["day"] <= hi:
                for e in d["events"]:
                    if e["b"] == bi and bits_ok(e["bits"], lits, s.FEATS):
                        todo.append((block, rule, d["day"], e, int(parts[1][2:])))
    todo = todo[:limit] if limit else todo
    rows = []
    with rgd.ResearchGuard("export-trades-s24", "Trade-Export Studie 24 fuer das Dashboard") as g:
        for n, (block, rule, day, e, st) in enumerate(todo):
            g.check()
            i = byday[day]
            prev = days[i - 1]["day"] if i > 0 else None
            Tp = xm.load_ticks(g, "MNQ", prev) if prev else None
            pc = None
            if Tp is not None and Tp.n and s14.s7.prev_trading_day(day) == prev:
                v = xm.last_price_at(Tp.t, Tp.p, np.array([b6.et_ns(prev, 16, 0)], dtype=np.int64))[0]
                pc = int(v) if np.isfinite(v) else None
            del Tp
            T = xm.load_ticks(g, "MNQ", day)
            t, p = T.t, T.p
            side, k = int(e["f"]), int(e["k"])
            flat = b6.flat_ns(day)
            pts = {nm: (b6.et_ns(day, h, mi)) for nm, (h, mi) in {"p930": (9, 30), "p10": (10, 0), "p15": (15, 0), "p1530": (15, 30)}.items()}
            px = {nm: int(xm.last_price_at(t, p, np.array([x], dtype=np.int64))[0]) for nm, x in pts.items()}
            r1 = math.log(px["p10"] / pc) if pc else None
            r12 = math.log(px["p1530"] / px["p15"]); r1rth = math.log(px["p10"] / px["p930"])
            h = [x for x in absr1[max(0, i - 20):i] if np.isfinite(x)]
            med = float(np.median(h)) if len(h) >= 10 else None
            eng_r = s._run(T, k, side, st, flat, tv, fee)
            f = fill_index(t, k)
            fill = int(p[f]) + side
            stop0 = fill - side * st
            j, xpx, why, stop_last, path = own_exit(t, p, f, side, fill, stop0, flat, tv=tv, fee=fee)
            gross = side * (xpx - fill)
            eng = {"fillTs": int(t[eng_r["fill_i"]] // MS), "fillPx": int(eng_r["fill"]), "exitTs": int(t[eng_r["exit_i"]] // MS),
                   "exitPx": int(eng_r["exit"]), "reason": eng_r["reason"], "netS1": round(float(eng_r["net"]), 2)}
            own = {"fillTs": int(t[f] // MS), "fillPx": fill, "exitTs": int(t[j] // MS), "exitPx": int(xpx), "reason": why,
                   "netS1": round(gross * tv - 2 * fee, 2)}
            chk = check_flags(eng, own)
            chk["engineEqualsStored"] = abs(eng_r["net"] - e["res"][0]) < 1e-6
            chk["ok"] = chk["ok"] and chk["engineEqualsStored"]
            a_ns = b6.et_ns(day, 15, 28)
            b_ns = min(int(t[eng_r["exit_i"]]) + 2 * MIN, b6.et_ns(day, 16, 0))
            keep = [(int(t[k]) - FULL_PRE, int(t[f]) + FULL_POST), (int(t[eng_r["exit_i"]]) - EXIT_PRE, int(t[eng_r["exit_i"]]) + EXIT_POST)]
            sig_name = rule.split("|")[0]
            rid = f"{day}_{sig_name}_SL{st}"
            rec = {"id": rid, "study": "STUDY24", "day": day, "block": block, "rule": rule, "side": side,
                   "tickSize": tick_size_cfg(), "tickValue": tv, "feePerSide": fee, "creditTicksRT": float(s.CREDIT_RT),
                   "overview": minute_line(t, p, day), "fp": minute_footprint(T, day), "tape": tape(T, a_ns, b_ns, keep),
                   "levels": ([{"label": "Vortagesschluss 16:00", "px": pc}] if pc else []) +
                             [{"label": "09:30", "px": px["p930"]}, {"label": "15:00", "px": px["p15"]}],
                   "windows": [{"label": "r1 (Vortag 16:00 bis 10:00)", "fromMs": int(b6.et_ns(day, 9, 30) // MS), "toMs": int(pts["p10"] // MS)},
                               {"label": "r12 (15:00 bis 15:30)", "fromMs": int(pts["p15"] // MS), "toMs": int(pts["p1530"] // MS)},
                               {"label": "Trade (15:30 bis 15:59)", "fromMs": int(pts["p1530"] // MS), "toMs": int(flat // MS)}],
                   "signal": [
                       ["Regel", rule],
                       ["Richtung", "Long" if side > 0 else "Short"],
                       ["r1 = ln(10:00 / Vortagesschluss)", None if r1 is None else round(r1 * 100, 3), "%"],
                       ["r12 = ln(15:30 / 15:00)", round(r12 * 100, 3), "%"],
                       ["r1 RTH = ln(10:00 / 09:30)", round(r1rth * 100, 3), "%"],
                       ["|r1| Median 20 Vortage", None if med is None else round(med * 100, 3), "%"],
                       ["hv (|r1| >= Median)", bool(e["bits"] & 1)],
                       ["day_f (Tag in Trade-Richtung)", bool(e["bits"] & 2)],
                       ["Informationsstand", "<= 15:30:00 ET"]],
                   "execution": {"decisionTs": int(t[k] // MS), "decisionPx": int(p[k]), "fillTs": eng["fillTs"], "fillPx": eng["fillPx"],
                                 "fillTradePx": int(p[eng_r["fill_i"]]), "latencyMs": round((int(t[eng_r["fill_i"]]) - int(t[k])) / MS, 1),
                                 "stop0": int(eng_r["stop0"]), "target": None, "stopPath": [[int(a // MS), int(b), c] for a, b, c in path], "exitTs": eng["exitTs"],
                                 "exitPx": eng["exitPx"], "exitTradePx": int(p[eng_r["exit_i"]]), "reason": eng["reason"],
                                 "gross": int(eng_r["gross"]), "netS1": eng["netS1"],
                                 "netS1G": round(eng["netS1"] + float(s.CREDIT_RT) * tv, 2), "flatMs": int(flat // MS)},
                   "own": own, "check": chk}
            write_trade("STUDY24", rec); rows.append(index_row(rec))
            del T
            if n % 20 == 0:
                print(f"[s24] {n + 1}/{len(todo)} {day} ok={chk['ok']}", flush=True)
    write_index("STUDY24", "Studie 24 - Intraday-Momentum (letzte halbe Stunde)", rows,
                "WF-OOS-Trades der je Fold gewaehlten Regel und Robustheit 2019/2020 (Regel aus Fold 3). Unabhaengig nachgerechnet.")
    print("S24_DONE", len(rows), sum(1 for r in rows if r["checkOk"]), flush=True)


# ------------------------------------------------------------------------------------------------ Studie 23
def export_s23(limit: int | None = None) -> None:
    import resource_guard as rgd
    import study23 as s
    tv, fee = b6._cost()
    sd = os.path.join(STATE, "study23")
    with open(os.path.join(sd, "study23_report.json"), encoding="utf-8") as fh:
        rep = json.load(fh)
    days = load_days(sd)
    byday = {d["day"]: i for i, d in enumerate(days)}
    todo = []
    for block, rule, lo, hi in selections(rep):
        parts, lits = parse_rule(rule, s.FEATS)
        o, g_, st, ex = int(parts[0][2:]), parts[1], parts[2], parts[3]
        bi = s.BASES.index((o, g_, st)); xi = s.EXS.index(ex)
        for d in days:
            if lo <= d["day"] <= hi:
                for e in d["events"]:
                    if e["b"] == bi and bits_ok(e["bits"], lits, s.FEATS) and e["res"][xi] is not None:
                        todo.append((block, rule, d["day"], e, (o, g_, st, ex, xi)))
    todo = todo[:limit] if limit else todo
    rows = []
    with rgd.ResearchGuard("export-trades-s23", "Trade-Export Studie 23 fuer das Dashboard") as g:
        for n, (block, rule, day, e, (o, g_, st, ex, xi)) in enumerate(todo):
            g.check()
            i = byday[day]
            prev = days[i - 1]["day"] if i > 0 else None
            hvn = []
            if prev:
                Tp = xm.load_ticks(g, "MNQ", prev)
                sm = s.day_summary(Tp) if Tp.n else {}
                hvn = [[int(a), int(b)] for a, b in (sm.get("hvn") or [])] if sm else []
                del Tp
            T = xm.load_ticks(g, "MNQ", day)
            t, p = T.t, T.p
            side, k, sp = int(e["f"]), int(e["k"]), int(e["sp"])
            lv = e["lv"]; flat = b6.flat_ns(day); t0 = b6.et_ns(day, 9, 30)
            trail = None
            if ex.startswith("BE_"):
                B1 = s14.Bars(T, s14.time_ids(T, t0, s.ABS_BAR_MIN), False)
                thr1 = s14.roll_thr(B1.cn, B1.cs, B1.css, None, s.ABS_L, s.ABS_K)
                trail = {"BE_SW": lambda: s.trail_swing(t, p, t0, side, int(t[k]), flat),
                         "BE_ABS": lambda: s.trail_absorption(T, t0, side, int(t[k]), flat, (B1, thr1)),
                         "BE_VA": lambda: s.trail_va(t, p, T.v, t0, side, int(t[k]), flat)}[ex]()
            kw = {"R2": dict(target="R2"), "EOD": {}, "BE_SW": dict(be_r=1.0), "BE_ABS": dict(be_r=1.0), "BE_VA": dict(be_r=1.0)}[ex]
            eng_r = s.run_variant(T, k, side, sp, flat, tv, fee, trail_events=trail, **kw)
            f = fill_index(t, k)
            fill = int(p[f]) + side
            tgt = fill + side * max(1, math.ceil(2.0 * abs(fill - sp) - 1e-9)) if ex == "R2" else None
            j, xpx, why, stop_last, path = own_exit(t, p, f, side, fill, sp, flat, tgt=tgt, be=ex.startswith("BE_"),
                                                     trail=trail, tv=tv, fee=fee)
            gross = side * (xpx - fill)
            eng = {"fillTs": int(t[eng_r["fill_i"]] // MS), "fillPx": int(eng_r["fill"]), "exitTs": int(t[eng_r["exit_i"]] // MS),
                   "exitPx": int(eng_r["exit"]), "reason": eng_r["reason"], "netS1": round(float(eng_r["net"]), 2)}
            own = {"fillTs": int(t[f] // MS), "fillPx": fill, "exitTs": int(t[j] // MS), "exitPx": int(xpx), "reason": why,
                   "netS1": round(gross * tv - 2 * fee, 2)}
            chk = check_flags(eng, own)
            chk["stopVerlauf"] = int(stop_last) == int(eng_r["stop_last"])
            chk["engineEqualsStored"] = abs(eng_r["net"] - e["res"][xi][0]) < 1e-6
            chk["ok"] = chk["ok"] and chk["stopVerlauf"] and chk["engineEqualsStored"]
            a_ns = t0 - 5 * MIN
            b_ns = min(int(t[eng_r["exit_i"]]) + 5 * MIN, b6.et_ns(day, 16, 0))
            keep = [(int(t[e["kt"]]) - 15 * NS, int(t[e["kt"]]) + 15 * NS), (int(t[k]) - FULL_PRE, int(t[f]) + FULL_POST),
                    (int(t[eng_r["exit_i"]]) - EXIT_PRE, int(t[eng_r["exit_i"]]) + EXIT_POST)]
            ctx = days[i].get("ctx") or {}
            rid = f"{day}_OR{o}-{g_}-{st}-{ex}"
            rec = {"id": rid, "study": "STUDY23", "day": day, "block": block, "rule": rule, "side": side,
                   "tickSize": tick_size_cfg(), "tickValue": tv, "feePerSide": fee, "creditTicksRT": float(s15_credit()),
                   "overview": minute_line(t, p, day), "fp": minute_footprint(T, day), "tape": tape(T, a_ns, b_ns, keep),
                   "levels": [{"label": f"OR{o}-Hoch", "px": int(lv["orh"])}, {"label": f"OR{o}-Tief", "px": int(lv["orl"])},
                              {"label": "Retest-Kante", "px": int(lv["orh"] if side > 0 else lv["orl"])}],
                   "zones": [{"label": "HVN Vortag", "lo": a, "hi": b} for a, b in hvn],
                   "windows": [{"label": f"Opening Range {o} min", "fromMs": int(t0 // MS), "toMs": int((t0 + o * MIN) // MS)}],
                   "signal": [
                       ["Regel", rule],
                       ["Richtung", "Long" if side > 0 else "Short"],
                       ["OR-Spanne", int(lv["rng"]), "Ticks"],
                       ["Toleranz Retest", int(e.get("tol", 0)), "Ticks"],
                       ["Retest-Beruehrung", et_hms(int(t[e["kt"]])) + " ET"],
                       ["dtrend (Tages-Trend in Richtung)", bool(e["bits"] & 1)],
                       ["pre_agg (Bubble vor Ausbruch)", bool(e["bits"] & 2)],
                       ["hvn_clear (kein HVN im Weg)", bool(e["bits"] & 4)],
                       ["brk_mom (Ausbruchs-Delta)", bool(e["bits"] & 8)],
                       ["Delta-Schwellen (20 Vortage)", f"dq90 {round(ctx.get('dq90', 0))} / dq97 {round(ctx.get('dq97', 0))} / Bubble {round(ctx.get('sq999', 0))}"]],
                   "execution": {"decisionTs": int(t[k] // MS), "decisionPx": int(p[k]), "fillTs": eng["fillTs"], "fillPx": eng["fillPx"],
                                 "fillTradePx": int(p[eng_r["fill_i"]]), "latencyMs": round((int(t[eng_r["fill_i"]]) - int(t[k])) / MS, 1),
                                 "stop0": sp, "target": tgt, "stopPath": [[int(a // MS), int(b), c] for a, b, c in path], "exitTs": eng["exitTs"], "exitPx": eng["exitPx"],
                                 "exitTradePx": int(p[eng_r["exit_i"]]), "reason": eng["reason"], "gross": int(eng_r["gross"]),
                                 "netS1": eng["netS1"], "netS1G": round(eng["netS1"] + float(s15_credit()) * tv, 2), "flatMs": int(flat // MS)},
                   "own": own, "check": chk}
            write_trade("STUDY23", rec); rows.append(index_row(rec))
            del T
            if n % 10 == 0:
                print(f"[s23] {n + 1}/{len(todo)} {day} ok={chk['ok']}", flush=True)
    write_index("STUDY23", "Studie 23 - Opening-Range-Retest mit Trailing", rows,
                "WF-OOS-Trades der je Fold gewaehlten Regel und Robustheit 2019/2020 (Regel aus Fold 3). Unabhaengig nachgerechnet.")
    print("S23_DONE", len(rows), sum(1 for r in rows if r["checkOk"]), flush=True)


def s15_credit() -> float:
    import study15 as s15
    return float(s15.G26_CREDIT_TICKS_RT)


# ------------------------------------------------------------------------------------------------ Studie 25
S25_STUDY = "STUDY25"
S25_TITLE = "Studie 25 - strenge Abfolge Retest -> Absorption -> Aggression (4RxV)"
S25_BARS_PRE, S25_BARS_POST = 45, 12          # 4RxV-Fenster: Kerze j-45 bis Ausstiegskerze + 12
S25_STAT_PRE, S25_STAT_POST = 3, 4            # Setup-Kerzen j-3 .. g+4 (volle Ticks, Statistikleiste im Dashboard)
S25_TRADE_FULL_MAX = 80_000                   # Fill bis Ausstieg als volle Ticks, wenn hoechstens so viele Trades dazwischen
S25_STOP_WIN = 30 * NS                        # sonst volle Ticks +- 30 s um jede Stop-Aenderung
S25_EXIT_NAME = {"X1": "X1 Trailing an gebrochener Struktur", "X2": "X2 Trailing an Orderflow-Zone", "X3": "X3 Ziel 2 R"}
S25_CAT_ORDER = {"WF": 0, "GE": 1}


def _fin(x, nd: int = 3):
    return None if x is None or not np.isfinite(x) else round(float(x), nd)


def tick_size_cfg() -> float:
    with open(os.path.join(HERE, "..", "..", "config", "instruments", "mnq.example.json"), encoding="utf-8") as fh:
        return float(json.load(fh)["tickSize"])


def s25_rule(s, name: str) -> tuple[tuple, tuple]:
    """'X1|ALL|st5&vol' -> (Merkmalsindizes, (Ausstieg, Session-Satz)) in study25-Notation; Rueckweg ueber study25.name geprueft."""
    ex, st, ft = name.split("|")
    feats = () if ft in ("", "ohneFilter") else tuple(sorted(s.FEATS.index(x) for x in ft.split("&")))
    combo = (s.EXITS.index(ex), s.SETS.index(st))
    if s.name(feats, combo) != name:
        raise ValueError(f"Regel {name} nicht eindeutig lesbar")
    return feats, combo


def s25_refs(s, sub: str, lo: str, hi: str, tab: dict) -> list[tuple[str, dict]]:
    """Zeilen von study25.load_table -> (Tag, gespeichertes Ereignis) in derselben Reihenfolge (je Tag stabil nach ts sortiert)."""
    refs = []
    for d in s14._load(s.OUT, sub):
        if lo <= d["day"] <= hi:
            refs += [(d["day"], r) for r in sorted(d["events"], key=lambda e: e["ts"])]
    if len(refs) != len(tab["ts"]):
        raise RuntimeError(f"{sub}: {len(refs)} Ereignisse != Tabelle {len(tab['ts'])}")
    for q, (day, r) in enumerate(refs):
        if (r["ts"], r["f"], r["pl"], day) != (int(tab["ts"][q]), int(tab["f"][q]), int(tab["pl"][q]), tab["days"][tab["dayi"][q]]):
            raise RuntimeError(f"{sub}: Zeile {q} passt nicht zur Tabelle")
    return refs


def s25_selection(s, rep: dict, tv: float) -> list[dict]:
    """Genau die Trades, die die Varianten nehmen (study25.select_idx: keine Ueberschneidung, hoechstens 5 je Tag, nur echte Zonen):
    (a) WF-OOS je Fold mit der gewaehlten Regel + Robustheit 2019/Stress 2020 mit lastSelection (wie report_core),
    (b) alle Trades der Grundeinstellung X1|ALL|ohneFilter (2019-05 bis 2024-06). Anzahl und Netto muessen dem Bericht entsprechen."""
    tab = s.load_table(s.OUT, "dev", tv, s.DEV[0], s.DEV[1])
    rob = s.load_table(s.OUT, "rob", tv, s.ROB[0][0], s.ROB[1][1])
    refs = {"dev": s25_refs(s, "dev", s.DEV[0], s.DEV[1], tab), "rob": s25_refs(s, "rob", s.ROB[0][0], s.ROB[1][1], rob)}
    out: list[dict] = []

    def take(cat, label_of, rule_name, sub, tb, idx, combo, want_n, want_net):
        n = len(idx); net = float(tb["net"][idx, combo[0]].sum()) if n else 0.0
        if n != want_n or abs(net - float(want_net)) > 0.011:
            raise RuntimeError(f"{rule_name} ({sub}): Auswahl {n} Trades / {net:.2f} USD != Bericht {want_n} / {want_net}")
        for q in idx:
            day, ev = refs[sub][int(q)]
            if ev["pl"] or ev["res"][combo[0]] is None:
                raise RuntimeError(f"{day}: Placebo oder fehlendes Ergebnis in der Auswahl")
            out.append({"cat": cat, "block": label_of(day), "rule": rule_name, "day": day, "ev": ev, "xi": combo[0]})

    days = np.array(tab["days"])
    for f in rep["folds"]:
        if not f.get("selected"):
            continue
        rule, combo = s25_rule(s, f["selected"])
        ted = np.flatnonzero((days >= f["test"][0]) & (days <= f["test"][1]))
        lab = f"OOS {f['test'][0][:4]}" + (" H1" if f["test"][1].endswith("06-30") else "")
        take("WF", lambda d, lab=lab: lab, f["selected"], "dev", tab, s.select_idx(tab, ted, rule, combo), combo,
             f["oos"]["trades"], f["oos"]["net"])
    robrep = rep.get("robust_2019_2020") or {}
    last = rep.get("lastSelection")
    if last and robrep:
        rule, combo = s25_rule(s, last)
        sr = robrep["selectedFold3"]
        if sr.get("config") != last:
            raise RuntimeError(f"Robustheit: Bericht nennt {sr.get('config')}, lastSelection {last}")
        take("WF", lambda d: "Robustheit 2019" if d < "2020-01-01" else "Stress 2020", last, "rob", rob,
             s.select_idx(rob, np.arange(rob["nDays"]), rule, combo), combo, sr["trades"], sr["netS1"])
    dname = s.name((), s.DEFAULT)
    if robrep:
        ref = robrep["allNoFilter"][dname]
        take("GE", lambda d: f"Grundeinstellung {d[:4]}", dname, "rob", rob, s.select_idx(rob, np.arange(rob["nDays"]), (), s.DEFAULT),
             s.DEFAULT, ref["trades"], ref["netS1"])
    ref = rep["allNoFilter_DEV"][dname]
    take("GE", lambda d: f"Grundeinstellung {d[:4]}" + (" H1" if d >= "2024-01-01" else ""), dname, "dev", tab,
         s.select_idx(tab, np.arange(tab["nDays"]), (), s.DEFAULT), s.DEFAULT, ref["trades"], ref["netS1"])
    return out


def s25_same(x, y) -> bool:
    """Rekursiver Vergleich gespeicherter Tag <-> Nachrechnung (Gleitkomma bis 1e-9, sonst exakt)."""
    if isinstance(x, dict) and isinstance(y, dict):
        return set(x) == set(y) and all(s25_same(x[k], y[k]) for k in x)
    if isinstance(x, (list, tuple)) and isinstance(y, (list, tuple)):
        return len(x) == len(y) and all(s25_same(u, v) for u, v in zip(x, y))
    if isinstance(x, float) or isinstance(y, float):
        if x is None or y is None:
            return False
        if math.isnan(x) and math.isnan(y):
            return True
        return x == y or abs(x - y) < 1e-9
    return x == y


def s25_day_equal(res: dict, stored: dict) -> bool:
    return (s25_same(res["events"], stored["events"]) and s25_same(dict(res["counts"]), dict(stored["counts"]))
            and res.get("nBars") == stored.get("nBars", res.get("nBars")))


def s25_st_bands(s, T, s0: int) -> list[tuple[int, int, float | None]]:
    """5-min-SuperTrend der Engine (Richtung aus study25.supertrend) plus Band wie Pine (gleiche Formel, nur Anzeige):
    -> [(Kerzenende ns, Richtung, Band)]; die Richtungen der Nachrechnung muessen der Engine entsprechen."""
    ends, dirs = s.supertrend(T, s0)
    if T.n == 0 or len(ends) == 0:
        return []
    key = (T.t - s0) // (5 * MIN)
    st = np.concatenate(([0], np.flatnonzero(np.diff(key)) + 1)); en = np.concatenate((st[1:], [T.n])) - 1
    h = np.maximum.reduceat(T.p, st).astype(float); lo = np.minimum.reduceat(T.p, st).astype(float); c = T.p[en].astype(float)
    m = len(st); n = s.ST_N; mult = s.ST_MULT
    up = np.full(m, np.nan); dn = np.full(m, np.nan); d = np.zeros(m, np.int64)
    if m >= n:
        tr = np.empty(m); tr[0] = h[0] - lo[0]
        tr[1:] = np.maximum(h[1:] - lo[1:], np.maximum(np.abs(h[1:] - c[:-1]), np.abs(lo[1:] - c[:-1])))
        atr = np.full(m, np.nan); atr[n - 1] = tr[:n].mean()
        for i in range(n, m):
            atr[i] = (atr[i - 1] * (n - 1) + tr[i]) / n
        trend = 1
        for i in range(n - 1, m):
            hl2 = (h[i] + lo[i]) / 2; u = hl2 - mult * atr[i]; w_ = hl2 + mult * atr[i]
            up1 = u if np.isnan(up[i - 1]) else up[i - 1]; dn1 = w_ if np.isnan(dn[i - 1]) else dn[i - 1]
            up[i] = max(u, up1) if c[i - 1] > up1 else u; dn[i] = min(w_, dn1) if c[i - 1] < dn1 else w_
            if trend == -1 and c[i] > dn1:
                trend = 1
            elif trend == 1 and c[i] < up1:
                trend = -1
            d[i] = trend
    if not np.array_equal(d, dirs) or not np.array_equal(s0 + (key[st] + 1) * 5 * MIN, ends):
        raise RuntimeError("SuperTrend-Nachrechnung weicht von study25.supertrend ab")
    return [(int(ends[i]), int(dirs[i]), None if dirs[i] == 0 else round(float(up[i] if dirs[i] > 0 else dn[i]), 3)) for i in range(m)]


def own_x1_events(rlo, rhi, c, dec, side: int, g: int) -> list[tuple[int, int]]:
    """Unabhaengig: X1-Anforderungen nach Protokoll (Swing m bestaetigt mit Schluss von m+1; Kerze b ab g+1 schliesst ueber dem
    vor b bekannten Swing-Hoch -> Stop-Kandidat letztes Swing-Tief - 1; Anforderung = brechender Trade; Ende an offener Kerze)."""
    n = len(rlo); out = []; cur_h = cur_l = None
    for b in range(n):
        if b >= g + 1:
            if dec[b] < 0:
                break
            if cur_h is not None and cur_l is not None:
                if side > 0 and c[b] > cur_h:
                    out.append((int(dec[b]), int(cur_l) - 1))
                if side < 0 and c[b] < cur_l:
                    out.append((int(dec[b]), int(cur_h) + 1))
        m = b - 1                                   # mit dem Schluss von b ist Swing m = b - 1 bestaetigt
        if 1 <= m and m + 1 < n:
            if rhi[m] > rhi[m - 1] and rhi[m] > rhi[m + 1]:
                cur_h = rhi[m]
            if rlo[m] < rlo[m - 1] and rlo[m] < rlo[m + 1]:
                cur_l = rlo[m]
    return out


def own_exit_v2(t, p, k: int, side: int, stop0: int, flat: int, tv: float, fee: float, target_r=None, be_r: float = 1.0,
                trail=None) -> dict | None:
    """Unabhaengige Tick-Schleife nach STUDY25_PROTOKOLL (Positionsmanager v2) ohne Engine-Code: Markt erster Trade >= t_k + 100 ms
    (+1 Tick); Fill jenseits des Stops -> sofort raus; je Trade: wirksame Stop-Aenderungen (BE, danach Trailing), Flat, Stop (sweep:
    schlechtester Preis aus Stop und allen Trades mit demselben Zeitstempel, dann 1 Tick), Ziel >= 1 Tick durch, MFE >= 1 R -> BE-Anforderung."""
    n = len(t)

    def eff(i: int) -> int:                         # erster Trade mit Zeit >= t_i + 100 ms (und Index > i)
        return max(int(np.searchsorted(t, int(t[i]) + LAT, "left")), i + 1)

    f = eff(k)
    kf = int(np.searchsorted(t, flat, "left"))
    if f >= n or kf <= f:
        return None
    end = min(n, kf + 1)
    while end < n and t[end] == t[end - 1]:
        end += 1
    tl = t[f:end].tolist(); pl = p[f:end].tolist(); m = len(tl)
    fill = int(pl[0]) + side; stop = int(stop0)
    path = [(int(tl[0]), stop, "Start")]

    def sweep(jl: int, stp: int) -> int:
        e2 = jl
        while e2 < m and tl[e2] == tl[jl]:
            e2 += 1
        seg = pl[jl:e2]
        return (min(min(seg), stp) - 1) if side > 0 else (max(max(seg), stp) + 1)

    def done(jl, px, why):
        return {"fill_i": f, "fill": fill, "exit_i": f + jl, "exit": int(px), "reason": why, "stop_last": stop, "path": path}

    if side * (fill - stop) <= 0:
        return done(0, sweep(0, stop), "stop_at_fill")
    R = abs(fill - stop)
    tgt = fill + side * int(math.ceil(target_r * R - 1e-9)) if target_r else None
    be_trig = int(math.ceil(be_r * R - 1e-9)); be_stop = fill + side * (int(math.ceil(2 * fee / tv - 1e-9)) + 1)
    trl = sorted((eff(i), int(cv)) for i, cv in (trail or []) if i >= f)
    q = 0; be_at = None; be_on = False; mfe = 0
    for jl in range(1, m):
        j = f + jl
        if be_at is not None and not be_on and be_at <= j:
            be_on = True
            if side * (be_stop - stop) > 0:
                stop = be_stop; path.append((int(tl[jl]), stop, "Break-even"))
        if be_on:
            while q < len(trl) and trl[q][0] <= j:
                if side * (trl[q][1] - stop) > 0:
                    stop = trl[q][1]; path.append((int(tl[jl]), stop, "Trailing"))
                q += 1
        px = pl[jl]
        if tl[jl] >= flat:
            return done(jl, px - side, "flat_time")
        if side * (px - stop) <= 0:
            return done(jl, sweep(jl, stop), "stop")
        if tgt is not None and side * (px - tgt) >= 1:
            return done(jl, tgt, "target")
        mfe = max(mfe, side * (px - fill))
        if be_at is None and mfe >= be_trig:
            be_at = eff(j)
    return {"fill_i": f, "fill": fill, "exit_i": n - 1, "exit": int(p[n - 1]) - side, "reason": "session_end", "stop_last": stop,
            "path": path}


def tape_s25(T, a_ns: int, b_ns: int, keep: list[tuple[int, int]], bar_i0: np.ndarray):
    """Wie tape(), aber Buckets mit explizitem stepMs und nie ueber eine 4RxV-Kerzengrenze oder eine Lücke (volle Ticks dazwischen)
    hinweg - so ist jede Kerze aus vollen Ticks plus abgeschlossenen Buckets kausal und ohne Vermischung nachbaubar.
    -> (Tape, globale Indizes der vollen Ticks, globaler erster Index je Bucket)."""
    t, p, v, s_ = T.t, T.p, T.v, T.s
    i0, i1 = (int(x) for x in np.searchsorted(t, [a_ns, b_ns], "left"))
    gidx = np.arange(i0, i1, dtype=np.int64); tt = t[i0:i1]
    full = np.zeros(i1 - i0, bool)
    for lo, hi in keep:
        j0, j1 = np.searchsorted(tt, [lo, hi], "left")
        full[j0:j1] = True
    fi = gidx[full]
    tk = {"t": ((t[fi] - a_ns) // MS).astype(np.int64).tolist(), "p": p[fi].astype(np.int64).tolist(),
          "v": v[fi].astype(np.int64).tolist(), "s": np.sign(s_[fi]).astype(np.int64).tolist()}
    rest = gidx[~full]
    bk = {"t": [], "o": [], "h": [], "l": [], "c": [], "v": [], "d": []}
    bfirst = np.zeros(0, np.int64); step = NS
    if len(rest):
        span = max(1, int((t[rest[-1]] - t[rest[0]]) // NS))
        step = max(1, math.ceil(span / MAX_BUCKETS)) * NS
        key = (t[rest] - a_ns) // step
        bar = np.searchsorted(bar_i0, rest, "right")
        brk = np.flatnonzero((np.diff(key) != 0) | (np.diff(bar) != 0) | (np.diff(rest) != 1)) + 1
        st = np.r_[0, brk].astype(np.int64); en = np.r_[brk, len(rest)].astype(np.int64)
        pr = p[rest].astype(np.int64); vr = v[rest].astype(np.int64); dr = np.sign(s_[rest]).astype(np.int64) * vr
        bk = {"t": ((t[rest[st]] - a_ns) // MS).astype(np.int64).tolist(), "o": pr[st].tolist(),
              "h": np.maximum.reduceat(pr, st).tolist(), "l": np.minimum.reduceat(pr, st).tolist(), "c": pr[en - 1].tolist(),
              "v": np.add.reduceat(vr, st).tolist(), "d": np.add.reduceat(dr, st).tolist()}
        bfirst = rest[st]
    bk["stepMs"] = int(step // MS)
    return {"startMs": int(a_ns // MS), "endMs": int(b_ns // MS), "ticks": tk, "buckets": bk}, fi, bfirst


def s25_zone_start(s, B, zones: list, e: dict) -> int | None:
    """Gueltigkeitsbeginn der Zone, aus der das Setup stammt (erste Zone gleicher Art/Grenzen, die genau dieses (g, Seite) liefert)."""
    cand = [z for z in zones if (z[0], int(z[1]), int(z[2])) == (e["zk"], int(e["zlo"]), int(e["zhi"]))]
    for kind, lo, hi, ton, single in cand:
        j0 = int(np.searchsorted(B.t0, ton, "left"))
        for jj, sd in s.zone_retests(B.rlo, B.rhi, j0, lo, hi, single):
            r = s.sequence(B, jj, sd, lo, hi)
            if r is not None and sd == e["f"] and r[1] == e["g"]:
                return int(ton)
    return min((int(z[3]) for z in cand), default=None)


def s25_record(s, c: dict, it: dict, tv: float, fee: float, TS: float) -> dict:
    """Ein Trade (gespeichertes Ereignis + Ausstieg): Engine neu, unabhaengige Tick-Schleife, 4RxV-Fenster, Tape, Kontext."""
    T, B, day, w = c["T"], c["B"], c["day"], c["w"]
    t, p = T.t, T.p
    e_st, xi = it["ev"], it["xi"]; x = s.EXITS[xi]
    e = c["events"].get((int(e_st["k"]), int(e_st["f"])))
    if e is None:
        raise RuntimeError(f"{day}: Ereignis k={e_st['k']} nicht in der Nachrechnung")
    side, k, g, a, j = (int(e[q]) for q in ("f", "k", "g", "a", "j"))
    blk = s.BLOCKS[e["blk"]]; flat = int(w["flat"][blk])
    h15 = [(lo, hi, ton) for (kk, lo, hi, ton, sg) in c["zones"] if kk == "H15"]
    trail = (s.x1_events(B, side, g, c["struct"]) if x == "X1" else
             s.x2_events(T, B, side, g, B.ha_bar(side), h15) if x == "X2" else None)
    eng = s.manage_v2(t, p, k, side, flat, tv, fee, stop0=e["stop0"], target_r=s.TARGET_R if x == "X3" else None, trail_events=trail)
    if eng is None:
        raise RuntimeError(f"{day}: Engine liefert keinen Trade fuer k={k}")
    r_st = e_st["res"][xi]
    eng_eq = (abs(float(eng["net"]) - float(r_st[0])) < 1e-9 and int(t[eng["fill_i"]]) == int(r_st[1])
              and int(t[eng["exit_i"]]) == int(r_st[2]) and int(eng["gross"]) == int(r_st[3]) and eng["reason"] == r_st[4])
    own = own_exit_v2(t, p, k, side, int(e["stop0"]), flat, tv, fee, target_r=s.TARGET_R if x == "X3" else None, be_r=s.BE_R,
                      trail=trail)
    own_net = side * (own["exit"] - own["fill"]) * tv - 2 * fee if own else float("nan")
    t_k, t_f, t_x = int(t[k]), int(t[eng["fill_i"]]), int(t[eng["exit_i"]])
    chk = {"fillZeit": bool(own and own["fill_i"] == eng["fill_i"]), "fillPreis": bool(own and own["fill"] == eng["fill"]),
           "ausstiegZeit": bool(own and own["exit_i"] == eng["exit_i"]), "ausstiegPreis": bool(own and own["exit"] == eng["exit"]),
           "grund": bool(own and own["reason"] == eng["reason"]), "netto": bool(own and abs(own_net - float(eng["net"])) < 0.005),
           "stopVerlauf": bool(own and own["stop_last"] == eng["stop_last"]),
           "stopPfad": bool(own and [tuple(z) for z in own["path"]] == [(int(a_), int(b_), c_) for a_, b_, c_ in eng["path"]])}
    if x == "X1":
        chk["trailStruktur"] = (own_x1_events(B.rlo.tolist(), B.rhi.tolist(), B.c.tolist(), B.dec.tolist(), side, g)
                                == [(int(i_), int(c_)) for i_, c_ in trail])
    chk["engineEqualsStored"] = bool(eng_eq)
    chk["tagGleichGespeichert"] = bool(c["day_ok"])
    chk["ok"] = all(chk.values())

    # ---- 4RxV-Fenster und Tape
    def bar_end(b: int) -> int:                      # Zeit des brechenden Trades (offene Kerze: letzter eigener Trade + 1 ns)
        return int(t[B.dec[b]]) if B.dec[b] >= 0 else int(t[B.i1[b]]) + 1
    b_lo = max(0, j - S25_BARS_PRE)
    b_ex = int(np.searchsorted(B.i0, eng["exit_i"], "right")) - 1
    b_hi = min(B.n - 1, b_ex + S25_BARS_POST)
    a_ns = (min(int(B.t0[b_lo]), t_k - 10 * MIN) // MIN) * MIN
    b_ns = max(min(b6.et_ns(day, 16, 0), max(bar_end(b_hi) + 1, t_x + 5 * MIN)), t_x + MIN)
    while b_hi > b_lo and int(B.t0[b_hi]) >= b_ns:
        b_hi -= 1
    s0b, s1b = max(b_lo, j - S25_STAT_PRE), min(b_hi, g + S25_STAT_POST)
    keep = [(int(B.t0[s0b]) - 5 * NS, max(bar_end(s1b) + 1, t_f + 90 * NS)), (t_k - 60 * NS, t_f + 90 * NS)]
    if eng["exit_i"] - eng["fill_i"] <= S25_TRADE_FULL_MAX:
        keep.append((t_f, t_x + 1))
    else:
        keep += [(int(ts_) - S25_STOP_WIN, int(ts_) + S25_STOP_WIN) for ts_, _, _ in eng["path"][1:]]
    keep.append((t_x - EXIT_PRE, t_x + EXIT_POST))
    tp, fi, bfirst = tape_s25(T, a_ns, b_ns, keep, B.i0)
    rb = []
    for b in range(b_lo, b_hi + 1):
        i0b, i1b = int(B.i0[b]), int(B.i1[b])
        cpl, cvl = B.cells(1, b); cps, cvs = B.cells(-1, b)
        rb.append({"b": b, "o": int(B.o[b]), "h": int(B.h[b]), "l": int(B.l[b]), "c": int(B.c[b]), "rlo": int(B.rlo[b]), "rhi": int(B.rhi[b]),
                   "t0Ms": int(B.t0[b]) // MS, "t1Ms": int(t[B.dec[b]]) // MS if B.dec[b] >= 0 else None,
                   "delta": int(B.delta[b]), "dMin": int(B.dmin[b]), "dMax": int(B.dmax[b]), "vol": int(B.vol[b]),
                   "qd": _fin(B.qd[b], 2), "thr": _fin(B.thr[b], 1), "closed": bool(B.closed[b]),
                   "haCells": [[int(pp), int(round(float(vv))), 1] for pp, vv in zip(cpl, cvl)] +
                              [[int(pp), int(round(float(vv))), -1] for pp, vv in zip(cps, cvs)],
                   "sh": _fin(c["struct"][0][b], 0), "sl": _fin(c["struct"][1][b], 0),
                   "tk": [int(np.searchsorted(fi, i0b, "left")), int(np.searchsorted(fi, i1b, "right"))],
                   "bk": [int(np.searchsorted(bfirst, i0b, "left")), int(np.searchsorted(bfirst, i1b, "right"))]})

    # ---- Setup, Kontext
    seg = p[B.i0[j]:B.i1[j] + 1]
    hit = np.flatnonzero(seg <= e["zhi"]) if side > 0 else np.flatnonzero(seg >= e["zlo"])
    t_touch = int(t[int(B.i0[j]) + int(hit[0])]) if len(hit) else int(B.t0[j])
    t_abs = int(t[B.dec[a]])
    t_on = s25_zone_start(s, B, c["zones"], e)
    zk_all = [nm for i, nm in enumerate(s.ZKINDS) if (int(e["z"]) >> i) & 1]
    bits = {nm: bool((int(e["bits"]) >> i) & 1) for i, nm in enumerate(s.FEATS)}
    bq = c["bq"].get(blk)
    en_, gv_, gs_ = c["bub"]; te_ = t[en_]
    mb = (te_ >= a_ns) & (te_ < b_ns) & (gs_ != 0) & ((gv_ >= bq) if bq is not None else np.zeros(len(gv_), bool))
    bubs = [[int(te_[i]) // MS, int(p[en_[i]]), int(gv_[i]), int(gs_[i])] for i in np.flatnonzero(mb)]
    pxs = lambda q: f"{q * TS:.2f}".replace(".", ",")
    ctl = e_st["ctl"][xi]
    rid = f"{day}_{it['cat']}_{et_hms(t_k).replace(':', '').replace('.', '')}{'L' if side > 0 else 'S'}_{x}"
    levels = []
    if c["prev"]:
        for nm, lab in (("hi", "Vortag Hoch"), ("lo", "Vortag Tief"), ("close", "Vortag Schluss"), ("vah", "Vortag VAH"), ("val", "Vortag VAL")):
            levels.append({"label": lab, "px": int(c["prev"][nm])})
    levels += [dict(z) for z in c["on"]]
    ea, ee = w["entry"][blk]
    setup = {"j": j, "a": a, "g": g, "scale": s.SCALE, "retestMs": t_touch // MS, "absorptionMs": t_abs // MS, "decisionMs": t_k // MS,
             "zone": {"kind": e["zk"], "lo": int(e["zlo"]), "hi": int(e["zhi"]), "kinds": zk_all, "fromMs": None if t_on is None else t_on // MS},
             "cell": [int(e["cell"][0]), int(round(float(e["cell"][1])))], "stop0": int(e["stop0"]), "d": int(e["d"]),
             "dq": round(float(e["dq"]), 2), "thr": round(float(e["thr"]), 1), "dmin": int(e["dmin"]), "dmax": int(e["dmax"]),
             "da": int(e["da"]), "dg": int(e["dg"]), "vg": int(e["vg"]), "bits": bits, "block": blk, "exit": x,
             "exitLabel": S25_EXIT_NAME[x], "bubQ": _fin(bq, 1), "ctlNet": None if ctl is None else round(float(ctl[0]), 2)}
    rec_txt = (f"Min-Δ {int(e['dmin']):+d} → Δ {int(e['da']):+d}" if side > 0 else f"Max-Δ {int(e['dmax']):+d} → Δ {int(e['da']):+d}")
    signal = [
        ["Regel", it["rule"]],
        ["Kategorie", "Walk-Forward / Robustheit" if it["cat"] == "WF" else "Grundeinstellung (alle Trades)"],
        ["Richtung", "Long" if side > 0 else "Short"],
        ["Session-Block", blk],
        ["Ausstieg", S25_EXIT_NAME[x]],
        ["Zone (höchste Priorität)", f"{e['zk']} {pxs(int(e['zlo']))} – {pxs(int(e['zhi']))}"],
        ["Zonenarten (gleiche Entscheidung)", ", ".join(zk_all)],
        ["R Retest (Berührung)", et_hms(t_touch) + " ET"],
        ["A Absorption (Kerzenschluss)", et_hms(t_abs) + " ET"],
        ["HA-Zelle " + ("Bid unten" if side > 0 else "Ask oben"), f"{int(round(float(e['cell'][1])))} @ {pxs(int(e['cell'][0]))}"],
        ["HA-Schwelle (Mittel + 3σ, mind. 100)", round(float(e["thr"]), 1)],
        ["Delta-Erholung A", rec_txt],
        ["G Aggression Δ / Q80 |Δ|", f"{int(e['dg']):+d} / {float(e['dq']):.0f}"],
        ["Volumen G", int(e["vg"])],
        ["Stop = Absorptions-" + ("Tief − 1" if side > 0 else "Hoch + 1"), pxs(int(e["stop0"]))],
        ["Stopabstand am Signal", int(e["d"]), "Ticks"],
        ["st5 (SuperTrend 5 min in Richtung)", bits["st5"]],
        ["dayt (Tagestrend seit 18:00)", bits["dayt"]],
        ["vol (Volumen G ≥ Q80)", bits["vol"]],
        ["bub (Bubble ≥ Blockschwelle in G)", bits["bub"]],
        ["d300 (|Δ G| ≥ 300)", bits["d300"]],
        ["Bubble-Schwelle " + blk, None if bq is None else round(float(bq))],
        ["Kontrolle Gegenrichtung (netto)", None if ctl is None else round(float(ctl[0]), 2), "$"],
        ["Engine-Zustand", c["state"]],
        ["Informationsstand", "≤ brechender Trade der Kerze G"],
    ]
    rec = {"id": rid, "study": S25_STUDY, "day": day, "block": it["block"], "rule": it["rule"], "side": side,
           "tickSize": TS, "tickValue": tv, "feePerSide": fee, "creditTicksRT": 0.0,
           "overview": c["ov"], "fp": c["fp"], "tape": tp, "levels": levels,
           "zones": [{"label": f"POI {e['zk']} (Retest-Zone)", "lo": int(e["zlo"]), "hi": int(e["zhi"]),
                      **({"fromMs": t_on // MS} if t_on is not None else {})}],
           "windows": [{"label": f"Einstiegsfenster {blk}", "fromMs": int(ea) // MS, "toMs": int(ee) // MS}],
           "signal": signal,
           "execution": {"decisionTs": t_k // MS, "decisionPx": int(p[k]), "fillTs": t_f // MS, "fillPx": int(eng["fill"]),
                         "fillTradePx": int(p[eng["fill_i"]]), "latencyMs": round((t_f - t_k) / MS, 1), "stop0": int(eng["stop0"]),
                         "target": None if eng["target"] is None else int(eng["target"]),
                         "stopPath": [[int(a_) // MS, int(b_), c_] for a_, b_, c_ in eng["path"]], "exitTs": t_x // MS,
                         "exitPx": int(eng["exit"]), "exitTradePx": int(p[eng["exit_i"]]), "reason": eng["reason"],
                         "gross": int(eng["gross"]), "netS1": round(float(eng["net"]), 2), "netS1G": round(float(eng["net"]), 2),
                         "flatMs": flat // MS, "R": int(eng["R"]), "exit": x,
                         "trailReq": [[int(t[i_]) // MS, int(c_)] for i_, c_ in (trail or []) if eng["fill_i"] <= i_ <= eng["exit_i"]]},
           "own": {"fillTs": int(t[own["fill_i"]]) // MS if own else None, "fillPx": own["fill"] if own else None,
                   "exitTs": int(t[own["exit_i"]]) // MS if own else None, "exitPx": own["exit"] if own else None,
                   "reason": own["reason"] if own else None, "netS1": round(own_net, 2) if own else None,
                   "stopLast": own["stop_last"] if own else None},
           "check": chk, "rangeBars": rb, "setup": setup, "bubbles": bubs,
           "superTrend5": [{"endMs": e5 // MS, "dir": d5, "band": b5} for e5, d5, b5 in c["st5"] if e5 <= b_ns + 5 * MIN]}
    return rec


def export_s25(limit: int | None = None, start: str | None = None) -> None:
    """Engine-Zustand wie study25.walk: alle Handelstage ab dem ersten MNQ-Tag in Reihenfolge (Vortagesprofil, Bubble-Historie,
    Heavy-Absorption-Uebertrag fortlaufend); an Trade-Tagen day_events neu und Vergleich mit dem gespeicherten Tag. Der Uebertrag
    eines Teilstueckbeginns (study25.walk: nur letzter Vorlauftag) unterscheidet sich nur nach Tagen mit < 100 4RxV-Kerzen; dann
    wird auch diese Variante gerechnet und die genommen, die den gespeicherten Tag exakt ergibt. Ticks nur tageweise ueber den
    Resource-Guard, ein Prozess, Arrays nach jedem Tag freigegeben."""
    import resource_guard as rgd
    import study25 as s
    tv, fee = b6._cost(); TS = tick_size_cfg()
    with open(os.path.join(s.OUT, "study25_report.json"), encoding="utf-8") as fh:
        rep = json.load(fh)
    todo = s25_selection(s, rep, tv)
    by_day: dict[str, list[dict]] = {}
    for it in todo:
        by_day.setdefault(it["day"], []).append(it)
    alld = xm.good_days(s.INSTR, "2019-01-01", max(by_day))
    if start:
        j0 = next(i for i, d in enumerate(alld) if d >= start)
        warm, run = alld[max(0, j0 - s.HIST_N):j0], alld[j0:]
        base_txt = f"Vorlauf {len(warm)} Handelstage vor {alld[j0]} (wie Teilstückbeginn)"
    else:
        warm, run = [], alld
        base_txt = f"fortlaufend ab {alld[0]} (erster MNQ-Tag)"
    lim_bars = max(s.HA_L, s.Q_N)
    n_sel = len([it for it in todo if it["day"] >= (start or "")])
    print(f"[s25] Auswahl: {len(todo)} Trades an {len(by_day)} Tagen; Lauf {len(warm)} + {len(run)} Tage; zu exportieren {n_sel}", flush=True)
    rows, fails, n_alt, t_start, n_print = [], [], 0, time.time(), 0
    with rgd.ResearchGuard("export-trades-s25", "Trade-Export Studie 25 fuer das Dashboard") as g:
        prev, carry, carry_alt, bh = None, None, None, []
        for kd, day in enumerate(warm + run):
            g.check()
            T = xm.load_ticks(g, s.INSTR, day)
            w = s.windows(day)
            if kd < len(warm):
                if kd == len(warm) - 1:
                    carry = s.RBars(T, None).carry_out; carry_alt = carry
            elif day in by_day:
                try:
                    prv = s.prev_ok(prev, day); bq = s.bubble_thresholds(bh)
                    sub = "rob" if day < s.DEV[0] else "dev"
                    with open(os.path.join(s.OUT, sub, f"{day}.pkl"), "rb") as fh:
                        stored = pickle.load(fh)
                    res, cout = s.day_events(T, day, prv, carry, bq, tv, fee)
                    c_in, state = carry, "wie study25.walk, Übertrag " + base_txt
                    ok = s25_day_equal(res, stored)
                    if not ok and carry_alt is not carry:
                        res2, cout2 = s.day_events(T, day, prv, carry_alt, bq, tv, fee)
                        if s25_day_equal(res2, stored):
                            res, cout, c_in, ok = res2, cout2, carry_alt, True
                            state = "wie study25.walk, Übertrag wie Teilstückbeginn (nur letzter Vortag)"; n_alt += 1
                    B = s.RBars(T, c_in)
                    t930 = b6.et_ns(day, 9, 30); k930 = int(np.searchsorted(T.t, t930, "left"))
                    on = ([{"label": "Overnight-Hoch", "px": int(T.p[:k930].max()), "fromMs": t930 // MS},
                           {"label": "Overnight-Tief", "px": int(T.p[:k930].min()), "fromMs": t930 // MS}] if k930 >= 100 else [])
                    c = {"T": T, "B": B, "day": day, "w": w, "struct": s.structure_levels(B), "zones": s.day_zones(T, day, prv, w),
                         "prev": prv, "bq": bq, "bub": s14.bubbles(T), "st5": s25_st_bands(s, T, w["s0"]), "on": on,
                         "fp": minute_footprint(T, day, minmax=True), "ov": minute_line(T.t, T.p, day), "day_ok": ok, "state": state,
                         "events": {(int(x["k"]), int(x["f"])): x for x in res["events"] if not x["pl"]}}
                    for it in sorted(by_day[day], key=lambda z: (S25_CAT_ORDER[z["cat"]], z["ev"]["ts"])):
                        if limit is not None and len(rows) >= limit:
                            break
                        try:
                            rec = s25_record(s, c, it, tv, fee, TS)
                        except Exception as ex_:                 # ein Trade scheitert -> protokollieren, Lauf geht weiter
                            traceback.print_exc()
                            fails.append((f"{day} k={it['ev']['k']} {it['cat']}", [f"Ausnahme {type(ex_).__name__}: {ex_}"]))
                            continue
                        write_trade(S25_STUDY, rec)
                        row = index_row(rec)
                        row.update({"cat": it["cat"], "sess": rec["setup"]["block"], "exit": rec["setup"]["exit"],
                                    "decisionMs": rec["execution"]["decisionTs"]})
                        rows.append(row)
                        if not rec["check"]["ok"]:
                            fails.append((rec["id"], [kk for kk, vv in rec["check"].items() if not vv]))
                    nb = B.n
                    carry_alt = s.RBars(T, None).carry_out if nb < lim_bars else cout
                    carry = cout
                    del B, c
                except Exception as ex_:                         # ganzer Tag gescheitert -> Zustand normal weiterfuehren
                    traceback.print_exc()
                    fails.append((day, [f"Ausnahme Tag {type(ex_).__name__}: {ex_}"]))
                    B = s.RBars(T, carry); nb = B.n; nxt = B.carry_out
                    carry_alt = s.RBars(T, None).carry_out if nb < lim_bars else nxt
                    carry = nxt
                    del B
            else:
                B = s.RBars(T, carry); nb = B.n; nxt = B.carry_out
                carry_alt = s.RBars(T, None).carry_out if nb < lim_bars else nxt
                carry = nxt
                del B
            bh.append(s.bubble_day_quantiles(T, w)); bh = bh[-s.BUB_HIST:]
            prev = s.rth_summary(T, day)
            del T
            if kd % 50 == 0 or len(rows) // 25 != n_print:
                n_print = len(rows) // 25
                print(f"[s25] {day} Tag {kd + 1}/{len(warm) + len(run)} Trades {len(rows)} Fehler {len(fails)} "
                      f"{time.time() - t_start:.0f}s", flush=True)
            if limit is not None and len(rows) >= limit:
                break
    sort_key = lambda r: (S25_CAT_ORDER[r["cat"]], r["day"], r["decisionMs"])
    write_index(S25_STUDY, S25_TITLE, rows,
                "Walk-Forward-OOS-Trades der je Fold gewählten Regel, Robustheit 2019/Stress 2020 mit der Regel aus Fold 3 und alle Trades "
                "der Grundeinstellung X1|ALL|ohneFilter. Engine-Zustand wie study25.walk nachgebaut, je Tag gegen den gespeicherten "
                "Studienlauf geprüft, Ausführung mit eigener Tick-Schleife nachgerechnet.", key=sort_key)
    d = os.path.join(OUT, S25_STUDY)
    keep_ids = {r["id"] for r in rows}
    if limit is None and start is None:                       # veraltete Dateien frueherer Laeufe entfernen (nur eigener Ordner)
        for fn in os.listdir(d):
            if fn.endswith(".json") and fn != "_index.json" and fn[:-5] not in keep_ids:
                os.remove(os.path.join(d, fn))
    size = sum(os.path.getsize(os.path.join(d, fn)) for fn in os.listdir(d) if fn.endswith(".json"))
    by_blk: dict[str, int] = {}
    for r in rows:
        by_blk[r["block"]] = by_blk.get(r["block"], 0) + 1
    print("S25_BLOCKS", json.dumps(by_blk, ensure_ascii=False), flush=True)
    print("S25_FAILS", json.dumps(fails[:50], ensure_ascii=False), flush=True)
    print(f"S25_DONE trades={len(rows)} ok={sum(1 for r in rows if r['checkOk'])} alt={n_alt} bytes={size} "
          f"secs={time.time() - t_start:.0f}", flush=True)


def main(argv=None) -> int:
    global OUT
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("study", choices=["s23", "s24", "s25"])
    ap.add_argument("--limit", type=int, default=None, help="nur die ersten N Trades (Test)")
    ap.add_argument("--from", dest="start", default=None, help="s25: erst ab diesem Tag (21 Tage Vorlauf wie ein Teilstueck; Test)")
    ap.add_argument("--outdir", default=None, help="Ausgabeordner statt <STATE>/trades (Test)")
    a = ap.parse_args(argv)
    if a.outdir:
        OUT = a.outdir
    if a.study == "s25":
        export_s25(a.limit, a.start)
    else:
        {"s23": export_s23, "s24": export_s24}[a.study](a.limit)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
