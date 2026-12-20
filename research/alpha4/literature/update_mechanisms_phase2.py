"""Phase 2 (20.12.2026): Teststatus aus Charge 3 eintragen und die in den Phase-2-Bewertungen als neu markierten
Mechanismen (new_mechanism=true) als L4-M69 ff. anhaengen. Duplikate (gleicher Mechanismus, mehrere Paper) werden
zusammengefasst. Keine Bewertung wird erfunden: Texte stammen aus reviews.jsonl."""
import json
from collections import Counter
from pathlib import Path

HERE = Path(__file__).resolve().parent
M = json.load(open(HERE / "mechanisms.json", encoding="utf-8"))
R = {r["paper_id"]: r for r in (json.loads(x) for x in open(HERE / "reviews.jsonl", encoding="utf-8") if x.strip())}

C3 = {
    "L4-M03": "REJECTED (Charge 3 H4-E02 Range-Ziel fuer P0: Netto und fair60 sinken)",
    "L4-M17": "NICHT BESTANDEN (Charge 3 H4-N03 Kaggle-NQ: n=70 < 100, Holm-p 0,056; Validierung nicht geoeffnet; Kandidat fuer laengere Historie)",
    "L4-M20": "REJECTED (Charge 3 H4-E03 HAR-Sizing P0: fair60 PASSED sinkt 59->53)",
    "L4-M21": "REJECTED (verwandt: Charge 3 H4-E03 HAR-Sizing)",
    "L4-M37": "REJECTED (Charge 3 H4-E04 VA-Rand -> POC, MNQ 2026, Footprint-Profil: 178 Trades, -200 USD bei 2 Ticks)",
    "L4-M38": "REJECTED (Zeit-Exit-Teil: Charge 3 H4-E01)",
    "L4-M60": "REJECTED (Charge 3 H4-E01 Zeit-Exit 30/60 Kerzen fuer P0: nicht robust)",
}
for m in M["mechanisms"]:
    if m["id"] in C3:
        m["status"] = f"{C3[m['id']]} | vorher: {m['status']}"

GROUPS = [  # (paper_ids, status override)
    (["10.5897/ajbm11.1177", "openalex:W3185594176"], "REJECTED (Charge 3 H4-N05 Halbstunden-Persistenz, Kaggle-NQ: Holm-p 1,0, Mittel negativ)"),
    (["10.3846/tede.2025.22634"], "REJECTED (Charge 3 H4-N02 Spaet-Session-Umkehr, Kaggle-NQ: Holm-p 1,0)"),
    (["10.22439/phd.44.2024"], "REJECTED (Charge 3 H4-N01 Overnight-Drift zur Europa-Eroeffnung, Kaggle-NQ: Holm-p 0,98)"),
    (["10.2139/ssrn.3594875", "10.1057/s41260-024-00376-x"], "offen (verwandt: Charge 3 H4-N06 Gauss-HMM nicht bestanden, Mittel 0,09 USD < 2x RT)"),
    (["arxiv:2501.16772", "10.1016/j.physa.2020.125642"], None),
    (["10.17605/osf.io/ew7ng", "10.64804/y4pjsg07", "10.2139/ssrn.6725880"], None),
]
grouped = {p for g, _ in GROUPS for p in g}
order = [(g, s) for g, s in GROUPS] + [([pid], None) for pid, r in R.items() if r.get("new_mechanism") and pid not in grouped]
existing = {m["id"] for m in M["mechanisms"]}
nxt = 69
for pids, status in order:
    rs = [R[p] for p in pids if p in R]
    if not rs:
        continue
    r0 = rs[0]
    mid = f"L4-M{nxt}"; nxt += 1
    assert mid not in existing
    st = status or (r0.get("our_status") or "offen")
    M["mechanisms"].append({
        "id": mid, "name": (r0.get("mechanism") or r0["title"])[:120], "family": r0.get("mechanism_family"),
        "economic_rationale": r0.get("mechanism"), "counterparty_or_limit": r0.get("counterarguments"),
        "data_class": r0.get("data_class"), "testable_with_our_data": r0.get("testable_on"),
        "new_vs_alpha2_3": "ja (Phase-2-Literatur, als neu markiert)", "implementable_direction": None,
        "status": st, "proposed_test": r0.get("adjustments_needed"), "priority": None, "added": "2026-12-20 (Phase 2)",
        "supporting_papers": [{"paper_id": r["paper_id"], "title": r["title"], "year": r.get("year"), "access_level": r["access_level"]} for r in rs]})
M["generated"] = "2026-12-20 (Phase 2: Charge-3-Status, neue Mechanismen L4-M69 ff. aus Phase-2-Bewertungen)"
M["n_mechanisms"] = len(M["mechanisms"])
M["n_added_phase2"] = nxt - 69
M["status_counts_phase2"] = dict(Counter(m["status"].split(" ")[0] for m in M["mechanisms"]))
json.dump(M, open(HERE / "mechanisms.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(M["n_mechanisms"], M["n_added_phase2"], M["status_counts_phase2"])
