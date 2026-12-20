"""ALPHA3-MECH-01 - Test der fuenf vorab registrierten Mechanismen K1-K5.

Protokoll: docs/alpha/ALPHA3_LITERATURE.md, Abschnitt "Top-5" (SHA256 fbc27f6e..., eingefroren
13.12.2026 14:55 UTC, vor dem ersten Lauf). Keine Nachbarschwellen, keine weiteren Horizonte.

Daten: footprint1m/<Session>_<Tag>.json.gz (1m OHLCV + Bid/Ask je Preis), days.json (used, coverage).
Nur Sessions mit used = true, clean und minutes == minutesExpected.

Aufruf: python -I alpha3_mech.py <data_v1_dir> <out_dir>
"""
from __future__ import annotations

import gzip
import json
import math
import sys
from collections import defaultdict
from pathlib import Path

import numpy as np

SEED = 13122026
B = 10_000
COST, COST_STRESS = 1.0, 1.5
DEV_END = "2026-09-01"
BURN = 20
TICK = 0.25


# ---------------------------------------------------------------- Daten
def load(data: Path):
    days = json.loads((data / "candles" / "days.json").read_text(encoding="utf-8"))["days"]
    out = []
    for d in days:
        if not d.get("used") or not d.get("clean") or d.get("minutes") != d.get("minutesExpected"):
            continue
        f = data / "footprint1m" / f"{d['session']}_{d['day']}.json.gz"
        if not f.exists():
            continue
        m = json.load(gzip.open(f))["minutes"]
        if len(m) != d["minutesExpected"]:
            continue
        out.append({
            "session": d["session"], "day": d["day"],
            "o": np.array([x["o"] for x in m], float), "h": np.array([x["h"] for x in m], float),
            "l": np.array([x["l"] for x in m], float), "c": np.array([x["c"] for x in m], float),
            "v": np.array([x["v"] for x in m], float), "ask": np.array([x["ask"] for x in m], float),
            "bid": np.array([x["bid"] for x in m], float), "lv": [x["lv"] for x in m],
        })
    out.sort(key=lambda s: (s["day"], s["session"]))
    return out


def prior_quantiles(hist: list[float], qs):
    if not hist:
        return None
    return np.quantile(np.array(hist), qs)


# ---------------------------------------------------------------- Inferenz (Day-Block-Bootstrap)
class DayBoot:
    def __init__(self, days: list[str]):
        self.days = sorted(set(days))
        self.idx = {d: i for i, d in enumerate(self.days)}
        rng = np.random.default_rng(SEED)
        n = len(self.days)
        self.w = np.zeros((B, n))
        draws = rng.integers(0, n, size=(B, n))
        for b in range(B):
            self.w[b] = np.bincount(draws[b], minlength=n)


def ols_boot(rows, boot: DayBoot, k_target: int):
    """rows: (day, x-vector, y). Gibt (beta, se_boot, t, beta_boot) fuer Koeffizient k_target."""
    p = len(rows[0][1])
    n = len(boot.days)
    XX = np.zeros((n, p, p)); Xy = np.zeros((n, p))
    for d, x, y in rows:
        x = np.asarray(x, float); i = boot.idx[d]
        XX[i] += np.outer(x, x); Xy[i] += x * y
    beta = np.linalg.lstsq(XX.sum(0), Xy.sum(0), rcond=None)[0]
    bb = np.empty(B)
    for b in range(B):
        w = boot.w[b]
        A = np.tensordot(w, XX, 1); v = w @ Xy
        try:
            bb[b] = np.linalg.solve(A, v)[k_target]
        except np.linalg.LinAlgError:
            bb[b] = np.nan
    bb = bb[~np.isnan(bb)]
    se = bb.std(ddof=1)
    return beta, se, beta[k_target] / se if se > 0 else 0.0, bb


def p_one_sided(est, boots, direction):
    """Zentrierter Bootstrap, H1: direction*est > 0."""
    c = boots - est
    return float(np.mean(direction * c >= direction * est)) if direction * est > 0 else 1.0


def diff_means_boot(rows, boot: DayBoot):
    """rows: (day, group in {top,bot}, value). S = mean(top) - mean(bot)."""
    n = len(boot.days)
    st = np.zeros((n, 4))  # sum_top, n_top, sum_bot, n_bot
    for d, g, v in rows:
        i = boot.idx[d]
        if g == "top":
            st[i, 0] += v; st[i, 1] += 1
        else:
            st[i, 2] += v; st[i, 3] += 1
    tot = st.sum(0)
    S = tot[0] / tot[1] - tot[2] / tot[3]
    W = boot.w @ st
    ok = (W[:, 1] > 0) & (W[:, 3] > 0)
    sb = W[ok, 0] / W[ok, 1] - W[ok, 2] / W[ok, 3]
    se = sb.std(ddof=1)
    return S, se, S / se if se > 0 else 0.0, sb, int(tot[1]), int(tot[3])


def econ(trades, cost):
    """trades: (day, session, points_gross). Netto je Trade, Summe, groesster Tagesanteil."""
    if not trades:
        return {"n": 0, "net_per_trade": None, "net_total": 0.0, "max_day_share": None}
    net = [(d, s, g - cost) for d, s, g in trades]
    tot = sum(x[2] for x in net)
    byday = defaultdict(float)
    for d, _, x in net:
        byday[d] += x
    share = max(byday.values()) / tot if tot > 0 else None
    return {"n": len(net), "net_per_trade": tot / len(net), "net_total": tot, "max_day_share": share,
            "dev_net_per_trade": _avg([x[2] for x in net if x[0] < DEV_END]),
            "test_net_per_trade": _avg([x[2] for x in net if x[0] >= DEV_END]),
            "london_net_per_trade": _avg([x[2] for x in net if x[1] == "London"]),
            "ny_net_per_trade": _avg([x[2] for x in net if x[1] == "NewYork"])}


def _avg(xs):
    return sum(xs) / len(xs) if xs else None


def split_sign(est_fn, rows_dev, rows_test):
    return est_fn(rows_dev), est_fn(rows_test)


# ---------------------------------------------------------------- K1
def k1(sessions):
    hist_blocks = defaultdict(lambda: defaultdict(list))   # session -> k -> [V]
    hist_rv, hist_absr = defaultdict(list), defaultdict(list)
    count = defaultdict(int)
    reg, ev_top, ev_bot, ev_all = [], [], [], []
    for s in sessions:
        S, nb = s["session"], len(s["c"]) // 15
        blocks = []
        for k in range(nb):
            a, b = 15 * k, 15 * k + 15
            r = math.log(s["c"][b - 1] / s["o"][a]); V = s["v"][a:b].sum()
            med = np.median(hist_blocks[S][k][-20:]) if len(hist_blocks[S][k]) >= 20 else None
            blocks.append((r, V, math.log(V / med) if med and V > 0 else None, a, b))
        evaluate = count[S] >= BURN
        q = prior_quantiles(hist_rv[S], [1 / 3, 2 / 3]); mabs = np.median(hist_absr[S]) if hist_absr[S] else None
        today_rv, today_abs = [], []
        for k in range(1, nb - 1):      # Entscheidung am Schluss von Block k (k >= 2 in 1-basierter Zaehlung)
            r, V, RV, a, b = blocks[k]
            rn, _, _, an, bn = blocks[k + 1]
            if RV is None:
                continue
            today_rv.append(RV); today_abs.append(abs(r))
            if not evaluate or q is None:
                continue
            reg.append((s["day"], [1.0 if S == "London" else 0.0, 1.0 if S == "NewYork" else 0.0, r, r * RV], rn, S))
            pts = -np.sign(r) * (s["c"][bn - 1] - s["o"][an])
            if r == 0:
                continue
            ev_all.append((s["day"], S, pts))
            if abs(r) >= mabs:
                if RV >= q[1]:
                    ev_top.append((s["day"], S, pts))
                elif RV <= q[0]:
                    ev_bot.append((s["day"], S, pts))
        for k in range(nb):
            hist_blocks[S][k].append(blocks[k][1])
        hist_rv[S].extend(today_rv); hist_absr[S].extend(today_abs)
        count[S] += 1
    return reg, ev_top, ev_bot, ev_all


# ---------------------------------------------------------------- K2
def ols2(x1, x2, y):
    X = np.column_stack([np.ones_like(x1), x1, x2])
    return np.linalg.lstsq(X, y, rcond=None)[0]


def k2(sessions):
    hist_A = defaultdict(list); count = defaultdict(int)
    rows, trades, grid_total, grid_def = [], [], 0, 0
    for s in sessions:
        S = s["session"]; c, o, v = s["c"], s["o"], s["v"]
        D = (s["ask"] - s["bid"]) / 1000.0
        q = prior_quantiles(hist_A[S], [1 / 3, 2 / 3]); evaluate = count[S] >= BURN
        today = []
        for t in range(30, len(c) - 15, 15):
            grid_total += 1 if evaluate else 0
            i = np.arange(t - 29, t + 1)
            dP = c[i] - c[i - 1]; Di = D[i]
            Dp, Dm = np.maximum(Di, 0), np.minimum(Di, 0)
            if (Di > 0).sum() < 8 or (Di < 0).sum() < 8:
                continue
            _, lp, lm = ols2(Dp, Dm, dP)
            if abs(lp) + abs(lm) == 0:
                continue
            A = (lp - lm) / (abs(lp) + abs(lm))
            lam = np.linalg.lstsq(np.column_stack([np.ones_like(Di), Di]), dP, rcond=None)[0][1]
            cvd = Di.sum() * 1000.0 / max(v[i].sum(), 1.0)
            ret30 = c[t] - c[t - 30]
            R = c[t + 15] - o[t + 1]
            today.append(A)
            if not evaluate or q is None:
                continue
            grid_def += 1
            rows.append({"day": s["day"], "session": S, "A": A, "lam": lam, "cvd": cvd, "ret30": ret30, "R": R,
                         "grp": "top" if A >= q[1] else "bot" if A <= q[0] else "mid"})
        hist_A[S].extend(today); count[S] += 1
    for r in rows:
        if r["grp"] == "top":
            trades.append((r["day"], r["session"], r["R"]))
        elif r["grp"] == "bot":
            trades.append((r["day"], r["session"], -r["R"]))
    return rows, trades, grid_total, grid_def


# ---------------------------------------------------------------- K3
def k3(sessions):
    hist_ER = defaultdict(list); count = defaultdict(int)
    rows, trades, follow, fade = [], [], [], []
    for s in sessions:
        S = s["session"]; c, o = s["c"], s["o"]
        q = prior_quantiles(hist_ER[S], [1 / 3, 2 / 3]); evaluate = count[S] >= BURN
        today = []
        for t in range(30, len(c) - 15, 15):
            path = np.abs(np.diff(c[t - 30:t + 1])).sum()
            if path == 0:
                continue
            ER = abs(c[t] - c[t - 30]) / path
            st = math.log(c[t] / c[t - 15]); R = math.log(c[t + 15] / o[t + 1]); pts = c[t + 15] - o[t + 1]
            today.append(ER)
            if not evaluate or q is None:
                continue
            reg = "H" if ER >= q[1] else "L" if ER <= q[0] else "M"
            rows.append((s["day"], [1.0 if S == "London" else 0.0, 1.0 if S == "NewYork" else 0.0,
                                    st * (reg == "L"), st * (reg == "M"), st * (reg == "H")], R, S))
            if st != 0:
                follow.append((s["day"], S, np.sign(st) * pts)); fade.append((s["day"], S, -np.sign(st) * pts))
                if reg == "H":
                    trades.append((s["day"], S, np.sign(st) * pts, "H"))
                elif reg == "L":
                    trades.append((s["day"], S, -np.sign(st) * pts, "L"))
        hist_ER[S].extend(today); count[S] += 1
    return rows, trades, follow, fade


# ---------------------------------------------------------------- K4
def atr14(h, l, c, t):
    if t < 14:
        return None
    tr = [max(h[i] - l[i], abs(h[i] - c[i - 1]), abs(l[i] - c[i - 1])) for i in range(t - 13, t + 1)]
    return sum(tr) / 14


def k4(sessions):
    hist_d = defaultdict(list); count = defaultdict(int)
    events = []
    for s in sessions:
        S = s["session"]; h, l, c, o, lvs = s["h"], s["l"], s["c"], s["o"], s["lv"]
        n = len(c); evaluate = count[S] >= BURN
        qd = prior_quantiles(hist_d[S], [0.2, 0.4, 0.6, 0.8]); today = []
        for side in ("high", "low"):
            ext_px, ext_j = None, None
            emitted = set()
            for t in range(n):
                px = h[t] if side == "high" else l[t]
                if ext_px is None or (px > ext_px if side == "high" else px < ext_px):
                    ext_px, ext_j = px, t
                j = ext_j
                if t - j == 15 and j not in emitted:
                    emitted.add(j)
                    t0 = t
                    if t0 + 60 >= n:
                        continue
                    lv = lvs[j]
                    vols = [x[1] + x[2] for x in lv]
                    vmed = float(np.median(vols)) if vols else 0.0
                    at = [x for x in lv if abs(x[0] - ext_px) < 1e-9]
                    if not at:
                        continue
                    bid_v, ask_v = at[0][1], at[0][2]; VH = bid_v + ask_v
                    agg = ask_v if side == "high" else bid_v
                    if agg >= 1 and VH >= 0.5 * vmed:
                        cls = "unfinished"
                    elif agg == 0 or VH <= 0.1 * vmed:
                        cls = "finished"
                    else:
                        continue
                    a = atr14(h, l, c, t0)
                    if not a:
                        continue
                    d = ((ext_px - c[t0]) if side == "high" else (c[t0] - ext_px)) / a
                    fut = h[t0 + 1:t0 + 61] if side == "high" else l[t0 + 1:t0 + 61]
                    rev = bool((fut >= ext_px).any()) if side == "high" else bool((fut <= ext_px).any())
                    today.append(d)
                    if not evaluate or qd is None:
                        continue
                    stratum = int(np.searchsorted(qd, d, side="right"))
                    events.append({"day": s["day"], "session": S, "side": side, "cls": cls, "stratum": stratum, "rev": rev, "d": d})
        hist_d[S].extend(today); count[S] += 1
    return events


def strat_diff(events, boot: DayBoot):
    n = len(boot.days)
    st = np.zeros((n, 5, 4))  # day, stratum, [rev_u, n_u, rev_f, n_f]
    for e in events:
        i = boot.idx[e["day"]]; k = e["stratum"]
        if e["cls"] == "unfinished":
            st[i, k, 0] += e["rev"]; st[i, k, 1] += 1
        else:
            st[i, k, 2] += e["rev"]; st[i, k, 3] += 1

    def stat(T):
        num = den = 0.0
        for k in range(5):
            ru, nu, rf, nf = T[k]
            if nu > 0 and nf > 0:
                w = nu * nf / (nu + nf)
                num += w * (ru / nu - rf / nf); den += w
        return num / den if den > 0 else np.nan

    est = stat(st.sum(0))
    bb = np.array([stat(np.tensordot(boot.w[b], st, 1)) for b in range(B)])
    bb = bb[~np.isnan(bb)]
    se = bb.std(ddof=1)
    return est, se, est / se if se > 0 else 0.0, bb


# ---------------------------------------------------------------- K5
def k5(sessions):
    hist_SJ = defaultdict(list); count = defaultdict(int)
    rows, trades, cmp_trades, sj_r = [], [], [], []
    hist_r30 = defaultdict(list)
    for s in sessions:
        S = s["session"]; c, o = s["c"], s["o"]
        q = prior_quantiles(hist_SJ[S], [1 / 3, 2 / 3]); qr = prior_quantiles(hist_r30[S], [1 / 3, 2 / 3])
        evaluate = count[S] >= BURN; today, today_r = [], []
        for t in range(30, len(c) - 30, 30):
            r = np.log(c[t - 29:t + 1] / c[t - 30:t])
            rsp, rsm = float((r[r > 0] ** 2).sum()), float((r[r < 0] ** 2).sum())
            if rsp + rsm == 0:
                continue
            SJ = (rsp - rsm) / (rsp + rsm); ret30 = math.log(c[t] / c[t - 30]); rv30 = rsp + rsm
            R = math.log(c[t + 30] / o[t + 1]); pts = c[t + 30] - o[t + 1]
            today.append(SJ); today_r.append(ret30)
            if not evaluate or q is None:
                continue
            rows.append((s["day"], [1.0 if S == "London" else 0.0, 1.0 if S == "NewYork" else 0.0, SJ, ret30, rv30], R, S))
            sj_r.append((SJ, ret30))
            if SJ >= q[1]:
                trades.append((s["day"], S, -pts))
            elif SJ <= q[0]:
                trades.append((s["day"], S, pts))
            if ret30 >= qr[1]:
                cmp_trades.append((s["day"], S, -pts))
            elif ret30 <= qr[0]:
                cmp_trades.append((s["day"], S, pts))
        hist_SJ[S].extend(today); hist_r30[S].extend(today_r); count[S] += 1
    return rows, trades, cmp_trades, sj_r


# ---------------------------------------------------------------- Auswertung
def coef_split(rows, k):
    dev = [r for r in rows if r[0] < DEV_END]; test = [r for r in rows if r[0] >= DEV_END]
    def b(rs):
        X = np.array([r[1] for r in rs]); y = np.array([r[2] for r in rs])
        return float(np.linalg.lstsq(X, y, rcond=None)[0][k])
    return b(dev), b(test)


def holm(ps):
    order = sorted(range(len(ps)), key=lambda i: ps[i]); m = len(ps); adj = [0.0] * m; run = 0.0
    for r, i in enumerate(order):
        run = max(run, min(1.0, (m - r) * ps[i])); adj[i] = run
    return adj


def bh(ps):
    order = sorted(range(len(ps)), key=lambda i: ps[i], reverse=True); m = len(ps); adj = [0.0] * m; run = 1.0
    for r, i in enumerate(order):
        rank = m - r; run = min(run, ps[i] * m / rank); adj[i] = run
    return adj


def main(argv):
    data, out = Path(argv[1]), Path(argv[2]); out.mkdir(parents=True, exist_ok=True)
    sessions = load(data)
    boot = DayBoot([s["day"] for s in sessions])
    res = {"id": "ALPHA3-MECH-01", "protocol_sha256": "fbc27f6e09f53141221714b06a755b404917e3989e3f24995a877ea9293b2a2f",
           "sessions": len(sessions), "days": len(boot.days), "first": sessions[0]["day"], "last": sessions[-1]["day"],
           "bootstrap": {"type": "day-block", "B": B, "seed": SEED}, "cost_pts": COST, "cost_stress_pts": COST_STRESS, "tests": {}}
    T = res["tests"]

    # K1
    reg, top, bot, allf = k1(sessions)
    beta, se, t, bb = ols_boot([(r[0], r[1], r[2]) for r in reg], boot, 3)
    cd, ct = coef_split([(r[0], r[1], r[2]) for r in reg], 3)
    T["K1"] = {"stat": "c (r_k*RV_k)", "est": float(beta[3]), "se": float(se), "t": float(t), "p": p_one_sided(beta[3], bb, -1),
               "direction": "<0", "dev": cd, "test": ct, "n_reg": len(reg), "n_top": len(top),
               "econ_top": econ(top, COST), "econ_top_stress": econ(top, COST_STRESS), "econ_bottom": econ(bot, COST), "econ_unconditional": econ(allf, COST),
               "abort_checks": {"sign_dev_test": cd < 0 and ct < 0, "t_le_-3": t <= -3, "net_top_gt0": econ(top, COST)["net_total"] > 0, "n_top_ge150": len(top) >= 150}}

    # K2
    rows, trades, gt, gd = k2(sessions)
    S, se, t, sb, nt, nb_ = diff_means_boot([(r["day"], r["grp"], r["R"]) for r in rows if r["grp"] != "mid"], boot)
    dev = [r for r in rows if r["day"] < DEV_END and r["grp"] != "mid"]; tst = [r for r in rows if r["day"] >= DEV_END and r["grp"] != "mid"]
    def Sof(rs):
        a = [r["R"] for r in rs if r["grp"] == "top"]; b = [r["R"] for r in rs if r["grp"] == "bot"]
        return (sum(a) / len(a) - sum(b) / len(b)) if a and b else None
    regrows = [(r["day"], [1.0 if r["session"] == "London" else 0.0, 1.0 if r["session"] == "NewYork" else 0.0, r["A"], r["lam"], r["cvd"], r["ret30"]], r["R"]) for r in rows]
    b1, se1, t1, bb1 = ols_boot(regrows, boot, 2)
    T["K2"] = {"stat": "S = mean(R|A top) - mean(R|A bottom), Punkte", "est": float(S), "se": float(se), "t": float(t), "p": p_one_sided(S, sb, 1),
               "direction": ">0", "dev": Sof(dev), "test": Sof(tst), "n_top": nt, "n_bottom": nb_, "grid_defined_share": gd / gt if gt else None,
               "beta1_A": float(b1[2]), "beta1_t": float(t1), "beta1_p": p_one_sided(b1[2], bb1, 1),
               "econ": econ(trades, COST), "econ_stress": econ(trades, COST_STRESS)}
    T["K2"]["abort_checks"] = {"sign_dev_test": (T["K2"]["dev"] or 0) > 0 and (T["K2"]["test"] or 0) > 0, "t_ge_3": t >= 3,
                               "beta1_sig": T["K2"]["beta1_p"] < 0.05, "net_gt0": T["K2"]["econ"]["net_total"] > 0,
                               "defined_ge60pct": (T["K2"]["grid_defined_share"] or 0) >= 0.6}

    # K3
    rows3, tr3, fol, fad = k3(sessions)
    # Delta beta = beta_H - beta_L: Reparametrisierung x_L' = sL + sH? -> direkt: Koeffizient von sH minus sL ueber Kontrast
    # Kontrast als eigener Regressor: y = a + bL*(sL+sH) + bM*sM + d*sH  => d = beta_H - beta_L
    rr = [(d, [x[0], x[1], x[2] + x[4], x[3], x[4]], y) for d, x, y, _ in rows3]
    b3, se3, t3, bb3 = ols_boot(rr, boot, 4)
    d3, t3s = coef_split(rr, 4)
    armH = [x for x in tr3 if x[3] == "H"]; armL = [x for x in tr3 if x[3] == "L"]
    def arm_neg_both(arm):
        e = econ([(a, b, c) for a, b, c, _ in arm], COST)
        return (e["london_net_per_trade"] or 0) < 0 and (e["ny_net_per_trade"] or 0) < 0
    T["K3"] = {"stat": "Delta beta = beta_H - beta_L", "est": float(b3[4]), "se": float(se3), "t": float(t3), "p": p_one_sided(b3[4], bb3, 1),
               "direction": ">0", "dev": d3, "test": t3s, "n": len(rows3),
               "econ": econ([(a, b, c) for a, b, c, _ in tr3], COST), "econ_stress": econ([(a, b, c) for a, b, c, _ in tr3], COST_STRESS),
               "econ_arm_high": econ([(a, b, c) for a, b, c, _ in armH], COST), "econ_arm_low": econ([(a, b, c) for a, b, c, _ in armL], COST),
               "econ_follow": econ(fol, COST), "econ_fade": econ(fad, COST)}
    T["K3"]["abort_checks"] = {"sign_dev_test": d3 > 0 and t3s > 0, "t_ge_3": t3 >= 3, "net_gt0": T["K3"]["econ"]["net_total"] > 0,
                               "no_arm_negative_both_sessions": not arm_neg_both(armH) and not arm_neg_both(armL)}

    # K4
    ev = k4(sessions)
    est4, se4, t4, bb4 = strat_diff(ev, boot)
    def rate(cls, es):
        x = [e["rev"] for e in es if e["cls"] == cls]; return sum(x) / len(x) if x else None
    evd = [e for e in ev if e["day"] < DEV_END]; evt = [e for e in ev if e["day"] >= DEV_END]
    nu = sum(1 for e in ev if e["cls"] == "unfinished"); nf = sum(1 for e in ev if e["cls"] == "finished")
    T["K4"] = {"stat": "geschichtete Revisit-Differenz unfertig - fertig (Anteil)", "est": float(est4), "se": float(se4), "t": float(t4),
               "p": p_one_sided(est4, bb4, 1), "direction": ">0 und >= 0,10", "dev": sd_fast(evd), "test": sd_fast(evt),
               "n_unfinished": nu, "n_finished": nf, "rate_unfinished": rate("unfinished", ev), "rate_finished": rate("finished", ev),
               "econ": "nur bei bestandenem Primaertest gerechnet"}
    T["K4"]["abort_checks"] = {"diff_ge_10pp": est4 >= 0.10, "dev_test_ge_10pp": (T["K4"]["dev"] or 0) >= 0.10 and (T["K4"]["test"] or 0) >= 0.10,
                               "finished_rate_le_85pct": (T["K4"]["rate_finished"] or 1) <= 0.85, "n_ge_100_each": nu >= 100 and nf >= 100}

    # K5
    rows5, tr5, cmp5, sjr = k5(sessions)
    b5, se5, t5, bb5 = ols_boot([(d, x, y) for d, x, y, _ in rows5], boot, 2)
    d5, t5s = coef_split([(d, x, y) for d, x, y, _ in rows5], 2)
    corr = float(np.corrcoef(np.array(sjr).T)[0, 1])
    T["K5"] = {"stat": "gamma (SJ)", "est": float(b5[2]), "se": float(se5), "t": float(t5), "p": p_one_sided(b5[2], bb5, -1),
               "direction": "<0", "dev": d5, "test": t5s, "n": len(rows5), "corr_SJ_ret30": corr,
               "econ": econ(tr5, COST), "econ_stress": econ(tr5, COST_STRESS), "econ_compare_ret30": econ(cmp5, COST)}
    T["K5"]["abort_checks"] = {"sign_dev_test": d5 < 0 and t5s < 0, "t_le_-3": t5 <= -3, "net_gt0": T["K5"]["econ"]["net_total"] > 0,
                               "corr_le_0.8": abs(corr) <= 0.8}

    keys = ["K1", "K2", "K3", "K4", "K5"]
    ph = holm([T[k]["p"] for k in keys]); pb = bh([T[k]["p"] for k in keys])
    for k, a, b2 in zip(keys, ph, pb):
        T[k]["p_holm"] = a; T[k]["p_bh"] = b2
        ok = a < 0.05 and all(T[k]["abort_checks"].values())
        if k in ("K1", "K2", "K3", "K5"):
            e = T[k]["econ_top"] if k == "K1" else T[k]["econ"]
            es = T[k]["econ_top_stress"] if k == "K1" else T[k]["econ_stress"]
            ok = ok and es["net_total"] >= 0 and (e["max_day_share"] is not None and e["max_day_share"] <= 0.2)
        T[k]["verdict"] = "Hypothese fuer Vorwaertsdaten" if ok else "verworfen"
    (out / "mech.json").write_text(json.dumps(res, indent=2, ensure_ascii=False, default=float), encoding="utf-8")
    sys.stdout.reconfigure(encoding="utf-8")
    for k in keys:
        x = T[k]
        print(k, f"est={x['est']:.5g} t={x['t']:.2f} p={x['p']:.4f} holm={x['p_holm']:.4f} dev={x['dev']} test={x['test']}", x["abort_checks"], "->", x["verdict"])
    return 0


def sd_fast(es):
    if not es:
        return None
    st = np.zeros((5, 4))
    for e in es:
        k = e["stratum"]
        if e["cls"] == "unfinished":
            st[k, 0] += e["rev"]; st[k, 1] += 1
        else:
            st[k, 2] += e["rev"]; st[k, 3] += 1
    num = den = 0.0
    for k in range(5):
        ru, nu, rf, nf = st[k]
        if nu > 0 and nf > 0:
            w = nu * nf / (nu + nf); num += w * (ru / nu - rf / nf); den += w
    return num / den if den else None


if __name__ == "__main__":
    sys.exit(main(sys.argv))
