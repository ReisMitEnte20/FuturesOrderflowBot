"""PROJECT ALPHA IV - Orchestrator fuer die Start-Skripte (nur Simulation, keine Orders, kein Broker).

Aufruf:  python research/alpha4/run_alpha4.py <befehl>
  research     = literature + data + experiments + validation (nacheinander)
  harvest      = Literatur-Ernte fortsetzen (freie APIs, je Quelle Checkpoint state_<quelle>.json; Netzverkehr!)
  literature   = Literaturdatenbank aus der vorhandenen Ernte neu bauen (offline)
  data         = freie Daten aktualisieren + DQ (yfinance/FRED/ALFRED/Cboe/Fed; keine Keys, keine Kaeufe)
  experiments  = registrierte Experimente (Registry-Cache: bereits gerechnete Konfigurationen werden nicht neu gezaehlt)
  validation   = pytest + statistisches Audit + P0-Reproduktion
  dashboard    = Dashboard-Export schreiben (Start von Backend/Vite uebernimmt START-ALPHA4-DASHBOARD.cmd)
  status | pause | resume | stop

Pause/Stop wirken zwischen zwei Schritten (Flag-Dateien in F:/FOB-Alpha/alpha4/state). Kein Hintergrunddienst:
nach Ende des Befehls laeuft nichts weiter. Versiegelte Daten werden von keinem Schritt geoeffnet.
"""
import json, os, subprocess, sys, time
from datetime import datetime, timezone
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
ROOT = Path(os.environ.get("ALPHA4_ROOT", "F:/FOB-Alpha/alpha4"))
STATE = ROOT / "state"
PY = sys.executable
PAUSE, STOP, LOG = STATE / "pause.flag", STATE / "stop.flag", STATE / "orchestrator.log"

STEPS = {
    "harvest": [["literature/harvest.py", s] for s in ("crossref", "arxiv", "openalex_search", "openalex_chain")],
    "literature": [["literature/build_db.py"]],
    "data": [["data/fetch_yf.py"], ["data/fetch_fred.py"], ["data/fetch_cboe.py"], ["data/fetch_events.py"], ["data/run_dq.py"],
             ["data/make_register_table.py"]],
    "experiments": [["experiments/batch1_run.py"], ["experiments/batch1_run.py", "--only", "H4-D03"], ["experiments/i01_run.py"],
                    ["experiments/cashflow.py"]],
    "validation": [["-m", "pytest", "-q", "-p", "no:cacheprovider", "tests/", "data/test_dq.py"], ["experiments/p0_repro.py"],
                   ["experiments/stats_audit.py"]],
    "dashboard": [["export/dashboard_export.py"]],
}
STEPS["research"] = STEPS["literature"] + STEPS["data"] + STEPS["experiments"] + STEPS["validation"] + STEPS["dashboard"]


def log(msg: str) -> None:
    STATE.mkdir(parents=True, exist_ok=True)
    line = f"{datetime.now(timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ')} {msg}"
    print(line, flush=True)
    with open(LOG, "a", encoding="utf-8") as f:
        f.write(line + "\n")


def gate() -> bool:
    if STOP.exists():
        log("STOP-Flag gesetzt - beende vor dem naechsten Schritt.")
        return False
    while PAUSE.exists():
        log("PAUSE - warte (RESUME-ALPHA4.cmd hebt die Pause auf) ...")
        time.sleep(30)
        if STOP.exists():
            return gate()
    return True


def run(cmd: str) -> int:
    STOP.unlink(missing_ok=True)
    env = dict(os.environ, PYTHONIOENCODING="utf-8", PIP_CACHE_DIR=str(ROOT / "pipcache"), TMP=str(ROOT / "tmp"), TEMP=str(ROOT / "tmp"))
    for args in STEPS[cmd]:
        if not gate():
            return 2
        script = args[0]
        if not script.startswith("-") and not (HERE / script).exists():
            log(f"SKIP {script} (nicht vorhanden)")
            continue
        log(f"START {' '.join(args)}")
        rc = subprocess.call([PY, *args], cwd=str(HERE), env=env)
        log(f"ENDE  {' '.join(args)} -> rc={rc}")
        if rc != 0:
            log("Abbruch: Schritt fehlgeschlagen (Ergebnisse bis hierhin bleiben im Registry-Cache).")
            return rc
    return 0


def status() -> int:
    st = json.loads((HERE / "ALPHA4_RESEARCH_STATE.json").read_text(encoding="utf-8"))
    print(f"Phase: {st.get('phase')}  | letzter Stand: {st.get('lastCheckpoint')}")
    print(f"Pause: {'ja' if PAUSE.exists() else 'nein'}  | Stop angefordert: {'ja' if STOP.exists() else 'nein'}")
    try:
        import sqlite3
        con = sqlite3.connect(str(STATE / "experiments.sqlite"))
        n = con.execute("select count(*) from experiments").fetchone()[0]
        so = con.execute("select hypothesis_id, opened_utc from sealed_openings").fetchall()  # noqa
        con.close()
        print(f"Registry: {n} Konfigurationen | versiegelt geoeffnet: {so or 'keine'}")
    except Exception as e:  # noqa: BLE001 - Status darf nie abbrechen
        print(f"Registry nicht lesbar: {e}")
    print("Naechste Schritte:"); [print("  -", x) for x in st.get("next", [])]
    if LOG.exists():
        print("Letzte Log-Zeilen:"); print("".join(LOG.read_text(encoding="utf-8").splitlines(True)[-8:]))
    print("Hinweis: Es laeuft kein Hintergrundprozess, solange kein START-ALPHA4-*.cmd-Fenster offen ist.")
    return 0


def main() -> int:
    cmd = (sys.argv[1] if len(sys.argv) > 1 else "status").lower()
    STATE.mkdir(parents=True, exist_ok=True)
    if cmd == "pause":
        PAUSE.write_text("pause", encoding="utf-8"); log("PAUSE angefordert"); return 0
    if cmd == "resume":
        PAUSE.unlink(missing_ok=True); STOP.unlink(missing_ok=True); log("RESUME"); return 0
    if cmd == "stop":
        STOP.write_text("stop", encoding="utf-8"); PAUSE.unlink(missing_ok=True); log("STOP angefordert"); return 0
    if cmd == "status":
        return status()
    if cmd not in STEPS:
        print(__doc__); return 1
    return run(cmd)


if __name__ == "__main__":
    sys.exit(main())
