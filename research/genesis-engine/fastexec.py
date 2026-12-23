"""Schneller, vektorisierter Ausfuehrer fuer vorab erzeugte Signale (gleiche Regeln wie tickengine.run_day).

Zweck: Ein Signal-Durchlauf erzeugt die Kandidaten aller Varianten eines Tages; dieser Ausfuehrer simuliert sie je Variante
ohne Python-Schleife ueber jeden Trade. Unterstuetzt: Markt-Einstieg mit Latenz, alle Stop-Anker und Zielmodelle,
Break-even (Ticks / R / kostendeckend), Trailing (Ticks / ATR aus meta), Time-Exit, Flat-Zeit, Schutzregeln, RiskManager.
Nicht unterstuetzt (dafuer tickengine): Limit-Einstiege, strategiegesteuerte Positionsfuehrung (on_position_update).
Gleichheit mit tickengine.run_day (ReplaySignals) ist per Test fuer zufaellige Signale und Konfigurationen abgesichert.
"""
from __future__ import annotations

import math

import numpy as np

import tickengine as te
from risk import RiskManager, TradeSignal

CHUNK = 20000


def _plan(i, sig, p, t, cfg, risk, mod, log):
    side_ = sig.side; ref = int(p[i])
    if sig.order_type != "MARKET":
        raise NotImplementedError("fastexec: nur Markt-Einstiege")
    if cfg.last_entry_ts is not None and t[i] >= cfg.last_entry_ts:
        log.append((i, "reject", "replay", "nach letzter Einstiegszeit")); return None
    entry_est = ref + side_ * cfg.reserve
    try:
        stop_plan = sig.stop.planned(side_, entry_est, ref)
        tgt_plan = sig.target.planned(side_, entry_est, stop_plan)
    except Exception as e:  # noqa: BLE001
        log.append((i, "reject", "replay", f"Signal fehlerhaft: {e!r}")); return None
    dist = side_ * (entry_est - stop_plan)
    if dist <= 0:
        log.append((i, "reject", "replay", "Stop auf falscher Seite")); return None
    if dist < cfg.min_stop_ticks:
        log.append((i, "reject", "replay", f"Stopabstand {dist} < {cfg.min_stop_ticks} Ticks")); return None
    tv = cfg.tick_value
    if sig.contracts is not None:
        c = int(sig.contracts)
    elif cfg.risk_budget_usd:
        c = min(cfg.max_contracts, int(cfg.risk_budget_usd // (dist * tv)))
    else:
        c = cfg.min_contracts
    if c < cfg.min_contracts:
        log.append((i, "reject", "replay", f"Risiko {dist * tv:.2f} je Kontrakt > Budget")); return None
    mu = cfg.minute_utc_fn(int(t[i])) if cfg.minute_utc_fn else None
    d = risk.check(TradeSignal(mod, side_, entry_est, stop_plan, tgt_plan, c, int(t[i]), sig.tag), mu,
                   cost_reserve_usd=c * (2 * cfg.fees_per_side + cfg.reserve * tv))
    if not d.approved:
        log.append((i, "reject", "replay", d.reason)); return None
    return {"ref": ref, "entry_plan": entry_est, "stop_plan": stop_plan, "contracts": c}


def run_signals(day: str, price, ts, signals: list[tuple[int, te.Signal]], risk: RiskManager, cfg: te.EngineConfig,
                module: str, decision_log: list | None = None) -> list[te.TickTrade]:
    """signals: (Trade-Index der Entscheidung, Signal), aufsteigend. Ein Signal je Index (das erste zaehlt)."""
    p = np.asarray(price, dtype=np.int64); t = np.asarray(ts, dtype=np.int64)
    n = len(p)
    log = decision_log if decision_log is not None else []
    trades: list[te.TickTrade] = []
    if n == 0:
        risk.new_day(); return trades
    lat = int(round(cfg.latency_ms * 1_000_000)); slip = cfg.slippage_ticks; tv = cfg.tick_value
    fees_rt = 2 * cfg.fees_per_side; mg = cfg.management
    flat = cfg.flat_ts
    free_from = 0
    last_idx = -1
    for i, sig in signals:
        if i == last_idx:
            continue
        last_idx = i
        if i < free_from:
            log.append((i, "ignored", "replay", "Position/Auftrag offen")); continue
        o = _plan(i, sig, p, t, cfg, risk, module, log)
        if o is None:
            continue
        s_ = sig.side; c = o["contracts"]
        f = max(i + 1, int(np.searchsorted(t, t[i] + lat, "left")))
        if f >= n:
            log.append((n - 1, "cancel", "replay", "Sessionende")); free_from = n; continue
        if flat is not None:
            k_flat = max(int(np.searchsorted(t, flat, "left")), i + 1)
            if k_flat <= f:
                log.append((k_flat, "cancel", "replay", "Flat-Zeit")); free_from = k_flat; continue
        fill = int(p[f]) + s_ * slip
        stop0 = sig.stop.at_fill(s_, fill, o["ref"])
        target = sig.target.at_fill(s_, fill, stop0, o["entry_plan"], o["stop_plan"])
        notes = []
        if target is not None and s_ * (target - fill) <= 0:
            notes.append("Ziel auf falscher Seite des Fills -> kein Ziel"); target = None
        planned = s_ * (o["entry_plan"] - o["stop_plan"]) * tv * c
        actual = s_ * (fill - stop0) * tv * c
        budget = cfg.risk_budget_usd
        exceeded = bool(budget) and actual > budget + 1e-9
        risk.on_open()
        pend_exit_ts = None
        if s_ * (fill - stop0) <= 0:
            notes.append("Fill hinter dem Stop -> Schutzausstieg"); pend_exit_ts, pend_why = t[f] + lat, "protect_invalid_stop"
        elif exceeded:
            notes.append(f"Risiko {actual:.2f} > Budget {budget:.2f}")
            if cfg.overrun_rule == "EXIT_IF_OVER" and actual > cfg.overrun_factor * budget:
                pend_exit_ts, pend_why = t[f] + lat, "protect_overrun"
        exit_by = (int(t[f]) + int(sig.max_hold_ms) * 1_000_000) if sig.max_hold_ms else None
        r0 = abs(fill - stop0)
        be_trig = None
        if mg.be_after_ticks is not None or mg.be_after_r is not None:
            be_trig = mg.be_after_ticks if mg.be_after_ticks is not None else math.ceil(mg.be_after_r * r0 - 1e-9)
            be_off = mg.be_offset_ticks
            if mg.cost_be:
                be_off = max(be_off, math.ceil(fees_rt / tv - 1e-9) + slip)
            be_stop = fill + s_ * be_off
        trail = mg.trail_ticks
        if mg.trail_atr_mult and sig.meta.get("atr_ticks"):
            trail = max(1, math.ceil(mg.trail_atr_mult * sig.meta["atr_ticks"]))
        # Pfad ab f+1 in Bloecken
        res = None; mfe_run = 0; mae_run = 0; start = f + 1; prev_stop = stop0
        be_i = None                       # Index der BE-Anforderung
        while start < n and res is None:
            end = min(n, start + CHUNK)
            seg = p[start:end]; tsg = t[start:end]
            fav = s_ * (seg - fill)
            cm = np.maximum.accumulate(np.maximum(fav, mfe_run))         # M_j (inkl. j)
            cn = np.minimum.accumulate(np.minimum(fav, mae_run))
            # M bis einschliesslich Index i (fuer Management-Anforderungen bei i), M_f = 0
            Mfull = np.concatenate(([mfe_run], cm))                      # Position k <-> Index start-1+k
            # effektiver Stop je Trade j: Anforderungen bei i < j mit t_i + lat <= t_j, i >= f
            stop_eff = np.full(len(seg), stop0, dtype=np.int64)
            if be_trig is not None or trail:
                # m(j) = letzter Index i in [f, j-1] mit t_i <= t_j - lat
                m = np.searchsorted(t, tsg - lat, "right") - 1
                m = np.minimum(m, np.arange(start, end) - 1)
                ok = m >= f
                if be_trig is not None:
                    if be_i is None:
                        hit = np.nonzero(Mfull >= be_trig)[0]
                        if len(hit):
                            be_i = start - 1 + int(hit[0])
                    if be_i is not None:
                        eff = ok & (m >= be_i)
                        bs = np.where(eff, be_stop, stop0)
                        stop_eff = np.maximum(stop_eff, bs) if s_ > 0 else np.minimum(stop_eff, bs)
                if trail:
                    Mi = np.where(ok, _M_at(m, f, start, Mfull, p, s_, fill), 0)
                    cand = fill + s_ * (Mi - trail)
                    cand = np.where(ok & (Mi > trail), cand, stop0)
                    stop_eff = np.maximum(stop_eff, cand) if s_ > 0 else np.minimum(stop_eff, cand)
            hits = {}
            if flat is not None:
                k = np.nonzero(tsg >= flat)[0]
                if len(k): hits["flat_time"] = int(k[0])
            ks = np.nonzero(seg <= stop_eff)[0] if s_ > 0 else np.nonzero(seg >= stop_eff)[0]
            if len(ks): hits["stop"] = int(ks[0])
            if target is not None:
                kt = np.nonzero(seg >= target + 1)[0] if s_ > 0 else np.nonzero(seg <= target - 1)[0]
                if len(kt): hits["target"] = int(kt[0])
            if pend_exit_ts is not None:
                kp = np.nonzero(tsg >= pend_exit_ts)[0]
                if len(kp): hits["pend"] = int(kp[0])
            if exit_by is not None:
                ke = np.nonzero(tsg >= exit_by)[0]
                if len(ke): hits["time_exit"] = int(ke[0])
            if hits:
                kmin = min(hits.values())
                for why in ("flat_time", "stop", "target", "pend", "time_exit"):
                    if hits.get(why) == kmin:
                        break
                j = start + kmin; pj = int(p[j])
                if why == "flat_time":
                    px = pj - s_ * slip
                    mfe = int(Mfull[kmin]); mae = int(min(mae_run, cn[kmin - 1]) if kmin > 0 else mae_run)
                else:
                    mfe = int(cm[kmin]); mae = int(cn[kmin])
                    if why == "stop":
                        st = int(stop_eff[kmin])
                        px = (min(pj, st) - slip) if s_ > 0 else (max(pj, st) + slip)
                    elif why == "target":
                        px = target
                    else:
                        px = pj - s_ * slip
                final_stop = int(stop_eff[kmin]) if why != "flat_time" else (int(stop_eff[kmin - 1]) if kmin > 0 else prev_stop)
                res = (j, px, pend_why if why == "pend" else why, mfe, mae, final_stop)
            else:
                mfe_run = int(cm[-1]); mae_run = int(cn[-1])
                prev_stop = int(stop_eff[-1])
                start = end
        if res is None:                                                   # Sessionende
            j = n - 1; px = int(p[j]) - s_ * slip
            res = (j, px, "session_end", mfe_run, mae_run, prev_stop)
        j, px, why, mfe, mae, final_stop = res
        gross = (px - fill) * s_ * c
        fees = fees_rt * c; net = gross * tv - fees
        trades.append(te.TickTrade(module, day, s_, c, i, int(t[i]), int(t[i]), f, int(t[f]), fill, j, int(t[j]), int(px), why,
                                   int(gross), round(fees, 4), round(net, 4), stop0, final_stop, target,
                                   round(planned, 4), round(actual, 4), exceeded, mfe, mae, sig.stop.anchor, sig.target.model,
                                   sig.tag, notes, dict(sig.meta), "MARKET"))
        log.append((j, "exit", why, int(px)))
        risk.on_close(net)
        free_from = j
    risk.new_day()
    return trades


def _M_at(m, f, start, Mfull, p, s_, fill):
    """M (laufendes MFE, M_f = 0) am Index m (Vektor). m < start-1 -> aus frueheren Bloecken: dann direkt berechnen."""
    out = np.zeros(len(m), dtype=np.int64)
    inblk = m >= start - 1
    out[inblk] = Mfull[(m[inblk] - (start - 1))]
    if (~inblk).any():
        for idx in np.nonzero(~inblk & (m >= f))[0]:
            mm = m[idx]
            out[idx] = max(0, int((s_ * (p[f + 1:mm + 1] - fill)).max())) if mm > f else 0
    return out


class ReplaySignals(te.TickStrategy):
    """Spielt vorab erzeugte Signale in der Tick-Engine ab (Referenz fuer den Gleichheitstest)."""

    def __init__(self, signals, name="replay"):
        self.sig = {}; self.name = name
        for i, s in signals:
            self.sig.setdefault(i, s)

    def on_tick(self, tick, ctx):
        return self.sig.get(tick.i)
