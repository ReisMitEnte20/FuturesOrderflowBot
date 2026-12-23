"""4RxV-Paritaet: native ATAS-Kerzen (Bridge-Mitschnitt) gegen die Python-Engine auf unseren API-Tickdaten.

Stufe 1 aus docs/genesis/RANGEXV_SPEC.md §8.2. Speicherschonend: Mitschnitt zeilenweise (nur 'bar'-Zeilen), Tickdaten
tageweise ueber den ResearchGuard. Vergleich Kerze n gegen Kerze n der Session (nicht ueber Zeitstempel, §8.4):
Pflichtfelder O, H, L, C, V, Bid, Ask, Delta, Trades + Kerzenzahl. Bericht nach A:/FOB-Data/_state/research/parity/.

Aufruf: python rangexv_parity.py --capture <source-N.ndjson> [--root A:/FOB-Data/TickDB-Continuous]
"""
from __future__ import annotations

import argparse
import json
import os
import sys
from datetime import datetime, timedelta, timezone

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import rangexv as rx  # noqa: E402
import resource_guard as rg  # noqa: E402

FIELDS = ("o", "h", "l", "c", "v", "bid", "ask", "delta", "ticks")
OUT_DIR = "A:/FOB-Data/_state/research/parity"


def read_capture(path: str) -> tuple[dict, dict[str, list[dict]]]:
    """Gibt (hello, {session_start_iso: [kerzen in Indexreihenfolge]}) zurueck. Nur geschlossene Kerzen, letzte Fassung je Index."""
    hello = {}
    by_idx: dict[int, dict] = {}
    with open(path, encoding="utf-8") as f:
        for line in f:
            if line.startswith('{"type":"hello"'):
                hello = json.loads(line)
                continue
            if not line.startswith('{"type":"bar"'):
                continue
            b = json.loads(line)
            if b.get("closed"):
                b.pop("fp", None)
                by_idx[b["bar"]] = b
    sessions: dict[str, list[dict]] = {}
    cur = None
    prev_idx = None
    for i in sorted(by_idx):
        b = by_idx[i]
        if b.get("ns"):
            cur = b["t"][:19] + "Z"; sessions[cur] = []
        elif prev_idx is not None and i != prev_idx + 1:
            cur = None                                       # Indexluecke -> Session nicht lueckenlos, verwerfen
        if cur is not None:
            sessions[cur].append(b)
        prev_idx = i
    return hello, sessions


def trading_day(session_start_iso: str) -> str:
    """ATAS-Session ab 23:00/22:00 UTC gehoert zum folgenden Handelstag."""
    t = datetime.fromisoformat(session_start_iso.replace("Z", "+00:00"))
    return (t + timedelta(hours=6)).date().isoformat()


def compare(native: list[dict], ours: list[rx.Bar]) -> dict:
    n = min(len(native), len(ours))
    first = None
    equal = 0
    for k in range(n):
        a = native[k]; b = ours[k]
        nat = {"o": round(a["o"] * 4), "h": round(a["h"] * 4), "l": round(a["l"] * 4), "c": round(a["c"] * 4),
               "v": a["v"], "bid": a["bid"], "ask": a["ask"], "delta": a["delta"], "ticks": a["ticks"]}
        mine = {"o": b.o, "h": b.h, "l": b.l, "c": b.c, "v": b.v, "bid": b.bid, "ask": b.ask, "delta": b.delta, "ticks": b.ticks}
        diff = [f for f in FIELDS if nat[f] != mine[f]]
        if diff:
            if first is None:
                first = {"bar": k, "nativeIndex": a["bar"], "nativeT": a["t"], "fields": diff,
                         "atas": {f: nat[f] for f in diff}, "engine": {f: mine[f] for f in diff},
                         "engineT": datetime.fromtimestamp(b.t / 1e9, timezone.utc).isoformat()}
            continue
        if first is None:
            equal += 1
    return {"nativeBars": len(native), "engineBars": len(ours), "compared": n,
            "equalUntilFirstDiff": equal, "firstDiff": first,
            "verdict": "GLEICH" if first is None and len(native) <= len(ours) else "ABWEICHUNG"}


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--capture", required=True)
    ap.add_argument("--root", default="A:/FOB-Data/TickDB-Continuous")
    ap.add_argument("--out-dir", default=OUT_DIR)
    a = ap.parse_args(argv)
    hello, sessions = read_capture(a.capture)
    scale = round(float(hello.get("tickSize", 0.25)) / 0.25)
    report = {"capture": os.path.basename(os.path.dirname(a.capture)) + "/" + os.path.basename(a.capture),
              "chartType": hello.get("chartType"), "timeFrame": hello.get("timeFrame"), "scale": scale,
              "atasVersion": hello.get("atasVersion"), "sessions": []}
    with rg.ResearchGuard("rangexv_parity", task=f"4RxV-Paritaet {report['capture']}") as g:
        for s_iso, native in sorted(sessions.items()):
            day = trading_day(s_iso)
            path = os.path.join(a.root, "MNQ", "MNQ.CONT", day[:4], day + ".parquet")
            row = {"sessionStart": s_iso, "day": day, "nativeHist": sum(1 for b in native if b.get("hist")),
                   "nativeLive": sum(1 for b in native if not b.get("hist"))}
            if not os.path.exists(path):
                row["verdict"] = "KEINE TICKDATEN"; report["sessions"].append(row); continue
            t = g.read_day(path, ["timestamp_utc", "price_ticks", "volume", "side"])
            ours = rx.build_from_table(t, scale)
            row.update(compare(native, ours))
            report["sessions"].append(row)
            print(json.dumps(row, default=str))
    os.makedirs(a.out_dir, exist_ok=True)
    name = report["capture"].replace("/", "_").replace(".ndjson", "")
    json.dump(report, open(os.path.join(a.out_dir, f"parity_{name}.json"), "w", encoding="utf-8"), indent=1, default=str)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
