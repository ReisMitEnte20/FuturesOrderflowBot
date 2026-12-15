"""Tests fuer dq.py und loaders.py (synthetische Daten, kein Netz). Aufruf: pytest research/alpha4/data/test_dq.py"""
from __future__ import annotations

import sys
from pathlib import Path

import numpy as np
import pandas as pd
import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent))
import dq  # noqa: E402


def bars(start, periods, freq="1min", tz="UTC", price=100.0):
    idx = pd.date_range(start, periods=periods, freq=freq, tz=tz)
    p = price + np.arange(periods) * 0.25
    return pd.DataFrame({"Open": p, "High": p + 0.5, "Low": p - 0.5, "Close": p + 0.25,
                         "Volume": np.arange(periods) % 7 + 10}, index=idx)


def by_check(results, name):
    return next(r for r in results if r["check"] == name)


# --- Index / Duplikate --------------------------------------------------------------------------

def test_duplicate_timestamps_detected():
    df = bars("2024-01-02 14:30", 5)
    df = pd.concat([df, df.iloc[[2]]]).sort_index()
    r = dq.check_index(df)
    assert by_check(r, "duplicate_timestamps")["status"] == "FAIL"
    assert by_check(r, "duplicate_timestamps")["n"] == 1


def test_non_monotonic_detected():
    df = bars("2024-01-02 14:30", 5).iloc[[0, 2, 1, 3, 4]]
    assert by_check(dq.check_index(df), "monotonic")["status"] == "FAIL"


def test_duplicate_trades():
    t = pd.DataFrame({"price": [1.0, 1.0, 1.25], "qty": [1, 1, 2], "side": ["B", "B", "S"]},
                     index=pd.DatetimeIndex(["2024-01-02 10:00:00"] * 2 + ["2024-01-02 10:00:01"], name="t"))
    assert dq.check_duplicate_trades(t)["n"] == 1


# --- OHLC / Tick / Volumen ------------------------------------------------------------------------

def test_ohlc_inconsistency_and_nonpositive():
    df = bars("2024-01-02 14:30", 4)
    df.iloc[1, df.columns.get_loc("High")] = df.iloc[1]["Low"] - 1
    df.iloc[2, df.columns.get_loc("Low")] = -1
    r = dq.check_ohlc(df)
    assert by_check(r, "ohlc_consistency")["n"] >= 1
    assert by_check(r, "nonpositive_price")["n"] == 1


def test_tick_grid():
    df = bars("2024-01-02 14:30", 10)
    assert dq.check_tick_grid(df, 0.25)["status"] == "OK"
    df.iloc[3, 0] = 100.1
    r = dq.check_tick_grid(df, 0.25)
    assert r["n"] == 1 and r["status"] in ("WARN", "FAIL")


def test_volume_checks():
    df = bars("2024-01-02 14:30", 100)
    df.iloc[60, df.columns.get_loc("Volume")] = 10_000
    df.iloc[70, df.columns.get_loc("Volume")] = -5
    r = dq.check_volume(df)
    assert by_check(r, "negative_volume")["n"] == 1
    assert by_check(r, "volume_spikes")["n"] >= 1


def test_repeated_volume_flag():
    df = bars("2024-01-02", 5, freq="1D", tz=None)
    df["Volume"] = [5, 7, 7, 8, 9]
    assert by_check(dq.check_volume(df), "repeated_volume")["n"] == 1


# --- DST ----------------------------------------------------------------------------------------

@pytest.mark.parametrize("year,us_start,us_end", [(2024, "2024-03-10", "2024-11-03"), (2026, "2026-03-08", "2026-11-01")])
def test_us_dst_bounds(year, us_start, us_end):
    s, e = dq.us_dst_bounds(year)
    assert str(s.date()) == us_start and str(e.date()) == us_end


@pytest.mark.parametrize("year,eu_start,eu_end", [(2024, "2024-03-31", "2024-10-27"), (2026, "2026-03-29", "2026-10-25")])
def test_eu_dst_bounds(year, eu_start, eu_end):
    s, e = dq.eu_dst_bounds(year)
    assert str(s.date()) == eu_start and str(e.date()) == eu_end


def test_london_ny_offset_four_hours_in_divergence_weeks():
    assert dq.london_ny_offset_hours("2026-03-16 12:00") == 4.0   # US schon Sommerzeit, EU noch nicht
    assert dq.london_ny_offset_hours("2026-10-28 12:00") == 4.0   # EU schon Winterzeit, US noch nicht
    assert dq.london_ny_offset_hours("2026-07-01 12:00") == 5.0
    assert dq.london_ny_offset_hours("2026-12-01 12:00") == 5.0


def test_divergence_windows_2026():
    w = dq.dst_divergence_windows(2026)
    assert [(str(a.date()), str(b.date())) for a, b in w] == [("2026-03-08", "2026-03-29"), ("2026-10-25", "2026-11-01")]


def test_check_dst_counts_bars():
    df = bars("2026-03-16 13:30", 30)
    r = dq.check_dst(df)
    assert r["n"] == 30 and r["details"]["windows"]


def test_rth_open_timezone_check():
    # Sommer 13:30 UTC = 09:30 ET, Winter 14:30 UTC = 09:30 ET -> beide OK
    a = bars("2024-07-01 13:30", 5, freq="5min")
    b = bars("2024-12-02 14:30", 5, freq="5min")
    assert dq.check_rth_open_et(pd.concat([a, b]))["status"] == "OK"
    # falsch lokalisiert (ET-Zeiten als UTC gespeichert)
    c = bars("2024-07-02 09:30", 5, freq="5min")
    assert dq.check_rth_open_et(pd.concat([a, c]))["n"] == 1


# --- Kalender / Feiertage -------------------------------------------------------------------------

def test_daily_calendar_missing_and_holiday():
    days = pd.bdate_range("2026-11-23", "2026-11-30")  # enthaelt Thanksgiving 26.11.
    df = bars("2026-11-23", len(days), freq="1D", tz=None)
    df.index = days
    df = df.drop(pd.Timestamp("2026-11-24"))
    r = dq.check_daily_calendar(df, "XNYS")
    assert by_check(r, "missing_trading_days")["n"] == 1
    assert by_check(r, "bars_on_non_sessions")["n"] == 1  # Thanksgiving


def test_expected_bars_cme_early_close_and_good_friday():
    full = dq.expected_bars("CMES", "2026-11-25", "2026-11-25", 1)
    early = dq.expected_bars("CMES", "2026-11-26", "2026-11-26", 1)  # Thanksgiving Fruehschluss
    gf = dq.expected_bars("CMES", "2026-04-03", "2026-04-03", 1)     # Karfreitag geschlossen
    assert len(full) == 23 * 60
    assert len(early) < len(full)
    assert len(gf) == 0


def test_intraday_coverage_missing_minutes():
    idx = dq.expected_bars("XNYS", "2024-03-05", "2024-03-08", 5)
    df = bars("2024-03-05", len(idx), freq="5min")
    df.index = idx
    df = df.drop(df.index[100:110])
    r = dq.check_intraday_coverage(df, "XNYS", 5)
    assert by_check(r, "missing_bars")["n"] == 10


def test_cme_maintenance_bars_flagged():
    idx = dq.expected_bars("CMES", "2024-03-05", "2024-03-08", 60)
    df = bars("2024-03-05", len(idx), freq="60min")
    df.index = idx
    extra = bars("2024-03-06 21:00", 1, freq="60min")  # 17:00 ET Winter = 22:00 UTC; Sommer 21:00 UTC
    extra.index = pd.DatetimeIndex([pd.Timestamp("2024-03-06 17:00", tz="America/New_York").tz_convert("UTC")])
    r = dq.check_intraday_coverage(pd.concat([df, extra]).sort_index(), "CMES", 60)
    assert by_check(r, "bars_in_cme_maintenance_17et")["n"] == 1


# --- Rolls ----------------------------------------------------------------------------------------

def test_roll_dates():
    r = dq.cme_roll_dates(2026, 2026)
    assert [str(d.date()) for d in r] == ["2026-03-12", "2026-06-11", "2026-09-10", "2026-12-10"]


def test_roll_jump_detected_against_proxy():
    days = pd.bdate_range("2025-01-02", "2025-12-31")
    rng = np.random.default_rng(1)
    ret = rng.normal(0, 0.01, len(days))
    proxy = pd.DataFrame({"Close": 100 * np.exp(np.cumsum(ret))}, index=days)
    fut_ret = ret + rng.normal(0, 0.0005, len(days))
    roll_day = days.get_indexer([pd.Timestamp("2025-06-12")])[0]
    fut_ret[roll_day] += 0.012  # Kontraktwechsel: Basis-Sprung
    fut = pd.DataFrame({"Close": 100 * np.exp(np.cumsum(fut_ret))}, index=days)
    r = dq.check_roll_jumps(fut, proxy)
    assert r["details"]["outliers_near_roll"] >= 1
    assert "2025-06-12" in r["details"]["sample_near_roll"]


# --- ETF / Makro / Events / Reservierung --------------------------------------------------------

def test_corporate_actions_unexplained_jump():
    df = bars("2024-01-02", 6, freq="1D", tz=None)
    df["Dividends"] = [0, 0, 0.5, 0, 0, 0]
    df["Stock Splits"] = [0, 0, 0, 0, 0, 0]
    df.loc[df.index[4:], "Close"] = df["Close"].iloc[4:] * 0.5  # dauerhafter Sprung ohne Split
    r = dq.check_corporate_actions(df)
    assert by_check(r, "dividends")["n"] == 1
    assert by_check(r, "unexplained_jumps_25pct")["n"] == 1


def test_macro_gaps_and_vintage_warning():
    idx = pd.date_range("2024-01-01", periods=10, freq="MS").delete(4)
    df = pd.DataFrame({"value": np.arange(9.0)}, index=idx)
    r = dq.check_macro(df, "M")
    assert by_check(r, "frequency_gaps")["n"] == 1
    assert by_check(r, "vintage")["status"] == "WARN"


def test_events_nfp_weekday():
    idx = pd.DatetimeIndex([pd.Timestamp("2024-01-05 08:30", tz="America/New_York"),
                            pd.Timestamp("2024-02-02 08:30", tz="America/New_York"),
                            pd.Timestamp("2024-03-07 08:30", tz="America/New_York")]).tz_convert("UTC")
    ev = pd.DataFrame({"time_source": ["x"] * 3}, index=idx)
    assert by_check(dq.check_events(ev, "nfp"), "nfp_not_friday")["n"] == 1


def test_reserved_rows_trading_day_boundary():
    # 13.12.2026 (So) 18:00 ET gehoert bereits zum Handelstag 14.12. -> reserviert
    idx = pd.DatetimeIndex([pd.Timestamp("2026-12-11 15:00", tz="America/New_York"),
                            pd.Timestamp("2026-12-13 18:05", tz="America/New_York"),
                            pd.Timestamp("2026-12-14 10:00", tz="America/New_York")]).tz_convert("UTC")
    df = pd.DataFrame({"Close": [1.0, 2.0, 3.0]}, index=idx)
    assert dq.check_reserved(df)["n"] == 2


# --- known_at -------------------------------------------------------------------------------------

def test_known_at_rules():
    d = pd.DatetimeIndex(["2026-07-02", "2026-12-11"])
    fut = dq.known_at(d, "futures_daily_close")
    assert str(fut[0]) == "2026-07-02 21:00:00+00:00"  # 17:00 EDT
    assert str(fut[1]) == "2026-12-11 22:00:00+00:00"  # 17:00 EST
    fred = dq.known_at(pd.DatetimeIndex(["2026-07-02"]), "fred_next_bday")
    assert str(fred[0]) == "2026-07-06 21:00:00+00:00"  # 03.07. Feiertag (Independence Day observed) + WE
    bar = dq.known_at(pd.DatetimeIndex(["2026-07-02 13:30"], tz="UTC"), "bar_end", interval="5m")
    assert str(bar[0]) == "2026-07-02 13:35:00+00:00"
    claims = dq.known_at(pd.DatetimeIndex(["2026-12-05"]), "weekly_claims")  # Samstag
    assert str(claims[0]) == "2026-12-10 13:30:00+00:00"  # Do 08:30 EST


def test_known_at_monthly_release_uses_events():
    ev = pd.DataFrame({"reference_period": ["2026-10-01"]},
                      index=pd.DatetimeIndex([pd.Timestamp("2026-11-06 08:30", tz="America/New_York").tz_convert("UTC")]))
    k = dq.known_at(pd.DatetimeIndex(["2026-10-01", "2026-11-01"]), "monthly_release", events=ev)
    assert str(k[0]) == "2026-11-06 13:30:00+00:00"
    assert k[1] > pd.Timestamp("2026-12-01", tz="UTC")  # Fallback +45 Tage


def test_overall_status():
    assert dq.overall([dq.res("a", "OK"), dq.res("b", "WARN")]) == "WARN"
    assert dq.overall([dq.res("a", "INFO"), dq.res("b", "FAIL")]) == "FAIL"


# --- Loader-Reservierung (synthetischer Datensatz in tmp) ---------------------------------------------

def test_loader_excludes_reserved(tmp_path, monkeypatch):
    import common
    import loaders
    monkeypatch.setattr(common, "RESEARCH_ROOT", tmp_path)
    monkeypatch.setattr(loaders, "FREE_ROOT", tmp_path / "data" / "free")
    days = pd.DatetimeIndex(["2026-12-10", "2026-12-11", "2026-12-14", "2026-12-15"], name="date")
    df = pd.DataFrame({"Open": 1.0, "High": 1.0, "Low": 1.0, "Close": 1.0, "Volume": 1}, index=days)
    common.write_dataset(df, tmp_path / "data" / "free" / "yfinance" / "1d" / "NQ_F.parquet",
                         {"dataset_id": "yf_NQ_F_1d", "class": "C", "symbol": "NQ=F", "interval": "1d"})
    out = loaders.load_daily("NQ=F")
    assert len(out) == 2 and out.attrs["class"] == "C" and out.attrs["reserved_rows_excluded"] == 2
    assert str(out.index.tz) == "UTC" and "ts_et" in out.columns and "known_at_utc" in out.columns
    assert len(loaders.load_daily("NQ=F", include_reserved=True)) == 4


def test_intraday_roll_gap_per_expiry():
    idx = dq.expected_bars("CMES", "2025-03-17", "2025-03-25", 60)
    rng = np.random.default_rng(3)
    p = 20000 * np.exp(np.cumsum(rng.normal(0, 0.001, len(idx))))
    df = pd.DataFrame({"Open": p, "High": p * 1.001, "Low": p * 0.999, "Close": p}, index=idx)
    j = idx.get_indexer([idx[idx > pd.Timestamp("2025-03-20 21:30", tz="UTC")][0]])[0]  # Do-Abend-Eroeffnung
    df.iloc[j:, :] = df.iloc[j:, :] * 1.012  # Yahoo-Kontraktwechsel am Verfall 21.03.2025
    r = dq.check_intraday_roll_gaps(df)
    e = r["details"]["largest_gap_per_expiry"]["2025-03-21"]
    assert abs(e["gap"]) > 0.01


def test_cme_daily_holiday_sessions_are_info():
    days = pd.DatetimeIndex(["2026-01-15", "2026-01-16", "2026-01-20", "2026-01-21"])  # MLK 19.01. fehlt
    df = pd.DataFrame({"Close": 1.0}, index=days)
    r = dq.check_daily_calendar(df, "CMES")
    assert by_check(r, "cme_holiday_sessions_absent")["n"] == 1
    assert by_check(r, "missing_trading_days")["n"] == 0


def test_price_spike_bad_open():
    df = bars("2026-10-30 14:00", 60, freq="5min", price=28000)
    rng = np.random.default_rng(5)
    noise = rng.normal(0, 5, 60).cumsum()
    for col in ("Open", "High", "Low", "Close"):
        df[col] = df[col] + noise
    df.iloc[40, df.columns.get_loc("Open")] = df.iloc[39]["Close"] * 1.046
    df.iloc[40, df.columns.get_loc("High")] = df.iloc[40]["Open"]
    r = dq.check_price_spikes(df)
    assert r["n"] >= 1 and str(df.index[40]) in r["details"]["sample"]
