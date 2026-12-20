"""H4-D05R: fixed config (k=1.5 reversal, no stop) - single validation run + SPY cross-check if passed."""
import json, sys
from pathlib import Path
import numpy as np
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from engine.registry import Registry, fingerprint_frame
from experiments import daily_lab as L
from experiments.batch1_run import evaluate_config

def signals(df, k=1.5):
    prth = df["prev_rth"].to_numpy(); patr = np.r_[np.nan, df["atr_pct"].to_numpy()[:-1]]
    mask = np.abs(prth) > k * patr
    side = (-np.sign(np.nan_to_num(prth))).astype(int)
    return mask, side

def main():
    reg = Registry(); out = {}
    df = L.build_frame(); fp = fingerprint_frame(df[["o","h","l","c","ndx","vix"]])
    mask, side = signals(df)
    params = {"k": 1.5, "mode": "reversal", "stop": None}
    v = reg.run(lambda p: evaluate_config(df, "val", mask, side, None), hypothesis_id="H4-D05R", stage="validation",
                split="val", data_class="D", data_fp=fp, params=params)
    vp = bool(v["n"] and v["mean_2t"] > 0 and v["boot"]["p_le_0"] < 0.05 and v["p_ctrl"] < 0.10)
    out["val"] = v; out["val_passed"] = vp
    print("VAL", {k: v[k] for k in ("n","mean_1t","mean_2t","net_2t","ctrl_mean","p_ctrl","pf","no_best5")}, v["boot"], "passed", vp)
    if vp:
        q = L.load_yf_daily("SPY"); g = L.load_yf_daily("IDX_GSPC"); vx = L.load_yf_daily("IDX_VIX")
        sdf = L.frame_from(q, g, vx); sfp = fingerprint_frame(sdf[["o","h","l","c","ndx","vix"]])
        m2, s2 = signals(sdf)
        for split in ("dev", "val"):
            r = reg.run(lambda p, split=split: evaluate_config(sdf, split, m2, s2, None), hypothesis_id="H4-D05R-SPY",
                        stage="validation", split=split, data_class="D", data_fp=sfp, params=params)
            out[f"spy_{split}"] = r
            print("SPY", split, {k: r[k] for k in ("n","mean_1t","mean_2t","p_ctrl","pf")}, r["boot"])
    json.dump(out, open(Path(L.ROOT)/"runs"/"batch1"/"d05r.json","w"), indent=1, default=str)


if __name__ == "__main__":
    main()
