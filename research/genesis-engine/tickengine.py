"""Ereignisgetriebene Tick-Engine (GENESIS, Direktive 05 §2/§3) - jede Entscheidung zum tatsaechlichen Ereigniszeitpunkt.

Jeder Einzeltrade wird in Feed-Reihenfolge verarbeitet. Je Trade i gilt diese feste Reihenfolge:
  1. Ausfuehrung schon bestehender Auftraege mit Trade i (Einstieg, Stop-Aenderung, Markt-Ausstieg, Stop/Ziel).
     Ein Auftrag aus Entscheidung bei Trade k kann fruehestens mit Trade j > k gefuellt werden, und erst wenn
     ts[j] >= ts[k] + Latenz. Signalzeit, Orderzeit und Fill-Zeit werden getrennt protokolliert.
  2. Kerzenbau mit Trade i (RangeXvStream). Schliesst Trade i eine Kerze (Bruchtrade), ist der Abschluss JETZT bekannt:
     on_bar_close(alte Kerze), danach on_bar_open(neue Kerze).
  3. on_tick(Trade i), on_bar_update(offene Kerze inkl. Trade i), bei offener Position on_position_update().
  Entscheidungen in Schritt 2/3 sehen nur Trades <= i. Die Engine gibt der Strategie keine Arrays, nur Ereignisse.

Risiko VOR der Order: Positionsgroesse aus Risikobudget, geplantem Stop und konservativer Slippage-Reserve, Pruefung im
RiskManager mit der Signalzeit (nicht der Fill-Zeit). Nach dem Fill: tatsaechliches Risiko und Budgetueberschreitung
werden ausgewiesen; vorab definierte Schutzregel (overrunRule). Kein nachtraegliches Verkleinern der Position.

Stop-Anker (StopSpec.anchor):
  STRUCTURAL_ABSOLUTE  fester Strukturpreis (price - side*ticks); verschiebt sich bei schlechterem Fill NICHT
  SIGNAL_REFERENCE     Signalpreis - side*ticks; fest ab Signal
  PULLBACK_EXTREME     Extrem des Ruecksetzers - side*ticks; fest
  POI_INVALIDATION     POI-Preis - side*ticks; fest
  FIXED_DISTANCE_FROM_FILL  Fill - side*ticks
  ATR_FROM_FILL        Fill - side*ceil(atr_mult * atr_ticks) (ATR zur Signalzeit)
Zielmodelle (TargetSpec.model): FIXED_TICKS (ab Fill), STRUCTURAL_TARGET, NEXT_POI (fester Preis; ungueltig, wenn auf der
falschen Seite des Fills -> kein Ziel, vermerkt), R_MULTIPLE_ACTUAL_FILL (r * |Fill - Stop|), R_MULTIPLE_PLANNED_RISK
(r * |geplanter Einstieg - geplanter Stop|), NONE.
Ausfuehrung: Markt-Einstieg Preis des Fill-Trades + Slippage gegen uns. Limit nur, wenn ein Trade den Limitpreis um >= 1 Tick
durchhandelt (Fuellung zum Limit). Stop: erster Trade auf/hinter dem Stop, Fuellung zum schlechteren Preis aus Stop und
Trade minus Slippage. Ziel: Trade >= 1 Tick hinter dem Ziel, Fuellung zum Ziel. Stop vor Ziel. Sessionende: letzter Trade
minus Slippage.
"""
from __future__ import annotations

import math
from dataclasses import dataclass, field

import rangexv as rx
from risk import RiskManager, TradeSignal

STOP_ANCHORS = ("STRUCTURAL_ABSOLUTE", "SIGNAL_REFERENCE", "PULLBACK_EXTREME", "POI_INVALIDATION",
                "FIXED_DISTANCE_FROM_FILL", "ATR_FROM_FILL")
FIXED_ANCHORS = {"STRUCTURAL_ABSOLUTE", "SIGNAL_REFERENCE", "PULLBACK_EXTREME", "POI_INVALIDATION"}
TARGET_MODELS = ("FIXED_TICKS", "STRUCTURAL_TARGET", "NEXT_POI", "R_MULTIPLE_ACTUAL_FILL", "R_MULTIPLE_PLANNED_RISK", "NONE")


@dataclass(frozen=True)
class StopSpec:
    anchor: str
    price: int | None = None          # Strukturpreis / Pullback-Extrem / POI
    ticks: int = 0                    # Abstand bzw. Versatz hinter dem Preis
    atr_ticks: float | None = None
    atr_mult: float | None = None

    def __post_init__(self):
        if self.anchor not in STOP_ANCHORS:
            raise ValueError(f"unbekannter Stop-Anker {self.anchor}")
        if self.anchor in ("STRUCTURAL_ABSOLUTE", "PULLBACK_EXTREME", "POI_INVALIDATION") and self.price is None:
            raise ValueError(f"{self.anchor} braucht einen Preis")
        if self.anchor == "ATR_FROM_FILL" and (not self.atr_ticks or not self.atr_mult or self.atr_ticks <= 0):
            raise ValueError("ATR_FROM_FILL braucht atr_ticks > 0 und atr_mult")

    def _dist(self) -> int:
        if self.anchor == "ATR_FROM_FILL":
            return max(1, math.ceil(self.atr_mult * self.atr_ticks))
        return int(self.ticks)

    def fixed_price(self, side: int, ref: int) -> int | None:
        """Fester Stoppreis (unabhaengig vom Fill) oder None fuer Fill-relative Anker."""
        if self.anchor == "SIGNAL_REFERENCE":
            return ref - side * int(self.ticks)
        if self.anchor in FIXED_ANCHORS:
            return int(self.price) - side * int(self.ticks)
        return None

    def planned(self, side: int, entry_est: int, ref: int) -> int:
        fp = self.fixed_price(side, ref)
        return fp if fp is not None else entry_est - side * self._dist()

    def at_fill(self, side: int, fill: int, ref: int) -> int:
        fp = self.fixed_price(side, ref)
        return fp if fp is not None else fill - side * self._dist()


@dataclass(frozen=True)
class TargetSpec:
    model: str = "NONE"
    price: int | None = None
    ticks: int | None = None
    r: float | None = None

    def __post_init__(self):
        if self.model not in TARGET_MODELS:
            raise ValueError(f"unbekanntes Zielmodell {self.model}")
        if self.model in ("STRUCTURAL_TARGET", "NEXT_POI") and self.price is None:
            raise ValueError(f"{self.model} braucht einen Preis")
        if self.model == "FIXED_TICKS" and (not self.ticks or self.ticks <= 0):
            raise ValueError("FIXED_TICKS braucht ticks > 0")
        if self.model.startswith("R_MULTIPLE") and (not self.r or self.r <= 0):
            raise ValueError("R-Vielfaches braucht r > 0")

    def planned(self, side: int, entry_est: int, stop_planned: int) -> int | None:
        return self.at_fill(side, entry_est, stop_planned, entry_est, stop_planned)

    def at_fill(self, side: int, fill: int, stop: int, entry_plan: int, stop_plan: int) -> int | None:
        m = self.model
        if m == "NONE":
            return None
        if m == "FIXED_TICKS":
            return fill + side * int(self.ticks)
        if m in ("STRUCTURAL_TARGET", "NEXT_POI"):
            return int(self.price)
        dist = abs(fill - stop) if m == "R_MULTIPLE_ACTUAL_FILL" else abs(entry_plan - stop_plan)
        return fill + side * max(1, math.ceil(self.r * dist - 1e-9))


@dataclass
class Signal:
    """Von der Strategie geliefert. Wird nie selbst zur Order: Engine + RiskManager entscheiden."""
    side: int
    stop: StopSpec
    target: TargetSpec = TargetSpec()
    contracts: int | None = None          # None = Groesse aus Risikobudget
    order_type: str = "MARKET"            # MARKET | LIMIT
    limit_price: int | None = None
    valid_ms: int | None = None           # Gueltigkeit eines Limit-Auftrags
    max_hold_ms: int | None = None        # Time-Exit (Markt) ab Fill
    tag: str = ""
    meta: dict = field(default_factory=dict)


@dataclass
class Management:
    """Vorab festgelegte, mechanische Positionsfuehrung (zusaetzlich zu Strategie-Rueckgaben)."""
    be_after_ticks: int | None = None
    be_after_r: float | None = None
    be_offset_ticks: int = 0
    cost_be: bool = False                 # Break-even inkl. Kosten (Gebuehren + Slippage gedeckt)
    trail_ticks: int | None = None
    trail_atr_mult: float | None = None   # Volatilitaets-Trailing, ATR aus Signal-meta['atr_ticks']


@dataclass
class EngineConfig:
    scale: int
    tick_value: float
    fees_per_side: float
    slippage_ticks: int = 1
    latency_ms: float = 0.0
    risk_budget_usd: float | None = None
    min_contracts: int = 1
    max_contracts: int = 1
    slip_reserve_ticks: int | None = None   # konservative Reserve fuer die Groessenberechnung (Standard = Slippage)
    overrun_rule: str = "KEEP"              # KEEP | EXIT_IF_OVER
    overrun_factor: float = 1.5             # EXIT_IF_OVER: Ausstieg, wenn tatsaechliches Risiko > Faktor * Budget
    management: Management = field(default_factory=Management)
    minute_utc_fn: object = None            # ts_ns -> Minute fuer Handelsfenster (Signalzeit)
    min_stop_ticks: int = 0                 # Mikroscalping-Schutz: geplanter Stopabstand < Wert -> Ablehnung
    last_entry_ts: int | None = None        # keine neuen Signale ab diesem Zeitpunkt
    flat_ts: int | None = None              # Flat-Zwang: offene Position/Auftrag am ersten Trade >= flat_ts schliessen

    @property
    def reserve(self) -> int:
        return self.slippage_ticks if self.slip_reserve_ticks is None else self.slip_reserve_ticks


@dataclass
class Tick:
    i: int
    ts: int
    price: int
    volume: int
    side: int


@dataclass
class Position:
    module: str
    side: int
    contracts: int
    signal_idx: int
    signal_ts: int
    order_ts: int
    entry_idx: int
    entry_ts: int
    entry_px: int
    stop: int
    stop_initial: int
    target: int | None
    planned_entry: int
    planned_stop: int
    planned_risk_usd: float
    actual_risk_usd: float
    budget_usd: float | None
    budget_exceeded: bool
    anchor: str
    target_model: str
    tag: str
    meta: dict
    order_type: str = "MARKET"
    exit_by_ts: int | None = None
    mfe: int = 0
    mae: int = 0
    notes: list = field(default_factory=list)


@dataclass
class TickTrade:
    module: str
    day: str
    side: int
    contracts: int
    signal_idx: int
    signal_ts: int
    order_ts: int
    entry_idx: int
    entry_ts: int
    entry_px: int
    exit_idx: int
    exit_ts: int
    exit_px: int
    reason: str
    gross_ticks: int
    fees_usd: float
    net_usd: float
    stop_initial: int
    stop_px: int
    target_px: int | None
    planned_risk_usd: float
    actual_risk_usd: float
    budget_exceeded: bool
    mfe_ticks: int
    mae_ticks: int
    anchor: str
    target_model: str
    tag: str = ""
    notes: list = field(default_factory=list)
    meta: dict = field(default_factory=dict)
    order_type: str = "MARKET"


class TickStrategy:
    """Basisklasse. Rueckgabe einer Signal-Instanz = Wunsch nach Einstieg (nur wenn flach und kein Auftrag offen)."""
    name = "tick-base"

    def on_session_start(self, ctx) -> None: ...
    def on_tick(self, tick: Tick, ctx) -> Signal | None: return None
    def on_bar_open(self, bar: rx.Bar, ctx) -> Signal | None: return None
    def on_bar_update(self, bar: rx.Bar, ctx) -> Signal | None: return None
    def on_bar_close(self, bar: rx.Bar, ctx) -> Signal | None: return None
    def on_session_end(self, ctx) -> None: ...
    def on_order_submitted(self, order: dict, ctx) -> None: ...
    def on_fill(self, pos: Position, ctx) -> None: ...

    def on_position_update(self, pos: Position, ctx) -> dict | None:
        """Optional {'stop': neuer Stop} (nur in Gewinnrichtung) oder {'exit': True}."""
        return None


class BarStrategyAdapter(TickStrategy):
    """Alte Kerzenschluss-Strategien (on_bar/manage) ueber die Tick-Engine: Entscheidung beim Bruchtrade."""

    def __init__(self, inner, feat=None, stop_anchor: str = "FIXED_DISTANCE_FROM_FILL", target_model: str = "FIXED_TICKS"):
        self.inner = inner; self.name = getattr(inner, "name", "bar"); self.feat = feat
        self.anchor = stop_anchor; self.tmodel = target_model; self._f = {}

    def on_bar_close(self, bar, ctx):
        if bar.closed_by == "session_end":
            return None
        self._f = self.feat.on_bar(bar) if self.feat else {}
        if ctx.position is not None:
            return None
        ts = self.inner.on_bar(bar, self._f, {"day": ctx.day, "barIndex": len(ctx.bars) - 1})
        if ts is None:
            return None
        ref = ts.entry_ref; side = ts.side
        if self.anchor == "FIXED_DISTANCE_FROM_FILL":
            st = StopSpec(self.anchor, ticks=abs(ref - ts.stop))
        else:
            st = StopSpec("STRUCTURAL_ABSOLUTE", price=ts.stop)
        if ts.target is None:
            tg = TargetSpec("NONE")
        elif self.tmodel == "FIXED_TICKS":
            tg = TargetSpec("FIXED_TICKS", ticks=abs(ts.target - ref))
        else:
            tg = TargetSpec("STRUCTURAL_TARGET", price=ts.target)
        return Signal(side, st, tg, contracts=ts.contracts, tag=ts.tag)

    def on_position_update(self, pos, ctx):
        if ctx.event != "bar_close" or ctx.last_closed is None:
            return None
        ns = self.inner.manage({"side": pos.side, "stop": pos.stop, "entry_px": pos.entry_px}, ctx.last_closed, self._f)
        return {"stop": ns} if ns is not None else None

    def on_session_end(self, ctx):
        if self.feat:
            self.feat.end_of_day()
        self.inner.end_of_day()


class Ctx:
    """Was eine Strategie sehen darf: Tag, abgeschlossene Kerzen, offene Kerze, eigene Position, letzter Trade."""

    def __init__(self, day: str, stream: rx.RangeXvStream):
        self.day = day; self._stream = stream
        self.position: Position | None = None; self.pending: dict | None = None
        self.tick: Tick | None = None; self.event = ""; self.last_closed: rx.Bar | None = None
        self.session_end = False

    @property
    def bars(self) -> list[rx.Bar]:
        return self._stream.closed

    @property
    def cur(self) -> rx.Bar | None:
        return self._stream.cur


def run_day(day: str, price, volume, side, ts, strategy: TickStrategy, risk: RiskManager, cfg: EngineConfig,
            decision_log: list | None = None, module: str | None = None) -> list[TickTrade]:
    p = [int(x) for x in price]; t = [int(x) for x in ts]
    vol = [int(x) for x in volume]; sd = [int(x) for x in side]
    n = len(p)
    trades: list[TickTrade] = []
    if n == 0:
        return trades
    log = decision_log if decision_log is not None else []
    mod = module or strategy.name
    lat = int(round(cfg.latency_ms * 1_000_000))
    slip = cfg.slippage_ticks; tv = cfg.tick_value
    fees_rt = 2 * cfg.fees_per_side
    mg = cfg.management
    stream = rx.RangeXvStream(cfg.scale)
    ctx = Ctx(day, stream)
    pend_stops: list = []                             # Warteschlange (neuer Stop, frueheste ts, Entscheidungsindex)
    pend_exit: tuple[int, int, str] | None = None     # (frueheste ts, Entscheidungsindex, Grund)
    be_done = False
    K = type(strategy)
    use_tick = K.on_tick is not TickStrategy.on_tick                       # ungenutzte Callbacks ueberspringen
    use_upd = K.on_bar_update is not TickStrategy.on_bar_update
    use_open = K.on_bar_open is not TickStrategy.on_bar_open
    use_pos = K.on_position_update is not TickStrategy.on_position_update
    mg_on = any(v not in (None, False, 0) for v in (mg.be_after_ticks, mg.be_after_r, mg.trail_ticks, mg.trail_atr_mult))
    strategy.on_session_start(ctx)

    def close(k: int, px: int, why: str) -> None:
        nonlocal pend_exit
        pos = ctx.position
        gross = (px - pos.entry_px) * pos.side * pos.contracts
        fees = fees_rt * pos.contracts
        net = gross * tv - fees
        trades.append(TickTrade(pos.module, day, pos.side, pos.contracts, pos.signal_idx, pos.signal_ts, pos.order_ts,
                                pos.entry_idx, pos.entry_ts, pos.entry_px, k, t[k], int(px), why, int(gross),
                                round(fees, 4), round(net, 4), pos.stop_initial, pos.stop, pos.target,
                                round(pos.planned_risk_usd, 4), round(pos.actual_risk_usd, 4), pos.budget_exceeded,
                                pos.mfe, pos.mae, pos.anchor, pos.target_model, pos.tag, list(pos.notes), dict(pos.meta),
                                pos.order_type))
        log.append((k, "exit", why, int(px)))
        risk.on_close(net); ctx.position = None; pend_stops.clear(); pend_exit = None

    def request_stop(i: int, ns: int, why: str) -> None:
        pos = ctx.position
        cur = pend_stops[-1][0] if pend_stops else pos.stop
        if (pos.side > 0 and ns > cur) or (pos.side < 0 and ns < cur):      # nur in Gewinnrichtung
            pend_stops.append((int(ns), t[i] + lat, i))                      # jede Aenderung wirkt nach ihrer Latenz
            log.append((i, "stop_request", why, int(ns)))

    def handle_signal(i: int, sig: Signal | None, event: str) -> None:
        if sig is None:
            return
        if ctx.position is not None or ctx.pending is not None or ctx.session_end:
            log.append((i, "ignored", event, "Position/Auftrag offen")); return
        if cfg.last_entry_ts is not None and t[i] >= cfg.last_entry_ts:
            log.append((i, "reject", event, "nach letzter Einstiegszeit")); return
        side_ = sig.side
        ref = p[i]
        entry_est = (sig.limit_price if sig.order_type == "LIMIT" else ref) + side_ * cfg.reserve
        try:
            stop_plan = sig.stop.planned(side_, entry_est, ref)
            tgt_plan = sig.target.planned(side_, entry_est, stop_plan)
        except Exception as e:  # noqa: BLE001  fail-closed
            log.append((i, "reject", event, f"Signal fehlerhaft: {e!r}")); return
        dist = side_ * (entry_est - stop_plan)
        if dist <= 0:
            log.append((i, "reject", event, "Stop auf falscher Seite")); return
        if dist < cfg.min_stop_ticks:
            log.append((i, "reject", event, f"Stopabstand {dist} < {cfg.min_stop_ticks} Ticks")); return
        if sig.contracts is not None:
            c = int(sig.contracts)
        elif cfg.risk_budget_usd:
            c = min(cfg.max_contracts, int(cfg.risk_budget_usd // (dist * tv)))
        else:
            c = cfg.min_contracts
        if c < cfg.min_contracts:
            log.append((i, "reject", event, f"Risiko {dist * tv:.2f} je Kontrakt > Budget")); return
        mu = cfg.minute_utc_fn(t[i]) if cfg.minute_utc_fn else None              # Signalzeit, nicht Fill-Zeit
        d = risk.check(TradeSignal(mod, side_, entry_est, stop_plan, tgt_plan, c, t[i], sig.tag), mu,
                       cost_reserve_usd=c * (fees_rt + cfg.reserve * tv))
        if not d.approved:
            log.append((i, "reject", event, d.reason)); return
        order = {"type": sig.order_type, "side": side_, "contracts": c, "signal_idx": i, "signal_ts": t[i],
                 "order_ts": t[i], "eligible_ts": t[i] + lat, "limit": sig.limit_price,
                 "expiry_ts": (t[i] + int(sig.valid_ms * 1_000_000)) if sig.valid_ms else None,
                 "ref": ref, "entry_plan": entry_est, "stop_plan": stop_plan, "sig": sig, "event": event}
        ctx.pending = order
        log.append((i, "order", event, (side_, c, sig.order_type, sig.limit_price, stop_plan, tgt_plan, sig.tag)))
        strategy.on_order_submitted(order, ctx)

    def open_position(j: int, fill: int) -> None:
        nonlocal be_done
        o = ctx.pending; sig: Signal = o["sig"]; s_ = o["side"]
        stop = sig.stop.at_fill(s_, fill, o["ref"])
        target = sig.target.at_fill(s_, fill, stop, o["entry_plan"], o["stop_plan"])
        notes = []
        if target is not None and s_ * (target - fill) <= 0:
            notes.append("Ziel auf falscher Seite des Fills -> kein Ziel"); target = None
        planned = s_ * (o["entry_plan"] - o["stop_plan"]) * tv * o["contracts"]
        actual = s_ * (fill - stop) * tv * o["contracts"]
        budget = cfg.risk_budget_usd
        exceeded = bool(budget) and actual > budget + 1e-9
        pos = Position(mod, s_, o["contracts"], o["signal_idx"], o["signal_ts"], o["order_ts"], j, t[j], fill, stop, stop,
                       target, o["entry_plan"], o["stop_plan"], planned, actual, budget, exceeded, sig.stop.anchor,
                       sig.target.model, sig.tag, dict(sig.meta), order_type=o["type"], notes=notes,
                       exit_by_ts=(t[j] + int(sig.max_hold_ms) * 1_000_000) if sig.max_hold_ms else None)
        ctx.position = pos; ctx.pending = None; be_done = False
        risk.on_open()
        log.append((j, "fill", o["event"], (fill, stop, target)))
        strategy.on_fill(pos, ctx)
        if s_ * (fill - stop) <= 0:
            pos.notes.append("Fill hinter dem Stop -> Schutzausstieg")
            request_exit(j, "protect_invalid_stop")
        elif exceeded:
            pos.notes.append(f"Risiko {actual:.2f} > Budget {budget:.2f}")
            if cfg.overrun_rule == "EXIT_IF_OVER" and actual > cfg.overrun_factor * budget:
                request_exit(j, "protect_overrun")

    def request_exit(i: int, why: str) -> None:
        nonlocal pend_exit
        if pend_exit is None:
            pend_exit = (t[i] + lat, i, why); log.append((i, "exit_request", why, None))

    def management(i: int) -> None:
        nonlocal be_done
        pos = ctx.position
        if pos is None:
            return
        r0 = abs(pos.entry_px - pos.stop_initial)
        if not be_done and (mg.be_after_ticks is not None or mg.be_after_r is not None):
            trig = mg.be_after_ticks if mg.be_after_ticks is not None else math.ceil(mg.be_after_r * r0 - 1e-9)
            if pos.mfe >= trig:
                off = mg.be_offset_ticks
                if mg.cost_be:
                    off = max(off, math.ceil(fees_rt / tv - 1e-9) + slip)
                request_stop(i, pos.entry_px + pos.side * off, "break_even"); be_done = True
        trail = mg.trail_ticks
        if mg.trail_atr_mult and pos.meta.get("atr_ticks"):
            trail = max(1, math.ceil(mg.trail_atr_mult * pos.meta["atr_ticks"]))
        if trail and pos.mfe > trail:
            request_stop(i, pos.entry_px + pos.side * (pos.mfe - trail), "trailing")

    for i in range(n):
        pi = p[i]; ti = t[i]
        # 1) Ausfuehrung bestehender Auftraege mit Trade i
        o = ctx.pending
        if cfg.flat_ts is not None and ti >= cfg.flat_ts:
            if o is not None:
                log.append((i, "cancel", o["event"], "Flat-Zeit")); ctx.pending = None; o = None
            if ctx.position is not None:
                close(i, pi - ctx.position.side * slip, "flat_time")
        if o is not None and i > o["signal_idx"]:
            if o["expiry_ts"] is not None and ti > o["expiry_ts"]:
                log.append((i, "cancel", o["event"], "abgelaufen")); ctx.pending = None
            elif ti >= o["eligible_ts"]:
                if o["type"] == "MARKET":
                    open_position(i, pi + o["side"] * slip)
                elif (o["side"] > 0 and pi <= o["limit"] - 1) or (o["side"] < 0 and pi >= o["limit"] + 1):
                    open_position(i, o["limit"])
        elif ctx.position is not None:
            pos = ctx.position
            while pend_stops and ti >= pend_stops[0][1] and i > pend_stops[0][2]:
                ns = pend_stops.pop(0)[0]
                if (pos.side > 0 and ns > pos.stop) or (pos.side < 0 and ns < pos.stop):
                    pos.stop = ns
            s_ = pos.side
            fav = s_ * (pi - pos.entry_px)
            if fav > pos.mfe: pos.mfe = fav
            if fav < pos.mae: pos.mae = fav
            if (s_ > 0 and pi <= pos.stop) or (s_ < 0 and pi >= pos.stop):
                close(i, (min(pi, pos.stop) - slip) if s_ > 0 else (max(pi, pos.stop) + slip), "stop")
            elif pos.target is not None and ((s_ > 0 and pi >= pos.target + 1) or (s_ < 0 and pi <= pos.target - 1)):
                close(i, pos.target, "target")
            elif pend_exit and ti >= pend_exit[0] and i > pend_exit[1]:
                close(i, pi - s_ * slip, pend_exit[2])
            elif pos.exit_by_ts is not None and ti >= pos.exit_by_ts:
                close(i, pi - s_ * slip, "time_exit")
        # 2) Kerzenbau
        tk = Tick(i, ti, pi, vol[i], sd[i]); ctx.tick = tk
        done = stream.push(i, pi, vol[i], sd[i], ti)
        if done is not None:
            ctx.event = "bar_close"; ctx.last_closed = done
            handle_signal(i, strategy.on_bar_close(done, ctx), "bar_close")
            if ctx.position is not None and use_pos:
                upd_position(i, strategy, ctx, request_stop, request_exit)
            if use_open:
                ctx.event = "bar_open"
                handle_signal(i, strategy.on_bar_open(stream.cur, ctx), "bar_open")
        # 3) Tick-Ereignisse
        if use_tick:
            ctx.event = "tick"
            handle_signal(i, strategy.on_tick(tk, ctx), "tick")
        if use_upd:
            ctx.event = "bar_update"
            handle_signal(i, strategy.on_bar_update(stream.cur, ctx), "bar_update")
        if ctx.position is not None:
            if mg_on:
                management(i)
            if use_pos:
                ctx.event = "position"
                upd_position(i, strategy, ctx, request_stop, request_exit)
    # Sessionende
    ctx.session_end = True
    if ctx.pending is not None:
        log.append((n - 1, "cancel", ctx.pending["event"], "Sessionende")); ctx.pending = None
    if ctx.position is not None:
        close(n - 1, p[n - 1] - ctx.position.side * slip, "session_end")
    last = stream.finish()
    if last is not None:
        ctx.event = "bar_close"; ctx.last_closed = last
        strategy.on_bar_close(last, ctx)                     # Rueckgabe wird ignoriert (kein Handel nach Sessionende)
    strategy.on_session_end(ctx)
    risk.new_day()
    return trades


def upd_position(i, strategy, ctx, request_stop, request_exit) -> None:
    r = strategy.on_position_update(ctx.position, ctx)
    if not r:
        return
    if r.get("exit"):
        request_exit(i, r.get("why", "exit_signal"))
    elif r.get("stop") is not None:
        request_stop(i, int(r["stop"]), r.get("why", "strategy_stop"))
