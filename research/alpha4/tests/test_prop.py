import sys
from datetime import date, timedelta
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from prop import sim  # noqa: E402

R = sim.Rules(name="flex-like", consistency_pct=0.40, min_trading_days=2, daily_loss_limit=1200)
FIX1 = sim.Sizing(mode="fixed", contracts=1)


def days(pnls, start=date(2026, 1, 5), mae=0.0, risk=100.0):
    out = []
    d = start
    for p in pnls:
        ts = [] if p is None else [{"pnl_pc": p, "mae_pc": mae if p >= 0 else max(mae, -p), "risk_pc": risk, "time": d}]
        out.append((d, ts))
        d += timedelta(days=1)
    return out


def test_eod_trailing_and_lock():
    a = sim.Account(R, FIX1)
    a.trade_day([{"pnl_pc": 1000, "mae_pc": 0, "risk_pc": 100}], date(2026, 1, 5))
    assert a.mll == 49_000 and not a.locked
    a.trade_day([{"pnl_pc": 1200, "mae_pc": 0, "risk_pc": 100}], date(2026, 1, 6))
    assert a.locked and a.mll == 50_100           # EOD high 52,200 >= 52,100 -> lock at 50,100
    a.trade_day([{"pnl_pc": 1000, "mae_pc": 0, "risk_pc": 100}], date(2026, 1, 7))
    assert a.mll == 50_100                          # no more trailing after lock


def test_intraday_breach_via_mae_fails_even_if_trade_ends_positive():
    a = sim.Account(R, sim.Sizing(mode="fixed", contracts=1))
    rec = a.trade_day([{"pnl_pc": 500, "mae_pc": 2_100, "risk_pc": 100}], date(2026, 1, 5))
    assert a.failed and a.fail_reason == "max_loss_intraday" and rec["balance"] == 48_000


def test_consistency_blocks_pass_until_profit_grows():
    led = days([2000, 600, 500, 400])      # best day 2000 > 40 % of 3000 -> not yet
    r = sim.run_eval(led, 0, 4, R, FIX1)
    assert r["status"] == "ACTIVE" and r["profit"] == 3500
    led2 = days([1200, 1000, 900, 1000])  # cumulative 4100, best 1200 <= 1640 -> pass on day 4 (target reached day 3? 3100, best 1200<=1240 ok)
    r2 = sim.run_eval(led2, 0, 30, R, FIX1)
    assert r2["status"] == "PASSED" and r2["days_to_pass"] == 3


def test_daily_loss_limit_is_soft_stop():
    a = sim.Account(R, sim.Sizing(mode="fixed", contracts=1))
    trades = [{"pnl_pc": -700, "mae_pc": 700, "risk_pc": 100}, {"pnl_pc": -600, "mae_pc": 600, "risk_pc": 100},
              {"pnl_pc": 5000, "mae_pc": 0, "risk_pc": 100}]
    rec = a.trade_day(trades, date(2026, 1, 5))
    # 2nd trade: remaining DLL budget 500 < risk*1? risk 100 fits; it loses 600 -> day -1300, then DLL stop
    assert not a.failed and rec["dll_stop"] and rec["trades"] == 2


def test_signal_level_risk_block_does_not_end_account():
    s = sim.Sizing(mode="fixed", contracts=1)
    a = sim.Account(R, s)
    rec = a.trade_day([{"pnl_pc": 10, "mae_pc": 0, "risk_pc": 5_000}, {"pnl_pc": 10, "mae_pc": 0, "risk_pc": 100}], date(2026, 1, 5))
    assert a.blocked_signals == 1 and rec["trades"] == 1 and not a.failed


def test_insufficient_data_and_failed_status():
    led = days([100, 100])
    assert sim.run_eval(led, 0, 30, R, FIX1)["status"] == "INSUFFICIENT_DATA"
    led2 = days([-1500, -600])
    assert sim.run_eval(led2, 0, 30, R, FIX1)["status"] == "FAILED"


def test_rule_uncertain_when_variants_disagree():
    led = days([1300, 1000, 900] + [0] * 40)
    va = R
    vb = sim.Rules(name="no-consistency", consistency_pct=None, min_trading_days=2)
    res = sim.run_variants(led, 0, 30, {"A": va, "B": vb}, FIX1)
    # A: best 1300 > 0.4*3200 -> not passed (ACTIVE); B passes -> uncertain
    assert res["status"] == "RULE_UNCERTAIN"


def test_first_and_second_payout_caps_and_balance():
    rules = sim.Rules(name="payout", consistency_pct=None, qualifying_days=5, min_day_profit=150, min_payout=500,
                      max_payout_pct=0.5, payout_caps=(2000.0, 2500.0), max_payouts=5, profit_split=0.9)
    led = days([800] * 5 + [900] * 5)
    res = sim.run_funded(led, 0, 60, rules, FIX1)
    p = res["payouts"]
    assert len(p) == 2
    assert p[0]["requested"] == 2000 and p[0]["to_trader"] == 1800      # 50 % of 4000 = 2000
    # after payout 1: balance 52,000; cycle 2 profit 4,500; total profit 6,500 -> 50 % = 3,250 capped at 2,500
    assert p[1]["requested"] == 2500 and p[1]["balance_after"] == 50_000 + 8_500 - 4_500
