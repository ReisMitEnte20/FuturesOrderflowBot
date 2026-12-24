"""C02X: 1m-Balken fuer genau Y2019 (2019-05-06..12-31) und Y2020 mit der eingefrorenen Logik bars1m.build_bars.

Ziel AUSSERHALB des Repos und getrennt vom DEV-Cache: A:/FOB-Data/_state/research/bars1m_x/<Jahr>/<Tag>.parquet (+ Manifeste).
Harte Sperre wie study_c02x: --approved-by-user <ISO-Datum> UND eingefrorener, unveraenderter C02X-Lock, sonst Abbruch.
Registerpruefung je Tag (2019 'robustness', 2020 'stress'). Tag fuer Tag ueber den Resource Guard, Checkpoint/Fortsetzung.

  python build_bars_x.py --approved-by-user 2026-12-24

bars1m.py und der DEV-Cache bleiben unveraendert. Nur Status COMPLETE*-Tage; andere werden uebersprungen und gelistet.
"""
from __future__ import annotations

import argparse
import json
import os
import sys
import time
from datetime import datetime, timezone

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import study_c02x as sx  # noqa: E402

START, END = sx.BLOCKS["Y2019"][0], sx.BLOCKS["Y2020"][1]


def write_manifest(cache: str, skipped: dict, complete: bool) -> dict:
    days = []
    for y in sorted(os.listdir(cache)):
        yd = os.path.join(cache, y)
        if os.path.isdir(yd):
            days += sorted(f[:10] for f in os.listdir(yd) if f.endswith(".parquet"))
    m = {"buildVersion": bars1m.BUILD_VERSION, "purpose": "C02X", "range": [START, END], "bigLot": bars1m.BIG_LOT,
         "days": days, "count": len(days), "skipped": skipped, "complete": bool(complete),
         "updatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")}
    with open(os.path.join(cache, "_manifest.json"), "w", encoding="utf-8") as f:
        json.dump(m, f, indent=1)
    return m


def build(approved_by_user: str | None, cache: str | None = None, root: str | None = None, lock: str | None = None,
          state_dir: str | None = None, start: str = START, end: str = END) -> dict:
    import pyarrow as pa
    import pyarrow.parquet as pq
    import research_register as rr
    import resource_guard as rgd
    sx.gate(approved_by_user, lock)                                         # vor jedem Datenzugriff
    if start < START or end > END:
        raise sx.GateError(f"Bereich {start}..{end} ausserhalb Y2019/Y2020")
    for s, e, pur in sx.BLOCKS.values():
        rr.check_use(max(s, start), min(e, end), pur) if max(s, start) <= min(e, end) else None
    cache = cache or sx.XCACHE; root = root or bars1m.ROOT
    if os.path.abspath(cache) == os.path.abspath(bars1m.CACHE):
        raise sx.GateError("Ziel ist der DEV-Cache - verweigert")
    os.makedirs(cache, exist_ok=True)
    skipped = {}
    kw = {"state_dir": state_dir} if state_dir else {}
    with rgd.ResearchGuard("bars1m-x", f"C02X 1m-Cache {start}..{end}", **kw) as g:
        for day, path in g.iter_days(root, start, end):
            sx.use_day(day)                                                 # Registerpruefung je Tag
            t0 = time.time()
            man_p = path.replace(".parquet", ".manifest.json")
            man = json.load(open(man_p, encoding="utf-8")) if os.path.exists(man_p) else None
            st = (man or {}).get("status")
            if st not in bars1m.GOOD:
                skipped[day] = st or "KEIN_MANIFEST"; g.done(day, {"skipped": skipped[day]}); continue
            out = sx.xbar_path(day, cache)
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
            dm = {"buildVersion": bars1m.BUILD_VERSION, "day": day, "sourceFile": os.path.relpath(path, root).replace("\\", "/"),
                  "sourceSha256": sha, "sourceBytes": size, "sourceStatus": st, "sourceTrades": int(len(t)),
                  "sourceVolume": int(v.sum()), "bars": int(len(b["m"])), "barTrades": int(b["n"].sum()),
                  "barVolume": int(b["buy_vol"].sum() + b["sell_vol"].sum()), "bigLot": bars1m.BIG_LOT,
                  "createdUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")}
            if dm["barTrades"] != dm["sourceTrades"] or dm["barVolume"] != dm["sourceVolume"]:
                raise RuntimeError(f"{day}: Balkensumme weicht von den Ticks ab")
            with open(out.replace(".parquet", ".manifest.json"), "w", encoding="utf-8") as f:
                json.dump(dm, f, indent=1)
            g.done(day)
            print(f"{day} bars {dm['bars']} trades {dm['sourceTrades']} {time.time() - t0:.1f}s", flush=True)
        prev = {k: v.get("skipped") for k, v in g.ckpt["done"].items() if isinstance(v, dict) and v.get("skipped")}
    return write_manifest(cache, prev | skipped, complete=True)


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--approved-by-user", default=None); ap.add_argument("--lock", default=None)
    ap.add_argument("--cache", default=None)
    a = ap.parse_args(argv)
    try:
        m = build(a.approved_by_user, a.cache, lock=a.lock)
    except (sx.GateError, Exception) as e:
        import research_register as rr
        if isinstance(e, (sx.GateError, rr.RegisterViolation)):
            print(f"ABBRUCH: {e}", file=sys.stderr)
            return 2
        raise
    print(json.dumps({"cached": m["count"], "skipped": m["skipped"], "complete": m["complete"]}, indent=1))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
