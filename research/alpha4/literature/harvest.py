"""ALPHA-IV Literatur-Harvester (wiederaufnehmbar).

Quellen: Crossref (frei), arXiv export API (q-fin), OpenAlex (ohne Key: 1000 Credits/Tag je IP;
Suche = 10 Credits, Filter-Liste = 1 Credit, Einzelabruf = 0), optional Semantic Scholar (Backoff).
Rohdaten (normalisierte Datensaetze inkl. Abstracts) nur unter F:/FOB-Alpha/alpha4/lit/raw/ - nie im Repo.

Aufruf:  python harvest.py crossref|arxiv|openalex_search|openalex_chain|openalex_enrich|s2|all
Checkpoint: lit/state_<quelle>.json (erledigte Schluessel). Abbruch jederzeit moeglich.
"""
from __future__ import annotations

import hashlib
import json
import os
import re
import sys
import time
import xml.etree.ElementTree as ET
from pathlib import Path

import requests

sys.path.insert(0, str(Path(__file__).parent))
from queries import ARXIV_CATS, CORE, FAMILIES, SEED_DOIS  # noqa: E402

LIT = Path(os.environ.get("ALPHA4_LIT", "F:/FOB-Alpha/alpha4/lit"))
RAW = LIT / "raw"
STATE = LIT / "state.json"
LOG = LIT / "harvest.log"
UA = {"User-Agent": "alpha4-research/0.1"}
OA_RESERVE = int(os.environ.get("OA_RESERVE", "120"))  # Credits, die fuer andere Nutzer der IP frei bleiben

session = requests.Session()
session.headers.update(UA)


def log(msg: str) -> None:
    line = f"{time.strftime('%Y-%m-%d %H:%M:%S')} {msg}"
    print(line, flush=True)
    with LOG.open("a", encoding="utf-8") as f:
        f.write(line + "\n")


def load_state() -> dict:
    if STATE.exists():
        return json.loads(STATE.read_text(encoding="utf-8"))
    return {"done": {}, "oa_unresolved": []}


def save_state(st: dict) -> None:
    tmp = STATE.with_suffix(".tmp")
    tmp.write_text(json.dumps(st), encoding="utf-8")
    tmp.replace(STATE)


def key_of(*parts: str) -> str:
    return hashlib.sha1("|".join(parts).encode()).hexdigest()[:16]


def write_records(source: str, key: str, recs: list[dict]) -> None:
    d = RAW / source
    d.mkdir(parents=True, exist_ok=True)
    with (d / f"{key.replace(':', '_')}.jsonl").open("w", encoding="utf-8") as f:
        for r in recs:
            f.write(json.dumps(r, ensure_ascii=False) + "\n")


def get(url: str, params: dict | None = None, tries: int = 6, base_sleep: float = 2.0, accept_404=False):
    for i in range(tries):
        try:
            r = session.get(url, params=params, timeout=60)
        except requests.RequestException as e:
            log(f"  net error {e!r}; retry {i}")
            time.sleep(base_sleep * 2 ** i)
            continue
        if r.status_code == 200:
            return r
        if r.status_code == 404 and accept_404:
            return r
        if r.status_code in (429, 500, 502, 503, 504):
            wait = float(r.headers.get("Retry-After", base_sleep * 2 ** i))
            log(f"  HTTP {r.status_code} {url[:60]}; backoff {wait:.0f}s")
            time.sleep(min(wait, 120))
            continue
        log(f"  HTTP {r.status_code} {url[:80]} {r.text[:200]!r}")
        return r
    return None


# ----------------------------------------------------------------------------- helpers
def clean_abstract(s: str | None) -> str | None:
    if not s:
        return None
    s = re.sub(r"<[^>]+>", " ", s)
    s = re.sub(r"\s+", " ", s).strip()
    s = re.sub(r"^(Abstract|ABSTRACT)[\s.:]*", "", s)
    return s or None


def inv_to_text(inv: dict | None) -> str | None:
    if not inv:
        return None
    pos = []
    for w, ps in inv.items():
        for p in ps:
            pos.append((p, w))
    pos.sort()
    return " ".join(w for _, w in pos) or None


def norm_doi(d: str | None) -> str | None:
    if not d:
        return None
    d = d.strip().lower()
    d = re.sub(r"^https?://(dx\.)?doi\.org/", "", d)
    d = re.sub(r"^doi:", "", d)
    return d or None


# ----------------------------------------------------------------------------- Crossref
def crossref(st: dict, rows: int = 200) -> None:
    for fam, qs in FAMILIES.items():
        for q in qs:
            k = "cr:" + key_of(fam, q)
            if k in st["done"]:
                continue
            r = get("https://api.crossref.org/works", {
                "query.bibliographic": q, "rows": rows,
                "select": "DOI,title,author,issued,container-title,type,is-referenced-by-count,abstract,URL,link",
            })
            if r is None or r.status_code != 200:
                log(f"crossref FAIL {fam}/{q}")
                continue
            items = r.json()["message"]["items"]
            recs = []
            for rank, it in enumerate(items):
                title = (it.get("title") or [None])[0]
                if not title:
                    continue
                yr = None
                try:
                    yr = it["issued"]["date-parts"][0][0]
                except Exception:
                    pass
                recs.append({
                    "src": "crossref", "family": fam, "query": q, "rank": rank, "title": title,
                    "authors": [" ".join(x for x in (a.get("given"), a.get("family")) if x) for a in it.get("author", [])][:20],
                    "year": yr, "doi": norm_doi(it.get("DOI")), "url": it.get("URL"),
                    "venue": (it.get("container-title") or [None])[0], "type": it.get("type"),
                    "citation_count": it.get("is-referenced-by-count"), "abstract": clean_abstract(it.get("abstract")),
                })
            write_records("crossref", k, recs)
            st["done"][k] = len(recs)
            save_state(st)
            log(f"crossref {fam}/{q}: {len(recs)}")
            time.sleep(1.0)


# ----------------------------------------------------------------------------- arXiv
ATOM = {"a": "http://www.w3.org/2005/Atom", "arxiv": "http://arxiv.org/schemas/atom"}


def arxiv(st: dict, maxr: int = 300) -> None:
    cats = " OR ".join(f"cat:{c}" for c in ARXIV_CATS)
    for fam, qs in FAMILIES.items():
        for q in qs:
            k = "ax:" + key_of(fam, q)
            if k in st["done"]:
                continue
            words = [w for w in re.findall(r"[A-Za-z0-9\-]+", q) if len(w) > 2 or w.isdigit()]
            terms = " AND ".join(f"all:{w}" for w in words)
            sq = f"({cats}) AND ({terms})"
            r = get("https://export.arxiv.org/api/query",
                    {"search_query": sq, "start": 0, "max_results": maxr, "sortBy": "relevance"}, base_sleep=5)
            if r is None or r.status_code != 200:
                log(f"arxiv FAIL {fam}/{q}")
                continue
            root = ET.fromstring(r.content)
            recs = []
            for rank, e in enumerate(root.findall("a:entry", ATOM)):
                aid = e.findtext("a:id", default="", namespaces=ATOM).rsplit("/abs/", 1)[-1]
                aid_base = re.sub(r"v\d+$", "", aid)
                doi = e.findtext("arxiv:doi", default=None, namespaces=ATOM)
                pub = e.findtext("a:published", default="", namespaces=ATOM)
                jr = e.findtext("arxiv:journal_ref", default=None, namespaces=ATOM)
                recs.append({
                    "src": "arxiv", "family": fam, "query": q, "rank": rank,
                    "title": re.sub(r"\s+", " ", e.findtext("a:title", default="", namespaces=ATOM)).strip(),
                    "authors": [a.findtext("a:name", default="", namespaces=ATOM) for a in e.findall("a:author", ATOM)][:20],
                    "year": int(pub[:4]) if pub[:4].isdigit() else None, "doi": norm_doi(doi),
                    "arxiv_id": aid_base, "url": f"https://arxiv.org/abs/{aid_base}", "venue": jr or "arXiv",
                    "type": "preprint", "abstract": clean_abstract(e.findtext("a:summary", default="", namespaces=ATOM)),
                    "oa_url": f"https://arxiv.org/pdf/{aid_base}",
                    "categories": [c.get("term") for c in e.findall("a:category", ATOM)],
                })
            write_records("arxiv", k, recs)
            st["done"][k] = len(recs)
            save_state(st)
            log(f"arxiv {fam}/{q}: {len(recs)}")
            time.sleep(3.5)


# ----------------------------------------------------------------------------- OpenAlex
OA_SELECT = ("id,doi,title,display_name,publication_year,authorships,primary_location,type,cited_by_count,"
             "abstract_inverted_index,open_access,referenced_works,ids")
oa_remaining = [None]


def oa_get(params: dict | None, path: str = "works"):
    if oa_remaining[0] is not None and oa_remaining[0] < OA_RESERVE and path == "works":
        return "BUDGET"
    r = get(f"https://api.openalex.org/{path}", params, base_sleep=2)
    if r is not None:
        rem = r.headers.get("X-RateLimit-Remaining")
        if rem is not None:
            oa_remaining[0] = int(rem)
        if r.status_code in (402, 429) or (r.status_code != 200 and "budget" in r.text.lower()):
            return "BUDGET"
    time.sleep(0.15)
    return r


def oa_rec(w: dict, fam: str, q: str, rank: int, src: str) -> dict:
    loc = w.get("primary_location") or {}
    srcd = loc.get("source") or {}
    oa = w.get("open_access") or {}
    ids = w.get("ids") or {}
    arx = None
    for v in (ids.get("arxiv"),):
        if v:
            arx = v.rsplit("/", 1)[-1]
    return {
        "src": src, "family": fam, "query": q, "rank": rank, "title": w.get("title") or w.get("display_name"),
        "authors": [(a.get("author") or {}).get("display_name") for a in (w.get("authorships") or [])][:20],
        "year": w.get("publication_year"), "doi": norm_doi(w.get("doi")), "openalex_id": (w.get("id") or "").rsplit("/", 1)[-1],
        "url": w.get("doi") or loc.get("landing_page_url") or w.get("id"), "venue": srcd.get("display_name"),
        "type": w.get("type"), "citation_count": w.get("cited_by_count"),
        "abstract": inv_to_text(w.get("abstract_inverted_index")), "oa_url": oa.get("oa_url"),
        "is_oa": oa.get("is_oa"), "arxiv_id": arx, "referenced_works": [x.rsplit("/", 1)[-1] for x in (w.get("referenced_works") or [])],
    }


def openalex_search(st: dict, per_page: int = 200) -> None:
    for fam, q in CORE:
        k = "oas:" + key_of(fam, q)
        if k in st["done"]:
            continue
        r = oa_get({"filter": f"title_and_abstract.search:{q}", "per_page": per_page, "select": OA_SELECT})
        if r == "BUDGET":
            log(f"openalex budget reached (remaining={oa_remaining[0]}); stop search")
            return
        if r is None or r.status_code != 200:
            log(f"openalex FAIL {fam}/{q}")
            continue
        recs = [oa_rec(w, fam, q, i, "openalex") for i, w in enumerate(r.json()["results"])]
        write_records("openalex", k, recs)
        st["done"][k] = len(recs)
        save_state(st)
        log(f"openalex {fam}/{q}: {len(recs)} (count={r.json()['meta']['count']}, remaining={oa_remaining[0]})")


def seed_ids(st: dict) -> list[tuple[str, str]]:
    """DOIs -> OpenAlex-IDs (Einzelabruf, kostenlos)."""
    extra = st.get("extra_seeds", [])
    out = []
    for d in SEED_DOIS + extra:
        r = get(f"https://api.openalex.org/works/doi:{d}", {"select": "id,title"}, accept_404=True)
        time.sleep(0.12)
        if r is None or r.status_code != 200:
            if d not in st["oa_unresolved"]:
                st["oa_unresolved"].append(d)
            log(f"seed unresolved {d}")
            continue
        out.append((d, r.json()["id"].rsplit("/", 1)[-1]))
    return out


def openalex_chain(st: dict) -> None:
    seeds = seed_ids(st)
    for doi, wid in seeds:
        # cited_by (forward), sortiert nach Zitationen, max 2 Seiten
        for page in (1, 2):
            k = "oac:" + key_of(wid, str(page))
            if k in st["done"]:
                continue
            r = oa_get({"filter": f"cites:{wid}", "per_page": 200, "page": page, "sort": "cited_by_count:desc", "select": OA_SELECT})
            if r == "BUDGET":
                log("openalex budget reached in chain")
                save_state(st)
                return
            if r is None or r.status_code != 200:
                break
            res = r.json()["results"]
            recs = [oa_rec(w, "chain", f"cites:{doi}", i, "openalex_citedby") for i, w in enumerate(res)]
            write_records("openalex_chain", k, recs)
            st["done"][k] = len(recs)
            save_state(st)
            log(f"cited_by {doi} p{page}: {len(recs)} of {r.json()['meta']['count']} (remaining={oa_remaining[0]})")
            if len(res) < 200:
                break
        # referenced_works (backward): ID-Listen in Paketen zu 50
        k = "oar:" + key_of(wid)
        if k in st["done"]:
            continue
        r = get(f"https://api.openalex.org/works/{wid}", {"select": "referenced_works"})
        refs = [x.rsplit("/", 1)[-1] for x in (r.json().get("referenced_works") or [])] if r is not None and r.status_code == 200 else []
        recs = []
        for i in range(0, len(refs), 50):
            rr = oa_get({"filter": "openalex_id:" + "|".join(refs[i:i + 50]), "per_page": 50, "select": OA_SELECT})
            if rr == "BUDGET":
                log("openalex budget reached in refs")
                save_state(st)
                return
            if rr is None or rr.status_code != 200:
                continue
            recs += [oa_rec(w, "chain", f"refs:{doi}", j, "openalex_refs") for j, w in enumerate(rr.json()["results"])]
        write_records("openalex_chain", k, recs)
        st["done"][k] = len(recs)
        save_state(st)
        log(f"refs {doi}: {len(recs)}")


def openalex_enrich(st: dict, dois: list[str]) -> None:
    """Abstracts/OA/Zitationen fuer DOIs aus Crossref/arXiv/Bestand: Filter doi:a|b|... (1 Credit je 50)."""
    done = set(st.get("enriched", []))
    todo = [d for d in dois if d not in done]
    log(f"enrich: {len(todo)} DOIs offen")
    for i in range(0, len(todo), 50):
        chunk = todo[i:i + 50]
        k = "oae:" + key_of(*chunk)
        r = oa_get({"filter": "doi:" + "|".join(chunk), "per_page": 50, "select": OA_SELECT})
        if r == "BUDGET":
            log(f"openalex budget reached in enrich (remaining={oa_remaining[0]})")
            break
        if r is None or r.status_code != 200:
            continue
        recs = [oa_rec(w, "enrich", "doi-batch", j, "openalex_enrich") for j, w in enumerate(r.json()["results"])]
        write_records("openalex_enrich", k, recs)
        st.setdefault("enriched", []).extend(chunk)
        st["done"][k] = len(recs)
        save_state(st)
        if (i // 50) % 20 == 0:
            log(f"enrich {i + len(chunk)}/{len(todo)} (remaining={oa_remaining[0]})")


def openalex_enrich_free(st: dict, dois: list[str], rate: float = 7.0) -> None:
    """Wie openalex_enrich, aber ueber kostenlose Einzelabrufe /works/doi:... (OpenAlex: 'Get single entity: free').
    Max. ca. 7 Abrufe/s (Limit 10/s), 4 Threads, Checkpoint alle 200 DOIs."""
    from concurrent.futures import ThreadPoolExecutor
    done = set(st.get("enriched", [])) | set(st.get("enrich_missing", []))
    todo = [d for d in dois if d not in done]
    log(f"enrich_free: {len(todo)} DOIs offen")
    last = [0.0]
    import threading
    lock = threading.Lock()

    def one(d):
        with lock:
            wait = last[0] + 1.0 / rate - time.time()
            if wait > 0:
                time.sleep(wait)
            last[0] = time.time()
        try:
            r = session.get(f"https://api.openalex.org/works/doi:{d}", params={"select": OA_SELECT}, timeout=60)
        except requests.RequestException:
            return d, None, "err"
        if r.status_code == 200:
            return d, r.json(), "ok"
        if r.status_code == 404:
            return d, None, "missing"
        if r.status_code == 429:
            time.sleep(5)
        return d, None, "err"

    with ThreadPoolExecutor(max_workers=4) as ex:
        for i in range(0, len(todo), 200):
            chunk = todo[i:i + 200]
            res = list(ex.map(one, chunk))
            recs = [oa_rec(w, "enrich", "doi-single", 0, "openalex_enrich") for d, w, s in res if s == "ok"]
            k = "oaf:" + key_of(*chunk)
            write_records("openalex_enrich", k, recs)
            st.setdefault("enriched", []).extend(d for d, w, s in res if s == "ok")
            st.setdefault("enrich_missing", []).extend(d for d, w, s in res if s == "missing")
            nerr = sum(1 for _, _, s in res if s == "err")
            save_state(st)
            log(f"enrich_free {i + len(chunk)}/{len(todo)} ok={len(recs)} err={nerr}")
            if nerr > 100:
                log("zu viele Fehler, Pause 60 s")
                time.sleep(60)


# ----------------------------------------------------------------------------- Semantic Scholar (optional)
def s2(st: dict, limit_queries: int = 40) -> None:
    n = 0
    for fam, q in CORE:
        if n >= limit_queries:
            break
        k = "s2:" + key_of(fam, q)
        if k in st["done"]:
            continue
        r = get("https://api.semanticscholar.org/graph/v1/paper/search/bulk",
                {"query": q, "fields": "title,authors,year,externalIds,venue,citationCount,abstract,openAccessPdf,url"},
                tries=5, base_sleep=8)
        n += 1
        if r is None or r.status_code != 200:
            log(f"s2 FAIL {q}")
            st.setdefault("s2_failed", []).append(q)
            save_state(st)
            time.sleep(10)
            continue
        recs = []
        for rank, p in enumerate(r.json().get("data", [])[:300]):
            ext = p.get("externalIds") or {}
            recs.append({
                "src": "semanticscholar", "family": fam, "query": q, "rank": rank, "title": p.get("title"),
                "authors": [a.get("name") for a in (p.get("authors") or [])][:20], "year": p.get("year"),
                "doi": norm_doi(ext.get("DOI")), "arxiv_id": ext.get("ArXiv"), "url": p.get("url"),
                "venue": p.get("venue"), "citation_count": p.get("citationCount"), "abstract": p.get("abstract"),
                "oa_url": (p.get("openAccessPdf") or {}).get("url"),
            })
        write_records("semanticscholar", k, recs)
        st["done"][k] = len(recs)
        save_state(st)
        log(f"s2 {q}: {len(recs)}")
        time.sleep(6)


def collect_dois_for_enrich() -> list[str]:
    """Reihenfolge: Bestand ALPHA II/III zuerst, dann Crossref/arXiv/S2 nach Rang (Top-Treffer je Anfrage zuerst)."""
    seen, out = set(), []
    lib = Path(__file__).resolve().parents[2] / "alpha" / "papers" / "library.jsonl"
    if lib.exists():
        for line in lib.open(encoding="utf-8"):
            d = norm_doi(json.loads(line).get("doi"))
            if d and d not in seen:
                seen.add(d)
                out.append(d)
    maxrank = int(os.environ.get("ENRICH_MAXRANK", "120"))
    cand = []
    for src in ("crossref", "arxiv", "semanticscholar"):
        for f in (RAW / src).glob("*.jsonl") if (RAW / src).exists() else []:
            for line in f.open(encoding="utf-8"):
                r = json.loads(line)
                d = r.get("doi")
                if d and not r.get("abstract") and r.get("rank", 999) < maxrank:
                    cand.append((r.get("rank", 999), d))
    for _, d in sorted(cand):
        if d not in seen:
            seen.add(d)
            out.append(d)
    return out


def main() -> None:
    global STATE
    LIT.mkdir(parents=True, exist_ok=True)
    what = sys.argv[1] if len(sys.argv) > 1 else "all"
    STATE = LIT / f"state_{what}.json"  # je Quelle eigene Checkpoint-Datei (parallele Laeufe)
    st = load_state()
    if what in ("crossref", "all"):
        crossref(st)
    if what in ("arxiv", "all"):
        arxiv(st)
    if what in ("openalex_search", "all"):
        openalex_search(st)
    if what in ("openalex_chain", "all"):
        openalex_chain(st)
    if what in ("openalex_enrich", "all"):
        openalex_enrich(st, collect_dois_for_enrich())
    if what == "openalex_enrich_free":
        openalex_enrich_free(st, collect_dois_for_enrich())
    if what == "s2":
        s2(st)
    save_state(st)
    log(f"done {what}; openalex remaining={oa_remaining[0]}")


if __name__ == "__main__":
    main()
