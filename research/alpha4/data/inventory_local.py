"""Inventar lokaler Bestaende (NUR LESEN): FOB-Alpha v1, ATAS TickDB, D:/FOB-Ticks, Suche nach Sierra-Chart-Dateien.

Es wird nichts kopiert, verschoben oder geaendert. Grosse Dateien werden nicht gelesen (nur Namen/Groessen),
kleine Indexdateien (days.json, *.meta.json) werden gelesen.
Aufruf: python inventory_local.py  -> F:/FOB-Alpha/alpha4/data/inventory_local.json
"""
from __future__ import annotations

import json
import os
import sys
from collections import Counter
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import DATA_ROOT, now_utc_iso  # noqa: E402

TARGETS = {
    "fob_alpha_v1_candles": Path("F:/FOB-Alpha/data/v1/candles"),
    "fob_alpha_v1_footprint1m": Path("F:/FOB-Alpha/data/v1/footprint1m"),
    "atas_tickdb": Path("F:/ATAS_Data/TickDB"),
    "fob_ticks": Path("D:/FOB-Ticks"),
}
SIERRA_EXT = {".scid", ".dly"}
SEARCH_ROOTS = ["A:/", "D:/", "F:/", "C:/SierraChart", "C:/Program Files", "C:/Program Files (x86)", "C:/Users"]
SKIP_DIRS = {"$Recycle.Bin", "System Volume Information", "node_modules", ".git", "venv", "pipcache", "Windows"}


def summarize_dir(p: Path) -> dict:
    if not p.exists():
        return {"exists": False}
    files = [f for f in p.rglob("*") if f.is_file()]
    ext = Counter(f.suffix.lower() for f in files)
    size = sum(f.stat().st_size for f in files)
    names = sorted(f.relative_to(p).as_posix() for f in files)
    out = {"exists": True, "files": len(files), "bytes": size, "by_ext": dict(ext),
           "first_names": names[:8], "last_names": names[-8:]}
    meta = []
    for f in files:
        if f.name.endswith(".meta.json") or f.name in ("days.json", "index.json", "summary.json"):
            if f.stat().st_size < 5_000_000:
                try:
                    with open(f, encoding="utf-8-sig") as h:
                        j = json.load(h)
                    if isinstance(j, dict):
                        meta.append({"file": f.relative_to(p).as_posix(),
                                     "keys": list(j.keys())[:20],
                                     "status": j.get("status"), "coverage": j.get("coverage") or j.get("abdeckung")})
                    elif isinstance(j, list):
                        meta.append({"file": f.relative_to(p).as_posix(), "list_len": len(j),
                                     "first": j[0] if j else None, "last": j[-1] if j else None})
                except Exception as e:
                    meta.append({"file": f.relative_to(p).as_posix(), "error": str(e)[:100]})
    out["meta_files"] = meta[:40]
    return out


def find_sierra() -> dict:
    hits, scanned = [], 0
    for root in SEARCH_ROOTS:
        if not os.path.exists(root):
            continue
        for dirpath, dirnames, filenames in os.walk(root, onerror=lambda e: None):
            dirnames[:] = [d for d in dirnames if d not in SKIP_DIRS]
            scanned += 1
            for fn in filenames:
                if os.path.splitext(fn)[1].lower() in SIERRA_EXT:
                    fp = os.path.join(dirpath, fn)
                    try:
                        hits.append({"path": fp, "bytes": os.path.getsize(fp)})
                    except OSError:
                        pass
    by_dir = Counter(os.path.dirname(h["path"]) for h in hits)
    return {"roots": SEARCH_ROOTS, "dirs_scanned": scanned, "count": len(hits),
            "bytes": sum(h["bytes"] for h in hits), "by_dir": dict(by_dir.most_common(30)), "sample": hits[:50]}


def main() -> None:
    inv = {"retrieved_at_utc": now_utc_iso(), "mode": "read-only", "targets": {}}
    for k, p in TARGETS.items():
        inv["targets"][k] = {"path": str(p), **summarize_dir(p)}
        print(k, inv["targets"][k].get("files"), inv["targets"][k].get("bytes"))
    inv["sierra_search"] = find_sierra()
    print("sierra", inv["sierra_search"]["count"])
    DATA_ROOT.mkdir(parents=True, exist_ok=True)
    with open(DATA_ROOT / "inventory_local.json", "w", encoding="utf-8") as f:
        json.dump(inv, f, indent=2, ensure_ascii=False, default=str)


if __name__ == "__main__":
    main()
