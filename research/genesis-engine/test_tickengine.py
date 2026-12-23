"""Tests der Tick-Engine (Direktive 05 Â§2/Â§3). Start: python -m unittest test_tickengine"""
import os
import random
import zlib
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import tickengine as te  # noqa: E402
import verify_trades as vt  # noqa: E402
from risk import RiskManager  # noqa: E402

MS = 1_000_000
RISK = {"maxOpenPositions": 1, "maxContracts": 5, "maxRiskPerTradeUsd": 1000, "dailyLossLimitUsd": 100000}
FEES = 0.39          # je Seite, wie config/fees/amp-rithmic-mnq.example.json (Test liest die Kosten nicht aus config)
TV = 0.5


def cfg(**kw):
    base = dict(scale=1, tick_value=TV, fees_per_side=FEES, slippage_ticks=1, latency_ms=0.0, max_contracts=5)
    base.update(kw)
    return te.EngineConfig(**base)


def run(prices, strat, c=None, risk_cfg=None, sides=None, vols=None, step_ms=10, log=None):
    n = len(prices)
    ts = [i * step_ms * MS for i in range(n)]
    return te.run_day("2021-03-01", prices, vols or [1] * n, sides or [1] * n, ts, strat,
                      RiskManager(dict(risk_cfg or RISK), TV), c or cfg(), decision_log=log), ts


class At(te.TickStrategy):
    """Ein Signal bei Trade `at` (aus on_tick)."""
    name = "at"

    def __init__(self, at, sig_fn):
        self.at = at; self.fn = sig_fn

    def on_tick(self, tick, ctx):
        return self.fn(tick) if tick.i == self.at else None


def walk(n, seed, start=100000, big=False):
    r = random.Random(seed); p = [start]
    steps = (-9, -3, -2, -1, -1, 0, 1, 1, 2, 3, 9) if big else (-3, -2, -1, -1, 0, 1, 1, 2, 3)
    for _ in range(n - 1):
        p.append(p[-1] + r.choice(steps))
    return p


class StopAnchorTests(unittest.TestCase):
    # Astras Beispiel: Signal Long 28000 (112000 Ticks), Strukturstop 27990 (111960), Modell-Fill 28002 (112008)
    def test_structural_stop_does_not_move_with_worse_fill(self):
        prices = [112000] * 5 + [112007, 112010, 112020, 111990, 111959, 111950]
        sig = lambda t: te.Signal(1, te.StopSpec("STRUCTURAL_ABSOLUTE", price=111960), te.TargetSpec("NONE"))
        tr, _ = run(prices, At(4, sig), cfg(risk_budget_usd=100))
        x = tr[0]
        self.assertEqual((x.entry_px, x.stop_initial), (112008, 111960))
        self.assertEqual(x.contracts, 4)                          # vor der Order: 100 / ((112001-111960) * 0,5) = 4,9 -> 4
        self.assertAlmostEqual(x.actual_risk_usd, 48 * TV * 4)    # tatsaechliches Risiko 12 Punkte = 48 Ticks
        self.assertFalse(x.budget_exceeded)
        self.assertEqual((x.reason, x.exit_idx, x.exit_px), ("stop", 9, 111959 - 1))

    def test_fixed_distance_moves_with_fill(self):
        prices = [112000] * 5 + [112007, 112010, 111968, 111967]
        sig = lambda t: te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=40), te.TargetSpec("NONE"), contracts=1)
        x = run(prices, At(4, sig))[0][0]
        self.assertEqual((x.entry_px, x.stop_initial, x.exit_idx), (112008, 111968, 7))

    def test_budget_overrun_is_reported_not_resized(self):
        prices = [112000] * 5 + [112039, 112041, 112042]          # Luecke: Fill 112040 statt geplant 112001
        sig = lambda t: te.Signal(1, te.StopSpec("STRUCTURAL_ABSOLUTE", price=111920), te.TargetSpec("NONE"))
        x = run(prices, At(4, sig), cfg(risk_budget_usd=100))[0][0]
        self.assertEqual(x.contracts, 2)                          # 100 / (81 * 0,5) = 2,47 -> 2, danach unveraendert
        self.assertAlmostEqual(x.actual_risk_usd, 120 * TV * 2)
        self.assertTrue(x.budget_exceeded)
        self.assertEqual(x.reason, "session_end")                 # Regel KEEP: Position bleibt, nur dokumentiert

    def test_overrun_exit_rule(self):
        prices = [112000] * 5 + [112079, 112080, 112081, 112082]
        sig = lambda t: te.Signal(1, te.StopSpec("STRUCTURAL_ABSOLUTE", price=111920), te.TargetSpec("NONE"))
        x = run(prices, At(4, sig), cfg(risk_budget_usd=100, overrun_rule="EXIT_IF_OVER", overrun_factor=1.5))[0][0]
        self.assertEqual((x.reason, x.exit_idx, x.exit_px), ("protect_overrun", 6, 112080 - 1))

    def test_fill_behind_structural_stop_exits(self):
        prices = [112000] * 5 + [111950, 111955, 111956]
        sig = lambda t: te.Signal(1, te.StopSpec("STRUCTURAL_ABSOLUTE", price=111960), te.TargetSpec("NONE"), contracts=1)
        x = run(prices, At(4, sig))[0][0]
        self.assertIn("Fill hinter dem Stop -> Schutzausstieg", x.notes)
        self.assertEqual((x.exit_idx, x.reason), (6, "stop"))

    def test_other_fixed_anchors_and_atr(self):
        sp = te.StopSpec("SIGNAL_REFERENCE", ticks=10)
        self.assertEqual((sp.planned(1, 101, 100), sp.at_fill(1, 105, 100)), (90, 90))
        sp = te.StopSpec("PULLBACK_EXTREME", price=95, ticks=2)
        self.assertEqual((sp.at_fill(1, 105, 100), sp.at_fill(-1, 90, 100)), (93, 97))
        sp = te.StopSpec("POI_INVALIDATION", price=96, ticks=1)
        self.assertEqual(sp.at_fill(1, 130, 100), 95)
        sp = te.StopSpec("ATR_FROM_FILL", atr_ticks=7.2, atr_mult=1.5)        # ceil(10,8) = 11
        self.assertEqual((sp.at_fill(1, 105, 100), sp.at_fill(-1, 105, 100)), (94, 116))
        for bad in (lambda: te.StopSpec("ATR_FROM_FILL", atr_ticks=0, atr_mult=1), lambda: te.StopSpec("STRUCTURAL_ABSOLUTE"),
                    lambda: te.StopSpec("XYZ")):
            with self.assertRaises(ValueError):
                bad()

    def test_stop_on_wrong_side_is_rejected_before_order(self):
        log = []
        sig = lambda t: te.Signal(1, te.StopSpec("STRUCTURAL_ABSOLUTE", price=112010), te.TargetSpec("NONE"), contracts=1)
        tr, _ = run([112000] * 8, At(4, sig), log=log)
        self.assertEqual(tr, [])
        self.assertIn((4, "reject", "tick", "Stop auf falscher Seite"), log)

    def test_risk_too_large_for_minimum_size(self):
        log = []
        sig = lambda t: te.Signal(1, te.StopSpec("STRUCTURAL_ABSOLUTE", price=111700), te.TargetSpec("NONE"))
        tr, _ = run([112000] * 8, At(4, sig), cfg(risk_budget_usd=100), log=log)
        self.assertEqual(tr, []); self.assertTrue(any(e[1] == "reject" for e in log))


class TargetModelTests(unittest.TestCase):
    def test_target_models(self):
        t = te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=2)
        self.assertEqual(t.at_fill(1, 112008, 111960, 112001, 111960), 112008 + 96)
        t = te.TargetSpec("R_MULTIPLE_PLANNED_RISK", r=2)
        self.assertEqual(t.at_fill(1, 112008, 111960, 112001, 111960), 112008 + 82)
        self.assertEqual(te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=1.5).at_fill(-1, 100, 107, 100, 107), 100 - 11)  # ceil(10,5)
        self.assertEqual(te.TargetSpec("FIXED_TICKS", ticks=30).at_fill(-1, 100, 110, 0, 0), 70)
        self.assertEqual(te.TargetSpec("STRUCTURAL_TARGET", price=150).at_fill(1, 100, 90, 0, 0), 150)
        self.assertIsNone(te.TargetSpec("NONE").at_fill(1, 100, 90, 0, 0))
        for bad in (lambda: te.TargetSpec("FIXED_TICKS"), lambda: te.TargetSpec("NEXT_POI"), lambda: te.TargetSpec("R_MULTIPLE_ACTUAL_FILL")):
            with self.assertRaises(ValueError):
                bad()

    def test_next_poi_behind_fill_gives_no_target(self):
        prices = [1000] * 5 + [1006, 1007, 1008]
        sig = lambda t: te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=8), te.TargetSpec("NEXT_POI", price=1005),
                                  contracts=1)
        x = run(prices, At(4, sig))[0][0]
        self.assertIsNone(x.target_px); self.assertEqual(x.reason, "session_end")
        self.assertIn("Ziel auf falscher Seite des Fills -> kein Ziel", x.notes)

    def test_target_needs_one_tick_through(self):
        prices = [1000] * 5 + [1000, 1004, 1011, 1011, 1012]
        sig = lambda t: te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=8), te.TargetSpec("FIXED_TICKS", ticks=10),
                                  contracts=1)
        x = run(prices, At(4, sig))[0][0]
        self.assertEqual((x.entry_px, x.target_px, x.exit_idx, x.exit_px), (1001, 1011, 9, 1011))

    def test_all_anchor_target_combinations(self):
        """6 Stop-Anker x 6 Zielmodelle, Latenz 50 ms, Slippage 2, grosse Spruenge: Invarianten + unabhaengige Nachrechnung."""
        prices = walk(15000, 11, big=True)
        n = len(prices); ts = [i * 20 * MS for i in range(n)]
        for anchor in te.STOP_ANCHORS:
            for model in te.TARGET_MODELS:
                r = random.Random(zlib.crc32(f"{anchor}/{model}".encode()))   # stabil (kein Hash-Zufall)

                def mk(t, anchor=anchor, model=model, r=r):
                    s = 1 if r.random() < 0.5 else -1
                    st = te.StopSpec(anchor, price=t.price - s * r.randint(4, 30), ticks=r.randint(0, 3)) \
                        if anchor in ("STRUCTURAL_ABSOLUTE", "PULLBACK_EXTREME", "POI_INVALIDATION") else \
                        te.StopSpec(anchor, atr_ticks=r.uniform(3, 12), atr_mult=1.5) if anchor == "ATR_FROM_FILL" else \
                        te.StopSpec(anchor, ticks=r.randint(4, 30))
                    tg = te.TargetSpec(model, price=t.price + s * r.randint(-3, 40)) if model in ("STRUCTURAL_TARGET", "NEXT_POI") \
                        else te.TargetSpec(model, ticks=r.randint(5, 40)) if model == "FIXED_TICKS" \
                        else te.TargetSpec(model, r=r.choice((1, 1.5, 2))) if model.startswith("R_") else te.TargetSpec("NONE")
                    return te.Signal(s, st, tg)

                class Every(te.TickStrategy):
                    name = f"{anchor}/{model}"

                    def on_bar_close(self, bar, ctx):
                        return mk(ctx.tick) if ctx.position is None and r.random() < 0.5 else None

                c = cfg(risk_budget_usd=200, slippage_ticks=2, latency_ms=50)
                tr = te.run_day("2021-03-01", prices, [1] * n, [1] * n, ts, Every(), RiskManager(dict(RISK), TV), c)
                self.assertGreater(len(tr), 5, (anchor, model))
                from dataclasses import asdict
                errs = vt.verify_day([asdict(x) for x in tr], prices, ts,
                                     {"tickValue": TV, "feesPerSide": FEES, "slip": 2}, latency_ms=50)
                self.assertEqual(errs, [], (anchor, model))
                for x in tr:
                    self.assertTrue(x.target_px is None or x.side * (x.target_px - x.entry_px) > 0, (anchor, model, x))
                    if anchor in ("FIXED_DISTANCE_FROM_FILL", "ATR_FROM_FILL"):
                        self.assertGreater(x.side * (x.entry_px - x.stop_initial), 0)
                    self.assertGreaterEqual(x.contracts, 1)


class IntrabarTests(unittest.TestCase):
    class DeltaFlip(te.TickStrategy):
        """Long, wenn das laufende Delta der offenen Kerze von negativ auf positiv dreht UND der Preis die Triggerlinie
        um >= 1 Tick ueberschreitet - Entscheidung im laufenden Trade."""
        name = "delta-flip"

        def __init__(self, trigger):
            self.trigger = trigger; self.was_neg = False; self.deltas = {}

        def on_bar_update(self, bar, ctx):
            d = bar.ask - bar.bid; self.deltas[ctx.tick.i] = d
            if d < 0:
                self.was_neg = True
            if self.was_neg and d > 0 and ctx.tick.price >= self.trigger + 1 and ctx.position is None:
                return te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=8), te.TargetSpec("NONE"), contracts=1)
            return None

    def data(self):
        prices = [1000] * 100 + [1002, 1002, 1002, 1003, 1004] + [1004] * 10
        vols = [1] * 100 + [120, 40, 95, 70, 95] + [1] * 10
        sides = [0] * 100 + [-1, 1, 1, 1, 1] + [0] * 10
        return prices, vols, sides

    def test_signal_at_tick_104_entry_at_105(self):
        prices, vols, sides = self.data()
        st = self.DeltaFlip(1003); log = []
        tr, _ = run(prices, st, vols=vols, sides=sides, log=log)
        self.assertEqual([st.deltas[i] for i in range(100, 105)], [-120, -80, 15, 85, 180])
        orders = [e for e in log if e[1] == "order"]
        self.assertEqual(orders[0][0], 104)                       # nicht erst beim Kerzenschluss
        self.assertEqual((tr[0].signal_idx, tr[0].entry_idx, tr[0].entry_px), (104, 105, 1005))

    def test_latency_moves_fill_later(self):
        prices, vols, sides = self.data()
        tr, ts = run(prices, self.DeltaFlip(1003), c=cfg(latency_ms=250), vols=vols, sides=sides, step_ms=100)
        self.assertEqual(tr[0].entry_idx, 107)                    # erster Trade mit ts >= ts[104] + 250 ms
        self.assertGreaterEqual(tr[0].entry_ts - tr[0].signal_ts, 250 * MS)

    def test_risk_check_uses_signal_time_not_fill_time(self):
        minute = lambda ts: int(ts // (60_000 * MS)) % 1440
        rc = dict(RISK, tradingWindowsUtcMin=[[10, 20]])
        sig = lambda t: te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=8), te.TargetSpec("NONE"), contracts=1)
        # Signal in Minute 9 (59,99 s), Fill erst in Minute 10 -> abgelehnt
        prices = [1000] * 4
        ts = [9 * 60_000 * MS, 9 * 60_000 * MS + 59_990 * MS, 10 * 60_000 * MS + 200 * MS, 10 * 60_000 * MS + 300 * MS]
        tr = te.run_day("d", prices, [1] * 4, [1] * 4, ts, At(1, sig), RiskManager(rc, TV), cfg(latency_ms=100, minute_utc_fn=minute))
        self.assertEqual(tr, [])
        # Signal in Minute 19, Fill in Minute 20 -> genehmigt (Entscheidung zur Signalzeit)
        ts = [19 * 60_000 * MS, 19 * 60_000 * MS + 59_990 * MS, 20 * 60_000 * MS + 200 * MS, 20 * 60_000 * MS + 300 * MS]
        tr = te.run_day("d", prices, [1] * 4, [1] * 4, ts, At(1, sig), RiskManager(rc, TV), cfg(latency_ms=100, minute_utc_fn=minute))
        self.assertEqual(len(tr), 1); self.assertEqual(tr[0].entry_idx, 2)

    def test_limit_needs_trade_through(self):
        prices = [1002] * 3 + [1001, 1000, 1000, 999, 1003]
        sig = lambda t: te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=8), te.TargetSpec("NONE"), contracts=1,
                                  order_type="LIMIT", limit_price=1000)
        x = run(prices, At(2, sig))[0][0]
        self.assertEqual((x.entry_idx, x.entry_px, x.order_type), (6, 1000, "LIMIT"))
        sig2 = lambda t: te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=8), te.TargetSpec("NONE"), contracts=1,
                                   order_type="LIMIT", limit_price=1000, valid_ms=25)
        log = []
        self.assertEqual(run(prices, At(2, sig2), log=log)[0], [])
        self.assertTrue(any(e[1] == "cancel" for e in log))


class ManagementTests(unittest.TestCase):
    def sig(self, t):
        return te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=40), te.TargetSpec("NONE"), contracts=1)

    def test_break_even_after_20_ticks(self):
        prices = [1000] * 3 + [1000, 1010, 1021, 1015, 1001, 1000, 990]
        x = run(prices, At(2, self.sig), cfg(management=te.Management(be_after_ticks=20)))[0][0]
        self.assertEqual((x.entry_px, x.reason, x.exit_px, x.mfe_ticks), (1001, "stop", 1000, 20))

    def test_cost_covering_break_even(self):
        prices = [1000] * 3 + [1000, 1025, 1010, 1004, 1003]
        x = run(prices, At(2, self.sig), cfg(management=te.Management(be_after_ticks=20, cost_be=True)))[0][0]
        self.assertEqual(x.stop_px, 1001 + 3)                      # ceil(0,78 / 0,5) = 2 + 1 Tick Slippage
        self.assertGreater(x.net_usd, -1e-9)

    def test_trailing_only_in_profit_direction(self):
        prices = [1000] * 3 + [1000, 1030, 1025, 1040, 1031, 1029]
        x = run(prices, At(2, self.sig), cfg(management=te.Management(trail_ticks=10)))[0][0]
        self.assertEqual((x.stop_px, x.reason, x.exit_idx, x.exit_px), (1030, "stop", 8, 1028))   # MFE 39 - 10 = 29 ueber Fill 1001

    def test_daily_limits(self):
        rc = dict(RISK, maxTradesPerDay=2)
        sigs = te.TickStrategy()

        class Many(te.TickStrategy):
            name = "many"

            def on_tick(self, tick, ctx):
                return te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=2), te.TargetSpec("FIXED_TICKS", ticks=2),
                                 contracts=1)
        prices = [1000 + 4 * i for i in range(12)]               # jeder Trade: Fill +1, Ziel +2 -> +0,22 USD netto
        tr, _ = run(prices, Many(), risk_cfg=rc)
        self.assertEqual(len(tr), 2)
        tr, _ = run(prices, Many(), risk_cfg=RISK)
        self.assertGreater(len(tr), 3)
        rc = dict(RISK, dailyProfitStopUsd=0.4)
        tr, _ = run(prices, Many(), risk_cfg=rc)
        self.assertEqual(len(tr), 2); self.assertTrue(all(x.reason == "target" for x in tr))
        self.assertIsNotNone(sigs)

    def test_cost_reserve_blocks_trade_that_does_not_fit(self):
        rc = dict(RISK, dailyLossLimitUsd=5.0)
        sig = lambda t: te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=8), te.TargetSpec("NONE"), contracts=1)
        log = []
        self.assertEqual(run([1000] * 6, At(2, sig), risk_cfg=rc, log=log)[0], [])  # 8 * 0,5 = 4 + Kosten 0,78 + 0,5 > 5
        sig7 = lambda t: te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=7), te.TargetSpec("NONE"), contracts=1)
        self.assertEqual(len(run([1000] * 6, At(2, sig7), risk_cfg=rc)[0]), 1)       # 3,5 + 1,28 <= 5
        self.assertTrue(any(e[1] == "reject" and "Tagesspielraum" in e[3] for e in log))


class PrefixInvarianceTests(unittest.TestCase):
    class Busy(te.TickStrategy):
        """Viele Entscheidungen aus laufendem Delta, Kerzenstruktur und Position (alles nur aus Ereignissen)."""
        name = "busy"

        def __init__(self):
            self.cum = 0

        def on_tick(self, tick, ctx):
            self.cum += tick.volume * tick.side
            return None

        def on_bar_update(self, bar, ctx):
            if ctx.position is not None or len(ctx.bars) < 2:
                return None
            last = ctx.bars[-1]; d = bar.ask - bar.bid
            if last.c < last.o and d > 5 and ctx.tick.price >= last.h + 1:
                return te.Signal(1, te.StopSpec("PULLBACK_EXTREME", price=min(last.l, bar.l), ticks=2),
                                 te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=2), meta={"cum": self.cum})
            if last.c > last.o and d < -5 and ctx.tick.price <= last.l - 1:
                return te.Signal(-1, te.StopSpec("PULLBACK_EXTREME", price=max(last.h, bar.h), ticks=2),
                                 te.TargetSpec("R_MULTIPLE_PLANNED_RISK", r=2), meta={"cum": self.cum})
            return None

        def on_position_update(self, pos, ctx):
            if ctx.event == "bar_close" and pos.side * (ctx.last_closed.c - ctx.last_closed.o) < 0 and pos.mfe < 4:
                return {"exit": True, "why": "exit_signal"}
            return None

    class Cheat(te.TickStrategy):
        """Absichtlich fehlerhaft: schaut 3 Trades in die Zukunft (Datenquelle = bis dahin geladene Arrays)."""
        name = "cheat"

        def __init__(self, fut):
            self.fut = fut

        def on_tick(self, tick, ctx):
            i = tick.i
            if ctx.position is None and i + 3 < len(self.fut) and self.fut[i + 3] >= self.fut[i] + 3:
                return te.Signal(1, te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=6), te.TargetSpec("FIXED_TICKS", ticks=6),
                                 contracts=1)
            return None

    @staticmethod
    def day(n=12000, seed=5):
        r = random.Random(seed)
        prices = walk(n, seed)
        vols = [r.randint(1, 12) for _ in range(n)]; sides = [r.choice((-1, 1)) for _ in range(n)]
        ts = [i * 15 * MS + r.randint(0, 5) * MS for i in range(n)]
        return prices, vols, sides, ts

    def go(self, mk, prices, vols, sides, ts, k):
        log = []
        c = cfg(scale=2, risk_budget_usd=150, latency_ms=50, management=te.Management(be_after_ticks=12))
        tr = te.run_day("d", prices[:k], vols[:k], sides[:k], ts[:k], mk(prices[:k]), RiskManager(dict(RISK), TV), c,
                        decision_log=log)
        return tr, log

    @staticmethod
    def until(log, tr, k):
        lg = [e for e in log if e[0] < k and not (e[1] == "cancel" and e[3] == "Sessionende")
              and not (e[1] == "exit" and e[2] == "session_end")]
        return lg, [x for x in tr if x.exit_idx < k and x.reason != "session_end"]

    def test_decisions_equal_on_every_prefix(self):
        prices, vols, sides, ts = self.day()
        n = len(prices)
        mk = lambda fut: self.Busy()
        full_tr, full_log = self.go(mk, prices, vols, sides, ts, n)
        self.assertGreater(len(full_tr), 10)
        r = random.Random(1)
        cuts = sorted(r.sample(range(50, n), 25)) + [x.signal_idx + 1 for x in full_tr[:5]] + [x.entry_idx + 1 for x in full_tr[:5]]
        for k in cuts:
            tr, log = self.go(mk, prices, vols, sides, ts, k)
            self.assertEqual(self.until(log, tr, k), self.until(full_log, full_tr, k), k)

    def test_lookahead_strategy_is_detected(self):
        prices, vols, sides, ts = self.day(4000, 9)
        n = len(prices)
        mk = lambda fut: self.Cheat(fut)
        full_tr, full_log = self.go(mk, prices, vols, sides, ts, n)
        orders = [e[0] for e in full_log if e[1] == "order"]
        self.assertTrue(orders)
        k = orders[0] + 2
        tr, log = self.go(mk, prices, vols, sides, ts, k)
        self.assertNotEqual(self.until(log, tr, k), self.until(full_log, full_tr, k))


if __name__ == "__main__":
    unittest.main()


class FastExecEquivalenceTests(unittest.TestCase):
    """fastexec.run_signals muss fuer zufaellige Signale exakt dieselben Trades liefern wie die Tick-Engine."""

    def test_equal_to_tick_engine(self):
        import fastexec as fx
        from dataclasses import asdict
        total = 0
        for seed in range(80):
            r = random.Random(seed)
            n = r.choice((800, 3000, 9000))
            prices = walk(n, seed, big=seed % 2 == 0)
            ts = []
            x = 0
            for _ in range(n):
                x += r.choice((0, 0, 1, 3, 10, 40, 200)) * MS
                ts.append(x)
            sigs = []
            for i in sorted(r.sample(range(n), max(3, n // 150))):
                s = 1 if r.random() < 0.5 else -1
                kind = r.randrange(4)
                st = (te.StopSpec("STRUCTURAL_ABSOLUTE", price=prices[i] - s * r.randint(2, 40)) if kind == 0 else
                      te.StopSpec("FIXED_DISTANCE_FROM_FILL", ticks=r.randint(4, 40)) if kind == 1 else
                      te.StopSpec("ATR_FROM_FILL", atr_ticks=r.uniform(2, 15), atr_mult=1.5) if kind == 2 else
                      te.StopSpec("SIGNAL_REFERENCE", ticks=r.randint(3, 30)))
                tk = r.randrange(4)
                tg = (te.TargetSpec("R_MULTIPLE_ACTUAL_FILL", r=2) if tk == 0 else te.TargetSpec("FIXED_TICKS", ticks=r.randint(4, 60))
                      if tk == 1 else te.TargetSpec("NEXT_POI", price=prices[i] + s * r.randint(-5, 50)) if tk == 2 else te.TargetSpec("NONE"))
                sigs.append((i, te.Signal(s, st, tg, max_hold_ms=r.choice((None, None, 2000, 30000)),
                                          meta={"atr_ticks": r.uniform(2, 9)})))
            mg = r.choice((te.Management(), te.Management(be_after_ticks=r.randint(3, 20)), te.Management(be_after_r=1.0, cost_be=True),
                           te.Management(trail_ticks=r.randint(3, 15)), te.Management(trail_atr_mult=2.0),
                           te.Management(be_after_ticks=8, trail_ticks=12)))
            c = cfg(risk_budget_usd=r.choice((None, 60, 150)), slippage_ticks=r.choice((1, 2)), latency_ms=r.choice((0, 50, 250)),
                    management=mg, overrun_rule=r.choice(("KEEP", "EXIT_IF_OVER")), min_stop_ticks=r.choice((0, 8)),
                    flat_ts=r.choice((None, ts[int(n * 0.8)])), last_entry_ts=r.choice((None, ts[int(n * 0.7)])))
            rc = dict(RISK, maxTradesPerDay=r.choice((None, 5)), dailyLossLimitUsd=r.choice((100000, 60)))
            a = te.run_day("d", prices, [1] * n, [1] * n, ts, fx.ReplaySignals(sigs), RiskManager(dict(rc), TV), c, module="m")
            b = fx.run_signals("d", prices, ts, sigs, RiskManager(dict(rc), TV), c, module="m")
            total += len(a)
            self.assertEqual([asdict(x) for x in a], [asdict(x) for x in b], seed)
        self.assertGreater(total, 500)
