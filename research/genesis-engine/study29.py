"""GENESIS Studie 29 - Gegenprobe des bisher besten Kandidaten Studie 7 K02 auf 2019/2020 (fuer K02 bisher unbenutzt).

Herkunft (ehrlich): K02 "Trendtag-Pullback an den RTH-VWAP -> bis 15:59" (Studie 7, eingefroren 2026-12-24) hatte auf DEV
(2021-01..2024-06) 552 Trades, PF 1,18, +6.509,94 USD (S1), verfehlte aber das Gate (Zufallsrichtung p 0,15, Holm 0,40, Beta-p 0,16)
und war nie ausserhalb von DEV geprueft. DEV ist fuer K02 verbraucht.

Test: K02 unveraendert (Funktionen aus study7/batch1m, eingefroren) auf den Registerbloecken Y2019 (2019-05-06..2019-12-31, Zweck
robustness) und Y2020 (2020, Zweck stress). Der 1-min-Cache fuer diese Tage wird mit bars1m.build_bars (unveraendert) in einem
eigenen Ordner gebaut, mit denselben Pruefungen wie bars1m (Status COMPLETE*, Seiten +/-1, Balkensummen = Ticks). Sequenziell mit
expandierender Historie und 40 Tagen Vorlauf wie Studie 7. Eine Hypothese, kein Grid, keine Auswahl.

Gate (alle erfuellt), K02 S1 auf den gehandelten Blocktagen: trades >= 100; PF >= 1,10; Erwartung > 0; Netto S2 > 0; Zufallsrichtung
p < 0,10; Block-Bootstrap p <= 0,20; kein negatives Jahr; Beta-Ueberschuss > 0 mit p < 0,10; Short nicht signifikant negativ;
Timing-Placebo p < 0,10; hoechstens 3 Trades je Tag.
Bestanden -> nur dann Antrag an den Nutzer, VAL (2. Halbjahr 2024) einmal fuer K02 zu oeffnen. Durchgefallen -> K02 verworfen.

Vor dem Lauf (fail closed): Gleichheitspruefung auf den ersten 60 DEV-Cache-Tagen (40 Vorlauf + 20 Handelstage), gerechnet wie
Studie 7: die K02-S1-Trades muessen exakt den gespeicherten Studie-7-Trades entsprechen.
"""
from __future__ import annotations

import argparse
import json
import math
import os
import pickle
import sys
import time
from collections import defaultdict
from datetime import datetime, timezone

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import bars1m  # noqa: E402
import batch1m as bm  # noqa: E402
import study7 as s7  # noqa: E402

Y2019 = ("2019-05-06", "2019-12-31")
Y2020 = ("2020-01-01", "2020-12-31")
BLOCK = (Y2019[0], Y2020[1])
YEARS = ("2019", "2020")
H = "K02"
MIN_TRADES = 100
CHECK_DAYS = 60
DEV_CACHE = bars1m.CACHE
CACHE_Y = os.environ.get("FOB_BARS1M_Y1920", "A:/FOB-Data/_state/research/bars1m_y2019_2020")
S7_DAYS = os.path.join(s7.OUT, "days")
OUT = os.environ.get("FOB_STUDY29_OUT", "A:/FOB-Data/_state/research/study29")
LOCK_NAME = "STUDY29_PROTOKOLL.lock.json"
STRATEGY = "STUDY29/K02"


# --------------------------------------------------------------------------------------------- reine Hilfen
def same_trades(a: list[dict], b: list[dict]) -> bool:
    key = lambda t: (int(t["T"]), int(t["side"]), int(t["entry_ts"]), int(t["exit_ts"]), round(float(t["net"]), 4), t["reason"])
    return [key(t) for t in a] == [key(t) for t in b]


def gate(s1: dict, s2: dict, ctrl: dict, by_year: dict, beta: dict, sym: dict, pboot: float, max_per_day: int) -> dict:
    """Vorab festgelegtes Gate (siehe Modultext); Schwellen wie Studie 7, Trades und Jahre an die Blocklaenge angepasst."""
    neg = sum(1 for y in by_year.values() if y.get("trades", 0) and (y.get("net") or 0) < 0)
    nan = lambda x: x is None or (isinstance(x, float) and math.isnan(x))
    return {"trades>=100": s1.get("trades", 0) >= MIN_TRADES,
            "pf>=1.10": (s1.get("pf") or 0) >= 1.10,
            "expectancy>0": (s1.get("expectancy") or 0) > 0,
            "netS2>0": (s2.get("net") or 0) > 0,
            "pDir<0.10": not nan(ctrl.get("pDir")) and ctrl["pDir"] < 0.10,
            "pBoot<=0.20": not nan(pboot) and pboot <= 0.20,
            "kill:keinNegJahr": neg == 0,
            "beta:excess>0&p<0.10": (beta.get("excessNet") or 0) > 0 and not nan(beta.get("pBoot")) and beta["pBoot"] < 0.10,
            "symmetry:shortNotSigNeg": nan(sym.get("pShortNegative")) or not (sym["shortNet"] < 0 and sym["pShortNegative"] < 0.10),
            "timing:pTime<0.10": not nan(ctrl.get("pTime")) and ctrl["pTime"] < 0.10,
            "maxTradesPerDay<=3": max_per_day <= 3}


def run_day_k02(dv, hist, prev, trade: bool, tv: float, fee: float) -> tuple[dict, dict]:
    """study7.run_day, nur fuer K02 (Signale je Hypothese unabhaengig; Ausfuehrung, Kontrollen und Historie unveraendert)."""
    f = s7.features(dv)
    res = {"day": dv.day, "warmup": not trade, "grid": s7.open_grid(dv), "flat": dv.flat}
    if trade:
        sigs = s7.signals(dv, f, hist, prev).get(H, [])
        ex = {s["T"]: s["exit"] for s in sigs}
        r = {name: bm.simulate(dv, sigs, slip, tv, fee) for name, slip in s7.SLIPS.items()}
        for tr in r["S1"]:
            tr["exit_plan"] = ex[tr["T"]]
        r["CTRL"] = s7.controls(dv, H, r["S1"], tv, fee)
        res["hyp"] = {H: r}
    return res, s7.day_update(dv, f, hist)


def walk(days: list[str], tv: float, fee: float, g, sink) -> None:
    """Sequenziell wie study7.cmd_run: Index k zaehlt alle Tage, Handel ab k >= WARMUP_DAYS, Vortag nur wenn direkt davor."""
    hist = bm.Hist(); last = None
    for k, day in enumerate(days):
        g.check()
        b = bars1m.load_bars(day)
        if b is None or not len(b["m"]):
            continue
        dv = bm.Day(day, b)
        prev = last if (last and last["day"] == s7.prev_trading_day(day)) else None
        res, upd = run_day_k02(dv, hist, prev, k >= s7.WARMUP_DAYS, tv, fee)
        res["idx"] = k
        sink(day, res)
        hist.add(upd); last = s7.rth_summary(dv)


# --------------------------------------------------------------------------------------------- Laeufe
def _guard_ok(dev_check: bool = False):
    import research_register as rr
    if dev_check:
        rr.check_use(s7.DEV[0], s7.DEV[1], "development")
    else:
        rr.check_use(Y2019[0], Y2019[1], "robustness"); rr.check_use(Y2020[0], Y2020[1], "stress")
    for nm in (LOCK_NAME, "STUDY7_PROTOKOLL.lock.json", "STUDY6_PROTOKOLL.lock.json"):
        v = rr.verify_freeze(os.path.join(rr.REPO, "docs", "genesis", nm))
        if not v["ok"]:
            raise rr.RegisterViolation(f"nicht eingefroren oder geaendert ({nm}): {v}")


def cmd_check(a) -> int:
    import resource_guard as rgd
    _guard_ok(dev_check=True)
    bars1m.CACHE = DEV_CACHE
    tv, fee = bm._cost()
    days = bm.cache_days(*s7.DEV)[:CHECK_DAYS]
    st = {"bad": [], "n": 0, "days": 0}

    def sink(day, res):
        if res["warmup"]:
            return
        with open(os.path.join(S7_DAYS, f"{day}.pkl"), "rb") as fh:
            d7 = pickle.load(fh)
        exp = d7["hyp"][H]["S1"]; got = res["hyp"][H]["S1"]; st["n"] += len(exp); st["days"] += 1
        if d7["idx"] != res["idx"] or not same_trades(got, exp):
            st["bad"].append([day, len(got), len(exp)])
    with rgd.ResearchGuard("study29-check", "GENESIS Studie 29 Gleichheitspruefung") as g:
        walk(days, tv, fee, g, sink)
    out = {"days": [days[0], days[-1]], "tradedDaysCompared": st["days"], "tradesCompared": st["n"], "mismatch": st["bad"],
           "ok": (not st["bad"]) and st["n"] > 0}
    with open(os.path.join(a.out, "check.json"), "w", encoding="utf-8") as fh:
        json.dump(out, fh, indent=1)
    print("CHECK", json.dumps(out), flush=True)
    return 0 if out["ok"] else 2


def cmd_build(a) -> int:
    """1-min-Cache fuer Y2019/Y2020 mit bars1m.build_bars, gleiche Pruefungen wie bars1m.cmd_build, eigener Ordner."""
    import pyarrow as pa
    import pyarrow.parquet as pq
    import resource_guard as rgd
    _guard_ok()
    os.makedirs(CACHE_Y, exist_ok=True)
    skipped = {}
    with rgd.ResearchGuard("study29-bars", f"GENESIS Studie 29 1m-Cache {BLOCK[0]}..{BLOCK[1]}") as g:
        for day, path in g.iter_days(bars1m.ROOT, BLOCK[0], BLOCK[1]):
            man = bars1m.src_manifest(day); stt = (man or {}).get("status")
            if stt not in bars1m.GOOD:
                skipped[day] = stt or "KEIN_MANIFEST"; g.done(day, {"skipped": skipped[day]}); continue
            out = os.path.join(CACHE_Y, day[:4], f"{day}.parquet")
            if os.path.exists(out) and os.path.exists(out.replace(".parquet", ".manifest.json")):
                g.done(day); continue
            sha, size = bars1m._sha(path)
            tb = g.read_day(path, ["timestamp_utc", "price_ticks", "volume", "side"])
            p = tb.column("price_ticks").to_numpy(); v = tb.column("volume").to_numpy()
            s = tb.column("side").to_numpy(); t = tb.column("timestamp_utc").cast("int64").to_numpy()
            if np.any((s != 1) & (s != -1)):
                skipped[day] = "SEITE_UNBEKANNT"; g.done(day, {"skipped": "SEITE_UNBEKANNT"}); continue
            b = bars1m.build_bars(day, p, v, s, t, bars1m.session_start_ns(day))
            os.makedirs(os.path.dirname(out), exist_ok=True)
            pq.write_table(pa.table({k: b[k] for k in bars1m.COLS}), out + ".tmp", compression="zstd")
            os.replace(out + ".tmp", out)
            dm = {"buildVersion": bars1m.BUILD_VERSION, "day": day, "sourceSha256": sha, "sourceBytes": size, "sourceStatus": stt,
                  "sourceTrades": int(len(t)), "sourceVolume": int(v.sum()), "bars": int(len(b["m"])), "barTrades": int(b["n"].sum()),
                  "barVolume": int(b["buy_vol"].sum() + b["sell_vol"].sum()), "bigLot": bars1m.BIG_LOT,
                  "createdUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")}
            if dm["barTrades"] != dm["sourceTrades"] or dm["barVolume"] != dm["sourceVolume"]:
                raise RuntimeError(f"{day}: Balkensumme weicht von den Ticks ab")
            with open(out.replace(".parquet", ".manifest.json"), "w", encoding="utf-8") as fh:
                json.dump(dm, fh, indent=1)
            g.done(day)
    days = []
    for y in sorted(os.listdir(CACHE_Y)):
        yd = os.path.join(CACHE_Y, y)
        if os.path.isdir(yd):
            days += sorted(f[:10] for f in os.listdir(yd) if f.endswith(".parquet"))
    with open(os.path.join(CACHE_Y, "_manifest.json"), "w", encoding="utf-8") as fh:
        json.dump({"buildVersion": bars1m.BUILD_VERSION, "range": list(BLOCK), "days": days, "count": len(days),
                   "skippedThisRun": skipped}, fh, indent=1)
    print(json.dumps({"cached": len(days), "skipped": skipped}), flush=True)
    return 0


def block_cache_days() -> list[str]:
    with open(os.path.join(CACHE_Y, "_manifest.json"), encoding="utf-8") as fh:
        return [d for d in json.load(fh)["days"] if BLOCK[0] <= d <= BLOCK[1]]


def cmd_run(a) -> int:
    import resource_guard as rgd
    _guard_ok()
    chk = os.path.join(a.out, "check.json")
    if not os.path.exists(chk):
        raise SystemExit("Gleichheitspruefung fehlt (zuerst: check) - fail closed")
    with open(chk, encoding="utf-8") as fh:
        if not json.load(fh).get("ok"):
            raise SystemExit("Gleichheitspruefung fehlgeschlagen - fail closed")
    bars1m.CACHE = CACHE_Y
    tv, fee = bm._cost()
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    days = block_cache_days(); t0 = time.time()

    def sink(day, res):
        with open(os.path.join(out, f"{day}.pkl.tmp"), "wb") as fh:
            pickle.dump(res, fh)
        os.replace(os.path.join(out, f"{day}.pkl.tmp"), os.path.join(out, f"{day}.pkl"))
        if res["idx"] % 50 == 0:
            print(f"{day} {res['idx'] + 1}/{len(days)} {time.time() - t0:.0f}s", flush=True)
    with rgd.ResearchGuard("study29", "GENESIS Studie 29") as g:
        walk(days, tv, fee, g, sink)
    print("RUN_DONE", flush=True)
    return 0


def cmd_report(a) -> int:
    import pulse_p1 as p1
    import research_register as rr
    tv, fee = bm._cost()
    days = []
    for fn in sorted(os.listdir(os.path.join(a.out, "days"))):
        if fn.endswith(".pkl"):
            with open(os.path.join(a.out, "days", fn), "rb") as fh:
                days.append(pickle.load(fh))
    want = block_cache_days()
    if [d["day"] for d in days] != want:
        raise SystemExit("Tage fehlen oder stimmen nicht mit dem Cache ueberein - kein Bericht")
    td = [d for d in days if not d["warmup"]]
    grids = np.vstack([d["grid"] for d in td])
    r = {}
    for name in s7.SLIPS:
        r[name] = bm.metrics([t for d in td for t in d["hyp"][H][name]])
    recs = [(d["day"], t) for d in td for t in d["hyp"][H]["S1"]]
    dn = np.array([sum(t["net"] for t in d["hyp"][H]["S1"]) for d in td], dtype=float)
    r["dayMetrics"] = p1.day_metrics(dn)
    r["byYear"] = {y: bm.metrics([t for dd, t in recs if dd[:4] == y]) for y in YEARS}
    r["bySide"] = {s: bm.metrics([t for _, t in recs if t["side"] == sv]) for s, sv in (("long", 1), ("short", -1))}
    r["exitReasons"] = {k: sum(1 for _, t in recs if t["reason"] == k) for k in sorted({t["reason"] for _, t in recs})}
    r["tradesPerDay"] = round(len(recs) / max(1, len(td)), 3)
    r["maxTradesPerDay"] = int(max((len(d["hyp"][H]["S1"]) for d in td), default=0))
    ex_day = np.zeros(len(td)); n_base = 0; ex_tot = 0.0
    for i, dd in enumerate(td):
        for t in dd["hyp"][H]["S1"]:
            tm = s7.minute_index(dd["day"], t["T"]); xm = s7.minute_index(dd["day"], min(t["exit_plan"], dd["flat"]))
            bl = s7.baseline_long(grids, tm, xm, 1, tv, fee)
            if math.isnan(bl):
                continue
            ex_day[i] += t["net"] - bl; ex_tot += t["net"] - bl; n_base += 1
    r["beta"] = {"excessNet": round(ex_tot, 2), "trades": n_base, "pBoot": round(float(p1.block_boot_p(ex_day)), 4) if n_base else float("nan")}
    sh = np.array([t["net"] for _, t in recs if t["side"] < 0])
    r["symmetry"] = {"shortTrades": int(len(sh)), "shortNet": round(float(sh.sum()), 2), "pShortNegative": round(s7.side_negative_p(sh), 4)}
    real = r["S1"].get("net", 0.0); cd, ct = defaultdict(float), defaultdict(float)
    for d in td:
        for s_, v in d["hyp"][H]["CTRL"]["dir"].items():
            cd[s_] += v
        for s_, v in d["hyp"][H]["CTRL"]["time"].items():
            ct[s_] += v
    r["control"] = {"pDir": round(float(np.mean([v >= real for v in cd.values()])), 4) if cd else float("nan"),
                    "pTime": round(float(np.mean([v >= real for v in ct.values()])), 4) if ct else float("nan"),
                    "dirMeanNet": round(float(np.mean(list(cd.values()))), 2) if cd else None,
                    "timeMeanNet": round(float(np.mean(list(ct.values()))), 2) if ct else None}
    pboot = float(p1.block_boot_p(dn)) if r["S1"].get("trades", 0) else float("nan")
    g = gate(r["S1"], r["S2"], r["control"], r["byYear"], r["beta"], r["symmetry"], pboot, r["maxTradesPerDay"])
    r.update({"pBoot": round(pboot, 4) if not math.isnan(pboot) else None, "gate": g, "pass": all(g.values())})
    log = rr._read_log(rr.LOG)
    n_logged = len({(x["strategy"], x["configId"]) for x in log if not x["strategy"].startswith("STUDY29/")})
    rep = {"study": "GENESIS Studie 29 (Gegenprobe Studie 7 K02 auf 2019/2020)", "protocol": "docs/genesis/STUDY29_PROTOKOLL.md",
           "block": BLOCK, "days": len(days), "tradedDays": len(td), "check": json.load(open(chk_path(a), encoding="utf-8")),
           "K02": r, "multipleTesting": {"hypotheses": 1, "loggedBefore": n_logged}, "pass": r["pass"]}
    with open(os.path.join(a.out, "study29_report.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({"pass": r["pass"], "S1": r["S1"], "gate": g}, indent=1, default=float))
    if a.log:
        import study12 as s12
        prm = {"protocol": "STUDY29_PROTOKOLL.md", "engine": "batch1m (1m-Balken) wie Studie 7", "rule": "Studie 7 K02, unveraendert",
               "slip": "S1 primaer, S2 Gate"}
        recs_log = [(STRATEGY, "S7-M0", prm, a0, a1, purpose,
                     {"trades": r["byYear"][y].get("trades", 0), "net": r["byYear"][y].get("net"), "pf": r["byYear"][y].get("pf"),
                      "pass": r["pass"], "pDir": r["control"]["pDir"], "pTime": r["control"]["pTime"]})
                    for y, (a0, a1), purpose in (("2019", Y2019, "robustness"), ("2020", Y2020, "stress"))]
        n = s12._locked_append(recs_log)
        print(f"log: {n} -> {n + len(recs_log)}")
    return 0


def chk_path(a) -> str:
    return os.path.join(a.out, "check.json")


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description="GENESIS Studie 29")
    ap.add_argument("cmd", choices=["check", "build", "run", "report"])
    ap.add_argument("--out", default=OUT)
    ap.add_argument("--log", action="store_true")
    a = ap.parse_args(argv)
    os.makedirs(a.out, exist_ok=True)
    return {"check": cmd_check, "build": cmd_build, "run": cmd_run, "report": cmd_report}[a.cmd](a)


if __name__ == "__main__":
    sys.exit(main())
