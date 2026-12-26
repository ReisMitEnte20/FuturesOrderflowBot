"""Ledger-Export fuer die Studien 34-41 (Dashboard „Forschung“ → Variante anklicken → Kurve, Jahre, Trades).

Nur lesen: Quelle sind ausschliesslich die gespeicherten Tagesergebnisse der eingefrorenen Studien unter
A:/FOB-Data/_state/research/study3x|study4x (DEV-Block). Nichts wird neu gerechnet oder geschaetzt; Studie 40 wird mit
denselben gespeicherten Walk-forward-Vorhersagen (wf_preds.pkl) ueber study40.simulate nachgezogen, exakt wie im Lauf.

Slug je Registerzeile: STUDY<n>__<configId bereinigt> (alles ausser A-Z a-z 0-9 - wird „-“, max. 24 Zeichen) – dieselbe
Regel wie dashboard/src/lib/genesisLedger.ts → variantOfConfig. Nur DEV-Zeilen bekommen ein Ledger.

Jeder Trade traegt sein Instrument (MNQ / MES / MNQ+MES fuer den Spread aus Studie 41). Invariante wie im alten Export:
grossUsd = Kursweg zwischen den tatsaechlichen Fills (nach Slippage), netUsd = grossUsd - feesUsd.

Aufruf:  python -I export_ledger_s34.py            (alle)      python -I export_ledger_s34.py 35 41   (Auswahl)
"""
from __future__ import annotations

import json
import os
import pickle
import re
import sys
from datetime import datetime, timedelta, timezone

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import export_ledger as el  # noqa: E402

STATE = el.STATE
STUDY_RX = re.compile(r"^S([0-9]{1,4})-")
DOCS = {34: "STUDY34_ERGEBNIS_DEV.md", 35: "STUDY35_ERGEBNIS.md", 36: "STUDY36_ERGEBNIS_DEV.md", 37: "STUDY37_ERGEBNIS_DEV.md",
        40: "STUDY40_ERGEBNIS_DEV.md", 41: "STUDY41_ERGEBNIS_DEV.md"}
EXEC = "tickgenau (Einzeltrades, Einstieg erster Trade ab Signal + 100 ms)"


def variant_of(config_id: str) -> str:
    v = re.sub(r"[^A-Za-z0-9-]+", "-", config_id)
    v = re.sub(r"-{2,}", "-", v).strip("-")
    return v[:24].rstrip("-")


def register_dev() -> dict[tuple[int, str], dict]:
    """(Studiennummer, configId) -> Registerzeile, nur DEV-Block, letzte Zeile gewinnt."""
    out: dict[tuple[int, str], dict] = {}
    with open(el.REGISTER, encoding="utf-8") as fh:
        for line in fh:
            line = line.strip()
            if not line:
                continue
            try:
                e = json.loads(line)
            except json.JSONDecodeError:
                continue
            m = STUDY_RX.match(str(e.get("strategy") or ""))
            if m and e.get("block") == "DEV" and e.get("configId"):
                out[(int(m.group(1)), str(e["configId"]))] = e
    return out


def dev_days(study: str, lo: str, hi: str) -> list[str]:
    d = os.path.join(STATE, study, "dev")
    return sorted(f[:-4] for f in os.listdir(d) if f.endswith(".pkl") and lo <= f[:-4] <= hi)


def load_day(study: str, day: str) -> dict:
    with open(os.path.join(STATE, study, "dev", f"{day}.pkl"), "rb") as fh:
        return pickle.load(fh)


def _cost() -> dict[str, tuple[float, float]]:
    import study35 as s35
    return {"MNQ": s35.cost("MNQ"), "ES": s35.cost("ES")}


LABEL = {"MNQ": "MNQ", "ES": "MES"}   # ES-Preise, gehandelt in MES (wie in den Studien)


def trade(day: str, side: int, e_ns: int, x_ns: int, entry_t: int | None, exit_t: int | None, gross_t: float, tv: float, fees: float,
          net: float, net2: float | None, reason: str, seg: str | None, instr: str, qty: int = 1, sig_ns: int | None = None,
          gross_usd: float | None = None, slip_usd: float | None = None, slip_t: int = 2) -> dict:
    eu, en = el._iso(e_ns); xu, xn = el._iso(x_ns); su, _ = el._iso(sig_ns or e_ns)
    g_usd = gross_usd if gross_usd is not None else gross_t * tv * qty
    return {"day": day, "side": "Long" if side > 0 else "Short", "qty": qty, "signalUtc": su, "entryUtc": eu, "exitUtc": xu,
            "entryEt": en, "exitEt": xn, "entry": None if entry_t is None else round(entry_t * 0.25, 2),
            "exit": None if exit_t is None else round(exit_t * 0.25, 2), "grossTicks": gross_t, "grossUsd": round(g_usd, 2),
            "feesUsd": round(fees, 2), "slippageTicks": slip_t, "slippageUsd": round(slip_usd if slip_usd is not None else slip_t * tv * qty, 2),
            "netUsd": round(net, 2), "netS2Usd": None if net2 is None else round(net2, 2), "exitReason": reason, "segment": seg,
            "holdMin": round((x_ns - e_ns) / 6e10, 1), "instrument": instr, "mfeTicks": None, "maeTicks": None}


# ------------------------------------------------------------------------------------------- Studien
def s34(e: dict, cost: dict, g) -> tuple[list[dict], list[str], dict]:
    """Signal ES, Handel 1 MNQ (Gruenauer-Fehlausbruch). Variante R2 = registrierte Hauptvariante."""
    days = dev_days("study34", e["from"], e["to"]); tv, _ = cost["MNQ"]; out = []
    for d in days:
        g.check()
        for tr in (load_day("study34", d).get("trades") or {}).get("R2") or []:
            t = el.norm_trade(d, tr, "trades", {"tickSize": 0.25, "tickValue": tv}, 1)
            out.append({**t, "instrument": "MNQ"})
    return out, days, {"instrument": "MNQ", "tickValue": tv}


def _per_instr(study: str, e: dict, cost: dict, g, conv) -> tuple[list[dict], list[str], dict]:
    days = dev_days(study, e["from"], e["to"]); out = []
    for d in days:
        g.check()
        r = load_day(study, d)
        for ins in ("MNQ", "ES"):
            for tr in ((r.get("instr") or {}).get(ins) or {}).get("trades") or []:
                out.append(conv(d, tr, ins, *cost[ins]))
    return out, days, {"instrument": "MNQ+MES", "tickValue": None}


def _fills(reason: str):
    def conv(d: str, tr: dict, ins: str, tv: float, fee: float) -> dict:
        # Fills enthalten die Slippage (1 Tick je Seite); netto = gross * tv - 2 * Gebuehr (geprueft: -90 T * 0,5 - 1 = -46)
        return trade(d, int(tr["side"]), int(tr["entry_ts"]), int(tr["exit_ts"]), int(tr["fill_in"]), int(tr["fill_out"]),
                     int(tr["gross"]), tv, 2 * fee, float(tr["net"]), None, reason, None, LABEL[ins])
    return conv


def s37conv(d: str, tr: dict, ins: str, tv: float, fee: float) -> dict:
    t = el.norm_trade(d, tr, "trades", {"tickSize": 0.25, "tickValue": tv}, 1)
    return {**t, "instrument": LABEL[ins]}


def s40(e: dict, cost: dict, g, cache: dict) -> tuple[list[dict], list[str], dict]:
    import numpy as np
    import study40 as s40m
    H = int(e["configId"].split("|")[1]); hi = s40m.HORIZONS.index(H)
    if "tab" not in cache:
        g.check()
        cache["tab"] = s40m.load_table("DEV")
        with open(os.path.join(s40m.OUT, "wf_preds.pkl"), "rb") as fh:
            cache["preds"] = pickle.load(fh)
        g.check()
    tab, preds = cache["tab"], cache["preds"]
    S = s40m.SLIP; out = []
    for t in s40m.simulate(tab, preds[H], hi):
        i = t["i"]; side = int(t["side"]); tv = float(tab["tv"][i]); fee = float(tab["fee"][i])
        pe = int(tab["pe"][i]); px = int(tab["px"][i, hi])
        # Fills mit Slippage (1 Tick je Seite), damit Brutto - Gebuehren = Netto wie in study40.simulate
        out.append(trade(t["day"], side, int(tab["te"][i]), int(t["exit"]), pe + side * S, px - side * S, int(t["grossTicks"]) - 2 * S,
                         tv, 2 * fee, float(t["net"]), float(t["net2"]), f"Zeit {H} s", f"{t['fam']}·{t['mode']}", LABEL[t["instr"]]))
    days = dev_days("study40", e["from"], e["to"])
    if out:
        assert abs(sum(x["netUsd"] for x in out) - float(e["result"]["netUsd"])) < 0.5 + 0.01 * len(out), "S40: Netto weicht vom Register ab"
    _ = np  # numpy nur fuer die Tabelle
    return out, days, {"instrument": "MNQ+MES", "tickValue": None}


def s41(e: dict, cost: dict, g) -> tuple[list[dict], list[str], dict]:
    import study41 as s41m
    from zoneinfo import ZoneInfo
    z = e["configId"].split("|")[1].lstrip("z"); days = dev_days("study41", e["from"], e["to"]); out = []
    (tvn, fen), (tve, fee) = cost["MNQ"], cost["ES"]; S = s41m.SLIP; N = s41m.N_MNQ; ET = ZoneInfo("America/New_York")
    for d in days:
        g.check()
        for tr in (load_day("study41", d).get("trades") or {}).get(z) or []:
            t0 = datetime.fromisoformat(f"{d}T09:30:00").replace(tzinfo=ET)
            e_ns = int((t0 + timedelta(seconds=int(tr["k"]))).timestamp() * 1e9) + s41m.LAT_NS
            x_ns = int((t0 + timedelta(seconds=int(tr["ko"]))).timestamp() * 1e9) + s41m.LAT_NS
            ne = int(tr["nMes"]); gn, ge = int(tr["grossNqTicks"]), int(tr["grossEsTicks"])
            slip_usd = N * 2 * S * tvn + ne * 2 * S * tve; fees = N * 2 * fen + ne * 2 * fee
            gross_usd = N * gn * tvn + ne * ge * tve - slip_usd
            out.append(trade(d, int(tr["side"]), e_ns, x_ns, None, None, gn - 2 * S, tvn, fees, float(tr["net"]), float(tr["net2"]),
                             str(tr["why"]), f"Spread {N} MNQ (NQ-Bein {gn:+d} T) gegen {ne} MES (ES-Bein {ge:+d} T), z {tr['z']}",
                             "MNQ+MES", qty=N + ne, gross_usd=gross_usd, slip_usd=slip_usd, slip_t=2 * S))
    return out, days, {"instrument": "MNQ+MES (Spread)", "tickValue": None,
                       "note": "Paar-Trade: Long = Spread kaufen (2 MNQ long, MES short). grossTicks = NQ-Bein je Kontrakt nach Slippage; "
                               "Brutto/Netto in USD enthalten beide Beine. Kein Kurs-Replay (zwei Instrumente)."}


SPEC = {34: ("study34", s34), 35: ("study35", None), 36: ("study36", None), 37: ("study37", None), 40: ("study40", None), 41: ("study41", s41)}


def build(n: int, e: dict, cost: dict, g, cache: dict) -> dict:
    if n == 34:
        trades, days, info = s34(e, cost, g)
    elif n == 35:
        trades, days, info = _per_instr("study35", e, cost, g, _fills("Regel/Tagesende"))
    elif n == 36:
        trades, days, info = _per_instr("study36", e, cost, g, _fills("Zeit 15:59"))
    elif n == 37:
        trades, days, info = _per_instr("study37", e, cost, g, s37conv)
    elif n == 40:
        trades, days, info = s40(e, cost, g, cache)
    else:
        trades, days, info = s41(e, cost, g)
    trades.sort(key=lambda t: (t["entryUtc"] or "", t["instrument"]))
    for k, t in enumerate(trades, 1):
        t["n"] = k
    res = e.get("result") or {}
    passed = res.get("passed")
    variant = variant_of(e["configId"])
    meta = {
        "study": f"STUDY{n}", "variant": variant, "slug": f"STUDY{n}__{variant}", "version": el.VERSION,
        "title": f"{e['strategy']} · {e['configId']}", "configId": e["configId"], "strategy": e["strategy"],
        "block": "DEV", "from": e["from"], "to": e["to"], "years": el._years(e["from"], e["to"]),
        "tradedFrom": trades[0]["day"] if trades else None, "tradedDays": len({t["day"] for t in trades}),
        "instrument": info["instrument"], "qty": 1, "tickSize": 0.25, "tickValue": info["tickValue"], "feePerSide": cost["MNQ"][1],
        "costs": {"S1": "Gebuehren 0,50 USD + 1 Tick Slippage je Seite", "S2": "doppelte Kosten (nur wo die Studie sie gespeichert hat)"},
        "execution": EXEC, "protocol": f"docs/genesis/STUDY{n}_PROTOKOLL.md", "result": f"docs/genesis/{DOCS[n]}",
        "inRegister": True, "note": info.get("note"),
        "verdict": "passed" if passed is True else "failed" if passed is False else "diagnostic",
        "registerResult": res, "blocks": None, "blockResults": None, "registerParts": None,
        "generatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    }
    by_year: dict[str, list] = {}; by_side: dict[str, list] = {}; reasons: dict[str, int] = {}
    for t in trades:
        by_year.setdefault(t["day"][:4], []).append(t); by_side.setdefault(t["side"], []).append(t)
        reasons[t["exitReason"]] = reasons.get(t["exitReason"], 0) + 1
    out = {"meta": meta, "summary": el.metrics(trades), "curve": el.day_curve(trades, days),
           "byYear": {y: el.metrics(v) for y, v in sorted(by_year.items())},
           "bySide": {s: el.metrics(v) for s, v in sorted(by_side.items())},
           "byInstrument": {i: el.metrics([t for t in trades if t["instrument"] == i]) for i in sorted({t["instrument"] for t in trades})},
           "exitReasons": dict(sorted(reasons.items())), "gate": None, "controls": None, "trades": trades}
    return el.json_safe(out)


def main(argv=None) -> int:
    import resource_guard as rgd
    want = {int(x) for x in (argv if argv is not None else sys.argv[1:])} or set(SPEC)
    reg = register_dev(); cost = _cost(); cache: dict = {}
    rows = sorted((n, c) for (n, c) in reg if n in want and n in SPEC and not c.startswith("POSTHOC"))
    with rgd.ResearchGuard("ledger-s34", "Ledger-Export Studien 34-41 (nur lesen)") as g:
        for n, c in rows:
            e = reg[(n, c)]
            if n == 40 and not c.startswith("WF|"):
                continue          # WF-RIDGE = Benchmark ohne gespeicherte Vorhersagen
            doc = build(n, e, cost, g, cache)
            p = el.write(doc)
            s = doc["summary"]
            print(f"{doc['meta']['slug']:<40} {s['trades']:>6} Trades  netto {s['net']:>11.2f}  -> {os.path.basename(p)}", flush=True)
    print("Index:", el.write_index())
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
