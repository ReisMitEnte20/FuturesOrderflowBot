"""ALPHA IV experiment registry (SQLite on F:, append-only).

Every configuration that is run - including aborted and rejected ones - gets one row
keyed by a hash of (hypothesis, params, data fingerprint, code version). Re-running an
identical configuration returns the cached result instead of recomputing (resume).
"""
from __future__ import annotations

import hashlib
import json
import os
import sqlite3
import subprocess
import time
from pathlib import Path
from typing import Any

ROOT = Path(os.environ.get("ALPHA4_ROOT", "F:/FOB-Alpha/alpha4"))
DB_PATH = ROOT / "state" / "experiments.sqlite"

SCHEMA = """
CREATE TABLE IF NOT EXISTS experiments (
  config_hash TEXT PRIMARY KEY,
  hypothesis_id TEXT NOT NULL,
  stage TEXT NOT NULL,            -- event_study | screening | deepening | validation | sealed | prop
  split TEXT NOT NULL,            -- dev | val | sealed | explorative
  data_class TEXT NOT NULL,
  data_fingerprint TEXT NOT NULL,
  params_json TEXT NOT NULL,
  code_version TEXT NOT NULL,
  status TEXT NOT NULL,           -- ok | rejected | aborted | error
  result_json TEXT,
  created_utc TEXT NOT NULL,
  seconds REAL
);
CREATE TABLE IF NOT EXISTS sealed_openings (
  hypothesis_id TEXT NOT NULL,
  config_hash TEXT NOT NULL,
  opened_utc TEXT NOT NULL,
  note TEXT
);
"""


def _canon(obj: Any) -> str:
    return json.dumps(obj, sort_keys=True, separators=(",", ":"), default=str)


def code_version() -> str:
    try:
        repo = Path(__file__).resolve().parents[3]
        out = subprocess.run(["git", "-C", str(repo), "rev-parse", "--short", "HEAD"],
                             capture_output=True, text=True, timeout=10)
        return out.stdout.strip() or "unknown"
    except Exception:
        return "unknown"


def fingerprint_frame(df) -> str:
    """Stable fingerprint of a pandas frame (shape, index range, column sums)."""
    h = hashlib.sha256()
    h.update(str(df.shape).encode())
    if len(df):
        h.update(str(df.index[0]).encode())
        h.update(str(df.index[-1]).encode())
        for c in df.columns:
            try:
                h.update(f"{c}:{float(df[c].astype(float).sum()):.6f}".encode())
            except Exception:
                h.update(f"{c}:{len(df[c])}".encode())
    return h.hexdigest()[:16]


def config_hash(hypothesis_id: str, stage: str, split: str, params: dict, data_fp: str) -> str:
    payload = _canon({"h": hypothesis_id, "s": stage, "sp": split, "p": params, "d": data_fp})
    return hashlib.sha256(payload.encode()).hexdigest()[:20]


class Registry:
    def __init__(self, path: Path | str = DB_PATH):
        self.path = Path(path)
        self.path.parent.mkdir(parents=True, exist_ok=True)
        self.con = sqlite3.connect(str(self.path))
        self.con.executescript(SCHEMA)
        self.version = code_version()

    def get(self, chash: str) -> dict | None:
        row = self.con.execute("SELECT status, result_json FROM experiments WHERE config_hash=?", (chash,)).fetchone()
        if not row:
            return None
        return {"status": row[0], "result": json.loads(row[1]) if row[1] else None}

    def record(self, *, hypothesis_id: str, stage: str, split: str, data_class: str, data_fp: str,
               params: dict, status: str, result: dict | None, seconds: float | None = None) -> str:
        chash = config_hash(hypothesis_id, stage, split, params, data_fp)
        self.con.execute(
            "INSERT OR REPLACE INTO experiments VALUES (?,?,?,?,?,?,?,?,?,?,?,?)",
            (chash, hypothesis_id, stage, split, data_class, data_fp, _canon(params), self.version,
             status, _canon(result) if result is not None else None,
             time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()), seconds))
        self.con.commit()
        return chash

    def run(self, fn, *, hypothesis_id: str, stage: str, split: str, data_class: str, data_fp: str,
            params: dict, force: bool = False) -> dict:
        """Run fn(params) once per config; cached results are returned on resume."""
        chash = config_hash(hypothesis_id, stage, split, params, data_fp)
        if not force:
            cached = self.get(chash)
            if cached and cached["status"] in ("ok", "rejected"):
                return cached["result"]
        t0 = time.time()
        try:
            result = fn(params)
            status = "ok"
        except Exception as exc:  # recorded, never hidden
            result = {"error": f"{type(exc).__name__}: {exc}"}
            status = "error"
        self.record(hypothesis_id=hypothesis_id, stage=stage, split=split, data_class=data_class,
                    data_fp=data_fp, params=params, status=status, result=result, seconds=time.time() - t0)
        return result

    def open_sealed(self, hypothesis_id: str, chash: str, note: str = "") -> None:
        n = self.con.execute("SELECT COUNT(*) FROM sealed_openings WHERE hypothesis_id=?", (hypothesis_id,)).fetchone()[0]
        if n:
            raise RuntimeError(f"sealed data already opened for {hypothesis_id}")
        self.con.execute("INSERT INTO sealed_openings VALUES (?,?,?,?)",
                         (hypothesis_id, chash, time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()), note))
        self.con.commit()

    def count(self, hypothesis_id: str | None = None) -> int:
        if hypothesis_id:
            return self.con.execute("SELECT COUNT(*) FROM experiments WHERE hypothesis_id=?", (hypothesis_id,)).fetchone()[0]
        return self.con.execute("SELECT COUNT(*) FROM experiments").fetchone()[0]

    def rows(self):
        cur = self.con.execute("SELECT * FROM experiments ORDER BY created_utc")
        cols = [d[0] for d in cur.description]
        return [dict(zip(cols, r)) for r in cur.fetchall()]
