"""Tests Studie 12 (Scalping, tickgenau): Ereignis-Kausalitaet (Praefix), eingespielte Ereignisse, Historie, Ausfuehrung (Latenz,
<= 3 Trades), kausales Timing-Placebo, Mutationsprobe. Nur synthetische Ticks."""
from __future__ import annotations

import os
import sys
import unittest

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import study12 as s12  # noqa: E402

TV, FEE = 0.5, 0.39
DAY = "2022-06-15"
NS = b6.NS


def synth(seed=1, day=DAY, events=True):
    """1-s-Raster ueber die Sitzung, Zufallspfad; eingespielte Ereignisse je Hypothese."""
    rng = np.random.default_rng(seed)
    st = bars1m.session_start_ns(day); en = b6.session_end_ns(day)
    t = np.arange(st, en, NS, dtype=np.int64) + rng.integers(0, NS // 2, size=(en - st) // NS)
    n = len(t)
    step = rng.choice((-1, 0, 1), size=n, p=(0.05, 0.9, 0.05))
    v = rng.integers(1, 4, n); s = rng.choice((-1, 1), n)
    ex = np.zeros(n, dtype=np.int64)
    if events:
        def at(hh, mm, ss=0):
            return int(np.searchsorted(t, s12.et(day, hh, mm) + ss * NS))
        # X01: 08:30 Burst + Sprung +20 in der ersten Minute (viele Trades)
        a = at(8, 30); ex[a:a + 40] += np.arange(1, 41) // 2; ex[a + 40:] += 20; v[a:a + 60] += 20
        # X03: Sprung +15 innerhalb 10 s um 11:00
        a = at(11, 0); ex[a:a + 10] += np.arange(1, 11) * 3 // 2; ex[a + 10:] += 15
        # X06: Gross-Print 12:00
        a = at(12, 0); v[a] = 80; s[a] = 1
        # X07: 60 s einseitiger Kauf mit +12 um 13:00
        a = at(13, 0); v[a:a + 60] += 30; s[a:a + 60] = 1; ex[a:a + 60] += np.arange(1, 61) // 5; ex[a + 60:] += 12
        # X08: +12 in 2 s um 13:30 (nur Kaeufe)
        a = at(13, 30); s[a:a + 3] = 1; ex[a] += 4; ex[a + 1] += 8; ex[a + 2:] += 12
    p = 50000 + np.cumsum(step) + ex
    keep = np.ones(n, bool)
    if events:                                                                # duenne Basis 08:20-08:30 -> 08:30-Minute ist ein Burst
        w = np.flatnonzero((t >= s12.et(day, 8, 20)) & (t < s12.et(day, 8, 30)))
        keep[w[np.arange(len(w)) % 5 != 0]] = False
    return s12.Ticks(day, t[keep], p[keep], v[keep], s[keep])


def ctx_for(T):
    rth = s12._win(T, s12.et(DAY, 9, 30), s12.et(DAY, 12, 59))
    pre = int(T.p[T.before(s12.et(DAY, 12, 59))])
    return {"M30": 1.5, "Q9999": 20.0, "QV60": 400.0, "pdh": max(pre + 3, int(T.p[rth].max()) - 1), "pdl": int(T.p[rth].min()) - 200}


def check_injected():
    T = synth(); C = s12.candidates(T, ctx_for(T))
    want = {"X01": (8, 30, 1), "X03": (11, 0, -1), "X06": (12, 0, 1), "X07": (13, 0, 1), "X08": (13, 30, 1)}
    for h, (hh, mm, side) in want.items():
        A = s12.et(DAY, hh, mm)
        hit = [c for c in C[h] if A <= T.t[c["i"]] < A + 120 * NS and c["side"] == side]
        assert hit, (h, C[h][:3])
    assert C["X04"] and all(c["side"] == 1 for c in C["X04"]), C["X04"]
    x1 = C["X01"][0]
    assert T.t[x1["i"]] < s12.et(DAY, 8, 31) and T.t[x1["i"] + 1] >= s12.et(DAY, 8, 31) and 15 <= x1["dist"] <= 25


def check_prefix():
    """Jedes Ereignis bei Trade i bleibt identisch, wenn alle Trades nach i fehlen oder veraendert sind."""
    T = synth(); ctx = ctx_for(T); C = s12.candidates(T, ctx); n = 0
    for h, cs in C.items():
        for c in cs[:4]:
            i = c["i"]; n += 1
            cut = s12.Ticks(DAY, T.t[:i + 1], T.p[:i + 1], T.v[:i + 1], T.s[:i + 1])
            p2 = T.p.copy(); p2[i + 1:] += 77; v2 = T.v.copy(); v2[i + 1:] *= 9
            alt = s12.Ticks(DAY, T.t, p2, v2, -T.s * 0 + np.where(np.arange(T.n) > i, 1, T.s))
            for X in (cut, alt):
                got = [d for d in s12.candidates(X, ctx)[h] if d["i"] == i]
                assert got == [c], (h, c, got)
    assert n >= 8, n


def check_history():
    h = s12.Hist12()
    days = ["2022-03-%02d" % d for d in range(1, 31) if s12.s7.prev_trading_day("2022-03-%02d" % d) and
            __import__("datetime").date(2022, 3, d).weekday() < 5]
    target = days[-1]; hist_days = days[:-1]
    for j, d in enumerate(hist_days):
        assert ("M30" not in h.ctx(d)) or j >= s12.WARM
        h.add({"day": d, "M30": float(j + 1), "Q9999": 10.0, "QV60": 100.0, "hi": 100 + j, "lo": 50})
    c = h.ctx(target)
    assert c["M30"] == np.mean([float(j + 1) for j in range(len(hist_days))][-s12.WARM:]) and c["pdh"] == 100 + len(hist_days) - 1
    assert "pdh" not in h.ctx("2022-04-05")                                   # Vortag fehlt -> kein Vortages-Hoch
    T = synth(); u = s12.day_update(T)
    assert u["hi"] == int(T.p[s12._win(T, s12.et(DAY, 9, 30), s12.et(DAY, 16, 0))].max()) and u["M30"] is not None


def check_execute():
    T = synth(); C = s12.candidates(T, ctx_for(T))
    tr = s12.execute(T, C["X01"], 1, TV, FEE, b6.flat_ns(DAY), "X01")
    assert len(tr) == 1
    x = tr[0]; f = int(np.searchsorted(T.t, T.t[x["i"]] + 100_000_000, "left"))
    assert x["entry_ts"] == int(T.t[max(f, x["i"] + 1)]) and x["fill"] == int(T.p[max(f, x["i"] + 1)]) + 1
    assert x["exit_ts"] <= x["entry_ts"] + 300 * NS + 2 * NS or x["reason"] == "stop"
    many = [{"i": int(np.searchsorted(T.t, s12.et(DAY, 10, 0) + k * 600 * NS)), "side": 1, "dist": 40, "hold": 60} for k in range(8)]
    assert len(s12.execute(T, many, 1, TV, FEE, b6.flat_ns(DAY))) == 3


def check_placebo_causal():
    T = synth(); C = s12.candidates(T, ctx_for(T)); flat = b6.flat_ns(DAY)
    tr = s12.execute(T, C["X06"], 1, TV, FEE, flat, "X06")
    assert tr
    seen = []; orig = s12.execute

    def spy(T_, cands, slip, tv, fee, flat_, tag="S12"):
        if tag == "TIME":
            seen.append(int(T_.t[cands[0]["i"]]))
        return orig(T_, cands, slip, tv, fee, flat_, tag)
    s12.execute = spy
    try:
        c = s12.controls(T, "X06", tr, TV, FEE, flat)
    finally:
        s12.execute = orig
    assert set(c["dir"]) == set(s12.SEEDS) and set(c["time"]) == set(s12.SEEDS)
    assert seen and all(x >= tr[0]["T"] + 59 * NS for x in seen), (tr[0]["T"], min(seen))


def check_prefix_execution_equal():
    """v2: Praefix-Ausfuehrung == volle Ausfuehrung (erste 3 Trades) bei sehr vielen Kandidaten."""
    import fastexec as fx
    import tickengine as te
    from risk import RiskManager
    T = synth(3); rng = np.random.default_rng(5); flat = b6.flat_ns(DAY)
    idx = np.sort(rng.choice(np.flatnonzero(s12._win(T, s12.et(DAY, 9, 40), s12.et(DAY, 15, 0))), 900, replace=False))
    for hold in (60, 300):
        cands = [{"i": int(i), "side": int(rng.choice((-1, 1))), "dist": int(rng.choice((4, 10, 30))), "hold": hold} for i in idx]
        got = s12.execute(T, cands, 1, TV, FEE, flat, "EQ")
        sigs = [(c["i"], te.Signal(c["side"], te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=c["dist"]), te.TargetSpec(), contracts=1,
                                    max_hold_ms=c["hold"] * 1000, tag="EQ")) for c in cands]
        cfg = te.EngineConfig(scale=4, tick_value=TV, fees_per_side=FEE, slippage_ticks=1, latency_ms=s12.LAT_MS, min_contracts=1,
                              max_contracts=1, flat_ts=int(flat))
        full = fx.run_signals(DAY, T.p, T.t, sigs, RiskManager(s12._RISK, TV), cfg, "EQ")[:3]
        assert [(g["i"], g["exit_ts"], g["net"]) for g in got] == [(int(x.signal_idx), int(x.exit_ts), float(x.net_usd)) for x in full]


CHECKS = (check_injected, check_prefix, check_history, check_execute, check_placebo_causal, check_prefix_execution_equal)


class Study12Tests(unittest.TestCase):
    def test_injected(self): check_injected()
    def test_prefix(self): check_prefix()
    def test_history(self): check_history()
    def test_execute(self): check_execute()
    def test_placebo_causal(self): check_placebo_causal()
    def test_prefix_execution_equal(self): check_prefix_execution_equal()

    def test_mutants_detected(self):
        o = {"jump": s12.ev_nonews_jump, "cand": s12.candidates, "ctrl": s12.controls, "ctx": s12.Hist12.ctx, "news": s12.ev_news}

        def jump_future(T, M30):                                             # Lookahead: 30-s-Rendite in die Zukunft
            if not M30:
                return []
            j = np.minimum(np.searchsorted(T.t, T.t + 30 * NS, "left"), T.n - 1)
            R = T.p[j] - T.p
            cond = (np.abs(R) >= 6 * M30) & s12._win(T, s12.et(T.day, 10, 15), s12.et(T.day, 15, 30))
            return [{"i": int(i), "side": -1 if R[i] > 0 else 1, "dist": 12, "hold": 300} for i in s12._onsets(cond)]

        def cand_today_high(T, ctx):                                         # Vortages-Hoch = heutiges RTH-Hoch
            u = s12.day_update(T); c = dict(ctx); c["pdh"], c["pdl"] = u.get("hi"), u.get("lo")
            return o["cand"](T, c)

        def ctrl_before(T, h, trades, tv, fee, flat):                        # Placebo auch vor dem Ereignis
            for tr in trades:
                c2 = {"i": T.before(tr["T"] - 120 * NS), "side": tr["side"], "dist": tr["dist"], "hold": tr["hold"]}
                s12.execute(T, [c2], 1, tv, fee, flat, "TIME")
            return o["ctrl"](T, h, trades, tv, fee, flat)

        def ctx_leak(self, day):                                             # Historie ohne Mindestlaenge/Vortagspruefung
            c = o["ctx"](self, day)
            if self.last and self.last.get("hi") is not None:
                c["pdh"], c["pdl"] = self.last["hi"], self.last["lo"]
            return c

        def news_end_of_minute(T, hh, mm, hold):                             # Entscheidung mit dem ersten Trade NACH der Minute
            r = o["news"](T, hh, mm, hold)
            return [dict(x, i=min(x["i"] + 1, T.n - 1)) for x in r]

        mutants = {"jumpLookahead": ("jump", jump_future), "pdhFromToday": ("cand", cand_today_high),
                   "placeboBeforeEvent": ("ctrl", ctrl_before), "ctxNoPrevDayCheck": ("ctx", ctx_leak),
                   "newsLateIndex": ("news", news_end_of_minute)}
        detected = {}
        for name, (what, fn) in mutants.items():
            if what == "jump":
                s12.ev_nonews_jump = fn
            elif what == "cand":
                s12.candidates = fn
            elif what == "ctrl":
                s12.controls = fn
            elif what == "ctx":
                s12.Hist12.ctx = fn
            else:
                s12.ev_news = fn
            caught = False
            try:
                for c in CHECKS:
                    try:
                        c()
                    except (AssertionError, IndexError, TypeError, KeyError, ValueError):
                        caught = True; break
            finally:
                s12.ev_nonews_jump = o["jump"]; s12.candidates = o["cand"]; s12.controls = o["ctrl"]; s12.Hist12.ctx = o["ctx"]
                s12.ev_news = o["news"]
            detected[name] = caught
        self.assertTrue(all(detected.values()), detected)


if __name__ == "__main__":
    unittest.main()
