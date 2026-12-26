"""PROJECT NEXUS §4 - "Warum verlieren wir?" Querschnitts-Diagnose aller GENESIS-Studien aus VORHANDENEN Ausgaben.

Nur Diagnose, keine Freigabe und keine Rettung alter Strategien. Nur Research, keine Orders, keine Broker.

Gelesen wird ausschliesslich (nur lesend, Datei fuer Datei):
  - docs/genesis/register/EXPERIMENT_LOG.jsonl (tolerant: NaN/Infinity -> None),
  - Ledger-Dateien  <STATE>/ledger/*.json (je Trade: grossTicks/feesUsd/slippageUsd/netUsd/exitReason ...),
  - Tages-Pickles   <STATE>/<studie>/<unterordner>/*.pkl (je Tag eine Datei, nach Gebrauch freigegeben).
Nicht gelesen wird die Tick-Datenbank. Es gibt keine neue Marktauswertung.
Geschrieben wird nur nach <OUT> (Standard A:/FOB-Data/_state/nexus/why_failed): je Teil ein Cache und summary.json.

Kostenzerlegung je Trade (Engines fastexec/batch1m/Studie 38/39 und Ledger):
  brutto_vor_kosten = Kursweg zwischen den Fills NACH Latenz, VOR Slippage und Gebuehren
                    = gross_nach_slippage + modellierte Slippage
  modellierte Slippage = slip je Marktseite; Ziel-Ausstiege der fastexec/batch1m-Engines sind Limit-Fills (0 Slippage).
  netto = brutto_vor_kosten - Slippage - Gebuehren   (wird je Trade gegen das gespeicherte Netto geprueft)
Die Latenz selbst ist im Fillpreis enthalten und aus diesen Ausgaben NICHT abtrennbar (der Entscheidungspreis ist nicht
gespeichert); dafuer gibt es nur die vorhandenen Latenz-Sensitivitaeten (P1 L50..L500, DIAG34).

Alles, was hier bei anderen Kosten gerechnet wird (Break-even), ist eine HYPOTHETISCHE Sensitivitaet, kein Ergebnis.

CLI (Python immer mit -I):
  python -I research/nexus/why_failed.py register
  python -I research/nexus/why_failed.py ledgers
  python -I research/nexus/why_failed.py reports     (Walk-Forward-Berichte 16-25: Training gegen OOS)
  python -I research/nexus/why_failed.py sensitivity (gespeicherte Latenz-/Slippage-Stufen P1, S2-S4)
  python -I research/nexus/why_failed.py pickles [--study P1 S14 ...]
  python -I research/nexus/why_failed.py summarize
  python -I research/nexus/why_failed.py all
"""
from __future__ import annotations

import argparse
import gc
import json
import math
import os
import pickle
import re
import sys
import time
from collections import Counter, defaultdict
from datetime import datetime, timezone

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
LOG_PATH = os.path.join(REPO, "docs", "genesis", "register", "EXPERIMENT_LOG.jsonl")
ENGINE_DIR = os.path.join(REPO, "research", "genesis-engine")
STATE = os.environ.get("FOB_RESEARCH_STATE", "A:/FOB-Data/_state/research")
OUT = os.environ.get("FOB_NEXUS_OUT", "A:/FOB-Data/_state/nexus/why_failed")
VERSION = "why-failed-1"

# Tickwerte (config/instruments: MNQ 0,50 USD, MES 1,25 USD). "ES" in den Studien 35-41 = Ausfuehrung in MES.
TICK_VALUE = {"MNQ": 0.5, "MES": 1.25, "ES": 1.25}
# Kostenhuerde der NEXUS-Vorgabe je Rundreise: 2 x 0,50 USD Gebuehr + 2 x 1 Tick Slippage.
HURDLE_TICKS = {"MNQ": 4.0, "MES": 2.8, "ES": 2.8}
# Untere plausible Kosten (hypothetisch): MNQ = effektiver Spread RTH 0,97 Tick (G26, Roll) + 2 x 0,50 USD = 2,97 Ticks.
# MES = Annahme 1 Tick effektiver Spread + 0,8 Tick Gebuehr (nicht gemessen). Gegenlaeufig: Audit A1 findet die
# Engine-Regeln um 0,35-0,45 USD je Trade (S1) zu freundlich. Darum ist "Klasse 4" immer nur eine Hypothese.
FLOOR_TICKS = {"MNQ": 2.97, "MES": 1.8, "ES": 1.8}
TARGET_REASONS = {"target"}
LIMIT_TARGET_LEDGERS = {"STUDY5", "STUDY6", "STUDY7", "STUDY8", "STUDY9", "STUDY10", "STUDY11", "STUDY_C02X",
                        "STUDY34", "STUDY37"}
HOLD_EDGES = (2, 5, 15, 30, 60, 120)                 # Minuten -> Klassen <=2, 2-5, 5-15, 15-30, 30-60, 60-120, >120
CLASS_NAMES = {
    1: "brutto negativ",
    2: "brutto positiv, netto negativ",
    3: "nur zeitweise (Regime)",
    4: "waere bei niedrigeren Kosten positiv (hypothetisch)",
    5: "nur an Stichprobe/Teststaerke gescheitert",
    6: "statistisch interessant, aber nicht handelbar",
    7: "moeglicherweise zu frueh verworfen (nur Hypothese)",
}


# =========================================================================================== Register (tolerant)
def parse_jsonl_tolerant(lines) -> tuple[list[dict], list[int], list[int]]:
    """Liest JSON-Zeilen. Nicht-Standard-Konstanten (NaN, Infinity, -Infinity) werden zu None.
    Rueckgabe: (Eintraege mit '_line', Zeilennummern mit solchen Konstanten, unlesbare Zeilen)."""
    entries: list[dict] = []
    nan_lines: list[int] = []
    bad_lines: list[int] = []
    for no, raw in enumerate(lines, 1):
        s = raw.strip() if isinstance(raw, str) else raw.decode("utf-8").strip()
        if not s:
            continue
        hit: list[str] = []

        def _const(tok: str, _hit=hit):
            _hit.append(tok)
            return None

        try:
            obj = json.loads(s, parse_constant=_const)
        except json.JSONDecodeError:
            bad_lines.append(no)
            continue
        if not isinstance(obj, dict):
            bad_lines.append(no)
            continue
        if hit:
            nan_lines.append(no)
        obj["_line"] = no
        entries.append(obj)
    return entries, nan_lines, bad_lines


def study_key(strategy: str | None) -> str:
    s = strategy or ""
    if s.startswith("PULSE/"):
        return "P1"
    if s.startswith("NEXUS/"):
        return "NEXUS"                       # NEXUS-Protokolle (beschreibend), keine GENESIS-Strategietests
    if s.startswith("ORACLE"):
        return "ORACLE"
    if s.startswith("STUDY_C02X"):
        return "C02X"
    if s.startswith("TRAIL1720"):
        return "TRAIL1720"
    m = re.match(r"STUDY(\d+)(B?)\b", s) or re.match(r"STUDY(\d+)(B?)/", s)
    if m:
        return f"S{int(m.group(1))}{m.group(2)}"
    m = re.match(r"S(\d+)-", s)
    if m:
        return f"S{int(m.group(1))}"
    return s or "?"


def _study_no(key: str) -> int | None:
    m = re.match(r"S(\d+)", key)
    return int(m.group(1)) if m else None


def count_variants(entries: list[dict]) -> dict:
    """Zaehlt Varianten je Studie aus dem Register.
    gridDEV  = Summe 'gridConfigsInFamily' ueber die DEV-Familieneintraege (Zweck development),
    hypDEV   = Zahl der DEV-Eintraege ohne Gitterangabe (je (strategy, configId) einmal),
    folds    = Walk-Forward-Folds laut Parameter, sens = Groesse der Sensitivitaetsliste (z. B. P1: 9).
    Daraus mehrere ehrliche Definitionen (siehe 'definitions')."""
    per: dict[str, dict] = {}
    for e in entries:
        k = study_key(e.get("strategy"))
        d = per.setdefault(k, {"entries": 0, "blocks": Counter(), "purposes": Counter(), "familiesDEV": {},
                               "hypDEV": [], "folds": 1, "sens": 1, "otherBlocks": 0})
        d["entries"] += 1
        blk, pur = e.get("block"), e.get("purpose")
        d["blocks"][str(blk)] += 1
        d["purposes"][str(pur)] += 1
        params = e.get("params") if isinstance(e.get("params"), dict) else {}
        res = e.get("result") if isinstance(e.get("result"), dict) else {}
        sel = str(params.get("selection", ""))
        m = re.search(r"(\d+)\s*Folds", sel)
        if m:
            d["folds"] = max(d["folds"], int(m.group(1)))
        if isinstance(params.get("folds"), int):
            d["folds"] = max(d["folds"], int(params["folds"]))
        cf = params.get("configs")
        if isinstance(cf, list):
            d["sens"] = max(d["sens"], len(cf))
        elif isinstance(cf, int) and k in ("S2", "S3", "S4", "S5"):
            d["sens"] = max(d["sens"], cf)        # S2-S5: 'configs' = Sensitivitaetsliste M0,S2,S3,S5,L100,L500
        if blk == "DEV" and pur == "development":
            g = res.get("gridConfigsInFamily")
            if isinstance(g, (int, float)) and g:
                fam = str(e.get("strategy"))
                d["familiesDEV"][fam] = max(d["familiesDEV"].get(fam, 0), int(g))
            else:
                key = (str(e.get("strategy")), str(e.get("configId")))
                if key not in d["hypDEV"]:
                    d["hypDEV"].append(key)
        else:
            d["otherBlocks"] += 1
    studies = {}
    for k, d in per.items():
        studies[k] = {"entries": d["entries"], "blocks": dict(d["blocks"]), "purposes": dict(d["purposes"]),
                      "gridDEV": int(sum(d["familiesDEV"].values())), "familiesDEV": d["familiesDEV"],
                      "hypDEV": len(d["hypDEV"]), "folds": d["folds"], "sens": d["sens"], "otherBlocks": d["otherBlocks"]}

    def _sum(pred, field):
        return int(sum(v[field] for k, v in studies.items() if pred(k)))

    grid_14_27 = lambda k: (_study_no(k) is not None and 14 <= _study_no(k) <= 27) or k == "TRAIL1720"
    hyp_p1_12 = lambda k: k == "P1" or (_study_no(k) is not None and 2 <= _study_no(k) <= 12)
    post_audit = lambda k: _study_no(k) is not None and _study_no(k) >= 30
    a2 = _sum(grid_14_27, "gridDEV") + _sum(hyp_p1_12, "hypDEV")
    post = _sum(post_audit, "gridDEV") + _sum(post_audit, "hypDEV")
    looks = 0
    for k, v in studies.items():
        if k in ("ORACLE", "NEXUS"):
            continue
        looks += v["gridDEV"] * max(1, v["folds"]) + v["hypDEV"] * max(1, v["sens"])
    defs = {
        "A2_grid_S14_27_plus_TRAIL1720": _sum(grid_14_27, "gridDEV"),
        "A2_hyp_P1_S2_S12": _sum(hyp_p1_12, "hypDEV"),
        "A2_total": a2,
        "post_audit_S30_S41_dev_entries": post,
        "dev_rule_configs_total": a2 + post,
        "looks_incl_folds_and_sensitivities": looks,
        "register_lines": len(entries),
    }
    return {"studies": studies, "definitions": defs}


def run_register(path: str = LOG_PATH) -> dict:
    with open(path, encoding="utf-8") as f:
        entries, nan_lines, bad = parse_jsonl_tolerant(f)
    out = count_variants(entries)
    out.update({"source": "docs/genesis/register/EXPERIMENT_LOG.jsonl", "nanLines": nan_lines, "badLines": bad})
    return out


# =========================================================================================== Trade-Aggregation
def hold_bucket(minutes: float | None) -> str:
    if minutes is None or (isinstance(minutes, float) and math.isnan(minutes)):
        return "?"
    lo = 0
    for e in HOLD_EDGES:
        if minutes <= e:
            return f"{lo}-{e}"
        lo = e
    return f">{HOLD_EDGES[-1]}"


def half_of(day: str) -> str:
    return f"{day[:4]}H{1 if int(day[5:7]) <= 6 else 2}"


def remove_best_days(day_nets: dict, k: int) -> float:
    """Summe ohne die k besten Tage (beste = groesstes Tagesnetto)."""
    vals = sorted(day_nets.values(), reverse=True)
    return float(sum(vals[k:]))


def mean_sd_t(s: float, s2: float, n: int) -> tuple[float | None, float | None, float | None]:
    if n <= 0:
        return None, None, None
    m = s / n
    if n < 2:
        return m, None, None
    var = max(0.0, (s2 - n * m * m) / (n - 1))
    sd = math.sqrt(var)
    t = m / (sd / math.sqrt(n)) if sd > 0 else None
    return m, sd, t


class TradeAgg:
    """Streaming-Aggregat einer Variante. Je Trade USD-Groessen; Ticks je Kontrakt nur bei bekanntem Tickwert."""

    def __init__(self, instrument: str | None = None):
        self.instrument = instrument
        self.n = 0
        self.contracts = 0
        self.g_usd = self.slip_usd = self.fee_usd = self.net_usd = 0.0
        self.g_t = self.g_t2 = self.slip_t = self.fee_t = 0.0
        self.n_t = 0
        self.mismatch = 0
        self.days: dict[str, float] = {}
        self.years: dict[str, float] = defaultdict(float)
        self.years_g: dict[str, float] = defaultdict(float)
        self.years_n: dict[str, int] = defaultdict(int)
        self.r_n = 0
        self.r_g = self.r_cost = 0.0
        self.halves: dict[str, float] = defaultdict(float)
        self.side: dict[str, list] = {}
        self.reason: dict[str, list] = {}
        self.hold: dict[str, list] = {}
        self.hour: dict[str, list] = {}

    @staticmethod
    def _bump(tab: dict, key, g_t, net):
        r = tab.get(key)
        if r is None:
            r = tab[key] = [0, 0.0, 0.0, 0]
        r[0] += 1
        r[2] += net
        if g_t is not None:
            r[1] += g_t
            r[3] += 1

    def add(self, day: str, gross_before_usd: float, slip_usd: float, fee_usd: float, net_usd: float,
            tv: float | None, contracts: int = 1, side: int = 0, reason: str | None = None,
            hold_min: float | None = None, hour: int | None = None, dist: float | None = None) -> None:
        """dist = Stoppabstand in Ticks (falls gespeichert) -> Brutto und Kosten in R."""
        c = max(1, int(contracts or 1))
        self.n += 1
        self.contracts += c
        self.g_usd += gross_before_usd
        self.slip_usd += slip_usd
        self.fee_usd += fee_usd
        self.net_usd += net_usd
        if abs(gross_before_usd - slip_usd - fee_usd - net_usd) > 0.02 + 1e-6 * abs(net_usd):
            self.mismatch += 1
        g_t = None
        if tv:
            g_t = gross_before_usd / (tv * c)
            self.g_t += g_t
            self.g_t2 += g_t * g_t
            self.slip_t += slip_usd / (tv * c)
            self.fee_t += fee_usd / (tv * c)
            self.n_t += 1
        if tv and dist:
            risk_usd = float(dist) * tv * c
            self.r_g += gross_before_usd / risk_usd
            self.r_cost += (slip_usd + fee_usd) / risk_usd
            self.r_n += 1
        self.days[day] = self.days.get(day, 0.0) + net_usd
        self.years[day[:4]] += net_usd
        self.years_g[day[:4]] += gross_before_usd
        self.years_n[day[:4]] += 1
        self.halves[half_of(day)] += net_usd
        self._bump(self.side, "Long" if side > 0 else ("Short" if side < 0 else "?"), g_t, net_usd)
        self._bump(self.reason, str(reason), g_t, net_usd)
        self._bump(self.hold, hold_bucket(hold_min), g_t, net_usd)
        self._bump(self.hour, "?" if hour is None else f"{int(hour):02d}", g_t, net_usd)

    @staticmethod
    def _tab(tab: dict) -> dict:
        return {k: {"n": r[0], "grossT": (round(r[1] / r[3], 3) if r[3] else None), "netUsdPerTrade": round(r[2] / r[0], 3),
                    "netUsd": round(r[2], 2)} for k, r in sorted(tab.items())}

    def summary(self, base_days: int | None = None) -> dict:
        n = self.n
        if n == 0:
            return {"n": 0}
        g_m, g_sd, g_tstat = mean_sd_t(self.g_t, self.g_t2, self.n_t)
        dn = list(self.days.values())
        d_m, d_sd, d_t = mean_sd_t(sum(dn), sum(x * x for x in dn), len(dn))
        cost_t = (self.slip_t + self.fee_t) / self.n_t if self.n_t else None
        net_t = (g_m - cost_t) if (g_m is not None and cost_t is not None) else None
        years = {y: round(v, 2) for y, v in sorted(self.years.items())}
        halves = {h: round(v, 2) for h, v in sorted(self.halves.items())}
        out = {
            "n": n, "contracts": self.contracts, "instrument": self.instrument,
            "grossBeforeCostsUsd": round(self.g_usd, 2), "slippageUsd": round(self.slip_usd, 2),
            "feesUsd": round(self.fee_usd, 2), "netUsd": round(self.net_usd, 2),
            "grossUsdPerTrade": round(self.g_usd / n, 4), "costUsdPerTrade": round((self.slip_usd + self.fee_usd) / n, 4),
            "netUsdPerTrade": round(self.net_usd / n, 4),
            "grossT": None if g_m is None else round(g_m, 4), "grossSdT": None if g_sd is None else round(g_sd, 3),
            "tGross": None if g_tstat is None else round(g_tstat, 3),
            "slipT": round(self.slip_t / self.n_t, 4) if self.n_t else None,
            "feeT": round(self.fee_t / self.n_t, 4) if self.n_t else None,
            "costT": None if cost_t is None else round(cost_t, 4),
            "netT": None if net_t is None else round(net_t, 4),
            "breakEvenCostT": (round(g_m, 4) if (g_m is not None and g_m > 0) else None),
            "costShareOfGross": (round(cost_t / g_m, 3) if (g_m and g_m > 0 and cost_t is not None) else None),
            "tradedDays": len(dn), "baseDays": base_days,
            "tradesPerTradedDay": round(n / len(dn), 3) if dn else None,
            "tradesPerBaseDay": (round(n / base_days, 3) if base_days else None),
            "dayMeanUsd": None if d_m is None else round(d_m, 3), "dayT": None if d_t is None else round(d_t, 3),
            "netWithoutBest5": round(remove_best_days(self.days, 5), 2),
            "netWithoutBest10": round(remove_best_days(self.days, 10), 2),
            "best10Share": (round((self.net_usd - remove_best_days(self.days, 10)) / self.net_usd, 3)
                            if self.net_usd > 0 else None),
            "years": years, "yearsPos": sum(1 for v in years.values() if v > 0), "yearsTotal": len(years),
            "yearsGrossUsd": {y: round(v, 2) for y, v in sorted(self.years_g.items())},
            "yearsN": dict(sorted(self.years_n.items())),
            "grossR": round(self.r_g / self.r_n, 4) if self.r_n else None,
            "costR": round(self.r_cost / self.r_n, 4) if self.r_n else None,
            "halves": halves, "halvesPos": sum(1 for v in halves.values() if v > 0), "halvesTotal": len(halves),
            "side": self._tab(self.side), "exitReason": self._tab(self.reason), "holdMin": self._tab(self.hold),
            "hourEt": self._tab(self.hour), "consistencyMismatches": self.mismatch,
        }
        return out


# =========================================================================================== Normalisierung je Format
def _et_offset_s(day: str) -> int:
    """UTC-Offset von New York am Tag (Mittag) in Sekunden; DST-Umstellungen liegen nachts."""
    try:
        from zoneinfo import ZoneInfo
        dt = datetime(int(day[:4]), int(day[5:7]), int(day[8:10]), 17, 0, tzinfo=timezone.utc)
        return int(dt.astimezone(ZoneInfo("America/New_York")).utcoffset().total_seconds())
    except Exception:
        return -5 * 3600


def _hour(ns: int | None, off: int) -> int | None:
    if not ns:
        return None
    return int(((int(ns) // 1_000_000_000 + off) // 3600) % 24)


def contracts_from_fees(fees: float, fee_side: float | None) -> int:
    """Die fastexec-Dicts der Studien 12-37 speichern keine Kontraktzahl: aus Gebuehr / (2 x Gebuehr je Seite) ableiten."""
    if not fee_side:
        return 1
    return max(1, int(round(float(fees) / (2.0 * fee_side))))


def norm_fastexec(tr: dict, tv: float, slip_side: int, fee_side: float | None = None, limit_entry: bool = False) -> tuple:
    """fastexec/batch1m-Dict -> (gross_before_usd, slip_usd, fee_usd, net_usd, contracts, side, reason, hold, entry_ns).
    Marktseiten zahlen je slip_side Ticks; Ziel-Ausstieg (Limit) und Limit-Einstieg zahlen keine Slippage."""
    c = int(tr["c"]) if tr.get("c") else contracts_from_fees(tr.get("fees", 0.0), fee_side)
    reason = str(tr.get("reason"))
    sides = (0 if limit_entry else 1) + (0 if reason in TARGET_REASONS else 1)
    slip_t = slip_side * sides * c
    gross_after = float(tr["gross"])
    fee = float(tr["fees"])
    net = float(tr["net"])
    e, x = tr.get("entry_ts"), tr.get("exit_ts")
    hold = (int(x) - int(e)) / 6e10 if (e is not None and x is not None) else None
    dist = tr.get("dist")
    return ((gross_after + slip_t) * tv, slip_t * tv, fee, net, c, int(tr.get("side", 0)), reason, hold, e, dist)


def norm_s5(tr: tuple, tv: float, slip_side: int, fee_side: float | None = None, limit_entry: bool = False) -> tuple:
    """Tupel (signal_idx, signal_ts, seg, side, contracts, entry_ts, exit_ts, reason, net, gross_ticks, fees, ...)."""
    side, c, e, x, reason = int(tr[3]), int(tr[4] or 1), tr[5], tr[6], str(tr[7])
    net, gross_after, fee = float(tr[8]), float(tr[9]), float(tr[10])
    sides = (0 if limit_entry else 1) + (0 if reason in TARGET_REASONS else 1)
    slip_t = slip_side * sides * c
    hold = (int(x) - int(e)) / 6e10 if (e is not None and x is not None) else None
    dist = tr[16] if len(tr) > 16 else None
    return ((gross_after + slip_t) * tv, slip_t * tv, fee, net, c, side, reason, hold, e, dist)


def norm_ledger(tr: dict, study: str, default_instr: str | None) -> tuple:
    """Ledger-1-Trade -> (instrument, tv, gross_before_usd, slip_usd, fee_usd, net_usd, contracts, side, reason, hold, hour)."""
    ins = tr.get("instrument") or default_instr
    tv = TICK_VALUE.get(str(ins)) if ins in TICK_VALUE else None
    c = int(tr.get("qty") or 1)
    reason = str(tr.get("exitReason"))
    slip = float(tr.get("slippageUsd") or 0.0)
    if study in LIMIT_TARGET_LEDGERS and reason in TARGET_REASONS:
        slip = slip / 2.0                       # Ziel = Limit-Fill: nur die Einstiegsseite zahlt Slippage
    fee = float(tr.get("feesUsd") or 0.0)
    net = float(tr["netUsd"])
    gross_before = net + fee + slip
    et = tr.get("entryEt") or ""
    hour = int(et[11:13]) if len(et) >= 13 and et[11:13].isdigit() else None
    side = 1 if tr.get("side") == "Long" else (-1 if tr.get("side") == "Short" else 0)
    return ins, tv, gross_before, slip, fee, net, c, side, reason, tr.get("holdMin"), hour


def ledger_gross_consistent(tr: dict, tv: float | None) -> bool:
    """Pruefung: grossTicks x Tickwert x qty == grossUsd == netUsd + feesUsd (nur Ein-Instrument-Trades)."""
    if not tv or tr.get("grossTicks") is None:
        return True
    c = int(tr.get("qty") or 1)
    g_usd = float(tr["netUsd"]) + float(tr.get("feesUsd") or 0.0)
    return abs(float(tr["grossTicks"]) * tv * c - g_usd) <= 0.02 + 1e-6 * abs(g_usd)


# =========================================================================================== Klassifikation
def classify(s: dict, ev: dict | None = None) -> dict:
    """Regelbasierte Primaerklasse 1-6 (Klasse 7 wird nie automatisch vergeben, nur als Hypothese von Hand).
    s:  grossT (brutto vor Kosten, Ticks je Kontrakt) oder grossUsd (je Trade, wenn kein Tickwert), netUsd (je Trade),
        n, tGross, yearsPos, yearsTotal, instrument.
    ev: oosFailed, regimeFlip (Vorzeichenwechsel zwischen Bloecken/Jahren belegt), infoEvidence (Kontrollen
        geschlagen bzw. Mechanismus belegt), minTrades, tDay, floorT (untere plausible Kosten in Ticks).
    Regeln (erste passende gilt):
      brutto <= 0                                   -> 1
      brutto > 0, netto > 0, Regimewechsel/OOS-Fehl  -> 3
      brutto > 0, netto > 0, sonst                   -> 5   (zu wenig Trades oder t zu klein)
      brutto > 0, netto <= 0, Regimewechsel          -> 3
      brutto > 0, netto <= 0, brutto < 1 Tick, Info  -> 6
      brutto > 0, netto <= 0, brutto >= Kostenboden  -> 4   (hypothetisch)
      brutto > 0, netto <= 0, Info belegt            -> 6
      sonst                                          -> 2"""
    ev = ev or {}
    tags: list[str] = []
    g = s.get("grossT")
    unit = "Ticks"
    if g is None and s.get("grossUsd") is not None:
        g, unit = s.get("grossUsd"), "USD"
    net = s.get("netUsd")
    if g is None or net is None:
        return {"cls": None, "name": "unklar (keine Bruttodaten)", "tags": tags}
    n = s.get("n") or 0
    min_tr = ev.get("minTrades", 200)
    if n and n < min_tr:
        tags.append(f"Stichprobe klein ({n} < {min_tr})")
    yp, yt = s.get("yearsPos"), s.get("yearsTotal")
    if yt and yp is not None and 0 < yp < yt:
        tags.append(f"Vorzeichen wechselt ueber Jahre ({yp}/{yt} positiv)")
    if ev.get("oosFailed"):
        tags.append("Bestaetigung/OOS gescheitert")
    t_g = s.get("tGross")
    info = bool(ev.get("infoEvidence")) or (t_g is not None and t_g >= 2.0)
    floor = ev.get("floorT")
    if floor is None:
        floor = FLOOR_TICKS.get(str(s.get("instrument")), FLOOR_TICKS["MNQ"])
    regime = bool(ev.get("regimeFlip"))
    if g <= 0:
        if t_g is not None and t_g <= -2.0:
            tags.append("Gegenrichtung brutto signifikant positiv (nicht getestet)")
        cls = 1
    elif net > 0:
        cls = 3 if (regime or ev.get("oosFailed")) else 5
    elif regime:
        cls = 3
    elif unit == "Ticks" and g < 1.0 and info:
        cls = 6
    elif unit == "Ticks" and g >= floor:
        cls = 4
    elif info:
        cls = 6
    else:
        cls = 2
    return {"cls": cls, "name": CLASS_NAMES[cls], "tags": tags}


def classify_variant(summary: dict, ev: dict | None = None) -> dict:
    """Bruecke von TradeAgg.summary() auf classify()."""
    return classify({"grossT": summary.get("grossT"), "grossUsd": summary.get("grossUsdPerTrade"),
                     "netUsd": summary.get("netUsdPerTrade"), "n": summary.get("n"), "tGross": summary.get("tGross"),
                     "yearsPos": summary.get("yearsPos"), "yearsTotal": summary.get("yearsTotal"),
                     "instrument": summary.get("instrument")}, ev)


# =========================================================================================== Ledger-Lauf
def iter_ledgers(state: str = STATE):
    d = os.path.join(state, "ledger")
    for fn in sorted(os.listdir(d)):
        if fn.endswith(".json") and not fn.startswith("_"):
            yield fn, os.path.join(d, fn)


def run_ledgers(state: str = STATE) -> dict:
    out = {}
    for fn, path in iter_ledgers(state):
        with open(path, encoding="utf-8") as f:
            doc = json.load(f)
        meta = doc.get("meta") or {}
        study = meta.get("study") or fn.split("__")[0]
        default_instr = meta.get("instrument") if meta.get("instrument") in TICK_VALUE else None
        aggs: dict[str, TradeAgg] = {}
        bad_gross = 0
        net_s2: dict[str, float] = defaultdict(float)
        for tr in doc.get("trades") or []:
            ins, tv, g, sl, fe, ne, c, side, reason, hold, hour = norm_ledger(tr, study, default_instr)
            if not ledger_gross_consistent(tr, tv):
                bad_gross += 1
            key = str(ins) if ins else "?"
            a = aggs.get(key) or aggs.setdefault(key, TradeAgg(key))
            a.add(tr["day"], g, sl, fe, ne, tv, c, side, reason, hold, hour)
            if tr.get("netS2Usd") is not None:
                net_s2[key] += float(tr["netS2Usd"])     # gespeicherte Sensitivitaet: 2 Ticks Slippage je Seite
        curve = ((doc.get("curve") or {}).get("equity")) or []
        base_days = len(curve) or None
        res = {"study": study, "variant": meta.get("variant"), "block": meta.get("block"),
               "verdict": meta.get("verdict"), "feePerSide": meta.get("feePerSide"),
               "execution": meta.get("execution"), "source": f"<STATE>/ledger/{fn}",
               "ledgerGrossMismatches": bad_gross, "targetSlipHalved": study in LIMIT_TARGET_LEDGERS,
               "byInstrument": {k: dict(a.summary(base_days), netS2Usd=round(net_s2[k], 2) if k in net_s2 else None)
                                for k, a in aggs.items()}}
        if len(aggs) > 1:
            tot = sum(a.net_usd for a in aggs.values())
            days: dict[str, float] = defaultdict(float)
            for a in aggs.values():
                for dk, v in a.days.items():
                    days[dk] += v
            dn = list(days.values())
            m, sd, t = mean_sd_t(sum(dn), sum(x * x for x in dn), len(dn))
            res["pooled"] = {"n": sum(a.n for a in aggs.values()), "netUsd": round(tot, 2),
                             "dayMeanUsd": None if m is None else round(m, 3), "dayT": None if t is None else round(t, 3),
                             "netWithoutBest5": round(remove_best_days(days, 5), 2),
                             "netWithoutBest10": round(remove_best_days(days, 10), 2)}
        out[fn[:-5]] = res
        del doc, aggs
        gc.collect()
    return out


# =========================================================================================== Walk-Forward-Berichte
WF_REPORTS = {"S16": "study16/study16_report_DEV.json", "S17": "study17/study17_report_DEV.json",
              "S18": "study18/study18_report_DEV.json", "S19": "study19/study19_report_DEV.json",
              "S20": "study20/study20_report_DEV.json", "S21": "study21/study21_report_DEV.nolog.json",
              "S22": "study22/study22_report_DEV.json", "S23": "study23/study23_report.json",
              "S24": "study24/study24_report.json", "S25": "study25/study25_report.json"}


def _median(xs: list[float]) -> float | None:
    xs = sorted(xs)
    if not xs:
        return None
    m = len(xs) // 2
    return xs[m] if len(xs) % 2 else (xs[m - 1] + xs[m]) / 2.0


def run_wf_reports(state: str = STATE) -> dict:
    """Selektions-Check der Walk-Forward-Studien 16-25 aus ihren Berichten (nur lesend): je Fold PF/t im Training
    (gewaehlte Regel) gegen PF im folgenden OOS-Jahr; dazu die OOS-Summen."""
    out, tr_pf, oos_pf = {}, [], []
    for k, rel in WF_REPORTS.items():
        p = os.path.join(state, rel)
        if not os.path.exists(p):
            continue
        with open(p, encoding="utf-8") as f:
            o = json.load(f)
        folds = []
        for x in o.get("folds") or []:
            if not isinstance(x, dict):
                continue
            ts = x.get("trainStats") if isinstance(x.get("trainStats"), dict) else (
                x.get("train") if isinstance(x.get("train"), dict) else {})
            oo = x.get("oos") if isinstance(x.get("oos"), dict) else {}
            row = {"trainPf": ts.get("pf"), "trainT": ts.get("t"), "trainTrades": ts.get("trades"),
                   "oosPf": oo.get("pf", oo.get("pfS1")), "oosTrades": oo.get("trades"),
                   "oosNet": oo.get("net", oo.get("netS1G", oo.get("netS1")))}
            folds.append(row)
            if row["trainPf"] is not None and row["oosPf"] is not None:
                tr_pf.append(float(row["trainPf"]))
                oos_pf.append(float(row["oosPf"]))
        oos = o.get("oos") or {}
        out[k] = {"source": f"<STATE>/{rel}", "rulesPerFold": o.get("rulesPerFold"), "folds": folds,
                  "oos": {kk: oos.get(kk) for kk in ("trades", "netS1G", "netS1", "pfS1G", "pfS1", "pBoot",
                                                    "pRandomRule", "pRandomDir") if kk in oos}}
        del o
    return {"studies": out, "pairedFolds": len(oos_pf), "trainPfMedian": _median(tr_pf),
            "oosPfMedian": _median(oos_pf), "oosPfAbove1": sum(1 for x in oos_pf if x > 1.0)}


# =========================================================================================== Pickle-Laeufe
def _ex_variants_m0(top: str):
    def f(o):
        for v, d in (o.get(top) or {}).items():
            if isinstance(d, dict):
                yield v, d.get("M0") or [], "MNQ"
    return f


def _ex_p1(o):
    for v, d in (o.get("variants") or {}).items():
        yield v, (d or {}).get("M0") or [], "MNQ"


def _ex_s2(o):
    yield from _ex_variants_m0("g05")(o)
    g8 = o.get("g08")
    if isinstance(g8, dict):
        yield "G08", g8.get("M0") or [], "MNQ"


def _ex_hyp(slot: str):
    def f(o):
        for v, d in (o.get("hyp") or {}).items():
            yield v, (d or {}).get(slot) or [], "MNQ"
    return f


def _ex_grid(o):
    for v, trs in (o.get("S1") or {}).items():
        yield v, trs or [], "MNQ"


def _ex_trades_dict(o):
    for v, trs in (o.get("trades") or {}).items():
        yield v, trs or [], "MNQ"


def _ex_instr_trades(o):
    for ins, d in (o.get("instr") or {}).items():
        name = "MES" if ins == "ES" else ins
        yield name, (d or {}).get("trades") or [], name


# Studie-38/39: eigene Zeilenformate (Ereignis-Bibliothek, Nachrichten-Schock). Slippage je Seite aus dem Studien-Code.
def _rows_s38(o, slip_side: int):
    for ins, d in (o.get("instr") or {}).items():
        if not isinstance(d, dict) or not d.get("ok"):
            continue
        name = "MES" if ins == "ES" else ins
        tv, fee = float(d["tv"]), float(d["fee"])
        for (evn, hz), rows in (d.get("trades") or {}).items():
            for r in rows:
                _, dd, te, tx, pe, px = (int(x) for x in r[:6])
                g = dd * (px - pe)
                for mode, sg in (("CONT", 1), ("REV", -1)):
                    gt = sg * g
                    yield f"{evn}|{hz}|{mode}", name, tv, (gt * tv, 2 * slip_side * tv, 2 * fee,
                                                          (gt - 2 * slip_side) * tv - 2 * fee, 1, sg * dd, "time",
                                                          (tx - te) / 6e10, te, None)


def _rows_s39(o, slip_side: int):
    for ins, d in (o.get("instr") or {}).items():
        if not isinstance(d, dict) or not d.get("ok") or not d.get("event"):
            continue
        name = "MES" if ins == "ES" else ins
        tv, fee, dd = float(d["tv"]), float(d["fee"]), int(d["d"])
        subs = ("ALL", "CONF") if d.get("conf") else ("ALL",)
        for hz, tr in (d.get("trades") or {}).items():
            te, tx, pe, px = (int(x) for x in tr[:4])
            g = dd * (px - pe)
            for sub in subs:
                for mode, sg in (("CONT", 1), ("REV", -1)):
                    gt = sg * g
                    yield f"{sub}|{hz}|{mode}", name, tv, (gt * tv, 2 * slip_side * tv, 2 * fee,
                                                          (gt - 2 * slip_side) * tv - 2 * fee, 1, sg * dd, "time",
                                                          (tx - te) / 6e10, te, None)


# dir, Format, Extraktor, Slippage je Marktseite (Primaerstufe), Gebuehr je Seite (S1 0,39; ab S34 0,50),
# Varianten mit Limit-Einstieg (ohne Einstiegs-Slippage; study4.run_limit).
PICKLE_JOBS: dict[str, dict] = {
    "P1": {"dir": "pulse_v1/days", "fmt": "s5", "ex": _ex_p1, "slip": 1, "fee": 0.39, "block": "DEV",
           "excludeFrom": "pulse_v1/p1_report_2021-01-01_2024-06-30.json"},   # 16 PARTIAL-Tage wie im P1-Bericht
    "S2": {"dir": "study2/days", "fmt": "s5", "ex": _ex_s2, "slip": 1, "fee": 0.39, "block": "DEV"},
    "S3": {"dir": "study3/days", "fmt": "s5", "ex": _ex_variants_m0("s3"), "slip": 1, "fee": 0.39, "block": "DEV"},
    "S4": {"dir": "study4/days", "fmt": "s5", "ex": _ex_variants_m0("s4"), "slip": 1, "fee": 0.39, "block": "DEV",
           "limitEntry": {"G06/LIM", "G06/PLC"}},
    "S12": {"dir": "study12/days", "fmt": "fx", "ex": _ex_hyp("S1"), "slip": 1, "fee": 0.39, "block": "DEV"},
    "S14": {"dir": "study14/days", "fmt": "fx", "ex": _ex_grid, "slip": 1, "fee": 0.39, "block": "DEV", "grid": True},
    "S15": {"dir": "study15/days", "fmt": "fx", "ex": _ex_grid, "slip": 1, "fee": 0.39, "block": "DEV", "grid": True},
    "S26": {"dir": "study26/days", "fmt": "fx", "ex": _ex_grid, "slip": 1, "fee": 0.39, "block": "DEV", "grid": True},
    "S27": {"dir": "study27/days", "fmt": "fx", "ex": _ex_grid, "slip": 1, "fee": 0.39, "block": "DEV", "grid": True},
    "S29": {"dir": "study29/days", "fmt": "fx", "ex": _ex_hyp("S1"), "slip": 1, "fee": 0.39, "block": "Y2019+Y2020"},
    "S34": {"dir": "study34/dev", "fmt": "fx", "ex": _ex_trades_dict, "slip": 1, "fee": 0.5, "block": "DEV"},
    "S37": {"dir": "study37/dev", "fmt": "fx", "ex": _ex_instr_trades, "slip": 1, "fee": 0.5, "block": "DEV"},
    "S38": {"dir": "study38/dev", "fmt": "rows", "rows": _rows_s38, "slip": 1, "block": "DEV"},
    "S39": {"dir": "study39/dev", "fmt": "rows", "rows": _rows_s39, "slip": 2, "block": "DEV"},
}


def _low_priority() -> None:
    """Rechner wird geteilt: Prozess auf 'unter normal' setzen (nur Windows, sonst nichts)."""
    try:
        import ctypes
        ctypes.windll.kernel32.SetPriorityClass(ctypes.windll.kernel32.GetCurrentProcess(), 0x00004000)
    except Exception:
        pass


def _free_ram_gb() -> float | None:
    try:
        import ctypes

        class MS(ctypes.Structure):
            _fields_ = [("dwLength", ctypes.c_ulong), ("dwMemoryLoad", ctypes.c_ulong),
                        ("ullTotalPhys", ctypes.c_ulonglong), ("ullAvailPhys", ctypes.c_ulonglong),
                        ("ullTotalPageFile", ctypes.c_ulonglong), ("ullAvailPageFile", ctypes.c_ulonglong),
                        ("ullTotalVirtual", ctypes.c_ulonglong), ("ullAvailVirtual", ctypes.c_ulonglong),
                        ("ullAvailExtendedVirtual", ctypes.c_ulonglong)]
        m = MS()
        m.dwLength = ctypes.sizeof(MS)
        ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(m))
        return m.ullAvailPhys / 1e9
    except Exception:
        return None


def _wait_ram(min_gb: float = 3.0, max_wait_s: int = 600) -> None:
    t0 = time.time()
    while True:
        f = _free_ram_gb()
        if f is None or f >= min_gb or time.time() - t0 > max_wait_s:
            return
        time.sleep(10)


def excluded_days(state: str, rel: str | None) -> set:
    """Tage, die der Originalbericht ausschliesst (z. B. P1: PARTIAL-Tage mit Datenluecken)."""
    if not rel:
        return set()
    with open(os.path.join(state, rel), encoding="utf-8") as f:
        rep = json.load(f)
    return {str(x.get("day")) for x in rep.get("excludedDays") or [] if isinstance(x, dict)}


def run_pickle_study(key: str, state: str = STATE, max_days: int | None = None) -> dict:
    job = PICKLE_JOBS[key]
    d = os.path.join(state, job["dir"])
    files = sorted(f for f in os.listdir(d) if f.endswith(".pkl"))
    excluded = excluded_days(state, job.get("excludeFrom"))
    files = [f for f in files if f[:10] not in excluded]
    if max_days:
        files = files[:max_days]
    if ENGINE_DIR not in sys.path:
        sys.path.append(ENGINE_DIR)          # nur fuer eventuelle Klassen in den Pickles; nichts wird ausgefuehrt
    aggs: dict[str, TradeAgg] = {}
    base_days = 0
    for i, fn in enumerate(files):
        if i % 50 == 0:
            _wait_ram()
        day = fn[:10]
        with open(os.path.join(d, fn), "rb") as f:
            o = pickle.load(f)
        if isinstance(o, dict) and o.get("warmup"):
            del o
            continue
        base_days += 1
        off = _et_offset_s(day)
        if job["fmt"] == "rows":
            for var, ins, tv, row in job["rows"](o, job["slip"]):
                k = f"{ins}|{var}"
                a = aggs.get(k) or aggs.setdefault(k, TradeAgg(ins))
                g, sl, fe, ne, c, side, reason, hold, e, dist = row
                a.add(day, g, sl, fe, ne, tv, c, side, reason, hold, _hour(e, off), dist)
        else:
            norm = norm_s5 if job["fmt"] == "s5" else norm_fastexec
            for var, trs, ins in job["ex"](o):
                if not trs:
                    if job.get("grid") and var not in aggs:
                        aggs[var] = TradeAgg(ins)
                    continue
                tv = TICK_VALUE[ins]
                lim = var in job.get("limitEntry", ())
                a = aggs.get(var) or aggs.setdefault(var, TradeAgg(ins))
                for tr in trs:
                    g, sl, fe, ne, c, side, reason, hold, e, dist = norm(tr, tv, job["slip"], job.get("fee"), lim)
                    a.add(day, g, sl, fe, ne, tv, c, side, reason, hold, _hour(e, off), dist)
        del o
        if i % 25 == 0:
            gc.collect()
    res = {"study": key, "block": job["block"], "source": f"<STATE>/{job['dir']}/*.pkl", "files": len(files),
           "excludedDays": sorted(excluded),
           "baseDays": base_days, "variants": {k: a.summary(base_days) for k, a in sorted(aggs.items())}}
    del aggs
    gc.collect()
    return res


# =========================================================================================== Sensitivitaeten (gespeichert)
# Die Pickles von P1 und S2-S4 enthalten je Variante dieselben Signale unter mehreren Ausfuehrungsstufen
# (P1: M0 = 1 Tick/100 ms, S2/S3/S5 Ticks, L50/L250/L500 ms; S2-S4: M0 = 1 Tick/250 ms, S2/S3/S5, L100/L500).
SENS_JOBS = {"P1": ("pulse_v1/days", "variants"), "S2": ("study2/days", "g05"), "S3": ("study3/days", "s3"),
             "S4": ("study4/days", "s4")}
SENS_SKIP = {"CTRL", "REACH", "BE30D", "_fills"}


def run_sensitivity(key: str, state: str = STATE) -> dict:
    """Netto und Brutto (nach Slippage, Ticks je Kontrakt) je Variante und Ausfuehrungsstufe, Tag fuer Tag gestreamt."""
    sub, top = SENS_JOBS[key]
    d = os.path.join(state, sub)
    job = PICKLE_JOBS[key]
    excluded = excluded_days(state, job.get("excludeFrom"))
    agg: dict[str, dict[str, list]] = defaultdict(lambda: defaultdict(lambda: [0, 0.0, 0.0, 0]))
    for i, fn in enumerate(sorted(f for f in os.listdir(d) if f.endswith(".pkl"))):
        if fn[:10] in excluded:
            continue
        with open(os.path.join(d, fn), "rb") as f:
            o = pickle.load(f)
        if isinstance(o, dict) and not o.get("warmup"):
            for v, cfgs in (o.get(top) or {}).items():
                if not isinstance(cfgs, dict):
                    continue
                for cfg, trs in cfgs.items():
                    if cfg in SENS_SKIP or not isinstance(trs, list):
                        continue
                    r = agg[v][cfg]
                    for tr in trs:
                        r[0] += 1
                        r[1] += float(tr[8])
                        r[2] += float(tr[9])
                        r[3] += int(tr[4] or 1)
        del o
        if i % 25 == 0:
            gc.collect()
    out = {}
    for v, cfgs in sorted(agg.items()):
        out[v] = {cfg: {"n": r[0], "netUsd": round(r[1], 2), "netUsdPerTrade": round(r[1] / r[0], 3) if r[0] else None,
                        "grossAfterSlipT": round(r[2] / r[3], 3) if r[3] else None}
                  for cfg, r in sorted(cfgs.items())}
    return {"study": key, "source": f"<STATE>/{sub}/*.pkl", "excludedDays": len(excluded), "variants": out}


# =========================================================================================== Gitter-Kennzahlen
def grid_stats(variants: dict, min_trades: int = 30) -> dict:
    """Anteil der Varianten, die schon brutto (vor Kosten) <= 0 liegen; Verteilung von brutto/Kosten."""
    rows = [v for v in variants.values() if v.get("n", 0) >= min_trades and v.get("grossT") is not None]
    if not rows:
        return {"variants": len(variants), "evaluable": 0}
    gs = sorted(v["grossT"] for v in rows)
    q = lambda p: gs[min(len(gs) - 1, max(0, int(round(p * (len(gs) - 1)))))]
    return {"variants": len(variants), "evaluable": len(rows), "minTrades": min_trades,
            "grossLE0": sum(1 for g in gs if g <= 0), "shareGrossLE0": round(sum(1 for g in gs if g <= 0) / len(gs), 4),
            "netGT0": sum(1 for v in rows if v["netUsd"] > 0),
            "grossGEcost": sum(1 for v in rows if v.get("costT") is not None and v["grossT"] >= v["costT"]),
            "grossQ10": round(q(0.10), 3), "grossMedian": round(q(0.5), 3), "grossQ90": round(q(0.9), 3),
            "grossMax": round(gs[-1], 3), "costMedian": round(sorted(v["costT"] for v in rows)[len(rows) // 2], 3)}


def grid_family(study: str, key: str) -> str:
    """Familie eines Gitter-Schluessels (wie im Register: S14 ABS/HVN/..., S15 ZABS/BUBA/..., S26/S27 Filter|Typ)."""
    p = key.split("|")
    if study == "S14":
        return p[0]
    if study == "S15":
        if p[0] == "ABSF":
            return "ABSF"
        fam = re.sub(r"[0-9.]+$", "", p[2]) if len(p) > 2 else p[0]
        return "ZABS" if fam in ("ABS", "ABSR") else fam
    return "|".join(p[1:3]) if len(p) > 2 else p[0]


def grid_breakdown(study: str, variants: dict) -> dict:
    """Je Familie und je Ausstieg (letztes Schluesselfeld, z. B. R2/T15/T60) die Gitter-Kennzahlen."""
    fams: dict[str, dict] = defaultdict(dict)
    exits: dict[str, dict] = defaultdict(dict)
    for k, v in variants.items():
        fams[grid_family(study, k)][k] = v
        exits[k.split("|")[-1]][k] = v
    return {"family": {f: dict(grid_stats(vs), abPersistence=ab_persistence(vs)) for f, vs in sorted(fams.items())},
            "exit": {e: grid_stats(vs) for e, vs in sorted(exits.items())}}


def mirror_pair_stats(variants: dict, min_trades: int = 30) -> dict:
    """S38/S39: CONT und REV sind spiegelbildlich (brutto REV = -brutto CONT), der Anteil brutto <= 0 ist dort per
    Konstruktion 50 %. Aussagekraeftig ist je Paar die bessere Richtung: |brutto| gegen die Kosten."""
    pairs: dict[str, list] = {}
    for k, v in variants.items():
        if v.get("n", 0) < min_trades or v.get("grossT") is None:
            continue
        base = k.rsplit("|", 1)[0]
        pairs.setdefault(base, []).append(v)
    rows = [(abs(vs[0]["grossT"]), vs[0]["costT"], abs(vs[0].get("tGross") or 0.0)) for vs in pairs.values()]
    if not rows:
        return {"pairs": 0}
    ag = sorted(r[0] for r in rows)
    return {"pairs": len(rows), "absGrossMedian": round(ag[len(ag) // 2], 3), "absGrossMax": round(ag[-1], 3),
            "absGrossGEcost": sum(1 for r in rows if r[0] >= r[1]), "absT_GE2": sum(1 for r in rows if r[2] >= 2.0)}


# Zeilen der Master-Tabelle, die aus Einzel-Trades neu berechnet werden: (Studie, Familie, Quelle, Schluessel,
# Auswahl der Varianten, Instrument). Quelle "pk" = Tages-Pickles, "led" = Ledger. Auswahl None = alle Varianten.
def _fam(study: str, fam: str):
    return lambda k: grid_family(study, k) == fam


FAMILY_ROWS = [
    ("P1", "PULSE (RETEST/ABSORB/IMPULSE/SWEEP/FLOW)", "pk", "P1", None, None),
    ("S2", "G05 Overshoot-Umkehr (OVR/INV/ALL)", "pk", "S2", ["G05/OVR", "G05/INV", "G05/ALL"], None),
    ("S2", "G08 Regime", "pk", "S2", ["G08"], None),
    ("S3", "G11 Volumen-Extreme (HIGH/LOW)", "pk", "S3", ["G11/HIGH", "G11/LOW"], None),
    ("S3", "G20 Residuum (RES/RAW)", "pk", "S3", ["G20/RES", "G20/RAW"], None),
    ("S4", "G06 Bounce (LIM/PLC/MKT)", "pk", "S4", None, None),
    ("S5", "N03 Nacht-Drift (HI/LO)", "led", "STUDY5", ["N03/HI", "N03/LO"], "MNQ"),
    ("S5", "OF1/OFN Overnight-Flow (OI/RET)", "led", "STUDY5", ["OF1/OI", "OF1/RET", "OFN/OI", "OFN/RET"], "MNQ"),
    ("S6", "H01-H11", "led", "STUDY6", None, "MNQ"),
    ("S7", "K01-K09", "led", "STUDY7", None, "MNQ"),
    ("S7", "K02", "led", "STUDY7", ["K02"], "MNQ"),
    ("S8", "S01-S03(R) Sessions", "led", "STUDY8", None, "MNQ"),
    ("S9", "Q01-Q05", "led", "STUDY9", None, "MNQ"),
    ("S10", "M1 gelerntes Modell (OOS)", "led", "STUDY10", None, "MNQ"),
    ("S11", "C01/C03/C03R", "led", "STUDY11", ["C01", "C03", "C03R"], "MNQ"),
    ("S11", "C02 Intraday-Trend (Register-Lauf, Schluss 16:59)", "led", "STUDY11", ["C02"], "MNQ"),
    ("S11", "C02-F1559 (korrigiert, Schluss 15:59)", "led", "STUDY11", ["C02-F1559"], "MNQ"),
    ("C02X", "C02 auf 2019/2020", "led", "STUDY_C02X", None, "MNQ"),
    ("S12", "X01-X08 Mikro-Ereignisse", "pk", "S12", None, None),
    ("S12", "X01-X08 ohne X03", "pk", "S12", lambda k: k != "X03", None),
    ("S12", "X03", "pk", "S12", ["X03"], None),
    ("S14", "ABS Absorption", "pk", "S14", _fam("S14", "ABS"), None),
    ("S14", "HVN", "pk", "S14", _fam("S14", "HVN"), None),
    ("S14", "BUBM/BUBP Blasen", "pk", "S14", lambda k: grid_family("S14", k) in ("BUBM", "BUBP"), None),
    ("S14", "BRK Ausbruch", "pk", "S14", _fam("S14", "BRK"), None),
    ("S14", "LVL Level", "pk", "S14", _fam("S14", "LVL"), None),
    ("S15", "ZABS/ABSF Zonen-Absorption", "pk", "S15", lambda k: grid_family("S15", k) in ("ZABS", "ABSF"), None),
    ("S15", "BUBA/BUBI/ABUB Blasen", "pk", "S15", lambda k: grid_family("S15", k) in ("BUBA", "BUBI", "ABUB"), None),
    ("S15", "BRKB/BRKR Ausbruch", "pk", "S15", lambda k: grid_family("S15", k) in ("BRKB", "BRKR"), None),
    ("S26", "Trendtag-Konfluenz (32)", "pk", "S26", None, None),
    ("S27", "Trendtag-Konfluenz T50/T67 (24)", "pk", "S27", None, None),
    ("S29", "K02 auf 2019/2020", "pk", "S29", None, None),
    ("S34", "Failed-High (R1/R2/T5/T60)", "pk", "S34", None, None),
    ("S35", "Noise-Area-Momentum MNQ", "led", "STUDY35", None, "MNQ"),
    ("S35", "Noise-Area-Momentum MES", "led", "STUDY35", None, "MES"),
    ("S36", "Late-Day-Momentum MNQ", "led", "STUDY36", None, "MNQ"),
    ("S36", "Late-Day-Momentum MES", "led", "STUDY36", None, "MES"),
    ("S37", "ORB5 10R MNQ", "led", "STUDY37", None, "MNQ"),
    ("S37", "ORB5 10R MES", "led", "STUDY37", None, "MES"),
    ("S38", "Ereignis-Bibliothek MNQ (56)", "pk", "S38", lambda k: k.startswith("MNQ|"), None),
    ("S38", "Ereignis-Bibliothek MES (56)", "pk", "S38", lambda k: k.startswith("MES|"), None),
    ("S39", "News 08:30 MNQ (16)", "pk", "S39", lambda k: k.startswith("MNQ|"), None),
    ("S39", "News 08:30 MES (16)", "pk", "S39", lambda k: k.startswith("MES|"), None),
    ("S40", "Kontextmodell WF MNQ (3)", "led", "STUDY40", None, "MNQ"),
    ("S40", "Kontextmodell WF MES (3)", "led", "STUDY40", None, "MES"),
    ("S41", "NQ/ES-Spread (3, je Paar)", "led", "STUDY41", None, "MNQ+MES"),
]


def pool_rows(rows: list[dict]) -> dict:
    """Handelsgewichtete Zusammenfassung mehrerer Varianten (je Trade und Kontrakt)."""
    rows = [r for r in rows if r.get("n")]
    if not rows:
        return {"variants": 0, "n": 0}
    n = sum(r["n"] for r in rows)
    tick_rows = [r for r in rows if r.get("grossT") is not None]
    nt = sum(r["n"] for r in tick_rows)
    out = {"variants": len(rows), "n": n, "netUsd": round(sum(r["netUsd"] for r in rows), 2),
           "netUsdPerTrade": round(sum(r["netUsd"] for r in rows) / n, 3),
           "grossUsdPerTrade": round(sum(r["grossUsdPerTrade"] * r["n"] for r in rows) / n, 3),
           "tradesPerBaseDayMedian": _median([r["tradesPerBaseDay"] for r in rows if r.get("tradesPerBaseDay") is not None]),
           "yearsPosMin": min(r["yearsPos"] for r in rows), "yearsPosMax": max(r["yearsPos"] for r in rows),
           "yearsTotal": max(r["yearsTotal"] for r in rows),
           "variantsGrossLE0": sum(1 for r in tick_rows if r["grossT"] <= 0),
           "variantsNetGT0": sum(1 for r in rows if r["netUsd"] > 0),
           "tGrossMax": max((r["tGross"] for r in rows if r.get("tGross") is not None), default=None),
           "tGrossMin": min((r["tGross"] for r in rows if r.get("tGross") is not None), default=None)}
    if nt:
        out.update({"grossT": round(sum(r["grossT"] * r["n"] for r in tick_rows) / nt, 3),
                    "costT": round(sum(r["costT"] * r["n"] for r in tick_rows) / nt, 3),
                    "grossTMin": round(min(r["grossT"] for r in tick_rows), 3),
                    "grossTMax": round(max(r["grossT"] for r in tick_rows), 3)})
    r_rows = [r for r in rows if r.get("costR") is not None]
    if r_rows:
        nr = sum(r["n"] for r in r_rows)
        out.update({"grossRPooled": round(sum(r["grossR"] * r["n"] for r in r_rows) / nr, 4),
                    "costRPooled": round(sum(r["costR"] * r["n"] for r in r_rows) / nr, 4)})
    if len(rows) == 1:
        r = rows[0]
        out.update({k: r.get(k) for k in ("tGross", "dayT", "netWithoutBest5", "netWithoutBest10", "years",
                                           "halvesPos", "halvesTotal", "grossR", "costR", "breakEvenCostT")})
    return out


def family_rows(pk: dict, led: dict) -> list[dict]:
    out = []
    for study, fam, src, key, sel, ins in FAMILY_ROWS:
        rows = []
        if src == "pk" and key in pk:
            for vk, s in pk[key]["variants"].items():
                if sel is None or (callable(sel) and sel(vk)) or (isinstance(sel, list) and vk in sel):
                    rows.append(s)
            source = f"pickles_{key}.json"
        elif src == "led" and led:
            for r in led.values():
                if r["study"] != key or (isinstance(sel, list) and r["variant"] not in sel):
                    continue
                s = r["byInstrument"].get(ins)
                if s:
                    rows.append(s)
            source = "ledgers.json"
        else:
            continue
        out.append(dict(pool_rows(rows), study=study, family=fam, source=source, instrument=ins))
    return out


def _ranks(xs: list[float]) -> list[float]:
    order = sorted(range(len(xs)), key=lambda i: xs[i])
    r = [0.0] * len(xs)
    i = 0
    while i < len(order):
        j = i
        while j + 1 < len(order) and xs[order[j + 1]] == xs[order[i]]:
            j += 1
        for k in range(i, j + 1):
            r[order[k]] = (i + j) / 2.0 + 1.0
        i = j + 1
    return r


def spearman(a: list[float], b: list[float]) -> float | None:
    if len(a) < 3 or len(a) != len(b):
        return None
    ra, rb = _ranks(a), _ranks(b)
    ma, mb = sum(ra) / len(ra), sum(rb) / len(rb)
    num = sum((x - ma) * (y - mb) for x, y in zip(ra, rb))
    den = math.sqrt(sum((x - ma) ** 2 for x in ra) * sum((y - mb) ** 2 for y in rb))
    return None if den == 0 else num / den


def ab_persistence(variants: dict, a_years=("2021", "2022"), b_years=("2023", "2024"), min_trades: int = 30,
                   top: int = 10) -> dict:
    """Selektions-Check ueber ein Gitter: Netto je Trade in DEV-A (2021-22) gegen DEV-B (2023-24H1).
    Rueckgabe: Rangkorrelation, Ergebnis der Top-k aus A in B, Anteil 'A positiv -> B positiv' gegen B-Grundrate."""
    rows = []
    for k, v in variants.items():
        yn, yv = v.get("yearsN") or {}, v.get("years") or {}
        na, nb = sum(yn.get(y, 0) for y in a_years), sum(yn.get(y, 0) for y in b_years)
        if na < min_trades or nb < min_trades:
            continue
        rows.append((k, sum(yv.get(y, 0.0) for y in a_years), na, sum(yv.get(y, 0.0) for y in b_years), nb))
    if len(rows) < 3:
        return {"configs": len(rows)}
    pa = [r[1] / r[2] for r in rows]
    pb = [r[3] / r[4] for r in rows]
    best = sorted(rows, key=lambda r: r[1], reverse=True)[:top]
    pos_a = [r for r in rows if r[1] > 0]
    return {"configs": len(rows), "minTradesPerHalf": min_trades, "spearmanNetPerTradeAB": round(spearman(pa, pb), 3),
            "topKbyA": top, "topK_A_netUsd": round(sum(r[1] for r in best), 2), "topK_B_netUsd": round(sum(r[3] for r in best), 2),
            "topK_B_positive": sum(1 for r in best if r[3] > 0),
            "A_positive": len(pos_a), "A_pos_then_B_pos": sum(1 for r in pos_a if r[3] > 0),
            "B_positive_baseRate": round(sum(1 for r in rows if r[3] > 0) / len(rows), 3)}


# =========================================================================================== CLI
def _write(name: str, obj, out: str = OUT) -> str:
    os.makedirs(out, exist_ok=True)
    p = os.path.join(out, name)
    tmp = p + ".tmp"
    with open(tmp, "w", encoding="utf-8") as f:
        json.dump(obj, f, ensure_ascii=False, indent=1, allow_nan=False, default=str)
    os.replace(tmp, p)
    return p


def _read(name: str, out: str = OUT):
    p = os.path.join(out, name)
    if not os.path.exists(p):
        return None
    with open(p, encoding="utf-8") as f:
        return json.load(f)


def summarize(out: str = OUT) -> dict:
    reg = _read("register.json", out)
    led = _read("ledgers.json", out)
    wfr = _read("wf_reports.json", out)
    sens = {k: _read(f"sens_{k}.json", out) for k in SENS_JOBS}
    pk = {}
    for k in PICKLE_JOBS:
        r = _read(f"pickles_{k}.json", out)
        if r is not None:
            pk[k] = r
    grids = {k: grid_stats(v["variants"]) for k, v in pk.items()}
    for k, v in pk.items():
        if PICKLE_JOBS[k].get("grid") or k in ("S38", "S39", "P1"):
            grids[k]["abPersistence"] = ab_persistence(v["variants"])
        if PICKLE_JOBS[k].get("grid"):
            grids[k]["breakdown"] = grid_breakdown(k, v["variants"])
        if k in ("S38", "S39"):
            grids[k]["mirrorPairs"] = mirror_pair_stats(v["variants"])
    fam_rows = family_rows(pk, led)
    classes = {}
    for k, v in pk.items():
        for vk, s in v["variants"].items():
            if s.get("n"):
                classes[f"{k}|{vk}"] = classify_variant(s)
    for fn, r in (led or {}).items():
        for ins, s in r["byInstrument"].items():
            if s.get("n"):
                classes[f"{r['study']}|{r['variant']}|{ins}"] = classify_variant(s)
    allv = {}
    for k, v in pk.items():
        for vk, s in v["variants"].items():
            allv[f"{k}|{vk}"] = s
    keep = ("n", "instrument", "grossT", "tGross", "slipT", "feeT", "costT", "netT", "netUsd", "netUsdPerTrade",
            "breakEvenCostT", "tradesPerBaseDay", "dayT", "netWithoutBest5", "netWithoutBest10", "years", "yearsN",
            "yearsPos", "yearsTotal", "halvesPos", "halvesTotal", "grossR", "costR")
    for k, v in pk.items():
        if PICKLE_JOBS[k].get("grid"):          # Gitter kompakt; Details bleiben in pickles_<Studie>.json
            v["variants"] = {vk: {f: s.get(f) for f in keep} for vk, s in v["variants"].items()}
            v["detailFile"] = f"pickles_{k}.json"
    summary = {
        "version": VERSION, "generatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "note": "Diagnose aus vorhandenen Ausgaben; Break-even-Kosten sind hypothetische Sensitivitaet, kein Ergebnis.",
        "register": reg, "ledgers": led, "wfReports": wfr, "sensitivity": sens, "pickles": pk, "gridStats": grids,
        "gridStatsAllComputed": grid_stats(allv),
        "gridStatsAllComputedExclMirror": grid_stats({k: v for k, v in allv.items()
                                                      if not k.startswith(("S38|", "S39|"))}),
        "familyRows": fam_rows,
        "autoClassesRulesOnly": classes,
        "autoClassCounts": dict(Counter(str(c["cls"]) for c in classes.values())),
        "costModel": {"hurdleTicks": HURDLE_TICKS, "floorTicksHypothetical": FLOOR_TICKS, "tickValue": TICK_VALUE},
    }
    _write("summary.json", summary, out)
    return summary


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description="NEXUS §4 Warum verlieren wir? (nur lesende Diagnose)")
    ap.add_argument("cmd", choices=["register", "ledgers", "reports", "sensitivity", "pickles", "summarize", "all"])
    ap.add_argument("--study", nargs="*", default=None, help="Pickle-Studien (Standard: alle)")
    ap.add_argument("--max-days", type=int, default=None, help="nur fuer Probelaeufe")
    ap.add_argument("--out", default=OUT)
    a = ap.parse_args(argv)
    _low_priority()
    t0 = time.time()
    if a.cmd in ("register", "all"):
        r = run_register()
        print("register:", _write("register.json", r, a.out), json.dumps(r["definitions"]))
    if a.cmd in ("ledgers", "all"):
        r = run_ledgers()
        print("ledgers:", _write("ledgers.json", r, a.out), len(r), "Dateien")
    if a.cmd in ("reports", "all"):
        r = run_wf_reports()
        print("reports:", _write("wf_reports.json", r, a.out), r["pairedFolds"], "Folds",
              "Train-PF-Median", r["trainPfMedian"], "OOS-PF-Median", r["oosPfMedian"])
    if a.cmd in ("sensitivity", "all"):
        for k in SENS_JOBS:
            r = run_sensitivity(k)
            print(f"sensitivity {k}:", _write(f"sens_{k}.json", r, a.out), len(r["variants"]), "Varianten", flush=True)
    if a.cmd in ("pickles", "all"):
        for k in (a.study or list(PICKLE_JOBS)):
            t1 = time.time()
            r = run_pickle_study(k, max_days=a.max_days)
            name = f"pickles_{k}.json" if not a.max_days else f"probe_{k}.json"
            print(f"pickles {k}:", _write(name, r, a.out), len(r["variants"]), "Varianten",
                  f"{time.time() - t1:.0f}s", flush=True)
    if a.cmd in ("summarize", "all"):
        s = summarize(a.out)
        print("summary:", os.path.join(a.out, "summary.json"), "Teile:", [k for k in s if s[k]])
    print(f"fertig in {time.time() - t0:.0f}s")
    return 0


if __name__ == "__main__":
    sys.exit(main())
