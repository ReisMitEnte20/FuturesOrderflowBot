"""Cboe: kostenlose Tageshistorie VIX/VXN (OHLC) von der Cboe-Seite 'VIX Historical Price Data'.

Aufruf: python fetch_cboe.py
"""
from __future__ import annotations

import io
import sys
from pathlib import Path

import pandas as pd
import requests

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import FREE_ROOT, USER_AGENT, write_dataset  # noqa: E402

URL = "https://cdn-api.cboe.com/api/global/us_indices/daily_prices/{sym}_History.csv"
SYMS = ["VIX", "VXN", "VIX9D", "VIX3M", "VVIX"]


def main() -> None:
    for sym in SYMS:
        url = URL.format(sym=sym)
        r = requests.get(url, headers={"User-Agent": USER_AGENT}, timeout=60)
        if r.status_code != 200 or not r.text.startswith("DATE"):
            print("FAIL", sym, r.status_code, r.text[:80])
            continue
        df = pd.read_csv(io.StringIO(r.text))
        df.columns = [c.strip().lower() for c in df.columns]
        df["date"] = pd.to_datetime(df["date"], format="%m/%d/%Y")
        df = df.set_index("date").sort_index()
        m = write_dataset(df, FREE_ROOT / "cboe" / f"{sym}.parquet", {
            "dataset_id": f"cboe_{sym}", "source": "Cboe Global Markets, VIX Historical Price Data (CSV)",
            "query": url, "timezone": "Handelstag (naiv); Schluss 16:15 ET", "class": "E",
            "adjustment": "keine (Index). VIX-Methodik 2003 umgestellt; Werte vor 22.09.2003 rueckgerechnet",
            "known_at_rule": "Schluss am Handelstag 16:15 ET bekannt",
            "license": "Cboe Website Terms https://www.cboe.com/about/legal/website-terms-of-use/ (keine Weiterverbreitung)",
        })
        print(sym, m["rows"], m["start"], m["end"])


if __name__ == "__main__":
    main()
