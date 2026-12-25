"""Lueckenmaske: PARTIAL-Tage trotzdem nutzen, nur die Ausfallzeiten umgehen (Nutzerentscheidung 2026-12-25, MNQ und ES).

Hintergrund (docs/genesis/PARTIAL_TAGE_ANALYSE_2026-12-25.md): Die PARTIAL-Luecken sind fehlende Trades in der ATAS-Historie
(MNQ zweimal identisch geladen; in MNQ und ES an 12 Tagen auf die Sekunde gleich; keine CME-Stoerung bekannt), keine
Handelspausen. Der Rest dieser Tage ist vollstaendig. Statt den ganzen Tag zu verwerfen, werden nur die Ausfallzeiten gesperrt.

Regeln (fuer kuenftige, vorregistrierte Studien; eingefrorene Studien nutzen unveraendert xmarket.good_days):
1. Nutzbar sind COMPLETE*-Tage und PARTIAL-Tage, deren Gruende ausschliesslich Luecken sind (NY-Kernzeit-Luecke, innere
   Luecke, spaeter Start, fruehes Ende, Quellkappung). Jeder andere Grund (Zeitruecklaeufe, Recorder-Drops, Trades ohne
   Aggressorseite, Kontrakt/Datentyp unbelegt, ...) -> Tag nicht nutzbar (fail closed). Ebenso, wenn die Lueckenliste im
   Manifest gekuerzt ist oder ein PARTIAL-Tag keinen Grund nennt.
2. Maske = alle im Manifest gelisteten Luecken (> 60 s in der NY-Kernzeit, > 120 s ueberall) plus Sitzungsraender > 120 s,
   an jedem nutzbaren Tag, gleich welcher Status (gleicher Massstab fuer alle Tage).
3. Keine Einstiege in einer Luecke und bis POST_PAD_S danach (keine nachgeholten Signale nach Datenluecken). Keine Sperre
   VOR einer Luecke - das waere Wissen aus der Zukunft.
4. Eine Position, die beim Beginn einer Luecke offen ist, gilt als zum Stop geschlossen (schlechtester Fall): Ausstieg zum
   schlechteren Preis aus Stop und erstem Preis nach der Luecke, dazu der normale Schlupf; Zeit = Lueckenende. Unbekannter
   Stop -> Anfangsstop. Eine Luecke kann so nie Gewinn erzeugen.
5. Zwei Maerkte (MNQ + ES): Tage, die in beiden nutzbar sind; Maske = Vereinigung der Luecken beider Maerkte.
6. Reservierte Zeitraeume werden nicht geoeffnet: gelesen werden nur Manifeste bis einschliesslich until (Standard
   rollguard.GUARD_UNTIL = Ende DEV); spaetere Tage werden still abgeschnitten.
Es werden keine Trades erfunden und nichts aus dem anderen Markt aufgefuellt; gelesen werden nur Manifeste (kein Parquet).
"""
from __future__ import annotations

import json
import os
import re
from dataclasses import dataclass
from datetime import datetime, timezone

import numpy as np

import bars1m
import rollguard

GUARD_UNTIL = rollguard.GUARD_UNTIL
POST_PAD_S = 300                       # Sperre nach einer Luecke (Protokoll darf laenger waehlen, nie kuerzer als 0)
EDGE_S = 120                           # Sitzungsrand ohne Trade > 2 min -> Luecke (wie GAP_FLAG_SECONDS der Data Engine)
GOOD = ("COMPLETE_SINGLE_SOURCE", "COMPLETE", "COMPLETE_THIN_MARKET", "COMPLETE_VERIFIED")
MASKABLE = tuple(re.compile(p) for p in (
    r"^\d+ Luecke\(n\) > \d+ s in der New-York-Kernzeit",
    r"^erster Trade [\d.]+ s nach Sitzungsbeginn",
    r"^letzter Trade [\d.]+ s vor Sitzungsende",
    r"^innere Luecke [\d.]+ s",
    r"^\d+ Stunde\(n\) mit exakt k\*\d+ Trades und fruehem Ende",
    r"^Hinweis",
))


@dataclass(frozen=True, order=True)
class Hole:
    start_ns: int
    end_ns: int
    kind: str = "gap"

    @property
    def seconds(self) -> float:
        return (self.end_ns - self.start_ns) / 1e9


def _ns(ts: str) -> int:
    base, _, frac = ts.rstrip("Z").partition(".")
    t = datetime.fromisoformat(base).replace(tzinfo=timezone.utc)
    return int(t.timestamp()) * 1_000_000_000 + int((frac + "000000000")[:9])


def merge(holes) -> list[Hole]:
    """Ueberlappende oder aneinanderstossende Luecken vereinigen (sortiert)."""
    out: list[Hole] = []
    for h in sorted(holes):
        if out and h.start_ns <= out[-1].end_ns:
            last = out[-1]
            kinds = "+".join(sorted(set(last.kind.split("+")) | set(h.kind.split("+"))))
            out[-1] = Hole(last.start_ns, max(last.end_ns, h.end_ns), kinds)
        else:
            out.append(h)
    return out


def day_mask(m: dict | None) -> list[Hole] | None:
    """Luecken eines Tages (leer = keine) oder None, wenn der Tag nicht nutzbar ist."""
    if not m:
        return None
    st = m.get("status") or (m.get("qa") or {}).get("status")
    if st not in GOOD and st != "PARTIAL":
        return None
    if st == "PARTIAL":
        why = m.get("statusReasons") or []
        if not why or not all(any(p.match(w) for p in MASKABLE) for w in why):
            return None
    rth, big = m.get("rthGaps") or [], m.get("gapsOver120s") or []
    if len(rth) < (m.get("rthGapCount") or 0) or len(big) < (m.get("gapsOver120sCount") or 0):
        return None                                                   # gekuerzte Liste: nicht alle Luecken bekannt
    holes = [Hole(_ns(g["fromUtc"]), _ns(g["toUtc"]), kind) for kind, lst in (("rth", rth), ("gap", big)) for g in lst]
    sess = m.get("session") or {}
    if (m.get("startGapSeconds") or 0) > EDGE_S:
        if not (sess.get("startUtc") and m.get("firstTradeUtc")):
            return None
        holes.append(Hole(_ns(sess["startUtc"]), _ns(m["firstTradeUtc"]), "start"))
    if (m.get("endGapSeconds") or 0) > EDGE_S:
        if not (sess.get("endUtc") and m.get("lastTradeUtc")):
            return None
        holes.append(Hole(_ns(m["lastTradeUtc"]), _ns(sess["endUtc"]), "end"))
    return merge(holes)


def usable_days(instr: str, start: str, end: str, root: str | None = None, until: str | None = None) -> dict[str, list[Hole]]:
    """{Tag: Luecken} aller nutzbaren Tage in [start, min(end, until)]; Manifeste nach until werden nicht geoeffnet."""
    end = min(end, until or GUARD_UNTIL)
    base = os.path.join(root or bars1m.ROOT, instr, f"{instr}.CONT")
    out: dict[str, list[Hole]] = {}
    if not os.path.isdir(base) or start > end:
        return out
    for y in sorted(os.listdir(base)):
        yd = os.path.join(base, y)
        if not os.path.isdir(yd) or not (start[:4] <= y <= end[:4]):
            continue
        for fn in sorted(os.listdir(yd)):
            if not fn.endswith(".parquet"):
                continue
            d = fn[:-8]
            mp = os.path.join(yd, f"{d}.manifest.json")
            if not (start <= d <= end) or not os.path.exists(mp):
                continue
            with open(mp, encoding="utf-8") as fh:
                holes = day_mask(json.load(fh))
            if holes is not None:
                out[d] = holes
    return out


def common_usable_days(instrs, start: str, end: str, root: str | None = None,
                       until: str | None = None) -> dict[str, list[Hole]]:
    """Tage, die in allen Maerkten nutzbar sind; Luecken = Vereinigung ueber alle Maerkte."""
    per = [usable_days(i, start, end, root, until) for i in instrs]
    if not per:
        return {}
    days = set(per[0]).intersection(*per[1:])
    return {d: merge([h for p in per for h in p[d]]) for d in sorted(days)}


def entry_allowed(holes: list[Hole], t_ns: int, post_pad_s: float = POST_PAD_S) -> bool:
    pad = int(post_pad_s * 1e9)
    return not any(h.start_ns <= t_ns <= h.end_ns + pad for h in holes)


def entry_allowed_array(holes: list[Hole], ts_ns: np.ndarray, post_pad_s: float = POST_PAD_S) -> np.ndarray:
    t = np.asarray(ts_ns, dtype=np.int64)
    ok = np.ones(t.shape, dtype=bool)
    pad = int(post_pad_s * 1e9)
    for h in holes:
        ok &= ~((t >= h.start_ns) & (t <= h.end_ns + pad))
    return ok


def first_hole_while_open(holes: list[Hole], entry_ns: int, exit_ns: int) -> Hole | None:
    """Erste Luecke, die beginnt, waehrend die Position offen ist (Einstieg < Lueckenbeginn < Ausstieg)."""
    return next((h for h in sorted(holes) if entry_ns < h.start_ns < exit_ns), None)


def hole_exit_price(side: int, stop_price: float, first_after_price: float, slippage_ticks: float, tick: float) -> float:
    """Schlechtester Ausstieg einer ueber eine Luecke offenen Position: schlechterer Preis aus Stop und erstem Preis nach
    der Luecke, dazu Schlupf. side = +1 Long, -1 Short."""
    if side not in (1, -1):
        raise ValueError("side muss +1 (Long) oder -1 (Short) sein")
    worse = min(stop_price, first_after_price) if side == 1 else max(stop_price, first_after_price)
    return worse - side * slippage_ticks * tick


def summary(days: dict[str, list[Hole]], good: set[str] | None = None) -> dict:
    """Zaehlung fuer Berichte: Tage, davon mit Maske, zusaetzlich gegenueber 'good', gesperrte Sekunden."""
    masked = {d: h for d, h in days.items() if h}
    return {"days": len(days), "daysWithMask": len(masked),
            "extraVsGood": len(set(days) - good) if good is not None else None,
            "maskedSeconds": round(sum(x.seconds for h in masked.values() for x in h), 1)}
