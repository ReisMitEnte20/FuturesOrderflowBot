"""Tickbasierte Backtesting-Engine (GENESIS) - Trade fuer Trade, netto nach Kosten aus config/.

Ablauf je Handelstag (eine Tagesdatei = eine Session, ueber den ResearchGuard gelesen):
  1. 4RxV-Kerzen (rangexv) inkl. Index des ersten Trades.
  2. Eine Kerze gilt als abgeschlossen, sobald der Bruchtrade (erster Trade der Folgekerze) eintrifft. Erst dann sieht die
     Strategie die Kerze + kausale Features und darf ein TradeSignal liefern (nie eine Order).
  3. Der RiskManager (fail-closed) entscheidet. Genehmigt -> Markteinstieg zum Preis des NAECHSTEN Trades nach dem
     Bruchtrade, Slippage gegen uns.
  4. Ausstiege Trade fuer Trade: Stop, wenn ein Trade den Stop erreicht (Fuellung am Stop bzw. am schlechteren Trade-
     preis bei Luecke, minus Slippage). Ziel (Limit) nur, wenn ein Trade das Ziel um >= 1 Tick UEBERschreitet (konservativ,
     keine Queue-Annahme). Stop und Ziel im selben Trade -> Stop zuerst. Sessionende -> letzter Trade minus Slippage.
  5. Break-even/Trailing: Strategie darf an Kerzenabschluessen den Stop nachziehen (manage()).
Kosten: Gebuehren je Seite und Slippage-Ticks aus config/fees/*.json, Tickwert aus config/instruments/*.json.
Register: run_period() prueft den Zweck gegen das eingefrorene Forschungsregister und protokolliert jede Konfiguration.
"""
from __future__ import annotations

import json
import os
import random
import sys
from dataclasses import asdict, dataclass

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import features as fe  # noqa: E402
import rangexv as rx  # noqa: E402
import research_register as reg  # noqa: E402
from risk import RiskManager, TradeSignal  # noqa: E402

def _load_json(path):
    with open(path, encoding="utf-8") as fh:
        return json.load(fh)



@dataclass
class CostModel:
    tick_value: float
    fees_per_side: float
    slippage_ticks: int
    source: str

    @classmethod
    def from_config(cls, fee_path: str, instrument_path: str, slippage_ticks: int | None = None) -> "CostModel":
        f = _load_json(fee_path); ins = _load_json(instrument_path)
        per_side = sum(float(f.get(k, 0)) for k in ("commissionPerSide", "exchangeFeePerSide", "clearingFeePerSide",
                                                     "routingFeePerSide", "nfaFeePerSide", "otherFeePerSide"))
        slip = int(round(f["estimatedSlippageTicks"])) if slippage_ticks is None else int(slippage_ticks)
        return cls(float(ins["tickValue"]), per_side, slip, f"{os.path.basename(fee_path)} + {os.path.basename(instrument_path)}")

    def round_trip_fees(self, contracts: int) -> float:
        return 2 * self.fees_per_side * contracts


@dataclass
class Trade:
    module: str
    day: str
    side: int
    contracts: int
    entry_ts: int
    entry_idx: int
    entry_px: int
    exit_ts: int
    exit_idx: int
    exit_px: int
    reason: str
    gross_ticks: int
    fees_usd: float
    net_usd: float
    tag: str = ""
    stop_px: int | None = None
    target_px: int | None = None


class Strategy:
    """Basisklasse: liefert nur TradeSignals."""
    name = "base"

    def on_bar(self, bar: rx.Bar, f: dict, ctx: dict) -> TradeSignal | None:
        return None

    def manage(self, pos: dict, bar: rx.Bar, f: dict) -> int | None:
        return None

    def end_of_day(self) -> None:
        pass


class RandomEntry(Strategy):
    """Negative Kontrolle: zufaellige Richtung/Zeitpunkt mit identischen Ausstiegsregeln (Stop/Ziel in Ticks)."""

    def __init__(self, p: float, stop_ticks: int, target_ticks: int, seed: int):
        self.name = f"random-entry-s{seed}"; self.p = p; self.sl = stop_ticks; self.tp = target_ticks
        self.rng = random.Random(seed)

    def on_bar(self, bar, f, ctx):
        if self.rng.random() >= self.p:
            return None
        side = 1 if self.rng.random() < 0.5 else -1
        return TradeSignal(self.name, side, bar.c, bar.c - side * self.sl, bar.c + side * self.tp, 1, bar.t_last)


def simulate_day(day: str, price, volume, side, ts, strategy: Strategy, risk: RiskManager, cost: CostModel,
                 scale: int, feat: fe.FeatureEngine | None = None, minute_utc_fn=None) -> list[Trade]:
    p = np.asarray(price, dtype=np.int64); t = np.asarray(ts, dtype=np.int64)
    n = len(p)
    if n < 3:
        return []
    bars = rx.build_session(p, volume, side, t, scale)
    feat = feat or fe.FeatureEngine()
    trades: list[Trade] = []
    pos = None
    checked = 0                                    # bis zu diesem Trade-Index sind Ausstiege geprueft
    slip = cost.slippage_ticks

    def scan_exits(upto: int) -> None:
        """Ausstiege im Bereich [checked, upto) pruefen (vektorisiert)."""
        nonlocal pos, checked
        if pos is None or upto <= checked:
            checked = max(checked, upto); return
        seg = p[checked:upto]
        s = pos["side"]
        stop_hit = np.nonzero(seg <= pos["stop"])[0] if s > 0 else np.nonzero(seg >= pos["stop"])[0]
        tgt_hit = np.array([], dtype=np.int64)
        if pos["target"] is not None:
            tgt_hit = np.nonzero(seg >= pos["target"] + 1)[0] if s > 0 else np.nonzero(seg <= pos["target"] - 1)[0]
        ks = int(stop_hit[0]) if len(stop_hit) else None
        kt = int(tgt_hit[0]) if len(tgt_hit) else None
        if ks is None and kt is None:
            checked = upto; return
        if kt is None or (ks is not None and ks <= kt):
            k = checked + ks
            px = (min(int(p[k]), pos["stop"]) - slip) if s > 0 else (max(int(p[k]), pos["stop"]) + slip)
            close(k, px, "stop")
        else:
            k = checked + kt
            close(k, pos["target"], "target")
        checked = k + 1

    def close(k: int, px: int, why: str) -> None:
        nonlocal pos
        gross = (px - pos["entry_px"]) * pos["side"] * pos["contracts"]
        fees = cost.round_trip_fees(pos["contracts"])
        net = gross * cost.tick_value - fees
        trades.append(Trade(pos["module"], day, pos["side"], pos["contracts"], pos["entry_ts"], pos["entry_idx"],
                            pos["entry_px"], int(t[k]), k, int(px), why, int(gross), round(fees, 4), round(net, 4), pos["tag"],
                            pos["stop"], pos["target"]))
        risk.on_close(net); pos = None

    for bi, bar in enumerate(bars):
        known_at = bars[bi + 1].i0 if bi + 1 < len(bars) else n        # Abschluss erst mit dem Bruchtrade bekannt
        if bar.closed_by == "session_end":
            break
        scan_exits(known_at + 1)                                       # Trades bis einschl. Bruchtrade
        f = feat.on_bar(bar)
        if pos is not None:
            ns = strategy.manage(pos, bar, f)
            if ns is not None and ((pos["side"] > 0 and ns > pos["stop"]) or (pos["side"] < 0 and ns < pos["stop"])):
                pos["stop"] = int(ns)                                  # nur in Gewinnrichtung nachziehen
            continue
        sig = strategy.on_bar(bar, f, {"day": day, "barIndex": bi})
        if sig is None:
            continue
        e = known_at + 1                                               # naechster Trade nach dem Bruchtrade
        if e >= n:
            continue
        mu = minute_utc_fn(int(t[e])) if minute_utc_fn else None
        d = risk.check(sig, mu)
        if not d.approved:
            continue
        entry = int(p[e]) + slip * sig.side
        shift = entry - sig.entry_ref                                  # Stop/Ziel relativ zum Fuellpreis beibehalten
        pos = {"module": sig.module, "side": sig.side, "contracts": sig.contracts, "entry_ts": int(t[e]), "entry_idx": e,
               "entry_px": entry, "stop": sig.stop + shift, "target": None if sig.target is None else sig.target + shift,
               "tag": sig.tag}
        risk.on_open(); checked = e + 1
    if pos is not None:
        scan_exits(n)
    if pos is not None:
        close(n - 1, int(p[n - 1]) - slip * pos["side"], "session_end")
    feat.end_of_day(); strategy.end_of_day(); risk.new_day()
    return trades


def summarize(trades: list[Trade]) -> dict:
    net = [x.net_usd for x in trades]
    if not net:
        return {"trades": 0, "netUsd": 0.0}
    wins = [x for x in net if x > 0]; losses = [x for x in net if x <= 0]
    eq = np.cumsum(net); dd = float(np.max(np.maximum.accumulate(eq) - eq)) if len(eq) else 0.0
    return {"trades": len(net), "netUsd": round(float(sum(net)), 2), "winRate": round(len(wins) / len(net), 4),
            "profitFactor": round(sum(wins) / -sum(losses), 3) if losses and sum(losses) < 0 else None,
            "avgNetUsd": round(float(np.mean(net)), 3), "maxDrawdownUsd": round(dd, 2),
            "feesUsd": round(sum(x.fees_usd for x in trades), 2)}


def run_period(guard, root: str, start: str, end: str, purpose: str, strategy: Strategy, risk: RiskManager,
               cost: CostModel, scale: int, config_id: str, params: dict, log_path: str | None = None,
               day_filter=None) -> tuple[list[Trade], dict]:
    """Ganzer Zeitraum, tageweise. Prueft vorher die Zweckbindung (wirft RegisterViolation) und protokolliert danach."""
    reg.check_use(start, end, purpose, log_path=log_path or reg.LOG)
    feat = fe.FeatureEngine()
    all_trades: list[Trade] = []
    for day, path in guard.iter_days(root, start, end):
        if day_filter and not day_filter(day):
            continue
        tb = guard.read_day(path, ["timestamp_utc", "price_ticks", "volume", "side"])
        all_trades += simulate_day(day, tb.column("price_ticks").to_numpy(), tb.column("volume").to_numpy(),
                                   tb.column("side").fill_null(0).to_numpy(zero_copy_only=False),
                                   tb.column("timestamp_utc").cast("int64").to_numpy(), strategy, risk, cost, scale, feat)
        del tb
    s = summarize(all_trades)
    s["costModel"] = cost.source
    reg.log_experiment(strategy.name, config_id, params, start, end, purpose, s, log_path=log_path or reg.LOG)
    return all_trades, s


def trades_to_jsonl(trades: list[Trade], path: str) -> None:
    with open(path, "w", encoding="utf-8") as f:
        for x in trades:
            f.write(json.dumps(asdict(x)) + "\n")
