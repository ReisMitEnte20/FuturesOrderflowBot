"""NEXUS-Ausfuehrung v2.1 (EXEC-V2.1) = EXEC-V2.0 + Burst-genaue Stop-Fills (Audit A1 F3 / Engine-Befund D4).

  E6  Wird der Stop beim Trade j ausgeloest, gehoert jeder weitere Trade mit demselben Zeitstempel t[j] zum selben Burst
      (eine Marktorder fegt mehrere Stufen). Die ausgeloeste Stop-Marktorder wird hinter diesem Burst ausgefuehrt:
      Fill = schlechtester Preis des Bursts (Long: Minimum, Short: Maximum), hoechstens der Stoppreis, minus Schlupf.
      EXEC-V2.0 nahm nur den ersten Trade durch den Stop. Ohne Bursts sind beide Versionen identisch (Test).
Alles andere ist woertlich EXEC-V2.0 (eingefroren in docs/nexus/locks/EXEC_V2_MTF_V1.lock.json):

NEXUS-Ausfuehrung v2 (EXEC-V2.0) – entscheidungszeit-genaue Ausfuehrung vorab erzeugter Markt-Signale.

Korrigiert "Muster A" (docs/genesis/DIAG34_LATENZ_ERGEBNIS.md): genesis-engine/fastexec.py misst die Latenz ab dem
Zeitstempel des Entscheidungstrades t[i]. Faellt die Entscheidung tatsaechlich spaeter (Minutenschluss, Uhr eines anderen
Instruments, Timer), liegt der Fill zu frueh. Hier traegt jedes Signal die echte Entscheidungszeit t_dec (ns UTC):

  E1  Referenztrade i_ref = letzter Trade mit Zeitstempel <= t_dec (oder explizit uebergeben, dann t[i_ref] <= t_dec
      Pflicht). Referenzpreis p[i_ref] plant Stop/Ziel wie bisher.
  E2  Die Order erreicht den Markt bei t_arr = t_dec + max(Latenz, 1 ns). Fill = erster Trade mit Zeitstempel >= t_arr –
      streng NACH der Entscheidung, auch bei Latenz 0 nie ein Trade mit Zeitstempel <= t_dec.
  E3  Zeit- und Flat-Ausstiege: Ausloesung bei T, Fill beim ersten Trade mit Zeitstempel >= T + Latenz
      (fastexec: ohne Latenz). Schutzausstiege nach dem Fill wie bisher bei t_fill + Latenz.
  E4  Kein Einstieg, wenn der Fill-Trade nicht vor der Flat-Zeit liegt; last_entry_ts wird an t_dec gemessen.
  E5  Eine Position zur Zeit: Signale mit i_ref < Ausstiegsindex der vorigen Position werden ignoriert (wie fastexec).
Bewusst unveraendert (damit Unterschiede allein aus E1-E5 stammen): Stop = erster Trade durch den effektiven Stop,
Fill = schlechter aus Stop und Tradepreis minus Schlupf; Ziel = Durchhandeln um 1 Tick, Fill zum Limit; BE/Trailing
wirksam ab t_i + Latenz; Gleichstand flat > stop > target > Schutz > Zeit; RiskManager; Kosten aus der Konfiguration.

Gleichheit mit fastexec fuer t_dec = t[i], i_ref = i, Latenz > 0 und ohne Zeit-/Flat-Ausstieg ist per Test abgesichert.
Eingefrorene Module (genesis-engine/fastexec.py, tickengine.py, risk.py) werden nur importiert, nie veraendert.
"""
from __future__ import annotations

import math
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
GE = os.path.normpath(os.path.join(HERE, "..", "genesis-engine"))
if GE not in sys.path:
    sys.path.insert(0, GE)
import fastexec as fx  # noqa: E402
import tickengine as te  # noqa: E402
from risk import RiskManager, TradeSignal  # noqa: E402

VERSION = "EXEC-V2.1"
CHUNK = 20000


def ref_index(ts: np.ndarray, t_dec: int) -> int:
    """Letzter Trade mit Zeitstempel <= t_dec (-1, wenn keiner)."""
    return int(np.searchsorted(ts, int(t_dec), "right")) - 1


def arrival_index(ts: np.ndarray, t_dec: int, latency_ms: float) -> int:
    """Erster Trade mit Zeitstempel >= t_dec + max(Latenz, 1 ns) (len(ts), wenn keiner)."""
    lat = max(int(round(latency_ms * 1_000_000)), 1)
    return int(np.searchsorted(ts, int(t_dec) + lat, "left"))


def _plan(i_ref, t_dec, sig, p, cfg, risk, mod, log):
    side_ = sig.side; ref = int(p[i_ref])
    if sig.order_type != "MARKET":
        raise NotImplementedError("exec_v2: nur Markt-Einstiege")
    if cfg.last_entry_ts is not None and t_dec >= cfg.last_entry_ts:
        log.append((i_ref, "reject", "replay", "nach letzter Einstiegszeit")); return None
    entry_est = ref + side_ * cfg.reserve
    try:
        stop_plan = sig.stop.planned(side_, entry_est, ref)
        tgt_plan = sig.target.planned(side_, entry_est, stop_plan)
    except Exception as e:  # noqa: BLE001
        log.append((i_ref, "reject", "replay", f"Signal fehlerhaft: {e!r}")); return None
    dist = side_ * (entry_est - stop_plan)
    if dist <= 0:
        log.append((i_ref, "reject", "replay", "Stop auf falscher Seite")); return None
    if dist < cfg.min_stop_ticks:
        log.append((i_ref, "reject", "replay", f"Stopabstand {dist} < {cfg.min_stop_ticks} Ticks")); return None
    tv = cfg.tick_value
    if sig.contracts is not None:
        c = int(sig.contracts)
    elif cfg.risk_budget_usd:
        c = min(cfg.max_contracts, int(cfg.risk_budget_usd // (dist * tv)))
    else:
        c = cfg.min_contracts
    if c < cfg.min_contracts:
        log.append((i_ref, "reject", "replay", f"Risiko {dist * tv:.2f} je Kontrakt > Budget")); return None
    mu = cfg.minute_utc_fn(int(t_dec)) if cfg.minute_utc_fn else None
    d = risk.check(TradeSignal(mod, side_, entry_est, stop_plan, tgt_plan, c, int(t_dec), sig.tag), mu,
                   cost_reserve_usd=c * (2 * cfg.fees_per_side + cfg.reserve * tv))
    if not d.approved:
        log.append((i_ref, "reject", "replay", d.reason)); return None
    return {"ref": ref, "entry_plan": entry_est, "stop_plan": stop_plan, "contracts": c}


def _normalize(signals, t) -> list[tuple[int, int, te.Signal]]:
    """(t_dec, Signal) oder (t_dec, i_ref, Signal) -> (t_dec, i_ref, Signal), stabil nach (t_dec, i_ref) sortiert."""
    out = []
    for k, s in enumerate(signals):
        if len(s) == 2:
            t_dec, sig = s; i_ref = ref_index(t, t_dec)
        elif len(s) == 3:
            t_dec, i_ref, sig = s
            if i_ref is None:
                i_ref = ref_index(t, t_dec)
            elif not (0 <= int(i_ref) < len(t)) or int(t[int(i_ref)]) > int(t_dec):
                raise ValueError(f"Signal {k}: Referenztrade {i_ref} liegt nach der Entscheidungszeit")
        else:
            raise ValueError("Signal muss (t_dec, Signal) oder (t_dec, i_ref, Signal) sein")
        out.append((int(t_dec), int(i_ref), sig))
    out.sort(key=lambda x: (x[0], x[1]))
    return out


def run_signals_v2(day: str, price, ts, signals, risk: RiskManager, cfg: te.EngineConfig, module: str,
                   decision_log: list | None = None) -> list[te.TickTrade]:
    """signals: Liste von (t_dec_ns, Signal) oder (t_dec_ns, i_ref, Signal). Je (t_dec, i_ref) zaehlt das erste Signal."""
    p = np.asarray(price, dtype=np.int64); t = np.asarray(ts, dtype=np.int64)
    n = len(p)
    log = decision_log if decision_log is not None else []
    trades: list[te.TickTrade] = []
    if n == 0:
        risk.new_day(); return trades
    if n > 1 and np.any(np.diff(t) < 0):
        raise ValueError("Zeitstempel nicht aufsteigend")
    lat = int(round(cfg.latency_ms * 1_000_000)); slip = cfg.slippage_ticks; tv = cfg.tick_value
    fees_rt = 2 * cfg.fees_per_side; mg = cfg.management
    flat = cfg.flat_ts
    free_from = 0
    last_key = None
    for t_dec, i_ref, sig in _normalize(signals, t):
        key = (t_dec, i_ref)
        if key == last_key:
            continue
        last_key = key
        if i_ref < 0:
            log.append((0, "reject", "replay", "kein Trade vor der Entscheidung")); continue
        if i_ref < free_from:
            log.append((i_ref, "ignored", "replay", "Position/Auftrag offen")); continue
        o = _plan(i_ref, t_dec, sig, p, cfg, risk, module, log)
        if o is None:
            continue
        s_ = sig.side; c = o["contracts"]
        f = arrival_index(t, t_dec, cfg.latency_ms)                               # E2
        if f >= n:
            log.append((n - 1, "cancel", "replay", "Sessionende")); free_from = n; continue
        if flat is not None:                                                     # E4
            k_flat = max(int(np.searchsorted(t, flat, "left")), i_ref + 1)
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
        pend_exit_ts = None; pend_why = None
        if s_ * (fill - stop0) <= 0:
            notes.append("Fill hinter dem Stop -> Schutzausstieg"); pend_exit_ts, pend_why = t[f] + lat, "protect_invalid_stop"
        elif exceeded:
            notes.append(f"Risiko {actual:.2f} > Budget {budget:.2f}")
            if cfg.overrun_rule == "EXIT_IF_OVER" and actual > cfg.overrun_factor * budget:
                pend_exit_ts, pend_why = t[f] + lat, "protect_overrun"
        exit_at = (int(t[f]) + int(sig.max_hold_ms) * 1_000_000 + lat) if sig.max_hold_ms else None   # E3
        flat_at = (int(flat) + lat) if flat is not None else None                                      # E3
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
        res = None; mfe_run = 0; mae_run = 0; start = f + 1; prev_stop = stop0
        be_i = None
        while start < n and res is None:
            end = min(n, start + CHUNK)
            seg = p[start:end]; tsg = t[start:end]
            fav = s_ * (seg - fill)
            cm = np.maximum.accumulate(np.maximum(fav, mfe_run))
            cn = np.minimum.accumulate(np.minimum(fav, mae_run))
            Mfull = np.concatenate(([mfe_run], cm))
            stop_eff = np.full(len(seg), stop0, dtype=np.int64)
            if be_trig is not None or trail:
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
                    Mi = np.where(ok, fx._M_at(m, f, start, Mfull, p, s_, fill), 0)
                    cand = fill + s_ * (Mi - trail)
                    cand = np.where(ok & (Mi > trail), cand, stop0)
                    stop_eff = np.maximum(stop_eff, cand) if s_ > 0 else np.minimum(stop_eff, cand)
            hits = {}
            if flat_at is not None:
                k = np.nonzero(tsg >= flat_at)[0]
                if len(k): hits["flat_time"] = int(k[0])
            ks = np.nonzero(seg <= stop_eff)[0] if s_ > 0 else np.nonzero(seg >= stop_eff)[0]
            if len(ks): hits["stop"] = int(ks[0])
            if target is not None:
                kt = np.nonzero(seg >= target + 1)[0] if s_ > 0 else np.nonzero(seg <= target - 1)[0]
                if len(kt): hits["target"] = int(kt[0])
            if pend_exit_ts is not None:
                kp = np.nonzero(tsg >= pend_exit_ts)[0]
                if len(kp): hits["pend"] = int(kp[0])
            if exit_at is not None:
                ke = np.nonzero(tsg >= exit_at)[0]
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
                        jb = int(np.searchsorted(t, t[j], "right"))                       # E6: Ende des Bursts
                        worst = int(p[j:jb].min()) if s_ > 0 else int(p[j:jb].max())
                        px = (min(worst, st) - slip) if s_ > 0 else (max(worst, st) + slip)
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
        if res is None:
            j = n - 1; px = int(p[j]) - s_ * slip
            res = (j, px, "session_end", mfe_run, mae_run, prev_stop)
        j, px, why, mfe, mae, final_stop = res
        gross = (px - fill) * s_ * c
        fees = fees_rt * c; net = gross * tv - fees
        meta = dict(sig.meta); meta["exec"] = VERSION; meta["t_dec"] = int(t_dec)
        trades.append(te.TickTrade(module, day, s_, c, i_ref, int(t_dec), int(t_dec), f, int(t[f]), fill, j, int(t[j]), int(px),
                                   why, int(gross), round(fees, 4), round(net, 4), stop0, final_stop, target,
                                   round(planned, 4), round(actual, 4), exceeded, mfe, mae, sig.stop.anchor, sig.target.model,
                                   sig.tag, notes, meta, "MARKET"))
        log.append((j, "exit", why, int(px)))
        risk.on_close(net)
        free_from = j
    risk.new_day()
    return trades
