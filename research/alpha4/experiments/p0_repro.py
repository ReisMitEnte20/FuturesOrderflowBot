"""Independent Python reproduction of the P0 (B/R0) reference numbers from the stored ledgers.
Sources (read-only): F:/FOB-Alpha/export-staging/reference/*.csv (C# AlphaLab export, 13.12.2026).
"""
import csv, json, sys
from datetime import date, timedelta
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from prop import sim

REF = Path("F:/FOB-Alpha/export-staging/reference")
OUT = Path("F:/FOB-Alpha/alpha4/runs/p0")
OUT.mkdir(parents=True, exist_ok=True)

def load_trades(name):
    return list(csv.DictReader(open(REF / name, encoding="utf-8")))

def days_and_gaps():
    rows = list(csv.DictReader(open(REF / "sessions_levels.csv", encoding="utf-8")))
    days = sorted({date.fromisoformat(r["day"]) for r in rows})
    gaps = {date.fromisoformat(r["day"]) for r in rows if r["data_gap_day"] == "1"}
    return days, gaps

def ledger(trades, days, short_only=False):
    by = {d: [] for d in days}
    for t in sorted(trades, key=lambda r: r["entry_utc"]):
        if short_only and t["long"] == "1":
            continue
        d = date.fromisoformat(t["day"])
        risk = abs(float(t["entry"]) - float(t["stop"])) * 2 + float(t["fees_usd_1c"])
        by[d].append({"pnl_pc": float(t["net_usd_1c"]), "mae_pc": float(t["mae_points"]) * 2 + float(t["fees_usd_1c"]),
                      "risk_pc": risk, "time": t["entry_utc"]})
    return [(d, by[d]) for d in days]

def eligible(days, gaps, i, H):
    d0 = days[i]; end = d0 + timedelta(days=H - 1)
    if end > days[-1]:
        return False
    return not any(g >= d0 and g <= end for g in gaps)

res = {}
for name, exp in (("trades_br0_fee050_slip1.csv", 4386.00), ("trades_br0_fee050_slip2.csv", 4232.00), ("trades_v1_fee050_slip1.csv", 3849.50)):
    t = load_trades(name); s = round(sum(float(x["net_usd_1c"]) for x in t), 2)
    res[name] = {"trades": len(t), "net": s, "expected": exp, "match": abs(s - exp) < 0.005}
    print(name, len(t), s, "OK" if res[name]["match"] else "MISMATCH")

days, gaps = days_and_gaps()
flex = sim.Rules(name="LucidFlex50K-eval(e60)", consistency_pct=0.40, min_trading_days=3, daily_loss_limit=1200)
for label, fname, short in (("P0_1t", "trades_br0_fee050_slip1.csv", False), ("P0_2t", "trades_br0_fee050_slip2.csv", False),
                            ("P1_1t", "trades_br0_fee050_slip1.csv", True)):
    led = ledger(load_trades(fname), days, short)
    starts30 = [i for i in range(len(days)) if eligible(days, gaps, i, 30)]
    starts60 = [i for i in range(len(days)) if eligible(days, gaps, i, 60)]
    sz = sim.Sizing(mode="fixed", contracts=3)
    r30 = [sim.run_eval(led, i, 30, flex, sz) for i in starts30]
    r60_on30 = [sim.run_eval(led, i, 60, flex, sz) for i in starts30]
    r60 = [sim.run_eval(led, i, 60, flex, sz) for i in starts60]
    out = {"starts30": len(starts30), "pass_by30": sum(r["status"] == "PASSED" for r in r30),
           "pass_by60_of_starts30": sum(r["status"] == "PASSED" for r in r60_on30),
           "fair60": len(starts60), "fair60": len(starts60),
           "fair60_status": sim.summarize_starts(r60)}
    res[label] = out
    print(label, json.dumps(out, default=str))
json.dump(res, open(OUT / "p0_repro.json", "w"), indent=1, default=str)
