r"""Roll-Scan fuer den unadjustierten ATAS-Endloskontrakt (GENESIS Q14).

Fuer jeden CME-Rolltermin im Datenbestand: Handelstage R-2 .. R+3 mit Eroeffnung, Schluss, Volumen und dem Sprung
zwischen den Sitzungen (Eroeffnung minus Schluss des Vortags). Der Tag mit dem groessten Sprung, der deutlich ueber den
uebrigen liegt, ist der vermutete ATAS-Wechsel. Ergebnis ist ein Befund je Roll - keine Korrektur der Daten.

  python -I roll_scan.py --root A:\FOB-Data\TickDB-Continuous [--out roll_scan.json] [--end 2024-06-30]

Gelesen wird nur bis zum Ende von DEV (ALLOWED_END); spaetere Tage gehoeren zu reservierten Bloecken (Pruefbericht A1, F7).
"""
from __future__ import annotations

import argparse
import json
import os
import sys
from datetime import date

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import globex  # noqa: E402

MIN_JUMP_POINTS = 20.0
FACTOR = 4.0
ALLOWED_END = "2024-06-30"      # Ende von DEV laut Forschungsregister; danach VAL/FINAL/CMP/FWD (reserviert, nicht lesen)


def scan(root: str, instrument: str = "MNQ", contract: str = "MNQ.CONT", end: str = ALLOWED_END) -> list[dict]:
    """Nur Tage bis 'end' (hoechstens ALLOWED_END); Rolls, deren Fenster R-2..R+3 ueber 'end' reicht, entfallen."""
    if end > ALLOWED_END:
        raise ValueError(f"end {end} liegt nach {ALLOWED_END}: reservierte Bloecke werden nicht gelesen")
    with open(os.path.join(root, "catalog.json"), encoding="utf-8") as f:
        cat = json.load(f)
    days = {d["tradingDay"]: d for d in cat["days"] if d["contract"] == contract and d.get("trades") and d["tradingDay"] <= end}
    if not days:
        return []
    order = sorted(days)
    man = {}
    for k in order:
        p = os.path.join(root, days[k]["path"]).replace(".parquet", ".manifest.json")
        with open(p, encoding="utf-8") as f:
            m = json.load(f)
        man[k] = {"open": m["ohlc"]["open"], "close": m["ohlc"]["close"], "volume": m["volume"], "trades": m["trades"]}
    rolls = globex.load_rolls(globex.default_rolls_path())
    out = []
    lo, hi = date.fromisoformat(order[0]), date.fromisoformat(order[-1])
    for r in rolls:
        if not (lo <= r.roll <= hi):
            continue
        win = _trading_window(r.roll, 2, 3)              # echte Handelstage R-2 .. R+3 laut Kalender
        if win[-1].isoformat() > end:                    # Fenster reicht in gesperrte Zeit -> nicht auswerten
            continue
        i = 2
        rows = []
        for j, dd in enumerate(win):
            k = dd.isoformat()
            if k not in man:
                rows.append({"day": k, "missing": True, "gapToPrevClose": None, "isCmeRollDay": dd == r.roll})
                continue
            prev = _prev_trading(dd).isoformat()
            gap = round(man[k]["open"] - man[prev]["close"], 2) if prev in man else None
            rows.append({"day": k, **man[k], "gapToPrevClose": gap, "isCmeRollDay": dd == r.roll})
        gaps = [abs(x["gapToPrevClose"]) for x in rows if x["gapToPrevClose"] is not None]
        switch = None
        if gaps:
            best = max((x for x in rows if x["gapToPrevClose"] is not None), key=lambda x: abs(x["gapToPrevClose"]))
            rest = sorted(g for g in gaps if g != abs(best["gapToPrevClose"]))
            ref = rest[len(rest) // 2] if rest else 0.0
            if abs(best["gapToPrevClose"]) >= max(MIN_JUMP_POINTS, FACTOR * ref):
                switch = {"day": best["day"], "jumpPoints": best["gapToPrevClose"], "medianOtherGaps": ref,
                          "tradingDaysAfterCmeRoll": [x["day"] for x in rows].index(best["day"]) - i}
        complete = all(x["gapToPrevClose"] is not None for x in rows)
        out.append({"roll": f"{r.month}{r.year % 100:02d}", "cmeRollDate": r.roll.isoformat(), "days": rows,
                    "atasSwitch": switch, "windowComplete": complete,
                    "verdict": ("WECHSEL_BELEGT" if switch else "KEIN_EINDEUTIGER_SPRUNG") if complete else "DATEN_UNVOLLSTAENDIG"})
    return out


def _prev_trading(d: date) -> date:
    from datetime import timedelta
    d -= timedelta(days=1)
    while not globex.session(d).is_trading:
        d -= timedelta(days=1)
    return d


def _trading_window(r: date, before: int, after: int) -> list[date]:
    out = [r]
    while len(out) <= before:
        out.insert(0, _prev_trading(out[0]))
    while len(out) <= before + after:
        out.append(_next_trading(out[-1]))
    return out


def _next_trading(d: date) -> date:
    from datetime import timedelta
    d += timedelta(days=1)
    while not globex.session(d).is_trading:
        d += timedelta(days=1)
    return d


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", required=True); ap.add_argument("--out")
    ap.add_argument("--end", default=ALLOWED_END, help=f"letzter Handelstag (hoechstens {ALLOWED_END})")
    a = ap.parse_args(argv)
    res = scan(a.root, end=a.end)
    txt = json.dumps(res, indent=1, ensure_ascii=False)
    if a.out:
        open(a.out, "w", encoding="utf-8").write(txt)
    for r in res:
        s = r["atasSwitch"]
        print(r["roll"], r["cmeRollDate"], r["verdict"],
              f"Wechsel {s['day']} ({s['jumpPoints']:+.2f} Pkt, {s['tradingDaysAfterCmeRoll']} Tag(e) nach CME-Roll)" if s else "")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
