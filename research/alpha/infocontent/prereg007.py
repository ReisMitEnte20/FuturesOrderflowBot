"""Freeze the ALPHA-007 pre-registration (run BEFORE computing any IC).

python prereg007.py --out F:\\FOB-Alpha\\runs
"""
from __future__ import annotations

import argparse
from pathlib import Path

from common import DATA_VERSION, ENGINE, write_prereg_once
from features import CATALOG, HORIZONS

B_IC = 5000
SEED = 7007
TOP_QUINTILE = 10


def build() -> dict:
    n_lon = sum(1 for c in CATALOG if c[3] == "both")
    n_ny = len(CATALOG)
    fam = (n_lon + n_ny) * len(HORIZONS)
    return {
        "Id": "ALPHA-007",
        "Title": "Informationsgehalt von 46 kausalen 1m-Indikatoren (Rank-IC vor jeder Strategie)",
        "Hypothesis": "H1 je (Merkmal, Horizont, Session): Rank-IC (Spearman) zwischen Merkmal zum Kerzenschluss t und Forward-Rendite "
                      "ln(Schluss_t+h / Open_t+1) ≠ 0. H0: IC = 0.",
        "SearchSpace": f"{len(CATALOG)} Merkmale (Katalog unten; london_ret und gap_ln nur NY) × Horizonte {list(HORIZONS)} min × "
                       f"Session {{London, NewYork}} = {fam} Tests. Keine Parametervariation nach Ergebnissicht.",
        "MaxTrials": fam,
        "FamilySize": fam,
        "Selection": "Keine Strategie, kein Sieger. IC gepoolt über alle Minuten der Session (alle Tage), Ränge je Test neu. "
                     f"p = zweiseitig, Normalapproximation mit Day-Block-Bootstrap-SE (B = {B_IC}, Seed {SEED}); Holm über die ganze "
                     f"Familie ({fam}), BH q zusätzlich. Quintil-Spreads netto (1,00 Pkt Round Trip) für die {TOP_QUINTILE} Tests mit "
                     "größtem |IC| (volle Stichprobe): Quintilgrenzen NUR aus dev, angewandt auf dev und test; Handelsregel je Signal "
                     "in IC-Richtung (oberes Quintil long/unteres short bei IC > 0, umgekehrt bei IC < 0), Open t+1 → Schluss t+h.",
        "Validation": "dev = Tag < 2026-09-01, test = Tag ≥ 2026-09-01, IC und p je Hälfte berichtet. Beide Hälften sind bekannte "
                      "Forschungshistorie – kein echtes Out-of-Sample. Überlappende Minuten-Forward-Renditen → nur Day-Block-Inferenz.",
        "Causality": "Merkmal nutzt nur Daten bis Schluss t (und frühere Sessions); Forward-Rendite ab Open t+1, nur innerhalb derselben "
                     "Session; keine Ganztagsdaten, kein Orderbuch, keine Optionen.",
        "Catalog": [{"Id": c[0], "Name": c[1], "Group": c[2], "Sessions": c[3], "Definition": c[4]} for c in CATALOG],
        "Horizons": list(HORIZONS),
        "Bootstrap": B_IC,
        "Seed": SEED,
        "DataVersion": DATA_VERSION,
        "Engine": ENGINE,
    }


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", required=True)
    a = ap.parse_args()
    res = write_prereg_once(Path(a.out) / "ALPHA-007" / "prereg.json", build())
    print("prereg", res["SpecHash"], res["RegisteredUtc"], "tests", res["FamilySize"])


if __name__ == "__main__":
    main()
