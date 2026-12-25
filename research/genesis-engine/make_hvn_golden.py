"""Golden-Daten fuer die TypeScript-Portierung im Dashboard (dashboard/src/lib/genesisTrades.ts).

Referenz ist der eingefrorene Python-Code: study14.hvn_zones (FuturesFlow-HVN-Nachbau), study14.HvnState (Periodenschluss,
Scharfschaltung, Verbrauch bei Beruehrung) und profile1d.value_area. Eingaben sind synthetische Zufallsdaten (keine Marktdaten).
Der Node-Test vergleicht die TS-Ergebnisse exakt mit diesen Werten.

Aufruf: python make_hvn_golden.py <ausgabe.json>
"""
import json
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))

import profile1d as p1  # noqa: E402
import study12 as s12  # noqa: E402
import study14 as s14  # noqa: E402

MIN_NS = 60_000_000_000
rng = np.random.default_rng(20261225)


def rand_profile() -> tuple[int, list[int]]:
    """Dichte Preisachse ab lo; 0 = nicht gehandelt (wie HvnState._close: present = gehandelt)."""
    n = int(rng.integers(1, 64))
    kind = int(rng.integers(0, 5))
    x = np.arange(n)
    if kind == 0:
        raw = rng.integers(1, 60, n)
    elif kind == 1:
        raw = np.zeros(n)
        for _ in range(int(rng.integers(1, 4))):
            mu = rng.uniform(0, n); sd = rng.uniform(0.8, max(1.2, n / 5)); amp = rng.uniform(15, 250)
            raw += amp * np.exp(-0.5 * ((x - mu) / sd) ** 2)
        raw = np.round(raw).astype(np.int64) + 1
    elif kind == 2:
        raw = rng.choice([5, 10, 10, 20, 20, 20], n)
    elif kind == 3:
        raw = rng.integers(1, 4, n) * rng.integers(1, 30, n)
    else:
        raw = np.full(n, int(rng.integers(1, 9)))
    raw = raw.astype(np.int64)
    if n > 2 and rng.random() < 0.6:
        holes = rng.random(n) < rng.uniform(0.05, 0.3)
        holes[0] = holes[-1] = False
        raw[holes] = 0
    return int(rng.integers(1000, 80000)), raw.tolist()


def hvn_cases(k: int) -> list[dict]:
    out = []
    for _ in range(k):
        lo, raw = rand_profile()
        r = np.asarray(raw, dtype=np.float64); present = r > 0
        for th in (60, 70, 80):
            z = s14.hvn_zones(lo, r, present, th)
            out.append({"lo": lo, "vol": raw, "thr": th, "zones": [[int(a), int(b), bool(pc)] for a, b, pc in z]})
    return out


def va_cases(k: int) -> list[dict]:
    out = []
    for _ in range(k):
        lo, raw = rand_profile()
        r = np.asarray(raw, dtype=np.int64)
        idx = np.flatnonzero(r > 0)
        va = p1.value_area(lo + idx, r[idx])
        out.append({"lo": lo, "vol": raw, "va": {k2: int(v) for k2, v in va.items()}})
    return out


def minute_rows(t, p, v, s, t0):
    rows = []
    mi = (t - t0) // MIN_NS
    cuts = np.flatnonzero(np.diff(mi)) + 1
    for a, b in zip(np.r_[0, cuts], np.r_[cuts, len(t)]):
        pp = p[a:b]; lo = int(pp.min()); vv = v[a:b].astype(np.float64)
        vol = np.bincount(pp - lo, weights=vv).astype(np.int64)
        buy = np.bincount(pp - lo, weights=np.where(s[a:b] > 0, vv, 0.0), minlength=len(vol)).astype(np.int64)
        rows.append([int(mi[a]), lo, vol.tolist(), buy.tolist(), int(pp[0]), int(pp[-1])])
    return rows


class RecState(s14.HvnState):
    """Wie HvnState, protokolliert aber jede geschlossene Periode und die daraus scharf geschalteten Zonen."""

    def __init__(self):
        super().__init__()
        self.closed = []

    def _close(self, tf, key, prof, day_idx):
        before = {k: len(v) for k, v in self.zones.items()}
        super()._close(tf, key, prof, day_idx)
        for th in (60, 70, 80):
            for z in self.zones[(tf, th)][before[(tf, th)]:]:
                self.closed.append({"tf": tf, "key": int(key), "thr": th, "armedMs": int(z[0] // 1_000_000), "a": int(z[1]), "b": int(z[2])})


def state_case(day: str, start_utc_ns: int, minutes: int) -> dict:
    """Synthetischer Handelstag: Zufallspfad mit Spruengen und Pausen, Volumen 1-12, Aggressor +-1."""
    n = minutes * 40
    gaps = rng.random(n) < 0.002
    dt = rng.exponential(1.5e9, n).astype(np.int64) + np.where(gaps, rng.integers(60, 600, n) * 1_000_000_000, 0)
    t = start_utc_ns + np.cumsum(dt)
    t = t[t < start_utc_ns + minutes * MIN_NS]
    steps = rng.choice([-2, -1, -1, 0, 0, 0, 1, 1, 2], len(t))
    jumps = rng.random(len(t)) < 0.003
    steps = steps + np.where(jumps, rng.integers(-12, 13, len(t)), 0)
    p = 60000 + np.cumsum(steps).astype(np.int64)
    v = rng.integers(1, 13, len(t)).astype(np.int64)
    s = np.where(rng.random(len(t)) < 0.5, 1, -1).astype(np.int64)
    T = s12.Ticks(day, t, p, v, s)
    st = RecState()
    st.feed_day(T, 0)
    remaining = [{"tf": tf, "thr": th, "armedMs": int(z[0] // 1_000_000), "a": int(z[1]), "b": int(z[2])}
                 for (tf, th), zs in st.zones.items() for z in zs]
    t0 = int(t[0] // MIN_NS * MIN_NS)
    return {"day": day, "t0Ms": t0 // 1_000_000, "lastTickMs": int(t[-1] // 1_000_000), "graceMin": s14.HVN_GRACE_MIN,
            "rows": minute_rows(t, p, v, s, t0), "closed": st.closed, "remaining": remaining}


def main(path: str) -> None:
    from batch1m import et_ns
    doc = {
        "source": "study14.hvn_zones / study14.HvnState / profile1d.value_area (synthetische Daten, make_hvn_golden.py)",
        "params": {"drop": s14.HVN_DROP, "minw": s14.HVN_MINW, "gap": s14.HVN_GAP, "graceMin": s14.HVN_GRACE_MIN, "vaFrac": p1.VA_FRAC,
                   "tf": list(s14.HVN_TF)},
        "hvn": hvn_cases(90),
        "va": va_cases(90),
        "state": [state_case("2022-03-15", int(et_ns("2022-03-15", 9, 0)), 300),
                  state_case("2022-11-08", int(et_ns("2022-11-08", 8, 17)), 420)],
    }
    with open(path, "w", encoding="utf-8", newline="\n") as fh:
        json.dump(doc, fh, separators=(",", ":"))
    print(path, os.path.getsize(path), "bytes;", len(doc["hvn"]), "hvn,", len(doc["va"]), "va,",
          [(len(c["closed"]), len(c["remaining"])) for c in doc["state"]])


if __name__ == "__main__":
    main(sys.argv[1])
