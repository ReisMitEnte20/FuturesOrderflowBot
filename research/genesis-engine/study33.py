"""GENESIS Studie 33 - Regime-Atlas: Trendtage gegen Ruecklauftage (MNQ, DEV, beschreibend).

Misst je DEV-Tag den Tagestyp im RTH (09:30-16:00 ET) aus den eingefrorenen 1-min-Balken (bars1m):
TREND (gerichtet, Schluss am Rand), REVERSAL (erste Stunde in die eine, Schluss auf der anderen Seite der
Eroeffnung), RANGE (Rest), dazu die Volatilitaet (Spanne / ATR20 aus den 20 Vortagen).

Fragen (Protokoll docs/genesis/STUDY33_PROTOKOLL.md):
  O1  Wie oft kommt welcher Tagestyp vor, wie volatil, wie beharrlich (Vortag -> Tag)?
  O2  Orakel (NICHT handelbar, Blick in den Tagesschluss): Wie schneiden die S26-Setups aus Studie 30 je
      Tagestyp und mit/gegen die Tagesrichtung ab? -> Obergrenze dessen, was Regime-Wissen bringen kann.
  O3  Frueherkennung (kausal bis 10:30 ET): Sagen IB-Spanne, IB-Effizienz und Eroeffnungsluecke den Tagestyp voraus?
  O4  Sagen die kausalen Setup-Merkmale aus Studie 30 (NQ und ES) voraus, ob ein Trade mit der Tagesrichtung laeuft?
Keine Regel, keine Auswahl, kein Handel. Stabil heisst: gleiche Richtung in DEV-A und DEV-B.

  python -I study33.py run       # Tagesmasse -> study33/days.json (Speicherwaechter aktiv)
  python -I study33.py report    # O1-O4 -> study33/study33_report.json
"""
from __future__ import annotations

import argparse
import json
import math
import os
import sys
from collections import Counter

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import study14 as s14  # noqa: E402
import study30 as s30  # noqa: E402

OUT = os.environ.get("FOB_STUDY33_OUT", "A:/FOB-Data/_state/research/study33")
LOCK_NAME = "STUDY33_PROTOKOLL.lock.json"
DEV = b6.DEV
DEV_A, DEV_B = s14.DEV_A, s14.DEV_B
RTH0, RTH1, IB1 = 570, 960, 630          # 09:30, 16:00, 10:30 ET (Minute des Tages)
MIN_RTH_MIN = 300                         # weniger RTH-Minuten (Halbtag, Luecke) -> Tag ohne Typ
ATR_DAYS = 20
TREND_DE, TREND_CLV = 0.5, 0.75
REV_DE = 0.25
TYPES = ("TREND", "REVERSAL", "RANGE")
EARLY = ("ibr", "ib_er", "gap")          # kausal bis 10:30 ET
PRED = ("share_al", "trend", "st5_al", "ib_al", "er60", "day_move_atr", "vwap_ext_atr",
        "es_vwap_al", "es_share_al", "es_er60", "es_rb_al", "smt30_al")


# --------------------------------------------------------------------------------------------- Tagesmasse
def rth(b: dict) -> dict:
    m = (~np.asarray(b["night"], bool)) & (b["et_hm"] >= RTH0) & (b["et_hm"] < RTH1)
    return {k: np.asarray(b[k])[m] for k in ("et_hm", "o", "h", "l", "c")}


def day_measures(r: dict) -> dict | None:
    """RTH-Balken eines Tages -> Masse; None bei unvollstaendigem RTH oder fehlender erster Stunde."""
    if len(r["c"]) < MIN_RTH_MIN:
        return None
    O = float(r["o"][0]); C = float(r["c"][-1]); H = float(r["h"].max()); L = float(r["l"].min()); rng = H - L
    ib = r["et_hm"] < IB1
    if rng <= 0 or not ib.any():
        return None
    c_ib = float(r["c"][ib][-1])
    path = float(np.abs(np.diff(np.r_[O, r["c"][ib].astype(float)])).sum())
    return {"O": O, "H": H, "L": L, "C": C, "rng": rng, "de": abs(C - O) / rng, "clv": (C - L) / rng,
            "dir": int(np.sign(C - O)), "d1": int(np.sign(c_ib - O)), "ib_rng": float(r["h"][ib].max() - r["l"][ib].min()),
            "ib_er": abs(c_ib - O) / path if path > 0 else 0.0, "n_min": int(len(r["c"]))}


def classify_day(m: dict) -> str:
    if m["de"] >= TREND_DE and ((m["dir"] > 0 and m["clv"] >= TREND_CLV) or (m["dir"] < 0 and m["clv"] <= 1 - TREND_CLV)):
        return "TREND"
    if m["d1"] != 0 and m["dir"] == -m["d1"] and m["de"] >= REV_DE:
        return "REVERSAL"
    return "RANGE"


def add_causal(days: list[dict]) -> list[dict]:
    """ATR20 aus den 20 vorherigen Tagen mit Massen (nie der Tag selbst), Luecke zum vorherigen RTH-Schluss."""
    hist: list[float] = []
    prev_c = None
    for d in days:
        atr = float(np.mean(hist[-ATR_DAYS:])) if len(hist) >= ATR_DAYS else float("nan")
        d["atr20"] = atr
        d["vol"] = d["rng"] / atr if atr == atr and atr > 0 else float("nan")
        d["ibr"] = d["ib_rng"] / atr if atr == atr and atr > 0 else float("nan")
        d["gap"] = abs(d["O"] - prev_c) / atr if (prev_c is not None and atr == atr and atr > 0) else float("nan")
        hist.append(d["rng"]); prev_c = d["C"]
    return days


# --------------------------------------------------------------------------------------------- Lauf
def _guard_ok():
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "development")
    v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", LOCK_NAME))
    if not v["ok"]:
        raise rr.RegisterViolation(f"Studie 33 nicht eingefroren oder geaendert: {v}")


def dev_days() -> list[str]:
    with open(os.path.join(bars1m.CACHE, "_manifest.json"), encoding="utf-8") as f:
        mf = json.load(f)
    return sorted(d for d in mf["days"] if DEV[0] <= d <= DEV[1])


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    os.makedirs(a.out, exist_ok=True)
    out = []
    with rgd.ResearchGuard("study33", "GENESIS Studie 33 Regime-Atlas (1-min-Balken)") as g:
        for day in dev_days():
            g.check()
            b = bars1m.load_bars(day)
            if b is None:
                continue
            m = day_measures(rth(b))
            if m is None:
                out.append({"day": day, "type": None}); continue
            m["day"] = day; m["type"] = classify_day(m)
            out.append(m)
    good = add_causal([d for d in out if d.get("type")])
    bad = [d for d in out if not d.get("type")]
    with open(os.path.join(a.out, "days.json"), "w", encoding="utf-8") as f:
        json.dump({"days": good, "noType": [d["day"] for d in bad]}, f, indent=0, default=float)
    print(json.dumps({"days": len(good), "noType": len(bad), "types": Counter(d["type"] for d in good)}, default=int))
    return 0


# --------------------------------------------------------------------------------------------- Bericht
def half_of(day: str) -> str | None:
    return "DEV-A" if DEV_A[0] <= day <= DEV_A[1] else "DEV-B" if DEV_B[0] <= day <= DEV_B[1] else None


def tercile_class(v, edges) -> str:
    return s30.classify(v, tuple(edges) if edges else None)


def o1(days: list[dict]) -> dict:
    res = {"byYear": {}, "byHalf": {}, "transitions": {}}
    for d in days:
        res["byYear"].setdefault(d["day"][:4], Counter())[d["type"]] += 1
    for h in ("DEV-A", "DEV-B"):
        xs = [d for d in days if half_of(d["day"]) == h]
        c = Counter(d["type"] for d in xs)
        res["byHalf"][h] = {t: {"n": c[t], "share": round(c[t] / max(1, len(xs)), 3),
                                "volMedian": round(float(np.nanmedian([d["vol"] for d in xs if d["type"] == t] or [np.nan])), 3),
                                "deMedian": round(float(np.median([d["de"] for d in xs if d["type"] == t] or [np.nan])), 3)}
                            for t in TYPES}
        tr = {t: Counter() for t in TYPES}
        for p, q in zip(xs, xs[1:]):
            tr[p["type"]][q["type"]] += 1
        res["transitions"][h] = {t: {u: round(tr[t][u] / max(1, sum(tr[t].values())), 3) for u in TYPES} | {"n": sum(tr[t].values())}
                                 for t in TYPES}
    res["byYear"] = {y: dict(c) for y, c in res["byYear"].items()}
    return res


def o2(rows: list[dict], dmap: dict) -> dict:
    res = {}
    for h in ("DEV-A", "DEV-B"):
        res[h] = {}
        for t in TYPES:
            for al, name in ((1, "mit"), (-1, "gegen"), (0, "flach")):
                g = [r for r in rows if half_of(r["day"]) == h and r["day"] in dmap and dmap[r["day"]]["type"] == t
                     and int(np.sign(r["side"] * dmap[r["day"]]["dir"])) == al]
                res[h][f"{t}|{name}"] = {ex: s30._stats(g, ex) for ex in s30.EXITS}
    return res


def o3(days: list[dict]) -> dict:
    res = {}
    A = [d for d in days if half_of(d["day"]) == "DEV-A"]
    for f in EARLY:
        fin = np.array([d[f] for d in A if np.isfinite(d[f])], float)
        edges = s30.tercile_edges(fin) if len(fin) else None
        per = {}
        for h in ("DEV-A", "DEV-B"):
            xs = [d for d in days if half_of(d["day"]) == h and np.isfinite(d[f])]
            per[h] = {}
            for c in ("T1", "T2", "T3"):
                g = [d for d in xs if tercile_class(d[f], edges) == c]
                n = len(g)
                per[h][c] = {"n": n} | {t: round(sum(d["type"] == t for d in g) / n, 3) if n else None for t in TYPES}
        stable = {}
        for t in TYPES:
            s = [np.sign((per[h]["T3"][t] or 0) - (per[h]["T1"][t] or 0)) for h in ("DEV-A", "DEV-B")]
            stable[t] = bool(s[0] == s[1] != 0)
        res[f] = {"edges": edges, "classes": per, "stableT3vsT1": stable}
    return res


def o4(rows: list[dict], dmap: dict, s30_edges: dict) -> dict:
    res = {}
    for f in PRED:
        cat = f in s30.CATEGORICAL
        per = {}
        for h in ("DEV-A", "DEV-B"):
            xs = [r for r in rows if half_of(r["day"]) == h and r["day"] in dmap and dmap[r["day"]]["dir"] != 0]
            groups: dict[str, list] = {}
            for r in xs:
                v = r.get(f, float("nan"))
                c = ("NA" if v is None or not np.isfinite(v) else f"{v:g}") if cat else tercile_class(v, s30_edges.get(f))
                groups.setdefault(c, []).append(int(np.sign(r["side"] * dmap[r["day"]]["dir"])) > 0)
            per[h] = {c: {"n": len(g), "withDay": round(float(np.mean(g)), 3)} for c, g in sorted(groups.items(), key=lambda kv: s30._ckey(kv[0]))}
        keys = [c for c in per.get("DEV-A", {}) if c != "NA" and c in per.get("DEV-B", {})]
        stable = None
        if len(keys) >= 2:
            lo, hi = keys[0], keys[-1]
            s = [np.sign(per[h][hi]["withDay"] - per[h][lo]["withDay"]) for h in ("DEV-A", "DEV-B")]
            stable = {"hi": hi, "lo": lo, "diffA": round(per["DEV-A"][hi]["withDay"] - per["DEV-A"][lo]["withDay"], 3),
                      "diffB": round(per["DEV-B"][hi]["withDay"] - per["DEV-B"][lo]["withDay"], 3), "sameSign": bool(s[0] == s[1] != 0)}
        res[f] = {"classes": per, "spread": stable}
    return res


def cmd_report(a) -> int:
    with open(os.path.join(a.out, "days.json"), encoding="utf-8") as f:
        dd = json.load(f)
    days = dd["days"]; dmap = {d["day"]: d for d in days}
    rows, checks = s30.load_rows(a.s30)
    pop = s30.population(rows)
    with open(os.path.join(a.s30, "study30_report.json"), encoding="utf-8") as f:
        rep30 = json.load(f)
    s30_edges = {f: v.get("edges") for f, v in rep30["atlas"]["features"].items()}
    rep = {"study": "GENESIS Studie 33 - Regime-Atlas MNQ (DEV, beschreibend)", "protocol": "docs/genesis/STUDY33_PROTOKOLL.md",
           "days": len(days), "noType": len(dd["noType"]), "s30Population": len(pop),
           "s30PopulationWithType": sum(1 for r in pop if r["day"] in dmap),
           "O1": o1(days), "O2_orakel_nicht_handelbar": o2(pop, dmap), "O3": o3(days), "O4": o4(pop, dmap, s30_edges)}
    with open(os.path.join(a.out, "study33_report.json"), "w", encoding="utf-8") as f:
        json.dump(rep, f, indent=1, default=float)
    print(json.dumps({k: rep[k] for k in ("days", "noType", "s30Population", "s30PopulationWithType")}))
    print(json.dumps(rep["O1"]["byHalf"], indent=1))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description="GENESIS Studie 33 - Regime-Atlas")
    sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--out", default=OUT); r.set_defaults(fn=cmd_run)
    p = sub.add_parser("report"); p.add_argument("--out", default=OUT); p.add_argument("--s30", default=s30.OUT); p.set_defaults(fn=cmd_report)
    a = ap.parse_args(argv)
    return a.fn(a)


if __name__ == "__main__":
    raise SystemExit(main())
