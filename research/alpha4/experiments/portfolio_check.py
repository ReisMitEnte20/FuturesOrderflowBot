"""ALPHA IV phase 8: portfolio check P0 + H4-D05R on the shared 2026 session days (explorative).

Uses the already opened sealed period only for description (no parameter is chosen here). D05R at 1 MNQ, P0 at 3 MNQ,
1 tick. Output: F:/FOB-Alpha/alpha4/runs/portfolio/portfolio.json
"""
import csv, json, sys
from collections import defaultdict
from datetime import date, timedelta
from pathlib import Path
import numpy as np
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from experiments import daily_lab as L
from experiments.d05r_run import signals
from prop import sim

REF = Path("F:/FOB-Alpha/export-staging/reference")
OUT = Path(L.ROOT) / "runs" / "portfolio"


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    rows = list(csv.DictReader(open(REF / "sessions_levels.csv", encoding="utf-8")))
    days = sorted({date.fromisoformat(r["day"]) for r in rows})
    gaps = {date.fromisoformat(r["day"]) for r in rows if r["data_gap_day"] == "1"}
    p0 = defaultdict(list)
    for t in csv.DictReader(open(REF / "trades_br0_fee050_slip1.csv", encoding="utf-8")):
        d = date.fromisoformat(t["day"])
        p0[d].append({"pnl_pc": float(t["net_usd_1c"]), "mae_pc": float(t["mae_points"]) * 2 + float(t["fees_usd_1c"]),
                      "risk_pc": abs(float(t["entry"]) - float(t["stop"])) * 2 + float(t["fees_usd_1c"]), "time": t["entry_utc"]})
    df = L.build_frame()
    mask, side = signals(df)
    pnl = L.day_pnl(df, np.where(mask, side, 0), None, L.Exec(slip_ticks=1.0))
    d05 = {ts.date(): float(v) for ts, v, m in zip(df.index, pnl, mask) if m and ts.year == 2026}
    common = [d for d in days if d in d05]
    p0d = np.array([sum(x["pnl_pc"] for x in p0.get(d, [])) * 3 for d in days])
    d5d = np.array([d05.get(d, 0.0) for d in days])
    corr = float(np.corrcoef(p0d, d5d)[0, 1]) if d5d.std() > 0 else None

    def ledger(with_d05):
        out = []
        for d in days:
            tr = [dict(x) for x in p0.get(d, [])]
            if with_d05 and d in d05:
                # daily trade without stop: risk = 1 ATR proxy unknown intraday -> MAE not available; conservative: MAE = max(0, -pnl)
                v = d05[d] / 3.0          # ledger is per contract and sized x3 below; D05R stays at 1 MNQ equivalent
                tr.append({"pnl_pc": v, "mae_pc": max(0.0, -v), "risk_pc": abs(v) + 1.0, "time": f"{d}T20:59:00Z"})
            out.append((d, tr))
        return out

    flex = sim.Rules(name="LucidFlex50K-eval(e60)", consistency_pct=0.40, min_trading_days=3, daily_loss_limit=1200)
    starts = [i for i in range(len(days)) if days[i] + timedelta(days=59) <= days[-1]
              and not any(days[i] <= g <= days[i] + timedelta(days=59) for g in gaps)]
    res = {"d05r_trades_2026": len(d05), "d05r_on_p0_session_days": len(common), "d05r_net_2026_1mnq": round(sum(d05.values()), 2),
           "corr_daily_p0x3_d05r": corr, "starts_fair60": len(starts)}
    for tag, w in (("P0", False), ("P0+D05R", True)):
        led = ledger(w)
        r = [sim.run_eval(led, i, 60, flex, sim.Sizing(mode="fixed", contracts=3)) for i in starts]
        res[tag] = sim.summarize_starts(r)
        eq = np.cumsum(p0d + (d5d if w else 0)); res[tag]["maxdd_usd"] = float((np.maximum.accumulate(np.r_[0, eq])[1:] - eq).max())
        res[tag]["net_usd"] = float(eq[-1])
    res["verdict"] = ("NICHT BELASTBAR: zu wenige D05R-Tage im P0-Zeitraum" if len(common) < 20 else "auswertbar")
    json.dump(res, open(OUT / "portfolio.json", "w", encoding="utf-8"), indent=1, default=str)
    print(json.dumps(res, indent=1, default=str))


if __name__ == "__main__":
    main()
