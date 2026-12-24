"""Tests C02X (nur synthetische Daten, keine reservierten Daten): harte Sperre (Flag, Lock, Register je Tag), Flat 15:59,
Identitaet zu Studie 11 bis auf den Flat, Placebo (a'') nur nach dem Signal, Tick/Balken-Gueltigkeit, Bau in den separaten
Cache, Kriterien K1-K7, Mutationsprobe."""
from __future__ import annotations

import json
import os
import shutil
import sys
import tempfile
import unittest
from datetime import date

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import study_c02x as sx  # noqa: E402  (zuerst: Mutationsprobe laedt aus dem Testordner)
import build_bars_x as bx  # noqa: E402
import study11 as s11  # noqa: E402
import audit_c02 as au  # noqa: E402
import bars1m  # noqa: E402
import batch1m as b6  # noqa: E402
import research_register as rr  # noqa: E402
import test_batch1m as tb  # noqa: E402
from test_study11 import hist_with  # noqa: E402

TV, FEE = 0.5, 0.39
MIN = b6.MIN_NS
D19, D20 = "2019-06-03", "2020-06-03"


def trend_ticks(day: str, seed: int = 3, drift: int = 2):
    p, v, s, t = tb.synth_ticks(seed, day)
    o930 = b6.et_ns(day, 9, 30)
    p = p + np.where(t >= o930, ((t - o930) // MIN) * drift // 10, 0)
    return p, v, s, t


def bars_of(day, ticks):
    p, v, s, t = ticks
    return bars1m.build_bars(day, p, v, s, t, bars1m.session_start_ns(day))


def fake_lock(tmp: str, good: bool = True) -> str:
    f = "research/genesis-engine/research_split.json"
    lk = {"version": "test", "frozenUtc": "2026-12-24T00:00:00Z", "experimentRunsAtFreeze": 75,
          "sha256": {f: rr.sha256(os.path.join(rr.REPO, f)) if good else "0" * 64}}
    path = os.path.join(tmp, "lock.json")
    with open(path, "w", encoding="utf-8") as fh:
        json.dump(lk, fh)
    return path


def synth_result(day: str, seed: int, drift: int = 2):
    ticks = trend_ticks(day, seed, drift)
    res, _ = sx.run_day_x(bars_of(day, ticks), day, hist_with(0.0004, 50010.0), True, TV, FEE)
    p, _, _, t = ticks
    res["ticks"] = sx.tick_rows(day, p, t, res["trades"], TV, FEE)
    res["block"] = "Y2019" if day[:4] == "2019" else "Y2020"
    return res


# --------------------------------------------------------------------------------------------- Pruefungen (auch fuer Mutanten)
def check_gate():
    tmp = tempfile.mkdtemp()
    try:
        for bad in (None, "", "morgen", "2999-01-01"):
            try:
                sx.gate(bad, fake_lock(tmp))
            except sx.GateError:
                pass
            else:
                raise AssertionError(f"Sperre ohne gueltiges Freigabedatum offen: {bad!r}")
        for lock in (os.path.join(tmp, "fehlt.json"), fake_lock(tmp, good=False)):
            try:
                sx.gate("2026-12-24", lock, today=date(2026, 12, 24))
            except sx.GateError:
                pass
            else:
                raise AssertionError(f"Sperre ohne gueltigen Lock offen: {lock}")
        v = sx.gate("2026-12-24", fake_lock(tmp), today=date(2026, 12, 24))
        assert v["ok"] and v["approvedByUser"] == "2026-12-24"
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def check_register_per_day():
    assert sx.use_day("2019-05-06") == ("Y2019", "robustness")
    assert sx.use_day("2020-03-02") == ("Y2020", "stress")
    for day in ("2019-03-04", "2021-01-04", "2022-06-15", "2024-09-03", "2025-02-03"):   # vor Y2019, DEV, VAL, FINAL
        try:
            sx.use_day(day)
        except rr.RegisterViolation:
            continue
        raise AssertionError(f"Registerpruefung laesst {day} zu")


def check_build_gate_before_data():
    tmp = tempfile.mkdtemp(); cache = os.path.join(tmp, "cache")
    try:
        for approved, lock in ((None, fake_lock(tmp)), ("2026-12-24", os.path.join(tmp, "fehlt.json"))):
            try:
                bx.build(approved, cache=cache, root=os.path.join(tmp, "keinroot"), lock=lock, state_dir=os.path.join(tmp, "st"))
            except sx.GateError:
                pass
            else:
                raise AssertionError("build_bars_x ohne Freigabe/Lock gestartet")
            assert not os.path.exists(cache), "Cache vor der Sperre angelegt"
        try:
            bx.build("2026-12-24", cache=cache, lock=fake_lock(tmp), start="2021-01-04", end="2021-02-01",
                     state_dir=os.path.join(tmp, "st"))
        except (sx.GateError, rr.RegisterViolation):
            pass
        else:
            raise AssertionError("build_bars_x baut DEV-Tage")
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def check_flat_1559():
    b = bars_of(D19, trend_ticks(D19))
    dvx = sx.DayX(D19, b)
    assert dvx.flat == b6.flat_ns(D19) == b6.et_ns(D19, 15, 59)
    assert s11.Day11(D19, b).flat == b6.session_end_ns(D19) - MIN                  # Studie 11: 16:59 (Abweichung)
    res = synth_result(D19, 5)                                                 # Seed 5: Position bis Schluss gehalten
    tr = res["trades"]["S1"]
    assert tr, "Trendtag ohne Trade"
    assert res["flat"] == dvx.flat
    for t in tr:
        assert t["exit_plan"] <= dvx.flat and t["exit_ts"] <= b6.et_ns(D19, 16, 0), t
    assert tr[-1]["exit_plan"] == dvx.flat                                       # offene Position bis 15:59
    assert any(t["exit_plan"] == b6.session_end_ns(D19) - MIN for t in res["flat1659"])   # Bericht-Variante 16:59


def check_identity_to_study11():
    """Bis auf den Flat identisch: Historie wie Studie 11; Trades = Studie-11-Trades mit Ausstieg min(Plan, 15:59) (Audit-Weg)."""
    for day, sd in ((D19, 3), (D20, 7)):
        b = bars_of(day, trend_ticks(day, sd)); h = hist_with(0.0004, 50010.0)
        res, upd = sx.run_day_x(b, day, h, True, TV, FEE)
        dv11 = s11.Day11(day, b); _, upd11 = s11.run_day(dv11, h, False, TV, FEE)
        assert upd["pc"] == upd11["pc"] and np.array_equal(upd["na"], upd11["na"], equal_nan=True)
        ref = s11.na_run(dv11, s11.na_checks(dv11, h), b6._cat_stop(h.h6), 1, TV, FEE)
        f15 = b6.flat_ns(day)
        ref15 = [b6.simulate_one(dv11, t["T"], t["side"], t["dist"], min(t["exit_plan"], f15), 1, TV, FEE) for t in ref]
        got = res["trades"]["S1"]
        assert [(t["T"], t["side"], t["net"]) for t in got] == [(t["T"], t["side"], t["net"]) for t in ref15]


def check_a2_after_signal():
    b = bars_of(D19, trend_ticks(D19)); dvx = sx.DayX(D19, b)
    T = b6.et_ns(D19, 13, 0)
    trs = [{"T": T, "side": 1, "dist": 400, "exit_plan": T + 30 * MIN}]
    seen = []; orig = b6.simulate_one

    def spy(dv_, T2, side, dist, ex, *a, **k):
        seen.append((T2, ex)); return orig(dv_, T2, side, dist, ex, *a, **k)
    b6.simulate_one = spy
    try:
        out = au.fixed_exit_pair(dvx, trs, TV, FEE)
    finally:
        b6.simulate_one = orig
    assert len(out["placebo"]) >= 20
    lim = min(dvx.flat, b6.et_ns(D19, 15, 30))
    assert len(seen) == 21 and all(T <= t2 < lim and ex == dvx.flat for t2, ex in seen), seen[:3]


def check_tick_validity():
    days = [synth_result(D19, 3), synth_result(D20, 7)]
    v = sx.tick_validity(days)
    assert v["valid"] and v["meanAbsDelta"] < 1e-6 and v["rows"] == v["barTrades"] > 0, v
    bad = [dict(d, ticks=[dict(r, tickNet=r["barNet"] + 2.0) for r in d["ticks"]]) for d in days]
    assert not sx.tick_validity(bad)["valid"]
    ok = [dict(d, ticks=[dict(r, tickNet=r["barNet"] + 0.5) for r in d["ticks"]]) for d in days]
    assert sx.tick_validity(ok)["valid"]
    miss = [dict(days[0], ticks=[dict(days[0]["ticks"][0], tickNet=None)] + days[0]["ticks"][1:]), days[1]]
    assert not sx.tick_validity(miss)["valid"]
    ev = sx.evaluate(bad, TV, FEE)
    assert not ev["valid"] and not ev["pass"]


def check_criteria_k7():
    days = [synth_result(D19, 3), synth_result(D20, 7)]
    ev = sx.evaluate(days, TV, FEE)
    assert set(ev["criteria"]) == {f"K{i}" for i in range(1, 8)}
    assert set(ev["blocks"]) == {"Y2019", "Y2020"} and ev["total"]["trades"] == sum(b["trades"] for b in ev["blocks"].values())
    # K7 verfehlt (Placebo schlaegt echt) -> nicht bestanden, auch wenn alles andere stimmt
    tot = dict(ev["total"], a2=dict(ev["total"]["a2"], p=0.5))
    k = sx.criteria(tot, ev["blocks"])
    assert k["K7"] is False
    tot2 = dict(ev["total"], a2=dict(ev["total"]["a2"], p=0.0))
    assert sx.criteria(tot2, ev["blocks"])["K7"] is True


def check_build_synthetic():
    """End-to-end auf synthetischer Tick-DB: Bau nur in den separaten Cache, Register je Tag, PARTIAL uebersprungen, Fortsetzung."""
    import pyarrow as pa
    import pyarrow.parquet as pq
    tmp = tempfile.mkdtemp(); root = os.path.join(tmp, "tick"); cache = os.path.join(tmp, "bars1m_x")
    try:
        for day, status in ((D19, "COMPLETE_SINGLE_SOURCE"), ("2019-06-04", "PARTIAL")):
            d = os.path.join(root, "MNQ", "MNQ.CONT", "2019"); os.makedirs(d, exist_ok=True)
            p, v, s, t = trend_ticks(day)
            pq.write_table(pa.table({"timestamp_utc": t, "price_ticks": p, "volume": v, "side": s}), os.path.join(d, f"{day}.parquet"))
            with open(os.path.join(d, f"{day}.manifest.json"), "w", encoding="utf-8") as fh:
                json.dump({"status": status}, fh)
        kw = dict(cache=cache, root=root, lock=fake_lock(tmp), state_dir=os.path.join(tmp, "st"), start="2019-05-06", end="2019-12-31")
        m = bx.build("2026-12-24", **kw)
        assert m["complete"] and m["days"] == [D19] and m["skipped"] == {"2019-06-04": "PARTIAL"}, m
        got = sx.load_xbars(D19, cache); ref = bars_of(D19, trend_ticks(D19))
        assert all(np.array_equal(np.asarray(got[k]), np.asarray(ref[k])) for k in bars1m.COLS)
        assert not os.path.exists(bars1m.bar_path(D19))                          # nie in den DEV-Cache
        assert sx.x_days(cache) == [D19]
        m2 = bx.build("2026-12-24", **kw)                                          # Fortsetzung: nichts neu
        assert m2["days"] == [D19] and m2["complete"]
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


CHECKS = (check_gate, check_register_per_day, check_build_gate_before_data, check_flat_1559, check_identity_to_study11,
          check_a2_after_signal, check_tick_validity, check_criteria_k7)


class C02X(unittest.TestCase):
    def test_gate(self): check_gate()
    def test_register_per_day(self): check_register_per_day()
    def test_build_gate_before_data(self): check_build_gate_before_data()
    def test_flat_1559(self): check_flat_1559()
    def test_identity_to_study11(self): check_identity_to_study11()
    def test_a2_after_signal(self): check_a2_after_signal()
    def test_tick_validity(self): check_tick_validity()
    def test_criteria_k7(self): check_criteria_k7()
    def test_build_synthetic(self): check_build_synthetic()

    def test_cli_refuses_without_flag(self):
        self.assertEqual(sx.main(["run"]), 2)
        self.assertEqual(sx.main(["report"]), 2)
        self.assertEqual(sx.main(["freeze", "--version", "x"]), 2)
        self.assertEqual(bx.main([]), 2)

    def test_mutants_detected(self):
        o = {"DayX": sx.DayX, "gate": sx.gate, "use_day": sx.use_day, "fep": au.fixed_exit_pair, "lim": sx.MAX_MEAN_ABS_DELTA,
             "tv": sx.tick_validity, "crit": sx.criteria}

        def gate_no_lock(approved, lock_path=None, today=None):
            if not approved:
                raise sx.GateError("x")
            d = date.fromisoformat(approved)
            if d > (today or date.today()):
                raise sx.GateError("x")
            return {"ok": True, "approvedByUser": approved}

        def gate_no_flag(approved, lock_path=None, today=None):
            return o["gate"](approved or "2026-12-24", lock_path, today or date(2026, 12, 24))

        def fep_early(dv, trades, tv, fee):
            out = {}
            for seed in au.SEEDS:
                rng = np.random.default_rng([seed, 9]); tot = 0.0
                for tr in trades:
                    T2 = tr["T"] - int(rng.integers(1, 60)) * MIN
                    r2 = b6.simulate_one(dv, T2, tr["side"], tr["dist"], dv.flat, 1, tv, fee); tot += r2["net"] if r2 else 0.0
                out[seed] = tot
            r = b6.simulate_one(dv, trades[0]["T"], trades[0]["side"], trades[0]["dist"], dv.flat, 1, tv, fee) if trades else None
            return {"real": r["net"] if r else 0.0, "placebo": out}

        def tv_ignore_missing(td):
            v = o["tv"]([dict(d, ticks=[r for r in d.get("ticks", []) if r["tickNet"] is not None]) for d in td])
            return v | {"valid": v["meanAbsDelta"] <= sx.MAX_MEAN_ABS_DELTA}

        def crit_no_k7(tot, blocks):
            k = o["crit"](tot, blocks); k["K7"] = True; return k

        mutants = {"flat1659": ("DayX", s11.Day11), "gateNoLock": ("gate", gate_no_lock), "gateNoFlag": ("gate", gate_no_flag),
                   "noRegisterPerDay": ("use_day", lambda day: ("Y2019", "robustness")), "placeboBeforeSignal": ("fep", fep_early),
                   "tickLimitLoose": ("lim", 100.0), "tickMissingIgnored": ("tv", tv_ignore_missing), "k7Ignored": ("crit", crit_no_k7)}
        detected = {}
        for name, (what, fn) in mutants.items():
            if what == "fep":
                au.fixed_exit_pair = fn
            else:
                setattr(sx, {"DayX": "DayX", "gate": "gate", "use_day": "use_day", "lim": "MAX_MEAN_ABS_DELTA", "tv": "tick_validity",
                             "crit": "criteria"}[what], fn)
            caught = False
            try:
                for c in CHECKS:
                    try:
                        c()
                    except (AssertionError, IndexError, TypeError, KeyError, ValueError):
                        caught = True; break
            finally:
                sx.DayX = o["DayX"]; sx.gate = o["gate"]; sx.use_day = o["use_day"]; au.fixed_exit_pair = o["fep"]
                sx.MAX_MEAN_ABS_DELTA = o["lim"]; sx.tick_validity = o["tv"]; sx.criteria = o["crit"]
            detected[name] = caught
        self.assertTrue(all(detected.values()), detected)


if __name__ == "__main__":
    unittest.main()
