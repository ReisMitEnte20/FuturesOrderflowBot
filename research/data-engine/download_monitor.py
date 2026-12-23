"""Kleiner, rein lesender Fortschritts-Monitor fuer den GENESIS-Tickdownload (dlm.py).

Start:  python download_monitor.py --config <dm.json> [--port 5911] [--open]
Zeigt im Browser (nur 127.0.0.1): Fortschritt gesamt und je Jahr, aktuellen Tag, Tempo/Restzeit, Status-Zaehlung,
Problemtage mit Begruendung, Fehler-/Warnmeldungen aus Ereignissen und Logs, freien Speicher.

Sicherheit: liest Statusdateien mit FILE_SHARE_READ|WRITE|DELETE, damit das atomare Ersetzen (os.replace) durch den
laufenden Download nie blockiert wird. Einzige Eingriffe (Knoepfe, nur mit Sitzungstoken + Host-Pruefung):
  Stoppen  -> legt <stateDir>/STOP an; dlm beendet sich kontrolliert VOR dem naechsten Tag (der laufende Tag wird fertig).
  Starten  -> startet 'dlm.py run' mit derselben Konfiguration, nur wenn kein Lauf aktiv und nicht pausiert ist.
Fertige Tage werden beim Neustart uebersprungen, abgebrochene Tage aus dem Staging fortgesetzt (dlm-Resume).
"""
from __future__ import annotations

import argparse
import json
import os
import re
import secrets
import shutil
import statistics
import subprocess
import sys
import threading
import time
import webbrowser
from collections import Counter
from datetime import datetime, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dlm  # noqa: E402  (eigene Module, nur lesende Funktionen genutzt)

try:                                  # Systemzustand + Forschungsregister (optional; fehlen -> Felder bleiben leer)
    import resource_guard as rg  # noqa: E402
except Exception:  # noqa: BLE001
    rg = None
try:
    sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "genesis-engine"))
    import research_register as rreg  # noqa: E402
except Exception:  # noqa: BLE001
    rreg = None

ERR_RE = re.compile(r"(fehler|error|traceback|exception|fail|corrupt|abbruch|abgebrochen|blockiert|verfallen|timeout|"
                    r"partial|suspect|uncertain|warn)", re.I)
OK_STATUSES = set(dlm.DONE)
LOG_TAIL_BYTES = 256 * 1024


def tail_lines(path: str, n: int) -> list[str]:
    txt = dlm._read_shared(path)
    if not txt:
        return []
    return txt[-LOG_TAIL_BYTES:].splitlines()[-n:]


class Monitor:
    def __init__(self, cfg_path: str):
        self.cfg_path = cfg_path
        self._plan_cache: tuple[str, list[dict]] | None = None
        self._size_cache: tuple[float, dict] = (0.0, {})
        self._man_cache: dict[str, tuple[float, int, int, str]] = {}   # Pfad -> (mtime, Dateibytes, Rohbytes, Tag)
        self._man_ts = 0.0; self._man_val: dict = {}
        self._io_prev: tuple[float, int, int] | None = None

    def cfg(self) -> dict:
        return dlm.load_cfg(self.cfg_path)

    def _alive(self, c: dict) -> tuple[bool, dict | None]:
        txt = dlm._read_shared(os.path.join(c["stateDir"], "run.lock"))
        try:
            lock = json.loads(txt) if txt else None
        except ValueError:
            lock = None
        return (bool(lock) and dlm._pid_alive(int(lock.get("pid", 0)))), lock

    def stop(self) -> dict:
        c = self.cfg()
        alive, _ = self._alive(c)
        if not alive:
            return {"ok": False, "msg": "Kein laufender Download."}
        p = os.path.join(c["stateDir"], "STOP")
        with open(p, "w", encoding="utf-8") as f:
            f.write(f"Stopp angefordert ueber Download-Monitor {datetime.now(timezone.utc):%Y-%m-%dT%H:%M:%SZ}\n")
        return {"ok": True, "msg": "Stopp angefordert: der aktuelle Tag wird noch fertig, dann endet der Download."}

    def start(self, resume: bool = False) -> dict:
        c = self.cfg()
        alive, _ = self._alive(c)
        if alive:
            return {"ok": False, "msg": "Download laeuft bereits."}
        raw = dlm._read_shared(dlm.state_path(c))
        st = json.loads(raw) if raw else {}
        if st.get("paused") and not resume:
            return {"ok": False, "msg": f"Lauf ist pausiert ({st['paused']}) - erst Ursache pruefen, dann 'Pause aufheben'."}
        script = os.path.join(os.path.dirname(os.path.abspath(__file__)), "dlm.py")
        cmd = [sys.executable, "-I", script, "resume" if st.get("paused") else "run", "--config", os.path.abspath(self.cfg_path),
               "--log", os.path.join(c["stateDir"], "run.log")]
        flags = 0
        if os.name == "nt":   # unabhaengig vom Monitor weiterlaufen (Monitor schliessen beendet den Download nicht)
            flags = subprocess.DETACHED_PROCESS | subprocess.CREATE_NEW_PROCESS_GROUP | subprocess.CREATE_NO_WINDOW
        subprocess.Popen(cmd, cwd=c["stateDir"], stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                         stderr=subprocess.DEVNULL, close_fds=True, creationflags=flags)
        return {"ok": True, "msg": ("Pause aufgehoben, " if st.get("paused") else "") +
                "Download gestartet (fertige Tage werden uebersprungen)."}

    def plan(self, c: dict) -> list[dict]:
        key = json.dumps([c.get("from"), c.get("to"), c.get("days"), c.get("forwardFrom")])
        if not self._plan_cache or self._plan_cache[0] != key:
            self._plan_cache = (key, dlm.plan_days(c))
        return self._plan_cache[1]

    def sizes(self, c: dict) -> dict:
        ts, val = self._size_cache
        if time.time() - ts < 60:
            return val
        out = {}
        for label, p in (("Datenbank", c.get("tickdbRoot")), ("Backup", c.get("backupRoot")), ("Staging", c.get("stagingDir"))):
            if not p or not os.path.isdir(p):
                continue
            total = 0
            for root, _, files in os.walk(p):
                for f in files:
                    try:
                        total += os.path.getsize(os.path.join(root, f))
                    except OSError:
                        pass
            try:
                du = shutil.disk_usage(p)
                free = du.free / 1e9
            except OSError:
                free = None
            out[label] = {"path": p, "gb": round(total / 1e9, 3), "freeGB": None if free is None else round(free, 1),
                          "drive": os.path.splitdrive(os.path.abspath(p))[0]}
        self._size_cache = (time.time(), out)
        return out

    def compression(self, c: dict) -> dict:
        """Kompressionsersparnis aus den Tages-Manifesten (Rohbytes der Quelle vs. Parquet-Dateibytes). 60 s Cache."""
        if time.time() - self._man_ts < 60:
            return self._man_val
        root = c.get("tickdbRoot"); files = 0; fb = 0; rb = 0
        if root and os.path.isdir(root):
            for r, _, fs in os.walk(root):
                for f in fs:
                    if not f.endswith(".manifest.json"):
                        continue
                    path = os.path.join(r, f)
                    try:
                        mt = os.path.getmtime(path)
                        hit = self._man_cache.get(path)
                        if not hit or hit[0] != mt:
                            with open(path, encoding="utf-8") as fh:
                                m = json.load(fh)
                            hit = (mt, int((m.get("file") or {}).get("bytes") or 0),
                                   int((m.get("verification") or {}).get("rawBytes") or 0), f[:10])
                            self._man_cache[path] = hit
                    except (OSError, ValueError):
                        continue
                    if hit[1] and hit[2]:
                        files += 1; fb += hit[1]; rb += hit[2]
        self._man_val = {"days": files, "parquetBytes": fb, "rawBytes": rb,
                         "ratio": round(rb / fb, 1) if fb else None,
                         "savedBytes": rb - fb if fb else None}
        self._man_ts = time.time()
        return self._man_val

    def system(self) -> dict | None:
        if rg is None:
            return None
        try:
            snap = rg.snapshot()
        except Exception as e:  # noqa: BLE001
            return {"error": repr(e)}
        io = snap.get("io"); now = time.time()
        if io:
            if self._io_prev:
                dt = max(now - self._io_prev[0], 1e-3)
                snap["ioRate"] = {"readBytesPerSec": (io["readBytes"] - self._io_prev[1]) / dt,
                                  "writeBytesPerSec": (io["writeBytes"] - self._io_prev[2]) / dt}
            self._io_prev = (now, io["readBytes"], io["writeBytes"])
        return snap

    @staticmethod
    def register() -> dict | None:
        if rreg is None:
            return None
        try:
            return {"counts": rreg.counts(), "freeze": rreg.verify_freeze()}
        except Exception as e:  # noqa: BLE001
            return {"error": repr(e)}

    def status(self) -> dict:
        c = self.cfg()
        raw = dlm._read_shared(dlm.state_path(c))
        st = json.loads(raw) if raw else {"days": {}, "events": [], "paused": None}
        days = st.get("days", {})
        plan = self.plan(c)
        planned = {p["day"] for p in plan}

        # Fortschritt gesamt + je Jahr (nur geplanter Bereich aus dm.json)
        def queued(d: dict) -> bool:          # noch nicht bearbeitet (kein Problem, nur noch nicht dran)
            return not d or (d.get("status") in (None, "MISSING") and not d.get("attempts"))

        per_year: dict[str, Counter] = {}
        done = 0
        for p in plan:
            y = p["day"][:4]
            cy = per_year.setdefault(y, Counter())
            cy["planned"] += 1
            d = days.get(p["day"], {})
            s = d.get("status")
            if p.get("kind") == "CLOSED" or s in ("MARKET_CLOSED", "HOLIDAY"):
                cy["closed"] += 1
            if s in OK_STATUSES:
                cy["ok"] += 1; done += 1
            elif queued(d) or s == "DOWNLOADING":
                cy["queued"] += 1
            else:
                cy["problem"] += 1
        status_cnt = Counter("OFFEN (noch nicht dran)" if queued(d) else d.get("status", "?")
                             for d in days.values() if d["day"] in planned)
        status_cnt["OFFEN (noch nicht dran)"] += sum(1 for p in plan if p["day"] not in days)
        if not status_cnt["OFFEN (noch nicht dran)"]:
            del status_cnt["OFFEN (noch nicht dran)"]

        # Aktueller Tag, Tempo, Restzeit
        ev = st.get("events", [])
        current = None
        dl = [d for d in days.values() if d.get("status") == "DOWNLOADING"]
        if dl:
            d = dl[0]
            since = next((e["utc"] for e in reversed(ev) if e.get("kind") == "start" and e.get("msg", "").startswith(d["day"])),
                         st.get("updatedUtc"))
            n_try = len(d.get("attempts", [])) + 1
            current = {"utc": since, "msg": f"{d['day']} ({d.get('kind')}, {d.get('frontHint') or d.get('contract')}) "
                                             f"Versuch {n_try}"}
        done_ts = [datetime.strptime(e["utc"], "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)
                   for e in ev if e.get("kind") == "done"][-31:]
        per_day = None
        if len(done_ts) >= 3:
            per_day = statistics.median((b - a).total_seconds() for a, b in zip(done_ts, done_ts[1:]))
        remaining = sum(1 for p in plan if days.get(p["day"], {}).get("status") not in OK_STATUSES
                        and not days.get(p["day"], {}).get("apiStable"))
        eta_s = per_day * remaining if per_day else None

        # Laufender Prozess?
        alive, lock = self._alive(c)
        stop_requested = os.path.exists(os.path.join(c["stateDir"], "STOP"))
        upd = st.get("updatedUtc")
        stale_s = None
        if upd:
            stale_s = (datetime.now(timezone.utc) - datetime.strptime(upd, "%Y-%m-%dT%H:%M:%SZ")
                       .replace(tzinfo=timezone.utc)).total_seconds()

        # Problemtage
        problems = []
        for d in sorted(days.values(), key=lambda x: x["day"], reverse=True):
            s = d.get("status")
            if s in OK_STATUSES or s == "DOWNLOADING" or queued(d) or d["day"] not in planned:
                continue
            problems.append({"day": d["day"], "status": s, "kind": d.get("kind"), "trades": d.get("trades"),
                             "attempts": len(d.get("attempts", [])), "apiStable": d.get("apiStable"),
                             "reasons": d.get("statusReasons") or ([d.get("error")] if d.get("error") else [])})

        # Fehler-/Warnmeldungen: Ereignisse ausser normalem start/done + auffaellige Logzeilen
        alerts = []
        for e in ev:
            k = e.get("kind", "")
            msg = e.get("msg", "")
            if k == "start" or (k == "done" and not ERR_RE.search(msg)):
                continue
            alerts.append({"utc": e.get("utc"), "src": "Ereignis", "kind": k, "msg": msg})
        log_files = {"run.log": os.path.join(c["stateDir"], "run.log")}
        for f in sorted(os.listdir(c["stateDir"])):
            if f.endswith(".log") and f not in log_files:
                log_files[f] = os.path.join(c["stateDir"], f)
        logs = {}
        for name, p in log_files.items():
            lines = tail_lines(p, 400)
            logs[name] = lines[-40:]
            for ln in lines:
                if (ERR_RE.search(ln) and not re.match(r"\[\S+\]\s*(start|done):", ln)   # start/done kommen aus den Ereignissen
                        and not re.match(r'\s*["{}\]]', ln)):                          # JSON-Zusammenfassungen ueberspringen
                    m = re.match(r"\[(\S+)\]\s*(.*)", ln)
                    alerts.append({"utc": m.group(1) if m else None, "src": name, "kind": "log",
                                   "msg": (m.group(2) if m else ln)[:400]})
        seen = set(); uniq = []
        for a in alerts:
            key = (a["utc"], a["msg"])
            if key not in seen:
                seen.add(key); uniq.append(a)
        uniq.sort(key=lambda a: a["utc"] or "", reverse=True)

        # Offene Anfragen an die API-Probe
        pending = []
        req_dir = os.path.join(c.get("apiDir") or "", "requests")
        if os.path.isdir(req_dir):
            pending = sorted(f for f in os.listdir(req_dir) if f.endswith(".json"))

        closed = sum(v.get("closed", 0) for v in per_year.values())
        trading = len(plan) - closed
        trading_ok = sum(v.get("ok", 0) - v.get("closed", 0) for v in per_year.values())
        problem_days = sum(v.get("problem", 0) for v in per_year.values())
        years_complete = sorted(y for y, v in per_year.items() if v.get("ok", 0) == v.get("planned", 0))
        years_any = sorted(y for y, v in per_year.items() if v.get("ok", 0) > v.get("closed", 0))
        reg_info = self.register()
        runs = ((reg_info or {}).get("counts") or {}).get("runs")
        if remaining:
            phase = "Datenaufbau: historischer Download läuft" if alive else "Datenaufbau: Download angehalten"
        else:
            phase = "Datenaufbau abgeschlossen"
        phase += "; Strategietests: " + ("noch keine Läufe im Register" if not runs else f"{runs} Läufe protokolliert")
        research = {
            "phase": phase,
            "tradingDaysPlanned": trading, "closedDays": closed, "weekdaysPlanned": len(plan),
            "tradingDaysDone": trading_ok, "tradingDaysOpen": trading - trading_ok - problem_days,
            "problemDays": problem_days,
            "yearsComplete": years_complete, "yearsWithData": years_any,
            "compression": self.compression(c),
            "system": self.system(),
            "register": reg_info,
        }

        return {
            "research": research,
            "nowUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
            "config": {"from": c.get("from"), "to": c.get("to"), "order": c.get("order"), "path": self.cfg_path},
            "process": {"alive": alive, "pid": lock.get("pid") if lock else None,
                        "sinceUtc": lock.get("sinceUtc") if lock else None,
                        "stateUpdatedUtc": upd, "stateAgeSeconds": stale_s, "paused": st.get("paused"),
                        "stopRequested": stop_requested},
            "progress": {"planned": len(plan), "ok": done, "remaining": remaining,
                         "secondsPerDay": per_day, "etaSeconds": eta_s,
                         "perYear": {y: dict(v) for y, v in sorted(per_year.items(), reverse=True)}},
            "current": current,
            "statusCounts": dict(status_cnt.most_common()),
            "trades": sum(d.get("trades") or 0 for d in days.values() if d["day"] in planned),
            "problems": problems,
            "alerts": uniq[:150],
            "logs": logs,
            "pendingRequests": pending,
            "storage": self.sizes(c),
        }


PAGE = r"""<!DOCTYPE html><html lang="de"><head><meta charset="utf-8"><title>GENESIS Research Command Center</title>
<meta name="viewport" content="width=device-width,initial-scale=1">
<style>
:root{--bg:#f6f7f9;--card:#fff;--ink:#1d2330;--muted:#5d6778;--line:#e3e6eb;--acc:#2f6fdb;--ok:#2e8540;--warn:#b7791f;--bad:#c53030;--track:#e9edf3}
@media (prefers-color-scheme:dark){:root{--bg:#14171c;--card:#1c2027;--ink:#e6e9ee;--muted:#9aa4b2;--line:#2b313b;--acc:#6b9bff;--ok:#4fb36a;--warn:#e0a84a;--bad:#ef6b6b;--track:#2b313b}}
*{box-sizing:border-box}body{margin:0;font:14px/1.45 system-ui,Segoe UI,sans-serif;background:var(--bg);color:var(--ink)}
header{padding:14px 20px;display:flex;gap:16px;align-items:center;border-bottom:1px solid var(--line);background:var(--card)}
h1{font-size:17px;margin:0}.pill{padding:3px 10px;border-radius:999px;font-weight:600;font-size:12px;border:1px solid currentColor}
.ok{color:var(--ok)}.warn{color:var(--warn)}.bad{color:var(--bad)}.muted{color:var(--muted)}
main{padding:16px 20px;display:grid;gap:14px;grid-template-columns:repeat(auto-fit,minmax(340px,1fr))}
.card{background:var(--card);border:1px solid var(--line);border-radius:10px;padding:14px 16px}
.card h2{font-size:13px;text-transform:uppercase;letter-spacing:.04em;color:var(--muted);margin:0 0 10px}
.big{font-size:30px;font-weight:700}.wide{grid-column:1/-1}
.bar{height:10px;background:var(--track);border-radius:5px;overflow:hidden;display:flex;gap:2px}
.bar i{display:block;height:100%}.bar .o{background:var(--acc);border-radius:5px 0 0 5px}.bar .p{background:var(--warn)}
.row{display:grid;grid-template-columns:48px 1fr 92px;gap:10px;align-items:center;margin:6px 0}
table{width:100%;border-collapse:collapse;font-size:13px}td,th{text-align:left;padding:5px 6px;border-bottom:1px solid var(--line);vertical-align:top}
th{color:var(--muted);font-weight:600}pre{margin:0;max-height:340px;overflow:auto;font:12px/1.4 Consolas,monospace;white-space:pre-wrap}
.kv{display:grid;grid-template-columns:auto 1fr;gap:4px 14px}.tabs button{background:none;border:1px solid var(--line);color:var(--ink);border-radius:6px;padding:3px 9px;margin-right:6px;cursor:pointer}
.tabs button.on{border-color:var(--acc);color:var(--acc)}
.btn{font:inherit;font-weight:600;padding:6px 14px;border-radius:7px;border:1px solid var(--line);background:var(--card);color:var(--ink);cursor:pointer}
.btn:disabled{opacity:.4;cursor:default}
</style></head><body>
<header><h1>GENESIS Research Command Center</h1><span id="run" class="pill">…</span><span id="upd" class="muted"></span>
<span style="margin-left:auto;display:flex;gap:8px;align-items:center"><span id="actmsg" class="muted"></span>
<button class="btn" id="bstop" onclick="act('stop')">■ Stoppen</button><button class="btn" id="bstart">▶ Starten</button></span></header>
<div id="pausewhy" class="warn" style="display:none;padding:10px 20px;border-bottom:1px solid var(--line)"></div>
<main>
<section class="card wide"><h2>Research Command Center</h2><div id="phase" style="margin-bottom:10px"></div>
<div style="display:grid;gap:14px;grid-template-columns:repeat(auto-fit,minmax(240px,1fr))">
<div class="kv" id="ccdata"></div><div class="kv" id="ccsys"></div><div class="kv" id="ccreg"></div></div>
<h2 style="margin-top:14px">Forschungsprozesse <span class="muted" style="text-transform:none">(beim Resource Guard angemeldet)</span></h2><table id="ccproc"></table></section>
<section class="card"><h2>Fortschritt</h2><div class="big" id="pct">–</div><div class="bar" style="margin:8px 0"><i class="o" id="pbar"></i></div>
<div class="kv" id="prog"></div></section>
<section class="card"><h2>Gerade</h2><div class="kv" id="cur"></div></section>
<section class="card"><h2>Status der Tage</h2><table id="stat"></table></section>
<section class="card"><h2>Speicher</h2><table id="sto"></table></section>
<section class="card wide"><h2>Je Jahr <span class="muted" style="text-transform:none">(blau = fertig, gelb = Problem)</span></h2><div id="years"></div></section>
<section class="card wide"><h2>Problemtage</h2><table id="prob"></table></section>
<section class="card wide"><h2>Fehler &amp; Warnungen</h2><table id="alerts"></table></section>
<section class="card wide"><h2>Log</h2><div class="tabs" id="tabs"></div><pre id="log"></pre></section>
</main>
<script>
const GOOD=new Set(["COMPLETE","COMPLETE_VERIFIED","COMPLETE_SINGLE_SOURCE","COMPLETE_THIN_MARKET","HOLIDAY","MARKET_CLOSED"]);
const esc=s=>String(s??"").replace(/[&<>"]/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;"}[c]));
const loc=u=>u?new Date(u).toLocaleString("de-DE"):"–";
const dur=s=>{if(s==null)return"–";s=Math.round(s);const h=Math.floor(s/3600),m=Math.floor(s%3600/60);return h?`${h} h ${m} min`:m?`${m} min ${s%60} s`:`${s} s`};
const n=x=>x==null?"–":Number(x).toLocaleString("de-DE");
const cls=s=>GOOD.has(s)?"ok":/^OFFEN|DOWNLOADING/.test(s)?"muted":/CORRUPT|MISSING|FAIL/.test(s)?"bad":"warn";
let logTab="run.log",last=null;
function kv(el,rows){el.innerHTML=rows.map(([k,v])=>`<span class="muted">${k}</span><span>${v}</span>`).join("")}
const gb=b=>b==null?"–":(b/1e9).toLocaleString("de-DE",{maximumFractionDigits:2})+" GB";
function cc(d){
 const r=d.research;if(!r)return;
 document.getElementById("phase").innerHTML=`<b>Aktuelle Phase:</b> ${esc(r.phase)}`;
 const c=r.compression||{};
 kv(document.getElementById("ccdata"),[["Trades in der Datenbank",(d.trades/1e9).toLocaleString("de-DE",{maximumFractionDigits:3})+" Mrd."],
  ["Handelstage fertig",`${n(r.tradingDaysDone)} / ${n(r.tradingDaysPlanned)}`],
  ["Börse geschlossen",`${n(r.closedDays)} Tage (zählen nicht als fehlend)`],
  ["Noch nicht geladen",n(r.tradingDaysOpen)+" Handelstage"],["Mit Datenproblem",`<span class="${r.problemDays?"warn":"ok"}">${n(r.problemDays)} Tage</span>`],
  ["Jahre vollständig",esc(r.yearsComplete.join(", ")||"noch keins")],["Jahre mit Daten",esc(r.yearsWithData.join(", ")||"–")],
  ["Kompression",c.ratio?`${gb(c.rawBytes)} roh → ${gb(c.parquetBytes)} (${c.ratio.toLocaleString("de-DE")}×, ${n(c.days)} Tage mit Manifest)`:"–"]]);
 const s=r.system;
 if(s&&!s.error){const L=s.limits||{},ram=s.ram,pr=s.pressure;
  kv(document.getElementById("ccsys"),[["CPU",s.cpuPercent.toFixed(0)+" %"],
   ["RAM",`${ram.usedPercent.toFixed(0)} % belegt · ${gb(ram.availableBytes)} frei von ${gb(ram.totalBytes)}`],
   ["Forschung RAM",`${gb(s.researchRssBytes)} von max. ${gb(L.researchBudgetBytes)}`],
   ["Guard-Zustand",`<span class="${pr==="OK"?"ok":pr==="PAUSE"?"warn":"bad"}">${esc(pr)}</span> (Pause unter ${gb(L.minFreeBytes)} frei)`],
   ["Auslagerung",gb(s.swap.usedBytes)+" belegt"],
   ["Disk-IO",s.ioRate?`lesen ${(s.ioRate.readBytesPerSec/1e6).toFixed(1)} MB/s · schreiben ${(s.ioRate.writeBytesPerSec/1e6).toFixed(1)} MB/s`:"wird gemessen …"]]);
  const ps=(s.processes||[]).slice().sort((x,y)=>(y.alive-x.alive)||String(y.heartbeatUtc).localeCompare(String(x.heartbeatUtc))).slice(0,8);
  const nAlive=ps.filter(p=>p.alive).length;
  document.getElementById("ccproc").innerHTML=(nAlive?"":'<tr><td colspan="5" class="muted">Gerade kein Forschungsprozess aktiv. Zuletzt beendet:</td></tr>')+
   (ps.length?"<tr><th>Name</th><th>PID</th><th>Aufgabe</th><th>RAM</th><th>Status</th></tr>"+ps
   .map(p=>`<tr><td>${esc(p.name)}</td><td>${p.pid}</td><td>${esc(p.task||"")}</td><td>${p.alive?gb(p.rssBytes):"–"}</td><td class="${p.alive?"ok":"muted"}">${p.alive?"läuft · "+esc(p.status||""):"beendet · "+esc(p.status||"")} <span class="muted">${loc(p.heartbeatUtc)}</span></td></tr>`).join(""):"");
 }else document.getElementById("ccsys").innerHTML=`<span class="muted">Systemwerte nicht verfügbar ${esc(s&&s.error||"")}</span>`;
 const g=r.register;
 if(g&&!g.error){const f=g.freeze||{};
  kv(document.getElementById("ccreg"),[["Forschungsregister",f.frozen?(f.ok?'<span class="ok">eingefroren, unverändert</span>':'<span class="bad">GEÄNDERT nach Einfrieren</span>'):'<span class="warn">nicht eingefroren</span>'],
   ["Getestete Strategien",n(g.counts.strategies)],["Konfigurationen",n(g.counts.configurations)],["Protokollierte Läufe",n(g.counts.runs)]]);
 }else document.getElementById("ccreg").innerHTML=`<span class="muted">Register nicht lesbar ${esc(g&&g.error||"")}</span>`;
}
function render(d){
 cc(d);
 last=d;const p=d.process,g=d.progress;
 const run=document.getElementById("run");
 if(p.alive&&p.stopRequested){run.textContent="STOPPT NACH AKTUELLEM TAG";run.className="pill warn"}
 else if(p.alive){run.textContent="LÄUFT";run.className="pill ok"}
 else if(p.paused){run.textContent="PAUSIERT";run.className="pill warn"}
 else{run.textContent=g.remaining?"GESTOPPT":"FERTIG";run.className="pill "+(g.remaining?"muted":"ok")}
 document.getElementById("bstop").disabled=!p.alive||p.stopRequested;
 const bs=document.getElementById("bstart");
 bs.disabled=p.alive||!g.remaining; bs.textContent=p.paused?"▶ Pause aufheben & starten":"▶ Starten";
 bs.onclick=()=>p.paused?(confirm("Der Download ist pausiert:\n\n"+p.paused+"\n\nPause aufheben und weiterladen?")&&act("resume")):act("start");
 const pr=document.getElementById("pausewhy"); pr.style.display=p.paused&&!p.alive?"block":"none"; pr.textContent="Pausiert: "+(p.paused||"");
 document.getElementById("upd").textContent=`Stand der Statusdatei: ${loc(p.stateUpdatedUtc)} (vor ${dur(p.stateAgeSeconds)})`;
 const pct=g.planned?100*g.ok/g.planned:0;
 document.getElementById("pct").textContent=pct.toFixed(1)+" %";document.getElementById("pbar").style.width=pct+"%";
 kv(document.getElementById("prog"),[["Bereich",`${d.config.from} … ${d.config.to}`],["Fertig",`${n(g.ok)} / ${n(g.planned)} Tage`],
  ["Offen",n(g.remaining)+" Tage"],["Tempo",g.secondsPerDay?dur(g.secondsPerDay)+" pro Tag":"–"],
  ["Restzeit ca.",dur(g.etaSeconds)],["Trades gesamt",n(d.trades)]]);
 const c=d.current;
 kv(document.getElementById("cur"),[["Prozess",p.alive?`PID ${p.pid} seit ${loc(p.sinceUtc)}`:"kein laufender Download"],
  ["Aktueller Tag",c?esc(c.msg):"–"],["Läuft seit",c?dur((Date.now()-new Date(c.utc))/1000):"–"],
  ["Wartende API-Anfragen",d.pendingRequests.length?esc(d.pendingRequests.join(", ")):"keine"]]);
 document.getElementById("stat").innerHTML="<tr><th>Status</th><th>Tage</th></tr>"+Object.entries(d.statusCounts)
  .map(([s,k])=>`<tr><td class="${cls(s)}">${esc(s)}</td><td>${n(k)}</td></tr>`).join("");
 document.getElementById("sto").innerHTML="<tr><th></th><th>Belegt</th><th>Frei auf Laufwerk</th></tr>"+Object.entries(d.storage)
  .map(([k,v])=>`<tr><td>${k} <span class="muted">${esc(v.drive)}</span></td><td>${v.gb.toFixed(2)} GB</td><td>${v.freeGB??"–"} GB</td></tr>`).join("");
 document.getElementById("years").innerHTML=Object.entries(g.perYear).map(([y,v])=>{const o=v.ok||0,pr=v.problem||0,t=v.planned||1;
  return `<div class="row"><b>${y}</b><div class="bar"><i class="o" style="width:${100*o/t}%"></i><i class="p" style="width:${100*pr/t}%"></i></div><span>${o}/${t}${pr?` · <span class="warn">${pr} Probl.</span>`:""}</span></div>`}).join("");
 document.getElementById("prob").innerHTML=d.problems.length?"<tr><th>Tag</th><th>Status</th><th>Trades</th><th>Versuche</th><th>Grund</th></tr>"+d.problems
  .map(r=>`<tr><td>${r.day}</td><td class="${cls(r.status)}">${esc(r.status)}${r.apiStable?' <span class="muted">(API stabil, kein Neuversuch)</span>':""}</td><td>${n(r.trades)}</td><td>${r.attempts}</td><td>${esc((r.reasons||[]).join("; "))}</td></tr>`).join("")
  :'<tr><td class="ok">Keine Problemtage.</td></tr>';
 document.getElementById("alerts").innerHTML=d.alerts.length?"<tr><th>Zeit</th><th>Quelle</th><th>Art</th><th>Meldung</th></tr>"+d.alerts
  .map(a=>`<tr><td>${loc(a.utc)}</td><td>${esc(a.src)}</td><td>${esc(a.kind)}</td><td>${esc(a.msg)}</td></tr>`).join("")
  :'<tr><td class="ok">Keine Fehler oder Warnungen.</td></tr>';
 const names=Object.keys(d.logs);if(!names.includes(logTab))logTab=names[0];
 document.getElementById("tabs").innerHTML=names.map(k=>`<button class="${k===logTab?"on":""}" onclick="logTab='${k}';render(last)">${k}</button>`).join("");
 const pre=document.getElementById("log");pre.textContent=(d.logs[logTab]||[]).join("\n");pre.scrollTop=pre.scrollHeight;
}
const TOKEN="__TOKEN__";
async function act(what){
 if(what==="stop"&&!confirm("Download stoppen?\n\nDer gerade laufende Tag wird noch fertig geladen und gesichert, danach endet der Download. Mit »Starten« geht es später genau dort weiter."))return;
 const m=document.getElementById("actmsg");m.textContent="…";
 try{const r=await fetch("/api/"+what,{method:"POST",headers:{"X-Monitor-Token":TOKEN}});const j=await r.json();m.textContent=j.msg;m.className=j.ok?"ok":"bad"}
 catch(e){m.textContent="Fehler: "+e;m.className="bad"}
 setTimeout(tick,800);
}
async function tick(){try{const r=await fetch("/api/status");render(await r.json())}catch(e){const el=document.getElementById("run");el.textContent="MONITOR GETRENNT";el.className="pill bad"}}
tick();setInterval(tick,5000);
</script></body></html>"""


def make_handler(mon: Monitor, port: int):
    lock = threading.Lock()
    token = secrets.token_urlsafe(24)                      # neu bei jedem Monitorstart, steht nur in der eigenen Seite
    hosts = {f"127.0.0.1:{port}", f"localhost:{port}"}

    class H(BaseHTTPRequestHandler):
        def log_message(self, *a):
            pass

        def _trusted(self) -> bool:
            # Schutz gegen fremde Webseiten (CSRF/DNS-Rebinding): Host, Herkunft und Sitzungstoken muessen passen
            if self.headers.get("Host") not in hosts:
                return False
            origin = self.headers.get("Origin")
            if origin and origin not in {f"http://{h}" for h in hosts}:
                return False
            return secrets.compare_digest(self.headers.get("X-Monitor-Token", ""), token)

        def do_POST(self):
            if self.path not in ("/api/stop", "/api/start", "/api/resume"):
                return self._send(404, b"not found", "text/plain")
            if not self._trusted():
                return self._send(403, json.dumps({"ok": False, "msg": "verweigert"}).encode(), "application/json")
            try:
                with lock:
                    res = mon.stop() if self.path == "/api/stop" else mon.start(resume=self.path == "/api/resume")
                return self._send(200, json.dumps(res).encode("utf-8"), "application/json")
            except Exception as e:
                return self._send(500, json.dumps({"ok": False, "msg": repr(e)}).encode("utf-8"), "application/json")

        def _send(self, code: int, body: bytes, ctype: str):
            self.send_response(code)
            self.send_header("Content-Type", ctype)
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            self.wfile.write(body)

        def do_GET(self):
            if self.headers.get("Host") not in hosts:
                return self._send(403, b"forbidden", "text/plain")
            if self.path in ("/", "/index.html"):
                return self._send(200, PAGE.replace("__TOKEN__", token).encode("utf-8"), "text/html; charset=utf-8")
            if self.path == "/api/status":
                try:
                    with lock:
                        data = mon.status()
                    return self._send(200, json.dumps(data).encode("utf-8"), "application/json")
                except Exception as e:  # Monitor darf nie abstuerzen
                    return self._send(500, json.dumps({"error": repr(e)}).encode("utf-8"), "application/json")
            self._send(404, b"not found", "text/plain")

    return H


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description="Rein lesender Fortschritts-Monitor fuer dlm.py")
    ap.add_argument("--config", required=True, help="dm.json des Downloads")
    ap.add_argument("--port", type=int, default=5911)
    ap.add_argument("--open", action="store_true", help="Browser oeffnen")
    ap.add_argument("--once", action="store_true", help="Status einmal als JSON ausgeben und beenden")
    a = ap.parse_args(argv)
    mon = Monitor(a.config)
    if a.once:
        s = mon.status(); s.pop("logs", None)
        print(json.dumps(s, indent=1, ensure_ascii=False)[:6000])
        return 0
    srv = ThreadingHTTPServer(("127.0.0.1", a.port), make_handler(mon, a.port))
    url = f"http://127.0.0.1:{a.port}/"
    print(f"Download-Monitor: {url}  (Strg+C beendet nur den Monitor, nicht den Download)", flush=True)
    if a.open:
        webbrowser.open(url)
    try:
        srv.serve_forever()
    except KeyboardInterrupt:
        pass
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
