import sys
from pathlib import Path

import numpy as np
import pandas as pd
import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from engine import backtest as bt  # noqa: E402
from engine import causality, eventstudy  # noqa: E402
from engine.registry import Registry  # noqa: E402
from stats import robust  # noqa: E402


def bars_from(rows, session="S1", start="2026-01-05 14:31"):
    idx = pd.date_range(start, periods=len(rows), freq="1min", tz="UTC")
    df = pd.DataFrame(rows, columns=["open", "high", "low", "close"], index=idx)
    df["session"] = session
    return df


COST0 = bt.CostModel(fee_per_side=0.0, slippage_ticks=0.0)


def test_entry_is_next_bar_open_and_target_needs_trade_through():
    b = bars_from([[100, 100.5, 99.5, 100], [101, 101.2, 100.8, 101], [101, 103.0, 100.9, 102.9],
                   [103, 103.1, 102.9, 103]])
    sig = bt.Signal(time=b.index[0], side=1, stop=99.0, target=103.0)
    t = bt.run(b, [sig], COST0)
    assert t.loc[0, "entry"] == 101            # next bar open, never the signal bar
    assert t.loc[0, "reason"] == "session_end"  # high 103.0 == target, needs 103.25 -> no fill
    sig2 = bt.Signal(time=b.index[0], side=1, stop=99.0, target=102.75)
    t2 = bt.run(b, [sig2], COST0)
    assert t2.loc[0, "reason"] == "target" and t2.loc[0, "exit"] == 102.75


def test_same_bar_stop_and_target_is_conservative_with_alternative():
    b = bars_from([[100, 100, 100, 100], [100, 100.1, 99.9, 100], [100, 105, 95, 100]])
    sig = bt.Signal(time=b.index[0], side=1, stop=98.0, target=102.0)
    t = bt.run(b, [sig], COST0)
    assert bool(t.loc[0, "ambiguous"]) and t.loc[0, "reason"] == "stop_ambiguous"
    assert t.loc[0, "exit"] == 98.0
    assert t.loc[0, "pnl"] < 0 < t.loc[0, "pnl_alt"]


def test_slippage_fee_and_gap_through_stop():
    cost = bt.CostModel(fee_per_side=0.5, slippage_ticks=2)
    b = bars_from([[100, 100, 100, 100], [100, 100.2, 99.8, 100], [97, 97.5, 96, 97]])
    sig = bt.Signal(time=b.index[0], side=1, stop=99.0, target=None)
    t = bt.run(b, [sig], cost)
    assert t.loc[0, "entry"] == pytest.approx(100.5)        # 2 ticks worse
    assert t.loc[0, "exit"] == pytest.approx(97 - 0.5)       # gap: open 97, minus slippage
    pts = (96.5 - 100.5)
    assert t.loc[0, "pnl"] == pytest.approx(pts * 2.0 - 1.0)


def test_short_side_and_session_boundary_no_entry():
    b1 = bars_from([[100, 100, 100, 100]], session="A")
    b2 = bars_from([[100, 100, 100, 100], [100, 100, 99, 99]], session="B", start="2026-01-06 14:31")
    b = pd.concat([b1, b2])
    sig = bt.Signal(time=b.index[0], side=-1, stop=101)   # last bar of session A
    t = bt.run(b, [sig], COST0)
    assert len(t) == 0 and t.attrs["skipped"] == 1


def test_one_position_skips_overlapping_signals():
    b = bars_from([[100, 100, 100, 100]] * 6)
    sigs = [bt.Signal(time=b.index[0], side=1, stop=90), bt.Signal(time=b.index[1], side=1, stop=90)]
    t = bt.run(b, sigs, COST0)
    assert len(t) == 1 and t.attrs["skipped"] == 1


def test_holm_and_bh_known_values():
    p = [0.01, 0.04, 0.03, 0.005]
    assert np.allclose(robust.holm(p), [0.03, 0.06, 0.06, 0.02])
    assert np.allclose(robust.benjamini_hochberg(p), [0.02, 0.04, 0.04, 0.02])


def test_bootstrap_deterministic_and_detects_sign():
    rng = np.random.default_rng(1)
    x = rng.normal(5, 10, 400)
    a = robust.block_bootstrap_mean(x, reps=2000); b = robust.block_bootstrap_mean(x, reps=2000)
    assert a == b and a["p_le_0"] < 0.01
    y = rng.normal(0, 10, 400)
    assert robust.block_bootstrap_mean(y, reps=2000)["p_le_0"] > 0.01


def test_reality_check_no_edge_is_not_significant():
    rng = np.random.default_rng(3)
    perf = rng.normal(0, 1, (300, 40))
    assert robust.white_reality_check(perf, reps=500)["p"] > 0.05
    assert robust.hansen_spa(perf, reps=500)["p"] > 0.05


def test_deflated_sharpe_penalises_trials():
    rng = np.random.default_rng(5)
    x = rng.normal(0.08, 1, 500)
    assert robust.deflated_sharpe(x, 1)["dsr"] > robust.deflated_sharpe(x, 1000)["dsr"]


def _rand_bars(n=600, seed=0):
    rng = np.random.default_rng(seed)
    c = 100 + rng.normal(0, 0.5, n).cumsum()
    o = np.r_[100, c[:-1]]
    idx = pd.date_range("2026-01-05 14:31", periods=n, freq="1min", tz="UTC")
    df = pd.DataFrame({"open": o, "close": c, "high": np.maximum(o, c) + 0.2, "low": np.minimum(o, c) - 0.2}, index=idx)
    df["session"] = idx.date
    return df


def test_causality_flags_lookahead_and_accepts_honest_signal():
    bars = _rand_bars()

    def honest(b):
        r = b["close"].diff(5)
        return [(t, 1 if v > 0 else -1, 0.0, None) for t, v in r.dropna().items() if abs(v) > 1.5]

    def cheat(b):
        fwd = b["close"].shift(-3) - b["close"]   # uses the future
        return [(t, 1, 0.0, None) for t, v in fwd.dropna().items() if v > 1.0]

    assert causality.check(honest, bars)["causal"]
    assert not causality.check(cheat, bars)["causal"]


def test_event_study_runs_and_controls_are_seeded():
    bars = _rand_bars(800)
    pos = np.arange(50, 700, 37); side = np.ones(len(pos), int)
    a = eventstudy.event_study(bars, pos, side, [1, 5], n_controls=50)
    b = eventstudy.event_study(bars, pos, side, [1, 5], n_controls=50)
    assert a == b and a["n_events"] == len(pos)


def test_registry_caches_and_records(tmp_path):
    reg = Registry(tmp_path / "x.sqlite")
    calls = []

    def fn(p):
        calls.append(p); return {"v": p["a"] * 2}

    r1 = reg.run(fn, hypothesis_id="H", stage="screening", split="dev", data_class="D", data_fp="fp", params={"a": 2})
    r2 = reg.run(fn, hypothesis_id="H", stage="screening", split="dev", data_class="D", data_fp="fp", params={"a": 2})
    assert r1 == r2 == {"v": 4} and len(calls) == 1 and reg.count("H") == 1
    reg.open_sealed("H", "abc")
    with pytest.raises(RuntimeError):
        reg.open_sealed("H", "abc")


def test_spa_detects_real_edge_and_is_not_more_conservative_than_rc():
    rng = np.random.default_rng(7)
    perf = rng.normal(0, 1, size=(1500, 10))
    perf[:, 3] += 0.15                     # one genuine edge (t ~ 5.8)
    perf[:, 7] -= 0.5                      # one clearly bad model: SPA must not let it inflate the null
    rc = robust.white_reality_check(perf, reps=500)
    spa = robust.hansen_spa(perf, reps=500)
    assert rc["p"] < 0.01 and spa["p"] < 0.01
    assert spa["p"] <= rc["p"] + 0.01
