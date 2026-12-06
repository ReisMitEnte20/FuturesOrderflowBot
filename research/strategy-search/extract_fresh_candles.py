"""Ungenutzte MNQ-Session-Tage für die Prüfung von „Fehlausbruch an der 15-Minuten-Eröffnungsrange, nur Preis“.

Regeln (vor dem Lauf festgelegt): docs/OR15_FRESH_DAYS_FREEZE.md. Liest nur lokal und streamend:
- 1m-Chart-Historie und geschlossene 1m-Bars aus den ATAS-Live-Mitschnitten (artifacts/atas-capture/*/source-*.ndjson),
- die nicht genutzten Zeilen aus artifacts/strategy-research/candles/days.json (Collections),
- Session-Tage aus Recorder-Aufnahmen ohne Zeile in days.json (artifacts/data-audit/2026-11-30/herkunft_inventar.json).
Schreibt artifacts/strategy-research/candles-fresh/{MNQ_1m_London.csv, MNQ_1m_NewYork.csv, days.json}. Keine Marktdaten ins Repo.
"""
import glob
import json
import os
import sys
from collections import defaultdict
from datetime import date, datetime, time, timedelta, timezone
from zoneinfo import ZoneInfo

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CAP = os.path.join(ROOT, "artifacts", "atas-capture")
OUT = os.path.join(ROOT, "artifacts", "strategy-research", "candles-fresh")
DAYS448 = os.path.join(ROOT, "artifacts", "strategy-research", "candles", "days.json")
HERKUNFT = os.path.join(ROOT, "artifacts", "data-audit", "2026-11-30", "herkunft_inventar.json")
MIN_COVERAGE = 0.95          # gleiche Schwelle wie extract_candles.py
RAW_TICK = 0.25
PERIOD = (date(2026, 1, 2), date(2026, 12, 4))
SESSIONS = {"London": ("Europe/London", time(8, 0), time(11, 0)), "NewYork": ("America/New_York", time(9, 30), time(12, 0))}
# Ausschlussgrund 2: Tage, auf denen eine Fehlausbruch-Regel ausgewertet/entwickelt wurde.
SELECTION_DAYS = {("London", "2026-12-03"): "V1-Tickläufe, V2-Paarvergleich und Replays (Fehlausbruch-Regeln)",
                  ("NewYork", "2026-11-27"): "Setup-Beobachter und Start C (Fehlausbruch-Regel)"}


def window(session, d):
    tz, a, b = SESSIONS[session]
    z = ZoneInfo(tz)
    s = datetime.combine(d, a, z).astimezone(timezone.utc)
    e = datetime.combine(d, b, z).astimezone(timezone.utc)
    return s, e


def parse(t):
    t = t.rstrip("Z")
    if "." in t:
        head, frac = t.split(".", 1)
        t = head + "." + frac[:6]
    return datetime.fromisoformat(t).replace(tzinfo=timezone.utc)


def scan_captures():
    """Je Quelle: Chart (hello) und geschlossene 1m-Bars {minute: (o,h,l,c,v)} – Historie und live, letzter Stand je Minute."""
    sources = []
    for f in sorted(glob.glob(os.path.join(CAP, "*", "source-*.ndjson"))):
        hello, bars = None, {}
        with open(f, encoding="utf-8", errors="replace") as fh:
            for line in fh:
                if line.startswith('{"type":"hello"'):
                    hello = json.loads(line)
                    if hello.get("chartType") != "TimeFrame" or hello.get("timeFrame") != "M1":
                        break
                    continue
                if hello is None or not line.startswith('{"type":"bar"'):
                    continue
                m = json.loads(line)
                if not m.get("closed"):
                    continue
                t = parse(m["t"]).replace(second=0, microsecond=0)
                bars[t] = (m["o"], m["h"], m["l"], m["c"], m["v"])
        if hello and hello.get("chartType") == "TimeFrame" and hello.get("timeFrame") == "M1" and bars:
            sources.append({"file": os.path.relpath(f, ROOT).replace("\\", "/"), "instrument": hello.get("instrument"),
                            "tick": float(hello.get("tickSize")), "bars": bars})
            print(f"  {sources[-1]['file']}: {hello.get('instrument')} tick {hello.get('tickSize')} · {len(bars)} geschlossene 1m-Bars "
                  f"{min(bars):%Y-%m-%d %H:%M} – {max(bars):%Y-%m-%d %H:%M} UTC", file=sys.stderr)
    return sources


def main():
    d448 = json.load(open(DAYS448, encoding="utf-8"))["days"]
    used = {(r["session"], r["day"]) for r in d448 if r["used"]}
    rows = {}

    def add(session, day, **kw):
        rows.setdefault((session, day), {"session": session, "day": day, "sources": []})["sources"].append(kw)

    # Collections: nicht genutzte Zeilen der 450
    for r in d448:
        if not r["used"]:
            add(r["session"], r["day"], kind="Collection (generierte Ticks aus 1m)", ref=r["jobId"], minutes=r["minutes"], expected=r["minutesExpected"], raw=True)
    # Recorder-Aufnahmen mit Session-Tag ohne Zeile in days.json
    all450 = {(r["session"], r["day"]) for r in d448}
    her = json.load(open(HERKUNFT, encoding="utf-8"))["rows"]
    rec = defaultdict(list)
    for r in her:
        for s in r.get("sessions") or []:
            if tuple(s) not in all450:
                rec[tuple(s)].append(r)
    for (session, day), rs in rec.items():
        add(session, day, kind="Recorder-Aufnahmen", ref=", ".join(r["recordingId"] for r in rs[:3]) + (" …" if len(rs) > 3 else ""),
            minutes=sum(int(round((r.get("durationSec") or 0) / 60)) for r in rs), expected=None, raw=True, note=f"{len(rs)} Aufnahme(n), {rs[0]['origin']}")
    # Live-Mitschnitte: 1m-Bars je Session-Fenster
    print("Mitschnitte (1m-Charts):", file=sys.stderr)
    caps = scan_captures()
    cand = {}
    d = PERIOD[0]
    while d <= PERIOD[1]:
        if d.weekday() < 5:
            for session in SESSIONS:
                s, e = window(session, d)
                need = int((e - s).total_seconds() // 60)
                for src in caps:
                    mins = [s + timedelta(minutes=i) for i in range(need)]
                    have = [m for m in mins if m in src["bars"]]
                    if not have:
                        continue
                    covers = min(src["bars"]) <= s and max(src["bars"]) >= e - timedelta(minutes=1)
                    add(session, d.isoformat(), kind="ATAS-Live-Mitschnitt 1m-Chart", ref=src["file"], minutes=len(have), expected=need,
                        raw=abs(src["tick"] - RAW_TICK) < 1e-9, tick=src["tick"], covers=covers, instrument=src["instrument"])
                    cand.setdefault((session, d.isoformat()), []).append((src, [m for m in mins if m in src["bars"]]))
        d += timedelta(days=1)

    # Ausschlussregeln in fester Reihenfolge
    keep = {}
    for key, row in sorted(rows.items(), key=lambda kv: (kv[0][1], kv[0][0])):
        session, day = key
        reason = None
        if key in used:
            reason = "1: in den 448 Session-Tagen"
        elif key in SELECTION_DAYS:
            reason = "2: für Regelauswahl/-entwicklung benutzt – " + SELECTION_DAYS[key]
        else:
            raw_ok = [x for x in row["sources"] if x.get("raw") and x["kind"].startswith("ATAS-Live") and x["covers"] and x["minutes"] >= MIN_COVERAGE * x["expected"]]
            any_complete = [x for x in row["sources"] if x.get("expected") and x["minutes"] >= MIN_COVERAGE * x["expected"] and x.get("covers", True)]
            if not any_complete:
                best = max(row["sources"], key=lambda x: x["minutes"])
                reason = f"3: unvollständig (beste Quelle {best['minutes']} von {best['expected'] or '?'} Sessionminuten)"
            elif not raw_ok:
                ticks = sorted({x.get("tick") for x in any_complete if x.get("tick")})
                reason = f"4: nur gruppierte 1m-Kerzen (Raster {', '.join(str(t) for t in ticks)}), keine Rohpreise"
            else:
                srcs = [(src, mins) for src, mins in cand[key] if abs(src["tick"] - RAW_TICK) < 1e-9]
                base = srcs[0][0]["bars"]
                for other, mins in srcs[1:]:
                    diff = [m for m in mins if m in base and base[m][:4] != other["bars"][m][:4]]
                    if diff:
                        reason = f"5: Rohpreis-Quellen weichen ab ({len(diff)} Minuten)"
                        break
                if reason is None:
                    s, e = window(session, date.fromisoformat(day))
                    keep[key] = (srcs[0][0], [(m, base[m]) for m in sorted(base) if s <= m < e])
        row["excluded"] = reason
        row["used"] = reason is None

    os.makedirs(OUT, exist_ok=True)
    for session in SESSIONS:
        with open(os.path.join(OUT, f"MNQ_1m_{session}.csv"), "w", encoding="utf-8", newline="") as fh:
            fh.write("timestamp,open,high,low,close,volume\n")
            for (s, day), (src, bars) in sorted(keep.items(), key=lambda kv: kv[0][1]):
                if s != session:
                    continue
                for m, (o, h, l, c, v) in bars:
                    fh.write(f"{m:%Y-%m-%dT%H:%M:%SZ},{o:.2f},{h:.2f},{l:.2f},{c:.2f},{int(v)}\n")
    out = {"schema": "fresh-days-1", "freeze": "docs/OR15_FRESH_DAYS_FREEZE.md", "period": [PERIOD[0].isoformat(), PERIOD[1].isoformat()],
           "minCoverage": MIN_COVERAGE, "days": sorted(rows.values(), key=lambda r: (r["day"], r["session"]))}
    json.dump(out, open(os.path.join(OUT, "days.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    for r in out["days"]:
        if r["excluded"] and r["excluded"].startswith("1:"):
            continue
        print(f"{r['day']} {r['session']:8} {'GEEIGNET' if r['used'] else 'aus'} {r['excluded'] or ''} | "
              + "; ".join(f"{x['kind']} {x.get('tick', '')} {x['minutes']}/{x.get('expected')} {x['ref'][-40:]}" for x in r["sources"]))
    print(f"geeignet: {len(keep)} Session-Tage → {OUT}")


if __name__ == "__main__":
    main()
