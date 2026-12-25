"""Streaming-Leser fuer FOB-Depth-Dateien (Format fob-depth-1 aus research/atas-depth-recorder).

Nur Standardbibliothek, laeuft mit ``python -I``. Liest Block fuer Block (nie die ganze Datei), prueft jede CRC, entpackt
Deflate, liefert Ereignisse und baut das Orderbuch nach. Erfindet nichts: vor dem ersten Snapshot, nach einer Luecke und bei
einem Snapshot ohne Buch ist ``Book.valid`` False, bis der naechste vollstaendige Snapshot kommt.

Luecken meldet der Recorder erst, wenn wieder Daten kommen; ``Gap.since`` sagt, ab wann Daten fehlten. ``book_at`` beachtet
das (schaut bis zum naechsten DEPTH/GAP voraus) und ebenso ``gapSeconds`` ohne Orderbuch-Datensatz. Wer selbst mit
``replay`` streamt, muss Entscheidungen im Zeitraum (since, recv] einer Luecke selbst verwerfen.

    python -I depth_reader.py <datei|ordner> [...]                    Zusammenfassung (JSON)
    python -I depth_reader.py <datei|ordner> --book-at 2026-12-28T14:30:00Z [--levels 10]
    python -I depth_reader.py <datei|ordner> --events 20             erste Ereignisse als JSON-Zeilen

Zeiten sind .NET-Ticks (100 ns seit 0001-01-01 UTC): ``recv`` = lokale Empfangszeit des Recorders (eine Uhr fuer alle
Datensaetze), ``atas`` = Zeit laut ATAS. Preise/Mengen sind Ganzzahlen x 1e8 (``price_e8``); ``.price`` liefert float.
"""
from __future__ import annotations

import argparse
import itertools
import json
import os
import re
import struct
import sys
import zlib
from dataclasses import dataclass
from datetime import datetime, timedelta, timezone
from typing import Iterable, Iterator, Optional, Union

FORMAT = "fob-depth-1"
VERSION = 1
MAGIC = b"FOBDEPTH"
BLOCK_MAGIC = b"FBLK"
SCALE = 100_000_000
MAX_HEADER = 1 << 20
MAX_BLOCK = 16 << 20
SCAN_CHUNK = 1 << 20
DEFAULT_GAP_SECONDS = 30.0                  # Recorder-Standard, falls der Kopf kein ``gapSeconds`` hat

PREAMBLE = struct.Struct("<8sHHI")          # Kennung, Version, Flags, Kopf-Laenge
BLOCK_HEAD = struct.Struct("<4sBBHIIII")    # "FBLK", Codec, 0, 0, gespeichert, roh, Datensaetze, CRC
REC_HEAD = struct.Struct("<BI")             # Typ, Laenge
EVENT = struct.Struct("<Bqqqq")             # Flags, recv, atas, Preis e8, Menge e8
SNAP = struct.Struct("<BBqqIIi")            # Grund, Flags, recv, atas, Bids, Asks, Abweichung
LEVEL = struct.Struct("<qq")
GAP = struct.Struct("<Bqqq")                # Grund, recv, seit, verworfen
HEART = struct.Struct("<qqIIII")            # recv, atas, Bid-Ebenen, Ask-Ebenen, Depth-Anzahl, Trade-Anzahl

REC_DEPTH, REC_TRADE, REC_BBO, REC_SNAPSHOT, REC_GAP, REC_HEARTBEAT = 0x01, 0x02, 0x03, 0x10, 0x20, 0x30
CODEC_RAW, CODEC_DEFLATE = 0, 1
CHANGE = {1: "add", 2: "update", 3: "delete", 4: "same", 5: "delete_unknown"}
SNAPSHOT_REASON = {1: "start", 2: "periodic", 3: "after_gap", 4: "file_start", 5: "provider_changed", 6: "resume", 7: "retry"}
GAP_REASON = {1: "recorder_start", 2: "no_depth_events", 3: "provider_changed", 4: "space_paused", 5: "write_error"}
TRADE_SIDE = {0: "U", 1: "B", 2: "S"}
FLAG_BATCH_END, FLAG_INEXACT = 0x10, 0x20
SNAP_UNAVAILABLE, SNAP_DUPLICATES = 0x01, 0x02

_EPOCH_TICKS = 621_355_968_000_000_000
_TICKS_ORIGIN = datetime(1, 1, 1, tzinfo=timezone.utc)
_FRACTION = re.compile(r"^(.*T\d{2}:\d{2}:\d{2})\.(\d+)(.*)$")


class DepthFormatError(ValueError):
    """Keine (gueltige) fob-depth-1-Datei: Kennung, Version, Kopf-Laenge oder Kopf-CRC falsch (fail closed)."""


class _CorruptBlock(Exception):
    pass


# --------------------------------------------------------------------------------------------- Zeit


def ticks_to_datetime(t: int) -> datetime:
    return _TICKS_ORIGIN + timedelta(microseconds=t // 10)


def ticks_to_unix_ns(t: int) -> int:
    return (t - _EPOCH_TICKS) * 100


def to_ticks(x: Union[int, datetime, str]) -> int:
    """.NET-Ticks aus int (unveraendert), datetime (naiv = UTC) oder ISO-Text (``Z`` erlaubt)."""
    if isinstance(x, bool):
        raise TypeError("bool ist keine Zeit")
    if isinstance(x, int):
        return x
    frac = 0
    if isinstance(x, str):
        s = x.strip().replace("Z", "+00:00")
        m = _FRACTION.match(s)
        if m:   # Nachkommastellen selbst lesen: .NET schreibt 7 Stellen (100 ns), aeltere Pythons kennen nur 6
            s, frac = m.group(1) + m.group(3), int((m.group(2) + "0000000")[:7])
        x = datetime.fromisoformat(s)
    if x.tzinfo is None:
        x = x.replace(tzinfo=timezone.utc)
    return (x - _TICKS_ORIGIN) // timedelta(microseconds=1) * 10 + frac


def _iso(t: int) -> Optional[str]:
    return ticks_to_datetime(t).strftime("%Y-%m-%dT%H:%M:%S.%fZ") if t else None


# --------------------------------------------------------------------------------------------- Ereignisse


@dataclass(frozen=True)
class Depth:
    recv: int
    atas: int
    side: str            # "B" Bid, "A" Ask
    price_e8: int
    volume_e8: int       # 0 = Ebene entfernt
    change: str          # add | update | delete | same | delete_unknown (aus dem Spiegel des Recorders)
    batch_end: bool
    inexact: bool
    kind = "depth"

    @property
    def price(self) -> float:
        return self.price_e8 / SCALE

    @property
    def volume(self) -> float:
        return self.volume_e8 / SCALE


@dataclass(frozen=True)
class Trade:
    recv: int
    atas: int
    aggressor: str       # "B" Kaeufer, "S" Verkaeufer, "U" unbekannt
    price_e8: int
    volume_e8: int
    batch_end: bool
    inexact: bool
    kind = "trade"

    @property
    def price(self) -> float:
        return self.price_e8 / SCALE

    @property
    def volume(self) -> float:
        return self.volume_e8 / SCALE


@dataclass(frozen=True)
class Bbo:
    recv: int
    atas: int
    side: str
    price_e8: int
    volume_e8: int
    inexact: bool
    kind = "bbo"


@dataclass(frozen=True)
class Snapshot:
    recv: int
    atas: int
    reason: str
    unavailable: bool    # ATAS lieferte kein Buch
    duplicates: bool
    inexact: bool
    mismatch: int        # Ebenen, in denen der Recorder-Spiegel abwich (-1 = nicht verglichen)
    bids: tuple          # ((price_e8, volume_e8), ...) absteigend
    asks: tuple          # aufsteigend
    kind = "snapshot"


@dataclass(frozen=True)
class Gap:
    recv: int
    reason: str          # Recorder: recorder_start | no_depth_events | provider_changed | space_paused | write_error
    since: int           # Leser: corrupt_block
    dropped: int
    kind = "gap"


@dataclass(frozen=True)
class Heartbeat:
    recv: int
    atas: int
    bid_levels: int
    ask_levels: int
    depth_count: int
    trade_count: int
    kind = "heartbeat"


@dataclass(frozen=True)
class Unknown:
    rtype: int
    length: int
    recv: int = 0
    kind = "unknown"


Event = Union[Depth, Trade, Bbo, Snapshot, Gap, Heartbeat, Unknown]


# --------------------------------------------------------------------------------------------- Buch


class Book:
    """Orderbuch-Zustand. Schluessel = price_e8, Wert = volume_e8. ``valid`` nur nach einem Snapshot mit Buch und ohne Luecke."""

    __slots__ = ("bids", "asks", "valid", "recv")

    def __init__(self) -> None:
        self.bids: dict = {}
        self.asks: dict = {}
        self.valid = False
        self.recv = 0

    def apply(self, ev: Event) -> None:
        if isinstance(ev, Depth):
            side = self.asks if ev.side == "A" else self.bids
            if ev.volume_e8 <= 0:
                side.pop(ev.price_e8, None)
            else:
                side[ev.price_e8] = ev.volume_e8
        elif isinstance(ev, Snapshot):
            self.bids = dict(ev.bids)
            self.asks = dict(ev.asks)
            self.valid = not ev.unavailable and bool(self.bids or self.asks)
        elif isinstance(ev, Gap):
            self.valid = False
        if ev.recv > self.recv:
            self.recv = ev.recv

    def invalidate(self) -> None:
        self.valid = False

    def best_bid(self) -> Optional[tuple]:
        return (max(self.bids), self.bids[max(self.bids)]) if self.bids else None

    def best_ask(self) -> Optional[tuple]:
        return (min(self.asks), self.asks[min(self.asks)]) if self.asks else None

    def crossed(self) -> bool:
        return bool(self.bids and self.asks) and max(self.bids) >= min(self.asks)

    def levels(self, side: str, n: Optional[int] = None) -> list:
        d = self.asks if side == "A" else self.bids
        items = sorted(d.items(), reverse=(side != "A"))
        return items if n is None else items[:n]

    def copy(self) -> "Book":
        b = Book()
        b.bids, b.asks, b.valid, b.recv = dict(self.bids), dict(self.asks), self.valid, self.recv
        return b

    def to_dict(self, n: Optional[int] = None) -> dict:
        def side(s):
            return [[p / SCALE, v / SCALE] for p, v in self.levels(s, n)]
        return {"valid": self.valid, "recvUtc": _iso(self.recv), "bids": side("B"), "asks": side("A")}


# --------------------------------------------------------------------------------------------- Lesen


class DepthReader:
    """Eine Datei. ``header`` wird sofort gelesen und geprueft; ``events()`` streamt Block fuer Block.

    Nach dem Lesen: ``truncated_tail`` (Ende mitten im Block, z. B. Absturz oder Datei wird noch geschrieben),
    ``problems`` (beschaedigte Bloecke), ``blocks``, ``records``, ``unknown_records``, ``position`` (gelesene Bytes)."""

    def __init__(self, path: str, resync: bool = True) -> None:
        self.path = path
        self.resync = resync
        self.truncated_tail = False
        self.problems: list = []
        self.blocks = 0
        self.records = 0
        self.unknown_records = 0
        self.position = 0
        with open(path, "rb") as f:
            self.header, self.data_offset = _read_header(f)

    def events(self) -> Iterator[Event]:
        last_recv = 0
        with open(self.path, "rb") as f:
            f.seek(self.data_offset)
            pos = self.data_offset
            while True:
                try:
                    parsed = _read_block(f, pos)
                except _CorruptBlock as ex:
                    self.problems.append(f"{ex} bei Byte {pos}")
                    yield Gap(last_recv, "corrupt_block", last_recv, 0)
                    nxt = _find_block(f, pos + 1) if self.resync else None
                    if nxt is None:
                        return
                    pos = nxt
                    continue
                if parsed is None:          # sauberes Ende
                    self.position = pos
                    return
                if parsed == "truncated":
                    self.truncated_tail = True
                    self.position = pos
                    return
                end, items = parsed
                self.blocks += 1
                pos = end
                self.position = pos
                for ev in items:
                    self.records += 1
                    if isinstance(ev, Unknown):
                        self.unknown_records += 1
                    elif ev.recv:
                        last_recv = ev.recv
                    yield ev


def _read_header(f) -> tuple:
    pre = f.read(PREAMBLE.size)
    if len(pre) < PREAMBLE.size:
        raise DepthFormatError("Datei zu kurz fuer den Kopf")
    magic, version, _flags, hl = PREAMBLE.unpack(pre)
    if magic != MAGIC:
        raise DepthFormatError("keine fob-depth-Datei")
    if version != VERSION:
        raise DepthFormatError(f"unbekannte Formatversion {version}")
    if hl > MAX_HEADER:
        raise DepthFormatError("Kopf zu gross")
    raw = f.read(hl + 4)
    if len(raw) < hl + 4:
        raise DepthFormatError("Kopf abgeschnitten")
    if zlib.crc32(raw[:hl]) != struct.unpack_from("<I", raw, hl)[0]:
        raise DepthFormatError("Kopf-CRC falsch")
    header = json.loads(raw[:hl].decode("utf-8"))
    if header.get("format") != FORMAT:
        raise DepthFormatError(f"Format {header.get('format')!r} statt {FORMAT}")
    return header, PREAMBLE.size + hl + 4


def _read_block(f, pos: int):
    """None = Dateiende, "truncated" = Ende mitten im Block, sonst (Ende, Ereignisse). Wirft _CorruptBlock."""
    f.seek(pos)
    head = f.read(BLOCK_HEAD.size)
    if not head:
        return None
    if len(head) < BLOCK_HEAD.size:
        return "truncated"
    magic, codec, _r1, _r2, stored, raw_len, count, crc = BLOCK_HEAD.unpack(head)
    if magic != BLOCK_MAGIC:
        raise _CorruptBlock("Blockkennung fehlt")
    if stored > MAX_BLOCK or raw_len > MAX_BLOCK:
        raise _CorruptBlock("Blocklaenge ungueltig")
    payload = f.read(stored)
    if len(payload) < stored:
        return "truncated"
    if zlib.crc32(payload, zlib.crc32(head[4:20])) != crc:
        raise _CorruptBlock("Block-CRC falsch")
    if codec == CODEC_RAW:
        data = payload
    elif codec == CODEC_DEFLATE:
        d = zlib.decompressobj(-15)
        try:
            data = d.decompress(payload, raw_len)
        except zlib.error as ex:
            raise _CorruptBlock(f"Deflate: {ex}") from None
        if d.unconsumed_tail or not d.eof:
            raise _CorruptBlock("Deflate-Laenge passt nicht")
    else:
        raise _CorruptBlock(f"unbekannter Codec {codec}")
    if len(data) != raw_len:
        raise _CorruptBlock("Rohlaenge falsch")
    items = _decode_records(data)
    if len(items) != count:
        raise _CorruptBlock("Datensatzanzahl falsch")
    return pos + BLOCK_HEAD.size + stored, items


def _find_block(f, start: int) -> Optional[int]:
    """Naechsten gueltigen Block ab ``start`` suchen (streamend in 1-MiB-Stuecken, jeder Kandidat mit CRC geprueft)."""
    pos = start
    while True:
        f.seek(pos)
        chunk = f.read(SCAN_CHUNK)
        if len(chunk) < len(BLOCK_MAGIC):
            return None
        i = chunk.find(BLOCK_MAGIC)
        while i >= 0:
            cand = pos + i
            try:
                if _read_block(f, cand) not in (None, "truncated"):
                    return cand
            except _CorruptBlock:
                pass
            i = chunk.find(BLOCK_MAGIC, i + 1)
        if len(chunk) < SCAN_CHUNK:
            return None
        pos += len(chunk) - (len(BLOCK_MAGIC) - 1)


def _decode_records(data: bytes) -> list:
    out = []
    o, n = 0, len(data)
    while o < n:
        if o + REC_HEAD.size > n:
            raise _CorruptBlock("Datensatzkopf abgeschnitten")
        rtype, ln = REC_HEAD.unpack_from(data, o)
        o += REC_HEAD.size
        if o + ln > n:
            raise _CorruptBlock("Datensatz laenger als Block")
        out.append(_decode(rtype, data, o, ln))
        o += ln
    return out


def _decode(rtype: int, data: bytes, o: int, ln: int) -> Event:
    if rtype in (REC_DEPTH, REC_TRADE, REC_BBO):
        if ln < EVENT.size:
            raise _CorruptBlock(f"Datensatz Typ {rtype} zu kurz")
        flags, recv, atas, p, v = EVENT.unpack_from(data, o)
        inexact = bool(flags & FLAG_INEXACT)
        if rtype == REC_DEPTH:
            return Depth(recv, atas, "A" if flags & 1 else "B", p, v, CHANGE.get((flags >> 1) & 7, "unknown"),
                         bool(flags & FLAG_BATCH_END), inexact)
        if rtype == REC_TRADE:
            return Trade(recv, atas, TRADE_SIDE.get(flags & 3, "U"), p, v, bool(flags & FLAG_BATCH_END), inexact)
        return Bbo(recv, atas, "A" if flags & 1 else "B", p, v, inexact)
    if rtype == REC_SNAPSHOT:
        if ln < SNAP.size:
            raise _CorruptBlock("Snapshot zu kurz")
        reason, flags, recv, atas, nb, na, mismatch = SNAP.unpack_from(data, o)
        start = o + SNAP.size
        if ln < SNAP.size + LEVEL.size * (nb + na):
            raise _CorruptBlock("Snapshot-Ebenen fehlen")
        bids = tuple(LEVEL.iter_unpack(data[start:start + LEVEL.size * nb]))
        asks = tuple(LEVEL.iter_unpack(data[start + LEVEL.size * nb:start + LEVEL.size * (nb + na)]))
        return Snapshot(recv, atas, SNAPSHOT_REASON.get(reason, f"unknown_{reason}"), bool(flags & SNAP_UNAVAILABLE),
                        bool(flags & SNAP_DUPLICATES), bool(flags & FLAG_INEXACT), mismatch, bids, asks)
    if rtype == REC_GAP:
        if ln < GAP.size:
            raise _CorruptBlock("Luecke zu kurz")
        reason, recv, since, dropped = GAP.unpack_from(data, o)
        return Gap(recv, GAP_REASON.get(reason, f"unknown_{reason}"), since, dropped)
    if rtype == REC_HEARTBEAT:
        if ln < HEART.size:
            raise _CorruptBlock("Lebenszeichen zu kurz")
        return Heartbeat(*HEART.unpack_from(data, o))
    return Unknown(rtype, ln)   # neuer Datensatztyp: ueberspringen, zaehlen


# --------------------------------------------------------------------------------------------- Mehrere Dateien


def list_files(paths: Union[str, Iterable[str]]) -> list:
    """Dateien (*.fobdepth, *.fobdepth.part) aus Dateien/Ordnern (rekursiv), zeitlich sortiert nach Dateiname."""
    if isinstance(paths, (str, os.PathLike)):
        paths = [paths]
    out = []
    for p in paths:
        p = os.fspath(p)
        if os.path.isdir(p):
            for d, _dirs, files in os.walk(p):
                out += [os.path.join(d, x) for x in files if x.endswith(".fobdepth") or x.endswith(".fobdepth.part")]
        else:
            out.append(p)
    return sorted(out, key=lambda x: (os.path.basename(x), x))


def _headers(files: list) -> list:
    """(Pfad, Kopf) je Datei; unlesbarer Kopf -> None (wird an der jeweiligen Stelle fail closed behandelt)."""
    out = []
    for path in files:
        try:
            out.append((path, DepthReader(path).header))
        except (DepthFormatError, OSError, ValueError):
            out.append((path, None))
    return out


def _single_contract(heads: list) -> None:
    contracts = sorted({h.get("contract") for _p, h in heads if h and h.get("contract")})
    if len(contracts) > 1:
        raise ValueError(f"mehrere Kontrakte gemischt ({', '.join(contracts)}): bitte genau einen Kontrakt-Ordner angeben")


def _gap_ticks(header: dict) -> int:
    try:
        seconds = float(header.get("gapSeconds") or DEFAULT_GAP_SECONDS)
    except (TypeError, ValueError):
        seconds = DEFAULT_GAP_SECONDS
    return int(seconds * 10_000_000)


def replay(paths, until: Union[int, datetime, str, None] = None, book: Optional[Book] = None) -> Iterator[tuple]:
    """(Ereignis, Buch nach dem Ereignis) fuer alle Dateien der Reihe nach. Das Buch-Objekt wird fortgeschrieben (``copy()``
    zum Festhalten). Jede Datei beginnt mit einem Snapshot; an Dateigrenzen ist das Buch bis dahin ungueltig.
    Nur vorwaerts: eine Luecke wird erst mit ihrem GAP-Datensatz sichtbar (``since`` = Beginn, rueckwirkend).
    Mehrere Kontrakte in einem Aufruf -> ValueError."""
    stop = None if until is None else to_ticks(until)
    book = book if book is not None else Book()
    files = list_files(paths)
    _single_contract(_headers(files))
    for path in files:
        book.invalidate()
        for ev in DepthReader(path).events():
            if stop is not None and ev.recv and ev.recv > stop:
                return
            book.apply(ev)
            yield ev, book


def book_at(paths, t: Union[int, datetime, str]) -> Book:
    """Buch nach allen Ereignissen mit recv <= t, fail closed. Liest die letzte Datei, die vor t beginnt (jede Datei startet
    mit Snapshot). ``valid`` ist zusaetzlich False, wenn
      - seit dem letzten Orderbuch-Datensatz (DEPTH/SNAPSHOT) vor t mehr als ``gapSeconds`` vergangen sind
        (z. B. Aufnahme endete vor t), oder
      - die Vorausschau bis zum naechsten DEPTH- oder GAP-Datensatz (auch in Folgedateien) eine Luecke findet, die t
        einschliesst (GAP mit since < t; since 0 = Beginn unbekannt), einen beschaedigten Block oder eine unlesbare Folgedatei.
    Der Inhalt bleibt in diesen Faellen der zuletzt bekannte Stand (zur Diagnose). Mehrere Kontrakte -> ValueError."""
    stop = to_ticks(t)
    files = list_files(paths)
    heads = _headers(files)
    _single_contract(heads)
    idx = None
    for i, (_path, h) in enumerate(heads):
        if h is None:
            continue
        try:
            created = to_ticks(h.get("createdUtc") or 0)
        except (TypeError, ValueError, AttributeError):
            continue
        if created <= stop:
            idx = i
    book = Book()
    if idx is None:
        return book
    first = DepthReader(files[idx])
    events = first.events()
    try:
        last_book = 0
        rest: Iterator[Event] = iter(())
        for ev in events:
            if ev.recv and ev.recv > stop:
                rest = itertools.chain((ev,), events)
                break
            book.apply(ev)
            if isinstance(ev, (Depth, Snapshot)):
                last_book = ev.recv
        if book.valid and (stop - last_book > _gap_ticks(first.header)
                           or _gap_reported_later(stop, rest, files[idx + 1:], book.recv)):
            book.invalidate()
    finally:
        events.close()
    return book


def _gap_reported_later(stop: int, rest: Iterator[Event], later: list, last_seen: int) -> bool:
    """Vorausschau ab t bis zum naechsten DEPTH- oder GAP-Datensatz. True = t liegt in einer erst danach gemeldeten Luecke
    (since < t; since 0 = Beginn unbekannt, gilt ab dem letzten gelesenen Datensatz), ein Block ist beschaedigt oder eine
    Folgedatei unlesbar. DEPTH ohne vorherige Luecke = Buch lief durch."""
    def look(events: Iterator[Event]) -> Optional[bool]:
        nonlocal last_seen
        for ev in events:
            if isinstance(ev, Gap):
                if ev.reason == "corrupt_block":
                    return True
                return (ev.since if ev.since > 0 else last_seen) < stop
            if isinstance(ev, Depth):
                return False
            last_seen = max(last_seen, ev.recv)
        return None

    verdict = look(rest)
    if verdict is not None:
        return verdict
    for path in later:
        try:
            events = DepthReader(path).events()
        except (DepthFormatError, OSError, ValueError):
            return True
        try:
            verdict = look(events)
        finally:
            events.close()
        if verdict is not None:
            return verdict
    return False


def summarize(paths) -> dict:
    """Zusammenfassung ueber Dateien: Anzahlen, Luecken, Snapshots, Ebenen, Kreuzungen, Probleme, Qualitaet."""
    counts: dict = {}
    gaps: dict = {}
    snaps: dict = {}
    first = last = 0
    max_bid = max_ask = unavailable = mismatched = crossed = truncated = 0
    problems: list = []
    headers: list = []
    book = Book()
    files = list_files(paths)
    for path in files:
        r = DepthReader(path)
        headers.append(r.header)
        book.invalidate()
        for ev in r.events():
            counts[ev.kind] = counts.get(ev.kind, 0) + 1
            book.apply(ev)
            if ev.recv:
                first = ev.recv if not first else min(first, ev.recv)
                last = max(last, ev.recv)
            if isinstance(ev, Gap):
                gaps[ev.reason] = gaps.get(ev.reason, 0) + 1
            elif isinstance(ev, Snapshot):
                snaps[ev.reason] = snaps.get(ev.reason, 0) + 1
                if ev.unavailable:
                    unavailable += 1
                else:
                    max_bid, max_ask = max(max_bid, len(ev.bids)), max(max_ask, len(ev.asks))
                if ev.mismatch > 0:
                    mismatched += 1
            elif isinstance(ev, Depth) and ev.batch_end and book.valid and book.crossed():
                crossed += 1
        truncated += int(r.truncated_tail)
        problems += [f"{os.path.basename(path)}: {p}" for p in r.problems]
    h0 = headers[0] if headers else {}
    modes = sorted({h.get("mode", "?") for h in headers})
    if max_bid >= 2 and max_ask >= 2:
        quality = "multi_level"
    elif snaps:
        quality = "insufficient"
    else:
        quality = "unknown"
    return {
        "files": len(files),
        "contracts": sorted({h.get("contract") for h in headers if h.get("contract")}),
        "instrument": h0.get("instrument"), "contract": h0.get("contract"), "exchange": h0.get("exchange"),
        "tickSize": h0.get("tickSize"), "modes": modes,
        "firstRecvUtc": _iso(first), "lastRecvUtc": _iso(last),
        "counts": counts, "gaps": gaps, "snapshots": snaps,
        "maxSnapshotLevels": {"bid": max_bid, "ask": max_ask},
        "snapshotsWithoutBook": unavailable, "snapshotsWithMismatch": mismatched, "crossedAfterBatch": crossed,
        "truncatedFiles": truncated, "problems": problems,
        "depthQuality": quality,
        "real": quality == "multi_level" and modes == ["live"],
    }


def _event_json(ev: Event) -> dict:
    d = {"kind": ev.kind}
    for k, v in ev.__dict__.items():
        d[k] = [list(x) for x in v] if isinstance(v, tuple) else v
    if getattr(ev, "recv", 0):
        d["recvUtc"] = _iso(ev.recv)
    return d


def main(argv: Optional[list] = None) -> int:
    ap = argparse.ArgumentParser(description="FOB-Depth-Dateien lesen (fob-depth-1)")
    ap.add_argument("paths", nargs="+")
    ap.add_argument("--book-at", help="Buch zu diesem Zeitpunkt (ISO, UTC)")
    ap.add_argument("--levels", type=int, default=10)
    ap.add_argument("--events", type=int, help="erste N Ereignisse als JSON-Zeilen")
    a = ap.parse_args(argv)
    try:
        if a.book_at:
            print(json.dumps(book_at(a.paths, a.book_at).to_dict(a.levels), indent=2))
        elif a.events:
            for i, (ev, _b) in enumerate(replay(a.paths)):
                if i >= a.events:
                    break
                print(json.dumps(_event_json(ev)))
        else:
            print(json.dumps(summarize(a.paths), indent=2))
    except (ValueError, OSError) as ex:     # DepthFormatError ist ein ValueError
        print(f"Fehler: {ex}", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
