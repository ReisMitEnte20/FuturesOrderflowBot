"""Loader for the FOB ALPHA research export (MNQ, 1-minute bars + 1-minute footprints).

All timestamps are UTC (pandas tz-aware). Prices are in index points (MNQ tick = 0.25 points,
point value = 2.00 USD, tick value = 0.50 USD - see config/instruments). See DATA_DICTIONARY.md.

Usage:
    from fob_alpha_data import Export
    ex = Export("path/to/ALPHA_RESEARCH_EXPORT")
    bars = ex.bars()                       # all sessions
    ny = ex.bars(session="NewYork")
    fp = ex.footprint("NewYork:2026-03-02")  # price levels of one session
"""
from __future__ import annotations

import json
from pathlib import Path

import pandas as pd


class Export:
    def __init__(self, root: str | Path):
        self.root = Path(root)
        if not (self.root / "manifest.json").exists():
            raise FileNotFoundError(f"manifest.json not found in {self.root}")
        self.manifest = json.loads((self.root / "manifest.json").read_text(encoding="utf-8"))

    # ---------------------------------------------------------------- market data (full package only)
    def _need(self, rel: str) -> Path:
        p = self.root / rel
        if not p.exists():
            raise FileNotFoundError(f"{rel} is not part of this package (shareable package contains no raw market data)")
        return p

    def sessions(self) -> pd.DataFrame:
        return pd.read_parquet(self.root / "data" / "sessions.parquet")

    def bars(self, session: str | None = None, day: str | None = None) -> pd.DataFrame:
        df = pd.read_parquet(self._need("data/bars_1m.parquet"))
        if session:
            df = df[df["session"] == session]
        if day:
            df = df[df["day"] == day]
        return df.reset_index(drop=True)

    def footprint(self, session_id: str | None = None) -> pd.DataFrame:
        p = self._need("data/footprint_levels.parquet")
        if session_id is None:
            return pd.read_parquet(p)
        return pd.read_parquet(p, filters=[("session_id", "==", session_id)]).reset_index(drop=True)

    def volume_profiles(self, session_id: str | None = None) -> pd.DataFrame:
        p = self._need("data/volume_profiles.parquet")
        if session_id is None:
            return pd.read_parquet(p)
        return pd.read_parquet(p, filters=[("session_id", "==", session_id)]).reset_index(drop=True)

    # ---------------------------------------------------------------- reference (both packages)
    def signals(self) -> pd.DataFrame:
        return pd.read_parquet(self.root / "reference" / "signals_reference.parquet")

    def trades(self, name: str = "trades_br0_fee050_slip1") -> pd.DataFrame:
        return pd.read_parquet(self.root / "reference" / f"{name}.parquet")

    def lucid_accounts(self) -> pd.DataFrame:
        return pd.read_parquet(self.root / "reference" / "lucid_accounts_flex_3mnq.parquet")

    def config(self, rel: str) -> dict:
        return json.loads((self.root / "config" / rel).read_text(encoding="utf-8"))
