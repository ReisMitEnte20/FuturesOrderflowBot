"""Export Studie 26 fuer die Engine-Ansicht im Dashboard und die GIFs: je Trade alle Kontextebenen gleichzeitig (Vortag, Overnight,
Vorwoche, VWAP live, HVN 15/30/60/240/1440, LVN, laufendes Volumenprofil), 4RxV-Kerzen mit Delta/Min/Max (die laufende Kerze baut
das Dashboard Tick fuer Tick aus dem Tape nach), Bubbles, Abfolge (Retest -> Absorption -> Live-Delta-Flip), Ausfuehrung.
Jeder Trade wird zweimal geprueft: Engine neu == gespeicherter Lauf, und eine eigene Tick-Schleife (Fill, Stop, Ziel, Zeit, Flat,
Netto). Format wie export_trades (GtTrade), Ziel A:/FOB-Data/_state/research/trades/S26/ (lokal, nie ins Repository).
  python -I export_s26.py --cids CID[,CID...] [--start YYYY-MM-DD] [--end YYYY-MM-DD] [--limit N]"""
from __future__ import annotations

import argparse
import math
import os
import pickle
import sys
import time

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import export_trades as ex  # noqa: E402
import study14 as s14  # noqa: E402
import study26 as s26  # noqa: E402

STUDY = "S26"
TITLE = "Studie 26 - Kontext-Konfluenz -> Absorption -> Live-Delta-Flip (4RxV)"
NS, MS, MIN = ex.NS, ex.MS, ex.MIN
BARS_PRE, BARS_POST, STAT_PRE, STAT_POST = 30, 10, 3, 4
TRADE_FULL_MAX = 120_000
ZONE_NEAR = 240                       # Kontextzonen bis 60 Punkte um den Einstieg zeigen
EXIT_LABEL = {"T60": "Zeitausstieg 60 min", "R2": "Ziel 2 R (max. 30 min)"}
KIND_LABEL = {"PD": "Vortag", "ON": "Overnight", "PW": "Vorwoche", "VWAP": "VWAP", "H1440": "HVN 1 Tag", "H240": "HVN 4 h",
              "H60": "HVN 60 min", "H30": "HVN 30 min", "H15": "HVN 15 min", "LVN": "LVN"}


def own_exit26(t, p, k: int, side: int, stop0: int, flat: int, tv: float, fee: float, r: float | None, hold_s: int):
    """Eigene Tick-Schleife (unabhaengig von fastexec): Markt 100 ms nach k, 1 Tick Slippage; je Trade in dieser Reihenfolge
    Flat, Stop, Ziel (1 Tick durchhandelt), Schutzausstieg bei Stop hinter dem Fill, Zeitausstieg. -> dict oder None"""
    n = len(t)
    f = max(k + 1, int(np.searchsorted(t, t[k] + ex.LAT, "left")))
    if f >= n or max(int(np.searchsorted(t, flat, "left")), k + 1) <= f:
        return None
    fill = int(p[f]) + side
    tgt = fill + side * max(1, math.ceil(r * abs(fill - stop0) - 1e-9)) if r else None
    prot = int(t[f]) + ex.LAT if side * (fill - stop0) <= 0 else None
    exit_by = int(t[f]) + hold_s * NS
    for j in range(f + 1, n):
        pj = int(p[j])
        if t[j] >= flat:
            px, why = pj - side, "flat_time"
        elif side * (pj - stop0) <= 0:
            px, why = (min(pj, stop0) - 1 if side > 0 else max(pj, stop0) + 1), "stop"
        elif tgt is not None and side * (pj - tgt) >= 1:
            px, why = tgt, "target"
        elif prot is not None and t[j] >= prot:
            px, why = pj - side, "protect_invalid_stop"
        elif t[j] >= exit_by:
            px, why = pj - side, "time_exit"
        else:
            continue
        return {"f": f, "fill": fill, "x": j, "px": px, "reason": why, "target": tgt,
                "net": round(side * (px - fill) * tv - 2 * fee, 4)}
    return None


def same_trades(a: list[dict], b: list[dict]) -> bool:
    return len(a) == len(b) and all(all((abs(x[k] - y[k]) < 1e-6) if isinstance(x[k], float) else x[k] == y[k] for k in x)
                                    for x, y in zip(a, b))


def zone_life(T, zs: list, t_from: int) -> list[tuple]:
    """HVN-Zonen ueber Tage: (unten, oben, gueltig ab, verbraucht ab | None) - verbraucht = erster Trade in der Zone ab Scharf."""
    out = []
    for armed, bot, top, _ in zs:
        s = int(np.searchsorted(T.t, max(int(armed), t_from), "left"))
        h = np.flatnonzero((T.p[s:] >= bot) & (T.p[s:] <= top))
        out.append((int(bot), int(top), int(armed), int(T.t[s + int(h[0])]) if len(h) else None))
    return out


def record(T, day: str, B, cid: str, tr: dict, su: dict, ctxd: dict, stored_eq: bool, tv: float, fee: float, TS: float) -> dict:
    t, p = T.t, T.p
    _, src, trn, q, fmode, exn = cid.split("|")
    side, k = int(tr["side"]), int(tr["i"])
    j, a, g = int(su["j"]), int(su["a"]), int(su["g"])
    flat = b6.flat_ns(day)
    kind_ex, r_, hold = s14.EXITS[exn]
    stop0 = int(su["struct"]) - side * s26.STOP_TICKS
    own = own_exit26(t, p, k, side, stop0, flat, tv, fee, r_ if kind_ex == "R" else None, hold)
    fi = int(np.searchsorted(t, tr["entry_ts"], "left")); xi = int(np.searchsorted(t, tr["exit_ts"], "left"))
    chk = {"fillZeit": bool(own and int(t[own["f"]]) == tr["entry_ts"]), "fillPreis": bool(own and own["fill"] == tr["fill"]),
           "ausstiegZeit": bool(own and int(t[own["x"]]) == tr["exit_ts"]), "ausstiegPreis": bool(own and own["px"] == tr["px"]),
           "grund": bool(own and own["reason"] == tr["reason"]), "netto": bool(own and abs(own["net"] - tr["net"]) < 0.005),
           "stop": abs(tr["fill"] - stop0) == tr["dist"], "engineEqualsStored": bool(stored_eq)}
    chk["ok"] = all(chk.values())
    t_k, t_f, t_x = int(t[k]), int(tr["entry_ts"]), int(tr["exit_ts"])

    def bar_end(b: int) -> int:
        return int(t[B.dec[b]]) if B.dec[b] >= 0 else int(t[B.i1[b]]) + 1
    b_lo = max(0, j - BARS_PRE)
    b_ex = int(np.searchsorted(B.i0, xi, "right")) - 1
    b_hi = min(B.n - 1, b_ex + BARS_POST)
    a_ns = (min(int(B.t0[b_lo]), t_k - 10 * MIN) // MIN) * MIN
    b_ns = max(min(b6.et_ns(day, 16, 0), max(bar_end(b_hi) + 1, t_x + 5 * MIN)), t_x + MIN)
    while b_hi > b_lo and int(B.t0[b_hi]) >= b_ns:
        b_hi -= 1
    s0b, s1b = max(b_lo, j - STAT_PRE), min(b_hi, g + STAT_POST)
    keep = [(int(B.t0[s0b]) - 5 * NS, max(bar_end(s1b) + 1, t_f + 90 * NS)), (t_k - 120 * NS, t_f + 90 * NS)]
    keep.append((t_f, t_x + 1) if xi - fi <= TRADE_FULL_MAX else (t_x - ex.EXIT_PRE, t_x + ex.EXIT_POST))
    keep.append((t_x - ex.EXIT_PRE, t_x + ex.EXIT_POST))
    tp, fidx, bfirst = ex.tape_s25(T, a_ns, b_ns, keep, B.i0)
    rb = []
    for b in range(b_lo, b_hi + 1):
        i0b, i1b = int(B.i0[b]), int(B.i1[b])
        cpl, cvl = B.cells(1, b); cps, cvs = B.cells(-1, b)
        rb.append({"b": b, "o": int(B.o[b]), "h": int(B.h[b]), "l": int(B.l[b]), "c": int(B.c[b]), "rlo": int(B.rlo[b]), "rhi": int(B.rhi[b]),
                   "t0Ms": int(B.t0[b]) // MS, "t1Ms": int(t[B.dec[b]]) // MS if B.dec[b] >= 0 else None,
                   "delta": int(B.delta[b]), "dMin": int(B.dmin[b]), "dMax": int(B.dmax[b]), "vol": int(B.vol[b]),
                   "qd": ex._fin(ctxd["qd"][b], 1), "thr": ex._fin(B.thr[b], 1), "closed": bool(B.closed[b]),
                   "haCells": [[int(pp), int(round(float(vv))), 1] for pp, vv in zip(cpl, cvl)] +
                              [[int(pp), int(round(float(vv))), -1] for pp, vv in zip(cps, cvs)],
                   "sh": None, "sl": None,
                   "tk": [int(np.searchsorted(fidx, i0b, "left")), int(np.searchsorted(fidx, i1b, "right"))],
                   "bk": [int(np.searchsorted(bfirst, i0b, "left")), int(np.searchsorted(bfirst, i1b, "right"))]})
    seg = p[B.i0[j]:B.i1[j] + 1]
    hit = np.flatnonzero(seg <= su["hi"]) if side > 0 else np.flatnonzero(seg >= su["lo"])
    t_touch = int(t[int(B.i0[j]) + int(hit[0])]) if len(hit) else int(B.t0[j])
    t_abs = int(t[B.dec[a]])
    kinds = [nm for i, nm in enumerate(s26.KINDS) if (int(su["bits"]) >> i) & 1]
    pxs = lambda v: f"{v * TS:.2f}".replace(".", ",")
    # Kontext
    levels = []
    if ctxd["prev"]:
        for nm, lab in (("hi", "Vortag Hoch"), ("lo", "Vortag Tief"), ("close", "Vortag Schluss"), ("vah", "Vortag VAH"), ("val", "Vortag VAL")):
            levels.append({"label": lab, "px": int(ctxd["prev"][nm]), "kind": "PD"})
    t930 = b6.et_ns(day, 9, 30); k930 = int(np.searchsorted(t, t930, "left"))
    if k930 >= 100:
        levels += [{"label": "Overnight Hoch", "px": int(p[:k930].max()), "fromMs": t930 // MS, "kind": "ON"},
                   {"label": "Overnight Tief", "px": int(p[:k930].min()), "fromMs": t930 // MS, "kind": "ON"}]
    if ctxd["pw"]:
        for nm, lab in (("vah", "Vorwoche VAH"), ("val", "Vorwoche VAL"), ("poc", "Vorwoche POC")):
            levels.append({"label": lab, "px": int(ctxd["pw"][nm]), "kind": "PW"})
    ref = int(p[k])
    zones = [{"label": f"Setup-Zone {KIND_LABEL.get(su['kind'], su['kind'])}", "lo": int(su["lo"]), "hi": int(su["hi"]), "kind": "SETUP",
              "fromMs": t_touch // MS}]
    for kind, lo, hi, ton, single in ctxd["static"]:
        if kind.startswith("H") and abs((lo + hi) // 2 - ref) <= ZONE_NEAR and ton < b_ns:
            zones.append({"label": KIND_LABEL[kind], "lo": int(lo), "hi": int(hi), "fromMs": int(ton) // MS, "kind": kind})
    for kind, lst in ctxd["hvn"].items():
        for lo, hi, ton, used in lst:
            if abs((lo + hi) // 2 - ref) <= ZONE_NEAR and (used is None or used >= a_ns):
                zones.append({"label": KIND_LABEL[kind], "lo": lo, "hi": hi, "fromMs": max(ton, int(t[0])) // MS, "kind": kind,
                              **({"toMs": used // MS} if used is not None else {})})
    for kind, jj, sd, lo, hi in ctxd["events"]:
        if kind == "LVN" and abs((lo + hi) // 2 - ref) <= ZONE_NEAR and 0 <= jj < B.n and a_ns <= int(B.t0[jj]) < b_ns:
            zones.append({"label": "LVN", "lo": lo, "hi": hi, "fromMs": int(B.t0[jj]) // MS, "kind": "LVN"})
    vw = ctxd["vw"]
    ia = int(np.searchsorted(t, a_ns, "left"))
    seed_pv = float((p[k930:ia].astype(np.float64) * T.v[k930:ia]).sum()) if ia > k930 else 0.0
    seed_v = float(T.v[k930:ia].sum()) if ia > k930 else 0.0
    mins = []
    for mm in range(391):
        e_ = int(np.searchsorted(t, t930 + (mm + 1) * MIN, "left")) - 1
        if e_ >= k930 and np.isfinite(vw[e_]) and t930 + mm * MIN < b6.et_ns(day, 16, 0):
            mins.append([(t930 + mm * MIN) // MS, round(float(vw[e_]), 2)])
    secs = a_ns + NS * np.arange(1, (b_ns - a_ns) // NS + 1, dtype=np.int64)       # VWAP nach jeder vollen Sekunde (kausal)
    ix = np.searchsorted(t, secs, "left") - 1
    v1s = [round(float(vw[i]), 2) if i >= k930 and np.isfinite(vw[i]) else None for i in ix.tolist()]
    bq = ctxd["bq"]
    en_, gv_, gs_ = ctxd["bub"]; te_ = t[en_]
    mb = (te_ >= a_ns) & (te_ < b_ns) & (gs_ != 0) & (gv_ >= bq)
    bubs = [[int(te_[i]) // MS, int(p[en_[i]]), int(gv_[i]), int(gs_[i])] for i in np.flatnonzero(mb)]
    su_share = su["share"]
    poc = s26.running_poc(T, day, k)
    tm = time.gmtime(t_k / NS)
    rid = f"{day}_{src}-{trn}_{ex.et_hms(t_k).replace(':', '').replace('.', '')}{'L' if side > 0 else 'S'}_{exn}"
    flip_txt = (f"Min-Δ {su['xmin']:+d} → Δ {su['xk']:+d}" if side > 0 else f"Max-Δ {su['xmin']:+d} → Δ {su['xk']:+d}")
    signal = [
        ["Regel", cid], ["Familie", f"{src} · {trn}"], ["Richtung", "Long" if side > 0 else "Short"],
        ["Kontext (gleiche Entscheidung)", ", ".join(KIND_LABEL[x] for x in kinds)], ["Konfluenz (Quellen)", len(kinds)],
        ["Setup-Zone", f"{KIND_LABEL.get(su['kind'], su['kind'])} {pxs(int(su['lo']))} – {pxs(int(su['hi']))}"],
        ["1 Retest (Berührung)", ex.et_hms(t_touch) + " ET"], ["2 Absorption (Kerzenschluss)", ex.et_hms(t_abs) + " ET"],
        ["HA-Zelle " + ("Bid unten" if side > 0 else "Ask oben"), f"{int(round(float(su['cell'][1])))} @ {pxs(int(su['cell'][0]))}"],
        ["3 Live-Delta-Flip", ex.et_hms(t_k) + " ET"], ["Flip", flip_txt], [f"Q{int(float(q) * 100)} |Min-Δ| (100 Vorkerzen)", round(su["qf"], 1)],
        ["Flip-Niveau", "≥ +1" if fmode == "POS" else f"≥ ⌈0,25·Q⌉ = {s26.flip_level(su['qf'], fmode)}"],
        ["Kerze grün/rot (Raster)", "ja"], ["Trendtag-Anteil", f"{su_share[0] * 100:.0f} % über / {su_share[1] * 100:.0f} % unter VWAP ({su_share[2]} min)"],
        ["Trend erfüllt", bool(su["trend"])], ["VWAP bei Entscheidung", None if su["vwap"] is None else pxs(round(su["vwap"]))],
        ["Laufender RTH-POC", None if poc is None else f"{pxs(poc)} ({abs(ref - poc)} Ticks, > {s26.VPOC_AVOID} nötig)"],
        ["Stop = Flip-Kerzen-" + ("Tief − 4" if side > 0 else "Hoch + 4"), pxs(stop0)], ["Stopabstand am Fill", tr["dist"], "Ticks"],
        ["Ausstieg", EXIT_LABEL[exn]], ["Informationsstand", "≤ Entscheidungstrade (Tick genau)"],
    ]
    setup = {"j": j, "a": a, "g": g, "scale": 4, "retestMs": t_touch // MS, "absorptionMs": t_abs // MS, "decisionMs": t_k // MS,
             "zone": {"kind": su["kind"], "lo": int(su["lo"]), "hi": int(su["hi"]), "kinds": kinds, "fromMs": t_touch // MS},
             "cell": [int(su["cell"][0]), int(round(float(su["cell"][1])))], "stop0": stop0, "d": int(tr["dist"]),
             "dq": round(float(su["qf"]), 1), "thr": ex._fin(B.thr[a], 1) or 0, "dmin": int(su["xmin"]), "dmax": int(B.dmax[g]),
             "da": int(su["xk"]), "dg": int(B.delta[g]), "vg": int(B.vol[g]),
             "bits": {"trend": bool(su["trend"]), "conf2": len(kinds) >= 2, "vpocFern": True}, "block": "NY", "exit": exn,
             "exitLabel": EXIT_LABEL[exn], "bubQ": round(float(bq), 1), "ctlNet": None,
             "flip": {"q": float(q), "mode": fmode, "qf": round(float(su["qf"]), 1), "level": s26.flip_level(su["qf"], fmode),
                      "xmin": int(su["xmin"]), "xk": int(su["xk"])},
             "share": {"above": round(su_share[0], 4), "below": round(su_share[1], 4), "minutes": su_share[2]},
             "poc": poc}
    tgt = own["target"] if own else None
    return {"id": rid, "study": STUDY, "day": day, "block": "DEV-A" if day <= s26.DEV_A[1] else "DEV-B", "rule": cid, "side": side,
            "tickSize": TS, "tickValue": tv, "feePerSide": fee, "creditTicksRT": 0.8,
            "overview": ex.minute_line(t, p, day), "fp": ctxd["fp"], "tape": tp, "levels": levels, "zones": zones,
            "windows": [{"label": "Entscheidungsfenster 09:35–15:45", "fromMs": b6.et_ns(day, 9, 35) // MS, "toMs": b6.et_ns(day, 15, 45) // MS}],
            "signal": signal,
            "execution": {"decisionTs": t_k // MS, "decisionPx": int(p[k]), "fillTs": t_f // MS, "fillPx": int(tr["fill"]),
                          "fillTradePx": int(p[fi]), "latencyMs": round((t_f - t_k) / MS, 1), "stop0": stop0, "target": tgt,
                          "stopPath": [[t_f // MS, stop0, "Start"]], "exitTs": t_x // MS, "exitPx": int(tr["px"]),
                          "exitTradePx": int(p[xi]), "reason": tr["reason"], "gross": int(tr["gross"]), "netS1": round(float(tr["net"]), 2),
                          "netS1G": round(float(tr["net"]) + s26.credit(tv), 2), "flatMs": flat // MS, "exit": exn,
                          "holdEndMs": (t_f + hold * NS) // MS},
            "own": {"fillTs": int(t[own["f"]]) // MS if own else None, "fillPx": own["fill"] if own else None,
                    "exitTs": int(t[own["x"]]) // MS if own else None, "exitPx": own["px"] if own else None,
                    "reason": own["reason"] if own else None, "netS1": round(own["net"], 2) if own else None},
            "check": chk, "rangeBars": rb, "setup": setup, "bubbles": bubs,
            "ctx": {"vwap1m": mins, "vwap1s": {"t0Ms": a_ns // MS, "v": v1s}, "vwapSeed": {"fromMs": t930 // MS, "pv": seed_pv, "v": seed_v}, "kinds": kinds,
                    "rthStartMs": t930 // MS, "rthEndMs": b6.et_ns(day, 16, 0) // MS, "bubbleThr": round(float(bq), 1)}}


def main(argv=None) -> int:
    import json
    import resource_guard as rgd
    import rollguard
    ap = argparse.ArgumentParser()
    ap.add_argument("--cids"); ap.add_argument("--start", default=s26.DEV[0]); ap.add_argument("--end", default=s26.DEV[1])
    ap.add_argument("--chunk", type=int, default=0); ap.add_argument("--chunks", type=int, default=1)
    ap.add_argument("--merge", action="store_true"); ap.add_argument("--out", default=s26.OUT)
    a = ap.parse_args(argv)
    d_out = os.path.join(ex.OUT, STUDY)
    if a.merge:                                    # Teil-Indizes zusammenfuehren
        rows = []
        for fn in sorted(os.listdir(d_out)):
            if fn.startswith("_rows_") and fn.endswith(".json"):
                with open(os.path.join(d_out, fn), encoding="utf-8") as fh:
                    rows += json.load(fh)
        ex.write_index(STUDY, TITLE, rows, "Studie 26 (DEV): je Trade Engine neu == gespeicherter Lauf und eigene Tick-Schleife geprueft.")
        print("INDEX", len(rows), "ok", sum(1 for r in rows if r["checkOk"])); return 0
    cids = a.cids.split(",")
    assert a.end <= rollguard.GUARD_UNTIL and a.start >= s26.DEV[0], "nur DEV bis zur Lesegrenze"
    s26._guard_ok()
    tv, fee = b6._cost(); TS = ex.tick_size_cfg()
    want = sorted({d["day"] for d in s14._load(a.out, "days") if a.start <= d["day"] <= a.end and any(d["S1"].get(c) for c in cids)})
    sz = math.ceil(len(want) / a.chunks); mine = want[a.chunk * sz:(a.chunk + 1) * sz]
    rows, n_ok = [], 0
    if mine:
        alld = b6.cache_days(s26.DEV[0], s26.DEV[1])
        j0, j1 = alld.index(mine[0]), alld.index(mine[-1])
        seq = alld[max(0, j0 - s14.WARM):j1 + 1]; wanted = set(mine)
        st = s26.DayState(); new_z = {(240, 70): [], (1440, 80): []}
        close0 = st.hist.hvn._close

        def close_log(tf, key_, prof, day_idx):           # Mitschnitt neuer HVN-Zonen (Instanz-Hook, Engine unveraendert)
            n0 = {kk: len(st.hist.hvn.zones[kk]) for kk in new_z}; close0(tf, key_, prof, day_idx)
            for kk in new_z:
                new_z[kk].extend(list(z) for z in st.hist.hvn.zones[kk][n0[kk]:])
        st.hist.hvn._close = close_log
        with rgd.ResearchGuard(f"study26-export-{a.chunk}", "GENESIS Studie 26 Export fuer Dashboard/GIF") as g:
            for day in seq:
                g.check()
                T = s14._load_ticks(g, day)
                if day not in wanted:
                    B = st.step(T, day)[0]; st.advance(T, day, B); del T, B; continue
                zb = {key: [list(z) for z in st.hist.hvn.zones[key]] for key in new_z}
                for kk in new_z:
                    new_z[kk].clear()
                B, events, setups = s26.process_day(T, day, st)
                ctx = st.hist.ctx(day)
                C = s26.all_candidates(T, day, B, setups)
                with open(os.path.join(a.out, "days", day + ".pkl"), "rb") as fh:
                    stored = pickle.load(fh)["S1"]
                prev = s26.s25.prev_ok(st.prev, day)
                allm = np.concatenate((st.admin, np.abs(B.dmin).astype(float)))
                ctxd = {"prev": prev, "pw": ctx.get("pw"), "vw": s26.rth_vwap(T, day), "events": events,
                        "static": s26.s25.day_zones(T, day, prev, s26.s25.windows(day)),
                        "hvn": {"H240": zone_life(T, zb[(240, 70)] + new_z[(240, 70)], int(T.t[0])),
                                "H1440": zone_life(T, zb[(1440, 80)] + new_z[(1440, 80)], int(T.t[0]))},
                        "qd": s26.s25.prev_quantile(allm, len(st.admin), 0.8, s26.Q_N, s26.Q_MIN),
                        "bq": max(20.0, ctx.get("bq0.999", 20.0)), "bub": s14.bubbles(T),
                        "fp": ex.minute_footprint(T, day, True)}
                for cid in cids:
                    trs = s14.execute(T, C.get(cid, []), 1, tv, fee, b6.flat_ns(day), "S26")
                    eq = same_trades(trs, stored.get(cid, []))
                    _, _, _, q, fmode, _ = cid.split("|")
                    for tr in trs:
                        su = setups[(float(q), fmode)][(int(tr["i"]), int(tr["side"]))]
                        rec = record(T, day, B, cid, tr, su, ctxd, eq, tv, fee, TS)
                        ex.write_trade(STUDY, rec)
                        e_ = rec["execution"]
                        rows.append({"id": rec["id"], "day": day, "block": rec["block"], "rule": cid, "side": rec["side"],
                                     "netS1G": e_["netS1G"], "netS1": e_["netS1"], "reason": e_["reason"], "checkOk": rec["check"]["ok"],
                                     "cat": s26.family(cid), "exit": cid.split("|")[-1], "decisionMs": e_["decisionTs"]})
                        n_ok += rec["check"]["ok"]
                st.advance(T, day, B)
                del T, B
                print(f"[export{a.chunk}] {day} trades={len(rows)} ok={n_ok}", flush=True)
    os.makedirs(d_out, exist_ok=True)
    with open(os.path.join(d_out, f"_rows_{a.chunk}.json"), "w", encoding="utf-8") as fh:
        json.dump(rows, fh)
    print("EXPORT_DONE", len(rows), "ok", n_ok)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
