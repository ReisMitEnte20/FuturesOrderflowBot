"""Download-Manager fuer die lokale MNQ-Tickdatenbank (ATAS-Replay als Quelle, nicht handelnd).

Ein Auftrag = ein CME-Globex-Handelstag eines Monatskontrakts. Ablauf je Tag:
  1. Sitzung + Front-Kontrakt bestimmen (globex.py, Rollkalender). Kein Handelstag -> MARKET_CLOSED.
  2. Probe-Auftrag (AtasReplayProbe collect, Datenbank-Modus) mit fail-closed Erwartung an Kontrakt + Datentyp.
  3. Aufnahme -> Parquet (tickdb.ingest): erneut lesen, Pruefsumme, Status, Manifest, Katalog.
Wiederaufnahme: Zustandsdatei; fertige Tage (COMPLETE/MARKET_CLOSED) werden nie erneut geladen.
Fehler: systematische Fehler (Kontrakt/Datentyp/Speed/Einstellungen/Konfiguration) pausieren SOFORT; voruebergehende Fehler
werden hoechstens 2x mit wachsender Wartezeit wiederholt; derselbe Fehler an zwei Tagen hintereinander pausiert ebenfalls.
Nie 250x denselben Fehler wiederholen. Schutz der Live-Aufnahme: in gesperrten UTC-Fenstern wird kein Tag gestartet.
Stopp: Datei <state>/STOP (auch von der Oberflaeche); die Probe beendet den laufenden Tag kontrolliert.

  python -I dlm.py plan   --config dm.json
  python -I dlm.py run    --config dm.json [--max-days N] [--dry-run]
  python -I dlm.py status --config dm.json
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
import tickdb  # noqa: E402

DONE = ("COMPLETE", "MARKET_CLOSED")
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
    c["rollsPath"] = c.get("rollsPath") or globex.default_rolls_path()
    for k in ("probeExe", "tickdbRoot", "stateDir", "python", "collectorScript"):
        if not c.get(k):
            raise ValueError(f"Konfiguration: '{k}' fehlt")
    return c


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
    os.replace(tmp, state_path(c))


def event(st, kind, msg, **kw):
    e = {"utc": now_utc().strftime("%Y-%m-%dT%H:%M:%SZ"), "kind": kind, "msg": msg} | kw
    st["events"].append(e)
    print(f"[{e['utc']}] {kind}: {msg}", flush=True)


def plan_days(c) -> list[dict]:
    rolls = globex.load_rolls(c["rollsPath"])
    start = date.fromisoformat(c["from"]); end = date.fromisoformat(c["to"])
    out = []
    for d in globex.days(start, end):
        s = globex.session(d)
        contract = c["contract"] if c["contract"] != "auto" else globex.front(c["instrument"], d, rolls)
        out.append({"day": d.isoformat(), "kind": s.kind, "contract": contract,
                    "startUtc": globex.iso(s.start_utc), "endUtc": globex.iso(s.end_utc), "note": s.note})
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
        d.update({k: p[k] for k in ("day", "kind", "contract", "startUtc", "endUtc", "note")})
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


def run_day(c, st, d: dict, dry: bool) -> str:
    day = d["day"]; contract = d["contract"]
    work = os.path.join(c["stateDir"], "jobs", day)
    os.makedirs(work, exist_ok=True)
    cfg = {"session": f"DB_{contract}", "year": int(day[:4]), "speed": c["speed"], "replayMode": c["replayMode"],
           "expectContract": contract, "expectDataType": "ticks", "appendCollection": False,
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
                      instrument=c["instrument"], replace=d.get("status") in ("PARTIAL", "CORRUPT", "UNVERIFIED"))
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
        if d.get("status") in DONE or d.get("status") == "UNAVAILABLE":
            continue
        if max_days is not None and done >= max_days:
            break
        if os.path.exists(stop):
            event(st, "stop", "STOP-Datei gefunden -> kontrolliert beendet (vor dem naechsten Tag)."); break
        if free_gb(c["tickdbRoot"]) < c["minFreeGB"]:
            st["paused"] = f"Speicher: unter {c['minFreeGB']} GB frei"; event(st, "pause", st["paused"]); break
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
        while True:
            d["status"] = "DOWNLOADING"; save_state(c, st)
            event(st, "start", f"{p['day']} {d['contract']} [{d['startUtc']} .. {d['endUtc']}) Versuch {tries + 1}")
            try:
                res = run_day(c, st, d, dry)
            except Exception as e:  # noqa: BLE001
                d["lastError"] = {"kind": "systematic", "why": f"Ingest/Pruefung: {e}"}; res = "systematic"
            if res in ("ok", "dry"):
                if res == "dry":
                    d["status"] = "MISSING"
                event(st, "done", f"{p['day']}: {d['status']} ({d.get('trades', 0)} Trades, {d.get('probeSeconds', 0)} s)")
                last_err = None; done += 1; break
            err = d["lastError"]
            d["status"] = "PARTIAL" if d.get("trades") else "MISSING"
            if res == "systematic":
                st["paused"] = f"{p['day']}: systematischer Fehler: {err['why']} | {err.get('blocker', '')}"
                event(st, "pause", st["paused"]); save_state(c, st); return 10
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
    secs = [d["probeSeconds"] for d in st["days"].values() if d.get("probeSeconds") and d.get("status") == "COMPLETE"]
    if secs:
        avg = sum(secs) / len(secs)
        open_days = sum(1 for d in st["days"].values() if d.get("status") not in DONE + ("UNAVAILABLE",))
        out["timing"] = {"measuredDays": len(secs), "secondsPerDayAvg": round(avg), "openDays": open_days,
                         "hoursRemainingEstimate": round(open_days * avg / 3600, 1)}
    print(json.dumps(out, indent=1))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("cmd", choices=["plan", "run", "status", "resume"])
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
    if a.cmd == "resume":
        st = load_state(c); event(st, "resume", f"Pause aufgehoben (war: {st.get('paused')})"); st["paused"] = None; save_state(c, st)
        return cmd_run(c, a.max_days, a.dry_run)
    return cmd_run(c, a.max_days, a.dry_run)


if __name__ == "__main__":
    raise SystemExit(main())
