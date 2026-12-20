"""Bar-based backtester with explicit, conservative execution (ALPHA IV charter §3).

Rules
- A signal is known at the CLOSE of its signal bar; entry is the OPEN of the next bar
  (+/- slippage ticks per side). Nothing is filled before the signal exists.
- Stop exit: stop price -/+ slippage; if the bar gaps through the stop, fill at the bar open -/+ slippage.
- Limit target: filled only if the bar trades THROUGH the target by >= 1 tick; no slippage.
- Stop and target inside the same bar: main case = stop first (conservative); the
  alternative (target first) is reported in column pnl_alt; flag `ambiguous`.
- Time exit / session end: market at that bar's close -/+ slippage.
- max one open position (signals arriving while in a trade are skipped and counted).
"""
from __future__ import annotations

from dataclasses import dataclass, field

import numpy as np
import pandas as pd


@dataclass(frozen=True)
class CostModel:
    tick_size: float = 0.25
    tick_value: float = 0.50          # MNQ
    fee_per_side: float = 0.50        # USD per contract per side
    slippage_ticks: float = 1.0       # per side, market/stop fills

    def slip(self) -> float:
        return self.slippage_ticks * self.tick_size


@dataclass
class Signal:
    time: pd.Timestamp                # close time (index label) of the signal bar
    side: int                         # +1 long, -1 short
    stop: float                       # absolute stop price
    target: float | None = None       # absolute limit target price (None = no target)
    exit_time: pd.Timestamp | None = None   # latest exit (market at close of that bar)
    contracts: int = 1
    tag: str = ""
    meta: dict = field(default_factory=dict)


def _session_end_positions(session: np.ndarray) -> np.ndarray:
    """Index of last bar of each bar's session."""
    n = len(session)
    end = np.empty(n, dtype=np.int64)
    last = n - 1
    for i in range(n - 1, -1, -1):
        if i < n - 1 and session[i] != session[i + 1]:
            last = i
        end[i] = last
    return end


def run(bars: pd.DataFrame, signals: list[Signal], cost: CostModel = CostModel(),
        one_position: bool = True) -> pd.DataFrame:
    """bars: index = bar CLOSE time (sorted, unique), columns open/high/low/close and `session`."""
    if not bars.index.is_monotonic_increasing or bars.index.has_duplicates:
        raise ValueError("bars index must be sorted and unique")
    o = bars["open"].to_numpy(float); h = bars["high"].to_numpy(float)
    l = bars["low"].to_numpy(float); c = bars["close"].to_numpy(float)
    session = bars["session"].to_numpy() if "session" in bars else np.zeros(len(bars))
    send = _session_end_positions(session)
    idx = bars.index
    tick = cost.tick_size; slip = cost.slip()
    out = []
    busy_until = -1
    skipped = 0
    for s in sorted(signals, key=lambda x: x.time):
        k = idx.searchsorted(s.time, side="left")
        if k >= len(idx) or idx[k] != s.time:
            raise ValueError(f"signal time {s.time} not a bar close")
        e = k + 1                                   # entry bar
        if e >= len(idx) or session[e] != session[k]:
            skipped += 1; continue                  # no next bar in the same session
        if one_position and e <= busy_until:
            skipped += 1; continue
        side = s.side
        entry = o[e] + side * slip
        last = send[e]
        if s.exit_time is not None:
            last = min(last, idx.searchsorted(s.exit_time, side="right") - 1)
            last = max(last, e)
        exit_px = exit_alt = None; reason = None; ambiguous = False; j_exit = last
        for j in range(e, last + 1):
            stop_hit = (l[j] <= s.stop) if side > 0 else (h[j] >= s.stop)
            tgt_hit = False
            if s.target is not None:
                tgt_hit = (h[j] >= s.target + tick) if side > 0 else (l[j] <= s.target - tick)
            if stop_hit:
                gap = (o[j] <= s.stop) if side > 0 else (o[j] >= s.stop)
                base = o[j] if (gap and j > e) else s.stop
                stop_px = base - side * slip
                if tgt_hit:
                    ambiguous = True
                    exit_px, exit_alt, reason = stop_px, s.target, "stop_ambiguous"
                else:
                    exit_px, reason = stop_px, "stop"
                j_exit = j; break
            if tgt_hit:
                exit_px, reason = s.target, "target"; j_exit = j; break
        if exit_px is None:
            exit_px = c[last] - side * slip
            reason = "time" if (s.exit_time is not None and last < send[e]) else "session_end"
            j_exit = last
        if exit_alt is None:
            exit_alt = exit_px
        pts = (exit_px - entry) * side
        pts_alt = (exit_alt - entry) * side
        fees = 2 * cost.fee_per_side * s.contracts
        mult = cost.tick_value / tick * s.contracts
        risk_pts = abs(entry - s.stop)
        seg_h = h[e:j_exit + 1]; seg_l = l[e:j_exit + 1]
        mfe = ((seg_h.max() - entry) if side > 0 else (entry - seg_l.min()))
        mae = ((entry - seg_l.min()) if side > 0 else (seg_h.max() - entry))
        out.append({
            "signal_time": s.time, "entry_time": idx[e], "exit_time": idx[j_exit],
            "session": session[e], "side": side, "contracts": s.contracts, "tag": s.tag,
            "entry": entry, "stop": s.stop, "target": s.target, "exit": exit_px, "reason": reason,
            "ambiguous": ambiguous, "risk_pts": risk_pts,
            "pnl": pts * mult - fees, "pnl_alt": pts_alt * mult - fees, "fees": fees,
            "r": pts / risk_pts if risk_pts > 0 else np.nan,
            "mfe_pts": mfe, "mae_pts": mae, **{f"m_{k}": v for k, v in s.meta.items()},
        })
        busy_until = j_exit
    df = pd.DataFrame(out)
    df.attrs["skipped"] = skipped
    df.attrs["cost"] = cost.__dict__
    return df


def summarize(trades: pd.DataFrame, col: str = "pnl") -> dict:
    if trades is None or len(trades) == 0:
        return {"trades": 0, "net": 0.0, "per_trade": None, "pf": None, "win": None, "maxdd": 0.0}
    p = trades[col].to_numpy(float)
    gains = p[p > 0].sum(); losses = -p[p < 0].sum()
    eq = np.cumsum(p); dd = (np.maximum.accumulate(np.r_[0, eq])[1:] - eq).max()
    return {"trades": int(len(p)), "net": float(p.sum()), "per_trade": float(p.mean()),
            "pf": float(gains / losses) if losses > 0 else None, "win": float((p > 0).mean()),
            "maxdd": float(dd), "ambiguous": int(trades.get("ambiguous", pd.Series(dtype=bool)).sum())}


def daily_pnl(trades: pd.DataFrame, all_days, col: str = "pnl") -> pd.Series:
    """Daily PnL including zero days (all_days = iterable of session labels)."""
    s = trades.groupby("session")[col].sum() if len(trades) else pd.Series(dtype=float)
    return s.reindex(list(all_days), fill_value=0.0)
