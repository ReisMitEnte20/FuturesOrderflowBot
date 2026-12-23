"""Portfolio-Risikomanager (fail-closed Gatekeeper) fuer die Forschungs-Simulation.

Entscheidet nur ueber TradeSignals; haelt keine Referenz auf irgendeine Ausfuehrung. Ablehnung bei jedem unklaren Zustand.
Regeln (alle Werte aus der uebergebenen Konfiguration, nichts fest eingebaut):
  * hoechstens maxOpenPositions offene Positionen ueber ALLE Module (Standard 1) - keine konkurrierenden Orders
  * Kontrakte je Trade <= maxContracts
  * Risiko je Trade (Stop-Abstand * Tickwert * Kontrakte) <= maxRiskPerTradeUsd
  * Tagesverlust: nach realisiertem Tagesverlust >= dailyLossLimitUsd keine neuen Trades
  * Prop-Grenzen (optional): Abstand zur nachgezogenen Verlustgrenze muss > Trade-Risiko + Puffer sein
  * Handelsfenster (UTC-Minuten des Tages) und Flat-Zeit
  * optional: maxTradesPerDay, dailyProfitStopUsd (nach Tagesgewinn >= Wert keine neuen Trades)
  * Kostenreserve: Risiko + Kostenreserve muessen in den verbleibenden Tagesspielraum passen
  * fehlender Stop, Stop auf falscher Seite, NaN-Werte -> Ablehnung
"""
from __future__ import annotations

import math
from dataclasses import dataclass, field


@dataclass
class TradeSignal:
    module: str
    side: int                  # +1 long, -1 short
    entry_ref: int             # Referenzpreis in Ticks (letzter Preis)
    stop: int                  # Ticks
    target: int | None
    contracts: int = 1
    ts: int = 0
    tag: str = ""


@dataclass
class Decision:
    approved: bool
    reason: str


@dataclass
class RiskState:
    open_positions: int = 0
    trades_today: int = 0
    day_realized_usd: float = 0.0
    equity_usd: float = 0.0
    peak_equity_usd: float = 0.0
    log: list = field(default_factory=list)


class RiskManager:
    def __init__(self, cfg: dict, tick_value: float):
        need = ("maxOpenPositions", "maxContracts", "maxRiskPerTradeUsd", "dailyLossLimitUsd")
        miss = [k for k in need if k not in cfg]
        if miss or not tick_value or tick_value <= 0:
            raise ValueError(f"Risiko-Konfiguration unvollstaendig: {miss or 'tickValue'} (fail-closed)")
        self.cfg = cfg; self.tv = tick_value; self.st = RiskState()

    def _reject(self, s: TradeSignal, why: str) -> Decision:
        self.st.log.append(("REJECT", s.module, s.ts, why)); return Decision(False, why)

    def check(self, s: TradeSignal, minute_utc: int | None = None, cost_reserve_usd: float = 0.0) -> Decision:
        """minute_utc = Minute der ENTSCHEIDUNG (Signalzeit), nie die spaetere Fill-Zeit."""
        c = self.cfg
        try:
            vals = (s.side, s.entry_ref, s.stop, s.contracts)
            if any(v is None or (isinstance(v, float) and math.isnan(v)) for v in vals) or s.side not in (1, -1):
                return self._reject(s, "unvollstaendiges Signal")
            if s.contracts < 1 or s.contracts > c["maxContracts"]:
                return self._reject(s, "Kontraktzahl ausserhalb der Grenze")
            if (s.side > 0 and s.stop >= s.entry_ref) or (s.side < 0 and s.stop <= s.entry_ref):
                return self._reject(s, "Stop auf falscher Seite / fehlt")
            if s.target is not None and ((s.side > 0 and s.target <= s.entry_ref) or (s.side < 0 and s.target >= s.entry_ref)):
                return self._reject(s, "Ziel auf falscher Seite")
            if self.st.open_positions >= c["maxOpenPositions"]:
                return self._reject(s, "bereits offene Position (global)")
            risk = abs(s.entry_ref - s.stop) * self.tv * s.contracts
            if risk > c["maxRiskPerTradeUsd"]:
                return self._reject(s, f"Risiko {risk:.2f} > {c['maxRiskPerTradeUsd']}")
            if -self.st.day_realized_usd >= c["dailyLossLimitUsd"]:
                return self._reject(s, "Tagesverlustgrenze erreicht")
            mt = c.get("maxTradesPerDay")
            if mt is not None and self.st.trades_today >= mt:
                return self._reject(s, "maximale Tradeanzahl des Tages erreicht")
            ps = c.get("dailyProfitStopUsd")
            if ps is not None and self.st.day_realized_usd >= ps:
                return self._reject(s, "Tagesgewinnziel erreicht")
            if (-self.st.day_realized_usd + risk + max(cost_reserve_usd, 0.0) > c["dailyLossLimitUsd"]
                    and c.get("blockIfRiskExceedsDailyRoom", True)):
                return self._reject(s, "Trade-Risiko groesser als verbleibender Tagesspielraum")
            dd = c.get("trailingDrawdownUsd")
            if dd:
                room = self.st.equity_usd - (self.st.peak_equity_usd - dd)
                if room <= risk + c.get("drawdownBufferUsd", 0):
                    return self._reject(s, "zu nah an der nachgezogenen Verlustgrenze")
            win = c.get("tradingWindowsUtcMin")
            if win is not None:
                if minute_utc is None or not any(a <= minute_utc < b for a, b in win):
                    return self._reject(s, "ausserhalb des Handelsfensters")
        except Exception as e:  # noqa: BLE001  fail-closed
            return self._reject(s, f"Fehler in der Pruefung: {e!r}")
        self.st.log.append(("APPROVE", s.module, s.ts, "")); return Decision(True, "ok")

    def on_open(self) -> None:
        self.st.open_positions += 1; self.st.trades_today += 1

    def on_close(self, pnl_usd: float) -> None:
        self.st.open_positions = max(0, self.st.open_positions - 1)
        self.st.day_realized_usd += pnl_usd; self.st.equity_usd += pnl_usd
        self.st.peak_equity_usd = max(self.st.peak_equity_usd, self.st.equity_usd)

    def new_day(self) -> None:
        self.st.day_realized_usd = 0.0; self.st.trades_today = 0
