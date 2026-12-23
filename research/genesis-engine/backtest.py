"""Tickbasierte Backtesting-Engine (GENESIS) - Trade fuer Trade, netto nach Kosten aus config/.

Ablauf je Handelstag (eine Tagesdatei = eine Session, ueber den ResearchGuard gelesen):
  1. Ausfuehrung ueber tickengine.run_day (Trade fuer Trade, Signal-/Order-/Fill-Zeit getrennt).
  2. Eine Kerze gilt als abgeschlossen, sobald der Bruchtrade (erster Trade der Folgekerze) eintrifft. Erst dann sieht die
     Strategie die Kerze + kausale Features und darf ein TradeSignal liefern (nie eine Order).
  3. Der RiskManager (fail-closed) entscheidet zur Signalzeit. Genehmigt -> Markteinstieg zum Preis des naechsten Trades
     nach dem Bruchtrade (bzw. nach Ablauf der Latenz), Slippage gegen uns.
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
import tickengine as te  # noqa: E402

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


Trade = te.TickTrade                              # gemeinsames Trade-Format (Tick-Engine)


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
                 scale: int, feat: fe.FeatureEngine | None = None, minute_utc_fn=None,
                 stop_anchor: str = "FIXED_DISTANCE_FROM_FILL", target_model: str = "FIXED_TICKS",
                 latency_ms: float = 0.0, decision_log: list | None = None) -> list[Trade]:
    """Kerzenschluss-Strategien ueber die Tick-Engine (ein einziger Ausfuehrungsweg).

    Audit Direktive 05 §2: Frueher wurden Stop und Ziel IMMER um (Fill - Signalpreis) verschoben. Das ist nur fuer
    Stops richtig, die als Abstand vom Fill gemeint sind (FIXED_DISTANCE_FROM_FILL). Ein Strukturstop
    (STRUCTURAL_ABSOLUTE) bleibt jetzt auf seinem Preis; das tatsaechliche Risiko wird ausgewiesen.
    Der Anker ist jetzt ausdruecklich zu waehlen; Standard bleibt das bisherige Verhalten fuer alte Strategien.
    Risikopruefung zur Signalzeit (frueher: Zeit des spaeteren Fill-Trades).
    """
    if len(price) < 3:
        return []
    cfg = te.EngineConfig(scale=scale, tick_value=cost.tick_value, fees_per_side=cost.fees_per_side,
                          slippage_ticks=cost.slippage_ticks, latency_ms=latency_ms, minute_utc_fn=minute_utc_fn)
    ad = te.BarStrategyAdapter(strategy, feat or fe.FeatureEngine(), stop_anchor, target_model)
    return te.run_day(day, price, volume, side, ts, ad, risk, cfg, decision_log=decision_log, module=strategy.name)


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
