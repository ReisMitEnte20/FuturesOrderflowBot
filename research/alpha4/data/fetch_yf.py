"""yfinance: Tiefenprobe + Download (Tages- und Intraday-Historie).

Aufruf: python fetch_yf.py [--probe-only]
Schreibt nach F:/FOB-Alpha/alpha4/data/free/yfinance/<interval>/<symbol>.parquet (+ .manifest.json)
und die Tiefenprobe nach F:/FOB-Alpha/alpha4/data/free/yfinance/probe.json.
"""
from __future__ import annotations

import json
import sys
import time
from datetime import datetime, timedelta, timezone

import pandas as pd

sys.path.insert(0, str(__import__("pathlib").Path(__file__).resolve().parent))
from common import DATA_ROOT, FREE_ROOT, assert_budget, now_utc_iso, safe_name, write_dataset  # noqa: E402

import yfinance as yf  # noqa: E402

_CACHE = DATA_ROOT / "yfcache"
_CACHE.mkdir(parents=True, exist_ok=True)
yf.set_tz_cache_location(str(_CACHE))
try:  # yfinance >= 0.2.5x: Cookie-/ISIN-Cache ebenfalls umbiegen
    yf.cache.set_cache_location(str(_CACHE))
except Exception:
    pass

OUT = FREE_ROOT / "yfinance"

FUTURES = ["NQ=F", "MNQ=F", "ES=F", "MES=F", "ZN=F", "ZB=F"]
INDICES = ["^NDX", "^GSPC", "^VIX", "^VXN", "^TNX", "DX-Y.NYB", "^RUT"]
ETFS = ["QQQ", "SPY", "IWM", "XLK", "SMH", "SOXX"]
# Top-10 Nasdaq-100 nach Gewicht (Stand Abruf, NICHT point-in-time -> Survivorship-Bias)
COMPONENTS = ["AAPL", "MSFT", "NVDA", "AMZN", "GOOGL", "META", "AVGO", "TSLA", "COST", "NFLX"]
ALL = FUTURES + INDICES + ETFS + COMPONENTS
INTRADAY_SAVE = ["NQ=F", "MNQ=F", "ES=F", "QQQ", "SPY", "^VIX"]
INTRADAY = {"1h": "730d", "30m": "60d", "15m": "60d", "5m": "60d"}


def klass(sym: str) -> str:
    if sym == "MNQ=F":
        return "B"  # ACHTUNG: Yahoo-Endloskontrakt, unadjustiert; Tages-/Intradaybars, keine Ticks
    if sym == "NQ=F":
        return "C"
    if sym in ("ES=F", "MES=F", "^NDX", "QQQ", "SPY", "^GSPC", "^RUT", "IWM", "XLK", "SMH", "SOXX") or sym in COMPONENTS:
        return "D"
    return "E"


def adjustment(sym: str) -> str:
    if sym.endswith("=F"):
        return ("Yahoo-Endloskontrakt (Front, Roll durch Yahoo, Zeitpunkt undokumentiert), NICHT back-adjusted: "
                "Roll-Spruenge sind echte Preisdifferenzen zwischen Kontrakten")
    if sym.startswith("^") or sym == "DX-Y.NYB":
        return "Index, keine Adjustierung"
    return ("Close = split-adjustiert (Yahoo), Adj Close = split+dividendenadjustiert, rueckwirkend neu berechnet "
            "(nicht point-in-time); Dividends/Stock Splits-Spalten enthalten")


def known_at_rule(sym: str, interval: str) -> str:
    if interval != "1d":
        return "Bar-Start-Label (Yahoo); bekannt erst bei Bar-Ende = ts + Intervall"
    if sym.endswith("=F"):
        return "Tagesbar (CME-Handelstag 18:00-17:00 ET); Close/Settlement erst ab 17:00 ET am Bar-Datum bekannt"
    if sym == "^VIX" or sym == "^VXN":
        return "Tagesschluss ab 16:15 ET am Bar-Datum bekannt"
    return "Tagesschluss ab 16:00 ET am Bar-Datum bekannt (Adj Close nie point-in-time)"


def _norm(df: pd.DataFrame, intraday: bool) -> pd.DataFrame:
    if df is None or df.empty:
        return pd.DataFrame()
    df = df.copy()
    df.columns = [str(c) for c in df.columns]
    idx = pd.DatetimeIndex(df.index)
    if intraday:
        if idx.tz is None:
            idx = idx.tz_localize("UTC")
        df.index = idx.tz_convert("UTC")
        df.index.name = "ts_utc"
        df["ts_et"] = df.index.tz_convert("America/New_York").strftime("%Y-%m-%d %H:%M:%S%z")
    else:
        if idx.tz is not None:
            idx = idx.tz_localize(None)
        df.index = idx.normalize()
        df.index.name = "date"
    df = df[~df.index.duplicated(keep="last")].sort_index()
    return df


def hist(sym: str, **kw) -> pd.DataFrame:
    for attempt in range(3):
        try:
            return yf.Ticker(sym).history(auto_adjust=False, actions=True, raise_errors=False, **kw)
        except Exception as e:  # Rate-Limit o.ae.
            print(f"  {sym} {kw}: {e}; retry {attempt}")
            time.sleep(5 * (attempt + 1))
    return pd.DataFrame()


def fetch_1m(sym: str) -> pd.DataFrame:
    end = datetime.now(timezone.utc)
    start = end - timedelta(days=29)
    parts = []
    s = start
    while s < end:
        e = min(s + timedelta(days=7), end)
        parts.append(_norm(hist(sym, interval="1m", start=s, end=e), True))
        s = e
        time.sleep(0.5)
    parts = [p for p in parts if not p.empty]
    if not parts:
        return pd.DataFrame()
    df = pd.concat(parts)
    return df[~df.index.duplicated(keep="last")].sort_index()


def summarize(df: pd.DataFrame) -> dict:
    if df.empty:
        return {"rows": 0}
    return {"rows": int(len(df)), "first": str(df.index.min()), "last": str(df.index.max())}


def save(df: pd.DataFrame, sym: str, interval: str, query: str) -> dict:
    path = OUT / interval / f"{safe_name(sym)}.parquet"
    tz = "UTC-Index (Quelle: Exchange-TZ America/New_York bzw. America/Chicago), ts_et-Spalte" if interval != "1d" \
        else "Datum = Handelstag der Boerse (naiv, ohne Uhrzeit)"
    return write_dataset(df, path, {
        "dataset_id": f"yf_{safe_name(sym)}_{interval}",
        "source": "Yahoo Finance via yfinance 1.8 (inoffizielle API)",
        "query": query, "symbol": sym, "interval": interval, "timezone": tz,
        "class": klass(sym), "adjustment": adjustment(sym), "known_at_rule": known_at_rule(sym, interval),
        "license": "Yahoo Terms of Service (https://legal.yahoo.com/us/en/yahoo/terms/otos/index.html): nur persoenliche Nutzung, keine Weitergabe",
    })


def main(probe_only: bool = False) -> None:
    assert_budget()
    probe = {"retrieved_at_utc": now_utc_iso(), "symbols": {}}
    for sym in ALL:
        print(sym)
        rec = {}
        d = _norm(hist(sym, period="max", interval="1d"), False)
        rec["1d"] = summarize(d)
        if not probe_only and not d.empty:
            save(d, sym, "1d", f"Ticker('{sym}').history(period='max', interval='1d', auto_adjust=False, actions=True)")
        for iv, per in INTRADAY.items():
            x = _norm(hist(sym, period=per, interval=iv), True)
            rec[iv] = summarize(x)
            if sym in INTRADAY_SAVE and not probe_only and not x.empty:
                save(x, sym, iv, f"Ticker('{sym}').history(period='{per}', interval='{iv}', auto_adjust=False)")
            time.sleep(0.3)
        if sym in INTRADAY_SAVE and not probe_only:
            m1 = fetch_1m(sym)
            if not m1.empty:
                save(m1, sym, "1m", f"Ticker('{sym}').history(interval='1m', start/end in 7-Tage-Stuecken ueber 29 Tage)")
        else:
            m1 = _norm(hist(sym, period="7d", interval="1m"), True)
        rec["1m"] = summarize(m1)
        # Tiefentest: 1m aelter als 30 Tage? (erwartet: leer/Fehler)
        old = _norm(hist(sym, interval="1m", start=datetime.now(timezone.utc) - timedelta(days=40),
                         end=datetime.now(timezone.utc) - timedelta(days=33)), True)
        rec["1m_older_than_30d"] = summarize(old)
        probe["symbols"][sym] = rec
        print("  ", {k: (v.get("first"), v.get("rows")) for k, v in rec.items()})
    OUT.mkdir(parents=True, exist_ok=True)
    with open(OUT / "probe.json", "w", encoding="utf-8") as f:
        json.dump(probe, f, indent=2)


if __name__ == "__main__":
    main(probe_only="--probe-only" in sys.argv)
