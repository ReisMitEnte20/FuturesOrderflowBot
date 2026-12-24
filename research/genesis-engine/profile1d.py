"""GENESIS Tagesprofil-Cache (Market/Volume Profile) – nur Forschung, nur DEV-Block.

Je Handelstag und Sitzungsteil (ON = Sitzungsbeginn..09:30 ET, RTH = 09:30..16:00 ET bzw. Sitzungsende, POST = 16:00..Sitzungsende):
Volumen je Preis-Tick (gesamt, Kauf-, Verkaufsaggressor) und fuer RTH die TPO-Zahl je Preis (Anzahl 30-min-Perioden ab 09:30 mit Trade).
Ablage AUSSERHALB des Repos: A:/FOB-Data/_state/research/profile1d/<Jahr>/<Tag>.parquet + <Tag>.manifest.json + _manifest.json

Kennzahlen je Sitzungsteil (vorab festgelegt):
  POC = Preis mit dem hoechsten Volumen; Gleichstand -> naeher an der Mitte der Spanne; dann der tiefere Preis.
  Value Area 70 % (CBOT-Standardverfahren): ab POC je Schritt die zwei Ticks oberhalb gegen die zwei Ticks unterhalb vergleichen,
    das Paar mit mehr Volumen aufnehmen (Gleichstand -> oberhalb), bis >= 70 % des Sitzungsvolumens erreicht sind. Ueber ein
    dichtes Tick-Raster (fehlende Preise = 0). Am Rand wird nur die vorhandene Seite genommen.
  RTH zusaetzlich: poorHigh = TPO(Hoch) >= 2 und TPO(Hoch - 1 Tick) >= 2 (kein Exzess); poorLow spiegelbildlich.

  python profile1d.py build    [--start --end]     Tag fuer Tag ueber den Resource Guard (niedrige Prioritaet)
  python profile1d.py validate [--days N]          gegen Roh-Ticks/Manifest/1m-Cache und unabhaengige Neuberechnung
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import sys
import time
from datetime import date, datetime, timezone

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import globex  # noqa: E402

BUILD_VERSION = "profile1d-1"
CACHE = os.environ.get("FOB_PROFILE1D", "A:/FOB-Data/_state/research/profile1d")
DEV = ("2021-01-01", "2024-06-30")
GOOD = bars1m.GOOD
NS = 10 ** 9
MIN_NS = 60 * NS
VA_FRAC = 0.70
SESSIONS = ("ON", "RTH", "POST")


def et_ns(day: str, hh: int, mm: int) -> int:
    from zoneinfo import ZoneInfo
    d = date.fromisoformat(day)
    return int(datetime(d.year, d.month, d.day, hh, mm, tzinfo=ZoneInfo("America/New_York")).timestamp()) * NS


def windows(day: str) -> dict:
    s = globex.session(date.fromisoformat(day))
    st, en = int(s.start_utc.timestamp()) * NS, int(s.end_utc.timestamp()) * NS
    o, c = et_ns(day, 9, 30), min(et_ns(day, 16, 0), en)
    return {"ON": (st, o), "RTH": (o, c), "POST": (c, en)}


def value_area(prices: np.ndarray, vol: np.ndarray) -> dict:
    """POC/VAH/VAL nach dem Protokoll. prices aufsteigend (Ticks), vol >= 0. Rueckgabe ints."""
    lo_p, hi_p = int(prices.min()), int(prices.max())
    dense = np.zeros(hi_p - lo_p + 1, dtype=np.float64)
    dense[prices - lo_p] = vol
    mx = dense.max()
    cand = np.flatnonzero(dense == mx)
    mid = (len(dense) - 1) / 2.0
    poc_i = int(cand[np.lexsort((cand, np.abs(cand - mid)))[0]])
    total = dense.sum(); acc = dense[poc_i]; lo = hi = poc_i; n = len(dense)
    while acc < VA_FRAC * total and (lo > 0 or hi < n - 1):
        up = dense[hi + 1:min(n, hi + 3)].sum() if hi < n - 1 else -1.0
        dn = dense[max(0, lo - 2):lo].sum() if lo > 0 else -1.0
        if up >= dn:
            k = min(n - 1, hi + 2); acc += dense[hi + 1:k + 1].sum(); hi = k
        else:
            k = max(0, lo - 2); acc += dense[k:lo].sum(); lo = k
    return {"poc": lo_p + poc_i, "val": lo_p + lo, "vah": lo_p + hi, "high": hi_p, "low": lo_p,
            "volume": int(total), "vaVolume": int(dense[lo:hi + 1].sum())}


def build_profile(day: str, p, v, s, t) -> tuple[dict, dict]:
    """Reine Funktion: Ticks -> (Spalten je Sitzungsteil, Kennzahlen je Sitzungsteil)."""
    p = np.asarray(p, dtype=np.int64); v = np.asarray(v, dtype=np.int64); s = np.asarray(s, dtype=np.int64)
    t = np.asarray(t, dtype=np.int64)
    w = windows(day); cols = {"session": [], "price": [], "vol": [], "buy": [], "sell": [], "tpo": []}; stats = {}
    for name in SESSIONS:
        A, B = w[name]
        sel = (t >= A) & (t < B)
        if not sel.any():
            continue
        pp, vv, ss, tt = p[sel], v[sel], s[sel], t[sel]
        pr, inv = np.unique(pp, return_inverse=True)
        vol = np.bincount(inv, weights=vv).astype(np.int64)
        buy = np.bincount(inv, weights=np.where(ss > 0, vv, 0)).astype(np.int64)
        sell = np.bincount(inv, weights=np.where(ss < 0, vv, 0)).astype(np.int64)
        tpo = np.zeros(len(pr), dtype=np.int64)
        if name == "RTH":
            per = (tt - A) // (30 * MIN_NS)
            key = np.unique(inv.astype(np.int64) * 1000 + per)
            tpo = np.bincount((key // 1000).astype(np.int64), minlength=len(pr)).astype(np.int64)
        st = value_area(pr, vol)
        st.update({"buy": int(buy.sum()), "sell": int(sell.sum()), "trades": int(sel.sum()), "first": int(pp[0]), "last": int(pp[-1])})
        if name == "RTH":
            tp = dict(zip(pr.tolist(), tpo.tolist()))
            hi, lo = st["high"], st["low"]
            st["poorHigh"] = bool(tp.get(hi, 0) >= 2 and tp.get(hi - 1, 0) >= 2)
            st["poorLow"] = bool(tp.get(lo, 0) >= 2 and tp.get(lo + 1, 0) >= 2)
        stats[name] = st
        for k, arr in (("price", pr), ("vol", vol), ("buy", buy), ("sell", sell), ("tpo", tpo)):
            cols[k].append(arr)
        cols["session"].append(np.full(len(pr), name))
    out = {k: (np.concatenate(x) if x else np.array([])) for k, x in cols.items()}
    return out, stats


def path(day: str) -> str:
    return os.path.join(CACHE, day[:4], f"{day}.parquet")


def load(day: str) -> tuple[dict, dict] | None:
    """(Spalten, Kennzahlen) eines Tages oder None."""
    import pyarrow.parquet as pq
    pth = path(day); mp = pth.replace(".parquet", ".manifest.json")
    if not (os.path.exists(pth) and os.path.exists(mp)):
        return None
    tb = pq.read_table(pth)
    with open(mp, encoding="utf-8") as f:
        man = json.load(f)
    return {k: tb.column(k).to_numpy() for k in ("session", "price", "vol", "buy", "sell", "tpo")}, man["stats"]


def cmd_build(a) -> int:
    import pyarrow as pa
    import pyarrow.parquet as pq
    import research_register as rr
    import resource_guard as rgd
    rr.check_use(a.start, a.end, "development")
    os.makedirs(CACHE, exist_ok=True); skipped = {}
    with rgd.ResearchGuard("profile1d", f"GENESIS Profil-Cache {a.start}..{a.end}") as g:
        for day, src in g.iter_days(bars1m.ROOT, a.start, a.end):
            t0 = time.time()
            m = bars1m.src_manifest(day); st = (m or {}).get("status")
            if st not in GOOD:
                skipped[day] = st or "KEIN_MANIFEST"; g.done(day, {"skipped": skipped[day]}); continue
            out = path(day)
            if os.path.exists(out) and os.path.exists(out.replace(".parquet", ".manifest.json")):
                g.done(day); continue
            sha, size = bars1m._sha(src)
            tb = g.read_day(src, ["timestamp_utc", "price_ticks", "volume", "side"])
            p = tb.column("price_ticks").to_numpy(); v = tb.column("volume").to_numpy()
            s = tb.column("side").to_numpy(); t = tb.column("timestamp_utc").cast("int64").to_numpy()
            if np.any((s != 1) & (s != -1)):
                skipped[day] = "SEITE_UNBEKANNT"; g.done(day, {"skipped": "SEITE_UNBEKANNT"}); continue
            cols, stats = build_profile(day, p, v, s, t)
            tot = sum(x["volume"] for x in stats.values())
            if tot != int(v.sum()):
                raise RuntimeError(f"{day}: Profilvolumen {tot} != Tickvolumen {int(v.sum())}")
            os.makedirs(os.path.dirname(out), exist_ok=True)
            pq.write_table(pa.table({k: cols[k] for k in ("session", "price", "vol", "buy", "sell", "tpo")}), out + ".tmp", compression="zstd")
            os.replace(out + ".tmp", out)
            man = {"buildVersion": BUILD_VERSION, "day": day, "sourceSha256": sha, "sourceBytes": size, "sourceStatus": st,
                   "sourceTrades": int(len(t)), "sourceVolume": int(v.sum()), "stats": stats, "vaFrac": VA_FRAC,
                   "createdUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")}
            with open(out.replace(".parquet", ".manifest.json"), "w", encoding="utf-8") as f:
                json.dump(man, f, indent=1)
            g.done(day)
            print(f"{day} {time.time() - t0:.1f}s", flush=True)
    days = []
    for y in sorted(os.listdir(CACHE)):
        yd = os.path.join(CACHE, y)
        if os.path.isdir(yd):
            days += sorted(f[:10] for f in os.listdir(yd) if f.endswith(".parquet"))
    with open(os.path.join(CACHE, "_manifest.json"), "w", encoding="utf-8") as f:
        json.dump({"buildVersion": BUILD_VERSION, "count": len(days), "days": days, "skippedThisRun": skipped,
                   "updatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")}, f, indent=1)
    print(json.dumps({"cached": len(days), "skipped": skipped}))
    return 0


def cmd_validate(a) -> int:
    import resource_guard as rgd
    with open(os.path.join(CACHE, "_manifest.json"), encoding="utf-8") as f:
        days = json.load(f)["days"]
    pick = [days[i] for i in sorted(set(np.linspace(0, len(days) - 1, a.days).round().astype(int)))]
    rep = {"days": [], "ok": True}
    with rgd.ResearchGuard("profile1d-validate", "Profil-Cache Validierung") as g:
        for day in pick:
            tb = g.read_day(bars1m.src_path(day), ["timestamp_utc", "price_ticks", "volume", "side"])
            p = tb.column("price_ticks").to_numpy().astype(np.int64); v = tb.column("volume").to_numpy().astype(np.int64)
            s = tb.column("side").to_numpy().astype(np.int64); t = tb.column("timestamp_utc").cast("int64").to_numpy()
            cols, stats = load(day); man = bars1m.src_manifest(day); w = windows(day)
            chk = {"day": day, "volume": int(cols["vol"].sum()) == int(v.sum()) == int(man["volume"]),
                   "buy": int(cols["buy"].sum()) == int(man["buyVolume"]), "sell": int(cols["sell"].sum()) == int(man["sellVolume"])}
            # RTH unabhaengig: Volumen je Preis per Python-dict aus den Ticks; Summe gegen 1m-Cache
            A, B = w["RTH"]; sel = (t >= A) & (t < B); ref = {}
            for pr_, vv_ in zip(p[sel].tolist(), v[sel].tolist()):
                ref[pr_] = ref.get(pr_, 0) + vv_
            m = cols["session"] == "RTH"
            got = dict(zip(cols["price"][m].tolist(), cols["vol"][m].tolist()))
            chk["rthPerPrice"] = got == ref
            b = bars1m.load_bars(day)
            if b is not None:
                bm_ = (b["ts_utc"] >= A) & (b["ts_utc"] < B)
                chk["rthVsBars"] = int(b["buy_vol"][bm_].sum() + b["sell_vol"][bm_].sum()) == int(sum(ref.values()))
            rs = stats["RTH"]; mx = max(ref.values())
            chk["pocIsMax"] = ref.get(rs["poc"], 0) == mx
            chk["vaCoversPocAnd70"] = rs["val"] <= rs["poc"] <= rs["vah"] and rs["vaVolume"] >= VA_FRAC * rs["volume"]
            chk["ok"] = all(x for k, x in chk.items() if k != "day")
            rep["ok"] &= chk["ok"]; rep["days"].append(chk)
    os.makedirs(os.path.join(os.path.dirname(CACHE), "study9"), exist_ok=True)
    with open(os.path.join(os.path.dirname(CACHE), "study9", "profile1d_validation.json"), "w", encoding="utf-8") as f:
        json.dump(rep, f, indent=1)
    print(json.dumps(rep, indent=1))
    return 0 if rep["ok"] else 1


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    b = sub.add_parser("build"); b.add_argument("--start", default=DEV[0]); b.add_argument("--end", default=DEV[1])
    v = sub.add_parser("validate"); v.add_argument("--days", type=int, default=8)
    a = ap.parse_args(argv)
    return cmd_build(a) if a.cmd == "build" else cmd_validate(a)


if __name__ == "__main__":
    raise SystemExit(main())
