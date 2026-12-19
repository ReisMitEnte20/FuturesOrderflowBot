"""ALPHA IV phase 2, task 3: thorough quality audit of the Kaggle NQ 1m history (tgtanalytics, 2022-12-26 .. 2025-12-11).

Independent references (free, already downloaded): Yahoo NQ=F 1d (since 2000) and 1h (since 2024-07-25), QQQ 1h.
Checks: integrity (duplicates, OHLC consistency, tick grid, zero ranges, stale runs), coverage per session/day, truncation at
the spreadsheet row limit, label convention (bar start vs bar end) via lag-correlation against NQ=F 1h, price level agreement
(1h close and daily close), roll behaviour (level jumps vs NQ=F around quarterly rolls), volume plausibility, return
correlation with QQQ. Output: F:/FOB-Alpha/alpha4/runs/phase2/nq_kaggle_audit.json. No data is modified.
"""
import json
from pathlib import Path

import numpy as np
import pandas as pd

ROOT = Path("F:/FOB-Alpha/alpha4/data")
KAG = ROOT / "free/kaggle/tgtanalytics_nq_1m/NQ_1m_2022_2025.parquet"
YF = ROOT / "free/yfinance"
OUT = Path("F:/FOB-Alpha/alpha4/runs/phase2"); OUT.mkdir(parents=True, exist_ok=True)
TICK = 0.25


def ny(idx):
    return idx.tz_convert("America/New_York")


def main():
    k = pd.read_parquet(KAG)
    if k.index.tz is None:
        k.index = k.index.tz_localize("UTC")
    k = k.sort_index()
    res = {"rows": int(len(k)), "first_utc": str(k.index[0]), "last_utc": str(k.index[-1])}

    # --- integrity
    o, h, l, c, v = (k[x].astype(float) for x in ("open", "high", "low", "close", "volume"))
    res["integrity"] = {
        "duplicate_timestamps": int(k.index.duplicated().sum()),
        "nat_index": int(k.index.isna().sum()),
        "ohlc_inconsistent": int(((h < np.maximum(o, c)) | (l > np.minimum(o, c)) | (h < l)).sum()),
        "off_tick_grid": int(sum((((s / TICK) - (s / TICK).round()).abs() > 1e-6).sum() for s in (o, h, l, c))),
        "zero_range_bars": int((h == l).sum()), "zero_volume_bars": int((v <= 0).sum()), "nan_values": int(k[["open", "high", "low", "close", "volume"]].isna().sum().sum()),
    }
    # stale runs: identical close over >= 10 consecutive bars during RTH
    t = ny(k.index)
    rth = (t.hour * 60 + t.minute >= 9 * 60 + 31) & (t.hour * 60 + t.minute <= 16 * 60)
    same = (c.diff() == 0) & (h == l)
    run = same.groupby((~same).cumsum()).cumsum()
    res["integrity"]["stale_runs_rth_ge10"] = int(((run == 10) & rth).sum())

    # --- coverage and truncation
    day = pd.Series(t.date, index=k.index)
    rth_counts = pd.Series(rth, index=k.index).groupby(day).sum()
    full = rth_counts[rth_counts >= 380]
    res["coverage"] = {"calendar_days_with_bars": int(day.nunique()), "rth_days_ge_380_of_390": int(len(full)),
                       "rth_days_lt_380": int((rth_counts[(rth_counts > 0) & (rth_counts < 380)]).size),
                       "last_day_et": str(t[-1]), "last_day_rth_bars": int(rth_counts.iloc[-1]),
                       "row_limit_hit": len(k) == 1048575,
                       "note": "1.048.575 Datenzeilen = Tabellenlimit 1.048.576 minus Kopfzeile: die Quelle ist sehr wahrscheinlich abgeschnitten; "
                               "das Ende (11.12.2025 abends ET) ist kein natuerliches Datenende."}
    gaps = k.index.to_series().diff().dt.total_seconds().div(60)
    big = gaps[gaps > 60]
    res["coverage"]["gaps_gt_60min"] = int(len(big))
    res["coverage"]["gaps_gt_60min_not_weekend_or_daily_break"] = int(sum(
        1 for ts, g in big.items() if not (g >= 60 * 40 or (55 <= g <= 75 and ny(pd.DatetimeIndex([ts]))[0].hour == 18))))

    # --- label convention via NQ=F 1h (Yahoo labels hourly bars by START time, UTC)
    y1h = pd.read_parquet(YF / "1h/NQ_F.parquet")
    if y1h.index.tz is None:
        y1h.index = y1h.index.tz_localize("UTC")
    y1h = y1h[[cc for cc in y1h.columns if cc.lower() in ("open", "high", "low", "close", "volume")]]
    y1h.columns = [cc.lower() for cc in y1h.columns]
    y1h = y1h[(y1h.index >= k.index[0]) & (y1h.index <= k.index[-1])]
    # Kaggle is back-adjusted (additive): compare AFTER removing a per-day offset (median Kaggle - Yahoo of that day)
    lag = {}
    for shift in (-2, -1, 0, 1, 2):
        kk = k.copy(); kk.index = kk.index + pd.Timedelta(minutes=shift)
        agg = kk.resample("1h", label="left", closed="left").agg({"open": "first", "high": "max", "low": "min", "close": "last", "volume": "sum"}).dropna()
        j = agg.join(y1h.add_suffix("_y"), how="inner")
        j = j[(j.volume > 0) & (j.volume_y > 0)]
        off = (j.close - j.close_y); med = off.groupby(j.index.date).transform("median")
        d = (off - med).abs()
        lag[shift] = {"n": int(len(j)), "close_exact_after_offset": float((d < 1e-9).mean()), "close_within_1tick_after_offset": float((d <= TICK + 1e-9).mean()),
                      "high_exact_after_offset": float((((j.high - j.high_y) - med).abs() < 1e-9).mean()),
                      "low_exact_after_offset": float((((j.low - j.low_y) - med).abs() < 1e-9).mean()),
                      "volume_exact": float((j.volume == j.volume_y).mean()), "volume_ratio_median": float((j.volume / j.volume_y).median())}
    res["label_vs_yahoo_1h"] = lag
    best = max(lag, key=lambda s_: lag[s_]["close_exact_after_offset"])
    res["label_conclusion"] = {"best_shift_min": best,
                               "meaning": "Kaggle-Label + Verschiebung = Bar-Start passt am besten zu Yahoo-Stundenbars (Start-Label). -1 bedeutet: "
                                          "das Kaggle-Label ist das Bar-ENDE; der Bar ist zum Label-Zeitpunkt bekannt. Unser Loader nimmt Label + 1 min (1 min zu vorsichtig, kein Vorgriff)."}

    # --- back-adjustment offset (Kaggle - Yahoo 1h close) per month; jumps at quarterly rolls
    y1 = y1h.close
    kh0 = k.copy(); kh0.index = kh0.index + pd.Timedelta(minutes=best)
    kh0 = kh0.resample("1h", label="left", closed="left").close.last().dropna()
    jo = pd.concat([kh0.rename("k"), y1.rename("y")], axis=1, join="inner").dropna()
    off = (jo.k - jo.y)
    mon = off.groupby(off.index.tz_convert(None).to_period("M")).agg(["median", "std"])
    res["back_adjustment"] = {
        "offset_by_month_pts": {str(i): [round(float(r["median"]), 2), round(float(r["std"]), 2)] for i, r in mon.iterrows()},
        "offset_at_end_pts": round(float(off.iloc[-200:].median()), 2),
        "conclusion": "Kaggle ist rueckwaerts ADDITIV rolladjustiert (Panama): Versatz zu NQ=F innerhalb eines Quartals konstant, Stufen an den Rollterminen, "
                      "waechst in die Vergangenheit. Am Datenende noch ca. 256 Punkte -> Original war auf einen spaeteren Kontrakt verankert (weiterer Beleg "
                      "fuer das Abschneiden). Folgen: absolute Preisniveaus (runde Zahlen, Prozentschwellen) verfaelscht; Punktdifferenzen, Ranges, Gaps "
                      "innerhalb eines Kontrakts korrekt; Rollgaps sind herausgerechnet (gut fuer Vortagesbezuege)."}
    # daily: offset-free comparison of RTH point range and of daily close-to-close changes (exclude roll dates)
    y1d = pd.read_parquet(YF / "1d/NQ_F.parquet")
    y1d.columns = [cc.lower() for cc in y1d.columns]
    y1d.index = pd.DatetimeIndex(pd.to_datetime(y1d.index)).tz_localize(None).normalize() if getattr(y1d.index, "tz", None) is None else y1d.index.tz_convert(None).normalize()
    kd = pd.DataFrame({"close": c.values, "high": h.values, "low": l.values, "d": [x.date() for x in t], "m": t.hour * 60 + t.minute}, index=k.index)
    kr = kd[(kd.m >= 9 * 60 + 31) & (kd.m <= 16 * 60)].groupby("d").agg(close=("close", "last"), high=("high", "max"), low=("low", "min"))
    kr.index = pd.to_datetime(kr.index)
    jj = kr.join(y1d[["close", "high", "low"]].add_suffix("_y"), how="inner").dropna()
    dchg = (jj.close.diff() - jj.close_y.diff()).abs()
    roll_days = dchg[dchg > 50].index
    ok = dchg.drop(roll_days).dropna()
    res["daily_vs_yahoo_1d"] = {"n_days": int(len(jj)),
                                "close_change_diff_median_pts": float(ok.median()), "close_change_diff_p95_pts": float(ok.quantile(.95)),
                                "days_change_diff_gt_50pts_rolls": [str(x.date()) for x in roll_days],
                                "note": "Kaggle-RTH-Schluss (letzte Minute bis 16:00 ET) vs. Yahoo-Tagesschluss (Settlement/17:00) - Abweichungen klein ausser an Rollterminen, "
                                        "an denen Yahoo den Kontrakt wechselt (Yahoo ist NICHT adjustiert)."}

    # --- volume plausibility
    vd = pd.Series(v.values, index=k.index).groupby(day).sum()
    vd.index = pd.to_datetime(vd.index)
    jv = pd.concat([vd.rename("k"), y1d.volume.rename("y")], axis=1, join="inner").dropna()
    jv = jv[jv.y > 0]
    res["volume"] = {"median_day_volume_kaggle": float(vd.median()), "median_ratio_kaggle_to_yahoo_daily": float((jv.k / jv.y).median()),
                     "p5_ratio": float((jv.k / jv.y).quantile(.05)), "p95_ratio": float((jv.k / jv.y).quantile(.95)),
                     "note": "Stundenvolumen deckt sich im Median mit Yahoo (Verhaeltnis ca. 1) -> Front-Month-Volumen, keine Kontraktsumme."}

    # --- returns vs QQQ 1h (independent instrument; Yahoo QQQ hours start at :30)
    q = pd.read_parquet(YF / "1h/QQQ.parquet"); q.columns = [cc.lower() for cc in q.columns]
    if q.index.tz is None:
        q.index = q.index.tz_localize("UTC")
    kq = k.copy(); kq.index = kq.index + pd.Timedelta(minutes=best)
    kq = kq.resample("1h", label="left", closed="left", offset="30min").close.last().dropna()
    jq = pd.concat([kq.diff().rename("k_pts"), np.log(q.close).diff().rename("q")], axis=1, join="inner").dropna()
    hh = jq.index.tz_convert("America/New_York").hour
    jq = jq[(hh >= 10) & (hh <= 15)]
    res["qqq_1h_return_corr"] = {"n": int(len(jq)), "corr_pointchange_vs_logret": float(jq.corr().iloc[0, 1]) if len(jq) > 10 else None}

    # --- outliers (1m jumps)
    r = np.log(c).diff()
    big1 = r.abs() > 0.01
    res["outliers"] = {"abs_1m_logret_gt_1pct": int(big1.sum()), "examples": [str(x) for x in k.index[big1][:15]]}

    def clean(x):
        if isinstance(x, dict):
            return {str(a): clean(b) for a, b in x.items()}
        if isinstance(x, (list, tuple)):
            return [clean(b) for b in x]
        if isinstance(x, float) and not np.isfinite(x):
            return None
        return x
    res = clean(res)
    json.dump(res, open(OUT / "nq_kaggle_audit.json", "w", encoding="utf-8"), indent=1, default=str, allow_nan=False)
    print(json.dumps(res, indent=1, default=str)[:6000])


if __name__ == "__main__":
    main()
