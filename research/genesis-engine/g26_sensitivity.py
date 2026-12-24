"""G26 – POST-HOC-Sensitivitaet: DEV-Ergebnisse frueherer Studien unter gemessenen Kosten. NUR BESCHREIBEND, KEIN PASS.

Jeder Trade wurde unter S1 gerechnet (A: erster Trade/naechste Balken-Eroeffnung + 1 Tick je Seite + Gebuehren).
Hier wird je Seite die in G26 gemessene Ueberschaetzung gutgeschrieben (Ticks je Seite, je Sitzung RTH/NIGHT der Seite):
  H  handelsbasiert auf 42 historischen DEV-Tagen (RTH; erster Handelstag je Monat 2021-01..2024-06) -> fuer DEV-Studien massgeblich
  T  handelsbasiert live gemessen (Hauptschaetzer, bias_A Aggressor-Methode, zufaellige Zeiten, Latenz 100 ms)
  C  BBO-Strom (NICHT validiert, Quote-Spread zu breit)  -> nur zum Vergleich
  B  aggressorbewusstes Modell (als Proxy verworfen, zu optimistisch) -> nur zum Vergleich
  S0 gar keine Slippage (obere Schranke)
Die Register-Ergebnisse bleiben unveraendert; Gates werden NICHT neu bewertet. Ein Wechsel des Kostenmodells kann nur
vorab registriert fuer KUENFTIGE Studien gelten.

  python g26_sensitivity.py [--report g26_report.json] [--out DIR]
"""
from __future__ import annotations

import argparse
import glob
import json
import os
import pickle
import sys
from datetime import datetime, timezone

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import g26_costs as g  # noqa: E402

STATE = os.environ.get("FOB_RESEARCH_STATE", "A:/FOB-Data/_state/research")
LEDGERS = ["STUDY7__K02", "STUDY6__H02", "STUDY11__C01", "STUDY11__C02"]
TV = 0.5


def side_rth_et(et: str) -> bool:
    """'YYYY-MM-DD HH:MM:SS' (ET) -> liegt in 09:30-16:00."""
    hh, mm = int(et[11:13]), int(et[14:16])
    return 570 <= hh * 60 + mm < 960


def savings_from_report(rep: dict, hist: dict | None = None, lat: str = "lat100ms") -> dict:
    """Gutschrift je Seite in Ticks je Szenario und Sitzung. H = Mittel der historischen DEV-Tage (nur RTH gemessen;
    NIGHT uebernimmt den Live-Wert T)."""
    out = {}
    for sess in ("RTH", "NIGHT"):
        tb = rep[lat][sess]["tradeBased"]; rnd = rep[lat][sess]["random"]
        out[sess] = {"T": tb["biasA_aggressorMethod"]["random"], "C": rnd["biasA"]["mean"],
                     "B": rnd["biasA"]["mean"] - rnd["biasB"]["mean"], "S0": 1.0}
    hv = [d["biasA"] for d in (hist or {}).get("days", []) if "biasA" in d]
    out["RTH"]["H"] = round(sum(hv) / len(hv), 4) if hv else out["RTH"]["T"]
    out["NIGHT"]["H"] = out["NIGHT"]["T"]
    return out


def adjust(trades: list[dict], sav: dict) -> dict:
    """trades: [{'net','qty','entryRth','exitRth'}] -> Netto/PF je Szenario."""
    res = {}
    for sc in ("S1", "H", "T", "C", "B", "S0"):
        nets = []
        for t in trades:
            add = 0.0 if sc == "S1" else (sav["RTH" if t["entryRth"] else "NIGHT"][sc] + sav["RTH" if t["exitRth"] else "NIGHT"][sc]) * TV * t["qty"]
            nets.append(t["net"] + add)
        pos = sum(x for x in nets if x > 0); neg = -sum(x for x in nets if x < 0)
        res[sc] = {"net": round(sum(nets), 2), "pf": round(pos / neg, 3) if neg > 0 else None,
                   "perTradeUsd": round(sum(nets) / len(nets), 3) if nets else None}
    res["trades"] = len(trades)
    res["rthShareSides"] = round(sum(t["entryRth"] + t["exitRth"] for t in trades) / (2 * len(trades)), 4) if trades else None
    return res


def load_ledger(slug: str) -> list[dict]:
    with open(os.path.join(STATE, "ledger", slug + ".json"), encoding="utf-8") as fh:
        r = json.load(fh)
    return [{"net": t["netUsd"], "qty": t.get("qty", 1), "entryRth": side_rth_et(t["entryEt"]), "exitRth": side_rth_et(t["exitEt"])}
            for t in r["trades"]]


def load_x03() -> list[dict]:
    """Study 12 / X03, S1-Trades aus den lokalen Tagesdateien (eigene Ergebnisdateien, keine Marktdaten)."""
    out = []
    for p in sorted(glob.glob(os.path.join(STATE, "study12", "days", "*.pkl"))):
        with open(p, "rb") as fh:
            d = pickle.load(fh)
        if d.get("warmup"):
            continue
        for t in d["hyp"]["X03"]["S1"]:
            qty = max(1, round(t["fees"] / 0.78))
            out.append({"net": t["net"], "qty": qty, "entryRth": _rth_ns(t["entry_ts"]), "exitRth": _rth_ns(t["exit_ts"])})
    return out


def _rth_ns(ts: int) -> bool:
    d = datetime.fromtimestamp(ts / 1e9, timezone.utc).astimezone(g.ET)
    return 570 <= d.hour * 60 + d.minute < 960


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--report", default=os.path.join(g.OUT, "g26_report.json"))
    ap.add_argument("--out", default=g.OUT)
    a = ap.parse_args(argv)
    with open(a.report, encoding="utf-8") as fh:
        rep = json.load(fh)
    hp = os.path.join(os.path.dirname(a.report), "g26_hist.json")
    hist = json.load(open(hp, encoding="utf-8")) if os.path.exists(hp) else None
    sav = savings_from_report(rep, hist)
    rows = {"STUDY12__X03": adjust(load_x03(), sav)}
    for s in LEDGERS:
        rows[s] = adjust(load_ledger(s), sav)
    out = {"note": "POST HOC, beschreibend, KEIN PASS. Register-Ergebnisse unveraendert.", "savingsTicksPerSide": sav, "rows": rows,
           "createdUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")}
    os.makedirs(a.out, exist_ok=True)
    with open(os.path.join(a.out, "g26_sensitivity.json"), "w", encoding="utf-8") as fh:
        json.dump(out, fh, indent=1)
    print(json.dumps(out, indent=1))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
