"""Tick-Inventur je CME-Handelstag (nur lesend).

Welche echten MNQ-Einzeltrades liegen lokal vor – je Handelstag und Sitzungsabschnitt (Asien, London, New York, Spät)?
Abdeckung = Anteil der Handelsminuten mit mindestens einem Trade (wie TickDayMerger.CoveragePct im Backend).

Quellen (nur echte Einzeltrades, nichts erfunden):
  tickstore   D:\\FOB-Ticks\\<Kontrakt>\\<Tag>.jsonl.gz + offene parts/<Tag>/*.jsonl   (Tick-Recorder, live + ATAS-Historie)
  tickdb      <TickDB>\\MNQ\\<Kontrakt>\\<Jahr>\\<Tag>.parquet                         (Data Engine V2, ATAS-Replay „Ticks“)
  bridge      <atas-capture>\\<Lauf>\\source-*.ndjson  type=trade, nur Kontrakt-Charts mit Tickgröße 0,25;
              Trades vor dem Start der Aufnahme gelten als Wiedergabe/Historie und werden getrennt gezählt
  atas-cache  %APPDATA%\\ATAS\\Cache_v2\\MNQ*@CME_Ind\\<UTC-Tag>\\trades.dat – proprietär, NICHT dekodiert; nur Hinweis,
              dass ATAS diesen Tag schon einmal als Einzeltrades geladen hat (Beleg für Server-Verfügbarkeit)
Nicht gezählt: Collector-Aufnahmen im Modus CandlesAndGeneratedBestPrices (generierte Ticks, kein Orderflow).

Aufruf:  python -I tick_inventory.py --from 2026-01-02 --to 2026-12-22 --out <Ordner> [--capture DIR ...]
Ausgabe: tick-inventory.json, tick-inventory.csv, tick-inventory.md. Schreibt nur in --out.
"""
from __future__ import annotations

import argparse
import csv
import glob
import gzip
import json
import os
import re
import sys
from datetime import date, datetime, time, timedelta, timezone

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import globex  # noqa: E402

SEGMENTS = ("Asien", "London", "New York", "Spät")
FULL_PCT = 99.0          # ab hier gilt ein Abschnitt als vollständig (einzelne handelslose Minuten in ruhigen Phasen)
CONTRACT_RE = re.compile(r"^MNQ([HMUZ]\d)?$")


def epoch_min(ts: str) -> int | None:
    """'2026-12-22T21:09:48.8038103Z' -> Minuten seit 1970 (UTC). Schnell, ohne datetime je Zeile."""
    try:
        d = datetime(int(ts[0:4]), int(ts[5:7]), int(ts[8:10]), int(ts[11:13]), int(ts[14:16]), tzinfo=timezone.utc)
    except (ValueError, IndexError):
        return None
    return int(d.timestamp()) // 60


def segment_bounds(day: date, s: globex.Session) -> dict[str, tuple[int, int]]:
    """Minutenbereiche [a,b) je Abschnitt in UTC-Epochminuten, an früheren Handelsschluss angepasst."""
    et = lambda d, hh, mm: int(globex.to_utc(d, time(hh, mm)).timestamp()) // 60  # noqa: E731
    prev = day - timedelta(days=1)
    raw = {"Asien": (et(prev, 18, 0), et(day, 3, 0)), "London": (et(day, 3, 0), et(day, 9, 30)),
           "New York": (et(day, 9, 30), et(day, 16, 0)), "Spät": (et(day, 16, 0), et(day, 17, 0))}
    start = int(s.start_utc.timestamp()) // 60
    end = int(s.end_utc.timestamp()) // 60
    return {k: (max(a, start), min(b, end)) for k, (a, b) in raw.items()}


class Inventory:
    def __init__(self, days: dict[date, globex.Session]):
        self.days = days
        self.day_of_min: dict[int, date] = {}
        self.minutes: dict[date, dict[str, set[int]]] = {d: {} for d in days}
        self.notes: dict[date, list[str]] = {d: [] for d in days}
        self.extra: dict[date, dict] = {d: {} for d in days}
        for d, s in days.items():
            if s.is_trading:
                a, b = int(s.start_utc.timestamp()) // 60, int(s.end_utc.timestamp()) // 60
                for m in range(a, b):
                    self.day_of_min[m] = d

    def add(self, source: str, m: int | None) -> None:
        if m is None:
            return
        d = self.day_of_min.get(m)
        if d is not None:
            self.minutes[d].setdefault(source, set()).add(m)


def scan_tickstore(inv: Inventory, root: str) -> list[str]:
    seen = []
    for cdir in sorted(glob.glob(os.path.join(root, "*"))):
        if not os.path.isdir(cdir):
            continue
        name = os.path.basename(cdir)
        replay = name.endswith("_replay")
        src = "tickstore-wiedergabe" if replay else "tickstore"
        files = sorted(glob.glob(os.path.join(cdir, "*.jsonl.gz")))
        parts = sorted(glob.glob(os.path.join(cdir, "parts", "*", "*.jsonl")))
        for f in files + parts:
            seen.append(f)
            op = gzip.open if f.endswith(".gz") else open
            with op(f, "rt", encoding="utf-8", errors="replace") as fh:
                for line in fh:
                    i = line.find('"t":"')
                    if i >= 0:
                        inv.add(src, epoch_min(line[i + 5:i + 33]))
        for mf in glob.glob(os.path.join(cdir, "*.meta.json")):
            try:
                meta = json.load(open(mf, encoding="utf-8"))
                d = date.fromisoformat(os.path.basename(mf)[:10])
                if d in inv.extra:
                    inv.extra[d][f"tickstoreStatus:{name}"] = meta.get("Status") or meta.get("status")
            except (OSError, ValueError):
                pass
    return seen


def scan_tickdb(inv: Inventory, root: str) -> list[str]:
    files = sorted(glob.glob(os.path.join(root, "MNQ", "*", "*", "*.parquet")))
    if not files:
        return []
    try:
        import pyarrow.parquet as pq
    except ImportError:
        for f in files:
            d = date.fromisoformat(os.path.basename(f)[:10])
            if d in inv.notes:
                inv.notes[d].append("TickDB-Datei vorhanden, pyarrow fehlt – nicht ausgewertet")
        return files
    for f in files:
        col = pq.read_table(f, columns=["timestamp_utc"]).column(0)
        for chunk in col.chunks:
            arr = chunk.cast("int64").to_numpy(zero_copy_only=False) // 60_000_000_000
            for m in set(arr.tolist()):
                inv.add("tickdb", int(m))
        man = f[:-len(".parquet")] + ".manifest.json"
        d = date.fromisoformat(os.path.basename(f)[:10])
        if os.path.exists(man) and d in inv.extra:
            inv.extra[d]["tickdbStatus"] = json.load(open(man, encoding="utf-8")).get("status")
    return files


def scan_bridge(inv: Inventory, roots: list[str]) -> list[dict]:
    used = []
    for root in roots:
        for f in sorted(glob.glob(os.path.join(root, "*", "source-*.ndjson"))):
            with open(f, encoding="utf-8", errors="replace") as fh:
                first = fh.readline()
                try:
                    hello = json.loads(first)
                except ValueError:
                    continue
                inst, tick = hello.get("instrument", ""), hello.get("tickSize")
                if hello.get("type") != "hello" or not CONTRACT_RE.match(inst or "") or tick != 0.25:
                    continue
                started = epoch_min(hello.get("startedUtc", "")) or 0
                live = hist = 0
                for line in fh:
                    if '"type":"trade"' not in line:
                        continue
                    i = line.find('"t":"')
                    m = epoch_min(line[i + 5:i + 33]) if i >= 0 else None
                    if m is None:
                        continue
                    if m >= started - 1:
                        inv.add("bridge-live", m); live += 1
                    else:
                        inv.add("bridge-wiedergabe", m); hist += 1
            used.append({"file": f, "instrument": inst, "trades_live": live, "trades_vor_start": hist})
    return used


def scan_atas_cache(inv: Inventory, cache_root: str) -> None:
    for tf in glob.glob(os.path.join(cache_root, "MNQ*@CME_Ind", "*", "trades.dat")):
        folder = os.path.basename(os.path.dirname(tf))
        inst = os.path.basename(os.path.dirname(os.path.dirname(tf)))
        try:
            d = date(int(folder[0:4]), int(folder[5:7]), int(folder[8:10]))
        except ValueError:
            continue
        size = os.path.getsize(tf)
        for cand in (d, d + timedelta(days=1)):   # UTC-Tag D enthält Ende von Handelstag D und Beginn (Asien) von D+1
            if cand in inv.extra and size > 0:
                e = inv.extra[cand].setdefault("atasCacheTradesMB", {})
                e[f"{inst}/{folder}"] = round(size / 1e6, 1)


def evaluate(inv: Inventory) -> list[dict]:
    rows = []
    rolls = globex.load_rolls(globex.default_rolls_path())
    for d, s in sorted(inv.days.items()):
        row = {"tag": d.isoformat(), "wochentag": "MoDiMiDoFrSaSo"[2 * d.weekday():2 * d.weekday() + 2], "art": s.kind,
               "hinweis": s.note, "kontrakt": None, "quellen": {}, "abdeckung": {}, "urteil": None}
        if not s.is_trading:
            row["urteil"] = "KEIN_HANDEL"
            rows.append(row); continue
        row["kontrakt"] = globex.front("MNQ", d, rolls)
        real = set()
        for src, ms in inv.minutes[d].items():
            row["quellen"][src] = len(ms)
            if src in ("tickstore", "tickdb", "bridge-live", "bridge-wiedergabe", "tickstore-wiedergabe"):
                real |= ms
        for seg, (a, b) in segment_bounds(d, s).items():
            n = max(0, b - a)
            row["abdeckung"][seg] = None if n == 0 else round(100.0 * sum(1 for m in range(a, b) if m in real) / n, 1)
        segs = [v for v in row["abdeckung"].values() if v is not None]
        ov = [row["abdeckung"][k] for k in ("Asien", "London", "Spät") if row["abdeckung"][k] is not None]
        row["overnight"] = round(sum(ov) / len(ov), 1) if ov else None
        if not real:
            row["urteil"] = "FEHLT"
        elif all(v >= FULL_PCT for v in segs):
            row["urteil"] = "VOLLSTÄNDIG"
        else:
            row["urteil"] = "TEILWEISE"
        row.update(inv.extra[d])
        if inv.notes[d]:
            row["notizen"] = inv.notes[d]
        rows.append(row)
    return rows


def write(rows: list[dict], meta: dict, out: str) -> None:
    os.makedirs(out, exist_ok=True)
    json.dump({"meta": meta, "tage": rows}, open(os.path.join(out, "tick-inventory.json"), "w", encoding="utf-8"),
              ensure_ascii=False, indent=1)
    with open(os.path.join(out, "tick-inventory.csv"), "w", newline="", encoding="utf-8") as fh:
        w = csv.writer(fh, delimiter=";")
        w.writerow(["Tag", "WT", "Art", "Kontrakt", "Urteil", *SEGMENTS, "Overnight", "Quellen", "ATAS-Cache trades.dat"])
        for r in rows:
            ab = r["abdeckung"]
            w.writerow([r["tag"], r["wochentag"], r["art"], r["kontrakt"] or "", r["urteil"],
                        *[("" if ab.get(s) is None else ab.get(s)) for s in SEGMENTS], r.get("overnight") or "",
                        ",".join(f"{k}:{v}" for k, v in r["quellen"].items()),
                        ",".join(f"{k}:{v}MB" for k, v in (r.get("atasCacheTradesMB") or {}).items())])
    trading = [r for r in rows if r["art"] in ("REGULAR", "EARLY")]
    cnt = {}
    for r in trading:
        cnt[r["urteil"]] = cnt.get(r["urteil"], 0) + 1
    L = [f"# Tick-Inventur MNQ {meta['von']} – {meta['bis']}", "",
         f"Stand {meta['erstelltUtc']} · Handelstage {len(trading)} · " + " · ".join(f"{k} {v}" for k, v in sorted(cnt.items())),
         "", "Abdeckung = Anteil Handelsminuten mit ≥ 1 echtem Trade. Overnight = Mittel aus Asien, London, Spät.",
         "Grundlage: " + ", ".join(meta["quellen"]), "",
         "| Tag | WT | Kontrakt | Urteil | Asien | London | New York | Spät | Overnight | Quellen (Minuten) | ATAS-Cache |",
         "|---|---|---|---|---:|---:|---:|---:|---:|---|---|"]
    fmt = lambda v: "–" if v is None else f"{v:.1f}"  # noqa: E731
    for r in trading:
        ab = r["abdeckung"]
        L.append(f"| {r['tag']} | {r['wochentag']} | {r['kontrakt'] or '?'} | {r['urteil']} | "
                 + " | ".join(fmt(ab.get(s)) for s in SEGMENTS) + f" | {fmt(r.get('overnight'))} | "
                 + (", ".join(f"{k} {v}" for k, v in r["quellen"].items()) or "–") + " | "
                 + (", ".join(f"{v} MB" for v in (r.get("atasCacheTradesMB") or {}).values()) or "–") + " |")
    open(os.path.join(out, "tick-inventory.md"), "w", encoding="utf-8").write("\n".join(L) + "\n")


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--from", dest="frm", required=True)
    ap.add_argument("--to", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--ticks-root", default=os.environ.get("FOB_TICKS", r"D:\FOB-Ticks"))
    ap.add_argument("--tickdb", default=r"F:\ATAS_Data\TickDB")
    ap.add_argument("--capture", action="append", default=[])
    ap.add_argument("--atas-cache", default=os.path.join(os.environ.get("APPDATA", ""), "ATAS", "Cache_v2"))
    a = ap.parse_args(argv)
    days = {d: globex.session(d) for d in globex.days(date.fromisoformat(a.frm), date.fromisoformat(a.to))}
    inv = Inventory(days)
    ts = scan_tickstore(inv, a.ticks_root) if os.path.isdir(a.ticks_root) else []
    tdb = scan_tickdb(inv, a.tickdb) if os.path.isdir(a.tickdb) else []
    br = scan_bridge(inv, [c for c in a.capture if os.path.isdir(c)])
    if os.path.isdir(a.atas_cache):
        scan_atas_cache(inv, a.atas_cache)
    rows = evaluate(inv)
    meta = {"von": a.frm, "bis": a.to, "erstelltUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
            "quellen": [f"tickstore {len(ts)} Dateien", f"tickdb {len(tdb)} Dateien", f"bridge {len(br)} Kontrakt-Mitschnitte",
                        "atas-cache (nur Hinweis, nicht dekodiert)"],
            "bridgeDateien": br, "vollständigAb": FULL_PCT, "kalenderGeprüft": False}
    write(rows, meta, a.out)
    trading = [r for r in rows if r["art"] in ("REGULAR", "EARLY")]
    print(json.dumps({"handelstage": len(trading), "urteile": {u: sum(1 for r in trading if r["urteil"] == u)
                      for u in ("VOLLSTÄNDIG", "TEILWEISE", "FEHLT")}, "out": a.out}, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main())
