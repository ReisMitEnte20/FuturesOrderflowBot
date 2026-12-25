"""Uebernahme einer ATAS-API-Antwort (FobApiProbe, CumulativeTradesRequest) als Tagesdatei in die Tick-Datenbank.

Nur lesen der Probe-Dateien; geschrieben wird ausschliesslich unter --root. Die API liefert echte Einzeltrades
(CumulativeTrade.Ticks) mit Aggressorseite. Eine Abfrage darf hoechstens 7 Tage lang sein (ATAS-Doku), ein Handelstag passt.

Kennzeichnung: Quelle 'atas_api_cumulative', Kontrakt = Monatscode (z. B. MNQH7) ODER '<Instrument>.CONT' fuer den
Endloskontrakt. Endlos-Daten gehoeren in eine EIGENE Datenbank (z. B. F:\\ATAS_Data\\TickDB-Continuous).

  python -I api_import.py --root R --ticks <ticks_*.ndjson> --report <api_probe_*.json> --day 2026-01-05 [--contract MNQ.CONT]
"""
from __future__ import annotations

import argparse
import json
import os
import shutil
import sys
import tempfile
from datetime import date

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import globex  # noqa: E402
import tickdb  # noqa: E402


def find_step(report: dict, ticks_file: str) -> dict | None:
    name = os.path.basename(ticks_file)
    return next((s for s in report.get("steps", []) if s.get("tickFile") == name), None)


def import_day(root: str, ticks_file: str, report_file: str, day: date, contract: str | None = None,
               instrument: str = "MNQ", replace: bool = False) -> dict:
    rep = json.load(open(report_file, encoding="utf-8"))
    step = find_step(rep, ticks_file)
    if step is None:
        raise ValueError("Tickdatei gehoert nicht zu diesem Probe-Bericht")
    if rep.get("isReplay") is not False:
        raise ValueError("Probe lief nicht am echten Datenfeed (isReplay != false)")
    src_instr = rep.get("instrument", "")
    cont = contract or (instrument + tickdb.CONTINUOUS_SUFFIX if tickdb.globex_norm(src_instr) is None else tickdb.globex_norm(src_instr))
    sess = globex.session(day)
    if not sess.is_trading:
        raise ValueError(f"{day} ist kein Handelstag")
    req_from, req_to = str(step["requestedFromUtc"]), str(step["requestedToUtc"])
    covers = req_from[:19] <= globex.iso(sess.start_utc)[:19] and req_to[:19] >= globex.iso(sess.end_utc)[:19]
    tmp = tempfile.mkdtemp(prefix="api_import_")
    try:
        json.dump({"recorder": rep.get("probe"), "instrument": src_instr, "tickSize": rep.get("tickSize") or 0.25},
                  open(os.path.join(tmp, "meta.json"), "w", encoding="utf-8"))
        json.dump({"runId": os.path.basename(report_file), "clean": bool(step.get("answered")) and not step.get("errors"),
                   "totalDrops": 0}, open(os.path.join(tmp, "summary.json"), "w", encoding="utf-8"))
        n = 0
        with open(ticks_file, encoding="utf-8") as fi, open(os.path.join(tmp, "ticks.ndjson"), "w", encoding="utf-8") as fo:
            for line in fi:
                o = json.loads(line)
                n += 1
                fo.write(json.dumps({"seq": n, "tMarket": o["t"], "dataType": "Trade", "price": o["p"], "volume": o["v"],
                                     "direction": o.get("d") or None}) + "\n")
        ev = {"contractVerified": True, "contractKind": "continuous" if tickdb.is_continuous_label(cont) else "month",
              "dataTypeVerified": True, "replayEndProven": bool(step.get("answered")) and covers,
              "apiAnswered": step.get("answered"), "apiSeconds": step.get("seconds"), "apiTicks": step.get("ticks"),
              "requestedFromUtc": req_from, "requestedToUtc": req_to, "requestCoversSession": covers,
              "sourceInstrument": src_instr, "probeReport": os.path.basename(report_file)}
        return tickdb.ingest(root, tmp, cont, day, "atas_api_cumulative", None, None, "CumulativeTrades", ev,
                             tick_size=float(rep.get("tickSize") or 0.25), instrument=instrument, replace=replace)
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--root", required=True); ap.add_argument("--ticks", required=True); ap.add_argument("--report", required=True)
    ap.add_argument("--day", required=True); ap.add_argument("--contract"); ap.add_argument("--replace", action="store_true")
    a = ap.parse_args(argv)
    m = import_day(a.root, a.ticks, a.report, date.fromisoformat(a.day), a.contract, replace=a.replace)
    keys = ("tradingDay", "contract", "contractKind", "status", "statusReasons", "trades", "volume", "delta", "firstTradeUtc",
            "lastTradeUtc", "maxGapSeconds", "sessionCoveragePct", "tradesWithoutAggressor", "generatedTicks", "qualityFlags")
    print(json.dumps({k: m.get(k) for k in keys} | {"file": m["file"]}, indent=1, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
