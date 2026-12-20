"""ALPHA-IV Datenqualitaetspruefung (unabhaengig von den Abrufskripten).

Reine Funktionen auf pandas-DataFrames; jede Pruefung liefert ein dict
{"check", "status" (OK|WARN|FAIL|INFO), "n", "details"}.
Kalender: exchange_calendars XNYS (Kassa) und CMES (CME-Aktienindex-Futures, Naeherung:
Feiertags-Fruehschluss 12:00 CT; Tag nach Thanksgiving/Heiligabend real 12:15 CT).

known_at-Regeln: KNOWN_AT_RULES + known_at(index, rule) -> Zeitpunkt (UTC), ab dem ein Wert bekannt ist.
"""
from __future__ import annotations

from datetime import date, timedelta
from functools import lru_cache

import numpy as np
import pandas as pd

ET = "America/New_York"
UTC = "UTC"
RESERVED_FROM = "2026-12-14"
TICK = {"NQ": 0.25, "MNQ": 0.25, "ES": 0.25, "MES": 0.25}

# ----------------------------------------------------------------------------- Ergebnis-Helfer

def res(check: str, status: str, n: int = 0, **details) -> dict:
    return {"check": check, "status": status, "n": int(n), "details": details}


SEVERITY = {"OK": 0, "INFO": 0, "WARN": 1, "FAIL": 2}


def overall(results: list[dict]) -> str:
    worst = max((SEVERITY[r["status"]] for r in results), default=0)
    return {0: "OK", 1: "WARN", 2: "FAIL"}[worst]


# ----------------------------------------------------------------------------- Kalender / Zeit

@lru_cache(maxsize=4)
def calendar(name: str):
    import exchange_calendars as xc
    return xc.get_calendar(name, start="1990-01-02" if name == "XNYS" else "2000-01-03")


def us_dst_bounds(year: int) -> tuple[pd.Timestamp, pd.Timestamp]:
    """US-Sommerzeit: 2. Sonntag Maerz bis 1. Sonntag November (seit 2007), Umstellung 02:00 lokal."""
    mar = pd.Timestamp(year, 3, 1)
    start = mar + pd.Timedelta(days=(6 - mar.weekday()) % 7 + 7)
    nov = pd.Timestamp(year, 11, 1)
    end = nov + pd.Timedelta(days=(6 - nov.weekday()) % 7)
    return start, end


def eu_dst_bounds(year: int) -> tuple[pd.Timestamp, pd.Timestamp]:
    """EU-Sommerzeit: letzter Sonntag Maerz bis letzter Sonntag Oktober (01:00 UTC)."""
    def last_sunday(m: int) -> pd.Timestamp:
        d = pd.Timestamp(year, m, 31)
        return d - pd.Timedelta(days=(d.weekday() + 1) % 7)
    return last_sunday(3), last_sunday(10)


def london_ny_offset_hours(ts) -> float:
    """Stundenabstand London -> New York zum Zeitpunkt ts (normal 5, in Uebergangswochen 4)."""
    t = pd.Timestamp(ts)
    t = t.tz_localize(UTC) if t.tzinfo is None else t.tz_convert(UTC)
    lon = t.tz_convert("Europe/London").utcoffset().total_seconds()
    ny = t.tz_convert(ET).utcoffset().total_seconds()
    return (lon - ny) / 3600.0


def dst_divergence_windows(year: int) -> list[tuple[pd.Timestamp, pd.Timestamp]]:
    """Kalenderzeitraeume, in denen London-NY nur 4 h betraegt (US schon/noch Sommerzeit, EU nicht)."""
    us_s, us_e = us_dst_bounds(year)
    eu_s, eu_e = eu_dst_bounds(year)
    out = []
    if us_s < eu_s:
        out.append((us_s, eu_s))
    if eu_e < us_e:
        out.append((eu_e, us_e))
    return out


def trading_day(index: pd.DatetimeIndex) -> pd.DatetimeIndex:
    """CME-Handelstag: Session ab 18:00 ET gehoert zum Folgetag (ET + 6 h, Datum)."""
    idx = pd.DatetimeIndex(index)
    if idx.tz is None:
        return idx.normalize()
    return (idx.tz_convert(ET) + pd.Timedelta(hours=6)).tz_localize(None).normalize()


# ----------------------------------------------------------------------------- known_at

KNOWN_AT_RULES = {
    "bar_end": "Intraday-Bar mit Start-Label: bekannt bei ts + Intervall",
    "bar_end_label": "Intraday-Bar mit End-Label: bekannt bei ts",
    "futures_daily_close": "CME-Tagesbar: bekannt am Bar-Datum 17:00 ET (Sessionende/Settlement)",
    "cash_daily_close": "Kassa-/ETF-Tagesbar: bekannt am Bar-Datum 16:00 ET (Adj Close nie point-in-time)",
    "vol_index_close": "VIX/VXN-Schluss: bekannt am Bar-Datum 16:15 ET",
    "fred_next_bday": "FRED-Tageswert: bekannt am naechsten US-Geschaeftstag 17:00 ET (konservativ)",
    "dff_next_bday": "EFFR: bekannt am naechsten US-Geschaeftstag 09:00 ET",
    "same_day_1315": "RRP: bekannt am selben Tag 13:15 ET",
    "weekly_claims": "ICSA/CCSA: Woche bis Samstag -> Donnerstag danach 08:30 ET (CCSA eine Woche spaeter)",
    "weekly_h10": "DTWEXBGS: Tageswert bekannt am Montag nach der Woche 16:15 ET",
    "weekly_nfci": "NFCI: Woche bis Freitag -> Mittwoch danach 08:30 ET",
    "weekly_h41": "WALCL: Stand Mittwoch -> Donnerstag 16:30 ET",
    "weekly_stlfsi": "STLFSI4: Woche bis Freitag -> Donnerstag danach 10:00 ET (Naeherung)",
    "monthly_release": "Monatswert: bekannt am Release-Tag (Event-Tabelle) 08:30 ET; ohne Tabelle konservativ +45 Tage",
    "event_time": "Event-Index ist bereits der Veroeffentlichungszeitpunkt",
}


def _at(dates: pd.DatetimeIndex, hhmm: str) -> pd.DatetimeIndex:
    d = pd.DatetimeIndex(dates)
    if d.tz is not None:
        d = d.tz_convert(ET).tz_localize(None)
    d = d.normalize()
    h, m = map(int, hhmm.split(":"))
    return (d + pd.Timedelta(hours=h, minutes=m)).tz_localize(ET, ambiguous="NaT", nonexistent="shift_forward").tz_convert(UTC)


def _next_bday(dates: pd.DatetimeIndex) -> pd.DatetimeIndex:
    """Naechster US-Geschaeftstag (Bundesfeiertage) nach dem Datum."""
    from pandas.tseries.holiday import USFederalHolidayCalendar
    hol = USFederalHolidayCalendar().holidays("1950-01-01", "2035-12-31").to_numpy().astype("datetime64[D]")
    d = pd.DatetimeIndex(dates)
    d = (d.tz_localize(None) if d.tz is not None else d).to_numpy().astype("datetime64[D]")
    return pd.DatetimeIndex(np.busday_offset(d, 1, roll="backward", holidays=hol))


def known_at(index, rule: str, interval: str | None = None, events: pd.DataFrame | None = None) -> pd.DatetimeIndex:
    idx = pd.DatetimeIndex(index)
    if rule == "bar_end":
        td = pd.Timedelta(interval.replace("m", "min")) if interval else pd.Timedelta(0)
        return (idx if idx.tz is not None else idx.tz_localize(UTC)).tz_convert(UTC) + td
    if rule in ("bar_end_label", "event_time"):
        return (idx if idx.tz is not None else idx.tz_localize(UTC)).tz_convert(UTC)
    if rule == "futures_daily_close":
        return _at(idx, "17:00")
    if rule == "cash_daily_close":
        return _at(idx, "16:00")
    if rule == "vol_index_close":
        return _at(idx, "16:15")
    if rule == "fred_next_bday":
        return _at(_next_bday(idx), "17:00")
    if rule == "dff_next_bday":
        return _at(_next_bday(idx), "09:00")
    if rule == "same_day_1315":
        return _at(idx, "13:15")
    if rule == "weekly_claims":  # FRED-Label = Wochenende Samstag
        return _at(idx + pd.Timedelta(days=5), "08:30")
    if rule == "weekly_h10":
        nxt_mon = idx + pd.to_timedelta((7 - idx.day_of_week) % 7 + np.where(idx.day_of_week == 0, 7, 0), unit="D")
        return _at(nxt_mon, "16:15")
    if rule == "weekly_nfci":  # Label Freitag
        return _at(idx + pd.Timedelta(days=5), "08:30")
    if rule == "weekly_h41":  # Label Mittwoch
        return _at(idx + pd.Timedelta(days=1), "16:30")
    if rule == "weekly_stlfsi":
        return _at(idx + pd.Timedelta(days=6), "10:00")
    if rule == "monthly_release":
        fallback = _at(idx + pd.Timedelta(days=45), "08:30")
        if events is None or "reference_period" not in events.columns:
            return fallback
        ref = pd.DatetimeIndex(pd.to_datetime(events["reference_period"])).normalize()
        m = pd.Series(pd.DatetimeIndex(events.index).tz_convert(UTC), index=ref)
        m = m[~m.index.duplicated(keep="first")]
        out = pd.DatetimeIndex(m.reindex(idx.normalize()))
        return out.where(~out.isna(), fallback)
    raise KeyError(rule)


# ----------------------------------------------------------------------------- Basis-Pruefungen

def check_index(df: pd.DataFrame) -> list[dict]:
    idx = pd.DatetimeIndex(df.index)
    out = []
    nat = int(idx.isna().sum())
    out.append(res("nat_index", "WARN" if nat else "OK", nat))
    dup = int(idx[~idx.isna()].duplicated().sum())
    out.append(res("duplicate_timestamps", "FAIL" if dup else "OK", dup,
                   sample=[str(x) for x in idx[idx.duplicated(keep=False) & ~idx.isna()][:6]]))
    mono = bool(idx[~idx.isna()].is_monotonic_increasing)
    out.append(res("monotonic", "OK" if mono else "FAIL", 0 if mono else 1))
    return out


def check_duplicate_trades(trades: pd.DataFrame, cols=("price", "qty", "side")) -> dict:
    keys = [c for c in cols if c in trades.columns]
    d = trades.reset_index().duplicated(subset=[trades.index.name or "index", *keys]).sum()
    return res("duplicate_trades", "WARN" if d else "OK", d,
               note="identische (Zeit, Preis, Menge, Seite) koennen echte Teilausfuehrungen sein")


def _cols(df):
    m = {c.lower().replace(" ", "_"): c for c in df.columns}
    return m


def check_ohlc(df: pd.DataFrame) -> list[dict]:
    c = _cols(df)
    if not all(k in c for k in ("open", "high", "low", "close")):
        return []
    o, h, l, cl = (df[c[k]].astype(float) for k in ("open", "high", "low", "close"))
    bad = (h < np.maximum(o, cl) - 1e-9) | (l > np.minimum(o, cl) + 1e-9) | (l > h + 1e-9)
    nonpos = (np.minimum.reduce([o, h, l, cl]) <= 0)
    nan = df[[c[k] for k in ("open", "high", "low", "close")]].isna().any(axis=1)
    return [
        res("ohlc_consistency", "FAIL" if bad.sum() else "OK", bad.sum(), sample=[str(x) for x in df.index[bad][:5]]),
        res("nonpositive_price", "FAIL" if nonpos.sum() else "OK", nonpos.sum(),
            sample=[str(x) for x in df.index[nonpos][:5]]),
        res("nan_ohlc", "WARN" if nan.sum() else "OK", nan.sum()),
    ]


def check_price_spikes(df: pd.DataFrame, k: float = 25.0) -> dict:
    """Fehlerhafte Einzelbars: Open springt weit weg und kehrt in derselben Bar zurueck, oder Docht >> typische Spanne.

    Massstab: Median der absoluten Close-zu-Close-Logrendite (robust)."""
    c = _cols(df)
    if not all(x in c for x in ("open", "high", "low", "close")):
        return res("price_spikes", "OK", 0, note="keine OHLC")
    o, h, l, cl = (df[c[x]].astype(float) for x in ("open", "high", "low", "close"))
    pc = cl.shift(1)
    scale = float(np.log(cl / pc).abs().median()) or 1e-9
    jump = np.log(o / pc).abs()
    back = np.log(cl / pc).abs()
    bad_open = (jump > k * scale) & (back < 0.3 * jump)
    wick = np.maximum(np.log(h / np.maximum(o, cl)), np.log(np.minimum(o, cl) / l))
    bad_wick = wick > 2 * k * scale
    flag = (bad_open | bad_wick).fillna(False)
    return res("price_spikes", "WARN" if flag.sum() else "OK", int(flag.sum()), scale=round(scale, 6),
               rule=f"Open-Sprung > {k}x und Ruecklauf in derselben Bar, oder Docht > {2 * k}x Median|Rendite|",
               sample={str(i): {"open": float(o[i]), "high": float(h[i]), "low": float(l[i]), "close": float(cl[i])}
                       for i in df.index[flag.to_numpy()][:8]},
               note="haeufig Yahoo-Fehlticks; vor Nutzung pruefen/bereinigen")


def check_tick_grid(df: pd.DataFrame, tick: float) -> dict:
    c = _cols(df)
    cols = [c[k] for k in ("open", "high", "low", "close") if k in c]
    v = df[cols].astype(float).to_numpy().ravel()
    v = v[~np.isnan(v)]
    off = np.abs(v / tick - np.round(v / tick)) > 1e-6
    frac = float(off.mean()) if len(v) else 0.0
    return res("tick_grid", "OK" if frac == 0 else ("WARN" if frac < 0.01 else "FAIL"), off.sum(),
               tick=tick, fraction_off_grid=round(frac, 6))


def check_volume(df: pd.DataFrame, window: int = 50, mult: float = 10.0, daily: bool = True,
                 is_index: bool = False) -> list[dict]:
    c = _cols(df)
    if "volume" not in c:
        return []
    v = df[c["volume"]].astype(float)
    neg = int((v < 0).sum())
    zero = int((v == 0).sum())
    med = v.rolling(window, min_periods=10).median()
    spikes = (v > mult * med) & (med > 0)
    same = (v == v.shift(1)) & (v > 0)
    out = [
        res("negative_volume", "FAIL" if neg else "OK", neg),
        res("zero_volume", "INFO" if (is_index or not zero / max(len(v), 1) > 0.05) and zero else
            ("WARN" if zero else "OK"), zero, fraction=round(zero / max(len(v), 1), 4),
            note="Indizes haben bei Yahoo kein Volumen" if is_index else ""),
        res("volume_spikes", "INFO" if spikes.sum() else "OK", spikes.sum(),
            rule=f">{mult}x rollierender Median({window})", sample=[str(x) for x in df.index[spikes][:8]]),
        res("repeated_volume", ("WARN" if daily else "INFO") if same.sum() else "OK", same.sum(),
            note="Tagesdaten: identisches Volumen wie Vortag deutet auf kopierte/vorlaeufige Werte; "
                 "Intraday: bei kleinen Volumina auch zufaellig",
            sample=[str(x) for x in df.index[same][-8:]]),
    ]
    return out


def check_reserved(df: pd.DataFrame, reserved_from: str = RESERVED_FROM) -> dict:
    td = trading_day(df.index)
    n = int((td >= pd.Timestamp(reserved_from)).sum())
    return res("reserved_rows", "INFO", n, reserved_from=reserved_from,
               note="Zeilen ab Handelstag reserved_from: Loader schliessen sie standardmaessig aus")


def check_incomplete_last(df: pd.DataFrame, now_utc: pd.Timestamp, daily: bool, close_rule: str | None = None) -> dict:
    if df.empty:
        return res("incomplete_last_bar", "OK", 0)
    last = pd.DatetimeIndex(df.index)[-1]
    if daily:
        ka = known_at(pd.DatetimeIndex([last]), close_rule or "futures_daily_close")[0]
        bad = ka > now_utc
    else:
        bad = False
    return res("incomplete_last_bar", "WARN" if bad else "OK", int(bad), last=str(last),
               note="letzte Tagesbar zum Abrufzeitpunkt noch nicht geschlossen -> vor Nutzung verwerfen")


# ----------------------------------------------------------------------------- Kalender-Pruefungen

def check_daily_calendar(df: pd.DataFrame, cal: str) -> list[dict]:
    """Fehlende/ueberzaehlige Handelstage gegen Kalender (nur im Kalenderzeitraum)."""
    c = calendar(cal)
    idx = pd.DatetimeIndex(df.index)
    idx = idx.tz_localize(None) if idx.tz is not None else idx
    lo, hi = max(idx.min(), c.first_session), min(idx.max(), c.last_session)
    if lo > hi:
        return [res("calendar_days", "INFO", 0, note="ausserhalb des Kalenderzeitraums")]
    sess = c.sessions_in_range(lo, hi)
    sess = pd.DatetimeIndex(sess).tz_localize(None) if pd.DatetimeIndex(sess).tz is not None else pd.DatetimeIndex(sess)
    have = pd.DatetimeIndex(idx[(idx >= lo) & (idx <= hi)].normalize().unique())
    missing = sess.difference(have)
    extra = have.difference(sess)
    extra_wd = extra[extra.day_of_week < 5]
    out = []
    if cal == "CMES":
        # CME handelt an US-Feiertagen verkuerzt; Yahoo bucht diesen Handel meist in den Folgetag -> nur INFO
        x = calendar("XNYS")
        nyse_closed = missing[[not x.is_session(d) if x.first_session <= d <= x.last_session else False for d in missing]]
        missing = missing.difference(nyse_closed)
        out.append(res("cme_holiday_sessions_absent", "INFO", len(nyse_closed),
                       sample=[str(d.date()) for d in nyse_closed[-10:]],
                       note="verkuerzte CME-Sessions an US-Feiertagen fehlen als eigene Tagesbar"))
    return out + [
        res("missing_trading_days", "WARN" if len(missing) else "OK", len(missing), calendar=cal,
            range=[str(lo.date()), str(hi.date())], sample=[str(x.date()) for x in missing[:15]]),
        res("bars_on_non_sessions", "WARN" if len(extra) else "OK", len(extra), calendar=cal,
            weekend=int(len(extra) - len(extra_wd)), sample=[str(x.date()) for x in extra[:15]],
            note="Bars an Feiertagen/Wochenenden (bei CME-Futures z.B. Sonntagsabend-Label oder Feiertag mit Handel)"),
    ]


def expected_bars(cal: str, start, end, minutes: int) -> pd.DatetimeIndex:
    """Erwartete Bar-Start-Labels (UTC) aller Sessions im Zeitraum (Fruehschluesse beruecksichtigt)."""
    c = calendar(cal)
    sched = c.schedule.loc[pd.Timestamp(start).normalize():pd.Timestamp(end).normalize()]
    out = []
    for _, row in sched.iterrows():
        o, cl = row["open"], row["close"]
        bs, be = row.get("break_start"), row.get("break_end")
        rng = pd.date_range(o, cl - pd.Timedelta(minutes=1), freq=f"{minutes}min")  # inkl. Teilbar am Schluss
        if pd.notna(bs) and pd.notna(be):
            rng = rng[(rng < bs) | (rng >= be)]
        out.append(rng)
    if not out:
        return pd.DatetimeIndex([], tz=UTC)
    return pd.DatetimeIndex(np.concatenate([r.tz_convert(UTC).tz_localize(None).to_numpy() for r in out])).tz_localize(UTC)


def check_intraday_coverage(df: pd.DataFrame, cal: str, minutes: int, rth_only: bool = False) -> list[dict]:
    idx = pd.DatetimeIndex(df.index).dropna()
    if idx.empty:
        return []
    idx = idx.tz_convert(UTC)
    lo = idx.min().tz_convert(ET).tz_localize(None).normalize() + pd.Timedelta(days=1)
    hi = idx.max().tz_convert(ET).tz_localize(None).normalize() - pd.Timedelta(days=1)
    if lo > hi:
        return [res("intraday_coverage", "INFO", 0, note="zu kurzer Zeitraum")]
    exp = expected_bars(cal, lo, hi, minutes)
    if minutes >= 60:  # Yahoo-Stundenbars haengen an :00 bzw. :30 -> nur Stunden-/Sessionabdeckung pruefen
        exp_h = exp.floor("60min").unique()
        have_h = idx.floor("60min").unique()
        miss = exp_h.difference(have_h)
        extra = have_h[(have_h >= exp_h.min()) & (have_h <= exp_h.max())].difference(exp_h)
    else:
        have = idx[(idx >= exp.min()) & (idx <= exp.max())]
        miss = exp.difference(have)
        extra = have.difference(exp)
    # Fehlende je Tag
    miss_day = pd.Series(1, index=miss).groupby(trading_day(miss)).sum() if len(miss) else pd.Series(dtype=int)
    exp_day = pd.Series(1, index=exp).groupby(trading_day(exp)).sum()
    frac = (miss_day.reindex(exp_day.index).fillna(0) / exp_day)
    bad_days = frac[frac > 0.10]
    total = max(len(exp) if minutes < 60 else len(exp.floor("60min").unique()), 1)
    # Bars ausserhalb der Session: Wartungspause 17-18 ET, Wochenende
    et = idx.tz_convert(ET)
    maint = int(((et.hour == 17)).sum()) if cal == "CMES" else 0
    return [
        res("missing_bars", "WARN" if len(miss) / total > 0.02 else ("INFO" if len(miss) else "OK"), len(miss),
            calendar=cal, fraction=round(len(miss) / total, 4), days_over_10pct=int(len(bad_days)),
            worst_days={str(k.date()): round(float(v), 3) for k, v in bad_days.sort_values(ascending=False)[:10].items()}),
        res("bars_outside_session", "WARN" if len(extra) else "OK", len(extra), calendar=cal,
            sample=[str(x) for x in extra[:10]],
            note="Kassa: Vor-/Nachboerse; CME: Bars in Wartungspause/Feiertagsschliessung"),
        res("bars_in_cme_maintenance_17et", "WARN" if maint else "OK", maint) if cal == "CMES" else
        res("bars_in_cme_maintenance_17et", "OK", 0, note="nicht anwendbar"),
    ]


def check_rth_open_et(df: pd.DataFrame, expected: str = "09:30") -> dict:
    """Zeitzonen-Test fuer Kassa-Intraday: erster Bar je Tag muss in ET um 09:30 liegen (Sommer wie Winter)."""
    idx = pd.DatetimeIndex(df.index).dropna().tz_convert(ET)
    first = pd.Series(idx, index=idx).groupby(idx.date).min()
    hhmm = first.dt.strftime("%H:%M")
    bad = hhmm[hhmm != expected]
    return res("rth_first_bar_et", "FAIL" if len(bad) > 0.05 * len(hhmm) else ("WARN" if len(bad) else "OK"),
               len(bad), expected=expected, sample={str(k): v for k, v in bad[:10].items()})


def check_dst(df: pd.DataFrame) -> dict:
    """Bars in US/EU-DST-Divergenzwochen (London-NY = 4 h) zaehlen und DST-Luecken/Doppelungen der Quelle melden."""
    idx = pd.DatetimeIndex(df.index).dropna()
    if idx.tz is None:
        return res("dst_divergence", "INFO", 0, note="naiver Index, nicht pruefbar")
    years = range(idx.min().year, idx.max().year + 1)
    windows, n_in = [], 0
    for y in years:
        for a, b in dst_divergence_windows(y):
            a_utc, b_utc = pd.Timestamp(a).tz_localize(UTC), pd.Timestamp(b).tz_localize(UTC)
            k = int(((idx >= a_utc) & (idx < b_utc)).sum())
            if k:
                windows.append({"from": str(a.date()), "to": str(b.date()), "bars": k})
                n_in += k
    return res("dst_divergence", "INFO", n_in, windows=windows[-12:],
               note="In diesen Wochen liegt London 4 statt 5 h vor New York: feste UTC-Fenster (z. B. London 08-11 UTC) "
                    "verschieben sich relativ zur NY-Eroeffnung; Sessionlogik in Ortszeit rechnen")


# ----------------------------------------------------------------------------- Futures-Rolls

def cme_roll_dates(start_year: int, end_year: int) -> pd.DatetimeIndex:
    """Uebliche Rollwoche Aktienindex-Futures: Donnerstag 8 Tage vor dem 3. Freitag (Mar/Jun/Sep/Dez)."""
    out = []
    for y in range(start_year, end_year + 1):
        for m in (3, 6, 9, 12):
            first = pd.Timestamp(y, m, 1)
            third_fri = first + pd.Timedelta(days=(4 - first.weekday()) % 7 + 14)
            out.append(third_fri - pd.Timedelta(days=8))
    return pd.DatetimeIndex(out)


def cme_expiries(start_year: int, end_year: int) -> pd.DatetimeIndex:
    """Verfall Aktienindex-Futures: 3. Freitag Mar/Jun/Sep/Dez."""
    return cme_roll_dates(start_year, end_year) + pd.Timedelta(days=8)


def check_roll_jumps(fut: pd.DataFrame, proxy: pd.DataFrame | None, k: float = 6.0, window_days: int = 7) -> dict:
    """Residualrendite Future minus Proxy (Index/ETF) auf Tagesbasis; Ausreisser nahe Rollterminen = Roll-Spruenge.

    Ohne Proxy: Rendite-Ausreisser nach MAD. Yahoo-Endloskontrakte sind NICHT adjustiert.
    """
    c = _cols(fut)
    px = fut[c["close"]].astype(float)
    px.index = pd.DatetimeIndex(px.index).tz_localize(None) if pd.DatetimeIndex(px.index).tz is not None else px.index
    r = np.log(px).diff().dropna()
    basis = "MAD der Futures-Rendite"
    if proxy is not None and not proxy.empty:
        pc = _cols(proxy)
        pp = proxy[pc["close"]].astype(float)
        pp.index = pd.DatetimeIndex(pp.index).tz_localize(None) if pd.DatetimeIndex(pp.index).tz is not None else pp.index
        rp = np.log(pp).diff()
        j = pd.concat([r, rp], axis=1, join="inner").dropna()
        j.columns = ["f", "p"]
        r = j["f"] - j["p"]
        basis = "Residuum Future - Proxy"
    mad = float((r - r.median()).abs().median()) * 1.4826
    flag = r[(r - r.median()).abs() > k * mad]
    rolls = cme_roll_dates(r.index.min().year, r.index.max().year)
    near = []
    for d, v in flag.items():
        dist = np.min(np.abs((rolls - d).days)) if len(rolls) else 999
        near.append(dist <= window_days)
    near = np.array(near, dtype=bool)
    n_roll = int(near.sum())
    # Erwartete Ausreisserdichte nahe Rollterminen bei Zufall: Anteil der Tage innerhalb +-window
    roll_frac = float(np.mean([np.min(np.abs((rolls - d).days)) <= window_days for d in r.index])) if len(r) else 0
    return res("roll_jumps", "WARN" if n_roll else "OK", n_roll, basis=basis, threshold=f"{k} x MAD ({mad:.5f})",
               outliers_total=int(len(flag)), outliers_near_roll=n_roll,
               share_of_days_near_roll=round(roll_frac, 3),
               sample_near_roll={str(d.date()): round(float(v), 5) for d, v, n in zip(flag.index, flag.values, near) if n}
               if n_roll <= 40 else "zu viele",
               note="Yahoo-Endloskontrakt unadjustiert: Renditen ueber Rolltage enthalten Kontrakt-Basis; "
                    "fuer Backtests eigene Roll-Adjustierung oder Einzelkontrakte noetig")


def check_intraday_roll_gaps(df: pd.DataFrame, k: float = 10.0) -> dict:
    """Bar-zu-Bar-Spruenge (Open vs. Vor-Close) innerhalb der Woche (Abstand <= 4 h, also inkl. Tagespause,
    ohne Wochenende); je Quartalsverfall der groesste Sprung zwischen Roll-Donnerstag-1 und Verfall+1 Handelstag."""
    c = _cols(df)
    idx = pd.DatetimeIndex(df.index)
    o, cl = df[c["open"]].astype(float), df[c["close"]].astype(float)
    gap = np.log(o / cl.shift(1))
    dt = idx.to_series().diff().dt.total_seconds().to_numpy()
    gap = gap[(dt <= 4 * 3600) & ~np.isnan(gap.to_numpy())]
    mad = float((gap - gap.median()).abs().median()) * 1.4826 or 1e-9
    big = gap[gap.abs() > k * mad]
    per_roll = {}
    td = trading_day(gap.index)
    for exp in cme_expiries(idx.min().year, idx.max().year):
        m = (td >= exp - pd.Timedelta(days=9)) & (td <= exp + pd.Timedelta(days=3))
        if m.any():
            g = gap[m]
            j = g.abs().idxmax()
            per_roll[str(exp.date())] = {"ts": str(j), "gap": round(float(g[j]), 5),
                                         "x_mad": round(float(abs(g[j]) / mad), 1)}
    return res("intraday_gaps", "INFO" if len(big) else "OK", len(big), threshold=f"{k} x MAD ({mad:.6f})",
               largest_gap_per_expiry=per_roll,
               sample={str(i): round(float(v), 5) for i, v in big.abs().nlargest(8).items()},
               note="Yahoo-Endloskontrakt: Kontraktwechsel erscheint als Sprung; Zeitpunkt aus largest_gap_per_expiry ablesen")


# ----------------------------------------------------------------------------- ETF / Komponenten / Makro

def check_corporate_actions(df: pd.DataFrame) -> list[dict]:
    c = _cols(df)
    out = []
    divs = df[c["dividends"]] if "dividends" in c else pd.Series(dtype=float)
    spl = df[c["stock_splits"]] if "stock_splits" in c else pd.Series(dtype=float)
    out.append(res("dividends", "INFO", int((divs > 0).sum()), last=[str(x.date()) for x in divs[divs > 0].index[-3:]]))
    out.append(res("splits", "INFO", int((spl > 0).sum()),
                   events={str(k.date()): float(v) for k, v in spl[spl > 0].items()}))
    if "close" in c:
        r = df[c["close"]].astype(float).pct_change()
        big = r[(r.abs() > 0.25)]
        unexplained = [d for d in big.index if not (spl.get(d, 0) > 0)]
        out.append(res("unexplained_jumps_25pct", "WARN" if unexplained else "OK", len(unexplained),
                       sample=[str(pd.Timestamp(d).date()) for d in unexplained[:10]],
                       note="Close ist split-adjustiert; Spruenge >25% ohne Split pruefen"))
    if "adj_close" in c and "close" in c:
        ratio = (df[c["adj_close"]] / df[c["close"]]).astype(float)
        out.append(res("adj_close_ratio", "INFO", 0, first=round(float(ratio.iloc[0]), 4), last=round(float(ratio.iloc[-1]), 4),
                       note="Adj Close wird bei jeder Dividende rueckwirkend neu berechnet -> nicht point-in-time"))
    return out


def survivorship_note(symbol: str) -> dict:
    return res("survivorship", "WARN", 1, symbol=symbol,
               note="Komponente nach heutigem Index-Gewicht ausgewaehlt (Top-10 zum Abrufzeitpunkt). Historische "
                    "Indexzugehoerigkeit/Gewichte fehlen -> Survivorship- und Look-ahead-Bias.")


def check_macro(df: pd.DataFrame, freq: str) -> list[dict]:
    v = df["value"] if "value" in df.columns else df.iloc[:, 0]
    nan = int(v.isna().sum())
    idx = pd.DatetimeIndex(df.index)
    gaps = idx.to_series().diff().dt.days.dropna()
    exp = {"D": 5, "W": 8, "M": 32}.get(freq, 35)
    big = gaps[gaps > exp]
    stale = int(((v == v.shift(1)) & v.notna()).sum())
    return [
        res("missing_values", "INFO" if nan else "OK", nan, note="FRED '.' = kein Wert (meist Feiertag)"),
        res("frequency_gaps", "WARN" if len(big) else "OK", len(big), expected_max_days=exp,
            sample={str(k.date()): int(x) for k, x in big[-8:].items()}),
        res("unchanged_values", "INFO", stale),
        res("vintage", "WARN", 1, note="fredgraph liefert den aktuellen Vintage: revidierte Werte sind nicht point-in-time; "
                                      "fuer Monatsdaten ALFRED-Erstwerte (free/alfred) verwenden"),
    ]


def check_events(df: pd.DataFrame, kind: str) -> list[dict]:
    et = pd.DatetimeIndex(df.index).tz_convert(ET)
    wd = pd.Series(et.day_of_week).value_counts().sort_index()
    dup = int(pd.Series(et.date).duplicated().sum())
    out = [res("event_duplicates", "WARN" if dup else "OK", dup),
           res("event_weekdays", "INFO", len(df), weekdays={int(k): int(v) for k, v in wd.items()})]
    if "time_source" in df.columns:
        vc = df["time_source"].value_counts()
        unverified = int(vc[[i for i in vc.index if "unverified" in i or "unknown" in i or "nicht" in i]].sum())
        out.append(res("event_time_verification", "WARN" if unverified else "OK", unverified,
                       sources={k: int(v) for k, v in vc.items()}))
    if kind == "nfp":
        non_fri = int((et.day_of_week != 4).sum())
        out.append(res("nfp_not_friday", "INFO", non_fri, note="Abweichungen z. B. Feiertage, Shutdown 2013/2025"))
    return out


# ----------------------------------------------------------------------------- Gesamtlauf je Datensatz

def run_dataset(df: pd.DataFrame, manifest: dict, now_utc: pd.Timestamp, proxies: dict | None = None) -> dict:
    sym = manifest.get("symbol") or manifest.get("series") or manifest.get("dataset_id")
    interval = manifest.get("interval") or ("1d" if manifest.get("frequency") == "D" else None)
    did = manifest["dataset_id"]
    results = []
    results += check_index(df)
    is_fred = did.startswith("fred_")
    is_event = did.startswith("events_")
    is_alfred = did.startswith("alfred_")
    root = (sym or "").split("=")[0].lstrip("^")
    is_fut = str(sym).endswith("=F") or did.startswith("kaggle_") or did.startswith("local_v1")
    if is_event:
        results += check_events(df, did.split("_", 1)[1])
    elif is_fred:
        results += check_macro(df, manifest.get("frequency", "D"))
    elif is_alfred:
        results.append(res("first_release_rows", "INFO", int((df["status"] == "new_observation").sum()),
                           revision_only=int((df["status"] == "revision_only").sum())))
    else:
        results += check_ohlc(df)
        results.append(check_price_spikes(df))
        daily_ = interval == "1d" or did.startswith("cboe_")
        results += check_volume(df, daily=daily_, is_index=str(sym).startswith("^") or sym == "DX-Y.NYB")
        if is_fut and (root in TICK or did.startswith("kaggle_") or did.startswith("local_v1")):
            results.append(check_tick_grid(df, TICK.get(root, 0.25)))
        daily = interval == "1d" or did.startswith("cboe_")
        if daily:
            cal = "CMES" if is_fut else "XNYS"
            results += check_daily_calendar(df, cal)
            rule = "futures_daily_close" if is_fut else ("vol_index_close" if root in ("VIX", "VXN") or did.startswith("cboe_") else "cash_daily_close")
            results.append(check_incomplete_last(df, now_utc, True, rule))
            if is_fut:
                results.append(check_roll_jumps(df, (proxies or {}).get(sym)))
            if "dividends" in _cols(df) and not is_fut and not str(sym).startswith("^"):
                results += check_corporate_actions(df)
        else:
            minutes = int(str(interval).rstrip("mh")) * (60 if str(interval).endswith("h") else 1) if interval else 1
            if is_fut:
                results += check_intraday_coverage(df, "CMES", minutes)
                results.append(check_intraday_roll_gaps(df))
            elif sym == "^VIX":
                results.append(res("vix_intraday_hours", "INFO", 0,
                                   note="VIX-Index wird auch ausserhalb 09:30-16:00 ET berechnet (GTH, Schluss 16:15 ET); "
                                        "keine Kassa-Sessionpruefung"))
            elif not str(sym).startswith("^"):
                results += check_intraday_coverage(df, "XNYS", minutes)
                if minutes < 60:
                    results.append(check_rth_open_et(df))
            results.append(check_dst(df))
        if manifest.get("survivorship"):
            results.append(survivorship_note(sym))
    results.append(check_reserved(df))
    return {"dataset_id": did, "class": manifest.get("class"), "status": overall(results),
            "rows": int(len(df)), "known_at_rule": manifest.get("known_at_rule"), "checks": results}
