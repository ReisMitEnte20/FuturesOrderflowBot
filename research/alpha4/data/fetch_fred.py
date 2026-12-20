"""FRED (aktueller Vintage, fredgraph.csv ohne API-Key) + ALFRED-Erstveroeffentlichungen.

Aufruf: python fetch_fred.py [--no-alfred]
Ziel: F:/FOB-Alpha/alpha4/data/free/fred/<ID>.parquet und free/alfred/<ID>_first_release.parquet
robots.txt: fred Crawl-delay 1 s, alfred Crawl-delay 2 s -> wird eingehalten.
"""
from __future__ import annotations

import io
import re
import sys
import time
from pathlib import Path

import pandas as pd
import requests

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import FREE_ROOT, USER_AGENT, assert_budget, write_dataset  # noqa: E402

H = {"User-Agent": USER_AGENT}
FRED_CSV = "https://fred.stlouisfed.org/graph/fredgraph.csv?id={sid}"
ALFRED_CSV = "https://alfred.stlouisfed.org/graph/alfredgraph.csv?id={sid}&vintage_date={vd}"
ALFRED_VINTAGES = "https://alfred.stlouisfed.org/series/downloaddata?seid={sid}"

# id: (Beschreibung, Frequenz, known_at-Regel, Lizenz-/Copyright-Hinweis)
NEXT_DAY = "Tageswert erst am naechsten US-Geschaeftstag bekannt (konservativ: Folgetag 17:00 ET); FRED-Aktualisierung i. d. R. am Folgetag"
SERIES = {
    "VIXCLS": ("Cboe VIX Schluss", "D", NEXT_DAY + " (Primaerquelle: Schluss 16:15 ET am Tag selbst)", "Copyright Cboe; Nutzung gemaess FRED/Cboe-Bedingungen"),
    "VXNCLS": ("Cboe Nasdaq-100 Volatility (VXN) Schluss", "D", NEXT_DAY, "Copyright Cboe"),
    "DGS10": ("10J-Treasury Constant Maturity", "D", NEXT_DAY + " (H.15)", "gemeinfrei (Fed H.15)"),
    "DGS2": ("2J-Treasury Constant Maturity", "D", NEXT_DAY + " (H.15)", "gemeinfrei (Fed H.15)"),
    "DGS3MO": ("3M-Treasury Constant Maturity", "D", NEXT_DAY + " (H.15)", "gemeinfrei (Fed H.15)"),
    "T10Y2Y": ("10J minus 2J", "D", NEXT_DAY, "gemeinfrei (abgeleitet H.15)"),
    "T10Y3M": ("10J minus 3M", "D", NEXT_DAY, "gemeinfrei (abgeleitet H.15)"),
    "T10YIE": ("10J Breakeven-Inflation", "D", NEXT_DAY, "gemeinfrei"),
    "DTWEXBGS": ("Broad USD Index (H.10)", "D", "H.10 erscheint woechentlich montags 16:15 ET fuer die Vorwoche -> Tageswert erst am naechsten Montag nach der Woche bekannt", "gemeinfrei (Fed H.10)"),
    "NASDAQ100": ("Nasdaq-100 Index Schluss", "D", NEXT_DAY, "Copyright Nasdaq; FRED liefert nur ~10 Jahre"),
    "NASDAQCOM": ("Nasdaq Composite Schluss", "D", NEXT_DAY, "Copyright Nasdaq"),
    "SP500": ("S&P 500 Schluss", "D", NEXT_DAY, "Copyright S&P Dow Jones Indices; FRED liefert nur ~10 Jahre"),
    "DFF": ("Effective Federal Funds Rate", "D", "Wert fuer Tag t wird am Geschaeftstag t+1 ca. 09:00 ET von der NY Fed veroeffentlicht", "gemeinfrei"),
    "DCOILWTICO": ("WTI Spot (EIA)", "D", NEXT_DAY + " (EIA, teils mehrere Tage Verzug)", "gemeinfrei (EIA)"),
    "USEPUINDXD": ("Economic Policy Uncertainty, taeglich", "D", "Folgetag; Werte werden nachtraeglich revidiert", "Baker/Bloom/Davis, policyuncertainty.com"),
    "ICSA": ("Erstantraege Arbeitslosenhilfe (SA)", "W", "Do 08:30 ET fuer die Woche bis Samstag davor; Vorwochenwert wird revidiert (fredgraph = aktueller Vintage!)", "gemeinfrei (DOL)"),
    "CCSA": ("Fortlaufende Antraege (SA)", "W", "Do 08:30 ET, eine Woche spaeter als ICSA; revidiert", "gemeinfrei (DOL)"),
    "NFCI": ("Chicago Fed National Financial Conditions Index", "W", "Mi 08:30 ET fuer Woche bis Freitag davor; ganze Historie wird jede Woche neu geschaetzt (nicht point-in-time)", "Chicago Fed"),
    "STLFSI4": ("St. Louis Fed Financial Stress Index", "W", "woechentlich (Do); revidiert", "St. Louis Fed"),
    "WALCL": ("Fed-Bilanzsumme (H.4.1)", "W", "Do 16:30 ET fuer Stand Mittwoch", "gemeinfrei"),
    "RRPONTSYD": ("Overnight Reverse Repo", "D", "selber Tag ca. 13:15 ET (NY Fed)", "gemeinfrei"),
    "CPIAUCSL": ("CPI-U SA (aktueller Vintage)", "M", "Release-Tag 08:30 ET (ca. Monatsmitte des Folgemonats); SA-Faktoren jaehrlich revidiert -> fuer PIT ALFRED-Erstwert nutzen", "gemeinfrei (BLS)"),
    "PAYEMS": ("Nonfarm Payrolls (aktueller Vintage)", "M", "Employment-Situation-Release 08:30 ET (meist 1. Freitag); 2 Monate Revision + jaehrliche Benchmark -> fuer PIT ALFRED-Erstwert nutzen", "gemeinfrei (BLS)"),
    "UNRATE": ("Arbeitslosenquote", "M", "Employment-Situation-Release 08:30 ET; SA-Revisionen jaehrlich", "gemeinfrei (BLS)"),
}
ALFRED_FIRST = ["PAYEMS", "CPIAUCSL"]


def get(url: str, delay: float) -> requests.Response:
    for attempt in range(4):
        try:
            r = requests.get(url, headers=H, timeout=90)
            time.sleep(delay)
            if r.status_code == 200:
                return r
            print(f"  HTTP {r.status_code} {url}")
        except Exception as e:
            print(f"  {type(e).__name__} {url}")
        time.sleep(5 * (attempt + 1))
    raise RuntimeError(f"Abruf gescheitert: {url}")


def fetch_series(sid: str) -> dict:
    url = FRED_CSV.format(sid=sid)
    r = get(url, 1.0)
    df = pd.read_csv(io.StringIO(r.text), na_values=["."])
    df.columns = ["date", "value"]
    df["date"] = pd.to_datetime(df["date"])
    df = df.set_index("date")
    df["value"] = pd.to_numeric(df["value"], errors="coerce")
    desc, freq, known, lic = SERIES[sid]
    return write_dataset(df, FREE_ROOT / "fred" / f"{sid}.parquet", {
        "dataset_id": f"fred_{sid}", "source": "FRED (St. Louis Fed), fredgraph.csv", "query": url,
        "series": sid, "description": desc, "frequency": freq,
        "timezone": "Beobachtungsdatum (naiv); keine Uhrzeit", "class": "E",
        "adjustment": "aktueller Vintage (revidierte Werte, NICHT point-in-time); fehlende Werte '.' -> NaN",
        "known_at_rule": known,
        "license": f"FRED Terms https://fred.stlouisfed.org/legal/ ; {lic}",
    })


def alfred_vintages(sid: str) -> list[str]:
    t = get(ALFRED_VINTAGES.format(sid=sid), 2.0).text
    return sorted(set(re.findall(r'<option value="(\d{4}-\d{2}-\d{2})"', t)))


def fetch_first_release(sid: str, since: str = "2000-01-01") -> dict:
    """Erstveroeffentlichter Wert je Beobachtungsmonat = letzter Wert jedes neuen Vintages.

    Release-Datum = Vintage-Datum (ALFRED realtime_start). Vintages ohne neue Beobachtung
    (reine Revisionen) werden als revision_only markiert und nicht als Erstwert verwendet.
    """
    vds = [v for v in alfred_vintages(sid) if v >= since]
    rows = []
    last_obs = None
    for i, vd in enumerate(vds):
        url = ALFRED_CSV.format(sid=sid, vd=vd)
        try:
            txt = get(url, 2.0).text
        except RuntimeError:
            rows.append({"vintage_date": vd, "obs_date": None, "first_value": None, "status": "fetch_failed"})
            continue
        d = pd.read_csv(io.StringIO(txt), na_values=["."]).dropna()
        if d.empty:
            continue
        obs, val = d.iloc[-1, 0], float(d.iloc[-1, 1])
        new = last_obs is None or obs > last_obs
        rows.append({"vintage_date": vd, "obs_date": obs, "first_value": val if new else None,
                     "status": "new_observation" if new else "revision_only"})
        if new:
            last_obs = obs
        if i % 25 == 0:
            print(f"  {sid} {i}/{len(vds)} {vd}")
    df = pd.DataFrame(rows)
    df["vintage_date"] = pd.to_datetime(df["vintage_date"])
    df = df.set_index("vintage_date")
    return write_dataset(df, FREE_ROOT / "alfred" / f"{sid}_first_release.parquet", {
        "dataset_id": f"alfred_{sid}_first_release", "source": "ALFRED (St. Louis Fed), alfredgraph.csv je Vintage",
        "query": ALFRED_CSV.format(sid=sid, vd="<vintage>") + f" fuer alle Vintages >= {since}",
        "series": sid, "timezone": "Vintage-Datum = Veroeffentlichungstag (ET); Uhrzeit 08:30 ET (BLS-Standard, nicht je Tag verifiziert)",
        "class": "E", "adjustment": "Erstwert je Beobachtung (point-in-time); revision_only-Zeilen ohne Erstwert",
        "known_at_rule": "vintage_date 08:30 ET",
        "license": "ALFRED/FRED Terms https://fred.stlouisfed.org/legal/ ; gemeinfrei (BLS)",
    })


def main(alfred: bool = True) -> None:
    assert_budget()
    failed = []
    for sid in SERIES:
        try:
            m = fetch_series(sid)
            print(sid, m["rows"], m["start"], m["end"])
        except Exception as e:
            failed.append((sid, str(e)))
            print("FAIL", sid, e)
    if alfred:
        for sid in ALFRED_FIRST:
            try:
                m = fetch_first_release(sid)
                print("ALFRED", sid, m["rows"], m["start"], m["end"])
            except Exception as e:
                failed.append((f"alfred:{sid}", str(e)))
    print("failed:", failed)


if __name__ == "__main__":
    main(alfred="--no-alfred" not in sys.argv)
