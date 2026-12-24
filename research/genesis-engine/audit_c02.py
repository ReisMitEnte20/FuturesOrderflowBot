"""Unabhaengiges Audit STUDY11/C02 „Rauschband" (nur DEV, keine VAL, kein Log-Eintrag – Diagnose einer bestehenden Konfiguration).

  python audit_c02.py replay  [--out DIR]   Nachbau aus den Studie-11-Tagesdateien (Historie aus deren 'upd'), Reproduktionsabgleich,
                                            Diagnosen (a) kausales Placebo, (a') Zerlegung des Original-Placebos, (b) Verschiebung,
                                            (c) Bandbreite 0,8/1,2, Flat 15:59, veralteter Vortagesschluss
  python audit_c02.py ticks   [--out DIR]   tickgenaue Nachrechnung aller C02-Trades (S1/S2) mit fastexec, gleiche Ein-/Ausstiegsentscheidungen
  python audit_c02.py report  [--out DIR]   Zusammenfassung -> audit_c02_DEV.json
Alle Diagnosen sind post hoc und deskriptiv (kein Gate). Nur Forschung: keine Orders, keine Broker, keine Live-Dateien.
"""
from __future__ import annotations

import argparse
import json
import os
import pickle
import sys
from collections import defaultdict

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import study11 as s11  # noqa: E402
import study7 as s7  # noqa: E402

MIN_NS = b6.MIN_NS
SRC = os.environ.get("FOB_STUDY11_OUT", s11.OUT)
OUT = os.environ.get("FOB_AUDIT_C02_OUT", "A:/FOB-Data/_state/research/audit_c02")
SEEDS = b6.SEEDS
SHIFTS = (15, 30, 60)
BANDS = (0.8, 1.2)


class _ScaledHist:
    """Sicht auf Hist11 mit skaliertem Band (nur fuer Diagnose (c))."""

    def __init__(self, h: s11.Hist11, k: float):
        self.h, self.k = h, k
        self.pc = h.pc

    def sigma(self):
        s = self.h.sigma()
        return None if s is None else self.k * s


def src_days(src: str = SRC) -> list[dict]:
    D = os.path.join(src, "days")
    return [pickle.load(open(os.path.join(D, fn), "rb")) for fn in sorted(os.listdir(D)) if fn.endswith(".pkl")]


def placebo_original(dv, trades, tv, fee) -> dict:
    """Original-Timing-Placebo von study11.controls exakt nachgezogen (gleicher RNG-Strom), Netto getrennt nach T2 < T und T2 >= T."""
    (h0, m0), (h1, m1) = s11.PLACEBO_ET["C02"]
    A, B = b6.et_ns(dv.day, h0, m0), b6.et_ns(dv.day, h1, m1); nmin = max(1, (B - A) // MIN_NS)
    out = {}
    for seed in SEEDS:
        rng = np.random.default_rng([seed, int(dv.day.replace("-", "")), 200 + s11.HYPS.index("C02")])
        before = after = 0.0; nb = na = 0
        for tr in trades:
            int(rng.choice((-1, 1)))                                     # Zufallsrichtung (Strom wie im Original)
            T2 = A + int(rng.integers(0, nmin)) * MIN_NS
            r2 = b6.simulate_one(dv, T2, tr["side"], tr["dist"], T2 + (tr["exit_plan"] - tr["T"]), 1, tv, fee)
            v = r2["net"] if r2 else 0.0
            if T2 < tr["T"]:
                before += v; nb += 1
            else:
                after += v; na += 1
        out[seed] = {"before": round(before, 2), "after": round(after, 2), "nBefore": nb, "nAfter": na}
    return out


def placebo_causal(dv, trades, tv, fee) -> dict:
    """(a) Gleiche Seite, zufaellige Einstiegsminute in [T, Ausstiegsplan) - nur NACH dem Signal; Ausstieg wie die Regel (gleicher Plan, gleicher Stop)."""
    out = {}
    for seed in SEEDS:
        rng = np.random.default_rng([seed, int(dv.day.replace("-", "")), 1102])
        tot = 0.0
        for tr in trades:
            span = int((tr["exit_plan"] - tr["T"]) // MIN_NS)
            if span < 1:
                continue
            T2 = tr["T"] + int(rng.integers(0, span)) * MIN_NS
            r2 = b6.simulate_one(dv, T2, tr["side"], tr["dist"], tr["exit_plan"], 1, tv, fee)
            tot += r2["net"] if r2 else 0.0
        out[seed] = round(tot, 2)
    return out


def shifted(dv, trades, tv, fee) -> dict:
    """(b) Einstieg 15/30/60 min spaeter, gleiche Seite/Stop/Ausstiegsplan; liegt der Einstieg nicht vor dem Plan, kein Trade."""
    out = {}
    for sh in SHIFTS:
        tot = 0.0; n = 0
        for tr in trades:
            T2 = tr["T"] + sh * MIN_NS
            if T2 >= tr["exit_plan"]:
                continue
            r2 = b6.simulate_one(dv, T2, tr["side"], tr["dist"], tr["exit_plan"], 1, tv, fee)
            if r2:
                tot += r2["net"]; n += 1
        out[sh] = {"net": round(tot, 2), "trades": n}
    return out


def replay_day(dv, hist, tv, fee) -> dict:
    cat = b6._cat_stop(hist.h6)
    checks = s11.na_checks(dv, hist)
    tr = {name: (s11.na_run(dv, checks, cat, slip, tv, fee) if cat else []) for name, slip in b6.SLIPS.items()}
    res = {"day": dv.day, "cat": cat, "trades": tr}
    s1 = tr["S1"]
    res["placeboOrig"] = placebo_original(dv, s1, tv, fee)
    res["placeboCausal"] = placebo_causal(dv, s1, tv, fee)
    res["shifted"] = shifted(dv, s1, tv, fee)
    res["band"] = {}
    for k in BANDS:
        ck = s11.na_checks(dv, _ScaledHist(hist, k))
        res["band"][k] = s11.na_run(dv, ck, cat, 1, tv, fee) if cat else []
    f1559 = b6.flat_ns(dv.day)
    res["flat1559"] = [r for r in (b6.simulate_one(dv, t["T"], t["side"], t["dist"], min(t["exit_plan"], f1559), 1, tv, fee)
                                   for t in s1 if t["T"] < f1559) if r]
    return res


def cmd_replay(a) -> int:
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(b6.DEV[0], b6.DEV[1], "development")
    tv, fee = b6._cost()
    os.makedirs(os.path.join(a.out, "days"), exist_ok=True)
    days = src_days(a.src); hist = s11.Hist11(); prev = None; mism = []
    with rgd.ResearchGuard("audit-c02", "Audit C02 Nachbau") as g:
        for d in days:
            if not d["warmup"]:
                g.check()
                dv = s11.Day11(d["day"], bars1m.load_bars(d["day"]))
                res = replay_day(dv, hist, tv, fee)
                for name in b6.SLIPS:
                    a1 = [(t["T"], t["side"], t["exit_ts"], t["net"]) for t in res["trades"][name]]
                    a2 = [(t["T"], t["side"], t["exit_ts"], t["net"]) for t in d["hyp"]["C02"][name]]
                    if a1 != a2:
                        mism.append((d["day"], name))
                res["stalePC"] = prev is not None and prev != s7.prev_trading_day(d["day"])
                res["prevCacheDay"] = prev
                with open(os.path.join(a.out, "days", f"{d['day']}.pkl"), "wb") as fh:
                    pickle.dump(res, fh)
            hist.add(d["upd"]); prev = d["day"]
    with open(os.path.join(a.out, "replay_check.json"), "w", encoding="utf-8") as fh:
        json.dump({"days": len(days), "mismatches": mism}, fh, indent=1)
    print(json.dumps({"days": len(days), "mismatches": len(mism)}))
    return 0


def tick_trade(day, p, t, tr, slip, tv, fee, flat_plan):
    """Ein Trade tickgenau: Entscheidung am letzten Tick vor T, Fill am ersten Tick >= T, fester Stop ab Fill,
    Ausstieg am ersten Tick >= Ausstiegsplan (als Flat-Zeit)."""
    import fastexec as fx
    import tickengine as te
    from risk import RiskManager
    risk = {"maxOpenPositions": 1, "maxContracts": 1, "maxRiskPerTradeUsd": 1e9, "dailyLossLimitUsd": 1e9,
            "blockIfRiskExceedsDailyRoom": False}
    i = int(np.searchsorted(t, tr["T"], "left")) - 1
    if i < 0:
        return None
    cfg = te.EngineConfig(scale=4, tick_value=tv, fees_per_side=fee, slippage_ticks=slip, latency_ms=0.0, min_contracts=1,
                          max_contracts=1, flat_ts=int(flat_plan))
    sig = te.Signal(tr["side"], te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=int(tr["dist"])), te.TargetSpec(), contracts=1, tag="C02")
    x = fx.run_signals(day, p, t, [(i, sig)], RiskManager(risk, tv), cfg, "AUDIT")
    return x[0] if x else None


def cmd_ticks(a) -> int:
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(b6.DEV[0], b6.DEV[1], "development")
    tv, fee = b6._cost()
    D = os.path.join(a.out, "days"); rows = []
    with rgd.ResearchGuard("audit-c02-ticks", "Audit C02 tickgenau") as g:
        for fn in sorted(os.listdir(D)):
            res = pickle.load(open(os.path.join(D, fn), "rb")); day = res["day"]
            if not res["trades"]["S1"]:
                continue
            tb = g.read_day(bars1m.src_path(day), ["timestamp_utc", "price_ticks"])
            p = tb.column("price_ticks").to_numpy().astype(np.int64); t = tb.column("timestamp_utc").cast("int64").to_numpy()
            for name, slip in (("S1", 1), ("S2", 2)):
                for tr in res["trades"][name]:
                    # Ausstiegsplan der Regel; ein Stop-Ausstieg im Balkenmodell bleibt ein Stop (Plan = Flat), sonst Plan = Pruefzeit
                    x = tick_trade(day, p, t, tr, slip, tv, fee, tr["exit_plan"])
                    rows.append({"day": day, "slip": name, "T": tr["T"], "side": tr["side"], "barNet": tr["net"], "barReason": tr["reason"],
                                 "barFill": tr["fill"], "barPx": tr["px"],
                                 "tickNet": None if x is None else round(x.net_usd, 2), "tickReason": None if x is None else x.reason,
                                 "tickFill": None if x is None else int(x.entry_px), "tickPx": None if x is None else int(x.exit_px)})
    with open(os.path.join(a.out, "ticks.json"), "w", encoding="utf-8") as fh:
        json.dump(rows, fh)
    print(len(rows))
    return 0


def _metrics_trades(trs):
    return b6.metrics(trs)


def cmd_report(a) -> int:
    D = os.path.join(a.out, "days")
    R = [pickle.load(open(os.path.join(D, fn), "rb")) for fn in sorted(os.listdir(D))]
    real = sum(t["net"] for r in R for t in r["trades"]["S1"])
    rep = {"days": len(R), "replay": json.load(open(os.path.join(a.out, "replay_check.json"), encoding="utf-8"))["mismatches"]}
    s1 = [(r["day"], t) for r in R for t in r["trades"]["S1"]]
    rep["S1"] = b6.metrics([t for _, t in s1]); rep["S2"] = b6.metrics([t for r in R for t in r["trades"]["S2"]])
    rep["byYear"] = {y: b6.metrics([t for d, t in s1 if d[:4] == y]) for y in ("2021", "2022", "2023", "2024")}
    rep["bySide"] = {s: b6.metrics([t for _, t in s1 if t["side"] == v]) for s, v in (("long", 1), ("short", -1))}
    rep["byYearSide"] = {f"{y}/{s}": b6.metrics([t for d, t in s1 if d[:4] == y and t["side"] == v])
                         for y in ("2021", "2022", "2023", "2024") for s, v in (("long", 1), ("short", -1))}
    dn = sorted((sum(t["net"] for t in r["trades"]["S1"]) for r in R), reverse=True)
    rep["top10DaysNet"] = round(sum(dn[:10]), 2); rep["top10Share"] = round(sum(dn[:10]) / real, 4)
    rep["withoutTop10"] = round(real - sum(dn[:10]), 2); rep["worst10DaysNet"] = round(sum(dn[-10:]), 2)
    # Original-Placebo zerlegt
    po = defaultdict(lambda: {"before": 0.0, "after": 0.0, "nBefore": 0, "nAfter": 0})
    for r in R:
        for s, v in r["placeboOrig"].items():
            for k in v:
                po[s][k] += v[k]
    rep["placeboOriginal"] = {"meanTotal": round(float(np.mean([v["before"] + v["after"] for v in po.values()])), 2),
                              "meanBefore": round(float(np.mean([v["before"] for v in po.values()])), 2),
                              "meanAfter": round(float(np.mean([v["after"] for v in po.values()])), 2),
                              "shareEntriesBefore": round(float(np.mean([v["nBefore"] / max(1, v["nBefore"] + v["nAfter"]) for v in po.values()])), 4),
                              "meanNetPerTradeBefore": round(float(np.mean([v["before"] / max(1, v["nBefore"]) for v in po.values()])), 2),
                              "meanNetPerTradeAfter": round(float(np.mean([v["after"] / max(1, v["nAfter"]) for v in po.values()])), 2),
                              "pTimeRecomputed": round(float(np.mean([v["before"] + v["after"] >= real for v in po.values()])), 4)}
    pc = defaultdict(float)
    for r in R:
        for s, v in r["placeboCausal"].items():
            pc[s] += v
    rep["placeboCausal"] = {"real": round(real, 2), "mean": round(float(np.mean(list(pc.values()))), 2),
                            "min": round(min(pc.values()), 2), "max": round(max(pc.values()), 2),
                            "pShareGeReal": round(float(np.mean([v >= real for v in pc.values()])), 4)}
    rep["shifted"] = {str(sh): {"net": round(sum(r["shifted"][sh]["net"] for r in R), 2), "trades": sum(r["shifted"][sh]["trades"] for r in R)}
                      for sh in SHIFTS}
    rep["band"] = {str(k): b6.metrics([t for r in R for t in r["band"][k]]) | {
        "byYear": {y: b6.metrics([t for r in R if r["day"][:4] == y for t in r["band"][k]]).get("net") for y in ("2021", "2022", "2023", "2024")}}
        for k in BANDS}
    rep["flat1559"] = b6.metrics([t for r in R for t in r["flat1559"]])
    rep["stalePCDays"] = sum(1 for r in R if r.get("stalePC") and r["trades"]["S1"])
    rep["exitHourShare16"] = round(float(np.mean([t["exit_plan"] >= b6.et_ns(d, 16, 0) for d, t in s1])), 4)
    tp = os.path.join(a.out, "ticks.json")
    if os.path.exists(tp):
        rows = json.load(open(tp, encoding="utf-8"))
        for name in ("S1", "S2"):
            ok = [x for x in rows if x["slip"] == name and x["tickNet"] is not None]
            dd = np.array([x["barNet"] - x["tickNet"] for x in ok])
            rep[f"tick{name}"] = {"trades": len(ok), "missing": sum(1 for x in rows if x["slip"] == name and x["tickNet"] is None),
                                  "barNet": round(sum(x["barNet"] for x in ok), 2), "tickNet": round(sum(x["tickNet"] for x in ok), 2),
                                  "meanDiff": round(float(dd.mean()), 3), "meanAbsDiff": round(float(np.abs(dd).mean()), 3),
                                  "medianAbsDiff": round(float(np.median(np.abs(dd))), 3), "maxAbsDiff": round(float(np.abs(dd).max()), 2),
                                  "fillEqual": round(float(np.mean([x["barFill"] == x["tickFill"] for x in ok])), 4),
                                  "exitPxEqual": round(float(np.mean([x["barPx"] == x["tickPx"] for x in ok])), 4),
                                  "reasons": dict(sorted(defaultdict(int, {k: sum(1 for x in ok if x["tickReason"] == k)
                                                                           for k in {x["tickReason"] for x in ok}}).items()))}
            if name == "S1":
                ty = {}
                for y in ("2021", "2022", "2023", "2024"):
                    ty[y] = round(sum(x["tickNet"] for x in ok if x["day"][:4] == y), 2)
                rep["tickS1"]["byYear"] = ty
    with open(os.path.join(a.out, "audit_c02_DEV.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps(rep, indent=1, default=float))
    return 0


def fixed_exit_pair(dv, trades, tv, fee) -> dict:
    """(a'') Ohne Stoppzeit-Verzerrung: echter Einstieg T bis Flat gegen zufaelligen Einstieg T2 in [T, min(Flat, 15:30)) bis Flat,
    gleiche Seite/Stop. Ausstieg ist eine feste Uhrzeit, also nicht pfadabhaengig."""
    lim = min(dv.flat, b6.et_ns(dv.day, 15, 30)); real = 0.0; out = {}
    for tr in trades:
        r = b6.simulate_one(dv, tr["T"], tr["side"], tr["dist"], dv.flat, 1, tv, fee); real += r["net"] if r else 0.0
    for seed in SEEDS:
        rng = np.random.default_rng([seed, int(dv.day.replace("-", "")), 1103]); tot = 0.0
        for tr in trades:
            span = int((lim - tr["T"]) // MIN_NS)
            if span < 1:
                continue
            T2 = tr["T"] + int(rng.integers(0, span)) * MIN_NS
            r2 = b6.simulate_one(dv, T2, tr["side"], tr["dist"], dv.flat, 1, tv, fee); tot += r2["net"] if r2 else 0.0
        out[seed] = round(tot, 2)
    return {"real": round(real, 2), "placebo": out}


def cmd_fixedexit(a) -> int:
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(b6.DEV[0], b6.DEV[1], "development")
    tv, fee = b6._cost(); D = os.path.join(a.out, "days"); res = {}
    with rgd.ResearchGuard("audit-c02-fx", "Audit C02 feste Ausstiege") as g:
        for fn in sorted(os.listdir(D)):
            r = pickle.load(open(os.path.join(D, fn), "rb"))
            if not r["trades"]["S1"]:
                continue
            g.check()
            dv = s11.Day11(r["day"], bars1m.load_bars(r["day"]))
            res[r["day"]] = fixed_exit_pair(dv, r["trades"]["S1"], tv, fee)
    real = sum(v["real"] for v in res.values())
    pl = [sum(v["placebo"][s] for v in res.values()) for s in SEEDS]
    out = {"realHoldToFlat": round(real, 2), "placeboMean": round(float(np.mean(pl)), 2), "placeboMin": round(min(pl), 2),
           "placeboMax": round(max(pl), 2), "pShareGeReal": round(float(np.mean([x >= real for x in pl])), 4)}
    with open(os.path.join(a.out, "fixedexit.json"), "w", encoding="utf-8") as fh:
        json.dump(out, fh, indent=1)
    print(json.dumps(out))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    for c in ("replay", "ticks", "report", "fixedexit"):
        x = sub.add_parser(c); x.add_argument("--out", default=OUT); x.add_argument("--src", default=SRC)
    a = ap.parse_args(argv)
    return {"replay": cmd_replay, "ticks": cmd_ticks, "report": cmd_report, "fixedexit": cmd_fixedexit}[a.cmd](a)


if __name__ == "__main__":
    raise SystemExit(main())
