"""Adaptive Orderflow Feature Engine – streng kausal (nur Vergangenheit und aktuelle, abgeschlossene Kerze).

Alle Features werden je abgeschlossener 4RxV-Kerze berechnet. Normierungen nutzen ausschliesslich
  * ein rollierendes Fenster der letzten N abgeschlossenen Kerzen (innerhalb des Tages und ueber Vortage) und
  * Tageszeit-Profile, die NUR aus abgeschlossenen Vortagen gebaut werden (update_day() erst nach Tagesende).
Keine Tagesgesamtwerte vor Tagesende, keine nachtraeglich bestimmten Regime, keine Zukunftswerte.

Feature-Liste (Direktive 03): relDeltaStrength, deltaPctile, deltaZ, relVolume, todRelVolume, relTradeFreq,
relAggressorIntensity, relPriceImpact, absorptionEff, momAccel, volNormMom, clusterVolPctile (adaptive Volumencluster),
footprintImbalanceRel, exhaustion, pullbackDepthRel; volNormStopDist ueber vol_norm_stop().
Fixe Vergleichsschwellen (fuer den fairen Vergleich adaptiv vs. fix) liefert fixed_view().
"""
from __future__ import annotations

import math
from bisect import bisect_left, insort
from collections import deque

TOD_BUCKET_MIN = 30


class Rolling:
    """Rollierendes Fenster mit Mittel, Std und Perzentil (sortierte Liste, O(log n) Einfuegen)."""

    def __init__(self, n: int):
        self.n = n; self.q = deque(); self.sorted = []; self.s = 0.0; self.s2 = 0.0

    def push(self, x: float) -> None:
        self.q.append(x); insort(self.sorted, x); self.s += x; self.s2 += x * x
        if len(self.q) > self.n:
            y = self.q.popleft(); del self.sorted[bisect_left(self.sorted, y)]; self.s -= y; self.s2 -= y * y

    def ready(self, k: int = 20) -> bool:
        return len(self.q) >= k

    def mean(self) -> float:
        return self.s / len(self.q) if self.q else float("nan")

    def std(self) -> float:
        n = len(self.q)
        if n < 2:
            return float("nan")
        v = (self.s2 - self.s * self.s / n) / (n - 1)
        return math.sqrt(v) if v > 0 else 0.0

    def pctile(self, x: float) -> float:
        """Anteil der Fensterwerte < x (plus halbe Gleichstaende) - ohne x selbst (x ist noch nicht eingefuegt)."""
        n = len(self.sorted)
        if not n:
            return float("nan")
        lo = bisect_left(self.sorted, x); hi = lo
        while hi < n and self.sorted[hi] == x:
            hi += 1
        return (lo + 0.5 * (hi - lo)) / n


class TimeOfDayProfile:
    """Volumen/Trades je Tageszeit-Bucket aus abgeschlossenen Vortagen (Median der letzten `days` Tage)."""

    def __init__(self, days: int = 20):
        self.days = days; self.hist: dict[int, deque] = {}; self.today: dict[int, list[float]] = {}

    @staticmethod
    def bucket(ts_ns: int, utc_offset_min: int = 0) -> int:
        return int(((ts_ns // 60_000_000_000) + utc_offset_min) % 1440) // TOD_BUCKET_MIN

    def observe(self, b: int, vol_rate: float) -> None:          # waehrend des Tages nur sammeln
        self.today.setdefault(b, []).append(vol_rate)

    def update_day(self) -> None:                                 # erst NACH Tagesende in die Historie
        for b, xs in self.today.items():
            d = self.hist.setdefault(b, deque(maxlen=self.days)); d.append(sorted(xs)[len(xs) // 2])
        self.today = {}

    def ref(self, b: int) -> float:
        d = self.hist.get(b)
        if not d or len(d) < 5:
            return float("nan")
        xs = sorted(d); return xs[len(xs) // 2]


def _safe(a: float, b: float) -> float:
    return a / b if b and not math.isnan(b) and b != 0 else float("nan")


class FeatureEngine:
    def __init__(self, window: int = 200, tod_days: int = 20, mom_k: int = 5):
        self.w = window; self.k = mom_k
        self.delta = Rolling(window); self.absdelta = Rolling(window); self.vol = Rolling(window)
        self.rate = Rolling(window); self.aggr = Rolling(window); self.impact = Rolling(window)
        self.absorb = Rolling(window); self.ret = Rolling(window); self.imb = Rolling(window)
        self.tod = TimeOfDayProfile(tod_days)
        self.closes: deque = deque(maxlen=max(3 * mom_k, 50)); self.swing_hi = None; self.swing_lo = None

    def end_of_day(self) -> None:
        """Nach Tagesende aufrufen: Tageszeit-Profil uebernimmt den abgeschlossenen Tag."""
        self.tod.update_day()

    def on_bar(self, bar, tick_value_ticks: float = 1.0) -> dict:
        """bar: rangexv.Bar (abgeschlossen). Gibt Features zurueck, berechnet NUR mit Vergangenheit + dieser Kerze;
        erst danach werden die Fenster aktualisiert (kein Selbstbezug in Perzentilen)."""
        dur_s = max((bar.t_last - bar.t) / 1e9, 1e-3)
        delta = bar.ask - bar.bid; vol = max(bar.v, 1)
        rate = bar.ticks / dur_s
        aggr = abs(delta) / vol                                       # Aggressor-Intensitaet (Einseitigkeit)
        rng = max(bar.h - bar.l, 1)
        move = bar.c - bar.o
        impact = abs(move) / vol                                      # Preiswirkung je Kontrakt
        absorb = vol / rng                                            # Volumen je Tick Spanne (hoch = Absorption)
        imb = _fp_imbalance(bar)
        self.closes.append(bar.c)
        ret = move
        f = {
            "deltaZ": _safe(delta - self.delta.mean(), self.delta.std()) if self.delta.ready() else float("nan"),
            "deltaPctile": self.delta.pctile(delta) if self.delta.ready() else float("nan"),
            "relDeltaStrength": _safe(abs(delta), self.absdelta.mean()) if self.absdelta.ready() else float("nan"),
            "relVolume": _safe(vol, self.vol.mean()) if self.vol.ready() else float("nan"),
            "relTradeFreq": _safe(rate, self.rate.mean()) if self.rate.ready() else float("nan"),
            "relAggressorIntensity": _safe(aggr, self.aggr.mean()) if self.aggr.ready() else float("nan"),
            "relPriceImpact": _safe(impact, self.impact.mean()) if self.impact.ready() else float("nan"),
            "absorptionEff": self.absorb.pctile(absorb) if self.absorb.ready() else float("nan"),
            "clusterVolPctile": self.vol.pctile(vol) if self.vol.ready() else float("nan"),
            "footprintImbalanceRel": self.imb.pctile(imb) if (self.imb.ready() and not math.isnan(imb)) else float("nan"),
        }
        b = TimeOfDayProfile.bucket(bar.t)
        ref = self.tod.ref(b)
        f["todRelVolume"] = _safe(vol / dur_s, ref)
        self.tod.observe(b, vol / dur_s)
        cl = list(self.closes); k = self.k
        if len(cl) > 2 * k:
            m1 = cl[-1] - cl[-1 - k]; m0 = cl[-1 - k] - cl[-1 - 2 * k]
            f["momAccel"] = m1 - m0
            sd = self.ret.std()
            f["volNormMom"] = _safe(m1, sd * math.sqrt(k)) if self.ret.ready() else float("nan")
        else:
            f["momAccel"] = float("nan"); f["volNormMom"] = float("nan")
        # Erschoepfung: hohe relative Aktivitaet bei geringer Preiswirkung in Bewegungsrichtung
        f["exhaustion"] = (f["relVolume"] / f["relPriceImpact"]) if (f["relVolume"] == f["relVolume"] and f["relPriceImpact"]
                                                                     and f["relPriceImpact"] == f["relPriceImpact"]) else float("nan")
        # Pullback-Tiefe relativ zur letzten Bewegung (Swing aus Vergangenheit + aktueller Kerze)
        self.swing_hi = bar.h if self.swing_hi is None else max(self.swing_hi, bar.h)
        self.swing_lo = bar.l if self.swing_lo is None else min(self.swing_lo, bar.l)
        span = self.swing_hi - self.swing_lo
        f["pullbackDepthRel"] = _safe(self.swing_hi - bar.c, span) if span > 0 else float("nan")
        # erst jetzt Fenster aktualisieren
        self.delta.push(delta); self.absdelta.push(abs(delta)); self.vol.push(vol); self.rate.push(rate)
        self.aggr.push(aggr); self.impact.push(impact); self.absorb.push(absorb); self.ret.push(ret)
        if not math.isnan(imb):
            self.imb.push(imb)
        return f

    def vol_norm_stop(self, stop_ticks: float) -> float:
        """Stop-Abstand in Einheiten der typischen Kerzenbewegung (nur Vergangenheit)."""
        return _safe(stop_ticks, self.ret.std()) if self.ret.ready() else float("nan")

    def reset_swing(self) -> None:
        self.swing_hi = None; self.swing_lo = None


def _fp_imbalance(bar) -> float:
    """Diagonale Footprint-Unausgewogenheit (Ask auf Stufe p gegen Bid auf Stufe p-1): Anteil der Stufen mit >= 3:1.
    Ohne Footprint (bar.fp leer) -> NaN (nichts erfinden)."""
    if not bar.fp:
        return float("nan")
    levels = sorted(bar.fp); n = 0; hits = 0
    for i in range(1, len(levels)):
        ask_hi = bar.fp[levels[i]][1]; bid_lo = bar.fp[levels[i - 1]][0]
        if ask_hi + bid_lo == 0:
            continue
        n += 1
        if ask_hi >= 3 * max(bid_lo, 1) or bid_lo >= 3 * max(ask_hi, 1):
            hits += 1
    return hits / n if n else float("nan")


def fixed_view(bar) -> dict:
    """Fixe (nicht adaptive) Rohgroessen fuer den fairen Vergleich mit festen Schwellen."""
    return {"delta": bar.ask - bar.bid, "volume": bar.v, "trades": bar.ticks, "range": bar.h - bar.l,
            "durationS": (bar.t_last - bar.t) / 1e9}
