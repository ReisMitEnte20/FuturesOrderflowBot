"""Makro-Termine: FOMC-Statements (federalreserve.gov), CPI- und NFP-Releases (ALFRED-Vintages).

BLS (bls.gov) blockt automatisierte Abrufe mit HTTP 403 -> nicht umgangen.
Ersatz: ALFRED-Vintage-Daten von CPIAUCSL/PAYEMS (Vintage mit neuer Beobachtung = Release-Tag).
Voraussetzung: fetch_fred.py hat free/alfred/<ID>_first_release.parquet erzeugt.

Aufruf: python fetch_events.py
"""
from __future__ import annotations

import re
import sys
import time
from pathlib import Path

import pandas as pd
import requests

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import FREE_ROOT, USER_AGENT, now_utc_iso, write_dataset  # noqa: E402

H = {"User-Agent": USER_AGENT}
FED = "https://www.federalreserve.gov"
ET = "America/New_York"

LINK_RES = [
    re.compile(r'href="(/newsevents/pressreleases/monetary(\d{8})a\.htm)"'),
    re.compile(r'href="(/boarddocs/press/(?:general|monetary)/\d{4}/(\d{8})/(?:default\.htm)?)"'),
    re.compile(r'href="(/newsevents/press/monetary/(\d{8})[a-z]\.htm)"'),
]
TIME_RE = re.compile(r"(?i)for release at (\d{1,2}):(\d{2}) ?([ap])\.?m\.?")


def get(url: str) -> str | None:
    for attempt in range(3):
        try:
            r = requests.get(url, headers=H, timeout=60)
            time.sleep(1.0)
            if r.status_code == 200:
                return r.content.decode("utf-8-sig", "replace")
            if r.status_code == 404:
                return None
        except Exception as e:
            print("  ", type(e).__name__, url)
        time.sleep(3 * (attempt + 1))
    return None


MONTHS = {m: i for i, m in enumerate(["January", "February", "March", "April", "May", "June", "July", "August",
                                       "September", "October", "November", "December"], 1)}
_M = ("January|February|March|April|May|June|July|August|September|October|November|December|"
      "Jan|Feb|Mar|Apr|Jun|Jul|Aug|Sep|Sept|Oct|Nov|Dec")
HDR_RE = re.compile(rf"({_M})(?:/({_M}))? (\d{{1,2}})(?:-(?:({_M}) )?(\d{{1,2}}))? Meeting - (\d{{4}})")
CAL_RE = re.compile(r'fomc-meeting__month[^>]*>\s*(?:<strong>)?([^<]*)<.*?fomc-meeting__date[^>]*>\s*(?:<strong>)?([^<]*)<', re.S)


def _scheduled_from_hist(t: str) -> set[str]:
    out = set()
    text = re.sub(r"\s+", " ", re.sub(r"<[^>]+>", " ", t))
    mon_of = {k[:3]: v for k, v in MONTHS.items()}
    for m1, mslash, d1, m2, d2, y in HDR_RE.findall(text):
        m1, mslash, m2 = (x[:3] for x in (m1, mslash, m2))
        day = int(d2) if d2 else int(d1)
        if m2:
            mon = mon_of[m2]
        elif mslash and d2:
            mon = mon_of[mslash]
        elif d2 and int(d2) < int(d1):
            mon = mon_of[m1] + 1
        else:
            mon = mon_of[m1]
        out.add(f"{int(y):04d}{mon:02d}{day:02d}")
    return out


def _scheduled_from_calendar(t: str) -> set[str]:
    out = set()
    # Jahresbloecke: <h4>2025 FOMC Meetings</h4> ... Eintraege
    for block in re.split(r"(?=\d{4} FOMC Meetings)", t):
        ym = re.match(r"(\d{4}) FOMC Meetings", block)
        if not ym:
            continue
        y = int(ym.group(1))
        for mon_s, date_s in CAL_RE.findall(block):
            if "notation" in date_s.lower() or "unscheduled" in date_s.lower():
                continue
            mon_last = mon_s.strip().split("/")[-1]
            mm = next((v for k, v in MONTHS.items() if k.startswith(mon_last[:3])), None)
            dd = re.findall(r"\d+", date_s)
            if mm and dd:
                out.add(f"{y:04d}{mm:02d}{int(dd[-1]):02d}")
    return out


def fomc_candidates(first_year: int = 1994, last_year: int = 2026) -> tuple[dict[str, str], set[str]]:
    pages = [f"{FED}/monetarypolicy/fomchistorical{y}.htm" for y in range(first_year, last_year + 1)]
    pages.append(f"{FED}/monetarypolicy/fomccalendars.htm")
    cand: dict[str, str] = {}
    scheduled: set[str] = set()
    for p in pages:
        t = get(p)
        if not t:
            continue
        scheduled |= _scheduled_from_calendar(t) if p.endswith("fomccalendars.htm") else _scheduled_from_hist(t)
        for rx in LINK_RES:
            for href, d in rx.findall(t):
                cand.setdefault(d, FED + href)
    return cand, scheduled


def rule_time(d: pd.Timestamp, scheduled: bool) -> tuple[str | None, str]:
    if not scheduled:
        return None, "unknown_unscheduled"
    if d >= pd.Timestamp("2013-01-01"):
        return "14:00", "rule_2013plus_unverified"
    return "14:15", "rule_pre2013_unverified (2011-2012 Pressekonferenz-Termine teils 12:30)"


def fetch_fomc() -> dict:
    cand, sched_dates = fomc_candidates()
    rows = []
    for d, url in sorted(cand.items()):
        t = get(url)
        if not t:
            rows.append({"date": d, "url": url, "status": "fetch_failed"})
            continue
        text = re.sub(r"\s+", " ", re.sub(r"<[^>]+>", " ", t))
        if "Federal Open Market Committee" not in text and "FOMC" not in text:
            continue  # kein FOMC-Statement
        scheduled = d in sched_dates  # Statement-Datum = letzter Tag einer regulaeren Sitzung
        m = TIME_RE.search(text)
        date = pd.Timestamp(d)
        if m:
            hh = int(m.group(1)) % 12 + (12 if m.group(3).lower() == "p" else 0)
            hhmm, src = f"{hh:02d}:{m.group(2)}", "statement_page"
        else:
            hhmm, src = rule_time(date, scheduled)
        rows.append({"date": d, "url": url, "status": "ok", "scheduled": scheduled,
                     "event_type": "scheduled_meeting" if scheduled else "unscheduled_or_other",
                     "time_et": hhmm, "time_source": src})
        print(d, hhmm, src)
    return _save_events(pd.DataFrame(rows), "fomc", "federalreserve.gov FOMC-Kalender + Statement-Seiten",
                        "fomchistorical{1994..2026}.htm + fomccalendars.htm; je Statement-Seite Abruf",
                        "Gemeinfrei (US-Regierungswerk), https://www.federalreserve.gov/disclaimer.htm")


def releases_from_alfred(sid: str, kind: str) -> dict:
    src = FREE_ROOT / "alfred" / f"{sid}_first_release.parquet"
    a = pd.read_parquet(src)
    a = a[a["status"] == "new_observation"].reset_index()
    df = pd.DataFrame({
        "date": a["vintage_date"].dt.strftime("%Y%m%d"),
        "reference_period": a["obs_date"].astype(str),
        "first_value": a["first_value"],
        "status": "ok", "time_et": "08:30",
        "time_source": "BLS-Standardzeit 08:30 ET (nicht je Termin verifiziert, bls.gov 403)",
        "url": f"https://alfred.stlouisfed.org/series/downloaddata?seid={sid}",
    })
    return _save_events(df, kind, f"ALFRED-Vintages {sid} (Ersatz fuer BLS-Terminkalender)",
                        f"Vintage-Daten mit neuer Beobachtung aus free/alfred/{sid}_first_release.parquet",
                        "FRED/ALFRED Terms https://fred.stlouisfed.org/legal/ ; BLS-Daten gemeinfrei")


def _save_events(df: pd.DataFrame, kind: str, source: str, query: str, lic: str) -> dict:
    df = df[df["status"] == "ok"].copy()
    df["date"] = pd.to_datetime(df["date"], format="%Y%m%d")
    ts = []
    for d, hhmm in zip(df["date"], df["time_et"]):
        if hhmm is None or (isinstance(hhmm, float) and pd.isna(hhmm)):
            # Uhrzeit unbekannt -> known_at konservativ Tagesende 23:59 ET
            ts.append(pd.Timestamp(f"{d:%Y-%m-%d} 23:59").tz_localize(ET))
        else:
            ts.append(pd.Timestamp(f"{d:%Y-%m-%d} {hhmm}").tz_localize(ET))
    df["event_et"] = [t.strftime("%Y-%m-%d %H:%M:%S%z") for t in ts]
    df["known_at_utc"] = [t.tz_convert("UTC") for t in ts]
    df.index = pd.DatetimeIndex(df["known_at_utc"], name="ts_utc")
    df = df.drop(columns=["known_at_utc", "status"]).sort_index()
    return write_dataset(df, FREE_ROOT / "events" / f"{kind}.parquet", {
        "dataset_id": f"events_{kind}", "source": source, "query": query,
        "timezone": "Index UTC = known_at; event_et = Ortszeit New York",
        "class": "E", "adjustment": "keine",
        "known_at_rule": "Veroeffentlichungszeitpunkt (time_et); bei unbekannter Uhrzeit 23:59 ET des Tages",
        "license": lic, "retrieved_at_utc": now_utc_iso(),
    })


def main() -> None:
    for sid, kind in (("CPIAUCSL", "cpi"), ("PAYEMS", "nfp")):
        try:
            m = releases_from_alfred(sid, kind)
            print(kind, m["rows"], m["start"], m["end"])
        except Exception as e:
            print("FAIL", kind, e)
    m = fetch_fomc()
    print("fomc", m["rows"], m["start"], m["end"])


if __name__ == "__main__":
    main()
