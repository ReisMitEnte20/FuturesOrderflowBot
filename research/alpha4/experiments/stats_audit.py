"""ALPHA IV statistical audit: Deflated Sharpe (Bailey/Lopez de Prado), White Reality Check, Hansen SPA, effective n.

N for DSR: ALPHA IV registry configs + the ~18,530 configurations already consumed on the 448 sessions (prior_tried.json).
That N is deliberately conservative; it is applied to P0 (which lives on those sessions) and reported for D05R both with
the ALPHA IV-only count and with the full count. Output: F:/FOB-Alpha/alpha4/runs/audit/stats_audit.json
"""
import csv, json, sqlite3, sys
from collections import defaultdict
from pathlib import Path
import numpy as np
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from stats import robust
from experiments import daily_lab as L
from experiments.d05r_run import signals

OUT = Path(L.ROOT) / "runs" / "audit"
REF = Path("F:/FOB-Alpha/export-staging/reference")
PRIOR = json.load(open(Path(__file__).with_name("prior_tried.json"), encoding="utf-8"))
N_PRIOR = int(PRIOR.get("recommended_N_for_dsr") or PRIOR.get("consumed_configs_on_448", {}).get("recommended_N_for_dsr", 18500))


def registry_count() -> int:
    con = sqlite3.connect(str(Path(L.ROOT) / "state" / "experiments.sqlite"))
    try:
        return int(con.execute("select count(*) from experiments").fetchone()[0])
    finally:
        con.close()


def dsr_block(x, n_a4, label):
    x = np.asarray(x, float)
    out = {"label": label, "n_obs": int(len(x)), "mean": float(x.mean()) if len(x) else None,
           "sharpe_per_obs": robust.sharpe(x) if len(x) > 2 else None, "eff_n": robust.effective_n(x) if len(x) > 5 else None,
           "psr_vs_0": robust.probabilistic_sharpe(x, 0.0) if len(x) > 2 else None}
    for tag, N in (("alpha4_only", n_a4), ("with_prior", n_a4 + N_PRIOR)):
        out[f"dsr_{tag}"] = robust.deflated_sharpe(x, N) if len(x) > 2 else None
    return out


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    n_a4 = registry_count()
    res = {"n_alpha4_registry": n_a4, "n_prior": N_PRIOR, "note": __doc__}

    # --- H4-D05R per split (trade days only, 2 ticks)
    df = L.build_frame()
    mask, side = signals(df)
    pnl2 = L.day_pnl(df, np.where(mask, side, 0), None, L.Exec(slip_ticks=2.0))
    res["D05R"] = {}
    for split in ("dev", "val", "sealed"):
        m = L.split_mask(df, split) & mask
        res["D05R"][split] = dsr_block(pnl2[m], n_a4, f"H4-D05R {split} (2 Ticks)")

    # --- White RC + Hansen SPA over the full H4-D05 family (12 configs) on dev and val, daily series incl. zero days
    for split in ("dev", "val"):
        sm = L.split_mask(df, split)
        prth = df["prev_rth"].to_numpy(); patr = np.r_[np.nan, df["atr_pct"].to_numpy()[:-1]]
        cols = []
        for k in (1.0, 1.5, 2.0):
            mk = np.abs(prth) > k * patr
            for sgn in (-1, 1):
                sd = np.where(mk, (sgn * np.sign(np.nan_to_num(prth))).astype(int), 0)
                for st in (None, 1.0):
                    cols.append(L.day_pnl(df, sd, st, L.Exec(slip_ticks=2.0))[sm])
        perf = np.nan_to_num(np.column_stack(cols))
        res[f"D05_family_{split}"] = {"white_rc": robust.white_reality_check(perf), "hansen_spa": robust.hansen_spa(perf)}

    # --- P0 (B/R0) daily ledger 2026 (class B/F), 1 tick, 1 contract
    daily = defaultdict(float)
    for r in csv.DictReader(open(REF / "trades_br0_fee050_slip1.csv", encoding="utf-8")):
        daily[r["day"]] += float(r["net_usd_1c"])
    days = sorted({r["day"] for r in csv.DictReader(open(REF / "sessions_levels.csv", encoding="utf-8"))})
    p0 = np.array([daily.get(d, 0.0) for d in days])
    res["P0_daily"] = dsr_block(p0, n_a4, "P0 B/R0 je Sessiontag (1 Tick, 1 MNQ, inkl. Nulltage)")
    res["P0_daily"]["boot"] = robust.block_bootstrap_mean(p0, reps=10_000)

    with open(OUT / "stats_audit.json", "w", encoding="utf-8") as f:
        json.dump(res, f, indent=1, default=str, ensure_ascii=False)
    short = {k: ({s: {"n": v[s]["n_obs"], "sr": v[s]["sharpe_per_obs"], "psr": v[s]["psr_vs_0"],
                      "dsr_a4": v[s]["dsr_alpha4_only"]["dsr"], "dsr_all": v[s]["dsr_with_prior"]["dsr"]} for s in v}
                 if k == "D05R" else v) for k, v in res.items() if k not in ("note",)}
    print(json.dumps(short, indent=1, default=str))


if __name__ == "__main__":
    main()
