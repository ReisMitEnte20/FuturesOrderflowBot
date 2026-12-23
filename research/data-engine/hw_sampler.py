"""Leichter Hardware-Sampler fuer den Hardwarebericht (Direktive 05 §12). Nur lesend; aendert keine Systemeinstellung.

  python hw_sampler.py [--every 30] [--out A:/FOB-Data/_state/research/hw]   (Stopp: Datei STOP im Ausgabeordner)
  python hw_sampler.py --summary                                              Maxima/Mittel aus allen Proben

Je Probe: RAM gesamt/verfuegbar, Auslagerung belegt, CPU %, freier Platz A:/C:/D:/F:, Lese-/Schreibrate je Laufwerk.
"""
from __future__ import annotations

import argparse
import csv
import glob
import os
import sys
import time
from datetime import datetime, timezone

import psutil

OUT = "A:/FOB-Data/_state/research/hw"
DRIVES = ("A:\\", "C:\\", "D:\\", "F:\\")
FIELDS = ["utc", "ramTotalGB", "ramAvailGB", "ramUsedPct", "swapUsedGB", "swapTotalGB", "cpuPct"] + \
         [f"free{d[0]}GB" for d in DRIVES] + ["disk", "readMBs", "writeMBs", "busyPct"]


def sample_loop(out: str, every: float) -> None:
    os.makedirs(out, exist_ok=True)
    try:
        p = psutil.Process(); p.nice(psutil.IDLE_PRIORITY_CLASS)
    except (AttributeError, psutil.Error):
        pass
    prev = psutil.disk_io_counters(perdisk=True); tprev = time.time(); psutil.cpu_percent(None)
    while not os.path.exists(os.path.join(out, "STOP")):
        time.sleep(every)
        now = time.time(); cur = psutil.disk_io_counters(perdisk=True); dt = max(1e-6, now - tprev)
        vm = psutil.virtual_memory(); sw = psutil.swap_memory()
        base = {"utc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"), "ramTotalGB": round(vm.total / 1e9, 2),
                "ramAvailGB": round(vm.available / 1e9, 2), "ramUsedPct": vm.percent, "swapUsedGB": round(sw.used / 1e9, 2),
                "swapTotalGB": round(sw.total / 1e9, 2), "cpuPct": psutil.cpu_percent(None)}
        for d in DRIVES:
            try:
                base[f"free{d[0]}GB"] = round(psutil.disk_usage(d).free / 1e9, 1)
            except OSError:
                base[f"free{d[0]}GB"] = ""
        path = os.path.join(out, f"samples-{datetime.now(timezone.utc):%Y%m%d}.csv")
        new = not os.path.exists(path)
        with open(path, "a", newline="", encoding="utf-8") as f:
            w = csv.DictWriter(f, fieldnames=FIELDS)
            if new:
                w.writeheader()
            for disk, c in cur.items():
                p0 = prev.get(disk)
                if p0 is None:
                    continue
                busy = getattr(c, "busy_time", None)
                bp = "" if busy is None else round(min(100.0, (busy - p0.busy_time) / (dt * 10)), 1)
                w.writerow(dict(base, disk=disk, readMBs=round((c.read_bytes - p0.read_bytes) / dt / 1e6, 2),
                                writeMBs=round((c.write_bytes - p0.write_bytes) / dt / 1e6, 2), busyPct=bp))
        prev, tprev = cur, now


def summary(out: str) -> dict:
    rows = []
    for p in sorted(glob.glob(os.path.join(out, "samples-*.csv"))):
        with open(p, encoding="utf-8") as f:
            rows += list(csv.DictReader(f))
    if not rows:
        return {}
    fl = lambda k: [float(r[k]) for r in rows if r.get(k) not in ("", None)]   # noqa: E731
    res = {"samples": len({r["utc"] for r in rows}), "from": rows[0]["utc"], "to": rows[-1]["utc"],
           "ramUsedPctMax": max(fl("ramUsedPct")), "ramAvailGBMin": min(fl("ramAvailGB")),
           "swapUsedGBMax": max(fl("swapUsedGB")), "cpuPctMax": max(fl("cpuPct")), "cpuPctMean": round(sum(fl("cpuPct")) / len(fl("cpuPct")), 1)}
    for d in DRIVES:
        v = fl(f"free{d[0]}GB")
        if v:
            res[f"free{d[0]}GBMinMax"] = [min(v), max(v)]
    disks = {}
    for r in rows:
        x = disks.setdefault(r["disk"], {"readMBsMax": 0.0, "writeMBsMax": 0.0, "busyPctMax": 0.0})
        x["readMBsMax"] = max(x["readMBsMax"], float(r["readMBs"])); x["writeMBsMax"] = max(x["writeMBsMax"], float(r["writeMBs"]))
        if r.get("busyPct"):
            x["busyPctMax"] = max(x["busyPctMax"], float(r["busyPct"]))
    res["disks"] = disks
    return res


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--every", type=float, default=30.0); ap.add_argument("--out", default=OUT)
    ap.add_argument("--summary", action="store_true")
    a = ap.parse_args(argv)
    if a.summary:
        import json
        print(json.dumps(summary(a.out), indent=1)); return 0
    sample_loop(a.out, a.every); return 0


if __name__ == "__main__":
    sys.exit(main())
