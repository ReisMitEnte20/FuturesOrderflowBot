"""GENESIS – einheitliches Forschungs-Trade-Ledger fuer das Dashboard (nur lesen, nur exportieren).

Liest die bereits berechneten Tagesdateien der Studien (study5..study11, audit_c02, spaeter study_c02x) und schreibt je
Variante eine JSON-Datei mit Meta, Trades, Kennzahlen, Tageskurve, Jahres-/Seitenzerlegung und Gate-Tabelle.
Zusaetzlich die 1m-Balken der Handelstage (fuer das Replay im Dashboard) – nur Tage, die im Ledger vorkommen.

Keine neue Berechnung von Signalen, keine Aenderung an eingefrorenen Studien-Dateien, kein Registereintrag.
Ausgabe AUSSERHALB des Repos (Marktdaten/Trades gehoeren nicht ins Repo):
  A:/FOB-Data/_state/research/ledger/<STUDY>__<VARIANTE>.json
  A:/FOB-Data/_state/research/ledger/_index.json
  A:/FOB-Data/_state/research/ledger/bars/<YYYY>/<day>.json

  python export_ledger.py all            # alle bekannten Varianten der Studien 5–11 + C02 Flat 15:59 (Audit)
  python export_ledger.py one STUDY11 C02
  python export_ledger.py bars           # 1m-Balken fuer alle Ledger-Tage (DEV-Cache bzw. bars1m_x fuer C02X)
  python export_ledger.py c02x           # erst nach dem freigegebenen C02X-Lauf sinnvoll (liest study_c02x/days)
"""
from __future__ import annotations

import argparse
import json
import math
import os
import pickle
import sys
from collections import defaultdict
from datetime import datetime, timezone
from zoneinfo import ZoneInfo

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
STATE = os.environ.get("FOB_RESEARCH_STATE", "A:/FOB-Data/_state/research")
OUT = os.environ.get("FOB_LEDGER_OUT", os.path.join(STATE, "ledger"))
REGISTER = os.path.join(REPO, "docs", "genesis", "register", "EXPERIMENT_LOG.jsonl")
ET = ZoneInfo("America/New_York")
VERSION = "ledger-1"

# Studie -> (Ordner, Report-Datei, Varianten, Format). Format: "hyp" (res["hyp"][H][S1|S2]), "top" (res[S1|S2]),
# "s5" (Tupel aus fastexec, M0=1 Tick, S2=2 Ticks), "trades" (res["trades"][S1|S2]).
STUDIES: dict[str, dict] = {
    "STUDY5": {"dir": "study5", "report": "study5_report_DEV.json", "fmt": "s5", "s1": "M0", "s2": "S2",
               "vars": ["N03/HI", "N03/LO", "OF1/OI", "OF1/RET", "OFN/OI", "OFN/RET"]},
    "STUDY6": {"dir": "study6", "report": "study6_report_DEV.json", "fmt": "hyp",
               "vars": ["H01", "H02", "H03", "H04", "H05", "H06", "H07", "H08", "H09", "H10", "H11"]},
    "STUDY7": {"dir": "study7", "report": "study7_report_DEV.json", "fmt": "hyp",
               "vars": ["K01", "K02", "K03", "K04", "K05", "K06", "K07", "K08", "K09"]},
    "STUDY8": {"dir": "study8", "report": "study8_report_DEV.json", "fmt": "hyp",
               "vars": ["S01", "S01R", "S02", "S02R", "S03", "S03R"]},
    "STUDY9": {"dir": "study9", "report": "study9_report_DEV.json", "fmt": "hyp", "vars": ["Q01", "Q02", "Q03", "Q04", "Q05"]},
    "STUDY10": {"dir": "study10", "report": "study10_report_DEV.json", "fmt": "top", "vars": ["M1"]},
    "STUDY11": {"dir": "study11", "report": "study11_report_DEV.json", "fmt": "hyp", "vars": ["C01", "C02", "C03", "C03R"]},
}
# Unabhaengiger Test C02X (Y2019 robustness + Y2020 stress), nur nach Freigabe gelaufen; Bericht von study_c02x.py
C02X_STUDY = {"dir": "study_c02x", "report": "study_c02x_report.json", "fmt": "trades", "vars": ["C02"]}
C02X_CRITERIA = {
    "K1": "Netto S1 > 0, PF ≥ 1,10, netto S2 > 0 (tickgenau und Balken)",
    "K2": "Block-Bootstrap (5-Tage-Bloecke, tickgenau) p < 0,10",
    "K3": "Beta-Ueberschuss ueber „immer long, gleiche Zeit/Haltedauer“ > 0",
    "K4": "Kein Block (2019, 2020) mit PF < 0,90",
    "K5": "Short-Seite nicht signifikant negativ",
    "K6": "Zufallsrichtung (20 Seeds) p < 0,10",
    "K7": "Timing-Placebo (a″) p < 0,10",
}

# Zusatz-Varianten, die nicht im Register stehen (ehrlich gekennzeichnet)
EXTRA = {
    ("STUDY11", "C02-F1559"): {"dir": "audit_c02", "fmt": "flat1559",
                               "note": "Audit-Korrektur: C02 mit Flat 15:59 ET wie im Protokoll/Paper (Studie 11 rechnete versehentlich bis 16:59). "
                                       "Nicht im Register; Grundlage des C02X-Entwurfs.",
                               "doc": "docs/genesis/STUDY11_C02_AUDIT.md", "base": "C02"},
}
# Bester Forschungskandidat fuer Cockpit/Ergebnisse: DEV-Ledger + (spaeter) unabhaengiger Test C02X auf 2019/2020
CANDIDATE = {"slug": "STUDY11__C02-F1559", "oosSlug": "STUDY_C02X__C02",
             "pendingText": "wartet auf Freigabe C02X (2019/2020, einmalig) – noch kein unabhaengiger Test"}
PRIORITY = [("STUDY11", "C02-F1559"), ("STUDY11", "C02"), ("STUDY7", "K02"), ("STUDY5", "N03/HI"), ("STUDY6", "H02"),
            ("STUDY11", "C01"), ("STUDY7", "K05")]


# --------------------------------------------------------------------------------------------- Konfiguration
def instrument() -> dict:
    with open(os.path.join(REPO, "config", "instruments", "mnq.example.json"), encoding="utf-8") as fh:
        ins = json.load(fh)
    with open(os.path.join(REPO, "config", "fees", "amp-rithmic-mnq.example.json"), encoding="utf-8") as fh:
        fee = json.load(fh)
    side = _fee_per_side(fee)
    return {"symbol": ins["symbol"], "tickSize": float(ins["tickSize"]), "tickValue": float(ins["tickValue"]), "feePerSide": side}


def _fee_per_side(fee: dict) -> float | None:
    """Gebuehr je Seite aus der Fee-Config (Summe aller Positionen je Seite), tolerant gegen Feldnamen."""
    parts = [float(v) for k, v in fee.items() if k.endswith("PerSide") and isinstance(v, (int, float))]
    return round(sum(parts), 4) if parts else None


def slug(study: str, variant: str) -> str:
    return f"{study}__{variant.replace('/', '-')}"


# --------------------------------------------------------------------------------------------- Register / Report
def register_entries(path: str = REGISTER) -> dict[str, dict]:
    out: dict[str, dict] = {}
    if not os.path.exists(path):
        return out
    with open(path, encoding="utf-8") as fh:
        for line in fh:
            line = line.strip()
            if not line:
                continue
            try:
                e = json.loads(line.replace("Infinity", "null").replace("NaN", "null"))
            except json.JSONDecodeError:
                continue
            if isinstance(e, dict) and e.get("strategy"):
                prev = out.get(e["strategy"])
                if prev and prev.get("utc") == e.get("utc") and prev.get("block") != e.get("block"):
                    e = merge_blocks(prev, e)           # gleicher Lauf, mehrere Bloecke (z. B. C02X Y2019 + Y2020)
                out[e["strategy"]] = e                      # sonst: letzter Eintrag gewinnt
    return out


def merge_blocks(a: dict, b: dict) -> dict:
    """Zwei Registerzeilen desselben Laufs (gleiche utc) zu einer Sicht: Zeitraum min..max, Bloecke verbunden, Ergebnisse je Block."""
    parts = a.get("_parts") or [a]
    parts = parts + [b]
    m = dict(b)
    m["from"] = min(p.get("from") or "9999" for p in parts)
    m["to"] = max(p.get("to") or "" for p in parts)
    m["block"] = "+".join(p.get("block") or "?" for p in parts)
    m["purpose"] = "+".join(p.get("purpose") or "?" for p in parts)
    m["_parts"] = parts
    m["result"] = None                                   # Gesamturteil kommt aus dem Studienbericht, nicht aus einer Blockzeile
    return m


def report_block(study: str, variant: str) -> dict:
    cfg = STUDIES.get(study)
    if not cfg:
        return {}
    p = os.path.join(STATE, cfg["dir"], cfg["report"])
    if not os.path.exists(p):
        return {}
    with open(p, encoding="utf-8") as fh:
        rep = json.load(fh)
    if isinstance(rep.get("criteria"), dict):                # C02X-Format: K1–K7 + Bloecke + Gesamt
        tot = rep.get("total") or {}
        blk = {"title": "C02 Rauschband · unabhaengiger Test 2019/2020 (Flat 15:59)",
               "gate": {f"{k} {C02X_CRITERIA.get(k, '')}".strip(): v for k, v in rep["criteria"].items()},
               "pass": rep.get("pass"), "valid": rep.get("valid"),
               "control": {"pDir": tot.get("pDir"), "dirMeanNet": tot.get("dirMean"),
                           "pTime": (tot.get("a2") or {}).get("p"), "timeMeanNet": (tot.get("a2") or {}).get("placeboMean")},
               "pBoot": tot.get("pBootTick"), "beta": {"excessNet": tot.get("betaExcess")},
               "symmetry": {"pShortNegative": (tot.get("short") or {}).get("pShortNegative")},
               "blocks": {k: {"trades": (v.get("bars") or {}).get("S1", {}).get("trades"), "net": (v.get("bars") or {}).get("S1", {}).get("net"),
                              "pf": (v.get("bars") or {}).get("S1", {}).get("pf")} for k, v in (rep.get("blocks") or {}).items()},
               "tickValidity": rep.get("tickValidity"), "_multipleTesting": rep.get("multipleTesting")}
        return blk
    for key in ("hypotheses", "variants"):
        if isinstance(rep.get(key), dict) and variant in rep[key]:
            blk = dict(rep[key][variant])
            for k in ("welch", "pBlockBoot", "pMech", "holm"):            # Studie 5: p-Werte stehen auf oberster Ebene
                if isinstance(rep.get(k), dict) and variant in rep[k]:
                    blk.setdefault(k, rep[k][variant])
            blk["_multipleTesting"] = rep.get("multipleTesting")
            return blk
    if study == "STUDY10" and isinstance(rep.get("M1"), dict):
        return rep["M1"]
    if study == "STUDY10":
        return {k: v for k, v in rep.items() if k in ("gate", "pass", "S1", "S2", "control", "beta", "symmetry", "perm", "dsr")}
    return {}


def controls_from(blk: dict) -> dict:
    """Kompakte Kontrollen fuer die Detailansicht (nur vorhandene Werte)."""
    c = {}
    ctrl = blk.get("control") or {}
    for k_out, k_in in (("pDir", "pDir"), ("pTime", "pTime"), ("dirMeanNet", "dirMeanNet"), ("timeMeanNet", "timeMeanNet"), ("p", "p")):
        if k_in in ctrl:
            c[k_out] = ctrl[k_in]
    for k in ("pHolm", "holm", "pBoot", "pBlockBoot", "pMech", "negYears"):
        if k in blk:
            c[k] = blk[k]
    if isinstance(blk.get("beta"), dict):
        c["betaExcess"] = blk["beta"].get("excessNet"); c["betaP"] = blk["beta"].get("pBoot")
    if isinstance(blk.get("symmetry"), dict):
        c["pShortNegative"] = blk["symmetry"].get("pShortNegative")
    if isinstance(blk.get("dsr"), dict):
        c["dsr"] = blk["dsr"]
    return c


# --------------------------------------------------------------------------------------------- Trades lesen
def _iso(ns: int | None) -> tuple[str | None, str | None]:
    if not ns:
        return None, None
    dt = datetime.fromtimestamp(ns / 1e9, tz=timezone.utc)
    return dt.strftime("%Y-%m-%dT%H:%M:%SZ"), dt.astimezone(ET).strftime("%Y-%m-%d %H:%M:%S")


def _pick(res: dict, fmt: str, variant: str, key: str):
    if fmt == "hyp":
        return ((res.get("hyp") or {}).get(variant) or {}).get(key) or []
    if fmt == "top":
        return res.get(key) or []
    if fmt == "trades":
        return (res.get("trades") or {}).get(key) or []
    if fmt == "flat1559":
        return res.get("flat1559") or [] if key == "S1" else []
    if fmt == "s5":
        return ((res.get("s5") or {}).get(variant) or {}).get(key) or []
    return []


def norm_trade(day: str, tr, fmt: str, ins: dict, slip_ticks: int) -> dict:
    """Ein Trade im Ledger-Format. Preise in Punkten; grossTicks = Kursweg zwischen den tatsaechlichen Fills (nach Slippage)."""
    ts = ins["tickSize"]; tv = ins["tickValue"]
    if fmt == "s5":
        # (signal_idx, signal_ts, seg, side, contracts, entry_ts, exit_ts, reason, net, gross_ticks, fees, mfe, mae, ...)
        side = int(tr[3]); e_ns, x_ns = int(tr[5]), int(tr[6]); reason = str(tr[7]); net = float(tr[8])
        gross = int(tr[9]); fees = float(tr[10]); entry = exitp = None; sig = int(tr[1]); seg = tr[2]
        mfe, mae = tr[11], tr[12]
    else:
        side = int(tr["side"]); e_ns, x_ns = int(tr["entry_ts"]), int(tr["exit_ts"]); reason = str(tr["reason"])
        net = float(tr["net"]); gross = int(tr["gross"]); fees = float(tr["fees"])
        entry = round(int(tr["fill"]) * ts, 2); exitp = round(int(tr["px"]) * ts, 2); sig = int(tr.get("T") or e_ns); seg = None
        mfe = mae = None
    eu, en = _iso(e_ns); xu, xn = _iso(x_ns); su, _ = _iso(sig)
    return {"day": day, "side": "Long" if side > 0 else "Short", "qty": 1, "signalUtc": su, "entryUtc": eu, "exitUtc": xu,
            "entryEt": en, "exitEt": xn, "entry": entry, "exit": exitp, "grossTicks": gross, "grossUsd": round(gross * tv, 2),
            "feesUsd": round(fees, 2), "slippageTicks": 2 * slip_ticks, "slippageUsd": round(2 * slip_ticks * tv, 2),
            "netUsd": round(net, 2), "netS2Usd": None, "exitReason": reason, "segment": seg,
            "holdMin": round((x_ns - e_ns) / 6e10, 1), "mfeTicks": mfe, "maeTicks": mae}


def iter_days(dirname: str):
    d = os.path.join(STATE, dirname, "days")
    if not os.path.isdir(d):
        return
    for f in sorted(os.listdir(d)):
        if f.endswith(".pkl"):
            with open(os.path.join(d, f), "rb") as fh:
                yield pickle.load(fh)                          # eigene, lokal erzeugte Dateien


def collect(study: str, variant: str, ins: dict) -> tuple[list[dict], list[str], dict]:
    """Trades (S1, mit S2-Netto je Trade) + alle gehandelten (nicht Warmup-)Tage."""
    if (study, variant) in EXTRA:
        cfg = EXTRA[(study, variant)]; fmt = cfg["fmt"]; dirname = cfg["dir"]; k1, k2 = "S1", None
    else:
        cfg = STUDIES[study]; fmt = cfg["fmt"]; dirname = cfg["dir"]; k1, k2 = cfg.get("s1", "S1"), cfg.get("s2", "S2")
    trades: list[dict] = []; days: list[str] = []; blocks: dict[str, int] = defaultdict(int)
    for res in iter_days(dirname):
        if res.get("warmup"):
            continue
        day = res["day"]; days.append(day)
        if res.get("block"):
            blocks[res["block"]] += 1
        s1 = _pick(res, fmt, variant, k1)
        s2 = _pick(res, fmt, variant, k2) if k2 else []
        s2_by = {}
        for t in s2:
            key = int(t[1]) if fmt == "s5" else int(t.get("T") or t["entry_ts"])
            s2_by[key] = float(t[8]) if fmt == "s5" else float(t["net"])
        for t in s1:
            row = norm_trade(day, t, fmt, ins, 1)
            key = int(t[1]) if fmt == "s5" else int(t.get("T") or t["entry_ts"])
            if key in s2_by:
                row["netS2Usd"] = round(s2_by[key], 2)
            elif fmt == "flat1559":                           # ohne Stopps: S2 = S1 - 2 x 1 Tick (je Seite +1 Tick)
                row["netS2Usd"] = round(row["netUsd"] - 2 * ins["tickValue"], 2) if row["exitReason"] == "time" else None
            if res.get("block"):
                row["block"] = res["block"]
            trades.append(row)
    for i, t in enumerate(trades):
        t["n"] = i + 1
    return trades, days, dict(blocks)


# --------------------------------------------------------------------------------------------- Kennzahlen
def metrics(trades: list[dict]) -> dict:
    n = len(trades)
    net = [t["netUsd"] for t in trades]
    wins = [x for x in net if x > 0]; losses = [x for x in net if x < 0]
    gw, gl = sum(wins), -sum(losses)
    s2 = [t["netS2Usd"] for t in trades if t["netS2Usd"] is not None]
    return {"trades": n, "net": round(sum(net), 2), "netS2": round(sum(s2), 2) if len(s2) == n and n else None,
            "winRate": round(len(wins) / n, 4) if n else None,
            "pf": round(gw / gl, 3) if gl > 0 else (None if gw == 0 else math.inf),
            "expectancy": round(sum(net) / n, 2) if n else None,
            "avgTicks": round(sum(t["grossTicks"] for t in trades) / n, 2) if n else None,
            "avgWin": round(gw / len(wins), 2) if wins else None, "avgLoss": round(-gl / len(losses), 2) if losses else None,
            "fees": round(sum(t["feesUsd"] for t in trades), 2), "avgHoldMin": round(sum(t["holdMin"] for t in trades) / n, 1) if n else None}


def day_curve(trades: list[dict], days: list[str]) -> dict:
    by = defaultdict(float)
    for t in trades:
        by[t["day"]] += t["netUsd"]
    eq = []; cum = 0.0; peak = 0.0; mdd = 0.0
    for d in sorted(set(days) | set(by)):
        cum += by.get(d, 0.0); peak = max(peak, cum); dd = cum - peak; mdd = min(mdd, dd)
        eq.append({"day": d, "net": round(by.get(d, 0.0), 2), "equity": round(cum, 2), "drawdown": round(dd, 2)})
    dn = sorted(((v, d) for d, v in by.items()), reverse=True)
    total = sum(by.values())
    top10 = sum(v for v, _ in dn[:10])
    return {"equity": eq, "maxDrawdown": round(-mdd, 2),
            "bestDays": [{"day": d, "net": round(v, 2)} for v, d in dn[:5]],
            "worstDays": [{"day": d, "net": round(v, 2)} for v, d in sorted(dn)[:5]],
            "top10Share": round(top10 / total, 4) if total > 0 else None,
            "netWithoutTop10": round(total - top10, 2), "days": len(eq), "tradeDays": len(by)}


def json_safe(o):
    if isinstance(o, float):
        return None if (math.isnan(o) or math.isinf(o)) else o
    if isinstance(o, dict):
        return {str(k): json_safe(v) for k, v in o.items()}
    if isinstance(o, (list, tuple)):
        return [json_safe(v) for v in o]
    if hasattr(o, "item"):
        return json_safe(o.item())
    return o


def _verdict(e: dict, rep: dict, extra) -> str:
    if extra:
        return "diagnostic"
    if isinstance(rep.get("pass"), bool) and (rep.get("gate") is not None):
        return "passed" if rep["pass"] else "failed"
    if e:
        return "passed" if (e.get("result") or {}).get("pass") else "failed"
    return "unknown"


def _years(a: str | None, b: str | None) -> float | None:
    if not a or not b:
        return None
    from datetime import date
    return round(((date.fromisoformat(b) - date.fromisoformat(a)).days + 1) / 365.25, 2)


def build(study: str, variant: str, ins: dict | None = None, reg: dict | None = None) -> dict:
    ins = ins or instrument(); reg = reg if reg is not None else register_entries()
    extra = EXTRA.get((study, variant))
    base = extra["base"] if extra else variant
    trades, days, blocks = collect(study, variant, ins)
    rep = report_block(study, base)
    e = reg.get(f"{study}/{base}") or {}
    k = study.replace("STUDY", "")
    gate = rep.get("gate") if not extra else None
    meta = {
        "study": study, "variant": variant, "slug": slug(study, variant), "version": VERSION,
        "title": (rep.get("title") or base) + (" · Flat 15:59 (Audit-Korrektur)" if extra else ""),
        "block": e.get("block") or ("DEV" if not blocks else "+".join(sorted(blocks))),
        "from": e.get("from") or (days[0] if days else None), "to": e.get("to") or (days[-1] if days else None),
        "years": _years(e.get("from") or (days[0] if days else None), e.get("to") or (days[-1] if days else None)),
        "tradedFrom": days[0] if days else None, "tradedDays": len(days),
        "instrument": ins["symbol"], "qty": 1, "tickSize": ins["tickSize"], "tickValue": ins["tickValue"],
        "feePerSide": ins["feePerSide"],
        "costs": {"S1": "Gebuehren + 1 Tick Slippage je Seite (Einstieg und Ausstieg)", "S2": "Gebuehren + 2 Ticks Slippage je Seite"},
        "execution": "1m-Balken (Einstieg Eroeffnung des naechsten Balkens)" if study != "STUDY5" else "tickgenau (fastexec, 250 ms Latenz)",
        "protocol": f"docs/genesis/STUDY{k}_PROTOKOLL.md" if not extra else "docs/genesis/STUDY11_PROTOKOLL.md",
        "result": (extra["doc"] if extra else "docs/genesis/STUDY_C02X_ERGEBNIS.md" if study == "STUDY_C02X"
                   else f"docs/genesis/STUDY{k}_ERGEBNIS_DEV.md"),
        "inRegister": bool(e) and not extra, "note": extra["note"] if extra else None,
        "verdict": _verdict(e, rep, extra),
        "registerResult": e.get("result") if not extra else None, "blocks": blocks or None,
        "blockResults": rep.get("blocks") if isinstance(rep.get("blocks"), dict) else None,
        "registerParts": [{"block": p.get("block"), "purpose": p.get("purpose"), "from": p.get("from"), "to": p.get("to"), "result": p.get("result")}
                          for p in e.get("_parts", [])] or None,
        "generatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    }
    by_year = defaultdict(list); by_side = defaultdict(list); reasons = defaultdict(int)
    for t in trades:
        by_year[t["day"][:4]].append(t); by_side[t["side"]].append(t); reasons[t["exitReason"]] += 1
    out = {"meta": meta, "summary": metrics(trades), "curve": day_curve(trades, days),
           "byYear": {y: metrics(v) for y, v in sorted(by_year.items())},
           "bySide": {s: metrics(v) for s, v in sorted(by_side.items())},
           "exitReasons": dict(sorted(reasons.items())),
           "gate": gate, "controls": controls_from(rep) if not extra else None,
           "trades": trades}
    return json_safe(out)


def write(doc: dict, out: str = OUT) -> str:
    os.makedirs(out, exist_ok=True)
    p = os.path.join(out, f"{doc['meta']['slug']}.json")
    with open(p + ".tmp", "w", encoding="utf-8") as fh:
        json.dump(doc, fh, ensure_ascii=False, separators=(",", ":"))
    os.replace(p + ".tmp", p)
    return p


def write_index(out: str = OUT) -> str:
    items = []
    for f in sorted(os.listdir(out)):
        if f.endswith(".json") and "__" in f and not f.startswith("_"):
            with open(os.path.join(out, f), encoding="utf-8") as fh:
                d = json.load(fh)
            m = d["meta"]; s = d["summary"]; c = d["curve"]
            items.append({"slug": m["slug"], "study": m["study"], "variant": m["variant"], "title": m["title"], "block": m["block"],
                          "verdict": m["verdict"], "inRegister": m["inRegister"], "trades": s["trades"], "net": s["net"],
                          "netS2": s["netS2"], "pf": s["pf"], "maxDrawdown": c["maxDrawdown"], "from": m["from"], "to": m["to"],
                          "instrument": m.get("instrument"),
                          "priority": [slug(*p) for p in PRIORITY].index(m["slug"]) if m["slug"] in [slug(*p) for p in PRIORITY] else None})
    p = os.path.join(out, "_index.json")
    with open(p, "w", encoding="utf-8") as fh:
        json.dump({"version": VERSION, "generatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"), "items": items,
                   "candidate": candidate(items)}, fh, ensure_ascii=False, indent=1)
    return p


def candidate(items: list[dict]) -> dict | None:
    """Status des besten Kandidaten: 'awaiting-oos' (nur DEV) | 'oos-passed' | 'oos-failed' | 'oos-unknown'."""
    by = {i["slug"]: i for i in items}
    dev = by.get(CANDIDATE["slug"])
    if dev is None:
        return None
    oos = by.get(CANDIDATE["oosSlug"])
    if oos is None:
        status, text = "awaiting-oos", CANDIDATE["pendingText"]
    else:
        status = {"passed": "oos-passed", "failed": "oos-failed"}.get(oos["verdict"], "oos-unknown")
        text = {"oos-passed": "C02X auf 2019/2020 bestanden – naechster Schritt VAL (nur mit Freigabe)",
                "oos-failed": "C02X nicht bestanden – Familie geschlossen",
                "oos-unknown": "C02X gelaufen, Urteil noch nicht im Register"}[status]
    # Bester verbleibender DEV-Nahkandidat (nicht C02-Familie, nur im Register, Netto S2 > 0): ausdruecklich NICHT bestaetigt
    rest = [i for i in items if i["inRegister"] and not i["variant"].startswith("C02") and i["study"].startswith("STUDY")
            and (i.get("netS2") or 0) > 0 and i["trades"] >= 200 and (i.get("pf") or 0) >= 1.10]
    nxt = max(rest, key=lambda i: i.get("netS2") or 0, default=None)   # hoechstes Netto S2 unter PF >= 1,10 und >= 200 Trades
    return {"slug": dev["slug"], "study": dev["study"], "variant": dev["variant"], "title": dev["title"], "status": status,
            "statusText": text, "dev": dev, "oos": oos,
            "next": ({**nxt, "label": "DEV-Nahkandidat, nicht bestaetigt"} if (nxt and status == "oos-failed") else None)}


# --------------------------------------------------------------------------------------------- Balken fuer das Replay
def export_bars(out: str = OUT, cache: str | None = None, only_days: set[str] | None = None) -> int:
    """1m-Balken der Ledger-Tage (kompakt) fuer das Dashboard-Replay. Liest nur den 1m-Cache (bereits aggregiert)."""
    sys.path.insert(0, HERE)
    import bars1m
    days: set[str] = set(only_days or ())
    if not days:
        for f in os.listdir(out):
            if f.endswith(".json") and "__" in f:
                with open(os.path.join(out, f), encoding="utf-8") as fh:
                    days |= {t["day"] for t in json.load(fh)["trades"]}
    n = 0
    for day in sorted(days):
        p = os.path.join(out, "bars", day[:4], f"{day}.json")
        if os.path.exists(p):
            continue
        b = None
        if cache:
            import pyarrow.parquet as pq
            src = os.path.join(cache, day[:4], f"{day}.parquet")
            if os.path.exists(src):
                tb = pq.read_table(src); b = {k: tb.column(k).to_numpy() for k in ("ts_utc", "o", "h", "l", "c", "buy_vol", "sell_vol")}
        else:
            b = bars1m.load_bars(day)
        if b is None or not len(b["ts_utc"]):
            continue
        ts = 0.25
        rows = [[int(t // 1_000_000_000), round(int(o) * ts, 2), round(int(h) * ts, 2), round(int(lo) * ts, 2), round(int(c) * ts, 2),
                 int(bv) + int(sv), int(bv) - int(sv)]
                for t, o, h, lo, c, bv, sv in zip(b["ts_utc"], b["o"], b["h"], b["l"], b["c"], b["buy_vol"], b["sell_vol"])]
        os.makedirs(os.path.dirname(p), exist_ok=True)
        with open(p, "w", encoding="utf-8") as fh:
            json.dump({"day": day, "cols": ["t", "o", "h", "l", "c", "v", "delta"], "rows": rows}, fh, separators=(",", ":"))
        n += 1
    return n


# --------------------------------------------------------------------------------------------- CLI
def all_variants() -> list[tuple[str, str]]:
    out = list(PRIORITY)
    for st, cfg in STUDIES.items():
        for v in cfg["vars"]:
            if (st, v) not in out:
                out.append((st, v))
    return out


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = ap.add_subparsers(dest="cmd", required=True)
    sub.add_parser("all")
    o = sub.add_parser("one"); o.add_argument("study"); o.add_argument("variant")
    sub.add_parser("bars")
    sub.add_parser("c02x")
    sub.add_parser("index")
    a = ap.parse_args(argv)
    ins = instrument(); reg = register_entries()
    if a.cmd == "one":
        print(write(build(a.study, a.variant, ins, reg))); write_index(); return 0
    if a.cmd == "all":
        for st, v in all_variants():
            try:
                doc = build(st, v, ins, reg)
            except Exception as ex:  # eine fehlende Studie darf den Rest nicht stoppen
                print(f"SKIP {st}/{v}: {ex}"); continue
            print(f"{write(doc)}  trades={doc['summary']['trades']} net={doc['summary']['net']}")
        print(write_index()); return 0
    if a.cmd == "bars":
        print(f"bars written: {export_bars()}"); return 0
    if a.cmd == "index":
        print(write_index()); return 0
    if a.cmd == "c02x":
        d = os.path.join(STATE, "study_c02x", "days")
        if not os.path.isdir(d) or not os.listdir(d):
            print("C02X noch nicht gelaufen (keine Tagesdateien) – nichts exportiert."); return 0
        STUDIES["STUDY_C02X"] = C02X_STUDY
        doc = build("STUDY_C02X", "C02", ins, reg)
        print(write(doc)); write_index()
        days = {t["day"] for t in doc["trades"]}
        print(f"bars written: {export_bars(cache=os.path.join(STATE, 'bars1m_x'), only_days=days)}"); return 0
    return 1


if __name__ == "__main__":
    sys.exit(main())
