"""ALPHA-007: information content (rank IC) of causal 1m features.

python alpha007_indicators.py --export F:\\...\\ALPHA_RESEARCH_EXPORT --out F:\\FOB-Alpha\\runs
"""
from __future__ import annotations

import argparse
import json
import sys
import time
import warnings
from pathlib import Path

import numpy as np
import pandas as pd

import prereg007
from common import (DATA_VERSION, ENGINE, SessionArrays, bh, holm, load_bars, load_costs, load_footprint, load_sessions,
                    norm_sf, rnd, short_hash, utc_now, write_json, write_prereg_once)
from features import CATALOG, HORIZONS, build_features, footprint_by_session

warnings.filterwarnings("ignore")


def _day_stats(x: np.ndarray, y: np.ndarray, day_codes: np.ndarray, n_days: int) -> np.ndarray:
    """Per-day sufficient statistics of (rank x, rank y): n, Sx, Sy, Sxx, Syy, Sxy."""
    st = np.zeros((n_days, 6))
    for j, arr in enumerate((np.ones_like(x), x, y, x * x, y * y, x * y)):
        st[:, j] = np.bincount(day_codes, weights=arr, minlength=n_days)
    return st


def _corr_from(st: np.ndarray) -> np.ndarray:
    n, sx, sy, sxx, syy, sxy = (st[..., k] for k in range(6))
    num = n * sxy - sx * sy
    den = np.sqrt(np.maximum(n * sxx - sx ** 2, 0) * np.maximum(n * syy - sy ** 2, 0))
    with np.errstate(invalid="ignore", divide="ignore"):
        return num / den


def rank_ic(df: pd.DataFrame, feat: str, tgt: str, W_cache: dict, rng_seed: int, B: int):
    d = df[[feat, tgt, "day"]].dropna()
    if len(d) < 200 or d[feat].nunique() < 3:
        return None
    x = d[feat].rank().values
    y = d[tgt].rank().values
    days, codes = np.unique(d["day"].values, return_inverse=True)
    st = _day_stats(x, y, codes, len(days))
    ic = float(_corr_from(st.sum(axis=0)))
    key = (len(days), rng_seed)
    if key not in W_cache:
        rng = np.random.default_rng(rng_seed + len(days))
        idx = rng.integers(0, len(days), size=(B, len(days)))
        W = np.zeros((B, len(days)))
        np.add.at(W, (np.repeat(np.arange(B), len(days)), idx.ravel()), 1.0)
        W_cache[key] = W
    W = W_cache[key]
    boots = _corr_from(W @ st)
    boots = boots[np.isfinite(boots)]
    se = float(np.std(boots, ddof=1))
    z = ic / se if se > 0 else np.nan
    p = 2 * norm_sf(abs(z)) if np.isfinite(z) else np.nan
    p_emp = (1 + np.sum(np.abs(boots - ic) >= abs(ic))) / (1 + len(boots))
    return {"ic": ic, "se": se, "z": z, "p": p, "p_emp": float(p_emp), "n": int(len(d)), "days": int(len(days))}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--export", required=True)
    ap.add_argument("--out", required=True)
    a = ap.parse_args()
    sys.stdout.reconfigure(encoding="utf-8")
    t0 = time.time()
    export, out = Path(a.export), Path(a.out)
    pre = write_prereg_once(out / "ALPHA-007" / "prereg.json", prereg007.build())  # verifies frozen spec
    costs = load_costs(export)
    sessions = load_sessions(export)
    bars = load_bars(export, sessions)
    A = SessionArrays(bars, sessions)
    fpby = footprint_by_session(load_footprint(export), sessions)
    F = build_features(A, sessions, fpby)
    B, seed = prereg007.B_IC, prereg007.SEED
    W_cache: dict = {}

    rows = []
    for sess in ("London", "NewYork"):
        sub = F[F["session"] == sess]
        for (fid, name, group, sess_ok, _d) in CATALOG:
            if sess_ok != "both" and sess_ok != sess:
                continue
            for hz in HORIZONS:
                tgt = f"fwd{hz}"
                full = rank_ic(sub, name, tgt, W_cache, seed, B)
                dev = rank_ic(sub[sub["split"] == "dev"], name, tgt, W_cache, seed + 1, B)
                tst = rank_ic(sub[sub["split"] == "test"], name, tgt, W_cache, seed + 2, B)
                rows.append({"featureId": fid, "feature": name, "group": group, "session": sess, "horizon": hz,
                             "n": full["n"] if full else 0, "days": full["days"] if full else 0,
                             "ic": full["ic"] if full else np.nan, "se": full["se"] if full else np.nan,
                             "z": full["z"] if full else np.nan, "p": full["p"] if full else np.nan,
                             "pEmp": full["p_emp"] if full else np.nan,
                             "icDev": dev["ic"] if dev else np.nan, "pDev": dev["p"] if dev else np.nan,
                             "icTest": tst["ic"] if tst else np.nan, "pTest": tst["p"] if tst else np.nan})
    T = pd.DataFrame(rows)
    assert len(T) == pre["FamilySize"], (len(T), pre["FamilySize"])
    pv = T["p"].fillna(1.0).values
    T["pHolm"] = holm(pv)
    T["qBH"] = bh(pv)
    T["signStable"] = np.sign(T["icDev"]) == np.sign(T["icTest"])
    T = T.sort_values("p").reset_index(drop=True)

    # ---- quintile spreads for top-|IC| tests (dev breakpoints)
    top = T.reindex(T["ic"].abs().sort_values(ascending=False).index).head(prereg007.TOP_QUINTILE)
    qrows = []
    for _, r in top.iterrows():
        sub = F[F["session"] == r["session"]][[r["feature"], f"fwdpts{r['horizon']}", "split", "day"]].dropna()
        x = sub[r["feature"]].values
        y = sub[f"fwdpts{r['horizon']}"].values
        dev = sub["split"].values == "dev"
        qs = np.quantile(x[dev], [0.2, 0.4, 0.6, 0.8])
        q = np.searchsorted(qs, x, side="right")  # 0..4
        sgn = 1.0 if r["ic"] > 0 else -1.0
        rec = {"feature": r["feature"], "session": r["session"], "horizon": int(r["horizon"]), "ic": rnd(r["ic"]),
               "pHolm": rnd(r["pHolm"]), "dirn": "Q5 long / Q1 short" if sgn > 0 else "Q1 long / Q5 short",
               "breaksDev": [rnd(v, 5) for v in qs]}
        for part, msk in (("dev", dev), ("test", ~dev)):
            means = [float(np.mean(y[msk & (q == k)])) if np.any(msk & (q == k)) else np.nan for k in range(5)]
            rec[f"q_{part}"] = [rnd(m, 3) for m in means]
            rec[f"spreadGross_{part}"] = rnd(means[4] - means[0], 3)
            tr = np.r_[sgn * y[msk & (q == 4)], -sgn * y[msk & (q == 0)]]
            rec[f"nTrades_{part}"] = int(len(tr))
            rec[f"netPerTrade_{part}"] = rnd(float(np.mean(tr - costs.rt_points)) if len(tr) else np.nan, 3)
            rec[f"netUsdPerTrade_{part}"] = rnd(float(np.mean(tr - costs.rt_points)) * costs.point_value if len(tr) else np.nan, 2)
            # descriptive drift baseline: mean forward move of ALL minutes (a long-only bias earns this without any feature)
            rec[f"driftAllMinutesPts_{part}"] = rnd(float(np.mean(y[msk])), 3)
        qrows.append(rec)

    n_holm = int((T["pHolm"] < 0.05).sum())
    n_bh = int((T["qBH"] < 0.05).sum())
    n_raw = int((T["p"] < 0.05).sum())
    surv = T[T["pHolm"] < 0.05]
    top10 = T.reindex(T["ic"].abs().sort_values(ascending=False).index).head(10)

    def fmt(r):
        return (f"{r['feature']} ({r['session']}, {int(r['horizon'])} min): IC {r['ic']:+.4f}, dev {r['icDev']:+.4f} / test "
                f"{r['icTest']:+.4f}, p roh {r['p']:.2g}, Holm {r['pHolm']:.2g}")

    summary = [
        f"{len(T)} vorregistrierte Tests (46 Merkmale, London 44 / NY 46, × 5/15/30 min). Roh p < 0,05: {n_raw}; "
        f"BH q < 0,05: {n_bh}; Holm p < 0,05: {n_holm}.",
        "Größte |IC|: " + "; ".join(fmt(r) for _, r in top10.head(3).iterrows()) + ".",
        ("Holm-Überlebende (Informationsgehalt, keine Strategie): " + "; ".join(fmt(r) for _, r in surv.head(8).iterrows()) + "."
         if n_holm else "Kein Merkmal überlebt die Holm-Korrektur."),
        "Quintil-Spreads netto (1,00 Pkt Round Trip, Grenzen aus dev): " + "; ".join(
            f"{q['feature']} {q['session']} {q['horizon']}m dev {q['netPerTrade_dev']:+.2f} / test {q['netPerTrade_test']:+.2f} Pkt je Signal"
            for q in qrows[:5]) + ". Überlappende Minuten-Signale, keine Positionslogik – nur Größenordnung der Kosten vs. Spread.",
        "dev (< 2026-09-01) und test (≥ 2026-09-01) sind beide bekannte Forschungshistorie; kein echtes Out-of-Sample.",
    ]
    cands = []
    for _, r in surv.iterrows():
        if bool(r["signStable"]):
            cands.append({"Hash": short_hash([r["feature"], r["session"], int(r["horizon"])]),
                          "Label": f"{r['feature']} · {r['session']} · {int(r['horizon'])} min",
                          "Group": r["group"],
                          "Why": f"Holm p {r['pHolm']:.3g}, IC {r['ic']:+.4f} (dev {r['icDev']:+.4f}, test {r['icTest']:+.4f}); "
                                 "nur Informationsgehalt, nach Kosten erst zu prüfen"})
    verdict = (f"{n_holm} von {len(T)} Merkmal-Horizont-Session-Tests mit Holm p < 0,05 (Informationsgehalt, keine Strategie)."
               if n_holm else f"Kein Merkmal überlebt Holm über {len(T)} Tests.")

    def clean(df):
        return [{k: (rnd(v, 5) if isinstance(v, (float, np.floating)) else (bool(v) if isinstance(v, np.bool_) else v))
                 for k, v in rec.items()} for rec in df.to_dict("records")]

    report = {
        "Id": "ALPHA-007",
        "Title": pre["Title"],
        "Prereg": {"Hypothesis": pre["Hypothesis"], "SearchSpace": pre["SearchSpace"], "MaxTrials": pre["MaxTrials"],
                   "Selection": pre["Selection"], "Validation": pre["Validation"], "RegisteredUtc": pre["RegisteredUtc"]},
        "Total": int(len(T)),
        "Done": int(len(T)),
        "Seconds": round(time.time() - t0, 1),
        "Verdict": verdict,
        "Summary": summary,
        "Sections": {
            "ic": clean(T),
            "top10": clean(top10),
            "quintiles": qrows,
            "catalog": pre["Catalog"],
            "counts": [{"tests": int(len(T)), "rawP05": n_raw, "bhQ05": n_bh, "holmP05": n_holm,
                        "bootstrap": B, "seed": seed, "rows": int(len(F)),
                        "sessionsWithMinuteGaps": bars.attrs.get("sessions_with_minute_gaps")}],
        },
        "Candidates": cands,
        "CreatedUtc": utc_now(),
        "DataVersion": DATA_VERSION,
        "Engine": ENGINE,
    }
    write_json(out / "ALPHA-007" / "report.json", report)
    print(json.dumps(summary, ensure_ascii=False, indent=1))
    print("seconds", round(time.time() - t0, 1))


if __name__ == "__main__":
    main()
