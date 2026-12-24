"""G26 – Kostenmodell gegen echtes Bid/Ask (BBO) messen. Messung, kein Strategietest.

Quelle (NUR LESEN): Live-Mitschnitte der ATAS-Live-Bridge (Schema atas-live-1) mit Trades (Aggressor 'd'), BBO (side, p, v).
Nur geschlossene Dateien; jede Datei einzeln gestreamt (Zeile fuer Zeile), Resource Guard je Datei. Registerzweck 'qa' (FWD-Block).

Modelle je Entscheidungszeit T, Ausfuehrungszeit E = T + Latenz:
  A  fastexec heute: Preis des ersten Trades mit t >= E, plus 1 Tick gegen uns (S1)
  B  aggressorbewusst: Kauf = Preis des ersten Kaeufer-initiierten Trades mit t >= E, Verkauf = erster Verkaeufer-initiierter; 0 Zuschlag
  C  Ask (Kauf) bzw. Bid (Verkauf) laut BBO-Strom zum Zeitpunkt E (Groesse >= 1)
Bias in Ticks: Kauf (X - C_ask), Verkauf (C_bid - X); positiv = Modell rechnet teurer als die Wirklichkeit.

Befund: Der BBO-Strom der Bridge ist ausgeduennt/verzoegert (nur ~20-40 % der Burst-Erst-Trades am Touch, Quote-Spread
~0,7 Ticks breiter als der effektive Spread). C taugt daher NICHT als Einzelfill-Wahrheit. Hauptschaetzer ist deshalb
handelsbasiert (unabhaengig vom BBO): effektiver Spread nach Roll (1984) + Bounce, Anteil gleichseitiger Erst-Trades nach E
(-> bias_A_tradebased) und Kosten gegen den (verrauschten, aber im Mittel unverzerrten) Mid minus halben effektiven Spread.

  python g26_costs.py measure [--out DIR]       Messung ueber CAPTURES -> g26_report.json
"""
from __future__ import annotations

import argparse
import json
import os
import sys
from datetime import datetime, timezone
from zoneinfo import ZoneInfo

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

TICK = 0.25
NS = 10 ** 9
ET = ZoneInfo("America/New_York")
CAPTURE_ROOT = os.environ.get("FOB_ATAS_CAPTURE", "D:/FOB-Forward/atas-capture")
CAPTURES = ["20261221-055153/source-7.ndjson", "20261222-181441/source-1.ndjson", "20261222-202736/source-1.ndjson",
            "20261222-204346/source-1.ndjson", "20261222-210948/source-1.ndjson", "20261222-222232/source-9.ndjson",
            "20261223-094320/source-1.ndjson"]
OUT = os.environ.get("FOB_G26_OUT", os.path.join(os.environ.get("FOB_RESEARCH_STATE", "A:/FOB-Data/_state/research"), "g26"))
LATS_MS = (100, 250)
N_RANDOM = 20000
SEED = 26
EVENT_TICKS = 12          # schnelle Bewegung: |Preis - Preis vor 30 s| >= 12 Ticks (X03-aehnlich, vereinfacht)
EVENT_COOLDOWN_S = 60
RT_HOLD_S = 120


# --------------------------------------------------------------------------------------------- Einlesen
def _ns(ts: list[str]) -> np.ndarray:
    return np.array([s.rstrip("Z") for s in ts], dtype="datetime64[ns]").astype(np.int64)


def parse_lines(lines) -> dict:
    """Trades und BBO aus atas-live-1-Zeilen (Iterator). Andere Typen werden ohne JSON-Parse uebersprungen."""
    tr_seq, tr_t, tr_p, tr_v, tr_d = [], [], [], [], []
    bb_seq, bb_t, bb_side, bb_p, bb_v = [], [], [], [], []
    hello = None; broken = 0
    for ln in lines:
        is_tr = '"type":"trade"' in ln; is_bb = (not is_tr) and '"type":"bbo"' in ln
        if not (is_tr or is_bb or (hello is None and '"type":"hello"' in ln)):
            continue
        try:
            o = json.loads(ln)
        except json.JSONDecodeError:                      # abgeschnittene letzte Zeile einer abgebrochenen Aufnahme
            broken += 1; continue
        if is_tr:
            tr_seq.append(o["seq"]); tr_t.append(o["t"]); tr_p.append(round(o["p"] / TICK)); tr_v.append(o["v"])
            tr_d.append(1 if o["d"] == "Buy" else (-1 if o["d"] == "Sell" else 0))
        elif is_bb:
            bb_seq.append(o["seq"]); bb_t.append(o["t"]); bb_side.append(1 if o["side"] == "Ask" else -1)
            bb_p.append(round(o["p"] / TICK)); bb_v.append(o["v"])
        else:
            hello = o
    tr = {"seq": np.array(tr_seq, np.int64), "t": _ns(tr_t) if tr_t else np.array([], np.int64), "p": np.array(tr_p, np.int64),
          "v": np.array(tr_v, np.int64), "d": np.array(tr_d, np.int64)}
    bb = {"seq": np.array(bb_seq, np.int64), "t": _ns(bb_t) if bb_t else np.array([], np.int64), "side": np.array(bb_side, np.int64),
          "p": np.array(bb_p, np.int64), "v": np.array(bb_v, np.int64)}
    return {"hello": hello, "trades": tr, "bbo": bb, "brokenLines": broken}


def order_by_seq(x: dict) -> dict:
    o = np.argsort(x["seq"], kind="stable")
    return {k: v[o] for k, v in x.items()}


# --------------------------------------------------------------------------------------------- Quote-Zustand
class Quotes:
    """Bester Bid/Ask je Zeitpunkt aus BBO-Ereignissen (nach seq geordnet; Zeit monoton gemacht)."""

    def __init__(self, bb: dict):
        bb = order_by_seq(bb)
        self.t_raw = bb["t"]
        t = np.maximum.accumulate(bb["t"]) if len(bb["t"]) else bb["t"]
        self.t = t
        n = len(t)
        bid = np.full(n, -1, np.int64); ask = np.full(n, -1, np.int64); bv = np.zeros(n, np.int64); av = np.zeros(n, np.int64)
        cb = ca = -1; cbv = cav = 0
        for i in range(n):
            if bb["side"][i] > 0:
                ca = bb["p"][i]; cav = bb["v"][i]
            else:
                cb = bb["p"][i]; cbv = bb["v"][i]
            bid[i] = cb; ask[i] = ca; bv[i] = cbv; av[i] = cav
        self.bid, self.ask, self.bv, self.av, self.seq = bid, ask, bv, av, bb["seq"]

    def at_time(self, E: np.ndarray):
        """Zustand nach dem letzten BBO-Ereignis mit t <= E (vektorisiert). -1, wenn noch keins."""
        k = np.searchsorted(self.t, E, "right") - 1
        ok = k >= 0
        kk = np.where(ok, k, 0)
        return (np.where(ok, self.bid[kk], -1), np.where(ok, self.ask[kk], -1), np.where(ok, self.bv[kk], 0), np.where(ok, self.av[kk], 0))

    def at_seq(self, s: np.ndarray):
        k = np.searchsorted(self.seq, s, "left") - 1
        ok = k >= 0
        kk = np.where(ok, k, 0)
        return np.where(ok, self.bid[kk], -1), np.where(ok, self.ask[kk], -1)


# --------------------------------------------------------------------------------------------- Modelle
def next_trade_idx(tt: np.ndarray, E: np.ndarray) -> np.ndarray:
    return np.searchsorted(tt, E, "left")


def fill_A(tr: dict, E: np.ndarray, side: np.ndarray) -> np.ndarray:
    """fastexec: erster Trade mit t >= E, plus 1 Tick gegen uns. -1 (ungueltig), wenn kein Trade folgt."""
    k = next_trade_idx(tr["t"], E)
    ok = k < len(tr["t"])
    return np.where(ok, tr["p"][np.minimum(k, len(tr["p"]) - 1)] + side, -10 ** 9)


def fill_B(tr: dict, E: np.ndarray, side: np.ndarray) -> np.ndarray:
    """Aggressorbewusst: Kauf = erster Kaeufer-Trade mit t >= E, Verkauf = erster Verkaeufer-Trade; ohne Zuschlag."""
    out = np.full(len(E), -10 ** 9, np.int64)
    for s in (1, -1):
        m = tr["d"] == s
        ts, ps = tr["t"][m], tr["p"][m]
        sel = side == s
        k = np.searchsorted(ts, E[sel], "left")
        ok = k < len(ts)
        out[np.flatnonzero(sel)[ok]] = ps[k[ok]]
    return out


def fill_C(q: Quotes, E: np.ndarray, side: np.ndarray):
    bid, ask, bv, av = q.at_time(E)
    px = np.where(side > 0, ask, bid)
    ok = (bid > 0) & (ask > 0) & (ask > bid) & np.where(side > 0, av >= 1, bv >= 1)
    return px, ok, bid, ask


def bias(fill: np.ndarray, truth: np.ndarray, side: np.ndarray) -> np.ndarray:
    return (fill - truth) * side            # Ticks, positiv = Modell teurer als Wahrheit


def dist(x: np.ndarray) -> dict:
    x = np.asarray(x, float)
    if not len(x):
        return {"n": 0}
    return {"n": int(len(x)), "mean": round(float(x.mean()), 4), "median": round(float(np.median(x)), 4),
            "p10": round(float(np.percentile(x, 10)), 3), "p90": round(float(np.percentile(x, 90)), 3),
            "p99": round(float(np.percentile(x, 99)), 3), "shareZero": round(float(np.mean(x == 0)), 4),
            "sharePos": round(float(np.mean(x > 0)), 4), "shareNeg": round(float(np.mean(x < 0)), 4)}


# --------------------------------------------------------------------------------------------- Sitzung
def is_rth(t_ns: np.ndarray) -> np.ndarray:
    out = np.zeros(len(t_ns), bool)
    for i, x in enumerate(t_ns):
        d = datetime.fromtimestamp(int(x) / NS, timezone.utc).astimezone(ET)
        m = d.hour * 60 + d.minute
        out[i] = d.weekday() < 5 and 570 <= m < 960
    return out


def rth_mask_fast(t_ns: np.ndarray) -> np.ndarray:
    """RTH 09:30-16:00 ET; Dezember = UTC-5 (keine Sommerzeit im Messfenster, geprueft in measure)."""
    loc = (t_ns // NS - 5 * 3600) % 86400
    m = loc // 60
    return (m >= 570) & (m < 960)


# --------------------------------------------------------------------------------------------- Messung je Datei
def consistency(tr: dict, q: Quotes) -> dict:
    """Plausibilitaet: Kaeufer-Trades am/über Ask, Verkaeufer-Trades am/unter Bid (Zustand vor dem Trade, nach seq)."""
    bid, ask = q.at_seq(tr["seq"])
    ok = (bid > 0) & (ask > 0)
    b = (tr["d"] > 0) & ok; s = (tr["d"] < 0) & ok
    return {"trades": int(len(tr["p"])), "withQuote": int(ok.sum()),
            "buyAtAsk": round(float(np.mean(tr["p"][b] == ask[b])), 4) if b.any() else None,
            "buyAboveAsk": round(float(np.mean(tr["p"][b] > ask[b])), 4) if b.any() else None,
            "buyBelowAsk": round(float(np.mean(tr["p"][b] < ask[b])), 4) if b.any() else None,
            "sellAtBid": round(float(np.mean(tr["p"][s] == bid[s])), 4) if s.any() else None,
            "sellBelowBid": round(float(np.mean(tr["p"][s] < bid[s])), 4) if s.any() else None,
            "sellAboveBid": round(float(np.mean(tr["p"][s] > bid[s])), 4) if s.any() else None,
            "crossedOrLocked": round(float(np.mean(ask[ok] <= bid[ok])), 5) if ok.any() else None,
            "unknownAggressor": int((tr["d"] == 0).sum())}


def burst_first(tr: dict) -> np.ndarray:
    """Erster Trade je 'Burst' (gleicher Zeitstempel und gleicher Aggressor = ein Sweep ueber mehrere Preisstufen)."""
    t, d = tr["t"], tr["d"]
    if not len(t):
        return np.zeros(0, bool)
    return np.r_[True, (t[1:] != t[:-1]) | (d[1:] != d[:-1])]


def first_of_burst_at_touch(tr: dict, q: Quotes) -> dict:
    """Wie consistency, aber nur erster Trade je Burst gegen die letzte Quote strikt VOR dem Trade (Zeitsuche)."""
    f = burst_first(tr)
    bid, ask, _, _ = q.at_time(tr["t"][f] - 1)
    d, p = tr["d"][f], tr["p"][f]
    ok = (bid > 0) & (ask > 0) & (d != 0)
    x = np.where(d > 0, p - ask, bid - p)[ok]               # 0 = am Touch, >0 = jenseits, <0 = innerhalb/gegen Quote
    return {"bursts": int(f.sum()), "atTouch": round(float(np.mean(x == 0)), 4), "beyond": round(float(np.mean(x > 0)), 4),
            "inside": round(float(np.mean(x < 0)), 4), "quotedSpreadMean": round(float(np.mean((ask - bid)[ok])), 3)}


def trade_spread_parts(tr: dict, mask: np.ndarray) -> dict:
    """Bausteine fuer effektiven Spread aus Trades allein (erster Trade je Burst, innerhalb mask):
    Roll (1984): s = 2*sqrt(-cov(dp_t, dp_t-1)); Bounce: Kurs-Differenz Kaeufer minus Verkaeufer bei Seitenwechsel <= 50 ms."""
    f = burst_first(tr) & mask
    t, p, d = tr["t"][f], tr["p"][f].astype(float), tr["d"][f]
    dp = np.diff(p)
    flip = (d[1:] != d[:-1]) & ((t[1:] - t[:-1]) <= 50_000_000) & (d[1:] != 0) & (d[:-1] != 0)
    bnc = np.where(d[1:] > 0, p[1:] - p[:-1], p[:-1] - p[1:])[flip]
    return {"dp0": dp[1:], "dp1": dp[:-1], "bounce": bnc}


def roll_spread(dp0: np.ndarray, dp1: np.ndarray) -> float:
    if len(dp0) < 3:
        return float("nan")
    c = float(np.mean((dp0 - dp0.mean()) * (dp1 - dp1.mean())))
    return 2.0 * float(np.sqrt(-c)) if c < 0 else float("nan")


def same_side_first(tr: dict, T: np.ndarray, side: np.ndarray, lat_ms: int) -> np.ndarray:
    """1.0, wenn der erste Trade mit t >= T + Latenz ein Aggressor auf UNSERER Seite ist (dann liegt er am Touch, den wir zahlen)."""
    E = T + lat_ms * 1_000_000
    k = next_trade_idx(tr["t"], E)
    ok = k < len(tr["t"])
    out = np.full(len(T), np.nan)
    out[ok] = (tr["d"][k[ok]] == side[ok]).astype(float)
    return out


def bias_A_tradebased(q_same: float, s_eff: float) -> float:
    """Erwarteter Bias von A gegen die wahre Gegenseite: A = erster Trade + 1 Tick. Liegt der erste Trade auf unserer Seite
    (Anteil q), ist er der wahre Touch -> Bias +1; sonst liegt er eine Spreadbreite guenstiger -> Bias 1 - s_eff."""
    return 1.0 - (1.0 - q_same) * s_eff


def sample_times(tr: dict, n: int, rng) -> np.ndarray:
    """Gleichverteilte Zeiten in der Aufnahme, nur wo innerhalb von 5 s ein Trade folgt (keine Luecken/Pausen)."""
    t0, t1 = int(tr["t"][0]), int(tr["t"][-1]) - 10 * NS
    T = np.sort(rng.integers(t0, t1, size=n * 2))
    k = np.searchsorted(tr["t"], T, "left")
    ok = (k < len(tr["t"])) & (tr["t"][np.minimum(k, len(tr["t"]) - 1)] - T <= 5 * NS)
    return T[ok][:n]


def event_times(tr: dict) -> tuple[np.ndarray, np.ndarray]:
    """Schnelle Bewegungen: |p_k - p(t_k - 30 s)| >= EVENT_TICKS, erster Trade der Bedingung, 60 s Sperre. (Zeit, Richtung)."""
    t, p = tr["t"], tr["p"]
    j = np.searchsorted(t, t - 30 * NS, "right") - 1
    ok = j >= 0
    r = np.where(ok, p - p[np.maximum(j, 0)], 0)
    cand = np.flatnonzero(np.abs(r) >= EVENT_TICKS)
    Ts, Ds = [], []; last = None
    for k in cand:
        if last is None or int(t[k]) - last >= EVENT_COOLDOWN_S * NS:
            Ts.append(t[k]); Ds.append(int(np.sign(r[k]))); last = int(t[k])
    return np.array(Ts, np.int64), np.array(Ds, np.int64)


def measure_side(tr, q, T, side, lat_ms):
    E = T + lat_ms * 1_000_000
    a = fill_A(tr, E, side); b = fill_B(tr, E, side); c, okc, bid, ask = fill_C(q, E, side)
    ok = okc & (a > -10 ** 8) & (b > -10 ** 8)
    mid2 = bid + ask                                     # doppelter Mid in Ticks (ganzzahlig)
    return {"A": bias(a, c, side)[ok], "B": bias(b, c, side)[ok], "spread": (ask - bid)[ok],
            "Amid": ((2 * a - mid2) * side)[ok] / 2.0, "Bmid": ((2 * b - mid2) * side)[ok] / 2.0, "Cmid": ((2 * c - mid2) * side)[ok] / 2.0,
            "T": T[ok], "side": side[ok], "ok": ok}


def round_turn(tr, q, T, side, lat_ms):
    """Einstieg bei T (Seite side), Ausstieg bei T + RT_HOLD_S (Gegenseite). Kosten gegen Mid in Ticks, je Modell."""
    e = measure_side(tr, q, T, side, lat_ms)
    x = measure_side(tr, q, T + RT_HOLD_S * NS, -side, lat_ms)
    ok = e["ok"] & x["ok"]
    out = {}
    ent = {m: np.full(len(T), np.nan) for m in ("A", "B", "C")}; ext = {m: np.full(len(T), np.nan) for m in ("A", "B", "C")}
    for m in ("A", "B", "C"):
        ent[m][e["ok"]] = e[m + "mid"]; ext[m][x["ok"]] = x[m + "mid"]
        out[m] = (ent[m] + ext[m])[ok]
    return out


def measure_file(path: str, rng) -> dict:
    with open(path, encoding="utf-8") as fh:
        d = parse_lines(fh)
    tr = order_by_seq(d["trades"]); q = Quotes(d["bbo"])
    tmono = bool(np.all(np.diff(tr["t"]) >= 0))
    if not tmono:                                         # fuer Zeitsuche monoton machen (Abweichungen berichtet)
        tr["t"] = np.maximum.accumulate(tr["t"])
    res = {"file": os.path.relpath(path, CAPTURE_ROOT).replace("\\", "/"), "instrument": (d["hello"] or {}).get("instrument"),
           "tickSize": (d["hello"] or {}).get("tickSize"), "startedUtc": (d["hello"] or {}).get("startedUtc"),
           "firstTrade": str(np.datetime64(int(tr["t"][0]), "ns")), "lastTrade": str(np.datetime64(int(tr["t"][-1]), "ns")),
           "bboEvents": int(len(q.t)), "tradeTimeMonotoneBySeq": tmono, "brokenLines": d["brokenLines"],
           "bboTimeNonMonotone": int(np.sum(np.diff(q.t_raw) < 0)) if len(q.t_raw) > 1 else 0,
           "consistency": consistency(tr, q), "firstOfBurst": first_of_burst_at_touch(tr, q)}
    rth_tr = rth_mask_fast(tr["t"])
    res["spreadParts"] = {"RTH": trade_spread_parts(tr, rth_tr), "NIGHT": trade_spread_parts(tr, ~rth_tr)}
    T = sample_times(tr, N_RANDOM, rng); side = np.where(rng.random(len(T)) < 0.5, 1, -1)
    res["random"] = {}
    for lat in LATS_MS:
        m = measure_side(tr, q, T, side, lat)
        res["random"][lat] = {k: m[k] for k in ("A", "B", "spread", "Amid", "Bmid", "Cmid", "T", "side")}
        b, a, bv, av = q.at_time(m["T"] + lat * 1_000_000)
        res["random"][lat]["bidSize"] = bv; res["random"][lat]["askSize"] = av
        res["random"][lat]["same"] = same_side_first(tr, m["T"], m["side"], lat)
    Te, De = event_times(tr)
    res["events"] = {}
    for lat in LATS_MS:
        res["events"][lat] = {"cont": measure_side(tr, q, Te, De, lat), "rev": measure_side(tr, q, Te, -De, lat)}
        for w in ("cont", "rev"):
            e = res["events"][lat][w]
            e["same"] = same_side_first(tr, e["T"], e["side"], lat)
    res["roundTurn"] = {lat: round_turn(tr, q, T, side, lat) for lat in LATS_MS}
    return res


# --------------------------------------------------------------------------------------------- Zusammenfassung
def summarize(files: list[dict], fee_side_usd: float, tick_value: float) -> dict:
    rep = {"files": [{k: f[k] for k in ("file", "instrument", "tickSize", "startedUtc", "firstTrade", "lastTrade", "bboEvents",
                                         "tradeTimeMonotoneBySeq", "brokenLines", "bboTimeNonMonotone", "consistency",
                                         "firstOfBurst")} for f in files]}
    for lat in LATS_MS:
        blk = {}
        for sess in ("RTH", "NIGHT", "ALL"):
            cat = {k: [] for k in ("A", "B", "spread", "Amid", "Bmid", "Cmid", "bidSize", "askSize")}
            for f in files:
                r = f["random"][lat]; m = rth_mask_fast(r["T"])
                sel = m if sess == "RTH" else (~m if sess == "NIGHT" else np.ones(len(m), bool))
                for k in cat:
                    cat[k].append(np.asarray(r[k])[sel])
            c = {k: np.concatenate(v) if v else np.array([]) for k, v in cat.items()}
            ev = {"cont": {"A": [], "B": [], "spread": []}, "rev": {"A": [], "B": [], "spread": []}}
            for f in files:
                for w in ("cont", "rev"):
                    e = f["events"][lat][w]; m = rth_mask_fast(e["T"])
                    sel = m if sess == "RTH" else (~m if sess == "NIGHT" else np.ones(len(m), bool))
                    for k in ("A", "B", "spread"):
                        ev[w][k].append(np.asarray(e[k])[sel])
            rt = {mm: np.concatenate([f["roundTurn"][lat][mm] for f in files]) for mm in ("A", "B", "C")}
            blk[sess] = {"random": {"biasA": dist(c["A"]), "biasB": dist(c["B"]), "spreadTicks": dist(c["spread"]),
                                    "costVsMidA": dist(c["Amid"]), "costVsMidB": dist(c["Bmid"]), "costVsMidC": dist(c["Cmid"]),
                                    "topBidSize": dist(c["bidSize"]), "topAskSize": dist(c["askSize"])},
                         "events": {w: {"biasA": dist(np.concatenate(ev[w]["A"])), "biasB": dist(np.concatenate(ev[w]["B"])),
                                        "spreadTicks": dist(np.concatenate(ev[w]["spread"]))} for w in ev}}
            # Handelsbasierte Wahrheit (unabhaengig vom BBO-Strom)
            if sess != "ALL":
                parts = [f["spreadParts"][sess] for f in files]
                dp0 = np.concatenate([x["dp0"] for x in parts]); dp1 = np.concatenate([x["dp1"] for x in parts])
                bnc = np.concatenate([x["bounce"] for x in parts])
                s_eff = roll_spread(dp0, dp1)
                same_r = np.concatenate([np.asarray(f["random"][lat]["same"])[
                    (rth_mask_fast(f["random"][lat]["T"]) if sess == "RTH" else ~rth_mask_fast(f["random"][lat]["T"]))] for f in files])
                qs = {"random": float(np.nanmean(same_r))}
                for w in ("cont", "rev"):
                    arr = [np.asarray(f["events"][lat][w]["same"])[(rth_mask_fast(f["events"][lat][w]["T"]) if sess == "RTH"
                                                                    else ~rth_mask_fast(f["events"][lat][w]["T"]))] for f in files]
                    arr = np.concatenate(arr) if arr else np.array([])
                    qs[w] = float(np.nanmean(arr)) if len(arr) else float("nan")
                    qs[w + "N"] = int(np.sum(~np.isnan(arr)))
                half = s_eff / 2.0
                blk[sess]["tradeBased"] = {
                    "effSpreadRollTicks": round(s_eff, 4), "bounceMeanTicks": round(float(bnc.mean()), 4), "bounceN": int(len(bnc)),
                    "bounceShares": {str(k): round(float(np.mean(bnc == k)), 4) for k in (0, 1, 2, 3)},
                    "qSameSide": {k: (round(v, 4) if isinstance(v, float) else v) for k, v in qs.items()},
                    "biasA_aggressorMethod": {w: round(bias_A_tradebased(qs[w], s_eff), 4) for w in ("random", "cont", "rev")},
                    "biasA_midMethod": round(float(np.mean(c["Amid"])) - half, 4),
                    "biasB_midMethod": round(float(np.mean(c["Bmid"])) - half, 4),
                    "biasC_midMethod": round(float(np.mean(c["Cmid"])) - half, 4),
                    "C_RT_ticks_true": round(2 * half + 2 * fee_side_usd / tick_value, 4),
                    "C_RT_usd_true": round(2 * half * tick_value + 2 * fee_side_usd, 4)}
            if sess == "ALL":
                blk[sess]["roundTurnVsMidTicks"] = {mm: dist(rt[mm]) for mm in rt}
                blk[sess]["C_RT_usd"] = {mm: round(float(np.nanmean(rt[mm])) * tick_value + 2 * fee_side_usd, 4) for mm in rt}
                blk[sess]["C_RT_ticks"] = {mm: round(float(np.nanmean(rt[mm])) + 2 * fee_side_usd / tick_value, 4) for mm in rt}
        rep[f"lat{lat}ms"] = blk
    return rep


def cmd_measure(a) -> int:
    import batch1m as b6
    import research_register as rr
    import resource_guard as rgd
    tv, fee = b6._cost()
    rng = np.random.default_rng(SEED); files = []
    with rgd.ResearchGuard("g26-costs", "G26 Kostenmodell gegen BBO (nur lesen)") as g:
        for rel in CAPTURES:
            path = os.path.join(CAPTURE_ROOT, rel)
            g.check()
            day = os.path.basename(os.path.dirname(rel))[:8]
            rr.check_use(f"{day[:4]}-{day[4:6]}-{day[6:]}", f"{day[:4]}-{day[4:6]}-{day[6:]}", "qa")
            print(f"lese {rel} ({os.path.getsize(path) / 1e6:.0f} MB)", flush=True)
            files.append(measure_file(path, rng))
    rep = summarize(files, fee, tv)
    rep["meta"] = {"latenciesMs": list(LATS_MS), "nRandomPerFile": N_RANDOM, "seed": SEED, "eventTicks": EVENT_TICKS,
                   "roundTurnHoldS": RT_HOLD_S, "tickValue": tv, "feePerSide": fee, "source": "ATAS Live Bridge (atas-live-1), MNQH7",
                   "createdUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")}
    os.makedirs(a.out, exist_ok=True)
    with open(os.path.join(a.out, "g26_report.json"), "w", encoding="utf-8") as fh:
        json.dump(rep, fh, indent=1, default=float)
    print(json.dumps({k: v for k, v in rep.items() if k.startswith("lat")}, indent=1, default=float)[:6000])
    return 0


def rth_mask_day(t_ns: np.ndarray, day: str) -> np.ndarray:
    """RTH 09:30-16:00 ET fuer einen Kalendertag (Offset ET zur Tagesmitte, beruecksichtigt Sommerzeit)."""
    off = datetime.fromisoformat(day + "T12:00:00").replace(tzinfo=ET).utcoffset().total_seconds()
    loc = (t_ns // NS + int(off)) % 86400
    m = loc // 60
    return (m >= 570) & (m < 960)


def hist_day(tr: dict, day: str, rng, n_random: int = 5000, lat_ms: int = 100) -> dict:
    """Handelsbasierte Schaetzer fuer einen historischen Tag (nur RTH-Trades; keine BBO noetig)."""
    m = rth_mask_day(tr["t"], day)
    sub = {k: v[m] for k, v in tr.items()}
    if len(sub["t"]) < 1000:
        return {"day": day, "skipped": "zu wenige RTH-Trades"}
    parts = trade_spread_parts(sub, np.ones(len(sub["t"]), bool))
    T = sample_times(sub, n_random, rng); side = np.where(rng.random(len(T)) < 0.5, 1, -1)
    q = float(np.nanmean(same_side_first(sub, T, side, lat_ms)))
    Te, De = event_times(sub)
    qc = same_side_first(sub, Te, De, lat_ms); qr = same_side_first(sub, Te, -De, lat_ms)
    s = roll_spread(parts["dp0"], parts["dp1"])
    return {"day": day, "rthTrades": int(len(sub["t"])), "roll": round(s, 4), "bounce": round(float(parts["bounce"].mean()), 4),
            "bounceN": int(len(parts["bounce"])), "qRandom": round(q, 4), "biasA": round(bias_A_tradebased(q, s), 4),
            "events": int(len(Te)), "qContSum": float(np.nansum(qc)), "qRevSum": float(np.nansum(qr)),
            "qContN": int(np.sum(~np.isnan(qc))), "qRevN": int(np.sum(~np.isnan(qr)))}


def cmd_hist(a) -> int:
    """Stabilitaet der handelsbasierten Schaetzer auf historischen DEV-Tagen (erster Handelstag je Monat). Zweck 'descriptive'."""
    import batch1m as b6
    import bars1m
    import research_register as rr
    import resource_guard as rgd
    days = b6.cache_days(a.start, a.end)
    pick, seen = [], set()
    for d in days:
        if d[:7] not in seen:
            seen.add(d[:7]); pick.append(d)
    rng = np.random.default_rng(SEED); rows = []
    with rgd.ResearchGuard("g26-hist", "G26 handelsbasierte Kostenschaetzer historisch (nur lesen)") as g:
        for day in pick:
            rr.check_use(day, day, "descriptive")
            g.check()
            tb = g.read_day(bars1m.src_path(day), ["timestamp_utc", "price_ticks", "side"])
            t = tb.column("timestamp_utc").cast("int64").to_numpy(); o = np.argsort(t, kind="stable")
            tr = {"t": t[o], "p": tb.column("price_ticks").to_numpy().astype(np.int64)[o], "d": tb.column("side").to_numpy().astype(np.int64)[o]}
            del tb
            r = hist_day(tr, day, rng); rows.append(r); del tr
            print(json.dumps(r), flush=True)
    by_year = {}
    for r in rows:
        if "roll" not in r:
            continue
        y = by_year.setdefault(r["day"][:4], {"days": 0, "roll": [], "bounce": [], "qRandom": [], "biasA": [], "qc": [0.0, 0], "qr": [0.0, 0]})
        y["days"] += 1
        for k in ("roll", "bounce", "qRandom", "biasA"):
            y[k].append(r[k])
        y["qc"][0] += r["qContSum"]; y["qc"][1] += r["qContN"]; y["qr"][0] += r["qRevSum"]; y["qr"][1] += r["qRevN"]
    summ = {}
    for yr, y in sorted(by_year.items()):
        s = float(np.mean(y["roll"]))
        qc = y["qc"][0] / y["qc"][1] if y["qc"][1] else float("nan"); qr = y["qr"][0] / y["qr"][1] if y["qr"][1] else float("nan")
        summ[yr] = {"days": y["days"], "rollMean": round(s, 4), "rollMin": round(float(np.min(y["roll"])), 4),
                    "rollMax": round(float(np.max(y["roll"])), 4), "bounceMean": round(float(np.mean(y["bounce"])), 4),
                    "qRandom": round(float(np.mean(y["qRandom"])), 4), "biasA_random": round(float(np.mean(y["biasA"])), 4),
                    "qCont": round(qc, 4), "qContN": y["qc"][1], "biasA_cont": round(bias_A_tradebased(qc, s), 4),
                    "qRev": round(qr, 4), "qRevN": y["qr"][1], "biasA_rev": round(bias_A_tradebased(qr, s), 4)}
    out = {"block": "DEV", "purpose": "descriptive", "selection": "erster Handelstag je Monat", "latencyMs": 100, "session": "RTH",
           "days": rows, "byYear": summ, "createdUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")}
    os.makedirs(a.out, exist_ok=True)
    with open(os.path.join(a.out, "g26_hist.json"), "w", encoding="utf-8") as fh:
        json.dump(out, fh, indent=1)
    print(json.dumps(summ, indent=1))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    m = sub.add_parser("measure"); m.add_argument("--out", default=OUT)
    h = sub.add_parser("hist"); h.add_argument("--out", default=OUT)
    h.add_argument("--start", default="2021-01-04"); h.add_argument("--end", default="2024-06-28")
    a = ap.parse_args(argv)
    return {"measure": cmd_measure, "hist": cmd_hist}[a.cmd](a)


if __name__ == "__main__":
    raise SystemExit(main())
