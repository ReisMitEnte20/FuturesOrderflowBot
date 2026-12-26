"""Research Resource Guard – zentrale Ressourcen-Begrenzung fuer alle GENESIS-Forschungsprozesse.

Anlass: Am 23.12.2026 hat eine unbeschraenkte DuckDB-Fensterabfrage ueber die ganze Tickdatenbank (~400 Mio. Zeilen)
den Rechner (32 GB RAM, Auslagerungsdatei auf HDD) zum Absturz gebracht. Dieses Modul verhindert das strukturell.

Regeln (aus der tatsaechlichen Hardware abgeleitet, siehe limits()):
  * alle Forschungsprozesse zusammen hoechstens RESEARCH_MAX_FRAC (60 %) des physischen RAM
  * mindestens MIN_FREE_FRAC (25 %) des RAM bleiben fuer Windows, ATAS, Recorder, Dashboard frei
    -> darunter: automatische PAUSE, Fortsetzen sobald wieder genug frei ist
  * unter HARD_FREE_FRAC (15 %) frei oder Forschungs-RAM > Budget laenger als ABORT_AFTER_S: kontrollierter Abbruch
    (Exception GuardAbort, Checkpoint bleibt erhalten -> spaeter Fortsetzen)
  * eigene Prozesse laufen mit niedriger CPU- und IO-Prioritaet (ATAS hat Vorrang)
  * DuckDB nur ueber duck(): memory_limit, threads, Temp-Verzeichnis auf SSD, keine Einfuegereihenfolge
  * Daten nur tageweise (iter_days + read_day); read_day verweigert Tabellen ueber dem Prozessbudget
  * Checkpoints je Aufgabe (JSON), Registrierung je Prozess fuer das Dashboard, Stopp-Datei je Prozess

Nutzung:
    with ResearchGuard("scan_api_caps", task="10k-Scan") as g:
        for day, path in g.iter_days(root, "2022-01-01", "2026-12-11"):
            t = g.read_day(path, ["timestamp_utc"])
            ...
            g.done(day, result)
"""
from __future__ import annotations

import json
import os
import sys
import time
from datetime import datetime, timezone

import psutil

RESEARCH_MAX_FRAC = 0.60
MIN_FREE_FRAC = 0.25
HARD_FREE_FRAC = 0.15
ABORT_AFTER_S = 120
POLL_S = 2.0
STATE_DIR = os.environ.get("FOB_RESEARCH_STATE", "A:/FOB-Data/_state/research")
TEMP_DIR = os.environ.get("FOB_RESEARCH_TEMP", "A:/FOB-Data/_tmp_research")   # SSD, nicht die HDD mit der Auslagerung


class GuardAbort(RuntimeError):
    """Kontrollierter Abbruch: Speicherdruck oder Stopp-Datei. Checkpoint ist gesichert."""


def _now() -> str:
    return datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def limits(total_bytes: int | None = None, logical_cpus: int | None = None) -> dict:
    """Grenzwerte aus der Hardware. Pro Prozess hoechstens ein Viertel des Forschungsbudgets und nie mehr als 6 GB."""
    total = total_bytes or psutil.virtual_memory().total
    cpus = logical_cpus or psutil.cpu_count(logical=True) or 4
    budget = total * RESEARCH_MAX_FRAC
    max_workers = max(1, min(4, cpus // 6))               # 24 Threads -> 4 Worker; ATAS/Windows behalten den Rest
    per_proc = min(budget / max_workers, 6 * 1024 ** 3)
    return {
        "totalBytes": total, "logicalCpus": cpus,
        "researchBudgetBytes": int(budget),
        "minFreeBytes": int(total * MIN_FREE_FRAC),
        "hardFreeBytes": int(total * HARD_FREE_FRAC),
        "maxWorkers": max_workers,
        "threadsPerWorker": max(1, min(4, cpus // (max_workers * 3))),
        "perProcessBytes": int(per_proc),
        "duckdbMemoryBytes": int(per_proc * 0.6),          # Rest fuer Python/Arrow im selben Prozess
    }


def _proc_tree_rss(pid: int) -> int:
    try:
        p = psutil.Process(pid)
        return p.memory_info().rss + sum(c.memory_info().rss for c in p.children(recursive=True))
    except (psutil.NoSuchProcess, psutil.AccessDenied):
        return 0


def _load_json(path: str):
    with open(path, encoding="utf-8") as fh:
        return json.load(fh)


def registered(state_dir: str = STATE_DIR) -> list[dict]:
    """Alle registrierten Forschungsprozesse (tote Eintraege werden als 'beendet' gemeldet, nicht geloescht)."""
    out = []
    d = os.path.join(state_dir, "procs")
    if not os.path.isdir(d):
        return out
    for f in sorted(os.listdir(d)):
        if not f.endswith(".json"):
            continue
        try:
            r = _load_json(os.path.join(d, f))
        except (OSError, ValueError):
            continue
        alive = psutil.pid_exists(r.get("pid", -1))
        if alive:
            try:
                alive = abs(psutil.Process(r["pid"]).create_time() - r.get("createTime", 0)) < 2
            except (psutil.NoSuchProcess, psutil.AccessDenied):
                alive = False
        r["alive"] = alive
        r["rssBytes"] = _proc_tree_rss(r["pid"]) if alive else 0
        r["_file"] = f
        out.append(r)
    return out


ARCHIVE_SUBDIR = "_archiv"


def _archive_entry(state_dir: str, fname: str) -> bool:
    """Registrierung nach procs/_archiv verschieben (nichts wird geloescht). Gleichzeitige Verschiebung durch einen
    anderen Prozess ist harmlos (Datei schon weg -> False)."""
    src = os.path.join(state_dir, "procs", fname)
    dst_dir = os.path.join(state_dir, "procs", ARCHIVE_SUBDIR)
    os.makedirs(dst_dir, exist_ok=True)
    try:
        os.replace(src, os.path.join(dst_dir, fname))
        return True
    except OSError:
        return False


def archive_dead(state_dir: str = STATE_DIR) -> int:
    """Eintraege beendeter Prozesse aus procs/ ins Archiv verschieben. Lebende Prozesse bleiben unberuehrt.
    Grund: check() fragt bei jedem Aufruf jede Prozess-ID ab; 285 alte Eintraege kosteten 2,2 s je Aufruf (26.12.2026)."""
    n = 0
    for r in registered(state_dir):
        if not r["alive"] and _archive_entry(state_dir, r["_file"]):
            n += 1
    return n


def research_rss(state_dir: str = STATE_DIR) -> int:
    return sum(r["rssBytes"] for r in registered(state_dir) if r["alive"])


def snapshot(state_dir: str = STATE_DIR) -> dict:
    """Systemzustand fuer das Dashboard (CPU, RAM, Auslagerung, IO, Forschungsprozesse)."""
    vm = psutil.virtual_memory(); sw = psutil.swap_memory()
    io = psutil.disk_io_counters(perdisk=False)
    lim = limits()
    procs = registered(state_dir)
    return {
        "utc": _now(),
        "cpuPercent": psutil.cpu_percent(interval=0.3),
        "ram": {"totalBytes": vm.total, "availableBytes": vm.available, "usedPercent": vm.percent},
        "swap": {"totalBytes": sw.total, "usedBytes": sw.used},
        "io": {"readBytes": io.read_bytes, "writeBytes": io.write_bytes} if io else None,
        "limits": lim,
        "researchRssBytes": sum(r["rssBytes"] for r in procs if r["alive"]),
        "pressure": pressure(vm.available, sum(r["rssBytes"] for r in procs if r["alive"]), lim),
        "processes": procs,
    }


def pressure(available: int, research: int, lim: dict) -> str:
    if available < lim["hardFreeBytes"]:
        return "HARD"
    if available < lim["minFreeBytes"] or research > lim["researchBudgetBytes"]:
        return "PAUSE"
    return "OK"


def _lower_priority() -> None:
    try:
        p = psutil.Process()
        if os.name == "nt":
            p.nice(psutil.BELOW_NORMAL_PRIORITY_CLASS)
            p.ionice(psutil.IOPRIO_LOW)
        else:
            p.nice(10)
    except (psutil.AccessDenied, AttributeError, ValueError):
        pass


class ResearchGuard:
    def __init__(self, name: str, task: str = "", state_dir: str = STATE_DIR,
                 mem_fn=None, sleep_fn=time.sleep, lim: dict | None = None, log=print):
        self.name = name; self.task = task; self.state_dir = state_dir
        self.lim = lim or limits()
        self._mem = mem_fn or (lambda: (psutil.virtual_memory().available, research_rss(state_dir)))
        self._sleep = sleep_fn; self._log = log
        self.pid = os.getpid()
        self.reg_path = os.path.join(state_dir, "procs", f"{name}-{self.pid}.json")
        self.ckpt_path = os.path.join(state_dir, "checkpoints", f"{name}.json")
        self.stop_path = os.path.join(state_dir, "procs", f"{name}-{self.pid}.STOP")
        self.ckpt = {"done": {}, "updatedUtc": None}
        self.status = "RUNNING"; self.progress = ""
        self.pauses = 0

    # ---- Lebenszyklus ----
    def __enter__(self):
        os.makedirs(os.path.dirname(self.reg_path), exist_ok=True)
        os.makedirs(os.path.dirname(self.ckpt_path), exist_ok=True)
        _lower_priority()
        if os.path.exists(self.ckpt_path):
            self.ckpt = _load_json(self.ckpt_path)
        try:
            archive_dead(self.state_dir)             # tote Eintraege anderer Laeufe ins Archiv -> check() bleibt schnell
        except OSError:
            pass
        self._register()
        return self

    def __exit__(self, et, ev, tb):
        self.status = "ABGEBROCHEN" if et is GuardAbort else ("FEHLER" if et else "FERTIG")
        self._save_ckpt(); self._register()
        if self.status == "FERTIG":                  # sauber beendet: Eintrag ins Archiv (Abbrueche/Fehler bleiben sichtbar)
            _archive_entry(self.state_dir, os.path.basename(self.reg_path))
        return False

    def _register(self):
        rec = {"name": self.name, "task": self.task, "pid": self.pid, "createTime": psutil.Process().create_time(),
               "startedUtc": getattr(self, "_started", None) or _now(), "heartbeatUtc": _now(),
               "status": self.status, "progress": self.progress, "doneUnits": len(self.ckpt["done"]),
               "pauses": self.pauses, "checkpoint": self.ckpt_path}
        self._started = rec["startedUtc"]
        tmp = self.reg_path + ".tmp"
        with open(tmp, "w", encoding="utf-8") as f:
            json.dump(rec, f)
        for i in range(20):
            try:
                os.replace(tmp, self.reg_path); return
            except PermissionError:
                time.sleep(0.1)

    def _save_ckpt(self):
        self.ckpt["updatedUtc"] = _now()
        tmp = self.ckpt_path + ".tmp"
        with open(tmp, "w", encoding="utf-8") as f:
            json.dump(self.ckpt, f)
        os.replace(tmp, self.ckpt_path)

    # ---- Ressourcen ----
    def check(self) -> None:
        """Vor jeder Arbeitseinheit aufrufen: pausiert bei Speicherdruck, bricht bei Stopp/hartem Druck kontrolliert ab."""
        if os.path.exists(self.stop_path):
            raise GuardAbort(f"{self.name}: Stopp-Datei")
        waited = 0.0
        while True:
            avail, research = self._mem()
            p = pressure(avail, research, self.lim)
            if p == "OK":
                if waited:
                    self._log(f"[guard] {self.name}: Speicher wieder frei ({avail / 1e9:.1f} GB) -> weiter")
                    self.status = "RUNNING"; self._register()
                return
            if p == "HARD" and waited >= 10 or waited >= ABORT_AFTER_S:
                self.status = "ABGEBROCHEN"; self._save_ckpt(); self._register()
                raise GuardAbort(f"{self.name}: Speicherdruck {p} (frei {avail / 1e9:.1f} GB, Forschung {research / 1e9:.1f} GB)"
                                 " -> kontrolliert beendet, Checkpoint gesichert")
            if not waited:
                self.pauses += 1; self.status = "PAUSIERT"; self._register()
                self._log(f"[guard] {self.name}: PAUSE (frei {avail / 1e9:.1f} GB, Forschung {research / 1e9:.1f} GB)")
            if os.path.exists(self.stop_path):
                raise GuardAbort(f"{self.name}: Stopp-Datei")
            self._sleep(POLL_S); waited += POLL_S

    def duck(self):
        """DuckDB-Verbindung mit festen Grenzen (Speicher, Threads, Temp auf SSD)."""
        import duckdb
        os.makedirs(TEMP_DIR, exist_ok=True)
        con = duckdb.connect()
        con.execute(f"SET memory_limit='{max(256, self.lim['duckdbMemoryBytes'] // (1024 ** 2))}MB'")
        con.execute(f"SET threads={self.lim['threadsPerWorker']}")
        con.execute(f"SET temp_directory='{TEMP_DIR}'")
        con.execute("SET preserve_insertion_order=false")
        con.execute("SET max_temp_directory_size='20GB'")
        return con

    def read_day(self, path: str, columns: list[str]):
        """Eine Tagesdatei lesen (nur angeforderte Spalten); verweigert, wenn die Tabelle das Prozessbudget sprengt."""
        import pyarrow.parquet as pq
        self.check()
        md = pq.ParquetFile(path).metadata
        est = md.num_rows * 8 * max(1, len(columns))
        if est > self.lim["perProcessBytes"] * 0.5:
            raise GuardAbort(f"{path}: geschaetzt {est / 1e9:.1f} GB > halbes Prozessbudget - kleinere Einheit verwenden")
        return pq.read_table(path, columns=columns)

    # ---- Einheiten + Checkpoints ----
    def iter_days(self, root: str, start: str, end: str, instrument: str = "MNQ", contract: str = "MNQ.CONT"):
        """Tagesdateien in Datumsreihenfolge; bereits erledigte Tage (Checkpoint) werden uebersprungen."""
        base = os.path.join(root, instrument, contract)
        days = []
        for y in sorted(os.listdir(base)) if os.path.isdir(base) else []:
            yd = os.path.join(base, y)
            if not os.path.isdir(yd) or y.startswith("_"):
                continue
            for f in os.listdir(yd):
                if f.endswith(".parquet") and start <= f[:10] <= end:
                    days.append((f[:10], os.path.join(yd, f)))
        for day, path in sorted(days):
            if day in self.ckpt["done"]:
                continue
            self.check()
            self.progress = day; self._register()
            yield day, path

    def done(self, unit: str, result=None) -> None:
        self.ckpt["done"][unit] = result if result is not None else True
        self._save_ckpt()
        if len(self.ckpt["done"]) % 5 == 0:
            self._register()


def main(argv=None) -> int:
    a = (argv if argv is not None else sys.argv[1:]) or ["status"]
    if a[0] == "status":
        print(json.dumps(snapshot(), indent=1, default=str))
        return 0
    if a[0] == "stop" and len(a) > 1:       # kontrollierter Abbruch eines eigenen Forschungsprozesses: stop <name-pid>
        p = os.path.join(STATE_DIR, "procs", a[1] + ".STOP")
        open(p, "w").write(_now()); print(p); return 0
    if a[0] == "archive":                   # beendete Eintraege ins Archiv verschieben (nichts loeschen)
        print(json.dumps({"archived": archive_dead(), "remaining": len(registered())})); return 0
    print("Nutzung: resource_guard.py status | stop <name-pid> | archive"); return 2


if __name__ == "__main__":
    raise SystemExit(main())
