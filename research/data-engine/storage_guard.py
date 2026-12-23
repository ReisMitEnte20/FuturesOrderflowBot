r"""Speicher-Guard fuer den historischen Download (GENESIS Schritt 3).

- Reserven je Laufwerk (Standard C 15 GB, D 40 GB, F 40 GB, A 40 GB) werden nie unterschritten.
- Junctions/Links werden aufgeloest (z. B. %APPDATA%\ATAS\Cache_v2 -> D:\FOB-AppData\...): gezaehlt wird das Ziel-Laufwerk.
- Temporaere Rohdaten im Staging hoechstens 'tempRawCapGB' (Standard 10 GB).
- Bei Mangel: Liste der Probleme mit benoetigtem Platz; der Aufrufer pausiert (Wiederaufnahme mit 'dlm resume').
- Hochrechnung aus dem Katalog: Median, P90 und groesster Tag -> 1 Woche / 1 Monat / 1 Jahr / 3 / 5 Jahre / ganze Historie.

  python -I storage_guard.py --root A:/FOB-Data/TickDB-Continuous [--backup D:/FOB-Data-Backup/TickDB-Continuous]
                             [--staging D:/FOB-Ticks/_api_probe/_genesis_staging] [--since 2022-06-01] [--until 2026-12-11]
"""
from __future__ import annotations

import argparse
import json
import os
import shutil
import sys
from datetime import date

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import globex  # noqa: E402

DEFAULT_RESERVES_GB = {"C": 15, "D": 40, "F": 40, "A": 40}
GB = 1e9


def resolve(path: str) -> str:
    """Pfad inkl. Junction/Symlink-Ziel; existiert er nicht, der naechste existierende Vorfahre."""
    p = os.path.abspath(path)
    while not os.path.exists(p):
        parent = os.path.dirname(p)
        if parent == p:
            break
        p = parent
    return os.path.realpath(p)


def drive_of(path: str) -> str:
    d = os.path.splitdrive(resolve(path))[0]
    return d.rstrip(":").upper() or "/"


def free_bytes(path: str) -> int:
    return shutil.disk_usage(resolve(path)).free


def dir_bytes(path: str) -> int:
    total = 0
    if not os.path.isdir(path):
        return 0
    for dp, _, files in os.walk(path):
        for f in files:
            try:
                total += os.path.getsize(os.path.join(dp, f))
            except OSError:
                pass
    return total


def check(needs: list[tuple[str, float]], reserves_gb: dict | None = None, staging: str | None = None,
          temp_cap_gb: float = 10.0) -> list[str]:
    """needs: (Pfad, benoetigte Bytes). Leere Liste = genug Platz. Bedarf auf demselben physischen Laufwerk wird addiert."""
    res = DEFAULT_RESERVES_GB | (reserves_gb or {})
    per_drive: dict[str, list] = {}
    for path, need in needs:
        if not path:
            continue
        d = drive_of(path)
        per_drive.setdefault(d, [path, 0.0])[1] += need
    problems = []
    for d, (path, need) in sorted(per_drive.items()):
        free = free_bytes(path)
        reserve = res.get(d, res.get("*", 20)) * GB
        if free - need < reserve:
            problems.append(f"Laufwerk {d}: frei {free / GB:.1f} GB, Bedarf {need / GB:.2f} GB, Reserve {reserve / GB:.0f} GB "
                            f"-> es fehlen {(reserve + need - free) / GB:.1f} GB")
    if staging:
        used = dir_bytes(staging)
        if used > temp_cap_gb * GB:
            problems.append(f"Staging {staging}: {used / GB:.1f} GB temporaere Rohdaten > Grenze {temp_cap_gb:.0f} GB "
                            "(Rohdateien, die nicht alle Pruefungen bestanden haben, liegen dort - bitte ansehen)")
    return problems


def _pct(xs: list[int], q: float) -> int:
    if not xs:
        return 0
    s = sorted(xs)
    return s[min(len(s) - 1, int(round(q * (len(s) - 1))))]


def projections(root: str, since: date, until: date, copies: int = 2, raw_peak: int | None = None) -> dict:
    """Hochrechnung aus catalog.json (nur Tage mit Trades). copies=2: Datenbank + Backup."""
    cat_p = os.path.join(root, "catalog.json")
    days = json.load(open(cat_p, encoding="utf-8"))["days"] if os.path.exists(cat_p) else []
    sizes = [int(d["bytes"]) for d in days if d.get("trades")]
    trading = sum(1 for d in globex.days(since, until) if globex.session(d).is_trading)
    med, p90, mx = _pct(sizes, 0.5), _pct(sizes, 0.9), max(sizes) if sizes else 0
    horizons = {"1 Woche": 5, "1 Monat": 21, "1 Jahr": 252, "3 Jahre": 756, "5 Jahre": 1260,
                f"ganze Historie ({since}..{until})": trading}
    out = {"measuredDays": len(sizes), "bytesPerDay": {"median": med, "p90": p90, "max": mx}, "copies": copies,
           "tradingDaysInHistory": trading, "rawPeakBytes": raw_peak, "horizons": {}}
    for name, n in horizons.items():
        out["horizons"][name] = {"days": n, "medianGB": round(n * med * copies / GB, 3), "p90GB": round(n * p90 * copies / GB, 3),
                                 "allMaxGB": round(n * mx * copies / GB, 3)}
    return out


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", required=True); ap.add_argument("--backup"); ap.add_argument("--staging")
    ap.add_argument("--since", default="2022-06-01"); ap.add_argument("--until", default="2026-12-11")
    a = ap.parse_args(argv)
    rep = {"drives": {}, "problems": check([(a.root, 0), (a.backup, 0), (a.staging, 0)], staging=a.staging)}
    for p in filter(None, (a.root, a.backup, a.staging)):
        rep["drives"][p] = {"resolved": resolve(p), "drive": drive_of(p), "freeGB": round(free_bytes(p) / GB, 1)}
    rep["projection"] = projections(a.root, date.fromisoformat(a.since), date.fromisoformat(a.until),
                                    copies=2 if a.backup else 1)
    print(json.dumps(rep, indent=1, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
