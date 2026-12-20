"""Baut die ALPHA-IV-Literaturdatenbank.

Eingaben: F:/FOB-Alpha/alpha4/lit/raw/*/*.jsonl (Harvester), Bestand ALPHA II/III
(research/alpha/papers/library.jsonl, assessments.jsonl, alpha3_mechanism_matrix.csv, alpha2_mechanism_matrix.csv)
und die eigenen Bewertungen research/alpha4/literature/reviews.jsonl.
Ausgaben: lit/library.duckdb (Tabelle papers), lit/library.parquet, lit/library_full.jsonl.gz (mit Abstracts, nur F:),
Repo: research/alpha4/literature/library_meta.jsonl.gz (ohne Abstracts, nur wenn < 20 MB), lit/stats.json.

Dedupe: Union-Find ueber DOI, arXiv-ID, normalisierten Titel und (Erstautor-Nachname, Jahr, Titelpraefix).
Zugriffsstufe (nie hochstufen): 1 nur gefunden, 2 Metadaten (auch mit auto-gescreentem Abstract),
3 Abstract selbst gelesen, 4 Volltext gelesen, 5 Methodik verstanden ... (nur aus reviews.jsonl bzw. Bestand).
"""
from __future__ import annotations

import csv
import gzip
import hashlib
import json
import re
import sys
import unicodedata
from collections import Counter, defaultdict
from pathlib import Path

import duckdb
import pandas as pd

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[2]
sys.path.insert(0, str(HERE))
from screen import screen  # noqa: E402

LIT = Path("F:/FOB-Alpha/alpha4/lit")
RAW = LIT / "raw"
OLD = REPO / "research" / "alpha" / "papers"


def norm_doi(d):
    if not d:
        return None
    d = str(d).strip().lower()
    d = re.sub(r"^https?://(dx\.)?doi\.org/", "", d)
    d = re.sub(r"^doi:", "", d)
    return d or None


def norm_title(t):
    if not t:
        return ""
    t = unicodedata.normalize("NFKD", str(t)).encode("ascii", "ignore").decode()
    t = re.sub(r"<[^>]+>", " ", t).lower()
    return re.sub(r"[^a-z0-9]+", "", t)


def last_name(a):
    if not a:
        return ""
    a = unicodedata.normalize("NFKD", str(a)).encode("ascii", "ignore").decode()
    parts = re.findall(r"[A-Za-z\-']+", a)
    return parts[-1].lower() if parts else ""


ARX_DOI = re.compile(r"^10\.48550/arxiv\.(.+)$")


class UF:
    def __init__(self):
        self.p = {}

    def find(self, x):
        self.p.setdefault(x, x)
        while self.p[x] != x:
            self.p[x] = self.p[self.p[x]]
            x = self.p[x]
        return x

    def union(self, a, b):
        ra, rb = self.find(a), self.find(b)
        if ra != rb:
            self.p[rb] = ra


def load_raw():
    recs = []
    for f in sorted(RAW.glob("*/*.jsonl")):
        for line in f.open(encoding="utf-8"):
            r = json.loads(line)
            if not r.get("title"):
                continue
            recs.append(r)
    return recs


def load_old():
    recs = []
    if (OLD / "library.jsonl").exists():
        for line in (OLD / "library.jsonl").open(encoding="utf-8"):
            d = json.loads(line)
            recs.append({
                "src": "alpha2/3", "family": "alpha2/3", "query": "library.jsonl", "rank": 0, "title": d.get("title"),
                "authors": d.get("authors") or [], "year": d.get("year"), "doi": norm_doi(d.get("doi")),
                "arxiv_id": d.get("arxiv_id"), "url": d.get("url"), "venue": d.get("venue"),
                "citation_count": d.get("citation_count"), "abstract": None, "old_id": d.get("id"),
                "old_topics": d.get("topics") or [], "old_assessed": bool(d.get("assessed")),
                "old_src": d.get("source_api"), "type": d.get("status"),
            })
    return recs


def old_reads():
    """Bestand: von ALPHA II/III als gelesen markierte Abstracts (Lesetiefe abstract)."""
    ids, dois, urls = set(), set(), set()
    if (OLD / "assessments.jsonl").exists():
        for line in (OLD / "assessments.jsonl").open(encoding="utf-8"):
            d = json.loads(line)
            ids.add(d.get("id"))
            dois.add(norm_doi(d.get("id")))
    for fn in ("alpha3_mechanism_matrix.csv", "alpha2_mechanism_matrix.csv"):
        p = OLD / fn
        if p.exists():
            for row in csv.DictReader(p.open(encoding="utf-8")):
                u = row.get("doi_or_url") or ""
                lvl = (row.get("read_level") or row.get("read_depth") or "").lower()
                if "abstract" in lvl and "kein abstract" not in lvl:
                    m = re.search(r"10\.\d{4,9}/\S+", u)
                    if m:
                        dois.add(norm_doi(m.group(0).rstrip(".,;)")))
                    m = re.search(r"arxiv\.org/abs/([\w.\-/]+)", u)
                    if m:
                        urls.add(m.group(1))
    return ids, dois, urls


def load_reviews():
    p = HERE / "reviews.jsonl"
    out = {}
    if p.exists():
        for line in p.open(encoding="utf-8"):
            line = line.strip()
            if line:
                d = json.loads(line)
                out[d["paper_id"]] = d
    return out


def main():
    raw = load_raw()
    old = load_old()
    allrecs = raw + old
    print("raw records", len(raw), "old", len(old))
    src_hits = Counter(r["src"] for r in allrecs)

    uf = UF()
    for i, r in enumerate(allrecs):
        node = f"r{i}"
        uf.find(node)
        d = norm_doi(r.get("doi"))
        m = ARX_DOI.match(d or "")
        aid = r.get("arxiv_id") or (m.group(1) if m else None)
        if aid:
            aid = re.sub(r"v\d+$", "", str(aid).lower())
            r["arxiv_id"] = aid
            uf.union(node, "a:" + aid)
        if d and not m:
            uf.union(node, "d:" + d)
        nt = norm_title(r.get("title"))
        if len(nt) >= 25:
            uf.union(node, "t:" + nt[:150])
        au = r.get("authors") or []
        if au and r.get("year") and len(nt) >= 12:
            uf.union(node, f"y:{last_name(au[0])}:{r['year']}:{nt[:30]}")

    groups = defaultdict(list)
    for i, r in enumerate(allrecs):
        groups[uf.find(f"r{i}")].append(r)

    old_ids, old_dois, old_arx = old_reads()
    reviews = load_reviews()
    rows = []
    for g in groups.values():
        def pick(field, prefer=None):
            vals = [x.get(field) for x in g if x.get(field) not in (None, "", [])]
            return vals[0] if vals else None

        dois = [norm_doi(x.get("doi")) for x in g if x.get("doi") and not ARX_DOI.match(norm_doi(x.get("doi")) or "")]
        # Journal-DOI vor SSRN-DOI
        dois_sorted = sorted(set(dois), key=lambda d: (d.startswith("10.2139/ssrn"), len(d), d))  # deterministisch
        doi = dois_sorted[0] if dois_sorted else None
        aid = pick("arxiv_id")
        old_id = pick("old_id")
        oaid = pick("openalex_id")
        title = max((x["title"] for x in g), key=lambda t: (len(t) < 400, len(t)))
        title = re.sub(r"\s+", " ", re.sub(r"<[^>]+>", " ", title)).strip()
        abstracts = [x.get("abstract") for x in g if x.get("abstract")]
        abstract = max(abstracts, key=len) if abstracts else None
        if abstract and len(abstract) < 60:
            abstract = None
        authors = max((x.get("authors") or [] for x in g), key=len)
        years = [x.get("year") for x in g if x.get("year")]
        year = min(years) if years else None
        cites = max([x.get("citation_count") or 0 for x in g] or [0])
        venues = [x.get("venue") for x in g if x.get("venue") and x.get("venue") not in ("arXiv", "SSRN")]
        venue = venues[0] if venues else pick("venue")
        srcs = sorted({x["src"].replace("openalex_citedby", "openalex").replace("openalex_refs", "openalex")
                       .replace("openalex_enrich", "openalex") for x in g if not x["src"].startswith("alpha")}
                      | ({"alpha2/3"} if any(x["src"] == "alpha2/3" for x in g) else set()))
        old_srcs = {s for x in g if x.get("old_src") for s in str(x["old_src"]).split("+")}
        fams = sorted({x["family"] for x in g if x.get("family") not in (None, "alpha2/3", "enrich")})
        old_topics = sorted({t for x in g for t in (x.get("old_topics") or [])})
        oa_url = pick("oa_url") or (f"https://arxiv.org/pdf/{aid}" if aid else None)
        if old_id:
            pid = old_id
        elif doi:
            pid = doi
        elif aid:
            pid = f"arxiv:{aid}"
        elif oaid:
            pid = f"openalex:{oaid}"
        else:
            pid = "t:" + hashlib.sha1(norm_title(title).encode()).hexdigest()[:12]
        url = pick("url") or (f"https://doi.org/{doi}" if doi else None)
        sc = screen(title, abstract, venue)
        family_tags = sorted(set(fams) | set(sc["auto_tags"]))
        best_rank = min([x.get("rank", 999) for x in g if x["src"] != "alpha2/3"] or [999])

        # Zugriffsstufe
        level, level_by = (2 if (title and (authors or year)) else 1), "harvest"
        in_old_read = (old_id in old_ids) or (doi in old_dois) or (aid and aid in old_arx)
        if in_old_read:
            level, level_by = 3, "alpha2/3 (Abstract von frueherem Agenten gelesen)"
        rv = (reviews.get(pid) or next((reviews[d] for d in dois_sorted if d in reviews), None)
              or (reviews.get(f"arxiv:{aid}") if aid else None))  # auch Alternativ-DOIs der Gruppe
        if rv:
            level, level_by = int(rv["access_level"]), "alpha4-review"
        rows.append({
            "paper_id": pid, "title": title, "authors": authors, "year": year, "doi": doi, "arxiv_id": aid,
            "openalex_id": oaid, "url": url, "venue": venue, "source_api": "+".join(srcs),
            "source_api_old": "+".join(sorted(old_srcs)) or None, "n_hits": len(g), "best_rank": best_rank,
            "citation_count": int(cites), "family_tags": family_tags, "query_families": fams, "old_topics": old_topics,
            "access_level": level, "access_by": level_by, "abstract_available": abstract is not None,
            "abstract": abstract, "oa_url": oa_url, "is_oa": bool(oa_url),
            "relevance": sc["relevance"], "data_class": sc["data_class"],
            "testable_without_ticks": sc["testable_without_ticks"], "negative_result_hint": sc["negative_result_hint"],
            "screen_method": sc["screen_method"], "reviewed": bool(rv),
        })

    df = pd.DataFrame(rows)
    # doppelte paper_id (sollte selten sein) -> eindeutig machen
    dup = df["paper_id"].duplicated(keep="first")
    df.loc[dup, "paper_id"] = df.loc[dup, "paper_id"] + "#" + df.loc[dup].groupby("paper_id").cumcount().add(2).astype(str)
    df = df.sort_values(["relevance", "citation_count"], ascending=False).reset_index(drop=True)

    LIT.mkdir(parents=True, exist_ok=True)
    df.to_parquet(LIT / "library.parquet", index=False)
    con = duckdb.connect(str(LIT / "library.duckdb"))
    con.execute("CREATE OR REPLACE TABLE papers AS SELECT * FROM read_parquet(?)", [str(LIT / "library.parquet")])
    con.close()
    with gzip.open(LIT / "library_full.jsonl.gz", "wt", encoding="utf-8") as f:
        for rec in df.to_dict("records"):
            f.write(json.dumps(rec, ensure_ascii=False, default=str) + "\n")
    meta_cols = [c for c in df.columns if c not in ("abstract",)]
    out = HERE / "library_meta.jsonl.gz"
    with gzip.open(out, "wt", encoding="utf-8") as f:
        for rec in df[meta_cols].to_dict("records"):
            f.write(json.dumps(rec, ensure_ascii=False, default=str) + "\n")
    size_mb = out.stat().st_size / 1e6
    if size_mb >= 20:
        out.unlink()
        print("library_meta.jsonl.gz > 20 MB, entfernt")

    rel = df["relevance"]
    stats = {
        "raw_hits_by_source": dict(src_hits),
        "unique_after_dedupe": int(len(df)),
        "abstract_available": int(df["abstract_available"].sum()),
        "auto_screened_with_abstract": int((df["screen_method"] == "auto").sum()),
        "auto_screened_title_only": int((df["screen_method"] == "auto_title_only").sum()),
        "relevance_ge_40": int((rel >= 40).sum()), "relevance_ge_50": int((rel >= 50).sum()),
        "relevance_ge_60": int((rel >= 60).sum()),
        "access_level_counts": {int(k): int(v) for k, v in df["access_level"].value_counts().items()},
        "access_by_counts": dict(df["access_by"].value_counts()),
        "unique_by_source_contains": {s: int(df["source_api"].str.contains(re.escape(s)).sum())
                                      for s in ["crossref", "arxiv", "openalex", "semanticscholar", "alpha2/3"]},
        "data_class_counts_rel40": dict(df.loc[rel >= 40, "data_class"].value_counts()),
        "family_counts_rel40": dict(Counter(t for ts in df.loc[rel >= 40, "family_tags"] for t in ts)),
        "oa_url_available": int(df["is_oa"].sum()),
        "library_meta_mb": round(size_mb, 2),
    }
    (LIT / "stats.json").write_text(json.dumps(stats, indent=1, default=str), encoding="utf-8")
    print(json.dumps(stats, indent=1, default=str))


if __name__ == "__main__":
    main()
