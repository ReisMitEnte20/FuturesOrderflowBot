"""ALPHA3-MONEY-01 - getrennt beschriftete Blockstatistiken (Diagnose; ändert keine Originalergebnisse).

Liest monthly_cashflow.csv, payouts.csv, funded.csv (ALPHA3-MONEY-01) und daily.csv (ALPHA3-ROBUST-01) und schreibt
blocks_summary.json in einen eigenen Ordner. Alle Beträge modellierte Eingänge nach 90 % Split, keine echten Zahlungen.

  python -I research/alpha/money/alpha3_blocks.py <runs_dir> <out_dir>

Definitionen (je Szenario, Flex 1 Tick, falls nicht anders genannt):
- pooled_funded: alle vollständigen 30-Tage-Blöcke ab hypothetischem Funded-Start (Perspektive `funded`), gepoolt über alle Starts.
- weighted_funded: dieselben Blöcke, Gewicht je Block = 1 / Blockzahl seines Starts (jeder Start zählt gleich); gewichteter Median.
  Das ist NICHT der Median der Einzelmediane.
- fair60_first2: nur die 129 fairen Funded-Starts (Perspektive `fundedFair60`), jeweils Block 1 und 2.
- eval_pooled: alle Blöcke ab Eval-Kauf (Perspektive `eval`), ohne Kaufpreis.
- first_payout_eval: Wartezeit bis zum ersten modellierten Eingang, nur Starts mit beobachtetem Eingang (Starttag = Tag 1).
- zero_after_loss: Nullblöcke, deren Konto vor Blockbeginn bereits verloren war (bekannte Null, kein fehlender Wert).
"""
from __future__ import annotations

import csv
import json
import sys
from collections import defaultdict
from datetime import date
from pathlib import Path
from statistics import mean, median


def rd(p: Path) -> list[dict]:
    with p.open(encoding="utf-8", newline="") as f:
        return list(csv.DictReader(f))


def d(s: str) -> date:
    return date.fromisoformat(s)


def wmedian(vals: list[float], ws: list[float]) -> float:
    pairs = sorted(zip(vals, ws)); tot = sum(ws); acc = 0.0
    for v, w in pairs:
        acc += w
        if acc >= tot / 2:
            return v
    return pairs[-1][0]


def block_stats(blocks: list[dict]) -> dict:
    v = [float(b["received_trader"]) for b in blocks]
    return dict(blocks=len(v), starts=len({b["start"] for b in blocks}), zero=sum(1 for x in v if x == 0),
                zero_share=round(sum(1 for x in v if x == 0) / len(v), 4) if v else None,
                median=round(median(v), 2) if v else None, mean=round(mean(v), 2) if v else None)


def main(argv: list[str]) -> int:
    runs, out = Path(argv[1]), Path(argv[2]); out.mkdir(parents=True, exist_ok=True)
    mc = rd(runs / "ALPHA3-MONEY-01" / "monthly_cashflow.csv")
    pay = rd(runs / "ALPHA3-MONEY-01" / "payouts.csv")
    fun = rd(runs / "ALPHA3-MONEY-01" / "funded.csv")
    daily = rd(runs / "ALPHA3-ROBUST-01" / "daily.csv")
    lost = {(r["scenario"], r["perspective"], r["start"]): r["lost_day"] for r in fun}
    obs = {(r["scenario"], r["perspective"], r["start"]): r["obs_limit"] for r in fun}
    # die 129 fairen Starttage (volle 60 Tage Daten) aus ALPHA2-PAIR-01/accounts.csv, identisch für alle Szenarien
    fair_starts = {r["start"] for r in rd(runs / "ALPHA2-PAIR-01" / "accounts.csv")
                   if r["variant"] == "P0" and r["slip"] == "1" and r["stress"] == "base" and r["horizon"] == "60" and r["fair60"] == "1"}
    data_end = max(r["day"] for r in rd(runs / "ALPHA3-ROBUST-01" / "daily.csv"))
    res: dict = {"id": "ALPHA3-MONEY-BLOCKS-01", "unit": "USD nach 90 % Split, modelliert", "scenarios": {}}
    for sc in ("P0-Flex-1T", "P1-Flex-1T", "P0-Flex-2T", "P1-Flex-2T"):
        by = defaultdict(list)
        for r in mc:
            if r["scenario"] == sc:
                by[r["perspective"]].append(r)
        s: dict = {}
        f = by["funded"]
        s["pooled_funded"] = block_stats(f)
        n_per = defaultdict(int)
        for b in f:
            n_per[b["start"]] += 1
        ws = [1.0 / n_per[b["start"]] for b in f]; vs = [float(b["received_trader"]) for b in f]
        s["weighted_funded"] = dict(weighted_median=wmedian(vs, ws), weighted_zero_share=round(sum(w for v, w in zip(vs, ws) if v == 0) / sum(ws), 4),
                                    rule="Gewicht je Block = 1 / Blockzahl seines Starts")
        za = [b for b in f if float(b["received_trader"]) == 0 and lost.get((sc, "funded", b["start"])) and d(lost[(sc, "funded", b["start"])]) < d(b["from"])]
        zb = [b for b in za if b["to"] > obs[(sc, "funded", b["start"])]]
        s["zero_after_loss_funded"] = dict(
            lost_before_block=len(za), beyond_obs_limit=len(zb), mean_all=s["pooled_funded"]["mean"],
            mean_without_beyond_obs_limit=round(mean([float(b["received_trader"]) for b in f if b not in zb]), 2) if len(zb) < len(f) else None,
            mean_without_lost_before_block=round(mean([float(b["received_trader"]) for b in f if b not in za]), 2) if len(za) < len(f) else None,
            data_end=data_end, note="bekannte Nullen nach Kontoverlust (kein fehlender Wert); beyond_obs_limit = Block endet nach der Beobachtungsgrenze des Starts (obs_limit)")
        fair = [b for b in f if b["start"] in fair_starts]
        b12 = [b for b in fair if b["block"] in ("1", "2")]
        s["fair60_first2"] = block_stats(b12)
        s["fair60_block1"] = block_stats([b for b in fair if b["block"] == "1"])
        s["fair60_block2"] = block_stats([b for b in fair if b["block"] == "2"])
        cum = defaultdict(float)
        for b in b12:
            cum[b["start"]] += float(b["received_trader"])
        s["fair60_first2"]["fair_starts"] = len(fair_starts)
        s["fair60_cum_day60"] = dict(starts=len(cum), median=round(median(cum.values()), 2) if cum else None,
                                     note="Summe Block 1+2 je Start (entspricht kumuliert bis Funded-Tag 60)")
        s["eval_pooled"] = block_stats(by["eval"])
        first = {}
        for p in pay:
            if p["scenario"] == sc and p["perspective"] == "eval" and p["no"] == "1":
                first[p["start"]] = (d(p["receipt"]) - d(p["start"])).days + 1
        starts_eval = {r["start"] for r in fun if r["scenario"] == sc and r["perspective"] == "eval"}
        w = list(first.values())
        s["first_payout_eval"] = dict(starts=len(starts_eval), observed=len(w), mean_days=round(mean(w), 2) if w else None,
                                      median_days=median(w) if w else None, rule="nur Starts mit beobachtetem erstem Eingang; Starttag = Tag 1")
        res["scenarios"][sc] = s
    # 13.11.2026: P1 - P0 bei 1 MNQ
    for slip in ("1", "2"):
        tot = sum(float(r[f"P1_{slip}"]) - float(r[f"P0_{slip}"]) for r in daily)
        day = next((float(r[f"P1_{slip}"]) - float(r[f"P0_{slip}"]) for r in daily if r["day"] == "2026-11-13"), 0.0)
        res[f"nov13_{slip}t"] = dict(diff_total_1mnq=round(tot, 2), diff_on_day=round(day, 2), diff_without_day=round(tot - day, 2),
                                     note="1 MNQ; Fair60-Passvergleich (3 MNQ) ist eine andere Größe")
    (out / "blocks_summary.json").write_text(json.dumps(res, indent=2, ensure_ascii=False), encoding="utf-8", newline="\n")
    sys.stdout.reconfigure(encoding="utf-8")
    print(json.dumps(res, indent=1, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
