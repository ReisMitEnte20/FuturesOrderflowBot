"""PULSE GLOBAL v1.0 - Phase P1 (Signalqualitaet) auf DEV. Protokoll: docs/genesis/PULSE_P1_PROTOKOLL.md.

  python pulse_p1.py run   [--workers 4] [--start 2021-01-01] [--end 2024-06-30]   Tagesergebnisse (Checkpoint je Tag)
  python pulse_p1.py report                                                       Kennzahlen, Gates, Bericht

Ergebnisse ausserhalb des Repos unter A:/FOB-Data/_state/research/pulse_v1/ (Tagesdateien, Bericht-JSON).
Nur Forschung: keine Orders, keine Broker, keine Live-Dateien.
"""
from __future__ import annotations

import argparse
import json
import math
import os
import pickle
import sys
import time
from concurrent.futures import ProcessPoolExecutor
from datetime import date, timedelta

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import backtest as bt  # noqa: E402
import fastexec as fx  # noqa: E402
import globex  # noqa: E402
import pulse_signals as ps  # noqa: E402
import regime as rgm  # noqa: E402
import research_register as rr  # noqa: E402
import tickengine as te  # noqa: E402
from risk import RiskManager  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
ROOT = os.environ.get("FOB_TICKDB", "A:/FOB-Data/TickDB-Continuous")
OUT = os.environ.get("FOB_PULSE_OUT", "A:/FOB-Data/_state/research/pulse_v1")
DEV = ("2021-01-01", "2024-06-30")
GOOD = ("COMPLETE_SINGLE_SOURCE", "COMPLETE")
# 21 = Historienlaenge (20) + 1: Der erste Aufwaermtag startet den FLOW-Speicher kalt; seine |U|-Referenzen bleiben 20 Tage
# in History.flow_ref. Mit 20 Aufwaermtagen steckte er noch in den FLOW-Schwellen der ersten Abschnittstage (Stichprobe
# 2026-12-23: Einzellauf ab Tag 21 bitgleich, Tag 20 nicht). Mit 21 faellt er heraus -> gleich dem sequenziellen Lauf.
WARMUP = ps.History().n + 1
SEEDS = list(range(1, 21))
CONFIGS = {"M0": (1, 100, "M0"), "S2": (2, 100, "M0"), "S3": (3, 100, "M0"), "S5": (5, 100, "M0"),
           "L50": (1, 50, "M0"), "L250": (1, 250, "M0"), "L500": (1, 500, "M0"),
           "REACH": (1, 100, "REACH"), "BE30D": (1, 100, "BE30")}
REACH_X = (10, 20, 30, 40, 50, 60, 80, 100)
VARIANTS = [f"RETEST/{x}" for x in ps.RETEST_VARIANTS] + [f"ABSORB/A{i}" for i in range(4)] + ["IMPULSE/P", "SWEEP/P", "FLOW/P"]


# --------------------------------------------------------------------------------------------- Tage
def manifest(day: str) -> dict | None:
    p = os.path.join(ROOT, "MNQ", "MNQ.CONT", day[:4], f"{day}.manifest.json")
    if not os.path.exists(p):
        return None
    with open(p, encoding="utf-8") as f:
        return json.load(f)


def trading_days(start: str, end: str) -> list[str]:
    d, e = date.fromisoformat(start), date.fromisoformat(end); out = []
    while d <= e:
        if globex.session(d).is_trading:
            out.append(d.isoformat())
        d += timedelta(days=1)
    return out


_ROLLS = None


ROLL_JUMP_POINTS = 100.0          # Eroeffnungssprung gegen den Vortagsschluss im Rollfenster (= tickdb2.ROLL_JUMP_TICKS / 4)
ROLL_WINDOW_DAYS = (-3, 6)        # Kalendertage um den CME-Rolltermin


def _prev_manifest(day: str) -> dict | None:
    d = date.fromisoformat(day)
    for _ in range(10):
        d -= timedelta(days=1)
        if globex.session(d).is_trading:
            m = manifest(d.isoformat())
            if m and m.get("trades"):
                return m
    return None


def is_roll_day(day: str, m: dict | None) -> bool:
    """Rolltag (nur Intraday-POIs): CME-Kalender ODER Eroeffnungssprung >= 100 Punkte im Rollfenster ODER Preissprung
    im Manifest. Der ATAS-Endloskontrakt wechselt am CME-Rolltag oder einen Tag spaeter (roll_scan); der Sprung ist beim
    ersten Trade des Tages bekannt (kausal)."""
    global _ROLLS
    if _ROLLS is None:
        _ROLLS = globex.load_rolls(globex.default_rolls_path())
    d0 = date.fromisoformat(day); p = d0 - timedelta(days=1)
    while not globex.session(p).is_trading:
        p -= timedelta(days=1)
    a, b = globex.front("MNQ", d0, _ROLLS), globex.front("MNQ", p, _ROLLS)
    if a is not None and b is not None and a != b:
        return True
    if m and m.get("priceJumps"):
        return True
    near = any(ROLL_WINDOW_DAYS[0] <= (d0 - r.roll).days <= ROLL_WINDOW_DAYS[1] for r in _ROLLS)
    if near and m and m.get("ohlc"):
        pm = _prev_manifest(day)
        if pm and pm.get("ohlc") and abs(float(m["ohlc"]["open"]) - float(pm["ohlc"]["close"])) >= ROLL_JUMP_POINTS:
            return True
    return False


# --------------------------------------------------------------------------------------------- Ausfuehrung
def _cost():
    return bt.CostModel.from_config(os.path.join(REPO, "config", "fees", "amp-rithmic-mnq.example.json"),
                                    os.path.join(REPO, "config", "instruments", "mnq.example.json"))


def _risk_cfg(spec):
    r = spec["risk"]
    return {k: r[k] for k in ("maxOpenPositions", "maxContracts", "maxRiskPerTradeUsd", "dailyLossLimitUsd",
                              "maxTradesPerDay", "dailyProfitStopUsd", "blockIfRiskExceedsDailyRoom")}


def _cfg(spec, cost, tm, slip, lat, mg):
    r = spec["risk"]
    man = te.Management(be_after_ticks=30) if mg == "BE30" else te.Management()
    return te.EngineConfig(scale=4, tick_value=cost.tick_value, fees_per_side=cost.fees_per_side, slippage_ticks=slip,
                           latency_ms=lat, risk_budget_usd=r["riskBudgetUsd"], min_contracts=r["minContracts"],
                           max_contracts=r["maxContracts"], slip_reserve_ticks=spec["common"]["slipReserveTicks"],
                           overrun_rule=r["overrunRule"], overrun_factor=r["overrunFactor"], management=man,
                           min_stop_ticks=r["rMinTicks"], last_entry_ts=tm["last_entry"], flat_ts=tm["flat"])


def _no_target(sig: te.Signal) -> te.Signal:
    return te.Signal(sig.side, sig.stop, te.TargetSpec(), sig.contracts, sig.order_type, sig.limit_price, sig.valid_ms,
                     sig.max_hold_ms, sig.tag, sig.meta)


def _rec(tr: te.TickTrade, sw_ts: int) -> tuple:
    return (tr.signal_idx, tr.signal_ts, "S2" if tr.signal_ts < sw_ts else "S4", tr.side, tr.contracts, tr.entry_ts,
            tr.exit_ts, tr.reason, round(tr.net_usd, 2), tr.gross_ticks, round(tr.fees_usd, 2), tr.mfe_ticks, tr.mae_ticks,
            round(tr.planned_risk_usd, 2), round(tr.actual_risk_usd, 2), bool(tr.budget_exceeded),
            abs(tr.entry_px - tr.stop_initial))


REC_FIELDS = ("signal_idx", "signal_ts", "seg", "side", "contracts", "entry_ts", "exit_ts", "reason", "net", "gross_ticks",
              "fees", "mfe", "mae", "planned_risk", "actual_risk", "exceeded", "stop_ticks")


def run_variant_day(day, p, t, sigs, spec, cost, tm, sw_idx, le_idx, vno) -> dict:
    rcfg = _risk_cfg(spec); out = {}
    sigs = sorted(sigs, key=lambda x: x[0])
    for name, (slip, lat, mg) in CONFIGS.items():
        if mg in ("REACH", "BE30"):
            continue
        cfg = _cfg(spec, cost, tm, slip, lat, mg)
        trs = fx.run_signals(day, p, t, sigs, RiskManager(rcfg, cost.tick_value), cfg, "PULSE")
        out[name] = [_rec(x, tm["switch"]) for x in trs]
    base = out["M0"]; by_idx = {}
    for k, s in sigs:
        by_idx.setdefault(k, s)
    # REACH / BE30D: je M0-Trade einzeln mit demselben Signal (gepaarte Trades, unabhaengig von Ueberlappungen)
    for name, (slip, lat, mg) in CONFIGS.items():
        if mg not in ("REACH", "BE30"):
            continue
        cfg = _cfg(spec, cost, tm, slip, lat, mg); out[name] = []
        for r in base:
            s0 = by_idx[r[0]]
            trs = fx.run_signals(day, p, t, [(r[0], _no_target(s0) if mg == "REACH" else s0)],
                                 RiskManager(rcfg, cost.tick_value), cfg, "PULSE")
            out[name] += [_rec(x, tm["switch"]) for x in trs]
    # Zufallskontrolle: je ausgefuehrtem M0-Trade ein Zufallseinstieg im selben Segment
    cfg = _cfg(spec, cost, tm, 1, 100, "M0"); n = len(p)
    seg_rng = {"S2": (0, min(sw_idx, le_idx)), "S4": (sw_idx, le_idx)}
    ctrl = {}
    for seed in SEEDS:
        if not base:
            ctrl[seed] = 0.0; continue
        rng = np.random.default_rng([seed, int(day.replace("-", "")), vno])
        rs = []
        for r in base:
            lo, hi = seg_rng[r[2]]
            if hi - lo < 2:
                continue
            k = int(rng.integers(lo, hi - 1)) if hi - 1 > lo else lo
            s0 = by_idx[r[0]]
            rs.append((k, te.Signal(r[3], te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=int(r[16])),
                                    te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=spec["referenceManagement"]["target"]["r"]),
                                    max_hold_ms=s0.max_hold_ms, tag="RANDOM")))
        rs.sort(key=lambda x: x[0])
        trs = fx.run_signals(day, p, t, rs, RiskManager(rcfg, cost.tick_value), cfg, "RANDOM")
        ctrl[seed] = round(sum(x.net_usd for x in trs), 2)
    out["CTRL"] = ctrl
    return out


# --------------------------------------------------------------------------------------------- Abschnitts-Arbeiter
def _read(g, day):
    path = os.path.join(ROOT, "MNQ", "MNQ.CONT", day[:4], f"{day}.parquet")
    if not os.path.exists(path):
        return None
    tb = g.read_day(path, ["timestamp_utc", "price_ticks", "volume", "side"])
    return (tb.column("price_ticks").to_numpy(), tb.column("volume").to_numpy(), tb.column("side").to_numpy(),
            tb.column("timestamp_utc").cast("int64").to_numpy())


def _start(day, d) -> int:
    st = ps.day_times(day)["start"]
    return int(st) if st is not None else int(d[3][0])


def _regime_feat(day, d, rcf) -> dict:
    return rgm.raw_features(rgm.minute_bars(d[0], d[3], _start(day, d)), rcf)


def worker(args) -> dict:
    wid, warm, days = args
    import resource_guard as rgd
    spec = rr.load_pulse_spec(); cost = _cost()
    os.makedirs(os.path.join(OUT, "days"), exist_ok=True)
    hist = ps.History(); rh = rgm.RegimeHistory(); rcf = spec["regime"]; stats = {"done": 0, "skipped": 0, "excluded": 0, "sec": 0.0}
    todo = [d for d in days if not os.path.exists(os.path.join(OUT, "days", f"{d}.pkl"))]
    if not todo:
        return stats
    first = days.index(todo[0])
    warm = (warm + days[:first])[-WARMUP:] if first else warm     # Wiederaufnahme: Aufwaermen direkt vor dem ersten offenen Tag
    with rgd.ResearchGuard(f"pulse-p1-w{wid}", f"PULSE v1.0 P1 Abschnitt {days[0]}..{days[-1]}") as g:
        for day in warm:
            m = manifest(day); d = _read(g, day)
            if d is None:
                continue
            _, today = ps.process_day(day, *d, hist, spec, roll_day=is_roll_day(day, m))
            ps.update_history(hist, day, *d, today); rh.update(_regime_feat(day, d, rcf))
        for day in todo:
            t0 = time.time(); m = manifest(day); d = _read(g, day)
            if d is None:                                         # (noch) keine Daten: kein Checkpoint, Tag bleibt offen
                stats["skipped"] += 1; continue
            status = (m or {}).get("status", "MISSING" if d is None else "NO_MANIFEST")
            res = {"day": day, "status": status, "roll": False, "trades": 0, "variants": {}}
            if d is not None:
                roll = is_roll_day(day, m); res["roll"] = roll; res["trades"] = int(len(d[0]))
                out, today = ps.process_day(day, *d, hist, spec, roll_day=roll)
                # alle Tage mit Daten werden simuliert; bewertet (Gate) werden nur GOOD-Tage, die uebrigen gesondert berichtet
                tm = ps.day_times(day); p, _, _, t = d
                sw_idx = int(np.searchsorted(t, tm["switch"], "left")); le_idx = int(np.searchsorted(t, tm["last_entry"], "left"))
                for vno, name in enumerate(VARIANTS):
                    r = run_variant_day(day, p, t, out[name], spec, cost, tm, sw_idx, le_idx, vno)
                    r["signals"] = len(out[name]); res["variants"][name] = r
                if status not in GOOD:
                    stats["excluded"] += 1
                    res["quality"] = {k: (m or {}).get(k) for k in ("statusReasons", "maxGapSeconds", "rthGapCount", "gapsOver120sCount",
                                                                    "sessionCoveragePct")}
                ps.update_history(hist, day, *d, today)
                feat = _regime_feat(day, d, rcf)
                res["regime"] = rgm.day_regime(feat, rh, rcf); res["start"] = _start(day, d)
                rh.update(feat)
            tmp = os.path.join(OUT, "days", f"{day}.pkl.tmp")
            with open(tmp, "wb") as f:
                pickle.dump(res, f)
            os.replace(tmp, os.path.join(OUT, "days", f"{day}.pkl"))
            g.done(day); stats["done"] += 1; stats["sec"] += time.time() - t0
    return stats


def cmd_run(a) -> int:
    rr.check_use(a.start, a.end, "development")
    rr.load_pulse_spec()
    days = trading_days(a.start, a.end)
    k = max(1, a.workers); size = math.ceil(len(days) / k)
    chunks = []
    for i in range(k):
        part = days[i * size:(i + 1) * size]
        if part:
            warm = days[max(0, i * size - WARMUP):i * size]
            chunks.append((i, warm, part))
    t0 = time.time()
    with ProcessPoolExecutor(max_workers=len(chunks)) as ex:
        res = list(ex.map(worker, chunks))
    print(json.dumps({"chunks": len(chunks), "stats": res, "sec": round(time.time() - t0, 1)}))
    return 0


# --------------------------------------------------------------------------------------------- Statistik
def block_boot_p(x: np.ndarray, B: int = 5000, L: int = 5, seed: int = 1) -> float:
    """Einseitiges p fuer Mittelwert > 0: zirkulaerer Block-Bootstrap der zentrierten Reihe."""
    n = len(x)
    if n < 2 * L:
        return float("nan")
    rng = np.random.default_rng(seed); m = x.mean(); xc = x - m
    nb = math.ceil(n / L); idx = (rng.integers(0, n, size=(B, nb))[:, :, None] + np.arange(L)[None, None, :]) % n
    ms = xc[idx.reshape(B, -1)[:, :n]].mean(axis=1)
    return float((1 + np.sum(ms >= m)) / (B + 1))


def holm(ps_: dict) -> dict:
    items = sorted(((v, k) for k, v in ps_.items() if not math.isnan(v)))
    m = len(items); out = {}; run = 0.0
    for i, (v, k) in enumerate(items):
        run = max(run, min(1.0, (m - i) * v)); out[k] = run
    for k, v in ps_.items():
        out.setdefault(k, float("nan"))
    return out


def bh(ps_: dict) -> dict:
    items = sorted(((v, k) for k, v in ps_.items() if not math.isnan(v)))
    m = len(items); out = {}; prev = 1.0
    for i in range(m - 1, -1, -1):
        v, k = items[i]; prev = min(prev, v * m / (i + 1)); out[k] = prev
    for k, v in ps_.items():
        out.setdefault(k, float("nan"))
    return out


def _norm_cdf(x):
    return 0.5 * (1 + math.erf(x / math.sqrt(2)))


def deflated_sharpe(x: np.ndarray, sr_all: list[float]) -> float:
    """Bailey/Lopez de Prado: P(wahrer SR > erwartetes Maximum von N Versuchen)."""
    n = len(x); sd = x.std(ddof=1) if n > 1 else 0.0
    if n < 3 or sd == 0:
        return float("nan")
    sr = x.mean() / sd
    srs = np.array([s for s in sr_all if not math.isnan(s)]); N = max(2, len(srs)); v = srs.var(ddof=1) if len(srs) > 1 else 0.0
    g = 0.5772156649
    from statistics import NormalDist
    z = NormalDist().inv_cdf
    sr0 = math.sqrt(v) * ((1 - g) * z(1 - 1 / N) + g * z(1 - 1 / (N * math.e)))
    sk = float(((x - x.mean()) ** 3).mean() / sd ** 3); ku = float(((x - x.mean()) ** 4).mean() / sd ** 4)
    den = math.sqrt(max(1e-12, 1 - sk * sr + (ku - 1) / 4 * sr ** 2))
    return _norm_cdf((sr - sr0) * math.sqrt(n - 1) / den)


def trade_labels(r: tuple, dmap: dict, rcf: dict) -> set[str]:
    """r = (Tag,) + Datensatz; Regime der Entscheidungsminute (Signalzeit)."""
    d = dmap.get(r[0])
    if not d or "regime" not in d:
        return {"NA"}
    return rgm.labels(d["regime"], int((r[2] - d["start"]) // rgm.MIN), rcf)


def trade_metrics(recs: list[tuple]) -> dict:
    if not recs:
        return {"trades": 0}
    net = np.array([r[8] for r in recs]); w = net[net > 0]; l = net[net <= 0]
    streak = cur = 0
    for v in net:
        cur = cur + 1 if v <= 0 else 0; streak = max(streak, cur)
    return {"trades": int(len(net)), "winRate": round(float((net > 0).mean()), 4), "avgWin": round(float(w.mean()), 2) if len(w) else 0.0,
            "avgLoss": round(float(l.mean()), 2) if len(l) else 0.0,
            "pf": round(float(w.sum() / -l.sum()), 3) if l.sum() < 0 else float("inf"),
            "expectancy": round(float(net.mean()), 2), "net": round(float(net.sum()), 2),
            "fees": round(float(sum(r[10] for r in recs)), 2), "maxLossStreak": int(streak),
            "mfeMedian": float(np.median([r[11] for r in recs])), "maeMedian": float(np.median([r[12] for r in recs])),
            "budgetExceeded": int(sum(r[15] for r in recs)),
            "actualRiskMean": round(float(np.mean([r[14] for r in recs])), 2)}


def day_metrics(x: np.ndarray) -> dict:
    if not len(x):
        return {}
    cum = np.cumsum(x); dd = float((np.maximum.accumulate(np.concatenate(([0], cum)))[1:] - cum).max())
    srt = np.sort(x)
    return {"days": int(len(x)), "maxDrawdown": round(dd, 2), "maxDayLoss": round(float(x.min()), 2),
            "netWithoutBest5Days": round(float(srt[:-5].sum()), 2) if len(x) > 5 else None,
            "daySharpe": round(float(x.mean() / x.std(ddof=1)), 4) if len(x) > 1 and x.std(ddof=1) > 0 else None}


def cmd_report(a) -> int:
    spec = rr.load_pulse_spec(); gate = spec["gates"]["P1"]
    files = sorted(f for f in os.listdir(os.path.join(OUT, "days")) if f.endswith(".pkl") and a.start <= f[:10] <= a.end)
    days = []
    for f in files:
        with open(os.path.join(OUT, "days", f), "rb") as fh:
            days.append(pickle.load(fh))
    planned = trading_days(a.start, a.end)
    have = {d["day"] for d in days}
    inc = [d for d in days if d["status"] in GOOD]
    exc_days = [d for d in days if d["status"] not in GOOD]
    exc = [{"day": d["day"], "status": d["status"], "trades": d["trades"], "quality": d.get("quality"),
            "m0NetByVariant": {n: round(sum(x[8] for x in d["variants"][n]["M0"]), 2) for n in VARIANTS if n in d["variants"]}}
           for d in exc_days]
    missing_days = [d for d in planned if d not in have]
    weeks = len(inc) / 5.0
    rep = {"spec": spec["specVersion"], "range": [a.start, a.end], "plannedDays": len(planned), "includedDays": len(inc),
           "excludedDays": exc, "notProcessed": missing_days, "rollDays": [d["day"] for d in days if d["roll"]], "variants": {}}
    pv, pc, srs, series = {}, {}, {}, {}
    dmap = {d["day"]: d for d in inc}
    for name in VARIANTS:
        v = {}
        recs = {c: [] for c in CONFIGS}
        dnet = {c: [] for c in CONFIGS}; ctrl = []
        for d in inc:
            r = d["variants"][name]
            for c in CONFIGS:
                recs[c] += [(d["day"],) + x for x in r[c]]
                dnet[c].append(sum(x[8] for x in r[c]))
            ctrl.append(float(np.mean(list(r["CTRL"].values()))))
        trim = {c: [x[1:] for x in recs[c]] for c in CONFIGS}
        for c in CONFIGS:
            v[c] = trade_metrics(trim[c])
        x = np.array(dnet["M0"], dtype=float); cx = np.array(ctrl, dtype=float)
        series[name] = x
        v["M0"].update(day_metrics(x))
        v["M0"]["tradesPerWeek"] = round(v["M0"]["trades"] / weeks, 2) if weeks else None
        v["control"] = {"meanDayNet": round(float(cx.mean()), 2) if len(cx) else None,
                        "net": round(float(cx.sum()), 2)}
        pv[name] = block_boot_p(x) if len(x) else float("nan")
        pc[name] = block_boot_p(x - cx) if len(x) else float("nan")
        srs[name] = float(x.mean() / x.std(ddof=1)) if len(x) > 1 and x.std(ddof=1) > 0 else float("nan")
        # Aufteilungen (M0)
        def split(key):
            out = {}
            for r in recs["M0"]:
                out.setdefault(key(r), []).append(r[1:])
            return {k: trade_metrics(vv) for k, vv in sorted(out.items())}
        v["byYear"] = split(lambda r: r[0][:4]); v["bySegment"] = split(lambda r: r[3])
        v["byDirection"] = split(lambda r: "LONG" if r[4] > 0 else "SHORT")
        byreg = {}
        for r in recs["M0"]:
            for lab in trade_labels(r, dmap, spec["regime"]):
                byreg.setdefault(lab, []).append(r[1:])
        v["byRegime"] = {k: trade_metrics(vv) for k, vv in sorted(byreg.items())}
        # Erreichungsquoten (REACH) und BE+30-Wirkung
        rc = trim["REACH"]
        v["reachBeforeStop"] = {str(X): round(float(np.mean([r[11] >= X for r in rc])), 4) if rc else None for X in REACH_X}
        m0 = {(rr_[0], rr_[1]): rr_ for rr_ in recs["M0"]}; be = {(rr_[0], rr_[1]): rr_ for rr_ in recs["BE30D"]}
        common = [k for k in m0 if k in be]
        cut_w = sum(1 for k in common if m0[k][9] > 0 and be[k][8] == "stop" and be[k][9] < m0[k][9])
        saved = sum(1 for k in common if m0[k][9] <= 0 and be[k][9] > m0[k][9])
        v["be30"] = {"pairs": len(common), "cutWinners": cut_w, "preventedLosses": saved,
                     "netEffect": round(sum(be[k][9] - m0[k][9] for k in common), 2)}
        xr = [x for d in exc_days if name in d["variants"] for x in d["variants"][name]["M0"]]
        v["excludedDaysM0"] = trade_metrics(xr)                     # nur Bericht ("mit und ohne"), nicht im Gate
        v["withExcludedDaysNet"] = round((v["M0"].get("net") or 0) + (v["excludedDaysM0"].get("net") or 0), 2)
        rep["variants"][name] = v
    ho = holm(pv); bq = bh(pv)
    for name in VARIANTS:
        v = rep["variants"][name]; m0 = v["M0"]
        v["p"] = {"meanDayNet": pv[name], "holm": ho[name], "bh": bq[name], "vsControl": pc[name],
                  "deflatedSharpe": deflated_sharpe(series[name], list(srs.values())) if len(series[name]) else None}
        g = {"minTrades": m0.get("trades", 0) >= gate["minTrades"],
             "pf": (m0.get("pf") or 0) >= gate["minProfitFactor"],
             "expectancy": (m0.get("expectancy") or 0) > 0,
             "slip2Positive": (v["S2"].get("net") or 0) > 0,
             "vsControl": (pc[name] < gate["randomControlPairedP"]) if not math.isnan(pc[name]) else False,
             "holm": (ho[name] <= gate["holmAdjustedPMax"]) if not math.isnan(ho[name]) else False}
        v["gate"] = g; v["passP1"] = all(g.values())
    rep["survivors"] = [n for n in VARIANTS if rep["variants"][n]["passP1"]]
    os.makedirs(OUT, exist_ok=True)
    path = os.path.join(OUT, f"p1_report_{a.start}_{a.end}.json")
    with open(path, "w", encoding="utf-8") as f:
        json.dump(rep, f, indent=1, default=float)
    print(path)
    with open(path.replace(".json", ".md"), "w", encoding="utf-8") as f:
        f.write(to_markdown(rep))
    if a.log:
        for name in VARIANTS:
            v = rep["variants"][name]
            rr.log_experiment(f"PULSE/{name}", "P1-M0", {"spec": spec["specVersion"], "configs": list(CONFIGS)}, a.start, a.end,
                              "development", {"trades": v["M0"].get("trades"), "net": v["M0"].get("net"), "pf": v["M0"].get("pf"),
                                              "pHolm": v["p"]["holm"], "pControl": v["p"]["vsControl"], "passP1": v["passP1"]})
    return 0


def _f(x, nd=2):
    if x is None or (isinstance(x, float) and math.isnan(x)):
        return "–"
    if isinstance(x, float) and math.isinf(x):
        return "∞"
    return f"{x:.{nd}f}" if isinstance(x, float) else str(x)


def to_markdown(rep: dict) -> str:
    L = [f"# PULSE GLOBAL v{rep['spec']} – P1 Signalqualität ({rep['range'][0]} … {rep['range'][1]})", "",
         f"Bewertete Tage: **{rep['includedDays']}** von {rep['plannedDays']} geplanten Börsentagen. "
         f"Ausgeschlossen (gesondert): {len(rep['excludedDays'])}. Nicht verarbeitet (keine Daten): {len(rep['notProcessed'])}. "
         f"Rolltage: {len(rep['rollDays'])}.", "",
         "Primär: Slippage 1 Tick, Latenz 100 ms, Strukturstop, Ziel 2R vom tatsächlichen Fill, 100 USD Risiko, 1–5 MNQ.", "",
         "| Variante | Trades | /Woche | Treffer | PF | Erw. USD | Netto USD | Netto S2 | Max DD | p | Holm | p Kontrolle | DSR | Gate |",
         "|---|---|---|---|---|---|---|---|---|---|---|---|---|---|"]
    for n, v in rep["variants"].items():
        m = v["M0"]; pp = v["p"]
        L.append(f"| {n} | {m.get('trades', 0)} | {_f(m.get('tradesPerWeek'))} | {_f(m.get('winRate'), 3)} | {_f(m.get('pf'))} | "
                 f"{_f(m.get('expectancy'))} | {_f(m.get('net'))} | {_f(v['S2'].get('net'))} | {_f(m.get('maxDrawdown'))} | "
                 f"{_f(pp['meanDayNet'], 3)} | {_f(pp['holm'], 3)} | {_f(pp['vsControl'], 3)} | {_f(pp['deflatedSharpe'], 3)} | "
                 f"{'**BESTANDEN**' if v['passP1'] else 'verworfen'} |")
    L += ["", f"**P1-Überlebende:** {', '.join(rep['survivors']) if rep['survivors'] else 'keine'}", "",
          "## Empfindlichkeit (Netto USD)", "", "| Variante | S1 | S2 | S3 | S5 | L50 | L100 | L250 | L500 | Kontrolle Ø/Tag | ohne 5 beste Tage |",
          "|---|---|---|---|---|---|---|---|---|---|---|"]
    for n, v in rep["variants"].items():
        L.append(f"| {n} | {_f(v['M0'].get('net'))} | {_f(v['S2'].get('net'))} | {_f(v['S3'].get('net'))} | {_f(v['S5'].get('net'))} | "
                 f"{_f(v['L50'].get('net'))} | {_f(v['M0'].get('net'))} | {_f(v['L250'].get('net'))} | {_f(v['L500'].get('net'))} | "
                 f"{_f(v['control'].get('meanDayNet'))} | {_f(v['M0'].get('netWithoutBest5Days'))} |")
    L += ["", "## Erreichung vor dem ursprünglichen Stop (Anteil der M0-Trades) und BE+30", "",
          "| Variante | +10 | +20 | +30 | +40 | +50 | +60 | +80 | +100 | BE30: gekappte Gewinner | verhinderte Verluste | Netto-Effekt USD |",
          "|---|---|---|---|---|---|---|---|---|---|---|---|"]
    for n, v in rep["variants"].items():
        r = v["reachBeforeStop"]; b = v["be30"]
        L.append(f"| {n} | " + " | ".join(_f(r[str(x)], 3) for x in REACH_X) +
                 f" | {b['cutWinners']} | {b['preventedLosses']} | {_f(b['netEffect'])} |")
    L += ["", "## Ausgeschlossene Tage (nicht im Gate)", "", "| Variante | Trades | Netto USD | Netto mit diesen Tagen |", "|---|---|---|---|"]
    for n, v in rep["variants"].items():
        L.append(f"| {n} | {v['excludedDaysM0'].get('trades', 0)} | {_f(v['excludedDaysM0'].get('net'))} | {_f(v['withExcludedDaysNet'])} |")
    L += ["", "Tage: " + ", ".join(f"{e['day']} ({e['status']})" for e in rep["excludedDays"]) if rep["excludedDays"] else "Keine."]
    return "\n".join(L) + "\n"


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--workers", type=int, default=4)
    r.add_argument("--start", default=DEV[0]); r.add_argument("--end", default=DEV[1])
    q = sub.add_parser("report"); q.add_argument("--start", default=DEV[0]); q.add_argument("--end", default=DEV[1])
    q.add_argument("--log", action="store_true", help="Ergebnis ins Experimentprotokoll schreiben (nur Endlauf)")
    a = ap.parse_args(argv)
    return cmd_run(a) if a.cmd == "run" else cmd_report(a)


if __name__ == "__main__":
    sys.exit(main())
