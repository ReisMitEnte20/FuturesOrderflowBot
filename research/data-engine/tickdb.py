"""Lokale MNQ-Tickdatenbank: ein Parquet (ZSTD) je Kontrakt und Globex-Handelstag + Manifest + Katalog.

Ablage:  <root>/<instrument>/<contract>/<yyyy>/<yyyy-mm-dd>.parquet   (+ .manifest.json)
         <root>/catalog.json   (Status je Tag, aus den Manifesten neu aufgebaut)

Regeln (aus dem Auftrag):
  - Einzeltrades in Originalreihenfolge; KEINE Deduplizierung (gleiche Zeit/Preis/Menge bleiben getrennte Trades).
  - Zeit immer UTC; Aufloesung wird mitgefuehrt (ATAS: 100 ns).
  - Fehlende Werte bleiben leer (bid/ask im Tick-Modus = von ATAS generiert -> NICHT gespeichert; trade_id fehlt im Replay).
  - Kontrakte werden nie gemischt; ein Tag gehoert genau einem Kontrakt.
  - Ein Tag wird erst nach erneutem Lesen + Pruefsummenvergleich als fertig gefuehrt (atomares Ersetzen).
  - Bestehende Tagesdateien werden nie stillschweigend ueberschrieben (nur mit replace=True und Sicherung der alten Datei).

Aufruf:  python -I tickdb.py ingest  --root R --recording DIR --contract MNQZ6 --day 2026-12-03 --source atas_replay
                                     --replay-mode ticks --replay-speed 100x [--data-type TradesAndGeneratedBestPrices] [--evidence JSON]
         python -I tickdb.py verify  --root R [--day ...]
         python -I tickdb.py catalog --root R
         python -I tickdb.py estimate --root R
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import sys
from datetime import date, datetime, timezone

import pyarrow as pa
import pyarrow.parquet as pq

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import globex  # noqa: E402

SCHEMA_VERSION = "fob-tickdb-1"
STATUSES = ("COMPLETE", "PARTIAL", "DOWNLOADING", "MISSING", "CORRUPT", "UNAVAILABLE", "MARKET_CLOSED", "UNVERIFIED")

SCHEMA = pa.schema([
    ("timestamp_utc", pa.timestamp("ns", tz="UTC")),
    ("resolution", pa.dictionary(pa.int8(), pa.string())),
    ("trading_day", pa.date32()),
    ("instrument", pa.dictionary(pa.int8(), pa.string())),
    ("contract", pa.dictionary(pa.int8(), pa.string())),
    ("price", pa.float64()),
    ("price_ticks", pa.int64()),
    ("volume", pa.int64()),
    ("aggressor_side", pa.dictionary(pa.int8(), pa.string())),
    ("aggressor_source", pa.dictionary(pa.int8(), pa.string())),
    ("bid", pa.float64()),
    ("ask", pa.float64()),
    ("trade_id", pa.string()),
    ("source_sequence", pa.int64()),
    ("recorder_sequence", pa.int64()),
    ("data_source", pa.dictionary(pa.int8(), pa.string())),
    ("replay_mode", pa.dictionary(pa.int8(), pa.string())),
    ("replay_speed", pa.dictionary(pa.int8(), pa.string())),
    ("quality_flags", pa.string()),
])

GAP_FLAG_SECONDS = 120          # Luecken > 2 min werden im Manifest gelistet
PARTIAL_EDGE_SECONDS = 600      # erster/letzter Trade > 10 min von der Sitzungsgrenze -> PARTIAL
PARTIAL_GAP_SECONDS = 1800      # innere Luecke > 30 min (ausser Pause) -> PARTIAL


def parse_ts(s: str) -> int:
    """'2026-12-03T08:00:00.0023999Z' -> ns seit Epoche (exakt, ohne float)."""
    s = s.rstrip("Z")
    base, _, frac = s.partition(".")
    dt = datetime.strptime(base, "%Y-%m-%dT%H:%M:%S").replace(tzinfo=timezone.utc)
    frac = (frac + "000000000")[:9]
    return int(dt.timestamp()) * 1_000_000_000 + int(frac)


def ns_iso(ns: int) -> str:
    return datetime.fromtimestamp(ns // 1_000_000_000, timezone.utc).strftime("%Y-%m-%dT%H:%M:%S") + f".{ns % 1_000_000_000:09d}Z"


def sha256_file(p: str) -> str:
    h = hashlib.sha256()
    with open(p, "rb") as f:
        for b in iter(lambda: f.read(1 << 20), b""):
            h.update(b)
    return h.hexdigest()


def content_hash(ts, price_ticks, vol, side) -> str:
    """Kanonische Pruefsumme ueber (ns, Preis in Ticks, Menge, Seite) in Reihenfolge - unabhaengig von der Parquet-Kodierung."""
    h = hashlib.sha256()
    for a, b, c, d in zip(ts, price_ticks, vol, side):
        h.update(f"{a},{b},{c},{d or ''}\n".encode())
    return h.hexdigest()


def day_paths(root: str, instrument: str, contract: str, day: date) -> tuple[str, str]:
    d = os.path.join(root, instrument, contract, f"{day.year:04d}")
    base = os.path.join(d, day.isoformat())
    return base + ".parquet", base + ".manifest.json"


def read_recording(rec_dir: str, start_ns: int, end_ns: int):
    """Streamt ticks.ndjson; liefert Trades innerhalb [start,end) in Recorder-Reihenfolge plus Zaehler ausserhalb."""
    cols = {"ts": [], "price": [], "vol": [], "side": [], "seq": []}
    outside = before = after = nontrade = 0
    vol_fraction = 0
    with open(os.path.join(rec_dir, "ticks.ndjson"), encoding="utf-8") as f:
        for line in f:
            o = json.loads(line)
            if o.get("dataType") != "Trade":
                nontrade += 1
                continue
            t = parse_ts(o["tMarket"])
            if t < start_ns:
                before += 1; outside += 1; continue
            if t >= end_ns:
                after += 1; outside += 1; continue
            v = o["volume"]
            if float(v) != int(float(v)):
                vol_fraction += 1
            cols["ts"].append(t)
            cols["price"].append(float(o["price"]))
            cols["vol"].append(int(round(float(v))))
            d = o.get("direction")
            cols["side"].append(d if d in ("Buy", "Sell") else None)
            cols["seq"].append(int(o["seq"]))
    return cols, {"outsideWindow": outside, "beforeStart": before, "afterEnd": after, "nonTradeEvents": nontrade,
                  "fractionalVolume": vol_fraction}


def analyze(ts: list[int], sess: globex.Session) -> dict:
    s_ns = int(sess.start_utc.timestamp()) * 1_000_000_000
    e_ns = int(sess.end_utc.timestamp()) * 1_000_000_000
    gaps = []
    max_gap = 0
    unordered = 0
    for a, b in zip(ts, ts[1:]):
        g = b - a
        if g < 0:
            unordered += 1
        if g > max_gap:
            max_gap = g
        if g > GAP_FLAG_SECONDS * 1_000_000_000:
            gaps.append({"fromUtc": ns_iso(a), "toUtc": ns_iso(b), "seconds": round(g / 1e9, 1)})
    return {
        "firstTradeUtc": ns_iso(ts[0]) if ts else None,
        "lastTradeUtc": ns_iso(ts[-1]) if ts else None,
        "startGapSeconds": round((ts[0] - s_ns) / 1e9, 1) if ts else None,
        "endGapSeconds": round((e_ns - ts[-1]) / 1e9, 1) if ts else None,
        "maxGapSeconds": round(max_gap / 1e9, 1),
        "gapsOver120s": gaps[:200], "gapsOver120sCount": len(gaps),
        "timeOrderViolations": unordered,
    }


SEGMENTS_ET = (("Asien", (18, 0), (3, 0)), ("London", (3, 0), (9, 30)), ("New York", (9, 30), (16, 0)), ("Spaet", (16, 0), (17, 0)))
RTH_GAP_SECONDS = 60            # New-York-Kernzeit 09:30-16:00 ET: laenger ohne Trade -> Datenluecke (MNQ handelt dort sekuendlich)
GENERATED_SHARE = 0.5           # Anteil Minuten, die exakt auf :00.0000000 beginnen -> Verdacht auf generierte Ticks


def _iso_ns(n: int) -> str:
    sec, frac = divmod(n, 1_000_000_000)
    return datetime.fromtimestamp(sec, timezone.utc).strftime("%Y-%m-%dT%H:%M:%S") + f".{frac // 100:07d}Z"


def quality(cols: dict, sess: globex.Session, day: date) -> dict:
    """Zusaetzliche Pruefungen (2026-12-22, PULSE GLOBAL): Abdeckung je Sitzungsabschnitt, Recorder-Sequenz, identische
    Nachbarzeilen, Aggressorseite, Signatur generierter Ticks (ATAS CandlesAndGeneratedBestPrices: jede Minute beginnt
    exakt auf :00.0000000, Abstaende 60/N) sowie 1-Minuten-Balken fuer Chart/Replay im Dashboard (aus denselben Trades)."""
    from datetime import time as dtime, timedelta as td
    ts, prices, vols, sides, seqs = cols["ts"], cols["price"], cols["vol"], cols["side"], cols["seq"]
    s_min = int(sess.start_utc.timestamp()) // 60
    e_min = int(sess.end_utc.timestamp()) // 60
    minutes = set(t // 60_000_000_000 for t in ts)
    cov = {}
    for name, (h0, m0), (h1, m1) in SEGMENTS_ET:
        d0 = day - td(days=1) if name == "Asien" else day
        a = int(globex.to_utc(d0, dtime(h0, m0)).timestamp()) // 60
        b = int(globex.to_utc(day, dtime(h1, m1)).timestamp()) // 60
        a, b = max(a, s_min), min(b, e_min)
        cov[name] = None if b <= a else round(100.0 * sum(1 for m in range(a, b) if m in minutes) / (b - a), 1)
    rth_a = int(globex.to_utc(day, dtime(9, 30)).timestamp() * 1e9)
    rth_b = int(globex.to_utc(day, dtime(16, 0)).timestamp() * 1e9)
    rth_gaps = []
    for x, y in zip(ts, ts[1:]):
        if rth_a <= x and y < rth_b and (y - x) > RTH_GAP_SECONDS * 1_000_000_000:
            rth_gaps.append({"fromUtc": _iso_ns(x), "toUtc": _iso_ns(y), "seconds": round((y - x) / 1e9, 1)})
    seen, dup_seq = set(), 0
    for q in seqs:
        if q in seen:
            dup_seq += 1
        seen.add(q)
    same_rows = sum(1 for i in range(1, len(ts)) if ts[i] == ts[i - 1] and prices[i] == prices[i - 1]
                    and vols[i] == vols[i - 1] and sides[i] == sides[i - 1])
    no_side = sum(1 for x in sides if x is None)
    first_of_min, on_zero = {}, 0
    for t in ts:
        m = t // 60_000_000_000
        if m not in first_of_min:
            first_of_min[m] = t
    on_zero = sum(1 for m, t in first_of_min.items() if t == m * 60_000_000_000)
    gen_share = round(on_zero / len(first_of_min), 4) if first_of_min else 0.0
    bars, cur = [], None
    for t, p, v, sd in zip(ts, prices, vols, sides):
        m = t // 60_000_000_000
        if cur is None or cur[0] != m:
            if cur is not None:
                bars.append(cur)
            cur = [m, p, p, p, p, 0, 0]
        cur[2] = max(cur[2], p); cur[3] = min(cur[3], p); cur[4] = p; cur[5] += v
        cur[6] += v if sd == "Buy" else (-v if sd == "Sell" else 0)
    if cur is not None:
        bars.append(cur)
    return {
        "sessionCoveragePct": cov,
        "rthGaps": rth_gaps[:50], "rthGapCount": len(rth_gaps),
        "recorderSequence": {"duplicates": dup_seq, "ascending": all(b > a for a, b in zip(seqs, seqs[1:]))},
        "identicalNeighbourRows": same_rows,
        "tradesWithoutAggressor": no_side,
        "generatedTicks": {"minutesStartingExactlyOnZero": on_zero, "minutesWithTrades": len(first_of_min), "share": gen_share,
                           "suspected": len(first_of_min) >= 10 and gen_share >= GENERATED_SHARE},
        "minuteBars": {"fields": ["minuteUtcEpoch", "open", "high", "low", "close", "volume", "delta"], "rows": bars},
    }


def decide_status(trades: int, a: dict, ev: dict, qa: dict | None = None) -> tuple[str, list[str]]:
    why = []
    if not ev.get("contractVerified") or not ev.get("dataTypeVerified"):
        why.append("Kontrakt oder Datentyp nicht belegt")
        return "UNVERIFIED", why
    if qa and qa["generatedTicks"]["suspected"]:
        return "UNVERIFIED", [f"Verdacht auf generierte Ticks: {qa['generatedTicks']['share']:.0%} der Minuten beginnen exakt auf :00.0000000"]
    if trades == 0:
        return "MISSING", ["keine Trades im Fenster"]
    if ev.get("recorderDrops", 0) > 0:
        why.append(f"Recorder-Drops {ev['recorderDrops']}")
    if not ev.get("replayEndProven", False):
        why.append("Replay-Ende nicht unabhaengig belegt")
    if a["startGapSeconds"] is not None and a["startGapSeconds"] > PARTIAL_EDGE_SECONDS:
        why.append(f"erster Trade {a['startGapSeconds']} s nach Sitzungsbeginn")
    if a["endGapSeconds"] is not None and a["endGapSeconds"] > PARTIAL_EDGE_SECONDS:
        why.append(f"letzter Trade {a['endGapSeconds']} s vor Sitzungsende")
    if a["maxGapSeconds"] > PARTIAL_GAP_SECONDS:
        why.append(f"innere Luecke {a['maxGapSeconds']} s")
    if a["timeOrderViolations"]:
        why.append(f"{a['timeOrderViolations']} Zeitruecklaeufe")
    if qa and qa["recorderSequence"]["duplicates"]:
        why.append(f"{qa['recorderSequence']['duplicates']} doppelte Recorder-Sequenznummern")
    if qa and qa.get("rthGapCount"):
        g = max(qa["rthGaps"], key=lambda x: x["seconds"])
        why.append(f"{qa['rthGapCount']} Luecke(n) > {RTH_GAP_SECONDS} s in der New-York-Kernzeit (groesste {g['seconds']} s ab {g['fromUtc']})")
    if qa and qa["tradesWithoutAggressor"]:
        why.append(f"{qa['tradesWithoutAggressor']} Trades ohne Aggressorseite")
    return ("PARTIAL" if why else "COMPLETE"), why


CONTINUOUS_SUFFIX = ".CONT"     # Endloskontrakt: eigene Kennung, eigene Datenbank, nie mit Monatskontrakten gemischt


def is_continuous_label(contract: str) -> bool:
    return contract.endswith(CONTINUOUS_SUFFIX)


def continuous_source(rec_instr: str, instrument: str) -> tuple[bool, str | None]:
    """ATAS kennzeichnet den Endloskontrakt mit '#' ('#MNQH7@CME' = Endlos, aktuell auf MNQH7). Ohne '#' zaehlt nur das
    reine Symbol ohne Monatscode ('MNQ'). Liefert (ist Endlos-Quelle von instrument, Monatshinweis aus dem Namen)."""
    raw = (rec_instr or "").strip().upper()
    if raw.startswith("#"):
        base = raw[1:].split("@")[0]
        mc = globex_norm(base)
        return (base == instrument or (mc is not None and mc[:-2] == instrument)), mc
    return raw.split("@")[0] == instrument, None


def ingest(root: str, rec_dir: str, contract: str, day: date, source: str, replay_mode: str | None,
           replay_speed: str | None, data_type: str | None, evidence: dict, tick_size: float = 0.25,
           instrument: str = "MNQ", replace: bool = False) -> dict:
    sess = globex.session(day)
    if not sess.is_trading:
        raise ValueError(f"{day} ist kein Handelstag ({sess.kind}: {sess.note})")
    meta = json.load(open(os.path.join(rec_dir, "meta.json"), encoding="utf-8"))
    summary_p = os.path.join(rec_dir, "summary.json")
    summary = json.load(open(summary_p, encoding="utf-8")) if os.path.exists(summary_p) else {}
    rec_instr = meta.get("instrument", "")
    continuous = is_continuous_label(contract)
    if continuous:
        # Endloskontrakt nur mit ausdruecklicher Kennung <Instrument>.CONT und nur aus einer Endlos-Quelle (kein Monatscode)
        ok, front_hint = continuous_source(rec_instr, instrument)
        if contract != instrument + CONTINUOUS_SUFFIX or not ok:
            raise ValueError(f"Endloskontrakt '{contract}': Quelle '{rec_instr}' ist kein Endloskontrakt von {instrument} (kein Mischen)")
        evidence = dict(evidence, continuousFrontHint=front_hint)
    elif globex_norm(rec_instr) != contract:
        raise ValueError(f"Aufnahme-Instrument '{rec_instr}' passt nicht zu Kontrakt '{contract}' (kein Mischen)")
    if abs(float(meta.get("tickSize", tick_size)) - tick_size) > 1e-12:
        raise ValueError(f"Tickgroesse {meta.get('tickSize')} != {tick_size}")
    s_ns = int(sess.start_utc.timestamp()) * 1_000_000_000
    e_ns = int(sess.end_utc.timestamp()) * 1_000_000_000
    cols, counts = read_recording(rec_dir, s_ns, e_ns)
    n = len(cols["ts"])
    pticks = []
    off_grid = 0
    for p in cols["price"]:
        q = p / tick_size
        r = round(q)
        if abs(q - r) > 1e-6:
            off_grid += 1
        pticks.append(int(r))
    flags = []
    if off_grid:
        flags.append("price_off_tick_grid")
    if counts["fractionalVolume"]:
        flags.append("fractional_volume")
    if continuous:
        flags.append("continuous_contract")
    a = analyze(cols["ts"], sess)
    qa = quality(cols, sess, day)
    ev = dict(evidence)
    ev.setdefault("recorderDrops", summary.get("totalDrops", 0))
    ev.setdefault("recorderClean", summary.get("clean"))
    status, why = decide_status(n, a, ev, qa)
    row_flags = ",".join(flags) if flags else None
    tbl = pa.Table.from_pydict({
        "timestamp_utc": pa.array(cols["ts"], pa.int64()).cast(pa.timestamp("ns", tz="UTC")),
        "resolution": pa.array(["100ns"] * n).dictionary_encode().cast(pa.dictionary(pa.int8(), pa.string())),
        "trading_day": pa.array([day] * n, pa.date32()),
        "instrument": pa.array([instrument] * n).dictionary_encode().cast(pa.dictionary(pa.int8(), pa.string())),
        "contract": pa.array([contract] * n).dictionary_encode().cast(pa.dictionary(pa.int8(), pa.string())),
        "price": pa.array(cols["price"], pa.float64()),
        "price_ticks": pa.array(pticks, pa.int64()),
        "volume": pa.array(cols["vol"], pa.int64()),
        "aggressor_side": pa.array(cols["side"], pa.string()).dictionary_encode().cast(pa.dictionary(pa.int8(), pa.string())),
        "aggressor_source": pa.array(["atas_trade_direction"] * n).dictionary_encode().cast(pa.dictionary(pa.int8(), pa.string())),
        "bid": pa.nulls(n, pa.float64()),
        "ask": pa.nulls(n, pa.float64()),
        "trade_id": pa.nulls(n, pa.string()),
        "source_sequence": pa.nulls(n, pa.int64()),
        "recorder_sequence": pa.array(cols["seq"], pa.int64()),
        "data_source": pa.array([source] * n).dictionary_encode().cast(pa.dictionary(pa.int8(), pa.string())),
        "replay_mode": pa.array([replay_mode] * n, pa.string()).dictionary_encode().cast(pa.dictionary(pa.int8(), pa.string())),
        "replay_speed": pa.array([replay_speed] * n, pa.string()).dictionary_encode().cast(pa.dictionary(pa.int8(), pa.string())),
        "quality_flags": pa.array([row_flags] * n, pa.string()),
    }, schema=SCHEMA)
    pq_path, man_path = day_paths(root, instrument, contract, day)
    os.makedirs(os.path.dirname(pq_path), exist_ok=True)
    if os.path.exists(pq_path) and not replace:
        raise FileExistsError(f"Tagesdatei existiert bereits: {pq_path} (kein stilles Ueberschreiben; replace=True sichert die alte Datei)")
    tmp = pq_path + ".tmp"
    pq.write_table(tbl, tmp, compression="zstd", compression_level=9, use_dictionary=True,
                   write_statistics=True, row_group_size=256_000)
    # Neu lesen und gegen die Eingabe pruefen, erst dann atomar ersetzen
    chk = pq.read_table(tmp, columns=["timestamp_utc", "price_ticks", "volume", "aggressor_side"])
    h_in = content_hash(cols["ts"], pticks, cols["vol"], cols["side"])
    h_out = content_hash(chk.column("timestamp_utc").cast(pa.int64()).to_pylist(), chk.column("price_ticks").to_pylist(),
                         chk.column("volume").to_pylist(), chk.column("aggressor_side").cast(pa.string()).to_pylist())
    if chk.num_rows != n or h_in != h_out:
        os.remove(tmp)
        raise RuntimeError(f"Pruefung nach dem Schreiben fehlgeschlagen (rows {chk.num_rows}/{n}, hash gleich={h_in == h_out})")
    if os.path.exists(pq_path):
        bak = pq_path + f".replaced-{datetime.now(timezone.utc):%Y%m%dT%H%M%SZ}"
        shutil.move(pq_path, bak)
        if os.path.exists(man_path):
            shutil.move(man_path, bak.replace(".parquet", ".manifest.json"))
    os.replace(tmp, pq_path)
    buy = sum(v for v, s in zip(cols["vol"], cols["side"]) if s == "Buy")
    sell = sum(v for v, s in zip(cols["vol"], cols["side"]) if s == "Sell")
    vol = sum(cols["vol"])
    prices = cols["price"]
    manifest = {
        "schema": SCHEMA_VERSION,
        "instrument": instrument, "contract": contract, "tradingDay": day.isoformat(),
        "contractKind": "continuous" if continuous else "month",
        "session": sess.as_dict(),
        "status": status, "statusReasons": why,
        "trades": n, "volume": vol, "buyVolume": buy, "sellVolume": sell, "unknownVolume": vol - buy - sell, "delta": buy - sell,
        "ohlc": {"open": prices[0], "high": max(prices), "low": min(prices), "close": prices[-1]} if n else None,
        **a,
        "counts": counts, "qualityFlags": flags + (["generated_ticks_suspected"] if qa["generatedTicks"]["suspected"] else []),
        **qa,
        "source": {"dataSource": source, "replayMode": replay_mode, "replaySpeed": replay_speed, "atasDataType": data_type,
                   "recording": os.path.basename(os.path.normpath(rec_dir)), "recorder": meta.get("recorder"),
                   "recorderRunId": summary.get("runId"), "recorderDrops": summary.get("totalDrops"),
                   "recorderClean": summary.get("clean"), "tickSize": tick_size},
        "evidence": ev,
        "file": {"path": os.path.relpath(pq_path, root).replace("\\", "/"), "bytes": os.path.getsize(pq_path),
                 "sha256": sha256_file(pq_path), "contentSha256": h_in, "compression": "zstd-9"},
        "createdUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    }
    with open(man_path + ".tmp", "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=1)
    os.replace(man_path + ".tmp", man_path)
    build_catalog(root)
    return manifest


def globex_norm(s: str) -> str | None:
    import re
    m = re.match(r"^([A-Z]+?)([FGHJKMNQUVXZ])(\d{1,2})$", (s or "").upper().split("@")[0])
    return None if not m else f"{m.group(1)}{m.group(2)}{m.group(3)[-1]}"


def verify_day(root: str, man_path: str) -> dict:
    m = json.load(open(man_path, encoding="utf-8"))
    p = os.path.join(root, m["file"]["path"])
    res = {"day": m["tradingDay"], "contract": m["contract"], "ok": False}
    try:
        if sha256_file(p) != m["file"]["sha256"]:
            res["why"] = "Datei-Pruefsumme weicht ab"; return res
        t = pq.read_table(p, columns=["timestamp_utc", "price_ticks", "volume", "aggressor_side"])
        h = content_hash(t.column("timestamp_utc").cast(pa.int64()).to_pylist(), t.column("price_ticks").to_pylist(),
                         t.column("volume").to_pylist(), t.column("aggressor_side").cast(pa.string()).to_pylist())
        if t.num_rows != m["trades"] or h != m["file"]["contentSha256"]:
            res["why"] = "Inhalt weicht vom Manifest ab"; return res
        res["ok"] = True
    except Exception as e:  # noqa: BLE001
        res["why"] = f"nicht lesbar: {e}"
    return res


def build_catalog(root: str) -> dict:
    days = []
    for dp, _, files in os.walk(root):
        for fn in files:
            if fn.endswith(".manifest.json"):
                try:
                    m = json.load(open(os.path.join(dp, fn), encoding="utf-8"))
                except Exception:  # noqa: BLE001
                    continue
                days.append({k: m.get(k) for k in ("tradingDay", "instrument", "contract", "status", "statusReasons", "trades",
                                                    "volume", "delta", "firstTradeUtc", "lastTradeUtc", "maxGapSeconds")}
                            | {"bytes": m["file"]["bytes"], "dataSource": m["source"]["dataSource"],
                               "replaySpeed": m["source"]["replaySpeed"], "path": m["file"]["path"]})
    days.sort(key=lambda x: (x["tradingDay"], x["contract"]))
    cat = {"schema": SCHEMA_VERSION, "updatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"), "days": days}
    tmp = os.path.join(root, "catalog.json.tmp")
    os.makedirs(root, exist_ok=True)
    with open(tmp, "w", encoding="utf-8") as f:
        json.dump(cat, f, indent=1)
    os.replace(tmp, os.path.join(root, "catalog.json"))
    return cat


def estimate(root: str) -> dict:
    cat = build_catalog(root)
    full = [d for d in cat["days"] if d["status"] in ("COMPLETE", "PARTIAL") and d["trades"]]
    if not full:
        return {"note": "keine gemessenen Tage"}
    b = sorted(d["bytes"] for d in full)
    t = sorted(d["trades"] for d in full)
    avg_b = sum(b) / len(b)
    return {"measuredDays": len(full), "bytesPerDayAvg": round(avg_b), "bytesPerDayMax": b[-1],
            "tradesPerDayAvg": round(sum(t) / len(t)), "bytesPerTrade": round(sum(b) / sum(t), 2),
            "estimateBytes": {str(n): round(avg_b * n) for n in (30, 90, 250, 500)},
            "note": "nur Parquet-Tagesdateien; Rohaufnahmen/Archive gesondert"}


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    g = sub.add_parser("ingest")
    g.add_argument("--root", required=True); g.add_argument("--recording", required=True)
    g.add_argument("--contract", required=True); g.add_argument("--day", required=True)
    g.add_argument("--source", default="atas_replay"); g.add_argument("--replay-mode"); g.add_argument("--replay-speed")
    g.add_argument("--data-type"); g.add_argument("--evidence", default="{}"); g.add_argument("--replace", action="store_true")
    v = sub.add_parser("verify"); v.add_argument("--root", required=True)
    c = sub.add_parser("catalog"); c.add_argument("--root", required=True)
    e = sub.add_parser("estimate"); e.add_argument("--root", required=True)
    a = ap.parse_args(argv)
    if a.cmd == "ingest":
        ev = json.loads(a.evidence) if not os.path.exists(a.evidence) else json.load(open(a.evidence, encoding="utf-8"))
        m = ingest(a.root, a.recording, a.contract, date.fromisoformat(a.day), a.source, a.replay_mode, a.replay_speed,
                   a.data_type, ev, replace=a.replace)
        print(json.dumps({k: m[k] for k in ("tradingDay", "contract", "status", "statusReasons", "trades", "volume", "delta",
                                            "firstTradeUtc", "lastTradeUtc", "maxGapSeconds")} | {"file": m["file"]}, indent=1))
        return 0
    if a.cmd == "verify":
        bad = 0
        for dp, _, files in os.walk(a.root):
            for fn in files:
                if fn.endswith(".manifest.json"):
                    r = verify_day(a.root, os.path.join(dp, fn)); bad += not r["ok"]; print(json.dumps(r))
        return 1 if bad else 0
    if a.cmd == "catalog":
        print(json.dumps(build_catalog(a.root), indent=1)); return 0
    if a.cmd == "estimate":
        print(json.dumps(estimate(a.root), indent=1)); return 0
    return 2


if __name__ == "__main__":
    raise SystemExit(main())
