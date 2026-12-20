"""ALPHA IV Charge P - filters on the P0 (B/R0) ledger 2026 (class B/F, explorative, no holdout).

Preregistered (commit 96c2899b): H4-P01 event-day skip (CPI/NFP/FOMC), H4-P02 stop after the 1st / 2nd losing trade of a day.
Criterion "Filter auf P0": >= 30 removed trades and P0 net rises at 1 AND 2 ticks. Plus fair60 LucidFlex pass rate, 3 MNQ.
Output: F:/FOB-Alpha/alpha4/runs/chargeP/results.json
"""
import csv, json, sys
from datetime import date, timedelta
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "data"))
from prop import sim  # noqa: E402
from engine.registry import Registry  # noqa: E402
import loaders  # noqa: E402

REF = Path("F:/FOB-Alpha/export-staging/reference")
OUT = Path("F:/FOB-Alpha/alpha4/runs/chargeP")


def load(name):
    return list(csv.DictReader(open(REF / name, encoding="utf-8")))


def days_and_gaps():
    rows = load("sessions_levels.csv")
    return sorted({date.fromisoformat(r["day"]) for r in rows}), {date.fromisoformat(r["day"]) for r in rows if r["data_gap_day"] == "1"}


def ledger(trades, days):
    by = {d: [] for d in days}
    for t in sorted(trades, key=lambda r: r["entry_utc"]):
        d = date.fromisoformat(t["day"])
        risk = abs(float(t["entry"]) - float(t["stop"])) * 2 + float(t["fees_usd_1c"])
        by[d].append({"pnl_pc": float(t["net_usd_1c"]), "mae_pc": float(t["mae_points"]) * 2 + float(t["fees_usd_1c"]), "risk_pc": risk, "time": t["entry_utc"]})
    return [(d, by[d]) for d in days]


def eligible(days, gaps, i, H):
    """Identical to p0_repro / the C# reference: horizon H in CALENDAR days, window must end inside the data, no gap day."""
    d0 = days[i]; end = d0 + timedelta(days=H - 1)
    if end > days[-1]:
        return False
    return not any(d0 <= g <= end for g in gaps)


def event_days():
    out = set()
    for kind in ("cpi", "nfp", "fomc"):
        e = loaders.load_events(kind)
        if "scheduled" in e.columns:
            e = e[e["scheduled"].astype(bool)]
        col = "date" if "date" in e.columns else None
        ds = e[col] if col else e.index.tz_convert("America/New_York").date
        out |= {date.fromisoformat(str(x)[:10]) for x in ds}
    return out


def apply(trades, rule, ev):
    keep, removed, by_day_losses = [], [], {}
    for t in sorted(trades, key=lambda r: r["entry_utc"]):
        d = t["day"]
        if rule == "P01" and date.fromisoformat(d) in ev:
            removed.append(t); continue
        if rule in ("P02_1", "P02_2"):
            lim = 1 if rule == "P02_1" else 2
            if by_day_losses.get(d, 0) >= lim:
                removed.append(t); continue
        keep.append(t)
        if float(t["net_usd_1c"]) < 0:
            by_day_losses[d] = by_day_losses.get(d, 0) + 1
    return keep, removed


def fair60(trades, days, gaps):
    led = ledger(trades, days)
    flex = sim.Rules(name="LucidFlex50K-eval(e60)", consistency_pct=0.40, min_trading_days=3, daily_loss_limit=1200)
    starts = [i for i in range(len(days)) if eligible(days, gaps, i, 60)]
    r = [sim.run_eval(led, i, 60, flex, sim.Sizing(mode="fixed", contracts=3)) for i in starts]
    s = sim.summarize_starts(r)
    return {"starts": len(starts), **{k: s.get(k) for k in ("PASSED", "FAILED", "ACTIVE", "RISK_BLOCKED", "INSUFFICIENT_DATA", "distinct_decisive_days") if k in s}, "summary": s}


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    t1, t2 = load("trades_br0_fee050_slip1.csv"), load("trades_br0_fee050_slip2.csv")
    days, gaps = days_and_gaps()
    ev = event_days()
    ev26 = sorted(d for d in ev if d.year == 2026)
    reg = Registry()
    base = {"net_1t": round(sum(float(x["net_usd_1c"]) for x in t1), 2), "net_2t": round(sum(float(x["net_usd_1c"]) for x in t2), 2),
            "trades": len(t1), "fair60_1t": fair60(t1, days, gaps), "fair60_2t": fair60(t2, days, gaps)}
    res = {"base": base, "event_days_2026": len(ev26), "hypotheses": {}}
    print("BASE", {k: v for k, v in base.items() if not k.startswith("fair")}, base["fair60_1t"]["PASSED"], base["fair60_2t"]["PASSED"])
    for hid, rules in (("H4-P01", ["P01"]), ("H4-P02", ["P02_1", "P02_2"])):
        rows = []
        for rule in rules:
            def fn(_p, rule=rule):
                k1, rm1 = apply(t1, rule, ev); k2, _ = apply(t2, rule, ev)
                n1 = sum(float(x["net_usd_1c"]) for x in k1); n2 = sum(float(x["net_usd_1c"]) for x in k2)
                f1, f2 = fair60(k1, days, gaps), fair60(k2, days, gaps)
                return {"removed": len(rm1), "removed_winners": sum(float(x["net_usd_1c"]) > 0 for x in rm1),
                        "removed_net_1t": round(sum(float(x["net_usd_1c"]) for x in rm1), 2),
                        "net_1t": round(n1, 2), "net_2t": round(n2, 2), "delta_1t": round(n1 - base["net_1t"], 2), "delta_2t": round(n2 - base["net_2t"], 2),
                        "fair60_1t": {k: v for k, v in f1.items() if k != "summary"}, "fair60_2t": {k: v for k, v in f2.items() if k != "summary"},
                        "frequency_loss_pct": round(100 * len(rm1) / len(t1), 1)}
            r = reg.run(fn, hypothesis_id=hid, stage="exploratory", split="p0_2026", data_class="B/F", data_fp="p0_ledger_2026_ref1312_calendar_h", params={"rule": rule})  # v1 rows (trading-day horizon, 113 starts) kept as documented error
            r["criterion_met"] = bool(r["removed"] >= 30 and r["delta_1t"] > 0 and r["delta_2t"] > 0)
            rows.append({"params": {"rule": rule}, **r})
            print(hid, rule, {k: r[k] for k in ("removed", "removed_winners", "delta_1t", "delta_2t", "criterion_met")},
                  "fair60 PASSED 1t/2t:", r["fair60_1t"].get("PASSED"), r["fair60_2t"].get("PASSED"), "FAILED:", r["fair60_1t"].get("FAILED"), r["fair60_2t"].get("FAILED"))
        res["hypotheses"][hid] = {"configs": rows}
    with open(OUT / "results.json", "w", encoding="utf-8") as f:
        json.dump(res, f, indent=1, default=str)


if __name__ == "__main__":
    main()
