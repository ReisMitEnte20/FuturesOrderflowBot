"""Eigene fob-depth-1-Testdateien aus Ereignissen im Format der ATAS-Indikator-API (nur synthetisch, nur fuer Pruefungen).

Bildet den Schreibweg des C#-Recorders nach (research/atas-depth-recorder/DepthRecorderCore.cs, README "Format fob-depth-1"):
  MarketDepthsChanged(Liste MarketDataArg) -> ein Paket DEPTH mit gleicher recv; das letzte traegt Paket-Ende; Mengen absolut,
                                              0 = Ebene entfernt; Aenderungsart aus dem eigenen Spiegel
  GetMarketDepthSnapshot()                 -> SNAPSHOT, steht VOR den Aenderungen seines Pakets
  OnNewTrades(Liste)                       -> TRADE (Aggressor aus Direction: Between 0, Buy 1, Sell 2), letztes mit Paket-Ende
  OnBestBidAskChanged(MarketDataArg)       -> BBO
  Heartbeat                                -> Anzahl DEPTH/TRADE seit dem letzten Heartbeat
Erfindet keine Marktdaten: Werte kommen vom Aufrufer oder aus der deterministischen Kunstsitzung ``write_session``.
Fehler lassen sich gezielt einbauen (``raw``, ``bad_snapshot``, ``truncate``), damit depth_check sie nachweislich erkennt.
Keine ATAS-Aktion, kein Netzwerk, nur Standardbibliothek.

    python -I depth_testfiles.py <leerer-ordner>     legt einen kleinen Satz guter und fehlerhafter Testdateien an
"""
from __future__ import annotations

import json
import os
import struct
import sys
import zlib
from dataclasses import dataclass
from datetime import datetime, timezone
from decimal import Decimal

SCALE = 100_000_000
MS = 10_000                      # 1 ms in .NET-Ticks
SEC = 10_000_000
EPOCH_TICKS = 621_355_968_000_000_000
BID, ASK, TRADE = 0, 1, 2        # MarketDataType
BETWEEN, BUY, SELL = 0, 1, 2     # TradeDirection


@dataclass(frozen=True)
class Arg:
    """Wie ATAS ``MarketDataArg``: DataType, Price, Volume, Time (.NET-Ticks UTC), Direction."""
    data_type: int
    price: float
    volume: float
    time: int
    direction: int = BETWEEN


def e8(x) -> int:
    v = Decimal(str(x)) * SCALE
    if v != v.to_integral_value():
        raise ValueError(f"{x} ist nicht exakt als Ganzzahl x 1e8 darstellbar")
    return int(v)


def ticks(iso: str) -> int:
    """'2023-03-15T14:30:00Z' -> .NET-Ticks."""
    d = datetime.strptime(iso, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)
    return EPOCH_TICKS + int((d - datetime(1970, 1, 1, tzinfo=timezone.utc)).total_seconds()) * SEC


class ApiRecorder:
    """Schreibt eine fob-depth-1-Datei aus API-foermigen Ereignissen. Bloecke entstehen bei ``flush`` (wie der Recorder je Sekunde)."""

    def __init__(self, path: str, *, mode: str = "live", contract: str = "MNQH7", tick: float = 0.25, compress: bool = False,
                 gap_seconds: float = 30, playback: tuple | None = None, trading_day: str | None = None, session: str = "S1",
                 file_seq: int = 1, header: dict | None = None) -> None:
        h = {"format": "fob-depth-1", "recorder": "depth_testfiles (synthetisch)", "instrument": contract, "contract": contract,
             "exchange": "CME", "tickSize": tick, "mode": mode, "gapSeconds": gap_seconds, "snapshotMinutes": 5,
             "rotation": "hour", "session": session, "fileSeq": file_seq}
        if playback:
            h["playbackFromUtc"], h["playbackToUtc"] = playback
        if trading_day:
            h["tradingDay"] = trading_day
        if header:
            h.update(header)
        self.header = h
        os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
        self.path = path
        self.f = open(path, "wb")
        self.compress = compress
        self.buf = bytearray()
        self.count = 0
        self.mirror = {BID: {}, ASK: {}}
        self.hb_depth = self.hb_trades = 0
        raw = json.dumps(h).encode("utf-8")
        self.f.write(struct.pack("<8sHHI", b"FOBDEPTH", 1, 0, len(raw)) + raw + struct.pack("<I", zlib.crc32(raw)))

    # ------------------------------------------------------------------ Rohzugang (Fehler gezielt einbauen)
    def raw(self, rtype: int, body: bytes) -> None:
        self.buf += struct.pack("<BI", rtype, len(body)) + body
        self.count += 1

    def raw_event(self, rtype: int, flags: int, recv: int, atas: int, price, volume) -> None:
        self.raw(rtype, struct.pack("<Bqqqq", flags, recv, atas, e8(price), e8(volume)))

    # ------------------------------------------------------------------ ATAS-Wege
    def snapshot(self, recv: int, atas: int, levels: list, reason: int = 2, unavailable: bool = False, mismatch: int = -1) -> None:
        bids = sorted(((e8(a.price), e8(a.volume)) for a in levels if a.data_type == BID), reverse=True)
        asks = sorted((e8(a.price), e8(a.volume)) for a in levels if a.data_type == ASK)
        body = struct.pack("<BBqqIIi", reason, 1 if unavailable else 0, recv, atas, len(bids), len(asks), mismatch)
        body += b"".join(struct.pack("<qq", p, v) for p, v in bids + asks)
        self.raw(0x10, body)
        if not unavailable:
            self.mirror = {BID: dict(bids), ASK: dict(asks)}

    def depths(self, recv: int, args: list, snapshot: list | None = None, snapshot_reason: int = 2) -> None:
        """Ein MarketDepthsChanged-Aufruf. ``snapshot`` = GetMarketDepthSnapshot() davor (steht vor den Aenderungen)."""
        if snapshot is not None:
            self.snapshot(recv, args[0].time if args else recv, snapshot, snapshot_reason)
        for n, a in enumerate(args):
            side = self.mirror[a.data_type]
            p, v = e8(a.price), e8(a.volume)
            if v <= 0:
                change = 3 if p in side else 5
                side.pop(p, None)
            elif p not in side:
                change = 1
                side[p] = v
            elif side[p] == v:
                change = 4
            else:
                change = 2
                side[p] = v
            flags = (1 if a.data_type == ASK else 0) | (change << 1) | (0x10 if n == len(args) - 1 else 0)
            self.raw_event(1, flags, recv, a.time, a.price, a.volume)
        self.hb_depth += len(args)

    def trades(self, recv: int, args: list) -> None:
        for n, a in enumerate(args):
            self.raw_event(2, (a.direction & 3) | (0x10 if n == len(args) - 1 else 0), recv, a.time, a.price, a.volume)
        self.hb_trades += len(args)

    def bbo(self, recv: int, a: Arg) -> None:
        self.raw_event(3, 1 if a.data_type == ASK else 0, recv, a.time, a.price, a.volume)

    def gap(self, recv: int, reason: int, since: int = 0, dropped: int = 0) -> None:
        self.raw(0x20, struct.pack("<Bqqq", reason, recv, since, dropped))

    def heartbeat(self, recv: int, atas: int, depth_count: int | None = None, trade_count: int | None = None) -> None:
        d = self.hb_depth if depth_count is None else depth_count
        t = self.hb_trades if trade_count is None else trade_count
        self.raw(0x30, struct.pack("<qqIIII", recv, atas, len(self.mirror[BID]), len(self.mirror[ASK]), d, t))
        self.hb_depth = self.hb_trades = 0

    def bad_snapshot(self, recv: int, atas: int, bids: list, asks: list, claim_bids: int | None = None,
                     claim_asks: int | None = None, reason: int = 2) -> None:
        """Snapshot mit frei waehlbarer Reihenfolge und behaupteter Ebenenzahl (Negativtests)."""
        nb = len(bids) if claim_bids is None else claim_bids
        na = len(asks) if claim_asks is None else claim_asks
        body = struct.pack("<BBqqIIi", reason, 0, recv, atas, nb, na, -1)
        body += b"".join(struct.pack("<qq", e8(p), e8(v)) for p, v in list(bids) + list(asks))
        self.raw(0x10, body)

    # ------------------------------------------------------------------ Bloecke
    def flush(self) -> None:
        if not self.buf:
            return
        raw = bytes(self.buf)
        codec, stored = 0, raw
        if self.compress:
            c = zlib.compressobj(6, zlib.DEFLATED, -15)
            stored, codec = c.compress(raw) + c.flush(), 1
        head = struct.pack("<4sBBHIIII", b"FBLK", codec, 0, 0, len(stored), len(raw), self.count, 0)
        crc = zlib.crc32(stored, zlib.crc32(head[4:20]))
        self.f.write(head[:20] + struct.pack("<I", crc) + stored)
        self.buf.clear()
        self.count = 0

    def close(self) -> None:
        self.flush()
        self.f.close()


def truncate(path: str, cut_bytes: int) -> None:
    """Datei am Ende um ``cut_bytes`` kuerzen (Absturz/abgebrochene Kopie)."""
    size = os.path.getsize(path)
    with open(path, "r+b") as f:
        f.truncate(max(0, size - cut_bytes))


def book_levels(bids: dict, asks: dict, t: int) -> list:
    return [Arg(BID, p / SCALE, v / SCALE, t) for p, v in bids.items()] + [Arg(ASK, p / SCALE, v / SCALE, t) for p, v in asks.items()]


def write_session(path: str, *, recv0: int, atas0: int, minutes: float = 11.0, speed: float = 1.0, levels: int = 5,
                  mode: str = "live", contract: str = "MNQH7", tick: float = 0.25, best_bid: float = 15000.00,
                  packet_ms: int = 100, trade_every: int = 3, heartbeat_s: float = 5.0, snapshot_min: float = 5.0,
                  gap_seconds: float = 30.0, pause: tuple | None = None, market_gap: tuple | None = None,
                  drop_packet: int | None = None, compress: bool = False, trading_day: str | None = None,
                  playback: tuple | None = None, latency_ms: float = 1.0) -> dict:
    """Gleichmaessige, deterministische Kunstsitzung im Recorder-Schreibweg.

    Alle ``packet_ms`` Marktzeit ein Paket (eine Bid- und eine Ask-Menge aendern sich, alle 40 Pakete verschiebt sich das Buch um
    einen Tick), jedes ``trade_every``-te Paket ein Trade, Heartbeats und periodische Snapshots nach PC-Zeit (wie der Recorder).
    ``speed`` = Marktzeit je PC-Zeit (10 = 10x Wiedergabe). ``pause=(ab_minute_markt, sekunden_pc)``: PC-Zeit laeuft weiter,
    Marktzeit steht (Wiedergabe angehalten). ``market_gap=(ab_minute_markt, sekunden_markt)``: Marktzeit springt ohne Daten.
    ``drop_packet=n``: Paket n wird nicht geschrieben, das wahre Buch aendert sich trotzdem (verlorenes Paket).
    Recorder-Luecke (GAP + Snapshot) wie in DepthRecorderCore: mehr als ``gap_seconds`` PC-Zeit ohne Orderbuch-Aenderung."""
    t_e8 = e8(tick)
    bb = e8(best_bid)
    bids = {bb - k * t_e8: e8(5 + k) for k in range(levels)}
    asks = {bb + (k + 1) * t_e8: e8(6 + k) for k in range(levels)}
    rec = ApiRecorder(path, mode=mode, contract=contract, tick=tick, compress=compress, gap_seconds=gap_seconds,
                      trading_day=trading_day, playback=playback)
    lat = int(latency_ms * MS)
    rec.gap(recv0, 1)                                                                     # Recorder-Start
    rec.snapshot(recv0, atas0, book_levels(bids, asks, atas0), reason=1)
    n_packets = int(minutes * 60_000 / packet_ms)
    recv_shift = 0                                                                        # aufgelaufene Pause (PC-Zeit)
    atas_shift = 0                                                                        # aufgelaufene Marktluecke
    last_depth_recv = recv0
    last_hb = recv0
    last_snap = recv0
    paused = jumped = False
    written = 0
    for n in range(1, n_packets + 1):
        m_off = n * packet_ms * MS                                                        # Marktzeit seit Start (ohne Luecke)
        if market_gap and not jumped and m_off >= market_gap[0] * 60 * SEC:
            atas_shift += int(market_gap[1] * SEC)
            jumped = True
        if pause and not paused and m_off >= pause[0] * 60 * SEC:
            recv_shift += int(pause[1] * SEC)
            paused = True
        atas = atas0 + m_off + atas_shift
        recv = recv0 + int((m_off + atas_shift) / speed) + recv_shift + lat
        # Aenderungen dieses Pakets am wahren Buch
        changes = []
        if n % 40 == 0:                                                                   # Verschiebung um einen Tick nach oben
            nb = max(bids) + t_e8
            changes += [Arg(ASK, nb / SCALE, 0, atas), Arg(BID, nb / SCALE, 4, atas),
                        Arg(ASK, (max(asks) + t_e8) / SCALE, 7, atas), Arg(BID, min(bids) / SCALE, 0, atas)]
        else:
            k = n % levels
            bp = sorted(bids, reverse=True)[k]
            ap = sorted(asks)[k]
            changes += [Arg(BID, bp / SCALE, (n % 9) + 1, atas), Arg(ASK, ap / SCALE, (n % 7) + 2, atas)]
        before = (dict(bids), dict(asks))                                                 # Buch vor diesem Paket
        for a in changes:
            side = bids if a.data_type == BID else asks
            if a.volume == 0:
                side.pop(e8(a.price), None)
            else:
                side[e8(a.price)] = e8(a.volume)
        if drop_packet is not None and n == drop_packet:
            continue
        # Recorder: Luecke nach PC-Zeit, dann Snapshot vor diesem Paket
        snap = None
        snap_reason = 2
        if recv - last_depth_recv > gap_seconds * SEC:
            rec.gap(recv, 2, since=last_depth_recv)
            snap, snap_reason = True, 3
        elif recv - last_snap >= snapshot_min * 60 * SEC:
            snap = True
        if snap:
            # GetMarketDepthSnapshot() liefert hier das Buch VOR diesem Paket (Snapshot steht vor den Aenderungen)
            rec.snapshot(recv, atas, book_levels(*before, atas), reason=snap_reason)
            last_snap = recv
        rec.depths(recv, changes)
        written += 1
        last_depth_recv = recv
        if n % trade_every == 0:
            bp, ap = max(bids), min(asks)
            side = BUY if (n // trade_every) % 2 else SELL
            rec.trades(recv, [Arg(TRADE, (ap if side == BUY else bp) / SCALE, 1 + n % 3, atas, side)])
        if recv - last_hb >= heartbeat_s * SEC:
            rec.heartbeat(recv, atas)
            last_hb = recv
            rec.flush()
    rec.close()
    return {"packets": n_packets, "written": written, "lastRecv": recv, "lastAtas": atas}


def make_demo_set(out: str) -> list:
    """Kleiner Satz eigener Testdateien fuer Handlaeufe von depth_check (gut, Wiedergabe, Fehlerfaelle)."""
    if os.path.exists(out) and os.listdir(out):
        raise SystemExit(f"{out} ist nicht leer - bitte einen leeren Ordner angeben")
    r0, a0 = ticks("2026-12-28T15:00:00Z"), ticks("2023-03-15T14:30:00Z")
    made = []
    p = os.path.join(out, "MNQH7", "2026-12-28", "MNQH7_live_gut.fobdepth")
    write_session(p, recv0=r0, atas0=r0 - MS, minutes=11)
    made.append(p)
    p = os.path.join(out, "MNQH3_replay", "2026-12-28", "MNQH3_replay_10x.fobdepth")
    write_session(p, recv0=r0, atas0=a0, minutes=11, speed=10, mode="replay", contract="MNQH3", trading_day="2026-12-28",
                  snapshot_min=0.1)
    made.append(p)
    p = os.path.join(out, "MNQH3_1ebene_replay", "2026-12-28", "MNQH3_replay_1ebene.fobdepth")
    write_session(p, recv0=r0, atas0=a0, minutes=11, speed=10, levels=1, mode="replay", contract="MNQH3", snapshot_min=0.1)
    made.append(p)
    p = os.path.join(out, "MNQH7_abgeschnitten", "MNQH7_abgeschnitten.fobdepth.part")
    write_session(p, recv0=r0, atas0=r0 - MS, minutes=3)
    truncate(p, 7)
    made.append(p)
    return made


def main(argv: list | None = None) -> int:
    args = sys.argv[1:] if argv is None else argv
    if len(args) != 1:
        print(__doc__)
        return 2
    for p in make_demo_set(args[0]):
        print(p)
    return 0


if __name__ == "__main__":
    sys.exit(main())
