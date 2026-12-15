"""ALPHA3_FORWARD_CHECK: kleines privates Prüfpaket zum Vorwärtstest.

Enthält nur abgeleitete Ergebnisse, keine Marktrohdaten, Zugangsdaten, Kontokennungen, DLLs oder privaten Pfade.
Aufruf: python -I build_forward_check.py <fwdcheck-Ordner> <runs-Ordner> <Ziel-Zip> <Commit>
Überschreibt nie eine vorhandene Datei.
"""
from __future__ import annotations

import csv
import hashlib
import io
import json
import re
import sys
import zipfile
from datetime import datetime, timezone
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_research_export import privacy_scan  # noqa: E402

PATH_RX = re.compile(r"[A-Za-z]:[\\/][^\s,;\"'|)]*")
TS_RX = re.compile(r"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?Z?")


def clean(x):
    """Private Pfade ersetzen (rekursiv)."""
    if isinstance(x, str):
        return PATH_RX.sub("<privat>", x)
    if isinstance(x, dict):
        return {k: clean(v) for k, v in x.items()}
    if isinstance(x, list):
        return [clean(v) for v in x]
    return x


def stable_hash(o) -> str:
    """Hash ohne flüchtige Zeitstempel (generatedUtc, ISO-Zeiten in Texten)."""
    def drop(x):
        if isinstance(x, dict):
            return {k: drop(v) for k, v in x.items() if k not in ("generatedUtc", "GeneratedUtc")}
        if isinstance(x, list):
            return [drop(v) for v in x]
        if isinstance(x, str):
            return TS_RX.sub("<ts>", x)
        return x
    return hashlib.sha256(json.dumps(drop(o), sort_keys=True, ensure_ascii=False).encode()).hexdigest()[:16]


def csv_text(rows: list[dict], cols: list[str]) -> str:
    buf = io.StringIO()
    w = csv.DictWriter(buf, fieldnames=cols, lineterminator="\n", extrasaction="ignore")
    w.writeheader()
    for r in rows:
        w.writerow({c: r.get(c) for c in cols})
    return buf.getvalue()


def main(argv: list[str]) -> int:
    fw, runs, dest, commit = Path(argv[1]), Path(argv[2]), Path(argv[3]), argv[4]
    if dest.exists():
        print(f"Ziel existiert bereits, nichts überschrieben: {dest.name}")
        return 2
    now = datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    st = clean(json.loads((fw / "ui_status.json").read_text(encoding="utf-8")))
    sh = clean(json.loads((fw / "ui_shadow.json").read_text(encoding="utf-8")))
    files: dict[str, str] = {}

    status_cols = ["generatedUtc", "status", "statusText", "blockReason", "firstMissingStage", "sourceExists", "sourceFromEnv", "ledgerEntries", "completeSessions",
                   "accountDays", "accountStart", "incompleteFrom", "tradesP0", "tradesP1", "lastIngestUtc", "journalLines", "lastJournalUtc", "interimAllowed",
                   "decisionAllowed", "shadowFreezeUtc", "nextStep"]
    files["forward_status.csv"] = csv_text([st], status_cols)
    sess_cols = ["day", "session", "state", "stage", "startUtc", "endUtc", "expectedContract", "contract", "rawTrades", "minutes", "expectedMinutes", "ledgerStatus",
                 "ledgerReason", "sessionFileReadable", "nyPriorDay", "nyPrior", "rawSignals", "takenP0", "takenP1", "droppedP1", "detail"]
    files["session_status.csv"] = csv_text(st["sessions"], sess_cols)
    files["checks.csv"] = csv_text(st["technical"] + st["data"], ["kind", "name", "state", "expected", "actual"])
    files["notes.txt"] = "\n".join(st["notes"]) + "\n"

    # Entscheidungen anonymisiert: laufende Nummer statt Signal-ID, keine Preise.
    dec = [{"seq": i + 1, "strategy": s.get("strategy"), "kind": s.get("kind"), "day": s.get("day"), "session": s.get("session"),
            "direction": "long" if s.get("long") else "short", "decision": s.get("decision"), "net_usd": s.get("net")} for i, s in enumerate(sh.get("signals", []))]
    files["decisions_anonymised.csv"] = csv_text(dec, ["seq", "strategy", "kind", "day", "session", "direction", "decision", "net_usd"])

    jc = next((c for c in st["technical"] if c["name"].startswith("Journal vollständig")), None)
    files["journal_compare.csv"] = csv_text([
        {"journal": "Shadow-Journal (alpha3-shadow/journal.ndjson)", "lines": st["journalLines"], "last_line_utc": st["lastJournalUtc"] or "keine",
         "check_state": jc["state"] if jc else "", "check_actual": jc["actual"] if jc else ""},
        {"journal": "Echte Simulator-Fills seit Freeze", "lines": 0, "last_line_utc": "keine", "check_state": "keine Daten", "check_actual": "keine ATAS-Läufe seit 13.12.2026"},
    ], ["journal", "lines", "last_line_utc", "check_state", "check_actual"])

    rep = []
    for run in ("runA", "runB", "runC"):
        for n in (1, 2):
            p = fw / f"{run}_call{n}.json"
            if p.exists():
                d = json.loads(p.read_text(encoding="utf-8"))
                rep.append({"run": run, "call": n, "account": stable_hash(d["sides"]), "decisions": stable_hash(d["signals"]), "checks": stable_hash(d["checks"]),
                            "checks_ok": f'{sum(1 for c in d["checks"] if c["ok"])}/{len(d["checks"])}', "signals": len(d["signals"]), "complete_sessions": d["completeSessions"]})
        p = fw / f"{run}_status.json"
        if p.exists():
            d = json.loads(p.read_text(encoding="utf-8"))
            rep.append({"run": run, "call": "status", "status": d["status"], "status_hash": stable_hash({k: v for k, v in d.items() if k != "notes"})})
    files["repro_hashes.csv"] = csv_text(rep, ["run", "call", "account", "decisions", "checks", "checks_ok", "signals", "complete_sessions", "status", "status_hash"])

    files["ml/ml_diag.json"] = json.dumps(clean(json.loads((runs / "ALPHA3-ML-DIAG-01" / "ml_diag.json").read_text(encoding="utf-8"))), indent=1, ensure_ascii=False) + "\n"
    files["ml/oos_predictions.csv"] = (runs / "ALPHA3-ML-DIAG-01" / "oos_predictions.csv").read_text(encoding="utf-8")
    files["money/blocks_summary.json"] = json.dumps(clean(json.loads((runs / "ALPHA3-MONEY-BLOCKS-01" / "blocks_summary.json").read_text(encoding="utf-8"))), indent=1, ensure_ascii=False) + "\n"
    for p in sorted((fw / "clicktest").glob("clicktest_*.json")):
        files[f"clicktest/{p.name}"] = json.dumps(clean(json.loads(p.read_text(encoding="utf-8"))), indent=1, ensure_ascii=False) + "\n"

    files["README.txt"] = "\n".join([
        "ALPHA3_FORWARD_CHECK – privates Prüfpaket zum Vorwärtstest (ALPHA3-SHADOW-01)",
        f"Erstellt (UTC): {now}",
        f"Commit: {commit} (Branch research/alpha2-pair, nicht gemergt, nicht gepusht)",
        "",
        "Kurzbefund: Der Vergleich läuft nicht. Seit dem Freeze 2026-12-13T16:00Z keine aufgenommene Session, B/R0-Ledger leer,",
        "0 Kontotage, 0 Entscheidungen, 0 Journalzeilen. Frühester Kontostart 2026-12-16 (MNQH7).",
        "",
        "Inhalt:",
        "  forward_status.csv        Datenstand (eine Zeile)",
        "  session_status.csv        erwartete Sessions seit dem Freeze mit Zustand und Kontrakt",
        "  checks.csv                technische Prüfungen und Datenbereitschaft getrennt (kind)",
        "  notes.txt                 Hinweise des Status",
        "  decisions_anonymised.csv  Vorwärtsentscheidungen (laufende Nummer, ohne Preise) – derzeit leer",
        "  journal_compare.csv       Shadow-Journal und echte Simulator-Fills",
        "  repro_hashes.csv          isolierte Kopie: Läufe A/B (Neustart) und C (ohne Quellvariable), Hashes ohne Zeitstempel",
        "  ml/                       ML-Diagnose (Original unverändert) und OOS-Vorhersagen",
        "  money/                    Blockauswertung nach Perspektive",
        "  clicktest/                Klicktest Edge headless (1440/390 und 820 px)",
        "  SHA256SUMS                Prüfsummen",
        "",
        "Nicht enthalten: Marktrohdaten, Zugangsdaten, Kontokennungen, DLLs, private Pfade (ersetzt durch <privat>).",
        "Ausführlich: docs/alpha/ALPHA3_FORWARD_CHECK.md im Commit oben.",
        "",
    ])
    sums = "".join(f"{hashlib.sha256(v.encode('utf-8')).hexdigest()}  {k}\n" for k, v in sorted(files.items()))
    files["SHA256SUMS"] = sums

    stage = dest.parent / (dest.stem + "_stage")
    if stage.exists():
        print("Stage-Ordner existiert bereits; abgebrochen.")
        return 2
    for k, v in files.items():
        f = stage / k
        f.parent.mkdir(parents=True, exist_ok=True)
        f.write_text(v, encoding="utf-8", newline="\n")
    scan = privacy_scan(stage)
    leaks = [k for k, v in files.items() if PATH_RX.search(v) or Path.home().name in v]
    if scan["connector_values"] or scan["user_profile_name"] or leaks:
        print("Privatsphäre-Prüfung fehlgeschlagen:", scan, leaks)
        return 3
    with zipfile.ZipFile(dest, "x", zipfile.ZIP_DEFLATED) as z:
        for k in sorted(files):
            z.write(stage / k, k)
    for f in sorted(stage.rglob("*"), reverse=True):
        f.unlink() if f.is_file() else f.rmdir()
    stage.rmdir()
    zsha = hashlib.sha256(dest.read_bytes()).hexdigest()
    (dest.parent / (dest.name + ".sha256")).open("x", encoding="utf-8").write(f"{zsha}  {dest.name}\n")
    print(json.dumps({"zip": dest.name, "files": len(files), "sha256": zsha, "privacy": scan, "utc": now}, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
