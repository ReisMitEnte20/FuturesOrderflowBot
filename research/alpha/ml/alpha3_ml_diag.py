"""ALPHA3-ML-DIAG-01 - Diagnose der ML-Abweichung (Export vs. Wiederholung) und getrennte Korrekturen.

Ändert alpha3_ml.py und dessen Ergebnis (runs/ALPHA3-ML-01) NICHT. Lädt die Originalfunktionen und prüft:
 1. Eingabematrix: data/v1-Footprint (Export) gegen bars_1m.parquet (Wiederholung von Codex), Reihenfolge und Präzision.
 2. Zufallszustand: Elastic Net nutzt solver="saga" ohne random_state -> globaler NumPy-Zustand. Export ohne Seed,
    Wiederholung mit np.random.seed(13122026). Verteilung über 20 feste random_state-Werte.
 3. Invarianz: Merkmale für einen Filter VOR der Order dürfen nicht vom späteren Fill abhängen (stop_pts).
 4. Embargo: Kalendertag (Original) gegen Handelstag (Korrektur).
 5. Log-Loss-Vergleich: Basisrate aus den Testlabels (Original) gegen Basisrate aus dem Training je Fold (Korrektur).
Kein Training auf Vorwärtstagen: nur die historischen P0-Trades aus decisions.csv (bis 24.11.2026).

  python -I research/alpha/ml/alpha3_ml_diag.py <decisions.csv> <data_v1_dir> <signals_reference.csv> <out_dir> [bars_1m.parquet]
"""
from __future__ import annotations

import csv
import json
import runpy
import sys
import warnings
from datetime import datetime, timedelta
from pathlib import Path

import numpy as np
import sklearn
from sklearn.exceptions import ConvergenceWarning
from sklearn.linear_model import LogisticRegression
from sklearn.metrics import log_loss, roc_auc_score

HERE = Path(__file__).resolve().parent
ML = runpy.run_path(str(HERE / "alpha3_ml.py"))
SEED, FEATURES, features, models, fit_select = ML["SEED"], ML["FEATURES"], ML["features"], ML["models"], ML["fit_select"]


def p0_rows(dec: Path) -> list[dict]:
    return [r for r in csv.DictReader(open(dec, encoding="utf-8")) if r["variant"] == "P0" and r["slip"] == "1" and r["decision"] == "taken"]


def build(rows, loader) -> list[dict]:
    """Merkmale mit austauschbarer Kerzenquelle (setzt load_bars im Originalmodul-Namensraum)."""
    g = features.__globals__
    old = g["load_bars"]
    g["load_bars"] = loader
    try:
        return features(rows, Path("."))
    finally:
        g["load_bars"] = old


def json_loader(data: Path):
    import gzip
    cache = {}

    def f(_, session, day):
        k = (session, day)
        if k not in cache:
            p = data / "footprint1m" / f"{session}_{day}.json.gz"
            cache[k] = json.load(gzip.open(p))["minutes"] if p.exists() else None
        return cache[k]
    return f


def parquet_loader(path: Path):
    import pandas as pd
    b = pd.read_parquet(path).sort_values("t_open_utc").reset_index(drop=True)
    cache = {(s, d): [dict(t=r.t_open_utc.isoformat(), c=r.close, h=r.high, l=r.low, bid=r.fp_bid_volume, ask=r.fp_ask_volume) for r in g.itertuples()]
             for (d, s), g in b.groupby(["day", "session"])}
    return lambda _, s, d: cache.get((s, d))


def trading_days(obs) -> list[str]:
    return sorted({o["day"] for o in obs})


def evaluate(obs, name, make, embargo="calendar", base="test", tdays=None) -> dict:
    """Wie main() im Original, mit umschaltbarem Embargo und Basisrate. Gibt Kennzahlen und OOS-Vorhersagen zurück."""
    months = sorted({o["day"][:7] for o in obs})
    preds = []
    for m in [m for m in months if m >= "2026-04"]:
        start = datetime.fromisoformat(m + "-01T00:00:00+00:00")
        if embargo == "calendar":
            emb = start - timedelta(days=1)
        else:  # Handelstag: Beginn des letzten Handelstags vor Monatsbeginn
            prev = [d for d in tdays if d < m + "-01"]
            emb = datetime.fromisoformat(prev[-1] + "T00:00:00+00:00") if prev else start
        tr = [o for o in obs if o["exit"] < emb]
        te = [o for o in obs if o["day"][:7] == m]
        if len(tr) < 30 or not te or len({o["y"] for o in tr}) < 2:
            continue
        Xtr = np.array([o["x"] for o in tr]); ytr = np.array([o["y"] for o in tr])
        sc, mdl, C = fit_select(name, make, Xtr, ytr)
        p = mdl.predict_proba(sc.transform(np.array([o["x"] for o in te])))[:, 1]
        for o, pi in zip(te, p):
            preds.append({"day": o["day"], "entry": o["entry"].isoformat(), "month": m, "p": float(pi), "y": o["y"], "net": o["net"], "C": C,
                          "train_rate": float(ytr.mean()), "n_train": len(tr)})
    y = np.array([x["y"] for x in preds]); p = np.array([x["p"] for x in preds]); net = np.array([x["net"] for x in preds])
    take = p >= 0.5
    if base == "test":
        ll_base = float(log_loss(y, np.full_like(p, y.mean()), labels=[0, 1]))
    else:
        ll_base = float(log_loss(y, np.array([x["train_rate"] for x in preds]), labels=[0, 1]))
    return {"test_trades": int(len(preds)), "auc": float(roc_auc_score(y, p)) if len(set(y)) == 2 else None,
            "log_loss": float(log_loss(y, p, labels=[0, 1])), "log_loss_base_rate": ll_base, "base_rate_source": base, "embargo": embargo,
            "taken": int(take.sum()), "net_filtered_usd_1c": float(net[take].sum()), "net_unfiltered_usd_1c": float(net.sum()),
            "n_train_by_month": {x["month"]: x["n_train"] for x in preds}, "preds": preds}


def strip(d: dict) -> dict:
    return {k: v for k, v in d.items() if k != "preds"}


def main(argv) -> int:
    dec, data, ref, out = Path(argv[1]), Path(argv[2]), Path(argv[3]), Path(argv[4]); out.mkdir(parents=True, exist_ok=True)
    parquet = Path(argv[5]) if len(argv) > 5 else None
    rows = p0_rows(dec)
    res: dict = {"id": "ALPHA3-ML-DIAG-01", "versions": {"python": sys.version.split()[0], "numpy": np.__version__, "sklearn": sklearn.__version__},
                 "original_untouched": "runs/ALPHA3-ML-01/ml.json und research/alpha/ml/alpha3_ml.py unverändert"}

    # 1. Eingabematrix
    A = build(rows, json_loader(data))
    XA = np.array([o["x"] for o in A]); keyA = [(o["day"], o["entry"].isoformat()) for o in A]
    res["matrix_json"] = {"rows": len(A), "cols": FEATURES}
    if parquet:
        B = build(rows, parquet_loader(parquet))
        XB = np.array([o["x"] for o in B]); keyB = [(o["day"], o["entry"].isoformat()) for o in B]
        same_rows = keyA == keyB
        res["matrix_compare"] = {"rows_json": len(A), "rows_parquet": len(B), "same_row_order": same_rows,
                                 "max_abs_diff_by_feature": {f: float(np.max(np.abs(XA[:, i] - XB[:, i]))) for i, f in enumerate(FEATURES)} if same_rows else None,
                                 "bitwise_identical": bool(same_rows and np.array_equal(XA, XB)),
                                 "labels_identical": [o["y"] for o in A] == [o["y"] for o in B]}

    # 2. Zufallszustand Elastic Net
    mk = models()["elastic_net"]
    rs: dict = {}
    with warnings.catch_warnings(record=True) as w:
        warnings.simplefilter("always", ConvergenceWarning)
        np.random.seed(SEED); r1 = evaluate(A, "elastic_net", mk)
        np.random.seed(SEED); r2 = evaluate(A, "elastic_net", mk)
        conv = sum(1 for x in w if issubclass(x.category, ConvergenceWarning))
    rs["seeded_global_twice_identical"] = [x["p"] for x in r1["preds"]] == [x["p"] for x in r2["preds"]]
    rs["seeded_global_13122026"] = strip(r1)
    rs["convergence_warnings_seeded_run"] = conv
    dist = []
    for k in range(20):
        mkk = (lambda C, k=k: LogisticRegression(C=C, penalty="elasticnet", l1_ratio=0.5, solver="saga", max_iter=5000, random_state=k))
        with warnings.catch_warnings():
            warnings.simplefilter("ignore", ConvergenceWarning)
            e = evaluate(A, "elastic_net", mkk)
        dist.append({"random_state": k, "taken": e["taken"], "net_filtered_usd_1c": e["net_filtered_usd_1c"], "auc": e["auc"]})
    rs["by_random_state"] = dist
    rs["export_value"] = {"taken": 2, "net_filtered_usd_1c": 361.0, "auc": 0.4481132075471698}
    rs["codex_rerun_value"] = {"taken": 12, "net_filtered_usd_1c": -66.0, "auc": 0.44599056603773585}
    rs["export_reproduced_by_any_state"] = any(d["taken"] == 2 and d["net_filtered_usd_1c"] == 361.0 for d in dist)
    res["elastic_net_random_state"] = rs
    # Vorhersagen p nahe 0,5: wie viele Testtrades liegen so nah an der Schwelle, dass winzige Unterschiede die Entscheidung kippen?
    pp = np.array([x["p"] for x in r1["preds"]])
    res["elastic_net_threshold_margin"] = {"within_0_01": int(np.sum(np.abs(pp - 0.5) < 0.01)), "within_0_02": int(np.sum(np.abs(pp - 0.5) < 0.02)), "n": int(len(pp))}

    # 3. Invarianz stop_pts gegenüber dem späteren Fill
    refp = {r["signal_id"]: r["ref_price"] for r in csv.DictReader(open(ref, encoding="utf-8"))}
    shifted = [dict(r, entry=str(float(r["entry"]) + 1.0)) for r in rows]            # Fill 4 Ticks schlechter, Signal unverändert
    S = build(shifted, json_loader(data)); XS = np.array([o["x"] for o in S])
    changed = [f for i, f in enumerate(FEATURES) if not np.array_equal(XA[:, i], XS[:, i])]
    fixed = [dict(r, entry=refp[r["signal_id"]]) for r in rows]
    fixed_sh = [dict(r, entry=refp[r["signal_id"]]) for r in shifted]
    F1 = build(fixed, json_loader(data)); F2 = build(fixed_sh, json_loader(data))
    XF1 = np.array([o["x"] for o in F1]); XF2 = np.array([o["x"] for o in F2])
    diff_fill = sum(1 for r in rows if abs(float(r["entry"]) - float(refp[r["signal_id"]])) > 1e-9)
    res["invariance_stop_pts"] = {
        "original_features_changed_by_fill_shift": changed, "original_invariant": not changed,
        "corrected_uses": "ref_price des Signals (signals_reference.csv) statt Fill", "corrected_invariant": bool(np.array_equal(XF1, XF2)),
        "trades_fill_differs_from_signal": diff_fill, "trades": len(rows)}

    # 4./5. Korrekturen getrennt und gemeinsam, je Modell; Original-Einstellung zum Vergleich (global geseedet)
    td = trading_days(A)
    variants = {"original_seeded": dict(obs=A, embargo="calendar", base="test"),
                "embargo_trading_day": dict(obs=A, embargo="trading", base="test"),
                "base_rate_from_train": dict(obs=A, embargo="calendar", base="train"),
                "stop_from_signal": dict(obs=F1, embargo="calendar", base="test"),
                "all_corrections": dict(obs=F1, embargo="trading", base="train")}
    comp = {}
    allpreds = []
    for vn, v in variants.items():
        comp[vn] = {}
        for name, make in models().items():
            np.random.seed(SEED)
            with warnings.catch_warnings():
                warnings.simplefilter("ignore", ConvergenceWarning)
                e = evaluate(v["obs"], name, make, v["embargo"], v["base"], td)
            comp[vn][name] = strip(e)
            for x in e["preds"]:
                allpreds.append({"variant": vn, "model": name, "day": x["day"], "entry_utc": x["entry"], "month": x["month"], "p": round(x["p"], 6), "y": x["y"],
                                 "net_usd_1c": x["net"], "C": x["C"], "train_rate": round(x["train_rate"], 6)})
    res["variants"] = comp
    res["verdict"] = {"no_filter_beats_unfiltered": all(m["net_filtered_usd_1c"] <= m["net_unfiltered_usd_1c"] for v in comp.values() for m in v.values()),
                      "text": "Kein Modell in keiner Variante besser als ungefiltert (Netto 1 MNQ, OOS)"}
    (out / "ml_diag.json").write_text(json.dumps(res, indent=2, ensure_ascii=False, default=str), encoding="utf-8", newline="\n")
    with open(out / "oos_predictions.csv", "w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=list(allpreds[0].keys()), lineterminator="\n"); w.writeheader(); w.writerows(allpreds)
    sys.stdout.reconfigure(encoding="utf-8")
    print(json.dumps({k: res[k] for k in ("versions", "matrix_json", "elastic_net_threshold_margin", "invariance_stop_pts", "verdict")}, indent=1, ensure_ascii=False, default=str))
    print("matrix_compare", json.dumps(res.get("matrix_compare"), ensure_ascii=False))
    print("seeded twice identical", rs["seeded_global_twice_identical"], "| seeded", {k: rs["seeded_global_13122026"][k] for k in ("taken", "net_filtered_usd_1c", "auc")},
          "| conv warnings", conv, "| export by any state", rs["export_reproduced_by_any_state"])
    print("by state", [(d["random_state"], d["taken"], d["net_filtered_usd_1c"]) for d in dist])
    for vn, v in comp.items():
        print(vn, {n: (m["taken"], m["net_filtered_usd_1c"], round(m["log_loss"], 4), round(m["log_loss_base_rate"], 4)) for n, m in v.items()})
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
