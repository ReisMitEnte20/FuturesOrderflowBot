"""Render docs/alpha/INDICATOR_CATALOG.md and docs/alpha/ALPHA-004_MECHANISMS.md from the run reports.

python render_docs.py --out F:\\FOB-Alpha\\runs --docs <repo>\\docs\\alpha
Only summary statistics are written (no market data).
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path


def f(x, k=4):
    if x is None:
        return "–"
    if isinstance(x, bool):
        return "ja" if x else "nein"
    if isinstance(x, (int,)):
        return str(x)
    try:
        v = float(x)
    except (TypeError, ValueError):
        return str(x)
    if abs(v) != 0 and (abs(v) < 1e-3):
        return f"{v:.1e}".replace(".", ",")
    return f"{v:.{k}f}".replace(".", ",")


def pcell(x):
    if x is None:
        return "–"
    v = float(x)
    if v < 0.001:
        return f"{v:.1e}".replace(".", ",")
    return f"{v:.3f}".replace(".", ",")


def esc(s):
    return str(s).replace("|", "\\|").replace("\n", " ")


def catalog_doc(r7: dict, pre7: dict) -> str:
    S = r7["Sections"]
    ic = S["ic"]
    c = S["counts"][0]
    L = []
    L.append("# Indikator-Katalog und Informationsgehalt (ALPHA-007)\n")
    L.append(f"Stand: Lauf `{r7['CreatedUtc']}` · Daten `{r7['DataVersion']}` · Engine `{r7['Engine']}` · "
             f"Vorregistrierung `{pre7['RegisteredUtc']}` (SpecHash `{pre7['SpecHash']}`). "
             "Code: `research/alpha/infocontent/` (`features.py`, `alpha007_indicators.py`). Ergebnis-JSON nur lokal unter "
             "`F:\\FOB-Alpha\\runs\\ALPHA-007\\`.\n")
    L.append("## Ergebnis in einem Satz\n")
    L.append(f"**{r7['Verdict']}** {c['tests']} vorregistrierte Tests; roh p < 0,05: {c['rawP05']} (bei {c['tests']} Tests "
             f"erwartet ≈ {round(c['tests'] * 0.05)} durch Zufall); BH q < 0,05: {c['bhQ05']}; Holm p < 0,05: {c['holmP05']}. "
             "Das größte |IC| liegt bei ≈ 0,05 – keiner der 46 Indikatoren hat auf unseren Daten belastbaren, "
             "korrekturfesten Informationsgehalt für 5/15/30-min-Forward-Renditen.\n")
    L.append("## Methode (kompakt)\n")
    L.append("- Merkmal zum **Schluss** der 1m-Kerze t (nur Daten bis t und frühere Sessions); Forward-Rendite "
             "ln(Schluss_t+h / **Open_t+1**), h ∈ {5, 15, 30} min, nur innerhalb derselben Session (keine Überlappung über "
             "Sessions).")
    L.append("- Rank-IC = Spearman gepoolt über alle Minuten einer Session-Art (London bzw. New York) und alle Tage.")
    L.append(f"- p zweiseitig aus Day-Block-Bootstrap-SE (B = {c['bootstrap']}, Seed {c['seed']}), Tage als Blöcke "
             "(überlappende Forward-Fenster innerhalb eines Tages bleiben zusammen). Holm und BH über die **ganze Familie** "
             f"({c['tests']} = Merkmale × Horizonte × Sessions).")
    L.append("- dev = vor 2026-09-01, test = ab 2026-09-01. **Beide Hälften sind bekannte Forschungshistorie** – kein echtes "
             "Out-of-Sample.")
    L.append("- Nicht verwendet, weil nicht vorhanden: Orderbuch/DOM, Optionen/Gamma, Ganztagsdaten, Tick-Reihenfolge. "
             f"{c['sessionsWithMinuteGaps']} NY-Sessions haben einzelne fehlende Minuten (Merkmale/Renditen dort NaN, nicht "
             "aufgefüllt).\n")
    L.append("## Katalog (exakte kausale Definitionen)\n")
    L.append("| Id | Name | Gruppe | Sessions | Definition (Wert zum Schluss der Kerze t) |")
    L.append("|---|---|---|---|---|")
    for e in pre7["Catalog"]:
        L.append(f"| {e['Id']} | `{e['Name']}` | {e['Group']} | {'beide' if e['Sessions'] == 'both' else 'nur NY'} | "
                 f"{esc(e['Definition'])} |")
    L.append("\nATR14 im Nenner der `*_atr`-Merkmale = F30 (`atr14`). Footprint-Merkmale aus `footprint_levels.parquet` "
             "(Raster 0,25). Stacked Imbalance diagonal (Ask am Preis p gegen Bid eine Stufe tiefer).\n")
    L.append("## Top 20 nach |IC| (volle Stichprobe)\n")
    L.append("| # | Merkmal | Session | h | n | IC | IC dev | IC test | p roh | p Holm | q BH |")
    L.append("|---|---|---|---|---|---|---|---|---|---|---|")
    top = sorted(ic, key=lambda r: -abs(r["ic"] or 0))[:20]
    for i, r in enumerate(top, 1):
        L.append(f"| {i} | `{r['feature']}` | {r['session']} | {r['horizon']} | {r['n']} | {f(r['ic'])} | {f(r['icDev'])} | "
                 f"{f(r['icTest'])} | {pcell(r['p'])} | {pcell(r['pHolm'])} | {pcell(r['qBH'])} |")
    L.append("\n## Kleinste rohe p-Werte (alle mit p roh < 0,05)\n")
    L.append("| Merkmal | Session | h | IC | IC dev | IC test | p roh | p Holm | q BH |")
    L.append("|---|---|---|---|---|---|---|---|---|")
    for r in sorted(ic, key=lambda r: r["p"] if r["p"] is not None else 1):
        if r["p"] is None or r["p"] >= 0.05:
            break
        L.append(f"| `{r['feature']}` | {r['session']} | {r['horizon']} | {f(r['ic'])} | {f(r['icDev'])} | {f(r['icTest'])} | "
                 f"{pcell(r['p'])} | {pcell(r['pHolm'])} | {pcell(r['qBH'])} |")
    L.append("\n## Je Merkmal: stärkster Test (max |IC| über 2 Sessions × 3 Horizonte)\n")
    L.append("| Merkmal | Session | h | IC | p roh | p Holm | Vorzeichen dev = test |")
    L.append("|---|---|---|---|---|---|---|")
    best = {}
    for r in ic:
        if r["feature"] not in best or abs(r["ic"] or 0) > abs(best[r["feature"]]["ic"] or 0):
            best[r["feature"]] = r
    for e in pre7["Catalog"]:
        r = best.get(e["Name"])
        if r:
            L.append(f"| `{r['feature']}` | {r['session']} | {r['horizon']} | {f(r['ic'])} | {pcell(r['p'])} | {pcell(r['pHolm'])} | "
                     f"{f(r['signStable'])} |")
    L.append("\n## Quintil-Spreads netto (Top 10 nach |IC|)\n")
    L.append("Quintilgrenzen nur aus dev; Regel je Minute in IC-Richtung (oberes Quintil long / unteres short bei IC > 0, sonst "
             "umgekehrt), Open t+1 → Schluss t+h, 1 MNQ, 1,00 Punkt (= 2,00 USD) Kosten je Round Trip. Überlappende Signale "
             "ohne Positionslogik – **keine Strategie**, nur Größenordnung Spread vs. Kosten. `Drift` = mittlere Forward-Bewegung "
             "aller Minuten (ein reiner Long-Bias verdient sie ohne Merkmal).\n")
    L.append("| Merkmal | Session | h | IC | Spread Q5−Q1 dev | test | netto/Signal dev (Pkt) | test | Drift dev | test |")
    L.append("|---|---|---|---|---|---|---|---|---|---|")
    for q in S["quintiles"]:
        L.append(f"| `{q['feature']}` | {q['session']} | {q['horizon']} | {f(q['ic'])} | {f(q['spreadGross_dev'], 2)} | "
                 f"{f(q['spreadGross_test'], 2)} | {f(q['netPerTrade_dev'], 2)} | {f(q['netPerTrade_test'], 2)} | "
                 f"{f(q.get('driftAllMinutesPts_dev'), 2)} | {f(q.get('driftAllMinutesPts_test'), 2)} |")
    L.append("\n## Einordnung\n")
    L.append("- Kein Test überlebt Holm; BH findet ebenfalls nichts. Die Zahl roher Treffer liegt unter dem Zufallsniveau.")
    L.append("- Die größten |IC| betreffen Volatilitäts-/Impact-Merkmale (`lambda30`, `rv15`, `atr14`) in London über 30 min "
             "mit positivem Vorzeichen; das ist mit einem Long-Drift in volatilen Phasen vereinbar und kein Orderflow-Signal. "
             "Die positiven Quintil-Netto-Werte sind deshalb gegen die Drift-Spalte zu lesen.")
    L.append("- Orderflow-Merkmale (Delta, CVD, Stacked Imbalances, Absorption) zeigen nur schwache, kurzfristig negative "
             "(Mean-Reversion-)ICs bei 5 min in London, |IC| ≈ 0,01–0,02 – nach Kosten von 1 Punkt nicht handelbar.")
    L.append("- Nächster sinnvoller Schritt nur mit neuen Daten (z. B. echte Tick-Reihenfolge/Orderbuch) oder als Filter auf "
             "bestehende Signale mit eigener Vorregistrierung; keine Strategie aus diesen Merkmalen ableiten.\n")
    return "\n".join(L)


def mech_doc(r4: dict, pre4: dict) -> str:
    S = r4["Sections"]
    tests = {t["test"]: t for t in S["tests"]}
    pm = {m["Id"]: m for m in pre4["Mechanisms"]}
    nf = {x["id"]: x for x in S["nonFamily"]}
    L = []
    L.append("# ALPHA-004 – Literatur-Mechanismen auf MNQ (Informationsgehalt zuerst)\n")
    L.append(f"Stand: Lauf `{r4['CreatedUtc']}` · Daten `{r4['DataVersion']}` · Engine `{r4['Engine']}` · Vorregistrierung "
             f"`{pre4['RegisteredUtc']}` (SpecHash `{pre4['SpecHash']}`, `F:\\FOB-Alpha\\runs\\ALPHA-004\\prereg.json`). "
             "Code: `research/alpha/infocontent/alpha004_spec.py` (eingefrorene Operationalisierung), `alpha004_mechanisms.py`.\n")
    L.append("## Ergebnis\n")
    L.append(f"**{r4['Verdict']}**\n")
    for s in r4["Summary"]:
        L.append(f"- {s}")
    L.append("")
    L.append("## Methode (kompakt)\n")
    g = pre4["Global"]
    for k in ("Costs", "Causality", "Inference", "Family", "Split"):
        L.append(f"- **{k}:** {g[k]}")
    L.append("- **Urteile:** bestätigt = alle Pflichttests Holm p < 0,05 und alle Punktkriterien erfüllt; Hinweis = nur roh "
             "p < 0,05 in Hypothesenrichtung (bzw. Kriterium ohne inferenziellen Test erfüllt); verworfen = sonst; "
             "blocked_by_data = Daten fehlen; nicht_getestet = keine neue prüfbare Regel / unterbestimmt.")
    L.append(f"- **{g['ExpectedNull']}**\n")
    L.append("## Übersicht je Mechanismus\n")
    L.append("| Id | Mechanismus | n | Effekt (Einheit) | t | p roh | p Holm | q BH | Effekt dev / test | Urteil |")
    L.append("|---|---|---|---|---|---|---|---|---|---|")
    for m in S["mechanisms"]:
        if m.get("tests"):
            t = tests[m["tests"][0]]
            L.append(f"| {m['id']} | {esc(m['name'])} | {t['n']} | {f(t['effect'])} ({esc(t['unit'])}) | {f(t['t'], 2)} | "
                     f"{pcell(t['pRaw'])} | {pcell(t['pHolm'])} | {pcell(t['qBH'])} | {f(t['effectDev'])} / {f(t['effectTest'])} | "
                     f"{m['verdict']} |")
        else:
            L.append(f"| {m['id']} | {esc(m['name'])} | – | – | – | – | – | – | – | {m['verdict']} |")
    L.append("\n## Alle Tests der Familie\n")
    L.append("| Test | Pflicht | n | Effekt | t | p roh | p Holm | q BH | n dev / test | Kriterien | Details |")
    L.append("|---|---|---|---|---|---|---|---|---|---|---|")
    for t in S["tests"]:
        crit = "; ".join(f"{c['name']}: {'✓' if c['ok'] else '✗'}" for c in t["criteria"])
        det = {k: v for k, v in t["details"].items() if not isinstance(v, (list, dict))}
        dets = ", ".join(f"{k}={v}" for k, v in det.items())
        L.append(f"| {t['test']} | {'ja' if t['required'] else 'Zusatz'} | {t['n']} | {f(t['effect'])} | {f(t['t'], 2)} | "
                 f"{pcell(t['pRaw'])} | {pcell(t['pHolm'])} | {pcell(t['qBH'])} | {t['nDev']} / {t['nTest']} | {esc(crit)} | "
                 f"{esc(dets)} |")
    L.append("\n## Regeln und Anmerkungen je Mechanismus\n")
    L.append("Regeltext = `proposed_mnq_hypothesis` aus `research/alpha/papers/mechanisms.json` (wörtlich, englisch; als Daten "
             "behandelt). Operationalisierung: siehe `prereg.json` → `Mechanisms[].Tests[].test`.\n")
    for m in S["mechanisms"]:
        L.append(f"**{m['id']} – {esc(m['name'])}** · Urteil: *{m['verdict']}*  ")
        L.append(f"Regel: {esc(pm[m['id']]['SuccessCriterionVerbatim'])}  ")
        extra = []
        if m.get("tests"):
            for tid in m["tests"]:
                t = tests[tid]
                extra.append(f"{tid}: n {t['n']}, Effekt {f(t['effect'])}, p roh {pcell(t['pRaw'])}, Holm {pcell(t['pHolm'])}, "
                             "Kriterien " + ", ".join(f"{c['name']} {'✓' if c['ok'] else '✗'}" for c in t["criteria"]))
        if m["id"] == "M12":
            d = nf["M12"]
            extra.append(f"P(Floor-Bruch) fest 3 MNQ {f(d['pBreachFixed3'])} vs. proportional {f(d['pBreachProportional'])} bei "
                         f"gleichem mittleren End-PnL {f(d['meanPnlFixed3'], 1)} USD (k = {f(d['kCalibrated'])}). {d['note']}")
        if m["id"] == "M15":
            d = nf["M15"]
            extra.append(f"B/R0 Tages-Sharpe {f(d['SRdaily'])} (annualisiert {f(d['SRannual'], 2)}), Schiefe {f(d['skew'], 2)}, "
                         f"Kurtosis {f(d['kurt'], 2)}; DSR " + ", ".join(f"N={x['N']}: {f(x['DSR'])}" for x in d["dsr"]) +
                         f" (Schwelle 0,95 nicht erreicht). {d['note']}")
        if m.get("note"):
            extra.append(m["note"])
        if extra:
            L.append("Ergebnis: " + " · ".join(esc(x) for x in extra))
        L.append("")
    opp = [t for t in S["tests"] if t["t"] is not None and t["t"] <= -2]
    if opp:
        L.append("## Auffällig in Gegenrichtung (nur explorativ, nicht Teil einer Hypothese)\n")
        L.append("Diese Effekte gehen deutlich **gegen** die vorregistrierte Richtung. Sie sind keine Bestätigung von irgendetwas; "
                 "eine Umkehr-Hypothese bräuchte eine eigene Vorregistrierung und neue Daten.\n")
        for t in opp:
            L.append(f"- {t['test']}: Effekt {f(t['effect'])} ({esc(t['unit'])}), t = {f(t['t'], 2)}, dev {f(t['effectDev'])} / "
                     f"test {f(t['effectTest'])}.")
        L.append("")
    L.append("## Grenzen\n")
    L.append("- Nur 1m-Kerzen + 1m-Footprint, zwei Session-Fenster, 11 Monate (448 Sessions); NY fehlt an 6 Lückentagen.")
    L.append("- dev/test sind beide bekannte Forschungshistorie; B/R0 (M11–M15, M31) wurde auf genau diesen Daten entworfen.")
    L.append("- Kleine n: M09 (RVOL ≥ 1,5: n = 2), M36 (n = 1), M34 (n = 41) – dort ist kein Urteil mit Power möglich; die "
             "Kriterien bleiben trotzdem unverändert wie vorregistriert.")
    L.append("- Kalenderabhängige Mechanismen (M08, M21, M29, M37) sind blockiert, weil kein Kalender im Export liegt; ein "
             "Kalender wurde bewusst nicht aus dem Gedächtnis ergänzt.\n")
    return "\n".join(L)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", required=True)
    ap.add_argument("--docs", required=True)
    a = ap.parse_args()
    out, docs = Path(a.out), Path(a.docs)
    r7 = json.loads((out / "ALPHA-007" / "report.json").read_text(encoding="utf-8"))
    p7 = json.loads((out / "ALPHA-007" / "prereg.json").read_text(encoding="utf-8"))
    r4 = json.loads((out / "ALPHA-004" / "report.json").read_text(encoding="utf-8"))
    p4 = json.loads((out / "ALPHA-004" / "prereg.json").read_text(encoding="utf-8"))
    docs.mkdir(parents=True, exist_ok=True)
    (docs / "INDICATOR_CATALOG.md").write_text(catalog_doc(r7, p7), encoding="utf-8")
    (docs / "ALPHA-004_MECHANISMS.md").write_text(mech_doc(r4, p4), encoding="utf-8")
    print("written", docs / "INDICATOR_CATALOG.md", docs / "ALPHA-004_MECHANISMS.md")


if __name__ == "__main__":
    main()
