"""GENESIS 1-Minuten-Balken-Cache (nur Forschung, nur DEV-Block) fuer schnelle Batch-Tests.

Aus jeder Tagesdatei der Tick-DB (fob-tickdb-2, MNQ.CONT) werden Minutenbalken gebaut und AUSSERHALB des Repos abgelegt:
  A:/FOB-Data/_state/research/bars1m/<Jahr>/<Tag>.parquet  +  <Tag>.manifest.json  +  _manifest.json (Gesamt)

Spalten je Minute (nur Minuten mit Trades):
  m (Minute seit Sitzungsbeginn), ts_utc (Minutenbeginn, ns), et_hm (Minuten seit 00:00 ET), night (ET-Datum < Handelstag),
  o, h, l, c (Ticks), t_first, t_last (ns), buy_vol, sell_vol (Aggressor), n (Trades), vwap (Ticks, float),
  big_buy_vol, big_sell_vol (Trades mit Groesse >= BIG_LOT, fest vor jeder Auswertung)

  python bars1m.py build    [--start 2021-01-01 --end 2024-06-30]   Tag fuer Tag ueber den Resource Guard (niedrige Prioritaet)
  python bars1m.py validate [--days N]                             Balken gegen Roh-Ticks (Volumen, OHLC, Trades, Stichproben)

Kein Handel, keine Orders, keine Live-Dateien. Nur Status COMPLETE*/GOOD-Tage; andere werden uebersprungen und gelistet.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import sys
import time
from datetime import date, datetime, timezone
from zoneinfo import ZoneInfo

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import globex  # noqa: E402

BUILD_VERSION = "bars1m-1"
ROOT = os.environ.get("FOB_TICKDB", "A:/FOB-Data/TickDB-Continuous")
CACHE = os.environ.get("FOB_BARS1M", "A:/FOB-Data/_state/research/bars1m")
DEV = ("2021-01-01", "2024-06-30")
GOOD = ("COMPLETE_SINGLE_SOURCE", "COMPLETE")
BIG_LOT = 10                  # fest: grosse aggressive Order (Stichtag 2022-06-15: q99 = 3, q99.9 = 9 Kontrakte)
NS = 10 ** 9
MIN_NS = 60 * NS
ET = ZoneInfo("America/New_York")
COLS = ("m", "ts_utc", "et_hm", "night", "o", "h", "l", "c", "t_first", "t_last", "buy_vol", "sell_vol", "n", "vwap",
        "big_buy_vol", "big_sell_vol")


def src_path(day: str) -> str:
    return os.path.join(ROOT, "MNQ", "MNQ.CONT", day[:4], f"{day}.parquet")


def src_manifest(day: str) -> dict | None:
    p = src_path(day).replace(".parquet", ".manifest.json")
    if not os.path.exists(p):
        return None
    with open(p, encoding="utf-8") as f:
        return json.load(f)


def bar_path(day: str) -> str:
    return os.path.join(CACHE, day[:4], f"{day}.parquet")


def session_start_ns(day: str) -> int:
    s = globex.session(date.fromisoformat(day))
    return int(s.start_utc.timestamp()) * NS


def build_bars(day: str, p, v, s, t, start_ns: int) -> dict:
    """Reine Funktion: Ticks (Preis, Volumen, Seite +-1, Zeit ns, aufsteigend) -> Minutenbalken (nur Minuten mit Trades)."""
    p = np.asarray(p, dtype=np.int64); v = np.asarray(v, dtype=np.int64); s = np.asarray(s, dtype=np.int64)
    t = np.asarray(t, dtype=np.int64)
    if len(t) == 0:
        return {k: np.array([], dtype=np.int64) for k in COLS}
    if np.any(np.diff(t) < 0):
        raise ValueError(f"{day}: Zeitstempel nicht aufsteigend")
    mid = (t - start_ns) // MIN_NS
    st = np.flatnonzero(np.r_[True, np.diff(mid) != 0]); en = np.r_[st[1:], len(t)]
    m = mid[st]
    ts = start_ns + m * MIN_NS
    buy = np.where(s > 0, v, 0); sell = np.where(s < 0, v, 0)
    big = v >= BIG_LOT
    vol = np.add.reduceat(v, st)
    et_hm = np.empty(len(st), dtype=np.int64); night = np.empty(len(st), dtype=bool)
    d0 = date.fromisoformat(day)
    # ET-Versatz ist innerhalb einer Globex-Sitzung konstant (Umstellung So 02:00 ET, Sitzung ab 18:00 ET)
    off = int(datetime.fromtimestamp(start_ns / NS, timezone.utc).astimezone(ET).utcoffset().total_seconds()) * NS
    loc = ts + off
    sec_of_day = (loc // NS) % 86400
    et_hm[:] = sec_of_day // 60
    loc_days = (loc // NS) // 86400
    night[:] = loc_days < (datetime(d0.year, d0.month, d0.day, tzinfo=timezone.utc).timestamp() // 86400)
    return {"m": m.astype(np.int64), "ts_utc": ts.astype(np.int64), "et_hm": et_hm, "night": night,
            "o": p[st], "h": np.maximum.reduceat(p, st), "l": np.minimum.reduceat(p, st), "c": p[en - 1],
            "t_first": t[st], "t_last": t[en - 1], "buy_vol": np.add.reduceat(buy, st), "sell_vol": np.add.reduceat(sell, st),
            "n": (en - st).astype(np.int64), "vwap": np.add.reduceat(p * v, st) / np.maximum(vol, 1),
            "big_buy_vol": np.add.reduceat(np.where(big & (s > 0), v, 0), st),
            "big_sell_vol": np.add.reduceat(np.where(big & (s < 0), v, 0), st)}


def load_bars(day: str) -> dict | None:
    """Balken eines Tages (dict von numpy-Arrays) oder None, wenn nicht im Cache."""
    import pyarrow.parquet as pq
    path = bar_path(day)
    if not os.path.exists(path):
        return None
    tb = pq.read_table(path)
    return {k: tb.column(k).to_numpy() for k in COLS}


def _sha(path: str) -> tuple[str, int]:
    h = hashlib.sha256(); n = 0
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk); n += len(chunk)
    return h.hexdigest(), n


def cmd_build(a) -> int:
    import pyarrow as pa
    import pyarrow.parquet as pq
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(a.start, a.end, "development")            # fail-closed: nur DEV
    os.makedirs(CACHE, exist_ok=True)
    built, skipped = {}, {}
    with rgd.ResearchGuard("bars1m", f"GENESIS 1m-Cache {a.start}..{a.end}") as g:
        for day, path in g.iter_days(ROOT, a.start, a.end):
            t0 = time.time()
            man = src_manifest(day)
            st = (man or {}).get("status")
            if st not in GOOD:
                skipped[day] = st or "KEIN_MANIFEST"; g.done(day, {"skipped": skipped[day]}); continue
            out = bar_path(day)
            if os.path.exists(out) and os.path.exists(out.replace(".parquet", ".manifest.json")):
                built[day] = True; g.done(day); continue
            sha, size = _sha(path)
            tb = g.read_day(path, ["timestamp_utc", "price_ticks", "volume", "side"])
            p = tb.column("price_ticks").to_numpy(); v = tb.column("volume").to_numpy()
            s = tb.column("side").to_numpy(); t = tb.column("timestamp_utc").cast("int64").to_numpy()
            if np.any((s != 1) & (s != -1)):
                skipped[day] = "SEITE_UNBEKANNT"; g.done(day, {"skipped": "SEITE_UNBEKANNT"}); continue
            b = build_bars(day, p, v, s, t, session_start_ns(day))
            os.makedirs(os.path.dirname(out), exist_ok=True)
            pq.write_table(pa.table({k: b[k] for k in COLS}), out + ".tmp", compression="zstd")
            os.replace(out + ".tmp", out)
            dm = {"buildVersion": BUILD_VERSION, "day": day, "sourceFile": os.path.relpath(path, ROOT).replace("\\", "/"),
                  "sourceSha256": sha, "sourceBytes": size, "sourceStatus": st, "sourceTrades": int(len(t)),
                  "sourceVolume": int(v.sum()), "bars": int(len(b["m"])), "barTrades": int(b["n"].sum()),
                  "barVolume": int(b["buy_vol"].sum() + b["sell_vol"].sum()), "bigLot": BIG_LOT,
                  "createdUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")}
            if dm["barTrades"] != dm["sourceTrades"] or dm["barVolume"] != dm["sourceVolume"]:
                raise RuntimeError(f"{day}: Balkensumme weicht von den Ticks ab")
            with open(out.replace(".parquet", ".manifest.json"), "w", encoding="utf-8") as f:
                json.dump(dm, f, indent=1)
            built[day] = True; g.done(day)
            print(f"{day} bars {dm['bars']} trades {dm['sourceTrades']} {time.time() - t0:.1f}s", flush=True)
    allm = {"buildVersion": BUILD_VERSION, "range": [a.start, a.end], "bigLot": BIG_LOT,
            "updatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")}
    days = []
    for y in sorted(os.listdir(CACHE)):
        yd = os.path.join(CACHE, y)
        if os.path.isdir(yd):
            days += sorted(f[:10] for f in os.listdir(yd) if f.endswith(".parquet"))
    allm["days"] = days; allm["count"] = len(days); allm["skippedThisRun"] = skipped
    with open(os.path.join(CACHE, "_manifest.json"), "w", encoding="utf-8") as f:
        json.dump(allm, f, indent=1)
    print(json.dumps({"cached": len(days), "skipped": skipped}, indent=1))
    return 0


def cmd_validate(a) -> int:
    """Balken gegen Roh-Ticks: Tages-Volumen/Trades/Kauf-/Verkaufsvolumen/OHLC gegen Manifest und eine unabhaengige
    Neuberechnung (Python-Schleife je Minute) fuer zufaellige Minuten."""
    import resource_guard as rgd
    with open(os.path.join(CACHE, "_manifest.json"), encoding="utf-8") as f:
        allm = json.load(f)
    days = allm["days"]
    idx = np.linspace(0, len(days) - 1, a.days).round().astype(int)
    pick = [days[i] for i in sorted(set(idx))]
    rep = {"days": [], "ok": True}
    rng = np.random.default_rng(6)
    with rgd.ResearchGuard("bars1m-validate", "1m-Cache Validierung") as g:
        for day in pick:
            tb = g.read_day(src_path(day), ["timestamp_utc", "price_ticks", "volume", "side"])
            p = tb.column("price_ticks").to_numpy().astype(np.int64); v = tb.column("volume").to_numpy().astype(np.int64)
            s = tb.column("side").to_numpy().astype(np.int64); t = tb.column("timestamp_utc").cast("int64").to_numpy()
            b = load_bars(day); man = src_manifest(day)
            chk = {"day": day,
                   "volume": int(b["buy_vol"].sum() + b["sell_vol"].sum()) == int(v.sum()) == int(man["volume"]),
                   "buyVolume": int(b["buy_vol"].sum()) == int(man["buyVolume"]),
                   "sellVolume": int(b["sell_vol"].sum()) == int(man["sellVolume"]),
                   "trades": int(b["n"].sum()) == len(t) == int(man["trades"]),
                   "open": int(b["o"][0]) == round(float(man["ohlc"]["open"]) * 4),
                   "high": int(b["h"].max()) == round(float(man["ohlc"]["high"]) * 4),
                   "low": int(b["l"].min()) == round(float(man["ohlc"]["low"]) * 4),
                   "close": int(b["c"][-1]) == round(float(man["ohlc"]["close"]) * 4)}
            st = session_start_ns(day); bad = 0
            for k in rng.choice(len(b["m"]), size=min(50, len(b["m"])), replace=False):
                lo = st + int(b["m"][k]) * MIN_NS; hi = lo + MIN_NS
                sel = (t >= lo) & (t < hi)
                pp, vv, ss = p[sel], v[sel], s[sel]
                ref = (int(pp[0]), int(pp.max()), int(pp.min()), int(pp[-1]), int(vv[ss > 0].sum()), int(vv[ss < 0].sum()),
                       int(sel.sum()), int(vv[(vv >= BIG_LOT) & (ss > 0)].sum()), int(vv[(vv >= BIG_LOT) & (ss < 0)].sum()))
                got = (int(b["o"][k]), int(b["h"][k]), int(b["l"][k]), int(b["c"][k]), int(b["buy_vol"][k]),
                       int(b["sell_vol"][k]), int(b["n"][k]), int(b["big_buy_vol"][k]), int(b["big_sell_vol"][k]))
                bad += ref != got
            chk["sampleMinutesMismatch"] = bad
            chk["ok"] = all(x for kk, x in chk.items() if kk not in ("day", "sampleMinutesMismatch")) and bad == 0
            rep["ok"] &= chk["ok"]; rep["days"].append(chk)
    print(json.dumps(rep, indent=1))
    os.makedirs(os.path.join(os.path.dirname(CACHE), "study6"), exist_ok=True)
    with open(os.path.join(os.path.dirname(CACHE), "study6", "bars1m_validation.json"), "w", encoding="utf-8") as f:
        json.dump(rep, f, indent=1)
    return 0 if rep["ok"] else 1


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    b = sub.add_parser("build"); b.add_argument("--start", default=DEV[0]); b.add_argument("--end", default=DEV[1])
    v = sub.add_parser("validate"); v.add_argument("--days", type=int, default=8)
    a = ap.parse_args(argv)
    return cmd_build(a) if a.cmd == "build" else cmd_validate(a)


if __name__ == "__main__":
    raise SystemExit(main())
