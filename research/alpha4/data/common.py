"""Gemeinsame Helfer fuer ALPHA-IV-Marktdaten: Pfade, Manifeste, SHA256, Reservierung.

Keine Marktdaten im Repo: alle Datensaetze liegen unter RESEARCH_ROOT (F:/FOB-Alpha/alpha4).
"""
from __future__ import annotations

import hashlib
import json
import os
from datetime import datetime, timezone
from pathlib import Path

import pandas as pd

RESEARCH_ROOT = Path(os.environ.get("ALPHA4_ROOT", "F:/FOB-Alpha/alpha4"))
DATA_ROOT = RESEARCH_ROOT / "data"
FREE_ROOT = DATA_ROOT / "free"
DQ_ROOT = DATA_ROOT / "dq"
REPO_DATA_DIR = Path(__file__).resolve().parent
REGISTRY_PATH = REPO_DATA_DIR / "registry.json"

# Forward/Out-of-Sample: alle Daten ab diesem Handelstag sind reserviert.
RESERVED_FROM = "2026-12-14"
USER_AGENT = "Mozilla/5.0 (research data client)"

CLASS_DOC = {
    "A": "echte MNQ-Einzeltrades",
    "B": "MNQ-Minutenkerzen",
    "C": "NQ-Daten",
    "D": "ETF/Index-Proxy",
    "E": "Makro/Kontext",
    "F": "synthetisch",
}


def now_utc_iso() -> str:
    return datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def rel_to_root(path: Path) -> str:
    return Path(path).resolve().relative_to(RESEARCH_ROOT.resolve()).as_posix()


def write_dataset(df: pd.DataFrame, path: Path, manifest: dict) -> dict:
    """Schreibt Parquet + <name>.manifest.json. Pflichtfelder werden ergaenzt."""
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    df.to_parquet(path, index=True)
    idx = df.index
    m = {
        "dataset_id": manifest.get("dataset_id") or path.stem,
        "file": rel_to_root(path),
        "rows": int(len(df)),
        "start": str(idx.min()) if len(df) else None,
        "end": str(idx.max()) if len(df) else None,
        "columns": [str(c) for c in df.columns],
        "sha256": sha256_file(path),
        "bytes": path.stat().st_size,
        "retrieved_at_utc": manifest.get("retrieved_at_utc") or now_utc_iso(),
        "reserved_from": RESERVED_FROM,
    }
    for k, v in manifest.items():
        m.setdefault(k, v)
    for req in ("source", "query", "timezone", "class", "adjustment", "known_at_rule"):
        m.setdefault(req, None)
    with open(path.with_suffix(".manifest.json"), "w", encoding="utf-8") as f:
        json.dump(m, f, indent=2, ensure_ascii=False, default=str)
    return m


def read_manifest(parquet_path: Path) -> dict:
    with open(Path(parquet_path).with_suffix(".manifest.json"), encoding="utf-8") as f:
        return json.load(f)


def all_manifests(root: Path = FREE_ROOT) -> list[dict]:
    out = []
    for p in sorted(Path(root).rglob("*.manifest.json")):
        with open(p, encoding="utf-8") as f:
            out.append(json.load(f))
    return out


def safe_name(symbol: str) -> str:
    return (symbol.replace("^", "IDX_").replace("=", "_").replace(".", "_")
            .replace("/", "_").replace("-", "_"))


def free_space_gb(drive: str = "F:/") -> float:
    import shutil
    return shutil.disk_usage(drive).free / 1e9


def dir_size_gb(path: Path) -> float:
    return sum(p.stat().st_size for p in Path(path).rglob("*") if p.is_file()) / 1e9


def assert_budget(max_gb: float = 20.0, min_free_gb: float = 30.0) -> None:
    used = dir_size_gb(DATA_ROOT) if DATA_ROOT.exists() else 0.0
    free = free_space_gb()
    if used > max_gb:
        raise RuntimeError(f"Datenbudget ueberschritten: {used:.2f} GB > {max_gb} GB")
    if free < min_free_gb:
        raise RuntimeError(f"Zu wenig Platz auf F: ({free:.1f} GB)")
