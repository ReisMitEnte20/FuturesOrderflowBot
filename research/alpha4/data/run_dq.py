"""DQ-Lauf ueber alle heruntergeladenen Datensaetze + lokale Bestaende (nur lesen). Erzeugt Registry.

Ausgabe: F:/FOB-Alpha/alpha4/data/dq/<dataset_id>.json, dq/summary.csv, dq/summary.md
         research/alpha4/data/registry.json
Aufruf: python run_dq.py
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parent))
import dq  # noqa: E402
from common import (CLASS_DOC, DQ_ROOT, FREE_ROOT, REGISTRY_PATH, RESEARCH_ROOT, RESERVED_FROM,  # noqa: E402
                    all_manifests, now_utc_iso, safe_name, sha256_file)

COMPONENTS = {"AAPL", "MSFT", "NVDA", "AMZN", "GOOGL", "META", "AVGO", "TSLA", "COST", "NFLX"}
PROXY = {"NQ=F": "^NDX", "MNQ=F": "^NDX", "ES=F": "^GSPC", "MES=F": "^GSPC"}
V1 = Path("F:/FOB-Alpha/data/v1/candles")
TICKDB = Path("F:/ATAS_Data/TickDB/MNQ/MNQZ6/2026/2026-12-03.parquet")


def _jsonable(o):
    if isinstance(o, (np.integer,)):
        return int(o)
    if isinstance(o, (np.floating,)):
        return float(o)
    if isinstance(o, (pd.Timestamp,)):
        return str(o)
    return str(o)


def load_proxy(sym: str) -> pd.DataFrame | None:
    p = FREE_ROOT / "yfinance" / "1d" / f"{safe_name(sym)}.parquet"
    return pd.read_parquet(p) if p.exists() else None


def run_free(now: pd.Timestamp) -> list[dict]:
    reports = []
    for man in all_manifests(FREE_ROOT):
        path = RESEARCH_ROOT / man["file"]
        df = pd.read_parquet(path)
        sym = man.get("symbol")
        if sym in COMPONENTS:
            man = {**man, "survivorship": True}
        proxies = {sym: load_proxy(PROXY[sym])} if sym in PROXY and man.get("interval") == "1d" else None
        if man["dataset_id"].startswith("kaggle_"):
            # Quelle labelt vermutlich mit Bar-ENDE (erster Bar 18:01): fuer Sessionpruefung auf Bar-Start schieben
            n_nat = int(pd.DatetimeIndex(df.index).isna().sum())
            df = df[~pd.DatetimeIndex(df.index).isna()].copy()
            df.index = df.index - pd.Timedelta(minutes=1)
        rep = dq.run_dataset(df, man, now, proxies)
        if man["dataset_id"].startswith("kaggle_"):
            rep["checks"].append(dq.res("label_shift", "INFO", 0, note="DQ auf Index - 1 min (End-Label-Annahme)"))
            rep["checks"].append(dq.res("dst_nat_rows", "WARN" if n_nat else "OK", n_nat,
                                        note="naive ET-Zeiten in der doppelten Herbststunde/fehlenden Fruehjahrsstunde"))
        rep.update({"file": man["file"], "start": man["start"], "end": man["end"], "sha256": man["sha256"],
                    "bytes": man.get("bytes"), "source": man.get("source"), "license": man.get("license"),
                    "reserved_from": man.get("reserved_from", RESERVED_FROM), "adjustment": man.get("adjustment"),
                    "local": False})
        reports.append(rep)
        print(rep["dataset_id"], rep["status"])
    return reports


def run_local_v1(now: pd.Timestamp) -> list[dict]:
    """FOB-Alpha v1 1m-Kerzen (MNQ, ATAS CandlesAndGeneratedBestPrices, nur Sessionfenster). Nur lesen."""
    out = []
    days = json.load(open(V1 / "days.json", encoding="utf-8-sig"))["days"]
    exp = {(d["session"], d["day"]): d.get("minutesExpected") for d in days if d.get("used")}
    for sess in ("London", "NewYork"):
        f = V1 / f"MNQ_1m_{sess}.csv"
        df = pd.read_csv(f)
        df.index = pd.DatetimeIndex(pd.to_datetime(df.pop("timestamp"), utc=True), name="ts_utc")
        man = {"dataset_id": f"local_v1_MNQ_1m_{sess}", "class": "B", "interval": "1m",
               "known_at_rule": "1m-Bar, Start-Label (Annahme) -> ts + 1 min"}
        res = dq.check_index(df) + dq.check_ohlc(df) + dq.check_volume(df) + [dq.check_tick_grid(df, 0.25),
                                                                               dq.check_dst(df), dq.check_reserved(df)]
        cnt = pd.Series(1, index=df.index).groupby(df.index.tz_convert("UTC").date).sum()
        short = {str(d): int(n) for d, n in cnt.items() if exp.get((sess, str(d))) and n < exp[(sess, str(d))]}
        res.append(dq.res("window_minutes_vs_expected", "WARN" if short else "OK", len(short), sample=dict(list(short.items())[:10]),
                          note="Sessionfenster London 08-11 UTC fest (in UK-Sommerzeit 09-12 Ortszeit); NY 14:30-17 UTC "
                               "bzw. 13:30-16 UTC im Sommer"))
        res.append(dq.res("generated_ticks", "WARN", 1, note="Kerzen aus ATAS CandlesAndGeneratedBestPrices: 1m-OHLCV echt, "
                                                            "Tick-Reihenfolge in der Minute erfunden; kein Overnight"))
        out.append({"dataset_id": man["dataset_id"], "class": "B", "status": dq.overall(res), "rows": len(df),
                    "known_at_rule": man["known_at_rule"], "checks": res,
                    "file": "../data/v1/candles/" + f.name, "start": str(df.index.min()), "end": str(df.index.max()),
                    "sha256": sha256_file(f), "bytes": f.stat().st_size, "local": True,
                    "source": "lokal: ATAS-Replay CandlesAndGeneratedBestPrices (FOB-Alpha v1)", "license": "ATAS-Daten, nur intern",
                    "reserved_from": RESERVED_FROM, "adjustment": "Endloskontrakt MNQ (Roll durch ATAS)"})
        print(man["dataset_id"], out[-1]["status"])
    return out


def run_local_tickdb(now: pd.Timestamp) -> list[dict]:
    """ATAS TickDB (1 Handelstag MNQZ6 2026-12-03, PARTIAL). Nur lesen."""
    if not TICKDB.exists():
        return []
    t = pd.read_parquet(TICKDB, columns=["timestamp_utc", "price", "volume", "aggressor_side", "bid", "ask", "trade_id"])
    t = t.set_index("timestamp_utc")
    t.index.name = "ts_utc"
    res = dq.check_index(t)
    res = [r for r in res if r["check"] != "duplicate_timestamps"]
    dup_ts = int(t.index.duplicated().sum())
    res.append(dq.res("same_timestamp_trades", "INFO", dup_ts, note="mehrere Trades je Zeitstempel sind bei Ticks normal"))
    tt = t.rename(columns={"volume": "qty", "aggressor_side": "side"})
    res.append(dq.check_duplicate_trades(tt))
    p = t["price"].to_numpy()
    off = np.abs(p / 0.25 - np.round(p / 0.25)) > 1e-6
    res.append(dq.res("tick_grid", "OK" if not off.any() else "FAIL", int(off.sum()), tick=0.25))
    side = t["aggressor_side"].astype(str).value_counts().to_dict()
    res.append(dq.res("aggressor_sides", "INFO", len(t), counts={k: int(v) for k, v in side.items()}))
    gaps = t.index.to_series().diff().dt.total_seconds()
    res.append(dq.res("max_gap_seconds", "INFO", 0, max=float(gaps.max())))
    res.append(dq.res("bbo", "WARN", 1, note="atasDataType TradesAndGeneratedBestPrices: Trades echt, Bid/Ask generiert"))
    res.append(dq.res("coverage", "WARN", 1, note="Status PARTIAL laut Manifest (letzter Trade 25 min vor Sessionende)"))
    res.append(dq.check_reserved(t))
    print("local_atas_tickdb", dq.overall(res))
    return [{"dataset_id": "local_atas_tickdb_MNQZ6_2026-12-03", "class": "A", "status": dq.overall(res), "rows": len(t),
             "known_at_rule": "Trade-Zeitstempel (Boersenzeit) = known_at", "checks": res,
             "file": "../../ATAS_Data/TickDB/MNQ/MNQZ6/2026/2026-12-03.parquet", "start": str(t.index.min()),
             "end": str(t.index.max()), "sha256": sha256_file(TICKDB), "bytes": TICKDB.stat().st_size, "local": True,
             "source": "lokal: ATAS Replay ticks via OrderFlowReplayRecorder (TickDB)", "license": "ATAS-Daten, nur intern",
             "reserved_from": RESERVED_FROM, "adjustment": "Einzelkontrakt MNQZ6"}]


def write_reports(reports: list[dict]) -> None:
    DQ_ROOT.mkdir(parents=True, exist_ok=True)
    rows = []
    for r in reports:
        with open(DQ_ROOT / f"{r['dataset_id']}.json", "w", encoding="utf-8") as f:
            json.dump(r, f, indent=2, ensure_ascii=False, default=_jsonable)
        warn = [c["check"] for c in r["checks"] if c["status"] in ("WARN", "FAIL")]
        rows.append({"dataset_id": r["dataset_id"], "class": r["class"], "status": r["status"], "rows": r["rows"],
                     "start": r["start"], "end": r["end"], "issues": ";".join(warn)})
    s = pd.DataFrame(rows).sort_values(["class", "dataset_id"])
    s.to_csv(DQ_ROOT / "summary.csv", index=False)
    with open(DQ_ROOT / "summary.md", "w", encoding="utf-8") as f:
        f.write(f"# DQ-Zusammenfassung ({now_utc_iso()})\n\n| Datensatz | Klasse | Status | Zeilen | Von | Bis | Befunde |\n|---|---|---|---|---|---|---|\n")
        for _, x in s.iterrows():
            f.write(f"| {x.dataset_id} | {x['class']} | {x.status} | {x.rows} | {str(x.start)[:10]} | {str(x.end)[:10]} | {x.issues} |\n")


def write_registry(reports: list[dict]) -> None:
    reg = {"generated_at_utc": now_utc_iso(), "research_root": "F:/FOB-Alpha/alpha4",
           "path_note": "Pfade relativ zur Research-Root; lokale Bestaende ausserhalb mit ../",
           "reserved_from": RESERVED_FROM, "classes": CLASS_DOC, "datasets": []}
    for r in sorted(reports, key=lambda x: (x["class"] or "Z", x["dataset_id"])):
        reg["datasets"].append({
            "id": r["dataset_id"], "class": r["class"], "path": r["file"], "start": r["start"], "end": r["end"],
            "rows": r["rows"], "sha256": r["sha256"], "bytes": r.get("bytes"), "dq_status": r["status"],
            "dq_issues": [c["check"] for c in r["checks"] if c["status"] in ("WARN", "FAIL")],
            "reserved_from": r.get("reserved_from", RESERVED_FROM), "known_at_rule": r.get("known_at_rule"),
            "source": r.get("source"), "local_readonly": r.get("local", False)})
    with open(REGISTRY_PATH, "w", encoding="utf-8") as f:
        json.dump(reg, f, indent=2, ensure_ascii=False, default=_jsonable)


def main() -> None:
    now = pd.Timestamp.now(tz="UTC")
    reports = run_free(now) + run_local_v1(now) + run_local_tickdb(now)
    write_reports(reports)
    write_registry(reports)
    print(len(reports), "Datensaetze geprueft")


if __name__ == "__main__":
    main()
