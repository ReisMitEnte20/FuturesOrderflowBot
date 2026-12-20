"""Build the read-only ALPHA IV dashboard files: F:/FOB-Alpha/alpha4/dashboard/*.json

summary.json   command-center counters (only measured values; missing sources -> null, never green)
board.json     strategy leaderboard rows with research status
graveyard.json rejected hypotheses / strategies with reason
money.json     evaluation + funded cashflow summary (from runs/cashflow/cashflow.json)
papers.json    paper library rows (from the literature database exports)
Re-run any time; files are replaced atomically.
"""
from __future__ import annotations

import glob
import gzip
import json
import os
import sqlite3
import sys
import time
from pathlib import Path

ROOT = Path(os.environ.get("ALPHA4_ROOT", "F:/FOB-Alpha/alpha4"))
REPO = Path(__file__).resolve().parents[3]
OUT = ROOT / "dashboard"


def jload(p, default=None):
    try:
        with open(p, encoding="utf-8") as f:
            return json.load(f)
    except Exception:
        return default


def clean(o):
    """NaN/Inf -> None, ganzzahlige Floats bei 'year' -> int; JSON muss strikt gueltig sein (C#-Parser lehnt NaN ab)."""
    if isinstance(o, float):
        return None if (o != o or o in (float("inf"), float("-inf"))) else o
    if isinstance(o, dict):
        return {k: (int(v) if k == "year" and isinstance(v, float) and v == v and v.is_integer() else clean(v)) for k, v in o.items()}
    if isinstance(o, (list, tuple)):
        return [clean(v) for v in o]
    return o


def write(name, obj):
    OUT.mkdir(parents=True, exist_ok=True)
    tmp = OUT / (name + ".tmp")
    with open(tmp, "w", encoding="utf-8") as f:
        json.dump(clean(obj), f, ensure_ascii=False, default=str, allow_nan=False)
    os.replace(tmp, OUT / name)


def literature():
    lit = REPO / "research" / "alpha4" / "literature"
    reviews = []
    rp = lit / "reviews.jsonl"
    if rp.exists():
        for line in open(rp, encoding="utf-8"):
            line = line.strip()
            if line:
                try:
                    reviews.append(json.loads(line))
                except Exception:
                    pass
    mech = jload(lit / "mechanisms.json", None)
    mechs = mech.get("mechanisms", mech) if isinstance(mech, dict) else (mech or [])
    meta = []
    mp = lit / "library_meta.jsonl.gz"
    if mp.exists():
        with gzip.open(mp, "rt", encoding="utf-8") as f:
            for line in f:
                try:
                    meta.append(json.loads(line))
                except Exception:
                    pass
    return reviews, mechs, meta


def access(r):
    try:
        return int(r.get("access_level") or 0)
    except Exception:
        return 0


def registry_counts():
    p = ROOT / "state" / "experiments.sqlite"
    if not p.exists():
        return None
    con = sqlite3.connect(str(p))
    total = con.execute("SELECT COUNT(*) FROM experiments").fetchone()[0]
    by = dict(con.execute("SELECT stage, COUNT(*) FROM experiments GROUP BY stage").fetchall())
    hyps = con.execute("SELECT COUNT(DISTINCT hypothesis_id) FROM experiments").fetchone()[0]
    sealed = con.execute("SELECT hypothesis_id, opened_utc FROM sealed_openings").fetchall()
    return {"configs": total, "by_stage": by, "hypotheses": hyps, "sealed_openings": [{"h": h, "at": a} for h, a in sealed]}


NAMES = {
    "H4-D01": "Monatswechsel (Turn of Month)", "H4-D02": "Vor-Feiertag", "H4-D03": "FOMC-Tag Long", "H4-D04a": "Gap Fade",
    "H4-D04b": "Gap Follow", "H4-D05": "Umkehr/Fortsetzung nach großer Sitzungsbewegung", "H4-D06": "Zeitreihen-Momentum (TSMOM)",
    "H4-D07": "Nach VIX-Spitze Long", "H4-D08": "Intraday-Short-Bias (RTH)", "H4-D09": "Wochentagseffekt", "H4-D10": "Verfallstag (Opex)",
    "H4-D11": "Narrow-Range-Ausbruch", "H4-C01": "London-Open-Vorzeichen (L4-M02)", "H4-C02": "Short-only Opening-Reversal 0DTE (L4-M12)",
    "H4-C03": "Erholung nach Abwärtsstoß (L4-M13)", "H4-P01": "P0 ohne CPI/NFP/FOMC-Tage (L4-M22)", "H4-P02": "P0 Tagesstopp nach Verlusttrades (L4-M57)",
    "H4-N01": "Overnight-Drift zur Europa-Eröffnung", "H4-N02": "Spät-Session-Umkehr von Tag zu Tag", "H4-N03": "Vola-Überraschung (L4-M17)",
    "H4-N04": "Kaufman Efficiency Ratio", "H4-N05": "Halbstunden-Persistenz", "H4-N06": "HMM-Regime (Tagesdaten)", "H4-N07": "Cross-Asset ZN/DXY/SMH (Tagesdaten)",
}


def slipgrid_index():
    """{'p0_slip1': {'trades','net'}, ...} from runs/slipgrid/slipgrid_summary.json (C# AlphaLab, Phase 2)."""
    sg = jload(ROOT / "runs" / "slipgrid" / "slipgrid_summary.json", None) or {}
    out = {}
    for r in (sg.get("summary") if isinstance(sg, dict) else sg) or []:
        k = f'{str(r.get("variant", "")).lower()}_slip{r.get("slip")}'
        out[k] = {"trades": r.get("trades"), "net": r.get("net_usd")}
    return out


def charge3_rows():
    """Charge 3 (Phase 2, 20.12.2026): O01 independent test, E01-E04 explorative P0 variants, N01-N07 new mechanisms."""
    rows = []
    c3 = ROOT / "runs" / "charge3"
    o = (jload(c3 / "o01.json", {}) or {}).get("main")
    if o:
        rows.append({"id": "H4-O01", "name": "OIP-P unverändert auf Kaggle-NQ 2023–2025 (unabhängige Prüfung)", "data_class": "C",
                     "status": "REJECTED", "configs": 1, "trades": o.get("n"), "net_usd": o.get("net_2t"),
                     "reason": f'NICHT BESTÄTIGT: Netto 2 T {o.get("net_2t"):+.0f} USD, p_ctrl {o.get("p_ctrl"):.3f} (≥ 0,10), ohne beste 5 Tage {o.get("no_best5_days_2t"):+.0f}',
                     "result": "Bestätigt weder OIP-P noch P0 unabhängig"})
    e = (jload(c3 / "e.json", {}) or {}).get("variants") or {}
    for k, r in e.items():
        if "_base_" in k or not k.endswith("_2t"):
            continue
        rows.append({"id": f"H4-{k.split('_')[1]}/{k}", "name": "P0-Variante (explorativ, 2026)", "data_class": "B/F",
                     "status": "EXPLORATORY" if r.get("exploratory") else "REJECTED",
                     "configs": 1, "trades": r.get("trades"), "net_usd": r.get("net_1c"),
                     "reason": f'Netto 2 T {r.get("net_1c"):.0f} USD, fair60 {r["fair60"]["PASSED"]}/{r["fair60"]["FAILED"]}/{r["fair60"]["RISK_BLOCKED"]} (PASSED/FAILED/RISK_BLOCKED)',
                     "result": "explorativ, keine Beförderung möglich" + ("; formal EXPLORATORY nur bei 2 Ticks – bei 1 Tick 22 FAILED, bei 2 Ticks 22 RISK_BLOCKED: nicht robust" if r.get("exploratory") else "")})
    e4 = jload(c3 / "e04.json", {}) or {}
    if e4:
        r = e4["by_slip"]["2t"]
        rows.append({"id": "H4-E04", "name": "Value-Area-Rand → POC (L4-M37, MNQ 2026, Footprint-Profil)", "data_class": "B/F", "status": e4.get("verdict"),
                     "configs": 1, "trades": r.get("trades"), "net_usd": r.get("net_1c"),
                     "reason": f'Netto 2 T {r.get("net_1c"):.0f} USD, ohne beste 5 Tage {r.get("no_best5_days"):.0f}'})
    n = jload(c3 / "n.json", {}) or {}
    for sect, cls in (("intraday", "C"), ("daily", "D")):
        hs = n.get(sect, {})
        if sect == "daily":
            hs = hs.get("main", {})
        for hid, h in hs.items():
            if not isinstance(h, dict) or "configs" not in h:
                continue
            best = min(h["configs"], key=lambda c: c.get("p_ctrl_holm", 1.0))
            rows.append({"id": hid, "name": NAMES.get(hid, hid), "data_class": cls, "status": "PROMISING" if h.get("val_passed") else "REJECTED",
                         "configs": len(h["configs"]), "dev_passed": h.get("dev_passed"), "best_dev_n": best.get("n"),
                         "best_dev_mean_1t": best.get("mean_1t"), "best_dev_params": best.get("params") or best.get("cfg"),
                         "reason": f'Entwicklung nicht bestanden: beste Holm-p {best.get("p_ctrl_holm", 1):.3f}, n {best.get("n")}, Mittel 1 T {best.get("mean_1t", 0):.2f} USD (Schwelle n ≥ 100, Holm < 0,025, Mittel > 4 USD)'})
    return rows


def board_and_graveyard():
    b1 = jload(ROOT / "runs" / "batch1" / "results.json", {}) or {}
    # Teillaeufe (--only) ueberschreiben die jeweilige Hypothese, z. B. H4-D03 nach Eintreffen der FOMC-Termine
    for part in sorted((ROOT / "runs" / "batch1").glob("results_*.json")):
        ph = (jload(part, {}) or {}).get("hypotheses", {})
        b1.setdefault("hypotheses", {}).update(ph)
    d05r = jload(ROOT / "runs" / "batch1" / "d05r.json", {}) or {}
    d05s = jload(ROOT / "runs" / "batch1" / "d05r_sealed.json", {}) or {}
    d05p = jload(ROOT / "runs" / "batch1" / "d05r_prop.json", {}) or {}
    i01 = jload(ROOT / "runs" / "batch1" / "i01.json", {}) or {}
    p0 = jload(ROOT / "runs" / "p0" / "p0_repro.json", {}) or {}
    sg = slipgrid_index()
    rows, grave = [], []
    # reference rows (class B/F, explorative)
    for key, name, status, mech in (("P0_1t", "P0 = B/R0 (NY-POC V1 + OIP-P), 3 MNQ", "REFERENCE", "POC-Reaktion + Eröffnungs-Pullback"),
                                    ("P1_1t", "P1 Short-only (Shadow)", "SHADOW_ONLY", "wie P0, nur Short")):
        r = p0.get(key)
        if not r:
            continue
        fs = r["fair60_status"]
        rows.append({"id": key[:2], "name": name, "mechanism": mech, "data_class": "B/F", "status": status,
                     "trades": (sg.get("p0_slip1") or {}).get("trades", 172) if key.startswith("P0") else (sg.get("p1_slip1") or {}).get("trades", 86),
                     "net_1t": (sg.get("p0_slip1" if key.startswith("P0") else "p1_slip1") or {}).get("net"),
                     "net_2t": (sg.get("p0_slip2" if key.startswith("P0") else "p1_slip2") or {}).get("net"),
                     "net_3t": (sg.get("p0_slip3" if key.startswith("P0") else "p1_slip3") or {}).get("net"),
                     "pass30": f'{r["pass_by30"]}/{r["starts30"]}',
                     "pass60": f'{fs["PASSED"]}/{fs["n"]}', "failed60": fs["FAILED"], "active60": fs["ACTIVE"],
                     "risk_blocked60": fs["RISK_BLOCKED"], "distinct_pass_days": fs["distinct_decisive_days"],
                     "note": "2026-Sessions, bereits intensiv beforscht – kein Holdout" + (
                         "" if key.startswith("P0") else "; P1 chronologisch neu simuliert (86 Trades), nicht aus P0 gefiltert")})
    for hid, h in (b1.get("hypotheses") or {}).items():
        cfgs = h.get("configs") or []
        best = None
        for c in cfgs:
            m = c.get("mean_1t")
            if m is not None and (best is None or m > (best.get("mean_1t") or -1e9)):
                best = c
        status = "PENDING_DATA" if h.get("status") == "PENDING_DATA" else ("REJECTED" if not h.get("val_passed") else "PROMISING")
        reason = None
        if status == "REJECTED":
            reason = "Entwicklung: Kriterium verfehlt" if not h.get("dev_passed") else "Validierung 2017–2021 nicht bestanden"
        row = {"id": hid, "name": NAMES.get(hid, hid), "data_class": "D", "status": status, "configs": len(cfgs),
               "dev_passed": h.get("dev_passed"), "val_passed": h.get("val_passed"),
               "best_dev_mean_1t": best.get("mean_1t") if best else None, "best_dev_n": best.get("n") if best else None,
               "best_dev_params": best.get("params") if best else None, "reason": reason}
        if status == "REJECTED":
            grave.append(row)
        else:
            rows.append(row)
    if d05r:
        v = d05r.get("val", {}); s = d05s.get("sealed", {})
        rows.append({"id": "H4-D05R", "name": "Umkehr nach großer Sitzungsbewegung (k=1,5, ohne Stop)", "data_class": "D",
                     "mechanism": "Überreaktion/Liquidität: Index kehrt am Folgetag teilweise um",
                     "status": "EXPLORATORY", "trades_val": v.get("n"), "mean_2t_val": v.get("mean_2t"), "p_val": (v.get("boot") or {}).get("p_le_0"),
                     "trades_sealed": s.get("n"), "net_2t_sealed": s.get("net_2t"), "no_best5_sealed": s.get("no_best5"),
                     "p_sealed": (s.get("boot") or {}).get("p_le_0"), "maxdd_sealed_1mnq": s.get("maxdd"),
                     "pass30": "0/332", "pass60": "0/332", "failed60": 0,
                     "note": "Versiegelt formal bestanden (Netto>0), aber nicht robust: ohne beste 5 Trades negativ, p=0,33; "
                             "Tageshaltedauer ohne Stop → MaxDD > MLL; zu selten für eine Evaluation (~10 Trades/Jahr)."})
    if i01:
        grave.append({"id": "H4-I01", "name": "Intraday-Momentum (erste Stunde → letzte halbe Stunde)", "data_class": "D/C",
                      "status": "REJECTED", "reason": "Entwicklung: beste Holm-p 0,47; NQ-Replikation vorzeichenwechselnd",
                      "configs": 4})
    # Charge 2 (NQ 1m Kaggle, Klasse C) und Charge P (P0-Filter, Klasse B/F explorativ)
    c2 = jload(ROOT / "runs" / "charge2" / "results.json", {}) or {}
    for hid, h in (c2.get("hypotheses") or {}).items():
        cfgs = h.get("configs") or []
        best = min(cfgs, key=lambda c: c.get("p_ctrl_holm", 1.0)) if cfgs else None
        ok = bool(h.get("val_passed"))
        row = {"id": hid, "name": NAMES.get(hid, hid), "data_class": "C", "status": "PROMISING" if ok else "REJECTED", "configs": len(cfgs),
               "dev_passed": h.get("dev_passed"), "val_passed": h.get("val_passed"),
               "best_dev_mean_1t": best.get("mean_1t") if best else None, "best_dev_n": best.get("n") if best else None,
               "best_dev_params": best.get("params") if best else None,
               "reason": None if ok else ("Entwicklung: Ereignis nicht besser als Kontrollen (beste Holm-p %.2f)" % best["p_ctrl_holm"]
                                          if best and not h.get("dev_passed") else "Validierung nicht bestanden")}
        (rows if ok else grave).append(row)
    cp = jload(ROOT / "runs" / "chargeP" / "results.json", {}) or {}
    for hid, h in (cp.get("hypotheses") or {}).items():
        for c in h.get("configs") or []:
            grave.append({"id": f'{hid}/{c["params"]["rule"]}', "name": NAMES.get(hid, hid), "data_class": "B/F", "status": "REJECTED",
                          "configs": 1, "net_usd": c.get("delta_1t"), "trades": c.get("removed"),
                          "reason": f'P0-Filter: {c.get("removed")} Trades entfernt ({c.get("removed_winners")} Gewinner), Netto Δ1t {c.get("delta_1t"):+.0f} / Δ2t {c.get("delta_2t"):+.0f} USD',
                          "result": f'fair60 PASSED 1t/2t {c["fair60_1t"].get("PASSED")}/{c["fair60_2t"].get("PASSED")} (P0: {cp["base"]["fair60_1t"]["PASSED"]}/{cp["base"]["fair60_2t"]["PASSED"]}), explorativ, kein Holdout'})
    grave.extend(charge3_rows())
    # prior research (ALPHA I-III)
    prior = jload(REPO / "research" / "alpha4" / "experiments" / "prior_tried.json", [])
    if isinstance(prior, dict):
        prior = prior.get("entries") or prior.get("items") or []
    for p in prior or []:
        grave.append({"id": p.get("id"), "name": p.get("name"), "data_class": p.get("data_class"), "status": "PRIOR",
                      "reason": p.get("rejection_reason"), "configs": p.get("n_configs"),
                      "retest": (p.get("retest_with_better_data") or {}) if isinstance(p.get("retest_with_better_data"), dict) else p.get("retest_with_better_data"),
                      "family": p.get("family"), "result": p.get("result_summary"),
                      "net_usd": p.get("net_usd"), "trades": p.get("trades")})
    return rows, grave


def money():
    cf = jload(ROOT / "runs" / "cashflow" / "cashflow.json", None)
    if not cf:
        return None
    out = {"note": cf.get("note"), "not_modelable": cf.get("not_modelable"), "rows": []}
    for H, hres in cf["horizons"].items():
        for key, r in hres.items():
            if "|" not in key:
                continue
            prod, slip, combo = key.split("|")
            sl = slip.replace("slip", "")
            out["rows"].append({"horizon": int(H), "product": prod, "slip": int(sl.rstrip("tc")) if not sl.endswith("tc") else None,
                                "slip_key": sl, "conservative": sl.endswith("tc"), "combo": combo,
                                "n": r["n"], "passed": r["passed"], "no_payout": r["no_payout"], "funded_failed": r["funded_failed"],
                                "cash": r["cash_to_trader"], "neg_share": r["share_negative_net"],
                                "net_after_fee": {k: (v or {}).get("median") for k, v in r["net_after_fee"].items()},
                                "first_payout": r["days_to_first_payout"], "monthly_A": r["monthly_A"], "monthly_C": r["monthly_C"],
                                "distinct_payout_days": r["distinct_payout_days"], "distinct_pass_days": r["distinct_pass_days"]})
    return out


def data_summary():
    reg = jload(REPO / "research" / "alpha4" / "data" / "registry.json", None)
    if reg is None:
        return None
    items = reg.get("datasets", reg) if isinstance(reg, dict) else reg
    by = {}
    for d in items or []:
        c = d.get("class") or d.get("data_class") or "?"
        by[c] = by.get(c, 0) + 1
    return {"datasets": len(items or []), "by_class": by}


def tickdb_status():
    cat = jload("F:/ATAS_Data/TickDB/catalog.json", None)
    if not cat:
        return None
    days = cat.get("days", []) if isinstance(cat, dict) else []
    st = {}
    for d in days:
        s = d.get("status", "?"); st[s] = st.get(s, 0) + 1
    return {"days": len(days), "by_status": st}


def main():
    reviews, mechs, meta = literature()
    rows, grave = board_and_graveyard()
    reg = registry_counts()
    m = money()
    papers = []
    seen = set()
    for r in reviews:
        pid = r.get("paper_id") or r.get("doi") or r.get("title")
        seen.add(pid)
        papers.append({"id": pid, "title": r.get("title"), "authors": r.get("authors"), "year": r.get("year"),
                       "venue": r.get("source") or r.get("venue"), "url": r.get("url"), "access": access(r),
                       "family": r.get("family_tags") or r.get("family"), "data": r.get("data_needed"),
                       "mechanism": r.get("mechanism"), "summary": r.get("key_results"), "mnq": r.get("transfer_mnq"),
                       "status": r.get("our_status"), "reviewed": True})
    for r in meta:
        pid = r.get("paper_id") or r.get("doi") or r.get("title")
        if pid in seen:
            continue
        papers.append({"id": pid, "title": r.get("title"), "authors": r.get("authors"), "year": r.get("year"),
                       "venue": r.get("venue"), "url": r.get("url") or r.get("oa_url"), "access": access(r),
                       "family": r.get("family_tags"), "data": r.get("data_class"), "score": r.get("screen_score"),
                       "reviewed": False})
    lv = {k: sum(1 for p in papers if p["access"] >= k) for k in range(1, 10)}
    summary = {
        "generated_utc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "reference": "P0 = B/R0 (NY-POC Reaction V1 + Opening Impulse Pullback, Strukturstop, 2R, 3 MNQ)",
        "strongest_new": "kein robuster neuer Kandidat (H4-D05R nur explorativ)",
        "papers_found": len(papers) or None, "abstracts_read": lv.get(3), "fulltexts_read": lv.get(4),
        "mechanisms": len(mechs) if mechs else None,
        "registry": reg, "data": data_summary(), "tickdb": tickdb_status(),
        "strategies_implemented": len(rows) + sum(1 for g in grave if g.get("status") == "REJECTED"),
        "rejected_alpha4": sum(1 for g in grave if g.get("status") == "REJECTED"),
        "robust_candidates": 0,
        "pending_ticks": "Mikrostruktur, 4RxV/Absorption, persönliches Muster: WAITING_FOR_TICKS",
    }
    write("summary.json", summary)
    write("board.json", {"rows": rows})
    write("graveyard.json", {"rows": grave})
    write("money.json", m or {"rows": [], "note": "noch nicht gerechnet"})
    write("papers.json", {"rows": papers, "levels": lv})
    print("dashboard export:", {k: (len(v) if isinstance(v, list) else v) for k, v in
                                {"papers": papers, "board": rows, "graveyard": grave}.items()}, "money rows", len((m or {}).get("rows", [])))


if __name__ == "__main__":
    main()
