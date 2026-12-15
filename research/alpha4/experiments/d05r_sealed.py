"""H4-D05R sealed test (single opening, logged)."""
import json, sys
from pathlib import Path
import numpy as np
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from engine.registry import Registry, fingerprint_frame, config_hash
from experiments import daily_lab as L
from experiments.batch1_run import evaluate_config
from experiments.d05r_run import signals  # noqa  (re-runs val from cache only)

reg = Registry()
df = L.build_frame(); fp = fingerprint_frame(df[["o","h","l","c","ndx","vix"]])
mask, side = signals(df)
params = {"k": 1.5, "mode": "reversal", "stop": None}
ch = config_hash("H4-D05R", "sealed", "sealed", params, fp)
if reg.get(ch) is None:
    reg.open_sealed("H4-D05R", ch, "einmalige Oeffnung 2022-01-01..2026-12-13 nach bestandener Validierung + SPY-Querpruefung")
r = reg.run(lambda p: evaluate_config(df, "sealed", mask, side, None), hypothesis_id="H4-D05R", stage="sealed",
            split="sealed", data_class="D", data_fp=fp, params=params)
passed = bool(r["n"] and r["net_2t"] > 0)
print({k: r[k] for k in ("n","mean_1t","mean_2t","net_1t","net_2t","net_3t","net_5t","ctrl_mean","p_ctrl","pf","maxdd","no_best5","halves_same_sign")}, r["boot"], "SEALED_PASSED", passed)
json.dump({"sealed": r, "passed": passed}, open(Path(L.ROOT)/"runs"/"batch1"/"d05r_sealed.json","w"), indent=1, default=str)
