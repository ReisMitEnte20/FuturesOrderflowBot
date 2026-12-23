r"""Download-Manager fuer die lokale MNQ-Tickdatenbank (ATAS-Replay als Quelle, nicht handelnd).

Ein Auftrag = ein CME-Globex-Handelstag eines Monatskontrakts. Ablauf je Tag:
  1. Sitzung + Front-Kontrakt bestimmen (globex.py, Rollkalender). Kein Handelstag -> MARKET_CLOSED.
  2. Probe-Auftrag (AtasReplayProbe collect, Datenbank-Modus) mit fail-closed Erwartung an Kontrakt + Datentyp.
  3. Aufnahme -> Parquet (tickdb.ingest): erneut lesen, Pruefsumme, Status, Manifest, Katalog.
Wiederaufnahme: Zustandsdatei; fertige Tage (COMPLETE/MARKET_CLOSED) werden nie erneut geladen.
Fehler: systematische Fehler (Kontrakt/Datentyp/Speed/Einstellungen/Konfiguration) pausieren SOFORT; voruebergehende Fehler
werden hoechstens 2x mit wachsender Wartezeit wiederholt; derselbe Fehler an zwei Tagen hintereinander pausiert ebenfalls.
Nie 250x denselben Fehler wiederholen. Schutz der Live-Aufnahme: in gesperrten UTC-Fenstern wird kein Tag gestartet.
Stopp: Datei <state>/STOP (auch von der Oberflaeche); die Probe beendet den laufenden Tag kontrolliert.
2026-12-22 (PULSE GLOBAL):
  - Historisch/Forward strikt getrennt: Tage ab 'forwardFrom' (Standard 2026-12-14) werden nie geplant oder geladen.
  - Platz auch am ATAS-Cache ('atasCacheDir', Standard %APPDATA%\ATAS\Cache_v2): jeder Replay-Tag legt dort 30-70 MB ab.
  - Schutz der Demo-Strategien: offene Position laut Statusdatei ('demoStatusFiles') -> kein neuer Tag (warten oder enden).
  - 'report': Qualitaetsbericht je Tag (Markdown + CSV) aus den Manifesten.

  python -I dlm.py plan   --config dm.json
  python -I dlm.py run    --config dm.json [--max-days N] [--dry-run]
  python -I dlm.py status --config dm.json
  python -I dlm.py report --config dm.json [--out DIR]
"""
from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import time
from datetime import date, datetime, timedelta, timezone

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import globex  # noqa: E402
import storage_guard  # noqa: E402
import tickdb  # noqa: E402
import tickdb2  # noqa: E402

DONE = ("COMPLETE", "MARKET_CLOSED") + tickdb2.DONE_STATUSES
REDO = ("PARTIAL", "CORRUPT", "UNVERIFIED", "SUSPECT")       # CONTRACT_UNCERTAIN: neu laden aendert nichts -> requalify
# Tagesdatei liegt vollstaendig vor, offen ist nur die Kontrakt-Zuordnung -> nicht neu laden (sonst "existiert bereits"),
# sondern spaeter per 'requalify' mit Rollkalender-Evidenz neu bewerten.
SETTLED_KEEP = ("CONTRACT_UNCERTAIN", "SOURCE_INVALID")   # SOURCE_INVALID: Quelldaten des Tages verletzen eine Pruefregel
SYSTEMATIC_RC = {3: "Konfiguration/Vorpruefung", 8: "Geschwindigkeit nicht setzbar", 9: "Kontrakt/Datentyp/Einstellungen (systematisch)"}
TRANSIENT_RC = {4: "Replay-Fenster/Transport", 5: "Bedienung (Modul/Datum)", 6: "Laden/Recorder-Instanz", 7: "Ladebereich/Ende"}


def now_utc() -> datetime:
    return datetime.now(timezone.utc)


def load_cfg(p: str) -> dict:
    with open(p, encoding="utf-8") as f:
        c = json.load(f)
    c.setdefault("instrument", "MNQ")
    c.setdefault("speed", "max")
    c.setdefault("replayMode", "ticks")
    c.setdefault("contract", "auto")
    c.setdefault("maxRetries", 2)
    c.setdefault("backoffSeconds", [60, 300])
    c.setdefault("minFreeGB", 20)
    c.setdefault("liveGuard", {"weekdays": [0, 1, 2, 3, 4], "blockedUtc": []})
    c.setdefault("rawRetention", "keep")       # keep | ticks_only | parquet_only (nur nach COMPLETE + Gegenpruefung)
    c.setdefault("order", "newest_first")
    c.setdefault("forwardFrom", "2026-12-14")    # ab hier Forward-Daten (Live-Recorder), nie im historischen Lauf
    appdata = os.environ.get("APPDATA", "")
    c.setdefault("atasCacheDir", os.path.join(appdata, "ATAS", "Cache_v2") if appdata else None)
    c.setdefault("minFreeGBCache", 15)
    c.setdefault("demoStatusFiles", [os.path.join(appdata, "FOB", "pulse-guard", "status.json"),
                                     os.path.join(appdata, "FOB", "atas-demo", "status.json")] if appdata else [])
    c.setdefault("demoStatusMaxAgeSeconds", 600)
    c["rollsPath"] = c.get("rollsPath") or globex.default_rolls_path()
    c.setdefault("source", "replay")             # replay (AtasReplayProbe) | api (FobApiProbe-Auftragsdateien, kein Replay)
    if c["source"] == "api":
        c.setdefault("apiInstrument", c["instrument"])          # Chart-Instrument der Probe: 'MNQ' = Endlos (#MNQH7), 'MNQH7' = Monat
        c.setdefault("apiTimeoutSeconds", 900)
        c.setdefault("apiPollSeconds", 2.0)
        # GENESIS-Importpipeline (tickdb2): Rohdatei -> eigenes Staging -> Parquet v2 -> Pruefung -> Backup -> Rohdatei weg
        c.setdefault("stagingDir", os.path.join(c.get("apiDir") or "", "_genesis_staging"))
        c.setdefault("backupRoot", None)          # anderes physisches Laufwerk; ohne Backup bleibt jede Rohdatei liegen
        c.setdefault("auditDir", None)            # Rohdaten-Stichproben (zstd, byte-genau geprueft)
        c.setdefault("auditDays", [])
        c.setdefault("reservesGB", {})
        c.setdefault("tempRawCapGB", 10)
        c.setdefault("needPerDayGB", {"db": 0.05, "backup": 0.05, "staging": 0.4})
        if not c.get("apiDir"):
            raise ValueError("Konfiguration: 'apiDir' fehlt (Ausgabeordner der FOB API-Probe, z. B. D:\\FOB-Ticks\\_api_probe)")
        cont_src = tickdb.globex_norm(c["apiInstrument"]) is None
        if cont_src and c["contract"] in ("auto", c["instrument"] + tickdb.CONTINUOUS_SUFFIX):
            c["contract"] = c["instrument"] + tickdb.CONTINUOUS_SUFFIX   # Endlos-Quelle -> immer als Endlos gekennzeichnet
        elif cont_src:
            raise ValueError("Konfiguration: Endlos-Quelle (apiInstrument ohne Monatscode) nur mit contract 'auto' bzw. "
                             f"'{c['instrument']}{tickdb.CONTINUOUS_SUFFIX}'")
        elif c["contract"] != tickdb.globex_norm(c["apiInstrument"]):
            raise ValueError("Konfiguration: Monats-Quelle verlangt contract = apiInstrument (kein Mischen)")
    needed = ("tickdbRoot", "stateDir") if c["source"] == "api" else ("probeExe", "tickdbRoot", "stateDir", "python", "collectorScript")
    for k in needed:
        if not c.get(k):
            raise ValueError(f"Konfiguration: '{k}' fehlt")
    check_root_separation(c)
    return c


def check_root_separation(c) -> None:
    """Endloskontrakt und Monatskontrakte nie in derselben Datenbank (fail-closed): ein Lauf auf '<Instr>.CONT' braucht
    eine Datenbank ohne Monatskontrakte und umgekehrt."""
    cont = tickdb.is_continuous_label(c["contract"])
    if cont and c["contract"] != c["instrument"] + tickdb.CONTINUOUS_SUFFIX:
        raise ValueError(f"Konfiguration: Endloskontrakt muss '{c['instrument']}{tickdb.CONTINUOUS_SUFFIX}' heissen")
    d = os.path.join(c["tickdbRoot"], c["instrument"])
    if not os.path.isdir(d):
        return
    other = [n for n in os.listdir(d) if os.path.isdir(os.path.join(d, n)) and tickdb.is_continuous_label(n) != cont]
    if other:
        raise ValueError(f"Konfiguration: Datenbank '{c['tickdbRoot']}' enthaelt bereits "
                         f"{'Monatskontrakte' if cont else 'Endloskontrakt-Daten'} ({', '.join(sorted(other)[:3])}) "
                         "-> eigene Datenbank verwenden (keine Vermischung)")


def state_path(c) -> str:
    return os.path.join(c["stateDir"], "download_state.json")


def load_state(c) -> dict:
    p = state_path(c)
    if os.path.exists(p):
        return json.load(open(p, encoding="utf-8"))
    return {"days": {}, "events": [], "paused": None}


def save_state(c, st) -> None:
    os.makedirs(c["stateDir"], exist_ok=True)
    st["updatedUtc"] = now_utc().strftime("%Y-%m-%dT%H:%M:%SZ")
    st["events"] = st["events"][-500:]
    tmp = state_path(c) + ".tmp"
    with open(tmp, "w", encoding="utf-8") as f:
        json.dump(st, f, indent=1)
    replace_retry(tmp, state_path(c))


def replace_retry(src: str, dst: str, tries: int = 40, wait: float = 0.25) -> None:
    """os.replace mit Wiederholung: unter Windows schlaegt das Ersetzen fehl, solange ein anderer Prozess die Zieldatei
    gerade offen hat (Monitor, Virenscanner, Indexdienst) - auch mit FILE_SHARE_DELETE. Kurz warten statt abstuerzen."""
    for i in range(tries):
        try:
            os.replace(src, dst); return
        except PermissionError:
            if i == tries - 1:
                raise
            time.sleep(wait)


def event(st, kind, msg, **kw):
    e = {"utc": now_utc().strftime("%Y-%m-%dT%H:%M:%SZ"), "kind": kind, "msg": msg} | kw
    st["events"].append(e)
    print(f"[{e['utc']}] {kind}: {msg}", flush=True)


def plan_days(c) -> list[dict]:
    rolls = globex.load_rolls(c["rollsPath"])
    start = date.fromisoformat(c["from"]); end = date.fromisoformat(c["to"])
    fwd = date.fromisoformat(c.get("forwardFrom") or "9999-12-31")
    if end >= fwd:
        end = fwd - timedelta(days=1)               # Forward-Zeitraum gehoert dem Live-Recorder
    out = []
    only = set(c.get("days") or [])               # optionale Tagesliste (z. B. Phase-A-Stichprobe) innerhalb von from..to
    for d in globex.days(start, end):
        if only and d.isoformat() not in only:
            continue
        s = globex.session(d)
        contract = c["contract"] if c["contract"] != "auto" else globex.front(c["instrument"], d, rolls)
        row = {"day": d.isoformat(), "kind": s.kind, "contract": contract,
               "startUtc": globex.iso(s.start_utc), "endUtc": globex.iso(s.end_utc), "note": s.note}
        if tickdb.is_continuous_label(contract):
            row["frontHint"] = globex.front(c["instrument"], d, rolls)   # Monat laut CME-Rollkalender (ATAS rollt nach Volumen)
        out.append(row)
    if c["order"] == "newest_first":
        out.reverse()
    return out


def existing_status(c, day: str, contract: str | None) -> str | None:
    if not contract:
        return None
    _, man = tickdb.day_paths(c["tickdbRoot"], c["instrument"], contract, date.fromisoformat(day))
    if os.path.exists(man):
        try:
            return json.load(open(man, encoding="utf-8"))["status"]
        except Exception:  # noqa: BLE001
            return "CORRUPT"
    return None


def cmd_plan(c) -> int:
    st = load_state(c)
    for p in plan_days(c):
        d = st["days"].setdefault(p["day"], {})
        d.update({k: p[k] for k in ("day", "kind", "contract", "startUtc", "endUtc", "note", "frontHint") if k in p})
        ex = existing_status(c, p["day"], p["contract"])
        if p["kind"] == "CLOSED":
            d["status"] = "MARKET_CLOSED"
        elif not p["contract"]:
            d["status"] = "UNAVAILABLE"; d["why"] = "kein Front-Kontrakt laut Rollkalender"
        elif ex:
            d["status"] = ex
        else:
            d.setdefault("status", "MISSING")
    save_state(c, st)
    print(json.dumps(summary(st), indent=1))
    return 0


def summary(st) -> dict:
    cnt = {}
    for d in st["days"].values():
        cnt[d.get("status", "?")] = cnt.get(d.get("status", "?"), 0) + 1
    return {"days": len(st["days"]), "byStatus": cnt, "paused": st.get("paused")}


def in_blocked_window(c, t: datetime, dur: timedelta) -> str | None:
    g = c["liveGuard"]
    end = t + dur
    probe = t
    while probe <= end:
        if probe.weekday() in g.get("weekdays", []):
            for a, b in g.get("blockedUtc", []):
                ha, ma = map(int, a.split(":")); hb, mb = map(int, b.split(":"))
                lo = probe.replace(hour=ha, minute=ma, second=0, microsecond=0)
                hi = probe.replace(hour=hb, minute=mb, second=0, microsecond=0)
                if lo <= probe < hi:
                    return f"{a}-{b} UTC"
        probe += timedelta(minutes=5)
    return None


def free_gb(path: str) -> float:
    os.makedirs(path, exist_ok=True)
    return shutil.disk_usage(path).free / 1e9


def _read_shared(path: str) -> str | None:
    """Liest eine Datei, die ein anderer Prozess jederzeit ersetzen darf (FILE_SHARE_READ|WRITE|DELETE unter Windows)."""
    if os.name != "nt":
        try:
            return open(path, encoding="utf-8").read()
        except OSError:
            return None
    import ctypes
    from ctypes import wintypes
    k32 = ctypes.WinDLL("kernel32", use_last_error=True)
    k32.CreateFileW.restype = wintypes.HANDLE
    k32.CreateFileW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD, wintypes.LPVOID, wintypes.DWORD, wintypes.DWORD, wintypes.HANDLE]
    h = k32.CreateFileW(path, 0x80000000, 0x1 | 0x2 | 0x4, None, 3, 0x80, None)
    if h == wintypes.HANDLE(-1).value or not h:
        return None
    try:
        import msvcrt
        fd = msvcrt.open_osfhandle(h, os.O_RDONLY)
        with open(fd, encoding="utf-8-sig", errors="replace") as f:
            return f.read()
    except OSError:
        k32.CloseHandle(h)
        return None


def demo_busy(c, now: datetime | None = None) -> str | None:
    """Schutz der laufenden Demo-Strategien: frische Statusdatei mit offener Position -> kein neuer Replay-Tag.
    Fehlt die Datei oder ist sie alt, laeuft die Strategie nicht (kein Grund zu warten)."""
    now = now or now_utc()
    for p in c.get("demoStatusFiles") or []:
        txt = _read_shared(p) if os.path.exists(p) else None
        if not txt:
            continue
        try:
            o = json.loads(txt)
        except ValueError:
            return f"{os.path.basename(os.path.dirname(p))}: Statusdatei nicht lesbar -> fail-closed"
        ts = o.get("utc") or o.get("updatedUtc")
        try:
            age = (now - datetime.fromisoformat(str(ts).replace("Z", "+00:00"))).total_seconds()
        except ValueError:
            continue
        if age > c.get("demoStatusMaxAgeSeconds", 600):
            continue
        name = os.path.basename(os.path.dirname(p))
        phase = str(o.get("phase") or "")
        if phase and phase.lower() != "flat":
            return f"{name}: Position offen (phase={phase})"
        # GENESIS: auch bei scharfer/gestarteter Strategie oder offenen Orders keinen neuen Auftrag
        if o.get("armed") is True:
            return f"{name}: Strategie scharf (armed)"
        if str(o.get("atasStrategyState") or o.get("atasState") or "").lower() == "started" or o.get("started") is True:
            return f"{name}: Strategie in ATAS gestartet"
        orders = o.get("openOrders", o.get("workingOrders"))
        if isinstance(orders, list) and orders or isinstance(orders, int) and orders > 0:
            return f"{name}: offene Orders"
    return None


def classify(rc: int, log: str) -> tuple[str, str]:
    if rc in SYSTEMATIC_RC:
        return "systematic", SYSTEMATIC_RC[rc]
    if "BLOCKER (systematisch)" in log:
        return "systematic", "systematischer Blocker laut Probe"
    if rc in TRANSIENT_RC:
        return "transient", TRANSIENT_RC[rc]
    return "transient", f"rc={rc}"


def blocker_line(log: str) -> str:
    m = [l for l in log.splitlines() if "BLOCKER" in l]
    return m[-1].strip()[:300] if m else ""


def _safe_id(s: str) -> str:
    return "".join(ch if ch.isalnum() else "_" for ch in s)    # wie FobApiProbe.Safe (Dateiname des Ergebnisses)


def _read_json(path: str):
    """Sofort wieder schliessen: Solange die Datei offen ist, kann die FOB API-Probe ihr Ergebnis nicht per Umbenennen
    (.tmp -> .json) ersetzen (Windows; auch mit FILE_SHARE_DELETE nicht). Das Zeitfenster bleibt so minimal; trifft es doch,
    greift _finished_tmp (2021-02-22)."""
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def _finished_tmp(c, rid: str, res_path: str, min_age: float = 30.0):
    """Rettung: Die Probe hat fertig gemeldet (Auftrag liegt als '<id>.fertig.*' in requests/done), das letzte Umbenennen
    Ergebnis.tmp -> Ergebnis.json ist aber gescheitert. Dann ist die .tmp das vollstaendige Ergebnis. Nur lesen, nichts aendern;
    die Tickdatei durchlaeuft danach die normale Pruefung je Trade."""
    tmp = res_path + ".tmp"
    done = os.path.join(c["apiDir"], "requests", "done")
    try:
        if time.time() - os.path.getmtime(tmp) < min_age:
            return None
        if not any(f.startswith(rid + ".fertig.") for f in os.listdir(done)):
            return None
        r = _read_json(tmp)
    except (OSError, ValueError):
        return None
    return r if r.get("result") == "fertig" and r.get("requestId") == _safe_id(rid) and r.get("finishedUtc") else None


def _staged_job(c, day: str, contract: str):
    """Abgebrochener Import (Absturz/Neustart) fuer diesen Tag mit vorhandener Rohdatei -> ohne neuen Download fortsetzen."""
    root = c["stagingDir"]
    if not os.path.isdir(root):
        return None
    for jid in sorted(os.listdir(root), reverse=True):
        jp = os.path.join(root, jid, "job.json")
        if not os.path.exists(jp):
            continue
        try:
            j = json.load(open(jp, encoding="utf-8"))
        except ValueError:
            continue
        if j.get("day") != day or j.get("contract") != contract or j.get("abandoned"):
            continue
        raw = os.path.join(root, jid, j.get("rawFile") or "-")
        if j.get("state") not in ("COMPLETE", "RAW_RETIRED", "RAW_DOWNLOADING") and os.path.exists(raw):
            return tickdb2.Job(root, jid), raw, j
        if j.get("state") == "RAW_DOWNLOADING" and j.get("request"):
            # Absturz waehrend des Wartens: Ergebnis liegt schon vor oder der Auftrag ist noch offen -> weiter warten
            rid = j["request"]
            res_p = os.path.join(c["apiDir"], "results", _safe_id(rid) + ".json")
            rq_dir = os.path.join(c["apiDir"], "requests")
            pending = os.path.isdir(rq_dir) and any(f == rid + ".json" or f.startswith(rid + ".json.taken")
                                                    for f in os.listdir(rq_dir))
            if os.path.exists(res_p) or os.path.exists(res_p + ".tmp") or pending:
                return tickdb2.Job(root, jid), None, j
            job = tickdb2.Job(root, jid); job.data["abandoned"] = now_utc().strftime("%Y-%m-%dT%H:%M:%SZ"); job.save()
    return None


def roll_day(c, day: str) -> bool | None:
    """CME-Rolltag: Front-Kontrakt weicht vom vorherigen Handelstag ab (None, wenn unbestimmbar)."""
    try:
        rolls = globex.load_rolls(c["rollsPath"])
        d0 = date.fromisoformat(day); p = d0 - timedelta(days=1)
        while not globex.session(p).is_trading:
            p -= timedelta(days=1)
        a, b = globex.front(c["instrument"], d0, rolls), globex.front(c["instrument"], p, rolls)
        return None if a is None or b is None else a != b
    except (OSError, ValueError):
        return None


def roll_window(c, day: str, before: int = 1, after: int = 5) -> bool | None:
    """Liegt der Tag im Rollfenster (CME-Rolltermin -before .. +after Handelstage)? None, wenn kein Kalender greift."""
    try:
        rolls = globex.load_rolls(c["rollsPath"])
    except (OSError, ValueError):
        return None
    d0 = date.fromisoformat(day)
    if not rolls or d0 < rolls[0].roll - timedelta(days=14) or d0 > rolls[-1].roll + timedelta(days=14):
        return None
    for r in rolls:
        lo, hi = r.roll, r.roll
        for _ in range(before):
            lo -= timedelta(days=1)
            while not globex.session(lo).is_trading:
                lo -= timedelta(days=1)
        for _ in range(after):
            hi += timedelta(days=1)
            while not globex.session(hi).is_trading:
                hi += timedelta(days=1)
        if lo <= d0 <= hi:
            return True
    return False


def run_day_api(c, st, d: dict, dry: bool) -> str:
    """Ein Handelstag ueber die ATAS-API: Auftragsdatei fuer die FOB API-Probe schreiben, auf das Ergebnis warten, dann die
    GENESIS-Importpipeline (tickdb2): Rohdatei ins eigene Staging, Parquet v2, Pruefung je Trade, Backup, Rohdatei erst
    danach entfernen. Kein Replay, keine Bedienung von ATAS. Die Probe muss auf einem Chart mit exakt 'apiInstrument' laufen."""
    day = d["day"]; contract = d["contract"]
    resumed = None if dry else _staged_job(c, day, contract)
    secs = 0
    if resumed and resumed[1] is not None:
        job, raw_path, jd = resumed
        res = jd.get("result") or {}
        event(st, "resume", f"{day}: Import aus Staging fortgesetzt ({job.id}, Zustand {jd.get('state')})")
    else:
        if resumed:                                   # Download-Schritt unterbrochen: denselben Auftrag weiter verfolgen
            job, _, jd = resumed
            rid, req_utc = jd["request"], jd["requestUtc"]
            rq = os.path.join(c["apiDir"], "requests", rid + ".json")
            event(st, "resume", f"{day}: offener API-Auftrag {rid} wird weiter verfolgt (kein neuer Auftrag)")
        else:
            rid = f"dlm-{contract}-{day}-{now_utc():%Y%m%dT%H%M%SZ}"
            req = {"id": rid, "instrument": c["apiInstrument"], "emptyRetries": 2,
                   "windows": [{"from": d["startUtc"], "to": d["endUtc"]}]}
            if dry:
                event(st, "dry-run", f"{day} {contract}: API-Auftrag (nicht geschrieben)", request=req)
                return "dry"
            rq_dir = os.path.join(c["apiDir"], "requests"); os.makedirs(rq_dir, exist_ok=True)
            rq = os.path.join(rq_dir, rid + ".json")
            req_utc = now_utc().strftime("%Y-%m-%dT%H:%M:%SZ")
            job = tickdb2.Job(c["stagingDir"], _safe_id(rid))
            job.set("RAW_DOWNLOADING", day=day, contract=contract, request=rid, requestUtc=req_utc)
            with open(rq + ".tmp", "w", encoding="utf-8") as f:
                json.dump(req, f)
            os.replace(rq + ".tmp", rq)
        res_path = os.path.join(c["apiDir"], "results", _safe_id(rid) + ".json")
        t0 = time.monotonic(); res = None
        while time.monotonic() - t0 < c["apiTimeoutSeconds"]:
            if os.path.exists(res_path):
                try:
                    r = _read_json(res_path)
                    if r.get("result"):
                        res = r; break
                except (OSError, ValueError):
                    pass
            r = _finished_tmp(c, rid, res_path)
            if r:
                event(st, "rescue", f"{day}: Probe meldet fertig, Ergebnis lag nur als .tmp vor (Umbenennen gescheitert) -> .tmp gelesen")
                res = r; break
            time.sleep(c["apiPollSeconds"])
        secs = round(time.monotonic() - t0)
        d.setdefault("attempts", []).append({"utc": now_utc().strftime("%Y-%m-%dT%H:%M:%SZ"), "source": "api", "seconds": secs,
                                             "request": os.path.basename(rq), "job": job.id})
        if res is None:
            if os.path.exists(rq):                       # nie angenommen: zurueckziehen, damit er spaeter nicht ungeplant laeuft
                try: os.replace(rq, rq + ".verfallen")
                except OSError: pass
            why = "API-Probe hat den Auftrag nicht angenommen (laeuft sie auf einem Chart mit Instrument " \
                  f"'{c['apiInstrument']}'?)" if os.path.exists(rq + ".verfallen") else "API-Probe: keine Antwort im Zeitlimit"
            d["lastError"] = {"kind": "transient", "why": why}
            return "transient"
        if res.get("result") != "fertig" or res.get("instrument") != c["apiInstrument"] or res.get("isReplay") is not False:
            d["lastError"] = {"kind": "transient", "why": f"API-Ergebnis: {res.get('result')} / Instrument {res.get('instrument')}"
                                                          f" / isReplay {res.get('isReplay')}"}
            return "transient"
        steps = [x for x in res.get("steps", []) if not x.get("superseded")]
        if not steps or not steps[-1].get("tickFile"):
            d["lastError"] = {"kind": "transient", "why": "API-Ergebnis ohne Tickdatei"}
            return "transient"
        step = steps[-1]
        if not step.get("answered") or step.get("errors"):
            d["lastError"] = {"kind": "transient", "why": f"API-Antwort unvollstaendig: {step.get('errors')}"}
            return "transient"
        try:
            job, raw_path = tickdb2.stage_raw(c["apiDir"], c["stagingDir"], job.id, step["tickFile"], req_utc)
        except PermissionError:
            d["lastError"] = {"kind": "transient", "why": "Tickdatei noch geoeffnet (Schreiber nicht fertig)"}
            return "transient"
        job.data["result"] = {k: res.get(k) for k in ("probe", "instrument", "tickSize", "isReplay", "requestId")} | {"step": step}
        job.save()
        res = job.data["result"]
    step = res.get("step") or {}
    sess = globex.session(date.fromisoformat(day))
    req_from, req_to = str(step.get("requestedFromUtc")), str(step.get("requestedToUtc"))
    covers = req_from[:19] <= globex.iso(sess.start_utc)[:19] and req_to[:19] >= globex.iso(sess.end_utc)[:19]
    ev = {"contractVerified": True, "dataTypeVerified": True, "replayEndProven": bool(step.get("answered")) and covers,
          "contractKind": "continuous" if tickdb.is_continuous_label(contract) else "month",
          "apiAnswered": step.get("answered"), "apiSeconds": step.get("seconds"), "apiTicks": step.get("ticks"),
          "requestedFromUtc": req_from, "requestedToUtc": req_to, "requestCoversSession": covers,
          "sourceInstrument": res.get("instrument"), "frontHint": d.get("frontHint"), "rollDay": roll_day(c, day),
          "rollWindow": roll_window(c, day)}
    m = tickdb2.import_staged(job, raw_path, c["tickdbRoot"], c.get("backupRoot"), date.fromisoformat(day), contract,
                              c["instrument"], float(res.get("tickSize") or 0.25),
                              {"dataSource": "atas_api_cumulative", "atasDataType": "CumulativeTrades", "probe": res.get("probe"),
                               "request": job.data.get("request")},
                              ev, audit_dir=c.get("auditDir"), audit_days=tuple(c.get("auditDays") or ()),
                              replace=d.get("redo", False) or os.path.exists(tickdb.day_paths(
                                  c["tickdbRoot"], c["instrument"], contract, date.fromisoformat(day))[0]) and resumed is not None)
    prev = d.get("contentSha256")
    d.update({"status": m["status"], "statusReasons": m["statusReasons"], "trades": m["trades"], "bytes": m["file"]["bytes"],
              "recording": job.data.get("rawFile"), "probeSeconds": secs, "apiSeconds": step.get("seconds"),
              "contentSha256": m["file"]["contentSha256"], "job": job.id,
              "rawRetired": job.data.get("state") == "RAW_RETIRED", "rawKeptBecause": job.data.get("rawKeptBecause")})
    # gleicher Inhalt wie beim letzten Versuch: Abweichung liegt an der Quelle (z. B. reproduzierbare Server-Luecke) ->
    # nicht endlos neu laden
    d["apiStable"] = m["status"] not in DONE and prev == m["file"]["contentSha256"]
    d.pop("lastError", None)
    return "ok"


def run_day(c, st, d: dict, dry: bool) -> str:
    if c.get("source") == "api":
        return run_day_api(c, st, d, dry)
    day = d["day"]; contract = d["contract"]
    work = os.path.join(c["stateDir"], "jobs", day)
    os.makedirs(work, exist_ok=True)
    cfg = {"session": f"DB_{contract}", "year": int(day[:4]), "speed": c["speed"], "replayMode": c["replayMode"],
           "expectContract": "continuous" if tickdb.is_continuous_label(contract) else contract,
           "expectDataType": "ticks", "appendCollection": False,
           "collectionDir": work, "python": c["python"], "collectorScript": c["collectorScript"],
           "windows": [{"startUtc": d["startUtc"], "endUtc": d["endUtc"]}]}
    if c.get("autoRepeat") is not None:
        cfg["autoRepeat"] = c["autoRepeat"]
    if c.get("loadTimeoutSeconds"):
        cfg["loadTimeoutSeconds"] = c["loadTimeoutSeconds"]
    cfg_path = os.path.join(work, "probe_config.json")
    json.dump(cfg, open(cfg_path, "w", encoding="utf-8"), indent=1)
    if dry:
        event(st, "dry-run", f"{day} {contract}: Probe-Konfiguration geschrieben", config=cfg_path)
        return "dry"
    for f in os.listdir(work):                     # Ergebnis eines frueheren Versuchs nie als neues werten
        if f.startswith("job_result_") and f.endswith(".json"):
            os.replace(os.path.join(work, f), os.path.join(work, f + f".old-{now_utc():%Y%m%dT%H%M%SZ}"))
    log_path = os.path.join(work, f"probe_{now_utc():%Y%m%dT%H%M%SZ}.txt")
    env = dict(os.environ, ATAS_COLLECTOR_STOPFILE=os.path.join(c["stateDir"], "STOP"))
    t0 = time.monotonic()
    exe = c["probeExe"] if isinstance(c["probeExe"], list) else [c["probeExe"]]
    rc = subprocess.run(exe + ["collect", cfg_path, log_path], env=env,
                        stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL).returncode
    secs = round(time.monotonic() - t0)
    log = open(log_path, encoding="utf-8", errors="replace").read() if os.path.exists(log_path) else ""
    d.setdefault("attempts", []).append({"utc": now_utc().strftime("%Y-%m-%dT%H:%M:%SZ"), "rc": rc, "seconds": secs,
                                         "log": os.path.relpath(log_path, c["stateDir"]), "blocker": blocker_line(log)})
    results = [f for f in os.listdir(work) if f.startswith("job_result_") and f.endswith(".json")]
    if rc != 0 or not results:
        kind, why = classify(rc if rc != 0 else 6, log)
        d["lastError"] = {"kind": kind, "why": why, "rc": rc, "blocker": blocker_line(log)}
        return kind
    jr = json.load(open(os.path.join(work, sorted(results)[-1]), encoding="utf-8"))
    ev = {k: jr.get(k) for k in ("contractVerified", "dataTypeVerified", "replayEndProven", "replaySecurity", "atasDataType",
                                 "speedRequested", "speedChosen", "runId", "probe")}
    ev["probeSeconds"] = secs
    m = tickdb.ingest(c["tickdbRoot"], jr["recordingDir"], contract, date.fromisoformat(day), "atas_replay",
                      c["replayMode"], jr.get("speedChosen") or c["speed"], jr.get("atasDataType"), ev,
                      instrument=c["instrument"], replace=d.get("redo", False))
    d.update({"status": m["status"], "statusReasons": m["statusReasons"], "trades": m["trades"], "bytes": m["file"]["bytes"],
              "recording": jr["recording"], "probeSeconds": secs})
    d.pop("lastError", None)
    if c["rawRetention"] in ("ticks_only", "parquet_only") and m["status"] == "COMPLETE":
        man = os.path.join(c["tickdbRoot"], m["file"]["path"]).replace(".parquet", ".manifest.json")
        v = tickdb.verify_day(c["tickdbRoot"], man)
        if v["ok"]:
            d["rawRetention"] = reduce_raw(jr["recordingDir"], c["rawRetention"] == "parquet_only")
        else:
            d["rawRetention"] = {"removedBytes": 0, "skipped": "Gegenpruefung fehlgeschlagen: " + v.get("why", "?")}
    return "ok"


def reduce_raw(rec_dir: str, drop_ticks: bool = False) -> dict:
    """Nur nach erfolgreicher Pruefung (COMPLETE + Parquet-Gegenpruefung): Orderbuch/BBO/Kumulierte/Bar-Stroeme DIESER
    neuen Aufnahme entfernen; meta.json und summary.json bleiben immer (Rueckverfolgbarkeit), ticks.ndjson bleibt ausser
    bei parquet_only (Rohaufnahme ~4 GB/Tag, ticks.ndjson ~0,9 GB/Tag). Nie fuer Altbestand aufgerufen."""
    removed = {}
    names = ["dom.ndjson", "bbo.ndjson", "cumtrades.ndjson", "bars.ndjson", "ticks.csv"] + (["ticks.ndjson"] if drop_ticks else [])
    for fn in names:
        p = os.path.join(rec_dir, fn)
        if os.path.exists(p):
            removed[fn] = os.path.getsize(p); os.remove(p)
    return {"removedBytes": sum(removed.values()), "removed": sorted(removed)}


def _pid_alive(pid: int) -> bool:
    """Prozess lebt? Unter Windows ueber OpenProcess/GetExitCodeProcess (os.kill(pid, 0) wuerde dort beenden!)."""
    if pid <= 0:
        return False
    if os.name == "nt":
        import ctypes
        k = ctypes.windll.kernel32
        h = k.OpenProcess(0x1000, False, pid)          # PROCESS_QUERY_LIMITED_INFORMATION
        if not h:
            return False
        code = ctypes.c_ulong()
        ok = k.GetExitCodeProcess(h, ctypes.byref(code)); k.CloseHandle(h)
        return bool(ok) and code.value == 259          # STILL_ACTIVE
    try:
        os.kill(pid, 0); return True
    except OSError:
        return False


def acquire_lock(c) -> str | None:
    """Ein Lauf je Zustandsordner. Rueckgabe: Fehlertext, wenn bereits ein lebender Lauf existiert."""
    os.makedirs(c["stateDir"], exist_ok=True)
    lk = os.path.join(c["stateDir"], "run.lock")
    if os.path.exists(lk):
        try:
            other = json.load(open(lk, encoding="utf-8"))
        except Exception:  # noqa: BLE001
            other = {}
        if _pid_alive(int(other.get("pid", 0))) and int(other.get("pid", 0)) != os.getpid():
            return f"Es laeuft bereits ein Download (PID {other.get('pid')}, seit {other.get('sinceUtc')})."
    json.dump({"pid": os.getpid(), "sinceUtc": now_utc().strftime("%Y-%m-%dT%H:%M:%SZ")}, open(lk, "w", encoding="utf-8"))
    return None


def release_lock(c) -> None:
    try:
        os.remove(os.path.join(c["stateDir"], "run.lock"))
    except OSError:
        pass


def cmd_run(c, max_days: int | None, dry: bool) -> int:
    busy = acquire_lock(c)
    if busy:
        print(busy, file=sys.stderr); return 11
    try:
        return _cmd_run(c, max_days, dry)
    finally:
        release_lock(c)


def _cmd_run(c, max_days: int | None, dry: bool) -> int:
    cmd_plan(c)
    st = load_state(c)
    stop = os.path.join(c["stateDir"], "STOP")
    if os.path.exists(stop):                       # Rest eines frueheren Stopps -> sonst endet jeder neue Lauf sofort
        os.remove(stop); event(st, "start", "alte STOP-Datei vom letzten Stopp entfernt")
    for k, d in st["days"].items():               # abgebrochener frueherer Lauf (Absturz/Neustart): Tag wieder offen
        if d.get("status") == "DOWNLOADING":
            d["status"] = "PARTIAL" if d.get("trades") else "MISSING"
            event(st, "recover", f"{k}: war DOWNLOADING ohne laufenden Prozess -> {d['status']} (wird erneut geladen)")
    if st.get("paused"):
        event(st, "pause", "Lauf ist pausiert (Grund siehe 'paused'); zum Fortsetzen 'paused' in der Zustandsdatei leeren oder 'resume' nutzen.")
        save_state(c, st); return 10
    last_err = None
    done = 0
    for p in plan_days(c):
        d = st["days"][p["day"]]
        if d.get("status") in DONE or d.get("status") in SETTLED_KEEP or d.get("status") == "UNAVAILABLE" or d.get("apiStable"):
            continue
        if max_days is not None and done >= max_days:
            break
        if os.path.exists(stop):
            event(st, "stop", "STOP-Datei gefunden -> kontrolliert beendet (vor dem naechsten Tag)."); break
        if c["source"] == "api":
            need = c["needPerDayGB"]
            problems = storage_guard.check([(c["tickdbRoot"], need["db"] * 1e9), (c.get("backupRoot"), need["backup"] * 1e9),
                                            (c["stagingDir"], need["staging"] * 1e9)], c["reservesGB"],
                                           staging=c["stagingDir"], temp_cap_gb=c["tempRawCapGB"])
            if problems:
                st["paused"] = "Speicher: " + " | ".join(problems); event(st, "pause", st["paused"]); break
        elif free_gb(c["tickdbRoot"]) < c["minFreeGB"]:
            st["paused"] = f"Speicher: unter {c['minFreeGB']} GB frei"; event(st, "pause", st["paused"]); break
        cache = c.get("atasCacheDir")
        if cache and os.path.isdir(cache) and free_gb(cache) < c["minFreeGBCache"]:
            st["paused"] = f"ATAS-Cache-Laufwerk: unter {c['minFreeGBCache']} GB frei ({cache})"; event(st, "pause", st["paused"]); break
        busy = demo_busy(c)
        if busy and c.get("liveGuardMode", "stop") == "wait":
            event(st, "demo-guard", f"{p['day']}: {busy} -> warte (STOP-Datei beendet)"); save_state(c, st)
            while busy and not os.path.exists(stop):
                time.sleep(30); busy = demo_busy(c)
            if os.path.exists(stop):
                event(st, "stop", "STOP-Datei waehrend der Demo-Wartezeit -> beendet."); break
        elif busy:
            event(st, "demo-guard", f"{p['day']}: {busy} -> kein Start (Lauf endet hier)"); break
        est = timedelta(seconds=c.get("estimatedSecondsPerDay", 1800))
        blocked = in_blocked_window(c, now_utc(), est)
        if blocked and c.get("liveGuardMode", "stop") == "wait":
            event(st, "live-guard", f"{p['day']}: Live-Fenster {blocked} -> warte (STOP-Datei beendet)"); save_state(c, st)
            while blocked and not os.path.exists(stop):
                time.sleep(30); blocked = in_blocked_window(c, now_utc(), est)
            if os.path.exists(stop):
                event(st, "stop", "STOP-Datei waehrend der Live-Wartezeit -> beendet."); break
        elif blocked:
            event(st, "live-guard", f"{p['day']}: Start wuerde das Live-Fenster {blocked} beruehren -> kein Start (Lauf endet hier)")
            break
        tries = 0
        # Vorhandene, nicht fertige Tagesdatei (PARTIAL/CORRUPT/UNVERIFIED) wird ersetzt (alte Datei gesichert). Vor dem Status
        # DOWNLOADING merken, sonst geht die Information verloren.
        # Auch eine vorhandene Datei mit anderem offenen Status (z. B. MISSING-Platzhalter nach leerer Antwort, Lauf danach
        # abgestuerzt) wird ersetzt - sonst pausiert der Import mit "Tagesdatei existiert bereits".
        has_file = bool(d.get("contract")) and os.path.exists(tickdb.day_paths(
            c["tickdbRoot"], c["instrument"], d["contract"], date.fromisoformat(p["day"]))[0])
        d["redo"] = d.get("status") in REDO or bool(d.get("redo")) or has_file
        while True:
            d["status"] = "DOWNLOADING"; save_state(c, st)
            event(st, "start", f"{p['day']} {d['contract']} [{d['startUtc']} .. {d['endUtc']}) Versuch {tries + 1}")
            try:
                res = run_day(c, st, d, dry)
            except tickdb2.SourceDataError as e:       # Inhalt dieses einen Tages ungueltig -> Tag markieren, weiter
                d["lastError"] = {"kind": "source", "why": f"Quelldaten: {e}"}; res = "source"
            except Exception as e:  # noqa: BLE001
                d["lastError"] = {"kind": "systematic", "why": f"Ingest/Pruefung: {e}"}; res = "systematic"
            if res in ("ok", "dry"):
                if res == "dry":
                    d["status"] = "MISSING"
                d.pop("redo", None)
                event(st, "done", f"{p['day']}: {d['status']} ({d.get('trades', 0)} Trades, {d.get('probeSeconds', 0)} s)")
                last_err = None; done += 1; break
            err = d["lastError"]
            d["status"] = "PARTIAL" if d.get("trades") else "MISSING"
            if res == "systematic":
                st["paused"] = f"{p['day']}: systematischer Fehler: {err['why']} | {err.get('blocker', '')}"
                event(st, "pause", st["paused"]); save_state(c, st); return 10
            if res == "source" and last_err != err["why"]:
                # Rohdatei bleibt im Staging (kein Bereinigen, kein Ersatz). Derselbe Quellfehler am Folgetag pausiert unten.
                d["status"] = "SOURCE_INVALID"
                event(st, "source-invalid", f"{p['day']}: {err['why']} -> SOURCE_INVALID (Rohdatei bleibt im Staging), weiter")
                last_err = err["why"]; break
            if last_err and last_err == err["why"]:
                st["paused"] = f"{p['day']}: derselbe Fehler wie am Vortag ({err['why']}) -> Pause statt Wiederholungsschleife"
                event(st, "pause", st["paused"]); save_state(c, st); return 10
            if tries >= c["maxRetries"]:
                event(st, "give-up", f"{p['day']}: {err['why']} nach {tries + 1} Versuchen -> Tag offen, weiter"); last_err = err["why"]; break
            wait = c["backoffSeconds"][min(tries, len(c["backoffSeconds"]) - 1)]
            event(st, "retry", f"{p['day']}: {err['why']} -> neuer Versuch in {wait} s"); save_state(c, st)
            time.sleep(wait); tries += 1
        save_state(c, st)
    save_state(c, st)
    print(json.dumps(summary(st), indent=1))
    return 0


def cmd_status(c) -> int:
    st = load_state(c)
    out = summary(st) | {"estimate": tickdb.estimate(c["tickdbRoot"]) if os.path.isdir(c["tickdbRoot"]) else None,
                         "lastEvents": st["events"][-10:]}
    secs = [d["probeSeconds"] for d in st["days"].values() if d.get("probeSeconds") and d.get("status") in DONE]
    if secs:
        avg = sum(secs) / len(secs)
        open_days = sum(1 for d in st["days"].values() if d.get("status") not in DONE + ("UNAVAILABLE",))
        out["timing"] = {"measuredDays": len(secs), "secondsPerDayAvg": round(avg), "openDays": open_days,
                         "hoursRemainingEstimate": round(open_days * avg / 3600, 1)}
    print(json.dumps(out, indent=1))
    return 0


def cmd_report(c, out_dir: str | None) -> int:
    """Qualitaetsbericht je Handelstag aus den Manifesten (nur lesen)."""
    st = load_state(c)
    rows = []
    for day, d in sorted(st["days"].items()):
        con = d.get("contract")
        m = None
        if con:
            _, man = tickdb.day_paths(c["tickdbRoot"], c["instrument"], con, date.fromisoformat(day))
            if os.path.exists(man):
                m = json.load(open(man, encoding="utf-8"))
        cov = (m or {}).get("sessionCoveragePct") or {}
        rows.append({"tag": day, "kontrakt": con, "status": (m or {}).get("status") or d.get("status"),
                     "trades": (m or {}).get("trades"), "volumen": (m or {}).get("volume"),
                     "asien": cov.get("Asien"), "london": cov.get("London"), "newYork": cov.get("New York"), "spaet": cov.get("Spaet"),
                     "groessteLueckeS": (m or {}).get("maxGapSeconds"), "generiertVerdacht": ((m or {}).get("generatedTicks") or {}).get("suspected"),
                     "ohneAggressor": (m or {}).get("tradesWithoutAggressor"), "doppelteSeq": ((m or {}).get("recorderSequence") or {}).get("duplicates"),
                     "bytes": ((m or {}).get("file") or {}).get("bytes"), "probeSekunden": d.get("probeSeconds"),
                     "gruende": "; ".join((m or {}).get("statusReasons") or ([d["lastError"]["why"]] if d.get("lastError") else []))})
    out_dir = out_dir or os.path.join(c["stateDir"], "report")
    os.makedirs(out_dir, exist_ok=True)
    import csv
    with open(os.path.join(out_dir, "quality.csv"), "w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=list(rows[0].keys()) if rows else ["tag"], delimiter=";")
        w.writeheader(); w.writerows(rows)
    fmt = lambda v: "-" if v is None else str(v)  # noqa: E731
    lines = ["# Qualitaetsbericht Tick-Datenbank", "", f"Stand {now_utc():%Y-%m-%dT%H:%M:%SZ} - {len(rows)} Tage", "",
             "| Tag | Kontrakt | Status | Trades | Asien | London | NY | Spaet | Luecke s | generiert? | ohne Aggr. | dopp. Seq | Datei | Gruende |",
             "|---|---|---|---:|---:|---:|---:|---:|---:|---|---:|---:|---:|---|"]
    for r in rows:
        lines.append("| " + " | ".join(fmt(r[k]) for k in ("tag", "kontrakt", "status", "trades", "asien", "london", "newYork", "spaet",
                                                             "groessteLueckeS", "generiertVerdacht", "ohneAggressor", "doppelteSeq", "bytes", "gruende")) + " |")
    open(os.path.join(out_dir, "quality.md"), "w", encoding="utf-8").write("\n".join(lines) + "\n")
    print(json.dumps({"days": len(rows), "out": out_dir}))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("cmd", choices=["plan", "run", "status", "resume", "report"])
    ap.add_argument("--out")
    ap.add_argument("--config", required=True)
    ap.add_argument("--max-days", type=int)
    ap.add_argument("--dry-run", action="store_true")
    ap.add_argument("--log", help="Ausgabe in diese Datei anhaengen (Start aus der Oberflaeche, ohne Konsole)")
    a = ap.parse_args(argv)
    if a.log:
        os.makedirs(os.path.dirname(os.path.abspath(a.log)), exist_ok=True)
        sys.stdout = sys.stderr = open(a.log, "a", encoding="utf-8", buffering=1)
    c = load_cfg(a.config)
    if a.cmd == "plan":
        return cmd_plan(c)
    if a.cmd == "status":
        return cmd_status(c)
    if a.cmd == "report":
        return cmd_report(c, a.out)
    if a.cmd == "resume":
        st = load_state(c); event(st, "resume", f"Pause aufgehoben (war: {st.get('paused')})"); st["paused"] = None; save_state(c, st)
        return cmd_run(c, a.max_days, a.dry_run)
    return cmd_run(c, a.max_days, a.dry_run)


if __name__ == "__main__":
    raise SystemExit(main())
