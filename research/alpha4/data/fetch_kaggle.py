"""Kaggle: NQ-1-Minuten-Bars 2022-2025 (tgtanalytics, Lizenzangabe CC0, Download ohne Login).

VORBEHALT: Ursprung der Daten vom Uploader nicht dokumentiert; CC0-Angabe nicht verifizierbar.
Nur interne Forschung, nicht weitergeben. Nicht geladen: youneseloiarm/nasdaq-cme-future-nq
("obtained from TradingView" -> TradingView-Bedingungen verbieten Weitergabe, CC0 daher unglaubwuerdig).

Aufruf: python fetch_kaggle.py
"""
from __future__ import annotations

import sys
import zipfile
from pathlib import Path

import pandas as pd
import requests

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import FREE_ROOT, USER_AGENT, assert_budget, sha256_file, write_dataset  # noqa: E402

REF = "tgtanalytics/nq-futures-1min-bar-2022-2025"
URL = f"https://www.kaggle.com/api/v1/datasets/download/{REF}"
BASE = FREE_ROOT / "kaggle" / "tgtanalytics_nq_1m"


def download() -> Path:
    raw = BASE / "raw"
    raw.mkdir(parents=True, exist_ok=True)
    z = raw / "archive.zip"
    if not z.exists():
        with requests.get(URL, headers={"User-Agent": USER_AGENT}, timeout=300, stream=True) as r:
            r.raise_for_status()
            with open(z, "wb") as f:
                for chunk in r.iter_content(1 << 20):
                    f.write(chunk)
    with zipfile.ZipFile(z) as zf:
        for n in zf.namelist():
            if ".." in n or n.startswith(("/", "\\")):
                raise RuntimeError(f"unsicherer Pfad im Archiv: {n}")
        zf.extractall(raw / "extracted")
    return z


def convert(z: Path) -> dict:
    csvs = sorted((BASE / "raw" / "extracted").rglob("*.csv"))
    if len(csvs) != 1:
        raise RuntimeError(f"erwartet genau 1 CSV, gefunden: {csvs}")
    df = pd.read_csv(csvs[0])
    df.columns = [c.strip().lower().replace(" ", "_") for c in df.columns]
    tcol = next(c for c in df.columns if "time" in c or "date" in c)
    ts = pd.to_datetime(df[tcol], format="%m/%d/%Y %H:%M")
    ts_et = ts.dt.tz_localize("America/New_York", ambiguous="NaT", nonexistent="NaT")
    df = df.drop(columns=[tcol])
    df["ts_et_raw"] = ts.astype(str)
    df["dst_ambiguous_or_missing"] = ts_et.isna()
    df.index = pd.DatetimeIndex(ts_et.dt.tz_convert("UTC"), name="ts_utc")
    df["ts_et"] = df.index.tz_convert("America/New_York").strftime("%Y-%m-%d %H:%M:%S%z")
    return write_dataset(df, BASE / "NQ_1m_2022_2025.parquet", {
        "dataset_id": "kaggle_tgtanalytics_NQ_1m",
        "source": f"Kaggle-Datensatz {REF} (Uploader-Angabe: Dez 2022 - Dez 2025, ET, RTH+ETH)",
        "query": URL, "zip_sha256": sha256_file(z), "csv_name": csvs[0].name,
        "timezone": "Quelle: naive US-Eastern-Zeit; erster Bar 18:01 nach Sessionstart 18:00 -> vermutlich Bar-ENDE-Label "
                    "(nicht dokumentiert); Index = Quell-Label nach UTC; "
                    "mehrdeutige/fehlende Zeiten an DST-Umstellungen -> NaT, Flag dst_ambiguous_or_missing",
        "class": "C", "adjustment": "laut Fremd-Notebook Endloskontrakt mit Rolls, Methode/Rolltermine undokumentiert; "
                                     "Quelle endet am 11.12.2025 abends (Tabellenlimit 1.048.576 Zeilen)",
        "known_at_rule": "1-Minuten-Bar: Label vermutlich Bar-Ende -> bekannt ab ts (bei Bar-Start-Label waere es ts + 1 min; konservativ ts + 1 min verwenden)",
        "license": "Uploader-Angabe CC0 (https://www.kaggle.com/datasets/" + REF + "); Ursprung undokumentiert -> "
                   "Rechtslage ungeklaert, nur intern, nicht weitergeben; Kaggle Terms https://www.kaggle.com/terms",
        "provenance_warning": "Datenquelle des Uploaders unbekannt; nicht mit Primaerdaten verifiziert",
    })


if __name__ == "__main__":
    assert_budget()
    m = convert(download())
    print(m["rows"], m["start"], m["end"], m["columns"])
