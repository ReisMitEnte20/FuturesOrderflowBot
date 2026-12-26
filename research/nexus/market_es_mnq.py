"""NEXUS M1 - Marktbeschreibung ES vs. MNQ (MKT-V1.0). Protokoll: docs/nexus/MARKT_ES_MNQ_PROTOKOLL.md (eingefroren).

  python market_es_mnq.py run    --chunk K --chunks N [--out DIR]   je Tag beide Tagesdateien -> Tagessummen (fortsetzbar)
  python market_es_mnq.py report [--out DIR] [--log]                 gepoolte Kennzahlen, Tag-Block-Bootstrap, Holm, DEV-A/B

Nur Block DEV (2021-01-01..2024-06-30), Zweck 'descriptive'. Keine Strategie, keine Auswahl eines besten Horizonts.
Kein Bid/Ask, kein Orderbuch: nur Trades mit Aggressorseite. Zeitstempel in ms -> kleinster Horizont 1 s.
"""
from __future__ import annotations

import argparse
import json
import math
import os
import sys
import time
from datetime import date, datetime, timezone
from zoneinfo import ZoneInfo

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
GE = os.path.normpath(os.path.join(HERE, "..", "genesis-engine"))
DE = os.path.normpath(os.path.join(HERE, "..", "data-engine"))
for _p in (GE, DE):
    if _p not in sys.path:
        sys.path.insert(0, _p)

VERSION = "MKT-V1.0"
NS = 1_000_000_000
DEV = ("2021-01-01", "2024-06-30")
DEV_A = ("2021-01-01", "2022-12-31")
DEV_B = ("2023-01-01", "2024-06-30")
OUT = os.environ.get("FOB_NEXUS_MKT_OUT", "A:/FOB-Data/_state/nexus/mkt_v1")
LOCK = os.path.join(HERE, "..", "..", "docs", "nexus", "locks", "MARKT_ES_MNQ.lock.json")
ET = ZoneInfo("America/New_York")
HORIZONS = (1, 5, 15, 30, 60, 300, 900, 1800)                  # Sekunden; nie unter 1 s (ms-Zeitstempel)
BUCKETS = (("ASIA", 1080, 120), ("LONDON", 120, 510), ("PRE", 510, 570), ("OPEN", 570, 630), ("MID", 630, 840),
           ("AFT", 840, 900), ("CLOSE", 900, 960), ("POST", 960, 1020))   # ET-Minuten [von, bis) des Intervallendes
PAIRS = ("c0", "es_mnq1", "mnq_es1", "es_mnq2", "mnq_es2", "des_rmnq1", "dmnq_res1", "des_res1", "dmnq_rmnq1",
         "des_res0", "dmnq_rmnq0", "res_res1", "rmnq_rmnq1")
SIZE_EDGES = (1, 2, 3, 5, 10, 20, 50, 100)                     # untere Kanten der Groessenklassen (Kontrakte je Trade)
ACTIVE_S = 120                                                  # Intervallende gilt als aktiv, wenn beide Maerkte <= 120 s vorher handelten
REGIME_LOOK = 20
REGIME_EDGES = (0.8, 1.25)
BOOT_N = 2000
SEED = 20261226
INSTR = ("MNQ", "ES")


# ----------------------------------------------------------------------------------------------- reine Funktionen
def bucket_of_minutes(m: np.ndarray) -> np.ndarray:
    """ET-Minute des Tages -> Fensterindex (0..7) oder -1 (ausserhalb, 17:00-18:00 ET)."""
    out = np.full(len(m), -1, dtype=np.int64)
    for k, (_, a, b) in enumerate(BUCKETS):
        sel = ((m >= a) | (m < b)) if a > b else ((m >= a) & (m < b))
        out[sel] = k
    return out


def et_minutes(ts_ns: np.ndarray, off_ns: int) -> np.ndarray:
    return (((ts_ns + off_ns) // NS) % 86400) // 60


def suff(x: np.ndarray, y: np.ndarray, ok: np.ndarray, b: np.ndarray) -> np.ndarray:
    """Hinreichende Statistiken je Fenster: (n, sx, sy, sxx, syy, sxy) -> Form (len(BUCKETS), 6)."""
    m = ok & (b >= 0) & np.isfinite(x) & np.isfinite(y)
    bb = b[m]; xx = x[m]; yy = y[m]; nb = len(BUCKETS)
    return np.stack([np.bincount(bb, minlength=nb).astype(np.float64),
                     np.bincount(bb, weights=xx, minlength=nb), np.bincount(bb, weights=yy, minlength=nb),
                     np.bincount(bb, weights=xx * xx, minlength=nb), np.bincount(bb, weights=yy * yy, minlength=nb),
                     np.bincount(bb, weights=xx * yy, minlength=nb)], axis=1)


def corr_from(s: np.ndarray) -> np.ndarray:
    """Korrelation aus (..., 6)-Summen; NaN bei n < 3 oder Varianz 0."""
    n, sx, sy, sxx, syy, sxy = (s[..., k] for k in range(6))
    vx = n * sxx - sx * sx; vy = n * syy - sy * sy
    with np.errstate(invalid="ignore", divide="ignore"):
        r = (n * sxy - sx * sy) / np.sqrt(vx * vy)
    return np.where((n >= 3) & (vx > 0) & (vy > 0), r, np.nan)


def horizon_series(lp: np.ndarray, sv: np.ndarray, act: np.ndarray, h: int):
    """1-s-Raster -> Intervalle der Laenge h: Endindex, Log-Rendite, Delta-Summe, gueltig (beide Enden aktiv, Preise da)."""
    n = len(lp)
    ends = np.arange(h - 1, n, h)
    if len(ends) < 2:
        return ends[:0], np.zeros(0), np.zeros(0), np.zeros(0, bool)
    c = np.concatenate(([0.0], np.cumsum(sv, dtype=np.float64)))
    d = c[ends + 1] - c[ends + 1 - h]
    with np.errstate(invalid="ignore", divide="ignore"):
        lg = np.log(lp[ends])
    r = np.full(len(ends), np.nan); r[1:] = np.diff(lg)
    ok = np.zeros(len(ends), bool); ok[1:] = act[ends[1:]] & act[ends[:-1]] & np.isfinite(r[1:])
    return ends, r, d, ok


def standardize(d: np.ndarray, ok: np.ndarray) -> np.ndarray:
    m = ok & np.isfinite(d)
    rms = math.sqrt(float(np.mean(d[m] ** 2))) if m.any() else 0.0
    return d / rms if rms > 0 else np.full(len(d), np.nan)


def lead_lag_pairs(rE, rM, dE, dM, okE, okM):
    """Alle Paare (x_t, y_{t+lag}) eines Horizonts; Rueckgabe {name: (x, y, ok)} auf dem Raster der x-Intervalle."""
    ok = okE & okM
    def sh(a, k, fill=np.nan):
        if k == 0:
            return a
        out = np.full(len(a), fill, dtype=a.dtype if a.dtype != bool else bool)
        out[:-k] = a[k:]
        return out
    ok1 = ok & sh(ok, 1, False); ok2 = ok & sh(ok, 2, False)
    return {"c0": (rE, rM, ok), "es_mnq1": (rE, sh(rM, 1), ok1), "mnq_es1": (rM, sh(rE, 1), ok1),
            "es_mnq2": (rE, sh(rM, 2), ok2), "mnq_es2": (rM, sh(rE, 2), ok2),
            "des_rmnq1": (dE, sh(rM, 1), ok1), "dmnq_res1": (dM, sh(rE, 1), ok1),
            "des_res1": (dE, sh(rE, 1), ok1), "dmnq_rmnq1": (dM, sh(rM, 1), ok1),
            "des_res0": (dE, rE, ok), "dmnq_rmnq0": (dM, rM, ok),
            "res_res1": (rE, sh(rE, 1), ok1), "rmnq_rmnq1": (rM, sh(rM, 1), ok1)}


def second_grid(t, p, v, s, g0: int, n_sec: int):
    """1-s-Raster (g0, g0 + n_sec]: letzter Preis, Delta, Volumen, Trades je Sekunde und Zeit seit dem letzten Trade."""
    grid = g0 + NS * np.arange(1, n_sec + 1, dtype=np.int64)
    k = np.searchsorted(t, grid, "right")
    lp = np.full(n_sec, np.nan); okp = k > 0
    lp[okp] = p[k[okp] - 1] * 0.25
    sv = np.where(s > 0, v, np.where(s < 0, -v, 0)).astype(np.int64)
    k0 = int(np.searchsorted(t, g0, "right"))
    csv = np.concatenate(([0], np.cumsum(sv))); cv = np.concatenate(([0], np.cumsum(v)))
    kk = np.concatenate(([k0], k))
    dsv = np.diff(csv[kk]); dv = np.diff(cv[kk]); dn = np.diff(kk)
    since = np.full(n_sec, np.inf); since[okp] = (grid[okp] - t[k[okp] - 1]) / NS
    return grid, lp, dsv.astype(np.float64), dv, dn, since


def day_stats(tm, pm, vm, sm, te, pe, ve, se, s0: int, s1: int, off_ns: int) -> dict:
    """Tagessummen fuer einen Handelstag (MNQ = m, ES = e). Fenster [max(erste Trades), min(letzte Trades)] in s0..s1."""
    g0 = max(s0, int(tm[0]), int(te[0])) // NS * NS
    g1 = min(s1, int(tm[-1]), int(te[-1]))
    n_sec = max(0, (g1 - g0) // NS)
    if n_sec < 3600:
        return {"empty": True}
    gm = second_grid(tm, pm, vm, sm, g0, n_sec); ge = second_grid(te, pe, ve, se, g0, n_sec)
    grid = gm[0]
    act = (gm[5] <= ACTIVE_S) & (ge[5] <= ACTIVE_S)
    bsec = bucket_of_minutes(et_minutes(grid, off_ns))
    ll = np.zeros((len(HORIZONS), len(PAIRS), len(BUCKETS), 6))
    for hi, h in enumerate(HORIZONS):
        endsM, rM, dM, okM = horizon_series(gm[1], gm[2], act, h)
        endsE, rE, dE, okE = horizon_series(ge[1], ge[2], act, h)
        dMs = standardize(dM, okM & okE); dEs = standardize(dE, okM & okE)
        b = bsec[endsM]
        prs = lead_lag_pairs(rE, rM, dEs, dMs, okE, okM)
        for pi, name in enumerate(PAIRS):
            x, y, ok = prs[name]
            ll[hi, pi] = suff(x, y, ok, b)
    desc = np.zeros((2, len(BUCKETS), 10))
    sizeh = np.zeros((2, len(BUCKETS), len(SIZE_EDGES), 2))
    rv_rth = np.zeros(2)
    for ii, (g, (t, p, v, s)) in enumerate(((gm, (tm, pm, vm, sm)), (ge, (te, pe, ve, se)))):
        _, lp, dsv, dv, dn, since = g
        b = bsec
        desc[ii, :, 0] = np.bincount(b[b >= 0], weights=dn[b >= 0], minlength=len(BUCKETS))          # Trades
        desc[ii, :, 1] = np.bincount(b[b >= 0], weights=dv[b >= 0], minlength=len(BUCKETS))          # Volumen
        buy = (dv + dsv) / 2.0
        desc[ii, :, 2] = np.bincount(b[b >= 0], weights=buy[b >= 0], minlength=len(BUCKETS))         # Kaeufer-Volumen
        desc[ii, :, 3] = np.bincount(b[b >= 0], weights=act[b >= 0].astype(float), minlength=len(BUCKETS))  # aktive Sek.
        e1, r1, d1, ok1 = horizon_series(lp, dsv, act, 60)
        b1 = bsec[e1]; m1 = ok1 & (b1 >= 0)
        desc[ii, :, 4] = np.bincount(b1[m1], weights=r1[m1] ** 2, minlength=len(BUCKETS))           # RV 1 min
        desc[ii, :, 5] = np.bincount(b1[m1], weights=np.abs(r1[m1]), minlength=len(BUCKETS))        # Summe |r| 1 min
        desc[ii, :, 6] = np.bincount(b1[m1], weights=np.abs(d1[m1]), minlength=len(BUCKETS))        # Summe |Delta| je Minute
        c = np.concatenate(([0], np.cumsum(dv)))
        vol1 = c[e1 + 1] - c[e1 + 1 - 60]
        desc[ii, :, 7] = np.bincount(b1[m1], weights=vol1[m1], minlength=len(BUCKETS))              # Volumen gueltiger Minuten
        desc[ii, :, 8] = np.bincount(b1[m1], minlength=len(BUCKETS))                                 # gueltige Minuten
        desc[ii, :, 9] = 1.0
        tb = bucket_of_minutes(et_minutes(t, off_ns))
        cls = np.searchsorted(np.asarray(SIZE_EDGES), v, "right") - 1
        mt = (tb >= 0) & (cls >= 0) & (t > g0) & (t <= g1)
        key = tb[mt] * len(SIZE_EDGES) + cls[mt]
        nb = len(BUCKETS) * len(SIZE_EDGES)
        sizeh[ii, :, :, 0] = np.bincount(key, minlength=nb).reshape(len(BUCKETS), len(SIZE_EDGES))
        sizeh[ii, :, :, 1] = np.bincount(key, weights=v[mt], minlength=nb).reshape(len(BUCKETS), len(SIZE_EDGES))
        rth = (b1 >= 3) & (b1 <= 6) & ok1
        rv_rth[ii] = float(np.sum(r1[rth] ** 2))
    return {"empty": False, "ll": ll, "desc": desc, "sizeh": sizeh, "rv_rth": rv_rth, "n_sec": n_sec,
            "active_sec": int(act.sum())}


def regime_labels(days: list[str], rv: np.ndarray) -> list[str | None]:
    """Kausal: Vortages-RTH-RV (MNQ) / Median der 20 Vortage -> niedrig / mittel / hoch; die ersten 20 Tage ohne Label."""
    out: list[str | None] = []
    for k in range(len(days)):
        if k < REGIME_LOOK + 1:
            out.append(None); continue
        prev = rv[k - 1]; med = float(np.median(rv[k - 1 - REGIME_LOOK:k - 1]))
        q = prev / med if med > 0 else np.nan
        out.append(None if not np.isfinite(q) else "niedrig" if q < REGIME_EDGES[0] else "hoch" if q > REGIME_EDGES[1] else "mittel")
    return out


def bootstrap_sums(day_mat: np.ndarray, n_boot: int, seed: int) -> np.ndarray:
    """Tag-Block-Bootstrap: Zufallsgewichte (Multinomial) x Tagessummen -> (n_boot, K)."""
    rng = np.random.default_rng(seed)
    nd = day_mat.shape[0]
    out = np.empty((n_boot, day_mat.shape[1]))
    for a in range(0, n_boot, 200):
        b = min(n_boot, a + 200)
        w = rng.multinomial(nd, np.full(nd, 1.0 / nd), size=b - a).astype(np.float64)
        out[a:b] = w @ day_mat
    return out


def holm(pvals: dict) -> dict:
    items = sorted(pvals.items(), key=lambda kv: kv[1]); m = len(items); out = {}; run = 0.0
    for k, (key, p) in enumerate(items):
        run = max(run, min(1.0, (m - k) * p)); out[key] = run
    return out


def assert_dev_day(day: str) -> None:
    import research_register as rr
    if not (DEV[0] <= day <= DEV[1]):
        raise rr.RegisterViolation(f"{day}: MKT-V1.0 ist auf DEV beschraenkt")


# ----------------------------------------------------------------------------------------------- Laeufe
def _days() -> list[str]:
    import globex
    import xmarket as xm
    out = []
    for d in xm.common_days("MNQ", "ES", DEV[0], DEV[1]):
        if globex.session(date.fromisoformat(d)).kind == "REGULAR":
            out.append(d)
    return out


def _guard_ok() -> None:
    import research_register as rr
    rr.check_use(DEV[0], DEV[1], "descriptive")
    v = rr.verify_freeze(os.path.normpath(LOCK))
    if not v["ok"]:
        raise rr.RegisterViolation(f"MKT-V1.0 nicht eingefroren oder geaendert: {v}")


def cmd_run(a) -> int:
    import globex
    import resource_guard as rgd
    import xmarket as xm
    _guard_ok()
    days = _days()
    sz = math.ceil(len(days) / a.chunks); mine = days[a.chunk * sz:(a.chunk + 1) * sz]
    out = os.path.join(a.out, "days"); os.makedirs(out, exist_ok=True)
    with rgd.ResearchGuard(f"nexus-mkt-{a.chunk}", f"NEXUS M1 Marktbeschreibung Teil {a.chunk + 1}/{a.chunks}") as g:
        for k, day in enumerate(mine):
            assert_dev_day(day)
            pth = os.path.join(out, f"{day}.npz")
            if os.path.exists(pth):
                continue
            g.check(); t0 = time.time()
            M = xm.load_ticks(g, "MNQ", day); E = xm.load_ticks(g, "ES", day)
            ses = globex.session(date.fromisoformat(day))
            s0 = int(ses.start_utc.timestamp()) * NS; s1 = int(ses.end_utc.timestamp()) * NS
            off = int(ses.start_utc.astimezone(ET).utcoffset().total_seconds()) * NS
            res = day_stats(M.t, M.p, M.v, M.s, E.t, E.p, E.v, E.s, s0, s1, off) if M.n and E.n else {"empty": True}
            del M, E
            if res.get("empty"):
                np.savez(pth + ".tmp.npz", empty=np.array(True))
            else:
                np.savez(pth + ".tmp.npz", empty=np.array(False), ll=res["ll"], desc=res["desc"], sizeh=res["sizeh"],
                         rv_rth=res["rv_rth"], n_sec=np.array(res["n_sec"]), active_sec=np.array(res["active_sec"]))
            os.replace(pth + ".tmp.npz", pth)
            if k % 20 == 0:
                print(f"[mkt{a.chunk}] {day} {k + 1}/{len(mine)} {time.time() - t0:.2f}s", flush=True)
    print("RUN_DONE", flush=True)
    return 0


def cmd_report(a) -> int:
    _guard_ok()
    days = _days()
    d_ok, LL, DESC, SIZE, RV = [], [], [], [], []
    for d in days:
        pth = os.path.join(a.out, "days", f"{d}.npz")
        if not os.path.exists(pth):
            continue
        z = np.load(pth)
        if bool(z["empty"]):
            continue
        d_ok.append(d); LL.append(z["ll"]); DESC.append(z["desc"]); SIZE.append(z["sizeh"]); RV.append(z["rv_rth"][0])
    if not d_ok:
        print("keine Tage"); return 1
    LL = np.stack(LL); DESC = np.stack(DESC); SIZE = np.stack(SIZE); RV = np.asarray(RV)
    nd = len(d_ok)
    tot = LL.sum(axis=0)                                            # (H, P, B, 6)
    allb = tot.sum(axis=2)                                          # (H, P, 6)
    corr_b = corr_from(tot); corr_all = corr_from(allb)
    # Bootstrap ueber Tage fuer alle Korrelationen (je Fenster und gesamt)
    flat = np.concatenate([LL.reshape(nd, -1), LL.sum(axis=3).reshape(nd, -1)], axis=1)
    bs = bootstrap_sums(flat, a.boot, SEED)
    k1 = int(np.prod(LL.shape[1:]))
    bs_b = corr_from(bs[:, :k1].reshape((a.boot,) + LL.shape[1:]))          # (boot, H, P, B)
    bs_a = corr_from(bs[:, k1:].reshape((a.boot,) + LL.shape[1:3] + (6,)))  # (boot, H, P)
    pi = {p: k for k, p in enumerate(PAIRS)}
    A_b = corr_b[:, pi["es_mnq1"], :] - corr_b[:, pi["mnq_es1"], :]
    A_bs = bs_b[:, :, pi["es_mnq1"], :] - bs_b[:, :, pi["mnq_es1"], :]
    A_all = corr_all[:, pi["es_mnq1"]] - corr_all[:, pi["mnq_es1"]]
    A_all_bs = bs_a[:, :, pi["es_mnq1"]] - bs_a[:, :, pi["mnq_es1"]]
    pv = {}
    for hi, h in enumerate(HORIZONS):
        for bi, (bn, _, _) in enumerate(BUCKETS):
            x = A_bs[:, hi, bi]; x = x[np.isfinite(x)]
            if len(x) < 100 or not np.isfinite(A_b[hi, bi]):
                continue
            pv[f"{h}|{bn}"] = float(min(1.0, 2 * min((x <= 0).mean(), (x >= 0).mean())))
    ph = holm(pv)
    # DEV-A / DEV-B
    ia = np.array([DEV_A[0] <= d <= DEV_A[1] for d in d_ok]); ib = ~ia
    half = {}
    for nm, msk in (("DEV-A", ia), ("DEV-B", ib)):
        tb = LL[msk].sum(axis=0)
        cb = corr_from(tb); ca = corr_from(tb.sum(axis=2))
        half[nm] = {"days": int(msk.sum()), "A_bucket": (cb[:, pi["es_mnq1"], :] - cb[:, pi["mnq_es1"], :]).tolist(),
                    "A_all": (ca[:, pi["es_mnq1"]] - ca[:, pi["mnq_es1"]]).tolist(), "corr_all": ca.tolist()}
    # Regime
    labels = regime_labels(d_ok, RV)
    reg = {}
    for lab in ("niedrig", "mittel", "hoch"):
        msk = np.array([x == lab for x in labels])
        if msk.sum() < 10:
            continue
        ca = corr_from(LL[msk].sum(axis=(0, 3)))
        bsr = bootstrap_sums(LL[msk].sum(axis=3).reshape(int(msk.sum()), -1), min(a.boot, 1000), SEED + 1)
        cbs = corr_from(bsr.reshape((-1,) + LL.shape[1:3] + (6,)))
        Ar = ca[:, pi["es_mnq1"]] - ca[:, pi["mnq_es1"]]
        Abs = cbs[:, :, pi["es_mnq1"]] - cbs[:, :, pi["mnq_es1"]]
        reg[lab] = {"days": int(msk.sum()), "corr": ca.tolist(), "A": Ar.tolist(),
                    "A_ci": np.nanpercentile(Abs, [2.5, 97.5], axis=0).T.tolist()}
    # Beschreibung je Instrument und Fenster
    D = DESC.sum(axis=0)                                            # (2, B, 10)
    S = SIZE.sum(axis=0)                                            # (2, B, E, 2)
    desc = {}
    for ii, ins in enumerate(INSTR):
        rows = {}
        for bi, (bn, _, _) in enumerate(BUCKETS):
            tr, vol, buy, act_s, rv, absr, absd, vol1, n1, _ = D[ii, bi]
            vols = S[ii, bi, :, 1]; cnts = S[ii, bi, :, 0]
            rows[bn] = {"trades_per_day": tr / nd, "volume_per_day": vol / nd, "mean_size": vol / tr if tr else None,
                        "buy_share": buy / vol if vol else None, "active_sec_per_day": act_s / nd,
                        "rv1m_per_day": rv / nd, "abs_delta_over_volume_1m": absd / vol1 if vol1 else None,
                        "points_per_1000_contracts": (absr / vol1 * 1000) if vol1 else None,
                        "vol_share_by_size": (vols / vols.sum()).tolist() if vols.sum() else None,
                        "trade_share_by_size": (cnts / cnts.sum()).tolist() if cnts.sum() else None}
        desc[ins] = rows
    ci_b = np.nanpercentile(bs_b, [2.5, 97.5], axis=0)              # (2, H, P, B)
    ci_a = np.nanpercentile(bs_a, [2.5, 97.5], axis=0)              # (2, H, P)
    A_ci_b = np.nanpercentile(A_bs, [2.5, 97.5], axis=0)            # (2, H, B)
    A_ci_a = np.nanpercentile(A_all_bs, [2.5, 97.5], axis=0)        # (2, H)
    rep = {"version": VERSION, "generatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"), "days": nd,
           "firstDay": d_ok[0], "lastDay": d_ok[-1], "horizons_s": list(HORIZONS), "buckets": [b[0] for b in BUCKETS],
           "pairs": list(PAIRS), "sizeEdges": list(SIZE_EDGES), "boot": a.boot,
           "corr_all": corr_all.tolist(), "corr_all_ci": ci_a.tolist(), "corr_bucket": corr_b.tolist(), "corr_bucket_ci": ci_b.tolist(),
           "n_all": allb[..., 0].tolist(), "n_bucket": tot[..., 0].tolist(),
           "asym_all": A_all.tolist(), "asym_all_ci": A_ci_a.tolist(), "asym_bucket": A_b.tolist(), "asym_bucket_ci": A_ci_b.tolist(),
           "asym_p": pv, "asym_p_holm": ph, "halves": half, "regime": reg, "describe": desc,
           "regimeCounts": {k: sum(1 for x in labels if x == k) for k in ("niedrig", "mittel", "hoch")}}
    os.makedirs(a.out, exist_ok=True)
    with open(os.path.join(a.out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(rep, f, ensure_ascii=False, allow_nan=True)
    print(json.dumps({"days": nd, "asym_all": [round(x, 4) for x in A_all.tolist()],
                      "holm_sig": sorted(k for k, v in ph.items() if v < 0.05)}, ensure_ascii=False))
    if a.log:
        import research_register as rr
        sig = sorted(k for k, v in ph.items() if v < 0.05)
        rr.log_experiment("NEXUS/M1-MARKT", VERSION, {"horizons": list(HORIZONS), "buckets": [b[0] for b in BUCKETS], "boot": a.boot},
                          DEV[0], DEV[1], "descriptive",
                          {"days": nd, "asymAll": [round(x, 5) for x in A_all.tolist()], "holmSignificant": sig,
                           "tests": len(pv)})
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    r = sub.add_parser("run"); r.add_argument("--chunk", type=int, default=0); r.add_argument("--chunks", type=int, default=1)
    r.add_argument("--out", default=OUT)
    q = sub.add_parser("report"); q.add_argument("--out", default=OUT); q.add_argument("--log", action="store_true")
    q.add_argument("--boot", type=int, default=BOOT_N)
    a = ap.parse_args(argv)
    return cmd_run(a) if a.cmd == "run" else cmd_report(a)


if __name__ == "__main__":
    sys.exit(main())
