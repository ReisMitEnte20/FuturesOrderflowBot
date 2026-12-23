"""PULSE GLOBAL v1.0 - Signal-Durchlauf je Handelstag fuer alle registrierten Varianten (Spezifikation eingefroren).

process_day(day, price, volume, side, ts, hist, spec) -> {variante: [(trade_index, tickengine.Signal), ...]}
  * jede Entscheidung bei Trade k nutzt nur Trades <= k und Vortage (hist); Kerzenschluesse sind erst beim Bruchtrade
    bekannt. Vektorisierte Vorberechnungen sind kausal (kumulierte Summen, rollierende Fenster). Pruefung: Prefix-Test.
  * Kandidaten werden unabhaengig von offenen Positionen erzeugt; der Ausfuehrer (fastexec/tickengine) ignoriert
    Signale, solange eine Position oder ein Auftrag offen ist - wie im Live-Betrieb.
History.update(...) uebernimmt einen abgeschlossenen Tag (Vortagslevel, Referenzverteilungen) - erst NACH dem Tag.

Umsetzungsdetails, die die Spezifikation offen laesst (vor jedem Ergebnis festgelegt, im Bericht genannt):
  * Quantile: lineare Interpolation (numpy-Standard).
  * Rohhoch/-tief einer Kerze: alle ihre Trades plus Bruchtrade (Docht nach RANGEXV R6), ungerastert.
  * POI-"Ausbruch" (RETEST): Vorkerze schliesst jenseits der Zone auf der Gegenseite, Kerze schliesst jenseits in d.
  * 5-min-Struktur ohne bestaetigtes Pivot -> ungueltig (fail-closed).
  * FLOW-Vorzeichenmodell: exponentiell gewichtete kleinste Quadrate (lambda 0,9999 je Trade), Koeffizienten alle
    1.000 Trades aus den Summen bis zum Blockbeginn (nur Vergangenheit); Referenz |U| je Sekunde aus 20 Vortagen.
"""
from __future__ import annotations

import math
import os
import sys
from collections import deque
from datetime import date, time, timedelta

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import globex  # noqa: E402
import rangexv as rx  # noqa: E402
import tickengine as te  # noqa: E402

NS = 1_000_000_000
BUCKET_NS = 30 * 60 * NS
RETEST_VARIANTS = [f"{t}{d}" for t in ("T1", "T2") for d in ("D0", "D1", "D2", "D2P", "D3", "D4")]


# --------------------------------------------------------------------------------------------- Zeit / Kalender
def day_times(day: str) -> dict:
    d = date.fromisoformat(day)
    s = globex.session(d)
    u = lambda hh, mm: int(globex.to_utc(d, time(hh, mm)).timestamp()) * NS   # noqa: E731  (ET-Uhrzeiten des Tages)
    out = {"start": int(s.start_utc.timestamp()) * NS if s.start_utc else None,
           "switch": u(9, 30), "or_end": u(9, 45), "rth_end": u(16, 0),
           "last_entry": u(15, 25), "flat": u(15, 40)}
    if s.kind == "EARLY" and s.end_utc is not None:
        end = int(s.end_utc.timestamp()) * NS
        out["last_entry"] = min(out["last_entry"], end - 15 * 60 * NS)
        out["flat"] = min(out["flat"], end - 5 * 60 * NS)
        out["rth_end"] = min(out["rth_end"], end)
    return out


def bucket_of(ts_ns: int, start_ns: int) -> int:
    return int((ts_ns - start_ns) // BUCKET_NS)


# --------------------------------------------------------------------------------------------- Vortags-Historie
class History:
    def __init__(self, days: int = 20):
        self.n = days
        self.levels: dict = {}                       # Level fuer den NAECHSTEN Tag
        self.speed = deque(maxlen=days)              # je Tag {bucket: [v,...]}
        self.ev_hist = deque(maxlen=days)            # je Tag {bucket: np.bincount}
        self.flow_ref = deque(maxlen=days)           # je Tag {bucket: np.array |U| je Sekunde}
        self.flow_S = np.zeros((8, 8)); self.flow_b = np.zeros(8)
        self.prev_front = None
        self.days_seen = 0

    def ref_days(self) -> int:
        return len(self.speed)

    def update(self, day: str, p, v, sd, t, tm: dict, today: dict) -> None:
        """Nach Tagesende: Level fuer morgen + Referenzen."""
        rth = (t >= tm["switch"]) & (t < tm["rth_end"])
        lv = {}
        if p.size:
            lv["PSH"], lv["PSL"] = int(p.max()), int(p.min())
        if rth.any():
            pr, vr = p[rth], v[rth]
            lv["PDH"], lv["PDL"] = int(pr.max()), int(pr.min())
            lo = int(pr.min()); prof = np.bincount(pr - lo, weights=vr).astype(np.float64)
            poc = int(np.argmax(prof)); lv["NYPOC"] = lo + poc
            # Value Area 70 %: von POC aus die groessere Nachbarseite zuerst
            tot = prof.sum(); a = b = poc; acc = prof[poc]
            while acc < 0.70 * tot and (a > 0 or b < len(prof) - 1):
                up = prof[b + 1] if b < len(prof) - 1 else -1; dn = prof[a - 1] if a > 0 else -1
                if up >= dn:
                    b += 1; acc += prof[b]
                else:
                    a -= 1; acc += prof[a]
            lv["VAH"], lv["VAL"] = lo + b, lo + a
            k = 4; sm = np.convolve(prof, np.ones(2 * k + 1) / (2 * k + 1), mode="same"); mu = sm.mean()
            mx = [i for i in range(1, len(sm) - 1) if sm[i] >= sm[i - 1] and sm[i] > sm[i + 1] and sm[i] >= 1.5 * mu]
            mn = [i for i in range(1, len(sm) - 1) if sm[i] <= sm[i - 1] and sm[i] < sm[i + 1] and sm[i] <= 0.5 * mu]
            lv["HVN"] = [lo + i for i in sorted(mx, key=lambda i: -sm[i])[:5]]
            lv["LVN"] = [lo + i for i in sorted(mn, key=lambda i: sm[i])[:5]]
        self.levels = lv
        self.speed.append(today.get("speed", {}))
        self.ev_hist.append(today.get("ev", {}))
        self.flow_ref.append(today.get("flowref", {}))
        if "flowS" in today:
            self.flow_S, self.flow_b = today["flowS"], today["flowb"]
        self.days_seen += 1

    def speed_ref(self, b: int) -> list:
        out = []
        for d in self.speed:
            out += d.get(b, [])
        return out

    def ev_q(self, b: int, q: float) -> float | None:
        h = None
        for d in self.ev_hist:
            x = d.get(b)
            if x is None:
                continue
            h = x.copy() if h is None else (np.pad(h, (0, max(0, len(x) - len(h)))) + np.pad(x, (0, max(0, len(h) - len(x)))))
        if h is None or h.sum() == 0:
            return None
        c = np.cumsum(h) / h.sum()
        return float(np.searchsorted(c, q))

    def flow_q(self, b: int, q: float) -> float | None:
        xs = [d[b] for d in self.flow_ref if b in d and len(d[b])]
        if len(xs) < 10:
            return None
        return float(np.quantile(np.concatenate(xs), q))


# --------------------------------------------------------------------------------------------- Kerzenketten
class Chain:
    """Geschlossene Kerzen einer Scale mit Bekanntzeit (Index des Bruchtrades) und Rohhoch/-tief."""

    def __init__(self, p, v, sd, t, scale):
        bars = rx.build_session(p, v, sd, t, scale)
        n = len(p)
        self.scale = scale; self.R = 4 * scale
        self.bars = bars
        i0 = np.array([b.i0 for b in bars] + [n], dtype=np.int64)
        self.i0 = i0[:-1]
        self.kb = i0[1:].copy()                              # Bekanntzeit: Index des Bruchtrades (= i0 der Folgekerze)
        self.kb[-1] = n if bars and bars[-1].closed_by == "session_end" else self.kb[-1]
        self.closed = np.array([b.closed_by != "session_end" for b in bars], dtype=bool)
        self.dir = np.array([(b.c > b.o) - (b.c < b.o) for b in bars], dtype=np.int64)
        self.o = np.array([b.o for b in bars]); self.c = np.array([b.c for b in bars])
        self.delta = np.array([b.ask - b.bid for b in bars], dtype=np.int64); self.vol = np.array([b.v for b in bars])
        if len(bars):
            mx = np.maximum.reduceat(p, self.i0); mn = np.minimum.reduceat(p, self.i0)
            brk = np.where(self.kb < n, p[np.minimum(self.kb, n - 1)], mx)
            self.rh = np.maximum(mx, brk); self.rl = np.minimum(mn, np.where(self.kb < n, p[np.minimum(self.kb, n - 1)], mn))
        else:
            self.rh = self.rl = np.array([], dtype=np.int64)

    def open_bar_at(self, k: int) -> int:
        return int(np.searchsorted(self.i0, k, "right") - 1)

    def n_closed_known(self, k: int) -> int:
        return int(np.searchsorted(self.kb, k, "right"))


# --------------------------------------------------------------------------------------------- Hauptfunktion
def process_day(day: str, price, volume, side, ts, hist: History, spec: dict, roll_day: bool = False) -> tuple[dict, dict]:
    p = np.asarray(price, dtype=np.int64); v = np.asarray(volume, dtype=np.int64)
    sd = np.asarray(side, dtype=np.int64); t = np.asarray(ts, dtype=np.int64)
    n = len(p)
    out = {f"RETEST/{x}": [] for x in RETEST_VARIANTS}
    out.update({f"ABSORB/A{i}": [] for i in range(4)}); out.update({"IMPULSE/P": [], "SWEEP/P": [], "FLOW/P": []})
    today = {"speed": {}, "ev": {}, "flowref": {}}
    from collections import Counter
    dbg = Counter()                                              # Diagnosezaehler (keine Wirkung auf Signale)
    today["dbg"] = dbg
    if n < 50:
        return out, today
    tm = day_times(day)
    start = tm["start"] if tm["start"] is not None else int(t[0])
    sv = sd * v
    cs = np.concatenate(([0], np.cumsum(sv)))                     # cs[k+1] = Summe bis k
    cv = np.concatenate(([0], np.cumsum(v)))
    ch = {2: Chain(p, v, sd, t, 2), 4: Chain(p, v, sd, t, 4)}
    sw_idx = int(np.searchsorted(t, tm["switch"], "left"))
    gaps = np.nonzero(np.diff(t) > 60 * NS)[0] + 1                # Index des ersten Trades nach einer Luecke > 60 s
    le_idx = int(np.searchsorted(t, tm["last_entry"], "left"))
    com = spec["common"]; zone = com["poiZoneTicks"]

    def chain_at(k: int) -> Chain:
        return ch[2] if k < sw_idx else ch[4]

    def gap_between(a: int, b: int) -> bool:                     # Luecke > 60 s zwischen Trades a..b?
        j = np.searchsorted(gaps, a, "right")
        return j < len(gaps) and gaps[j] <= b

    def lock_ok(k: int) -> bool:
        c = chain_at(k)
        return c.n_closed_known(k) >= com["signalLockClosedBars"] and k < le_idx

    # ------------------------------------------------------------------ POI-Level (nur bekannte)
    lv_prev = {} if roll_day else dict(hist.levels)
    on_hi = int(p[:sw_idx].max()) if sw_idx > 0 else None; on_lo = int(p[:sw_idx].min()) if sw_idx > 0 else None
    or_idx = int(np.searchsorted(t, tm["or_end"], "left"))
    or_hi = int(p[sw_idx:or_idx].max()) if or_idx > sw_idx else None; or_lo = int(p[sw_idx:or_idx].min()) if or_idx > sw_idx else None
    pv = np.concatenate(([0], np.cumsum(p * v)))

    def levels_at(k: int) -> list[float]:
        """Level, die zu Trade k (Kerzenbeginn) bekannt sind."""
        ls = []
        for key in ("PDH", "PDL", "PSH", "PSL", "NYPOC", "VAH", "VAL"):
            if key in lv_prev:
                ls.append(lv_prev[key])
        ls += lv_prev.get("HVN", []) + lv_prev.get("LVN", [])
        if k >= sw_idx and on_hi is not None:
            ls += [on_hi, on_lo]
        if k >= or_idx and or_hi is not None:
            ls += [or_hi, or_lo]
        c = chain_at(k); b = c.open_bar_at(k)                    # VWAP: Stand bei Schluss der letzten geschlossenen Kerze
        if b >= 1:
            kk = int(c.i0[b])
            if cv[kk] > 0:
                ls.append(pv[kk] / cv[kk])
        return ls

    def contact(c: Chain, b: int, d: int, breakout: bool) -> bool:
        if b < 1:
            return False
        lvls = levels_at(int(c.i0[b]))
        for L in lvls:
            if c.rl[b] <= L + zone and c.rh[b] >= L - zone:
                if d > 0 and c.c[b - 1] > L + zone:
                    return True
                if d < 0 and c.c[b - 1] < L - zone:
                    return True
            if breakout:
                if d > 0 and c.c[b - 1] < L - zone and c.c[b] > L + zone:
                    return True
                if d < 0 and c.c[b - 1] > L + zone and c.c[b] < L - zone:
                    return True
        return False

    # ------------------------------------------------------------------ 5-min-Struktur
    m5 = (t - start) // (300 * NS)
    ub, first = np.unique(m5, return_index=True)
    hi5 = np.maximum.reduceat(p, first); lo5 = np.minimum.reduceat(p, first)
    piv_t, piv_kind, piv_px = [], [], []
    for j in range(2, len(ub) - 2):
        if ub[j + 2] - ub[j - 2] != 4:
            continue
        conf_t = start + (int(ub[j + 2]) + 1) * 300 * NS                 # nach Schluss der 2. Kerze danach
        if hi5[j] > max(hi5[j - 2], hi5[j - 1], hi5[j + 1], hi5[j + 2]):
            piv_t.append(conf_t); piv_kind.append(1); piv_px.append(int(hi5[j]))
        if lo5[j] < min(lo5[j - 2], lo5[j - 1], lo5[j + 1], lo5[j + 2]):
            piv_t.append(conf_t); piv_kind.append(-1); piv_px.append(int(lo5[j]))
    piv_t = np.array(piv_t, dtype=np.int64)

    def struct_ok(k: int, d: int) -> bool:
        m = int(np.searchsorted(piv_t, t[k], "right"))
        his = [piv_px[i] for i in range(m) if piv_kind[i] == 1][-2:]
        los = [piv_px[i] for i in range(m) if piv_kind[i] == -1][-2:]
        if not los or not his:
            return False
        trend = 0
        if len(his) == 2 and len(los) == 2:
            if his[1] > his[0] and los[1] > los[0]:
                trend = 1
            elif his[1] < his[0] and los[1] < los[0]:
                trend = -1
        if d > 0:
            return trend != -1 and p[k] > los[-1]
        return trend != 1 and p[k] < his[-1]

    # ------------------------------------------------------------------ Delta-Bedingungen
    dsp = spec["delta"]
    W = dsp["D3"]["windowSeconds"] * NS
    sec0 = start // NS
    secs = np.arange(sec0, int(t[-1] // NS) + 1, dtype=np.int64)
    s_end = (secs + 1) * NS                                        # G_s: Fenster (s-W, s] mit s = Sekundengrenze
    ia = np.searchsorted(t, s_end - W, "right"); ib = np.searchsorted(t, s_end, "right")
    G = cs[ib] - cs[ia]; V10 = cv[ib] - cv[ia]
    import pandas as pd                                            # rollierende Quantile (kausal)
    L = dsp["D3"]["refMinutes"] * 60 - dsp["D3"]["windowSeconds"]   # 1790 Sekunden
    q3 = pd.Series(np.abs(G).astype(float)).rolling(L, min_periods=dsp["D3"]["minRefSeconds"]).quantile(dsp["D3"]["q"]).to_numpy()
    q4 = pd.Series(V10.astype(float)).rolling(L, min_periods=dsp["D4"]["minRefSeconds"]).quantile(dsp["D4"]["volumeQ"]).to_numpy()

    def ref_idx(k: int) -> int:                                     # S_hi = floor(t_k) - W  (als Index im Sekundengitter)
        return int(t[k] // NS) - dsp["D3"]["windowSeconds"] - sec0 - 1

    def win(k: int) -> tuple[int, int, int, int]:
        a = int(np.searchsorted(t, t[k] - W, "right"))
        g = int(cs[k + 1] - cs[a]); vol = int(cv[k + 1] - cv[a])
        buy = int(((sd[a:k + 1] > 0) * v[a:k + 1]).sum())
        return a, g, vol, buy

    def delta_conds(k: int, d: int, c: Chain) -> dict:
        b = c.open_bar_at(k); i0 = int(c.i0[b])
        run = cs[i0 + 1:k + 2] - cs[i0]
        dk = int(run[-1])
        d1 = d * dk > 0 and (d * run).min() < 0
        res = {"D0": True, "D1": bool(d1), "D2": False, "D2P": False, "D3": False, "D4": False, "deltaK": dk}
        if not d1:
            return res
        nk = c.n_closed_known(k); lb = dsp["D2"]["lookbackBars"]
        if nk >= lb:
            idx = range(nk - lb, nk)
            res["D2"] = abs(dk) > np.quantile(np.abs(c.delta[nk - lb:nk]), dsp["D2"]["q"])
            vk = int(cv[k + 1] - cv[i0])
            vals = []
            for cb in idx:
                a0 = int(c.i0[cb]); a1 = int(c.i0[cb + 1]) if cb + 1 < len(c.i0) else k
                cvp = cv[a0 + 1:a1 + 1] - cv[a0]
                j = int(np.searchsorted(cvp, vk, "left"))
                j = min(j, len(cvp) - 1)
                vals.append(abs(int(cs[a0 + 1 + j] - cs[a0])))
            res["D2P"] = abs(dk) > np.quantile(vals, dsp["D2P"]["q"])
        ri = ref_idx(k)
        if 0 <= ri < len(q3):
            a, g, vol, buy = win(k)
            if not math.isnan(q3[ri]):
                res["D3"] = d * g >= q3[ri]
            if not math.isnan(q4[ri]) and vol > 0:
                share = buy / vol if d > 0 else (vol - buy) / vol
                res["D4"] = (share >= dsp["D4"]["buyShareMin"] and vol >= q4[ri]
                             and d * (p[k] - p[a]) >= dsp["D4"]["progressTicks"])
        return res

    rmeta = lambda **kw: kw  # noqa: E731

    # ------------------------------------------------------------------ RETEST
    rt = spec["modules"]["RETEST"]

    def retest(c: Chain, k_lo: int, k_hi: int) -> None:
        """Kerzen dieser Kette, deren Abschluss in [k_lo, k_hi) bekannt wird."""
        nb = len(c.bars)
        for d in (1, -1):
            run = 0; setup = None
            for b in range(nb):
                if not c.closed[b]:
                    break
                kb = int(c.kb[b])
                if kb >= k_hi:
                    break
                # Triggersuche im Bereich vor diesem Kerzenschluss
                if setup is not None and kb > setup["from"]:
                    _retest_scan(c, d, setup, setup["from"], kb)
                    if setup.get("done"):
                        setup = None
                    else:
                        setup["from"] = kb
                if kb < k_lo:
                    run = run + 1 if c.dir[b] == d else 0
                    continue
                if c.dir[b] == d:
                    run += 1
                    continue
                # Gegenkerze
                if run >= rt["impulseMinBars"]:
                    bs = b - run
                    dbg[f"retest_impulse_counter_{c.scale}"] += 1
                    if any(contact(c, x, d, True) for x in range(max(1, bs - rt["poiContactMaxBarsBeforeImpulse"]), bs + 1)):
                        dbg["retest_setup"] += 1
                        setup = {"n": 1, "T1": c.rh[b] if d > 0 else c.rl[b], "T2": c.rh[b] if d > 0 else c.rl[b],
                                 "origin": int(c.rl[bs]) if d > 0 else int(c.rh[bs]), "pb_start": int(c.i0[b]),
                                 "deadline": t[kb] + rt["maxMinutesImpulseEndToBreak"] * 60 * NS, "from": kb,
                                 "alive": {"T1": True, "T2": True}, "bs": bs}
                    else:
                        setup = None
                elif setup is not None:
                    setup["n"] += 1
                    if setup["n"] > rt["counterBarsMax"]:
                        setup = None
                    else:
                        setup["T1"] = c.rh[b] if d > 0 else c.rl[b]
                        setup["T2"] = max(setup["T2"], c.rh[b]) if d > 0 else min(setup["T2"], c.rl[b])
                        setup["from"] = kb
                run = 0
                if setup is not None:
                    setup["from"] = kb
            if setup is not None:
                _retest_scan(c, d, setup, setup["from"], k_hi)

    def _retest_scan(c: Chain, d: int, s: dict, a: int, b: int) -> None:
        b = min(b, n)
        if b <= a:
            return
        seg = p[a:b]
        # Ungueltig: Strukturbruch, Frist, Luecke, Lock-Ende
        inv = b
        x = np.nonzero(seg < s["origin"])[0] if d > 0 else np.nonzero(seg > s["origin"])[0]
        if len(x): inv = min(inv, a + int(x[0]))
        x = int(np.searchsorted(t, s["deadline"], "right")); inv = min(inv, max(x, a))
        j = np.searchsorted(gaps, a, "right")
        if j < len(gaps) and gaps[j] < b: inv = min(inv, int(gaps[j]))
        for T in ("T1", "T2"):
            if not s["alive"][T]:
                continue
            lam = s[T]
            hit = np.nonzero(d * (seg - lam) >= 1)[0]
            if not len(hit) or a + int(hit[0]) >= inv:
                continue
            k = a + int(hit[0]); s["alive"][T] = False
            dbg[f"retest_trigger_{T}"] += 1
            if not lock_ok(k):
                dbg["retest_lock"] += 1; continue
            if not struct_ok(k, d):
                dbg["retest_struct"] += 1; continue
            dc = delta_conds(k, d, c)
            ext = int(p[s["pb_start"]:k + 1].min()) if d > 0 else int(p[s["pb_start"]:k + 1].max())
            for D in ("D0", "D1", "D2", "D2P", "D3", "D4"):
                if dc[D]:
                    out[f"RETEST/{T}{D}"].append((k, te.Signal(d, te.StopSpec("PULLBACK_EXTREME", price=ext, ticks=2),
                                                               te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=2.0), tag=f"RETEST/{T}{D}",
                                                               meta=rmeta(counter=s["n"], deltaK=dc["deltaK"], seg=_seg(k)))))
        if inv < b or not (s["alive"]["T1"] or s["alive"]["T2"]):
            s["done"] = True

    def _seg(k: int) -> str:
        return "NY" if k >= sw_idx else "ON"

    # ------------------------------------------------------------------ ABSORB
    ab = spec["modules"]["ABSORB"]; N = ab["eventsN"]
    eps = np.sign(sd).astype(np.int64)
    ce = np.concatenate(([0], np.cumsum(eps)))
    samp = np.arange(N - 1, n, ab["refSampleEveryTrades"])
    absE = np.abs((ce[samp + 1] - ce[samp + 1 - N]) / N)

    def absorb(c: Chain, k_lo: int, k_hi: int) -> None:
        nb = len(c.bars)
        for d in (1, -1):
            st = None
            for b in range(1, nb):
                if not c.closed[b]:
                    break
                kb = int(c.kb[b])
                if kb >= k_hi:
                    break
                if st is not None and kb > st["from"]:
                    _absorb_scan(c, d, st, st["from"], kb)
                    if st.get("done"):
                        st = None
                if kb < k_lo:
                    continue
                if st is not None:
                    st["bars"] += 1
                    if st["bars"] > ab["contactMaxBarsBeforeTrigger"]:
                        st = None
                if c.dir[b] == -d and st is not None:
                    st["lam"] = c.rh[b] if d > 0 else c.rl[b]
                if contact(c, b, d, False):
                    st = {"c0": int(c.i0[b]), "bars": 0, "lam": (c.rh[b] if d > 0 else c.rl[b]) if c.dir[b] == -d else None}
                if st is not None:
                    st["from"] = kb
            if st is not None:
                _absorb_scan(c, d, st, st["from"], k_hi)

    def _absorb_scan(c: Chain, d: int, s: dict, a: int, b: int) -> None:
        b = min(b, n)
        if s["lam"] is None or b <= a:
            return
        seg = p[a:b]
        inv = b
        j = np.searchsorted(gaps, a, "right")
        if j < len(gaps) and gaps[j] < b: inv = int(gaps[j])
        hit = np.nonzero(d * (seg - s["lam"]) >= 1)[0]
        if not len(hit) or a + int(hit[0]) >= inv:
            if inv < b: s["done"] = True
            return
        k = a + int(hit[0]); s["done"] = True
        if not lock_ok(k):
            return
        w0 = s["c0"]
        S = int(p[w0:k + 1].min()) if d > 0 else int(p[w0:k + 1].max())
        prox = False; best = None
        ns_ = samp[samp < k]
        if len(ns_) >= ab["minRefSamples"] and k - w0 >= N:
            thr = np.quantile(absE[:len(ns_)], ab["imbalanceQ"])
            js = np.arange(w0 + N - 1, k)
            E = (ce[js + 1] - ce[js + 1 - N]) / N
            R = p[js] - p[js + 1 - N]
            ok = (-d * E >= thr) & (d * R >= -ab["maxProgressTicks"])
            for jj in np.nonzero(ok)[0]:
                j0 = int(js[jj]); lo = int(p[j0 + 1 - N:j0 + 1].min()) if d > 0 else int(p[j0 + 1 - N:j0 + 1].max())
                if (d > 0 and S <= lo <= S + ab["extremeBandTicks"]) or (d < 0 and S - ab["extremeBandTicks"] <= lo <= S):
                    prox = True; best = j0; break
        dc = delta_conds(k, d, c)
        meta = _absorb_metrics(d, w0, k, S, best, c, dc["deltaK"])
        flags = {"A0": True, "A1": prox, "A2": dc["D1"], "A3": prox and dc["D1"]}
        for A, okA in flags.items():
            if okA:
                out[f"ABSORB/{A}"].append((k, te.Signal(d, te.StopSpec("PULLBACK_EXTREME", price=S, ticks=2),
                                                        te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=2.0), tag=f"ABSORB/{A}",
                                                        meta=dict(meta, seg=_seg(k)))))

    def _absorb_metrics(d, w0, k, S, best, c: Chain, dk) -> dict:
        m = {}
        j1 = best if best is not None else k - 1
        j0 = max(w0, j1 + 1 - N)
        sl = slice(j0, j1 + 1)
        buy = int(((sd[sl] > 0) * v[sl]).sum()); sell = int(((sd[sl] < 0) * v[sl]).sum())
        against, with_ = (sell, buy) if d > 0 else (buy, sell)
        move = d * (int(p[j1]) - int(p[j0]))
        m["AE"] = (against - with_) / max(1, -move)
        m["SPI"] = (d * (int(p[j1]) - int(p[j0]))) / (with_ - against) if with_ != against else None
        mask = (sd[sl] < 0) if d > 0 else (sd[sl] > 0)
        if mask.any():
            pr = p[sl][mask]; vv = v[sl][mask]
            u, inv_ = np.unique(pr, return_inverse=True); agg = np.bincount(inv_, weights=vv)
            m["AVC"] = float(np.sort(agg)[-3:].sum() / agg.sum())
        nk = c.n_closed_known(k)
        mv = float(np.mean(c.vol[max(0, nk - 10):nk])) if nk else None
        band = (p[w0:k] <= S + 2) if d > 0 else (p[w0:k] >= S - 2)
        m["VWP"] = float(v[w0:k][band].sum()) / mv if mv else None
        hi = int(p[w0:k + 1].max()); lo = int(p[w0:k + 1].min())
        m["RS"] = ((int(p[k]) - lo) / (hi - lo) if d > 0 else (hi - int(p[k])) / (hi - lo)) if hi > lo else None
        gegen = int(cs[k] - cs[w0])
        m["DRI"] = (d * dk) / abs(gegen) if gegen else None
        m["PAM"] = d * (int(p[k]) - S)
        return m

    # ------------------------------------------------------------------ IMPULSE
    im = spec["modules"]["IMPULSE"]

    def impulse(c: Chain, k_lo: int, k_hi: int) -> None:
        for d in (1, -1):
            run = 0
            for b in range(len(c.bars)):
                if not c.closed[b] or int(c.kb[b]) >= k_hi:
                    break
                run = run + 1 if c.dir[b] == d else 0
                if run != im["impulseMinBars"]:
                    continue
                kb = int(c.kb[b]); bs = b - run + 1
                T = max((t[kb] - t[c.i0[bs]]) / NS, 1e-3)
                vel = d * (c.c[b] - c.o[bs]) / T
                bk = bucket_of(int(t[kb]), start)
                if kb < k_lo:
                    continue
                today["speed"].setdefault(bk, []).append(float(vel))    # Referenz fuer spaetere Tage (aktive Kette)
                if gap_between(int(c.i0[bs]), kb) or not lock_ok(kb):
                    continue
                if hist.ref_days() < im["minRefDays"]:
                    continue
                ref = hist.speed_ref(bk)
                if not ref or (np.asarray(ref) <= vel).mean() < im["speedQ"]:
                    continue
                phi = c.delta[bs:b + 1].sum() / max(1, c.vol[bs:b + 1].sum())
                if d * phi <= 0:
                    continue
                if not (contact(c, bs, d, False) or (bs >= 1 and contact(c, bs - 1, d, False))):
                    continue
                stop = int(c.o[b]) - c.R - 2 if d > 0 else int(c.o[b]) + c.R + 2
                out["IMPULSE/P"].append((kb, te.Signal(d, te.StopSpec("STRUCTURAL_ABSOLUTE", price=stop),
                                                       te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=2.0), tag="IMPULSE/P",
                                                       meta={"v": vel, "phi": float(phi), "seg": _seg(kb)})))

    # ------------------------------------------------------------------ SWEEP
    swp = spec["modules"]["SWEEP"]
    # Aggressor-Ereignisse: gleiche Zeit + gleiche Seite
    brk = np.ones(n, dtype=bool); brk[1:] = (t[1:] != t[:-1]) | (sd[1:] != sd[:-1])
    ev_start = np.nonzero(brk)[0]; ev_q = np.add.reduceat(v, ev_start)
    ev_k = np.maximum.reduceat(p, ev_start) - np.minimum.reduceat(p, ev_start) + 1
    ev_side = sd[ev_start]; ev_end = np.append(ev_start[1:], n) - 1
    ev_b = ((t[ev_start] - start) // BUCKET_NS).astype(np.int64)
    for bk in np.unique(ev_b):
        today["ev"][int(bk)] = np.bincount(np.minimum(ev_q[ev_b == bk], 5000))

    def sweep() -> None:
        names = ("PDH", "PDL", "PSH", "PSL")
        lvls = [(nm, lv_prev[nm]) for nm in names if nm in lv_prev]
        if on_hi is not None:
            lvls += [("ONH", on_hi), ("ONL", on_lo)]
        for nm, L in lvls:
            d = -1 if nm.endswith("H") else 1                       # Short am Hoch, Long am Tief
            k0 = sw_idx if nm.startswith("ON") else 0
            cross = np.nonzero(d * (p[k0:] - L) < 0)[0]            # Short: p > L ; Long: p < L
            if not len(cross):
                continue
            i_t0 = k0 + int(cross[0])
            c = chain_at(i_t0)
            nk = c.n_closed_known(i_t0)
            if nk and ((d < 0 and (c.c[:nk] > L).any()) or (d > 0 and (c.c[:nk] < L).any())):
                continue                                            # Level schon akzeptiert
            i_end = int(np.searchsorted(t, t[i_t0] + swp["returnWindowSeconds"] * NS, "right"))
            seg = p[i_t0:i_end]
            peak_run = np.maximum.accumulate(seg) if d < 0 else np.minimum.accumulate(seg)
            over = np.nonzero(-d * (peak_run - L) >= swp["overshootTicks"])[0]
            if not len(over):
                continue
            # Cluster seit t0 (Ereignis endet vor dem Trade)
            e0 = int(np.searchsorted(ev_start, i_t0, "left"))
            cl_k = None
            for e in range(e0, len(ev_start)):
                if ev_end[e] >= i_end:
                    break
                if ev_side[e] != -d:
                    continue
                qq = hist.ev_q(int(ev_b[e]), swp["clusterQ"])
                if (qq is not None and ev_q[e] >= qq) or ev_k[e] >= 3:
                    cl_k = int(ev_end[e]); break
            if cl_k is None:
                continue
            ret = np.nonzero(d * (seg - L) >= 1)[0]                  # Rueckkehr: Short p <= L-1
            for r in ret:
                j = i_t0 + int(r)
                if j <= cl_k or j - i_t0 <= int(over[0]):
                    continue
                if gap_between(i_t0, j):
                    break
                ipk = i_t0 + int(np.argmax(seg[:r + 1]) if d < 0 else np.argmin(seg[:r + 1]))
                flow = int(cs[j + 1] - cs[ipk])
                cj = chain_at(j); nkj = cj.n_closed_known(j)
                md = float(np.mean(np.abs(cj.delta[max(0, nkj - 10):nkj]))) if nkj >= 10 else None
                if md is None or not (d * flow > 0 and abs(flow) >= md):
                    continue
                if not lock_ok(j):
                    break
                P = int(seg[:r + 1].max()) if d < 0 else int(seg[:r + 1].min())
                out["SWEEP/P"].append((j, te.Signal(d, te.StopSpec("PULLBACK_EXTREME", price=P, ticks=2),
                                                    te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=2.0), tag=f"SWEEP/{nm}",
                                                    meta={"level": nm, "seg": _seg(j)})))
                break
        out["SWEEP/P"].sort(key=lambda x: x[0])

    # ------------------------------------------------------------------ FLOW
    fl = spec["modules"]["FLOW"]

    def flow() -> None:
        lam = 0.9999
        X = np.zeros((n, 8), dtype=np.float32); X[:, 0] = 1.0
        for L_ in range(1, 6):
            X[L_:, L_] = eps[:-L_]
        cm = np.concatenate(([0.0], np.cumsum(eps)))
        idx = np.arange(n)
        a6 = np.maximum(idx - 100, 0); b6 = np.maximum(idx - 5, 0)
        X[:, 6] = np.where(b6 > a6, (cm[b6] - cm[a6]) / np.maximum(b6 - a6, 1), 0.0)
        a7 = np.maximum(idx - 1000, 0); b7 = np.maximum(idx - 100, 0)
        X[:, 7] = np.where(b7 > a7, (cm[b7] - cm[a7]) / np.maximum(b7 - a7, 1), 0.0)
        S = hist.flow_S.copy(); bv = hist.flow_b.copy()
        pred = np.zeros(n)
        blk = 1000
        for s0 in range(0, n, blk):
            s1 = min(n, s0 + blk)
            try:
                beta = np.linalg.solve(S + 1e-6 * np.eye(8), bv)
            except np.linalg.LinAlgError:
                beta = np.zeros(8)
            pred[s0:s1] = np.clip(X[s0:s1].astype(np.float64) @ beta, -1, 1)
            Xb = X[s0:s1].astype(np.float64); w = lam ** np.arange(s1 - s0 - 1, -1, -1)
            S = lam ** (s1 - s0) * S + (Xb * w[:, None]).T @ Xb
            bv = lam ** (s1 - s0) * bv + (Xb * w[:, None]).T @ eps[s0:s1]
        today["flowS"], today["flowb"] = S, bv
        u = v * (eps - pred)
        cu = np.concatenate(([0.0], np.cumsum(u)))
        Wf = fl["windowSeconds"] * NS
        a = np.searchsorted(t, t - Wf, "right")
        U = cu[idx + 1] - cu[a]
        # Referenz fuer spaetere Tage: |U| je Sekunde
        sidx = np.searchsorted(t, s_end, "right") - 1
        okk = sidx >= 0
        Us = np.abs(U[np.maximum(sidx, 0)])[okk]; sb = ((s_end[okk] - NS - start) // BUCKET_NS)
        for bk in np.unique(sb):
            today["flowref"][int(bk)] = Us[sb == bk]
        if hist.ref_days() < 10:
            return
        bks = ((t - start) // BUCKET_NS).astype(np.int64)
        ubk, inv_b = np.unique(bks, return_inverse=True)
        qv = [hist.flow_q(int(bk), fl["q"]) for bk in ubk]; mv_ = [hist.flow_q(int(bk), 0.5) for bk in ubk]
        th = np.array([np.inf if x is None else x for x in qv])[inv_b]
        md = np.array([np.inf if x is None else x for x in mv_])[inv_b]
        ok_t = (t - start) >= fl["minRefSeconds"] * NS
        ok_t &= idx >= 1000
        for d in (1, -1):
            cand = np.nonzero(ok_t & (d * U >= th) & (d * (p - p[a]) > 0))[0]
            locked_until = -1
            for k in cand:
                k = int(k)
                if k <= locked_until or k >= le_idx:
                    continue
                c = chain_at(k); nk = c.n_closed_known(k)
                if nk < com["signalLockClosedBars"] or c.dir[nk - 1] != d or gap_between(int(a[k]), k):
                    continue
                stop = int(c.o[nk - 1]) - c.R - 2 if d > 0 else int(c.o[nk - 1]) + c.R + 2
                out["FLOW/P"].append((k, te.Signal(d, te.StopSpec("STRUCTURAL_ABSOLUTE", price=stop),
                                                   te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=2.0),
                                                   max_hold_ms=fl["timeExitMinutes"] * 60_000, tag="FLOW/P",
                                                   meta={"U": float(U[k]), "seg": _seg(k)})))
                rel = np.nonzero(np.abs(U[k:]) < md[k:])[0]
                locked_until = k + int(rel[0]) if len(rel) else n
        out["FLOW/P"].sort(key=lambda x: x[0])

    # ------------------------------------------------------------------ Ablauf je Segment
    retest(ch[2], 0, sw_idx); retest(ch[4], sw_idx, n)
    absorb(ch[2], 0, sw_idx); absorb(ch[4], sw_idx, n)
    impulse(ch[2], 0, sw_idx); impulse(ch[4], sw_idx, n)
    sweep(); flow()
    for key in out:
        out[key].sort(key=lambda x: x[0])
    info = {"trades": n, "times": tm, "swIdx": sw_idx, "levels": {k: v for k, v in lv_prev.items()}}
    return out, today


def update_history(hist: History, day: str, price, volume, side, ts, today: dict) -> None:
    hist.update(day, np.asarray(price, dtype=np.int64), np.asarray(volume, dtype=np.int64), np.asarray(side, dtype=np.int64),
                np.asarray(ts, dtype=np.int64), day_times(day), today)
