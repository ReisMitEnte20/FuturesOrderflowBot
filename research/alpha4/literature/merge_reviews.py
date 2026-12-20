"""Fuehrt die parallelen Teildateien (parts/reviews_*.jsonl, F:/.../lit/parts/hq_*.jsonl) in reviews.jsonl bzw. die
Hindsight-Warteschlange zusammen. Duplikate je paper_id: hoechste access_level gewinnt (bei Gleichstand der fruehere
Eintrag). Danach werden die Teildateien nach F:/FOB-Alpha/alpha4/lit/merged_parts/ verschoben (nicht geloescht).
"""
import json
import shutil
from collections import Counter
from pathlib import Path

HERE = Path(__file__).resolve().parent
LIT = Path("F:/FOB-Alpha/alpha4/lit")
ARCH = LIT / "merged_parts"


def rows(f):
    return [json.loads(x) for x in f.open(encoding="utf-8") if x.strip()]


def main():
    main_f = HERE / "reviews.jsonl"
    base = rows(main_f)
    parts = sorted((HERE / "parts").glob("reviews_*.jsonl"))
    best, order, dup = {}, [], 0
    for r in base + [r for f in parts for r in rows(f)]:
        k = r["paper_id"]
        if k in best:
            dup += 1
            if int(r["access_level"]) > int(best[k]["access_level"]):
                best[k] = r
            continue
        best[k] = r; order.append(k)
    out = [best[k] for k in order]
    with main_f.open("w", encoding="utf-8") as fh:
        for r in out:
            fh.write(json.dumps(r, ensure_ascii=False) + "\n")
    q = LIT / "hindsight_queue.jsonl"
    qrows = rows(q); seen = {(r.get("kind"), r.get("ref")) for r in qrows}
    added = 0
    hq_parts = sorted((LIT / "parts").glob("hq_*.jsonl"))
    with q.open("a", encoding="utf-8") as fh:
        for f in hq_parts:
            for r in rows(f):
                if (r.get("kind"), r.get("ref")) not in seen:
                    fh.write(json.dumps(r, ensure_ascii=False) + "\n"); seen.add((r.get("kind"), r.get("ref"))); added += 1
    ARCH.mkdir(parents=True, exist_ok=True)
    for f in parts + hq_parts:
        shutil.move(str(f), str(ARCH / f.name))
    print(json.dumps({"base": len(base), "part_files": len(parts), "duplicates_resolved": dup, "total": len(out),
                      "by_level": dict(sorted(Counter(int(r["access_level"]) for r in out).items())),
                      "hq_added": added, "queue_total": len(qrows) + added}, ensure_ascii=False))


if __name__ == "__main__":
    main()
