"""ALPHA3-STATS-01 - Datenschnueffel-Korrektur ueber den GESAMTEN bisherigen Suchraum.

Liest die Registry (alpha.db, nur lesend) - jeder der ~15.400 Versuche enthaelt seine vollstaendige Tradeliste - und baut eine
Tagesmatrix (Boersentage x Versuche, USD je Tag bei der jeweils registrierten Groesse). Dazu die Tagesreihen P0-P5 aus
ALPHA3-ROBUST-01 (daily.csv, 1 MNQ). Berechnet:

  * White Reality Check und Hansen SPA (stationaerer Bootstrap, mittlere Blocklaenge 5 Tage, 2.000 Wiederholungen, Seed 13122026)
    - Familie A: alle Registry-Versuche gegen Null (gibt es nach Suche ueberhaupt einen Vorteil?)
    - Familie B: P1-P5 gegen den Benchmark P0 (ist irgendeine Regelaenderung besser als B/R0?)
  * Probability of Backtest Overfitting (CSCV, S = 16 Bloecke, Bailey/Borwein/Lopez de Prado/Zhu 2017)
  * Deflated Sharpe Ratio (Bailey/Lopez de Prado 2014) fuer P0 und P1 mit N = Anzahl Versuche und Varianz der Versuchs-Sharpes
  * Walk-Forward-Auswahl P0-P5 (monatlich, nur vergangene Monate) gegen immer P0
  * Block-Bootstrap der Tagesdifferenz P1-P0

Aufruf:  python -I alpha3_stats.py <alpha.db> <robust_dir> <out_dir>
Keine Netzwerkzugriffe. Die Daten 02.01.-24.11.2026 sind Forschungshistorie, kein Holdout.
"""
from __future__ import annotations

import gzip
import json
import math
import sqlite3
import sys
from itertools import combinations
from pathlib import Path

import numpy as np
import pandas as pd
from scipy.stats import norm

SEED = 13122026
B = 2000
MEAN_BLOCK = 5.0


def load_registry(db: Path, days: list[str]):
    con = sqlite3.connect(f"file:{db}?mode=ro", uri=True)
    rows = con.execute("SELECT hash, study, family, full FROM experiments WHERE full IS NOT NULL").fetchall()
    idx = {d: i for i, d in enumerate(days)}
    mat = np.zeros((len(days), len(rows)), dtype=np.float64)
    meta = []
    for j, (h, study, fam, blob) in enumerate(rows):
        res = json.loads(gzip.decompress(blob))
        for t in res.get("Trades") or []:
            i = idx.get(t["Day"])
            if i is not None:
                mat[i, j] += float(t["Net"])
        meta.append((h, study, fam, res.get("Label", "")))
    return mat, meta


def stationary_indices(n: int, rng: np.random.Generator) -> np.ndarray:
    """Politis/Romano stationary bootstrap index path of length n."""
    p = 1.0 / MEAN_BLOCK
    out = np.empty(n, dtype=np.int64)
    out[0] = rng.integers(n)
    for t in range(1, n):
        out[t] = rng.integers(n) if rng.random() < p else (out[t - 1] + 1) % n
    return out


def rc_spa(diff: np.ndarray, rng: np.random.Generator) -> dict:
    """diff: T x K Matrix (Strategie minus Benchmark je Tag). White RC und Hansen SPA (consistent), p-Werte."""
    T, K = diff.shape
    mean = diff.mean(axis=0)
    sd = diff.std(axis=0, ddof=1)
    sd[sd == 0] = np.inf
    stat_rc = math.sqrt(T) * mean.max()
    t_k = math.sqrt(T) * mean / sd
    stat_spa = max(0.0, t_k.max())
    # Hansen: Rezentrierung nur fuer nicht klar schlechtere Modelle
    thresh = -np.sqrt(2 * np.log(np.log(T))) * sd / math.sqrt(T)
    mu_c = np.where(mean >= thresh, mean, 0.0)
    cnt_rc = cnt_spa = 0
    for _ in range(B):
        ix = stationary_indices(T, rng)
        mb = diff[ix].mean(axis=0)
        if math.sqrt(T) * (mb - mean).max() >= stat_rc:
            cnt_rc += 1
        if max(0.0, (math.sqrt(T) * (mb - mu_c) / sd).max()) >= stat_spa:
            cnt_spa += 1
    best = int(np.argmax(mean))
    return {"K": K, "T": T, "best_index": best, "best_mean_usd_day": round(float(mean[best]), 3),
            "best_t": round(float(t_k[best]), 3), "p_white_rc": round(cnt_rc / B, 4), "p_hansen_spa": round(cnt_spa / B, 4)}


def pbo_cscv(mat: np.ndarray, S: int = 16) -> dict:
    """Probability of Backtest Overfitting via CSCV, Kennzahl = mittlerer Tagesertrag / Std (Sharpe je Tag)."""
    T, N = mat.shape
    usable = mat[: (T // S) * S]
    blocks = np.array_split(np.arange(usable.shape[0]), S)

    def sharpe(x):
        m = x.mean(axis=0); s = x.std(axis=0, ddof=1); s[s == 0] = np.inf
        return m / s

    logits, degr = [], []
    for comb in combinations(range(S), S // 2):
        is_ix = np.concatenate([blocks[i] for i in comb])
        oos_ix = np.concatenate([blocks[i] for i in range(S) if i not in comb])
        sr_is, sr_oos = sharpe(usable[is_ix]), sharpe(usable[oos_ix])
        n_star = int(np.argmax(sr_is))
        rank = (sr_oos < sr_oos[n_star]).sum() + 0.5 * ((sr_oos == sr_oos[n_star]).sum() - 1)
        w = (rank + 1) / (N + 1)
        logits.append(math.log(w / (1 - w)))
        degr.append((float(sr_is[n_star]), float(sr_oos[n_star])))
    logits = np.array(logits)
    d = np.array(degr)
    slope = float(np.polyfit(d[:, 0], d[:, 1], 1)[0]) if len(d) > 2 else float("nan")
    return {"S": S, "combinations": len(logits), "N": N, "pbo": round(float((logits <= 0).mean()), 4),
            "median_oos_sharpe_of_is_best": round(float(np.median(d[:, 1])), 4), "is_oos_slope": round(slope, 4),
            "share_oos_negative": round(float((d[:, 1] < 0).mean()), 4)}


def dsr(x: np.ndarray, n_trials: int, var_sr: float) -> dict:
    """Deflated Sharpe Ratio (Tages-Sharpe, nicht annualisiert)."""
    T = len(x)
    sr = x.mean() / x.std(ddof=1)
    g3 = float(pd.Series(x).skew()); g4 = float(pd.Series(x).kurt()) + 3.0
    emc = 0.5772156649
    sr0 = math.sqrt(var_sr) * ((1 - emc) * norm.ppf(1 - 1 / n_trials) + emc * norm.ppf(1 - 1 / (n_trials * math.e)))
    z = (sr - sr0) * math.sqrt(T - 1) / math.sqrt(1 - g3 * sr + (g4 - 1) / 4 * sr ** 2)
    psr0 = (sr) * math.sqrt(T - 1) / math.sqrt(1 - g3 * sr + (g4 - 1) / 4 * sr ** 2)
    return {"T": T, "sharpe_day": round(float(sr), 4), "sharpe_annual_252": round(float(sr * math.sqrt(252)), 3), "skew": round(g3, 3),
            "kurtosis": round(g4, 3), "n_trials": n_trials, "sr0_day": round(float(sr0), 4), "psr_vs_0": round(float(norm.cdf(psr0)), 4),
            "dsr": round(float(norm.cdf(z)), 4)}


def walk_forward(daily: pd.DataFrame, slip: int) -> dict:
    cols = [f"P{i}_{slip}" for i in range(6)]
    d = daily.copy(); d["month"] = d["day"].str[:7]
    months = sorted(d["month"].unique())
    rows = []
    for k, m in enumerate(months):
        if k < 3:
            continue
        past = d[d["month"] < m][cols].sum()
        pick = past.idxmax()
        nxt = d[d["month"] == m][cols].sum()
        rows.append({"month": m, "pick": pick, "pick_net": float(nxt[pick]), "p0_net": float(nxt[f"P0_{slip}"]), "p1_net": float(nxt[f"P1_{slip}"])})
    df = pd.DataFrame(rows)
    return {"slip": slip, "months": rows, "wf_total": round(df["pick_net"].sum(), 2), "always_p0": round(df["p0_net"].sum(), 2),
            "always_p1": round(df["p1_net"].sum(), 2), "picks": df["pick"].value_counts().to_dict()}


def block_bootstrap_diff(x: np.ndarray, rng: np.random.Generator, reps: int = 10000) -> dict:
    T = len(x); m = x.mean(); bs = np.empty(reps)
    for r in range(reps):
        bs[r] = x[stationary_indices(T, rng)].mean()
    lo, hi = np.percentile(bs, [2.5, 97.5])
    p = 2 * min(((bs - m) >= m).mean(), ((bs - m) <= m).mean()) if m != 0 else 1.0
    return {"mean_usd_day": round(float(m), 3), "ci95": [round(float(lo), 3), round(float(hi), 3)], "p_two_sided_centered": round(float(min(1.0, p)), 4),
            "nonzero_days": int((x != 0).sum())}


def main(argv):
    db, robust, out = Path(argv[1]), Path(argv[2]), Path(argv[3])
    out.mkdir(parents=True, exist_ok=True)
    rng = np.random.default_rng(SEED)
    daily = pd.read_csv(robust / "daily.csv", dtype={"day": str})
    days = daily["day"].tolist()
    mat, meta = load_registry(db, days)
    active = (mat != 0).sum(axis=0) >= 5          # Versuche mit mindestens 5 Handelstagen
    res = {"id": "ALPHA3-STATS-01", "days": len(days), "registry_trials": len(meta), "trials_with_5plus_days": int(active.sum()),
           "bootstrap": {"type": "stationary", "mean_block_days": MEAN_BLOCK, "reps": B, "seed": SEED}}
    m = mat[:, active]
    # Familie A: alle Versuche gegen Null
    a = rc_spa(m, rng)
    a["best_label"] = [x for x, ok in zip(meta, active) if ok][a["best_index"]][3]
    res["family_A_all_trials_vs_zero"] = a
    # Familie B: P1-P5 gegen P0 (je Kostenstufe)
    res["family_B_vs_P0"] = {}
    for slip in (1, 2):
        p0 = daily[f"P0_{slip}"].to_numpy()
        diff = np.column_stack([daily[f"P{i}_{slip}"].to_numpy() - p0 for i in range(1, 6)])
        r = rc_spa(diff, rng); r["best"] = f"P{r['best_index'] + 1}"
        res["family_B_vs_P0"][str(slip)] = r
    # PBO ueber den Suchraum (+ P0-P5)
    allm = np.column_stack([m, daily[[f"P{i}_1" for i in range(6)]].to_numpy()])
    res["pbo_all_trials"] = pbo_cscv(allm, S=10)
    res["pbo_family_P0_P5_2T"] = pbo_cscv(daily[[f"P{i}_2" for i in range(6)]].to_numpy())
    # DSR
    sd = m.std(axis=0, ddof=1); sd[sd == 0] = np.nan
    sr_trials = m.mean(axis=0) / sd
    var_sr = float(np.nanvar(sr_trials, ddof=1))
    res["sharpe_trials"] = {"var_day": round(var_sr, 6), "max_day": round(float(np.nanmax(sr_trials)), 4), "median_day": round(float(np.nanmedian(sr_trials)), 4)}
    n_trials = len(meta) + 6
    res["dsr"] = {f"P{i}_{s}": dsr(daily[f"P{i}_{s}"].to_numpy(), n_trials, var_sr) for i in (0, 1) for s in (1, 2)}
    # Walk-Forward und Bootstrap P1-P0
    res["walk_forward"] = [walk_forward(daily, s) for s in (1, 2)]
    res["bootstrap_P1_minus_P0"] = {str(s): block_bootstrap_diff((daily[f"P1_{s}"] - daily[f"P0_{s}"]).to_numpy(), rng) for s in (1, 2)}
    (out / "stats.json").write_text(json.dumps(res, indent=2, ensure_ascii=False), encoding="utf-8")
    print(json.dumps(res, indent=1, ensure_ascii=False)[:5000])
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
