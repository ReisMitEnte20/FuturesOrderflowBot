"""Offline-Pruefer fuer FOB-Depth-Dateien (fob-depth-1): Reihenfolge, Snapshots, Uhren, Vollstaendigkeit, Qualitaetsstufen.

Nur Standardbibliothek, laeuft mit ``python -I``. Liest ueber depth_reader Block fuer Block (nie die ganze Datei), veraendert nichts,
startet nichts, ruft keine ATAS-Schnittstelle auf. Gedacht fuer eigene Testdateien (depth_testfiles.py) und spaeter fuer echte
Recorder-Dateien. Gibt keine Preise aus, nur Anzahlen, Zeiten und Ebenenzahlen.

Qualitaetsstufen (fail closed, jede setzt die vorige voraus):
  erkannt              Kopf lesbar, mindestens ein Snapshot mit Buch und mindestens eine Orderbuch-Aenderung.
  zeitlich_verwendbar  recv nie rueckwaerts; ATAS-Zeit in DEPTH/TRADE nie fehlend und je Strom nie rueckwaerts; keine beschaedigten
                       Bloecke; jede Luecke mit since <= recv; kein Paket unterbrochen oder offen; jede Datei beginnt mit Snapshot.
  auswertbar           zusaetzlich: >= 2 Ebenen je Seite in mindestens MIN_TWO_SIDED_SHARE der Snapshots mit Buch; keine einseitigen,
                       leeren, unvollstaendigen, unsortierten oder gekreuzten Snapshots; keine negativen Mengen; kein gekreuztes Buch
                       nach Paketende; keine Aenderung ohne gueltiges Buch; keine Spiegel-Abweichung laut Recorder; mindestens eine
                       pruefbare Strecke Snapshot -> Snapshot, und jede rekonstruiert exakt.
  real                 nur Modus "live" UND auswertbar. Wiedergabe oder unbekannter Modus: immer False.

    python -I depth_check.py <datei|ordner> [...]     Bericht (JSON). Exitcode 0 = gelesen (Stufe steht im Bericht), 2 = abgelehnt
"""
from __future__ import annotations

import argparse
import json
import os
import sys
from typing import Optional

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import depth_reader as dr  # noqa: E402

MIN_TWO_SIDED_SHARE = 0.95
LEVELS = ("unlesbar", "nicht_erkannt", "erkannt", "zeitlich_verwendbar", "auswertbar")
_SAMPLE_MAX = 200_000


def _pct(xs: list, q: float):
    if not xs:
        return None
    s = sorted(xs)
    return s[min(len(s) - 1, int(round(q * (len(s) - 1))))]


def in_replay_folder(path: str) -> bool:
    parts = os.path.normpath(os.path.abspath(path)).split(os.sep)
    return any(p.endswith("_replay") for p in parts[:-1])


def _same_book(book: dr.Book, snap: dr.Snapshot) -> bool:
    """Rekonstruiertes Buch == Snapshot im Preisbereich des Snapshots (tiefere Ebenen ausserhalb zaehlen nicht)."""
    if snap.bids:
        lo = min(p for p, _ in snap.bids)
        if {p: v for p, v in book.bids.items() if p >= lo} != dict(snap.bids):
            return False
    elif book.bids:
        return False
    if snap.asks:
        hi = max(p for p, _ in snap.asks)
        if {p: v for p, v in book.asks.items() if p <= hi} != dict(snap.asks):
            return False
    elif book.asks:
        return False
    return True


class Checker:
    """Prueft den Ereignisstrom einer oder mehrerer Dateien eines Kontrakts (in Dateireihenfolge) und vergibt die Qualitaetsstufe."""

    def __init__(self) -> None:
        self.book = dr.Book()
        self.files: list = []
        self.unreadable: list = []
        self.modes: set = set()
        self.contracts: set = set()
        self.tick_e8: Optional[int] = None
        self.n = {"depth": 0, "trade": 0, "bbo": 0, "snapshot": 0, "gap": 0, "heartbeat": 0, "unknown": 0}
        self.seq = {"recvBackwards": 0, "recvBackMaxMs": 0.0, "depthWithoutBook": 0, "snapshotInsidePacket": 0,
                    "packetInterleaved": 0, "tradePacketInterleaved": 0, "packetUnclosed": 0, "packetUnclosedAtTruncation": 0,
                    "filesWithoutLeadingSnapshot": 0, "deleteUnknown": 0, "depthPackets": 0}
        self.clock = {s: {"missing": 0, "backwards": 0, "backMaxMs": 0.0} for s in ("depth", "trade", "bbo")}
        self.snap = {"withBook": 0, "withoutBook": 0, "duplicatesFlag": 0, "recorderMismatch": 0, "empty": 0, "oneSided": 0,
                     "unsorted": 0, "nonPositiveLevel": 0, "crossed": 0, "offTick": 0, "twoSidedMulti": 0, "incomplete": 0}
        self.bid_levels: list = []
        self.ask_levels: list = []
        self.depth = {"negativeVolume": 0, "crossedAfterBatch": 0, "inexact": 0}
        self.gaps = {"byReason": {}, "sinceAfterRecv": 0, "sinceUnknown": 0, "maxSeconds": 0.0, "totalSeconds": 0.0,
                     "withoutFollowingSnapshot": 0}
        self.rebuild_s: list = []
        self.hb = {"checked": 0, "mismatch": 0, "unchecked": 0}
        self.recon = {"checked": 0, "matched": 0, "matchedAfterPacket": 0, "mismatched": 0, "skipped": 0, "firstMismatchRecvUtc": None}
        self.problems: list = []
        self.corrupt_blocks = 0
        self.truncated_files = 0
        self.part_files = 0
        self.replay_outside_folder = 0
        self.live_in_replay_folder = 0
        self.bytes = 0
        self.first_recv = self.last_recv = 0
        self.atas_minus_recv_ms: list = []
        # Laufzustand
        self._last_recv = 0
        self._last_atas = {"depth": 0, "trade": 0, "bbo": 0}
        self._open_depth = False
        self._open_trade = False
        self._hb_depth = self._hb_trade = 0
        self._hb_ok = False
        self._gap_open_recv: Optional[int] = None
        self._ref_clean = False
        self._cmp: Optional[tuple] = None          # (Snapshot, Buch davor), wartet auf das folgende Paket
        self._file_snapshot = False
        self._file_flagged = False
        self._prev_head: Optional[dict] = None
        self._mode: Optional[str] = None

    # ------------------------------------------------------------------ Dateien
    def start_file(self, path: str, header: dict, size: int) -> None:
        mode = header.get("mode", "unknown")
        self.modes.add(mode)
        self._mode = mode
        if header.get("contract"):
            self.contracts.add(header["contract"])
        tick = header.get("tickSize")
        try:
            if tick:
                self.tick_e8 = int(round(float(tick) * dr.SCALE))
        except (TypeError, ValueError):
            pass
        if mode != "live" and not in_replay_folder(path):
            self.replay_outside_folder += 1
        if mode == "live" and in_replay_folder(path):
            self.live_in_replay_folder += 1
        if path.endswith(".part"):
            self.part_files += 1
        self.bytes += size
        prev = self._prev_head
        continuous = (prev is not None and prev.get("session") is not None and prev.get("session") == header.get("session")
                      and isinstance(prev.get("fileSeq"), int) and header.get("fileSeq") == prev["fileSeq"] + 1)
        if not continuous:                          # neue Sitzung oder Luecke in der Dateifolge: Buch und Vergleich zuruecksetzen
            self.book.invalidate()
            self._ref_clean = False
            self._cmp = None
            self._hb_ok = False                     # Heartbeat-Zaehler erst nach Recorder-Start/naechstem Heartbeat pruefbar
            self._open_depth = self._open_trade = False
        self._prev_head = header
        self._file_snapshot = False
        self._file_flagged = False
        self.files.append({"file": os.path.basename(path), "mode": mode, "bytes": size})

    def end_file(self, reader: dr.DepthReader, complete: bool = True) -> None:
        """``complete=False``: Lesen wurde absichtlich vorher beendet (Zeitfenster) - offene Pakete zaehlen dann nicht."""
        if complete:
            for attr in ("_open_depth", "_open_trade"):
                if getattr(self, attr):
                    key = "packetUnclosedAtTruncation" if reader.truncated_tail else "packetUnclosed"
                    self.seq[key] += 1
                    setattr(self, attr, False)
            if self._cmp is not None:
                self._finish_cmp(None, truncated=reader.truncated_tail)
        f = self.files[-1]
        f.update({"truncatedTail": reader.truncated_tail, "blocks": reader.blocks, "records": reader.records,
                  "problems": len(reader.problems)})
        self.truncated_files += int(reader.truncated_tail)
        self.corrupt_blocks += len(reader.problems)
        self.snap["incomplete"] += sum(1 for p in reader.problems if "Snapshot" in p)
        self.problems += [f"{f['file']}: {p}" for p in reader.problems]
        self.n["unknown"] += reader.unknown_records

    # ------------------------------------------------------------------ Ereignisse
    def feed(self, ev) -> None:
        kind = ev.kind
        if kind == "unknown":
            return
        if self._open_depth and kind != "depth":
            self.seq["snapshotInsidePacket" if kind == "snapshot" else "packetInterleaved"] += 1
            self._open_depth = False
        if self._open_trade and kind != "trade":
            self.seq["tradePacketInterleaved"] += 1
            self._open_trade = False
        if ev.recv:
            if self._last_recv and ev.recv < self._last_recv:
                self.seq["recvBackwards"] += 1
                self.seq["recvBackMaxMs"] = max(self.seq["recvBackMaxMs"], (self._last_recv - ev.recv) / 10_000)
            self._last_recv = max(self._last_recv, ev.recv)
            self.first_recv = ev.recv if not self.first_recv else min(self.first_recv, ev.recv)
            self.last_recv = max(self.last_recv, ev.recv)
        if kind in ("depth", "trade", "bbo"):
            self._clock(kind, ev)
        getattr(self, "_" + kind)(ev)

    def _clock(self, stream: str, ev) -> None:
        c = self.clock[stream]
        if ev.atas <= 0:
            c["missing"] += 1
            return
        last = self._last_atas[stream]
        if last and ev.atas < last:
            c["backwards"] += 1
            c["backMaxMs"] = max(c["backMaxMs"], (last - ev.atas) / 10_000)
        self._last_atas[stream] = max(last, ev.atas)
        if self._mode == "live" and len(self.atas_minus_recv_ms) < _SAMPLE_MAX:
            self.atas_minus_recv_ms.append((ev.atas - ev.recv) / 10_000)

    def _depth(self, ev: dr.Depth) -> None:
        self.n["depth"] += 1
        self._hb_depth += 1
        if not self._file_snapshot and not self._file_flagged:
            self.seq["filesWithoutLeadingSnapshot"] += 1
            self._file_flagged = True
        if ev.volume_e8 < 0:
            self.depth["negativeVolume"] += 1
        if ev.change == "delete_unknown":
            self.seq["deleteUnknown"] += 1
        if ev.inexact:
            self.depth["inexact"] += 1
        if not self.book.valid:
            self.seq["depthWithoutBook"] += 1
        self.book.apply(ev)
        if self._cmp is not None:
            self._cmp[1].apply(ev)
        self._open_depth = not ev.batch_end
        if ev.batch_end:
            self.seq["depthPackets"] += 1
            if self.book.valid and self.book.crossed():
                self.depth["crossedAfterBatch"] += 1
            if self._cmp is not None:
                self._finish_cmp(self._cmp[1])

    def _trade(self, ev: dr.Trade) -> None:
        self.n["trade"] += 1
        self._hb_trade += 1
        self._open_trade = not ev.batch_end
        if self._cmp is not None:
            self._finish_cmp(None)

    def _bbo(self, ev: dr.Bbo) -> None:
        self.n["bbo"] += 1
        if self._cmp is not None:
            self._finish_cmp(None)

    def _snapshot(self, ev: dr.Snapshot) -> None:
        self.n["snapshot"] += 1
        self._file_snapshot = True
        if self._cmp is not None:
            self._finish_cmp(None)
        s = self.snap
        if ev.duplicates:
            s["duplicatesFlag"] += 1
        if ev.mismatch > 0:
            s["recorderMismatch"] += 1
        if ev.unavailable:
            s["withoutBook"] += 1
        else:
            nb, na = len(ev.bids), len(ev.asks)
            if nb == 0 and na == 0:
                s["empty"] += 1
            else:
                s["withBook"] += 1
                self.bid_levels.append(nb)
                self.ask_levels.append(na)
                if nb == 0 or na == 0:
                    s["oneSided"] += 1
                if nb >= 2 and na >= 2:
                    s["twoSidedMulti"] += 1
                bp = [p for p, _ in ev.bids]
                ap = [p for p, _ in ev.asks]
                if any(nxt >= prev for prev, nxt in zip(bp, bp[1:])) or any(nxt <= prev for prev, nxt in zip(ap, ap[1:])):
                    s["unsorted"] += 1
                if any(v <= 0 for _, v in ev.bids + ev.asks):
                    s["nonPositiveLevel"] += 1
                if bp and ap and max(bp) >= min(ap):
                    s["crossed"] += 1
                if self.tick_e8 and any(p % self.tick_e8 for p in bp + ap):
                    s["offTick"] += 1
        if self._ref_clean and self.book.valid and not ev.unavailable and (ev.bids or ev.asks):
            if _same_book(self.book, ev):
                self.recon["checked"] += 1
                self.recon["matched"] += 1
            else:
                self._cmp = (ev, self.book.copy())   # ATAS kann das folgende Paket schon im Snapshot haben: erst danach entscheiden
        self.book.apply(ev)
        if self.book.valid:
            self._ref_clean = True
            if self._gap_open_recv is not None:
                self.rebuild_s.append((ev.recv - self._gap_open_recv) / 1e7)
                self._gap_open_recv = None

    def _finish_cmp(self, book_after: Optional[dr.Book], truncated: bool = False) -> None:
        snap, _ = self._cmp
        self._cmp = None
        if book_after is not None and _same_book(book_after, snap):
            self.recon["checked"] += 1
            self.recon["matchedAfterPacket"] += 1
        elif truncated:
            self.recon["skipped"] += 1
        else:
            self.recon["checked"] += 1
            self.recon["mismatched"] += 1
            if self.recon["firstMismatchRecvUtc"] is None:
                self.recon["firstMismatchRecvUtc"] = dr._iso(snap.recv)

    def _gap(self, ev: dr.Gap) -> None:
        self.n["gap"] += 1
        g = self.gaps
        g["byReason"][ev.reason] = g["byReason"].get(ev.reason, 0) + 1
        if self._cmp is not None:
            self._cmp = None
            self.recon["skipped"] += 1
        if ev.reason == "recorder_start":
            self._hb_ok = True
            self._hb_depth = self._hb_trade = 0
        elif ev.reason != "corrupt_block":
            if ev.since and ev.since > ev.recv:
                g["sinceAfterRecv"] += 1
            elif not ev.since:
                g["sinceUnknown"] += 1
            else:
                sec = (ev.recv - ev.since) / 1e7
                g["maxSeconds"] = max(g["maxSeconds"], sec)
                g["totalSeconds"] += sec
        if self._gap_open_recv is not None:
            g["withoutFollowingSnapshot"] += 1
        self._gap_open_recv = ev.recv
        self._ref_clean = False
        self.book.apply(ev)

    def _heartbeat(self, ev: dr.Heartbeat) -> None:
        self.n["heartbeat"] += 1
        if self._hb_ok:
            self.hb["checked"] += 1
            if ev.depth_count != self._hb_depth or ev.trade_count != self._hb_trade:
                self.hb["mismatch"] += 1
        else:
            self.hb["unchecked"] += 1
        self._hb_ok = True
        self._hb_depth = self._hb_trade = 0

    # ------------------------------------------------------------------ Ergebnis
    def report(self) -> dict:
        if self._gap_open_recv is not None:
            self.gaps["withoutFollowingSnapshot"] += 1
            self._gap_open_recv = None
        max_b = max(self.bid_levels, default=0)
        max_a = max(self.ask_levels, default=0)
        if max_b >= 2 and max_a >= 2:
            depth_quality = "multi_level"
        elif self.n["snapshot"]:
            depth_quality = "insufficient"
        else:
            depth_quality = "unknown"
        share = self.snap["twoSidedMulti"] / self.snap["withBook"] if self.snap["withBook"] else 0.0
        r_detect, r_time, r_eval = [], [], []
        if not self.files:
            r_detect.append("keine lesbare Datei")
        if self.snap["withBook"] < 1:
            r_detect.append("kein Snapshot mit Buch")
        if self.n["depth"] < 1:
            r_detect.append("keine Orderbuch-Aenderung")
        sq, ck = self.seq, self.clock
        _add(r_time, sq["recvBackwards"], "recv laeuft rueckwaerts")
        _add(r_time, ck["depth"]["missing"] + ck["trade"]["missing"], "ATAS-Zeit fehlt (DEPTH/TRADE)")
        _add(r_time, ck["depth"]["backwards"] + ck["trade"]["backwards"], "ATAS-Zeit je Strom rueckwaerts (DEPTH/TRADE)")
        _add(r_time, self.corrupt_blocks, "beschaedigte Bloecke")
        _add(r_time, self.gaps["sinceAfterRecv"], "Luecke mit since nach recv")
        _add(r_time, sq["snapshotInsidePacket"], "Snapshot mitten im Paket")
        _add(r_time, sq["packetInterleaved"] + sq["tradePacketInterleaved"], "Paket durch anderen Datensatz unterbrochen")
        _add(r_time, sq["packetUnclosed"], "Paket ohne Paket-Ende")
        _add(r_time, sq["filesWithoutLeadingSnapshot"], "Datei beginnt ohne Snapshot")
        if depth_quality != "multi_level":
            r_eval.append("hoechstens 1 Ebene je Seite (insufficient)" if depth_quality == "insufficient" else "Tiefe unbekannt")
        if self.snap["withBook"] and share < MIN_TWO_SIDED_SHARE:
            r_eval.append(f"beidseitig mehrstufig nur {share:.1%} der Snapshots (Minimum {MIN_TWO_SIDED_SHARE:.0%})")
        s = self.snap
        _add(r_eval, s["oneSided"], "einseitige Snapshots (fehlende Seite)")
        _add(r_eval, s["empty"], "leere Snapshots ohne Kennzeichen")
        _add(r_eval, s["incomplete"], "unvollstaendige Snapshots")
        _add(r_eval, s["unsorted"], "unsortierte Snapshots")
        _add(r_eval, s["nonPositiveLevel"], "Snapshot-Ebene mit Menge <= 0")
        _add(r_eval, s["crossed"], "gekreuzte Snapshots")
        _add(r_eval, s["recorderMismatch"], "Recorder meldet Spiegel-Abweichung")
        _add(r_eval, self.depth["negativeVolume"], "negative Mengen")
        _add(r_eval, self.depth["crossedAfterBatch"], "gekreuztes Buch nach Paketende")
        _add(r_eval, sq["depthWithoutBook"], "Aenderungen ohne gueltiges Buch")
        if self.recon["checked"] == 0:
            r_eval.append("keine pruefbare Strecke Snapshot -> Snapshot")
        _add(r_eval, self.recon["mismatched"], "Aenderungen fuehren nicht zum naechsten Snapshot")
        if not self.files:
            level = "unlesbar"
        elif r_detect:
            level = "nicht_erkannt"
        elif r_time:
            level = "erkannt"
        elif r_eval:
            level = "zeitlich_verwendbar"
        else:
            level = "auswertbar"
        real = level == "auswertbar" and self.modes == {"live"}
        warn = []
        _add(warn, self.hb["mismatch"], "Heartbeat-Zaehler passen nicht")
        _add(warn, sq["deleteUnknown"], "Loeschen unbekannter Ebenen")
        _add(warn, s["duplicatesFlag"], "Snapshots mit doppelten Preisen")
        _add(warn, s["offTick"], "Preise ausserhalb des Tick-Rasters")
        _add(warn, s["withoutBook"], "Snapshots ohne Buch von ATAS")
        _add(warn, self.truncated_files, "abgeschnittene Dateien (lesbar bis zum letzten vollstaendigen Block)")
        _add(warn, sq["packetUnclosedAtTruncation"], "offenes Paket am abgeschnittenen Ende")
        _add(warn, self.part_files, "Dateien noch .part (laufend oder nach Absturz)")
        _add(warn, self.replay_outside_folder, "Wiedergabe-/unbekannter Modus ausserhalb eines *_replay-Ordners")
        _add(warn, self.live_in_replay_folder, "Live-Datei in einem *_replay-Ordner")
        _add(warn, self.clock["bbo"]["backwards"] + self.clock["bbo"]["missing"], "BBO-Zeit fehlt oder rueckwaerts")
        return {
            "tool": "depth_check", "level": level, "real": real,
            "realReason": ("live und auswertbar" if real else
                           "Wiedergabe oder unbekannter Modus ist nie real" if self.modes - {"live"} else "nicht auswertbar"),
            "reasons": {"erkannt": r_detect, "zeitlich_verwendbar": r_time, "auswertbar": r_eval}, "warnings": warn,
            "modes": sorted(self.modes), "contracts": sorted(self.contracts), "files": self.files, "unreadable": self.unreadable,
            "bytes": self.bytes, "firstRecvUtc": dr._iso(self.first_recv), "lastRecvUtc": dr._iso(self.last_recv),
            "counts": self.n, "sequence": self.seq, "clock": self.clock,
            "atasMinusRecvMs": ({"n": len(self.atas_minus_recv_ms), "p5": _pct(self.atas_minus_recv_ms, 0.05),
                                 "p50": _pct(self.atas_minus_recv_ms, 0.5), "p95": _pct(self.atas_minus_recv_ms, 0.95)}
                                if self.atas_minus_recv_ms else None),
            "snapshots": self.snap | {"twoSidedMultiShare": round(share, 4), "depthQuality": depth_quality,
                                      "bidLevels": _dist(self.bid_levels), "askLevels": _dist(self.ask_levels)},
            "depth": self.depth, "gaps": self.gaps | {"rebuildSeconds": _dist(self.rebuild_s)}, "heartbeats": self.hb,
            "reconstruction": self.recon, "corruptBlocks": self.corrupt_blocks, "problems": self.problems[:20],
        }


def _add(lst: list, n: int, text: str) -> None:
    if n:
        lst.append(f"{text} ({n})")


def _dist(xs: list) -> Optional[dict]:
    if not xs:
        return None
    return {"n": len(xs), "min": min(xs), "p50": _pct(xs, 0.5), "max": max(xs)}


def check(paths) -> dict:
    """Alle Dateien (Datei/Ordner) eines Kontrakts der Reihe nach pruefen. Gemischte Kontrakte oder gemischte Modi: ValueError."""
    files = dr.list_files(paths)
    heads = dr._headers(files)
    dr._single_contract(heads)
    modes = {h.get("mode", "unknown") for _p, h in heads if h}
    if "live" in modes and len(modes) > 1:
        raise ValueError(f"Live- und Wiedergabe-/unbekannte Dateien gemischt ({', '.join(sorted(modes))}): getrennt pruefen")
    c = Checker()
    for path, head in heads:
        if head is None:
            c.unreadable.append(os.path.basename(path))
            continue
        try:
            r = dr.DepthReader(path)
        except (dr.DepthFormatError, OSError, ValueError) as ex:
            c.unreadable.append(f"{os.path.basename(path)}: {ex}")
            continue
        c.start_file(path, head, os.path.getsize(path))
        for ev in r.events():
            c.feed(ev)
        c.end_file(r)
    return c.report()


def main(argv: Optional[list] = None) -> int:
    ap = argparse.ArgumentParser(description="Offline-Pruefer fuer fob-depth-1-Dateien (nur lesend)")
    ap.add_argument("paths", nargs="+")
    a = ap.parse_args(argv)
    try:
        rep = check(a.paths)
    except ValueError as ex:
        print(json.dumps({"tool": "depth_check", "refused": str(ex)}, ensure_ascii=False))
        return 2
    print(json.dumps(rep, ensure_ascii=False, indent=1))
    return 0 if rep["level"] != "unlesbar" else 2


if __name__ == "__main__":
    sys.exit(main())
