"""Independent chronological prop-firm account simulator (ALPHA IV, §15/§16).

Input is a strategy ledger of *all market days* (zero days included) with the day's trades
in time order. Every trade carries per-contract values already net of fees/slippage:
  pnl_pc   net PnL per contract (USD)
  mae_pc   worst open loss per contract during the trade (USD, >= 0)
  risk_pc  planned stop risk per contract (USD, > 0)

Account statuses (mutually exclusive, evaluated at a horizon):
  PASSED            evaluation target + all pass conditions met (date of pass recorded)
  FAILED            modelled rule breach (max loss limit touched intraday by equity)
  ACTIVE            neither passed nor failed, still able to trade
  RISK_BLOCKED      neither passed nor failed and the remaining loss buffer no longer fits the
                    minimum position on the median planned risk (account practically stuck)
  INSUFFICIENT_DATA horizon ends after the last available market day while still open
  RULE_UNCERTAIN    set by run_variants() when rule variants A/B disagree on the outcome
Signals that do not fit the risk budget are skipped and counted as signal-level RISK_BLOCKED,
which does not by itself end the account.

Limitation (documented): account-level blocks (daily loss limit, risk blocks) drop the
affected trades but do not re-generate signals that the strategy skipped while that trade
would have been open (one-position rule). Strategy-level filters must be applied before
building the ledger so that the strategy path is recomputed.
"""
from __future__ import annotations

import math
from dataclasses import dataclass, field, replace
from datetime import date, timedelta

import numpy as np


@dataclass(frozen=True)
class Rules:
    name: str
    start_balance: float = 50_000.0
    profit_target: float = 3_000.0
    max_loss: float = 2_000.0              # EOD trailing distance
    lock_offset: float = 100.0             # MLL locks at start+lock_offset once EOD high reaches start+max_loss+lock_offset
    trailing: str = "eod"                  # "eod" | "intraday"
    daily_loss_limit: float | None = 1_200.0   # soft: stops trading for the day (not a failure)
    dll_is_failure: bool = False
    consistency_pct: float | None = 0.40   # eval: best day <= pct * total profit
    min_trading_days: int = 1
    max_micros: int = 40
    scaling: tuple = ()                    # ((from_profit, max_micros), ...) funded scaling
    # funded / payout
    funded_consistency_pct: float | None = None
    profit_split: float = 0.90
    qualifying_days: int = 5
    min_day_profit: float = 150.0
    min_payout: float = 500.0
    max_payout_pct: float = 0.50
    payout_caps: tuple = (2_000.0,)        # cap per payout number (last value repeats)
    max_payouts: int = 5
    payout_buffer_balance: float | None = None  # balance that must remain above (e.g. 52,100)
    min_cycle_profit: float = 0.0
    funded_lock_on_first_payout: bool = True     # after a payout the MLL stays at its locked level
    payout_profit_base: str = "total"            # "total" | "cycle"  (Flex '50 % of profit' ambiguity)
    funded_consistency_base: str = "cycle"       # "cycle" | "account" (Pro denominator ambiguity)
    scale_dll_pct: float | None = None           # Pro funded: after EOD > payout_buffer_balance, DLL = pct * peak EOD profit
    realtime_pass: bool = True                   # evaluation passes intraday once conditions hold (Lucid)
    meta: dict = field(default_factory=dict, compare=False, hash=False)


@dataclass
class Sizing:
    mode: str = "fixed"            # "fixed" | "usd_risk" | "buffer_pct"
    contracts: int = 3
    usd_risk: float = 300.0
    buffer_pct: float = 0.25
    min_contracts: int = 1
    reserve_usd: float = 0.0       # slippage/fee reserve kept outside the buffer

    def size(self, risk_pc: float, buffer: float, cap: int) -> int:
        if self.mode == "fixed":
            n = self.contracts
        elif self.mode == "usd_risk":
            n = int(self.usd_risk // max(risk_pc, 1e-9))
        else:
            n = int((self.buffer_pct * buffer) // max(risk_pc, 1e-9))
        n = min(n, cap)
        # never risk more than the remaining buffer (minus reserve)
        fit = int((buffer - self.reserve_usd) // max(risk_pc, 1e-9))
        n = min(n, fit)
        return n if n >= self.min_contracts else 0


def _cap(rules: Rules, profit: float) -> int:
    cap = rules.max_micros
    if rules.scaling:
        cap = rules.scaling[0][1]
        for frm, m in rules.scaling:
            if profit >= frm:
                cap = m
    return cap


class Account:
    def __init__(self, rules: Rules, sizing: Sizing, funded: bool = False):
        self.r = rules; self.s = sizing; self.funded = funded
        self.balance = rules.start_balance
        self.eod_high = rules.start_balance
        self.mll = rules.start_balance - rules.max_loss
        self.locked = False
        self.day_profits: list[float] = []
        self.trading_days = 0
        self.failed = False; self.fail_reason = None
        self.blocked_signals = 0
        self.trades = 0
        # payout cycle state
        self.cycle_days: list[float] = []
        self.payouts: list[dict] = []
        self.cycle_start_balance = rules.start_balance
        self.passed = False

    def buffer(self) -> float:
        return self.balance - self.mll

    def dll(self) -> float | None:
        r = self.r
        if r.daily_loss_limit is None:
            return None
        if self.funded and r.scale_dll_pct and r.payout_buffer_balance and self.eod_high > r.payout_buffer_balance:
            return max(r.daily_loss_limit, r.scale_dll_pct * (self.eod_high - r.start_balance))
        return r.daily_loss_limit

    def _pass_check(self, balance: float, day_profits: list, trading_days: int) -> bool:
        r = self.r
        profit = balance - r.start_balance
        if profit < r.profit_target or trading_days < r.min_trading_days:
            return False
        if r.consistency_pct:
            best = max(day_profits) if day_profits else 0.0
            if best > r.consistency_pct * profit:
                return False
        return True

    def _update_mll_eod(self):
        r = self.r
        self.eod_high = max(self.eod_high, self.balance)
        if not self.locked:
            self.mll = max(self.mll, self.eod_high - r.max_loss)
            if self.eod_high >= r.start_balance + r.max_loss + r.lock_offset:
                self.mll = r.start_balance + r.lock_offset
                self.locked = True

    def trade_day(self, trades: list[dict], day: date) -> dict:
        """Apply one market day. Returns a day record."""
        r = self.r
        day_pnl = 0.0; n = 0; stopped_dll = False; log = []
        dll = self.dll()
        for t in trades:
            if self.failed or self.passed:
                break
            if dll is not None and -day_pnl >= dll:
                stopped_dll = True; break
            profit = self.balance + day_pnl - r.start_balance
            cap = _cap(r, profit)
            equity_buffer = (self.balance + day_pnl) - self.mll
            if dll is not None:
                equity_buffer = min(equity_buffer, dll + day_pnl)
            k = self.s.size(t["risk_pc"], equity_buffer, cap)
            if k <= 0:
                self.blocked_signals += 1
                log.append({"time": t.get("time"), "action": "risk_blocked", "risk_pc": t["risk_pc"], "buffer": equity_buffer})
                continue
            low_equity = self.balance + day_pnl - k * t["mae_pc"]
            if low_equity <= self.mll:
                # intraday breach of the max loss limit
                day_pnl = self.mll - self.balance
                self.failed = True; self.fail_reason = "max_loss_intraday"
                log.append({"time": t.get("time"), "action": "fail", "contracts": k})
                n += 1
                break
            if dll is not None and r.dll_is_failure and -(day_pnl - k * t["mae_pc"]) >= dll:
                day_pnl -= min(k * t["mae_pc"], dll + day_pnl)
                self.failed = True; self.fail_reason = "daily_loss_limit"
                n += 1
                break
            day_pnl += k * t["pnl_pc"]; n += 1
            log.append({"time": t.get("time"), "action": "trade", "contracts": k, "pnl": k * t["pnl_pc"]})
            if not self.funded and r.realtime_pass and \
               self._pass_check(self.balance + day_pnl, self.day_profits + [day_pnl], self.trading_days + 1):
                self.passed = True
        self.balance += day_pnl
        self.trades += n
        if n:
            self.trading_days += 1
            self.day_profits.append(day_pnl)
            self.cycle_days.append(day_pnl)
        if not self.failed:
            if self.balance <= self.mll:
                self.failed = True; self.fail_reason = "max_loss_eod"
            self._update_mll_eod()
        return {"day": day, "pnl": day_pnl, "trades": n, "balance": self.balance, "mll": self.mll,
                "buffer": self.buffer(), "dll_stop": stopped_dll, "log": log}

    # ---------- evaluation ----------
    def eval_passed(self) -> bool:
        if self.passed:
            return True
        self.passed = self._pass_check(self.balance, self.day_profits, self.trading_days)
        return self.passed

    # ---------- funded payouts ----------
    def try_payout(self, day: date) -> dict | None:
        r = self.r
        if len(self.payouts) >= r.max_payouts:
            return None
        if r.qualifying_days:
            q = sum(1 for p in self.cycle_days if p >= r.min_day_profit)
            if q < r.qualifying_days:
                return None
        cycle_profit = self.balance - self.cycle_start_balance
        if cycle_profit < r.min_cycle_profit or cycle_profit <= 0:
            return None
        if r.funded_consistency_pct and self.cycle_days:
            denom = cycle_profit if r.funded_consistency_base == "cycle" else self.balance - r.start_balance
            if max(self.cycle_days) > r.funded_consistency_pct * max(denom, 1e-9):
                return None
        profit_total = self.balance - r.start_balance
        base = profit_total if r.payout_profit_base == "total" else cycle_profit
        avail = profit_total
        if r.payout_buffer_balance is not None:
            avail = self.balance - r.payout_buffer_balance
        k = len(self.payouts)
        cap = r.payout_caps[min(k, len(r.payout_caps) - 1)]
        amount = min(cap, r.max_payout_pct * max(base, 0.0), max(avail, 0.0))
        amount = math.floor(amount)
        if amount < r.min_payout:
            return None
        self.balance -= amount
        if r.funded_lock_on_first_payout and not self.locked:
            # Lucid: MLL locks at start + offset on the first payout request (never moves down)
            self.mll = max(self.mll, r.start_balance + r.lock_offset)
            self.locked = True
        rec = {"day": day, "requested": amount, "to_trader": round(amount * r.profit_split, 2), "n": k + 1,
               "balance_after": self.balance, "mll_after": self.mll}
        self.payouts.append(rec)
        self.cycle_days = []
        self.cycle_start_balance = self.balance
        return rec


def _median_risk(ledger) -> float:
    risks = [t["risk_pc"] for _, ts in ledger for t in ts]
    return float(np.median(risks)) if risks else float("inf")


def run_eval(ledger: list, start_idx: int, horizon_days: int, rules: Rules, sizing: Sizing,
             data_end: date | None = None) -> dict:
    """ledger: list of (date, [trade dicts]) for consecutive market days.
    horizon_days counts calendar days from the start day (inclusive)."""
    acc = Account(rules, sizing)
    d0 = ledger[start_idx][0]
    end_date = d0 + timedelta(days=horizon_days - 1)
    data_end = data_end or ledger[-1][0]
    path = []; decisive = None; pass_day = None
    for d, trades in ledger[start_idx:]:
        if d > end_date:
            break
        rec = acc.trade_day(trades, d)
        path.append(rec)
        if acc.failed:
            decisive = d; break
        if acc.eval_passed():
            pass_day = d; decisive = d; break
    mrisk = _median_risk(ledger)
    if pass_day:
        status = "PASSED"
    elif acc.failed:
        status = "FAILED"
    elif end_date > data_end:
        status = "INSUFFICIENT_DATA"
    elif acc.buffer() < sizing.min_contracts * mrisk:
        status = "RISK_BLOCKED"
    else:
        status = "ACTIVE"
    profit = acc.balance - rules.start_balance
    return {"start": d0, "status": status, "decisive_day": decisive, "pass_day": pass_day,
            "days_to_pass": (pass_day - d0).days + 1 if pass_day else None,
            "trading_days": acc.trading_days, "profit": profit, "missing_to_target": max(0.0, rules.profit_target - profit),
            "buffer": acc.buffer(), "best_day": max(acc.day_profits) if acc.day_profits else 0.0,
            "blocked_signals": acc.blocked_signals, "fail_reason": acc.fail_reason, "path": path}


def run_funded(ledger: list, start_idx: int, horizon_days: int, rules: Rules, sizing: Sizing,
               payout_policy: str = "asap") -> dict:
    """Funded account from ledger[start_idx]; payouts requested as soon as allowed ('asap')."""
    acc = Account(rules, sizing, funded=True)
    d0 = ledger[start_idx][0]; end_date = d0 + timedelta(days=horizon_days - 1)
    for d, trades in ledger[start_idx:]:
        if d > end_date:
            break
        acc.trade_day(trades, d)
        if acc.failed:
            break
        if payout_policy == "asap":
            acc.try_payout(d)
    return {"start": d0, "failed": acc.failed, "fail_reason": acc.fail_reason, "payouts": acc.payouts,
            "balance": acc.balance, "observed_until": min(end_date, ledger[-1][0]),
            "complete_horizon": end_date <= ledger[-1][0]}


def run_variants(ledger, start_idx, horizon_days, variants: dict, sizing: Sizing) -> dict:
    """Run each rule variant; if outcomes differ the combined status is RULE_UNCERTAIN."""
    res = {k: run_eval(ledger, start_idx, horizon_days, r, sizing) for k, r in variants.items()}
    statuses = {v["status"] for v in res.values()}
    combined = statuses.pop() if len(statuses) == 1 else "RULE_UNCERTAIN"
    return {"status": combined, "variants": {k: v["status"] for k, v in res.items()}, "detail": res}


def all_starts(ledger, horizons, rules, sizing, step: int = 1) -> dict:
    """Evaluate every start day (overlapping windows) and non-overlapping windows separately."""
    out = {}
    for H in horizons:
        rows = [run_eval(ledger, i, H, rules, sizing) for i in range(0, len(ledger), step)]
        for r in rows:
            r.pop("path", None)
        out[H] = rows
    return out


def summarize_starts(rows: list[dict]) -> dict:
    keys = ["PASSED", "FAILED", "ACTIVE", "RISK_BLOCKED", "INSUFFICIENT_DATA", "RULE_UNCERTAIN"]
    c = {k: sum(1 for r in rows if r["status"] == k) for k in keys}
    decisive = {r["decisive_day"] for r in rows if r["decisive_day"] is not None}
    passed = [r["days_to_pass"] for r in rows if r["status"] == "PASSED"]
    return {"n": len(rows), **c, "distinct_decisive_days": len(decisive),
            "median_days_to_pass": float(np.median(passed)) if passed else None}
