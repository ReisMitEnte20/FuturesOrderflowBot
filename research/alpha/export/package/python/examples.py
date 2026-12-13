"""Examples for the FOB ALPHA research export. Run from the python/ folder: python examples.py --root .."""
import argparse
import sys
from pathlib import Path

import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parent))
from fob_alpha_data import Export  # noqa: E402

ap = argparse.ArgumentParser()
ap.add_argument("--root", default="..")
ex = Export(ap.parse_args().root)

# 1) Sessions and data quality
s = ex.sessions()
print(s.groupby("session")[["bars", "clean"]].agg({"bars": "count", "clean": "mean"}))

# 2) 1-minute bars of one New York session, with delta from the footprint
ny = ex.bars(session="NewYork", day="2026-03-02")
print(ny[["t_open_utc", "open", "high", "low", "close", "volume", "fp_delta"]].head())

# 3) Footprint price levels of the first minute
fp = ex.footprint("NewYork:2026-03-02")
first = fp[fp["t_open_utc"] == fp["t_open_utc"].min()]
print(first.head(10))

# 4) Session volume profile and its point of control (raw price, before the 4-tick zone grid used by V1)
vp = ex.volume_profiles("NewYork:2026-03-02")
print("POC", vp.loc[vp["volume"].idxmax(), "price"])

# 5) Reference trades of B/R0 (1 MNQ, 0.50 USD per side, 1 tick slippage): net by direction and session
t = ex.trades("trades_br0_fee050_slip1")
print(t.groupby(["session", "long"])["net_usd_1c"].agg(["count", "sum"]))

# 6) Lucid account outcomes (LucidFlex 50K, 3 MNQ fixed) - share passed by day 60
acc = ex.lucid_accounts()
print(acc.groupby("model")["status_d60"].value_counts())
