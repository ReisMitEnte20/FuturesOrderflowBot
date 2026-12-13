"""Builds ALPHA_RESEARCH_EXPORT (docs/alpha/RESEARCH_EXPORT.md).

Inputs (local, never committed):
  --data   research data snapshot (candles/, footprint1m/)          default: <alpha home>/data/v1
  --ref    C# reference export (dotnet run --project src/TradingBot.AlphaLab -- export)   default: <alpha home>/export-staging/reference
  --runs   reference runs (lucid-eval30-runs, lucid-eval60-runs, nypoc-runs) and ALPHA study reports
Outputs:
  <out>/ALPHA_RESEARCH_EXPORT_FULL_<date>.zip       raw market data + reference   -> LOCAL USE ONLY until the data licence is checked
  <out>/ALPHA_RESEARCH_EXPORT_SHAREABLE_<date>.zip  no raw market data (configs, reference signals/trades/results, local runner)
No credentials, account identifiers, private DLLs or personal data are exported (privacy scan at the end, counts only).

Run: python -I research/alpha/export/build_research_export.py --out D:/ALPHA_RESEARCH_EXPORT
"""
from __future__ import annotations

import argparse
import gzip
import hashlib
import json
import os
import re
import shutil
import sys
import zipfile
from datetime import datetime, timezone
from pathlib import Path

import pandas as pd
import pyarrow as pa
import pyarrow.parquet as pq

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[2]


def alpha_home() -> Path:
    env = os.environ.get("FOB_ALPHA_HOME")
    if env:
        return Path(env)
    cfg = Path(os.environ.get("APPDATA", "")) / "FOB" / "alpha-local.json"
    if cfg.exists():
        return Path(json.loads(cfg.read_text(encoding="utf-8"))["home"])
    return Path.home() / "FOB-Alpha"


def write_parquet(df: pd.DataFrame, path: Path):
    path.parent.mkdir(parents=True, exist_ok=True)
    pq.write_table(pa.Table.from_pandas(df, preserve_index=False), path, compression="zstd")


def ts(s):
    return pd.to_datetime(s, utc=True)


def build_market(data: Path, ref: Path, stage: Path) -> dict:
    lv = pd.read_csv(ref / "sessions_levels.csv")
    days = json.loads((data / "candles" / "days.json").read_text(encoding="utf-8"))
    q = pd.DataFrame(days["days"])
    q = q.rename(columns={"start": "recording_start_utc", "end": "recording_end_utc", "minutes": "minutes_recorded", "minutesExpected": "minutes_expected",
                          "recordingId": "recording_id", "jobId": "job_id"})
    q["session_id"] = q["session"] + ":" + q["day"]
    keep = ["session_id", "clean", "coverage", "drops", "minutes_recorded", "minutes_expected", "used", "reason", "recording_id"]
    sess = lv.merge(q[keep], on="session_id", how="left")
    for c in ("start_utc", "end_utc", "close_out_utc"):
        sess[c] = ts(sess[c])
    sess["clean"] = sess["clean"].astype("boolean")
    write_parquet(sess, stage / "data" / "sessions.parquet")
    valid = set(sess["session_id"])

    bars, levels, profiles = [], [], []
    for key in ("London", "NewYork"):
        c = pd.read_csv(data / "candles" / f"MNQ_1m_{key}.csv")
        c["t_open_utc"] = ts(c["timestamp"])
        c["day"] = c["t_open_utc"].dt.strftime("%Y-%m-%d")
        c["session"] = key
        c["session_id"] = key + ":" + c["day"]
        bars.append(c.drop(columns=["timestamp"]))
    bars = pd.concat(bars)
    win = sess.set_index("session_id")[["start_utc", "end_utc"]]
    bars = bars[bars["session_id"].isin(valid)].join(win, on="session_id")
    bars = bars[(bars["t_open_utc"] >= bars["start_utc"]) & (bars["t_open_utc"] < bars["end_utc"])].drop(columns=["start_utc", "end_utc"])

    fp_rows = []
    for sid in sorted(valid):
        key, day = sid.split(":")
        p = data / "footprint1m" / f"{key}_{day}.json.gz"
        if not p.exists():
            continue
        with gzip.open(p, "rt", encoding="utf-8") as f:
            doc = json.load(f)
        for m in doc["minutes"]:
            t = m["t"]
            fp_rows.append((sid, t, m.get("v"), m.get("ask"), m.get("bid"), m.get("n")))
            for price, bid, ask, n in m["lv"]:
                levels.append((sid, t, price, bid, ask, n))
    fpm = pd.DataFrame(fp_rows, columns=["session_id", "t", "fp_volume", "fp_ask_volume", "fp_bid_volume", "fp_trades"])
    fpm["t_open_utc"] = ts(fpm["t"])
    fpm = fpm.drop(columns=["t"])
    fpm["fp_delta"] = fpm["fp_ask_volume"] - fpm["fp_bid_volume"]
    bars = bars.merge(fpm, on=["session_id", "t_open_utc"], how="left")
    cols = ["session_id", "session", "day", "t_open_utc", "open", "high", "low", "close", "volume", "fp_volume", "fp_ask_volume", "fp_bid_volume", "fp_delta", "fp_trades"]
    bars = bars[cols].sort_values(["t_open_utc"]).reset_index(drop=True)
    write_parquet(bars, stage / "data" / "bars_1m.parquet")

    lvl = pd.DataFrame(levels, columns=["session_id", "t", "price", "bid_volume", "ask_volume", "trades"])
    lvl["t_open_utc"] = ts(lvl["t"])
    lvl = lvl.drop(columns=["t"])[["session_id", "t_open_utc", "price", "bid_volume", "ask_volume", "trades"]]
    write_parquet(lvl, stage / "data" / "footprint_levels.parquet")
    vp = lvl.groupby(["session_id", "price"], as_index=False)[["bid_volume", "ask_volume", "trades"]].sum()
    vp["volume"] = vp["bid_volume"] + vp["ask_volume"]
    vp["delta"] = vp["ask_volume"] - vp["bid_volume"]
    write_parquet(vp, stage / "data" / "volume_profiles.parquet")
    return dict(sessions=len(sess), bars=len(bars), footprint_levels=len(lvl), profile_rows=len(vp),
                sessions_with_footprint=int(fpm["session_id"].nunique()))


def build_reference(ref: Path, runs: Path, stage: Path) -> dict:
    out = stage / "reference"
    out.mkdir(parents=True, exist_ok=True)
    counts = {}
    for f in sorted(ref.glob("*.csv")):
        df = pd.read_csv(f)
        for c in [c for c in df.columns if c.endswith("_utc")]:
            df[c] = ts(df[c])
        write_parquet(df, out / (f.stem + ".parquet"))
        shutil.copy2(f, out / f.name)
        counts[f.stem] = len(df)
    for f in ("strategy_params.json", "reference_summary.json"):
        shutil.copy2(ref / f, out / f)
    # historical reference runs (summaries, frozen configs, outcomes) + ALPHA reports
    hist = stage / "reference" / "historical_runs"
    for sub, names in (("lucid-eval30-runs/e30-20261210-192233", None), ("lucid-eval60-runs/e60-20261211-011303", None), ("nypoc-runs", None)):
        src = runs / "reference" / sub
        if src.exists():
            dst = hist / sub
            dst.mkdir(parents=True, exist_ok=True)
            for f in src.iterdir():
                if f.is_file():
                    shutil.copy2(f, dst / f.name)
    alpha = runs / "runs"
    if alpha.exists():
        for f in list(alpha.glob("*.json")) + list(alpha.glob("ALPHA-*/*.json")):
            dst = stage / "reference" / "alpha_studies" / f.relative_to(alpha)
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(f, dst)
    return counts


def copy_static(stage: Path):
    for rel in ("config/instruments", "config/fees", "config/propfirms", "config/sessions", "config/calendars"):
        src = REPO / rel
        for f in src.glob("*.json"):
            if ".local." in f.name:
                continue
            dst = stage / "config" / Path(rel).name / f.name
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(f, dst)
    shutil.copytree(HERE / "package" / "python", stage / "python", dirs_exist_ok=True)
    for f in (HERE / "package").glob("*.md"):
        shutil.copy2(f, stage / f.name)
    for rel in ("research/alpha/inventory/strategies.json", "research/alpha/inventory/gaps.json", "docs/alpha/RESEARCH_INVENTORY.md", "docs/alpha/RESEARCH_GAPS.md",
                "docs/CODEX_HANDOFF.md", "docs/alpha/PROJECT_ALPHA.md"):
        p = REPO / rel
        if p.exists():
            dst = stage / "project" / Path(rel).name
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(p, dst)


def privacy_scan(stage: Path) -> dict:
    """Counts only: candidate private strings (ATAS connector config values, user profile name) found in the package."""
    cands = set()
    cnf = Path(os.environ.get("APPDATA", "")) / "ATAS" / "Connectors.cnf"
    if cnf.exists():
        raw = cnf.read_text(encoding="utf-8", errors="ignore")
        for m in re.findall(r'"([^"<>]{6,})"|>([^<>]{6,})<', raw):
            v = (m[0] or m[1]).strip()
            if v and not re.fullmatch(r"[0-9.\-:]+|true|false", v, flags=re.I) and " " not in v[:3]:
                cands.add(v)
    # Public vendor/connector type names (already in the public example configs) are not private.
    cands -= {"Rithmic", "CQG", "AMP Futures", "AmpFutures", "Simulator", "Replay"}
    user = Path.home().name
    hits = {"connector_values": 0, "user_profile_name": 0, "files_scanned": 0}
    for f in stage.rglob("*"):
        if not f.is_file() or f.suffix in (".parquet",):
            continue
        txt = f.read_text(encoding="utf-8", errors="ignore")
        hits["files_scanned"] += 1
        hits["connector_values"] += sum(1 for c in cands if c in txt)
        if user and user in txt:
            hits["user_profile_name"] += 1
    return hits


def checksums(stage: Path):
    lines = []
    for f in sorted(stage.rglob("*")):
        if f.is_file() and f.name != "CHECKSUMS.sha256":
            h = hashlib.sha256(f.read_bytes()).hexdigest()
            lines.append(f"{h}  {f.relative_to(stage).as_posix()}")
    (stage / "CHECKSUMS.sha256").write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    return len(lines)


def zip_dir(stage: Path, zpath: Path, include):
    zpath.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(zpath, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as z:
        for f in sorted(stage.rglob("*")):
            rel = f.relative_to(stage).as_posix()
            if f.is_file() and include(rel):
                z.write(f, "ALPHA_RESEARCH_EXPORT/" + rel)


def main():
    home = alpha_home()
    ap = argparse.ArgumentParser()
    ap.add_argument("--data", default=str(home / "data" / "v1"))
    ap.add_argument("--ref", default=str(home / "export-staging" / "reference"))
    ap.add_argument("--runs", default=str(home))
    ap.add_argument("--stage", default=str(home / "export-staging" / "ALPHA_RESEARCH_EXPORT"))
    ap.add_argument("--out", required=True)
    a = ap.parse_args()
    stage = Path(a.stage)
    if stage.exists():
        shutil.rmtree(stage)
    stage.mkdir(parents=True)
    market = build_market(Path(a.data), Path(a.ref), stage)
    refc = build_reference(Path(a.ref), Path(a.runs), stage)
    copy_static(stage)
    params = json.loads((stage / "reference" / "strategy_params.json").read_text(encoding="utf-8"))
    manifest = dict(name="ALPHA_RESEARCH_EXPORT", created_utc=datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"), instrument="MNQ",
                    data_version=params["data_version"], engine=params["engine"], signal_version=params["signal_version"], market=market, reference=refc,
                    timezone="all timestamps UTC", price_unit="index points; tick 0.25; point value 2.00 USD")
    manifest["licence_note"] = ("Files under data/ (bars, footprint levels, volume profiles) are raw market data derived from the owner's ATAS recordings of CME data: "
                                "local use only until redistribution rights (CME / data vendor / ATAS terms) are confirmed. The SHAREABLE package excludes them.")
    (stage / "manifest.json").write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    priv = privacy_scan(stage)
    n = checksums(stage)
    day = datetime.now().strftime("%Y%m%d")
    out = Path(a.out)
    full = out / f"ALPHA_RESEARCH_EXPORT_FULL_{day}.zip"
    share = out / f"ALPHA_RESEARCH_EXPORT_SHAREABLE_{day}.zip"
    raw = ("data/bars_1m.parquet", "data/footprint_levels.parquet", "data/volume_profiles.parquet")
    zip_dir(stage, full, lambda rel: True)
    zip_dir(stage, share, lambda rel: rel not in raw)
    for z in (full, share):
        (z.with_suffix(".zip.sha256")).write_text(hashlib.sha256(z.read_bytes()).hexdigest() + "  " + z.name + "\n", encoding="utf-8", newline="\n")
    print(json.dumps(dict(stage=str(stage), files=n, market=market, privacy=priv, full=str(full), full_mb=round(full.stat().st_size / 1e6, 1),
                          shareable=str(share), shareable_mb=round(share.stat().st_size / 1e6, 1)), indent=2))
    return 0 if priv["connector_values"] == 0 and priv["user_profile_name"] == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
