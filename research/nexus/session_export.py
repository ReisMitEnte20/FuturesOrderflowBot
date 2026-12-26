"""PROJECT NEXUS - Sitzungspakete fuer das Research Lab und das Blind Replay (nur Forschung, nur lesen, keine Orders).

Ein Handelstag D ist die CME-Globex-Sitzung D-1 18:00 ET .. D 17:00 ET (= eine fob-tickdb-2-Tagesdatei je Instrument).
Je Tag werden die MNQ- und ES-Tagesdateien gelesen - jede Datei einzeln ueber resource_guard.ResearchGuard und erst nach
research_register.check_use(Tag, Tag, "descriptive"). Blind-Sitzungen kommen nur aus dem DEV-Block des Registers
(research_split.json, 2021-01-01..2024-06-30); VAL/FINAL/CMP/FWD/Y2019/Y2020 werden fuer Blind verweigert.

Ausgabe (nie im Repo): <NEXUS>/sessions/<id>/
  meta.json      Kopf OHNE Datum und OHNE absolute Zeit (alle Zeiten relativ zum Sitzungsbeginn), Pruefsummen
  MNQ.json.gz    je Instrument (Preise in ganzen Ticks, Spalten delta-kodiert: x[0] absolut, x[i] = Wert[i] - Wert[i-1]):
  ES.json.gz       sec   1-Sekunden-Mikrobalken s (Trades mit Zeit in [s, s+1) s nach Sitzungsbeginn): o h l c v d n
                   cell  Footprint-Zellen je Mikrobalken (n Stueck, Preis aufsteigend): p (relativ zum Tief der Sekunde),
                         b (Verkaeufer-Aggressor = Bid), a (Kaeufer-Aggressor = Ask)
                   rx    4RxV-Kerzen (Period 4, Scale 1 und 4) aus rangexv.py: t0 (erster Trade, ms), t1 (Bruchtrade, ms;
                         letzte Kerze = Sitzungsende), o h l c v d dn dx (Min-/Max-Delta nach jedem Trade der Kerze)
                   rxl   laufende 4RxV-Kerze am Ende jeder Sekunde mit Trades: s k t0 o h l c v d dn dx
  context.json   Vortag (RTH-Hoch/-Tief/-Schluss, RTH-POC/VAH/VAL) und Tageskerzen der Vortage im selben Kontrakt
Zuordnung id -> Tag: Blind nur in <NEXUS>/blind/mapping.json (serverseitig, mit geheimem Salz), Lab in sessions/_lab.json.

Kausalitaet (Nachweis in test_session_export.py):
  * Mikrobalken s und seine Zellen enthalten genau die Trades mit Zeit in [s, s+1); sie sind ab Cursor s+1 bekannt.
  * 4RxV-Kerze k ist abgeschlossen, sobald ihr Bruchtrade (t1) vor dem Cursor liegt (R6/R10: der Bruchtrade eroeffnet k+1).
  * rxl-Zeile s = Zustand der offenen Kerze nach ALLEN Trades mit Sekunde <= s; sie ist identisch mit der letzten Kerze von
    rangexv.build_session ueber genau diese Trades (Praefix-Eigenschaft, je Sekunde geprueft).
  Ein Cursor T auf vollen Sekunden zeigt damit nur Werte aus Trades mit Zeit < T. Statt der Einzeltrades (bis 2 Mio. je Tag)
  liefert das Paket die laufende 4RxV-Kerze je Sekunde - kleiner und ohne Nachrechnung im Browser.

  python -I research/nexus/session_export.py candidates                        Zahl der zulaessigen DEV-Tage
  python -I research/nexus/session_export.py pick --pool blind --n 6 --seed S   zufaellige DEV-Tage (reproduzierbar) + Export
  python -I research/nexus/session_export.py export --day YYYY-MM-DD --pool lab ein Tag (Lab zeigt das Datum)
  python -I research/nexus/session_export.py verify [--id ID]                   Pruefsummen und Invarianten der Pakete
Ressourcen: ein Prozess, ein Tag je Instrument gleichzeitig, ResearchGuard (60 % RAM, Pause unter 25 % frei).
Hoechstens MAX_PER_RUN Sitzungen je Aufruf.
"""
from __future__ import annotations

import argparse
import gzip
import hashlib
import hmac
import json
import os
import random
import secrets
import shutil
import sys
import time
from datetime import date, datetime, timedelta, timezone

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
GE = os.path.normpath(os.path.join(HERE, "..", "genesis-engine"))
DE = os.path.normpath(os.path.join(HERE, "..", "data-engine"))
for _p in (GE, DE):
    if _p not in sys.path:
        sys.path.insert(0, _p)

import globex  # noqa: E402
import profile1d  # noqa: E402
import rangexv  # noqa: E402
import research_register as rr  # noqa: E402
import rollguard  # noqa: E402

VERSION = "nexus-export-1"
SCHEMA = "nexus-session-1"
INSTRUMENTS = ("MNQ", "ES")
SCALES = (1, 4)                       # 4RxV Scale 1 (R = 4 Ticks) und Scale 4 (R = 16 Ticks, wie Studie 25 / Dashboard)
COLS = ["timestamp_utc", "price_ticks", "volume", "side"]
GOOD = ("COMPLETE_SINGLE_SOURCE", "COMPLETE")
DAILY_N = 20                          # Tageskerzen der Vortage (nur gleicher Kontrakt)
MAX_PER_RUN = 8                       # Ressourcenbudget: hoechstens 8 Sitzungen je Aufruf
NS = 1_000_000_000
MS = 1_000_000
ID_LEN = 16

TICKDB = os.environ.get("FOB_TICKDB", "A:/FOB-Data/TickDB-Continuous")
NEXUS = os.environ.get("FOB_NEXUS_ROOT", "A:/FOB-Data/_state/nexus")


class NexusError(RuntimeError):
    pass


# ------------------------------------------------------------------------------------------------ Konfiguration
def load_cfg(repo: str = REPO) -> dict:
    """config/nexus/nexus(.local).json - keine hardcodierten Tickgroessen, Gebuehren oder Tickwerte."""
    for n in ("nexus.local.json", "nexus.json"):
        p = os.path.join(repo, "config", "nexus", n)
        if os.path.exists(p):
            with open(p, encoding="utf-8") as fh:
                return json.load(fh)
    raise NexusError("config/nexus/nexus.json fehlt")


def tick_size(instr: str, cfg: dict | None = None, repo: str = REPO) -> float:
    c = cfg or load_cfg(repo)
    rel = c["instruments"][instr]["config"]
    with open(os.path.join(repo, rel), encoding="utf-8") as fh:
        ts = float(json.load(fh)["tickSize"])
    if not ts > 0:
        raise NexusError(f"{rel}: ungueltige tickSize")
    return ts


# ------------------------------------------------------------------------------------------------ Register
def dev_block(split: dict | None = None) -> tuple[str, str]:
    s = split or rr.load_split()
    for b in s["blocks"]:
        if b["id"] == "DEV":
            return b["from"], b["to"]
    raise NexusError("research_split.json: Block DEV fehlt")


def check_day(day: str, pool: str, split: dict | None = None, log_path: str | None = None) -> list[str]:
    """check_use(day, day, 'descriptive'); Blind zusaetzlich nur DEV. Wirft research_register.RegisterViolation."""
    if pool not in ("lab", "blind"):
        raise NexusError(f"unbekannter Pool {pool}")
    kw = {"log_path": log_path} if log_path else {}
    blocks = rr.check_use(day, day, "descriptive", split, **kw)
    if pool == "blind":
        a, b = dev_block(split)
        if blocks != ["DEV"] or not (a <= day <= b):
            raise rr.RegisterViolation(f"{day}: Blind Replay nur im Block DEV ({a}..{b}), nicht {', '.join(blocks)}")
    return blocks


# ------------------------------------------------------------------------------------------------ Zeit
def session_bounds(day: str) -> dict:
    """Sitzungsbeginn (ns UTC), Laenge und RTH-Fenster relativ zum Beginn (Sekunden)."""
    s = globex.session(date.fromisoformat(day))
    if not s.is_trading:
        raise NexusError(f"{day}: kein Handelstag ({s.kind})")
    st = int(s.start_utc.timestamp()) * NS
    en = int(s.end_utc.timestamp()) * NS
    o = profile1d.et_ns(day, 9, 30)
    c = min(profile1d.et_ns(day, 16, 0), en)
    return {"kind": s.kind, "startNs": st, "endNs": en, "lenS": (en - st) // NS, "rthOpenS": (o - st) // NS,
            "rthCloseS": (c - st) // NS, "startUtc": globex.iso(s.start_utc)}


# ------------------------------------------------------------------------------------------------ Kodierung
def enc(a) -> list[int]:
    """Delta-Kodierung (Praefix-dekodierbar): erster Wert absolut, danach Differenzen."""
    a = np.asarray(a, dtype=np.int64)
    if a.size == 0:
        return []
    d = np.empty_like(a)
    d[0] = a[0]
    d[1:] = np.diff(a)
    return d.tolist()


def dec(d) -> np.ndarray:
    return np.cumsum(np.asarray(d, dtype=np.int64)) if len(d) else np.array([], dtype=np.int64)


# ------------------------------------------------------------------------------------------------ Bausteine (rein)
def micro_bars(t, p, v, s, start_ns: int, len_s: int) -> dict:
    """1-Sekunden-Mikrobalken + Footprint-Zellen. Trades aufsteigend nach Zeit; Preise in Ticks."""
    t = np.asarray(t, dtype=np.int64); p = np.asarray(p, dtype=np.int64)
    v = np.asarray(v, dtype=np.int64); s = np.asarray(s, dtype=np.int64)
    n = len(t)
    if n == 0:
        z = np.array([], dtype=np.int64)
        return {"q": z, "st": z, "en": z, "sec": z, "o": z, "h": z, "l": z, "c": z, "v": z, "d": z, "n": z,
                "cp": z, "cb": z, "ca": z, "unknown": 0}
    if np.any(np.diff(t) < 0):
        raise NexusError("Zeitstempel nicht aufsteigend")
    q = (t - start_ns) // NS
    if q[0] < 0 or q[-1] >= len_s:
        raise NexusError("Trades ausserhalb der Sitzung")
    st = np.flatnonzero(np.r_[True, np.diff(q) != 0])
    en = np.r_[st[1:], n]
    buy = np.where(s > 0, v, 0); sell = np.where(s < 0, v, 0)
    sec = q[st]
    o = p[st]; c = p[en - 1]
    h = np.maximum.reduceat(p, st); lo = np.minimum.reduceat(p, st)
    vol = np.add.reduceat(v, st)
    d = np.add.reduceat(buy - sell, st)
    pmin = int(p.min()); W = int(p.max()) - pmin + 1
    key = (q - int(q[0])) * W + (p - pmin)
    uk, inv = np.unique(key, return_inverse=True)
    cb = np.rint(np.bincount(inv, weights=sell)).astype(np.int64)
    ca = np.rint(np.bincount(inv, weights=buy)).astype(np.int64)
    cq = uk // W + int(q[0]); cp = uk % W + pmin
    useq, ncell = np.unique(cq, return_counts=True)
    if not np.array_equal(useq, sec):
        raise NexusError("Zellen passen nicht zu den Mikrobalken")
    rel = cp - np.repeat(lo, ncell)
    if np.any(np.add.reduceat(ca - cb, np.r_[0, np.cumsum(ncell)[:-1]]) != d):
        raise NexusError("Zellen-Delta weicht vom Mikrobalken ab")
    return {"q": q, "st": st, "en": en, "sec": sec, "o": o, "h": h, "l": lo, "c": c, "v": vol, "d": d,
            "n": ncell.astype(np.int64), "cp": rel, "cb": cb, "ca": ca, "unknown": int(v.sum() - buy.sum() - sell.sum())}


def rx_with_snapshots(t, p, v, s, q, st_end, scale: int, start_ns: int, end_ms: int) -> tuple[dict, dict]:
    """4RxV-Kette (rangexv.RangeXvStream, unveraendert) + Zustand der offenen Kerze am Ende jeder Sekunde mit Trades.
    Zeiten in ms relativ zum Sitzungsbeginn. Die letzte Kerze schliesst am Sitzungsende (t1 = end_ms)."""
    tt = np.asarray(t, dtype=np.int64).tolist(); pp = np.asarray(p, dtype=np.int64).tolist()
    vv = np.asarray(v, dtype=np.int64).tolist(); ss = np.asarray(s, dtype=np.int64).tolist()
    qq = np.asarray(q, dtype=np.int64).tolist()
    last = np.zeros(len(tt), dtype=bool)
    if len(tt):
        last[np.asarray(st_end, dtype=np.int64) - 1] = True
    last = last.tolist()
    stream = rangexv.RangeXvStream(scale)
    push = stream.push
    closed, snaps = [], []
    rd = dn = dx = 0
    started = False
    for i in range(len(tt)):
        done = push(i, pp[i], vv[i], ss[i], tt[i])
        if done is not None:
            closed.append((done.t, tt[i], done.o, done.h, done.l, done.c, done.v, done.ask - done.bid, dn, dx))
            rd = 0; started = False
        si = ss[i]
        rd += vv[i] if si > 0 else (-vv[i] if si < 0 else 0)
        if not started:
            dn = dx = rd; started = True
        elif rd < dn:
            dn = rd
        elif rd > dx:
            dx = rd
        if last[i]:
            cu = stream.cur
            snaps.append((qq[i], len(stream.closed), cu.t, cu.o, cu.h, cu.l, cu.c, cu.v, cu.ask - cu.bid, dn, dx))
    fin = stream.finish()
    end_ns = start_ns + end_ms * MS
    if fin is not None:
        closed.append((fin.t, end_ns, fin.o, fin.h, fin.l, fin.c, fin.v, fin.ask - fin.bid, dn, dx))
    ca = np.array(closed, dtype=np.int64).reshape(-1, 10)
    sa = np.array(snaps, dtype=np.int64).reshape(-1, 11)
    rx = {"t0": (ca[:, 0] - start_ns) // MS, "t1": (ca[:, 1] - start_ns) // MS}
    for j, k in enumerate(("o", "h", "l", "c", "v", "d", "dn", "dx")):
        rx[k] = ca[:, 2 + j]
    rxl = {"s": sa[:, 0], "k": sa[:, 1], "t0": (sa[:, 2] - start_ns) // MS}
    for j, k in enumerate(("o", "h", "l", "c", "v", "d", "dn", "dx")):
        rxl[k] = sa[:, 3 + j]
    return rx, rxl


def build_instrument(instr: str, tick: float, t, p, v, s, start_ns: int, len_s: int, scales=SCALES) -> tuple[dict, dict]:
    mb = micro_bars(t, p, v, s, start_ns, len_s)
    payload = {"schema": "nexus-instrument-1", "instrument": instr, "tickSize": tick, "enc": "delta",
               "sec": {k: enc(mb[src]) for k, src in (("s", "sec"), ("o", "o"), ("h", "h"), ("l", "l"), ("c", "c"),
                                                      ("v", "v"), ("d", "d"), ("n", "n"))},
               "cell": {"p": enc(mb["cp"]), "b": enc(mb["cb"]), "a": enc(mb["ca"])}, "rx": {}, "rxl": {}}
    stats = {"trades": int(len(mb["q"])), "seconds": int(len(mb["sec"])), "cells": int(len(mb["cp"])),
             "unknownVolume": mb["unknown"], "rx": {}}
    for sc in scales:
        rx, rxl = rx_with_snapshots(t, p, v, s, mb["q"], mb["en"], sc, start_ns, len_s * 1000)
        payload["rx"][str(sc)] = {k: enc(x) for k, x in rx.items()}
        payload["rxl"][str(sc)] = {k: enc(x) for k, x in rxl.items()}
        stats["rx"][str(sc)] = int(len(rx["t0"]))
    return payload, stats


def prior_context(day_prev: str, t, p, v) -> dict:
    """RTH des Vortags (09:30-16:00 ET): Hoch, Tief, Schluss, POC/VAH/VAL (profile1d.value_area, CBOT 70 %)."""
    t = np.asarray(t, dtype=np.int64); p = np.asarray(p, dtype=np.int64); v = np.asarray(v, dtype=np.int64)
    a, b = profile1d.windows(day_prev)["RTH"]
    sel = (t >= a) & (t < b)
    if not sel.any():
        return {"available": False, "note": "Vortag ohne RTH-Trades"}
    pr, inv = np.unique(p[sel], return_inverse=True)
    vol = np.bincount(inv, weights=v[sel]).astype(np.int64)
    va = profile1d.value_area(pr, vol)
    return {"available": True, "note": None, "rthHigh": int(va["high"]), "rthLow": int(va["low"]),
            "rthClose": int(p[sel][-1]), "poc": int(va["poc"]), "vah": int(va["vah"]), "val": int(va["val"])}


# ------------------------------------------------------------------------------------------------ Manifeste
def scan_manifests(instr: str, root: str, until: str) -> list[dict]:
    """Kopfdaten aller Tagesmanifeste bis einschliesslich until (aufsteigend). Liest keine Tickdaten."""
    base = os.path.join(root, instr, f"{instr}.CONT")
    out = []
    if not os.path.isdir(base):
        return out
    for y in sorted(os.listdir(base)):
        yd = os.path.join(base, y)
        if not os.path.isdir(yd) or not y.isdigit() or y > until[:4]:
            continue
        for fn in sorted(os.listdir(yd)):
            if not fn.endswith(".manifest.json"):
                continue
            d = fn[:-len(".manifest.json")]
            if d > until:
                continue
            with open(os.path.join(yd, fn), encoding="utf-8") as fh:
                m = json.load(fh)
            o = m.get("ohlc") or {}
            out.append({"day": d, "status": m.get("status") or (m.get("qa") or {}).get("status"),
                        "kind": (m.get("session") or {}).get("kind"), "open": o.get("open"), "high": o.get("high"),
                        "low": o.get("low"), "close": o.get("close"), "volume": m.get("volume"), "delta": m.get("delta"),
                        "rollDay": bool((m.get("evidence") or {}).get("rollDay"))})
    return out


def segments(rows: list[dict]) -> dict:
    """Kontraktabschnitt je Tag nach der rollguard-Regel (switch_days_from_rows, unveraendert)."""
    r = [(x["day"], float(x["open"]), float(x["close"]), x["rollDay"]) for x in rows if x["open"] and x["close"]]
    sw = set(rollguard.switch_days_from_rows(r))
    seg, cur = {}, 0
    for x in r:
        if x[0] in sw:
            cur += 1
        seg[x[0]] = cur
    return seg


def daily_context(rows: list[dict], seg: dict, day: str, tick: float, n: int = DAILY_N) -> tuple[dict, list[str]]:
    """Tageskerzen (ganze Sitzung) der bis zu n Vortage im selben Kontraktabschnitt, aelteste zuerst, ohne Datum.
    Zweiter Rueckgabewert: die verwendeten Tage (nur fuer die Registerpruefung, nicht im Paket)."""
    prev = [x for x in rows if x["day"] < day and x["status"] in GOOD and x["open"] and x["day"] in seg
            and seg.get(x["day"]) == seg.get(day)]
    prev = prev[-n:]
    tk = lambda x: int(round(float(x) / tick))  # noqa: E731
    return ({"n": len(prev), "o": [tk(x["open"]) for x in prev], "h": [tk(x["high"]) for x in prev],
             "l": [tk(x["low"]) for x in prev], "c": [tk(x["close"]) for x in prev],
             "v": [int(x["volume"] or 0) for x in prev], "d": [int(x["delta"] or 0) for x in prev]},
            [x["day"] for x in prev])


_SCAN: dict = {}


def scan_cached(instr: str, root: str, until: str) -> list[dict]:
    key = (instr, os.path.abspath(root), until)
    if key not in _SCAN:
        _SCAN[key] = scan_manifests(instr, root, until)
    return _SCAN[key]


def candidates(root: str = TICKDB, split: dict | None = None) -> list[str]:
    """Zulaessige DEV-Tage: beide Maerkte COMPLETE*, regulaere Sitzung, Vortag vorhanden, gut und im selben Kontrakt."""
    a, b = dev_block(split)
    ok = None
    for instr in INSTRUMENTS:
        rows = scan_cached(instr, root, b)
        seg = segments(rows)
        good = set()
        for i, x in enumerate(rows):
            if not (a <= x["day"] <= b) or x["status"] not in GOOD or x["kind"] != "REGULAR" or i == 0:
                continue
            pv = rows[i - 1]
            if x["rollDay"] or pv["rollDay"]:          # Rolltage (Kalendermarke) und ihr Folgetag: nie im Pool
                continue
            if pv["status"] in GOOD and x["day"] in seg and seg.get(pv["day"]) == seg[x["day"]]:
                good.add(x["day"])
        ok = good if ok is None else ok & good
    return sorted(ok or [])


# ------------------------------------------------------------------------------------------------ Ablage
def _now() -> str:
    return datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def _read_json(path: str, default):
    if not os.path.exists(path):
        return default
    with open(path, encoding="utf-8") as fh:
        return json.load(fh)


def _write_json(path: str, obj) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    tmp = path + ".tmp"
    with open(tmp, "w", encoding="utf-8") as fh:
        json.dump(obj, fh, ensure_ascii=False, indent=1)
    os.replace(tmp, path)


def mapping_path(nexus: str) -> str:
    return os.path.join(nexus, "blind", "mapping.json")


def lab_index_path(nexus: str) -> str:
    return os.path.join(nexus, "sessions", "_lab.json")


def load_mapping(nexus: str) -> dict:
    """Serverseitige Zuordnung id -> Tag der Blind-Sitzungen; legt beim ersten Aufruf ein geheimes Salz an."""
    m = _read_json(mapping_path(nexus), None)
    if m is None:
        m = {"schema": "nexus-blind-mapping-1", "createdUtc": _now(), "salt": secrets.token_hex(32),
             "note": "NUR serverseitig. Zuordnung der undurchsichtigen Sitzungskennungen zu Handelstagen (Blind Replay).",
             "picks": [], "sessions": []}
        _write_json(mapping_path(nexus), m)
    return m


def session_id(salt_hex: str, day: str) -> str:
    return hmac.new(bytes.fromhex(salt_hex), day.encode("ascii"), hashlib.sha256).hexdigest()[:ID_LEN]


def used_days(nexus: str) -> set[str]:
    m = load_mapping(nexus)
    lab = _read_json(lab_index_path(nexus), {"sessions": []})
    return {x["day"] for x in m["sessions"]} | {x["day"] for x in lab["sessions"]}


def _sha(path: str) -> tuple[str, int]:
    h = hashlib.sha256()
    with open(path, "rb") as fh:
        for chunk in iter(lambda: fh.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest(), os.path.getsize(path)


def _write_gz(path: str, obj) -> None:
    raw = json.dumps(obj, separators=(",", ":")).encode("utf-8")
    with open(path, "wb") as fh:
        fh.write(gzip.compress(raw, compresslevel=6, mtime=0))


# ------------------------------------------------------------------------------------------------ Export
def _guard(name: str, task: str, state_dir: str | None, mem_fn=None):
    import resource_guard as rgd
    kw = {"task": task}
    if state_dir:
        kw["state_dir"] = state_dir
    if mem_fn:
        kw["mem_fn"] = mem_fn
    return rgd.ResearchGuard(name, **kw)


def _tick_path(instr: str, day: str, root: str) -> str:
    return os.path.join(root, instr, f"{instr}.CONT", day[:4], f"{day}.parquet")


def _load(g, instr: str, day: str, root: str):
    tb = g.read_day(_tick_path(instr, day, root), COLS)
    t = tb.column("timestamp_utc").cast("int64").to_numpy()
    p = tb.column("price_ticks").to_numpy().astype(np.int64)
    v = tb.column("volume").to_numpy().astype(np.int64)
    s = tb.column("side").fill_null(0).to_numpy(zero_copy_only=False).astype(np.int64)
    del tb
    return t, p, v, s


def export_day(day: str, pool: str, g, *, root: str = TICKDB, nexus: str = NEXUS, cfg: dict | None = None,
               split: dict | None = None, log_path: str | None = None, force: bool = False, log=print) -> dict:
    """Exportiert eine Sitzung (beide Instrumente) und traegt sie in den Index des Pools ein. Gibt den Indexeintrag zurueck."""
    check_day(day, pool, split, log_path)
    cfg = cfg or load_cfg()
    sb = session_bounds(day)
    if pool == "blind" and sb["kind"] != "REGULAR":
        raise NexusError(f"Blind nur regulaere Sitzungen ({sb['kind']})")
    m = load_mapping(nexus)
    lab = _read_json(lab_index_path(nexus), {"schema": "nexus-lab-index-1", "sessions": []})
    other = lab["sessions"] if pool == "blind" else m["sessions"]
    if any(x["day"] == day for x in other):
        raise NexusError("Tag liegt bereits im anderen Pool - Lab und Blind bleiben getrennt")
    sid = session_id(m["salt"], day)
    final = os.path.join(nexus, "sessions", sid)
    if os.path.exists(final) and not force:
        raise NexusError(f"Paket {sid} existiert bereits (--force zum Ersetzen)")
    a_dev, b_dev = dev_block(split)
    until = b_dev if day <= b_dev else day        # Manifest-Scan (einmal je Prozess); verwendet werden nur Tage <= day
    tmp = os.path.join(nexus, "sessions", f".tmp-{sid}-{os.getpid()}")
    shutil.rmtree(tmp, ignore_errors=True)
    os.makedirs(tmp)
    files, stats, context = {}, {}, {"schema": "nexus-context-1"}
    t_start = time.time()
    try:
        for instr in INSTRUMENTS:
            tick = tick_size(instr, cfg)
            rows = [x for x in scan_cached(instr, root, until) if x["day"] <= day]   # kein Blick ueber den Tag hinaus
            by = {x["day"]: x for x in rows}
            if by.get(day, {}).get("status") not in GOOD:
                raise NexusError(f"{instr}: Tagesdatei fehlt oder ist nicht vollstaendig")
            seg = segments(rows)
            dctx, ctx_days = daily_context(rows, seg, day, tick)
            prev = rows[-2]["day"] if len(rows) >= 2 else None
            first_ctx = min(ctx_days + ([prev] if prev else []) + [day])
            rr.check_use(first_ctx, day, "descriptive", split, **({"log_path": log_path} if log_path else {}))
            g.check()
            t, p, v, s = _load(g, instr, day, root)
            payload, st = build_instrument(instr, tick, t, p, v, s, sb["startNs"], sb["lenS"])
            del t, p, v, s
            fn = f"{instr}.json.gz"
            _write_gz(os.path.join(tmp, fn), payload)
            del payload
            sha, size = _sha(os.path.join(tmp, fn))
            files[instr] = {"name": fn, "sha256": sha, "bytes": size}
            stats[instr] = st
            prior = {"available": False, "note": "kein Vortag in der Tick-DB"}
            if prev and by[prev]["status"] in GOOD and seg.get(prev) is not None and seg.get(prev) == seg.get(day):
                g.check()
                tp, pp, vp, sp = _load(g, instr, prev, root)
                prior = prior_context(prev, tp, pp, vp)
                del tp, pp, vp, sp
            elif prev:
                prior = {"available": False, "note": "Vortag in anderem Kontrakt oder unvollstaendig - keine Vortageswerte"}
            context[instr] = {"tickSize": tick, "prior": prior, "daily": dctx}
            log(f"[nexus] {sid} {instr}: {st['trades']} Trades, {st['seconds']} Sekunden, {st['cells']} Zellen, "
                f"4RxV {st['rx']}, {size / 1e6:.1f} MB")
        _write_json(os.path.join(tmp, "context.json"), context)
        sha, size = _sha(os.path.join(tmp, "context.json"))
        files["context"] = {"name": "context.json", "sha256": sha, "bytes": size}
        meta = {"schema": SCHEMA, "id": sid, "pool": pool, "version": VERSION, "builtUtc": _now(),
                "builder": "research/nexus/session_export.py", "instruments": list(INSTRUMENTS),
                "tickSize": {i: context[i]["tickSize"] for i in INSTRUMENTS},
                "sessionLenS": sb["lenS"], "rthOpenS": sb["rthOpenS"], "rthCloseS": sb["rthCloseS"],
                "sessionKind": sb["kind"], "scales": list(SCALES), "period": rangexv.PERIOD, "files": files, "stats": stats,
                "register": {"purpose": "descriptive", "block": "DEV" if a_dev <= day <= b_dev else "nicht DEV"},
                "causality": ("Mikrobalken s = Trades in [s, s+1) s nach Sitzungsbeginn, bekannt ab s+1; 4RxV-Kerze bekannt "
                              "abgeschlossen ab Bruchtrade t1; rxl-Zeile s = offene Kerze nach allen Trades mit Sekunde <= s.")}
        _write_json(os.path.join(tmp, "meta.json"), meta)
        total = sum(f["bytes"] for f in files.values())
        if total > 30 * 1024 * 1024:
            log(f"[nexus] WARNUNG {sid}: Paket {total / 1e6:.1f} MB > 30 MB")
        if os.path.exists(final):
            shutil.rmtree(final)
        os.replace(tmp, final)
    except BaseException:
        shutil.rmtree(tmp, ignore_errors=True)
        raise
    entry = {"id": sid, "day": day, "startNs": sb["startNs"], "startUtc": sb["startUtc"], "exportedUtc": _now(),
             "bytes": total, "seconds": round(time.time() - t_start, 1)}
    if pool == "blind":
        m = load_mapping(nexus)
        m["sessions"] = [x for x in m["sessions"] if x["day"] != day] + [entry]
        _write_json(mapping_path(nexus), m)
    else:
        lab = _read_json(lab_index_path(nexus), {"schema": "nexus-lab-index-1", "sessions": []})
        entry["weekday"] = date.fromisoformat(day).strftime("%A")
        lab["sessions"] = sorted([x for x in lab["sessions"] if x["day"] != day] + [entry], key=lambda x: x["day"])
        _write_json(lab_index_path(nexus), lab)
    return entry


def pick_days(n: int, seed: int, pool: str, *, root: str = TICKDB, nexus: str = NEXUS, split: dict | None = None,
              cands: list[str] | None = None) -> tuple[list[str], int]:
    """Reproduzierbare Zufallsauswahl: feste Permutation der zulaessigen DEV-Tage je (Pool, Seed); bereits exportierte Tage
    (beide Pools) werden uebersprungen - wiederholte Aufrufe mit demselben Seed setzen die Permutation fort."""
    if n < 1 or n > MAX_PER_RUN:
        raise NexusError(f"n muss 1..{MAX_PER_RUN} sein (Ressourcenbudget)")
    cand = sorted(cands if cands is not None else candidates(root, split))
    order = cand[:]
    random.Random(f"nexus|{pool}|{seed}").shuffle(order)
    used = used_days(nexus)
    return [d for d in order if d not in used][:n], len(cand)


# ------------------------------------------------------------------------------------------------ Pruefung
def verify_package(nexus: str, sid: str) -> dict:
    """Pruefsummen + Invarianten eines Pakets (dekodiert alles)."""
    base = os.path.join(nexus, "sessions", sid)
    meta = _read_json(os.path.join(base, "meta.json"), None)
    if meta is None or meta.get("schema") != SCHEMA:
        return {"id": sid, "ok": False, "errors": ["meta.json fehlt oder falsches Schema"]}
    errs = []
    for key, f in meta["files"].items():
        sha, size = _sha(os.path.join(base, f["name"]))
        if sha != f["sha256"] or size != f["bytes"]:
            errs.append(f"{f['name']}: Pruefsumme")
    L = meta["sessionLenS"]
    for instr in meta["instruments"]:
        with gzip.open(os.path.join(base, f"{instr}.json.gz"), "rt", encoding="utf-8") as fh:
            x = json.load(fh)
        sec = {k: dec(v) for k, v in x["sec"].items()}
        cell = {k: dec(v) for k, v in x["cell"].items()}
        if len({len(v) for v in sec.values()}) != 1:
            errs.append(f"{instr}: sec-Spalten ungleich lang")
        if len(sec["s"]) and (np.any(np.diff(sec["s"]) <= 0) or sec["s"][0] < 0 or sec["s"][-1] >= L):
            errs.append(f"{instr}: Sekunden nicht streng aufsteigend / ausserhalb")
        if int(sec["n"].sum()) != len(cell["p"]):
            errs.append(f"{instr}: Zellenzahl")
        if len(cell["p"]):
            starts = np.r_[0, np.cumsum(sec["n"])[:-1]]
            if np.any(np.add.reduceat(cell["a"] - cell["b"], starts) != sec["d"]):
                errs.append(f"{instr}: Zellen-Delta")
            if np.any(cell["p"] < 0):
                errs.append(f"{instr}: Zellpreis unter Sekundentief")
        for sc in meta["scales"]:
            rx = {k: dec(v) for k, v in x["rx"][str(sc)].items()}
            rxl = {k: dec(v) for k, v in x["rxl"][str(sc)].items()}
            nb = len(rx["t0"])
            if nb and (np.any(rx["t1"][:-1] != rx["t0"][1:]) or rx["t1"][-1] != L * 1000 or np.any(rx["t1"] < rx["t0"])):
                errs.append(f"{instr} 4RxV S{sc}: Zeitkette")
            if len(rxl["s"]) != len(sec["s"]) or np.any(rxl["s"] != sec["s"]):
                errs.append(f"{instr} 4RxV S{sc}: Laufzeilen passen nicht zu den Sekunden")
            if len(rxl["k"]) and (np.any(np.diff(rxl["k"]) < 0) or rxl["k"][-1] != nb - 1):
                errs.append(f"{instr} 4RxV S{sc}: Kerzenindex")
            if len(rxl["k"]) and nb and (rxl["v"][-1] != rx["v"][-1] or rxl["c"][-1] != rx["c"][-1]):
                errs.append(f"{instr} 4RxV S{sc}: letzte Laufzeile != letzte Kerze")
    return {"id": sid, "ok": not errs, "errors": errs}


# ------------------------------------------------------------------------------------------------ CLI
def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description="PROJECT NEXUS Sitzungsexport (nur Forschung)")
    sub = ap.add_subparsers(dest="cmd", required=True)
    sub.add_parser("candidates")
    pk = sub.add_parser("pick")
    pk.add_argument("--pool", choices=("lab", "blind"), required=True)
    pk.add_argument("--n", type=int, required=True)
    pk.add_argument("--seed", type=int, required=True)
    pk.add_argument("--dry-run", action="store_true")
    ex = sub.add_parser("export")
    ex.add_argument("--day", required=True)
    ex.add_argument("--pool", choices=("lab", "blind"), required=True)
    ex.add_argument("--force", action="store_true")
    vf = sub.add_parser("verify")
    vf.add_argument("--id")
    a = ap.parse_args(argv)
    if a.cmd == "candidates":
        print(f"zulaessige DEV-Tage (MNQ+ES, regulaer, Vortag gleicher Kontrakt): {len(candidates())}")
        return 0
    if a.cmd == "verify":
        ids = [a.id] if a.id else sorted(d for d in os.listdir(os.path.join(NEXUS, "sessions"))
                                         if len(d) == ID_LEN and os.path.isdir(os.path.join(NEXUS, "sessions", d)))
        bad = 0
        for sid in ids:
            r = verify_package(NEXUS, sid)
            bad += 0 if r["ok"] else 1
            print(f"{sid}: {'ok' if r['ok'] else 'FEHLER ' + '; '.join(r['errors'])}")
        return 1 if bad else 0
    if a.cmd == "pick":
        days, nc = pick_days(a.n, a.seed, a.pool)
        m = load_mapping(NEXUS)
        m["picks"].append({"pool": a.pool, "seed": a.seed, "n": a.n, "pickedUtc": _now(), "candidates": nc,
                           "ids": [session_id(m["salt"], d) for d in days]})
        if a.dry_run:
            print(f"{a.pool}: {len(days)} Tage aus {nc} Kandidaten (Probelauf, nichts exportiert)")
            return 0
        _write_json(mapping_path(NEXUS), m)
        with _guard("nexus_session_export", f"{a.pool} n={a.n} seed={a.seed}", None) as g:
            for d in days:
                e = export_day(d, a.pool, g)
                g.done(e["id"])
                print(f"exportiert: {e['id']}" + (f" ({d})" if a.pool == "lab" else "") + f", {e['bytes'] / 1e6:.1f} MB")
        return 0
    if a.cmd == "export":
        with _guard("nexus_session_export", f"{a.pool} {a.day if a.pool == 'lab' else 'blind'}", None) as g:
            e = export_day(a.day, a.pool, g, force=a.force)
            g.done(e["id"])
        print(f"exportiert: {e['id']}, {e['bytes'] / 1e6:.1f} MB")
        return 0
    return 2


if __name__ == "__main__":
    sys.exit(main())
