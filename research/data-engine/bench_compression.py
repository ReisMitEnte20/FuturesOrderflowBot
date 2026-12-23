r"""Kompressions-Benchmark fuer das Tick-Speicherformat (GENESIS Schritt 4).

Liest Probe-Rohdateien (ndjson {"t","p","v","d","td","cd"}) und schreibt jede in mehreren
Parquet-Varianten in ein Arbeitsverzeichnis. Je Variante: Groesse, Bytes/Tick, Schreib-/Lesezeit
(pyarrow, duckdb, polars), RSS-Zuwachs beim Lesen und eine verlustfreie Rueckpruefung gegen die
Rohdaten (Reihenfolge, Zeit, Preis, Menge, beide Seitenfelder) plus kanonischer SHA-256.

Die Rohdateien werden nur gelesen. Ausfuehren mit python -I.
  python -I bench_compression.py --out A:/FOB-Data/bench raw1.ndjson raw2.ndjson ...
"""
import argparse
import hashlib
import json
import os
import sys
import time

import numpy as np
import polars as pl
import pyarrow as pa
import pyarrow.parquet as pq

SIDE = {"Buy": 1, "Sell": -1, "None": 0, "": 0}
TICK = 0.25


def load_raw(path):
    """ndjson -> numpy-Spalten; prueft, dass jede Zeile exakt abbildbar ist."""
    df = pl.read_ndjson(path, schema={"t": pl.Utf8, "p": pl.Float64, "v": pl.Int64,
                                      "d": pl.Utf8, "td": pl.Utf8, "cd": pl.Utf8})
    t = df["t"].to_numpy()
    # 'YYYY-MM-DDTHH:MM:SS.fffffffZ' -> ns; numpy parst 7 Nachkommastellen exakt
    ts = np.array([s[:-1] for s in t], dtype="datetime64[ns]").astype(np.int64)
    p = df["p"].to_numpy()
    pt = np.rint(p / TICK).astype(np.int64)
    if not np.array_equal(pt * TICK, p):
        raise ValueError("Preis nicht auf 0,25-Raster")
    v = df["v"].to_numpy().astype(np.int64)
    sides = {}
    for k in ("d", "td", "cd"):
        col = df[k].fill_null("").to_list()
        unknown = set(col) - set(SIDE)
        if unknown:
            raise ValueError(f"unbekannte Seite {unknown} in {k}")
        sides[k] = np.array([SIDE[x] for x in col], dtype=np.int8)
    return {"ts": ts, "price_ticks": pt, "volume": v, "side": sides["d"],
            "side_tick": sides["td"], "side_cum": sides["cd"]}


def canonical_sha(c):
    rec = np.empty(len(c["ts"]), dtype=[("ts", "<i8"), ("p", "<i8"), ("v", "<i8"),
                                         ("s", "i1"), ("st", "i1"), ("sc", "i1")])
    rec["ts"], rec["p"], rec["v"] = c["ts"], c["price_ticks"], c["volume"]
    rec["s"], rec["st"], rec["sc"] = c["side"], c["side_tick"], c["side_cum"]
    return hashlib.sha256(rec.tobytes()).hexdigest()


def table_v2(c, narrow=True):
    it = pa.int32() if narrow else pa.int64()
    return pa.table({
        "ts_ns": pa.array(c["ts"], pa.int64()),
        "price_ticks": pa.array(c["price_ticks"], it),
        "volume": pa.array(c["volume"], it),
        "side": pa.array(c["side"], pa.int8()),
        "side_tick": pa.array(c["side_tick"], pa.int8()),
        "side_cum": pa.array(c["side_cum"], pa.int8()),
    })


def variants():
    out = []
    for lvl in (1, 3, 6, 9, 12, 15, 19):
        out.append({"name": f"v2-dict-zstd{lvl}", "level": lvl, "enc": None, "rg": 1 << 20})
    for lvl in (3, 9, 15, 19):
        out.append({"name": f"v2-delta-zstd{lvl}", "level": lvl, "rg": 1 << 20,
                    "enc": {"ts_ns": "DELTA_BINARY_PACKED", "price_ticks": "DELTA_BINARY_PACKED"}})
    out.append({"name": "v2-delta-zstd9-rg128k", "level": 9, "rg": 1 << 17,
                "enc": {"ts_ns": "DELTA_BINARY_PACKED", "price_ticks": "DELTA_BINARY_PACKED"}})
    out.append({"name": "v2-delta-zstd9-rg4M", "level": 9, "rg": 1 << 22,
                "enc": {"ts_ns": "DELTA_BINARY_PACKED", "price_ticks": "DELTA_BINARY_PACKED"}})
    out.append({"name": "v2-bss-zstd9", "level": 9, "rg": 1 << 20,
                "enc": {"ts_ns": "BYTE_STREAM_SPLIT", "price_ticks": "BYTE_STREAM_SPLIT"}})
    out.append({"name": "v2-wide64-dict-zstd9", "level": 9, "enc": None, "rg": 1 << 20, "wide": True})
    return out


def rss():
    try:
        import psutil
        return psutil.Process().memory_info().rss
    except Exception:
        return 0


def write(tbl, path, v):
    kw = dict(compression="zstd", compression_level=v["level"], row_group_size=v["rg"],
              write_statistics=True)
    if v.get("enc"):
        kw["use_dictionary"] = [n for n in tbl.column_names if n not in v["enc"]]
        kw["column_encoding"] = v["enc"]
    t0 = time.perf_counter()
    pq.write_table(tbl, path, **kw)
    return time.perf_counter() - t0


def verify(path, c, sha):
    t = pq.read_table(path)
    back = {"ts": t["ts_ns"].to_numpy(), "price_ticks": t["price_ticks"].to_numpy().astype(np.int64),
            "volume": t["volume"].to_numpy().astype(np.int64), "side": t["side"].to_numpy(),
            "side_tick": t["side_tick"].to_numpy(), "side_cum": t["side_cum"].to_numpy()}
    same = all(np.array_equal(back[k], c[k]) for k in c)
    return same and canonical_sha(back) == sha


def read_times(path):
    import duckdb
    r = {}
    m0 = rss()
    t0 = time.perf_counter(); t = pq.read_table(path); r["pyarrowS"] = time.perf_counter() - t0
    r["pyarrowRssMB"] = round((rss() - m0) / 1e6, 1)
    del t
    t0 = time.perf_counter()
    q = duckdb.sql(f"select count(*), sum(volume) from read_parquet('{path}')").fetchall()
    r["duckdbAggS"] = time.perf_counter() - t0
    t0 = time.perf_counter()
    pl.scan_parquet(path).select(pl.len(), pl.col("volume").sum()).collect()
    r["polarsAggS"] = time.perf_counter() - t0
    r["duckdbRows"] = q[0][0]
    return {k: (round(x, 4) if isinstance(x, float) else x) for k, x in r.items()}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", required=True)
    ap.add_argument("--v1", nargs="*", default=[], help="vorhandene v1-Parquet zum Vergleich")
    ap.add_argument("raw", nargs="+")
    a = ap.parse_args()
    os.makedirs(a.out, exist_ok=True)
    report = {"bench": "fob-compression-1", "pyarrow": pa.__version__, "days": [], "v1": []}
    for p in a.v1:
        report["v1"].append({"file": os.path.basename(p), "bytes": os.path.getsize(p),
                             "rows": pq.ParquetFile(p).metadata.num_rows, **read_times(p)})
    totals = {}
    for raw in a.raw:
        t0 = time.perf_counter(); c = load_raw(raw); parse = time.perf_counter() - t0
        n = len(c["ts"]); sha = canonical_sha(c)
        day = {"raw": os.path.basename(raw), "rawBytes": os.path.getsize(raw), "ticks": n,
               "parseS": round(parse, 2), "sha256": sha,
               "dEqualsTd": bool(np.array_equal(c["side"], c["side_tick"])),
               "tdEqualsCd": bool(np.array_equal(c["side_tick"], c["side_cum"])),
               "subMsZeroShare": round(float(np.mean(c["ts"] % 1_000_000 == 0)), 4),
               "maxVolume": int(c["volume"].max()), "variants": []}
        # Kompaktvergleich: Rohdatei zstd-komprimiert (Referenz "nur Rohdaten packen")
        with open(raw, "rb") as f:
            buf = f.read()
        for lvl in (9, 19):
            t1 = time.perf_counter(); z = pa.Codec("zstd", lvl).compress(buf)
            day["variants"].append({"name": f"raw-ndjson-zstd{lvl}", "bytes": z.size,
                                    "bytesPerTick": round(z.size / n, 3),
                                    "writeS": round(time.perf_counter() - t1, 2), "lossless": True})
        del buf
        for v in variants():
            tbl = table_v2(c, narrow=not v.get("wide"))
            path = os.path.join(a.out, f"{os.path.basename(raw)[:40]}.{v['name']}.parquet")
            w = write(tbl, path, v)
            size = os.path.getsize(path)
            ok = verify(path, c, sha)
            row = {"name": v["name"], "bytes": size, "bytesPerTick": round(size / n, 3),
                   "writeS": round(w, 3), "lossless": ok, **read_times(path)}
            day["variants"].append(row)
            totals.setdefault(v["name"], [0, 0, True])
            totals[v["name"]][0] += size; totals[v["name"]][1] += n
            totals[v["name"]][2] &= ok
            os.remove(path)
        report["days"].append(day)
        print(f"{day['raw']}: {n} ticks, parse {parse:.1f}s", file=sys.stderr)
    report["summary"] = sorted(
        ({"name": k, "bytes": b, "bytesPerTick": round(b / n, 3), "allLossless": ok}
         for k, (b, n, ok) in totals.items()), key=lambda r: r["bytes"])
    with open(os.path.join(a.out, "compression_report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1)
    for r in report["summary"]:
        print(f"{r['name']:28s} {r['bytes']/1e6:8.2f} MB  {r['bytesPerTick']:6.3f} B/tick  lossless={r['allLossless']}")


if __name__ == "__main__":
    main()
