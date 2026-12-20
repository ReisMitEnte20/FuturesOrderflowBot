"""Statistical robustness toolkit for ALPHA IV (validation protocol §4).

All resampling works on whole trading days to keep intraday dependence intact.
"""
from __future__ import annotations

import math

import numpy as np
from scipy import stats as st

SEED = 4242


# ---------- bootstrap ----------
def _block_indices(n: int, block: int, rng: np.random.Generator) -> np.ndarray:
    nb = int(math.ceil(n / block))
    starts = rng.integers(0, max(n - block + 1, 1), size=nb)
    idx = (starts[:, None] + np.arange(block)[None, :]).ravel()[:n]
    return np.minimum(idx, n - 1)


def _stationary_indices(n: int, mean_block: float, rng: np.random.Generator) -> np.ndarray:
    p = 1.0 / mean_block
    idx = np.empty(n, dtype=np.int64)
    idx[0] = rng.integers(0, n)
    jumps = rng.random(n) < p
    rand = rng.integers(0, n, size=n)
    for t in range(1, n):
        idx[t] = rand[t] if jumps[t] else (idx[t - 1] + 1) % n
    return idx


def block_bootstrap_mean(daily: np.ndarray, block: int = 5, reps: int = 10_000, seed: int = SEED,
                         stationary: bool = False) -> dict:
    """Bootstrap distribution of the mean daily PnL (zero days included)."""
    x = np.asarray(daily, float); n = len(x)
    if n < 2:
        return {"mean": float(x.mean()) if n else None, "p_le_0": None, "ci95": None}
    rng = np.random.default_rng(seed)
    means = np.empty(reps)
    for r in range(reps):
        ii = _stationary_indices(n, block, rng) if stationary else _block_indices(n, block, rng)
        means[r] = x[ii].mean()
    # one-sided p-value for H0: mean <= 0, via centred bootstrap
    centred = means - x.mean()
    p = float((centred >= x.mean()).mean())
    return {"mean": float(x.mean()), "p_le_0": p,
            "ci95": [float(np.quantile(means, 0.025)), float(np.quantile(means, 0.975))],
            "reps": reps, "block": block, "stationary": stationary}


# ---------- multiple testing ----------
def holm(pvals) -> np.ndarray:
    p = np.asarray(pvals, float); m = len(p)
    order = np.argsort(p); adj = np.empty(m)
    running = 0.0
    for rank, i in enumerate(order):
        running = max(running, (m - rank) * p[i])
        adj[i] = min(1.0, running)
    return adj


def benjamini_hochberg(pvals) -> np.ndarray:
    p = np.asarray(pvals, float); m = len(p)
    order = np.argsort(p)[::-1]; adj = np.empty(m)
    running = 1.0
    for k, i in enumerate(order):
        rank = m - k
        running = min(running, p[i] * m / rank)
        adj[i] = running
    return adj


# ---------- Sharpe based ----------
def sharpe(x) -> float:
    x = np.asarray(x, float)
    sd = x.std(ddof=1)
    return float(x.mean() / sd) if sd > 0 else 0.0


def probabilistic_sharpe(x, sr_benchmark: float = 0.0) -> float:
    """Bailey & Lopez de Prado PSR (per-period Sharpe, no annualisation)."""
    x = np.asarray(x, float); n = len(x)
    if n < 3:
        return float("nan")
    sr = sharpe(x); g3 = st.skew(x); g4 = st.kurtosis(x, fisher=False)
    denom = math.sqrt(max(1e-12, 1 - g3 * sr + (g4 - 1) / 4 * sr ** 2))
    return float(st.norm.cdf((sr - sr_benchmark) * math.sqrt(n - 1) / denom))


def expected_max_sharpe(n_trials: int, var_sr: float) -> float:
    """E[max SR] under H0 of n_trials independent trials (Bailey/LdP 2014)."""
    if n_trials < 2:
        return 0.0
    emc = 0.5772156649
    z1 = st.norm.ppf(1 - 1.0 / n_trials); z2 = st.norm.ppf(1 - 1.0 / (n_trials * math.e))
    return math.sqrt(var_sr) * ((1 - emc) * z1 + emc * z2)


def deflated_sharpe(x, n_trials: int, var_sr_trials: float | None = None) -> dict:
    x = np.asarray(x, float); n = len(x)
    if var_sr_trials is None:
        var_sr_trials = 1.0 / max(n - 1, 1)     # conservative default: SE^2 of SR under H0
    sr0 = expected_max_sharpe(n_trials, var_sr_trials)
    return {"sr": sharpe(x), "sr0": sr0, "dsr": probabilistic_sharpe(x, sr0), "n_trials": n_trials}


# ---------- data snooping ----------
def white_reality_check(perf: np.ndarray, reps: int = 2000, mean_block: float = 5.0, seed: int = SEED) -> dict:
    """perf: T x K matrix of daily excess returns (vs benchmark 0) for K configurations.
    Returns p-value of the best configuration (White 2000, stationary bootstrap)."""
    perf = np.asarray(perf, float)
    T, K = perf.shape
    rng = np.random.default_rng(seed)
    means = perf.mean(0)
    v = math.sqrt(T) * means.max()
    count = 0
    for _ in range(reps):
        ii = _stationary_indices(T, mean_block, rng)
        vb = math.sqrt(T) * (perf[ii].mean(0) - means).max()
        count += vb >= v
    return {"best": int(means.argmax()), "stat": float(v), "p": float(count / reps), "K": K, "T": T}


def hansen_spa(perf: np.ndarray, reps: int = 2000, mean_block: float = 5.0, seed: int = SEED) -> dict:
    """Hansen (2005) SPA consistent p-value, studentised, stationary bootstrap."""
    perf = np.asarray(perf, float); T, K = perf.shape
    rng = np.random.default_rng(seed)
    means = perf.mean(0)
    boot = np.empty((reps, K))
    for r in range(reps):
        ii = _stationary_indices(T, mean_block, rng)
        boot[r] = perf[ii].mean(0)
    omega = np.sqrt(T * ((boot - means) ** 2).mean(0)) + 1e-12
    stat = max(0.0, (math.sqrt(T) * means / omega).max())
    thresh = -np.sqrt(2 * np.log(np.log(T))) * omega / math.sqrt(T)
    mu_c = np.where(means >= thresh, means, 0.0)
    cnt = 0
    for r in range(reps):
        z = math.sqrt(T) * (boot[r] - mu_c) / omega     # Hansen (2005): Z* = d* - g_c(d_bar), g_c(x) = x * 1{x >= -A}
        cnt += max(0.0, z.max()) >= stat
    return {"stat": float(stat), "p": float(cnt / reps), "K": K, "T": T}


# ---------- dependence on extremes ----------
def without_best(values, n: int) -> float:
    v = np.sort(np.asarray(values, float))
    return float(v[:-n].sum()) if n < len(v) else 0.0


def extremes_table(trade_pnl, daily_pnl, weekly_pnl=None, monthly_pnl=None) -> dict:
    out = {"net": float(np.sum(trade_pnl))}
    for k in (1, 3, 5, 10):
        out[f"no_best_{k}_trades"] = without_best(trade_pnl, k)
        out[f"no_best_{k}_days"] = without_best(daily_pnl, k)
    if weekly_pnl is not None and len(weekly_pnl):
        out["no_best_week"] = without_best(weekly_pnl, 1)
    if monthly_pnl is not None and len(monthly_pnl):
        out["no_best_month"] = without_best(monthly_pnl, 1)
        m = np.sort(np.asarray(monthly_pnl, float))
        out["no_worst_month"] = float(m[1:].sum()) if len(m) > 1 else 0.0
    return out


def effective_n(x) -> float:
    """Effective sample size from lag autocorrelations (Bartlett-truncated)."""
    x = np.asarray(x, float) - np.mean(x); n = len(x)
    if n < 4 or x.var() == 0:
        return float(n)
    acf = np.correlate(x, x, "full")[n - 1:] / (x.var() * n)
    s = 0.0
    for k in range(1, min(n // 4, 50)):
        if acf[k] <= 0:
            break
        s += (1 - k / n) * acf[k]
    return float(n / (1 + 2 * s))
