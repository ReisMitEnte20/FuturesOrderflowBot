"""ALPHA3-ML-01 - Meta-Labeling fuer bestehende B/R0-Signale (P0, 1 Tick), streng chronologisch.

Frage: Kann ein Modell aus Merkmalen, die beim Einstieg bekannt sind, die Trades von P0 so filtern,
dass nach Kosten mehr uebrig bleibt als ohne Filter? Kein neues Signal, keine neue Richtung.

Kontrollen gegen Leakage:
- aeussere Tests: Kalendermonate ab April 2026, jedes Modell sieht nur Trades, deren Ausstieg
  mindestens 1 Handelstag (Embargo) vor Monatsbeginn liegt (Purging);
- Skalierung nur auf dem Trainingsteil; Hyperparameter innerhalb des Trainingsteils
  (letzte 30 % zeitlich als Validierung), nie auf dem Testmonat;
- Merkmale nur aus 1m-Kerzen/Footprint VOR der Einstiegskerze und aus dem Signal selbst.
Entscheidungsregel vorab: Trade nehmen, wenn p(Gewinn) >= 0,5.
Vereinfachung: Filter auf die von P0 tatsaechlich genommenen Trades (keine Neusimulation der Tagesregel).

Aufruf: python -I alpha3_ml.py <decisions.csv> <data_v1_dir> <out_dir>
"""
from __future__ import annotations

import csv
import gzip
import json
import sys
from datetime import datetime, timedelta
from pathlib import Path

import numpy as np
from sklearn.ensemble import GradientBoostingClassifier, RandomForestClassifier
from sklearn.linear_model import LogisticRegression
from sklearn.metrics import log_loss, roc_auc_score
from sklearn.preprocessing import StandardScaler

SEED = 13122026
FEATURES = ["long", "ny", "oip", "stop_pts", "minute", "nth_today", "prev_today_sign", "ret30_dir", "atr14", "delta30_dir"]


def utc(s):
    return datetime.fromisoformat(s.replace("Z", "+00:00"))


def load_bars(data: Path, session: str, day: str, cache={}):
    k = (session, day)
    if k not in cache:
        f = data / "footprint1m" / f"{session}_{day}.json.gz"
        cache[k] = json.load(gzip.open(f))["minutes"] if f.exists() else None
    return cache[k]


def features(rows, data: Path):
    out = []
    by_day = {}
    for r in sorted(rows, key=lambda r: r["entry_utc"]):
        m = load_bars(data, r["session"], r["day"])
        if m is None:
            continue
        t0 = utc(r["entry_utc"])
        idx = next((i for i, x in enumerate(m) if utc(x["t"]) == t0), None)
        if idx is None or idx < 31:
            continue
        pre = m[:idx]                      # nur Kerzen VOR der Einstiegskerze
        c = np.array([x["c"] for x in pre]); h = np.array([x["h"] for x in pre]); l = np.array([x["l"] for x in pre])
        d = np.array([x["ask"] - x["bid"] for x in pre], float)
        sgn = 1 if r["side"] == "long" else -1
        tr = np.maximum(h[-14:] - l[-14:], np.maximum(abs(h[-14:] - c[-15:-1]), abs(l[-14:] - c[-15:-1])))
        today = by_day.setdefault(r["day"], [])
        prev = [p for p in today if utc(p["exit_utc"]) <= t0]
        f = {"long": float(sgn > 0), "ny": float(r["session"] == "NewYork"), "oip": float(r["kind"] != "V1"),
             "stop_pts": abs(float(r["entry"]) - float(r["stop"])), "minute": float(idx), "nth_today": float(len(today)),
             "prev_today_sign": float(np.sign(sum(float(p["net_usd_1c"]) for p in prev))) if prev else 0.0,
             "ret30_dir": sgn * (c[-1] - c[-31]), "atr14": float(tr.mean()), "delta30_dir": sgn * float(d[-30:].sum())}
        today.append(r)
        out.append({"day": r["day"], "entry": t0, "exit": utc(r["exit_utc"]), "net": float(r["net_usd_1c"]),
                    "y": int(float(r["net_usd_1c"]) > 0), "x": [f[k] for k in FEATURES]})
    return out


def models():
    return {
        "logit_l2": lambda C: LogisticRegression(C=C, max_iter=2000),
        "elastic_net": lambda C: LogisticRegression(C=C, penalty="elasticnet", l1_ratio=0.5, solver="saga", max_iter=5000),
        "gboost": lambda C: GradientBoostingClassifier(n_estimators=int(50 * C), max_depth=2, learning_rate=0.05, subsample=0.8, random_state=SEED),
        "forest": lambda C: RandomForestClassifier(n_estimators=300, max_depth=int(C), min_samples_leaf=10, random_state=SEED),
    }


GRID = {"logit_l2": [0.01, 0.1, 1.0, 10.0], "elastic_net": [0.01, 0.1, 1.0, 10.0], "gboost": [1, 2, 4], "forest": [2, 3, 4]}


def fit_select(name, make, Xtr, ytr):
    n = len(ytr); cut = int(n * 0.7)
    best, bestC = np.inf, GRID[name][0]
    for C in GRID[name]:
        if len(set(ytr[:cut])) < 2 or len(set(ytr[cut:])) < 2:
            break
        sc = StandardScaler().fit(Xtr[:cut])
        m = make(C).fit(sc.transform(Xtr[:cut]), ytr[:cut])
        ll = log_loss(ytr[cut:], m.predict_proba(sc.transform(Xtr[cut:]))[:, 1], labels=[0, 1])
        if ll < best:
            best, bestC = ll, C
    sc = StandardScaler().fit(Xtr)
    return sc, make(bestC).fit(sc.transform(Xtr), ytr), bestC


def main(argv):
    dec, data, out = Path(argv[1]), Path(argv[2]), Path(argv[3]); out.mkdir(parents=True, exist_ok=True)
    rows = [r for r in csv.DictReader(open(dec, encoding="utf-8")) if r["variant"] == "P0" and r["slip"] == "1" and r["decision"] == "taken"]
    obs = features(rows, data)
    days = sorted({o["day"] for o in obs})
    months = sorted({o["day"][:7] for o in obs})
    res = {"id": "ALPHA3-ML-01", "trades": len(obs), "trade_days": len(days), "months": months, "features": FEATURES,
           "base_win_rate": float(np.mean([o["y"] for o in obs])),
           "data_need": {}, "models": {}}
    n_min = min(sum(o["y"] for o in obs), len(obs) - sum(o["y"] for o in obs))
    res["data_need"] = {"minority_class": n_min, "features": len(FEATURES), "events_per_feature": n_min / len(FEATURES),
                        "rule": ">= 10-20 Ereignisse der kleineren Klasse je Merkmal; unabhaengige Einheiten = Handelstage",
                        "auc_se_at_n_test": None}
    test_months = [m for m in months if m >= "2026-04"]
    for name, make in models().items():
        preds = []
        for m in test_months:
            start = datetime.fromisoformat(m + "-01T00:00:00+00:00")
            emb = start - timedelta(days=1)
            tr = [o for o in obs if o["exit"] < emb]
            te = [o for o in obs if o["day"][:7] == m]
            if len(tr) < 30 or not te or len({o["y"] for o in tr}) < 2:
                continue
            Xtr = np.array([o["x"] for o in tr]); ytr = np.array([o["y"] for o in tr])
            sc, mdl, C = fit_select(name, make, Xtr, ytr)
            p = mdl.predict_proba(sc.transform(np.array([o["x"] for o in te])))[:, 1]
            for o, pi in zip(te, p):
                preds.append({"day": o["day"], "month": m, "p": float(pi), "y": o["y"], "net": o["net"], "C": C})
        y = np.array([x["y"] for x in preds]); p = np.array([x["p"] for x in preds]); net = np.array([x["net"] for x in preds])
        take = p >= 0.5
        rng = np.random.default_rng(SEED)
        dd = sorted({x["day"] for x in preds}); di = {d: i for i, d in enumerate(dd)}
        per = np.zeros((len(dd), 2))
        for x, t in zip(preds, take):
            per[di[x["day"]], 0] += x["net"] * t; per[di[x["day"]], 1] += x["net"]
        diffs = []
        for _ in range(10_000):
            w = np.bincount(rng.integers(0, len(dd), len(dd)), minlength=len(dd))
            diffs.append(w @ (per[:, 0] - per[:, 1]))
        diffs = np.array(diffs)
        res["models"][name] = {
            "test_trades": int(len(preds)), "auc": float(roc_auc_score(y, p)) if len(set(y)) == 2 else None,
            "log_loss": float(log_loss(y, p, labels=[0, 1])), "log_loss_base_rate": float(log_loss(y, np.full_like(p, y.mean()), labels=[0, 1])),
            "taken": int(take.sum()), "net_filtered_usd_1c": float(net[take].sum()), "net_unfiltered_usd_1c": float(net.sum()),
            "diff_usd_1c": float(net[take].sum() - net.sum()), "diff_ci95": [float(np.quantile(diffs, 0.025)), float(np.quantile(diffs, 0.975))],
            "p_filter_better": float(np.mean(diffs - diffs.mean() >= net[take].sum() - net.sum())),
        }
    n_test = res["models"]["logit_l2"]["test_trades"]
    n1 = round(n_test * res["base_win_rate"]); n0 = n_test - n1
    res["data_need"]["auc_se_at_n_test"] = float(np.sqrt((n1 + n0 + 1) / (12 * n1 * n0))) if n1 and n0 else None  # Hanley-McNeil bei AUC 0,5
    (out / "ml.json").write_text(json.dumps(res, indent=2), encoding="utf-8")
    sys.stdout.reconfigure(encoding="utf-8")
    print(json.dumps({k: res[k] for k in ("trades", "trade_days", "base_win_rate", "data_need")}, indent=1))
    for k, v in res["models"].items():
        print(k, v)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
