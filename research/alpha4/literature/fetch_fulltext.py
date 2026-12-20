"""Liest einen legal frei zugaenglichen Volltext (arXiv / OA-PDF) und gibt Kernabschnitte aus.

Es wird NICHTS gespeichert (kein Volltext auf Platte, auch nicht auf F:); nur Ausgabe zur eigenen Lektuere.
Aufruf: python -I fetch_fulltext.py <arxiv-id | pdf-url> [max_chars]
"""
import io
import re
import sys
import time

import requests
from pypdf import PdfReader

UA = {"User-Agent": "alpha4-research/0.1"}
SECTIONS = [
    ("data", r"\n\s*(\d+\.?\s*)?(data|sample|dataset)s?( and [a-z ]+)?\s*\n"),
    ("method", r"\n\s*(\d+\.?\s*)?(methodology|method|strategy|trading strateg(y|ies)|empirical (design|strategy)|model)s?\s*\n"),
    ("results", r"\n\s*(\d+\.?\s*)?(empirical )?(results|findings|backtest results|performance)\s*\n"),
    ("robust", r"\n\s*(\d+\.?\s*)?(robustness( checks| tests)?|out-of-sample|transaction costs)\s*\n"),
    ("conclusion", r"\n\s*(\d+\.?\s*)?(conclusions?|concluding remarks|discussion|summary)\s*\n"),
]


def main():
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    ref = sys.argv[1]
    budget = int(sys.argv[2]) if len(sys.argv) > 2 else 9000
    url = ref if ref.startswith("http") else f"https://arxiv.org/pdf/{ref}"
    for i in range(4):
        r = requests.get(url, headers=UA, timeout=90)
        if r.status_code == 200:
            break
        time.sleep(5 * (i + 1))
    if r.status_code != 200 or b"%PDF" not in r.content[:1024]:
        print("NOT_PDF_OR_FAILED", r.status_code, r.headers.get("content-type"))
        return
    reader = PdfReader(io.BytesIO(r.content))
    text = "\n".join((p.extract_text() or "") for p in reader.pages[:60])
    text = re.sub(r"[ \t]+", " ", text)
    n_pages = len(reader.pages)
    print(f"PAGES {n_pages} CHARS {len(text)}")
    share = budget // 6
    if len(sys.argv) > 3 and sys.argv[3] == "brief":
        # Kurzlektuere: Anfang (Abstract/Einleitung) + Ergebnisse + Fazit
        print("=== START ===\n" + text[: int(budget * 0.4)])
        low = text.lower()
        for name, rx in SECTIONS:
            if name in ("results", "conclusion"):
                m = re.search(rx, low[int(budget * 0.4):])
                if m:
                    pos = m.start() + int(budget * 0.4)
                    print(f"\n=== {name.upper()} @ {pos} ===\n" + text[pos: pos + int(budget * 0.3)])
        return
    print("=== START ===\n" + text[: share * 2])
    low = text.lower()
    used = {0}
    for name, rx in SECTIONS:
        m = re.search(rx, low[share * 2:])
        if m:
            pos = m.start() + share * 2
            print(f"\n=== {name.upper()} @ {pos} ===\n" + text[pos: pos + share])
            used.add(name)
    if "results" not in used:
        mid = int(len(text) * 0.45)
        print(f"\n=== MIDDLE @ {mid} ===\n" + text[mid: mid + int(share * 1.5)])


if __name__ == "__main__":
    main()
