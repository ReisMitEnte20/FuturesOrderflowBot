"""GENESIS Studie C02X – Nachtest STUDY11/C02 („Rauschband") auf den reservierten Bloecken Y2019 (robustness) und Y2020 (stress).

Protokoll: docs/genesis/STUDY_C02X_PROTOKOLL.md (Entwurf: STUDY_C02X_PROTOKOLL_ENTWURF.md). Harte Sperre: jeder Befehl, der
reservierte Daten beruehrt, verlangt --approved-by-user <ISO-Datum> UND einen eingefrorenen, unveraenderten C02X-Lock.

  python study_c02x.py freeze  --approved-by-user 2026-12-24 --version c02x-v1   Lock schreiben (einmalig)
  python study_c02x.py run     --approved-by-user 2026-12-24 [--out DIR]         Balken + tickgenau, Checkpoint je Tag
  python study_c02x.py report  --approved-by-user 2026-12-24 [--out DIR] [--log] K1-K7 je Block und gesamt; --log nur nach
                                                                                  vollstaendigem, gueltigem Lauf (2 Eintraege)
  python study_c02x.py parity-dev [--out DIR]   NUR DEV: Motor gegen Audit (flat1559, fixedexit1559) – keine Sperre noetig

C02 unveraendert ueber study11.na_checks/na_run/Hist11/day_update/controls (study11.py bleibt unangetastet). Einzige Aenderung:
Flat 15:59 ET (batch1m.flat_ns) fuer Ausfuehrung, Kontrollen, Beta-Raster und Placebo (a'') ueber die Tagessicht DayX; die
Historie (Band, Gap, Katastrophen-Stop) wird wie in Studie 11 mit Day11 fortgeschrieben.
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
from datetime import date, datetime, timezone

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import study11 as s11  # noqa: E402
import batch1m as b6  # noqa: E402
import bars1m  # noqa: E402
import research_register as rr  # noqa: E402

MIN_NS = b6.MIN_NS
REPO = rr.REPO
LOCK = os.path.join(REPO, "docs", "genesis", "STUDY_C02X_PROTOKOLL.lock.json")
PROTOCOL = "docs/genesis/STUDY_C02X_PROTOKOLL.md"
LOCK_FILES = [PROTOCOL] + [f"research/genesis-engine/{f}" for f in (
    "study_c02x.py", "build_bars_x.py", "test_study_c02x.py", "study11.py", "audit_c02.py", "batch1m.py", "bars1m.py",
    "fastexec.py", "tickengine.py", "risk.py")]
STATE = os.environ.get("FOB_RESEARCH_STATE", "A:/FOB-Data/_state/research")
XCACHE = os.environ.get("FOB_BARS1M_X", os.path.join(STATE, "bars1m_x"))
OUT = os.environ.get("FOB_C02X_OUT", os.path.join(STATE, "study_c02x"))
BLOCKS = {"Y2019": ("2019-05-06", "2019-12-31", "robustness"), "Y2020": ("2020-01-01", "2020-12-31", "stress")}
MAX_MEAN_ABS_DELTA = 1.00          # USD je Trade, Tick gegen Balken; darueber ist der Lauf ungueltig
STRATEGY, CONFIG = "STUDY_C02X/C02", "C02X-M0"


class GateError(RuntimeError):
    pass


# --------------------------------------------------------------------------------------------- harte Sperre
def gate(approved_by_user: str | None, lock_path: str | None = None, today: date | None = None) -> dict:
    """Ohne ausdrueckliche Freigabe (ISO-Datum, nicht in der Zukunft) und eingefrorenen, unveraenderten Lock: Abbruch."""
    if not approved_by_user:
        raise GateError("Gesperrt: --approved-by-user <JJJJ-MM-TT> fehlt. C02X verbraucht Y2019/Y2020 einmalig und laeuft nur "
                        "nach ausdruecklicher Freigabe des Nutzers.")
    try:
        d = date.fromisoformat(approved_by_user)
    except ValueError:
        raise GateError(f"Gesperrt: --approved-by-user '{approved_by_user}' ist kein ISO-Datum (JJJJ-MM-TT).") from None
    if d > (today or date.today()):
        raise GateError(f"Gesperrt: Freigabedatum {d} liegt in der Zukunft.")
    v = rr.verify_freeze(lock_path or LOCK)
    if not v.get("frozen"):
        raise GateError(f"Gesperrt: C02X-Lock fehlt ({lock_path or LOCK}). Erst 'study_c02x.py freeze' nach Freigabe.")
    if not v.get("ok"):
        raise GateError(f"Gesperrt: C02X-Lock verletzt, geaenderte Dateien: {v.get('changed')}")
    return v | {"approvedByUser": d.isoformat()}


def use_day(day: str) -> tuple[str, str]:
    """Registerpruefung je Tag: 2019 -> 'robustness', sonst 'stress'. DEV/VAL/FINAL und 2019 vor dem 06.05. werden verweigert."""
    purpose = "robustness" if day[:4] == "2019" else "stress"
    ids = rr.check_use(day, day, purpose)
    blk = ids[0]
    if blk not in BLOCKS or BLOCKS[blk][2] != purpose:
        raise rr.RegisterViolation(f"{day}: Block {blk} gehoert nicht zu C02X")
    return blk, purpose


# --------------------------------------------------------------------------------------------- Tagessicht / Lauf
class DayX(s11.Day11):
    """Wie Day11 (s0 = Sitzungsbeginn), aber Flat 15:59 ET bzw. Sitzungsende - 1 min, falls frueher (Protokoll/Paper)."""

    def __init__(self, day: str, b: dict):
        super().__init__(day, b)
        self.flat = b6.flat_ns(day)


def xbar_path(day: str, cache: str | None = None) -> str:
    return os.path.join(cache or XCACHE, day[:4], f"{day}.parquet")


def load_xbars(day: str, cache: str | None = None) -> dict | None:
    import pyarrow.parquet as pq
    p = xbar_path(day, cache)
    if not os.path.exists(p):
        return None
    tb = pq.read_table(p)
    return {k: tb.column(k).to_numpy() for k in bars1m.COLS}


def run_day_x(b: dict, day: str, hist: s11.Hist11, trade: bool, tv: float, fee: float) -> tuple[dict, dict]:
    import audit_c02 as au
    dv11 = s11.Day11(day, b); dvx = DayX(day, b)
    f6 = b6.features(dv11)
    res = {"day": day, "warmup": not trade, "grid": s11.session_grid(dvx), "flat": int(dvx.flat), "s0": int(dvx.s0)}
    if trade:
        checks = s11.na_checks(dvx, hist); cat = b6._cat_stop(hist.h6)
        tr = {name: (s11.na_run(dvx, checks, cat, slip, tv, fee) if cat else []) for name, slip in b6.SLIPS.items()}
        res["trades"] = tr; res["nChecks"] = len(checks)
        res["ctrl"] = s11.controls(dvx, "C02", tr["S1"], tv, fee)            # dir = K6, time = altes Placebo (nur Bericht)
        res["a2"] = au.fixed_exit_pair(dvx, tr["S1"], tv, fee)                 # K7
        res["flat1659"] = s11.na_run(dv11, s11.na_checks(dv11, hist), cat, 1, tv, fee) if cat else []   # nur Bericht
    return res, s11.day_update(dv11, f6)


def tick_rows(day: str, p, t, trades: dict, tv: float, fee: float) -> list[dict]:
    import audit_c02 as au
    rows = []
    for name, slip in (("S1", 1), ("S2", 2)):
        for tr in trades[name]:
            x = au.tick_trade(day, p, t, tr, slip, tv, fee, tr["exit_plan"])
            rows.append({"slip": name, "T": tr["T"], "side": tr["side"], "barNet": tr["net"],
                         "tickNet": None if x is None else round(float(x.net_usd), 4), "tickReason": None if x is None else x.reason})
    return rows


def x_days(cache: str | None = None) -> list[str]:
    path = os.path.join(cache or XCACHE, "_manifest.json")
    if not os.path.exists(path):
        raise GateError(f"Kein C02X-Balkencache ({path}). Erst build_bars_x.py ausfuehren.")
    with open(path, encoding="utf-8") as fh:
        m = json.load(fh)
    if not m.get("complete"):
        raise GateError("C02X-Balkencache unvollstaendig (build_bars_x.py nicht fertig) - erst fortsetzen.")
    return [d for d in m["days"] if any(a <= d <= e for a, e, _ in BLOCKS.values())]


def cmd_run(a) -> int:
    import resource_guard as rgd
    gate(a.approved_by_user, a.lock)
    for blk, (s, e, pur) in BLOCKS.items():
        rr.check_use(s, e, pur)
    out = a.out; os.makedirs(os.path.join(out, "days"), exist_ok=True)
    tv, fee = b6._cost()
    days = x_days(a.cache); hist = s11.Hist11()
    with rgd.ResearchGuard("study-c02x", "GENESIS C02X Y2019/Y2020") as g:
        for k, day in enumerate(days):
            path = os.path.join(out, "days", f"{day}.pkl")
            if os.path.exists(path):
                with open(path, "rb") as fh:
                    hist.add(pickle.load(fh)["upd"])
                continue
            blk, _ = use_day(day)
            g.check(); t0 = time.time()
            b = load_xbars(day, a.cache)
            if b is None or not len(b["m"]):
                continue
            res, upd = run_day_x(b, day, hist, k >= b6.WARMUP_DAYS, tv, fee)
            res["idx"] = k; res["upd"] = upd; res["block"] = blk
            if not res["warmup"]:
                trs = res["trades"]
                if trs["S1"] or trs["S2"]:
                    tb = g.read_day(bars1m.src_path(day), ["timestamp_utc", "price_ticks"])
                    p = tb.column("price_ticks").to_numpy().astype(np.int64); t = tb.column("timestamp_utc").cast("int64").to_numpy()
                    res["ticks"] = tick_rows(day, p, t, trs, tv, fee)
                else:
                    res["ticks"] = []
            with open(path + ".tmp", "wb") as fh:
                pickle.dump(res, fh)
            os.replace(path + ".tmp", path)
            hist.add(upd)
            if k % 25 == 0:
                print(f"{day} {k + 1}/{len(days)} {time.time() - t0:.2f}s", flush=True)
    return 0


# --------------------------------------------------------------------------------------------- Auswertung
def _pf(x: np.ndarray) -> float:
    l = -x[x <= 0].sum()
    return float(x[x > 0].sum() / l) if l > 0 else (float("inf") if len(x) else float("nan"))


def tick_validity(td: list[dict]) -> dict:
    rows = [r for d in td for r in d.get("ticks", [])]
    nbar = sum(len(d["trades"][s]) for d in td for s in ("S1", "S2"))
    miss = sum(1 for r in rows if r["tickNet"] is None)
    dl = np.array([abs(r["tickNet"] - r["barNet"]) for r in rows if r["tickNet"] is not None])
    mean = float(dl.mean()) if len(dl) else 0.0
    ok = len(rows) == nbar and miss == 0 and mean <= MAX_MEAN_ABS_DELTA
    return {"rows": len(rows), "barTrades": nbar, "tickMissing": miss, "meanAbsDelta": round(mean, 4),
            "maxAbsDelta": round(float(dl.max()), 4) if len(dl) else 0.0, "limit": MAX_MEAN_ABS_DELTA, "valid": bool(ok)}


def block_stats(td: list[dict], grids: np.ndarray, tv: float, fee: float) -> dict:
    import pulse_p1 as p1
    bar = {s: np.array([t["net"] for d in td for t in d["trades"][s]], float) for s in b6.SLIPS}
    side = np.array([t["side"] for d in td for t in d["trades"]["S1"]])
    tick = {s: np.array([r["tickNet"] for d in td for r in d.get("ticks", []) if r["slip"] == s and r["tickNet"] is not None], float)
            for s in ("S1", "S2")}
    dn_tick = np.array([sum(r["tickNet"] or 0.0 for r in d.get("ticks", []) if r["slip"] == "S1") for d in td], float)
    real = float(bar["S1"].sum())
    dirs = np.array([sum(d["ctrl"]["dir"][s] for d in td) for s in b6.SEEDS])
    olds = np.array([sum(d["ctrl"]["time"][s] for d in td) for s in b6.SEEDS])
    a2r = float(sum(d["a2"]["real"] for d in td)); a2p = np.array([sum(d["a2"]["placebo"][s] for d in td) for s in b6.SEEDS])
    ex = 0.0
    for d in td:
        for t in d["trades"]["S1"]:
            tm = int((t["T"] - d["s0"]) // MIN_NS); xm = int((min(t["exit_plan"], d["flat"]) - d["s0"]) // MIN_NS)
            bl = s11.baseline(grids, tm, xm, 1, tv, fee)
            if not math.isnan(bl):
                ex += t["net"] - bl
    sh = bar["S1"][side < 0] if len(side) else np.array([])
    srt = np.sort(dn_tick)[::-1]
    return {
        "tradedDays": len(td), "trades": int(len(bar["S1"])),
        "bars": {s: b6.metrics([t for d in td for t in d["trades"][s]]) for s in b6.SLIPS},
        "tick": {s: {"trades": int(len(v)), "net": round(float(v.sum()), 2), "pf": round(_pf(v), 4) if len(v) else None} for s, v in tick.items()},
        "barPF": round(_pf(bar["S1"]), 4) if len(bar["S1"]) else None,
        "pBootTick": round(float(p1.block_boot_p(dn_tick)), 4) if len(dn_tick) else float("nan"),
        "betaExcess": round(ex, 2),
        "long": round(float(bar["S1"][side > 0].sum()), 2) if len(side) else 0.0,
        "short": {"trades": int(len(sh)), "net": round(float(sh.sum()), 2), "pShortNegative": round(s11.side_negative_p(sh), 4)},
        "pDir": float(np.mean(dirs >= real)), "dirMean": round(float(dirs.mean()), 2),
        "a2": {"realHoldToFlat": round(a2r, 2), "placeboMean": round(float(a2p.mean()), 2), "placeboMax": round(float(a2p.max()), 2),
               "p": float(np.mean(a2p >= a2r))},
        "oldPlacebo": {"mean": round(float(olds.mean()), 2), "p": float(np.mean(olds >= real))},
        "flat1659Descriptive": b6.metrics([t for d in td for t in d.get("flat1659", [])]),
        "top10DaysShare": round(float(srt[:10].sum() / dn_tick.sum()), 4) if dn_tick.sum() > 0 else None,
        "daysOver3Trades": int(sum(len(d["trades"]["S1"]) > 3 for d in td)),
        "psr": round(b6.deflated_sharpe(dn_tick, [], 2), 4) if len(dn_tick) > 2 else float("nan"),
    }


def criteria(tot: dict, blocks: dict) -> dict:
    s2_bar = tot["bars"]["S2"].get("net", 0.0) or 0.0; s1_bar = tot["bars"]["S1"].get("net", 0.0) or 0.0
    sh = tot["short"]
    return {
        "K1": bool(s1_bar > 0 and (tot["barPF"] or 0) >= 1.10 and s2_bar > 0
                   and tot["tick"]["S1"]["net"] > 0 and (tot["tick"]["S1"]["pf"] or 0) >= 1.10 and tot["tick"]["S2"]["net"] > 0),
        "K2": bool(not math.isnan(tot["pBootTick"]) and tot["pBootTick"] < 0.10),
        "K3": bool(tot["betaExcess"] > 0),
        "K4": bool(all(b["trades"] > 0 and (b["barPF"] or 0) >= 0.90 and (b["tick"]["S1"]["pf"] or 0) >= 0.90 for b in blocks.values())),
        "K5": bool(not (sh["net"] < 0 and not math.isnan(sh["pShortNegative"]) and sh["pShortNegative"] < 0.10)),
        "K6": bool(tot["pDir"] < 0.10),
        "K7": bool(tot["a2"]["p"] < 0.10),
    }


def evaluate(days: list[dict], tv: float, fee: float) -> dict:
    td = [d for d in days if not d["warmup"]]
    if not td:
        raise GateError("Keine gehandelten Tage")
    grids = np.vstack([d["grid"] for d in td])
    blocks = {b: block_stats([d for d in td if d["block"] == b], grids, tv, fee) for b in BLOCKS}
    tot = block_stats(td, grids, tv, fee)
    val = tick_validity(td)
    K = criteria(tot, blocks)
    return {"blocks": blocks, "total": tot, "tickValidity": val, "criteria": K, "valid": val["valid"],
            "pass": bool(val["valid"] and all(K.values()))}


def complete(out: str, cache: str | None = None) -> tuple[bool, list[str]]:
    have = {f[:10] for f in os.listdir(os.path.join(out, "days")) if f.endswith(".pkl")}
    missing = [d for d in x_days(cache) if d not in have]
    return not missing, missing


def cmd_report(a) -> int:
    v = gate(a.approved_by_user, a.lock)
    tv, fee = b6._cost()
    ok, missing = complete(a.out, a.cache)
    days = b6.load_days(a.out)
    rep = {"study": "GENESIS C02X (Y2019 robustness + Y2020 stress)", "protocol": PROTOCOL, "lock": v,
           "complete": ok, "missingDays": missing[:20], "range": [days[0]["day"], days[-1]["day"]] if days else None}
    rep |= evaluate(days, tv, fee) if days else {"valid": False, "pass": False}
    with open(a.lock or LOCK, encoding="utf-8") as fh:
        runs0 = json.load(fh).get("experimentRunsAtFreeze")
    rep["multipleTesting"] = {"experimentRunsAtFreeze": runs0, "N_known": (runs0 or 0) + 1, "N_conservative": (runs0 or 0) + 31,
                              "note": "Placebo (a'') post hoc -> +1 im Budget"}
    with open(os.path.join(a.out, "study_c02x_report.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({k: rep.get(k) for k in ("complete", "valid", "pass", "criteria", "tickValidity")} |
                     {"total": {k: rep.get("total", {}).get(k) for k in ("trades", "barPF", "pBootTick", "betaExcess", "pDir", "a2")},
                      "blocks": {b: {"trades": s["trades"], "pf": s["barPF"], "net": s["bars"]["S1"].get("net")}
                                 for b, s in rep.get("blocks", {}).items()}}, indent=1, default=float))
    if a.log:
        if not ok:
            raise GateError(f"--log verweigert: Lauf unvollstaendig ({len(missing)} Tage fehlen)")
        if not rep["valid"]:
            raise GateError("--log verweigert: Lauf technisch ungueltig (Tick/Balken) - keine Auswertung")
        if any(e.get("strategy") == STRATEGY for e in rr._read_log(rr.LOG)):
            raise GateError("--log verweigert: C02X ist bereits geloggt (genau ein Lauf)")
        import study8 as s8
        prm = {"protocol": "STUDY_C02X_PROTOKOLL.md", "engine": "batch1m + fastexec", "flat": "15:59 ET", "slip": "S1 primaer, S2 Gate"}
        entries = []
        for b, (s, e, pur) in BLOCKS.items():
            st = rep["blocks"][b]
            entries.append((STRATEGY, CONFIG, prm, s, e, pur,
                            {"trades": st["trades"], "net": st["bars"]["S1"].get("net"), "pf": st["barPF"], "pDir": st["pDir"],
                             "pA2": st["a2"]["p"], "passTotal": rep["pass"], "criteriaTotal": rep["criteria"]}))
        before = s8.locked_log(entries)
        print(f"log: {before} -> {before + len(entries)}")
    return 0


# --------------------------------------------------------------------------------------------- Freeze / DEV-Paritaet
def cmd_freeze(a) -> int:
    if not a.approved_by_user:
        raise GateError("Gesperrt: --approved-by-user fehlt")
    date.fromisoformat(a.approved_by_user)
    if not os.path.exists(os.path.join(REPO, PROTOCOL)):
        raise GateError(f"{PROTOCOL} fehlt (Entwurf erst als Protokoll uebernehmen)")
    lk = rr.freeze_files(a.lock or LOCK, LOCK_FILES, a.version,
                         f"C02X vor jedem Zugriff auf Y2019/Y2020 eingefroren; Freigabe Nutzer {a.approved_by_user}; genau ein Lauf.")
    print(json.dumps(lk, indent=1))
    return 0


def cmd_parity_dev(a) -> int:
    """NUR DEV (Zweck development): Motor gegen Audit-Referenz (flat1559 je Trade, fixedexit1559 je Tag). Kein Log, keine Reserve."""
    import resource_guard as rgd
    rr.check_use(b6.DEV[0], b6.DEV[1], "development")
    tv, fee = b6._cost()
    aud = os.path.join(STATE, "audit_c02", "days"); fxp = os.path.join(STATE, "audit_c02", "fixedexit1559_days.json")
    fx = json.load(open(fxp, encoding="utf-8")) if os.path.exists(fxp) else {}
    days = b6.cache_days(b6.DEV[0], b6.DEV[1]); hist = s11.Hist11(); dmax = 0.0; a2max = 0.0; n = 0; net = 0.0; mism = []
    with rgd.ResearchGuard("study-c02x-parity", "C02X Motor gegen Audit (nur DEV)") as g:
        for k, day in enumerate(days):
            g.check()
            b = bars1m.load_bars(day)
            if b is None or not len(b["m"]):
                continue
            res, upd = run_day_x(b, day, hist, k >= b6.WARMUP_DAYS, tv, fee)
            hist.add(upd)
            if res["warmup"]:
                continue
            ref = pickle.load(open(os.path.join(aud, f"{day}.pkl"), "rb"))["flat1559"]
            got = res["trades"]["S1"]
            if len(ref) != len(got):
                mism.append(day); continue
            for x, y in zip(got, ref):
                dmax = max(dmax, abs(x["net"] - y["net"])); n += 1; net += x["net"]
            if day in fx:
                a2max = max(a2max, abs(res["a2"]["real"] - fx[day]["real"]),
                            max(abs(res["a2"]["placebo"][s] - fx[day]["placebo"][str(s)]) for s in b6.SEEDS))
    out = {"trades": n, "net": round(net, 2), "maxAbsDeltaVsAudit": dmax, "a2MaxAbsDelta": a2max, "countMismatchDays": mism}
    os.makedirs(a.out, exist_ok=True)
    with open(os.path.join(a.out, "parity_dev.json"), "w", encoding="utf-8") as fh:
        json.dump(out, fh, indent=1)
    print(json.dumps(out))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    for name in ("freeze", "run", "report"):
        p = sub.add_parser(name); p.add_argument("--approved-by-user", default=None); p.add_argument("--lock", default=None)
        p.add_argument("--out", default=OUT); p.add_argument("--cache", default=None)
        if name == "freeze":
            p.add_argument("--version", required=True)
        if name == "report":
            p.add_argument("--log", action="store_true")
    q = sub.add_parser("parity-dev"); q.add_argument("--out", default=os.path.join(STATE, "study_c02x_parity"))
    a = ap.parse_args(argv)
    try:
        return {"freeze": cmd_freeze, "run": cmd_run, "report": cmd_report, "parity-dev": cmd_parity_dev}[a.cmd](a)
    except (GateError, rr.RegisterViolation) as e:
        print(f"ABBRUCH: {e}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
