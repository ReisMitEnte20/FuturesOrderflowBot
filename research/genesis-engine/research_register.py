"""Forschungsregister (maschinenlesbar): Zweckbindung der Zeitraeume + Experiment-Protokoll + Einfrier-Pruefung.

  check_use(start, end, purpose)  -> wirft RegisterViolation, wenn ein Zeitraum fuer diesen Zweck nicht freigegeben ist
                                     (z. B. 'optimization' auf VAL/FINAL/CMP, 'final_once' ein zweites Mal)
  log_experiment(...)             -> haengt jede getestete Konfiguration an das Protokoll an (auch Fehlschlaege)
  counts()                        -> Anzahl getesteter Strategien/Konfigurationen (fuer das Dashboard)
  verify_freeze()                 -> prueft die SHA-256 des eingefrorenen Registers (Markdown + JSON)
"""
from __future__ import annotations

import hashlib
import json
import os
from datetime import date, datetime, timezone

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
SPLIT = os.path.join(HERE, "research_split.json")
REGISTER_MD = os.path.join(REPO, "docs", "genesis", "GENESIS_RESEARCH_REGISTER.md")
LOCK = os.path.join(REPO, "docs", "genesis", "GENESIS_RESEARCH_REGISTER.lock.json")
LOG = os.environ.get("FOB_EXPERIMENT_LOG", os.path.join(REPO, "docs", "genesis", "register", "EXPERIMENT_LOG.jsonl"))


class RegisterViolation(RuntimeError):
    pass


def load_split(path: str = SPLIT) -> dict:
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def blocks_for(start: str, end: str, split: dict | None = None) -> list[dict]:
    s = split or load_split()
    a, b = date.fromisoformat(start), date.fromisoformat(end)
    out = [blk for blk in s["blocks"] if date.fromisoformat(blk["from"]) <= b and a <= date.fromisoformat(blk["to"])]
    return out


def check_use(start: str, end: str, purpose: str, split: dict | None = None, log_path: str = LOG) -> list[str]:
    """Freigabe pruefen. 'final_once' ist je Block genau einmal erlaubt (danach gilt der Block als geoeffnet)."""
    blks = blocks_for(start, end, split)
    if not blks:
        raise RegisterViolation(f"{start}..{end}: kein Registerblock (nicht freigegeben)")
    for blk in blks:
        if purpose not in blk["allowed"]:
            raise RegisterViolation(f"{start}..{end}: Zweck '{purpose}' im Block {blk['id']} ({blk['label']}) nicht erlaubt; "
                                    f"erlaubt: {', '.join(blk['allowed'])}")
        if purpose == "final_once" and any(e.get("block") == blk["id"] and e.get("purpose") == "final_once"
                                           for e in _read_log(log_path)):
            raise RegisterViolation(f"Block {blk['id']} wurde bereits einmal final geoeffnet - keine zweite Auswertung")
    return [b["id"] for b in blks]


def _read_log(path: str) -> list[dict]:
    if not os.path.exists(path):
        return []
    with open(path, encoding="utf-8") as f:
        return [json.loads(l) for l in f if l.strip()]


def log_experiment(strategy: str, config_id: str, params: dict, start: str, end: str, purpose: str, result: dict,
                   log_path: str = LOG, split: dict | None = None) -> dict:
    ids = check_use(start, end, purpose, split, log_path)
    rec = {"utc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"), "registerVersion": (split or load_split())["registerVersion"],
           "strategy": strategy, "configId": config_id, "params": params, "from": start, "to": end,
           "purpose": purpose, "block": ids[0] if len(ids) == 1 else ids, "result": result}
    os.makedirs(os.path.dirname(log_path), exist_ok=True)
    with open(log_path, "a", encoding="utf-8") as f:
        f.write(json.dumps(rec, ensure_ascii=False) + "\n")
    return rec


def counts(log_path: str = LOG) -> dict:
    e = _read_log(log_path)
    return {"strategies": len({x["strategy"] for x in e}), "configurations": len({(x["strategy"], x["configId"]) for x in e}),
            "runs": len(e)}


def sha256(path: str) -> str:
    with open(path, "rb") as f:
        return hashlib.sha256(f.read().replace(b"\r\n", b"\n")).hexdigest()


def verify_freeze(lock_path: str = LOCK) -> dict:
    """Eingefrorenes Register unveraendert? (Zeilenenden normalisiert, damit Git-autocrlf keinen Fehlalarm erzeugt.)"""
    if not os.path.exists(lock_path):
        return {"frozen": False, "ok": False, "why": "kein Lock"}
    with open(lock_path, encoding="utf-8") as f:
        lk = json.load(f)
    bad = [p for p, h in lk["sha256"].items() if sha256(os.path.join(REPO, p)) != h]
    return {"frozen": True, "ok": not bad, "version": lk["version"], "frozenUtc": lk["frozenUtc"], "changed": bad}


def freeze(version: str) -> dict:
    files = ["docs/genesis/GENESIS_RESEARCH_REGISTER.md", "research/genesis-engine/research_split.json"]
    lk = {"version": version, "frozenUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
          "rule": "Aenderungen nur als neue Version mit Begruendung; Zeitraeume nie umetikettieren.",
          "sha256": {p: sha256(os.path.join(REPO, p)) for p in files}}
    with open(LOCK, "w", encoding="utf-8") as f:
        json.dump(lk, f, indent=1)
    return lk


if __name__ == "__main__":
    import sys
    if len(sys.argv) > 2 and sys.argv[1] == "freeze":
        print(json.dumps(freeze(sys.argv[2]), indent=1))
    else:
        print(json.dumps({"freeze": verify_freeze(), "counts": counts()}, indent=1))
