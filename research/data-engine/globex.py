"""CME-Globex-Handelstag fuer Aktienindex-Futures (MNQ/NQ/MES/ES).

Handelstag D = [D-1 18:00 ET, D 17:00 ET). Zeitzone America/New_York (Sommer-/Winterzeit automatisch).
Wochenende gehoert zum Montag (Sitzung ab So 18:00 ET). Alle Grenzen werden als UTC geliefert.

Feiertage (CME Globex, Aktienindex):
  CLOSED: kein Handelstag (Neujahr, Karfreitag, Weihnachten).
  EARLY:  Handelsstopp vor 17:00 ET (z. B. 13:00 ET an US-Feiertagen, 13:15 ET am Tag nach Thanksgiving / Heiligabend).
Die Tabelle ist nach den bekannten CME-Regeln erstellt und NICHT gegen die offiziellen CME-Feiertagskalender
geprueft ('verified': False). Abweichungen fuehren nie zu falschen Daten, nur zu einer anderen Statusbewertung
(z. B. PARTIAL statt COMPLETE bei einem nicht erfassten fruehen Schluss).

Front-Kontrakt: config/calendars/cme-equity-rolls.json (dieselbe Datei wie Backend/Recorder). Vor dem ersten
und nach dem letzten Rolltermin ist kein Front-Kontrakt bestimmbar (None, fail-closed).
"""
from __future__ import annotations

import json
import os
from dataclasses import dataclass
from datetime import date, datetime, time, timedelta, timezone, tzinfo
from zoneinfo import ZoneInfo

class _UsEastern(tzinfo):
    """America/New_York nach US-Regel ab 2007 (2. So im Maerz 02:00 -> 1. So im Nov 02:00). Ersatz, wenn tzdata fehlt."""

    @staticmethod
    def _sunday(y: int, m: int, n: int) -> date:
        d = date(y, m, 1)
        d += timedelta(days=(6 - d.weekday()) % 7)
        return d + timedelta(weeks=n - 1)

    def _dst_local(self, dt: datetime) -> bool:
        y = dt.year
        if y < 2007:
            raise ValueError("US-Sommerzeitregel vor 2007 nicht hinterlegt")
        start = datetime.combine(self._sunday(y, 3, 2), time(2, 0))
        end = datetime.combine(self._sunday(y, 11, 1), time(1, 0))  # 02:00 EDT = 01:00 EST; mehrdeutige Stunde -> Winterzeit
        naive = dt.replace(tzinfo=None)
        return start <= naive < end

    def utcoffset(self, dt):
        return timedelta(hours=-4) if self._dst_local(dt) else timedelta(hours=-5)

    def dst(self, dt):
        return timedelta(hours=1) if self._dst_local(dt) else timedelta(0)

    def tzname(self, dt):
        return "EDT" if self._dst_local(dt) else "EST"

    def fromutc(self, dt):
        y = dt.year
        start_utc = datetime.combine(self._sunday(y, 3, 2), time(7, 0))   # 02:00 EST = 07:00 UTC
        end_utc = datetime.combine(self._sunday(y, 11, 1), time(6, 0))    # 02:00 EDT = 06:00 UTC
        naive = dt.replace(tzinfo=None)
        off = timedelta(hours=-4) if start_utc <= naive < end_utc else timedelta(hours=-5)
        return (naive + off).replace(tzinfo=self)


try:
    ET = ZoneInfo("America/New_York")
    ET_SOURCE = "zoneinfo"
except Exception:  # noqa: BLE001  (Windows ohne tzdata)
    ET = _UsEastern()
    ET_SOURCE = "builtin-us-rule-2007"
OPEN = time(18, 0)
CLOSE = time(17, 0)

# (Datum, Art, Schluss ET oder None, Bezeichnung)
HOLIDAYS: dict[date, tuple[str, time | None, str]] = {}


def _h(d: str, kind: str, close: str | None, name: str) -> None:
    y, m, dd = (int(x) for x in d.split("-"))
    HOLIDAYS[date(y, m, dd)] = (kind, time.fromisoformat(close) if close else None, name)


for _y, _rows in {
    # 2019-2021: aus den API-Handelszeiten belegt (calendar_check.py, Fenster genesis-calcheck-20261223b/c/d, 2026-12-23):
    # Feiertage Stopp 13:00 ET (letzter Trade 12:59:xx), Wiedereroeffnung 18:00 ET; Fruehschluss 13:15 ET.
    # 01.01.-19.04.2019 liegen VOR dem MNQ-Start (06.05.2019): nach CME-Regel eingetragen, nicht empirisch belegt.
    # Juneteenth erst ab 2022 (2021 nicht beobachtet).
    2019: [("2019-01-01", "CLOSED", None, "Neujahr (vor MNQ-Start, nicht belegt)"),
           ("2019-01-21", "EARLY", "13:00", "Martin Luther King Jr. Day (vor MNQ-Start, nicht belegt)"),
           ("2019-02-18", "EARLY", "13:00", "Presidents Day (vor MNQ-Start, nicht belegt)"),
           ("2019-04-19", "CLOSED", None, "Karfreitag (vor MNQ-Start, nicht belegt)"),
           ("2019-05-27", "EARLY", "13:00", "Memorial Day"), ("2019-07-03", "EARLY", "13:15", "Vortag Independence Day"),
           ("2019-07-04", "EARLY", "13:00", "Independence Day"), ("2019-09-02", "EARLY", "13:00", "Labor Day"),
           ("2019-11-28", "EARLY", "13:00", "Thanksgiving"), ("2019-11-29", "EARLY", "13:15", "Tag nach Thanksgiving"),
           ("2019-12-24", "EARLY", "13:15", "Heiligabend"), ("2019-12-25", "CLOSED", None, "Weihnachten")],
    2020: [("2020-01-01", "CLOSED", None, "Neujahr"), ("2020-01-20", "EARLY", "13:00", "Martin Luther King Jr. Day"),
           ("2020-02-17", "EARLY", "13:00", "Presidents Day"), ("2020-04-10", "CLOSED", None, "Karfreitag"),
           ("2020-05-25", "EARLY", "13:00", "Memorial Day"), ("2020-07-03", "EARLY", "13:00", "Independence Day (beobachtet)"),
           ("2020-09-07", "EARLY", "13:00", "Labor Day"), ("2020-11-26", "EARLY", "13:00", "Thanksgiving"),
           ("2020-11-27", "EARLY", "13:15", "Tag nach Thanksgiving"), ("2020-12-24", "EARLY", "13:15", "Heiligabend"),
           ("2020-12-25", "CLOSED", None, "Weihnachten")],
    2021: [("2021-01-01", "CLOSED", None, "Neujahr"), ("2021-01-18", "EARLY", "13:00", "Martin Luther King Jr. Day"),
           ("2021-02-15", "EARLY", "13:00", "Presidents Day"), ("2021-04-02", "EARLY", "09:15", "Karfreitag: Kurzsitzung (NFP), kein Settlement"),
           ("2021-05-31", "EARLY", "13:00", "Memorial Day"), ("2021-07-05", "EARLY", "13:00", "Independence Day (beobachtet)"),
           ("2021-09-06", "EARLY", "13:00", "Labor Day"), ("2021-11-25", "EARLY", "13:00", "Thanksgiving"),
           ("2021-11-26", "EARLY", "13:15", "Tag nach Thanksgiving"), ("2021-12-24", "CLOSED", None, "Weihnachten (beobachtet)")],
    # 2022: aus den API-Handelszeiten belegt (research/data-engine/calendar_check.py, 2026-12-23: kein Trade in Schliessungen,
    # letzter Trade 12:59:59 bzw. 13:14:59 ET, Wiedereroeffnung 18:00 ET); Sekundaerquellen siehe docs/genesis/calendar.
    # Kein beobachteter Neujahrs-Feiertag (01.01.2022 = Samstag; Fr 31.12.2021 regulaer gehandelt).
    2022: [("2022-01-17", "EARLY", "13:00", "Martin Luther King Jr. Day"), ("2022-02-21", "EARLY", "13:00", "Presidents Day"),
           ("2022-04-15", "CLOSED", None, "Karfreitag"), ("2022-05-30", "EARLY", "13:00", "Memorial Day"),
           ("2022-06-20", "EARLY", "13:00", "Juneteenth (beobachtet, erstmals)"), ("2022-07-04", "EARLY", "13:00", "Independence Day"),
           ("2022-09-05", "EARLY", "13:00", "Labor Day"), ("2022-11-24", "EARLY", "13:00", "Thanksgiving"),
           ("2022-11-25", "EARLY", "13:15", "Tag nach Thanksgiving"), ("2022-12-26", "CLOSED", None, "Weihnachten (beobachtet)")],
    2023: [("2023-01-02", "CLOSED", None, "Neujahr (beobachtet)"), ("2023-01-16", "EARLY", "13:00", "Martin Luther King Jr. Day"),
           ("2023-02-20", "EARLY", "13:00", "Presidents Day"), ("2023-04-07", "EARLY", "09:15", "Karfreitag: Kurzsitzung (NFP), kein Settlement"),
           ("2023-05-29", "EARLY", "13:00", "Memorial Day"), ("2023-06-19", "EARLY", "13:00", "Juneteenth"),
           ("2023-07-03", "EARLY", "13:15", "Vortag Independence Day"), ("2023-07-04", "EARLY", "13:00", "Independence Day"),
           ("2023-09-04", "EARLY", "13:00", "Labor Day"), ("2023-11-23", "EARLY", "13:00", "Thanksgiving"),
           ("2023-11-24", "EARLY", "13:15", "Tag nach Thanksgiving"), ("2023-12-25", "CLOSED", None, "Weihnachten")],
    2024: [("2024-01-01", "CLOSED", None, "Neujahr"), ("2024-01-15", "EARLY", "13:00", "Martin Luther King Jr. Day"),
           ("2024-02-19", "EARLY", "13:00", "Presidents Day"), ("2024-03-29", "CLOSED", None, "Karfreitag"),
           ("2024-05-27", "EARLY", "13:00", "Memorial Day"), ("2024-06-19", "EARLY", "13:00", "Juneteenth"),
           ("2024-07-03", "EARLY", "13:15", "Vortag Independence Day"), ("2024-07-04", "EARLY", "13:00", "Independence Day"),
           ("2024-09-02", "EARLY", "13:00", "Labor Day"), ("2024-11-28", "EARLY", "13:00", "Thanksgiving"),
           ("2024-11-29", "EARLY", "13:15", "Tag nach Thanksgiving"), ("2024-12-24", "EARLY", "13:15", "Heiligabend"),
           ("2024-12-25", "CLOSED", None, "Weihnachten")],
    2025: [("2025-01-01", "CLOSED", None, "Neujahr"), ("2025-01-09", "EARLY", "09:30", "National Day of Mourning (Carter)"),
           ("2025-01-20", "EARLY", "13:00", "Martin Luther King Jr. Day"), ("2025-02-17", "EARLY", "13:00", "Presidents Day"),
           ("2025-04-18", "CLOSED", None, "Karfreitag"), ("2025-05-26", "EARLY", "13:00", "Memorial Day"),
           ("2025-06-19", "EARLY", "13:00", "Juneteenth"), ("2025-07-03", "EARLY", "13:15", "Vortag Independence Day"),
           ("2025-07-04", "EARLY", "13:00", "Independence Day"), ("2025-09-01", "EARLY", "13:00", "Labor Day"),
           ("2025-11-27", "EARLY", "13:00", "Thanksgiving"), ("2025-11-28", "EARLY", "13:15", "Tag nach Thanksgiving"),
           ("2025-12-24", "EARLY", "13:15", "Heiligabend"), ("2025-12-25", "CLOSED", None, "Weihnachten")],
    2026: [("2026-01-01", "CLOSED", None, "Neujahr"), ("2026-01-19", "EARLY", "13:00", "Martin Luther King Jr. Day"),
           ("2026-02-16", "EARLY", "13:00", "Presidents Day"), ("2026-04-03", "EARLY", "09:15", "Karfreitag: Kurzsitzung (NFP), kein Settlement"),
           ("2026-05-25", "EARLY", "13:00", "Memorial Day"), ("2026-06-19", "EARLY", "13:00", "Juneteenth"),
           ("2026-07-03", "EARLY", "13:00", "Independence Day (beobachtet)"), ("2026-09-07", "EARLY", "13:00", "Labor Day"),
           ("2026-11-26", "EARLY", "13:00", "Thanksgiving"), ("2026-11-27", "EARLY", "13:15", "Tag nach Thanksgiving"),
           ("2026-12-24", "EARLY", "13:15", "Heiligabend"), ("2026-12-25", "CLOSED", None, "Weihnachten")],
    2027: [("2027-01-01", "CLOSED", None, "Neujahr"), ("2027-01-18", "EARLY", "13:00", "Martin Luther King Jr. Day"),
           ("2027-02-15", "EARLY", "13:00", "Presidents Day"), ("2027-03-26", "CLOSED", None, "Karfreitag"),
           ("2027-05-31", "EARLY", "13:00", "Memorial Day"), ("2027-06-18", "EARLY", "13:00", "Juneteenth (beobachtet)"),
           ("2027-07-05", "EARLY", "13:00", "Independence Day (beobachtet)"), ("2027-09-06", "EARLY", "13:00", "Labor Day"),
           ("2027-11-25", "EARLY", "13:00", "Thanksgiving"), ("2027-11-26", "EARLY", "13:15", "Tag nach Thanksgiving"),
           ("2027-12-24", "CLOSED", None, "Weihnachten (beobachtet)")],
}.items():
    for _r in _rows:
        _h(*_r)

HOLIDAY_TABLE_RANGE = (date(2019, 1, 1), date(2027, 12, 31))

# Bekannte Boersenausfaelle (kein Handel an der Boerse -> keine Datenluecke). Fenster grosszuegig um den belegten Zeitraum;
# eine Luecke zaehlt nur als Ausfall, wenn sie vollstaendig im Fenster liegt. Quellen: docs/genesis/calendar.
KNOWN_OUTAGES: dict[date, list[tuple[str, str, str]]] = {
    date(2025, 11, 28): [("2025-11-28T02:30:00Z", "2025-11-28T14:45:00Z",
                          "CME-Globex-Ausfall 27./28.11.2025 (Rechenzentrum), Quelle sekundaer (CME-Sprecher via Presse)")],
    # COVID-Maerz 2020: Limit-Down-Phasen ueber Nacht (Markt am Limit, nur vereinzelte Trades) und Marktweite Circuit Breaker
    # (MWCB Level 1, 15 min Handelsstopp). Belegt aus den API-Trades (Fenster genesis-calcheck-20261223b); ET = UTC-4.
    date(2020, 3, 9): [("2020-03-09T07:30:00Z", "2020-03-09T13:52:00Z",
                        "Marktereignis: Limit-Down ab ca. 03:35 ET + MWCB-Stopp 09:35-09:49 ET (COVID)")],
    date(2020, 3, 12): [("2020-03-12T13:35:00Z", "2020-03-12T13:52:00Z", "Marktereignis: MWCB-Stopp 09:36-09:50 ET (COVID)")],
    date(2020, 3, 16): [("2020-03-16T00:30:00Z", "2020-03-16T13:47:00Z",
                         "Marktereignis: Limit-Down ab 20:38 ET (So) + MWCB-Stopp 09:30-09:45 ET (COVID)")],
    date(2020, 3, 18): [("2020-03-18T06:05:00Z", "2020-03-18T13:30:00Z", "Marktereignis: Limit-Down ab ca. 02:11 ET (COVID)"),
                        ("2020-03-18T16:55:00Z", "2020-03-18T17:13:00Z", "Marktereignis: MWCB-Stopp 12:57-13:11 ET (COVID)")],
}

# Taegliche Handelspause 16:15-16:30 ET (Aktienindex-Futures) bis einschliesslich Session 25.06.2021; ab Session 28.06.2021
# (Oeffnung So 27.06.) entfallen. Belegt: 24./25.06.2021 mit Pause, 28./29.06.2021 ohne (genesis-calcheck-20261223d).
DAILY_HALT_LAST_DAY = date(2021, 6, 25)


def scheduled_halts(d: date) -> list[tuple[str, str, str]]:
    """Planmaessige Pausen innerhalb einer Session (keine Datenluecken), Format wie KNOWN_OUTAGES."""
    if d > DAILY_HALT_LAST_DAY or d.weekday() >= 5:
        return []
    h = HOLIDAYS.get(d)
    if h and (h[0] == "CLOSED" or (h[1] and h[1] <= time(16, 30))):
        return []
    a = to_utc(d, time(16, 14)).strftime("%Y-%m-%dT%H:%M:%SZ")
    b = to_utc(d, time(16, 31)).strftime("%Y-%m-%dT%H:%M:%SZ")
    return [(a, b, "planmaessige Tagespause 16:15-16:30 ET (bis 25.06.2021)")]
HOLIDAY_TABLE_VERIFIED = False


def to_utc(d: date, t: time) -> datetime:
    return datetime.combine(d, t, tzinfo=ET).astimezone(timezone.utc)


def trading_day_of(ts_utc: datetime) -> date:
    et = ts_utc.astimezone(ET)
    d = et.date()
    if et.time() >= OPEN:
        d += timedelta(days=1)
    while d.weekday() >= 5:
        d += timedelta(days=1)
    return d


@dataclass(frozen=True)
class Session:
    day: date
    kind: str              # REGULAR | EARLY | CLOSED | WEEKEND
    start_utc: datetime | None
    end_utc: datetime | None
    note: str
    calendar_verified: bool

    @property
    def is_trading(self) -> bool:
        return self.kind in ("REGULAR", "EARLY")

    def as_dict(self) -> dict:
        return {"day": self.day.isoformat(), "kind": self.kind, "startUtc": iso(self.start_utc), "endUtc": iso(self.end_utc),
                "note": self.note, "calendarVerified": self.calendar_verified}


def iso(t: datetime | None) -> str | None:
    return None if t is None else t.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def session(d: date) -> Session:
    in_table = HOLIDAY_TABLE_RANGE[0] <= d <= HOLIDAY_TABLE_RANGE[1]
    verified = False
    if d.weekday() >= 5:
        return Session(d, "WEEKEND", None, None, "Wochenende (gehoert zum Montag)", verified)
    start = to_utc(d - timedelta(days=1), OPEN)
    h = HOLIDAYS.get(d)
    if h and h[0] == "CLOSED":
        return Session(d, "CLOSED", None, None, h[2], verified)
    if h and h[0] == "EARLY":
        return Session(d, "EARLY", start, to_utc(d, h[1]), h[2], verified)
    note = "" if in_table else (f"ausserhalb der Feiertagstabelle {HOLIDAY_TABLE_RANGE[0].year}-"
                                f"{HOLIDAY_TABLE_RANGE[1].year} (Feiertage unbekannt)")
    return Session(d, "REGULAR", start, to_utc(d, CLOSE), note, verified)


def days(start: date, end: date):
    d = start
    while d <= end:
        if d.weekday() < 5:
            yield d
        d += timedelta(days=1)


# ---------------- Rollkalender ----------------

MONTHS = "FGHJKMNQUVXZ"


@dataclass(frozen=True)
class Roll:
    month: str
    year: int
    roll: date
    last_trade: date
    verified: bool


HISTORY_ROLLS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "cme-equity-rolls-history.json")


def load_rolls(path: str, history: str | None = HISTORY_ROLLS) -> list[Roll]:
    """Produktiver Rollkalender plus (falls vorhanden) die historischen Rolltermine H19-Z22 der Daten-Engine davor."""
    with open(path, encoding="utf-8") as f:
        j = json.load(f)
    rows = list(j["rolls"])
    if history and os.path.exists(history):
        known = {r["contract"] for r in rows}
        with open(history, encoding="utf-8") as f:
            rows = [r for r in json.load(f)["rolls"] if r["contract"] not in known] + rows
    out = []
    for r in rows:
        c = r["contract"]
        out.append(Roll(c[0], 2000 + int(c[1:]), date.fromisoformat(r["rollDate"]), date.fromisoformat(r["lastTradeDate"]),
                        "verified" not in r))
    for a, b in zip(out, out[1:]):
        if b.roll <= a.roll:
            raise ValueError("Rollkalender nicht aufsteigend")
    return out


def default_rolls_path() -> str:
    """Neben dem Skript (ausgeliefertes Collector-Paket) oder im Repo unter config/calendars/."""
    here = os.path.dirname(os.path.abspath(__file__))
    beside = os.path.join(here, "cme-equity-rolls.json")
    if os.path.exists(beside):
        return beside
    return os.path.normpath(os.path.join(here, "..", "..", "config", "calendars", "cme-equity-rolls.json"))


def contract_code(root: str, month: str, year: int) -> str:
    return f"{root}{month}{year % 10}"


def front(root: str, d: date, rolls: list[Roll]) -> str | None:
    """Front-Kontrakt am Handelstag d (ab Rolltermin gilt der naechste). None vor dem ersten / nach dem letzten Rolltermin."""
    if not rolls or d < rolls[0].roll:
        return None
    for r in rolls:
        if d < r.roll:
            return contract_code(root, r.month, r.year)
    return None
