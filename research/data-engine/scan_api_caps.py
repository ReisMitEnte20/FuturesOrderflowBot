"""Speicherschonender Scan nach dem '10.000-Trades-Muster' (Befund 2020-12-24) ueber alle vorhandenen Tagesdateien.

Je Tag (einzeln, ueber ResearchGuard, nur Spalte timestamp_utc):
  * Abschnitte = Folgen ohne Pause > GAP_S
  * Verdacht A: Abschnitt mit exakt k*10.000 Trades, dem eine Pause folgt (nicht Sitzungsende)
  * Verdacht B: UTC-Stunde mit exakt k*10.000 Trades, deren letzter Trade > GAP_S vor Stundenende liegt
  * Verdacht C: Abschnitt beginnt exakt zur vollen Stunde (+-1 s) nach einer Pause > GAP_S mitten in der Sitzung
Ergebnis: JSON mit allen Tagen (auch unauffaelligen) -> kein stilles Weglassen. Checkpoint erlaubt Fortsetzen.
"""
from __future__ import annotations

import argparse
import json
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import resource_guard as rg  # noqa: E402

GAP_S = 300
CAP = 10_000
NS = 1_000_000_000


def analyse(ts: np.ndarray) -> dict:
    ts = np.sort(ts.astype("int64"))
    n = len(ts)
    if n == 0:
        return {"trades": 0, "segments": [], "suspects": []}
    gaps = np.diff(ts)
    cut = np.where(gaps > GAP_S * NS)[0]
    starts = np.r_[0, cut + 1]; ends = np.r_[cut, n - 1]
    segs = []
    sus = []
    for i, (a, b) in enumerate(zip(starts, ends)):
        cnt = int(b - a + 1)
        seg = {"from": int(ts[a]), "to": int(ts[b]), "trades": cnt}
        segs.append(seg)
        last = i == len(starts) - 1
        if cnt >= CAP and cnt % CAP == 0 and not last:
            sus.append({"type": "A", "detail": f"Abschnitt mit exakt {cnt} Trades, danach Pause", "fromNs": int(ts[a]), "toNs": int(ts[b])})
        if i > 0 and int(ts[a]) % (3600 * NS) < 1 * NS:
            sus.append({"type": "C", "detail": "Abschnitt beginnt exakt zur vollen Stunde nach Pause", "fromNs": int(ts[a])})
    hours = ts // (3600 * NS)
    hu, hc = np.unique(hours, return_counts=True)
    for h, c in zip(hu, hc):
        if c >= CAP and c % CAP == 0:
            last_in_h = int(ts[np.searchsorted(hours, h, side="right") - 1])
            if (h + 1) * 3600 * NS - last_in_h > GAP_S * NS:
                sus.append({"type": "B", "detail": f"Stunde mit exakt {int(c)} Trades, endet frueh", "hourNs": int(h * 3600 * NS)})
    return {"trades": n, "segments": len(segs), "maxGapS": round(float(gaps.max()) / NS, 1) if n > 1 else 0.0,
            "suspects": sus}


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", default="A:/FOB-Data/TickDB-Continuous")
    ap.add_argument("--from", dest="start", default="2019-01-01")
    ap.add_argument("--to", dest="end", default="2026-12-31")
    ap.add_argument("--out", default="A:/FOB-Data/_state/research/scan_api_caps.json")
    a = ap.parse_args(argv)
    with rg.ResearchGuard("scan_api_caps", task="10.000er-Muster je Tag") as g:
        for day, path in g.iter_days(a.root, a.start, a.end):
            try:
                t = g.read_day(path, ["timestamp_utc"])
            except rg.GuardAbort:
                raise
            except Exception as e:  # noqa: BLE001  (Datei wird evtl. gerade vom Download geschrieben -> naechster Lauf)
                print(f"{day}: uebersprungen ({e!r})"); continue
            ts = t.column(0).cast("int64").to_numpy()
            r = analyse(ts)
            del t, ts
            g.done(day, r)
        res = g.ckpt["done"]
    flagged = {d: r for d, r in res.items() if r.get("suspects")}
    out = {"days": len(res), "flaggedDays": len(flagged), "flagged": flagged,
           "byType": {k: sum(1 for r in flagged.values() for s in r["suspects"] if s["type"] == k) for k in "ABC"}}
    os.makedirs(os.path.dirname(a.out), exist_ok=True)
    json.dump(out, open(a.out, "w", encoding="utf-8"), indent=1)
    print(json.dumps({k: v for k, v in out.items() if k != "flagged"}))
    for d, r in sorted(flagged.items()):
        print(d, [s["type"] + ": " + s["detail"] for s in r["suspects"]][:4])
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
