r"""Tick-Datenbank Format 2 (fob-tickdb-2) mit gestuftem, verlustfrei geprueftem Import aus der ATAS-API (GENESIS).

Warum ein neues Format: Benchmark 2026-12-23 (bench_compression.py, 05.-07.01.2026, 3,55 Mio. Trades):
  fob-tickdb-1 (zstd-9, Dictionary, 19 Spalten)        6,8 Byte/Trade
  fob-tickdb-2 (zstd-9, DELTA_BINARY_PACKED Zeit+Preis)  2,7 Byte/Trade, Schreiben 0,3 s/Tag, alle Varianten verlustfrei
  zstd-19 bringt nur 1,5 % weniger bei 5x Schreibzeit -> zstd-9.

Spalten (eine Zeile = ein Einzeltrade der API, Reihenfolge = Reihenfolge der Quelle):
  timestamp_utc  timestamp[ns, UTC]  (DELTA_BINARY_PACKED)
  price_ticks    int32  Preis / tickSize                 (DELTA_BINARY_PACKED)
  volume         int32
  side           int8   +1 Buy, -1 Sell, 0 unbekannt     (Feld 'd' der Probe = Aggressor des Einzeltrades)
  side_tick      int8   Feld 'td' (Richtung des Einzelticks)
  side_cum       int8   Feld 'cd' (Richtung des kumulierten Trades)
  bid_ticks/ask_ticks int32 nullable - die API liefert keine Quotes: immer leer, nie erfunden.
Herkunft/tickSize/Seiten-Namen stehen in den Parquet-Metadaten und im Manifest.

Importzustaende je Auftrag (job.json im Staging-Ordner):
  RAW_DOWNLOADING -> RAW_COMPLETE -> PARSING -> COMPRESSING -> VERIFYING -> BACKUP_VERIFYING -> COMPLETE -> RAW_RETIRED
Rohdateien werden NUR im Staging-Ordner dieses Downloaders geloescht, nur fuer den eigenen Auftrag und nur wenn alle
Pruefungen bestanden sind (Schreiber zu, Tag vollstaendig geladen, Parquet von Platte neu gelesen und je Trade gleich,
kanonische SHA-256, Rohdatei byte-genau aus den Spalten rekonstruierbar, Backup gelesen und gleich, Manifest + Katalog).
Sonst bleibt die Rohdatei liegen und der Grund steht in job.json.
"""
from __future__ import annotations

import hashlib
import io
import json
import os
import shutil
import sys
from datetime import date, datetime, timezone

import numpy as np
import pyarrow as pa
import pyarrow.compute as pc
import pyarrow.json as pj
import pyarrow.parquet as pq

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import globex  # noqa: E402
import tickdb  # noqa: E402

SCHEMA_VERSION = "fob-tickdb-2"
CANON = "fob-canon-1"          # SHA-256 ueber gepackte Zeilen <i8 ts_ns, <i8 price_ticks, <i8 volume, i1 side, i1 side_tick, i1 side_cum>
SCHEMA = pa.schema([
    ("timestamp_utc", pa.timestamp("ns", tz="UTC")),
    ("price_ticks", pa.int32()),
    ("volume", pa.int32()),
    ("side", pa.int8()),
    ("side_tick", pa.int8()),
    ("side_cum", pa.int8()),
    ("bid_ticks", pa.int32()),
    ("ask_ticks", pa.int32()),
])
ENCODING = {"timestamp_utc": "DELTA_BINARY_PACKED", "price_ticks": "DELTA_BINARY_PACKED"}
ZSTD_LEVEL = 9
ROW_GROUP = 1 << 20
SIDE_CODE = {"Buy": 1, "Sell": -1}
RAW_SCHEMA = pa.schema([("t", pa.string()), ("p", pa.float64()), ("v", pa.int64()),
                        ("d", pa.string()), ("td", pa.string()), ("cd", pa.string())])
STATES = ("RAW_DOWNLOADING", "RAW_COMPLETE", "PARSING", "COMPRESSING", "VERIFYING", "BACKUP_VERIFYING", "COMPLETE", "RAW_RETIRED")
# Qualitaetsstatus (GENESIS). COMPLETE_VERIFIED nur mit zweiter, unabhaengiger Quelle (Recorder/Replay) - die API allein
# ergibt hoechstens COMPLETE_SINGLE_SOURCE.
# COMPLETE_THIN_MARKET: einzige Auffaelligkeit sind NY-Kernzeit-Luecken > 60 s, jede passt zur Handelsrate der 30 min davor
# (erwartet <= 3 Trades), Tag zweimal identisch geladen -> duenner Markt (Feiertag, MNQ 2019), kein Datenverlust belegt.
# Eigener Status: Forschung nutzt ihn NICHT automatisch (dort nur COMPLETE/COMPLETE_SINGLE_SOURCE).
DAY_STATUSES = ("COMPLETE_VERIFIED", "COMPLETE_SINGLE_SOURCE", "COMPLETE_THIN_MARKET", "PARTIAL", "SUSPECT", "CORRUPT", "MISSING",
                "HOLIDAY", "FORWARD_RESERVED", "CONTRACT_UNCERTAIN")
DONE_STATUSES = ("COMPLETE_VERIFIED", "COMPLETE_SINGLE_SOURCE", "COMPLETE_THIN_MARKET", "HOLIDAY")


class SourceDataError(ValueError):
    """Inhalt der Quelldatei eines Tages verletzt eine Pruefregel (z. B. Menge <= 0). Tagesbezogen, nicht systematisch:
    die Rohdatei bleibt unveraendert im Staging, es wird nichts bereinigt oder ergaenzt."""
ROLL_JUMP_TICKS = 400          # Sprung >= 100 Punkte zwischen zwei Trades im Endloskontrakt -> Rollverdacht


def now_iso() -> str:
    return datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def sha256_bytes(b: bytes) -> str:
    return hashlib.sha256(b).hexdigest()


# --------------------------------------------------------------------------------------------------- Rohdaten

def parse_raw(raw: bytes, tick_size: float) -> tuple[dict, dict]:
    """Probe-ndjson -> Spalten (numpy). Fail-closed bei unbekannten Feldern, Preisen neben dem Raster oder Zeiten ohne
    100-ns-Raster. Rueckgabe (Spalten, Seiten-Namen je Code)."""
    lines = raw.count(b"\n")
    if raw and not raw.endswith(b"\n"):
        raise ValueError("Rohdatei endet nicht mit Zeilenende (unvollstaendig geschrieben?)")
    if not raw:
        return {k: np.zeros(0, np.int64) for k in ("ts", "price_ticks", "volume")} | \
               {k: np.zeros(0, np.int8) for k in ("side", "side_tick", "side_cum")}, {}
    t = pj.read_json(io.BytesIO(raw), parse_options=pj.ParseOptions(explicit_schema=RAW_SCHEMA, unexpected_field_behavior="error"))
    if t.num_rows != lines:
        raise ValueError(f"Zeilen {lines} != gelesene Trades {t.num_rows}")
    for k in ("t", "p", "v"):
        if t[k].null_count:
            raise SourceDataError(f"Feld '{k}' fehlt in {t[k].null_count} Zeilen")
    ts = pc.cast(t["t"], pa.timestamp("ns", tz="UTC")).cast(pa.int64()).to_numpy()
    p = t["p"].to_numpy()
    pt = np.rint(p / tick_size).astype(np.int64)
    if not np.array_equal(pt * tick_size, p):
        raise SourceDataError("Preis nicht auf dem Tick-Raster")
    v = t["v"].to_numpy().astype(np.int64)
    if (v <= 0).any() or (v > np.iinfo(np.int32).max).any():
        raise SourceDataError("Menge <= 0 oder zu gross")
    names: dict[int, set] = {}
    cols = {"ts": ts, "price_ticks": pt, "volume": v}
    for k, dst in (("d", "side"), ("td", "side_tick"), ("cd", "side_cum")):
        vals = t[k].to_pylist()
        codes = np.empty(len(vals), np.int8)
        for i, x in enumerate(vals):
            c = SIDE_CODE.get(x, 0)
            codes[i] = c
            if c == 0:
                names.setdefault(dst, set()).add(x)
        cols[dst] = codes
    unknown = {k: sorted(s, key=lambda x: (x is None, str(x))) for k, s in names.items()}   # None = null/fehlend
    return cols, unknown


def line_end(raw: bytes) -> str | None:
    """Zeilenende der Rohdatei: '\\r\\n' (Windows-Probe) oder '\\n'; gemischt -> None."""
    n, crlf = raw.count(b"\n"), raw.count(b"\r\n")
    return "\r\n" if n and crlf == n else ("\n" if crlf == 0 else None)


def render_raw(cols: dict, tick_size: float, unknown: dict, eol: str | None = "\n") -> bytes | None:
    """Rohzeilen aus den Spalten neu erzeugen (Format FobApiProbe 1.2.0). None, wenn nicht eindeutig moeglich
    (z. B. mehrere Schreibweisen fuer 'unbekannt'). Gleiche SHA-256 wie die Rohdatei = nachweislich nichts verloren."""
    names = {}
    for k in ("side", "side_tick", "side_cum"):
        u = unknown.get(k, [])
        # mehrere Schreibweisen fuer 'unbekannt' oder JSON null/fehlendes Feld -> Byte-Rekonstruktion nicht eindeutig
        if len(u) > 1 or (u and not isinstance(u[0], str)):
            return None
        names[k] = {1: "Buy", -1: "Sell", 0: (u[0] if u else "?")}
    if eol is None or (cols["ts"] % 100).any():
        return None
    iso = np.datetime_as_string(cols["ts"].astype("datetime64[ns]"), unit="ns")
    decimals = 2 if tick_size >= 0.01 else 6
    px = (cols["price_ticks"] * tick_size)
    out = io.StringIO()
    s, st, sc = names["side"], names["side_tick"], names["side_cum"]
    for a, p, v, d, td, cd in zip(iso, px.tolist(), cols["volume"].tolist(), cols["side"].tolist(),
                                  cols["side_tick"].tolist(), cols["side_cum"].tolist()):
        out.write(f'{{"t":"{a[:-2]}Z","p":{p:.{decimals}f},"v":{v},"d":"{s[d]}","td":"{st[td]}","cd":"{sc[cd]}"}}{eol}')
    return out.getvalue().encode("utf-8")


def canonical_sha(cols: dict) -> str:
    n = len(cols["ts"])
    rec = np.empty(n, dtype=[("ts", "<i8"), ("p", "<i8"), ("v", "<i8"), ("s", "i1"), ("st", "i1"), ("sc", "i1")])
    rec["ts"], rec["p"], rec["v"] = cols["ts"], cols["price_ticks"], cols["volume"]
    rec["s"], rec["st"], rec["sc"] = cols["side"], cols["side_tick"], cols["side_cum"]
    return hashlib.sha256(rec.tobytes()).hexdigest()


def fingerprint(cols: dict) -> dict:
    n = len(cols["ts"])
    d = int((cols["volume"] * cols["side"]).sum()) if n else 0
    return {"trades": n, "volume": int(cols["volume"].sum()) if n else 0, "delta": d,
            "first": [int(cols["ts"][0]), int(cols["price_ticks"][0])] if n else None,
            "last": [int(cols["ts"][-1]), int(cols["price_ticks"][-1])] if n else None}


# --------------------------------------------------------------------------------------------------- Parquet

def to_table(cols: dict, meta: dict) -> pa.Table:
    n = len(cols["ts"])
    tbl = pa.table({
        "timestamp_utc": pa.array(cols["ts"], pa.int64()).cast(pa.timestamp("ns", tz="UTC")),
        "price_ticks": pa.array(cols["price_ticks"].astype(np.int32), pa.int32()),
        "volume": pa.array(cols["volume"].astype(np.int32), pa.int32()),
        "side": pa.array(cols["side"], pa.int8()),
        "side_tick": pa.array(cols["side_tick"], pa.int8()),
        "side_cum": pa.array(cols["side_cum"], pa.int8()),
        "bid_ticks": pa.nulls(n, pa.int32()),
        "ask_ticks": pa.nulls(n, pa.int32()),
    }, schema=SCHEMA)
    return tbl.replace_schema_metadata({b"fob": json.dumps(meta, sort_keys=True).encode()})


def write_parquet(tbl: pa.Table, path: str) -> None:
    pq.write_table(tbl, path, compression="zstd", compression_level=ZSTD_LEVEL, row_group_size=ROW_GROUP,
                   write_statistics=True, use_dictionary=[c for c in tbl.column_names if c not in ENCODING],
                   column_encoding=ENCODING)
    with open(path, "rb+") as f:          # auf die Platte, bevor geprueft und veroeffentlicht wird
        os.fsync(f.fileno())


def read_cols(path: str) -> dict:
    t = pq.read_table(path)
    return {"ts": t["timestamp_utc"].cast(pa.int64()).to_numpy(),
            "price_ticks": t["price_ticks"].to_numpy().astype(np.int64),
            "volume": t["volume"].to_numpy().astype(np.int64),
            "side": t["side"].to_numpy(), "side_tick": t["side_tick"].to_numpy(), "side_cum": t["side_cum"].to_numpy()}


def compare_cols(a: dict, b: dict) -> list[str]:
    """Je Trade: Reihenfolge, Zeit, Preis, Menge, alle Seitenfelder. Leere Liste = gleich."""
    diff = []
    if len(a["ts"]) != len(b["ts"]):
        return [f"Anzahl {len(a['ts'])} != {len(b['ts'])}"]
    for k in ("ts", "price_ticks", "volume", "side", "side_tick", "side_cum"):
        if not np.array_equal(a[k], b[k]):
            i = int(np.argmax(a[k] != b[k]))
            diff.append(f"{k} weicht ab ab Zeile {i}")
    return diff


def read_day(path: str) -> pa.Table:
    """Lesehilfe fuer Auswertungen: fob-tickdb-2 mit 'price' (float) und 'aggressor_side' ('Buy'/'Sell'/None) wie in v1."""
    t = pq.read_table(path)
    meta = json.loads((t.schema.metadata or {}).get(b"fob", b"{}"))
    tick = float(meta.get("tickSize", 0.25))
    side = t["side"].to_numpy()
    agg = np.where(side == 1, "Buy", np.where(side == -1, "Sell", None)).tolist()
    return t.append_column("price", pc.multiply(t["price_ticks"].cast(pa.float64()), tick)) \
            .append_column("aggressor_side", pa.array(agg, pa.string()))


# --------------------------------------------------------------------------------------------------- Qualitaet

def assess(cols: dict, day: date, tick_size: float, continuous: bool, evidence: dict) -> dict:
    """Bestehende Pruefungen aus tickdb (Luecken, Abdeckung, NY-Kernzeit, generierte Ticks, Minutenbalken) plus
    Rollsprung im Endloskontrakt. Ergebnis im GENESIS-Statusvokabular."""
    sess = globex.session(day)
    ts = cols["ts"].tolist()
    side = ["Buy" if s == 1 else ("Sell" if s == -1 else None) for s in cols["side"].tolist()]
    q_in = {"ts": ts, "price": (cols["price_ticks"] * tick_size).tolist(), "vol": cols["volume"].tolist(),
            "side": side, "seq": list(range(1, len(ts) + 1))}
    a = tickdb.analyze(ts, sess)
    qa = tickdb.quality(q_in, sess, day)
    # Luecken in bekannten Boersenausfaellen sind keine Datenluecken (fuer die Statusentscheidung herausgenommen, im
    # Manifest weiter gelistet und als 'knownOutages' markiert)
    wins = globex.KNOWN_OUTAGES.get(day, []) + globex.scheduled_halts(day)

    def excused(g):
        return next((w[2] for w in wins if w[0] <= g["fromUtc"][:19] + "Z" and g["toUtc"][:19] + "Z" <= w[1]), None)
    a_dec, qa_dec, outages = a, qa, []
    if wins:
        big = [g for g in a["gapsOver120s"] if excused(g)]
        outages = [dict(g, outage=excused(g)) for g in big]
        rest = [g["seconds"] for g in a["gapsOver120s"] if not excused(g)]
        if big and a["maxGapSeconds"] == max(g["seconds"] for g in big):
            a_dec = dict(a, maxGapSeconds=max(rest) if rest else min(a["maxGapSeconds"], tickdb.GAP_FLAG_SECONDS))
        rg = [g for g in qa.get("rthGaps", []) if not excused(g)]
        qa_dec = dict(qa, rthGaps=rg, rthGapCount=qa.get("rthGapCount", 0) - (len(qa.get("rthGaps", [])) - len(rg)))
    old, why = tickdb.decide_status(len(ts), a_dec, evidence, qa_dec)
    if outages:
        why = why + [f"Hinweis (kein Datenfehler): {len(outages)} Luecke(n) im bekannten Boersenausfall: {outages[0]['outage']}"] \
            if old != "COMPLETE" else why
        qa = dict(qa, knownOutages=outages)
    jumps = []
    if len(ts) > 1:
        dp = np.abs(np.diff(cols["price_ticks"]))
        for i in np.nonzero(dp >= ROLL_JUMP_TICKS)[0][:20].tolist():
            jumps.append({"utc": tickdb._iso_ns(ts[i + 1]), "ticks": int(dp[i])})
    status = {"COMPLETE": "COMPLETE_SINGLE_SOURCE", "PARTIAL": "PARTIAL", "MISSING": "MISSING",
              "UNVERIFIED": "SUSPECT"}.get(old, "SUSPECT")
    thin = None
    if (old == "PARTIAL" and evidence.get("apiStable") is True and qa_dec.get("rthGaps")
            and all("New-York-Kernzeit" in w for w in why)):
        thin = natural_silence(cols["ts"], qa_dec["rthGaps"])
        if thin is not None:
            status = "COMPLETE_THIN_MARKET"
            why = why + [f"Hinweis: alle {len(thin)} Kernzeit-Luecke(n) passen zur Handelsrate der 30 min davor (erwartet "
                         f"<= {THIN_EXPECTED_MAX:g} Trades), Tag zweimal identisch geladen -> duenner Markt, kein Datenverlust belegt"]
    capped = source_cap_hours(cols["ts"])
    if capped and status in ("COMPLETE_SINGLE_SOURCE", "COMPLETE_THIN_MARKET", "SUSPECT"):
        status = "PARTIAL"
    if capped:
        why = why + [f"{len(capped)} Stunde(n) mit exakt k*{SOURCE_CAP} Trades und fruehem Ende (Quellkappung, Befund 2020-12-24)"]
    # ATAS rollt den Endloskontrakt an Sitzungsgrenzen (Befund Z5->H6). Ein Sprung INNERHALB eines Tages ist nur im
    # Rollfenster (CME-Rolltermin -1 .. +5 Handelstage) ein Kontraktverdacht; sonst ein Marktereignis (Daten, Eroeffnung,
    # Velocity-Logic-Pausen) und bleibt als 'priceJumps' im Manifest stehen. Unbekanntes Rollfenster -> vorsichtig.
    if jumps and continuous and evidence.get("rollWindow") is not False:
        if jumps_reviewed(jumps, evidence):
            why = why + [f"Hinweis: {len(jumps)} Preissprung/-spruenge im Rollfenster einzeln geprueft -> Marktereignis, "
                         f"kein Kontraktwechsel ({evidence['jumpReview'].get('reviewer', '?')})"]
        else:
            status = "CONTRACT_UNCERTAIN"
            why = why + [f"{len(jumps)} Preissprung/-spruenge >= {ROLL_JUMP_TICKS} Ticks im Rollfenster (Endloskontrakt unadjustiert)"]
    return {"status": status, "statusReasons": why, "legacyStatus": old, "priceJumps": jumps, "sourceCapHours": capped,
            "thinMarket": thin, **a, **qa}


SOURCE_CAP = 10_000
SOURCE_CAP_EARLY_S = 300
THIN_LOOKBACK_S = 1800         # Handelsrate aus den 30 min vor der Luecke
THIN_EXPECTED_MAX = 3.0        # erwartete Trades in der Luecke <= 3  <=>  P(Luecke ohne Trade bei dieser Rate) >= ~5 %


def jumps_reviewed(jumps: list[dict], evidence: dict) -> bool:
    """Alle gefundenen Spruenge (Zeit + Groesse exakt) sind in evidence.jumpReview als Marktereignis belegt.
    Ein neuer/anderer Sprung -> False (Tag bleibt CONTRACT_UNCERTAIN)."""
    r = evidence.get("jumpReview")
    if not isinstance(r, dict) or not isinstance(r.get("jumps"), list):
        return False
    ok = {(j.get("utc"), j.get("ticks")) for j in r["jumps"] if j.get("verdict") == "MARKET_EVENT" and j.get("why")}
    return bool(jumps) and all((j["utc"], j["ticks"]) in ok for j in jumps)


def natural_silence(ts_ns, gaps: list[dict]) -> list[dict] | None:
    """Jede NY-Kernzeit-Luecke gegen die eigene Handelsrate der 30 min davor pruefen. Liefert die Belege je Luecke oder None,
    sobald eine Luecke bei dieser Rate unwahrscheinlich ist (dann bleibt der Tag PARTIAL)."""
    t = np.asarray(ts_ns, dtype=np.int64)
    out = []
    for g in gaps:
        a = int(np.datetime64(g["fromUtc"].rstrip("Z"), "ns").astype(np.int64))
        n = int(np.searchsorted(t, a, "left") - np.searchsorted(t, a - THIN_LOOKBACK_S * 10 ** 9, "left"))
        exp = n / THIN_LOOKBACK_S * float(g["seconds"])
        if exp > THIN_EXPECTED_MAX:
            return None
        out.append({"fromUtc": g["fromUtc"], "seconds": g["seconds"], "tradesPrev30min": n, "expectedTradesInGap": round(exp, 3)})
    return out


def source_cap_hours(ts) -> list[dict]:
    """Stunden (UTC) mit exakt k*10.000 Trades, deren letzter Trade > 5 min vor Stundenende liegt: Kappung in der Quelle
    (Befund 2020-12-24: jede belebte Stunde exakt 10.000, auch mit 1-/5-/15-/30-Minuten-Abfragen nicht mehr Trades)."""
    t = np.asarray(ts).astype("datetime64[ns]").astype("int64")
    if len(t) == 0:
        return []
    H = 3600 * 10 ** 9
    hrs = t // H
    hu, idx, hc = np.unique(hrs, return_index=True, return_counts=True)
    out = []
    for h, i, c in zip(hu.tolist(), idx.tolist(), hc.tolist()):
        if c >= SOURCE_CAP and c % SOURCE_CAP == 0:
            last = int(t[i + c - 1])
            if (h + 1) * H - last > SOURCE_CAP_EARLY_S * 10 ** 9:
                out.append({"hourUtc": tickdb._iso_ns(h * H), "trades": int(c), "lastTradeUtc": tickdb._iso_ns(last)})
    return out


DROPOUT_SHARE = 0.02           # NY-Kernzeit-Minute mit < 2 % des Median-Minutenvolumens -> Volumenaussetzer


def _q(result: str, detail) -> dict:
    return {"result": result, "detail": detail}


def qchecks(cols: dict, day: date, q: dict, evidence: dict, verification: dict, file_ok: bool) -> dict:
    """GENESIS Q1-Q15 je Tag (PASS / WARN / FAIL / NOT_AVAILABLE) und die vier Vollstaendigkeitsebenen.
    Doppelte Zeilen werden nur gezaehlt, nie entfernt (zwei gleiche Trades koennen echt sein)."""
    from datetime import time as dtime
    sess = globex.session(day)
    n = len(cols["ts"])
    rth_a = int(globex.to_utc(day, dtime(9, 30)).timestamp()) // 60
    rth_b = int(globex.to_utc(day, dtime(16, 0)).timestamp()) // 60
    if sess.kind == "EARLY":
        rth_b = min(rth_b, int(sess.end_utc.timestamp()) // 60)
    mins = {r[0]: r[5] for r in q["minuteBars"]["rows"]}
    rth_vols = [mins.get(m, 0) for m in range(rth_a, rth_b)]
    med = float(np.median(rth_vols)) if rth_vols else 0.0
    drops = [tickdb._iso_ns(m * 60_000_000_000)[:16] + "Z" for m, v in zip(range(rth_a, rth_b), rth_vols) if v < DROPOUT_SHARE * med]
    out = {
        "Q1_file_integrity": _q("PASS" if file_ok else "FAIL", "Parquet neu gelesen, Datei-SHA-256 und kanonische SHA-256 gleich"),
        "Q2_instrument_contract": _q("PASS" if evidence.get("contractVerified") else "FAIL",
                                     {"sourceInstrument": evidence.get("sourceInstrument"), "contractKind": evidence.get("contractKind"),
                                      "frontHint": evidence.get("frontHint")}),
        "Q3_time_range": _q("PASS" if evidence.get("requestCoversSession") else "FAIL",
                            {"session": [globex.iso(sess.start_utc), globex.iso(sess.end_utc)],
                             "requested": [evidence.get("requestedFromUtc"), evidence.get("requestedToUtc")],
                             "first": q.get("firstTradeUtc"), "last": q.get("lastTradeUtc")}),
        "Q4_order": _q("PASS" if not q["timeOrderViolations"] else "FAIL", {"timeReversals": q["timeOrderViolations"]}),
        "Q5_duplicates": _q("PASS", {"identicalNeighbourRows": q["identicalNeighbourRows"],
                                     "note": "gezaehlt, nicht entfernt - Reihenfolge der Quelle bleibt erhalten"}),
        "Q6_volume": _q("PASS" if n and int(cols["volume"].min()) > 0 else ("FAIL" if n else "NOT_AVAILABLE"),
                        {"sum": int(cols["volume"].sum()) if n else 0, "max": int(cols["volume"].max()) if n else 0}),
        "Q7_aggressor": _q("PASS" if not q["tradesWithoutAggressor"] else "WARN",
                           {"withoutSide": q["tradesWithoutAggressor"],
                            "sideEqualsTickSide": bool(np.array_equal(cols["side"], cols["side_tick"])),
                            "tickSideEqualsCumSideShare": round(float(np.mean(cols["side_tick"] == cols["side_cum"])), 6) if n else None}),
        "Q8_session_coverage": _q("PASS" if all(v is None or v >= 99.0 for v in q["sessionCoveragePct"].values()) else "WARN",
                                  q["sessionCoveragePct"]),
        "Q9_gaps": _q("PASS" if not q.get("rthGapCount") and q["maxGapSeconds"] <= tickdb.PARTIAL_GAP_SECONDS else "WARN",
                      {"rthGaps": q.get("rthGaps"), "maxGapSeconds": q["maxGapSeconds"], "gapsOver120s": q.get("gapsOver120sCount"),
                       "knownOutages": q.get("knownOutages")}),
        "Q10_volume_dropouts": _q("PASS" if not drops else "WARN", {"rthMedianMinuteVolume": med, "minutesBelow2pct": drops[:30],
                                                                   "count": len(drops)}),
        "Q11_independent_source": _q("NOT_AVAILABLE", "keine zweite unabhaengige Quelle fuer diesen Tag verglichen"),
        "Q12_lossless": _q("PASS" if verification.get("perTradeEqual") and verification.get("rawRoundTripIdentical") else
                           ("WARN" if verification.get("perTradeEqual") else "FAIL"),
                           {"perTradeEqual": verification.get("perTradeEqual"),
                            "rawRoundTripIdentical": verification.get("rawRoundTripIdentical")}),
        "Q13_calendar": _q("WARN" if "ausserhalb" in (sess.note or "") else "PASS", {"kind": sess.kind, "note": sess.note}),
        "Q14_roll": _q("FAIL" if q.get("priceJumps") and evidence.get("rollWindow") is not False
                       and not jumps_reviewed(q["priceJumps"], evidence) else
                       ("WARN" if evidence.get("rollDay") or evidence.get("rollWindow") else "PASS"),
                       {"intradayJumps": q.get("priceJumps"), "rollDayByCalendar": evidence.get("rollDay"),
                        "rollWindow": evidence.get("rollWindow"), "jumpReview": evidence.get("jumpReview"),
                        "note": "Endloskontrakt unadjustiert; Rollzeitpunkt von ATAS (volumenbasiert) nicht belegt"
                                if evidence.get("contractKind") == "continuous" else None}),
        "Q15_provenance": _q("PASS" if verification.get("rawSha256") else "FAIL",
                             {"rawSha256": verification.get("rawSha256"), "probeReport": evidence.get("probeReport"),
                              "request": evidence.get("request")}),
    }
    out["completeness"] = {
        "vsApiAnswer": verification.get("perTradeEqual") is True,
        "temporal": out["Q9_gaps"]["result"] == "PASS" and out["Q8_session_coverage"]["result"] == "PASS",
        "independentSource": False,
        "vsExchange": "NICHT BELEGBAR (eine ATAS-Quelle allein beweist keine vollstaendige Boersenhistorie)",
    }
    return out


# --------------------------------------------------------------------------------------------------- Staging + Import

class Job:
    """Zustand eines Imports, persistent in <staging>/<job>/job.json (atomar geschrieben)."""

    def __init__(self, staging_root: str, job_id: str):
        self.dir = os.path.join(staging_root, job_id)
        self.path = os.path.join(self.dir, "job.json")
        self.id = job_id
        self.data = json.load(open(self.path, encoding="utf-8")) if os.path.exists(self.path) else \
            {"job": job_id, "state": None, "history": []}

    def set(self, state: str, **kw) -> None:
        assert state in STATES, state
        self.data["state"] = state
        self.data["history"].append({"state": state, "utc": now_iso()} | ({"note": kw.pop("note")} if "note" in kw else {}))
        self.data.update(kw)
        self.save()

    def save(self) -> None:
        os.makedirs(self.dir, exist_ok=True)
        tmp = self.path + ".tmp"
        with open(tmp, "w", encoding="utf-8") as f:
            json.dump(self.data, f, indent=1)
        os.replace(tmp, self.path)


def _inside(path: str, root: str) -> bool:
    p, r = os.path.realpath(path), os.path.realpath(root)
    return os.path.commonpath([p, r]) == r and p != r


def stage_raw(api_dir: str, staging_root: str, job_id: str, tick_file_name: str, request_utc: str) -> tuple[Job, str]:
    """Rohdatei dieses Auftrags in den eigenen Staging-Ordner holen (Umbenennen auf demselben Laufwerk).
    Gehoert nur dann zum Auftrag, wenn sie im Ergebnis DIESES Auftrags steht und nach dem Auftrag entstanden ist.
    Ein noch offener Schreiber verhindert unter Windows das Umbenennen -> Fehler, nichts wird veraendert."""
    if os.path.basename(tick_file_name) != tick_file_name or not tick_file_name.startswith("ticks_") \
            or not tick_file_name.endswith(".ndjson"):
        raise ValueError(f"unerwarteter Tickdateiname '{tick_file_name}'")
    src = os.path.join(api_dir, tick_file_name)
    job = Job(staging_root, job_id)
    dst = os.path.join(job.dir, tick_file_name)
    if os.path.exists(dst):                 # Wiederaufnahme nach Absturz: schon geholt
        return job, dst
    st = os.stat(src)
    req = datetime.strptime(request_utc, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc).timestamp()
    if st.st_mtime < req - 5:
        raise ValueError("Tickdatei ist aelter als der Auftrag -> gehoert nicht zu diesem Auftrag (nicht angefasst)")
    os.makedirs(job.dir, exist_ok=True)
    os.rename(src, dst)                     # PermissionError, solange die Probe die Datei offen hat
    job.set("RAW_COMPLETE", rawFile=tick_file_name, rawBytes=st.st_size, rawFrom=os.path.abspath(src))
    return job, dst


def import_staged(job: Job, raw_path: str, primary_root: str, backup_root: str | None, day: date, contract: str,
                  instrument: str, tick_size: float, source: dict, evidence: dict, audit_dir: str | None = None,
                  audit_days: tuple[str, ...] = (), replace: bool = False) -> dict:
    """Gestufter Import einer gestagten Rohdatei. Rueckgabe: Manifest. Wirft bei jeder fehlgeschlagenen Pruefung;
    die Rohdatei bleibt dann im Staging (job.json nennt den Zustand)."""
    if not _inside(raw_path, os.path.dirname(job.dir)):
        raise ValueError("Rohdatei liegt nicht im Staging-Ordner dieses Downloaders")
    continuous = tickdb.is_continuous_label(contract)
    sess = globex.session(day)
    if not sess.is_trading:
        raise ValueError(f"{day} ist kein Handelstag")
    # PARSING ---------------------------------------------------------------------------------------------------
    job.set("PARSING")
    with open(raw_path, "rb") as f:
        raw = f.read()
    raw_sha = sha256_bytes(raw)
    cols, unknown = parse_raw(raw, tick_size)
    s_ns = int(sess.start_utc.timestamp()) * 1_000_000_000
    e_ns = int(sess.end_utc.timestamp()) * 1_000_000_000
    outside = int(((cols["ts"] < s_ns) | (cols["ts"] >= e_ns)).sum())
    if outside:
        raise SourceDataError(f"{outside} Trades ausserhalb der Sitzung {globex.iso(sess.start_utc)}..{globex.iso(sess.end_utc)}")
    rendered = render_raw(cols, tick_size, unknown, line_end(raw))
    raw_roundtrip = rendered is not None and sha256_bytes(rendered) == raw_sha
    del rendered
    canon = canonical_sha(cols)
    fp = fingerprint(cols)
    # COMPRESSING -----------------------------------------------------------------------------------------------
    job.set("COMPRESSING")
    pq_path, man_path = tickdb.day_paths(primary_root, instrument, contract, day)
    os.makedirs(os.path.dirname(pq_path), exist_ok=True)
    if os.path.exists(pq_path) and not replace:
        raise FileExistsError(f"Tagesdatei existiert bereits: {pq_path} (replace=True sichert die alte Datei)")
    meta = {"schema": SCHEMA_VERSION, "instrument": instrument, "contract": contract, "tradingDay": day.isoformat(),
            "tickSize": tick_size, "sideCodes": {"1": "Buy", "-1": "Sell", "0": unknown or "None"},
            "canonical": CANON, "contentSha256": canon, "source": source}
    tbl = to_table(cols, meta)
    tmp = f"{pq_path}.tmp-{job.id}"
    write_parquet(tbl, tmp)
    # VERIFYING -------------------------------------------------------------------------------------------------
    job.set("VERIFYING")
    back = read_cols(tmp)
    diff = compare_cols(cols, back)
    if diff or canonical_sha(back) != canon or fingerprint(back) != fp:
        os.remove(tmp)
        raise RuntimeError(f"Pruefung nach dem Schreiben fehlgeschlagen: {diff or 'Pruefsumme/Kennzahlen'}")
    file_sha = tickdb.sha256_file(tmp)
    qa = assess(cols, day, tick_size, continuous, evidence)
    # BACKUP_VERIFYING ------------------------------------------------------------------------------------------
    job.set("BACKUP_VERIFYING")
    bk_pq = bk_tmp = None
    if backup_root:
        bk_pq, _ = tickdb.day_paths(backup_root, instrument, contract, day)
        os.makedirs(os.path.dirname(bk_pq), exist_ok=True)
        bk_tmp = f"{bk_pq}.tmp-{job.id}"
        shutil.copyfile(tmp, bk_tmp)
        with open(bk_tmp, "rb+") as f:
            os.fsync(f.fileno())
        if tickdb.sha256_file(bk_tmp) != file_sha or compare_cols(cols, read_cols(bk_tmp)):
            os.remove(bk_tmp)
            raise RuntimeError("Backup-Kopie weicht ab")
    # Veroeffentlichen (atomar; vorhandene Datei wird nie geloescht, sondern umbenannt) ------------------------------
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    manifest = {
        "schema": SCHEMA_VERSION, "instrument": instrument, "contract": contract, "tradingDay": day.isoformat(),
        "contractKind": "continuous" if continuous else "month", "session": sess.as_dict(),
        **{k: qa[k] for k in ("status", "statusReasons")}, "legacyStatus": qa["legacyStatus"],
        "trades": fp["trades"], "volume": fp["volume"],
        "buyVolume": int(cols["volume"][cols["side"] == 1].sum()), "sellVolume": int(cols["volume"][cols["side"] == -1].sum()),
        "unknownVolume": int(cols["volume"][cols["side"] == 0].sum()), "delta": fp["delta"],
        "ohlc": None if not fp["trades"] else {"open": float(cols["price_ticks"][0] * tick_size),
                                               "high": float(cols["price_ticks"].max() * tick_size),
                                               "low": float(cols["price_ticks"].min() * tick_size),
                                               "close": float(cols["price_ticks"][-1] * tick_size)},
        **{k: v for k, v in qa.items() if k not in ("status", "statusReasons", "legacyStatus")},
        "qualityFlags": (["continuous_contract"] if continuous else []) +
                        (["generated_ticks_suspected"] if qa["generatedTicks"]["suspected"] else []),
        "source": dict(source, replayMode=None, replaySpeed=None, tickSize=tick_size, job=job.id),
        "evidence": evidence,
        "verification": {"perTradeEqual": True, "canonical": CANON, "rawSha256": raw_sha, "rawBytes": len(raw),
                         "rawRoundTripIdentical": raw_roundtrip, "unknownSideNames": unknown,
                         "backup": bool(backup_root), "fingerprint": fp},
        "file": {"path": os.path.relpath(pq_path, primary_root).replace("\\", "/"), "bytes": os.path.getsize(tmp),
                 "sha256": file_sha, "contentSha256": canon, "compression": f"zstd-{ZSTD_LEVEL}+delta"},
        "createdUtc": now_iso(),
    }
    manifest["qualityChecks"] = qchecks(cols, day, qa, evidence | {"request": source.get("request")},
                                        manifest["verification"] | {"perTradeEqual": True}, file_ok=True)
    targets = [(primary_root, tmp, pq_path, man_path)]
    if backup_root:
        targets.append((backup_root, bk_tmp, bk_pq, bk_pq.replace(".parquet", ".manifest.json")))
    for root, t_tmp, t_pq, t_man in targets:
        if os.path.exists(t_pq):
            shutil.move(t_pq, f"{t_pq}.replaced-{stamp}")
            if os.path.exists(t_man):
                shutil.move(t_man, f"{t_man[:-len('.manifest.json')]}.manifest.json.replaced-{stamp}")
        os.replace(t_tmp, t_pq)
        with open(t_man + ".tmp", "w", encoding="utf-8") as f:
            json.dump(manifest, f, indent=1)
        os.replace(t_man + ".tmp", t_man)
        cat = build_catalog(root)
        if not any(d["tradingDay"] == day.isoformat() and d["contract"] == contract for d in cat["days"]):
            raise RuntimeError(f"Katalog in {root} enthaelt den Tag nicht")
    job.set("COMPLETE", status=manifest["status"], trades=fp["trades"], contentSha256=canon, rawSha256=raw_sha,
            rawRoundTripIdentical=raw_roundtrip, primary=pq_path, backup=bk_pq)
    retire_raw(job, raw_path, raw_sha, ok=raw_roundtrip and bool(backup_root) and verify_published(targets, canon),
               audit_dir=audit_dir, keep_sample=day.isoformat() in audit_days)
    return manifest


def verify_published(targets, canon: str) -> bool:
    for _, _, t_pq, t_man in targets:
        m = json.load(open(t_man, encoding="utf-8"))
        if m["file"]["sha256"] != tickdb.sha256_file(t_pq) or canonical_sha(read_cols(t_pq)) != canon:
            return False
    return True


def retire_raw(job: Job, raw_path: str, raw_sha: str, ok: bool, audit_dir: str | None, keep_sample: bool) -> None:
    """Letzter Schritt. Loescht ausschliesslich die gestagte Rohdatei DIESES Auftrags."""
    if not ok:
        job.data["rawKeptBecause"] = "nicht alle Pruefungen bestanden (Rekonstruktion/Backup/Veroeffentlichung)"
        job.save(); return
    if os.path.basename(raw_path) != job.data.get("rawFile") or not _inside(raw_path, job.dir):
        job.data["rawKeptBecause"] = "Datei gehoert nicht zu diesem Auftrag"; job.save(); return
    note = "geloescht"
    if keep_sample and audit_dir:
        os.makedirs(audit_dir, exist_ok=True)
        dst = os.path.join(audit_dir, os.path.basename(raw_path) + ".zst")
        with open(raw_path, "rb") as f:
            data = f.read()
        z = pa.Codec("zstd", 9).compress(data)
        with open(dst + ".tmp", "wb") as f:
            f.write(z.to_pybytes()); f.flush(); os.fsync(f.fileno())
        with open(dst + ".tmp", "rb") as f:
            back = pa.Codec("zstd").decompress(f.read(), decompressed_size=len(data)).to_pybytes()
        if sha256_bytes(back) != raw_sha:
            os.remove(dst + ".tmp")
            job.data["rawKeptBecause"] = "Audit-Kopie nicht gleich"; job.save(); return
        os.replace(dst + ".tmp", dst)
        with open(dst + ".json", "w", encoding="utf-8") as f:
            json.dump({"raw": os.path.basename(raw_path), "rawSha256": raw_sha, "rawBytes": len(data), "codec": "zstd-9",
                       "job": job.id}, f, indent=1)
        note = f"Audit-Stichprobe gesichert ({os.path.basename(dst)}), Rohdatei geloescht"
    os.remove(raw_path)
    job.set("RAW_RETIRED", note=note)


# --------------------------------------------------------------------------------------------------- Katalog

def build_catalog(root: str) -> dict:
    days = []
    for dp, _, files in os.walk(root):
        if os.path.basename(dp).startswith("_"):
            continue
        for fn in files:
            if fn.endswith(".manifest.json"):
                try:
                    m = json.load(open(os.path.join(dp, fn), encoding="utf-8"))
                except Exception:  # noqa: BLE001
                    continue
                days.append({k: m.get(k) for k in ("tradingDay", "instrument", "contract", "status", "statusReasons", "trades",
                                                    "volume", "delta", "firstTradeUtc", "lastTradeUtc", "maxGapSeconds")}
                            | {"bytes": m["file"]["bytes"], "dataSource": m["source"].get("dataSource"),
                               "replaySpeed": m["source"].get("replaySpeed"), "path": m["file"]["path"],
                               "schema": m.get("schema")})
    days.sort(key=lambda x: (x["tradingDay"], x["contract"]))
    cat = {"schema": SCHEMA_VERSION, "updatedUtc": now_iso(), "days": days}
    os.makedirs(root, exist_ok=True)
    tmp = os.path.join(root, "catalog.json.tmp")
    with open(tmp, "w", encoding="utf-8") as f:
        json.dump(cat, f, indent=1)
    os.replace(tmp, os.path.join(root, "catalog.json"))
    return cat


def verify_day(root: str, man_path: str) -> dict:
    m = json.load(open(man_path, encoding="utf-8"))
    p = os.path.join(root, m["file"]["path"])
    res = {"day": m["tradingDay"], "contract": m["contract"], "ok": False}
    try:
        if tickdb.sha256_file(p) != m["file"]["sha256"]:
            res["why"] = "Datei-Pruefsumme weicht ab"; return res
        if canonical_sha(read_cols(p)) != m["file"]["contentSha256"]:
            res["why"] = "Inhalt weicht vom Manifest ab"; return res
        res["ok"] = True
    except Exception as e:  # noqa: BLE001
        res["why"] = f"nicht lesbar: {e}"
    return res


def requalify(root: str, man_path: str, backup_root: str | None = None, evidence_extra: dict | None = None) -> dict:
    """Qualitaetsbewertung eines veroeffentlichten Tages aus der (verlustfreien) Parquet-Datei neu berechnen, z. B. nach
    neuen Pruefregeln. Die Tagesdatei bleibt unveraendert; nur das Manifest (Primaer + Backup) wird atomar ersetzt."""
    m = json.load(open(man_path, encoding="utf-8"))
    v = verify_day(root, man_path)
    if not v["ok"]:
        raise RuntimeError(f"{m['tradingDay']}: {v.get('why')}")
    p = os.path.join(root, m["file"]["path"])
    cols = read_cols(p)
    day = date.fromisoformat(m["tradingDay"])
    ev = dict(m["evidence"], **(evidence_extra or {}))
    tick = float(m["source"].get("tickSize", 0.25))
    qa = assess(cols, day, tick, m["contractKind"] == "continuous", ev)
    keep = {k: m[k] for k in ("schema", "instrument", "contract", "tradingDay", "contractKind", "session", "source",
                              "verification", "file", "createdUtc", "trades", "volume", "buyVolume", "sellVolume",
                              "unknownVolume", "delta", "ohlc", "qualityFlags")}
    new = keep | {"status": qa["status"], "statusReasons": qa["statusReasons"], "legacyStatus": qa["legacyStatus"]} | \
        {k: x for k, x in qa.items() if k not in ("status", "statusReasons", "legacyStatus")} | \
        {"evidence": ev, "requalifiedUtc": now_iso()}
    new["qualityChecks"] = qchecks(cols, day, qa, ev | {"request": m["source"].get("request")},
                                   m["verification"], file_ok=True)
    roots = [root] + ([backup_root] if backup_root else [])
    for r in roots:
        mp = os.path.join(r, os.path.relpath(man_path, root))
        if r != root and not verify_day(r, mp)["ok"]:
            raise RuntimeError(f"Backup {mp} nicht gleich")
        with open(mp + ".tmp", "w", encoding="utf-8") as f:
            json.dump(new, f, indent=1)
        os.replace(mp + ".tmp", mp)
        build_catalog(r)
    return new
