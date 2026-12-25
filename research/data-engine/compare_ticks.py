"""Tick-fuer-Tick-Vergleich zweier Quellen im selben Zeitfenster (nur lesend).

Zweck: Endloskontrakt (ATAS-API/Replay) gegen eigene Monatskontrakt-Aufnahmen pruefen —
gleiche Einzeltrades? Preise verschoben (Back-Adjustment)? Aggressor, Volumen, Delta gleich?

Quellen (Format wird an der Endung erkannt):
  *.ndjson      FobApiProbe-Tickdatei   {"t","p","v","d"}
  *.jsonl.gz    TickStore-Tagesdatei    {"t","p","q","a"}
  *.parquet     Tick-Datenbank (fob-tickdb-1)

  python -I compare_ticks.py A B --from 2026-12-03T14:30:00Z --to 2026-12-03T15:00:00Z [--out bericht.json]

Abgleich je Trade ueber (Zeitstempel auf 100 ns, Preis, Volumen, Seite) als Multimenge. Zusaetzlich die
haeufigste Preisdifferenz bei gleichem Zeitstempel (Hinweis auf verschobene Preise) und ein Minutenvergleich.
"""
from __future__ import annotations

import argparse
import gzip
import json
import sys
from collections import Counter
from datetime import datetime, timezone


def _ts(s: str) -> str:
    """ISO-Zeit auf 7 Nachkommastellen normieren (ATAS-Ticks = 100 ns)."""
    s = s.rstrip("Z")
    if "." in s:
        a, b = s.split(".", 1)
        s = a + "." + (b + "0000000")[:7]
    else:
        s += ".0000000"
    return s + "Z"


def _side(x) -> str:
    x = (x or "").strip().lower()
    return "B" if x.startswith("b") else "S" if x.startswith("s") else "?"


def load(path: str, t_from: str, t_to: str) -> list[tuple[str, float, int, str]]:
    f, t = _ts(t_from), _ts(t_to)
    out = []
    if path.endswith(".parquet"):
        import pyarrow.parquet as pq
        import pyarrow.compute as pc
        tab = pq.read_table(path, columns=["timestamp_utc", "price", "volume", "aggressor_side"])
        lo = datetime.fromisoformat(t_from.replace("Z", "+00:00"))
        hi = datetime.fromisoformat(t_to.replace("Z", "+00:00"))
        ts = tab.column("timestamp_utc")
        tab = tab.filter(pc.and_(pc.greater_equal(ts, lo), pc.less(ts, hi)))
        ns = tab.column("timestamp_utc").cast("int64").to_pylist()
        for n, p, v, a in zip(ns, tab.column("price").to_pylist(), tab.column("volume").to_pylist(),
                              tab.column("aggressor_side").to_pylist()):
            sec, frac = divmod(n, 1_000_000_000)
            iso = datetime.fromtimestamp(sec, timezone.utc).strftime("%Y-%m-%dT%H:%M:%S") + f".{frac // 100:07d}Z"
            out.append((iso, float(p), int(v), _side(a)))
        return out
    op = gzip.open if path.endswith(".gz") else open
    with op(path, "rt", encoding="utf-8") as fh:
        for line in fh:
            if not line.strip():
                continue
            o = json.loads(line)
            ts = _ts(o["t"])
            if ts < f or ts >= t:
                continue
            out.append((ts, float(o["p"]), int(o.get("v", o.get("q", 0))), _side(o.get("d", o.get("a")))))
    return out


def _minutes(rows):
    m = {}
    for ts, p, v, s in rows:
        k = ts[:16]
        r = m.setdefault(k, [p, p, p, p, 0, 0])
        r[1] = max(r[1], p); r[2] = min(r[2], p); r[3] = p
        r[4] += v; r[5] += v if s == "B" else -v if s == "S" else 0
    return m


def compare(a: list, b: list) -> dict:
    ca, cb = Counter(a), Counter(b)
    matched = sum((ca & cb).values())
    # Preisversatz: gleiche Zeit + gleiches Volumen + gleiche Seite, abweichender Preis
    by_key_b = {}
    for ts, p, v, s in b:
        by_key_b.setdefault((ts, v, s), []).append(p)
    diffs = Counter()
    for ts, p, v, s in a:
        ps = by_key_b.get((ts, v, s))
        if ps:
            diffs[round(p - ps[0], 4)] += 1
    ma, mb = _minutes(a), _minutes(b)
    common = sorted(set(ma) & set(mb))
    vol_eq = sum(1 for k in common if ma[k][4] == mb[k][4])
    delta_eq = sum(1 for k in common if ma[k][5] == mb[k][5])
    close_diff = Counter(round(ma[k][3] - mb[k][3], 4) for k in common)

    def stats(rows):
        vol = sum(r[2] for r in rows)
        buy = sum(r[2] for r in rows if r[3] == "B")
        sell = sum(r[2] for r in rows if r[3] == "S")
        return {"trades": len(rows), "volume": vol, "buyVolume": buy, "sellVolume": sell, "delta": buy - sell,
                "withoutAggressor": sum(1 for r in rows if r[3] == "?"),
                "first": rows[0][0] if rows else None, "last": rows[-1][0] if rows else None,
                "priceMin": min((r[1] for r in rows), default=None), "priceMax": max((r[1] for r in rows), default=None)}

    n = max(len(a), len(b)) or 1
    top_shift = diffs.most_common(1)[0] if diffs else (None, 0)
    return {
        "a": stats(a), "b": stats(b),
        "matchedTrades": matched, "onlyA": len(a) - matched, "onlyB": len(b) - matched,
        "matchPct": round(100.0 * matched / n, 3),
        "priceShiftAtSameTime": {"mostCommon": top_shift[0], "count": top_shift[1],
                                 "distinctShifts": len(diffs), "top": diffs.most_common(5)},
        "minutes": {"common": len(common), "onlyA": len(set(ma) - set(mb)), "onlyB": len(set(mb) - set(ma)),
                    "volumeEqual": vol_eq, "deltaEqual": delta_eq, "closeDiffTop": close_diff.most_common(3)},
        "verdict": verdict(matched, len(a), len(b), top_shift[0]),
    }


def verdict(matched: int, na: int, nb: int, shift) -> str:
    if na == 0 or nb == 0:
        return "KEINE_DATEN"
    pct = 100.0 * matched / max(na, nb)
    if pct >= 99.9:
        return "IDENTISCH"
    if shift not in (None, 0.0) and pct < 5:
        return f"PREISVERSCHOBEN({shift:+g})"
    if pct >= 95:
        return "WEITGEHEND_GLEICH"
    return "ABWEICHEND"


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("a"); ap.add_argument("b")
    ap.add_argument("--from", dest="t_from", required=True); ap.add_argument("--to", dest="t_to", required=True)
    ap.add_argument("--out")
    x = ap.parse_args(argv)
    r = compare(load(x.a, x.t_from, x.t_to), load(x.b, x.t_from, x.t_to))
    r["window"] = {"from": x.t_from, "to": x.t_to}
    r["sources"] = {"a": x.a, "b": x.b}
    s = json.dumps(r, indent=1, ensure_ascii=False)
    if x.out:
        open(x.out, "w", encoding="utf-8").write(s)
    print(s)
    return 0


if __name__ == "__main__":
    sys.exit(main())
