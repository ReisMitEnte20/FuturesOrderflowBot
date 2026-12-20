"""Prop simulation of H4-D05R as tested (k=1.5 reversal, no stop), class D proxy ledger 1999-2026-12-13."""
import json, sys
from pathlib import Path
import numpy as np
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from experiments import daily_lab as L
from experiments.d05r_run import signals
from prop import sim

df = L.build_frame(); mask, side = signals(df)
slip = 1 * L.TICK
led = []
for i, (t, row) in enumerate(df.iterrows()):
    trades = []
    if mask[i]:
        s = side[i]; entry = row.op + s * slip; ex = row.cp - s * slip
        pnl = (ex - entry) * s * L.PV - 1.0
        mae = max(0.0, (entry - row.lp) if s > 0 else (row.hp - entry)) * L.PV + 1.0
        trades.append({"pnl_pc": pnl, "mae_pc": mae, "risk_pc": max(mae, 1.0 * row.atr_pts * L.PV), "time": t})
    led.append((t.date(), trades))
flex = sim.Rules(name="LucidFlex50K-eval", consistency_pct=0.40, min_trading_days=2, daily_loss_limit=None)
out = {}
for k in (1, 2, 3):
    rows = sim.all_starts(led, [30, 60, 120], flex, sim.Sizing(mode="fixed", contracts=k), step=21)  # ~monthly starts
    out[k] = {H: sim.summarize_starts(r) for H, r in rows.items()}
    print(k, "MNQ", out[k])
json.dump(out, open(Path(L.ROOT)/"runs"/"batch1"/"d05r_prop.json","w"), indent=1, default=str)
