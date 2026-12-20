"""Kandidaten fuer die eigene Lektuere anzeigen: python show.py "<SQL-WHERE>" [limit] [offset]
Bereits bewertete (reviews.jsonl) werden ausgelassen."""
import json
import os
import sys
from pathlib import Path

import duckdb

HERE = Path(__file__).resolve().parent
done = set()
for p in [HERE / "reviews.jsonl", *sorted((HERE / "parts").glob("reviews_*.jsonl"))]:
    if p.exists():
        # ALPHA4_SKIP_LEVEL=4 (Volltext-Agenten): nur bereits als Volltext gelesene auslassen, Abstract-Bewertungen bleiben Kandidaten
        skip_level = int(os.environ.get("ALPHA4_SKIP_LEVEL", "3"))
        done |= {o["paper_id"] for o in map(json.loads, filter(str.strip, p.open(encoding="utf-8"))) if int(o["access_level"]) >= skip_level}
where = sys.argv[1] if len(sys.argv) > 1 else "relevance>=60 AND abstract_available"
lim = int(sys.argv[2]) if len(sys.argv) > 2 else 10
off = int(sys.argv[3]) if len(sys.argv) > 3 else 0
# Parallelbetrieb: ALPHA4_PART="k/N" -> nur Papers mit hash(paper_id) % N = k (disjunkte Kandidatenmengen je Agent)
part = os.environ.get("ALPHA4_PART")
if part:
    k, nparts = (int(x) for x in part.split("/"))
    where = f"({where}) AND hash(paper_id) % {nparts} = {k}"
con = duckdb.connect("F:/FOB-Alpha/alpha4/lit/library.duckdb", read_only=True)
rows = con.execute(f"SELECT paper_id,title,authors,year,venue,citation_count,relevance,data_class,abstract,oa_url,doi "
                   f"FROM papers WHERE {where} ORDER BY relevance DESC, citation_count DESC").fetchall()
rows = [r for r in rows if r[0] not in done][off:off + lim]
for r in rows:
    au = ", ".join((r[2] or [])[:3]) + (" et al." if r[2] is not None and len(r[2]) > 3 else "")
    ab = (r[8] or "")[:1300]
    print(f"### {r[0]} | {r[3]} | {au} | {r[4]} | cit {r[5]} | rel {r[6]} | {r[7]} | oa {r[9]}\nT: {r[1]}\nA: {ab}\n")
