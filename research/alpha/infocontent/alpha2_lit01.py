"""ALPHA2-LIT-01 - Montagmorgen-Effekt (Harris 1986) auf MNQ, NY 09:31-10:15 ET.

Eigenstaendige, deterministische Studie nach der Vorregistrierung
F:/FOB-Alpha/runs/ALPHA2-LIT-01/prereg.json (SHA-256 im Report).

Regel (genau wie registriert, keine Varianten):
  - NY-Sessions mit used = 1 und data_gap_day = 0.
  - Entscheidung am Schluss der 1m-Kerze 09:30 ET; SHORT 1 MNQ zum Open der Kerze 09:31 ET (Fill = Open - 1 Tick).
  - Zeit-Exit: Kauf zum Open der Kerze 10:15 ET (Fill = Open + 1 Tick). Kein Stop, kein Ziel.
  - Fehlt eine der Kerzen 09:30 / 09:31 / 10:15 ET, entfaellt der Tag (kein Verschieben).
  - Strategie: Montage. Kontrolle: identischer Short an Dienstag bis Freitag.
  - D = Mittel(net_pts Mo) - Mittel(net_pts Di-Fr); Day-Block-Bootstrap (B = 10000, Seed 13122026).

Aufruf:
  python alpha2_lit01.py --export F:/FOB-Alpha/export-staging/ALPHA_RESEARCH_EXPORT --out F:/FOB-Alpha/runs/ALPHA2-LIT-01
"""
from __future__ import annotations

import argparse
import datetime as dt
import hashlib
import json
from pathlib import Path

import numpy as np
import pandas as pd

SEED = 13122026
B = 10_000
SPLIT = "2026-09-01"
FEE_USD_PER_SIDE = 0.50   # aus prereg.json (Lucid-Profil)
SLIP_TICKS_PER_SIDE = 1   # aus prereg.json
DATA_VERSION = "a43d6e8dba26ad30"


def load_instrument(export: Path) -> tuple[float, float]:
    for p in sorted((export / "config" / "instruments").glob("*.json")):
        d = json.loads(p.read_text(encoding="utf-8"))
        if d.get("symbol") == "MNQ":
            return float(d["tickSize"]), float(d["pointValue"])
    raise FileNotFoundError("MNQ-Instrumentdatei fehlt im Export (config/instruments)")


def build_trades(export: Path, tick: float, pv: float) -> pd.DataFrame:
    s = pd.read_parquet(export / "data" / "sessions.parquet")
    s = s[(s["session"] == "NewYork") & (s["used"] == True) & (s["data_gap_day"] == 0)]  # noqa: E712
    days = set(s["day"].astype(str))
    b = pd.read_parquet(export / "data" / "bars_1m.parquet", columns=["session", "day", "t_open_utc", "open"])
    b = b[(b["session"] == "NewYork") & (b["day"].astype(str).isin(days))].copy()
    b["et"] = b["t_open_utc"].dt.tz_convert("America/New_York").dt.strftime("%H:%M")
    piv = b[b["et"].isin(["09:30", "09:31", "10:15"])].pivot_table(index="day", columns="et", values="open", aggfunc="first")
    rows = []
    for day in sorted(days):
        r = piv.loc[day] if day in piv.index else None
        if r is None or any(pd.isna(r.get(k)) for k in ("09:30", "09:31", "10:15")):
            rows.append(dict(day=day, skipped=True))
            continue
        entry_fill = float(r["09:31"]) - SLIP_TICKS_PER_SIDE * tick      # Short-Verkauf
        exit_fill = float(r["10:15"]) + SLIP_TICKS_PER_SIDE * tick       # Rueckkauf
        gross_pts = float(r["09:31"]) - float(r["10:15"])
        net_usd = (entry_fill - exit_fill) * pv - 2 * FEE_USD_PER_SIDE
        wd = pd.Timestamp(day).dayofweek
        rows.append(dict(day=day, skipped=False, weekday=int(wd), monday=wd == 0,
                         open_0931=float(r["09:31"]), open_1015=float(r["10:15"]),
                         entry_fill=entry_fill, exit_fill=exit_fill,
                         gross_pts=gross_pts, net_usd=net_usd, net_pts=net_usd / pv))
    return pd.DataFrame(rows)


def boot(mon: np.ndarray, ctl: np.ndarray, rng: np.random.Generator) -> tuple[np.ndarray, np.ndarray]:
    """Day-Block-Bootstrap (Tag = Block, ein Trade je Tag), getrennt je Gruppe."""
    im = rng.integers(0, len(mon), size=(B, len(mon)))
    ic = rng.integers(0, len(ctl), size=(B, len(ctl)))
    mm = mon[im].mean(axis=1)
    mc = ctl[ic].mean(axis=1)
    return mm - mc, mm


def group_stats(x: pd.DataFrame) -> dict:
    if len(x) == 0:
        return dict(n=0)
    return dict(n=int(len(x)), meanGrossPts=round(float(x["gross_pts"].mean()), 4),
                meanNetPts=round(float(x["net_pts"].mean()), 4), sumNetUsd=round(float(x["net_usd"].sum()), 2),
                hitRate=round(float((x["net_pts"] > 0).mean()), 4), sdNetPts=round(float(x["net_pts"].std(ddof=1)), 4))


def welch_t(a: np.ndarray, c: np.ndarray) -> float:
    return float((a.mean() - c.mean()) / np.sqrt(a.var(ddof=1) / len(a) + c.var(ddof=1) / len(c)))


def evaluate(t: pd.DataFrame, seed: int) -> dict:
    mon = t.loc[t["monday"], "net_pts"].to_numpy()
    ctl = t.loc[~t["monday"], "net_pts"].to_numpy()
    D = float(mon.mean() - ctl.mean())
    rng = np.random.default_rng(seed)
    dstar, mstar = boot(mon, ctl, rng)
    p_d = (1 + int(np.sum(dstar - D >= D))) / (B + 1)
    m = float(mon.mean())
    p_m = (1 + int(np.sum(mstar - m >= m))) / (B + 1)
    return dict(D=round(D, 4), pD=round(p_d, 6), meanNetMon=round(m, 4), pM=round(p_m, 6),
                ciD95=[round(float(np.percentile(dstar, 2.5)), 4), round(float(np.percentile(dstar, 97.5)), 4)],
                welchT=round(welch_t(mon, ctl), 3), monday=group_stats(t[t["monday"]]), control=group_stats(t[~t["monday"]]))


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--export", required=True)
    ap.add_argument("--out", required=True)
    a = ap.parse_args()
    export, out = Path(a.export), Path(a.out)
    pre_path = out / "prereg.json"
    pre_text = pre_path.read_text(encoding="utf-8")
    pre_hash = hashlib.sha256(pre_text.encode("utf-8")).hexdigest()
    prereg = json.loads(pre_text)
    assert prereg["Seed"] == SEED and prereg["NumberOfTests"] == 1
    manifest = json.loads((export / "manifest.json").read_text(encoding="utf-8"))
    assert manifest["data_version"] == DATA_VERSION, manifest["data_version"]
    tick, pv = load_instrument(export)

    t_all = build_trades(export, tick, pv)
    skipped = int(t_all["skipped"].sum())
    t = t_all[~t_all["skipped"]].copy()
    full = evaluate(t, SEED)
    dev = evaluate(t[t["day"] < SPLIT], SEED)
    tst = evaluate(t[t["day"] >= SPLIT], SEED)

    c1 = full["D"] > 0 and full["pD"] < 0.05
    c2 = full["meanNetMon"] > 0
    c3 = dev["D"] > 0 and tst["D"] > 0
    confirmed = bool(c1 and c2 and c3)
    verdict = ("Bestätigt nach Vorregistrierung." if confirmed else
               "Nicht bestätigt: Montagmorgen-Short ist nicht nachweisbar besser als derselbe Short an Di–Fr.")

    def de(x: float, k: int = 2) -> str:
        return f"{x:.{k}f}".replace(".", ",")

    summary = [
        f"Vorregistrierung SHA-256 {pre_hash}.",
        f"n = {full['monday']['n']} Montage gegen {full['control']['n']} Kontrolltage (Di–Fr); {skipped} Tage wegen fehlender Kerzen entfallen.",
        f"Montag-Short netto {de(full['meanNetMon'])} Pkt/Trade (brutto {de(full['monday']['meanGrossPts'])}), Summe {de(full['monday']['sumNetUsd'])} USD; "
        f"Kontrolle netto {de(full['control']['meanNetPts'])} Pkt/Trade.",
        f"D = {de(full['D'])} Pkt, Day-Block-Bootstrap p = {de(full['pD'], 4)} (einseitig), 95-%-Intervall [{de(full['ciD95'][0])}; {de(full['ciD95'][1])}]; p(Montag netto > 0) = {de(full['pM'], 4)}.",
        f"dev (< 2026-09-01): D = {de(dev['D'])} (n Mo {dev['monday']['n']}); test (≥ 2026-09-01): D = {de(tst['D'])} (n Mo {tst['monday']['n']}). Beide Hälften sind bekannte Forschungshistorie.",
        f"Kriterien: (1) D > 0 und p < 0,05: {'ja' if c1 else 'nein'}; (2) Montag netto > 0: {'ja' if c2 else 'nein'}; (3) D > 0 in dev und test: {'ja' if c3 else 'nein'}.",
        verdict,
        "Geringe Teststärke (≈ 42 Montage): Nichtablehnung belegt nicht die Abwesenheit eines kleinen Effekts.",
    ]
    report = {
        "Id": "ALPHA2-LIT-01",
        "Title": prereg["Title"],
        "Prereg": {**prereg, "Sha256": pre_hash},
        "Total": 1,
        "Done": 1,
        "Verdict": verdict,
        "Summary": summary,
        "Sections": {
            "full": full, "dev": dev, "test": tst,
            "criteria": {"c1_D_pos_and_p_lt_005": bool(c1), "c2_monday_net_pos": bool(c2), "c3_dev_and_test_D_pos": bool(c3)},
            "costs": {"tickPoints": tick, "pointValueUsd": pv, "feeUsdPerSide": FEE_USD_PER_SIDE,
                      "slippageTicksPerSide": SLIP_TICKS_PER_SIDE, "roundTripCostPoints": round(2 * SLIP_TICKS_PER_SIDE * tick + 2 * FEE_USD_PER_SIDE / pv, 4)},
            "skippedDays": skipped,
            "bootstrap": {"B": B, "seed": SEED, "block": "Tag (ein Trade je Tag)", "pFormula": "(1 + #{D*-D >= D}) / (B + 1)"},
        },
        "Candidates": [],
        "CreatedUtc": dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "DataVersion": DATA_VERSION,
        "Engine": "python-alpha2-lit-1",
    }
    (out / "report.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    for line in summary:
        print(line.encode("ascii", "replace").decode())


if __name__ == "__main__":
    main()
