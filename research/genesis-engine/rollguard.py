"""Kontraktwechsel im Endlos-Kontrakt (MNQ.CONT / ES.CONT) aus den Daten bestimmen - fuer kontraktgleiche Vortageswerte.

Warum (Audit 2026-12-25): Die Tagesdateien enthalten unbereinigte Preise des jeweiligen Frontmonats. Am Wechseltag springt
der Preis an der Sitzungsgrenze um den Rollaufschlag (MNQ/ES 2022-09..2024: +0,9..+1,35 %, 2019..2022-06 nahe 0).
Vortageswerte (Hoch/Tief/Schluss, Value Area, HVN), Vorwochenprofile und mehrtaegige Schlusskurs-Mittel mischen sonst zwei
Kontraktmonate. Die Kalender-Rollmarke im Manifest (evidence.rollDay) liegt meist richtig, im Dezember 2023/2024 aber einen
Handelstag zu frueh (MNQ: Marke 2023-12-11, Sprung +1,28 % erst 2023-12-12).

Regel: Kandidat = Tag mit Kalender-Rollmarke. Wechseltag = Kandidat oder folgender Handelstag, je nachdem, wo der Sprung an
der Sitzungsgrenze |ln(Open / Schluss des Vortags)| groesser ist - sofern er >= JUMP_MIN ist. Sonst bleibt der Kandidat
(Aufschlag nahe 0: Wechsel nicht messbar, Vermischung praktisch folgenlos). Ein Wechseltag gehoert zum NEUEN Kontrakt.

Nur Lesen (Manifeste, keine Tickdaten); aendert keine Daten. Genutzt von Studie 25 (prev_ok).

Reservierte Zeitraeume (Review 2026-12-25): Gelesen werden nur Manifeste bis einschliesslich GUARD_UNTIL (Standard: Ende DEV
2024-06-30). VAL/FINAL/CMP/FWD werden nicht geoeffnet; Tage danach sind unbekannt -> same_contract False (fail closed). Eine
Studie mit Freigabe fuer spaetere Daten uebergibt 'until' ausdruecklich. Hinweis: Ob der Wechsel am Markierungstag oder am
Folgetag liegt, entscheidet die Eroeffnung des Folgetags. Live ist das gleichwertig zur bekannten Kontraktkennung.
"""
from __future__ import annotations

import json
import math
import os

ROOT = os.environ.get("FOB_TICKDB", "A:/FOB-Data/TickDB-Continuous")
JUMP_MIN = 0.003                      # 0,3 %: deutlich ueber normalen Spruengen ueber die einstuendige Pause (meist < 0,1 %)
GUARD_UNTIL = "2024-06-30"            # letzter lesbarer Tag (Ende DEV); reservierte Zeitraeume bleiben zu

_cache: dict[tuple[str, str, str], dict] = {}


def session_rows(instr: str, root: str | None = None, until: str | None = None) -> list[tuple[str, float, float, bool]]:
    """(Tag, Eroeffnung, Schluss, Kalender-Rollmarke) aller Tage mit Kursdaten bis einschliesslich until (Standard GUARD_UNTIL),
    aufsteigend. Spaetere Manifeste werden nicht geoeffnet."""
    lim = until or GUARD_UNTIL
    base = os.path.join(root or ROOT, instr, f"{instr}.CONT")
    rows = []
    if not os.path.isdir(base):
        return rows
    for y in sorted(os.listdir(base)):
        yd = os.path.join(base, y)
        if not os.path.isdir(yd) or (y.isdigit() and y > lim[:4]):
            continue
        for fn in sorted(os.listdir(yd)):
            if not fn.endswith(".manifest.json") or fn[:-len(".manifest.json")] > lim:
                continue
            with open(os.path.join(yd, fn), encoding="utf-8") as fh:
                m = json.load(fh)
            o = m.get("ohlc") or {}
            if o.get("open") and o.get("close"):
                rows.append((fn[:-len(".manifest.json")], float(o["open"]), float(o["close"]),
                             bool((m.get("evidence") or {}).get("rollDay"))))
    return rows


def switch_days_from_rows(rows: list[tuple[str, float, float, bool]], jump_min: float = JUMP_MIN) -> list[str]:
    """Wechseltage nach der Modulregel (siehe Kopf). rows aufsteigend nach Tag."""
    gap = {}
    for a, b in zip(rows, rows[1:]):
        gap[b[0]] = abs(math.log(b[1] / a[2])) if a[2] > 0 and b[1] > 0 else 0.0
    out = []
    for i, r in enumerate(rows):
        if not r[3]:
            continue
        cand = r[0]
        nxt = rows[i + 1][0] if i + 1 < len(rows) else None
        g0, g1 = gap.get(cand, 0.0), gap.get(nxt, 0.0) if nxt else 0.0
        out.append(nxt if (nxt and g1 > g0 and g1 >= jump_min) else cand)
    return out


def _info(instr: str, root: str | None, until: str | None = None) -> dict:
    key = (instr, os.path.abspath(root or ROOT), until or GUARD_UNTIL)
    if key not in _cache:
        rows = session_rows(instr, root, until)
        sw = set(switch_days_from_rows(rows))
        seg, cur = {}, 0
        for r in rows:
            if r[0] in sw:
                cur += 1
            seg[r[0]] = cur
        _cache[key] = {"switch": sorted(sw), "seg": seg}
    return _cache[key]


def switch_days(instr: str, root: str | None = None, until: str | None = None) -> list[str]:
    return list(_info(instr, root, until)["switch"])


def same_contract(instr: str, a: str, b: str, root: str | None = None, until: str | None = None) -> bool:
    """True, wenn beide Tage im selben Kontraktabschnitt liegen. Unbekannte Tage (auch nach until) -> False (fail closed)."""
    seg = _info(instr, root, until)["seg"]
    return a in seg and b in seg and seg[a] == seg[b]


def same_contract_days(instr: str, day: str, days: list[str], root: str | None = None, until: str | None = None) -> list[str]:
    """Nur die Tage aus 'days', die im selben Kontraktabschnitt wie 'day' liegen (z. B. fuer SMA20 der Vortagesschluesse)."""
    return [d for d in days if same_contract(instr, d, day, root, until)]


def clear_cache() -> None:
    _cache.clear()
