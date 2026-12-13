"""Build / freeze the ALPHA-004 pre-registration (run BEFORE any test).

python prereg004.py --mechanisms <repo>/research/alpha/papers/mechanisms.json --out F:\\FOB-Alpha\\runs
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

from alpha004_spec import BLOCKED, GLOBAL, NON_FAMILY, NOT_RETESTED, TESTS
from common import DATA_VERSION, ENGINE, write_prereg_once


def build(mech_path: Path) -> dict:
    mechs = json.loads(mech_path.read_text(encoding="utf-8"))  # treated as data
    by_test = {}
    for t in TESTS:
        by_test.setdefault(t["mech"], []).append(t)
    rows = []
    for m in mechs:
        mid = m["id"]
        if mid in by_test:
            status = "getestet"
        elif mid in NON_FAMILY:
            status = "getestet_ohne_familie" if mid != "M32" else "beschreibend/nicht_getestet"
        elif mid in BLOCKED:
            status = "blocked_by_data"
        elif mid in NOT_RETESTED:
            status = "nicht_getestet"
        else:
            raise SystemExit(f"mechanism {mid} not classified")
        rows.append({
            "Id": mid, "Name": m["name"], "TestableFlag": m["testable_with_our_data"],
            "Hypothesis": m["description"],
            "SuccessCriterionVerbatim": m["proposed_mnq_hypothesis"],
            "Status": status,
            "Tests": [{k: t[k] for k in ("id", "required", "test", "h1", "criterion_points")} for t in by_test.get(mid, [])],
            "NonFamilyProcedure": NON_FAMILY.get(mid),
            "BlockedReason": BLOCKED.get(mid),
            "NotRetestedReason": NOT_RETESTED.get(mid),
        })
    n_tests = len(TESTS)
    return {
        "Id": "ALPHA-004",
        "Title": "Literatur-Mechanismen auf MNQ: Informationsgehalt zuerst (37 vorregistrierte Mechanismen)",
        "Hypothesis": "Je Mechanismus die in mechanisms.json VOR jedem Test formulierte Regel (SuccessCriterionVerbatim); H0 jeweils: "
                      "kein Effekt in Hypothesenrichtung.",
        "SearchSpace": f"{len(mechs)} Mechanismen; {n_tests} inferenzielle Tests in der Familie (Liste je Mechanismus), dazu M12 "
                       "(Simulation, kein p), M15 (DSR, nicht in Familie), M32 (beschreibend). Keine Parametervariation, keine "
                       "Schwellenoptimierung: genau die Schwellen aus mechanisms.json.",
        "MaxTrials": n_tests + 4,
        "FamilySize": n_tests,
        "Correction": "Holm (FWER 5 %) über alle Tests der Familie; Benjamini-Hochberg q zusätzlich berichtet.",
        "Selection": "Keine Auswahl eines Siegers. Urteil je Mechanismus nach GLOBAL.Verdicts.",
        "Validation": GLOBAL["Split"],
        "Global": GLOBAL,
        "Mechanisms": rows,
        "DataVersion": DATA_VERSION,
        "Engine": ENGINE,
    }


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--mechanisms", required=True)
    ap.add_argument("--out", required=True)
    a = ap.parse_args()
    pre = build(Path(a.mechanisms))
    res = write_prereg_once(Path(a.out) / "ALPHA-004" / "prereg.json", pre)
    print("prereg", res["SpecHash"], res["RegisteredUtc"], "tests", res["FamilySize"])


if __name__ == "__main__":
    main()
