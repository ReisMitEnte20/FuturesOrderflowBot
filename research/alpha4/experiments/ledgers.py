"""Central P0/P1 trade ledgers for ALPHA IV (phase 2).

Source: C# AlphaLab `slipgrid` export (F:/FOB-Alpha/alpha4/runs/slipgrid), i.e. a real chronological re-simulation per variant:
  P0 = B/R0 unchanged; P1 = B/R0 short-only with the direction filter applied BEFORE the day rule and position logic
  (identical to ALPHA2-PAIR-01, 86 trades). The earlier ALPHA IV practice of filtering shorts out of the P0 ledger (85 trades)
  is WRONG: it drops signal 176 (OIP-P short 2026-11-13, +467 USD) that P0 skipped only because a V1 long had fired that day.

Modes:
  engine  - engine convention: the 2R target is placed relative to the SLIPPED fill, so extra slippage makes winners slightly larger.
  cons    - conservative: target price kept at the 1-tick engine target; every extra tick costs 0.50 USD per contract at entry
            (target trades) or at entry and exit (all other exits). Exit reasons / outcome flips are taken from the engine at that
            slippage (a trade that flips target->stop keeps the engine loss). Class B/F, explorative.
"""
import csv
from datetime import date
from pathlib import Path

SLIP = Path("F:/FOB-Alpha/alpha4/runs/slipgrid")
REF = Path("F:/FOB-Alpha/export-staging/reference")
TICK_USD = 0.50   # 0.25 pt * 2 USD/pt (MNQ); fees are already inside net_usd_1c


def load(variant: str, slip: int, mode: str = "engine") -> list[dict]:
    variant = variant.lower()
    rows = list(csv.DictReader(open(SLIP / f"trades_{variant}_fee050_slip{slip}.csv", encoding="utf-8")))
    if mode == "engine" or slip == 1:
        return rows
    if mode != "cons":
        raise ValueError(mode)
    base = {r["signal_id"]: r for r in load(variant, 1)}
    out = []
    for r in rows:
        r = dict(r); b = base.get(r["signal_id"])
        if b is not None and r["exit_reason"] == "TakeProfit" and b["exit_reason"] == "TakeProfit":
            r["net_usd_1c"] = f"{float(b['net_usd_1c']) - (slip - 1) * TICK_USD:.4f}"
        out.append(r)
    return out


def ledger(trades, days):
    by = {d: [] for d in days}
    for t in sorted(trades, key=lambda r: r["entry_utc"]):
        d = date.fromisoformat(t["day"])
        risk = abs(float(t["entry"]) - float(t["stop"])) * 2 + float(t["fees_usd_1c"])
        by[d].append({"pnl_pc": float(t["net_usd_1c"]), "mae_pc": float(t["mae_points"]) * 2 + float(t["fees_usd_1c"]),
                      "risk_pc": risk, "time": t["entry_utc"], "long": t["long"] == "1"})
    return [(d, by[d]) for d in days]


def days_and_gaps():
    rows = list(csv.DictReader(open(REF / "sessions_levels.csv", encoding="utf-8")))
    days = sorted({date.fromisoformat(r["day"]) for r in rows})
    gaps = {date.fromisoformat(r["day"]) for r in rows if r["data_gap_day"] == "1"}
    return days, gaps


def check_reference() -> dict:
    """P0 engine 1/2 ticks must equal the frozen reference export trade by trade."""
    res = {}
    for s in (1, 2):
        a = load("P0", s)
        b = list(csv.DictReader(open(REF / f"trades_br0_fee050_slip{s}.csv", encoding="utf-8")))
        keys = ["signal_id", "entry_utc", "exit_utc", "entry", "stop", "target", "exit", "exit_reason", "net_usd_1c", "mae_points"]
        same = len(a) == len(b) and all(float(x[k]) == float(y[k]) if k in ("entry", "stop", "target", "exit", "net_usd_1c", "mae_points")
                                       else x[k] == y[k] for x, y in zip(a, b) for k in keys)
        res[f"P0_slip{s}"] = {"trades": len(a), "identical_to_reference": same}
    return res


VARIANTS = [("P0", 1, "engine"), ("P0", 2, "engine"), ("P0", 3, "engine"), ("P0", 2, "cons"), ("P0", 3, "cons"),
            ("P1", 1, "engine"), ("P1", 2, "engine"), ("P1", 3, "engine"), ("P1", 2, "cons"), ("P1", 3, "cons")]


def label(v, s, m):
    return f"{v}_{s}t" + ("" if m == "engine" or s == 1 else "c")
