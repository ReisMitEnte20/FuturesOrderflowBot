"""Haengt eigene (vom Agenten selbst gelesene) Bewertungen an reviews.jsonl an.

Eingabe: JSON-Zeilen auf stdin. Pflicht: paper_id, title, access_level (3 = Abstract selbst gelesen,
4 = Volltext gelesen, 5 = Methodik verstanden). Unbekannte Felder bleiben null (nie raten).
Optional "hs": kompakter deutscher Satzblock fuer die Hindsight-Warteschlange (max ~600 Zeichen,
Ziffernketten > 6 werden entfernt).
"""
import json
import os
import re
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
# Parallelbetrieb (Phase 2): ALPHA4_REVIEWS_OUT / ALPHA4_HQ_OUT zeigen auf eigene Teildateien (parts/), merge_reviews.py fuehrt zusammen.
OUT = Path(os.environ.get("ALPHA4_REVIEWS_OUT") or HERE / "reviews.jsonl")
HQ = Path(os.environ.get("ALPHA4_HQ_OUT") or "F:/FOB-Alpha/alpha4/lit/hindsight_queue.jsonl")


def other_levels() -> dict:
    """Stufen aus allen anderen Bewertungsdateien (Hauptdatei + Teildateien), damit kein Paper doppelt bewertet wird."""
    lv = {}
    for f in [HERE / "reviews.jsonl", *sorted((HERE / "parts").glob("reviews_*.jsonl"))]:
        if f.resolve() == OUT.resolve() or not f.exists():
            continue
        for line in f.open(encoding="utf-8"):
            if line.strip():
                o = json.loads(line); lv[o["paper_id"]] = max(lv.get(o["paper_id"], 0), int(o["access_level"]))
    return lv
FIELDS = ["paper_id", "title", "authors", "year", "doi", "url", "source", "access_level", "publication_status", "market",
          "period", "data_frequency", "data_needed", "mechanism", "original_hypothesis", "entry_logic", "exit_logic",
          "risk_model", "transaction_costs", "robustness_tested", "key_results", "counterarguments", "lookahead_risks",
          "data_issues", "selection_bias", "transfer_mnq", "transfer_prop", "complement_to_P0", "adjustments_needed",
          "implementation_effort", "our_status", "related", "data_class", "fulltext_sections_read", "reviewed_at"]


def sanitize(s: str) -> str:
    s = re.sub(r"\d{7,}", "", s)
    s = re.sub(r"\s+", " ", s).strip()
    return s[:600]


def main():
    have, levels, lines = set(), {}, []
    if OUT.exists():
        for line in OUT.open(encoding="utf-8"):
            if line.strip():
                o = json.loads(line)
                have.add(o["paper_id"])
                levels[o["paper_id"]] = int(o["access_level"])
                lines.append(o)
    others = other_levels()
    n = 0
    for line in sys.stdin:
        line = line.strip()
        if not line:
            continue
        d = json.loads(line)
        assert d.get("paper_id") and d.get("title") and int(d.get("access_level", 0)) in (3, 4, 5), d.get("paper_id")
        if others.get(d["paper_id"], 0) >= int(d["access_level"]):
            print("skip duplicate (other file)", d["paper_id"])
            continue
        if d["paper_id"] in have:
            if int(d["access_level"]) > levels[d["paper_id"]]:
                # Hoeherstufung nur durch neue eigene Lektuere (z. B. Volltext): alten Eintrag ersetzen
                lines = [o for o in lines if o["paper_id"] != d["paper_id"]]
                with OUT.open("w", encoding="utf-8") as f:
                    for o in lines:
                        f.write(json.dumps(o, ensure_ascii=False) + "\n")
                have.discard(d["paper_id"])
                print("upgrade", d["paper_id"])
            else:
                print("skip duplicate", d["paper_id"])
                continue
        hs = d.pop("hs", None)
        rec = {k: d.get(k) for k in FIELDS}
        rec["reviewed_at"] = rec["reviewed_at"] or "2026-12-15"
        extra = {k: v for k, v in d.items() if k not in FIELDS}
        rec.update(extra)
        with OUT.open("a", encoding="utf-8") as f:
            f.write(json.dumps(rec, ensure_ascii=False) + "\n")
        have.add(d["paper_id"])
        if hs:
            HQ.parent.mkdir(parents=True, exist_ok=True)
            with HQ.open("a", encoding="utf-8") as f:
                f.write(json.dumps({"kind": "paper", "ref": sanitize(str(rec.get("title")))[:120],
                                    "text": sanitize(hs)}, ensure_ascii=False) + "\n")
        n += 1
    print("appended", n, "total", len(have))


if __name__ == "__main__":
    main()
