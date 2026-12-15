"""Einheitliche Lade-API fuer ALPHA-IV-Daten.

Alle Funktionen liefern einen DataFrame mit
  - tz-aware UTC-Index `ts_utc` (Tagesbars: Schlusszeitpunkt; FRED: Beobachtungsdatum 00:00 UTC; Events: Veroeffentlichung)
  - Spalte `ts_et` (Ortszeit New York, Text mit Offset) und `known_at_utc` (ab wann der Wert bekannt ist)
  - df.attrs: dataset_id, class (A-F), class_doc, known_at_rule, reserved_from, reserved_rows_excluded, source, license
Reservierte Forward-Daten (Handelstag >= RESERVED_FROM) werden standardmaessig ENTFERNT (include_reserved=False).

Hinweis: Ein QQQ-/NDX-Backtest ist kein MNQ-Backtest (andere Handelszeiten, kein Overnight bei Kassa, keine Rolls,
keine Futures-Kosten/Tickgroesse). Klasse im Attribut beachten.
"""
from __future__ import annotations

import sys
from pathlib import Path

import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parent))
import dq  # noqa: E402
from common import CLASS_DOC, FREE_ROOT, RESERVED_FROM, read_manifest, safe_name  # noqa: E402

ET = "America/New_York"

FRED_RULE = {
    "VIXCLS": "fred_next_bday", "VXNCLS": "fred_next_bday", "DGS10": "fred_next_bday", "DGS2": "fred_next_bday",
    "DGS3MO": "fred_next_bday", "T10Y2Y": "fred_next_bday", "T10Y3M": "fred_next_bday", "T10YIE": "fred_next_bday",
    "NASDAQ100": "fred_next_bday", "NASDAQCOM": "fred_next_bday", "SP500": "fred_next_bday",
    "DCOILWTICO": "fred_next_bday", "USEPUINDXD": "fred_next_bday", "DTWEXBGS": "weekly_h10",
    "DFF": "dff_next_bday", "RRPONTSYD": "same_day_1315", "ICSA": "weekly_claims", "CCSA": "weekly_claims",
    "NFCI": "weekly_nfci", "STLFSI4": "weekly_stlfsi", "WALCL": "weekly_h41",
    "CPIAUCSL": "monthly_release", "PAYEMS": "monthly_release", "UNRATE": "monthly_release",
}
MONTHLY_EVENTS = {"CPIAUCSL": "cpi", "PAYEMS": "nfp", "UNRATE": "nfp"}


def _read(path: Path) -> tuple[pd.DataFrame, dict]:
    if not path.exists():
        raise FileNotFoundError(f"Datensatz fehlt: {path}")
    return pd.read_parquet(path), read_manifest(path)


def _finish(df: pd.DataFrame, man: dict, rule: str, reserved_mask: pd.Series, include_reserved: bool) -> pd.DataFrame:
    n_res = int(reserved_mask.sum())
    if not include_reserved:
        df = df.loc[~reserved_mask.values]
    df.index.name = "ts_utc"
    if "ts_et" not in df.columns or df["ts_et"].isna().any():
        df["ts_et"] = df.index.tz_convert(ET).strftime("%Y-%m-%d %H:%M:%S%z")
    df.attrs.update({
        "dataset_id": man.get("dataset_id"), "class": man.get("class"),
        "class_doc": CLASS_DOC.get(man.get("class"), ""), "known_at_rule": rule,
        "known_at_rule_doc": dq.KNOWN_AT_RULES.get(rule, man.get("known_at_rule")),
        "reserved_from": RESERVED_FROM, "include_reserved": include_reserved,
        "reserved_rows_excluded": 0 if include_reserved else n_res, "reserved_rows_total": n_res,
        "source": man.get("source"), "license": man.get("license"), "adjustment": man.get("adjustment"),
        "file": man.get("file"), "sha256": man.get("sha256"),
    })
    return df


def _daily_rule(symbol: str, source: str) -> str:
    if symbol.endswith("=F"):
        return "futures_daily_close"
    if source == "cboe" or symbol.lstrip("^") in ("VIX", "VXN", "VIX9D", "VIX3M", "VVIX"):
        return "vol_index_close"
    return "cash_daily_close"


def load_daily(symbol: str, source: str = "yfinance", include_reserved: bool = False) -> pd.DataFrame:
    """Tagesbars. source='yfinance' (Symbol wie 'NQ=F', '^VIX', 'QQQ') oder 'cboe' ('VIX', 'VXN', ...)."""
    if source == "cboe":
        path = FREE_ROOT / "cboe" / f"{symbol.lstrip('^').upper()}.parquet"
    else:
        path = FREE_ROOT / "yfinance" / "1d" / f"{safe_name(symbol)}.parquet"
    df, man = _read(path)
    dates = pd.DatetimeIndex(df.index).normalize()
    rule = _daily_rule(symbol, source)
    ts = dq.known_at(dates, rule)
    df = df.copy()
    df.insert(0, "date", dates)
    df.index = ts
    df["known_at_utc"] = ts
    reserved = pd.Series(dates >= pd.Timestamp(RESERVED_FROM))
    return _finish(df, man, rule, reserved, include_reserved)


def load_intraday(symbol: str, interval: str, source: str = "yfinance", include_reserved: bool = False,
                  drop_nat: bool = True) -> pd.DataFrame:
    """Intraday-Bars. source='yfinance' (1m/5m/15m/30m/1h) oder 'kaggle' (NQ 1m 2022-2025, Klasse C mit Vorbehalt)."""
    if source == "kaggle":
        if interval != "1m" or symbol.upper().lstrip("^").split("=")[0] != "NQ":
            raise ValueError("kaggle-Quelle: nur NQ 1m")
        path = FREE_ROOT / "kaggle" / "tgtanalytics_nq_1m" / "NQ_1m_2022_2025.parquet"
        rule, td = "bar_end", "1m"  # konservativ: Label + 1 min
    else:
        path = FREE_ROOT / "yfinance" / interval / f"{safe_name(symbol)}.parquet"
        rule = "bar_end"
        td = f"{int(interval[:-1]) * 60}m" if interval.endswith("h") else interval
    df, man = _read(path)
    df = df.copy()
    n_nat = int(pd.DatetimeIndex(df.index).isna().sum())
    if drop_nat and n_nat:
        df = df[~pd.DatetimeIndex(df.index).isna()]
    df["known_at_utc"] = dq.known_at(df.index, rule, interval=td)
    reserved = pd.Series(dq.trading_day(df.index) >= pd.Timestamp(RESERVED_FROM))
    out = _finish(df, man, rule, reserved, include_reserved)
    out.attrs["nat_rows_dropped"] = n_nat if drop_nat else 0
    return out


def load_events(kind: str, include_reserved: bool = False) -> pd.DataFrame:
    """kind in {'fomc', 'cpi', 'nfp'}; Index = Veroeffentlichungszeitpunkt (UTC)."""
    df, man = _read(FREE_ROOT / "events" / f"{kind}.parquet")
    df = df.copy()
    df["known_at_utc"] = df.index
    reserved = pd.Series(df.index.tz_convert(ET).tz_localize(None).normalize() >= pd.Timestamp(RESERVED_FROM))
    return _finish(df, man, "event_time", reserved, include_reserved)


def load_fred(series: str, first_release: bool = False, include_reserved: bool = False) -> pd.DataFrame:
    """FRED-Serie (aktueller Vintage) oder ALFRED-Erstveroeffentlichung (first_release=True, nur PAYEMS/CPIAUCSL).

    known_at_utc folgt FRED_RULE; Monatswerte ueber die Release-Tabelle (load_events).
    """
    if first_release:
        df, man = _read(FREE_ROOT / "alfred" / f"{series}_first_release.parquet")
        df = df[df["status"] == "new_observation"].copy()
        vint = pd.DatetimeIndex(df.index)
        df["vintage_date"] = vint
        df["known_at_utc"] = dq.known_at(vint, "cash_daily_close") - pd.Timedelta(hours=7, minutes=30)  # 08:30 ET
        df.index = pd.DatetimeIndex(pd.to_datetime(df["obs_date"])).tz_localize("UTC")
        reserved = pd.Series(vint >= pd.Timestamp(RESERVED_FROM))
        return _finish(df, man, "monthly_release", reserved, include_reserved)
    df, man = _read(FREE_ROOT / "fred" / f"{series}.parquet")
    df = df.copy()
    dates = pd.DatetimeIndex(df.index).normalize()
    rule = FRED_RULE.get(series, "fred_next_bday")
    events = None
    if rule == "monthly_release":
        try:
            events = load_events(MONTHLY_EVENTS[series], include_reserved=True)
        except FileNotFoundError:
            events = None
    df["known_at_utc"] = dq.known_at(dates, rule, events=events)
    df.index = dates.tz_localize("UTC")
    reserved = pd.Series(dates >= pd.Timestamp(RESERVED_FROM))
    return _finish(df, man, rule, reserved, include_reserved)


def as_of(df: pd.DataFrame, ts_utc) -> pd.DataFrame:
    """Nur Zeilen, die zum Zeitpunkt ts_utc bereits bekannt waren (known_at_utc <= ts)."""
    t = pd.Timestamp(ts_utc)
    t = t.tz_localize("UTC") if t.tzinfo is None else t.tz_convert("UTC")
    return df[df["known_at_utc"] <= t]
