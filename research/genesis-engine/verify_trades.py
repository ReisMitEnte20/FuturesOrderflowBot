"""Unabhaengige Python-Nachrechnung von Backtest-Trades (Vorbereitung fuer die externe Pruefung).

Bewusst eigener, einfacher Rechenweg (kein Import von backtest.py): liest die Trade-Liste (JSONL) und die Tickdaten des
Tages, prueft je Trade
  1. Einstieg: Preis = Preis des Trades am Einstiegsindex +/- Slippage gegen uns; Zeitstempel passt
  2. Ausstieg: der Trade am Ausstiegsindex erfuellt die Ausstiegsbedingung (Stop erreicht / Ziel um >= 1 Tick
     ueberschritten / letzter Trade der Session)
  3. Reihenfolge: Ausstieg nach Einstieg; keine ueberlappenden Positionen (hoechstens eine offen)
  4. Netto-PnL aus Preisen und Kostenkonfiguration neu berechnet (Toleranz 1 Cent)
Ausgabe: Liste der Abweichungen (leer = alles nachgerechnet).
"""
from __future__ import annotations

import json

def _load_json(path):
    with open(path, encoding="utf-8") as fh:
        return json.load(fh)



def load_costs(fee_path: str, instrument_path: str, slippage_ticks: int | None = None) -> dict:
    f = _load_json(fee_path); i = _load_json(instrument_path)
    fees = 0.0
    for k in ("commissionPerSide", "exchangeFeePerSide", "clearingFeePerSide", "routingFeePerSide", "nfaFeePerSide", "otherFeePerSide"):
        fees = fees + float(f.get(k, 0))
    return {"tickValue": float(i["tickValue"]), "feesPerSide": fees,
            "slip": int(round(f["estimatedSlippageTicks"])) if slippage_ticks is None else slippage_ticks}


def verify_day(trades: list[dict], price: list[int], ts: list[int], costs: dict) -> list[str]:
    errs = []
    slip = costs["slip"]
    last_exit = -1
    n = len(price)
    for x in sorted(trades, key=lambda r: r["entry_idx"]):
        tag = f"{x['day']} {x['module']} @{x['entry_idx']}"
        e, k, s = x["entry_idx"], x["exit_idx"], x["side"]
        if not (0 <= e < k < n):
            errs.append(f"{tag}: Indizes unplausibel ({e}, {k})"); continue
        if e <= last_exit:
            errs.append(f"{tag}: ueberlappt mit vorherigem Trade")
        last_exit = k
        if x["entry_px"] != price[e] + s * slip or x["entry_ts"] != ts[e]:
            errs.append(f"{tag}: Einstieg {x['entry_px']} != Tradepreis {price[e]} + Slippage")
        px = price[k]
        if x["reason"] == "stop":
            st = x["stop_px"]
            ok = (px <= st and x["exit_px"] == min(px, st) - slip) if s > 0 else (px >= st and x["exit_px"] == max(px, st) + slip)
            if not ok:
                errs.append(f"{tag}: Stop-Ausstieg nicht belegt (Trade {px}, Stop {st}, Fuellung {x['exit_px']})")
        elif x["reason"] == "target":
            tg = x["target_px"]
            ok = (px >= tg + 1) if s > 0 else (px <= tg - 1)
            if not ok or x["exit_px"] != tg:
                errs.append(f"{tag}: Ziel-Ausstieg nicht belegt (Trade {px}, Ziel {tg})")
        elif x["reason"] == "session_end":
            if k != n - 1 or x["exit_px"] != price[n - 1] - s * slip:
                errs.append(f"{tag}: Sessionende-Ausstieg nicht am letzten Trade")
        else:
            errs.append(f"{tag}: unbekannter Ausstiegsgrund {x['reason']}")
        gross_ticks = (x["exit_px"] - x["entry_px"]) * s * x["contracts"]
        net = gross_ticks * costs["tickValue"] - 2 * costs["feesPerSide"] * x["contracts"]
        if abs(net - x["net_usd"]) > 0.01:
            errs.append(f"{tag}: Netto {x['net_usd']} != nachgerechnet {net:.4f}")
    return errs
