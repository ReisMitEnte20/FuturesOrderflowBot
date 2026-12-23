"""4RxV (ATAS „Range XV", Period 4) – exakte Python-Engine nach docs/genesis/RANGEXV_SPEC.md (R1–R14, §3.1).

Unabhaengige Zweitimplementierung zum C#-RangeXvBarBuilder. Eingabe: Trades EINER ATAS-Session in Feed-Reihenfolge
(eine fob-tickdb-2-Tagesdatei = eine CME-Session ab 17:00 CT = ATAS-'ns'). Preise in ganzen Ticks (0,25).

Regeln (Kurzform):
  R1  Raster: p' = floor(p / G) * G, G = scale Ticks (ScaleByLowerValue=true)
  R2  Grenzen: oben = max(O, Oprev) + R, unten = min(O, Oprev) - R (R = 4 * G); Kettenstart: O +- R
  R3  Abschluss nur bei STRIKTER Ueberschreitung
  R5  Close = ueberschrittene Grenze
  R6  Docht reicht bis zum Bruchtrade, dessen Volumen zaehlt NICHT zur alten Kerze
  R7  Open der Folgekerze = gerasterter Preis des Bruchtrades, Start = dessen Zeit
  R8  Preisspruenge: genau ein Abschluss, keine Zwischenkerzen
  R10 Volumen/Bid/Ask/Trades des Bruchtrades gehoeren zur neuen Kerze
  R12 Sessionende: offene Kerze schliesst mit Close = letzter Trade
  R13 Sessionbeginn: die ersten ZWEI Kerzen der Session haben Grenzen +-R um ihr eigenes Open
  R14 Datenluecken innerhalb der Session setzen nichts zurueck
Bid = Volumen mit Verkaeufer-Aggressor, Ask = Kaeufer-Aggressor, Delta = Ask - Bid (ATAS-Konvention).
"""
from __future__ import annotations

from dataclasses import dataclass, field

import numpy as np

PERIOD = 4


@dataclass
class Bar:
    t: int                 # Zeit des ersten Trades (ns UTC)
    o: int                 # alle Preise in Ticks (0,25)
    h: int
    l: int
    c: int
    v: int = 0
    bid: int = 0
    ask: int = 0
    ticks: int = 0
    t_last: int = 0
    closed_by: str = ""    # "up" | "down" | "session_end"
    i0: int = 0            # Index des ersten Trades (Feed-Reihenfolge); Abschluss bekannt bei i0 der Folgekerze
    fp: dict = field(default_factory=dict)

    @property
    def delta(self) -> int:
        return self.ask - self.bid


def build_session(price_ticks, volume, side, ts, scale: int, period: int = PERIOD, footprint: bool = False) -> list[Bar]:
    """Baut die 4RxV-Kette fuer genau eine ATAS-Session. Arrays in Feed-Reihenfolge; side +1 Kaeufer, -1 Verkaeufer."""
    if scale not in (1, 2, 4):
        raise ValueError("scale muss 1, 2 oder 4 sein")
    p_all = (np.asarray(price_ticks, dtype=np.int64) // scale) * scale          # R1 (floor, auch negativ korrekt)
    vol = np.asarray(volume, dtype=np.int64).tolist()
    sd = np.asarray(side, dtype=np.int64).tolist()
    tt = np.asarray(ts, dtype=np.int64).tolist()
    pp = p_all.tolist()
    R = period * scale
    bars: list[Bar] = []
    cur: Bar | None = None
    oprev = None
    direction = 0
    n_sess = 0
    for i in range(len(pp)):
        p = pp[i]
        if cur is not None:
            if direction == 0 or n_sess < 2:                                   # R13 / Kettenstart
                up, dn = cur.o + R, cur.o - R
            elif direction > 0:                                                # R2
                up, dn = cur.o + R, oprev - R
            else:
                up, dn = oprev + R, cur.o - R
            if p > up or p < dn:                                               # R3/R4 strikt
                cur.c = up if p > up else dn                                   # R5
                if p > cur.h: cur.h = p                                        # R6 Docht ohne Volumen
                if p < cur.l: cur.l = p
                cur.closed_by = "up" if p > up else "down"
                direction = (cur.c > cur.o) - (cur.c < cur.o)
                oprev = cur.o; n_sess += 1
                bars.append(cur); cur = None
        if cur is None:                                                        # R7/R8
            cur = Bar(t=tt[i], o=p, h=p, l=p, c=p, i0=i)
        if p > cur.h: cur.h = p
        if p < cur.l: cur.l = p
        cur.c = p; cur.t_last = tt[i]
        v = vol[i]; cur.v += v; cur.ticks += 1                                 # R10
        if sd[i] > 0:
            cur.ask += v
        elif sd[i] < 0:
            cur.bid += v
        if footprint:
            b, a = cur.fp.get(p, (0, 0))
            cur.fp[p] = (b + (v if sd[i] < 0 else 0), a + (v if sd[i] > 0 else 0))
    if cur is not None:                                                        # R12
        cur.closed_by = "session_end"
        bars.append(cur)
    return bars


def build_from_table(tbl, scale: int, footprint: bool = False) -> list[Bar]:
    """fob-tickdb-2-Tabelle (eine Tagesdatei) -> Kerzen. Zeilenreihenfolge = Feed-Reihenfolge der Quelle."""
    return build_session(tbl.column("price_ticks").to_numpy(), tbl.column("volume").to_numpy(),
                         tbl.column("side").fill_null(0).to_numpy(zero_copy_only=False),
                         tbl.column("timestamp_utc").cast("int64").to_numpy(), scale, footprint=footprint)


class RangeXvStream:
    """Inkrementelle 4RxV-Kette (gleiche Regeln wie build_session, Trade fuer Trade).

    push() verarbeitet genau einen Trade und gibt die dadurch abgeschlossene Kerze zurueck (oder None). `cur` ist die
    offene Kerze NACH diesem Trade (nur Werte bis einschliesslich dieses Trades). finish() schliesst am Sessionende (R12).
    Identitaet mit build_session ist per Test abgesichert.
    """

    def __init__(self, scale: int, period: int = PERIOD):
        if scale not in (1, 2, 4):
            raise ValueError("scale muss 1, 2 oder 4 sein")
        self.scale = scale; self.R = period * scale
        self.cur: Bar | None = None; self.oprev = None; self.direction = 0; self.n_sess = 0
        self.closed: list[Bar] = []

    def push(self, i: int, price: int, vol: int, side: int, ts: int) -> Bar | None:
        p = (int(price) // self.scale) * self.scale
        cur = self.cur; done = None
        if cur is not None:
            R = self.R
            if self.direction == 0 or self.n_sess < 2:
                up, dn = cur.o + R, cur.o - R
            elif self.direction > 0:
                up, dn = cur.o + R, self.oprev - R
            else:
                up, dn = self.oprev + R, cur.o - R
            if p > up or p < dn:
                cur.c = up if p > up else dn
                if p > cur.h: cur.h = p
                if p < cur.l: cur.l = p
                cur.closed_by = "up" if p > up else "down"
                self.direction = (cur.c > cur.o) - (cur.c < cur.o)
                self.oprev = cur.o; self.n_sess += 1
                self.closed.append(cur); done = cur; cur = None
        if cur is None:
            cur = Bar(t=ts, o=p, h=p, l=p, c=p, i0=i)
        if p > cur.h: cur.h = p
        if p < cur.l: cur.l = p
        cur.c = p; cur.t_last = ts
        cur.v += vol; cur.ticks += 1
        if side > 0:
            cur.ask += vol
        elif side < 0:
            cur.bid += vol
        self.cur = cur
        return done

    def finish(self) -> Bar | None:
        if self.cur is None:
            return None
        b = self.cur; b.closed_by = "session_end"; self.closed.append(b); self.cur = None
        return b
