"""Standalone Python reference run - cross-checks the C# engine (TradingBot.Alpha) trade by trade.

What it reproduces independently (own implementation, exact decimal arithmetic):
  1. Execution of every reference signal on 1-minute bars (market at the open of the bar after the signal +/- slippage,
     structural stop, target 2R from the actual fill, stop before target in an ambiguous bar, session close-out).
  2. Day control: at most one open position; B/R0 supplement (OIP-P) only before the first V1 entry of the day.
  3. Totals: NY POC V1 142 trades / +3,880.74 USD (0.39 USD per side) and +3,849.50 USD (0.50 USD per side);
     B/R0 172 trades / +4,386.00 USD (1 MNQ, 0.50 USD per side, 1 tick slippage).
What it does NOT re-implement: signal detection (POC reaction / opening impulse pullback) and the Lucid account engine.
Signals come from reference/signals_reference.parquet; account results are reference data (see REPRODUCE.md).

Run (full package):   python reference_run.py --root ..           -> exit code 0 = everything identical
Standardised export:  python reference_run.py --root .. --export results.json   (results only, no raw market data)
"""
from __future__ import annotations

import argparse
import json
import sys
from decimal import ROUND_HALF_UP, Decimal
from pathlib import Path

import pandas as pd

D = Decimal


def rt(p: Decimal, tick: Decimal) -> Decimal:
    """Round to tick, half away from zero (prices are positive)."""
    return (p / tick).quantize(D(1), rounding=ROUND_HALF_UP) * tick


def load(root: Path):
    params = json.loads((root / "reference" / "strategy_params.json").read_text(encoding="utf-8"))
    sessions = pd.read_parquet(root / "data" / "sessions.parquet")
    bars = pd.read_parquet(root / "data" / "bars_1m.parquet")
    signals = pd.read_parquet(root / "reference" / "signals_reference.parquet")
    return params, sessions, bars, signals


def index_bars(bars: pd.DataFrame):
    by = {}
    for sid, g in bars.sort_values("t_open_utc").groupby("session_id", sort=False):
        rows = [
            (r.t_open_utc, D(str(r.open)), D(str(r.high)), D(str(r.low)), D(str(r.close)))
            for r in g.itertuples(index=False)
        ]
        by[sid] = (rows, {t: k for k, (t, *_rest) in enumerate(rows)})
    return by


def simulate(sig, rows, ix, close_out, tick, pv, fee, slip_ticks, target_r=D(2)):
    slip = slip_ticks * tick
    k0 = ix.get(sig.decided_at_utc)
    if k0 is None:
        return None, "entry bar missing"
    t0, o0, *_ = rows[k0]
    if t0 >= close_out:
        return None, "close-out"
    lg = bool(sig.long)
    fill = o0 + slip if lg else o0 - slip
    stop = rt(D(str(sig.struct_stop)), tick)
    if (lg and stop >= fill) or (not lg and stop <= fill):
        return None, "stop not on loss side after gap"
    r = abs(fill - stop)
    target = rt(fill + target_r * r if lg else fill - target_r * r, tick)
    one_min = pd.Timedelta(minutes=1)
    for k in range(k0, len(rows)):
        t, o, h, l, c = rows[k]
        close_t = t + one_min
        if lg:
            if o <= stop:
                return (fill, stop, target, o - slip, t, "StopLoss", False), None
            if o >= target:
                return (fill, stop, target, o, t, "TakeProfit", False), None
            sl_hit, tp_hit = l <= stop, h >= target
        else:
            if o >= stop:
                return (fill, stop, target, o + slip, t, "StopLoss", False), None
            if o <= target:
                return (fill, stop, target, o, t, "TakeProfit", False), None
            sl_hit, tp_hit = h >= stop, l <= target
        if sl_hit:
            return (fill, stop, target, stop - slip if lg else stop + slip, close_t, "StopLoss", tp_hit), None
        if tp_hit:
            return (fill, stop, target, target, close_t, "TakeProfit", False), None
        if close_t >= close_out:
            return (fill, stop, target, c - slip if lg else c + slip, close_t, "SessionClose", False), None
    t, o, h, l, c = rows[-1]
    return (fill, stop, target, c - slip if lg else c + slip, t + one_min, "EndOfData", False), None


def candidates(signals, kinds, by_bars, close_outs, tick, pv, fee, slip):
    out = []
    for s in signals.itertuples(index=False):
        if s.kind not in kinds:
            continue
        sid = f"{s.session}:{s.day}"
        rows, ix = by_bars[sid]
        res, _why = simulate(s, rows, ix, close_outs[sid], tick, pv, fee, slip)
        if res is None:
            continue
        fill, stop, target, px, exit_t, reason, amb = res
        net = (px - fill) * (1 if s.long else -1) * pv - 2 * fee
        out.append(dict(signal_id=int(s.signal_id), kind=s.kind, session=s.session, day=s.day, long=int(s.long),
                        entry_utc=s.decided_at_utc, exit_utc=exit_t, entry=fill, stop=stop, target=target, exit=px,
                        exit_reason=reason, net=net, ambiguous=amb))
    return out


def sequence(cands, supplement_only_before_v1: bool):
    taken = []
    by_day = {}
    for c in cands:
        by_day.setdefault(c["day"], []).append(c)
    for day in sorted(by_day):
        lst = sorted(by_day[day], key=lambda c: (c["entry_utc"], 0 if c["kind"] == "V1" else 1, c["signal_id"]))
        busy = None
        v1 = False
        for c in lst:
            if busy is not None and c["entry_utc"] < busy:
                continue
            if supplement_only_before_v1 and c["kind"] != "V1" and v1:
                continue
            taken.append(c)
            busy = c["exit_utc"]
            v1 = v1 or c["kind"] == "V1"
    return taken


def compare(name, mine, ref_path, checks):
    ref = pd.read_parquet(ref_path)
    def key(sid, entry, exit_, reason, net):
        return f"{int(sid)}|{D(str(entry)):.2f}|{D(str(exit_)):.2f}|{reason}|{D(str(net)):.2f}"
    a = {key(r.signal_id, r.entry, r.exit, r.exit_reason, r.net_usd_1c) for r in ref.itertuples(index=False)}
    b = {key(c["signal_id"], c["entry"], c["exit"], c["exit_reason"], c["net"]) for c in mine}
    ok = a == b
    checks.append(dict(check=f"{name}: trade-by-trade equal to C# reference", expected=len(a), actual=len(b),
                       only_reference=len(a - b), only_python=len(b - a), ok=ok))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", default="..", help="package root (folder with manifest.json)")
    ap.add_argument("--export", default=None, help="write standardised results JSON (no raw market data)")
    a = ap.parse_args()
    root = Path(a.root).resolve()
    params, sessions, bars, signals = load(root)
    tick, pv = D(str(params["tick_size"])), D(str(params["point_value"]))
    by_bars = index_bars(bars)
    close_outs = {r.session_id: r.close_out_utc for r in sessions.itertuples(index=False)}
    checks, results = [], {}
    for name, kinds, fee, slip, expect_n, expect_net, supp in [
        ("trades_v1_fee039_slip1", {"V1"}, D(str(params["broker_fee_per_side_usd"])), 1, 142, D("3880.74"), False),
        ("trades_v1_fee050_slip1", {"V1"}, D(str(params["lucid_fee_per_side_usd"])), 1, 142, D("3849.50"), False),
        ("trades_br0_fee050_slip1", {"V1", "OIP-P"}, D(str(params["lucid_fee_per_side_usd"])), 1, 172, D("4386.00"), True),
        ("trades_br0_fee050_slip2", {"V1", "OIP-P"}, D(str(params["lucid_fee_per_side_usd"])), 2, None, None, True),
    ]:
        c = candidates(signals, kinds, by_bars, close_outs, tick, pv, fee, slip)
        t = sequence(c, supp)
        net = sum((x["net"] for x in t), D(0))
        wins = sum((x["net"] for x in t if x["net"] > 0), D(0))
        loss = -sum((x["net"] for x in t if x["net"] < 0), D(0))
        results[name] = dict(trades=len(t), net_usd=str(net.quantize(D("0.01"))),
                             profit_factor=str((wins / loss).quantize(D("0.01"))) if loss > 0 else None)
        if expect_n is not None:
            checks.append(dict(check=f"{name}: totals", expected=f"{expect_n} / {expect_net}", actual=f"{len(t)} / {net:.2f}",
                               ok=len(t) == expect_n and net == expect_net))
        compare(name, t, root / "reference" / f"{name}.parquet", checks)
    for ch in checks:
        print(("OK   " if ch["ok"] else "DIFF ") + json.dumps(ch, default=str))
    all_ok = all(ch["ok"] for ch in checks)
    print("ALL IDENTICAL" if all_ok else "DIFFERENCES FOUND")
    if a.export:
        Path(a.export).write_text(json.dumps(dict(engine="python-reference-1", data_version=params["data_version"],
                                                  results=results, checks=checks), indent=2, default=str), encoding="utf-8")
    return 0 if all_ok else 1


if __name__ == "__main__":
    sys.exit(main())
