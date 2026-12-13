"""ALPHA2_PAIR_CLAUDE.zip - private comparison package of team CLAUDE (ALPHA2-PAIR-01 + CLAUDE-CASH-01).

Packs the results produced by `AlphaLab pair` and `AlphaLab cash` (staging folder in the private research home) together with the analysis
code and start instructions. No raw market data, no private paths, no account data. The archive must never be committed to the public repo.

  python -I research/alpha/export/build_pair_package.py --stage F:/FOB-Alpha/export-staging/ALPHA2_PAIR_CLAUDE --out D:/ALPHA_RESEARCH_EXPORT/ALPHA2_PAIR_CLAUDE.zip
"""
from __future__ import annotations

import argparse
import csv
import hashlib
import json
import re
import shutil
import sys
import tempfile
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_research_export import privacy_scan  # noqa: E402

REPO = Path(__file__).resolve().parents[3]
RESULTS = ["manifest.json", "decisions.csv", "accounts.csv", "summary.csv", "report.md", "report_cash.md", "result.json", "cash.json"]
CODE = [
    "src/TradingBot.AlphaLab/Pair.cs", "src/TradingBot.AlphaLab/Cash.cs", "src/TradingBot.AlphaLab/Program.cs", "src/TradingBot.Alpha/AlphaCash.cs",
    "src/TradingBot.Alpha/AlphaRunner.cs", "src/TradingBot.Alpha/AlphaSpec.cs", "src/TradingBot.Alpha/AlphaLucid.cs", "src/TradingBot.Alpha/AlphaSim.cs",
    "src/TradingBot.Backtesting/PropFirm/LtDayControl.cs", "tests/TradingBot.Tests/Alpha/Alpha2PairTests.cs", "docs/alpha/ALPHA2_PAIR_REGISTER.md",
    "research/alpha/export/build_pair_package.py",
]
KEYS = {"decisions.csv": ["variant", "slip", "signal_id"], "accounts.csv": ["variant", "slip", "stress", "start", "horizon"], "summary.csv": ["variant", "slip", "stress"]}
PRIVATE_PATH = re.compile(r"[A-Za-z]:[\\/]{1,2}(Users|Projects|FOB-Alpha|ALPHA_RESEARCH_EXPORT)", re.I)

START = """# Start – ALPHA2_PAIR_CLAUDE

Inhalt: Ergebnisse von Team CLAUDE (C#-Referenzengine, AlphaLab) für ALPHA2-PAIR-01 und CLAUDE-CASH-01, dazu der Analysecode.
Format: UTF-8, Komma-CSV, Dezimalpunkt, Zeiten UTC ISO-8601, Tage YYYY-MM-DD. Schlüssel je Datei geprüft (siehe manifest.json → keys).

- `decisions.csv` – eine Zeile je Ursprungssignal (180) × Variante P0–P5 × 1/2 Ticks (nur Basisdaten; Stresstests entfernen Tage vor der Positionslogik).
- `accounts.csv` – je Variante × Ticks × base/drop_nov13/drop_three × Start (165, fair60-Markierung) × Stichtag 14/21/30/45/60/90.
  Stand am Stichtag oder beim früheren Terminalereignis; `missing` = Stichtag hinter der Beobachtungsgrenze (nicht 0).
- `summary.csv` – Kennzahlen 1 MNQ und Kontozählungen je Variante/Ticks/Stress; Vergleich gegen P0.
- `report.md` – Referenzprüfung, Urteil je Variante, Kontrollfall 13.11., Kennzahlen, Konten. `report_cash.md` – Auszahlungskette, Nenner, Monatsbeträge.
- `result.json`, `cash.json` – dieselben Zahlen maschinenlesbar.

Nachrechnen (lokal, privat; Forschungsdaten liegen NICHT im Paket):
1. Repo auf dem Commit aus manifest.json auschecken; Forschungsordner mit `data/v1` (Datenversion a43d6e8dba26ad30) bereitstellen.
2. `dotnet build -c Release src/TradingBot.AlphaLab`
3. `dotnet run --project src/TradingBot.AlphaLab -c Release --no-build -- pair --home <Forschungsordner>` (Referenz muss exakt reproduziert werden, sonst Exit 1)
4. `dotnet run --project src/TradingBot.AlphaLab -c Release --no-build -- cash --home <Forschungsordner>`
5. Tests: `dotnet test --filter FullyQualifiedName~Alpha2Pair` bzw. `~AlphaCash`.

Nur Simulation. Keine Orders, keine Kontoverbindung, keine Freigabe.
"""


def check_keys(path: Path, key: list[str]) -> dict:
    with path.open(encoding="utf-8", newline="") as f:
        r = csv.DictReader(f)
        seen, dup, n = set(), 0, 0
        for row in r:
            k = tuple(row[c] for c in key)
            dup += k in seen
            seen.add(k)
            n += 1
    return dict(rows=n, key=key, duplicates=dup)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--stage", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--commit", default="")
    a = ap.parse_args()
    stage, out = Path(a.stage), Path(a.out)
    if out.exists():
        print(f"{out} existiert bereits – wird nicht überschrieben.", file=sys.stderr)
        return 2
    missing = [f for f in RESULTS if not (stage / f).exists()]
    if missing:
        print(f"fehlende Ergebnisdateien: {missing}", file=sys.stderr)
        return 2
    keys = {f: check_keys(stage / f, k) for f, k in KEYS.items()}
    with tempfile.TemporaryDirectory() as td:
        pkg = Path(td) / "ALPHA2_PAIR_CLAUDE"
        (pkg / "code").mkdir(parents=True)
        for f in RESULTS:
            shutil.copy2(stage / f, pkg / f)
        for rel in CODE:
            dst = pkg / "code" / rel
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(REPO / rel, dst)
        (pkg / "START.md").write_text(START, encoding="utf-8", newline="\n")
        man = json.loads((pkg / "manifest.json").read_text(encoding="utf-8"))
        man["package"] = "ALPHA2_PAIR_CLAUDE (privat, nie ins öffentliche Repo)"
        man["code_commit"] = a.commit
        man["keys"] = keys
        man["missing_parts"] = [
            "Partnerpaket (Python/Codex) lag bei Erstellung nicht vor – kein Abgleich enthalten.",
            "Keine Rohdaten (Kerzen/Footprint) – Nachrechnen braucht den privaten Forschungsordner.",
            "decisions.csv nur für die Basisdaten (Stresstests ändern nur ausgelassene Tage; Konten dafür in accounts.csv).",
        ]
        (pkg / "manifest.json").write_text(json.dumps(man, indent=2, ensure_ascii=False), encoding="utf-8", newline="\n")
        # Privatsphäre: Zählung, keine Werte ausgeben
        priv = privacy_scan(pkg)
        paths = sum(1 for f in pkg.rglob("*") if f.is_file() and PRIVATE_PATH.search(f.read_text(encoding="utf-8", errors="ignore")))
        if priv["connector_values"] or priv["user_profile_name"] or paths:
            print(json.dumps(dict(privacy=priv, private_path_files=paths)), file=sys.stderr)
            return 3
        files = sorted(f for f in pkg.rglob("*") if f.is_file())
        lines = [f"{hashlib.sha256(f.read_bytes()).hexdigest()}  {f.relative_to(pkg).as_posix()}" for f in files]
        (pkg / "checksums.sha256").write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
        out.parent.mkdir(parents=True, exist_ok=True)
        with zipfile.ZipFile(out, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as z:
            for f in sorted(pkg.rglob("*")):
                if f.is_file():
                    z.write(f, "ALPHA2_PAIR_CLAUDE/" + f.relative_to(pkg).as_posix())
    out.with_name(out.name + ".sha256").write_text(hashlib.sha256(out.read_bytes()).hexdigest() + "  " + out.name + "\n", encoding="utf-8", newline="\n")
    # Selbstprüfung gegen die eigene checksums-Datei
    ok, bad = True, []
    with zipfile.ZipFile(out) as z:
        root = "ALPHA2_PAIR_CLAUDE/"
        names = {n for n in z.namelist() if not n.endswith("/")}
        listed = dict((l.split("  ", 1)[1], l.split("  ", 1)[0]) for l in z.read(root + "checksums.sha256").decode().splitlines() if l)
        for rel, h in listed.items():
            if root + rel not in names or hashlib.sha256(z.read(root + rel)).hexdigest() != h:
                ok = False; bad.append(rel)
        unlisted = [n for n in names if n[len(root):] not in listed and n != root + "checksums.sha256"]
        ok = ok and not unlisted
    print(json.dumps(dict(zip=str(out), mb=round(out.stat().st_size / 1e6, 2), files=len(listed) + 1, keys=keys, privacy=priv, private_path_files=paths,
                          checksums_ok=ok, bad=bad, unlisted=unlisted), indent=2, ensure_ascii=False))
    return 0 if ok and all(k["duplicates"] == 0 for k in keys.values()) else 1


if __name__ == "__main__":
    sys.exit(main())
