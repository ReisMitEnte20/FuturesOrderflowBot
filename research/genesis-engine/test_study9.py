"""Tests Studie 9 (profile1d + study9): Value-Area-Verfahren, Profilbau, Naked POC, Kausalitaet, Signale, Mutationsprobe.
Nur synthetische Daten - kein Marktdatenzugriff."""
from __future__ import annotations

import copy
import os
import sys
import unittest

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import batch1m as bm  # noqa: E402
import bars1m  # noqa: E402
import profile1d as pf  # noqa: E402
import study9 as s9  # noqa: E402
from test_batch1m import DAY, FEE, TV, flat_bars, synth_day, synth_ticks  # noqa: E402

MIN = bm.MIN_NS


def prof(day, rth=(1000, 1100, 1050), on=(990, 1010), post=(1095, 1105), poor_high=False, poor_low=False):
    """Kuenstliches Tagesprofil (Kennzahlen + Preislisten)."""
    val, vah, poc = rth[0] + 20, rth[1] - 20, rth[2]
    st = {"RTH": {"poc": poc, "val": val, "vah": vah, "high": rth[1], "low": rth[0], "poorHigh": poor_high, "poorLow": poor_low},
          "ON": {"poc": on[0], "val": on[0], "vah": on[1], "high": on[1], "low": on[0]},
          "POST": {"poc": post[0], "val": post[0], "vah": post[1], "high": post[1], "low": post[0]}}
    rng = lambda a, b: np.arange(a, b + 1, dtype=np.int64)  # noqa: E731
    return {"day": day, "stats": st, "prices": {"RTH": rng(rth[0], rth[1]), "ON": rng(*on), "POST": rng(*post)}}


def check_value_area():
    pr = np.arange(100, 110)
    vol = np.array([1, 2, 3, 10, 20, 9, 9, 1, 1, 1])
    va = pf.value_area(pr, vol)
    # POC 104 (20); Paare: oben 105+106=18 vs unten 103+102=13 -> oben; dann oben 107+108=2 vs unten 13 -> unten
    assert va["poc"] == 104 and va["vah"] == 106 and va["val"] == 102, va
    assert va["vaVolume"] >= 0.7 * va["volume"]
    # Gleichstand POC -> naeher an der Mitte (Mitte Index 4,5 -> 104 und 105 gleich weit -> tieferer)
    va2 = pf.value_area(np.arange(100, 110), np.array([5, 1, 1, 1, 9, 9, 1, 1, 1, 5]))
    assert va2["poc"] == 104, va2
    va3 = pf.value_area(np.array([100, 103]), np.array([5, 5]))      # Luecken im Raster zaehlen als 0
    assert va3["low"] == 100 and va3["high"] == 103


def check_build_profile():
    p, v, s, t = synth_ticks(4)
    cols, st = pf.build_profile(DAY, p, v, s, t)
    assert int(cols["vol"].sum()) == int(v.sum()) and sum(x["volume"] for x in st.values()) == int(v.sum())
    assert int(cols["buy"].sum()) == int(v[s > 0].sum())
    w = pf.windows(DAY); A, B = w["RTH"]; sel = (t >= A) & (t < B)
    m = cols["session"] == "RTH"
    ref = {}
    for pp, vv in zip(p[sel].tolist(), v[sel].tolist()):
        ref[pp] = ref.get(pp, 0) + vv
    assert dict(zip(cols["price"][m].tolist(), cols["vol"][m].tolist())) == ref
    # TPO: Anzahl 30-min-Perioden mit Trade je Preis
    per = (t[sel] - A) // (30 * MIN); k = int(np.argmax(cols["vol"][m]))
    price = int(cols["price"][m][k])
    assert int(cols["tpo"][m][k]) == len(set(per[p[sel] == price].tolist()))
    # Poor High: Hoch in >= 2 Perioden und Hoch-1 in >= 2 Perioden
    tp = dict(zip(cols["price"][m].tolist(), cols["tpo"][m].tolist())); hi = st["RTH"]["high"]
    assert st["RTH"]["poorHigh"] == (tp.get(hi, 0) >= 2 and tp.get(hi - 1, 0) >= 2)
    # konstruierter Poor High: zwei Perioden am Hoch
    p2 = p.copy(); idx = np.flatnonzero(sel)
    top = int(p[sel].max()) + 5
    a1 = idx[np.searchsorted(t[idx], A + 10 * MIN)]; a2 = idx[np.searchsorted(t[idx], A + 100 * MIN)]
    for j in (a1, a1 + 1, a2, a2 + 1):
        p2[j] = top if j in (a1, a2) else top - 1
    _, st2 = pf.build_profile(DAY, p2, v, s, t)
    assert st2["RTH"]["high"] == top and st2["RTH"]["poorHigh"]
    p3 = p.copy(); p3[a1] = top; p3[a2] = top                               # Hoch in 2 Perioden, Hoch-1 nie -> kein Poor High
    _, st3 = pf.build_profile(DAY, p3, v, s, t)
    assert st3["RTH"]["high"] == top and not st3["RTH"]["poorHigh"]


def check_naked_poc():
    ch = [prof("d1", rth=(1000, 1100, 1050)), prof("d2", rth=(1200, 1300, 1250), post=(1301, 1302)),
          prof("d3", rth=(1150, 1250, 1180))]
    ctx = s9.context(DAY, ch, {"prices": {"ON": np.arange(990, 1011)}, "stats": {}})
    # d1-POC 1050: d1-POST 1095..1105 und spaeter nicht beruehrt -> naked; d2-POC 1250: in d1-RTH? nein (1000..1100), naked;
    # d3-POC 1180: spaeter in d2-RTH (1200..1300)? nein; in d1-RTH? nein -> naked
    np_ = dict((d, p) for d, p in s9.naked_pocs(ctx))
    assert np_ == {"d1": 1050, "d2": 1250, "d3": 1180}, np_
    # heutiges ON beruehrt 1050 -> nicht mehr naked
    ctx2 = s9.context(DAY, ch, {"prices": {"ON": np.arange(1040, 1060)}, "stats": {}})
    assert "d1" not in dict(s9.naked_pocs(ctx2))
    # spaeterer Tag beruehrt (d1-RTH 1000..1100 enthaelt d2? nein; d2-RTH 1200..1300 enthaelt d3-POC 1180? nein) -> Fall bauen
    ch3 = [prof("d1", rth=(1170, 1190, 1175)), prof("d2", rth=(1100, 1200, 1180))]
    assert "d2" not in dict(s9.naked_pocs(s9.context(DAY, ch3, None)))


def rich_ctx(dv):
    """Kette relativ zur RTH-Eroeffnung o: drei naked POCs (o+30, o-40, o+100), VA-Beziehung hoeher, Poor High/Low."""
    o = int(dv.b["o"][dv.k(bm.et_ns(DAY, 9, 30))])
    ch = [prof("p1", rth=(o + 10, o + 60, o + 30), post=(o + 40, o + 41), poor_high=True, poor_low=True),
          prof("p2", rth=(o - 70, o - 20, o - 40), post=(o - 19, o - 18)),
          prof("p3", rth=(o + 70, o + 130, o + 100), post=(o + 131, o + 132))]
    return s9.context(DAY, ch, {"prices": {"ON": np.arange(o - 5, o + 6)}, "stats": {}})


def check_prefix_causal():
    dv = synth_day(5)
    ctx = rich_ctx(dv)
    assert sorted(p for _, p in s9.naked_pocs(ctx)) == sorted(int(dv.b['o'][dv.k(bm.et_ns(DAY, 9, 30))]) + x for x in (30, -40, 100))
    full = s9.features(dv, ctx)
    assert {k for k, _ in full} >= {"Q01", "Q02", "Q03", "Q04"}, {k for k, _ in full}
    for T in sorted({T for _, T in full}):
        k = dv.k(T)
        cut = {c: np.asarray(v)[:k] for c, v in dv.b.items()}
        alt = {c: np.asarray(v).copy() for c, v in dv.b.items()}
        for c in ("o", "h", "l", "c"):
            alt[c][k:] = alt[c][k:] + 999
        alt["buy_vol"][k:] = alt["buy_vol"][k:] * 9
        fc, fa = s9.features(bm.Day(DAY, cut), ctx), s9.features(bm.Day(DAY, alt), ctx)
        for key, x in full.items():
            if key[1] == T:
                assert fc.get(key) == x and fa.get(key) == x, (key, x, fc.get(key), fa.get(key))


def hist20():
    h = bm.Hist()
    for sd in range(20, 41):
        dv = synth_day(sd); h.add({"vals": {}, "roll": s7_roll(dv)})
    return h


def s7_roll(dv):
    return s9.s7.sd_roll(dv)


def q01_day():
    b = flat_bars(DAY, price=1000); dv0 = bm.Day(DAY, b)
    o930 = bm.et_ns(DAY, 9, 30); k0 = dv0.k(o930)
    b["o"][k0] = 1200                                                       # Eroeffnung ueber VAH 1080
    for j in range(k0, len(b["c"])):
        b["c"][j] = 1300 if j < k0 + 30 else 1050                          # ab 10:00 in der VA (Sprung -> SD60 untypisch)
    return bm.Day(DAY, b), s9.context(DAY, [prof("p1", rth=(1000, 1100, 1050))], None)


def check_q01_rule():
    """80%-Regel: Eroeffnung ueber VAH, zwei Periodenschluesse in der VA -> Short am Ende der 2. Periode, Ziel VAL-Abstand."""
    dv, ctx = q01_day(); o930 = bm.et_ns(DAY, 9, 30)
    q = s9.signals(dv, s9.features(dv, ctx), hist20())["Q01"]
    assert len(q) == 1 and q[0]["side"] == -1 and q[0]["T"] == o930 + 90 * MIN, q          # 10:00 und 10:30 in der VA -> 11:00
    assert q[0]["target"] == 1050 - 1020 - 1
    dv2, _ = q01_day(); dv2.b["o"][dv2.k(o930)] = 1070                      # Eroeffnung in der VA -> kein Signal
    assert not s9.signals(dv2, s9.features(dv2, ctx), hist20())["Q01"]


def check_q05_rule():
    """3-Tage-Balance (identische VAs 1020..1080): Ausbruch um 11:00 ueber BH+2 mit positivem 5-min-Delta -> Long 11:05."""
    b = flat_bars(DAY, price=1050); dv0 = bm.Day(DAY, b); k = dv0.k(bm.et_ns(DAY, 11, 0))
    for c in ("o", "h", "l", "c"):
        b[c][k:] = 1090
    b["buy_vol"][k:] = 5
    dv = bm.Day(DAY, b)
    ctx = s9.context(DAY, [prof(f"p{i}", rth=(1000, 1100, 1050)) for i in range(3)], None)
    q = s9.signals(dv, s9.features(dv, ctx), hist20())["Q05"]
    assert len(q) == 1 and q[0]["side"] == 1 and q[0]["T"] == bm.et_ns(DAY, 11, 5) and q[0]["dist"] == 1090 - 1078, q
    b["sell_vol"][k:] = 9                                                   # Fluss gegen den Ausbruch -> kein Signal
    assert not s9.signals(bm.Day(DAY, b), s9.features(bm.Day(DAY, b), ctx), hist20())["Q05"]


def check_history_leak():
    h = hist20(); dv, ctx = q01_day(); f = s9.features(dv, ctx)
    s0 = s9.signals(dv, f, h)
    res, upd = s9.run_day(dv, ctx, h, True, TV, FEE)
    assert s0["Q01"] and res["sig"] == s0
    h2 = copy.deepcopy(h); h2.add(upd)
    assert s9.signals(dv, f, h2)["Q01"][0]["dist"] != s0["Q01"][0]["dist"]


def check_controls_and_limits():
    h = hist20()
    for sd in (7, 8, 9):
        dv = synth_day(sd)
        res, _ = s9.run_day(dv, rich_ctx(dv), h, True, TV, FEE)
        for hy in s9.HYPS:
            assert len(res["hyp"][hy]["S1"]) <= 3
            c = res["hyp"][hy]["CTRL"]
            assert set(c["dir"]) == set(s9.SEEDS) and set(c["time"]) == set(s9.SEEDS)
            for t in res["hyp"][hy]["S1"]:
                assert "exit_plan" in t


CHECKS = (check_value_area, check_build_profile, check_naked_poc, check_prefix_causal, check_q01_rule, check_q05_rule,
          check_history_leak, check_controls_and_limits)


class Study9Tests(unittest.TestCase):
    def test_value_area(self): check_value_area()
    def test_build_profile(self): check_build_profile()
    def test_naked_poc(self): check_naked_poc()
    def test_prefix_causal(self): check_prefix_causal()
    def test_q01_rule(self): check_q01_rule()
    def test_q05_rule(self): check_q05_rule()
    def test_history_leak(self): check_history_leak()
    def test_controls_and_limits(self): check_controls_and_limits()

    def test_mutants_detected(self):
        orig = {"px": bm.Day.px, "va": pf.value_area, "naked": s9.naked_pocs, "build": pf.build_profile, "run_day": s9.run_day}

        def px_look(self, T):
            k = self.k(T)
            return int(self.b["c"][min(k, self.n - 1)]) if self.n else None

        def va_single(prices, vol):                                         # Einzeltick- statt Paarschritt
            lo_p, hi_p = int(prices.min()), int(prices.max()); dense = np.zeros(hi_p - lo_p + 1); dense[prices - lo_p] = vol
            pi = int(np.argmax(dense)); lo = hi = pi; acc = dense[pi]; n = len(dense)
            while acc < 0.7 * dense.sum():
                up = dense[hi + 1] if hi < n - 1 else -1; dn = dense[lo - 1] if lo > 0 else -1
                if up >= dn: hi += 1; acc += dense[hi]
                else: lo -= 1; acc += dense[lo]
            return {"poc": lo_p + pi, "val": lo_p + lo, "vah": lo_p + hi, "high": hi_p, "low": lo_p, "volume": int(dense.sum()),
                    "vaVolume": int(dense[lo:hi + 1].sum())}

        def va_tie_high(prices, vol):
            r = orig["va"](prices, vol)
            lo_p = int(prices.min()); dense = np.zeros(int(prices.max()) - lo_p + 1); dense[prices - lo_p] = vol
            r["poc"] = lo_p + int(np.flatnonzero(dense == dense.max())[-1]); return r

        def naked_no_on(ctx):
            return orig["naked"](dict(ctx, onPrices=np.array([], dtype=np.int64)))

        def build_poor_top_only(day, p, v, s, t):
            cols, st = orig["build"](day, p, v, s, t)
            if "RTH" in st:
                m = cols["session"] == "RTH"; tp = dict(zip(cols["price"][m].tolist(), cols["tpo"][m].tolist()))
                st["RTH"]["poorHigh"] = tp.get(st["RTH"]["high"], 0) >= 2
            return cols, st

        def run_leak(dv, ctx, hist, trade, tv, fee):
            hist.add({"vals": {}, "roll": s9.s7.sd_roll(dv)})
            return orig["run_day"](dv, ctx, hist, trade, tv, fee)

        mutants = {"lookahead": ("px", px_look), "vaSingleStep": ("va", va_single), "pocTieHigh": ("va", va_tie_high),
                   "nakedIgnoresON": ("naked", naked_no_on), "poorTopOnly": ("build", build_poor_top_only),
                   "histLeak": ("run_day", run_leak)}
        detected = {}
        for name, (what, fn) in mutants.items():
            if what == "px":
                bm.Day.px = fn
            elif what == "va":
                pf.value_area = fn
            elif what == "naked":
                s9.naked_pocs = fn
            elif what == "build":
                pf.build_profile = fn
            else:
                s9.run_day = fn
            caught = False
            try:
                for c in CHECKS:
                    try:
                        c()
                    except (AssertionError, IndexError, TypeError, KeyError, ValueError):
                        caught = True; break
            finally:
                bm.Day.px = orig["px"]; pf.value_area = orig["va"]; s9.naked_pocs = orig["naked"]; pf.build_profile = orig["build"]
                s9.run_day = orig["run_day"]
            detected[name] = caught
        self.assertTrue(all(detected.values()), detected)


if __name__ == "__main__":
    unittest.main()
